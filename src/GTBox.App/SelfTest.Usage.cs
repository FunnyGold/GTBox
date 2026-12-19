using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Translation;
using System.Net;
using System.Net.Http;
using System.Text;

namespace GTBox.App;

/// <summary>P1-6 token 用量累计与费用估算的纯静态测试。</summary>
public static partial class SelfTest
{
    private static void TestTranslationUsage()
    {
        var ps = new ProviderSettings();
        var ctx = new ProviderContext { Settings = ps, Http = new HttpClient() };
        ctx.AddUsage(100, 50, 150);
        ctx.AddUsage(200, 100, null);
        Check("P1-6 用量：ProviderContext 累计多次 prompt/completion/total 与带 usage 响应数",
            ctx.AccumulatedPromptTokens == 300 && ctx.AccumulatedCompletionTokens == 150
            && ctx.AccumulatedTotalTokens == 450 && ctx.UsageResponseCount == 2,
            $"{ctx.AccumulatedPromptTokens}/{ctx.AccumulatedCompletionTokens}/{ctx.AccumulatedTotalTokens}/{ctx.UsageResponseCount}");
        var clone = new ProviderContext { Settings = ps, Http = ctx.Http };
        clone.CopyAccumulatedFrom(ctx);
        Check("P1-6 用量：上下文克隆（重试/关思考）保留已累计 usage",
            clone.AccumulatedTotalTokens == 450 && clone.AccumulatedPromptTokens == 300 && clone.UsageResponseCount == 2, "ok");
        var plain = TranslationService.FormatUsage(300, 150, 450, 2, ps);
        Check("P1-6 用量：未配单价时只显示本轮 token/输入输出/响应数，不算费用",
            plain.Contains("Token 本轮 450") && plain.Contains("输入 300") && plain.Contains("输出 150")
            && plain.Contains("2 次带 usage") && !plain.Contains("估算费用"), plain);
        ps.PromptPricePerMillion = 2.0;
        ps.CompletionPricePerMillion = 8.0;
        var priced = TranslationService.FormatUsage(300, 150, 450, 2, ps);
        Check("P1-6 用量：配置单价后给出估算费用（300*2 + 150*8）/1M = 0.0018",
            priced.Contains("估算费用") && priced.Contains("0.0018"), priced);
        Check("P1-6 用量：total=0 时不显示任何用量文本", TranslationService.FormatUsage(0, 0, 0, 0, ps) == "", "ok");
        Check("P1-6 用量：AppSettings 累计字段默认 0", new AppSettings().UsagePromptTokensTotal == 0
            && new AppSettings().UsageCompletionTokensTotal == 0 && new AppSettings().UsageRequestsTotal == 0
            && new AppSettings().UsageBudgetTokens == 0, "ok");
        Check("P1-6 预算：未达阈值/预算为0不提醒，累计达到或超过预算给出 ⚠ 文案",
            TranslationService.FormatBudgetWarning(999, 1000) == ""
            && TranslationService.FormatBudgetWarning(5000, 0) == ""
            && TranslationService.FormatBudgetWarning(1000, 1000).Contains("⚠ 已达 token 预算 1,000")
            && TranslationService.FormatBudgetWarning(1200, 1000).Contains("已达 token 预算"), "ok");
        Check("P1-6 预算硬上限：0=不限，累计达到或超过预算才阻止继续翻译",
            !MainViewModel.IsUsageBudgetReached(999, 1000)
            && !MainViewModel.IsUsageBudgetReached(999, 0)
            && MainViewModel.IsUsageBudgetReached(1000, 1000)
            && MainViewModel.IsUsageBudgetReached(1200, 1000), "ok");
        try
        {
            var providerSettings = new ProviderSettings
            {
                Id = "openai", ApiKey = "test-key", BaseUrl = "http://localhost/v1", Model = "test-model"
            };
            var http = new HttpClient(new UsageStubHandler());
            var providerCtx = new ProviderContext { Settings = providerSettings, Http = http };
            var openai = new OpenAiProvider();
            var result = openai.TranslateBatchAsync(new[] { "こんにちは" }, "ja", "zh-CN", providerCtx, CancellationToken.None).GetAwaiter().GetResult();
            Check("P1-6 接口集成：OpenAI 兼容响应真实解析 choices + usage 并累计",
                result.Count == 1 && result[0] == "你好" && providerCtx.LastPromptTokens == 11
                && providerCtx.LastCompletionTokens == 7 && providerCtx.LastTotalTokens == 18
                && providerCtx.AccumulatedTotalTokens == 18 && providerCtx.UsageResponseCount == 1,
                $"result={string.Join(",", result)} usage={providerCtx.LastPromptTokens}/{providerCtx.LastCompletionTokens}/{providerCtx.LastTotalTokens}");
        }
        catch (Exception ex) { Check("P1-6 接口集成：OpenAI 兼容响应真实解析 choices + usage 并累计", false, ex.Message); }

        TestRetryUsageAccumulation();
        TestRunUsageAccounting();
        TestP1BBillingAndDiagnostics();
    }

