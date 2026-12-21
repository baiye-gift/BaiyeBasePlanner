using System;
using System.IO;
using System.Linq;
using BaiyeBasePlanner;
using Newtonsoft.Json;

var six = Templates.All.Single(x => x.Name == "6 人 · 紧凑矩形");
var twelve = Templates.All.Single(x => x.Name == "12 人 · 对称矩形");
Check(six, 6);
Check(twelve, 12);
Check(Templates.All.Single(x => x.Name == "6 人 · 心形"), 6);
Check(Templates.All.Single(x => x.Name == "12 人 · 圆形"), 12);
var copy = JsonConvert.DeserializeObject<Blueprint>(JsonConvert.SerializeObject(six));
copy.Validate();
Require(copy.Entries.Count == six.Entries.Count && copy.Zones[0].Note == six.Zones[0].Note, "序列化后保留设备和备注");
var zone = new Zone { X = -8, Y = 0, Width = 6, Height = 4 };
Require(zone.Contains(8, 0, true) && zone.Contains(3, 3, true) && !zone.Contains(2, 3, true), "镜像房间使用右侧原边界");
copy.Entries[0].X = int.MaxValue;
try { copy.Validate(); throw new Exception("接受了越界坐标"); }
catch (InvalidDataException) { }
foreach (var template in Templates.All)
{
    AssertFootprints(template);
    var choices = template.Zones.Select((z, i) => (z, i))
        .Where(row => row.z.Slot != null)
        .ToDictionary(row => row.i, row => row.z.Slot is "bath" or "oxygen" ? 2 : 1);
    var advanced = Modules.Customize(template, choices);
    AssertFootprints(advanced);
    Require(advanced.Entries.Any(e => e.Id == "WaterPurifier"), "循环模块缺净水器");
    Require(advanced.Entries.Any(e => e.Id == "LiquidConduitBridge"), "循环模块缺液桥");
    var pipes = advanced.Entries.Where(e => e.Id == "LiquidConduit").ToArray();
    Require(pipes.Length > 30 && pipes.All(e => e.Connections.HasValue), "循环模块缺少预接管道");
    Require(pipes.All(p => new[] { (-1,0,1,2), (1,0,2,1), (0,1,4,8), (0,-1,8,4) }
        .All(d => ((p.Connections.Value & d.Item3) == 0) || pipes.Any(q => q.X == p.X + d.Item1 &&
            q.Y == p.Y + d.Item2 && (q.Connections.Value & d.Item4) != 0))), "管线连接没有双向配对");
    var basin = advanced.Entries.First(e => e.Id == "WashSink");
    var reachable = PipeComponent(pipes, basin.X, basin.Y);
    var purifier = advanced.Entries.Single(e => e.Id == "WaterPurifier");
    Require(reachable.Contains((purifier.X + 2, purifier.Y + 2)), "洁具进水接不到净水器出水");
    Require(!reachable.Contains((basin.X + 1, basin.Y + 1)), "净水管和污水管相连");
    var bridge = advanced.Entries.Single(e => e.Id == "LiquidConduitBridge");
    var vent = advanced.Entries.Single(e => e.Id == "LiquidVent");
    var bridgeInput = pipes.Single(p => p.X == bridge.X + 1 && p.Y == bridge.Y);
    Require((bridgeInput.Connections.Value & (4 | 2)) == (4 | 2),
        "液桥白口必须位于污水主线与溢流的分流格");
    var bridgeOutput = PipeComponent(pipes, bridge.X - 1, bridge.Y);
    Require(bridgeOutput.Contains((purifier.X - 1, purifier.Y + 2)) &&
        !bridgeOutput.Contains((vent.X, vent.Y)), "桥绿口必须与溢流隔离");
    Require(advanced.Entries.Any(e => e.Id == "GasVentHighPressure"), "储氧模块缺高压排气口");
    Require(advanced.Entries.Any(e => e.Id == "LuxuryBed"), "舒适床未替换");
    Require(advanced.Entries.Count(e => e.Id == "Bed" && e.Stage == 2) >= 3, "两间宿舍选舒适床时仍应有开局床位");
    Require(advanced.Entries.Count(e => e.Id is "Bed" or "LuxuryBed") ==
        template.Entries.Count(e => e.Id == "Bed"), "舒适床布局仍应保留模板床位数");
    Require(advanced.Entries.Any(e => e.Id == "HydroponicFarm"), "水培砖未替换");
    Require(template.Entries.All(e => e.Id != "LuxuryBed"), "内置模板被修改");
}
foreach (var industry in Industry.All) AssertFootprints(industry);
foreach (var industry in Industry.All.Skip(1))
{
    var gas = industry.Entries.Where(e => e.Id == "GasConduit").ToArray();
    var intake = PipeComponent(gas, -2, 1);
    Require(intake.Contains((-4, 3)) && intake.Contains((-2, 3)), "两台抽气泵要接进过滤器");
    Require(!intake.Contains((-1, 1)) && !intake.Contains((0, 1)), "混合气不能跨接到过滤器出口");
    var hydrogen = PipeComponent(gas, -1, 1);
    Require(hydrogen.Contains((-8, 4)) && !hydrogen.Contains((0, 1)), "氢气和氧气要有独立出口");
    if (industry.Entries.Any(e => e.Id == "GasVentHighPressure"))
    {
        var output = PipeComponent(gas, 7, 4);
        Require(output.Contains((5, 3)) && output.Contains((7, 1)), "高压储氧至少要有两台输出泵");
        Require(!output.Contains((4, 1)), "高压储氧抽气出口和进气管必须隔离");
        Require(industry.Entries.Where(e => e.Id == "InsulationTile").All(e => e.SealLast),
            "单独摆放高压储氧模块时也必须最后封墙");
    }
}

