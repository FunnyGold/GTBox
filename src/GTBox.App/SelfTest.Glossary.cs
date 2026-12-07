using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestGlossarySuggest(string root)
    {
        var segments = new List<Segment>
        {
            new() { Id = "1", File = "Map001.json", Locator = "events[0].pages[0].list[1]", Original = "アリスは王都へ向かった。", Translated = "爱丽丝前往王都。" },
            new() { Id = "2", File = "Map001.json", Locator = "events[0].pages[0].list[2]", Original = "アリス、待って！", Translated = "爱丽丝，等等！" },
            new() { Id = "3", File = "Map002.json", Locator = "events[1].pages[0].list[1]", Original = "アリスは魔王城にいる。", Translated = "爱丽丝在魔王城。" },
            new() { Id = "4", File = "Map002.json", Locator = "events[1].pages[0].list[2]", Original = "魔王城は北にある。", Translated = "魔王城在北边。" },
            new() { Id = "5", File = "Map003.json", Locator = "events[1].pages[0].list[3]", Original = "ギルドで依頼を受ける。", Translated = "在ギルド接委托。" },
            new() { Id = "6", File = "Map003.json", Locator = "events[1].pages[0].list[4]", Original = "今日はいい天気だ。", Translated = "今天天气不错。" }
        };

        var list = GlossarySuggester.Suggest(segments);
        Check("术语提取：片假名人名", list.Any(s => s.Term == "アリス" && s.Count == 3 && s.Kind == "人名"),
            string.Join(" / ", list.Select(s => s.Term + ":" + s.Count + ":" + s.Kind + ":" + s.Reason)));
        Check("术语提取：汉字地名", list.Any(s => s.Term == "魔王城" && s.Count == 2),
            string.Join(" / ", list.Select(s => s.Term)));
        Check("术语提取：译文中残留", list.Any(s => s.Term == "ギルド" && s.StillInTranslation &&
                                                    s.Reason.Contains("保留")),
            list.FirstOrDefault(s => s.Term == "ギルド")?.Reason ?? "无");
        Check("术语提取：过滤常用词", !list.Any(s => s.Term == "今日" || s.Term == "天気"),
            string.Join(" / ", list.Select(s => s.Term)));
        Check("术语提取：去重包含项", !list.Any(s => s.Term == "魔王") || list.Any(s => s.Term == "魔王城"),
            string.Join(" / ", list.Select(s => s.Term)));
        Check("术语提取：空输入", GlossarySuggester.Suggest(new List<Segment>()).Count == 0);

        // 搜索过滤
        var filterSet = new List<GlossaryEntry>
        {
            new() { Source = "勇者", Target = "Hero" },
            new() { Source = "魔王", Target = "Demon" },
            new() { Source = "アリス", Target = "Alice" }
        };
        Check("术语搜索：按原文", GlossaryFilter.Apply(filterSet, "勇").Count == 1);
        Check("术语搜索：按译文忽略大小写", GlossaryFilter.Apply(filterSet, "demon").Single().Source == "魔王");
        Check("术语搜索：空串显示全部", GlossaryFilter.Apply(filterSet, "  ").Count == 3);

        // 范围/状态筛选 + 导入范围
        var scopedEntries = new List<GlossaryEntry>
        {
            new() { Source = "Common", Target = "通用", GameId = "" },
            new() { Source = "GameOnly", Target = "本作", GameId = "g1" },
            new() { Source = "Disabled", Target = "停用", GameId = "g1", Enabled = false }
        };
        Check("术语筛选：范围", GlossaryFilter.Apply(scopedEntries, "", "global").Count == 1 &&
              GlossaryFilter.Apply(scopedEntries, "", "game", null, "g1").Count == 2,
            $"global={GlossaryFilter.Apply(scopedEntries, "", "global").Count}");
        Check("术语筛选：状态", GlossaryFilter.Apply(scopedEntries, "", "all", false).Count == 1 &&
              GlossaryFilter.Apply(scopedEntries, "", "all", true).Count == 2);
        Check("术语筛选：叠加搜索", GlossaryFilter.Apply(scopedEntries, "game", "all", true).Count == 1);
        Check("导入范围：全局", GlossaryImport.FilterByScope(scopedEntries, "global", null).Count == 1);
        Check("导入范围：本游戏", GlossaryImport.FilterByScope(scopedEntries, "game", "g1").Count == 2);
        // 批量改作用范围
        var scopeEntries = new List<GlossaryEntry>
        {
            new() { Source = "A", Target = "a", GameId = "" },
            new() { Source = "B", Target = "b", GameId = "other" }
        };
        foreach (var e in scopeEntries) e.GameId = "g1";
        Check("术语：批量改范围", GlossaryFilter.Apply(scopeEntries, "", "game", null, "g1").Count == 2 &&
              GlossaryFilter.Apply(scopeEntries, "", "global").Count == 0);
        // 批量启用 + 设置持久化
        var bulk = new List<GlossaryEntry> { new() { Source = "X", Target = "x", Enabled = false } };
        foreach (var e in bulk) e.Enabled = true;
        Check("术语：批量启用", GlossaryFilter.Apply(bulk, "", "all", false).Count == 0 &&
              GlossaryFilter.Apply(bulk, "", "all", true).Count == 1);

        var s = new AppSettings { GlossaryScopeFilter = "game", GlossaryStatusFilter = "disabled" };
        var json = System.Text.Json.JsonSerializer.Serialize(s);
        var back = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(json)!;
        Check("设置：筛选持久化", back.GlossaryScopeFilter == "game" && back.GlossaryStatusFilter == "disabled",
            back.GlossaryScopeFilter + "/" + back.GlossaryStatusFilter);
        // 导入计划：去重 + 新增/更新/无变化
        var planExisting = new List<GlossaryEntry> { new() { Source = "勇者", Target = "Hero" } };
        var planInput = new List<GlossaryEntry>
        {
            new() { Source = "勇者", Target = "Hero" },
            new() { Source = "勇者", Target = "Hero2" },
            new() { Source = "魔王", Target = "DemonKing" },
            new() { Source = "", Target = "x" }
        };
        var plan = GlossaryImport.Plan(planInput, planExisting);
        Check("术语导入：计划统计", plan.Added.Count == 1 && plan.Updated.Count == 0 &&
              plan.Unchanged == 1 && plan.Errors.Count == 1,
            $"新增{plan.Added.Count} 更新{plan.Updated.Count} 无变化{plan.Unchanged} 错误{plan.Errors.Count}");
        var plan2 = GlossaryImport.Plan(new List<GlossaryEntry> { new() { Source = "勇者", Target = "Brave" } }, planExisting);
        Check("术语导入：更新识别", plan2.Updated.Count == 1 && plan2.Added.Count == 0 && plan2.Unchanged == 0);

        var addOnly = GlossaryImport.Plan(new List<GlossaryEntry>
        {
            new() { Source = "勇者", Target = "Brave" },
            new() { Source = "魔王", Target = "DemonKing" }
        }, planExisting, addOnly: true);
        Check("术语导入：只新增模式", addOnly.Added.Count == 1 && addOnly.Updated.Count == 0 &&
              addOnly.SkippedUpdates == 1, $"新增{addOnly.Added.Count} 跳过{addOnly.SkippedUpdates}");
        // CSV 往返（含逗号/引号/中文/作用域/开关）
        var csvEntries = new List<GlossaryEntry>
        {
            new() { Source = "勇者", Target = "Hero" },
            new() { Source = "魔王, 大人", Target = "\"Demon\" King", CaseSensitive = true, Enabled = false, GameId = "game-a" }
        };
        var csv = GlossaryCsv.Export(csvEntries);
        var (csvBack, csvErrors) = GlossaryCsv.Import(csv);
        Check("术语 CSV：导出导入往返", csvBack.Count == 2 && csvErrors.Count == 0 &&
              csvBack[0].Source == "勇者" && csvBack[0].Target == "Hero" && string.IsNullOrEmpty(csvBack[0].GameId) &&
              csvBack[1].Source == "魔王, 大人" && csvBack[1].Target == "\"Demon\" King" &&
              csvBack[1].CaseSensitive && !csvBack[1].Enabled && csvBack[1].GameId == "game-a",
            string.Join(" | ", csvBack.Select(e => e.Source + "→" + e.Target)));

        var (badRows, badErrors) = GlossaryCsv.Import("原文,译文" + Environment.NewLine + "甲,乙" + Environment.NewLine + "只有原文");
        Check("术语 CSV：跳过坏行", badRows.Count == 1 && badErrors.Count == 1 &&
              badRows[0].Source == "甲" && badRows[0].Enabled, string.Join("；", badErrors));

        var excluded = GlossarySuggester.Suggest(segments, 40, false, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "アリス" });
        Check("术语提取：排除已在术语表", !excluded.Any(s => s.Term == "アリス"),
            string.Join(" / ", excluded.Select(s => s.Term)));
        // 预扫描：单个片假名专名也列出
        var oneShot = new List<Segment>
        {
            new() { Id = "1", File = "Map001.json", Original = "セラフィーナが現れた。", Translated = "" }
        };
        var normal = GlossarySuggester.Suggest(oneShot);
        var pre = GlossarySuggester.Suggest(oneShot, 40, preScan: true);
        Check("术语提取：预扫描单次专名", normal.Count == 0 && pre.Any(s => s.Term == "セラフィーナ"),
            "normal=" + normal.Count + " pre=" + pre.Count);

        // 按游戏分表：全局对本游戏生效，本游戏条目不影响别的游戏
        var store = new GlossaryStore();
        store.Entries.Clear();
        store.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "Hero", GameId = "" });
        store.Entries.Add(new GlossaryEntry { Source = "魔王", Target = "DemonKing", GameId = "game-a" });
        var activeA = store.ActiveFor("game-a");
        var activeB = store.ActiveFor("game-b");
        Check("术语表：按游戏生效", activeA.Count == 2 && activeB.Count == 1 && activeB[0].Source == "勇者",
            string.Join(",", activeB.Select(e => e.Source)));
        var (textA, mapA) = store.Protect("勇者と魔王", "game-a");
        var (textB, mapB) = store.Protect("勇者と魔王", "game-b");
        Check("术语表：保护范围", mapA.Count == 2 && mapB.Count == 1 && textB.Contains("魔王") && !textA.Contains("魔王"),
            "A=" + mapA.Count + " B=" + mapB.Count + " textB=" + textB);
    }
}
