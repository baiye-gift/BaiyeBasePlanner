using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;

namespace BaiyeBasePlanner
{
    internal enum PlacementState { Ready, Queued, Built, Dig, Blocked, Research, Material, Missing }
    internal sealed class Placement
    {
        public Entry Entry;
        public BuildingDef Def;
        public int Cell = Grid.InvalidCell;
        public Orientation Orientation;
        public int[] Cells = Array.Empty<int>();
        public int[] ConflictCells = Array.Empty<int>();
        public Tag[] Materials = Array.Empty<Tag>();
        public PlacementState State;
        public string Detail;
        public string MaterialDetail;
        public Tech Research;
        public bool Locked;
        public bool ReselectAnchor;
        public List<string> MaterialSubstitutions;
    }

    internal static class GameBlueprint
    {
        internal static int World => ClusterManager.Instance.activeWorldId;
        internal static bool InWorld(int cell) => Grid.IsValidCell(cell) && Grid.WorldIdx[cell] == World;
        internal static int Cell(int x, int y) => x >= 0 && x < Grid.WidthInCells && y >= 0 && y < Grid.HeightInCells
            ? Grid.XYToCell(x, y) : Grid.InvalidCell;

        internal static List<Placement> Inspect(PlacedPlan plan, bool resolveMaterials = true)
        {
            var cache = new Dictionary<string, List<Tag>>();
            var items = plan.Blueprint.Entries.Where(e => !plan.ExcludedZones.Contains(e.Zone))
                .Select(e => Inspect(plan, e, resolveMaterials, cache)).ToList();
            CheckExistingConnections(plan, items);
            return items;
        }

