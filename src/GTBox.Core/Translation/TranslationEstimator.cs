using System.Globalization;
using System.Text;
using GTBox.Core.Assets;
using GTBox.Core.Models;

namespace GTBox.Core.Translation;

/// <summary>H5：一次开跑前预估的结果（只读快照）。</summary>
public sealed class TranslationEstimate
{
    public string ScopeLabel { get; init; } = "";
    public string ProviderName { get; init; } = "";
    public int PendingSegments { get; init; }
    public long PendingChars { get; init; }
    /// <summary>H5/F-14：按当前项目 GameId + 语言对只读预查，预计命中人工 TM 的条数（不增加 HitCount）。</summary>
    public int TmHits { get; init; }
    /// <summary>H5/F-14：按当前引擎/术语/控制码签名只读预查，预计命中机翻缓存的条数。</summary>
    public int CacheHits { get; init; }
    /// <summary>H5/F-14：扣除 TM/缓存命中后，预计真正需要发送给引擎的条数与字符数。</summary>
    public int ProviderSegments { get; init; }
    public long ProviderChars { get; init; }
    /// <summary>按当前引擎批量/字符上限/上下文范围实际分块后的计划请求数（不含重试/回退）。</summary>
    public int PlannedRequests { get; init; }
    /// <summary>H5/F-15：最坏请求数 = PlannedRequests × (1 + clamp(RetryCount,0,10)) × (1 + 已启用备用引擎数)（不含二分重试）。</summary>
    public int WorstCaseRequests { get; init; }
    public long EstimatedPromptTokens { get; init; }
    public long EstimatedCompletionTokens { get; init; }
    public long EstimatedTotalTokens { get; init; }
    /// <summary>false = 主引擎未配置单价（或为 0），费用未知，不显示 0 元。</summary>
    public bool HasPrice { get; init; }
    /// <summary>null 表示费用未知；否则为按设置里单价的估算值（货币与设置中填写的单价一致）。</summary>
    public double? EstimatedCost { get; init; }
    public string CostText { get; init; } = "";
    /// <summary>tokens 依据：history（历史 usage 均值）或 default（保守默认）。</summary>
    public string TokenBasis { get; init; } = "default";
    public string TokenBasisText { get; init; } = "";
    /// <summary>粗估耗时（秒）；0 表示无待译条目。</summary>
    public double EstimatedSeconds { get; init; }
    public string DurationText { get; init; } = "";
    /// <summary>预算状态：off / ok / tight（预计会超预算）/ reached（已超预算，开跑会被阻止）。</summary>
    public string BudgetState { get; init; } = "off";
    public bool BudgetReached { get; init; }
    public bool BudgetWouldExceed { get; init; }
    public string BudgetText { get; init; } = "";
    /// <summary>可直接放进确认弹窗/状态栏的一行文本。</summary>
    public string SummaryText { get; init; } = "";
    /// <summary>多行明细（含假设与不确定性），用于确认弹窗或提示。</summary>
    public string DetailText { get; init; } = "";
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();
}

/// <summary>
/// H5：开跑前费用/时长预估器（纯本地静态计算：不调用模型、不访问网络、不产生费用、不修改项目/设置/用量账本）。
/// 口径：
///  - 请求数：用 TranslationService 的真实分块规则（批量上限、每请求字符上限、上下文范围）算出计划请求数；
///  - tokens：若 UsageLedger 有带 usage 的历史（UsageRequestsTotal &gt; 0 且有输入/输出 token），按“历史每次请求平均 tokens × 计划请求数”；
///    否则用保守默认（输入 ≈ 1.2 tokens/源字符 + 320/请求；输出 ≈ 1.25 tokens/源字符 + 24/请求）；
///  - 费用：按当前主引擎 PromptPricePerMillion / CompletionPricePerMillion 计算；两者都为 0 时返回未知（HasPrice=false / EstimatedCost=null），绝不假算 0 元；
///  - 耗时：粗估 = 计划请求数 ÷ min(并发 ÷ 单请求耗时, 限速) + 单请求耗时；单请求耗时优先取传入的实测均值，否则取保守默认（见 <see cref="DefaultLatencySeconds"/>）。
///  - TM/缓存：H5/F-14 用只读查询预测命中（TM 用 FindAll 不增加 HitCount；缓存用与 TranslationService 相同的 key 规则），只从计划请求/tokens/耗时中扣除预计不发请求的条目；
///  - 最坏请求：H5/F-15 = 计划请求 × (1 + clamp(RetryCount,0,10)) × (1 + 已启用备用引擎数)，不含二分重试；
/// 结果明确声明不确定性：最坏请求不含二分重试/限速等待，tokens 不含术语表与上下文提示的额外输入，不是报价。
/// </summary>
public static class TranslationEstimator
{
    // 保守默认口径（无历史 usage 时）。写在公开常量里便于 UI/证据核对。
    public const double DefaultPromptTokensPerChar = 1.2;
    public const double DefaultPromptOverheadPerRequest = 320;
    public const double DefaultCompletionTokensPerChar = 1.25;
    public const double DefaultCompletionOverheadPerRequest = 24;

