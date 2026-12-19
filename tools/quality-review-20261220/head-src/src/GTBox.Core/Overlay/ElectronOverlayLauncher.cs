using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using GTBox.Core.Models;

namespace GTBox.Core.Overlay;

/// <summary>一次"字幕模式"会话：游戏进程 + CDP 连接 + 注入状态。</summary>
public sealed class OverlaySession : IAsyncDisposable
{
    public Process Process { get; internal set; } = null!;
    public int DebugPort { get; internal set; }
    public OverlayStats Stats { get; internal set; } = new();
    public string? Error { get; internal set; }
    /// <summary>游戏进程退出时完成。</summary>
    public Task Completion { get; internal set; } = Task.CompletedTask;

    internal CdpClient? Client;

    public async ValueTask DisposeAsync()
    {
        try { if (Client is not null) await Client.DisposeAsync(); } catch { }
        try { if (Process is { HasExited: false }) Process.Kill(entireProcessTree: true); } catch { }
    }
}

public sealed class OverlayStats
{
    public bool Installed { get; set; }
    public int Hits { get; set; }
    public int Looked { get; set; }
    public int Nodes { get; set; }
    public int Misses { get; set; }
    public string Raw { get; set; } = "";

    public override string ToString()
        => Installed ? $"命中 {Hits} 处 / 看过 {Looked} 个文本节点 / 元素 {Nodes} 个" : "没有装上（页面里没有可替换的文本）";
}

/// <summary>
/// Electron「外挂字幕」：用 <c>--remote-debugging-port</c> 启动游戏，
/// 通过 CDP 注入 <see cref="OverlayScript"/>，替换 DOM 文本。
/// 全程不改游戏文件；关掉游戏即恢复原文。
/// </summary>
public static class ElectronOverlayLauncher
{
    /// <summary>挑一个空闲本地端口。</summary>
    public static int PickFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    public static ProcessStartInfo BuildStartInfo(GameEntry game, int port)
    {
        var exe = game.ExePath;
        var psi = new ProcessStartInfo(exe)
        {
            WorkingDirectory = Path.GetDirectoryName(exe) ?? game.RootDir,
            UseShellExecute = false,
            RedirectStandardOutput = false,
            RedirectStandardError = false,
            Arguments = $"--remote-debugging-port={port}"
        };
        // DSH 等环境会注入 ELECTRON_RUN_AS_NODE，会让 Electron 以 Node 模式跑（游戏直接退出）
        var toRemove = new List<string>();
        foreach (string key in psi.EnvironmentVariables.Keys)
            if (string.Equals(key, "ELECTRON_RUN_AS_NODE", StringComparison.OrdinalIgnoreCase))
                toRemove.Add(key);
        foreach (var key in toRemove) psi.EnvironmentVariables.Remove(key);
        return psi;
    }

    /// <summary>启动游戏并注入字幕脚本；返回的会话在游戏退出前保持连接。</summary>
    public static async Task<OverlaySession> StartAsync(
        GameEntry game, OverlayPackage package, Action<string>? log = null,
        int readyTimeoutSeconds = 30, CancellationToken ct = default)
    {
        var session = new OverlaySession();
        if (string.IsNullOrWhiteSpace(game.ExePath) || !File.Exists(game.ExePath))
        {
            session.Error = "找不到游戏 exe";
            return session;
        }

        var port = PickFreePort();
        session.DebugPort = port;
        log?.Invoke($"启动游戏（调试端口 {port}）…");
        var process = Process.Start(BuildStartInfo(game, port));
        if (process is null)
        {
            session.Error = "启动游戏失败";
            return session;
        }
        session.Process = process;
        session.Completion = Task.Run(async () =>
        {
            try { await process.WaitForExitAsync(CancellationToken.None); } catch { }
            try { if (session.Client is not null) await session.Client.DisposeAsync(); } catch { }
        });

        // 等 CDP 起来
        var wsUrl = await WaitForPageTargetAsync(port, readyTimeoutSeconds, ct);
        if (wsUrl is null)
        {
            session.Error = "游戏没有开放调试端口（可能被 fuse 禁用了 NodeCliInspect，或启动参数被忽略）";
            return session;
        }
        log?.Invoke("CDP 已连接：" + wsUrl);

        var client = new CdpClient();
        try
        {
            await client.ConnectAsync(wsUrl, ct);
        }
        catch (Exception ex)
        {
            session.Error = "连接调试端口失败：" + ex.Message;
            return session;
        }
        session.Client = client;

        // 1) 先让它对"之后加载的每个文档"都注入；2) 再刷新一次，确保从第一帧就生效
        var script = OverlayScript.Build(package.Entries);
        await client.SendAsync("Page.enable", "{}", ct);
        var added = await client.SendAsync("Page.addScriptToEvaluateOnNewDocument",
            JsonSerializer.Serialize(new { source = script }), ct);
        if (added is null)
        {
            session.Error = "注入脚本失败（CDP 拒绝）";
            return session;
        }
        log?.Invoke($"已注入字幕脚本（词典 {package.Entries.Count} 条），刷新页面应用…");
        await client.SendAsync("Page.reload", "{}", ct);
        await Task.Delay(2500, ct);

        var statsJson = await client.EvaluateAsync(OverlayScript.StatsExpression, ct);
        session.Stats = ParseStats(statsJson);
        log?.Invoke("字幕状态：" + session.Stats);
        return session;
    }

