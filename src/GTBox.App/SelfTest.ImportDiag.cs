using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>导入译文：可诊断信息 + 归一化兜底匹配（v1.69.9）。</summary>
    private static void TestImportDiagnostics()
    {
        try
        {
            var dir = Path.Combine(AppPaths.DataDir, "selftest-import-diag");
            Directory.CreateDirectory(dir);

            var project = new TranslationProject
            {
                GameId = "selftest-import-diag", GameTitle = "Diag", EngineId = "twine",
                Segments = new List<Segment>
                {
                    new() { Original = "Hello there, traveler.", File = "a.html", Locator = "1" },
                    new() { Original = "The road is long.", File = "a.html", Locator = "2" }
                }
            };

            // 1) PeekKeys：文件里几条、前几个 key
            var json = Path.Combine(dir, "conv.json");
            File.WriteAllText(json, """
            {
              "GTBox_Meta_DO_NOT_REMOVE": { "version": 1 },
              "Hello there, traveler.": "你好，旅人。",
              "The road is long.": "路很长。"
            }
            """, new UTF8Encoding(false));
            var (count, sample) = PortableText.PeekKeys(json);
            Check("导入：能预览文件条目数与样例 key",
                count == 2 && sample.Count == 2 && sample[0] == "Hello there, traveler.",
                $"{count} 条，样例 {string.Join(" / ", sample)}");

            // 2) 精确匹配
            var res = PortableText.Import(project, json);
            Check("导入：原文一致时全部匹配", res.Updated == 2 && res.Unmatched == 0, res.Summary);

            // 3) 归一化兜底：文件里的 key 多空格/全半角差异，也能匹配上
            project.Segments[0].Translated = "";
            project.Segments[1].Translated = "";
            var loose = Path.Combine(dir, "loose.json");
            File.WriteAllText(loose, """
            {
              "Hello  there,  traveler.": "你好，旅人。",
              "Ｔｈｅ road is long.": "路很长。"
            }
            """, new UTF8Encoding(false));
            var res2 = PortableText.Import(project, loose);
            Check("导入：空白/全半角差异也能匹配（归一化兜底）",
                res2.Updated == 2 && res2.Unmatched == 0,
                res2.Summary + " | " + project.Segments[0].Translated + " / " + project.Segments[1].Translated);

            // 4) 完全对不上时 Unmatched 计数正确
            var none = Path.Combine(dir, "none.json");
            File.WriteAllText(none, """{ "Some other line.": "别的句子。" }""", new UTF8Encoding(false));
            var res3 = PortableText.Import(project, none);
            Check("导入：对不上时如实报告 Unmatched", res3.Updated == 0 && res3.Unmatched == 1, res3.Summary);

            try { Directory.Delete(dir, true); } catch { }
        }
        catch (Exception ex)
        {
            Check("导入诊断：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
