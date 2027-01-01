using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using GTBox.Core.Injection;

namespace GTBox.Experimental.RgssG1M3;

/// <summary>
/// M3.5 -2107 有界等待测试：后台旧 GTBoxRgssRun 持生命周期锁执行延迟 3s 的 toggle_god（小于旧 Eval 5s 超时），
/// 主线程不泵消息 200ms 后调用 G1InitV2，期望约 1s 返回 -2107；随后恢复泵消息让旧 Eval 完成（返回 0）。
/// 仅实验夹具/假 RGSS，不加载真实游戏/不注入产品。
/// </summary>
public static class FpcInitWaitTests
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
        var tag = Guid.NewGuid().ToString("N");
        var statePath = Path.Combine(Path.GetTempPath(), "g1m3-iw-" + tag + "-state.json");
        var stopFile = Path.Combine(Path.GetTempPath(), "g1m3-iw-" + tag + ".stop");
        var goFile = Path.Combine(Path.GetTempPath(), "g1m3-iw-" + tag + ".go");
        var delayFile = Path.Combine(Path.GetTempPath(), "g1m3-iw-" + tag + ".delay");
        foreach (var f in new[] { statePath, stopFile, stopFile + ".ready", goFile, goFile + ".g1init.rc", goFile + ".g1init.ms", goFile + ".oldrun.rc", delayFile })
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
        foreach (var a in new[] { realDll, fakeRgssDll, server.PipeName, token.SessionId, keyHex, statePath, stopFile, goFile })
            psi.ArgumentList.Add(a);
        psi.Environment["G1_FAKE_EVAL_DELAY_MS"] = "3000";
        psi.Environment["G1_FAKE_DELAY_FILE"] = delayFile;
        using var proc = new Process { StartInfo = psi };
        try
        {
            File.WriteAllText(delayFile, "delay");
            if (!proc.Start()) { Check(false, "initwait host start"); return Finish(); }
            var outTask = proc.StandardOutput.ReadToEndAsync();
            var errTask = proc.StandardError.ReadToEndAsync();
            var ready = await WaitFileAsync(stopFile + ".ready", 5000).ConfigureAwait(false);
            Check(ready, "initwait host ready");
            if (!ready) { try { proc.Kill(true); } catch { } return Finish(); }
            File.WriteAllText(goFile, "go");
            var rc = await WaitFileContentAsync(goFile + ".g1init.rc", 5000).ConfigureAwait(false);
            var msText = await WaitFileContentAsync(goFile + ".g1init.ms", 2000).ConfigureAwait(false);
            int.TryParse(msText, out var initMs);
            Check(rc == "-2107", $"G1InitV2 returns -2107 while old Run holds lifecycle ({rc})");
            Check(initMs is >= 800 and <= 1600, $"G1InitV2 waited ~1000ms (actual {initMs}ms)");
            var earlyOldRun = File.Exists(goFile + ".oldrun.rc");
            Check(!earlyOldRun, "old Run still in progress when G1InitV2 returned -2107");
            var oldRun = await WaitFileContentAsync(goFile + ".oldrun.rc", 12000).ConfigureAwait(false);
            Check(oldRun == "0", $"old Run completed after bounded-wait rejection ({oldRun})");
            if (!proc.WaitForExit(8000)) { try { proc.Kill(true); } catch { } }
            var stdout = await outTask.ConfigureAwait(false);
            var stderr = await errTask.ConfigureAwait(false);
            Console.WriteLine($"initwait host exit={(proc.HasExited ? proc.ExitCode : -1)}");
            Check(proc.HasExited && proc.ExitCode == 0 && string.IsNullOrEmpty(stderr), "initwait host clean exit and empty stderr");
            Check(stdout.Contains("G1_INIT=-2107", StringComparison.Ordinal) && stdout.Contains("G1_STOP=0", StringComparison.Ordinal),
                "initwait host stdout reports -2107 and clean stop");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"INITWAIT_EXCEPTION {ex.GetType().Name}: {ex.Message}");
            _failed++;
            try { if (!proc.HasExited) proc.Kill(true); } catch { }
        }
        finally
        {
            foreach (var f in new[] { statePath, stopFile, stopFile + ".ready", goFile, goFile + ".g1init.rc", goFile + ".g1init.ms", goFile + ".oldrun.rc", delayFile })
                try { if (File.Exists(f)) File.Delete(f); } catch { }
        }
        return Finish();
    }

    private static int Finish()
    {
        Console.WriteLine($"RESULT passed={_passed} failed={_failed}");
        Console.WriteLine(_failed == 0 ? "ALL_TESTS_PASSED" : "TESTS_FAILED");
        return _failed == 0 ? 0 : 1;
    }

    private static async Task<bool> WaitFileAsync(string path, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (File.Exists(path)) return true;
            await Task.Delay(10).ConfigureAwait(false);
        }
        return File.Exists(path);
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
