using GTBox.Core;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>P1-6 / P2-3：翻译 token 用量与费用相关属性/辅助方法（从 MainViewModel.cs 迁出）。</summary>
public sealed partial class MainViewModel
{
    /// <summary>P1-6：输入 token 单价（每 1M，按当前 provider）；0=不计费。</summary>
    public double PromptPricePerMillion
    {
        get => Settings.GetProvider(Settings.ProviderId).PromptPricePerMillion;
        set { Settings.GetProvider(Settings.ProviderId).PromptPricePerMillion = Math.Max(0, value); OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    public double CompletionPricePerMillion
    {
        get => Settings.GetProvider(Settings.ProviderId).CompletionPricePerMillion;
        set { Settings.GetProvider(Settings.ProviderId).CompletionPricePerMillion = Math.Max(0, value); OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    /// <summary>累计 token 预算提醒阈值（0=不提醒）。</summary>
    public long UsageBudgetTokens
    {
        get => Settings.UsageBudgetTokens;
        set { Settings.UsageBudgetTokens = Math.Max(0, value); OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    /// <summary>P1-6 预算硬上限：budget=0 不限制；累计已达到/超过预算时阻止继续翻译（请求前预检与运行中取消共用）。</summary>
    public static bool IsUsageBudgetReached(long usedTokens, long budgetTokens) =>
        budgetTokens > 0 && usedTokens >= budgetTokens;

    /// <summary>P1-6：把本轮 usage 累加进设置并返回“本轮 + 累计”摘要；接口未返回 usage 时返回空串。</summary>
    private string RecordTranslationUsage(TranslationService service, ProviderSettings ps)
    {
        if (!service.RunHasTokenUsage) return "";
        Settings.UsagePromptTokensTotal += service.RunPromptTokens;
        Settings.UsageCompletionTokensTotal += service.RunCompletionTokens;
        Settings.UsageRequestsTotal += service.RunUsageResponses;
        SaveSettingsDebounced();
        var one = service.BuildUsageSummary(ps);
        if (string.IsNullOrEmpty(one)) return "";
        var cumulative = Settings.UsagePromptTokensTotal + Settings.UsageCompletionTokensTotal;
        var summary = one + $" · 累计 {cumulative:N0} tokens（{Settings.UsageRequestsTotal} 次带 usage）";
        summary += TranslationService.FormatBudgetWarning(cumulative, Settings.UsageBudgetTokens);
        return summary;
    }
}
