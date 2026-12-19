using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Runtime;
using GTBox.Core.Saves;

// P2-A 真实样本回归：
//   godot <隔离副本 exe> <隔离 data 目录> <隔离 APPDATA> <输出目录>
//   probe-godot <隔离副本 exe>
//   unity <隔离副本游戏目录> <隔离 data 目录> <输出目录> <项目JSON或"auto"> [启动秒数]
// 不改原样本，不读写 H；所有写操作仅发生在传入的隔离目录。
Console.OutputEncoding = new UTF8Encoding(false);

var mode = args.Length > 0 ? args[0] : "";
if (mode == "probe-godot") { ProbeGodot(args[1]); return 0; }
if (mode == "godot") return await RunGodot(args[1], args[2], args[3], args[4]);
if (mode == "unity") return await RunUnity(args[1], args[2], args[3], args.Length > 4 ? args[4] : "auto", args.Length > 5 ? int.Parse(args[5]) : 45);
Console.WriteLine("未知模式：" + mode);
return 2;

static string Sha256(string path)
{
    using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
    return Convert.ToHexString(SHA256.HashData(fs));
}

static bool ContainsBytes(string path, byte[] needle)
{
    using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
    var buf = new byte[1 << 20];
    var carry = Array.Empty<byte>();
    int n;
    while ((n = fs.Read(buf, 0, buf.Length)) > 0)
    {
        var chunk = new byte[carry.Length + n];
        Buffer.BlockCopy(carry, 0, chunk, 0, carry.Length);
        Buffer.BlockCopy(buf, 0, chunk, carry.Length, n);
        for (int i = 0; i + needle.Length <= chunk.Length; i++)
        {
            int k = 0;
            while (k < needle.Length && chunk[i + k] == needle[k]) k++;
            if (k == needle.Length) return true;
        }
        var keep = Math.Min(needle.Length + 8, chunk.Length);
        carry = new byte[keep];
        Buffer.BlockCopy(chunk, chunk.Length - keep, carry, 0, keep);
    }
    return false;
}

static void ProbeGodot(string exe)
{
    var gameDir = Path.GetDirectoryName(Path.GetFullPath(exe))!;
    var game = new GameEntry { Id = "gf-probe", Title = "Going Flat", EngineId = "godot", EngineName = "Godot", RootDir = gameDir, ExePath = exe };
    Console.WriteLine("exe=" + exe + " size=" + new FileInfo(exe).Length);
    Console.WriteLine("SupportsPathOverrides=" + GodotOverlay.SupportsPathOverrides(game));
    var found = GodotAdapter.FindPack(game, out var err);
    Console.WriteLine("FindPack=" + (found?.source ?? "null") + " err=" + err);
    if (found is null) return;
    var (pck, source) = found.Value;
    Console.WriteLine($"pck source={source} IsEmbedded={pck.IsEmbedded} FormatVersion={pck.FormatVersion} GodotVersion={pck.GodotVersion} flags={pck.PackFlags} entries={pck.Entries.Count}");
    Console.WriteLine("i18n entries:");
    foreach (var e in pck.Entries.Where(e => e.Path.StartsWith("i18n/", StringComparison.OrdinalIgnoreCase)))
        Console.WriteLine($"  {e.Path} size={e.Size} flags={e.Flags}");
    var en = pck.Find("i18n/en.json");
    if (en is null) { Console.WriteLine("no i18n/en.json"); return; }
    var raw = pck.ReadData(en);
    Console.WriteLine("i18n/en.json raw bytes=" + raw.Length + " head=" + Encoding.UTF8.GetString(raw, 0, Math.Min(160, raw.Length)));
    var obj = JsonNode.Parse(raw) as JsonObject;
    Console.WriteLine("entries=" + (obj?.Count ?? -1));
    var keys = new[] { "adult story", "Going Flat", "18 or older", "BEFORE WE START", "Start", "Continue", "Settings", "New Game", "Quit", "Options", "Language" };
    foreach (var k in keys)
    {
        var hits = obj!.Where(kv => (kv.Value?.GetValue<string>() ?? "").Contains(k, StringComparison.OrdinalIgnoreCase)).Take(8).ToList();
        foreach (var kv in hits) Console.WriteLine($"  [{k}] {kv.Key} => {kv.Value}");
    }
}