        private static Placement Inspect(PlacedPlan plan, Entry entry, bool materials, Dictionary<string, List<Tag>> cache)
        {
            var item = new Placement { Entry = entry, Def = Assets.GetBuildingDef(entry.Id) };
            var def = item.Def;
            if (def == null || def.Deprecated || !Game.IsCorrectDlcActiveForCurrentSave(def) || def.BuildingUnderConstruction == null || def.BuildingPreview == null)
                return Result(item, PlacementState.Missing);
            if (materials) item.Materials = ResolveMaterials(plan, item, cache);
            bool locked = item.Locked = !Db.Get().TechItems.IsTechItemComplete(def.PrefabID);
            if (locked) item.Research = Db.Get().TechItems.GetTechFromItemID(def.PrefabID);
            if (!ResolveGeometry(plan, entry, def, out item.Cell, out item.Orientation))
                return Result(item, PlacementState.Blocked, "建筑朝向无效");
            if (!InWorld(item.Cell) || !Grid.IsValidBuildingCell(item.Cell))
                return Site(item, "建筑起点越过可建造范围，请重选中心", reselect: true);

            var objects = new HashSet<GameObject>();
            var cells = new List<int>();
            var conflicts = new List<int>();
            var origin = Grid.CellToXY(item.Cell);
            bool solid = false;
            foreach (var offset in def.PlacementOffsets)
            {
                var rotated = Rotatable.GetRotatedCellOffset(offset, item.Orientation);
                int cell = Cell(origin.x + rotated.x, origin.y + rotated.y);
                if (!InWorld(cell) || !Grid.IsValidBuildingCell(cell))
                    return Site(item, "建筑占地越过可建造范围，请重选中心", reselect: true);
                if (!Grid.IsVisible(cell))
                    return Site(item, "包含未探索格，先用原版工具开路探索", cell: cell);
                if (Grid.Element[cell].hardness == byte.MaxValue)
                    return Site(item, "占地包含无法挖掘的地形，请重选中心", reselect: true, cell: cell);
                cells.Add(cell);
                bool occupied = Collect(objects, cell, def.ObjectLayer, def);
                if (def.TileLayer != def.ObjectLayer)
                    occupied |= Collect(objects, cell, def.TileLayer, def);
                if (!IsUtility(def) && def.ObjectLayer != ObjectLayer.Backwall)
                {
                    if (def.ObjectLayer != ObjectLayer.Building && def.TileLayer != ObjectLayer.Building)
                        occupied |= Collect(objects, cell, ObjectLayer.Building, def);
                    if (def.ObjectLayer != ObjectLayer.FoundationTile && def.TileLayer != ObjectLayer.FoundationTile)
                        occupied |= Collect(objects, cell, ObjectLayer.FoundationTile, def);
                    if (def.ObjectLayer != ObjectLayer.LadderTile && def.TileLayer != ObjectLayer.LadderTile)
                        occupied |= Collect(objects, cell, ObjectLayer.LadderTile, def);
                }
                if (occupied) conflicts.Add(cell);
                solid |= Grid.Solid[cell] && !Grid.Foundation[cell];
            }
            item.Cells = cells.ToArray();

            if (objects.Count == 1)
            {
                var existing = objects.First();
                var building = existing.GetComponent<Building>();
                if (building != null && building.Def == def && building.GetCell() == item.Cell &&
                    building.Orientation == item.Orientation)
                {
                    item.Locked = false;
                    item.Research = null;
                    item.MaterialDetail = null;
                    int? direction = existing.GetComponent<DirectionControl>() is DirectionControl control ? (int)control.allowedDirection :
                        existing.GetComponent<PendingWashDirection>()?.Direction;
                    if (entry.WashDirection.HasValue && direction.GetValueOrDefault(-1) != WashDirection(plan, entry))
                        return Result(item, PlacementState.Blocked, "已有洗手设施的使用方向不同，请在原版建筑面板调整");
                    return Result(item, existing.GetComponent<BuildingComplete>() != null ? PlacementState.Built : PlacementState.Queued);
                }
            }
            if (objects.Count > 0)
            {
                item.ConflictCells = conflicts.ToArray();
                var names = objects.Select(x => STRINGS.UI.StripLinkFormatting(
                    x.GetComponent<Building>()?.Def?.Name.ToString() ?? x.GetComponent<KSelectable>()?.GetName() ?? x.name))
                    .Distinct().OrderBy(x => x, StringComparer.Ordinal);
                string namesText = string.Join("、", names);
                if (objects.Any(x => x.GetComponent<Building>()?.Def?.PrefabID == "Headquarters"))
                    return Site(item, "占地冲突 · " + namesText + "。请重选中心，绕开打印舱。", reselect: true);
                return Site(item, "占地冲突 · " + namesText + "。可在原版工具中检查拆除或取消施工。");
            }
            if (solid && !IsUtility(def) && def.ObjectLayer != ObjectLayer.Backwall) return Result(item, PlacementState.Dig);
            if (locked) return Result(item, PlacementState.Research);
            if (!def.IsValidPlaceLocation(def.BuildingPreview, item.Cell, item.Orientation, out var failure))
            {
                item.Detail = string.IsNullOrWhiteSpace(failure) ? null : STRINGS.UI.StripLinkFormatting(failure);
                return Result(item, PlacementState.Blocked);
            }
            if (materials && item.Materials == null) return Result(item, PlacementState.Material);
            return Result(item, PlacementState.Ready);
        }

        private static Placement Site(Placement item, string detail, bool reselect = false, int? cell = null)
        {
            item.ReselectAnchor = reselect;
            if (cell.HasValue) item.ConflictCells = new[] { cell.Value };
            return Result(item, PlacementState.Blocked, detail);
        }

        private static int WashDirection(PlacedPlan plan, Entry entry)
        {
            int direction = entry.WashDirection.Value;
            return plan.Mirror && direction is 1 or 2 ? 3 - direction : direction;
        }

        private static int Connections(PlacedPlan plan, Entry entry)
        {
            int flags = entry.Connections.Value;
            return plan.Mirror ? (flags & 12) | ((flags & 1) << 1) | ((flags & 2) >> 1) : flags;
        }

