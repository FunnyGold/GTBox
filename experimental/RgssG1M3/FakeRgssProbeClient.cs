using System.Buffers.Binary;
using System.Globalization;
using System.IO.Pipes;
using GTBox.Core.Injection;

namespace GTBox.Experimental.RgssG1M3;

public enum FakeProbeFault
{
    None,
    TamperMac,
    TamperNonceResign,
    TamperSeqResign,
    DelayResponse,
    ReturnUnknownOnce,
}

public sealed class FakeProbeOptions
{
    public FakeProbeFault Fault { get; set; } = FakeProbeFault.None;
    public int DelayMs { get; set; }
}

/// <summary>
/// M3.2 测试用 C# 假探针：作为命名管道客户端连接宿主 BridgeOutboundPipeServer，按 M3 设计校验请求
/// （HMAC/时间窗/nonce 重放/seq 单调/操作与命令白名单），在内存模拟固定命令效果并签名响应。
/// 支持对 command 响应注入篡改/延迟，用于宿主导出负向测试；不加载 RGSS、不调用 RGSSEval、不启动游戏。
/// </summary>
public sealed class FakeRgssProbeClient : IAsyncDisposable
{
    private readonly string _pipeName;
    private readonly BridgeSessionToken _token;
    private readonly int _connectTimeoutMs;
    private readonly FakeProbeOptions _options;
    private readonly CancellationTokenSource _cts = new();
    private readonly HashSet<string> _nonces = new(StringComparer.Ordinal);
    private NamedPipeClientStream? _pipe;
    private Task? _loopTask;
    private long _lastSeq;
    private int _commandRequests;
    private int _totalResponses;
    private int _disposed;
    private bool _unknownInjected;

    private int _gold;
    private bool _god, _wall, _noEncounter;
    private int _speed = 1;

    public int CommandRequests => Volatile.Read(ref _commandRequests);
    public int TotalResponses => Volatile.Read(ref _totalResponses);
    public long LastSeq => Volatile.Read(ref _lastSeq);

    public FakeRgssProbeClient(string pipeName, BridgeSessionToken token, FakeProbeOptions? options = null, int connectTimeoutMs = 3000)
    {
        _pipeName = string.IsNullOrWhiteSpace(pipeName) ? throw new ArgumentException("pipeName 为空", nameof(pipeName)) : pipeName;
        _token = token ?? throw new ArgumentNullException(nameof(token));
        _options = options ?? new FakeProbeOptions();
        _connectTimeoutMs = connectTimeoutMs;
    }

    public async Task StartAsync(CancellationToken ct = default)
    {
        if (Volatile.Read(ref _disposed) != 0) throw new ObjectDisposedException(nameof(FakeRgssProbeClient));
        if (_pipe is not null) throw new InvalidOperationException("FakeRgssProbeClient 已启动。");
        var pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        try { await pipe.ConnectAsync(_connectTimeoutMs, ct).ConfigureAwait(false); }
        catch { try { await pipe.DisposeAsync().ConfigureAwait(false); } catch { } throw; }
        _pipe = pipe;
        _loopTask = Task.Run(() => ServeLoopAsync(_cts.Token));
    }

    public RgssG1State SnapshotState()
    {
        var modified = RgssG1State.ComputeModified(_god, _wall, _noEncounter, _speed);
        return new RgssG1State
        {
            Ok = true, InGame = true, Gold = _gold, God = _god, Wall = _wall, NoEncounter = _noEncounter,
            Speed = _speed, MapId = 96, MapName = "D 标题", PlayerX = 1, PlayerY = 0,
            Modified = modified, ModifiedCount = modified, CheatModule = true,
        };
    }

