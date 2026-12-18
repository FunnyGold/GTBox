using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>每批条数覆盖 + 两个参数预设。</summary>
    private static void TestPerfKnobs()
    {
        try
        {
            // 1) BatchOverride 真的改变分块数量
            var project = new TranslationProject
            {
                GameId = "selftest-knob", GameTitle = "Knob", EngineId = "mv",
                SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echoslow"
            };
            for (int i = 0; i < 20; i++)
                project.Segments.Add(new Segment
                {
                    Id = "k" + i, File = "Map001.json", Locator = i.ToString(), Kind = "message",
                    Original = "行 " + i
                });

            var settings = new AppSettings
            {
                ProviderId = "echoslow", SourceLang = "ja", TargetLang = "zh-CN",
                ContextScope = "off", Concurrency = 2, CacheEnabled = false, UseGlossary = false,
                ProtectControlCodes = false, BatchOverride = 5
            };
            var service = new TranslationService();
            service.RunAsync(project, settings, new GlossaryStore(), new TranslationCache(), _ => true,
                    new Progress<TranslationProgress>(), default)
                .GetAwaiter().GetResult();
            var chunks = service.ChunkTimings.Count;
            Check("参数：每批条数生效", chunks == 4, $"{chunks} 个请求（每批 5 条、共 20 条）");
            Check("参数：每批条数跑完都译了", project.Segments.All(s => s.HasTranslation),
                $"{project.Segments.Count(s => s.HasTranslation)}/20");

            // 2) 两个预设
            var vm = new MainViewModel(new YesUi());
            vm.RestoreLegacyPerfCommand.Execute(null);
            Check("参数：恢复旧版预设",
                vm.Settings.Concurrency == 3 && vm.Settings.BatchOverride == 12 &&
                vm.Settings.GetProvider(vm.Settings.ProviderId).MaxCharsPerRequest == 2500 &&
                vm.Settings.GetProvider(vm.Settings.ProviderId).MaxTokens == 512,
                $"并发{vm.Settings.Concurrency} / 批{vm.Settings.BatchOverride} / " +
                $"{vm.Settings.GetProvider(vm.Settings.ProviderId).MaxCharsPerRequest} 字符");

            vm.CloudPerfPresetCommand.Execute(null);
            Check("参数：云端推荐预设",
                vm.Settings.Concurrency == 10 && vm.Settings.BatchOverride == 16 &&
                vm.Settings.GetProvider(vm.Settings.ProviderId).MaxCharsPerRequest == 12000 &&
                vm.Settings.GetProvider(vm.Settings.ProviderId).MaxTokens == 2048,
                $"并发{vm.Settings.Concurrency} / 批{vm.Settings.BatchOverride} / " +
                $"{vm.Settings.GetProvider(vm.Settings.ProviderId).MaxCharsPerRequest} 字符");
        }
        catch (Exception ex)
        {
            Check("参数：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
