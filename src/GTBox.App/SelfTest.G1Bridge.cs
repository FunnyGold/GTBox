using System.Diagnostics;
using System.IO;
using System.Text;
using GTBox.Core.Injection;

namespace GTBox.App;

/// <summary>
/// G1 纯托管地基自测：令牌/HMAC/重放/时间窗/白名单/限额、JSON 与 GTB1 数据帧往返、只读进程身份匹配。
/// 不启动桥、不加载 DLL、不打开套接字、不注入任何进程；只对当前进程和一条短命 cmd 子进程做只读身份核验。
/// </summary>
public static partial class SelfTest
{
    private static void TestG1Bridge()
    {
        const long now = 1_800_000_000_000L;
        string Nonce(int value) => value.ToString("x32");
        static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

        // ── 令牌与签名 ──
        var tokenA = BridgeSessionToken.Create();
        var tokenB = BridgeSessionToken.Create();
        var keyA = tokenA.CopyKey();
        var keyHex = Convert.ToHexString(keyA);
        var copiedKey = tokenA.CopyKey();
        copiedKey[0] ^= 0xFF;
        Check("G1 桥令牌：32 字节 CSPRNG、会话互异、脱敏且拷贝隔离",
            keyA.Length == BridgeAbi.TokenKeyBytes && tokenA.CopyKey().SequenceEqual(keyA) &&
            !tokenA.CopyKey().SequenceEqual(tokenB.CopyKey()) && tokenA.SessionId.Length == 32 &&
            tokenA.SessionId != tokenB.SessionId && tokenA.ToString().Contains("已隐藏", StringComparison.Ordinal) &&
            !tokenA.ToString().Contains(keyHex, StringComparison.OrdinalIgnoreCase),
            $"key={keyA.Length}字节，sid={tokenA.SessionId.Length}字符");

        var ping = BridgeRequestAuth.Sign(tokenA, tokenA.SessionId, Nonce(1), "ping", "", now, 7);
        var pingVerified = BridgeRequestAuth.TryVerify(ping, tokenA, out var pingCode);
        Check("G1 桥协议：v1 首帧 HMAC 验签通过",
            pingVerified && pingCode == BridgeErrorCodes.Ok && ping.Version == BridgeAbi.Version &&
            ping.Mac.Length == BridgeAbi.MacBytes * 2,
            $"v={ping.Version}，mac={ping.Mac.Length}hex");

        var wrongKeyToken = BridgeSessionToken.FromKey(tokenA.SessionId, tokenB.CopyKey());
        var wrongKeyVerified = BridgeRequestAuth.TryVerify(ping, wrongKeyToken, out var wrongKeyCode);
        var wrongSession = BridgeRequestAuth.Sign(tokenA, tokenB.SessionId, Nonce(2), "ping", "", now, 8);
        var wrongSessionVerified = BridgeRequestAuth.TryVerify(wrongSession, tokenA, out var wrongSessionCode);
        Check("G1 桥协议：错误密钥或错误会话被拒",
            !wrongKeyVerified && wrongKeyCode == BridgeErrorCodes.Unauthorized &&
            !wrongSessionVerified && wrongSessionCode == BridgeErrorCodes.Unauthorized,
            $"{wrongKeyCode}/{wrongSessionCode}");

        Check("G1 桥协议：篡改 payload/nonce/op/时间/序号/摘要均被拒",
            !BridgeRequestAuth.TryVerify(ping with { Payload = "x" }, tokenA, out _) &&
            !BridgeRequestAuth.TryVerify(ping with { Nonce = Nonce(3) }, tokenA, out _) &&
            !BridgeRequestAuth.TryVerify(ping with { Operation = "capabilities" }, tokenA, out _) &&
            !BridgeRequestAuth.TryVerify(ping with { TimestampUnixMs = now + 1 }, tokenA, out _) &&
            !BridgeRequestAuth.TryVerify(ping with { Sequence = 8 }, tokenA, out _) &&
            !BridgeRequestAuth.TryVerify(ping with { Mac = new string('0', 64) }, tokenA, out _),
            "全部 unauthorized");

        // ── 会话闸门：认证、重放、白名单、时间窗、限额、关闭 ──
        var gate = new BridgeSessionGate(tokenA, () => now, TimeSpan.FromSeconds(30), 8);
        var pingResponse = gate.Process(ping);
        Check("G1 桥闸门：合法 ping 返回关联响应",
            pingResponse.Ok && pingResponse.Code == BridgeErrorCodes.Ok && pingResponse.Payload == "pong" &&
            pingResponse.Version == BridgeAbi.Version && pingResponse.SessionId == tokenA.SessionId &&
            pingResponse.Nonce == ping.Nonce && pingResponse.Sequence == ping.Sequence,
            $"{pingResponse.Code}/{pingResponse.Payload}");

        var replayResponse = gate.Process(ping);
        Check("G1 桥重放：同一 nonce 第二次到达被拒",
            !replayResponse.Ok && replayResponse.Code == BridgeErrorCodes.Replay, replayResponse.Code);

        var capsRequest = BridgeRequestAuth.Sign(tokenA, tokenA.SessionId, Nonce(4), "capabilities", "", now, 8);
        var capsResponse = gate.Process(capsRequest);
        Check("G1 桥闸门：capabilities 声明六种允许操作（含合成 Text/Command）",
            capsResponse.Ok && capsResponse.Payload == BridgeOperations.CapabilitiesJson &&
            BridgeOperations.AllowedWireNames.Count == 6 &&
            BridgeOperations.TryParseWire("capture_text", out var capOp) && capOp == BridgeOperation.CaptureText &&
            BridgeOperations.TryParseWire("apply_text", out var appOp) && appOp == BridgeOperation.ApplyText &&
            BridgeOperations.TryParseWire("command", out var cmdOp) && cmdOp == BridgeOperation.Command &&
            !BridgeOperations.TryParseWire("eval", out _),
            capsResponse.Payload);

        var unknownRequest = BridgeRequestAuth.Sign(tokenA, tokenA.SessionId, Nonce(5), "eval", "", now, 9);
        var unknownResponse = gate.Process(unknownRequest);
        Check("G1 桥闸门：即使签名有效，未知操作也拒绝",
            !unknownResponse.Ok && unknownResponse.Code == BridgeErrorCodes.UnsupportedOperation,
            unknownResponse.Code);

        // ── G1 合成 TextBridge/CommandBridge 协议层 ──
        var textEvent = new BridgeTextEvent
        {
            ObjectId = "label:/root/Title", Text = "中文𠮷😀 title", Kind = "label", Generation = 2, Sequence = 3,
        };
        var capturePayload = BridgeTextProtocol.EncodeCaptureResponse(new BridgeTextCaptureResponse { Events = new[] { textEvent }, Truncated = false });
        var captureRoundTrip = BridgeTextProtocol.TryParseCaptureResponse(capturePayload, out var captureResponse, out var captureParseCode);
        var applyRoundTripPayload = BridgeTextProtocol.EncodeApplyRequest(new BridgeTextApplyRequest { ObjectId = "label:/root/Title", Text = "译文", Generation = 5 });
        var applyRoundTrip = BridgeTextProtocol.TryParseApplyRequest(applyRoundTripPayload, out var applyParsed, out var applyParseCode);
        var commandRoundTripPayload = BridgeTextProtocol.EncodeCommandRequest(new BridgeCommandRequest { Name = "get_status", Args = "{\"x\":1}" });
        var commandRoundTrip = BridgeTextProtocol.TryParseCommandRequest(commandRoundTripPayload, out var commandParsed, out var commandParseCode);
        Check("G1 TextBridge/CommandBridge：capture/apply/command 负载编解码往返保留字段",
            captureRoundTrip && captureResponse!.Events.Length == 1 && captureResponse.Events[0].ObjectId == "label:/root/Title" &&
            captureResponse.Events[0].Text == "中文𠮷😀 title" && captureResponse.Events[0].Generation == 2 &&
            applyRoundTrip && applyParsed!.Text == "译文" && applyParsed.Generation == 5 &&
            commandRoundTrip && commandParsed!.Name == "get_status" && commandParsed.Args == "{\"x\":1}",
            $"{captureParseCode}/{applyParseCode}/{commandParseCode}");

        var badCaptureUnknown = !BridgeTextProtocol.TryParseCaptureResponse("{\"events\":[],\"extra\":1}", out _, out var bad1) && bad1 == BridgeErrorCodes.MalformedPayload;
        var badCaptureDup = !BridgeTextProtocol.TryParseCaptureResponse("{\"events\":[],\"events\":[]}", out _, out var bad2) && bad2 == BridgeErrorCodes.MalformedPayload;
        var badCaptureId = !BridgeTextProtocol.TryParseCaptureResponse("{\"events\":[{\"object_id\":\"\",\"text\":\"x\"}]}", out _, out var bad3) && bad3 == BridgeErrorCodes.MalformedPayload;
        var badCaptureText = !BridgeTextProtocol.TryParseCaptureResponse("{\"events\":[{\"object_id\":\"a\",\"text\":\"x\\u0000y\"}]}", out _, out var bad4) && bad4 == BridgeErrorCodes.MalformedPayload;
        var badApply = !BridgeTextProtocol.TryParseApplyRequest("{\"object_id\":\"a\",\"text\":\"x\",\"generation\":-1}", out _, out var bad5) && bad5 == BridgeErrorCodes.MalformedPayload;
        var badCommand = !BridgeTextProtocol.TryParseCommandRequest("{\"name\":\"Bad Name\"}", out _, out var bad6) && bad6 == BridgeErrorCodes.MalformedPayload;
        var longArgs = new string('a', BridgeTextAbi.MaxCommandArgsChars + 1);
        var badCommandArgs = !BridgeTextProtocol.TryParseCommandRequest("{\"name\":\"get_status\",\"args\":\"" + longArgs + "\"}", out _, out var bad7) && bad7 == BridgeErrorCodes.MalformedPayload;
        var badApplyTooLarge = !BridgeTextProtocol.TryParseApplyRequest("{\"object_id\":\"a\",\"text\":\"" + new string('b', BridgeTextAbi.MaxTextChars + 1) + "\"}", out _, out var bad8) && bad8 == BridgeErrorCodes.MalformedPayload;
        Check("G1 TextBridge/CommandBridge：未知字段/重复键/空id/NUL/负generation/非法name/超长文本或args全部拒绝",
            badCaptureUnknown && badCaptureDup && badCaptureId && badCaptureText && badApply && badCommand && badCommandArgs && badApplyTooLarge,
            $"{bad1}/{bad2}/{bad3}/{bad4}/{bad5}/{bad6}/{bad7}/{bad8}");

        var syntheticGate = new BridgeSessionGate(tokenA, () => now, TimeSpan.FromSeconds(30), 64,
            captureTextHandler: _ => BridgeOperationResult.Success(BridgeTextProtocol.EncodeCaptureResponse(new BridgeTextCaptureResponse { Events = new[] { textEvent } })),
            applyTextHandler: req => BridgeOperationResult.Success("{\"applied\":true,\"generation\":" + req.Generation + "}"),
            commandHandler: req => BridgeOperationResult.Success("{\"status\":\"ok\",\"name\":\"" + req.Name + "\"}"),
            allowedCommands: new[] { "get_status" });
        var syntheticCapture = syntheticGate.Process(BridgeRequest.CreateSigned(tokenA, BridgeOperation.CaptureText, "{\"max_events\":4}", 1, now, Nonce(20)));
        var syntheticApply = syntheticGate.Process(BridgeRequest.CreateSigned(tokenA, BridgeOperation.ApplyText, applyRoundTripPayload, 2, now, Nonce(21)));
        var syntheticApplyBad = syntheticGate.Process(BridgeRequest.CreateSigned(tokenA, BridgeOperation.ApplyText, "{\"object_id\":\"\",\"text\":\"x\"}", 3, now, Nonce(22)));
        var syntheticCommand = syntheticGate.Process(BridgeRequest.CreateSigned(tokenA, BridgeOperation.Command, commandRoundTripPayload, 4, now, Nonce(23)));
        var forbiddenCommandPayload = BridgeTextProtocol.EncodeCommandRequest(new BridgeCommandRequest { Name = "set_time_scale" });
        var syntheticForbidden = syntheticGate.Process(BridgeRequest.CreateSigned(tokenA, BridgeOperation.Command, forbiddenCommandPayload, 5, now, Nonce(24)));
        var noHandlerGate = new BridgeSessionGate(tokenA, () => now);
        var noHandlerCapture = noHandlerGate.Process(BridgeRequest.CreateSigned(tokenA, BridgeOperation.CaptureText, "", 1, now, Nonce(25)));
        Check("G1 TextBridge/CommandBridge：Gate 需处理器、负载严格校验、命令白名单拒绝未授权命令",
            syntheticCapture.Ok && syntheticCapture.Payload.Contains("label:/root/Title") &&
            syntheticApply.Ok && syntheticApply.Payload.Contains("\"applied\":true") &&
            !syntheticApplyBad.Ok && syntheticApplyBad.Code == BridgeErrorCodes.MalformedPayload &&
            syntheticCommand.Ok && syntheticCommand.Payload.Contains("get_status") &&
            !syntheticForbidden.Ok && syntheticForbidden.Code == BridgeErrorCodes.Forbidden &&
            !noHandlerCapture.Ok && noHandlerCapture.Code == BridgeErrorCodes.UnsupportedOperation,
            $"{syntheticCapture.Code}/{syntheticApply.Code}/{syntheticApplyBad.Code}/{syntheticCommand.Code}/{syntheticForbidden.Code}/{noHandlerCapture.Code}");

        // ── G1 CommandBridge 规则文件与审计 ──
        var rulesJson = "{\"commands\":[{\"name\":\"get_status\",\"enabled\":true,\"max_args_chars\":32,\"description\":\"status\"},{\"name\":\"echo\",\"enabled\":false,\"max_args_chars\":16,\"description\":\"disabled\"}]}";
        var rulesParsed = BridgeCommandRules.TryParse(rulesJson, out var commandRules, out var rulesParseError);
        var rulesOk = rulesParsed && commandRules is not null && commandRules.Rules.Count == 2 &&
                      commandRules.TryGetEnabled("get_status", out var statusRule) && statusRule.MaxArgsChars == 32 &&
                      !commandRules.TryGetEnabled("echo", out _) && !commandRules.TryGetEnabled("missing", out _);
        var rulesBadDup = !BridgeCommandRules.TryParse("{\"commands\":[{\"name\":\"get_status\"},{\"name\":\"get_status\"}]}", out _, out _);
        var rulesBadUnknown = !BridgeCommandRules.TryParse("{\"commands\":[],\"extra\":1}", out _, out _);
        var rulesBadName = !BridgeCommandRules.TryParse("{\"commands\":[{\"name\":\"Bad Name\"}]}", out _, out _);
        var rulesBadMax = !BridgeCommandRules.TryParse("{\"commands\":[{\"name\":\"ok_name\",\"max_args_chars\":9999}]}", out _, out _);
        Check("G1 CommandBridge规则：严格解析/启用过滤/重复/未知字段/非法名/超限拒绝",
            rulesOk && rulesBadDup && rulesBadUnknown && rulesBadName && rulesBadMax,
            $"{rulesParseError}; dup={rulesBadDup} unknown={rulesBadUnknown} name={rulesBadName} max={rulesBadMax}");

        var auditRecords = new List<BridgeAuditRecord>();
        var ruleGate = new BridgeSessionGate(tokenA, () => now, TimeSpan.FromSeconds(30), 64,
            commandHandler: _ => BridgeOperationResult.Success("{\"ok\":true}"),
            commandRules: commandRules,
            auditSink: r => auditRecords.Add(r));
        var args32 = new string('a', 32);
        var args33 = new string('a', 33);
        var ruleOk = ruleGate.Process(BridgeRequest.CreateSigned(tokenA, BridgeOperation.Command,
            BridgeTextProtocol.EncodeCommandRequest(new BridgeCommandRequest { Name = "get_status", Args = args32 }), 30, now, Nonce(26)));
        var ruleTooLong = ruleGate.Process(BridgeRequest.CreateSigned(tokenA, BridgeOperation.Command,
            BridgeTextProtocol.EncodeCommandRequest(new BridgeCommandRequest { Name = "get_status", Args = args33 }), 31, now, Nonce(27)));
        var ruleDisabled = ruleGate.Process(BridgeRequest.CreateSigned(tokenA, BridgeOperation.Command,
            BridgeTextProtocol.EncodeCommandRequest(new BridgeCommandRequest { Name = "echo", Args = "" }), 32, now, Nonce(28)));
        var ruleUnknown = ruleGate.Process(BridgeRequest.CreateSigned(tokenA, BridgeOperation.Command,
            BridgeTextProtocol.EncodeCommandRequest(new BridgeCommandRequest { Name = "unknown_cmd", Args = "" }), 33, now, Nonce(29)));
        var throwingGate = new BridgeSessionGate(tokenA, () => now, auditSink: _ => throw new InvalidOperationException("audit sink fail"));
        var auditThrowOk = throwingGate.Process(BridgeRequest.CreateSigned(tokenA, BridgeOperation.Ping, "", 34, now, Nonce(30))).Ok;
        var auditOk = auditRecords.Count == 4 && auditRecords.All(r => r.Operation == "command") &&
                      auditRecords.Any(r => r.Ok) && auditRecords.Any(r => r.Code == BridgeErrorCodes.Forbidden) &&
                      auditRecords.All(r => r.PayloadChars > 0);
        Check("G1 CommandBridge规则+审计：enabled/args上限、禁用/未知forbidden、审计含操作码、sink异常不影响响应",
            ruleOk.Ok && !ruleTooLong.Ok && ruleTooLong.Code == BridgeErrorCodes.Forbidden &&
            !ruleDisabled.Ok && ruleDisabled.Code == BridgeErrorCodes.Forbidden &&
            !ruleUnknown.Ok && ruleUnknown.Code == BridgeErrorCodes.Forbidden && auditOk && auditThrowOk,
            $"ok={ruleOk.Code} long={ruleTooLong.Code} disabled={ruleDisabled.Code} unknown={ruleUnknown.Code} audit={auditRecords.Count}/{auditThrowOk}");

        var staleRequest = BridgeRequestAuth.Sign(tokenA, tokenA.SessionId, Nonce(6), "ping", "", now - 30_001, 10);
        var futureRequest = BridgeRequestAuth.Sign(tokenA, tokenA.SessionId, Nonce(7), "ping", "", now + 30_001, 11);
        var staleResponse = gate.Process(staleRequest);
        var futureResponse = gate.Process(futureRequest);
        Check("G1 桥时间窗：过旧或过新的签名均判过期",
            !staleResponse.Ok && !futureResponse.Ok &&
            staleResponse.Code == BridgeErrorCodes.Expired && futureResponse.Code == BridgeErrorCodes.Expired,
            $"{staleResponse.Code}/{futureResponse.Code}");

        var replayClock = now;
        var boundedGate = new BridgeSessionGate(tokenA, () => replayClock, TimeSpan.FromSeconds(30), 2);
        var bounded1 = boundedGate.Process(BridgeRequestAuth.Sign(tokenA, tokenA.SessionId, Nonce(10), "ping", "", now, 1));
        var bounded2 = boundedGate.Process(BridgeRequestAuth.Sign(tokenA, tokenA.SessionId, Nonce(11), "ping", "", now, 2));
        var bounded3 = boundedGate.Process(BridgeRequestAuth.Sign(tokenA, tokenA.SessionId, Nonce(12), "ping", "", now, 3));
        var quotaRejected = !bounded3.Ok && bounded3.Code == BridgeErrorCodes.Quota;
        replayClock = now + 30_001;
        var bounded4 = boundedGate.Process(BridgeRequestAuth.Sign(tokenA, tokenA.SessionId, Nonce(13), "ping", "", replayClock, 4));
        Check("G1 桥重放缓存：满额失败关闭，窗口过期后可继续",
            bounded1.Ok && bounded2.Ok && quotaRejected && bounded4.Ok,
            $"前2条接受，第3条={bounded3.Code}，过期后={bounded4.Code}");

        var oversizedPayload = new string('a', BridgeAbi.MaxPayloadCharacters + 1);
        var oversizedRequest = BridgeRequestAuth.Sign(tokenA, tokenA.SessionId, Nonce(14), "ping", oversizedPayload, now, 12);
        var oversizedVerified = BridgeRequestAuth.TryVerify(oversizedRequest, tokenA, out var oversizedCode);
        var oversizedResponse = gate.Process(oversizedRequest);
        Check("G1 桥限额：超长 payload 被验签与闸门拒绝",
            !oversizedVerified && oversizedCode == BridgeErrorCodes.TooLarge &&
            !oversizedResponse.Ok && oversizedResponse.Code == BridgeErrorCodes.TooLarge,
            oversizedResponse.Code);

        // ── 严格 JSON 与 GTB1 数据帧 ──
        var requestBytes = BridgeJson.EncodeRequest(ping);
        var requestDecoded = BridgeJson.TryDecodeRequest(requestBytes, out var decodedRequest, out var requestError);
        var decodedVerified = requestDecoded &&
                              BridgeRequestAuth.TryVerify(decodedRequest, tokenA, out var decodedCode) &&
                              decodedCode == BridgeErrorCodes.Ok;
        Check("G1 桥 JSON：请求编解码往返，字段/摘要完整且仍可验签",
            requestDecoded && requestError is null && decodedRequest == ping && decodedVerified,
            $"{requestBytes.Length}字节");

        var responseBytes = BridgeJson.EncodeResponse(pingResponse);
        var responseDecoded = BridgeJson.TryDecodeResponse(responseBytes, out var decodedResponse, out var responseError);
        Check("G1 桥 JSON：响应编解码往返",
            responseDecoded && responseError is null && decodedResponse == pingResponse,
            $"{responseBytes.Length}字节");

        var malformedKnown = BridgeJson.TryDecodeRequest(Utf8("{not-json"), out _, out var malformedCode);
        var duplicateKnown = BridgeJson.TryDecodeRequest(Utf8("{\"v\":1,\"v\":2}"), out _, out var duplicateCode);
        var unknownFieldKnown = BridgeJson.TryDecodeRequest(
            Utf8($"{{\"v\":1,\"sid\":\"{tokenA.SessionId}\",\"surprise\":true}}"), out _, out var unknownFieldCode);
        var trailingKnown = BridgeJson.TryDecodeRequest(Utf8("{\"v\":1} {}"), out _, out var trailingCode);
        var nonObjectKnown = BridgeJson.TryDecodeRequest(Utf8("[1,2]"), out _, out var nonObjectCode);
        Check("G1 桥 JSON：畸形/重复键/未知字段/尾随数据/非对象均拒绝",
            !malformedKnown && malformedCode == BridgeErrorCodes.MalformedFrame &&
            !duplicateKnown && duplicateCode == BridgeErrorCodes.MalformedFrame &&
            !unknownFieldKnown && unknownFieldCode == BridgeErrorCodes.MalformedFrame &&
            !trailingKnown && trailingCode == BridgeErrorCodes.MalformedFrame &&
            !nonObjectKnown && nonObjectCode == BridgeErrorCodes.MalformedFrame,
            $"{malformedCode}/{duplicateCode}/{unknownFieldCode}/{nonObjectCode}");

        var oversizedJson = new byte[BridgeAbi.MaxJsonBytes + 1];
        Array.Fill(oversizedJson, (byte)' ');
        var oversizedJsonDecoded = BridgeJson.TryDecodeRequest(oversizedJson, out _, out var oversizedJsonCode);
        var oversizedEncodeRejected = false;
        try
        {
            BridgeJson.EncodeRequest(ping with { Payload = new string('b', BridgeAbi.MaxJsonBytes) });
        }
        catch (ArgumentException)
        {
            oversizedEncodeRejected = true;
        }
        Check("G1 桥 JSON：超限消息编码与解码均拒绝",
            !oversizedJsonDecoded && oversizedJsonCode == BridgeErrorCodes.TooLarge && oversizedEncodeRejected,
            oversizedJsonCode);

        var requestFrame = BridgeFrameCodec.Encode(BridgeFrameType.Request, requestBytes);
        var frameKnown = BridgeFrameCodec.TryDecode(requestFrame, out var decodedFrame, out var frameError);
        BridgeRequest? framedRequest = null;
        var framedJsonKnown = decodedFrame is not null &&
                              BridgeJson.TryDecodeRequest(decodedFrame.Payload, out framedRequest, out _);
        Check("G1 桥数据帧：GTB1 v1 帧封装往返并承载认证请求",
            frameKnown && frameError is null && decodedFrame is not null &&
            decodedFrame.Type == BridgeFrameType.Request && decodedFrame.Payload.SequenceEqual(requestBytes) &&
            framedJsonKnown && framedRequest == ping,
            $"{requestFrame.Length}字节");

        var badMagic = (byte[])requestFrame.Clone();
        badMagic[0] = 0;
        var badVersion = (byte[])requestFrame.Clone();
        badVersion[4] = 2;
        var badType = (byte[])requestFrame.Clone();
        badType[5] = 9;
        var badFlags = (byte[])requestFrame.Clone();
        badFlags[6] = 1;
        var badReserved = (byte[])requestFrame.Clone();
        badReserved[12] = 1;
        var truncated = requestFrame.AsSpan(0, requestFrame.Length - 1).ToArray();
        var trailing = new byte[requestFrame.Length + 1];
        requestFrame.CopyTo(trailing, 0);
        var oversizedFrame = new byte[BridgeAbi.MaxFrameBytes + 1];

        var badMagicKnown = BridgeFrameCodec.TryDecode(badMagic, out _, out var badMagicCode);
        var badVersionKnown = BridgeFrameCodec.TryDecode(badVersion, out _, out var badVersionCode);
        var badTypeKnown = BridgeFrameCodec.TryDecode(badType, out _, out var badTypeCode);
        var badFlagsKnown = BridgeFrameCodec.TryDecode(badFlags, out _, out var badFlagsCode);
        var badReservedKnown = BridgeFrameCodec.TryDecode(badReserved, out _, out var badReservedCode);
        var truncatedKnown = BridgeFrameCodec.TryDecode(truncated, out _, out var truncatedCode);
        var trailingFrameKnown = BridgeFrameCodec.TryDecode(trailing, out _, out var trailingFrameCode);
        var oversizedFrameKnown = BridgeFrameCodec.TryDecode(oversizedFrame, out _, out var oversizedFrameCode);
        Check("G1 桥数据帧：坏 magic/版本/类型/标志/保留位/长度/截断/尾随/超限均拒绝",
            !badMagicKnown && badMagicCode == BridgeErrorCodes.MalformedFrame &&
            !badVersionKnown && badVersionCode == BridgeErrorCodes.VersionMismatch &&
            !badTypeKnown && badTypeCode == BridgeErrorCodes.MalformedFrame &&
            !badFlagsKnown && badFlagsCode == BridgeErrorCodes.MalformedFrame &&
            !badReservedKnown && badReservedCode == BridgeErrorCodes.MalformedFrame &&
            !truncatedKnown && truncatedCode == BridgeErrorCodes.MalformedFrame &&
            !trailingFrameKnown && trailingFrameCode == BridgeErrorCodes.MalformedFrame &&
            !oversizedFrameKnown && oversizedFrameCode == BridgeErrorCodes.TooLarge,
            $"{badMagicCode}/{badVersionCode}/{oversizedFrameCode}");

        var shutdownRequest = BridgeRequestAuth.Sign(tokenA, tokenA.SessionId, Nonce(50), "shutdown", "", now, 20);
        var shutdownResponse = gate.Process(shutdownRequest);
        var afterShutdown = gate.Process(
            BridgeRequestAuth.Sign(tokenA, tokenA.SessionId, Nonce(51), "ping", "", now, 21));
        Check("G1 桥闸门：shutdown 接受后拒绝新请求",
            shutdownResponse.Ok && shutdownResponse.Payload == "shutdown" && gate.ShutdownRequested &&
            !afterShutdown.Ok && afterShutdown.Code == BridgeErrorCodes.Shutdown,
            $"{shutdownResponse.Code}/{afterShutdown.Code}");

        // ── 只读进程身份：仅当前进程 + 一条自行退出的短命 cmd，不终止/挂起/注入任何进程 ──
        using var current = Process.GetCurrentProcess();
        var capturedCurrent = OwnedProcessIdentity.TryCapture(current, out var identity, out var captureDiagnostic);
        Check("G1 进程归属：当前进程可捕获 pid/创建时间/完整路径/会话",
            capturedCurrent && identity is not null && identity.ProcessId == current.Id &&
            identity.CreationFileTimeUtc > 0 && Path.IsPathFullyQualified(identity.ImagePath) &&
            identity.SessionId >= 0,
            identity is null ? captureDiagnostic : $"pid={identity.ProcessId}，session={identity.SessionId}");
        if (!capturedCurrent || identity is null) return;

        var recaptured = OwnedProcessIdentity.TryCapture(current, out var secondIdentity, out _);
        Check("G1 进程归属：当前进程 Matches 为真且重捕获一致",
            identity.Matches(current) && recaptured && secondIdentity == identity,
            "pid+创建时间+路径+会话");

        var imageDirectory = Path.GetDirectoryName(identity.ImagePath) ?? "";
        var dottedPath = Path.Combine(imageDirectory, ".", Path.GetFileName(identity.ImagePath));
        Check("G1 进程归属：镜像路径按点段规范化后仍匹配",
            !string.Equals(dottedPath, identity.ImagePath, StringComparison.Ordinal) &&
            (identity with { ImagePath = dottedPath }).Matches(current),
            "目录\\.\\文件名 归一");

        Check("G1 进程归属：改 PID 或创建时间后不匹配",
            !(identity with { ProcessId = identity.ProcessId + 1 }).Matches(current) &&
            !(identity with { CreationFileTimeUtc = identity.CreationFileTimeUtc + 1 }).Matches(current),
            "pid/creationFileTime");

        var otherImage = Path.Combine(imageDirectory, "gtbox-not-the-owned-image.exe");
        Check("G1 进程归属：改镜像路径或会话后不匹配",
            !(identity with { ImagePath = otherImage }).Matches(current) &&
            !(identity with { SessionId = identity.SessionId + 1 }).Matches(current),
            "imagePath/sessionId");

        using var unstarted = new Process();
        var unstartedCaptured = OwnedProcessIdentity.TryCapture(unstarted, out var unstartedIdentity, out var unstartedReason);
        Check("G1 进程归属：未启动进程返回 false 不抛异常",
            !unstartedCaptured && unstartedIdentity is null && !string.IsNullOrEmpty(unstartedReason),
            unstartedReason);

        Process? exited = null;
        var exitedInTime = false;
        var exitedConfirmed = false;
        var exitedCaptured = false;
        OwnedProcessIdentity? exitedIdentity = null;
        var exitedReason = "";
        try
        {
            var commandInterpreter = Environment.GetEnvironmentVariable("ComSpec") ??
                                     Path.Combine(Environment.SystemDirectory, "cmd.exe");
            exited = Process.Start(new ProcessStartInfo
            {
                FileName = commandInterpreter,
                Arguments = "/d /c exit 0",
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            if (exited is not null)
            {
                exitedInTime = exited.WaitForExit(10_000);
                if (exitedInTime) exitedConfirmed = exited.HasExited;
                exitedCaptured = OwnedProcessIdentity.TryCapture(exited, out exitedIdentity, out exitedReason);
            }
        }
        catch (Exception ex)
        {
            exitedReason = "测试用短命 cmd 启动失败：" + ex.GetType().Name;
        }
        finally
        {
            exited?.Dispose();
        }
        Check("G1 进程归属：已退出进程返回 false 不抛异常",
            exitedInTime && exitedConfirmed && !exitedCaptured && exitedIdentity is null &&
            !string.IsNullOrEmpty(exitedReason),
            exitedReason.Length > 0 ? exitedReason : "短命 cmd 未在 10s 内退出或未启动");
    }
}
