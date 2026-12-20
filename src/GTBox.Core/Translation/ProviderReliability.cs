using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace GTBox.Core.Translation;

/// <summary>H4：被回退链跳过的候选（未配置/停用/缺 Key/可能计费但未授权），供 UI 与连通性自检展示。</summary>
public sealed record ProviderSkipInfo(string ProviderId, string Reason);

/// <summary>H4：本次翻译实际使用的引擎计划（主引擎 + 按顺序可用备用引擎 + 被跳过的候选）。</summary>
public sealed class ProviderPlan
{
    public required ProviderSettings Primary { get; init; }
    public List<ProviderSettings> Fallbacks { get; init; } = new();
    public List<ProviderSkipInfo> Skipped { get; init; } = new();
    public int Count => 1 + Fallbacks.Count;
}

public enum ProviderFailureKind
{
    Unknown,
    Transient,
    Timeout,
    Network,
    RateLimit,
    ServerError,
    InvalidResponse,
    ThinkingOnly,
    Truncated,
    Auth,
    Quota,
    BadRequest,
    Config,
}

/// <summary>
/// H4：回退链配置解析、错误分类与连通性自检的纯后端入口。
/// 约定：
///  - 默认（FallbackProviderIds 为空或全是不可用项）= 旧行为，只尝试主引擎；
///  - 重试/回退只针对超时、网络、408/429/5xx、无效响应（空正文/只思考/重复/条数不匹配）；
///  - 401/403/402/456/额度耗尽、400/404 等请求或配置错误不回退、不重试；
///  - 用户取消（ct 已取消）与预算熔断永不触发回退；
///  - 可能计费的引擎（openai/deepl 或配置了单价）默认不进回退链，必须显式打开 FallbackAllowPaidProviders。
/// </summary>
public static class ProviderFallback
{
    public static bool IsPotentiallyPaid(string id, ProviderSettings ps)
        => string.Equals(id, TranslationProviders.OpenAi, StringComparison.OrdinalIgnoreCase)
           || string.Equals(id, TranslationProviders.DeepL, StringComparison.OrdinalIgnoreCase)
           || ps.PromptPricePerMillion > 0
           || ps.CompletionPricePerMillion > 0;

    /// <summary>HTTP 状态码 → TranslationException.FailureKind；用于各 provider 抛出可分类的结构化错误。</summary>
    public static string StatusFailureKind(int code) => code switch
    {
        401 or 403 => "auth",
        402 or 456 => "quota",
        408 => "timeout",
        429 => "rate_limit",
        >= 500 => "server_error",
        _ => "bad_request",
    };

    /// <summary>按当前 AppSettings 生成回退计划；不修改 settings 的 Providers 列表（主引擎缺失时沿用 GetProvider 的既有补建语义）。</summary>
    public static ProviderPlan BuildPlan(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var primary = settings.GetProvider(settings.ProviderId);
        var fallbacks = new List<ProviderSettings>();
        var skipped = new List<ProviderSkipInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { settings.ProviderId ?? "" };
        var ids = settings.FallbackProviderIds ?? new List<string>();
        foreach (var raw in ids)
        {
            var id = (raw ?? "").Trim();
            if (id.Length == 0) continue;
            if (!seen.Add(id)) { skipped.Add(new ProviderSkipInfo(id, "重复配置，已忽略")); continue; }
            (string Id, string Name, string Description, bool NeedsKey) catalog = default;
            var found = false;
            foreach (var c in TranslationProviders.Catalog)
            {
                if (!c.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) continue;
                catalog = c; found = true; break;
            }
            if (!found) { skipped.Add(new ProviderSkipInfo(id, "未知的引擎 Id")); continue; }
            id = catalog.Id;
            var ps = settings.Providers?.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            if (ps is null) { skipped.Add(new ProviderSkipInfo(id, "尚未在 Providers 中配置")); continue; }
            if (string.Equals(id, primary.Id, StringComparison.OrdinalIgnoreCase))
            {
                skipped.Add(new ProviderSkipInfo(id, "与主引擎相同，已忽略")); continue;
            }
            if (!ps.Enabled) { skipped.Add(new ProviderSkipInfo(id, "该引擎已停用")); continue; }
            if (catalog.NeedsKey && string.IsNullOrWhiteSpace(ps.ApiKey)) { skipped.Add(new ProviderSkipInfo(id, "未填写 API Key")); continue; }
            if (IsPotentiallyPaid(id, ps) && !settings.FallbackAllowPaidProviders)
            {
                skipped.Add(new ProviderSkipInfo(id, "可能产生额外费用，未开启「允许回退到付费/计价引擎」")); continue;
            }
            fallbacks.Add(ps);
        }
        return new ProviderPlan { Primary = primary, Fallbacks = fallbacks, Skipped = skipped };
    }