    private async Task ServeLoopAsync(CancellationToken ct)
    {
        var pipe = _pipe!;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var header = new byte[BridgeAbi.FrameHeaderBytes];
                if (!await ReadExactAsync(pipe, header, ct).ConfigureAwait(false)) break;
                var length = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8, 4));
                if (length > BridgeAbi.MaxPayloadBytes) break;
                var frame = new byte[BridgeAbi.FrameHeaderBytes + (int)length];
                header.CopyTo(frame, 0);
                if (length > 0 && !await ReadExactAsync(pipe, frame.AsMemory(BridgeAbi.FrameHeaderBytes, (int)length), ct).ConfigureAwait(false)) break;
                if (!BridgeFrameCodec.TryDecode(frame, out var decoded, out _) || decoded is null || decoded.Type != BridgeFrameType.Request) break;
                if (!BridgeJson.TryDecodeRequest(decoded.Payload, out var request, out _) || request is null) break;
                var (response, applyFault) = HandleRequest(request);
                if (applyFault && _options.Fault == FakeProbeFault.DelayResponse)
                    await Task.Delay(Math.Max(1, _options.DelayMs), ct).ConfigureAwait(false);
                var responseJson = BridgeJson.EncodeResponse(response);
                var outFrame = BridgeFrameCodec.Encode(BridgeFrameType.Response, responseJson);
                Interlocked.Increment(ref _totalResponses);
                await pipe.WriteAsync(outFrame, ct).ConfigureAwait(false);
                await pipe.FlushAsync(ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
    }

    private (BridgeResponse Response, bool ApplyFault) HandleRequest(BridgeRequest req)
    {
        BridgeResponse Build(bool ok, string code, string payload) => new()
        {
            Version = 1, SessionId = _token.SessionId, Nonce = req.Nonce, Sequence = req.Sequence,
            Ok = ok, Code = code, Payload = payload,
        };
        BridgeResponse Signed(BridgeResponse r) => BridgeResponseAuth.Sign(_token, r);

        if (!BridgeRequestAuth.TryVerify(req, _token, out var verifyCode))
            return (Signed(Build(false, verifyCode, "")), false);
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (req.TimestampUnixMs < now - 30000 || req.TimestampUnixMs > now + 30000)
            return (Signed(Build(false, BridgeErrorCodes.Expired, "")), false);
        if (_nonces.Contains(req.Nonce) || req.Sequence <= _lastSeq)
            return (Signed(Build(false, BridgeErrorCodes.Replay, "")), false);
        if (_nonces.Count >= 4096)
            return (Signed(Build(false, BridgeErrorCodes.Quota, "")), false);
        _nonces.Add(req.Nonce);
        _lastSeq = req.Sequence;

        if (!BridgeOperations.TryParseWire(req.Operation, out var op))
            return (Signed(Build(false, BridgeErrorCodes.UnsupportedOperation, "")), false);
        if (op == BridgeOperation.Ping)
            return (Signed(Build(true, BridgeErrorCodes.Ok, "pong")), false);
        if (op == BridgeOperation.Capabilities)
            return (Signed(Build(true, BridgeErrorCodes.Ok, RgssG1Profile.BuildCapabilitiesJson())), false);
        if (op != BridgeOperation.Command)
            return (Signed(Build(false, BridgeErrorCodes.UnsupportedOperation, "")), false);
        if (!RgssG1Commands.TryParsePayload(req.Payload, out var command, out _, out var cmdCode))
            return (Signed(Build(false, cmdCode, "")), false);

        Interlocked.Increment(ref _commandRequests);
        if (_options.Fault == FakeProbeFault.ReturnUnknownOnce && !_unknownInjected &&
            command.Kind != RgssG1CommandKind.StateRead)
        {
            _unknownInjected = true;
            return (Signed(Build(false, "unknown", "")), false);
        }
        string resultPayload;
        switch (command.Kind)
        {
            case RgssG1CommandKind.GoldAdd10000:
                _gold += 10000;
                resultPayload = "ok";
                break;
            case RgssG1CommandKind.ToggleGod:
                _god = !_god;
                resultPayload = "ok";
                break;
            case RgssG1CommandKind.ToggleWall:
                _wall = !_wall;
                resultPayload = "ok";
                break;
            case RgssG1CommandKind.ToggleNoEncounter:
                _noEncounter = !_noEncounter;
                resultPayload = "ok";
                break;
            case RgssG1CommandKind.SpeedSet:
                _speed = int.Parse(command.Args, NumberStyles.Integer, CultureInfo.InvariantCulture);
                resultPayload = "ok";
                break;
            case RgssG1CommandKind.RestoreAll:
                _god = false; _wall = false; _noEncounter = false; _speed = 1;
                resultPayload = "ok";
                break;
            case RgssG1CommandKind.StateRead:
                resultPayload = SnapshotState().BuildJson();
                break;
            default:
                return (Signed(Build(false, BridgeErrorCodes.Forbidden, "")), false);
        }
        var signed = Signed(Build(true, BridgeErrorCodes.Ok, resultPayload));
        switch (_options.Fault)
        {
            case FakeProbeFault.TamperMac:
                return (signed with { Mac = FlipLastHex(signed.Mac) }, true);
            case FakeProbeFault.TamperNonceResign:
                return (Signed(signed with { Nonce = FlipLastHex(signed.Nonce) }), true);
            case FakeProbeFault.TamperSeqResign:
                return (Signed(signed with { Sequence = signed.Sequence + 1000 }), true);
            default:
                return (signed, true);
        }
    }

    private static string FlipLastHex(string hex)
    {
        if (string.IsNullOrEmpty(hex)) return hex;
        var chars = hex.ToCharArray();
        var last = chars[^1];
        chars[^1] = last == '0' ? '1' : '0';
        return new string(chars);
    }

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

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        try { _cts.Cancel(); } catch { }
        var pipe = _pipe;
        _pipe = null;
        if (pipe is not null) { try { await pipe.DisposeAsync().ConfigureAwait(false); } catch { } }
        var loop = _loopTask;
        if (loop is not null) { try { await Task.WhenAny(loop, Task.Delay(1000)).ConfigureAwait(false); } catch { } }
    }
}
