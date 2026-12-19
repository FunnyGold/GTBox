using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Server;
using GTBox.Core.Translation;

namespace OcrSpike;

/// <summary>只监听 127.0.0.1 的本地 Mock OpenAI 兼容端点（/v1/chat/completions）。只用于验证协议/缓存/预算，不做真实翻译、不联网、不需要真实 Key。</summary>
internal sealed class MockOpenAiServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _loop;
    public int Port { get; }
    public int RequestCount => Volatile.Read(ref _requests);
    private int _requests;
    public readonly List<string> ReceivedProtectedTexts = new();
    private readonly object _gate = new();

    public MockOpenAiServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _loop = Task.Run(AcceptLoop);
    }

    private async Task AcceptLoop()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(_cts.Token);
                _ = Task.Run(() => Handle(client));
            }
        }
        catch { }
    }

    private static readonly (string ja, string zh)[] Rules =
    {
        ("目を覚ませ", "快醒醒"), ("始まりの村", "起始之村"), ("宿屋", "旅馆"), ("休んでいくかい", "要休息一下吗"),
        ("薬草", "药草"), ("持っている", "持有"), ("おはようございます", "早上好"), ("冒険に出かけましょう", "去冒险吧"),
        ("今日も", "今天也"), ("これは", "这是"), ("テスト", "测试"), ("です", "。"), ("を三つ", "三份")
    };

    private static string LocalSub(string part)
    {
        foreach (var (ja, zh) in Rules) part = part.Replace(ja, zh, StringComparison.Ordinal);
        return part;
    }

    /// <summary>纯规则 Mock：保留 ⟦n⟧ 术语占位符；对含占位符的句子故意在开头输出原文术语「勇者」，用来验证 GlossaryEnforce。</summary>
    public static string MockTranslate(string text)
    {
        var parts = Regex.Split(text, "(⟦\\d+⟧)");
        var sb = new StringBuilder();
        bool hasToken = text.Contains('⟦');
        if (hasToken) sb.Append("勇者：");
        sb.Append("〔模拟译文〕");
        foreach (var part in parts)
        {
            if (Regex.IsMatch(part, "^⟦\\d+⟧$")) sb.Append(part);
            else sb.Append(LocalSub(part));
        }
        return sb.ToString();
    }

    private static string ReadHttp(NetworkStream stream)
    {
        using var ms = new MemoryStream();
        var buf = new byte[8192];
        int headerEnd = -1, contentLength = 0;
        while (true)
        {
            if (headerEnd >= 0)
            {
                var all0 = ms.GetBuffer();
                var head0 = Encoding.ASCII.GetString(all0, 0, headerEnd);
                var lenLine = head0.Split("\r\n").FirstOrDefault(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
                if (lenLine != null) int.TryParse(lenLine.Split(':')[1].Trim(), out contentLength);
                if (ms.Length - (headerEnd + 4) >= contentLength) break;
            }
            int n = stream.Read(buf, 0, buf.Length);
            if (n <= 0) break;
            ms.Write(buf, 0, n);
            if (headerEnd < 0)
            {
                var all = ms.GetBuffer();
                var s = Encoding.ASCII.GetString(all, 0, (int)ms.Length);
                headerEnd = s.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            }
        }
        if (headerEnd < 0) return "";
        return Encoding.UTF8.GetString(ms.GetBuffer(), headerEnd + 4, Math.Max(0, (int)ms.Length - (headerEnd + 4)));
    }

    private void Handle(TcpClient client)
    {
        try
        {
            using (client)
            using (var stream = client.GetStream())
            {
                stream.ReadTimeout = 5000;
                var body = ReadHttp(stream);
                var texts = new List<string>();
                try
                {
                    var root = JsonNode.Parse(body);
                    var msgs = root?["messages"] as JsonArray;
                    var user = msgs?.LastOrDefault(m => m?["role"]?.GetValue<string>() == "user")?["content"]?.GetValue<string>() ?? "";
                    var marker = "待翻译文本（JSON 数组）：\n";
                    var idx = user.IndexOf(marker, StringComparison.Ordinal);
                    var frag = idx >= 0 ? user[(idx + marker.Length)..] : user;
                    var stop = frag.IndexOf("\n/no_think", StringComparison.Ordinal);
                    if (stop >= 0) frag = frag[..stop];
                    texts = JsonSerializer.Deserialize<List<string>>(frag.Trim()) ?? new List<string>();
                }
                catch (Exception ex) { texts.Add("MOCK_PARSE_FALLBACK:" + ex.GetType().Name); }

                Interlocked.Increment(ref _requests);
                lock (_gate) foreach (var t in texts) ReceivedProtectedTexts.Add(t);
                var translated = texts.Select(MockTranslate).ToList();
                var content = JsonSerializer.Serialize(translated, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
                var payload = new JsonObject
                {
                    ["id"] = "mock-" + RequestCount,
                    ["object"] = "chat.completion",
                    ["model"] = "mock-local-translator",
                    ["choices"] = new JsonArray(new JsonObject { ["index"] = 0, ["finish_reason"] = "stop", ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = content } }),
                    ["usage"] = new JsonObject { ["prompt_tokens"] = 30, ["completion_tokens"] = 12, ["total_tokens"] = 42 }
                };
                var bytes = Encoding.UTF8.GetBytes(payload.ToJsonString());
                var head = $"HTTP/1.1 200 OK\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n";
                var hb = Encoding.ASCII.GetBytes(head);
                stream.Write(hb, 0, hb.Length);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
            }
        }
        catch { /* mock server：连接异常不终止 */ }
    }

    public void Dispose()
    {
        try { _cts.Cancel(); _listener.Stop(); } catch { }
    }
}

