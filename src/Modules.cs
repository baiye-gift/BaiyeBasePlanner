using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace BaiyeBasePlanner
{
    public static class Modules
    {
        private static readonly string[] Bath = { "旱厕起步", "管道卫生间", "厕所自循环" };
        private static readonly string[] Oxygen = { "氧气扩散器", "电解制氧", "密闭气室高压供氧" };
        private static readonly string[] Beds = { "小床", "舒适床" };
        private static readonly string[] Farm = { "米虱木", "刺花", "冰霜小麦", "自选作物" };

        public static IReadOnlyList<string> Options(string slot)
        {
            switch (slot)
            {
                case "bath": return Bath;
                case "oxygen": return Oxygen;
                case "beds": return Beds;
                case "farm": return Farm;
                default: return Array.Empty<string>();
            }
        }

        public static Blueprint Customize(Blueprint source, IReadOnlyDictionary<int, int> choices)
        {
            var map = JsonConvert.DeserializeObject<Blueprint>(JsonConvert.SerializeObject(source));
            foreach (var choice in choices)
            {
                if (choice.Key < 0 || choice.Key >= map.Zones.Count) continue;
                var zone = map.Zones[choice.Key];
                if (choice.Value < 1 || choice.Value >= Options(zone.Slot).Count || zone.Variant != 0) continue;
                zone.Variant = choice.Value;
                Apply(map, zone, choice.Key);
            }
            return map;
        }

        private static void Apply(Blueprint map, Zone zone, int index)
        {
            var entries = map.Entries.Where(x => x.Zone == index && !x.Frame).ToList();
            switch (zone.Slot)
            {
                case "bath":
                    // Retain a small usable starter latrine when the selected washroom needs research.
                    int extension = map.Zones.FindIndex(z => z.Name == "工业扩展预留");
                    int entrance = map.Zones[extension].X;
                    int temporary = Templates.AddZone(map, "起步旱厕", "先建旱厕和洗手盆。净水器与循环调试完毕后，再停用临时旱厕。", entrance, -4, 5, 3);
                    map.Zones[temporary].ClearanceStage = 0;
                    int service = map.Zones.FindIndex(z => z.Name == "研究与外部通道");
                    Templates.Add(map, "WashBasin", entrance, -4, temporary, wash: 1);
                    Templates.Add(map, "Outhouse", entrance + 2, -4, temporary);
                    for (int x = entrance - 1; x <= entrance + 4; x++)
                        Templates.Add(map, "Tile", x, -5, temporary, true);
                    foreach (var added in map.Entries.Where(e => e.Zone == temporary)) added.Stage = 0;
                    foreach (var entry in entries)
                    {
                        entry.Id = entry.Id == "WashBasin" ? "WashSink" : "FlushToilet";
                        entry.Stage = 4;
                    }
                    zone.Note = "洗手池朝唯一出口。污水优先经过液桥和净水器回流，溢流走下方独立排口。先接电、加入过滤介质并临时注净水。确认排口下方是独立污水区。净水器出水仍可能带菌，回路和厨房隔离。";
                    Plumbing.AddBathroomLoop(map, zone, index, service, entries);
                    break;
                case "oxygen":
                    // Keep the starter oxygen circuit. Put the later system on its own footprint.
                    var plant = Industry.All[zone.Variant];
                    var old = plant.Zones[0];
                    int dx = map.Zones.Single(z => z.Name == "工业扩展预留").X + 2 - old.X;
                    int dy = -12;
                    int expansion = Templates.AddZone(map, old.Name, old.Note, old.X + dx, old.Y + dy, old.Width, old.Height);
                    map.Zones[expansion].ClearanceStage = 4;
                    foreach (var item in plant.Entries)
                        map.Entries.Add(new Entry
                        {
                            Id = item.Id, X = item.X + dx, Y = item.Y + dy, Zone = expansion,
                            Frame = item.Frame, Stage = 4, Connections = item.Connections, Orientation = item.Orientation,
                            SealLast = item.SealLast
                        });
                    zone.Note += " 进阶机房在基地侧下方。单台电解器理论产氧 888 克/秒，12 名普通复制人约需 1200 克/秒。确认实际供氧后，再按需减少扩散器或并联制氧。";
                    break;

                case "beds":
                    map.Entries.RemoveAll(x => entries.Contains(x));
                    int luxuryCount = Math.Min(Math.Max(0, entries.Count - 2), (zone.Width - entries.Count * 2) / 2);
                    int bedX = zone.X;
                    for (int i = 0; i < entries.Count - luxuryCount; i++, bedX += 2)
                    {
                        Templates.Add(map, "Bed", bedX, zone.Y, index);
                        map.Entries[map.Entries.Count - 1].Stage = 2;
                    }
                    for (int i = 0; i < luxuryCount; i++, bedX += 4)
                    {
                        Templates.Add(map, "LuxuryBed", bedX + 1, zone.Y, index);
                        map.Entries[map.Entries.Count - 1].Stage = 4;
                    }
                    zone.Note = "先建小床，后补需要塑料和研究的舒适床。混合宿舍保留原床位数，升级原版卧室加成时需把小床迁出。";
                    break;
                case "farm":
                    zone.Note = zone.Variant == 1 ? "刺花适宜 5–30 °C，需要光照和净水。净水接入左端水培管，播种前补灯。" :
                        zone.Variant == 2 ? "冰霜小麦适宜 −55 至 5 °C，需净水与泥土。左端接净水，先隔热并检查水温及冻管风险。" :
                        "先选择作物，再核对种子、温度、供水、肥料、气压和光照。";
                    zone.MinimumTemperature = zone.Variant == 1 ? 5f : zone.Variant == 2 ? -55f : (float?)null;
                    zone.MaximumTemperature = zone.Variant == 1 ? 30f : zone.Variant == 2 ? 5f : (float?)null;
                    if (zone.Variant == 3) break;
                    var irrigation = new NetworkLayout();
                    irrigation.Run(zone.X - 1, zone.Y - 1, entries.Max(e => e.X), zone.Y - 1);
                    irrigation.AddTo(map, "LiquidConduit", index, 4);
                    foreach (var entry in entries)
                    {
                        var floor = map.Entries.Find(x => x.X == entry.X && x.Y == entry.Y - 1 && x.Id == "Tile");
                        floor.Id = "HydroponicFarm";
                        floor.Frame = true;
                        floor.Zone = index;
                        floor.Stage = 4;
                    }
                    map.Entries.RemoveAll(x => entries.Contains(x));
                    break;
            }
            foreach (var item in map.Entries.Where(e => e.Stage < 0)) item.Stage = 4;
        }
    }
}
