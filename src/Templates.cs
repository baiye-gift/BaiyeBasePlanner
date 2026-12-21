using System;
using System.Collections.Generic;

namespace BaiyeBasePlanner
{
    public static class Templates
    {
        public static readonly IReadOnlyList<Blueprint> All = new[]
        {
            Create("6 人 · 紧凑矩形", false, new[] { 15, 15, 15, 15 }),
            Create("12 人 · 对称矩形", true, new[] { 17, 17, 17, 17 }),
            Create("6 人 · 心形", false, new[] { 14, 17, 19, 16 }, true),
            Create("12 人 · 圆形", true, new[] { 14, 17, 19, 17 })
        };

        private static Blueprint Create(string name, bool large, int[] widths, bool heart = false)
        {
            var map = new Blueprint { Name = name, Description = "中央梯井串联生活区，侧门连接工业区。起步先建入口、旱厕和供氧，再扩展床位、研究与食物。" };
            int shaft = AddZone(map, "中央梯井", "沿梯井上下通行。研究层右门通往外部工业区。", -1, -9, 3, 19);
            for (int level = 0; level < widths.Length; level++)
            {
                int floor = -10 + level * 5;
                int width = widths[level];
                int span = Math.Max(width, level == 0 ? 0 : widths[level - 1]);
                int leftEdge = level <= 1 ? -19 : -span;
                for (int x = leftEdge; x <= span; x++)
                    Add(map, x == 0 ? "Ladder" : "Tile", x, floor, shaft, true);
                for (int y = floor + 1; y <= floor + 4; y++)
                {
                    Add(map, "Ladder", 0, y, shaft, true);
                    Add(map, "Tile", level == 0 ? -19 : -width, y, -1, true);
                    if (level != 1 || y > floor + 2) Add(map, "Tile", width, y, -1, true);
                }

                if (level == 0)
                {
                    int farm = Room(map, true, floor, 19, "种植区", "米虱木适宜 10–30 °C，种植箱需泥土。起步预留 15 株。按每人约 5 株估算，6 人准备约 30 株，12 人准备约 60 株，或补充其他食物。", "farm");
                    map.Zones[farm].MinimumTemperature = 10;
                    map.Zones[farm].MaximumTemperature = 30;
                    for (int x = -18; x <= -4; x++) Add(map, "PlanterBox", x, floor + 1, farm);
                    int oxygen = Room(map, false, floor, width, "供氧机房", "进阶制氧区。起步扩散器布置在公共通道及研究层，可向各层散气。", "oxygen");
                    map.Zones[oxygen].Name = "起步供电与供氧";
                    map.Zones[oxygen].Note = "手摇发电机给小电池、扩散器和上一层的研究站供电。打开通向梯井的门，让氧气扩散；有科技后可以换成气流砖。供电初期优先保障扩散器，及时补藻类。";
                    Add(map, "ManualGenerator", 4, floor + 1, oxygen);
                    Add(map, "Battery", 7, floor + 1, oxygen);
                    Add(map, "MineralDeoxidizer", 9, floor + 1, oxygen);
                    Add(map, "MineralDeoxidizer", 11, floor + 1, oxygen);
                    if (large) Add(map, "MineralDeoxidizer", 13, floor + 1, oxygen);
                    for (int x = 1; x <= (large ? 13 : 11); x++)
                        AddNetwork(map, "Wire", x, floor + 1, oxygen,
                            (x > 1 ? 1 : 4) | (x < (large ? 13 : 11) ? 2 : 0), 1);
                    for (int y = floor + 2; y <= floor + 5; y++)
                        AddNetwork(map, "Wire", 1, y, oxygen, 12, 1);
                }
                else if (level == 1)
                {
                    int kitchen = Room(map, true, floor, width, "厨房与取餐", "取餐点靠门，餐厅在上一层。冰箱和电烤炉接入基地电路。电烤炉需要烹饪技能，设备增多后请补大发电与储电容量。");
                    Add(map, "RationBox", -4, floor + 1, kitchen);
                    Add(map, "Refrigerator", -6, floor + 1, kitchen);
                    Add(map, "CookingStation", -9, floor + 1, kitchen);
                    for (int x = -9; x <= 0; x++)
                        AddNetwork(map, "Wire", x, floor + 1, kitchen, (x > -9 ? 1 : 0) | 2, 4);
                    int lab = Room(map, false, floor, width, "研究与外部通道", "先建研究站并安排高级研究，再建需要净水和技能的超级计算机。旁边的手摇发电机补充供电，侧门通往工业区。");
                    Add(map, "ResearchCenter", 4, floor + 1, lab);
                    Add(map, "AdvancedResearchCenter", 7, floor + 1, lab);
                    map.Entries[map.Entries.Count - 1].Stage = 3;
                    for (int x = 1; x <= 6; x++) AddNetwork(map, "Wire", x, floor + 1, lab,
                        (x > 1 ? 1 : 9) | 2, 2);
                    Add(map, "Door", width, floor + 1, lab, true);
                    map.Entries[map.Entries.Count - 1].Stage = 0;
                    Add(map, "ManualGenerator", 13, floor + 1, lab);
                    map.Entries[map.Entries.Count - 1].Stage = 2;
                    for (int x = 7; x <= 13; x++)
                        AddNetwork(map, "Wire", x, floor + 1, lab, 1 | (x < 13 ? 2 : 0), 2);
                }
                else if (level == 2)
                {
                    int dining = Room(map, true, floor, width, "餐厅", "餐桌按人数摆放。可按原版房间条件添加娱乐和装饰，升级大厅。");
                    for (int i = 0; i < (large ? 12 : 6); i++) Add(map, "DiningTable", -width + 1 + i, floor + 1, dining);
                    int bath = Room(map, false, floor, width, "卫生间", "洗手盆在唯一出入口旁，箭头朝离开方向。注意补水和清理。", "bath");
                    int stations = large ? 3 : 2;
                    for (int i = 0; i < stations; i++)
                    {
                        Add(map, "WashBasin", 3 + 2 * i, floor + 1, bath, wash: 1);
                        Add(map, "Outhouse", 3 + 2 * stations + 2 * i, floor + 1, bath);
                    }
                }
                else
                {
                    foreach (bool left in new[] { true, false })
                    {
                        int room = Room(map, left, floor, width, left ? "西侧宿舍" : "东侧宿舍",
                            "沿中央梯井去下一层的卫生间和餐厅。", "beds");
                        int start = left ? -width + 1 : 3;
                        for (int i = 0; i < (large ? 6 : 3); i++) Add(map, "Bed", start + 2 * i, floor + 1, room);
                    }
                }
            }

            int top = widths[3];
            for (int x = -top; x <= top; x++)
                if (!heart || Math.Abs(x) >= 3) Add(map, "Tile", x, 10, -1, true);
            if (heart)
                for (int x = 5; x <= top - 2; x++)
                {
                    Add(map, "Tile", x, 11, -1, true);
                    Add(map, "Tile", -x, 11, -1, true);
                }
            AddZone(map, "工业扩展预留", "从研究层侧门向外扩展。隔离高热设备，预留电力、补水、废液和冷却接口。可在附近单独摆放工业模块。", widths[1] + 2, -4, 10, 4);
            AssignStages(map);
            return map;
        }

