using System.Text.Json;
using System.Text.Json.Serialization;

namespace GTBox.Core.Injection;

/// <summary>G1 合成 TextBridge/CommandBridge v1 负载上限（不含真实引擎 Hook，仅协议/安全边界）。</summary>
public static class BridgeTextAbi
{
    public const string Protocol = "gtbox.bridge.v1.text";
    public const int MaxObjectIdChars = 128;
    public const int MaxTextChars = 1024;
    public const int MaxKindChars = 32;
    public const int MaxEventsPerCapture = 8;
    public const int MaxCommandNameChars = 64;
    public const int MaxCommandArgsChars = 512;
}

/// <summary>桥操作处理器结果：仅协议层校验/返回，不执行外部代码。</summary>
public readonly record struct BridgeOperationResult(bool Ok, string Code, string Payload)
{
    public static BridgeOperationResult Success(string payload) => new(true, BridgeErrorCodes.Ok, payload ?? "");
    public static BridgeOperationResult Failure(string code, string payload = "") => new(false, string.IsNullOrWhiteSpace(code) ? BridgeErrorCodes.Internal : code, payload ?? "");
}

public sealed record BridgeTextCaptureRequest
{
    [JsonPropertyName("max_events")] public int MaxEvents { get; init; } = BridgeTextAbi.MaxEventsPerCapture;
}

public sealed record BridgeTextEvent
{
    [JsonPropertyName("object_id")] public string ObjectId { get; init; } = "";
    [JsonPropertyName("text")] public string Text { get; init; } = "";
    [JsonPropertyName("kind")] public string Kind { get; init; } = "";
    [JsonPropertyName("generation")] public long Generation { get; init; }
    [JsonPropertyName("sequence")] public long Sequence { get; init; }
}

public sealed record BridgeTextCaptureResponse
{
    [JsonPropertyName("events")] public BridgeTextEvent[] Events { get; init; } = Array.Empty<BridgeTextEvent>();
    [JsonPropertyName("truncated")] public bool Truncated { get; init; }
}

public sealed record BridgeTextApplyRequest
{
    [JsonPropertyName("object_id")] public string ObjectId { get; init; } = "";
    [JsonPropertyName("text")] public string Text { get; init; } = "";
    [JsonPropertyName("generation")] public long Generation { get; init; }
}

public sealed record BridgeCommandRequest
{
    [JsonPropertyName("name")] public string Name { get; init; } = "";
    [JsonPropertyName("args")] public string Args { get; init; } = "";
}

