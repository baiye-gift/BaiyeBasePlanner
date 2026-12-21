using System;
using System.Collections.Generic;
using System.Linq;

namespace BaiyeBasePlanner
{
    internal static class BuildProgress
    {
        internal static readonly string[] Names =
        {
            "卫生与入口", "供电与供氧", "床位与研究", "种植与进阶研究", "餐厅、管道与进阶设备"
        };

        internal static int Next(IEnumerable<(int stage, bool built)> entries) =>
            entries.Where(e => !e.built).Select(e => e.stage).DefaultIfEmpty(-1).Min();

        internal static float Shortfall(float required, float available) => Math.Max(0, required - available);

        internal static bool HasConnectionConflict(int actual, int expected, int builtNeighbors, bool isBuilt)
        {
            int changed = isBuilt ? actual ^ expected : actual & ~expected;
            return (changed & builtNeighbors) != 0;
        }

        internal static IEnumerable<(int x, int y)> Clearance(Blueprint map, IReadOnlyCollection<int> excluded,
            int stage, int selectedZone)
        {
            for (int i = 0; i < map.Zones.Count; i++)
            {
                var zone = map.Zones[i];
                if (zone.ClearanceStage != stage || excluded.Contains(i) || selectedZone >= 0 && selectedZone != i) continue;
                for (int y = zone.Y; y < zone.Y + Math.Min(zone.Height, 2); y++)
                    for (int x = zone.X; x < zone.X + zone.Width; x++)
                        yield return (x, y);
            }
        }
    }
}
