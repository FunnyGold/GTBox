using System.IO;
using System.Text;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestLangAndDuplicates()
    {
        try
        {
            // ── 语言识别 ──
            Check("语言识别：日语（含假名）", LangDetect.Detect("こんにちは、勇者よ。") == LangKind.Japanese);
            Check("语言识别：日语（汉字+假名）", LangDetect.Detect("勇者は村へ行った") == LangKind.Japanese);
            Check("语言识别：中文（纯汉字）", LangDetect.Detect("你好，勇者。") == LangKind.Chinese);
            Check("语言识别：英语", LangDetect.Detect("Hello, hero. How are you?") == LangKind.English);
            Check("语言识别：俄语", LangDetect.Detect("Привет, герой") == LangKind.Russian);
            Check("语言识别：韩语", LangDetect.Detect("안녕하세요 용사님") == LangKind.Korean);
            Check("语言识别：纯符号/数字", LangDetect.Detect("12345 !!!") == LangKind.Unknown ||
                  LangDetect.Detect("12345 !!!") == LangKind.Other);
            Check("语言识别：代码码", LangDetect.CodeOf(LangKind.Japanese) == "ja" &&
                  LangDetect.FromCode("ja") == LangKind.Japanese &&
                  LangDetect.FromCode("zh-cn") == LangKind.Chinese);
            var hist = LangDetect.Histogram(new[] { "こんにちは", "さようなら", "Hello", "你好" });
            Check("语言识别：分布统计", hist[LangKind.Japanese] == 2 && hist[LangKind.English] == 1 &&
                  hist[LangKind.Chinese] == 1, LangDetect.Describe(hist));

            // ── 重复扫描 ──
            var project = new TranslationProject { GameId = "dup", GameTitle = "dup", EngineId = "mv" };
            void Add(string id, string file, string original, string translated = "")
                => project.Segments.Add(new Segment
                {
                    Id = id, File = file, Locator = id, Original = original,
                    Translated = translated, Kind = "message"
                });

            Add("a1", "Map001.json", "こんにちは", "你好");
            Add("a2", "Map007.json", "こんにちは", "");
            Add("a3", "Map009.json", " こんにちは ", "");   // 前后空格，归一化后相同
            Add("b1", "Map001.json", "さようなら", "");
            Add("b2", "Map002.json", "さようなら", "");
            Add("c1", "Map003.json", "独自の台詞", "");

            var groups = DuplicateScan.Find(project.Segments);
            Check("重复扫描：找组", groups.Count == 2 && groups[0].Count == 3,
                $"{groups.Count} 组，最大 {groups[0].Count} 条");

            var groupA = groups.First(g => g.Sample.Contains("こんにちは"));
            Check("重复扫描：组内信息", groupA.HasTranslation && groupA.FilledCount == 1,
                $"已有译文 {groupA.FilledCount}/{groupA.Count} · 文件 {groupA.Files}");

            var (g2, extra, fillable) = DuplicateScan.Summary(project.Segments);
            Check("重复扫描：统计", g2 == 2 && extra == 3 && fillable == 2,
                $"组 {g2} · 多余副本 {extra} · 可补 {fillable}");

            var (filled, touched, stillEmpty) = DuplicateScan.FillFromExisting(project.Segments);
            Check("重复扫描：补齐译文", filled == 2 && touched == 1 && stillEmpty == 1,
                $"补了 {filled} 条，涉及 {touched} 组，{stillEmpty} 组没译文");
            Check("重复扫描：空格差异也补上",
                project.Segments.Where(s => s.Id is "a2" or "a3").All(s => s.Translated == "你好"),
                string.Join(" / ", project.Segments.Where(s => s.Id is "a2" or "a3").Select(s => s.Translated)));

            // 再跑一次应该没有可补的
            var (filled2, _, _) = DuplicateScan.FillFromExisting(project.Segments);
            Check("重复扫描：幂等", filled2 == 0, "第二次补 " + filled2 + " 条");

            // 只统计未翻译
            var untranslatedGroups = DuplicateScan.Find(project.Segments, 2, onlyUntranslated: true);
            Check("重复扫描：只看未翻译", untranslatedGroups.Count == 1 &&
                  untranslatedGroups[0].Sample.Contains("さようなら"),
                untranslatedGroups.Count + " 组");
        }
        catch (Exception ex)
        {
            Check("语言/重复：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
