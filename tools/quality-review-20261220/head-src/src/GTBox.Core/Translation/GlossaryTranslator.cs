using GTBox.Core.Models;

namespace GTBox.Core.Translation;

/// <summary>
/// 让术语表自己走翻译引擎：把 Source 批量发给引擎，填 Target。
/// 和正文翻译共用同一个 provider（并发/超时/重试都一样），不消耗正文缓存。
/// H4：可选接入 AppSettings 总账（预算预检/逐批熔断/真实 usage 累加）与自动回退链；不传 billing 时保持旧行为。
/// </summary>
public static class GlossaryTranslator
{
    public sealed class Result
    {
        public int Translated { get; set; }
        public int Skipped { get; set; }
        /// <summary>模型输出不合格（太长/像整句/含换行）而丢弃的条数。</summary>
        public int Rejected { get; set; }
        public int Failed { get; set; }
        /// <summary>因达到预算上限而尚未尝试的条数（不调用引擎、不算失败）。</summary>
        public int Deferred { get; set; }
        public List<string> Errors { get; } = new();
        /// <summary>H4：因累计 token 达到预算上限而停止（预检拦截或运行中熔断；未调用的批次未发出请求）。</summary>
        public bool BudgetStopped { get; set; }
        /// <summary>H4：是否有批次由非主引擎成功完成（发生过回退）。</summary>
        public bool FallbackUsed { get; set; }
        /// <summary>H4：实际成功产出术语译文的引擎 Id（按首次使用顺序，失败尝试不计入）。</summary>
        public List<string> UsedProviderIds { get; } = new();
        /// <summary>H4：本轮所有尝试（含失败但拿到 usage 的尝试）累计的真实 token。</summary>
        public long PromptTokens { get; set; }
        public long CompletionTokens { get; set; }
        public long TotalTokens { get; set; }
        public int UsageResponses { get; set; }
        public string Summary =>
            $"翻译术语 {Translated} 条" +
            (Skipped > 0 ? $"，跳过 {Skipped} 条（已有译文/已锁定）" : "") +
            (Rejected > 0 ? $"，丢弃 {Rejected} 条（输出不像术语）" : "") +
            (Failed > 0 ? $"，失败 {Failed} 条" : "") +
            (Deferred > 0 ? $"，因预算上限未处理 {Deferred} 条" : "");
    }

    /// <summary>预算拦截/熔断的用户可读提示（不含密钥）。</summary>
    public static string BudgetReachedMessage(AppSettings billing, bool midRun)
    {
        var used = UsageLedger.CumulativeTokens(billing);
        return midRun
            ? $"累计 token 已达到预算上限（{used:N0} / {billing.UsageBudgetTokens:N0}），已停止后续术语翻译批次；已产生的 usage 已记入累计。"
            : $"累计 token 已达到预算上限（{used:N0} / {billing.UsageBudgetTokens:N0}），已阻止术语翻译，未调用翻译引擎。";
    }

    /// <summary>术语译文的基本形态检查：不太长、不换行、不像一句解释。</summary>
    public static bool LooksLikeTerm(string source, string target)
    {
        if (string.IsNullOrWhiteSpace(target)) return false;
        if (target.Length > 40) return false;
        if (target.Any(c => char.IsControl(c))) return false;
        if (source.Length > 0 && target.Length > Math.Max(6, source.Length * 3)) return false;
        var suspicious = new[] { "译文：", "译文:", "意思是", "翻译：", "翻译:", "→", "->", "。", "！", "？" };
        return !suspicious.Any(s => target.EndsWith(s, StringComparison.Ordinal) && target.Length > 12);
    }

