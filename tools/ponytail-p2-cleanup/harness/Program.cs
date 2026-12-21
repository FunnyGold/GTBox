using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.Core;
using GTBox.Core.CommandLine;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Runtime;
using GTBox.Core.Saves;
using GTBox.Core.Storage;

Console.OutputEncoding = new UTF8Encoding(false);
if (args.Length == 0)
{
    Console.Error.WriteLine("usage: xunity | cli-once <workDir> | godot-preview <label> <exe> <project.json> | godot-runcopy-synthetic <workDir>");
    return 1;
}
try
{
    switch (args[0])
    {
        case "xunity":
            await CheckXUnity();
            break;
        case "cli-once" when args.Length >= 2:
            await CheckCliOnce(args[1]);
            break;
        case "godot-preview" when args.Length >= 4:
            CheckGodotPreview(args[1], args[2], args[3]);
            break;
        case "godot-runcopy-synthetic" when args.Length >= 2:
            CheckGodotRunCopySynthetic(args[1]);
            break;
        default:
            Console.Error.WriteLine("unknown command or missing args");
            return 1;
    }
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine("FAIL: " + ex);
    return 1;
}

static void Require(bool ok, string message)
{
    if (!ok) throw new InvalidOperationException(message);
}

static int QueueCount(XUnityBackendServer server, string field)
{
    var queue = typeof(XUnityBackendServer).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(server)!;
    return (int)queue.GetType().GetProperty("Count")!.GetValue(queue)!;
}

