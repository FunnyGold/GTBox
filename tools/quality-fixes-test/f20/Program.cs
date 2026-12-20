// F-20 队列暂停状态修复自包含隔离 harness：真实 MainViewModel + WPF Dispatcher（单 UI 线程）
// + 本机 127.0.0.1 假 OpenAI；仅访问 tools\quality-fixes-test\f20\work。覆盖：
//   A. 队列回写项：回写步骤（预览确认/备份/写文件）内暂停 → 不虚报已暂停、不提前 Drained；步骤结束才暂停并落盘；Resume 继续剩余项。
//   B. 翻译项完成后的自动回写：翻译批次收尾后暂停 → 自动回写前检查点停住，不写游戏文件；Resume 后才自动回写。
//   C. 读取另一游戏项目（慢加载）期间暂停 → 等加载结束才真正暂停；不进入回写；Resume 后继续并写回。
//   D. 无暂停回归：队列回写直接完成，文件写回、无暂停保存、无错误、耗时正常。
//   E. 回写完成并暂停后 Stop：不打断正在完成的写盘；停止不挂、剩余项取消；之后可重新启动。
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Threading;
using GTBox.App;
using GTBox.Core;
using GTBox.Core.Assets;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace F20QueuePauseHarness;

internal sealed class UiService : IUiService
{
    public MainViewModel? Vm;
    public Action<MainViewModel>? OnConfirmPatch;
    public int ConfirmPatchCalls;
    public readonly List<string> ConfirmPatchScopes = new();
    public readonly List<string> Infos = new(), Errors = new(), Confirms = new();
    public string? PickFile(string filter, string title) => null;
    public string? PickFolder(string title) => null;
    public string? SaveFile(string filter, string defaultName, string title) => null;
    public bool Confirm(string message, string title = "确认") { lock (Confirms) Confirms.Add(message); return true; }
    public bool ConfirmPatch(string scope, PatchResult preview, IReadOnlyList<string> skipped)
    {
        ConfirmPatchCalls++;
        lock (ConfirmPatchScopes) ConfirmPatchScopes.Add(scope);
        var vm = Vm;
        if (vm is not null) OnConfirmPatch?.Invoke(vm);
        return true;
    }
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
    private const string G1 = "f20-game1", G2 = "f20-game2";
    private const string Title1 = "F20 Fixture 1", Title2 = "F20 Fixture 2";
    private static string _work = "";
    private static int _pass, _fail;
    private static readonly List<string> _out = new();
    private static FakeOpenAiServer _server = null!;
    private static readonly JsonSerializerOptions JOpts = new() { WriteIndented = false, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly JsonSerializerOptions JIndented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [STAThread]
    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        _work = Environment.GetEnvironmentVariable("F20_WORK") ?? Path.Combine(Environment.CurrentDirectory, "work");
        try { if (Directory.Exists(_work)) Directory.Delete(_work, true); } catch { }
        Directory.CreateDirectory(_work);
        var data = Path.Combine(_work, "data");
        Directory.CreateDirectory(data);
        Environment.SetEnvironmentVariable("GTBOX_DATA_DIR", data);
        AppPaths.Initialize();
        _server = new FakeOpenAiServer(FreePort()); _server.Start();
        Out($"== F-20 队列暂停修复隔离 harness {DateTime.Now:yyyy-MM-dd HH:mm:ss} ==");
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
    private static async Task WaitUntil(Func<bool> cond, int timeoutMs, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!cond())
        {
            if (sw.ElapsedMilliseconds > timeoutMs) throw new TimeoutException("等待超时：" + what + $" ({timeoutMs}ms)");
            await Task.Delay(15);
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

    private static string[] MapTexts(int map) => map switch
    {
        1 => new[] { "こんにちは、世界。これはテストの台詞です。", "二番目の台詞です。" },
        2 => new[] { "二枚目の地図の台詞、その一。", "二枚目の地図の台詞、その二。" },
        _ => new[] { "三枚目の台詞A。", "三枚目の台詞B。", "三枚目の台詞C。" }
    };

    private static void WriteMap(string path, string[] texts)
    {
        var list = new JsonArray();
        foreach (var t in texts)
            list.Add(new JsonObject { ["code"] = 401, ["indent"] = 0, ["parameters"] = new JsonArray(t) });
        list.Add(new JsonObject { ["code"] = 0, ["indent"] = 0, ["parameters"] = new JsonArray() });
        var root = new JsonObject
        {
            ["events"] = new JsonArray(new JsonObject
            {
                ["id"] = 1, ["name"] = "EV001", ["note"] = "",
                ["pages"] = new JsonArray(new JsonObject { ["list"] = list })
            })
        };
        File.WriteAllText(path, root.ToJsonString(JOpts), new UTF8Encoding(false));
    }

    private sealed record Fixture(string Game1Dir, string Game2Dir, string Map1, string Map2, string Map3, string G2Map1, int G2Segments);

    private static Fixture WriteFixture(bool[] g1TranslatedMaps, bool autoApply, int g2Pad = 0)
    {
        var data = Path.Combine(_work, "data");
        try { if (Directory.Exists(data)) Directory.Delete(data, true); } catch { }
        Directory.CreateDirectory(data);
        var g1Dir = Path.Combine(_work, "game1"); var g2Dir = Path.Combine(_work, "game2");
        foreach (var d in new[] { g1Dir, g2Dir })
        {
            try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch { }
            Directory.CreateDirectory(Path.Combine(d, "www", "data"));
            File.WriteAllText(Path.Combine(d, "Game.exe"), "");
        }
        File.WriteAllText(Path.Combine(g1Dir, "www", "data", "MapInfos.json"),
            "[{\"id\":1,\"name\":\"MapOne\",\"expanded\":false,\"order\":1,\"parentId\":0},{\"id\":2,\"name\":\"MapTwo\",\"expanded\":false,\"order\":2,\"parentId\":0},{\"id\":3,\"name\":\"MapThree\",\"expanded\":false,\"order\":3,\"parentId\":0}]");
        File.WriteAllText(Path.Combine(g2Dir, "www", "data", "MapInfos.json"),
            "[{\"id\":1,\"name\":\"MapOne\",\"expanded\":false,\"order\":1,\"parentId\":0}]");
        var m1 = Path.Combine(g1Dir, "www", "data", "Map001.json");
        var m2 = Path.Combine(g1Dir, "www", "data", "Map002.json");
        var m3 = Path.Combine(g1Dir, "www", "data", "Map003.json");
        WriteMap(m1, MapTexts(1)); WriteMap(m2, MapTexts(2)); WriteMap(m3, MapTexts(3));
        var g2m1 = Path.Combine(g2Dir, "www", "data", "Map001.json");
        WriteMap(g2m1, new[] { "二番目のゲームの台詞、その一。", "二番目のゲームの台詞、その二。" });

        var game1 = new GameEntry { Id = G1, ExePath = Path.Combine(g1Dir, "Game.exe"), RootDir = g1Dir, EngineId = "mv", EngineName = "RPG Maker MV", Title = Title1, AddedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds() };
        var game2 = new GameEntry { Id = G2, ExePath = Path.Combine(g2Dir, "Game.exe"), RootDir = g2Dir, EngineId = "mv", EngineName = "RPG Maker MV", Title = Title2, AddedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds() - 1000 };
        var adapter = EngineRegistry.Get("mv");
        var opts = new ExtractionOptions { IncludeNotes = false, IncludeMenuNames = false, IncludeSystemTerms = false, IncludePluginCommands = false, SkipNonLinguistic = true };
        var p1 = ExtractProject(adapter, game1, "openai", opts);
        var p2 = ExtractProject(adapter, game2, "openai", opts);
        foreach (var s in p1.Segments)
        {
            var n = MapNumber(s.File);
            if (n >= 1 && n <= 3 && g1TranslatedMaps[n - 1]) s.Translated = "【译】" + s.Original;
        }
        foreach (var s in p2.Segments) s.Translated = "【译】" + s.Original;
        for (int i = 0; i < g2Pad; i++)
            p2.Segments.Add(new Segment
            {
                Id = $"pad-{i:D05}", Kind = "message", File = "www/data/Padding.json",
                Locator = $"padding[{i}]", Original = $"ダミー原文の長い文字列{i:D05}です。", Translated = $"填充译文{i:D05}"
            });
        Directory.CreateDirectory(AppPaths.ProjectsDir);
        if (!ProjectStore.Save(p1)) throw new InvalidOperationException("写入 game1 项目失败");
        if (!ProjectStore.Save(p2)) throw new InvalidOperationException("写入 game2 项目失败");
        File.WriteAllText(AppPaths.LibraryFile, JsonSerializer.Serialize(new List<GameEntry> { game1, game2 }, JIndented));

        var settings = AppSettings.CreateDefault();
        settings.ProviderId = "openai";
        settings.SourceLang = "ja"; settings.TargetLang = "zh-CN";
        settings.Concurrency = 1; settings.BatchOverride = 10; settings.TimeoutSeconds = 15;
        settings.RetryCount = 0; settings.ContextScope = "off";
        settings.UseGlossary = false; settings.GlossaryEnforce = false; settings.CacheEnabled = false;
        settings.ProtectControlCodes = true;
        settings.UpdateAutoCheck = false; settings.UpdateFeedUrl = "";
        settings.AutoScanGlossary = false; settings.AutoApplyAfterQueue = autoApply;
        settings.UsagePromptTokensTotal = 0; settings.UsageCompletionTokensTotal = 0; settings.UsageRequestsTotal = 0; settings.UsageBudgetTokens = 0;
        settings.FallbackProviderIds = new List<string>(); settings.FallbackAllowPaidProviders = false;
        var openai = settings.GetProvider("openai");
        openai.Enabled = true; openai.ApiKey = "sk-local-fake-not-a-secret"; openai.BaseUrl = $"http://127.0.0.1:{_server.Port}/v1";
        openai.Model = "fake-local-model"; openai.MaxCharsPerRequest = 4000; openai.RequestsPerSecond = 100; openai.MaxTokens = 1024;
        openai.PromptPricePerMillion = 0; openai.CompletionPricePerMillion = 0;
        SettingsStore.Save(settings);
        return new Fixture(g1Dir, g2Dir, m1, m2, m3, g2m1, p2.Segments.Count);
    }

    private static TranslationProject ExtractProject(IEngineAdapter adapter, GameEntry game, string provider, ExtractionOptions opts)
    {
        var ex = adapter.Extract(game, opts, null, CancellationToken.None);
        if (ex.Segments.Count == 0) throw new InvalidOperationException("提取 fixture 文本失败：" + string.Join(" | ", ex.Warnings));
        return new TranslationProject
        {
            GameId = game.Id, GameTitle = game.Title, EngineId = game.EngineId,
            SourceLang = "ja", TargetLang = "zh-CN", ProviderId = provider,
            CreatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds(), Segments = ex.Segments
        };
    }

    private static int MapNumber(string file)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        return name.StartsWith("Map", StringComparison.OrdinalIgnoreCase) && int.TryParse(name.AsSpan(3), out var n) ? n : 0;
    }

    private static async Task<(MainViewModel Vm, UiService Ui)> NewVmAsync(bool autoApply = false)
    {
        var ui = new UiService();
        var vm = new MainViewModel(ui); ui.Vm = vm;
        var game = vm.Games.FirstOrDefault(g => g.Id == G1) ?? throw new InvalidOperationException("隔离库找不到 game1");
        vm.SelectedGame = game;
        await WaitUntil(() => vm.Project is not null && vm.Project.GameId == G1 && vm.Project.Segments.Count >= 7, 10000, "game1 项目加载");
        await WaitForIdle(vm, 8000);
        return (vm, ui);
    }

    private static void AddApplyItem(MainViewModel vm, string gameId, string gameName, string label, int mapId)
        => vm.TranslationQueue.Add(new QueueItem { GameId = gameId, GameName = gameName, Label = label, Mode = "apply", MapIds = new List<int> { mapId }, Status = "待处理" });

    private static string Read(string path) => File.ReadAllText(path, Encoding.UTF8);

    private static async Task<int> RunAsync()
    {
        await TestA_ApplyPauseAsync();
        await TestB_AutoApplyGateAsync();
        await TestC_LoadProjectPauseAsync();
        await TestD_NoPauseRegressionAsync();
        await TestE_StopWhilePausedAsync();
        Out("");
        Out($"汇总：通过 {_pass} / {_pass + _fail}，失败 {_fail}");
        return _fail == 0 ? 0 : 1;
    }

    // ───────── A. 队列 apply 项：回写步骤内暂停 ─────────
    private static async Task TestA_ApplyPauseAsync()
    {
        Out("\n=== A. 队列回写项：回写步骤内暂停 → 步骤完成才暂停/落盘 → 继续剩余项 ===");
        var fx = WriteFixture(new[] { true, true, true }, autoApply: false);
        var (vm, ui) = await NewVmAsync();
        AddApplyItem(vm, G1, Title1, "地图一", 1);
        AddApplyItem(vm, G1, Title1, "地图二", 2);
        var originalMap1 = Read(fx.Map1); var originalMap2 = Read(fx.Map2);

        string beforePauseText = "", afterPauseText = "", afterPauseStatus = "";
        int saveCountAtPause = -1, activeAtPause = -1;
        Task? saveTaskAtPause = null;
        bool canResumeBefore = true, pausedFlagBefore = false;
        bool map1AtPauseSame = false;
        ui.OnConfirmPatch = v =>
        {
            if (ui.ConfirmPatchCalls != 1) return;
            beforePauseText = v.TranslationTaskStateText;
            canResumeBefore = v.CanResumeTranslation;
            pausedFlagBefore = v.IsTranslationPaused;
            v.PauseTranslation();
            afterPauseText = v.TranslationTaskStateText;
            afterPauseStatus = v.StatusText;
            saveCountAtPause = v.TranslationPauseSaveCount;
            saveTaskAtPause = v.TranslationPauseSaveTask;
            var gate = typeof(MainViewModel).GetField("_taskGate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(v);
            activeAtPause = gate is null ? -1 : (int)(gate.GetType().GetProperty("ActiveBatches")!.GetValue(gate) ?? -1);
            map1AtPauseSame = Read(fx.Map1) == originalMap1;
        };

        var sw = Stopwatch.StartNew();
        vm.StartQueueCommand.Execute(null);
        await WaitUntil(() => afterPauseText.Length > 0, 5000, "队列进入回写步骤并暂停");
        Check("进入回写步骤（ConfirmPatch）前：运行未暂停、可点暂停", !pausedFlagBefore && beforePauseText == "队列进行中" && !canResumeBefore,
            $"before={beforePauseText}; paused={pausedFlagBefore}; canResume={canResumeBefore}");
        Check("回写步骤内暂停：文案为正在完成当前回写，而非已暂停", afterPauseText == "队列正在暂停：正在完成当前回写，完成后暂停…" && !afterPauseText.Contains("已暂停"),
            afterPauseText);
        Check("PauseTranslation 同步 StatusText 也准确（不虚报等待在途请求）", afterPauseStatus == "正在暂停：正在完成当前回写，完成后暂停…", afterPauseStatus);
        Check("步骤内暂停请求：暂停门已关、按钮可继续、暂停不可重复；步骤确实在途占 1 名额",
            vm.IsTranslationPaused && vm.CanResumeTranslation && !vm.CanPauseTranslation && vm.TogglePauseTranslationCommand.CanExecute(null) && activeAtPause == 1,
            $"paused={vm.IsTranslationPaused} canResume={vm.CanResumeTranslation} active={activeAtPause}");
        Check("步骤内暂停：尚未 Drained（无暂停保存任务/计数 0），游戏文件尚未被改动",
            saveTaskAtPause is null && saveCountAtPause == 0 && map1AtPauseSame,
            $"saveTask={(saveTaskAtPause is null ? "null" : saveTaskAtPause.Status.ToString())} saves={saveCountAtPause} map1Same={map1AtPauseSame}");

        await WaitUntil(() => vm.TranslationTaskStateText.StartsWith("队列已暂停（在途请求已收尾，已译结果已保存）"), 10000, "回写步骤完成并暂停落盘");
        var saveTask = vm.TranslationPauseSaveTask;
        var elapsedToPaused = sw.ElapsedMilliseconds;
        Check("回写步骤完整收尾后：才显示已暂停并触发 Drained 保存成功",
            vm.TranslationPauseSaveCount == 1 && vm.TranslationPauseSaveFailures == 0 && saveTask is { IsCompletedSuccessfully: true } && vm.IsTranslationPaused,
            $"saves={vm.TranslationPauseSaveCount} fails={vm.TranslationPauseSaveFailures} task={saveTask?.Status} elapsed={elapsedToPaused}ms");
        Check("暂停未中断写盘：Map001 已完整写入译文（写回步骤结束后才暂停）",
            Read(fx.Map1).Contains("【译】こんにちは") && Read(fx.Map1) != originalMap1 && ui.Errors.Count == 0,
            $"map1Changed={Read(fx.Map1) != originalMap1} errors={ui.Errors.Count}");
        Check("暂停期间不执行下一项：队列项2仍待处理且 Map002 未改动",
            vm.TranslationQueue[1].Status == "待处理" && Read(fx.Map2) == originalMap2, $"item2={vm.TranslationQueue[1].Status}");
        await Task.Delay(400);
        Check("暂停驻留 400ms：不重复 Drained、不写第二项、文案稳定",
            vm.TranslationPauseSaveCount == 1 && vm.TranslationQueue[1].Status == "待处理" && Read(fx.Map2) == originalMap2
            && vm.TranslationTaskStateText.StartsWith("队列已暂停（在途请求已收尾，已译结果已保存）"), vm.TranslationTaskStateText);

        vm.ResumeTranslation();
        await WaitUntil(() => !vm.Busy && !vm.StartQueueCommand.IsRunning && vm.TranslationQueue.All(q => q.Status.StartsWith("已更新")), 12000, "继续后完成剩余队列");
        Check("继续后执行剩余项并完成：Map002 写回、两项均成功、状态空闲",
            Read(fx.Map2).Contains("【译】二枚目") && vm.StatusText == "队列执行完成" && vm.TranslationTaskStateText == "空闲" && ui.Errors.Count == 0,
            $"item1={vm.TranslationQueue[0].Status} | item2={vm.TranslationQueue[1].Status} | status={vm.StatusText} | state={vm.TranslationTaskStateText}");
        Check("无暂停语义不变：第二项未触发暂停；最终总暂停保存仍为 1 次、ConfirmPatch 2 次", vm.TranslationPauseSaveCount == 1 && ui.ConfirmPatchCalls == 2 && vm.TranslationPauseSaveFailures == 0,
            $"saves={vm.TranslationPauseSaveCount} confirms={ui.ConfirmPatchCalls}");
    }

    // ───────── B. 翻译项完成后、自动回写前暂停 ─────────
    private static async Task TestB_AutoApplyGateAsync()
    {
        Out("\n=== B. 自动回写前检查点：翻译最后批次收尾后暂停，不开始自动回写；继续后才回写 ===");
        _server.Reset(); _server.DelayMs = 400;
        var fx = WriteFixture(new[] { true, true, false }, autoApply: true);
        var (vm, ui) = await NewVmAsync();
        vm.TranslationQueue.Add(new QueueItem { GameId = G1, GameName = Title1, Label = "地图三", Mode = "translate", MapIds = new List<int> { 3 }, Status = "待处理" });
        var originalMap3 = Read(fx.Map3);
        var sw = Stopwatch.StartNew();
        vm.StartQueueCommand.Execute(null);
        await WaitUntil(() => _server.Active >= 1 && vm.IsTranslationTaskRunning && !vm.IsTranslationPaused, 8000, "翻译最后批次在途");
        vm.PauseTranslation();
        var inFlightText = vm.TranslationTaskStateText;
        Check("翻译批次在途暂停：沿用等待在途请求文案（不误报回写步骤）", inFlightText == "队列正在暂停：等待 1 个在途请求收尾…", inFlightText);
        await WaitUntil(() => vm.TranslationTaskStateText.StartsWith("队列已暂停（在途请求已收尾，已译结果已保存）"), 10000, "最后批次收尾并暂停落盘");
        Out($"  [B] 暂停落盘完成：state={vm.TranslationTaskStateText} requests={_server.Requests} completed={_server.Completed}");
        // RunAsync 无下一批可等待会直接返回；队列应在自动回写的暂停门检查点停住，而不是开始写回。
        await Task.Delay(600);
        Check("自动回写前停住：暂停期间 ConfirmPatch 未被调用、Map003 游戏文件未改动",
            ui.ConfirmPatchCalls == 0 && Read(fx.Map3) == originalMap3,
            $"confirmPatch={ui.ConfirmPatchCalls} map3Same={Read(fx.Map3) == originalMap3}");
        Check("自动回写前停住：翻译项已记录完成但未显示自动回写中/未完成自动回写",
            vm.TranslationQueue[0].Status.StartsWith("完成（") && !vm.TranslationQueue[0].Status.Contains("自动回写") && vm.TranslationPauseSaveCount == 1 && vm.TranslationPauseSaveFailures == 0
            && vm.TranslationTaskStateText.StartsWith("队列已暂停（在途请求已收尾，已译结果已保存）"),
            $"item={vm.TranslationQueue[0].Status} saves={vm.TranslationPauseSaveCount} state={vm.TranslationTaskStateText}");
        var pauseElapsed = sw.ElapsedMilliseconds;

        vm.ResumeTranslation();
        await WaitUntil(() => !vm.Busy && !vm.StartQueueCommand.IsRunning && vm.TranslationQueue[0].Status.StartsWith("完成 + "), 15000, "继续后自动回写并完成队列");
        Check("继续后才自动回写：Map003 写入译文、ConfirmPatch 调用 1 次、项状态完成 + 已更新",
            ui.ConfirmPatchCalls == 1 && Read(fx.Map3).Contains("【译】三枚目") && ui.Errors.Count == 0,
            $"confirmPatch={ui.ConfirmPatchCalls} item={vm.TranslationQueue[0].Status} map3Changed={Read(fx.Map3) != originalMap3}");
        Check("队列最终完成且状态空闲；暂停落盘次数保持 1", vm.StatusText == "队列执行完成" && vm.TranslationTaskStateText == "空闲" && vm.TranslationPauseSaveCount == 1 && _server.Requests == 1,
            $"status={vm.StatusText} state={vm.TranslationTaskStateText} saves={vm.TranslationPauseSaveCount} requests={_server.Requests} elapsed={sw.ElapsedMilliseconds}ms");
        _server.DelayMs = 0;
    }

    // ───────── C. 读取另一游戏项目（慢加载）期间暂停 ─────────
    private static async Task TestC_LoadProjectPauseAsync()
    {
        Out("\n=== C. 队列切换游戏慢加载项目：读取项目步骤内暂停 → 加载完成才暂停、不进入回写 → 继续写回 ===");
        var sw0 = Stopwatch.StartNew();
        var fx = WriteFixture(new[] { true, true, true }, autoApply: false, g2Pad: 45000);
        Out($"  [C] fixture 已写入：game2 项目段数={fx.G2Segments}（{sw0.ElapsedMilliseconds}ms）");
        var (vm, ui) = await NewVmAsync();
        AddApplyItem(vm, G2, Title2, "第二游戏回写", 1);
        var originalG2Map1 = Read(fx.G2Map1);
        string textAtLoadPause = "", statusAtLoadPause = "";
        Task? saveTaskAtLoadPause = null;
        int saveCountAtLoadPause = -1, activeAtLoadPause = -1;
        int confirmsAtLoadPause = -1;
        bool projectIsStillG1 = vm.Project?.GameId == G1;

        var sw = Stopwatch.StartNew();
        vm.StartQueueCommand.Execute(null); // 同步运行到 await Task.Run(ProjectStore.Load(game2)) 返回，此时 load 在途占名额
        vm.PauseTranslation();               // 同一 UI 线程紧接着请求暂停（落在 load 步骤内）
        textAtLoadPause = vm.TranslationTaskStateText;
        statusAtLoadPause = vm.StatusText;
        saveTaskAtLoadPause = vm.TranslationPauseSaveTask;
        saveCountAtLoadPause = vm.TranslationPauseSaveCount;
        confirmsAtLoadPause = ui.ConfirmPatchCalls;
        var gate = typeof(MainViewModel).GetField("_taskGate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(vm);
        activeAtLoadPause = gate is null ? -1 : (int)(gate.GetType().GetProperty("ActiveBatches")!.GetValue(gate) ?? -1);

        Check("切换游戏加载项目期间暂停：状态为正在完成当前读取项目，而非已暂停",
            textAtLoadPause == "队列正在暂停：正在完成当前读取项目，完成后暂停…" && statusAtLoadPause == "正在暂停：正在完成当前读取项目，完成后暂停…",
            $"text={textAtLoadPause} | status={statusAtLoadPause}");
        Check("读取项目步骤在途占 1 名额；暂停未提前 Drained（无保存任务/计数 0）",
            activeAtLoadPause == 1 && saveTaskAtLoadPause is null && saveCountAtLoadPause == 0 && vm.IsTranslationPaused && vm.CanResumeTranslation,
            $"active={activeAtLoadPause} saveTask={(saveTaskAtLoadPause is null ? "null" : saveTaskAtLoadPause.Status.ToString())} saves={saveCountAtLoadPause}");
        Check("当前选中项目在暂停瞬间仍是 game1（load 尚未返回、未进入回写）", projectIsStillG1 && confirmsAtLoadPause == 0,
            $"project={vm.Project?.GameId} confirms={confirmsAtLoadPause}");

        // 45k 段项目反序列化在后台完成；步骤结束后应真正停在暂停门，不进入 apply。
        await WaitUntil(() => vm.TranslationTaskStateText == "队列已暂停（在途请求已收尾）", 30000, "读取项目步骤完成并停在暂停门");
        var loadElapsed = sw.ElapsedMilliseconds;
        Check("读取步骤收尾后才显示已暂停；加载步骤不触发暂停落盘（项目未变，无需落盘）",
            vm.TranslationPauseSaveTask is null && vm.TranslationPauseSaveCount == 0 && vm.TranslationPauseSaveFailures == 0 && vm.IsTranslationPaused,
            $"state={vm.TranslationTaskStateText} saves={vm.TranslationPauseSaveCount} task={vm.TranslationPauseSaveTask?.Status} elapsed={loadElapsed}ms");
        await Task.Delay(500);
        Check("加载完成后暂停生效：未进入回写（ConfirmPatch 0 次、game2 Map001 未改动、队列项仍待处理）",
            ui.ConfirmPatchCalls == 0 && Read(fx.G2Map1) == originalG2Map1 && vm.TranslationQueue[0].Status == "待处理" && ui.Errors.Count == 0,
            $"confirmPatch={ui.ConfirmPatchCalls} mapSame={Read(fx.G2Map1) == originalG2Map1} item={vm.TranslationQueue[0].Status} errors={ui.Errors.Count}");

        vm.ResumeTranslation();
        await WaitUntil(() => !vm.Busy && !vm.StartQueueCommand.IsRunning && vm.TranslationQueue[0].Status.StartsWith("已更新"), 30000, "恢复后继续加载项的回写并完成");
        var totalElapsed = sw.ElapsedMilliseconds;
        Check("继续后该队列项完成回写：game2 Map001 写入译文、ConfirmPatch 1 次、状态空闲、无错误",
            ui.ConfirmPatchCalls == 1 && Read(fx.G2Map1).Contains("【译】二番目のゲーム") && vm.StatusText == "队列执行完成" && vm.TranslationTaskStateText == "空闲" && ui.Errors.Count == 0,
            $"item={vm.TranslationQueue[0].Status} confirmPatch={ui.ConfirmPatchCalls} totalElapsed={totalElapsed}ms errors={ui.Errors.Count}");
    }

    // ───────── D. 无暂停回归 ─────────
    private static async Task TestD_NoPauseRegressionAsync()
    {
        Out("\n=== D. 无暂停回归：队列回写两项直接完成（行为/性能/无暂停落盘不变） ===");
        var fx = WriteFixture(new[] { true, true, true }, autoApply: false);
        var (vm, ui) = await NewVmAsync();
        AddApplyItem(vm, G1, Title1, "地图一", 1);
        AddApplyItem(vm, G1, Title1, "地图二", 2);
        var sw = Stopwatch.StartNew();
        vm.StartQueueCommand.Execute(null);
        Check("无暂停：启动后状态为队列进行中、未暂停、可暂停", vm.TranslationTaskStateText == "队列进行中" && vm.IsTranslationTaskRunning && !vm.IsTranslationPaused && vm.CanPauseTranslation, vm.TranslationTaskStateText);
        await WaitUntil(() => !vm.Busy && !vm.StartQueueCommand.IsRunning && vm.TranslationQueue.All(q => q.Status.StartsWith("已更新")), 12000, "无暂停队列完成");
        sw.Stop();
        Check("无暂停：两项均正常写回且无暂停保存、无错误",
            Read(fx.Map1).Contains("【译】") && Read(fx.Map2).Contains("【译】") && vm.TranslationPauseSaveCount == 0 && vm.TranslationPauseSaveTask is null
            && vm.TranslationPauseSaveFailures == 0 && ui.Errors.Count == 0 && ui.ConfirmPatchCalls == 2,
            $"saves={vm.TranslationPauseSaveCount} confirmPatch={ui.ConfirmPatchCalls} errors={ui.Errors.Count}");
        Check("无暂停：结束状态空闲且耗时正常（< 8s）", vm.TranslationTaskStateText == "空闲" && vm.StatusText == "队列执行完成" && sw.ElapsedMilliseconds < 8000,
            $"state={vm.TranslationTaskStateText} status={vm.StatusText} elapsed={sw.ElapsedMilliseconds}ms");
    }

    // ───────── E. 暂停后 Stop 不挂、之后可重跑 ─────────
    private static async Task TestE_StopWhilePausedAsync()
    {
        Out("\n=== E. 回写完成后已暂停 → Stop 不挂、剩余项取消、可重新启动 ===");
        var fx = WriteFixture(new[] { true, true, true }, autoApply: false);
        var (vm, ui) = await NewVmAsync();
        AddApplyItem(vm, G1, Title1, "地图一", 1);
        AddApplyItem(vm, G1, Title1, "地图二", 2);
        AddApplyItem(vm, G1, Title1, "地图三", 3);
        var originalMap2 = Read(fx.Map2); var originalMap3 = Read(fx.Map3);
        ui.OnConfirmPatch = v => { if (ui.ConfirmPatchCalls == 1) v.PauseTranslation(); };
        vm.StartQueueCommand.Execute(null);
        await WaitUntil(() => vm.TranslationTaskStateText.StartsWith("队列已暂停（在途请求已收尾，已译结果已保存）"), 10000, "第一项写完并已暂停落盘");
        Check("停止前：第一项已写回、剩余项未执行", Read(fx.Map1).Contains("【译】") && vm.TranslationQueue[1].Status == "待处理" && Read(fx.Map2) == originalMap2 && Read(fx.Map3) == originalMap3,
            $"q1={vm.TranslationQueue[0].Status} q2={vm.TranslationQueue[1].Status} q3={vm.TranslationQueue[2].Status}");
        var sw = Stopwatch.StartNew();
        vm.StopCommand.Execute(null);
        await WaitUntil(() => !vm.Busy && !vm.StartQueueCommand.IsRunning && vm.TranslationTaskStateText == "空闲", 5000, "暂停中停止收尾");
        sw.Stop();
        Check("暂停中 Stop 可用且快速收尾（不挂、不改写剩余项、第一项结果保留）",
            sw.ElapsedMilliseconds < 3000 && vm.StatusText.Contains("队列已停止") && Read(fx.Map1).Contains("【译】") && Read(fx.Map2) == originalMap2 && Read(fx.Map3) == originalMap3 && ui.Errors.Count == 0,
            $"stopElapsed={sw.ElapsedMilliseconds}ms status={vm.StatusText} q2={vm.TranslationQueue[1].Status} q3={vm.TranslationQueue[2].Status}");
        // 重新启用剩余项（取消项保持原样），不再暂停，再次启动队列应能完成剩余两项。
        ui.OnConfirmPatch = null;
        foreach (var q in vm.TranslationQueue.Skip(1)) q.Status = "待处理";
        vm.StartQueueCommand.Execute(null);
        await WaitUntil(() => !vm.Busy && !vm.StartQueueCommand.IsRunning && vm.TranslationQueue.Skip(1).All(q => q.Status.StartsWith("已更新")), 12000, "停止后重新启动剩余项");
        Check("停止后重新启动：剩余两项完成写回、地图二/三已更新、状态空闲、无错误",
            Read(fx.Map2).Contains("【译】") && Read(fx.Map3).Contains("【译】") && vm.TranslationTaskStateText == "空闲" && ui.Errors.Count == 0 && vm.TranslationPauseSaveCount == 1,
            $"q2={vm.TranslationQueue[1].Status} q3={vm.TranslationQueue[2].Status} saves={vm.TranslationPauseSaveCount} errors={ui.Errors.Count}");
    }
}
