using System.Buffers.Binary;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace GTBox.Core.Injection;

/// <summary>
/// G1 响应认证：对 Gate 返回的 BridgeResponse 追加 HMAC-SHA256，域与请求不同，覆盖
/// version|sessionId|nonce|sequence|ok|code|payload；固定时间比较。仅在传输层使用；
/// 旧的 BridgeSessionGate.Process 返回值仍可由旧测试直接检查（Mac 为空表示未签名）。
/// </summary>
public static class BridgeResponseAuth
{
    private static readonly byte[] Domain = Encoding.ASCII.GetBytes("gtbox.bridge.v1.response-auth\0");

    public static byte[] BuildCanonicalSigningInput(BridgeResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        using var stream = new MemoryStream();
        stream.Write(Domain, 0, Domain.Length);
        WriteUtf8Field(stream, response.SessionId ?? "");
        WriteUtf8Field(stream, response.Nonce ?? "");
        WriteUtf8Field(stream, response.Code ?? "");
        WriteUtf8Field(stream, response.Payload ?? "");
        // 4 字节 version + 8 字节 sequence + 1 字节 ok；三者都参与签名，不能被后续写入覆盖。
        Span<byte> number = stackalloc byte[12];
        BinaryPrimitives.WriteInt32BigEndian(number[..4], response.Version);
        BinaryPrimitives.WriteInt64BigEndian(number[4..], response.Sequence);
        stream.Write(number);
        stream.WriteByte(response.Ok ? (byte)1 : (byte)0);
        return stream.ToArray();
    }

    public static string ComputeMac(BridgeSessionToken token, BridgeResponse response)
    {
        ArgumentNullException.ThrowIfNull(token);
        var key = token.CopyKey();
        try { return Convert.ToHexString(HMACSHA256.HashData(key, BuildCanonicalSigningInput(response))).ToLowerInvariant(); }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    public static BridgeResponse Sign(BridgeSessionToken token, BridgeResponse response)
        => response with { Mac = ComputeMac(token, response) };

    public static bool TryVerify(BridgeResponse? response, BridgeSessionToken token, out string code)
    {
        ArgumentNullException.ThrowIfNull(token);
        if (response is null) { code = BridgeErrorCodes.MalformedFrame; return false; }
        if (response.Version != BridgeAbi.Version) { code = BridgeErrorCodes.VersionMismatch; return false; }
        if (!string.Equals(response.SessionId, token.SessionId, StringComparison.Ordinal)) { code = BridgeErrorCodes.Unauthorized; return false; }
        if (!BridgeRequestAuth.IsWireIdentifier(response.Nonce, 1, 64) || response.Sequence < 0 ||
            response.Payload is null || response.Code is null || response.Mac is null ||
            response.Mac.Length != BridgeAbi.MacBytes * 2)
        { code = BridgeErrorCodes.Unauthorized; return false; }
        byte[] provided;
        try { provided = Convert.FromHexString(response.Mac); }
        catch (FormatException) { code = BridgeErrorCodes.Unauthorized; return false; }
        if (provided.Length != BridgeAbi.MacBytes) { code = BridgeErrorCodes.Unauthorized; return false; }
        var key = token.CopyKey();
        try
        {
            var expected = HMACSHA256.HashData(key, BuildCanonicalSigningInput(response));
            if (expected.Length != BridgeAbi.MacBytes || !CryptographicOperations.FixedTimeEquals(expected, provided))
            { code = BridgeErrorCodes.Unauthorized; return false; }
        }
        finally { CryptographicOperations.ZeroMemory(key); }
        code = BridgeErrorCodes.Ok;
        return true;
    }

    private static void WriteUtf8Field(Stream stream, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, bytes.Length);
        stream.Write(length);
        stream.Write(bytes, 0, bytes.Length);
    }
}

/// <summary>
/// 合成命名管道服务器：仅当前 Windows 用户可连接（PipeOptions.CurrentUserOnly），管道名含 128-bit 随机段；
/// 每连接串行处理 GTB1 帧请求，Gate 认证/重放/白名单后把响应签名再写回。不是完整 G1 产品传输：
/// 没有内核连接方PID证明、没有独立每连接认证握手（依赖管道名+token MAC）、只支持本机单连接。
/// </summary>
public sealed class BridgePipeServer : IAsyncDisposable
{
    private readonly BridgeSessionToken _token;
    private readonly BridgeSessionGate _gate;
    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;
    private int _disposed;

    public string PipeName { get; }
    public BridgeSessionGate Gate => _gate;

    public BridgePipeServer(BridgeSessionToken token, BridgeSessionGate? gate = null)
    {
        _token = token ?? throw new ArgumentNullException(nameof(token));
        _gate = gate ?? new BridgeSessionGate(token);
        PipeName = "GTBox.Bridge." + token.SessionId + "." + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    }

    public void Start()
    {
        if (Interlocked.CompareExchange(ref _loop, Task.CompletedTask, null) != null) return;
        _loop = Task.Run(ListenLoopAsync);
    }

    private async Task ListenLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(
                    PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(_cts.Token).ConfigureAwait(false);
                await HandleConnectionAsync(server, _cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (IOException) { /* 客户端中断：继续等待下一个连接 */ }
            catch (UnauthorizedAccessException) { /* 其它用户被系统拒绝 */ }
            catch { }
        }
    }