        private static void CheckExistingConnections(PlacedPlan plan, List<Placement> items)
        {
            var built = new HashSet<(int cell, ObjectLayer layer)>(items.Where(p => p.Entry.Connections.HasValue &&
                p.State == PlacementState.Built).Select(p => (p.Cell, p.Def.ObjectLayer)));
            foreach (var item in items.Where(p => p.Entry.Connections.HasValue && p.State is PlacementState.Built or PlacementState.Queued))
            {
                var layer = item.Def.ObjectLayer;
                var graph = Grid.Objects[item.Cell, (int)layer]?.GetComponent<KAnimGraphTileVisualizer>();
                if (graph == null) continue;
                int actual = (int)(graph.connectionManager?.GetConnections(item.Cell, item.State == PlacementState.Built) ??
                    graph.Connections);
                int expected = Connections(plan, item.Entry);
                if (actual == expected) continue;
                var xy = Grid.CellToXY(item.Cell);
                int inside = 0;
                if (built.Contains((Cell(xy.x - 1, xy.y), layer))) inside |= 1;
                if (built.Contains((Cell(xy.x + 1, xy.y), layer))) inside |= 2;
                if (built.Contains((Cell(xy.x, xy.y + 1), layer))) inside |= 4;
                if (built.Contains((Cell(xy.x, xy.y - 1), layer))) inside |= 8;
                if (BuildProgress.HasConnectionConflict(actual, expected, inside, item.State == PlacementState.Built))
                    Result(item, PlacementState.Blocked, "已有管线与蓝图的内部连接不同，请检查原版管线覆盖图");
            }
        }

        private static Placement Result(Placement item, PlacementState state, string detail = null)
        {
            item.State = state;
            if (detail != null) item.Detail = detail;
            return item;
        }

        private static bool Collect(HashSet<GameObject> objects, int cell, ObjectLayer layer, BuildingDef def)
        {
            if (layer == ObjectLayer.NumLayers) return false;
            var obj = Grid.Objects[cell, (int)layer];
            if (obj == null || obj.GetComponent<BuildingPreview>() != null) return false;
            if (!obj.HasTag(GameTags.BlockBuildOverPlantFeature) &&
                (Uprootable.CanUproot(obj) && !def.PreventBuildOverPlants ||
                 Grid.Solid[cell] && !Grid.Foundation[cell] && obj.GetComponent<BasicForagePlantPlanted>() != null)) return false;
            objects.Add(obj);
            return true;
        }

        internal static bool IsUtility(BuildingDef def)
        {
            switch (def.ObjectLayer)
            {
                case ObjectLayer.Wire: case ObjectLayer.WireTile: case ObjectLayer.WireConnectors:
                case ObjectLayer.GasConduit: case ObjectLayer.GasConduitConnection:
                case ObjectLayer.LiquidConduit: case ObjectLayer.LiquidConduitConnection:
                case ObjectLayer.SolidConduit: case ObjectLayer.SolidConduitConnection:
                case ObjectLayer.LogicWire: case ObjectLayer.LogicGate:
                case ObjectLayer.TravelTube: case ObjectLayer.TravelTubeConnection:
                    return true;
                default: return false;
            }
        }

        internal static bool ResolveGeometry(PlacedPlan plan, Entry entry, BuildingDef def, out int cell, out Orientation orientation)
        {
            orientation = (Orientation)entry.Orientation;
            int x = entry.X;
            if (plan.Mirror)
            {
                x = -x;
                // Use the reflected orientation when the building permits it. Otherwise reflect the footprint anchor.
                if (def.PermittedRotations == PermittedRotations.FlipH)
                    orientation = orientation == Orientation.FlipH ? Orientation.Neutral : Orientation.FlipH;
                else if ((def.PrefabID == "LiquidConduitBridge" || def.PrefabID == "GasFilter") &&
                         orientation is Orientation.Neutral or Orientation.R180)
                    orientation = orientation == Orientation.Neutral ? Orientation.R180 : Orientation.Neutral;
                else if (def.PermittedRotations == PermittedRotations.R360)
                {
                    if (orientation == Orientation.R90) orientation = Orientation.R270;
                    else if (orientation == Orientation.R270) orientation = Orientation.R90;
                }
                var old = def.PlacementOffsets.Select(offset => Rotatable.GetRotatedCellOffset(offset, (Orientation)entry.Orientation)).ToArray();
                var targetOrientation = orientation; int min = def.PlacementOffsets.Min(offset => Rotatable.GetRotatedCellOffset(offset, targetOrientation).x);
                x -= old.Max(offset => offset.x) + min;
            }
            cell = Cell(plan.X + x, plan.Y + entry.Y);
            return orientation == Orientation.Neutral || orientation == Orientation.R90 || orientation == Orientation.R180 ||
                   orientation == Orientation.R270 || orientation == Orientation.FlipH || orientation == Orientation.FlipV;

        }

