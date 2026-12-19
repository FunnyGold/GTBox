using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.H4.Harness;

internal static class Program
{
    private static readonly List<(string Name, bool Ok, string Detail)> Results = new();
    private static readonly JsonSerializerOptions JsonOpts = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private const string DummyKey = "sk-h4-dummy-not-a-real-key";

    private static void Check(string name, bool ok, string detail = "")
    {
        Results.Add((name, ok, detail));
        Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {name}" + (detail.Length > 0 ? " | " + detail : ""));
    }

    private static int Main()
    {
        try { RunAllAsync().GetAwaiter().GetResult(); }
        catch (Exception ex)
        {
            Check("H4 harness 未捕获异常", false, ex.GetType().Name + ": " + ex.Message);
            Console.WriteLine(ex.StackTrace);
        }
        var passed = Results.Count(r => r.Ok);
        var total = Results.Count;
        Console.WriteLine($"SUMMARY: {passed}/{total} passed");
        return passed == total ? 0 : 1;
    }

    private static async Task RunAllAsync()
    {
        using var server = new FakeServer(_ => new FakeResponse { Status = 404, Body = "{}" });

        TestSettingsCompat();
        TestPlanGating();
        TestNoFallbackLegacyPath(server);
        await TestFallbackBasicsAsync(server);
        await TestNoFallbackErrorsAsync(server);
        await TestCancellationAndBudgetAsync(server);
        await TestRetryAndTimeoutAsync(server);
        await TestUsageAccountingWithFallbackAsync(server);
        await TestGlossaryAsync(server);
        await TestHealthAsync(server);
    }

    // ───────────────────────────── 设置兼容 ─────────────────────────────

    private static void TestSettingsCompat()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gtbox-h4-harness-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            AppPaths.Initialize(dir);
            if (!string.Equals(Path.GetFullPath(AppPaths.DataDir), Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase))
            {
                Check("旧 settings 兼容：测试目录可用（拒绝回退真实数据目录）", false, "DataDir=" + AppPaths.DataDir);
                return;
            }
            // 旧版 JSON：没有 FallbackProviderIds / FallbackAllowPaidProviders；保持 1.85.42 的关键字段。
            var oldJson = """
            {
              "Version": 1,
              "SourceLang": "ja",
              "TargetLang": "zh-CN",
              "ProviderId": "openai",
              "TimeoutSeconds": 45,
              "RetryCount": 1,
              "UsageBudgetTokens": 5000,
              "UsagePromptTokensTotal": 120,
              "UsageCompletionTokensTotal": 80,
              "UsageRequestsTotal": 3,
              "Providers": [
                { "Id": "openai", "Enabled": true, "ApiKey": "sk-old-dummy", "BaseUrl": "http://127.0.0.1:9/v1", "Model": "old-model", "MaxTokens": 1024 },
                { "Id": "echo", "Enabled": true, "MaxCharsPerRequest": 5000, "RequestsPerSecond": 100 }
              ]
            }
            """;
            File.WriteAllText(AppPaths.SettingsFile, oldJson, new UTF8Encoding(false));
            var loaded = SettingsStore.Load();
            Check("旧 settings 兼容：缺新字段时正常加载，回退默认关闭，旧字段保留",
                loaded.ProviderId == "openai" && loaded.RetryCount == 1 && loaded.UsageBudgetTokens == 5000
                && loaded.UsagePromptTokensTotal == 120 && loaded.UsageCompletionTokensTotal == 80 && loaded.UsageRequestsTotal == 3
                && loaded.GetProvider("openai").Model == "old-model" && loaded.FallbackProviderIds is { Count: 0 }
                && !loaded.FallbackAllowPaidProviders,
                $"fallback={loaded.FallbackProviderIds?.Count} allowPaid={loaded.FallbackAllowPaidProviders}");
            loaded.FallbackProviderIds = new List<string> { "echo", "mymemory" };
            loaded.FallbackAllowPaidProviders = true;
            SettingsStore.Save(loaded);
            var again = SettingsStore.Load();
            Check("新设置持久化：FallbackProviderIds 顺序与 FallbackAllowPaidProviders 落盘后可回读",
                again.FallbackProviderIds.SequenceEqual(new[] { "echo", "mymemory" }) && again.FallbackAllowPaidProviders
                && again.UsagePromptTokensTotal == 120 && again.UsageBudgetTokens == 5000,
                "fallback=" + string.Join(",", again.FallbackProviderIds));

