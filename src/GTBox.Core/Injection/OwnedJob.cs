using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace GTBox.Core.Injection;

/// <summary>
/// G1 自有 Windows Job Object 所有权：只对本类创建的 Job 内自有进程生效。
/// KILL_ON_JOB_CLOSE 保证 GTBox 退出/异常释放句柄时本 Job 内进程树被 OS 清理，不按进程名/PID 清外部进程。
/// 仅合成测试用；未处理反作弊/签名/EDR 适配，不能替代正式沙箱/权限审计。
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class OwnedJob : IDisposable
{
    private const int JobObjectExtendedLimitInformation = 9;
    private const uint JobObjectLimitKillOnJobClose = 0x00002000;
    private readonly SafeJobHandle _handle;
    private int _disposed;

    public bool IsDisposed => Volatile.Read(ref _disposed) != 0 || _handle.IsClosed || _handle.IsInvalid;

    private OwnedJob(SafeJobHandle handle) { _handle = handle; }

    public static OwnedJob Create()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("OwnedJob 仅支持 Windows。");
        var h = CreateJobObjectW(IntPtr.Zero, null);
        if (h == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateJobObjectW 失败。");
        var job = new OwnedJob(new SafeJobHandle(h, ownsHandle: true));
        try
        {
            var info = new JobObjectExtendedLimitInformationNative();
            info.BasicLimitInformation.LimitFlags = JobObjectLimitKillOnJobClose;
            if (!SetInformationJobObject(job._handle, JobObjectExtendedLimitInformation, ref info, (uint)Marshal.SizeOf<JobObjectExtendedLimitInformationNative>()))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "SetInformationJobObject(KILL_ON_JOB_CLOSE) 失败。");
            return job;
        }
        catch { job.Dispose(); throw; }
    }

    /// <summary>把自有进程加入本 Job；失败抛 Win32Exception，由调用方只清理自有 Process 句柄。</summary>
    public void Assign(Process process)
    {
        ArgumentNullException.ThrowIfNull(process);
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        if (!AssignProcessToJobObject(_handle, process.Handle))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "AssignProcessToJobObject 失败。");
    }

    public bool IsProcessInJob(Process process)
    {
        ArgumentNullException.ThrowIfNull(process);
        if (IsDisposed) return false;
        if (!IsProcessInJobNative(process.Handle, _handle, out var result))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "IsProcessInJob 失败。");
        return result;
    }

    /// <summary>仅终止本 Job 拥有的进程树。</summary>
    public void Terminate(uint exitCode = 1)
    {
        if (IsDisposed) return;
        if (!TerminateJobObject(_handle, exitCode))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "TerminateJobObject 失败。");
    }

    /// <summary>
    /// G1/G4：切换本 Job 的 KILL_ON_JOB_CLOSE。用于“脱离窗口”语义：先清除该标志，再释放 Job 句柄，
    /// 游戏进程树不再因句柄关闭被 OS 清理（仍需调用方显式 Terminate/TerminateJob 才结束）。
    /// </summary>
    public bool SetKillOnClose(bool enabled)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        var info = new JobObjectExtendedLimitInformationNative();
        if (!QueryInformationJobObjectNative(_handle, JobObjectExtendedLimitInformation, ref info,
                (uint)Marshal.SizeOf<JobObjectExtendedLimitInformationNative>(), out _))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "QueryInformationJobObject 失败。");
        if (enabled) info.BasicLimitInformation.LimitFlags |= JobObjectLimitKillOnJobClose;
        else info.BasicLimitInformation.LimitFlags &= ~JobObjectLimitKillOnJobClose;
        if (!SetInformationJobObject(_handle, JobObjectExtendedLimitInformation, ref info,
                (uint)Marshal.SizeOf<JobObjectExtendedLimitInformationNative>()))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "SetInformationJobObject(切换 KILL_ON_JOB_CLOSE) 失败。");
        return true;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        try { _handle.Dispose(); } catch { }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectBasicLimitInformationNative
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCountersNative
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
        public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectExtendedLimitInformationNative
    {
        public JobObjectBasicLimitInformationNative BasicLimitInformation;
        public IoCountersNative IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObjectW(IntPtr lpJobAttributes, string? lpName);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(SafeJobHandle hJob, int infoClass, ref JobObjectExtendedLimitInformationNative info, uint length);

    [DllImport("kernel32.dll", EntryPoint = "QueryInformationJobObject", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryInformationJobObjectNative(SafeJobHandle hJob, int infoClass,
        ref JobObjectExtendedLimitInformationNative info, uint length, out uint returnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(SafeJobHandle hJob, IntPtr hProcess);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateJobObject(SafeJobHandle hJob, uint uExitCode);

    [DllImport("kernel32.dll", EntryPoint = "IsProcessInJob", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsProcessInJobNative(IntPtr hProcess, SafeJobHandle hJob, [MarshalAs(UnmanagedType.Bool)] out bool result);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    private sealed class SafeJobHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public SafeJobHandle(IntPtr existingHandle, bool ownsHandle) : base(ownsHandle) => SetHandle(existingHandle);
        protected override bool ReleaseHandle() => CloseHandle(handle);
    }
}

/// <summary>
/// 合成自有子进程：启动 -> 立刻绑定 OwnedJob -> 只读捕获身份；Fail时只终止自己刚启动的Process。
/// TryStart 仍存在很小启动到 Assign 竞态（兼容旧路径）；TryStartSuspended 用 CREATE_SUSPENDED 先绑定 Job/捕获身份再恢复主线程，消除该竞态。
/// 仅用于纯合成测试与后续 Job/嵌入启动接线；未做入口闸门前不冒充完整 Early Injector。
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class OwnedChildProcess : IDisposable
{
    private readonly Process _process;
    private int _disposed;
    public OwnedJob Job { get; }
    public OwnedProcessIdentity Identity { get; }
    public Process Process => _process;
    public int Id => _process.Id;

    private OwnedChildProcess(Process process, OwnedJob job, OwnedProcessIdentity identity)
    {
        _process = process; Job = job; Identity = identity;
    }

    public static bool TryStart(ProcessStartInfo psi, out OwnedChildProcess? child, out string error)
    {
        child = null; error = "";
        if (!OperatingSystem.IsWindows()) { error = "OwnedChildProcess 仅支持 Windows"; return false; }
        Process? p = null; OwnedJob? job = null;
        try
        {
            p = Process.Start(psi) ?? throw new InvalidOperationException("Process.Start 返回空");
            job = OwnedJob.Create();
            job.Assign(p);
            if (!OwnedProcessIdentity.TryCapture(p, out var id, out var diagnostic))
                throw new InvalidOperationException("无法捕获自有进程身份：" + diagnostic);
            child = new OwnedChildProcess(p, job, id!);
            p = null; job = null;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.GetType().Name + ": " + ex.Message;
            try { if (p is { HasExited: false }) p.Kill(false); } catch { }
            try { if (p is not null) { p.WaitForExit(1000); p.Dispose(); } } catch { }
            try { job?.Dispose(); } catch { }
            return false;
        }
    }

    private const uint CreateSuspended = 0x00000004;
    private const uint CreateNoWindowFlag = 0x08000000;
    private const int StartfUseShowWindow = 0x00000001;
    private const short SwHide = 0;
    private const short SwShowNormal = 1;
    private const short SwShowMinimized = 2;
    private const short SwShowMaximized = 3;

    /// <summary>
    /// G1：CREATE_SUSPENDED 创建自有子进程 → 绑定 OwnedJob → 捕获 OwnedProcessIdentity → ResumeThread。
    /// 只接受 UseShellExecute=false（不走 shell 回退）；不传递自定义 Environment（继承当前进程环境）。
    /// 创建/绑定/身份/恢复任一步失败时只清理本次新建进程与 Job；成功后所有权交给返回的 OwnedChildProcess。
    /// </summary>
    public static bool TryStartSuspended(ProcessStartInfo psi, out OwnedChildProcess? child, out string error)
    {
        child = null; error = "";
        if (!OperatingSystem.IsWindows()) { error = "OwnedChildProcess 仅支持 Windows"; return false; }
        if (psi is null) { error = "ProcessStartInfo 为空"; return false; }
        if (psi.UseShellExecute) { error = "挂起创建要求 UseShellExecute=false"; return false; }
        if (string.IsNullOrWhiteSpace(psi.FileName)) { error = "FileName 为空"; return false; }

        Process? p = null; OwnedJob? job = null;
        IntPtr hProcess = IntPtr.Zero, hThread = IntPtr.Zero;
        var ok = false;
        try
        {
            var cmd = new StringBuilder();
            cmd.Append('"').Append(psi.FileName).Append('"');
            if (!string.IsNullOrWhiteSpace(psi.Arguments)) cmd.Append(' ').Append(psi.Arguments);
            var si = new STARTUPINFOW { cb = Marshal.SizeOf<STARTUPINFOW>() };
            // G1 修复：TryStartSuspended 以前只传 CREATE_SUSPENDED，忽略了 CreateNoWindow/WindowStyle，
            // 控制台子进程（如 cmd.exe）会新建可见控制台窗口；这里与 Process.Start 语义对齐。
            var flags = CreateSuspended;
            if (psi.CreateNoWindow) flags |= CreateNoWindowFlag;
            var hidden = psi.CreateNoWindow || psi.WindowStyle == ProcessWindowStyle.Hidden;
            if (hidden || psi.WindowStyle != ProcessWindowStyle.Normal)
            {
                si.dwFlags = StartfUseShowWindow;
                si.wShowWindow = hidden ? SwHide : psi.WindowStyle switch
                {
                    ProcessWindowStyle.Minimized => SwShowMinimized,
                    ProcessWindowStyle.Maximized => SwShowMaximized,
                    _ => SwShowNormal,
                };
            }
            var workDir = string.IsNullOrWhiteSpace(psi.WorkingDirectory) ? null : psi.WorkingDirectory;
            if (!CreateProcessW(psi.FileName, cmd, IntPtr.Zero, IntPtr.Zero, false,
                    flags, IntPtr.Zero, workDir, ref si, out var pi))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateProcessW(CREATE_SUSPENDED) 失败");
            hProcess = pi.hProcess;
            hThread = pi.hThread;
            p = Process.GetProcessById((int)pi.dwProcessId);
            job = OwnedJob.Create();
            job.Assign(p);
            if (!OwnedProcessIdentity.TryCapture(p, out var id, out var diagnostic))
                throw new InvalidOperationException("无法捕获自有进程身份：" + diagnostic);
            if (ResumeThread(hThread) == uint.MaxValue)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "ResumeThread 失败");
            child = new OwnedChildProcess(p, job, id!);
            ok = true;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.GetType().Name + ": " + ex.Message;
            return false;
        }
        finally
        {
            if (hThread != IntPtr.Zero) CloseHandle(hThread);
            if (hProcess != IntPtr.Zero)
            {
                if (!ok)
                {
                    try { TerminateProcess(hProcess, 1); } catch { }
                    try { if (p is not null && p.WaitForExit(1000)) p.Dispose(); } catch { }
                    try { job?.Dispose(); } catch { }
                    try { p?.Dispose(); } catch { }
                }
                CloseHandle(hProcess);
            }
        }
    }

    public bool StillOwned(out string diagnostic)
    {
        if (IsDisposed) { diagnostic = "owned_child_disposed"; return false; }
        return Identity.Matches(_process, out diagnostic);
    }

    public void TerminateJob(uint exitCode = 1) => Job.Terminate(exitCode);

    /// <summary>
    /// G1/G4「脱离窗口」：先清除 KILL_ON_JOB_CLOSE，再关闭 Job/Process 句柄；不等待、不杀自有进程。
    /// 成功后本对象已释放、进程树独立继续运行；失败时保留所有权以便调用方按 kill 语义清理。
    /// </summary>
    public bool DetachAndRelease(out string error)
    {
        error = "";
        if (Interlocked.Exchange(ref _disposed, 1) != 0) { error = "already_disposed"; return false; }
        try
        {
            Job.SetKillOnClose(false);
        }
        catch (Exception ex)
        {
            Volatile.Write(ref _disposed, 0);
            error = ex.GetType().Name + ": " + ex.Message;
            return false;
        }
        try { Job.Dispose(); } catch { }
        try { _process.Dispose(); } catch { }
        return true;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        // 先关 Job 杀掉本 Job 内自有子进程（KILL_ON_JOB_CLOSE），再释放 Process 句柄；不按名/PID触及其它进程。
        try { Job.Dispose(); } catch { }
        try { if (!_process.HasExited) _process.WaitForExit(1500); } catch { }
        try { _process.Dispose(); } catch { }
    }

    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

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
    private struct PROCESS_INFORMATION
    {
        public IntPtr hProcess, hThread;
        public uint dwProcessId, dwThreadId;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateProcessW(string? lpApplicationName, StringBuilder lpCommandLine,
        IntPtr lpProcessAttributes, IntPtr lpThreadAttributes, bool bInheritHandles,
        uint dwCreationFlags, IntPtr lpEnvironment, string? lpCurrentDirectory,
        ref STARTUPINFOW lpStartupInfo, out PROCESS_INFORMATION lpProcessInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint ResumeThread(IntPtr hThread);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

    /// <summary>G1：用 SafeHandle 封装 Job 句柄，Dispose/终结器均可安全且仅一次关闭底层句柄（KILL_ON_JOB_CLOSE 由OS触发清理本Job树）。</summary>

}