        private static void AssignStages(Blueprint map)
        {
            int bath = map.Zones.FindIndex(z => z.Slot == "bath");
            int lab = map.Zones.FindIndex(z => z.Name == "研究与外部通道");
            var washroom = map.Zones[bath];
            foreach (var entry in map.Entries)
            {
                if (entry.Stage >= 0) continue;
                var zone = entry.Zone < 0 ? null : map.Zones[entry.Zone];
                bool bathBoundary = entry.Id == "Tile" &&
                    (entry.Y == washroom.Y + washroom.Height && entry.X >= washroom.X - 1 && entry.X <= washroom.X + washroom.Width ||
                     entry.X == washroom.X + washroom.Width && entry.Y >= washroom.Y && entry.Y < washroom.Y + washroom.Height);
                if (bathBoundary) entry.Zone = bath;
                if (entry.Zone == bath || (entry.Frame && entry.Y >= -5 && entry.Y <= 0 && entry.X >= 0))
                    entry.Stage = 0;
                else if (entry.Id is "ManualGenerator" or "Battery" or "MineralDeoxidizer" ||
                    entry.Zone == lab && entry.Frame || entry.Frame && entry.Y < -5 && entry.X >= 0 ||
                    zone?.Slot == "oxygen" && entry.Frame)
                    entry.Stage = 1;
                else if (entry.Id == "ResearchCenter" || zone?.Slot == "beds" || entry.Frame && entry.Y >= 0)
                    entry.Stage = 2;
                else if (zone?.Slot == "oxygen" || entry.Id is "Refrigerator" or "CookingStation" or "DiningTable")
                    entry.Stage = 4;
                else
                    entry.Stage = 3;
            }
        }

        internal static void AddNetwork(Blueprint map, string id, int x, int y, int zone, int connections, int stage)
        {
            Add(map, id, x, y, zone);
            var entry = map.Entries[map.Entries.Count - 1];
            entry.Connections = connections;
            entry.Stage = stage;
        }

        private static int Room(Blueprint map, bool left, int floor, int width, string name, string note, string slot = null)
        {
            int zone = AddZone(map, name, note, left ? -width + 1 : 3, floor + 1, width - 3, 4);
            map.Zones[zone].Slot = slot;
            map.Zones[zone].ClearanceStage = slot switch
            {
                "bath" => 0,
                "oxygen" => 1,
                "beds" => 2,
                _ => name == "研究与外部通道" ? 0 : 3
            };
            int door = left ? -2 : 2;
            Add(map, "Door", door, floor + 1, zone, true);
            Add(map, "Tile", door, floor + 3, zone, true);
            Add(map, "Tile", door, floor + 4, zone, true);
            return zone;
        }

        internal static int AddZone(Blueprint map, string name, string note, int x, int y, int width, int height)
        {
            map.Zones.Add(new Zone { Name = name, Note = note, X = x, Y = y, Width = width, Height = height });
            return map.Zones.Count - 1;
        }

        internal static void Add(Blueprint map, string id, int x, int y, int zone, bool frame = false, int? wash = null)
        {
            map.Entries.Add(new Entry { Id = id, X = x, Y = y, Zone = zone, Frame = frame, WashDirection = wash });
        }
    }
}