Require(BuildProgress.Next(new[] { (stage: 0, built: false), (stage: 4, built: false) }) == 0, "开局必须先做生存设施");
var draft = new PlacedPlan { Blueprint = six, World = 2, X = 42, Y = 77 };
Require(PlannerSession.VisiblePlan(Mode.Place, draft, true, false, 2) == draft,
    "切换到拆除工具，已确认的中心和原图仍应出现在地图上");
Require(PlannerSession.VisiblePlan(Mode.Place, draft, false, false, 2) == null &&
    PlannerSession.VisiblePlan(Mode.Place, draft, true, false, 3) == null,
    "跟随鼠标的草案和其他星体的草案不应盖在当前地图上");
Require(PlannerSession.VisiblePlan(Mode.Zones, draft, false, false, 2) == draft &&
    PlannerSession.CanResume(Mode.Place, draft, 2) && !PlannerSession.CanResume(Mode.Place, draft, 3),
    "暂存计划的框线也应保留，恢复时仅使用本星体的草案");
var priorities = GuideOrder.Modules(new[]
{
    new ModulePriority(6, 4, GuideIssue.Site),
    new ModulePriority(3, 0, GuideIssue.None),
    new ModulePriority(2, 0, GuideIssue.Material),
    new ModulePriority(8, 0, GuideIssue.Site),
    new ModulePriority(1, 0, GuideIssue.ResearchStation),
    new ModulePriority(4, 0, GuideIssue.Dig),
    new ModulePriority(5, 1, GuideIssue.Research)
}).Select(x => x.Zone);
Require(priorities.SequenceEqual(new[] { 8, 1, 2, 4, 3, 5, 6 }),
    "施工阶段优先于后续冲突；同阶段先处理占地，再处理研究设施、材料和挖掘");
var allowance = GuideOrder.MaterialAllowance(new[]
{
    (stage: 4, zone: 5, amount: 70f), (stage: 0, zone: 1, amount: 40f), (stage: 0, zone: 2, amount: 35f)
}, 100f).ToDictionary(x => (x.stage, x.zone), x => x.covered);
Require(allowance[(0, 1)] == 40f && allowance[(0, 2)] == 35f && allowance[(4, 5)] == 25f,
    "本阶段材料先于后期；两个模块不能重复占用同一份库存");
var display = GuideOrder.PreviewIssues(new[] { (stage: 0, zone: 1), (stage: 0, zone: 2), (stage: 4, zone: 1) },
    0, null).ToArray();
