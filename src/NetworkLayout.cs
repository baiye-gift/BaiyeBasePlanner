using System;
using System.Collections.Generic;

namespace BaiyeBasePlanner
{
    internal sealed class NetworkLayout
    {
        private readonly Dictionary<(int x, int y), int> cells = new Dictionary<(int, int), int>();

        internal void Run(int x, int y, int toX, int toY)
        {
            if (x != toX && y != toY) throw new ArgumentException("Pipe and wire segments must be straight.");
            while (x != toX || y != toY)
            {
                int dx = Math.Sign(toX - x), dy = Math.Sign(toY - y);
                int direction = dx < 0 ? 1 : dx > 0 ? 2 : dy > 0 ? 4 : 8;
                Connect(x, y, direction);
                x += dx;
                y += dy;
                Connect(x, y, direction == 1 ? 2 : direction == 2 ? 1 : direction == 4 ? 8 : 4);
            }
        }

        internal void AddTo(Blueprint map, string id, int zone, int stage)
        {
            foreach (var cell in cells)
            {
                var existing = map.Entries.Find(e => e.Id == id && e.X == cell.Key.x && e.Y == cell.Key.y);
                if (existing != null) existing.Connections = existing.Connections.GetValueOrDefault() | cell.Value;
                else Templates.AddNetwork(map, id, cell.Key.x, cell.Key.y, zone, cell.Value, stage);
            }
        }

        private void Connect(int x, int y, int direction)
        {
            cells.TryGetValue((x, y), out int existing);
            cells[(x, y)] = existing | direction;
        }
    }
}
