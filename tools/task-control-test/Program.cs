// H5 自包含隔离回归：真实 MainViewModel + 本地假 OpenAI-compatible 服务（仅 127.0.0.1，无外网/真实 Key）
// 覆盖：预估只读/无单价未知/单价与历史均值计算；单项目翻译暂停→落盘→继续；队列暂停→继续；
//       暂停中停止快速退出；暂停∩预算（恢复拒绝、在途熔断）；暂停∩回退链；暂停保存不重复计费。
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Threading;
using GTBox.App;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace TaskControlHarness;

internal sealed class UiService : IUiService
{
    public readonly List<string> Confirms = new();
    public readonly List<string> Infos = new();
    public readonly List<string> Errors = new();
    public string? PickFile(string filter, string title) => null;
    public string? PickFolder(string title) => null;
    public string? SaveFile(string filter, string defaultName, string title) => null;
    public bool Confirm(string message, string title = "确认") { lock (Confirms) Confirms.Add($"[{title}] {message}"); return true; }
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
    public int Requests, Completed, FailResponses, Aborted, Active, MaxActive;
    public readonly List<string[]> Batches = new();

    public FakeOpenAiServer(int port) { Port = port; _listener.Prefixes.Add($"http://127.0.0.1:{port}/"); }
    public void Start() { _listener.Start(); _ = AcceptLoop(); }
    public void Stop() { try { _shutdown.Cancel(); _listener.Stop(); _listener.Close(); } catch { } }
    public List<string[]> Snapshot() { lock (_sync) return Batches.Select(b => b.ToArray()).ToList(); }
    public void Reset()
    {
        lock (_sync)
        {
            Interlocked.Exchange(ref _seq, 0);
            Interlocked.Exchange(ref Requests, 0);
            Interlocked.Exchange(ref Completed, 0);
            Interlocked.Exchange(ref FailResponses, 0);
            Interlocked.Exchange(ref Aborted, 0);
            Interlocked.Exchange(ref Active, 0);
            Interlocked.Exchange(ref MaxActive, 0);
            Batches.Clear();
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
                if (i >= 0)
                {
                    var start = i + marker.Length;
                    var end = userText.LastIndexOf(']');
                    var arr = JsonNode.Parse(userText[start..(end + 1)]) as JsonArray;
                    texts = arr?.Select(n => n?.GetValue<string>() ?? "").ToList();
                }
            }
        }
        catch { }
        var active = Interlocked.Increment(ref Active);
        lock (_sync)
        {
            if (active > MaxActive) MaxActive = active;
            if (texts is not null) Batches.Add(texts.ToArray());
        }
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
                resp.ContentType = "application/json"; resp.ContentLength64 = e.Length;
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
            await resp.OutputStream.WriteAsync(bytes);
            resp.Close();
            Interlocked.Increment(ref Completed);
        }
        catch
        {
            Interlocked.Increment(ref Aborted);
            try { resp.Abort(); } catch { }
        }
        finally { Interlocked.Decrement(ref Active); }
    }
}

