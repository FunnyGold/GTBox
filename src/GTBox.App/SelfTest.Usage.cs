using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Translation;
using System.Net;
using System.Net.Http;
using System.Text;

namespace GTBox.App;

/// <summary>P1-6 token 用量累计与费用估算的纯静态测试。</summary>
public static partial class SelfTest
{
    private static void TestTranslationUsage()
    {
        var ps = new ProviderSettings();
        var ctx = new ProviderContext { Settings = ps, Http = new HttpClient() };
        ctx.AddUsage(100, 50, 150);
        ctx.AddUsage(200, 100, null);
        Check("P1-6 用量：ProviderContext 累计多次 prompt/completion/total 与带 usage 响应数",
            ctx.AccumulatedPromptTokens == 300 && ctx.AccumulatedCompletionTokens == 150
            && ctx.AccumulatedTotalTokens == 450 && ctx.UsageResponseCount == 2,
            $"{ctx.AccumulatedPromptTokens}/{ctx.AccumulatedCompletionTokens}/{ctx.AccumulatedTotalTokens}/{ctx.UsageResponseCount}");
        var clone = new ProviderContext { Settings = ps, Http = ctx.Http };
        clone.CopyAccumulatedFrom(ctx);
        Check("P1-6 用量：上下文克隆（重试/关思考）保留已累计 usage",
            clone.AccumulatedTotalTokens == 450 && clone.AccumulatedPromptTokens == 300 && clone.UsageResponseCount == 2, "ok");
        var plain = TranslationService.FormatUsage(300, 150, 450, 2, ps);
        Check("P1-6 用量：未配单价时只显示本轮 token/输入输出/响应数，不算费用",
            plain.Contains("Token 本轮 450") && plain.Contains("输入 300") && plain.Contains("输出 150")
            && plain.Contains("2 次带 usage") && !plain.Contains("估算费用"), plain);
        ps.PromptPricePerMillion = 2.0;
        ps.CompletionPricePerMillion = 8.0;
        var priced = TranslationService.FormatUsage(300, 150, 450, 2, ps);
        Check("P1-6 用量：配置单价后给出估算费用（300*2 + 150*8）/1M = 0.0018",
            priced.Contains("估算费用") && priced.Contains("0.0018"), priced);
        Check("P1-6 用量：total=0 时不显示任何用量文本", TranslationService.FormatUsage(0, 0, 0, 0, ps) == "", "ok");
        Check("P1-6 用量：AppSettings 累计字段默认 0", new AppSettings().UsagePromptTokensTotal == 0
            && new AppSettings().UsageCompletionTokensTotal == 0 && new AppSettings().UsageRequestsTotal == 0
            && new AppSettings().UsageBudgetTokens == 0, "ok");
        Check("P1-6 预算：未达阈值/预算为0不提醒，累计达到或超过预算给出 ⚠ 文案",
            TranslationService.FormatBudgetWarning(999, 1000) == ""
            && TranslationService.FormatBudgetWarning(5000, 0) == ""
            && TranslationService.FormatBudgetWarning(1000, 1000).Contains("⚠ 已达 token 预算 1,000")
            && TranslationService.FormatBudgetWarning(1200, 1000).Contains("已达 token 预算"), "ok");
        Check("P1-6 预算硬上限：0=不限，累计达到或超过预算才阻止继续翻译",
            !MainViewModel.IsUsageBudgetReached(999, 1000)
            && !MainViewModel.IsUsageBudgetReached(999, 0)
            && MainViewModel.IsUsageBudgetReached(1000, 1000)
            && MainViewModel.IsUsageBudgetReached(1200, 1000), "ok");
        try
        {
            var providerSettings = new ProviderSettings
            {
                Id = "openai", ApiKey = "test-key", BaseUrl = "http://localhost/v1", Model = "test-model"
            };
            var http = new HttpClient(new UsageStubHandler());
            var providerCtx = new ProviderContext { Settings = providerSettings, Http = http };
            var openai = new OpenAiProvider();
            var result = openai.TranslateBatchAsync(new[] { "こんにちは" }, "ja", "zh-CN", providerCtx, CancellationToken.None).GetAwaiter().GetResult();
            Check("P1-6 接口集成：OpenAI 兼容响应真实解析 choices + usage 并累计",
                result.Count == 1 && result[0] == "你好" && providerCtx.LastPromptTokens == 11
                && providerCtx.LastCompletionTokens == 7 && providerCtx.LastTotalTokens == 18
                && providerCtx.AccumulatedTotalTokens == 18 && providerCtx.UsageResponseCount == 1,
                $"result={string.Join(",", result)} usage={providerCtx.LastPromptTokens}/{providerCtx.LastCompletionTokens}/{providerCtx.LastTotalTokens}");
        }
        catch (Exception ex) { Check("P1-6 接口集成：OpenAI 兼容响应真实解析 choices + usage 并累计", false, ex.Message); }

        TestRetryUsageAccumulation();
    }

