using System.Security.Cryptography;
using System.Text;
using GTBox.Core.Injection;

namespace GTBox.Experimental.RgssG1M3;

/// <summary>
/// M3.2 Host-Outbound 命令通道封装：维护会话 seq/nonce、构造签名请求、发送、验证响应 MAC 与
/// nonce/seq/sid/version 绑定；一次只允许一个 in-flight；超时/认证/管道/取消失败后 Faulted=true，
/// 不自动重试；变更命令结果为 unknown 时 Unknown=true，须先 state_read 成功核对才可继续变更。
/// M3.5：busy/timeout_not_started 是确定未执行的签名响应，原样返回且不置 Unknown/不自动重试；
/// state_read 收到 busy/timeout_not_started/unknown 时抛可显式重试的 RgssG1NotStartedException（不置 Faulted，Unknown 保持）。
/// 可选宿主审计 sink 记录 g1_* 事件（不写入 key/HMAC/nonce/payload/状态原文/地图名）。
/// </summary>
public sealed class RgssG1CommandChannel
{
    private readonly BridgeSessionToken _token;
    private readonly BridgeOutboundPipeServer _transport;
    private readonly IRgssG1AuditSink? _audit;
    private readonly SemaphoreSlim _inFlight = new(1, 1);
    private long _sequence;
    private bool _pingOk;
    private bool _capabilitiesOk;
    private int _disposed;

    public string PipeName => _transport.PipeName;
    public long Sequence => Interlocked.Read(ref _sequence);
    public bool Ready => !Faulted && Volatile.Read(ref _disposed) == 0 && _pingOk && _capabilitiesOk;
    public bool Faulted { get; private set; }
    public bool Unknown { get; private set; }
    public RgssG1Capabilities? Capabilities { get; private set; }

    public RgssG1CommandChannel(BridgeSessionToken token, BridgeOutboundPipeServer transport, IRgssG1AuditSink? audit = null)
    {
        _token = token ?? throw new ArgumentNullException(nameof(token));
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        if (!string.Equals(transport.SessionId, token.SessionId, StringComparison.Ordinal))
            throw new ArgumentException("通道 token 与传输会话不一致。", nameof(transport));
        _audit = audit;
    }

    public async Task WaitForConnectionAsync(CancellationToken ct = default)
    {
        await _transport.WaitForConnectionAsync(ct).ConfigureAwait(false);
        Audit("g1_attach", null, null, true, BridgeErrorCodes.Ok, "connected");
    }

    public async Task<BridgeResponse> PingAsync(CancellationToken ct = default)
    {
        var response = await SendAsync(BridgeOperation.Ping, "", ct).ConfigureAwait(false);
        if (!response.Ok || response.Code != BridgeErrorCodes.Ok || response.Payload != "pong")
            throw Fail(new InvalidDataException($"ping 响应不符合预期：ok={response.Ok} code={response.Code}"), "g1_ping", response.Sequence, response.Code);
        _pingOk = true;
        Audit("g1_ping", null, response.Sequence, true, response.Code, "ok");
        return response;
    }

    public async Task<RgssG1Capabilities> CapabilitiesAsync(CancellationToken ct = default)
    {
        if (!_pingOk || Faulted) throw new InvalidOperationException("必须先完成 ping 且会话未失败。");
        var response = await SendAsync(BridgeOperation.Capabilities, "", ct).ConfigureAwait(false);
        if (!response.Ok || response.Code != BridgeErrorCodes.Ok)
            throw Fail(new InvalidDataException($"capabilities 响应失败：ok={response.Ok} code={response.Code}"), "g1_capabilities", response.Sequence, response.Code);
        if (!RgssG1Profile.TryParseCapabilities(response.Payload, out var caps, out var error) || caps is null)
            throw Fail(new InvalidDataException("capabilities 子集非法：" + error), "g1_capabilities", response.Sequence, "malformed_payload");
        Capabilities = caps;
        _capabilitiesOk = true;
        Audit("g1_capabilities", null, response.Sequence, true, response.Code, "ok");
        return caps;
    }

    /// <summary>发送固定命令（已通过 M3 白名单校验）；返回原始签名响应，ok=false 的协议拒绝由调用方处理。</summary>
    public async Task<BridgeResponse> CommandAsync(string name, string args = "", CancellationToken ct = default)
    {
        var isStateRead = string.Equals(name, RgssG1Commands.StateRead, StringComparison.Ordinal);
        if (Unknown && !isStateRead)
            throw new InvalidOperationException("上次变更结果未知，必须先成功 state_read 核对。");
        if (!Ready) throw new InvalidOperationException("Ping+Capabilities 尚未成功或会话已失败，通道未就绪。");
        if (!RgssG1Commands.TryBuildPayload(name, args, out var payload, out var code))
            throw new ArgumentException($"命令/参数不在 M3 白名单内：{name}({args}) code={code}");
        var response = await SendAsync(BridgeOperation.Command, payload, ct).ConfigureAwait(false);
        // 仅 unknown 表示结果不确定；busy/timeout_not_started 是确定未执行，不置 Unknown，也不自动重试。
        if (!response.Ok && RgssG1ResponseCodes.IsUnknown(response.Code) && !isStateRead)
            Unknown = true;
        if (!isStateRead)
        {
            var result = response.Ok
                ? "ok"
                : RgssG1ResponseCodes.IsNotStarted(response.Code) ? "not_started" : "rejected";
            Audit("g1_action", name, response.Sequence, response.Ok, response.Code, result);
        }
        return response;
    }

