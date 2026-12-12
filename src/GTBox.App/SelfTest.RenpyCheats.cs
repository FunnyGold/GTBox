using System.IO;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>Ren'Py 作弊脚本（game\gtbox_cheats.rpy）的安装/卸载自测。</summary>
public static partial class SelfTest
{
    private static void TestRenpyCheats(string root)
    {
        var dir = Path.Combine(root, "RenpyCheatGame");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(Path.Combine(dir, "game"));
        File.WriteAllText(Path.Combine(dir, "game", "script.rpyc"), "dummy");

        var game = new GameEntry
        {
            Id = "test-renpy-cheat", RootDir = dir, ExePath = Path.Combine(dir, "game.exe"),
            EngineId = "renpy", EngineName = "Ren'Py", Title = "Test Renpy"
        };

        Check("Ren'Py 作弊：认得出 Ren'Py 引擎", RenpyCheats.Supports(game), game.EngineId);
        Check("Ren'Py 作弊：找到 game 目录", RenpyCheats.GameDir(game) is not null, RenpyCheats.GameDir(game) ?? "(无)");

        var (ok, msg) = RenpyCheats.Install(game);
        var path = RenpyCheats.ScriptPath(game);
        Check("Ren'Py 作弊：安装写出 gtbox_cheats.rpy", ok && path is not null && File.Exists(path), msg);
        Check("Ren'Py 作弊：IsInstalled 为真", RenpyCheats.IsInstalled(game), "");

        var text = path is not null && File.Exists(path) ? File.ReadAllText(path) : "";
        Check("Ren'Py 作弊：脚本带 F8 键位与面板 screen",
            text.Contains("K_F8") && text.Contains("screen gtbox_cheats"), $"{text.Length} 字符");
        Check("Ren'Py 作弊：脚本没被 C# 三引号截断", !text.Contains("\"\"\""), "");
        Check("Ren'Py 作弊：脚本开了控制台", text.Contains("config.console = True"), "");

        var before = File.ReadAllText(Path.Combine(dir, "game", "script.rpyc"));
        // Ren'Py 会把 .rpy 编译成 .rpyc：卸载必须两个都删，否则作弊等于没卸掉
        var rpyc = Path.ChangeExtension(path, ".rpyc");
        if (rpyc is not null) File.WriteAllText(rpyc, "compiled");
        var (uok, umsg) = RenpyCheats.Uninstall(game);
        Check("Ren'Py 作弊：卸载删掉脚本", uok && path is not null && !File.Exists(path), umsg);
        Check("Ren'Py 作弊：卸载同时删掉 Ren'Py 编译出的 .rpyc",
            rpyc is not null && !File.Exists(rpyc), rpyc is { } p2 && File.Exists(p2) ? "rpyc 还在" : "已删");
        Check("Ren'Py 作弊：卸载不动游戏原有脚本",
            File.ReadAllText(Path.Combine(dir, "game", "script.rpyc")) == before, "");
        Check("Ren'Py 作弊：IsInstalled 变假", !RenpyCheats.IsInstalled(game), "");
    }
}
