using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.Core;
using GTBox.Core.Runtime;
using GTBox.Core.Server;
using GTBox.Core.Storage;
using GTBox.Core.Translation;
using ClientH2Options = GTBox.Core.Runtime.H2RealtimeOptions;
using ServerH2Options = GTBox.Core.Server.H2RealtimeOptions;

namespace GTBox.QualityFixes.H2Edge3;

/// <summary>
/// task-68：H2 剩余服务端边缘确定性 harness。
/// A/B/C 直接对真实 LocalTranslationServer 回环端点发 HTTP（假 Provider 仅 127.0.0.1）；
/// D/F（客户端桥 maxQueue/dedupe/abortStale）与 E（客户端 failureCooldownMs=15000 + 真实服务端/假 Provider）
/// 由 Node 在 vm 中执行 H2RealtimeBridge.BuildScript 生成的逐字脚本；不启动真实 GTBox GUI，不访问外网/真实数据。
/// </summary>
internal static class Program
{
    private const string DummyKey = "sk-h2edge3-harness-not-a-real-key";
    private const string PageOrigin = "http://127.0.0.1:18765";
    private static readonly List<(string Scenario, string Name, bool Ok, string Detail)> Results = new();
    private static readonly List<JsonObject> RawHttp = new();
    private static readonly object RawGate = new();
    private static readonly JsonObject Scenarios = new();
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private static readonly JsonSerializerOptions LineJsonOpts = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private static string _dataDir = "";
    private static string _evidenceDir = "";
    private static string _toolDir = "";
    private static HttpClient _client = null!;

    private static int Main(string[] args)
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
        _dataDir = Path.Combine(Path.GetTempPath(), "gtbox-qf-h2-edge3-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dataDir);
        var exit = 0;
        try
        {
            AppPaths.Initialize(_dataDir);
            if (!string.Equals(Path.GetFullPath(AppPaths.DataDir), Path.GetFullPath(_dataDir), StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("[FAIL] 测试目录隔离失败（拒绝回退真实数据目录）：" + AppPaths.DataDir);
                return 2;
            }
            _evidenceDir = args.Length > 0
                ? Path.GetFullPath(args[0])
                : Path.Combine(Directory.GetCurrentDirectory(), "tools", "quality-fixes-test", "h2-edge3", "evidence");
            Directory.CreateDirectory(_evidenceDir);
            _toolDir = Path.GetDirectoryName(_evidenceDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))!;
            _client = new HttpClient(new SocketsHttpHandler
            {
                UseProxy = false,
                PooledConnectionLifetime = TimeSpan.FromMinutes(1),
                ConnectTimeout = TimeSpan.FromSeconds(5)
            })
            { Timeout = TimeSpan.FromSeconds(30) };
            Console.WriteLine("DATA=" + _dataDir + " (isolated temp AppPaths)");
            Console.WriteLine("EVIDENCE=" + _evidenceDir);
            RunAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Check("harness", "未捕获异常", false, ex.GetType().Name + ": " + ex.Message);
            Console.WriteLine(ex);
        }
        finally
        {
            try { _client?.Dispose(); } catch { }
            try { WriteEvidenceFiles(); } catch (Exception ex) { Console.WriteLine("[WARN] 写证据失败：" + ex.Message); }
            try { if (Directory.Exists(_dataDir)) Directory.Delete(_dataDir, true); } catch { }
        }
        var passed = Results.Count(r => r.Ok);
        var total = Results.Count;
        Console.WriteLine($"SUMMARY: {passed}/{total} passed");
        exit = passed == total && total > 0 ? 0 : 1;
        return exit;
    }

    private static void Check(string scenario, string name, bool ok, string detail = "")
    {
        Results.Add((scenario, name, ok, detail));
        Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {scenario} {name}" + (detail.Length > 0 ? " | " + detail : ""));
    }

    private static async Task RunAsync()
    {
        await RunAAsync();
        await RunAServiceAsync();
        await RunBAsync();
        await RunBcacheAsync();
        await RunCAsync();
        var clientUnit = await RunClientUnitAsync();
        await RunEAsync();
        EvaluateClientUnit(clientUnit);
    }

    // ───────────────────────── A：80 请求 / 60s 滑动窗口 ─────────────────────────

    private static async Task RunAAsync()
    {
        using var fake = new FakeProvider(req => NormalReply(req));
        var settings = MakeSettings(fake, cache: false);
        var token = ServerH2Options.GenerateToken();
        using var server = NewServer(settings, token);
        var url = server.Url + H2RealtimeTranslationService.TranslatePath;
        var opts = server.H2Options;
        var defaultsOk = opts.MaxRequestsPerWindow == 80 && opts.MaxCharsPerWindow == 16000
                         && opts.WindowSeconds == 60 && opts.MaxConcurrent == 2
                         && opts.MaxRequestChars == 4000;
        Check("A", "默认阈值 80请求/16000字符/60s/MaxConcurrent=2/MaxRequestChars=4000", defaultsOk,
            $"req={opts.MaxRequestsPerWindow} chars={opts.MaxCharsPerWindow} windowSec={opts.WindowSeconds} concurrent={opts.MaxConcurrent} maxReqChars={opts.MaxRequestChars}");

        var responses = new List<(string Text, HttpResult R, long CumulativeMs)>();
        var sw = Stopwatch.StartNew();
        for (var i = 1; i <= 82; i++)
        {
            var text = $"H2 edge3 A probe {i:D3}";
            var r = await SendH2Async(url, token, text);
            var cumulative = sw.ElapsedMilliseconds;
            AddRaw("A", i, text.Length, Sha256Hex(text), r, cumulative);
            responses.Add((text, r, cumulative));
        }
        sw.Stop();
        var r1 = responses[0].R;
        var r80 = responses[79].R;
        var r81 = responses[80].R;
        var r82 = responses[81].R;
        var ra81 = r81.Header("Retry-After");
        var ra82 = r82.Header("Retry-After");
        var ra81Present = int.TryParse(ra81, out var ra81Sec) && ra81Sec >= 1;
        var ra82Present = int.TryParse(ra82, out var ra82Sec) && ra82Sec >= 1;
        var snap = fake.Snapshot();
        var h2 = server.H2Service;
        var first80Ok = responses.Take(80).All(x => x.R.Status == 200 && x.R.OkField == true && x.R.CachedField == false);
        var first80Chars = Enumerable.Range(1, 80).Sum(i => $"H2 edge3 A probe {i:D3}".Length);
        var r81Body = r81.Body;
        var r82Body = r82.Body;
        var elapsed = sw.ElapsedMilliseconds;

        Check("A", "第1–80次连续真实POST均200 ok=true cached=false", first80Ok,
            $"seq1={r1.Status}/{r1.Body} seq80={r80.Status}/{r80.Body} elapsedTo80th={responses[79].CumulativeMs}ms");
        Check("A", "第81次窗口内429 rate_limited + 带Retry-After数值，未调用provider", 
            r81.Status == 429 && r81.ErrorCode == "rate_limited" && r81.OkField == false && ra81Present,
            $"seq81 status={r81.Status} body={r81Body} Retry-After={ra81 ?? "<缺失>"} elapsed={responses[80].CumulativeMs}ms respTime={r81.ElapsedMs}ms");
        Check("A", "第82次仍429 rate_limited + 带Retry-After数值；不继续消耗额度", 
            r82.Status == 429 && r82.ErrorCode == "rate_limited" && ra82Present,
            $"seq82 status={r82.Status} body={r82Body} Retry-After={ra82 ?? "<缺失>"} elapsed={responses[81].CumulativeMs}ms respTime={r82.ElapsedMs}ms");
        // 修复前产品 bug（2026-12-21 已先报 lead，由 lead 修复 H2RealtimeTranslationService.cs:429；本 harness 未改产品）：
        // 请求数分支曾把入队时间 AtMs 当到期时间传给 RetryAfterFor，真实默认60s窗口内第81/82次返回 Retry-After=1；
        // 修复后传 AtMs + windowMs，本回归断言按 HTTP 语义应返回≈60s（59/60）。
        Check("A", "Retry-After准确性（原产品bug回归）：请求窗口最早条目约60s后过期，第81/82次应≈60s而非1s",
            ra81Sec >= 55 && ra81Sec <= 60 && ra82Sec >= 55 && ra82Sec <= 60,
            $"Retry-After81={ra81 ?? "<缺失>"} Retry-After82={ra82 ?? "<缺失>"} oldestAgeMs≈{responses[80].CumulativeMs}ms expected≈60 (H2RealtimeTranslationService.cs:429 vs :441-443/:457-461)");
        Check("A", "provider实际调用=80（≤80）；原文未重复/全部唯一命中provider", 
            snap.Count == 80 && snap.TotalSourceChars == first80Chars && snap.Requests.Count == 80,
            $"providerCount={snap.Count} providerSourceChars={snap.TotalSourceChars} expectedChars(first80)={first80Chars} snapshotCount={snap.Requests.Count}");
        Check("A", "服务计数 Accepted=80/CacheHit=0/RateLimited=2/Busy=0/UpstreamFailed=0", 
            h2.AcceptedRequests == 80 && h2.CacheHitRequests == 0 && h2.RateLimitedRequests == 2
            && h2.BusyRequests == 0 && h2.UpstreamFailedRequests == 0 && h2.CancelledRequests == 0,
            $"accepted={h2.AcceptedRequests} cacheHits={h2.CacheHitRequests} rateLimited={h2.RateLimitedRequests} busy={h2.BusyRequests} upstreamFailed={h2.UpstreamFailedRequests} serverRequestCount={server.RequestCount}");
        Check("A", "81/82次拒绝均发生在真实60s窗口内（总耗时<60000ms）", elapsed < 60000 && responses[80].CumulativeMs < 60000,
            $"elapsedAll={elapsed}ms elapsedTo81st={responses[80].CumulativeMs}ms window={opts.WindowSeconds}s requestCountTotal={server.RequestCount}");

        Scenarios["A"] = new JsonObject
        {
            ["defaults"] = new JsonObject
            {
                ["MaxRequestsPerWindow"] = opts.MaxRequestsPerWindow, ["MaxCharsPerWindow"] = opts.MaxCharsPerWindow,
                ["WindowSeconds"] = opts.WindowSeconds, ["MaxConcurrent"] = opts.MaxConcurrent, ["MaxRequestChars"] = opts.MaxRequestChars
            },
            ["requestsTotal"] = responses.Count,
            ["statuses"] = new JsonArray(responses.Select(x => (JsonNode?)x.R.Status).ToArray()),
            ["elapsedMs"] = elapsed,
            ["elapsedTo81stMs"] = responses[80].CumulativeMs,
            ["seq1Body"] = r1.Body, ["seq80Body"] = r80.Body, ["seq81Body"] = r81Body, ["seq82Body"] = r82Body,
            ["seq81RetryAfter"] = ra81, ["seq82RetryAfter"] = ra82,
            ["seq81ElapsedMs"] = r81.ElapsedMs, ["seq82ElapsedMs"] = r82.ElapsedMs,
            ["providerCount"] = snap.Count, ["providerSourceChars"] = snap.TotalSourceChars,
            ["h2Counters"] = CountersJson(server),
            ["raw"] = "evidence/http-raw.jsonl scenario=A (82条：含status/body/Retry-After/elapsedMs)"
        };
    }

