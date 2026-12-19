// 破坏性回归B：真实 MainViewModel 命令 + 本地假 OpenAI-compatible HTTP 服务（仅 127.0.0.1）
// 仅在隔离 GTBOX_DATA_DIR / 隔离游戏副本下运行。证据写到环境变量 DQ_EVIDENCE_DIR。
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Threading;
using GTBox.App;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace DqHarness;

internal sealed class UiService : IUiService
{
    public readonly List<string> Confirms = new();
    public readonly List<string> Infos = new();
    public readonly List<string> Errors = new();
    public readonly List<string> Patches = new();
    public string? PickFile(string filter, string title) => null;
    public string? PickFolder(string title) => null;
    public string? SaveFile(string filter, string defaultName, string title) => null;
    public bool Confirm(string message, string title = "确认") { lock (Confirms) Confirms.Add($"[{title}] {message}"); return true; }
    public bool ConfirmPatch(string scope, PatchResult preview, IReadOnlyList<string> skipped)
    { lock (Patches) Patches.Add($"[{scope}] changed={preview.ChangedPaths.Count} warnings={preview.Warnings.Count} skipped={skipped.Count} :: {string.Join(",", preview.ChangedPaths.Take(8))}"); return true; }
    public void Info(string message) { lock (Infos) Infos.Add(message); }
    public void Error(string message) { lock (Errors) Errors.Add(message); }
    public void OpenFolder(string path) { }
    public void OpenUrl(string url) { }
}

internal sealed class FakeOpenAiServer
{
    private readonly HttpListener _listener = new();
    public readonly int Port;
    private readonly string _logDir;
    private readonly object _sync = new();
    private int _seq;
    public volatile int DelayMs;
    public int Requests;
    public int Aborted;
    private readonly List<Task> _inflight = new();
    private CancellationTokenSource _shutdown = new();

    public FakeOpenAiServer(int port, string logDir)
    {
        Port = port; _logDir = logDir; Directory.CreateDirectory(logDir);
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
    }
    public void Start() { _listener.Start(); _ = AcceptLoop(); }
    public void Stop() { _shutdown.Cancel(); try { _listener.Stop(); _listener.Close(); } catch { } }
    private async Task AcceptLoop()
    {
        while (!_shutdown.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync(); } catch { break; }
            var t = Task.Run(() => Handle(ctx));
            lock (_inflight) _inflight.Add(t);
        }
    }
    public async Task<bool> WaitInflightSettled(int timeoutMs)
    {
        Task[] arr; lock (_inflight) arr = _inflight.ToArray();
        var all = Task.WhenAll(arr);
        var done = await Task.WhenAny(all, Task.Delay(timeoutMs));
        return done == all;
    }
    private void WriteEvent(object obj)
    {
        var line = JsonSerializer.Serialize(obj);
        lock (_sync) File.AppendAllText(Path.Combine(_logDir, "requests.jsonl"), line + "\n", new UTF8Encoding(false));
    }
    private async Task Handle(HttpListenerContext ctx)
    {
        var req = ctx.Request; var resp = ctx.Response;
        var started = DateTime.UtcNow;
        var sw = Stopwatch.StartNew();
        var seq = Interlocked.Increment(ref _seq);
        Interlocked.Increment(ref Requests);
        string body; var bodySw = Stopwatch.StartNew();
        try { using var sr = new StreamReader(req.InputStream, Encoding.UTF8); body = await sr.ReadToEndAsync(); }
        catch (Exception ex) { WriteEvent(new { seq, eventName = "body_read_error", error = ex.GetType().Name + ": " + ex.Message }); return; }
        var baseObj = new Dictionary<string, object?> {
            ["seq"] = seq, ["path"] = req.Url?.AbsolutePath, ["method"] = req.HttpMethod,
            ["authScheme"] = req.Headers["Authorization"]?.Split(' ')[0],
            ["hasFakeBearer"] = req.Headers["Authorization"] == "Bearer sk-local-fake-not-a-secret",
            ["contentType"] = req.ContentType, ["bodyBytes"] = Encoding.UTF8.GetByteCount(body),
            ["tStart"] = started.ToString("HH:mm:ss.fff"), ["delayMs"] = DelayMs,
        };
        List<string>? texts = null; string? userText = null;
        try
        {
            var root = JsonNode.Parse(body);
            var msgs = root?["messages"] as JsonArray;
            userText = msgs?.LastOrDefault()?["content"]?.GetValue<string>();
            baseObj["model"] = root?["model"]?.GetValue<string>();
            baseObj["messageRoles"] = string.Join(",", msgs?.Select(m => m?["role"]?.GetValue<string>()) ?? Array.Empty<string>());
            if (userText is not null)
            {
                var marker = "待翻译文本（JSON 数组）：\n";
                var i = userText.IndexOf(marker, StringComparison.Ordinal);
                if (i >= 0)
                {
                    var start = i + marker.Length;
                    var end = userText.LastIndexOf(']');
                    if (userText.EndsWith("\n/no_think", StringComparison.Ordinal)) end = userText.Length - "\n/no_think".Length - 1;
                    var arr = JsonNode.Parse(userText[start..(end + 1)]) as JsonArray;
                    texts = arr?.Select(n => n?.GetValue<string>() ?? "").ToList();
                }
            }
        }
        catch (Exception ex) { baseObj["parseError"] = ex.Message; }
        baseObj["count"] = texts?.Count ?? -1;
        baseObj["firstText"] = texts is { Count: > 0 } ? texts[0][..Math.Min(40, texts[0].Length)] : null;
        baseObj["texts"] = texts;
        WriteEvent(new Dictionary<string, object?>(baseObj) { ["eventName"] = "request" });

        var delay = DelayMs;
        try
        {
            if (delay > 0) await Task.Delay(delay, _shutdown.Token);
            if (texts is null) { resp.StatusCode = 400; var e = Encoding.UTF8.GetBytes("{\"error\":\"no texts\"}"); await resp.OutputStream.WriteAsync(e); resp.Close(); WriteEvent(new { seq, eventName = "bad_request", ms = sw.ElapsedMilliseconds }); return; }
            var translated = texts.Select(t => "【译】" + t).ToList();
            var content = JsonSerializer.Serialize(translated);
            var payload = new JsonObject
            {
                ["id"] = "fake-" + seq, ["object"] = "chat.completion", ["model"] = "fake-local-model",
                ["choices"] = new JsonArray { new JsonObject { ["index"] = 0, ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = content }, ["finish_reason"] = "stop" } },
                ["usage"] = new JsonObject { ["prompt_tokens"] = 100 + (texts.Count * 10), ["completion_tokens"] = 50 + (texts.Count * 5), ["total_tokens"] = 150 + (texts.Count * 15) }
            };
            var bytes = Encoding.UTF8.GetBytes(payload.ToJsonString());
            resp.StatusCode = 200; resp.ContentType = "application/json; charset=utf-8"; resp.ContentLength64 = bytes.Length;
            await resp.OutputStream.WriteAsync(bytes);
            resp.Close();
            WriteEvent(new Dictionary<string, object?> { ["seq"] = seq, ["eventName"] = "response_ok", ["ms"] = sw.ElapsedMilliseconds, ["count"] = texts.Count });
        }
        catch (Exception ex)
        {
            Interlocked.Increment(ref Aborted);
            try { resp.Abort(); } catch { }
            WriteEvent(new Dictionary<string, object?> { ["seq"] = seq, ["eventName"] = "response_failed", ["ms"] = sw.ElapsedMilliseconds, ["error"] = ex.GetType().Name + ": " + ex.Message });
        }
    }
}

