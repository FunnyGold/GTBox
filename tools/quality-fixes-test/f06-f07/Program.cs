using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.Core;
using GTBox.Core.Server;
using GTBox.Core.Translation;

namespace GTBox.QualityFixes.F06F07;

/// <summary>
/// F-06 / F-07 质量修复隔离验收 harness：
/// - 只引用 GTBox.Core 生产程序集；数据全部落在系统临时目录（AppPaths.Initialize 到随机目录），运行结束删除；
/// - HTTP 只访问本机 127.0.0.1 回环桩，不访问外网、不读取真实用户数据、不使用真实 Key；
/// - 不改任何真实设置/术语/缓存/项目文件。
/// </summary>
internal static class Program
{
    private const string DummyKey = "sk-qf06f07-dummy-not-a-real-key";
    private static readonly List<(string Name, bool Ok)> Results = new();
    private static string _dataDir = "";

    private static void Check(string name, bool ok, string detail = "")
    {
        Results.Add((name, ok));
        Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {name}" + (detail.Length > 0 ? " | " + detail : ""));
    }

    private static int Main()
    {
        _dataDir = Path.Combine(Path.GetTempPath(), "gtbox-qf-f06-f07-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dataDir);
        try
        {
            AppPaths.Initialize(_dataDir);
            if (!string.Equals(Path.GetFullPath(AppPaths.DataDir), Path.GetFullPath(_dataDir), StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("[FAIL] 测试目录隔离失败（拒绝回退真实数据目录）：DataDir=" + AppPaths.DataDir);
                return 2;
            }
            Console.WriteLine("DATA=" + _dataDir + " (isolated temp AppPaths)");
            RunAllAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Check("harness 未捕获异常", false, ex.GetType().Name + ": " + ex.Message);
            Console.WriteLine(ex.StackTrace);
        }
        finally
        {
            try { if (Directory.Exists(_dataDir)) Directory.Delete(_dataDir, true); } catch { }
        }
        var passed = Results.Count(r => r.Ok);
        var total = Results.Count;
        Console.WriteLine($"SUMMARY: {passed}/{total} passed");
        return passed == total ? 0 : 1;
    }

    private static async Task RunAllAsync()
    {
        // F-06：连通性自检探针 usage 在取消/中途异常时仍入账并落盘
        await F06_1_HealthNormalPersistsAsync();
        await F06_2_CancelMidChainKeepsEarlierUsageAsync();
        await F06_3_CanceledProbeWithUsageRecordedOnceAsync();
        await F06_4_LaterProbeExceptionKeepsEarlierUsageAsync();
        await F06_5_CallbackExceptionDoesNotBreakPersistAsync();
        await F06_6_NoUsageProbeDoesNotPersistAsync();
        await F06_7_FailedProbeWithUsagePersistsAsync();

        // F-07：本机服务返回结果汇总所有尝试实际入账的 tokens（旧字段/旧构造兼容）
        await F07_1_PocD_FallbackBilledAsync();
        F07_2_LegacyRecordCompat();
        await F07_3_SingleSuccessBilledEqualsOldAsync();
        await F07_4_AllFailedBilledAsync();
        await F07_5_TotalFallbackToPromptPlusCompletionAsync();
        await F07_6_BudgetStopBilledAsync();
        await F07_7_CanceledInFlightZeroBilledAsync();
        await F07_8_NoChargePathsZeroBilledAsync();
    }

    // ───────────────────────────── 公共辅助 ─────────────────────────────

    private static void ResetSettingsFile()
    {
        try { if (File.Exists(AppPaths.SettingsFile)) File.Delete(AppPaths.SettingsFile); } catch { }
    }

    /// <summary>直接从磁盘 settings.json 读回总账三项，证明 usage 已真正落盘而不是只在内存。</summary>
    private static (long Prompt, long Completion, long Requests) DiskLedger()
    {
        if (!File.Exists(AppPaths.SettingsFile)) return (-1, -1, -1);
        using var doc = JsonDocument.Parse(File.ReadAllText(AppPaths.SettingsFile));
        var root = doc.RootElement;
        long Get(string name)
        {
            foreach (var p in root.EnumerateObject())
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                    return p.Value.ValueKind == JsonValueKind.Number ? p.Value.GetInt64() : -2;
            return -3;
        }
        return (Get("UsagePromptTokensTotal"), Get("UsageCompletionTokensTotal"), Get("UsageRequestsTotal"));
    }

    private static string LedgerText(AppSettings s)
        => $"{s.UsagePromptTokensTotal}/{s.UsageCompletionTokensTotal}/{s.UsageRequestsTotal} cumulative={UsageLedger.CumulativeTokens(s)}";

    private static string ChatJson(string content, int prompt, int completion, int total, string reasoning = "", string finish = "stop")
        => new JsonObject
        {
            ["choices"] = new JsonArray
            {
                new JsonObject
                {
                    ["message"] = new JsonObject { ["content"] = content, ["reasoning_content"] = reasoning },
                    ["finish_reason"] = finish
                }
            },
            ["usage"] = new JsonObject
            {
                ["prompt_tokens"] = prompt,
                ["completion_tokens"] = completion,
                ["total_tokens"] = total
            }
        }.ToJsonString();

    /// <summary>构造仅用于回退测试的 AppSettings：主/备均指向本机回环桩，密钥是假值。</summary>
    private static AppSettings LocalSettings(LoopbackStub stub, string primaryId, params string[] fallbackIds)
    {
        var s = AppSettings.CreateDefault();
        s.ProviderId = primaryId;
        s.SourceLang = "zh-CN";
        s.TargetLang = "en";
        s.ContextScope = "off";
        s.Concurrency = 1;
        s.CacheEnabled = false;
        s.UseGlossary = false;
        s.ProtectControlCodes = false;
        s.GlossaryEnforce = false;
        s.BatchOverride = 1;
        s.RetryCount = 0;
        s.TimeoutSeconds = 30;
        s.UsageBudgetTokens = 0;
        s.UsagePromptTokensTotal = 0;
        s.UsageCompletionTokensTotal = 0;
        s.UsageRequestsTotal = 0;
        s.FallbackAllowPaidProviders = false;
        s.FallbackProviderIds = fallbackIds.ToList();

        var oai = s.GetProvider("openai");
        oai.Enabled = true; oai.ApiKey = DummyKey; oai.BaseUrl = stub.BaseUrl + "/v1"; oai.Model = "qf-fake-model";
        oai.MaxCharsPerRequest = 4000; oai.MaxTokens = 1024; oai.DisableThinking = true;
        var libre = s.GetProvider("libretranslate");
        libre.Enabled = true; libre.BaseUrl = stub.BaseUrl; libre.MaxCharsPerRequest = 4000;
        var echo = s.GetProvider("echo");
        echo.Enabled = true;
        return s;
    }

    private static ProviderSettings OaiTo(AppSettings s, LoopbackStub stub)
    {
        var oai = s.GetProvider("openai");
        oai.Enabled = true; oai.ApiKey = DummyKey; oai.BaseUrl = stub.BaseUrl + "/v1"; oai.Model = "qf-fake-model";
        oai.MaxCharsPerRequest = 4000; oai.MaxTokens = 1024; oai.DisableThinking = true;
        return oai;
    }

    private static ProviderSettings LibreTo(AppSettings s, LoopbackStub stub)
    {
        var libre = s.GetProvider("libretranslate");
        libre.Enabled = true; libre.BaseUrl = stub.BaseUrl; libre.MaxCharsPerRequest = 4000;
        return libre;
    }

    // ───────────────────────────── F-06：连通性自检 usage 落盘 ─────────────────────────────

    /// <summary>F-06-1：正常健康链，探针 usage 在 Core 内入账后立即落盘并通知回调，不依赖上层再保存。</summary>
    private static async Task F06_1_HealthNormalPersistsAsync()
    {
        ResetSettingsFile();
        using var stub = new LoopbackStub((req, _) => Task.FromResult<StubReply?>(req.Path.StartsWith("/v1/chat/completions", StringComparison.Ordinal)
            ? new StubReply(200, ChatJson("[\"你好\"]", 11, 7, 18))
            : new StubReply(404, "{}")));
        var s = AppSettings.CreateDefault();
        s.ProviderId = "openai"; s.SourceLang = "ja"; s.TargetLang = "zh-CN"; s.TimeoutSeconds = 10;
        OaiTo(s, stub);
        s.GetProvider("echo").Enabled = true;
        s.FallbackProviderIds = new List<string> { "echo" };
        var callbacks = 0;
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        var results = await ProviderHealthChecker.CheckChainAsync(s, http, default, _ => Interlocked.Increment(ref callbacks));
        var disk = DiskLedger();
        var text = string.Join(" || ", results.Select(r => r.DisplayText));
        Check("F-06 正常链：探针 usage 由 Core 立即落盘 + 回调 1 次；逐项结果/显示文本不变",
            results.Count == 2 && results[0].Ok && results[0].TotalTokens == 18 && results[1].Ok && results[1].ProviderId == "echo"
            && s.UsagePromptTokensTotal == 11 && s.UsageCompletionTokensTotal == 7 && s.UsageRequestsTotal == 1
            && callbacks == 1 && disk == (11, 7, 1),
            $"ledger={LedgerText(s)} disk={disk.Prompt}/{disk.Completion}/{disk.Requests} callbacks={callbacks} text={text}");
    }

    /// <summary>F-06-2：真实 HTTP 路径，首探针成功带 usage，次探针请求在途时用户取消 → 链抛 OCE，首探针 usage 已落盘且只记一次。</summary>
    private static async Task F06_2_CancelMidChainKeepsEarlierUsageAsync()
    {
        ResetSettingsFile();
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stub = new LoopbackStub(async (req, token) =>
        {
            if (req.Path.StartsWith("/v1/chat/completions", StringComparison.Ordinal))
                return new StubReply(200, ChatJson("[\"你好\"]", 11, 7, 18));
            if (req.Path.EndsWith("/translate", StringComparison.Ordinal))
            {
                arrived.TrySetResult();
                await Task.Delay(Timeout.Infinite, token); // 模拟慢备用：直到测试取消/桩释放
                return null;
            }
            return new StubReply(404, "{}");
        });
        var s = AppSettings.CreateDefault();
        s.ProviderId = "openai"; s.SourceLang = "ja"; s.TargetLang = "zh-CN"; s.TimeoutSeconds = 30;
        OaiTo(s, stub);
        LibreTo(s, stub);
        s.FallbackProviderIds = new List<string> { "libretranslate" };
        var callbacks = 0;
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        using var cts = new CancellationTokenSource();
        var task = ProviderHealthChecker.CheckChainAsync(s, http, cts.Token, _ => Interlocked.Increment(ref callbacks));
        var reachedFallback = await Task.WhenAny(arrived.Task, Task.Delay(TimeSpan.FromSeconds(10))) == arrived.Task;
        cts.Cancel();
        var canceled = false;
        try { await task; }
        catch (OperationCanceledException) { canceled = true; }
        var disk = DiskLedger();
        var fallbackRequests = stub.Requests.Count(r => r.EndsWith("/translate", StringComparison.Ordinal));
        Check("F-06 链中途取消：首探针 usage 已入账并落盘、不重复、回调 1 次；取消继续向外传播",
            reachedFallback && canceled && fallbackRequests == 1
            && s.UsagePromptTokensTotal == 11 && s.UsageCompletionTokensTotal == 7 && s.UsageRequestsTotal == 1
            && callbacks == 1 && disk == (11, 7, 1),
            $"reachedFallback={reachedFallback} canceled={canceled} ledger={LedgerText(s)} disk={disk.Prompt}/{disk.Completion}/{disk.Requests} callbacks={callbacks} reqs={string.Join(",", stub.Requests)}");
    }

    /// <summary>F-06-3：被取消探针在取消前已写入 ctx 的 usage 也由 finally 入账并落盘，且只记一次。</summary>
    private static async Task F06_3_CanceledProbeWithUsageRecordedOnceAsync()
    {
        ResetSettingsFile();
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = new ConcurrentDictionary<string, int>();
        ITranslationProvider Factory(string id)
        {
            calls.AddOrUpdate(id, 1, (_, n) => n + 1);
            if (id == "openai")
            {
                return new DelegateProvider("openai", "主探针", "测试主探针", (texts, ctx, _) =>
                {
                    ctx.AddUsage(11, 7, 18);
                    return Task.FromResult<IReadOnlyList<string>>(new[] { "你好" });
                });
            }
            if (id == "libretranslate")
            {
                return new DelegateProvider("libretranslate", "慢备用探针", "已拿到 usage 后被取消", async (texts, ctx, ct) =>
                {
                    ctx.AddUsage(30, 20, 50);
                    arrived.TrySetResult();
                    await Task.Delay(Timeout.Infinite, ct);
                    return (IReadOnlyList<string>)texts.Select(t => "不会到这里").ToList();
                });
            }
            return TranslationProviders.Create(id);
        }

        var s = AppSettings.CreateDefault();
        s.ProviderId = "openai"; s.SourceLang = "ja"; s.TargetLang = "zh-CN"; s.TimeoutSeconds = 10;
        s.GetProvider("openai").Enabled = true; s.GetProvider("openai").ApiKey = DummyKey;
        s.GetProvider("libretranslate").Enabled = true;
        s.FallbackProviderIds = new List<string> { "libretranslate" };
        var callbacks = 0;
        using var cts = new CancellationTokenSource();
        // 尾参 onUsageChanged 故意在 cts.Token 之后，同时验证公开重载 + 可选回调的调用形式。
        var task = ProviderHealthChecker.CheckChainAsync(s, null, cts.Token, _ => Interlocked.Increment(ref callbacks), Factory);
        var reachedFallback = await Task.WhenAny(arrived.Task, Task.Delay(TimeSpan.FromSeconds(10))) == arrived.Task;
        cts.Cancel();
        var canceled = false;
        try { await task; }
        catch (OperationCanceledException) { canceled = true; }
        var disk = DiskLedger();
        Check("F-06 被取消探针已拿到 usage：finally 入账 30/20（总计 41/27/2）恰好一次并落盘，回调 2 次",
            reachedFallback && canceled
            && s.UsagePromptTokensTotal == 41 && s.UsageCompletionTokensTotal == 27 && s.UsageRequestsTotal == 2
            && callbacks == 2 && disk == (41, 27, 2) && calls.GetValueOrDefault("openai") == 1 && calls.GetValueOrDefault("libretranslate") == 1,
            $"reached={reachedFallback} canceled={canceled} ledger={LedgerText(s)} disk={disk.Prompt}/{disk.Completion}/{disk.Requests} callbacks={callbacks} calls={string.Join(",", calls.Select(kv => kv.Key + "=" + kv.Value))}");
    }

    /// <summary>F-06-4：后续探针在进入 try 前抛出非取消异常 → 链异常退出，首探针已落盘的 usage 不丢。</summary>
    private static async Task F06_4_LaterProbeExceptionKeepsEarlierUsageAsync()
    {
        ResetSettingsFile();
        static ITranslationProvider Factory(string id) => id switch
        {
            "openai" => new DelegateProvider("openai", "主探针", "测试主探针", (texts, ctx, _) =>
            {
                ctx.AddUsage(21, 9, 30);
                return Task.FromResult<IReadOnlyList<string>>(new[] { "你好" });
            }),
            "libretranslate" => throw new InvalidOperationException("probe factory boom"),
            _ => TranslationProviders.Create(id),
        };
        var s = AppSettings.CreateDefault();
        s.ProviderId = "openai"; s.SourceLang = "ja"; s.TargetLang = "zh-CN"; s.TimeoutSeconds = 10;
        s.GetProvider("openai").Enabled = true; s.GetProvider("openai").ApiKey = DummyKey;
        s.GetProvider("libretranslate").Enabled = true;
        s.FallbackProviderIds = new List<string> { "libretranslate" };
        var callbacks = 0;
        Exception? caught = null;
        try { await ProviderHealthChecker.CheckChainAsync(s, null, default, _ => Interlocked.Increment(ref callbacks), Factory); }
        catch (Exception ex) { caught = ex; }
        var disk = DiskLedger();
        Check("F-06 后续探针抛异常：异常继续向外传，首探针 usage 21/9/30 仍在内存与磁盘各记一次，回调 1 次",
            caught is InvalidOperationException && caught.Message == "probe factory boom"
            && s.UsagePromptTokensTotal == 21 && s.UsageCompletionTokensTotal == 9 && s.UsageRequestsTotal == 1
            && callbacks == 1 && disk == (21, 9, 1),
            $"error={caught?.GetType().Name}:{caught?.Message} ledger={LedgerText(s)} disk={disk.Prompt}/{disk.Completion}/{disk.Requests} callbacks={callbacks}");
    }

    /// <summary>F-06-5：宿主刷新回调抛异常只记日志，不影响探测结果，也不影响 usage 已落盘。</summary>
    private static async Task F06_5_CallbackExceptionDoesNotBreakPersistAsync()
    {
        ResetSettingsFile();
        using var stub = new LoopbackStub((req, _) => Task.FromResult<StubReply?>(new StubReply(200, ChatJson("[\"你好\"]", 11, 7, 18))));
        var s = AppSettings.CreateDefault();
        s.ProviderId = "openai"; s.SourceLang = "ja"; s.TargetLang = "zh-CN"; s.TimeoutSeconds = 10;
        OaiTo(s, stub);
        var calls = 0;
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        Exception? caught = null;
        List<ProviderProbeResult>? results = null;
        try
        {
            results = await ProviderHealthChecker.CheckChainAsync(s, http, default, _ => { Interlocked.Increment(ref calls); throw new InvalidOperationException("ui refresh boom"); });
        }
        catch (Exception ex) { caught = ex; }
        var disk = DiskLedger();
        Check("F-06 宿主回调抛异常：探测仍正常返回、usage 已落盘、回调只触发 1 次且不向外抛",
            caught is null && calls == 1 && results is { Count: 1 } && results[0].Ok
            && s.UsagePromptTokensTotal == 11 && s.UsageCompletionTokensTotal == 7 && s.UsageRequestsTotal == 1
            && disk == (11, 7, 1),
            $"caught={caught?.GetType().Name} calls={calls} ledger={LedgerText(s)} disk={disk.Prompt}/{disk.Completion}/{disk.Requests}");
    }

    /// <summary>F-06-6：没有任何 usage 的探针（Echo）不触发落盘/回调，避免无意义的设置写入。</summary>
    private static async Task F06_6_NoUsageProbeDoesNotPersistAsync()
    {
        ResetSettingsFile();
        var s = AppSettings.CreateDefault();
        s.ProviderId = "echo"; s.SourceLang = "ja"; s.TargetLang = "zh-CN"; s.TimeoutSeconds = 10;
        s.FallbackProviderIds = new List<string>();
        var callbacks = 0;
        var results = await ProviderHealthChecker.CheckChainAsync(s, null, default, _ => Interlocked.Increment(ref callbacks));
        Check("F-06 无 usage 探针：不写设置文件、不触发回调，结果仍 Ok",
            results.Count == 1 && results[0].Ok && callbacks == 0
            && s.UsagePromptTokensTotal == 0 && s.UsageCompletionTokensTotal == 0 && s.UsageRequestsTotal == 0
            && !File.Exists(AppPaths.SettingsFile),
            $"ok={results[0].Ok} callbacks={callbacks} settingsExists={File.Exists(AppPaths.SettingsFile)}");
    }

    /// <summary>F-06-7：探针失败（只吐思考）但接口已返回 usage → 仍入账、落盘、回调一次，失败结果保留 tokens。</summary>
    private static async Task F06_7_FailedProbeWithUsagePersistsAsync()
    {
        ResetSettingsFile();
        using var stub = new LoopbackStub((req, _) => Task.FromResult<StubReply?>(new StubReply(200, ChatJson("", 50, 10, 60, reasoning: "先想一想……", finish: "length"))));
        var s = AppSettings.CreateDefault();
        s.ProviderId = "openai"; s.SourceLang = "ja"; s.TargetLang = "zh-CN"; s.TimeoutSeconds = 10;
        OaiTo(s, stub);
        s.FallbackProviderIds = new List<string>();
        var callbacks = 0;
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        var results = await ProviderHealthChecker.CheckChainAsync(s, http, default, _ => Interlocked.Increment(ref callbacks));
        var disk = DiskLedger();
        Check("F-06 失败探针带 usage：thinking_only 判不可用但 50/10/60 已入账落盘，回调 1 次",
            results.Count == 1 && !results[0].Ok && results[0].FailureKind == "ThinkingOnly" && results[0].TotalTokens == 60
            && s.UsagePromptTokensTotal == 50 && s.UsageCompletionTokensTotal == 10 && s.UsageRequestsTotal == 1
            && callbacks == 1 && disk == (50, 10, 1),
            $"kind={results[0].FailureKind} total={results[0].TotalTokens} ledger={LedgerText(s)} disk={disk.Prompt}/{disk.Completion}/{disk.Requests} callbacks={callbacks}");
    }

    // ───────────────────────────── F-07：本机服务 Billed* 汇总 ─────────────────────────────

    /// <summary>F-07-1：PoC D 原样复现——主 openai 空正文带 usage 60，备用 Libre 成功无 usage；旧字段仍 0，Billed* = 60。</summary>
    private static async Task F07_1_PocD_FallbackBilledAsync()
    {
        using var stub = new LoopbackStub((req, _) => Task.FromResult<StubReply?>(req.Path switch
        {
            var p when p.StartsWith("/v1/chat/completions", StringComparison.Ordinal)
                => new StubReply(200, ChatJson("", 50, 10, 60, reasoning: "先想一想……", finish: "length")),
            var p when p.EndsWith("/translate", StringComparison.Ordinal)
                => new StubReply(200, "{\"translatedText\":\"备用译文\"}"),
            _ => new StubReply(404, "{}")
        }));
        var s = LocalSettings(stub, "openai", "libretranslate");
        var hooks = 0;
        var server = new LocalTranslationServer(0, s, new GlossaryStore(), new TranslationCache(), _ => Interlocked.Increment(ref hooks)) { GameId = "g1" };
        var r = await server.TranslateOneWithUsageAsync("你好世界", "zh-CN", "en", CancellationToken.None);
        Check("F-07 PoC D：回退成功旧字段仍 0/0/0，Billed=50/10/60、BilledRequests=1，与总账 60 一致",
            r.Ok && r.Text == "备用译文" && r.FallbackUsed && r.Attempts == 2 && r.FallbackAttempts == 1 && r.AttemptErrors.Count == 1
            && r.PromptTokens == 0 && r.CompletionTokens == 0 && r.TotalTokens == 0
            && r.BilledPromptTokens == 50 && r.BilledCompletionTokens == 10 && r.BilledTotalTokens == 60 && r.BilledRequests == 1
            && s.UsagePromptTokensTotal == 50 && s.UsageCompletionTokensTotal == 10 && s.UsageRequestsTotal == 1
            && UsageLedger.CumulativeTokens(s) == 60 && hooks == 1,
            $"ok={r.Ok} text={r.Text} fbUsed={r.FallbackUsed} attempts={r.Attempts}/{r.FallbackAttempts} old={r.PromptTokens}/{r.CompletionTokens}/{r.TotalTokens} billed={r.BilledPromptTokens}/{r.BilledCompletionTokens}/{r.BilledTotalTokens}/{r.BilledRequests} ledger={LedgerText(s)} hooks={hooks}");
    }

    /// <summary>F-07-2：旧 6 参构造、解构、with 表达式与默认值兼容；新字段全部是可选 init。</summary>
    private static void F07_2_LegacyRecordCompat()
    {
        var legacy = new LocalTranslationServer.ServerTranslationResult(true, "t", "", 1, 2, 3);
        var (ok, text, err, p, c, t) = legacy;
        var copied = legacy with { BilledPromptTokens = 8, BilledCompletionTokens = 2, BilledTotalTokens = 10, BilledRequests = 1 };
        Check("F-07 兼容：旧 6 参构造/解构/with 可用，新 Billed* 默认 0 且为 init 可选属性",
            ok && text == "t" && err == "" && p == 1 && c == 2 && t == 3
            && legacy.ProviderId == "" && legacy.Attempts == 0 && legacy.FallbackUsed == false && legacy.AttemptErrors.Count == 0
            && legacy.BilledPromptTokens == 0 && legacy.BilledCompletionTokens == 0 && legacy.BilledTotalTokens == 0 && legacy.BilledRequests == 0
            && copied.PromptTokens == 1 && copied.CompletionTokens == 2 && copied.TotalTokens == 3
            && copied.BilledPromptTokens == 8 && copied.BilledCompletionTokens == 2 && copied.BilledTotalTokens == 10 && copied.BilledRequests == 1,
            $"deconstruct={p}/{c}/{t} legacyBilled={legacy.BilledPromptTokens}/{legacy.BilledCompletionTokens}/{legacy.BilledTotalTokens}/{legacy.BilledRequests} copiedBilled={copied.BilledPromptTokens}/{copied.BilledCompletionTokens}/{copied.BilledTotalTokens}/{copied.BilledRequests}");
    }

    /// <summary>F-07-3：单次成功带 usage：Billed* 与旧字段一致，Requests=1。</summary>
    private static async Task F07_3_SingleSuccessBilledEqualsOldAsync()
    {
        using var stub = new LoopbackStub((req, _) => Task.FromResult<StubReply?>(new StubReply(200, ChatJson("[\"你好\"]", 11, 7, 18))));
        var s = LocalSettings(stub, "openai");
        var hooks = 0;
        var server = new LocalTranslationServer(0, s, new GlossaryStore(), new TranslationCache(), _ => Interlocked.Increment(ref hooks)) { GameId = "g1" };
        var r = await server.TranslateOneWithUsageAsync("こんにちは", "ja", "zh-CN", CancellationToken.None);
        Check("F-07 单次成功：旧字段 11/7/18 不变，Billed=11/7/18、BilledRequests=1，总账仅一组",
            r.Ok && r.Text == "你好" && r.Attempts == 1 && r.FallbackAttempts == 0 && !r.FallbackUsed
            && r.PromptTokens == 11 && r.CompletionTokens == 7 && r.TotalTokens == 18
            && r.BilledPromptTokens == 11 && r.BilledCompletionTokens == 7 && r.BilledTotalTokens == 18 && r.BilledRequests == 1
            && s.UsagePromptTokensTotal == 11 && s.UsageCompletionTokensTotal == 7 && s.UsageRequestsTotal == 1 && hooks == 1,
            $"old={r.PromptTokens}/{r.CompletionTokens}/{r.TotalTokens} billed={r.BilledPromptTokens}/{r.BilledCompletionTokens}/{r.BilledTotalTokens}/{r.BilledRequests} ledger={LedgerText(s)} hooks={hooks}");
    }

    /// <summary>F-07-4：主失败带 usage + 备用失败无 usage：旧字段是最后一次（0），Billed* 仍汇总主引擎已入账的 60。</summary>
    private static async Task F07_4_AllFailedBilledAsync()
    {
        using var stub = new LoopbackStub((req, _) => Task.FromResult<StubReply?>(req.Path switch
        {
            var p when p.StartsWith("/v1/chat/completions", StringComparison.Ordinal)
                => new StubReply(200, ChatJson("", 50, 10, 60, reasoning: "先想一想……", finish: "length")),
            var p when p.EndsWith("/translate", StringComparison.Ordinal)
                => new StubReply(500, "{\"error\":\"backup down\"}"),
            _ => new StubReply(404, "{}")
        }));
        var s = LocalSettings(stub, "openai", "libretranslate");
        var hooks = 0;
        var server = new LocalTranslationServer(0, s, new GlossaryStore(), new TranslationCache(), _ => Interlocked.Increment(ref hooks)) { GameId = "g1" };
        var r = await server.TranslateOneWithUsageAsync("你好世界", "zh-CN", "en", CancellationToken.None);
        Check("F-07 全链失败：旧字段=最后尝试 0/0/0，Billed 汇总已入账的 50/10/60/1，错误摘要含主备两段",
            !r.Ok && r.Attempts == 2 && r.FallbackAttempts == 1 && !r.FallbackUsed && r.AttemptErrors.Count == 2
            && r.Error.Contains("主引擎", StringComparison.Ordinal) && r.Error.Contains("备用引擎", StringComparison.Ordinal)
            && r.PromptTokens == 0 && r.CompletionTokens == 0 && r.TotalTokens == 0
            && r.BilledPromptTokens == 50 && r.BilledCompletionTokens == 10 && r.BilledTotalTokens == 60 && r.BilledRequests == 1
            && s.UsagePromptTokensTotal == 50 && s.UsageCompletionTokensTotal == 10 && s.UsageRequestsTotal == 1 && hooks == 1,
            $"ok={r.Ok} attempts={r.Attempts} old={r.PromptTokens}/{r.CompletionTokens}/{r.TotalTokens} billed={r.BilledPromptTokens}/{r.BilledCompletionTokens}/{r.BilledTotalTokens}/{r.BilledRequests} ledger={LedgerText(s)} hooks={hooks}");
    }

    /// <summary>F-07-5：usage 里 total_tokens 为 0 只有 prompt/completion → 入账按 p+c 兜底，BilledTotal 也是 60。</summary>
    private static async Task F07_5_TotalFallbackToPromptPlusCompletionAsync()
    {
        using var stub = new LoopbackStub((req, _) => Task.FromResult<StubReply?>(new StubReply(200, ChatJson("", 50, 10, 0, reasoning: "先想一想……", finish: "length"))));
        var s = LocalSettings(stub, "openai", "echo");
        var hooks = 0;
        var server = new LocalTranslationServer(0, s, new GlossaryStore(), new TranslationCache(), _ => Interlocked.Increment(ref hooks)) { GameId = "g1" };
        var r = await server.TranslateOneWithUsageAsync("你好世界", "zh-CN", "en", CancellationToken.None);
        Check("F-07 total 缺失兜底：主失败 usage 50/10/0 → 备用 Echo 成功，BilledTotal=60（按 prompt+completion），旧字段仍 0",
            r.Ok && r.FallbackUsed && r.Attempts == 2 && r.Text == "【译】你好世界"
            && r.PromptTokens == 0 && r.CompletionTokens == 0 && r.TotalTokens == 0
            && r.BilledPromptTokens == 50 && r.BilledCompletionTokens == 10 && r.BilledTotalTokens == 60 && r.BilledRequests == 1
            && s.UsagePromptTokensTotal == 50 && s.UsageCompletionTokensTotal == 10 && s.UsageRequestsTotal == 1 && hooks == 1,
            $"ok={r.Ok} text={r.Text} billed={r.BilledPromptTokens}/{r.BilledCompletionTokens}/{r.BilledTotalTokens}/{r.BilledRequests} ledger={LedgerText(s)} hooks={hooks}");
    }

    /// <summary>F-07-6：主失败 usage 105 推过预算 100 → 不再尝试备用；失败结果旧字段与 Billed* 都是 80/25/105。</summary>
    private static async Task F07_6_BudgetStopBilledAsync()
    {
        using var stub = new LoopbackStub((req, _) => Task.FromResult<StubReply?>(req.Path.StartsWith("/v1/chat/completions", StringComparison.Ordinal)
            ? new StubReply(200, ChatJson("", 80, 25, 105, reasoning: "先想一想……", finish: "length"))
            : new StubReply(500, "{\"error\":\"should not be called\"}")));
        var s = LocalSettings(stub, "openai", "libretranslate");
        s.UsageBudgetTokens = 100;
        var hooks = 0;
        var server = new LocalTranslationServer(0, s, new GlossaryStore(), new TranslationCache(), _ => Interlocked.Increment(ref hooks)) { GameId = "g1" };
        var r = await server.TranslateOneWithUsageAsync("你好世界", "zh-CN", "en", CancellationToken.None);
        var libreCalls = stub.Requests.Count(x => x.EndsWith("/translate", StringComparison.Ordinal));
        Check("F-07 预算熔断：主失败 usage 105 入账一次并熔断（备用 0 请求），旧字段=80/25/105，Billed=80/25/105/1",
            !r.Ok && r.Error.Contains("预算上限", StringComparison.Ordinal) && r.Error.Contains("后续备用引擎", StringComparison.Ordinal)
            && r.Attempts == 1 && r.FallbackAttempts == 0 && libreCalls == 0
            && r.PromptTokens == 80 && r.CompletionTokens == 25 && r.TotalTokens == 105
            && r.BilledPromptTokens == 80 && r.BilledCompletionTokens == 25 && r.BilledTotalTokens == 105 && r.BilledRequests == 1
            && s.UsagePromptTokensTotal == 80 && s.UsageCompletionTokensTotal == 25 && s.UsageRequestsTotal == 1 && hooks == 1,
            $"ok={r.Ok} attempts={r.Attempts} old={r.PromptTokens}/{r.CompletionTokens}/{r.TotalTokens} billed={r.BilledPromptTokens}/{r.BilledCompletionTokens}/{r.BilledTotalTokens}/{r.BilledRequests} libreCalls={libreCalls} ledger={LedgerText(s)} hooks={hooks}");
    }

    /// <summary>F-07-7：主请求在途取消且未拿到 usage → 失败返回，Billed* 全 0、BilledRequests=0、不触发回调。</summary>
    private static async Task F07_7_CanceledInFlightZeroBilledAsync()
    {
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stub = new LoopbackStub(async (req, token) =>
        {
            arrived.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
            return null;
        });
        var s = LocalSettings(stub, "openai", "libretranslate");
        var hooks = 0;
        var server = new LocalTranslationServer(0, s, new GlossaryStore(), new TranslationCache(), _ => Interlocked.Increment(ref hooks)) { GameId = "g1" };
        using var cts = new CancellationTokenSource();
        var task = server.TranslateOneWithUsageAsync("你好世界", "zh-CN", "en", cts.Token);
        var reached = await Task.WhenAny(arrived.Task, Task.Delay(TimeSpan.FromSeconds(10))) == arrived.Task;
        cts.Cancel();
        var r = await task.WaitAsync(TimeSpan.FromSeconds(10));
        var libreCalls = stub.Requests.Count(x => x.EndsWith("/translate", StringComparison.Ordinal));
        Check("F-07 在途取消（无 usage）：快速失败、不尝试备用，旧字段与 Billed* 全 0，不触发 usage 回调",
            reached && !r.Ok && r.Attempts == 1 && r.FallbackAttempts == 0 && r.AttemptErrors.Count == 1 && libreCalls == 0
            && r.PromptTokens == 0 && r.CompletionTokens == 0 && r.TotalTokens == 0
            && r.BilledPromptTokens == 0 && r.BilledCompletionTokens == 0 && r.BilledTotalTokens == 0 && r.BilledRequests == 0
            && s.UsagePromptTokensTotal == 0 && s.UsageCompletionTokensTotal == 0 && s.UsageRequestsTotal == 0 && hooks == 0,
            $"reached={reached} ok={r.Ok} err={ProviderFallback.OneLine(r.Error, 80)} attempts={r.Attempts} billed={r.BilledPromptTokens}/{r.BilledCompletionTokens}/{r.BilledTotalTokens}/{r.BilledRequests} libreCalls={libreCalls} hooks={hooks}");
    }

    /// <summary>F-07-8：空文本、缓存命中、入口预算拦截均不发请求不计费，Billed* 全 0；缓存命中时旧字段也保持 0。</summary>
    private static async Task F07_8_NoChargePathsZeroBilledAsync()
    {
        using var stub = new LoopbackStub((req, _) => Task.FromResult<StubReply?>(new StubReply(200, ChatJson("[\"你好\"]", 11, 7, 18))));
        var s = LocalSettings(stub, "openai");
        s.CacheEnabled = true;
        var hooks = 0;
        var cache = new TranslationCache();
        var server = new LocalTranslationServer(0, s, new GlossaryStore(), cache, _ => Interlocked.Increment(ref hooks)) { GameId = "g1" };

        var empty = await server.TranslateOneWithUsageAsync("   ", "zh-CN", "en", CancellationToken.None);
        var first = await server.TranslateOneWithUsageAsync("你好世界", "zh-CN", "en", CancellationToken.None);
        var hit = await server.TranslateOneWithUsageAsync("你好世界", "zh-CN", "en", CancellationToken.None);
        s.UsageBudgetTokens = 1; // 当前累计 18 >= 1：入口预算拦截后续新请求
        var blocked = await server.TranslateOneWithUsageAsync("另一句话", "zh-CN", "en", CancellationToken.None);
        var requests = stub.Requests.Count;

        Check("F-07 空文本/缓存命中/入口预算拦截：均 0 计费（Billed* 全 0），仅首次真实请求入账 11/7/18 一次",
            empty.Ok && empty.Attempts == 0 && empty.BilledTotalTokens == 0 && empty.BilledRequests == 0
            && first.Ok && first.BilledTotalTokens == 18 && first.BilledRequests == 1
            && hit.Ok && hit.Text == "你好" && hit.Attempts == 0 && hit.PromptTokens == 0 && hit.CompletionTokens == 0 && hit.TotalTokens == 0
            && hit.BilledPromptTokens == 0 && hit.BilledCompletionTokens == 0 && hit.BilledTotalTokens == 0 && hit.BilledRequests == 0
            && !blocked.Ok && blocked.Error.Contains("预算上限", StringComparison.Ordinal) && blocked.Attempts == 0
            && blocked.BilledPromptTokens == 0 && blocked.BilledCompletionTokens == 0 && blocked.BilledTotalTokens == 0 && blocked.BilledRequests == 0
            && requests == 1 && server.CacheHits == 1
            && s.UsagePromptTokensTotal == 11 && s.UsageCompletionTokensTotal == 7 && s.UsageRequestsTotal == 1 && hooks == 1,
            $"requests={requests} cacheHits={server.CacheHits} empty={empty.BilledTotalTokens} first={first.BilledTotalTokens}/{first.BilledRequests} hit={hit.BilledTotalTokens}/{hit.BilledRequests} blocked={blocked.BilledTotalTokens}/{blocked.BilledRequests} ledger={LedgerText(s)} hooks={hooks}");
    }
}

/// <summary>F-06 harness 用的可注入探针 provider（仅内存，无网络）。</summary>
internal sealed class DelegateProvider : ITranslationProvider
{
    private readonly Func<IReadOnlyList<string>, ProviderContext, CancellationToken, Task<IReadOnlyList<string>>> _translate;
    public string Id { get; }
    public string Name { get; }
    public string Description { get; }
    public bool RequiresApiKey => false;
    public int MaxBatchSize => 20;

    public DelegateProvider(string id, string name, string description,
        Func<IReadOnlyList<string>, ProviderContext, CancellationToken, Task<IReadOnlyList<string>>> translate)
    {
        Id = id; Name = name; Description = description; _translate = translate;
    }

    public Task<IReadOnlyList<string>> TranslateBatchAsync(IReadOnlyList<string> texts, string source, string target,
        ProviderContext ctx, CancellationToken ct, string? contextHint = null)
        => _translate(texts, ctx, ct);
}

internal sealed record StubRequest(string Method, string Path, string Body);

internal sealed record StubReply(int Status, string Body, string ContentType = "application/json; charset=utf-8");

/// <summary>只监听 127.0.0.1 的最小 HTTP/1.1 桩（每次连接一个请求，Connection: close）。</summary>
internal sealed class LoopbackStub : IDisposable
{
    private readonly TcpListener _listener;
    private readonly Func<StubRequest, CancellationToken, Task<StubReply?>> _handler;
    private readonly CancellationTokenSource _cts = new();
    public int Port { get; }
    public string BaseUrl => $"http://127.0.0.1:{Port}";
    public ConcurrentQueue<string> Requests { get; } = new();

    public LoopbackStub(Func<StubRequest, CancellationToken, Task<StubReply?>> handler)
    {
        _handler = handler;
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(AcceptLoopAsync);
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_cts.Token); }
            catch { break; }
            _ = Task.Run(() => HandleAsync(client));
        }
    }

    private async Task HandleAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                var buffer = new byte[65536];
                using var ms = new MemoryStream();
                var headerEnd = -1;
                while (headerEnd < 0)
                {
                    var n = await stream.ReadAsync(buffer, _cts.Token);
                    if (n <= 0) return;
                    ms.Write(buffer, 0, n);
                    headerEnd = IndexOfHeaderEnd(ms.GetBuffer(), (int)ms.Length);
                }
                var raw = Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
                var lines = raw[..headerEnd].Split("\r\n");
                var requestLine = lines[0].Split(' ');
                var method = requestLine[0];
                var path = requestLine[1];
                var contentLength = 0;
                foreach (var line in lines.Skip(1))
                    if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                        int.TryParse(line[15..].Trim(), out contentLength);
                var bodyStart = headerEnd + 4;
                var have = (int)ms.Length - bodyStart;
                while (have < contentLength)
                {
                    var n = await stream.ReadAsync(buffer, _cts.Token);
                    if (n <= 0) break;
                    ms.Write(buffer, 0, n);
                    have += n;
                }
                var body = Encoding.UTF8.GetString(ms.GetBuffer(), bodyStart, Math.Min(contentLength, Math.Max(0, have)));
                Requests.Enqueue(method + " " + path);
                var reply = await _handler(new StubRequest(method, path, body), _cts.Token);
                if (reply is null) return;
                var bodyBytes = Encoding.UTF8.GetBytes(reply.Body);
                var reason = reply.Status switch { 200 => "OK", 400 => "Bad Request", 404 => "Not Found", 500 => "Internal Server Error", _ => "Status" };
                var head = Encoding.ASCII.GetBytes(
                    $"HTTP/1.1 {reply.Status} {reason}\r\nContent-Type: {reply.ContentType}\r\nContent-Length: {bodyBytes.Length}\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(head, _cts.Token);
                await stream.WriteAsync(bodyBytes, _cts.Token);
                await stream.FlushAsync(_cts.Token);
            }
            catch { /* 客户端取消/桩释放引起的连接错误忽略 */ }
        }
    }

    private static int IndexOfHeaderEnd(byte[] data, int length)
    {
        for (int i = 0; i + 3 < length; i++)
        {
            if (data[i] == (byte)'\r' && data[i + 1] == (byte)'\n' && data[i + 2] == (byte)'\r' && data[i + 3] == (byte)'\n')
                return i;
        }
        return -1;
    }

    public void Dispose()
    {
        try { _cts.Cancel(); } catch { }
        try { _listener.Stop(); } catch { }
    }
}
