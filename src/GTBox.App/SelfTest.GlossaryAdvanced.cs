using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>确认框一律点「是」的界面桩，用于测需要确认的流程。</summary>
    private sealed class YesUi : IUiService
    {
        public List<string> Infos { get; } = new();
        public string? PickFile(string filter, string title) => null;
        public string? PickFolder(string title) => null;
        public string? SaveFile(string filter, string defaultName, string title) => null;
        public bool Confirm(string message, string title = "确认") => true;
        public void Info(string message) => Infos.Add(message);
        public void Error(string message) => Infos.Add("ERR " + message);
        public void OpenFolder(string path) { }
        public void OpenUrl(string url) { }
    }

    private static void TestGlossaryAdvanced()
    {
        var path = AppPaths.GlossaryFile;
        var backup = File.Exists(path) ? File.ReadAllBytes(path) : null;
        try
        {
            // ── 1. 占位符和原文撞车时自动换一对括号 ──
            var g = new GlossaryStore();
            g.Entries.Clear();
            g.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "英雄", Enabled = true });
            var (p1, m1) = g.Protect("原文里本来就有⟦1⟧这样的括号：勇者");
            var r1 = g.Restore(p1, m1);
            // 原文里的 ⟦1⟧ 是字面内容，必须原样保留；术语得换另一对括号当占位符
            Check("术语表：撞车时自动换占位符",
                p1.Contains("〖1〗") && r1 == "原文里本来就有⟦1⟧这样的括号：英雄", p1);

            // ── 2. 模型改坏占位符：要报告 + 用原文兜底 ──
            var (_, m2) = g.Protect("勇者が来た");
            var bad = g.RestoreDetailed("英雄が来た（占位符被吃掉）", m2);
            Check("术语表：占位符丢失能被发现",
                bad.LostTerms.Count == 1 && bad.Text.Contains("英雄"),
                $"丢失 {bad.LostTerms.Count} 个：" + string.Join("/", bad.LostTerms));

            // ── 3. 兜底长词优先，且不产生「英雄王王」 ──
            g.Entries.Clear();
            g.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "英雄", Enabled = true });
            g.Entries.Add(new GlossaryEntry { Source = "勇者王", Target = "英雄王", Enabled = true });
            var fixedUp = g.Restore("勇者王が来た", new Dictionary<string, string>());
            Check("术语表：兜底不重复替换", fixedUp == "英雄王が来た", fixedUp);

            // 译文里包含原文的自映射不能无限套娃
            g.Entries.Clear();
            g.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "勇者王", Enabled = true });
            var selfMap = g.Restore("勇者だ", new Dictionary<string, string>());
            Check("术语表：自映射不套娃", selfMap == "勇者だ", selfMap);

            // ── 4. 缓存签名只看命中的术语 ──
            var sig1 = GlossaryStore.Signature("⟦1⟧の剣", new Dictionary<string, string> { ["⟦1⟧"] = "英雄" });
            var sig2 = GlossaryStore.Signature("⟦1⟧の剣", new Dictionary<string, string> { ["⟦1⟧"] = "勇者" });
            var sig3 = GlossaryStore.Signature("ただの文", new Dictionary<string, string>());
            var sig4 = GlossaryStore.Signature("ただの文", new Dictionary<string, string>());
            Check("术语表：缓存签名随命中术语变化", sig1 != sig2 && sig3 == sig4,
                $"{sig1} / {sig2} / {sig3}");

            // ── 5. 冲突检测 ──
            g.Entries.Clear();
            g.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "英雄", Enabled = true });
            g.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "勇士", Enabled = true, GameId = "g1" });
            g.Entries.Add(new GlossaryEntry { Source = "魔王", Target = "魔王", Enabled = true });
            var conflicts = g.FindConflicts();
            Check("术语表：冲突检测", conflicts.Count == 1 && conflicts[0].targets.Count == 2,
                conflicts.Count == 0 ? "没检出" : conflicts[0].source + " → " + string.Join("/", conflicts[0].targets));

            // ── 6. 命中判断（重译筛选） ──
            Check("术语表：命中判断", g.HitsAny("勇者が来た", "g1") && !g.HitsAny("村人が来た", "g1"),
                "勇者命中 / 村人不命中");

            // ── 7. 「按术语表重译」整条链路（用 echo 引擎，不联网） ──
            g.Entries.Clear();
            g.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "英雄", Enabled = true });
            g.Save();

            var project = new TranslationProject
            {
                GameId = "selftest-gloss-retrans", GameTitle = "Retrans", EngineId = "mv",
                SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo"
            };
            project.Segments.Add(new Segment
            {
                Id = "r1", File = "Map001.json", Locator = "1", Original = "勇者が来た", Translated = "旧译文一", Kind = "message"
            });
            project.Segments.Add(new Segment
            {
                Id = "r2", File = "Map001.json", Locator = "2", Original = "村人が来た", Translated = "旧译文二", Kind = "message"
            });

            // 真实场景里项目文件已经存在，重译前才会备份
            ProjectStore.Save(project);

            var ui = new YesUi();
            var vm = new MainViewModel(ui);
            vm.Settings.ProviderId = "echo";
            vm.Settings.UseGlossary = true;
            vm.ReloadGlossary();
            vm.Project = project;

            vm.RetranslateByGlossaryCommand.Execute(null);
            // AsyncRelayCommand 是 fire-and-forget，等它跑完
            for (int i = 0; i < 100 && vm.Busy; i++) Thread.Sleep(100);
            Thread.Sleep(400);

            var r1Seg = project.Segments.First(s => s.Id == "r1");
            var r2Seg = project.Segments.First(s => s.Id == "r2");
            Check("术语表：按术语表重译只动命中的条目",
                r1Seg.HasTranslation && r1Seg.Translated != "旧译文一" && r2Seg.Translated == "旧译文二",
                $"命中项 {r1Seg.Translated} / 未命中项 {r2Seg.Translated}");

            var backups = Directory.GetFiles(AppPaths.ProjectsDir, "selftest-gloss-retrans*.bak-*");
            Check("术语表：重译前备份项目", backups.Length > 0, backups.Length + " 个备份");
            foreach (var f in backups) { try { File.Delete(f); } catch { } }
            var projFile = ProjectStore.PathFor("selftest-gloss-retrans");
            if (File.Exists(projFile)) { try { File.Delete(projFile); } catch { } }
        }
        catch (Exception ex)
        {
            Check("术语表：进阶自测不崩", false, ex.GetType().Name + ": " + ex.Message);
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