    /// <summary>无历史请求耗时时的单请求默认假设（秒）。</summary>
    public static double DefaultLatencySeconds(string providerId)
    {
        switch ((providerId ?? "").ToLowerInvariant())
        {
            case "echo": return 0.05;
            case "mymemory": return 1.5;
            case "libretranslate": return 3.0;
            case "google": return 1.0;
            case "deepl": return 1.5;
            case "openai": return 8.0;
            default: return 8.0;
        }
    }

    /// <summary>当前主引擎的估算参数（纯读取）。</summary>
    public static int PlannedRequestCount(IReadOnlyList<Segment> targets, AppSettings settings)
    {
        if (targets.Count == 0) return 0;
        var provider = TranslationProviders.Create(settings.ProviderId);
        var ps = FindProviderReadOnly(settings);
        var perRequestCap = settings.BatchOverride > 0 ? settings.BatchOverride : provider.MaxBatchSize;
        var batchSize = Math.Max(1, Math.Min(perRequestCap, 20));
        var maxChars = ps.MaxCharsPerRequest > 0 ? ps.MaxCharsPerRequest : 2000;
        return TranslationService.PreviewChunks(targets, batchSize, maxChars, settings.ContextScope ?? "off").Count;
    }

    /// <summary>只读查当前主引擎设置：缺失时返回默认值对象，绝不向 settings.Providers 添加条目（保证预估零副作用）。</summary>
    private static ProviderSettings FindProviderReadOnly(AppSettings settings)
        => settings.Providers.FirstOrDefault(x => string.Equals(x.Id, settings.ProviderId, StringComparison.OrdinalIgnoreCase))
           ?? new ProviderSettings { Id = settings.ProviderId ?? "" };