Require(display.SequenceEqual(new[] { 1, 2 }) &&
    GuideOrder.PreviewIssues(new[] { (stage: 0, zone: -1), (stage: 4, zone: -1) }, 4, -1).SequenceEqual(new[] { -1 }),
    "预览仅突出当前范围且能单独查看共用结构");
Require(BuildProgress.Next(new[] { (stage: 0, built: true), (stage: 4, built: false) }) == 4, "跳过已完成阶段");
Require(BuildProgress.Shortfall(1200, 400) == 800, "材料缺口使用合计用量");
Require(BuildProgress.Shortfall(200, 400) == 0, "库存足够时无缺口");
Require(!BuildProgress.HasConnectionConflict(8, 12, 8, true), "未来阶段的邻居没建时不得报缺线");
Require(BuildProgress.HasConnectionConflict(8, 12, 12, true), "相邻管线都已建却断开时需提示");
Require(BuildProgress.HasConnectionConflict(3, 1, 3, true), "已建管线的额外内接要被识别");
Require(!BuildProgress.HasConnectionConflict(8, 12, 12, false), "施工中管段的预建缺边不得报错");
var advancedBath = Modules.Customize(six, new System.Collections.Generic.Dictionary<int,int> { [six.Zones.FindIndex(z => z.Slot == "bath")] = 1 });
Require(advancedBath.Entries.Any(e => e.Id == "WaterPurifier") && advancedBath.Entries.Any(e => e.Id == "LiquidVent"), "冲水厕所需要过滤和溢流");
Require(six.Entries.Any(e => e.Id == "ManualGenerator") && six.Entries.Any(e => e.Id == "Wire"), "起步供氧需要供电回路");
Require(six.Entries.Any(e => e.Id == "Outhouse" && e.Stage == 0), "旱厕在第一阶段");
Require(six.Entries.Any(e => e.Id == "ResearchCenter" && e.Stage < 4), "研究站先于进阶模块");
Require(six.Entries.Single(e => e.Id == "AdvancedResearchCenter").Stage >
    six.Entries.Single(e => e.Id == "ResearchCenter").Stage, "先建基础研究站，再建超级计算机");
Require(six.Entries.First(e => e.Id == "PlanterBox").Stage <
    six.Entries.First(e => e.Id == "DiningTable").Stage, "先处理食物生产，再建餐厅");
foreach (var template in Templates.All)
{
    var bath = template.Zones.FindIndex(z => z.Slot == "bath");
    var starter = template.Entries.Where(e => e.Zone == bath && e.Stage == 0).ToArray();
    Require(starter.Any(e => e.Id == "Tile" && e.X == template.Zones[bath].X + template.Zones[bath].Width && e.Y == 1),
        "第一阶段卫生间必须有外墙");
    Require(starter.Any(e => e.Id == "Tile" && e.X == template.Zones[bath].X && e.Y == 5),
        "第一阶段卫生间必须有顶板");
    Require(template.Entries.Count(e => e.Id == "PlanterBox") >= 15, "开局三人至少预留15株米虱木");
    Require(template.Zones.Where(z => z.Slot == "bath" || z.Name == "餐厅")
        .All(z => z.Width * z.Height <= 64), "原版卫生间和餐厅不能超过64格");
    var clearance = BuildProgress.Clearance(template, Array.Empty<int>(), 0, -1).ToHashSet();
    Require(clearance.Contains((template.Zones[bath].X, 1)), "优先清出洗手间进出通道");
    var lab = template.Zones.FindIndex(z => z.Name == "研究与外部通道");
    Require(template.Entries.Where(e => e.Zone == lab && e.Id == "Door").All(e => e.Stage == 0) &&
        clearance.Contains((template.Zones[lab].X + template.Zones[lab].Width - 1, -4)),
        "从侧门到梯井的路径必须先于卫生间阶段完工");
    Require(!clearance.Any(p => p.y > 4), "施工净空不能挖到卫生间屋顶外");
}

