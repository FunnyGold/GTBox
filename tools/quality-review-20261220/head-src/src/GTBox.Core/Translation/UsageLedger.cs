using GTBox.Core.Models;

namespace GTBox.Core.Translation;

/// <summary>
/// P1-B：usage 总账统一入口。手动/队列/试翻/外部文件/本机翻译服务都只通过这里累加；
/// 本机服务与 UI 共用同一个 AppSettings 实例，累加与预算判断读同一组字段。
/// </summary>
public static class UsageLedger
{
    // 本机翻译服务的多个 HTTP 请求会并发累加，UI 线程也可能同时读取/保存。
    private static readonly object Gate = new();

    public static long CumulativeTokens(AppSettings settings, long extraRunTokens = 0)
        => settings.UsagePromptTokensTotal + settings.UsageCompletionTokensTotal + Math.Max(0, extraRunTokens);

    public static bool IsBudgetReached(long usedTokens, long budgetTokens)
        => budgetTokens > 0 && usedTokens >= budgetTokens;

    public static bool IsBudgetReached(AppSettings settings, long extraRunTokens = 0)
        => IsBudgetReached(CumulativeTokens(settings, extraRunTokens), settings.UsageBudgetTokens);

    /// <summary>把真实 usage 累加进设置总账；没有任何 token 时返回 false。total 缺失/为 0 时由 prompt+completion 兜底。</summary>
    public static bool Accumulate(AppSettings settings, long prompt, long completion, long total, int responses)
    {
        var p = Math.Max(0, prompt);
        var c = Math.Max(0, completion);
        var t = Math.Max(0, total);
        if (t <= 0) t = p + c;
        if (t <= 0) return false;
        lock (Gate)
        {
            settings.UsagePromptTokensTotal += p;
            settings.UsageCompletionTokensTotal += c;
            settings.UsageRequestsTotal += Math.Max(0, responses);
        }
        return true;
    }

    public static bool Accumulate(AppSettings settings, ProviderContext ctx)
        => ctx is not null && Accumulate(settings, ctx.AccumulatedPromptTokens, ctx.AccumulatedCompletionTokens,
            ctx.AccumulatedTotalTokens, ctx.UsageResponseCount);

    public static bool Accumulate(AppSettings settings, TranslationService service)
        => service.RunHasTokenUsage && Accumulate(settings, service.RunPromptTokens, service.RunCompletionTokens,
            service.RunTotalTokens, service.RunUsageResponses);

    /// <summary>把总账落盘；后台调用失败只写日志，绝不抛未处理异常。</summary>
    public static bool TryPersist(AppSettings settings, string action = "保存翻译 usage 总账")
    {
        try { SettingsStore.Save(settings); return true; }
        catch (Exception ex) { Log.Warn(action + " 失败：" + ex.Message); return false; }
    }
}