    private async Task HandleConnectionAsync(NamedPipeServerStream stream, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            byte[]? frame;
            try { frame = await PipeFrame.ReadAsync(stream, ct).ConfigureAwait(false); }
            catch (EndOfStreamException) { return; }
            catch (InvalidDataException) { return; }
            if (frame is null) return;
            BridgeResponse response;
            if (!BridgeFrameCodec.TryDecode(frame, out var decoded, out _) || decoded!.Type != BridgeFrameType.Request)
            {
                // 帧本身不可信：不发未认证错误，直接断开；客户端自行处理 EOF。
                return;
            }
            if (!BridgeJson.TryDecodeRequest(decoded.Payload, out var request, out _))
            {
                response = _gate.Process(null);
                response = BridgeResponseAuth.Sign(_token, response);
            }
            else
            {
                response = BridgeResponseAuth.Sign(_token, _gate.Process(request));
            }
            try
            {
                var payload = BridgeJson.EncodeResponse(response);
                var outFrame = BridgeFrameCodec.Encode(BridgeFrameType.Response, payload);
                await PipeFrame.WriteAsync(stream, outFrame, ct).ConfigureAwait(false);
            }
            catch (IOException) { return; }
            catch (ObjectDisposedException) { return; }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        try { _cts.Cancel(); } catch { }
        var loop = _loop;
        if (loop is not null)
        {
            try { await Task.WhenAny(loop, Task.Delay(1500)).ConfigureAwait(false); } catch { }
        }
        _cts.Dispose();
    }
}

/// <summary>命名管道客户端：连接、发送 GTB1 请求帧、验证响应 HMAC；任何超时/坏帧/验签失败都抛明确异常或返回 false。</summary>
public sealed class BridgePipeClient : IAsyncDisposable
{
    private readonly BridgeSessionToken _token;
    private readonly int _timeoutMs;
    private NamedPipeClientStream? _pipe;
    public string PipeName { get; }

    public BridgePipeClient(string pipeName, BridgeSessionToken token, int timeoutMs = 3000)
    {
        PipeName = string.IsNullOrWhiteSpace(pipeName) ? throw new ArgumentException("pipeName 为空", nameof(pipeName)) : pipeName;
        _token = token ?? throw new ArgumentNullException(nameof(token));
        _timeoutMs = timeoutMs is >= 50 and <= 60000 ? timeoutMs : throw new ArgumentOutOfRangeException(nameof(timeoutMs));
    }

    public async Task ConnectAsync(CancellationToken ct = default)
    {
        var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(_timeoutMs);
            await pipe.ConnectAsync(timeout.Token).ConfigureAwait(false);
            _pipe = pipe;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            try { await pipe.DisposeAsync().ConfigureAwait(false); } catch { }
            throw new TimeoutException($"连接命名管道超时（{_timeoutMs} ms）。");
        }
        catch { try { await pipe.DisposeAsync().ConfigureAwait(false); } catch { } throw; }
    }

    public async Task<BridgeResponse> SendAsync(BridgeRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var pipe = _pipe ?? throw new InvalidOperationException("尚未连接命名管道。");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(_timeoutMs);
        try
        {
            var payload = BridgeJson.EncodeRequest(request);
            var frame = BridgeFrameCodec.Encode(BridgeFrameType.Request, payload);
            await PipeFrame.WriteAsync(pipe, frame, timeout.Token).ConfigureAwait(false);
            var raw = await PipeFrame.ReadAsync(pipe, timeout.Token).ConfigureAwait(false);
            if (raw is null) throw new EndOfStreamException("服务端已关闭命名管道。");
            if (!BridgeFrameCodec.TryDecode(raw, out var decoded, out var frameError) || decoded!.Type != BridgeFrameType.Response)
                throw new InvalidDataException("响应帧无效：" + (frameError ?? BridgeErrorCodes.MalformedFrame));
            if (!BridgeJson.TryDecodeResponse(decoded.Payload, out var response, out var jsonError))
                throw new InvalidDataException("响应 JSON 无效：" + (jsonError ?? BridgeErrorCodes.MalformedFrame));
            if (!BridgeResponseAuth.TryVerify(response, _token, out var authCode))
                throw new CryptographicException("响应 MAC 校验失败：" + authCode);
            return response;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"命名管道请求超时（{_timeoutMs} ms）。");
        }
    }

    public async ValueTask DisposeAsync()
    {
        var pipe = Interlocked.Exchange(ref _pipe, null);
        if (pipe is not null) { try { await pipe.DisposeAsync().ConfigureAwait(false); } catch { } }
    }
}

internal static class PipeFrame
{
    public static async Task WriteAsync(Stream stream, byte[] frame, CancellationToken ct)
    {
        await stream.WriteAsync(frame, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    public static async Task<byte[]?> ReadAsync(Stream stream, CancellationToken ct)
    {
        var header = new byte[BridgeAbi.FrameHeaderBytes];
        if (!await ReadExactAsync(stream, header, ct).ConfigureAwait(false)) return null;
        if (header[0] != (byte)'G' || header[1] != (byte)'T' || header[2] != (byte)'B' || header[3] != (byte)'1')
            throw new InvalidDataException("坏帧头魔数。");
        var length = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8, 4));
        if (length > BridgeAbi.MaxPayloadBytes) throw new InvalidDataException("帧 payload 超过上限。");
        var frame = new byte[BridgeAbi.FrameHeaderBytes + (int)length];
        header.CopyTo(frame, 0);
        if (length > 0)
        {
            if (!await ReadExactAsync(stream, frame.AsMemory(BridgeAbi.FrameHeaderBytes, (int)length), ct).ConfigureAwait(false))
                throw new EndOfStreamException("帧 payload 截断。");
        }
        return frame;
    }

    private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, CancellationToken ct)
        => await ReadExactAsync(stream, buffer.AsMemory(), ct).ConfigureAwait(false);

    private static async Task<bool> ReadExactAsync(Stream stream, Memory<byte> buffer, CancellationToken ct)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer[read..], ct).ConfigureAwait(false);
            if (n == 0) return false;
            read += n;
        }
        return true;
    }
}