    // ───────────────────────── B：16000 字符滑动窗口 ─────────────────────────

    /// <summary>直接协议无关服务层复验 A（绕过 HTTP/LocalTranslationServer，验证 lead 修复后的 Retry-After 计算）。</summary>
    private static async Task RunAServiceAsync()
    {
        var settings = AppSettings.CreateDefault();
        var opts = new ServerH2Options { Enabled = true, Token = ServerH2Options.GenerateToken() };
        var calls = 0;
        var svc = new H2RealtimeTranslationService(settings, (text, _) =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult(new LocalTranslationServer.ServerTranslationResult(true, "【译】" + text, "", 1, 1, 2)
            {
                Attempts = 1, BilledPromptTokens = 1, BilledCompletionTokens = 1, BilledTotalTokens = 2, BilledRequests = 1
            });
        }, opts);
        var lines = new List<string>();
        var statuses = new List<int>();
        var sw = Stopwatch.StartNew();
        H2HttpResponse? r81 = null;
        string? ra81 = null;
        var i81CumulativeMs = 0L;
        for (var i = 1; i <= 81; i++)
        {
            var text = $"H2 edge3 A-service probe {i:D3}";
            var swOne = Stopwatch.StartNew();
            var r = await svc.HandleAsync(new H2HttpRequest("POST", PageOrigin, opts.Token, "application/json", TextBody(text)));
            swOne.Stop();
            var cumulative = sw.ElapsedMilliseconds;
            statuses.Add(r.Status);
            var ra = r.Headers is not null && r.Headers.TryGetValue("Retry-After", out var rv) ? rv : null;
            if (i == 81) { r81 = r; ra81 = ra; i81CumulativeMs = cumulative; }
            lines.Add(new JsonObject
            {
                ["seq"] = i, ["status"] = r.Status, ["retryAfter"] = ra, ["body"] = r.Body,
                ["elapsedMs"] = swOne.ElapsedMilliseconds, ["cumulativeMs"] = cumulative
            }.ToJsonString(LineJsonOpts));
        }
        sw.Stop();
        File.WriteAllLines(Path.Combine(_evidenceDir, "service-layer-retry-after.jsonl"), lines, new UTF8Encoding(false));
        var first80Ok = statuses.Take(80).All(s => s == 200);
        var raOk = int.TryParse(ra81, out var raSec) && raSec >= 59 && raSec <= 60;
        var i81Ok = r81 is not null && r81.Status == 429 && r81.Body.Contains("\"rate_limited\"", StringComparison.Ordinal) && raOk;
        Check("A-service", "直接 H2RealtimeTranslationService.HandleAsync 第1–80次200，第81次429 rate_limited + Retry-After≈59–60（修复后复验）",
            first80Ok && i81Ok && calls == 80 && svc.AcceptedRequests == 80 && svc.RateLimitedRequests == 1,
            $"first80All200={first80Ok} i81 status={r81?.Status} body={r81?.Body} Retry-After={ra81 ?? "<缺失>"} expected=59或60 cumulativeMs={i81CumulativeMs} delegateCalls={calls} accepted={svc.AcceptedRequests} rateLimited={svc.RateLimitedRequests}");
        Scenarios["A-service"] = new JsonObject
        {
            ["statuses"] = new JsonArray(statuses.Select(s => (JsonNode?)s).ToArray()),
            ["i81Status"] = r81?.Status, ["i81Body"] = r81?.Body, ["i81RetryAfter"] = ra81, ["i81CumulativeMs"] = i81CumulativeMs,
            ["delegateCalls"] = calls, ["accepted"] = svc.AcceptedRequests, ["rateLimited"] = svc.RateLimitedRequests,
            ["raw"] = "evidence/service-layer-retry-after.jsonl (81条，无token)"
        };
    }

    private static string MakeFixedText(string prefix, int totalChars)
    {
        if (prefix.Length >= totalChars) return prefix[..totalChars];
        return prefix + new string('境', totalChars - prefix.Length);
    }

    private static async Task RunBAsync()
    {
        using var fake = new FakeProvider(req => NormalReply(req));
        var settings = MakeSettings(fake, cache: false);
        var token = ServerH2Options.GenerateToken();
        using var server = NewServer(settings, token);
        var url = server.Url + H2RealtimeTranslationService.TranslatePath;
        var texts = Enumerable.Range(0, 55).Select(i => MakeFixedText($"H2B{i:D3}:", 300)).ToArray();
        if (texts.Any(t => t.Length != 300)) throw new InvalidOperationException("B 测试文本长度非300");
        var responses = new List<(string Text, HttpResult R, long CumulativeMs)>();
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < 54; i++)
        {
            var text = texts[i];
            var r = await SendH2Async(url, token, text);
            var cumulative = sw.ElapsedMilliseconds;
            AddRaw("B", i + 1, text.Length, Sha256Hex(text), r, cumulative);
            responses.Add((text, r, cumulative));
        }
        sw.Stop();
        var r53 = responses[52].R;
        var r54 = responses[53].R;
        var ra54 = r54.Header("Retry-After");
        var ra54Ok = int.TryParse(ra54, out var ra54Sec) && ra54Sec >= 1 && ra54Sec <= 60;
        var snap = fake.Snapshot();
        var h2 = server.H2Service;
        var first53Ok = responses.Take(53).All(x => x.R.Status == 200 && x.R.OkField == true && x.R.CachedField == false);
        var originalExact = snap.Requests.Count == 53
                            && snap.Requests.Select((rec, idx) => rec.SourceChars == 300 && rec.Sha256 == Sha256Hex(texts[idx])).All(x => x);
        var elapsed = sw.ElapsedMilliseconds;

        Check("B", "第1–53次×300字符均200 ok=true cached=false（窗口字符15900，请求数53≤80）", first53Ok,
            $"statuses[1..53]={(first53Ok ? "all200" : "hasNon200")} req53={r53.Status}/{r53.Body} elapsedTo53rd={responses[52].CumulativeMs}ms");
        Check("B", "第54次×300字符（15900+300=16200>16000，请求数54≤80）→429 rate_limited + Retry-After(1..60)",
            r54.Status == 429 && r54.ErrorCode == "rate_limited" && r54.OkField == false && ra54Ok,
            $"seq54 status={r54.Status} body={r54.Body} Retry-After={ra54 ?? "<缺失>"} textChars={texts[53].Length} elapsed={responses[53].CumulativeMs}ms respTime={r54.ElapsedMs}ms");
        Check("B", "实际provider计费原文字符=15900≤16000，恰好53次调用（第54条未到provider）",
            snap.Count == 53 && snap.TotalSourceChars == 15900 && snap.TotalSourceChars <= 16000,
            $"providerCount={snap.Count} providerSourceChars={snap.TotalSourceChars} wouldBeIfAdmitted={snap.TotalSourceChars + 300} limit=16000");
        Check("B", "原文完整：53条provider收到的原文均300 UTF-16字符且SHA-256逐条与发送原文一致",
            originalExact,
            $"recordCount={snap.Requests.Count} all300={snap.Requests.All(x => x.SourceChars == 300)} hashMatch={originalExact} firstHash={snap.Requests.FirstOrDefault()?.Sha256?[..12]} lastHash={snap.Requests.LastOrDefault()?.Sha256?[..12]}");
        Check("B", "服务计数 Accepted=53/CacheHit=0/RateLimited=1/UpstreamFailed=0，总耗时<60000ms",
            h2.AcceptedRequests == 53 && h2.CacheHitRequests == 0 && h2.RateLimitedRequests == 1
            && h2.BusyRequests == 0 && h2.UpstreamFailedRequests == 0 && elapsed < 60000 && server.RequestCount == 54,
            $"accepted={h2.AcceptedRequests} cacheHits={h2.CacheHitRequests} rateLimited={h2.RateLimitedRequests} busy={h2.BusyRequests} upstreamFailed={h2.UpstreamFailedRequests} elapsed={elapsed}ms serverRequests={server.RequestCount}");

        Scenarios["B"] = new JsonObject
        {
            ["textCharsPerRequest"] = 300, ["requestsTotal"] = responses.Count,
            ["statuses"] = new JsonArray(responses.Select(x => (JsonNode?)x.R.Status).ToArray()),
            ["elapsedMs"] = elapsed, ["elapsedTo54thMs"] = responses[53].CumulativeMs,
            ["seq53Body"] = r53.Body, ["seq54Body"] = r54.Body, ["seq54RetryAfter"] = ra54, ["seq54ElapsedMs"] = r54.ElapsedMs,
            ["providerCount"] = snap.Count, ["providerSourceChars"] = snap.TotalSourceChars,
            ["wouldBeCharsIfAdmitted"] = snap.TotalSourceChars + 300,
            ["providerAll300"] = snap.Requests.All(x => x.SourceChars == 300),
            ["providerHashesMatchSent"] = originalExact,
            ["providerSourceSha256"] = new JsonArray(snap.Requests.Select(x => (JsonNode?)x.Sha256).ToArray()),
            ["sentSha256"] = new JsonArray(texts.Take(53).Select(t => (JsonNode?)Sha256Hex(t)).ToArray()),
            ["h2Counters"] = CountersJson(server),
            ["raw"] = "evidence/http-raw.jsonl scenario=B (54条；响应体含译文；原文SHA-256在本对象)"
        };
    }

    private static async Task RunBcacheAsync()
    {
        using var fake = new FakeProvider(req => NormalReply(req));
        var settings = MakeSettings(fake, cache: true);
        var token = ServerH2Options.GenerateToken();
        using var server = NewServer(settings, token);
        var url = server.Url + H2RealtimeTranslationService.TranslatePath;
        var text = MakeFixedText("H2Bcache:", 300);
        var sw = Stopwatch.StartNew();
        var r1 = await SendH2Async(url, token, text);
        var c1 = sw.ElapsedMilliseconds;
        AddRaw("B-cache", 1, text.Length, Sha256Hex(text), r1, c1);
        var r2 = await SendH2Async(url, token, text);
        var c2 = sw.ElapsedMilliseconds;
        AddRaw("B-cache", 2, text.Length, Sha256Hex(text), r2, c2);
        sw.Stop();
        var snap = fake.Snapshot();
        var h2 = server.H2Service;
        var usage2 = r2.Json()?["usage"];
        var usageZero = usage2 is JsonObject u && JLong(u, "prompt_tokens") == 0 && JLong(u, "completion_tokens") == 0 && JLong(u, "total_tokens") == 0;
        var expectedTranslation = "【译】" + text[..20];
        var textOk = r1.Json()?["text"]?.GetValue<string>() == expectedTranslation && r2.Json()?["text"]?.GetValue<string>() == expectedTranslation;
        var ok = r1.Status == 200 && r1.CachedField == false && r2.Status == 200 && r2.CachedField == true
                 && usageZero && textOk && snap.Count == 1 && snap.TotalSourceChars == 300
                 && h2.AcceptedRequests == 1 && h2.CacheHitRequests == 1 && h2.RateLimitedRequests == 0 && server.CacheHits == 1;
        Check("B-cache", "缓存命中语义：同300字符两次POST → 第1次cached=false/provider=1；第2次cached=true/usage全0/不调用provider；原文→译文一致",
            ok,
            $"r1 status={r1.Status} cached={r1.CachedField} r2 status={r2.Status} cached={r2.CachedField} r2usage={usage2?.ToJsonString() ?? "null"} providerCount={snap.Count} providerChars={snap.TotalSourceChars} accepted={h2.AcceptedRequests} h2CacheHits={h2.CacheHitRequests} serverCacheHits={server.CacheHits} elapsedMs={sw.ElapsedMilliseconds}");
        Scenarios["B-cache"] = new JsonObject
        {
            ["r1Status"] = r1.Status, ["r1Cached"] = r1.CachedField, ["r2Status"] = r2.Status, ["r2Cached"] = r2.CachedField,
            ["r2Usage"] = usage2?.DeepClone(), ["providerCount"] = snap.Count, ["providerSourceChars"] = snap.TotalSourceChars,
            ["h2Counters"] = CountersJson(server), ["serverCacheHits"] = server.CacheHits, ["elapsedMs"] = sw.ElapsedMilliseconds
        };
    }

    // ───────────────────────── C：MaxConcurrent=2 busy 503；服务端无排队 ─────────────────────────

    private static async Task RunCAsync()
    {
        using var fake = new FakeProvider(req => { var r = NormalReply(req); r.DelayMs = 1000; return r; });
        var settings = MakeSettings(fake, cache: false);
        var token = ServerH2Options.GenerateToken();
        using var server = NewServer(settings, token);
        var url = server.Url + H2RealtimeTranslationService.TranslatePath;
        var text1 = "H2 edge3 C alpha in flight";
        var text2 = "H2 edge3 C bravo in flight";
        var text3 = "H2 edge3 C charlie third busy";
        var text4 = "H2 edge3 C delta fourth busy";
        var text5 = "H2 edge3 C echo recovery";
        var total = Stopwatch.StartNew();
        var t1 = SendH2Async(url, token, text1);
        var got1 = await WaitUntilAsync(() => fake.Count >= 1, 2500);
        var t2 = SendH2Async(url, token, text2);
        var got2 = await WaitUntilAsync(() => fake.Count >= 2, 2500);
        var sw3 = Stopwatch.StartNew();
        var r3 = await SendH2Async(url, token, text3);
        sw3.Stop();
        var inFlightAtThirdReject = !t1.IsCompleted && !t2.IsCompleted;
        var r4 = await SendH2Async(url, token, text4);
        var inFlightAtFourthReject = !t1.IsCompleted && !t2.IsCompleted;
        var providerCountWhileBusy = fake.Count;
        var r1 = await t1;
        var r2 = await t2;
        var r5 = await SendH2Async(url, token, text5);
        total.Stop();
        AddRaw("C", 1, text1.Length, Sha256Hex(text1), r1, null);
        AddRaw("C", 2, text2.Length, Sha256Hex(text2), r2, null);
        AddRaw("C", 3, text3.Length, Sha256Hex(text3), r3, null);
        AddRaw("C", 4, text4.Length, Sha256Hex(text4), r4, null);
        AddRaw("C", 5, text5.Length, Sha256Hex(text5), r5, null);
        var snap = fake.Snapshot();
        var h2 = server.H2Service;
        var ra3 = r3.Header("Retry-After");
        var ra4 = r4.Header("Retry-After");
        var thirdOk = got1 && got2 && inFlightAtThirdReject && providerCountWhileBusy == 2 && r3.Status == 503 && r3.ErrorCode == "busy"
                      && r3.OkField == false && ra3 == "1" && r3.ElapsedMs < 500;
        Check("C", "2个在途（provider延迟1000ms）时第3个立即503 busy（Retry-After=1，body ok=false/error=busy，未排队）",
            thirdOk,
            $"got1={got1} got2={got2} inFlightAtReject={inFlightAtThirdReject} seq3 status={r3.Status} body={r3.Body} Retry-After={ra3 ?? "<缺失>"} elapsedMs={r3.ElapsedMs} providerCountAtReject={providerCountWhileBusy}");
        Check("C", "第4个并发请求（2仍在途）同样立即503 busy（服务端不排队，无maxQueue）",
            inFlightAtFourthReject && r4.Status == 503 && r4.ErrorCode == "busy" && ra4 == "1" && r4.ElapsedMs < 500,
            $"inFlightAtReject={inFlightAtFourthReject} seq4 status={r4.Status} body={r4.Body} Retry-After={ra4 ?? "<缺失>"} elapsedMs={r4.ElapsedMs} providerCountWhileBusy={providerCountWhileBusy}");
        Check("C", "2个在途请求均200完成；完成后新请求恢复200 ok=true（provider第3次调用）",
            r1.Status == 200 && r1.OkField == true && r2.Status == 200 && r2.OkField == true
            && r5.Status == 200 && r5.OkField == true && r5.Json()?["text"]?.GetValue<string>() == "【译】" + text5,
            $"seq1 status={r1.Status} elapsedMs={r1.ElapsedMs} seq2 status={r2.Status} elapsedMs={r2.ElapsedMs} seq5 status={r5.Status} elapsedMs={r5.ElapsedMs} body={r5.Body} totalElapsedMs={total.ElapsedMilliseconds}");
        Check("C", "provider计数=3（busy拒绝未调用provider）；服务计数 Accepted=3/Busy=2/RateLimited=0/CacheHit=0/UpstreamFailed=0",
            snap.Count == 3 && h2.AcceptedRequests == 3 && h2.BusyRequests == 2 && h2.RateLimitedRequests == 0
            && h2.CacheHitRequests == 0 && h2.UpstreamFailedRequests == 0 && server.RequestCount == 5,
            $"providerCount={snap.Count} providerChars={snap.TotalSourceChars} accepted={h2.AcceptedRequests} busy={h2.BusyRequests} rateLimited={h2.RateLimitedRequests} cacheHits={h2.CacheHitRequests} upstreamFailed={h2.UpstreamFailedRequests} serverRequests={server.RequestCount} totalElapsedMs={total.ElapsedMilliseconds}");

        Scenarios["C"] = new JsonObject
        {
            ["delayMs"] = 1000, ["totalElapsedMs"] = total.ElapsedMilliseconds,
            ["seq1"] = new JsonObject { ["status"] = r1.Status, ["elapsedMs"] = r1.ElapsedMs, ["body"] = r1.Body },
            ["seq2"] = new JsonObject { ["status"] = r2.Status, ["elapsedMs"] = r2.ElapsedMs, ["body"] = r2.Body },
            ["seq3_busy"] = new JsonObject { ["status"] = r3.Status, ["elapsedMs"] = r3.ElapsedMs, ["body"] = r3.Body, ["retryAfter"] = ra3, ["inFlightAtReject"] = inFlightAtThirdReject },
            ["seq4_busy"] = new JsonObject { ["status"] = r4.Status, ["elapsedMs"] = r4.ElapsedMs, ["body"] = r4.Body, ["retryAfter"] = ra4, ["inFlightAtReject"] = inFlightAtFourthReject },
            ["seq5_recovery"] = new JsonObject { ["status"] = r5.Status, ["elapsedMs"] = r5.ElapsedMs, ["body"] = r5.Body },
            ["providerCount"] = snap.Count, ["providerSourceChars"] = snap.TotalSourceChars,
            ["h2Counters"] = CountersJson(server), ["serverRequestCount"] = server.RequestCount,
            ["raw"] = "evidence/http-raw.jsonl scenario=C (5条)"
        };
    }

    // ───────────────────────── 客户端桥（真实 BuildScript 输出在 Node vm 中执行） ─────────────────────────

    private static async Task<JsonObject> RunClientUnitAsync()
    {
        var token = ServerH2Options.GenerateToken();
        var scenarios = new JsonArray();
        void Add(string name, Action<ClientH2Options> configure)
        {
            var o = new ClientH2Options
            {
                Enabled = true, AutoInstall = true,
                Endpoint = "http://127.0.0.1:9/h2/translate", // 仅通过校验，mock fetch 不会真实连接
                Token = token
            };
            configure(o);
            scenarios.Add(new JsonObject { ["name"] = name, ["script"] = H2RealtimeBridge.BuildScript(o) });
        }
        Add("rateLimited429", _ => { });
        Add("queueInFlight2", o => { o.MaxInFlight = 2; o.AbortStale = false; });
        Add("queueDefault1", o => { o.AbortStale = false; });
        Add("abortStale", _ => { });
        var input = new JsonObject
        {
            ["mode"] = "clientUnit",
            ["origin"] = PageOrigin,
            ["scenarios"] = scenarios
        };
        return await RunNodeAsync(input, "client-results.json");
    }

    private static void EvaluateClientUnit(JsonObject nodeOut)
    {
        var byName = new Dictionary<string, JsonObject>();
        if (nodeOut["results"] is JsonArray arr)
            foreach (var item in arr)
                if (item is JsonObject o && o["name"]?.GetValue<string>() is { } n) byName[n] = o;

        JsonObject? Get(string n) { byName.TryGetValue(n, out var o); return o; }
        string Failed(JsonObject o)
        {
            if (o["checks"] is not JsonObject ch) return "checks缺失";
            var bad = ch.Where(kv => kv.Value is null || !kv.Value.GetValue<bool>()).Select(kv => kv.Key).ToArray();
            return bad.Length == 0 ? "allChecks=true" : "failedChecks=" + string.Join(",", bad);
        }

        // A-client：429 rate_limited 客户端语义
        {
            var o = Get("rateLimited429");
            var after429 = o?["after429"] as JsonObject;
            var afterSecond = o?["afterSecond"] as JsonObject;
            var pass = o is not null && JBool(o, "ok")
                       && after429 is not null && JBool(after429, "serverBudgetExhausted") && JLong(after429, "blockedBudget") == 1
                       && JLong(after429, "failures") == 0 && after429["lastError"]?.GetValue<string>() == "budget_exhausted"
                       && afterSecond is not null && JLong(afterSecond, "requestsSent") == 1 && JLong(afterSecond, "queued") == 1;
            Check("A-client", "客户端语义：429 rate_limited → serverBudgetExhausted=true/blockedBudget=1/lastError=budget_exhausted/failures=0；后续新原文不发请求",
                pass,
                (o is null ? "结果缺失" : $"{Failed(o)}; after429={StatsText(after429, "serverBudgetExhausted", "blockedBudget", "failures", "lastError", "requestsSent")}; afterSecondNewMessage={StatsText(afterSecond, "requestsSent", "queued", "blockedBudget", "serverBudgetExhausted")}; httpCalls={o["httpStatuses"]?.ToJsonString()}") );
            Scenarios["A-client"] = o?.DeepClone() ?? new JsonObject { ["missing"] = true };
        }

        // D：客户端 maxQueue=4（2在途+4排队→第7条；默认 MaxInFlight=1 时 1在途+4排队→第6条）
        {
            var o = Get("queueInFlight2");
            var before = o?["beforeBurst"] as JsonObject;
            var afterFour = o?["afterFourQueued"] as JsonObject;
            var afterSeven = o?["afterSeventh"] as JsonObject;
            var fin = o?["finalStats"] as JsonObject;
            var fetchTexts = o?["fetchTexts"] as JsonArray;
            var pass = o is not null && JBool(o, "ok")
                       && before is not null && JLong(before, "requestsInFlight") == 2 && JLong(before, "requestsSent") == 2
                       && afterFour is not null && JLong(afterFour, "requestsInFlight") == 2 && JLong(afterFour, "queued") == 6 && JLong(afterFour, "blockedQueue") == 0
                       && afterSeven is not null && JLong(afterSeven, "blockedQueue") == 1 && JLong(afterSeven, "queued") == 6
                       && JLong(afterSeven, "requestsSent") == 2 && JLong(afterSeven, "requestsInFlight") == 2
                       && fin is not null && JLong(fin, "requestsSent") == 6 && JLong(fin, "queued") == 6 && JLong(fin, "responsesOk") == 6 && JLong(fin, "cacheSize") == 6
                       && fetchTexts is not null && fetchTexts.Count == 6;
            Check("D", "客户端桥 maxQueue=4（显式 MaxInFlight=2, AbortStale=false；其余默认）：2在途+4排队时第7条 blockedQueue=1，未入队/未发送",
                pass,
                (o is null ? "结果缺失" : $"{Failed(o)}; beforeBurst={StatsText(before, "requestsInFlight", "requestsSent", "queued", "blockedQueue")}; afterFourQueued={StatsText(afterFour, "requestsInFlight", "requestsSent", "queued", "blockedQueue", "dedupeHits")}; afterSeventh={StatsText(afterSeven, "requestsInFlight", "requestsSent", "queued", "blockedQueue", "dedupeHits")}; final={StatsText(fin, "requestsSent", "queued", "responsesOk", "cacheSize", "blockedQueue", "dedupeHits")}; fetchCount={fetchTexts?.Count}; cfg={o["cfg"]?.ToJsonString()}") );

            var od = Get("queueDefault1");
            var beforeSixth = od?["beforeSixth"] as JsonObject;
            var afterSixth = od?["afterSixth"] as JsonObject;
            var fin1 = od?["finalStats"] as JsonObject;
            var ft1 = od?["fetchTexts"] as JsonArray;
            var passDefault = od is not null && JBool(od, "ok")
                              && beforeSixth is not null && JLong(beforeSixth, "requestsInFlight") == 1 && JLong(beforeSixth, "requestsSent") == 1 && JLong(beforeSixth, "queued") == 5 && JLong(beforeSixth, "blockedQueue") == 0
                              && afterSixth is not null && JLong(afterSixth, "blockedQueue") == 1 && JLong(afterSixth, "queued") == 5 && JLong(afterSixth, "requestsSent") == 1
                              && fin1 is not null && JLong(fin1, "requestsSent") == 5 && JLong(fin1, "queued") == 5 && JLong(fin1, "responsesOk") == 5 && JLong(fin1, "blockedQueue") == 1
                              && ft1 is not null && ft1.Count == 5;
            Check("D", "客户端桥默认 MaxInFlight=1 + AbortStale=false：1在途+4排队时第6条 blockedQueue=1（默认队列上限另证；默认AbortStale=true时新消息会先取消旧在途/排队）",
                passDefault,
                (od is null ? "结果缺失" : $"{Failed(od)}; beforeSixth={StatsText(beforeSixth, "requestsInFlight", "requestsSent", "queued", "blockedQueue")}; afterSixth={StatsText(afterSixth, "requestsInFlight", "requestsSent", "queued", "blockedQueue")}; final={StatsText(fin1, "requestsSent", "queued", "responsesOk", "blockedQueue")}; fetchCount={ft1?.Count}; cfg={od["cfg"]?.ToJsonString()}") );
            Scenarios["D"] = new JsonObject
            {
                ["queueInFlight2"] = o?.DeepClone(), ["queueDefault1"] = od?.DeepClone(),
                ["note"] = "maxQueue 位于客户端 H2RealtimeBridge.cs:74,450；服务端无队列（H2RealtimeTranslationService.cs:37,446-450），见 C。AbortStale=true(默认) 时新消息先 abortOthers 取消旧请求/队列，故累积到2在途+4排队需显式 AbortStale=false。"
            };
        }

        // F1：dedupeHits
        {
            var o = Get("queueInFlight2");
            var d1 = o?["afterDedupeInflight"] as JsonObject;
            var d2 = o?["afterDedupeQueued"] as JsonObject;
            var fin = o?["finalStats"] as JsonObject;
            var pass = d1 is not null && JLong(d1, "dedupeHits") == 1 && JLong(d1, "queued") == 2 && JLong(d1, "requestsSent") == 2
                       && d2 is not null && JLong(d2, "dedupeHits") == 2 && JLong(d2, "queued") == 6 && JLong(d2, "requestsSent") == 2
                       && fin is not null && JLong(fin, "requestsSent") == 6 && JLong(fin, "dedupeHits") == 2;
            Check("F", "F1 dedupeHits：同原文已在途/已排队时再次显示 → dedupeHits 1→2，不发新请求、不重复入队（fetch仍2，最终仍6次）",
                pass,
                $"afterInflightDedupe={StatsText(d1, "dedupeHits", "queued", "requestsSent", "requestsInFlight")}; afterQueuedDedupe={StatsText(d2, "dedupeHits", "queued", "requestsSent", "requestsInFlight")}; final={StatsText(fin, "requestsSent", "queued", "dedupeHits")}");
        }

        // F2：abortStale
        {
            var o = Get("abortStale");
            var after = o?["afterAbort"] as JsonObject;
            var fin = o?["finalStats"] as JsonObject;
            var fetchTexts = o?["fetchTexts"] as JsonArray;
            var pass = o is not null && JBool(o, "ok")
                       && after is not null && JLong(after, "aborts") == 2 && JLong(after, "requestsSent") == 1 && JLong(after, "requestsInFlight") == 0
                       && fin is not null && JLong(fin, "aborts") == 2 && JLong(fin, "requestsSent") == 2 && JLong(fin, "responsesOk") == 1 && JLong(fin, "applied") == 1 && JLong(fin, "failures") == 0 && JLong(fin, "timeouts") == 0 && JLong(fin, "staleResponses") == 0
                       && fetchTexts is not null && fetchTexts.Count == 2
                       && fetchTexts[0]?.GetValue<string>().Contains("alpha") == true && fetchTexts[1]?.GetValue<string>().Contains("charlie") == true;
            Check("F", "F2 abortStale：新消息到来取消旧在途并移除旧排队（A在途被abort、B排队被移除、仅C发送并回填；aborts=2/failures=0/staleResponses=0）",
                pass,
                (o is null ? "结果缺失" : $"{Failed(o)}; afterAbort={StatsText(after, "aborts", "requestsSent", "requestsInFlight", "queued")}; final={StatsText(fin, "aborts", "requestsSent", "responsesOk", "applied", "failures", "timeouts", "staleResponses")}; callAborted={o["callAborted"]?.ToJsonString()}; windowText={o["windowText"]?.ToString()}") );
        }
    }

    // ───────────────────────── E：provider失败一次 → 客户端 failureCooldownMs=15000 → 恢复 ─────────────────────────

    private static async Task RunEAsync()
    {
        using var fake = new FakeProvider(req =>
        {
            if (req.Seq == 1)
                return new FakeReply { Status = 500, Body = "{\"error\":{\"message\":\"edge3 synthetic provider failure\"}}" };
            return NormalReply(req);
        });
        var settings = MakeSettings(fake, cache: false);
        var token = ServerH2Options.GenerateToken();
        using var server = NewServer(settings, token);
        var endpoint = server.Url + H2RealtimeTranslationService.TranslatePath;
        var clientOpts = new ClientH2Options
        {
            Enabled = true, AutoInstall = true, Endpoint = endpoint, Token = token
        };
        // 默认 FailureCooldownMs=15000、MinIntervalMs=250、MaxInFlight=1、MaxQueue=4、AbortStale=true 全部保持默认。
        if (clientOpts.FailureCooldownMs != 15000 || clientOpts.MinIntervalMs != 250 || clientOpts.MaxInFlight != 1 || clientOpts.MaxQueue != 4 || !clientOpts.AbortStale)
            throw new InvalidOperationException("客户端默认值与本任务预期不符");
        var script = H2RealtimeBridge.BuildScript(clientOpts);
        var input = new JsonObject
        {
            ["mode"] = "failureCooldown",
            ["script"] = script,
            ["origin"] = PageOrigin,
            ["cooldownWaitMs"] = 15400
        };
        var nodeOut = await RunNodeAsync(input, "client-failure-cooldown.json");
        var e = (nodeOut["results"] as JsonArray)?.FirstOrDefault()?.AsObject();
        if (e is null)
        {
            Check("E", "Node failureCooldown 结果存在", false, "client-failure-cooldown.json 缺少 results[0]");
            Scenarios["E"] = new JsonObject { ["node"] = nodeOut.DeepClone() };
            return;
        }
        var cfg = e["cfg"] as JsonObject;
        var checks = e["checks"] as JsonObject;
        var afterFirst = e["afterFirst"] as JsonObject;
        var afterSame = e["afterSameKey"] as JsonObject;
        var afterOther = e["afterOtherKey"] as JsonObject;
        var finalStats = e["finalStats"] as JsonObject;
        var httpLog = e["httpLog"] as JsonArray;
        var snap = fake.Snapshot();
        var h2 = server.H2Service;
        var waitMs = JLong(e, "waitElapsedFromFailureDetectedMs");
        string FailedOf(JsonObject? o)
        {
            if (o?["checks"] is not JsonObject ch) return "checks缺失";
            var bad = ch.Where(kv => kv.Value is null || !kv.Value.GetValue<bool>()).Select(kv => kv.Key).ToArray();
            return bad.Length == 0 ? "allChecks=true" : "failedChecks=" + string.Join(",", bad);
        }
        var h1 = httpLog is { Count: >= 1 } ? httpLog[0] as JsonObject : null;
        var h2r = httpLog is { Count: >= 2 } ? httpLog[1] as JsonObject : null;
        var h3 = httpLog is { Count: >= 3 } ? httpLog[2] as JsonObject : null;

        Check("E", "默认 failureCooldownMs=15000、MinIntervalMs=250、MaxInFlight=1、MaxQueue=4、AbortStale=true",
            cfg is not null && JLong(cfg, "failureCooldownMs") == 15000 && JLong(cfg, "minIntervalMs") == 250 && JLong(cfg, "maxInFlight") == 1 && JLong(cfg, "maxQueue") == 4 && JBool(cfg, "abortStale"),
            $"cfg={cfg?.ToJsonString()}");
        Check("E", "首次原文：假provider返回500一次 → HTTP 502 translation_failed；客户端 failures=1/lastError=502:translation_failed；原文保留、无缓存、无自动重试",
            e is not null && h1 is not null && JLong(h1, "status") == 502 && (h1["body"]?["error"]?.GetValue<string>() == "translation_failed")
            && afterFirst is not null && JLong(afterFirst, "failures") == 1 && JLong(afterFirst, "requestsSent") == 1 && afterFirst["lastError"]?.GetValue<string>() == "502:translation_failed"
            && JBool(checks, "first_failure_keeps_original") && JBool(checks, "no_auto_retry_600ms"),
            $"httpLog[0]=status:{h1?["status"]} body:{h1?["body"]?.ToJsonString()}; afterFirst={StatsText(afterFirst, "failures", "requestsSent", "lastError", "responsesOk", "cacheSize")}; original={e["immediateA"]?.ToString()}; after600ms={StatsText(e["afterNoRetryWindow"] as JsonObject, "failures", "requestsSent")}; {FailedOf(e)}");
        Check("E", "冷却期内（首次失败后约<1s）同原文再次显示 → failedDedupe=1，不产生新HTTP/provider调用，原文保留",
            afterSame is not null && JLong(afterSame, "failedDedupe") == 1 && JLong(afterSame, "requestsSent") == 1 && JLong(afterSame, "queued") == 1
            && JLong(afterSame, "failures") == 1 && JBool(checks, "same_key_no_http") && JBool(checks, "same_key_keeps_original"),
            $"httpLogCount={httpLog?.Count} afterSameKey={StatsText(afterSame, "failedDedupe", "requestsSent", "queued", "failures", "lastError")}; windowText={e["sameKeyText"]?.ToString()}");
        Check("E", "冷却按原文key隔离：期间不同原文可发送并成功（HTTP第2次200，provider第2次调用），只回填不同原文",
            h2r is not null && JLong(h2r, "status") == 200 && afterOther is not null && JLong(afterOther, "responsesOk") == 1 && JLong(afterOther, "applied") == 1
            && JLong(afterOther, "failedDedupe") == 1 && e["otherKeyText"]?.GetValue<string>() == "【译】H2 edge3 cooldown beta line",
            $"httpLog[1]=status:{h2r?["status"]} body:{h2r?["body"]?.ToJsonString()}; afterOtherKey={StatsText(afterOther, "responsesOk", "applied", "failedDedupe", "requestsSent")}; windowText={e["otherKeyText"]?.ToString()}");
        Check("E", "等待≥15000ms（真实默认窗口，无时钟注入）后同原文恢复：产生第3次HTTP 200 → 回填译文，缓存命中语义正确",
            waitMs >= 15000 && h3 is not null && JLong(h3, "status") == 200 && e["finalText"]?.GetValue<string>() == "【译】H2 edge3 cooldown alpha line"
            && finalStats is not null && JLong(finalStats, "requestsSent") == 3 && JLong(finalStats, "responsesOk") == 2 && JLong(finalStats, "applied") == 2 && JLong(finalStats, "cacheHits") == 2 && JLong(finalStats, "cacheSize") == 2,
            $"waitElapsedFromFailureDetectedMs={waitMs} (>=15000); httpLog[2]=status:{h3?["status"]} body:{h3?["body"]?.ToJsonString()}; finalStats={StatsText(finalStats, "requestsSent", "queued", "responsesOk", "applied", "cacheHits", "cacheSize", "failures", "failedDedupe", "aborts", "timeouts", "staleResponses")}; finalText={e["finalText"]?.ToString()}; {FailedOf(e)}");
        Check("E", "真实provider计数=3（首败1+B成功1+A恢复1）；服务端计数 RequestCount=3/Accepted=2/UpstreamFailed=1/CacheHit=0/RateLimited=0/Busy=0；服务端无冷却（冷却在客户端key维度）",
            snap.Count == 3 && server.RequestCount == 3 && h2.AcceptedRequests == 2 && h2.UpstreamFailedRequests == 1
            && h2.CacheHitRequests == 0 && h2.RateLimitedRequests == 0 && h2.BusyRequests == 0 && h2.CancelledRequests == 0,
            $"providerCount={snap.Count} providerChars={snap.TotalSourceChars} providerSeqChars=[{string.Join(",", snap.Requests.Select(x => x.SourceChars))}]; server.RequestCount={server.RequestCount}; h2Counters={CountersJson(server).ToJsonString()}; httpLogStatuses=[{string.Join(",", httpLog?.Select(x => x?["status"]?.ToString()) ?? Array.Empty<string>())}]");

        // F3：retry 实现检查 + 观察
        Check("F", "F3 retry（实现检查+行为观察）：无请求级自动重试（H2RealtimeBridge.cs 仅retryPatch挂载重试，grep无其它retry）；首次502后600ms内无新请求，恢复靠15000ms冷却到期后再次显示触发",
            JBool(checks, "no_auto_retry_600ms") && afterFirst is not null && JLong(afterFirst, "requestsSent") == 1 && httpLog is not null && httpLog.Count == 3,
            $"noAutoRetry600ms={JBool(checks, "no_auto_retry_600ms")}; httpLogCountFinal={httpLog?.Count} statuses=[{string.Join(",", httpLog?.Select(x => x?["status"]?.ToString()) ?? Array.Empty<string>())}]");

        Scenarios["E"] = new JsonObject
        {
            ["node"] = e.DeepClone(),
            ["evidenceFile"] = "evidence/client-failure-cooldown.json",
            ["providerCount"] = snap.Count, ["providerSourceChars"] = snap.TotalSourceChars,
            ["providerSeqChars"] = new JsonArray(snap.Requests.Select(x => (JsonNode?)x.SourceChars).ToArray()),
            ["serverRequestCount"] = server.RequestCount,
            ["h2Counters"] = CountersJson(server),
            ["httpLogStatuses"] = httpLog is null ? new JsonArray() : new JsonArray(httpLog.Select(x => x?["status"]?.DeepClone()).ToArray())
        };
    }

    // ───────────────────────── Node/通用辅助 ─────────────────────────

    private static async Task<JsonObject> RunNodeAsync(JsonObject input, string evidenceFileName)
    {
        var node = Environment.GetEnvironmentVariable("GTBOX_NODE");
        if (string.IsNullOrWhiteSpace(node))
            node = @"C:\Users\Administrator\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\node\bin\node.exe";
        if (!File.Exists(node)) throw new FileNotFoundException("找不到 Node 可执行文件，请设置 GTBOX_NODE", node);
        var harness = Path.Combine(_toolDir, "bridge_harness.mjs");
        if (!File.Exists(harness)) throw new FileNotFoundException("找不到 bridge_harness.mjs", harness);
        var psi = new ProcessStartInfo(node)
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true,
            RedirectStandardError = true, CreateNoWindow = true, WorkingDirectory = _toolDir
        };
        psi.ArgumentList.Add(harness);
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("无法启动 Node");
        var outTask = p.StandardOutput.ReadToEndAsync();
        var errTask = p.StandardError.ReadToEndAsync();
        await p.StandardInput.WriteAsync(input.ToJsonString(LineJsonOpts));
        p.StandardInput.Close();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException)
        {
            try { p.Kill(true); } catch { }
            throw new TimeoutException("Node harness 超时（60s）");
        }
        var stdout = await outTask;
        var stderr = await errTask;
        File.WriteAllText(Path.Combine(_evidenceDir, evidenceFileName), stdout, new UTF8Encoding(false));
        if (stderr.Length > 0) Console.WriteLine("[node stderr] " + stderr.Trim());
        if (p.ExitCode != 0 || string.IsNullOrWhiteSpace(stdout))
            throw new InvalidOperationException($"Node harness 退出码 {p.ExitCode}；stderr={Trunc(stderr, 800)}");
        var parsed = JsonNode.Parse(stdout)!.AsObject();
        if (parsed["node"] is not null) Scenarios["clientNodeVersion"] = parsed["node"]!.DeepClone();
        return parsed;
    }

    private static AppSettings MakeSettings(FakeProvider fake, bool cache)
    {
        var s = AppSettings.CreateDefault();
        s.ProviderId = "openai";
        s.SourceLang = "en"; s.TargetLang = "zh-CN";
        s.TimeoutSeconds = 10;
        s.ContextScope = "off"; s.Concurrency = 1; s.BatchOverride = 1; s.RetryCount = 0;
        s.CacheEnabled = cache; s.UseGlossary = false; s.ProtectControlCodes = false; s.GlossaryEnforce = false;
        s.UsageBudgetTokens = 0; s.UsagePromptTokensTotal = 0; s.UsageCompletionTokensTotal = 0; s.UsageRequestsTotal = 0;
        s.FallbackAllowPaidProviders = false;
        s.FallbackProviderIds = new List<string>();
        var oai = s.GetProvider("openai");
        oai.Enabled = true; oai.ApiKey = DummyKey; oai.BaseUrl = fake.BaseUrl + "/v1"; oai.Model = "fake-model";
        oai.MaxCharsPerRequest = 4000; oai.MaxTokens = 1024; oai.DisableThinking = true;
        var echo = s.GetProvider("echo"); echo.Enabled = false;
        return s;
    }

    private static LocalTranslationServer NewServer(AppSettings settings, string token)
    {
        var port = FreePort();
        var server = new LocalTranslationServer(port, settings, new GlossaryStore(), new TranslationCache(), _ => { });
        var started = server.Start();
        if (!started.ok) throw new InvalidOperationException("本地测试服务启动失败：" + started.message);
        server.H2Options.Enabled = true;
        server.H2Options.Token = token;
        if (!server.H2Options.IsActive) throw new InvalidOperationException("H2 测试端点未激活");
        return server;
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var p = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return p;
    }

    private static string TextBody(string text) => new JsonObject
    {
        ["v"] = 1, ["text"] = text, ["maxChars"] = 300
    }.ToJsonString(LineJsonOpts);

    private static async Task<HttpResult> SendH2Async(string url, string token, string text)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.TryAddWithoutValidation("Origin", PageOrigin);
        req.Headers.TryAddWithoutValidation("X-GTBox-H2-Token", token);
        req.Content = new StringContent(TextBody(text), Encoding.UTF8, "application/json");
        var sw = Stopwatch.StartNew();
        using var resp = await _client.SendAsync(req, HttpCompletionOption.ResponseContentRead);
        var body = await resp.Content.ReadAsStringAsync();
        sw.Stop();
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var h in resp.Headers) headers[h.Key] = string.Join(", ", h.Value);
        foreach (var h in resp.Content.Headers) headers.TryAdd(h.Key, string.Join(", ", h.Value));
        return new HttpResult((int)resp.StatusCode, body, headers, sw.ElapsedMilliseconds);
    }

    private static void AddRaw(string scenario, int seq, int textChars, string textSha256, HttpResult r, long? cumulativeMs)
    {
        var o = new JsonObject
        {
            ["scenario"] = scenario, ["seq"] = seq, ["textChars"] = textChars, ["textSha256"] = textSha256,
            ["status"] = r.Status, ["ok"] = r.OkField, ["error"] = r.ErrorCode, ["cached"] = r.CachedField,
            ["retryAfter"] = r.Header("Retry-After"), ["elapsedMs"] = r.ElapsedMs,
            ["cumulativeMs"] = cumulativeMs, ["contentType"] = r.Header("Content-Type"),
            ["body"] = r.Body
        };
        lock (RawGate) RawHttp.Add(o);
    }

    private static JsonObject CountersJson(LocalTranslationServer server)
    {
        var h = server.H2Service;
        return new JsonObject
        {
            ["serverRequestCount"] = server.RequestCount,
            ["accepted"] = h.AcceptedRequests, ["cacheHits"] = h.CacheHitRequests,
            ["rateLimited"] = h.RateLimitedRequests, ["busy"] = h.BusyRequests,
            ["budgetRejected"] = h.BudgetRejectedRequests, ["upstreamFailed"] = h.UpstreamFailedRequests,
            ["cancelled"] = h.CancelledRequests, ["unauthorized"] = h.UnauthorizedRequests,
            ["badRequest"] = h.BadRequests, ["originRejected"] = h.OriginRejected
        };
    }

    private static string ChatBody(string jsonArrayText, int prompt, int completion, int total)
        => new JsonObject
        {
            ["choices"] = new JsonArray
            {
                new JsonObject
                {
                    ["message"] = new JsonObject { ["content"] = jsonArrayText },
                    ["finish_reason"] = "stop"
                }
            },
            ["usage"] = new JsonObject
            {
                ["prompt_tokens"] = prompt, ["completion_tokens"] = completion, ["total_tokens"] = total
            }
        }.ToJsonString(LineJsonOpts);

    private static FakeReply NormalReply(FakeRequest req)
    {
        // 300字长文只回译前缀（避免重复填字触发 Providers.cs LooksLikeLoop 的重复检测；原文完整长度由假 Provider 请求侧独立统计）。
        var arr = req.SourceTexts.Count > 0
            ? req.SourceTexts.Select(t => "【译】" + (t.Length > 120 ? t[..20] : t)).ToArray()
            : new[] { "【译】" };
        var jsonArray = JsonSerializer.Serialize(arr);
        return new FakeReply { Body = ChatBody(jsonArray, 3, 2, 5), ContentType = "application/json" };
    }

    private static async Task<bool> WaitUntilAsync(Func<bool> condition, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (condition()) return true;
            await Task.Delay(15);
        }
        return condition();
    }

    private static string Sha256Hex(string s)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();

    private static long JLong(JsonNode? n, string key)
    {
        if (n is JsonObject o && o.TryGetPropertyValue(key, out var v) && v is not null)
        {
            try { return v.GetValue<long>(); }
            catch
            {
                try { return (long)v.GetValue<double>(); } catch { return 0; }
            }
        }
        return 0;
    }

    private static bool JBool(JsonNode? n, string key)
    {
        if (n is JsonObject o && o.TryGetPropertyValue(key, out var v) && v is not null)
        {
            try { return v.GetValue<bool>(); } catch { return false; }
        }
        return false;
    }

    private static string StatsText(JsonObject? stats, params string[] keys)
    {
        if (stats is null) return "<null>";
        return string.Join(",", keys.Select(k => k + "=" + (stats.TryGetPropertyValue(k, out var v) ? (v?.ToJsonString() ?? "null") : "<missing>")));
    }

    private static string Trunc(string s, int n) => s.Length <= n ? s : s[..n] + "…";

    private static void WriteEvidenceFiles()
    {
        if (string.IsNullOrEmpty(_evidenceDir)) return;
        Directory.CreateDirectory(_evidenceDir);
        var httpPath = Path.Combine(_evidenceDir, "http-raw.jsonl");
        File.WriteAllLines(httpPath, RawHttp.Select(o => o.ToJsonString(LineJsonOpts)), new UTF8Encoding(false));
        var resultsArr = new JsonArray();
        foreach (var r in Results)
            resultsArr.Add(new JsonObject { ["scenario"] = r.Scenario, ["name"] = r.Name, ["ok"] = r.Ok, ["detail"] = r.Detail });
        var summary = new JsonObject
        {
            ["task"] = "task-68",
            ["baselineCommit"] = "2e69b98",
            ["version"] = "1.87.18",
            ["time"] = DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz"),
            ["node"] = Scenarios["clientNodeVersion"]?.DeepClone(),
            ["passed"] = Results.Count(x => x.Ok),
            ["total"] = Results.Count,
            ["allPassed"] = Results.Count > 0 && Results.All(x => x.Ok),
            ["results"] = resultsArr,
            ["scenarios"] = Scenarios.DeepClone()
        };
        File.WriteAllText(Path.Combine(_evidenceDir, "summary.json"), summary.ToJsonString(JsonOpts), new UTF8Encoding(false));
    }
}

