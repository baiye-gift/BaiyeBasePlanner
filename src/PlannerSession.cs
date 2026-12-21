namespace BaiyeBasePlanner
{
    internal enum Mode { Library, Place, Capture, CaptureCenter, Name, Zones }

    internal static class PlannerSession
    {
        internal static bool CanResume(Mode mode, PlacedPlan plan, int world) =>
            (mode == Mode.Place || mode == Mode.Zones) && plan != null && plan.World == world;

        internal static PlacedPlan VisiblePlan(Mode mode, PlacedPlan plan, bool frozen, bool editing, int world) =>
            CanResume(mode, plan, world) && (mode == Mode.Zones || frozen || editing) ? plan : null;
    }
}
