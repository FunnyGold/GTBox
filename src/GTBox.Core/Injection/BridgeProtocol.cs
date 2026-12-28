using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GTBox.Core.Injection;

/// <summary>
/// G1 合成桥的纯托管协议地基：版本、限额、操作白名单、HMAC 首帧认证、受控内存重放缓存与数据帧。
/// 只处理内存数据；不套接字、不创建线程、不加载原生库、不接触任何真实进程。
/// </summary>
public static class BridgeAbi
{
    public const int Version = 1;

    /// <summary>一帧（16 字节头 + payload）的硬上限。</summary>
    public const int MaxFrameBytes = 16 * 1024;

    /// <summary>GTB1 帧头：magic(4) + version(1) + type(1) + flags(2) + length(4) + reserved(4)。</summary>
    public const int FrameHeaderBytes = 16;
    public const int MaxPayloadBytes = MaxFrameBytes - FrameHeaderBytes;

    /// <summary>单条请求/响应 JSON 的 UTF-8 上限；封帧后仍不超过 MaxFrameBytes。</summary>
    public const int MaxJsonBytes = MaxPayloadBytes;
    public const int MaxPayloadCharacters = 2048;

    public const int TokenKeyBytes = 32;
    public const int SessionIdBytes = 16;
    public const int NonceBytes = 16;
    public const int MacBytes = 32;
    public const int DefaultMaxReplayEntries = 4096;
    public const int MaxReplayEntriesLimit = 1_000_000;
}

/// <summary>G1 v1 操作：基础三种 + 合成 TextBridge/CommandBridge（需处理器与命令白名单，不含任意 eval/内存读写）。</summary>
public enum BridgeOperation
{
    Ping,
    Capabilities,
    Shutdown,
    CaptureText,
    ApplyText,
    Command,
}

public static class BridgeOperations
{
    public const string Ping = "ping";
    public const string Capabilities = "capabilities";
    public const string Shutdown = "shutdown";
    public const string CaptureText = "capture_text";
    public const string ApplyText = "apply_text";
    public const string Command = "command";

    public const string CapabilitiesJson =
        "{\"protocol\":\"gtbox.bridge.v1\",\"operations\":[\"ping\",\"capabilities\",\"shutdown\",\"capture_text\",\"apply_text\",\"command\"],\"text_protocol\":\"gtbox.bridge.v1.text\",\"command_policy\":\"allowlist\"}";

    public static IReadOnlyList<string> AllowedWireNames { get; } =
        Array.AsReadOnly(new[] { Ping, Capabilities, Shutdown, CaptureText, ApplyText, Command });

    public static string ToWire(BridgeOperation operation) => operation switch
    {
        BridgeOperation.Ping => Ping,
        BridgeOperation.Capabilities => Capabilities,
        BridgeOperation.Shutdown => Shutdown,
        BridgeOperation.CaptureText => CaptureText,
        BridgeOperation.ApplyText => ApplyText,
        BridgeOperation.Command => Command,
        _ => throw new ArgumentOutOfRangeException(nameof(operation), operation, "未知桥操作。"),
    };

    public static bool TryParseWire(string? wireName, out BridgeOperation operation)
    {
        switch (wireName)
        {
            case Ping:
                operation = BridgeOperation.Ping;
                return true;
            case Capabilities:
                operation = BridgeOperation.Capabilities;
                return true;
            case Shutdown:
                operation = BridgeOperation.Shutdown;
                return true;
            case CaptureText:
                operation = BridgeOperation.CaptureText;
                return true;
            case ApplyText:
                operation = BridgeOperation.ApplyText;
                return true;
            case Command:
                operation = BridgeOperation.Command;
                return true;
            default:
                operation = default;
                return false;
        }
    }
}

public static class BridgeErrorCodes
{
    public const string Ok = "ok";
    public const string Unauthorized = "unauthorized";
    public const string VersionMismatch = "version_mismatch";
    public const string UnsupportedOperation = "unsupported_operation";
    public const string Replay = "replay";
    public const string Expired = "expired";
    public const string MalformedFrame = "malformed_frame";
    public const string TooLarge = "too_large";
    public const string Quota = "quota";
    public const string Shutdown = "shutdown";
    public const string Internal = "internal";
    public const string MalformedPayload = "malformed_payload";
    public const string Forbidden = "forbidden";
}

