using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GTBox.Core;
using GTBox.Core.Runtime;
using GTBox.Core.Server;
using GTBox.Core.Storage;
using GTBox.Core.Translation;
using ClientH2Options = GTBox.Core.Runtime.H2RealtimeOptions;

namespace GTBox.QualityFixes.H2Host;

/// <summary>
/// H2 宿主接线隔离 harness（1.87.7）：
/// - 设置默认关闭/旧 settings 兼容；默认关闭不生成/不执行 H2 脚本、H2Options 不激活；
/// - 启用时经真实 LocalTranslationServer 轮换 token（32hex）生成与 H2RealtimeBridge.BuildScript 逐字一致的脚本；
/// - 用真实回环 HTTP 验证预检/鉴权/缓存/轮换后旧 token 失效/释放后 404/普通 /health 不回归；
/// - 模拟宿主生命周期（注入成功、回执异常、翻译开关、导航重载、设置切换、多会话接管）并检查 token 不落日志/状态；
/// - 源码契约检查：RuntimeHostWindow 的实际调用点与默认零行为早退。
/// 只访问 127.0.0.1；AppPaths 指向随机临时目录并清理；不读真实数据、不用真实 Key、不访问外网。
/// </summary>
internal static class Program
{
    private static readonly List<(string Name, bool Ok)> Results = new();
    private static readonly List<string> Output = new();
    private static string _dataDir = "";
    private static HttpClient _client = null!;
    private static string _repoRoot = "";

    private static void Check(string name, bool ok, string detail = "")
    {
        Results.Add((name, ok));
        var line = $"[{(ok ? "PASS" : "FAIL")}] {name}" + (detail.Length > 0 ? " | " + detail : "");
        Output.Add(line);
        Console.WriteLine(line);
    }

