using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using GTBox.Core.Launching;
using GTBox.Core.Models;

namespace GTBox.Core.Runtime;

/// <summary>
/// RPG Maker MV / MZ 的「注入模式」：不改游戏任何文件，启动时用 CDP 连上 NW.js，
/// 注入脚本 hook <c>Bitmap.prototype.drawText</c>，把画到 canvas 上的原文换成译文。
///
/// 为什么不沿用 Electron 那套 DOM 遍历：MV/MZ 的文字是 **canvas 绘制**，DOM 里没有文本节点。
/// 也不沿用「装插件」：那会往 js/plugins 写文件；注入模式一个字节都不写。
/// </summary>
public static class MvMzInjector
{
    /// <summary>
    /// 注入脚本：**直接复用 RuntimeInjection**（同一份脚本两处用）。
    /// enginePatch=true 会同时挂 Window_Base 与 Bitmap.prototype.drawText，
    /// 后者才是 MV/MZ 消息窗/选项窗真正画字的地方。
    /// </summary>
    public static string BuildScript(RuntimeDictionary dict) => RuntimeInjection.BuildScript(dict, enginePatch: true);

    /// <summary>
    /// NekoGakuen_SteamworksAPI 在 MZ 的 SceneManager.initialize/updateScene 里直接读 process.env.USERNAME；
    /// WebView2 没有 NW.js 的 Node 全局，会抛 ReferenceError 并卡在黑屏。仅在启用该插件的 MZ 页面最早补最小只读垫片。
    /// </summary>
    public static bool NeedsWebViewNwProcessShim(string serveRoot)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(serveRoot)) return false;
            var pluginsJs = Path.Combine(serveRoot, "js", "plugins.js");
            var pluginFile = Path.Combine(serveRoot, "js", "plugins", "NekoGakuen_SteamworksAPI.js");
            if (!File.Exists(pluginsJs) || !File.Exists(pluginFile)) return false;
            var text = File.ReadAllText(pluginsJs);
            return Regex.IsMatch(text,
                "\"name\"\\s*:\\s*\"NekoGakuen_SteamworksAPI\"\\s*,\\s*\"status\"\\s*:\\s*true",
                RegexOptions.IgnoreCase);
        }
        catch { return false; }
    }

    /// <summary>
    /// 最小 WebView2 ← NW.js 进程垫片：只供上述插件的只读分支使用。
    /// 故意不定义 require：插件初始化自带 typeof require === 'function' 守卫，无 require 时跳过 greenworks/Steamworks，
    /// 其余 API 由 isSteamClientRun() 安全返回 false；不加载 Node 原生模块、不伪造 Steam 联机/成就功能。
    /// mainModule.filename 供 RMMZ main.js 的 isPathRandomized() 读取，避免 typeof process === 'object' 分支抛错。
    /// </summary>
    public const string WebViewNwProcessShim = """
(function () {
    "use strict";
    if (window.top !== window) return;
    if (typeof window.process !== "undefined") return;
    try {
        var proc = {
            env: { USERNAME: "gtbox", OS: "Windows_NT" },
            platform: "win32",
            arch: "x64",
            versions: {},
            argv: [],
            execPath: "",
            mainModule: { filename: "" },
            cwd: function () { return ""; }
        };
        Object.defineProperty(window, "process", { value: proc, configurable: true, enumerable: false, writable: false });
    } catch (e) { }
})();
""";

    public static string? BuildWebViewNwProcessShim(string serveRoot) =>
        NeedsWebViewNwProcessShim(serveRoot) ? WebViewNwProcessShim : null;

    /// <summary>
    /// RMMZ 默认只在 NW.js/移动端开启内建拉伸（Graphics._defaultStretchMode）；WebView2 中被判为普通桌面浏览器，
    /// _realScale 恒为 1，1200×960 等大画布会被 1264×822 宿主裁切，小画布又不满屏。
    /// 仅对**未自定义拉伸**的 MZ：rmmz_core 加载时记住原始 _defaultStretchMode，在 SceneManager.run 真正开始前核对
    /// 函数身份——游戏/插件已改写（PokeBreeder、VisuMZ 的 Abyssal/goddess 等）就原样尊重；仍是原始实现且返回 false 时
    /// 才让 RMMZ 内建等比拉伸生效（min(视口宽/设计宽, 视口高/设计高)，_realScale 同步用于触摸/鼠标坐标换算）。
    /// 不做强制 CSS transform，也不二次缩放已自带 stretch 的游戏。
    /// </summary>
    public const string WebViewMzStretchShim = """
(function () {
    "use strict";
    if (window.top !== window) return;
    var vanillaDefault = null;
    var vanillaRun = null;
    var done = false;
    function apply() {
        if (done) return;
        done = true;
        try {
            if (!Graphics || typeof Graphics._defaultStretchMode !== "function") return;
            // 任何游戏/插件已自定义拉伸（函数身份变化）：完全不碰，避免拉伸或二次缩放。
            if (vanillaDefault && Graphics._defaultStretchMode !== vanillaDefault) return;
            // 原始实现已返回 true（游戏改了核心默认值）：无需处理。
            if (vanillaDefault && vanillaDefault.call(Graphics) === true) return;
            Graphics._defaultStretchMode = function () { return true; };
        } catch (e) { }
    }
    function hook() {
        if (!vanillaDefault && typeof Graphics !== "undefined" && Graphics &&
            typeof Graphics._defaultStretchMode === "function") {
            vanillaDefault = Graphics._defaultStretchMode;
        }
        if (!vanillaRun && typeof SceneManager !== "undefined" && SceneManager &&
            typeof SceneManager.run === "function") {
            vanillaRun = SceneManager.run;
            SceneManager.run = function () {
                apply();
                return vanillaRun.apply(this, arguments);
            };
            return true;
        }
        return false;
    }
    if (hook()) return;
    var timer = setInterval(function () { if (hook()) clearInterval(timer); }, 10);
    setTimeout(function () { clearInterval(timer); }, 30000);
})();
""";

    /// <summary>
    /// 部分 MV 插件（如 Hakubox_Translate）在 ConfigManager.load→applyData 的回调里直接读 $dataSystem.gameTitle；
    /// NW.js 从本地文件读取数据通常在回调前完成，而 WebView2 走本地 HTTP 的并发 XHR 可能晚于该定时器
    /// （System.json 是 loadDatabase 的第 13 个请求），抛错后被 SceneManager.onError 调 stop() 永久停主循环→黑屏。
    /// 只把 MV 启动数据库（DataManager 两参 open('GET', 'data/X.json')）的 XHR 改成同步，让 loadDatabase 返回时
    /// $dataSystem 等已就绪；地图（loadMapData）、插件带显式 async 参数或非 loadDataFile 调用栈的请求不碰，
    /// 且每个 URL 只同步首次启动加载，避免插件后续两参读取被误同步后设 responseType/timeout 抛 InvalidAccessError。
    /// shortcut: 依赖 Chromium V8 的 Error.stack 精确帧名 DataManager.loadDataFile；若游戏覆盖 Error.stackTraceLimit/prepareStackTrace 则不同步（退回安全异步），届时改用显式一次性启动标记。
    /// </summary>
    public const string WebViewMvBootSyncShim = """
(function () {
    "use strict";
    if (window.top !== window) return;
    if (window.__gtboxMvBootSyncInstalled) return;
    window.__gtboxMvBootSyncInstalled = true;
    var boot = /^\.?\/?data\/(?:Actors|Classes|Skills|Items|Weapons|Armors|Enemies|Troops|States|Animations|Tilesets|CommonEvents|System|MapInfos|Test_[^\/]+)\.json$/i;
    var syncedOnce = Object.create(null);
    var origOpen = XMLHttpRequest.prototype.open;
    XMLHttpRequest.prototype.open = function (method, url) {
        var args = Array.prototype.slice.call(arguments);
        try {
            var u = String(url || '').split('?')[0].replace(/^\.\//, '');
            var key = u.toLowerCase();
            if (args.length < 3 && String(method).toUpperCase() === 'GET' && boot.test(u) && !syncedOnce[key]) {
                var stack = "";
                try { stack = String((new Error()).stack || ""); } catch (e) { }
                if (/(?:^|\n)\s*at\s+(?:async\s+)?DataManager\.loadDataFile\s*\(/.test(stack)) {
                    syncedOnce[key] = true;
                    args[2] = false;
                }
            }
        } catch (e) { }
        return origOpen.apply(this, args);
    };
})();
""";

    /// <summary>读注入状态（CDP evaluate 用的表达式）。带 try/catch，出错时返回可读原因。</summary>
    public const string StatsExpression =
        "(() => { try { return window.__gtboxStats ? window.__gtboxStats() : '(no stats)'; } catch (e) { return 'STATS_ERR: ' + e.message; } })()";

    public static int PickFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    /// <summary>
    /// 构造「普通启动」（直接启动游戏 exe，带调试端口）的 ProcessStartInfo。
    /// 注意：这里不处理日区启动——日区启动必须由 <see cref="LaunchAsync"/> 通过 OwnLocaleSupport（注入 + 回执校验）完成，
    /// 不能从 ProcessStartInfo 走 Process.Start（否则会变成普通启动）。目前只有 CLI inject 会走到本类的日区分支；
    /// GTBox 主界面的 MV/MZ「注入运行」是 WebView2 内置宿主，不启动 exe，见 OwnLocaleSupport.Evaluate 的说明。
    /// </summary>
    public static ProcessStartInfo BuildStartInfo(GameEntry game, int port)
    {
        var portArgument = $"--remote-debugging-port={port}";
        var exe = game.ExePath;
        var psi = new ProcessStartInfo(exe)
        {
            WorkingDirectory = Path.GetDirectoryName(exe) ?? game.RootDir,
            UseShellExecute = false,
            RedirectStandardOutput = false,
            RedirectStandardError = false,
            Arguments = portArgument
        };
        // 本机会话注入 ELECTRON_RUN_AS_NODE；MV/MZ 跑在 NW.js 上，带着它会以 Node 模式启动然后直接退出
        var toRemove = new List<string>();
        foreach (string key in psi.EnvironmentVariables.Keys)
            if (string.Equals(key, "ELECTRON_RUN_AS_NODE", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, "NW_JS_AS_NODE", StringComparison.OrdinalIgnoreCase))
                toRemove.Add(key);
        foreach (var key in toRemove) psi.EnvironmentVariables.Remove(key);
        return psi;
    }

    public sealed class InjectResult
    {
        public bool Ok { get; set; }
        public string? Error { get; set; }
        public int Port { get; set; }
        public Process? Process { get; set; }
        public CdpClient? Client { get; set; }
        public int Entries { get; set; }
        public bool Patched { get; set; }
        public long Hits { get; set; }
        public long Misses { get; set; }
        public override string ToString() =>
            Ok ? $"注入成功：词典 {Entries} 条，已 hook={Patched}，命中 {Hits} / 未命中 {Misses}"
               : "注入失败：" + Error;
    }

    /// <summary>启动游戏并注入。返回结果里保留进程与 CDP 连接（游戏退出前有效）。</summary>
    public static async Task<InjectResult> LaunchAsync(GameEntry game, RuntimeDictionary dict,
        Action<string>? log = null, int readyTimeoutSeconds = 40, CancellationToken ct = default)
    {
        var result = new InjectResult();
        if (string.IsNullOrWhiteSpace(game.ExePath) || !File.Exists(game.ExePath))
        {
            result.Error = "找不到游戏 exe";
            return result;
        }
        if (dict.Entries.Count == 0)
        {
            result.Error = "词典是空的：先提取并翻译这个游戏";
            return result;
        }

        var useLocale = game.RunInJapanese;
        if (useLocale)
        {
            // 自研日区启动预检：原生 x64 且 Hook 组件随包落地才继续；不支持就明确报错，不启动普通进程。
            var support = OwnLocaleSupport.EvaluateExecutable(game.ExePath);
            if (!support.Supported)
            {
                result.Error = support.Reason;
                return result;
            }
        }

        var port = PickFreePort();
        result.Port = port;
        log?.Invoke($"启动游戏（调试端口 {port}，词典 {dict.Entries.Count} 条）…");
        Process? process;
        if (useLocale)
        {
            // OwnLocale 启动同步等进程内回执（最长约 25 秒），放后台线程；成功判定必须回执实测 ACP=932 / LCID=0x0411。
            var outcome = await Task.Run(() =>
                OwnLocaleSupport.LaunchProcess(game, $"--remote-debugging-port={port}"));
            if (!outcome.Ok || outcome.Process is null)
            {
                result.Error = outcome.Message;
                return result;
            }
            process = outcome.Process;
        }
        else
        {
            try
            {
                process = Process.Start(BuildStartInfo(game, port));
            }
            catch (Exception ex)
            {
                result.Error = "启动游戏失败：" + ex.Message;
                return result;
            }
        }
        if (process is null) { result.Error = "启动游戏失败"; return result; }
        result.Process = process;

        var wsUrl = await WaitForTargetAsync(port, readyTimeoutSeconds, ct);
        if (wsUrl is null)
        {
            if (useLocale)
            {
                // 日区启动路径：收掉本次启动的进程树（含其子进程），普通路径保持原有行为不变。
                try { if (!process.HasExited) { process.Kill(true); process.WaitForExit(3000); } } catch { }
                result.Error = "游戏没有开放调试端口（NW.js 版本过旧或被禁用；也可能自研日区启动后的游戏未正常运行）";
            }
            else
            {
                result.Error = "游戏没有开放调试端口（NW.js 版本过旧或被禁用）";
            }
            return result;
        }
        log?.Invoke("CDP 已连接：" + wsUrl);

        CdpClient client;
        try { client = await CdpClient.ConnectAsync(new Uri(wsUrl), ct); }
        catch (Exception ex) { result.Error = "连接调试端口失败：" + ex.Message; return result; }
        result.Client = client;

        await client.SendAsync("Page.enable");
        var added = await client.SendAsync("Page.addScriptToEvaluateOnNewDocument",
            new System.Text.Json.Nodes.JsonObject { ["source"] = BuildScript(dict) });
        if (added is null) { result.Error = "注入脚本失败（CDP 拒绝）"; return result; }
        log?.Invoke("已注入脚本，刷新页面应用…");
        await client.SendAsync("Page.reload");
        await Task.Delay(3000, ct);

        // 作弊面板：与宿主通道同一份脚本，但要绕开 CDP 的消息体积限制
        // （实测单条 16.7 KB 的 Runtime.evaluate 会让 WebSocket 直接 Aborted）。
        // 做法：源码切成 3 KB 小块累积到页面变量，最后 eval 整段 —— 消息都小，体积问题就没了。
        try
        {
            var cheatSrc = GTBox.Core.Engines.MvMzCheats.BuildInlineScript();
            await client.EvaluateStringAsync("window.__gtboxCheatSrc = ''; ''", 8000);
            const int chunkSize = 3000;
            var sentChars = 0;
            for (int i = 0; i < cheatSrc.Length; i += chunkSize)
            {
                var piece = cheatSrc.Substring(i, Math.Min(chunkSize, cheatSrc.Length - i));
                var literal = System.Text.Json.JsonSerializer.Serialize(piece);
                await client.EvaluateStringAsync("window.__gtboxCheatSrc += " + literal + "; ''", 8000);
                sentChars += piece.Length;
            }
            var applied = await client.EvaluateStringAsync(
                "try { eval(window.__gtboxCheatSrc); window.__gtboxCheatSrc = null; 'ok' } " +
                "catch (e) { window.__gtboxCheatSrc = null; 'ERR: ' + e.message }", 20000);
            log?.Invoke($"作弊面板已注入（{sentChars} 字符）：{applied}");
        }
        catch (Exception ex) { log?.Invoke("作弊面板注入失败（不影响翻译）：" + ex.Message); }

        try
        {
            // 统一脚本的统计字段：bitmapPatched / enginePatched / engineHits / hits / misses
            var statsJson = await client.EvaluateStringAsync(StatsExpression);
            if (string.IsNullOrEmpty(statsJson))
            {
                // 诊断：脚本到底有没有跑起来、卡在哪
                var diag = await client.EvaluateStringAsync(
                    "JSON.stringify({t:typeof window.__gtbox, s:typeof window.__gtboxStats, " +
                    "body:!!document.body, ready:document.readyState, " +
                    "hasBitmap:typeof window.Bitmap, hasWB:typeof window.Window_Base})");
                result.Error = "统计为空（脚本可能没执行）诊断：" + diag;
                return result;
            }
            result.Entries = dict.Entries.Count;
            var bm = Regex.Match(statsJson ?? "", "\"bitmapPatched\"\\s*:\\s*(true|false)");
            var ep = Regex.Match(statsJson ?? "", "\"enginePatched\"\\s*:\\s*(true|false)");
            result.Patched = (bm.Success && bm.Groups[1].Value == "true") ||
                             (ep.Success && ep.Groups[1].Value == "true");
            var eh = Regex.Match(statsJson ?? "", "\"engineHits\"\\s*:\\s*(\\d+)");
            var h = Regex.Match(statsJson ?? "", "\"hits\"\\s*:\\s*(\\d+)");
            long ehits = eh.Success ? long.Parse(eh.Groups[1].Value) : 0;
            long dhits = h.Success ? long.Parse(h.Groups[1].Value) : 0;
            result.Hits = ehits > 0 ? ehits : dhits;   // 引擎层命中更能说明"画到屏幕上的字被换了"
            var mi = Regex.Match(statsJson ?? "", "\"misses\"\\s*:\\s*(\\d+)");
            if (mi.Success) result.Misses = long.Parse(mi.Groups[1].Value);
            result.Ok = true;
        }
        catch (Exception ex) { result.Error = "读注入状态失败：" + ex.Message; }
        return result;
    }

    private static async Task<string?> WaitForTargetAsync(int port, int timeoutSeconds, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
                var json = await http.GetStringAsync(new Uri($"http://127.0.0.1:{port}/json/list"), ct);
                using var doc = JsonDocument.Parse(json);
                foreach (var t in doc.RootElement.EnumerateArray())
                {
                    if (t.TryGetProperty("type", out var type) && type.GetString() == "page" &&
                        t.TryGetProperty("webSocketDebuggerUrl", out var ws) &&
                        ws.GetString() is { Length: > 0 } url)
                        return url;
                }
            }
            catch { }
            await Task.Delay(500, ct);
        }
        return null;
    }
}