/// <summary>
/// 每会话密钥：32 字节 CSPRNG。会话 ID 是公开的 16 字节随机十六进制串，不是凭据。
/// ToString/CopyKey 不暴露内部密钥；只有显式 CopyKey 才返回副本，供桥端或测试使用。
/// </summary>
public sealed class BridgeSessionToken
{
    private readonly byte[] _key;

    public string SessionId { get; }

    private BridgeSessionToken(string sessionId, byte[] key)
    {
        SessionId = sessionId;
        _key = key;
    }

    public static BridgeSessionToken Create()
    {
        var key = RandomNumberGenerator.GetBytes(BridgeAbi.TokenKeyBytes);
        var sessionId = Convert.ToHexString(RandomNumberGenerator.GetBytes(BridgeAbi.SessionIdBytes)).ToLowerInvariant();
        return new BridgeSessionToken(sessionId, key);
    }

    /// <summary>注入端持有原生桥侧密钥时重建同一会话。会话 ID/密钥格式不合法即抛出。</summary>
    public static BridgeSessionToken FromKey(string sessionId, ReadOnlySpan<byte> key)
    {
        if (!BridgeRequestAuth.IsWireIdentifier(sessionId, 1, 64))
            throw new ArgumentException("会话 ID 必须是 1..64 位 ASCII 标识符。", nameof(sessionId));
        if (key.Length != BridgeAbi.TokenKeyBytes)
            throw new ArgumentException($"会话密钥必须为 {BridgeAbi.TokenKeyBytes} 字节。", nameof(key));
        return new BridgeSessionToken(sessionId, key.ToArray());
    }

    /// <summary>返回密钥副本；调用方负责不记录、不落盘、用后清零。</summary>
    public byte[] CopyKey() => (byte[])_key.Clone();

    public override string ToString() => $"BridgeSessionToken(sessionId={SessionId}, key=已隐藏)";
}

public static class BridgeNonce
{
    /// <summary>16 字节 CSPRNG，十六进制 32 字符。</summary>
    public static string Create() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(BridgeAbi.NonceBytes)).ToLowerInvariant();
}

/// <summary>v1 请求线格式。v 缺失时为 0，不会默认成合法版本。</summary>
public sealed record BridgeRequest
{
    [JsonPropertyName("v")] public int Version { get; init; }
    [JsonPropertyName("sid")] public string SessionId { get; init; } = "";
    [JsonPropertyName("nonce")] public string Nonce { get; init; } = "";
    [JsonPropertyName("ts")] public long TimestampUnixMs { get; init; }
    [JsonPropertyName("seq")] public long Sequence { get; init; }
    [JsonPropertyName("op")] public string Operation { get; init; } = "";
    [JsonPropertyName("payload")] public string Payload { get; init; } = "";
    [JsonPropertyName("mac")] public string Mac { get; init; } = "";

    /// <summary>为常规操作签名：自动生成 nonce，并绑定会话、操作、payload、时间与序号。</summary>
    public static BridgeRequest CreateSigned(
        BridgeSessionToken token,
        BridgeOperation operation,
        string payload = "",
        long sequence = 1,
        long? timestampUnixMs = null,
        string? nonce = null)
    {
        ArgumentNullException.ThrowIfNull(token);
        return BridgeRequestAuth.Sign(
            token,
            token.SessionId,
            nonce ?? BridgeNonce.Create(),
            BridgeOperations.ToWire(operation),
            payload ?? "",
            timestampUnixMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            sequence);
    }
}

/// <summary>v1 响应线格式。可选的 mac 为响应 HMAC（新传输层使用 BridgeResponseAuth 签名/校验）；旧内存 Gate 直接返回的响应 mac 为空。</summary>
public sealed record BridgeResponse
{
    [JsonPropertyName("v")] public int Version { get; init; }
    [JsonPropertyName("sid")] public string SessionId { get; init; } = "";
    [JsonPropertyName("nonce")] public string Nonce { get; init; } = "";
    [JsonPropertyName("seq")] public long Sequence { get; init; }
    [JsonPropertyName("ok")] public bool Ok { get; init; }
    [JsonPropertyName("code")] public string Code { get; init; } = "";
    [JsonPropertyName("payload")] public string Payload { get; init; } = "";
    [JsonPropertyName("mac")] public string Mac { get; init; } = "";
}

