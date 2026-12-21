using System.Net;
using System.Net.Sockets;
using System.Text;
using GTBox.Core.Models;

namespace GTBox.Core.Runtime;

/// <summary>
/// XUnity.AutoTranslator 的本地后端（可在 GUI 里常驻，也给命令行用）。
///
/// 协议（实测 XUnity.AutoTranslator 5.6.1）：
/// <list type="bullet">
/// <item><c>GET /?from=en&amp;to=zh&amp;text=&lt;urlencoded&gt;</c> → 响应体就是译文（Custom 协议）</item>
/// <item><c>GET /translate_a/single?client=gtx&amp;sl=en&amp;tl=zh-CN&amp;q=...</c> → Google 兼容 JSON（兼容保留）</item>
/// <para>注意：XUnity 5.6.1 本地后端必须配置 <c>Endpoint=CustomTranslate</c>；<c>GoogleTranslateCompat</c> 是在线 Google 端点。</para>
/// </list>
/// 用 <see cref="TcpListener"/> 而不是 HttpListener：后者依赖 http.sys，实测 Start() 会抛「句柄无效」。
/// </summary>
public sealed class XUnityBackendServer : IDisposable
{
    private readonly Dictionary<string, string> _map = new(StringComparer.Ordinal);
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    public int Port { get; private set; }
    public long Hits => Interlocked.Read(ref _hits);
    public long Misses => Interlocked.Read(ref _misses);
    /// <summary>最近一次命中：原文 → 译文（界面拿去显示"刚翻了什么"）。</summary>
    public (string source, string translated)? LastHit { get; private set; }
    public bool Running => _listener is not null;

    private const int MaxHistoryLength = 512;
    private readonly object _historyGate = new();
    // shortcut: history is diagnostics-only and keeps the latest 512 entries per queue; upgrade to a sink if full-session replay is required.
    private readonly Queue<(string source, string translated)> _hitHistory = new();
    /// <summary>逐条命中的 FIFO 历史；消费一次即出队。与单值 LastHit 并存，避免轮询间隔内多条并发命中只看到最后一条。</summary>
    public bool TryTakeHit(out (string source, string translated) hit)
    {
        lock (_historyGate) return _hitHistory.TryDequeue(out hit);
    }
    private readonly Queue<string> _missHistory = new();
    /// <summary>逐条未命中的原文 FIFO（200 原样返回/503 空体都会记）；便于看“游戏到底向后台要了哪些串”。</summary>
    public bool TryTakeMiss(out string source)
    {
        lock (_historyGate)
        {
            if (_missHistory.TryDequeue(out var miss)) { source = miss; return true; }
            source = null!;
            return false;
        }
    }
    private void EnqueueBounded<T>(Queue<T> history, T item)
    {
        lock (_historyGate)
        {
            if (history.Count >= MaxHistoryLength) history.TryDequeue(out _);
            history.Enqueue(item);
        }
    }

    private long _hits;
    private long _misses;
    private int _missStatus = 200;

    /// <summary>
    /// 没命中时返回的 HTTP 状态码。200=原样返回原文（XUnity 不会停翻，但会写「原文=原文」自缓存占位，
    /// 用 UnityXUnity.Import 回填 + Export 清理）；503=空体让 XUnity 不缓存，但 XUnity 5.6.1 连续 5 次失败
    /// 会 Shutting down translator endpoint（实测主菜单 9 个未命中即停翻），只建议给已翻完的词典用。
    /// </summary>
    public int MissStatus
    {
        get => _missStatus;
        set => _missStatus = value is >= 200 and <= 599 ? value : 200;
    }

    /// <summary>用项目里已翻译的条目填词典（原文 → 译文，去首尾空白）。</summary>
    public void Load(TranslationProject project)
    {
        _map.Clear();
        foreach (var seg in project.Segments)
        {
            if (string.IsNullOrWhiteSpace(seg.Translated)) continue;
            var k = (seg.Original ?? "").Trim();
            if (k.Length == 0) continue;
            _map.TryAdd(k, seg.Translated);
        }
    }

    /// <summary>启动；port=0 时自动挑一个空闲端口。</summary>
    public bool Start(int port = 0)
    {
        if (Running) return true;
        try
        {
            _listener = new TcpListener(IPAddress.Loopback, port);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            var listener = _listener;
            _loop = Task.Run(() => AcceptLoop(listener, token), token);
            return true;
        }
        catch
        {
            _listener = null;
            return false;
        }
    }

