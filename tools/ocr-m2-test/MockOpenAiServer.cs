using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.IO;

namespace OcrM2Harness;

/// <summary>
/// 只监听 127.0.0.1:0 的本地 Mock OpenAI 兼容端点（/v1/chat/completions）。
/// 仅验证 OCR→归一化→M1 VM→Core 的协议/术语占位/缓存/usage/预算路径；译文是规则生成的模拟文本，不代表真实翻译质量。
/// </summary>
internal sealed class MockOpenAiServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly object _gate = new();
    private readonly List<string> _received = new();
    private int _requests;
    public int Port { get; }
    public int RequestCount => Volatile.Read(ref _requests);

    public MockOpenAiServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(AcceptLoop);
    }

    public List<string> ReceivedSnapshot()
    {
        lock (_gate) return _received.ToList();
    }

    private async Task AcceptLoop()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(_cts.Token);
                _ = Task.Run(() => Handle(client));
            }
        }
        catch { /* 关闭 */ }
    }

    private static string MockTranslate(string text) => "〔模拟译文〕" + text;

    private static string ReadHttp(NetworkStream stream)
    {
        using var ms = new MemoryStream();
        var buf = new byte[8192];
        int headerEnd = -1, contentLength = 0;
        while (true)
        {
            if (headerEnd >= 0)
            {
                var all0 = ms.GetBuffer();
                var head0 = Encoding.ASCII.GetString(all0, 0, headerEnd);
                var lenLine = head0.Split("\r\n").FirstOrDefault(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
                if (lenLine != null) int.TryParse(lenLine.Split(':')[1].Trim(), out contentLength);
                if (ms.Length - (headerEnd + 4) >= contentLength) break;
            }
            int n = stream.Read(buf, 0, buf.Length);
            if (n <= 0) break;
            ms.Write(buf, 0, n);
            if (headerEnd < 0)
            {
                var s = Encoding.ASCII.GetString(ms.GetBuffer(), 0, (int)ms.Length);
                headerEnd = s.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            }
        }
        if (headerEnd < 0) return "";
        return Encoding.UTF8.GetString(ms.GetBuffer(), headerEnd + 4, Math.Max(0, (int)ms.Length - (headerEnd + 4)));
    }

    private void Handle(TcpClient client)
    {
        try
        {
            using (client)
            using (var stream = client.GetStream())
            {
                stream.ReadTimeout = 5000;
                var body = ReadHttp(stream);
                var texts = new List<string>();
                try
                {
                    var root = JsonNode.Parse(body);
                    var msgs = root?["messages"] as JsonArray;
                    var user = msgs?.LastOrDefault(m => m?["role"]?.GetValue<string>() == "user")?["content"]?.GetValue<string>() ?? "";
                    var marker = "待翻译文本（JSON 数组）：\n";
                    var idx = user.IndexOf(marker, StringComparison.Ordinal);
                    var frag = idx >= 0 ? user[(idx + marker.Length)..] : user;
                    var stop = frag.IndexOf("\n/no_think", StringComparison.Ordinal);
                    if (stop >= 0) frag = frag[..stop];
                    texts = JsonSerializer.Deserialize<List<string>>(frag.Trim()) ?? new List<string>();
                }
                catch (Exception ex) { texts.Add("MOCK_PARSE_FALLBACK:" + ex.GetType().Name); }

                Interlocked.Increment(ref _requests);
                lock (_gate) foreach (var t in texts) _received.Add(t);
                var translated = texts.Select(MockTranslate).ToList();
                var content = JsonSerializer.Serialize(translated, new JsonSerializerOptions
                {
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                });
                var payload = new JsonObject
                {
                    ["id"] = "mock-" + RequestCount,
                    ["object"] = "chat.completion",
                    ["model"] = "mock-local-translator",
                    ["choices"] = new JsonArray(new JsonObject
                    {
                        ["index"] = 0, ["finish_reason"] = "stop",
                        ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = content }
                    }),
                    ["usage"] = new JsonObject { ["prompt_tokens"] = 30, ["completion_tokens"] = 12, ["total_tokens"] = 42 }
                };
                var bytes = Encoding.UTF8.GetBytes(payload.ToJsonString());
                var head = $"HTTP/1.1 200 OK\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n";
                var hb = Encoding.ASCII.GetBytes(head);
                stream.Write(hb, 0, hb.Length);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
            }
        }
        catch { /* mock：连接异常不终止 */ }
    }

    public void Dispose()
    {
        try { _cts.Cancel(); _listener.Stop(); } catch { }
    }
}