internal sealed record HttpResult(int Status, string Body, Dictionary<string, string> Headers, long ElapsedMs)
{
    public JsonNode? Json() { try { return JsonNode.Parse(Body); } catch { return null; } }
    public string? Header(string name) => Headers.TryGetValue(name, out var v) ? v : null;
    public string? ErrorCode => Json()?["error"]?.GetValue<string>();
    public bool? OkField { get { var j = Json()?["ok"]; try { return j?.GetValue<bool>(); } catch { return null; } } }
    public bool? CachedField { get { var j = Json()?["cached"]; try { return j?.GetValue<bool>(); } catch { return null; } } }
}

internal sealed class FakeRequest
{
    public int Seq { get; init; }
    public string Method { get; init; } = "";
    public string Path { get; init; } = "";
    public string Body { get; init; } = "";
    public List<string> SourceTexts { get; init; } = new();
    public int SourceChars { get; init; }
    public string Sha256 { get; init; } = "";
}

internal sealed class FakeReply
{
    public int Status { get; init; } = 200;
    public string Body { get; init; } = "{}";
    public string ContentType { get; init; } = "application/json";
    public int DelayMs { get; set; }
}

internal sealed record ProviderRequestRecord(int Seq, int SourceChars, string Sha256, long AtUnixMs);
internal sealed record ProviderSnapshot(int Count, long TotalSourceChars, IReadOnlyList<ProviderRequestRecord> Requests);