    /// <summary>给 UI/日志看的一行摘要（不含任何密钥）。</summary>
    public static string DescribePlan(ProviderPlan plan)
    {
        var sb = new StringBuilder();
        sb.Append("主引擎：").Append(TranslationProviders.NameOf(plan.Primary.Id)).Append('（').Append(plan.Primary.Id).Append('）');
        if (plan.Fallbacks.Count == 0)
            sb.Append("；未配置可用的备用引擎");
        else
            sb.Append("；备用链：").Append(string.Join(" → ", plan.Fallbacks.Select(p =>
                TranslationProviders.NameOf(p.Id) + "（" + p.Id + "）")));
        if (plan.Skipped.Count > 0)
            sb.Append("；已跳过：").Append(string.Join("；", plan.Skipped.Select(s => s.ProviderId + "（" + s.Reason + "）")));
        return sb.ToString();
    }

    /// <summary>失败分类：只读异常类型/结构化状态/少量旧版消息兼容，不依赖网络或状态。</summary>
    public static ProviderFailureKind Classify(Exception? ex, CancellationToken ct = default)
    {
        if (ex is null) return ProviderFailureKind.Unknown;
        if (ex is OperationCanceledException)
            return ct.IsCancellationRequested ? ProviderFailureKind.Unknown : ProviderFailureKind.Timeout;
        if (ex is TimeoutException) return ProviderFailureKind.Timeout;
        if (ex is TranslationException te)
        {
            if (te.HttpStatus is int code)
            {
                if (code == 401 || code == 403) return ProviderFailureKind.Auth;
                if (code == 402 || code == 456) return ProviderFailureKind.Quota;
                if (code == 408) return ProviderFailureKind.Timeout;
                if (code == 429) return ProviderFailureKind.RateLimit;
                if (code >= 500) return ProviderFailureKind.ServerError;
                if (code >= 400) return ProviderFailureKind.BadRequest;
            }
            switch ((te.FailureKind ?? "").ToLowerInvariant())
            {
                case "auth":
                case "unauthorized":
                case "forbidden":
                    return ProviderFailureKind.Auth;
                case "quota":
                case "insufficient_quota":
                case "balance":
                    return ProviderFailureKind.Quota;
                case "missing_key":
                case "config":
                    return ProviderFailureKind.Config;
                case "bad_request":
                case "not_found":
                case "model_not_found":
                    return ProviderFailureKind.BadRequest;
                case "rate_limit":
                    return ProviderFailureKind.RateLimit;
                case "server_error":
                    return ProviderFailureKind.ServerError;
                case "timeout":
                    return ProviderFailureKind.Timeout;
                case "network":
                    return ProviderFailureKind.Network;
                case "transient":
                    return ProviderFailureKind.Transient;
                case "thinking_only":
                    return ProviderFailureKind.ThinkingOnly;
                case "empty_content":
                case "repetition":
                case "invalid_response":
                case "count_mismatch":
                    return ProviderFailureKind.InvalidResponse;
                case "truncated":
                    return ProviderFailureKind.Truncated;
            }
            var m = te.Message ?? "";
            if (m.Contains("未填写", StringComparison.Ordinal) || m.Contains("未配置", StringComparison.Ordinal))
                return ProviderFailureKind.Config;
            if (m.Contains("额度已用尽", StringComparison.Ordinal)) return ProviderFailureKind.Quota;
            if (m.Contains("HTTP 401", StringComparison.Ordinal) || m.Contains("HTTP 403", StringComparison.Ordinal))
                return ProviderFailureKind.Auth;
            if (m.Contains("HTTP 402", StringComparison.Ordinal) || m.Contains("HTTP 456", StringComparison.Ordinal))
                return ProviderFailureKind.Quota;
            if (m.Contains("HTTP 429", StringComparison.Ordinal)) return ProviderFailureKind.RateLimit;
            if (m.Contains("HTTP 408", StringComparison.Ordinal)) return ProviderFailureKind.Timeout;
            if (m.Contains("HTTP 5", StringComparison.Ordinal)) return ProviderFailureKind.ServerError;
            if (m.Contains("HTTP 4", StringComparison.Ordinal)) return ProviderFailureKind.BadRequest;
            if (m.Contains("条数不匹配", StringComparison.Ordinal) || m.Contains("无法解析", StringComparison.Ordinal)
                || m.Contains("返回为空", StringComparison.Ordinal) || m.Contains("没有返回译文", StringComparison.Ordinal))
                return ProviderFailureKind.InvalidResponse;
            if (m.Contains("只输出了思考", StringComparison.Ordinal)) return ProviderFailureKind.ThinkingOnly;
            if (m.Contains("超时", StringComparison.Ordinal) || m.Contains("timed out", StringComparison.OrdinalIgnoreCase)
                || m.Contains("timeout", StringComparison.OrdinalIgnoreCase))
                return ProviderFailureKind.Timeout;
            if (te.InnerException is not null)
            {
                if (te.InnerException is JsonException) return ProviderFailureKind.InvalidResponse;
                if (te.InnerException is HttpRequestException || te.InnerException is IOException)
                    return ProviderFailureKind.Network;
                if (te.InnerException is OperationCanceledException || te.InnerException is TimeoutException)
                    return ct.IsCancellationRequested ? ProviderFailureKind.Unknown : ProviderFailureKind.Timeout;
            }
            return ProviderFailureKind.Unknown;
        }
        if (ex is HttpRequestException) return ProviderFailureKind.Network;
        if (ex is System.Net.Sockets.SocketException) return ProviderFailureKind.Network;
        if (ex is IOException) return ProviderFailureKind.Network;
        if (ex is JsonException) return ProviderFailureKind.InvalidResponse;
        return ProviderFailureKind.Unknown;
    }

