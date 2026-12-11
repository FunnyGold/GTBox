using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;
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
    /// <summary>注入脚本：等引擎就绪后包住 Bitmap.drawText，并按词典替换。</summary>
    public static string BuildScript(RuntimeDictionary dict)
    {
        var json = dict.ToJson();
        return $$"""
(() => {
  if (window.__gtboxInstalled) return;
  window.__gtboxInstalled = true;
  const dict = {{json}};
  const norm = (s) => String(s).replace(/\r\n?/g, '\n').trim();
  const map = new Map();
  for (const k of Object.keys(dict)) map.set(norm(k), dict[k]);
  const stats = window.__gtboxStats = { hits: 0, misses: 0, patched: false, entries: map.size };
  const tr = (t) => {
    if (typeof t !== 'string' || !t) return t;
    const v = map.get(norm(t));
    if (v === undefined) { stats.misses++; return t; }
    stats.hits++; return v;
  };
  const patch = () => {
    const B = window.Bitmap;
    if (!B || !B.prototype || typeof B.prototype.drawText !== 'function') return false;
    if (B.prototype.__gtboxWrapped) return true;
    const orig = B.prototype.drawText;
    B.prototype.drawText = function (text, x, y, maxWidth, align) {
      try { text = tr(text); } catch (e) { }
      return orig.call(this, text, x, y, maxWidth, align);
    };
    B.prototype.__gtboxWrapped = true;
    stats.patched = true;
    return true;
  };
  if (!patch()) {
    let n = 0;
    const timer = setInterval(() => {
      if (patch() || ++n > 600) clearInterval(timer);   // 最多等 2 分钟
    }, 200);
  }
})();
""";
    }

    /// <summary>读注入状态（CDP evaluate 用的表达式）。</summary>
    public const string StatsExpression =
        "JSON.stringify(window.__gtboxStats || {hits:0,misses:0,patched:false,entries:0})";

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

        var port = PickFreePort();
        result.Port = port;
        log?.Invoke($"启动游戏（调试端口 {port}，词典 {dict.Entries.Count} 条）…");
        var process = Process.Start(BuildStartInfo(game, port));
        if (process is null) { result.Error = "启动游戏失败"; return result; }
        result.Process = process;

        var wsUrl = await WaitForTargetAsync(port, readyTimeoutSeconds, ct);
        if (wsUrl is null)
        {
            result.Error = "游戏没有开放调试端口（NW.js 版本过旧或被禁用）";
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

        try
        {
            var statsJson = await client.EvaluateStringAsync(StatsExpression);
            result.Entries = dict.Entries.Count;
            var m = Regex.Match(statsJson ?? "", "\"patched\"\\s*:\\s*(true|false)");
            result.Patched = m.Success && m.Groups[1].Value == "true";
            var h = Regex.Match(statsJson ?? "", "\"hits\"\\s*:\\s*(\\d+)");
            if (h.Success) result.Hits = long.Parse(h.Groups[1].Value);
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