/// <summary>
/// 首帧签名。口径是“规范域 + 有序字段”：
/// domain("gtbox.bridge.v1.request-auth\0") | len(sid)+sid | len(nonce)+nonce | len(op)+op |
/// len(payload)+payload | int64_be(ts) | int64_be(seq)。长度前缀避免分隔符注入/拼接歧义，使用 HMAC-SHA256。
/// </summary>
public static class BridgeRequestAuth
{
    private static readonly byte[] SigningDomain = Encoding.ASCII.GetBytes("gtbox.bridge.v1.request-auth\0");

    public static byte[] BuildCanonicalSigningInput(
        string sessionId,
        string nonce,
        string operation,
        string payload,
        long timestampUnixMs,
        long sequence)
    {
        ArgumentNullException.ThrowIfNull(sessionId);
        ArgumentNullException.ThrowIfNull(nonce);
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(payload);

        using var stream = new MemoryStream();
        stream.Write(SigningDomain, 0, SigningDomain.Length);
        WriteUtf8Field(stream, sessionId);
        WriteUtf8Field(stream, nonce);
        WriteUtf8Field(stream, operation);
        WriteUtf8Field(stream, payload);
        Span<byte> number = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(number, timestampUnixMs);
        stream.Write(number);
        BinaryPrimitives.WriteInt64BigEndian(number, sequence);
        stream.Write(number);
        return stream.ToArray();
    }

    public static string ComputeMac(
        BridgeSessionToken token,
        string sessionId,
        string nonce,
        string operation,
        string payload,
        long timestampUnixMs,
        long sequence)
    {
        ArgumentNullException.ThrowIfNull(token);
        var canonical = BuildCanonicalSigningInput(sessionId, nonce, operation, payload, timestampUnixMs, sequence);
        var mac = HMACSHA256.HashData(token.CopyKey(), canonical);
        return Convert.ToHexString(mac).ToLowerInvariant();
    }

    /// <summary>低层签名入口；允许传入受控测试用的操作名，验签阶段仍会执行白名单拒绝。</summary>
    public static BridgeRequest Sign(
        BridgeSessionToken token,
        string sessionId,
        string nonce,
        string operation,
        string payload,
        long timestampUnixMs,
        long sequence)
    {
        ArgumentNullException.ThrowIfNull(token);
        var mac = ComputeMac(token, sessionId, nonce, operation, payload, timestampUnixMs, sequence);
        return new BridgeRequest
        {
            Version = BridgeAbi.Version,
            SessionId = sessionId,
            Nonce = nonce,
            TimestampUnixMs = timestampUnixMs,
            Sequence = sequence,
            Operation = operation,
            Payload = payload,
            Mac = mac,
        };
    }

    /// <summary>无状态的版本/会话/格式/摘要/白名单校验；时间窗与单次 nonce 由 BridgeSessionGate 负责。</summary>
    public static bool TryVerify(BridgeRequest? request, BridgeSessionToken session, out string code)
    {
        ArgumentNullException.ThrowIfNull(session);
        return TryVerifyCore(request, session.SessionId, session.CopyKey(), out code);
    }

    internal static bool TryVerifyCore(BridgeRequest? request, string expectedSessionId, ReadOnlySpan<byte> key, out string code)
    {
        if (request is null)
        {
            code = BridgeErrorCodes.MalformedFrame;
            return false;
        }
        if (request.Version != BridgeAbi.Version)
        {
            code = BridgeErrorCodes.VersionMismatch;
            return false;
        }
        if (!string.Equals(request.SessionId, expectedSessionId, StringComparison.Ordinal))
        {
            code = BridgeErrorCodes.Unauthorized;
            return false;
        }
        if (!IsWireIdentifier(request.SessionId, 1, 64) ||
            !IsWireIdentifier(request.Nonce, BridgeAbi.NonceBytes * 2, BridgeAbi.NonceBytes * 4) ||
            !IsWireIdentifier(request.Operation, 1, 32) ||
            request.TimestampUnixMs <= 0 || request.Sequence < 0 || request.Payload is null)
        {
            code = BridgeErrorCodes.MalformedFrame;
            return false;
        }
        if (request.Payload.Length > BridgeAbi.MaxPayloadCharacters)
        {
            code = BridgeErrorCodes.TooLarge;
            return false;
        }
        if (!TryParseMac(request.Mac, out var providedMac))
        {
            code = BridgeErrorCodes.Unauthorized;
            return false;
        }

        var canonical = BuildCanonicalSigningInput(
            request.SessionId, request.Nonce, request.Operation, request.Payload,
            request.TimestampUnixMs, request.Sequence);
        var expectedMac = HMACSHA256.HashData(key, canonical);
        if (expectedMac.Length != BridgeAbi.MacBytes ||
            !CryptographicOperations.FixedTimeEquals(expectedMac, providedMac))
        {
            code = BridgeErrorCodes.Unauthorized;
            return false;
        }
        // 白名单放在认证之后：未持有会话密钥的请求不能借错误码探测服务端能力。
        if (!BridgeOperations.TryParseWire(request.Operation, out _))
        {
            code = BridgeErrorCodes.UnsupportedOperation;
            return false;
        }
        code = BridgeErrorCodes.Ok;
        return true;
    }

