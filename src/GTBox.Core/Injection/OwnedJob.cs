using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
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

    /// <summary>G1：用 SafeHandle 封装 Job 句柄，Dispose/终结器均可安全且仅一次关闭底层句柄（KILL_ON_JOB_CLOSE 由OS触发清理本Job树）。</summary>
    private sealed class SafeJobHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public SafeJobHandle(IntPtr existingHandle, bool ownsHandle) : base(ownsHandle) => SetHandle(existingHandle);
        protected override bool ReleaseHandle() => CloseHandle(handle);
    }
}

/// <summary>
/// 合成自有子进程：启动 -> 立刻绑定 OwnedJob -> 只读捕获身份；Fail时只终止自己刚启动的Process。
/// 尚未挂起创建/入口闸门，存在很小启动到Assign竞态；只用于纯合成测试与后续Job基础验证。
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

    public bool StillOwned(out string diagnostic)
    {
        if (IsDisposed) { diagnostic = "owned_child_disposed"; return false; }
        return Identity.Matches(_process, out diagnostic);
    }

    public void TerminateJob(uint exitCode = 1) => Job.Terminate(exitCode);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        // 先关 Job 杀掉本 Job 内自有子进程（KILL_ON_JOB_CLOSE），再释放 Process 句柄；不按名/PID触及其它进程。
        try { Job.Dispose(); } catch { }
        try { if (!_process.HasExited) _process.WaitForExit(1500); } catch { }
        try { _process.Dispose(); } catch { }
    }

    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;
}
