using System.IO;
using System.Net.Http;
using System.Text;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Runtime;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>v1.71.0：运行时宿主（词典 / 注入脚本 / 静态服务 / 宿主规划）。</summary>
    private static void TestRuntimeHost()
    {
        var root = Path.Combine(AppPaths.DataDir, "selftest-runtime");
        try { Directory.Delete(root, true); } catch { }
        Directory.CreateDirectory(root);
        try
        {
            // 1) 词典：整条 / 归一化 / 句子级 / 未命中
            var segs = new List<Segment>
            {
                new() { Original = "Hello there, traveler.", Translated = "你好，旅人。" },
                new() { Original = "Line one.", Translated = "第一句。" },
                new() { Original = "Line two.", Translated = "第二句。" },
                new() { Original = "Untranslated", Translated = "" },
                new() { Original = "Same", Translated = "Same" }
            };
            var d = RuntimeDictionary.FromSegments(segs);
            Check("运行时词典：只收已翻译的条目", d.Count == 3, "条数=" + d.Count);
            Check("运行时词典：整条精确匹配",
                d.Translate("Hello there, traveler.") == "你好，旅人。", d.Translate("Hello there, traveler."));
            Check("运行时词典：空白/全角归一化后仍匹配",
                d.Translate("  Hello   there,\ttraveler. ") == "你好，旅人。", "ok");
            Check("运行时词典：句子级兜底（逐句翻译再拼）",
                d.Translate("Line one. Line two.") == "第一句。第二句。", d.Translate("Line one. Line two."));
            Check("运行时词典：没命中就保持原文", d.Translate("Nothing here") == "Nothing here", "ok");

            // 2) 注入脚本
            var js = RuntimeInjection.BuildScript(d);
            Check("注入脚本：包含词典、开关、MutationObserver",
                js.Contains("你好，旅人。") && js.Contains("__gtboxSetEnabled") &&
                js.Contains("MutationObserver") && js.Contains("__gtboxStats"),
                "脚本 " + js.Length + " 字符");

            // 3) 本地静态服务
            var web = Path.Combine(root, "www");
            Directory.CreateDirectory(Path.Combine(web, "js"));
            File.WriteAllText(Path.Combine(web, "index.html"), "<html><body>hello-mv</body></html>", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(web, "js", "a.js"), "var a = 1;", new UTF8Encoding(false));
            using (var server = LocalHttpServer.Start(web))
            using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) })
            {
                var index = http.GetStringAsync(server.Url).GetAwaiter().GetResult();
                var jsText = http.GetStringAsync(server.Url + "js/a.js").GetAwaiter().GetResult();
                var missing = http.GetAsync(server.Url + "nope.txt").GetAwaiter().GetResult();
                Check("静态服务：能返回 index.html 与子目录文件",
                    index.Contains("hello-mv") && jsText.Contains("var a = 1;"),
                    $"index={index.Length}B js={jsText.Length}B");
                Check("静态服务：不存在的文件返回 404", (int)missing.StatusCode == 404, missing.StatusCode.ToString());
                Check("静态服务：端口随机且只监听本机",
                    server.Port is > 0 and < 65536 && server.Url.StartsWith("http://127.0.0.1:"),
                    server.Url);
            }

            // 4) 宿主规划
            var twineDir = Path.Combine(root, "twine");
            Directory.CreateDirectory(twineDir);
            var html = Path.Combine(twineDir, "g.html");
            File.WriteAllText(html, "<tw-storydata name=\"T\" format=\"SugarCube\" format-version=\"2.37.3\"><tw-passagedata pid=\"1\" name=\"Start\">hi</tw-passagedata></tw-storydata>", new UTF8Encoding(false));
            var twineGame = new GameEntry { Id = "selftest-runtime-tw", Title = "T", EngineId = "twine", ExePath = html, RootDir = twineDir };
            var pTwine = RuntimeHostPlanner.Plan(twineGame);
            Check("宿主规划：Twine 走 file:// 直开",
                pTwine.Mode == RuntimeHostMode.WebFile && pTwine.Url!.StartsWith("file://"),
                pTwine.Mode + " " + pTwine.Url);

            var mvDir = Path.Combine(root, "mv");
            Directory.CreateDirectory(Path.Combine(mvDir, "www"));
            File.WriteAllText(Path.Combine(mvDir, "www", "index.html"), "x", new UTF8Encoding(false));
            var mvGame = new GameEntry { Id = "selftest-runtime-mv", Title = "M", EngineId = "mv", ExePath = Path.Combine(mvDir, "Game.exe"), RootDir = mvDir };
            var pMv = RuntimeHostPlanner.Plan(mvGame);
            Check("宿主规划：MV 找到 www 目录走静态服务",
                pMv.Mode == RuntimeHostMode.StaticHttp && pMv.ServeRoot!.EndsWith("www", StringComparison.OrdinalIgnoreCase),
                pMv.Mode + " " + pMv.ServeRoot);

            var rnGame = new GameEntry { Id = "selftest-runtime-rn", Title = "R", EngineId = "renpy", ExePath = Path.Combine(root, "renpy.exe"), RootDir = root };
            var pRn = RuntimeHostPlanner.Plan(rnGame);
            Check("宿主规划：不支持的引擎给出明确原因",
                pRn.Mode == RuntimeHostMode.Unsupported && pRn.Reason.Contains("提取"),
                pRn.Reason);

            // 5) Electron：CDP 附加模式 + 空闲端口
            var elDir = Path.Combine(root, "electron");
            Directory.CreateDirectory(elDir);
            var elExe = Path.Combine(elDir, "Game.exe");
            File.WriteAllText(elExe, "MZ", new UTF8Encoding(false));
            var elGame = new GameEntry { Id = "selftest-runtime-el", Title = "E", EngineId = "electron", ExePath = elExe, RootDir = elDir };
            var pEl = RuntimeHostPlanner.Plan(elGame);
            Check("宿主规划：Electron 走 CDP 附加（不是嵌入）",
                pEl.Mode == RuntimeHostMode.CdPAttach && pEl.Supported,
                pEl.Mode + " " + pEl.Reason);

            var port = ElectronRuntimeSession.FreePort();
            Check("Electron：能拿到 1024~65535 的空闲端口", port is > 1024 and < 65536, port.ToString());
        }
        catch (Exception ex)
        {
            Check("运行时宿主：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }
}
