using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using GTBox.Core.Injection;

namespace GTBox.Experimental.RgssG1M3;

/// <summary>
/// M3.5 队列时序联测：C# Host-Outbound 宿主 + x86 FPC 队列宿主（假 RGSS301）。
/// 覆盖 1000ms pending 超时→timeout_not_started（晚到 WM_APP+78 不执行）、
/// 5000ms running 超时→unknown、running 时 state_read busy、完成后 state_read 核对并清除 Unknown。
/// 不加载真实游戏、不注入产品；只是实验队列验证。
/// </summary>
public static class FpcQueueIntegrationTests
{
    private static int _passed;
    private static int _failed;

    private static void Check(bool condition, string name)
    {
        if (condition) { _passed++; Console.WriteLine("PASS " + name); }
        else { _failed++; Console.WriteLine("FAIL " + name); }
    }

    public static async Task<int> RunAsync(string realDll, string fakeRgssDll, string hostExe)
    {
        _passed = 0;
        _failed = 0;
        var token = BridgeSessionToken.Create();
        await using var server = new BridgeOutboundPipeServer(token, 6500, 3000);
        await using var channel = new RgssG1CommandChannel(token, server);
        var acceptTask = channel.WaitForConnectionAsync();
        var tag = Guid.NewGuid().ToString("N");
        var statePath = Path.Combine(Path.GetTempPath(), "g1m3-queue-" + tag + "-state.json");
        var stopFile = Path.Combine(Path.GetTempPath(), "g1m3-queue-" + tag + ".stop");
        var pauseFile = Path.Combine(Path.GetTempPath(), "g1m3-queue-" + tag + ".pause");
        var delayFile = Path.Combine(Path.GetTempPath(), "g1m3-queue-" + tag + ".delay");
        foreach (var f in new[] { statePath, stopFile, pauseFile, pauseFile + ".active", delayFile })
            try { if (File.Exists(f)) File.Delete(f); } catch { }

        var keyBytes = token.CopyKey();
        string keyHex;
        try { keyHex = Convert.ToHexString(keyBytes).ToLowerInvariant(); }
        finally { CryptographicOperations.ZeroMemory(keyBytes); }
        var psi = new ProcessStartInfo
        {
            FileName = hostExe, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add(realDll);
        psi.ArgumentList.Add(fakeRgssDll);
        psi.ArgumentList.Add(server.PipeName);
        psi.ArgumentList.Add(token.SessionId);
        psi.ArgumentList.Add(keyHex);
        psi.ArgumentList.Add(statePath);
        psi.ArgumentList.Add(stopFile);
        psi.ArgumentList.Add(pauseFile);
        psi.ArgumentList.Add("1800");
        psi.Environment["G1_FAKE_EVAL_DELAY_MS"] = "6200";
        psi.Environment["G1_FAKE_DELAY_FILE"] = delayFile;
        using var proc = new Process { StartInfo = psi };
        int exit = -1;
        string stdout = "", stderr = "";
        bool timedOut = false;
        try
        {
            if (!proc.Start()) { Console.WriteLine("QUEUE_HOST_SPAWN_FAILED"); _failed++; return Finish(); }
            var outTask = proc.StandardOutput.ReadToEndAsync();
            var errTask = proc.StandardError.ReadToEndAsync();
            try
            {
                await acceptTask.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
                Check(await WaitFileAsync(stopFile + ".ready", true, 5000).ConfigureAwait(false), "queue host ready marker");
                var ping = await channel.PingAsync().ConfigureAwait(false);
                var caps = await channel.CapabilitiesAsync().ConfigureAwait(false);
                Check(ping.Ok && ping.Payload == "pong", "queue ping over named pipe");
                Check(channel.Ready && caps.Audit == "host", "queue capabilities accepted");
                var st0 = await channel.StateReadAsync().ConfigureAwait(false);
                Check(st0.MapId == 96 && st0.MapName == "[FAKE] D 标题" && !st0.God && st0.Modified == 0 && st0.CheatModule,
                    "queue initial state via fake RGSS/state file");

                // 0) 状态文件删除失败：持有不共享删除的句柄，state_read 必须失败关闭为 unavailable 且通道仍可用。
                bool unavailable = false;
                using (var hold = new FileStream(statePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    try { await channel.StateReadAsync().ConfigureAwait(false); }
                    catch (InvalidDataException ex) { unavailable = ex.Message.Contains("unavailable", StringComparison.Ordinal); }
                }
                Check(unavailable, "state_read fails closed when state file cannot be deleted");
                Check(channel.Ready && !channel.Faulted, "state_read unavailable keeps channel ready");
                var stAfterUnlock = await channel.StateReadAsync().ConfigureAwait(false);
                Check(stAfterUnlock.Ok && !stAfterUnlock.God && stAfterUnlock.MapId == 96,
                    "state_read recovers after state file unlock");

                // 1) UI 泵暂停 1800ms：toggle_god 在队列等待 1000ms 后返回 timeout_not_started，晚到 WM_APP+78 不执行。
                File.WriteAllText(pauseFile, "pause");
                Check(await WaitFileAsync(pauseFile + ".active", true, 5000).ConfigureAwait(false), "host message pump paused (active marker)");
                var swPending = Stopwatch.StartNew();
                var pendingResp = await channel.CommandAsync(RgssG1Commands.ToggleGod).ConfigureAwait(false);
                swPending.Stop();
                Check(!pendingResp.Ok && pendingResp.Code == RgssG1ResponseCodes.TimeoutNotStarted,
                    "paused UI returns timeout_not_started");
                Check(swPending.ElapsedMilliseconds is >= 850 and <= 1700,
                    $"timeout_not_started latency ~1000ms (actual {swPending.ElapsedMilliseconds}ms)");
                Check(!channel.Unknown && channel.Ready && !channel.Faulted,
                    "timeout_not_started does not set Unknown/Faulted and channel stays ready");
                Check(await WaitFileAsync(pauseFile + ".active", false, 5000).ConfigureAwait(false), "host message pump resumed");
                await Task.Delay(350).ConfigureAwait(false);
                var stAfterLate = await channel.StateReadAsync().ConfigureAwait(false);
                Check(!stAfterLate.God && stAfterLate.Modified == 0,
                    "late WM_APP+78 after timeout_not_started was not executed");
                var retryResp = await channel.CommandAsync(RgssG1Commands.ToggleGod).ConfigureAwait(false);
                var stRetry = await channel.StateReadAsync().ConfigureAwait(false);
                Check(retryResp.Ok && retryResp.Code == "ok" && stRetry.God && stRetry.Modified == 1,
                    "explicit retry after timeout_not_started executes exactly once");
                await channel.CommandAsync(RgssG1Commands.RestoreAll).ConfigureAwait(false);
                var stReset = await channel.StateReadAsync().ConfigureAwait(false);
                Check(!stReset.God && stReset.Modified == 0, "restore_all after pending-timeout retry resets state");

                // 2) 慢 Eval 6200ms：5000ms 返回 unknown；运行中 state_read 返回 busy 且不 Faulted；完成后核对。
                File.WriteAllText(delayFile, "delay");
                var swUnknown = Stopwatch.StartNew();
                var unknownResp = await channel.CommandAsync(RgssG1Commands.ToggleGod).ConfigureAwait(false);
                swUnknown.Stop();
                Check(!unknownResp.Ok && unknownResp.Code == RgssG1ResponseCodes.Unknown,
                    "slow RGSSEval returns unknown");
                Check(swUnknown.ElapsedMilliseconds is >= 4700 and <= 6300,
                    $"unknown latency ~5000ms (actual {swUnknown.ElapsedMilliseconds}ms)");
                Check(channel.Unknown && channel.Ready && !channel.Faulted, "unknown sets Unknown gate, channel not faulted");
                bool busyDuring = false;
                string busyCode = "";
                try
                {
                    await channel.StateReadAsync().ConfigureAwait(false);
                }
                catch (RgssG1NotStartedException ex)
                {
                    busyDuring = ex.IsNotStarted && ex.ResponseCode == RgssG1ResponseCodes.Busy;
                    busyCode = ex.ResponseCode;
                }
                Check(busyDuring, $"state_read while slow Eval is still running returns busy (actual {busyCode})");
                Check(channel.Unknown && !channel.Faulted, "state_read busy keeps Unknown and does not fault channel");
                await Task.Delay(2200).ConfigureAwait(false);
                var stAfterUnknown = await channel.StateReadAsync().ConfigureAwait(false);
                Check(stAfterUnknown.God && stAfterUnknown.Modified == 1 && !channel.Unknown,
                    "state_read after slow Eval completes sees toggle applied and clears Unknown");
                await channel.CommandAsync(RgssG1Commands.RestoreAll).ConfigureAwait(false);
                var stFinal = await channel.StateReadAsync().ConfigureAwait(false);
                Check(!stFinal.God && !stFinal.Wall && !stFinal.NoEncounter && stFinal.Speed == 1 && stFinal.Modified == 0,
                    "restore_all after unknown reconciliation resets state");
                Check(channel.Sequence >= 13, $"queue session sequence advanced through signed requests (actual {channel.Sequence})");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"QUEUE_SESSION_EXCEPTION {ex.GetType().Name}: {ex.Message}");
                _failed++;
            }
            finally
            {
                try { File.WriteAllText(stopFile, "stop"); } catch { }
            }
            if (!proc.WaitForExit(15000)) { timedOut = true; try { proc.Kill(true); } catch { } }
            try { stdout = await outTask.ConfigureAwait(false); } catch (Exception ex) { stdout = "read out failed: " + ex.Message; }
            try { stderr = await errTask.ConfigureAwait(false); } catch (Exception ex) { stderr = "read err failed: " + ex.Message; }
            try { exit = proc.ExitCode; } catch { exit = -1; }
        }
        finally
        {
            foreach (var f in new[] { statePath, stopFile, stopFile + ".ready", pauseFile, pauseFile + ".active", delayFile })
                try { if (File.Exists(f)) File.Delete(f); } catch { }
        }
        Console.WriteLine($"QUEUE_HOST_EXIT={exit} QUEUE_HOST_TIMED_OUT={timedOut}");
        Console.WriteLine("QUEUE_HOST_STDERR_BEGIN");
        Console.WriteLine(stderr);
        Console.WriteLine("QUEUE_HOST_STDERR_END");
        Console.WriteLine("QUEUE_HOST_STDOUT_BEGIN");
        Console.WriteLine(stdout);
        Console.WriteLine("QUEUE_HOST_STDOUT_END");
        Check(exit == 0 && !timedOut && string.IsNullOrEmpty(stderr), "queue host clean exit and empty stderr");
        Check(stdout.Contains("G1_INIT=0", StringComparison.Ordinal) &&
              stdout.Contains("STUB_MODE=0", StringComparison.Ordinal) &&
              stdout.Contains("AUTH_AFTER_G1=-2020", StringComparison.Ordinal) &&
              stdout.Contains("G1_STOP=0", StringComparison.Ordinal) &&
              stdout.Contains("ALL_OK=True", StringComparison.Ordinal),
            "queue host G1InitV2/Auth-locked/G1Stop lifecycle");
        return Finish();
    }

    private static int Finish()
    {
        Console.WriteLine($"RESULT passed={_passed} failed={_failed}");
        Console.WriteLine(_failed == 0 ? "ALL_TESTS_PASSED" : "TESTS_FAILED");
        return _failed == 0 ? 0 : 1;
    }

    private static async Task<bool> WaitFileAsync(string path, bool wantExists, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (File.Exists(path) == wantExists) return true;
            await Task.Delay(10).ConfigureAwait(false);
        }
        return File.Exists(path) == wantExists;
    }
}
