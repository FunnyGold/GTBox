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

        // 字体覆盖：GTBOX_CJK_FONT 指向的本机字体优先复制进游戏 game 目录，实际选中字体写入覆盖层注释；
        // 指向不存在的文件时不得崩溃，回退系统候选或保持覆盖层可写。自测用假字体只验证复制/回退链路，不启动 Ren'Py。
        var envDir = Path.Combine(root, "RenpyOverlayFontEnv");
        var envPrev = Environment.GetEnvironmentVariable(RenpyTranslationOverlay.CjkFontEnvVar);
        try
        {
            if (Directory.Exists(envDir)) Directory.Delete(envDir, true);
            var envGameDir = Path.Combine(envDir, "game");
            Directory.CreateDirectory(envGameDir);
            File.WriteAllText(Path.Combine(envDir, "game.exe"), "MZ");
            var envGame = new GameEntry
            {
                Id = "test-renpy-font-env", RootDir = envDir, ExePath = Path.Combine(envDir, "game.exe"),
                EngineId = "renpy", EngineName = "Ren'Py", Title = "RenpyFontEnv"
            };
            var fakeFont = Path.Combine(envDir, "custom-test-font.otf");
            var fakeBytes = new byte[100001];
            fakeBytes[0] = (byte)'O'; fakeBytes[1] = (byte)'T'; fakeBytes[2] = (byte)'T'; fakeBytes[3] = (byte)'O';
            File.WriteAllBytes(fakeFont, fakeBytes);
            var envPairs = new List<(string Original, string Translated)> { ("Hello", "你好") };
            var envOverlay = Path.Combine(envGameDir, RenpyTranslationOverlay.FileName);
            var envDst = Path.Combine(envGameDir, RenpyTranslationOverlay.CjkFontName);
            // 版本策略纯检查：8.x 优先宽字库；7.x/无版本文件保持保守默认。
            Directory.CreateDirectory(Path.Combine(envDir, "renpy"));
            File.WriteAllText(Path.Combine(envDir, "renpy", "vc_version.py"), "version = '8.4.1.25071908'\n");
            var wide8 = RenpyTranslationOverlay.ShouldPreferWideCjkFont(envGameDir);
            File.WriteAllText(Path.Combine(envDir, "renpy", "vc_version.py"), "version = '7.6.3.230918'\n");
            var old7 = RenpyTranslationOverlay.ShouldPreferWideCjkFont(envGameDir);
            File.Delete(Path.Combine(envDir, "renpy", "vc_version.py"));
            var unknown = RenpyTranslationOverlay.ShouldPreferWideCjkFont(envGameDir);
            Check("Ren'Py 覆盖层字体：Ren'Py8 默认优先宽字库，7/未知版本保持 SimHei 优先",
                wide8 && !old7 && !unknown, $"8={wide8} 7={old7} unknown={unknown}");

            Environment.SetEnvironmentVariable(RenpyTranslationOverlay.CjkFontEnvVar, fakeFont);
            var (eok, emsg, _) = RenpyTranslationOverlay.Write(envGame, envPairs);
            Check("Ren'Py 覆盖层字体：GTBOX_CJK_FONT 绝对路径优先并复制到游戏内",
                eok && File.Exists(envDst) && new FileInfo(envDst).Length == fakeBytes.Length &&
                emsg.Contains("由 GTBOX_CJK_FONT 指定", StringComparison.Ordinal), emsg);
            Check("Ren'Py 覆盖层字体：实际选中字体写入覆盖层注释",
                File.Exists(envOverlay) && File.ReadAllText(envOverlay).Contains("# GTBox CJK 字体：custom-test-font.otf", StringComparison.Ordinal), "");

            // 环境变量指向不存在文件：删除已有目标后重写，不应崩溃；覆盖层照常写出并记录回退/不可用原因。
            File.Delete(envDst);
            Environment.SetEnvironmentVariable(RenpyTranslationOverlay.CjkFontEnvVar, Path.Combine(envDir, "no-such-font.otf"));
            var (fok, fmsg, _) = RenpyTranslationOverlay.Write(envGame, envPairs);
            Check("Ren'Py 覆盖层字体：指定字体不存在时不崩溃并回退",
                fok && File.Exists(envOverlay) && fmsg.Contains("不存在或不可用", StringComparison.Ordinal) &&
                File.ReadAllText(envOverlay).Contains("GTBox CJK 字体", StringComparison.Ordinal), fmsg);
        }
        finally
        {
            Environment.SetEnvironmentVariable(RenpyTranslationOverlay.CjkFontEnvVar, envPrev);
            try { if (Directory.Exists(envDir)) Directory.Delete(envDir, true); } catch { }
        }
    }
}
