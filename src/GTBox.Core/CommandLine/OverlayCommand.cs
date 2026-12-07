using System.IO;
using System.Text;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Overlay;
using GTBox.Core.Storage;

namespace GTBox.Core.CommandLine;

/// <summary>
/// 外挂字幕模式（Electron）：生成外挂包 + 带调试端口启动游戏并注入脚本。
/// 只写 <c>data\overlay\</c>，不改游戏文件。
/// </summary>
public static class OverlayCommand
{
    public static int Run(string[] args)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i].TrimStart('-');
            var val = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
            o[key] = val;
        }

        if (!o.TryGetValue("game", out var path) || string.IsNullOrWhiteSpace(path))
        {
            Console.WriteLine(@"用法：
  GTBox.exe --cli overlay --game <游戏目录或exe> --build            （从翻译项目生成外挂包）
  GTBox.exe --cli overlay --game <游戏目录或exe> --launch [--seconds 20] [--screenshot 截图.png]
外挂包位置：data\overlay\<游戏ID>.json（不改游戏文件）");
            return 1;
        }

        if (Directory.Exists(path))
        {
            var exes = EngineDetector.FindCandidateExes(path);
            if (exes.Count == 0) { Console.WriteLine("目录里没有找到 exe：" + path); return 1; }
            path = exes[0];
        }
        if (!File.Exists(path)) { Console.WriteLine("找不到文件：" + path); return 1; }

        var det = EngineDetector.Detect(path);
        var game = new GameEntry
        {
            Id = LibraryStore.ComputeId(path),
            ExePath = det.ExePath,
            RootDir = det.RootDir,
            EngineId = det.EngineId,
            EngineName = EngineCatalog.Get(det.EngineId).Name,
            Title = det.Title
        };
        Console.WriteLine($"游戏：{game.Title}（{game.EngineId}）");
        Console.WriteLine($"外挂包：{OverlayPackage.PathFor(game.Id)}");

        if (o.ContainsKey("build"))
        {
            var project = ProjectStore.Load(game.Id);
            if (project is null)
            {
                Console.WriteLine("还没有翻译项目（先 extract + translate），没法生成外挂包。");
                return 1;
            }
            var pkg = OverlayPackage.FromProject(project);
            if (pkg.Count == 0)
            {
                Console.WriteLine("项目里没有已翻译的条目，外挂包是空的。");
                return 1;
            }
            pkg.Save();
            Console.WriteLine($"已生成外挂包：{pkg.Count} 条（原文→译文）");
        }

        if (o.ContainsKey("launch"))
        {
            var pkg = OverlayPackage.Load(game.Id);
            if (pkg is null || pkg.Count == 0)
            {
                Console.WriteLine("还没有外挂包。先加 --build，或在 GTBox 里翻译几条。");
                return 1;
            }

            var seconds = o.TryGetValue("seconds", out var s) && int.TryParse(s, out var n) ? Math.Max(3, n) : 20;
            var screenshot = o.TryGetValue("screenshot", out var shot) ? shot : null;

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(seconds + 60));
            OverlaySession session;
            try
            {
                session = ElectronOverlayLauncher.StartAsync(game, pkg, Console.WriteLine,
                    readyTimeoutSeconds: 30, cts.Token).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                Console.WriteLine("启动失败：" + ex.Message);
                return 1;
            }

            if (session.Error is not null)
            {
                Console.WriteLine("失败：" + session.Error);
                Console.WriteLine("提示：这个游戏可能禁用了调试端口，或不支持——请改用回写。");
                session.DisposeAsync().AsTask().GetAwaiter().GetResult();
                return 2;
            }

            // 等游戏渲染一会儿，再抓状态和截图
            var until = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < until && !session.Process.HasExited)
            {
                Thread.Sleep(500);
                if (session.Stats.Hits > 0 && DateTime.UtcNow > until.AddSeconds(-3)) break;
            }

            var stats = session.Stats;
            try
            {
                var refreshed = ElectronOverlayLauncher.ReadStatsAsync(session, cts.Token).GetAwaiter().GetResult();
                if (refreshed is not null) stats = refreshed;
            }
            catch { }

            try
            {
                var pageText = ElectronOverlayLauncher.ReadPageTextAsync(session, 400, cts.Token)
                    .GetAwaiter().GetResult();
                if (!string.IsNullOrWhiteSpace(pageText))
                    Console.WriteLine("页面文字：\n" + pageText.Replace("\n", " / "));
            }
            catch { }

            Console.WriteLine($"字幕状态：{stats}");
            Console.WriteLine(stats.Installed
                ? (stats.Hits > 0 ? "✔ 外挂字幕已生效（游戏文件未改动）" : "△ 装上了，但这次没替换到文本（可能还在加载画面）")
                : "✘ 没有装上（页面里没有可替换的文本，可能是 canvas 渲染）");

            if (!string.IsNullOrWhiteSpace(screenshot))
            {
                var ok = ElectronOverlayLauncher.CaptureScreenshotAsync(session, screenshot, cts.Token).GetAwaiter().GetResult();
                Console.WriteLine(ok ? "截图已保存：" + screenshot : "截图失败");
            }

            session.DisposeAsync().AsTask().GetAwaiter().GetResult();
            Console.WriteLine("已关闭游戏进程。");
            return stats.Hits > 0 ? 0 : 3;
        }

        return 0;
    }
}
