using System.Net;
using System.Net.Sockets;
using System.Text;
using GTBox.Core;
using GTBox.Core.Server;
using GTBox.Core.Translation;

namespace GTBox.QualityFixes.F35F23;

/// <summary>
/// F-35 / F-23 隔离验收 harness（仅回环 HTTP 桩 + 临时数据目录；不联网、不读写真实数据、不使用真实 Key）：
///  - F-35：ScrubSecret 原语义兼容；ScrubAllSecrets 清除所有候选密钥（含停用候选、当前候选短密钥）；
///          LocalTranslationServer 回退链/单引擎/取消/成功回退/最终 Error/AttemptErrors/日志统一脱敏；
///          ProviderHealthChecker 的 HTTP 桩与注入 mock provider 错误摘要/DisplayText/日志统一脱敏。
///  - F-23：对 Shell 剪贴板关闭代码 + MainViewModel.OnClosing 做源码结构断言（真实 UI 慢在途退出见报告“未验证”）。
/// </summary>
internal static class Program
{
    private const string KeyPrimary = "sk-prim-35A7Z9Qm2";
    private const string KeyFallback1 = "sk-fall-35B8X1Wv4";
    private const string KeyFallback2 = "sk-fall-35C9Y2Ut6";
    private const string KeyDisabled = "sk-disab-35D0V3Rs8";
    private const string KeyShort = "short7";
    private static readonly string[] LeakKeys = { KeyPrimary, KeyFallback1, KeyFallback2, KeyDisabled };

    private static readonly List<(string Name, bool Ok, string Detail)> Results = new();
    private static readonly object LogGate = new();
    private static readonly List<string> CapturedLogs = new();
    private static string _dataDir = "";

    private static void Check(string name, bool ok, string detail = "")
    {
        Results.Add((name, ok, detail));
        Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {name}" + (detail.Length > 0 ? " | " + detail : ""));
    }