internal static class CoreFlow
{
    private static readonly JsonSerializerOptions JsonOut = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static async Task<(int status, string body, long ms)> PostTranslate(HttpClient http, string serverUrl, string text)
    {
        var sw = Stopwatch.StartNew();
        var json = JsonSerializer.Serialize(new { text, from = "ja", to = "zh-CN" });
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var resp = await http.PostAsync(serverUrl + "/translate", content);
        var body = await resp.Content.ReadAsStringAsync();
        return ((int)resp.StatusCode, body, sw.ElapsedMilliseconds);
    }

    public static int Run(string image, string lang, string workDir)
    {
        Directory.CreateDirectory(workDir);
        var isoDir = Path.Combine(workDir, "gtbox-data");
        if (Directory.Exists(isoDir)) Directory.Delete(isoDir, true);
        Directory.CreateDirectory(isoDir);

        // 必须最先初始化：强制隔离数据目录，不读写真实 GTBox 数据。
        AppPaths.Initialize(isoDir);
        Console.WriteLine($"AppPaths.DataDir={AppPaths.DataDir} (isolated={AppPaths.DataDir.StartsWith(Path.GetFullPath(workDir), StringComparison.OrdinalIgnoreCase)}) warning={AppPaths.InitializeWarning ?? "(none)"}");

        // 仅写入隔离目录的测试术语表（2 条），不读写用户的 glossary.json。
        var seedGlossary = new List<GlossaryEntry>
        {
            new() { Source = "勇者", Target = "勇士", Enabled = true, Origin = "spike-test" },
            new() { Source = "薬草", Target = "药草", Enabled = true, Origin = "spike-test" }
        };
        File.WriteAllText(AppPaths.GlossaryFile, JsonSerializer.Serialize(seedGlossary, JsonOut));
        Console.WriteLine($"isolated glossary seeded: {string.Join(", ", seedGlossary.Select(e => e.Source + "→" + e.Target))}");

        var glossary = new GlossaryStore();
        var cache = new TranslationCache();
        var swInit = Stopwatch.StartNew();
        glossary.Load();
        Console.WriteLine($"GlossaryStore.Load isolated: active(global)={glossary.ActiveFor(null).Count} entries={glossary.Entries.Count}");
        cache.Load();
        Console.WriteLine($"TranslationCache.Load isolated: count={cache.Count} ms={swInit.ElapsedMilliseconds} cacheFileExists={File.Exists(AppPaths.CacheFile)}");

        var checks = new Dictionary<string, bool>();
        using var mock = new MockOpenAiServer();
        Console.WriteLine($"MockOpenAiServer listening 127.0.0.1:{mock.Port} (OpenAI-compatible /v1/chat/completions; usage fixed prompt=30 completion=12 total=42)");
        var settings = AppSettings.CreateDefault();
        settings.ProviderId = "openai";
        settings.SourceLang = "ja";
        settings.TargetLang = "zh-CN";
        settings.UseGlossary = true;
        settings.GlossaryEnforce = true;
        settings.ProtectControlCodes = true;
        settings.CacheEnabled = true;
        settings.TimeoutSeconds = 15;
        settings.UsageBudgetTokens = 1000000;
        var ps = settings.GetProvider("openai");
        ps.BaseUrl = $"http://127.0.0.1:{mock.Port}/v1";
        ps.ApiKey = "sk-local-mock-not-secret";
        ps.Model = "mock-local-translator";
        Console.WriteLine($"settings: provider={settings.ProviderId} baseUrl={ps.BaseUrl} apiKey=(mock占位，不打印) source={settings.SourceLang} target={settings.TargetLang} UseGlossary={settings.UseGlossary} GlossaryEnforce={settings.GlossaryEnforce} CacheEnabled={settings.CacheEnabled}");

        int serverPort;
        using (var probe = new TcpListener(IPAddress.Loopback, 0)) { probe.Start(); serverPort = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop(); }
        var server = new LocalTranslationServer(serverPort, settings, glossary, cache, onUsageChanged: null);
        var (started, startMsg) = server.Start();
        Console.WriteLine($"LocalTranslationServer.Start (GTBox.Core real, loopback only) => {started} {startMsg}");
        if (!started) return 2;
        string serverUrl = server.Url;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };

