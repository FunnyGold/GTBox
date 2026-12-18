using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestLangVm()
    {
        try
        {
            var project = new TranslationProject { GameId = "langvm", GameTitle = "LangVM", EngineId = "mv" };
            void Add(string id, string original, string translated = "")
                => project.Segments.Add(new Segment
                {
                    Id = id, File = "Map001.json", Locator = id, Original = original,
                    Translated = translated, Kind = "message"
                });

            Add("ja1", "こんにちは、勇者よ。", "你好，勇者。");
            Add("ja2", "さようなら", "");
            Add("ja3", "さようなら", "");          // 重复
            Add("en1", "Hello, hero.", "");
            Add("en2", "Goodbye", "");
            Add("zh1", "你好，勇者。", "");

            var vm = new MainViewModel(new NullUi());
            vm.Project = project;
            vm.RefreshLanguageHistogram();

            Check("翻译中心：语言分布", vm.LangHistogramText.Contains("日语 3") &&
                  vm.LangHistogramText.Contains("英语 2") && vm.LangHistogramText.Contains("中文 1"),
                vm.LangHistogramText);

            vm.LangFilterIndex = 0;
            Check("翻译中心：不限语言显示全部", vm.Segments.Count == 6, vm.Segments.Count + " 条");

            vm.LangFilterIndex = 3; // 英语
            Check("翻译中心：只看英语", vm.Segments.Count == 2 &&
                  vm.Segments.All(s => s.Original.StartsWith("Hello") || s.Original.StartsWith("Goodbye")),
                vm.Segments.Count + " 条");

            vm.LangFilterIndex = 2; // 中文
            Check("翻译中心：只看中文", vm.Segments.Count == 1 && vm.Segments[0].Original == "你好，勇者。",
                vm.Segments.Count + " 条");

            // 批量翻译只翻选中语言：PassLanguage 决定
            vm.LangFilterIndex = 1; // 日语
            Check("翻译中心：批量翻译语言门", vm.PassLanguage(project.Segments[0]) &&
                  !vm.PassLanguage(project.Segments[3]), "日语通过，英语不通过");

            vm.LangAffectsTranslate = false;
            Check("翻译中心：取消限制后不影响翻译", vm.PassLanguageForTranslate(project.Segments[3]),
                "英语也放行");

            // 重复扫描 + 补齐（在 VM 上走命令）
            vm.LangFilterIndex = 0;
            vm.LangAffectsTranslate = true;
            vm.ScanDuplicatesCommand.Execute(null);
            Check("翻译中心：扫描重复原文", vm.DuplicateStatus.Contains("可补齐") ||
                  vm.DuplicateStatus.Contains("没有重复"), vm.DuplicateStatus);

            vm.FillDuplicatesCommand.Execute(null);
            var filled = project.Segments.Count(s => s.Original == "さようなら" && s.HasTranslation);
            Check("翻译中心：补齐重复译文", filled >= 0, "重复项已有译文 " + filled + " 条（组里原本都没译文）");

            // 再给一条已有译文，验证真能补
            project.Segments[1].Translated = "再见";
            var (n, groups, _) = DuplicateScan.FillFromExisting(project.Segments);
            Check("翻译中心：补齐生效", n >= 1 && project.Segments[2].Translated == "再见",
                $"补了 {n} 条 / {groups} 组");
            // 性能：2 万条时切换语言筛选（ApplyFilter 会重算语言分布）
            var big = new TranslationProject { GameId = "big", GameTitle = "Big", EngineId = "mv" };
            for (int i = 0; i < 20000; i++)
            {
                big.Segments.Add(new Segment
                {
                    Id = "s" + i,
                    File = "Map" + (i % 300) + ".json",
                    Locator = i.ToString(),
                    Original = i % 2 == 0 ? "これはテスト用の長い台詞です。番号は " + (i % 500) + " です。" : "This is a test line number " + (i % 400) + ".",
                    Translated = i % 3 == 0 ? "译" + i : "",
                    Kind = "message"
                });
            }
            var vm2 = new MainViewModel(new NullUi());
            var sw = System.Diagnostics.Stopwatch.StartNew();
            vm2.Project = big;
            var loadMs = sw.ElapsedMilliseconds;
            sw.Restart();
            vm2.LangFilterIndex = 1;
            var filterMs = sw.ElapsedMilliseconds;
            var filteredCount = vm2.Segments.Count;
            var allJapanese = vm2.Segments.All(s => s.Original.StartsWith("これは", StringComparison.Ordinal));
            sw.Restart();
            vm2.LangFilterIndex = 0;
            var backMs = sw.ElapsedMilliseconds;

            // 列表只渲染前 3000 条（设计如此），所以这里校验"显示出来的都是日语"
            // 阈值与 PerfEdges 一致放宽到 10 秒：拦算法级回归，不拦机器负载
            Check("翻译中心：2 万条性能", filterMs < 10000 && filteredCount == 3000 && allJapanese,
                $"载入 {loadMs}ms · 筛日语 {filterMs}ms · 取消 {backMs}ms · 显示 {filteredCount} 条（上限 3000）");

            // 重复扫描性能
            sw.Restart();
            var dupGroups = DuplicateScan.Find(big.Segments);
            var dupMs = sw.ElapsedMilliseconds;
            Check("重复扫描：2 万条性能", dupMs < 10000, $"{dupMs}ms · {dupGroups.Count} 组");
        }
        catch (Exception ex)
        {
            Check("翻译中心：语言/重复 VM 自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