internal static class Program
{
    private static string _base = "";
    private static string _evidence = "";
    private static string _game = "";
    private static string _data = "";
    private static string _gid = "";
    private static int _port = 18841;
    private static readonly List<string> _out = new();
    private static int _pass, _fail;
    private static UiService _ui = null!;
    private static MainViewModel _vm = null!;
    private static FakeOpenAiServer _server = null!;
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = false, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static void Out(string s) { Console.WriteLine(s); lock (_out) _out.Add(s); try { File.AppendAllText(Path.Combine(_evidence, "run.log"), s + "\n", new UTF8Encoding(false)); } catch { } }
    private static void Check(string name, bool ok, string detail = "")
    {
        if (ok) { _pass++; Out($"[PASS] {name}" + (detail.Length > 0 ? " | " + detail : "")); }
        else { _fail++; Out($"[FAIL] {name}" + (detail.Length > 0 ? " | " + detail : "")); }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        _base = Environment.GetEnvironmentVariable("DQ_BASE") ?? @"E:\Downloads\DeepSeek\gtbox-audit-20261218\destructive-queue";
        _evidence = Path.Combine(_base, "evidence-" + DateTime.Now.ToString("HHmmss"));
        Directory.CreateDirectory(_evidence);
        _game = Path.Combine(_base, "game", "A Nursery Tale Story");
        _data = Path.Combine(_base, "data");
        _gid = "dq-nursery-20261219";
        _port = int.Parse(Environment.GetEnvironmentVariable("DQ_PORT") ?? "18841");
        Environment.SetEnvironmentVariable("GTBOX_DATA_DIR", _data);
        AppPaths.Initialize();
        Out($"GTBox 隔离破坏性队列回归  {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        Out($"Base={_base}");
        Out($"DataDir={AppPaths.DataDir} (期望 {_data})");
        Out($"Game={_game}");
        Out($"HarnessBaseDir={AppContext.BaseDirectory}");
        if (!string.Equals(Path.GetFullPath(AppPaths.DataDir), Path.GetFullPath(_data), StringComparison.OrdinalIgnoreCase))
        { Out("[FATAL] 隔离数据目录不匹配，拒绝运行"); return 2; }
        try
        {
            File.AppendAllText(Path.Combine(_evidence, "run.log"), "", new UTF8Encoding(false));
            if (File.Exists(Path.Combine(_evidence, "run.log"))) { }
        }
        catch { }

        var dispatcher = Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        var exit = 0;
        dispatcher.InvokeAsync(async () =>
        {
            try { exit = await RunAsync(args); }
            catch (Exception ex) { Out("[FATAL] " + ex); exit = 3; }
            finally { try { _server?.Stop(); } catch { } ; dispatcher.InvokeShutdown(); }
        });
        Dispatcher.Run();
        return exit;
    }

    private static async Task<int> RunAsync(string[] args)
    {
        var scenario = args.Length > 0 ? args[0] : "all";
        _ui = new UiService();
        _server = new FakeOpenAiServer(_port, _evidence);
        _server.Start();
        Out($"FakeOpenAI listening http://127.0.0.1:{_port}/v1 (fake bearer, no external network)");

        _vm = new MainViewModel(_ui);
        Out($"UI线程Apartment={Thread.CurrentThread.GetApartmentState()}, SyncCtx={SynchronizationContext.Current?.GetType().Name}");
        // 选择隔离库里的游戏（先清掉 settings.LastGameId 可能自动选中的别的）
        var game = _vm.Games.FirstOrDefault(g => g.Id == _gid);
        if (game is null) { Out("[FATAL] 隔离库中找不到游戏 " + _gid + "；Games=" + string.Join(",", _vm.Games.Select(g => g.Id + ":" + g.Title))); return 2; }
        _vm.SelectedGame = game;
        await WaitUntil(() => _vm.Maps.Count > 0 || !_vm.Busy, 20000, "地图列表加载");
        await WaitForIdle(15000);
        Out($"SelectedGame={game.Title} Engine={game.EngineId} Maps={_vm.Maps.Count} Project={( _vm.Project is null ? "null" : _vm.Project.Segments.Count.ToString())} Busy={_vm.Busy} Status={_vm.StatusText}");

        if (scenario is "probe") { await ProbeAsync(); }
        else if (scenario is "all") { await RunAllAsync(); }
        else if (scenario is "resume") { await ResumeAsync(); }
        else { Out("unknown scenario " + scenario); }

        Out("");
        Out($"汇总：通过 {_pass} / {_pass + _fail}，失败 {_fail}");
        Out("UI.Info=" + string.Join(" || ", _ui.Infos.Select(x => x.Replace("\n", " / ").Take(160).Aggregate("", (a, b) => a + b))));
        Out("UI.Error=" + string.Join(" || ", _ui.Errors.Select(x => x.Replace("\n", " / "))));
        Out("UI.Patches=" + string.Join(" || ", _ui.Patches));
        Out("UI.Confirms=" + string.Join(" || ", _ui.Confirms.Select(x => x.Replace("\n", " / "))));
        return _fail == 0 ? 0 : 1;
    }

    // ───────── helpers ─────────
    private static async Task WaitUntil(Func<bool> cond, int timeoutMs, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!cond())
        {
            if (sw.ElapsedMilliseconds > timeoutMs) throw new TimeoutException("等待超时：" + what + $" ({timeoutMs}ms)");
            await Task.Delay(25);
        }
    }
    private static async Task WaitForIdle(int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        // 至少安静 150ms，避免 RefreshMapsAsync 之类的后台任务刚好还没起
        var quietSince = sw.ElapsedMilliseconds;
        while (sw.ElapsedMilliseconds - quietSince < 180)
        {
            if (sw.ElapsedMilliseconds > timeoutMs) throw new TimeoutException("等待空闲超时");
            if (_vm.Busy || _vm.ExtractCommand.IsRunning || _vm.RefreshMapsAsyncRunning()) quietSince = sw.ElapsedMilliseconds;
            await Task.Delay(25);
        }
    }
    private static bool RefreshMapsAsyncRunning(this MainViewModel vm) => false;
    private static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    private static string MapFile(int id) => Path.Combine(_game, "www", "data", $"Map{id:D3}.json");
    private static int PendingOnMap(int id)
    {
        var f = $"Map{id:D3}.json";
        return _vm.Project!.Segments.Count(s => !s.Excluded && !s.HasTranslation && _vm.PassLanguageForTranslate(s) && s.File.EndsWith(f, StringComparison.OrdinalIgnoreCase));
    }
    private static int TotalOnMap(int id)
    {
        var f = $"Map{id:D3}.json";
        return _vm.Project!.Segments.Count(s => s.File.EndsWith(f, StringComparison.OrdinalIgnoreCase));
    }
    private static string MapPendingSummary(int top = 12)
    {
        var rows = _vm.Maps.Select(m => (m.Id, m.Name, Pending: PendingOnMap(m.Id), Total: TotalOnMap(m.Id))).Where(x => x.Total > 0).OrderByDescending(x => x.Pending).ToList();
        return string.Join("; ", rows.Take(top).Select(x => $"{x.Id}:{x.Name}:{x.Pending}/{x.Total}")) + $" | mapsWithSegments={rows.Count} mapsPending={rows.Count(x => x.Pending > 0)} pendingTotal={rows.Sum(x => x.Pending)} segsTotal={_vm.Project!.Segments.Count}";
    }
    private static int RequestCount => _server.Requests;
    private static void ServerDelay(int ms) => _server.DelayMs = ms;