    /// <summary>
    /// 纯同步预估。selector 为空 = 全部未排除条目；调用方负责传入“待翻译”筛选（例如 VM 的 IsPending）。
    /// avgRequestMs：可选的实测平均请求耗时（毫秒），仅用于耗时粗估；不传则用默认假设。
    /// </summary>
    public static TranslationEstimate Estimate(
        TranslationProject? project,
        AppSettings settings,
        Func<Segment, bool>? selector = null,
        string? contextScope = null,
        double? avgRequestMs = null,
        string? scopeLabel = null,
        TranslationCache? cache = null,
        GlossaryStore? glossary = null,
        TranslationMemoryStore? memoryStore = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var provider = TranslationProviders.Create(settings.ProviderId);
        var ps = FindProviderReadOnly(settings);
        var allPending = project is null
            ? new List<Segment>()
            : (selector is null ? project.Segments.Where(s => !s.Excluded).ToList() : project.Segments.Where(selector).ToList());
        var pending = allPending.Count;
        long pendingChars = allPending.Sum(s => (long)(s.Original ?? "").Length);

        // H5/F-14：只读预测 TM 精确命中与机翻缓存命中；预计命中的条目不调用 provider、不计 usage，全部从计划口径中扣除。
        var tmHits = 0;
        var cacheHits = 0;
        var targets = new List<Segment>(allPending.Count);
        foreach (var seg in allPending)
        {
            if (memoryStore is not null && memoryStore.Enabled && IsTmHit(memoryStore, project, seg.Original))
            {
                tmHits++;
                continue;
            }
            if (cache is not null && settings.CacheEnabled && IsCacheHit(cache, glossary, settings, project, seg))
            {
                cacheHits++;
                continue;
            }
            targets.Add(seg);
        }
        var needsProvider = targets.Count;
        long chars = targets.Sum(s => (long)(s.Original ?? "").Length);

        // 分块：临时按传入 scope 计算，不写回 settings。
        int plannedRequests;
        if (needsProvider == 0)
        {
            plannedRequests = 0;
        }
        else
        {
            var perRequestCap = settings.BatchOverride > 0 ? settings.BatchOverride : provider.MaxBatchSize;
            var batchSize = Math.Max(1, Math.Min(perRequestCap, 20));
            var maxChars = ps.MaxCharsPerRequest > 0 ? ps.MaxCharsPerRequest : 2000;
            var scope = string.IsNullOrWhiteSpace(contextScope) ? (settings.ContextScope ?? "off") : contextScope!;
            plannedRequests = TranslationService.PreviewChunks(targets, batchSize, maxChars, scope).Count;
        }
        // H5/F-15：重试与回退链在真实请求路径上会叠加放大；只读计算已启用的备用引擎数（绝不调用 GetProvider 补条目）。
        var retryCount = Math.Clamp(settings.RetryCount, 0, 10);
        var fallbackCount = CountEnabledFallbacksReadOnly(settings);
        var retryOnlyUpper = plannedRequests == 0 ? 0L : (long)plannedRequests * (1 + retryCount);
        var worstCaseRequests = plannedRequests == 0
            ? 0
            : (int)Math.Min(int.MaxValue, retryOnlyUpper * (1 + (long)fallbackCount));

        // tokens：历史均值优先，无历史用保守默认。
        var histRequests = Math.Max(0, settings.UsageRequestsTotal);
        var histPrompt = Math.Max(0, settings.UsagePromptTokensTotal);
        var histCompletion = Math.Max(0, settings.UsageCompletionTokensTotal);
        var usableHistory = histRequests > 0 && histPrompt + histCompletion > 0;
        long estPrompt, estCompletion;
        string tokenBasis, tokenBasisText;
        if (usableHistory)
        {
            var avgPrompt = Math.Max(1.0, (double)histPrompt / histRequests);
            var avgCompletion = Math.Max(1.0, (double)histCompletion / histRequests);
            estPrompt = plannedRequests == 0 ? 0 : (long)Math.Ceiling(avgPrompt * plannedRequests);
            estCompletion = plannedRequests == 0 ? 0 : (long)Math.Ceiling(avgCompletion * plannedRequests);
            tokenBasis = "history";
            tokenBasisText = FormattableString.Invariant(
                $"按历史 usage 均值（{histRequests:N0} 次带 usage 请求：输入均值 {avgPrompt:0.#} / 输出均值 {avgCompletion:0.#} tokens/请求）");
        }
        else
        {
            estPrompt = needsProvider == 0 ? 0 : (long)Math.Ceiling(chars * DefaultPromptTokensPerChar + plannedRequests * DefaultPromptOverheadPerRequest);
            estCompletion = needsProvider == 0 ? 0 : (long)Math.Ceiling(chars * DefaultCompletionTokensPerChar + plannedRequests * DefaultCompletionOverheadPerRequest);
            tokenBasis = "default";
            tokenBasisText = FormattableString.Invariant(
                $"无历史 usage，按保守默认（输入≈{DefaultPromptTokensPerChar:0.0} tokens/源字符+{DefaultPromptOverheadPerRequest:0} tokens/请求；输出≈{DefaultCompletionTokensPerChar:0.00} tokens/源字符+{DefaultCompletionOverheadPerRequest:0} tokens/请求）");
        }
        var estTotal = estPrompt + estCompletion;

        // 费用。
        var promptPrice = ps.PromptPricePerMillion;
        var completionPrice = ps.CompletionPricePerMillion;
        var hasPrice = promptPrice > 0 || completionPrice > 0;
        double? estCost = hasPrice ? (estPrompt * Math.Max(0, promptPrice) + estCompletion * Math.Max(0, completionPrice)) / 1_000_000.0 : null;
        var partialPrice = hasPrice && (promptPrice <= 0 || completionPrice <= 0);
        var costText = !hasPrice
            ? $"费用未知（主引擎「{provider.Name}」未配置 token 单价，无法估算）"
            : FormattableString.Invariant($"估算费用 约 {estCost:0.####}（输入 {promptPrice:0.###}/百万、输出 {completionPrice:0.###}/百万 tokens，货币同设置）")
              + (partialPrice ? "；仅配置了单侧单价，估算偏低" : "");

        // 耗时粗估。
        var concurrency = Math.Max(1, settings.Concurrency);
        var latency = avgRequestMs is > 0 ? Math.Max(0.001, avgRequestMs.Value / 1000.0) : DefaultLatencySeconds(provider.Id);
        var latencySource = avgRequestMs is > 0 ? "上次实测均值" : "默认假设";
        var rps = ps.RequestsPerSecond;
        double throughput = concurrency / latency;
        if (rps > 0) throughput = Math.Min(throughput, rps);
        if (throughput < 0.0001) throughput = 0.0001;
        var estSeconds = plannedRequests == 0 ? 0 : plannedRequests / throughput + latency;
        var durationText = plannedRequests == 0
            ? "无需请求"
            : FormattableString.Invariant(
                $"粗估耗时 约 {FormatDuration(estSeconds)}（{latencySource}单请求 {latency:0.##}s、并发 {concurrency}、限速 {(rps > 0 ? rps.ToString("0.##", CultureInfo.InvariantCulture) + " 请求/秒" : "不限")}）");

        // 预算（与 H4 的 UsageLedger 口径一致，只读）。
        var cumulative = settings.UsagePromptTokensTotal + settings.UsageCompletionTokensTotal;
        var budget = settings.UsageBudgetTokens;
        var budgetReached = budget > 0 && cumulative >= budget;
        var budgetWouldExceed = budget > 0 && cumulative + estTotal > budget;
        string budgetState, budgetText;
        if (budget <= 0)
        {
            budgetState = "off";
            budgetText = "未设置 token 预算上限";
        }
        else if (budgetReached)
        {
            budgetState = "reached";
            budgetText = $"累计 token 已达预算上限（{cumulative:N0} / {budget:N0}）：现在开跑会被阻止，需先提高预算或清零累计";
        }
        else if (budgetWouldExceed)
        {
            budgetState = "tight";
            budgetText = $"预算 {budget:N0}，累计 {cumulative:N0}，预计本轮后约 {cumulative + estTotal:N0} tokens，将超过预算（运行中达到上限即熔断停止）";
        }
        else
        {
            budgetState = "ok";
            budgetText = $"预算 {budget:N0}，累计 {cumulative:N0}，预计本轮后约 {cumulative + estTotal:N0} tokens（未超预算）";
        }

        var label = string.IsNullOrWhiteSpace(scopeLabel) ? "全部未翻译" : scopeLabel!;
        var tmDisabledNote = memoryStore is null
            ? "未提供 TM 库，TM 命中按 0 条计。"
            : (!memoryStore.Enabled ? "TM 已关闭，TM 命中按 0 条计。" : "");
        var cacheDisabledNote = !settings.CacheEnabled
            ? "机翻缓存未启用，缓存命中按 0 条计。"
            : (settings.UseGlossary && glossary is null ? "未提供术语表，无法精确复现缓存签名，缓存命中按 0 条计（保守高估）。" : "");
        var tmCacheNote =
            $"TM/缓存：已扣 TM/缓存命中——按当前项目（GameId「{project?.GameId ?? ""}」、语言 {project?.SourceLang ?? ""}→{project?.TargetLang ?? ""}）只读预查，" +
            $"预计 TM 命中 {tmHits:N0} 条、机翻缓存命中 {cacheHits:N0} 条（从计划请求/tokens/耗时中扣除；命中不发请求、不计 usage/费用；" +
            $"只读查询不增加 TM 命中次数、不修改缓存/项目/设置）。{tmDisabledNote}{cacheDisabledNote}";
        var notes = new List<string>
        {
            "预估为只读本地计算：不调用模型、不产生费用、不修改项目/设置/用量账本。",
            tokenBasis == "history"
                ? $"tokens 依据：{tokenBasisText}；换模型、换批量/上下文范围或术语表后可能有偏差。"
                : $"tokens 依据：{tokenBasisText}；仅供量级参考，长文本/思考模型/术语表会明显增加实际用量。",
            $"请求数：按当前引擎「{provider.Name}」批量与字符上限、上下文范围「{settings.ContextScope ?? "off"}」对扣除命中后的条目真实分块 = {plannedRequests} 个计划请求；" +
            $"按重试 {retryCount} 次（单引擎）上界约 {retryOnlyUpper} 个；再计入 {fallbackCount} 个已启用备用引擎，最坏约 {worstCaseRequests} 个" +
            $"（重试×回退链上界；不含条数不匹配时的二分重试/限速等待；回退仅在主引擎失败/限流等可回退错误时发生）。",
            tmCacheNote,
            $"耗时：{durationText}；不含重试/回退/排队等待，实际取决于网络与模型速度。",
            partialPrice ? "费用：只配置了输入或输出一侧单价，估算只含已配置的一侧，实际费用可能更高。" : (hasPrice ? "费用：按设置中当前主引擎的每百万 tokens 单价计算，并已按只读预查扣除 TM/缓存命中条目；未包含任何缓存/折扣/汇率换算。" : "费用：未配置主引擎单价，费用未知（不显示为 0 元）。"),
            budgetText
        };
        if (usableHistory && histRequests > 0)
            notes.Add($"历史 usage 均值来自全局累计账本（{histRequests:N0} 次带 usage 请求），可能混合了其它模型/批量大小；不是对未来每次请求的保证。");
        if (usableHistory)
            notes.Add($"费用为估算值，不是报价；实际以服务商账单为准。");

        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"【{label}】待译约 {pending:N0} 条 / {pendingChars:N0} 字符");
        if (tmHits > 0 || cacheHits > 0)
            sb.Append(CultureInfo.InvariantCulture, $"（已扣 TM/缓存命中：TM {tmHits:N0} 条、缓存 {cacheHits:N0} 条；实际需引擎 {needsProvider:N0} 条 / {chars:N0} 字符）");
        sb.Append(CultureInfo.InvariantCulture, $" · 计划请求 {plannedRequests:N0} 个 · 预计 {estTotal:N0} tokens（输入约 {estPrompt:N0} / 输出约 {estCompletion:N0}）");
        sb.Append(" · ").Append(hasPrice ? $"估算费用 约 {estCost:0.####}" + (partialPrice ? "（仅单侧单价）" : "") : "费用未知（未配置单价）");
        sb.Append(CultureInfo.InvariantCulture, $" · 粗估耗时 约 {FormatDuration(estSeconds)}");
        sb.Append(tokenBasis == "history" ? " · 依据：历史 usage 均值" : " · 依据：保守默认");
        sb.Append("（估算值，非报价）");
        if (budgetReached) sb.Append(" · ⚠ 已达 token 预算上限");
        else if (budgetWouldExceed) sb.Append(" · ⚠ 预计超过 token 预算");
        var summary = sb.ToString();

        var detail = new StringBuilder(summary);
        detail.Append('\n').Append("范围：").Append(label).Append("；主引擎：").Append(provider.Name).Append(" / ").Append(string.IsNullOrWhiteSpace(ps.Model) ? "默认模型" : ps.Model);
        detail.Append('\n').Append(budgetText);
        foreach (var n in notes) detail.Append('\n').Append("· ").Append(n);

        return new TranslationEstimate
        {
            ScopeLabel = label,
            ProviderName = provider.Name,
            PendingSegments = pending,
            PendingChars = pendingChars,
            TmHits = tmHits,
            CacheHits = cacheHits,
            ProviderSegments = needsProvider,
            ProviderChars = chars,
            PlannedRequests = plannedRequests,
            WorstCaseRequests = worstCaseRequests,
            EstimatedPromptTokens = estPrompt,
            EstimatedCompletionTokens = estCompletion,
            EstimatedTotalTokens = estTotal,
            HasPrice = hasPrice,
            EstimatedCost = estCost,
            CostText = costText,
            TokenBasis = tokenBasis,
            TokenBasisText = tokenBasisText,
            EstimatedSeconds = estSeconds,
            DurationText = durationText,
            BudgetState = budgetState,
            BudgetReached = budgetReached,
            BudgetWouldExceed = budgetWouldExceed,
            BudgetText = budgetText,
            SummaryText = summary,
            DetailText = detail.ToString(),
            Notes = notes
        };
    }

