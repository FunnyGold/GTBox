using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Injection;

namespace GTBox.Experimental.RgssG1M3;

/// <summary>
/// M3.5 实验宿主响应码：主线程队列对“确定未执行/结果未知”的签名响应分类。
/// 仅实验项目使用，不修改产品 Core 的 BridgeErrorCodes。
/// </summary>
public static class RgssG1ResponseCodes
{
    /// <summary>槽位忙或投递失败：确定未执行，可显式重试（不置 Unknown）。</summary>
    public const string Busy = "busy";
    /// <summary>投递后 1000ms 内 UI 未取走：确定未执行，可显式重试（不置 Unknown）。</summary>
    public const string TimeoutNotStarted = "timeout_not_started";
    /// <summary>UI 已取走但 5000ms 内未完成：可能已执行/将执行，置 Unknown，禁止变更，须先成功 state_read。</summary>
    public const string Unknown = "unknown";

    /// <summary>是否为“确定未执行、可显式重试”的响应码。</summary>
    public static bool IsNotStarted(string? code) =>
        string.Equals(code, Busy, StringComparison.Ordinal) ||
        string.Equals(code, TimeoutNotStarted, StringComparison.Ordinal);

    /// <summary>是否为“结果未知、须先成功 state_read 核对”的响应码。</summary>
    public static bool IsUnknown(string? code) =>
        string.Equals(code, Unknown, StringComparison.Ordinal);
}

/// <summary>
/// M3.5 可显式重试的协议响应异常：state_read 收到非 ok 且 code 为 busy/timeout_not_started/unknown 时抛出。
/// busy/timeout_not_started 表示确定未执行；unknown 表示结果未确认（state_read 本身只读，可显式重试；
/// 变更命令在 Unknown 清除前仍被门禁拒绝）。该异常不置 Faulted，也不触发自动重试；
/// 具体响应码见 ResponseCode，调用方据此决定是否显式重试。
/// </summary>
public sealed class RgssG1NotStartedException : Exception
{
    public RgssG1NotStartedException(string responseCode, string message) : base(message)
    {
        ResponseCode = responseCode;
    }

    /// <summary>原始签名响应 code：busy / timeout_not_started / unknown。</summary>
    public string ResponseCode { get; }

    /// <summary>true 表示确定未执行（busy/timeout_not_started）；false 表示结果未知（unknown）。</summary>
    public bool IsNotStarted => RgssG1ResponseCodes.IsNotStarted(ResponseCode);

    /// <summary>true 表示结果未知（unknown），需成功 state_read 核对后才能继续变更。</summary>
    public bool IsUnknown => RgssG1ResponseCodes.IsUnknown(ResponseCode);
}

/// <summary>M3.1 纯模型：RGSS G1 固定命令白名单（不接受调用方 Ruby/路径/任意参数）。</summary>
public enum RgssG1CommandKind
{
    GoldAdd10000,
    ToggleGod,
    ToggleWall,
    ToggleNoEncounter,
    SpeedSet,
    RestoreAll,
    StateRead,
}

public readonly record struct RgssG1Command(RgssG1CommandKind Kind, string Name, string Args);

public static class RgssG1Commands
{
    public const string GoldAdd10000 = "gold_add_10000";
    public const string ToggleGod = "toggle_god";
    public const string ToggleWall = "toggle_wall";
    public const string ToggleNoEncounter = "toggle_no_encounter";
    public const string SpeedSet = "speed_set";
    public const string RestoreAll = "restore_all";
    public const string StateRead = "state_read";

    public static readonly IReadOnlyList<string> All = new[]
    {
        GoldAdd10000, ToggleGod, ToggleWall, ToggleNoEncounter, SpeedSet, RestoreAll, StateRead,
    };

    public static readonly IReadOnlyList<string> SpeedSetArgs = new[] { "2", "4" };

