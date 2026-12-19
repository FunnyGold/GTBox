// H1-M1 剪贴板取词翻译后端隔离 harness。
// 真实 GTBox.App.MainViewModel.TranslateClipboardTextAsync + 真实 GTBox.Core.LocalTranslationServer/Glossary/Cache/UsageLedger
// + 仅监听 127.0.0.1:0 的假 OpenAI 兼容服务 + 隔离 GTBOX_DATA_DIR；不联网、不使用真实 Key/数据、不启动本机服务监听端口。
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using GTBox.App;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace ClipboardTranslateHarness;

internal sealed class UiService : IUiService
{
    public readonly List<string> Infos = new();
    public readonly List<string> Errors = new();
    public string? PickFile(string filter, string title) => null;
    public string? PickFolder(string title) => null;
    public string? SaveFile(string filter, string defaultName, string title) => null;
    public bool Confirm(string message, string title = "确认") => true;
    public void Info(string message) { lock (Infos) Infos.Add(message); }
    public void Error(string message) { lock (Errors) Errors.Add(message); }
    public void OpenFolder(string path) { }
    public void OpenUrl(string url) { }
}

/// <summary>只绑定 127.0.0.1:0（系统分配空闲端口）的假 OpenAI 兼容 /v1/chat/completions 服务。规则译文均为模拟文本。</summary>
internal sealed class MockOpenAiServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _shutdown = new();
    private readonly object _sync = new();
    private readonly List<string> _received = new();
    private readonly List<string> _rawUserSamples = new();
    private int _requests;
    private Task _loop = Task.CompletedTask;

    public int Port { get; }
    public int RequestCount => Volatile.Read(ref _requests);
    public volatile int FailStatus;
    public volatile int DelayMs;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public MockOpenAiServer()
    {
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _loop = Task.Run(AcceptLoop);
    }

    public List<string> ReceivedSnapshot()
    {
        lock (_sync) return _received.ToList();
    }

    public string LastReceived()
    {
        lock (_sync) return _received.Count > 0 ? _received[^1] : "";
    }

    public string LastRawUser()
    {
        lock (_sync) return _rawUserSamples.Count > 0 ? _rawUserSamples[^1] : "";
    }

    private async Task AcceptLoop()
    {
        while (!_shutdown.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_shutdown.Token); }
            catch { break; }
            _ = Task.Run(() => Handle(client));
        }
    }

    private static async Task<(string? method, string target, string body)> ReadRequestAsync(NetworkStream stream, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        var buf = new byte[8192];
        var headerEnd = -1;
        var contentLength = 0;
        while (true)
        {
            if (headerEnd >= 0)
            {
                var head = Encoding.ASCII.GetString(ms.GetBuffer(), 0, headerEnd);
                var lenLine = head.Split("\r\n").FirstOrDefault(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
                if (lenLine != null) int.TryParse(lenLine.Split(':')[1].Trim(), out contentLength);
                if (ms.Length - (headerEnd + 4) >= contentLength) break;
            }
            var n = await stream.ReadAsync(buf, ct);
            if (n <= 0) break;
            ms.Write(buf, 0, n);
            if (headerEnd < 0)
            {
                var s = Encoding.ASCII.GetString(ms.GetBuffer(), 0, (int)ms.Length);
                headerEnd = s.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            }
        }
        if (headerEnd < 0) return (null, "", "");
        var headText = Encoding.ASCII.GetString(ms.GetBuffer(), 0, headerEnd);
        var first = headText.Split("\r\n")[0].Split(' ');
        if (first.Length < 2) return (null, "", "");
        var bodyLen = (int)Math.Max(0, Math.Min(contentLength, ms.Length - (headerEnd + 4)));
        var body = Encoding.UTF8.GetString(ms.GetBuffer(), headerEnd + 4, bodyLen);
        return (first[0].ToUpperInvariant(), first[1], body);
    }

    private void Handle(TcpClient client)
    {
        try
        {
            using (client)
            using (var stream = client.GetStream())
            {
                stream.ReadTimeout = 10000;
                var (method, target, body) = ReadRequestAsync(stream, _shutdown.Token).GetAwaiter().GetResult();
                if (method is null) return;
                if (!target.StartsWith("/v1/chat/completions", StringComparison.Ordinal) || method != "POST")
                {
                    WriteResponse(stream, 404, "{\"error\":\"not found\"}");
                    return;
                }

                var rawUser = "";
                var texts = new List<string>();
                try
                {
                    var root = JsonNode.Parse(body);
                    var msgs = root?["messages"] as JsonArray;
                    rawUser = msgs?.LastOrDefault(m => m?["role"]?.GetValue<string>() == "user")?["content"]?.GetValue<string>() ?? "";
                    const string marker = "待翻译文本（JSON 数组）：\n";
                    var idx = rawUser.IndexOf(marker, StringComparison.Ordinal);
                    var frag = idx >= 0 ? rawUser[(idx + marker.Length)..] : rawUser;
                    var stop = frag.IndexOf("\n/no_think", StringComparison.Ordinal);
                    if (stop >= 0) frag = frag[..stop];
                    var end = frag.LastIndexOf(']');
                    if (end >= 0) frag = frag[..(end + 1)];
                    texts = JsonSerializer.Deserialize<List<string>>(frag.Trim()) ?? new List<string>();
                }
                catch
                {
                    texts.Add("MOCK_PARSE_FALLBACK");
                }

                Interlocked.Increment(ref _requests);
                lock (_sync)
                {
                    _rawUserSamples.Add(rawUser);
                    foreach (var t in texts) _received.Add(t);
                }

                var delay = DelayMs;
                if (delay > 0) Thread.Sleep(delay);

                var fail = FailStatus;
                if (fail > 0)
                {
                    WriteResponse(stream, fail, "{\"error\":{\"message\":\"mock upstream failure\",\"type\":\"mock_error\"}}");
                    return;
                }

                var translated = texts.Select(MockTranslate).ToList();
                var content = JsonSerializer.Serialize(translated, JsonOpts);
                var payload = new JsonObject
                {
                    ["id"] = "mock-" + RequestCount,
                    ["object"] = "chat.completion",
                    ["model"] = "mock-local-translator",
                    ["choices"] = new JsonArray(new JsonObject
                    {
                        ["index"] = 0,
                        ["finish_reason"] = "stop",
                        ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = content }
                    }),
                    ["usage"] = new JsonObject { ["prompt_tokens"] = 30, ["completion_tokens"] = 12, ["total_tokens"] = 42 }
                };
                WriteResponse(stream, 200, payload.ToJsonString(JsonOpts));
            }
        }
        catch { /* mock：连接被取消/关闭不终止服务 */ }
    }

    private static void WriteResponse(NetworkStream stream, int status, string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        var reason = status == 200 ? "OK" : "Mock Error";
        var head = $"HTTP/1.1 {status} {reason}\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n";
        var hb = Encoding.ASCII.GetBytes(head);
        stream.Write(hb, 0, hb.Length);
        stream.Write(bytes, 0, bytes.Length);
        stream.Flush();
    }

    private static readonly (string ja, string zh)[] Rules =
    {
        ("目を覚ませ", "快醒醒"), ("おはよう", "早上好"), ("これは", "这是"), ("予算テスト", "预算测试"),
        ("キャンセルテスト", "取消测试"), ("失敗テスト", "失败测试"), ("同時テスト", "并发测试"),
        ("を三つ持っている。", "拿着三个。"), ("を持っている。", "拿着。"), ("よ、", "，"), ("です。", "。")
    };

    private static readonly Regex TokenRegex = new(
        "(⟦[^⟦⟧]*⟧|〖[^〖〗]*〗|⟪[^⟪⟫]*⟫|〔[^〔〕]*〕|\\[\\[[^\\[\\]]*\\]\\]|<<[^<>]*>>|｛[^｛｝]*｝)",
        RegexOptions.Compiled);

    /// <summary>规则 Mock：所有 ⟦…⟧/〖…〗… 占位符原样保留，只对普通文字做替换（模拟模型返回译文，非真实翻译质量）。</summary>
    public static string MockTranslate(string text)
    {
        var sb = new StringBuilder();
        sb.Append("【模拟】");
        foreach (var part in TokenRegex.Split(text))
        {
            if (part.Length == 0) continue;
            if (TokenRegex.IsMatch(part)) { sb.Append(part); continue; }
            var p = part;
            foreach (var (ja, zh) in Rules) p = p.Replace(ja, zh, StringComparison.Ordinal);
            sb.Append(p);
        }
        return sb.ToString();
    }

    public void Dispose()
    {
        try { _shutdown.Cancel(); _listener.Stop(); } catch { }
    }
}