static async Task CheckXUnity()
{
    var project = new TranslationProject { GameId = "p2-xunity", GameTitle = "P2 XUnity", EngineId = "unity", SourceLang = "en", TargetLang = "zh-CN" };
    for (var i = 0; i < 3; i++)
        project.Segments.Add(new Segment { Id = "s" + i, File = "x", Locator = i.ToString(), Original = "Line " + i, Translated = "译文" + i, Kind = "message" });
    using var http = new HttpClient();
    async Task<string> Get(XUnityBackendServer s, string text) => await http.GetStringAsync(s.Url + "?from=en&to=zh&text=" + Uri.EscapeDataString(text));

    // 1) 复现 review 的 GUI 不 drain：5 请求 → +200 未命中 → 总 1000 未命中。
    using var gui = new XUnityBackendServer { MissStatus = 200 };
    gui.Load(project);
    Require(gui.Start(0), "GUI 服务未启动");
    for (var i = 0; i < 5; i++)
    {
        var resp = await Get(gui, i % 3 == 0 ? "Line 1" : "Unseen " + i);
        Require(i % 3 == 0 ? resp == "译文1" : resp == "Unseen " + i, "初始5请求响应错误 i=" + i);
    }
    Require(gui.Hits == 2 && gui.Misses == 3 && QueueCount(gui, "_hitHistory") == 2 && QueueCount(gui, "_missHistory") == 3,
        $"初始5请求语义/计数异常 hits={gui.Hits} misses={gui.Misses} qh={QueueCount(gui, "_hitHistory")} qm={QueueCount(gui, "_missHistory")}");
    Require(gui.LastHit == ("Line 1", "译文1"), "LastHit 语义改变");
    Console.WriteLine($"[XUnity] 初始5请求: Hits={gui.Hits} Misses={gui.Misses} queuedHits={QueueCount(gui, "_hitHistory")} queuedMisses={QueueCount(gui, "_missHistory")} LastHit={gui.LastHit}");
    for (var i = 0; i < 200; i++) await Get(gui, "Repeated unseen " + i);
    Require(gui.Misses == 203 && QueueCount(gui, "_missHistory") == 203 && QueueCount(gui, "_hitHistory") == 2 && QueueCount(gui, "_missHistory") <= 512,
        "200次追加后队列异常");
    Console.WriteLine($"[XUnity] 再200未命中: Hits={gui.Hits} Misses={gui.Misses} queuedHits={QueueCount(gui, "_hitHistory")} queuedMisses={QueueCount(gui, "_missHistory")}");
    for (var i = 0; i < 797; i++) await Get(gui, "Overflow miss " + i);
    var queuedAt1000 = QueueCount(gui, "_missHistory");
    Require(gui.Misses == 1000 && gui.Hits == 2 && queuedAt1000 == 512 && queuedAt1000 <= 512,
        $"总1000未命中后未限长 misses={gui.Misses} qm={QueueCount(gui, "_missHistory")}");
    var drainedMisses = new List<string>();
    while (gui.TryTakeMiss(out var miss)) drainedMisses.Add(miss);
    Require(drainedMisses.Count == 512 && drainedMisses[0] == "Overflow miss 285" && drainedMisses[^1] == "Overflow miss 796" && !gui.TryTakeMiss(out _),
        "miss FIFO 尾窗口/取空语义异常");
    Console.WriteLine($"[XUnity] 总1000未命中: Hits={gui.Hits} Misses={gui.Misses} queuedHits={QueueCount(gui, "_hitHistory")} queuedMisses={queuedAt1000} 窗口首={drainedMisses[0]} 窗口尾={drainedMisses[^1]} drained={drainedMisses.Count}");

    // 2) 命中队列同样限长，LastHit 仍为最新一条。
    using var hits = new XUnityBackendServer { MissStatus = 200 };
    hits.Load(project);
    Require(hits.Start(0), "命中测试服务未启动");
    for (var i = 0; i < 1000; i++) await Get(hits, i % 2 == 0 ? "Line 0" : "Line 1");
    var queuedHitsAt1000 = QueueCount(hits, "_hitHistory");
    Require(hits.Hits == 1000 && hits.Misses == 0 && queuedHitsAt1000 == 512 && hits.LastHit == ("Line 1", "译文1"),
        "1000命中队列/LastHit异常");
    var drainedHits = new List<(string source, string translated)>();
    while (hits.TryTakeHit(out var hit)) drainedHits.Add(hit);
    Require(drainedHits.Count == 512 && drainedHits[0] == ("Line 0", "译文0") && drainedHits[^1] == ("Line 1", "译文1") && !hits.TryTakeHit(out _),
        "hit FIFO 尾窗口/取空语义异常");
    Console.WriteLine($"[XUnity] 1000命中: Hits={hits.Hits} Misses={hits.Misses} queuedHits={queuedHitsAt1000} LastHit={hits.LastHit} 窗口首={drainedHits[0]} 窗口尾={drainedHits[^1]} drained={drainedHits.Count}");

    // 3) 模拟 CLI 的逐条 drain：1000 次请求（500 命中 + 500 未命中）在同一次消费窗口内全部可取。
    using var cli = new XUnityBackendServer { MissStatus = 200 };
    cli.Load(project);
    Require(cli.Start(0), "CLI 模拟服务未启动");
    for (var i = 0; i < 500; i++) await Get(cli, i % 2 == 0 ? "Line 0" : "Line 1");
    for (var i = 0; i < 500; i++) await Get(cli, "Cli miss " + i);
    Require(cli.Hits == 500 && cli.Misses == 500 && QueueCount(cli, "_hitHistory") == 500 && QueueCount(cli, "_missHistory") == 500, "CLI 窗口入队异常");
    var cliHitLines = 0;
    while (cli.TryTakeHit(out _)) cliHitLines++;
    var cliMissLines = 0;
    while (cli.TryTakeMiss(out _)) cliMissLines++;
    Require(cliHitLines == 500 && cliMissLines == 500 && cli.Hits == 500 && cli.Misses == 500 && !cli.TryTakeHit(out _) && !cli.TryTakeMiss(out _),
        "CLI 逐条 drain 未全量");
    Console.WriteLine($"[XUnity] CLI drain模拟: 1000请求(500命中/500未命中) -> 逐条可取 {cliHitLines}+{cliMissLines} 条; Hits={cli.Hits} Misses={cli.Misses}; 取后空={QueueCount(cli, "_hitHistory")}/{QueueCount(cli, "_missHistory")}");

    // 4) 并发入队也只能留下 512 条（生产者互斥）。
    using var concurrent = new XUnityBackendServer { MissStatus = 200 };
    concurrent.Load(project);
    Require(concurrent.Start(0), "并发测试服务未启动");
    var workers = Enumerable.Range(0, 16).Select(async w =>
    {
        for (var i = 0; i < 64; i++) await Get(concurrent, "Concurrent " + w + "-" + i);
    });
    await Task.WhenAll(workers);
    Require(concurrent.Misses == 1024 && concurrent.Hits == 0 && QueueCount(concurrent, "_missHistory") == 512,
        $"并发入队越界 misses={concurrent.Misses} qm={QueueCount(concurrent, "_missHistory")}");
    Console.WriteLine($"[XUnity] 并发1024未命中: Misses={concurrent.Misses} queuedMisses={QueueCount(concurrent, "_missHistory")} (<=512)");
}