    /// <summary>严格校验 name/args（M3 冻结口径：speed_set 仅 "2"/"4"；其余命令 args 必须为空）。</summary>
    public static bool TryValidate(string? name, string? args, out RgssG1Command command, out string code)
    {
        command = default;
        code = BridgeErrorCodes.Forbidden;
        var a = args ?? "";
        switch (name)
        {
            case GoldAdd10000:
                if (a.Length != 0) return false;
                command = new(RgssG1CommandKind.GoldAdd10000, GoldAdd10000, "");
                code = BridgeErrorCodes.Ok;
                return true;
            case ToggleGod:
                if (a.Length != 0) return false;
                command = new(RgssG1CommandKind.ToggleGod, ToggleGod, "");
                code = BridgeErrorCodes.Ok;
                return true;
            case ToggleWall:
                if (a.Length != 0) return false;
                command = new(RgssG1CommandKind.ToggleWall, ToggleWall, "");
                code = BridgeErrorCodes.Ok;
                return true;
            case ToggleNoEncounter:
                if (a.Length != 0) return false;
                command = new(RgssG1CommandKind.ToggleNoEncounter, ToggleNoEncounter, "");
                code = BridgeErrorCodes.Ok;
                return true;
            case RestoreAll:
                if (a.Length != 0) return false;
                command = new(RgssG1CommandKind.RestoreAll, RestoreAll, "");
                code = BridgeErrorCodes.Ok;
                return true;
            case StateRead:
                if (a.Length != 0) return false;
                command = new(RgssG1CommandKind.StateRead, StateRead, "");
                code = BridgeErrorCodes.Ok;
                return true;
            case SpeedSet:
                if (a == "2" || a == "4")
                {
                    command = new(RgssG1CommandKind.SpeedSet, SpeedSet, a);
                    code = BridgeErrorCodes.Ok;
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    /// <summary>宿主侧构造 command payload（BridgeTextProtocol 严格 JSON，只有 name/args 两字段）。</summary>
    public static bool TryBuildPayload(string? name, string? args, out string payload, out string code)
    {
        payload = "";
        if (!TryValidate(name, args, out _, out code)) return false;
        payload = BridgeTextProtocol.EncodeCommandRequest(new BridgeCommandRequest { Name = name!, Args = args ?? "" });
        return true;
    }

    /// <summary>严格解析 command payload 并做 M3 白名单校验；非法 JSON/未知字段/非法命令名返回对应 code。</summary>
    public static bool TryParsePayload(string? payload, out RgssG1Command command, out BridgeCommandRequest? request, out string code)
    {
        command = default;
        request = null;
        if (!BridgeTextProtocol.TryParseCommandRequest(payload, out var req, out code) || req is null)
            return false;
        if (!TryValidate(req.Name, req.Args, out command, out var validateCode))
        {
            code = validateCode;
            return false;
        }
        request = req;
        return true;
    }
}

/// <summary>M3.1 纯模型：RGSS 探针 state_read 返回 schema（严格字段、类型、范围与 modified 一致性）。</summary>
public sealed class RgssG1State
{
    public const string StateSchema = "gtbox.rgss.state.v1";
    public const int MaxJsonBytes = 2048;
    public const int MaxMapNameUtf8Bytes = 512;

    public string Schema { get; init; } = StateSchema;
    public bool Ok { get; init; } = true;
    public bool InGame { get; init; }
    public int Gold { get; init; }
    public bool God { get; init; }
    public bool Wall { get; init; }
    public bool NoEncounter { get; init; }
    public int Speed { get; init; } = 1;
    public int MapId { get; init; }
    public string MapName { get; init; } = "";
    public int PlayerX { get; init; } = -1;
    public int PlayerY { get; init; } = -1;
    public int Modified { get; init; }
    public int ModifiedCount { get; init; }
    public bool CheatModule { get; init; } = true;

    public static int ComputeModified(bool god, bool wall, bool noEncounter, int speed) =>
        (god ? 1 : 0) + (wall ? 1 : 0) + (noEncounter ? 1 : 0) + (speed > 1 ? 1 : 0);

    public string BuildJson()
    {
        var values = new
        {
            schema = StateSchema,
            ok = Ok,
            inGame = InGame,
            gold = Gold,
            god = God,
            wall = Wall,
            noEncounter = NoEncounter,
            speed = Speed,
            mapId = MapId,
            mapName = MapName,
            playerX = PlayerX,
            playerY = PlayerY,
            modified = Modified,
            modifiedCount = ModifiedCount,
            cheatModule = CheatModule,
        };
        return JsonSerializer.Serialize(values, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    private static readonly string[] ExpectedFields =
    {
        "schema", "ok", "inGame", "gold", "god", "wall", "noEncounter", "speed", "mapId",
        "mapName", "playerX", "playerY", "modified", "modifiedCount", "cheatModule",
    };

    private static bool TryGetBool(Dictionary<string, JsonElement> p, string name, out bool value)
    {
        value = false;
        if (!p.TryGetValue(name, out var e) || (e.ValueKind != JsonValueKind.True && e.ValueKind != JsonValueKind.False)) return false;
        value = e.GetBoolean();
        return true;
    }

    private static bool TryGetInt(Dictionary<string, JsonElement> p, string name, out int value)
    {
        value = 0;
        return p.TryGetValue(name, out var e) && e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out value);
    }

    public static bool TryParseJson(string? json, out RgssG1State? state, out string error)
    {
        state = null;
        error = "";
        if (string.IsNullOrWhiteSpace(json)) { error = "state_empty"; return false; }
        if (Encoding.UTF8.GetByteCount(json) > MaxJsonBytes) { error = "state_too_large"; return false; }
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 8,
            });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) { error = "state_root_not_object"; return false; }
            var p = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var prop in root.EnumerateObject())
            {
                if (!p.TryAdd(prop.Name, prop.Value)) { error = "state_duplicate_field"; return false; }
            }
            if (p.Count != ExpectedFields.Length || ExpectedFields.Any(f => !p.ContainsKey(f)))
            {
                error = "state_fields_mismatch";
                return false;
            }
            if (!p.TryGetValue("schema", out var schemaEl) || schemaEl.ValueKind != JsonValueKind.String || schemaEl.GetString() != StateSchema)
            {
                error = "state_schema_mismatch";
                return false;
            }
            if (!TryGetBool(p, "ok", out var ok) || !ok) { error = "state_not_ok"; return false; }
            if (!TryGetBool(p, "inGame", out var inGame)) { error = "state_bad_inGame"; return false; }
            if (!TryGetInt(p, "gold", out var gold) || gold < 0) { error = "state_bad_gold"; return false; }
            if (!TryGetBool(p, "god", out var god)) { error = "state_bad_god"; return false; }
            if (!TryGetBool(p, "wall", out var wall)) { error = "state_bad_wall"; return false; }
            if (!TryGetBool(p, "noEncounter", out var noEncounter)) { error = "state_bad_noEncounter"; return false; }
            if (!TryGetInt(p, "speed", out var speed) || speed < 1 || speed > 4) { error = "state_bad_speed"; return false; }
            if (!TryGetInt(p, "mapId", out var mapId) || mapId < 0) { error = "state_bad_mapId"; return false; }
            if (!p.TryGetValue("mapName", out var mapNameEl) || mapNameEl.ValueKind != JsonValueKind.String)
            {
                error = "state_bad_mapName";
                return false;
            }
            var mapName = mapNameEl.GetString() ?? "";
            if (mapName.Any(char.IsControl) || Encoding.UTF8.GetByteCount(mapName) > MaxMapNameUtf8Bytes)
            {
                error = "state_bad_mapName";
                return false;
            }
            if (!TryGetInt(p, "playerX", out var playerX) || playerX < -1) { error = "state_bad_playerX"; return false; }
            if (!TryGetInt(p, "playerY", out var playerY) || playerY < -1) { error = "state_bad_playerY"; return false; }
            if (!TryGetInt(p, "modified", out var modified) || modified < 0 || modified > 4) { error = "state_bad_modified"; return false; }
            if (!TryGetInt(p, "modifiedCount", out var modifiedCount) || modifiedCount < 0 || modifiedCount > 4) { error = "state_bad_modifiedCount"; return false; }
            if (modified != modifiedCount) { error = "state_modified_mismatch"; return false; }
            if (!TryGetBool(p, "cheatModule", out var cheatModule)) { error = "state_bad_cheatModule"; return false; }
            var expected = ComputeModified(god, wall, noEncounter, speed);
            if (modified != expected) { error = "state_modified_inconsistent"; return false; }
            state = new RgssG1State
            {
                Ok = true, InGame = inGame, Gold = gold, God = god, Wall = wall, NoEncounter = noEncounter,
                Speed = speed, MapId = mapId, MapName = mapName, PlayerX = playerX, PlayerY = playerY,
                Modified = modified, ModifiedCount = modifiedCount, CheatModule = cheatModule,
            };
            return true;
        }
        catch (JsonException) { error = "state_json_invalid"; return false; }
    }
}

