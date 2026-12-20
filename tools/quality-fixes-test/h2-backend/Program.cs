using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.Core;
using GTBox.Core.Server;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.QualityFixes.H2Backend;

/// <summary>
/// H2 后端（/h2/translate 默认关闭 + token/Origin/预算/缓存）+ F-24（共享 HttpClient）隔离验收 harness。
/// 只访问 127.0.0.1 回环假 Provider；AppPaths 指向随机临时目录并清理；不读真实数据、不用真实 Key、不访问外网。
/// </summary>
internal static class Program
{
    private const string DummyKey = "sk-h2backend-harness-not-a-real-key";
    private static readonly List<(string Name, bool Ok)> Results = new();
    private static string _dataDir = "";
    private static HttpClient _client = null!;
    private static readonly JsonSerializerOptions JsonOpts = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static void Check(string name, bool ok, string detail = "")
    {
        Results.Add((name, ok));
        Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {name}" + (detail.Length > 0 ? " | " + detail : ""));
    }

    private static int Main()
    {
        _dataDir = Path.Combine(Path.GetTempPath(), "gtbox-qf-h2-backend-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dataDir);
        try
        {
            AppPaths.Initialize(_dataDir);
            if (!string.Equals(Path.GetFullPath(AppPaths.DataDir), Path.GetFullPath(_dataDir), StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("[FAIL] 测试目录隔离失败（拒绝回退真实数据目录）：" + AppPaths.DataDir);
                return 2;
            }
            Console.WriteLine("DATA=" + _dataDir + " (isolated temp AppPaths)");
            RunAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Check("harness 未捕获异常", false, ex.GetType().Name + ": " + ex.Message);
            Console.WriteLine(ex);
        }
        finally
        {
            try { _client?.Dispose(); } catch { }
            try { if (Directory.Exists(_dataDir)) Directory.Delete(_dataDir, true); } catch { }
        }
        var passed = Results.Count(r => r.Ok);
        var total = Results.Count;
        Console.WriteLine($"SUMMARY: {passed}/{total} passed");
        return passed == total ? 0 : 1;
    }

    private static async Task RunAsync()
    {
        _client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        OptionsAndOriginUnit();
        await DefaultOffAsync();
        await ActiveSecurityAndValidationAsync();
        await CacheAndBudgetAsync();
        await FallbackAndDesensitizedErrorsAsync();
        await F24HttpClientReuseAsync();
        await CancellationAsync();
        await H2DisconnectCancellationAsync();
        await TimeoutFallbackAndRecoveryAsync();
    }

    // ───────────────────────── 纯函数/选项 ─────────────────────────

    private static void OptionsAndOriginUnit()
    {
        var o = new H2RealtimeOptions();
        Check("默认关闭：Enabled=false、Token 为空、IsActive=false", !o.Enabled && o.Token.Length == 0 && !o.IsActive);
        var t1 = H2RealtimeOptions.GenerateToken();
        var t2 = H2RealtimeOptions.GenerateToken();
        Check("GenerateToken：32 位小写 hex、两次不同且通过可用性校验",
            t1.Length == 32 && t1.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')) && t1 != t2 && H2RealtimeOptions.IsUsableToken(t1));
        o.Token = t1; o.Enabled = true;
        Check("显式 Enabled + 达标 token → IsActive", o.IsActive);
        o.Token = "short-token"; Check("Enabled 但 token <16 → 仍未激活", !o.IsActive);
        o.Token = "0123456789abcdef"; Check("16 字符可见 ASCII token → 激活", o.IsActive);
        o.Token = "0123456789abcde "; Check("token 含空格 → 不激活", !o.IsActive);
        o.Token = "0123456789abcde\n"; Check("token 含换行 → 不激活", !o.IsActive);
        var rotated = o.RotateToken();
        Check("RotateToken 写入新随机 token 并返回", rotated == o.Token && rotated.Length == 32 && rotated != "0123456789abcde ");

        string[] good =
        {
            "http://127.0.0.1:8080", "http://localhost:3000", "https://127.0.0.1:8443",
            "https://localhost:443", "http://[::1]:5173", "http://LOCALHOST:3000"
        };
        foreach (var origin in good)
            Check("Origin 允许回环裸 origin：" + origin, H2RealtimeTranslationService.TryValidateOrigin(origin, out _));
        string[] bad =
        {
            "", "null", "https://evil.example", "http://127.0.0.1.evil.example:8080", "http://127.0.0.1:8080.evil",
            "http://127.0.0.1:8080/", "http://127.0.0.1:8080/path", "http://127.0.0.1:8080?x=1", "http://127.0.0.1:8080#x",
            "http://user@127.0.0.1:8080", "http://127.0.0.2:8080", "file://127.0.0.1:8080", "chrome-extension://127.0.0.1",
            "http://127.0.0.1:8080\r\nX-Evil: 1", " http://127.0.0.1:8080", "http://localhost:3000/./"
        };
        foreach (var origin in bad)
            Check("Origin 拒绝：" + (origin.Length == 0 ? "<empty>" : origin.Replace("\r", "\\r").Replace("\n", "\\n")),
                !H2RealtimeTranslationService.TryValidateOrigin(origin, out _));
        Check("Origin 缺失(null) 拒绝", !H2RealtimeTranslationService.TryValidateOrigin(null, out _));
        Check("ProviderAttemptTimeout 保持 Math.Max(10, TimeoutSeconds) 秒语义",
            LocalTranslationServer.ProviderAttemptTimeout(new AppSettings { TimeoutSeconds = 1 }) == TimeSpan.FromSeconds(10)
            && LocalTranslationServer.ProviderAttemptTimeout(new AppSettings { TimeoutSeconds = 10 }) == TimeSpan.FromSeconds(10)
            && LocalTranslationServer.ProviderAttemptTimeout(new AppSettings { TimeoutSeconds = 25 }) == TimeSpan.FromSeconds(25));
    }

    // ───────────────────────── 默认关闭 404 ─────────────────────────

    private static async Task DefaultOffAsync()
    {
        using var fake = new FakeProvider(_ => new FakeReply { Body = ChatBody("[\"你好，旅人。\"]", 11, 7, 18) });
        var s = MakeSettings(fake);
        using var server = NewServer(s, out var port);
        var url = $"http://127.0.0.1:{port}/h2/translate";
        var token = H2RealtimeOptions.GenerateToken();
        var origin = "http://127.0.0.1:5173";
        var r1 = await SendAsync(HttpMethod.Post, url, origin, token, TextBody("Hello there, traveler."));
        var r2 = await SendAsync(HttpMethod.Options, url, origin);
        var r3 = await SendAsync(HttpMethod.Get, url, origin);
        Check("默认关闭（Enabled=false）：POST /h2/translate → 404 且不调 Provider、不计费",
            r1.Status == 404 && fake.Count == 0 && UsageLedger.CumulativeTokens(s) == 0, $"status={r1.Status}");
        Check("默认关闭：OPTIONS /h2/translate → 404（不存在预检）", r2.Status == 404 && !r2.Headers.ContainsKey("Access-Control-Allow-Origin"), $"status={r2.Status}");
        Check("默认关闭：GET /h2/translate → 404", r3.Status == 404 && fake.Count == 0);
        var health = await SendAsync(HttpMethod.Get, $"http://127.0.0.1:{port}/health", null, null, null);
        Check("默认关闭不影响既有 /health（200 status=ok）", health.Status == 200 && JsonNode.Parse(health.Body)?["status"]?.GetValue<string>() == "ok");

        server.H2Options.Enabled = true; // token 仍为空
        var r4 = await SendAsync(HttpMethod.Post, url, origin, token, TextBody("Hello there, traveler."));
        Check("Enabled=true 但未配置 token → 仍未激活 404", r4.Status == 404 && fake.Count == 0);
        server.H2Options.Token = "too-short"; // 弱 token
        var r5 = await SendAsync(HttpMethod.Post, url, origin, "too-short", TextBody("Hello there, traveler."));
        Check("Enabled=true 但 token<16 → 仍未激活 404", r5.Status == 404 && fake.Count == 0);
    }

    // ───────────────────────── 激活后的安全/校验矩阵 ─────────────────────────

    private static async Task ActiveSecurityAndValidationAsync()
    {
        using var fake = new FakeProvider(_ => new FakeReply { Body = ChatBody("[\"你好，旅人。\"]", 11, 7, 18) });
        var s = MakeSettings(fake);
        using var server = NewServer(s, out var port);
        var url = $"http://127.0.0.1:{port}/h2/translate";
        var origin = "http://127.0.0.1:5173";
        var token = server.H2Options.RotateToken();
        server.H2Options.Enabled = true;

        // OPTIONS 预检
        var pre = await SendAsync(HttpMethod.Options, url, origin);
        Check("OPTIONS 回环 Origin → 204、空正文、回显 ACAO/Vary/Allow-Methods/Allow-Headers，不调 Provider",
            pre.Status == 204 && pre.Body.Length == 0
            && pre.Header("Access-Control-Allow-Origin") == origin
            && (pre.Header("Vary") ?? "").Contains("Origin", StringComparison.OrdinalIgnoreCase)
            && pre.Header("Access-Control-Allow-Methods") == "POST, OPTIONS"
            && (pre.Header("Access-Control-Allow-Headers") ?? "").Contains("Content-Type")
            && (pre.Header("Access-Control-Allow-Headers") ?? "").Contains("X-GTBox-H2-Token")
            && pre.Header("Access-Control-Allow-Origin") != "*"
            && fake.Count == 0 && UsageLedger.CumulativeTokens(s) == 0,
            $"status={pre.Status} acao={pre.Header("Access-Control-Allow-Origin")} vary={pre.Header("Vary")} methods={pre.Header("Access-Control-Allow-Methods")} headers={pre.Header("Access-Control-Allow-Headers")}");
        Check("OPTIONS 不发 token 仍 204（浏览器预检不带自定义头）且不消耗限流额度", server.H2Service.RateLimitedRequests == 0 && server.H2Service.UnauthorizedRequests == 0);

        var preEvil = await SendAsync(HttpMethod.Options, url, "https://evil.example");
        Check("OPTIONS 非回环 Origin → 403，不出现 ACAO", preEvil.Status == 403 && !preEvil.Headers.ContainsKey("Access-Control-Allow-Origin")
            && preEvil.Json()?["error"]?.GetValue<string>() == "forbidden_origin", $"status={preEvil.Status}");
        var preMissing = await SendAsync(HttpMethod.Options, url, null);
        Check("OPTIONS 缺失 Origin → 403", preMissing.Status == 403 && !preMissing.Headers.ContainsKey("Access-Control-Allow-Origin"));

        // POST Origin / token
        var body = TextBody("Hello there, traveler.");
        var rMissingOrigin = await SendAsync(HttpMethod.Post, url, null, token, body);
        Check("POST 缺失 Origin（即使 token 正确）→ 403 forbidden_origin", rMissingOrigin.Status == 403 && rMissingOrigin.Json()?["error"]?.GetValue<string>() == "forbidden_origin" && fake.Count == 0);
        var rEvil = await SendAsync(HttpMethod.Post, url, "https://evil.example", token, body);
        Check("POST 非回环 Origin（token 正确）→ 403，不回显 ACAO、不泄露 token", rEvil.Status == 403 && !rEvil.Headers.ContainsKey("Access-Control-Allow-Origin") && !rEvil.Body.Contains(token) && fake.Count == 0);
        var rEvilWrongToken = await SendAsync(HttpMethod.Post, url, "https://evil.example", "wrong-token-000000000000", body);
        Check("POST 错 Origin + 错 token → 仍 403（Origin 先于鉴权）", rEvilWrongToken.Status == 403 && fake.Count == 0);
        var rNoToken = await SendAsync(HttpMethod.Post, url, origin, null, body);
        Check("POST 缺 token → 401 unauthorized + CORS 回显，不调 Provider、不回显 token",
            rNoToken.Status == 401 && rNoToken.Json()?["ok"]?.GetValue<bool>() == false && rNoToken.Json()?["error"]?.GetValue<string>() == "unauthorized"
            && rNoToken.Header("Access-Control-Allow-Origin") == origin && !rNoToken.Body.Contains(token) && fake.Count == 0);
        var rWrongToken = await SendAsync(HttpMethod.Post, url, origin, "wrong-token-000000000000", body);
        var rCaseToken = await SendAsync(HttpMethod.Post, url, origin, token.ToUpperInvariant(), body);
        Check("POST 错 token（含仅大小写不同）→ 401，不调 Provider、不计费",
            rWrongToken.Status == 401 && rCaseToken.Status == 401 && fake.Count == 0 && UsageLedger.CumulativeTokens(s) == 0);
        var rGet = await SendAsync(HttpMethod.Get, url, origin, token);
        Check("GET（Origin 合法）→ 405 method_not_allowed + Allow: POST, OPTIONS，不执行翻译", rGet.Status == 405 && rGet.Header("Allow") == "POST, OPTIONS" && rGet.Json()?["error"]?.GetValue<string>() == "method_not_allowed" && fake.Count == 0);

        // 内容/参数校验（均不调 Provider）
        var rWrongCt = await SendAsync(HttpMethod.Post, url, origin, token, body, "text/plain");
        Check("Content-Type 非 application/json → 415 unsupported_media_type", rWrongCt.Status == 415 && rWrongCt.Json()?["error"]?.GetValue<string>() == "unsupported_media_type" && fake.Count == 0);
        var rBadJson = await SendAsync(HttpMethod.Post, url, origin, token, "not-json");
        Check("非法 JSON → 400 invalid_json", rBadJson.Status == 400 && rBadJson.Json()?["error"]?.GetValue<string>() == "invalid_json" && fake.Count == 0);
        var rBlank = await SendAsync(HttpMethod.Post, url, origin, token, "{\"v\":1,\"text\":\"   \"}");
        Check("text 为空白 → 400 invalid_text", rBlank.Status == 400 && rBlank.Json()?["error"]?.GetValue<string>() == "invalid_text" && fake.Count == 0);
        var rNoText = await SendAsync(HttpMethod.Post, url, origin, token, "{\"v\":1}");
        Check("缺 text → 400 invalid_text", rNoText.Status == 400 && rNoText.Json()?["error"]?.GetValue<string>() == "invalid_text");
        var rVersion = await SendAsync(HttpMethod.Post, url, origin, token, "{\"v\":2,\"text\":\"Hello\"}");
        Check("v!=1 → 400 unsupported_version", rVersion.Status == 400 && rVersion.Json()?["error"]?.GetValue<string>() == "unsupported_version");
        var rMax = await SendAsync(HttpMethod.Post, url, origin, token, "{\"v\":1,\"text\":\"Hello\",\"maxChars\":\"300\"}");
        Check("maxChars 非数字 → 400 invalid_request", rMax.Status == 400 && rMax.Json()?["error"]?.GetValue<string>() == "invalid_request");
        var rLongHint = await SendAsync(HttpMethod.Post, url, origin, token, "{\"v\":1,\"text\":\"This text is longer than ten chars.\",\"maxChars\":10}");
        Check("text 超过请求 maxChars 提示 → 413 text_too_long", rLongHint.Status == 413 && rLongHint.Json()?["error"]?.GetValue<string>() == "text_too_long" && fake.Count == 0);
        var rLongHard = await SendAsync(HttpMethod.Post, url, origin, token,
            new JsonObject { ["v"] = 1, ["text"] = new string('a', 4001) }.ToJsonString(JsonOpts));
        Check("text 超过服务端硬上限 MaxRequestChars(4000) → 413", rLongHard.Status == 413 && fake.Count == 0);
        var rBodyTooLarge = await SendAsync(HttpMethod.Post, url, origin, token, TextBody(new string('a', 3000)) + new string(' ', 70 * 1024));
        Check("请求体超过 MaxBodyBytes(64KiB) → 413 payload_too_large", rBodyTooLarge.Status == 413 && rBodyTooLarge.Json()?["error"]?.GetValue<string>() == "payload_too_large" && fake.Count == 0);
        Check("上述 401/403/405/413/415/非法请求均未消耗 token 预算、未调用 Provider", fake.Count == 0 && UsageLedger.CumulativeTokens(s) == 0 && s.UsageRequestsTotal == 0);
        Check("安全拒绝计数（Origin 拒绝≥3、401≥3、限流未触发）",
            server.H2Service.OriginRejected >= 3 && server.H2Service.UnauthorizedRequests >= 3 && server.H2Service.RateLimitedRequests == 0);

        // 既有端点兼容（同一激活 H2 的服务器）
        var health = await SendAsync(HttpMethod.Get, $"http://127.0.0.1:{port}/health");
        var legacyChat = await SendAsync(HttpMethod.Post, $"http://127.0.0.1:{port}/v1/chat/completions", null, null,
            "{\"model\":\"gtbox\",\"messages\":[{\"role\":\"user\",\"content\":\"Legacy chat line\"}]}");
        var legacyJson = legacyChat.Json();
        Check("H2 激活时既有 /health 与 /v1/chat/completions 行为不变（200、choices/usage 正常）",
            health.Status == 200 && legacyChat.Status == 200
            && legacyJson?["choices"]?[0]?["message"]?["content"]?.GetValue<string>() == "你好，旅人。"
            && legacyJson?["usage"]?["total_tokens"]?.GetValue<long>() == 18
            && fake.Count == 1 && s.UsageRequestsTotal == 1 && UsageLedger.CumulativeTokens(s) == 18,
            $"health={health.Status} chat={legacyChat.Status} fake={fake.Count} ledger={UsageLedger.CumulativeTokens(s)}");
        var legacyTranslate = await SendAsync(HttpMethod.Get, $"http://127.0.0.1:{port}/translate?text=" + WebUtility.UrlEncode("Legacy plain line"));
        Check("H2 激活时既有 /translate 纯文本端点仍 200 返回译文", legacyTranslate.Status == 200 && legacyTranslate.Body == "你好，旅人。" && fake.Count == 2);
    }

    // ───────────────────────── 首次计费一次 / 二次缓存 0 / 预算 429 ─────────────────────────

    private static async Task CacheAndBudgetAsync()
    {
        using var fake = new FakeProvider(_ => new FakeReply { Body = ChatBody("[\"你好，旅人。\"]", 11, 7, 18) });
        var s = MakeSettings(fake);
        var callbacks = 0;
        using var server = NewServer(s, out var port, _ => Interlocked.Increment(ref callbacks));
        var url = $"http://127.0.0.1:{port}/h2/translate";
        var origin = "http://localhost:3000";
        var token = server.H2Options.RotateToken();
        server.H2Options.Enabled = true;
        var body = TextBody("Hello there, traveler.");

        // 首次（绑定边界：结果仍用 maxChars / Content-Type 带 charset）
        var r1 = await SendAsync(HttpMethod.Post, url, origin, token, body);
        var j1 = r1.Json();
        Check("首次 200：ok=true、cached=false、译文正确、usage=11/7/18、带 CORS/Vary/no-store",
            r1.Status == 200 && j1?["ok"]?.GetValue<bool>() == true && j1?["cached"]?.GetValue<bool>() == false
            && j1?["text"]?.GetValue<string>() == "你好，旅人。"
            && j1?["usage"]?["prompt_tokens"]?.GetValue<long>() == 11
            && j1?["usage"]?["completion_tokens"]?.GetValue<long>() == 7
            && j1?["usage"]?["total_tokens"]?.GetValue<long>() == 18
            && r1.Header("Access-Control-Allow-Origin") == origin
            && (r1.Header("Vary") ?? "").Contains("Origin") && r1.Header("Cache-Control") == "no-store",
            $"{r1.Status} {r1.Body}");
        Check("首次只调用 Provider 1 次、只入账一次：ledger=11/7/1、累计18、回调1次",
            fake.Count == 1 && s.UsagePromptTokensTotal == 11 && s.UsageCompletionTokensTotal == 7
            && s.UsageRequestsTotal == 1 && UsageLedger.CumulativeTokens(s) == 18 && callbacks == 1 && server.H2Service.AcceptedRequests == 1,
            $"fake={fake.Count} ledger={s.UsagePromptTokensTotal}/{s.UsageCompletionTokensTotal}/{s.UsageRequestsTotal} cb={callbacks}");

        var r2 = await SendAsync(HttpMethod.Post, url, origin, token, body);
        var j2 = r2.Json();
        Check("二次同文 200 cached=true、usage 全 0、不再调 Provider、不再入账/回调",
            r2.Status == 200 && j2?["ok"]?.GetValue<bool>() == true && j2?["cached"]?.GetValue<bool>() == true
            && j2?["text"]?.GetValue<string>() == "你好，旅人。"
            && j2?["usage"]?["prompt_tokens"]?.GetValue<long>() == 0
            && j2?["usage"]?["completion_tokens"]?.GetValue<long>() == 0
            && j2?["usage"]?["total_tokens"]?.GetValue<long>() == 0
            && fake.Count == 1 && s.UsageRequestsTotal == 1 && UsageLedger.CumulativeTokens(s) == 18 && callbacks == 1
            && server.H2Service.CacheHitRequests == 1 && server.CacheHits >= 1,
            $"{r2.Status} {r2.Body} fake={fake.Count} cb={callbacks}");

        // 新文触发第二次真实调用
        var r3 = await SendAsync(HttpMethod.Post, url, origin, token, TextBody("Another real line."));
        var j3 = r3.Json();
        Check("不同原文 → 再次调 Provider、cached=false、ledger 再计一次（22/14/2，累计36）",
            r3.Status == 200 && j3?["cached"]?.GetValue<bool>() == false && fake.Count == 2
            && s.UsagePromptTokensTotal == 22 && s.UsageCompletionTokensTotal == 14 && s.UsageRequestsTotal == 2
            && UsageLedger.CumulativeTokens(s) == 36 && callbacks == 2);

        // 预算达上限：缓存命中仍 200 cached:true；新文 429 budget_exhausted
        s.UsageBudgetTokens = 36;
        var r4 = await SendAsync(HttpMethod.Post, url, origin, token, body);
        var j4 = r4.Json();
        Check("预算已满时缓存命中仍 200 cached=true/usage=0、不调 Provider",
            r4.Status == 200 && j4?["cached"]?.GetValue<bool>() == true && j4?["usage"]?["total_tokens"]?.GetValue<long>() == 0
            && fake.Count == 2 && UsageLedger.CumulativeTokens(s) == 36);
        var r5 = await SendAsync(HttpMethod.Post, url, origin, token, TextBody("Budget blocked brand new line."));
        var j5 = r5.Json();
        Check("预算已满时新文 → 429 {ok:false,error:budget_exhausted,used:36,budget:36}、带 CORS、不调 Provider、不泄露上游/原文",
            r5.Status == 429 && j5?["ok"]?.GetValue<bool>() == false && j5?["error"]?.GetValue<string>() == "budget_exhausted"
            && j5?["used"]?.GetValue<long>() == 36 && j5?["budget"]?.GetValue<long>() == 36
            && r5.Header("Access-Control-Allow-Origin") == origin && fake.Count == 2
            && !r5.Body.Contains("Budget blocked brand new line.") && !r5.Body.Contains(token),
            $"{r5.Status} {r5.Body}");
        Check("预算拒绝不新增计费/回调、计数 BudgetRejected=1", s.UsageRequestsTotal == 2 && callbacks == 2 && server.H2Service.BudgetRejectedRequests == 1);
    }

    // ───────────────────────── 回退 / 上游错误脱敏 ─────────────────────────

    private static async Task FallbackAndDesensitizedErrorsAsync()
    {
        const string secretMarker = "SECRET_UPSTREAM_BODY_MARKER_12345";
        // 1) 主 500 → 备用 Echo 成功
        using (var fake = new FakeProvider(_ => new FakeReply { Status = 500, Body = "{\"error\":\"" + secretMarker + "\"}" }))
        {
            var s = MakeSettings(fake, fallback: "echo");
            using var server = NewServer(s, out var port);
            var url = $"http://127.0.0.1:{port}/h2/translate";
            var token = server.H2Options.RotateToken(); server.H2Options.Enabled = true;
            var r = await SendAsync(HttpMethod.Post, url, "http://127.0.0.1:5173", token, TextBody("Fallback line"));
            var j = r.Json();
            Check("回退：主 500 → Echo 成功 200 ok=true text=【译】Fallback line、cached=false、usage=0、不回传上游错误正文",
                r.Status == 200 && j?["ok"]?.GetValue<bool>() == true && j?["text"]?.GetValue<string>() == "【译】Fallback line"
                && j?["cached"]?.GetValue<bool>() == false && j?["usage"]?["total_tokens"]?.GetValue<long>() == 0
                && !r.Body.Contains(secretMarker) && fake.Count == 1 && UsageLedger.CumulativeTokens(s) == 0,
                $"{r.Status} {r.Body} fake={fake.Count}");
        }
        // 2) 主 500 无备用 → 502 translation_failed（脱敏）
        using (var fake = new FakeProvider(_ => new FakeReply { Status = 500, Body = "{\"error\":\"" + secretMarker + "\"}" }))
        {
            var s = MakeSettings(fake);
            using var server = NewServer(s, out var port);
            var url = $"http://127.0.0.1:{port}/h2/translate";
            var token = server.H2Options.RotateToken(); server.H2Options.Enabled = true;
            var r = await SendAsync(HttpMethod.Post, url, "http://127.0.0.1:5173", token, TextBody("Upstream fails with secret"));
            var j = r.Json();
            Check("上游失败（无备用）→ 502 ok=false error=translation_failed，响应不含上游正文/密钥/原文",
                r.Status == 502 && j?["ok"]?.GetValue<bool>() == false && j?["error"]?.GetValue<string>() == "translation_failed"
                && !r.Body.Contains(secretMarker) && !r.Body.Contains(DummyKey) && !r.Body.Contains("Upstream fails with secret")
                && r.Header("Access-Control-Allow-Origin") == "http://127.0.0.1:5173"
                && fake.Count == 1 && UsageLedger.CumulativeTokens(s) == 0,
                $"{r.Status} {r.Body}");
        }
    }

    // ───────────────────────── F-24 共享 HttpClient / 连接复用 ─────────────────────────

    private static async Task F24HttpClientReuseAsync()
    {
        using var fake = new FakeProvider(req => new FakeReply { Body = ChatBody("[\"复用连接\"]", 3, 2, 5) });
        var s = MakeSettings(fake, cache: false);
        using var server = NewServer(s, out _);
        var c1 = LocalTranslationServer.SharedHttpClient;
        var c2 = LocalTranslationServer.SharedHttpClient;
        Check("F-24：共享 HttpClient 为同一进程级实例且 Timeout=Infinite",
            ReferenceEquals(c1, c2) && c1.Timeout == Timeout.InfiniteTimeSpan);
        var beforeConn = fake.AcceptedConnections;
        var okAll = true;
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < 5; i++)
        {
            var r = await server.TranslateOneWithUsageAsync("Reuse request #" + i, "en", "zh-CN", default);
            okAll &= r.Ok && r.Text == "复用连接" && r.Attempts == 1 && r.TotalTokens == 5 && r.ProviderId == "openai";
        }
        sw.Stop();
        var newConn = fake.AcceptedConnections - beforeConn;
        Check("F-24：连续 5 次真实 Provider 请求全部成功且复用 1 条 keep-alive TCP 连接（不再每次 new HttpClient）",
            okAll && fake.Count == 5 && fake.CompletedResponses == 5 && newConn == 1 && UsageLedger.CumulativeTokens(s) == 25,
            $"fake={fake.Count} completed={fake.CompletedResponses} newConnections={newConn} elapsed={sw.ElapsedMilliseconds}ms ledger={UsageLedger.CumulativeTokens(s)}");
        server.H2Options.RotateToken(); server.H2Options.Enabled = true;
        var port = server.Port;
        var h2 = await SendAsync(HttpMethod.Post, $"http://127.0.0.1:{port}/h2/translate", "http://127.0.0.1:5173", server.H2Options.Token, TextBody("H2 uses same shared client"));
        Check("F-24：H2 路径走同一共享客户端并正常返回 200/usage（累计 +5）",
            h2.Status == 200 && h2.Json()?["usage"]?["total_tokens"]?.GetValue<long>() == 5
            && fake.Count == 6 && fake.AcceptedConnections - beforeConn == 1 && UsageLedger.CumulativeTokens(s) == 30,
            $"status={h2.Status} fake={fake.Count} conn={fake.AcceptedConnections - beforeConn}");
    }

    // ───────────────────────── 取消语义（核心 ct + H2 客户端断开） ─────────────────────────

    private static async Task CancellationAsync()
    {
        using var fake = new FakeProvider(_ => new FakeReply { DelayMs = 5000, Body = ChatBody("[\"迟到译文\"]", 9, 9, 18) });
        var s = MakeSettings(fake, fallback: "echo");
        using var server = NewServer(s, out _);
        using var pre = new CancellationTokenSource();
        pre.Cancel();
        var r0 = await server.TranslateOneWithUsageAsync("Already canceled", "en", "zh-CN", pre.Token);
        Check("取消（进入时已取消）：0 HTTP、失败、不回退、不计费",
            !r0.Ok && r0.Attempts == 1 && r0.FallbackAttempts == 0 && !r0.FallbackUsed && fake.Count == 0
            && UsageLedger.CumulativeTokens(s) == 0, ResultText(r0));

        using var cts = new CancellationTokenSource();
        var task = server.TranslateOneWithUsageAsync("Cancel mid-flight", "en", "zh-CN", cts.Token);
        var gotRequest = await WaitUntilAsync(() => fake.Count >= 1, 2000);
        var sw = Stopwatch.StartNew();
        cts.Cancel();
        TranslationResultView r1;
        try
        {
            var r = await task.WaitAsync(TimeSpan.FromSeconds(4));
            sw.Stop();
            r1 = new TranslationResultView(!r.Ok, r.Attempts, r.FallbackAttempts, r.FallbackUsed, r.Error, r.Text);
        }
        catch (Exception ex)
        {
            r1 = new TranslationResultView(false, 0, 0, false, ex.GetType().Name, "");
        }
        Check("取消（在途 ct.Cancel）：快速返回失败、不回退备用、不计 usage/不入账、不写缓存",
            gotRequest && r1.Failed && r1.Attempts == 1 && r1.FallbackAttempts == 0 && !r1.FallbackUsed
            && sw.ElapsedMilliseconds < 2500 && UsageLedger.CumulativeTokens(s) == 0 && s.UsageRequestsTotal == 0
            && fake.Count == 1,
            $"gotRequest={gotRequest} {r1} elapsed={sw.ElapsedMilliseconds}ms fake={fake.Count} ledger={UsageLedger.CumulativeTokens(s)}");
    }

    private static async Task H2DisconnectCancellationAsync()
    {
        using var fake = new FakeProvider(_ => new FakeReply { DelayMs = 800, Body = ChatBody("[\"迟到译文\"]", 11, 7, 18) });
        var s = MakeSettings(fake);
        using var server = NewServer(s, out var port);
        var token = server.H2Options.RotateToken(); server.H2Options.Enabled = true;
        var body = TextBody("Client will disconnect before answer");
        var bodyBytes = Encoding.UTF8.GetBytes(body);
        var head = $"POST /h2/translate HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\nOrigin: http://127.0.0.1:5173\r\n"
                   + $"X-GTBox-H2-Token: {token}\r\nContent-Type: application/json\r\nContent-Length: {bodyBytes.Length}\r\nConnection: close\r\n\r\n";
        using (var raw = new TcpClient())
        {
            await raw.ConnectAsync(IPAddress.Loopback, port);
            var ns = raw.GetStream();
            await ns.WriteAsync(Encoding.ASCII.GetBytes(head));
            await ns.WriteAsync(bodyBytes);
            await ns.FlushAsync();
            var gotRequest = await WaitUntilAsync(() => fake.Count >= 1, 2500);
            Check("H2 断开取消：原始 TCP 请求已到达并触发 Provider 请求", gotRequest, $"fake={fake.Count}");
            raw.Close(); // FIN：客户端放弃等待
        }
        var cancelled = await WaitUntilAsync(() => server.H2Service.CancelledRequests >= 1, 2500);
        await Task.Delay(1100); // 超过假 Provider 800ms 延迟：若取消未传播，迟到响应会被入账
        Check("H2 断开取消：服务端取消在途请求，迟到响应不入账（ledger=0、使用数=0）且测试合法",
            cancelled && UsageLedger.CumulativeTokens(s) == 0 && s.UsageRequestsTotal == 0,
            $"cancelled={cancelled} cancelledCount={server.H2Service.CancelledRequests} ledger={UsageLedger.CumulativeTokens(s)} fakeCompleted={fake.CompletedResponses} writeFail={fake.WriteFailures}");
    }

    // ───────────────────────── 超时 / 回退 / 共享客户端不中毒 ─────────────────────────

    private static async Task TimeoutFallbackAndRecoveryAsync()
    {
        using var fake = new FakeProvider(req =>
        {
            if (req.Body.Contains("SLOW_TIMEOUT_CASE", StringComparison.Ordinal))
                return new FakeReply { DelayMs = 12000, Body = ChatBody("[\"迟到译文\"]", 9, 9, 18) };
            return new FakeReply { Body = ChatBody("[\"恢复后的译文\"]", 4, 4, 8) };
        });
        var s = MakeSettings(fake, fallback: "echo");
        s.TimeoutSeconds = 1; // 旧语义/新语义都应按 max(10, TimeoutSeconds)=10s 超时，错误摘要含“超时”并回退
        using var server = NewServer(s, out var port);
        var url = $"http://127.0.0.1:{port}/h2/translate";
        var token = server.H2Options.RotateToken(); server.H2Options.Enabled = true;
        var sw = Stopwatch.StartNew();
        var r = await SendAsync(HttpMethod.Post, url, "http://127.0.0.1:5173", token, TextBody("SLOW_TIMEOUT_CASE slow line"));
        sw.Stop();
        var j = r.Json();
        Check("F-24 超时回退：TimeoutSeconds=1 → 约 10s 超时（不再无限等待）→ Echo 成功 200 ok=true text=【译】…、仅 1 次主请求",
            r.Status == 200 && j?["ok"]?.GetValue<bool>() == true && j?["text"]?.GetValue<string>() == "【译】SLOW_TIMEOUT_CASE slow line"
            && j?["cached"]?.GetValue<bool>() == false && fake.Count == 1
            && sw.ElapsedMilliseconds >= 8500 && sw.ElapsedMilliseconds < 16000,
            $"status={r.Status} elapsed={sw.ElapsedMilliseconds}ms fake={fake.Count} body={r.Body}");
        // 直接用核心方法验证：超时后同一共享 HttpClient 上的后续快速请求/回退不受污染（错误摘要仍含旧版可识别的“超时”）
        var fastAfterTimeout = new FakeProvider(req => req.Body.Contains("SLOW_TIMEOUT_SECOND", StringComparison.Ordinal)
            ? new FakeReply { DelayMs = 12000, Body = ChatBody("[\"迟到译文\"]", 9, 9, 18) }
            : new FakeReply { Body = ChatBody("[\"快速译文\"]", 2, 2, 4) });
        var s2 = MakeSettings(fastAfterTimeout, fallback: "echo");
        s2.TimeoutSeconds = 1;
        using var server2 = NewServer(s2, out _);
        var slowTask = server2.TranslateOneWithUsageAsync("SLOW_TIMEOUT_SECOND line", "en", "zh-CN", default);
        var gotSlow = await WaitUntilAsync(() => fastAfterTimeout.Count >= 1, 2000);
        await Task.Delay(150);
        var fastSw = Stopwatch.StartNew();
        var fast = await server2.TranslateOneWithUsageAsync("A quick line while slow one is in flight", "en", "zh-CN", default);
        fastSw.Stop();
        Check("F-24 隔离：慢请求等待 10s 超时期间，同一共享 HttpClient 上另一请求快速成功（每请求独立 CTS，互不取消）",
            gotSlow && fast.Ok && fast.Text == "快速译文" && fast.Attempts == 1 && fastSw.ElapsedMilliseconds < 2000,
            $"gotSlow={gotSlow} ok={fast.Ok} fastElapsed={fastSw.ElapsedMilliseconds}ms attempts={fast.Attempts}");
        var slow = await slowTask.WaitAsync(TimeSpan.FromSeconds(16));
        var recovered = await server2.TranslateOneWithUsageAsync("After timeout recovery line", "en", "zh-CN", default);
        Check("F-24 超时后恢复：慢请求按 10s 超时并回退 Echo（错误摘要含“超时”），共享客户端随后仍可正常请求主引擎",
            slow.Ok && slow.Text == "【译】SLOW_TIMEOUT_SECOND line" && slow.FallbackUsed && slow.Attempts == 2
            && slow.AttemptErrors.Count == 1 && slow.AttemptErrors[0].Contains("超时")
            && fastAfterTimeout.Count == 3 && UsageLedger.CumulativeTokens(s2) == 8
            && recovered.Ok && recovered.Text == "快速译文" && recovered.ProviderId == "openai" && recovered.Attempts == 1,
            $"slowOk={slow.Ok} slowText={slow.Text} fb={slow.FallbackUsed} attempts={slow.Attempts} errs={string.Join("|", slow.AttemptErrors)} fake={fastAfterTimeout.Count} ledger2={UsageLedger.CumulativeTokens(s2)} recovered={ResultText(recovered)}");
        Check("F-24：超时且主/备均无 usage 时零入账；回退后两次快速主引擎请求各计 4 tokens（共 8）",
            UsageLedger.CumulativeTokens(s) == 0 && UsageLedger.CumulativeTokens(s2) == 8,
            $"ledgerS={UsageLedger.CumulativeTokens(s)} ledgerS2={UsageLedger.CumulativeTokens(s2)}");
    }

    // ───────────────────────── 构造/发送辅助 ─────────────────────────

    private static AppSettings MakeSettings(FakeProvider fake, bool cache = true, string? fallback = null)
    {
        var s = AppSettings.CreateDefault();
        s.ProviderId = "openai";
        s.SourceLang = "en"; s.TargetLang = "zh-CN";
        s.TimeoutSeconds = 10;
        s.ContextScope = "off"; s.Concurrency = 1; s.BatchOverride = 1; s.RetryCount = 0;
        s.CacheEnabled = cache; s.UseGlossary = false; s.ProtectControlCodes = false; s.GlossaryEnforce = false;
        s.UsageBudgetTokens = 0; s.UsagePromptTokensTotal = 0; s.UsageCompletionTokensTotal = 0; s.UsageRequestsTotal = 0;
        s.FallbackAllowPaidProviders = false;
        s.FallbackProviderIds = fallback is null ? new List<string>() : new List<string> { fallback };
        var oai = s.GetProvider("openai");
        oai.Enabled = true; oai.ApiKey = DummyKey; oai.BaseUrl = fake.BaseUrl + "/v1"; oai.Model = "fake-model";
        oai.MaxCharsPerRequest = 4000; oai.MaxTokens = 1024; oai.DisableThinking = true;
        var echo = s.GetProvider("echo"); echo.Enabled = true;
        return s;
    }

    private static LocalTranslationServer NewServer(AppSettings settings, out int port, Action<AppSettings>? onUsageChanged = null)
    {
        port = FreePort();
        var server = new LocalTranslationServer(port, settings, new GlossaryStore(), new TranslationCache(),
            _ => onUsageChanged?.Invoke(settings));
        var started = server.Start();
        if (!started.ok) throw new InvalidOperationException("本地测试服务启动失败：" + started.message);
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

    private static string TextBody(string text) => new JsonObject { ["v"] = 1, ["text"] = text, ["maxChars"] = 300 }.ToJsonString(JsonOpts);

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
        }.ToJsonString(JsonOpts);

    private static async Task<HttpResult> SendAsync(HttpMethod method, string url, string? origin = null, string? token = null,
        string? body = null, string mediaType = "application/json")
    {
        using var req = new HttpRequestMessage(method, url);
        if (origin is not null) req.Headers.TryAddWithoutValidation("Origin", origin);
        if (token is not null) req.Headers.TryAddWithoutValidation("X-GTBox-H2-Token", token);
        if (body is not null)
        {
            req.Content = new StringContent(body, Encoding.UTF8, mediaType);
        }
        using var resp = await _client.SendAsync(req);
        var text = await resp.Content.ReadAsStringAsync();
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var h in resp.Headers) headers[h.Key] = string.Join(", ", h.Value);
        foreach (var h in resp.Content.Headers) headers.TryAdd(h.Key, string.Join(", ", h.Value));
        return new HttpResult((int)resp.StatusCode, text, headers);
    }

    private static async Task<bool> WaitUntilAsync(Func<bool> condition, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (condition()) return true;
            await Task.Delay(20);
        }
        return condition();
    }