static async Task CheckCliOnce(string workDir)
{
    var root = Path.GetFullPath(workDir);
    if (Directory.Exists(root)) Directory.Delete(root, true);
    var gameDir = Path.Combine(root, "game");
    Directory.CreateDirectory(Path.Combine(gameDir, "P2Game_Data"));
    var exePath = Path.Combine(gameDir, "P2Game.exe");
    File.WriteAllText(exePath, "MZ fake unity exe");
    File.WriteAllText(Path.Combine(gameDir, "P2Game_Data", "globalgamemanagers"), "x");
    Environment.SetEnvironmentVariable("GTBOX_DATA_DIR", Path.Combine(root, "data"));
    AppPaths.Initialize();
    Require(AppPaths.DataDir.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), "CLI 测试数据目录未隔离: " + AppPaths.DataDir);
    var detection = EngineDetector.Detect(exePath);
    Require(detection.EngineId == "unity", "伪Unity夹具未被识别: " + detection.EngineId);
    var gameId = LibraryStore.ComputeId(detection.ExePath);
    var project = new TranslationProject { GameId = gameId, GameTitle = "P2 CLI", EngineId = "unity", SourceLang = "en", TargetLang = "zh-CN" };
    for (var i = 0; i < 2; i++)
        project.Segments.Add(new Segment { Id = "cli-" + i, File = "x", Locator = i.ToString(), Original = "Line " + i, Translated = "译文" + i, Kind = "message" });
    Require(ProjectStore.Save(project), "CLI 夹具项目保存失败");
    Require(ProjectStore.Load(gameId)?.Segments.Count == 2, "CLI 夹具项目回转失败");
    int port;
    using (var probe = new TcpListener(IPAddress.Loopback, 0))
    {
        probe.Start();
        port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
    }
    var originalOut = Console.Out;
    var captured = new SignalTextWriter();
    Console.SetOut(captured);
    int exit;
    try
    {
        var run = Task.Run(() => XunityServeCommand.Run(new[] { "--game", exePath, "--port", port.ToString(), "--once" }));
        await captured.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        using var http = new HttpClient();
        var workers = Enumerable.Range(0, 8).Select(async w =>
        {
            for (var i = 0; i < 50; i++)
            {
                var hit = i % 2 == 0;
                var text = hit ? (w % 2 == 0 ? "Line 0" : "Line 1") : $"CLI miss {w}-{i}";
                var resp = await http.GetStringAsync($"http://127.0.0.1:{port}/?from=en&to=zh&text={Uri.EscapeDataString(text)}");
                var expected = hit ? (w % 2 == 0 ? "译文0" : "译文1") : text;
                if (resp != expected) throw new InvalidOperationException("CLI 响应错误: " + text);
            }
        });
        await Task.WhenAll(workers);
        exit = await run.WaitAsync(TimeSpan.FromSeconds(10));
    }
    finally
    {
        Console.SetOut(originalOut);
    }
    var output = captured.ToString();
    var lines = output.Replace("\r\n", "\n").Split('\n');
    var hitLines = lines.Count(l => l.StartsWith("  命中 ", StringComparison.Ordinal));
    var missLines = lines.Count(l => l.StartsWith("  未命中 ", StringComparison.Ordinal));
    Require(exit == 0 && hitLines == 200 && missLines == 200 && output.Contains("结束：命中 200 次，未命中 200 次。"),
        $"CLI 实际逐条输出异常 exit={exit} hitLines={hitLines} missLines={missLines} outputTail={string.Join(" | ", lines.TakeLast(6))}");
    Console.WriteLine($"[CLI --once 实跑] exit={exit} 总请求=400 (200命中+200未命中) 逐条日志: 命中行={hitLines} 未命中行={missLines}");
    Console.WriteLine("  " + lines.First(l => l.Contains("XUnity 后端已启动")).Trim());
    Console.WriteLine("  " + lines.First(l => l.StartsWith("  命中 ", StringComparison.Ordinal)).Trim());
    Console.WriteLine("  " + lines.First(l => l.StartsWith("  未命中 ", StringComparison.Ordinal)).Trim());
    Console.WriteLine("  " + lines.Last(l => l.Contains("结束：")).Trim());
}

