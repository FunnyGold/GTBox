using GTBox.Core;
using GTBox.Core.Models;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>扫描名词：结果要真的出来，并且自动展开候选区（否则用户看不到）。</summary>
    private static void TestGlossaryScanFlow()
    {
        try
        {
            var project = new TranslationProject
            {
                GameId = "selftest-scan", GameTitle = "Scan", EngineId = "mv",
                SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo"
            };
            void Add(string id, string text) => project.Segments.Add(new Segment
            {
                Id = id, File = "Map001.json", Locator = id, Kind = "message", Original = text
            });
            Add("a", "アリスさんが来た");
            Add("b", "アリスさんは強い");
            Add("c", "魔王城へ向かう");
            Add("d", "魔王城は北にある");
            Add("e", "エリクサーを買った");
            Add("f", "エリクサーは高い");

            var vm = new MainViewModel(new YesUi());
            vm.Project = project;
            vm.GlossarySuggestions.Clear();
            vm.GlossaryCandidatesOpen = false;

            vm.SuggestGlossaryCommand.Execute(null);
            for (int i = 0; i < 100 && vm.Busy; i++) Thread.Sleep(100);
            Thread.Sleep(300);

            Check("扫描名词：出候选", vm.GlossarySuggestions.Count >= 3,
                $"{vm.GlossarySuggestions.Count} 个，示例 " +
                string.Join("、", vm.GlossarySuggestions.Take(3).Select(s => s.Term + "(" + s.Kind + ")")));
            Check("扫描名词：自动展开候选区", vm.GlossaryCandidatesOpen,
                "IsExpanded=" + vm.GlossaryCandidatesOpen);
            Check("扫描名词：工具栏显示数量",
                vm.GlossaryCandidatesText == $"候选：{vm.GlossarySuggestions.Count} 个",
                vm.GlossaryCandidatesText);
            Check("扫描名词：候选带类型",
                vm.GlossarySuggestions.Any(s => s.Kind == "人名") &&
                vm.GlossarySuggestions.Any(s => s.Kind == "地名"),
                string.Join("、", vm.GlossarySuggestions.Select(s => s.Term + "=" + s.Kind)));
        }
        catch (Exception ex)
        {
            Check("扫描名词：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
