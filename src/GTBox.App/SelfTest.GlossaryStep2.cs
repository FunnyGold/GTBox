using System.IO;
using System.Text;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>第 2 步：词边界、同源优先级、全角归一化、锁定、合并清理、导入跳过锁定、术语翻译护栏。</summary>
    private static void TestGlossaryStep2()
    {
        var g = new GlossaryStore();
        g.Entries.Clear();
        g.Entries.Add(new GlossaryEntry { Source = "Cat", Target = "猫", Enabled = true, Hits = 5 });
        g.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "勇士", Enabled = true });
        var index = g.BuildEnforceIndex(null);

        var r1 = g.EnforceWith(index, "Category and Cat.", out var n1, null);
        Check("词边界：Cat 不误伤 Category，但命中独立的 Cat",
            r1 == "Category and 猫." && n1 == 1, r1);

        var r2 = g.EnforceWith(index, "cat", out var n2, null);
        Check("词边界：默认不区分大小写，独立的 cat 也会命中", r2 == "猫" && n2 == 1, r2);

        var r3 = g.EnforceWith(index, "勇者が来た", out var n3, null);
        Check("CJK：不需要词边界，勇者在句中也命中", r3 == "勇士が来た" && n3 == 1, r3);

        // 全角/半角归一化：术语写全角，文本里是半角
        var g2 = new GlossaryStore();
        g2.Entries.Clear();
        g2.Entries.Add(new GlossaryEntry { Source = "ＡＢＣ", Target = "甲乙丙", Enabled = true });
        var r4 = g2.EnforceWith(g2.BuildEnforceIndex(null), "ABC", out var n4, null);
        Check("归一化：全角术语能命中半角文本", r4 == "甲乙丙" && n4 == 1, r4);

        // 同源优先级：本游戏 > 全局
        var g3 = new GlossaryStore();
        g3.Entries.Clear();
        g3.Entries.Add(new GlossaryEntry { Source = "Hero", Target = "英雄", Enabled = true, Hits = 99 });
        g3.Entries.Add(new GlossaryEntry { Source = "Hero", Target = "勇者", Enabled = true, GameId = "game1" });
        var r5 = g3.EnforceWith(g3.BuildEnforceIndex("game1"), "Hero", out _, "game1");
        var r6 = g3.EnforceWith(g3.BuildEnforceIndex("game2"), "Hero", out _, "game2");
        Check("优先级：本游戏条目优先于全局（旧实现是反的）", r5 == "勇者", r5);
        Check("优先级：别的游戏仍用全局条目", r6 == "英雄", r6);

        // 锁定 > 未锁定
        var g4 = new GlossaryStore();
        g4.Entries.Clear();
        g4.Entries.Add(new GlossaryEntry { Source = "King", Target = "国王", Enabled = true, Hits = 50 });
        g4.Entries.Add(new GlossaryEntry { Source = "King", Target = "君王", Enabled = true, Locked = true });
        var r7 = g4.EnforceWith(g4.BuildEnforceIndex(null), "King", out _, null);
        Check("优先级：锁定的条目优先于命中更多的未锁定条目", r7 == "君王", r7);

        // 原文=译文 的条目不该参与强覆盖（会把占位符弄没意义）
        var g5 = new GlossaryStore();
        g5.Entries.Clear();
        g5.Entries.Add(new GlossaryEntry { Source = "Sword", Target = "Sword", Enabled = true });
        var r8 = g5.EnforceWith(g5.BuildEnforceIndex(null), "Sword", out var n8, null);
        Check("原文=译文：不参与强制覆盖", r8 == "Sword" && n8 == 0, r8);

        // 合并清理：同范围重复停用；跨范围保留
        var entries = new List<GlossaryEntry>
        {
            new() { Source = "Hero", Target = "英雄", Enabled = true, Hits = 3 },
            new() { Source = "Hero", Target = "英雄", Enabled = true, Hits = 1 },        // 完全重复
            new() { Source = "Hero", Target = "勇者", Enabled = true, GameId = "game1" }, // 跨范围：保留
            new() { Source = "Sword", Target = "Sword", Enabled = true },                 // 原文=译文
            new() { Source = "Empty", Target = "", Enabled = true },                      // 没译文
            new() { Source = "King", Target = "国王", Enabled = true, Hits = 1 },
            new() { Source = "King", Target = "君王", Enabled = true, Locked = true }      // 锁定，应保留
        };
        var plan = GlossaryCleanup.Plan(entries, "game1");
        var disabledSources = plan.Disable.Select(e => e.Source + "→" + e.Target).ToList();
        var disabledKeys = plan.Disable.Select(e => e.Source + "→" + e.Target).OrderBy(x => x).ToList();
        var expectKeys = new[] { "Empty→", "Hero→英雄", "King→国王", "Sword→Sword" }.OrderBy(x => x).ToList();
        Check("清理：同范围重复/原文=译文/空译文被停用，跨范围与锁定保留",
            plan.Disable.Count == 4 && disabledKeys.SequenceEqual(expectKeys) &&
            !plan.Disable.Any(e => e.GameId == "game1") &&
            !plan.Disable.Any(e => e.Locked),
            string.Join("，", disabledKeys));

        var changed = GlossaryCleanup.Apply(plan);
        GlossaryCleanup.Undo(changed);
        Check("清理：可撤销（重新启用）", changed.All(e => e.Enabled), $"{changed.Count} 条已恢复");

        // 导入不覆盖锁定
        var existing = new List<GlossaryEntry> { new() { Source = "Hero", Target = "英雄", Locked = true, Enabled = true } };
        var imported = new List<GlossaryEntry> { new() { Source = "Hero", Target = "大汉", Enabled = true } };
        var importPlan = GlossaryImport.Plan(imported, existing);
        Check("导入：锁定条目不被覆盖", importPlan.SkippedLocked == 1 && importPlan.Updated.Count == 0,
            $"跳过锁定 {importPlan.SkippedLocked}，更新 {importPlan.Updated.Count}");

        // 界面令令必须存在（否则 XAML 绑不上）
        var cleanupProp = typeof(MainViewModel).GetProperty("CleanupGlossaryCommand");
        var undoProp = typeof(MainViewModel).GetProperty("UndoCleanupGlossaryCommand");
        var lockMethod = typeof(MainViewModel).GetMethod("SetGlossaryLocked");
        Check("清理与锁定：界面命令都在",
            cleanupProp is not null && undoProp is not null && lockMethod is not null,
            string.Join(",", new[] { cleanupProp?.Name, undoProp?.Name, lockMethod?.Name }.Where(x => x is not null)));

        // 术语翻译护栏
        Check("护栏：正常术语通过", GlossaryTranslator.LooksLikeTerm("Hero", "英雄"), "");
        Check("护栏：整句/解释被拒", !GlossaryTranslator.LooksLikeTerm("Hero", "这是一个英雄的故事，所以说他是英雄。"),
            "");
        Check("护栏：换行被拒", !GlossaryTranslator.LooksLikeTerm("Hero", "英\r\n雄"), "");
    }
}