static Dictionary<string, string> HashTargets(string exePath)
{
    var result = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    var files = new List<string> { exePath };
    var dir = Path.GetDirectoryName(exePath)!;
    files.AddRange(Directory.EnumerateFiles(dir, "*.pck", SearchOption.TopDirectoryOnly));
    foreach (var f in files.Distinct(StringComparer.OrdinalIgnoreCase))
    {
        using var stream = File.OpenRead(f);
        result[f] = Convert.ToHexString(SHA256.HashData(stream));
    }
    return new Dictionary<string, string>(result);
}

static void CheckGodotPreview(string label, string exePath, string projectPath)
{
    var jsonOpts = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    var project = JsonSerializer.Deserialize<TranslationProject>(File.ReadAllText(projectPath), new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true
    }) ?? throw new InvalidOperationException("project JSON 读取失败");
    var game = new GameEntry
    {
        Id = label, Title = label, EngineId = "godot", EngineName = "Godot",
        ExePath = Path.GetFullPath(exePath), RootDir = Path.GetDirectoryName(Path.GetFullPath(exePath))!
    };
    var before = HashTargets(game.ExePath);
    var stats = new GodotPatchStats();
    var sw = Stopwatch.StartNew();
    var patch = new GodotAdapter().ApplyCore(game, project, new PatchOptions { PreviewOnly = true, CreateBackup = false, ClearReadOnly = false },
        null, CancellationToken.None, mergeI18nInPlace: true, safeTextOnly: true, statsArg: stats);
    sw.Stop();
    var after = HashTargets(game.ExePath);
    var sameHashes = before.Count == after.Count && before.All(kv => after.TryGetValue(kv.Key, out var h) && h == kv.Value);
    var excluded = project.Segments.Count(s => s.Excluded);
    var excludedFilled = project.Segments.Count(s => s.Excluded && s.HasTranslation);
    Require(sameHashes, "只读预览后样本哈希发生变化！" + label);
    var result = new
    {
        label,
        projectPath,
        exePath = game.ExePath,
        previewOnly = true,
        sampleHashesUnchanged = sameHashes,
        hashes = before,
        elapsedMs = sw.ElapsedMilliseconds,
        segmentsTotal = project.Segments.Count,
        excluded,
        excludedFilled,
        patch.FilesChanged,
        patch.ValuesChanged,
        changedPaths = patch.ChangedPaths.ToArray(),
        stats,
        warnings = patch.Warnings
    };
    Console.WriteLine("=== godot-preview " + label + " ===");
    Console.WriteLine(JsonSerializer.Serialize(result, jsonOpts));
}

