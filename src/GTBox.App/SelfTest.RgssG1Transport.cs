using System.IO;
using System.Diagnostics;
using System.Text.Json;
using GTBox.Core.Injection;

namespace GTBox.App;

/// <summary>
/// M4/Core Phase 2：产品 selftest 对迁入 GTBox.Core.Injection 的 G1 宿主组件做真实命名管道自测
/// （Fake 探针仅 selftest 使用；不加载游戏/DLL、不调用 RGSSEval、不监听外部连接；默认路径不启用 G1）。
/// </summary>
public static partial class SelfTest
{
    private static void TestRgssG1OutboundPipe()
    {
        try
        {
            G1OutboundTransportAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            G1Check(false, "G1 outbound pipe selftest unhandled exception: " + ex.GetType().Name + ": " + ex.Message);
        }
    }

    private static void G1Check(bool condition, string name) => Check("M4/Core RGSS G1 管道: " + name, condition, "");

    private static async Task G1ExpectThrowsAsync<T>(Func<Task> action, string name) where T : Exception
    {
        try
        {
            await action().ConfigureAwait(false);
            G1Check(false, name);
        }
        catch (T)
        {
            G1Check(true, name);
        }
        catch (Exception ex)
        {
            G1Check(false, name + " (unexpected " + ex.GetType().Name + ")");
        }
    }

