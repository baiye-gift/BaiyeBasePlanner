using System.Collections.Generic;
using System.Linq;

namespace BaiyeBasePlanner
{
    internal enum GuideIssue { Site, MissingBuilding, ResearchStation, Research, Material, Dig, None }

    internal readonly struct ModulePriority
    {
        internal readonly int Zone, Stage;
        internal readonly GuideIssue Issue;
        internal ModulePriority(int zone, int stage, GuideIssue issue) =>
            (Zone, Stage, Issue) = (zone, stage, issue);
    }

    internal static class GuideOrder
    {
        internal static IEnumerable<ModulePriority> Modules(IEnumerable<ModulePriority> modules) =>
            modules.OrderBy(m => m.Stage).ThenBy(m => m.Issue).ThenBy(m => m.Zone);

        internal static IEnumerable<(int stage, int zone, float required, float covered)> MaterialAllowance(
            IEnumerable<(int stage, int zone, float amount)> demands, float stock)
        {
            var groups = new Dictionary<(int stage, int zone), (float required, float covered)>();
            foreach (var demand in demands.OrderBy(d => d.stage))
            {
                float covered = demand.amount - BuildProgress.Shortfall(demand.amount, stock);
                stock -= covered;
                var key = (demand.stage, demand.zone);
                groups.TryGetValue(key, out var previous);
                groups[key] = (previous.required + demand.amount, previous.covered + covered);
            }
            return groups.Select(x => (x.Key.stage, x.Key.zone, x.Value.required, x.Value.covered));
        }

        internal static IEnumerable<int> PreviewIssues(IEnumerable<(int stage, int zone)> issues, int stage, int? zone) =>
            issues.Where(x => x.stage == stage && (!zone.HasValue || zone.Value == x.zone)).Select(x => x.zone).Distinct();
    }
}
