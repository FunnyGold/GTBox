using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using GTBox.Core.Injection;

namespace GTBox.Experimental.RgssG1M3;

/// <summary>
/// M3.3 实验联测：C# Host-Outbound 宿主（BridgeOutboundPipeServer + RgssG1CommandChannel）与
/// x86 FPC 宿主加载的 GTBoxRgssProbe32M3.dll（STUB：内存状态，不调用 RGSSEval）通过真实命名管道对测。
/// FPC 探针先连接宿主管道（G1Init 返回0），宿主再发 ping/capabilities/command；结束后写 stop 文件，
/// FPC 宿主调用 G1Stop 并退出。
/// </summary>
public static class FpcStubIntegrationTests
{
    private static int _passed;
    private static int _failed;

    private static void Check(bool condition, string name)
    {
        if (condition) { _passed++; Console.WriteLine("PASS " + name); }
        else { _failed++; Console.WriteLine("FAIL " + name); }
    }

    private static async Task ExpectThrowsAsync<T>(Func<Task> action, string name) where T : Exception
    {
        try { await action().ConfigureAwait(false); Check(false, name); }
        catch (T) { Check(true, name); }
        catch (Exception ex) { Console.WriteLine($"  unexpected {ex.GetType().Name}: {ex.Message}"); Check(false, name); }
    }

    private static string FlipLastHex(string hex)
    {
        if (string.IsNullOrEmpty(hex)) return hex;
        var chars = hex.ToCharArray();
        chars[^1] = chars[^1] == '0' ? '1' : '0';
        return new string(chars);
    }

    private static string NewNonce() => Guid.NewGuid().ToString("N");

    public static async Task<int> RunAsync(string dllPath, string hostExe)
    {
        _passed = 0;
        _failed = 0;
        var token = BridgeSessionToken.Create();
        await using var server = new BridgeOutboundPipeServer(token, 6500, 3000);
        await using var channel = new RgssG1CommandChannel(token, server);
        var acceptTask = channel.WaitForConnectionAsync();
        var stopFile = Path.Combine(Path.GetTempPath(), "g1m3-stop-" + Guid.NewGuid().ToString("N") + ".flag");
        if (File.Exists(stopFile)) File.Delete(stopFile);
        var keyBytes = token.CopyKey();
        string keyHex;
        try { keyHex = Convert.ToHexString(keyBytes).ToLowerInvariant(); }
        finally { CryptographicOperations.ZeroMemory(keyBytes); }

        var psi = new ProcessStartInfo
        {
            FileName = hostExe, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add(dllPath);
        psi.ArgumentList.Add(server.PipeName);
        psi.ArgumentList.Add(token.SessionId);
        psi.ArgumentList.Add(keyHex);
        psi.ArgumentList.Add(stopFile);
        using var proc = new Process { StartInfo = psi };
        int exit = -1;
        string stdout = "", stderr = "";
        bool timedOut = false;
        try
        {
            if (!proc.Start())
            {
                Console.WriteLine("HOST_SPAWN_FAILED");
                _failed++;
            }
            else
            {
                var outTask = proc.StandardOutput.ReadToEndAsync();
                var errTask = proc.StandardError.ReadToEndAsync();
                try
                {
                    await acceptTask.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
                    await RunChannelTestsAsync(channel, server, token).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"HOST_TEST_EXCEPTION {ex.GetType().Name}: {ex.Message}");
                    _failed++;
                }
                finally
                {
                    try { File.WriteAllText(stopFile, "stop"); } catch { }
                }
                if (!proc.WaitForExit(15000))
                {
                    timedOut = true;
                    try { proc.Kill(true); } catch { }
                }
                try { stdout = await outTask.ConfigureAwait(false); } catch (Exception ex) { stdout = "read out failed: " + ex.Message; }
                try { stderr = await errTask.ConfigureAwait(false); } catch (Exception ex) { stderr += "read err failed: " + ex.Message; }
                try { exit = proc.ExitCode; } catch { exit = -1; }
            }
        }
        finally
        {
            try { if (File.Exists(stopFile)) File.Delete(stopFile); } catch { }
        }
        Console.WriteLine($"HOST_EXIT={exit} HOST_TIMED_OUT={timedOut}");
        Console.WriteLine("HOST_STDERR_BEGIN");
        Console.WriteLine(stderr);
        Console.WriteLine("HOST_STDERR_END");
        Console.WriteLine("HOST_STDOUT_BEGIN");
        Console.WriteLine(stdout);
        Console.WriteLine("HOST_STDOUT_END");
        Check(exit == 0 && !timedOut && string.IsNullOrEmpty(stderr), "fpc host clean exit and empty stderr");
        Check(stdout.Contains("G1_INIT=0", StringComparison.Ordinal) &&
              stdout.Contains("AUTH_AFTER_G1=-2020", StringComparison.Ordinal) &&
              stdout.Contains("STUB_MODE=1", StringComparison.Ordinal) &&
              stdout.Contains("STOP_FILE_SEEN=True", StringComparison.Ordinal) &&
              stdout.Contains("G1_STOP=0", StringComparison.Ordinal) &&
              stdout.Contains("ALL_OK=True", StringComparison.Ordinal),
            "fpc host G1Init/Auth-locked/G1Stop lifecycle");
        await RunDisableSessionAsync(dllPath, hostExe).ConfigureAwait(false);
        Console.WriteLine($"RESULT passed={_passed} failed={_failed}");
        Console.WriteLine(_failed == 0 ? "ALL_TESTS_PASSED" : "TESTS_FAILED");
        return _failed == 0 ? 0 : 1;
    }