    internal static bool IsWireIdentifier(string? value, int minLength, int maxLength)
    {
        if (value is null || value.Length < minLength || value.Length > maxLength) return false;
        foreach (var ch in value)
        {
            var ascii = ch <= 0x7F &&
                ((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') ||
                 (ch >= '0' && ch <= '9') || ch == '-' || ch == '_');
            if (!ascii) return false;
        }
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

    private static bool TryParseMac(string? text, out byte[] mac)
    {
        mac = Array.Empty<byte>();
        if (text is null || text.Length != BridgeAbi.MacBytes * 2) return false;
        try
        {
            var parsed = Convert.FromHexString(text);
            if (parsed.Length != BridgeAbi.MacBytes) return false;
            mac = parsed;
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

/// <summary>
/// 纯内存会话闸门：先验 HMAC，再验时间窗，再查/记 nonce，最后只分发 ping/capabilities/shutdown。
/// 重放缓存有界；满额时失败关闭（不淘汰未过期 nonce）。缓存不持久化，进程重启/新会话不共享。
/// 系统时间大幅回拨或重启后同一 token 被复用不在本纯内存模块的保证范围内。
/// </summary>
public sealed class BridgeSessionGate
{
    private readonly byte[] _key;
    private readonly string _sessionId;
    private readonly Func<long> _utcNowMilliseconds;
    private readonly long _maxAgeMs;
    private readonly int _maxReplayEntries;
    private readonly Dictionary<string, long> _usedNonces = new(StringComparer.Ordinal);
    private readonly object _sync = new();
    private bool _shutdownRequested;
    private readonly Func<BridgeTextCaptureRequest, BridgeOperationResult>? _captureTextHandler;
    private readonly Func<BridgeTextApplyRequest, BridgeOperationResult>? _applyTextHandler;
    private readonly Func<BridgeCommandRequest, BridgeOperationResult>? _commandHandler;
    private readonly HashSet<string> _allowedCommands;
    private readonly BridgeCommandRules? _commandRules;
    private readonly Action<BridgeAuditRecord>? _auditSink;

    public BridgeSessionGate(
        BridgeSessionToken session,
        Func<long>? utcNowMilliseconds = null,
        TimeSpan? maxAge = null,
        int maxReplayEntries = BridgeAbi.DefaultMaxReplayEntries,
        Func<BridgeTextCaptureRequest, BridgeOperationResult>? captureTextHandler = null,
        Func<BridgeTextApplyRequest, BridgeOperationResult>? applyTextHandler = null,
        Func<BridgeCommandRequest, BridgeOperationResult>? commandHandler = null,
        IReadOnlyCollection<string>? allowedCommands = null,
        BridgeCommandRules? commandRules = null,
        Action<BridgeAuditRecord>? auditSink = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        var window = maxAge ?? TimeSpan.FromSeconds(30);
        _maxAgeMs = checked((long)window.TotalMilliseconds);
        if (_maxAgeMs <= 0 || _maxAgeMs > 24L * 60 * 60 * 1000)
            throw new ArgumentOutOfRangeException(nameof(maxAge), "认证时间窗必须在 (0, 24h] 内。");
        if (maxReplayEntries <= 0 || maxReplayEntries > BridgeAbi.MaxReplayEntriesLimit)
            throw new ArgumentOutOfRangeException(nameof(maxReplayEntries));

        _key = session.CopyKey();
        _sessionId = session.SessionId;
        _utcNowMilliseconds = utcNowMilliseconds ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        _maxReplayEntries = maxReplayEntries;
        _captureTextHandler = captureTextHandler;
        _applyTextHandler = applyTextHandler;
        _commandHandler = commandHandler;
        _commandRules = commandRules;
        _auditSink = auditSink;
        _allowedCommands = new HashSet<string>(StringComparer.Ordinal);
        if (allowedCommands is not null)
        {
            foreach (var name in allowedCommands)
            {
                if (!BridgeTextProtocol.IsValidCommandName(name))
                    throw new ArgumentException("允许的桥命令名不合法：" + name, nameof(allowedCommands));
                _allowedCommands.Add(name);
            }
        }
    }

    public bool ShutdownRequested
    {
        get { lock (_sync) return _shutdownRequested; }
    }

    public BridgeResponse Process(BridgeRequest? request)
    {
        BridgeResponse response;
        lock (_sync) { response = ProcessCore(request); }
        var sink = _auditSink;
        if (sink is not null)
        {
            try
            {
                sink(new BridgeAuditRecord
                {
                    TimestampUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                    Operation = request?.Operation ?? "",
                    Ok = response.Ok,
                    Code = response.Code,
                    Sequence = request?.Sequence ?? 0,
                    PayloadChars = request?.Payload.Length ?? 0,
                });
            }
            catch { }
        }
        return response;
    }

    private BridgeResponse ProcessCore(BridgeRequest? request)
    {
        {
            if (request is null) return Reject(null, BridgeErrorCodes.MalformedFrame);
            if (!BridgeRequestAuth.TryVerifyCore(request, _sessionId, _key, out var verifyCode))
                return Reject(request, verifyCode);

            long now;
            try
            {
                now = _utcNowMilliseconds();
            }
            catch (Exception)
            {
                return Reject(request, BridgeErrorCodes.Internal);
            }
            if (now <= 0) return Reject(request, BridgeErrorCodes.Internal);
            if (request.TimestampUnixMs < now - _maxAgeMs || request.TimestampUnixMs > now + _maxAgeMs)
                return Reject(request, BridgeErrorCodes.Expired);

            PruneExpiredNonces(now);
            if (_usedNonces.ContainsKey(request.Nonce))
                return Reject(request, BridgeErrorCodes.Replay);
            if (_shutdownRequested)
                return Reject(request, BridgeErrorCodes.Shutdown);
            if (!BridgeOperations.TryParseWire(request.Operation, out var operation))
                return Reject(request, BridgeErrorCodes.UnsupportedOperation);
            if (_usedNonces.Count >= _maxReplayEntries)
                return Reject(request, BridgeErrorCodes.Quota);

            // 先占用 nonce 再分发，避免在途并发重放；过期时刻等于该请求仍可通过时间窗的最后一毫秒。
            _usedNonces.Add(request.Nonce, request.TimestampUnixMs + _maxAgeMs);
            switch (operation)
            {
                case BridgeOperation.Ping:
                    return Accept(request, "pong");
                case BridgeOperation.Capabilities:
                    return Accept(request, BridgeOperations.CapabilitiesJson);
                case BridgeOperation.Shutdown:
                    _shutdownRequested = true;
                    return Accept(request, BridgeOperations.Shutdown);
                case BridgeOperation.CaptureText:
                    if (_captureTextHandler is null) return Reject(request, BridgeErrorCodes.UnsupportedOperation);
                    if (!BridgeTextProtocol.TryParseCaptureRequest(request.Payload, out var captureReq, out var captureCode))
                        return Reject(request, captureCode);
                    try { return Result(request, _captureTextHandler(captureReq!)); }
                    catch { return Reject(request, BridgeErrorCodes.Internal); }
                case BridgeOperation.ApplyText:
                    if (_applyTextHandler is null) return Reject(request, BridgeErrorCodes.UnsupportedOperation);
                    if (!BridgeTextProtocol.TryParseApplyRequest(request.Payload, out var applyReq, out var applyCode))
                        return Reject(request, applyCode);
                    try { return Result(request, _applyTextHandler(applyReq!)); }
                    catch { return Reject(request, BridgeErrorCodes.Internal); }
                case BridgeOperation.Command:
                    if (_commandHandler is null) return Reject(request, BridgeErrorCodes.UnsupportedOperation);
                    if (!BridgeTextProtocol.TryParseCommandRequest(request.Payload, out var cmdReq, out var cmdCode))
                        return Reject(request, cmdCode);
                    if (_commandRules is not null)
                    {
                        if (!_commandRules.TryGetEnabled(cmdReq!.Name, out var rule)) return Reject(request, BridgeErrorCodes.Forbidden);
                        if (cmdReq.Args.Length > rule.MaxArgsChars) return Reject(request, BridgeErrorCodes.Forbidden);
                    }
                    else if (!_allowedCommands.Contains(cmdReq!.Name)) return Reject(request, BridgeErrorCodes.Forbidden);
                    try { return Result(request, _commandHandler(cmdReq)); }
                    catch { return Reject(request, BridgeErrorCodes.Internal); }
                default:
                    return Reject(request, BridgeErrorCodes.UnsupportedOperation);
            }
        }
    }

    private BridgeResponse Result(BridgeRequest request, BridgeOperationResult result)
    {
        if (!result.Ok)
        {
            var code = string.IsNullOrWhiteSpace(result.Code) ? BridgeErrorCodes.Internal : result.Code;
            if (code.Length > 64 || code.Any(c => !(char.IsLetterOrDigit(c) || c == '_' || c == '.' || c == '-')))
                code = BridgeErrorCodes.Internal;
            return Reject(request, code);
        }
        var payload = result.Payload ?? "";
        if (payload.Length > BridgeAbi.MaxPayloadCharacters) return Reject(request, BridgeErrorCodes.TooLarge);
        return Accept(request, payload);
    }

    private void PruneExpiredNonces(long now)
    {
        List<string>? expired = null;
        foreach (var pair in _usedNonces)
        {
            // 只有 now > ts + maxAge 才过期；now == 过期时刻时该请求仍在时间窗内，必须继续拦截。
            if (pair.Value < now) (expired ??= new List<string>()).Add(pair.Key);
        }
        if (expired is null) return;
        foreach (var nonce in expired) _usedNonces.Remove(nonce);
    }

    private BridgeResponse Accept(BridgeRequest request, string payload) => new()
    {
        Version = BridgeAbi.Version,
        SessionId = _sessionId,
        Nonce = request.Nonce,
        Sequence = request.Sequence,
        Ok = true,
        Code = BridgeErrorCodes.Ok,
        Payload = payload,
    };

    private static BridgeResponse Reject(BridgeRequest? request, string code) => new()
    {
        Version = BridgeAbi.Version,
        SessionId = EchoBounded(request?.SessionId, 64),
        Nonce = EchoBounded(request?.Nonce, 64),
        Sequence = request?.Sequence ?? 0,
        Ok = false,
        Code = code,
        Payload = "",
    };

    // 拒绝响应不回显无限长字符串，确保错误响应本身也受协议上限约束。
    private static string EchoBounded(string? value, int maxLength) =>
        value is { Length: > 0 } && value.Length <= maxLength ? value : "";
}

/// <summary>严格 JSON 编解码：UTF-8 上限、根必须为对象、未知字段/重复键/注释/尾随逗号一律拒绝。</summary>
public static class BridgeJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        AllowTrailingCommas = false,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static byte[] EncodeRequest(BridgeRequest request) => Encode(request);

    public static byte[] EncodeResponse(BridgeResponse response) => Encode(response);

    public static bool TryDecodeRequest(
        ReadOnlySpan<byte> utf8,
        [NotNullWhen(true)] out BridgeRequest? request,
        [NotNullWhen(false)] out string? error) =>
        TryDecode(utf8, out request, out error);

    public static bool TryDecodeResponse(
        ReadOnlySpan<byte> utf8,
        [NotNullWhen(true)] out BridgeResponse? response,
        [NotNullWhen(false)] out string? error) =>
        TryDecode(utf8, out response, out error);

    private static byte[] Encode<T>(T value) where T : class
    {
        ArgumentNullException.ThrowIfNull(value);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, Options);
        if (bytes.Length > BridgeAbi.MaxJsonBytes)
            throw new ArgumentException("编码后的 JSON 超过协议上限。", nameof(value));
        return bytes;
    }

    private static bool TryDecode<T>(
        ReadOnlySpan<byte> utf8,
        [NotNullWhen(true)] out T? value,
        [NotNullWhen(false)] out string? error) where T : class
    {
        value = null;
        error = null;
        if (utf8.Length > BridgeAbi.MaxJsonBytes)
        {
            error = BridgeErrorCodes.TooLarge;
            return false;
        }
        if (utf8.IsEmpty)
        {
            error = BridgeErrorCodes.MalformedFrame;
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(utf8.ToArray());
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                error = BridgeErrorCodes.MalformedFrame;
                return false;
            }
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!names.Add(property.Name))
                {
                    error = BridgeErrorCodes.MalformedFrame;
                    return false;
                }
            }

            var decoded = JsonSerializer.Deserialize<T>(utf8, Options);
            if (decoded is null)
            {
                error = BridgeErrorCodes.MalformedFrame;
                return false;
            }
            value = decoded;
            return true;
        }
        catch (JsonException)
        {
            error = BridgeErrorCodes.MalformedFrame;
            return false;
        }
        catch (ArgumentException)
        {
            error = BridgeErrorCodes.MalformedFrame;
            return false;
        }
        catch (NotSupportedException)
        {
            error = BridgeErrorCodes.MalformedFrame;
            return false;
        }
    }
}

