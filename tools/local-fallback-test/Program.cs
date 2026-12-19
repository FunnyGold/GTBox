using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Server;
using GTBox.Core.Translation;

namespace GTBox.H4.LocalHarness;

/// <summary>
/// H4 收尾隔离验收：真实 LocalTranslationServer.TranslateOneWithUsageAsync / HTTP 端点 + 127.0.0.1 假
/// OpenAI 兼容/LibreTranslate 服务 + 临时 AppPaths/data。不联网、不读取/写入真实用户数据或真实 Key。
/// </summary>
internal static class Program
{
    private const string DummyKey = "sk-h4-local-dummy-not-a-real-key";
    private static readonly List<(string Name, bool Ok, string Detail)> Results = new();
    private static readonly JsonSerializerOptions JsonOpts = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static string _dataDir = "";

    private static void Check(string name, bool ok, string detail = "")
    {
        Results.Add((name, ok, detail));
        Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {name}" + (detail.Length > 0 ? " | " + detail : ""));
    }

    private static int Main()
    {
        _dataDir = Path.Combine(Path.GetTempPath(), "gtbox-h4-local-harness-" + Guid.NewGuid().ToString("N"));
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
        using var fake = new FakeServer(_ => new FakeResponse { Status = 404, Body = "{}" });
        var glossary = BuildGlossary();
        await TestLegacyNoFallbackAsync(fake);
        await TestSkippedChainLegacyAsync(fake, glossary);
        await TestPrimary500ToLibreAsync(fake, glossary);
        await TestPrimary429AndChainOrderAsync(fake, glossary);
        await TestNonFallbackableErrorsAsync(fake, glossary);
        await TestInvalidResponseAndUsageAsync(fake, glossary);
        await TestTimeoutAndNetworkAsync(fake, glossary);
        await TestCancellationAsync(fake, glossary);
        await TestBudgetAsync(fake, glossary);
        await TestEnabledAndPaidProtectionAsync(fake, glossary);
        await TestGlossaryControlCacheAsync(fake, glossary);
        await TestHttpEndpointsAsync(fake, glossary);
    }

    // ───────────────────────────── 公共辅助 ─────────────────────────────

    private static GlossaryStore BuildGlossary()
    {
        var g = new GlossaryStore();
        g.Load();
        g.Entries.Clear();
        g.Entries.Add(new GlossaryEntry { Source = "Hero", Target = "英雄", Enabled = true });
        g.Entries.Add(new GlossaryEntry { Source = "Guild", Target = "公会", Enabled = true });
        g.Entries.Add(new GlossaryEntry { Source = "Hero", Target = "勇者", Enabled = true, GameId = "game-1" });
        g.Save();
        return g;
    }

    private static AppSettings MakeSettings(FakeServer fake, string primaryId, params string[] fallbackIds)
    {
        var s = AppSettings.CreateDefault();
        s.ProviderId = primaryId;
        s.SourceLang = "ja";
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
        s.FallbackAllowPaidProviders = false;
        s.FallbackProviderIds = fallbackIds.ToList();

        var oai = s.GetProvider("openai");
        oai.Enabled = true; oai.ApiKey = DummyKey; oai.BaseUrl = fake.BaseUrl + "/v1"; oai.Model = "fake-model";
        oai.MaxCharsPerRequest = 4000; oai.MaxTokens = 1024; oai.DisableThinking = true;
        var libre = s.GetProvider("libretranslate");
        libre.Enabled = true; libre.BaseUrl = fake.BaseUrl; libre.MaxCharsPerRequest = 4000;
        var google = s.GetProvider("google");
        google.Enabled = true; google.BaseUrl = fake.BaseUrl;
        var deepl = s.GetProvider("deepl");
        deepl.Enabled = true; deepl.ApiKey = DummyKey; deepl.BaseUrl = fake.BaseUrl;
        var echo = s.GetProvider("echo");
        echo.Enabled = true;
        return s;
    }

    private static (LocalTranslationServer Server, CallbackHook Hook) NewServer(
        AppSettings settings, GlossaryStore glossary, TranslationCache? cache = null, string? gameId = null)
    {
        var hook = new CallbackHook();
        var server = new LocalTranslationServer(0, settings, glossary, cache ?? new TranslationCache(), _ => hook.Increment())
        {
            GameId = gameId
        };
        return (server, hook);
    }

    private static string UsageText(AppSettings s)
        => $"{s.UsagePromptTokensTotal}/{s.UsageCompletionTokensTotal}/{s.UsageRequestsTotal} cumulative={UsageLedger.CumulativeTokens(s)}";

    private static string ResultText(LocalTranslationServer.ServerTranslationResult r)
        => $"ok={r.Ok} text=<<<{r.Text}>>> err=<<<{ProviderFallback.OneLine(r.Error, 200)}>>> provider={r.ProviderId}/{r.ProviderName} attempts={r.Attempts} fbAttempts={r.FallbackAttempts} fbUsed={r.FallbackUsed} errors={r.AttemptErrors.Count} tokens={r.PromptTokens}/{r.CompletionTokens}/{r.TotalTokens}";

    private static string ChatBody(string content, int prompt, int completion, int total, string finish = "stop", string reasoning = "")
    {
        var obj = new JsonObject
        {
            ["choices"] = new JsonArray
            {
                new JsonObject
                {
                    ["message"] = new JsonObject { ["content"] = content, ["reasoning_content"] = reasoning },
                    ["finish_reason"] = finish,
                }
            },
            ["usage"] = new JsonObject { ["prompt_tokens"] = prompt, ["completion_tokens"] = completion, ["total_tokens"] = total },
        };
        return obj.ToJsonString(JsonOpts);
    }

    private static FakeResponse ChatOk(FakeRequest req, int prompt, int completion, int total, Func<string, string>? translate = null)
    {
        var texts = TextsFromBody(req.Body);
        translate ??= t => "青：" + t;
        var content = JsonSerializer.Serialize(texts.Select(translate).ToList(), JsonOpts);
        return new FakeResponse { Status = 200, Body = ChatBody(content, prompt, completion, total) };
    }