    /// <summary>
    /// H4 推荐入口：按 AppSettings 的当前配置（主引擎 + FallbackProviderIds 回退链）翻译术语，
    /// 并统一走 UsageLedger 预检/逐批熔断/真实 usage 入账（含失败尝试已返回的 usage）。
    /// 预算已达时不发任何请求；调用方负责把 settings 落盘。
    /// </summary>
    public static async Task<Result> TranslateAsync(
        IReadOnlyList<GlossaryEntry> entries,
        AppSettings settings,
        string sourceLang,
        string targetLang,
        bool overwrite,
        Action<int, int>? progress = null,
        CancellationToken ct = default,
        HttpClient? http = null)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(settings);
        var plan = ProviderFallback.BuildPlan(settings);
        var ownHttp = http is null;
        var client = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(Math.Max(10, settings.TimeoutSeconds)) };
        try
        {
            var provider = TranslationProviders.Create(settings.ProviderId);
            var ctx = new ProviderContext
            {
                Settings = plan.Primary, Http = client, TimeoutSeconds = settings.TimeoutSeconds
            };
            return await TranslateCoreAsync(entries, provider, ctx, plan.Fallbacks, settings,
                sourceLang, targetLang, overwrite, progress, ct);
        }
        finally
        {
            if (ownHttp) client.Dispose();
        }
    }

    /// <summary>
    /// 批量翻译术语。overwrite=false 时只补 Target 为空或等于 Source 的条目。
    /// 旧调用方（8 个位置参数）完全兼容；新增可选参数 billing/fallbackProviders 由 H4 使用。
    /// </summary>
    public static Task<Result> TranslateAsync(
        IReadOnlyList<GlossaryEntry> entries,
        ITranslationProvider provider,
        ProviderContext ctx,
        string sourceLang,
        string targetLang,
        bool overwrite,
        Action<int, int>? progress = null,
        CancellationToken ct = default,
        AppSettings? billing = null,
        IReadOnlyList<ProviderSettings>? fallbackProviders = null)
        => TranslateCoreAsync(entries, provider, ctx, fallbackProviders ?? Array.Empty<ProviderSettings>(), billing,
            sourceLang, targetLang, overwrite, progress, ct);

    private static async Task<Result> TranslateCoreAsync(
        IReadOnlyList<GlossaryEntry> entries,
        ITranslationProvider provider,
        ProviderContext ctx,
        IReadOnlyList<ProviderSettings> fallbackProviders,
        AppSettings? billing,
        string sourceLang,
        string targetLang,
        bool overwrite,
        Action<int, int>? progress,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var result = new Result();
        var todo = entries
            .Where(e => e.Enabled && !string.IsNullOrWhiteSpace(e.Source))
            .Where(e => !e.Locked)                                   // 已校对锁定的条目永不被模型覆盖
            .Where(e => overwrite || string.IsNullOrWhiteSpace(e.Target) || e.Target == e.Source)
            .ToList();
        result.Skipped = entries.Count(e => e.Enabled && !string.IsNullOrWhiteSpace(e.Source)) - todo.Count;
        if (todo.Count == 0) return result;

        // H4：预算预检——超预算绝不调用 provider。
        if (billing is not null && UsageLedger.IsBudgetReached(billing))
        {
            result.BudgetStopped = true;
            result.Deferred = todo.Count;
            result.Errors.Add(BudgetReachedMessage(billing, midRun: false));
            return result;
        }

        var cands = new List<(ITranslationProvider Provider, ProviderSettings Settings)>();
        if (provider is not null && ctx is not null) cands.Add((provider, ctx.Settings));
        foreach (var fp in fallbackProviders)
        {
            if (fp is null || string.IsNullOrWhiteSpace(fp.Id)) continue;
            if (cands.Any(c => string.Equals(c.Settings.Id, fp.Id, StringComparison.OrdinalIgnoreCase))) continue;
            cands.Add((TranslationProviders.Create(fp.Id), fp));
        }
        if (cands.Count == 0 || ctx is null)
        {
            result.Failed = todo.Count;
            result.Errors.Add("没有可用的翻译引擎");
            return result;
        }

        // 术语批量大小取链上最小 MaxBatchSize：任一回退引擎都能直接接手整批，不拆碎/不混用风格。
        var batch = Math.Max(1, Math.Min(50, cands.Min(c => Math.Max(1, c.Provider.MaxBatchSize))));
        for (int i = 0; i < todo.Count; i += batch)
        {
            ct.ThrowIfCancellationRequested();
            if (billing is not null && UsageLedger.IsBudgetReached(billing))
            {
                result.BudgetStopped = true;
                result.Deferred = todo.Count - i;
                if (!result.Errors.Any(e => e.Contains("预算上限", StringComparison.Ordinal)))
                    result.Errors.Add(BudgetReachedMessage(billing, midRun: i > 0));
                break;
            }
            var slice = todo.Skip(i).Take(batch).ToList();
            var texts = slice.Select(e => e.Source).ToList();
            IReadOnlyList<string>? translated = null;
            var batchErrors = new List<string>();
            var budgetHitThisBatch = false;

            for (int ci = 0; ci < cands.Count; ci++)
            {
                var cand = cands[ci];
                // 每个候选独立上下文，避免不同 provider 的用量混在一起；真实 usage 通过 child 回写并累加。
                var child = new ProviderContext
                {
                    Settings = cand.Settings, Http = ctx.Http, TimeoutSeconds = ctx.TimeoutSeconds,
                    GlossaryHint = ctx.GlossaryHint
                };
                Exception? error = null;
                try
                {
                    translated = await cand.Provider.TranslateBatchAsync(texts, sourceLang, targetLang, child, ct);
                    if (translated is null || translated.Count != slice.Count)
                    {
                        error = new TranslationException(
                            $"模型返回条数不匹配（期望 {slice.Count}，实际 {translated?.Count ?? 0}）", "count_mismatch");
                        translated = null;
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex) { error = ex; translated = null; }
                finally
                {
                    ctx.CopyAccumulatedFrom(child);
                    if (child.AccumulatedTotalTokens > 0 || child.UsageResponseCount > 0)
                    {
                        result.PromptTokens += child.AccumulatedPromptTokens;
                        result.CompletionTokens += child.AccumulatedCompletionTokens;
                        result.TotalTokens += child.AccumulatedTotalTokens > 0
                            ? child.AccumulatedTotalTokens
                            : child.AccumulatedPromptTokens + child.AccumulatedCompletionTokens;
                        result.UsageResponses += child.UsageResponseCount;
                        if (billing is not null)
                            UsageLedger.Accumulate(billing, child.AccumulatedPromptTokens, child.AccumulatedCompletionTokens,
                                child.AccumulatedTotalTokens, child.UsageResponseCount);
                    }
                    if (billing is not null && UsageLedger.IsBudgetReached(billing))
                    {
                        budgetHitThisBatch = true;
                        result.BudgetStopped = true;
                    }
                }

                if (translated is not null)
                {
                    var usedId = cand.Settings.Id;
                    if (!result.UsedProviderIds.Contains(usedId, StringComparer.OrdinalIgnoreCase))
                        result.UsedProviderIds.Add(usedId);
                    if (ci > 0) result.FallbackUsed = true;
                    break;
                }
                var err = error ?? new TranslationException("返回为空", "invalid_response");
                var role = ci == 0 ? $"主引擎「{cand.Provider.Name}」" : $"备用引擎「{cand.Provider.Name}」";
                batchErrors.Add($"{role}：{err.Message}");
                // 预算已熔断：绝不把同一批再发给备用引擎；该批按失败计，外层退出。
                if (budgetHitThisBatch) break;
                if (ci < cands.Count - 1 && !ProviderFallback.CanFallback(err, ct))
                {
                    batchErrors.Add($"（{ProviderFallback.NoFallbackReason(err)}，未尝试后续备用引擎）");
                    break;
                }
            }

            if (translated is not null)
            {
                for (int k = 0; k < slice.Count && k < translated.Count; k++)
                {
                    var text = (translated[k] ?? "").Trim();
                    if (string.IsNullOrWhiteSpace(text) || text == slice[k].Source) { result.Failed++; continue; }
                    // 护栏：术语译文不该是整句/带换行/带解释
                    if (!LooksLikeTerm(slice[k].Source, text)) { result.Rejected++; continue; }
                    slice[k].Target = text;
                    if (string.IsNullOrWhiteSpace(slice[k].Origin)) slice[k].Origin = "模型";
                    result.Translated++;
                }
            }
            else
            {
                result.Failed += slice.Count;
                if (batchErrors.Count > 0) result.Errors.Add(string.Join("\n", batchErrors));
            }
            progress?.Invoke(Math.Min(i + batch, todo.Count), todo.Count);
            if (result.BudgetStopped)
            {
                if (billing is not null && !result.Errors.Any(e => e.Contains("预算上限", StringComparison.Ordinal)))
                    result.Errors.Add(BudgetReachedMessage(billing, midRun: true));
                result.Deferred = Math.Max(0, todo.Count - Math.Min(i + batch, todo.Count));
                break;
            }
        }
        return result;
    }
}