            // 显式 null 的容错：Load 归一为空列表，不抛 NRE。
            var nullJson = oldJson.Replace("\"ProviderId\": \"openai\",", "\"ProviderId\": \"openai\", \"FallbackProviderIds\": null,");
            File.WriteAllText(AppPaths.SettingsFile, nullJson, new UTF8Encoding(false));
            var loadedNull = SettingsStore.Load();
            var planNull = ProviderFallback.BuildPlan(loadedNull);
            Check("旧/异常 settings 兼容：FallbackProviderIds=null 归一为空列表，不抛异常",
                loadedNull.FallbackProviderIds is { Count: 0 } && planNull.Fallbacks.Count == 0,
                $"fallback={(loadedNull.FallbackProviderIds is null ? "null" : loadedNull.FallbackProviderIds.Count.ToString())}");
        }
        catch (Exception ex)
        {
            Check("旧 settings 兼容：测试未崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TestPlanGating()
    {
        var s = new AppSettings { ProviderId = "mymemory" };
        foreach (var p in AppSettings.CreateDefault().Providers) s.Providers.Add(p);
        s.GetProvider("openai").ApiKey = DummyKey;
        s.GetProvider("deepl").ApiKey = DummyKey;
        var emptyPlan = ProviderFallback.BuildPlan(s);
        Check("回退计划：默认无配置=仅主引擎（兼容旧行为）",
            emptyPlan.Fallbacks.Count == 0 && emptyPlan.Skipped.Count == 0 && !emptyPlan.Primary.Equals(null),
            ProviderFallback.DescribePlan(emptyPlan));

        s.FallbackProviderIds = new List<string> { "mymemory", "bogus", "deepl", "echo", "openai", "echo", "" };
        var plan = ProviderFallback.BuildPlan(s);
        var desc = ProviderFallback.DescribePlan(plan);
        Check("回退计划：去重/未知/停用/未授权付费被跳过，免费且启用的按顺序保留",
            plan.Fallbacks.Select(p => p.Id).SequenceEqual(new[] { "echo" })
            && plan.Skipped.Any(x => x.ProviderId == "mymemory" && x.Reason.Contains("重复"))
            && plan.Skipped.Any(x => x.ProviderId == "bogus" && x.Reason.Contains("未知"))
            && plan.Skipped.Any(x => x.ProviderId == "deepl" && x.Reason.Contains("停用"))
            && plan.Skipped.Any(x => x.ProviderId == "openai" && x.Reason.Contains("费用"))
            && plan.Skipped.Any(x => x.ProviderId == "echo" && x.Reason.Contains("重复")),
            desc);

        s.FallbackAllowPaidProviders = true;
        s.GetProvider("deepl").Enabled = true;
        var paidPlan = ProviderFallback.BuildPlan(s);
        Check("回退计划：显式允许付费且引擎启用+有 Key 后，openai/deepl 才进入备用链",
            paidPlan.Fallbacks.Select(p => p.Id).SequenceEqual(new[] { "deepl", "echo", "openai" }),
            ProviderFallback.DescribePlan(paidPlan));

        s.GetProvider("openai").ApiKey = "";
        var noKeyPlan = ProviderFallback.BuildPlan(s);
        Check("回退计划：付费引擎缺 API Key 时被跳过并给出原因",
            noKeyPlan.Fallbacks.All(p => p.Id != "openai")
            && noKeyPlan.Skipped.Any(x => x.ProviderId == "openai" && x.Reason.Contains("API Key")),
            ProviderFallback.DescribePlan(noKeyPlan));
    }

    // ───────────────────────────── 基本路径 ─────────────────────────────

    private static void TestNoFallbackLegacyPath(FakeServer server)
    {
        server.Reset(req => req.Path == "/v1/chat/completions"
            ? ChatOk(req, 11, 7, 18)
            : new FakeResponse { Status = 404, Body = "{}" });
        var s = BaseSettings("openai");
        var p = Oai(s, server);
        var project = Project("legacy", 1);
        var svc = new TranslationService(new HttpClient { Timeout = TimeSpan.FromSeconds(10) });
        var progress = new SyncProgress();
        var (r, err, _) = Run(svc, project, s, progress: progress);
        Check("无回退配置：主引擎成功路径与旧版一致（不误报回退/usage 18/进度消息不变）",
            err is null && project.Segments[0].Translated == "青：こんにちは" && svc.RunTotalTokens == 18
            && !svc.FallbackUsed && !svc.FallbackConfigured && svc.FallbackSwitchCount == 0
            && svc.ServedProviderIds.SequenceEqual(new[] { "openai" })
            && progress.Messages.LastOrDefault() == "翻译完成"
            && UsageLedger.Accumulate(s, svc) && s.UsagePromptTokensTotal == 11 && s.UsageCompletionTokensTotal == 7,
            $"translated={project.Segments[0].Translated} err={err?.Message} total={svc.RunTotalTokens} lastProgress={progress.Messages.LastOrDefault()}");
    }

    private static async Task TestFallbackBasicsAsync(FakeServer server)
    {
        foreach (var (status, label) in new[] { (500, "HTTP 500"), (429, "HTTP 429") })
        {
            server.Reset(req => req.Path switch
            {
                "/v1/chat/completions" => new FakeResponse { Status = status, Body = "{\"error\":\"boom\"}" },
                "/translate" => LibreOk(req, t => "备用：" + t),
                _ => new FakeResponse { Status = 404, Body = "{}" },
            });
            var s = BaseSettings("openai", batch: 3);
            var p = Oai(s, server);
            p.BaseUrl = server.BaseUrl + "/v1";
            var lib = s.GetProvider("libretranslate");
            lib.Enabled = true; lib.BaseUrl = server.BaseUrl;
            s.FallbackProviderIds = new List<string> { "libretranslate" };
            var project = Project("fallback-" + status, 3);
            var svc = new TranslationService();
            var progress = new SyncProgress();
            var (r, err, _) = Run(svc, project, s, progress: progress);
            Check($"回退：主引擎 {label} → 备用 LibreTranslate 成功（3 条同批切换、结果写入正确、状态记录回退）",
                err is null && project.Segments.All(x => x.HasTranslation && x.Translated == "备用：" + x.Original)
                && svc.FallbackUsed && svc.FallbackSwitchCount == 1 && svc.ServedProviderIds.SequenceEqual(new[] { "libretranslate" })
                && server.Count("POST", "/v1/chat/completions") == 1 && server.Count("POST", "/translate") == 3
                && progress.Messages.Any(m => m.Contains("回退")) && progress.Messages.Last().Contains("回退")
                && svc.RunTotalTokens == 0 && svc.ChunkTimings.Count == 1,
                $"req={server.Count("POST", "/v1/chat/completions")}/{server.Count("POST", "/translate")} err={err?.Message} used={string.Join(",", svc.ServedProviderIds)} last={progress.Messages.LastOrDefault()}");
        }

        // 主引擎 500、备用 Echo 成功（无需 HTTP）：检查主引擎失败原因保留在日志/进度，且每条译文来自备用。
        server.Reset(req => new FakeResponse { Status = 500, Body = "{\"error\":\"down\"}" });
        {
            var s = BaseSettings("openai");
            Oai(s, server);
            s.GetProvider("echo").Enabled = true;
            s.FallbackProviderIds = new List<string> { "echo" };
            var project = Project("fallback-echo", 1);
            var svc = new TranslationService();
            var (r, err, _) = Run(svc, project, s);
            Check("回退：主引擎 HTTP 500 → 备用 Echo 成功（结果记录 UsedProviderIds/FallbackSwitchCount）",
                err is null && project.Segments[0].Translated == "【译】こんにちは" && svc.FallbackUsed
                && svc.FallbackConfigured && svc.FallbackSwitchCount == 1 && svc.ServedProviderIds.SequenceEqual(new[] { "echo" })
                && server.Count("POST", "/v1/chat/completions") == 1 && svc.RunTotalTokens == 0,
                $"translated={project.Segments[0].Translated} used={string.Join(",", svc.ServedProviderIds)} err={err?.Message}");
        }
    }

    private static async Task TestNoFallbackErrorsAsync(FakeServer server)
    {
        // 主备全部失败：错误可读、包含双方；不把失败算作 FallbackUsed。
        server.Reset(req => req.Path switch
        {
            "/v1/chat/completions" => new FakeResponse { Status = 500, Body = "{\"error\":\"primary down\"}" },
            "/translate" => new FakeResponse { Status = 503, Body = "{\"error\":\"backup down\"}" },
            _ => new FakeResponse { Status = 404, Body = "{}" },
        });
        {
            var s = BaseSettings("openai", batch: 2, concurrency: 1);
            Oai(s, server);
            var lib = s.GetProvider("libretranslate");
            lib.Enabled = true; lib.BaseUrl = server.BaseUrl;
            s.FallbackProviderIds = new List<string> { "libretranslate" };
            var project = Project("all-fail", 2);
            var svc = new TranslationService();
            var (r, err, _) = Run(svc, project, s);
            var msg = project.Segments[0].Error;
            Check("全部失败：主+备都失败时返回可读错误且不丢已完成译文（本批全失败→段标记失败）",
                err is null && project.Segments.All(x => x.Failed && !x.HasTranslation)
                && msg.Contains("主引擎") && msg.Contains("备用引擎") && msg.Contains("HTTP 500") && msg.Contains("HTTP 503")
                && !svc.FallbackUsed && svc.FallbackSwitchCount == 0 && svc.ServedProviderIds.Count == 0
                && server.Count("POST", "/v1/chat/completions") == 1 && server.Count("POST", "/translate") == 1,
                $"errText={msg.Replace("\n", " / ")} requests={server.Count("POST", "/v1/chat/completions")}/{server.Count("POST", "/translate")}");
        }

        // 401 认证失败：不重试、不二分、不回退（即使配置了备用、RetryCount=2、2 条）。
        server.Reset(req => req.Path == "/v1/chat/completions"
            ? new FakeResponse { Status = 401, Body = "{\"error\":\"invalid api key\"}" }
            : new FakeResponse { Status = 200, Body = "{\"translatedText\":\"不该出现\"}" });
        {
            var s = BaseSettings("openai", batch: 2, retries: 2);
            Oai(s, server);
            var lib = s.GetProvider("libretranslate");
            lib.Enabled = true; lib.BaseUrl = server.BaseUrl;
            s.FallbackProviderIds = new List<string> { "libretranslate" };
            var project = Project("auth-401", 2);
            var svc = new TranslationService();
            var (r, err, _) = Run(svc, project, s);
            var msg = project.Segments[0].Error;
            Check("认证失败 401：不重试/不二分/不回退，只发 1 次主请求且提示认证（RetryCount=2、2 条、已装备用）",
                err is null && project.Segments.All(x => x.Failed && !x.HasTranslation)
                && server.Count("POST", "/v1/chat/completions") == 1 && server.Count("POST", "/translate") == 0
                && !svc.FallbackUsed && msg.Contains("主引擎") && msg.Contains("认证失败") && msg.Contains("未尝试后续备用引擎"),
                $"chat={server.Count("POST", "/v1/chat/completions")} translate={server.Count("POST", "/translate")} errText={msg.Replace("\n", " / ")}");
        }

        // 400 请求错误、404 地址/模型错误：同样不回退不重试。
        foreach (var status in new[] { 400, 404 })
        {
            server.Reset(req => new FakeResponse { Status = status, Body = "{\"error\":\"bad request\"}" });
            var s = BaseSettings("openai", batch: 2, retries: 2);
            Oai(s, server);
            var echoPs = s.GetProvider("echo"); echoPs.Enabled = true;
            s.FallbackProviderIds = new List<string> { "echo" };
            var project = Project("bad-" + status, 2);
            var svc = new TranslationService();
            var (r, err, _) = Run(svc, project, s);
            Check($"请求/配置错误 HTTP {status}：不重试不回退（只发 1 次主请求，备用未接手）",
                err is null && project.Segments.All(x => x.Failed && !x.HasTranslation)
                && server.Count("POST", "/v1/chat/completions") == 1 && !svc.FallbackUsed && svc.FallbackSwitchCount == 0,
                $"chat={server.Count("POST", "/v1/chat/completions")} err={project.Segments[0].Error.Replace("\n", " / ")}");
        }

        // 无效响应（JSON 非对象/非 JSON）→ 回退到备用 Echo。
        server.Reset(req => req.Path == "/v1/chat/completions"
            ? new FakeResponse { Status = 200, Body = "<html>bad gateway</html>", ContentType = "text/html" }
            : new FakeResponse { Status = 404, Body = "{}" });
        {
            var s = BaseSettings("openai");
            Oai(s, server);
            s.GetProvider("echo").Enabled = true;
            s.FallbackProviderIds = new List<string> { "echo" };
            var project = Project("invalid-json", 1);
            var svc = new TranslationService();
            var (r, err, _) = Run(svc, project, s);
            Check("无效响应（非 JSON 的 200）：按可回退错误处理 → 备用 Echo 成功",
                err is null && project.Segments[0].Translated == "【译】こんにちは" && svc.FallbackUsed
                && svc.ServedProviderIds.SequenceEqual(new[] { "echo" }) && server.Count("POST", "/v1/chat/completions") == 1,
                $"translated={project.Segments[0].Translated} err={err?.Message}");
        }

        // 网络错误（连接被拒绝）→ 回退到 Echo。
        {
            var s = BaseSettings("openai");
            var p = Oai(s, server);
            p.BaseUrl = "http://127.0.0.1:1/v1"; // 本机未监听端口，连接立即被拒绝
            s.GetProvider("echo").Enabled = true;
            s.FallbackProviderIds = new List<string> { "echo" };
            var project = Project("network-fail", 1);
            var svc = new TranslationService();
            var (r, err, _) = Run(svc, project, s);
            Check("网络错误（连接失败）：按可回退错误处理 → 备用 Echo 成功",
                err is null && project.Segments[0].Translated == "【译】こんにちは" && svc.FallbackUsed
                && svc.ServedProviderIds.SequenceEqual(new[] { "echo" }),
                $"translated={project.Segments[0].Translated} err={err?.Message}");
        }
    }

    private static async Task TestCancellationAndBudgetAsync(FakeServer server)
    {
        // 用户取消：主请求进行中取消 → OCE 向上抛，不再尝试备用。
        server.Reset(req => req.Path == "/v1/chat/completions"
            ? new FakeResponse { Status = 500, Body = "{\"error\":\"late\"}", DelayMs = 700 }
            : new FakeResponse { Status = 200, Body = "{\"translatedText\":\"不该出现\"}" });
        {
            var s = BaseSettings("openai");
            Oai(s, server);
            var lib = s.GetProvider("libretranslate"); lib.Enabled = true; lib.BaseUrl = server.BaseUrl;
            s.FallbackProviderIds = new List<string> { "libretranslate" };
            var project = Project("user-cancel", 1);
            var svc = new TranslationService();
            using var cts = new CancellationTokenSource(120);
            var (r, err, _) = Run(svc, project, s, cts.Token);
            Check("用户取消：不回退（备用 0 次请求、FallbackUsed=false、异常为取消）",
                err is OperationCanceledException && !svc.FallbackUsed && svc.FallbackSwitchCount == 0
                && !svc.BudgetStopped && server.Count("POST", "/translate") == 0
                && server.Count("POST", "/v1/chat/completions") == 1 && !project.Segments[0].HasTranslation,
                $"err={err?.GetType().Name} chat={server.Count("POST", "/v1/chat/completions")} translate={server.Count("POST", "/translate")}");
        }

        // 预算预检：历史累计已达上限 → 服务层在发请求前阻止，主备都不调。
        server.Reset(req => new FakeResponse { Status = 200, Body = "{\"translatedText\":\"不该出现\"}" });
        {
            var s = BaseSettings("openai");
            Oai(s, server);
            var lib = s.GetProvider("libretranslate"); lib.Enabled = true; lib.BaseUrl = server.BaseUrl;
            s.FallbackProviderIds = new List<string> { "libretranslate" };
            s.UsageBudgetTokens = 100;
            s.UsagePromptTokensTotal = 70; s.UsageCompletionTokensTotal = 30; s.UsageRequestsTotal = 1;
            var project = Project("budget-preflight", 2);
            var svc = new TranslationService();
            var (r, err, _) = Run(svc, project, s);
            Check("预算预检：历史累计已达上限时 0 请求（主/备都不调）、BudgetStopped=true、总账不变",
                err is OperationCanceledException && svc.BudgetStopped && server.Requests.Count == 0
                && s.UsagePromptTokensTotal == 70 && s.UsageCompletionTokensTotal == 30 && s.UsageRequestsTotal == 1
                && project.Segments.All(x => !x.HasTranslation && !x.Failed),
                $"err={err?.GetType().Name} req={server.Requests.Count} used={s.UsagePromptTokensTotal}/{s.UsageCompletionTokensTotal}");
        }

        // 失败尝试拿到 usage 后触发预算熔断 → 绝不再发备用请求。
        server.Reset(req => req.Path switch
        {
            "/v1/chat/completions" => new FakeResponse { Status = 200, Body = ChatBody("", 90, 20, 110), ContentType = "application/json" },
            "/translate" => new FakeResponse { Status = 200, Body = "{\"translatedText\":\"不该出现\"}" },
            _ => new FakeResponse { Status = 404, Body = "{}" },
        });
        {
            var s = BaseSettings("openai");
            var p = Oai(s, server, disableThinking: true);
            var lib = s.GetProvider("libretranslate"); lib.Enabled = true; lib.BaseUrl = server.BaseUrl;
            s.FallbackProviderIds = new List<string> { "libretranslate" };
            s.UsageBudgetTokens = 100;
            var project = Project("budget-after-primary-usage", 1);
            var svc = new TranslationService();
            var (r, err, _) = Run(svc, project, s);
            Check("预算熔断：主引擎失败但已用 110 tokens（预算 100）→ 停止且不再回退；本轮 usage 仍可入账",
                err is OperationCanceledException && svc.BudgetStopped && svc.RunTotalTokens == 110
                && svc.RunPromptTokens == 90 && svc.RunCompletionTokens == 20 && svc.RunUsageResponses == 1
                && !svc.FallbackUsed && server.Count("POST", "/v1/chat/completions") == 1 && server.Count("POST", "/translate") == 0
                && !project.Segments[0].HasTranslation
                && UsageLedger.Accumulate(s, svc) && s.UsagePromptTokensTotal == 90 && s.UsageCompletionTokensTotal == 20 && s.UsageRequestsTotal == 1,
                $"err={err?.GetType().Name} total={svc.RunTotalTokens} chat={server.Count("POST", "/v1/chat/completions")} translate={server.Count("POST", "/translate")} budgetStopped={svc.BudgetStopped}");
        }
        await Task.CompletedTask;
    }

    private static async Task TestRetryAndTimeoutAsync(FakeServer server)
    {
        // 同引擎内有限重试（RetryCount=2 → 最多 3 次），用尽后切备用一次，不再回到主引擎。
        server.Reset(req => req.Path switch
        {
            "/v1/chat/completions" => new FakeResponse { Status = 500, Body = "{\"error\":\"still down\"}" },
            _ => new FakeResponse { Status = 404, Body = "{}" },
        });
        {
            var s = BaseSettings("openai", retries: 2);
            Oai(s, server);
            s.GetProvider("echo").Enabled = true;
            s.FallbackProviderIds = new List<string> { "echo" };
            var project = Project("bounded-retry", 1);
            var svc = new TranslationService();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var (r, err, _) = Run(svc, project, s);
            sw.Stop();
            Check("有限重试/不重复计费：主 500 重试 RetryCount=2 → 恰 3 次主请求 + 1 次备用成功，不回到主引擎",
                err is null && project.Segments[0].Translated == "【译】こんにちは" && svc.FallbackUsed
                && svc.FallbackSwitchCount == 1 && server.Count("POST", "/v1/chat/completions") == 3
                && svc.ServedProviderIds.SequenceEqual(new[] { "echo" }) && svc.RunTotalTokens == 0,
                $"chat={server.Count("POST", "/v1/chat/completions")} elapsed={sw.ElapsedMilliseconds}ms");
        }

        // HttpClient 超时（ct 未取消）：归类为可回退超时 → 备用 Echo 成功，而不是整轮取消。
        server.Reset(req => req.Path == "/v1/chat/completions"
            ? new FakeResponse { Status = 200, Body = ChatBody("[\"太晚了\"]", 10, 5, 15), DelayMs = 900 }
            : new FakeResponse { Status = 404, Body = "{}" });
        {
            var s = BaseSettings("openai");
            Oai(s, server);
            s.GetProvider("echo").Enabled = true;
            s.FallbackProviderIds = new List<string> { "echo" };
            var project = Project("timeout-fallback", 1);
            using var http = new HttpClient { Timeout = TimeSpan.FromMilliseconds(200) };
            var svc = new TranslationService(http);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var (r, err, _) = Run(svc, project, s);
            sw.Stop();
            Check("超时回退：主引擎 HttpClient.Timeout 到期（ct 未取消）→ 不当作取消，自动回退到 Echo 成功",
                err is null && project.Segments[0].Translated == "【译】こんにちは" && svc.FallbackUsed
                && svc.ServedProviderIds.SequenceEqual(new[] { "echo" }) && server.Count("POST", "/v1/chat/completions") == 1
                && sw.ElapsedMilliseconds < 850,
                $"err={err?.GetType().Name + ":" + err?.Message} translated={project.Segments[0].Translated} elapsed={sw.ElapsedMilliseconds}ms");
        }

        // 思考模型自愈仍先在同引擎内进行（/no_think 重试成功），不会误切备用；两次 usage 都计入。
        server.Reset(req =>
        {
            var body = req.Body;
            var texts = TextsFromBody(body);
            if (body.Contains("/no_think", StringComparison.Ordinal) || !body.Contains("待翻译文本", StringComparison.Ordinal))
                return new FakeResponse { Status = 200, Body = ChatBody(JsonSerializer.Serialize(texts.Select(t => "静：" + t).ToList(), JsonOpts), 20, 5, 25) };
            return new FakeResponse { Status = 200, Body = ChatBody("", 40, 10, 50, reasoning: "先想想") };
        });
        {
            var s = BaseSettings("openai");
            Oai(s, server, disableThinking: false);
            s.GetProvider("echo").Enabled = true;
            s.FallbackProviderIds = new List<string> { "echo" };
            var project = Project("thinking-heal-with-fallback", 1);
            var svc = new TranslationService();
            var (r, err, _) = Run(svc, project, s);
            Check("自愈优先于回退：主引擎只吐思考 → 同引擎 /no_think 重试成功，备用未用；两次 usage 都计入",
                err is null && project.Segments[0].Translated == "静：こんにちは" && svc.UsedThinkingFallback
                && !svc.FallbackUsed && svc.ServedProviderIds.SequenceEqual(new[] { "openai" })
                && server.Count("POST", "/v1/chat/completions") == 2 && svc.RunTotalTokens == 75
                && svc.RunPromptTokens == 60 && svc.RunCompletionTokens == 15 && svc.RunUsageResponses == 2,
                $"translated={project.Segments[0].Translated} total={svc.RunTotalTokens} req={server.Count("POST", "/v1/chat/completions")} thinking={svc.UsedThinkingFallback}");
        }
        await Task.CompletedTask;
    }

    private static async Task TestUsageAccountingWithFallbackAsync(FakeServer server)
    {
        // 主引擎（mymemory）失败 → 备用（openai，已授权付费）成功并返回 usage：只计备用的真实 42；可在退出时入账且只记一次。
        server.Reset(req => req.Path switch
        {
            "/get" => new FakeResponse { Status = 500, Body = "{\"error\":\"mm down\"}" },
            "/v1/chat/completions" => new FakeResponse { Status = 200, Body = ChatBody("[\"备份译文\"]", 30, 12, 42) },
            _ => new FakeResponse { Status = 404, Body = "{}" },
        });
        {
            var s = BaseSettings("mymemory");
            var mm = s.GetProvider("mymemory");
            mm.Enabled = true; mm.BaseUrl = server.BaseUrl;
            var oai = Oai(s, server, disableThinking: true);
            s.FallbackProviderIds = new List<string> { "openai" };
            s.FallbackAllowPaidProviders = true;
            var project = Project("backup-usage", 1);
            var svc = new TranslationService();
            var (r, err, _) = Run(svc, project, s);
            Check("回退 usage：主失败→备用 openai 成功返回 usage 42；本轮只计 42（不重复），FallbackUsed 且实际引擎=openai",
                err is null && project.Segments[0].Translated == "备份译文" && svc.FallbackUsed
                && svc.ServedProviderIds.SequenceEqual(new[] { "openai" }) && svc.FallbackSwitchCount == 1
                && svc.RunTotalTokens == 42 && svc.RunPromptTokens == 30 && svc.RunCompletionTokens == 12 && svc.RunUsageResponses == 1
                && server.Count("GET", "/get") == 1 && server.Count("POST", "/v1/chat/completions") == 1
                && UsageLedger.Accumulate(s, svc) && s.UsagePromptTokensTotal == 30 && s.UsageCompletionTokensTotal == 12 && s.UsageRequestsTotal == 1,
                $"translated={project.Segments[0].Translated} total={svc.RunTotalTokens} req={server.Count("GET", "/get")}/{server.Count("POST", "/v1/chat/completions")}");
        }

        // 主引擎失败但已产生 usage（200 空正文）→ 备用 Echo 成功（无 usage）：失败尝试的 usage 照常记且只记一次。
        server.Reset(req => req.Path == "/v1/chat/completions"
            ? new FakeResponse { Status = 200, Body = ChatBody("", 50, 10, 60) }
            : new FakeResponse { Status = 404, Body = "{}" });
        {
            var s = BaseSettings("openai");
            Oai(s, server, disableThinking: true);
            s.GetProvider("echo").Enabled = true;
            s.FallbackProviderIds = new List<string> { "echo" };
            var project = Project("failed-attempt-usage", 1);
            var svc = new TranslationService();
            var (r, err, _) = Run(svc, project, s);
            Check("回退 usage：主引擎失败但返回 usage 60 → 备用 Echo 成功；本轮 usage=60（失败尝试也记账、总账不重复）",
                err is null && project.Segments[0].Translated == "【译】こんにちは" && svc.FallbackUsed
                && svc.ServedProviderIds.SequenceEqual(new[] { "echo" })
                && svc.RunTotalTokens == 60 && svc.RunPromptTokens == 50 && svc.RunCompletionTokens == 10 && svc.RunUsageResponses == 1
                && server.Count("POST", "/v1/chat/completions") == 1 && svc.FallbackSwitchCount == 1
                && UsageLedger.Accumulate(s, svc) && s.UsagePromptTokensTotal == 50 && s.UsageCompletionTokensTotal == 10,
                $"total={svc.RunTotalTokens} p={svc.RunPromptTokens} c={svc.RunCompletionTokens} n={svc.RunUsageResponses}");
        }

        // 混用风格控制：按批切换——第 1 批主成功、第 2 批主失败切备用；只有第 2 批来自备用。
        server.Reset(req =>
        {
            var texts = TextsFromBody(req.Body);
            if (texts.Any(t => t.Contains("BATCH2")))
                return new FakeResponse { Status = 500, Body = "{\"error\":\"second batch down\"}" };
            return new FakeResponse { Status = 200, Body = ChatBody(JsonSerializer.Serialize(texts.Select(t => "主：" + t).ToList(), JsonOpts), 10, 5, 15) };
        });
        {
            var s = BaseSettings("openai", batch: 2, concurrency: 1);
            Oai(s, server, disableThinking: true);
            var echo = s.GetProvider("echo"); echo.Enabled = true;
            s.FallbackProviderIds = new List<string> { "echo" };
            var project = Project("per-batch", 4);
            project.Segments[0].Original = "A1"; project.Segments[1].Original = "A2";
            project.Segments[2].Original = "BATCH2-1"; project.Segments[3].Original = "BATCH2-2";
            var svc = new TranslationService();
            var progress = new SyncProgress();
            var (r, err, _) = Run(svc, project, s, progress: progress);
            Check("按批回退：第 1 批主引擎成功、第 2 批主失败→整批切备用（同一批不混用）；FallbackSwitchCount=1、两引擎均在 ServedProviderIds",
                err is null && project.Segments[0].Translated == "主：A1" && project.Segments[1].Translated == "主：A2"
                && project.Segments[2].Translated == "【译】BATCH2-1" && project.Segments[3].Translated == "【译】BATCH2-2"
                && svc.FallbackUsed && svc.FallbackSwitchCount == 1
                && svc.ServedProviderIds.Contains("openai") && svc.ServedProviderIds.Contains("echo")
                && svc.RunTotalTokens == 15 && progress.Messages.Last().Contains("回退"),
                $"seg={string.Join("|", project.Segments.Select(x => x.Translated))} used={string.Join(",", svc.ServedProviderIds)} total={svc.RunTotalTokens} last={progress.Messages.LastOrDefault()}");
        }
        await Task.CompletedTask;
    }

    // ───────────────────────────── GlossaryTranslator ─────────────────────────────

    private static async Task TestGlossaryAsync(FakeServer server)
    {
        static List<GlossaryEntry> Entries(int n)
        {
            var list = new List<GlossaryEntry>();
            for (int i = 0; i < n; i++) list.Add(new GlossaryEntry { Source = "Term" + i, Target = "", Enabled = true });
            return list;
        }
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

        // 1) 旧 8 参签名兼容：Echo 正常翻译，不传 billing 时不动总账。
        {
            var entries = new List<GlossaryEntry> { new() { Source = "勇者", Target = "", Enabled = true }, new() { Source = "王都", Target = "王城", Enabled = true } };
            var ctx = new ProviderContext { Settings = new ProviderSettings { Id = "echo" }, Http = http };
            var r = await GlossaryTranslator.TranslateAsync(entries, new EchoProvider(), ctx, "ja", "zh-CN", overwrite: false);
            Check("Glossary 兼容：旧 8 参签名仍工作（Echo 翻译/跳过已有译文），不误入账",
                r.Translated == 1 && entries[0].Target == "【译】勇者" && entries[1].Target == "王城" && r.Skipped == 1
                && r.TotalTokens == 0 && !r.FallbackUsed && !r.BudgetStopped && r.UsedProviderIds.SequenceEqual(new[] { "echo" }),
                $"{r.Summary} used={string.Join(",", r.UsedProviderIds)}");
        }

        // 2) 主引擎失败（空正文，带 usage 80/20/100）→ 备用 Echo 成功：术语入账 + 回退标记。
        server.Reset(req => req.Path switch
        {
            "/v1/chat/completions" => new FakeResponse { Status = 200, Body = ChatBody("", 80, 20, 100) },
            _ => new FakeResponse { Status = 404, Body = "{}" },
        });
        {
            var s = BaseSettings("openai");
            Oai(s, server, disableThinking: true);
            s.GetProvider("echo").Enabled = true;
            s.FallbackProviderIds = new List<string> { "echo" };
            s.UsageBudgetTokens = 10_000;
            var entries = Entries(2);
            var r = await GlossaryTranslator.TranslateAsync(entries, s, "ja", "zh-CN", overwrite: false, http: http);
            Check("Glossary 入账+回退：主 openai 空正文带 usage 100 → 备用 Echo 翻译 2 条；总账 80/20/1、收益 100、FallbackUsed",
                r.Translated == 2 && entries.All(e => e.Target == "【译】" + e.Source)
                && r.FallbackUsed && r.UsedProviderIds.SequenceEqual(new[] { "echo" }) && !r.BudgetStopped
                && r.PromptTokens == 80 && r.CompletionTokens == 20 && r.TotalTokens == 100 && r.UsageResponses == 1
                && s.UsagePromptTokensTotal == 80 && s.UsageCompletionTokensTotal == 20 && s.UsageRequestsTotal == 1
                && server.Count("POST", "/v1/chat/completions") == 1,
                $"{r.Summary} used={string.Join(",", r.UsedProviderIds)} ledger={s.UsagePromptTokensTotal}/{s.UsageCompletionTokensTotal}/{s.UsageRequestsTotal}");
        }

        // 3) 预算预检：历史累计已达上限 → 0 请求，明确提示，Deferred 而不是误报翻译。
        {
            server.Reset(req => new FakeResponse { Status = 200, Body = "{\"translatedText\":\"不该出现\"}" });
            var s = BaseSettings("openai");
            Oai(s, server);
            s.GetProvider("echo").Enabled = true;
            s.FallbackProviderIds = new List<string> { "echo" };
            s.UsageBudgetTokens = 100;
            s.UsagePromptTokensTotal = 60; s.UsageCompletionTokensTotal = 40; s.UsageRequestsTotal = 2;
            var entries = Entries(3);
            var r = await GlossaryTranslator.TranslateAsync(entries, s, "ja", "zh-CN", overwrite: false, http: http);
            Check("Glossary 预算预检：历史累计已达上限时不调 provider（0 请求）、BudgetStopped、明确提示、Deferred=3",
                r.BudgetStopped && r.Translated == 0 && r.Deferred == 3 && r.Failed == 0 && r.UsedProviderIds.Count == 0
                && !r.FallbackUsed && r.Errors.Any(e => e.Contains("预算上限") && e.Contains("未调用翻译引擎"))
                && server.Requests.Count == 0 && s.UsagePromptTokensTotal == 60 && s.UsageCompletionTokensTotal == 40
                && entries.All(e => e.Target == ""),
                $"{r.Summary} errors={string.Join(" | ", r.Errors)} req={server.Requests.Count}");
        }

        // 4) 运行中逐批熔断：每批成功 80 tokens、预算 100 → 第 1 批后 80<100，第 2 批后 160≥100，第 3 批不再发请求。
        server.Reset(req => req.Path == "/v1/chat/completions"
            ? ChatOk(req, 60, 20, 80)
            : new FakeResponse { Status = 404, Body = "{}" });
        {
            var s = BaseSettings("openai");
            Oai(s, server, disableThinking: true);
            s.UsageBudgetTokens = 100;
            var entries = Entries(45); // openai MaxBatchSize=20 → 3 批：20/20/5
            var r = await GlossaryTranslator.TranslateAsync(entries, s, "ja", "zh-CN", overwrite: false, http: http);
            Check("Glossary 运行中熔断：45 条（3 批）预算 100，两批后累计 160 → 只发 2 批请求、译出 40 条、第 3 批未调用且 Deferred=5",
                r.BudgetStopped && r.Translated == 40 && r.Deferred == 5 && r.Failed == 0
                && server.Count("POST", "/v1/chat/completions") == 2
                && s.UsagePromptTokensTotal == 120 && s.UsageCompletionTokensTotal == 40 && s.UsageRequestsTotal == 2
                && r.TotalTokens == 160 && r.Errors.Any(e => e.Contains("预算上限") && e.Contains("已停止后续"))
                && entries.Take(40).All(e => e.Target.StartsWith("青：")) && entries.Skip(40).All(e => e.Target == ""),
                $"{r.Summary} req={server.Count("POST", "/v1/chat/completions")} ledger={s.UsagePromptTokensTotal}/{s.UsageCompletionTokensTotal}/{s.UsageRequestsTotal} errors={string.Join(" | ", r.Errors)}");
        }

        // 5) 失败尝试带 usage 触发预算熔断 → 不回退；usage 入账；本批失败、后续不处理。
        server.Reset(req => req.Path switch
        {
            "/v1/chat/completions" => new FakeResponse { Status = 200, Body = ChatBody("", 90, 20, 110) },
            _ => new FakeResponse { Status = 200, Body = "{\"translatedText\":\"不该出现\"}" },
        });
        {
            var s = BaseSettings("openai");
            Oai(s, server, disableThinking: true);
            s.GetProvider("libretranslate").Enabled = true;
            s.GetProvider("libretranslate").BaseUrl = server.BaseUrl;
            s.FallbackProviderIds = new List<string> { "libretranslate" };
            s.UsageBudgetTokens = 100;
            var entries = Entries(2);
            var r = await GlossaryTranslator.TranslateAsync(entries, s, "ja", "zh-CN", overwrite: false, http: http);
            Check("Glossary 预算熔断优先于回退：主引擎失败已用 110（预算 100）→ 不再调备用，usage 入账 110、本批 2 条失败",
                r.BudgetStopped && r.Failed == 2 && r.Deferred == 0 && r.Translated == 0 && !r.FallbackUsed
                && r.UsedProviderIds.Count == 0 && server.Count("POST", "/v1/chat/completions") == 1 && server.Count("POST", "/translate") == 0
                && s.UsagePromptTokensTotal == 90 && s.UsageCompletionTokensTotal == 20 && s.UsageRequestsTotal == 1
                && r.Errors.Any(e => e.Contains("预算上限")) && entries.All(e => e.Target == ""),
                $"{r.Summary} req={server.Count("POST", "/v1/chat/completions")}/{server.Count("POST", "/translate")} errors={string.Join(" | ", r.Errors)}");
        }

        // 6) 401 不回退到备用；错误清晰。
        server.Reset(req => req.Path == "/v1/chat/completions"
            ? new FakeResponse { Status = 401, Body = "{\"error\":\"bad key\"}" }
            : new FakeResponse { Status = 200, Body = "{\"translatedText\":\"不该出现\"}" });
        {
            var s = BaseSettings("openai");
            Oai(s, server);
            s.GetProvider("libretranslate").Enabled = true; s.GetProvider("libretranslate").BaseUrl = server.BaseUrl;
            s.FallbackProviderIds = new List<string> { "libretranslate" };
            var entries = Entries(2);
            var r = await GlossaryTranslator.TranslateAsync(entries, s, "ja", "zh-CN", overwrite: false, http: http);
            Check("Glossary 认证失败 401：不回退备用（translate 0 次），Errors 含主引擎失败与认证原因/未尝试备用",
                !r.FallbackUsed && r.Translated == 0 && r.Failed == 2 && r.UsedProviderIds.Count == 0
                && server.Count("POST", "/v1/chat/completions") == 1 && server.Count("POST", "/translate") == 0
                && r.Errors.Count == 1 && r.Errors[0].Contains("主引擎") && r.Errors[0].Contains("认证失败") && r.Errors[0].Contains("未尝试后续备用引擎"),
                $"errors={string.Join(" | ", r.Errors)} req={server.Count("POST", "/v1/chat/completions")}/{server.Count("POST", "/translate")}");
        }

        // 7) 费用授权默认关闭：配置付费备用但未允许时，Glossary 不调用它（只用主引擎且失败）。
        server.Reset(req => req.Path == "/v1/chat/completions"
            ? new FakeResponse { Status = 500, Body = "{\"error\":\"down\"}" }
            : new FakeResponse { Status = 500, Body = "{\"error\":\"down\"}" });
        {
            var s = BaseSettings("mymemory");
            s.GetProvider("mymemory").Enabled = true; s.GetProvider("mymemory").BaseUrl = server.BaseUrl;
            Oai(s, server);
            s.FallbackProviderIds = new List<string> { "openai" }; // 未设置 FallbackAllowPaidProviders
            var entries = Entries(1);
            var r = await GlossaryTranslator.TranslateAsync(entries, s, "ja", "zh-CN", overwrite: false, http: http);
            Check("Glossary 付费保护：未授权 FallbackAllowPaidProviders 时付费备用被跳过，不产生备用请求",
                !r.FallbackUsed && r.Translated == 0 && r.Failed == 1 && server.Count("GET", "/get") == 1
                && server.Count("POST", "/v1/chat/completions") == 0,
                $"req={server.Count("GET", "/get")}/{server.Count("POST", "/v1/chat/completions")}");
        }
    }

    // ───────────────────────────── 连通性自检 ─────────────────────────────

    private static async Task TestHealthAsync(FakeServer server)
    {
        // 健康：主 openai 成功带 usage 18；备用 libretranslate 成功；echo 成功；deepl 停用被跳过；openai 重复被跳过。
        server.Reset(req => req.Path switch
        {
            "/v1/chat/completions" => new FakeResponse { Status = 200, Body = ChatBody("[\"你好\"]", 11, 7, 18) },
            "/translate" => LibreOk(req, t => "好"),
            _ => new FakeResponse { Status = 404, Body = "{}" },
        });
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        {
            var s = BaseSettings("openai");
            Oai(s, server);
            s.GetProvider("libretranslate").Enabled = true; s.GetProvider("libretranslate").BaseUrl = server.BaseUrl;
            s.GetProvider("echo").Enabled = true;
            s.GetProvider("deepl").Enabled = false; // 显式停用，验证被跳过原因（未配置与停用区分）
            s.FallbackProviderIds = new List<string> { "libretranslate", "echo", "deepl", "openai" };
            var results = await ProviderHealthChecker.CheckChainAsync(s, http);
            var text = string.Join("\n", results.Select(r => r.DisplayText));
            Check("连通性自检（健康）：主/备用逐项 Ok+耗时+usage；停用/重复项 Skipped 并给原因；探测 usage 入账；输出不含密钥",
                results.Count == 5
                && results[0].Ok && results[0].Role == "主引擎" && results[0].ProviderId == "openai" && results[0].TotalTokens == 18
                && results[1].Ok && results[1].ProviderId == "libretranslate" && results[1].Role == "备用 1"
                && results[2].Ok && results[2].ProviderId == "echo" && results[2].Role == "备用 2"
                && results[3].Skipped && results[3].ProviderId == "deepl" && !results[3].Ok && results[3].SkipReason.Contains("停用")
                && results[4].Skipped && results[4].ProviderId == "openai" && results[4].SkipReason.Contains("重复")
                && s.UsagePromptTokensTotal == 11 && s.UsageCompletionTokensTotal == 7 && s.UsageRequestsTotal == 1
                && !text.Contains(DummyKey, StringComparison.Ordinal) && text.Contains("ms"),
                text.Replace("\n", " || ") + $" | ledger={s.UsagePromptTokensTotal}/{s.UsageCompletionTokensTotal}/{s.UsageRequestsTotal}");
        }

        // 故障：主 500、备用1 503、备用2 echo 成功；每项有错误摘要与耗时，主/备1 标记 FallbackEligible。
        server.Reset(req => req.Path switch
        {
            "/v1/chat/completions" => new FakeResponse { Status = 500, Body = "{\"error\":\"primary down\"}" },
            "/translate" => new FakeResponse { Status = 503, Body = "{\"error\":\"backup down\"}" },
            _ => new FakeResponse { Status = 404, Body = "{}" },
        });
        {
            var s = BaseSettings("openai");
            Oai(s, server);
            s.GetProvider("libretranslate").Enabled = true; s.GetProvider("libretranslate").BaseUrl = server.BaseUrl;
            s.GetProvider("echo").Enabled = true;
            s.FallbackProviderIds = new List<string> { "libretranslate", "echo" };
            var results = await ProviderHealthChecker.CheckChainAsync(s, http);
            Check("连通性自检（故障）：逐项返回 ok/耗时/错误摘要；主 500 与备用 503 标可回退，Echo 备用仍 Ok",
                results.Count == 3
                && !results[0].Ok && results[0].FallbackEligible && results[0].FailureKind == "ServerError"
                && results[0].ErrorSummary.Contains("HTTP 500") && results[0].ElapsedMs >= 0
                && !results[1].Ok && results[1].FallbackEligible && results[1].ErrorSummary.Contains("HTTP 503")
                && results[2].Ok && results[2].ProviderId == "echo"
                && results[0].TotalTokens == 0 && s.UsageRequestsTotal == 0,
                string.Join(" || ", results.Select(r => r.DisplayText)));
        }

        // 认证失败探测：不回退标记、错误摘要不含密钥。
        server.Reset(req => new FakeResponse { Status = 401, Body = "{\"error\":\"unauthorized for " + DummyKey + "\"}" });
        {
            var s = BaseSettings("openai");
            Oai(s, server);
            s.GetProvider("echo").Enabled = true;
            s.FallbackProviderIds = new List<string> { "echo" };
            var results = await ProviderHealthChecker.CheckChainAsync(s, http);
            var allText = string.Join("\n", results.Select(r => r.DisplayText + " " + r.ErrorSummary));
            Check("连通性自检（401）：错误摘要为认证失败且不回退标记；即使服务返回体回显密钥也被替换为 ***",
                !results[0].Ok && results[0].FailureKind == "Auth" && !results[0].FallbackEligible
                && results[0].ErrorSummary.Contains("HTTP 401") && results[1].Ok
                && !allText.Contains(DummyKey, StringComparison.Ordinal) && results[0].ErrorSummary.Contains("***"),
                $"error={results[0].ErrorSummary} eligible={results[0].FallbackEligible}");
        }

        // 预算已达：不发起探测请求，逐项 Skipped 说明预算原因。
        {
            server.Reset(req => new FakeResponse { Status = 200, Body = "{\"translatedText\":\"不该出现\"}" });
            var s = BaseSettings("openai");
            Oai(s, server);
            s.GetProvider("echo").Enabled = true;
            s.FallbackProviderIds = new List<string> { "echo" };
            s.UsageBudgetTokens = 10; s.UsagePromptTokensTotal = 5; s.UsageCompletionTokensTotal = 5;
            var results = await ProviderHealthChecker.CheckChainAsync(s, http);
            Check("连通性自检预算：累计已达预算上限时不发探测请求（0 请求），各项 Skipped 提示预算原因",
                results.All(r => r.Skipped && r.SkipReason.Contains("预算上限")) && server.Requests.Count == 0
                && s.UsagePromptTokensTotal == 5 && s.UsageCompletionTokensTotal == 5,
                string.Join(" || ", results.Select(r => r.DisplayText)) + $" | req={server.Requests.Count}");
        }
        await Task.CompletedTask;
    }

    // ───────────────────────────── 工具 ─────────────────────────────

    private static AppSettings BaseSettings(string providerId, int batch = 1, int concurrency = 1, int retries = 0)
        => new()
        {
            ProviderId = providerId, SourceLang = "ja", TargetLang = "zh-CN", ContextScope = "off",
            Concurrency = concurrency, CacheEnabled = false, UseGlossary = false, ProtectControlCodes = false,
            BatchOverride = batch, RetryCount = retries, TimeoutSeconds = 10,
        };

    private static ProviderSettings Oai(AppSettings s, FakeServer server, bool disableThinking = true, string model = "test-model")
    {
        var p = s.GetProvider("openai");
        p.Enabled = true; p.ApiKey = DummyKey; p.BaseUrl = server.BaseUrl + "/v1"; p.Model = model;
        p.MaxCharsPerRequest = 4000; p.MaxTokens = 1024; p.DisableThinking = disableThinking;
        return p;
    }

    private static TranslationProject Project(string id, int count)
    {
        var p = new TranslationProject
        {
            GameId = "h4-" + id, GameTitle = id, EngineId = "mv", SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "openai"
        };
        for (int i = 0; i < count; i++)
            p.Segments.Add(new Segment
            {
                Id = "h4-" + id + "-" + i, File = "Map001.json", Locator = i.ToString(), Kind = "message",
                Original = count == 1 ? "こんにちは" : "こんにちは" + i
            });
        return p;
    }

    private static (int Result, Exception? Error, TranslationService Service) Run(
        TranslationService svc, TranslationProject project, AppSettings settings, CancellationToken ct = default, SyncProgress? progress = null)
    {
        try
        {
            var result = svc.RunAsync(project, settings, new GlossaryStore(), new TranslationCache(), _ => true,
                progress, ct, (_, _, _) => true, preview: true).GetAwaiter().GetResult();
            return (result, null, svc);
        }
        catch (Exception ex) { return (0, ex, svc); }
    }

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

    private static FakeResponse ChatOk(FakeRequest req, int prompt, int completion, int total, Func<string, string>? translate = null, string finish = "stop", string reasoning = "")
    {
        var texts = TextsFromBody(req.Body);
        translate ??= t => "青：" + t;
        var content = JsonSerializer.Serialize(texts.Select(translate).ToList(), JsonOpts);
        return new FakeResponse { Status = 200, Body = ChatBody(content, prompt, completion, total, finish, reasoning) };
    }

    private static FakeResponse LibreOk(FakeRequest req, Func<string, string>? translate = null)
    {
        string q = "";
        try { q = JsonNode.Parse(req.Body)?["q"]?.GetValue<string>() ?? ""; } catch { }
        translate ??= t => t;
        var body = new JsonObject { ["translatedText"] = translate(q) }.ToJsonString(JsonOpts);
        return new FakeResponse { Status = 200, Body = body };
    }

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
}

internal sealed class SyncProgress : IProgress<TranslationProgress>
{
    public List<string> Messages { get; } = new();
    public void Report(TranslationProgress value)
    {
        lock (Messages) Messages.Add(value.Message);
    }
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

/// <summary>127.0.0.1 本地假 OpenAI 兼容/LibreTranslate/MyMemory 服务：TcpListener 实现（无需 URL ACL/管理员），记录每个请求的方法+路径。</summary>
internal sealed class FakeServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _loop;
    private readonly object _gate = new();
    private readonly List<(string Method, string Path)> _requests = new();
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
                lock (_gate) { _requests.Add((method, path)); handler = _handler; }
                var resp = handler(req) ?? new FakeResponse { Status = 404, Body = "{}" };
                if (resp.DelayMs > 0) await Task.Delay(resp.DelayMs, _cts.Token);
                var body = Encoding.UTF8.GetBytes(resp.Body);
                var head = $"HTTP/1.1 {resp.Status} {Reason(resp.Status)}\r\nContent-Type: {resp.ContentType}; charset=utf-8\r\n" +
                           $"Content-Length: {body.Length}\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(head), _cts.Token);
                await stream.WriteAsync(body, _cts.Token);
                await stream.FlushAsync(_cts.Token);
            }
            catch { /* 客户端断开/取消：测试服务端静默忽略 */ }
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
        _cts.Dispose();
    }
}
