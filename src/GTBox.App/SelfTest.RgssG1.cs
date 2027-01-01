using GTBox.Core;
using GTBox.Core.Injection;

namespace GTBox.App;

/// <summary>
/// M4/Core 收敛 Phase 1：G1 RGSS 宿主组件已从实验 RgssG1M3 迁入 GTBox.Core.Injection（默认不启用，
/// 不影响 Stage1 远程线程 HMAC 路径）。本文件覆盖纯模型/校验/响应绑定；真实命名管道与 FPC 集成测试仍由
/// experimental/RgssG1M3 工程运行。
/// </summary>
public static partial class SelfTest
{
    private static void TestRgssG1CoreModels()
    {
        Check("M4/Core RGSS G1：gold_add_10000 负载可构造且 code=ok",
            RgssG1Commands.TryBuildPayload(RgssG1Commands.GoldAdd10000, "", out var goldPayload, out var goldCode) && goldCode == "ok", goldCode);
        Check("M4/Core RGSS G1：gold 负载可解析为 GoldAdd10000",
            RgssG1Commands.TryParsePayload(goldPayload, out var goldCmd, out _, out var goldParseCode) && goldParseCode == "ok" && goldCmd.Kind == RgssG1CommandKind.GoldAdd10000, goldParseCode);
        Check("M4/Core RGSS G1：speed_set 2 有效",
            RgssG1Commands.TryBuildPayload(RgssG1Commands.SpeedSet, "2", out var speedPayload, out _) &&
            RgssG1Commands.TryParsePayload(speedPayload, out var speedCmd, out _, out _) && speedCmd.Args == "2", "2");
        Check("M4/Core RGSS G1：speed_set 4 有效", RgssG1Commands.TryBuildPayload(RgssG1Commands.SpeedSet, "4", out _, out _), "4");
        Check("M4/Core RGSS G1：speed_set 1 拒绝且 code=forbidden",
            !RgssG1Commands.TryBuildPayload(RgssG1Commands.SpeedSet, "1", out _, out var badSpeedCode) && badSpeedCode == BridgeErrorCodes.Forbidden, badSpeedCode);
        Check("M4/Core RGSS G1：speed_set 3 拒绝", !RgssG1Commands.TryBuildPayload(RgssG1Commands.SpeedSet, "3", out _, out _), "3");
        Check("M4/Core RGSS G1：speed_set 空参数拒绝", !RgssG1Commands.TryBuildPayload(RgssG1Commands.SpeedSet, "", out _, out _), "empty");
        Check("M4/Core RGSS G1：未知命令拒绝且 code=forbidden",
            !RgssG1Commands.TryBuildPayload("arbitrary_eval", "", out _, out var unknownCode) && unknownCode == BridgeErrorCodes.Forbidden, unknownCode);
        Check("M4/Core RGSS G1：toggle_god 附带参数拒绝", !RgssG1Commands.TryBuildPayload(RgssG1Commands.ToggleGod, "x", out _, out _), "x");
        Check("M4/Core RGSS G1：命令负载未知字段拒绝且 code=malformed_payload",
            !RgssG1Commands.TryParsePayload("{\"name\":\"toggle_god\",\"args\":\"\",\"extra\":1}", out _, out _, out var extraCode) && extraCode == BridgeErrorCodes.MalformedPayload, extraCode);
        Check("M4/Core RGSS G1：命令负载坏 JSON 拒绝", !RgssG1Commands.TryParsePayload("not-json", out _, out _, out _), "not-json");

        var capsJson = RgssG1Profile.BuildCapabilitiesJson();
        Check("M4/Core RGSS G1：capabilities 往返一致",
            RgssG1Profile.TryParseCapabilities(capsJson, out var caps, out var capsError) && capsError == "" && caps is not null &&
            caps.Commands.SequenceEqual(RgssG1Commands.All) && caps.Operations.SequenceEqual(RgssG1Profile.SupportedOperations), capsError);
        var capsWithApply = capsJson.Replace("\"operations\":[\"ping\",\"capabilities\",\"command\"]",
            "\"operations\":[\"ping\",\"capabilities\",\"command\",\"apply_text\"]");
        Check("M4/Core RGSS G1：capabilities 额外操作拒绝（caps_bad_operations）",
            !RgssG1Profile.TryParseCapabilities(capsWithApply, out _, out var capsApplyErr) && capsApplyErr == "caps_bad_operations", capsApplyErr);
        Check("M4/Core RGSS G1：capabilities 未知字段拒绝（caps_fields_mismatch）",
            !RgssG1Profile.TryParseCapabilities(capsJson.Insert(1, "\"evil\":1,"), out _, out var capsUnknownErr) && capsUnknownErr == "caps_fields_mismatch", capsUnknownErr);
        Check("M4/Core RGSS G1：capabilities 重复字段拒绝（caps_duplicate_field）",
            !RgssG1Profile.TryParseCapabilities(capsJson.Insert(1, "\"protocol\":\"gtbox.bridge.v1\","), out _, out var capsDupErr) && capsDupErr == "caps_duplicate_field", capsDupErr);
        Check("M4/Core RGSS G1：capabilities audit/max_in_flight 固定",
            RgssG1Profile.TryParseCapabilities(capsJson, out var caps2, out _) && caps2 is not null && caps2.MaxInFlightValue == 1 && caps2.Audit == "host", "ok");

        var state = new RgssG1State
        {
            Gold = 10000, God = true, Wall = true, NoEncounter = true, Speed = 4, InGame = true,
            MapId = 96, MapName = "D 标题", PlayerX = 1, PlayerY = 0, Modified = 4, ModifiedCount = 4, CheatModule = true,
        };
        var stateJson = state.BuildJson();
        Check("M4/Core RGSS G1：state 往返（含中文 mapName）",
            RgssG1State.TryParseJson(stateJson, out var parsed, out var stateErr) && stateErr == "" && parsed is not null &&
            parsed.Gold == 10000 && parsed.God && parsed.Wall && parsed.NoEncounter && parsed.Speed == 4 &&
            parsed.MapName == "D 标题" && parsed.Modified == 4 && parsed.ModifiedCount == 4 && parsed.CheatModule, stateErr);
        Check("M4/Core RGSS G1：state 缺字段拒绝（state_fields_mismatch）",
            !RgssG1State.TryParseJson(stateJson.Replace(",\"cheatModule\":true", ""), out _, out var missingErr) && missingErr == "state_fields_mismatch", missingErr);
        var mismatch = new RgssG1State
        {
            Gold = 0, Speed = 1, Modified = 1, ModifiedCount = 2, MapId = 1, MapName = "", PlayerX = 0, PlayerY = 0,
        }.BuildJson();
        Check("M4/Core RGSS G1：state modified 与 modifiedCount 不一致拒绝",
            !RgssG1State.TryParseJson(mismatch, out _, out var mismatchErr) && mismatchErr == "state_modified_mismatch", mismatchErr);
        var inconsistent = new RgssG1State
        {
            Gold = 0, God = true, Speed = 1, Modified = 0, ModifiedCount = 0, MapId = 1, MapName = "", PlayerX = 0, PlayerY = 0,
        }.BuildJson();
        Check("M4/Core RGSS G1：state modified 与标志不一致拒绝",
            !RgssG1State.TryParseJson(inconsistent, out _, out var inconsistentErr) && inconsistentErr == "state_modified_inconsistent", inconsistentErr);
        var badSpeed = new RgssG1State
        {
            Gold = 0, Speed = 9, Modified = 1, ModifiedCount = 1, MapId = 1, MapName = "", PlayerX = 0, PlayerY = 0,
        }.BuildJson();
        Check("M4/Core RGSS G1：state 速度越界拒绝（state_bad_speed）",
            !RgssG1State.TryParseJson(badSpeed, out _, out var speedErr) && speedErr == "state_bad_speed", speedErr);
        Check("M4/Core RGSS G1：state 不完整 JSON 拒绝", !RgssG1State.TryParseJson("{\"schema\":\"gtbox.rgss.state.v1\"}", out _, out _), "incomplete");
        var digestState = new RgssG1State
        {
            Ok = true, InGame = true, Gold = 10000, God = true, Wall = false, NoEncounter = true, Speed = 2,
            MapId = 96, MapName = "D 标题", PlayerX = 1, PlayerY = 0, Modified = 3, ModifiedCount = 3, CheatModule = true,
        };
        var runtimeForDigest = RgssG1StateDigest.ToRuntimeModifierState(digestState);
        Check("M4/Core RGSS G1：stateDigest 与 RgssAudit.StateDigest 口径一致且 64 位",
            RgssG1StateDigest.Compute(digestState) == RgssAudit.StateDigest(runtimeForDigest) && RgssG1StateDigest.Compute(digestState).Length == 64, "ok");

        var token = BridgeSessionToken.Create();
        var request = BridgeRequest.CreateSigned(token, BridgeOperation.Ping, "", 1);
        var baseResponse = new BridgeResponse
        {
            Version = 1, SessionId = token.SessionId, Nonce = request.Nonce, Sequence = request.Sequence,
            Ok = true, Code = BridgeErrorCodes.Ok, Payload = "pong",
        };
        var signed = BridgeResponseAuth.Sign(token, baseResponse);
        Check("M4/Core RGSS G1：响应绑定 valid",
            RgssG1ResponseVerifier.TryVerifyForRequest(signed, token, request, out var okCode) && okCode == BridgeErrorCodes.Ok, okCode);
        var badNonce = BridgeResponseAuth.Sign(token, signed with { Nonce = "ffffffffffffffffffffffffffffffff" });
        Check("M4/Core RGSS G1：响应 nonce 不匹配拒绝（即使 MAC 有效）",
            !RgssG1ResponseVerifier.TryVerifyForRequest(badNonce, token, request, out var nonceCode) && nonceCode == BridgeErrorCodes.Unauthorized, nonceCode);
        var badSeq = BridgeResponseAuth.Sign(token, signed with { Sequence = signed.Sequence + 1 });
        Check("M4/Core RGSS G1：响应 seq 不匹配拒绝（即使 MAC 有效）",
            !RgssG1ResponseVerifier.TryVerifyForRequest(badSeq, token, request, out var seqCode) && seqCode == BridgeErrorCodes.Unauthorized, seqCode);
        var flipped = signed.Mac[^1] == '0' ? '1' : '0';
        var badMac = signed with { Mac = signed.Mac[..^1] + flipped };
        Check("M4/Core RGSS G1：响应 MAC 篡改拒绝", !RgssG1ResponseVerifier.TryVerifyForRequest(badMac, token, request, out _), "tampered");
    }
}