        internal static string Group(Entry entry, BuildingDef def, int i)
        {
            string group = entry.Id == "Tile" || entry.Id == "Ladder" ? "地砖和梯子" :
                entry.Id == "InsulationTile" ? "隔热墙" : IsUtility(def) ? "管线" : "门和设备";
            return group + " · " + def.MaterialCategory[i];
        }

        internal static string GroupKey(Entry entry, BuildingDef def, int i) => "group/" + Group(entry, def, i);
        internal static string ZoneKey(Entry entry, BuildingDef def, int i) => "zone/" + entry.Zone + "/" + Group(entry, def, i);
        internal static string ItemKey(Entry entry, int i) => "item/" + entry.Id + "/" + entry.X + "/" + entry.Y + "/" + i;

        private static Tag[] ResolveMaterials(PlacedPlan plan, Placement item, Dictionary<string, List<Tag>> cache)
        {
            var entry = item.Entry;
            var def = item.Def;
            var materials = new Tag[def.MaterialCategory.Length];
            if (materials.Length == 0) return null;
            var inventory = ClusterManager.Instance.activeWorld.worldInventory;
            for (int i = 0; i < materials.Length; i++)
            {
                if (!cache.TryGetValue(def.MaterialCategory[i], out var options))
                {
                    options = ValidMaterials(def.MaterialCategory[i]).OrderByDescending(tag => inventory.GetAmount(tag, true))
                        .ThenBy(tag => tag.Name, StringComparer.Ordinal).ToList();
                    cache.Add(def.MaterialCategory[i], options);
                }
                if (i == 0 && options.Any(tag => ElementLoader.GetElement(tag) == null))
                    options = options.Where(tag => ElementLoader.GetElement(tag) != null).ToList();
                plan.Materials.TryGetValue(ItemKey(entry, i), out string chosen);
                if (chosen == null) plan.Materials.TryGetValue(ZoneKey(entry, def, i), out chosen);
                if (chosen == null) plan.Materials.TryGetValue(GroupKey(entry, def, i), out chosen);
                bool overrideChosen = chosen != null;
                if (!overrideChosen && i < entry.Materials.Length) chosen = entry.Materials[i];
                if (!string.IsNullOrEmpty(chosen))
                {
                    var exact = options.Find(tag => tag.Name == chosen);
                    if (exact.IsValid) { materials[i] = exact; continue; }
                    if (overrideChosen)
                    {
                        item.MaterialDetail = $"材料 {new Tag(chosen).ProperName()} 不适用于当前配方，请重新选择";
                        return null;
                    }
                }

                var discovered = options.Find(tag => inventory.GetAmount(tag, false) > 0 || DiscoveredResources.Instance.IsDiscovered(tag));
                var legacyMatch = chosen == null ? default : options.Find(tag => tag.Name == "AIO_" + chosen + "Gasket");
                var material = legacyMatch.IsValid ? legacyMatch : discovered.IsValid ? discovered : options.FirstOrDefault();
                if (!material.IsValid)
                {
                    item.MaterialDetail = $"当前配方没有可用的材料类别 {def.MaterialCategory[i]}";
                    return null;
                }
                if (chosen != null)
                {
                    item.MaterialSubstitutions ??= new List<string>();
                    item.MaterialSubstitutions.Add($"{new Tag(chosen).ProperName()} → {material.ProperName()}");
                }
                materials[i] = material;
            }
            return materials;
        }

