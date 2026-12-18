using System.IO;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestGlossaryReplace()
    {
        var path = AppPaths.GlossaryFile;
        var backup = File.Exists(path) ? File.ReadAllBytes(path) : null;
        try
        {
            // ── 1. 改译文会记历史，最多 5 条 ──
            var g = new GlossaryStore();
            g.Entries.Clear();
            var entry = new GlossaryEntry { Source = "勇者", Target = "勇士", Enabled = true };
            g.Entries.Add(entry);
            g.Save();                      // 建立快照

            entry.Target = "英雄";
            g.Save();
            var afterFirst = entry.History.Count;
            var firstOld = afterFirst > 0 ? entry.History[^1].OldTarget : "";

            for (int i = 0; i < 6; i++)
            {
                entry.Target = "英雄" + i;
                g.Save();
            }
            Check("术语表：改译文记录旧译法", afterFirst == 1 && firstOld == "勇士",
                $"{afterFirst} 条，最近旧译法「{firstOld}」");
            Check("术语表：历史最多留 5 条", entry.History.Count == 5, entry.History.Count + " 条");

            // 改回原值时不留重复历史
            var fake = new GlossaryEntry { Source = "魔王", Target = "A", Enabled = true };
            g.Entries.Add(fake);
            g.Save();
            fake.Target = "B";
            g.Save();
            fake.Target = "A";
            g.Save();
            Check("术语表：改回原值不重复记历史",
                fake.History.All(h => h.OldTarget != fake.Target), fake.History.Count + " 条");

            // ── 2. 旧译法批量替换已有译文（走 VM 命令） ──
            g.Entries.Clear();
            g.Entries.Add(new GlossaryEntry
            {
                Source = "勇者", Target = "英雄", Enabled = true,
                History = new List<GlossaryHistoryItem>
                {
                    new() { OldTarget = "勇士", ChangedAt = 1 }
                }
            });
            g.Save();

            var project = new TranslationProject
            {
                GameId = "selftest-gloss-replace", GameTitle = "Replace", EngineId = "mv",
                SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo"
            };
            project.Segments.Add(new Segment
            {
                Id = "p1", File = "Map001.json", Locator = "1", Original = "勇者が来た",
                Translated = "勇士来了", Kind = "message"
            });
            project.Segments.Add(new Segment
            {
                Id = "p2", File = "Map001.json", Locator = "2", Original = "勇者は強い",
                Translated = "勇士很强，勇士万岁", Kind = "message"
            });
            project.Segments.Add(new Segment
            {
                Id = "p3", File = "Map001.json", Locator = "3", Original = "村人",
                Translated = "村民", Kind = "message"
            });
            ProjectStore.Save(project);

            var ui = new YesUi();
            var vm = new MainViewModel(ui);
            vm.Settings.ProviderId = "echo";
            vm.ReloadGlossary();
            vm.Project = project;

            Check("术语表：能发现旧译法命中", vm.GlossaryOldTargetHint.Contains("2 条"),
                vm.GlossaryOldTargetHint);

            vm.ReplaceOldTermsCommand.Execute(null);
            // 等命令自身完成（IsRunning 同步置位），避免 Busy 尚未置位时误以为完成导致撤销过早执行。
            for (int i = 0; i < 300 && (vm.ReplaceOldTermsCommand.IsRunning || vm.Busy); i++) Thread.Sleep(100);
            Thread.Sleep(300);

            var p1 = project.Segments.First(s => s.Id == "p1");
            var p2 = project.Segments.First(s => s.Id == "p2");
            var p3 = project.Segments.First(s => s.Id == "p3");
            Check("术语表：批量替换旧译法",
                p1.Translated == "英雄来了" && p2.Translated == "英雄很强，英雄万岁" && p3.Translated == "村民",
                $"{p1.Translated} / {p2.Translated} / {p3.Translated}");

            var backups = Directory.GetFiles(AppPaths.ProjectsDir, "selftest-gloss-replace*.bak-*");
            Check("术语表：替换前备份项目", backups.Length > 0, backups.Length + " 个备份");

            Check("术语表：替换后提示消失", vm.GlossaryOldTargetHint == "", "「" + vm.GlossaryOldTargetHint + "」");

            // ── 3. 撤销 ──
            vm.UndoReplaceOldTermsCommand.Execute(null);
            // 撤销可能写项目/刷新缓存，固定 200ms 在慢机上不够；轮询等待目标文本恢复（最多 5 秒）。
            for (int i = 0; i < 50 && !(p1.Translated == "勇士来了" && p2.Translated == "勇士很强，勇士万岁"); i++)
                Thread.Sleep(100);
            Check("术语表：替换可撤销",
                p1.Translated == "勇士来了" && p2.Translated == "勇士很强，勇士万岁",
                p1.Translated + " / " + p2.Translated);

            foreach (var f in backups) { try { File.Delete(f); } catch { } }
            var projFile = ProjectStore.PathFor("selftest-gloss-replace");
            if (File.Exists(projFile)) { try { File.Delete(projFile); } catch { } }
        }
        catch (Exception ex)
        {
            Check("术语表：替换自测不崩", false, ex.GetType().Name + ": " + ex.Message);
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
}