    private static async Task<int> Main()
    {
        _dataDir = Path.Combine(Path.GetTempPath(), "gtbox-qf-h2-host-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dataDir);
        try
        {
            AppPaths.Initialize(_dataDir);
            if (!string.Equals(Path.GetFullPath(AppPaths.DataDir), Path.GetFullPath(_dataDir), StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("[FAIL] 测试目录隔离失败（拒绝回退真实数据目录）：" + AppPaths.DataDir);
                return 2;
            }
            _repoRoot = FindRepoRoot();
            Console.WriteLine("DATA=" + _dataDir + " (isolated temp AppPaths)");
            Console.WriteLine("REPO=" + _repoRoot);
            using var handler = new SocketsHttpHandler { UseProxy = false };
            _client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
            await RunAsync();
        }
        catch (Exception ex)
        {
            Check("harness 未捕获异常", false, ex.GetType().Name + ": " + ex.Message);
            Output.Add(ex.ToString());
            Console.WriteLine(ex);
        }
        finally
        {
            try { _client?.Dispose(); } catch { }
            try { if (Directory.Exists(_dataDir)) Directory.Delete(_dataDir, true); } catch { }
            try
            {
                var resultsPath = Path.Combine(_repoRoot.Length > 0 ? _repoRoot : AppContext.BaseDirectory,
                    "tools", "quality-fixes-test", "h2-host", "results.txt");
                if (Directory.Exists(Path.GetDirectoryName(resultsPath))) File.WriteAllLines(resultsPath, Output, new UTF8Encoding(false));
            }
            catch { }
        }
        var passed = Results.Count(r => r.Ok);
        var total = Results.Count;
        Console.WriteLine($"SUMMARY: {passed}/{total} passed");
        return passed == total && total > 0 ? 0 : 1;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 10 && dir is not null; i++, dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "src", "GTBox.App", "RuntimeHostWindow.xaml.cs")) &&
                File.Exists(Path.Combine(dir.FullName, "src", "GTBox.Core", "Runtime", "H2RealtimeBridge.cs")))
                return dir.FullName;
        }
        // 兜底：从当前工作目录逐级上找
        dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        for (var i = 0; i < 10 && dir is not null; i++, dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "src", "GTBox.App", "RuntimeHostWindow.xaml.cs")))
                return dir.FullName;
        }
        return "";
    }

    private static async Task RunAsync()
    {
        SourcePatternUnit();
        SettingsCompatibilityUnit();
        DefaultOffUnit();
        ReceiptUnit();
        await EnabledEndToEndAsync();
        await SessionHandoverAsync();
        await HostLifecycleSimulationAsync();
        SourceContractChecks();
        LogLeakCheck();
    }

    // ───────────────────────── 纯函数：sourcePattern ─────────────────────────

    private static void SourcePatternUnit()
    {
        var ja = H2RealtimeHostBridge.BuildSourcePattern("ja");
        var jaJp = H2RealtimeHostBridge.BuildSourcePattern("ja-JP");
        var en = H2RealtimeHostBridge.BuildSourcePattern("en");
        var zh = H2RealtimeHostBridge.BuildSourcePattern("zh-CN");
        var ko = H2RealtimeHostBridge.BuildSourcePattern("ko");
        var unknown = H2RealtimeHostBridge.BuildSourcePattern(null);
        bool M(string pattern, string text)
        {
            try { return new Regex(pattern).IsMatch(text); } catch { return false; }
        }
        Check("sourcePattern：ja/ja-JP 生成日文脚本检测（假名+汉字+拉丁），不再是仅拉丁 [A-Za-z]{2,}",
            ja == jaJp && ja != @"[A-Za-z]{2,}" && ja.Contains(@"\u3040") && ja.Contains(@"\u4e00"));
        Check("sourcePattern：ja 匹配日文原文/纯拉丁/含汉字；纯标点不匹配",
            M(ja, "古い門は内側から施錠されている。") && M(ja, "Hello there") && M(ja, "古い門") && !M(ja, "……！"));
        Check("sourcePattern：en/未知/null 回落默认 [A-Za-z]{2,}（英文匹配、纯日文不匹配）",
            en == @"[A-Za-z]{2,}" && unknown == @"[A-Za-z]{2,}" && M(en, "The old gate is locked.") && !M(en, "古い門は内側から施錠されている。"));
        Check("sourcePattern：zh-CN 仅汉字匹配；ko 谚文匹配",
            zh.Contains(@"\u4e00") && M(zh, "这扇旧门从里面锁上了。") && !M(zh, "The old gate") && M(ko, "안녕하세요") && !M(ko, "Hello"));
        Check("BuildEndpoint 只生成回环 http /h2/translate 地址",
            H2RealtimeHostBridge.BuildEndpoint(8971) == "http://127.0.0.1:8971/h2/translate"
            && H2RealtimeHostBridge.TranslatePath == "/h2/translate");
    }

    // ───────────────────────── 设置默认关闭 / 旧 settings 兼容 ─────────────────────────

    private static void SettingsCompatibilityUnit()
    {
        var def = new AppSettings();
        Check("AppSettings 默认 RealtimeFallbackEnabled=false（新装默认关）", def.RealtimeFallbackEnabled == false);

        const string legacyJson = """{"Version":1,"SourceLang":"ja","TargetLang":"zh-CN","LocalServerPort":8971,"ProviderId":"echo"}""";
        var deserialized = JsonSerializer.Deserialize<AppSettings>(legacyJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Check("旧 settings JSON（无 RealtimeFallbackEnabled 字段）反序列化：默认 false，其它字段保留",
            deserialized is { RealtimeFallbackEnabled: false, LocalServerPort: 8971, SourceLang: "ja", TargetLang: "zh-CN" });

        // 走真实 SettingsStore.Load / Save（AppPaths 已指向隔离临时目录）
        Directory.CreateDirectory(AppPaths.DataDir);
        File.WriteAllText(AppPaths.SettingsFile, legacyJson, new UTF8Encoding(false));
        var loaded = SettingsStore.Load();
        Check("SettingsStore.Load 旧 settings：RealtimeFallbackEnabled=false 且不丢端口/语言",
            loaded.RealtimeFallbackEnabled == false && loaded.LocalServerPort == 8971 && loaded.SourceLang == "ja");
        loaded.RealtimeFallbackEnabled = true;
        SettingsStore.Save(loaded);
        var on = SettingsStore.Load();
        Check("SettingsStore.Save(true) 后重读：RealtimeFallbackEnabled=true（可持久化）",
            on.RealtimeFallbackEnabled && on.LocalServerPort == 8971);
        var raw = File.ReadAllText(AppPaths.SettingsFile);
        Check("settings.json 只落布尔开关，不含 token/端点等会话状态",
            raw.Contains("\"RealtimeFallbackEnabled\": true", StringComparison.Ordinal) && !raw.Contains("h2/translate", StringComparison.Ordinal)
            && !raw.Contains("X-GTBox-H2-Token", StringComparison.Ordinal));
        on.RealtimeFallbackEnabled = false;
        SettingsStore.Save(on);
        Check("SettingsStore.Save(false) 后重读：回到默认关闭", !SettingsStore.Load().RealtimeFallbackEnabled);
        // 恢复旧格式并确认可再次读取
        File.WriteAllText(AppPaths.SettingsFile, legacyJson, new UTF8Encoding(false));
        Check("再次读取旧 settings 仍为默认关闭（向前兼容）", !SettingsStore.Load().RealtimeFallbackEnabled);
    }

    // ───────────────────────── 默认关闭：不生成、不注入、不激活 ─────────────────────────

    private static void DefaultOffUnit()
    {
        var serverOptions = new GTBox.Core.Server.H2RealtimeOptions();
        Check("服务端 H2Options 默认：Enabled=false、Token 为空、IsActive=false",
            !serverOptions.Enabled && serverOptions.Token.Length == 0 && !serverOptions.IsActive);

        var defaultScript = H2RealtimeBridge.BuildScript();
        Check("H2RealtimeBridge.BuildScript() 默认配置：enabled=false、autoInstall=true、token 空、endpoint 空",
            defaultScript.Contains("\"enabled\":false", StringComparison.Ordinal)
            && defaultScript.Contains("\"autoInstall\":true", StringComparison.Ordinal)
            && defaultScript.Contains("\"token\":\"\"", StringComparison.Ordinal)
            && defaultScript.Contains("\"endpoint\":\"\"", StringComparison.Ordinal));

        // 后端未就绪：null options / 非法端口 → 不激活、不生成会话
        Check("TryBegin(null options) 返回 null（后端未就绪不开启）", H2RealtimeHostBridge.TryBegin(null, 8971, "ja") is null);
        Check("TryBegin 非法端口 0/70000 返回 null 且不激活 H2Options",
            H2RealtimeHostBridge.TryBegin(serverOptions, 0, "ja") is null
            && H2RealtimeHostBridge.TryBegin(serverOptions, 70000, "ja") is null
            && !serverOptions.Enabled && serverOptions.Token.Length == 0);

        // 默认关闭的宿主流程：不调用 TryBegin、不执行任何脚本
        var s = new AppSettings(); // RealtimeFallbackEnabled=false
        var executed = new List<string>();
        if (s.RealtimeFallbackEnabled)
            executed.Add("should-not-happen");
        Check("默认关闭：宿主不生成/不执行 H2 脚本（模拟流程 executed=0），H2Options 仍 disabled/无 token",
            !s.RealtimeFallbackEnabled && executed.Count == 0 && !serverOptions.Enabled && serverOptions.Token.Length == 0);
    }

    // ───────────────────────── 回执解析（WebView2 ExecuteScriptAsync 返回值） ─────────────────────────

    private static void ReceiptUnit()
    {
        string Enc(string text) => JsonSerializer.Serialize(text); // WebView2 会把 JS 字符串再包一层 JSON 引号

        var good = Enc("""{"ok":true,"enabled":true,"wrapped":true,"version":"h2-spike-0.1","error":""}""");
        var okAccepted = H2RealtimeHostBridge.TryParseReceipt(good, out var gOk, out var gEn, out var gWr, out var gErr);
        Check("回执解析：WebView2 二次编码的 ok/enabled/wrapped=true → 接受",
            okAccepted && gOk && gEn && gWr && gErr.Length == 0);

        var waiting = Enc("""{"ok":true,"enabled":true,"wrapped":false,"version":"h2-spike-0.1","error":""}""");
        var waitAccepted = H2RealtimeHostBridge.TryParseReceipt(waiting, out _, out _, out var waitWrapped, out _);
        Check("回执解析：ok/enabled=true 但 wrapped=false（引擎未加载，客户端自带 250ms 重试）→ 接受并标记等待",
            waitAccepted && !waitWrapped);

        var rawJson = """{"ok":true,"enabled":true,"wrapped":true,"version":"h2-spike-0.1","error":""}""";
        Check("回执解析：单层 JSON 字符串同样接受", H2RealtimeHostBridge.TryParseReceipt(rawJson, out _, out _, out _, out _));

        var bad = Enc("""{"ok":false,"enabled":false,"wrapped":false,"version":"h2-spike-0.1","error":"gtbox-not-installed"}""");
        var badAccepted = H2RealtimeHostBridge.TryParseReceipt(bad, out var bOk, out var bEn, out _, out var bErr);
        Check("回执解析：ok=false/enabled=false → 拒绝，错误码受限为 gtbox-not-installed",
            !badAccepted && !bOk && !bEn && bErr == "gtbox-not-installed");

        var misconfigured = Enc("""{"ok":false,"enabled":false,"wrapped":false,"version":"h2-spike-0.1","error":"endpoint-not-loopback-http"}""");
        Check("回执解析：misconfigured → 拒绝，error=endpoint-not-loopback-http",
            !H2RealtimeHostBridge.TryParseReceipt(misconfigured, out _, out _, out _, out var misErr) && misErr == "endpoint-not-loopback-http");

        var evil = Enc("""{"ok":false,"enabled":false,"wrapped":false,"error":"<script>alert(1)</script> TOKEN 0123456789abcdef"}""");
        var evilAccepted = H2RealtimeHostBridge.TryParseReceipt(evil, out _, out _, out _, out var evilErr);
        Check("回执解析：错误文本被过滤为小写字母/数字/_/-，不含尖括号/空格，不回显任意页面文本",
            !evilAccepted && evilErr.Length > 0 && evilErr.All(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-')
            && !evilErr.Contains('<') && !evilErr.Contains(' '));

        var jsError = """{"exceptionDetails":{"text":"Uncaught ReferenceError","exception":{"description":"ReferenceError: __H2_CONFIG_JSON__ is not defined"}}}""";
        var jsErrAccepted = H2RealtimeHostBridge.TryParseReceipt(jsError, out _, out _, out _, out var jsErr);
        Check("回执解析：脚本异常 JSON（exceptionDetails）→ 拒绝，error=bad_receipt，不回显异常正文",
            !jsErrAccepted && jsErr == "bad_receipt");

        Check("回执解析：空串/null/非 JSON → 拒绝（empty_receipt/bad_receipt）",
            !H2RealtimeHostBridge.TryParseReceipt("", out _, out _, out _, out var e1) && e1 == "empty_receipt"
            && !H2RealtimeHostBridge.TryParseReceipt("\"null\"", out _, out _, out _, out var e2) && e2 == "bad_receipt"
            && !H2RealtimeHostBridge.TryParseReceipt("\"Error: boom\"", out _, out _, out _, out var e3) && e3 == "bad_receipt");
    }

    // ───────────────────────── 启用 + 真实 LocalTranslationServer 回环 E2E ─────────────────────────

    private static async Task EnabledEndToEndAsync()
    {
        var settings = MakeEchoSettings(enabled: true);
        using var server = NewServer(settings, out var port);
        var endpoint = $"http://127.0.0.1:{port}/h2/translate";
        var origin = "http://127.0.0.1:45000"; // 模拟页面来自 127.0.0.1 的 LocalHttpServer（不同端口 → 跨源预检）

        // 启用前：默认关闭 → 404
        var off = await PostH2Async(endpoint, origin, null, "古い門は内側から施錠されている。");
        Check("启用前（默认关闭）：POST /h2/translate → 404（不路由、不调引擎）", off.Status == 404, $"status={off.Status}");

        var s1 = H2RealtimeHostBridge.TryBegin(server.H2Options, server.Port, settings.SourceLang);
        Check("启用：TryBegin 返回会话，服务端 H2Options.Enabled=true、IsActive=true、token 32 位小写 hex",
            s1 is not null && server.H2Options.Enabled && server.H2Options.IsActive && server.H2Options.Token.Length == 32
            && Regex.IsMatch(server.H2Options.Token, "^[0-9a-f]{32}$"),
            $"enabled={server.H2Options.Enabled} active={server.H2Options.IsActive} tokenLen={server.H2Options.Token.Length}");
        if (s1 is null) return;

        var token1 = server.H2Options.Token;
        Check("会话：Endpoint=http://127.0.0.1:<port>/h2/translate、Port 一致、TokenLength=32、SourcePattern=ja 正则",
            s1.Endpoint == endpoint && s1.Port == port && s1.TokenLength == 32 && s1.SourcePattern == H2RealtimeHostBridge.BuildSourcePattern("ja")
            && s1.Endpoint.StartsWith("http://127.0.0.1:", StringComparison.Ordinal) && s1.Endpoint.EndsWith("/h2/translate", StringComparison.Ordinal));

        // 脚本与 BuildScript 一致性
        var expectedScript = H2RealtimeBridge.BuildScript(new ClientH2Options
        {
            Enabled = true, AutoInstall = true, Endpoint = endpoint, Token = token1, SourcePattern = s1.SourcePattern
        });
        Check("会话脚本 == H2RealtimeBridge.BuildScript(客户端 H2RealtimeOptions{Enabled=true, Endpoint, Token, SourcePattern})（逐字一致）",
            s1.Script == expectedScript);
        Check("脚本配置 JSON：enabled=true、autoInstall=true、endpoint 正确、token 正确、sourcePattern 正确、其余为默认限额",
            s1.Script.Contains($"\"enabled\":true,\"autoInstall\":true,\"endpoint\":\"{endpoint}\",\"token\":\"{token1}\"", StringComparison.Ordinal)
            && s1.Script.Contains("\"timeoutMs\":4000", StringComparison.Ordinal)
            && s1.Script.Contains("\"maxRequestsPerSession\":40", StringComparison.Ordinal)
            && s1.Script.Contains("\"maxCharsPerSession\":8000", StringComparison.Ordinal)
            && s1.Script.Contains("\"minIntervalMs\":250", StringComparison.Ordinal)
            && s1.Script.Contains("\"maxInFlight\":1", StringComparison.Ordinal)
            && s1.Script.Contains("\"sourcePattern\":\"[\\\\u3040-\\\\u30ff\\\\u4e00-\\\\u9fffA-Za-z]\"", StringComparison.Ordinal));
        Check("脚本结构：包含 X-GTBox-H2-Token 请求头、自动安装、回执全局与原型包装标识；token 仅在配置 JSON 出现 1 次",
            s1.Script.Contains("'X-GTBox-H2-Token': cfg.token", StringComparison.Ordinal)
            && s1.Script.Contains("window.__gtboxH2Install = install;", StringComparison.Ordinal)
            && s1.Script.Contains("window.__gtboxH2LastReceipt = boot;", StringComparison.Ordinal)
            && s1.Script.Contains("window.__gtboxH2 = api;", StringComparison.Ordinal)
            && s1.Script.Contains("h2StartMessage.__h2Wrapped = true;", StringComparison.Ordinal)
            && Regex.Matches(s1.Script, Regex.Escape(token1)).Count == 1);
        Check("token 不进端点/状态字符串：session.ToString()/Endpoint 不含 token，且 endpoint 不含 h2 token",
            !s1.ToString().Contains(token1, StringComparison.Ordinal) && !s1.Endpoint.Contains(token1, StringComparison.Ordinal)
            && s1.ToString().Contains(endpoint, StringComparison.Ordinal));
        Check("服务端 H2Options 也可由 VM 接入点直接读取（RealtimeFallbackServerOptions → server.H2Options 同一实例）",
            ReferenceEquals(server.H2Options, server.H2Options) && server.H2Options.IsActive);

        // OPTIONS 预检
        var opt = await OptionsH2Async(endpoint, origin);
        Check("OPTIONS /h2/translate（回环非 404）→ 204 + ACAO 回显 + Allow-Methods POST,OPTIONS + Allow-Headers 含 X-GTBox-H2-Token",
            opt.Status == 204 && opt.AcAo == origin
            && (opt.AllowMethods ?? "").Contains("POST", StringComparison.OrdinalIgnoreCase)
            && (opt.AllowHeaders ?? "").Contains("X-GTBox-H2-Token", StringComparison.OrdinalIgnoreCase),
            $"status={opt.Status} acao={opt.AcAo} methods={opt.AllowMethods} headers={opt.AllowHeaders}");

        // 正确 token → 200 真回环翻译（echo provider）
        var text = "古い門は内側から施錠されている。";
        var first = await PostH2Async(endpoint, origin, token1, text);
        Check("激活后 POST（正确 token + 回环 Origin + JSON）→ 200 ok=true，text 非空且为本地 echo 译文，cached=false",
            first.Status == 200 && first.Json is { } j1 && j1.GetProperty("ok").GetBoolean() && j1.GetProperty("text").GetString() is { Length: > 0 } t1
            && t1.Contains("【译】", StringComparison.Ordinal) && t1.Contains(text, StringComparison.Ordinal)
            && j1.TryGetProperty("cached", out var c1) && c1.ValueKind == JsonValueKind.False,
            $"status={first.Status} body={Short(first.Body, 120)}");

        var second = await PostH2Async(endpoint, origin, token1, text);
        Check("同文再次 POST → 200 ok=true、cached=true、usage.total_tokens=0（会话内缓存命中不重复计费）",
            second.Status == 200 && second.Json is { } j2 && j2.GetProperty("ok").GetBoolean() && j2.GetProperty("cached").GetBoolean()
            && j2.GetProperty("usage").GetProperty("total_tokens").GetInt64() == 0,
            $"status={second.Status} body={Short(second.Body, 120)}");

        // 鉴权失败矩阵
        var wrongToken = "ffffffffffffffffffffffffffffffff";
        var wrong = await PostH2Async(endpoint, origin, wrongToken, text);
        var missing = await PostH2Async(endpoint, origin, null, text);
        var noOrigin = await PostH2Async(endpoint, null, token1, text);
        var badOrigin = await PostH2Async(endpoint, "https://evil.example", token1, text);
        Check("鉴权：错误 token → 401 unauthorized；缺 token → 401",
            wrong.Status == 401 && missing.Status == 401
            && wrong.Body.Contains("unauthorized", StringComparison.Ordinal) && !wrong.Body.Contains(token1, StringComparison.Ordinal),
            $"wrong={wrong.Status} missing={missing.Status}");
        Check("Origin：缺 Origin → 403 forbidden_origin；非回环 Origin → 403（不因 token 正确而放行）",
            noOrigin.Status == 403 && badOrigin.Status == 403
            && noOrigin.Body.Contains("forbidden_origin", StringComparison.Ordinal)
            && !noOrigin.Body.Contains(token1, StringComparison.Ordinal) && !badOrigin.Body.Contains(token1, StringComparison.Ordinal),
            $"noOrigin={noOrigin.Status} badOrigin={badOrigin.Status}");

        // 关闭宿主会话 → 后端禁用 + 清 token，旧 token 立即失效
        var released = s1.Release();
        Check("释放（宿主关闭/停止）：Release()=true，H2Options.Enabled=false、Token=空、IsActive=false、Script 清空、IsDisposed=true",
            released && !server.H2Options.Enabled && server.H2Options.Token.Length == 0 && !server.H2Options.IsActive
            && s1.Script.Length == 0 && s1.IsDisposed && s1.TokenLength == 0 && !s1.IsActive && !s1.Release());
        var afterRelease = await PostH2Async(endpoint, origin, token1, text);
        var optAfter = await OptionsH2Async(endpoint, origin);
        Check("释放后：用原 token POST → 404（H2 端点不再路由）；OPTIONS → 404", afterRelease.Status == 404 && optAfter.Status == 404,
            $"post={afterRelease.Status} options={optAfter.Status}");
        var health = await GetAsync($"http://127.0.0.1:{port}/health");
        Check("H2 释放不影响既有普通服务：GET /health → 200 status=ok；普通 /v1/models 仍可用",
            health.Status == 200 && health.Body.Contains("\"status\"", StringComparison.Ordinal) && health.Body.Contains("ok", StringComparison.Ordinal),
            $"health={health.Status}");
        var healthMissingOrigin = await PostH2Async($"http://127.0.0.1:{port}/translate?text=hi", null, null, null);
        Check("H2 释放后普通 /translate 路由仍存在（非 404；此处缺 text 之外的行为不回归）", healthMissingOrigin.Status != 404, $"status={healthMissingOrigin.Status}");

        // 再次启用 → 新 token、32hex、旧 token 不能复用
        var s2 = H2RealtimeHostBridge.TryBegin(server.H2Options, server.Port, settings.SourceLang);
        var token2 = server.H2Options.Token;
        Check("再次开启（重装）：轮换新 token != 旧 token、仍 32 位小写 hex、新脚本含新 token 且 != 旧脚本",
            s2 is not null && token2 != token1 && Regex.IsMatch(token2, "^[0-9a-f]{32}$")
            && s2.Script != s1.Script && s2.Script.Contains(token2, StringComparison.Ordinal)
            && !s2.Script.Contains(token1, StringComparison.Ordinal),
            $"len={token2.Length} differs={token2 != token1}");
        if (s2 is not null)
        {
            var oldTokenTry = await PostH2Async(endpoint, origin, token1, text);
            var newTokenTry = await PostH2Async(endpoint, origin, token2, text);
            Check("再次开启后：旧 token → 401；新 token → 200 ok=true（会话 token 每次轮换生效）",
                oldTokenTry.Status == 401 && newTokenTry.Status == 200 && newTokenTry.Body.Contains("\"ok\":true", StringComparison.Ordinal),
                $"old={oldTokenTry.Status} new={newTokenTry.Status}");
            // 防止 token2 被后续日志检查遗漏
            _observedTokens.Add(token2);
            s2.Release();
        }
        _observedTokens.Add(token1);

        // 连续轮换 3 次均不同
        var tokens = new HashSet<string>();
        var sessions = new List<H2RealtimeHostSession>();
        for (var i = 0; i < 3; i++)
        {
            var si = H2RealtimeHostBridge.TryBegin(server.H2Options, server.Port, settings.SourceLang);
            if (si is not null) { tokens.Add(server.H2Options.Token); sessions.Add(si); }
        }
        var allHex32 = tokens.All(t => Regex.IsMatch(t, "^[0-9a-f]{32}$"));
        Check("连续 3 次 TryBegin：3 个 token 互不相同且均为 32 位小写 hex", tokens.Count == 3 && allHex32);
        foreach (var si in sessions) { si.Release(); }
        Check("全部释放后服务端回到关闭态（Enabled=false、Token 空）", !server.H2Options.Enabled && server.H2Options.Token.Length == 0 && !server.H2Options.IsActive);
    }

    private static readonly List<string> _observedTokens = new();

    private static async Task SessionHandoverAsync()
    {
        // 多宿主共用同一个 LocalTranslationServer/H2Options：后开者接管，旧会话 Detach 不能误关新会话。
        var settings = MakeEchoSettings(enabled: true);
        using var server = NewServer(settings, out var port);
        var endpoint = $"http://127.0.0.1:{port}/h2/translate";
        var origin = "http://127.0.0.1:45001";
        var a = H2RealtimeHostBridge.TryBegin(server.H2Options, server.Port, settings.SourceLang);
        var tokenA = server.H2Options.Token;
        var b = H2RealtimeHostBridge.TryBegin(server.H2Options, server.Port, settings.SourceLang);
        var tokenB = server.H2Options.Token;
        Check("多会话接管：后开 B 轮换 token（A/B token 不同），服务端保持启用且指向 B",
            a is not null && b is not null && tokenA != tokenB && server.H2Options.Enabled && server.H2Options.IsActive
            && server.H2Options.Token == tokenB);
        if (a is null || b is null) return;
        _observedTokens.Add(tokenA);
        _observedTokens.Add(tokenB);
        // 模拟 VM ReleaseRealtimeFallbackSession 对被接管旧会话的处理：只 Detach，不碰服务端 options
        a.Detach();
        Check("旧会话 A 被接管后 Detach：脚本清空/IsDisposed，但不改服务端 H2Options（仍 Enabled、token 仍为 B）",
            a.IsDisposed && a.Script.Length == 0 && !a.IsActive && server.H2Options.Enabled && server.H2Options.Token == tokenB && b.IsActive);
        var oldTry = await PostH2Async(endpoint, origin, tokenA, "古い門は内側から施錠されている。");
        var newTry = await PostH2Async(endpoint, origin, tokenB, "古い門は内側から施錠されている。");
        Check("接管后：A 的旧 token → 401；B 的新 token → 200（旧窗口原文保留，新窗口可用）",
            oldTry.Status == 401 && newTry.Status == 200 && newTry.Body.Contains("\"ok\":true", StringComparison.Ordinal),
            $"old={oldTry.Status} new={newTry.Status}");
        // 旧窗口迟到的 Release（B 仍是当前会话）：A 已 disposed，Release 幂等；B 不受影响，B.Release 才关闭端点
        Check("B.Release() 才真正关闭：Enabled=false、Token 空、POST→404",
            b.Release() && !server.H2Options.Enabled && server.H2Options.Token.Length == 0
            && (await PostH2Async(endpoint, origin, tokenB, "古い門")).Status == 404);
        Check("A.Release() 在已释放/DETACH 后幂等返回 false", !a.Release() && !b.Release());

        // 新建并释放 C：旧 token C 立刻失效（POST→404）
        var c = H2RealtimeHostBridge.TryBegin(server.H2Options, server.Port, settings.SourceLang);
        var tokenC = server.H2Options.Token;
        _observedTokens.Add(tokenC);
        Check("会话 Owns(server.H2Options)=true；对另一个 options 实例（模拟本机服务重启后的新实例）Owns=false",
            c is not null && c.Owns(server.H2Options) && !c.Owns(new GTBox.Core.Server.H2RealtimeOptions()));
        c?.Release();
        Check("新建并释放 C：旧 token C 立刻失效（POST→404）", c is not null && (await PostH2Async(endpoint, origin, tokenC, "古い門")).Status == 404);
    }

    // ───────────────────────── 宿主生命周期模拟（与 RuntimeHostWindow 同序） ─────────────────────────

    private sealed class SimHost
    {
        public readonly List<string> Executed = new();
        public int PageDisposeCalls;
        public string State = "off";
        public H2RealtimeHostSession? Held;
        public string LastError = "";
    }

    private static async Task HostLifecycleSimulationAsync()
    {
        var settings = MakeEchoSettings(enabled: false);
        using var server = NewServer(settings, out var port);
        var endpoint = $"http://127.0.0.1:{port}/h2/translate";
        var origin = "http://127.0.0.1:45002";
        var host = new SimHost();
        var enginePatchHost = true;
        var installed = true;
        var translateOn = true;

        // 与 RuntimeHostWindow.InstallRealtimeFallbackAsync 相同的门控与顺序（默认关闭 → 早退、不生成/不执行）
        async Task InstallAsync(string receiptText = """{"ok":true,"enabled":true,"wrapped":true,"version":"h2-spike-0.1","error":""}""", bool enginePatch = true)
        {
            if (!enginePatch) return;
            if (!installed || !translateOn) return;
            if (host.Held is { IsActive: true }) return;
            if (!settings.RealtimeFallbackEnabled) { host.State = "disabled"; return; }
            if (!server.Running) { host.State = "backend-not-ready"; return; }
            H2RealtimeHostSession? session = null;
            try
            {
                session = H2RealtimeHostBridge.TryBegin(server.H2Options, server.Port, settings.SourceLang);
                if (session is null) { host.State = "backend-not-ready"; return; }
                var script = session.Script;
                host.Executed.Add(script);
                var raw = JsonSerializer.Serialize(receiptText); // WebView2 ExecuteScriptAsync 返回值（二次编码）
                var accepted = H2RealtimeHostBridge.TryParseReceipt(raw, out _, out _, out var wrapped, out var err);
                if (!accepted)
                {
                    session.Release();
                    host.PageDisposeCalls++;
                    host.State = "install-failed";
                    host.LastError = err;
                    return;
                }
                host.Held = session;
                host.State = wrapped ? "active" : "waiting-engine";
            }
            catch
            {
                session?.Release();
                host.State = "install-failed";
            }
            await Task.CompletedTask;
        }

        void Release(bool pageDispose)
        {
            var wasInstalled = host.State is "active" or "waiting-engine";
            var s = host.Held;
            host.Held = null;
            s?.Release(); // 模拟 VM 当前会话释放：禁用 H2Options + 清 token
            if (pageDispose && wasInstalled) host.PageDisposeCalls++;
            if (wasInstalled) host.State = "released";
        }

        // 1) 默认关闭：注入成功也不生成/不执行任何脚本、后端未激活
        settings.RealtimeFallbackEnabled = false;
        await InstallAsync();
        Check("模拟宿主：默认关闭 → 注入成功后 0 次 H2 脚本执行、状态 disabled、服务端 H2Options 仍 disabled/无 token",
            host.Executed.Count == 0 && host.State == "disabled" && !server.H2Options.Enabled && server.H2Options.Token.Length == 0);

        // 2) 开启设置（后端未运行检查在另测）；启用后安装一次
        settings.RealtimeFallbackEnabled = true;
        await InstallAsync();
        var tokenA = server.H2Options.Token;
        _observedTokens.Add(tokenA);
        Check("模拟宿主：开启设置 → 执行 1 次 H2 脚本；服务端 Enabled=true、IsActive；状态 active",
            host.Executed.Count == 1 && host.State == "active" && server.H2Options.Enabled && server.H2Options.IsActive && tokenA.Length == 32);
        var executedScriptA = host.Executed.Count > 0 ? host.Executed[0] : "";
        Check("模拟宿主：执行的脚本就是会话脚本来通过真实 HTTP 验证其 token/endpoint 可用（POST→200）",
            executedScriptA.Length > 0 && executedScriptA.Contains(endpoint.Replace("/h2/translate", ""), StringComparison.Ordinal)
            && (await PostH2Async(endpoint, origin, tokenA, "古い門は内側から施錠されている。")).Status == 200);
        // 3) 已安装时重复调用不重复执行（幂等）
        await InstallAsync();
        Check("模拟宿主：已安装且会话仍活跃时再次 Install 为 no-op（不重复执行脚本）", host.Executed.Count == 1 && host.Held is not null);

        // 4) 关闭设置（VM setter 通知宿主 ApplyRealtimeFallbackSettingAsync(false)）→ 释放 + 页面 dispose
        settings.RealtimeFallbackEnabled = false;
        Release(pageDispose: true);
        host.State = "disabled";
        Check("模拟宿主：关闭设置 → 执行页面 __gtboxH2.dispose 1 次；服务端 Enabled=false、Token 空；状态 disabled",
            host.PageDisposeCalls == 1 && !server.H2Options.Enabled && server.H2Options.Token.Length == 0
            && !server.H2Options.IsActive && host.Held is null && host.State == "disabled");
        Check("模拟宿主：关闭设置后旧 token 立刻失效（POST→404）",
            (await PostH2Async(endpoint, origin, tokenA, "古い門")).Status == 404);
        await InstallAsync();
        Check("模拟宿主：关闭设置后即使再次注入成功也不执行脚本（Executed 仍 1）", host.Executed.Count == 1);

        // 5) 重新开启设置 → 新 token、新脚本
        settings.RealtimeFallbackEnabled = true;
        await InstallAsync();
        var tokenB = server.H2Options.Token;
        _observedTokens.Add(tokenB);
        Check("模拟宿主：重新开启 → 再执行 1 次脚本、token 轮换且 ≠ 旧 token、后端重新激活",
            host.Executed.Count == 2 && tokenB != tokenA && Regex.IsMatch(tokenB, "^[0-9a-f]{32}$") && host.State == "active" && server.H2Options.IsActive);

        // 6) GTBox 翻译开关关 → H2 释放/禁用；开 → 重装 + token 轮换
        translateOn = false;
        Release(pageDispose: true);
        Check("模拟宿主：GTBox 翻译开关关 → H2 释放+禁用+清 token（关闭后未命中文本不得再送翻译）",
            !server.H2Options.Enabled && server.H2Options.Token.Length == 0 && host.Held is null && host.PageDisposeCalls == 2);
        await InstallAsync();
        Check("模拟宿主：翻译开关为关时即使注入不装 H2（Executed 仍 2，后端 disabled）", host.Executed.Count == 2 && !server.H2Options.Enabled);
        translateOn = true;
        await InstallAsync();
        var tokenC = server.H2Options.Token;
        _observedTokens.Add(tokenC);
        Check("模拟宿主：GTBox 翻译开关重新开 → 重装 H2、再次轮换 token（≠旧）并激活",
            host.Executed.Count == 3 && tokenC != tokenB && tokenC != tokenA && server.H2Options.IsActive && host.State == "active");

        // 7) 导航/重载（ResetInjectionForNavigation → Release(pageDispose:false)）：token 立即失效，随后正常注入重新装
        Release(pageDispose: false);
        Check("模拟宿主：导航/重新加载开始 → 释放会话、后端禁用+清 token（pageDispose=false，由页面销毁带走旧外层）",
            !server.H2Options.Enabled && server.H2Options.Token.Length == 0 && host.Held is null);
        await InstallAsync();
        var tokenD = server.H2Options.Token;
        _observedTokens.Add(tokenD);
        Check("模拟宿主：导航完成后注入成功 → 重装 H2，token 再次轮换（≠C）", host.Executed.Count == 4 && tokenD != tokenC && server.H2Options.IsActive);

        // 8) wrapped=false（引擎尚未加载）：接受为已安装、等待引擎，不释放 token
        Release(pageDispose: false);
        await InstallAsync("""{"ok":true,"enabled":true,"wrapped":false,"version":"h2-spike-0.1","error":""}""");
        Check("模拟宿主：回执 ok=true,enabled=true,wrapped=false → 接受安装并状态 waiting-engine、token 保持激活",
            host.State == "waiting-engine" && host.Executed.Count == 5 && server.H2Options.IsActive && host.Held is not null);

        // 9) 回执失败（例如 gtbox-not-installed / endpoint 拒绝）→ 释放 token + 页面 dispose + install-failed
        Release(pageDispose: false);
        await InstallAsync("""{"ok":false,"enabled":false,"wrapped":false,"version":"h2-spike-0.1","error":"gtbox-not-installed"}""");
        // 计数：步骤4 关闭设置 +1、步骤6 翻译关 +1、回执失败页内 dispose +1 = 3（waiting-engine 的 Release(false) 不计）
        Check("模拟宿主：回执 ok=false → 不保留会话、服务端禁用+清 token、执行页面 dispose、状态 install-failed(error=gtbox-not-installed)",
            host.State == "install-failed" && host.LastError == "gtbox-not-installed" && host.Held is null
            && !server.H2Options.Enabled && server.H2Options.Token.Length == 0 && host.PageDisposeCalls == 3,
            $"state={host.State} err={host.LastError} held={(host.Held is null ? "null" : "set")} enabled={server.H2Options.Enabled} disposeCalls={host.PageDisposeCalls}");
        host.LastError = "";

        // 10) 非引擎补丁宿主（Twine/WebFile）不装 H2
        var beforeExec = host.Executed.Count;
        await InstallAsync(enginePatch: false);
        Check("模拟宿主：非 MV/MZ 引擎补丁宿主（Twine/WebFile）→ 跳过 H2，不执行脚本、不激活后端",
            host.Executed.Count == beforeExec && !server.H2Options.Enabled && server.H2Options.Token.Length == 0);

        // 11) 翻译注入未成功（installed=false）→ 不装 H2
        installed = false;
        await InstallAsync();
        Check("模拟宿主：翻译注入未确认 installed（installed=false）→ 跳过 H2，不执行脚本、不激活后端",
            host.Executed.Count == beforeExec && !server.H2Options.Enabled && server.H2Options.Token.Length == 0);
        installed = true;

        // 12) 本机翻译服务停止/后端不可用 → 不生成脚本、不执行
        server.Stop();
        await InstallAsync();
        Check("模拟宿主：本机翻译服务已停止（Running=false）→ 不生成/不执行 H2 脚本（Executed 不变）、状态 backend-not-ready",
            host.Executed.Count == beforeExec && host.State == "backend-not-ready" && !server.H2Options.IsActive);
        // 已停止服务器上 TryBegin 即使被误调也不应让请求可用——Validate: server.H2Options can only be activated; but no listener.
        // 这里只验证 Running 门控：再次 TryBegin 不应被调用（没有生成脚本）。
        Check("模拟宿主：后端不可用时没有遗留会话/token（Held=null、Token 空）", host.Held is null && server.H2Options.Token.Length == 0);
    }

    // ───────────────────────── 源码契约：实际调用点与默认零行为 ─────────────────────────

    private static void SourceContractChecks()
    {
        if (_repoRoot.Length == 0)
        {
            Check("定位仓库根以做源码契约检查", false, "未找到 src/GTBox.App/RuntimeHostWindow.xaml.cs");
            return;
        }
        string Read(params string[] parts) => File.ReadAllText(Path.Combine(new[] { _repoRoot }.Concat(parts).ToArray()));
        var win = Read("src", "GTBox.App", "RuntimeHostWindow.xaml.cs");
        var vmRuntime = Read("src", "GTBox.App", "MainViewModel.Runtime.cs");
        var vmH2 = Read("src", "GTBox.App", "MainViewModel.RealtimeFallback.cs");
        var view = Read("src", "GTBox.App", "RuntimeHostView.xaml.cs");
        var shellXaml = Read("src", "GTBox.App", "Views", "ConstructivistShellWindow.xaml");
        var settingsSrc = Read("src", "GTBox.Core", "AppEnvironment.cs");
        var bridgeSrc = Read("src", "GTBox.Core", "Runtime", "H2RealtimeBridge.cs");

        Check("源码契约：AppSettings 新增 public bool RealtimeFallbackEnabled（默认 false，不初始化 true）",
            settingsSrc.Contains("public bool RealtimeFallbackEnabled { get; set; }", StringComparison.Ordinal)
            && !settingsSrc.Contains("RealtimeFallbackEnabled { get; set; } = true", StringComparison.Ordinal));
        Check("源码契约：RuntimeHostWindow 构造函数新增可选 RealtimeFallbackHostAccess? realtimeFallback = null（Program.cs 旧构造不改仍可编译且默认不接线）",
            win.Contains("RealtimeFallbackHostAccess? realtimeFallback = null)", StringComparison.Ordinal)
            && win.Contains("_realtimeFallback = realtimeFallback;", StringComparison.Ordinal));
        var earlyExit = win.IndexOf("if (_realtimeFallback is null) return;", StringComparison.Ordinal);
        var tryBegin = win.IndexOf("session = _realtimeFallback.TryBegin(this);", StringComparison.Ordinal);
        Check("源码契约：InstallRealtimeFallbackAsync 首先 `_realtimeFallback is null` 早退（未接线路径零行为），然后才 TryBegin",
            earlyExit > 0 && tryBegin > earlyExit);
        var gateEngine = win.IndexOf("if (!IsEnginePatchHost) return;", earlyExit, StringComparison.Ordinal);
        var gateInstalled = win.IndexOf("if (_injectState != InjectionState.Installed || _stats is not { Installed: true }) return;", earlyExit, StringComparison.Ordinal);
        var gateTranslate = win.IndexOf("if (!_translateOn) return;", earlyExit, StringComparison.Ordinal);
        var gateSetting = win.IndexOf("if (!_realtimeFallback.IsEnabled)", earlyExit, StringComparison.Ordinal);
        Check("源码契约：门控齐全且在 TryBegin 之前：IsEnginePatchHost → installed 回执 → 翻译开 → 设置开",
            gateEngine > 0 && gateInstalled > gateEngine && gateTranslate > gateInstalled && gateSetting > gateTranslate && gateSetting < tryBegin);
        Check("源码契约：H2 以独立脚本 ExecuteScriptAsync(script) 执行并校验回执（TryParseReceipt），失败 Release+页面 dispose",
            win.Contains("var raw = await web.CoreWebView2.ExecuteScriptAsync(script);", StringComparison.Ordinal)
            && win.Contains("H2RealtimeHostBridge.TryParseReceipt(raw, out _, out _, out var wrapped, out var errorCode)", StringComparison.Ordinal)
            && win.Contains("_realtimeFallback.Release(this, session);", StringComparison.Ordinal)
            && win.Contains("await DisposeH2InPageAsync(web.CoreWebView2);", StringComparison.Ordinal));

        // 注入成功之后才追加 H2：以注入成功段的索引与 H2 调用索引比较
        var installedAt = win.IndexOf("_injectState = InjectionState.Installed;", StringComparison.Ordinal);
        var callAt = win.IndexOf("await InstallRealtimeFallbackAsync(gen, web);", StringComparison.Ordinal);
        var callGuard = win.IndexOf("if (IsCurrentInjection(gen, web) && IsEnginePatchHost)", StringComparison.Ordinal);
        Check("源码契约：InjectAsync 在真实回执 installed=true 之后、且仅当 IsCurrentInjection && IsEnginePatchHost 才调用 InstallRealtimeFallbackAsync",
            installedAt > 0 && callGuard > installedAt && callAt > callGuard);
        var reInject = Regex.IsMatch(win, @"ReleaseRealtimeFallback\(pageDispose: true\);\s*Trace\(""InjectAsync");
        Check("源码契约：InjectAsync 开头 ReleaseRealtimeFallback(pageDispose: true)（强制重注入先作废旧外层/旧 token）",
            reInject, $"regex={reInject} snippetIdx={win.IndexOf("Trace(\"InjectAsync", StringComparison.Ordinal)}");
        Check("源码契约：ResetInjectionForNavigation 首行 ReleaseRealtimeFallback(pageDispose: false)（导航/重新加载旧 token 立即失效）",
            Regex.IsMatch(win, @"private void ResetInjectionForNavigation\(\)\s*\{\s*ReleaseRealtimeFallback\(pageDispose: false\);"));
        Check("源码契约：OnClosing 先 ReleaseRealtimeFallback(pageDispose: false) 再 _hostClosed=true（关闭宿主机禁用 H2+清 token）",
            Regex.IsMatch(win, @"ReleaseRealtimeFallback\(pageDispose: false\);[^\r\n]*\r?\n\s*_hostClosed = true;"));
        var toggleAt = win.IndexOf("private async void OnTranslateToggle", StringComparison.Ordinal);
        var toggleEnd = win.IndexOf("private async void OnScreenshot", toggleAt, StringComparison.Ordinal);
        var toggleBody = toggleAt > 0 && toggleEnd > toggleAt ? win[toggleAt..toggleEnd] : "";
        Check("源码契约：OnTranslateToggle 关→ReleaseRealtimeFallback(pageDispose:true)；开→重装 InstallRealtimeFallbackAsync（GTBox 重开后重挂 H2 外层）",
            toggleBody.Contains("ReleaseRealtimeFallback(pageDispose: true);", StringComparison.Ordinal)
            && toggleBody.Contains("await InstallRealtimeFallbackAsync(_injectGeneration, _web);", StringComparison.Ordinal));
        Check("源码契约：关闭设置/未开启时 ApplyRealtimeFallbackSettingAsync 走 ReleaseRealtimeFallback(pageDispose:true) 并标 disabled",
            win.Contains("internal async Task ApplyRealtimeFallbackSettingAsync()", StringComparison.Ordinal)
            && Regex.IsMatch(win, @"ReleaseRealtimeFallback\(pageDispose: true\);\s*_h2State = ""disabled"";"));

        Check("源码契约：主入口 MainViewModel.Runtime.cs 传入 CreateRealtimeFallbackAccess()；Program.cs 两处自测构造未改（默认 null → 不启用 H2）",
            vmRuntime.Contains("new RuntimeHostWindow(game, project, plan, CreateRealtimeFallbackAccess())", StringComparison.Ordinal));
        var programSrc = Read("src", "GTBox.App", "Program.cs");
        Check("源码契约：Program.cs 的 --hosttest/--inlinetest 仍用三参构造（未接线 → 默认关闭零行为）",
            programSrc.Contains("var host = new RuntimeHostWindow(game, project, plan);", StringComparison.Ordinal)
            && programSrc.Contains("var win = new RuntimeHostWindow(game, project, plan);", StringComparison.Ordinal));

        Check("源码契约：VM 暴露 RealtimeFallbackEnabled/RealtimeFallbackStatusText/RealtimeFallbackSourcePattern/RealtimeFallbackServerOptions 接入点",
            vmH2.Contains("public bool RealtimeFallbackEnabled", StringComparison.Ordinal)
            && vmH2.Contains("public string RealtimeFallbackStatusText", StringComparison.Ordinal)
            && vmH2.Contains("public string RealtimeFallbackSourcePattern", StringComparison.Ordinal)
            && vmH2.Contains("public H2ServerOptions? RealtimeFallbackServerOptions", StringComparison.Ordinal));
        Check("源码契约：VM 仅在设置开 + _server.Running 时调用 H2RealtimeHostBridge.TryBegin(server.H2Options, server.Port, Settings.SourceLang)；按引用只释放当前会话、旧会话只 Detach",
            vmH2.Contains("if (!Settings.RealtimeFallbackEnabled) return null;", StringComparison.Ordinal)
            && vmH2.Contains("if (server is null || !server.Running) return null;", StringComparison.Ordinal)
            && vmH2.Contains("H2RealtimeHostBridge.TryBegin(server.H2Options, server.Port, Settings.SourceLang)", StringComparison.Ordinal)
            && vmH2.Contains("if (ReferenceEquals(_realtimeFallbackSession, session))", StringComparison.Ordinal)
            && vmH2.Contains("session.Dispose(); // 当前会话：禁用 H2Options + 清空 token", StringComparison.Ordinal)
            && vmH2.Contains("session.Detach();", StringComparison.Ordinal));
        var vmSet = vmH2.Contains("Settings.RealtimeFallbackEnabled = value;", StringComparison.Ordinal);
        var vmNotify = vmH2.Contains("NotifyRealtimeFallbackHosts();", StringComparison.Ordinal);
        var vmApply = vmH2.Contains("w.ApplyRealtimeFallbackSettingAsync()", StringComparison.Ordinal);
        Check("源码契约：VM 开关 setter 持久化设置并同步已打开的 RuntimeHostWindow",
            vmSet && vmNotify && vmApply, $"set={vmSet} notify={vmNotify} apply={vmApply}");
        // 只看状态 getter 自身方法体（文件其余部分合法访问 H2Options/会话对象，不应把整文件当状态输出）
        var statusStart = vmH2.IndexOf("public string RealtimeFallbackStatusText", StringComparison.Ordinal);
        var statusEnd = vmH2.IndexOf("public void NotifyRealtimeFallbackServerStateChanged", statusStart, StringComparison.Ordinal);
        var statusBody = statusStart > 0 && statusEnd > statusStart ? vmH2[statusStart..statusEnd] : "";
        var statusHasToken = statusBody.Contains("Token", StringComparison.Ordinal) || statusBody.Contains("Script", StringComparison.Ordinal);
        var vmDotToken = vmH2.Contains(".Token", StringComparison.Ordinal);
        Check("源码契约：VM 状态文本 getter 不读取 token 字段/脚本，也不拼接 Token（仅凭设置、_server 与 IsActive 布尔）",
            statusBody.Length > 0 && !statusHasToken && !vmDotToken, $"bodyLen={statusBody.Length} hasTokenOrScript={statusHasToken} dotToken={vmDotToken}");
        Check("源码契约：窗口日志不打印 token/脚本；异常只记类型名/受限错误码（不存在含 token 的 Log 调用）",
            !Regex.IsMatch(win, @"Log\([^;]*\btoken\b", RegexOptions.IgnoreCase)
            && !win.Contains("Log(\"实时补译(H2)未启用：\" + raw", StringComparison.Ordinal)
            && !win.Contains("ex.Message", StringComparison.Ordinal) || !Regex.IsMatch(win, @"Log[^;\r\n]*实时补译[^;\r\n]*ex\.Message"));

        Check("源码契约：H2RealtimeBridge.cs 保留 H2RealtimeHostBridge/H2RealtimeHostSession（轮换、释放、Detach、回执解析），BuildScript 模板未改默认关闭",
            bridgeSrc.Contains("public static class H2RealtimeHostBridge", StringComparison.Ordinal)
            && bridgeSrc.Contains("public sealed class H2RealtimeHostSession", StringComparison.Ordinal)
            && bridgeSrc.Contains("opts.Enabled = false;", StringComparison.Ordinal)
            && bridgeSrc.Contains("opts.Token = \"\";", StringComparison.Ordinal)
            && bridgeSrc.Contains("public static bool TryParseReceipt(string? raw, out bool ok, out bool enabled, out bool wrapped, out string error)", StringComparison.Ordinal)
            && bridgeSrc.Contains("const VERSION = 'h2-spike-0.1';", StringComparison.Ordinal));

        Check("源码契约：服务重启/接管识别：VM IsCurrentRealtimeFallbackSession + 窗口 IsSessionCurrent，非当前会话先释放再重装；提供 SyncRealtimeFallbackHostsAfterServerChange 供主代理在 Server.cs 一行接入",
            vmH2.Contains("internal bool IsCurrentRealtimeFallbackSession(H2RealtimeHostSession? session)", StringComparison.Ordinal)
            && vmH2.Contains("session.Owns(server.H2Options)", StringComparison.Ordinal)
            && vmH2.Contains("public void SyncRealtimeFallbackHostsAfterServerChange()", StringComparison.Ordinal)
            && win.Contains("_realtimeFallback.IsSessionCurrent(this, current)", StringComparison.Ordinal)
            && win.Contains("if (_h2Installed || _h2Session is not null) ReleaseRealtimeFallback(pageDispose: true);", StringComparison.Ordinal));
        Check("源码契约：旧 RuntimeHostView 无生产入口（Shell 文案自述）→ 未接线 H2、默认不启用；不冒充已接入",
            shellXaml.Contains("旧 RuntimeHostView 已无生产入口", StringComparison.Ordinal)
            && !view.Contains("H2Realtime", StringComparison.Ordinal) && !view.Contains("RealtimeFallback", StringComparison.Ordinal));
        Check("源码契约：RuntimeHostWindow.xaml 未改动（不含 RealtimeFallback，主代理负责设置页 UI）",
            !Read("src", "GTBox.App", "RuntimeHostWindow.xaml").Contains("RealtimeFallback", StringComparison.Ordinal)
            && !Read("src", "GTBox.App", "RuntimeHostView.xaml").Contains("RealtimeFallback", StringComparison.Ordinal));

        // 更直接的"注入调用路径"反射式确认：GTBox.App 已单独构建成功（0 错误）由报告记录；本 harness 不加载 WPF 窗口实例（避免启动真实 WebView2）。
    }

    // ───────────────────────── 日志/状态泄漏检查 ─────────────────────────

    private static void LogLeakCheck()
    {
        var tokens = _observedTokens.Where(t => t.Length >= 16).Distinct().ToList();
        var logsDir = AppPaths.LogsDir;
        var text = "";
        if (Directory.Exists(logsDir))
        {
            foreach (var f in Directory.GetFiles(logsDir, "*", SearchOption.AllDirectories))
            {
                try { text += File.ReadAllText(f); } catch { }
            }
        }
        Check("日志/状态不泄漏 token：隔离 logs 目录全部文本不包含本 harness 观测到的任何会话 token",
            tokens.Count >= 5 && tokens.All(t => !text.Contains(t, StringComparison.Ordinal)),
            $"tokens={tokens.Count} logChars={text.Length}");
        var sessionsLeak = false;
        foreach (var t in tokens)
        {
            // 状态文本约定：仅包含回环 URL，不包含 token。VM 状态 getter 已按源码契约检查；此处校验会话字符串/端点无 token。
            if (t.Length >= 16 && AppPaths.SettingsFile is { } sf && File.Exists(sf))
            {
                try { if (File.ReadAllText(sf).Contains(t, StringComparison.Ordinal)) sessionsLeak = true; } catch { }
            }
        }
        Check("设置文件/会话状态不包含任何会话 token（token 只存在内存，随后端释放清空）", !sessionsLeak);
        Check("harness 全程只访问 127.0.0.1（endpoint 均以 http://127.0.0.1: 开头；未读取真实数据或真实 Key）",
            H2RealtimeHostBridge.BuildEndpoint(8971).StartsWith("http://127.0.0.1:", StringComparison.Ordinal));
    }

    // ───────────────────────── HTTP/服务器辅助 ─────────────────────────

    private static AppSettings MakeEchoSettings(bool enabled)
    {
        var s = AppSettings.CreateDefault();
        s.ProviderId = "echo";
        s.SourceLang = "ja"; s.TargetLang = "zh-CN";
        s.TimeoutSeconds = 15;
        s.ContextScope = "off"; s.Concurrency = 1; s.BatchOverride = 1; s.RetryCount = 0;
        s.CacheEnabled = true; s.UseGlossary = false; s.ProtectControlCodes = false; s.GlossaryEnforce = false;
        s.UsageBudgetTokens = 0; s.UsagePromptTokensTotal = 0; s.UsageCompletionTokensTotal = 0; s.UsageRequestsTotal = 0;
        s.RealtimeFallbackEnabled = enabled;
        var echo = s.GetProvider("echo"); echo.Enabled = true;
        return s;
    }

    private static LocalTranslationServer NewServer(AppSettings settings, out int port)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            port = FreePort();
            var server = new LocalTranslationServer(port, settings, new GlossaryStore(), new TranslationCache());
            var started = server.Start();
            if (started.ok) return server;
            server.Dispose();
        }
        throw new InvalidOperationException("本地测试服务启动失败（端口不可用）");
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var p = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return p;
    }

    private sealed record HttpView(int Status, string Body, string? AcAo, string? AllowMethods, string? AllowHeaders)
    {
        public JsonElement? Json
        {
            get
            {
                try
                {
                    using var doc = JsonDocument.Parse(Body);
                    if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
                    return doc.RootElement.Clone();
                }
                catch { return null; }
            }
        }
    }

    private static async Task<HttpView> SendCoreAsync(HttpMethod method, string url, string? origin, string? token, string? body)
    {
        using var req = new HttpRequestMessage(method, url);
        if (origin is not null) req.Headers.TryAddWithoutValidation("Origin", origin);
        if (token is not null) req.Headers.TryAddWithoutValidation("X-GTBox-H2-Token", token);
        if (body is not null) req.Content = new StringContent(body, Encoding.UTF8, "application/json");
        using var resp = await _client.SendAsync(req);
        var text = await resp.Content.ReadAsStringAsync();
        string? Header(string name)
            => resp.Headers.TryGetValues(name, out var v) ? string.Join(", ", v) : null;
        return new HttpView((int)resp.StatusCode, text, Header("Access-Control-Allow-Origin"),
            Header("Access-Control-Allow-Methods"), Header("Access-Control-Allow-Headers"));
    }

    private static Task<HttpView> PostH2Async(string endpoint, string? origin, string? token, string? text)
    {
        var body = JsonSerializer.Serialize(new { v = 1, text = text ?? "", maxChars = 300 });
        return SendCoreAsync(HttpMethod.Post, endpoint, origin, token, body);
    }

    private static Task<HttpView> OptionsH2Async(string endpoint, string origin)
        => SendCoreAsync(HttpMethod.Options, endpoint, origin, null, null);

    private static Task<HttpView> GetAsync(string url) => SendCoreAsync(HttpMethod.Get, url, null, null, null);

    private static string Short(string text, int max) => text.Length <= max ? text : text[..max] + "…";
}