    private static async Task G1SessionRunAsync(FakeProbeOptions options, int requestTimeoutMs, Func<RgssG1CommandChannel, FakeRgssProbeClient, Task> body,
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

    private static async Task G1OutboundTransportAsync()
    {
        // Host connection timeout when no probe connects.
        var token0 = BridgeSessionToken.Create();
        await using (var server0 = new BridgeOutboundPipeServer(token0, 500))
        {
            using var cts = new CancellationTokenSource(200);
            await G1ExpectThrowsAsync<OperationCanceledException>(() => server0.WaitForConnectionAsync(cts.Token), "connection timeout cancels accept");
        }
        var token1 = BridgeSessionToken.Create();
        await using (var server1 = new BridgeOutboundPipeServer(token1, 500, 150))
        {
            var sw1 = Stopwatch.StartNew();
            await G1ExpectThrowsAsync<TimeoutException>(() => server1.WaitForConnectionAsync(), "connection wait internal timeout");
            sw1.Stop();
            G1Check(sw1.ElapsedMilliseconds >= 100 && sw1.ElapsedMilliseconds < 2000, "internal connect timeout bounded (~150ms)");
        }

        // Handshake order: capabilities before ping must be rejected.
        await G1SessionRunAsync(new FakeProbeOptions(), 6500, async (channel, fake) =>
        {
            await G1ExpectThrowsAsync<InvalidOperationException>(() => channel.CapabilitiesAsync(), "capabilities before ping rejected");
            G1Check(!channel.Ready, "channel not ready before ping");
        });

        // Normal M3 session over real named pipe: ping -> capabilities -> fixed commands -> state diff.
        await G1SessionRunAsync(new FakeProbeOptions(), 6500, async (channel, fake) =>
        {
            var ping = await channel.PingAsync();
            G1Check(ping.Ok && ping.Code == "ok" && ping.Payload == "pong", "pipe ping ok");
            var caps = await channel.CapabilitiesAsync();
            G1Check(channel.Ready && caps.Audit == "host" && caps.NotSupported.Contains("apply_text"), "pipe capabilities subset accepted and channel ready");
            var st0 = await channel.StateReadAsync();
            G1Check(st0.Gold == 0 && !st0.God && !st0.Wall && !st0.NoEncounter && st0.Speed == 1 && st0.Modified == 0 &&
                  st0.MapName == "D 标题" && st0.MapId == 96 && st0.CheatModule, "pipe state_read initial");

            var rGold = await channel.CommandAsync(RgssG1Commands.GoldAdd10000);
            G1Check(rGold.Ok && rGold.Code == "ok", "pipe gold command ok");
            var rGod = await channel.CommandAsync(RgssG1Commands.ToggleGod);
            G1Check(rGod.Ok, "pipe toggle_god ok");
            var st1 = await channel.StateReadAsync();
            G1Check(st1.Gold == 10000 && st1.God && st1.Modified == 1, "pipe gold+god state diff");

            await channel.CommandAsync(RgssG1Commands.SpeedSet, "2");
            await channel.CommandAsync(RgssG1Commands.SpeedSet, "4");
            G1Check((await channel.StateReadAsync()).Speed == 4, "pipe speed_set 4 state diff");
            await channel.CommandAsync(RgssG1Commands.ToggleWall);
            await channel.CommandAsync(RgssG1Commands.ToggleNoEncounter);
            var st2 = await channel.StateReadAsync();
            G1Check(st2.God && st2.Wall && st2.NoEncounter && st2.Speed == 4 && st2.Modified == 4, "pipe all modifiers state diff");

            await channel.CommandAsync(RgssG1Commands.RestoreAll);
            var st3 = await channel.StateReadAsync();
            G1Check(!st3.God && !st3.Wall && !st3.NoEncounter && st3.Speed == 1 && st3.Modified == 0 && st3.Gold == 10000,
                "pipe restore_all keeps gold");

            var cmdBefore = fake.CommandRequests;
            await G1ExpectThrowsAsync<ArgumentException>(() => channel.CommandAsync(RgssG1Commands.SpeedSet, "1"), "pipe invalid speed rejected before send");
            G1Check(fake.CommandRequests == cmdBefore && !channel.Faulted, "pipe invalid speed did not reach probe");
            G1Check(channel.Sequence == 14 && fake.TotalResponses == 14, "pipe sequence/response count exact 14");
        });

        // Response tampering: MAC / nonce(resigned) / seq(resigned) must fail host verification and fault channel with no retry.
        foreach (var fault in new[] { FakeProbeFault.TamperMac, FakeProbeFault.TamperNonceResign, FakeProbeFault.TamperSeqResign })
        {
            var f = fault;
            await G1SessionRunAsync(new FakeProbeOptions { Fault = f }, 6500, async (channel, fake) =>
            {
                await channel.PingAsync();
                await channel.CapabilitiesAsync();
                await G1ExpectThrowsAsync<InvalidDataException>(() => channel.StateReadAsync(), $"fault {f} rejected by host");
                G1Check(channel.Faulted, $"fault {f} faults channel");
                await G1ExpectThrowsAsync<InvalidOperationException>(() => channel.CommandAsync(RgssG1Commands.ToggleGod), $"fault {f} blocks further sends");
                G1Check(fake.CommandRequests == 1, $"fault {f} no automatic retry (1 command reached probe)");
            });
        }

        // Timeout: fake probe delays command response 1200ms, channel timeout 300ms -> TimeoutException, faulted, no retry.
        await G1SessionRunAsync(new FakeProbeOptions { Fault = FakeProbeFault.DelayResponse, DelayMs = 1200 }, 300, async (channel, fake) =>
        {
            await channel.PingAsync();
            await channel.CapabilitiesAsync();
            var sw = Stopwatch.StartNew();
            await G1ExpectThrowsAsync<TimeoutException>(() => channel.StateReadAsync(), "pipe delayed response times out");
            sw.Stop();
            G1Check(sw.ElapsedMilliseconds >= 250 && sw.ElapsedMilliseconds < 1100, "pipe timeout bounded (~300ms)");
            G1Check(channel.Faulted, "pipe timeout faults channel");
            await G1ExpectThrowsAsync<InvalidOperationException>(() => channel.CommandAsync(RgssG1Commands.ToggleGod), "pipe timeout blocks retry");
            G1Check(fake.CommandRequests == 1, "pipe timeout did not auto retry (1 command reached probe)");
        });

        // Caller-side cancellation while a command is in flight: must fault the channel and allow no retry.
        await G1SessionRunAsync(new FakeProbeOptions { Fault = FakeProbeFault.DelayResponse, DelayMs = 1200 }, 6500, async (channel, fake) =>
        {
            await channel.PingAsync();
            await channel.CapabilitiesAsync();
            using var cts = new CancellationTokenSource(100);
            await G1ExpectThrowsAsync<OperationCanceledException>(() => channel.StateReadAsync(cts.Token), "in-flight caller cancellation surfaces OCE");
            G1Check(channel.Faulted && !channel.Ready, "in-flight cancellation faults channel and Ready false");
            await G1ExpectThrowsAsync<InvalidOperationException>(() => channel.CommandAsync(RgssG1Commands.ToggleGod), "cancelled session blocks further commands");
            G1Check(fake.CommandRequests == 1, "cancelled session no auto retry (1 command reached probe)");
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
            G1Check(disposedFault, "transport dispose in-flight faults channel");
            await G1ExpectThrowsAsync<InvalidOperationException>(() => channel2.CommandAsync(RgssG1Commands.ToggleGod), "transport-disposed session blocks retry");
            await channel2.DisposeAsync();
            await server2.DisposeAsync();
        }

        // Signed unknown result: Unknown blocks mutations until state_read verifies and clears it.
        await G1SessionRunAsync(new FakeProbeOptions { Fault = FakeProbeFault.ReturnUnknownOnce }, 6500, async (channel, fake) =>
        {
            await channel.PingAsync();
            await channel.CapabilitiesAsync();
            var r = await channel.CommandAsync(RgssG1Commands.ToggleGod);
            G1Check(!r.Ok && r.Code == "unknown", "signed unknown response surfaced");
            G1Check(channel.Unknown && channel.Ready, "unknown sets Unknown without transport Faulted");
            await G1ExpectThrowsAsync<InvalidOperationException>(() => channel.CommandAsync(RgssG1Commands.ToggleGod), "mutation blocked while result unknown");
            var st = await channel.StateReadAsync();
            G1Check(!channel.Unknown && !st.God && st.Gold == 0, "state_read clears Unknown and shows mutation not applied");
            G1Check(fake.CommandRequests == 2, "state_read after unknown queried once, no hidden retry");
        });

        // A1：变更命令收到签名 busy -> 原样返回、Unknown=false、通道 Ready、无自动重试；随后显式重试成功。
        var busySink = new ListAuditSink();
        await G1SessionRunAsync(new FakeProbeOptions { ReturnBusyOnce = true }, 6500, async (channel, fake) =>
        {
            await channel.PingAsync();
            await channel.CapabilitiesAsync();
            var busy = await channel.CommandAsync(RgssG1Commands.ToggleGod);
            G1Check(!busy.Ok && busy.Code == RgssG1ResponseCodes.Busy, "A1 busy response surfaced unchanged");
            G1Check(!channel.Unknown && !channel.Faulted && channel.Ready, "A1 busy keeps Unknown=false, not Faulted, channel Ready");
            G1Check(fake.CommandRequests == 1, "A1 busy no automatic retry (1 command reached probe)");
            var retry = await channel.CommandAsync(RgssG1Commands.ToggleGod);
            G1Check(retry.Ok && retry.Code == BridgeErrorCodes.Ok, "A1 explicit retry after busy succeeds");
            var st = await channel.StateReadAsync();
            G1Check(st.God && st.Modified == 1 && fake.CommandRequests == 3, "A1 explicit retry applied exactly once and no hidden retry");
            G1Check(busySink.Snapshot().Any(e => e.Kind == "g1_action" && e.Action == RgssG1Commands.ToggleGod &&
                                               e.Code == RgssG1ResponseCodes.Busy && e.Result == "not_started" && !e.Ok),
                "A1 busy audit result not_started");
        }, sink: busySink);

        // A2：变更命令收到签名 timeout_not_started -> 确定未执行、Unknown=false、Ready、无自动重试；随后显式重试成功。
        await G1SessionRunAsync(new FakeProbeOptions { ReturnTimeoutNotStartedOnce = true }, 6500, async (channel, fake) =>
        {
            await channel.PingAsync();
            await channel.CapabilitiesAsync();
            var notStarted = await channel.CommandAsync(RgssG1Commands.GoldAdd10000);
            G1Check(!notStarted.Ok && notStarted.Code == RgssG1ResponseCodes.TimeoutNotStarted, "A2 timeout_not_started response surfaced unchanged");
            G1Check(!channel.Unknown && !channel.Faulted && channel.Ready, "A2 timeout_not_started keeps Unknown=false, not Faulted, channel Ready");
            G1Check(fake.CommandRequests == 1, "A2 timeout_not_started no automatic retry (1 command reached probe)");
            var retry = await channel.CommandAsync(RgssG1Commands.GoldAdd10000);
            G1Check(retry.Ok && retry.Code == BridgeErrorCodes.Ok, "A2 explicit retry after timeout_not_started succeeds");
            var st = await channel.StateReadAsync();
            G1Check(st.Gold == 10000 && st.Modified == 0 && fake.CommandRequests == 3,
                "A2 explicit retry applied exactly once (gold 10000, no hidden retry)");
        });

        // A3：变更命令先应用再返回 unknown -> Unknown=true、后续变更被拒、成功 state_read 见到变更并清除 Unknown。
        await G1SessionRunAsync(new FakeProbeOptions { ReturnUnknownAfterApplyOnce = true }, 6500, async (channel, fake) =>
        {
            await channel.PingAsync();
            await channel.CapabilitiesAsync();
            var r = await channel.CommandAsync(RgssG1Commands.ToggleGod);
            G1Check(!r.Ok && r.Code == RgssG1ResponseCodes.Unknown, "A3 unknown-after-apply response surfaced");
            G1Check(channel.Unknown && !channel.Faulted && channel.Ready, "A3 unknown-after-apply sets Unknown without Faulted");
            G1Check(fake.CommandRequests == 1, "A3 unknown-after-apply no automatic retry (1 command reached probe)");
            await G1ExpectThrowsAsync<InvalidOperationException>(() => channel.CommandAsync(RgssG1Commands.ToggleGod), "A3 mutation blocked while Unknown");
            var st = await channel.StateReadAsync();
            G1Check(!channel.Unknown && st.God && st.Modified == 1,
                "A3 state_read shows applied mutation and clears Unknown");
            G1Check(fake.CommandRequests == 2, "A3 rejected mutation never reached probe (1 apply + 1 state_read exact)");
        });

        // A5：state_read 收到 busy -> 抛可区分可重试异常、不 Faulted、Unknown 保持原值；成功重试后清除 Unknown。
        await G1SessionRunAsync(new FakeProbeOptions { ReturnUnknownAfterApplyOnce = true, StateReadBusyOnce = true }, 6500, async (channel, fake) =>
        {
            await channel.PingAsync();
            await channel.CapabilitiesAsync();
            var r = await channel.CommandAsync(RgssG1Commands.ToggleGod);
            G1Check(!r.Ok && r.Code == RgssG1ResponseCodes.Unknown && channel.Unknown, "A5 setup unknown-after-apply sets Unknown");
            RgssG1NotStartedException? busyException = null;
            try { await channel.StateReadAsync(); }
            catch (RgssG1NotStartedException ex) { busyException = ex; }
            G1Check(busyException is not null && busyException.ResponseCode == RgssG1ResponseCodes.Busy &&
                  busyException.IsNotStarted && !busyException.IsUnknown,
                "A5 state_read busy throws distinctive retryable busy exception");
            G1Check(!channel.Faulted && channel.Ready && channel.Unknown && fake.CommandRequests == 2,
                "A5 state_read busy keeps channel Ready/Unknown (no Faulted, no auto retry)");
            var st = await channel.StateReadAsync();
            G1Check(!channel.Unknown && st.God && st.Modified == 1 && fake.CommandRequests == 3,
                "A5 explicit state_read retry succeeds, sees applied change and clears Unknown");
        });

        // Host audit sink + StateDigest mapping; verify no secrets/state raw/mapName in audit events.
        var sink = new ListAuditSink();
        await G1SessionRunAsync(new FakeProbeOptions(), 6500, async (channel, fake) =>
        {
            await channel.PingAsync();
            await channel.CapabilitiesAsync();
            await channel.CommandAsync(RgssG1Commands.ToggleGod);
            var st = await channel.StateReadAsync();
            var events = sink.Snapshot();
            G1Check(events.Any(e => e.Transport == "g1-named-pipe") && events.All(e => e.Transport == "g1-named-pipe"), "audit transport g1-named-pipe");
            var kinds = events.Select(e => e.Kind).ToHashSet(StringComparer.Ordinal);
            G1Check(kinds.Contains("g1_attach") && kinds.Contains("g1_ping") && kinds.Contains("g1_capabilities") && kinds.Contains("g1_action") && kinds.Contains("g1_state"),
                "audit kinds attach/ping/capabilities/action/state present");
            var stateEvent = events.Last(e => e.Kind == "g1_state");
            G1Check(stateEvent.StateDigest == RgssG1StateDigest.Compute(st) && stateEvent.StateDigest!.Length == 64,
                "audit stateDigest matches RgssAudit.StateDigest");
            var auditJson = JsonSerializer.Serialize(events);
            G1Check(!auditJson.Contains("D 标题") && !auditJson.Contains("\"nonce\"", StringComparison.OrdinalIgnoreCase) &&
                  !auditJson.Contains("\"mac\"", StringComparison.OrdinalIgnoreCase) && !auditJson.Contains("\"payload\"", StringComparison.OrdinalIgnoreCase),
                "audit excludes state raw/mapName/nonce/mac/payload");
        }, sink: sink);
        G1Check(sink.Snapshot().Any(e => e.Kind == "g1_stop"), "audit g1_stop emitted on channel dispose");
    }
}