    /// <summary>自动关思考 / 放大 max_tokens 重试时，所有实际请求的 usage 都应回写并累计到本轮统计。</summary>
    private static void TestRetryUsageAccumulation()
    {
        try
        {
            static TranslationProject Project()
            {
                var p = new TranslationProject
                {
                    GameId = "selftest-usage-retry", GameTitle = "usage-retry", EngineId = "mv",
                    SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "openai"
                };
                p.Segments.Add(new Segment
                {
                    Id = "usage-retry-0", File = "Map001.json", Locator = "0", Kind = "message", Original = "こんにちは"
                });
                return p;
            }

            static AppSettings Settings(bool disableThinking = false)
            {
                var s = new AppSettings
                {
                    ProviderId = "openai", SourceLang = "ja", TargetLang = "zh-CN", ContextScope = "off",
                    Concurrency = 1, CacheEnabled = false, UseGlossary = false, ProtectControlCodes = false,
                    BatchOverride = 1, RetryCount = 0
                };
                var ps = s.GetProvider("openai");
                ps.ApiKey = "test-key";
                ps.BaseUrl = "http://localhost/v1";
                ps.Model = "test-model";
                ps.MaxCharsPerRequest = 2000;
                ps.MaxTokens = 1024;
                ps.DisableThinking = disableThinking;
                return s;
            }

            static (TranslationService Svc, TranslationProject Project, ScriptedUsageHandler Handler, AppSettings Settings) Run(
                bool disableThinking, params (HttpStatusCode Status, string Json)[] responses)
            {
                var handler = new ScriptedUsageHandler(responses);
                var svc = new TranslationService(new HttpClient(handler));
                var project = Project();
                var settings = Settings(disableThinking);
                svc.RunAsync(project, settings, new GlossaryStore(), new TranslationCache(), _ => true,
                    null, default, (_, _, _) => true, preview: true).GetAwaiter().GetResult();
                return (svc, project, handler, settings);
            }

            // 1) 首次只吐思考（带 usage）→ 自动 /no_think 重试（带 usage）：两次都计入。
            var a = Run(false,
                (HttpStatusCode.OK, UsageJson("", "stop", 100, 40, 140, "先思考一下")),
                (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 120, 10, 130)));
            Check("P1-6 重试 usage：自动 /no_think 重试累计首次与最终两次 usage",
                a.Svc.UsedThinkingFallback && a.Project.Segments[0].HasTranslation
                && a.Svc.RunPromptTokens == 220 && a.Svc.RunCompletionTokens == 50
                && a.Svc.RunTotalTokens == 270 && a.Svc.RunUsageResponses == 2
                && a.Handler.RequestBodies.Count == 2
                && !a.Handler.RequestBodies[0].Contains("no_think")
                && a.Handler.RequestBodies[1].Contains("no_think")
                && a.Svc.BuildUsageSummary(a.Settings.GetProvider("openai")).Contains("Token 本轮 270")
                && a.Svc.BuildUsageSummary(a.Settings.GetProvider("openai")).Contains("2 次带 usage"),
                $"total={a.Svc.RunTotalTokens} p={a.Svc.RunPromptTokens} c={a.Svc.RunCompletionTokens} n={a.Svc.RunUsageResponses}");
            Check("P1-6 重试 usage：预算提醒使用含重试的累计值（首次 140 未达，两次 270 达预算）",
                TranslationService.FormatBudgetWarning(140, 270) == ""
                && TranslationService.FormatBudgetWarning(a.Svc.RunTotalTokens, 270).Contains("⚠ 已达 token 预算 270"),
                $"total={a.Svc.RunTotalTokens}");

            // 2) 普通一次请求：累计不变，也不误触发重试标记。
            var b = Run(false, (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 11, 7, 18)));
            Check("P1-6 重试 usage：普通单次请求仍只计一次 usage",
                !b.Svc.UsedThinkingFallback && b.Svc.EscalatedTokens == 0 && b.Handler.RequestBodies.Count == 1
                && b.Svc.RunPromptTokens == 11 && b.Svc.RunCompletionTokens == 7
                && b.Svc.RunTotalTokens == 18 && b.Svc.RunUsageResponses == 1,
                $"total={b.Svc.RunTotalTokens} n={b.Svc.RunUsageResponses}");

