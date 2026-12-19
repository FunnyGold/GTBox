// H5 低项修复自包含隔离 harness（task-47）：仅本机 127.0.0.1 假 OpenAI，无外网/真实 Key。
// 覆盖：F-14 预估扣 TM/缓存命中（不增 HitCount）、F-15 最坏请求含回退链与重试钳制、
//       F-16 术语翻译可取消并保留进度/usage、F-17 回退/多引擎不套主引擎单价、
//       F-19 估算 getter 不同步全量（占位+后台刷新）、F-21 暂停后立刻停止仍等暂停保存完成。
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Threading;
using GTBox.App;
using GTBox.Core;
using GTBox.Core.Assets;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace H5LowFixesHarness;

internal sealed class UiService : IUiService
{
    public readonly List<string> Infos = new(), Errors = new(), Confirms = new();
    public string? PickFile(string filter, string title) => null;
    public string? PickFolder(string title) => null;
    public string? SaveFile(string filter, string defaultName, string title) => null;
    public bool Confirm(string message, string title = "确认") { lock (Confirms) Confirms.Add(message); return true; }
    public void Info(string message) { lock (Infos) Infos.Add(message); }
    public void Error(string message) { lock (Errors) Errors.Add(message); }
    public void OpenFolder(string path) { }
    public void OpenUrl(string url) { }
}

internal sealed class FakeOpenAiServer
{
    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly object _sync = new();
    public readonly int Port;
    private int _seq;
    public volatile int DelayMs;
    public volatile int FailStatus;
    public int Requests, Completed, FailResponses, Aborted, Active;

    public FakeOpenAiServer(int port) { Port = port; _listener.Prefixes.Add($"http://127.0.0.1:{port}/"); }
    public void Start() { _listener.Start(); _ = AcceptLoop(); }
    public void Stop() { try { _shutdown.Cancel(); _listener.Stop(); _listener.Close(); } catch { } }
    public void Reset()
    {
        lock (_sync)
        {
            Interlocked.Exchange(ref _seq, 0); Interlocked.Exchange(ref Requests, 0);
            Interlocked.Exchange(ref Completed, 0); Interlocked.Exchange(ref FailResponses, 0);
            Interlocked.Exchange(ref Aborted, 0); Interlocked.Exchange(ref Active, 0);
        }
        FailStatus = 0;
    }
    private async Task AcceptLoop()
    {
        while (!_shutdown.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync(); } catch { break; }
            _ = Task.Run(() => Handle(ctx));
        }
    }
    private async Task Handle(HttpListenerContext ctx)
    {
        var req = ctx.Request; var resp = ctx.Response;
        var seq = Interlocked.Increment(ref _seq);
        Interlocked.Increment(ref Requests);
        string body;
        try { using var sr = new StreamReader(req.InputStream, Encoding.UTF8); body = await sr.ReadToEndAsync(); }
        catch { try { resp.Abort(); } catch { } return; }
        List<string>? texts = null;
        try
        {
            var root = JsonNode.Parse(body);
            var userText = (root?["messages"] as JsonArray)?.LastOrDefault()?["content"]?.GetValue<string>();
            if (userText is not null)
            {
                const string marker = "待翻译文本（JSON 数组）：\n";
                var i = userText.IndexOf(marker, StringComparison.Ordinal);
                if (i < 0) i = userText.IndexOf('[') - 1;
                if (i >= 0)
                {
                    var start = i + marker.Length;
                    var end = userText.LastIndexOf(']');
                    if (start <= end)
                    {
                        var arr = JsonNode.Parse(userText[start..(end + 1)]) as JsonArray;
                        texts = arr?.Select(n => n?.GetValue<string>() ?? "").ToList();
                    }
                }
            }
        }
        catch { }
        Interlocked.Increment(ref Active);
        try
        {
            var delay = DelayMs;
            if (delay > 0) await Task.Delay(delay, _shutdown.Token);
            if (texts is null) { resp.StatusCode = 400; var e = Encoding.UTF8.GetBytes("{\"error\":\"no texts\"}"); await resp.OutputStream.WriteAsync(e); resp.Close(); return; }
            var fail = FailStatus;
            if (fail > 0)
            {
                resp.StatusCode = fail;
                var e = Encoding.UTF8.GetBytes("{\"error\":\"fake failure " + fail + "\"}");
                resp.ContentType = "application/json; charset=utf-8"; resp.ContentLength64 = e.Length;
                await resp.OutputStream.WriteAsync(e); resp.Close();
                Interlocked.Increment(ref FailResponses);
                return;
            }
            var translated = texts.Select(t => "【译】" + t).ToList();
            var content = JsonSerializer.Serialize(translated);
            var prompt = 100 + texts.Count * 10;
            var completion = 50 + texts.Count * 5;
            var payload = new JsonObject
            {
                ["id"] = "fake-" + seq, ["object"] = "chat.completion", ["model"] = "fake-local-model",
                ["choices"] = new JsonArray { new JsonObject { ["index"] = 0, ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = content }, ["finish_reason"] = "stop" } },
                ["usage"] = new JsonObject { ["prompt_tokens"] = prompt, ["completion_tokens"] = completion, ["total_tokens"] = prompt + completion }
            };
            var bytes = Encoding.UTF8.GetBytes(payload.ToJsonString());
            resp.StatusCode = 200; resp.ContentType = "application/json; charset=utf-8"; resp.ContentLength64 = bytes.Length;
            await resp.OutputStream.WriteAsync(bytes); resp.Close();
            Interlocked.Increment(ref Completed);
        }
        catch { Interlocked.Increment(ref Aborted); try { resp.Abort(); } catch { } }
        finally { Interlocked.Decrement(ref Active); }
    }
}