    /// <summary>同一引擎内是否值得重试/二分（未知异常保持旧行为：仍重试，但不跨引擎回退）。</summary>
    public static bool IsRetryable(Exception? ex, CancellationToken ct = default)
    {
        if (ex is null || ct.IsCancellationRequested) return false;
        return Classify(ex, ct) switch
        {
            ProviderFailureKind.Auth or ProviderFailureKind.Quota or ProviderFailureKind.BadRequest or ProviderFailureKind.Config => false,
            _ => true,
        };
    }

    /// <summary>是否允许切换到下一个引擎。取消/预算取消/认证/余额/请求错误/未知异常一律不回退。</summary>
    public static bool CanFallback(Exception? ex, CancellationToken ct = default)
    {
        if (ex is null || ct.IsCancellationRequested) return false;
        return Classify(ex, ct) is ProviderFailureKind.Timeout or ProviderFailureKind.Network
            or ProviderFailureKind.RateLimit or ProviderFailureKind.ServerError
            or ProviderFailureKind.InvalidResponse or ProviderFailureKind.ThinkingOnly
            or ProviderFailureKind.Truncated or ProviderFailureKind.Transient;
    }

    public static string NoFallbackReason(Exception ex) => Classify(ex) switch
    {
        ProviderFailureKind.Auth => "认证失败（401/403），请检查 API Key 与权限",
        ProviderFailureKind.Quota => "额度或余额不足，请先处理账户额度",
        ProviderFailureKind.BadRequest => "请求或配置错误（4xx），请检查接口地址与模型名",
        ProviderFailureKind.Config => "配置缺失（如 API Key），不属于可回退错误",
        _ => "该错误类型不适合自动回退",
    };