internal static class Program
{
    private const string GameId = "clip-h1-game";
    private const string OtherGameId = "clip-h1-other";
    private const string ControlText = "  勇者よ、\\N[1]薬草を三つ持っている。  ";
    private const string ControlTrimmed = "勇者よ、\\N[1]薬草を三つ持っている。";
    private const string ControlExpected = "【模拟】勇士，\\N[1]药草拿着三个。";

    private static readonly List<string> _lines = new();
    private static int _pass, _fail;
    private static string _root = "", _work = "", _data = "", _gameDir = "";
    private static MockOpenAiServer _mock = null!;
    private static TcpListener _portBlocker = null!;

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        _root = Environment.GetEnvironmentVariable("H1_CLIPBOARD_ROOT")
                ?? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", ".."));
        _work = Environment.GetEnvironmentVariable("H1_CLIPBOARD_WORK") ?? Path.Combine(_root, "work");
        _data = Path.Combine(_work, "data");
        _gameDir = Path.Combine(_work, "game");

        // 只清理本 harness 自己的 work 子目录（data/game），绝不触碰真实 GTBox 数据或游戏目录。
        foreach (var d in new[] { _data, _gameDir })
        {
            try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch { }
            Directory.CreateDirectory(d);
        }
        Environment.SetEnvironmentVariable("GTBOX_DATA_DIR", _data);
        AppPaths.Initialize();
        Directory.CreateDirectory(Path.Combine(_gameDir, "www", "data"));
        File.WriteAllText(Path.Combine(_gameDir, "Game.exe"), "mock-exe");
        File.WriteAllText(Path.Combine(_gameDir, "www", "data", "Map001.json"), "{\"events\":[{\"id\":1,\"name\":\"mock-map-one\"}]}");
        File.WriteAllText(Path.Combine(_gameDir, "www", "data", "Map002.json"), "{\"events\":[{\"id\":2,\"name\":\"mock-map-two\"}]}");
        File.WriteAllText(Path.Combine(_gameDir, "www", "data", "System.json"), "{\"gameTitle\":\"H1 Clipboard Fixture\"}");

        _mock = new MockOpenAiServer();
        // 占住一个本机端口当 LocalServerPort：如果剪贴板翻译依赖 Start()/监听该端口，这里会失败。
        _portBlocker = new TcpListener(IPAddress.Loopback, 0);
        _portBlocker.Start();
        var blockedPort = ((IPEndPoint)_portBlocker.LocalEndpoint).Port;

        _lines.Add($"== H1-M1 剪贴板取词翻译后端隔离 harness  {DateTime.Now:yyyy-MM-dd HH:mm:ss} ==");
        _lines.Add($"AppPaths.DataDir={AppPaths.DataDir} (isolated={IsUnder(AppPaths.DataDir, _work)})");
        _lines.Add($"MockOpenAI=http://127.0.0.1:{_mock.Port}/v1 (loopback only, fixed usage prompt=30 completion=12 total=42)");
        _lines.Add($"BlockedLocalServerPort=127.0.0.1:{blockedPort} (bound by fixture; clipboard path must not Start/listen)");

