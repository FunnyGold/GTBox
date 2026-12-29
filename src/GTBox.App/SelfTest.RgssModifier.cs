using GTBox.Core.Engines;

namespace GTBox.App;

/// <summary>Round107：RGSS(VX Ace) 悬浮层注入修改器的命令/状态/文案契约测试（不启动游戏）。</summary>
public static partial class SelfTest
{
    private static void TestRgssModifier()
    {
        Check("RGSS 悬浮层修改器：动作 Ruby 构建（金钱+10000/无敌/穿墙/不遇敌/移速/全部恢复默认）",
            RgssModifier.TryBuildActionRuby(RgssModifier.ActionGoldAdd10000, out var gold, out _) && gold == "$game_party.gain_gold(10000)"
            && RgssModifier.TryBuildActionRuby(RgssModifier.ActionToggleGod, out var god, out _) && god.Contains("::GTBoxCheats.god = !::GTBoxCheats.god?")
            && RgssModifier.TryBuildActionRuby(RgssModifier.ActionToggleWall, out var wall, out _) && wall.Contains("::GTBoxCheats.noclip = !::GTBoxCheats.noclip?")
            && RgssModifier.TryBuildActionRuby(RgssModifier.ActionToggleNoEncounter, out var ne, out _) && ne.Contains("::GTBoxCheats.no_encounter = !::GTBoxCheats.no_encounter?")
            && RgssModifier.TryBuildActionRuby("speed_set:2", out var sp2, out _) && sp2 == "::GTBoxCheats.speed = 2"
            && RgssModifier.TryBuildActionRuby(RgssModifier.ActionRestoreAll, out var rest, out _) && rest.Contains("::GTBoxCheats.speed = 1"), "ok");

        Check("RGSS 悬浮层修改器：非法/越界动作拒绝（不抛异常）",
            !RgssModifier.TryBuildActionRuby("nope", out _, out _)
            && !RgssModifier.TryBuildActionRuby("speed_set:9", out _, out _)
            && !RgssModifier.TryBuildActionRuby(null, out _, out _), "ok");

        var stateRuby = RgssModifier.BuildStateRuby(@"C:\tmp\state.json");
        var c1 = stateRuby.Contains("$game_party.gold");
        var c2 = stateRuby.Contains("::GTBoxCheats.god?");
        var c3 = stateRuby.Contains("::GTBoxCheats.noclip?");
        var c4 = stateRuby.Contains("::GTBoxCheats.no_encounter?");
        var c5 = stateRuby.Contains("$game_map") && stateRuby.Contains("_map.map_id");
        var c6 = stateRuby.Contains("$game_player.x");
        var c7 = stateRuby.Contains("modifiedCount");
        var c8 = stateRuby.Contains(@"C:\\tmp\\state.json");
        var c9 = stateRuby.Contains("inGame") && stateRuby.Contains("map_id.to_i > 0");
        Check("RGSS 悬浮层修改器：状态查询 Ruby 只读真实游戏变量并写 JSON（gold/god/wall/noEncounter/speed/mapId/playerX/playerY/modifiedCount）",
            c1 && c2 && c3 && c4 && c5 && c6 && c7 && c8 && c9, $"gold={c1} god={c2} wall={c3} ne={c4} map={c5} px={c6} mod={c7} path={c8} inGame={c9}");

        var st = RgssModifier.ParseState("{\"ok\":true,\"inGame\":true,\"gold\":10000,\"god\":true,\"wall\":false,\"noEncounter\":false,\"speed\":2,\"mapId\":96,\"mapName\":\"D 标题\",\"playerX\":1,\"playerY\":0,\"modifiedCount\":2}");
        var titleSt = RgssModifier.ParseState("{\"ok\":true,\"inGame\":false,\"gold\":0,\"god\":false,\"wall\":false,\"noEncounter\":false,\"speed\":1,\"mapId\":0,\"mapName\":\"\",\"playerX\":-1,\"playerY\":-1,\"modifiedCount\":0}");
        Check("RGSS 悬浮层修改器：状态 JSON 解析（gold/god/speed/map/player/modifiedCount/IsRgss）",
            st is not null && st.Ok && st.IsRgss && st.InGame && st.Gold == 10000 && st.God && !st.Wall && !st.NoEncounter && st.Speed == 2
            && st.MapId == 96 && st.MapName == "D 标题" && st.PlayerX == 1 && st.PlayerY == 0 && st.ModifiedCount == 2
            && titleSt is not null && titleSt.Ok && !titleSt.InGame, "ok");
        var bad = RgssModifier.ParseState("{\"ok\":false,\"error\":\"NameError: GTBoxCheats\"}");
        Check("RGSS 悬浮层修改器：失败状态 JSON 保留可读错误；空/坏 JSON 返回 null",
            bad is not null && !bad.Ok && bad.Error.Contains("NameError") && RgssModifier.ParseState("not-json") is null && RgssModifier.ParseState("") is null, "ok");

        var injectedCap = RgssAdoptHonesty.OverlayCapabilities(true, true, false, true, true, false, true);
        var injectedText = RgssAdoptHonesty.OverlayCheatTextVxAce(false, true, true, false) ?? "";
        Check("RGSS 悬浮层修改器：注入后文案/能力以悬浮层“修改”页为主入口（F8 降为辅助；脚本安装为兼容备选）",
            injectedCap.Cheat.Contains("悬浮层修改器") && injectedText.Contains("本悬浮层“修改”页") && injectedText.Contains("游戏内 F8 修改器仅作辅助")
            && injectedText.Contains("兼容备选"), injectedCap.Cheat);
    }
}
