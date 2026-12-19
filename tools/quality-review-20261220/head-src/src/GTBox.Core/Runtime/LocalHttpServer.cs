using System.Net;
using System.Net.Sockets;
using System.Text;

namespace GTBox.Core.Runtime;

/// <summary>
/// 极简静态文件服务器（只监听 127.0.0.1，随机端口）。
/// 用 TcpListener 而不是 HttpListener：本机 HttpListener 会报「句柄无效」。
/// 用途：让 WebView2 用 http:// 加载 MV/MZ 的 www/（file:// 下会被 CORS/存储限制卡住）。
/// </summary>
public sealed class LocalHttpServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly string _root;
    private readonly Task _loop;
    private readonly Dictionary<string, byte[]> _virtualFiles = new(StringComparer.OrdinalIgnoreCase);
    private Func<byte[]>? _saveSnapshotProvider;
    private bool _disposed;

    public int Port { get; }
    public string Root => _root;
    public string Url => $"http://127.0.0.1:{Port}/";

    private LocalHttpServer(string root, int port)
    {
        _root = Path.GetFullPath(root);
        _listener = new TcpListener(IPAddress.Loopback, port);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _loop = Task.Run(LoopAsync);
    }

    /// <summary>
    /// 注册一个"虚拟文件"（不落盘）：例如注入用的词典 /__gtbox_dict.json。
    /// 78k 条词典用分块 Object.assign 注入要好几分钟，页面一次 fetch 拿完只要 1~2 秒。
    /// </summary>
    public void AddVirtualFile(string urlPath, byte[] content)
    {
        var key = urlPath.StartsWith('/') ? urlPath : "/" + urlPath;
        _virtualFiles[key] = content;
    }

    /// <summary>每次页面导航请求 /__gtbox_save_snapshot 时实时生成存档快照（读磁盘最新文件，避免旧快照回放覆盖新进度）。</summary>
    public void SetSaveSnapshotProvider(Func<byte[]> provider) => _saveSnapshotProvider = provider;

    /// <summary>启动；port=0 表示随机可用端口。</summary>
    public static LocalHttpServer Start(string root, int port = 0)
    {
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException("静态目录不存在：" + root);
        return new LocalHttpServer(root, port);
    }

    /// <summary>
    /// WebView2 的 localStorage/存档按 origin（含端口）隔离：为同一游戏稳定选一个优先端口，
    /// 避免每次随机端口导致上次会话的存档“消失”。端口被占用时顺序试探，最后回退随机端口。
    /// </summary>
    public static LocalHttpServer StartForGame(string root, string gameId)
    {
        uint h = 2166136261;
        foreach (var ch in gameId ?? "") { h ^= ch; h *= 16777619; }
        var preferred = 37000 + (int)(h % 18000);
        for (var i = 0; i < 24; i++)
        {
            try { return Start(root, preferred + i); }
            catch (SocketException) { }
        }
        return Start(root);
    }

    private async Task LoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_cts.Token); }
            catch (OperationCanceledException) { return; }
            catch (SocketException) { if (_cts.IsCancellationRequested) return; continue; }
            catch (ObjectDisposedException) { return; }
            _ = Task.Run(() => HandleAsync(client));
        }
    }

    private async Task HandleAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                client.ReceiveTimeout = 5000;
                var stream = client.GetStream();
                var requestLine = await ReadRequestLineAsync(stream);
                if (requestLine is null) return;

                var parts = requestLine.Split(' ');
                if (parts.Length < 2) { await WriteStatusAsync(stream, 400, "Bad Request"); return; }
                var method = parts[0].ToUpperInvariant();
                var target = parts[1];
                var q = target.IndexOf('?');
                if (q >= 0) target = target[..q];

                if (target.Equals("/__gtbox_save_snapshot", StringComparison.OrdinalIgnoreCase) && _saveSnapshotProvider is not null)
                {
                    var snap = _saveSnapshotProvider();
                    var sHead = $"HTTP/1.1 200 OK\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: {snap.Length}\r\n" +
                                "Cache-Control: no-store\r\nAccess-Control-Allow-Origin: *\r\nConnection: close\r\n\r\n";
                    var sHeadBytes = Encoding.ASCII.GetBytes(sHead);
                    await stream.WriteAsync(sHeadBytes);
                    if (!method.Equals("HEAD", StringComparison.Ordinal)) await stream.WriteAsync(snap);
                    await stream.FlushAsync();
                    return;
                }
                if (_virtualFiles.TryGetValue(target, out var virtualBytes))
                {
                    var vHead = $"HTTP/1.1 200 OK\r\nContent-Type: {Mime(target)}\r\nContent-Length: {virtualBytes.Length}\r\n" +
                                "Cache-Control: no-store\r\nAccess-Control-Allow-Origin: *\r\nConnection: close\r\n\r\n";
                    var vHeadBytes = Encoding.ASCII.GetBytes(vHead);
                    await stream.WriteAsync(vHeadBytes);
                    if (!method.Equals("HEAD", StringComparison.Ordinal)) await stream.WriteAsync(virtualBytes);
                    await stream.FlushAsync();
                    return;
                }

                var rel = Uri.UnescapeDataString(target).TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
                if (rel.Contains("..", StringComparison.Ordinal)) { await WriteStatusAsync(stream, 403, "Forbidden"); return; }
                var full = Path.GetFullPath(Path.Combine(_root, rel));
                if (!full.StartsWith(_root, StringComparison.OrdinalIgnoreCase)) { await WriteStatusAsync(stream, 403, "Forbidden"); return; }

                if (Directory.Exists(full)) full = Path.Combine(full, "index.html");
                if (!File.Exists(full))
                {
                    await WriteStatusAsync(stream, 404, "Not Found");
                    return;
                }

                var bytes = await File.ReadAllBytesAsync(full);
                var head = $"HTTP/1.1 200 OK\r\nContent-Type: {Mime(full)}\r\nContent-Length: {bytes.Length}\r\n" +
                           "Cache-Control: no-cache\r\nAccess-Control-Allow-Origin: *\r\nConnection: close\r\n\r\n";
                var headBytes = Encoding.ASCII.GetBytes(head);
                if (!method.Equals("HEAD", StringComparison.Ordinal))
                {
                    await stream.WriteAsync(headBytes);
                    await stream.WriteAsync(bytes);
                }
                else
                {
                    await stream.WriteAsync(headBytes);
                }
                await stream.FlushAsync();
            }
            catch (Exception ex)
            {
                Log.Warn("静态服务请求失败：" + ex.Message);
            }
        }
    }

    private static async Task<string?> ReadRequestLineAsync(NetworkStream stream)
    {
        var buf = new byte[4096];
        var sb = new StringBuilder();
        var total = 0;
        while (total < 16384)
        {
            var n = await stream.ReadAsync(buf);
            if (n <= 0) return null;
            total += n;
            sb.Append(Encoding.ASCII.GetString(buf, 0, n));
            var idx = sb.ToString().IndexOf("\r\n", StringComparison.Ordinal);
            if (idx >= 0) return sb.ToString(0, idx);
        }
        return null;
    }

    private static async Task WriteStatusAsync(NetworkStream stream, int code, string reason)
    {
        var body = Encoding.UTF8.GetBytes(code + " " + reason);
        var head = $"HTTP/1.1 {code} {reason}\r\nContent-Type: text/plain; charset=utf-8\r\n" +
                   $"Content-Length: {body.Length}\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head));
        await stream.WriteAsync(body);
        await stream.FlushAsync();
    }

    private static string Mime(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".html" or ".htm" => "text/html; charset=utf-8",
        ".js" or ".mjs" => "application/javascript; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".json" => "application/json; charset=utf-8",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".svg" => "image/svg+xml",
        ".ico" => "image/x-icon",
        ".ogg" or ".oga" => "audio/ogg",
        ".mp3" => "audio/mpeg",
        ".m4a" => "audio/mp4",
        ".wav" => "audio/wav",
        ".woff" => "font/woff",
        ".woff2" => "font/woff2",
        ".ttf" => "font/ttf",
        ".otf" => "font/otf",
        ".txt" => "text/plain; charset=utf-8",
        ".wasm" => "application/wasm",
        _ => "application/octet-stream"
    };

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _cts.Cancel(); } catch { }
        try { _listener.Stop(); } catch { }
        try { _loop.Wait(1000); } catch { }
        _cts.Dispose();
    }
}