    /// <summary>路线 B：用 i18n 语言包启动（脚本换成 index.json/表钩子，让游戏自己渲染译文）。</summary>
    public static async Task<OverlaySession> StartI18nAsync(
        GameEntry game, ElectronI18nPack pack, Action<string>? log = null,
        int readyTimeoutSeconds = 30, CancellationToken ct = default)
    {
        var session = new OverlaySession();
        if (string.IsNullOrWhiteSpace(game.ExePath) || !File.Exists(game.ExePath))
        {
            session.Error = "找不到游戏 exe";
            return session;
        }

        var port = PickFreePort();
        session.DebugPort = port;
        log?.Invoke($"启动游戏（调试端口 {port}，i18n 表 {pack.TableId}，units {pack.Units.Count}）…");
        var process = Process.Start(BuildStartInfo(game, port));
        if (process is null) { session.Error = "启动游戏失败"; return session; }
        session.Process = process;
        session.Completion = Task.Run(async () =>
        {
            try { await process.WaitForExitAsync(CancellationToken.None); } catch { }
            try { if (session.Client is not null) await session.Client.DisposeAsync(); } catch { }
        });

        var wsUrl = await WaitForPageTargetAsync(port, readyTimeoutSeconds, ct);
        if (wsUrl is null) { session.Error = "游戏没有开放调试端口"; return session; }

        var client = new CdpClient();
        try { await client.ConnectAsync(wsUrl, ct); }
        catch (Exception ex) { session.Error = "连接调试端口失败：" + ex.Message; return session; }
        session.Client = client;

        var script = OverlayScript.BuildI18nHook(pack);
        await client.SendAsync("Page.enable", "{}", ct);
        var added = await client.SendAsync("Page.addScriptToEvaluateOnNewDocument",
            JsonSerializer.Serialize(new { source = script }), ct);
        if (added is null) { session.Error = "注入 i18n 钩子失败"; return session; }
        log?.Invoke("已注入 i18n 钩子，刷新页面应用…");
        await client.SendAsync("Page.reload", "{}", ct);
        await Task.Delay(3500, ct);

        var raw = await client.EvaluateAsync(OverlayScript.I18nStatsExpression, ct);
        session.Stats = ParseI18nStats(raw);
        log?.Invoke("i18n 状态：" + session.Stats);
        return session;
    }

    private static OverlayStats ParseI18nStats(string? json)
    {
        var stats = new OverlayStats { Raw = json ?? "" };
        if (string.IsNullOrWhiteSpace(json) || !json.TrimStart().StartsWith("{")) return stats;
        try
        {
            using var doc = JsonDocument.Parse(json.Trim());
            var root = doc.RootElement;
            if (root.TryGetProperty("installed", out var ins))
                stats.Installed = ins.ValueKind == JsonValueKind.Number ? ins.GetInt32() == 1 : ins.GetBoolean();
            if (root.TryGetProperty("units", out var u)) stats.Looked = u.GetInt32();
            if (root.TryGetProperty("hits", out var h)) stats.Hits = h.GetInt32();
            if (root.TryGetProperty("served", out var s)) stats.Misses = s.GetInt32();
        }
        catch { }
        return stats;
    }

    /// <summary>按可见文字点一个按钮（用于自动化验证：关掉遮挡的弹窗）。</summary>
    public static async Task<bool> ClickByTextAsync(OverlaySession session, string text, CancellationToken ct = default)
    {
        if (session.Client is null) return false;
        var quoted = System.Text.Json.JsonSerializer.Serialize(text);
        var expr = "(function(){const t=" + quoted + ";" +
                   "const els=[...document.querySelectorAll('button,[role=button],a,div')];" +
                   "const el=els.find(e=>((e.innerText||'').trim()===t));" +
                   "if(!el) return 0; el.click(); return 1;})()";
        var raw = await session.Client.EvaluateAsync(expr, ct);
        return raw is not null && raw.Trim() == "1";
    }

    /// <summary>重新读 i18n 状态。</summary>
    public static async Task<OverlayStats?> ReadI18nStatsAsync(OverlaySession session, CancellationToken ct = default)
    {
        if (session.Client is null) return null;
        var raw = await session.Client.EvaluateAsync(OverlayScript.I18nStatsExpression, ct);
        return ParseI18nStats(raw);
    }

    /// <summary>重新读一次注入状态（游戏渲染变了之后调用）。</summary>
    public static async Task<OverlayStats?> ReadStatsAsync(OverlaySession session, CancellationToken ct = default)
    {
        if (session.Client is null) return null;
        var raw = await session.Client.EvaluateAsync(OverlayScript.StatsExpression, ct);
        return ParseStats(raw);
    }