static async Task<int> RunGodot(string exe, string dataDir, string appData, string outDir)
{
    Directory.CreateDirectory(dataDir);
    Directory.CreateDirectory(appData);
    Directory.CreateDirectory(outDir);
    AppPaths.Initialize(dataDir);
    Console.WriteLine($"[env] AppPaths.DataDir={AppPaths.DataDir}");
    var gameDir = Path.GetDirectoryName(Path.GetFullPath(exe))!;
    var overlay = GodotOverlay.OverlayPath(new GameEntry { RootDir = gameDir })!;
    var log = new StringBuilder();
    void L(string s) { log.AppendLine(s); Console.WriteLine(s); }
    L($"[{DateTimeOffset.Now:O}] Godot 真实样本回归（隔离副本）");
    L("exe=" + exe);
    L("exe size=" + new FileInfo(exe).Length);
    var hashBefore = Sha256(exe);
    L("exe sha256(before)=" + hashBefore);
    L("existing overlay before run=" + File.Exists(overlay));
    var game = new GameEntry { Id = "going-flat-p2", Title = "Going Flat", EngineId = "godot", EngineName = "Godot", RootDir = gameDir, ExePath = exe };

    L("SupportsPathOverrides=" + GodotOverlay.SupportsPathOverrides(game));
    var found0 = GodotAdapter.FindPack(game, out var err0);
    L("FindPack(initial)=" + (found0?.source ?? "null") + " err=" + err0);
    if (found0 is null) { File.WriteAllText(Path.Combine(outDir, "godot-run.txt"), log.ToString()); return 1; }
    var (pck0, src0) = found0.Value;
    L($"pck source={src0} IsEmbedded={pck0.IsEmbedded} FormatVersion={pck0.FormatVersion} GodotVersion={pck0.GodotVersion} entries={pck0.Entries.Count}");

    // 1) 对真实样本跑一次真实 Extract，得到项目条目（只读副本 exe）。
    var extractGate = Stopwatch.StartNew();
    var ext = new GodotAdapter().Extract(game, new ExtractionOptions(), null, default);
    L($"Extract: files={ext.FilesScanned} segments={ext.Segments.Count} warnings={ext.Warnings.Count} in {extractGate.Elapsed.TotalSeconds:0.0}s");
    var i18nSegs = ext.Segments.Where(s => string.Equals(s.File, "i18n/en.json", StringComparison.OrdinalIgnoreCase)).ToList();
    L("i18n/en.json segments=" + i18nSegs.Count);
    // 选择门槛页的成人内容声明（旧文档记录为画面可见）+ 若干同为 i18n 的标题/按钮串作为真实项目。
    var wanted = new (string match, string translated)[]
    {
        ("Going Flat is an adult story with explicit content.", "【GT测】这是一部成人向作品，包含露骨内容。"),
        ("Are you 18 or older?", "【GT测】你已满18岁吗？"),
        ("Yes, I am 18 or older", "【GT测】是，我已满18岁"),
        ("Before we start", "【GT测】开始之前"),
        ("GOING FLAT", "【GT测】一路平胸"),
        ("New game", "【GT测】新游戏"),
    };
    var project = new TranslationProject
    {
        GameId = "going-flat-p2", GameTitle = "Going Flat", EngineId = "godot",
        SourceLang = "en", TargetLang = "zh-CN", ProviderId = "manual",
        Segments = new List<Segment>()
    };
    foreach (var (match, translated) in wanted)
    {
        var seg = i18nSegs.FirstOrDefault(s => string.Equals(s.Original?.Trim(), match, StringComparison.OrdinalIgnoreCase))
                  ?? i18nSegs.FirstOrDefault(s => (s.Original ?? "").Contains(match, StringComparison.OrdinalIgnoreCase));
        if (seg is null) { L($"[pick miss] {match}"); continue; }
        if (project.Segments.Contains(seg)) { L($"[pick dup-skip] {match} -> same locator as previous"); continue; }
        seg.Translated = translated;
        project.Segments.Add(seg);
        L($"[pick] locator={seg.Locator} original={seg.Original} translated={seg.Translated}");
    }
    if (project.Segments.Count == 0) { L("没有选中任何 i18n 条目，停止"); File.WriteAllText(Path.Combine(outDir, "godot-run.txt"), log.ToString()); return 1; }
    L("project marked segments=" + project.Segments.Count + " => " + string.Join(" | ", project.Segments.Select(s => s.Translated)));

    // 2) 先直接调一次 GodotOverlay.Build 记录真实 ValuesChanged 文案（Prepare 内部同一路径，但不返回该数字）。
    {
        var sw = Stopwatch.StartNew();
        var progress = new SyncProgress(msg => L("  [build-progress] " + msg));
        var (ok, msg) = GodotOverlay.Build(game, project, progress);
        L($"Build#0 direct: ok={ok} in {sw.Elapsed.TotalSeconds:0.0}s msg={msg}");
        L($"Build#0 overlay exists={File.Exists(overlay)} size={(File.Exists(overlay) ? new FileInfo(overlay).Length : 0)} sha256={(File.Exists(overlay) ? Sha256(overlay) : "-")}");
    }

    // 3) 新 Prepare 连续三轮（每轮后从 FindPack / overlay 内容 / 真实启动验证）。
    var markers = project.Segments.Select(s => Encoding.UTF8.GetBytes(s.Translated!)).ToArray();
    for (int round = 1; round <= 3; round++)
    {
        L($"===== Prepare round {round} =====");
        var sw = Stopwatch.StartNew();
        var prep = RuntimeTranslationPrep.Prepare(game, project);
        L($"Prepare#{round}: Failure={prep.Failure} NeedsFileWriteback={prep.NeedsFileWriteback} ExtraArgs={prep.ExtraArgs} Summary={prep.Summary} in {sw.Elapsed.TotalSeconds:0.0}s");
        prep.Dispose();
        var found = GodotAdapter.FindPack(game, out var err);
        var src = found?.source ?? "null";
        L($"FindPack#{round}: source={src} IsGeneratedOverlayPath={GodotOverlay.IsGeneratedOverlayPath(src)} sameAsExe={string.Equals(Path.GetFullPath(src), Path.GetFullPath(exe), StringComparison.OrdinalIgnoreCase)} err={err}");
        var exists = File.Exists(overlay);
        L($"Overlay#{round}: exists={exists} path={overlay} size={(exists ? new FileInfo(overlay).Length : 0)} sha256={(exists ? Sha256(overlay) : "-")}");
        if (exists)
        {
            L($"Overlay#{round}: every-translation-marker-present={markers.All(m => ContainsBytes(overlay, m))} exe-contains-marker(before launch)={ContainsBytes(exe, markers[0])}");
            // 直接从覆盖包读取 i18n/en.json 验证译文值
            try
            {
                var opck = GodotPck.Read(overlay);
                var en = opck.Find("i18n/en.json");
                if (en is not null)
                {
                    var obj = JsonNode.Parse(opck.ReadData(en)) as JsonObject;
                    foreach (var seg in project.Segments)
                        L($"  overlay i18n[{seg.Locator}] = {obj?[seg.Locator]}  expected={seg.Translated}");
                }
                else L("  overlay has no i18n/en.json!");
            }
            catch (Exception ex) { L("  read overlay as pck failed: " + ex.Message); }

            // 真实启动（每轮都启动一次）：隔离 APPDATA；只操作本进程并结束后台。
            await LaunchAndObserveGodot(exe, overlay, appData, outDir, round, L);
        }
        L($"AfterRound#{round}: exe sha256={Sha256(exe)} unchanged={Sha256(exe) == hashBefore}");
    }
    File.WriteAllText(Path.Combine(outDir, "godot-run.txt"), log.ToString());
    return 0;
}