    private static string ResultText(LocalTranslationServer.ServerTranslationResult r)
        => $"ok={r.Ok} text=<<<{r.Text}>>> err=<<<{ProviderFallback.OneLine(r.Error, 160)}>>> provider={r.ProviderId} attempts={r.Attempts} fbAttempts={r.FallbackAttempts} fbUsed={r.FallbackUsed} total={r.TotalTokens}";

    private sealed record TranslationResultView(bool Failed, int Attempts, int FallbackAttempts, bool FallbackUsed, string Error, string Text);

    private sealed record HttpResult(int Status, string Body, Dictionary<string, string> Headers)
    {
        public JsonNode? Json() { try { return JsonNode.Parse(Body); } catch { return null; } }
        public string? Header(string name) => Headers.TryGetValue(name, out var v) ? v : null;
    }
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

/// <summary>仅监听 127.0.0.1 的极简 OpenAI 兼容假服务：支持 keep-alive 多请求复用一条 TCP 连接（验证 F-24 连接池复用）。</summary>
internal sealed class FakeProvider : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _acceptLoop;
    private readonly Func<FakeRequest, FakeReply> _handler;
    private readonly object _gate = new();
    private readonly List<FakeRequest> _requests = new();
    private int _acceptedConnections, _completedResponses, _writeFailures, _requestsSeen;

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
    public string BaseUrl => "http://127.0.0.1:" + Port;
    public int AcceptedConnections => Volatile.Read(ref _acceptedConnections);
    public int CompletedResponses => Volatile.Read(ref _completedResponses);
    public int WriteFailures => Volatile.Read(ref _writeFailures);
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
                    var req = new FakeRequest { Method = method, Path = path, Body = Encoding.UTF8.GetString(bodyBytes) };
                    lock (_gate) _requests.Add(req);
                    Interlocked.Increment(ref _requestsSeen);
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
