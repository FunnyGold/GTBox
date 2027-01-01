using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GTBox.Core.Engines;
using GTBox.Core.Injection;

namespace GTBox.Experimental.RgssG1M3;

/// <summary>
/// M3.4 真实游戏隔离注入宿主（实验，不进入产品）：
/// 启动隔离 rux 副本（隔离 APPDATA/TEMP/USERPROFILE，不写真实 APPDATA、不修改游戏文件），
/// 注入 GTBoxRgssProbe32M3Real.dll，远程调用 G1InitV2 并用 Host-Outbound 命名管道通道验证真实 RGSSEval/状态文件。
/// GTBoxCheats 模块通过第二个实验探针副本的旧认证入口注入产品 RgssCheats.BuildRubyScript（仅内存，不落盘）。
/// 本测试不是 GTBox UI 作弊验收：操作入口是实验宿主，不是 GTBox 悬浮层按钮。
/// </summary>
public static class RealGameHarness
{
    private static int _passed;
    private static int _failed;

    private static void Check(bool condition, string name)
    {
        if (condition) { _passed++; Console.WriteLine("PASS " + name); }
        else { _failed++; Console.WriteLine("FAIL " + name); }
    }

    public static async Task<int> RunAsync(string realDll, string gameRoot, string outDir, string disposeMode = "default")
    {
        _passed = 0;
        _failed = 0;
        Directory.CreateDirectory(outDir);
        var gameExe = Path.Combine(gameRoot, "Game.exe");
        var reportPath = Path.Combine(outDir, "real-run-report.json");
        var home = Path.Combine(outDir, "isolated-home");
        var appData = Path.Combine(home, "AppData", "Roaming");
        var localAppData = Path.Combine(home, "AppData", "Local");
        var tempDir = Path.Combine(home, "Temp");
        var slowTriggerPath = Path.Combine(tempDir, "g1-slow-toggle.trigger");
        var fastTriggerPath = Path.Combine(tempDir, "g1-fast-toggle.trigger");
        foreach (var d in new[] { appData, localAppData, tempDir }) Directory.CreateDirectory(d);
        var report = new Dictionary<string, object?>
        {
            ["mode"] = "M3.4 experimental real-game harness",
            ["operatorEntry"] = "experimental RealGameHarness (NOT GTBox UI; not cheat-UI acceptance)",
            ["gameRoot"] = gameRoot,
            ["gameExe"] = gameExe,
            ["isolatedHome"] = home,
            ["realDll"] = realDll,
            ["realDllSha256"] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(realDll))).ToLowerInvariant(),
            ["godotDataLatestBefore"] = LatestWriteUtc(GodotDataDir()),
            ["events"] = new List<string>(),
            ["states"] = new Dictionary<string, object?>(),
            ["commands"] = new List<object?>(),
        };
        var events = (List<string>)report["events"]!;
        var states = (Dictionary<string, object?>)report["states"]!;
        var commands = (List<object?>)report["commands"]!;
        var swTotal = Stopwatch.StartNew();
        Process? proc = null;
        var injector = new RealGameInjector();
        byte[]? bootstrapTokenKey = null;
        var gameClosedCleanly = false;
        var gameExitCode = -1;
        var closeMethod = "none";
        try
        {
            Check(File.Exists(gameExe), "isolated rux Game.exe exists");
            Check(File.Exists(realDll), "M3.4 real probe DLL exists");
            if (!File.Exists(gameExe) || !File.Exists(realDll)) return Finish(report, reportPath, swTotal);
            var gotCheats = RgssCheats.BuildRubyScript(new CheatOptions(), null);
            var bootstrapRuby = Regex.Replace(gotCheats, @"(?m)^(class|module) ([A-Za-z_][A-Za-z0-9_]*)", "$1 ::$2");
            // g=null 时 BuildRubyScript 不追加 MapProbe，但 Scene_Map#update 仍会调 GTBoxCheats::MapProbe.tick；
            // 追加空实现避免每帧 NameError 弹错；本测试不验证实时地图，也不写 live-map 文件。
            bootstrapRuby += "\nmodule ::GTBoxCheats\n  module MapProbe\n    def self.tick; end\n  end\nend\n";
            if (!bootstrapRuby.StartsWith("# encoding:", StringComparison.Ordinal)) bootstrapRuby = "# encoding: UTF-8\n" + bootstrapRuby;
            var bootstrapBytes = Encoding.UTF8.GetBytes(bootstrapRuby);
            report["bootstrapRubyBytes"] = bootstrapBytes.Length;
            report["bootstrapRubySha256"] = Convert.ToHexString(SHA256.HashData(bootstrapBytes)).ToLowerInvariant();
            Check(bootstrapBytes.Length is > 0 and <= 32767 && Array.IndexOf(bootstrapBytes, (byte)0) < 0, "bootstrap RgssCheats Ruby within probe 32767-byte limit");

            // 1) 启动隔离 rux 副本；APPDATA/LOCALAPPDATA/TEMP/USERPROFILE 全部重定向到审计隔离目录。
            var token = BridgeSessionToken.Create();
            bootstrapTokenKey = RandomNumberGenerator.GetBytes(32);
            var psi = new ProcessStartInfo
            {
                FileName = gameExe, WorkingDirectory = gameRoot, UseShellExecute = false,
                RedirectStandardOutput = true, RedirectStandardError = true,
            };
            psi.Environment["APPDATA"] = appData;
            psi.Environment["LOCALAPPDATA"] = localAppData;
            psi.Environment["TEMP"] = tempDir;
            psi.Environment["TMP"] = tempDir;
            psi.Environment["USERPROFILE"] = home;
            psi.Environment["GTBOX_RGSS_INJECT"] = "0";
            psi.Environment["GTBOX_G1_TEST_SLOW_TOGGLE_GOD_TRIGGER"] = slowTriggerPath;
            psi.Environment["GTBOX_G1_TEST_FAST_TOGGLE_GOD_TRIGGER"] = fastTriggerPath;
            proc = new Process { StartInfo = psi };
            if (!proc.Start()) { Check(false, "start isolated rux process"); return Finish(report, reportPath, swTotal); }
            var outTask = proc.StandardOutput.ReadToEndAsync();
            var errTask = proc.StandardError.ReadToEndAsync();
            report["pid"] = proc.Id;
            try { report["creationTimeUtc"] = proc.StartTime.ToUniversalTime().ToString("O"); } catch { }
            events.Add($"started pid={proc.Id}");
            var hwnd = IntPtr.Zero;
            var winSw = Stopwatch.StartNew();
            while (winSw.ElapsedMilliseconds < 90000 && !proc.HasExited)
            {
                hwnd = RealGameInjector.FindVisibleGameWindow(proc.Id);
                if (hwnd != IntPtr.Zero) break;
                await Task.Delay(250).ConfigureAwait(false);
            }
            report["gameHwnd"] = "0x" + hwnd.ToString("X");
            report["windowWaitMs"] = winSw.ElapsedMilliseconds;
            Check(hwnd != IntPtr.Zero && !proc.HasExited, "rux visible game window");
            if (hwnd == IntPtr.Zero) return Finish(report, reportPath, swTotal);

            // 2) 注入主 Real 探针并启动 G1 会话（Host-Outbound 管道先监听）。
            await using var server = new BridgeOutboundPipeServer(token, 6500, 3000);
            await using var channel = new RgssG1CommandChannel(token, server);
            report["sessionId"] = token.SessionId;
            var acceptTask = channel.WaitForConnectionAsync();
            var primaryBase = injector.InjectDll(proc.Id, realDll);
            Check(primaryBase != 0, "remote LoadLibraryW M3.4 real probe");
            var moduleSeen = injector.HasModule(Path.GetFileName(realDll));
            Check(moduleSeen, "probe module observed in game process module list");
            report["probeModuleBase"] = "0x" + primaryBase.ToString("X");
            var sidBytes = Convert.FromHexString(token.SessionId);
            var pipeName = server.PipeName;
            report["pipeName"] = pipeName;
            // Round357：状态文件路径含 Unicode（中文）段；Round362 升级为含代理对 emoji 与较长文件名，验证宽 API/UTF-8 长路径。
            var stateFileName1 = "g1-状态-😀-" + new string('长', 30) + "-" + new string('x', 50) + "-1.json";
            var stateFileName2 = "g1-状态-😀-" + new string('长', 30) + "-" + new string('x', 50) + "-2.json";
            var statePath = Path.Combine(tempDir, stateFileName1);
            report["statePath"] = statePath;
            var cfgKey = token.CopyKey();
            byte[] cfg;
            try { cfg = BuildConfigV2(pipeName, sidBytes, cfgKey, statePath); }
            finally { CryptographicOperations.ZeroMemory(cfgKey); }
            // G1InitV2 阻塞等宿主管道连接；远程线程调用与服务器 accept 并行。
            var initTask = Task.Run(() => injector.CallExport(primaryBase, realDll, "GTBoxRgssG1InitV2", cfg, 15000));
            var initThreadTask = Task.Run(async () =>
            {
                // server 已经开始 Listen；acceptTask 先完成，探针 G1Init 才能返回 0。
                return await initTask.ConfigureAwait(false);
            });
            try
            {
                await acceptTask.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                report["acceptError"] = ex.GetType().Name + ": " + ex.Message;
            }
            var initRc = await initThreadTask.ConfigureAwait(false);
            report["g1InitRc"] = initRc;
            Check(initRc == 0, "G1InitV2 returned 0 over real named pipe");
            if (initRc != 0) return Finish(report, reportPath, swTotal);
            var ping = await channel.PingAsync().ConfigureAwait(false);
            var caps = await channel.CapabilitiesAsync().ConfigureAwait(false);
            report["ping"] = ping.Payload;
            report["capabilities"] = string.Join(",", caps.Commands);
            Check(ping.Ok && ping.Payload == "pong", "G1 ping over real named pipe");
            Check(channel.Ready && caps.Audit == "host", "G1 capabilities accepted");

            // 3) 标题画面真实状态（state_read 经真实 RGSSEval + 状态文件回读）。
            RgssG1State? titleState = null;
            var stateSw = Stopwatch.StartNew();
            Exception? lastStateError = null;
            while (stateSw.ElapsedMilliseconds < 90000)
            {
                try
                {
                    titleState = await channel.StateReadAsync().ConfigureAwait(false);
                    if (titleState is not null && !titleState.InGame) break;
                }
                catch (Exception ex) { lastStateError = ex; }
                await Task.Delay(700).ConfigureAwait(false);
            }
            if (titleState is not null) states["title_before_start"] = StateObject(titleState);
            report["stateWaitMs"] = stateSw.ElapsedMilliseconds;
            if (lastStateError is not null) report["lastStateError"] = lastStateError.GetType().Name + ": " + lastStateError.Message;
            Check(titleState is not null && !titleState.InGame && titleState.MapId == 0, "real title state_read inGame=false mapId=0 via RGSSEval/state file");
            if (titleState is null) return Finish(report, reportPath, swTotal);
            Check(!titleState.CheatModule, "title state cheatModule=false before runtime module injection");

            // 4) 进入新游戏（历史 rux 使用 UP+ENTER）；轮询 state_read 直到 inGame=true。
            await Task.Delay(3000).ConfigureAwait(false);
            RealGameInjector.FocusAndKey(hwnd, 0x26); // VK_UP
            await Task.Delay(150).ConfigureAwait(false);
            RealGameInjector.FocusAndKey(hwnd, 0x0D); // VK_RETURN
            events.Add("sent UP+ENTER to enter game");
            RgssG1State? mapState = null;
            var mapSw = Stopwatch.StartNew();
            while (mapSw.ElapsedMilliseconds < 60000)
            {
                try
                {
                    mapState = await channel.StateReadAsync().ConfigureAwait(false);
                    if (mapState is not null && mapState.InGame) break;
                }
                catch (Exception ex) { lastStateError = ex; }
                if (mapSw.ElapsedMilliseconds > 15000 && mapState is { InGame: false })
                {
                    // 若游戏在标题/名字输入停留，补一次 ENTER；不改变游戏文件。
                    RealGameInjector.FocusAndKey(hwnd, 0x0D);
                    await Task.Delay(500).ConfigureAwait(false);
                }
                await Task.Delay(700).ConfigureAwait(false);
            }
            report["mapWaitMs"] = mapSw.ElapsedMilliseconds;
            if (mapState is not null) states["map_initial"] = StateObject(mapState);
            if (lastStateError is not null) report["lastStateError"] = lastStateError.GetType().Name + ": " + lastStateError.Message;
            Check(mapState is not null && mapState.InGame && mapState.MapId > 0, "real game reached map (inGame=true, mapId>0)");
            Check(mapState is not null && !string.IsNullOrEmpty(mapState.MapName) && mapState.PlayerX >= 0 && mapState.PlayerY >= 0,
                "real map name and player position read back");
            Check(mapState is not null && !mapState.CheatModule, "map initial cheatModule=false before runtime module injection");
            if (mapState is null) return Finish(report, reportPath, swTotal);
            var initialGold = mapState.Gold;

            // 5) 通过第二个实验探针副本旧认证入口注入产品 RgssCheats Ruby（纯内存；不写 Scripts/Game.ini）。
            var bootstrapDll = Path.Combine(outDir, "GTBoxRgssProbe32M3RealBootstrap.dll");
            File.Copy(realDll, bootstrapDll, overwrite: true);
            var bootstrapBase = injector.InjectDll(proc.Id, bootstrapDll);
            Check(bootstrapBase != 0, "remote LoadLibraryW bootstrap probe copy");
            var bootstrapRc = injector.BootstrapRuby(proc.Id, bootstrapBase, bootstrapDll, bootstrapRuby, bootstrapTokenKey);
            report["bootstrapAuthRunRc"] = bootstrapRc;
            Check(bootstrapRc == 0, "runtime RgssCheats Ruby injected via separate probe copy (no game files written)");
            await Task.Delay(1000).ConfigureAwait(false);

            Check(statePath.Contains("状态", StringComparison.Ordinal), "state path contains non-ASCII Unicode segment");
            Check(statePath.Contains("😀", StringComparison.Ordinal), "state path contains supplementary-plane emoji");
            Check(statePath.Length is >= 180 and <= 250, $"state path exercises long component (length {statePath.Length})");
            var s0 = await channel.StateReadAsync().ConfigureAwait(false);
            states["map_after_bootstrap"] = StateObject(s0);
            Check(File.Exists(statePath), "unicode state file exists on host path after state_read");
            Check(s0.CheatModule && s0.Gold == initialGold && s0.Modified == 0, "cheatModule=true after runtime injection; gold/modified unchanged");
            // 5a) 跨模块 bootstrap 旧探针（AuthReady、WM_APP+77）与 G1 队列子类（WM_APP+78）共存：
            //     G1 state_read 已安装 +78 子类；调用旧模块 AuthRun 执行无害脚本，随后再次 G1 state_read；重复一次。
            var bootRunRc1 = injector.BootstrapRunAuth(proc.Id, bootstrapBase, bootstrapDll, "::GTBoxCheats.god?", bootstrapTokenKey);
            report["bootstrapRunAuthRc1"] = bootRunRc1;
            Check(bootRunRc1 == 0, "bootstrap old AuthRun (WM_APP+77) succeeds while G1 queue subclass active");
            var stAfterBoot1 = await channel.StateReadAsync().ConfigureAwait(false);
            states["after_bootstrap_coexist1"] = StateObject(stAfterBoot1);
            Check(stAfterBoot1.CheatModule && stAfterBoot1.Gold == initialGold && stAfterBoot1.Modified == 0,
                "G1 state_read works after bootstrap WM_APP+77 call");
            var bootRunRc2 = injector.BootstrapRunAuth(proc.Id, bootstrapBase, bootstrapDll, "1 + 1", bootstrapTokenKey);
            report["bootstrapRunAuthRc2"] = bootRunRc2;
            Check(bootRunRc2 == 0, "bootstrap old AuthRun (WM_APP+77) still succeeds after G1 queue re-subclass");
            var stAfterBoot2 = await channel.StateReadAsync().ConfigureAwait(false);
            states["after_bootstrap_coexist2"] = StateObject(stAfterBoot2);
            Check(stAfterBoot2.CheatModule && stAfterBoot2.Gold == initialGold && stAfterBoot2.Modified == 0,
                "G1 state_read works after second bootstrap WM_APP+77 call");
            await VerifyCommandAsync(channel, commands, states, RgssG1Commands.GoldAdd10000, "", s =>
                s.Gold == initialGold + 10000 && s.Modified == 0, "gold_add_10000 real +10000");
            var afterGoldGold = (int)((Dictionary<string, object?>)states["after_gold_add_10000"]!)["gold"]!;
            await VerifyCommandAsync(channel, commands, states, RgssG1Commands.ToggleGod, "", s =>
                s.God && s.Wall == false && s.NoEncounter == false && s.Speed == 1 && s.Modified == 1 && s.Gold == afterGoldGold,
                "toggle_god real state god=true modified=1");
            await VerifyCommandAsync(channel, commands, states, RgssG1Commands.ToggleWall, "", s =>
                s.God && s.Wall && s.NoEncounter == false && s.Speed == 1 && s.Modified == 2 && s.Gold == afterGoldGold,
                "toggle_wall real state wall=true modified=2");
            await VerifyCommandAsync(channel, commands, states, RgssG1Commands.SpeedSet, "2", s =>
                s.God && s.Wall && s.Speed == 2 && s.Modified == 3 && s.Gold == afterGoldGold,
                "speed_set 2 real state speed=2 modified=3");
            await VerifyCommandAsync(channel, commands, states, RgssG1Commands.ToggleNoEncounter, "", s =>
                s.God && s.Wall && s.NoEncounter && s.Speed == 2 && s.Modified == 4 && s.Gold == afterGoldGold,
                "toggle_no_encounter real state noEncounter=true modified=4");
            await VerifyCommandAsync(channel, commands, states, RgssG1Commands.SpeedSet, "4", s =>
                s.God && s.Wall && s.NoEncounter && s.Speed == 4 && s.Modified == 4 && s.Gold == afterGoldGold,
                "speed_set 4 real state speed=4 modified=4");
            await VerifyCommandAsync(channel, commands, states, RgssG1Commands.RestoreAll, "", s =>
                !s.God && !s.Wall && !s.NoEncounter && s.Speed == 1 && s.Modified == 0 && s.Gold == afterGoldGold,
                "restore_all real resets flags/speed and keeps gold");

            // 5b) 真实 rux 主线程暂停：队列 pending 1000ms 超时→timeout_not_started；晚到 +78 不执行；恢复后显式重试生效。
            IntPtr gameThread = RealGameInjector.OpenVisibleWindowThread(proc.Id);
            Check(gameThread != IntPtr.Zero, "open rux window thread for suspend test");
            if (gameThread != IntPtr.Zero)
            {
                var suspendOk = RealGameInjector.SuspendThreadHandle(gameThread);
                Task<int>? bootPendTask = null;
                var swBootPend = Stopwatch.StartNew();
                try
                {
                    Check(suspendOk, "rux window thread suspended");
                    if (suspendOk)
                    {
                        var swPaused = Stopwatch.StartNew();
                        var pausedCmdTask = Task.Run(() => channel.CommandAsync(RgssG1Commands.ToggleGod));
                        await Task.Delay(300).ConfigureAwait(false);
                        // G1 命令 pending（窗口线程暂停）期间并发调用旧 bootstrap AuthRun（+77）；
                        // 恢复线程后旧 AuthRun 应成功（0），同时 G1 晚到 +78 仍因代号不符不执行。
                        swBootPend.Restart();
                        bootPendTask = Task.Run(() => injector.BootstrapRunAuth(proc.Id, bootstrapBase, bootstrapDll, "::GTBoxCheats.god?", bootstrapTokenKey));
                        var pausedResp = await pausedCmdTask.ConfigureAwait(false);
                        swPaused.Stop();
                        Check(!pausedResp.Ok && pausedResp.Code == RgssG1ResponseCodes.TimeoutNotStarted,
                            "suspended real rux main thread returns timeout_not_started");
                        Check(swPaused.ElapsedMilliseconds is >= 850 and <= 1700,
                            $"real timeout_not_started latency ~1000ms (actual {swPaused.ElapsedMilliseconds}ms)");
                        Check(!channel.Unknown && channel.Ready && !channel.Faulted,
                            "real timeout_not_started keeps Unknown=false and channel ready");
                    }
                }
                finally
                {
                    RealGameInjector.ResumeThreadHandle(gameThread);
                    RealGameInjector.CloseThreadHandle(gameThread);
                }
                if (suspendOk)
                {
                    var bootPendRc = -999;
                    if (bootPendTask is not null)
                    {
                        try { bootPendRc = await bootPendTask.WaitAsync(TimeSpan.FromSeconds(8)).ConfigureAwait(false); }
                        catch (Exception ex) { Console.WriteLine($"bootstrap pending AuthRun ended with {ex.GetType().Name}"); }
                        swBootPend.Stop();
                    }
                    report["bootstrapPendingRc"] = bootPendRc;
                    report["bootstrapPendingMs"] = swBootPend.ElapsedMilliseconds;
                    Check(bootPendRc == 0,
                        $"bootstrap AuthRun concurrent during G1 pending succeeds after resume (actual {bootPendRc})");
                    Check(swBootPend.ElapsedMilliseconds is >= 300 and <= 3500,
                        $"bootstrap pending AuthRun waits for resume (actual {swBootPend.ElapsedMilliseconds}ms)");
                    await Task.Delay(400).ConfigureAwait(false);
                    var stAfterPaused = await channel.StateReadAsync().ConfigureAwait(false);
                    states["after_real_paused_timeout"] = StateObject(stAfterPaused);
                    Check(!stAfterPaused.God && stAfterPaused.Modified == 0 && stAfterPaused.Gold == afterGoldGold,
                        "late WM_APP+78 after real timeout_not_started was not executed");
                    var retryResp = await channel.CommandAsync(RgssG1Commands.ToggleGod).ConfigureAwait(false);
                    var stRetry = await channel.StateReadAsync().ConfigureAwait(false);
                    states["after_real_paused_retry"] = StateObject(stRetry);
                    Check(retryResp.Ok && retryResp.Code == "ok" && stRetry.God && stRetry.Modified == 1 && stRetry.Gold == afterGoldGold,
                        "explicit retry after real timeout_not_started executes exactly once");
                    await channel.CommandAsync(RgssG1Commands.RestoreAll).ConfigureAwait(false);
                    var stRestored = await channel.StateReadAsync().ConfigureAwait(false);
                    states["after_real_paused_restore"] = StateObject(stRestored);
                    Check(!stRestored.God && stRestored.Modified == 0 && stRestored.Gold == afterGoldGold,
                        "real rux restores after timeout retry");
                }
            }
            // 5c) 真实 rux running Eval >5s：测试钩子让下一次 toggle_god 在游戏进程内 sleep 6s 后执行；
            //     期望约 5s 返回 unknown、Unknown=true；立即 state_read 得 busy；等待完成后 state_read 见到 god=true 并清除 Unknown。
            File.WriteAllText(slowTriggerPath, "slow-toggle-god");
            var swSlow = Stopwatch.StartNew();
            var slowCmdTask = Task.Run(() => channel.CommandAsync(RgssG1Commands.ToggleGod));
            await Task.Delay(300).ConfigureAwait(false);
            // 并发交错：G1 慢 Eval（WM_APP+78）执行期间，旧 bootstrap 探针 AuthRun（WM_APP+77）SendMessageTimeout 5s 超时。
            var swBootConc = Stopwatch.StartNew();
            var bootConcTask = Task.Run(() => injector.BootstrapRunAuth(proc.Id, bootstrapBase, bootstrapDll, "::GTBoxCheats.god?", bootstrapTokenKey));
            var slowResp = await slowCmdTask.ConfigureAwait(false);
            swSlow.Stop();
            var bootConcRc = await bootConcTask.ConfigureAwait(false);
            swBootConc.Stop();
            report["slowToggleUnknownCode"] = slowResp.Code;
            report["slowToggleUnknownMs"] = swSlow.ElapsedMilliseconds;
            report["bootstrapConcurrentRc"] = bootConcRc;
            report["bootstrapConcurrentMs"] = swBootConc.ElapsedMilliseconds;
            Check(bootConcRc == -1003,
                $"bootstrap AuthRun concurrent during slow G1 Eval times out (-1003) (actual {bootConcRc})");
            Check(swBootConc.ElapsedMilliseconds is >= 4500 and <= 6500,
                $"bootstrap concurrent SendMessageTimeout ~5000ms (actual {swBootConc.ElapsedMilliseconds}ms)");
            Check(!slowResp.Ok && slowResp.Code == RgssG1ResponseCodes.Unknown,
                "real slow RGSSEval returns unknown");
            Check(swSlow.ElapsedMilliseconds is >= 4500 and <= 6200,
                $"real unknown latency ~5000ms (actual {swSlow.ElapsedMilliseconds}ms)");
            Check(channel.Unknown && channel.Ready && !channel.Faulted,
                "real unknown sets Unknown gate, channel ready");
            Check(!File.Exists(slowTriggerPath), "real slow toggle trigger consumed exactly once");
            var mutationBlocked = false;
            try { await channel.CommandAsync(RgssG1Commands.ToggleGod).ConfigureAwait(false); }
            catch (InvalidOperationException) { mutationBlocked = true; }
            Check(mutationBlocked, "real mutation blocked while Unknown pending reconciliation");
            var swBusy = Stopwatch.StartNew();
            RgssG1NotStartedException? busyEx = null;
            try { await channel.StateReadAsync().ConfigureAwait(false); }
            catch (RgssG1NotStartedException ex) { busyEx = ex; }
            swBusy.Stop();
            report["slowStateBusyCode"] = busyEx?.ResponseCode ?? "";
            report["slowStateBusyMs"] = swBusy.ElapsedMilliseconds;
            Check(busyEx is not null && busyEx.ResponseCode == RgssG1ResponseCodes.Busy,
                "real state_read while slow Eval still running returns busy");
            Check(swBusy.ElapsedMilliseconds <= 500, $"real busy response prompt (actual {swBusy.ElapsedMilliseconds}ms)");
            Check(channel.Unknown && channel.Ready && !channel.Faulted,
                "real state_read busy keeps Unknown and does not fault channel");
            await Task.Delay(1800).ConfigureAwait(false);
            var stAfterSlow = await channel.StateReadAsync().ConfigureAwait(false);
            states["after_real_slow_unknown"] = StateObject(stAfterSlow);
            Check(!channel.Unknown && stAfterSlow.God && stAfterSlow.Modified == 1 && stAfterSlow.Gold == afterGoldGold,
                "real slow toggle completed after unknown and state_read reconciled Unknown");
            await channel.CommandAsync(RgssG1Commands.RestoreAll).ConfigureAwait(false);
            var stAfterSlowRestore = await channel.StateReadAsync().ConfigureAwait(false);
            states["after_real_slow_restore"] = StateObject(stAfterSlowRestore);
            Check(!stAfterSlowRestore.God && stAfterSlowRestore.Modified == 0 && stAfterSlowRestore.Gold == afterGoldGold,
                "real restore_all after unknown reconciliation resets state");
            var bootAfterConcRc = injector.BootstrapRunAuth(proc.Id, bootstrapBase, bootstrapDll, "::GTBoxCheats.god?", bootstrapTokenKey);
            report["bootstrapAfterConcurrentRc"] = bootAfterConcRc;
            Check(bootAfterConcRc == 0,
                "bootstrap AuthRun works again after G1 slow Eval/concurrent timeout window restored subclass");
            report["sequence"] = channel.Sequence;
            Check(channel.Sequence >= 17, "real G1 sequence advanced through all signed requests");

            // 6a) 负例：首会话仍活动时再次 G1InitV2 必返回 -2101，且不得破坏首会话状态路径。
            var busyInitRc = injector.CallExport(primaryBase, realDll, "GTBoxRgssG1InitV2", cfg, 6000);
            report["g1InitWhileActiveRc"] = busyInitRc;
            Check(busyInitRc == -2101, "G1InitV2 while active rejected with -2101");
            var stateAfterBusyInit = await channel.StateReadAsync().ConfigureAwait(false);
            states["after_rejected_second_init"] = StateObject(stateAfterBusyInit);
            Check(stateAfterBusyInit.Gold == afterGoldGold && stateAfterBusyInit.Modified == 0 &&
                  !stateAfterBusyInit.God && !stateAfterBusyInit.Wall && !stateAfterBusyInit.NoEncounter &&
                  stateAfterBusyInit.Speed == 1,
                "active session state path intact after rejected second G1InitV2");
            report["sequence"] = channel.Sequence;

            // 6) 第一会话在 pending 状态用真实 G1Stop 停止：暂停窗口线程→发 toggle_god→远程 G1Stop→恢复线程；
            //    期望 G1Stop 快速返回 0、在途命令仅 EOF 不误报 ok、进程存活。
            var stopRc = -1;
            var stopPendingMs = 0L;
            var stopCommandFalseOk = false;
            var stopThread = RealGameInjector.OpenVisibleWindowThread(proc.Id);
            if (stopThread != IntPtr.Zero)
            {
                var stopSuspended = RealGameInjector.SuspendThreadHandle(stopThread);
                try
                {
                    Check(stopSuspended, "rux window thread suspended for pending G1Stop");
                    if (stopSuspended)
                    {
                        var pendingStopTask = Task.Run(async () =>
                        {
                            try
                            {
                                var r = await channel.CommandAsync(RgssG1Commands.ToggleGod).ConfigureAwait(false);
                                if (r.Ok && r.Code == "ok") stopCommandFalseOk = true;
                                return r;
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"pending G1Stop command ended with {ex.GetType().Name}");
                                return null;
                            }
                        });
                        await Task.Delay(200).ConfigureAwait(false);
                        var swStop = Stopwatch.StartNew();
                        stopRc = injector.CallExport(primaryBase, realDll, "GTBoxRgssG1Stop", IntPtr.Zero, 6000);
                        swStop.Stop();
                        stopPendingMs = swStop.ElapsedMilliseconds;
                        Console.WriteLine($"G1_STOP_PENDING_RC={stopRc} MS={stopPendingMs} GAME_EXITED={proc.HasExited}");
                        try { await pendingStopTask.WaitAsync(TimeSpan.FromSeconds(6)).ConfigureAwait(false); } catch { }
                        Check(!stopCommandFalseOk, "in-flight command during pending G1Stop was not reported ok");
                    }
                }
                finally
                {
                    RealGameInjector.ResumeThreadHandle(stopThread);
                    RealGameInjector.CloseThreadHandle(stopThread);
                }
                await Task.Delay(300).ConfigureAwait(false);
            }
            else
            {
                Check(false, "open rux window thread for pending G1Stop");
                stopRc = injector.CallExport(primaryBase, realDll, "GTBoxRgssG1Stop", IntPtr.Zero, 6000);
            }
            report["g1StopRc"] = stopRc;
            report["g1StopPendingMs"] = stopPendingMs;
            Check(stopRc == 0 && !proc.HasExited, "first G1 session stopped while pending without killing game");
            Check(stopPendingMs is >= 0 and <= 1200, $"pending G1Stop returns promptly (actual {stopPendingMs}ms)");
            if (proc.HasExited) return Finish(report, reportPath, swTotal);

            // 6a) G1 使用后禁止回退到旧无认证入口/重新 AuthInit（只允许继续 G1 会话）。
            var legacyRunRc = injector.CallExport(primaryBase, realDll, "GTBoxRgssRun", Encoding.ASCII.GetBytes("1\0"), 3000);
            report["legacyRunAfterStopRc"] = legacyRunRc;
            Check(legacyRunRc == -2013, "legacy unauthenticated Run blocked after G1 session");
            var authAfterStopRc = injector.CallExport(primaryBase, realDll, "GTBoxRgssAuthInit", new byte[32], 3000);
            report["authInitAfterStopRc"] = authAfterStopRc;
            Check(authAfterStopRc == -2019, "AuthInit blocked after G1 session stop");

            // 6b) 第二会话：新 token/server/channel + 新状态文件，同一 rux 进程/同一探针模块。
            var token2 = BridgeSessionToken.Create();
            await using var server2 = new BridgeOutboundPipeServer(token2, 6500, 3000);
            await using var channel2 = new RgssG1CommandChannel(token2, server2);
            report["sessionId2"] = token2.SessionId;
            report["pipeName2"] = server2.PipeName;
            var acceptTask2 = channel2.WaitForConnectionAsync();
            var statePath2 = Path.Combine(tempDir, stateFileName2);
            report["statePath2"] = statePath2;
            var sid2 = Convert.FromHexString(token2.SessionId);
            var key2 = token2.CopyKey();
            byte[] cfg2;
            try { cfg2 = BuildConfigV2(server2.PipeName, sid2, key2, statePath2); }
            finally { CryptographicOperations.ZeroMemory(key2); }
            var init2Task = Task.Run(() => injector.CallExport(primaryBase, realDll, "GTBoxRgssG1InitV2", cfg2, 15000));
            try { await acceptTask2.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false); }
            catch (Exception ex) { report["accept2Error"] = ex.GetType().Name + ": " + ex.Message; }
            var init2Rc = await init2Task.ConfigureAwait(false);
            report["g1Init2Rc"] = init2Rc;
            Check(init2Rc == 0, "same-process second G1InitV2 returned 0 after G1Stop");
            if (init2Rc != 0) return Finish(report, reportPath, swTotal);
            var ping2 = await channel2.PingAsync().ConfigureAwait(false);
            var caps2 = await channel2.CapabilitiesAsync().ConfigureAwait(false);
            Check(ping2.Ok && ping2.Payload == "pong", "second G1 ping over new named pipe");
            Check(channel2.Ready && caps2.Audit == "host", "second G1 capabilities accepted");
            var restartState = await channel2.StateReadAsync().ConfigureAwait(false);
            states["after_restart"] = StateObject(restartState);
            // 慢 Eval 测试让真实游戏多运行约 1s，开场事件可能自然换图（实测 21 開始用真っ暗 -> 3 冒険者ギルド）；
            // 第二会话只断言仍在游戏内、金币/作弊模块/复位标志保持一致，不固定要求地图 ID 不变。
            Check(restartState.InGame && restartState.MapId > 0 && restartState.Gold == afterGoldGold &&
                  restartState.Modified == 0 && restartState.CheatModule && !restartState.God && !restartState.Wall &&
                  !restartState.NoEncounter && restartState.Speed == 1,
                $"second session state_read preserves in-game/gold/cheatModule and reset flags (mapId={restartState.MapId})");
            await VerifyCommandAsync(channel2, commands, states, RgssG1Commands.ToggleGod, "", s =>
                s.God && s.Modified == 1 && s.Gold == afterGoldGold,
                "second session toggle_god real state god=true modified=1", "restart_after_");
            await VerifyCommandAsync(channel2, commands, states, RgssG1Commands.RestoreAll, "", s =>
                !s.God && !s.Wall && !s.NoEncounter && s.Speed == 1 && s.Modified == 0 && s.Gold == afterGoldGold,
                "second session restore_all resets flags/speed and keeps gold", "restart_after_");
            report["sequence2"] = channel2.Sequence;
            Check(channel2.Sequence >= 7, "second G1 sequence advanced through signed requests");

            // 7) 第二会话收尾软禁用：默认 pending 状态；disposeMode=running-disable 时改为慢 Eval 运行中 Disable。
            var runningDisableFast = string.Equals(disposeMode, "running-disable-fast", StringComparison.Ordinal);
            var runningDisableMode = string.Equals(disposeMode, "running-disable", StringComparison.Ordinal) || runningDisableFast;
            report["disposeMode"] = disposeMode;
            report["runningDisableRubySleepSeconds"] = runningDisableFast ? 3 : 6;
            var disablePendingRc = 0;
            var disablePendingMs = 0L;
            var runningDisableRc = 0L;
            var runningDisableMs = 0L;
            var runningDisableSecondRc = 0L;
            if (runningDisableMode)
            {
                // 7R) 慢 Eval 运行中真实 Disable：触发文件使 toggle_god 在游戏内 sleep 6；
                //     约300ms 后远程 Disable，期望等待 G1Stop 1.5s 后返回 -2106（不杀进程），
                //     在途命令最后为 unknown/EOF 不误报 ok；等 Ruby 完成后再次 Disable 返回 0。
                var runningTriggerPath = runningDisableFast ? fastTriggerPath : slowTriggerPath;
                File.WriteAllText(runningTriggerPath, runningDisableFast ? "fast-toggle-running-disable" : "slow-toggle-running-disable");
                var runningFalseOk = false;
                var runningInFlightOutcome = "";
                var runningCmdSw = Stopwatch.StartNew();
                var runningCmdTask = Task.Run(async () =>
                {
                    try
                    {
                        var r = await channel2.CommandAsync(RgssG1Commands.ToggleGod).ConfigureAwait(false);
                        if (r.Ok && r.Code == "ok") runningFalseOk = true;
                        runningInFlightOutcome = r.Code;
                        return r;
                    }
                    catch (Exception ex)
                    {
                        runningInFlightOutcome = ex.GetType().Name;
                        Console.WriteLine($"running Disable command ended with {ex.GetType().Name}");
                        return null;
                    }
                });
                await Task.Delay(300).ConfigureAwait(false);
                Task<int>? bootDisableTask = null;
                var swBootDisable = Stopwatch.StartNew();
                var swRunDisable = Stopwatch.StartNew();
                var runningDisableTask = Task.Run(() => injector.CallExport(primaryBase, realDll, "GTBoxRgssDisable", IntPtr.Zero, 6000));
                if (!runningDisableFast)
                {
                    swBootDisable.Restart();
                    bootDisableTask = Task.Run(async () =>
                    {
                        await Task.Delay(200).ConfigureAwait(false);
                        return injector.BootstrapRunAuth(proc.Id, bootstrapBase, bootstrapDll, "::GTBoxCheats.god?", bootstrapTokenKey);
                    });
                }
                runningDisableRc = await runningDisableTask.ConfigureAwait(false);
                swRunDisable.Stop();
                runningDisableMs = swRunDisable.ElapsedMilliseconds;
                Console.WriteLine($"G1_DISABLE_RUNNING_RC={runningDisableRc} MS={runningDisableMs} GAME_EXITED={proc.HasExited}");
                report["runningDisableRc"] = runningDisableRc;
                report["runningDisableMs"] = runningDisableMs;
                Check(runningDisableRc == -2106 && !proc.HasExited,
                    "Disable while slow Eval running returns -2106 and keeps process alive");
                Check(runningDisableMs is >= 1200 and <= 3000,
                    $"running Disable -2106 waits ~1500ms (actual {runningDisableMs}ms)");
                Check(!File.Exists(runningTriggerPath), "running Disable slow trigger consumed exactly once");
                try { await runningCmdTask.WaitAsync(TimeSpan.FromSeconds(9)).ConfigureAwait(false); } catch { }
                runningCmdSw.Stop();
                report["runningDisableInFlightOutcome"] = runningInFlightOutcome;
                report["runningDisableInFlightMs"] = runningCmdSw.ElapsedMilliseconds;
                Check(!runningFalseOk, "in-flight command during running Disable was not reported ok");
                Check(runningInFlightOutcome == "unknown" || runningInFlightOutcome == "EndOfStreamException",
                    $"in-flight command during running Disable ended not ok (actual {runningInFlightOutcome})");
                var inFlightMinMs = runningDisableFast ? 2000 : 4500;
                var inFlightMaxMs = runningDisableFast ? 5000 : 8000;
                Check(runningCmdSw.ElapsedMilliseconds >= inFlightMinMs && runningCmdSw.ElapsedMilliseconds <= inFlightMaxMs,
                    $"in-flight command during running Disable ended after Ruby window (actual {runningCmdSw.ElapsedMilliseconds}ms, expected {inFlightMinMs}-{inFlightMaxMs})");
                if (bootDisableTask is not null)
                {
                    var bootDisableRc = -999;
                    try { bootDisableRc = await bootDisableTask.WaitAsync(TimeSpan.FromSeconds(8)).ConfigureAwait(false); }
                    catch (Exception ex) { Console.WriteLine($"bootstrap Disable-transition AuthRun ended with {ex.GetType().Name}"); }
                    swBootDisable.Stop();
                    report["bootstrapDisableTransitionRc"] = bootDisableRc;
                    report["bootstrapDisableTransitionMs"] = swBootDisable.ElapsedMilliseconds;
                    Check(bootDisableRc == -1003,
                        $"bootstrap AuthRun concurrent during running Disable times out (-1003) (actual {bootDisableRc})");
                    Check(swBootDisable.ElapsedMilliseconds is >= 4200 and <= 6500,
                        $"bootstrap Disable-transition AuthRun waits ~5000ms (actual {swBootDisable.ElapsedMilliseconds}ms)");
                }
                await Task.Delay(500).ConfigureAwait(false);
                var swSecondDisable = Stopwatch.StartNew();
                runningDisableSecondRc = injector.CallExport(primaryBase, realDll, "GTBoxRgssDisable", IntPtr.Zero, 6000);
                swSecondDisable.Stop();
                report["runningDisableSecondRc"] = runningDisableSecondRc;
                report["runningDisableSecondMs"] = swSecondDisable.ElapsedMilliseconds;
                Console.WriteLine($"G1_DISABLE_SECOND_RC={runningDisableSecondRc} MS={swSecondDisable.ElapsedMilliseconds} GAME_EXITED={proc.HasExited}");
                Check(runningDisableSecondRc == 0 && !proc.HasExited,
                    "second Disable after slow Ruby completion returns 0");
                if (!runningDisableFast)
                {
                    var bootAfterDisable = injector.BootstrapRunAuth(proc.Id, bootstrapBase, bootstrapDll, "::GTBoxCheats.god?", bootstrapTokenKey);
                    report["bootstrapAfterDisableTransitionRc"] = bootAfterDisable;
                    Check(bootAfterDisable == 0, "bootstrap AuthRun works after running Disable transition");
                }
                if (proc.HasExited) return Finish(report, reportPath, swTotal);
            }
            else
            {
                // 7) 第二会话在 pending 状态用真实 Disable 软禁用：暂停窗口线程→后台发 toggle_god→远程 Disable→恢复线程；
                //    期望 Disable 快速返回 0、在途命令仅 EOF 不误报 ok、之后 AuthInit/G1InitV2 永久禁用 -2019。
                if (int.TryParse(Environment.GetEnvironmentVariable("G1_HOLD_BEFORE_CLOSE_MS"), out var holdMs) && holdMs > 0)
                {
                    Console.WriteLine($"HOLD_BEFORE_CLOSE_MS={holdMs}");
                    await Task.Delay(holdMs).ConfigureAwait(false);
                }
                disablePendingRc = -1;
                disablePendingMs = 0L;
                var disableCommandFalseOk = false;
                Task<int>? bootPendingDisableTask = null;
                var swBootPendingDisable = Stopwatch.StartNew();
                var disableThread = RealGameInjector.OpenVisibleWindowThread(proc.Id);
                if (disableThread != IntPtr.Zero)
                {
                    var disableSuspended = RealGameInjector.SuspendThreadHandle(disableThread);
                    try
                    {
                        Check(disableSuspended, "rux window thread suspended for pending Disable");
                        if (disableSuspended)
                        {
                            var pendingDisableTask = Task.Run(async () =>
                            {
                                try
                                {
                                    var r = await channel2.CommandAsync(RgssG1Commands.ToggleGod).ConfigureAwait(false);
                                    if (r.Ok && r.Code == "ok") disableCommandFalseOk = true;
                                    return r;
                                }
                                catch (Exception ex)
                                {
                                    Console.WriteLine($"pending Disable command ended with {ex.GetType().Name}");
                                    return null;
                                }
                            });
                            await Task.Delay(200).ConfigureAwait(false);
                            var swDisable = Stopwatch.StartNew();
                            disablePendingRc = injector.CallExport(primaryBase, realDll, "GTBoxRgssDisable", IntPtr.Zero, 6000);
                            swDisable.Stop();
                            disablePendingMs = swDisable.ElapsedMilliseconds;
                            Console.WriteLine($"G1_DISABLE_PENDING_RC={disablePendingRc} MS={disablePendingMs} GAME_EXITED={proc.HasExited}");
                            try { await pendingDisableTask.WaitAsync(TimeSpan.FromSeconds(6)).ConfigureAwait(false); } catch { }
                            Check(!disableCommandFalseOk, "in-flight command during pending Disable was not reported ok");
                            // G1 Disable 已关闭 G1 会话/恢复窗口过程，窗口线程仍暂停：此时并发旧 bootstrap AuthRun，恢复后应成功 0。
                            swBootPendingDisable.Restart();
                            bootPendingDisableTask = Task.Run(() => injector.BootstrapRunAuth(proc.Id, bootstrapBase, bootstrapDll, "::GTBoxCheats.god?", bootstrapTokenKey));
                        }
                    }
                    finally
                    {
                        RealGameInjector.ResumeThreadHandle(disableThread);
                        RealGameInjector.CloseThreadHandle(disableThread);
                    }
                    await Task.Delay(300).ConfigureAwait(false);
                }
                else
                {
                    Check(false, "open rux window thread for pending Disable");
                    disablePendingRc = injector.CallExport(primaryBase, realDll, "GTBoxRgssDisable", IntPtr.Zero, 6000);
                }
                var bootPendingDisableRc = -999;
                if (bootPendingDisableTask is not null)
                {
                    try { bootPendingDisableRc = await bootPendingDisableTask.WaitAsync(TimeSpan.FromSeconds(8)).ConfigureAwait(false); }
                    catch (Exception ex) { Console.WriteLine($"bootstrap pending Disable AuthRun ended with {ex.GetType().Name}"); }
                    swBootPendingDisable.Stop();
                }
                report["bootstrapPendingDisableRc"] = bootPendingDisableRc;
                report["bootstrapPendingDisableMs"] = swBootPendingDisable.ElapsedMilliseconds;
                Check(bootPendingDisableRc == 0,
                    $"bootstrap AuthRun concurrent during pending Disable succeeds after resume (actual {bootPendingDisableRc})");
                Check(swBootPendingDisable.ElapsedMilliseconds is >= 0 and <= 3000,
                    $"bootstrap pending Disable AuthRun completes promptly after resume (actual {swBootPendingDisable.ElapsedMilliseconds}ms)");
                report["disablePendingRc"] = disablePendingRc;
                report["disablePendingMs"] = disablePendingMs;
                Check(disablePendingRc == 0 && !proc.HasExited, "second G1 session disabled while pending without killing game");
                Check(disablePendingMs is >= 0 and <= 1200, $"pending Disable returns promptly (actual {disablePendingMs}ms)");
                if (proc.HasExited) return Finish(report, reportPath, swTotal);
            }

            // 7a) Disable 之后旧 AuthInit 与 G1InitV2 都应永久禁用 -2019（不得重新建立会话/写状态路径）。
            var authAfterDisableRc = injector.CallExport(primaryBase, realDll, "GTBoxRgssAuthInit", new byte[32], 3000);
            report["authInitAfterDisableRc"] = authAfterDisableRc;
            Check(authAfterDisableRc == -2019, "AuthInit blocked after G1 Disable (-2019)");
            var g1InitAfterDisableRc = injector.CallExport(primaryBase, realDll, "GTBoxRgssG1InitV2", cfg2, 6000);
            report["g1InitAfterDisableRc"] = g1InitAfterDisableRc;
            Check(g1InitAfterDisableRc == -2019, "G1InitV2 blocked after G1 Disable (-2019)");

            // 7b) 软禁用 bootstrap（主探针已禁用，二次 G1Stop 不再调用），关闭游戏（不远程 FreeLibrary）。
            var bootstrapDisableRc = injector.CallExport(bootstrapBase, bootstrapDll, "GTBoxRgssDisable", IntPtr.Zero, 6000);
            report["bootstrapDisableRc"] = bootstrapDisableRc;
            Console.WriteLine($"BOOTSTRAP_DISABLE_RC={bootstrapDisableRc} GAME_EXITED={proc.HasExited}");
            await Task.Delay(300).ConfigureAwait(false);
            if (runningDisableMode)
                Check(stopRc == 0 && runningDisableRc == -2106 && runningDisableSecondRc == 0 && bootstrapDisableRc == 0,
                    "G1Stop(first pending)/Disable(running -2106 -> second 0 + bootstrap) return 0/-2106/0");
            else
                Check(stopRc == 0 && disablePendingRc == 0 && bootstrapDisableRc == 0,
                    "G1Stop(first pending)/Disable(second pending + bootstrap) return 0");
        }
        catch (Exception ex)
        {
            report["exception"] = ex.GetType().FullName + ": " + ex.Message + "\n" + ex.StackTrace;
            Console.WriteLine("REAL_GAME_EXCEPTION " + ex.GetType().Name + ": " + ex.Message);
            _failed++;
        }
        finally
        {
            if (proc is not null)
            {
                try
                {
                    // 直启 rux(RGSS300) 注入后的 WM_CLOSE 行为不稳定：有时销毁窗口后进程悬挂，有时自行以非零码退出。
                    // 因此先向游戏线程发送 WM_QUIT（主消息循环退出，进程正常以 0 结束），不销毁窗口、不强杀；
                    // 仅当仍未退出时才回退 WM_CLOSE，最后才强杀。
                    if (!proc.HasExited)
                    {
                        // 只向游戏窗口所属线程发送 WM_QUIT；向所有线程广播可能让工作线程以随机退出码结束进程。
                        var posted = RealGameInjector.PostQuitToGameWindowThread(proc.Id);
                        closeMethod = "wm_quit(" + posted + ")";
                        proc.WaitForExit(6000);
                    }
                    if (!proc.HasExited)
                    {
                        var hw = RealGameInjector.FindVisibleGameWindow(proc.Id);
                        if (hw == IntPtr.Zero) { try { proc.Refresh(); hw = proc.MainWindowHandle; } catch { } }
                        if (hw != IntPtr.Zero)
                        {
                            RealGameInjector.RequestClose(hw);
                            closeMethod += "+wm_close";
                            proc.WaitForExit(4000);
                        }
                    }
                    string finalMethod;
                    if (!proc.HasExited)
                    {
                        closeMethod += "+kill";
                        try { proc.Kill(true); } catch { }
                        proc.WaitForExit(5000);
                        finalMethod = closeMethod;
                    }
                    else finalMethod = closeMethod;
                    gameExitCode = proc.HasExited ? proc.ExitCode : -1;
                    gameClosedCleanly = proc.HasExited && gameExitCode == 0 && !finalMethod.EndsWith("+kill", StringComparison.Ordinal);
                    report["closeMethod"] = finalMethod;
                }
                catch (Exception ex) { report["closeError"] = ex.GetType().Name + ": " + ex.Message; }
                report["gameClosedCleanly"] = gameClosedCleanly;
                report["gameExitCode"] = gameExitCode;
                report["processExited"] = proc.HasExited;
                Console.WriteLine($"GAME_PID={proc.Id} GAME_EXIT={gameExitCode} CLEAN={gameClosedCleanly} METHOD={closeMethod} EXITED={proc.HasExited}");
            }
            injector.Dispose();
            try { if (bootstrapTokenKey is not null) CryptographicOperations.ZeroMemory(bootstrapTokenKey); } catch { }
        }
        Check(gameClosedCleanly, "rux closed cleanly (WM_QUIT first, no force-kill, exit code 0)");
        report["godotDataLatestAfter"] = LatestWriteUtc(GodotDataDir());
        report["elapsedMs"] = swTotal.ElapsedMilliseconds;
        return Finish(report, reportPath, swTotal);
    }

    private static async Task VerifyCommandAsync(RgssG1CommandChannel channel, List<object?> commands,
        Dictionary<string, object?> states, string name, string args, Func<RgssG1State, bool> predicate, string checkName, string statePrefix = "after_")
    {
        var response = await channel.CommandAsync(name, args).ConfigureAwait(false);
        var state = await channel.StateReadAsync().ConfigureAwait(false);
        commands.Add(new Dictionary<string, object?>
        {
            ["name"] = name, ["args"] = args, ["ok"] = response.Ok, ["code"] = response.Code,
            ["sequence"] = response.Sequence, ["state"] = StateObject(state),
        });
        states[statePrefix + name] = StateObject(state);
        Check(response.Ok && response.Code == "ok" && predicate(state), checkName);
    }

    private static Dictionary<string, object?> StateObject(RgssG1State s) => new()
    {
        ["ok"] = s.Ok, ["inGame"] = s.InGame, ["gold"] = s.Gold, ["god"] = s.God, ["wall"] = s.Wall,
        ["noEncounter"] = s.NoEncounter, ["speed"] = s.Speed, ["mapId"] = s.MapId, ["mapName"] = s.MapName,
        ["playerX"] = s.PlayerX, ["playerY"] = s.PlayerY, ["modified"] = s.Modified,
        ["modifiedCount"] = s.ModifiedCount, ["cheatModule"] = s.CheatModule,
        ["stateDigest"] = RgssG1StateDigest.Compute(s),
    };

    private static int Finish(Dictionary<string, object?> report, string reportPath, Stopwatch sw)
    {
        report["elapsedMs"] = sw.ElapsedMilliseconds;
        report["passed"] = _passed;
        report["failed"] = _failed;
        report["allPassed"] = _failed == 0;
        try
        {
            var json = JsonSerializer.Serialize(report, new JsonSerializerOptions
            {
                WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            });
            File.WriteAllText(reportPath, json, new UTF8Encoding(false));
        }
        catch (Exception ex) { Console.WriteLine("REPORT_WRITE_FAILED " + ex.Message); }
        Console.WriteLine($"RESULT passed={_passed} failed={_failed}");
        Console.WriteLine(_failed == 0 ? "ALL_TESTS_PASSED" : "TESTS_FAILED");
        return _failed == 0 ? 0 : 1;
    }

    private static string GodotDataDir() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Godot");

    private static string LatestWriteUtc(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return "missing";
            var latest = DateTime.MinValue;
            var stack = new Stack<string>();
            stack.Push(dir);
            while (stack.Count > 0)
            {
                var d = stack.Pop();
                try { foreach (var f in Directory.EnumerateFiles(d)) { try { var t = new FileInfo(f).LastWriteTimeUtc; if (t > latest) latest = t; } catch { } } } catch { }
                try { foreach (var sub in Directory.EnumerateDirectories(d)) stack.Push(sub); } catch { }
            }
            return latest == DateTime.MinValue ? "empty" : latest.ToString("yyyy-MM-dd HH:mm:ss") + "Z";
        }
        catch (Exception ex) { return "error:" + ex.GetType().Name; }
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
}

