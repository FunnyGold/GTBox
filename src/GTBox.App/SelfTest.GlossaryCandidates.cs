using System.IO;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>第 3 步：候选流（译文默认空、≥2 次阈值、加入即停用、标来源）+ 分类映射。</summary>
    private static void TestGlossaryCandidates()
    {
        // 临时改动 glossary.json：先备份，测完恢复（不能把测试词留在用户表里）
        var glossaryFile = GTBox.Core.AppPaths.GlossaryFile;
        byte[]? backup = null;
        try { if (File.Exists(glossaryFile)) backup = File.ReadAllBytes(glossaryFile); } catch { }
        try
        {
        // 1) 最少出现次数过滤
        var segments = new List<Segment>();
        segments.Add(new Segment { Original = "アリスが来た。アリスは笑った。", File = "a.rpy", Locator = "1" });
        segments.Add(new Segment { Original = "ボブが来た。", File = "a.rpy", Locator = "2" });
        segments.Add(new Segment { Original = "アリスとボブとキャロル。", File = "a.rpy", Locator = "3" });
        segments.Add(new Segment { Original = "ゼフィルは一度だけ登場する。", File = "a.rpy", Locator = "4" });

        // 普通模式只列出现 ≥2 次（或在预扫描模式下列片假名）；这里用 preScan 才能看到"出现 1 次"的词
        var all = GlossarySuggester.Suggest(segments, 40, true, null, 1);
        var two = GlossarySuggester.Suggest(segments, 40, true, null, 2);
        Check("候选：minCount=1 能列出只出现 1 次的词", all.Any(c => c.Count == 1) && two.All(c => c.Count >= 2),
            $"1 次门槛 {all.Count} 个，2 次门槛 {two.Count} 个；" +
            string.Join("，", all.Select(c => c.Term + "×" + c.Count)));
        Check("候选：minCount=2 只留出现 ≥2 次的",
            two.All(c => c.Count >= 2) && !two.Any(c => c.Term == "キャロル"),
            string.Join("，", two.Select(c => $"{c.Term}×{c.Count}")));

        // 2) 加入候选：默认停用、译文空、来源=候选、分类映射
        var ui = new NullUi();
        var vm = new MainViewModel(ui);
        vm.Glossary.Entries.Clear();
        var row = new GlossarySuggestionRow { Term = "アリス", Count = 3, Kind = "人名" };
        vm.AddSuggestion(row);
        var added = vm.Glossary.Entries.LastOrDefault();
        Check("候选：加入时译文为空、默认停用、来源=候选、分类=人名",
            added is not null && added.Target == "" && !added.Enabled && added.Origin == "候选" &&
            added.Category == "人名",
            added is null ? "没加进去" : $"Target=「{added.Target}」Enabled={added.Enabled} Origin={added.Origin} Category={added.Category}");

        // 3) 手填译文再加入 → 启用
        var row2 = new GlossarySuggestionRow { Term = "ボブ", Count = 2, Kind = "人名", Target = "鲍勃" };
        vm.AddSuggestion(row2);
        var added2 = vm.Glossary.Entries.LastOrDefault();
        Check("候选：填了译文就启用", added2 is not null && added2.Enabled && added2.Target == "鲍勃",
            added2 is null ? "没加进去" : $"Enabled={added2.Enabled} Target={added2.Target}");

        // 4) 重复候选不重复加入
        var before = vm.Glossary.Entries.Count;
        vm.AddSuggestion(new GlossarySuggestionRow { Term = "アリス", Count = 9 });
        Check("候选：同名不重复加入", vm.Glossary.Entries.Count == before, $"{before} 条");

        // 5) 分类映射
        Check("候选：分类映射", MainViewModel.KindToCategory("地名") == "地名" &&
              MainViewModel.KindToCategory("专有名词") == "专有" &&
              MainViewModel.KindToCategory("其它") == "", "");
        }
        finally
        {
            try
            {
                if (backup is not null) File.WriteAllBytes(glossaryFile, backup);
                else if (File.Exists(glossaryFile)) File.Delete(glossaryFile);
            }
            catch { }
        }
    }
}