    private static FakeResponse LibreOk(FakeRequest req, Func<string, string>? translate = null)
    {
        string q = "";
        try { q = JsonNode.Parse(req.Body)?["q"]?.GetValue<string>() ?? ""; } catch { }
        translate ??= t => t;
        var body = new JsonObject { ["translatedText"] = translate(q) }.ToJsonString(JsonOpts);
        return new FakeResponse { Status = 200, Body = body };
    }

    private static FakeResponse Status(int code, string body = "{\"error\":\"boom\"}")
        => new() { Status = code, Body = body };

    private static List<string> TextsFromBody(string body)
    {
        try
        {
            var root = JsonNode.Parse(body) as JsonObject;
            var msgs = root?["messages"] as JsonArray;
            var user = msgs is { Count: > 0 } ? msgs[^1]?["content"]?.GetValue<string>() ?? "" : "";
            const string marker = "待翻译文本（JSON 数组）：\n";
            var idx = user.LastIndexOf(marker, StringComparison.Ordinal);
            if (idx < 0) return new List<string>();
            var line = user[(idx + marker.Length)..].Split('\n')[0].Trim();
            return JsonSerializer.Deserialize<List<string>>(line) ?? new List<string>();
        }
        catch { return new List<string>(); }
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    // ───────────────────────────── 场景 ─────────────────────────────

    private static async Task TestLegacyNoFallbackAsync(FakeServer fake)
    {
        fake.Reset(req => req.Path == "/v1/chat/completions" ? ChatOk(req, 11, 7, 18, t => "青：" + t) : Status(404));
        var s = MakeSettings(fake, "openai");
        var (srv, hook) = NewServer(s, new GlossaryStore());
        var r = await srv.TranslateOneWithUsageAsync("こんにちは", "ja", "zh-CN", default);
        Check("旧路径：空回退链主引擎成功，行为/文案/usage 与旧版一致",
            r.Ok && r.Text == "青：こんにちは" && r.Error == "" && r.ProviderId == "openai" && r.ProviderName == "OpenAI 兼容接口"
            && r.Attempts == 1 && r.FallbackAttempts == 0 && !r.FallbackUsed && r.AttemptErrors.Count == 0
            && r.PromptTokens == 11 && r.CompletionTokens == 7 && r.TotalTokens == 18,
            ResultText(r));
        Check("旧路径：主成功只发 1 次请求、总账只记一次、不调用备用端点",
            fake.Count("POST", "/v1/chat/completions") == 1 && fake.Count("POST", "/translate") == 0
            && s.UsagePromptTokensTotal == 11 && s.UsageCompletionTokensTotal == 7 && s.UsageRequestsTotal == 1
            && hook.Count == 1 && srv.Errors == 0 && srv.CacheHits == 0,
            $"{UsageText(s)} hook={hook.Count} errors={srv.Errors} req={fake.Requests.Count}");

        var legacy = new LocalTranslationServer.ServerTranslationResult(true, "t", "", 1, 2, 3);
        var (lok, ltext, lerr, lp, lc, lt) = legacy;
        Check("兼容：ServerTranslationResult 旧 6 参构造与解构保持可用，新字段仅 init 可选属性",
            lok && ltext == "t" && lerr == "" && lp == 1 && lc == 2 && lt == 3
            && legacy.ProviderId == "" && legacy.Attempts == 0 && legacy.AttemptErrors.Count == 0,
            "legacy=" + ResultText(legacy));
    }

    private static async Task TestSkippedChainLegacyAsync(FakeServer fake, GlossaryStore glossary)
    {
        fake.Reset(req => req.Path == "/v1/chat/completions" ? Status(500) : LibreOk(req));
        var s = MakeSettings(fake, "openai", "libretranslate");
        s.GetProvider("libretranslate").Enabled = false;
        var plan = ProviderFallback.BuildPlan(s);
        Check("计划门控：唯一备用停用 → 计划无可用备用并标记原因",
            plan.Fallbacks.Count == 0 && plan.Skipped.Any(x => x.ProviderId == "libretranslate" && x.Reason.Contains("停用")),
            ProviderFallback.DescribePlan(plan));
        var (srv, hook) = NewServer(s, glossary);
        var r = await srv.TranslateOneWithUsageAsync("テスト", "ja", "zh-CN", default);
        Check("旧路径：回退链全部被跳过时退回主引擎单次尝试，错误文案仍是旧版原文（不追加角色前缀）",
            !r.Ok && r.ProviderId == "openai" && r.Attempts == 1 && r.FallbackAttempts == 0 && !r.FallbackUsed
            && r.AttemptErrors.Count == 1 && r.Error.Contains("接口请求失败（HTTP 500）") && !r.Error.Contains("主引擎")
            && r.Error.Contains("翻译服务暂时出错"),
            ResultText(r));
        Check("旧路径：跳过链时只请求主引擎 1 次、备用 0 次、server.Errors=1、无 usage",
            fake.Count("POST", "/v1/chat/completions") == 1 && fake.Count("POST", "/translate") == 0
            && srv.Errors == 1 && hook.Count == 0 && UsageLedger.CumulativeTokens(s) == 0,
            $"chat={fake.Count("POST", "/v1/chat/completions")} libre={fake.Count("POST", "/translate")} errors={srv.Errors}");
    }

    private static async Task TestPrimary500ToLibreAsync(FakeServer fake, GlossaryStore glossary)
    {
        fake.Reset(req => req.Path switch
        {
            "/v1/chat/completions" => Status(500),
            "/translate" => LibreOk(req, t => "备用译：" + t),
            _ => Status(404),
        });
        var s = MakeSettings(fake, "openai", "libretranslate");
        var (srv, _) = NewServer(s, glossary);
        var r = await srv.TranslateOneWithUsageAsync("こんにちは", "ja", "zh-CN", default);
        Check("回退：主 500 → 备用 LibreTranslate 成功，返回实际引擎/尝试次数/回退次数",
            r.Ok && r.Text == "备用译：こんにちは" && r.Error == "" && r.ProviderId == "libretranslate" && r.ProviderName == "LibreTranslate"
            && r.Attempts == 2 && r.FallbackAttempts == 1 && r.FallbackUsed && r.AttemptErrors.Count == 1
            && r.AttemptErrors[0].Contains("主引擎") && r.AttemptErrors[0].Contains("HTTP 500"),
            ResultText(r) + " firstErr=" + (r.AttemptErrors.FirstOrDefault() ?? ""));
        Check("回退：主/备各 1 次请求、备成功时 server.Errors 不增加、总账与回调不虚增",
            fake.Count("POST", "/v1/chat/completions") == 1 && fake.Count("POST", "/translate") == 1
            && srv.Errors == 0 && UsageLedger.CumulativeTokens(s) == 0 && s.UsageRequestsTotal == 0,
            $"reqs=[{string.Join(",", fake.Requests)}] errors={srv.Errors} ledger={UsageText(s)}");
    }

    private static async Task TestPrimary429AndChainOrderAsync(FakeServer fake, GlossaryStore glossary)
    {
        fake.Reset(req => req.Path == "/v1/chat/completions" ? Status(429) : Status(404));
        var s = MakeSettings(fake, "openai", "echo");
        var (srv, _) = NewServer(s, glossary);
        var r = await srv.TranslateOneWithUsageAsync("こんにちは", "ja", "zh-CN", default);
        Check("回退：主 429 → 备用 Echo（免 HTTP）成功",
            r.Ok && r.Text == "【译】こんにちは" && r.ProviderId == "echo" && r.ProviderName == "本地测试（回显）"
            && r.Attempts == 2 && r.FallbackAttempts == 1 && r.FallbackUsed && r.AttemptErrors.Count == 1
            && r.AttemptErrors[0].Contains("HTTP 429"),
            ResultText(r));
        Check("回退：429→Echo 只请求主 1 次，无 usage",
            fake.Count("POST", "/v1/chat/completions") == 1 && fake.Count("POST", "/translate") == 0 && srv.Errors == 0,
            $"reqs=[{string.Join(",", fake.Requests)}] errors={srv.Errors}");

        fake.Reset(req => req.Path switch
        {
            "/v1/chat/completions" => Status(500),
            "/translate" => Status(429),
            _ => Status(404),
        });
        s = MakeSettings(fake, "openai", "libretranslate", "echo");
        (srv, _) = NewServer(s, glossary);
        r = await srv.TranslateOneWithUsageAsync("チェーン", "ja", "zh-CN", default);
        Check("回退链：主 500 → 备用1 429 → 备用2 Echo 成功，按配置顺序继续且不回头",
            r.Ok && r.Text == "【译】チェーン" && r.ProviderId == "echo" && r.Attempts == 3 && r.FallbackAttempts == 2 && r.FallbackUsed
            && r.AttemptErrors.Count == 2 && r.AttemptErrors[0].Contains("主引擎") && r.AttemptErrors[1].Contains("备用引擎「LibreTranslate」")
            && fake.Count("POST", "/v1/chat/completions") == 1 && fake.Count("POST", "/translate") == 1
            && fake.Requests.SequenceEqual(new[] { "POST /v1/chat/completions", "POST /translate" }),
            ResultText(r) + " reqs=[" + string.Join(",", fake.Requests) + "]");
    }

    private static async Task TestNonFallbackableErrorsAsync(FakeServer fake, GlossaryStore glossary)
    {
        var cases = new (int Status, string Reason)[]
        {
            (401, "认证失败（401/403）"),
            (403, "认证失败（401/403）"),
            (402, "额度或余额不足"),
            (456, "额度或余额不足"),
            (400, "请求或配置错误（4xx）"),
            (404, "请求或配置错误（4xx）"),
        };
        foreach (var (status, reason) in cases)
        {
            fake.Reset(req => req.Path switch
            {
                "/v1/chat/completions" => Status(status),
                "/translate" => LibreOk(req, t => "不应被调用：" + t),
                _ => Status(404),
            });
            var s = MakeSettings(fake, "openai", "libretranslate");
            var (srv, _) = NewServer(s, glossary);
            var r = await srv.TranslateOneWithUsageAsync("不可回退", "ja", "zh-CN", default);
            Check($"不可回退：主 HTTP {status} 不尝试备用、错误写明原因且仅主 1 次请求",
                !r.Ok && r.ProviderId == "openai" && r.Attempts == 1 && r.FallbackAttempts == 0 && !r.FallbackUsed
                && r.AttemptErrors.Count == 2 && r.AttemptErrors.Any(e => e.Contains(reason)) && r.Error.Contains("未尝试后续备用引擎")
                && r.Error.Contains("HTTP " + status) && fake.Count("POST", "/v1/chat/completions") == 1
                && fake.Count("POST", "/translate") == 0 && srv.Errors == 1,
                ResultText(r));
        }

        fake.Reset(req => ChatOk(req, 1, 1, 2));
        var noKeySettings = MakeSettings(fake, "openai", "echo");
        noKeySettings.GetProvider("openai").ApiKey = "";
        var (noKeySrv, _) = NewServer(noKeySettings, glossary);
        var noKey = await noKeySrv.TranslateOneWithUsageAsync("こんにちは", "ja", "zh-CN", default);
        Check("不可回退：主引擎缺 Key → 不回退、不发 HTTP、中文错误含配置缺失原因",
            !noKey.Ok && noKey.Attempts == 1 && noKey.FallbackAttempts == 0 && !noKey.FallbackUsed
            && fake.Count("POST", "/v1/chat/completions") == 0 && noKey.Error.Contains("未填写 API Key")
            && noKey.AttemptErrors.Any(e => e.Contains("配置缺失")) && noKey.Error.Contains("未尝试后续备用引擎"),
            ResultText(noKey));
    }

    private static async Task TestInvalidResponseAndUsageAsync(FakeServer fake, GlossaryStore glossary)
    {
        fake.Reset(req => req.Path switch
        {
            "/v1/chat/completions" => new FakeResponse { Status = 200, Body = "这不是 JSON" },
            "/translate" => LibreOk(req, t => "坏响应后：" + t),
            _ => Status(404),
        });
        var s = MakeSettings(fake, "openai", "libretranslate");
        var (srv, _) = NewServer(s, glossary);
        var r = await srv.TranslateOneWithUsageAsync("こんにちは", "ja", "zh-CN", default);
        Check("回退：主 200 非 JSON 无效响应 → 备用 Libre 成功",
            r.Ok && r.Text == "坏响应后：こんにちは" && r.ProviderId == "libretranslate" && r.FallbackUsed
            && r.Attempts == 2 && r.AttemptErrors.Count == 1 && r.AttemptErrors[0].Contains("无法解析")
            && fake.Count("POST", "/v1/chat/completions") == 1 && fake.Count("POST", "/translate") == 1,
            ResultText(r) + " firstErr=" + (r.AttemptErrors.FirstOrDefault() ?? ""));

        // 主引擎 200 空正文但返回 usage 50/10/60 → 应回退 Echo，失败尝试 usage 入账且只记一次。
        fake.Reset(req => req.Path == "/v1/chat/completions"
            ? new FakeResponse { Status = 200, Body = ChatBody("", 50, 10, 60) }
            : Status(404));
        s = MakeSettings(fake, "openai", "echo");
        (srv, var hook) = NewServer(s, glossary);
        r = await srv.TranslateOneWithUsageAsync("こんにちは", "ja", "zh-CN", default);
        Check("回退 usage：主空正文带 usage 60 → Echo 成功，结果 usage 回退成功那次（0），错误摘要保留",
            r.Ok && r.Text == "【译】こんにちは" && r.ProviderId == "echo" && r.FallbackUsed && r.Attempts == 2
            && r.AttemptErrors.Count == 1 && r.AttemptErrors[0].Contains("没有返回译文")
            && r.PromptTokens == 0 && r.CompletionTokens == 0 && r.TotalTokens == 0,
            ResultText(r) + " firstErr=" + (r.AttemptErrors.FirstOrDefault() ?? ""));
        Check("回退 usage：失败尝试的 50/10 只入账一次，回调一次、UsageRequests=1",
            s.UsagePromptTokensTotal == 50 && s.UsageCompletionTokensTotal == 10 && s.UsageRequestsTotal == 1
            && UsageLedger.CumulativeTokens(s) == 60 && hook.Count == 1 && srv.Errors == 0,
            $"{UsageText(s)} hook={hook.Count} errors={srv.Errors}");

        // 主空正文带 usage 40/20/60 → Libre 成功：总账仍是 60（不重复），成功结果 usage 为 Libre 的 0。
        fake.Reset(req => req.Path == "/v1/chat/completions"
            ? new FakeResponse { Status = 200, Body = ChatBody("", 40, 20, 60) }
            : req.Path == "/translate" ? LibreOk(req, t => "Libre：" + t) : Status(404));
        s = MakeSettings(fake, "openai", "libretranslate");
        (srv, hook) = NewServer(s, glossary);
        r = await srv.TranslateOneWithUsageAsync("こんにちは", "ja", "zh-CN", default);
        Check("回退 usage：主空正文 60 → Libre 成功，只入账 60 一次（40+20）且结果 tokens=0",
            r.Ok && r.Text == "Libre：こんにちは" && r.ProviderId == "libretranslate" && r.FallbackUsed
            && s.UsagePromptTokensTotal == 40 && s.UsageCompletionTokensTotal == 20 && s.UsageRequestsTotal == 1
            && UsageLedger.CumulativeTokens(s) == 60 && hook.Count == 1 && r.TotalTokens == 0,
            ResultText(r) + " " + UsageText(s) + $" hook={hook.Count}");
    }

    private static async Task TestTimeoutAndNetworkAsync(FakeServer fake, GlossaryStore glossary)
    {
        fake.Reset(req => req.Path switch
        {
            "/v1/chat/completions" => Status(408),
            "/translate" => LibreOk(req, t => "408后：" + t),
            _ => Status(404),
        });
        var s = MakeSettings(fake, "openai", "libretranslate");
        var (srv, _) = NewServer(s, glossary);
        var r = await srv.TranslateOneWithUsageAsync("こんにちは", "ja", "zh-CN", default);
        Check("回退：主 HTTP 408（超时分类）→ 备用 Libre 成功",
            r.Ok && r.Text == "408后：こんにちは" && r.ProviderId == "libretranslate" && r.FallbackUsed
            && r.Attempts == 2 && r.AttemptErrors.Count == 1 && r.AttemptErrors[0].Contains("HTTP 408"),
            ResultText(r));

        // 连接拒绝（网络错误）：主 BaseUrl 指向已关闭的本机端口 → 回退 Echo。
        var deadPort = FreePort();
        fake.Reset(_ => Status(404));
        s = MakeSettings(fake, "openai", "echo");
        s.GetProvider("openai").BaseUrl = $"http://127.0.0.1:{deadPort}/v1";
        s.TimeoutSeconds = 2;
        (srv, _) = NewServer(s, glossary);
        r = await srv.TranslateOneWithUsageAsync("こんにちは", "ja", "zh-CN", default);
        Check("回退：主连接拒绝（网络错误）→ 备用 Echo 成功，零 HTTP 请求、零 usage",
            r.Ok && r.Text == "【译】こんにちは" && r.ProviderId == "echo" && r.FallbackUsed
            && r.Attempts == 2 && r.FallbackAttempts == 1 && r.AttemptErrors.Count == 1
            && r.AttemptErrors[0].Contains("主引擎") && r.AttemptErrors[0].Contains("无法连接")
            && fake.Requests.Count == 0 && UsageLedger.CumulativeTokens(s) == 0,
            ResultText(r) + " firstErr=" + (r.AttemptErrors.FirstOrDefault() ?? ""));

        // 真实 HttpClient 超时（服务端延迟 12s，HttpClient 下限 10s）→ 回退 Echo，不应拖到 12s。
        fake.Reset(req => req.Path == "/v1/chat/completions"
            ? new FakeResponse { Status = 200, Body = ChatBody("[\"迟到的译文\"]", 9, 9, 18), DelayMs = 12000 }
            : Status(404));
        s = MakeSettings(fake, "openai", "echo");
        s.TimeoutSeconds = 1; // 本机服务沿用 Math.Max(10, TimeoutSeconds) 的 HttpClient 超时下限
        (srv, _) = NewServer(s, glossary);
        var sw = Stopwatch.StartNew();
        r = await srv.TranslateOneWithUsageAsync("タイムアウト", "ja", "zh-CN", default);
        sw.Stop();
        Check("回退：真实请求超时（约 10s）→ 备用 Echo 成功，错误摘要含超时",
            r.Ok && r.Text == "【译】タイムアウト" && r.ProviderId == "echo" && r.FallbackUsed && r.Attempts == 2
            && r.AttemptErrors.Count == 1 && r.AttemptErrors[0].Contains("超时")
            && fake.Count("POST", "/v1/chat/completions") == 1 && sw.ElapsedMilliseconds >= 8500 && sw.ElapsedMilliseconds < 16000,
            ResultText(r) + $" elapsed={sw.ElapsedMilliseconds}ms");
    }

    private static async Task TestCancellationAsync(FakeServer fake, GlossaryStore glossary)
    {
        // 已取消的 token：立即停，0 HTTP 请求、不回退。
        fake.Reset(req => ChatOk(req, 1, 1, 2));
        var s = MakeSettings(fake, "openai", "libretranslate");
        var (srv, hook) = NewServer(s, glossary);
        using var pre = new CancellationTokenSource();
        pre.Cancel();
        var r = await srv.TranslateOneWithUsageAsync("こんにちは", "ja", "zh-CN", pre.Token);
        Check("取消：进入时已取消 → 0 HTTP 请求、立即失败、不尝试备用、不记 usage",
            !r.Ok && r.Attempts == 1 && r.FallbackAttempts == 0 && !r.FallbackUsed && r.Error.Length > 0
            && fake.Count("POST", "/v1/chat/completions") == 0 && fake.Count("POST", "/translate") == 0
            && UsageLedger.CumulativeTokens(s) == 0 && hook.Count == 0,
            ResultText(r) + " reqs=" + fake.Requests.Count);

        // 主请求进行中取消：返回后不尝试备用。
        fake.Reset(req => req.Path switch
        {
            "/v1/chat/completions" => new FakeResponse { Status = 200, Body = ChatBody("[\"迟到\"]", 5, 5, 10), DelayMs = 5000 },
            "/translate" => LibreOk(req), // 不应被调用
            _ => Status(404),
        });
        s = MakeSettings(fake, "openai", "libretranslate");
        (srv, hook) = NewServer(s, glossary);
        using var mid = new CancellationTokenSource();
        var task = srv.TranslateOneWithUsageAsync("キャンセル", "ja", "zh-CN", mid.Token);
        var deadline = Environment.TickCount64 + 2500;
        while (fake.Count("POST", "/v1/chat/completions") < 1 && Environment.TickCount64 < deadline)
            await Task.Delay(20);
        mid.Cancel();
        var sw = Stopwatch.StartNew();
        r = await task;
        sw.Stop();
        Check("取消：主请求在途取消 → 快速返回（<2s）、备用 0 请求、FallbackUsed=false、Errors=1",
            !r.Ok && r.Attempts == 1 && r.FallbackAttempts == 0 && !r.FallbackUsed
            && sw.ElapsedMilliseconds < 2000 && fake.Count("POST", "/v1/chat/completions") == 1
            && fake.Count("POST", "/translate") == 0 && srv.Errors == 1 && UsageLedger.CumulativeTokens(s) == 0,
            ResultText(r) + $" elapsed={sw.ElapsedMilliseconds}ms reqs=[{string.Join(",", fake.Requests)}]");
    }

    private static async Task TestBudgetAsync(FakeServer fake, GlossaryStore glossary)
    {
        // 入口预算拦截：0 请求。
        fake.Reset(req => req.Path == "/v1/chat/completions" ? Status(500) : LibreOk(req));
        var s = MakeSettings(fake, "openai", "libretranslate", "echo");
        s.UsagePromptTokensTotal = 70;
        s.UsageCompletionTokensTotal = 30;
        s.UsageBudgetTokens = 100;
        var (srv, hook) = NewServer(s, glossary);
        var r = await srv.TranslateOneWithUsageAsync("予算超過", "ja", "zh-CN", default);
        Check("预算：入口已达上限 → 中文预算提示、0 尝试、主/备均 0 请求、Errors 不增加",
            !r.Ok && r.Error.Contains("预算上限") && r.Attempts == 0 && r.FallbackAttempts == 0 && !r.FallbackUsed
            && fake.Requests.Count == 0 && srv.Errors == 0 && hook.Count == 0 && s.UsagePromptTokensTotal == 70 && s.UsageCompletionTokensTotal == 30,
            ResultText(r) + $" reqs={fake.Requests.Count} {UsageText(s)}");

        // 主失败但已产生 usage 推过预算：回退前复查 → 绝不请求备用。
        fake.Reset(req => req.Path == "/v1/chat/completions"
            ? new FakeResponse { Status = 200, Body = ChatBody("", 80, 25, 105) }
            : req.Path == "/translate" ? LibreOk(req, t => "不应被调用：" + t) : Status(404));
        s = MakeSettings(fake, "openai", "libretranslate", "echo");
        s.UsageBudgetTokens = 100;
        (srv, hook) = NewServer(s, glossary);
        r = await srv.TranslateOneWithUsageAsync("途中予算", "ja", "zh-CN", default);
        Check("预算：主失败 usage 105 推过预算 100 → 回退前熔断，备用 0 请求、中文含预算上限/后续备用引擎",
            !r.Ok && r.Error.Contains("预算上限") && r.Error.Contains("后续备用引擎") && r.Attempts == 1 && r.FallbackAttempts == 0
            && !r.FallbackUsed && fake.Count("POST", "/v1/chat/completions") == 1 && fake.Count("POST", "/translate") == 0
            && r.PromptTokens == 80 && r.CompletionTokens == 25 && r.TotalTokens == 105,
            ResultText(r));
        Check("预算：熔断前失败尝试 usage 80/25 正常入账一次、回调一次、Errors 不增加",
            s.UsagePromptTokensTotal == 80 && s.UsageCompletionTokensTotal == 25 && s.UsageRequestsTotal == 1
            && UsageLedger.CumulativeTokens(s) == 105 && hook.Count == 1 && srv.Errors == 0,
            $"{UsageText(s)} hook={hook.Count} errors={srv.Errors}");

        // 主失败后仍在预算内 → 允许回退。
        fake.Reset(req => req.Path == "/v1/chat/completions"
            ? new FakeResponse { Status = 200, Body = ChatBody("", 30, 10, 40) }
            : req.Path == "/translate" ? LibreOk(req, t => "予算内：" + t) : Status(404));
        s = MakeSettings(fake, "openai", "libretranslate");
        s.UsageBudgetTokens = 100;
        (srv, hook) = NewServer(s, glossary);
        r = await srv.TranslateOneWithUsageAsync("まだ予算内", "ja", "zh-CN", default);
        Check("预算：主失败 usage 40 未达上限 100 → 仍回退 Libre 成功，总账 40/10 只记一次",
            r.Ok && r.Text == "予算内：まだ予算内" && r.ProviderId == "libretranslate" && r.FallbackUsed && r.Attempts == 2
            && s.UsagePromptTokensTotal == 30 && s.UsageCompletionTokensTotal == 10 && s.UsageRequestsTotal == 1
            && UsageLedger.CumulativeTokens(s) == 40 && hook.Count == 1 && fake.Count("POST", "/translate") == 1,
            ResultText(r) + " " + UsageText(s));
    }

    private static async Task TestEnabledAndPaidProtectionAsync(FakeServer fake, GlossaryStore glossary)
    {
        fake.Reset(req => req.Path switch
        {
            "/v1/chat/completions" => Status(500),
            "/translate" => LibreOk(req, t => "不应被调用：" + t),
            _ => Status(404),
        });
        var s = MakeSettings(fake, "openai", "libretranslate", "echo");
        s.GetProvider("libretranslate").Enabled = false;
        var plan = ProviderFallback.BuildPlan(s);
        var (srv, _) = NewServer(s, glossary);
        var r = await srv.TranslateOneWithUsageAsync("こんにちは", "ja", "zh-CN", default);
        Check("门控：ProviderEnabled=false 的备用被跳过，后续已启用备用 Echo 接手成功",
            plan.Fallbacks.Select(p => p.Id).SequenceEqual(new[] { "echo" })
            && plan.Skipped.Any(x => x.ProviderId == "libretranslate" && x.Reason.Contains("停用"))
            && r.Ok && r.Text == "【译】こんにちは" && r.ProviderId == "echo" && r.FallbackUsed
            && r.Attempts == 2 && r.FallbackAttempts == 1 && fake.Count("POST", "/v1/chat/completions") == 1
            && fake.Count("POST", "/translate") == 0 && fake.Count("POST", "/v2/translate") == 0,
            ResultText(r) + " reqs=[" + string.Join(",", fake.Requests) + "]");

        // 付费保护：主 libre 失败，付费备用 openai 在未授权时被跳过（等价旧路径只试主）；授权后才进入链。
        fake.Reset(req => req.Path switch
        {
            "/translate" => Status(500),
            "/v1/chat/completions" => ChatOk(req, 5, 5, 10, t => "OpenAI：" + t),
            _ => Status(404),
        });
        s = MakeSettings(fake, "libretranslate", "openai");
        var paidPlan = ProviderFallback.BuildPlan(s);
        var (paidSrv, _) = NewServer(s, glossary);
        r = await paidSrv.TranslateOneWithUsageAsync("こんにちは", "ja", "zh-CN", default);
        Check("付费保护：未开启 FallbackAllowPaidProviders 时 openai 备用被跳过并说明费用原因",
            paidPlan.Fallbacks.Count == 0 && paidPlan.Skipped.Any(x => x.ProviderId == "openai" && x.Reason.Contains("费用"))
            && !r.Ok && r.Attempts == 1 && r.FallbackAttempts == 0 && !r.FallbackUsed
            && fake.Count("POST", "/translate") == 1 && fake.Count("POST", "/v1/chat/completions") == 0
            && r.Error.Contains("LibreTranslate HTTP 500") && !r.Error.Contains("主引擎"),
            ResultText(r) + " plan=" + ProviderFallback.DescribePlan(paidPlan));

        fake.Reset(req => req.Path switch
        {
            "/translate" => Status(500),
            "/v1/chat/completions" => ChatOk(req, 5, 5, 10, t => "OpenAI：" + t),
            _ => Status(404),
        });
        s = MakeSettings(fake, "libretranslate", "openai");
        s.FallbackAllowPaidProviders = true;
        var (paidOkSrv, hook) = NewServer(s, glossary);
        r = await paidOkSrv.TranslateOneWithUsageAsync("こんにちは", "ja", "zh-CN", default);
        Check("付费保护：显式允许后付费备用 OpenAI 兼容接口接手成功，usage 5/5/10 入账一次",
            r.Ok && r.Text == "OpenAI：こんにちは" && r.ProviderId == "openai" && r.ProviderName == "OpenAI 兼容接口"
            && r.FallbackUsed && r.Attempts == 2 && r.FallbackAttempts == 1
            && r.PromptTokens == 5 && r.CompletionTokens == 5 && r.TotalTokens == 10
            && fake.Count("POST", "/translate") == 1 && fake.Count("POST", "/v1/chat/completions") == 1
            && s.UsagePromptTokensTotal == 5 && s.UsageCompletionTokensTotal == 5 && s.UsageRequestsTotal == 1 && hook.Count == 1,
            ResultText(r) + " " + UsageText(s));
    }

    private static async Task TestGlossaryControlCacheAsync(FakeServer fake, GlossaryStore glossary)
    {
        const string source = "Hero は \\N[1] を Guild に";
        fake.Reset(req => req.Path switch
        {
            "/v1/chat/completions" => Status(500),
            "/translate" => LibreOk(req, t => "备用：" + t),
            _ => Status(404),
        });
        var s = MakeSettings(fake, "openai", "libretranslate");
        s.UseGlossary = true;
        s.ProtectControlCodes = true;
        s.GlossaryEnforce = true;
        s.CacheEnabled = true;
        var cache = new TranslationCache();
        var (srv, hook) = NewServer(s, glossary, cache, gameId: "game-1");
        var r1 = await srv.TranslateOneWithUsageAsync(source, "ja", "zh-CN", default);
        Check("保护/还原：主 500 → 备用 Libre 成功后仍按 GameId 还原术语与控制码（Hero→勇者、Guild→公会、\\N[1]）",
            r1.Ok && r1.Text == "备用：勇者 は \\N[1] を 公会 に" && r1.ProviderId == "libretranslate" && r1.FallbackUsed
            && r1.Attempts == 2 && fake.Count("POST", "/translate") == 1,
            ResultText(r1));
        string sentQ = "";
        var libreReq = fake.Find("POST", "/translate").LastOrDefault();
        if (libreReq is not null)
        {
            try { sentQ = JsonNode.Parse(libreReq.Body)?["q"]?.GetValue<string>() ?? ""; } catch { }
        }
        Check("保护/还原：发给备用引擎的是占位符文本（不含 Hero/Guild/\\N[1]），术语与控制码互不干扰",
            sentQ.Length > 0 && sentQ.Contains("⟦G1⟧") && sentQ.Contains("〖") && sentQ.Contains("〗")
            && !sentQ.Contains("Hero") && !sentQ.Contains("Guild") && !sentQ.Contains("\\N[1]"),
            "q=<<<" + sentQ + ">>>");

        // 缓存命中：即使现在把预算设为已达上限，也应 0 请求直接返回同一译文，不调用任何 provider。
        s.UsagePromptTokensTotal = 1;
        s.UsageCompletionTokensTotal = 0;
        s.UsageBudgetTokens = 1;
        var chatBefore = fake.Count("POST", "/v1/chat/completions");
        var libreBefore = fake.Count("POST", "/translate");
        var hookBefore = hook.Count;
        var r2 = await srv.TranslateOneWithUsageAsync(source, "ja", "zh-CN", default);
        Check("缓存：同一文本二次请求命中缓存 → 0 新请求/0 usage/0 回调，预算拦截前直接返回旧译文",
            r2.Ok && r2.Text == "备用：勇者 は \\N[1] を 公会 に" && r2.TotalTokens == 0 && r2.Attempts == 0
            && r2.FallbackAttempts == 0 && !r2.FallbackUsed && r2.AttemptErrors.Count == 0 && srv.CacheHits == 1
            && fake.Count("POST", "/v1/chat/completions") == chatBefore && fake.Count("POST", "/translate") == libreBefore
            && hook.Count == hookBefore && UsageLedger.CumulativeTokens(s) == 1,
            ResultText(r2) + $" cacheHits={srv.CacheHits} chat={fake.Count("POST", "/v1/chat/completions")} libre={fake.Count("POST", "/translate")}");

        // 无 GameId：只命中全局术语 Hero→英雄，其余还原逻辑一致。
        fake.Reset(req => req.Path switch
        {
            "/v1/chat/completions" => Status(500),
            "/translate" => LibreOk(req, t => "备用：" + t),
            _ => Status(404),
        });
        var sGlobal = MakeSettings(fake, "openai", "libretranslate");
        sGlobal.UseGlossary = true;
        sGlobal.ProtectControlCodes = true;
        sGlobal.GlossaryEnforce = true;
        var (globalSrv, _) = NewServer(sGlobal, glossary);
        var r3 = await globalSrv.TranslateOneWithUsageAsync(source, "ja", "zh-CN", default);
        Check("GameId 语义不变：未指定 GameId 时使用全局术语（Hero→英雄），回退成功后控制码仍还原",
            r3.Ok && r3.Text == "备用：英雄 は \\N[1] を 公会 に" && r3.ProviderId == "libretranslate" && r3.FallbackUsed,
            ResultText(r3));
    }

    private static async Task TestHttpEndpointsAsync(FakeServer fake, GlossaryStore glossary)
    {
        fake.Reset(req => req.Path switch
        {
            "/v1/chat/completions" => Status(500),
            "/translate" => LibreOk(req, t => "HTTP备用：" + t),
            _ => Status(404),
        });
        var s = MakeSettings(fake, "openai", "libretranslate");
        var port = FreePort();
        var hook = new CallbackHook();
        var srv = new LocalTranslationServer(port, s, glossary, new TranslationCache(), _ => hook.Increment());
        var (started, msg) = srv.Start();
        Check("HTTP 本机服务：启动", started, msg);
        if (!started) return;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var baseUrl = $"http://127.0.0.1:{port}";
            var getResp = await http.GetAsync(baseUrl + "/translate?text=" + WebUtility.UrlEncode("こんにちは"));
            var getText = await getResp.Content.ReadAsStringAsync();
            Check("HTTP /translate：主 500 → 备用 Libre 成功并返回 200 译文",
                getResp.IsSuccessStatusCode && getText == "HTTP备用：こんにちは",
                $"status={(int)getResp.StatusCode} body=<<<{getText}>>>");
            var chatResp = await http.PostAsync(baseUrl + "/v1/chat/completions",
                new StringContent("{\"model\":\"gtbox\",\"messages\":[{\"role\":\"user\",\"content\":\"こんにちは\"}]}", Encoding.UTF8, "application/json"));
            var chatText = await chatResp.Content.ReadAsStringAsync();
            JsonNode? node = null;
            try { node = JsonNode.Parse(chatText); } catch { }
            Check("HTTP /v1/chat/completions：经回退链返回 200、译文正确、model 仍为 gtbox-主引擎、usage=0",
                chatResp.IsSuccessStatusCode && node?["choices"]?[0]?["message"]?["content"]?.GetValue<string>() == "HTTP备用：こんにちは"
                && node?["model"]?.GetValue<string>() == "gtbox-openai"
                && node?["usage"]?["total_tokens"]?.GetValue<long>() == 0,
                $"status={(int)chatResp.StatusCode} body={ProviderFallback.OneLine(chatText, 260)}");
            Check("HTTP 本机服务：两次请求各自主 1 次 + 备 1 次，无 usage、Errors=0、回调=0",
                fake.Count("POST", "/v1/chat/completions") == 2 && fake.Count("POST", "/translate") == 2
                && srv.Errors == 0 && hook.Count == 0 && UsageLedger.CumulativeTokens(s) == 0,
                $"chat={fake.Count("POST", "/v1/chat/completions")} libre={fake.Count("POST", "/translate")} errors={srv.Errors}");
        }
        finally
        {
            srv.Stop();
            srv.Dispose();
        }
        Check("HTTP 本机服务：停止", !srv.Running);
    }
}