        internal static List<Tag> ValidMaterials(string category) =>
            MaterialSelector.GetValidMaterials(new Tag(category), true).Distinct().ToList();

        internal static int Stage(Entry entry) => entry.Stage >= 0 ? entry.Stage : entry.Frame ? 0 : 1;

        internal static int ConstructionPriority(Placement item) =>
            item.Entry.Id is "Outhouse" or "WashBasin" or "Bed" or "MineralDeoxidizer" or "ManualGenerator" or "Battery" ? 0 :
                IsPlacementFoundation(item.Def) ? 1 : 2;

        internal static int NextStage(IEnumerable<Placement> items) =>
            BuildProgress.Next(items.Select(item => (Stage(item.Entry), item.State == PlacementState.Built)));

        internal static List<(Tag tag, float required, float available)> MaterialNeeds(IEnumerable<Placement> entries)
        {
            var inventory = ClusterManager.Instance.activeWorld.worldInventory;
            return entries.Where(p => p.Def != null && p.Materials != null &&
                    p.State is not (PlacementState.Built or PlacementState.Queued or PlacementState.Missing))
                .SelectMany(p => p.Materials.Select((tag, i) => (tag, amount: p.Def.Mass[i])))
                .GroupBy(p => p.tag)
                .Select(p => (p.Key, p.Sum(x => x.amount), inventory.GetAmount(p.Key, false)))
                .ToList();
        }

        internal static bool CanBuildAll(List<Placement> items) => CanBuildAll(items, MaterialNeeds(items));

        internal static bool CanBuildAll(List<Placement> items, List<(Tag tag, float required, float available)> stock) =>
            items.Count > 0 &&
            items.All(p => p.State is PlacementState.Built or PlacementState.Queued ||
                (p.State is PlacementState.Ready or PlacementState.Dig) && !p.Locked && p.Materials != null) &&
            stock.All(p => BuildProgress.Shortfall(p.required, p.available) < 0.01f);

        internal static string QueueStage(PlacedPlan plan, List<Placement> items, int stage)
        {
            var excavation = new HashSet<int>(items.Where(p => p.State == PlacementState.Dig && !p.Locked && p.Materials != null)
                .SelectMany(p => p.Cells));
            foreach (var (x, y) in BuildProgress.Clearance(plan.Blueprint, plan.ExcludedZones, stage, plan.PendingZone))
                excavation.Add(Cell(plan.X + (plan.Mirror ? -x : x), plan.Y + y));
            int digs = 0;
            foreach (int cell in excavation)
                if (CanDig(cell) && PlaceDig(plan, cell, Math.Max(5, 8 - stage))) digs++;

            var available = items.Where(p => !p.Entry.SealLast || items.All(other =>
                other.Entry.Zone != p.Entry.Zone || other.Entry.Frame || other.State == PlacementState.Built));
            int queued = QueueItems(plan, available, priority: Math.Max(5, 8 - stage));
            int waiting = items.Count(p => p.State != PlacementState.Built && p.State != PlacementState.Queued) - queued;
            return $"已下单 {queued} 项，已安排挖掘 {digs} 格，{Math.Max(0, waiting)} 项待就绪。";
        }

