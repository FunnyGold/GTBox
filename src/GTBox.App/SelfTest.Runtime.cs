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

            // 1.1 v1.73：中文包含替换 + 换行分段 + 带空格的键不做包含匹配
            var d2 = RuntimeDictionary.FromSegments(new List<Segment>
            {
                new() { Original = "欢迎回来，旅人。", Translated = "欢迎回来，冒险者。" },
                new() { Original = "第一行。", Translated = "第一行（译）。" },
                new() { Original = "Skip hint", Translated = "跳过提示" }
            });
            Check("运行时词典：中文句子被页面拆开时按包含替换",
                d2.Translate("系统：欢迎回来，旅人。继续") == "系统：欢迎回来，冒险者。继续",
                d2.Translate("系统：欢迎回来，旅人。继续"));
            Check("运行时词典：换行分段逐行匹配",
                d2.Translate("第一行。\n第二行。") == "第一行（译）。\n第二行。",
                d2.Translate("第一行。\n第二行。").Replace("\n", "\\n"));
            Check("运行时词典：带空格的键不做包含匹配（避免误伤）",
                d2.Translate("xx Skip hint yy") == "xx Skip hint yy",
                d2.Translate("xx Skip hint yy"));

            // 2) 注入脚本
            var js = RuntimeInjection.BuildScript(d);
            Check("注入脚本：包含词典、开关、MutationObserver",
                js.Contains("你好，旅人。") && js.Contains("__gtboxSetEnabled") &&
                js.Contains("MutationObserver") && js.Contains("__gtboxStats"),
                "脚本 " + js.Length + " 字符");

            var jsPatch = RuntimeInjection.BuildScript(d, enginePatch: true);
            Check("注入脚本：MV/MZ 引擎补丁只在需要时挂上（drawText/drawTextEx）",
                jsPatch.Contains("const enginePatch = true") && jsPatch.Contains("Window_Base") &&
                jsPatch.Contains("drawTextEx") && jsPatch.Contains("enginePatched") &&
                js.Contains("const enginePatch = false"),
                "补丁脚本 " + jsPatch.Length + " 字符");
            Check("注入脚本：MV 消息窗整句/raw/bySentences 包装与解包恢复入口存在",
                jsPatch.Contains("window.Window_Message") && jsPatch.Contains("__gtboxOrigStartMessage")
                && jsPatch.Contains("bySentences(rawText)") && jsPatch.Contains("messageWrapped")
                && jsPatch.Contains("messageHits"), "消息窗包装 ok");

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

            // 注意：Unity/Godot 现在**支持嵌入**（v1.84.60 起 planner 补了分支）；
            // 只有"exe 不存在"才是真的启动不了。这条改为验证"缺 exe 时明确报缺 exe"。
            var rnGame = new GameEntry { Id = "selftest-runtime-unity", Title = "U", EngineId = "unity", ExePath = Path.Combine(root, "unity.exe"), RootDir = root };
            var pRn = RuntimeHostPlanner.Plan(rnGame);
            Check("宿主规划：Unity 缺 exe 时明确报缺 exe（而不是说不支持引擎）",
                pRn.Mode == RuntimeHostMode.Unsupported && pRn.Reason.Contains("exe"),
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

            // 5.0 页签逻辑（不实例化 UI，只测抽出来的纯函数）
            Check("运行页签：右栏折叠宽度切换 170 ↔ 0",
                RuntimeHostView.ToggleRightWidth(170) == 0 && RuntimeHostView.ToggleRightWidth(0) == 170,
                $"{RuntimeHostView.ToggleRightWidth(170)} / {RuntimeHostView.ToggleRightWidth(0)}");
            Check("运行页签：左栏折叠宽度 220 ↔ 34",
                RuntimeHostView.ToggleLeftWidth(220) == 34 && RuntimeHostView.ToggleLeftWidth(34) == 220,
                $"{RuntimeHostView.ToggleLeftWidth(220)} / {RuntimeHostView.ToggleLeftWidth(34)}");
            var fallback = RuntimeHostView.FallbackTextFor("初始化失败");
            Check("运行页签：WebView2 不可用时有可读回退文案",
                fallback.Contains("WebView2 不可用") && fallback.Contains("回写"),
                fallback.Replace("\n", " "));

            // 5.1 原生引擎：窗口嵌入模式
            var rgssDir = Path.Combine(root, "rgss");
            Directory.CreateDirectory(rgssDir);
            var rgssExe = Path.Combine(rgssDir, "Game.exe");
            File.WriteAllText(rgssExe, "RGSS", new UTF8Encoding(false));
            var rgssGame = new GameEntry { Id = "selftest-runtime-rgss", Title = "R", EngineId = "vxace", ExePath = rgssExe, RootDir = rgssDir };
            var pRgss = RuntimeHostPlanner.Plan(rgssGame);
            Check("宿主规划：原生引擎走窗口嵌入（翻译走写回）",
                pRgss.Mode == RuntimeHostMode.Embed && pRgss.Supported,
                pRgss.Mode + " " + pRgss.Reason);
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
