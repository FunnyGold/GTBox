using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using GTBox.Core.Launching;
using GTBox.Core.Models;

namespace GTBox.Core.Runtime;

/// <summary>
/// Electron 游戏的运行时会话：带 --remote-debugging-port 启动 → 找到页面 target → CDP 附加 → 注入词典。
/// 支持"由 GTBox 启动"的实例，以及显式附加已运行且带 --remote-debugging-port 的实例（AdoptedExisting：只断开，永不杀）。
/// </summary>
public sealed class ElectronRuntimeSession : IAsyncDisposable
{
    private readonly Process _process;
    private CdpClient _cdp;
    private readonly int _port;
    private bool _disposed;
    private readonly SemaphoreSlim _reconnectLock = new(1, 1);
    private string _wsUrl;
    private string _targetId;
    private int _reconnectCount;

    public GameEntry Game { get; }
    public int Port => _port;
    public CdpClient Cdp => _cdp;
    public string? PageUrl { get; private set; }
    public int ProcessId { get; }
    /// <summary>本轮会话自动重连次数（T3：MV/MZ 原窗口 CDP 远端异常断开后重连）。</summary>
    public int ReconnectCount => _reconnectCount;
    /// <summary>显式附加的既有进程：StopAsync/DisposeAsync 对它永不 Kill，只断 CDP/释放句柄。</summary>
    public bool AdoptedExisting { get; }

    /// <summary>纯决策：只有非既有进程且调用方要求 killGame 时才允许结束进程；AdoptedExisting 永远 false。</summary>
    public static bool ShouldKillOnStop(bool adoptedExisting, bool killGame) => !adoptedExisting && killGame;

    /// <summary>MV/MZ：原版 exe 是 NW.js（Chromium）外壳，可由 GTBox 带本机回环调试端口启动后走 CDP 附加（实验路径）。</summary>
    public static bool IsMvMzEngine(GameEntry? game)
    {
        var engine = (game?.EngineId ?? "").Trim().ToLowerInvariant();
        return engine is "mv" or "mz";
    }

    /// <summary>
    /// MZ 原 exe（NW.js）实验路径的独立浏览器配置目录。NW.js 在没有有效默认配置目录时会直接崩溃
    /// （实测 Chromium85：FATAL variations_service，仅 --remote-debugging-port 且隔离环境时）；放到 GTBox 数据目录，
    /// 不往游戏文件夹写备份/配置。MZ 的存档位于游戏 save 目录，不受浏览器配置目录影响。
    /// </summary>
    public static string GetNwUserDataDir(GameEntry game) =>
        Path.Combine(AppPaths.DataDir, "nw-cdp", game.Id);