        private static int QueueItems(PlacedPlan plan, IEnumerable<Placement> items, int priority)
        {
            int queued = 0;
            var inventory = ClusterManager.Instance.activeWorld.worldInventory;
            var budget = new Dictionary<Tag, float>();
            var placedUtilities = new List<(Placement item, GameObject go)>();
            foreach (var item in items.Where(p => p.State == PlacementState.Ready).OrderBy(ConstructionPriority))
            {
                var costs = item.Materials.Select((tag, i) => (tag, mass: item.Def.Mass[i]))
                    .GroupBy(x => x.tag).Select(g => (tag: g.Key, mass: g.Sum(x => x.mass))).ToArray();
                foreach (var (tag, _) in costs)
                    if (!budget.ContainsKey(tag)) budget[tag] = inventory.GetAmount(tag, false);
                if (costs.Any(x => BuildProgress.Shortfall(x.mass, budget[x.tag]) >= 0.01f)) continue;
                if (!item.Def.IsValidPlaceLocation(item.Def.BuildingPreview, item.Cell, item.Orientation, out _)) continue;
                var go = item.Def.TryPlace(item.Def.BuildingPreview, Grid.CellToPosCBC(item.Cell, Grid.SceneLayer.Building),
                    item.Orientation, item.Materials);
                if (go == null) continue;
                foreach (var (tag, mass) in costs) budget[tag] -= mass;
                go.AddOrGet<PlannerOrder>().PlanId = plan.Id;
                go.GetComponent<Prioritizable>()?.SetMasterPriority(new PrioritySetting(PriorityScreen.PriorityClass.basic, priority));
                if (item.Entry.WashDirection.HasValue)
                    go.AddOrGet<PendingWashDirection>().Direction = WashDirection(plan, item.Entry);
                if (item.Entry.Connections.HasValue) placedUtilities.Add((item, go));
                queued++;
            }
            foreach (var (item, go) in placedUtilities)
            {
                var manager = UtilityManager(go, item.Def);
                if (manager == null) continue;
                var graph = go.GetComponent<KAnimGraphTileVisualizer>();
                if (graph != null) graph.UpdateConnections((UtilityConnections)Connections(plan, item.Entry));
            }

            return queued;
        }

        private static bool CanDig(int cell)
        {
            if (!InWorld(cell) || !Grid.IsVisible(cell) || !Grid.IsValidBuildingCell(cell) || !Grid.Solid[cell] ||
                Grid.Foundation[cell] || Grid.Element[cell].hardness == byte.MaxValue ||
                Grid.Objects[cell, (int)ObjectLayer.DigPlacer] != null) return false;
            for (int i = 0; i < (int)ObjectLayer.NumLayers; i++)
                if (Grid.Objects[cell, i]?.GetComponent<Constructable>() != null) return false;
            return true;
        }

        private static bool PlaceDig(PlacedPlan plan, int cell, int priority)
        {
            var prefab = Assets.TryGetPrefab(new Tag("DigPlacer"));
            if (prefab == null) return false;
            var position = Grid.CellToPosCBC(cell, Grid.SceneLayer.Move) + new Vector3(0, 0, -0.15f);
            var go = GameUtil.KInstantiate(prefab, position, Grid.SceneLayer.Move);
            go.GetComponent<Diggable>().digTypeFlags = 1;
            go.AddOrGet<PlannerOrder>().PlanId = plan.Id;
            go.SetActive(true);
            go.GetComponent<Prioritizable>()?.SetMasterPriority(new PrioritySetting(PriorityScreen.PriorityClass.basic, priority));
            return true;
        }

        private static bool IsPlacementFoundation(BuildingDef def) => def != null &&
            (def.BuildLocationRule == BuildLocationRule.Tile || def.ObjectLayer == ObjectLayer.LadderTile);

        internal static IUtilityNetworkMgr UtilityManager(GameObject go, BuildingDef def)
        {
            if (go.TryGetComponent(out Conduit conduit)) return conduit.GetNetworkManager();
            if (go.TryGetComponent(out Wire wire)) return wire.GetNetworkManager();
            if (go.TryGetComponent(out LogicWire logic)) return logic.GetNetworkManager();
            switch (def.ObjectLayer)
            {
                case ObjectLayer.LiquidConduit: return Game.Instance.liquidConduitSystem;
                case ObjectLayer.GasConduit: return Game.Instance.gasConduitSystem; case ObjectLayer.SolidConduit: return Game.Instance.solidConduitSystem; case ObjectLayer.TravelTube: return Game.Instance.travelTubeSystem;
                case ObjectLayer.Wire: return Game.Instance.electricalConduitSystem;
                case ObjectLayer.LogicWire: return Game.Instance.logicCircuitSystem;
                default: return null;
            }
        }
    }
}