    private static int Main()
    {
        _dataDir = Path.Combine(Path.GetTempPath(), "gtbox-f35-f23-harness-" + Guid.NewGuid().ToString("N"));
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
            Log.Message += OnLog;
            RunAllAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Check("harness 未捕获异常", false, ex.GetType().Name + ": " + ex.Message);
            Console.WriteLine(ex.StackTrace);
        }
        finally
        {
            Log.Message -= OnLog;
            try { if (Directory.Exists(_dataDir)) Directory.Delete(_dataDir, true); } catch { }
        }
        var passed = Results.Count(r => r.Ok);
        var total = Results.Count;
        Console.WriteLine($"SUMMARY: {passed}/{total} passed");
        return passed == total ? 0 : 1;
    }

    private static void OnLog(string line)
    {
        lock (LogGate) CapturedLogs.Add(line);
    }

    private static void ResetLogs()
    {
        lock (LogGate) CapturedLogs.Clear();
    }

    private static string LogsSnapshot()
    {
        lock (LogGate) return string.Join("\n", CapturedLogs);
    }

    private static string? FindLeak(string? text, params string[] secrets)
    {
        if (string.IsNullOrEmpty(text)) return null;
        foreach (var s in secrets)
        {
            if (string.IsNullOrEmpty(s)) continue;
            if (text.Contains(s, StringComparison.Ordinal)) return s;
            // 强断言：连密钥的前 12 个字符也不得出现（避免截断后残留可识别前缀）。
            if (s.Length >= 12)
            {
                var prefix = s[..12];
                if (text.Contains(prefix, StringComparison.Ordinal)) return prefix;
            }
        }
        return null;
    }

    private static bool NoLeak(string? label, string? text, out string detail)
    {
        var leak = FindLeak(text, LeakKeys);
        detail = leak is null ? $"{label}: 无泄漏" : $"{label}: 发现密钥片段 {leak}";
        return leak is null;
    }

    private static async Task RunAllAsync()
    {
        TestScrubSecretCompatibility();
        TestScrubAllSecrets();
        TestBriefScrubbed();

        using var fake = new FakeProvider(_ => new FakeReply { Status = 500, Body = LeakBody() });
        await TestFullChainFailureAsync(fake);
        await TestSingleEngineFailureAsync(fake);
        await TestFallbackSuccessAsync();
        await TestCancellationAsync();
        await TestHealthCheckerHttpAsync(fake);
        await TestHealthCheckerMockProvidersAsync();
        CheckLogFileNoLeak();

        TestF23SourceStructure();
    }

    private static string LeakBody()
        => "upstream ERR echo: primary=" + KeyPrimary + " back1=" + KeyFallback1 + " back2=" + KeyFallback2 + " disabled=" + KeyDisabled;

    // ───────────────────────── F-35：helper 单元测试 ─────────────────────────

    private static void TestScrubSecretCompatibility()
    {
        Check("F35-C01 ScrubSecret 替换单个密钥为 ***", ProviderFallback.ScrubSecret("a " + KeyPrimary + " b", KeyPrimary) == "a *** b");
        Check("F35-C02 ScrubSecret 多处出现全部替换", ProviderFallback.ScrubSecret(KeyPrimary + "/" + KeyPrimary, KeyPrimary) == "***/***");
        Check("F35-C03 ScrubSecret 空/空白密钥原样返回", ProviderFallback.ScrubSecret("keep " + KeyPrimary, "") == "keep " + KeyPrimary
            && ProviderFallback.ScrubSecret("keep " + KeyPrimary, null) == "keep " + KeyPrimary
            && ProviderFallback.ScrubSecret("keep " + KeyPrimary, "   ") == "keep " + KeyPrimary);
        Check("F35-C04 ScrubSecret 空文本返回空串", ProviderFallback.ScrubSecret(null, KeyPrimary) == "" && ProviderFallback.ScrubSecret("", KeyPrimary) == "");
        Check("F35-C05 ScrubSecret 对短密钥仍脱敏（保持旧语义）", ProviderFallback.ScrubSecret("x " + KeyShort + " y", KeyShort) == "x *** y");
    }

    private static void TestScrubAllSecrets()
    {
        var s = AppSettings.CreateDefault();
        s.GetProvider("openai").ApiKey = KeyPrimary;
        s.GetProvider("libretranslate").ApiKey = KeyFallback1;
        s.GetProvider("deepl").ApiKey = KeyFallback2;
        var google = s.GetProvider("google");
        google.ApiKey = KeyDisabled; google.Enabled = false; // 停用候选的密钥同样必须清除
        s.GetProvider("mymemory").ApiKey = KeyShort;          // 长度 <8 不参与批量替换
        s.GetProvider("echo").ApiKey = "        ";            // 纯空白 8 字符不算有效密钥

        var text = "A=" + KeyPrimary + " B=" + KeyFallback1 + " C=" + KeyFallback2 + " D=" + KeyDisabled + " E=" + KeyShort + " F=        end";
        var scrubbed = ProviderFallback.ScrubAllSecrets(s, text);
        var leak = FindLeak(scrubbed, LeakKeys);
        Check("F35-C06 ScrubAllSecrets 清除全部长密钥（含停用候选）", leak is null && scrubbed.Contains("A=*** B=*** C=*** D=***", StringComparison.Ordinal), scrubbed);
        Check("F35-C07 ScrubAllSecrets 不改写长度<8 或纯空白的 ApiKey", scrubbed.Contains("E=" + KeyShort + " F=        end", StringComparison.Ordinal));
        Check("F35-C08 ScrubAllSecrets 当前候选短密钥经 currentSecret 仍脱敏", ProviderFallback.ScrubAllSecrets(s, "E=" + KeyShort, KeyShort) == "E=***");
        Check("F35-C09 ScrubAllSecrets 空文本/空设置安全", ProviderFallback.ScrubAllSecrets(null, null) == ""
            && ProviderFallback.ScrubAllSecrets(s, "") == ""
            && ProviderFallback.ScrubAllSecrets(null, "plain") == "plain"
            && ProviderFallback.ScrubAllSecrets(s, null, KeyPrimary) == "");

        var overlap = AppSettings.CreateDefault();
        overlap.GetProvider("openai").ApiKey = "abcd1234";
        overlap.GetProvider("deepl").ApiKey = "abcd12345"; // 包含短密钥的长密钥
        var o = ProviderFallback.ScrubAllSecrets(overlap, "token=abcd12345.");
        Check("F35-C10 重叠密钥较长优先，不留长密钥残片", o == "token=***.", o);

        var dup = AppSettings.CreateDefault();
        dup.GetProvider("openai").ApiKey = KeyPrimary;
        dup.GetProvider("deepl").ApiKey = KeyPrimary;
        Check("F35-C11 重复 ApiKey 去重后仍完全脱敏", ProviderFallback.ScrubAllSecrets(dup, "p=" + KeyPrimary) == "p=***");
    }

    private static void TestBriefScrubbed()
    {
        var s = AppSettings.CreateDefault();
        s.GetProvider("openai").ApiKey = KeyPrimary;
        s.GetProvider("deepl").ApiKey = KeyFallback2;
        var ex = new TranslationException(new string('x', 150) + " " + KeyPrimary + " tail");
        var brief = ProviderFallback.BriefScrubbed(ex, s, 160, KeyPrimary);
        Check("F35-C12 BriefScrubbed 先脱敏再截断（截断边界不留密钥）", !brief.Contains(KeyPrimary[..12], StringComparison.Ordinal) && brief.Contains("***", StringComparison.Ordinal), $"len={brief.Length}");
        var longEx = new TranslationException(new string('y', 170) + KeyFallback2 + " end");
        var brief2 = ProviderFallback.BriefScrubbed(longEx, s, 160);
        Check("F35-C13 BriefScrubbed 超长消息单行限长且不含任何密钥", brief2.Length <= 161 && !brief2.Contains('\n') && FindLeak(brief2, LeakKeys) is null, $"len={brief2.Length}");
        var legacy = ProviderFallback.Brief(ex, 160);
        Check("F35-C14 对照：旧 Brief 会截断到密钥中段（证明先脱敏再截断有必要）", legacy.Contains(KeyPrimary[..8], StringComparison.Ordinal) && !legacy.Contains(KeyPrimary, StringComparison.Ordinal));
        Check("F35-C15 BriefScrubbed(null) 返回空串", ProviderFallback.BriefScrubbed(null, s) == "");
    }

    // ───────────────────────── F-35：LocalTranslationServer 验收 ─────────────────────────

    private static AppSettings MakeSettings(FakeProvider fake, bool chain, string primaryId = "openai")
    {
        var s = AppSettings.CreateDefault();
        s.ProviderId = primaryId;
        s.SourceLang = "en";
        s.TargetLang = "zh-CN";
        s.ContextScope = "off";
        s.Concurrency = 1;
        s.CacheEnabled = false;
        s.UseGlossary = false;
        s.ProtectControlCodes = false;
        s.GlossaryEnforce = false;
        s.BatchOverride = 1;
        s.RetryCount = 0;
        s.TimeoutSeconds = 10;
        s.UsageBudgetTokens = 0;
        s.UsagePromptTokensTotal = 0;
        s.UsageCompletionTokensTotal = 0;
        s.UsageRequestsTotal = 0;
        s.FallbackAllowPaidProviders = chain;
        s.FallbackProviderIds = chain ? new List<string> { "libretranslate", "deepl" } : new List<string>();

        var oai = s.GetProvider("openai");
        oai.Enabled = true; oai.ApiKey = KeyPrimary; oai.BaseUrl = fake.BaseUrl + "/v1"; oai.Model = "fake-model";
        oai.MaxCharsPerRequest = 4000; oai.MaxTokens = 1024; oai.DisableThinking = true;
        var libre = s.GetProvider("libretranslate");
        libre.Enabled = true; libre.ApiKey = KeyFallback1; libre.BaseUrl = fake.BaseUrl; libre.MaxCharsPerRequest = 4000;
        var deepl = s.GetProvider("deepl");
        deepl.Enabled = false; deepl.ApiKey = KeyFallback2; deepl.BaseUrl = fake.BaseUrl; // 仅作为配置中的“第三把密钥”；失败回退时临时启用
        var google = s.GetProvider("google");
        google.Enabled = false; google.ApiKey = KeyDisabled; google.BaseUrl = fake.BaseUrl;
        return s;
    }

    private static async Task TestFullChainFailureAsync(FakeProvider fake)
    {
        ResetLogs();
        var s = MakeSettings(fake, chain: true);
        s.GetProvider("deepl").Enabled = true; // 主 -> 备用1(libre) -> 备用2(deepl) 三候选全部尝试
        var server = new LocalTranslationServer(0, s, new GlossaryStore(), new TranslationCache(), _ => { });
        var before = fake.Count;
        var r = await server.TranslateOneWithUsageAsync("Hello, hero.", "en", "zh-CN", CancellationToken.None);
        var leaks = new List<string>();
        if (FindLeak(r.Error, LeakKeys) is { } l1) leaks.Add("Error:" + l1);
        for (var i = 0; i < r.AttemptErrors.Count; i++)
            if (FindLeak(r.AttemptErrors[i], LeakKeys) is { } li) leaks.Add($"AttemptErrors[{i}]:{li}");
        var tuple = await server.TranslateOneAsync("Hello, hero.", "en", "zh-CN", CancellationToken.None);
        if (FindLeak(tuple.error, LeakKeys) is { } l2) leaks.Add("TranslateOneAsync.error:" + l2);
        var logs = LogsSnapshot();
        if (FindLeak(logs, LeakKeys) is { } l3) leaks.Add("Log:" + l3);
        Check("F35-S01 三候选回退链全失败：Ok=false/尝试3次/回退2次", !r.Ok && r.Attempts == 3 && r.FallbackAttempts == 2 && r.AttemptErrors.Count == 3,
            $"ok={r.Ok} attempts={r.Attempts} fallbackAttempts={r.FallbackAttempts} errors={r.AttemptErrors.Count} fakeDelta={fake.Count - before}");
        Check("F35-S02 三候选全失败：Error/AttemptErrors/TranslateOneAsync/日志均不含任何候选密钥", leaks.Count == 0, leaks.Count == 0 ? "三把密钥全部替换为 ***" : string.Join("; ", leaks));
        Check("F35-S03 聚合错误确实来自上游回显并被替换", r.AttemptErrors.Count == 3 && r.AttemptErrors.All(e => e.Contains("***", StringComparison.Ordinal))
            && r.Error.Contains("主引擎", StringComparison.Ordinal) && r.Error.Contains("备用引擎", StringComparison.Ordinal) && r.Error.Contains("upstream ERR", StringComparison.Ordinal),
            $"errSample=«{ProviderFallback.OneLine(r.Error, 240)}»");
        Check("F35-S04 日志中记录了失败摘要（已脱敏 ***）", logs.Contains("WARN", StringComparison.Ordinal) && logs.Contains("***", StringComparison.Ordinal) && logs.Contains("upstream ERR", StringComparison.Ordinal));
    }

    private static async Task TestSingleEngineFailureAsync(FakeProvider fake)
    {
        ResetLogs();
        var s = MakeSettings(fake, chain: false); // 无回退链：走旧版单引擎错误文案
        var server = new LocalTranslationServer(0, s, new GlossaryStore(), new TranslationCache(), _ => { });
        var r = await server.TranslateOneWithUsageAsync("Hello, hero.", "en", "zh-CN", CancellationToken.None);
        var logs = LogsSnapshot();
        var leaks = new List<string>();
        if (FindLeak(r.Error, LeakKeys) is { } l1) leaks.Add("Error:" + l1);
        foreach (var e in r.AttemptErrors) if (FindLeak(e, LeakKeys) is { } le) leaks.Add("AttemptError:" + le);
        if (FindLeak(logs, LeakKeys) is { } l2) leaks.Add("Log:" + l2);
        Check("F35-S05 单引擎(无链)失败：主候选错误回显全部密钥仍被完全脱敏", !r.Ok && r.Attempts == 1 && r.FallbackAttempts == 0 && r.AttemptErrors.Count == 1 && leaks.Count == 0,
            leaks.Count == 0 ? $"err=«{ProviderFallback.OneLine(r.Error, 120)}»" : string.Join("; ", leaks));
    }

    private static async Task TestFallbackSuccessAsync()
    {
        ResetLogs();
        using var fake = new FakeProvider(req =>
            req.Path.StartsWith("/v1/chat/completions", StringComparison.Ordinal)
                ? new FakeReply { Status = 500, Body = LeakBody() }
                : new FakeReply { Status = 200, Body = "{\"translatedText\":\"备用译文\"}" });
        var s = MakeSettings(fake, chain: true);
        var server = new LocalTranslationServer(0, s, new GlossaryStore(), new TranslationCache(), _ => { });
        var r = await server.TranslateOneWithUsageAsync("Hello, hero.", "en", "zh-CN", CancellationToken.None);
        var logs = LogsSnapshot();
        var leaks = new List<string>();
        if (FindLeak(r.Error, LeakKeys) is { } l1) leaks.Add("Error:" + l1);
        foreach (var e in r.AttemptErrors) if (FindLeak(e, LeakKeys) is { } le) leaks.Add("AttemptError:" + le);
        if (FindLeak(logs, LeakKeys) is { } l2) leaks.Add("Log:" + l2);
        Check("F35-S06 主失败→备用1成功：FallbackUsed=true 且回退日志/AttemptErrors 无任何密钥", r.Ok && r.FallbackUsed && r.Text == "备用译文" && r.AttemptErrors.Count == 1 && leaks.Count == 0,
            leaks.Count == 0 ? $"text={r.Text} attempts={r.Attempts} fakeCount={fake.Count}" : string.Join("; ", leaks));
    }

    private static async Task TestCancellationAsync()
    {
        ResetLogs();
        using var fake = new FakeProvider(_ => new FakeReply { Status = 500, Body = LeakBody(), DelayMs = 4000 });
        var s = MakeSettings(fake, chain: false);
        var server = new LocalTranslationServer(0, s, new GlossaryStore(), new TranslationCache(), _ => { });
        using var cts = new CancellationTokenSource();
        var task = server.TranslateOneWithUsageAsync("Hello, hero.", "en", "zh-CN", cts.Token);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (fake.Count < 1 && sw.ElapsedMilliseconds < 3000) await Task.Delay(15);
        cts.Cancel();
        var done = await Task.WhenAny(task, Task.Delay(5000));
        if (done != task) { Check("F35-S07 取消在途请求：不长时间阻塞且错误文本无密钥", false, "5s 内任务未返回"); return; }
        var r = await task;
        var logs = LogsSnapshot();
        var leaks = new List<string>();
        if (FindLeak(r.Error, LeakKeys) is { } l1) leaks.Add("Error:" + l1);
        foreach (var e in r.AttemptErrors) if (FindLeak(e, LeakKeys) is { } le) leaks.Add("AttemptError:" + le);
        if (FindLeak(logs, LeakKeys) is { } l2) leaks.Add("Log:" + l2);
        Check("F35-S07 取消在途请求：快速返回且取消错误文本/AttemptErrors/日志无任何密钥", !r.Ok && r.Attempts == 1 && leaks.Count == 0,
            leaks.Count == 0 ? $"elapsed={sw.ElapsedMilliseconds}ms err=«{ProviderFallback.OneLine(r.Error, 100)}» fakeCount={fake.Count}" : string.Join("; ", leaks));
    }

    // ───────────────────────── F-35：ProviderHealthChecker 验收 ─────────────────────────

    private static async Task TestHealthCheckerHttpAsync(FakeProvider fake)
    {
        ResetLogs();
        var s = MakeSettings(fake, chain: true);
        s.GetProvider("deepl").Enabled = true;
        var results = await ProviderHealthChecker.CheckChainAsync(s, new HttpClient { Timeout = TimeSpan.FromSeconds(15) });
        var logs = LogsSnapshot();
        var leaks = new List<string>();
        for (var i = 0; i < results.Count; i++)
        {
            if (FindLeak(results[i].ErrorSummary, LeakKeys) is { } l1) leaks.Add($"ErrorSummary[{i}]:{l1}");
            if (FindLeak(results[i].DisplayText, LeakKeys) is { } l2) leaks.Add($"DisplayText[{i}]:{l2}");
            if (FindLeak(results[i].SkipReason, LeakKeys) is { } l3) leaks.Add($"SkipReason[{i}]:{l3}");
        }
        if (FindLeak(logs, LeakKeys) is { } l4) leaks.Add("Log:" + l4);
        var allFailedWithStars = results.Count == 3 && results.All(x => !x.Ok && x.ErrorSummary.Contains("***", StringComparison.Ordinal));
        Check("F35-H01 连通性自检(HTTP桩)：主/备1/备2 错误摘要与 DisplayText 均不含任何候选密钥", allFailedWithStars && leaks.Count == 0,
            leaks.Count == 0 ? $"results={results.Count} sample=«{ProviderFallback.OneLine(results[0].DisplayText, 160)}»" : string.Join("; ", leaks));
        Check("F35-H02 连通性自检日志：失败摘要已脱敏不含密钥", logs.Contains("连通性自检", StringComparison.Ordinal) && logs.Contains("***", StringComparison.Ordinal) && logs.Contains("upstream ERR", StringComparison.Ordinal));
    }

    private static async Task TestHealthCheckerMockProvidersAsync()
    {
        ResetLogs();
        var s = AppSettings.CreateDefault();
        s.ProviderId = "openai";
        s.SourceLang = "en"; s.TargetLang = "zh-CN";
        s.FallbackAllowPaidProviders = true;
        s.FallbackProviderIds = new List<string> { "libretranslate", "deepl" };
        s.GetProvider("openai").Enabled = true; s.GetProvider("openai").ApiKey = KeyPrimary;
        s.GetProvider("libretranslate").Enabled = true; s.GetProvider("libretranslate").ApiKey = KeyFallback1;
        s.GetProvider("deepl").Enabled = true; s.GetProvider("deepl").ApiKey = KeyFallback2;
        s.GetProvider("google").Enabled = false; s.GetProvider("google").ApiKey = KeyDisabled;
        var leak = "mock boom keys: " + KeyPrimary + " / " + KeyFallback1 + " / " + KeyFallback2 + " / " + KeyDisabled;
        var results = await ProviderHealthChecker.CheckChainAsync(s, null, CancellationToken.None, null,
            id => new ThrowingProvider(id, leak));
        var logs = LogsSnapshot();
        var leaks = new List<string>();
        for (var i = 0; i < results.Count; i++)
        {
            if (FindLeak(results[i].ErrorSummary, LeakKeys) is { } l1) leaks.Add($"ErrorSummary[{i}]:{l1}");
            if (FindLeak(results[i].DisplayText, LeakKeys) is { } l2) leaks.Add($"DisplayText[{i}]:{l2}");
        }
        if (FindLeak(logs, LeakKeys) is { } l4) leaks.Add("Log:" + l4);
        Check("F35-H03 mock provider 抛含全部密钥异常：每项 ErrorSummary/DisplayText/日志均不含任何密钥",
            results.Count == 3 && results.All(x => !x.Ok && x.ErrorSummary.Contains("mock boom", StringComparison.Ordinal) && x.ErrorSummary.Contains("***", StringComparison.Ordinal)) && leaks.Count == 0,
            leaks.Count == 0 ? $"results={results.Count} sample=«{ProviderFallback.OneLine(results[0].ErrorSummary, 160)}»" : string.Join("; ", leaks));
    }

    private static void CheckLogFileNoLeak()
    {
        try
        {
            var dir = AppPaths.LogsDir;
            var logs = Directory.Exists(dir) ? string.Join("\n", Directory.GetFiles(dir, "*.log").Select(File.ReadAllText)) : "";
            var leak = FindLeak(logs, LeakKeys);
            Check("F35-H04 落盘日志文件扫描：不含任何候选密钥或前 12 位前缀", logs.Length > 0 && leak is null, leak is null ? $"logChars={logs.Length}" : "leak=" + leak);
        }
        catch (Exception ex) { Check("F35-H04 落盘日志文件扫描：不含任何候选密钥", false, ex.Message); }
    }

    // ───────────────────────── F-23：源码结构断言（非行为验证） ─────────────────────────

    private static string? FindRepoRoot()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var dir = new DirectoryInfo(start);
            for (var i = 0; i < 10 && dir is not null; i++, dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "src", "GTBox.App", "MainViewModel.cs"))
                    && File.Exists(Path.Combine(dir.FullName, "src", "GTBox.App", "Views", "ConstructivistShellWindow.Clipboard.cs")))
                    return dir.FullName;
            }
        }
        return null;
    }

    private static string Slice(string text, string startNeedle, string endNeedle)
    {
        var a = text.IndexOf(startNeedle, StringComparison.Ordinal);
        if (a < 0) return "";
        var b = text.IndexOf(endNeedle, a + startNeedle.Length, StringComparison.Ordinal);
        return b < 0 ? text[a..] : text.Substring(a, b - a);
    }

    private static bool InOrder(string text, params string[] needles)
    {
        var pos = 0;
        foreach (var n in needles)
        {
            var i = text.IndexOf(n, pos, StringComparison.Ordinal);
            if (i < 0) return false;
            pos = i + n.Length;
        }
        return true;
    }

    private static void TestF23SourceStructure()
    {
        var root = FindRepoRoot();
        if (root is null)
        {
            Check("F23-static 定位仓库源码根目录", false, "从 AppContext.BaseDirectory / cwd 向上未找到 src/GTBox.App");
            return;
        }
        var shell = File.ReadAllText(Path.Combine(root, "src", "GTBox.App", "Views", "ConstructivistShellWindow.Clipboard.cs"));
        var vm = File.ReadAllText(Path.Combine(root, "src", "GTBox.App", "MainViewModel.cs"));

        var dispose = Slice(shell, "private void DisposeClipboardHotkey()", "private void OnClipboardShutdownRequested()");
        Check("F23-S01 DisposeClipboardHotkey 首步显式取消/禁止新操作（先于 UnregisterHotKey 与浮窗 Close）",
            InOrder(dispose, "OnClipboardShutdownRequested();", "UnregisterHotKey", "_clipboardTranslateWindow?.Close()"));
        var shutdownHandler = Slice(shell, "private void OnClipboardShutdownRequested()", "private IntPtr ClipboardHotkeyWndProc");
        Check("F23-S02 OnClipboardShutdownRequested 置关闭标志并调用 CancelClipboardOperation",
            InOrder(shutdownHandler, "_clipboardShuttingDown = true;", "CancelClipboardOperation();"));
        Check("F23-S03 剪贴板/OCR/重译三入口均有 _clipboardShuttingDown 守卫",
            Slice(shell, "private async Task TriggerClipboardTranslateAsync()", "var cts = BeginClipboardOperation").Contains("_clipboardShuttingDown", StringComparison.Ordinal)
            && Slice(shell, "private async Task TriggerScreenshotOcrAsync()", "var cts = BeginClipboardOperation").Contains("_clipboardShuttingDown", StringComparison.Ordinal)
            && Slice(shell, "private async Task RetranslateEditedOcrAsync(", "var cts = BeginClipboardOperation").Contains("_clipboardShuttingDown", StringComparison.Ordinal));
        Check("F23-S04 InitClipboardHotkey 订阅 VM 关闭取消事件", Slice(shell, "private void InitClipboardHotkey()", "private void DisposeClipboardHotkey()")
            .Contains("_vm.ClipboardOperationShutdownRequested += OnClipboardShutdownRequested;", StringComparison.Ordinal));

        var closing = Slice(vm, "public event Action? ClipboardOperationShutdownRequested;", "private static string SafeName");
        var elapsedWait = closing.Contains("_clipboardTranslateGate.Wait(2000)", StringComparison.Ordinal)
                          && closing.Contains("_clipboardTranslateGate.Wait();", StringComparison.Ordinal) == false;
        Check("F23-S05 OnClosing 先触发取消事件，再有界等待翻译闸门（2000ms）并在成功后归还计数",
            InOrder(closing, "ClipboardOperationShutdownRequested?.Invoke();", "_clipboardTranslateGate.Wait(2000)", "_clipboardTranslateGate.Release();") && elapsedWait);
        Check("F23-S06 OnClosing 的等待发生在 SaveSettings 之前且不改变暂停保存等待(3000ms)",
            InOrder(closing, "_clipboardTranslateGate.Wait(2000)", "pauseSave.Wait(3000)", "SaveSettings();"));
        Check("F23-S07 关闭注释明确 OCR 截图/识别 UI 续体采用安全 detach（不在 UI 线程阻塞等待其 continuation）",
            shell.Contains("安全退出", StringComparison.Ordinal) || vm.Contains("安全 detach", StringComparison.Ordinal));
        Console.WriteLine("NOTE: F23-S01..S07 仅为源码结构断言；真实 WPF 关窗/慢在途行为需 UI 生命周期脚本或人工实测。");
    }
}