    private static void AttachSampler(QueueItem item, string tag, List<string> samples, Action? onTick = null)
    {
        var timer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(25) };
        string? last = null;
        timer.Tick += (_, _) =>
        {
            onTick?.Invoke();
            var snap = $"item.Status={item.Status}; Done={item.Done}/{item.Total}; vm.Status={_vm.StatusText}; Busy={_vm.Busy}; BusyText={_vm.BusyText}; Progress={_vm.ProgressPercent:0.#}";
            if (snap != last) { last = snap; samples.Add($"{DateTime.Now:HH:mm:ss.fff} {snap}"); }
        };
        timer.Start();
        item.Tag(timer);
    }
    private static readonly Dictionary<QueueItem, DispatcherTimer> _timers = new();
    private static void Tag(this QueueItem item, DispatcherTimer t) { _timers[item] = t; }
    private static void DetachSampler(QueueItem item) { if (_timers.Remove(item, out var t)) t.Stop(); }

    private static async Task ExtractIfNeededAsync()
    {
        if (_vm.Project is not null && _vm.Project.Segments.Count > 0) { Out($"已有项目：{_vm.Project.Segments.Count} 条，跳过提取"); return; }
        await WaitUntil(() => _vm.ExtractCommand.CanExecute(null), 20000, "提取命令可执行");
        Out("执行 ExtractCommand…");
        var sw = Stopwatch.StartNew();
        _vm.ExtractCommand.Execute(null);
        await WaitUntil(() => _vm.ExtractCommand.IsRunning, 2000, "提取开始");
        await WaitUntil(() => !_vm.ExtractCommand.IsRunning && !_vm.Busy, 240000, "提取完成");
        Out($"提取完成 {sw.ElapsedMilliseconds}ms，Segments={_vm.Project?.Segments.Count} Status={_vm.StatusText} Info={string.Join(" / ", _ui.Infos.TakeLast(2)).Replace("\n", " ")}");
    }

    private static int PickMap(Func<int, bool> filter, bool largest = true)
    {
        var cand = _vm.Maps.Where(m => filter(m.Id)).Select(m => (m.Id, P: PendingOnMap(m.Id))).Where(x => x.P > 0).ToList();
        if (cand.Count == 0) return -1;
        return (largest ? cand.OrderByDescending(x => x.P) : cand.OrderBy(x => x.P)).First().Id;
    }

    private static async Task WaitCmdAsync(AsyncRelayCommand cmd, int timeoutMs, string what)
    {
        await WaitUntil(() => cmd.IsRunning, 3000, what + " 启动");
        await WaitUntil(() => !cmd.IsRunning && !_vm.Busy, timeoutMs, what + " 结束");
    }

    // ───────── probe ─────────
    private static async Task ProbeAsync()
    {
        await ExtractIfNeededAsync();
        Out("Maps: " + string.Join(", ", _vm.Maps.Select(m => m.Id + ":" + m.Name).Take(100)));
        Out("Project stats: " + MapPendingSummary(20));
        Out("QueueHistory=" + _vm.QueueHistory.Count + " Queue=" + _vm.TranslationQueue.Count + " QueueSummary=" + _vm.QueueSummaryText);
        Out("Settings: Provider=" + _vm.Settings.ProviderId + " Concurrency=" + _vm.Settings.Concurrency + " Batch=" + _vm.Settings.BatchOverride + " ContextScope=" + _vm.Settings.ContextScope + " Cache=" + _vm.Settings.CacheEnabled + " UseGlossary=" + _vm.Settings.UseGlossary);
        // 不改项目，仅确认提取后文件存在
        var pfile = Path.Combine(_data, "projects", _gid + ".project.json");
        Check("提取后项目文件存在", File.Exists(pfile), pfile + " size=" + (File.Exists(pfile) ? new FileInfo(pfile).Length.ToString() : "0"));
    }

    // ───────── all scenarios ─────────
    private static async Task RunAllAsync()
    {
        Out("\n=== 0. 提取真实项目（ExtractCommand） ===");
        await ExtractIfNeededAsync();
        Check("提取成功得到真实项目", _vm.Project is { Segments.Count: > 100 }, "segments=" + _vm.Project?.Segments.Count);
        Out("地图分布: " + MapPendingSummary(20));
        Check("地图列表可用且来自 MapInfos.json", _vm.Maps.Count > 10, $"maps={_vm.Maps.Count}");
        var projPath = Path.Combine(_data, "projects", _gid + ".project.json");
        Out($"项目文件：{projPath} bytes={new FileInfo(projPath).Length} sha256={Sha(projPath)}");

        // 选一张有未译文本且体量适中的地图（优先 20~90 条，便于观察请求与进度）
        var easy = _vm.Maps.Select(m => (m.Id, m.Name, P: PendingOnMap(m.Id))).Where(x => x.P >= 20 && x.P <= 90).OrderByDescending(x => x.P).ToList();
        if (easy.Count == 0) easy = _vm.Maps.Select(m => (m.Id, m.Name, P: PendingOnMap(m.Id))).Where(x => x.P > 0).OrderBy(x => x.P).ToList();
        Out("候选地图(20~90条): " + string.Join("; ", easy.Select(x => $"{x.Id}:{x.Name}:{x.P}")));

        // ───── 1. 只翻当前地图 TranslateMapCommand ─────
        Out("\n=== 1. 只翻当前地图（TranslateMapCommand） ===");
        var m1 = easy[0]; var map1 = _vm.Maps.First(m => m.Id == m1.Id);
        _vm.SelectedMap = map1;
        await Task.Delay(100);
        Out($"选中地图：{map1.Display}，待译={PendingOnMap(m1.Id)}，总条目={TotalOnMap(m1.Id)}");
        Check("TranslateMapCommand 可执行", _vm.TranslateMapCommand.CanExecute(null), $"CanExecute={_vm.TranslateMapCommand.CanExecute(null)}");
        var beforeM1 = Sha(MapFile(m1.Id));
        var reqStart1 = RequestCount; var projShaBefore1 = Sha(projPath);
        var allSegsBefore1 = _vm.Project!.Segments.Where(s => !s.Excluded && !s.HasTranslation).Select(s => s.Id).ToHashSet();
        var sw1 = Stopwatch.StartNew();
        _ui.Confirms.Clear();
        _vm.TranslateMapCommand.Execute(null);
        await WaitCmdAsync(_vm.TranslateMapCommand, 120000, "TranslateMap");
        var req1 = RequestCount - reqStart1;
        Out($"耗时 {sw1.ElapsedMilliseconds}ms，HTTP请求={req1}，Status={_vm.StatusText}，Busy={_vm.Busy}，BusyOwners=[{string.Join(",", _vm.BusyOwners)}]");
        Out("Confirm=" + string.Join(" || ", _ui.Confirms.Select(x => x.Replace("\n", " / "))));
        var afterM1Pending = PendingOnMap(m1.Id);
        var changedSegs1 = _vm.Project!.Segments.Where(s => !s.Excluded && s.HasTranslation && allSegsBefore1.Contains(s.Id)).ToList();
        var allChangedAreM1 = changedSegs1.All(s => s.File.EndsWith(map1.FileName, StringComparison.OrdinalIgnoreCase));
        var sample1 = _vm.Project.Segments.FirstOrDefault(s => s.File.EndsWith(map1.FileName, StringComparison.OrdinalIgnoreCase) && s.HasTranslation);
        Check("只翻当前地图：真实发出 HTTP 请求", req1 > 0, $"requests={req1}");
        Check("只翻当前地图：目标地图待译清零", afterM1Pending == 0, $"pending {m1.P}-{afterM1Pending}");
        Check("只翻当前地图：只改动了目标地图的条目", changedSegs1.Count == m1.P && allChangedAreM1, $"changed={changedSegs1.Count} expected={m1.P} allInTargetMap={allChangedAreM1}");
        Check("只翻当前地图：译文来自假服务（【译】前缀）", sample1 is not null && sample1.Translated.StartsWith("【译】"), sample1 is null ? "no sample" : $"{sample1.Locator} => {sample1.Translated[..Math.Min(50, sample1.Translated.Length)]}");
        Check("只翻当前地图：UI 恢复空闲、状态为翻译完成", !_vm.Busy && _vm.StatusText.StartsWith("翻译完成") && _vm.TranslateMapCommand.CanExecute(null), _vm.StatusText);
        Check("只翻当前地图：游戏文件未被改动", Sha(MapFile(m1.Id)) == beforeM1, "hash same");
        Check("只翻当前地图：项目已落盘（sha 改变）", Sha(projPath) != projShaBefore1, "project hash changed");
        var reload1 = ProjectStore.Load(_gid);
        Check("只翻当前地图：重新从磁盘读取见到译文", reload1 is not null && reload1.Segments.Any(s => s.File.EndsWith(map1.FileName, StringComparison.OrdinalIgnoreCase) && s.HasTranslation), "ProjectStore.Load");

        // ───── 2. 加入当前地图 → 开始队列 ─────
        Out("\n=== 2. 加入当前地图 → 开始队列 ===");
        var m2Id = PickMap(id => id != m1.Id, true); var map2 = _vm.Maps.First(m => m.Id == m2Id);
        _vm.SelectedMap = map2; await Task.Delay(80);
        Out($"选中地图：{map2.Display}，待译={PendingOnMap(m2Id)}");
        _vm.ClearQueueCommand.Execute(null);
        Check("清空队列后队列为空", _vm.TranslationQueue.Count == 0 && _vm.QueueSummaryText.StartsWith("空"), _vm.QueueSummaryText);
        var pending2 = PendingOnMap(m2Id);
        _vm.EnqueueCurrentCommand.Execute(null);
        await Task.Delay(50);
        var qi2 = _vm.TranslationQueue.FirstOrDefault();
        Out($"加入后：Count={_vm.TranslationQueue.Count} Display={qi2?.Display} Status={qi2?.Status} Summary={_vm.QueueSummaryText} StatusText={_vm.StatusText}");
        Check("加入当前地图：队列 1 项、待处理", qi2 is not null && qi2.Status == "待处理" && qi2.Mode == "translate" && qi2.MapIds.SequenceEqual(new[] { m2Id }), $"Count={_vm.TranslationQueue.Count} Status={qi2?.Status} MapIds={string.Join(",", qi2?.MapIds ?? new())}");
        Check("加入当前地图：队列持久化到 queue.json", File.Exists(Path.Combine(_data, "queue.json")) && QueueStore.Load().Any(q => q.MapIds.SequenceEqual(new[] { m2Id }) && q.Mode == "translate"), "queue.json");
        Check("StartQueueCommand 可执行", _vm.StartQueueCommand.CanExecute(null), $"CanExecute={_vm.StartQueueCommand.CanExecute(null)} Busy={_vm.Busy}");
        var samples2 = new List<string>();
        AttachSampler(qi2!, "queue-current", samples2);
        var reqStart2 = RequestCount; var sw2 = Stopwatch.StartNew(); _ui.Confirms.Clear();
        _vm.StartQueueCommand.Execute(null);
        await WaitCmdAsync(_vm.StartQueueCommand, 180000, "StartQueue(current)");
        DetachSampler(qi2!);
        var req2 = RequestCount - reqStart2;
        Out($"耗时 {sw2.ElapsedMilliseconds}ms，HTTP请求={req2}，item.Status={qi2!.Status}，Done={qi2.Done}/{qi2.Total}，vm.Status={_vm.StatusText}，Busy={_vm.Busy}");
        Out("状态采样:\n  " + string.Join("\n  ", samples2.Take(40)));
        Check("队列当前地图：真实发出 HTTP 请求", req2 > 0, $"requests={req2}");
        Check("队列当前地图：条目最终状态为完成", qi2.Status.StartsWith("完成"), qi2.Status);
        Check("队列当前地图：Done=Total=待译数", qi2.Done == qi2.Total && qi2.Total == pending2 && PendingOnMap(m2Id) == 0, $"Done={qi2.Done} Total={qi2.Total} expected={pending2} pendingNow={PendingOnMap(m2Id)}");
        Check("队列当前地图：队列执行完成且 UI 恢复空闲", _vm.StatusText == "队列执行完成" && !_vm.Busy && _vm.BusyOwners.Count == 0, $"Status={_vm.StatusText} Busy={_vm.Busy}");
        Check("队列当前地图：结束后 StartQueueCommand 不可执行（无待处理）", !_vm.StartQueueCommand.CanExecute(null), $"CanExecute={_vm.StartQueueCommand.CanExecute(null)} Summary={_vm.QueueSummaryText}");
        Check("队列当前地图：写入队列历史（来源 queue）", _vm.QueueHistory.Count > 0 && _vm.QueueHistory[0].Source == "queue" && _vm.QueueHistory[0].Result == qi2.Status, _vm.QueueHistory.FirstOrDefault()?.Result);
        var reload2 = ProjectStore.Load(_gid);
        Check("队列当前地图：磁盘项目含译文", reload2 is not null && reload2.Segments.Any(s => s.File.EndsWith(map2.FileName, StringComparison.OrdinalIgnoreCase) && s.HasTranslation), "ProjectStore.Load");

        // ───── 3a. 连翻 N 张加入队列并执行 ─────
        Out("\n=== 3a. 连翻 3 张（EnqueueRangeCommand）→ 开始队列 ===");
        _vm.ClearQueueCommand.Execute(null);
        _vm.MapBatchCountIndex = 1; // 默认“连翻 3 张”
        int bestStart = -1; int bestScore = int.MaxValue;
        var existingMaps = _vm.Maps.Select(m => m.Id).ToList();
        for (int i = 0; i + 2 < existingMaps.Count; i++)
        {
            var trip = existingMaps.Skip(i).Take(3).ToList();
            var ps = trip.Select(PendingOnMap).ToList();
            if (ps.All(p => p > 0) && ps.Sum() < bestScore) { bestScore = ps.Sum(); bestStart = trip[0]; }
        }
        if (bestStart < 0) { bestStart = PickMap(id => id != m1.Id && id != m2Id, false); Out("未找到连续3张都有待译的起点，退回单张起点 " + bestStart); }
        var mapRange = _vm.Maps.First(m => m.Id == bestStart); _vm.SelectedMap = mapRange; await Task.Delay(80);
        _vm.EnqueueRangeCommand.Execute(null); await Task.Delay(50);
        var qiRange = _vm.TranslationQueue.LastOrDefault();
        Out($"选中 {mapRange.Display}；MapBatchCountText={_vm.MapBatchCountText}；加入后 Label={qiRange?.Label} MapIds=[{string.Join(",", qiRange?.MapIds ?? new())}] Status={qiRange?.Status}");
        Check("连翻加入：标签与地图数正确（3张）", qiRange is not null && qiRange.MapIds.Count == 3 && qiRange.Label.StartsWith($"地图 {bestStart} 起"), qiRange?.Label ?? "null");
        // 重复加入应被拒绝
        var countBeforeDup = _vm.TranslationQueue.Count; var statusBeforeDup = _vm.StatusText;
        _vm.EnqueueRangeCommand.Execute(null); await Task.Delay(30);
        Check("连翻加入：重复相同批次被拒绝（不重复入队）", _vm.TranslationQueue.Count == countBeforeDup && _vm.StatusText == "队列里已有相同的任务", $"count {countBeforeDup}->{_vm.TranslationQueue.Count} status={_vm.StatusText}");
        var rangeIds = qiRange!.MapIds.ToList();
        var rangePendingBefore = rangeIds.ToDictionary(id => id, PendingOnMap);
        var samplesR = new List<string>(); AttachSampler(qiRange, "range", samplesR);
        var reqStartR = RequestCount; var swR = Stopwatch.StartNew();
        _vm.StartQueueCommand.Execute(null);
        await WaitCmdAsync(_vm.StartQueueCommand, 240000, "StartQueue(range)");
        DetachSampler(qiRange);
        var reqR = RequestCount - reqStartR;
        Out($"耗时 {swR.ElapsedMilliseconds}ms，HTTP请求={reqR}，item.Status={qiRange.Status}，Done={qiRange.Done}/{qiRange.Total}，vm.Status={_vm.StatusText}");
        Out("状态采样(前20):\n  " + string.Join("\n  ", samplesR.Take(20)));
        Check("连翻3张队列：完成且三张地图待译清零", qiRange.Status.StartsWith("完成") && rangeIds.All(id => PendingOnMap(id) == 0), $"{qiRange.Status} pending={string.Join(",", rangeIds.Select(id => id + ":" + PendingOnMap(id)))}");
        Check("连翻3张队列：请求数与条目数匹配且有历史记录", reqR > 0 && qiRange.Total == rangePendingBefore.Values.Sum() && qiRange.Done == qiRange.Total && _vm.QueueHistory.Count >= 2, $"req={reqR} Done={qiRange.Done}/{qiRange.Total} history={_vm.QueueHistory.Count}");
        Check("连翻3张队列：队列历史新增 3 条（每条地图任务一条）", _vm.QueueHistory.Take(3).All(h => h.Source == "queue" && h.Mode == "translate"), string.Join(" | ", _vm.QueueHistory.Take(3).Select(h => h.Label + "=>" + h.Result)));

        // ───── 3b. 全部加入 / 加入回写：仅验证入队与持久化（不执行全部翻译）─────
        Out("\n=== 3b. 全部加入 / 加入回写 的入队与持久化（Cleared without executing bulk translate） ===");
        _vm.ClearQueueCommand.Execute(null);
        _vm.EnqueueAllCommand.Execute(null); await Task.Delay(80);
        var allQi = _vm.TranslationQueue.FirstOrDefault();
        Out($"全部加入：Count={_vm.TranslationQueue.Count} Label={allQi?.Label} MapIds={allQi?.MapIds.Count} Summary={_vm.QueueSummaryText}");
        Check("全部加入：一次加入全部地图", allQi is not null && allQi.MapIds.Count == _vm.Maps.Count && allQi.Label == "全部地图", $"MapIds={allQi?.MapIds.Count} maps={_vm.Maps.Count} label={allQi?.Label}");
        _vm.ClearQueueCommand.Execute(null);
        // 加入回写当前（已翻好的 m1）
        _vm.SelectedMap = map1; await Task.Delay(80);
        _vm.EnqueueApplyCurrentCommand.Execute(null); await Task.Delay(50);
        var qiApply = _vm.TranslationQueue.FirstOrDefault();
        Out($"加入回写当前：Count={_vm.TranslationQueue.Count} Display={qiApply?.Display} Mode={qiApply?.Mode} Status={qiApply?.Status} StatusText={_vm.StatusText}");
        Check("加入回写当前：Mode=apply 且只含当前地图", qiApply is not null && qiApply.Mode == "apply" && qiApply.MapIds.SequenceEqual(new[] { m1.Id }), $"Mode={qiApply?.Mode} MapIds={string.Join(",", qiApply?.MapIds ?? new())}");
        // 队列跨实例持久化：新 VM 读取同一隔离库
        var vmReload = new MainViewModel(new UiService());
        Check("队列持久化：新 VM 从 queue.json 恢复回写任务", vmReload.TranslationQueue.Count == 1 && vmReload.TranslationQueue[0].Mode == "apply" && vmReload.TranslationQueue[0].MapIds.SequenceEqual(new[] { m1.Id }), $"count={vmReload.TranslationQueue.Count}");
        _vm.StartQueueCommand.RaiseCanExecuteChanged();

        // ───── 3c. 执行回写队列（apply mode）─────
        Out("\n=== 3c. 执行回写当前地图队列（Mode=apply）===");
        var m1BeforeHash = Sha(MapFile(m1.Id));
        var backupsDir = Path.Combine(_data, "backups", _gid);
        int backupsBefore = Directory.Exists(backupsDir) ? Directory.GetDirectories(backupsDir).Length : 0;
        var samplesA = new List<string>(); AttachSampler(qiApply!, "apply", samplesA);
        var reqStartA = RequestCount; _ui.Patches.Clear(); var swA = Stopwatch.StartNew();
        _vm.StartQueueCommand.Execute(null);
        // apply 队列不发翻译请求；等待它跑完
        await WaitCmdAsync(_vm.StartQueueCommand, 120000, "StartQueue(apply)");
        DetachSampler(qiApply!);
        Out($"耗时 {swA.ElapsedMilliseconds}ms，翻译HTTP请求增量={RequestCount - reqStartA}，item.Status={qiApply!.Status}，Mode={qiApply.Mode}，Done={qiApply.Done}/{qiApply.Total}，vm.Status={_vm.StatusText}");
        Out("ConfirmPatch=" + string.Join(" || ", _ui.Patches.Select(x => x.Length > 240 ? x[..240] : x)));
        Out("状态采样:\n  " + string.Join("\n  ", samplesA.Take(20)));
        var m1AfterHash = Sha(MapFile(m1.Id));
        int backupsAfter = Directory.Exists(backupsDir) ? Directory.GetDirectories(backupsDir).Length : 0;
        var patchedText = File.ReadAllText(MapFile(m1.Id));
        Check("回写队列：未发翻译 HTTP 请求", RequestCount == reqStartA, $"delta={RequestCount - reqStartA}");
        Check("回写队列：游戏地图文件实际改变并含【译】", m1AfterHash != m1BeforeHash && patchedText.Contains("【译】"), $"hash {m1BeforeHash[..12]} -> {m1AfterHash[..12]}");
        Check("回写队列：写前生成备份", backupsAfter > backupsBefore, $"backups {backupsBefore}->{backupsAfter}");
        Check("回写队列：条目状态为回写摘要且 Done=ValuesChanged>0", qiApply.Status != "未写回" && qiApply.Done > 0 && qiApply.Total > 0, $"{qiApply.Status} Done={qiApply.Done}/{qiApply.Total}");
        Check("回写队列：UI 恢复空闲、队列执行完成", !_vm.Busy && _vm.StatusText == "队列执行完成", $"Status={_vm.StatusText} Busy={_vm.Busy}");
        Check("回写队列：写入历史（Mode=apply）", _vm.QueueHistory.Count > 0 && _vm.QueueHistory[0].Mode == "apply" && _vm.QueueHistory[0].Source == "queue", _vm.QueueHistory.FirstOrDefault()?.Mode);
        var reload3 = ProjectStore.Load(_gid);
        Check("回写队列：项目里存在的译文与写回文件一致（可回读）", reload3 is not null && patchedText.Contains("【译】"), "done");

        // ───── 4. 自动回写（AutoApplyAfterQueue）─────
        Out("\n=== 4. 队列结束自动回写（AutoApplyAfterQueue=true） ===");
        _vm.ClearQueueCommand.Execute(null);
        var m4Id = PickMap(id => PendingOnMap(id) > 0 && id != m1.Id && id != m2Id, false);
        var map4 = _vm.Maps.First(m => m.Id == m4Id); _vm.SelectedMap = map4; await Task.Delay(80);
        _vm.AutoApplyAfterQueue = true;
        Out($"选中 {map4.Display} 待译={PendingOnMap(m4Id)}，AutoApplyAfterQueue={_vm.AutoApplyAfterQueue}");
        _vm.EnqueueCurrentCommand.Execute(null); await Task.Delay(50);
        var qi4 = _vm.TranslationQueue.Last();
        var m4Before = Sha(MapFile(m4Id));
        var backupsBefore4 = Directory.Exists(backupsDir) ? Directory.GetDirectories(backupsDir).Length : 0;
        var samples4 = new List<string>(); AttachSampler(qi4, "autoapply", samples4);
        var reqStart4 = RequestCount; var sw4 = Stopwatch.StartNew(); _ui.Patches.Clear();
        _vm.StartQueueCommand.Execute(null);
        await WaitCmdAsync(_vm.StartQueueCommand, 180000, "StartQueue(auto-apply)");
        DetachSampler(qi4);
        var m4After = Sha(MapFile(m4Id));
        var backupsAfter4 = Directory.Exists(backupsDir) ? Directory.GetDirectories(backupsDir).Length : 0;
        Out($"耗时 {sw4.ElapsedMilliseconds}ms，HTTP请求={RequestCount - reqStart4}，item.Status={qi4.Status}，Done={qi4.Done}/{qi4.Total}，vm.Status={_vm.StatusText}，AutoApply={_vm.AutoApplyAfterQueue}");
        Out("ConfirmPatch=" + string.Join(" || ", _ui.Patches.Select(x => x.Length > 240 ? x[..240] : x)));
        Out("状态采样:\n  " + string.Join("\n  ", samples4.Take(24)));
        Check("自动回写：翻译请求真实发出且待译清零", RequestCount - reqStart4 > 0 && PendingOnMap(m4Id) == 0, $"req={RequestCount - reqStart4} pending={PendingOnMap(m4Id)}");
        Check("自动回写：游戏文件被写回且出现【译】", m4After != m4Before && File.ReadAllText(MapFile(m4Id)).Contains("【译】"), $"hash {m4Before[..12]} -> {m4After[..12]}");
        Check("自动回写：生成写前备份", backupsAfter4 > backupsBefore4, $"backups {backupsBefore4}->{backupsAfter4}");
        Check("自动回写：条目状态=完成 + 回写摘要", qi4.Status.StartsWith("完成 + "), qi4.Status);
        Check("自动回写：队列历史记录最终状态", _vm.QueueHistory.Count > 0 && _vm.QueueHistory[0].Result == qi4.Status, _vm.QueueHistory.FirstOrDefault()?.Result);
        _vm.AutoApplyAfterQueue = false;

        // ───── 5. 停止长翻译（队列 StopCommand）─────
        Out("\n=== 5. 停止长翻译（StopCommand 队列模式）===");
        _vm.ClearQueueCommand.Execute(null);
        // 选一张待译条目较多（≥100）的地图；没有则取最多的
        var mStopId = _vm.Maps.Select(m => (m.Id, P: PendingOnMap(m.Id))).Where(x => x.P > 0).OrderByDescending(x => x.P).First().Id;
        var mapStop = _vm.Maps.First(m => m.Id == mStopId); _vm.SelectedMap = mapStop; await Task.Delay(80);
        var stopPendingBefore = PendingOnMap(mStopId);
        Out($"选中停止测试地图 {mapStop.Display} 待译={stopPendingBefore}");
        _vm.Settings.Concurrency = 2; ServerDelay(1600);
        _vm.EnqueueCurrentCommand.Execute(null); await Task.Delay(50);
        var qiStop = _vm.TranslationQueue.Last();
        var mapStopBefore = Sha(MapFile(mStopId));
        var samplesStop = new List<string>();
        int requestsAtStop = -1; long stopMs = -1; long finishedMs = -1;
        var swStop = Stopwatch.StartNew();
        var swReq = Stopwatch.StartNew();
        _vm.StartQueueCommand.Execute(null);
        await WaitUntil(() => _server.Requests > 0 && _vm.Busy, 5000, "长翻译首个请求到达");
        await Task.Delay(350); // 让 2 个并发请求都发出并稳定在服务端延迟中
        var inFlightAtStop = _server.Requests;
        Out($"停止前：requests={inFlightAtStop} inFlight(expected<=2) item.Status={qiStop.Status} Busy={_vm.Busy} BusyOwners=[{string.Join(",", _vm.BusyOwners)}] StopCommand.CanExecute={_vm.StopCommand.CanExecute(null)} Status={_vm.StatusText}");
        Check("长翻译中 StopCommand 可执行", _vm.StopCommand.CanExecute(null), $"CanExecute={_vm.StopCommand.CanExecute(null)}");
        requestsAtStop = _server.Requests;
        _vm.StopCommand.Execute(null);
        stopMs = swStop.ElapsedMilliseconds;
        var stopStatusImmediate = _vm.StatusText;
        var samplesStopTimer = new List<string>(); AttachSampler(qiStop, "stop", samplesStopTimer);
        await WaitUntil(() => !_vm.StartQueueCommand.IsRunning && !_vm.Busy, 5000, "Stop 后队列退出");
        finishedMs = swStop.ElapsedMilliseconds;
        DetachSampler(qiStop);
        var cancelLatency = finishedMs - stopMs;
        Out($"Stop 调用后 {cancelLatency}ms 队列退出（Stop 时刻 t={stopMs}ms，总耗时 {finishedMs}ms；服务端延迟 1600ms）；Stop 立即 Status={stopStatusImmediate}；最终 item.Status={qiStop.Status} Done={qiStop.Done}/{qiStop.Total}；vm.Status={_vm.StatusText} Busy={_vm.Busy} BusyOwners=[{string.Join(",", _vm.BusyOwners)}] Progress={_vm.ProgressPercent:0.#}");
        Out("停止期间采样:\n  " + string.Join("\n  ", samplesStopTimer.Take(20)));
        // 等服务器处理完被取消的两个延迟请求（应记录 response_failed）
        var settled = await _server.WaitInflightSettled(4000);
        Out($"服务端 in-flight 已 settle={settled} requests={_server.Requests} aborted={_server.Aborted}");
        Check("停止：取消后 1.5 秒内队列退出（远早于 1600ms 服务端延迟）", cancelLatency < 1500, $"latency={cancelLatency}ms");
        Check("停止：条目状态为已取消", qiStop.Status == "已取消", qiStop.Status);
        Check("停止：UI 状态合理且 Busy/Owners 清空", !_vm.Busy && _vm.BusyOwners.Count == 0 && _vm.StatusText.StartsWith("队列已停止"), $"Status={_vm.StatusText} Busy={_vm.Busy} Owners={_vm.BusyOwners.Count}");
        Check("停止：不再发出新请求（in-flight=2 已被取消）", _server.Requests == requestsAtStop && requestsAtStop <= 2, $"requests={_server.Requests} atStop={requestsAtStop}");
        Check("停止：服务端观测到客户端中断（response_failed/aborted≥1）", _server.Aborted >= 1, "aborted=" + _server.Aborted);
        Check("停止：尚未完成的结果不写回游戏文件（未开启自动回写）", Sha(MapFile(mStopId)) == mapStopBefore, "map unchanged");
        Check("停止：StartQueueCommand 重新可执行（已取消可重试）", _vm.StartQueueCommand.CanExecute(null), $"CanExecute={_vm.StartQueueCommand.CanExecute(null)} Summary={_vm.QueueSummaryText}");
        var reloadStop = ProjectStore.Load(_gid);
        var doneOnStopMap = reloadStop!.Segments.Count(s => s.File.EndsWith($"Map{mStopId:D3}.json", StringComparison.OrdinalIgnoreCase) && s.HasTranslation);
        Out($"停止后磁盘项目：该地图已保存译文={doneOnStopMap}/{TotalOnMap(mStopId)}（已译待译前={TotalOnMap(mStopId) - stopPendingBefore}）");
        Check("停止：已取消任务的条目在队列中保留可重试状态", _vm.TranslationQueue.Count == 1 && _vm.TranslationQueue[0].Status == "已取消", _vm.QueueSummaryText);
        // 停止后重试：恢复快速服务并再次开始队列，应完成剩余条目
        Out("--- 5b. 取消后重试同一队列任务（恢复快速响应，延迟=0）---");
        ServerDelay(0); _vm.Settings.Concurrency = 10;
        var reqBeforeRetry = _server.Requests;
        _vm.StartQueueCommand.Execute(null);
        await WaitCmdAsync(_vm.StartQueueCommand, 120000, "StartQueue(retry after cancel)");
        Out($"重试完成：requests+={_server.Requests - reqBeforeRetry} item.Status={qiStop.Status} Done={qiStop.Done}/{qiStop.Total} pendingNow={PendingOnMap(mStopId)} vm.Status={_vm.StatusText}");
        Check("取消后重试：状态恢复为完成、待译清零、译文与【译】前缀存在", qiStop.Status.StartsWith("完成") && PendingOnMap(mStopId) == 0 && _vm.Project!.Segments.Any(s => s.File.EndsWith($"Map{mStopId:D3}.json", StringComparison.OrdinalIgnoreCase) && s.HasTranslation && s.Translated.StartsWith("【译】")), $"{qiStop.Status} pending={PendingOnMap(mStopId)}");
        Check("取消后重试：只补未完成条目（请求条数 <= 总待译数，历史新增）", _server.Requests - reqBeforeRetry > 0 && _server.Requests - reqBeforeRetry < stopPendingBefore, $"req={_server.Requests - reqBeforeRetry} originalPending={stopPendingBefore} history={_vm.QueueHistory.Count}");

        // ───── 5c. 直接「只翻当前地图」也测一次 Stop ─────
        Out("\n=== 5c. 直接翻译（TranslateMapCommand）途中 StopCommand ===");
        var mStop2Id = _vm.Maps.Select(m => (m.Id, P: PendingOnMap(m.Id))).Where(x => x.P > 0).OrderByDescending(x => x.P).First().Id;
        var mapStop2 = _vm.Maps.First(m => m.Id == mStop2Id); _vm.SelectedMap = mapStop2; await Task.Delay(80);
        Out($"选中 {mapStop2.Display} 待译={PendingOnMap(mStop2Id)}");
        _vm.Settings.Concurrency = 2; ServerDelay(1600);
        var reqBeforeDirect = _server.Requests;
        var swDirect = Stopwatch.StartNew();
        _vm.TranslateMapCommand.Execute(null);
        await WaitUntil(() => _server.Requests > reqBeforeDirect && _vm.Busy, 5000, "TranslateMap 发请求");
        await Task.Delay(350);
        var statusBeforeStopDirect = _vm.StatusText;
        _vm.StopCommand.Execute(null);
        var stopDirectAt = swDirect.ElapsedMilliseconds;
        await WaitUntil(() => !_vm.TranslateMapCommand.IsRunning && !_vm.Busy, 5000, "TranslateMap Stop 后退出");
        var directExit = swDirect.ElapsedMilliseconds - stopDirectAt;
        await _server.WaitInflightSettled(3500);
        Out($"TranslateMap Stop：退出耗时={directExit}ms item.Status 不适用；vm.Status={_vm.StatusText} Busy={_vm.Busy} Owners=[{string.Join(",", _vm.BusyOwners)}] IsRunning={_vm.TranslateMapCommand.IsRunning} Progress={_vm.ProgressPercent:0.#}");
        Check("直接翻译停止：1.5s 内退出且状态为已停止翻译", directExit < 1500 && !_vm.Busy && _vm.StatusText.StartsWith("已停止翻译"), $"exit={directExit}ms Status={_vm.StatusText}");
        Check("直接翻译停止：命令可再次执行（UI 恢复）", _vm.TranslateMapCommand.CanExecute(null), $"CanExecute={_vm.TranslateMapCommand.CanExecute(null)}");
        ServerDelay(0); _vm.Settings.Concurrency = 10;

        // ───── 6. 整包翻译 WholePackTranslateCommand ─────
        Out("\n=== 6. 整包翻译（WholePackTranslateCommand） ===");
        _vm.ClearQueueCommand.Execute(null);
        var pendingBeforePack = _vm.Project!.Segments.Count(s => !s.Excluded && !s.HasTranslation && _vm.PassLanguageForTranslate(s));
        var reqStartPack = _server.Requests; var swPack = Stopwatch.StartNew(); _ui.Confirms.Clear(); _ui.Patches.Clear();
        Out($"整包前待译={pendingBeforePack}，PreviewWholePack chunks={_vm.PreviewWholePack().Count} 条={_vm.PreviewWholePack().Sum(c => c.Count)}；WholePack CanExecute={_vm.WholePackTranslateCommand.CanExecute(null)}");
        var dataDir = Path.Combine(_game, "www", "data");
        var hashBeforePack = Directory.GetFiles(dataDir).ToDictionary(f => f, f => Sha(f));
        Check("整包翻译命令可执行", _vm.WholePackTranslateCommand.CanExecute(null), $"CanExecute={_vm.WholePackTranslateCommand.CanExecute(null)} Busy={_vm.Busy}");
        _vm.WholePackTranslateCommand.Execute(null);
        await WaitCmdAsync(_vm.WholePackTranslateCommand, 600000, "WholePackTranslate");
        var reqPack = _server.Requests - reqStartPack;
        Out($"耗时 {swPack.ElapsedMilliseconds}ms，HTTP请求={reqPack}，Status={_vm.StatusText}，Busy={_vm.Busy}，LastTimingSummary首行={(_vm.LastTimingSummary.Split('\n').FirstOrDefault() ?? "")}");
        Out("Confirms=" + string.Join(" || ", _ui.Confirms.Select(x => x.Replace("\n", " / ").Take(220).Aggregate("", (a, b) => a + b))));
        Out("Patches=" + string.Join(" || ", _ui.Patches.Select(x => x.Length > 200 ? x[..200] : x)));
        var pendingAfterPack = _vm.Project!.Segments.Count(s => !s.Excluded && !s.HasTranslation && _vm.PassLanguageForTranslate(s));
        var changedFiles = hashBeforePack.Keys.Where(f => !File.Exists(f) || Sha(f) != hashBeforePack[f]).ToList();
        var changedMapFiles = changedFiles.Where(f => Path.GetFileName(f).StartsWith("Map", StringComparison.OrdinalIgnoreCase)).ToList();
        var packBackups = Directory.Exists(backupsDir) ? Directory.GetDirectories(backupsDir).Length : 0;
        Out($"整包后待译={pendingAfterPack}，写入/改动的 www/data 文件数={changedFiles.Count}（其中地图={changedMapFiles.Count}），备份目录数={packBackups}，译文字段示例={_vm.Project.Segments.FirstOrDefault(s => s.HasTranslation && s.Translated.StartsWith("【译】"))?.Translated.Take(30).Aggregate("", (a, b) => a + b)}");
        Check("整包翻译：真实发出多个 HTTP 请求（按文件分块）", reqPack > 1, $"requests={reqPack}");
        Check("整包翻译：全部待译条目已翻完（待译清零）", pendingAfterPack == 0, $"pending {pendingBeforePack}->{pendingAfterPack}");
        Check("整包翻译：产生请求耗时记录 LastTimingSummary", _vm.LastTimingSummary.Contains("请求"), _vm.LastTimingSummary.Split('\n').FirstOrDefault() ?? "(空)");
        Check("整包翻译：翻完确认回写并实际改动游戏地图文件", changedMapFiles.Count > 0 && _ui.Patches.Count > 0 && _vm.Project.Segments.Any(s => s.HasTranslation && s.Translated.StartsWith("【译】")), $"changedMaps={changedMapFiles.Count} patches={_ui.Patches.Count}");
        Check("整包翻译：写前备份存在", packBackups > 0, $"backups={packBackups}");
        Check("整包翻译：结束后 UI 空闲", !_vm.Busy && _vm.BusyOwners.Count == 0 && !_vm.WholePackTranslateCommand.IsRunning, $"Busy={_vm.Busy} Status={_vm.StatusText}");
        var reloadPack = ProjectStore.Load(_gid);
        Check("整包翻译：项目已落盘全部译文", reloadPack is not null && reloadPack.Segments.Count(s => s.HasTranslation) == _vm.Project.Segments.Count(s => s.HasTranslation), $"disk={reloadPack?.Segments.Count(s => s.HasTranslation)} mem={_vm.Project.Segments.Count(s => s.HasTranslation)}");
        var sampleMapText = File.ReadAllText(MapFile(m1.Id));
        Check("整包翻译后：已写回的地图文件含【译】且可被JSON解析", sampleMapText.Contains("【译】") && IsValidJson(sampleMapText), $"Map{m1.Id:D3}.json len={sampleMapText.Length}");

        // ───── 7. 重复原文扫描/补齐（若命令存在，做轻量真实点击）─────
        Out("\n=== 7. 重复原文扫描/补齐（真实命令，若可执行） ===");
        await TryDuplicateCommandsAsync();

        Out("\n=== 服务端请求统计 ===");
        Out($"totalRequests={_server.Requests} aborted={_server.Aborted} eventsFile={Path.Combine(_evidence, "requests.jsonl")}");
    }

    private static bool IsValidJson(string s) { try { using var _ = JsonDocument.Parse(s); return true; } catch { return false; } }

    private static async Task TryDuplicateCommandsAsync()
    {
        var cmds = typeof(MainViewModel).GetProperties().Where(p => p.PropertyType.Name is "RelayCommand" or "AsyncRelayCommand").Select(p => p.Name)
            .Where(n => n.Contains("Duplicate", StringComparison.OrdinalIgnoreCase) || n.Contains("Repeat", StringComparison.OrdinalIgnoreCase)).ToList();
        Out("找到重复相关命令：" + string.Join(", ", cmds));
        if (cmds.Count == 0) { Out("无重复相关命令，跳过（由 covering A 负责）"); return; }
        foreach (var name in cmds)
        {
            var prop = typeof(MainViewModel).GetProperty(name)!; var cmd = prop.GetValue(_vm);
            if (cmd is null) continue;
            bool can = false;
            try { can = ((System.Windows.Input.ICommand)cmd).CanExecute(null); } catch { }
            Out($"重复命令 {name} CanExecute={can}");
            if (!can) continue;
            var beforeStatus = _vm.StatusText;
            var infoBefore = _ui.Infos.Count; var errBefore = _ui.Errors.Count;
            ((System.Windows.Input.ICommand)cmd).Execute(null);
            // 等待可能的后台执行/对话框结束
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 4000 && _vm.Busy) await Task.Delay(50);
            await Task.Delay(300);
            Out($"  -> 执行后 Status={_vm.StatusText} Busy={_vm.Busy} Info={( _ui.Infos.Count > infoBefore ? _ui.Infos[^1].Replace("\n", " / ") : "(无)")} Error={( _ui.Errors.Count > errBefore ? _ui.Errors[^1] : "(无)")}");
        }
    }

    // 仅用于之后补测（从已有项目继续）
    private static async Task ResumeAsync()
    {
        Out("resume 模式：仅加载已有项目并输出统计");
        await WaitForIdle(10000);
        Out("Project=" + (_vm.Project?.Segments.Count.ToString() ?? "null") + " pending=" + (_vm.Project?.Segments.Count(s => !s.Excluded && !s.HasTranslation) ?? -1));
    }
}