/// <summary>M3.1 纯模型：探针 capabilities 子集（不得宣称 capture/apply/shutdown/任意 eval/内存读写）。</summary>
public sealed class RgssG1Capabilities
{
    public const string Protocol = "gtbox.bridge.v1";
    public const string ProfileName = "rgss.vxace";
    public const int ProfileVersion = 1;
    public const string AuditMode = "host";
    public const int MaxFrameBytes = 16384;
    public const int MaxPayloadChars = 2048;
    public const int MaxInFlight = 1;
    public const int EvalTimeoutMs = 5000;

    public string ProtocolValue { get; init; } = Protocol;
    public string Profile { get; init; } = ProfileName;
    public int ProfileVersionValue { get; init; } = ProfileVersion;
    public string[] Operations { get; init; } = Array.Empty<string>();
    public string[] Commands { get; init; } = Array.Empty<string>();
    public string[] SpeedSetArgs { get; init; } = Array.Empty<string>();
    public string StateSchema { get; init; } = RgssG1State.StateSchema;
    public int MaxFrameBytesValue { get; init; } = MaxFrameBytes;
    public int MaxPayloadCharsValue { get; init; } = MaxPayloadChars;
    public int MaxInFlightValue { get; init; } = MaxInFlight;
    public int EvalTimeoutMsValue { get; init; } = EvalTimeoutMs;
    public string Audit { get; init; } = AuditMode;
    public string[] NotSupported { get; init; } = Array.Empty<string>();
}