    private static async Task RunChannelTestsAsync(RgssG1CommandChannel channel, BridgeOutboundPipeServer server, BridgeSessionToken token)
    {
        var ping = await channel.PingAsync().ConfigureAwait(false);
        Check(ping.Ok && ping.Code == "ok" && ping.Payload == "pong", "fpc ping ok");
        var caps = await channel.CapabilitiesAsync().ConfigureAwait(false);
        Check(channel.Ready && caps.Audit == "host" && caps.NotSupported.Contains("apply_text"), "fpc capabilities subset accepted");

        var st0 = await channel.StateReadAsync().ConfigureAwait(false);
        Check(st0.Gold == 0 && !st0.God && !st0.Wall && !st0.NoEncounter && st0.Speed == 1 && st0.Modified == 0 &&
              st0.MapId == 96 && st0.MapName == "[STUB] D 标题" && st0.CheatModule, "fpc state_read initial (stub-marked mapName)");
        var rGold = await channel.CommandAsync(RgssG1Commands.GoldAdd10000).ConfigureAwait(false);
        Check(rGold.Ok && rGold.Code == "ok", "fpc gold_add_10000 ok");
        await channel.CommandAsync(RgssG1Commands.ToggleGod).ConfigureAwait(false);
        await channel.CommandAsync(RgssG1Commands.SpeedSet, "2").ConfigureAwait(false);
        await channel.CommandAsync(RgssG1Commands.SpeedSet, "4").ConfigureAwait(false);
        await channel.CommandAsync(RgssG1Commands.ToggleWall).ConfigureAwait(false);
        await channel.CommandAsync(RgssG1Commands.ToggleNoEncounter).ConfigureAwait(false);
        var st1 = await channel.StateReadAsync().ConfigureAwait(false);
        Check(st1.Gold == 10000 && st1.God && st1.Wall && st1.NoEncounter && st1.Speed == 4 && st1.Modified == 4,
            "fpc all modifiers state diff");
        await channel.CommandAsync(RgssG1Commands.RestoreAll).ConfigureAwait(false);
        var st2 = await channel.StateReadAsync().ConfigureAwait(false);
        Check(!st2.God && !st2.Wall && !st2.NoEncounter && st2.Speed == 1 && st2.Modified == 0 && st2.Gold == 10000,
            "fpc restore_all keeps gold");
        Check(channel.Sequence == 12, "fpc normal session sequence exact 12");

        // Raw signed requests for probe-side negative validation (after normal channel tests; channel not reused after).
        long nextSeq = channel.Sequence;
        async Task<(BridgeResponse Resp, bool Bound, string Code)> SendRawAsync(BridgeRequest req)
        {
            var resp = await server.SendAsync(req).ConfigureAwait(false);
            var bound = RgssG1ResponseVerifier.TryVerifyForRequest(resp, token, req, out var code);
            return (resp, bound, code);
        }

        // Bad request MAC (response is still signed by probe; host binding valid against the request nonce/seq).
        var goodPing = BridgeRequest.CreateSigned(token, BridgeOperation.Ping, "", ++nextSeq, null, NewNonce());
        var badMacReq = goodPing with { Mac = FlipLastHex(goodPing.Mac) };
        var badMac = await SendRawAsync(badMacReq).ConfigureAwait(false);
        Check(badMac.Bound && !badMac.Resp.Ok && badMac.Resp.Code == "unauthorized", "fpc probe rejects bad request MAC (signed error)");

        // Unknown command -> forbidden; invalid speed args -> forbidden; malformed inner payload -> malformed_payload.
        var evilPayload = BridgeTextProtocol.EncodeCommandRequest(new BridgeCommandRequest { Name = "evil", Args = "" });
        var evilReq = BridgeRequest.CreateSigned(token, BridgeOperation.Command, evilPayload, ++nextSeq, null, NewNonce());
        var evil = await SendRawAsync(evilReq).ConfigureAwait(false);
        Check(evil.Bound && !evil.Resp.Ok && evil.Resp.Code == "forbidden", "fpc probe rejects unknown command forbidden");

        var speed1Payload = BridgeTextProtocol.EncodeCommandRequest(new BridgeCommandRequest { Name = RgssG1Commands.SpeedSet, Args = "1" });
        var speed1Req = BridgeRequest.CreateSigned(token, BridgeOperation.Command, speed1Payload, ++nextSeq, null, NewNonce());
        var speed1 = await SendRawAsync(speed1Req).ConfigureAwait(false);
        Check(speed1.Bound && !speed1.Resp.Ok && speed1.Resp.Code == "forbidden", "fpc probe rejects speed_set 1 forbidden");

        var malformedReq = BridgeRequest.CreateSigned(token, BridgeOperation.Command, "not-json", ++nextSeq, null, NewNonce());
        var malformed = await SendRawAsync(malformedReq).ConfigureAwait(false);
        Check(malformed.Bound && !malformed.Resp.Ok && malformed.Resp.Code == "malformed_payload", "fpc probe rejects malformed command payload");

        // Expired timestamp (signed, >30s old) must be rejected expired and not update seq.
        var expiredReq = BridgeRequest.CreateSigned(token, BridgeOperation.Ping, "", ++nextSeq,
            DateTimeOffset.UtcNow.AddSeconds(-60).ToUnixTimeMilliseconds(), NewNonce());
        var expired = await SendRawAsync(expiredReq).ConfigureAwait(false);
        Check(expired.Bound && !expired.Resp.Ok && expired.Resp.Code == "expired", "fpc probe rejects expired timestamp");

        // Wrong sid / wrong version (MAC does not cover version; probe must still reject version != 1).
        var wrongSidReq = BridgeRequestAuth.Sign(token, "wrong-session-id", NewNonce(), BridgeOperations.Ping, "",
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), ++nextSeq);
        var wrongSid = await SendRawAsync(wrongSidReq).ConfigureAwait(false);
        Check(wrongSid.Bound && !wrongSid.Resp.Ok && wrongSid.Resp.Code == "unauthorized", "fpc probe rejects wrong sid");
        var wrongVerBase = BridgeRequest.CreateSigned(token, BridgeOperation.Ping, "", ++nextSeq, null, NewNonce());
        var wrongVerReq = wrongVerBase with { Version = 2 };
        var wrongVer = await SendRawAsync(wrongVerReq).ConfigureAwait(false);
        Check(wrongVer.Bound && !wrongVer.Resp.Ok && wrongVer.Resp.Code == "unauthorized", "fpc probe rejects wrong version");

