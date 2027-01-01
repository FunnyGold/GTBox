using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using GTBox.Core.Injection;

namespace GTBox.Experimental.RgssG1M3;

/// <summary>
/// M3.5 nonce 配额/TTL 压力：C# Host-Outbound 宿主 + x86 FPC 队列宿主（假 RGSS301，快速命令）。
/// 在 30 秒 TTL 窗口内连续发送固定 toggle_god，直到探针 1024 nonce 缓存满额返回 quota；
/// 验证 quota 不置 Unknown/Faulted、拒绝命令不执行；等待 30 秒后旧 nonce 过期，state_read 恢复。
/// 仅实验联测，不加载真实游戏/不注入产品。
/// </summary>
public static class FpcNonceLimitTests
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
        var statePath = Path.Combine(Path.GetTempPath(), "g1m3-nonce-" + tag + "-state.json");
        var stopFile = Path.Combine(Path.GetTempPath(), "g1m3-nonce-" + tag + ".stop");
        foreach (var f in new[] { statePath, stopFile, stopFile + ".ready" })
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
        // 不设置 G1_FAKE_EVAL_DELAY_MS：固定短命令应瞬时完成，才能在一个 30 秒 TTL 窗口内打满 1024 nonce。
        using var proc = new Process { StartInfo = psi };
        int exit = -1;
        string stdout = "", stderr = "";
        bool timedOut = false;
        try
        {
            if (!proc.Start()) { Console.WriteLine("NONCE_HOST_SPAWN_FAILED"); _failed++; return Finish(); }
            var outTask = proc.StandardOutput.ReadToEndAsync();
            var errTask = proc.StandardError.ReadToEndAsync();
            try
            {
                await acceptTask.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
                Check(await WaitFileAsync(stopFile + ".ready", true, 5000).ConfigureAwait(false), "nonce host ready marker");
                var ping = await channel.PingAsync().ConfigureAwait(false);
                var caps = await channel.CapabilitiesAsync().ConfigureAwait(false);
                Check(ping.Ok && ping.Payload == "pong", "nonce ping over named pipe");
                Check(channel.Ready && caps.Audit == "host", "nonce capabilities accepted");
                var st0 = await channel.StateReadAsync().ConfigureAwait(false);
                Check(st0.MapId == 96 && !st0.God && st0.Modified == 0 && st0.CheatModule,
                    "nonce initial state via fake RGSS/state file");

                // 探针在 ping/caps/state_read 已记录 3 个 nonce；再执行 1021 个 toggle_god 后缓存达到 1024。
                var swLoop = Stopwatch.StartNew();
                var executed = 0;
                BridgeResponse? quotaResp = null;
                for (var i = 0; i < 1200; i++)
                {
                    var resp = await channel.CommandAsync(RgssG1Commands.ToggleGod).ConfigureAwait(false);
                    if (resp.Ok && resp.Code == "ok") { executed++; continue; }
                    if (resp.Code == "quota") { quotaResp = resp; break; }
                    Console.WriteLine($"NONCE_UNEXPECTED_RESPONSE ok={resp.Ok} code={resp.Code} at={i}");
                    break;
                }
                swLoop.Stop();
                Check(quotaResp is not null && !quotaResp.Ok && quotaResp.Code == "quota",
                    "continuing commands within TTL hits signed quota response");
                Check(executed == 1021, $"quota reached after exactly 1021 executed toggles (actual {executed})");
                Check(swLoop.ElapsedMilliseconds < 30000,
                    $"1024 nonce window filled within 30s TTL (actual {swLoop.ElapsedMilliseconds}ms)");
                Check(channel.Ready && !channel.Faulted && !channel.Unknown,
                    "quota response keeps channel ready and Unknown=false");
                var quotaSeq = quotaResp?.Sequence ?? 0;

                // 给 TTL 留出余量：从 quota 起等待 31 秒，让最早 nonce 全部过期。
                await Task.Delay(31000).ConfigureAwait(false);
                RgssG1State? stAfter = null;
                var attempts = 0;
                for (var i = 0; i < 20; i++)
                {
                    attempts++;
                    try
                    {
                        stAfter = await channel.StateReadAsync().ConfigureAwait(false);
                        break;
                    }
                    catch (InvalidDataException ex) when (ex.Message.Contains("quota", StringComparison.Ordinal))
                    {
                        await Task.Delay(250).ConfigureAwait(false);
                    }
                }
                Check(stAfter is not null, $"state_read recovers after nonce TTL expiry (attempts={attempts})");
                if (stAfter is not null)
                {
                    Check(stAfter.God && stAfter.Modified == 1 && stAfter.Ok,
                        "state after TTL recovery reflects 1021 toggles (god=true modified=1)");
                }
                await channel.CommandAsync(RgssG1Commands.RestoreAll).ConfigureAwait(false);
                var stReset = await channel.StateReadAsync().ConfigureAwait(false);
                Check(!stReset.God && !stReset.Wall && !stReset.NoEncounter && stReset.Speed == 1 && stReset.Modified == 0,
                    "restore_all after quota/TTL recovery resets fake state");
                Check(channel.Sequence > quotaSeq, $"sequence advances after quota recovery (seq={channel.Sequence})");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"NONCE_SESSION_EXCEPTION {ex.GetType().Name}: {ex.Message}");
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
            foreach (var f in new[] { statePath, stopFile, stopFile + ".ready" })
                try { if (File.Exists(f)) File.Delete(f); } catch { }
        }
        Console.WriteLine($"NONCE_HOST_EXIT={exit} NONCE_HOST_TIMED_OUT={timedOut}");
        Console.WriteLine("NONCE_HOST_STDERR_BEGIN");
        Console.WriteLine(stderr);
        Console.WriteLine("NONCE_HOST_STDERR_END");
        Console.WriteLine("NONCE_HOST_STDOUT_BEGIN");
        Console.WriteLine(stdout);
        Console.WriteLine("NONCE_HOST_STDOUT_END");
        Check(exit == 0 && !timedOut && string.IsNullOrEmpty(stderr), "nonce host clean exit and empty stderr");
        Check(stdout.Contains("G1_INIT=0", StringComparison.Ordinal) &&
              stdout.Contains("AUTH_AFTER_G1=-2020", StringComparison.Ordinal) &&
              stdout.Contains("G1_STOP=0", StringComparison.Ordinal) &&
              stdout.Contains("ALL_OK=True", StringComparison.Ordinal),
            "nonce host G1InitV2/Auth-locked/G1Stop lifecycle");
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
