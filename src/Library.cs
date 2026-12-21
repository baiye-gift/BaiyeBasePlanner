using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace BaiyeBasePlanner
{
    internal static class Library
    {
        private static string Folder => Path.Combine(Util.RootFolder(), "BaiyeBasePlanner");

        internal static IEnumerable<Blueprint> Read()
        {
            if (!Directory.Exists(Folder)) yield break;
            foreach (string file in Directory.EnumerateFiles(Folder, "*.json").OrderBy(x => x))
            {
                Blueprint map;
                try
                {
                    if (new FileInfo(file).Length > 12_000_000) continue;
                    map = JsonConvert.DeserializeObject<Blueprint>(File.ReadAllText(file));
                    if (map == null) continue;
                    map.Validate();
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[BaiyeBasePlanner] 设计图读取失败 " + e.Message);
                    continue;
                }
                yield return map;
            }
        }

        internal static void Save(Blueprint map)
        {
            map.Validate();
            Directory.CreateDirectory(Folder);
            var file = Path.Combine(Folder, Guid.NewGuid().ToString("N"));
            File.WriteAllText(file + ".tmp", JsonConvert.SerializeObject(map, Formatting.Indented));
            File.Move(file + ".tmp", file + ".json");
        }

        internal static Blueprint Capture(string name, RectInt area, Vector2Int center, bool utilities, IReadOnlyList<PlacedPlan> plans)
        {
            var map = new Blueprint { Name = name.Trim(), Description = $"自存设计图 · {area.width} × {area.height} 格" };
            foreach (var plan in plans.Where(plan => plan.World == GameBlueprint.World))
            {
                for (int i = 0; i < plan.Blueprint.Zones.Count; i++)
                {
                    if (plan.ExcludedZones.Contains(i)) continue;
                    var old = plan.Blueprint.Zones[i];
                    int x = plan.X + (plan.Mirror ? -old.X - old.Width + 1 : old.X);
                    int y = plan.Y + old.Y;
                    if (!area.Contains(new Vector2Int(x, y)) || !area.Contains(new Vector2Int(x + old.Width - 1, y + old.Height - 1))) continue;
                    map.Zones.Add(new Zone { Name = old.Name, Note = old.Note, X = x - center.x, Y = y - center.y, Width = old.Width, Height = old.Height, MinimumTemperature = old.MinimumTemperature, MaximumTemperature = old.MaximumTemperature });
                }
            }

            var found = new HashSet<BuildingComplete>();
            for (int y = area.yMin; y < area.yMax; y++)
                for (int x = area.xMin; x < area.xMax; x++)
                {
                    int cell = GameBlueprint.Cell(x, y);
                    if (!GameBlueprint.InWorld(cell)) continue;
                    for (int layer = 0; layer < (int)ObjectLayer.NumLayers; layer++)
                    {
                        var obj = Grid.Objects[cell, layer];
                        if (obj != null && obj.TryGetComponent(out BuildingComplete built))
                            found.Add(built);
                    }
                }

            foreach (var built in found.OrderBy(x => x.GetCell()).ThenBy(x => x.Def.PrefabID))
            {
                if (built.GetComponent<Deconstructable>() == null || !built.GetComponent<Deconstructable>().allowDeconstruction ||
                    built.Def.BuildingUnderConstruction == null || built.GetComponent<BuildingHP>() == null ||
                    (!utilities && GameBlueprint.IsUtility(built.Def))) continue;
                if (built.PlacementCells.Any(cell => !GameBlueprint.InWorld(cell) ||
                    !area.Contains(new Vector2Int(Grid.CellToXY(cell).x, Grid.CellToXY(cell).y)))) continue;
                var xy = Grid.CellToXY(built.GetCell());
                var materials = built.GetComponent<Deconstructable>().constructionElements;
                if (materials == null || materials.Length == 0) materials = new[] { built.primaryElement.Element.tag };
                int x = xy.x - center.x;
                int y = xy.y - center.y;
                var dir = built.GetComponent<DirectionControl>();
                var graph = built.GetComponent<KAnimGraphTileVisualizer>();
                int? connections = null;
                if (graph != null && GameBlueprint.UtilityManager(built.gameObject, built.Def) != null)
                {
                    int flags = (int)graph.Connections;
                    if (xy.x == area.xMin) flags &= ~1;
                    if (xy.x == area.xMax - 1) flags &= ~2;
                    if (xy.y == area.yMin) flags &= ~8;
                    if (xy.y == area.yMax - 1) flags &= ~4;
                    connections = flags;
                }
                map.Entries.Add(new Entry
                {
                    Id = built.Def.PrefabID, X = x, Y = y, Zone = map.Zones.FindIndex(z => z.Contains(x, y, false)),
                    Orientation = (int)built.Orientation, Materials = materials.Select(tag => tag.Name).ToArray(),
                    Frame = built.Def.BuildLocationRule == BuildLocationRule.Tile || built.Def.ObjectLayer == ObjectLayer.LadderTile,
                    WashDirection = dir == null ? null : (int?)dir.allowedDirection, Connections = connections
                });
            }
            return map;
        }
    }
}
