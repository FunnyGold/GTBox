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
/// <item><c>GET /translate_a/single?client=gtx&amp;sl=en&amp;tl=zh-CN&amp;q=...</c> → Google 兼容 JSON
///       （官方 5.6.1 的 CustomTranslate.dll 坏了，实际用 GoogleTranslateCompat + ServiceUrl）</item>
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

    private long _hits;
    private long _misses;
    private int _missStatus = 200;

    /// <summary>没命中时返回的 HTTP 状态码。200=原样返回；503=让 XUnity 别缓存（补译后重启即生效）。</summary>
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
            }
            else
            {
                translated = text;
                Interlocked.Increment(ref _misses);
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