static async Task LaunchAndObserveGodot(string exe, string overlay, string appData, string outDir, int round, Action<string> L)
{
    var runner = Path.Combine(outDir, $"launch-round{round}.ps1");
    var stdout = Path.Combine(outDir, $"round{round}-stdout.txt");
    var stderr = Path.Combine(outDir, $"round{round}-stderr.txt");
    var exitFile = Path.Combine(outDir, $"round{round}-status.txt");
    var argsLine = $"--windowed --resolution 1024x576 --main-pack \"{overlay}\" --verbose";
    // 用 Start-Process 以独立进程启动、重定向输出；脚本自己等待 18 秒后若仍在则只结束该 PID。
    var cmd = $@"
$ErrorActionPreference='Stop'
$env:APPDATA='{appData}'
$env:LOCALAPPDATA='{Path.Combine(appData, "LocalAppData")}'
$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = '{exe}'
$psi.Arguments = '{argsLine.Replace("'", "''")}'
$psi.WorkingDirectory = '{Path.GetDirectoryName(exe)}'
$psi.UseShellExecute = $false
$psi.RedirectStandardOutput = $true
$psi.RedirectStandardError = $true
$psi.EnvironmentVariables['APPDATA'] = '{appData}'
$psi.EnvironmentVariables['LOCALAPPDATA'] = '{Path.Combine(appData, "LocalAppData")}'
$p = [System.Diagnostics.Process]::Start($psi)
$outTask = $p.StandardOutput.ReadToEndAsync()
$errTask = $p.StandardError.ReadToEndAsync()
$sw=[System.Diagnostics.Stopwatch]::StartNew()
$aliveAt5=$false; $aliveAt12=$false; $aliveAt18=$false
while (-not $p.HasExited -and $sw.Elapsed.TotalSeconds -lt 18) {{ Start-Sleep -Milliseconds 300 }}
$aliveAt18 = -not $p.HasExited
if ($aliveAt18) {{ & taskkill.exe /PID $p.Id /T /F | Out-Null; Start-Sleep -Milliseconds 800 }}
$p.Refresh()
if (-not $p.HasExited) {{ try {{ $p.Kill($true) }} catch {{}} }}
$outTask.Wait(3000) | Out-Null; $errTask.Wait(3000) | Out-Null
Set-Content -LiteralPath '{stdout}' -Value $outTask.Result -Encoding UTF8
Set-Content -LiteralPath '{stderr}' -Value $errTask.Result -Encoding UTF8
Set-Content -LiteralPath '{exitFile}' -Value ('pid=' + $p.Id + ' aliveAt18=' + $aliveAt18 + ' hasExited=' + $p.HasExited + ' exitCode=' + $(if($p.HasExited){{$p.ExitCode}}else{{'NA'}}) + ' elapsed=' + [math]::Round($sw.Elapsed.TotalSeconds,1)) -Encoding UTF8
";
    File.WriteAllText(runner, cmd, new UTF8Encoding(false));
    L($"Launch#{round}: exe=\"{exe}\" args=\"{argsLine}\" APPDATA={appData} (wait 18s, then kill own PID tree)");
    var psi = new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{runner}\"")
    { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
    using var p = Process.Start(psi)!;
    var so = await p.StandardOutput.ReadToEndAsync();
    var se = await p.StandardError.ReadToEndAsync();
    await p.WaitForExitAsync();
    L($"Launch#{round}: status={(File.Exists(exitFile) ? File.ReadAllText(exitFile).Trim() : "missing")} (helper exit {p.ExitCode})");
    if (!string.IsNullOrWhiteSpace(se)) L("  launch stderr: " + se.Trim());
    var o = File.Exists(stdout) ? File.ReadAllText(stdout) : "";
    L($"  stdout length={o.Length} head={(o.Length > 1200 ? o[..1200] : o).Replace("\r", "").Replace("\n", " | ")}");
    var e = File.Exists(stderr) ? File.ReadAllText(stderr) : "";
    L($"  stderr length={e.Length} head={(e.Length > 800 ? e[..800] : e).Replace("\r", "").Replace("\n", " | ")}");
    var logsDir = Path.Combine(appData, "Godot", "app_userdata");
    if (Directory.Exists(logsDir))
    {
        foreach (var f in Directory.EnumerateFiles(logsDir, "*.log", SearchOption.AllDirectories))
        {
            L($"  godot log={f} size={new FileInfo(f).Length}");
            var copy = Path.Combine(outDir, $"round{round}-godot-{Path.GetFileName(f)}");
            File.Copy(f, copy, true);
            var lines = File.ReadAllLines(f);
            foreach (var line in lines.Where(x => x.Contains("main pack", StringComparison.OrdinalIgnoreCase) || x.Contains("pck", StringComparison.OrdinalIgnoreCase) || x.Contains("ERROR", StringComparison.OrdinalIgnoreCase) || x.Contains("WARNING", StringComparison.OrdinalIgnoreCase)).Take(25))
                L("    log> " + line);
        }
    }
    else L("  no Godot app_userdata log dir found");
}