internal static class Program
{
    private const string GameId = "h5-fixture";
    private const int TotalSegments = 16;
    private static string _work = "", _data = "", _gameDir = "";
    private static int _pass, _fail;
    private static readonly List<string> _out = new();
    private static FakeOpenAiServer _server = null!;
    private static readonly JsonSerializerOptions JOpts = new() { WriteIndented = false, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [STAThread]
    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        _work = Environment.GetEnvironmentVariable("H5QF_WORK") ?? Path.Combine(Environment.CurrentDirectory, "work");
        _data = Path.Combine(_work, "data"); _gameDir = Path.Combine(_work, "game");
        foreach (var d in new[] { _data, _gameDir }) { try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch { } Directory.CreateDirectory(d); }
        Environment.SetEnvironmentVariable("GTBOX_DATA_DIR", _data);
        AppPaths.Initialize();
        Directory.CreateDirectory(Path.Combine(_gameDir, "www", "data"));
        File.WriteAllText(Path.Combine(_gameDir, "Game.exe"), "");
        File.WriteAllText(Path.Combine(_gameDir, "www", "data", "MapInfos.json"),
            "[{\"id\":1,\"name\":\"测试地图一\",\"expanded\":false,\"order\":1,\"parentId\":0},{\"id\":2,\"name\":\"测试地图二\",\"expanded\":false,\"order\":2,\"parentId\":0}]");
        File.WriteAllText(Path.Combine(_gameDir, "www", "data", "Map001.json"), "{\"events\":[]}");
        File.WriteAllText(Path.Combine(_gameDir, "www", "data", "Map002.json"), "{\"events\":[]}");
        _server = new FakeOpenAiServer(FreePort()); _server.Start();
        Out($"== H5 低项修复 harness (task-47) {DateTime.Now:yyyy-MM-dd HH:mm:ss} ==");
        Out($"Work={_work}; DataDir={AppPaths.DataDir}; FakeOpenAI=http://127.0.0.1:{_server.Port}/v1（仅本机）");
        var dispatcher = Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        var exit = 0;
        dispatcher.InvokeAsync(async () =>
        {
            try { exit = await RunAsync(); }
            catch (Exception ex) { Out("[FATAL] " + ex); exit = 3; }
            finally { try { _server.Stop(); } catch { } dispatcher.InvokeShutdown(); }
        });
        Dispatcher.Run();
        return exit;
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        var p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p;
    }
    private static void Out(string s) { Console.WriteLine(s); lock (_out) _out.Add(s); }
    private static void Check(string name, bool ok, string detail = "")
    {
        if (ok) { _pass++; Out($"[PASS] {name}" + (detail.Length > 0 ? " | " + detail : "")); }
        else { _fail++; Out($"[FAIL] {name}" + (detail.Length > 0 ? " | " + detail : "")); }
    }
    private static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    private static string Snapshot(object o) => JsonSerializer.Serialize(o, JOpts);