    /// <summary>P1-B：usage 边角 / Extra 保护 / 服务层预算 / 诊断按 run 重置 / 术语并发读取。</summary>
    private static void TestP1BBillingAndDiagnostics()
    {
        try
        {
            var pctx = new ProviderContext { Settings = new ProviderSettings(), Http = new HttpClient() };
            pctx.AddUsage(100, 50, 0);
            pctx.AddUsage(10, 5, null);
            pctx.AddUsage(null, 7, 12);
            pctx.AddUsage(0, 0, 0);
            Check("P1-B usage：total=0/缺字段用 prompt+completion 兜底，全 0 不计次数",
                pctx.AccumulatedPromptTokens == 110 && pctx.AccumulatedCompletionTokens == 62
                && pctx.AccumulatedTotalTokens == 177 && pctx.UsageResponseCount == 3,
                $"{pctx.AccumulatedPromptTokens}/{pctx.AccumulatedCompletionTokens}/{pctx.AccumulatedTotalTokens}/{pctx.UsageResponseCount}");

            static AppSettings S(bool disableThinking = false, int maxTokens = 1024)
            {
                var s = new AppSettings
                {
                    ProviderId = "openai", SourceLang = "ja", TargetLang = "zh-CN", ContextScope = "off",
                    Concurrency = 1, CacheEnabled = false, UseGlossary = false, ProtectControlCodes = false,
                    BatchOverride = 1, RetryCount = 0
                };
                var p = s.GetProvider("openai");
                p.ApiKey = "test-key"; p.BaseUrl = "http://localhost/v1"; p.Model = "test-model";
                p.MaxCharsPerRequest = 2000; p.MaxTokens = maxTokens; p.DisableThinking = disableThinking;
                return s;
            }
            static TranslationProject P(string id, int count = 1)
            {
                var p = new TranslationProject
                {
                    GameId = id, GameTitle = id, EngineId = "mv", SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "openai"
                };
                for (var i = 0; i < count; i++)
                    p.Segments.Add(new Segment
                    {
                        Id = id + i, File = "Map001.json", Locator = i.ToString(), Kind = "message", Original = "こんにちは"
                    });
                return p;
            }

            // Extra 不得覆盖 max_tokens/model/messages/stream；放大重试必须真发 2048。
            {
                var s = S(disableThinking: true, maxTokens: 1024);
                s.GetProvider("openai").Extra =
                    "{\"max_tokens\":32,\"model\":\"evil-model\",\"messages\":[],\"stream\":true,\"seed\":42}";
                var h = new ScriptedUsageHandler(
                    (HttpStatusCode.OK, UsageJson("", "length", 100, 900, 0, "思考把额度吃光")),
                    (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 100, 50, 150)));
                var svc = new TranslationService(new HttpClient(h));
                svc.RunAsync(P("p1b-extra"), s, new GlossaryStore(), new TranslationCache(), _ => true, null, default,
                    (_, _, _) => true, preview: true).GetAwaiter().GetResult();
                var first = h.RequestBodies.Count > 0 ? h.RequestBodies[0] : "";
                var second = h.RequestBodies.Count > 1 ? h.RequestBodies[1] : "";
                Check("P1-B Extra：不覆盖协议字段，/no_think 与放大后的 max_tokens=2048 真实生效",
                    h.RequestBodies.Count == 2 && first.Contains("\"seed\":42") && first.Contains("/no_think")
                    && first.Contains("\"model\":\"test-model\"") && !first.Contains("evil-model")
                    && first.Contains("\"max_tokens\":1024") && !first.Contains("\"stream\"")
                    && second.Contains("\"max_tokens\":2048") && second.Contains("/no_think")
                    && svc.EscalatedTokens == 2048 && svc.RunTotalTokens == 1150 && svc.RunUsageResponses == 2,
                    $"req={h.RequestBodies.Count} esc={svc.EscalatedTokens} total={svc.RunTotalTokens}");
            }

            // 服务层预算：preview 在首个 chunk 达预算后取消后续请求；本轮已产生 usage 仍由 ledger 入账。
            {
                var s = S();
                s.UsageBudgetTokens = 100;
                var h = new ScriptedUsageHandler(
                    (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 100, 40, 140)),
                    (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 10, 5, 15)));
                var svc = new TranslationService(new HttpClient(h));
                Exception? error = null;
                try
                {
                    svc.RunAsync(P("p1b-budget", 2), s, new GlossaryStore(), new TranslationCache(), _ => true, null, default,
                        (_, _, _) => true, preview: true).GetAwaiter().GetResult();
                }
                catch (Exception ex) { error = ex; }
                Check("P1-B 预算：preview 服务层在首个 chunk 达预算后叫停（只发 1 次）且本轮 usage 可入账",
                    error is OperationCanceledException && svc.BudgetStopped && h.RequestBodies.Count == 1
                    && svc.RunTotalTokens == 140 && UsageLedger.Accumulate(s, svc)
                    && s.UsagePromptTokensTotal == 100 && s.UsageCompletionTokensTotal == 40 && s.UsageRequestsTotal == 1,
                    $"error={error?.GetType().Name} req={h.RequestBodies.Count} total={svc.RunTotalTokens}");
            }

            // 队列复用同一 service：下一次 run 重置 EscalatedTokens / UsedThinkingFallback / ChunkTimings。
            {
                var s = S(disableThinking: true, maxTokens: 1024);
                var h = new ScriptedUsageHandler(
                    (HttpStatusCode.OK, UsageJson("", "length", 100, 900, 1000, "思考把额度吃光")),
                    (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 100, 50, 150)),
                    (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 10, 5, 15)),
                    (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 10, 5, 15)));
                var svc = new TranslationService(new HttpClient(h));
                svc.RunAsync(P("p1b-diag"), s, new GlossaryStore(), new TranslationCache(), _ => true, null, default,
                    (_, _, _) => true, preview: true).GetAwaiter().GetResult();
                var firstEsc = svc.EscalatedTokens == 2048;
                var s2 = S();
                s2.UsageBudgetTokens = 1;
                Exception? error = null;
                try
                {
                    svc.RunAsync(P("p1b-diag2", 2), s2, new GlossaryStore(), new TranslationCache(), _ => true, null, default,
                        (_, _, _) => true, preview: true).GetAwaiter().GetResult();
                }
                catch (Exception ex) { error = ex; }
                Check("P1-B 队列诊断：同一 service 下一次 run 重置 EscalatedTokens/UsedThinkingFallback/ChunkTimings",
                    firstEsc && error is OperationCanceledException && svc.EscalatedTokens == 0 && !svc.UsedThinkingFallback
                    && svc.ChunkTimings.Count == 0 && svc.RunTotalTokens == 15,
                    $"firstEsc={firstEsc} error={error?.GetType().Name} esc={svc.EscalatedTokens} timings={svc.ChunkTimings.Count}");
            }

            // 术语读取端快照：UI 直接增删 Entries 时后台 Protect/Enforce/HitsAny 不抛“集合已修改”。
            {
                var g = new GlossaryStore();
                g.Entries.Clear();
                for (var i = 0; i < 20; i++)
                    g.Entries.Add(new GlossaryEntry { Source = "Term" + i, Target = "术语" + i, Enabled = true });
                var errors = 0;
                var firstError = "";
                var readers = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
                {
                    try
                    {
                        for (var i = 0; i < 400; i++)
                        {
                            g.Protect("Term1 和 Term5", "g");
                            g.HitsAny("Term2");
                            g.Enforce("Term1 / Term3", "g", out _);
                        }
                    }
                    catch (Exception ex)
                    {
                        Interlocked.Increment(ref errors);
                        if (firstError.Length == 0) firstError = ex.GetType().Name + ": " + ex.Message;
                    }
                })).ToArray();
                var writer = Task.Run(() =>
                {
                    try
                    {
                        for (var i = 0; i < 300; i++)
                        {
                            g.Entries.Add(new GlossaryEntry { Source = "Tmp" + i, Target = "临时" + i, Enabled = true });
                            if (g.Entries.Count > 30) g.Entries.RemoveAt(g.Entries.Count - 1);
                        }
                    }
                    catch (Exception ex)
                    {
                        Interlocked.Increment(ref errors);
                        if (firstError.Length == 0) firstError = ex.GetType().Name + ": " + ex.Message;
                    }
                });
                Task.WaitAll(readers.Append(writer).ToArray());
                Check("P1-B 术语并发：UI 增删时后台 Protect/Enforce/HitsAny 不抛集合已修改", errors == 0,
                    "errors=" + errors + (firstError.Length > 0 ? " first=" + firstError : ""));
            }
        }
        catch (Exception ex)
        {
            Check("P1-B 计费/诊断自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }

    /// <summary>自动关思考 / 放大 max_tokens 重试时，所有实际请求的 usage 都应回写并累计到本轮统计。</summary>
    private static void TestRetryUsageAccumulation()
    {
        try
        {
            static TranslationProject Project()
            {
                var p = new TranslationProject
                {
                    GameId = "selftest-usage-retry", GameTitle = "usage-retry", EngineId = "mv",
                    SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "openai"
                };
                p.Segments.Add(new Segment
                {
                    Id = "usage-retry-0", File = "Map001.json", Locator = "0", Kind = "message", Original = "こんにちは"
                });
                return p;
            }

            static AppSettings Settings(bool disableThinking = false)
            {
                var s = new AppSettings
                {
                    ProviderId = "openai", SourceLang = "ja", TargetLang = "zh-CN", ContextScope = "off",
                    Concurrency = 1, CacheEnabled = false, UseGlossary = false, ProtectControlCodes = false,
                    BatchOverride = 1, RetryCount = 0
                };
                var ps = s.GetProvider("openai");
                ps.ApiKey = "test-key";
                ps.BaseUrl = "http://localhost/v1";
                ps.Model = "test-model";
                ps.MaxCharsPerRequest = 2000;
                ps.MaxTokens = 1024;
                ps.DisableThinking = disableThinking;
                return s;
            }

            static (TranslationService Svc, TranslationProject Project, ScriptedUsageHandler Handler, AppSettings Settings) Run(
                bool disableThinking, params (HttpStatusCode Status, string Json)[] responses)
            {
                var handler = new ScriptedUsageHandler(responses);
                var svc = new TranslationService(new HttpClient(handler));
                var project = Project();
                var settings = Settings(disableThinking);
                svc.RunAsync(project, settings, new GlossaryStore(), new TranslationCache(), _ => true,
                    null, default, (_, _, _) => true, preview: true).GetAwaiter().GetResult();
                return (svc, project, handler, settings);
            }

            // 1) 首次只吐思考（带 usage）→ 自动 /no_think 重试（带 usage）：两次都计入。
            var a = Run(false,
                (HttpStatusCode.OK, UsageJson("", "stop", 100, 40, 140, "先思考一下")),
                (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 120, 10, 130)));
            Check("P1-6 重试 usage：自动 /no_think 重试累计首次与最终两次 usage",
                a.Svc.UsedThinkingFallback && a.Project.Segments[0].HasTranslation
                && a.Svc.RunPromptTokens == 220 && a.Svc.RunCompletionTokens == 50
                && a.Svc.RunTotalTokens == 270 && a.Svc.RunUsageResponses == 2
                && a.Handler.RequestBodies.Count == 2
                && !a.Handler.RequestBodies[0].Contains("no_think")
                && a.Handler.RequestBodies[1].Contains("no_think")
                && a.Svc.BuildUsageSummary(a.Settings.GetProvider("openai")).Contains("Token 本轮 270")
                && a.Svc.BuildUsageSummary(a.Settings.GetProvider("openai")).Contains("2 次带 usage"),
                $"total={a.Svc.RunTotalTokens} p={a.Svc.RunPromptTokens} c={a.Svc.RunCompletionTokens} n={a.Svc.RunUsageResponses}");
            Check("P1-6 重试 usage：预算提醒使用含重试的累计值（首次 140 未达，两次 270 达预算）",
                TranslationService.FormatBudgetWarning(140, 270) == ""
                && TranslationService.FormatBudgetWarning(a.Svc.RunTotalTokens, 270).Contains("⚠ 已达 token 预算 270"),
                $"total={a.Svc.RunTotalTokens}");

            // 2) 普通一次请求：累计不变，也不误触发重试标记。
            var b = Run(false, (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 11, 7, 18)));
            Check("P1-6 重试 usage：普通单次请求仍只计一次 usage",
                !b.Svc.UsedThinkingFallback && b.Svc.EscalatedTokens == 0 && b.Handler.RequestBodies.Count == 1
                && b.Svc.RunPromptTokens == 11 && b.Svc.RunCompletionTokens == 7
                && b.Svc.RunTotalTokens == 18 && b.Svc.RunUsageResponses == 1,
                $"total={b.Svc.RunTotalTokens} n={b.Svc.RunUsageResponses}");

            // 3) 输出被思考吃光触发 max_tokens 放大重试：两次 usage 都计入。
            var c = Run(true,
                (HttpStatusCode.OK, UsageJson("", "length", 100, 900, 1000, "思考把额度吃光")),
                (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 100, 50, 150)));
            Check("P1-6 重试 usage：放大 max_tokens 重试累计两次 usage",
                c.Svc.EscalatedTokens == 2048 && c.Project.Segments[0].HasTranslation
                && c.Handler.RequestBodies.Count == 2 && c.Handler.RequestBodies[1].Contains("\"max_tokens\":2048")
                && c.Svc.RunPromptTokens == 200 && c.Svc.RunCompletionTokens == 950
                && c.Svc.RunTotalTokens == 1150 && c.Svc.RunUsageResponses == 2,
                $"escalated={c.Svc.EscalatedTokens} total={c.Svc.RunTotalTokens} n={c.Svc.RunUsageResponses}");

            // 4) 重试失败且第二次未返回 usage：首次已产生的 usage 仍保留。
            var d = Run(false,
                (HttpStatusCode.OK, UsageJson("", "stop", 100, 40, 140, "先思考一下")),
                (HttpStatusCode.InternalServerError, "{\"error\":\"boom\"}"));
            Check("P1-6 重试 usage：重试失败仍保留首次 usage",
                !d.Project.Segments[0].HasTranslation
                && d.Svc.RunPromptTokens == 100 && d.Svc.RunCompletionTokens == 40
                && d.Svc.RunTotalTokens == 140 && d.Svc.RunUsageResponses == 1,
                $"total={d.Svc.RunTotalTokens} n={d.Svc.RunUsageResponses} translated={d.Project.Segments[0].HasTranslation}");

            // 5) 重试也失败但第二次已产生 usage：连同首次一起累计，不重复、不遗漏。
            var e = Run(false,
                (HttpStatusCode.OK, UsageJson("", "stop", 100, 40, 140, "先思考一下")),
                (HttpStatusCode.OK, UsageJson("", "stop", 50, 20, 70, "仍然只思考")));
            Check("P1-6 重试 usage：重试失败时第二次已产生的 usage 也计入",
                !e.Project.Segments[0].HasTranslation
                && e.Svc.RunPromptTokens == 150 && e.Svc.RunCompletionTokens == 60
                && e.Svc.RunTotalTokens == 210 && e.Svc.RunUsageResponses == 2,
                $"total={e.Svc.RunTotalTokens} n={e.Svc.RunUsageResponses} translated={e.Project.Segments[0].HasTranslation}");
        }
        catch (Exception ex)
        {
            Check("P1-6 重试 usage：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }

    /// <summary>Medium2：RunAsync 成功/保存失败/取消退出时，调用方统一把本次 usage 记入 AppSettings，且只记一次。</summary>
    private static void TestRunUsageAccounting()
    {
        static TranslationProject Project(int count = 1)
        {
            var p = new TranslationProject
            {
                GameId = "selftest-usage-ledger", GameTitle = "usage-ledger", EngineId = "mv",
                SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "openai"
            };
            for (var i = 0; i < count; i++)
                p.Segments.Add(new Segment
                {
                    Id = "usage-ledger-" + i, File = "Map001.json", Locator = i.ToString(), Kind = "message", Original = "こんにちは"
                });
            return p;
        }

        static AppSettings Settings()
        {
            var s = new AppSettings
            {
                ProviderId = "openai", SourceLang = "ja", TargetLang = "zh-CN", ContextScope = "off",
                Concurrency = 1, CacheEnabled = false, UseGlossary = false, ProtectControlCodes = false,
                BatchOverride = 1, RetryCount = 0
            };
            var ps = s.GetProvider("openai");
            ps.ApiKey = "test-key";
            ps.BaseUrl = "http://localhost/v1";
            ps.Model = "test-model";
            ps.MaxCharsPerRequest = 2000;
            ps.MaxTokens = 1024;
            return s;
        }

        static string Record(AppSettings settings, TranslationService svc, ProviderSettings ps)
            => MainViewModel.AccumulateRunTranslationUsage(settings, svc)
                ? MainViewModel.FormatRunTranslationUsageSummary(settings, svc, ps)
                : "";

        try
        {
            // 1) 最终 checkpoint 返回 false → RunAsync 抛 ProjectSaveFailedException，但 100+40 已产生并应入账一次。
            {
                var settings = Settings();
                var ps = settings.GetProvider("openai");
                var handler = new ScriptedUsageHandler((HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 100, 40, 140)));
                var svc = new TranslationService(new HttpClient(handler));
                var project = Project();
                Exception? error = null;
                var calls = 0;
                var text = "";
                try
                {
                    var r = MainViewModel.RunTranslationWithUsageAccountingAsync(
                        () => svc.RunAsync(project, settings, new GlossaryStore(), new TranslationCache(), _ => true,
                            null, default, checkpoint: (_, _, _) => false),
                        () => { calls++; return Record(settings, svc, ps); }).GetAwaiter().GetResult();
                    text = r.UsageText;
                }
                catch (Exception ex) { error = ex; }
                Check("M2 usage 账本：最终保存失败抛 ProjectSaveFailedException，已产生的 100+40 仍入账且只记一次",
                    error is ProjectSaveFailedException && calls == 1
                    && settings.UsagePromptTokensTotal == 100 && settings.UsageCompletionTokensTotal == 40
                    && settings.UsagePromptTokensTotal + settings.UsageCompletionTokensTotal == 140
                    && settings.UsageRequestsTotal == 1 && text == "",
                    $"error={error?.GetType().Name} calls={calls} prompt={settings.UsagePromptTokensTotal} completion={settings.UsageCompletionTokensTotal} total={settings.UsagePromptTokensTotal + settings.UsageCompletionTokensTotal} requests={settings.UsageRequestsTotal}");
            }

            // 2) 成功一次 100+40：只记一次（不是成功回调 + finally 双记），摘要仍为本轮+累计。
            {
                var settings = Settings();
                var ps = settings.GetProvider("openai");
                var handler = new ScriptedUsageHandler((HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 100, 40, 140)));
                var svc = new TranslationService(new HttpClient(handler));
                var project = Project();
                var calls = 0;
                var r = MainViewModel.RunTranslationWithUsageAccountingAsync(
                    () => svc.RunAsync(project, settings, new GlossaryStore(), new TranslationCache(), _ => true,
                        null, default, preview: true),
                    () => { calls++; return Record(settings, svc, ps); }).GetAwaiter().GetResult();
                Check("M2 usage 账本：成功一次 100+40 只入账一次，Settings 累计 140 且摘要为“本轮+累计”",
                    calls == 1 && r.Result == 1 && project.Segments[0].HasTranslation
                    && settings.UsagePromptTokensTotal == 100 && settings.UsageCompletionTokensTotal == 40
                    && settings.UsagePromptTokensTotal + settings.UsageCompletionTokensTotal == 140
                    && settings.UsageRequestsTotal == 1
                    && r.UsageText.Contains("Token 本轮 140") && r.UsageText.Contains("累计 140 tokens")
                    && r.UsageText.Contains("1 次带 usage") && !r.UsageText.Contains("累计 280"),
                    $"calls={calls} result={r.Result} prompt={settings.UsagePromptTokensTotal} completion={settings.UsageCompletionTokensTotal} requests={settings.UsageRequestsTotal} text={r.UsageText}");
            }

            // 3) 队列复用同一 service 连续两次 run：第一次保存失败（100+40），第二次成功（30+20），累计 190 且不重复。
            {
                var settings = Settings();
                var ps = settings.GetProvider("openai");
                var handler = new ScriptedUsageHandler(
                    (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 100, 40, 140)),
                    (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 30, 20, 50)));
                var svc = new TranslationService(new HttpClient(handler));
                Exception? firstError = null;
                var calls = 0;
                try
                {
                    MainViewModel.RunTranslationWithUsageAccountingAsync(
                        () => svc.RunAsync(Project(), settings, new GlossaryStore(), new TranslationCache(), _ => true,
                            null, default, checkpoint: (_, _, _) => false),
                        () => { calls++; return Record(settings, svc, ps); }).GetAwaiter().GetResult();
                }
                catch (Exception ex) { firstError = ex; }
                var afterFirst = settings.UsagePromptTokensTotal == 100 && settings.UsageCompletionTokensTotal == 40
                                 && settings.UsageRequestsTotal == 1;
                var r2 = MainViewModel.RunTranslationWithUsageAccountingAsync(
                    () => svc.RunAsync(Project(), settings, new GlossaryStore(), new TranslationCache(), _ => true,
                        null, default, preview: true),
                    () => { calls++; return Record(settings, svc, ps); }).GetAwaiter().GetResult();
                Check("M2 usage 账本：同一 service 连续两次（保存失败 100+40 → 成功 30+20）累计 130/60/190、2 次且不重复",
                    firstError is ProjectSaveFailedException && afterFirst && calls == 2 && r2.Result == 1
                    && settings.UsagePromptTokensTotal == 130 && settings.UsageCompletionTokensTotal == 60
                    && settings.UsagePromptTokensTotal + settings.UsageCompletionTokensTotal == 190
                    && settings.UsageRequestsTotal == 2
                    && r2.UsageText.Contains("Token 本轮 50") && r2.UsageText.Contains("累计 190 tokens")
                    && r2.UsageText.Contains("2 次带 usage"),
                    $"first={(firstError?.GetType().Name ?? "null")} calls={calls} prompt={settings.UsagePromptTokensTotal} completion={settings.UsageCompletionTokensTotal} total={settings.UsagePromptTokensTotal + settings.UsageCompletionTokensTotal} requests={settings.UsageRequestsTotal} text={r2.UsageText}");
            }

            // 4) 真实 RunAsync 取消：两条文本并发 1，第一条已返回 usage=100+40 后在进度回调取消，第二次请求未发出。
            {
                var settings = Settings();
                var ps = settings.GetProvider("openai");
                var handler = new ScriptedUsageHandler(
                    (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 100, 40, 140)),
                    (HttpStatusCode.OK, UsageJson("[\"你好\"]", "stop", 30, 20, 50)));
                var svc = new TranslationService(new HttpClient(handler));
                var project = Project(2);
                using var cts = new CancellationTokenSource();
                var calls = 0;
                var cancelled = false;
                Exception? cancelError = null;
                try
                {
                    MainViewModel.RunTranslationWithUsageAccountingAsync(
                        () => svc.RunAsync(project, settings, new GlossaryStore(), new TranslationCache(), _ => true,
                            new InlineProgress(p =>
                            {
                                if (p.Done >= 1 && !cts.IsCancellationRequested)
                                {
                                    cancelled = true;
                                    cts.Cancel();
                                }
                            }),
                            cts.Token, preview: true),
                        () => { calls++; return Record(settings, svc, ps); }).GetAwaiter().GetResult();
                }
                catch (Exception ex) { cancelError = ex; }
                Check("M2 usage 账本：真实 RunAsync 取消（已产生 100+40）仍入账且只记一次，第二次请求未发出",
                    cancelled && cancelError is OperationCanceledException && calls == 1
                    && handler.RequestBodies.Count == 1
                    && settings.UsagePromptTokensTotal == 100 && settings.UsageCompletionTokensTotal == 40
                    && settings.UsagePromptTokensTotal + settings.UsageCompletionTokensTotal == 140
                    && settings.UsageRequestsTotal == 1,
                    $"cancelled={cancelled} error={cancelError?.GetType().Name} calls={calls} requests={handler.RequestBodies.Count} prompt={settings.UsagePromptTokensTotal} completion={settings.UsageCompletionTokensTotal} total={settings.UsagePromptTokensTotal + settings.UsageCompletionTokensTotal}");
            }
        }
        catch (Exception ex)
        {
            Check("M2 usage 账本：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }

    private sealed class InlineProgress : IProgress<TranslationProgress>
    {
        private readonly Action<TranslationProgress> _onReport;
        public InlineProgress(Action<TranslationProgress> onReport) => _onReport = onReport;
        public void Report(TranslationProgress value) => _onReport(value);
    }

    private static string UsageJson(string content, string finishReason, int prompt, int completion, int total, string reasoning = "")
    {
        static string Esc(string s) => System.Text.Json.JsonSerializer.Serialize(s);
        return "{\"choices\":[{\"message\":{\"content\":" + Esc(content) +
               ",\"reasoning_content\":" + Esc(reasoning) + "},\"finish_reason\":" + Esc(finishReason) +
               "}],\"usage\":{\"prompt_tokens\":" + prompt + ",\"completion_tokens\":" + completion +
               ",\"total_tokens\":" + total + "}}";
    }

    private sealed class ScriptedUsageHandler : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Status, string Json)> _responses;
        public List<string> RequestBodies { get; } = new();

        public ScriptedUsageHandler(params (HttpStatusCode Status, string Json)[] responses)
        {
            _responses = new Queue<(HttpStatusCode, string)>(responses);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestBodies.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken));
            if (_responses.Count == 0) throw new InvalidOperationException("脚本化 usage 响应已用尽");
            var (status, json) = _responses.Dequeue();
            return new HttpResponseMessage(status)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        }
    }

    private sealed class UsageStubHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var json = "{\"choices\":[{\"message\":{\"content\":\"[\\\"你好\\\"]\"},\"finish_reason\":\"stop\"}]," +
                       "\"usage\":{\"prompt_tokens\":11,\"completion_tokens\":7,\"total_tokens\":18}}";
            var resp = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
            return Task.FromResult(resp);
        }
    }
}
