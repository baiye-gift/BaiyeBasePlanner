using System;
using System.Collections.Generic;

namespace BaiyeBasePlanner
{
    internal static class Plumbing
    {
        internal static void AddBathroomLoop(Blueprint map, Zone bathroom, int zone, int service, List<Entry> fixtures)
        {
            var bay = map.Zones[service];
            int y = bay.Y;
            int machine = bay.X + 7;
            int stack = bathroom.X + bathroom.Width - 1;
            int bridge = stack - 1;
            int top = bathroom.Y + 3;
            int returnY = bathroom.Y - 1;
            int returnStack = 1;
            Templates.Add(map, "WaterPurifier", machine, y, service);
            Templates.Add(map, "LiquidConduitBridge", bridge, y + 3, service);
            map.Entries[map.Entries.Count - 1].Orientation = 2;

            var cells = new Dictionary<(int x, int y), int>();
            Line(machine + 2, y + 2, machine + 2, y);
            Line(machine + 2, y, returnStack, y);
            Line(returnStack, y, returnStack, returnY);
            foreach (var fixture in fixtures)
            {
                Line(returnStack, returnY, fixture.X, returnY);
                Line(fixture.X, returnY, fixture.X, fixture.Y);
                Line(fixture.X + 1, fixture.Y + 1, fixture.X + 1, top);
                Line(fixture.X + 1, top, stack, top);
            }
            Line(stack, top, stack, y + 3);
            Line(bridge - 1, y + 3, machine - 1, y + 3);
            Line(machine - 1, y + 3, machine - 1, y + 2);
            int overflow = bay.X + bay.Width + 8;
            Line(stack, y + 3, overflow, y + 3);
            Line(overflow, y + 3, overflow, y - 2);
            Templates.Add(map, "LiquidVent", overflow, y - 2, zone);
            for (int x = 4; x <= machine + 2; x++)
            {
                var wire = map.Entries.Find(e => e.Id == "Wire" && e.X == x && e.Y == y);
                if (wire != null)
                    wire.Connections |= x < machine + 2 ? 2 : 0;
                else
                    Templates.AddNetwork(map, "Wire", x, y, zone, 1 | (x < machine + 2 ? 2 : 0), 4);
            }

            foreach (var cell in cells)
            {
                Templates.Add(map, "LiquidConduit", cell.Key.x, cell.Key.y, zone);
                map.Entries[map.Entries.Count - 1].Connections = cell.Value;
            }
            bay.Note += " 净水器和液桥用于上层卫生间自循环。污水溢流排口位于基地右侧。启用前先确认排口下方能收集污水。";

            void Line(int x, int row, int toX, int toY)
            {
                if (x != toX && row != toY) throw new ArgumentException("Pipe runs must be straight.");
                while (x != toX || row != toY)
                {
                    int dx = Math.Sign(toX - x);
                    int dy = Math.Sign(toY - row);
                    int forward = dx < 0 ? 1 : dx > 0 ? 2 : dy > 0 ? 4 : 8;
                    int backward = forward == 1 ? 2 : forward == 2 ? 1 : forward == 4 ? 8 : 4;
                    Add(x, row, forward);
                    x += dx;
                    row += dy;
                    Add(x, row, backward);
                }
            }

            void Add(int x, int row, int direction)
            {
                cells.TryGetValue((x, row), out int existing);
                cells[(x, row)] = existing | direction;
            }
        }
    }
}
