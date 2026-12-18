using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using GTBox.Core.Launching;
using GTBox.Core.Models;

namespace GTBox.Core.Runtime;

/// <summary>
/// Electron 游戏的运行时会话：带 --remote-debugging-port 启动 → 找到页面 target → CDP 附加 → 注入词典。
/// 只支持"由 GTBox 启动"的实例；游戏已经在跑时无法附加（没有调试端口）。
/// </summary>
public sealed class ElectronRuntimeSession : IAsyncDisposable
{
    private readonly Process _process;
    private readonly CdpClient _cdp;
    private readonly int _port;
    private bool _disposed;

    public GameEntry Game { get; }
    public int Port => _port;
    public CdpClient Cdp => _cdp;
    public string? PageUrl { get; private set; }
    public int ProcessId { get; }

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

    private ElectronRuntimeSession(GameEntry game, Process process, int port, CdpClient cdp, string pageUrl)
    {
        Game = game;
        _process = process;
        _port = port;
        _cdp = cdp;
        PageUrl = pageUrl;
        ProcessId = process.Id;
    }

    /// <summary>启动游戏并附加。timeout 默认 90 秒（Electron 冷启动可能很慢）。</summary>
    public static async Task<ElectronRuntimeSession> StartAsync(GameEntry game, int port, TimeSpan? timeout = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(game.ExePath) || !File.Exists(game.ExePath))
            throw new FileNotFoundException("找不到游戏 exe：" + game.ExePath);

        var useLocale = game.RunInJapanese;
        ProcessStartInfo psi;
        if (useLocale)
        {
            // 日语区：用 Locale Emulator 启动；Process.Start 得到的是 LEProc（等待游戏退出），
            // 这里把它作为监视进程：HasExited 近似等于目标退出，Kill(true) 会连同目标进程树一起结束。
            string configuredPath;
            try { configuredPath = SettingsStore.Load().LocaleEmulatorPath ?? ""; }
            catch { configuredPath = ""; }
            psi = LocaleEmulator.BuildStartInfo(game, configuredPath, $"--remote-debugging-port={port}", out var leError)
                  ?? throw new InvalidOperationException(leError);
            // 兜底再清一次：本机会话继承的 ELECTRON_RUN_AS_NODE 会让 Electron 以 Node 模式启动（窗口都不出来）。
            psi.Environment.Remove("ELECTRON_RUN_AS_NODE");
        }
        else
        {
            psi = new ProcessStartInfo
            {
                FileName = game.ExePath,
                WorkingDirectory = Path.GetDirectoryName(game.ExePath)!,
                UseShellExecute = false,
                Arguments = $"--remote-debugging-port={port}"
            };
            // 本机环境可能继承了 ELECTRON_RUN_AS_NODE：会让 Electron 以 Node 模式启动（窗口都不出来）
            psi.EnvironmentVariables.Remove("ELECTRON_RUN_AS_NODE");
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
        CdpClient cdp;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            while (DateTime.UtcNow < deadline)
            {
                ct.ThrowIfCancellationRequested();
                if (proc.HasExited)
                {
                    throw new InvalidOperationException(useLocale
                        ? "Locale Emulator 启动器退出了（exit=" + proc.ExitCode + "）：游戏可能未启动或已退出，请检查 LEConfig.xml 中的日语区配置"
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
                            wsUrl = t["webSocketDebuggerUrl"]?.GetValue<string>();
                            pageUrl = url;
                            if (wsUrl is not null) break;
                        }
                    }
                }
                catch (HttpRequestException) { }
                catch (TaskCanceledException) { }
                if (wsUrl is not null) break;
                await Task.Delay(600, ct);
            }

            if (wsUrl is null)
                throw new TimeoutException(useLocale
                    ? "等不到游戏的调试端口（可能 Locale Emulator 未能启动游戏，或游戏不支持 --remote-debugging-port / 被安全软件拦截）"
                    : "等不到游戏的调试端口（可能游戏不支持 --remote-debugging-port，或被安全软件拦截）");

            // 连不上或握手失败时游戏进程已经起来了，不杀掉就会变成没人管的孤儿
            cdp = await CdpClient.ConnectAsync(new Uri(wsUrl), ct);
            await cdp.SendAsync("Runtime.enable");
            try { await cdp.SendAsync("Page.enable"); } catch { }
        }
        catch
        {
            // 超时、取消、启动器早退、CDP 连接失败统一走这里：结束本次启动的进程（LEProc 用 Kill(true) 连目标进程树一起清）。
            try { if (!proc.HasExited) { proc.Kill(true); proc.WaitForExit(3000); } } catch { }
            try { proc.Dispose(); } catch { }
            throw;
        }
        return new ElectronRuntimeSession(game, proc, port, cdp, pageUrl ?? "");
    }

    public Task InjectAsync(RuntimeDictionary dict) => _cdp.EvaluateRawAsync(RuntimeInjection.BuildScript(dict));

    public Task<string?> StatsAsync() => _cdp.EvaluateStringAsync(
        "window.__gtboxStats ? window.__gtboxStats() : ''");

    public async Task ToggleAsync(bool enabled)
        => await _cdp.EvaluateRawAsync($"window.__gtboxSetEnabled && window.__gtboxSetEnabled({(enabled ? "true" : "false")})");

    public Task ScreenshotAsync(string path) => _cdp.ScreenshotAsync(path);

    /// <summary>结束游戏进程（killGame=false 时只断开 CDP）。</summary>
    public async Task StopAsync(bool killGame)
    {
        if (killGame)
        {
            try { if (!_process.HasExited) { _process.Kill(true); _process.WaitForExit(5000); } } catch { }
        }
        await _cdp.DisposeAsync();
        if (!killGame) return;
        _process.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        try { await _cdp.DisposeAsync(); } catch { }
        try { if (!_process.HasExited) { _process.Kill(true); } } catch { }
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