    public async Task<RgssG1State> StateReadAsync(CancellationToken ct = default)
    {
        var response = await CommandAsync(RgssG1Commands.StateRead, "", ct).ConfigureAwait(false);
        if (!response.Ok || response.Code != BridgeErrorCodes.Ok)
        {
            // busy/timeout_not_started/unknown：可显式重试的签名响应，不调用 Fail()，不置 Faulted，也不自动重试；
            // Unknown 保持原值（只有成功 state_read 才清除）。
            if (!response.Ok && (RgssG1ResponseCodes.IsNotStarted(response.Code) || RgssG1ResponseCodes.IsUnknown(response.Code)))
            {
                var result = RgssG1ResponseCodes.IsUnknown(response.Code) ? "unknown" : "not_started";
                Audit("g1_state", RgssG1Commands.StateRead, response.Sequence, false, response.Code, result);
                throw new RgssG1NotStartedException(response.Code,
                    $"state_read 未完成，可显式重试：ok={response.Ok} code={response.Code}");
            }
            Audit("g1_state", RgssG1Commands.StateRead, response.Sequence, false, response.Code, "rejected");
            throw new InvalidDataException($"state_read 被拒绝：ok={response.Ok} code={response.Code}");
        }
        if (!RgssG1State.TryParseJson(response.Payload, out var state, out var error) || state is null)
            throw Fail(new InvalidDataException("state_read 返回非法：" + error), "g1_state", response.Sequence, "malformed_payload");
        Unknown = false;
        Audit("g1_state", RgssG1Commands.StateRead, response.Sequence, true, response.Code, "ok", RgssG1StateDigest.Compute(state));
        return state;
    }

    private async Task<BridgeResponse> SendAsync(BridgeOperation operation, string payload, CancellationToken ct)
    {
        if (Volatile.Read(ref _disposed) != 0) throw new ObjectDisposedException(nameof(RgssG1CommandChannel));
        if (Faulted) throw new InvalidOperationException("G1 会话已失败，需显式重建（不自动重试）。");
        if (operation is not (BridgeOperation.Ping or BridgeOperation.Capabilities or BridgeOperation.Command))
            throw new InvalidOperationException("M3 仅允许 ping/capabilities/command。");
        if (!await _inFlight.WaitAsync(0, ct).ConfigureAwait(false))
            throw new InvalidOperationException("已有在途 G1 请求，拒绝并发。");
        long seqForAudit = 0;
        try
        {
            if (Faulted || Volatile.Read(ref _disposed) != 0)
                throw new InvalidOperationException("G1 会话已失败或已释放，拒绝发送。");
            var seq = checked(++_sequence);
            seqForAudit = seq;
            var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            var request = BridgeRequest.CreateSigned(
                _token, operation, payload, seq, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), nonce);
            var response = await _transport.SendAsync(request, ct).ConfigureAwait(false);
            if (!RgssG1ResponseVerifier.TryVerifyForRequest(response, _token, request, out var verifyCode))
                throw new InvalidDataException("响应认证/请求绑定失败：" + verifyCode);
            if (Encoding.UTF8.GetByteCount(response.Payload) > RgssG1Capabilities.MaxPayloadChars)
                throw new InvalidDataException("响应 payload 超过 2048B 上限。");
            return response;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or EndOfStreamException or InvalidDataException
                                       or OperationCanceledException or ObjectDisposedException)
        {
            // 请求可能已经写入管道/执行：取消、传输关闭、超时、认证失败一律失败关闭，禁止复用失步管道。
            Faulted = true;
            if (operation == BridgeOperation.Command) Unknown = true;
            Audit("g1_fail", operation == BridgeOperation.Command ? "command" : operation.ToString().ToLowerInvariant(),
                seqForAudit == 0 ? null : seqForAudit, false, ex is InvalidDataException ? "invalid_data" : ex.GetType().Name, "fail", note: ex.GetType().Name);
            throw;
        }
        finally
        {
            _inFlight.Release();
        }
    }

    private Exception Fail(Exception ex, string kind, long? seq, string? code)
    {
        Faulted = true;
        Audit("g1_fail", kind, seq, false, code, "fail", note: ex.GetType().Name);
        return ex;
    }

    private void Audit(string kind, string? action, long? seq, bool ok, string? code, string result, string? stateDigest = null, string? note = null)
    {
        var sink = _audit;
        if (sink is null) return;
        try
        {
            sink.Write(new RgssG1AuditEvent
            {
                SessionId = _token.SessionId, Kind = kind, Action = action, Seq = seq, Ok = ok, Code = code,
                Result = result, StateDigest = stateDigest, Note = note,
            });
        }
        catch { /* 审计失败不得影响会话路径 */ }
    }

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return ValueTask.CompletedTask;
        Audit("g1_stop", null, null, true, BridgeErrorCodes.Ok, "disposed");
        // 不 Dispose SemaphoreSlim：在途请求 finally 仍会 Release；释放后置 disposed 已拒绝新请求。
        return ValueTask.CompletedTask;
    }
}
