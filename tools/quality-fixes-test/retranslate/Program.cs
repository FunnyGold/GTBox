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
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.RetranslateTest;

internal sealed class TestUi : IUiService
{
    public bool ConfirmResult = true;
    public int ConfirmCalls;
    public readonly List<string> Confirms = new();
    public readonly List<string> Infos = new();
    public readonly List<string> Errors = new();
    public string? PickFile(string filter, string title) => null;
    public string? PickFolder(string title) => null;
    public string? SaveFile(string filter, string defaultName, string title) => null;
    public bool Confirm(string message, string title = "确认")
    {
        ConfirmCalls++;
        lock (Confirms) Confirms.Add(message);
        return ConfirmResult;
    }
    public void Info(string message) { lock (Infos) Infos.Add(message); }
    public void Error(string message) { lock (Errors) Errors.Add(message); }
    public void OpenFolder(string path) { }
    public void OpenUrl(string url) { }
}

internal sealed class FakeReply
{
    public int Status = 200;
    public string Body = "";
    public int DelayMs;
}

/// <summary>仅回环 127.0.0.1 的假 OpenAI Chat Completions 服务（不访问外网/真实数据）。</summary>
internal sealed class FakeOpenAiServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly object _sync = new();
    private readonly List<string> _allTexts = new();
    private int _seq;
    public readonly int Port;
    public Func<int, List<string>, Task<FakeReply>>? Handler;

    public int Requests => Volatile.Read(ref _seq);
    public List<string> AllTexts { get { lock (_allTexts) return _allTexts.ToList(); } }

    public FakeOpenAiServer(int port)
    {
        Port = port;
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
    }
    public void Start() { _listener.Start(); _ = AcceptLoop(); }
    public void Reset()
    {
        Interlocked.Exchange(ref _seq, 0);
        lock (_allTexts) _allTexts.Clear();
        Handler = null;
    }
    public void Dispose()
    {
        try { _shutdown.Cancel(); _listener.Stop(); _listener.Close(); } catch { }
    }

    public static FakeReply DefaultReply(List<string> texts)
        => new() { Status = 200, Body = ChatBody(texts.Select(t => "【新译】" + t).ToList(), texts.Count) };

    public static FakeReply ErrorReply(int status, string message)
        => new() { Status = status, Body = new JsonObject { ["error"] = new JsonObject { ["message"] = message, ["type"] = "fake_error" } }.ToJsonString() };

    public static string ChatBody(IReadOnlyList<string> translated, int count)
    {
        var content = JsonSerializer.Serialize(translated);
        var prompt = 100 + count * 10;
        var completion = 50 + count * 5;
        var payload = new JsonObject
        {
            ["id"] = "fake-rt", ["object"] = "chat.completion", ["model"] = "fake-local-model",
            ["choices"] = new JsonArray
            {
                new JsonObject
                {
                    ["index"] = 0,
                    ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = content },
                    ["finish_reason"] = "stop"
                }
            },
            ["usage"] = new JsonObject
            {
                ["prompt_tokens"] = prompt, ["completion_tokens"] = completion, ["total_tokens"] = prompt + completion
            }
        };
        return payload.ToJsonString();
    }

    private async Task AcceptLoop()
    {
        while (!_shutdown.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync(); } catch { break; }
            _ = Task.Run(() => HandleAsync(ctx));
        }
    }

    private async Task HandleAsync(HttpListenerContext ctx)
    {
        var req = ctx.Request; var resp = ctx.Response;
        var seq = Interlocked.Increment(ref _seq);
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
                    if (start <= end)
                    {
                        var arr = JsonNode.Parse(userText[start..(end + 1)]) as JsonArray;
                        texts = arr?.Select(n => n?.GetValue<string>() ?? "").ToList();
                    }
                }
            }
        }
        catch { }

        if (texts is null)
        {
            try
            {
                var e = Encoding.UTF8.GetBytes("{\"error\":\"no texts\"}");
                resp.StatusCode = 400; resp.ContentType = "application/json; charset=utf-8";
                resp.ContentLength64 = e.Length; await resp.OutputStream.WriteAsync(e); resp.Close();
            }
            catch { try { resp.Abort(); } catch { } }
            return;
        }

        lock (_allTexts) _allTexts.AddRange(texts);
        FakeReply reply;
        try
        {
            var handler = Handler;
            reply = handler is null ? DefaultReply(texts) : await handler(seq, texts);
        }
        catch (Exception ex)
        {
            reply = ErrorReply(500, "fake handler error: " + ex.Message);
        }
        try
        {
            if (reply.DelayMs > 0) await Task.Delay(reply.DelayMs, _shutdown.Token);
            var bytes = Encoding.UTF8.GetBytes(reply.Body);
            resp.StatusCode = reply.Status;
            resp.ContentType = "application/json; charset=utf-8";
            resp.ContentLength64 = bytes.Length;
            await resp.OutputStream.WriteAsync(bytes);
            resp.Close();
        }
        catch { try { resp.Abort(); } catch { } }
    }
}