static async Task<int> RunUnity(string gameRoot, string dataDir, string outDir, string projectArg, int launchSeconds)
{
    Directory.CreateDirectory(dataDir);
    Directory.CreateDirectory(outDir);
    AppPaths.Initialize(dataDir);
    Console.WriteLine($"[env] AppPaths.DataDir={AppPaths.DataDir}");
    gameRoot = Path.GetFullPath(gameRoot);
    var exe = Directory.EnumerateFiles(gameRoot, "*.exe", SearchOption.TopDirectoryOnly)
        .FirstOrDefault(p => !Path.GetFileName(p).Contains("CrashHandler", StringComparison.OrdinalIgnoreCase));
    Console.WriteLine("gameRoot=" + gameRoot);
    Console.WriteLine("exe=" + (exe ?? "null"));
    var hasBep = Directory.Exists(Path.Combine(gameRoot, "BepInEx"));
    var plugins = Path.Combine(gameRoot, "BepInEx", "plugins");
    var xunityDlls = Directory.Exists(plugins)
        ? Directory.EnumerateFiles(plugins, "*XUnity*", SearchOption.AllDirectories).Select(p => Path.GetRelativePath(gameRoot, p)).ToList()
        : new List<string>();
    Console.WriteLine("hasBepInEx=" + hasBep + " hasPlugins=" + Directory.Exists(plugins) + " xunityDlls=" + xunityDlls.Count);
    foreach (var d in xunityDlls) Console.WriteLine("  plugin: " + d);
    foreach (var name in new[] { "winhttp.dll", "doorstop_config.ini", "BepInEx\\config\\AutoTranslatorConfig.ini", "BepInEx\\core\\BepInEx.dll" })
        Console.WriteLine($"  exists {name}={File.Exists(Path.Combine(gameRoot, name))}");
    var cfg = Path.Combine(gameRoot, "BepInEx", "config", "AutoTranslatorConfig.ini");
    if (File.Exists(cfg)) { Console.WriteLine("--- AutoTranslatorConfig.ini (head) ---"); Console.WriteLine(string.Join("\n", File.ReadAllLines(cfg).Take(60))); }
    if (exe is null) return 1;

    TranslationProject project;
    if (projectArg != "auto")
    {
        project = JsonSerializer.Deserialize<TranslationProject>(File.ReadAllText(projectArg), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }
    else
    {
        project = new TranslationProject { GameId = "village-p2", GameTitle = "A Small Village", EngineId = "unity", SourceLang = "en", TargetLang = "zh-CN", ProviderId = "manual" };
        // 菜单常见真实原文（前轮文档确认原版英文菜单）；只用于让后端有译文可命中。
        foreach (var (o, t) in new[]
        {
            ("New Game", "【GT测】新游戏"), ("Continue", "【GT测】继续"), ("Load", "【GT测】读取"), ("Save", "【GT测】保存"),
            ("Settings", "【GT测】设置"), ("Options", "【GT测】选项"), ("Quit", "【GT测】退出"), ("Exit", "【GT测】退出"),
            ("Start", "【GT测】开始"), ("Play", "【GT测】开始"), ("Back", "【GT测】返回"), ("Yes", "【GT测】是"), ("No", "【GT测】否"),
        }) project.Segments.Add(new Segment { Id = "m" + project.Segments.Count, File = "manual", Locator = "m" + project.Segments.Count, Original = o, Translated = t, Kind = "menu" });
    }
    Console.WriteLine("project segments=" + project.Segments.Count + " first=" + project.Segments[0].Original + " => " + project.Segments[0].Translated);

    var game = new GameEntry { Id = "village-p2", Title = "A Small Village", EngineId = "unity", EngineName = "Unity", RootDir = gameRoot, ExePath = exe };
    var portBefore = XUnityBackendServer.ReadConfiguredPort(gameRoot);
    Console.WriteLine("configured port before=" + (portBefore?.ToString() ?? "none"));
    TcpListener? blocker = null;
    if (int.TryParse(Environment.GetEnvironmentVariable("P2_BLOCK_PORT"), out var blockPort) && blockPort > 0)
    {
        blocker = new TcpListener(IPAddress.Loopback, blockPort);
        blocker.Start();
        Console.WriteLine($"[阻塞实验] 先用本 harness 占住配置端口 {blockPort}（只监听不响应/不accept，迫使 Prepare 退回随机端口并写回配置）");
    }
    var prep = RuntimeTranslationPrep.Prepare(game, project);
    if (blocker is not null) { blocker.Stop(); Console.WriteLine("[阻塞实验] Prepare 返回后已释放占位端口 " + blockPort); }
    Console.WriteLine($"Prepare: Summary={prep.Summary}");
    Console.WriteLine($"Prepare: BackendUrl={prep.BackendUrl} BackendVerified={prep.BackendVerified} ServiceUrlWritten={prep.ServiceUrlWritten} Server={(prep.Server is null ? "null" : prep.Server.Url)}");
    Console.WriteLine($"config port after={XUnityBackendServer.ReadConfiguredPort(gameRoot)?.ToString() ?? "none"}");
    if (File.Exists(cfg))
    {
        Console.WriteLine("--- config after prepare (Google/Custom lines) ---");
        foreach (var line in File.ReadAllLines(cfg).Where(l => l.StartsWith("ServiceUrl=") || l.StartsWith("Url=") || l.StartsWith("[Google]") || l.StartsWith("[Custom]") || l.StartsWith("Language="))) Console.WriteLine("  " + line);
    }
    if (prep.Server is null)
    {
        Console.WriteLine("没有起内嵌后端（未装 XUnity 或复用/失败），无法做真实进程命中验证。");
        prep.Dispose();
        return 0;
    }
    var server = prep.Server;
    var hits0 = server.Hits; var miss0 = server.Misses;
    Console.WriteLine($"before launch: Hits={hits0} Misses={miss0} LastHit={server.LastHit?.source}");
    if (launchSeconds > 0)
    {
        var stdout = Path.Combine(outDir, "unity-stdout.txt");
        var stderr = Path.Combine(outDir, "unity-stderr.txt");
        var psi = new ProcessStartInfo(exe)
        { WorkingDirectory = gameRoot, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi)!;
        var outTask = p.StandardOutput.ReadToEndAsync();
        var errTask = p.StandardError.ReadToEndAsync();
        var sw = Stopwatch.StartNew();
        long lastH = server.Hits, lastM = server.Misses;
        while (sw.Elapsed.TotalSeconds < launchSeconds && !p.HasExited)
        {
            await Task.Delay(1000);
            if (server.Hits != lastH || server.Misses != lastM)
            {
                Console.WriteLine($"  t={sw.Elapsed.TotalSeconds:0}s Hits={server.Hits} Misses={server.Misses} LastHit={server.LastHit?.source} => {server.LastHit?.translated}");
                lastH = server.Hits; lastM = server.Misses;
            }
        }
        var alive = !p.HasExited;
        if (alive) { try { p.Kill(true); } catch { } await p.WaitForExitAsync(); }
        Console.WriteLine($"launch: aliveAfter{launchSeconds}s={alive} exitCode={(alive ? "killed" : p.ExitCode.ToString())}");
        var o = await outTask; var e = await errTask;
        File.WriteAllText(stdout, o); File.WriteAllText(stderr, e);
        Console.WriteLine($"stdout length={o.Length} stderr length={e.Length}");
    }
    Console.WriteLine($"after launch: Hits={server.Hits} Misses={server.Misses} LastHit={server.LastHit?.source}");
    // 收集 BepInEx/XUnity 真实日志（只读、复制到证据目录）
    var bep = Path.Combine(gameRoot, "BepInEx");
    foreach (var f in Directory.EnumerateFiles(bep, "*.log", SearchOption.AllDirectories).Concat(Directory.EnumerateFiles(bep, "*.txt", SearchOption.AllDirectories)))
    {
        var rel = Path.GetRelativePath(gameRoot, f).Replace('\\', '_');
        try { File.Copy(f, Path.Combine(outDir, "bepinex-" + rel), true); } catch { }
    }
    foreach (var f in Directory.EnumerateFiles(bep, "LogOutput.log", SearchOption.AllDirectories))
    {
        Console.WriteLine("--- BepInEx LogOutput.log (relevant lines) ---");
        foreach (var line in File.ReadAllLines(f).Where(l => l.Contains("127.0.0.1", StringComparison.OrdinalIgnoreCase) || l.Contains("AutoTranslator", StringComparison.OrdinalIgnoreCase) || l.Contains("XUnity", StringComparison.OrdinalIgnoreCase) || l.Contains("GT测", StringComparison.OrdinalIgnoreCase) || l.Contains("ServiceUrl", StringComparison.OrdinalIgnoreCase) || l.Contains("ERROR", StringComparison.OrdinalIgnoreCase)).Take(40))
            Console.WriteLine("  " + line);
    }
    prep.Dispose();
    return 0;
}

sealed class SyncProgress : IProgress<string>
{
    private readonly Action<string> _a;
    public SyncProgress(Action<string> a) => _a = a;
    public void Report(string value) => _a(value);
}