    public string Url => $"http://127.0.0.1:{Port}/";

    /// <summary>
    /// P1-A：向一个候选地址发一次真实查询，只有当响应体正好等于期望译文时才算成功。
    /// 用途：① 启动前判断配置端口上是否已有可复用的 GTBox 后端（多实例/常驻 xunity-serve）；
    /// ② 启动后自证“配置里写的地址确实就是这个后端的词典”。
    /// </summary>
    public static bool Probe(string url, string sampleText, string expectedTranslation, int timeoutMs = 1500)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(sampleText) || string.IsNullOrWhiteSpace(expectedTranslation)) return false;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
            using var tcp = new TcpClient();
            var connect = tcp.ConnectAsync(uri.Host, uri.Port);
            if (!connect.Wait(timeoutMs)) return false;
            tcp.ReceiveTimeout = timeoutMs;
            tcp.SendTimeout = timeoutMs;
            var req = $"GET /?from=en&to=zh&text={Uri.EscapeDataString(sampleText)} HTTP/1.1\r\n" +
                      $"Host: 127.0.0.1:{uri.Port}\r\nConnection: close\r\n\r\n";
            var bytes = Encoding.UTF8.GetBytes(req);
            var stream = tcp.GetStream();
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();
            using var ms = new MemoryStream();
            var buf = new byte[4096];
            int n;
            while ((n = stream.Read(buf, 0, buf.Length)) > 0)
            {
                ms.Write(buf, 0, n);
                if (ms.Length > 1 << 20) break;
            }
            var resp = Encoding.UTF8.GetString(ms.ToArray());
            if (!resp.StartsWith("HTTP/1.1 200", StringComparison.Ordinal)) return false;
            var idx = resp.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            var body = idx >= 0 ? resp[(idx + 4)..] : "";
            return string.Equals(body, expectedTranslation, StringComparison.Ordinal);
        }
        catch { return false; }
    }

    /// <summary>
    /// 读取 AutoTranslatorConfig.ini 里已配置的本地服务端口（优先 [Google] ServiceUrl，其次 [Custom] Url）。
    /// 只接受回环地址；没有配置/解析失败返回 null。
    /// </summary>
    public static int? ReadConfiguredPort(string gameRoot)
    {
        try
        {
            var cfg = Path.Combine(gameRoot, "BepInEx", "config", "AutoTranslatorConfig.ini");
            if (!File.Exists(cfg)) return null;
            var section = "";
            string? google = null, custom = null;
            foreach (var line in File.ReadAllLines(cfg))
            {
                var t = line.Trim();
                if (t.StartsWith('[') && t.EndsWith(']')) { section = t[1..^1].Trim(); continue; }
                if (t.StartsWith("ServiceUrl=", StringComparison.OrdinalIgnoreCase) &&
                    section.Equals("Google", StringComparison.OrdinalIgnoreCase))
                    google = t["ServiceUrl=".Length..].Trim();
                else if (t.StartsWith("Url=", StringComparison.OrdinalIgnoreCase) &&
                         section.Equals("Custom", StringComparison.OrdinalIgnoreCase))
                    custom = t["Url=".Length..].Trim();
            }
            foreach (var raw in new[] { google, custom })
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri)) continue;
                if (!uri.IsLoopback) continue;
                if (uri.Port is > 0 and <= 65535) return uri.Port;
            }
        }
        catch { }
        return null;
    }

    /// <summary>
    /// 把实际监听端口写回 AutoTranslatorConfig.ini：Endpoint=CustomTranslate，[Google] ServiceUrl 与 [Custom] Url 都指向它。
    /// 只改这三个键，其它行原样保留；读回校验端口一致才返回 true。
    /// </summary>
    public static bool WriteConfiguredPort(string gameRoot, int port)
    {
        try
        {
            if (port is <= 0 or > 65535) return false;
            var cfg = Path.Combine(gameRoot, "BepInEx", "config", "AutoTranslatorConfig.ini");
            var lines = File.Exists(cfg) ? File.ReadAllLines(cfg).ToList() : new List<string>();
            var url = $"http://127.0.0.1:{port}/";
            SetIniValue(lines, "Service", "Endpoint", "CustomTranslate");
            SetIniValue(lines, "Google", "ServiceUrl", url);
            SetIniValue(lines, "Custom", "Url", url);
            Directory.CreateDirectory(Path.GetDirectoryName(cfg)!);
            File.WriteAllLines(cfg, lines, new UTF8Encoding(false));
            return ReadConfiguredPort(gameRoot) == port;
        }
        catch { return false; }
    }

    private static void SetIniValue(List<string> lines, string section, string key, string value)
    {
        var secStart = -1;
        var secEnd = lines.Count;
        for (var i = 0; i < lines.Count; i++)
        {
            var t = lines[i].Trim();
            if (!(t.StartsWith('[') && t.EndsWith(']'))) continue;
            var name = t[1..^1].Trim();
            if (secStart >= 0) { secEnd = i; break; }
            if (name.Equals(section, StringComparison.OrdinalIgnoreCase)) secStart = i;
        }
        if (secStart < 0)
        {
            lines.Add("[" + section + "]");
            lines.Add(key + "=" + value);
            lines.Add("");
            return;
        }
        for (var i = secStart + 1; i < secEnd; i++)
        {
            var t = lines[i].TrimStart();
            if (t.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) { lines[i] = key + "=" + value; return; }
        }
        lines.Insert(secEnd, key + "=" + value);
    }

    private void AcceptLoop(TcpListener listener, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            TcpClient client;
            try { client = listener.AcceptTcpClient(); }
            catch { break; }
            _ = Task.Run(() => Handle(client), token);
        }
    }

    private void Handle(TcpClient client)
    {
        try
        {
            using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.UTF8, false, 4096, leaveOpen: true);
            var requestLine = reader.ReadLine() ?? "";
            while (true)
            {
                var line = reader.ReadLine();
                if (string.IsNullOrEmpty(line)) break;
            }

            var text = "";
            var isGoogle = false;
            var parts = requestLine.Split(' ');
            if (parts.Length >= 2)
            {
                var target = parts[1];
                isGoogle = target.StartsWith("/translate_a/", StringComparison.OrdinalIgnoreCase);
                var q = target.IndexOf('?');
                var query = q >= 0 ? target[(q + 1)..] : "";
                foreach (var kv in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    var eq = kv.IndexOf('=');
                    if (eq <= 0) continue;
                    var key = kv[..eq];
                    if (!key.Equals("text", StringComparison.OrdinalIgnoreCase) &&
                        !(isGoogle && key.Equals("q", StringComparison.OrdinalIgnoreCase)))
                        continue;
                    text = Uri.UnescapeDataString(kv[(eq + 1)..].Replace('+', ' '));
                }
            }

            var key2 = text.Trim();
            string translated;
            var status = 200;
            if (key2.Length > 0 && _map.TryGetValue(key2, out var found))
            {
                translated = found;
                Interlocked.Increment(ref _hits);
                LastHit = (key2, found);
                EnqueueBounded(_hitHistory, (key2, found));
            }
            else
            {
                translated = text;
                Interlocked.Increment(ref _misses);
                if (key2.Length > 0) EnqueueBounded(_missHistory, key2);
                if (MissStatus != 200) { status = MissStatus; translated = ""; }
            }

            string bodyText;
            string contentType;
            if (isGoogle)
            {
                var json = new System.Text.Json.Nodes.JsonArray
                {
                    new System.Text.Json.Nodes.JsonArray
                    {
                        new System.Text.Json.Nodes.JsonArray { translated, text, null, null, 1 }
                    },
                    null, "en"
                };
                bodyText = json.ToJsonString();
                contentType = "application/json; charset=utf-8";
            }
            else
            {
                bodyText = translated;
                contentType = "text/plain; charset=utf-8";
            }

            var payload = Encoding.UTF8.GetBytes(bodyText);
            var head = Encoding.ASCII.GetBytes(
                $"HTTP/1.1 {status} {(status == 200 ? "OK" : "No Translation")}\r\nContent-Type: {contentType}\r\n" +
                $"Content-Length: {payload.Length}\r\nConnection: close\r\n\r\n");
            stream.Write(head, 0, head.Length);
            stream.Write(payload, 0, payload.Length);
            stream.Flush();
        }
        catch { }
        finally
        {
            try { client.Close(); } catch { }
        }
    }

    public void Dispose()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        try { _loop?.Wait(TimeSpan.FromSeconds(2)); } catch { }
        _listener = null;
        _cts?.Dispose();
        _cts = null;
    }
}
