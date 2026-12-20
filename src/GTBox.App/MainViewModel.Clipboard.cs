using System.Diagnostics;
using GTBox.Core;
using GTBox.Core.Server;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>
/// H1-M1：剪贴板取词翻译的单次结果。空文本/纯空白返回 Ok=true、Text=""；取消、超长、预算熔断、
/// 服务商失败均返回 Ok=false 且 Error 为可直接展示的中文提示（方法本身不抛异常）。
/// </summary>
public sealed class ClipboardTranslateResult
{
    /// <summary>是否得到有效译文（空文本也算成功，Text 为空串）。</summary>
    public bool Ok { get; init; }
    /// <summary>译文（成功且非空输入时）；未成功时为空串。</summary>
    public string Text { get; init; } = "";
    /// <summary>中文错误提示；成功时为空串。</summary>
    public string Error { get; init; } = "";
    /// <summary>去掉首尾空白后的原文（空输入时为空串）；用于界面展示/复制原文。</summary>
    public string SourceText { get; init; } = "";
    /// <summary>译文是否来自共享翻译缓存（命中时不计费、不发 provider 请求）。</summary>
    public bool CacheHit { get; init; }
    /// <summary>是否因传入的 CancellationToken 取消（含等待并发闸门时取消）。</summary>
    public bool IsCanceled { get; init; }
    /// <summary>是否因累计 token 已达预算上限被拒绝（此时没有发出 provider 请求）。</summary>
    public bool IsBudgetBlocked { get; init; }
    /// <summary>本次请求真实使用的输入/输出/总 token；缓存命中、空输入、被拦截时均为 0。</summary>
    public long PromptTokens { get; init; }
    public long CompletionTokens { get; init; }
    public long TotalTokens { get; init; }
    /// <summary>F-07：本次请求所有尝试（含回退失败尝试）实际入账总账的 tokens；旧 TotalTokens 仍只描述最后一次尝试。</summary>
    public long BilledPromptTokens { get; init; }
    public long BilledCompletionTokens { get; init; }
    public long BilledTotalTokens { get; init; }
    public int BilledRequests { get; init; }
    /// <summary>本次请求尝试次数 / 其中回退次数 / 是否由备用引擎成功；用于状态行说明真实消耗与最终引擎。</summary>
    public int Attempts { get; init; }
    public int FallbackAttempts { get; init; }
    public bool FallbackUsed { get; init; }
    /// <summary>实际返回译文的引擎名（可能不是开始时快照的主引擎，尤其回退成功时）。</summary>
    public string ActualProviderName { get; init; } = "";
    /// <summary>整个调用耗时（毫秒，含校验/等闸门/请求）。</summary>
    public long ElapsedMs { get; init; }
    /// <summary>本次调用开始时快照的服务商显示名（如「OpenAI 兼容接口（推荐）」）。</summary>
    public string ProviderName { get; init; } = "";
}