var kitchenCircuit = PipeComponent(six.Entries.Where(e => e.Id == "Wire").ToArray(), -9, -4);
Require(kitchenCircuit.Contains((4, -9)) && kitchenCircuit.Contains((4, -4)) && kitchenCircuit.Contains((-6, -4)),
    "厨房、研究站与起步发电机必须接入供电线路");
Console.WriteLine("PASS: templates, footprints, capacities, JSON, guide priority, material allocation, preview scope, and network layout.");

static void Check(Blueprint blueprint, int people)
{
    blueprint.Validate();
    Require(blueprint.Entries.Count(x => x.Id == "Bed") == people, blueprint.Name + " 床位");
    Require(blueprint.Entries.Count(x => x.Id == "DiningTable") == people, blueprint.Name + " 餐位");
    Require(blueprint.Entries.Count(x => x.Id == "Outhouse") == blueprint.Entries.Count(x => x.Id == "WashBasin"), "同数量洗手设施");
    Require(blueprint.Zones.Any(x => x.Contains(0, 0, false)), "中心属于公共通道");
    var structural = blueprint.Entries.Where(e => e.Id != "Wire").ToList();
    Require(structural.Select(x => (x.X, x.Y)).Distinct().Count() == structural.Count, "预制模板锚点重叠");
    foreach (var item in blueprint.Entries.Where(x => !x.Frame && x.Id != "Wire"))
        Require(blueprint.Zones[item.Zone].Contains(item.X, item.Y, false), "家具位置超出所属分区");
}
static void Require(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

static void AssertFootprints(Blueprint map)
{
    var sizes = new System.Collections.Generic.Dictionary<string, (int w, int h)>
    {
        ["Bed"] = (2,2), ["LuxuryBed"] = (4,2), ["Door"] = (1,2),
        ["WashBasin"] = (2,3), ["Outhouse"] = (2,3), ["WashSink"] = (2,3), ["FlushToilet"] = (2,3),
        ["RationBox"] = (2,2), ["Refrigerator"] = (1,2), ["CookingStation"] = (3,2),
        ["MineralDeoxidizer"] = (1,2), ["ResearchCenter"] = (2,2), ["AdvancedResearchCenter"] = (3,3), ["WaterPurifier"] = (4,3),
        ["Electrolyzer"] = (2,2), ["GasPump"] = (2,2), ["GasFilter"] = (3,1),
        ["RockCrusher"] = (4,4), ["Generator"] = (3,3), ["BatteryMedium"] = (2,2),
        ["ManualGenerator"] = (2,2), ["Battery"] = (1,2)
    };
    var occupied = new System.Collections.Generic.Dictionary<(int x, int y), string>();
    foreach (var entry in map.Entries.Where(e => e.Id is not ("LiquidConduitBridge" or "LiquidConduit" or "GasConduit" or "Wire")))
    {
        var (w,h) = sizes.TryGetValue(entry.Id, out var size) ? size : (1,1);
        for (int y = 0; y < h; y++)
            for (int x = w / 2 - w + 1; x <= w / 2; x++)
            {
                var cell = (entry.X + x, entry.Y + y);
                Require(occupied.TryAdd(cell, entry.Id),
                    $"{map.Name} {entry.Id} 与 {(occupied.TryGetValue(cell, out var owner) ? owner : "")} 在 {cell} 重叠");
            }
    }
}
static System.Collections.Generic.HashSet<(int x, int y)> PipeComponent(Entry[] pipes, int x, int y)
{
    var result = new System.Collections.Generic.HashSet<(int, int)>();
    var todo = new System.Collections.Generic.Queue<(int x, int y)>();
    var byCell = pipes.ToDictionary(p => (p.X, p.Y));
    todo.Enqueue((x, y));
    while (todo.TryDequeue(out var cell))
    {
        if (!result.Add(cell)) continue;
        var pipe = byCell[cell];
        foreach (var (dx, dy, flag) in new[] { (-1, 0, 1), (1, 0, 2), (0, 1, 4), (0, -1, 8) })
            if ((pipe.Connections.Value & flag) != 0) todo.Enqueue((cell.x + dx, cell.y + dy));
    }
    return result;
}
