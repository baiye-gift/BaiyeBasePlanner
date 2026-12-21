using System;
using System.Collections.Generic;
using System.Linq;

namespace BaiyeBasePlanner
{
    internal sealed class ModuleReport
    {
        internal readonly int Zone, Stage;
        internal readonly List<Placement> Items;
        internal readonly List<string> Stations = new List<string>();
        internal readonly List<(Tag tag, float required, float covered)> Materials = new List<(Tag, float, float)>();
        internal bool HasMaterialIssue => Materials.Count > 0 || Items.Any(p => p.Materials == null && p.MaterialDetail != null);
        internal GuideIssue Issue => Items.Any(p => p.State == PlacementState.Blocked) ? GuideIssue.Site :
            Items.Any(p => p.State == PlacementState.Missing) ? GuideIssue.MissingBuilding :
            Stations.Count > 0 ? GuideIssue.ResearchStation :
            Items.Any(p => p.Locked) ? GuideIssue.Research :
            HasMaterialIssue ? GuideIssue.Material :
            Items.Any(p => p.State == PlacementState.Dig) ? GuideIssue.Dig : GuideIssue.None;
        internal int Built => Items.Count(p => p.State == PlacementState.Built);
        internal int Queued => Items.Count(p => p.State == PlacementState.Queued);

        internal ModuleReport(int zone, int stage, List<Placement> items) => (Zone, Stage, Items) = (zone, stage, items);
    }

    internal sealed class GuideReport
    {
        internal readonly List<Placement> Items;
        internal readonly int Current;
        internal readonly bool CanBuildAll;
        internal readonly bool HasAuthoredStages;
        internal readonly int[] Stages;
        private readonly Dictionary<(int zone, int stage), ModuleReport> modules;
        internal int Signature { get; }

        internal GuideReport(PlannerTool tool, List<Placement> items)
        {
            Items = items;
            Current = GameBlueprint.NextStage(items);
            Stages = items.Select(p => GameBlueprint.Stage(p.Entry)).Distinct().OrderBy(x => x).ToArray();
            HasAuthoredStages = items.Any(p => p.Entry.Stage >= 0);
            var stocks = GameBlueprint.MaterialNeeds(items);
            CanBuildAll = GameBlueprint.CanBuildAll(items, stocks);
            modules = items.GroupBy(p => (p.Entry.Zone, GameBlueprint.Stage(p.Entry)))
                .ToDictionary(g => g.Key, g => new ModuleReport(g.Key.Zone, g.Key.Item2, g.ToList()));

            var stations = new Dictionary<Tech, string[]>();
            foreach (var module in modules.Values)
            {
                foreach (var tech in module.Items.Select(p => p.Research).Where(t => t != null).Distinct())
                {
                    if (!stations.TryGetValue(tech, out var missing))
                        stations.Add(tech, missing = tool.MissingResearchStations(new[] { tech }).ToArray());
                    foreach (string station in missing)
                        if (!module.Stations.Contains(station)) module.Stations.Add(station);
                }
            }

            var budget = stocks.ToDictionary(x => x.tag, x => x.available);
            var demand = items.Where(p => p.Def != null && p.Materials != null &&
                    p.State is not (PlacementState.Built or PlacementState.Queued or PlacementState.Missing))
                .OrderBy(p => GameBlueprint.Stage(p.Entry)).ThenBy(p => p.State == PlacementState.Ready ? 0 : p.State == PlacementState.Dig ? 1 : 2)
                .ThenBy(GameBlueprint.ConstructionPriority)
                .SelectMany(p => p.Materials.Select((tag, index) =>
                    (tag, amount: p.Def.Mass[index], stage: GameBlueprint.Stage(p.Entry), zone: p.Entry.Zone)))
                .GroupBy(x => x.tag);
            foreach (var material in demand)
            {
                foreach (var gap in GuideOrder.MaterialAllowance(material.Select(x => (x.stage, x.zone, x.amount)), budget[material.Key]))
                    if (gap.required - gap.covered >= .01f)
                        modules[(gap.zone, gap.stage)].Materials.Add((material.Key, gap.required, gap.covered));
            }

            var plan = tool.Active;
            var hash = new HashCode();
            hash.Add(plan.PendingStage);
            hash.Add(plan.PendingZone);
            hash.Add(plan.BuildAll);
            foreach (var item in items)
            {
                hash.Add(item.State);
                hash.Add(item.Detail);
                hash.Add(item.MaterialDetail);
                hash.Add(item.Cell);
                hash.Add(item.ReselectAnchor);
                foreach (int cell in item.ConflictCells) hash.Add(cell);
                hash.Add(item.Locked);
                hash.Add(item.Research?.Id);
                if (item.Materials != null)
                    foreach (var tag in item.Materials) hash.Add(tag);
            }
            foreach (var stock in stocks)
                hash.Add(stock);
            foreach (var module in modules.Values)
                foreach (var station in module.Stations) hash.Add(station);
            foreach (var tech in Research.Instance?.GetResearchQueue() ?? new List<TechInstance>())
                hash.Add(tech.tech.Id);
            Signature = hash.ToHashCode();
        }

        internal IEnumerable<ModuleReport> At(int stage, int? zone = null) =>
            Ordered(modules.Values.Where(x => x.Stage == stage && x.Built < x.Items.Count &&
                (!zone.HasValue || zone.Value == x.Zone)));
        internal IEnumerable<ModuleReport> FirstForEachZone() =>
            Ordered(modules.Values.GroupBy(x => x.Zone).Select(g =>
                g.Where(x => x.Built < x.Items.Count).OrderBy(x => x.Stage).FirstOrDefault() ?? g.OrderByDescending(x => x.Stage).First()));

        internal IEnumerable<ModuleReport> ForZone(int zone) => modules.Values.Where(x => x.Zone == zone).OrderBy(x => x.Stage);
        internal ModuleReport Find(int zone, int stage) => modules.TryGetValue((zone, stage), out var module) ? module : null;

        private IEnumerable<ModuleReport> Ordered(IEnumerable<ModuleReport> selection) =>
            GuideOrder.Modules(selection.Select(x => new ModulePriority(x.Zone, x.Stage, x.Issue))).Select(x => modules[(x.Zone, x.Stage)]);
    }
}