    /// <summary>单行、限长的错误摘要（用于日志/进度/自检；不含请求头）。</summary>
    public static string Brief(Exception? ex, int max = 160)
    {
        if (ex is null) return "";
        var s = (ex.Message ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
        if (s.Length > max) s = s[..max] + "…";
        return s;
    }

    /// <summary>把任意多行文本压成单行并限长（日志/状态栏用）。</summary>
    public static string OneLine(string? text, int max = 200)
    {
        var s = (text ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
        while (s.Contains("  ", StringComparison.Ordinal)) s = s.Replace("  ", " ", StringComparison.Ordinal);
        if (s.Length > max) s = s[..max] + "…";
        return s;
    }

    /// <summary>把文本中可能意外出现的密钥替换为 ***；空密钥原样返回。</summary>
    public static string ScrubSecret(string? text, string? secret)
    {
        if (string.IsNullOrEmpty(text)) return "";
        if (string.IsNullOrWhiteSpace(secret)) return text!;
        return text.Replace(secret!, "***", StringComparison.Ordinal);
    }

    /// <summary>
    /// F-35：脱敏错误文本中可能出现的所有已配置候选密钥（<see cref="AppSettings.Providers"/> 中非空且长度 ≥8 的 ApiKey），
    /// 以及本次尝试的 <paramref name="currentSecret"/>（沿用 <see cref="ScrubSecret"/> 原语义：任意非空白密钥都替换）。
    /// 不依赖错误来自哪个候选，避免主候选的错误回显备用候选密钥而漏脱敏；较长密钥优先替换，避免短密钥先命中后留下长密钥残片。
    /// 空文本返回空串；无密钥配置时保持原文。
    /// </summary>
    public static string ScrubAllSecrets(AppSettings? settings, string? text, string? currentSecret = null)
    {
        var result = ScrubSecret(text, currentSecret);
        if (string.IsNullOrEmpty(result)) return result;
        var providers = settings?.Providers;
        if (providers is null || providers.Count == 0) return result;
        var secrets = new List<string>(providers.Count);
        foreach (var provider in providers)
        {
            var key = provider?.ApiKey;
            if (string.IsNullOrEmpty(key) || key.Length < 8 || string.IsNullOrWhiteSpace(key)) continue;
            if (!secrets.Contains(key, StringComparer.Ordinal)) secrets.Add(key);
        }
        if (secrets.Count == 0) return result;
        secrets.Sort((a, b) => b.Length.CompareTo(a.Length));
        foreach (var secret in secrets)
            result = result.Replace(secret, "***", StringComparison.Ordinal);
        return result;
    }

    /// <summary>F-35：先对完整消息脱敏、再压成单行并限长；避免先 <see cref="Brief"/> 截断造成密钥残片或跨截断边界漏脱敏。</summary>
    public static string BriefScrubbed(Exception? ex, AppSettings? settings, int max = 160, string? currentSecret = null)
    {
        if (ex is null) return "";
        var s = (ex.Message ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
        s = ScrubAllSecrets(settings, s, currentSecret);
        if (s.Length > max) s = s[..max] + "…";
        return s;
    }
}

public sealed class ProviderProbeResult
{
    public string ProviderId { get; init; } = "";
    public string ProviderName { get; init; } = "";
    public string Role { get; init; } = "";
    public int Order { get; init; }
    public bool Ok { get; init; }
    public bool Skipped { get; init; }
    public string SkipReason { get; init; } = "";
    public long ElapsedMs { get; init; }
    public string ErrorSummary { get; init; } = "";
    public string FailureKind { get; init; } = "";
    /// <summary>真实翻译时遇到该错误是否会触发回退（自检中用于提示）。</summary>
    public bool FallbackEligible { get; init; }
    public long PromptTokens { get; init; }
    public long CompletionTokens { get; init; }
    public long TotalTokens { get; init; }

    public string DisplayText
    {
        get
        {
            var name = $"{Role} {ProviderName}（{ProviderId}）".Trim();
            if (Skipped) return $"{name}：已跳过 — {SkipReason}";
            if (Ok)
                return $"{name}：可用，{ElapsedMs} ms" + (TotalTokens > 0 ? $"，本轮 {TotalTokens} tokens" : "");
            return $"{name}：不可用，{ElapsedMs} ms — {ErrorSummary}"
                   + (FallbackEligible ? "（真实翻译中会继续回退）" : "（真实翻译中不会回退）");
        }
    }
}

/// <summary>
/// H4：按当前配置检查主引擎 + 备用链连通性。每项最多发一个极小样例请求（会产生少量 token，计入 usage 总账并遵守预算），
/// 不打印/不保存任何 API Key；返回每项 ok/耗时/错误摘要/跳过原因。
/// 注意：主引擎缺 Key、停用的备用、未授权付费的备用都会以 Skipped/不可用结果返回，而不是抛异常。
/// </summary>
public static class ProviderHealthChecker
{
    /// <summary>
    /// 按当前配置检查主引擎 + 备用链连通性。
    /// F-06：每个探针（正常完成、失败、超时或被取消）拿到的 usage 都会立即计入总账并落盘，
    /// 不依赖本方法正常返回后由调用方保存；链在中途被取消或抛异常时已入账的 usage 不会丢。
    /// </summary>
    /// <param name="onUsageChanged">
    /// 可选：探针 usage 入账并落盘后回调（可能在本方法所在线程同步触发），供 UI 刷新统计/去抖保存。
    /// 不传也不影响落盘；回调抛异常只记日志，不会打断探测或掩盖取消/原始异常。
    /// </param>
    public static Task<List<ProviderProbeResult>> CheckChainAsync(
        AppSettings settings, HttpClient? http = null, CancellationToken ct = default,
        Action<AppSettings>? onUsageChanged = null)
        => CheckChainAsync(settings, http, ct, onUsageChanged, TranslationProviders.Create);

    /// <summary>F-06 隔离 harness 用：可注入探针 provider 工厂（例如模拟“已拿到 usage 后被取消”的探针）；生产调用走上面的公开重载。</summary>
    internal static async Task<List<ProviderProbeResult>> CheckChainAsync(
        AppSettings settings, HttpClient? http, CancellationToken ct, Action<AppSettings>? onUsageChanged,
        Func<string, ITranslationProvider> providerFactory)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(providerFactory);
        var plan = ProviderFallback.BuildPlan(settings);
        var ownsHttp = http is null;
        var timeoutSeconds = Math.Max(5, settings.TimeoutSeconds);
        var client = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(timeoutSeconds) };
        var results = new List<ProviderProbeResult>();
        var usageTracker = new ProbeUsageTracker(settings, onUsageChanged);
        try
        {
            results.Add(await ProbeAsync(plan.Primary, "主引擎", 0, settings, client, timeoutSeconds, ct, usageTracker, providerFactory));
            for (int i = 0; i < plan.Fallbacks.Count; i++)
                results.Add(await ProbeAsync(plan.Fallbacks[i], $"备用 {i + 1}", i + 1, settings, client, timeoutSeconds, ct, usageTracker, providerFactory));
            foreach (var sk in plan.Skipped)
            {
                results.Add(new ProviderProbeResult
                {
                    ProviderId = sk.ProviderId,
                    ProviderName = SafeNameOf(sk.ProviderId),
                    Role = "备用",
                    Skipped = true,
                    SkipReason = sk.Reason,
                });
            }
            return results;
        }
        finally
        {
            // F-06：正常返回、取消或中途异常的统一兜底：把已入账但尚未落盘的探针 usage 落盘并通知刷新（幂等）。
            usageTracker.Flush();
            if (ownsHttp) client.Dispose();
        }
    }

    private static string SafeNameOf(string id)
    {
        try { return TranslationProviders.NameOf(id); } catch { return id; }
    }

    private static async Task<ProviderProbeResult> ProbeAsync(
        ProviderSettings ps, string role, int order, AppSettings settings, HttpClient client, int timeoutSeconds, CancellationToken ct,
        ProbeUsageTracker usageTracker, Func<string, ITranslationProvider> providerFactory)
    {
        ct.ThrowIfCancellationRequested();
        var name = SafeNameOf(ps.Id);
        if (UsageLedger.IsBudgetReached(settings))
        {
            return new ProviderProbeResult
            {
                ProviderId = ps.Id, ProviderName = name, Role = role, Order = order, Skipped = true,
                SkipReason = $"累计 token 已达预算上限（{UsageLedger.CumulativeTokens(settings):N0} / {settings.UsageBudgetTokens:N0}），未发起探测请求",
            };
        }
        var provider = providerFactory(ps.Id) ?? TranslationProviders.Create(ps.Id);
        if (provider.RequiresApiKey && string.IsNullOrWhiteSpace(ps.ApiKey))
        {
            return new ProviderProbeResult
            {
                ProviderId = ps.Id, ProviderName = name, Role = role, Order = order,
                Ok = false, ErrorSummary = "未填写 API Key（设置 → 翻译引擎）", FailureKind = "config",
                FallbackEligible = false,
            };
        }
        var ctx = new ProviderContext
        {
            Settings = ps, Http = client, TimeoutSeconds = timeoutSeconds,
            GlossaryHint = "",
        };
        var src = string.Equals(settings.SourceLang, "auto", StringComparison.OrdinalIgnoreCase) ? "ja" : settings.SourceLang;
        var dst = settings.TargetLang;
        if (string.Equals(src, dst, StringComparison.OrdinalIgnoreCase)) dst = src.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "en" : "zh-CN";
        var sample = string.Equals(src, "ja", StringComparison.OrdinalIgnoreCase) ? "こんにちは、勇者よ。" : "Hello, hero.";
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linked.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        var sw = Stopwatch.StartNew();
        Exception? error = null;
        bool ok = false;
        IReadOnlyList<string>? translated = null;
        bool usageRecorded = false;
        try
        {
            translated = await provider.TranslateBatchAsync(new[] { sample }, src, dst, ctx, linked.Token);
            ok = translated is { Count: > 0 } && !string.IsNullOrWhiteSpace(translated[0]);
            if (!ok) error = new TranslationException("引擎返回空译文", "invalid_response");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // F-06：用户取消不再直接跳过记账：先由 finally 把本次探针已拿到的 usage 入账并落盘，再让取消继续向外传播。
            throw;
        }
        catch (Exception ex)
        {
            error = ex;
        }
        finally
        {
            // F-06：正常、失败、超时（linked 取消）与用户取消都走这里：每个探针的 usage 恰好入账一次，
            // 并在当下落盘，后续探针被取消/链中途异常时已入账的 usage 不会随退出丢失。
            sw.Stop();
            usageRecorded = usageTracker.Record(ctx);
            usageTracker.Flush();
        }
        long total = ctx.AccumulatedTotalTokens;
        if (error is not null)
        {
            var kind = ProviderFallback.Classify(error, ct).ToString();
            // F-35：错误可能回显其它候选的密钥；统一按全部已配置候选 + 当前候选脱敏，先脱敏再限长。
            var summary = ProviderFallback.BriefScrubbed(error, settings, 220, ps.ApiKey);
            Log.Warn($"连通性自检：{role}「{name}」不可用（{kind}，{sw.ElapsedMilliseconds} ms）：{ProviderFallback.BriefScrubbed(error, settings, 160, ps.ApiKey)}");
            return new ProviderProbeResult
            {
                ProviderId = ps.Id, ProviderName = name, Role = role, Order = order,
                Ok = false, ElapsedMs = sw.ElapsedMilliseconds, ErrorSummary = summary, FailureKind = kind,
                FallbackEligible = ProviderFallback.CanFallback(error, ct),
                PromptTokens = ctx.AccumulatedPromptTokens, CompletionTokens = ctx.AccumulatedCompletionTokens,
                TotalTokens = usageRecorded ? total : 0,
            };
        }
        return new ProviderProbeResult
        {
            ProviderId = ps.Id, ProviderName = name, Role = role, Order = order,
            Ok = true, ElapsedMs = sw.ElapsedMilliseconds,
            PromptTokens = ctx.AccumulatedPromptTokens, CompletionTokens = ctx.AccumulatedCompletionTokens,
            TotalTokens = usageRecorded ? total : 0,
        };
    }

    /// <summary>
    /// F-06：一次 CheckChainAsync 内探针 usage 的“入账一次 → 立刻落盘 → 通知宿主刷新”追踪器。
    /// 只在链内顺序调用；Flush 幂等，可安全地在每个探针的 finally 与链的 finally 重复调用。
    /// </summary>
    private sealed class ProbeUsageTracker
    {
        private readonly AppSettings _settings;
        private readonly Action<AppSettings>? _onUsageChanged;
        private int _pendingFlush;

        public ProbeUsageTracker(AppSettings settings, Action<AppSettings>? onUsageChanged)
        {
            _settings = settings;
            _onUsageChanged = onUsageChanged;
        }

        /// <summary>把一个探针上下文累计的 usage 记入总账；无 usage 时不入账。每个 ctx 只调用一次。</summary>
        public bool Record(ProviderContext ctx)
        {
            if (ctx is null) return false;
            if (ctx.AccumulatedTotalTokens <= 0 && ctx.UsageResponseCount <= 0) return false;
            bool recorded;
            try
            {
                recorded = UsageLedger.Accumulate(_settings, ctx);
            }
            catch (Exception ex)
            {
                Log.Warn("连通性自检：探针 usage 入账失败：" + ProviderFallback.ScrubAllSecrets(_settings, ex.Message));
                return false;
            }
            if (recorded) Interlocked.Exchange(ref _pendingFlush, 1);
            return recorded;
        }

        /// <summary>把尚未落盘的探针 usage 立即落盘并通知宿主刷新统计；重复调用无副作用，自身绝不抛异常。</summary>
        public void Flush()
        {
            if (Interlocked.CompareExchange(ref _pendingFlush, 0, 1) != 1) return;
            // 先落盘（TryPersist 内部只记日志、不抛异常）；失败则保留待落盘标记，链退出时再重试一次。
            if (!UsageLedger.TryPersist(_settings, "连通性自检保存探针 usage 总账"))
                Interlocked.Exchange(ref _pendingFlush, 1);
            if (_onUsageChanged is null) return;
            try { _onUsageChanged(_settings); }
            catch (Exception ex)
            {
                Log.Warn("连通性自检：探针 usage 已入账，但刷新统计回调失败：" + ProviderFallback.ScrubAllSecrets(_settings, ex.Message));
            }
        }
    }
}