/// <summary>
/// TextBridge/CommandBridge v1 的严格负载编解码与边界校验（合成协议层；没有引擎 Hook/真实文本抓取）。
/// 所有 JSON 根必须为对象，未知字段/重复键/注释/尾随逗号/超限拒绝；文本事件不含控制字符（NUL 等）。
/// </summary>
public static class BridgeTextProtocol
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

    public static string EncodeCaptureResponse(BridgeTextCaptureResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        var events = response.Events ?? Array.Empty<BridgeTextEvent>();
        if (events.Length > BridgeTextAbi.MaxEventsPerCapture) throw new ArgumentException("文本事件数超过协议上限。", nameof(response));
        foreach (var e in events)
        {
            ArgumentNullException.ThrowIfNull(e);
            if (!IsSafeObjectId(e.ObjectId)) throw new ArgumentException("object_id 非法。", nameof(response));
            if (!IsSafeText(e.Text, allowEmpty: false)) throw new ArgumentException("text 非法或超长。", nameof(response));
            if (!IsSafeKind(e.Kind)) throw new ArgumentException("kind 非法或超长。", nameof(response));
            if (e.Generation < 0 || e.Sequence < 0) throw new ArgumentException("generation/sequence 不能为负。", nameof(response));
        }
        return Encode(new BridgeTextCaptureResponse { Events = events, Truncated = response.Truncated });
    }

    public static bool TryParseCaptureResponse(string? payload, out BridgeTextCaptureResponse? response, out string code)
    {
        response = null;
        if (!TryDecode<BridgeTextCaptureResponse>(payload, out var decoded, out code)) return false;
        var events = decoded!.Events ?? Array.Empty<BridgeTextEvent>();
        if (events.Length > BridgeTextAbi.MaxEventsPerCapture ||
            events.Any(e => e is null || !IsSafeObjectId(e.ObjectId) || !IsSafeText(e.Text, allowEmpty: false) ||
                            !IsSafeKind(e.Kind) || e.Generation < 0 || e.Sequence < 0))
        {
            code = BridgeErrorCodes.MalformedPayload;
            return false;
        }
        response = decoded;
        code = BridgeErrorCodes.Ok;
        return true;
    }

    public static bool TryParseCaptureRequest(string? payload, out BridgeTextCaptureRequest? request, out string code)
    {
        request = null;
        if (string.IsNullOrWhiteSpace(payload))
        {
            request = new BridgeTextCaptureRequest();
            code = BridgeErrorCodes.Ok;
            return true;
        }
        if (!TryDecode<BridgeTextCaptureRequest>(payload, out var decoded, out code)) return false;
        if (decoded!.MaxEvents < 1 || decoded.MaxEvents > BridgeTextAbi.MaxEventsPerCapture)
        {
            code = BridgeErrorCodes.MalformedPayload;
            return false;
        }
        request = decoded;
        code = BridgeErrorCodes.Ok;
        return true;
    }

    public static string EncodeApplyRequest(BridgeTextApplyRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!IsSafeObjectId(request.ObjectId)) throw new ArgumentException("object_id 非法。", nameof(request));
        if (!IsSafeText(request.Text, allowEmpty: true)) throw new ArgumentException("text 非法或超长。", nameof(request));
        if (request.Generation < 0) throw new ArgumentException("generation 不能为负。", nameof(request));
        return Encode(request);
    }

    public static bool TryParseApplyRequest(string? payload, out BridgeTextApplyRequest? request, out string code)
    {
        request = null;
        if (!TryDecode<BridgeTextApplyRequest>(payload, out var decoded, out code)) return false;
        if (!IsSafeObjectId(decoded!.ObjectId) || !IsSafeText(decoded.Text, allowEmpty: true) || decoded.Generation < 0)
        {
            code = BridgeErrorCodes.MalformedPayload;
            return false;
        }
        request = decoded;
        code = BridgeErrorCodes.Ok;
        return true;
    }

    public static string EncodeCommandRequest(BridgeCommandRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!IsValidCommandName(request.Name)) throw new ArgumentException("command name 非法。", nameof(request));
        if (!IsSafeArgs(request.Args)) throw new ArgumentException("command args 非法或超长。", nameof(request));
        return Encode(request);
    }

    public static bool TryParseCommandRequest(string? payload, out BridgeCommandRequest? request, out string code)
    {
        request = null;
        if (!TryDecode<BridgeCommandRequest>(payload, out var decoded, out code)) return false;
        if (!IsValidCommandName(decoded!.Name) || !IsSafeArgs(decoded.Args))
        {
            code = BridgeErrorCodes.MalformedPayload;
            return false;
        }
        request = decoded;
        code = BridgeErrorCodes.Ok;
        return true;
    }

    public static bool IsValidCommandName(string? name) =>
        !string.IsNullOrEmpty(name) && name.Length <= BridgeTextAbi.MaxCommandNameChars &&
        name[0] is >= 'a' and <= 'z' &&
        name.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '.' or '-');

    private static bool IsSafeObjectId(string? value) =>
        !string.IsNullOrEmpty(value) && value.Length <= BridgeTextAbi.MaxObjectIdChars && !value.Any(char.IsControl);

    private static bool IsSafeText(string? value, bool allowEmpty) =>
        value is not null && (allowEmpty || value.Length > 0) && value.Length <= BridgeTextAbi.MaxTextChars && !value.Contains('\0');

    private static bool IsSafeKind(string? value) =>
        value is not null && value.Length <= BridgeTextAbi.MaxKindChars && !value.Any(char.IsControl);

    private static bool IsSafeArgs(string? value) =>
        value is not null && value.Length <= BridgeTextAbi.MaxCommandArgsChars && !value.Contains('\0');

    private static string Encode<T>(T value) where T : class
    {
        var json = JsonSerializer.Serialize(value, Options);
        if (json.Length > BridgeAbi.MaxPayloadCharacters) throw new ArgumentException("编码后的负载超过协议上限。", nameof(value));
        return json;
    }

    private static bool TryDecode<T>(string? json, out T? value, out string code) where T : class
    {
        value = null;
        if (string.IsNullOrEmpty(json)) { code = BridgeErrorCodes.MalformedPayload; return false; }
        if (json.Length > BridgeAbi.MaxPayloadCharacters) { code = BridgeErrorCodes.TooLarge; return false; }
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) { code = BridgeErrorCodes.MalformedPayload; return false; }
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in doc.RootElement.EnumerateObject())
                if (!names.Add(property.Name)) { code = BridgeErrorCodes.MalformedPayload; return false; }
            var decoded = JsonSerializer.Deserialize<T>(json, Options);
            if (decoded is null) { code = BridgeErrorCodes.MalformedPayload; return false; }
            value = decoded;
            code = BridgeErrorCodes.Ok;
            return true;
        }
        catch (JsonException) { code = BridgeErrorCodes.MalformedPayload; return false; }
        catch (ArgumentException) { code = BridgeErrorCodes.MalformedPayload; return false; }
        catch (NotSupportedException) { code = BridgeErrorCodes.MalformedPayload; return false; }
    }
}
