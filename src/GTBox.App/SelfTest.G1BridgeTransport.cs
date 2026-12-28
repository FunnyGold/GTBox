using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Text;
using GTBox.Core.Injection;

namespace GTBox.App;

/// <summary>
/// G1 传输层自测：响应 HMAC 签名/篡改拒绝 + 真实本机命名管道请求/响应（CurrentUserOnly、随机管道名、超时/断开）。
/// 不启动游戏、不加载 DLL、不网络监听；只连接本进程创建的随机管道，总超时 8 秒防挂起。
/// </summary>
public static partial class SelfTest
{
    private static string G1HexNonce(int value = 0)
    {
        var bytes = RandomNumberGenerator.GetBytes(16);
        if (value > 0) bytes[0] = (byte)value;
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private static void TestG1BridgeTransport()
    {
        var token = BridgeSessionToken.Create();
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var response = new BridgeResponse
        {
            Version = BridgeAbi.Version, SessionId = token.SessionId, Nonce = G1HexNonce(), Sequence = 7,
            Ok = true, Code = BridgeErrorCodes.Ok, Payload = "pong"
        };
        var signed = BridgeResponseAuth.Sign(token, response);
        var valid = BridgeResponseAuth.TryVerify(signed, token, out var code);
        var tampered = signed with { Payload = "pong2" };
        var tamperedRejected = !BridgeResponseAuth.TryVerify(tampered, token, out _);
        var wrongToken = BridgeSessionToken.Create();
        var wrongTokenRejected = !BridgeResponseAuth.TryVerify(signed, wrongToken, out _);
        var emptyMacRejected = !BridgeResponseAuth.TryVerify(response, token, out _);
        Check("G1响应认证：HMAC签名通过、篡改payload/错误token/空MAC拒绝",
            valid && code == BridgeErrorCodes.Ok && tamperedRejected && wrongTokenRejected && emptyMacRejected,
            $"valid={valid} tamper={tamperedRejected} wrong={wrongTokenRejected} empty={emptyMacRejected}");
        var canonical = BridgeResponseAuth.BuildCanonicalSigningInput(response);
        var expectedTail = new byte[] { 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 7, 1 };
        var expectedLength = Encoding.ASCII.GetByteCount("gtbox.bridge.v1.response-auth\0")
            + (4 + Encoding.UTF8.GetByteCount(token.SessionId))
            + (4 + Encoding.UTF8.GetByteCount(response.Nonce))
            + (4 + Encoding.UTF8.GetByteCount(response.Code))
            + (4 + Encoding.UTF8.GetByteCount(response.Payload))
            + 13;
        Check("G1响应认证：规范含4B version+8B seq+1B ok（version不被覆盖）",
            canonical.Length == expectedLength && canonical[^13..].SequenceEqual(expectedTail),
            $"len={canonical.Length}/{expectedLength} tail={Convert.ToHexString(canonical[^13..])}");

        Task<List<(string Name, bool Ok, string Detail)>> task = Task.Run(async () =>
        {
            var results = new List<(string Name, bool Ok, string Detail)>();
            await using var server = new BridgePipeServer(token);
            server.Start();
            var pipeName = server.PipeName;
            results.Add(("G1管道：管道名含会话与128-bit随机段且非固定", pipeName.StartsWith("GTBox.Bridge." + token.SessionId + ".") && pipeName.Length > 60, pipeName));

            // 1) 正确 token：ping/capabilities/shutdown，响应 MAC 由客户端验证后返回。
            await using (var client = new BridgePipeClient(pipeName, token, 2500))
            {
                await client.ConnectAsync();
                var pingNonce = G1HexNonce(1);
                var ping = BridgeRequestAuth.Sign(token, token.SessionId, pingNonce, BridgeOperations.Ping, "", now, 1);
                var r1 = await client.SendAsync(ping);
                results.Add(("G1管道：ping 响应 ok/pong/MAC已验", r1.Ok && r1.Code == BridgeErrorCodes.Ok && r1.Payload == "pong" && r1.Mac.Length == 64, $"{r1.Code}:{r1.Payload}"));
                var caps = BridgeRequestAuth.Sign(token, token.SessionId, G1HexNonce(2), BridgeOperations.Capabilities, "", now, 2);
                var r2 = await client.SendAsync(caps);
                results.Add(("G1管道：capabilities 响应含三项白名单且无eval", r2.Ok && r2.Payload.Contains("capabilities") && r2.Payload.Contains("shutdown") && !r2.Payload.Contains("eval"), r2.Payload.Length > 120 ? r2.Payload[..120] : r2.Payload));
                // 重放同一 nonce 必须拒绝，且拒绝响应也带 MAC。
                var replay = BridgeRequestAuth.Sign(token, token.SessionId, pingNonce, BridgeOperations.Ping, "", now, 3);
                var r3 = await client.SendAsync(replay);
                results.Add(("G1管道：nonce重放拒绝且错误响应已签名", !r3.Ok && r3.Code == BridgeErrorCodes.Replay && r3.Mac.Length == 64, $"{r3.Ok}:{r3.Code}"));
            }

            // 2) 错误 token：客户端应因响应 MAC 校验失败而拒绝（服务端仍正常）。
            var wrongClientRejected = false;
            await using (var wrong = new BridgePipeClient(pipeName, wrongToken, 2000))
            {
                try
                {
                    await wrong.ConnectAsync();
                    var req = BridgeRequestAuth.Sign(wrongToken, wrongToken.SessionId, G1HexNonce(3), BridgeOperations.Ping, "", now, 1);
                    await wrong.SendAsync(req);
                }
                catch (CryptographicException) { wrongClientRejected = true; }
                catch (IOException) { wrongClientRejected = true; }
            }
            results.Add(("G1管道：错误token响应MAC不符被客户端拒绝", wrongClientRejected, $"rejected={wrongClientRejected}"));

            // 3) 客户端写到一半断开：服务器不崩，下一合法连接仍可用。
            try
            {
                await using var partial = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                await partial.ConnectAsync(1500);
                var bytes = new byte[] { (byte)'G', (byte)'T', (byte)'B', (byte)'1', 1 };
                await partial.WriteAsync(bytes);
                await partial.FlushAsync();
            }
            catch { }
            await using (var client2 = new BridgePipeClient(pipeName, token, 2500))
            {
                await client2.ConnectAsync();
                var ping2 = BridgeRequestAuth.Sign(token, token.SessionId, G1HexNonce(4), BridgeOperations.Ping, "", now, 4);
                var r4 = await client2.SendAsync(ping2);
                results.Add(("G1管道：半帧断开后服务器仍可接受合法新连接ping", r4.Ok && r4.Payload == "pong", $"{r4.Ok}:{r4.Code}"));
            }

            // 4) shutdown 后 Gate 拒绝新请求（签名响应仍通过 MAC）。
            await using (var client3 = new BridgePipeClient(pipeName, token, 2500))
            {
                await client3.ConnectAsync();
                var sd = BridgeRequestAuth.Sign(token, token.SessionId, G1HexNonce(5), BridgeOperations.Shutdown, "", now, 5);
                var r5 = await client3.SendAsync(sd);
                var after = BridgeRequestAuth.Sign(token, token.SessionId, G1HexNonce(6), BridgeOperations.Ping, "", now, 6);
                var r6 = await client3.SendAsync(after);
                results.Add(("G1管道：shutdown接受后新请求被拒绝", r5.Ok && r5.Payload == "shutdown" && !r6.Ok && r6.Code == BridgeErrorCodes.Shutdown, $"{r5.Payload}/{r6.Code}"));
            }
            await server.DisposeAsync();

            // 5) 连接不存在管道：短超时抛 TimeoutException（不挂起）。
            var timeoutOk = false;
            try
            {
                await using var missing = new BridgePipeClient("GTBox.Bridge.missing-" + Guid.NewGuid().ToString("N"), token, 150);
                await missing.ConnectAsync();
            }
            catch (TimeoutException) { timeoutOk = true; }
            catch (IOException) { timeoutOk = true; }
            results.Add(("G1管道：连接不存在管道短超时不挂起", timeoutOk, $"timeout={timeoutOk}"));

            // 6) 服务端 Dispose 后再次停止不抛。
            var disposeOk = true;
            try { await server.DisposeAsync(); } catch { disposeOk = false; }
            results.Add(("G1管道：Dispose幂等不抛", disposeOk, $"ok={disposeOk}"));
            return results;
        });
        try
        {
            if (!task.Wait(8000)) { Check("G1 命名管道传输自测不超时", false, "8s超时"); return; }
            foreach (var r in task.Result) Check(r.Name, r.Ok, r.Detail);
        }
        catch (Exception ex)
        {
            var inner = ex is AggregateException ag && ag.InnerException is not null ? ag.InnerException : ex;
            Check("G1 命名管道传输自测不崩", false, inner.GetType().Name + ": " + inner.Message);
        }
    }
}