static void CheckGodotRunCopySynthetic(string workDir)
{
    var root = Path.GetFullPath(workDir);
    GTBox.Core.AppPaths.Initialize();
    var dataDir = Path.GetFullPath(GTBox.Core.AppPaths.DataDir);
    Require(dataDir.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase),
        $"GTBOX_DATA_DIR 必须位于隔离 workDir 内：{dataDir}");
    if (Directory.Exists(root)) Directory.Delete(root, true);
    var gameDir = Path.Combine(root, "game");
    var src = Path.Combine(root, "src");
    Directory.CreateDirectory(Path.Combine(src, "i18n"));
    Directory.CreateDirectory(gameDir);
    var utf8 = new UTF8Encoding(false);
    File.WriteAllText(Path.Combine(src, "keep.json"), """{"Hello":"Hello"}""", utf8);
    File.WriteAllText(Path.Combine(src, "excluded.json"), """{"Secret":"Secret"}""", utf8);
    File.WriteAllText(Path.Combine(src, "i18n", "en.json"), """{"Bye":"Bye"}""", utf8);
    var exePath = Path.Combine(gameDir, "FakeGodot.exe");
    File.WriteAllBytes(Path.Combine(gameDir, "game.pck"), GodotPck.FromDirectory(src).Build());
    File.WriteAllBytes(exePath, new byte[16]);
    var game = new GameEntry { Id = "p2-godot-stats", Title = "P2 Godot Stats", EngineId = "godot", EngineName = "Godot", ExePath = exePath, RootDir = gameDir };
    var project = new TranslationProject
    {
        GameId = game.Id, GameTitle = game.Title, EngineId = "godot", SourceLang = "en", TargetLang = "zh-CN",
        Segments =
        {
            new Segment { File = "pck|keep.json", Locator = "0", Original = "Hello", Translated = "你好", Kind = "message" },
            new Segment { File = "pck|excluded.json", Locator = "0", Original = "Secret", Translated = "机密", Kind = "message", Excluded = true },
            new Segment { File = "i18n/en.json", Locator = "Bye", Original = "Bye", Translated = "再见", Kind = "message", Excluded = true },
        }
    };
    var messages = new List<string>();
    var (ok, msg) = GodotRunCopy.Build(game, project, new Progress<string>(messages.Add));
    Require(ok, "GodotRunCopy.Build 失败: " + msg);
    var runDir = GodotRunCopy.RunDir(game);
    var meta = JsonNode.Parse(File.ReadAllText(Path.Combine(runDir, GodotRunCopy.MetaName)))!.AsObject();
    var after = GodotPck.Read(Path.Combine(runDir, "game.pck"));
    string Read(string name) => Encoding.UTF8.GetString(after.ReadData(after.Find(name)!));
    var keep = Read("keep.json");
    var excluded = Read("excluded.json");
    var i18n = Read("i18n/en.json");
    var filled = (int)meta["FilledTranslations"]!;
    var written = (int)meta["WrittenTranslations"]!;
    var skipped = (int)meta["SkippedOrUnmatched"]!;
    var totalEntries = (int)meta["ProjectEntriesTotal"]!;
    Require(filled == 1 && written == 1 && skipped == 0 && totalEntries == 3, $"meta 计数异常 filled={filled} written={written} skipped={skipped} total={totalEntries}");
    Require((string)meta["UnwrittenByReason"]!.AsObject().ToJsonString() == "{}", "meta UnwrittenByReason 应为空");
    Require((int)meta["ProjectEntriesByExt"]![".json"]! == 2 && (int)meta["ProjectEntriesByExt"]!["i18n/*.json"]! == 1, "meta 扩展分布异常");
    Require(keep.Contains("你好") && excluded == """{"Secret":"Secret"}""" && i18n == """{"Bye":"Bye"}""" && after.Find("i18n/zh_CN.json") is null,
        "run-copy 实际写入/排除语义异常");
    Require(msg.Contains("已填译文 1 条、实际写入 1 条、跳过/未匹配 0 条") && messages.Any(m => m.Contains("已排除 2 条已填译文")),
        "run-copy 覆盖文案/排除告警异常: " + msg);
    Console.WriteLine("[GodotRunCopy] 合成样本（2 条 Excluded 已填译文 + 1 条正常）:");
    Console.WriteLine("  ok=" + ok + " filled=" + filled + " written=" + written + " skipped=" + skipped + " totalEntries=" + totalEntries);
    Console.WriteLine("  meta.ProjectEntriesByExt=" + meta["ProjectEntriesByExt"]!.ToJsonString());
    Console.WriteLine("  meta.UnwrittenByReason=" + meta["UnwrittenByReason"]!.ToJsonString());
    Console.WriteLine("  keep.json=" + keep + " excluded.json=" + excluded + " i18n/en.json=" + i18n + " zh_CN存在=" + (after.Find("i18n/zh_CN.json") is not null));
    Console.WriteLine("  message=" + msg);
    foreach (var w in messages.Where(m => m.Contains("已排除") || m.Contains("已填译文"))) Console.WriteLine("  warn/progress=" + w);
}

sealed class SignalTextWriter : StringWriter
{
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public override void WriteLine(string? value)
    {
        base.WriteLine(value);
        if (value?.Contains("XUnity 后端已启动") == true) Started.TrySetResult();
    }
}
