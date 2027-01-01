using System.Text;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using GTBox.Core.Injection;

namespace GTBox.Experimental.RgssG1M3;

/// <summary>
/// M4-1 候选探针受控冒烟（实验入口，NOT GTBox UI；不计入作弊 UI 验收）：
/// 启动隔离 rux（GTBOX_RGSS_INJECT=0，APPDATA/LOCALAPPDATA/TEMP/USERPROFILE 重定向到 outDir；不写脚本/游戏文件、不用 legacy bootstrap）→
/// 注入候选探针 DLL → G1InitV2（探针内部自动执行固定 GTBoxCheats 初始化）→ ping/capabilities →
/// 标题 state_read 期望 cheatModule=true 且默认全关 → 真实按键进入游戏 → 6 固定命令与状态差异 → G1Stop / Disable 拒绝后续 → 关闭。
/// </summary>
public static class ProbeCandidateSmoke
{
    private static int _passed;
    private static int _failed;
    private static void Check(bool condition, string name)
    {
        if (condition) { _passed++; Console.WriteLine("PASS " + name); }
        else { _failed++; Console.WriteLine("FAIL " + name); }
    }

    private static byte[] BuildConfigV2(string pipeName, byte[] sid, byte[] key, string statePath)
    {
        var cfg = new byte[1092];
        void U32(int off, uint v) => BitConverter.TryWriteBytes(cfg.AsSpan(off, 4), v);
        U32(0, 0x31475447); // G1_CFG_MAGIC 'GTG1'
        U32(4, 2);
        for (var i = 0; i < pipeName.Length; i++) BitConverter.TryWriteBytes(cfg.AsSpan(8 + i * 2, 2), (ushort)pipeName[i]);
        U32(8 + 512, (uint)pipeName.Length);
        Buffer.BlockCopy(sid, 0, cfg, 524, 16);
        Buffer.BlockCopy(key, 0, cfg, 540, 32);
        for (var i = 0; i < statePath.Length; i++) BitConverter.TryWriteBytes(cfg.AsSpan(572 + i * 2, 2), (ushort)statePath[i]);
        U32(572 + 512, (uint)statePath.Length);
        U32(1088, 0);
        return cfg;
    }

    private static Dictionary<string, object?> StateObject(RgssG1State s) => new()
    {
        ["inGame"] = s.InGame, ["gold"] = s.Gold, ["god"] = s.God, ["wall"] = s.Wall, ["noEncounter"] = s.NoEncounter,
        ["speed"] = s.Speed, ["mapId"] = s.MapId, ["mapName"] = s.MapName, ["playerX"] = s.PlayerX, ["playerY"] = s.PlayerY,
        ["modified"] = s.Modified, ["modifiedCount"] = s.ModifiedCount, ["cheatModule"] = s.CheatModule,
    };

