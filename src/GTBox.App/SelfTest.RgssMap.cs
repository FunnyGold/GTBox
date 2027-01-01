using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>P1-2：RGSS 实时地图数据协议的纯静态测试（RUBY 语法与实机安装另走 RgssCheat 自测/真机）。</summary>
public static partial class SelfTest
{
    private static void TestRgssMapProbe()
    {
        var g = new GameEntry { Id = "game-a", EngineId = "vxace", Title = "sample" };
        var outp = RgssMapProbe.OutputPath(g);
        Check("P1-2 RGSS 地图：快照写到 GTBox live-map/<gameId>.json",
            outp.Contains("live-map") && outp.EndsWith("game-a.json"), outp);
        Check("P1-2 RGSS 地图：传送命令文件是独立 .cmd（不覆盖快照）",
            RgssMapProbe.CommandPath(g).EndsWith("game-a.cmd")
            && RgssMapProbe.CommandPath(g) != RgssMapProbe.OutputPath(g), RgssMapProbe.CommandPath(g));
        var snip = RgssMapProbe.BuildRubySnippet(g);
        Check("P1-2 RGSS 地图：Ruby 只读探针读 $game_map/$game_player/passable? 并写 OUT",
            snip.Contains("module MapProbe") && snip.Contains("$game_map") && snip.Contains("$game_player")
            && snip.Contains("passable?") && snip.Contains("File.open(OUT") && !snip.Contains("__MAP_OUT__"),
            "ok");
        Check("P1-2 RGSS 地图：Ruby 探针消费 teleport 命令并用 reserve_transfer",
            snip.Contains("def consume_command") && snip.Contains("'teleport'") && snip.Contains("reserve_transfer")
            && snip.Contains("File.delete(CMD)") && !snip.Contains("__MAP_CMD__"), "ok");
        var code = RgssCheats.BuildRubyScript(new CheatOptions { GodMode = true }, g);
        Check("P1-2 RGSS 地图：安装的脚本包含 MapProbe + Scene_Map 每次 update 调 tick",
            code.Contains("GTBoxCheats::MapProbe.tick") && code.Contains("module MapProbe")
            && code.Contains("VERSION = \"1.3.0\"") && code.Contains(g.Id + ".json"), "ok");
        var xp = new GameEntry { Id = "game-xp", EngineId = "xp", Title = "legacy" };
        var legacy = RgssCheats.BuildRubyScript(new CheatOptions(), xp);
        Check("P1-2 RGSS 地图：XP/VX 的 legacy 模板也挂 MapProbe.tick（保持 Ruby 1.8 兼容写法）",
            legacy.Contains("GTBoxCheats::MapProbe.tick") && legacy.Contains("module MapProbe")
            && legacy.Contains("game-xp.json") && legacy.Contains("game-xp.cmd")
            && !legacy.Contains("__MAP_OUT__") && !legacy.Contains("__MAP_CMD__"), "ok");
        Check("P1-2 RGSS 地图：输出路径中的反斜杠/单引号被转义成 Ruby 单引号字符串",
            snip.Contains("OUT = '") && !snip.Contains("OUT = ''"), "ok");
    }

    private static void TestRgssTeleportReached()
    {
        var ok = new RuntimeModifierState { IsRgss = true, Ok = true, MapId = 3, PlayerX = 8, PlayerY = 7 };
        Check("T2 地图页传送：真实状态 Ok 且 PlayerX/Y 匹配才算到达",
            NativeHostWindow.IsTeleportReached(ok, 8, 7), "ok");
        Check("T2 地图页传送：PlayerX/Y 任一不匹配不算到达",
            !NativeHostWindow.IsTeleportReached(ok, 8, 6) && !NativeHostWindow.IsTeleportReached(ok, 9, 7), "ok");
        Check("T2 地图页传送：Ok=false/null/负坐标不算到达",
            !NativeHostWindow.IsTeleportReached(new RuntimeModifierState { IsRgss = true, Ok = false, PlayerX = 8, PlayerY = 7 }, 8, 7)
            && !NativeHostWindow.IsTeleportReached(null, 8, 7)
            && !NativeHostWindow.IsTeleportReached(new RuntimeModifierState { IsRgss = true, Ok = true, PlayerX = -1, PlayerY = -1 }, -1, -1), "ok");
    }
}
