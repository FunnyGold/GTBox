using System.Text.Json;
using GTBox.Core.Runtime;

namespace GTBox.App;

/// <summary>P1-1 MV/MZ 实时地图探针的纯数据测试（不启动游戏）。</summary>
public static partial class SelfTest
{
    private static void TestMvMzMapProbe()
    {
        Check("P1 地图探针：脚本只读 $gameMap/$dataMap/$gamePlayer/checkPassage",
            MvMzMapProbe.ProbeScript.Contains("$gameMap") && MvMzMapProbe.ProbeScript.Contains("$dataMap")
            && MvMzMapProbe.ProbeScript.Contains("$gamePlayer") && MvMzMapProbe.ProbeScript.Contains("checkPassage")
            && MvMzMapProbe.ProbeScript.Contains("events"), "ok");

        var payload = "{\"ok\":true,\"waiting\":false,\"id\":12,\"name\":\"王都\",\"width\":3,\"height\":2," +
                      "\"tileWidth\":48,\"tileHeight\":48,\"player\":{\"x\":1,\"y\":0,\"d\":2}," +
                      "\"events\":[{\"id\":3,\"x\":2,\"y\":1,\"name\":\"宝箱\"},{\"id\":6,\"x\":0,\"y\":1,\"name\":\"守卫\"}]," +
                      "\"cells\":\"101110\"}";
        var quoted = JsonSerializer.Serialize(payload); // 模拟 ExecuteScriptAsync 返回的外层 JSON 字符串
        var s = MvMzMapProbe.Parse(quoted);
        Check("P1 地图探针：解析 WebView2 外层引号 + 地图/玩家/事件",
            s.HasMap && s.MapId == 12 && s.Name == "王都" && s.Width == 3 && s.Height == 2
            && s.TileWidth == 48 && s.TileHeight == 48 && s.PlayerX == 1 && s.PlayerY == 0 && s.PlayerDirection == 2
            && s.Events.Count == 2 && s.Events[0].Id == 3 && s.Events[0].Name == "宝箱" && s.Events[1].X == 0,
            $"id={s.MapId}, {s.Width}×{s.Height}, events={s.Events.Count}, err={s.Error}");
        Check("P1 地图探针：逐格通行性索引 cells[y*width+x]",
            s.IsPassable(0, 0) && !s.IsPassable(1, 0) && s.IsPassable(2, 0) && s.IsPassable(0, 1) && s.IsPassable(1, 1)
            && !s.IsPassable(2, 1) && !s.IsPassable(3, 0), s.Cells);
        Check("P1 地图探针：直接 JSON 对象（未加引号）也能解析", MvMzMapProbe.Parse(payload).HasMap);
        Check("P1-3 事件页：旧快照缺 pages/trigger/canTrigger 字段时安全回落默认值",
            s.Events[0].Pages == 0 && s.Events[0].PageIndex == -1 && s.Events[0].Trigger == -1
            && !s.Events[0].CanTrigger && s.Events[0].Conditions == "", "ok");
        var pagePayload = "{\"ok\":true,\"waiting\":false,\"id\":12,\"name\":\"王都\",\"width\":2,\"height\":1," +
                          "\"player\":{\"x\":0,\"y\":0,\"d\":2},\"cells\":\"11\"," +
                          "\"events\":[{\"id\":3,\"x\":1,\"y\":0,\"name\":\"宝箱\",\"pages\":2,\"pageIndex\":1,\"trigger\":0,\"canTrigger\":true," +
                          "\"conditions\":{\"switch1Valid\":true,\"switch1Id\":12,\"variableValid\":true,\"variableId\":5,\"variableValue\":3," +
                          "\"selfSwitchValid\":true,\"selfSwitchCh\":\"A\"}}]}";
        var sp = MvMzMapProbe.Parse(pagePayload);
        var pe = sp.Events.Count > 0 ? sp.Events[0] : new RuntimeMapEvent();
        Check("P1-3 事件页：解析 pages/pageIndex/trigger/canTrigger",
            pe.Pages == 2 && pe.PageIndex == 1 && pe.Trigger == 0 && pe.CanTrigger && pe.TriggerLabel == "确定键 / 调查",
            $"pages={pe.Pages}, idx={pe.PageIndex}, trigger={pe.Trigger}, can={pe.CanTrigger}");
        Check("P1-3 事件页：出现条件转中文摘要（开关/变量/独立开关）",
            pe.Conditions.Contains("开关 12 = ON") && pe.Conditions.Contains("变量 5 ≥ 3")
            && pe.Conditions.Contains("独立开关 A = ON"), pe.Conditions);
        var rgssPagePayload = "{\"ok\":true,\"waiting\":false,\"id\":96,\"name\":\"D 标题\",\"width\":2,\"height\":1," +
                              "\"player\":{\"x\":0,\"y\":0,\"d\":2},\"cells\":\"11\"," +
                              "\"events\":[{\"id\":3,\"x\":1,\"y\":0,\"name\":\"文字<色调对象外>\",\"pages\":1,\"pageIndex\":0,\"trigger\":0,\"canTrigger\":true," +
                              "\"conditions\":\"变量 113 ≥ 3 · 开关 12 = ON\"},{\"id\":1,\"x\":0,\"y\":0,\"name\":\"主线\",\"pages\":1,\"pageIndex\":0,\"trigger\":4,\"canTrigger\":true,\"conditions\":\"无条件\"}]}";
        var sr = MvMzMapProbe.Parse(rgssPagePayload);
        Check("P1-3 事件页：RGSS 字符串 conditions 原样解析（中文摘要，不要求对象）",
            sr.Events.Count == 2 && sr.Events[0].Conditions == "变量 113 ≥ 3 · 开关 12 = ON"
            && sr.Events[1].Conditions == "无条件" && sr.Events[1].Trigger == 4 && sr.Events[1].TriggerLabel == "并行处理",
            $"{sr.Events.Count}: {(sr.Events.Count > 0 ? sr.Events[0].Conditions : "")} / {(sr.Events.Count > 1 ? sr.Events[1].Conditions : "")}");
        var waiting = MvMzMapProbe.Parse("\"{\\\"ok\\\":false,\\\"waiting\\\":true}\"");
        Check("P1 地图探针：标题/战斗无 $dataMap → waiting，不报错也不显示假地图",
            !waiting.Ok && waiting.Waiting && !waiting.HasMap && waiting.Error.Length == 0, $"waiting={waiting.Waiting}");
        var bad = MvMzMapProbe.Parse("{\"ok\":true,\"width\":3,\"height\":2,\"cells\":\"101\"}");
        Check("P1 地图探针：cells 长度不一致拒绝（不画出错位地图）", !bad.HasMap && bad.Error.Contains("cells"), bad.Error);
        Check("P1 地图探针：非法响应不抛异常", MvMzMapProbe.Parse("not-json").Error.Length > 0
            && MvMzMapProbe.Parse(null).Error.Length > 0, "ok");
    }