    public static async Task<int> RunAsync(string realDll, string gameRoot, string outDir)
    {
        _passed = 0;
        _failed = 0;
        Directory.CreateDirectory(outDir);
        var gameExe = Path.Combine(gameRoot, "Game.exe");
        var reportPath = Path.Combine(outDir, "probe-candidate-smoke-report.json");
        var home = Path.Combine(outDir, "isolated-home");
        var appData = Path.Combine(home, "AppData", "Roaming");
        var localAppData = Path.Combine(home, "AppData", "Local");
        var tempDir = Path.Combine(home, "Temp");
        foreach (var d in new[] { appData, localAppData, tempDir }) Directory.CreateDirectory(d);
        var events = new List<string>();
        var states = new Dictionary<string, object?>();
        var report = new Dictionary<string, object?>
        {
            ["mode"] = "M4-1 candidate probe smoke (experimental)",
            ["operatorEntry"] = "experimental ProbeCandidateSmoke (NOT GTBox UI; not cheat-UI acceptance)",
            ["gameRoot"] = gameRoot, ["realDll"] = realDll,
            ["realDllSha256"] = File.Exists(realDll) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(realDll))).ToLowerInvariant() : null,
            ["bootstrapUsed"] = false, ["events"] = events, ["states"] = states,
        };
        var swTotal = Stopwatch.StartNew();
        Process? proc = null;
        RealGameInjector? injector = null;
        IntPtr hwnd = IntPtr.Zero;
        try
        {
            Check(File.Exists(gameExe), "isolated rux Game.exe exists");
            Check(File.Exists(realDll), "candidate probe DLL exists");
            if (!File.Exists(gameExe) || !File.Exists(realDll)) return Finish(report, reportPath, swTotal);
            var psi = new ProcessStartInfo { FileName = gameExe, WorkingDirectory = gameRoot, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            psi.Environment["APPDATA"] = appData;
            psi.Environment["LOCALAPPDATA"] = localAppData;
            psi.Environment["TEMP"] = tempDir;
            psi.Environment["TMP"] = tempDir;
            psi.Environment["USERPROFILE"] = home;
            psi.Environment["GTBOX_RGSS_INJECT"] = "0";
            proc = new Process { StartInfo = psi };
            if (!proc.Start()) { Check(false, "start isolated rux process"); return Finish(report, reportPath, swTotal); }
            var outTask = proc.StandardOutput.ReadToEndAsync();
            var errTask = proc.StandardError.ReadToEndAsync();
            report["pid"] = proc.Id;
            try { report["creationTimeUtc"] = proc.StartTime.ToUniversalTime().ToString("O"); } catch { }
            events.Add("started pid=" + proc.Id);
            var winSw = Stopwatch.StartNew();
            while (winSw.ElapsedMilliseconds < 90000 && !proc.HasExited)
            {
                hwnd = RealGameInjector.FindVisibleGameWindow(proc.Id);
                if (hwnd != IntPtr.Zero) break;
                await Task.Delay(250).ConfigureAwait(false);
            }
            report["windowWaitMs"] = winSw.ElapsedMilliseconds;
            Check(hwnd != IntPtr.Zero && !proc.HasExited, "rux visible game window");
            if (hwnd == IntPtr.Zero) return Finish(report, reportPath, swTotal);
            // run1 教训：窗口刚出现时 rux 主线程仍忙（固定脚本 Eval 5s 超时 → -2111）；等待标题稳定后再注入。
            await Task.Delay(7000).ConfigureAwait(false);
            report["preInjectWaitMs"] = 7000;

            injector = new RealGameInjector();
            var dllName = Path.GetFileName(realDll);
            Check(!injector.HasModule(dllName), "candidate probe not loaded before injection");
            if (Environment.GetEnvironmentVariable("SMOKE_DIAG") == "1")
            {
                // 诊断模式：仅用候选探针旧未认证 GTBoxRgssRun（AuthInit 前允许）执行 outDir/diag.rb，读取其写入的异常/结果；不走 G1Init。
                var diagPath = Path.Combine(outDir, "diag.rb");
                if (!File.Exists(diagPath)) { Check(false, "SMOKE_DIAG=1 but diag.rb missing"); return Finish(report, reportPath, swTotal); }
                var diagRuby = File.ReadAllText(diagPath);
                var diagBase = injector.InjectDll(proc.Id, realDll);
                Check(diagBase != 0, "remote LoadLibraryW candidate probe (diag)");
                var diagRc = injector.CallExport(diagBase, realDll, "GTBoxRgssRun", Encoding.UTF8.GetBytes(diagRuby + "\0"), 12000);
                report["diagRc"] = diagRc;
                report["diagUsed"] = true;
                Check(true, "diag script evaluated via legacy run (diagnostic only)");
                return Finish(report, reportPath, swTotal);
            }
            var token = BridgeSessionToken.Create();
            await using var server = new BridgeOutboundPipeServer(token, 6500, 3000);
            await using var channel = new RgssG1CommandChannel(token, server);
            report["sessionId"] = token.SessionId;
            var acceptTask = channel.WaitForConnectionAsync();
            var primaryBase = injector.InjectDll(proc.Id, realDll);
            Check(primaryBase != 0, "remote LoadLibraryW candidate probe");
            report["probeModuleBase"] = "0x" + primaryBase.ToString("X");
            Check(injector.HasModule(dllName), "candidate probe module observed");
            var statePath = Path.Combine(tempDir, "g1-smoke-state.json");
            var sidBytes = Convert.FromHexString(token.SessionId);
            var cfgKey = token.CopyKey();
            byte[] cfg;
            try { cfg = BuildConfigV2(server.PipeName, sidBytes, cfgKey, statePath); }
            finally { CryptographicOperations.ZeroMemory(cfgKey); }
            var initTask = Task.Run(() => injector.CallExport(primaryBase, realDll, "GTBoxRgssG1InitV2", cfg, 15000));
            try { await acceptTask.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false); }
            catch (Exception ex) { report["acceptError"] = ex.GetType().Name + ": " + ex.Message; }
            var initRc = await initTask.ConfigureAwait(false);
            report["g1InitRc"] = initRc;
            Check(initRc == 0, "G1InitV2 returns 0 (probe runs internal fixed GTBoxCheats init)");
            if (initRc == 0)
            {
                var ping = await channel.PingAsync().ConfigureAwait(false);
                var caps = await channel.CapabilitiesAsync().ConfigureAwait(false);
                report["ping"] = ping.Payload;
                report["capabilities"] = string.Join(",", caps.Commands);
                Check(ping.Ok && ping.Payload == "pong", "G1 ping over named pipe");
                Check(channel.Ready && caps.Audit == "host", "G1 capabilities accepted");

                var title = await channel.StateReadAsync().ConfigureAwait(false);
                states["title"] = StateObject(title);
                Check(!title.InGame && title.CheatModule, "title state: inGame=false, cheatModule=true (auto init, no legacy bootstrap)");
                Check(!title.God && !title.Wall && !title.NoEncounter && title.Speed == 1 && title.Modified == 0, "title state: defaults off (god/wall/noenc false, speed 1, modified 0)");

                await Task.Delay(1500).ConfigureAwait(false);
                RealGameInjector.FocusAndKey(hwnd, 0x26);
                await Task.Delay(150).ConfigureAwait(false);
                RealGameInjector.FocusAndKey(hwnd, 0x0D);
                events.Add("sent UP+ENTER to start new game");
                var mapSw = Stopwatch.StartNew();
                RgssG1State? mapState = null;
                while (mapSw.ElapsedMilliseconds < 75000)
                {
                    try { mapState = await channel.StateReadAsync().ConfigureAwait(false); if (mapState.InGame) break; }
                    catch (Exception ex) { report["lastStateError"] = ex.GetType().Name + ": " + ex.Message; }
                    if (mapSw.ElapsedMilliseconds > 8000) { RealGameInjector.FocusAndKey(hwnd, 0x0D); await Task.Delay(500).ConfigureAwait(false); }
                    await Task.Delay(600).ConfigureAwait(false);
                }
                report["mapWaitMs"] = mapSw.ElapsedMilliseconds;
                Check(mapState is { InGame: true, MapId: > 0 }, "reached map (state_read inGame=true mapId>0)");
                if (mapState is { InGame: true, MapId: > 0 } ms)
                {
                    states["map_initial"] = StateObject(ms);
                    Check(ms.CheatModule && !ms.God && !ms.Wall && !ms.NoEncounter && ms.Speed == 1 && ms.Modified == 0, "map initial: cheatModule=true, defaults off, modified 0");
                    var initialGold = ms.Gold;

                    var rGold = await channel.CommandAsync(RgssG1Commands.GoldAdd10000).ConfigureAwait(false);
                    Check(rGold.Ok && rGold.Code == "ok", "command gold_add_10000 ok");
                    var s1 = await channel.StateReadAsync().ConfigureAwait(false);
                    states["after_gold"] = StateObject(s1);
                    Check(s1.Gold == initialGold + 10000 && s1.Modified == 0, $"gold +10000 ({initialGold} -> {s1.Gold}), modified 0");

                    var rGod = await channel.CommandAsync(RgssG1Commands.ToggleGod).ConfigureAwait(false);
                    Check(rGod.Ok && rGod.Code == "ok", "command toggle_god ok");
                    var s2 = await channel.StateReadAsync().ConfigureAwait(false);
                    states["after_god"] = StateObject(s2);
                    Check(s2.God && s2.Modified == 1 && s2.Gold == initialGold + 10000, "after toggle_god: god=true, modified=1, gold kept");

                    var rWall = await channel.CommandAsync(RgssG1Commands.ToggleWall).ConfigureAwait(false);
                    Check(rWall.Ok && rWall.Code == "ok", "command toggle_wall ok");
                    var s3 = await channel.StateReadAsync().ConfigureAwait(false);
                    states["after_wall"] = StateObject(s3);
                    Check(s3.Wall && s3.God && s3.Modified == 2, "after toggle_wall: wall=true, modified=2");

                    var rNoenc = await channel.CommandAsync(RgssG1Commands.ToggleNoEncounter).ConfigureAwait(false);
                    Check(rNoenc.Ok && rNoenc.Code == "ok", "command toggle_no_encounter ok");
                    var s4 = await channel.StateReadAsync().ConfigureAwait(false);
                    states["after_noenc"] = StateObject(s4);
                    Check(s4.NoEncounter && s4.Modified == 3, "after toggle_no_encounter: noEncounter=true, modified=3");

                    var rSp2 = await channel.CommandAsync(RgssG1Commands.SpeedSet, "2").ConfigureAwait(false);
                    Check(rSp2.Ok && rSp2.Code == "ok", "command speed_set 2 ok");
                    var s5 = await channel.StateReadAsync().ConfigureAwait(false);
                    states["after_speed2"] = StateObject(s5);
                    Check(s5.Speed == 2 && s5.Modified == 4, "after speed_set 2: speed=2, modified=4");

                    var rSp4 = await channel.CommandAsync(RgssG1Commands.SpeedSet, "4").ConfigureAwait(false);
                    Check(rSp4.Ok && rSp4.Code == "ok", "command speed_set 4 ok");
                    var s6 = await channel.StateReadAsync().ConfigureAwait(false);
                    states["after_speed4"] = StateObject(s6);
                    Check(s6.Speed == 4 && s6.Modified == 4, "after speed_set 4: speed=4, modified=4");

                    var rRestore = await channel.CommandAsync(RgssG1Commands.RestoreAll).ConfigureAwait(false);
                    Check(rRestore.Ok && rRestore.Code == "ok", "command restore_all ok");
                    var s7 = await channel.StateReadAsync().ConfigureAwait(false);
                    states["after_restore"] = StateObject(s7);
                    Check(!s7.God && !s7.Wall && !s7.NoEncounter && s7.Speed == 1 && s7.Modified == 0 && s7.Gold == initialGold + 10000,
                        "after restore_all: all off, speed 1, modified 0, gold kept");
                    report["sequence"] = channel.Sequence;
                }

                var stopRc = injector.CallExport(primaryBase, realDll, "GTBoxRgssG1Stop", IntPtr.Zero, 6000);
                report["g1StopRc"] = stopRc;
                Check(stopRc == 0, "G1Stop returns 0");
                var stoppedBlocked = false;
                try { await channel.StateReadAsync().ConfigureAwait(false); }
                catch (Exception ex) { stoppedBlocked = true; report["afterStopError"] = ex.GetType().Name + ": " + ex.Message; }
                Check(stoppedBlocked && !channel.Ready, "G1 session unusable after G1Stop");
                var disableRc = injector.CallExport(primaryBase, realDll, "GTBoxRgssDisable", IntPtr.Zero, 6000);
                report["disableRc"] = disableRc;
                Check(disableRc == 0, "GTBoxRgssDisable returns 0");
                var authAfter = injector.CallExport(primaryBase, realDll, "GTBoxRgssAuthInit", new byte[32], 3000);
                report["authAfterDisableRc"] = authAfter;
                Check(authAfter == -2019, "AuthInit blocked after Disable (-2019)");
                var g1After = injector.CallExport(primaryBase, realDll, "GTBoxRgssG1InitV2", cfg, 6000);
                report["g1InitAfterDisableRc"] = g1After;
                Check(g1After == -2019, "G1InitV2 blocked after Disable (-2019)");
            }
        }
        catch (Exception ex)
        {
            report["error"] = ex.GetType().Name + ": " + ex.Message;
            Check(false, "unhandled exception: " + ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { injector?.Dispose(); } catch { }
            if (proc is not null)
            {
                try
                {
                    if (!proc.HasExited)
                    {
                        if (hwnd != IntPtr.Zero) RealGameInjector.RequestClose(hwnd);
                        if (!proc.WaitForExit(5000)) { report["killed"] = true; try { proc.Kill(true); } catch { } proc.WaitForExit(5000); }
                    }
                    report["gameExited"] = proc.HasExited;
                    try { report["gameExitCode"] = proc.ExitCode; } catch { }
                }
                catch (Exception ex) { report["closeError"] = ex.GetType().Name + ": " + ex.Message; }
            }
        }
        return Finish(report, reportPath, swTotal);
    }

    private static int Finish(Dictionary<string, object?> report, string reportPath, Stopwatch sw)
    {
        sw.Stop();
        report["passed"] = _passed;
        report["failed"] = _failed;
        report["elapsedSec"] = Math.Round(sw.Elapsed.TotalSeconds, 2);
        report["allPassed"] = _failed == 0;
        try { File.WriteAllText(reportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception ex) { Console.WriteLine("report write failed: " + ex.Message); }
        Console.WriteLine($"RESULT passed={_passed} failed={_failed}");
        Console.WriteLine(_failed == 0 ? "ALL_SMOKE_PASSED" : "SMOKE_FAILED");
        return _failed == 0 ? 0 : 1;
    }
}