    private static async Task WaitUntil(Func<bool> cond, int timeoutMs, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!cond())
        {
            if (sw.ElapsedMilliseconds > timeoutMs) throw new TimeoutException("等待超时：" + what + $" ({timeoutMs}ms)");
            await Task.Delay(20);
        }
    }
    private static async Task WaitForIdle(MainViewModel vm, int timeoutMs)
    {
        var sw = Stopwatch.StartNew(); long quiet = 0;
        while (true)
        {
            if (!vm.Busy) { quiet += 20; if (quiet >= 240) return; } else quiet = 0;
            if (sw.ElapsedMilliseconds > timeoutMs) throw new TimeoutException("等待空闲超时");
            await Task.Delay(20);
        }
    }

    private static List<Segment> MakeSegments()
    {
        var list = new List<Segment>();
        for (int i = 1; i <= TotalSegments; i++)
            list.Add(new Segment
            {
                Id = $"seg-{i:D2}", Kind = "message",
                File = i <= 12 ? "www/data/Map001.json" : "www/data/Map002.json",
                Locator = $"events[{i}].pages[0].list[0].parameters[1]",
                Original = $"テスト台詞とても{i:D2}：これは翻訳用の短い文章です。"
            });
        return list;
    }

    private static void WriteFixture(Action<AppSettings>? configure = null)
    {
        foreach (var f in new[] { "translation-memory.json", "glossary.json", "translation-cache.json", "queue.json", "queue-history.json" })
        { try { var p = Path.Combine(_data, f); if (File.Exists(p)) File.Delete(p); } catch { } }
        var projectFile = ProjectStore.PathFor(GameId);
        try { if (File.Exists(projectFile)) File.Delete(projectFile); } catch { }
        var settings = AppSettings.CreateDefault();
        settings.ProviderId = "openai";
        settings.SourceLang = "ja"; settings.TargetLang = "zh-CN";
        settings.Concurrency = 2; settings.BatchOverride = 2; settings.TimeoutSeconds = 15;
        settings.RetryCount = 0; settings.ContextScope = "off";
        settings.UseGlossary = false; settings.GlossaryEnforce = false; settings.CacheEnabled = false;
        settings.ProtectControlCodes = true;
        settings.UpdateAutoCheck = false; settings.UpdateFeedUrl = "";
        settings.AutoScanGlossary = false; settings.AutoApplyAfterQueue = false;
        settings.UsagePromptTokensTotal = 0; settings.UsageCompletionTokensTotal = 0; settings.UsageRequestsTotal = 0; settings.UsageBudgetTokens = 0;
        settings.FallbackProviderIds = new List<string>(); settings.FallbackAllowPaidProviders = false;
        var openai = settings.GetProvider("openai");
        openai.Enabled = true; openai.ApiKey = "sk-local-fake-not-a-secret"; openai.BaseUrl = $"http://127.0.0.1:{_server.Port}/v1";
        openai.Model = "fake-local-model"; openai.MaxCharsPerRequest = 2000; openai.RequestsPerSecond = 100; openai.MaxTokens = 1024;
        openai.PromptPricePerMillion = 0; openai.CompletionPricePerMillion = 0;
        configure?.Invoke(settings);
        SettingsStore.Save(settings);
        var game = new GameEntry
        {
            Id = GameId, ExePath = Path.Combine(_gameDir, "Game.exe"), RootDir = _gameDir,
            EngineId = "mv", EngineName = "RPG Maker MV", Title = "H5 Fixture", AddedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds()
        };
        File.WriteAllText(AppPaths.LibraryFile, JsonSerializer.Serialize(new List<GameEntry> { game }, new JsonSerializerOptions { WriteIndented = true }));
        var project = new TranslationProject
        {
            GameId = GameId, GameTitle = "H5 Fixture", EngineId = "mv", SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "openai",
            CreatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds(), Segments = MakeSegments()
        };
        Directory.CreateDirectory(AppPaths.ProjectsDir);
        if (!ProjectStore.Save(project)) throw new InvalidOperationException("写入隔离测试项目失败");
    }

    private static async Task<(MainViewModel Vm, UiService Ui)> NewVmAsync(Action<AppSettings>? configure = null)
    {
        WriteFixture(configure);
        var ui = new UiService();
        var vm = new MainViewModel(ui);
        var game = vm.Games.FirstOrDefault(g => g.Id == GameId) ?? throw new InvalidOperationException("隔离库找不到 fixture 游戏");
        vm.SelectedGame = game;
        await WaitUntil(() => vm.Project is not null && vm.Project.Segments.Count == TotalSegments, 10000, "项目加载");
        await WaitForIdle(vm, 8000);
        return (vm, ui);
    }

    private static async Task<int> RunAsync()
    {
        await TestF14TmCacheDeductionAsync();
        await TestF15WorstCaseAsync();
        await TestF19AsyncEstimateAsync();
        await TestF16GlossaryCancelAsync();
        await TestF17GlossaryBillingTextAsync();
        await TestF21PauseThenImmediateStopAsync();
        Out("");
        Out($"汇总：通过 {_pass} / {_pass + _fail}，失败 {_fail}");
        return _fail == 0 ? 0 : 1;
    }

    // ───────── F-14：预估只读扣除 TM/缓存命中（不增 HitCount、不改账本/文件、不调用模型）─────────
    private static async Task TestF14TmCacheDeductionAsync()
    {
        Out("\n=== F-14 预估扣 TM/缓存命中 ===");
        _server.Reset(); _server.DelayMs = 0;
        var (vm, ui) = await NewVmAsync(s =>
        {
            var o = s.GetProvider("openai"); o.PromptPricePerMillion = 2; o.CompletionPricePerMillion = 8;
        });
        var project = vm.Project!;
        var segs = project.Segments;
        var store = TranslationMemoryStore.Shared;
        var tmEntries = new List<TranslationMemoryEntry>
        {
            new() { Original = segs[0].Original, Translated = "TM0", SourceLang = "ja", TargetLang = "zh-CN", GameId = GameId },
            new() { Original = segs[1].Original, Translated = "TM1", SourceLang = "ja", TargetLang = "zh-CN", GameId = GameId },
            new() { Original = segs[2].Original, Translated = "TM2", SourceLang = "ja", TargetLang = "zh-CN", GameId = "" },
            new() { Original = segs[3].Original, Translated = "TM3", SourceLang = "ja", TargetLang = "zh-CN", GameId = "" },
            new() { Original = segs[4].Original, Translated = "WRONG-LANG", SourceLang = "en", TargetLang = "zh-CN", GameId = GameId },
        };
        store.ReplaceAll(tmEntries);
        store.Enabled = true;
        long hitsBefore = store.HitCount;
        var beforeSettings = Snapshot(vm.Settings);
        var beforeProjectFile = Sha(ProjectStore.PathFor(GameId));
        var beforeProject = Snapshot(vm.Project);
        int beforeReq = _server.Requests;

        var e = await vm.EstimateTranslationAsync("all");
        long remainChars = segs.Skip(4).Sum(s => (long)s.Original.Length);
        long expP = (long)Math.Ceiling(remainChars * 1.2 + 6 * 320);
        long expC = (long)Math.Ceiling(remainChars * 1.25 + 6 * 24);
        double expCost = (expP * 2 + expC * 8) / 1_000_000.0;
        Check("TM：待译 16 中 4 条命中（本项目+全局，错语言不计）被扣除", e.TmHits == 4 && e.CacheHits == 0 && e.PendingSegments == 16 && e.ProviderSegments == 12 && e.PlannedRequests == 6 && e.ProviderChars == remainChars,
            $"tm={e.TmHits} cache={e.CacheHits} pending={e.PendingSegments} providerSeg={e.ProviderSegments} planned={e.PlannedRequests} chars={e.ProviderChars}/{remainChars}");
        Check("TM：tokens/费用/耗时按扣除后口径下调", e.EstimatedPromptTokens == expP && e.EstimatedCompletionTokens == expC && e.EstimatedTotalTokens == expP + expC && Math.Abs((e.EstimatedCost ?? -1) - expCost) < 1e-9,
            $"prompt={e.EstimatedPromptTokens}/{expP} completion={e.EstimatedCompletionTokens}/{expC} cost={e.EstimatedCost}/{expCost:0.########}");
        Check("TM：Summary/Detail 明示已扣 TM/缓存命中", e.SummaryText.Contains("已扣 TM/缓存命中：TM 4 条、缓存 0 条") && e.SummaryText.Contains("实际需引擎 12 条") && e.DetailText.Contains("预计 TM 命中 4 条"),
            e.SummaryText);
        Check("TM：只读查询不增加 HitCount", store.HitCount == hitsBefore, $"before={hitsBefore} after={store.HitCount}");
        Check("TM：不调用模型、不改设置/项目文件/内存项目", _server.Requests == beforeReq && Snapshot(vm.Settings) == beforeSettings && Sha(ProjectStore.PathFor(GameId)) == beforeProjectFile && Snapshot(vm.Project) == beforeProject);

        // 缓存：先清空 TM，按真实 key 规则写入 2 条缓存 + 1 条错误 provider 的 key（不应算命中）
        store.ReplaceAll(Array.Empty<TranslationMemoryEntry>());
        vm.Settings.CacheEnabled = true;
        vm.Settings.UseGlossary = false;
        vm.Settings.ProtectControlCodes = true;
        string KeyFor(Segment s, string provider = "openai")
        {
            var (step1, cmap) = ControlCodeGuard.Protect(s.Original);
            var variant = GlossaryStore.Signature(step1, cmap);
            return TranslationCache.Key(provider, project.SourceLang, project.TargetLang, variant, s.Original);
        }
        vm.Cache.Clear();
        vm.Cache.Set(KeyFor(segs[0]), "缓存0");
        vm.Cache.Set(KeyFor(segs[1]), "缓存1");
        vm.Cache.Set(KeyFor(segs[2], "echo"), "错误引擎key");
        int cacheCountBefore = vm.Cache.Count;
        bool cacheFileBefore = File.Exists(AppPaths.CacheFile);
        var e2 = await vm.EstimateTranslationAsync("all");
        long chars2 = segs.Skip(2).Sum(s => (long)s.Original.Length);
        long expP2 = (long)Math.Ceiling(chars2 * 1.2 + 7 * 320);
        Check("缓存：2 条命中（按控制码/术语签名+provider key）被扣除、错引擎 key 不计、TM 已清空", e2.CacheHits == 2 && e2.TmHits == 0 && e2.ProviderSegments == 14 && e2.PlannedRequests == 7 && e2.EstimatedPromptTokens == expP2,
            $"cache={e2.CacheHits} tm={e2.TmHits} providerSeg={e2.ProviderSegments} planned={e2.PlannedRequests} prompt={e2.EstimatedPromptTokens}/{expP2}");
        Check("缓存：Summary/Detail 明示缓存命中且只读不改缓存", e2.SummaryText.Contains("已扣 TM/缓存命中：TM 0 条、缓存 2 条") && e2.DetailText.Contains("预计 TM 命中 0 条、机翻缓存命中 2 条") && vm.Cache.Count == cacheCountBefore && File.Exists(AppPaths.CacheFile) == cacheFileBefore && store.HitCount == hitsBefore,
            e2.SummaryText);
        Check("缓存：不调用模型、不改项目文件/内存项目", _server.Requests == beforeReq && Snapshot(vm.Project) == beforeProject);

        // 全部命中：计划请求 0、tokens 0、无需请求
        vm.Settings.CacheEnabled = false;
        store.ReplaceAll(segs.Select(s => new TranslationMemoryEntry { Original = s.Original, Translated = "ALL", SourceLang = "ja", TargetLang = "zh-CN", GameId = GameId }));
        long hitsBeforeAll = store.HitCount;
        var e3 = await vm.EstimateTranslationAsync("all");
        Check("TM 全部命中：计划请求=0 / tokens=0 / 费用=0 / 无需请求 / HitCount 不变", e3.TmHits == 16 && e3.ProviderSegments == 0 && e3.PlannedRequests == 0 && e3.EstimatedTotalTokens == 0 && (e3.EstimatedCost ?? -1) == 0 && e3.DurationText == "无需请求" && store.HitCount == hitsBeforeAll && e3.SummaryText.Contains("已扣 TM/缓存命中：TM 16 条"),
            e3.SummaryText);
        // TM 关闭时不扣
        store.Enabled = false;
        var e4 = await vm.EstimateTranslationAsync("all");
        Check("TM 关闭：不预测命中（保守按全部待译）", e4.TmHits == 0 && e4.ProviderSegments == 16 && e4.PlannedRequests == 8 && e4.DetailText.Contains("TM 已关闭"), $"tm={e4.TmHits} planned={e4.PlannedRequests}");
        store.Enabled = true;
        store.ReplaceAll(Array.Empty<TranslationMemoryEntry>());
    }

    // ───────── F-15：最坏请求含回退链；RetryCount 0..10 钳制；文案不再自相矛盾 ─────────
    private static async Task TestF15WorstCaseAsync()
    {
        Out("\n=== F-15 最坏请求数含重试×回退链 ===");
        _server.Reset(); _server.DelayMs = 0;
        var (vm, ui) = await NewVmAsync(s =>
        {
            s.RetryCount = 2;
            s.FallbackProviderIds = new List<string> { "echo", "echo", "no-such-provider", "libretranslate" };
            s.FallbackAllowPaidProviders = false;
            var echo = s.GetProvider("echo"); echo.Enabled = true;
            var lt = s.GetProvider("libretranslate"); lt.Enabled = false;
        });
        var plan = ProviderFallback.BuildPlan(vm.Settings);
        var e = await vm.EstimateTranslationAsync("all");
        var notes = string.Join("\n", e.Notes);
        Check("回退链：计划请求 8 ×(1+重试2) ×(1+已启用备用1) = 最坏 48", plan.Fallbacks.Count == 1 && e.PlannedRequests == 8 && e.WorstCaseRequests == 48,
            $"fallbacks={plan.Fallbacks.Count} planned={e.PlannedRequests} worst={e.WorstCaseRequests}");
        Check("回退链：Notes 分段写清计划/重试上界 24/回退上界 48，不再写“不含失败重试”自相矛盾",
            notes.Contains("= 8 个计划请求") && notes.Contains("按重试 2 次（单引擎）上界约 24 个") && notes.Contains("再计入 1 个已启用备用引擎，最坏约 48 个") && !notes.Contains("不含失败重试、回退引擎"));
        vm.Settings.RetryCount = 50;
        var e2 = await vm.EstimateTranslationAsync("all");
        Check("RetryCount 旧配置 50 被钳到 10：8×11×2 = 176，Notes 显示 10 次", e2.WorstCaseRequests == 176 && e2.DetailText.Contains("按重试 10 次（单引擎）上界约 88 个") && e2.DetailText.Contains("最坏约 176 个"),
            $"worst={e2.WorstCaseRequests}");
        vm.Settings.RetryCount = 2;
        vm.Settings.FallbackProviderIds.Clear();
        var e3 = await vm.EstimateTranslationAsync("all");
        Check("无备用引擎：最坏 = 8×(1+2) = 24", e3.WorstCaseRequests == 24 && e3.DetailText.Contains("再计入 0 个已启用备用引擎，最坏约 24 个"), $"worst={e3.WorstCaseRequests}");
        var bare = new AppSettings { ProviderId = "missing-provider", BatchOverride = 2, Concurrency = 2, ContextScope = "off", RetryCount = 1, FallbackProviderIds = new List<string> { "echo" } };
        var bareEst = TranslationEstimator.Estimate(vm.Project!, bare, null, "off");
        Check("主引擎缺失/无 Providers：仍不新增条目（零副作用）", bare.Providers.Count == 0 && bareEst.PlannedRequests == 8 && bareEst.WorstCaseRequests == 16, $"providers={bare.Providers.Count} worst={bareEst.WorstCaseRequests}");
        Check("F-15：预估全程无模型调用", _server.Requests == 0, $"requests={_server.Requests}");
    }

    // ───────── F-19：getter 只读缓存/占位并触发后台刷新；显式 API 仍可 await 结果 ─────────
    private static async Task TestF19AsyncEstimateAsync()
    {
        Out("\n=== F-19 估算异步防抖（getter 不同步全量） ===");
        _server.Reset(); _server.DelayMs = 0;
        WriteFixture();
        var ui = new UiService();
        var vm = new MainViewModel(ui);
        var sw = Stopwatch.StartNew();
        var initialText = vm.TranslationEstimateText;
        var initialDetail = vm.TranslationEstimateDetailText;
        var initialStruct = vm.LastTranslationEstimate;
        sw.Stop();
        Check("getter 首次读取立即返回占位（不同步全量计算）", initialText.Contains("估算中") && initialDetail.Contains("估算中") && initialStruct is null && sw.ElapsedMilliseconds < 150,
            $"{sw.ElapsedMilliseconds}ms | {initialText}");
        var game = vm.Games.FirstOrDefault(g => g.Id == GameId) ?? throw new InvalidOperationException("隔离库找不到 fixture 游戏");
        vm.SelectedGame = game;
        await WaitUntil(() => vm.Project is not null && vm.Project.Segments.Count == TotalSegments, 10000, "项目加载");
        await WaitUntil(() => vm.LastTranslationEstimate is not null && vm.TranslationEstimateText.Contains("待译约 16 条"), 8000, "后台预估刷新");
        Check("后台刷新完成后 getter/结构化结果/明细可用且只读", vm.TranslationEstimateText == vm.LastTranslationEstimate!.SummaryText && vm.TranslationEstimateDetailText.Contains("非报价") && _server.Requests == 0,
            vm.TranslationEstimateText);
        // 返回的文本不应是占位；显式 EstimateTranslationAsync/RefreshTranslationEstimate 仍同步等待完整结果
        var sw2 = Stopwatch.StartNew();
        var e = await vm.EstimateTranslationAsync("all");
        Check("显式 EstimateTranslationAsync 仍返回完整结果并更新缓存", e.PlannedRequests == 8 && vm.LastTranslationEstimate?.SummaryText == e.SummaryText && vm.TranslationEstimateText == e.SummaryText, $"{sw2.ElapsedMilliseconds}ms {e.SummaryText}");
        var sw3 = Stopwatch.StartNew();
        var r = vm.RefreshTranslationEstimate("all");
        sw3.Stop();
        Check("RefreshTranslationEstimate 同步 API 在 UI 线程不死锁且结果正确", r.PlannedRequests == 8 && r.SummaryText == e.SummaryText && sw3.ElapsedMilliseconds < 5000, $"{sw3.ElapsedMilliseconds}ms");
        // 修改单价后 getter 不直接重算旧缓存：后台刷新应发现签名变化并更新费用
        var ps = vm.Settings.GetProvider("openai"); ps.PromptPricePerMillion = 2; ps.CompletionPricePerMillion = 8;
        await Task.Delay(550);
        var _ = vm.TranslationEstimateText; // getter 触发后台刷新
        await WaitUntil(() => vm.TranslationEstimateText.Contains("估算费用"), 8000, "后台刷新识别单价变化");
        Check("getter 触发后台刷新：设置变化后缓存自动更新且不阻塞调用线程", vm.LastTranslationEstimate?.HasPrice == true && vm.TranslationEstimateText.Contains("估算费用") && _server.Requests == 0,
            vm.TranslationEstimateText);
    }

    // ───────── F-16：术语翻译可取消（专用 CTS），取消不是失败，保留已填术语+usage 落盘 ─────────
    private static async Task TestF16GlossaryCancelAsync()
    {
        Out("\n=== F-16 翻译术语可取消并保留进度/usage ===");
        _server.Reset(); _server.DelayMs = 400;
        var (vm, ui) = await NewVmAsync();
        const int count = 60;
        for (int i = 1; i <= count; i++)
            vm.Glossary.Entries.Add(new GlossaryEntry { Source = $"term{i:D2}", Target = "", Enabled = true, Origin = "手填" });
        vm.TranslateGlossaryCommand.Execute(null);
        await WaitUntil(() => _server.Requests >= 2 && _server.Active >= 1 && vm.Busy, 8000, "术语翻译第二批在途");
        int doneBeforeCancel = vm.Glossary.Entries.Count(e => !string.IsNullOrWhiteSpace(e.Target));
        Check("术语翻译在途：未复用 _cts 时由专用取消源驱动（任务态未占暂停门）", doneBeforeCancel > 0 && doneBeforeCancel < count && !vm.IsTranslationTaskRunning && vm.StopCommand.CanExecute(null),
            $"done={doneBeforeCancel} active={_server.Active} requests={_server.Requests} canStop={vm.StopCommand.CanExecute(null)}");
        vm.StopCommand.Execute(null);
        await WaitUntil(() => !vm.Busy && !vm.TranslateGlossaryCommand.IsRunning, 6000, "术语翻译取消收尾");
        int doneAfterCancel = vm.Glossary.Entries.Count(e => !string.IsNullOrWhiteSpace(e.Target));
        var diskGlossary = File.ReadAllText(AppPaths.GlossaryFile, Encoding.UTF8);
        int diskDone = 0;
        try { diskDone = (JsonNode.Parse(diskGlossary) as JsonArray)?.Count(n => !string.IsNullOrWhiteSpace(n?["Target"]?.GetValue<string>())) ?? 0; } catch { }
        var diskSettings = SettingsStore.Load();
        Check("取消：快速收尾且不当作失败（无 Ui.Error）", vm.StatusText.Contains("术语翻译已取消") && ui.Errors.Count == 0 && vm.BusyText != "失败", $"Status={vm.StatusText} errors={ui.Errors.Count}");
        Check("取消：已填写术语保留在内存与磁盘", doneAfterCancel >= doneBeforeCancel && doneAfterCancel > 0 && doneAfterCancel < count && diskDone == doneAfterCancel && diskGlossary.Contains("【译】term"),
            $"before={doneBeforeCancel} after={doneAfterCancel} disk={diskDone}");
        Check("取消：已完成批次的真实 usage 入账并落盘（不丢、不重复）", diskSettings.UsageRequestsTotal >= 1 && diskSettings.UsagePromptTokensTotal > 0 && vm.Settings.UsagePromptTokensTotal == diskSettings.UsagePromptTokensTotal && vm.Settings.UsageCompletionTokensTotal == diskSettings.UsageCompletionTokensTotal && vm.Settings.UsageRequestsTotal == diskSettings.UsageRequestsTotal,
            $"disk={diskSettings.UsagePromptTokensTotal}/{diskSettings.UsageCompletionTokensTotal}/{diskSettings.UsageRequestsTotal} mem={vm.Settings.UsagePromptTokensTotal}/{vm.Settings.UsageCompletionTokensTotal}/{vm.Settings.UsageRequestsTotal}");
        Check("取消：后续批次不再发出（请求数停在已出发范围，无失败弹窗）", _server.Requests <= 3 && ui.Errors.Count == 0, $"requests={_server.Requests} completed={_server.Completed} aborted={_server.Aborted}");
        _server.DelayMs = 0;
    }

    // ───────── F-17：术语费用仅主引擎单独完成时才按主引擎单价；回退/多引擎只展示 tokens+引擎名 ─────────
    private static async Task TestF17GlossaryBillingTextAsync()
    {
        Out("\n=== F-17 术语翻译费用按实际引擎 ===");
        var (vm, ui) = await NewVmAsync();
        var ps = vm.Settings.GetProvider("openai");
        ps.PromptPricePerMillion = 2; ps.CompletionPricePerMillion = 8;
        var mi = typeof(MainViewModel).GetMethod("BuildGlossaryUsageText", BindingFlags.Instance | BindingFlags.NonPublic)
                 ?? throw new MissingMethodException("BuildGlossaryUsageText");
        string Usage(GlossaryTranslator.Result r) => (string)mi.Invoke(vm, new object[] { r, ps })!;

        var onlyPrimary = new GlossaryTranslator.Result { PromptTokens = 200, CompletionTokens = 100, TotalTokens = 300, UsageResponses = 1 };
        onlyPrimary.UsedProviderIds.Add("openai");
        var t1 = Usage(onlyPrimary);
        Check("仅主引擎完成：保留真实 tokens 且按主引擎单价估算费用", t1.Contains("Token 本轮 300") && t1.Contains("估算费用 0.0012"), t1);

        var fallback = new GlossaryTranslator.Result { PromptTokens = 200, CompletionTokens = 100, TotalTokens = 300, UsageResponses = 1, FallbackUsed = true };
        fallback.UsedProviderIds.Add("echo");
        var t2 = Usage(fallback);
        Check("回退到备用引擎完成：只展示真实 tokens + 引擎名，不套主引擎单价", t2.Contains("Token 本轮 300") && t2.Contains("输入 200 / 输出 100") && t2.Contains(TranslationProviders.NameOf("echo")) && !t2.Contains("· 估算费用") && t2.Contains("未按主引擎单价估算费用"),
            t2);

        var multi = new GlossaryTranslator.Result { PromptTokens = 200, CompletionTokens = 100, TotalTokens = 300, UsageResponses = 2, FallbackUsed = true };
        multi.UsedProviderIds.Add("openai"); multi.UsedProviderIds.Add("echo");
        var t3 = Usage(multi);
        Check("多引擎混合完成：只展示 tokens + 各引擎名，不给单一主引擎费用", t3.Contains("Token 本轮 300") && t3.Contains(TranslationProviders.NameOf("openai")) && t3.Contains(TranslationProviders.NameOf("echo")) && !t3.Contains("· 估算费用"), t3);

        var nonPrimary = new GlossaryTranslator.Result { PromptTokens = 200, CompletionTokens = 100, TotalTokens = 300, UsageResponses = 1 };
        nonPrimary.UsedProviderIds.Add("echo");
        var t4 = Usage(nonPrimary);
        Check("实际完成引擎非主引擎（即使未标 FallbackUsed）：不套主引擎单价", t4.Contains("Token 本轮 300") && t4.Contains(TranslationProviders.NameOf("echo")) && !t4.Contains("· 估算费用"), t4);
    }

    // ───────── F-21：暂停后立刻停止：run 结束返回时暂停保存任务已完成，已译部分不丢不错序 ─────────
    private static async Task TestF21PauseThenImmediateStopAsync()
    {
        Out("\n=== F-21 暂停保存与停止/最终保存时序 ===");
        _server.Reset(); _server.DelayMs = 350;
        var (vm, ui) = await NewVmAsync(s => { s.Concurrency = 2; s.BatchOverride = 2; });
        vm.TranslateCommand.Execute(null);
        await WaitUntil(() => _server.Requests >= 2 && vm.CanPauseTranslation, 5000, "在途请求");
        vm.TogglePauseTranslationCommand.Execute(null);
        vm.StopCommand.Execute(null); // 不等暂停落盘，立刻停止
        await WaitUntil(() => !vm.TranslateCommand.IsRunning && !vm.Busy, 4000, "停止收尾");
        var pauseTask = vm.TranslationPauseSaveTask;
        await Task.Delay(400);
        var disk = ProjectStore.Load(GameId);
        Check("暂停→立即停止：结束后暂停保存任务已被跟踪并成功完成（无失败）", pauseTask is not null && pauseTask.IsCompletedSuccessfully && vm.TranslationPauseSaveFailures == 0 && vm.TranslationPauseSaveCount >= 1,
            $"task={(pauseTask is null ? "null" : pauseTask.Status.ToString())} saves={vm.TranslationPauseSaveCount} fails={vm.TranslationPauseSaveFailures}");
        Check("暂停→立即停止：终态空闲、已停止文案、已译部分磁盘与内存一致", vm.TranslationTaskStateText == "空闲" && vm.StatusText.Contains("已停止翻译") && disk is not null && disk.DoneCount == vm.Project!.DoneCount && !vm.Busy,
            $"state={vm.TranslationTaskStateText} Status={vm.StatusText} disk={disk?.DoneCount} mem={vm.Project.DoneCount}");
        _server.DelayMs = 0;
    }
}