/// <summary>F-35 mock 探针：每次翻译都抛出含全部候选密钥的异常（用于 ProviderHealthChecker 脱敏验证）。</summary>
internal sealed class ThrowingProvider : ITranslationProvider
{
    private readonly string _id;
    private readonly string _leak;
    public ThrowingProvider(string id, string leak) { _id = id; _leak = leak; }
    public string Id => _id;
    public string Name => "Mock-" + _id;
    public string Description => "mock provider";
    public bool RequiresApiKey => false;
    public int MaxBatchSize => 1;

    public Task<IReadOnlyList<string>> TranslateBatchAsync(IReadOnlyList<string> texts, string source, string target,
        ProviderContext ctx, CancellationToken ct, string? contextHint = null)
        => throw new TranslationException("mock-" + _id + " 上游回显：" + _leak + "\n当前上下文：" + ctx.Settings.ApiKey);
}

internal sealed class FakeRequest
{
    public string Method { get; init; } = "";
    public string Path { get; init; } = "";
    public string Body { get; init; } = "";
}

internal sealed class FakeReply
{
    public int Status { get; init; } = 200;
    public string Body { get; init; } = "{}";
    public string ContentType { get; init; } = "application/json";
    public int DelayMs { get; init; }
}

/// <summary>仅监听 127.0.0.1 的极简假上游（可返回带密钥回显的 500/成功译文/延迟响应）。</summary>
internal sealed class FakeProvider : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _acceptLoop;
    private readonly Func<FakeRequest, FakeReply> _handler;
    private int _requestsSeen;

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
    public string BaseUrl => "http://127.0.0.1:" + Port;
    public int Count => Volatile.Read(ref _requestsSeen);

    public FakeProvider(Func<FakeRequest, FakeReply> handler)
    {
        _handler = handler;
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        _acceptLoop = Task.Run(AcceptLoopAsync);
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_cts.Token); }
            catch { break; }
            _ = Task.Run(() => HandleConnectionAsync(client));
        }
    }

    private async Task HandleConnectionAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                var pending = new List<byte>(16384);
                var chunk = new byte[8192];
                while (!_cts.IsCancellationRequested)
                {
                    int headerEnd;
                    while ((headerEnd = FindHeaderEnd(pending)) < 0)
                    {
                        if (pending.Count > 2_000_000) return;
                        var n = await stream.ReadAsync(chunk.AsMemory(), _cts.Token);
                        if (n <= 0) return;
                        for (var i = 0; i < n; i++) pending.Add(chunk[i]);
                    }
                    var headerText = Encoding.ASCII.GetString(pending.GetRange(0, headerEnd).ToArray());
                    var lines = headerText.Split("\r\n");
                    var first = lines[0].Split(' ');
                    var method = first.Length > 0 ? first[0] : "";
                    var path = first.Length > 1 ? first[1].Split('?')[0] : "/";
                    var contentLength = 0;
                    foreach (var line in lines.Skip(1))
                    {
                        var c = line.IndexOf(':');
                        if (c > 0 && line[..c].Trim().Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                            int.TryParse(line[(c + 1)..].Trim(), out contentLength);
                    }
                    while (pending.Count < headerEnd + 4 + contentLength)
                    {
                        var n = await stream.ReadAsync(chunk.AsMemory(), _cts.Token);
                        if (n <= 0) return;
                        for (var i = 0; i < n; i++) pending.Add(chunk[i]);
                    }
                    var bodyBytes = pending.GetRange(headerEnd + 4, contentLength).ToArray();
                    pending.RemoveRange(0, headerEnd + 4 + contentLength);
                    var req = new FakeRequest { Method = method, Path = path, Body = Encoding.UTF8.GetString(bodyBytes) };
                    Interlocked.Increment(ref _requestsSeen);
                    var reply = _handler(req) ?? new FakeReply { Status = 404 };
                    if (reply.DelayMs > 0) await Task.Delay(reply.DelayMs, _cts.Token);
                    var bytes = Encoding.UTF8.GetBytes(reply.Body);
                    var head = $"HTTP/1.1 {reply.Status} {Reason(reply.Status)}\r\nContent-Type: {reply.ContentType}; charset=utf-8\r\n"
                               + $"Content-Length: {bytes.Length}\r\nConnection: keep-alive\r\n\r\n";
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(head), _cts.Token);
                    await stream.WriteAsync(bytes, _cts.Token);
                    await stream.FlushAsync(_cts.Token);
                }
            }
            catch (OperationCanceledException) { }
            catch (IOException) { }
            catch (SocketException) { }
            catch (ObjectDisposedException) { }
        }
    }

    private static int FindHeaderEnd(List<byte> b)
    {
        for (var i = 3; i < b.Count; i++)
            if (b[i - 3] == 13 && b[i - 2] == 10 && b[i - 1] == 13 && b[i] == 10) return i - 3;
        return -1;
    }

    private static string Reason(int status) => status switch
    {
        200 => "OK", 400 => "Bad Request", 401 => "Unauthorized", 404 => "Not Found", 429 => "Too Many Requests",
        500 => "Internal Server Error", 502 => "Bad Gateway", 503 => "Service Unavailable", _ => "Status"
    };

    public void Dispose()
    {
        try { _cts.Cancel(); } catch { }
        try { _listener.Stop(); } catch { }
        try { _acceptLoop.Wait(500); } catch { }
    }
}
