using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Overlay;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>外挂字幕：包生成/归一化/存取、注入脚本内容、启动参数、端口。</summary>
    private static void TestOverlay()
    {
        try
        {
            // 1) 归一化：全角→半角、空白折叠、零宽字符、首尾空格
            Check("外挂：归一化（全角/多空格/零宽）",
                OverlayPackage.Normalize("  Ｈｅｌｌｏ　  world\u200B!  ") == "Hello world!",
                OverlayPackage.Normalize("  Ｈｅｌｌｏ　  world\u200B!  "));

            // 2) 从项目生成：只收已翻译、未排除、原文≠译文、去重
            var project = new TranslationProject
            {
                GameId = "selftest-overlay", GameTitle = "Overlay", EngineId = "electron",
                Segments =
                {
                    new Segment { Original = "Press any key", Translated = "按任意键继续" },
                    new Segment { Original = "Press  any key", Translated = "按任意键继续（重复）" },   // 归一化后同键
                    new Segment { Original = "Not translated", Translated = "" },
                    new Segment { Original = "Excluded one", Translated = "排除", Excluded = true },
                    new Segment { Original = "Same", Translated = "Same" },
                    new Segment { Original = "  ", Translated = "空白原文" }
                }
            };
            var pkg = OverlayPackage.FromProject(project);
            var only = pkg.Entries.TryGetValue("Press any key", out var zh) ? zh : "";
            Check("外挂：只收有效译文，且归一化去重",
                pkg.Count == 1 && only.Length > 0 && !pkg.Entries.ContainsKey("Not translated") &&
                !pkg.Entries.ContainsKey("Same"),
                $"{pkg.Count} 条：{string.Join("，", pkg.Entries.Keys)}");

            // 3) 存/取往返
            pkg.Save();
            var loaded = OverlayPackage.Load("selftest-overlay");
            Check("外挂：包能存能读", loaded is not null && loaded.Count == pkg.Count && loaded.GameTitle == "Overlay",
                loaded is null ? "读不到" : $"{loaded.Count} 条");
            try { File.Delete(OverlayPackage.PathFor("selftest-overlay")); } catch { }

            // 4) 注入脚本：带词典、有 MutationObserver、有归一化函数
            var script = OverlayScript.Build(new Dictionary<string, string> { ["Press any key"] = "按任意键继续" });
            Check("外挂：注入脚本内容正确",
                script.Contains("按任意键继续") && script.Contains("MutationObserver") &&
                script.Contains("normalize('NFKC')") && script.Contains("__gtboxOverlay"),
                $"{script.Length} 字符");

            // 5) 启动参数 + 端口
            var game = new GameEntry { Id = "g", Title = "t", EngineId = "electron",
                ExePath = Path.Combine(Path.GetTempPath(), "fake electron.exe"), RootDir = Path.GetTempPath() };
            var psi = ElectronOverlayLauncher.BuildStartInfo(game, 12345);
            var hasFlag = psi.Arguments.Contains("--remote-debugging-port=12345");
            var noRunAsNode = true;
            foreach (string key in psi.EnvironmentVariables.Keys)
                if (string.Equals(key, "ELECTRON_RUN_AS_NODE", StringComparison.OrdinalIgnoreCase)) noRunAsNode = false;
            Check("外挂：启动参数带调试端口、且去掉了 ELECTRON_RUN_AS_NODE", hasFlag && noRunAsNode, psi.Arguments);

            var port1 = ElectronOverlayLauncher.PickFreePort();
            var port2 = ElectronOverlayLauncher.PickFreePort();
            Check("外挂：能挑到空闲端口", port1 > 1024 && port2 > 1024, $"{port1} / {port2}");

            // 6) 界面命令
            var a = typeof(MainViewModel).GetProperty("LaunchOverlayCommand");
            var b = typeof(MainViewModel).GetProperty("ExportOverlayPackageCommand");
            var c = typeof(MainViewModel).GetMethod("StopOverlaySession");
            Check("外挂：界面命令都在", a is not null && b is not null && c is not null,
                string.Join(",", new[] { a?.Name, b?.Name, c?.Name }.Where(x => x is not null)));
        }
        catch (Exception ex)
        {
            Check("外挂：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
