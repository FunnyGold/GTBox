using GTBox.Core;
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