    /// <summary>读页面当前文字（验证外挂有没有真的落到界面上）。</summary>
    public static async Task<string> ReadPageTextAsync(OverlaySession session, int max = 400, CancellationToken ct = default)
    {
        if (session.Client is null) return "";
        var raw = await session.Client.EvaluateAsync(
            $"document.body ? document.body.innerText.slice(0,{max}) : ''", ct);
        return raw ?? "";
    }

    /// <summary>截图保存到本地（验证用）。</summary>
    public static async Task<bool> CaptureScreenshotAsync(OverlaySession session, string path, CancellationToken ct = default)
    {
        if (session.Client is null) return false;
        var raw = await session.Client.SendAsync("Page.captureScreenshot", "{\"format\":\"png\"}", ct);
        if (raw is null) return false;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(raw);
            if (!doc.RootElement.TryGetProperty("data", out var data)) return false;
            var bytes = Convert.FromBase64String(data.GetString() ?? "");
            var dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            await File.WriteAllBytesAsync(path, bytes, ct);
            return true;
        }
        catch { return false; }
    }

    private static OverlayStats ParseStats(string? json)
    {
        var stats = new OverlayStats { Raw = json ?? "" };
        if (string.IsNullOrWhiteSpace(json)) return stats;
        try
        {
            var text = json.Trim();
            if (text.StartsWith("{") && text.EndsWith("}") && text.Contains("installed"))
            {
                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.TryGetProperty("installed", out var ins))
                    stats.Installed = ins.ValueKind == JsonValueKind.Number ? ins.GetInt32() == 1 : ins.GetBoolean();
                if (doc.RootElement.TryGetProperty("hits", out var h)) stats.Hits = h.GetInt32();
                if (doc.RootElement.TryGetProperty("looked", out var l)) stats.Looked = l.GetInt32();
                if (doc.RootElement.TryGetProperty("nodes", out var n)) stats.Nodes = n.GetInt32();
                if (doc.RootElement.TryGetProperty("misses", out var m)) stats.Misses = m.GetInt32();
            }
        }
        catch { }
        return stats;
    }

    private static async Task<string?> WaitForPageTargetAsync(int port, int timeoutSeconds, CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var url = $"http://127.0.0.1:{port}/json/list";
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        while (DateTime.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var body = await http.GetStringAsync(url, ct);
                using var doc = JsonDocument.Parse(body);
                foreach (var item in doc.RootElement.EnumerateArray())
                {
                    if (item.TryGetProperty("type", out var type) && type.GetString() == "page" &&
                        item.TryGetProperty("webSocketDebuggerUrl", out var ws) && ws.GetString() is { Length: > 0 } wsUrl)
                        return wsUrl;
                }
            }
            catch { }
            await Task.Delay(700, ct);
        }
        return null;
    }
}

/// <summary>极简 CDP 客户端（够用就好：发命令、读结果、保持连接）。</summary>
internal sealed class CdpClient : IAsyncDisposable
{
    private readonly ClientWebSocket _ws = new();
    private int _nextId;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public async Task ConnectAsync(string url, CancellationToken ct)
    {
        _ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        await _ws.ConnectAsync(new Uri(url), ct);
    }

    public async Task<string?> SendAsync(string method, string paramsJson, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var id = ++_nextId;
            var payload = $"{{\"id\":{id},\"method\":\"{method}\",\"params\":{paramsJson}}}";
            await SendRawAsync(payload, ct);

            // 读到自己的响应为止（中间的事件丢掉）
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (DateTime.UtcNow < deadline)
            {
                var msg = await ReceiveAsync(ct);
                if (msg is null) return null;
                using var doc = JsonDocument.Parse(msg);
                if (!doc.RootElement.TryGetProperty("id", out var rid) || rid.GetInt32() != id) continue;
                // CDP 报错时返回 null，让调用方走"失败"分支（以前返回错误 JSON 会被当成成功）
                if (doc.RootElement.TryGetProperty("error", out var err)) { _ = err; return null; }
                return doc.RootElement.TryGetProperty("result", out var res) ? res.GetRawText() : "{}";
            }
            return null;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<string?> EvaluateAsync(string expression, CancellationToken ct)
    {
        var paramsJson = JsonSerializer.Serialize(new
        {
            expression,
            returnByValue = true,
            awaitPromise = true
        });
        var raw = await SendAsync("Runtime.evaluate", paramsJson, ct);
        if (raw is null) return null;
        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.TryGetProperty("result", out var result) &&
                result.TryGetProperty("value", out var value))
                return value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();
        }
        catch { }
        return null;
    }

    private async Task SendRawAsync(string text, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        await _ws.SendAsync(bytes, WebSocketMessageType.Text, true, ct);
    }

    private async Task<string?> ReceiveAsync(CancellationToken ct)
    {
        var buffer = new byte[64 * 1024];
        using var ms = new MemoryStream();
        while (true)
        {
            var result = await _ws.ReceiveAsync(buffer, ct);
            if (result.MessageType == WebSocketMessageType.Close) return null;
            ms.Write(buffer, 0, result.Count);
            if (result.EndOfMessage) break;
            if (ms.Length > 16 * 1024 * 1024) return null;
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_ws.State == WebSocketState.Open)
                await _ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
        }
        catch { }
        _ws.Dispose();
        _lock.Dispose();
    }
}
