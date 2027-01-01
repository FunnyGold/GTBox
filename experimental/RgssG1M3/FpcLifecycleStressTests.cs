using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using GTBox.Core.Injection;

namespace GTBox.Experimental.RgssG1M3;

/// <summary>
/// M3.5 生命周期并发压力：C# 宿主 + FPC 生命周期宿主（真实实验探针 + 假 RGSS301）。
/// 阶段1：8 线程并发混合调用 G1InitV2/AuthInit/Run/G1IsStub 各 50 次，期望确定性拒绝/常量；
/// 阶段2：8 线程并发 G1Stop（均返回 0）；阶段3：8 线程并发 Disable（均返回 0）；
/// 之后 AuthInit/G1InitV2 均为 -2019。验证生命周期锁串行化、无死锁/崩溃、干净退出。
/// 仅实验联测，不加载真实游戏/不注入产品。
/// </summary>
public static class FpcLifecycleStressTests
{
    private static int _passed;
    private static int _failed;

    private static void Check(bool condition, string name)
    {
        if (condition) { _passed++; Console.WriteLine("PASS " + name); }
        else { _failed++; Console.WriteLine("FAIL " + name); }
    }

    private static string GetLine(string text, string key)
    {
        foreach (var raw in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var line = raw.Trim();
            if (line.StartsWith(key + "=", StringComparison.Ordinal))
                return line.Substring(key.Length + 1);
        }
        return "";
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
        var statePath = Path.Combine(Path.GetTempPath(), "g1m3-life-" + tag + "-state.json");
        var stopFile = Path.Combine(Path.GetTempPath(), "g1m3-life-" + tag + ".stop");
        var resultFile = stopFile + ".result";
        var goFile = stopFile + ".go";
        foreach (var f in new[] { statePath, stopFile, stopFile + ".ready", resultFile, goFile })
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
        using var proc = new Process { StartInfo = psi };
        int exit = -1;
        string stdout = "", stderr = "", result = "";
        bool timedOut = false;
        try
        {
            if (!proc.Start()) { Console.WriteLine("LIFECYCLE_HOST_SPAWN_FAILED"); _failed++; return Finish(); }
            var outTask = proc.StandardOutput.ReadToEndAsync();
            var errTask = proc.StandardError.ReadToEndAsync();
            try
            {
                await acceptTask.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
                Check(await WaitFileAsync(stopFile + ".ready", true, 5000).ConfigureAwait(false), "lifecycle host ready marker");
                var ping = await channel.PingAsync().ConfigureAwait(false);
                var caps = await channel.CapabilitiesAsync().ConfigureAwait(false);
                Check(ping.Ok && ping.Payload == "pong" && channel.Ready && caps.Audit == "host",
                    "lifecycle ping/capabilities accepted");
                var st0 = await channel.StateReadAsync().ConfigureAwait(false);
                Check(st0.MapId == 96 && !st0.God && st0.Modified == 0 && st0.CheatModule,
                    "lifecycle initial state via fake RGSS/state file");

                File.WriteAllText(goFile, "go");
                Check(await WaitFileAsync(resultFile, true, 20000).ConfigureAwait(false), "lifecycle stress result marker");
                if (File.Exists(resultFile)) result = File.ReadAllText(resultFile);
                Console.WriteLine("LIFECYCLE_RESULT_BEGIN");
                Console.WriteLine(result);
                Console.WriteLine("LIFECYCLE_RESULT_END");
                try { File.WriteAllText(stopFile, "stop"); } catch { }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"LIFECYCLE_SESSION_EXCEPTION {ex.GetType().Name}: {ex.Message}");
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
            foreach (var f in new[] { statePath, stopFile, stopFile + ".ready", resultFile, goFile })
                try { if (File.Exists(f)) File.Delete(f); } catch { }
        }
        Console.WriteLine($"LIFECYCLE_HOST_EXIT={exit} LIFECYCLE_HOST_TIMED_OUT={timedOut}");
        Console.WriteLine("LIFECYCLE_HOST_STDERR_BEGIN");
        Console.WriteLine(stderr);
        Console.WriteLine("LIFECYCLE_HOST_STDERR_END");
        Console.WriteLine("LIFECYCLE_HOST_STDOUT_BEGIN");
        Console.WriteLine(stdout);
        Console.WriteLine("LIFECYCLE_HOST_STDOUT_END");

        Check(GetLine(result, "GO_SEEN") == "True", "lifecycle host saw go marker");
        Check(GetLine(result, "PHASE1_CALLS") == "400" && GetLine(result, "PHASE1_MISMATCH") == "0",
            $"phase1 8-thread mixed calls 400/mismatch0 (calls={GetLine(result, "PHASE1_CALLS")} mismatch={GetLine(result, "PHASE1_MISMATCH")})");
        Check(GetLine(result, "PHASE2_CALLS") == "8" && GetLine(result, "PHASE2_MISMATCH") == "0",
            $"phase2 8-thread concurrent G1Stop 8/mismatch0 (calls={GetLine(result, "PHASE2_CALLS")} mismatch={GetLine(result, "PHASE2_MISMATCH")})");
        Check(GetLine(result, "PHASE3_CALLS") == "8" && GetLine(result, "PHASE3_MISMATCH") == "0",
            $"phase3 8-thread concurrent Disable 8/mismatch0 (calls={GetLine(result, "PHASE3_CALLS")} mismatch={GetLine(result, "PHASE3_MISMATCH")})");
        Check(GetLine(result, "AUTH_AFTER_G1") == "-2020" && GetLine(result, "STUB_MODE") == "0",
            "phase0 stub=0 and AuthInit blocked -2020 while G1 active");
        Check(GetLine(result, "AUTH_AFTER_DISABLE") == "-2019" && GetLine(result, "INIT_AFTER_DISABLE") == "-2019",
            "after concurrent Disable AuthInit/G1InitV2 return -2019");
        Check(GetLine(result, "STRESS_DONE") == "True", "stress phases wrote complete result");
        Check(exit == 0 && !timedOut && string.IsNullOrEmpty(stderr), "lifecycle host clean exit and empty stderr");
        Check(stdout.Contains("G1_INIT=0", StringComparison.Ordinal) &&
              stdout.Contains("AUTH_AFTER_G1=-2020", StringComparison.Ordinal) &&
              stdout.Contains("G1_STOP=0", StringComparison.Ordinal) &&
              stdout.Contains("ALL_OK=True", StringComparison.Ordinal),
            "lifecycle host G1InitV2/Auth-locked/G1Stop lifecycle");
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