internal static class Program
{
    private static readonly List<string> Report = new();
    private static readonly List<string> Failures = new();
    private static int _pass, _fail;
    private static string _root = "";
    private static FakeOpenAiServer _server = null!;
    private static Dispatcher _uiDispatcher = null!;
    private static readonly JsonSerializerOptions JIndented = new()
    {
        WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    [STAThread]
    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        _root = Path.Combine(Path.GetTempPath(), "gtbox-retranslate-" + Environment.ProcessId + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable("GTBOX_DATA_DIR", _root);
        AppPaths.Initialize(_root);
        _server = new FakeOpenAiServer(FreePort());
        _server.Start();
        _uiDispatcher = Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(_uiDispatcher));

        Out("翻译中心「重新翻译」后端 Release 隔离 harness  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        Out("隔离数据目录：" + AppPaths.DataDir + "；仅回环 127.0.0.1:" + _server.Port + " 假 Provider；不启动 GUI/不访问外网。");
        Out("");

        _uiDispatcher.InvokeAsync(async () =>
        {
            try { await RunAllAsync(); }
            catch (Exception ex) { Check("harness 未捕获异常", false, ex.ToString()); }
            finally
            {
                try { _server.Dispose(); } catch { }
                _uiDispatcher.InvokeShutdown();
            }
        });
        Dispatcher.Run();

        Out("");
        Out($"汇总：PASS {_pass} / FAIL {_fail}（共 {_pass + _fail} 项）");
        if (_fail > 0)
        {
            Out("失败项：");
            foreach (var f in Failures) Out("  - " + f);
        }
        try
        {
            var repo = FindRepoRoot();
            if (repo is not null)
                File.WriteAllText(Path.Combine(repo, "tools", "quality-fixes-test", "retranslate", "results.txt"),
                    string.Join(Environment.NewLine, Report) + Environment.NewLine, new UTF8Encoding(false));
        }
        catch { }
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch { }
        return _fail == 0 ? 0 : 1;
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        var p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p;
    }

    private static void Out(string s) { Console.WriteLine(s); lock (Report) Report.Add(s); }

    private static void Check(string name, bool ok, string detail = "")
    {
        if (ok) { _pass++; Out($"[PASS] {name}" + (detail.Length > 0 ? " | " + detail : "")); }
        else { _fail++; Failures.Add(name); Out($"[FAIL] {name}" + (detail.Length > 0 ? " | " + detail : "")); }
    }

    private static void Section(string title) { Out(""); Out("== " + title + " =="); }

    private static string? FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "GTBox.slnx"))) return dir.FullName;
            dir = dir.Parent;
        }
        return null;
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

    private static async Task WaitForIdleAsync(MainViewModel vm, int timeoutMs = 8000)
    {
        var sw = Stopwatch.StartNew();
        long quiet = 0;
        while (true)
        {
            if (!vm.Busy) { quiet += 20; if (quiet >= 180) return; } else quiet = 0;
            if (sw.ElapsedMilliseconds > timeoutMs) throw new TimeoutException("等待空闲超时");
            await Task.Delay(20);
        }
    }

    private static Segment Seg(string id, string original, string translated = "", bool excluded = false)
        => new()
        {
            Id = id, File = "data/story.txt", Locator = id, Original = original,
            Translated = translated, Kind = "message", Excluded = excluded
        };

    private static AppSettings NewSettings(bool cache, int batchOverride = 10, int concurrency = 1, long budget = 0)
    {
        var s = AppSettings.CreateDefault();
        s.ProviderId = "openai";
        s.SourceLang = "ja"; s.TargetLang = "zh-CN";
        s.Concurrency = concurrency; s.BatchOverride = batchOverride; s.TimeoutSeconds = 15; s.RetryCount = 0;
        s.ContextScope = "off";
        s.UseGlossary = false; s.GlossaryEnforce = false; s.CacheEnabled = cache; s.ProtectControlCodes = false;
        s.UpdateAutoCheck = false; s.UpdateFeedUrl = "";
        s.AutoScanGlossary = false; s.AutoApplyAfterQueue = false;
        s.UsagePromptTokensTotal = 0; s.UsageCompletionTokensTotal = 0; s.UsageRequestsTotal = 0; s.UsageBudgetTokens = budget;
        s.FallbackProviderIds = new List<string>(); s.FallbackAllowPaidProviders = false;
        var o = s.GetProvider("openai");
        o.Enabled = true; o.ApiKey = "sk-local-fake-not-a-secret"; o.BaseUrl = $"http://127.0.0.1:{_server.Port}/v1";
        o.Model = "fake-local-model"; o.MaxCharsPerRequest = 4000; o.RequestsPerSecond = 100; o.MaxTokens = 1024;
        o.PromptPricePerMillion = 0; o.CompletionPricePerMillion = 0;
        return s;
    }

    private static void SaveFixture(string gameId, TranslationProject project, AppSettings settings)
    {
        Directory.CreateDirectory(AppPaths.ProjectsDir);
        var gameDir = Path.Combine(_root, "games", gameId);
        Directory.CreateDirectory(Path.Combine(gameDir, "data"));
        File.WriteAllText(Path.Combine(gameDir, "game.exe"), "MZ-FAKE-EXE");
        if (!ProjectStore.Save(project)) throw new InvalidOperationException("fixture 项目写入失败：" + gameId);
        var game = new GameEntry
        {
            Id = gameId, Title = "RT " + gameId, EngineId = "generic", EngineName = "通用文本",
            RootDir = gameDir, ExePath = Path.Combine(gameDir, "game.exe"),
            AddedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds()
        };
        File.WriteAllText(AppPaths.LibraryFile, JsonSerializer.Serialize(new List<GameEntry> { game }, JIndented), new UTF8Encoding(false));
        SettingsStore.Save(settings);
    }

    private static TranslationProject MakeProject(string gameId, params Segment[] segments)
        => new()
        {
            GameId = gameId, GameTitle = "RT " + gameId, EngineId = "generic",
            SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "openai",
            CreatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds(),
            UpdatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds(),
            Segments = segments.ToList()
        };

    private static async Task<(MainViewModel Vm, TestUi Ui)> OpenVmAsync(string gameId)
    {
        var ui = new TestUi();
        var vm = new MainViewModel(ui);
        var game = vm.Games.FirstOrDefault(g => g.Id == gameId)
                   ?? throw new InvalidOperationException("隔离库找不到游戏：" + gameId);
        vm.SelectedGame = game;
        await WaitUntil(() => vm.Project is not null && vm.Project.GameId == gameId, 10000, "项目加载");
        await WaitForIdleAsync(vm);
        return (vm, ui);
    }

    private static Segment Live(MainViewModel vm, string id)
        => vm.Project?.Segments.FirstOrDefault(s => s.Id == id) ?? throw new InvalidOperationException("找不到段：" + id);

    private static bool FieldsEqual(Segment a, Segment b)
        => a.Translated == b.Translated && a.Failed == b.Failed && a.Error == b.Error && a.Excluded == b.Excluded;

    private static bool SameMemoryDisk(MainViewModel vm, out string detail)
    {
        var disk = ProjectStore.Load(vm.Project!.GameId);
        if (disk is null) { detail = "磁盘项目为 null"; return false; }
        if (disk.Segments.Count != vm.Project.Segments.Count) { detail = $"条数 {disk.Segments.Count}/{vm.Project.Segments.Count}"; return false; }
        var diffs = new List<string>();
        for (int i = 0; i < disk.Segments.Count; i++)
            if (!FieldsEqual(vm.Project.Segments[i], disk.Segments[i]))
                diffs.Add($"{vm.Project.Segments[i].Id}: mem({vm.Project.Segments[i].Translated}/{vm.Project.Segments[i].Failed}) disk({disk.Segments[i].Translated}/{disk.Segments[i].Failed})");
        detail = diffs.Count == 0 ? "内存与磁盘逐字段一致" : string.Join(" ; ", diffs);
        return diffs.Count == 0;
    }

    private static Dictionary<string, string> ReadDiskCache()
    {
        try
        {
            if (!File.Exists(AppPaths.CacheFile)) return new();
            return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(AppPaths.CacheFile, Encoding.UTF8)) ?? new();
        }
        catch { return new(); }
    }

    private static async Task RunAllAsync()
    {
        await TestSuccessBypassCacheAndTmAsync();
        await TestScopeCancelBusyAsync();
        await TestProviderFailureRestoresOldAsync();
        await TestStopPartialRestoreAsync();
        await TestBudgetStopRestoresOldAsync();
        await TestClearSaveFailureConflictAsync();
        await TestDefaultServiceBehaviorRegressionAsync();
    }

    // ───────── A. 成功重译 + 绕过旧缓存/旧TM + 其他条目与人工TM不变 + 备份/摘要/磁盘 ─────────
    private static async Task TestSuccessBypassCacheAndTmAsync()
    {
        Section("A. 成功重译：只重译范围内已译条目、绕过旧 cache/旧 TM、其他不变、备份/摘要/磁盘一致");
        _server.Reset();
        _server.Handler = (_, texts) => Task.FromResult(FakeOpenAiServer.DefaultReply(texts));
        var gameId = "rt-success";
        var s1 = Seg("s1", "原文A-缓存命中", "旧译A");
        var s2 = Seg("s2", "原文B-TM命中", "旧译B");
        var s3 = Seg("s3", "原文C-普通", "旧译C");
        var s4 = Seg("s4", "原文D-未译", "");
        var s5 = Seg("s5", "原文E-已排除", "旧译E", excluded: true);
        var s6 = Seg("s6", "原文F-范围外", "旧译F");
        var project = MakeProject(gameId, s1, s2, s3, s4, s5, s6);
        SaveFixture(gameId, project, NewSettings(cache: true, batchOverride: 10));

        var tmSeed = new TranslationMemoryEntry
        {
            Original = s2.Original, Translated = "【旧人工TM错译】", SourceLang = "ja", TargetLang = "zh-CN",
            GameId = gameId, GameTitle = project.GameTitle
        };
        TranslationMemoryStore.Shared.Merge(new[] { tmSeed });
        var (vm, ui) = await OpenVmAsync(gameId);

        var a = Live(vm, "s1"); var b = Live(vm, "s2"); var c = Live(vm, "s3");
        var d = Live(vm, "s4"); var e = Live(vm, "s5"); var f = Live(vm, "s6");
        var keyA = TranslationCache.Key("openai", "ja", "zh-CN", "none", a.Original);
        var keyB = TranslationCache.Key("openai", "ja", "zh-CN", "none", b.Original);
        var keyC = TranslationCache.Key("openai", "ja", "zh-CN", "none", c.Original);
        vm.Cache.Set(keyA, "【旧机翻缓存错译】");
        vm.Cache.Save(force: true);
        var diskBefore = File.ReadAllText(ProjectStore.PathFor(gameId), Encoding.UTF8);
        var foreign = Seg("foreign-1", "外部原文", "旧外译");
        var requested = new List<Segment> { a, b, c, d, e, a, foreign };

        await vm.RetranslateSegmentsAsync(requested, "当前筛选范围");

        Check("A1 只弹一次 Ui.Confirm，且文案包含范围/条数/备份/保存旧快照/跳过旧TM与机翻缓存/消耗额度",
            ui.ConfirmCalls == 1 &&
            ui.Confirms[0].Contains("当前筛选范围") && ui.Confirms[0].Contains("3 条") &&
            ui.Confirms[0].Contains(".bak-retranslate-") && ui.Confirms[0].Contains("旧译文") &&
            ui.Confirms[0].Contains("跳过旧翻译记忆（TM）与旧机翻缓存") && ui.Confirms[0].Contains("消耗翻译额度") &&
            ui.Confirms[0].Contains("其他条目不动"),
            $"confirms={ui.ConfirmCalls}; msgLen={ui.Confirms.FirstOrDefault()?.Length}");
        Check("A2 三条目标均被 Provider 重译为新译文且 Failed=false/Error 空",
            a.Translated == "【新译】原文A-缓存命中" && !a.Failed && a.Error == "" &&
            b.Translated == "【新译】原文B-TM命中" && !b.Failed && b.Error == "" &&
            c.Translated == "【新译】原文C-普通" && !c.Failed && c.Error == "",
            $"a={a.Translated}; b={b.Translated}; c={c.Translated}");
        var sent = _server.AllTexts;
        Check("A3 旧机翻缓存与旧人工 TM 均被绕过：请求体确实包含 A（旧cache）与 B（旧TM）且包含 C，仅 3 条",
            _server.Requests >= 1 &&
            sent.Contains(a.Original) && sent.Contains(b.Original) && sent.Contains(c.Original) &&
            sent.Count == 3 &&
            !sent.Contains(d.Original) && !sent.Contains(e.Original) && !sent.Contains(f.Original) && !sent.Contains(foreign.Original),
            $"requests={_server.Requests}; texts=[{string.Join(" | ", sent)}]");
        Check("A4 非目标逐字段不变：未译/排除(仍排除)/范围外/外部对象 均未被修改",
            d.Translated == "" && !d.Failed && d.Error == "" &&
            e.Translated == "旧译E" && e.Excluded && !e.Failed && e.Error == "" &&
            f.Translated == "旧译F" && !f.Failed && f.Error == "" &&
            foreign.Translated == "旧外译" && !foreign.Failed && foreign.Error == "",
            $"d='{d.Translated}'; e='{e.Translated}'/excluded={e.Excluded}; f='{f.Translated}'; foreign='{foreign.Translated}'");
        var tmAfter = TranslationMemoryStore.Shared.Find(gameId, "ja", "zh-CN", s2.Original);
        Check("A5 人工 TM 未被改写/删除：仍为预置错译；A/C 未被写入人工 TM",
            tmAfter is not null && tmAfter.Translated == "【旧人工TM错译】" &&
            TranslationMemoryStore.Shared.Find(gameId, "ja", "zh-CN", s1.Original) is null &&
            TranslationMemoryStore.Shared.Find(gameId, "ja", "zh-CN", s3.Original) is null,
            $"tmB={tmAfter?.Translated}");
        vm.Cache.TryGet(keyA, out var cacheA); vm.Cache.TryGet(keyB, out var cacheB); vm.Cache.TryGet(keyC, out var cacheC);
        var diskCache = ReadDiskCache();
        Check("A6 成功译文照常写入机翻缓存并覆盖旧键（内存与磁盘缓存均为新译）",
            cacheA == a.Translated && cacheB == b.Translated && cacheC == c.Translated &&
            diskCache.TryGetValue(keyA, out var dcA) && dcA == a.Translated &&
            diskCache.TryGetValue(keyB, out var dcB) && dcB == b.Translated &&
            diskCache.TryGetValue(keyC, out var dcC) && dcC == c.Translated,
            $"memA={cacheA}; diskA={diskCache.GetValueOrDefault(keyA)}");
        Check("A7 统计保留：eligible=3、skipped=4（未译 1/排除 1/重复 1/外部 1）",
            vm.LastRetranslateEligibleCount == 3 && vm.LastRetranslateSkippedCount == 4 && vm.LastRetranslateOutcome == "completed",
            $"eligible={vm.LastRetranslateEligibleCount}; skipped={vm.LastRetranslateSkippedCount}; outcome={vm.LastRetranslateOutcome}");
        var backups = Directory.GetFiles(AppPaths.ProjectsDir, gameId + ".project.json.bak-retranslate-*");
        Check("A8 生成 .bak-retranslate-yyyyMMdd-HHmmss 备份，内容等于重译前磁盘字节；得到备份名",
            backups.Length == 1 &&
            vm.LastRetranslateBackupFileName == Path.GetFileName(backups[0]) &&
            File.ReadAllText(backups[0], Encoding.UTF8) == diskBefore &&
            System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(backups[0]), @"\.bak-retranslate-\d{8}-\d{6}$"),
            backups.Length == 0 ? "无备份" : Path.GetFileName(backups[0]));
        var backupName = vm.LastRetranslateBackupFileName;
        Check("A9 汇总含完成/新译数/保留数/备份名，StatusText 与 Ui.Info 一致",
            vm.StatusText.Contains("重新翻译完成") && vm.StatusText.Contains("新译 3 条") && vm.StatusText.Contains("保留旧译文 0 条") &&
            vm.StatusText.Contains("新译已保存") && vm.StatusText.Contains("备份：" + backupName) &&
            ui.Infos.Count > 0 && ui.Infos[^1] == vm.StatusText && ui.Errors.Count == 0,
            $"status={vm.StatusText}; infos={ui.Infos.Count}; errors={ui.Errors.Count}");
        Check("A10 usage 记账保留：本轮 token 已累加到 Settings 账本",
            vm.Settings.UsagePromptTokensTotal > 0 && vm.Settings.UsageCompletionTokensTotal > 0 && vm.Settings.UsageRequestsTotal > 0,
            $"prompt={vm.Settings.UsagePromptTokensTotal}; completion={vm.Settings.UsageCompletionTokensTotal}; requests={vm.Settings.UsageRequestsTotal}");
        var flushOk = await ProjectSaveQueue.FlushAsync(gameId);
        var sameDisk = SameMemoryDisk(vm, out var detail);
        Check("A11 磁盘项目与内存逐字段一致（新译/未译/排除/范围外）且队列落盘成功",
            flushOk && sameDisk, detail + $"; flush={flushOk}");
    }

    // ───────── B. 范围过滤 + 空范围 + 取消确认 + Busy ─────────
    private static async Task TestScopeCancelBusyAsync()
    {
        Section("B. 范围过滤（无已译/空范围）、取消确认不改任何东西、Busy 拒绝");
        _server.Reset();
        _server.Handler = (_, texts) => Task.FromResult(FakeOpenAiServer.DefaultReply(texts));
        var gameId = "rt-filter";
        var project = MakeProject(gameId,
            Seg("a1", "原文A-已译", "已译1"),
            Seg("a2", "原文B-未译", ""),
            Seg("a3", "原文C-排除", "旧排除", excluded: true),
            Seg("a4", "原文D-范围外", "旧范围外"));
        SaveFixture(gameId, project, NewSettings(cache: false, batchOverride: 10));
        var (vm, ui) = await OpenVmAsync(gameId);
        var a1 = Live(vm, "a1"); var a2 = Live(vm, "a2"); var a3 = Live(vm, "a3"); var a4 = Live(vm, "a4");
        var diskBefore = File.ReadAllText(ProjectStore.PathFor(gameId), Encoding.UTF8);
        var foreign = Seg("foreign-2", "外部原文", "旧外译");

        await vm.RetranslateSegmentsAsync(new List<Segment> { a2, a3, foreign }, "无效范围");
        Check("B1 无已译条目（仅未译/排除/外部）：不弹确认、不调 Provider、记录 eligible=0/skipped=3、Ui.Info 提示",
            ui.ConfirmCalls == 0 && _server.Requests == 0 && vm.LastRetranslateOutcome == "no-eligible" &&
            vm.LastRetranslateEligibleCount == 0 && vm.LastRetranslateSkippedCount == 3 &&
            ui.Infos.Count > 0 && ui.Infos[^1].Contains("无效范围") && ui.Infos[^1].Contains("没有可重新翻译的已译条目"),
            $"confirms={ui.ConfirmCalls}; req={_server.Requests}; eligible={vm.LastRetranslateEligibleCount}; skipped={vm.LastRetranslateSkippedCount}");

        var confirmBeforeEmpty = ui.ConfirmCalls;
        await vm.RetranslateSegmentsAsync(new List<Segment>(), "空范围");
        Check("B2 空范围：不弹确认、不调 Provider、outcome=empty、提示无已译条目",
            ui.ConfirmCalls == confirmBeforeEmpty && _server.Requests == 0 && vm.LastRetranslateOutcome == "empty" &&
            ui.Infos.Count > 0 && ui.Infos[^1].Contains("空范围") && ui.Infos[^1].Contains("没有可重新翻译的已译条目"),
            $"outcome={vm.LastRetranslateOutcome}");

        ui.ConfirmResult = false;
        var confirmBeforeCancel = ui.ConfirmCalls;
        await vm.RetranslateSegmentsAsync(new List<Segment> { a1 }, "取消范围");
        Check("B3 用户确认取消：恰好一次确认（含范围）、不调 Provider、无备份、内存/磁盘不变",
            ui.ConfirmCalls == confirmBeforeCancel + 1 && ui.Confirms[^1].Contains("取消范围") && _server.Requests == 0 &&
            vm.LastRetranslateOutcome == "canceled-confirm" &&
            a1.Translated == "已译1" && a2.Translated == "" && a3.Translated == "旧排除" && a4.Translated == "旧范围外" &&
            File.ReadAllText(ProjectStore.PathFor(gameId), Encoding.UTF8) == diskBefore &&
            Directory.GetFiles(AppPaths.ProjectsDir, gameId + ".project.json.bak-retranslate-*").Length == 0,
            $"outcome={vm.LastRetranslateOutcome}; confirms={ui.ConfirmCalls}; req={_server.Requests}");
        ui.ConfirmResult = true;

        using (vm.AcquireBusy("测试占忙"))
        {
            var confirmBeforeBusy = ui.ConfirmCalls;
            await vm.RetranslateSegmentsAsync(new List<Segment> { a1 }, "忙碌范围");
            Check("B4 Busy 时直接 Ui.Info 返回：不弹确认、不调 Provider、不改条目",
                vm.Busy && ui.ConfirmCalls == confirmBeforeBusy && _server.Requests == 0 &&
                ui.Infos.Count > 0 && ui.Infos[^1].Contains("当前有任务正在进行") && a1.Translated == "已译1",
                $"info={ui.Infos.LastOrDefault()}");
        }
        await WaitForIdleAsync(vm);
        Check("B5 释放 Busy 租约后恢复空闲、无错误；范围外/排除条目始终未动",
            !vm.Busy && ui.Errors.Count == 0 && a3.Excluded && a3.Translated == "旧排除" && a4.Translated == "旧范围外",
            $"busy={vm.Busy}; errors={ui.Errors.Count}");
    }

    // ───────── C. Provider 失败：旧译文恢复 + 本次 Failed/Error 保留 + 磁盘/备份 ─────────
    private static async Task TestProviderFailureRestoresOldAsync()
    {
        Section("C. Provider 失败：部分成功保留新译，失败项恢复旧译文且保留本次 Failed/Error，磁盘一致");
        _server.Reset();
        _server.Handler = (n, texts) => Task.FromResult(n == 1
            ? FakeOpenAiServer.DefaultReply(texts)
            : FakeOpenAiServer.ErrorReply(500, "FAKE_PROVIDER_DOWN"));
        var gameId = "rt-fail";
        var project = MakeProject(gameId,
            Seg("f1", "原文1-成功", "旧译1"),
            Seg("f2", "原文2-失败", "旧译2"),
            Seg("f3", "原文3-失败", "旧译3"),
            Seg("f4", "原文4-范围外", "旧译4"));
        SaveFixture(gameId, project, NewSettings(cache: false, batchOverride: 1, concurrency: 1));
        var (vm, ui) = await OpenVmAsync(gameId);
        var f1 = Live(vm, "f1"); var f2 = Live(vm, "f2"); var f3 = Live(vm, "f3"); var f4 = Live(vm, "f4");
        var diskBefore = File.ReadAllText(ProjectStore.PathFor(gameId), Encoding.UTF8);

        await vm.RetranslateSegmentsAsync(new List<Segment> { f1, f2, f3 }, "失败恢复范围");

        Check("C1 三条均实际请求 Provider（每批 1 条、顺序执行），确认一次",
            _server.Requests == 3 && ui.ConfirmCalls == 1 && _server.AllTexts.Count == 3,
            $"requests={_server.Requests}; confirms={ui.ConfirmCalls}");
        Check("C2 成功项 f1 保留新译；失败项 f2/f3 恢复旧译文，同时保留本次 Failed=true 与非空 Error（含 HTTP 500/FAKE_PROVIDER_DOWN）",
            f1.Translated == "【新译】原文1-成功" && !f1.Failed && f1.Error == "" &&
            f2.Translated == "旧译2" && f2.Failed && f2.Error.Contains("HTTP 500") && f2.Error.Contains("FAKE_PROVIDER_DOWN") &&
            f3.Translated == "旧译3" && f3.Failed && f3.Error.Contains("HTTP 500") && f3.Error.Contains("FAKE_PROVIDER_DOWN"),
            $"f2=({f2.Translated}/{f2.Failed}/{f2.Error.Replace('\n', ' ')[..Math.Min(60, f2.Error.Length)]}); f3=({f3.Translated}/{f3.Failed})");
        Check("C3 非目标 f4 逐字段不变（旧译4/Failed=false/Error 空）",
            f4.Translated == "旧译4" && !f4.Failed && f4.Error == "", $"f4={f4.Translated}/{f4.Failed}");
        var flushOk = await ProjectSaveQueue.FlushAsync(gameId);
        var disk = ProjectStore.Load(gameId)!;
        var sameDisk = SameMemoryDisk(vm, out var detailC);
        Check("C4 磁盘与内存一致：f1 新译；f2/f3 旧译+Failed+Error；f4 不变；Flush 成功",
            flushOk && sameDisk &&
            disk.Segments.Single(s => s.Id == "f2").Translated == "旧译2" && disk.Segments.Single(s => s.Id == "f2").Failed &&
            disk.Segments.Single(s => s.Id == "f3").Translated == "旧译3" && disk.Segments.Single(s => s.Id == "f3").Failed &&
            disk.Segments.Single(s => s.Id == "f4").Translated == "旧译4",
            detailC + $"; flush={flushOk}");
        var backups = Directory.GetFiles(AppPaths.ProjectsDir, gameId + ".project.json.bak-retranslate-*");
        Check("C5 失败路径同样保留备份且内容为重译前磁盘；汇总含新译 1 / 保留 2 / 本次失败 2 / 恢复已保存 / 备份名",
            backups.Length == 1 && File.ReadAllText(backups[0], Encoding.UTF8) == diskBefore &&
            vm.LastRetranslateOutcome == "partial" &&
            vm.StatusText.Contains("部分未完成项已恢复旧译文") && vm.StatusText.Contains("新译 1 条") &&
            vm.StatusText.Contains("保留旧译文 2 条") && vm.StatusText.Contains("本次失败 2 条") &&
            vm.StatusText.Contains("条目失败") && vm.StatusText.Contains("旧译文已恢复并保存") &&
            vm.StatusText.Contains("备份：" + vm.LastRetranslateBackupFileName) &&
            ui.Infos.Any(i => i.Contains("保留旧译文 2 条")) && ui.Errors.Count == 0,
            $"outcome={vm.LastRetranslateOutcome}; status={vm.StatusText}");
    }

    // ───────── D. 停止/取消：已完成项保留新译，未完成项恢复旧译且不标失败，磁盘一致 ─────────
    private static async Task TestStopPartialRestoreAsync()
    {
        Section("D. 停止/取消：已完成项保留新译，未尝试/未完成项恢复旧译文且不标失败，磁盘一致");
        _server.Reset();
        var gameId = "rt-cancel";
        var project = MakeProject(gameId,
            Seg("c1", "原文1-先成功", "旧译1"),
            Seg("c2", "原文2-请求中停止", "旧译2"),
            Seg("c3", "原文3-未尝试", "旧译3"));
        SaveFixture(gameId, project, NewSettings(cache: false, batchOverride: 1, concurrency: 1));
        var (vm, ui) = await OpenVmAsync(gameId);
        var c1 = Live(vm, "c1"); var c2 = Live(vm, "c2"); var c3 = Live(vm, "c3");
        var diskBefore = File.ReadAllText(ProjectStore.PathFor(gameId), Encoding.UTF8);

        _server.Handler = async (n, texts) =>
        {
            if (n == 1) return FakeOpenAiServer.DefaultReply(texts);
            if (n == 2)
            {
                _uiDispatcher.BeginInvoke(new Action(() =>
                {
                    if (vm.StopCommand.CanExecute(null)) vm.StopCommand.Execute(null);
                }));
                return new FakeReply { DelayMs = 800, Body = FakeOpenAiServer.ChatBody(new[] { "【迟到新译】" + texts[0] }, texts.Count) };
            }
            return FakeOpenAiServer.DefaultReply(texts);
        };

        await vm.RetranslateSegmentsAsync(new List<Segment> { c1, c2, c3 }, "取消部分范围");

        Check("D1 第一个请求成功、第二个请求在途时收到 Stop；第三个未发出",
            _server.Requests == 2 && c1.Translated == "【新译】原文1-先成功" && !c1.Failed && c1.Error == "" &&
            ui.ConfirmCalls == 1,
            $"requests={_server.Requests}; c1={c1.Translated}; confirms={ui.ConfirmCalls}");
        Check("D2 取消时：未完成项 c2/c3 恢复旧译文、Failed/Error 恢复旧状态（false/空，不把取消标成失败）",
            c2.Translated == "旧译2" && !c2.Failed && c2.Error == "" &&
            c3.Translated == "旧译3" && !c3.Failed && c3.Error == "",
            $"c2=({c2.Translated}/{c2.Failed}/'{c2.Error}'); c3=({c3.Translated}/{c3.Failed}/'{c3.Error}')");
        var flushOk = await ProjectSaveQueue.FlushAsync(gameId);
        var sameDisk = SameMemoryDisk(vm, out var detailD);
        Check("D3 磁盘与内存一致：c1 新译、c2/c3 旧译且不失败；Flush 成功",
            flushOk && sameDisk &&
            ProjectStore.Load(gameId)!.Segments.Single(s => s.Id == "c2").Translated == "旧译2" &&
            ProjectStore.Load(gameId)!.Segments.Single(s => s.Id == "c3").Translated == "旧译3",
            detailD + $"; flush={flushOk}");
        var backups = Directory.GetFiles(AppPaths.ProjectsDir, gameId + ".project.json.bak-retranslate-*");
        Check("D4 汇总为已停止（已取消，已完成部分保留）：新译 1 / 保留 2 / 旧译文已恢复并保存 / 备份名；Ui.Errors 为空",
            backups.Length == 1 && File.ReadAllText(backups[0], Encoding.UTF8) == diskBefore &&
            vm.LastRetranslateOutcome == "canceled" &&
            vm.StatusText.Contains("已取消，已完成部分保留") && vm.StatusText.Contains("新译 1 条") &&
            vm.StatusText.Contains("保留旧译文 2 条") && vm.StatusText.Contains("已取消/停止翻译") &&
            vm.StatusText.Contains("旧译文已恢复并保存") &&
            vm.StatusText.Contains("备份：" + vm.LastRetranslateBackupFileName) &&
            ui.Infos.Count > 0 && ui.Infos[^1] == vm.StatusText && ui.Errors.Count == 0,
            $"outcome={vm.LastRetranslateOutcome}; status={vm.StatusText}");
        await WaitForIdleAsync(vm);
        Check("D5 停止后恢复空闲（Busy=false），租约已释放，可继续后续操作",
            !vm.Busy && vm.StopCommand.CanExecute(null) == false, $"busy={vm.Busy}");
    }

    // ───────── E. 预算熔断：保留已完成新译、未完成恢复旧译、usage 入账、预算文案 ─────────
    private static async Task TestBudgetStopRestoresOldAsync()
    {
        Section("E. 预算停止：首条后达到 token 预算 → 后续不再请求；新译保留、未完成恢复旧译、usage 入账");
        _server.Reset();
        _server.Handler = (_, texts) => Task.FromResult(FakeOpenAiServer.DefaultReply(texts));
        var gameId = "rt-budget";
        var project = MakeProject(gameId,
            Seg("b1", "原文1-预算前成功", "旧译1"),
            Seg("b2", "原文2-预算后", "旧译2"),
            Seg("b3", "原文3-预算后", "旧译3"));
        SaveFixture(gameId, project, NewSettings(cache: false, batchOverride: 1, concurrency: 1, budget: 50));
        var (vm, ui) = await OpenVmAsync(gameId);
        var b1 = Live(vm, "b1"); var b2 = Live(vm, "b2"); var b3 = Live(vm, "b3");

        await vm.RetranslateSegmentsAsync(new List<Segment> { b1, b2, b3 }, "预算范围");

        Check("E1 预算熔断后只发出 1 个请求（首条返回 usage 达到预算）；b1 新译保留",
            _server.Requests == 1 && b1.Translated == "【新译】原文1-预算前成功" && !b1.Failed,
            $"requests={_server.Requests}; b1={b1.Translated}");
        Check("E2 b2/b3 未完成项恢复旧译文且不标失败（取消而非条目失败）",
            b2.Translated == "旧译2" && !b2.Failed && b2.Error == "" &&
            b3.Translated == "旧译3" && !b3.Failed && b3.Error == "",
            $"b2=({b2.Translated}/{b2.Failed}); b3=({b3.Translated}/{b3.Failed})");
        Check("E3 usage 已入账（prompt/completion/requests），汇总含预算停止/保留旧译/备份名",
            vm.Settings.UsagePromptTokensTotal > 0 && vm.Settings.UsageCompletionTokensTotal > 0 && vm.Settings.UsageRequestsTotal > 0 &&
            vm.LastRetranslateOutcome == "budget" && vm.StatusText.Contains("已达 token 预算上限") &&
            vm.StatusText.Contains("新译 1 条") && vm.StatusText.Contains("保留旧译文 2 条") &&
            vm.StatusText.Contains("旧译文已恢复并保存") && vm.StatusText.Contains("备份：" + vm.LastRetranslateBackupFileName),
            $"outcome={vm.LastRetranslateOutcome}; usage={vm.Settings.UsagePromptTokensTotal + vm.Settings.UsageCompletionTokensTotal}; status={vm.StatusText}");
        var flushOk = await ProjectSaveQueue.FlushAsync(gameId);
        var sameDisk = SameMemoryDisk(vm, out var detailE);
        Check("E4 磁盘与内存一致（b1 新译，b2/b3 旧译不失败）", flushOk && sameDisk, detailE + $"; flush={flushOk}");
    }

    // ───────── F. 清空后的保存失败（磁盘被外部修改→版本冲突）：恢复内存旧值、不调用 Provider ─────────
    private static async Task TestClearSaveFailureConflictAsync()
    {
        Section("F. 清空保存失败（外部修改导致版本冲突）：恢复内存旧值、不调用 Provider、不覆盖外部版本、如实报告保存失败");
        _server.Reset();
        _server.Handler = (_, texts) => Task.FromResult(FakeOpenAiServer.DefaultReply(texts));
        var gameId = "rt-conflict";
        var project = MakeProject(gameId,
            Seg("x1", "原文1-冲突", "旧译1"),
            Seg("x2", "原文2-冲突", "旧译2"));
        SaveFixture(gameId, project, NewSettings(cache: false, batchOverride: 10));
        var (vm, ui) = await OpenVmAsync(gameId);
        var x1 = Live(vm, "x1"); var x2 = Live(vm, "x2");
        var path = ProjectStore.PathFor(gameId);
        var node = JsonNode.Parse(File.ReadAllText(path, Encoding.UTF8))!.AsObject();
        node["Segments"]![0]!["Translated"] = "外部进程译文";
        File.WriteAllText(path, node.ToJsonString(JIndented), new UTF8Encoding(false));
        var externalDisk = File.ReadAllText(path, Encoding.UTF8);

        await vm.RetranslateSegmentsAsync(new List<Segment> { x1, x2 }, "冲突范围");

        Check("F1 清空保存失败即停止：未调用 Provider（0 请求），确认一次",
            _server.Requests == 0 && ui.ConfirmCalls == 1, $"requests={_server.Requests}; confirms={ui.ConfirmCalls}");
        Check("F2 内存旧译文/旧失败状态已恢复（x1=旧译1、x2=旧译2，Failed=false/Error 空）",
            x1.Translated == "旧译1" && x2.Translated == "旧译2" &&
            !x1.Failed && x1.Error == "" && !x2.Failed && x2.Error == "",
            $"x1=({x1.Translated}/{x1.Failed}); x2=({x2.Translated}/{x2.Failed})");
        Check("F3 外部磁盘版本未被覆盖（仍为「外部进程译文」），未假称已保存",
            File.ReadAllText(path, Encoding.UTF8) == externalDisk &&
            ProjectStore.Load(gameId)!.Segments[0].Translated == "外部进程译文",
            $"disk0={ProjectStore.Load(gameId)!.Segments[0].Translated}");
        Check("F4 Ui.Error/StatusText 如实报告清空保存失败+旧译文已恢复+恢复结果保存失败；outcome=clear-save-failed",
            vm.LastRetranslateOutcome == "clear-save-failed" &&
            ui.Errors.Count >= 1 && ui.Errors[^1] == vm.StatusText &&
            vm.StatusText.Contains("清空旧译文后的保存失败") && vm.StatusText.Contains("未调用翻译引擎") &&
            vm.StatusText.Contains("旧译文已恢复") && vm.StatusText.Contains("恢复结果保存失败") &&
            vm.StatusText.Contains("请检查磁盘"),
            $"outcome={vm.LastRetranslateOutcome}; status={vm.StatusText}");
        var backups = Directory.GetFiles(AppPaths.ProjectsDir, gameId + ".project.json.bak-retranslate-*");
        Check("F5 备份仍生成且内容为外部磁盘版本；eligible=2；释放后恢复空闲",
            backups.Length == 1 && File.ReadAllText(backups[0], Encoding.UTF8) == externalDisk &&
            vm.LastRetranslateEligibleCount == 2 && !vm.Busy,
            $"backups={backups.Length}; eligible={vm.LastRetranslateEligibleCount}; busy={vm.Busy}");
    }

    // ───────── G. 服务层默认行为回归：ForceProviderSegmentIds=null 仍命中 TM/cache；强制时绕过并覆盖 cache ─────────
    private static async Task TestDefaultServiceBehaviorRegressionAsync()
    {
        Section("G. TranslationService 默认行为回归（ForceProviderSegmentIds=null 仍命中 TM/cache；强制时走 Provider 并覆盖旧 cache、不改 TM）");
        _server.Reset();
        _server.Handler = (_, texts) => Task.FromResult(FakeOpenAiServer.DefaultReply(texts));
        Func<TranslationProject, TranslationCache, string, bool> cp = (_, _, _) => true;

        // G1/G2: 人工 TM
        var gidTm = "rt-svc-tm";
        var tmOrigHit = "TM默认命中原文-回归";
        var tmOrigForce = "TM强制绕过原文-回归";
        TranslationMemoryStore.Shared.Merge(new[]
        {
            new TranslationMemoryEntry { Original = tmOrigHit, Translated = "【旧TM命中】", SourceLang = "ja", TargetLang = "zh-CN", GameId = gidTm },
            new TranslationMemoryEntry { Original = tmOrigForce, Translated = "【旧TM不应命中】", SourceLang = "ja", TargetLang = "zh-CN", GameId = gidTm }
        });
        var tmSettings = NewSettings(cache: false, batchOverride: 10);
        var pTmHit = MakeProject(gidTm, Seg("g1", tmOrigHit, ""));
        _server.Reset();
        var svcTmHit = new TranslationService();
        var cacheTmHit = new TranslationCache();
        await svcTmHit.RunAsync(pTmHit, tmSettings, new GlossaryStore(), cacheTmHit, s => true, null, CancellationToken.None, cp);
        Check("G1 默认（ForceProviderSegmentIds=null）：人工 TM 照常命中，不调用 Provider、TmHitCount=1",
            pTmHit.Segments[0].Translated == "【旧TM命中】" && !pTmHit.Segments[0].Failed &&
            _server.Requests == 0 && svcTmHit.TmHitCount == 1,
            $"translated={pTmHit.Segments[0].Translated}; requests={_server.Requests}; tmHits={svcTmHit.TmHitCount}");

        var pTmForce = MakeProject(gidTm, Seg("g2", tmOrigForce, ""));
        _server.Reset();
        var svcTmForce = new TranslationService { ForceProviderSegmentIds = new HashSet<string> { "g2" } };
        var cacheTmForce = new TranslationCache();
        await svcTmForce.RunAsync(pTmForce, tmSettings, new GlossaryStore(), cacheTmForce, s => true, null, CancellationToken.None, cp);
        var tmKept = TranslationMemoryStore.Shared.Find(gidTm, "ja", "zh-CN", tmOrigForce);
        Check("G2 强制绕过旧人工 TM：仍调用 Provider 得到新译；TmHitCount=0；人工 TM 条目保持不变",
            pTmForce.Segments[0].Translated == "【新译】" + tmOrigForce && !pTmForce.Segments[0].Failed &&
            _server.Requests == 1 && svcTmForce.TmHitCount == 0 &&
            tmKept is not null && tmKept.Translated == "【旧TM不应命中】",
            $"translated={pTmForce.Segments[0].Translated}; requests={_server.Requests}; tmHits={svcTmForce.TmHitCount}; tm={tmKept?.Translated}");

        // G3/G4: 机翻缓存
        var gidCache = "rt-svc-cache";
        var cacheOrigHit = "缓存默认命中原文-回归";
        var cacheOrigForce = "缓存强制绕过原文-回归";
        var cacheSettings = NewSettings(cache: true, batchOverride: 10);
        var keyHit = TranslationCache.Key("openai", "ja", "zh-CN", "none", cacheOrigHit);
        var keyForce = TranslationCache.Key("openai", "ja", "zh-CN", "none", cacheOrigForce);
        var pCacheHit = MakeProject(gidCache, Seg("g3", cacheOrigHit, ""));
        var cacheHit = new TranslationCache(); cacheHit.Set(keyHit, "【旧缓存命中】");
        _server.Reset();
        var svcCacheHit = new TranslationService();
        await svcCacheHit.RunAsync(pCacheHit, cacheSettings, new GlossaryStore(), cacheHit, s => true, null, CancellationToken.None, cp);
        Check("G3 默认（ForceProviderSegmentIds=null）：机翻缓存照常命中，不调用 Provider",
            pCacheHit.Segments[0].Translated == "【旧缓存命中】" && !pCacheHit.Segments[0].Failed && _server.Requests == 0,
            $"translated={pCacheHit.Segments[0].Translated}; requests={_server.Requests}");

        var pCacheForce = MakeProject(gidCache, Seg("g4", cacheOrigForce, ""));
        var cacheForce = new TranslationCache(); cacheForce.Set(keyForce, "【旧缓存不应命中】");
        _server.Reset();
        var svcCacheForce = new TranslationService { ForceProviderSegmentIds = new HashSet<string> { "g4" } };
        await svcCacheForce.RunAsync(pCacheForce, cacheSettings, new GlossaryStore(), cacheForce, s => true, null, CancellationToken.None, cp);
        cacheForce.TryGet(keyForce, out var cacheAfter);
        Check("G4 强制绕过旧机翻缓存：调用 Provider 得到新译，且成功后照常 cache.Set 覆盖旧键",
            pCacheForce.Segments[0].Translated == "【新译】" + cacheOrigForce && !pCacheForce.Segments[0].Failed &&
            _server.Requests == 1 && cacheAfter == pCacheForce.Segments[0].Translated,
            $"translated={pCacheForce.Segments[0].Translated}; requests={_server.Requests}; cache={cacheAfter}");
    }
}