public static class RgssG1Profile
{
    public static readonly string[] SupportedOperations = { "ping", "capabilities", "command" };
    public static readonly string[] SupportedNotSupported =
    {
        "capture_text", "apply_text", "shutdown", "arbitrary_eval", "memory_read_write",
    };

    private static readonly string[] ExpectedFields =
    {
        "protocol", "profile", "profile_version", "operations", "commands", "speed_set_args",
        "state_schema", "max_frame_bytes", "max_payload_chars", "max_in_flight", "eval_timeout_ms",
        "audit", "not_supported",
    };

    public static string BuildCapabilitiesJson()
    {
        var values = new
        {
            protocol = RgssG1Capabilities.Protocol,
            profile = RgssG1Capabilities.ProfileName,
            profile_version = RgssG1Capabilities.ProfileVersion,
            operations = SupportedOperations,
            commands = RgssG1Commands.All,
            speed_set_args = RgssG1Commands.SpeedSetArgs,
            state_schema = RgssG1State.StateSchema,
            max_frame_bytes = RgssG1Capabilities.MaxFrameBytes,
            max_payload_chars = RgssG1Capabilities.MaxPayloadChars,
            max_in_flight = RgssG1Capabilities.MaxInFlight,
            eval_timeout_ms = RgssG1Capabilities.EvalTimeoutMs,
            audit = RgssG1Capabilities.AuditMode,
            not_supported = SupportedNotSupported,
        };
        return JsonSerializer.Serialize(values, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    private static bool TryGetString(Dictionary<string, JsonElement> p, string name, out string value)
    {
        value = "";
        if (!p.TryGetValue(name, out var e) || e.ValueKind != JsonValueKind.String) return false;
        value = e.GetString() ?? "";
        return true;
    }

    private static bool TryGetInt(Dictionary<string, JsonElement> p, string name, out int value)
    {
        value = 0;
        return p.TryGetValue(name, out var e) && e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out value);
    }

    private static bool TryGetStringArray(Dictionary<string, JsonElement> p, string name, out string[] value)
    {
        value = Array.Empty<string>();
        if (!p.TryGetValue(name, out var e) || e.ValueKind != JsonValueKind.Array) return false;
        var list = new List<string>();
        foreach (var item in e.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String) return false;
            list.Add(item.GetString() ?? "");
        }
        if (list.Count != list.Distinct(StringComparer.Ordinal).Count()) return false;
        value = list.ToArray();
        return true;
    }

