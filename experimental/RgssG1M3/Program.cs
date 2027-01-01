using System.Diagnostics;
using System.Text.Json;
using GTBox.Core;
using GTBox.Core.Injection;

namespace GTBox.Experimental.RgssG1M3;

public static class TestProgram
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
        try
        {
            await action().ConfigureAwait(false);
            Check(false, name);
        }
        catch (T)
        {
            Check(true, name);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  unexpected exception {ex.GetType().Name}: {ex.Message}");
            Check(false, name);
        }
    }

    private static async Task SessionRunAsync(FakeProbeOptions options, int requestTimeoutMs, Func<RgssG1CommandChannel, FakeRgssProbeClient, Task> body,
        int connectTimeoutMs = 3000, ListAuditSink? sink = null)
    {
        var token = BridgeSessionToken.Create();
        await using var server = new BridgeOutboundPipeServer(token, requestTimeoutMs, connectTimeoutMs);
        await using var channel = new RgssG1CommandChannel(token, server, sink);
        var acceptTask = channel.WaitForConnectionAsync();
        await using var fake = new FakeRgssProbeClient(server.PipeName, token, options);
        await fake.StartAsync();
        await acceptTask.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        await body(channel, fake).ConfigureAwait(false);
    }

    public static async Task<int> Main(string[] args)
    {
        if (args.Length >= 3 && args[0] == "fpc-stub")
            return await FpcStubIntegrationTests.RunAsync(args[1], args[2]).ConfigureAwait(false);
        if (args.Length >= 4 && args[0] == "fpc-real")
            return await FpcRealIntegrationTests.RunAsync(args[1], args[2], args[3]).ConfigureAwait(false);
        if (args.Length >= 4 && args[0] == "real-game")
            return await RealGameHarness.RunAsync(args[1], args[2], args[3], args.Length >= 5 ? args[4] : "default").ConfigureAwait(false);
        if (args.Length >= 4 && args[0] == "probe-smoke")
            return await ProbeCandidateSmoke.RunAsync(args[1], args[2], args[3]).ConfigureAwait(false);
        if (args.Length >= 4 && args[0] == "fpc-queue")
            return await FpcQueueIntegrationTests.RunAsync(args[1], args[2], args[3]).ConfigureAwait(false);
        if (args.Length >= 4 && args[0] == "fpc-queue-stop")
            return await FpcQueueStopTests.RunAsync(args[1], args[2], args[3]).ConfigureAwait(false);
        if (args.Length >= 4 && args[0] == "fpc-initwait")
            return await FpcInitWaitTests.RunAsync(args[1], args[2], args[3]).ConfigureAwait(false);
        if (args.Length >= 4 && args[0] == "fpc-nonce")
            return await FpcNonceLimitTests.RunAsync(args[1], args[2], args[3]).ConfigureAwait(false);
        if (args.Length >= 4 && args[0] == "fpc-lifecycle")
            return await FpcLifecycleStressTests.RunAsync(args[1], args[2], args[3]).ConfigureAwait(false);
        try
        {
            ModelTests();
            ResponseBindingTests();
            await TransportTestsAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Console.WriteLine("UNHANDLED " + ex.GetType().Name + ": " + ex.Message);
            Console.WriteLine(ex.StackTrace);
            _failed++;
        }
        Console.WriteLine($"RESULT passed={_passed} failed={_failed}");
        Console.WriteLine(_failed == 0 ? "ALL_TESTS_PASSED" : "TESTS_FAILED");
        return _failed == 0 ? 0 : 1;
    }

    private static void ModelTests()
    {
        Check(RgssG1Commands.TryBuildPayload(RgssG1Commands.GoldAdd10000, "", out var goldPayload, out var goldCode) && goldCode == "ok",
            "command gold payload builds");
        Check(RgssG1Commands.TryParsePayload(goldPayload, out var goldCmd, out _, out var goldParseCode) && goldParseCode == "ok" && goldCmd.Kind == RgssG1CommandKind.GoldAdd10000,
            "command gold payload parses");
        Check(RgssG1Commands.TryBuildPayload(RgssG1Commands.SpeedSet, "2", out var speedPayload, out _) &&
              RgssG1Commands.TryParsePayload(speedPayload, out var speedCmd, out _, out _) && speedCmd.Args == "2",
            "command speed_set 2 valid");
        Check(RgssG1Commands.TryBuildPayload(RgssG1Commands.SpeedSet, "4", out _, out _), "command speed_set 4 valid");
        Check(!RgssG1Commands.TryBuildPayload(RgssG1Commands.SpeedSet, "1", out _, out var badSpeedCode) && badSpeedCode == BridgeErrorCodes.Forbidden,
            "command speed_set 1 rejected");
        Check(!RgssG1Commands.TryBuildPayload(RgssG1Commands.SpeedSet, "3", out _, out _), "command speed_set 3 rejected");
        Check(!RgssG1Commands.TryBuildPayload(RgssG1Commands.SpeedSet, "", out _, out _), "command speed_set empty rejected");
        Check(!RgssG1Commands.TryBuildPayload("arbitrary_eval", "", out _, out var unknownCode) && unknownCode == BridgeErrorCodes.Forbidden,
            "unknown command rejected");
        Check(!RgssG1Commands.TryBuildPayload(RgssG1Commands.ToggleGod, "x", out _, out _), "extra args rejected");
        Check(!RgssG1Commands.TryParsePayload("{\"name\":\"toggle_god\",\"args\":\"\",\"extra\":1}", out _, out _, out var extraCode) && extraCode == BridgeErrorCodes.MalformedPayload,
            "command payload unknown field rejected");
        Check(!RgssG1Commands.TryParsePayload("not-json", out _, out _, out _), "command payload bad JSON rejected");

        var capsJson = RgssG1Profile.BuildCapabilitiesJson();
        Check(RgssG1Profile.TryParseCapabilities(capsJson, out var caps, out var capsError) && capsError == "" && caps is not null &&
              caps.Commands.SequenceEqual(RgssG1Commands.All) && caps.Operations.SequenceEqual(RgssG1Profile.SupportedOperations),
            "capabilities roundtrip");
        var capsWithApply = capsJson.Replace("\"operations\":[\"ping\",\"capabilities\",\"command\"]",
            "\"operations\":[\"ping\",\"capabilities\",\"command\",\"apply_text\"]");
        Check(!RgssG1Profile.TryParseCapabilities(capsWithApply, out _, out var capsApplyErr) && capsApplyErr == "caps_bad_operations",
            "capabilities extra operation rejected");
        Check(!RgssG1Profile.TryParseCapabilities(capsJson.Insert(1, "\"evil\":1,"), out _, out var capsUnknownErr) && capsUnknownErr == "caps_fields_mismatch",
            "capabilities unknown field rejected");
        Check(!RgssG1Profile.TryParseCapabilities(capsJson.Insert(1, "\"protocol\":\"gtbox.bridge.v1\","), out _, out var capsDupErr) && capsDupErr == "caps_duplicate_field",
            "capabilities duplicate field rejected");
        Check(RgssG1Profile.TryParseCapabilities(RgssG1Profile.BuildCapabilitiesJson(), out var caps2, out _) && caps2 is not null && caps2.MaxInFlightValue == 1 && caps2.Audit == "host",
            "capabilities audit/max_in_flight fixed");

        var state = new RgssG1State
        {
            Gold = 10000, God = true, Wall = true, NoEncounter = true, Speed = 4, InGame = true,
            MapId = 96, MapName = "D 标题", PlayerX = 1, PlayerY = 0, Modified = 4, ModifiedCount = 4, CheatModule = true,
        };
        var stateJson = state.BuildJson();
        Check(RgssG1State.TryParseJson(stateJson, out var parsed, out var stateErr) && stateErr == "" && parsed is not null &&
              parsed.Gold == 10000 && parsed.God && parsed.Wall && parsed.NoEncounter && parsed.Speed == 4 &&
              parsed.MapName == "D 标题" && parsed.Modified == 4 && parsed.ModifiedCount == 4 && parsed.CheatModule,
            "state roundtrip incl Chinese mapName");
        Check(!RgssG1State.TryParseJson(stateJson.Replace(",\"cheatModule\":true", ""), out _, out var missingErr) && missingErr == "state_fields_mismatch",
            "state missing field rejected");
        var mismatch = new RgssG1State
        {
            Gold = 0, Speed = 1, Modified = 1, ModifiedCount = 2, MapId = 1, MapName = "", PlayerX = 0, PlayerY = 0,
        }.BuildJson();
        Check(!RgssG1State.TryParseJson(mismatch, out _, out var mismatchErr) && mismatchErr == "state_modified_mismatch",
            "state modified vs modifiedCount mismatch rejected");
        var inconsistent = new RgssG1State
        {
            Gold = 0, God = true, Speed = 1, Modified = 0, ModifiedCount = 0, MapId = 1, MapName = "", PlayerX = 0, PlayerY = 0,
        }.BuildJson();
        Check(!RgssG1State.TryParseJson(inconsistent, out _, out var inconsistentErr) && inconsistentErr == "state_modified_inconsistent",
            "state modified inconsistent with flags rejected");
        var badSpeed = new RgssG1State
        {
            Gold = 0, Speed = 9, Modified = 1, ModifiedCount = 1, MapId = 1, MapName = "", PlayerX = 0, PlayerY = 0,
        }.BuildJson();
        Check(!RgssG1State.TryParseJson(badSpeed, out _, out var speedErr) && speedErr == "state_bad_speed",
            "state speed out of range rejected");
        Check(!RgssG1State.TryParseJson("{\"schema\":\"gtbox.rgss.state.v1\"}", out _, out _), "state incomplete JSON rejected");
        var digestState = new RgssG1State
        {
            Ok = true, InGame = true, Gold = 10000, God = true, Wall = false, NoEncounter = true, Speed = 2,
            MapId = 96, MapName = "D 标题", PlayerX = 1, PlayerY = 0, Modified = 3, ModifiedCount = 3, CheatModule = true,
        };
        var runtimeForDigest = RgssG1StateDigest.ToRuntimeModifierState(digestState);
        Check(RgssG1StateDigest.Compute(digestState) == RgssAudit.StateDigest(runtimeForDigest) && RgssG1StateDigest.Compute(digestState).Length == 64,
            "state digest matches RgssAudit.StateDigest");
    }

    private static void ResponseBindingTests()
    {
        var token = BridgeSessionToken.Create();
        var request = BridgeRequest.CreateSigned(token, BridgeOperation.Ping, "", 1);
        var baseResponse = new BridgeResponse
        {
            Version = 1, SessionId = token.SessionId, Nonce = request.Nonce, Sequence = request.Sequence,
            Ok = true, Code = BridgeErrorCodes.Ok, Payload = "pong",
        };
        var signed = BridgeResponseAuth.Sign(token, baseResponse);
        Check(RgssG1ResponseVerifier.TryVerifyForRequest(signed, token, request, out var okCode) && okCode == BridgeErrorCodes.Ok,
            "response binding valid");
        var badNonce = BridgeResponseAuth.Sign(token, signed with { Nonce = "ffffffffffffffffffffffffffffffff" });
        Check(!RgssG1ResponseVerifier.TryVerifyForRequest(badNonce, token, request, out var nonceCode) && nonceCode == BridgeErrorCodes.Unauthorized,
            "response binding wrong nonce rejected even if MAC valid");
        var badSeq = BridgeResponseAuth.Sign(token, signed with { Sequence = signed.Sequence + 1 });
        Check(!RgssG1ResponseVerifier.TryVerifyForRequest(badSeq, token, request, out var seqCode) && seqCode == BridgeErrorCodes.Unauthorized,
            "response binding wrong seq rejected even if MAC valid");
        var flipped = signed.Mac[^1] == '0' ? '1' : '0';
        var badMac = signed with { Mac = signed.Mac[..^1] + flipped };
        Check(!RgssG1ResponseVerifier.TryVerifyForRequest(badMac, token, request, out var macCode),
            "response binding tampered MAC rejected");
    }

    private static async Task TransportTestsAsync()
    {
        // Host connection timeout when no probe connects.
        var token0 = BridgeSessionToken.Create();
        await using (var server0 = new BridgeOutboundPipeServer(token0, 500))
        {
            using var cts = new CancellationTokenSource(200);
            await ExpectThrowsAsync<OperationCanceledException>(() => server0.WaitForConnectionAsync(cts.Token), "connection timeout cancels accept");
        }
        var token1 = BridgeSessionToken.Create();
        await using (var server1 = new BridgeOutboundPipeServer(token1, 500, 150))
        {
            var sw1 = Stopwatch.StartNew();
            await ExpectThrowsAsync<TimeoutException>(() => server1.WaitForConnectionAsync(), "connection wait internal timeout");
            sw1.Stop();
            Check(sw1.ElapsedMilliseconds >= 100 && sw1.ElapsedMilliseconds < 2000, "internal connect timeout bounded (~150ms)");
        }

        // Handshake order: capabilities before ping must be rejected.
        await SessionRunAsync(new FakeProbeOptions(), 6500, async (channel, fake) =>
        {
            await ExpectThrowsAsync<InvalidOperationException>(() => channel.CapabilitiesAsync(), "capabilities before ping rejected");
            Check(!channel.Ready, "channel not ready before ping");
        });

        // Normal M3 session over real named pipe: ping -> capabilities -> fixed commands -> state diff.
        await SessionRunAsync(new FakeProbeOptions(), 6500, async (channel, fake) =>
        {
            var ping = await channel.PingAsync();
            Check(ping.Ok && ping.Code == "ok" && ping.Payload == "pong", "pipe ping ok");
            var caps = await channel.CapabilitiesAsync();
            Check(channel.Ready && caps.Audit == "host" && caps.NotSupported.Contains("apply_text"), "pipe capabilities subset accepted and channel ready");
            var st0 = await channel.StateReadAsync();
            Check(st0.Gold == 0 && !st0.God && !st0.Wall && !st0.NoEncounter && st0.Speed == 1 && st0.Modified == 0 &&
                  st0.MapName == "D 标题" && st0.MapId == 96 && st0.CheatModule, "pipe state_read initial");

            var rGold = await channel.CommandAsync(RgssG1Commands.GoldAdd10000);
            Check(rGold.Ok && rGold.Code == "ok", "pipe gold command ok");
            var rGod = await channel.CommandAsync(RgssG1Commands.ToggleGod);
            Check(rGod.Ok, "pipe toggle_god ok");
            var st1 = await channel.StateReadAsync();
            Check(st1.Gold == 10000 && st1.God && st1.Modified == 1, "pipe gold+god state diff");

            await channel.CommandAsync(RgssG1Commands.SpeedSet, "2");
            await channel.CommandAsync(RgssG1Commands.SpeedSet, "4");
            Check((await channel.StateReadAsync()).Speed == 4, "pipe speed_set 4 state diff");
            await channel.CommandAsync(RgssG1Commands.ToggleWall);
            await channel.CommandAsync(RgssG1Commands.ToggleNoEncounter);
            var st2 = await channel.StateReadAsync();
            Check(st2.God && st2.Wall && st2.NoEncounter && st2.Speed == 4 && st2.Modified == 4, "pipe all modifiers state diff");

            await channel.CommandAsync(RgssG1Commands.RestoreAll);
            var st3 = await channel.StateReadAsync();
            Check(!st3.God && !st3.Wall && !st3.NoEncounter && st3.Speed == 1 && st3.Modified == 0 && st3.Gold == 10000,
                "pipe restore_all keeps gold");

            var cmdBefore = fake.CommandRequests;
            await ExpectThrowsAsync<ArgumentException>(() => channel.CommandAsync(RgssG1Commands.SpeedSet, "1"), "pipe invalid speed rejected before send");
            Check(fake.CommandRequests == cmdBefore && !channel.Faulted, "pipe invalid speed did not reach probe");
            Check(channel.Sequence == 14 && fake.TotalResponses == 14, "pipe sequence/response count exact 14");
        });

        // Response tampering: MAC / nonce(resigned) / seq(resigned) must fail host verification and fault channel with no retry.
        foreach (var fault in new[] { FakeProbeFault.TamperMac, FakeProbeFault.TamperNonceResign, FakeProbeFault.TamperSeqResign })
        {
            var f = fault;
            await SessionRunAsync(new FakeProbeOptions { Fault = f }, 6500, async (channel, fake) =>
            {
                await channel.PingAsync();
                await channel.CapabilitiesAsync();
                await ExpectThrowsAsync<InvalidDataException>(() => channel.StateReadAsync(), $"fault {f} rejected by host");
                Check(channel.Faulted, $"fault {f} faults channel");
                await ExpectThrowsAsync<InvalidOperationException>(() => channel.CommandAsync(RgssG1Commands.ToggleGod), $"fault {f} blocks further sends");
                Check(fake.CommandRequests == 1, $"fault {f} no automatic retry (1 command reached probe)");
            });
        }

        // Timeout: fake probe delays command response 1200ms, channel timeout 300ms -> TimeoutException, faulted, no retry.
        await SessionRunAsync(new FakeProbeOptions { Fault = FakeProbeFault.DelayResponse, DelayMs = 1200 }, 300, async (channel, fake) =>
        {
            await channel.PingAsync();
            await channel.CapabilitiesAsync();
            var sw = Stopwatch.StartNew();
            await ExpectThrowsAsync<TimeoutException>(() => channel.StateReadAsync(), "pipe delayed response times out");
            sw.Stop();
            Check(sw.ElapsedMilliseconds >= 250 && sw.ElapsedMilliseconds < 1100, "pipe timeout bounded (~300ms)");
            Check(channel.Faulted, "pipe timeout faults channel");
            await ExpectThrowsAsync<InvalidOperationException>(() => channel.CommandAsync(RgssG1Commands.ToggleGod), "pipe timeout blocks retry");
            Check(fake.CommandRequests == 1, "pipe timeout did not auto retry (1 command reached probe)");
        });

        // Caller-side cancellation while a command is in flight: must fault the channel and allow no retry.
        await SessionRunAsync(new FakeProbeOptions { Fault = FakeProbeFault.DelayResponse, DelayMs = 1200 }, 6500, async (channel, fake) =>
        {
            await channel.PingAsync();
            await channel.CapabilitiesAsync();
            using var cts = new CancellationTokenSource(100);
            await ExpectThrowsAsync<OperationCanceledException>(() => channel.StateReadAsync(cts.Token), "in-flight caller cancellation surfaces OCE");
            Check(channel.Faulted && !channel.Ready, "in-flight cancellation faults channel and Ready false");
            await ExpectThrowsAsync<InvalidOperationException>(() => channel.CommandAsync(RgssG1Commands.ToggleGod), "cancelled session blocks further commands");
            Check(fake.CommandRequests == 1, "cancelled session no auto retry (1 command reached probe)");
        });

        // Transport dispose while a command is in flight: must fault and block reuse.
        {
            var token2 = BridgeSessionToken.Create();
            var server2 = new BridgeOutboundPipeServer(token2, 6500);
            var channel2 = new RgssG1CommandChannel(token2, server2);
            var accept2 = channel2.WaitForConnectionAsync();
            await using var fake2 = new FakeRgssProbeClient(server2.PipeName, token2, new FakeProbeOptions { Fault = FakeProbeFault.DelayResponse, DelayMs = 1200 });
            await fake2.StartAsync();
            await accept2.WaitAsync(TimeSpan.FromSeconds(5));
            await channel2.PingAsync();
            await channel2.CapabilitiesAsync();
            var commandTask = channel2.CommandAsync(RgssG1Commands.ToggleGod);
            await Task.Delay(100);
            await server2.DisposeAsync();
            var disposedFault = false;
            try { await commandTask; }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or IOException or TimeoutException)
            {
                disposedFault = channel2.Faulted && !channel2.Ready;
            }
            Check(disposedFault, "transport dispose in-flight faults channel");
            await ExpectThrowsAsync<InvalidOperationException>(() => channel2.CommandAsync(RgssG1Commands.ToggleGod), "transport-disposed session blocks retry");
            await channel2.DisposeAsync();
            await server2.DisposeAsync();
        }

        // Signed unknown result: Unknown blocks mutations until state_read verifies and clears it.
        await SessionRunAsync(new FakeProbeOptions { Fault = FakeProbeFault.ReturnUnknownOnce }, 6500, async (channel, fake) =>
        {
            await channel.PingAsync();
            await channel.CapabilitiesAsync();
            var r = await channel.CommandAsync(RgssG1Commands.ToggleGod);
            Check(!r.Ok && r.Code == "unknown", "signed unknown response surfaced");
            Check(channel.Unknown && channel.Ready, "unknown sets Unknown without transport Faulted");
            await ExpectThrowsAsync<InvalidOperationException>(() => channel.CommandAsync(RgssG1Commands.ToggleGod), "mutation blocked while result unknown");
            var st = await channel.StateReadAsync();
            Check(!channel.Unknown && !st.God && st.Gold == 0, "state_read clears Unknown and shows mutation not applied");
            Check(fake.CommandRequests == 2, "state_read after unknown queried once, no hidden retry");
        });

        // A1：变更命令收到签名 busy -> 原样返回、Unknown=false、通道 Ready、无自动重试；随后显式重试成功。
        var busySink = new ListAuditSink();
        await SessionRunAsync(new FakeProbeOptions { ReturnBusyOnce = true }, 6500, async (channel, fake) =>
        {
            await channel.PingAsync();
            await channel.CapabilitiesAsync();
            var busy = await channel.CommandAsync(RgssG1Commands.ToggleGod);
            Check(!busy.Ok && busy.Code == RgssG1ResponseCodes.Busy, "A1 busy response surfaced unchanged");
            Check(!channel.Unknown && !channel.Faulted && channel.Ready, "A1 busy keeps Unknown=false, not Faulted, channel Ready");
            Check(fake.CommandRequests == 1, "A1 busy no automatic retry (1 command reached probe)");
            var retry = await channel.CommandAsync(RgssG1Commands.ToggleGod);
            Check(retry.Ok && retry.Code == BridgeErrorCodes.Ok, "A1 explicit retry after busy succeeds");
            var st = await channel.StateReadAsync();
            Check(st.God && st.Modified == 1 && fake.CommandRequests == 3, "A1 explicit retry applied exactly once and no hidden retry");
            Check(busySink.Snapshot().Any(e => e.Kind == "g1_action" && e.Action == RgssG1Commands.ToggleGod &&
                                               e.Code == RgssG1ResponseCodes.Busy && e.Result == "not_started" && !e.Ok),
                "A1 busy audit result not_started");
        }, sink: busySink);

        // A2：变更命令收到签名 timeout_not_started -> 确定未执行、Unknown=false、Ready、无自动重试；随后显式重试成功。
        await SessionRunAsync(new FakeProbeOptions { ReturnTimeoutNotStartedOnce = true }, 6500, async (channel, fake) =>
        {
            await channel.PingAsync();
            await channel.CapabilitiesAsync();
            var notStarted = await channel.CommandAsync(RgssG1Commands.GoldAdd10000);
            Check(!notStarted.Ok && notStarted.Code == RgssG1ResponseCodes.TimeoutNotStarted, "A2 timeout_not_started response surfaced unchanged");
            Check(!channel.Unknown && !channel.Faulted && channel.Ready, "A2 timeout_not_started keeps Unknown=false, not Faulted, channel Ready");
            Check(fake.CommandRequests == 1, "A2 timeout_not_started no automatic retry (1 command reached probe)");
            var retry = await channel.CommandAsync(RgssG1Commands.GoldAdd10000);
            Check(retry.Ok && retry.Code == BridgeErrorCodes.Ok, "A2 explicit retry after timeout_not_started succeeds");
            var st = await channel.StateReadAsync();
            Check(st.Gold == 10000 && st.Modified == 0 && fake.CommandRequests == 3,
                "A2 explicit retry applied exactly once (gold 10000, no hidden retry)");
        });

        // A3：变更命令先应用再返回 unknown -> Unknown=true、后续变更被拒、成功 state_read 见到变更并清除 Unknown。
        await SessionRunAsync(new FakeProbeOptions { ReturnUnknownAfterApplyOnce = true }, 6500, async (channel, fake) =>
        {
            await channel.PingAsync();
            await channel.CapabilitiesAsync();
            var r = await channel.CommandAsync(RgssG1Commands.ToggleGod);
            Check(!r.Ok && r.Code == RgssG1ResponseCodes.Unknown, "A3 unknown-after-apply response surfaced");
            Check(channel.Unknown && !channel.Faulted && channel.Ready, "A3 unknown-after-apply sets Unknown without Faulted");
            Check(fake.CommandRequests == 1, "A3 unknown-after-apply no automatic retry (1 command reached probe)");
            await ExpectThrowsAsync<InvalidOperationException>(() => channel.CommandAsync(RgssG1Commands.ToggleGod), "A3 mutation blocked while Unknown");
            var st = await channel.StateReadAsync();
            Check(!channel.Unknown && st.God && st.Modified == 1,
                "A3 state_read shows applied mutation and clears Unknown");
            Check(fake.CommandRequests == 2, "A3 rejected mutation never reached probe (1 apply + 1 state_read exact)");
        });

        // A5：state_read 收到 busy -> 抛可区分可重试异常、不 Faulted、Unknown 保持原值；成功重试后清除 Unknown。
        await SessionRunAsync(new FakeProbeOptions { ReturnUnknownAfterApplyOnce = true, StateReadBusyOnce = true }, 6500, async (channel, fake) =>
        {
            await channel.PingAsync();
            await channel.CapabilitiesAsync();
            var r = await channel.CommandAsync(RgssG1Commands.ToggleGod);
            Check(!r.Ok && r.Code == RgssG1ResponseCodes.Unknown && channel.Unknown, "A5 setup unknown-after-apply sets Unknown");
            RgssG1NotStartedException? busyException = null;
            try { await channel.StateReadAsync(); }
            catch (RgssG1NotStartedException ex) { busyException = ex; }
            Check(busyException is not null && busyException.ResponseCode == RgssG1ResponseCodes.Busy &&
                  busyException.IsNotStarted && !busyException.IsUnknown,
                "A5 state_read busy throws distinctive retryable busy exception");
            Check(!channel.Faulted && channel.Ready && channel.Unknown && fake.CommandRequests == 2,
                "A5 state_read busy keeps channel Ready/Unknown (no Faulted, no auto retry)");
            var st = await channel.StateReadAsync();
            Check(!channel.Unknown && st.God && st.Modified == 1 && fake.CommandRequests == 3,
                "A5 explicit state_read retry succeeds, sees applied change and clears Unknown");
        });

        // Host audit sink + StateDigest mapping; verify no secrets/state raw/mapName in audit events.
        var sink = new ListAuditSink();
        await SessionRunAsync(new FakeProbeOptions(), 6500, async (channel, fake) =>
        {
            await channel.PingAsync();
            await channel.CapabilitiesAsync();
            await channel.CommandAsync(RgssG1Commands.ToggleGod);
            var st = await channel.StateReadAsync();
            var events = sink.Snapshot();
            Check(events.Any(e => e.Transport == "g1-named-pipe") && events.All(e => e.Transport == "g1-named-pipe"), "audit transport g1-named-pipe");
            var kinds = events.Select(e => e.Kind).ToHashSet(StringComparer.Ordinal);
            Check(kinds.Contains("g1_attach") && kinds.Contains("g1_ping") && kinds.Contains("g1_capabilities") && kinds.Contains("g1_action") && kinds.Contains("g1_state"),
                "audit kinds attach/ping/capabilities/action/state present");
            var stateEvent = events.Last(e => e.Kind == "g1_state");
            Check(stateEvent.StateDigest == RgssG1StateDigest.Compute(st) && stateEvent.StateDigest!.Length == 64,
                "audit stateDigest matches RgssAudit.StateDigest");
            var auditJson = JsonSerializer.Serialize(events);
            Check(!auditJson.Contains("D 标题") && !auditJson.Contains("\"nonce\"", StringComparison.OrdinalIgnoreCase) &&
                  !auditJson.Contains("\"mac\"", StringComparison.OrdinalIgnoreCase) && !auditJson.Contains("\"payload\"", StringComparison.OrdinalIgnoreCase),
                "audit excludes state raw/mapName/nonce/mac/payload");
        }, sink: sink);
        Check(sink.Snapshot().Any(e => e.Kind == "g1_stop"), "audit g1_stop emitted on channel dispose");
    }
}
