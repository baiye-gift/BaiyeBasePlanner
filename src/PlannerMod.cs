using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using KSerialization;
using Newtonsoft.Json;
using UnityEngine;

namespace BaiyeBasePlanner
{
    public sealed class PlannerMod : KMod.UserMod2
    {
        public override void OnLoad(Harmony harmony)
        {
            base.OnLoad(harmony);
            Debug.Log("[BaiyeBasePlanner] 已加载");
        }
    }

    [HarmonyPatch(typeof(CameraController), nameof(CameraController.OnKeyDown))]
    internal static class KeepPlannerWheelOffCamera
    {
        private static bool Prefix(KButtonEvent e)
        {
            if (!(PlayerController.Instance?.ActiveTool is PlannerTool tool) || !tool.PointerOverPanel())
                return true;
            if (!e.IsAction(Action.ZoomIn) && !e.IsAction(Action.ZoomOut)) return true;
            e.Consumed = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(SaveGame), "OnPrefabInit")]
    internal static class RegisterPlanSave
    {
        private static void Postfix(SaveGame __instance)
        {
            __instance.gameObject.AddOrGet<PlannerSave>();
        }
    }

    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public sealed class PlannerSave : KMonoBehaviour
    {
        [Serialize] private string plansJson;
        internal List<PlacedPlan> Plans { get; private set; } = new List<PlacedPlan>();

        protected override void OnSpawn()
        {
            base.OnSpawn();
            if (string.IsNullOrEmpty(plansJson)) return;
            try
            {
                var restored = JsonConvert.DeserializeObject<List<PlacedPlan>>(plansJson);
                if (restored == null) return;
                foreach (var plan in restored)
                {
                    if (plan?.Blueprint == null) continue;
                    try
                    {
                        plan.Blueprint.Validate();
                        if (string.IsNullOrEmpty(plan.Id)) plan.Id = Guid.NewGuid().ToString("N");
                        plan.Materials ??= new Dictionary<string, string>();
                        plan.ExcludedZones ??= new List<int>();
                        Plans.Add(plan);
                    }
                    catch (System.IO.InvalidDataException exception)
                    {
                        Debug.LogWarning("[BaiyeBasePlanner] 跳过一份无效施工计划 " + exception.Message);
                    }
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[BaiyeBasePlanner] 分区记录读取失败 " + exception.Message);
            }
        }

        private float nextBuildCheck;

        private void Update()
        {
            if (Time.unscaledTime < nextBuildCheck || ClusterManager.Instance == null ||
                !isSpawned || Game.Instance == null) return;
            nextBuildCheck = Time.unscaledTime + 1.2f;
            bool changed = false;
            foreach (var plan in Plans)
            {
                if (plan.World != GameBlueprint.World || (!plan.BuildAll && plan.PendingStage < 0)) continue;
                try
                {
                    var items = GameBlueprint.Inspect(plan);
                    int stage = plan.PendingStage;
                    if (plan.BuildAll && stage < 0) stage = GameBlueprint.NextStage(items);
                    if (stage < 0)
                    {
                        plan.BuildAll = false;
                        changed = true;
                        continue;
                    }
                    var phase = items.Where(x => GameBlueprint.Stage(x.Entry) == stage &&
                        (plan.PendingZone < 0 || x.Entry.Zone == plan.PendingZone)).ToList();
                    if (phase.All(x => x.State == PlacementState.Built))
                    {
                        plan.PendingStage = -1;
                        plan.PendingZone = -1;
                        changed = true;
                        continue;
                    }
                    GameBlueprint.QueueStage(plan, phase, stage);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[BaiyeBasePlanner] 已暂停此规划的自动补单 " + e);
                    plan.BuildAll = false;
                    plan.PendingStage = -1;
                    plan.PendingZone = -1;
                    changed = true;
                }
            }
            if (changed) WritePlans();
        }

        internal void PausePlan(string id)
        {
            var plan = Plans.Find(p => p.Id == id);
            if (plan == null || !plan.BuildAll && plan.PendingStage < 0) return;
            plan.BuildAll = false;
            plan.PendingStage = -1;
            plan.PendingZone = -1;
            WritePlans();
            var tool = PlayerController.Instance?.ActiveTool as PlannerTool;
            tool?.ShowOrderCancelled(plan);
        }

        internal void WritePlans()
        {
            plansJson = JsonConvert.SerializeObject(Plans);
        }
    }

    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public sealed class PlannerOrder : KMonoBehaviour
    {
        [Serialize] internal string PlanId;
    }

    [HarmonyPatch(typeof(Assets), nameof(Assets.AddBuildingDef))]
    internal static class RegisterPlannerOrder
    {
        private static void Postfix(BuildingDef def) => def.BuildingUnderConstruction?.AddOrGet<PlannerOrder>();
    }

    [HarmonyPatch(typeof(DigPlacerConfig), nameof(DigPlacerConfig.CreatePrefab))]
    internal static class RegisterPlannerDig
    {
        private static void Postfix(GameObject __result) => __result.AddOrGet<PlannerOrder>();
    }

    [HarmonyPatch(typeof(Constructable), "OnCancel")]
    internal static class PauseAfterConstructionCancel
    {
        private static void Prefix(Constructable __instance) => Pause(__instance);

        internal static void Pause(KMonoBehaviour order)
        {
            string id = order.GetComponent<PlannerOrder>()?.PlanId;
            if (!string.IsNullOrEmpty(id)) SaveGame.Instance?.GetComponent<PlannerSave>()?.PausePlan(id);
        }
    }

    [HarmonyPatch(typeof(CancellableDig), "OnCancel")]
    internal static class PauseAfterDigCancel
    {
        private static void Prefix(CancellableDig __instance) => PauseAfterConstructionCancel.Pause(__instance);
    }

    [HarmonyPatch(typeof(PlayerController), "OnPrefabInit")]
    internal static class RegisterPlannerTool
    {
        private static void Postfix(PlayerController __instance)
        {
            var tool = new GameObject(nameof(PlannerTool));
            tool.transform.SetParent(__instance.transform, false);
            tool.SetActive(false);
            var component = tool.AddComponent<PlannerTool>();
            Array.Resize(ref __instance.tools, __instance.tools.Length + 1);
            __instance.tools[__instance.tools.Length - 1] = component;
        }
    }

    [HarmonyPatch(typeof(ToolMenu), "OnSpawn")]
    internal static class RegisterPlannerButton
    {
        private static void Postfix(ToolMenu __instance)
        {
            var ui = GameScreenManager.Instance?.GetParent(GameScreenManager.UIRenderTarget.ScreenSpaceOverlay);
            if (ui == null) return;
            var lifetime = __instance.gameObject.AddOrGet<LauncherLifetime>();
            var frame = PlannerPanel.Child("基地设计图入口", ui.transform);
            lifetime.Host = frame.gameObject;
            frame.anchorMin = frame.anchorMax = frame.pivot = Vector2.zero;
            frame.anchoredPosition = new Vector2(14, 77);
            frame.sizeDelta = new Vector2(125, 30);
            lifetime.Style = PlannerPanel.Style(new Color32(62, 65, 86, 255), new Color32(84, 87, 113, 255));
            PlannerPanel.BindButton(frame, lifetime.Style, () =>
            {
                var controller = PlayerController.Instance;
                var tool = controller?.tools.OfType<PlannerTool>().FirstOrDefault();
                if (tool == null) return;
                if (controller.ActiveTool == tool) { tool.Close(); return; }
                __instance.ClearSelection();
                controller.ActivateTool(tool);
            });

            var icon = PlannerPanel.Child("原版建筑图标", frame);
            icon.anchorMin = icon.anchorMax = new Vector2(0, .5f);
            icon.anchoredPosition = new Vector2(16, 0);
            icon.sizeDelta = new Vector2(20, 20);
            var glyph = icon.gameObject.AddComponent<UnityEngine.UI.Image>();
            glyph.sprite = Assets.GetSprite("icon_category_base");
            glyph.preserveAspect = true;
            glyph.raycastTarget = false;
            if (glyph.sprite == null) glyph.enabled = false;

            var text = PlannerPanel.Child("名称", frame);
            PlannerPanel.Stretch(text);
            text.offsetMin = new Vector2(29, 0);
            text.offsetMax = new Vector2(-7, 0);
            var label = text.gameObject.AddComponent<TMPro.TextMeshProUGUI>();
            var font = PlannerPanel.FindFont(__instance);
            if (font != null) label.font = font;
            label.text = "基地设计图";
            label.fontSize = 14;
            label.alignment = TMPro.TextAlignmentOptions.Center;
            label.color = new Color32(237, 235, 244, 255);
            label.raycastTarget = false;
        }
    }

    internal sealed class LauncherLifetime : MonoBehaviour
    {
        internal GameObject Host;
        internal ColorStyleSetting Style;

        private void LateUpdate()
        {
            if (Host != null) Host.SetActive(!PlannerPanel.ShouldYieldToGame());
        }

        private void OnDestroy()
        {
            if (Host != null) Destroy(Host);
            if (Style != null) Destroy(Style);
        }
    }


    [SerializationConfig(KSerialization.MemberSerialization.OptIn)]
    public sealed class PendingWashDirection : KMonoBehaviour
    {
        [Serialize] internal int Direction = -1;
    }

    [HarmonyPatch(typeof(Assets), nameof(Assets.AddBuildingDef))]
    internal static class RegisterWashDirectionData
    {
        private static void Postfix(BuildingDef def)
        {
            if (def.PrefabID is "WashBasin" or "WashSink")
                def.BuildingUnderConstruction?.AddOrGet<PendingWashDirection>();
        }
    }

    [HarmonyPatch(typeof(Constructable), "FinishConstruction")]
    internal static class ApplyWashDirection
    {
        private static readonly System.Action<DirectionControl, WorkableReactable.AllowedDirection> SetDirection =
            AccessTools.MethodDelegate<System.Action<DirectionControl, WorkableReactable.AllowedDirection>>(
                AccessTools.Method(typeof(DirectionControl), "SetAllowedDirection"));

        private static void Prefix(Constructable __instance, out (int cell, BuildingDef def, int direction)? __state)
        {
            __state = null;
            var pending = __instance.GetComponent<PendingWashDirection>();
            if (pending == null || pending.Direction < 0) return;
            var building = __instance.GetComponent<Building>();
            __state = (building.GetCell(), building.Def, pending.Direction);
        }

        private static void Postfix((int cell, BuildingDef def, int direction)? __state)
        {
            if (!__state.HasValue) return;
            var (cell, def, direction) = __state.Value;
            var obj = Grid.Objects[cell, (int)def.ObjectLayer];
            if (obj != null && obj.TryGetComponent(out BuildingComplete built) && built.Def == def &&
                obj.TryGetComponent(out DirectionControl control) && direction >= 0 && direction <= 2)
                SetDirection(control, (WorkableReactable.AllowedDirection)direction);
        }
    }
}
