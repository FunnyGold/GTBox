using System.IO;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>Ren'Py 发布版（只有 .rpyc）的译文覆盖层：generate / write / remove 与转义。</summary>
public static partial class SelfTest
{
    private static void TestRenpyOverlay(string root)
    {
        var dir = Path.Combine(root, "RenpyOverlayGame");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(Path.Combine(dir, "game"));
        File.WriteAllText(Path.Combine(dir, "game", "script.rpyc"), "dummy");

        var game = new GameEntry
        {
            Id = "test-renpy-overlay", RootDir = dir, ExePath = Path.Combine(dir, "game.exe"),
            EngineId = "renpy", EngineName = "Ren'Py", Title = "RenpyOverlay"
        };

        var pairs = new List<(string Original, string Translated)>
        {
            ("Hello \"world\"", "你好"),
            ("Same", "Same"),                    // 原文==译文 → 跳过
            ("Line1\nLine2", "甲\n乙"),
            ("Hello \"world\"", "重复的"),        // 同一句 → 去重（保留第一次）
        };
        var content = RenpyTranslationOverlay.Build(pairs);
        Check("Ren'Py 覆盖层：生成官方 translate None strings 块",
            content.Contains("translate None strings:", StringComparison.Ordinal), $"{content.Length} 字符");
        Check("Ren'Py 覆盖层：同一句去重、原文==译文的跳过",
            content.Split("old \"").Length - 1 == 2 && !content.Contains("Same", StringComparison.Ordinal),
            "");
        Check("Ren'Py 覆盖层：引号与换行被转义",
            content.Contains("\\\"world\\\"", StringComparison.Ordinal) &&
            content.Contains("\\n", StringComparison.Ordinal), "");

        var path = RenpyTranslationOverlay.OverlayPath(game);
        var (ok, msg, n) = RenpyTranslationOverlay.Write(game, pairs);
        Check("Ren'Py 覆盖层：写入 game\\gtbox_translations.rpy",
            ok && path is not null && File.Exists(path) && n == 2, msg);

        // 模拟 Ren'Py 启动后编译出的 .rpyc：卸载必须一并删掉，否则等于没卸
        var rpyc = path is null ? null : Path.ChangeExtension(path, ".rpyc");
        if (rpyc is not null) File.WriteAllText(rpyc, "compiled");
        var (rok, rmsg) = RenpyTranslationOverlay.Remove(game);
        Check("Ren'Py 覆盖层：卸载删掉 .rpy 与 .rpyc",
            rok && path is not null && !File.Exists(path) && rpyc is not null && !File.Exists(rpyc), rmsg);
        Check("Ren'Py 覆盖层：卸载不动游戏原有脚本",
            File.ReadAllText(Path.Combine(dir, "game", "script.rpyc")) == "dummy", "");
    }
}