    /// <summary>
    /// MV/MZ 页面 target 选择：仅接受本机回环 http://127.0.0.1、位于游戏 RootDir 内的 file://，或 chrome-extension://…/index.html；
    /// devtools/about/background/扩展 service worker 等一律跳过。Electron 不走此校验。
    /// </summary>
    public static bool IsMvMzAttachPageTarget(string? pageUrl, string? gameRootDir)
    {
        if (string.IsNullOrWhiteSpace(pageUrl) || !Uri.TryCreate(pageUrl, UriKind.Absolute, out var page)) return false;
        if (page.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
            return string.Equals(page.Host, "127.0.0.1", StringComparison.Ordinal);
        if (page.Scheme.Equals(Uri.UriSchemeFile, StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(gameRootDir)) return false;
            try
            {
                var full = Path.GetFullPath(page.LocalPath);
                var root = Path.GetFullPath(gameRootDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                return full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }
        if (page.Scheme.Equals("chrome-extension", StringComparison.OrdinalIgnoreCase))
            return !string.IsNullOrWhiteSpace(page.Host) && page.AbsolutePath.EndsWith("/index.html", StringComparison.OrdinalIgnoreCase);
        return false;
    }

    /// <summary>MV/MZ：只连接本机回环、端口与本次启动一致的调试 WebSocket，避免被其它调试端点冒充。</summary>
    public static bool IsMvMzDebuggerWebSocket(string? wsUrl, int port)
    {
        if (port < 1 || port > 65535) return false;
        if (!Uri.TryCreate(wsUrl, UriKind.Absolute, out var ws) || !ws.Scheme.Equals("ws", StringComparison.OrdinalIgnoreCase)) return false;
        return ElectronAttachDiscovery.IsLoopbackHost(ws.Host) && ws.Port == port;
    }

    /// <summary>只读观察面：进程是否已经退出；进程对象已释放/异常时按已退出处理。</summary>
    public bool HasExited
    {
        get
        {
            try { return _process.HasExited; }
            catch { return true; }
        }
    }

    /// <summary>只读观察面：供悬浮覆盖层跟随游戏主窗口；拿不到时为 0。</summary>
    public IntPtr MainWindowHandle
    {
        get
        {
            try
            {
                if (_process.HasExited) return IntPtr.Zero;
                _process.Refresh();
                return _process.MainWindowHandle;
            }
            catch { return IntPtr.Zero; }
        }
    }

    private ElectronRuntimeSession(GameEntry game, Process process, int port, CdpClient cdp, string pageUrl, bool adoptedExisting = false,
        string wsUrl = "", string targetId = "")
    {
        Game = game;
        _process = process;
        _port = port;
        _cdp = cdp;
        PageUrl = pageUrl;
        ProcessId = process.Id;
        AdoptedExisting = adoptedExisting;
        _wsUrl = wsUrl;
        _targetId = targetId;
    }

    /// <summary>
    /// 构造 Electron 的启动参数（不启动进程，供自测验证参数与环境清理）。
    /// 日区启动（RunInJapanese=true）对 Electron 采用 <c>--lang=ja-JP --accept-lang=ja-JP,ja</c>：
    /// 只影响 Chromium 的界面语言，不改变系统 ANSI 代码页，也不做 OwnLocale 进程注入。
    /// 若游戏不经 GTBox 启动（例如已在运行、手动双击），这些参数不会补上，日区界面语言不生效。
    /// 不支持日区启动的目标（例如预检判定不支持）会抛出带中文原因的 InvalidOperationException。
    /// </summary>
    public static ProcessStartInfo BuildStartInfo(GameEntry game, int port)
    {
        var isMvMz = IsMvMzEngine(game);
        // MV/MZ（NW.js 原 exe）只开放本机回环调试端口，并使用 GTBox 数据目录下的独立浏览器配置目录。
        // 实测 Chromium85 在无有效默认配置目录时会 FATAL（variations_service），必须给 --user-data-dir；
        // 该目录只影响浏览器缓存/网页设置，不动游戏 save。不默认加 --no-sandbox。Electron 参数与日区逻辑不变。
        var args = isMvMz
            ? $"--remote-debugging-port={port} --remote-debugging-address=127.0.0.1 --user-data-dir=\"{GetNwUserDataDir(game)}\""
            : $"--remote-debugging-port={port}";
        if (!isMvMz && game.RunInJapanese)
        {
            var support = OwnLocaleSupport.Evaluate(game);
            if (!support.Supported || support.Capability != OwnLocaleCapability.ElectronLanguageArgs)
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(support.Reason)
                    ? "当前目标不支持以日区启动。"
                    : support.Reason);
            args += " " + OwnLocaleSupport.ElectronLanguageArguments;
        }
        var psi = new ProcessStartInfo
        {
            FileName = game.ExePath,
            WorkingDirectory = Path.GetDirectoryName(game.ExePath)!,
            UseShellExecute = false,
            Arguments = args
        };
        // 本机环境可能继承了 ELECTRON_RUN_AS_NODE：会让 Electron 以 Node 模式启动（窗口都不出来）
        psi.EnvironmentVariables.Remove("ELECTRON_RUN_AS_NODE");
        // NW.js 同理会把 NW_JS_AS_NODE 当作纯 Node 模式，窗口与调试端口都不会出来。
        psi.EnvironmentVariables.Remove("NW_JS_AS_NODE");
        return psi;
    }

    /// <summary>启动游戏并附加。timeout 默认 90 秒（Electron 冷启动可能很慢）。</summary>
    public static async Task<ElectronRuntimeSession> StartAsync(GameEntry game, int port, TimeSpan? timeout = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(game.ExePath) || !File.Exists(game.ExePath))
            throw new FileNotFoundException("找不到游戏 exe：" + game.ExePath);

        var useLocale = game.RunInJapanese;
        var isMvMz = IsMvMzEngine(game);
        // 日区启动只附加 Chromium 语言参数（见 BuildStartInfo）；不支持时这里直接抛出中文原因。
        var psi = BuildStartInfo(game, port);
        if (isMvMz)
        {
            try { Directory.CreateDirectory(GetNwUserDataDir(game)); }
            catch (Exception ex) { throw new InvalidOperationException("无法创建 MZ/NW.js 运行配置目录：" + ex.Message + "（未启动游戏）", ex); }
        }

        Process proc;
        try { proc = Process.Start(psi) ?? throw new InvalidOperationException("启动游戏失败"); }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            throw new InvalidOperationException("启动游戏失败：" + ex.Message, ex);
        }

        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(90));
        string? wsUrl = null;
        string? pageUrl = null;
        string? targetId = null;
        CdpClient cdp;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            while (DateTime.UtcNow < deadline)
            {
                ct.ThrowIfCancellationRequested();
                if (proc.HasExited)
                {
                    if (isMvMz)
                        throw new InvalidOperationException("游戏启动后退出了（exit=" + proc.ExitCode + "）；若该版本 NW.js 不支持 --remote-debugging-port，请改用「嵌入模式」或「仅打开游戏」");
                    throw new InvalidOperationException(useLocale
                        ? "游戏启动后退出了（exit=" + proc.ExitCode + "；日区启动：Electron 仅附加日语界面语言参数）"
                        : "游戏启动后退出了（exit=" + proc.ExitCode + "）");
                }
                try
                {
                    var json = await http.GetStringAsync($"http://127.0.0.1:{port}/json/list", ct);
                    if (JsonNode.Parse(json) is JsonArray arr)
                    {
                        foreach (var t in arr)
                        {
                            if (t?["type"]?.GetValue<string>() != "page") continue;
                            var url = t["url"]?.GetValue<string>() ?? "";
                            if (url.StartsWith("devtools://", StringComparison.OrdinalIgnoreCase)) continue;
                            var ws = t["webSocketDebuggerUrl"]?.GetValue<string>();
                            if (isMvMz)
                            {
                                // MV/MZ 实验路径：只接受本机回环 http://127.0.0.1、游戏 RootDir 内 file:// 或 chrome-extension://…/index.html 的 page。
                                if (!IsMvMzAttachPageTarget(url, game.RootDir)) continue;
                                if (!IsMvMzDebuggerWebSocket(ws, port)) continue;
                                wsUrl = ws;
                                pageUrl = url;
                                targetId = t["id"]?.GetValue<string>() ?? "";
                                break;
                            }
                            wsUrl = ws;
                            pageUrl = url;
                            targetId = t["id"]?.GetValue<string>() ?? "";
                            if (wsUrl is not null) break;
                        }
                    }
                }
                catch (HttpRequestException) { }
                catch (TaskCanceledException) { }
                catch (System.Text.Json.JsonException) { }
                if (wsUrl is not null) break;
                await Task.Delay(600, ct);
            }

