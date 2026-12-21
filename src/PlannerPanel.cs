using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BaiyeBasePlanner
{
    public sealed class PlannerPanel : MonoBehaviour
    {
        private static readonly Color Ink = new Color32(237, 235, 244, 255);
        private static readonly Color Muted = new Color32(191, 194, 213, 255);
        private static readonly Color Surface = new Color32(42, 44, 60, 255);
        private static readonly Color Header = new Color32(62, 65, 86, 255);
        private static readonly Color Raised = new Color32(52, 55, 74, 255);
        private static readonly Color Border = new Color32(94, 97, 121, 255);
        private static readonly Color Gold = new Color32(234, 192, 113, 255);
        private static readonly Color Fault = new Color32(238, 150, 143, 255);
        private static readonly Color Good = new Color32(155, 208, 180, 255);
        private static readonly Color Violet = new Color32(198, 176, 232, 255);
        private static readonly Color BlueprintStroke = new Color32(159, 176, 196, 144);
        private enum Page { Guide, Modules, Module, Options }
        private enum Detail { Site, Research, Materials, Dig, Use }

        private PlannerTool tool;
        private Canvas parentCanvas;
        private RectTransform mapLayer, labelLayer, panel, content, viewport, footer, section;
        private Blueprint currentFrame;
        private Rect[] frameStrips = Array.Empty<Rect>();
        private TextMeshProUGUI title, subtitle, toast;
        private ScrollRect scroll;
        private TMP_FontAsset font;
        private GuideReport report;
        private Detail mapDetail;
        private int[] mapProblemCells = Array.Empty<int>();
        private HashSet<int> mapConflictZones = new HashSet<int>();
        private Page page, previousPage;
        private Mode? previousMode;
        private Detail? detail;
        private int targetZone, targetStage, previousZone, previousStage, materialZone = -2, libraryPage;
        private bool showVariants, showSettings, allModules, showMap = true, confirmForget, suppressed;
        private float nextStatusRefresh;
        private string draftName;
        private ColorStyleSetting primaryStyle, secondaryStyle, tabStyle, quietStyle;
        private readonly List<Image> marks = new List<Image>();
        private readonly List<TextMeshProUGUI> labels = new List<TextMeshProUGUI>();
        private int markCount, labelCount;

        internal static TMP_FontAsset FindFont(ToolMenu menu)
        {
            var fonts = menu.GetComponentsInChildren<LocText>(true).Select(label => label.font)
                .Where(asset => asset != null).Distinct().ToArray();
            return fonts.FirstOrDefault(asset => asset.HasCharacter('基', true)) ?? fonts.FirstOrDefault();
        }

        internal static bool ShouldYieldToGame() => DebugHandler.HideUI ||
            GameFlowManager.Instance != null && GameFlowManager.Instance.IsGameOver() ||
            PauseScreen.Instance != null && PauseScreen.Instance.IsScreenActive() ||
            ManagementMenu.Instance != null && ManagementMenu.Instance.IsFullscreenUIActive();

        private Camera UiCamera => parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? parentCanvas.worldCamera : null;
        internal bool PointerOver() => panel != null && panel.gameObject.activeInHierarchy && !suppressed && !ShouldYieldToGame() &&
            RectTransformUtility.RectangleContainsScreenPoint(panel, KInputManager.GetMousePos(), UiCamera);

        internal void Initialize(PlannerTool owner)
        {
            tool = owner;
            font = FindFont(ToolMenu.Instance);
            parentCanvas = GetComponentInParent<Canvas>()?.rootCanvas;
            primaryStyle = Style(new Color32(108, 72, 107, 255), new Color32(132, 88, 127, 255));
            secondaryStyle = Style(Header, new Color32(82, 85, 108, 255));
            tabStyle = Style(new Color32(76, 67, 98, 255), new Color32(94, 82, 119, 255));
            quietStyle = Style(Raised, Header);

            var root = (RectTransform)transform;
            Stretch(root);
            mapLayer = Child("地图预览", root);
            Stretch(mapLayer);
            labelLayer = Child("分区标签层", mapLayer);
            Stretch(labelLayer);
            panel = Child("基地设计图侧栏", root);
            panel.anchorMin = new Vector2(1, .13f);
            panel.anchorMax = new Vector2(1, .86f);
            panel.offsetMin = new Vector2(-349, 0);
            panel.offsetMax = new Vector2(-12, 0);
            Paint(panel, Border, true);
            var surface = Child("面板底板", panel);
            Stretch(surface);
            surface.offsetMin = Vector2.one;
            surface.offsetMax = -Vector2.one;
            Paint(surface, Surface);
            var header = Band("标题栏", surface, 62, true);
            Paint(header, Header);
            Paint(Band("标题栏分隔", header, 1, false), Border);
            title = AnchoredLabel(header, "", 20, Ink, 13, 49, 24, 3);
            subtitle = AnchoredLabel(header, "", 12, Muted, 14, 49, 4, 36);
            var close = Child("关闭", header);
            close.anchorMin = close.anchorMax = new Vector2(1, .5f);
            close.anchoredPosition = new Vector2(-23, 0);
            close.sizeDelta = new Vector2(28, 28);
            BindButton(close, quietStyle, tool.Close);
            DrawCloseStroke(close, 45f);
            DrawCloseStroke(close, -45f);

            var bottom = Band("固定操作栏", surface, 67, false);
            Paint(bottom, Raised);
            Paint(Band("操作栏分隔", bottom, 1, true), Border);
            toast = AnchoredLabel(bottom, "", 12, Muted, 10, 10, 36, 3, true);
            footer = Band("主操作", bottom, 30, false);
            footer.offsetMin = new Vector2(9, 5);
            footer.offsetMax = new Vector2(-9, 35);
            Horizontal(footer, 5);
            BuildScroll(surface);
        }

        private static void DrawCloseStroke(RectTransform button, float angle)
        {
            var stroke = Child("关闭图标", button);
            stroke.sizeDelta = new Vector2(13, 2);
            stroke.localRotation = Quaternion.Euler(0, 0, angle);
            Paint(stroke, Ink);
        }

        internal void Suspend()
        {
            if (panel != null) panel.gameObject.SetActive(false);
        }

        private void BuildScroll(RectTransform surface)
        {
            var root = Child("滚动区", surface);
            Stretch(root);
            root.offsetMin = new Vector2(0, 67);
            root.offsetMax = new Vector2(0, -62);
            scroll = root.gameObject.AddComponent<ScrollRect>();
            viewport = Child("视口", root);
            Stretch(viewport);
            viewport.offsetMax = new Vector2(-7, 0);
            Paint(viewport, Color.clear, true);
            viewport.gameObject.AddComponent<RectMask2D>();
            content = Child("内容", viewport);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = Vector2.one;
            content.offsetMin = content.offsetMax = Vector2.zero;
            content.pivot = new Vector2(.5f, 1);
            Vertical(content, 6, new RectOffset(10, 5, 10, 12));
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40;
            scroll.inertia = false;

            var track = Child("滚动轨道", root);
            track.anchorMin = new Vector2(1, 0);
            track.anchorMax = Vector2.one;
            track.offsetMin = new Vector2(-7, 5);
            track.offsetMax = new Vector2(-2, -5);
            Paint(track, Surface, true);
            var slide = track.gameObject.AddComponent<Scrollbar>();
            var rail = Child("滑块轨道", track);
            Stretch(rail);
            var handle = Child("滑块", rail);
            Stretch(handle);
            slide.direction = Scrollbar.Direction.BottomToTop;
            slide.handleRect = handle;
            slide.targetGraphic = Paint(handle, Border);
            scroll.verticalScrollbar = slide;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }

        private void OnDestroy()
        {
            foreach (var style in new[] { primaryStyle, secondaryStyle, tabStyle, quietStyle })
                if (style != null) Destroy(style);
        }

        internal void OpenModule(int zone, int stage = -1)
        {
            targetZone = zone;
            targetStage = stage;
            page = Page.Module;
            detail = null;
            materialZone = -2;
            tool.FocusZone = zone;
            Refresh();
        }

        internal void ResetPage()
        {
            page = Page.Guide;
            detail = null;
            materialZone = -2;
            confirmForget = allModules = false;
            tool.FocusZone = -1;
        }

        private void SetPage(Page value)
        {
            if (page == value) return;
            page = value;
            tool.FocusZone = -1;
            detail = null;
            confirmForget = false;
            Refresh();
        }

        internal void Refresh() => Refresh(null);

        private void Refresh(GuideReport snapshot)
        {
            if (content == null) return;
            bool newMode = previousMode != tool.Mode;
            if (newMode) ResetPage();
            bool resetScroll = snapshot == null &&
                (newMode || previousPage != page || previousZone != targetZone || previousStage != targetStage);
            previousMode = tool.Mode;
            previousPage = page;
            previousZone = targetZone;
            previousStage = targetStage;
            scroll.StopMovement();
            float offset = resetScroll ? 0 : content.anchoredPosition.y;
            ClearChildren(content);
            ClearChildren(footer);
            section = content;
            report = snapshot;
            if (tool.Active != null && (tool.Mode == Mode.Zones || tool.Mode == Mode.Place && tool.Frozen))
                report ??= new GuideReport(tool, GameBlueprint.Inspect(tool.Active));
            RefreshMapDetails();
            switch (tool.Mode)
            {
                case Mode.Library: DrawLibrary(); break;
                case Mode.Place when !tool.Frozen: DrawAnchor(); break;
                case Mode.Place:
                case Mode.Zones: DrawPlan(); break;
                case Mode.Capture: DrawCapture("拖出矩形选区，或依次点击两个对角。"); break;
                case Mode.CaptureCenter: DrawCapture("点击选区内的一格作为图纸中心。"); break;
                case Mode.Name: DrawName(); break;
            }
            toast.text = !string.IsNullOrEmpty(tool.Status) ? tool.Status : tool.Mode switch
            {
                Mode.Library => "选择图纸后，放置中心点。",
                Mode.Place when !tool.Frozen => "左键选定中心点。",
                Mode.Place => "可用原版工具清理，框线和中心会保留。",
                Mode.Zones when page == Page.Module => "点击地图上的分区可切换模块。",
                Mode.Zones => "做完当前阶段，再开始下一步。",
                _ => ""
            };
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            content.anchoredPosition = new Vector2(0, Mathf.Clamp(offset, 0, Mathf.Max(0, content.rect.height - viewport.rect.height)));
        }

        private void SetTitle(string heading, string caption)
        {
            title.text = heading;
            subtitle.text = caption;
        }

        internal void UpdateZoneStatus()
        {
            if (suppressed || tool.Active == null || tool.VisiblePlan == null || PointerOver() ||
                (tool.Mode != Mode.Zones && (tool.Mode != Mode.Place || !tool.Frozen))) return;
            if (UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject?.GetComponent<TMP_InputField>()?.isFocused == true) return;
            var next = new GuideReport(tool, GameBlueprint.Inspect(tool.Active));
            if (next.Signature != report?.Signature) Refresh(next);
        }

        private void DrawLibrary()
        {
            SetTitle("基地设计图", "蓝图库");
            var tabs = Row();
            Tab(tabs, "基地", libraryPage == 0, () => SelectLibrary(0));
            Tab(tabs, "工业", libraryPage == 1, () => SelectLibrary(1));
            Tab(tabs, "我的图纸", libraryPage == 2, () => SelectLibrary(2));
            var blueprints = libraryPage == 0 ? Templates.All : libraryPage == 1 ? Industry.All : tool.Saved;
            if (blueprints.Count == 0)
            {
                Heading("还没有保存的图纸");
                Body("框选一段已完工的基地，即可保存到这里。");
                AddButton(footer, "保存现有基地", tool.BeginCapture, primaryStyle);
            }
            else
            {
                if (!blueprints.Contains(tool.Selected)) tool.Pick(blueprints[0], render: false);
                foreach (var blueprint in blueprints)
                    AddButton(section, blueprint.Name, () => { ClearLibraryOptions(); tool.Pick(blueprint); },
                        blueprint == tool.Selected ? tabStyle : quietStyle, left: true);
                var map = tool.EffectiveBlueprint();
                Card(() =>
                {
                    Heading(map.Name);
                    Body(map.Description);
                    int beds = map.Entries.Count(e => e.Id == "Bed" || e.Id == "LuxuryBed");
                    if (beds > 0) Body($"床位 {beds}  /  餐位 {map.Entries.Count(e => e.Id == "DiningTable")}");
                });
                Button(showSettings ? "−  布局选项" : "+  布局选项", () => { showSettings = !showSettings; Refresh(); });
                if (showSettings) DrawLibrarySettings(map);
                AddButton(footer, "在地图上定位", tool.BeginPlacement, primaryStyle);
            }
            if (tool.WorldPlans.Any()) Button("继续已有施工", () => tool.ShowZones());
            if (libraryPage == 2 && blueprints.Count > 0) Button("保存现有基地", tool.BeginCapture);
        }

        private void SelectLibrary(int tab)
        {
            if (libraryPage == tab) return;
            libraryPage = tab;
            ClearLibraryOptions();
            Refresh();
        }

        private void ClearLibraryOptions()
        {
            showSettings = showVariants = false;
            materialZone = -2;
            content.anchoredPosition = Vector2.zero;
        }

        internal void ShowSavedLibrary()
        {
            libraryPage = 2;
            ClearLibraryOptions();
        }

        private void DrawLibrarySettings(Blueprint map)
        {
            if (map.Entries.All(e => !e.Connections.HasValue || e.Id == "Wire") && !map.Entries.Any(e => e.Id == "ManualGenerator"))
                Button(tool.Mirror ? "左右镜像：开" : "左右镜像：关", () => { tool.Mirror = !tool.Mirror; Refresh(); });
            else
            {
                tool.Mirror = false;
                Body("这张图纸有固定接口，使用原设计方向。");
            }
            if (Templates.All.Contains(tool.Selected) && map.Zones.Any(z => Modules.Options(z.Slot).Count > 0))
            {
                Button(showVariants ? "−  房间变体" : "+  房间变体", () => { showVariants = !showVariants; Refresh(); });
                if (showVariants)
                    for (int i = 0; i < map.Zones.Count; i++)
                    {
                        int zone = i;
                        var options = Modules.Options(map.Zones[i].Slot);
                        if (options.Count == 0) continue;
                        int current = tool.Variants.TryGetValue(i, out int value) ? value : 0;
                        Button(map.Zones[i].Name + "： " + options[current], () => tool.SetVariant(zone, (current + 1) % options.Count));
                    }
            }
            Button(materialZone == -1 ? "−  通用材料" : "+  通用材料", () => { materialZone = materialZone == -1 ? -2 : -1; Refresh(); });
            if (materialZone == -1) DrawMaterials(map, tool.MaterialChoices, -1);
        }

        private void DrawAnchor()
        {
            SetTitle(tool.Active.Blueprint.Name, "放置图纸  /  1  选择中心");
            Heading("在地图上选个中心点");
            Body("移动准星观察房间轮廓，再左键确认。");
            Body("避开打印舱和水池，尽量让入口接上已有通道。");
            AddButton(footer, "返回蓝图库", tool.Back);
        }

        private void DrawCapture(string message)
        {
            bool capturing = tool.Mode == Mode.Capture;
            SetTitle("保存现有基地", capturing ? "存为图纸  /  1  选择范围" : "存为图纸  /  2  选择中心");
            Heading(capturing ? "圈出要保存的范围" : "设置图纸中心");
            Body(message);
            AddButton(footer, "返回蓝图库", tool.Back);
        }

        private void DrawName()
        {
            SetTitle("保存现有基地", "存为图纸  /  3  命名");
            Heading("给图纸起个名字");
            Body($"选区 {tool.CaptureArea.Value.width} × {tool.CaptureArea.Value.height} 格，收录已完工的建筑。");
            Input(draftName ?? "我的基地", value => draftName = value);
            Button(tool.IncludeUtilities ? "管线与自动化：保留" : "管线与自动化：跳过", () => { tool.IncludeUtilities = !tool.IncludeUtilities; Refresh(); });
            AddButton(footer, "保存图纸", () => { if (tool.SaveCapture(draftName ?? "我的基地")) draftName = null; }, primaryStyle);
            AddButton(footer, "返回蓝图库", tool.Back);
        }

        private void DrawPlan()
        {
            bool placing = tool.Mode == Mode.Place;
            SetTitle(tool.Active?.Blueprint.Name ?? "施工计划", placing ? "放置图纸  /  2  确认施工" : "基地设计图  /  施工计划");
            if (report == null)
            {
                Heading("本星体还没有施工计划");
                AddButton(footer, "返回蓝图库", tool.Back);
                return;
            }
            var tabs = Row();
            Tab(tabs, "施工", page == Page.Guide, () => SetPage(Page.Guide));
            Tab(tabs, "模块", page is Page.Modules or Page.Module, () => SetPage(Page.Modules));
            Tab(tabs, "选项", page == Page.Options, () => SetPage(Page.Options));
            switch (page)
            {
                case Page.Guide: DrawGuide(placing); break;
                case Page.Modules: DrawModules(); break;
                case Page.Module: DrawModule(placing); break;
                case Page.Options: DrawPlanOptions(placing); break;
            }
        }

        private void DrawGuide(bool placing)
        {
            var plan = tool.Active;
            int next = DisplayedStage;
            if (next < 0)
            {
                Heading("图纸施工已完成");
                Body("在「模块」中查看启用和调试说明。");
                AddButton(footer, "查看模块", () => { allModules = true; SetPage(Page.Modules); }, primaryStyle);
                if (placing) AddButton(footer, "重选中心", () => { ResetPage(); tool.MoveAnchor(); });
                return;
            }

            var phase = report.Items.Where(p => GameBlueprint.Stage(p.Entry) == next &&
                (!ScheduledZone.HasValue || p.Entry.Zone == ScheduledZone)).ToList();
            int built = phase.Count(p => p.State == PlacementState.Built);
            int queued = phase.Count(p => p.State == PlacementState.Queued);
            var active = report.At(next, ScheduledZone).ToList();
            var recommended = placing ? active.FirstOrDefault(x => x.Items.Any(p => p.ReselectAnchor)) : null;
            recommended ??= active.FirstOrDefault(x => x.Issue != GuideIssue.None);
            bool needsSite = placing && recommended?.Items.Any(p => p.ReselectAnchor) == true;
            Card(() =>
            {
                Eyebrow(PhaseLabel(next), Muted);
                Heading(PhaseName(next));
                Progress(built, queued, phase.Count);
                if (!ScheduledZone.HasValue) Body(PhaseHint(next));
            });
            if (recommended != null)
            {
                Heading("优先处理");
                ModuleCard(recommended, true);
                if (active.Count > 1)
                    Button($"查看本阶段 {active.Count} 个未完工模块", () => { allModules = false; SetPage(Page.Modules); });
            }
            else Body(queued > 0 && !phase.Any(p => p.State == PlacementState.Ready) ?
                "等复制人完成地图上的施工单。" : "当前阶段可以下单。");

            if (plan.PendingStage >= 0 || plan.BuildAll)
            {
                Body(plan.BuildAll ? "正在按顺序推进整张图纸。" : plan.PendingZone >= 0 ?
                    "现正单独施工： " + ZoneName(plan.PendingZone) : "已启用本阶段的施工安排。");
                AddButton(footer, "停止后续下单", tool.PauseBuild);
            }
            else
            {
                if (needsSite)
                {
                    AddButton(footer, "重选中心", () => { ResetPage(); tool.MoveAnchor(); }, primaryStyle);
                    Button("先为可施工项目下单", () => tool.StartBuild(false));
                }
                else if (placing && recommended?.Issue == GuideIssue.Site)
                {
                    Body("用原版工具处理后，点「基地设计图」返回这里。");
                    AddButton(footer, "暂收面板，去清理", tool.SuspendForCleanup, primaryStyle);
                    Button("先为可施工项目下单", () => tool.StartBuild(false));
                }
                else AddButton(footer, placing ? "开始引导建造" : "开始当前阶段", () => tool.StartBuild(false), primaryStyle);
                if (report.CanBuildAll) Button("全部建造", () => tool.StartBuild(true));
                else if (placing) Body("满足所有阶段条件后才会开放「全部建造」。");
                if (needsSite) return;
            }
            if (placing) AddButton(footer, "重选中心", () => { ResetPage(); tool.MoveAnchor(); });
        }

        private void DrawModules()
        {
            var scope = Row();
            Tab(scope, "当前阶段", !allModules, () => ChangeScope(false));
            Tab(scope, "全部模块", allModules, () => ChangeScope(true));
            var modules = allModules ? report.FirstForEachZone() : report.At(DisplayedStage, ScheduledZone);
            int prev = -2;
            foreach (var module in modules)
            {
                if (prev != module.Stage)
                    Eyebrow(PhaseLabel(prev = module.Stage) + "  ·  " + PhaseName(module.Stage), Muted);
                ModuleCard(module);
            }
            if (!allModules && prev == -2) Body("当前没有未完工的模块。");
            if (allModules)
                for (int i = 0; i < tool.Active.Blueprint.Zones.Count; i++)
                {
                    int zone = i;
                    if (!tool.Active.ExcludedZones.Contains(zone) && !report.ForZone(zone).Any())
                        Button(ZoneName(zone) + "  ·  预留区", () => OpenModule(zone));
                }
            AddButton(footer, "返回施工", () => SetPage(Page.Guide));
        }

        private int DisplayedStage => tool.Active.PendingStage >= 0 ? tool.Active.PendingStage : report.Current;
        private int? ScheduledZone => tool.Active.PendingStage >= 0 && tool.Active.PendingZone >= 0 ? tool.Active.PendingZone : (int?)null;

        private void ChangeScope(bool all)
        {
            allModules = all;
            content.anchoredPosition = Vector2.zero;
            Refresh();
        }

        private void DrawPlanOptions(bool placing)
        {
            Button(showMap ? "地图轮廓：开" : "地图轮廓：关", () => { showMap = !showMap; Refresh(); });
            if (placing)
            {
                Button("只保存规划", tool.KeepPlan);
                AddButton(footer, "返回蓝图库", tool.Back);
                AddButton(footer, "重选中心", () => { ResetPage(); tool.MoveAnchor(); });
                return;
            }
            foreach (var other in tool.WorldPlans.Where(p => p != tool.Active))
                Button($"切换图纸 · {other.Blueprint.Name} ({other.X},{other.Y})", () => tool.ShowZones(other));
            if (confirmForget)
            {
                Body("移除后不再自动下单；已下达的施工单仍保留。");
                Button("确认移除规划", () => { confirmForget = false; tool.Forget(); });
                Button("取消移除", () => { confirmForget = false; Refresh(); });
            }
            else Button("移除此规划", () => { confirmForget = true; Refresh(); });
            AddButton(footer, "返回蓝图库", tool.Back);
        }

        private ModuleReport DisplayedModule()
        {
            if (report == null || page != Page.Module) return null;
            var steps = report.ForZone(targetZone);
            return report.Find(targetZone, targetStage) ?? steps.FirstOrDefault(x => x.Built < x.Items.Count) ?? steps.LastOrDefault();
        }

        private Detail DisplayedDetail(ModuleReport module) => detail ?? (module == null ? Detail.Use : module.Issue switch
        {
            GuideIssue.Site or GuideIssue.MissingBuilding => Detail.Site,
            GuideIssue.Research or GuideIssue.ResearchStation => Detail.Research,
            GuideIssue.Material => Detail.Materials,
            GuideIssue.Dig => Detail.Dig,
            _ => Detail.Use
        });

        private void DrawModule(bool placing)
        {
            var plan = tool.Active;
            var zone = targetZone < 0 ? null : plan.Blueprint.Zones[targetZone];
            var steps = report.ForZone(targetZone).ToArray();
            var module = DisplayedModule();
            Button("‹  模块列表", () => SetPage(Page.Modules));
            Heading(ZoneName(targetZone));
            if (module != null)
            {
                Progress(module.Built, module.Queued, module.Items.Count);
                Eyebrow(PhaseLabel(module.Stage) + "  ·  " + PhaseName(module.Stage), Muted);
                if (steps.Length > 1)
                {
                    int i = Array.IndexOf(steps, module);
                    var nav = Row();
                    if (i > 0) AddButton(nav, "‹  上一阶段", () => OpenModule(targetZone, steps[i - 1].Stage));
                    if (i + 1 < steps.Length) AddButton(nav, "下一阶段  ›", () => OpenModule(targetZone, steps[i + 1].Stage));
                }
            }

            var current = DisplayedDetail(module);
            if (module != null)
            {
                var tabs = Row();
                DetailTab(tabs, current, Detail.Site, "场地", module.Items.Any(p => p.State is PlacementState.Blocked or PlacementState.Missing));
                DetailTab(tabs, current, Detail.Research, "研究", module.Items.Any(p => p.Locked));
                DetailTab(tabs, current, Detail.Materials, "材料", module.HasMaterialIssue);
                DetailTab(tabs, current, Detail.Dig, "开挖", module.Items.Any(p => p.State == PlacementState.Dig));
                DetailTab(tabs, current, Detail.Use, "说明", false);
            }

            switch (current)
            {
                case Detail.Site: DrawSite(module, placing); break;
                case Detail.Research: DrawResearch(module); break;
                case Detail.Materials: DrawModuleMaterials(module, placing); break;
                case Detail.Dig:
                    int digging = module.Items.Where(p => p.State == PlacementState.Dig).SelectMany(p => p.Cells).Distinct().Count();
                    Body(digging == 0 ? "本模块这一阶段无需开挖建筑占地。" :
                        $"这里有 {digging} 格建筑占地待清理。开始对应阶段后，会为符合施工条件的位置下达挖掘单。");
                    break;
                default:
                    if (zone != null)
                    {
                        Body(zone.Note);
                        int cell = GameBlueprint.Cell(plan.X + (plan.Mirror ? -zone.X : zone.X), plan.Y + zone.Y);
                        if (GameBlueprint.InWorld(cell) && Grid.IsVisible(cell))
                        {
                            var room = Game.Instance.roomProber?.GetCavityForCell(cell)?.room;
                            if (room?.roomType != null) Body("游戏识别房间 · " + room.roomType.Name);
                            if (zone.Slot == "farm" || zone.MinimumTemperature.HasValue)
                            {
                                float temperature = Grid.Temperature[cell] - 273.15f;
                                string expected = zone.MinimumTemperature.HasValue && zone.MaximumTemperature.HasValue ?
                                    $"  /  目标 {zone.MinimumTemperature:0.#}–{zone.MaximumTemperature:0.#} °C" : "";
                                Body($"参考温度 {temperature:0.#} °C" + expected,
                                    temperature < zone.MinimumTemperature || temperature > zone.MaximumTemperature ? Gold : Muted);
                            }
                        }
                    }
                    else Body("这里是不同房间共用的墙体、楼板或管线。");
                    if (module != null)
                    {
                        string equipment = string.Join("、", module.Items.Where(p => !p.Entry.Frame)
                            .GroupBy(p => p.Entry.Id).Select(g => DisplayName(g.Key) + " × " + g.Count()));
                        if (equipment.Length > 0) Body(equipment);
                    }
                    if (!placing && zone != null)
                    {
                        string updated = zone.Name;
                        Input(updated, value => updated = value);
                        Button("更新模块名称", () => tool.RenameZone(updated));
                    }
                    break;
            }

            if (zone != null || module != null) AddButton(footer, "在地图定位", () => LocateModule(zone, module), primaryStyle);
            if (!placing && zone != null && steps.Any(x => x.Built < x.Items.Count) &&
                !plan.BuildAll && plan.PendingStage < 0)
            {
                Button("单独施工此模块", tool.QueueZone);
                Body("单独施工从这个模块最早的未完工阶段开始。跨区设施请回施工页统一安排。");
            }
            if (current == Detail.Site && module?.Items.Any(p =>
                p.State == PlacementState.Blocked && !p.ReselectAnchor) == true)
                AddButton(footer, "暂收面板，去清理", tool.SuspendForCleanup);
            else AddButton(footer, "回到施工", () => SetPage(Page.Guide));
        }

        private void DrawSite(ModuleReport module, bool placing)
        {
            var problems = module.Items.Where(p => p.State is PlacementState.Blocked or PlacementState.Missing)
                .GroupBy(p => (p.Entry.Id, p.State, p.Detail)).ToArray();
            if (problems.Length == 0) Body("本模块这一阶段没有场地或建筑可用性问题。");
            foreach (var group in problems)
                Card(() =>
                {
                    Heading($"{DisplayName(group.Key.Id)} × {group.Count()}");
                    Body(group.Key.State == PlacementState.Missing ? "当前游戏或 DLC 不提供这个建筑。" :
                        string.IsNullOrWhiteSpace(group.Key.Detail) ? "请检查建筑占地、视野或地图边界。" : group.Key.Detail);
                    var cells = group.SelectMany(p => IssueCells(p, Detail.Site)).Distinct().Where(GameBlueprint.InWorld).ToArray();
                    if (cells.Length > 0)
                    {
                        int index = 0;
                        Button(cells.Length == 1 ? "定位此处" : $"逐处定位（{cells.Length} 格）", () =>
                        {
                            PanToCell(cells[index]);
                            index = (index + 1) % cells.Length;
                        });
                    }
                    if (placing && group.Any(p => p.ReselectAnchor))
                        Button("重选中心", tool.MoveAnchor);
                });
        }

        private void DrawResearch(ModuleReport module)
        {
            foreach (var station in module.Stations) Body("先建研究设施： " + station, Gold);
            var locked = module.Items.Where(p => p.Locked).ToList();
            if (locked.Count == 0) Body("本模块这一阶段无需额外研究。");
            var queue = Research.Instance?.GetResearchQueue();
            foreach (var tech in locked.Where(p => p.Research != null).GroupBy(p => p.Research).OrderBy(g => g.Key.tier))
                Card(() =>
                {
                    Heading(STRINGS.UI.StripLinkFormatting(tech.Key.Name));
                    Body("解锁 " + string.Join("、", tech.Select(p => DisplayName(p.Entry.Id)).Distinct()));
                    if (queue?.Any(x => x.tech.Id == tech.Key.Id) == true) Eyebrow("已在研究队列", Good);
                    else if (queue != null) Button("加入研究队列", () => tool.QueueResearch(tech.Key));
                });
            foreach (var item in locked.Where(p => p.Research == null).GroupBy(p => p.Entry.Id))
                Body(DisplayName(item.Key) + "尚未解锁；请查看原版建造菜单。");
        }

        private void DrawModuleMaterials(ModuleReport module, bool placing)
        {
            if (!module.HasMaterialIssue)
                Body("本模块这一阶段未发现材料缺口。");
            if (module.Materials.Count > 0)
                Body("按本星体库存和施工顺序估算。");
            foreach (var gap in module.Materials)
            {
                bool byMass = ElementLoader.GetElement(gap.tag) != null;
                string Amount(double n) => byMass ? BaiyeUnits.Mass(n) : n.ToString("0.##") + " 件";
                Card(() =>
                {
                    Heading($"{gap.tag.ProperName()}  缺 {Amount(gap.required - gap.covered)}");
                    Body($"预计可分配 {Amount(gap.covered)}  /  需要 {Amount(gap.required)}");
                    Body(string.Join("、", module.Items.Where(p => p.Materials?.Contains(gap.tag) == true &&
                        p.State is not (PlacementState.Built or PlacementState.Queued))
                        .Select(p => DisplayName(p.Entry.Id)).Distinct()));
                });
            }
            foreach (var issue in module.Items.Where(p => p.Materials == null && p.MaterialDetail != null)
                .GroupBy(p => (p.Entry.Id, p.MaterialDetail)))
                Body(DisplayName(issue.Key.Id) + "： " + issue.Key.MaterialDetail);
            foreach (var substitution in module.Items.Where(p => p.MaterialSubstitutions != null &&
                p.State is not (PlacementState.Built or PlacementState.Queued))
                .SelectMany(p => p.MaterialSubstitutions.Select(x => DisplayName(p.Entry.Id) + "： " + x)).Distinct())
                Body(substitution);
            if (!placing)
            {
                Button(materialZone == targetZone ? "−  编辑材料方案" : "+  编辑材料方案", () =>
                {
                    materialZone = materialZone == targetZone ? -2 : targetZone;
                    Refresh();
                });
                if (materialZone == targetZone) DrawMaterials(tool.Active.Blueprint, tool.Active.Materials, targetZone, filterZone: true);
            }
        }

        private string PhaseLabel(int stage) => $"阶段 {Array.IndexOf(report.Stages, stage) + 1} / {report.Stages.Length}";

        private bool IsIndustry => Industry.All.Any(x => x.Name == tool.Active.Blueprint.Name);

        private string PhaseName(int stage) => IsIndustry ? (stage == 0 ? "框架施工" : stage == 4 ? "封闭与调试" : "安装设备") :
            report.HasAuthoredStages ? BuildProgress.Names[stage] : stage == 0 ? "框架施工" : "安装设备";

        private string PhaseHint(int stage) => IsIndustry ? (stage == 0 ? "先清理施工区，保留设备运输和检修通道。" :
            "查看模块说明，确认进出管路和供电后再启用。") :
            !report.HasAuthoredStages ? "先建框架，再装设备。" : stage switch
        {
            0 => "先让复制人能进出，再建厕所和洗手设施。",
            1 => "先接起步电源，再给氧气扩散器补藻类。",
            2 => "先补床位和研究站。",
            3 => "先保证复制人的食物，然后推进高级研究。",
            _ => "按各模块的说明接通水、电和排放。"
        };

        private string ZoneName(int zone) => zone < 0 ? "共用结构" :
            (tool.Active.Blueprint.Zones[zone].Name ?? "未命名模块");

        private void ModuleCard(ModuleReport module, bool suggested = false)
        {
            string status = module.Issue switch
            {
                GuideIssue.Site => "解决占地冲突",
                GuideIssue.MissingBuilding => "缺建筑定义",
                GuideIssue.ResearchStation => "先建研究设施",
                GuideIssue.Research => "待研究解锁",
                GuideIssue.Material => "补施工材料",
                GuideIssue.Dig => "需要开挖",
                _ => module.Built == module.Items.Count ? "已完工" : module.Queued > 0 ? "施工中" : "可以下单"
            };
            if (suggested)
                status += module.Issue switch
                {
                    GuideIssue.Site => " · " + DisplayName((module.Items.FirstOrDefault(p => p.ReselectAnchor) ??
                        module.Items.First(p => p.State == PlacementState.Blocked)).Entry.Id),
                    GuideIssue.MissingBuilding => " · " + DisplayName(module.Items.First(p => p.State == PlacementState.Missing).Entry.Id),
                    GuideIssue.ResearchStation => " · " + module.Stations[0],
                    GuideIssue.Research => module.Items.FirstOrDefault(p => p.Research != null)?.Research is Tech tech ?
                        " · " + STRINGS.UI.StripLinkFormatting(tech.Name) : "",
                    GuideIssue.Material => module.Materials.Count > 0 ? " · " + module.Materials[0].tag.ProperName() : "",
                    _ => ""
                };
            var color = module.Issue switch
            {
                GuideIssue.Site or GuideIssue.MissingBuilding => Fault,
                GuideIssue.Research or GuideIssue.ResearchStation => Violet,
                GuideIssue.Material or GuideIssue.Dig => Gold,
                _ => Good
            };
            var card = Child("模块条目", section);
            card.gameObject.AddComponent<LayoutElement>().minHeight = 47;
            BindButton(card, quietStyle, () => OpenModule(module.Zone, module.Stage));
            var marker = Child("状态颜色", card);
            marker.anchorMin = Vector2.zero;
            marker.anchorMax = new Vector2(0, 1);
            marker.offsetMin = new Vector2(0, 3);
            marker.offsetMax = new Vector2(2, -3);
            Paint(marker, color);
            AnchoredLabel(card, ZoneName(module.Zone), 14, Ink, 10, 22, 20, 2);
            AnchoredLabel(card, status, 12, color, 10, 22, 2, 24);
            AnchoredLabel(card, "›", 17, Muted, 0, 8, 0, 0).alignment = TextAlignmentOptions.MidlineRight;
        }

        private void LocateModule(Zone zone, ModuleReport module)
        {
            if (CameraController.Instance == null) return;
            var plan = tool.Active;
            var kind = DisplayedDetail(module);
            int first = module == null ? Grid.InvalidCell : module.Items.Where(x => IsMapIssue(x, kind, module))
                .SelectMany(x => IssueCells(x, kind)).Where(GameBlueprint.InWorld).DefaultIfEmpty(Grid.InvalidCell).First();
            if (GameBlueprint.InWorld(first)) { PanToCell(first); return; }
            Vector2 center = zone != null ? WorldRect(plan, zone).center : new Vector2(plan.X + .5f, plan.Y + .5f);
            CameraController.Instance.SetTargetPos(new Vector3(center.x, center.y, 0), CameraController.Instance.OrthographicSize, false);
        }

        private static void PanToCell(int cell)
        {
            var camera = CameraController.Instance;
            if (camera == null || !GameBlueprint.InWorld(cell)) return;
            camera.SetTargetPos(Grid.CellToPosCBC(cell, Grid.SceneLayer.Building), camera.OrthographicSize, false);
        }

        private static IEnumerable<int> IssueCells(Placement item, Detail kind)
        {
            if (kind == Detail.Site && item.ConflictCells.Length > 0) return item.ConflictCells;
            if (item.Cells.Length > 0) return item.Cells;
            return GameBlueprint.InWorld(item.Cell) ? new[] { item.Cell } : Array.Empty<int>();
        }

        private void DetailTab(RectTransform row, Detail current, Detail value, string text, bool problem) =>
            Tab(row, text + (problem ? " ·" : ""), current == value, () =>
            {
                detail = value;
                content.anchoredPosition = Vector2.zero;
                Refresh();
            });

        private void LateUpdate()
        {
            suppressed = ShouldYieldToGame();
            bool editing = tool.Editing && !suppressed;
            if (panel.gameObject.activeSelf != editing) panel.gameObject.SetActive(editing);
            var plan = suppressed ? null : tool.VisiblePlan;
            RectInt? area = editing ? tool.CaptureArea : null;
            if (editing && tool.DragStart.HasValue) area = PlannerTool.SelectionRect(tool.DragStart.Value, tool.Cursor);
            bool draw = (plan != null || area.HasValue) && Camera.main != null;
            if (mapLayer.gameObject.activeSelf != draw) mapLayer.gameObject.SetActive(draw);
            if (editing && Time.unscaledTime >= nextStatusRefresh)
            {
                nextStatusRefresh = Time.unscaledTime + .6f;
                UpdateZoneStatus();
            }
            if (!draw) return;
            markCount = labelCount = 0;
            if (plan != null) DrawWorld(plan, tool.Mode == Mode.Place, editing);
            if (area.HasValue)
                Outline(new Rect(area.Value.x, area.Value.y, area.Value.width, area.Value.height), Good, 2);
            for (int i = markCount; i < marks.Count; i++) if (marks[i].gameObject.activeSelf) marks[i].gameObject.SetActive(false);
            for (int i = labelCount; i < labels.Count; i++) labels[i].transform.parent.gameObject.SetActive(false);
        }

        private static bool IsMapIssue(Placement item, Detail category, ModuleReport module) => category switch
        {
            Detail.Site => item.State == PlacementState.Blocked,
            Detail.Research => item.Locked,
            Detail.Materials => item.MaterialDetail != null || item.State is not (PlacementState.Built or PlacementState.Queued)
                && item.Materials?.Any(tag => module.Materials.Any(g => g.tag == tag)) == true,
            Detail.Dig => item.State == PlacementState.Dig,
            _ => false
        };

        private void RefreshMapDetails()
        {
            var mapModule = DisplayedModule();
            mapDetail = DisplayedDetail(mapModule);
            mapConflictZones.Clear();
            mapProblemCells = Array.Empty<int>();
            if (report == null) return;
            mapConflictZones.UnionWith(GuideOrder.PreviewIssues(
                report.Items.Where(p => p.State == PlacementState.Blocked).Select(p => (GameBlueprint.Stage(p.Entry), p.Entry.Zone)),
                mapModule?.Stage ?? DisplayedStage, page == Page.Module ? (int?)targetZone : ScheduledZone));
            if (mapModule != null)
                mapProblemCells = mapModule.Items.Where(p => IsMapIssue(p, mapDetail, mapModule))
                    .SelectMany(p => IssueCells(p, mapDetail)).Distinct().ToArray();
        }

        private void DrawWorld(PlacedPlan plan, bool placing, bool editing)
        {
            bool choose = placing && !tool.Frozen;
            if (choose || showMap)
            {
                if (placing)
                {
                    CacheFrame(plan.Blueprint);
                    foreach (var strip in frameStrips)
                        Fill(new Rect(plan.X + (plan.Mirror ? 1 - strip.xMax : strip.xMin), plan.Y + strip.y,
                            strip.width, strip.height), new Color32(151, 173, 201, 90));
                }
                for (int i = 0; i < plan.Blueprint.Zones.Count; i++)
                {
                    if (plan.ExcludedZones.Contains(i)) continue;
                    var zone = plan.Blueprint.Zones[i];
                    var rect = WorldRect(plan, zone);
                    bool focused = page == Page.Module && i == targetZone;
                    Color stroke = focused ? Gold : mapConflictZones.Contains(i) ? Fault : BlueprintStroke;
                    if (focused) Fill(rect, new Color32(234, 192, 113, 18));
                    Outline(rect, stroke, focused ? 2.5f : 1.1f);
                    var screen = ScreenRect(rect);
                    if (screen.width > 72 && screen.height > 28)
                        MapLabel(zone.Name ?? "模块", screen, focused ? Gold : Ink);
                }
                if (plan.Blueprint.Zones.Count == 0 && Bounds(plan) is Rect whole) Outline(whole, Good, 1.5f);
                if ((editing || mapDetail == Detail.Site) && mapProblemCells.Length > 0)
                {
                    var color = mapDetail == Detail.Site ? Fault : mapDetail == Detail.Research ? Violet : Gold;
                    var shade = color;
                    shade.a = editing ? .18f : .05f;
                    if (!editing) color.a = .6f;
                    foreach (int cell in mapProblemCells)
                    {
                        var p = Grid.CellToXY(cell);
                        var rect = new Rect(p.x + .1f, p.y + .1f, .8f, .8f);
                        Fill(rect, shade);
                        Outline(rect, color, 1.2f);
                    }
                }
            }
            if (placing)
            {
                var p = new Vector2(plan.X + .5f, plan.Y + .5f);
                Fill(new Rect(p.x - .64f, p.y - .035f, 1.28f, .07f), Gold);
                Fill(new Rect(p.x - .035f, p.y - .64f, .07f, 1.28f), Gold);
            }
        }

        private void CacheFrame(Blueprint blueprint)
        {
            if (ReferenceEquals(blueprint, currentFrame)) return;
            currentFrame = blueprint;
            var strips = new List<Rect>();
            foreach (var row in blueprint.Entries.Where(e => e.Frame && e.Id is "Tile" or "InsulationTile")
                .GroupBy(e => e.Y))
            {
                var x = row.Select(e => e.X).Distinct().OrderBy(i => i).ToArray();
                int start = x[0];
                for (int i = 1; i <= x.Length; i++)
                {
                    if (i < x.Length && x[i] == x[i - 1] + 1) continue;
                    strips.Add(new Rect(start, row.Key + .4f, x[i - 1] - start + 1, .2f));
                    if (i < x.Length) start = x[i];
                }
            }
            frameStrips = strips.ToArray();
        }

        private static Rect? Bounds(PlacedPlan plan)
        {
            if (plan.Blueprint.Entries.Count == 0) return null;
            int x = plan.Blueprint.Entries.Min(e => plan.Mirror ? -e.X : e.X);
            int y = plan.Blueprint.Entries.Min(e => e.Y);
            return new Rect(plan.X + x, plan.Y + y, plan.Blueprint.Entries.Max(e => plan.Mirror ? -e.X : e.X) - x + 1,
                plan.Blueprint.Entries.Max(e => e.Y) - y + 1);
        }

        private static Rect WorldRect(PlacedPlan plan, Zone zone) => new Rect(
            plan.X + (plan.Mirror ? -zone.X - zone.Width + 1 : zone.X), plan.Y + zone.Y, zone.Width, zone.Height);

        private static Rect ScreenRect(Rect world)
        {
            var min = Camera.main.WorldToScreenPoint(new Vector3(world.xMin, world.yMin, 0));
            var max = Camera.main.WorldToScreenPoint(new Vector3(world.xMax, world.yMax, 0));
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private void Fill(Rect world, Color color) => Mark(ScreenRect(world), color);

        private void Outline(Rect world, Color color, float width)
        {
            var rect = ScreenRect(world);
            Mark(new Rect(rect.xMin, rect.yMin, rect.width, width), color);
            Mark(new Rect(rect.xMin, rect.yMax - width, rect.width, width), color);
            Mark(new Rect(rect.xMin, rect.yMin, width, rect.height), color);
            Mark(new Rect(rect.xMax - width, rect.yMin, width, rect.height), color);
        }

        private static bool OnScreen(Rect r) => r.xMax >= 0 && r.yMax >= 0 && r.xMin <= Screen.width && r.yMin <= Screen.height;

        private void Mark(Rect rect, Color color)
        {
            if (!OnScreen(rect)) return;
            if (markCount == marks.Count)
            {
                var marker = Child("地图标记", mapLayer);
                marker.SetSiblingIndex(labelLayer.GetSiblingIndex());
                marks.Add(Paint(marker, color));
            }
            var mark = marks[markCount++];
            mark.gameObject.SetActive(true);
            mark.color = color;
            MapPosition(mark.rectTransform, rect);
        }

        private void MapLabel(string name, Rect rect, Color color)
        {
            if (!OnScreen(rect)) return;
            const float height = 19;
            if (labelCount == labels.Count)
            {
                var chip = Child("分区标签", labelLayer);
                Paint(chip, new Color32(41, 44, 61, 221));
                labels.Add(AnchoredLabel(chip, "", 12, Ink, 5, 5, 0, 0));
            }
            var label = labels[labelCount++];
            var root = (RectTransform)label.transform.parent;
            root.gameObject.SetActive(true);
            if (label.text != name) label.text = name;
            label.color = color;
            float scale = parentCanvas != null ? parentCanvas.scaleFactor : 1f;
            MapPosition(root, new Rect(rect.xMin + 3, rect.yMax - height * scale - 2,
                Mathf.Min(rect.width - 6, (Mathf.Max(32, label.preferredWidth) + 12) * scale), height * scale));
        }

        private void MapPosition(RectTransform item, Rect screen)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(mapLayer, screen.min, UiCamera, out var min) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(mapLayer, screen.max, UiCamera, out var max)) return;
            item.anchorMin = item.anchorMax = mapLayer.pivot;
            item.pivot = Vector2.zero;
            item.anchoredPosition = min;
            item.sizeDelta = max - min;
        }

        private static string DisplayName(string id) => STRINGS.UI.StripLinkFormatting(Assets.GetBuildingDef(id)?.Name.ToString() ?? id);

        private void Heading(string text) => Label(Child("小标题", section), text, 18, Ink);
        private void Eyebrow(string text, Color color) => Label(Child("小标签", section), text, 12, color);
        private void Body(string text, Color? color = null)
        {
            if (!string.IsNullOrWhiteSpace(text)) Label(Child("说明", section), text, 14, color ?? Muted);
        }

        private void Progress(int built, int queued, int total)
        {
            Eyebrow($"完工 {built} / {total}   ·   施工中 {queued}", built == total ? Good : Muted);
            var bar = Child("进度条", section);
            bar.gameObject.AddComponent<LayoutElement>().minHeight = 4;
            Paint(bar, Surface);
            var fill = Child("已完工", bar);
            Stretch(fill);
            fill.anchorMax = new Vector2(total > 0 ? (float)built / total : 0, 1);
            Paint(fill, Good);
        }

        private void Card(System.Action draw)
        {
            var previous = section;
            var card = Child("卡片", previous);
            Vertical(card, 4, new RectOffset(10, 10, 8, 8));
            Paint(card, Raised);
            section = card;
            try { draw(); }
            finally { section = previous; }
        }

        private RectTransform Row()
        {
            var row = Child("并排操作", section);
            row.gameObject.AddComponent<LayoutElement>().minHeight = 30;
            Horizontal(row, 4);
            return row;
        }

        private void Tab(RectTransform row, string value, bool selected, System.Action action) =>
            AddButton(row, value, action, selected ? tabStyle : quietStyle, accent: selected);

        private void Button(string value, System.Action action) => AddButton(section, value, action, left: true);

        private void AddButton(RectTransform parent, string value, System.Action action,
            ColorStyleSetting style = null, bool left = false, bool accent = false)
        {
            var rect = Child("操作", parent);
            rect.gameObject.AddComponent<LayoutElement>().minHeight = 30;
            BindButton(rect, style ?? secondaryStyle, action);
            var label = AnchoredLabel(rect, value, 13, Ink, left ? 9 : 2, left ? 8 : 2, 1, 1);
            label.alignment = left ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center;
            if (accent) Paint(Band("当前标签", rect, 2, false), Violet);
        }

        internal static void BindButton(RectTransform rect, ColorStyleSetting style, System.Action action)
        {
            var image = rect.gameObject.AddComponent<KImage>();
            image.colorStyleSetting = style;
            image.ColorState = KImage.ColorSelector.Inactive;
            var button = rect.gameObject.AddComponent<KButton>();
            button.bgImage = image;
            button.additionalKImages = Array.Empty<KImage>();
            button.soundPlayer = new ButtonSoundPlayer { Enabled = WidgetSoundPlayer.getSoundPath != null };
            button.onClick += () => { if (!ShouldYieldToGame()) action(); };
        }

        internal static ColorStyleSetting Style(Color rest, Color hover)
        {
            var style = ScriptableObject.CreateInstance<ColorStyleSetting>();
            style.Init(rest);
            style.activeColor = Color.Lerp(rest, Color.black, .25f);
            style.hoverColor = hover;
            return style;
        }

        private void Input(string value, System.Action<string> changed)
        {
            var row = Child("编辑名称", section);
            row.gameObject.AddComponent<LayoutElement>().minHeight = 32;
            var bg = Paint(row, new Color32(35, 36, 50, 255), true);
            var input = row.gameObject.AddComponent<TMP_InputField>();
            var rect = Child("文本区域", row);
            Stretch(rect);
            rect.offsetMin = new Vector2(8, 2);
            rect.offsetMax = new Vector2(-8, -2);
            rect.gameObject.AddComponent<RectMask2D>();
            var line = Child("输入文字", rect);
            Stretch(line);
            var label = Label(line, "", 14, Ink);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            input.targetGraphic = bg;
            input.textViewport = rect;
            input.textComponent = label;
            input.characterLimit = 60;
            input.text = value;
            input.onValueChanged.AddListener(x => changed(x));
        }

        private TextMeshProUGUI AnchoredLabel(RectTransform parent, string text, float size, Color color,
            float left, float right, float bottom, float top, bool wrap = false)
        {
            var rect = Child("文案", parent);
            Stretch(rect);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
            var label = Label(rect, text, size, color);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }

        private TextMeshProUGUI Label(RectTransform rect, string value, float size, Color color)
        {
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) label.font = font;
            label.text = value;
            label.fontSize = size;
            label.color = color;
            label.raycastTarget = false;
            label.richText = false;
            return label;
        }

        internal static RectTransform Child(string name, Transform parent)
        {
            var child = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)child.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private static RectTransform Band(string name, RectTransform root, float height, bool top)
        {
            var rect = Child(name, root);
            rect.anchorMin = new Vector2(0, top ? 1 : 0);
            rect.anchorMax = new Vector2(1, top ? 1 : 0);
            rect.offsetMin = new Vector2(0, top ? -height : 0);
            rect.offsetMax = new Vector2(0, top ? 0 : height);
            return rect;
        }

        internal static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static void Vertical(RectTransform parent, float spacing, RectOffset padding)
        {
            var layout = parent.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.padding = padding;
            layout.childControlHeight = layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;
        }

        private static void Horizontal(RectTransform parent, float spacing)
        {
            var layout = parent.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlHeight = layout.childControlWidth = true;
            layout.childForceExpandHeight = layout.childForceExpandWidth = true;
        }

        private static Image Paint(RectTransform target, Color color, bool capturePointer = false)
        {
            var image = target.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = capturePointer;
            return image;
        }

        private static void ClearChildren(Transform root)
        {
            foreach (Transform child in root)
            {
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
        }


        private void DrawMaterials(Blueprint map, Dictionary<string, string> overrides, int zone, bool filterZone = false)
        {
            var rows = from entry in map.Entries
                       where !filterZone || entry.Zone == zone
                       let def = Assets.GetBuildingDef(entry.Id)
                       where def != null
                       from ingredient in Enumerable.Range(0, def.MaterialCategory.Length)
                       select (entry, def, ingredient);
            var groups = rows.GroupBy(row => !filterZone ? GameBlueprint.GroupKey(row.entry, row.def, row.ingredient) :
                GameBlueprint.ZoneKey(row.entry, row.def, row.ingredient));
            foreach (var group in groups)
            {
                var row = group.First();
                DrawMaterialChoice(GameBlueprint.Group(row.entry, row.def, row.ingredient), group.Key,
                    row.def.MaterialCategory[row.ingredient], overrides);
            }
            if (!filterZone) return;
            Heading("单项材料");
            foreach (var row in rows.Where(row => !row.entry.Frame))
                DrawMaterialChoice(DisplayName(row.entry.Id) + $" ({row.entry.X},{row.entry.Y})",
                    GameBlueprint.ItemKey(row.entry, row.ingredient), row.def.MaterialCategory[row.ingredient], overrides);
        }

        private void DrawMaterialChoice(string name, string key, string category, Dictionary<string, string> overrides)
        {
            var world = ClusterManager.Instance.activeWorld.worldInventory;
            var options = GameBlueprint.ValidMaterials(category)
                .Where(tag => DiscoveredResources.Instance.IsDiscovered(tag) || world.GetAmount(tag, true) > 0)
                .OrderBy(tag => tag.ProperName().ToString(), StringComparer.CurrentCulture).ToList();
            if (options.Count == 0) return;
            overrides.TryGetValue(key, out string value);
            int current = options.FindIndex(tag => tag.Name == value);
            Button($"{name} · {(current < 0 ? "默认" : options[current].ProperName().ToString())}", () =>
            {
                if (current + 1 < options.Count) overrides[key] = options[current + 1].Name;
                else overrides.Remove(key);
                if (tool.Mode == Mode.Zones) tool.Save?.WritePlans();
                Refresh();
            });
        }

    }
}