    private static void TestMvMzMapAnalysis()
    {
        var s = new RuntimeMapSnapshot
        {
            Ok = true, Width = 6, Height = 4, PlayerX = 1, PlayerY = 1,
            Cells = "111110" + "110010" + "100010" + "001100"
        };
        var hidden = RuntimeMapAnalysis.FindHiddenPathCandidates(s);
        Check("P1 隐藏路径（估算）：玩家可达区之外的 2 格小连通块被标为候选",
            hidden.Count == 2 && hidden.Contains(3 * 6 + 2) && hidden.Contains(3 * 6 + 3),
            string.Join(",", hidden.OrderBy(i => i)));
        Check("P1 隐藏路径（估算）：不是把普通可达区标出来", !hidden.Contains(1 * 6 + 4) && !hidden.Contains(0));
        Check("P1 隐藏路径（估算）：超过 maxComponentSize 的候选被过滤",
            RuntimeMapAnalysis.FindHiddenPathCandidates(s, 1).Count == 0);
        Check("P1 隐藏路径（估算）：等待地图/玩家不在可通行格时不猜测",
            RuntimeMapAnalysis.FindHiddenPathCandidates(new RuntimeMapSnapshot { Ok = false }).Count == 0
            && RuntimeMapAnalysis.FindHiddenPathCandidates(new RuntimeMapSnapshot
            {
                Ok = true, Width = 2, Height = 2, PlayerX = 0, PlayerY = 0, Cells = "0111"
            }).Count == 0);
    }

    private static void TestMapEventClassifier()
    {
        var chest = new RuntimeMapEvent { Id = 3, Name = "宝箱" };
        var enemy = new RuntimeMapEvent { Id = 6, Name = "Enemy 守卫" };
        var npc = new RuntimeMapEvent { Id = 5, Name = "村民" };
        var tp = new RuntimeMapEvent { Id = 8, Name = "传送点" };
        var other = new RuntimeMapEvent { Id = 9, Name = "D 标题" };
        Check("P1-3 事件类型（按名称估算）：宝箱/敌人/NPC/传送点/其它",
            RuntimeMapClassifier.Classify(chest) == "宝箱" && RuntimeMapClassifier.Classify(enemy) == "敌人"
            && RuntimeMapClassifier.Classify(npc) == "NPC" && RuntimeMapClassifier.Classify(tp) == "传送点"
            && RuntimeMapClassifier.Classify(other) == "其它",
            $"{RuntimeMapClassifier.Classify(chest)}/{RuntimeMapClassifier.Classify(enemy)}/{RuntimeMapClassifier.Classify(npc)}/{RuntimeMapClassifier.Classify(tp)}/{RuntimeMapClassifier.Classify(other)}");
        Check("P1-3 事件筛选：全部包含、指定类别只含对应事件",
            RuntimeMapClassifier.Matches(chest, "全部") && RuntimeMapClassifier.Matches(chest, "宝箱")
            && !RuntimeMapClassifier.Matches(chest, "敌人") && RuntimeMapClassifier.Matches(enemy, "敌人")
            && RuntimeMapClassifier.Matches(tp, "传送点") && RuntimeMapClassifier.Matches(other, "其它"));
        Check("P1-3 事件分类：空名称/空事件不抛异常，归其它",
            RuntimeMapClassifier.Classify(null) == "其它" && RuntimeMapClassifier.Classify(new RuntimeMapEvent { Name = "" }) == "其它");
    }
}