internal sealed class CallbackHook
{
    private int _count;
    public int Count => Volatile.Read(ref _count);
    public void Increment() => Interlocked.Increment(ref _count);
}

internal sealed class FakeRequest
{
    public string Method { get; init; } = "";
    public string Path { get; init; } = "";
    public string RawPath { get; init; } = "";
    public string Body { get; init; } = "";
}

internal sealed class FakeResponse
{
    public int Status { get; init; } = 200;
    public string Body { get; init; } = "{}";
    public string ContentType { get; init; } = "application/json";
    public int DelayMs { get; init; }
}

/// <summary>仅监听 127.0.0.1 的极简假 OpenAI 兼容/LibreTranslate 服务（TcpListener，无需管理员/URL ACL）。</summary>
internal sealed class FakeServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _loop;
    private readonly object _gate = new();
    private readonly List<FakeRequest> _requests = new();
    private Func<FakeRequest, FakeResponse> _handler;

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
    public string BaseUrl => "http://127.0.0.1:" + Port;

    public FakeServer(Func<FakeRequest, FakeResponse> handler)
    {
        _handler = handler;
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        _loop = Task.Run(AcceptLoopAsync);
    }

    public void Reset(Func<FakeRequest, FakeResponse> handler)
    {
        lock (_gate) { _handler = handler; _requests.Clear(); }
    }

    public int Count(string method, string path)
    {
        lock (_gate) return _requests.Count(r => r.Method == method && r.Path == path);
    }

    public List<FakeRequest> Find(string method, string path)
    {
        lock (_gate) return _requests.Where(r => r.Method == method && r.Path == path).ToList();
    }

    public List<string> Requests
    {
        get { lock (_gate) return _requests.Select(r => r.Method + " " + r.Path).ToList(); }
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
                var buf = new List<byte>(4096);
                var chunk = new byte[4096];
                int headerEnd = -1;
                while (headerEnd < 0 && buf.Count < 2_000_000)
                {
                    int n = await stream.ReadAsync(chunk.AsMemory(0, chunk.Length), _cts.Token);
                    if (n <= 0) return;
                    for (int i = 0; i < n; i++) buf.Add(chunk[i]);
                    headerEnd = FindHeaderEnd(buf);
                }
                if (headerEnd < 0) return;
                var headerText = Encoding.ASCII.GetString(buf.GetRange(0, headerEnd).ToArray());
                var lines = headerText.Split("\r\n");
                var first = lines[0].Split(' ');
                var method = first.Length > 0 ? first[0] : "";
                var rawPath = first.Length > 1 ? first[1] : "/";
                var qi = rawPath.IndexOf('?');
                var path = qi >= 0 ? rawPath[..qi] : rawPath;
                int contentLength = 0;
                foreach (var l in lines.Skip(1))
                {
                    int c = l.IndexOf(':');
                    if (c <= 0) continue;
                    if (l[..c].Trim().Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                        int.TryParse(l[(c + 1)..].Trim(), out contentLength);
                }
                var bodyBytes = new List<byte>(Math.Max(0, buf.Count - (headerEnd + 4)));
                for (int i = headerEnd + 4; i < buf.Count; i++) bodyBytes.Add(buf[i]);
                while (bodyBytes.Count < contentLength)
                {
                    int want = Math.Min(chunk.Length, contentLength - bodyBytes.Count);
                    int n = await stream.ReadAsync(chunk.AsMemory(0, want), _cts.Token);
                    if (n <= 0) break;
                    for (int i = 0; i < n; i++) bodyBytes.Add(chunk[i]);
                }
                var req = new FakeRequest
                {
                    Method = method, Path = path, RawPath = rawPath,
                    Body = Encoding.UTF8.GetString(bodyBytes.Take(Math.Min(contentLength, bodyBytes.Count)).ToArray()),
                };
                Func<FakeRequest, FakeResponse> handler;
                lock (_gate) { _requests.Add(req); handler = _handler; }
                var resp = handler(req) ?? new FakeResponse { Status = 404, Body = "{}" };
                if (resp.DelayMs > 0) await Task.Delay(resp.DelayMs, _cts.Token);
                var body = Encoding.UTF8.GetBytes(resp.Body);
                var head = $"HTTP/1.1 {resp.Status} {Reason(resp.Status)}\r\nContent-Type: {resp.ContentType}; charset=utf-8\r\n" +
                           $"Content-Length: {body.Length}\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(head), _cts.Token);
                await stream.WriteAsync(body, _cts.Token);
                await stream.FlushAsync(_cts.Token);
            }
            catch { /* 客户端取消/断开或测试服务端关闭：静默忽略 */ }
        }
    }

    private static int FindHeaderEnd(List<byte> b)
    {
        for (int i = 3; i < b.Count; i++)
            if (b[i - 3] == 13 && b[i - 2] == 10 && b[i - 1] == 13 && b[i] == 10) return i - 3;
        return -1;
    }

    private static string Reason(int status) => status switch
    {
        200 => "OK", 400 => "Bad Request", 401 => "Unauthorized", 402 => "Payment Required", 403 => "Forbidden",
        404 => "Not Found", 408 => "Request Timeout", 429 => "Too Many Requests", 500 => "Internal Server Error",
        502 => "Bad Gateway", 503 => "Service Unavailable", _ => "Status",
    };

    public void Dispose()
    {
        try { _cts.Cancel(); } catch { }
        try { _listener.Stop(); } catch { }
        try { _loop.Wait(500); } catch { }
    }
}