        // Nonce replay: first valid ping accepted, same nonce with next seq rejected replay.
        var replayNonce = NewNonce();
        var validReplayPing = BridgeRequest.CreateSigned(token, BridgeOperation.Ping, "", ++nextSeq, null, replayNonce);
        var replayFirst = await SendRawAsync(validReplayPing).ConfigureAwait(false);
        Check(replayFirst.Bound && replayFirst.Resp.Ok && replayFirst.Resp.Payload == "pong", "fpc probe accepts first nonce");
        var replaySecondReq = BridgeRequest.CreateSigned(token, BridgeOperation.Ping, "", ++nextSeq, null, replayNonce);
        var replaySecond = await SendRawAsync(replaySecondReq).ConfigureAwait(false);
        Check(replaySecond.Bound && !replaySecond.Resp.Ok && replaySecond.Resp.Code == "replay", "fpc probe rejects replayed nonce");

        // Sequence rollback: valid next ping accepted, then new nonce with lower seq rejected replay.
        var seqOkReq = BridgeRequest.CreateSigned(token, BridgeOperation.Ping, "", ++nextSeq, null, NewNonce());
        var seqOk = await SendRawAsync(seqOkReq).ConfigureAwait(false);
        Check(seqOk.Bound && seqOk.Resp.Ok, "fpc probe accepts increasing seq");
        var rollbackSeq = seqOkReq.Sequence - 1;
        var rollbackReq = BridgeRequest.CreateSigned(token, BridgeOperation.Ping, "", rollbackSeq, null, NewNonce());
        var rollback = await SendRawAsync(rollbackReq).ConfigureAwait(false);
        Check(rollback.Bound && !rollback.Resp.Ok && rollback.Resp.Code == "replay", "fpc probe rejects sequence rollback");
    }

    private static async Task RunDisableSessionAsync(string dllPath, string hostExe)
    {
        var token = BridgeSessionToken.Create();
        await using var server = new BridgeOutboundPipeServer(token, 6500, 3000);
        await using var channel = new RgssG1CommandChannel(token, server);
        var acceptTask = channel.WaitForConnectionAsync();
        var stopFile = Path.Combine(Path.GetTempPath(), "g1m3-dis-" + Guid.NewGuid().ToString("N") + ".flag");
        if (File.Exists(stopFile)) File.Delete(stopFile);
        var keyBytes = token.CopyKey();
        string keyHex;
        try { keyHex = Convert.ToHexString(keyBytes).ToLowerInvariant(); }
        finally { CryptographicOperations.ZeroMemory(keyBytes); }
        var psi = new ProcessStartInfo
        {
            FileName = hostExe, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add(dllPath);
        psi.ArgumentList.Add(server.PipeName);
        psi.ArgumentList.Add(token.SessionId);
        psi.ArgumentList.Add(keyHex);
        psi.ArgumentList.Add(stopFile);
        psi.ArgumentList.Add("disable");
        using var proc = new Process { StartInfo = psi };
        int exit = -1;
        string stdout = "", stderr = "";
        bool timedOut = false;
        try
        {
            if (!proc.Start()) { Console.WriteLine("DISABLE_HOST_SPAWN_FAILED"); _failed++; }
            else
            {
                var outTask = proc.StandardOutput.ReadToEndAsync();
                var errTask = proc.StandardError.ReadToEndAsync();
                try
                {
                    await acceptTask.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
                    await channel.PingAsync().ConfigureAwait(false);
                    await channel.CapabilitiesAsync().ConfigureAwait(false);
                    var st = await channel.StateReadAsync().ConfigureAwait(false);
                    Check(st.Gold == 0 && st.CheatModule && st.MapName == "[STUB] D 标题", "fpc disable-session state before Disable");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"DISABLE_SESSION_EXCEPTION {ex.GetType().Name}: {ex.Message}");
                    _failed++;
                }
                finally { try { File.WriteAllText(stopFile, "stop"); } catch { } }
                if (!proc.WaitForExit(15000)) { timedOut = true; try { proc.Kill(true); } catch { } }
                try { stdout = await outTask.ConfigureAwait(false); } catch (Exception ex) { stdout = "read out failed: " + ex.Message; }
                try { stderr = await errTask.ConfigureAwait(false); } catch (Exception ex) { stderr += "read err failed: " + ex.Message; }
                try { exit = proc.ExitCode; } catch { exit = -1; }
            }
        }
        finally
        {
            try { if (File.Exists(stopFile)) File.Delete(stopFile); } catch { }
        }
        Console.WriteLine($"DISABLE_HOST_EXIT={exit} DISABLE_HOST_TIMED_OUT={timedOut}");
        Console.WriteLine("DISABLE_HOST_STDERR_BEGIN");
        Console.WriteLine(stderr);
        Console.WriteLine("DISABLE_HOST_STDERR_END");
        Console.WriteLine("DISABLE_HOST_STDOUT_BEGIN");
        Console.WriteLine(stdout);
        Console.WriteLine("DISABLE_HOST_STDOUT_END");
        Check(exit == 0 && !timedOut && string.IsNullOrEmpty(stderr), "fpc disable host clean exit and empty stderr");
        Check(stdout.Contains("G1_INIT=0", StringComparison.Ordinal) &&
              stdout.Contains("STUB_MODE=1", StringComparison.Ordinal) &&
              stdout.Contains("STOP_FILE_SEEN=True", StringComparison.Ordinal) &&
              stdout.Contains("DISABLE_WHILE_ACTIVE=0", StringComparison.Ordinal) &&
              stdout.Contains("G1_STOP_AFTER_DISABLE=0", StringComparison.Ordinal) &&
              stdout.Contains("AUTH_AFTER_DISABLE=-2019", StringComparison.Ordinal) &&
              stdout.Contains("G1_INIT_AFTER_DISABLE=-2019", StringComparison.Ordinal) &&
              stdout.Contains("ALL_OK=True", StringComparison.Ordinal),
            "fpc Disable-in-Active stops thread and disables permanently");
    }
}