public enum BridgeFrameType : byte
{
    Request = 1,
    Response = 2,
}

public sealed record BridgeFrame(BridgeFrameType Type, byte[] Payload);

/// <summary>
/// GTB1 数据帧：magic 'G''T''B''1' | version=1 | type(1/2) | flags(uint16,必须0) |
/// payloadLength(uint32 LE) | reserved(uint32,必须0) | UTF-8 JSON payload。
/// 无隐式分帧/重组状态；调用方需自行在读满一帧前执行长度上限。这里只做编码与严格解码。
/// </summary>
public static class BridgeFrameCodec
{
    public static byte[] Encode(BridgeFrameType type, ReadOnlySpan<byte> payload)
    {
        if (type != BridgeFrameType.Request && type != BridgeFrameType.Response)
            throw new ArgumentOutOfRangeException(nameof(type));
        if (payload.Length > BridgeAbi.MaxPayloadBytes)
            throw new ArgumentException("数据帧 payload 超过协议上限。", nameof(payload));

        var frame = new byte[BridgeAbi.FrameHeaderBytes + payload.Length];
        frame[0] = (byte)'G';
        frame[1] = (byte)'T';
        frame[2] = (byte)'B';
        frame[3] = (byte)'1';
        frame[4] = (byte)BridgeAbi.Version;
        frame[5] = (byte)type;
        // 6..7 flags = 0, 12..15 reserved = 0（新数组已清零）。
        BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(8, 4), (uint)payload.Length);
        payload.CopyTo(frame.AsSpan(BridgeAbi.FrameHeaderBytes));
        return frame;
    }

    public static bool TryDecode(
        ReadOnlySpan<byte> frame,
        [NotNullWhen(true)] out BridgeFrame? decoded,
        [NotNullWhen(false)] out string? error)
    {
        decoded = null;
        error = null;
        if (frame.Length < BridgeAbi.FrameHeaderBytes)
        {
            error = BridgeErrorCodes.MalformedFrame;
            return false;
        }
        if (frame.Length > BridgeAbi.MaxFrameBytes)
        {
            error = BridgeErrorCodes.TooLarge;
            return false;
        }
        if (frame[0] != (byte)'G' || frame[1] != (byte)'T' || frame[2] != (byte)'B' || frame[3] != (byte)'1')
        {
            error = BridgeErrorCodes.MalformedFrame;
            return false;
        }
        if (frame[4] != (byte)BridgeAbi.Version)
        {
            error = BridgeErrorCodes.VersionMismatch;
            return false;
        }
        if (frame[5] != (byte)BridgeFrameType.Request && frame[5] != (byte)BridgeFrameType.Response)
        {
            error = BridgeErrorCodes.MalformedFrame;
            return false;
        }
        if (BinaryPrimitives.ReadUInt16LittleEndian(frame.Slice(6, 2)) != 0 ||
            BinaryPrimitives.ReadUInt32LittleEndian(frame.Slice(12, 4)) != 0)
        {
            error = BridgeErrorCodes.MalformedFrame;
            return false;
        }

        var length = BinaryPrimitives.ReadUInt32LittleEndian(frame.Slice(8, 4));
        if (length > (uint)BridgeAbi.MaxPayloadBytes)
        {
            error = BridgeErrorCodes.TooLarge;
            return false;
        }
        if (frame.Length != BridgeAbi.FrameHeaderBytes + (int)length)
        {
            error = BridgeErrorCodes.MalformedFrame;
            return false;
        }
        decoded = new BridgeFrame((BridgeFrameType)frame[5], frame.Slice(BridgeAbi.FrameHeaderBytes, (int)length).ToArray());
        return true;
    }
}