/// <summary>仅监听 127.0.0.1 的极简 OpenAI 兼容假 Provider；按请求计数并解析 messages 中“待翻译文本（JSON 数组）”统计原文/字符数/SHA-256。</summary>
internal sealed class FakeProvider : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _acceptLoop;
    private readonly Func<FakeRequest, FakeReply> _handler;
    private readonly object _gate = new();
    private readonly List<ProviderRequestRecord> _records = new();
    private long _totalSourceChars;
    private int _requestsSeen;
    private int _acceptedConnections, _completedResponses, _writeFailures;

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
    public string BaseUrl => "http://127.0.0.1:" + Port;
    public int Count => Volatile.Read(ref _requestsSeen);
    public long TotalSourceChars => Interlocked.Read(ref _totalSourceChars);
    public int AcceptedConnections => Volatile.Read(ref _acceptedConnections);
    public int CompletedResponses => Volatile.Read(ref _completedResponses);
    public int WriteFailures => Volatile.Read(ref _writeFailures);

    public FakeProvider(Func<FakeRequest, FakeReply> handler)
    {
        _handler = handler;
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        _acceptLoop = Task.Run(AcceptLoopAsync);
    }

    public ProviderSnapshot Snapshot()
    {
        lock (_gate) return new ProviderSnapshot(_requestsSeen, _totalSourceChars, _records.ToList());
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_cts.Token); }
            catch { break; }
            Interlocked.Increment(ref _acceptedConnections);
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
                    var body = Encoding.UTF8.GetString(bodyBytes);
                    var sources = ExtractSourceTexts(body);
                    FakeRequest req;
                    lock (_gate)
                    {
                        _requestsSeen++;
                        var chars = sources.Sum(x => x.Length);
                        var hash = sources.Count > 0
                            ? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", sources)))).ToLowerInvariant()
                            : "";
                        req = new FakeRequest
                        {
                            Seq = _requestsSeen, Method = method, Path = path, Body = body,
                            SourceTexts = sources, SourceChars = chars, Sha256 = hash
                        };
                        _totalSourceChars += chars;
                        _records.Add(new ProviderRequestRecord(req.Seq, chars, hash, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
                    }
                    var reply = _handler(req) ?? new FakeReply { Status = 404 };
                    if (reply.DelayMs > 0) await Task.Delay(reply.DelayMs, _cts.Token);
                    var bytes = Encoding.UTF8.GetBytes(reply.Body);
                    var head = $"HTTP/1.1 {reply.Status} {Reason(reply.Status)}\r\nContent-Type: {reply.ContentType}; charset=utf-8\r\n"
                               + $"Content-Length: {bytes.Length}\r\nConnection: keep-alive\r\n\r\n";
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(head), _cts.Token);
                    await stream.WriteAsync(bytes, _cts.Token);
                    await stream.FlushAsync(_cts.Token);
                    Interlocked.Increment(ref _completedResponses);
                }
            }
            catch (OperationCanceledException) { }
            catch (IOException) { Interlocked.Increment(ref _writeFailures); }
            catch (SocketException) { Interlocked.Increment(ref _writeFailures); }
            catch (ObjectDisposedException) { }
        }
    }

    private static List<string> ExtractSourceTexts(string body)
    {
        var list = new List<string>();
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("messages", out var msgs) || msgs.ValueKind != JsonValueKind.Array) return list;
            string? user = null;
            foreach (var m in msgs.EnumerateArray())
            {
                if (m.TryGetProperty("role", out var role) && role.GetString() == "user"
                    && m.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String)
                    user = content.GetString();
            }
            if (user is null) return list;
            const string marker = "待翻译文本（JSON 数组）：\n";
            var idx = user.IndexOf(marker, StringComparison.Ordinal);
            if (idx < 0) return list;
            var tail = user[(idx + marker.Length)..];
            var noThink = tail.LastIndexOf("\n/no_think", StringComparison.Ordinal);
            if (noThink >= 0) tail = tail[..noThink];
            tail = tail.Trim();
            using var arrDoc = JsonDocument.Parse(tail);
            if (arrDoc.RootElement.ValueKind != JsonValueKind.Array) return list;
            foreach (var el in arrDoc.RootElement.EnumerateArray())
                if (el.ValueKind == JsonValueKind.String) list.Add(el.GetString() ?? "");
        }
        catch (Exception) { }
        return list;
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
