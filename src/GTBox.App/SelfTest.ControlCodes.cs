using System.IO;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestControlCodes()
    {
        var path = AppPaths.GlossaryFile;
        var backup = File.Exists(path) ? File.ReadAllBytes(path) : null;
        try
        {
            // ── 1. 保护 / 还原往返 ──
            var original = "\\N[1]は%2に<br>攻撃した&#160;\\C[3]！";
            var (protectedText, map) = ControlCodeGuard.Protect(original);
            var (restored, lost) = ControlCodeGuard.Restore(protectedText, map);
            Check("控制码：保护后原文控制码消失",
                !protectedText.Contains("\\N[1]") && !protectedText.Contains("%2") && !protectedText.Contains("<br>"),
                protectedText);
            Check("控制码：还原成原文", restored == original && lost.Count == 0, restored);
            Check("控制码：识别有多少个", map.Count == 5, map.Count + " 个");

            // ── 2. 模型把占位符弄丢了要能发现 ──
            var mangled = protectedText.Replace(map.Keys.First(), "");
            var (_, lostList) = ControlCodeGuard.Restore(mangled, map);
            Check("控制码：丢失能被发现", lostList.Count == 1, $"丢失 {lostList.Count} 个");

            // ── 2b. 丢了还要按原位置补回去 ──
            var (refilledText, lostAfter, refilled) =
                ControlCodeGuard.RestoreWithRefill(mangled, map, protectedText);
            var firstCode = map.Values.First();
            var firstToken = map.Keys.First();
            var expectBefore = protectedText.IndexOf(firstToken, StringComparison.Ordinal);
            var expectAfter = refilledText.IndexOf(firstCode, StringComparison.Ordinal);
            Check("控制码：丢失时按原位置回填",
                refilled.Count == 1 && lostAfter.Count == 1 && refilledText.Contains(firstCode),
                $"回填 {refilled.Count} 处，位置 {expectBefore} → {expectAfter}");

            // ── 3. 普通文本不动 ──
            var (plain, plainMap) = ControlCodeGuard.Protect("こんにちは、勇者よ。");
            Check("控制码：普通文本不动", plain == "こんにちは、勇者よ。" && plainMap.Count == 0, plain);
            Check("控制码：HasControlCode", ControlCodeGuard.HasControlCode("a\\N[1]b") &&
                  !ControlCodeGuard.HasControlCode("普通的一句话"));

            // ── 4. 和术语表叠加：两套括号互不干扰 ──
            var g = new GlossaryStore();
            g.Entries.Clear();
            g.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "英雄", Enabled = true });

            var (codeProtected, codeMap) = ControlCodeGuard.Protect("勇者が\\N[1]を守る");
            var (termProtected, termMap) = g.Protect(codeProtected);
            var termRestored = g.RestoreDetailed(termProtected, termMap);
            var (final, finalLost) = ControlCodeGuard.Restore(termRestored.Text, codeMap);
            Check("控制码：和术语表叠加还原", final == "英雄が\\N[1]を守る" && finalLost.Count == 0,
                final);

            // ── 5. 走完整翻译链路（echo，不联网） ──
            g.Save();
            var project = new TranslationProject
            {
                GameId = "selftest-controlcode", GameTitle = "Code", EngineId = "mv",
                SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo"
            };
            project.Segments.Add(new Segment
            {
                Id = "c1", File = "Map001.json", Locator = "1",
                Original = "勇者が\\N[1]に%2した", Translated = "", Kind = "message"
            });
            ProjectStore.Save(project);

            var ui = new YesUi();
            var vm = new MainViewModel(ui);
            vm.Settings.ProviderId = "echo";
            vm.Settings.UseGlossary = true;
            vm.Settings.ProtectControlCodes = true;
            vm.Settings.CacheEnabled = false;
            vm.ReloadGlossary();
            vm.Project = project;

            vm.TranslateCommand.Execute(null);
            for (int i = 0; i < 150 && vm.Busy; i++) Thread.Sleep(100);
            Thread.Sleep(300);

            var seg = project.Segments.First(s => s.Id == "c1");
            Check("控制码：翻译后控制码原样保留",
                seg.HasTranslation && seg.Translated.Contains("\\N[1]") && seg.Translated.Contains("%2") &&
                seg.Translated.Contains("英雄"),
                seg.Translated);

            var projFile = ProjectStore.PathFor("selftest-controlcode");
            if (File.Exists(projFile)) { try { File.Delete(projFile); } catch { } }
        }
        catch (Exception ex)
        {
            Check("控制码：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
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
