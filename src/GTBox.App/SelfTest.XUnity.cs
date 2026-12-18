using System.IO;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>XUnity.AutoTranslator 译文表的导出 / 导入往返自测（Unity 游戏的运行时汉化用）。</summary>
public static partial class SelfTest
{
    private static void TestXUnity(string root)
    {
        var dir = Path.Combine(root, "XUnity");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);

        var project = new TranslationProject
        {
            GameId = "test-unity", GameTitle = "Test Unity", EngineId = "unity",
            SourceLang = "en", TargetLang = "zh-CN",
            Segments =
            {
                new Segment { Id = "a", File = "x", Locator = "1", Original = "Start New Game", Translated = "开始新游戏", Kind = "message" },
                new Segment { Id = "b", File = "x", Locator = "2", Original = "Load Game", Translated = "读取存档", Kind = "message" },
                new Segment { Id = "c", File = "x", Locator = "3", Original = "Not Translated", Translated = "", Kind = "message" },
            }
        };

        var (count, path) = UnityXUnity.Export(project, dir);
        Check("XUnity 导出条数正确（只导已翻译）", count == 2, $"导出 {count} 条 → {Path.GetFileName(path)}");
        var text = File.ReadAllText(path);
        Check("XUnity 导出格式为 原文=译文", text.Contains("Start New Game=开始新游戏"), "含 Start New Game=开始新游戏");
        Check("XUnity 导出不包含未翻译条目", !text.Contains("Not Translated"), "");

        // 导入回一个新项目
        var target = new TranslationProject
        {
            GameId = "test-unity", GameTitle = "Test Unity", EngineId = "unity",
            SourceLang = "en", TargetLang = "zh-CN",
            Segments =
            {
                new Segment { Id = "a", File = "x", Locator = "1", Original = "Start New Game", Kind = "message" },
                new Segment { Id = "b", File = "x", Locator = "2", Original = "Load Game", Kind = "message" },
                new Segment { Id = "c", File = "x", Locator = "3", Original = "Unknown Line", Kind = "message" },
            }
        };
        var (matched, entries, files) = UnityXUnity.Import(target, dir);
        Check("XUnity 导入匹配数正确", matched == 2 && entries == 2 && files.Count == 1,
            $"匹配 {matched} / 条目 {entries} / 文件 {files.Count}");
        Check("XUnity 导入还原译文",
            target.Segments.First(s => s.Original == "Start New Game").Translated == "开始新游戏" &&
            target.Segments.First(s => s.Original == "Load Game").Translated == "读取存档",
            target.Segments.First(s => s.Original == "Start New Game").Translated);
        Check("XUnity 导入不会误填未知原文",
            string.IsNullOrEmpty(target.Segments.First(s => s.Original == "Unknown Line").Translated), "");

        // 多行文本要能往返
        var multi = Path.Combine(root, "XUnityMulti");
        if (Directory.Exists(multi)) Directory.Delete(multi, true);
        var p2 = new TranslationProject
        {
            GameId = "test-unity2", GameTitle = "T", EngineId = "unity", TargetLang = "zh-CN",
            Segments = { new Segment { Id = "m", File = "x", Locator = "1", Original = "line1\nline2", Translated = "第一行\n第二行", Kind = "message" } }
        };
        UnityXUnity.Export(p2, multi);
        var back = new TranslationProject
        {
            GameId = "test-unity2", GameTitle = "T", EngineId = "unity", TargetLang = "zh-CN",
            Segments = { new Segment { Id = "m2", File = "x", Locator = "1", Original = "line1\nline2", Kind = "message" } }
        };
        UnityXUnity.Import(back, multi);
        Check("XUnity 多行文本往返", back.Segments[0].Translated == "第一行\n第二行",
            (back.Segments[0].Translated ?? "(空)").Replace("\n", "\\n"));
    }
}
