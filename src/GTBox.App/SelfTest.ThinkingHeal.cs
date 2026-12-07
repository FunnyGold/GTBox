using System.IO;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>思考模型自愈：只吐思考 → 自动 /no_think；输出被截断 → 自动放大 max_tokens。</summary>
    private static void TestThinkingAutoHeal()
    {
        var path = AppPaths.GlossaryFile;
        var backup = File.Exists(path) ? File.ReadAllBytes(path) : null;
        try
        {
            TranslationProject Make(string id, int count)
            {
                var p = new TranslationProject
                {
                    GameId = "selftest-" + id, GameTitle = id, EngineId = "mv",
                    SourceLang = "ja", TargetLang = "zh-CN", ProviderId = id
                };
                for (int i = 0; i < count; i++)
                    p.Segments.Add(new Segment
                    {
                        Id = id + i, File = "Map001.json", Locator = i.ToString(), Kind = "message",
                        Original = "セリフ " + i
                    });
                return p;
            }

            AppSettings Settings(string providerId, int maxTokens, bool disableThinking) => new()
            {
                ProviderId = providerId, SourceLang = "ja", TargetLang = "zh-CN",
                ContextScope = "off", Concurrency = 2, CacheEnabled = false, UseGlossary = false,
                ProtectControlCodes = false, BatchOverride = 4, RetryCount = 0,
                Providers = { }
            };

            // ── 1. 截断 → 自动放大 max_tokens ──
            var p1 = Make("truncstub", 4);
            var s1 = new AppSettings
            {
                ProviderId = "truncstub", SourceLang = "ja", TargetLang = "zh-CN",
                ContextScope = "off", Concurrency = 2, CacheEnabled = false, UseGlossary = false,
                ProtectControlCodes = false, BatchOverride = 4, RetryCount = 0
            };
            s1.GetProvider("truncstub").MaxTokens = 1024;
            var svc1 = new TranslationService();
            svc1.RunAsync(p1, s1, new GlossaryStore(), new TranslationCache(), _ => true,
                    new Progress<TranslationProgress>(), default).GetAwaiter().GetResult();
            Check("自愈：截断时自动放大 max_tokens",
                p1.Segments.All(x => x.HasTranslation) && svc1.EscalatedTokens == 2048,
                $"译了 {p1.Segments.Count(x => x.HasTranslation)}/4，提到 {svc1.EscalatedTokens} tokens");

            // ── 2. 只吐思考 → 自动 /no_think ──
            var p2 = Make("thinkstub", 4);
            var s2 = new AppSettings
            {
                ProviderId = "thinkstub", SourceLang = "ja", TargetLang = "zh-CN",
                ContextScope = "off", Concurrency = 2, CacheEnabled = false, UseGlossary = false,
                ProtectControlCodes = false, BatchOverride = 4, RetryCount = 0
            };
            var svc2 = new TranslationService();
            svc2.RunAsync(p2, s2, new GlossaryStore(), new TranslationCache(), _ => true,
                    new Progress<TranslationProgress>(), default).GetAwaiter().GetResult();
            Check("自愈：只吐思考时自动关思考",
                p2.Segments.All(x => x.HasTranslation) && svc2.UsedThinkingFallback,
                $"译了 {p2.Segments.Count(x => x.HasTranslation)}/4，UsedThinkingFallback={svc2.UsedThinkingFallback}");

            // ── 3. 模型名识别 ──
            Check("自愈：思考型模型名识别",
                TranslationService.LooksLikeThinkingModel("qwen3-4b-thinking-2507") &&
                TranslationService.LooksLikeThinkingModel("deepseek-reasoner") &&
                !TranslationService.LooksLikeThinkingModel("qwen3-4b-2507-instruct"),
                "thinking/reasoner 命中，instruct 不命中");
        }
        catch (Exception ex)
        {
            Check("自愈：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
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
