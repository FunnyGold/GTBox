using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using GTBox.Core.Runtime;

namespace GTBox.App;

/// <summary>
/// 内嵌运行的显示尺寸计算（EmbedDisplay）：启动参数、启动分辨率策略、等比/铺满的摆放。
/// 都是纯函数，可以确定性验证 ---- 不用依赖真实游戏窗口。
/// </summary>
public static partial class SelfTest
{
    private static void TestEmbedDisplay()
    {
        // ① 各引擎的启动参数
        Check("内嵌尺寸：Unity 参数带窗口模式与分辨率",
            EmbedDisplay.UnitArgs("unity", 1600, 900) == "-screen-fullscreen 0 -screen-width 1600 -screen-height 900",
            EmbedDisplay.UnitArgs("unity", 1600, 900));
        Check("内嵌尺寸：Godot 参数带 --resolution 与 --windowed",
            EmbedDisplay.UnitArgs("godot", 1600, 900) == "--resolution 1600x900 --windowed",
            EmbedDisplay.UnitArgs("godot", 1600, 900));
        Check("内嵌尺寸：其它引擎不加参数", EmbedDisplay.UnitArgs("renpy", 1600, 900) == "",
            "空串");
        // ①b Unity 启动门控：只认两个已实测的 NTRMAN/Unity 2021.3.33 Mono 样本，其它 Unity 游戏不能被延迟启动
        Check("内嵌尺寸：Unity 启动门控只匹配 NTRMAN 的 Chona / ChristaAndTonyo",
            NativeEmbedSession.IsUnityStartupGateApp("unity", "Chona.exe", "NTRMAN", "Chona")
            && NativeEmbedSession.IsUnityStartupGateApp("unity", "ChristaAndTonyo.exe", "NTRMAN", "ChristaAndTonyo"), "ok");
        Check("内嵌尺寸：Unity 启动门控不匹配其它 Unity/其它引擎",
            !NativeEmbedSession.IsUnityStartupGateApp("unity", "Adelaide Inn.exe", "NTRMAN", "Adelaide Inn")
            && !NativeEmbedSession.IsUnityStartupGateApp("unity", "Chona.exe", "NTRMAN", "Other")
            && !NativeEmbedSession.IsUnityStartupGateApp("godot", "Chona.exe", "NTRMAN", "Chona")
            && !NativeEmbedSession.IsUnityStartupGateApp(null, null, null, null), "ok");

        // ② 启动分辨率策略
        var follow = EmbedDisplay.PickLaunchSize(1366, 768, "follow", 1280, 720);
        Check("内嵌尺寸：跟随面板时用面板尺寸", follow.width == 1366 && follow.height == 768,
            $"{follow.width}×{follow.height}");
        var fixedMode = EmbedDisplay.PickLaunchSize(1366, 768, "fixed", 1280, 720);
        Check("内嵌尺寸：固定策略时用钉死的尺寸",
            fixedMode.width == 1280 && fixedMode.height == 720, $"{fixedMode.width}×{fixedMode.height}");
        var noPanel = EmbedDisplay.PickLaunchSize(0, 0, "follow", 1280, 720);
        Check("内嵌尺寸：面板还没布局时退回固定值",
            noPanel.width == 1280 && noPanel.height == 720, $"{noPanel.width}×{noPanel.height}");

        // ③ 等比摆放：16:9 画面放进 1000×1000 的方形面板 → 上下留黑边，居中
        var box = EmbedDisplay.Fit(16, 9, 1000, 1000, false);
        Check("内嵌尺寸：等比时保持宽高比并居中",
            box.width == 1000 && box.height == 562 && box.x == 0 && box.y == 219,
            $"({box.x},{box.y}) {box.width}×{box.height}");

        // ④ 铺满：直接填满
        var filled = EmbedDisplay.Fit(16, 9, 1000, 1000, true);
        Check("内嵌尺寸：铺满时填满面板",
            filled.width == 1000 && filled.height == 1000 && filled.x == 0 && filled.y == 0,
            $"{filled.width}×{filled.height}");

        // ⑤ 强制重排的尺寸序列：抖动后必须回到目标尺寸
        var plan = GTBox.Core.Runtime.NativeEmbedSession.RelayoutPlan(802, 749, 3);
        Check("内嵌尺寸：重排序列 6 次，抖动后回到目标尺寸",
            plan.Count == 6 &&
            plan.Where((_, i) => i % 2 == 1).All(p => p.width == 802 && p.height == 749) &&
            plan.Where((_, i) => i % 2 == 0).All(p => p.width == 800 && p.height == 747),
            $"{plan.Count} 次，末次 {plan[^1].width}×{plan[^1].height}");
        var plan1 = GTBox.Core.Runtime.NativeEmbedSession.RelayoutPlan(64, 64, 1);
        Check("内嵌尺寸：极小窗口重排不会算出 <64",
            plan1.All(p => p.width >= 64 && p.height >= 64),
            string.Join(",", plan1.Select(p => $"{p.width}x{p.height}")));

        // ⑥ DPI 修正：非 DPI 感知的游戏按逻辑像素设窗口
        var aware = EmbedDisplay.DpiAwareSize(1334, 1000, 1.5, false);
        Check("内嵌尺寸：DPI 感知进程保持物理像素", aware.width == 1334 && aware.height == 1000,
            $"{aware.width}×{aware.height}");
        var unaware = EmbedDisplay.DpiAwareSize(1334, 1000, 1.5, true);
        Check("内嵌尺寸：非 DPI 感知进程按 1/dpi 换算", unaware.width == 889 && unaware.height == 667,
            $"{unaware.width}×{unaware.height}");
        var dpi100 = EmbedDisplay.DpiAwareSize(1334, 1000, 1.0, true);
        Check("内嵌尺寸：100% 缩放时不做换算", dpi100.width == 1334 && dpi100.height == 1000,
            $"{dpi100.width}×{dpi100.height}");

        // ⑦ 人工校准：偏移与缩放围绕中心
        var cal = EmbedDisplay.ApplyCalibration(0, 200, 1000, 500, 1000, 1000, 10, -20, 100);
        Check("内嵌尺寸：校准偏移作用在中心", cal.x == 10 && cal.y == 180 && cal.width == 1000,
            $"({cal.x},{cal.y}) {cal.width}×{cal.height}");
        var half = EmbedDisplay.ApplyCalibration(0, 0, 1000, 500, 1000, 1000, 0, 0, 50);
        Check("内嵌尺寸：校准缩放围绕中心（50% → 500×250 居中）",
            half.width == 500 && half.height == 250 && half.x == 250 && half.y == 125,
            $"({half.x},{half.y}) {half.width}×{half.height}");

        // ⑦b 宽高比可信度：不可信时要按"铺满"处理，否则会留下大片黑边
        Check("内嵌尺寸：16:9 窗口的比例可信", EmbedDisplay.IsTrustworthyAspect(16.0 / 9, 802.0 / 749), "ok");
        Check("内嵌尺寸：等于启动比例时不可信（那是我们摆的）",
            !EmbedDisplay.IsTrustworthyAspect(802.0 / 749, 802.0 / 749), "ok");
        Check("内嵌尺寸：接近方形的窗口比例不可信",
            !EmbedDisplay.IsTrustworthyAspect(1.038, 1.0), "ok");
        Check("内嵌尺寸：离谱比例不可信",
            !EmbedDisplay.IsTrustworthyAspect(5.0, 1.0) && !EmbedDisplay.IsTrustworthyAspect(0, 1.0), "ok");

        // ⑦c Round27：固定尺寸窗口回退纯判定/居中（真实 WOLF 2.23：带尺寸 MoveWindow 同步被改回 960×540 + 自身偏移；仅 SWP_NOSIZE 定位有效）
        Check("内嵌尺寸：请求尺寸与实际不符才判为回退（1264×711→960×540、800×600→960×540 是；尺寸一致否）",
            NativeEmbedSession.ShouldUseNativeSizeFallback(1264, 711, 960, 540)
            && NativeEmbedSession.ShouldUseNativeSizeFallback(800, 600, 960, 540)
            && !NativeEmbedSession.ShouldUseNativeSizeFallback(1264, 711, 1264, 711)
            && !NativeEmbedSession.ShouldUseNativeSizeFallback(960, 540, 960, 540)
            && !NativeEmbedSession.ShouldUseNativeSizeFallback(0, 711, 960, 540)
            && !NativeEmbedSession.ShouldUseNativeSizeFallback(1264, 711, 0, 0), "ok");
        Check("内嵌尺寸：回退判定容差 4px（差 4 不算拒绝；差 5 才回退）",
            !NativeEmbedSession.ShouldUseNativeSizeFallback(1264, 711, 1260, 707)
            && NativeEmbedSession.ShouldUseNativeSizeFallback(1264, 711, 1259, 711)
            && NativeEmbedSession.ShouldUseNativeSizeFallback(1264, 711, 1264, 706), "4px ok / 5px fallback");
        var wolfCenter = NativeEmbedSession.CenterNativeInHost(1264, 822, 960, 540);
        var fitCenter = NativeEmbedSession.CenterNativeInHost(1264, 711, 1264, 711);
        Check("内嵌尺寸：实际 960×540 在 H 容器 1264×822 内居中到 (152,141)；刚好铺满时 (0,0)",
            wolfCenter.x == 152 && wolfCenter.y == 141 && fitCenter.x == 0 && fitCenter.y == 0,
            $"({wolfCenter.x},{wolfCenter.y}) / ({fitCenter.x},{fitCenter.y})");
        var bigCenter = NativeEmbedSession.CenterNativeInHost(1264, 822, 1300, 900);
        var zeroCenter = NativeEmbedSession.CenterNativeInHost(0, 822, 960, 540);
        Check("内嵌尺寸：实际大于宿主允许负偏移居中裁切；宿主/实际无效回 (0,0)",
            bigCenter.x == -18 && bigCenter.y == -39 && zeroCenter.x == 0 && zeroCenter.y == 0
            && NativeEmbedSession.CenterNativeInHost(1264, 822, 0, 540) == (0, 0), $"({bigCenter.x},{bigCenter.y})");

        // ⑧ 极窄面板不会算出 0 宽高
        var tiny = EmbedDisplay.Fit(1920, 1080, 500, 100, false);
        Check("内嵌尺寸：极端比例下宽高不为 0", tiny.width > 0 && tiny.height > 0,
            $"{tiny.width}×{tiny.height}");

        // ⑨ 宿主关闭清理决策：加载中/已嵌入结束本次启动游戏；接管/手动脱离/嵌入失败保持不杀
        Check("关闭清理：已嵌入或加载中（未脱离/未失败/非接管）应结束本次启动的游戏",
            NativeHostWindow.ShouldEndGameOnHostClose(true, false, false, false)
            && NativeHostWindow.ShouldEndGameOnHostClose(false, false, false, false)
            , "ok");
        Check("关闭清理：接管的既存进程/用户脱离/嵌入失败不结束游戏",
            !NativeHostWindow.ShouldEndGameOnHostClose(true, true, false, false)
            && !NativeHostWindow.ShouldEndGameOnHostClose(true, false, true, false)
            && !NativeHostWindow.ShouldEndGameOnHostClose(false, false, true, false)
            && !NativeHostWindow.ShouldEndGameOnHostClose(false, false, false, true), "ok");
        // ⑩ 合成进程：不响应关闭的子进程经宽限后被 Kill(true) 结束；已正常退出（exit=7）的原样返回、退出码不变
        Process? stubborn = null, normal = null;
        try
        {
            stubborn = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -Command \"Start-Sleep -Seconds 60\"")
            { UseShellExecute = false, CreateNoWindow = true });
            if (stubborn is not null)
            {
                var killed = NativeEmbedSession.EndLaunchedProcess(stubborn, IntPtr.Zero, 200) && stubborn.HasExited;
                Check("关闭清理：不响应关闭的合成子进程在宽限后被结束进程树", killed,
                    $"pid={stubborn.Id} exited={stubborn.HasExited}");
            }
            else Check("关闭清理：不响应关闭的合成子进程在宽限后被结束进程树", false, "启动失败");
            normal = Process.Start(new ProcessStartInfo("cmd.exe", "/c exit 7") { UseShellExecute = false, CreateNoWindow = true });
            if (normal is not null) normal.WaitForExit(5000);
            var untouched = normal is not null && NativeEmbedSession.EndLaunchedProcess(normal, IntPtr.Zero, 100);
            Check("关闭清理：已正常退出的合成子进程不被改动（exit=7）",
                normal is not null && untouched && normal.HasExited && normal.ExitCode == 7,
                normal is null ? "启动失败" : $"exit={normal.ExitCode}");
            if (normal is not null)
            {
                var normalConfirmed = NativeEmbedSession.HasActuallyExited(normal, out var normalExitDetail);
                Check("关闭清理：已正常退出的合成子进程 HasActuallyExited 为 true（Win32核验）", normalConfirmed, normalExitDetail);
            }
            else Check("关闭清理：已正常退出的合成子进程 HasActuallyExited 为 true（Win32核验）", false, "启动失败");
        }
        catch (Exception ex) { Check("关闭清理：合成子进程自检", false, ex.Message); }
        finally { try { stubborn?.Dispose(); normal?.Dispose(); } catch { } }

        // ⑪ 800ms 延迟重扫竞态：延迟重扫只认 PPID==本 GTBox 的新进程；explorer 快速重启同路径 exe（父不是本进程）不误杀
        Check("关闭清理：延迟重扫只认本进程子进程（不误杀 explorer 快速重启的同路径 exe）",
            NativeEmbedSession.ShouldKillPendingLaunch(false, 0, 123, 500, 500, false, true)
            && !NativeEmbedSession.ShouldKillPendingLaunch(false, 0, 123, 999, 500, true, true)
            && NativeEmbedSession.ShouldKillPendingLaunch(false, 0, 123, 999, 500, true, false), "ok");
        Check("关闭清理：启动前既有/创建时间不可证明新建/不同路径的进程不清理（立即与延迟重扫一致）",
            !NativeEmbedSession.ShouldKillPendingLaunch(true, 111, 111, 500, 500, true, false)
            && !NativeEmbedSession.ShouldKillPendingLaunch(true, 111, 0, 500, 500, true, false)
            && !NativeEmbedSession.ShouldKillPendingLaunch(false, 0, 123, 999, 500, false, false)
            && !NativeEmbedSession.ShouldKillPendingLaunch(true, 111, 222, 999, 500, true, true), "ok");

        // ⑫ Win32 CREATE_SUSPENDED 挂起子进程（1 线程、CPU0，模拟卡创建态）：
        //   A) ForceTerminateProcess 创建时间不符必须拒绝，匹配时用 OpenProcess/GetProcessTimes/TerminateProcess 终止；
        //   B) KillOwnedProcessNow 包装（.NET Kill(true) 失败/超时后 fallback）同样能终止挂起子进程；
        //   C) EndLaunchedProcess（新版 HasActuallyExited/KillOwnedProcessNow 入口）能强制结束挂起子进程并确认退出。
        Process? suspendedA = null, suspendedB = null, suspendedC = null;
        PROCESS_INFORMATION piA = default, piB = default, piC = default;
        try
        {
            var cmdExe = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            suspendedA = StartSuspended(cmdExe, out piA);
            Check("关闭清理：CREATE_SUSPENDED 创建挂起合成子进程（1 线程未运行）",
                suspendedA is not null && piA.hThread != IntPtr.Zero && suspendedA.Threads.Count == 1 && suspendedA.HasExited == false,
                suspendedA is null ? "创建失败" : $"pid={suspendedA.Id} threads={suspendedA.Threads.Count}");
            if (suspendedA is not null)
            {
                var ftA = NativeEmbedSession.GetProcessStartFileTime(suspendedA.Id);
                var rejected = NativeEmbedSession.ForceTerminateProcess(suspendedA, ftA + 1, out var badDetail);
                Check("关闭清理：Win32 fallback 创建时间不符时拒绝终止挂起子进程（防 PID 复用）",
                    ftA != 0 && !rejected && !suspendedA.HasExited, badDetail);
                var forced = NativeEmbedSession.ForceTerminateProcess(suspendedA, ftA, out var forceDetail);
                Check("关闭清理：Win32 fallback 终止挂起子进程并等待退出（TerminateProcess）",
                    forced && (suspendedA.WaitForExit(2000) || suspendedA.HasExited), forceDetail);
            }
            suspendedB = StartSuspended(cmdExe, out piB);
            if (suspendedB is not null)
            {
                var stillRunning = !NativeEmbedSession.HasActuallyExited(suspendedB, out var suspendedDetail);
                Check("关闭清理：仍挂起运行的合成子进程 HasActuallyExited 为 false", stillRunning, suspendedDetail);
                var hostGateRejectsRunning = !NativeHostWindow.ConfirmHostGameExit(suspendedB, out var hostGateDetail);
                Check("关闭清理：宿主退出确认门拒绝仍挂起/未退出的进程（不自动关宿主）", hostGateRejectsRunning, hostGateDetail);
                var ftB = NativeEmbedSession.GetProcessStartFileTime(suspendedB.Id);
                var killed = NativeEmbedSession.KillOwnedProcessNow(suspendedB, ftB, out var killDetail);
                Check("关闭清理：KillOwnedProcessNow 终止挂起子进程（.NET Kill(true) 或 Win32 fallback）",
                    killed && (suspendedB.WaitForExit(2000) || suspendedB.HasExited), killDetail);
            }
            else Check("关闭清理：KillOwnedProcessNow 终止挂起子进程（.NET Kill(true) 或 Win32 fallback）", false, "CREATE_SUSPENDED 失败");
            suspendedC = StartSuspended(cmdExe, out piC);
            if (suspendedC is not null)
            {
                var endedByClose = NativeEmbedSession.EndLaunchedProcess(suspendedC, IntPtr.Zero, 50);
                var confirmedC = NativeEmbedSession.HasActuallyExited(suspendedC, out var closedDetail);
                Check("关闭清理：EndLaunchedProcess 强制结束挂起子进程并确认退出", endedByClose && confirmedC, closedDetail);
                var hostGateAcceptsExited = NativeHostWindow.ConfirmHostGameExit(suspendedC, out var hostGateExitDetail);
                Check("关闭清理：宿主退出确认门仅在进程真实退出后放行", hostGateAcceptsExited, hostGateExitDetail);
            }
            else Check("关闭清理：EndLaunchedProcess 强制结束挂起子进程并确认退出", false, "CREATE_SUSPENDED 失败");
        }
        catch (Exception ex) { Check("关闭清理：CREATE_SUSPENDED 合成自检", false, ex.Message); }
        finally
        {
            try { suspendedA?.Dispose(); } catch { }
            try { suspendedB?.Dispose(); } catch { }
            try { suspendedC?.Dispose(); } catch { }
            if (piA.hThread != IntPtr.Zero) CloseHandle(piA.hThread);
            if (piA.hProcess != IntPtr.Zero) { try { TerminateProcess(piA.hProcess, 1); } catch { } CloseHandle(piA.hProcess); }
            if (piB.hThread != IntPtr.Zero) CloseHandle(piB.hThread);
            if (piB.hProcess != IntPtr.Zero) { try { TerminateProcess(piB.hProcess, 1); } catch { } CloseHandle(piB.hProcess); }
            if (piC.hThread != IntPtr.Zero) CloseHandle(piC.hThread);
            if (piC.hProcess != IntPtr.Zero) { try { TerminateProcess(piC.hProcess, 1); } catch { } CloseHandle(piC.hProcess); }
        }

        // ⑬ Round31 取消后周期重扫的继续判定（startTask 未完成 / generation 未变 / 未到 120s deadline）
        Check("关闭清理：取消周期重扫仅在 startTask 未完成、generation 未变且未到 deadline 时继续",
            NativeEmbedSession.ShouldContinueCancelCleanup(false, 7, 7, 0, 120000)
            && NativeEmbedSession.ShouldContinueCancelCleanup(false, 7, 7, 119999, 120000)
            && !NativeEmbedSession.ShouldContinueCancelCleanup(true, 7, 7, 500, 120000)
            && !NativeEmbedSession.ShouldContinueCancelCleanup(false, 7, 8, 500, 120000), "ok");
        Check("关闭清理：取消周期重扫在到 deadline、非法 generation 或非法 elapsed 时停止",
            !NativeEmbedSession.ShouldContinueCancelCleanup(false, 7, 7, 120000, 120000)
            && !NativeEmbedSession.ShouldContinueCancelCleanup(false, 7, 7, 120001, 120000)
            && !NativeEmbedSession.ShouldContinueCancelCleanup(false, 0, 0, 500, 120000)
            && !NativeEmbedSession.ShouldContinueCancelCleanup(false, -1, -1, 500, 120000)
            && !NativeEmbedSession.ShouldContinueCancelCleanup(false, 7, 7, -1, 120000)
            && !NativeEmbedSession.ShouldContinueCancelCleanup(false, 7, 7, 0, 0), "ok");

        // ⑭ Round33：取消/超时共用的迟到清理终点 = startTask 完成 && lateSettled && !latePending（仅三条件全满足才 terminal）
        Check("关闭清理：取消/超时迟到清理终点仅当 startTask 完成且 lateSettled 且无 pending 时为 true",
            NativeEmbedSession.IsLaunchCleanupTerminal(true, true, false)
            && !NativeEmbedSession.IsLaunchCleanupTerminal(false, true, false)
            && !NativeEmbedSession.IsLaunchCleanupTerminal(true, false, false)
            && !NativeEmbedSession.IsLaunchCleanupTerminal(true, true, true)
            && !NativeEmbedSession.IsLaunchCleanupTerminal(false, false, true)
            && !NativeEmbedSession.IsLaunchCleanupTerminal(true, false, true), "ok");

        // ⑮ Round41：对齐游戏分辨率纯计算（固定边框 16×38 DIP / DPI 折算 / 工作区等比 clamp / 非法输入）
        var alignWolf = NativeHostWindow.ComputeResolutionAlignedWindow(960, 540, 1.0, false, true, 1920, 1040);
        Check("对齐游戏分辨率：WOLF 960×540@100% → 宿主窗口 976×578 DIP（面板 960×540）",
            Math.Abs(alignWolf.WindowWidthDip - 976) < 0.01 && Math.Abs(alignWolf.WindowHeightDip - 578) < 0.01
            && Math.Abs(alignWolf.HostWidthDip - 960) < 0.01 && Math.Abs(alignWolf.HostHeightDip - 540) < 0.01, $"{alignWolf}");
        var alignUtw = NativeHostWindow.ComputeResolutionAlignedWindow(1536, 864, 1.0, false, true, 2560, 1400);
        Check("对齐游戏分辨率：UTW 1536×864@100% → 宿主窗口 1552×902 DIP（面板 1536×864）",
            Math.Abs(alignUtw.WindowWidthDip - 1552) < 0.01 && Math.Abs(alignUtw.WindowHeightDip - 902) < 0.01
            && Math.Abs(alignUtw.HostWidthDip - 1536) < 0.01 && Math.Abs(alignUtw.HostHeightDip - 864) < 0.01, $"{alignUtw}");
        var alignUnaware = NativeHostWindow.ComputeResolutionAlignedWindow(960, 540, 1.25, true, true, 1920, 1040);
        var alignAware = NativeHostWindow.ComputeResolutionAlignedWindow(960, 540, 1.25, false, true, 1920, 1040);
        Check("对齐游戏分辨率：DPI1.25 fix+unaware → 面板960×540/窗976×578；aware → 面板768×432/窗784×470",
            Math.Abs(alignUnaware.HostWidthDip - 960) < 0.01 && Math.Abs(alignUnaware.HostHeightDip - 540) < 0.01
            && Math.Abs(alignUnaware.WindowWidthDip - 976) < 0.01 && Math.Abs(alignUnaware.WindowHeightDip - 578) < 0.01
            && Math.Abs(alignAware.HostWidthDip - 768) < 0.01 && Math.Abs(alignAware.HostHeightDip - 432) < 0.01
            && Math.Abs(alignAware.WindowWidthDip - 784) < 0.01 && Math.Abs(alignAware.WindowHeightDip - 470) < 0.01,
            $"unaware={alignUnaware} aware={alignAware}");
        var alignSmall = NativeHostWindow.ComputeResolutionAlignedWindow(960, 540, 1.0, false, true, 800, 450);
        Check("对齐游戏分辨率：工作区小于目标时等比 clamp 整窗放得下且保持游戏宽高比",
            alignSmall.WindowWidthDip > 0 && alignSmall.WindowHeightDip > 0
            && alignSmall.WindowWidthDip <= 800.01 && alignSmall.WindowHeightDip <= 450.01
            && Math.Abs(alignSmall.WindowWidthDip - alignSmall.HostWidthDip - 16) < 0.01
            && Math.Abs(alignSmall.WindowHeightDip - alignSmall.HostHeightDip - 38) < 0.01
            && Math.Abs(alignSmall.HostWidthDip / alignSmall.HostHeightDip - 960.0 / 540) < 0.01, $"{alignSmall}");
        Check("对齐游戏分辨率：非法输入（0/负/过大/dpi非法/NaN/Infinity）返回0且不崩溃",
            NativeHostWindow.ComputeResolutionAlignedWindow(0, 540, 1.0, false, true, 1920, 1040).WindowWidthDip == 0
            && NativeHostWindow.ComputeResolutionAlignedWindow(-10, 540, 1.0, false, true, 1920, 1040).WindowWidthDip == 0
            && NativeHostWindow.ComputeResolutionAlignedWindow(8000, 540, 1.0, false, true, 1920, 1040).WindowWidthDip == 0
            && NativeHostWindow.ComputeResolutionAlignedWindow(960, 540, 0, false, true, 1920, 1040).WindowWidthDip == 0
            && NativeHostWindow.ComputeResolutionAlignedWindow(960, 540, double.NaN, false, true, 1920, 1040).WindowWidthDip == 0
            && NativeHostWindow.ComputeResolutionAlignedWindow(960, 540, double.PositiveInfinity, false, true, 1920, 1040).WindowWidthDip == 0, "zero");

        // ⑯ Round42：每游戏分辨率对齐模式偏好（match/follow）默认、隔离、JSON 持久、清除、null/损坏安全
        try
        {
            var prefs = new GTBox.Core.AppSettings();
            var defaultOk = prefs.GetEmbedResolutionMode("game-a") == GTBox.Core.AppSettings.EmbedResolutionModeFollow
                && prefs.GetEmbedResolutionMode("game-b") == GTBox.Core.AppSettings.EmbedResolutionModeFollow
                && !prefs.IsEmbedResolutionMatch("game-a");
            prefs.SetEmbedResolutionMode("game-a", "match");
            Check("对齐偏好：默认 follow；A 设 match 不影响 B（仍 follow/absent）",
                defaultOk && prefs.IsEmbedResolutionMatch("game-a") && !prefs.IsEmbedResolutionMatch("game-b")
                && prefs.GetEmbedResolutionMode("game-a") == "match" && prefs.GetEmbedResolutionMode("game-b") == "follow",
                $"A={prefs.GetEmbedResolutionMode("game-a")} B={prefs.GetEmbedResolutionMode("game-b")}");
            var json = System.Text.Json.JsonSerializer.Serialize(prefs);
            var reread = System.Text.Json.JsonSerializer.Deserialize<GTBox.Core.AppSettings>(json)!;
            Check("对齐偏好：JSON 重读后 A=match、B=follow 保持",
                reread.IsEmbedResolutionMatch("game-a") && !reread.IsEmbedResolutionMatch("game-b"),
                $"A={reread.GetEmbedResolutionMode("game-a")} B={reread.GetEmbedResolutionMode("game-b")}");
            reread.SetEmbedResolutionMode("game-a", "follow");
            reread.EmbedResolutionModePerGame = null!;
            var nullSafe = reread.GetEmbedResolutionMode("game-a") == "follow";
            reread.SetEmbedResolutionMode("game-a", "match");
            reread.SetEmbedResolutionMode("game-b", "bogus-value");
            Check("对齐偏好：清除回 follow；null 字典读取安全并可重建；损坏值按 follow",
                nullSafe && reread.IsEmbedResolutionMatch("game-a")
                && !reread.IsEmbedResolutionMatch("game-b") && reread.GetEmbedResolutionMode("game-b") == "follow",
                $"A={reread.GetEmbedResolutionMode("game-a")} B={reread.GetEmbedResolutionMode("game-b")}");
            var st = GTBox.Core.SettingsStore.Load();
            var oldMap = st.EmbedResolutionModePerGame is null ? null : new Dictionary<string, string>(st.EmbedResolutionModePerGame);
            try
            {
                st.SetEmbedResolutionMode("__selftest_align_a__", "match");
                st.SetEmbedResolutionMode("__selftest_align_b__", "follow");
                GTBox.Core.SettingsStore.Save(st);
                var persisted = GTBox.Core.SettingsStore.Load();
                Check("对齐偏好：SettingsStore.Save→Load 持久 A=match、B=follow",
                    persisted.IsEmbedResolutionMatch("__selftest_align_a__") && !persisted.IsEmbedResolutionMatch("__selftest_align_b__"),
                    $"A={persisted.GetEmbedResolutionMode("__selftest_align_a__")} B={persisted.GetEmbedResolutionMode("__selftest_align_b__")}");
                persisted.SetEmbedResolutionMode("__selftest_align_a__", "follow");
                GTBox.Core.SettingsStore.Save(persisted);
                var cleared = GTBox.Core.SettingsStore.Load();
                Check("对齐偏好：清除后重读 A=follow 且键从字典移除",
                    cleared.GetEmbedResolutionMode("__selftest_align_a__") == "follow"
                    && !cleared.EmbedResolutionModePerGame.ContainsKey("__selftest_align_a__"),
                    $"A={cleared.GetEmbedResolutionMode("__selftest_align_a__")} keys={cleared.EmbedResolutionModePerGame.Count}");
            }
            finally
            {
                var restore = GTBox.Core.SettingsStore.Load();
                restore.EmbedResolutionModePerGame = oldMap ?? new Dictionary<string, string>();
                GTBox.Core.SettingsStore.Save(restore);
            }
        }
        catch (Exception ex) { Check("对齐偏好：自测不崩", false, ex.GetType().Name + ": " + ex.Message); }

        // ⑰ Round44：显式附加运行中游戏——能力矩阵、无候选不启动、AdoptedExisting关闭绝不杀原游戏
        try
        {
            Check("显式附加：仅 Native Embed 支持；WebFile/StaticHttp/CdPAttach/Unsupported 不支持",
                NativeEmbedSession.SupportsExplicitAttach(GTBox.Core.Runtime.RuntimeHostMode.Embed)
                && !NativeEmbedSession.SupportsExplicitAttach(GTBox.Core.Runtime.RuntimeHostMode.WebFile)
                && !NativeEmbedSession.SupportsExplicitAttach(GTBox.Core.Runtime.RuntimeHostMode.StaticHttp)
                && !NativeEmbedSession.SupportsExplicitAttach(GTBox.Core.Runtime.RuntimeHostMode.CdPAttach)
                && !NativeEmbedSession.SupportsExplicitAttach(GTBox.Core.Runtime.RuntimeHostMode.Unsupported), "Embed=true others=false");
            var dummyName = "findstr";
            var dummyExe = Path.Combine(Environment.SystemDirectory, "findstr.exe");
            if (!File.Exists(dummyExe)) { dummyName = "where"; dummyExe = Path.Combine(Environment.SystemDirectory, "where.exe"); }
            var dummyGame = new GTBox.Core.Models.GameEntry { Id = "__selftest_attach_none__", ExePath = dummyExe, EngineId = "generic", Title = "__selftest__" };
            var candidates = NativeEmbedSession.FindRunningCandidates(dummyGame);
            var before = Process.GetProcessesByName(dummyName).Length;
            string? attachError = null;
            try { _ = NativeEmbedSession.AttachExistingAsync(dummyGame, TimeSpan.FromMilliseconds(180)).GetAwaiter().GetResult(); }
            catch (Exception ex) { attachError = ex.GetType().Name + ": " + ex.Message; }
            var after = Process.GetProcessesByName(dummyName).Length;
            Check("显式附加：无运行候选时候选空、AttachExistingAsync 明确失败且绝不启动新进程",
                candidates.Count == 0 && attachError is not null && attachError.Contains("未检测到正在运行") && attachError.Contains("未启动新进程") && after == before,
                $"candidates={candidates.Count} error={attachError} procCount={before}->{after}");
            Check("显式附加：AdoptedExisting 宿主关闭永远只解除附加、不结束原游戏",
                !NativeHostWindow.ShouldEndGameOnHostClose(true, true, false, false)
                && !NativeHostWindow.ShouldEndGameOnHostClose(false, true, false, false)
                && NativeHostWindow.ShouldEndGameOnHostClose(true, false, false, false), "adopted never killed");
        }
        catch (Exception ex) { Check("显式附加：自测不崩", false, ex.GetType().Name + ": " + ex.Message); }

        // ⑱ Round45：嵌入自启加载窗纯策略（延迟显示/启动中标题/阶段进度/就绪与超时）
        try
        {
            Check("启动加载：normal Embed启用defer；autoTest/adoptOnly与非Embed不启用",
                StartupLoadingPolicy.ShouldDeferReveal(RuntimeHostMode.Embed, false, false)
                && !StartupLoadingPolicy.ShouldDeferReveal(RuntimeHostMode.Embed, true, false)
                && !StartupLoadingPolicy.ShouldDeferReveal(RuntimeHostMode.Embed, false, true)
                && !StartupLoadingPolicy.ShouldDeferReveal(RuntimeHostMode.WebFile, false, false)
                && !StartupLoadingPolicy.ShouldDeferReveal(RuntimeHostMode.StaticHttp, false, false)
                && !StartupLoadingPolicy.ShouldDeferReveal(RuntimeHostMode.CdPAttach, false, false)
                && !StartupLoadingPolicy.ShouldDeferReveal(RuntimeHostMode.Unsupported, false, false), "Embed only normal");
            var pPrep = StartupLoadingPolicy.ProgressPercent(StartupRevealStage.Preparing);
            var pLaunch = StartupLoadingPolicy.ProgressPercent(StartupRevealStage.Launching);
            var pEmbed = StartupLoadingPolicy.ProgressPercent(StartupRevealStage.Embedding);
            var pWait = StartupLoadingPolicy.ProgressPercent(StartupRevealStage.WaitingReady);
            var pReveal = StartupLoadingPolicy.ProgressPercent(StartupRevealStage.Revealing);
            Check("启动加载：阶段进度单调递增且限幅0..100",
                pPrep < pLaunch && pLaunch < pEmbed && pEmbed < pWait && pWait < pReveal
                && pReveal == 100 && StartupLoadingPolicy.ClampProgress(-5) == 0 && StartupLoadingPolicy.ClampProgress(150) == 100
                && StartupLoadingPolicy.ClampProgress(65) == 65, $"{pPrep},{pLaunch},{pEmbed},{pWait},{pReveal}");
            Check("启动加载：启动中标题识别（Starting up/initializing/Loading/初始化/启动中）且正常标题不误判",
                StartupLoadingPolicy.IsTransientStartupTitle("Starting up, initializing system")
                && StartupLoadingPolicy.IsTransientStartupTitle("Loading...")
                && StartupLoadingPolicy.IsTransientStartupTitle("正在初始化…")
                && StartupLoadingPolicy.IsTransientStartupTitle("游戏启动中")
                && !StartupLoadingPolicy.IsTransientStartupTitle("変態兎頭巾          F4:Change Display / F8:Change Info")
                && !StartupLoadingPolicy.IsTransientStartupTitle("UTW_Gothic  ")
                && !StartupLoadingPolicy.IsTransientStartupTitle("我的世界：正常标题"), "title heuristic");
            Check("启动加载：就绪判定=响应+有效窗口+标题正常+稳定达标；启动标题到超时按当前显示(TimedOut)不抛；退出/窗口失效=Gone需失败",
                StartupLoadingPolicy.EvaluateStartupReadiness(true, true, true, "変態兎頭巾 F4:Change Display", 800, 2000, 800, 12000) == StartupReadinessDecision.Ready
                && StartupLoadingPolicy.EvaluateStartupReadiness(true, true, true, "Starting up, initializing system", 5000, 5000, 800, 12000) == StartupReadinessDecision.Waiting
                && StartupLoadingPolicy.EvaluateStartupReadiness(true, true, true, "Starting up, initializing system", 5000, 12000, 800, 12000) == StartupReadinessDecision.TimedOut
                && StartupLoadingPolicy.EvaluateStartupReadiness(true, true, true, "UTW_Gothic  ", 400, 1000, 800, 12000) == StartupReadinessDecision.Waiting
                && StartupLoadingPolicy.EvaluateStartupReadiness(false, true, true, "UTW_Gothic  ", 0, 1000, 800, 12000) == StartupReadinessDecision.Gone
                && StartupLoadingPolicy.EvaluateStartupReadiness(true, false, true, "UTW_Gothic  ", 0, 1000, 800, 12000) == StartupReadinessDecision.Gone, "readiness transitions");
            Check("启动加载：进程活着时窗口短暂失效/隐藏有恢复宽限；进程退出或超过宽限才失败",
                !StartupLoadingPolicy.ShouldAbandonMissingStartupWindow(true, 1000, 12000)
                && !StartupLoadingPolicy.ShouldAbandonMissingStartupWindow(true, 11999, 12000)
                && StartupLoadingPolicy.ShouldAbandonMissingStartupWindow(true, 12000, 12000)
                && StartupLoadingPolicy.ShouldAbandonMissingStartupWindow(false, 0, 12000),
                "startup window-loss grace");
        }
        catch (Exception ex) { Check("启动加载：自测不崩", false, ex.GetType().Name + ": " + ex.Message); }

        // ⑲ Round48b：显式附加 adoptOnly 的 RGSS 能力诚实文案（不改注入行为/普通自启原样）
        try
        {
            var adoptHint = RgssAdoptHonesty.CheatHint(true, false, true);
            var adoptOverlay = RgssAdoptHonesty.OverlayCheatTextVxAce(false, false, true, true);
            var adoptCap = RgssAdoptHonesty.OverlayCapabilities(true, true, false, false, true, true, true);
            Check("RGSS显式附加诚实：未装作弊脚本+GTBOX_RGSS_INJECT=1 不承诺运行时等待/约30秒/F8，明确不启用需注入运行或装脚本",
                adoptHint.Contains("显式附加模式仅接管窗口") && adoptHint.Contains("不启用 RGSS 运行时注入") && adoptHint.Contains("注入运行")
                && !adoptHint.Contains("正在等待") && !adoptHint.Contains("等待注入就绪") && !adoptHint.Contains("约需30秒") && !adoptHint.Contains("约30秒")
                && adoptOverlay is not null && adoptOverlay.Contains("显式附加模式") && adoptOverlay.Contains("不启用 RGSS 运行时注入")
                && !adoptOverlay.Contains("正在等待") && !adoptOverlay.Contains("等待注入就绪") && !adoptOverlay.Contains("约需30秒") && !adoptOverlay.Contains("约30秒")
                && adoptCap.Cheat.Contains("显式附加") && adoptCap.Cheat.Contains("不启用") && !adoptCap.Cheat.Contains("等待")
                && adoptCap.Map.Contains("显式附加") && adoptCap.Map.Contains("不启用") && !adoptCap.Map.Contains("等待"), $"{adoptCap}");
            var installedHint = RgssAdoptHonesty.CheatHint(true, true, true);
            var installedOverlay = RgssAdoptHonesty.OverlayCheatTextVxAce(true, false, true, true);
            var installedCap = RgssAdoptHonesty.OverlayCapabilities(true, true, true, false, true, true, true);
            Check("RGSS显式附加诚实：已装作弊脚本仍照常显示已安装/F8/补丁脚本（不误伤）",
                installedHint.Contains("已安装 RGSS 作弊脚本") && installedHint.Contains("F8")
                && installedOverlay is null
                && installedCap.Cheat == "补丁脚本（F8）" && installedCap.Map == "✓ RGSS（补丁脚本）", $"{installedCap}");
            var normalHint = RgssAdoptHonesty.CheatHint(true, false, false);
            var normalOverlay = RgssAdoptHonesty.OverlayCheatTextVxAce(false, false, true, false);
            var normalCap = RgssAdoptHonesty.OverlayCapabilities(true, true, false, false, true, false, true);
            Check("RGSS普通自启：opt-in未装时完全保留等待注入/约需30秒/等待注入就绪原文案",
                normalHint.Contains("运行时注入默认关闭") && normalHint.Contains("GTBOX_RGSS_INJECT=1")
                && normalOverlay is not null && normalOverlay.Contains("已通过 GTBOX_RGSS_INJECT=1 启用运行时注入，正在等待游戏启动稳定（约需30秒）")
                && normalCap.Cheat == "运行时注入（等待游戏就绪）" && normalCap.Map == "等待注入就绪", $"{normalCap}");
            var noOptOverlay = RgssAdoptHonesty.OverlayCheatTextVxAce(false, false, false, false);
            var noOptCap = RgssAdoptHonesty.OverlayCapabilities(true, true, false, false, false, false, true);
            var injectedOverlay = RgssAdoptHonesty.OverlayCheatTextVxAce(false, true, true, false);
            var injectedCap = RgssAdoptHonesty.OverlayCapabilities(true, true, false, true, true, false, true);
            Check("RGSS普通自启：无opt-in保留默认关闭文案；已注入保留已启用/F8原文案",
                noOptOverlay.Contains("运行时注入默认关闭") && noOptCap.Cheat == "脚本（需安装）" && noOptCap.Map == "需安装脚本"
                && injectedOverlay is not null && injectedOverlay.Contains("已启用运行时注入") && injectedCap.Cheat.Contains("运行时注入 ✓")
                && injectedCap.Map.Contains("✓ RGSS 运行时注入"), $"{noOptCap} / {injectedCap}");
        }
        catch (Exception ex) { Check("RGSS显式附加诚实：自测不崩", false, ex.GetType().Name + ": " + ex.Message); }

        // ⑳ Round49：显式附加确认框统一提醒（仍处启动/Loading/黑屏先等标题/主菜单再附加；原全部文案保留）
        try
        {
            var sampleNote = "该引擎的运行时译文通常依赖启动前准备/写回；单纯附加不会注入译文。";
            var sample = AttachConfirmCopy.Build("1. PID 1234 · テストゲーム · 启动于 06:00:00", sampleNote);
            Check("显式附加确认框：含启动/Loading/黑屏先等标题或主菜单再附加提示，且原候选PID/标题/启动时间/仅接管/不重写/运行时说明/不保证译文/取消不杀/继续附加全保留",
                sample.Contains(AttachConfirmCopy.StartupWaitHint)
                && sample.Contains("标题或主菜单后再附加") && sample.Contains("启动/Loading/黑屏阶段")
                && sample.Contains("检测到正在运行的游戏（将附加第一个候选，其余保持运行）")
                && sample.Contains("1. PID 1234 · テストゲーム · 启动于 06:00:00")
                && sample.Contains("只会接管现有窗口和悬浮工具栏，不会重写游戏文件")
                && sample.Contains(sampleNote)
                && sample.Contains("单纯附加不保证注入译文")
                && sample.Contains("取消或关闭只解除附加，不结束你已经打开的游戏")
                && sample.Contains("继续附加…？"), sample.Replace("\n", " | "));
        }
        catch (Exception ex) { Check("显式附加确认框：自测不崩", false, ex.GetType().Name + ": " + ex.Message); }

        // ㉑ Round50：动态分辨率重新对齐（识别游戏自改窗口 vs host缩放不误判；目标客户区刷新/无效不更新）
        try
        {
            Check("动态分辨率判定：planned1264×711 vs current960×540差>4判游戏自改；±1/±4、固定960×540、无效planned/current不误判",
                NativeEmbedSession.ShouldTreatAsGameSelfResize(1264, 711, 960, 540)
                && NativeEmbedSession.ShouldTreatAsGameSelfResize(1264, 711, 800, 600)
                && NativeEmbedSession.ShouldTreatAsGameSelfResize(960, 540, 1280, 720)
                && !NativeEmbedSession.ShouldTreatAsGameSelfResize(1264, 711, 1265, 712)
                && !NativeEmbedSession.ShouldTreatAsGameSelfResize(1264, 711, 1260, 707)
                && !NativeEmbedSession.ShouldTreatAsGameSelfResize(960, 540, 960, 540)
                && !NativeEmbedSession.ShouldTreatAsGameSelfResize(0, 540, 960, 540)
                && !NativeEmbedSession.ShouldTreatAsGameSelfResize(960, 540, 0, 540), "1264x711 planned");
            var dynamic720 = NativeEmbedSession.ResolveGameResolutionTarget(960, 540, 1264, 711, 1280, 720, 1280, 720);
            var dynamic576 = NativeEmbedSession.ResolveGameResolutionTarget(960, 540, 960, 540, 1024, 576, 1024, 576);
            var tooSmall = NativeEmbedSession.ResolveGameResolutionTarget(960, 540, 1264, 711, 1280, 720, 32, 32);
            var tooLarge = NativeEmbedSession.ResolveGameResolutionTarget(960, 540, 1264, 711, 8000, 5000, 8000, 5000);
            Check("动态分辨率目标：游戏自改时目标客户区=当前真实客户区（1280×720/1024×576）；无效/过小/过大不更新保持旧Initial",
                dynamic720 == (1280, 720) && dynamic576 == (1024, 576)
                && tooSmall == (960, 540) && tooLarge == (960, 540)
                && NativeEmbedSession.IsValidGameClientSize(64, 64) && !NativeEmbedSession.IsValidGameClientSize(63, 64)
                && !NativeEmbedSession.IsValidGameClientSize(7681, 100) && !NativeEmbedSession.IsValidGameClientSize(100, 4321),
                $"720={dynamic720},576={dynamic576},small={tooSmall},large={tooLarge}");
            var hostSized = NativeEmbedSession.ResolveGameResolutionTarget(960, 540, 1264, 711, 1264, 711, 1250, 690);
            var fixedSame = NativeEmbedSession.ResolveGameResolutionTarget(960, 540, 960, 540, 960, 540, 960, 540);
            Check("动态分辨率不误判：host缩放后外框≈planned（即使客户区因边框略小）保持旧Initial；固定/普通窗口外框相同保持旧Initial",
                hostSized == (960, 540) && fixedSame == (960, 540)
                && NativeEmbedSession.ResolveGameResolutionTarget(960, 540, 960, 540, 960, 540, 960, 540) == (960, 540),
                $"hostSized={hostSized},fixed={fixedSame}");
            var aspect43 = NativeEmbedSession.ResolveGameAspectAfterSelfResize(16.0 / 9, 1264, 711, 1024, 768, 1024, 768);
            var aspectSame = NativeEmbedSession.ResolveGameAspectAfterSelfResize(16.0 / 9, 1264, 711, 1024, 576, 1024, 576);
            var aspectInvalid = NativeEmbedSession.ResolveGameAspectAfterSelfResize(16.0 / 9, 1264, 711, 1024, 768, 32, 32);
            var aspectHostSized = NativeEmbedSession.ResolveGameAspectAfterSelfResize(16.0 / 9, 1024, 576, 1024, 576, 1000, 550);
            Check("动态分辨率宽高比：自改16:9→4:3(1024×768)GameAspect更新为4/3=1.333；同16:9(1024×576)保持；host-sized/无效不更新",
                Math.Abs(aspect43 - 4.0 / 3) < 1e-9 && Math.Abs(aspectSame - 16.0 / 9) < 1e-9
                && Math.Abs(aspectInvalid - 16.0 / 9) < 1e-9 && Math.Abs(aspectHostSized - 16.0 / 9) < 1e-9,
                $"43={aspect43:0.000},same={aspectSame:0.000},invalid={aspectInvalid:0.000},host={aspectHostSized:0.000}");
        }
        catch (Exception ex) { Check("动态分辨率：自测不崩", false, ex.GetType().Name + ": " + ex.Message); }

        // Round91：Twine/WebView 大词典注入进行中动作文案（不再“尚未就绪”）；Pending/Installed/无译文原文案不变
        try
        {
            var injecting = TwineInjectStatusCopy.TranslateAction(hasDict: true, installed: false, injecting: true, translateOn: false);
            var pending = TwineInjectStatusCopy.TranslateAction(true, false, false, false);
            var installedOn = TwineInjectStatusCopy.TranslateAction(true, true, false, true);
            var installedOff = TwineInjectStatusCopy.TranslateAction(true, true, true, false);
            var noDict = TwineInjectStatusCopy.TranslateAction(false, false, true, false);
            Check("注入中文案：dict>0且Injecting→运行时翻译：正在注入…（大词典可能要十余秒）+正在下发词典并注入页面请稍候；Pending→尚未就绪；Installed开/关原文；dict0无译文原文",
                injecting.Label.Contains("正在注入") && injecting.Label.Contains("大词典") && !injecting.Label.Contains("尚未就绪")
                && injecting.DisabledReason.Contains("正在下发词典并注入页面") && injecting.DisabledReason.Contains("大词典")
                && pending.Label == "运行时翻译：尚未就绪" && pending.DisabledReason == "尚未成功注入或正在注入：先重新注入/重新加载页面"
                && installedOn.Label == "运行时翻译：开（点击关闭）" && installedOff.Label == "运行时翻译：关（点击开启）"
                && installedOn.DisabledReason == "尚未成功注入或正在注入：先重新注入/重新加载页面"
                && noDict.Label == "运行时翻译：无可用译文" && noDict.DisabledReason == "还没有可用译文：先提取并翻译/导入",
                $"injecting={injecting.Label}|{injecting.DisabledReason}");
        }
        catch (Exception ex) { Check("注入中文案：自测不崩", false, ex.GetType().Name + ": " + ex.Message); }

        // Round102：译文交换弹窗导出顺序（资产包/汉化补丁优先），导入自动识别/手动回退仍保持原顺序
        try
        {
            var exportKeys = TranslationTransferDialog.ExportFormatKeysForTest;
            var importKeys = TranslationTransferDialog.ImportFormatKeysForTest;
            var exportIds = TranslationTransferDialog.ExportFormatIdsForTest;
        Check("译文交换导出顺序：完整工程 .gtbproj 置顶，其后 assetpack、gamepatch、csv、jsonl、split、json；导入顺序保持原样",
            exportKeys.Count == 7 && exportKeys.SequenceEqual(new[] { "gtbproj", "assetpack", "gamepatch", "csv", "jsonl", "split", "json" })
            && importKeys.SequenceEqual(new[] { "gtbproj", "csv", "jsonl", "split", "json", "assetpack", "gamepatch" })
            && exportIds.SequenceEqual(new[] { "ExportFormatGtbProj", "ExportFormatAssetPack", "ExportFormatGamePatch", "ExportFormatCsv", "ExportFormatJsonl", "ExportFormatSplit", "ExportFormatJson" }),
                "export=" + string.Join(",", exportKeys) + " import=" + string.Join(",", importKeys));
        }
        catch (Exception ex) { Check("译文交换导出顺序：自测不崩", false, ex.GetType().Name + ": " + ex.Message); }

        // Round103：导出/选择输出目录默认定位到当前选中游戏 RootDir（存在才用；不存在/空/无选中回退系统默认 null）
        try
        {
            var exportDir = Path.Combine(Path.GetTempPath(), "gtbox-r103-exportdir-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(exportDir);
            try
            {
                var existing = new GTBox.Core.Models.GameEntry { Id = "r103a", Title = "r103a", EngineId = "generic", RootDir = exportDir, ExePath = Path.Combine(exportDir, "game.exe") };
                var missing = new GTBox.Core.Models.GameEntry { Id = "r103b", Title = "r103b", EngineId = "generic", RootDir = Path.Combine(exportDir, "missing"), ExePath = Path.Combine(exportDir, "missing", "game.exe") };
                var emptyRoot = new GTBox.Core.Models.GameEntry { Id = "r103c", Title = "r103c", EngineId = "generic", RootDir = "", ExePath = "" };
                Check("导出默认目录helper：SelectedGame.RootDir存在→返回该目录；目录不存在/空RootDir/无选中→null（回退系统默认，不崩）",
                    MainViewModel.ResolveExportDefaultDirectory(existing) == exportDir
                    && MainViewModel.ResolveExportDefaultDirectory(missing) is null
                    && MainViewModel.ResolveExportDefaultDirectory(emptyRoot) is null
                    && MainViewModel.ResolveExportDefaultDirectory(null) is null
                    && MainViewModel.BuildPortableRestoreDefaultName("Going Flat") == "Going Flat-GTBox还原包.zip"
                    && !Path.IsPathRooted(MainViewModel.BuildPortableRestoreDefaultName("Going Flat")),
                    "existing=" + MainViewModel.ResolveExportDefaultDirectory(existing));
            }
            finally { try { Directory.Delete(exportDir, true); } catch { } }
        }
        catch (Exception ex) { Check("导出默认目录helper：自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
    }

    private static Process? StartSuspended(string exePath, out PROCESS_INFORMATION pi)
    {
        pi = default;
        var si = new STARTUPINFOW { cb = Marshal.SizeOf<STARTUPINFOW>() };
        var cmd = new System.Text.StringBuilder("\"" + exePath + "\" /c exit 0");
        if (!CreateProcessW(null, cmd, IntPtr.Zero, IntPtr.Zero, false, TEST_CREATE_SUSPENDED, IntPtr.Zero, null, ref si, out pi))
        {
            pi = default;
            return null;
        }
        return Process.GetProcessById(pi.dwProcessId);
    }

    private const uint TEST_CREATE_SUSPENDED = 0x00000004;
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFOW
    {
        public int cb;
        public IntPtr lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessW(string? lpApplicationName, System.Text.StringBuilder lpCommandLine, IntPtr lpProcessAttributes, IntPtr lpThreadAttributes,
        bool bInheritHandles, uint dwCreationFlags, IntPtr lpEnvironment, string? lpCurrentDirectory, ref STARTUPINFOW lpStartupInfo, out PROCESS_INFORMATION lpProcessInformation);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CloseHandle(IntPtr hObject);
}
