using System.IO;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Runtime;
using GTBox.Core.Storage;

namespace GTBox.Core.CommandLine;

/// <summary>MV/MZ 注入模式：启动游戏并用 CDP 注入译文（不改游戏文件）。</summary>
public static class InjectCommand
{
    public static int Run(string[] args)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i].TrimStart('-');
            o[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        }

        if (!o.TryGetValue("game", out var gamePath) || string.IsNullOrWhiteSpace(gamePath))
        {
            Console.WriteLine("用法：inject --game <游戏目录或 exe> [--seconds 30] [--shot 截图.png]");
            return 1;
        }

        var probe = gamePath;
        if (Directory.Exists(probe))
        {
            var exes = EngineDetector.FindCandidateExes(probe);
            if (exes.Count == 0) { Console.WriteLine("目录里没有找到 exe：" + probe); return 1; }
            probe = exes[0];
        }
        if (!File.Exists(probe)) { Console.WriteLine("找不到文件：" + probe); return 1; }

        var det = EngineDetector.Detect(probe);
        var game = new GameEntry
        {
            Id = LibraryStore.ComputeId(probe),
            ExePath = det.ExePath, RootDir = det.RootDir,
            EngineId = det.EngineId, EngineName = det.EngineName, Title = det.Title
        };
        if (game.EngineId != "mv" && game.EngineId != "mz")
            Console.WriteLine($"提示：{game.EngineName} 不是 MV/MZ，注入脚本只 hook MV/MZ 的 Bitmap.drawText，可能无效。");

        var project = ProjectStore.Load(game.Id);
        if (project is null || project.Segments.Count == 0)
        {
            Console.WriteLine("还没有项目：先跑一次 extract。");
            return 1;
        }
        var dict = RuntimeDictionary.FromSegments(project.Segments);
        Console.WriteLine($"词典 {dict.Entries.Count} 条（项目 {project.Segments.Count} 条）");
        if (dict.Entries.Count == 0) { Console.WriteLine("没有已翻译的条目，注入没有意义。"); return 2; }

        var res = MvMzInjector.LaunchAsync(game, dict, Console.WriteLine, 40).GetAwaiter().GetResult();
        Console.WriteLine(res.ToString());

        var seconds = o.TryGetValue("seconds", out var sv) && int.TryParse(sv, out var s2) ? s2 : 10;
        if (o.TryGetValue("shot", out var shot) && res.Client is not null)
        {
            try { res.Client.ScreenshotAsync(shot).GetAwaiter().GetResult(); Console.WriteLine("截图：" + shot); }
            catch (Exception ex) { Console.WriteLine("截图失败：" + ex.Message); }
        }
        // 评测钩子：--eval <js 文件> 在页面里跑一段 JS 并打印结果（验"实际效果"用）
        if (o.TryGetValue("eval", out var evalPath) && System.IO.File.Exists(evalPath) && res.Client is not null)
        {
            try
            {
                var js = System.IO.File.ReadAllText(evalPath);
                var ev = res.Client.EvaluateStringAsync(js, 20000).GetAwaiter().GetResult();
                Console.WriteLine("评测结果：" + ev);
            }
            catch (Exception ex) { Console.WriteLine("评测失败：" + ex.Message); }
        }

        Console.WriteLine($"保持 {seconds} 秒…");
        Thread.Sleep(seconds * 1000);

        // 再读一次状态（跑了这么久应该已经有命中）
        if (res.Client is not null)
        {
            try
            {
                var again = res.Client.EvaluateStringAsync(MvMzInjector.StatsExpression).GetAwaiter().GetResult();
                Console.WriteLine("最终状态：" + again);
            }
            catch { }
        }
        try { res.Process?.Kill(true); } catch { }
        try { res.Client?.DisposeAsync().AsTask().Wait(2000); } catch { }
        return res.Ok ? 0 : 1;
    }
}