            // 3) 输出被思考吃光触发 max_tokens 放大重试：两次 usage 都计入。
            var c = Run(true,
                (HttpStatusCode.OK, UsageJson("", "length", 100, 900, 1000, "思考把额度吃光")),
                (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 100, 50, 150)));
            Check("P1-6 重试 usage：放大 max_tokens 重试累计两次 usage",
                c.Svc.EscalatedTokens == 2048 && c.Project.Segments[0].HasTranslation
                && c.Handler.RequestBodies.Count == 2 && c.Handler.RequestBodies[1].Contains("\"max_tokens\":2048")
                && c.Svc.RunPromptTokens == 200 && c.Svc.RunCompletionTokens == 950
                && c.Svc.RunTotalTokens == 1150 && c.Svc.RunUsageResponses == 2,
                $"escalated={c.Svc.EscalatedTokens} total={c.Svc.RunTotalTokens} n={c.Svc.RunUsageResponses}");

            // 4) 重试失败且第二次未返回 usage：首次已产生的 usage 仍保留。
            var d = Run(false,
                (HttpStatusCode.OK, UsageJson("", "stop", 100, 40, 140, "先思考一下")),
                (HttpStatusCode.InternalServerError, "{\"error\":\"boom\"}"));
            Check("P1-6 重试 usage：重试失败仍保留首次 usage",
                !d.Project.Segments[0].HasTranslation
                && d.Svc.RunPromptTokens == 100 && d.Svc.RunCompletionTokens == 40
                && d.Svc.RunTotalTokens == 140 && d.Svc.RunUsageResponses == 1,
                $"total={d.Svc.RunTotalTokens} n={d.Svc.RunUsageResponses} translated={d.Project.Segments[0].HasTranslation}");

            // 5) 重试也失败但第二次已产生 usage：连同首次一起累计，不重复、不遗漏。
            var e = Run(false,
                (HttpStatusCode.OK, UsageJson("", "stop", 100, 40, 140, "先思考一下")),
                (HttpStatusCode.OK, UsageJson("", "stop", 50, 20, 70, "仍然只思考")));
            Check("P1-6 重试 usage：重试失败时第二次已产生的 usage 也计入",
                !e.Project.Segments[0].HasTranslation
                && e.Svc.RunPromptTokens == 150 && e.Svc.RunCompletionTokens == 60
                && e.Svc.RunTotalTokens == 210 && e.Svc.RunUsageResponses == 2,
                $"total={e.Svc.RunTotalTokens} n={e.Svc.RunUsageResponses} translated={e.Project.Segments[0].HasTranslation}");
        }
        catch (Exception ex)
        {
            Check("P1-6 重试 usage：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }

    private static string UsageJson(string content, string finishReason, int prompt, int completion, int total, string reasoning = "")
    {
        static string Esc(string s) => System.Text.Json.JsonSerializer.Serialize(s);
        return "{\"choices\":[{\"message\":{\"content\":" + Esc(content) +
               ",\"reasoning_content\":" + Esc(reasoning) + "},\"finish_reason\":" + Esc(finishReason) +
               "}],\"usage\":{\"prompt_tokens\":" + prompt + ",\"completion_tokens\":" + completion +
               ",\"total_tokens\":" + total + "}}";
    }

    private sealed class ScriptedUsageHandler : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Status, string Json)> _responses;
        public List<string> RequestBodies { get; } = new();

        public ScriptedUsageHandler(params (HttpStatusCode Status, string Json)[] responses)
        {
            _responses = new Queue<(HttpStatusCode, string)>(responses);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestBodies.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken));
            if (_responses.Count == 0) throw new InvalidOperationException("脚本化 usage 响应已用尽");
            var (status, json) = _responses.Dequeue();
            return new HttpResponseMessage(status)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        }
    }

    private sealed class UsageStubHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var json = "{\"choices\":[{\"message\":{\"content\":\"[\\\"你好\\\"]\"},\"finish_reason\":\"stop\"}]," +
                       "\"usage\":{\"prompt_tokens\":11,\"completion_tokens\":7,\"total_tokens\":18}}";
            var resp = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
            return Task.FromResult(resp);
        }
    }
}