        var exit = 0;
        try
        {
            SeedFixture(blockedPort);
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            dispatcher.InvokeAsync(async () =>
            {
                try { exit = await RunAsync(); }
                catch (Exception ex) { _lines.Add("[FATAL] " + ex); exit = 3; }
                finally
                {
                    try { _mock.Dispose(); } catch { }
                    try { _portBlocker.Stop(); } catch { }
                    dispatcher.InvokeShutdown();
                }
            });
            Dispatcher.Run();
        }
        catch (Exception ex)
        {
            _lines.Add("[FATAL] " + ex);
            exit = 3;
        }
        finally
        {
            try { _mock.Dispose(); } catch { }
            try { _portBlocker.Stop(); } catch { }
            _lines.Add("");
            _lines.Add($"汇总：通过 {_pass} / {_pass + _fail}，失败 {_fail}");
            var text = string.Join("\n", _lines) + "\n";
            try { File.WriteAllText(Path.Combine(_root, "results.txt"), text, new UTF8Encoding(false)); } catch { }
            Console.WriteLine(text);
        }
        return exit;
    }

    private static bool IsUnder(string path, string dir)
    {
        var p = Path.GetFullPath(path).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        var d = Path.GetFullPath(dir).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        return p.StartsWith(d, StringComparison.OrdinalIgnoreCase);
    }

    private static void Out(string s) => _lines.Add(s);

    private static void Section(string title) { _lines.Add(""); _lines.Add("=== " + title + " ==="); }

    private static void Check(string name, bool ok, string detail = "")
    {
        if (ok) _pass++; else _fail++;
        _lines.Add((ok ? "[PASS] " : "[FAIL] ") + name + (detail.Length > 0 ? " | " + detail : ""));
    }

    private static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    private static Dictionary<string, string> HashTree(string dir)
        => Directory.Exists(dir)
            ? Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToDictionary(x => Path.GetRelativePath(dir, x), Sha, StringComparer.Ordinal)
            : new Dictionary<string, string>();

    private static bool SameHashes(Dictionary<string, string> a, Dictionary<string, string> b)
        => a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out var v) && v == kv.Value);

    private static string HashDiff(Dictionary<string, string> before, Dictionary<string, string> after)
    {
        var parts = new List<string>();
        foreach (var kv in before)
            if (!after.TryGetValue(kv.Key, out var v) || v != kv.Value) parts.Add("changed:" + kv.Key);
        foreach (var kv in after)
            if (!before.ContainsKey(kv.Key)) parts.Add("added:" + kv.Key);
        return parts.Count == 0 ? "unchanged(" + before.Count + " files)" : string.Join(",", parts);
    }

    private static void SeedFixture(int blockedPort)
    {
        var jsonOpts = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        var glossary = new List<GlossaryEntry>
        {
            new() { Source = "勇者", Target = "勇士", Enabled = true, GameId = GameId, Origin = "clip-test" },
            new() { Source = "薬草", Target = "药草", Enabled = true, GameId = "", Origin = "clip-test" },
            new() { Source = "村人", Target = "村民", Enabled = true, GameId = OtherGameId, Origin = "clip-test" }
        };
        File.WriteAllText(AppPaths.GlossaryFile, JsonSerializer.Serialize(glossary, jsonOpts));

        var settings = AppSettings.CreateDefault();
        settings.ProviderId = "openai";
        settings.SourceLang = "ja";
        settings.TargetLang = "zh-CN";
        settings.UseGlossary = true;
        settings.GlossaryEnforce = false;
        settings.ProtectControlCodes = true;
        settings.CacheEnabled = true;
        settings.TimeoutSeconds = 15;
        settings.RetryCount = 0;
        settings.UsagePromptTokensTotal = 0;
        settings.UsageCompletionTokensTotal = 0;
        settings.UsageRequestsTotal = 0;
        settings.UsageBudgetTokens = 1_000_000;
        settings.FallbackProviderIds = new List<string>();
        settings.FallbackAllowPaidProviders = false;
        settings.UpdateAutoCheck = false;
        settings.AutoScanGlossary = false;
        settings.AutoApplyAfterQueue = false;
        settings.LocalServerPort = blockedPort;
        var openai = settings.GetProvider("openai");
        openai.Enabled = true;
        openai.ApiKey = "sk-local-mock-not-secret";
        openai.BaseUrl = $"http://127.0.0.1:{_mock.Port}/v1";
        openai.Model = "mock-local-translator";
        openai.MaxCharsPerRequest = 50000;
        openai.RequestsPerSecond = 100;
        openai.MaxTokens = 1024;
        openai.PromptPricePerMillion = 0;
        openai.CompletionPricePerMillion = 0;
        SettingsStore.Save(settings);

        var game = new GameEntry
        {
            Id = GameId, ExePath = Path.Combine(_gameDir, "Game.exe"), RootDir = _gameDir,
            EngineId = "mv", EngineName = "RPG Maker MV", Title = "H1 Clipboard Fixture",
            AddedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds()
        };
        File.WriteAllText(AppPaths.LibraryFile, JsonSerializer.Serialize(new List<GameEntry> { game }, jsonOpts));

        var project = new TranslationProject
        {
            GameId = GameId, GameTitle = "H1 Clipboard Fixture", EngineId = "mv",
            SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "openai",
            CreatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds(),
            Segments = new List<Segment>
            {
                new() { Id = "seg-01", Kind = "message", File = "www/data/Map001.json", Locator = "events[0].pages[0].list[0].parameters[1]", Original = "勇者よ、おはよう。" }
            }
        };
        Directory.CreateDirectory(AppPaths.ProjectsDir);
        if (!ProjectStore.Save(project)) throw new InvalidOperationException("无法在隔离目录写入测试项目 fixture");
        File.WriteAllText(Path.Combine(_gameDir, "www", "data", "Map001.json"), "{\"events\":[{\"id\":1,\"name\":\"mock-map-one\",\"translated\":\"不要改动\"}]}");
    }

    private static string ReadPersistedUsage(out long prompt, out long completion, out long requests, out long budget)
    {
        prompt = completion = requests = budget = -1;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(AppPaths.SettingsFile));
            var r = doc.RootElement;
            if (r.TryGetProperty("UsagePromptTokensTotal", out var p)) prompt = p.GetInt64();
            if (r.TryGetProperty("UsageCompletionTokensTotal", out var c)) completion = c.GetInt64();
            if (r.TryGetProperty("UsageRequestsTotal", out var q)) requests = q.GetInt64();
            if (r.TryGetProperty("UsageBudgetTokens", out var b)) budget = b.GetInt64();
            return $"disk(prompt={prompt},completion={completion},requests={requests},budget={budget})";
        }
        catch (Exception ex) { return "disk-read-failed:" + ex.Message; }
    }

    private static async Task WaitUntil(Func<bool> cond, int timeoutMs, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!cond())
        {
            if (sw.ElapsedMilliseconds > timeoutMs) throw new TimeoutException("等待超时：" + what);
            await Task.Delay(10);
        }
    }

    private static async Task<int> RunAsync()
    {
        var ui = new UiService();
        var vm = new MainViewModel(ui);
        vm.SelectedGame = vm.Games.FirstOrDefault(g => g.Id == GameId);
        await WaitUntil(() => vm.SelectedGame?.Id == GameId && vm.Project is not null, 10000, "隔离 fixture 项目加载");
        await Task.Delay(250);

        var s = vm.Settings;
        Section("0. 隔离环境 / 不依赖本机服务监听");
        Check("隔离数据目录位于 harness work 下，不读写真实 GTBox 数据", IsUnder(AppPaths.DataDir, _work),
            "DataDir=" + AppPaths.DataDir + " warning=" + (AppPaths.InitializeWarning ?? "(none)"));
        Check("主 VM 未启动本机翻译服务（LocalServerRunning=false）", !vm.LocalServerRunning, $"LocalServerPort={s.LocalServerPort}(fixture occupied)");
        Check("MAX 常量与前端提示一致（100,000 字符）", MainViewModel.ClipboardTranslateMaxChars == 100_000, "max=" + MainViewModel.ClipboardTranslateMaxChars);

        var gameBefore = HashTree(_gameDir);
        var projectBefore = HashTree(AppPaths.ProjectsDir);
        var glossaryBefore = Sha(AppPaths.GlossaryFile);
        var libraryBefore = Sha(AppPaths.LibraryFile);
        Out($"baseline hashes: game={gameBefore.Count} files, projects={projectBefore.Count} files, glossary={glossaryBefore[..12]}, library={libraryBefore[..12]}");

        // 12.1 正常翻译：术语 + 控制码保护/还原 + usage 入账 + 落盘
        Section("1. 正常翻译：术语/控制码占位保护与还原、真实 usage 入账并落盘");
        var req0 = _mock.RequestCount;
        var sw1 = Stopwatch.StartNew();
        var r1 = await vm.TranslateClipboardTextAsync(ControlText);
        sw1.Stop();
        var recv1 = _mock.LastReceived();
        Out($"r1: Ok={r1.Ok} Text=<<<{r1.Text}>>> Source=<<<{r1.SourceText}>>> CacheHit={r1.CacheHit} tokens={r1.PromptTokens}/{r1.CompletionTokens}/{r1.TotalTokens} ms={r1.ElapsedMs} provider=<<<{r1.ProviderName}>>> Error=<<<{r1.Error}>>>");
        Out($"provider_received_1=<<<{recv1}>>>");
        Check("正常翻译成功且 Error 为空", r1.Ok && r1.Error.Length == 0 && r1.Text.Length > 0, $"Ok={r1.Ok} ms={r1.ElapsedMs}");
        Check("译文逐字恢复术语译文与控制码（勇士/药草/\\N[1]）", r1.Text == ControlExpected, $"got=<<<{r1.Text}>>> expected=<<<{ControlExpected}>>>");
        Check("译文不含任何占位符/原始术语", !r1.Text.Contains('⟦') && !r1.Text.Contains('〗') && !r1.Text.Contains("勇者") && !r1.Text.Contains("薬草"), "无占位符、无未译术语原文");
        Check("SourceText 已 Trim 首尾空白", r1.SourceText == ControlTrimmed && r1.SourceText != ControlText, "SourceText=" + r1.SourceText);
        Check("Provider 收到的是受保护文本（游戏术语/全局术语/控制码都已占位）",
            recv1.Contains("⟦G1⟧") && Regex.Matches(recv1, "〖[0-9]+〗").Count == 2 && !recv1.Contains("勇者") && !recv1.Contains("薬草") && !recv1.Contains("\\N[1]"),
            "received=<<<" + recv1 + ">>>");
        Check("本次真实 usage=30/12/42，CacheHit=false，ProviderName 已快照",
            r1.PromptTokens == 30 && r1.CompletionTokens == 12 && r1.TotalTokens == 42 && !r1.CacheHit && r1.ProviderName.Length > 0 && r1.ProviderName.Contains("OpenAI") && r1.ElapsedMs >= 0,
            $"tokens={r1.PromptTokens}/{r1.CompletionTokens}/{r1.TotalTokens} provider={r1.ProviderName} ms={r1.ElapsedMs}");
        Check("provider 恰好收到 1 次请求", _mock.RequestCount == req0 + 1, $"{req0}->{_mock.RequestCount}");
        Check("usage 总账恰好累加一次（30/12/1 次）",
            s.UsagePromptTokensTotal == 30 && s.UsageCompletionTokensTotal == 12 && s.UsageRequestsTotal == 1 && UsageLedger.CumulativeTokens(s) == 42,
            $"ledger={s.UsagePromptTokensTotal}/{s.UsageCompletionTokensTotal}/{s.UsageRequestsTotal}");
        var disk1 = ReadPersistedUsage(out var dp1, out var dc1, out var dr1, out _);
        Check("usage 已由回调立即落盘到隔离 settings.json（后台线程安全持久化）", dp1 == 30 && dc1 == 12 && dr1 == 1, disk1);
        Check("共享翻译缓存已保存到隔离 data 目录", File.Exists(AppPaths.CacheFile) && vm.Cache.Count >= 1 && vm.Cache.Count == 1,
            $"CacheFileExists={File.Exists(AppPaths.CacheFile)} cacheCount={vm.Cache.Count}");

        // 12.2 缓存命中
        Section("2. 缓存命中：不发 provider 请求、不增 usage、token 返回 0");
        var reqBeforeHit = _mock.RequestCount;
        var usageBeforeHit = UsageLedger.CumulativeTokens(s);
        var reqTotalBeforeHit = s.UsageRequestsTotal;
        var r2 = await vm.TranslateClipboardTextAsync(" " + ControlText + "\r\n");
        Out($"r2(cache): Ok={r2.Ok} Text=<<<{r2.Text}>>> CacheHit={r2.CacheHit} tokens={r2.PromptTokens}/{r2.CompletionTokens}/{r2.TotalTokens} ms={r2.ElapsedMs}");
        Check("二次相同文本（含首尾空白差异）命中缓存且译文一致", r2.Ok && r2.CacheHit && r2.Text == r1.Text, $"CacheHit={r2.CacheHit}");
        Check("缓存命中时 provider 请求数不增加", _mock.RequestCount == reqBeforeHit, $"{reqBeforeHit}->{_mock.RequestCount}");
        Check("缓存命中时 usage 总账不重复入账（token/次数均不变）",
            UsageLedger.CumulativeTokens(s) == usageBeforeHit && s.UsageRequestsTotal == reqTotalBeforeHit && s.UsagePromptTokensTotal == 30 && s.UsageCompletionTokensTotal == 12,
            $"cumulative={UsageLedger.CumulativeTokens(s)} requests={s.UsageRequestsTotal}");
        Check("缓存命中结果 tokens 为 0 且标记 CacheHit", r2.PromptTokens == 0 && r2.CompletionTokens == 0 && r2.TotalTokens == 0,
            $"tokens={r2.PromptTokens}/{r2.CompletionTokens}/{r2.TotalTokens}");
        var diskHit = ReadPersistedUsage(out var dpHit, out var dcHit, out var drHit, out _);
        Check("缓存命中后磁盘总账保持不变", dpHit == 30 && dcHit == 12 && drHit == 1, diskHit);

        // 12.3 预算熔断
        Section("3. 预算熔断：已达上限拒绝、0 新请求、不增 usage；已有缓存仍可命中；提高预算后恢复");
        s.UsageBudgetTokens = UsageLedger.CumulativeTokens(s);   // 42/42
        var reqBeforeBudget = _mock.RequestCount;
        var usageBeforeBudget = UsageLedger.CumulativeTokens(s);
        var rb = await vm.TranslateClipboardTextAsync("これは予算テストです。");
        Out($"rb(budget): Ok={rb.Ok} IsBudgetBlocked={rb.IsBudgetBlocked} Error=<<<{rb.Error}>>> tokens={rb.TotalTokens} ms={rb.ElapsedMs}");
        Check("预算已达（42/42）时新文本被拒绝且不抛异常", !rb.Ok && rb.IsBudgetBlocked && rb.Text.Length == 0, $"Ok={rb.Ok} budgetBlocked={rb.IsBudgetBlocked}");
        Check("预算拒绝错误为中文并包含上限/用量/恢复提示", rb.Error.Contains("预算上限") && rb.Error.Contains("42") && rb.Error.Contains("提高预算上限"), "Error=<<<" + rb.Error + ">>>");
        Check("预算拒绝时 provider 0 新请求（未发出调用）", _mock.RequestCount == reqBeforeBudget, $"{reqBeforeBudget}->{_mock.RequestCount}");
        Check("预算拒绝时不增 usage、不产生 tokens、不调用 Accumulate", UsageLedger.CumulativeTokens(s) == usageBeforeBudget && rb.TotalTokens == 0 && s.UsageRequestsTotal == 1,
            $"cumulative={UsageLedger.CumulativeTokens(s)} requests={s.UsageRequestsTotal}");
        var diskB = ReadPersistedUsage(out var dpB, out var dcB, out var drB, out _);
        Check("预算拒绝后磁盘总账仍为 30/12/1（未重复入账）", dpB == 30 && dcB == 12 && drB == 1, diskB);

        // 已有缓存即使在预算已达时也应命中（沿用 server 的“缓存先于预算检查”语义）
        var rcUnderBudget = await vm.TranslateClipboardTextAsync(ControlText);
        Check("预算已达时已缓存文本仍命中缓存（不再发请求/不计费）",
            rcUnderBudget.Ok && rcUnderBudget.CacheHit && rcUnderBudget.Text == r1.Text && _mock.RequestCount == reqBeforeBudget && UsageLedger.CumulativeTokens(s) == usageBeforeBudget,
            $"Ok={rcUnderBudget.Ok} CacheHit={rcUnderBudget.CacheHit} req={_mock.RequestCount}");

        // 提高预算后同一条被拒文本可正常翻译，且只入账一次
        s.UsageBudgetTokens = 1_000_000;
        var reqBeforeResume = _mock.RequestCount;
        var rr = await vm.TranslateClipboardTextAsync("これは予算テストです。");
        Out($"rr(resume): Ok={rr.Ok} Text=<<<{rr.Text}>>> tokens={rr.TotalTokens} cumulative={UsageLedger.CumulativeTokens(s)}");
        Check("提高预算后原被拒文本可正常翻译且不残留缓存污染", rr.Ok && rr.Text == "【模拟】这是预算测试。" && !rr.CacheHit, $"Text=<<<{rr.Text}>>>");
        Check("恢复后的请求只入账一次（累计 84，requests=2，provider +1）",
            UsageLedger.CumulativeTokens(s) == 84 && s.UsageRequestsTotal == 2 && s.UsagePromptTokensTotal == 60 && s.UsageCompletionTokensTotal == 24 && _mock.RequestCount == reqBeforeResume + 1,
            $"cumulative={UsageLedger.CumulativeTokens(s)} requests={s.UsageRequestsTotal} mockReq={_mock.RequestCount}");

        // 12.4 provider 失败
        Section("4. Provider 失败：返回中文 Error 不抛异常；失败请求不计 usage");
        _mock.FailStatus = 500;
        var reqBeforeFail = _mock.RequestCount;
        var usageBeforeFail = UsageLedger.CumulativeTokens(s);
        var reqCountBeforeFail = s.UsageRequestsTotal;
        var rf = await vm.TranslateClipboardTextAsync("これは失敗テストです。");
        _mock.FailStatus = 0;
        Out($"rf(fail): Ok={rf.Ok} Error=<<<{rf.Error}>>> IsCanceled={rf.IsCanceled} IsBudgetBlocked={rf.IsBudgetBlocked} tokens={rf.TotalTokens} ms={rf.ElapsedMs} mockReq {reqBeforeFail}->{_mock.RequestCount}");
        Check("provider HTTP 500 时 Ok=false、Text 为空且不抛异常", !rf.Ok && rf.Text.Length == 0 && !rf.IsCanceled && !rf.IsBudgetBlocked, $"Ok={rf.Ok}");
        Check("provider 失败 Error 为中文且含失败原因/HTTP 状态", rf.Error.Contains("翻译服务返回错误") && rf.Error.Contains("接口请求失败") && rf.Error.Contains("HTTP 500") && rf.Error.Contains("翻译服务暂时出错"),
            "Error=<<<" + rf.Error.Replace("\n", "\\n") + ">>>");
        Check("provider 失败确实发出了 1 次尝试请求", _mock.RequestCount == reqBeforeFail + 1, $"{reqBeforeFail}->{_mock.RequestCount}");
        Check("失败响应无 usage：总账与磁盘均不增加", UsageLedger.CumulativeTokens(s) == usageBeforeFail && s.UsageRequestsTotal == reqCountBeforeFail && rf.TotalTokens == 0,
            $"cumulative={UsageLedger.CumulativeTokens(s)} requests={s.UsageRequestsTotal}");
        var diskF = ReadPersistedUsage(out var dpF, out var dcF, out var drF, out _);
        Check("失败后磁盘总账保持 60/24/2", dpF == 60 && dcF == 24 && drF == 2, diskF);

        // 12.5 取消（在途）
        Section("5. 取消：在途取消返回中文取消结果、不抛异常、快速返回、释放并发闸门");
        _mock.DelayMs = 5000;
        var reqBeforeCancel = _mock.RequestCount;
        var usageBeforeCancel = UsageLedger.CumulativeTokens(s);
        using var cts = new CancellationTokenSource();
        var cancelTask = vm.TranslateClipboardTextAsync("これはキャンセルテストです。", cts.Token);
        await WaitUntil(() => _mock.RequestCount > reqBeforeCancel, 4000, "取消测试的假 provider 请求到达");
        var cancelSw = Stopwatch.StartNew();
        cts.Cancel();
        var rc = await cancelTask.WaitAsync(TimeSpan.FromSeconds(6));
        cancelSw.Stop();
        _mock.DelayMs = 0;
        Out($"rc(cancel): Ok={rc.Ok} IsCanceled={rc.IsCanceled} Error=<<<{rc.Error}>>> msAfterCancel={cancelSw.ElapsedMilliseconds} totalMs={rc.ElapsedMs} mockReq={_mock.RequestCount}");
        Check("在途取消返回 Ok=false、IsCanceled=true、中文取消提示", !rc.Ok && rc.IsCanceled && rc.Error.Length > 0 && rc.Error.Contains("取消") && rc.Text.Length == 0, $"Error=<<<{rc.Error}>>>");
        Check("取消在远小于 provider 延迟的时间内返回且未抛异常", cancelSw.ElapsedMilliseconds < 2500 && rc.ElapsedMs < 4500, $"msAfterCancel={cancelSw.ElapsedMilliseconds} totalMs={rc.ElapsedMs} (mock delay=5000ms)");
        Check("取消的请求确已发出（在途取消而非仅预检）且 usage 不增加", _mock.RequestCount == reqBeforeCancel + 1 && UsageLedger.CumulativeTokens(s) == usageBeforeCancel,
            $"mockReq {reqBeforeCancel}->{_mock.RequestCount} cumulative={UsageLedger.CumulativeTokens(s)}");

        // 取消后并发闸门必须释放，下一次翻译可正常进行
        var afterCancelReq = _mock.RequestCount;
        var rn2 = await vm.TranslateClipboardTextAsync("おはよう、勇者。");
        Out($"after-cancel: Ok={rn2.Ok} Text=<<<{rn2.Text}>>> cumulative={UsageLedger.CumulativeTokens(s)}");
        Check("取消后闸门已释放，下一次正常翻译成功并入账一次（累计 126）",
            rn2.Ok && rn2.Text.Contains("勇士") && rn2.Text.StartsWith("【模拟】") && _mock.RequestCount == afterCancelReq + 1 && UsageLedger.CumulativeTokens(s) == 126 && s.UsageRequestsTotal == 3,
            $"Ok={rn2.Ok} Text=<<<{rn2.Text}>>> cumulative={UsageLedger.CumulativeTokens(s)} requests={s.UsageRequestsTotal}");

        // 12.6 已取消令牌
        Section("6. 已取消令牌（预检）：0 请求、不增 usage");
        var reqBeforePre = _mock.RequestCount;
        var usageBeforePre = UsageLedger.CumulativeTokens(s);
        using var preCts = new CancellationTokenSource();
        preCts.Cancel();
        var rpre = await vm.TranslateClipboardTextAsync("どんなテキストでも", preCts.Token);
        Out($"rpre(canceled token): Ok={rpre.Ok} IsCanceled={rpre.IsCanceled} Error=<<<{rpre.Error}>>> ms={rpre.ElapsedMs}");
        Check("已取消令牌立即返回 IsCanceled 中文错误", !rpre.Ok && rpre.IsCanceled && rpre.Error.Contains("取消") && rpre.Text.Length == 0, $"Error=<<<{rpre.Error}>>>");
        Check("已取消令牌不发出任何 provider 请求、不入账", _mock.RequestCount == reqBeforePre && UsageLedger.CumulativeTokens(s) == usageBeforePre,
            $"mockReq {reqBeforePre}->{_mock.RequestCount} cumulative={UsageLedger.CumulativeTokens(s)}");

        // 12.7 空/纯空白/null
        Section("7. 空文本/纯空白/null：Ok=true、Text 空、0 请求、0 usage");
        var reqBeforeEmpty = _mock.RequestCount;
        var usageBeforeEmpty = UsageLedger.CumulativeTokens(s);
        var re = await vm.TranslateClipboardTextAsync("");
        var rw = await vm.TranslateClipboardTextAsync(" \t\r\n\u3000 ");
        var rnull = await vm.TranslateClipboardTextAsync(null);
        Out($"empty: Ok={re.Ok} TextLen={re.Text.Length} Error=<<<{re.Error}>>>; whitespace: Ok={rw.Ok} TextLen={rw.Text.Length}; null: Ok={rnull.Ok} TextLen={rnull.Text.Length}");
        Check("空字符串返回 Ok=true、Text 为空、Error 为空、非取消、tokens=0", re.Ok && re.Text.Length == 0 && re.Error.Length == 0 && !re.CacheHit && !re.IsCanceled && re.TotalTokens == 0 && re.SourceText.Length == 0, $"Ok={re.Ok}");
        Check("纯空白（空格/制表/换行/全角空格）返回 Ok=true 空译文", rw.Ok && rw.Text.Length == 0 && rw.Error.Length == 0 && rw.SourceText.Length == 0, $"Ok={rw.Ok} SourceLen={rw.SourceText.Length}");
        Check("null 文本按空输入安全处理（不抛异常、不请求）", rnull.Ok && rnull.Text.Length == 0 && rnull.Error.Length == 0, $"Ok={rnull.Ok}");
        Check("空输入三类都未请求 provider、未增加 usage", _mock.RequestCount == reqBeforeEmpty && UsageLedger.CumulativeTokens(s) == usageBeforeEmpty,
            $"mockReq {reqBeforeEmpty}->{_mock.RequestCount} cumulative={UsageLedger.CumulativeTokens(s)}");

        // 12.8 超长
        Section("8. 超长文本：超过 100,000 字符直接拒绝，0 请求、0 usage");
        var tooLong = new string('あ', MainViewModel.ClipboardTranslateMaxChars + 1);
        var reqBeforeLong = _mock.RequestCount;
        var usageBeforeLong = UsageLedger.CumulativeTokens(s);
        var rl = await vm.TranslateClipboardTextAsync(tooLong);
        Out($"rlong: Ok={rl.Ok} Error=<<<{rl.Error}>>> SourceLen={rl.SourceText.Length} ms={rl.ElapsedMs}");
        Check("超长（100,001 字符）返回 Ok=false、Text 为空、非取消非预算", !rl.Ok && rl.Text.Length == 0 && !rl.IsCanceled && !rl.IsBudgetBlocked, $"Ok={rl.Ok} IsCanceled={rl.IsCanceled}");
        Check("超长错误为中文并含实际长度/上限提示", rl.Error.Contains("文本过长") && rl.Error.Contains("100,001") && rl.Error.Contains("100,000") && rl.Error.Contains("上限"), "Error=<<<" + rl.Error + ">>>");
        Check("超长拒绝时未请求 provider、未增加 usage、SourceText 完整保留", _mock.RequestCount == reqBeforeLong && UsageLedger.CumulativeTokens(s) == usageBeforeLong && rl.SourceText.Length == tooLong.Length,
            $"mockReq {reqBeforeLong}->{_mock.RequestCount} cumulative={UsageLedger.CumulativeTokens(s)}");

        // 12.9 术语范围（SelectedGame.Id 快照）
        Section("9. 术语作用域：SelectedGame.Id 生效的本游戏/全局术语保护，其它游戏术语不串用");
        var scopeText = "勇者と村人が薬草を持っている。";
        var rd = await vm.TranslateClipboardTextAsync(scopeText);
        var recvD = _mock.LastReceived();
        Out($"scope: Ok={rd.Ok} Text=<<<{rd.Text}>>> provider_received=<<<{recvD}>>>");
        Check("本游戏术语「勇者」与全局术语「薬草」均被保护并还原",
            rd.Ok && rd.Text.Contains("勇士") && rd.Text.Contains("药草") && !rd.Text.Contains('〖') && !rd.Text.Contains('⟦')
            && Regex.Matches(recvD, "(〖[0-9]+〗|⟦[0-9]+⟧)").Count == 2 && !recvD.Contains("勇者") && !recvD.Contains("薬草"),
            $"Text=<<<{rd.Text}>>>");
        Check("其它游戏的术语「村人」不生效（原文直接送 provider，未被占位）", recvD.Contains("村人") && !recvD.Contains("村民"), "received=<<<" + recvD + ">>>");

        // 12.10 并发相同新文本
        Section("10. 并发相同新文本：串行化后恰好 1 次 provider 请求、1 次缓存命中、usage 只入账一次");
        var burstText = "これは同時テストです。";
        var reqBeforeBurst = _mock.RequestCount;
        var usageBeforeBurst = UsageLedger.CumulativeTokens(s);
        var requestsBeforeBurst = s.UsageRequestsTotal;
        var b1 = vm.TranslateClipboardTextAsync(burstText);
        var b2 = vm.TranslateClipboardTextAsync(burstText);
        var burst = await Task.WhenAll(b1, b2);
        var hitCount = burst.Count(x => x.CacheHit);
        Out($"burst: [0] Ok={burst[0].Ok} CacheHit={burst[0].CacheHit} Text=<<<{burst[0].Text}>>>; [1] Ok={burst[1].Ok} CacheHit={burst[1].CacheHit} Text=<<<{burst[1].Text}>>>; mockReq {reqBeforeBurst}->{_mock.RequestCount}; cumulative {usageBeforeBurst}->{UsageLedger.CumulativeTokens(s)}");
        Check("并发两次均成功且译文一致（含一个缓存命中）", burst.All(x => x.Ok && x.Text == "【模拟】这是并发测试。") && hitCount == 1 && burst.Any(x => !x.CacheHit), $"hitCount={hitCount}");
        Check("并发两次只发出 1 次 provider 请求、只入账一次（本次 +42）", _mock.RequestCount == reqBeforeBurst + 1 && UsageLedger.CumulativeTokens(s) == usageBeforeBurst + 42 && s.UsageRequestsTotal == requestsBeforeBurst + 1,
            $"mockReq={_mock.RequestCount} cumulative={UsageLedger.CumulativeTokens(s)} requests={s.UsageRequestsTotal}");

        // 12.11 配置错误（缺 Key）：中文错误、0 请求
        Section("11. 配置错误（未填 API Key）：中文错误、0 请求、不增 usage");
        var savedKey = s.GetProvider("openai").ApiKey;
        s.GetProvider("openai").ApiKey = "";
        var reqBeforeNoKey = _mock.RequestCount;
        var usageBeforeNoKey = UsageLedger.CumulativeTokens(s);
        var rk = await vm.TranslateClipboardTextAsync("これはキーなしテストです。");
        s.GetProvider("openai").ApiKey = savedKey;
        Out($"no-key: Ok={rk.Ok} Error=<<<{rk.Error}>>> mockReq={_mock.RequestCount}");
        Check("缺少 API Key 时返回中文 Error 且不抛异常", !rk.Ok && rk.Text.Length == 0 && rk.Error.Contains("翻译服务返回错误") && rk.Error.Contains("未填写 API Key"), "Error=<<<" + rk.Error.Replace("\n", "\\n") + ">>>");
        Check("缺少 API Key 在发请求前失败：0 新请求、不增 usage", _mock.RequestCount == reqBeforeNoKey && UsageLedger.CumulativeTokens(s) == usageBeforeNoKey,
            $"mockReq={_mock.RequestCount} cumulative={UsageLedger.CumulativeTokens(s)}");

        // 12.12 不修改项目/游戏/术语表/游戏库文件 + 最终持久化对账
        Section("12. 文件隔离与最终持久化对账");
        var gameAfter = HashTree(_gameDir);
        var projectAfter = HashTree(AppPaths.ProjectsDir);
        Out("game diff: " + HashDiff(gameBefore, gameAfter));
        Out("project diff: " + HashDiff(projectBefore, projectAfter));
        Check("游戏目录 fixture 文件内容全部未被修改/新增", SameHashes(gameBefore, gameAfter), HashDiff(gameBefore, gameAfter));
        Check("隔离项目目录（真实 ProjectStore.Save 产物）未被修改/新增", SameHashes(projectBefore, projectAfter), HashDiff(projectBefore, projectAfter));
        Check("术语表文件未被保存/改写（保护只发生在内存快照）", Sha(AppPaths.GlossaryFile) == glossaryBefore, "glossary sha unchanged");
        Check("游戏库 library.json 未被修改", Sha(AppPaths.LibraryFile) == libraryBefore, "library sha unchanged");
        Check("整个流程始终未启动本机翻译服务，也未占用被 blocker 占住的端口", !vm.LocalServerRunning, $"LocalServerRunning={vm.LocalServerRunning}");

        var expectedCumulative = 30 /*r1*/ + 30 /*rr*/ + 30 /*after-cancel*/ + 30 /*scope*/ + 30 /*burst*/;
        var expectedCompletion = 12 * 5;
        var expectedRequests = 5;
        var diskFinal = ReadPersistedUsage(out var dpFinal, out var dcFinal, out var drFinal, out var dbFinal);
        Out($"final ledger(in-mem): prompt={s.UsagePromptTokensTotal} completion={s.UsageCompletionTokensTotal} requests={s.UsageRequestsTotal} cumulative={UsageLedger.CumulativeTokens(s)}; {diskFinal}");
        Check("最终内存总账 = 150/60/5（五次计费成功请求，各 +30/+12/+1 次）",
            UsageLedger.CumulativeTokens(s) == expectedCumulative + expectedCompletion && s.UsagePromptTokensTotal == expectedCumulative && s.UsageCompletionTokensTotal == expectedCompletion && s.UsageRequestsTotal == expectedRequests,
            $"prompt={s.UsagePromptTokensTotal} completion={s.UsageCompletionTokensTotal} requests={s.UsageRequestsTotal} cumulative={UsageLedger.CumulativeTokens(s)}");
        Check("最终磁盘 settings.json 与内存总账完全一致（usage 不重复、不丢失）",
            dpFinal == s.UsagePromptTokensTotal && dcFinal == s.UsageCompletionTokensTotal && drFinal == s.UsageRequestsTotal,
            diskFinal + " vs mem(" + s.UsagePromptTokensTotal + "/" + s.UsageCompletionTokensTotal + "/" + s.UsageRequestsTotal + ")");
        Check("mock provider 总请求数 = 7（5 次成功计费 + 1 次 HTTP 500 失败 + 1 次在途取消，无其它请求）", _mock.RequestCount == 7, "mockReq=" + _mock.RequestCount + " received=" + _mock.ReceivedSnapshot().Count);

        return _fail == 0 ? 0 : 1;
    }
}
