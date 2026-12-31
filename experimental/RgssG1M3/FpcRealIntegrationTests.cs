using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using GTBox.Core.Injection;

namespace GTBox.Experimental.RgssG1M3;

/// <summary>
/// M3.4 隔离真实路径联测：C# Host-Outbound 宿主 + x86 FPC 宿主加载 GTBoxRgssProbe32M3Real.dll 与假 RGSS301.dll。
/// 探针使用真实 EvalOnMainThread(RGSSEval 虚假模块)/固定 Ruby 命令/state 文件回读/G1InitV2 状态路径；
/// 不加载真实游戏、不注入、不调用真实游戏 RGSSEval、不写产品路径。
/// </summary>
public static class FpcRealIntegrationTests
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
        var statePath = Path.Combine(Path.GetTempPath(), "g1m3-real-state-" + Guid.NewGuid().ToString("N") + ".json");
        var stopFile = Path.Combine(Path.GetTempPath(), "g1m3-real-stop-" + Guid.NewGuid().ToString("N") + ".flag");
        if (File.Exists(stopFile)) File.Delete(stopFile);
        if (File.Exists(statePath)) File.Delete(statePath);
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
        string stdout = "", stderr = "";
        bool timedOut = false;
        try
        {
            if (!proc.Start()) { Console.WriteLine("REAL_HOST_SPAWN_FAILED"); _failed++; }
            else
            {
                var outTask = proc.StandardOutput.ReadToEndAsync();
                var errTask = proc.StandardError.ReadToEndAsync();
                try
                {
                    await acceptTask.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
                    var ping = await channel.PingAsync().ConfigureAwait(false);
                    Check(ping.Ok && ping.Payload == "pong", "real ping over named pipe");
                    var caps = await channel.CapabilitiesAsync().ConfigureAwait(false);
                    Check(channel.Ready && caps.Audit == "host", "real capabilities accepted");
                    var st0 = await channel.StateReadAsync().ConfigureAwait(false);
                    Check(st0.Gold == 0 && !st0.God && !st0.Wall && !st0.NoEncounter && st0.Speed == 1 &&
                          st0.Modified == 0 && st0.MapId == 96 && st0.MapName == "[FAKE] D 标题" && st0.CheatModule,
                        "real state_read initial via RGSSEval/state file");
                    await channel.CommandAsync(RgssG1Commands.GoldAdd10000).ConfigureAwait(false);
                    await channel.CommandAsync(RgssG1Commands.ToggleGod).ConfigureAwait(false);
                    var st1 = await channel.StateReadAsync().ConfigureAwait(false);
                    Check(st1.Gold == 10000 && st1.God && st1.Modified == 1, "real gold+toggle_god via RGSSEval");
                    await channel.CommandAsync(RgssG1Commands.SpeedSet, "2").ConfigureAwait(false);
                    await channel.CommandAsync(RgssG1Commands.SpeedSet, "4").ConfigureAwait(false);
                    await channel.CommandAsync(RgssG1Commands.ToggleWall).ConfigureAwait(false);
                    await channel.CommandAsync(RgssG1Commands.ToggleNoEncounter).ConfigureAwait(false);
                    var st2 = await channel.StateReadAsync().ConfigureAwait(false);
                    Check(st2.God && st2.Wall && st2.NoEncounter && st2.Speed == 4 && st2.Modified == 4, "real all-modifiers state");
                    await channel.CommandAsync(RgssG1Commands.RestoreAll).ConfigureAwait(false);
                    var st3 = await channel.StateReadAsync().ConfigureAwait(false);
                    Check(!st3.God && !st3.Wall && !st3.NoEncounter && st3.Speed == 1 && st3.Modified == 0 && st3.Gold == 10000,
                        "real restore_all keeps gold");
                    Check(channel.Sequence == 13, "real session sequence exact 13");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"REAL_SESSION_EXCEPTION {ex.GetType().Name}: {ex.Message}");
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
            try { if (File.Exists(statePath)) File.Delete(statePath); } catch { }
        }
        Console.WriteLine($"REAL_HOST_EXIT={exit} REAL_HOST_TIMED_OUT={timedOut}");
        Console.WriteLine("REAL_HOST_STDERR_BEGIN");
        Console.WriteLine(stderr);
        Console.WriteLine("REAL_HOST_STDERR_END");
        Console.WriteLine("REAL_HOST_STDOUT_BEGIN");
        Console.WriteLine(stdout);
        Console.WriteLine("REAL_HOST_STDOUT_END");
        Check(exit == 0 && !timedOut && string.IsNullOrEmpty(stderr), "real host clean exit and empty stderr");
        Check(stdout.Contains("G1_INIT=0", StringComparison.Ordinal) &&
              stdout.Contains("STUB_MODE=0", StringComparison.Ordinal) &&
              stdout.Contains("AUTH_AFTER_G1=-2020", StringComparison.Ordinal) &&
              stdout.Contains("STOP_FILE_SEEN=True", StringComparison.Ordinal) &&
              stdout.Contains("G1_STOP=0", StringComparison.Ordinal) &&
              stdout.Contains("ALL_OK=True", StringComparison.Ordinal),
            "real host G1InitV2/Auth-locked/G1Stop lifecycle");
        Console.WriteLine($"RESULT passed={_passed} failed={_failed}");
        Console.WriteLine(_failed == 0 ? "ALL_TESTS_PASSED" : "TESTS_FAILED");
        return _failed == 0 ? 0 : 1;
    }
}