    public static bool TryParseCapabilities(string? json, out RgssG1Capabilities? caps, out string error)
    {
        caps = null;
        error = "";
        if (string.IsNullOrWhiteSpace(json)) { error = "caps_empty"; return false; }
        if (Encoding.UTF8.GetByteCount(json) > 2048) { error = "caps_too_large"; return false; }
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 8,
            });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) { error = "caps_root_not_object"; return false; }
            var p = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var prop in root.EnumerateObject())
            {
                if (!p.TryAdd(prop.Name, prop.Value)) { error = "caps_duplicate_field"; return false; }
            }
            if (p.Count != ExpectedFields.Length || ExpectedFields.Any(f => !p.ContainsKey(f))) { error = "caps_fields_mismatch"; return false; }
            if (!TryGetString(p, "protocol", out var protocol) || protocol != RgssG1Capabilities.Protocol) { error = "caps_bad_protocol"; return false; }
            if (!TryGetString(p, "profile", out var profile) || profile != RgssG1Capabilities.ProfileName) { error = "caps_bad_profile"; return false; }
            if (!TryGetInt(p, "profile_version", out var profileVersion) || profileVersion != RgssG1Capabilities.ProfileVersion) { error = "caps_bad_profile_version"; return false; }
            if (!TryGetStringArray(p, "operations", out var operations) ||
                !operations.ToHashSet(StringComparer.Ordinal).SetEquals(SupportedOperations)) { error = "caps_bad_operations"; return false; }
            if (!TryGetStringArray(p, "commands", out var commands) ||
                !commands.ToHashSet(StringComparer.Ordinal).SetEquals(RgssG1Commands.All)) { error = "caps_bad_commands"; return false; }
            if (!TryGetStringArray(p, "speed_set_args", out var speedArgs) ||
                !speedArgs.ToHashSet(StringComparer.Ordinal).SetEquals(RgssG1Commands.SpeedSetArgs)) { error = "caps_bad_speed_args"; return false; }
            if (!TryGetString(p, "state_schema", out var stateSchema) || stateSchema != RgssG1State.StateSchema) { error = "caps_bad_state_schema"; return false; }
            if (!TryGetInt(p, "max_frame_bytes", out var maxFrame) || maxFrame != RgssG1Capabilities.MaxFrameBytes) { error = "caps_bad_max_frame"; return false; }
            if (!TryGetInt(p, "max_payload_chars", out var maxPayload) || maxPayload != RgssG1Capabilities.MaxPayloadChars) { error = "caps_bad_max_payload"; return false; }
            if (!TryGetInt(p, "max_in_flight", out var maxInFlight) || maxInFlight != RgssG1Capabilities.MaxInFlight) { error = "caps_bad_max_in_flight"; return false; }
            if (!TryGetInt(p, "eval_timeout_ms", out var evalTimeout) || evalTimeout < 100 || evalTimeout > 30000) { error = "caps_bad_eval_timeout"; return false; }
            if (!TryGetString(p, "audit", out var audit) || audit != RgssG1Capabilities.AuditMode) { error = "caps_bad_audit"; return false; }
            if (!TryGetStringArray(p, "not_supported", out var notSupported) ||
                !notSupported.ToHashSet(StringComparer.Ordinal).SetEquals(SupportedNotSupported)) { error = "caps_bad_not_supported"; return false; }
            caps = new RgssG1Capabilities
            {
                Operations = operations, Commands = commands, SpeedSetArgs = speedArgs,
                StateSchema = stateSchema, EvalTimeoutMsValue = evalTimeout, NotSupported = notSupported,
            };
            return true;
        }
        catch (JsonException) { error = "caps_json_invalid"; return false; }
    }
}

/// <summary>M3.1 状态到既有 RgssAudit.StateDigest 口径的映射（只生成哈希，不落盘状态原文/地图名）。</summary>
public static class RgssG1StateDigest
{
    public static RuntimeModifierState ToRuntimeModifierState(RgssG1State state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new RuntimeModifierState
        {
            Ok = state.Ok,
            IsRgss = true,
            InGame = state.InGame,
            Gold = state.Gold,
            God = state.God,
            Wall = state.Wall,
            NoEncounter = state.NoEncounter,
            Speed = state.Speed,
            GameSpeed = state.Speed,
            MapId = state.MapId,
            MapName = state.MapName,
            PlayerX = state.PlayerX,
            PlayerY = state.PlayerY,
            ModifiedCount = state.ModifiedCount,
        };
    }

    public static string Compute(RgssG1State state) => RgssAudit.StateDigest(ToRuntimeModifierState(state));
}

/// <summary>M3 宿主响应绑定：MAC 验证必须叠加 nonce/seq/sid/version 与具体请求一致（补齐 BridgeResponseAuth.TryVerify 的缺口）。</summary>
public static class RgssG1ResponseVerifier
{
    public static bool TryVerifyForRequest(BridgeResponse? response, BridgeSessionToken token, BridgeRequest? request, out string code)
    {
        code = BridgeErrorCodes.MalformedFrame;
        if (response is null || request is null || token is null) return false;
        if (!BridgeResponseAuth.TryVerify(response, token, out code)) return false;
        if (response.Version != 1 ||
            !string.Equals(response.SessionId, token.SessionId, StringComparison.Ordinal) ||
            !string.Equals(response.Nonce, request.Nonce, StringComparison.Ordinal) ||
            response.Sequence != request.Sequence)
        {
            code = BridgeErrorCodes.Unauthorized;
            return false;
        }
        code = BridgeErrorCodes.Ok;
        return true;
    }
}
