using System.Diagnostics;
using System.IO;
using GTBox.Core.Injection;

namespace GTBox.App;

/// <summary>
/// G1 自有 Job Object 所有权/杀树自测：仅启动短命自有 cmd 子进程并指派到本测试 Job；
/// 不把当前进程放入 Job、不按名杀进程、不依赖网络；总耗时通常小于 2 秒。
/// </summary>
public static partial class SelfTest
{
    private static void TestG1OwnedJob()
    {
        if (!OperatingSystem.IsWindows())
        {
            Check("G1 Job：非Windows跳过（OwnedJob仅Windows）", true, "skip");
            return;
        }
        ProcessStartInfo SleepPsi() => new()
        {
            FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
            Arguments = "/d /c ping -n 20 127.0.0.1 > nul",
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        try
        {
            // 1) 启动自有子进程并绑定 Job，身份可捕获且 IsProcessInJob 为真。
            var started = OwnedChildProcess.TryStart(SleepPsi(), out var child, out var err);
            Check("G1 Job：自有子进程启动+绑定OwnedJob+OwnedProcessIdentity捕获", started && child is not null && !child.Job.IsDisposed && child.StillOwned(out _), err);
            if (child is null) return;
            var pid = child.Id;
            var inJob = child.Job.IsProcessInJob(child.Process);
            Check("G1 Job：IsProcessInJob确认自有子进程在本Job内", inJob, $"pid={pid}");
            var self = Process.GetCurrentProcess();
            OwnedProcessIdentity.TryCapture(self, out var selfId);
            Check("G1 Job：子进程身份与当前进程身份不匹配（不把其他进程误当自有）",
                child.Identity.Matches(Process.GetCurrentProcess()) == false && selfId is not null && !child.Identity.Matches(selfId), $"childPid={pid}");
            var otherInJob = child.Job.IsProcessInJob(Process.GetCurrentProcess());
            Check("G1 Job：当前测试进程不在自有子进程Job内", otherInJob == false, $"currentInJob={otherInJob}");

            // 2) TerminateJobObject只终止本Job内自有树；自行进程不受影响。
            child.TerminateJob(7);
            var exited = child.Process.WaitForExit(2500);
            var gone = false;
            try { gone = !child.Process.HasExited || exited; } catch { gone = true; }
            Check("G1 Job：TerminateJob终止自有子进程树后退出", exited && gone && !child.StillOwned(out _), $"exited={exited}");
            var currentAlive = !self.HasExited;
            Check("G1 Job：终止自有Job不影响当前GTBox/测试进程", currentAlive, $"currentAlive={currentAlive}");
            var doubleDisposeOk = true;
            try { child.Dispose(); child.Dispose(); } catch { doubleDisposeOk = false; }
            Check("G1 Job：OwnedChildProcess Dispose幂等不抛", doubleDisposeOk, $"pid={pid}");

            // 3) Dispose关闭Job句柄，KILL_ON_JOB_CLOSE清理尚未退出的自有子进程。
            var started2 = OwnedChildProcess.TryStart(SleepPsi(), out var child2, out var err2);
            if (!started2 || child2 is null) { Check("G1 Job：第二个自有子进程启动", false, err2); return; }
            var pid2 = child2.Id;
            var aliveBefore = false;
            try { aliveBefore = !child2.Process.HasExited; } catch { }
            child2.Dispose();
            var gone2 = false;
            try { var p = Process.GetProcessById(pid2); gone2 = p.HasExited || p.WaitForExit(2500); } catch { gone2 = true; }
            Check("G1 Job：关闭Job句柄(KILL_ON_JOB_CLOSE)自动清理自有子进程树", aliveBefore && gone2, $"pid={pid2} before={aliveBefore} gone={gone2}");

            // 4) 重复Dispose/释放后Assign明确失败；无效子进程启动失败不抛。
            var job = OwnedJob.Create();
            job.Dispose(); job.Dispose();
            var assignAfterDispose = false;
            try { job.Assign(self); } catch (ObjectDisposedException) { assignAfterDispose = true; } catch { }
            Check("G1 Job：Dispose幂等且释放后Assign拒绝", assignAfterDispose, $"afterDispose={assignAfterDispose}");
            var badStartFail = !OwnedChildProcess.TryStart(new ProcessStartInfo
            {
                FileName = Path.Combine(Path.GetTempPath(), "gtbox-no-such-program-" + Guid.NewGuid().ToString("N") + ".exe"),
                UseShellExecute = false, CreateNoWindow = true,
            }, out _, out var badErr) && !string.IsNullOrWhiteSpace(badErr);
            Check("G1 Job：无效可执行启动失败返回false+原因不抛", badStartFail, badErr.Length > 120 ? badErr[..120] : badErr);

            // 5) G1：CREATE_SUSPENDED 挂起创建→绑定Job/身份→ResumeThread；消除 Start→Assign 竞态。
            var suspStarted = OwnedChildProcess.TryStartSuspended(SleepPsi(), out var susp, out var suspErr);
            System.Threading.Thread.Sleep(250);
            var suspAlive = false;
            try { suspAlive = susp is not null && !susp.Process.HasExited; } catch { }
            var suspInJob = susp is not null && susp.Job.IsProcessInJob(susp.Process);
            Check("G1 Job：CREATE_SUSPENDED挂起创建→绑定OwnedJob→身份捕获→Resume后进程在Job内运行",
                suspStarted && susp is not null && suspInJob && susp.StillOwned(out _) && suspAlive, suspErr);
            if (susp is not null)
            {
                var suspPid = susp.Id;
                susp.TerminateJob(9);
                var suspExited = susp.Process.WaitForExit(2500);
                Check("G1 Job：挂起创建的Owned子进程由TerminateJob终止", suspExited, $"pid={suspPid}");
                var dbl = true;
                try { susp.Dispose(); susp.Dispose(); } catch { dbl = false; }
                Check("G1 Job：挂起创建OwnedChildProcess Dispose幂等", dbl, $"pid={suspPid}");
            }
            // 5b) 修复回归：TryStartSuspended 必须尊重 CreateNoWindow（不能弹出可见 CMD 控制台窗口）。
            var winStarted = OwnedChildProcess.TryStartSuspended(SleepPsi(), out var winChild, out var winErr);
            if (winStarted && winChild is not null)
            {
                var winPid = winChild.Id;
                System.Threading.Thread.Sleep(250);
                var noVisibleWindow = false;
                var hwndText = "?";
                try
                {
                    winChild.Process.Refresh();
                    hwndText = "0x" + winChild.Process.MainWindowHandle.ToInt64().ToString("X");
                    noVisibleWindow = winChild.Process.MainWindowHandle == IntPtr.Zero;
                }
                catch { }
                Check("G1 Job：挂起创建尊重 CreateNoWindow（cmd 子进程无可见主窗口）", noVisibleWindow, $"pid={winPid} hwnd={hwndText}");
                try { winChild.TerminateJob(10); winChild.Process.WaitForExit(1500); } catch { }
                try { winChild.Dispose(); } catch { }
            }
            else Check("G1 Job：CreateNoWindow 子进程启动", false, winErr);
            var shellRejected = !OwnedChildProcess.TryStartSuspended(new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                Arguments = "/d /c exit 0",
                UseShellExecute = true,
                CreateNoWindow = true,
            }, out _, out var shellErr) && !string.IsNullOrWhiteSpace(shellErr);
            var badSusp = !OwnedChildProcess.TryStartSuspended(new ProcessStartInfo
            {
                FileName = Path.Combine(Path.GetTempPath(), "gtbox-no-such-program-" + Guid.NewGuid().ToString("N") + ".exe"),
                UseShellExecute = false,
                CreateNoWindow = true,
            }, out _, out var badSuspErr) && !string.IsNullOrWhiteSpace(badSuspErr);
            Check("G1 Job：挂起创建拒绝UseShellExecute=true/无效exe并返回原因", shellRejected && badSusp,
                (shellRejected ? "shell=false" : "shell=true accepted") + ";" + (badSusp ? "bad=false" : "bad=true"));

            // 6) G1/G4 脱离语义基础：清除 KILL_ON_JOB_CLOSE 后关闭 Job 句柄，不得杀死仍应独立运行的子进程。
            var started3 = OwnedChildProcess.TryStartSuspended(SleepPsi(), out var child3, out var err3);
            if (started3 && child3 is not null)
            {
                var pid3 = child3.Id;
                var proc3 = Process.GetProcessById(pid3);
                var cleared = false;
                var clearErr = "";
                try { cleared = child3.Job.SetKillOnClose(false); } catch (Exception ex) { clearErr = ex.Message; }
                child3.Dispose();
                System.Threading.Thread.Sleep(300);
                var aliveAfterClose = false;
                try { var p3 = Process.GetProcessById(pid3); aliveAfterClose = !p3.HasExited; } catch { }
                try { if (aliveAfterClose) proc3.Kill(true); } catch { }
                Check("G1 Job：清除KILL_ON_JOB_CLOSE后释放Job句柄不杀自有子进程（脱离语义基础）",
                    cleared && aliveAfterClose, $"{clearErr} pid={pid3}");
                try { proc3.WaitForExit(1000); proc3.Dispose(); } catch { }
            }
            else Check("G1 Job：脱离语义测试子进程启动", false, err3);

            // 7) DetachAndRelease：清除 KILL_ON_JOB_CLOSE 并释放句柄，不等待/不杀，进程继续独立运行。
            var started4 = OwnedChildProcess.TryStartSuspended(SleepPsi(), out var child4, out var err4);
            if (started4 && child4 is not null)
            {
                var pid4 = child4.Id;
                var proc4 = Process.GetProcessById(pid4);
                var detached = false;
                var detachErr = "";
                try { detached = child4.DetachAndRelease(out detachErr); } catch (Exception ex) { detachErr = ex.Message; }
                System.Threading.Thread.Sleep(300);
                var aliveAfterDetach = false;
                try { var p4 = Process.GetProcessById(pid4); aliveAfterDetach = !p4.HasExited; } catch { }
                try { if (aliveAfterDetach) proc4.Kill(true); } catch { }
                Check("G1 Job：DetachAndRelease清除KILL_ON_JOB_CLOSE并释放句柄后自有进程继续独立运行",
                    detached && aliveAfterDetach, $"{detachErr} pid={pid4}");
                try { proc4.WaitForExit(1000); proc4.Dispose(); } catch { }
            }
            else Check("G1 Job：DetachAndRelease测试子进程启动", false, err4);
        }
        catch (Exception ex)
        {
            Check("G1 自有Job自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
