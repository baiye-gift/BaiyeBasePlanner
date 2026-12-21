using System.Collections.Generic;

namespace BaiyeBasePlanner
{
    public static class Industry
    {
        public static IReadOnlyList<Blueprint> All { get; } = new[]
        {
            Workshop(),
            OxygenPlant(false),
            OxygenPlant(true)
        };

        private static Blueprint Workshop()
        {
            var map = Room("工业模块 · 初级工坊", "把碎石机和发电设备集中在生活区外侧。留出供电、原矿运输、冷却和二氧化碳排放通道。", 15);
            Templates.Add(map, "RockCrusher", -4, 0, 0);
            Templates.Add(map, "Generator", 0, 0, 0);
            Templates.Add(map, "BatteryMedium", 3, 0, 0);
            var wires = new NetworkLayout();
            wires.Run(-4, 0, 3, 0);
            wires.AddTo(map, "Wire", 0, 1);
            return map;
        }

        private static Blueprint OxygenPlant(bool highPressure)
        {
            var map = Room(highPressure ? "工业模块 · 高压储氧" : "工业模块 · 电解制氧",
                "净水与电力从检修侧接入，氢气走独立出口。按温度选择隔热和冷却。", 19);
            Templates.Add(map, "Electrolyzer", -7, 0, 0);
            Templates.Add(map, "GasPump", -5, 2, 0);
            Templates.Add(map, "GasPump", -3, 2, 0);
            Templates.Add(map, "GasFilter", -1, 1, 0);
            if (highPressure)
            {
                for (int y = 0; y < 4; y++)
                {
                    Templates.Add(map, "InsulationTile", 2, y, 0, true);
                    map.Entries[map.Entries.Count - 1].Stage = 4;
                    map.Entries[map.Entries.Count - 1].SealLast = true;
                }
                Templates.Add(map, "GasVentHighPressure", 4, 1, 0);
                Templates.Add(map, "GasPump", 6, 0, 0);
                Templates.Add(map, "GasPump", 4, 2, 0);
                map.Zones[0].Note += " 先安装储气室内设备，再封闭隔墙。高压排气口向右侧储气室排气，两台泵合计最多抽出 1000 克/秒。";
            }
            var mixedGas = new NetworkLayout();
            mixedGas.Run(-4, 3, -2, 3);
            mixedGas.Run(-2, 3, -2, 1);
            mixedGas.AddTo(map, "GasConduit", 0, 1);

            var hydrogen = new NetworkLayout();
            hydrogen.Run(-1, 1, -1, 4);
            hydrogen.Run(-1, 4, -8, 4);
            hydrogen.AddTo(map, "GasConduit", 0, 1);

            var oxygen = new NetworkLayout();
            if (highPressure)
            {
                oxygen.Run(0, 1, 4, 1);
                oxygen.Run(7, 1, 7, 4);
                oxygen.Run(5, 3, 7, 3);
            }
            else oxygen.Run(0, 1, 8, 1);
            oxygen.AddTo(map, "GasConduit", 0, 1);

            var water = new NetworkLayout();
            water.Run(-7, 0, -9, 0);
            water.AddTo(map, "LiquidConduit", 0, 1);

            var wire = new NetworkLayout();
            wire.Run(-9, -1, -1, -1);
            wire.Run(-6, -1, -6, 0);
            wire.Run(-5, -1, -5, 3);
            wire.Run(-3, -1, -3, 3);
            wire.Run(-1, -1, -1, 1);
            if (highPressure)
            {
                wire.Run(8, 3, 4, 3);
                wire.Run(6, 3, 6, 1);
            }
            wire.AddTo(map, "Wire", 0, 1);
            map.Zones[0].Note += " 气体过滤器选择氢气。左上接氢气去处，左侧接净水和供电。" +
                (highPressure ? " 右侧墙上的电线是储气泵的独立供电入口。右上出氧管接普通排气口，检查储气室保压。" : " 右侧出氧管接基地普通排气口。") +
                " 先抽出机房残余杂气，确认出气为氧气后再接生活区。单机电解理论产氧 888 克/秒，通气后检查温度和产量，再决定停用多少扩散器。";
            return map;
        }

        private static Blueprint Room(string name, string note, int width)
        {
            var map = new Blueprint { Name = name, Description = note };
            int half = width / 2;
            int zone = Templates.AddZone(map, name, note, -half + 1, 0, width - 2, 4);
            map.Zones[zone].ClearanceStage = 0;
            for (int x = -half; x <= half; x++)
            {
                Templates.Add(map, "Tile", x, -1, 0, true);
                Templates.Add(map, "Tile", x, 4, 0, true);
            }
            Templates.Add(map, "Door", -half, 0, 0, true);
            for (int y = 0; y < 4; y++)
            {
                if (y >= 2) Templates.Add(map, "Tile", -half, y, 0, true);
                Templates.Add(map, "Tile", half, y, 0, true);
            }
            return map;
        }
}
}
