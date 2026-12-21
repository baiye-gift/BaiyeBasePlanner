using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace BaiyeBasePlanner
{
    public sealed class Blueprint
    {
        public int Version = 1;
        public string Name;
        public string Description;
        public List<Zone> Zones = new List<Zone>();
        public List<Entry> Entries = new List<Entry>();

        public void Validate()
        {
            if (Version != 1 || string.IsNullOrWhiteSpace(Name) || Zones == null || Entries == null ||
                Zones.Count > 256 || Entries.Count > 24000)
                throw new InvalidDataException("设计图版本或内容无效。");

            foreach (var zone in Zones)
                if (zone == null || !Coordinate(zone.X) || !Coordinate(zone.Y) || zone.Width < 1 ||
                    zone.Height < 1 || zone.Width > 512 || zone.Height > 512 ||
                    zone.ClearanceStage < 0 || zone.ClearanceStage >= BuildProgress.Names.Length ||
                    (zone.MinimumTemperature.HasValue && (float.IsNaN(zone.MinimumTemperature.Value) || zone.MinimumTemperature < -273.15f)) ||
                    (zone.MaximumTemperature.HasValue && (float.IsNaN(zone.MaximumTemperature.Value) || zone.MaximumTemperature > 3000f)) ||
                    zone.MinimumTemperature > zone.MaximumTemperature || !Coordinate(zone.X + zone.Width - 1) || !Coordinate(zone.Y + zone.Height - 1))
                    throw new InvalidDataException("设计图分区无效。");

            foreach (var entry in Entries)
                if (entry == null || string.IsNullOrWhiteSpace(entry.Id) || !Coordinate(entry.X) ||
                    !Coordinate(entry.Y) || entry.Zone < -1 || entry.Zone >= Zones.Count ||
                    entry.Materials == null || entry.Materials.Length > 16 ||
                    entry.Orientation < 0 || entry.Orientation > 6 || entry.Orientation == 4 ||
                    entry.Connections < 0 || entry.Connections > 15 || entry.WashDirection < 0 || entry.WashDirection > 2 ||
                    entry.Stage < -1 || entry.Stage >= BuildProgress.Names.Length)
                    throw new InvalidDataException("设计图建筑无效。");
        }

        private static bool Coordinate(int value) => value >= -512 && value <= 512;
    }

    public sealed class Zone
    {
        public string Name;
        public string Note;
        public string Slot;
        public int Variant;
        public int? ClearanceStage;
        public float? MinimumTemperature, MaximumTemperature;
        public int X, Y, Width, Height;

        public bool Contains(int x, int y, bool mirror)
        {
            int localX = mirror ? -x : x;
            return localX >= X && localX < X + Width && y >= Y && y < Y + Height;
        }
    }

    public sealed class Entry
    {
        public string Id;
        public int X, Y;
        public int Zone = -1;
        public int Stage = -1;
        public int Orientation;
        public bool Frame;
        public bool SealLast;
        public string[] Materials = Array.Empty<string>();
        public int? Connections;
        public int? WashDirection;
    }

    public sealed class PlacedPlan
    {
        public Blueprint Blueprint;
        public string Id = Guid.NewGuid().ToString("N");
        public int World, X, Y;
        public bool Mirror;
        public int PendingStage = -1;
        public int PendingZone = -1;
        public bool BuildAll;
        public Dictionary<string, string> Materials = new Dictionary<string, string>();
        public List<int> ExcludedZones = new List<int>();
    }
}

