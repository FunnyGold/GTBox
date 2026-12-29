using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;

namespace GTBox.Core.Runtime;

/// <summary>
/// 极简 Chrome DevTools Protocol 客户端（WebSocket + JSON-RPC）。
/// 用来给 Electron 游戏做"附加注入"：不需要改游戏文件，也不依赖启动参数以外的配合。
/// </summary>
public sealed class CdpClient : IAsyncDisposable
{
    private readonly ClientWebSocket _ws = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonObject>> _pending = new();
    private readonly CancellationTokenSource _cts = new();
    private Task? _receive;
    private int _nextId;
    private bool _disposed;

    /// <summary>连接是否仍处于 Open（远端关闭/异常后为 false，供上层触发重连）。</summary>
    public bool IsOpen => !_disposed && _ws.State == WebSocketState.Open;

    public static async Task<CdpClient> ConnectAsync(Uri wsUri, CancellationToken ct = default)
    {
        var c = new CdpClient();
        await c._ws.ConnectAsync(wsUri, ct);
        c._receive = c.ReceiveLoopAsync();
        return c;
    }

    private async Task ReceiveLoopAsync()
    {
        var buf = new byte[64 * 1024];
        var sb = new StringBuilder();
        try
        {
            using var ms = new MemoryStream();
            while (!_cts.IsCancellationRequested && _ws.State == WebSocketState.Open)
            {
                // 按字节攒完整条消息再解码：逐帧 GetString 会把跨帧的多字节字符切成乱码
                ms.SetLength(0);
                WebSocketReceiveResult r;
                do
                {
                    r = await _ws.ReceiveAsync(buf, _cts.Token);
                    if (r.MessageType == WebSocketMessageType.Close)
                    {
                        try { Log.Warn($"CDP 连接被服务器关闭：status={r.CloseStatus} desc={r.CloseStatusDescription}"); } catch { }
                        return;
                    }
                    ms.Write(buf, 0, r.Count);
                } while (!r.EndOfMessage);

                JsonObject? msg;
                try { msg = JsonNode.Parse(ms.ToArray()) as JsonObject; }
                catch (Exception ex)
                {
                    Log.Warn("CDP 消息解析失败，已丢弃：" + ex.Message);
                    continue;
                }
                if (msg is null) continue;
                if (msg["id"] is JsonNode idNode && idNode.GetValueKind() == System.Text.Json.JsonValueKind.Number)
                {
                    var id = idNode.GetValue<int>();
                    if (_pending.TryRemove(id, out var tcs)) tcs.TrySetResult(msg);
                }
                // 事件（method 字段）这里不需要，直接丢弃
            }
        }
        catch (Exception ex)
        {
            // 正常 Dispose/Stop 会取消 _cts，此时 ReceiveAsync 抛 TaskCanceledException/OperationCanceledException，不属异常断开。
            if (!_cts.IsCancellationRequested)
            {
                try { Log.Warn("CDP 接收循环异常：" + ex.GetType().Name + "：" + ex.Message); } catch { }
            }
        }
        finally
        {
            foreach (var kv in _pending) kv.Value.TrySetException(new InvalidOperationException("CDP 连接已断开"));
            _pending.Clear();
        }
    }

    public async Task<JsonObject> SendAsync(string method, JsonObject? parameters = null, int timeoutMs = 15000)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(CdpClient));
        var id = Interlocked.Increment(ref _nextId);
        var payload = new JsonObject { ["id"] = id, ["method"] = method };
        if (parameters is not null) payload["params"] = parameters;

        var tcs = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = tcs;
        var bytes = Encoding.UTF8.GetBytes(payload.ToJsonString());
        await _sendLock.WaitAsync();
        try
        {
            await _ws.SendAsync(bytes, WebSocketMessageType.Text, true, _cts.Token);
        }
        finally { _sendLock.Release(); }

        var done = await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs));
        if (done != tcs.Task)
        {
            _pending.TryRemove(id, out _);
            throw new TimeoutException($"CDP 调用超时：{method}");
        }
        var msg = await tcs.Task;
        if (msg["error"] is JsonObject err)
            throw new InvalidOperationException($"CDP 错误：{err["message"]}（{method}）");
        return msg["result"] as JsonObject ?? new JsonObject();
    }

    /// <summary>执行 JS 并返回原始结果节点（result.result）。</summary>
    public async Task<JsonNode?> EvaluateRawAsync(string expression, int timeoutMs = 20000)
    {
        var res = await SendAsync("Runtime.evaluate", new JsonObject
        {
            ["expression"] = expression,
            ["returnByValue"] = true,
            ["awaitPromise"] = true,
            ["userGesture"] = true
        }, timeoutMs);
        return res["result"];
    }

    public async Task<string?> EvaluateStringAsync(string expression, int timeoutMs = 20000)
    {
        var node = await EvaluateRawAsync(expression, timeoutMs);
        return node?["value"]?.GetValue<string>();
    }

    /// <summary>Page.captureScreenshot → 保存 PNG。</summary>
    public async Task ScreenshotAsync(string path)
    {
        var res = await SendAsync("Page.captureScreenshot", new JsonObject { ["format"] = "png" }, 30000);
        var b64 = res["data"]?.GetValue<string>() ?? throw new InvalidOperationException("截图返回为空");
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        await File.WriteAllBytesAsync(path, Convert.FromBase64String(b64));
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        try { _cts.Cancel(); } catch { }
        try
        {
            if (_ws.State == WebSocketState.Open)
                await _ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
        }
        catch { }
        try { _ws.Dispose(); } catch { }
        try { if (_receive is not null) await Task.WhenAny(_receive, Task.Delay(1000)); } catch { }
        _cts.Dispose();
        _sendLock.Dispose();
    }
}
