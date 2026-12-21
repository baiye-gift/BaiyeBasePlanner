using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BaiyeBasePlanner
{
    public sealed class PlannerTool : InterfaceTool
    {
        internal Mode Mode { get; private set; }
        internal Blueprint Selected { get; private set; }
        internal PlacedPlan Active { get; private set; }
        internal List<Blueprint> Saved { get; private set; } = new List<Blueprint>();
        internal readonly Dictionary<int, int> Variants = new Dictionary<int, int>();
        internal readonly Dictionary<string, string> MaterialChoices = new Dictionary<string, string>();
        internal bool Mirror, IncludeUtilities = true;
        internal bool Frozen { get; private set; }
        internal int FocusZone = -1;
        internal Vector2Int? DragStart { get; private set; }
        internal Vector2Int Cursor { get; private set; }
        internal RectInt? CaptureArea { get; private set; }
        internal string Status { get; private set; }
        private Vector2Int captureCenter;
        private Vector2Int? firstCaptureCorner;
        private PlannerPanel panel;
        private int world;
        private bool showPinnedPreview;
        internal bool Editing { get; private set; }
        internal PlacedPlan VisiblePlan => ClusterManager.Instance != null && (Editing || showPinnedPreview) ?
            PlannerSession.VisiblePlan(Mode, Active, Frozen, Editing, GameBlueprint.World) : null;

        internal PlannerSave Save => SaveGame.Instance == null ? null : SaveGame.Instance.GetComponent<PlannerSave>();
        internal IEnumerable<PlacedPlan> WorldPlans => (Save?.Plans ?? new List<PlacedPlan>()).Where(x => x.World == GameBlueprint.World);

        protected override void OnActivateTool()
        {
            base.OnActivateTool();
            var ui = GameScreenManager.Instance?.GetParent(GameScreenManager.UIRenderTarget.ScreenSpaceOverlay);
            if (ui == null || ToolMenu.Instance == null || ClusterManager.Instance == null) return;
            Editing = true;
            showPinnedPreview = true;
            world = GameBlueprint.World;
            if (panel == null)
            {
                var host = new GameObject("Baiye Base Planner UI", typeof(RectTransform));
                host.transform.SetParent(ui.transform, false);
                panel = host.AddComponent<PlannerPanel>();
                panel.Initialize(this);
                ReloadLibrary();
            }
            if (PlannerSession.CanResume(Mode, Active, world))
            {
                RenderPanel();
                return;
            }
            Back();
        }

        protected override void OnDeactivateTool(InterfaceTool newTool)
        {
            Editing = false;
            DragStart = null;
            CaptureArea = null;
            firstCaptureCorner = null;
            panel?.Suspend();
        }

        internal void Close()
        {
            showPinnedPreview = false;
            SelectTool.Instance.Activate();
        }

        internal void SuspendForCleanup() => SelectTool.Instance.Activate();

        protected override void OnCleanUp()
        {
            if (panel != null)
            {
                panel.gameObject.SetActive(false);
                Destroy(panel.gameObject);
            }
            base.OnCleanUp();
        }

        public override bool ShowHoverUI() => false;

        internal void ReloadLibrary()
        {
            try { Saved = Library.Read().ToList(); }
            catch (Exception e) { Status = "图纸库读取失败 " + e.Message; }
        }

        internal void Pick(Blueprint blueprint, bool render = true)
        {
            Selected = blueprint;
            Variants.Clear();
            MaterialChoices.Clear();
            Mirror = false;
            FocusZone = -1;
            Status = "";
            if (render) RenderPanel();
        }

        internal void SetVariant(int zone, int variant)
        {
            Variants[zone] = variant;
            MaterialChoices.Clear();
            RenderPanel();
        }

        internal Blueprint EffectiveBlueprint() => Selected == null ? null : Modules.Customize(Selected, Variants);

        internal void BeginPlacement()
        {
            if (Selected == null || Save == null) return;
            var map = EffectiveBlueprint();
            Active = new PlacedPlan { Blueprint = map, World = world, Mirror = Mirror, Materials = new Dictionary<string, string>(MaterialChoices) };
            Mode = Mode.Place;
            Frozen = false;
            Status = "";
            SetAnchor(Cursor);
            RenderPanel();
        }

        private void SetAnchor(Vector2Int position)
        {
            Active.X = position.x;
            Active.Y = position.y;
        }

        internal void KeepPlan()
        {
            if (!Frozen || Active == null || Save == null || Active.World != GameBlueprint.World) return;
            Save.Plans.Add(Active);
            Save.WritePlans();
            Status = "已保留分区规划。";
            Mode = Mode.Zones;
            RenderPanel();
        }

        internal void MoveAnchor()
        {
            Frozen = false;
            Status = "";
            RenderPanel();
        }

        internal void BeginCapture()
        {
            Mode = Mode.Capture;
            DragStart = null;
            CaptureArea = null;
            firstCaptureCorner = null;
            Status = "";
            RenderPanel();
        }

        internal bool SaveCapture(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || !CaptureArea.HasValue)
            {
                Status = "请给图纸起个名字。";
                RenderPanel();
                return false;
            }
            try
            {
                var map = Library.Capture(name, CaptureArea.Value, captureCenter, IncludeUtilities, Save?.Plans ?? new List<PlacedPlan>());
                if (map.Entries.Count == 0) { Status = "选区中没有完整可复建的已完工建筑。"; RenderPanel(); return false; }
                Library.Save(map);
                ReloadLibrary();
                Pick(map, false);
                Status = $"已保存 {map.Entries.Count} 项建筑与 {map.Zones.Count} 个分区。";
                Mode = Mode.Library;
                panel?.ShowSavedLibrary();
                RenderPanel();
                return true;
            }
            catch (Exception e) { Status = "设计图保存失败 " + e.Message; RenderPanel(); return false; }
        }

        internal void ShowZones(PlacedPlan plan = null)
        {
            Mode = Mode.Zones;
            Active = plan ?? WorldPlans.LastOrDefault();
            FocusZone = -1;
            Status = "";
            panel?.ResetPage();
            RenderPanel();
        }

        internal void RenameZone(string name)
        {
            if (Active == null || FocusZone < 0 || string.IsNullOrWhiteSpace(name)) return;
            Active.Blueprint.Zones[FocusZone].Name = name.Trim();
            Save?.WritePlans();
            RenderPanel();
        }

        internal void QueueZone()
        {
            if (Active == null) return;
            if (FocusZone < 0) return;
            if (Active.BuildAll || Active.PendingStage >= 0)
            {
                Status = "当前已有施工安排。可在施工计划中暂停，再改为指定房间。";
                RenderPanel();
                return;
            }
            var items = GameBlueprint.Inspect(Active).Where(p => p.Entry.Zone == FocusZone).ToList();
            int stage = GameBlueprint.NextStage(items);
            if (stage < 0)
            {
                Status = "该分区的施工项目已完成。";
            }
            else
            {
                Active.PendingZone = FocusZone;
                Active.PendingStage = stage;
                Status = GameBlueprint.QueueStage(Active, items.Where(p => GameBlueprint.Stage(p.Entry) == stage).ToList(), stage);
                Save?.WritePlans();
            }
            RenderPanel();
        }

        internal void Forget()
        {
            if (Active == null || Save == null) return;
            Save.Plans.Remove(Active);
            Save.WritePlans();
            ShowZones();
        }

        internal void Back()
        {
            Mode = Mode.Library;
            Frozen = false;
            DragStart = null;
            CaptureArea = null;
            firstCaptureCorner = null;
            Active = null;
            Status = "";
            RenderPanel();
        }

        internal bool PointerOverPanel() => panel != null && panel.PointerOver();

        internal void StartBuild(bool all)
        {
            if (Active == null || Active.World != GameBlueprint.World || Save == null) return;
            var items = GameBlueprint.Inspect(Active);
            if (all && !GameBlueprint.CanBuildAll(items))
            {
                Status = "还有前置条件未满足。请打开「模块」查看。";
                RenderPanel();
                return;
            }
            int stage = GameBlueprint.NextStage(items);
            if (stage < 0) return;
            if (!Save.Plans.Contains(Active)) Save.Plans.Add(Active);
            Active.BuildAll = all;
            Active.PendingStage = stage;
            Active.PendingZone = -1;
            Status = GameBlueprint.QueueStage(Active, items.Where(x => GameBlueprint.Stage(x.Entry) == stage).ToList(), stage);
            Save.WritePlans();
            Mode = Mode.Zones;
            FocusZone = -1;
            RenderPanel();
        }

        internal void ShowOrderCancelled(PlacedPlan plan)
        {
            if (Active != plan) return;
            Status = "已取消原版订单并暂停后续下单。需要继续时可在施工计划中恢复。";
            RenderPanel();
        }

        internal void PauseBuild()
        {
            if (Active == null) return;
            Active.BuildAll = false;
            Active.PendingStage = -1;
            Active.PendingZone = -1;
            Save?.WritePlans();
            Status = "已停止后续下单，地图上的施工单仍可用原版取消工具处理。";
            RenderPanel();
        }

        private static readonly System.Action<Research, Tech> AppendResearch =
            HarmonyLib.AccessTools.MethodDelegate<System.Action<Research, Tech>>(
                HarmonyLib.AccessTools.Method(typeof(Research), "AddTechToQueue"));

        internal void QueueResearch(Tech tech)
        {
            var research = Research.Instance;
            if (research == null || tech.IsComplete()) return;
            AppendResearch(research, tech);
            research.SetActiveResearch(tech, clearQueue: false);
            Status = "已加入研究队列 · " + tech.Name;
            RenderPanel();
        }

        internal IEnumerable<string> MissingResearchStations(IEnumerable<Tech> technologies)
        {
            var needed = new HashSet<string>();
            var visited = new HashSet<Tech>();
            foreach (var tech in technologies) Visit(tech);
            var built = new HashSet<string>();
            foreach (IResearchCenter center in Components.ResearchCenters.Items)
                if (center is KMonoBehaviour component && GameBlueprint.InWorld(Grid.PosToCell(component)))
                    built.Add(center.GetResearchType());
            foreach (string id in needed.Except(built))
            {
                var station = Assets.BuildingDefs.FirstOrDefault(def => def.BuildingComplete != null &&
                    def.BuildingComplete.GetComponents<KMonoBehaviour>().OfType<IResearchCenter>()
                        .Any(center => center.GetResearchType() == id));
                yield return STRINGS.UI.StripLinkFormatting(station?.Name.ToString() ?? id);
            }

            void Visit(Tech tech)
            {
                if (tech == null || !visited.Add(tech) || tech.IsComplete()) return;
                foreach (var cost in tech.costsByResearchTypeID.Where(x => x.Value > 0)) needed.Add(cost.Key);
                foreach (var prerequisite in tech.requiredTech) Visit(prerequisite);
            }
        }

        internal void RenderPanel() => panel?.Refresh();

        public override void OnMouseMove(Vector3 cursorPos)
        {
            if (panel == null || PlannerPanel.ShouldYieldToGame()) return;
            int cell = Grid.PosToCell(cursorPos);
            if (!GameBlueprint.InWorld(cell)) return;
            var xy = Grid.CellToXY(cell);
            var position = new Vector2Int(xy.x, xy.y);
            if (position == Cursor) return;
            Cursor = position;
            if (Mode == Mode.Place && !Frozen) SetAnchor(Cursor);
        }

        public override void OnLeftClickDown(Vector3 cursorPos)
        {
            if (panel == null || PlannerPanel.ShouldYieldToGame() || !GameBlueprint.InWorld(Grid.PosToCell(cursorPos))) return;
            OnMouseMove(cursorPos);
            if (Mode == Mode.Place && !Frozen)
            {
                Frozen = true;
                SetAnchor(Cursor);
                RenderPanel();
            }
            else if (Mode == Mode.Capture)
            {
                if (firstCaptureCorner.HasValue)
                {
                    SetCaptureArea(firstCaptureCorner.Value, Cursor);
                    return;
                }
                DragStart = Cursor;
            }
            else if (Mode == Mode.CaptureCenter && CaptureArea.HasValue && CaptureArea.Value.Contains(Cursor))
            {
                captureCenter = Cursor;
                Mode = Mode.Name;
                RenderPanel();
            }
            else if (Mode == Mode.Zones || Mode == Mode.Place && Frozen)
            {
                var plan = Active;
                if (plan != null)
                {
                    int zone = plan.Blueprint.Zones.FindIndex(z => z.Contains(Cursor.x - plan.X, Cursor.y - plan.Y, plan.Mirror));
                    if (zone >= 0 && !plan.ExcludedZones.Contains(zone)) panel.OpenModule(zone);
                }
            }
        }

        public override void OnLeftClickUp(Vector3 cursorPos)
        {
            if (Mode != Mode.Capture || !DragStart.HasValue) return;
            if (!GameBlueprint.InWorld(Grid.PosToCell(cursorPos))) { DragStart = null; return; }
            OnMouseMove(cursorPos);
            var start = DragStart.Value;
            DragStart = null;
            if (start == Cursor)
            {
                firstCaptureCorner = start;
                Status = "已选第一角。再点对角完成选区。";
                RenderPanel();
                return;
            }
            SetCaptureArea(start, Cursor);
        }

        public override void OnRightClickDown(Vector3 cursorPos, KButtonEvent e)
        {
            if (!Editing || !e.TryConsume(Action.MouseRight)) return;
            SuspendForCleanup();
        }

        private void SetCaptureArea(Vector2Int start, Vector2Int end)
        {
            firstCaptureCorner = null;
            CaptureArea = SelectionRect(start, end);
            if (CaptureArea.Value.width > 128 || CaptureArea.Value.height > 128)
            {
                Status = "一次最多框选 128 × 128 格。";
                CaptureArea = null;
            }
            else
            {
                Mode = Mode.CaptureCenter;
                Status = "";
            }
            RenderPanel();
        }

        internal static RectInt SelectionRect(Vector2Int a, Vector2Int b) =>
            new RectInt(Math.Min(a.x, b.x), Math.Min(a.y, b.y), Math.Abs(a.x - b.x) + 1, Math.Abs(a.y - b.y) + 1);

        public override void LateUpdate()
        {
            base.LateUpdate();
            if (!Editing || panel == null || ClusterManager.Instance == null) return;
            if (world != GameBlueprint.World)
            {
                world = GameBlueprint.World;
                Back();
            }
        }
    }
}
