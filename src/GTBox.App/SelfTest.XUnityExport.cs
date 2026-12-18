using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>
/// Unity 运行时翻译的"文件交换"自测：
/// GTBox 导出的 XUnity 译文表格式、目录推断（要跟 AutoTranslatorConfig 的 Language 对齐）。
/// </summary>
public static partial class SelfTest
{
    private static void TestXUnityExport()
    {
        var root = Path.Combine(AppPaths.DataDir, "selftest-xunity");
        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            Directory.CreateDirectory(root);

            var project = new TranslationProject
            {
                GameId = "x", GameTitle = "XUnity 自测", EngineId = "unity",
                SourceLang = "en", TargetLang = "zh-CN", ProviderId = "echo",
                Segments = new List<Segment>
                {
                    new() { Id = "1", File = "unity|a", Locator = "1", Original = "NEW GAME", Translated = "开始新游戏", Kind = "message" },
                    new() { Id = "2", File = "unity|a", Locator = "2", Original = "SETTINGS", Translated = "设置", Kind = "message" },
                    // 没译的、原文和译文相同的、被排除的，都不该写进表
                    new() { Id = "3", File = "unity|a", Locator = "3", Original = "EXIT", Translated = "", Kind = "message" },
                    new() { Id = "4", File = "unity|a", Locator = "4", Original = "SAME", Translated = "SAME", Kind = "message" },
                    new() { Id = "5", File = "unity|a", Locator = "5", Original = "SKIP", Translated = "跳过", Kind = "message", Excluded = true }
                }
            };

            // ① 导出格式：`原文=译文`，一行一条，且只写真正翻过的
            var (count, path) = UnityXUnity.Export(project, Path.Combine(root, "Translation", "zh"));
            var text = File.ReadAllText(path, Encoding.UTF8);
            Check("XUnity 导出：只写已翻译且非原样照搬的条目", count == 2, count + " 条");
            Check("XUnity 导出：格式是 原文=译文",
                text.Contains("NEW GAME=开始新游戏") && text.Contains("SETTINGS=设置"),
                text.Split('\n').Length + " 行");
            Check("XUnity 导出：没译/原样/被排除的都不写",
                !text.Contains("EXIT=") && !text.Contains("SAME=") && !text.Contains("SKIP="),
                "ok");

            // ② 目录推断：优先用游戏配置里的 Language（否则 XUnity 读不到）
            var gameRoot = Path.Combine(root, "game");
            Directory.CreateDirectory(Path.Combine(gameRoot, "BepInEx", "config"));
            File.WriteAllText(Path.Combine(gameRoot, "BepInEx", "config", "AutoTranslatorConfig.ini"),
                "[Service]\nEndpoint=GoogleTranslateCompat\n[General]\nLanguage=zh\nFromLanguage=en\n[Google]\nServiceUrl=http://127.0.0.1:8731/\n",
                new UTF8Encoding(false));

            var lang = InvokeReadConfiguredLanguage(gameRoot);
            Check("XUnity 导出：能读出配置里的 Language", lang == "zh", lang ?? "(null)");

            var game2 = Path.Combine(root, "game2");
            Directory.CreateDirectory(game2);
            var lang2 = InvokeReadConfiguredLanguage(game2);
            Check("XUnity 导出：没有配置时返回 null（上层兜底 zh）", lang2 is null, lang2 ?? "(null)");
        }
        catch (Exception ex)
        {
            Check("XUnity 导出：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }

    /// <summary>反射调用 XUnityCommand 的私有 ReadConfiguredLanguage（避免为自测改可见性）。</summary>
    private static string? InvokeReadConfiguredLanguage(string gameRoot)
    {
        var t = typeof(GTBox.Core.CommandLine.XUnityCommand);
        var m = t.GetMethod("ReadConfiguredLanguage",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        return m?.Invoke(null, new object[] { gameRoot }) as string;
    }
}
