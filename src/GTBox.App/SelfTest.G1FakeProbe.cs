using System.IO;
using System.Buffers.Binary;
using System.Globalization;
using System.IO.Pipes;
using GTBox.Core.Injection;

// M4/Core Phase 2：测试用 C# 假探针（仅 selftest 使用；不加载 RGSS、不调用 RGSSEval、不启动游戏）。
namespace GTBox.App;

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

    // M3.5 主线程队列响应注入（均为一次性，可叠加；与 Fault 独立）：
    /// <summary>变更命令返回 busy，且不应用命令。</summary>
    public bool ReturnBusyOnce { get; set; }
    /// <summary>变更命令返回 timeout_not_started，且不应用命令。</summary>
    public bool ReturnTimeoutNotStartedOnce { get; set; }
    /// <summary>变更命令先应用，再返回 unknown（模拟已执行但结果未知）。</summary>
    public bool ReturnUnknownAfterApplyOnce { get; set; }
    /// <summary>state_read 返回 busy，不读取/不改变状态。</summary>
    public bool StateReadBusyOnce { get; set; }
}

/// <summary>
/// M3.2 测试用 C# 假探针：作为命名管道客户端连接宿主 BridgeOutboundPipeServer，按 M3 设计校验请求
/// （HMAC/时间窗/nonce 重放/seq 单调/操作与命令白名单），在内存模拟固定命令效果并签名响应。
/// 支持对 command 响应注入篡改/延迟，用于宿主导出负向测试；不加载 RGSS、不调用 RGSSEval、不启动游戏。
/// M3.5 另支持注入签名 busy/timeout_not_started/unknown-after-apply/state_read-busy 一次性响应，用于队列分类测试。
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
    private bool _busyInjected;
    private bool _timeoutNotStartedInjected;
    private bool _unknownAfterApplyInjected;
    private bool _stateReadBusyInjected;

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
        if (command.Kind != RgssG1CommandKind.StateRead)
        {
            // 以下注入均不应用命令，只返回签名响应（保留既有 ReturnUnknownOnce 语义）。
            if (_options.Fault == FakeProbeFault.ReturnUnknownOnce && !_unknownInjected)
            {
                _unknownInjected = true;
                return (Signed(Build(false, RgssG1ResponseCodes.Unknown, "")), false);
            }
            if (_options.ReturnBusyOnce && !_busyInjected)
            {
                _busyInjected = true;
                return (Signed(Build(false, RgssG1ResponseCodes.Busy, "")), false);
            }
            if (_options.ReturnTimeoutNotStartedOnce && !_timeoutNotStartedInjected)
            {
                _timeoutNotStartedInjected = true;
                return (Signed(Build(false, RgssG1ResponseCodes.TimeoutNotStarted, "")), false);
            }
        }
        else if (_options.StateReadBusyOnce && !_stateReadBusyInjected)
        {
            // state_read 返回 busy：不读取状态、不改变模拟状态。
            _stateReadBusyInjected = true;
            return (Signed(Build(false, RgssG1ResponseCodes.Busy, "")), false);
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
        if (_options.ReturnUnknownAfterApplyOnce && !_unknownAfterApplyInjected &&
            command.Kind != RgssG1CommandKind.StateRead)
        {
            // 命令已应用，再返回 unknown：调用方必须通过 state_read 才能确认副作用。
            _unknownAfterApplyInjected = true;
            return (Signed(Build(false, RgssG1ResponseCodes.Unknown, "")), true);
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