/// <summary>实验远程注入器：只用于审计隔离游戏进程；不引用或修改产品 RgssInjectionClient。</summary>
internal sealed class RealGameInjector : IDisposable
{
    private const uint ProcessCreateThread = 0x0002;
    private const uint ProcessQueryInformation = 0x0400;
    private const uint ProcessVmOperation = 0x0008;
    private const uint ProcessVmRead = 0x0010;
    private const uint ProcessVmWrite = 0x0020;
    private const uint MemCommit = 0x1000;
    private const uint MemReserve = 0x2000;
    private const uint MemRelease = 0x8000;
    private const uint PageReadWrite = 0x04;
    private const uint WaitObject0 = 0;
    private const uint AuthMagic = 0x47545541;

    private IntPtr _h;
    private int _pid;

    public long InjectDll(int pid, string dllPath)
    {
        if (_h == IntPtr.Zero)
        {
            _h = OpenProcess(ProcessCreateThread | ProcessQueryInformation | ProcessVmOperation | ProcessVmRead | ProcessVmWrite, false, pid);
            if (_h == IntPtr.Zero) throw new InvalidOperationException("OpenProcess failed err=" + Marshal.GetLastWin32Error());
            _pid = pid;
            if (!IsWow64Process(_h, out var wow) || !wow) throw new InvalidOperationException("target is not WOW64/x86");
        }
        var kernel32 = GetModules(_h).FirstOrDefault(x => x.Name.Equals("kernel32.dll", StringComparison.OrdinalIgnoreCase) && x.Base > 0 && x.Base <= 0xFFFFFFFFL);
        if (kernel32.Name is null) throw new InvalidOperationException("kernel32 module not found in target");
        var sysWowKernel = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "SysWOW64", "kernel32.dll");
        var loadRva = PeExportRva(sysWowKernel, "LoadLibraryW");
        var pathBytes = Encoding.Unicode.GetBytes(dllPath + "\0");
        var remote = AllocWrite(pathBytes);
        try
        {
            var thread = CreateRemoteThread(_h, IntPtr.Zero, UIntPtr.Zero, (IntPtr)(kernel32.Base + (long)loadRva), remote, 0, out _);
            if (thread == IntPtr.Zero) throw new InvalidOperationException("CreateRemoteThread(LoadLibraryW) failed err=" + Marshal.GetLastWin32Error());
            try
            {
                uint moduleBase = 0;
                if (WaitForSingleObject(thread, 12000) != WaitObject0 || !GetExitCodeThread(thread, out moduleBase) || moduleBase == 0)
                    throw new InvalidOperationException($"remote LoadLibraryW did not return module base (exit={moduleBase})");
                return moduleBase;
            }
            finally { CloseHandle(thread); }
        }
        finally { Free(remote); }
    }

    public bool HasModule(string moduleName)
    {
        try { return GetModules(_h).Any(m => m.Name.Equals(moduleName, StringComparison.OrdinalIgnoreCase)); }
        catch { return false; }
    }

    public int CallExport(long moduleBase, string dllPath, string exportName, byte[]? argBytes, uint waitMs)
    {
        IntPtr argPtr = IntPtr.Zero;
        if (argBytes is not null) argPtr = AllocWrite(argBytes);
        try { return CallExport(moduleBase, dllPath, exportName, argPtr, waitMs); }
        finally { if (argPtr != IntPtr.Zero) Free(argPtr); }
    }

    public int CallExport(long moduleBase, string dllPath, string exportName, IntPtr argPtr, uint waitMs)
    {
        var rva = PeExportRva(dllPath, exportName);
        var thread = CreateRemoteThread(_h, IntPtr.Zero, UIntPtr.Zero, (IntPtr)(moduleBase + rva), argPtr, 0, out _);
        if (thread == IntPtr.Zero) throw new InvalidOperationException($"CreateRemoteThread({exportName}) failed err=" + Marshal.GetLastWin32Error());
        try
        {
            if (WaitForSingleObject(thread, waitMs) != WaitObject0)
            {
                throw new TimeoutException($"{exportName} remote call timeout after {waitMs}ms");
            }
            if (!GetExitCodeThread(thread, out var exitCode))
                throw new InvalidOperationException($"{exportName} GetExitCodeThread failed");
            return unchecked((int)exitCode);
        }
        finally { CloseHandle(thread); }
    }

    /// <summary>旧认证入口（仅实验 bootstrap 副本使用）：AuthInit(key) → AuthRun({Magic,ScriptPtr,MacPtr,MacLen=64})。</summary>
    public int BootstrapRuby(int pid, long moduleBase, string dllPath, string ruby, byte[] key)
    {
        var authInitRva = PeExportRva(dllPath, "GTBoxRgssAuthInit");
        var authRunRva = PeExportRva(dllPath, "GTBoxRgssRunAuth");
        var script = Encoding.UTF8.GetBytes(ruby + "\0");
        var macHex = Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(ruby))).ToLowerInvariant();
        var mac = Encoding.ASCII.GetBytes(macHex);
        if (mac.Length != 64) throw new InvalidOperationException("bootstrap MAC length");
        var total = script.Length + mac.Length + 16;
        var remote = AllocWrite(new byte[total]);
        try
        {
            var block = new byte[total];
            Buffer.BlockCopy(script, 0, block, 0, script.Length);
            Buffer.BlockCopy(mac, 0, block, script.Length, mac.Length);
            var reqOff = script.Length + mac.Length;
            BitConverter.TryWriteBytes(block.AsSpan(reqOff, 4), AuthMagic);
            BitConverter.TryWriteBytes(block.AsSpan(reqOff + 4, 4), (uint)(remote.ToInt64() & 0xFFFFFFFF));
            BitConverter.TryWriteBytes(block.AsSpan(reqOff + 8, 4), (uint)((remote.ToInt64() + script.Length) & 0xFFFFFFFF));
            BitConverter.TryWriteBytes(block.AsSpan(reqOff + 12, 4), 64);
            if (!WriteProcessMemory(_h, remote, block, (nuint)block.Length, out _))
                throw new InvalidOperationException("WriteProcessMemory(bootstrap request) failed");
            var keyRemote = AllocWrite(key);
            try
            {
                var t1 = CreateRemoteThread(_h, IntPtr.Zero, UIntPtr.Zero, (IntPtr)(moduleBase + authInitRva), keyRemote, 0, out _);
                if (t1 == IntPtr.Zero) throw new InvalidOperationException("CreateRemoteThread(AuthInit) failed");
                try
                {
                    uint initCode = 0;
                    if (WaitForSingleObject(t1, 8000) != WaitObject0 || !GetExitCodeThread(t1, out initCode) || initCode != 0)
                        throw new InvalidOperationException($"bootstrap AuthInit failed code={initCode}");
                }
                finally { CloseHandle(t1); }
            }
            finally { Free(keyRemote); }
            var t2 = CreateRemoteThread(_h, IntPtr.Zero, UIntPtr.Zero, (IntPtr)(moduleBase + authRunRva), (IntPtr)(remote.ToInt64() + reqOff), 0, out _);
            if (t2 == IntPtr.Zero) throw new InvalidOperationException("CreateRemoteThread(AuthRun) failed");
            try
            {
                if (WaitForSingleObject(t2, 12000) != WaitObject0 || !GetExitCodeThread(t2, out var runCode))
                    throw new TimeoutException("bootstrap AuthRun timeout after 12000ms");
                return unchecked((int)runCode);
            }
            finally { CloseHandle(t2); }
        }
        finally { Free(remote); }
    }

    /// <summary>已 AuthInit 的 bootstrap 探针再次 RunAuth（不重复 AuthInit；用于与主 G1 探针共存验证）。</summary>
    public int BootstrapRunAuth(int pid, long moduleBase, string dllPath, string ruby, byte[] key)
    {
        var authRunRva = PeExportRva(dllPath, "GTBoxRgssRunAuth");
        var script = Encoding.UTF8.GetBytes(ruby + "\0");
        var macHex = Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(ruby))).ToLowerInvariant();
        var mac = Encoding.ASCII.GetBytes(macHex);
        if (mac.Length != 64) throw new InvalidOperationException("bootstrap MAC length");
        var total = script.Length + mac.Length + 16;
        var remote = AllocWrite(new byte[total]);
        try
        {
            var block = new byte[total];
            Buffer.BlockCopy(script, 0, block, 0, script.Length);
            Buffer.BlockCopy(mac, 0, block, script.Length, mac.Length);
            var reqOff = script.Length + mac.Length;
            BitConverter.TryWriteBytes(block.AsSpan(reqOff, 4), AuthMagic);
            BitConverter.TryWriteBytes(block.AsSpan(reqOff + 4, 4), (uint)(remote.ToInt64() & 0xFFFFFFFF));
            BitConverter.TryWriteBytes(block.AsSpan(reqOff + 8, 4), (uint)((remote.ToInt64() + script.Length) & 0xFFFFFFFF));
            BitConverter.TryWriteBytes(block.AsSpan(reqOff + 12, 4), 64);
            if (!WriteProcessMemory(_h, remote, block, (nuint)block.Length, out _))
                throw new InvalidOperationException("WriteProcessMemory(bootstrap run request) failed");
            var t2 = CreateRemoteThread(_h, IntPtr.Zero, UIntPtr.Zero, (IntPtr)(moduleBase + authRunRva), (IntPtr)(remote.ToInt64() + reqOff), 0, out _);
            if (t2 == IntPtr.Zero) throw new InvalidOperationException("CreateRemoteThread(AuthRun) failed");
            try
            {
                if (WaitForSingleObject(t2, 12000) != WaitObject0 || !GetExitCodeThread(t2, out var runCode))
                    throw new TimeoutException("bootstrap AuthRun timeout after 12000ms");
                return unchecked((int)runCode);
            }
            finally { CloseHandle(t2); }
        }
        finally { Free(remote); }
    }

    private IntPtr AllocWrite(byte[] bytes)
    {
        var remote = VirtualAllocEx(_h, IntPtr.Zero, (nuint)bytes.Length, MemCommit | MemReserve, PageReadWrite);
        if (remote == IntPtr.Zero) throw new InvalidOperationException("VirtualAllocEx failed err=" + Marshal.GetLastWin32Error());
        if (!WriteProcessMemory(_h, remote, bytes, (nuint)bytes.Length, out _))
        {
            var err = Marshal.GetLastWin32Error();
            Free(remote);
            throw new InvalidOperationException("WriteProcessMemory failed err=" + err);
        }
        return remote;
    }

    private void Free(IntPtr remote) { if (remote != IntPtr.Zero) { try { VirtualFreeEx(_h, remote, 0, MemRelease); } catch { } } }

    public static IntPtr OpenVisibleWindowThread(int pid)
    {
        var hw = FindVisibleGameWindow(pid);
        if (hw == IntPtr.Zero) return IntPtr.Zero;
        var tid = GetWindowThreadProcessId(hw, out _);
        if (tid == 0) return IntPtr.Zero;
        return OpenThread(0x0002, false, tid);
    }

    public static bool SuspendThreadHandle(IntPtr hThread) => hThread != IntPtr.Zero && SuspendThread(hThread) != uint.MaxValue;
    public static uint ResumeThreadHandle(IntPtr hThread) => hThread == IntPtr.Zero ? 0 : ResumeThread(hThread);
    public static void CloseThreadHandle(IntPtr hThread) { if (hThread != IntPtr.Zero) { try { CloseHandle(hThread); } catch { } } }

    public static int PostQuitToGameWindowThread(int pid)
    {
        var hw = FindVisibleGameWindow(pid);
        if (hw == IntPtr.Zero) return 0;
        var tid = GetWindowThreadProcessId(hw, out _);
        if (tid == 0) return 0;
        return PostThreadMessage(tid, 0x0012, IntPtr.Zero, IntPtr.Zero) ? 1 : 0;
    }

    public void Dispose()
    {
        if (_h != IntPtr.Zero) { try { CloseHandle(_h); } catch { } _h = IntPtr.Zero; }
    }

    private readonly record struct ModuleEntry(string Name, long Base);

    private static List<ModuleEntry> GetModules(IntPtr h)
    {
        var list = new List<ModuleEntry>();
        var mods = new IntPtr[2048];
        if (!EnumProcessModulesEx(h, mods, (uint)(mods.Length * IntPtr.Size), out var needed, 0x03)) return list;
        var count = Math.Min((int)(needed / (uint)IntPtr.Size), mods.Length);
        for (var i = 0; i < count; i++)
        {
            var sb = new StringBuilder(1024);
            if (GetModuleFileNameExW(h, mods[i], sb, (uint)sb.Capacity) == 0) continue;
            if (GetModuleInformation(h, mods[i], out var info, (uint)Marshal.SizeOf<ModuleInfo>()))
                list.Add(new ModuleEntry(Path.GetFileName(sb.ToString()), info.lpBaseOfDll.ToInt64()));
        }
        return list;
    }

    public static uint PeExportRva(string filePath, string exportName)
    {
        var b = File.ReadAllBytes(filePath);
        var eLfanew = BitConverter.ToInt32(b, 0x3C);
        if (BitConverter.ToUInt32(b, eLfanew) != 0x00004550) throw new InvalidDataException("not a PE file: " + filePath);
        var coff = eLfanew + 4;
        int numSections = BitConverter.ToUInt16(b, coff + 2);
        int sizeOptional = BitConverter.ToUInt16(b, coff + 16);
        int optional = coff + 20;
        int magic = BitConverter.ToUInt16(b, optional);
        int dataDir = optional + (magic == 0x20B ? 112 : 96);
        uint exportRva = BitConverter.ToUInt32(b, dataDir);
        if (exportRva == 0) throw new InvalidDataException("no export table: " + filePath);
        int secTable = optional + sizeOptional;
        long RvaToOffset(uint rva)
        {
            for (var i = 0; i < numSections; i++)
            {
                var s = secTable + i * 40;
                uint va = BitConverter.ToUInt32(b, s + 12);
                uint vs = BitConverter.ToUInt32(b, s + 8);
                uint rawSize = BitConverter.ToUInt32(b, s + 16);
                uint rawPtr = BitConverter.ToUInt32(b, s + 20);
                if (rva >= va && rva < va + Math.Max(vs, rawSize)) return rawPtr + (rva - va);
            }
            throw new InvalidDataException($"RVA 0x{rva:X} not in any section");
        }
        var expOff = (int)RvaToOffset(exportRva);
        var numNames = BitConverter.ToUInt32(b, expOff + 24);
        var addrFunctions = BitConverter.ToUInt32(b, expOff + 28);
        var addrNames = BitConverter.ToUInt32(b, expOff + 32);
        var addrOrds = BitConverter.ToUInt32(b, expOff + 36);
        for (var i = 0; i < numNames; i++)
        {
            var nameRva = BitConverter.ToUInt32(b, (int)RvaToOffset(addrNames) + i * 4);
            var noff = (int)RvaToOffset(nameRva);
            var end = noff;
            while (end < b.Length && b[end] != 0) end++;
            var name = Encoding.ASCII.GetString(b, noff, end - noff);
            if (name != exportName) continue;
            var ord = BitConverter.ToUInt16(b, (int)RvaToOffset(addrOrds) + i * 2);
            return BitConverter.ToUInt32(b, (int)RvaToOffset(addrFunctions) + ord * 4);
        }
        throw new InvalidDataException($"export {exportName} not found: {filePath}");
    }

    public static IntPtr FindVisibleGameWindow(int pid)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            GetWindowThreadProcessId(h, out var p);
            if (p != pid) return true;
            if (!GetWindowRect(h, out var r)) return true;
            if (r.Right - r.Left < 100 || r.Bottom - r.Top < 100) return true;
            found = h;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    public static void FocusAndKey(IntPtr hwnd, byte vk)
    {
        ShowWindow(hwnd, 9);
        SetForegroundWindow(hwnd);
        BringWindowToTop(hwnd);
        Thread.Sleep(250);
        var scan = (byte)MapVirtualKey(vk, 0);
        keybd_event(vk, scan, 0, UIntPtr.Zero);
        Thread.Sleep(120);
        keybd_event(vk, scan, 2, UIntPtr.Zero);
        Thread.Sleep(150);
    }

    public static void RequestClose(IntPtr hwnd) => PostMessage(hwnd, 0x0010, IntPtr.Zero, IntPtr.Zero);

    [StructLayout(LayoutKind.Sequential)]
    private struct ModuleInfo { public IntPtr lpBaseOfDll; public uint SizeOfImage; public IntPtr EntryPoint; }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWow64Process(IntPtr h, [MarshalAs(UnmanagedType.Bool)] out bool wow64);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr VirtualAllocEx(IntPtr h, IntPtr addr, nuint size, uint type, uint protect);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool VirtualFreeEx(IntPtr h, IntPtr addr, nuint size, uint freeType);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool WriteProcessMemory(IntPtr h, IntPtr addr, byte[] buffer, nuint size, out nuint written);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateRemoteThread(IntPtr h, IntPtr attrs, UIntPtr stack, IntPtr start, IntPtr param, uint flags, out uint tid);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetExitCodeThread(IntPtr hThread, out uint exitCode);
    [DllImport("psapi.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool EnumProcessModulesEx(IntPtr h, [Out] IntPtr[] modules, uint cb, out uint needed, uint filterFlag);
    [DllImport("psapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern uint GetModuleFileNameExW(IntPtr h, IntPtr module, StringBuilder filename, uint size);
    [DllImport("psapi.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetModuleInformation(IntPtr h, IntPtr module, out ModuleInfo info, uint cb);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out int pid);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extraInfo);
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool PostThreadMessage(uint threadId, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenThread(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint threadId);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern uint SuspendThread(IntPtr hThread);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern uint ResumeThread(IntPtr hThread);

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
}
