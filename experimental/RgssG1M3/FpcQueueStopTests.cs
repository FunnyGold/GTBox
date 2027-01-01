using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using GTBox.Core.Injection;

namespace GTBox.Experimental.RgssG1M3;

/// <summary>
/// M3.5 停止语义测试：queue host 的后台线程在收到 stopG1 文件时调用 GTBoxRgssG1Stop，
/// 验证 pending 时 G1Stop=0（快速取消）、running 时 G1Stop=-2106（等 1.5s 超时、保留状态）、
/// Ruby 完成后再次 G1Stop=0。只使用假 RGSS/实验宿主，不加载真实游戏/不注入产品。
/// </summary>
public static class FpcQueueStopTests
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
        await RunPendingStopAsync(realDll, fakeRgssDll, hostExe).ConfigureAwait(false);
        await RunRunningStopAsync(realDll, fakeRgssDll, hostExe).ConfigureAwait(false);
        await RunPendingDisableAsync(realDll, fakeRgssDll, hostExe).ConfigureAwait(false);
        await RunRunningDisableAsync(realDll, fakeRgssDll, hostExe).ConfigureAwait(false);
        Console.WriteLine($"RESULT passed={_passed} failed={_failed}");
        Console.WriteLine(_failed == 0 ? "ALL_TESTS_PASSED" : "TESTS_FAILED");
        return _failed == 0 ? 0 : 1;
    }

    private static async Task RunPendingStopAsync(string realDll, string fakeRgssDll, string hostExe)
    {
        Console.WriteLine("=== pending-stop ===");
        var token = BridgeSessionToken.Create();
        await using var server = new BridgeOutboundPipeServer(token, 6500, 3000);
        await using var channel = new RgssG1CommandChannel(token, server);
        var acceptTask = channel.WaitForConnectionAsync();
        var tag = Guid.NewGuid().ToString("N");
        var statePath = Path.Combine(Path.GetTempPath(), "g1m3-qstop-" + tag + "-state.json");
        var stopFile = Path.Combine(Path.GetTempPath(), "g1m3-qstop-" + tag + ".stop");
        var pauseFile = Path.Combine(Path.GetTempPath(), "g1m3-qstop-" + tag + ".pause");
        var stopG1File = Path.Combine(Path.GetTempPath(), "g1m3-qstop-" + tag + ".stopg1");
        var rcFile = stopG1File + ".rc";
        foreach (var f in new[] { statePath, stopFile, stopFile + ".ready", pauseFile, pauseFile + ".active", stopG1File, rcFile })
            try { if (File.Exists(f)) File.Delete(f); } catch { }
        var keyHex = KeyHex(token);
        var psi = BuildPsi(hostExe, realDll, fakeRgssDll, server.PipeName, token.SessionId, keyHex, statePath, stopFile, pauseFile, "2500", stopG1File);
        using var proc = new Process { StartInfo = psi };
        try
        {
            if (!proc.Start()) { Check(false, "pending host start"); return; }
            var outTask = proc.StandardOutput.ReadToEndAsync();
            var errTask = proc.StandardError.ReadToEndAsync();
            await acceptTask.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            Check(await WaitFileAsync(stopFile + ".ready", true, 5000).ConfigureAwait(false), "pending host ready");
            await channel.PingAsync().ConfigureAwait(false);
            await channel.CapabilitiesAsync().ConfigureAwait(false);
            var st0 = await channel.StateReadAsync().ConfigureAwait(false);
            Check(st0.MapId == 96 && !st0.God, "pending initial state");

            File.WriteAllText(pauseFile, "pause");
            Check(await WaitFileAsync(pauseFile + ".active", true, 5000).ConfigureAwait(false), "pending host pump paused");
            using var cts = new CancellationTokenSource(2500);
            var cmdTask = channel.CommandAsync(RgssG1Commands.ToggleGod, "", cts.Token);
            await Task.Delay(200).ConfigureAwait(false);
            var swStop = Stopwatch.StartNew();
            File.WriteAllText(stopG1File, "stop");
            var rcText = await WaitFileContentAsync(rcFile, 4000).ConfigureAwait(false);
            swStop.Stop();
            Check(rcText == "0", $"pending G1Stop returns 0 (actual '{rcText}')");
            Check(swStop.ElapsedMilliseconds < 900, $"pending G1Stop returns promptly (actual {swStop.ElapsedMilliseconds}ms)");
            Check(!proc.HasExited, "process alive after pending G1Stop");
            try { await cmdTask.ConfigureAwait(false); } catch { }
            File.WriteAllText(stopFile, "stop");
            if (!proc.WaitForExit(15000)) { try { proc.Kill(true); } catch { } }
            var stdout = await outTask.ConfigureAwait(false);
            var stderr = await errTask.ConfigureAwait(false);
            Console.WriteLine($"pending host exit={(proc.HasExited ? proc.ExitCode : -1)}");
            Check(proc.HasExited && proc.ExitCode == 0 && string.IsNullOrEmpty(stderr), "pending host clean exit");
            Check(stdout.Contains("G1_INIT=0", StringComparison.Ordinal) && stdout.Contains("G1_STOP=0", StringComparison.Ordinal) &&
                  stdout.Contains("ALL_OK=True", StringComparison.Ordinal), "pending host G1Init/G1Stop lifecycle");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"PENDING_STOP_EXCEPTION {ex.GetType().Name}: {ex.Message}");
            _failed++;
            try { if (!proc.HasExited) proc.Kill(true); } catch { }
        }
        finally
        {
            foreach (var f in new[] { statePath, stopFile, stopFile + ".ready", pauseFile, pauseFile + ".active", stopG1File, rcFile })
                try { if (File.Exists(f)) File.Delete(f); } catch { }
        }
    }

    private static async Task RunRunningStopAsync(string realDll, string fakeRgssDll, string hostExe)
    {
        Console.WriteLine("=== running-stop ===");
        var token = BridgeSessionToken.Create();
        await using var server = new BridgeOutboundPipeServer(token, 6500, 3000);
        await using var channel = new RgssG1CommandChannel(token, server);
        var acceptTask = channel.WaitForConnectionAsync();
        var tag = Guid.NewGuid().ToString("N");
        var statePath = Path.Combine(Path.GetTempPath(), "g1m3-qrst-" + tag + "-state.json");
        var stopFile = Path.Combine(Path.GetTempPath(), "g1m3-qrst-" + tag + ".stop");
        var pauseFile = Path.Combine(Path.GetTempPath(), "g1m3-qrst-" + tag + ".pause");
        var stopG1File = Path.Combine(Path.GetTempPath(), "g1m3-qrst-" + tag + ".stopg1");
        var rcFile = stopG1File + ".rc";
        var delayFile = Path.Combine(Path.GetTempPath(), "g1m3-qrst-" + tag + ".delay");
        foreach (var f in new[] { statePath, stopFile, stopFile + ".ready", pauseFile, pauseFile + ".active", stopG1File, rcFile, delayFile })
            try { if (File.Exists(f)) File.Delete(f); } catch { }
        var keyHex = KeyHex(token);
        var psi = BuildPsi(hostExe, realDll, fakeRgssDll, server.PipeName, token.SessionId, keyHex, statePath, stopFile, pauseFile, "0", stopG1File);
        psi.Environment["G1_FAKE_EVAL_DELAY_MS"] = "6200";
        psi.Environment["G1_FAKE_DELAY_FILE"] = delayFile;
        using var proc = new Process { StartInfo = psi };
        try
        {
            if (!proc.Start()) { Check(false, "running host start"); return; }
            var outTask = proc.StandardOutput.ReadToEndAsync();
            var errTask = proc.StandardError.ReadToEndAsync();
            await acceptTask.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            Check(await WaitFileAsync(stopFile + ".ready", true, 5000).ConfigureAwait(false), "running host ready");
            await channel.PingAsync().ConfigureAwait(false);
            await channel.CapabilitiesAsync().ConfigureAwait(false);
            var st0 = await channel.StateReadAsync().ConfigureAwait(false);
            Check(st0.MapId == 96 && !st0.God, "running initial state");

            File.WriteAllText(delayFile, "delay");
            bool falseOk = false;
            var cmdTask = Task.Run(async () =>
            {
                try
                {
                    var r = await channel.CommandAsync(RgssG1Commands.ToggleGod).ConfigureAwait(false);
                    if (r.Ok && r.Code == "ok") falseOk = true;
                    return r;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"running command ended with {ex.GetType().Name}");
                    return null;
                }
            });
            await Task.Delay(300).ConfigureAwait(false);
            var swStop = Stopwatch.StartNew();
            File.WriteAllText(stopG1File, "stop");
            var rcText = await WaitFileContentAsync(rcFile, 5000).ConfigureAwait(false);
            swStop.Stop();
            Check(rcText == "-2106", $"G1Stop while running returns -2106 (actual '{rcText}')");
            Check(swStop.ElapsedMilliseconds is >= 1200 and <= 2800, $"G1Stop -2106 waits ~1500ms (actual {swStop.ElapsedMilliseconds}ms)");
            Check(!proc.HasExited, "process alive after G1Stop -2106");
            await cmdTask.WaitAsync(TimeSpan.FromSeconds(9)).ConfigureAwait(false);
            Check(!falseOk, "in-flight command during G1Stop -2106 was not falsely reported ok");
            await Task.Delay(300).ConfigureAwait(false);
            try { if (File.Exists(rcFile)) File.Delete(rcFile); } catch { }
            var swRetry = Stopwatch.StartNew();
            File.WriteAllText(stopG1File, "stop2");
            var rcText2 = await WaitFileContentAsync(rcFile, 5000).ConfigureAwait(false);
            swRetry.Stop();
            Check(rcText2 == "0", $"second G1Stop after Ruby completion returns 0 (actual '{rcText2}')");
            Check(swRetry.ElapsedMilliseconds < 3000, $"retry G1Stop completes promptly (actual {swRetry.ElapsedMilliseconds}ms)");
            File.WriteAllText(stopFile, "stop");
            if (!proc.WaitForExit(15000)) { try { proc.Kill(true); } catch { } }
            var stdout = await outTask.ConfigureAwait(false);
            var stderr = await errTask.ConfigureAwait(false);
            Console.WriteLine($"running host exit={(proc.HasExited ? proc.ExitCode : -1)}");
            Check(proc.HasExited && proc.ExitCode == 0 && string.IsNullOrEmpty(stderr), "running host clean exit");
            Check(stdout.Contains("G1_INIT=0", StringComparison.Ordinal) && stdout.Contains("G1_STOP=0", StringComparison.Ordinal) &&
                  stdout.Contains("ALL_OK=True", StringComparison.Ordinal), "running host G1Init/G1Stop lifecycle");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"RUNNING_STOP_EXCEPTION {ex.GetType().Name}: {ex.Message}");
            _failed++;
            try { if (!proc.HasExited) proc.Kill(true); } catch { }
        }
        finally
        {
            foreach (var f in new[] { statePath, stopFile, stopFile + ".ready", pauseFile, pauseFile + ".active", stopG1File, rcFile, delayFile })
                try { if (File.Exists(f)) File.Delete(f); } catch { }
        }
    }

    private static async Task RunPendingDisableAsync(string realDll, string fakeRgssDll, string hostExe)
    {
        Console.WriteLine("=== pending-disable ===");
        var token = BridgeSessionToken.Create();
        await using var server = new BridgeOutboundPipeServer(token, 6500, 3000);
        await using var channel = new RgssG1CommandChannel(token, server);
        var acceptTask = channel.WaitForConnectionAsync();
        var tag = Guid.NewGuid().ToString("N");
        var statePath = Path.Combine(Path.GetTempPath(), "g1m3-qdis-" + tag + "-state.json");
        var stopFile = Path.Combine(Path.GetTempPath(), "g1m3-qdis-" + tag + ".stop");
        var pauseFile = Path.Combine(Path.GetTempPath(), "g1m3-qdis-" + tag + ".pause");
        var stopG1File = Path.Combine(Path.GetTempPath(), "g1m3-qdis-" + tag + ".stopg1");
        var rcFile = stopG1File + ".rc";
        var authFile = stopG1File + ".auth";
        foreach (var f in new[] { statePath, stopFile, stopFile + ".ready", pauseFile, pauseFile + ".active", stopG1File, rcFile, authFile })
            try { if (File.Exists(f)) File.Delete(f); } catch { }
        var psi = BuildPsi(hostExe, realDll, fakeRgssDll, server.PipeName, token.SessionId, KeyHex(token), statePath, stopFile, pauseFile, "2500", stopG1File, "disable");
        using var proc = new Process { StartInfo = psi };
        try
        {
            if (!proc.Start()) { Check(false, "pending-disable host start"); return; }
            var outTask = proc.StandardOutput.ReadToEndAsync();
            var errTask = proc.StandardError.ReadToEndAsync();
            await acceptTask.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            Check(await WaitFileAsync(stopFile + ".ready", true, 5000).ConfigureAwait(false), "pending-disable host ready");
            await channel.PingAsync().ConfigureAwait(false);
            await channel.CapabilitiesAsync().ConfigureAwait(false);
            var st0 = await channel.StateReadAsync().ConfigureAwait(false);
            Check(st0.MapId == 96 && !st0.God, "pending-disable initial state");
            File.WriteAllText(pauseFile, "pause");
            Check(await WaitFileAsync(pauseFile + ".active", true, 5000).ConfigureAwait(false), "pending-disable host pump paused");
            using var cts = new CancellationTokenSource(2500);
            var cmdTask = channel.CommandAsync(RgssG1Commands.ToggleGod, "", cts.Token);
            await Task.Delay(200).ConfigureAwait(false);
            var sw = Stopwatch.StartNew();
            File.WriteAllText(stopG1File, "disable");
            var rcText = await WaitFileContentAsync(rcFile, 4000).ConfigureAwait(false);
            sw.Stop();
            Check(rcText == "0", $"pending Disable returns 0 (actual '{rcText}')");
            Check(sw.ElapsedMilliseconds < 900, $"pending Disable returns promptly (actual {sw.ElapsedMilliseconds}ms)");
            var authText = await WaitFileContentAsync(authFile, 2000).ConfigureAwait(false);
            Check(authText == "-2019", $"AuthInit after pending Disable returns -2019 (actual '{authText}')");
            Check(!proc.HasExited, "process alive after pending Disable");
            try { await cmdTask.ConfigureAwait(false); } catch { }
            File.WriteAllText(stopFile, "stop");
            if (!proc.WaitForExit(15000)) { try { proc.Kill(true); } catch { } }
            var stdout = await outTask.ConfigureAwait(false);
            var stderr = await errTask.ConfigureAwait(false);
            Check(proc.HasExited && proc.ExitCode == 0 && string.IsNullOrEmpty(stderr), "pending-disable host clean exit");
            Check(stdout.Contains("G1_INIT=0", StringComparison.Ordinal) && stdout.Contains("G1_STOP=0", StringComparison.Ordinal) &&
                  stdout.Contains("ALL_OK=True", StringComparison.Ordinal), "pending-disable host G1Init/G1Stop lifecycle");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"PENDING_DISABLE_EXCEPTION {ex.GetType().Name}: {ex.Message}");
            _failed++;
            try { if (!proc.HasExited) proc.Kill(true); } catch { }
        }
        finally
        {
            foreach (var f in new[] { statePath, stopFile, stopFile + ".ready", pauseFile, pauseFile + ".active", stopG1File, rcFile, authFile })
                try { if (File.Exists(f)) File.Delete(f); } catch { }
        }
    }

    private static async Task RunRunningDisableAsync(string realDll, string fakeRgssDll, string hostExe)
    {
        Console.WriteLine("=== running-disable ===");
        var token = BridgeSessionToken.Create();
        await using var server = new BridgeOutboundPipeServer(token, 6500, 3000);
        await using var channel = new RgssG1CommandChannel(token, server);
        var acceptTask = channel.WaitForConnectionAsync();
        var tag = Guid.NewGuid().ToString("N");
        var statePath = Path.Combine(Path.GetTempPath(), "g1m3-qrdis-" + tag + "-state.json");
        var stopFile = Path.Combine(Path.GetTempPath(), "g1m3-qrdis-" + tag + ".stop");
        var pauseFile = Path.Combine(Path.GetTempPath(), "g1m3-qrdis-" + tag + ".pause");
        var stopG1File = Path.Combine(Path.GetTempPath(), "g1m3-qrdis-" + tag + ".stopg1");
        var rcFile = stopG1File + ".rc";
        var authFile = stopG1File + ".auth";
        var delayFile = Path.Combine(Path.GetTempPath(), "g1m3-qrdis-" + tag + ".delay");
        foreach (var f in new[] { statePath, stopFile, stopFile + ".ready", pauseFile, pauseFile + ".active", stopG1File, rcFile, authFile, delayFile })
            try { if (File.Exists(f)) File.Delete(f); } catch { }
        var psi = BuildPsi(hostExe, realDll, fakeRgssDll, server.PipeName, token.SessionId, KeyHex(token), statePath, stopFile, pauseFile, "0", stopG1File, "disable");
        psi.Environment["G1_FAKE_EVAL_DELAY_MS"] = "6200";
        psi.Environment["G1_FAKE_DELAY_FILE"] = delayFile;
        using var proc = new Process { StartInfo = psi };
        try
        {
            if (!proc.Start()) { Check(false, "running-disable host start"); return; }
            var outTask = proc.StandardOutput.ReadToEndAsync();
            var errTask = proc.StandardError.ReadToEndAsync();
            await acceptTask.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            Check(await WaitFileAsync(stopFile + ".ready", true, 5000).ConfigureAwait(false), "running-disable host ready");
            await channel.PingAsync().ConfigureAwait(false);
            await channel.CapabilitiesAsync().ConfigureAwait(false);
            var st0 = await channel.StateReadAsync().ConfigureAwait(false);
            Check(st0.MapId == 96 && !st0.God, "running-disable initial state");
            File.WriteAllText(delayFile, "delay");
            bool falseOk = false;
            var cmdTask = Task.Run(async () =>
            {
                try
                {
                    var r = await channel.CommandAsync(RgssG1Commands.ToggleGod).ConfigureAwait(false);
                    if (r.Ok && r.Code == "ok") falseOk = true;
                    return r;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"running-disable command ended with {ex.GetType().Name}");
                    return null;
                }
            });
            await Task.Delay(300).ConfigureAwait(false);
            var sw = Stopwatch.StartNew();
            File.WriteAllText(stopG1File, "disable");
            var rcText = await WaitFileContentAsync(rcFile, 5000).ConfigureAwait(false);
            sw.Stop();
            Check(rcText == "-2106", $"Disable while running returns -2106 (actual '{rcText}')");
            Check(sw.ElapsedMilliseconds is >= 1200 and <= 2800, $"Disable -2106 waits ~1500ms (actual {sw.ElapsedMilliseconds}ms)");
            Check(!File.Exists(authFile), "no AuthInit probe after failed Disable -2106");
            Check(!proc.HasExited, "process alive after Disable -2106");
            await cmdTask.WaitAsync(TimeSpan.FromSeconds(9)).ConfigureAwait(false);
            Check(!falseOk, "in-flight command during Disable -2106 was not falsely reported ok");
            await Task.Delay(300).ConfigureAwait(false);
            try { if (File.Exists(rcFile)) File.Delete(rcFile); } catch { }
            File.WriteAllText(stopG1File, "disable2");
            var rcText2 = await WaitFileContentAsync(rcFile, 5000).ConfigureAwait(false);
            Check(rcText2 == "0", $"second Disable after Ruby completion returns 0 (actual '{rcText2}')");
            var authText = await WaitFileContentAsync(authFile, 2000).ConfigureAwait(false);
            Check(authText == "-2019", $"AuthInit after running Disable returns -2019 (actual '{authText}')");
            Check(!proc.HasExited, "process alive after Disable success");
            File.WriteAllText(stopFile, "stop");
            if (!proc.WaitForExit(15000)) { try { proc.Kill(true); } catch { } }
            var stdout = await outTask.ConfigureAwait(false);
            var stderr = await errTask.ConfigureAwait(false);
            Check(proc.HasExited && proc.ExitCode == 0 && string.IsNullOrEmpty(stderr), "running-disable host clean exit");
            Check(stdout.Contains("G1_INIT=0", StringComparison.Ordinal) && stdout.Contains("G1_STOP=0", StringComparison.Ordinal) &&
                  stdout.Contains("ALL_OK=True", StringComparison.Ordinal), "running-disable host G1Init/G1Stop lifecycle");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"RUNNING_DISABLE_EXCEPTION {ex.GetType().Name}: {ex.Message}");
            _failed++;
            try { if (!proc.HasExited) proc.Kill(true); } catch { }
        }
        finally
        {
            foreach (var f in new[] { statePath, stopFile, stopFile + ".ready", pauseFile, pauseFile + ".active", stopG1File, rcFile, authFile, delayFile })
                try { if (File.Exists(f)) File.Delete(f); } catch { }
        }
    }

    private static ProcessStartInfo BuildPsi(string hostExe, string realDll, string fakeRgssDll, string pipeName, string sidHex,
        string keyHex, string statePath, string stopFile, string pauseFile, string pauseMs, string stopG1File, string mode = "stop")
    {
        var psi = new ProcessStartInfo
        {
            FileName = hostExe, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in new[] { realDll, fakeRgssDll, pipeName, sidHex, keyHex, statePath, stopFile, pauseFile, pauseMs, stopG1File, mode })
            psi.ArgumentList.Add(a);
        return psi;
    }

    private static string KeyHex(BridgeSessionToken token)
    {
        var keyBytes = token.CopyKey();
        try { return Convert.ToHexString(keyBytes).ToLowerInvariant(); }
        finally { CryptographicOperations.ZeroMemory(keyBytes); }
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

    private static async Task<string> WaitFileContentAsync(string path, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            try
            {
                if (File.Exists(path))
                {
                    var text = File.ReadAllText(path).Trim();
                    if (text.Length > 0) return text;
                }
            }
            catch { }
            await Task.Delay(10).ConfigureAwait(false);
        }
        return "";
    }
}