    /// <summary>H5/F-14：只读 TM 命中判断。使用 FindAll（不增加 HitCount、不写盘），语义与 TryLookup 一致（本项目优先、全局兜底）。</summary>
    private static bool IsTmHit(TranslationMemoryStore store, TranslationProject? project, string? original)
    {
        if (project is null || string.IsNullOrEmpty(original)) return false;
        List<TranslationMemoryEntry> hits;
        try { hits = store.FindAll(project.GameId, project.SourceLang, project.TargetLang, original); }
        catch { return false; }
        foreach (var e in hits)
        {
            if (e is null || string.IsNullOrWhiteSpace(e.Translated)) continue;
            if (!string.Equals(e.Original, original, StringComparison.Ordinal)) continue;
            if (!string.Equals((e.SourceLang ?? "").Trim(), (project.SourceLang ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.Equals((e.TargetLang ?? "").Trim(), (project.TargetLang ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) continue;
            var scope = (e.GameId ?? "").Trim();
            if (scope.Length > 0 && !string.Equals(scope, (project.GameId ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) continue;
            return true;
        }
        return false;
    }

    /// <summary>
    /// H5/F-14：按 TranslationService 的真实缓存 key 规则只读预测命中：
    /// 控制码保护 → 术语保护（countHits:false，不增术语命中统计）→ 签名 → TranslationCache.Key → TryGet（只读）。
    /// </summary>
    private static bool IsCacheHit(TranslationCache cache, GlossaryStore? glossary, AppSettings settings,
        TranslationProject? project, Segment seg)
    {
        if (project is null) return false;
        if (settings.UseGlossary && glossary is null) return false; // 无术语表时无法精确复现签名：保守不扣。
        var original = seg.Original ?? "";
        var (step1, controlMap) = settings.ProtectControlCodes
            ? ControlCodeGuard.Protect(original)
            : (original, new Dictionary<string, string>());
        var (protectedText, map) = settings.UseGlossary && glossary is not null
            ? glossary.Protect(step1, project.GameId, countHits: false)
            : (step1, new Dictionary<string, string>());
        var signatureMap = new Dictionary<string, string>(map);
        foreach (var kv in controlMap) signatureMap.TryAdd(kv.Key, kv.Value);
        var variant = settings.UseGlossary || settings.ProtectControlCodes
            ? GlossaryStore.Signature(protectedText, signatureMap)
            : "none";
        var key = TranslationCache.Key(settings.ProviderId, project.SourceLang, project.TargetLang, variant, original);
        try { return cache.TryGet(key, out var hit) && !string.IsNullOrWhiteSpace(hit); }
        catch { return false; }
    }

    /// <summary>H5/F-15：只读统计当前设置下会被 ProviderFallback.BuildPlan 纳入的备用引擎数（不补建 Providers 条目、不改设置）。</summary>
    private static int CountEnabledFallbacksReadOnly(AppSettings settings)
    {
        var ids = settings.FallbackProviderIds;
        if (ids is null || ids.Count == 0) return 0;
        var primaryId = settings.ProviderId ?? "";
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { primaryId };
        var count = 0;
        foreach (var raw in ids)
        {
            var id = (raw ?? "").Trim();
            if (id.Length == 0) continue;
            if (!seen.Add(id)) continue;
            string catalogId = "";
            var needsKey = false;
            var found = false;
            foreach (var c in TranslationProviders.Catalog)
            {
                if (!c.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) continue;
                catalogId = c.Id;
                needsKey = c.NeedsKey;
                found = true;
                break;
            }
            if (!found) continue;
            id = catalogId;
            var ps = settings.Providers?.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            if (ps is null) continue;
            if (string.Equals(id, primaryId, StringComparison.OrdinalIgnoreCase)) continue;
            if (!ps.Enabled) continue;
            if (needsKey && string.IsNullOrWhiteSpace(ps.ApiKey)) continue;
            if (ProviderFallback.IsPotentiallyPaid(id, ps) && !settings.FallbackAllowPaidProviders) continue;
            count++;
        }
        return count;
    }

    public static string FormatDuration(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0) return "0 秒";
        if (seconds < 1) return "不到 1 秒";
        if (seconds < 60) return FormattableString.Invariant($"{seconds:0} 秒");
        if (seconds < 3600)
        {
            var m = (int)(seconds / 60);
            var s = (int)Math.Round(seconds - m * 60);
            if (s >= 60) { m++; s = 0; }
            return s == 0 ? $"{m} 分钟" : $"{m} 分 {s} 秒";
        }
        var h = (int)(seconds / 3600);
        var mins = (int)Math.Round((seconds - h * 3600) / 60);
        if (mins >= 60) { h++; mins = 0; }
        return mins == 0 ? $"{h} 小时" : $"{h} 小时 {mins} 分";
    }
}