            if (wsUrl is null)
                throw new TimeoutException(isMvMz
                    ? $"等不到 MV/MZ 原窗口的可附加页面（端口 {port}；仅接受本机 127.0.0.1 的 http 页面、游戏目录内的 file 页面或 chrome-extension://…/index.html，devtools/about/后台页与扩展 service worker 会被跳过）。可能该版本 NW.js 不支持 --remote-debugging-port/--remote-debugging-address，或游戏已退出；请改用「嵌入模式」或「仅打开游戏」。"
                    : useLocale
                    ? "等不到游戏的调试端口（可能游戏未启动、不支持 --remote-debugging-port 或被安全软件拦截；日区启动仅附加了日语界面语言参数）"
                    : "等不到游戏的调试端口（可能游戏不支持 --remote-debugging-port，或被安全软件拦截）");

            // 连不上或握手失败时游戏进程已经起来了，不杀掉就会变成没人管的孤儿
            cdp = await CdpClient.ConnectAsync(new Uri(wsUrl), ct);
            await cdp.SendAsync("Runtime.enable");
            try { await cdp.SendAsync("Page.enable"); } catch { }
        }
        catch
        {
            // 超时、取消、游戏早退、CDP 连接失败统一走这里：结束本次启动的进程（Kill(true) 连进程树一起清）。
            try { if (!proc.HasExited) { proc.Kill(true); proc.WaitForExit(3000); } } catch { }
            try { proc.Dispose(); } catch { }
            throw;
        }
        return new ElectronRuntimeSession(game, proc, port, cdp, pageUrl ?? "", false, wsUrl ?? "", targetId ?? "");
    }

    public Task InjectAsync(RuntimeDictionary dict)
        => EvaluateRawAsync(RuntimeInjection.BuildScript(dict, enginePatch: IsMvMzEngine(Game)));

    /// <summary>
    /// MZ 原窗口实验路径的作弊面板注入：必须等页面/游戏类就绪后，按 MvMzInjector 既有做法
    /// 把 MvMzCheats.BuildInlineScript() 分块写入并 eval（整段 16KB 直发会让 Chromium85 WebSocket Aborted；
    /// 且 NewDocument 预加载时 Game_* 类尚未定义，被动 hook 安装会静默失败）。失败不影响翻译。
    /// 仅单机离线自有游戏；不写 plugins.js/游戏文件，面板内作弊项默认关闭由用户 F8 后自行切换。
    /// </summary>
    public async Task<(bool ok, string message)> InjectCheatAsync(int readyTimeoutMs = 12000, CancellationToken ct = default)
    {
        if (!IsMvMzEngine(Game)) return (false, "仅 MV/MZ 原窗口实验路径支持运行时作弊面板");
        var deadline = DateTime.UtcNow + TimeSpan.FromMilliseconds(Math.Max(1000, readyTimeoutMs));
        var ready = false;
        while (DateTime.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var probe = await EvaluateStringAsync(
                    "(typeof Game_Battler==='function'&&typeof Game_Player==='function'&&typeof SceneManager!=='undefined'&&!!SceneManager._scene)?'1':'0'", 3000);
                if (probe == "1") { ready = true; break; }
            }
            catch { }
            await Task.Delay(400, ct);
        }
        if (!ready) return (false, "等待游戏页面/Game_* 类就绪超时，未注入作弊面板（翻译不受影响）");
        try
        {
            var cheatSrc = GTBox.Core.Engines.MvMzCheats.BuildInlineScript();
            await EvaluateStringAsync("window.__gtboxCheatSrc = ''; ''", 8000);
            const int chunkSize = 3000;
            var sentChars = 0;
            for (int i = 0; i < cheatSrc.Length; i += chunkSize)
            {
                var piece = cheatSrc.Substring(i, Math.Min(chunkSize, cheatSrc.Length - i));
                var literal = System.Text.Json.JsonSerializer.Serialize(piece);
                await EvaluateStringAsync("window.__gtboxCheatSrc += " + literal + "; ''", 8000);
                sentChars += piece.Length;
            }
            var applied = await EvaluateStringAsync(
                "try { eval(window.__gtboxCheatSrc); window.__gtboxCheatSrc = null; 'ok' } catch (e) { window.__gtboxCheatSrc = null; 'ERR: ' + e.message }", 20000);
            var installed = await EvaluateStringAsync("window.__gtboxCheatInstalled === true ? '1' : '0'", 4000);
            var ok = applied == "ok" && installed == "1";
            return (ok, ok
                ? $"作弊面板已注入（{sentChars} 字符）；F8 打开/关闭"
                : $"作弊面板注入结果：{applied ?? "<空>"}；installed={installed ?? "<空>"}");
        }
        catch (Exception ex)
        {
            return (false, "作弊面板注入失败（翻译不受影响）：" + ex.Message);
        }
    }

    /// <summary>
    /// 显式附加已运行 Electron：只连接本机 127.0.0.1:{port} 的调试端口；校验 /json/list 页面与 ws 都属本地/游戏目录。
    /// 任何失败只释放 CDP/Process 句柄并抛中文原因，绝不 Kill 既有进程。
    /// </summary>
    public static async Task<ElectronRuntimeSession> ConnectExistingAsync(GameEntry game, Process existingProcess, int port,
        TimeSpan? timeout = null, CancellationToken ct = default, string? expectedPageUrl = null, string? expectedTargetId = null)
    {
        if (existingProcess is null) throw new ArgumentNullException(nameof(existingProcess));
        if (port < 1 || port > 65535)
        {
            try { existingProcess.Dispose(); } catch { }
            throw new InvalidOperationException($"调试端口无效：{port}（必须为 1..65535），未连接也未结束现有进程。");
        }
        try
        {
            existingProcess.Refresh();
            if (existingProcess.HasExited) throw new InvalidOperationException("目标 Electron 进程已退出，无法附加。");
        }
        catch (InvalidOperationException ex)
        {
            try { existingProcess.Dispose(); } catch { }
            if (ex.Message.Contains("已退出")) throw;
            throw new InvalidOperationException("无法访问目标 Electron 进程：" + ex.Message + "（未结束任何进程）", ex);
        }

        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(8));
        string? wsUrl = null;
        string? pageUrl = null;
        string? targetId = null;
        CdpClient? cdp = null;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            while (DateTime.UtcNow < deadline)
            {
                ct.ThrowIfCancellationRequested();
                var exited = false;
                try { existingProcess.Refresh(); exited = existingProcess.HasExited; } catch { exited = true; }
                if (exited) throw new InvalidOperationException("目标 Electron 进程已退出，无法附加。");
                try
                {
                    var json = await http.GetStringAsync($"http://127.0.0.1:{port}/json/list", ct);
                    if (JsonNode.Parse(json) is JsonArray arr)
                    {
                        foreach (var t in arr)
                        {
                            if (t?["type"]?.GetValue<string>() != "page") continue;
                            var tid = t["id"]?.GetValue<string>() ?? "";
                            var url = t["url"]?.GetValue<string>() ?? "";
                            var ws = t["webSocketDebuggerUrl"]?.GetValue<string>() ?? "";
                            if (string.IsNullOrWhiteSpace(ws)) continue;
                            // 确认后固定页面：指定了 targetId/URL 时只接受匹配页，找不到即失败，绝不回退到其它页面。
                            if (!string.IsNullOrWhiteSpace(expectedTargetId) && !string.Equals(tid, expectedTargetId, StringComparison.OrdinalIgnoreCase)) continue;
                            if (!string.IsNullOrWhiteSpace(expectedPageUrl) && !string.Equals(url, expectedPageUrl, StringComparison.Ordinal)) continue;
                            if (!ElectronAttachDiscovery.IsValidAttachTarget(game.RootDir ?? "", port, url, ws, out _)) continue;
                            wsUrl = ws;
                            pageUrl = url;
                            targetId = tid;
                            break;
                        }
                    }
                }
                catch (HttpRequestException) { }
                catch (TaskCanceledException) { }
                catch (System.Text.Json.JsonException) { }
                if (wsUrl is not null) break;
                await Task.Delay(400, ct);
            }
            if (wsUrl is null)
                throw new TimeoutException(string.IsNullOrWhiteSpace(expectedPageUrl) && string.IsNullOrWhiteSpace(expectedTargetId)
                    ? $"等不到端口 {port} 的可附加 Electron 页面（请确认进程以 --remote-debugging-port={port} 启动且页面属于该游戏；不会结束现有进程）。"
                    : $"确认时固定的页面已不在端口 {port} 的调试列表（可能页面已关闭/跳转；不会改连其它页面，也不会结束现有进程）。");

            cdp = await CdpClient.ConnectAsync(new Uri(wsUrl), ct);
            await cdp.SendAsync("Runtime.enable");
            try { await cdp.SendAsync("Page.enable"); } catch { }
            return new ElectronRuntimeSession(game, existingProcess, port, cdp, pageUrl ?? "", adoptedExisting: true, wsUrl ?? "", targetId ?? "");
        }
        catch (OperationCanceledException)
        {
            if (cdp is not null) { try { await cdp.DisposeAsync(); } catch { } }
            try { existingProcess.Dispose(); } catch { }
            throw;
        }
        catch (Exception ex)
        {
            if (cdp is not null) { try { await cdp.DisposeAsync(); } catch { } }
            try { existingProcess.Dispose(); } catch { }
            // 显式附加失败绝不结束既有进程；只返回可读原因。
            throw new InvalidOperationException("显式附加已运行 Electron 失败：" + ex.Message + "（原游戏进程保持运行，未结束）", ex);
        }
    }

    public Task<string?> StatsAsync() => EvaluateStringAsync(
        "window.__gtboxStats ? window.__gtboxStats() : ''");

    // ───────────── T3（Round114）：MV/MZ 原窗口 CDP 断线检测 + 自动重连 ─────────────
    // 现象（Round113 真机）：NW.js 0.48.4 的 DevTools 服务在附加约 28–45 秒后会异常关闭 WebSocket（无关闭握手），
    // 原 CdpClient 随即进入 Aborted，之后所有经 CDP 的操作（悬浮层修改器/状态回读/统计/翻译开关）失败。
    // 处理：识别传输层失败 → 重新从 http://127.0.0.1:{port}/json/list 发现目标页（沿用启动/显式附加时的安全校验）→
    // 新建 CdpClient → 重试一次原操作。页内已注入的脚本（作弊面板/翻译 hooks）通常仍在；不写游戏文件、不重启游戏。
    private static bool IsTransportFailure(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is System.Net.WebSockets.WebSocketException || e is ObjectDisposedException || e is IOException) return true;
            if (e is InvalidOperationException && (e.Message.Contains("WebSocket", StringComparison.Ordinal) || e.Message.Contains("CDP 连接已断开", StringComparison.Ordinal))) return true;
        }
        return false;
    }

    /// <summary>重连本机回环调试端口上的目标页。返回是否已恢复 Open 连接。</summary>
    private async Task<bool> TryReconnectAsync()
    {
        await _reconnectLock.WaitAsync();
        try
        {
            if (_disposed || HasExited) return false;
            if (_cdp.IsOpen) return true;
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            string? wsUrl = null;
            string? pageUrl = null;
            string? tidFound = null;
            var isMvMz = IsMvMzEngine(Game);
            for (var attempt = 0; attempt < 10 && wsUrl is null; attempt++)
            {
                if (_disposed || HasExited) return false;
                try
                {
                    var json = await http.GetStringAsync($"http://127.0.0.1:{_port}/json/list");
                    if (JsonNode.Parse(json) is JsonArray arr)
                    {
                        string? fallbackWs = null, fallbackUrl = null, fallbackTid = null;
                        foreach (var t in arr)
                        {
                            if (t?["type"]?.GetValue<string>() != "page") continue;
                            var tid = t["id"]?.GetValue<string>() ?? "";
                            var url = t["url"]?.GetValue<string>() ?? "";
                            var ws = t["webSocketDebuggerUrl"]?.GetValue<string>() ?? "";
                            if (string.IsNullOrWhiteSpace(ws)) continue;
                            if (isMvMz)
                            {
                                if (!IsMvMzAttachPageTarget(url, Game.RootDir)) continue;
                                if (!IsMvMzDebuggerWebSocket(ws, _port)) continue;
                            }
                            else if (!ElectronAttachDiscovery.IsValidAttachTarget(Game.RootDir ?? "", _port, url, ws, out _)) continue;
                            // 优先原 target；Electron 显式附加只接受原 target/原页面，避免改连其它页面。
                            if (!string.IsNullOrEmpty(_targetId) && string.Equals(tid, _targetId, StringComparison.OrdinalIgnoreCase))
                            {
                                wsUrl = ws; pageUrl = url; tidFound = tid; break;
                            }
                            if (!isMvMz && !string.IsNullOrEmpty(PageUrl) && string.Equals(url, PageUrl, StringComparison.Ordinal))
                            {
                                wsUrl = ws; pageUrl = url; tidFound = tid; break;
                            }
                            if (fallbackWs is null) { fallbackWs = ws; fallbackUrl = url; fallbackTid = tid; }
                        }
                        if (wsUrl is null && fallbackWs is not null && (isMvMz || string.IsNullOrEmpty(_targetId)))
                        {
                            wsUrl = fallbackWs; pageUrl = fallbackUrl; tidFound = fallbackTid;
                        }
                    }
                }
                catch (HttpRequestException) { }
                catch (TaskCanceledException) { }
                catch (System.Text.Json.JsonException) { }
                if (wsUrl is null) await Task.Delay(400);
            }
            if (wsUrl is null) return false;
            var fresh = await CdpClient.ConnectAsync(new Uri(wsUrl));
            await fresh.SendAsync("Runtime.enable");
            try { await fresh.SendAsync("Page.enable"); } catch { }
            var old = _cdp;
            _cdp = fresh;
            _wsUrl = wsUrl;
            _targetId = tidFound ?? _targetId;
            if (!string.IsNullOrEmpty(pageUrl)) PageUrl = pageUrl;
            _reconnectCount++;
            try { await old.DisposeAsync(); } catch { }
            return true;
        }
        catch (Exception ex)
        {
            try { Log.Warn($"CDP 自动重连失败（端口 {_port}）：{ex.Message}"); } catch { }
            return false;
        }
        finally { _reconnectLock.Release(); }
    }

    private async Task<T> WithReconnectAsync<T>(Func<CdpClient, Task<T>> op)
    {
        try { return await op(_cdp); }
        catch (Exception ex) when (IsTransportFailure(ex))
        {
            try { Log.Warn($"CDP 连接已断开（{ex.Message}），尝试重连本机调试端口 {_port}…"); } catch { }
            if (!await TryReconnectAsync()) throw;
            try { Log.Info($"CDP 已自动重连（第 {_reconnectCount} 次）：{PageUrl}（端口 {_port}）"); } catch { }
            return await op(_cdp);
        }
    }

    /// <summary>在已附加页面执行 JS 并返回原始结果节点；传输断开时自动重连并重试一次。</summary>
    public Task<JsonNode?> EvaluateRawAsync(string expression, int timeoutMs = 20000)
        => WithReconnectAsync(c => c.EvaluateRawAsync(expression, timeoutMs));

    /// <summary>T3（2026-12-30）：在已附加页面执行任意 JS（Runtime.evaluate，returnByValue）；传输断开时自动重连并重试一次。供悬浮层“修改”页快速修改器/状态回读使用。</summary>
    public Task<string?> EvaluateStringAsync(string expression, int timeoutMs = 20000)
        => WithReconnectAsync(c => c.EvaluateStringAsync(expression, timeoutMs));

    public Task ToggleAsync(bool enabled)
        => EvaluateRawAsync($"window.__gtboxSetEnabled && window.__gtboxSetEnabled({(enabled ? "true" : "false")})");

    public Task ScreenshotAsync(string path) => WithReconnectAsync(async c => { await c.ScreenshotAsync(path); return true; });

    /// <summary>结束游戏进程（killGame=false 时只断开 CDP）。</summary>
    public async Task StopAsync(bool killGame)
    {
        if (ShouldKillOnStop(AdoptedExisting, killGame))
        {
            try { if (!_process.HasExited) { _process.Kill(true); _process.WaitForExit(5000); } } catch { }
        }
        await _cdp.DisposeAsync();
        if (AdoptedExisting || killGame) _process.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        try { await _cdp.DisposeAsync(); } catch { }
        if (!AdoptedExisting)
        {
            try { if (!_process.HasExited) { _process.Kill(true); } } catch { }
        }
        _process.Dispose();
    }

    /// <summary>随便挑一个空闲端口（先绑定再释放，唯一性靠调用方尽快用）。</summary>
    public static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }
}