internal static class Program
{
    private static string _work = "", _data = "", _gameDir = "", _evidence = "";
    private const string GameId = "h5-fixture";
    private const int TotalSegments = 16;
    private const int Map1Segments = 12;
    private static readonly List<string> _out = new();
    private static int _pass, _fail;
    private static FakeOpenAiServer _server = null!;
    private static readonly JsonSerializerOptions JOpts = new() { WriteIndented = false, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        _work = Environment.GetEnvironmentVariable("H5_WORK") ?? Path.Combine(Environment.CurrentDirectory, "work");
        _data = Path.Combine(_work, "data");
        _gameDir = Path.Combine(_work, "game");
        _evidence = Path.Combine(_work, "evidence");
        // 只清理本 harness 自己的 work 目录下的 data/game/evidence
        foreach (var d in new[] { _data, _gameDir, _evidence }) { try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch { } Directory.CreateDirectory(d); }
        Environment.SetEnvironmentVariable("GTBOX_DATA_DIR", _data);
        AppPaths.Initialize();
        Directory.CreateDirectory(Path.Combine(_gameDir, "www", "data"));
        File.WriteAllText(Path.Combine(_gameDir, "Game.exe"), "");
        File.WriteAllText(Path.Combine(_gameDir, "www", "data", "MapInfos.json"),
            "[{\"id\":1,\"name\":\"测试地图一\",\"expanded\":false,\"order\":1,\"parentId\":0},{\"id\":2,\"name\":\"测试地图二\",\"expanded\":false,\"order\":2,\"parentId\":0}]");
        File.WriteAllText(Path.Combine(_gameDir, "www", "data", "Map001.json"), "{\"events\":[]}");
        File.WriteAllText(Path.Combine(_gameDir, "www", "data", "Map002.json"), "{\"events\":[]}");
        var port = FreePort();
        _server = new FakeOpenAiServer(port);
        _server.Start();
        Out($"== H5 任务暂停/继续 + 开跑前预估 harness  {DateTime.Now:yyyy-MM-dd HH:mm:ss} ==");
        Out($"Work={_work}; DataDir={AppPaths.DataDir}; FakeOpenAI=http://127.0.0.1:{port}/v1（仅本机）");
        var dispatcher = Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        var exit = 0;
        dispatcher.InvokeAsync(async () =>
        {
            try { exit = await RunAsync(args); }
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

    private static void Out(string s) { Console.WriteLine(s); lock (_out) { _out.Add(s); try { File.AppendAllText(Path.Combine(_evidence, "run.log"), s + "\n", new UTF8Encoding(false)); } catch { } } }
    private static void Check(string name, bool ok, string detail = "")
    {
        if (ok) { _pass++; Out($"[PASS] {name}" + (detail.Length > 0 ? " | " + detail : "")); }
        else { _fail++; Out($"[FAIL] {name}" + (detail.Length > 0 ? " | " + detail : "")); }
    }
    private static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    private static int PendingCount(MainViewModel vm) => vm.Project?.Segments.Count(s => !s.HasTranslation && !s.Excluded) ?? -1;
    private static string Snapshot(TranslationProject p) => JsonSerializer.Serialize(p, JOpts);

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
        var sw = Stopwatch.StartNew();
        long quiet = 0;
        while (true)
        {
            if (!vm.Busy) { quiet += 20; if (quiet >= 220) return; } else quiet = 0;
            if (sw.ElapsedMilliseconds > timeoutMs) throw new TimeoutException("等待空闲超时");
            await Task.Delay(20);
        }
    }

    private static List<Segment> MakeSegments()
    {
        var list = new List<Segment>();
        for (int i = 1; i <= TotalSegments; i++)
        {
            list.Add(new Segment
            {
                Id = $"seg-{i:D2}", Kind = "message",
                File = i <= Map1Segments ? "www/data/Map001.json" : "www/data/Map002.json",
                Locator = $"events[{i}].pages[0].list[0].parameters[1]",
                Original = $"テスト台詞その{i:D2}：これは翻訳用の短い文章です。"
            });
        }
        return list;
    }

    private static void WriteFixture(Action<AppSettings>? configure = null)
    {
        // 清理上一个场景的运行时数据（保留 library/settings 由下面重写）
        foreach (var f in new[] { Path.Combine(_data, "projects", GameId + ".project.json"), Path.Combine(_data, "translation-cache.json"), Path.Combine(_data, "queue.json"), Path.Combine(_data, "queue-history.json") })
        { try { if (File.Exists(f)) File.Delete(f); } catch { } }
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

    private static string SnapshotSettings(MainViewModel vm) => JsonSerializer.Serialize(vm.Settings, JOpts);

    private static async Task<int> RunAsync(string[] args)
    {
        await TestEstimateAsync();
        await TestPauseResumeSingleAsync();
        await TestQueuePauseResumeAsync();
        await TestCancelWhilePausedAsync();
        await TestBudgetInterplayAsync();
        await TestFallbackPauseAsync();
        Out("");
        Out($"汇总：通过 {_pass} / {_pass + _fail}，失败 {_fail}");
        return _fail == 0 ? 0 : 1;
    }

    // ───────── 1. 开跑前预估：只读/公式/未知费用/历史均值/预算标注 ─────────
    private static async Task TestEstimateAsync()
    {
        Out("\n=== 1. 开跑前预估（只读、无模型调用、无单价不假算 0 元） ===");
        _server.Reset(); _server.DelayMs = 0;
        var (vm, ui) = await NewVmAsync();
        var projectPath = ProjectStore.PathFor(GameId);
        var beforeSettings = SnapshotSettings(vm);
        var beforeProjectFile = Sha(projectPath);
        var beforeProject = Snapshot(vm.Project!);
        var beforeReq = _server.Requests;
        int chars = vm.Project!.Segments.Sum(s => s.Original.Length);
        var e = await vm.EstimateTranslationAsync("all");
        Check("预估：待译条数/字符", e.PendingSegments == TotalSegments && e.PendingChars == chars, $"pending={e.PendingSegments} chars={e.PendingChars}");
        Check("预估：计划请求数=真实分块 8（16条/批2）", e.PlannedRequests == 8, $"planned={e.PlannedRequests}");
        long expP = (long)Math.Ceiling(chars * 1.2 + 8 * 320);
        long expC = (long)Math.Ceiling(chars * 1.25 + 8 * 24);
        Check("预估：无历史 usage 用保守默认 tokens", e.TokenBasis == "default" && e.EstimatedPromptTokens == expP && e.EstimatedCompletionTokens == expC && e.EstimatedTotalTokens == expP + expC,
            $"prompt={e.EstimatedPromptTokens}(exp {expP}) completion={e.EstimatedCompletionTokens}(exp {expC})");
        Check("预估：单价为0时费用未知、不显示 0 元", !e.HasPrice && e.EstimatedCost is null && e.SummaryText.Contains("费用未知") && !e.SummaryText.Contains("估算费用"), e.SummaryText);
        Check("预估：VM 文本/结构化结果一致且含不确定性声明", vm.TranslationEstimateText == e.SummaryText && vm.LastTranslationEstimate is not null && vm.TranslationEstimateDetailText.Contains("不调用模型") && vm.TranslationEstimateDetailText.Contains("非报价"), vm.TranslationEstimateText);
        Check("预估：不调用模型（服务请求数不变）", _server.Requests == beforeReq, $"requests={_server.Requests}");
        Check("预估：不改设置/项目文件/内存项目", SnapshotSettings(vm) == beforeSettings && Sha(projectPath) == beforeProjectFile && Snapshot(vm.Project!) == beforeProject, "settings+project 快照一致");
        Out($"预估(无单价)：{e.SummaryText}");

        var ps = vm.Settings.GetProvider("openai");
        ps.PromptPricePerMillion = 2.0; ps.CompletionPricePerMillion = 8.0;
        var e2 = await vm.EstimateTranslationAsync("all");
        double expCost = (expP * 2 + expC * 8) / 1_000_000.0;
        Check("预估：按当前主引擎单价计算费用", e2.HasPrice && e2.EstimatedCost is not null && Math.Abs(e2.EstimatedCost.Value - expCost) < 1e-9 && e2.SummaryText.Contains("估算费用"),
            $"cost={e2.EstimatedCost} exp={expCost:0.########} | {e2.SummaryText}");
        Out($"预估(有单价)：{e2.SummaryText}");

        vm.Settings.UsageRequestsTotal = 10; vm.Settings.UsagePromptTokensTotal = 2000; vm.Settings.UsageCompletionTokensTotal = 1000;
        var e3 = await vm.EstimateTranslationAsync("all");
        double expCost3 = (8 * 200 * 2 + 8 * 100 * 8) / 1_000_000.0;
        Check("预估：有历史 usage 用均值（200/100 tokens每请求）", e3.TokenBasis == "history" && e3.EstimatedPromptTokens == 1600 && e3.EstimatedCompletionTokens == 800 && Math.Abs((e3.EstimatedCost ?? -1) - expCost3) < 1e-9,
            $"prompt={e3.EstimatedPromptTokens} completion={e3.EstimatedCompletionTokens} cost={e3.EstimatedCost}");
        Check("预估：读取历史不改账本", vm.Settings.UsagePromptTokensTotal == 2000 && vm.Settings.UsageCompletionTokensTotal == 1000 && vm.Settings.UsageRequestsTotal == 10, "账本不变");
        vm.Settings.UsageBudgetTokens = 2000; // 累计 3000 已超
        var e4 = await vm.EstimateTranslationAsync("all");
        Check("预估：预算已达有明确标注", e4.BudgetReached && e4.BudgetState == "reached" && e4.SummaryText.Contains("已达 token 预算上限") && e4.DetailText.Contains("会被阻止"), e4.BudgetText);
        vm.Settings.UsageBudgetTokens = 0; vm.Settings.UsagePromptTokensTotal = 0; vm.Settings.UsageCompletionTokensTotal = 0; vm.Settings.UsageRequestsTotal = 0;
        var e5 = await vm.EstimateTranslationAsync("wholePack");
        Check("预估：整包 scope=file 按文件分块（2 文件→2 请求）", e5.PlannedRequests == 2 && e5.ScopeLabel.Contains("整包"), $"planned={e5.PlannedRequests} label={e5.ScopeLabel}");
        var bare = new AppSettings { ProviderId = "missing-provider", BatchOverride = 2, Concurrency = 2, ContextScope = "off" };
        var bareEst = TranslationEstimator.Estimate(vm.Project!, bare, null, "off");
        Check("预估：主引擎缺失时不新增 Providers（零副作用）", bare.Providers.Count == 0 && bareEst.ProviderName.Length > 0 && !bareEst.HasPrice, $"providers={bare.Providers.Count}");
        Check("预估命令存在且可用", vm.EstimateTranslationCommand.CanExecute(null), $"CanExecute={vm.EstimateTranslationCommand.CanExecute(null)}");
    }

    // ───────── 2. 单项目翻译：暂停→落盘→继续→再暂停→继续完成；不重复请求/不重复计费 ─────────
    private static async Task TestPauseResumeSingleAsync()
    {
        Out("\n=== 2. 单项目翻译 暂停→落盘→继续（两次暂停） ===");
        _server.Reset(); _server.DelayMs = 400;
        var (vm, ui) = await NewVmAsync(s =>
        {
            s.Concurrency = 2; s.BatchOverride = 2;
            var o = s.GetProvider("openai"); o.PromptPricePerMillion = 2; o.CompletionPricePerMillion = 8;
        });
        var est = await vm.EstimateTranslationAsync("all");
        Check("开跑前预估：计划请求 8", est.PlannedRequests == 8, est.SummaryText);
        vm.TranslateCommand.Execute(null);
        await WaitUntil(() => _server.Requests >= 2 && vm.CanPauseTranslation, 5000, "两个在途请求");
        int reqAtPause = _server.Requests;
        int doneAtPause = vm.Project!.DoneCount;
        vm.TogglePauseTranslationCommand.Execute(null);
        Check("暂停：立即进入暂停态（暂停/继续/命令可用性）", vm.IsTranslationPaused && vm.TranslationPaused && vm.CanResumeTranslation && !vm.CanPauseTranslation && vm.TogglePauseTranslationCommand.CanExecute(null),
            $"state={vm.TranslationTaskStateText}");
        Out($"[暂停1] requests={reqAtPause} active={_server.Active} done={doneAtPause} state={vm.TranslationTaskStateText}");
        await WaitUntil(() => vm.TranslationPauseSaveCount >= 1, 5000, "暂停落盘");
        await WaitUntil(() => _server.Active == 0, 3000, "在途收尾");
        string pausedState = vm.TranslationTaskStateText;
        Check("暂停：在途请求自然收尾并落盘", pausedState.Contains("已暂停") && pausedState.Contains("已保存") && vm.TranslationPauseSaveFailures == 0, pausedState);
        Check("暂停：在途请求全部完成而非被取消", _server.Aborted == 0 && _server.Completed == reqAtPause, $"completed={_server.Completed} aborted={_server.Aborted} requests={_server.Requests}");
        int reqDrained = _server.Requests;
        int doneDrained = vm.Project.DoneCount;
        await Task.Delay(850);
        Check("暂停：等待期间不再增长请求/已译条数", _server.Requests == reqDrained && vm.Project.DoneCount == doneDrained && _server.Active == 0, $"requests={_server.Requests} done={vm.Project.DoneCount}");
        var disk = ProjectStore.Load(GameId);
        Check("暂停：已译部分真实落盘且与内存一致（部分而非全部）", disk is not null && disk.DoneCount == doneDrained && doneDrained > 0 && doneDrained < TotalSegments, $"disk={disk?.DoneCount} mem={doneDrained}");
        Check("暂停：暂停保存不提前入账 usage（本轮尚未结束）", vm.Settings.UsagePromptTokensTotal == 0 && vm.Settings.UsageCompletionTokensTotal == 0 && vm.Settings.UsageRequestsTotal == 0,
            $"ledger={vm.Settings.UsagePromptTokensTotal}/{vm.Settings.UsageCompletionTokensTotal}/{vm.Settings.UsageRequestsTotal}");

        vm.TogglePauseTranslationCommand.Execute(null);
        Check("继续：立即恢复运行态", !vm.IsTranslationPaused && vm.CanPauseTranslation && !vm.CanResumeTranslation, $"state={vm.TranslationTaskStateText}");
        await WaitUntil(() => _server.Requests >= 6 && vm.CanPauseTranslation, 6000, "第二次暂停时机");
        vm.TogglePauseTranslationCommand.Execute(null);
        await WaitUntil(() => vm.TranslationPauseSaveCount >= 2 && _server.Active == 0, 5000, "第二次暂停落盘");
        int reqDrained2 = _server.Requests;
        await Task.Delay(750);
        Check("暂停(第二次)：落盘后请求不增长", vm.TranslationTaskStateText.Contains("已暂停") && _server.Requests == reqDrained2, $"requests={_server.Requests} state={vm.TranslationTaskStateText}");
        vm.TogglePauseTranslationCommand.Execute(null);
        await WaitUntil(() => !vm.TranslateCommand.IsRunning && !vm.Busy, 12000, "翻译完成");
        Out($"[完成] Status={vm.StatusText}");
        Check("继续：从剩余条目接着翻并完成 16/16", _server.Requests == 8 && _server.Completed == 8 && _server.Aborted == 0 && vm.Project.DoneCount == TotalSegments
            && vm.Project.Segments.All(s => s.HasTranslation && s.Translated == "【译】" + s.Original), $"requests={_server.Requests} done={vm.Project.DoneCount}");
        var batches = _server.Snapshot();
        var flat = batches.SelectMany(b => b).ToList();
        Check("不重译：8 个请求×2 条=16 条，每条原文只出现一次", batches.Count == 8 && batches.All(b => b.Length == 2) && flat.Count == TotalSegments && flat.Distinct().Count() == TotalSegments
            && flat.OrderBy(x => x).SequenceEqual(vm.Project.Segments.Select(s => s.Original).OrderBy(x => x)), $"batches={batches.Count} flat={flat.Count} distinct={flat.Distinct().Count()}");
        Check("不重复计费：两次暂停保存+最终入账后 usage 恰好一次", vm.Settings.UsagePromptTokensTotal == 960 && vm.Settings.UsageCompletionTokensTotal == 480 && vm.Settings.UsageRequestsTotal == 8,
            $"prompt={vm.Settings.UsagePromptTokensTotal} completion={vm.Settings.UsageCompletionTokensTotal} requests={vm.Settings.UsageRequestsTotal} pauseSaves={vm.TranslationPauseSaveCount}");
        Check("完成后：状态清晰（空闲/不可暂停/不可继续）", !vm.IsTranslationPaused && !vm.CanPauseTranslation && !vm.CanResumeTranslation && vm.TranslationTaskStateText == "空闲" && !vm.Busy,
            $"state={vm.TranslationTaskStateText}");
        var diskFinal = ProjectStore.Load(GameId);
        Check("完成后：磁盘全部 16 条已译", diskFinal?.DoneCount == TotalSegments, $"disk={diskFinal?.DoneCount}");
        var estAfter = await vm.EstimateTranslationAsync("all");
        Check("完成后：再预估待译 0 / 请求 0", estAfter.PendingSegments == 0 && estAfter.PlannedRequests == 0, estAfter.SummaryText);
    }

    // ───────── 3. 队列模式：暂停→落盘→继续，两个地图项均完成 ─────────
    private static async Task TestQueuePauseResumeAsync()
    {
        Out("\n=== 3. 队列模式 暂停→落盘→继续 ===");
        _server.Reset(); _server.DelayMs = 350;
        var (vm, ui) = await NewVmAsync(s => { s.Concurrency = 2; s.BatchOverride = 2; });
        vm.TranslationQueue.Add(new QueueItem { GameId = GameId, GameName = "H5 Fixture", Label = "地图一暂停项", Mode = "translate", MapIds = new List<int> { 1 }, Status = "待处理" });
        vm.TranslationQueue.Add(new QueueItem { GameId = GameId, GameName = "H5 Fixture", Label = "地图二续跑项", Mode = "translate", MapIds = new List<int> { 2 }, Status = "待处理" });
        Check("队列：StartQueueCommand 可用", vm.StartQueueCommand.CanExecute(null), $"queue={vm.TranslationQueue.Count}");
        vm.StartQueueCommand.Execute(null);
        await WaitUntil(() => _server.Requests >= 2 && vm.CanPauseTranslation, 5000, "队列在途请求");
        vm.TogglePauseTranslationCommand.Execute(null);
        await WaitUntil(() => vm.TranslationPauseSaveCount >= 1 && _server.Active == 0, 6000, "队列暂停落盘");
        int reqQ = _server.Requests; int doneQ = vm.Project!.DoneCount;
        string stateQ = vm.TranslationTaskStateText;
        await Task.Delay(850);
        Check("队列暂停：请求不增长/已译部分保存/状态含队列", _server.Requests == reqQ && vm.Project.DoneCount == doneQ && doneQ > 0 && doneQ < TotalSegments && stateQ.Contains("队列") && stateQ.Contains("已暂停"),
            $"req={reqQ} done={doneQ} state={stateQ}");
        var diskQ = ProjectStore.Load(GameId);
        Check("队列暂停：已译部分落盘与内存一致", diskQ?.DoneCount == doneQ, $"disk={diskQ?.DoneCount} mem={doneQ}");
        vm.TogglePauseTranslationCommand.Execute(null);
        await WaitUntil(() => !vm.StartQueueCommand.IsRunning && !vm.Busy, 15000, "队列完成");
        Out($"[队列完成] Status={vm.StatusText} Items={string.Join(" | ", vm.TranslationQueue.Select(q => q.Label + ":" + q.Status))}");
        var batches = _server.Snapshot(); var flat = batches.SelectMany(b => b).ToList();
        Check("队列继续：两地图全部完成且总请求=8、无重复", vm.TranslationQueue.All(q => q.Status.StartsWith("完成")) && vm.Project.DoneCount == TotalSegments && _server.Requests == 8 && batches.Count == 8 && flat.Distinct().Count() == TotalSegments,
            $"items={string.Join(",", vm.TranslationQueue.Select(q => q.Status))} requests={_server.Requests} done={vm.Project.DoneCount}");
        Check("队列：usage 恰好入账一次", vm.Settings.UsagePromptTokensTotal == 960 && vm.Settings.UsageCompletionTokensTotal == 480 && vm.Settings.UsageRequestsTotal == 8,
            $"prompt={vm.Settings.UsagePromptTokensTotal} completion={vm.Settings.UsageCompletionTokensTotal} requests={vm.Settings.UsageRequestsTotal}");
        Check("队列结束：空闲/状态清晰", !vm.Busy && vm.TranslationTaskStateText == "空闲" && !vm.IsTranslationPaused && !vm.CanPauseTranslation && !vm.CanResumeTranslation, $"state={vm.TranslationTaskStateText}");
    }

    // ───────── 4. 暂停态下停止仍立即退出；在途取消也 prompt ─────────
    private static async Task TestCancelWhilePausedAsync()
    {
        Out("\n=== 4. 取消/停止仍立即生效（暂停态停止 + 在途停止） ===");
        _server.Reset(); _server.DelayMs = 600;
        var (vm, ui) = await NewVmAsync(s => { s.Concurrency = 2; s.BatchOverride = 2; });
        vm.TranslateCommand.Execute(null);
        await WaitUntil(() => _server.Requests >= 2 && vm.CanPauseTranslation, 5000, "在途");
        vm.TogglePauseTranslationCommand.Execute(null);
        await WaitUntil(() => vm.TranslationPauseSaveCount >= 1 && _server.Active == 0, 5000, "暂停落盘");
        int reqStop = _server.Requests; int doneStop = vm.Project!.DoneCount;
        var sw = Stopwatch.StartNew();
        vm.StopCommand.Execute(null);
        await WaitUntil(() => !vm.TranslateCommand.IsRunning && !vm.Busy, 3000, "暂停态停止退出");
        sw.Stop();
        Check("暂停中停止：立即退出（<1500ms）", sw.ElapsedMilliseconds < 1500, $"{sw.ElapsedMilliseconds}ms Status={vm.StatusText}");
        Check("暂停中停止：状态为已停止而非暂停/完成", vm.StatusText.Contains("已停止翻译") && !vm.IsTranslationPaused && vm.TranslationTaskStateText == "空闲" && !vm.CanPauseTranslation && !vm.CanResumeTranslation, $"Status={vm.StatusText} state={vm.TranslationTaskStateText}");
        await Task.Delay(500);
        Check("暂停中停止：不再发起新请求", _server.Requests == reqStop, $"requests={_server.Requests}");
        var disk = ProjectStore.Load(GameId);
        Check("暂停中停止：已译部分保留并落盘", disk?.DoneCount == doneStop && doneStop > 0 && doneStop < TotalSegments && vm.Project.DoneCount == doneStop, $"disk={disk?.DoneCount} mem={doneStop}");
        Check("暂停中停止：usage 只按实际 2 个响应入账一次", vm.Settings.UsagePromptTokensTotal == 240 && vm.Settings.UsageCompletionTokensTotal == 120 && vm.Settings.UsageRequestsTotal == 2,
            $"ledger={vm.Settings.UsagePromptTokensTotal}/{vm.Settings.UsageCompletionTokensTotal}/{vm.Settings.UsageRequestsTotal}");

        // 在途停止（不暂停）：2.2s 慢响应不等，prompt 退出
        _server.Reset(); _server.DelayMs = 2200;
        var (vm2, ui2) = await NewVmAsync(s => { s.Concurrency = 1; s.BatchOverride = 2; });
        vm2.TranslateCommand.Execute(null);
        await WaitUntil(() => _server.Active >= 1 && vm2.CanPauseTranslation, 5000, "在途慢请求");
        var sw2 = Stopwatch.StartNew();
        vm2.StopCommand.Execute(null);
        await WaitUntil(() => !vm2.TranslateCommand.IsRunning && !vm2.Busy, 3000, "在途停止退出");
        sw2.Stop();
        Check("在途取消：不等待 2.2s 慢响应，prompt 退出（<1500ms）", sw2.ElapsedMilliseconds < 1500 && vm2.StatusText.Contains("已停止翻译"), $"{sw2.ElapsedMilliseconds}ms Status={vm2.StatusText}");
        Check("在途取消：终态空闲且无残留暂停态", vm2.TranslationTaskStateText == "空闲" && !vm2.IsTranslationPaused, $"state={vm2.TranslationTaskStateText}");
        await WaitUntil(() => _server.Active == 0, 5000, "上轮服务端处理收尾");
    }

    // ───────── 5. 暂停 ∩ 预算：恢复前拒绝；暂停中在途响应触发预算熔断 ─────────
    private static async Task TestBudgetInterplayAsync()
    {
        Out("\n=== 5. 暂停 ∩ 预算（H4 兼容） ===");
        _server.Reset(); _server.DelayMs = 300;
        var (vm, ui) = await NewVmAsync(s => { s.Concurrency = 2; s.BatchOverride = 2; });
        vm.TranslateCommand.Execute(null);
        await WaitUntil(() => _server.Requests >= 2 && vm.CanPauseTranslation, 5000, "在途");
        vm.TogglePauseTranslationCommand.Execute(null);
        await WaitUntil(() => vm.TranslationPauseSaveCount >= 1 && _server.Active == 0, 5000, "暂停落盘");
        int reqBlocked = _server.Requests;
        vm.Settings.UsageBudgetTokens = 1; // 本轮在途 2 请求已产生 360 tokens（run tokens 尚未并入账本）
        vm.TogglePauseTranslationCommand.Execute(null);
        Check("预算已达：拒绝继续并保持暂停", vm.IsTranslationPaused && vm.CanResumeTranslation && vm.StatusText.Contains("无法继续") && vm.TranslationTaskStateText.Contains("预算上限"), $"state={vm.TranslationTaskStateText} status={vm.StatusText}");
        bool infoHasBudget; lock (ui.Infos) infoHasBudget = ui.Infos.Any(x => x.Contains("预算上限") && x.Contains("保持暂停"));
        Check("预算已达：向用户提示原因（保持暂停/不发新批）", infoHasBudget, infoHasBudget ? "Ui.Info 含说明" : "缺少说明");
        await Task.Delay(700);
        Check("预算已达：拒绝继续后没有新请求", _server.Requests == reqBlocked && vm.Project!.DoneCount == 4, $"requests={_server.Requests} done={vm.Project.DoneCount}");
        vm.Settings.UsageBudgetTokens = 0;
        vm.TogglePauseTranslationCommand.Execute(null);
        await WaitUntil(() => !vm.TranslateCommand.IsRunning && !vm.Busy, 12000, "提高预算后恢复完成");
        Check("预算解除后继续：完成且使用量正确", vm.Project.DoneCount == TotalSegments && _server.Requests == 8 && vm.Settings.UsagePromptTokensTotal == 960 && vm.Settings.UsageCompletionTokensTotal == 480 && vm.TranslationTaskStateText == "空闲",
            $"done={vm.Project.DoneCount} requests={_server.Requests} ledger={vm.Settings.UsagePromptTokensTotal}/{vm.Settings.UsageCompletionTokensTotal}");

        // 在途响应把预算吃满：暂停中也要被服务层熔断，而不是卡在暂停门
        _server.Reset(); _server.DelayMs = 300;
        var (vm2, ui2) = await NewVmAsync(s => { s.Concurrency = 1; s.BatchOverride = 2; s.UsageBudgetTokens = 180; });
        vm2.TranslateCommand.Execute(null);
        await WaitUntil(() => _server.Requests >= 1 && _server.Active >= 1 && vm2.CanPauseTranslation, 5000, "单在途批");
        vm2.TogglePauseTranslationCommand.Execute(null);
        await WaitUntil(() => !vm2.TranslateCommand.IsRunning && !vm2.Busy, 6000, "预算熔断退出");
        Out($"[预算熔断] requests={_server.Requests} done={vm2.Project?.DoneCount} Status={vm2.StatusText}");
        Check("暂停中在途响应触发预算：服务层熔断停止而非卡在暂停", vm2.StatusText.Contains("预算上限") && vm2.StatusText.Contains("已停止翻译") && vm2.TranslationTaskStateText == "空闲" && !vm2.IsTranslationPaused, $"Status={vm2.StatusText}");
        Check("预算熔断：不再发后续请求/已译批保存", _server.Requests == 1 && _server.Completed == 1 && vm2.Project!.DoneCount == 2 && ProjectStore.Load(GameId)?.DoneCount == 2, $"requests={_server.Requests} done={vm2.Project.DoneCount} disk={ProjectStore.Load(GameId)?.DoneCount}");
        Check("预算熔断：usage 入账一次", vm2.Settings.UsagePromptTokensTotal == 120 && vm2.Settings.UsageCompletionTokensTotal == 60 && vm2.Settings.UsageRequestsTotal == 1,
            $"ledger={vm2.Settings.UsagePromptTokensTotal}/{vm2.Settings.UsageCompletionTokensTotal}/{vm2.Settings.UsageRequestsTotal}");
    }

    // ───────── 6. 暂停 ∩ 回退链：在途批失败后由备用引擎收尾；暂停期间不再发主引擎请求 ─────────
    private static async Task TestFallbackPauseAsync()
    {
        Out("\n=== 6. 暂停 ∩ 回退链（H4 兼容） ===");
        _server.Reset(); _server.DelayMs = 200; _server.FailStatus = 500;
        var (vm, ui) = await NewVmAsync(s => { s.Concurrency = 2; s.BatchOverride = 2; s.FallbackProviderIds = new List<string> { "echo" }; s.FallbackAllowPaidProviders = false; });
        vm.TranslateCommand.Execute(null);
        await WaitUntil(() => _server.Requests >= 2 && vm.CanPauseTranslation, 5000, "主引擎 2 个在途");
        vm.TogglePauseTranslationCommand.Execute(null);
        await WaitUntil(() => vm.TranslationPauseSaveCount >= 1, 6000, "回退链暂停落盘");
        int reqF = _server.Requests; int doneF = vm.Project!.DoneCount;
        await Task.Delay(700);
        Check("回退链+暂停：在途批失败后由备用引擎完成并落盘，暂停期间不再发主引擎请求", _server.Requests == reqF && _server.Requests == 2 && doneF > 0 && doneF < TotalSegments && vm.TranslationTaskStateText.Contains("已暂停"),
            $"requests={_server.Requests} failed={_server.FailResponses} done={doneF} state={vm.TranslationTaskStateText}");
        // 主引擎全部失败不产生 usage；用历史累计账本模拟“暂停期间已达预算”
        vm.Settings.UsagePromptTokensTotal = 10;
        vm.Settings.UsageBudgetTokens = 10;
        vm.TogglePauseTranslationCommand.Execute(null);
        await Task.Delay(500);
        Check("回退链+暂停：预算已达时拒绝继续、不触发回退请求", vm.IsTranslationPaused && _server.Requests == reqF, $"requests={_server.Requests} state={vm.TranslationTaskStateText}");
        vm.Settings.UsagePromptTokensTotal = 0;
        vm.Settings.UsageBudgetTokens = 0;
        vm.TogglePauseTranslationCommand.Execute(null);
        await WaitUntil(() => !vm.TranslateCommand.IsRunning && !vm.Busy, 15000, "回退链恢复完成");
        var batches = _server.Snapshot(); var flat = batches.SelectMany(b => b).ToList();
        Check("回退链+继续：全部由备用引擎补齐、总主引擎请求=8、无重复", vm.Project.DoneCount == TotalSegments && vm.Project.Segments.All(s => s.Translated == "【译】" + s.Original)
            && _server.Requests == 8 && _server.FailResponses == 8 && flat.Distinct().Count() == TotalSegments && !vm.Busy,
            $"requests={_server.Requests} fail={_server.FailResponses} done={vm.Project.DoneCount} status={vm.StatusText}");
        Check("回退链：失败主引擎无 usage 虚增", vm.Settings.UsageRequestsTotal == 0 && vm.Settings.UsagePromptTokensTotal == 0, $"ledger={vm.Settings.UsagePromptTokensTotal}/{vm.Settings.UsageCompletionTokensTotal}/{vm.Settings.UsageRequestsTotal}");
    }
}