            // 1) OCR
            var engine = OcrCore.TryCreate(lang, out var engErr);
            if (engine is null) { Console.WriteLine($"OCR engine null for {lang}: {engErr}"); return 3; }
            var bytes = File.ReadAllBytes(image);
            var swOcr = Stopwatch.StartNew();
            var (ocrRes, bmpInfo) = OcrCore.RecognizePngAsync(bytes, engine).GetAwaiter().GetResult();
            swOcr.Stop();
            var lines = OcrCore.ToLines(ocrRes);
            Console.WriteLine($"[flow.ocr] image={Path.GetFileName(image)} lang={lang} ms={swOcr.ElapsedMilliseconds} bitmap={bmpInfo} lines={lines.Count} words={lines.Sum(l => l.Words.Count)}");
            Console.WriteLine($"[flow.ocr] raw_text=<<<{ocrRes.Text}>>>");
            foreach (var l in lines) Console.WriteLine($"  line '{l.Text}' rect=({l.X:0.0},{l.Y:0.0},{l.W:0.0},{l.H:0.0}) words={l.Words.Count}");

            // 2) OCR 行 → 本机翻译服务 → 缓存/术语/预算。只把 OCR 文本经 HTTP 发到 127.0.0.1；没有真实外网/计费。
            // 关键：Windows OCR 对日文逐字输出空格（"勇 者 よ 、"）；先做日文 CJK 间去空格归一化，再匹配术语/词典/翻译。
            // ASCII 词间空格保留（混合行 "Press any key to continue." 不被破坏）。
            static string NormalizeJa(string s) => Regex.Replace(s, @"(?<=[\p{IsCJKUnifiedIdeographs}\p{IsHiragana}\p{IsKatakana}ー、。！？?!]) (?=[\p{IsCJKUnifiedIdeographs}\p{IsHiragana}\p{IsKatakana}ー、。！？?!])", "");
            var rawDialogLines = lines.Select(l => l.Text.Trim()).Where(t => t.Length > 0).ToList();
            var dialogLines = rawDialogLines.Select(NormalizeJa).ToList();
            Console.WriteLine($"[flow.normalize] raw_lines={rawDialogLines.Count} normalized={dialogLines.Count} rule=remove-space-between-CJK");
            for (int i = 0; i < dialogLines.Count; i++) Console.WriteLine($"  norm[{i}] raw=<<<{rawDialogLines[i]}>>> -> norm=<<<{dialogLines[i]}>>>");
            var ocrResults = new List<object>();
            int usageBefore = (int)UsageLedger.CumulativeTokens(settings);
            int cacheHitsBefore = (int)server.CacheHits;
            foreach (var text in dialogLines)
            {
                var (status, body, ms) = PostTranslate(http, serverUrl, text).GetAwaiter().GetResult();
                Console.WriteLine($"[flow.translate#1] {ms}ms HTTP {status} mock_requests={mock.RequestCount} usage={UsageLedger.CumulativeTokens(settings)} src=<<<{text}>>> dst=<<<{body}>>>");
                ocrResults.Add(new { source = text, status, translated = body, ms });
            }
            int usageAfterOcrPass1 = (int)UsageLedger.CumulativeTokens(settings);
            int mockAfterOcrPass1 = mock.RequestCount;
            checks["ocr_lines_nonempty"] = dialogLines.Count > 0;
            checks["first_pass_http_200"] = ocrResults.All(x => x.GetType().GetProperty("status")?.GetValue(x) is int s && s == 200);
            checks["real_usage_accumulated"] = usageAfterOcrPass1 > usageBefore;

            // 3) 第二次相同请求 → 应全部命中缓存，不再请求 provider/不再计费。
            var pass2 = new List<object>();
            foreach (var text in dialogLines)
            {
                var (status, body, ms) = PostTranslate(http, serverUrl, text).GetAwaiter().GetResult();
                Console.WriteLine($"[flow.translate#2-cache] {ms}ms HTTP {status} src=<<<{text}>>> dst=<<<{body}>>>");
                pass2.Add(new { source = text, status, translated = body, ms });
            }
            int usageAfterPass2 = (int)UsageLedger.CumulativeTokens(settings);
            int mockAfterPass2 = mock.RequestCount;
            int cacheHitsAfter = (int)server.CacheHits;
            Console.WriteLine($"[flow.cache] pass1_usage={usageBefore}->{usageAfterOcrPass1} pass2_usage={usageAfterPass2} mock_requests pass1={mockAfterOcrPass1} pass2={mockAfterPass2} server.CacheHits {cacheHitsBefore}->{cacheHitsAfter} cache.Count={cache.Count}");
            checks["second_pass_all_cached"] = mockAfterPass2 == mockAfterOcrPass1 && usageAfterPass2 == usageAfterOcrPass1 && cacheHitsAfter - cacheHitsBefore >= dialogLines.Count && dialogLines.Count > 0;