/// <summary>
/// H1-M1：剪贴板取词翻译后端（只接收纯文本；剪贴板读取/热键/悬浮卡由 UI 层负责）。
/// 复用真实 <see cref="LocalTranslationServer.TranslateOneWithUsageAsync"/> 的控制码保护、术语表、
/// 翻译缓存、预算熔断与 usage 总账；不启动监听端口，不直接创建 provider，不触碰项目/游戏文件。
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>单次剪贴板翻译允许的最大字符数（按 Trim 后的原文计）；超过直接拒绝，不发任何请求。</summary>
    public const int ClipboardTranslateMaxChars = 100_000;

    private const string ClipboardUsageAction = "保存剪贴板翻译 usage";

    // 剪贴板翻译在后台线程执行；串行化后每一次的预算检查都能看到上一次已入账的 usage，
    // 相同文本并发时第二次可直接命中缓存，不会出现“同时穿透预算/重复计费”的窗口。
    private readonly SemaphoreSlim _clipboardTranslateGate = new(1, 1);

    /// <summary>
    /// H1-M1：翻译一段剪贴板文本。可在 UI 线程直接 await；进入后台前会先快照 SelectedGame?.Id、
    /// 源/目标语言与服务商名，工作线程不再读取这些 UI 属性。
    /// 预算与 usage 使用与界面共享的 Settings 实例：<see cref="LocalTranslationServer"/> 在发请求前检查
    /// <see cref="UsageLedger.IsBudgetReached(AppSettings)"/>，在 finally 里把本次真实 usage 累加一次；
    /// 这里只负责把总账回调落盘，不再调用 RecordTranslationUsage/Accumulate，避免重复入账。
    /// </summary>
    public async Task<ClipboardTranslateResult> TranslateClipboardTextAsync(string? text, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var sourceText = (text ?? "").Trim();

        // 轻量快照：以下都必须在调用线程（通常是 UI 线程）读取，避免后台线程碰 WPF 绑定属性。
        var providerName = TranslationProviders.NameOf(Settings.ProviderId);
        if (sourceText.Length == 0)
            return ClipboardOk("", "", false, providerName, sw, 0, 0, 0);
        if (sourceText.Length > ClipboardTranslateMaxChars)
            return ClipboardFail(
                $"文本过长（共 {sourceText.Length:N0} 字符，超过上限 {ClipboardTranslateMaxChars:N0} 字符），请分段后再试。",
                sourceText, providerName, sw, budgetBlocked: false);
        if (ct.IsCancellationRequested)
            return ClipboardCanceled(sourceText, providerName, sw);

        var gameId = SelectedGame?.Id;
        var from = Settings.SourceLang;
        var to = Settings.TargetLang;

        var entered = false;
        try
        {
            await _clipboardTranslateGate.WaitAsync(ct).ConfigureAwait(false);
            entered = true;

            // 整段翻译放到后台线程：provider 的 HTTP 与缓存/术语的 CPU 工作不阻塞 UI；
            // GlossaryStore/TranslationCache 内部均有锁（见各自 _gate），与界面保存/本机服务并发是既有设计。
            return await Task.Run(() => TranslateClipboardCoreAsync(sourceText, gameId, from, to, providerName, sw, ct))
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return ClipboardCanceled(sourceText, providerName, sw);
        }
        catch (Exception ex)
        {
            Log.Warn("剪贴板翻译失败：" + ex.Message);
            return ClipboardFail("内部错误：" + DescribeError(ex.Message), sourceText, providerName, sw, budgetBlocked: false);
        }
        finally
        {
            if (entered) _clipboardTranslateGate.Release();
        }
    }

    private async Task<ClipboardTranslateResult> TranslateClipboardCoreAsync(
        string sourceText, string? gameId, string from, string to, string providerName, Stopwatch sw, CancellationToken ct)
    {
        LocalTranslationServer.ServerTranslationResult r;
        try
        {
            // 不调用 Start()：这里只用单条翻译管线，不监听 LocalServerPort，也不依赖本机服务开关。
            var server = new LocalTranslationServer(0, Settings, Glossary, Cache, OnClipboardUsageChanged)
            {
                GameId = gameId
            };
            r = await server.TranslateOneWithUsageAsync(sourceText, from, to, ct).ConfigureAwait(false);
            if (r.Ok && string.IsNullOrWhiteSpace(r.Text))
            {
                return ClipboardFail("服务商没有返回可用译文，请稍后重试或更换模型。",
                    sourceText, providerName, sw, budgetBlocked: false);
            }
            if (r.Ok)
            {
                return ClipboardOk(r.Text, sourceText, server.CacheHits > 0, providerName, sw,
                    r.PromptTokens, r.CompletionTokens, r.TotalTokens,
                    r.BilledPromptTokens, r.BilledCompletionTokens, r.BilledTotalTokens, r.BilledRequests,
                    r.Attempts, r.FallbackAttempts, r.FallbackUsed, r.ProviderName);
            }
            if (ct.IsCancellationRequested)
                return ClipboardCanceled(sourceText, providerName, sw);

            var budgetBlocked = (r.Error ?? "").Contains("预算上限", StringComparison.Ordinal);
            // 预算拒绝保留服务端原始中文提示；其它服务商错误加中文前缀（不写“翻译失败：”，由调用方 UI 自行决定标题）。
            return ClipboardFail(budgetBlocked ? DescribeError(r.Error) : "翻译服务返回错误：" + DescribeError(r.Error),
                sourceText, providerName, sw, budgetBlocked);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return ClipboardCanceled(sourceText, providerName, sw);
        }
        catch (Exception ex)
        {
            Log.Warn("剪贴板翻译异常：" + ex.Message);
            return ClipboardFail("内部错误：" + DescribeError(ex.Message), sourceText, providerName, sw, budgetBlocked: false);
        }
    }

    /// <summary>
    /// 本机翻译服务的 usage 回调（在后台线程触发；<see cref="UsageLedger.Accumulate"/> 已由服务完成一次）。
    /// 这里只负责落盘与刷新统计，绝不再次累加 usage。WPF 运行时切回 UI 线程立即保存（不依赖去抖定时器，
    /// 避免刚翻完就退出导致账本丢失）；无 WPF Application（测试/命令上下文）或 Dispatcher 已关闭时，
    /// 直接走线程安全的 <see cref="UsageLedger.TryPersist"/>。任何失败只记日志，不影响翻译结果。
    /// </summary>
    private void OnClipboardUsageChanged(AppSettings settings)
    {
        try
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher is not null && !dispatcher.HasShutdownStarted && !dispatcher.HasShutdownFinished)
            {
                dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        TrySaveSettings(ClipboardUsageAction, showDialog: false);
                        RefreshStats();
                    }
                    catch (Exception ex) { Log.Warn("刷新剪贴板翻译 usage 失败：" + ex.Message); }
                }));
                return;
            }
            UsageLedger.TryPersist(settings, ClipboardUsageAction);
        }
        catch (Exception ex)
        {
            Log.Warn("剪贴板翻译 usage 回调失败：" + ex.Message);
        }
    }

    private static string DescribeError(string? detail)
    {
        var d = (detail ?? "").Trim();
        if (d.Length == 0) return "未知错误，请稍后重试。";
        return d;
    }

    private static ClipboardTranslateResult ClipboardOk(string text, string sourceText, bool cacheHit, string providerName,
        Stopwatch sw, long prompt, long completion, long total,
        long billedPrompt = 0, long billedCompletion = 0, long billedTotal = 0, int billedRequests = 0,
        int attempts = 0, int fallbackAttempts = 0, bool fallbackUsed = false, string actualProviderName = "") => new()
    {
        Ok = true, Text = text, Error = "", SourceText = sourceText, CacheHit = cacheHit,
        PromptTokens = prompt, CompletionTokens = completion, TotalTokens = total,
        BilledPromptTokens = billedPrompt, BilledCompletionTokens = billedCompletion, BilledTotalTokens = billedTotal,
        BilledRequests = billedRequests, Attempts = attempts, FallbackAttempts = fallbackAttempts, FallbackUsed = fallbackUsed,
        ActualProviderName = string.IsNullOrWhiteSpace(actualProviderName) ? providerName : actualProviderName,
        ElapsedMs = sw.ElapsedMilliseconds, ProviderName = providerName
    };

    private static ClipboardTranslateResult ClipboardFail(string error, string sourceText, string providerName,
        Stopwatch sw, bool budgetBlocked) => new()
    {
        Ok = false, Text = "", Error = error, SourceText = sourceText, IsBudgetBlocked = budgetBlocked,
        ElapsedMs = sw.ElapsedMilliseconds, ProviderName = providerName
    };

    private static ClipboardTranslateResult ClipboardCanceled(string sourceText, string providerName, Stopwatch sw) => new()
    {
        Ok = false, Text = "", Error = "已取消翻译。", SourceText = sourceText, IsCanceled = true,
        ElapsedMs = sw.ElapsedMilliseconds, ProviderName = providerName
    };
}
