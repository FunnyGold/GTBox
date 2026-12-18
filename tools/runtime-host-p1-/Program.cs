using System.Net;
using System.Net.Sockets;
using System.Text;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Runtime;
using GTBox.Core.Saves;
using GTBox.Core.Translation;

// P1-A 运行时宿主收口：Core 层可执行回归（Unity 内嵌后端端口/配置写回/实时查询；Godot 连续两次 Prepare）。
// 只建临时合成夹具，不启动真实游戏、不读写 H。
var root = Path.Combine(Path.GetTempPath(), "gtbox-p1host-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(root);
var pass = 0;
var fail = 0;
void Check(string name, bool ok, string detail = "")
{
    if (ok) pass++; else fail++;
    Console.WriteLine((ok ? "[PASS] " : "[FAIL] ") + name + (ok || detail.Length == 0 ? "" : " :: " + detail));
}
try
{
    TestUnityPort(root, Check);
    TestGodotTwice(root, Check);
}
catch (Exception ex)
{
    fail++;
    Console.WriteLine("[FAIL] 未预期异常：" + ex);
}
finally
{
    try { Directory.Delete(root, true); } catch { }
}
Console.WriteLine($"SUMMARY pass={pass} fail={fail}");
return fail == 0 ? 0 : 1;

static GameEntry MakeUnity(string root, string cfgPort)
{
    var dir = Path.Combine(root, "unity-" + Guid.NewGuid().ToString("N")[..6]);
    Directory.CreateDirectory(Path.Combine(dir, "BepInEx", "plugins", "XUnity.AutoTranslator"));
    File.WriteAllBytes(Path.Combine(dir, "BepInEx", "plugins", "XUnity.AutoTranslator", "XUnity.AutoTranslator.Plugin.Core.dll"), new byte[] { 1, 2, 3 });
    var cfg = Path.Combine(dir, "BepInEx", "config", "AutoTranslatorConfig.ini");
    Directory.CreateDirectory(Path.GetDirectoryName(cfg)!);
    // 模拟安装命令写出的真实结构 + 其它节/键，验证只改两个 URL 键、其它行原样保留
    File.WriteAllLines(cfg, new[]
    {
        "[Service]", "Endpoint=GoogleTranslateCompat", "FallbackEndpoint=", "",
        "[General]", "Language=zh", "FromLanguage=en", "KeepMe=unchanged", "",
        "[Google]", $"ServiceUrl=http://127.0.0.1:{cfgPort}/", "",
        "[Custom]", $"Url=http://127.0.0.1:{cfgPort}/", "",
        "[Behaviour]", "OverrideFont=abc.ttf", ""
    }, new UTF8Encoding(false));
    File.WriteAllBytes(Path.Combine(dir, "game.exe"), new byte[] { 0x4D, 0x5A });
    return new GameEntry
    {
        Id = "unity-p1", Title = "UnityP1", EngineId = "unity", EngineName = "Unity",
        RootDir = dir, ExePath = Path.Combine(dir, "game.exe")
    };
}

static TranslationProject MakeProject(string gameId) => new()
{
    GameId = gameId, GameTitle = gameId, EngineId = "unity",
    SourceLang = "en", TargetLang = "zh-CN", ProviderId = "echo",
    Segments = new List<Segment>
    {
        new() { Id = "1", File = "mono|x", Locator = "1", Original = "Start New Game", Translated = "开始新游戏", Kind = "message" },
        new() { Id = "2", File = "mono|x", Locator = "2", Original = "Settings", Translated = "设置", Kind = "message" }
    }
};

static string GetIniValue(string gameRoot, string section, string key)
{
    var cfg = Path.Combine(gameRoot, "BepInEx", "config", "AutoTranslatorConfig.ini");
    var sec = "";
    foreach (var line in File.ReadAllLines(cfg))
    {
        var t = line.Trim();
        if (t.StartsWith('[') && t.EndsWith(']')) { sec = t[1..^1]; continue; }
        if (sec.Equals(section, StringComparison.OrdinalIgnoreCase) && t.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
            return t[(key.Length + 1)..];
    }
    return "";
}

static void TestUnityPort(string root, Action<string, bool, string> check)
{
    // ① 配置里是别的/无人监听的端口（模拟 8731 被占或未监听）：实际起的端口必须写回配置，且实时查询命中。
    var game = MakeUnity(root, "1"); // 端口 1 不可能被本机服务监听 → 触发退回随机端口
    var project = MakeProject(game.Id);
    var prep = RuntimeTranslationPrep.Prepare(game, project);
    try
    {
        var server = prep.Server;
        check("Unity① 起了内嵌后端", server is not null && server!.Running, prep.Summary);
        if (server is not null)
        {
            check("Unity① 配置端口可用时沿用（端口号非法/被占由④覆盖）", server.Port > 0 && XUnityBackendServer.ReadConfiguredPort(game.RootDir) == server.Port, "port=" + server.Port);
            check("Unity① [Google] ServiceUrl 写回实际端口", GetIniValue(game.RootDir, "Google", "ServiceUrl") == server.Url, GetIniValue(game.RootDir, "Google", "ServiceUrl"));
            check("Unity① [Custom] Url 写回实际端口", GetIniValue(game.RootDir, "Custom", "Url") == server.Url, GetIniValue(game.RootDir, "Custom", "Url"));
            check("Unity① 其它配置行原样保留", GetIniValue(game.RootDir, "General", "KeepMe") == "unchanged" && GetIniValue(game.RootDir, "Behaviour", "OverrideFont") == "abc.ttf", "");
            check("Unity① 真实 HTTP 查询命中（/translate_a/single 兼容格式）", XUnityBackendServer.Probe(server.Url, "Start New Game", "开始新游戏"), "url=" + server.Url);
            server.Load(project);
            var hit = XUnityBackendServer.Probe(server.Url, "Start New Game", "开始新游戏");
            check("Unity① 查询后后端 Hits 递增", hit && server.Hits >= 1, $"hits={server.Hits} misses={server.Misses}");
            check("Unity① 未命中返回 503（XUnity 不缓存）", ProbeStatus(server.Url, "Unknown Text") == 503, "status=" + ProbeStatus(server.Url, "Unknown Text"));
            check("Unity① Result.BackendVerified/ServiceUrlWritten", prep.BackendVerified && prep.ServiceUrlWritten && prep.BackendUrl == server.Url, prep.Summary);
        }
    }
    finally { prep.Dispose(); }
    check("Unity① Dispose 后端口释放", prep.Server is null || !prep.Server!.Running, "");

    // ② 配置端口空闲：优先沿用安装时写入的端口（固定/协商端口，不跳来跳去）
    var freePort = FreePort();
    var game2 = MakeUnity(root, freePort.ToString());
    var prep2 = RuntimeTranslationPrep.Prepare(game2, MakeProject(game2.Id));
    try
    {
        check("Unity② 优先绑定配置端口", prep2.Server is not null && prep2.Server!.Port == freePort, $"want={freePort} got={prep2.Server?.Port} url={prep2.BackendUrl}");
        check("Unity② 配置端口保持可用并校验", prep2.BackendVerified && XUnityBackendServer.ReadConfiguredPort(game2.RootDir) == freePort, prep2.Summary);
        // ③ 同端口已有可返回本项目译文的后端（另一实例/常驻 xunity-serve）：复用而不抢端口、不改配置
        var prep3 = RuntimeTranslationPrep.Prepare(game2, MakeProject(game2.Id));
        try
        {
            check("Unity③ 已在运行的同类后端被复用（不新起、不抢端口）", prep3.Server is null && prep3.BackendVerified && prep3.BackendUrl == $"http://127.0.0.1:{freePort}/", prep3.Summary + " | server=" + (prep3.Server?.Port.ToString() ?? "null"));
            check("Unity③ 复用后配置端口不变", XUnityBackendServer.ReadConfiguredPort(game2.RootDir) == freePort, "");
        }
        finally { prep3.Dispose(); }
    }
    finally { prep2.Dispose(); }

    // ④ 配置端口被“别的程序”占用（返回垃圾/非译文）：不认错、换端口写回并校验
    var occupied = FreePort();
    var blocker = new TcpListener(IPAddress.Loopback, occupied);
    blocker.Start();
    var accept = Task.Run(async () =>
    {
        try
        {
            while (true)
            {
                var c = await blocker.AcceptTcpClientAsync();
                _ = Task.Run(async () =>
                {
                    try
                    {
                        using var s = c.GetStream();
                        var buf = new byte[1024];
                        await s.ReadAsync(buf);
                        var junk = Encoding.UTF8.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 4\r\nConnection: close\r\n\r\njunk");
                        await s.WriteAsync(junk);
                    }
                    catch { }
                    finally { try { c.Close(); } catch { } }
                });
            }
        }
        catch { }
    });
    try
    {
        var game4 = MakeUnity(root, occupied.ToString());
        var prep4 = RuntimeTranslationPrep.Prepare(game4, MakeProject(game4.Id));
        try
        {
            check("Unity④ 配置端口被陌生服务占用 → 另起随机端口", prep4.Server is not null && prep4.Server!.Port != occupied && prep4.Server.Running, $"occupied={occupied} got={prep4.Server?.Port}");
            check("Unity④ 陌生服务不被误当成可复用后端", prep4.BackendUrl == prep4.Server?.Url, prep4.BackendUrl);
            check("Unity④ 新端口写回配置并实时查询命中", prep4.Server is not null && GetIniValue(game4.RootDir, "Google", "ServiceUrl") == prep4.Server!.Url && prep4.Server.Port == XUnityBackendServer.ReadConfiguredPort(game4.RootDir) && prep4.BackendVerified, prep4.Summary);
        }
        finally { prep4.Dispose(); }
    }
    finally { blocker.Stop(); try { accept.Wait(500); } catch { } }

    // ⑤ 没有配置文件的已装 XUnity（BepInEx 目录存在但 config 尚未生成）：写出一份只含两个 URL 节的配置，仍能读回
    var game5 = MakeUnity(root, "2");
    File.Delete(Path.Combine(game5.RootDir, "BepInEx", "config", "AutoTranslatorConfig.ini"));
    var prep5 = RuntimeTranslationPrep.Prepare(game5, MakeProject(game5.Id));
    try
    {
        check("Unity⑤ 缺配置时自动生成并写回 ServiceUrl", prep5.Server is not null && XUnityBackendServer.ReadConfiguredPort(game5.RootDir) == prep5.Server!.Port && prep5.BackendVerified, prep5.Summary);
    }
    finally { prep5.Dispose(); }
}

static int ProbeStatus(string url, string text)
{
    try
    {
        var uri = new Uri(url);
        using var tcp = new TcpClient();
        tcp.Connect(uri.Host, uri.Port);
        var s = tcp.GetStream();
        var req = Encoding.UTF8.GetBytes($"GET /?from=en&to=zh&text={Uri.EscapeDataString(text)} HTTP/1.1\r\nHost: 127.0.0.1\r\nConnection: close\r\n\r\n");
        s.Write(req, 0, req.Length);
        using var sr = new StreamReader(s, Encoding.UTF8);
        var line = sr.ReadLine() ?? "";
        var p = line.Split(' ');
        return p.Length >= 2 && int.TryParse(p[1], out var code) ? code : 0;
    }
    catch { return 0; }
}

static int FreePort()
{
    var l = new TcpListener(IPAddress.Loopback, 0);
    l.Start();
    var p = ((IPEndPoint)l.LocalEndpoint).Port;
    l.Stop();
    return p;
}

static void TestGodotTwice(string root, Action<string, bool, string> check)
{
    // 合成“pck 内嵌在 exe”的 Godot 4.4 游戏：首次 Prepare 后 RootDir 会出现 gtbox_overlay.pck（比 exe 排前），
    // 第二次 Prepare 不能再把覆盖包当源。
    var dir = Path.Combine(root, "godot-embedded-game");
    var src = Path.Combine(root, "godot-embedded-src");
    Directory.CreateDirectory(dir);
    Directory.CreateDirectory(src);
    File.WriteAllText(Path.Combine(src, "strings.json"), """{"a":"Start New Game","b":"Settings","c":"Quit"}""", new UTF8Encoding(false));
    var pck = GodotPck.FromDirectory(src, 2, "4.4.1");
    var pckBytes = pck.Build();
    // 内嵌布局：[exe 前缀][pck 数据][uint64 pck_size][uint32 "GDPC"]；前缀不含 disable 标记
    using (var fs = new FileStream(Path.Combine(dir, "goingflat.exe"), FileMode.Create, FileAccess.Write))
    using (var bw = new BinaryWriter(fs))
    {
        bw.Write(Encoding.ASCII.GetBytes("MZ fake godot 4.4.1 exe header with some padding bytes"));
        bw.Write(pckBytes);
        bw.Write((ulong)pckBytes.Length);
        bw.Write(Encoding.ASCII.GetBytes("GDPC"));
    }
    var exe = Path.Combine(dir, "goingflat.exe");
    var game = new GameEntry
    {
        Id = "godot-p1", Title = "GodotP1", EngineId = "godot", EngineName = "Godot",
        RootDir = dir, ExePath = exe
    };
    var project = new TranslationProject
    {
        GameId = game.Id, GameTitle = game.Title, EngineId = "godot",
        SourceLang = "en", TargetLang = "zh-CN", ProviderId = "echo",
        Segments = new List<Segment>
        {
            new() { Id = "1", File = "pck|strings.json", Locator = "a", Original = "Start New Game", Translated = "开始新游戏", Kind = "message" },
            new() { Id = "2", File = "pck|strings.json", Locator = "b", Original = "Settings", Translated = "设置", Kind = "message" }
        }
    };

    check("Godot 夹具：exe 内嵌 pck 可读", GodotPck.Read(exe).IsEmbedded, "");

    var first = RuntimeTranslationPrep.Prepare(game, project);
    first.Dispose();
    var overlay = GodotOverlay.OverlayPath(game)!;
    check("Godot 第一次 Prepare 成功并生成 gtbox_overlay.pck",
        first.Failure == RuntimeTranslationPrep.GodotFailure.None && first.ExtraArgs.Contains("--main-pack") && File.Exists(overlay),
        first.Failure + " / " + first.Summary);
    check("Godot 第一次后根目录确实出现覆盖包（旧代码的诱因）", File.Exists(Path.Combine(dir, "gtbox_overlay.pck")), "");

    var foundBefore = GodotAdapter.FindPack(game, out var errBefore);
    check("Godot FindPack 排除 gtbox_overlay.pck，仍取到 exe 内嵌源包",
        foundBefore is not null && string.Equals(Path.GetFullPath(foundBefore.Value.source), Path.GetFullPath(exe), StringComparison.OrdinalIgnoreCase) &&
        !GodotOverlay.IsGeneratedOverlayPath(foundBefore.Value.source),
        $"source={foundBefore?.source ?? "null"} err={errBefore}");

    var firstOverlayBytes = File.ReadAllBytes(overlay);
    var second = RuntimeTranslationPrep.Prepare(game, project);
    second.Dispose();
    check("Godot 连续第二次 Prepare 仍成功（不再 ValuesChanged==0/BuildFailed）",
        second.Failure == RuntimeTranslationPrep.GodotFailure.None && second.ExtraArgs.Contains("--main-pack") && File.Exists(overlay),
        second.Failure + " / " + second.Summary);
    check("Godot 第二次后覆盖包仍是含译文的整包（大小与首次一致，未被覆盖包自我覆盖毁掉）",
        File.ReadAllBytes(overlay).Length == firstOverlayBytes.Length,
        $"first={firstOverlayBytes.Length} second={new FileInfo(overlay).Length}");

    var third = RuntimeTranslationPrep.Prepare(game, project);
    third.Dispose();
    check("Godot 连续第三次 Prepare 仍成功", third.Failure == RuntimeTranslationPrep.GodotFailure.None && third.ExtraArgs.Contains("--main-pack"), third.Summary);

    // 覆盖包备份副本也不能当源
    var backup = Path.Combine(dir, "gtbox_overlay.bak.pck");
    File.Copy(overlay, backup, true);
    var foundAfterBackup = GodotAdapter.FindPack(game, out _);
    check("Godot FindPack 也排除 gtbox_overlay.* 备份副本",
        foundAfterBackup is not null && string.Equals(Path.GetFullPath(foundAfterBackup.Value.source), Path.GetFullPath(exe), StringComparison.OrdinalIgnoreCase),
        foundAfterBackup?.source ?? "null");
    try { File.Delete(backup); } catch { }

    // 原 exe 不存在、目录只剩覆盖包：FindPack 必须返回 null（不得以覆盖包兜底）
    var dirOnlyOverlay = Path.Combine(root, "godot-only-overlay");
    Directory.CreateDirectory(dirOnlyOverlay);
    File.Copy(overlay, Path.Combine(dirOnlyOverlay, "gtbox_overlay.pck"));
    var orphan = new GameEntry
    {
        Id = "godot-orphan", Title = "Orphan", EngineId = "godot", EngineName = "Godot",
        RootDir = dirOnlyOverlay, ExePath = Path.Combine(dirOnlyOverlay, "missing.exe")
    };
    var foundOrphan = GodotAdapter.FindPack(orphan, out _);
    check("Godot 只有覆盖包时 FindPack 返回 null（不会把覆盖包当原始源）", foundOrphan is null, foundOrphan?.source ?? "null");
    var orphanPrep = RuntimeTranslationPrep.Prepare(orphan, project);
    orphanPrep.Dispose();
    check("Godot 只有覆盖包时 Prepare 明确失败并给提示（不静默返回成功）",
        orphanPrep.Failure != RuntimeTranslationPrep.GodotFailure.None && orphanPrep.NeedsFileWriteback && orphanPrep.ExtraArgs == "" && orphanPrep.Summary.Length > 0,
        orphanPrep.Failure + " / " + orphanPrep.Summary);

    // Extract 也不应以覆盖包为源：从合成游戏重新提取到的条目原文必须仍是英文
    var ext = new GodotAdapter().Extract(game, new ExtractionOptions(), null, default);
    var texts = string.Join("|", ext.Segments.Select(s => s.Original));
    check("Godot Extract 仍从原包提取（源文是英文，不是覆盖包里的中文）",
        texts.Contains("Start New Game") && !texts.Contains("开始新游戏"), texts);
}
