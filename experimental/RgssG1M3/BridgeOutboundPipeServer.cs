using System.Buffers.Binary;
using System.IO.Pipes;
using System.Security.Cryptography;
using GTBox.Core.Injection;

namespace GTBox.Experimental.RgssG1M3;

/// <summary>
/// M3.2 Host-Outbound（HO）宿主请求发送服务端：宿主创建 CurrentUserOnly 单实例命名管道并等待探针连接，
/// 连接建立后由宿主主动发送 G1 请求帧、读取响应帧（帧/JSON 严格校验；响应 MAC 与 nonce/seq 绑定由
/// RgssG1CommandChannel 用 RgssG1ResponseVerifier 验证）。SendAsync 仅程序集内可用，避免绕过通道约束；
/// 不自动重试、不改现有 BridgePipeServer。
/// </summary>
public sealed class BridgeOutboundPipeServer : IAsyncDisposable
{
    private readonly BridgeSessionToken _token;
    private readonly int _requestTimeoutMs;
    private readonly int _connectTimeoutMs;
    private readonly CancellationTokenSource _cts = new();
    private NamedPipeServerStream? _pipe;
    private Task? _acceptTask;
    private bool _connected;
    private int _disposed;

    public string PipeName { get; }
    public string SessionId => _token.SessionId;
    public bool Connected => _connected;
    public int RequestTimeoutMs => _requestTimeoutMs;
    public int ConnectTimeoutMs => _connectTimeoutMs;

    public BridgeOutboundPipeServer(BridgeSessionToken token, int requestTimeoutMs = 6500, int connectTimeoutMs = 3000)
    {
        _token = token ?? throw new ArgumentNullException(nameof(token));
        if (requestTimeoutMs < 100 || requestTimeoutMs > 60000)
            throw new ArgumentOutOfRangeException(nameof(requestTimeoutMs), "请求超时必须在 100..60000ms 内。");
        if (connectTimeoutMs < 100 || connectTimeoutMs > 60000)
            throw new ArgumentOutOfRangeException(nameof(connectTimeoutMs), "连接等待必须在 100..60000ms 内。");
        _requestTimeoutMs = requestTimeoutMs;
        _connectTimeoutMs = connectTimeoutMs;
        PipeName = "GTBox.Probe." + token.SessionId + "." +
                   Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
    }

    /// <summary>创建管道并等待一个探针连接；内置 connectTimeoutMs 默认上限，也可由调用方 CancellationToken 提前取消。</summary>
    public Task WaitForConnectionAsync(CancellationToken ct = default)
    {
        if (Volatile.Read(ref _disposed) != 0)
            return Task.FromException(new ObjectDisposedException(nameof(BridgeOutboundPipeServer)));
        if (_acceptTask is not null)
            return Task.FromException(new InvalidOperationException("WaitForConnectionAsync 只能调用一次。"));
        _acceptTask = WaitForConnectionCoreAsync(ct);
        return _acceptTask;
    }

    private async Task WaitForConnectionCoreAsync(CancellationToken ct)
    {
        var pipe = new NamedPipeServerStream(
            PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        _pipe = pipe;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _cts.Token);
        linked.CancelAfter(_connectTimeoutMs);
        try
        {
            await pipe.WaitForConnectionAsync(linked.Token).ConfigureAwait(false);
            _connected = true;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && !_cts.IsCancellationRequested)
        {
            await CleanupPipeAsync().ConfigureAwait(false);
            throw new TimeoutException($"等待探针连接超时（{_connectTimeoutMs} ms）。");
        }
        catch
        {
            await CleanupPipeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async Task CleanupPipeAsync()
    {
        var p = _pipe;
        _pipe = null;
        _connected = false;
        if (p is not null) { try { await p.DisposeAsync().ConfigureAwait(false); } catch { } }
    }

    /// <summary>仅限本程序集通道调用：发送一帧 G1 请求并读取一帧签名响应（帧/JSON 严格校验；不含响应 MAC 验证）。</summary>
    internal async Task<BridgeResponse> SendAsync(BridgeRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Volatile.Read(ref _disposed) != 0) throw new ObjectDisposedException(nameof(BridgeOutboundPipeServer));
        if (request.Operation is not (BridgeOperations.Ping or BridgeOperations.Capabilities or BridgeOperations.Command))
            throw new InvalidOperationException("M3 传输只允许 ping/capabilities/command 操作。");
        var pipe = _pipe;
        if (!_connected || pipe is null) throw new InvalidOperationException("探针尚未连接。");
        var requestJson = BridgeJson.EncodeRequest(request);
        var frame = BridgeFrameCodec.Encode(BridgeFrameType.Request, requestJson);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct, _cts.Token);
        timeout.CancelAfter(_requestTimeoutMs);
        var token = timeout.Token;
        try
        {
            await pipe.WriteAsync(frame, token).ConfigureAwait(false);
            await pipe.FlushAsync(token).ConfigureAwait(false);
            var header = new byte[BridgeAbi.FrameHeaderBytes];
            await ReadExactAsync(pipe, header, token).ConfigureAwait(false);
            var length = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8, 4));
            if (length > BridgeAbi.MaxPayloadBytes) throw new InvalidDataException("响应帧 payload 超过协议上限。");
            var full = new byte[BridgeAbi.FrameHeaderBytes + (int)length];
            header.CopyTo(full, 0);
            if (length > 0)
                await ReadExactAsync(pipe, full.AsMemory(BridgeAbi.FrameHeaderBytes, (int)length), token).ConfigureAwait(false);
            if (!BridgeFrameCodec.TryDecode(full, out var decoded, out var frameError) ||
                decoded is null || decoded.Type != BridgeFrameType.Response)
                throw new InvalidDataException("响应帧非法：" + frameError);
            if (!BridgeJson.TryDecodeResponse(decoded.Payload, out var response, out var jsonError) || response is null)
                throw new InvalidDataException("响应 JSON 非法：" + jsonError);
            return response;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && !_cts.IsCancellationRequested)
        {
            throw new TimeoutException($"等待探针响应超时（{_requestTimeoutMs} ms）。");
        }
    }

    private static async Task ReadExactAsync(Stream stream, Memory<byte> buffer, CancellationToken ct)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer[read..], ct).ConfigureAwait(false);
            if (n == 0) throw new EndOfStreamException("探针连接已关闭。");
            read += n;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        try { _cts.Cancel(); } catch { }
        await CleanupPipeAsync().ConfigureAwait(false);
        var accept = _acceptTask;
        if (accept is not null)
        {
            try { await accept.WaitAsync(TimeSpan.FromMilliseconds(500)).ConfigureAwait(false); }
            catch { /* 观察取消/超时异常，避免未观察任务 */ }
        }
        // 不 Dispose _cts：避免仍在收尾的任务访问已释放令牌源；进程/对象生命周期内仅此一个小对象。
    }
}