            // 4) 固定控制句（不依赖 OCR 是否完美）：验证术语占位保护 / 还原 / 强制覆盖。
            const string control = "勇者よ、薬草を三つ持っている。";
            var (cStatus, cBody, cMs) = PostTranslate(http, serverUrl, control).GetAwaiter().GetResult();
            Console.WriteLine($"[flow.control.glossary] {cMs}ms HTTP {cStatus} src=<<<{control}>>> dst=<<<{cBody}>>>");
            var lastProtected = mock.ReceivedProtectedTexts.LastOrDefault() ?? "";
            Console.WriteLine($"[flow.control.glossary] provider_received_protected=<<<{lastProtected}>>>");
            Console.WriteLine($"[flow.control.glossary] mock_requests={mock.RequestCount} usage={UsageLedger.CumulativeTokens(settings)}");
            bool hasPlaceholderSent = lastProtected.Contains('⟦') && !lastProtected.Contains("薬草") && !lastProtected.Contains("勇者");
            bool restoredTargets = cBody.Contains("药草") && cBody.StartsWith("勇士：") && !cBody.Contains('⟦');
            Console.WriteLine($"[flow.control.glossary] protected_terms_not_sent_raw={hasPlaceholderSent} restored_and_enforced_targets={restoredTargets}");
            checks["glossary_protect_restore_enforce"] = cStatus == 200 && hasPlaceholderSent && restoredTargets;

            // 5) 预算熔断：把上限设为当前累计值 → 新文本必须被拦截，mock 请求数/累计 token 都不变。
            int usedNow = (int)UsageLedger.CumulativeTokens(settings);
            settings.UsageBudgetTokens = Math.Max(1, usedNow);
            int mockBeforeBudget = mock.RequestCount;
            var (bStatus, bBody, bMs) = PostTranslate(http, serverUrl, "これは予算テストです。").GetAwaiter().GetResult();
            int mockAfterBudget = mock.RequestCount;
            Console.WriteLine($"[flow.budget] budget={settings.UsageBudgetTokens} used={UsageLedger.CumulativeTokens(settings)} new_text response {bMs}ms HTTP {bStatus} body=<<<{bBody}>>> mock_requests {mockBeforeBudget}->{mockAfterBudget}");
            checks["budget_blocks_new_provider_call"] = bStatus == 502 && bBody.Contains("预算上限") && mockAfterBudget == mockBeforeBudget && usedNow > 0;
            checks["cache_persisted_isolated"] = File.Exists(AppPaths.CacheFile) && cache.Count >= dialogLines.Count + 1;

            var summary = new
            {
                time = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz"),
                isolatedDataDir = AppPaths.DataDir,
                image = Path.GetFileName(image), lang,
                ocrMs = swOcr.ElapsedMilliseconds, ocrBitmap = bmpInfo, ocrRawText = ocrRes.Text,
                ocrRawLines = rawDialogLines, ocrNormalizedLines = dialogLines,
                ocrLines = lines.Select(l => new { l.Text, l.X, l.Y, l.W, l.H, wordCount = l.Words.Count }),
                ocrResults,
                cache = new { usageBefore, usageAfterOcrPass1, usageAfterPass2, mockAfterOcrPass1, mockAfterPass2, cacheHitsBefore, cacheHitsAfter, cacheCount = cache.Count },
                glossary = new { control, protectedSentToProvider = lastProtected, final = cBody },
                budget = new { usedNow, budget = settings.UsageBudgetTokens, status = bStatus, body = bBody, mockBeforeBudget, mockAfterBudget },
                mock = new { port = mock.Port, requestCount = mock.RequestCount, receivedProtectedTexts = mock.ReceivedProtectedTexts },
                checks
            };
            File.WriteAllText(Path.Combine(workDir, "flow-summary.json"), JsonSerializer.Serialize(summary, JsonOut));
            Console.WriteLine("FLOW_CHECKS " + string.Join(" ", checks.Select(kv => $"{kv.Key}={kv.Value}")));
            var allOk = checks.Values.All(v => v);
            Console.WriteLine($"RESULT flow_all_checks_passed={allOk} summary={Path.Combine(workDir, "flow-summary.json")}");
            return allOk ? 0 : 1;
        }
        finally
        {
            server.Stop();
            server.Dispose();
        }
    }
}
