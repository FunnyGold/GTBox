using System.IO;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestGlossaryInspect()
    {
        var path = AppPaths.GlossaryFile;
        var backup = File.Exists(path) ? File.ReadAllBytes(path) : null;
        try
        {
            var g = new GlossaryStore();
            g.Entries.Clear();
            var hero = new GlossaryEntry { Source = "勇者", Target = "英雄", Enabled = true };
            g.Entries.Add(hero);
            g.Entries.Add(new GlossaryEntry { Source = "魔王", Target = "魔王", Enabled = true });

            // ── 1. 未落实巡检 ──
            var project = new TranslationProject
            {
                GameId = "selftest-inspect", GameTitle = "Inspect", EngineId = "mv",
                SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo"
            };
            project.Segments.Add(new Segment
            {
                Id = "u1", File = "Map001.json", Locator = "1", Original = "勇者が来た",
                Translated = "那人来了", Kind = "message"          // 没落实
            });
            project.Segments.Add(new Segment
            {
                Id = "u2", File = "Map001.json", Locator = "2", Original = "勇者は強い",
                Translated = "英雄很强", Kind = "message"          // 已落实
            });
            project.Segments.Add(new Segment
            {
                Id = "u3", File = "Map001.json", Locator = "3", Original = "村人が来た",
                Translated = "村民来了", Kind = "message"          // 没命中术语
            });
            ProjectStore.Save(project);

            var hits = g.FindUnfulfilled(project.Segments, project.GameId);
            Check("术语表：巡检只挑没落实的", hits.Count == 1 && hits[0].Id == "u1" &&
                  hits[0].Expected == "英雄",
                hits.Count == 0 ? "没检出" : $"{hits.Count} 条，首条 {hits[0].Id}→{hits[0].Expected}");

            // ── 2. 命中计数 ──
            var before = hero.Hits;
            var (protectedText, map) = g.Protect("勇者が勇者を助けた");
            Check("术语表：命中一次就记一次", hero.Hits == before + 1 && hero.LastHitAt > 0 &&
                  map.Count == 1,
                $"命中 {hero.Hits}，token {map.Count} 个");

            // ── 3. 别名 ──
            g.Entries.Clear();
            g.Entries.Add(new GlossaryEntry
            {
                Source = "勇者", Target = "英雄", Enabled = true, Aliases = "勇者様|ゆうしゃ"
            });
            var (ap, amap) = g.Protect("勇者様とゆうしゃと勇者");
            var ar = g.Restore(ap, amap);
            Check("术语表：别名一起命中", ar == "英雄と英雄と英雄" && amap.Count == 3, ar);

            var conflictFree = g.FindConflicts();
            Check("术语表：别名不算冲突", conflictFree.Count == 0, conflictFree.Count + " 组");

            // ── 4. 冲突检测 + 一键修复 ──
            g.Entries.Clear();
            g.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "勇士", Enabled = true });
            g.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "英雄", Enabled = true, GameId = "g1" });
            g.Entries.Add(new GlossaryEntry { Source = "魔王", Target = "魔王", Enabled = true });
            g.Save();
            var conflicts = g.FindConflicts();
            Check("术语表：别名/本游戏冲突能检出", conflicts.Count == 1 &&
                  conflicts[0].targets.Count == 2, conflicts.Count + " 组");

            var ui = new YesUi();
            var vm = new MainViewModel(ui);
            vm.ReloadGlossary();
            vm.FixConflictsCommand.Execute(null);
            Thread.Sleep(200);
            var globals = Glossary0(vm).Where(e => e.Source == "勇者").ToList();
            var kept = globals.Count(e => e.Enabled);
            Check("术语表：修正冲突保留本游戏那条",
                kept == 1 && globals.First(e => e.Enabled).GameId == "g1",
                $"启用 {kept} 条，保留的是「{(globals.FirstOrDefault(e => e.Enabled)?.Target ?? "无")}」");

            // ── 5. 生效预览 ──
            g.Entries.Clear();
            g.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "英雄", Enabled = true });
            // 预览的「还原」= 模型原样返回保护文本时的结果：术语换成译文，控制码换回原样
            var preview = TextGuard.Preview("勇者が\\N[1]に攻撃", g, null, true, true);
            Check("术语表：生效预览可逆",
                preview.Protected != "勇者が\\N[1]に攻撃" &&
                preview.Restored == "英雄が\\N[1]に攻撃" &&
                preview.Terms.Count == 1 && preview.Codes.Count == 1,
                $"保护后 {preview.Protected}｜还原 {preview.Restored}｜术语 {preview.Terms.Count}｜控制码 {preview.Codes.Count}");

            // ── 6. VM：巡检 + 只重译未落实项（echo） ──
            g.Save();
            var ui2 = new YesUi();
            var vm2 = new MainViewModel(ui2);
            vm2.Settings.ProviderId = "echo";
            vm2.Settings.UseGlossary = true;
            vm2.Settings.CacheEnabled = false;
            vm2.ReloadGlossary();
            vm2.Project = project;

            vm2.InspectUnfulfilledCommand.Execute(null);
            Check("术语表：界面显示巡检结果", vm2.UnfulfilledText.Contains("1 条"), vm2.UnfulfilledText);

            vm2.RetranslateUnfulfilledCommand.Execute(null);
            for (int i = 0; i < 150 && vm2.Busy; i++) Thread.Sleep(100);
            Thread.Sleep(300);

            var u1 = project.Segments.First(s => s.Id == "u1");
            var u2 = project.Segments.First(s => s.Id == "u2");
            var u3 = project.Segments.First(s => s.Id == "u3");
            Check("术语表：只重译未落实项",
                u1.HasTranslation && u1.Translated.Contains("英雄") &&
                u2.Translated == "英雄很强" && u3.Translated == "村民来了",
                $"{u1.Translated} / {u2.Translated} / {u3.Translated}");

            var projFile = ProjectStore.PathFor("selftest-inspect");
            if (File.Exists(projFile)) { try { File.Delete(projFile); } catch { } }
            foreach (var f in Directory.GetFiles(AppPaths.ProjectsDir, "selftest-inspect*.bak-*"))
            {
                try { File.Delete(f); } catch { }
            }
        }
        catch (Exception ex)
        {
            Check("术语表：巡检自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try
            {
                if (backup is not null) File.WriteAllBytes(path, backup);
                if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
            }
            catch { }
        }
    }

    private static List<GlossaryEntry> Glossary0(MainViewModel vm) => vm.Glossary.Entries.ToList();
}
