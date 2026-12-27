using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace GTBox.Core.Injection;

/// <summary>命名、只读的归属诊断码；不包含进程句柄、令牌或内存内容。</summary>
public static class ProcessIdentityDiagnostic
{
    public const string Ok = "ok";
    public const string ProcessMissing = "process_missing";
    public const string ProcessUnavailable = "process_unavailable";
    public const string OpenFailed = "open_process_failed";
    public const string TimesUnavailable = "process_times_unavailable";
    public const string ImagePathUnavailable = "image_path_unavailable";
    public const string SessionUnavailable = "session_unavailable";
    public const string IdentityMismatch = "identity_mismatch";
    public const string CaptureFailed = "capture_failed";
}

/// <summary>
/// 自有进程的只读身份：PID + 创建 FILETIME + 规范化镜像路径 + 登录会话。
/// 只调用 OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION)/GetProcessTimes/QueryFullProcessImageNameW/ProcessIdToSessionId；
/// 不终止、不挂起、不注入、不写目标内存。任何已退出、不存在、访问被拒等异常路径一律返回 false。
/// 这是归属判定的必要组成，不替代持有进程句柄/Job；也不证明目标与其他进程属于同一用户，调用方仍需验证用户与句柄所有权。
/// </summary>
public sealed record OwnedProcessIdentity
{
    public int ProcessId { get; init; }

    /// <summary>GetProcessTimes 的原始创建 FILETIME（自 1601 UTC 起的 100ns 刻度），不是 DateTime.Ticks。</summary>
    public long CreationFileTimeUtc { get; init; }

    /// <summary>经 GetFullPath/去掉扩展前缀的完整镜像路径；不解析符号链接、目录联接或 8.3 短名。</summary>
    public string ImagePath { get; init; } = "";

    /// <summary>ProcessIdToSessionId 得到的终端会话 ID。</summary>
    public int SessionId { get; init; }

    public static bool TryCapture(Process? process, [NotNullWhen(true)] out OwnedProcessIdentity? identity) =>
        TryCapture(process, out identity, out _);

    public static bool TryCapture(
        Process? process,
        [NotNullWhen(true)] out OwnedProcessIdentity? identity,
        out string diagnostic)
    {
        identity = null;
        diagnostic = "";
        if (process is null)
        {
            diagnostic = ProcessIdentityDiagnostic.ProcessMissing;
            return false;
        }

        int pid;
        try
        {
            pid = process.Id;
        }
        catch (Exception)
        {
            // 未启动/已释放的 Process 对象没有可读 PID，按不可用处理。
            diagnostic = ProcessIdentityDiagnostic.ProcessUnavailable;
            return false;
        }
        if (pid <= 0)
        {
            diagnostic = ProcessIdentityDiagnostic.ProcessUnavailable;
            return false;
        }

        IntPtr handle = IntPtr.Zero;
        try
        {
            handle = OpenProcess(ProcessQueryLimitedInformation, false, (uint)pid);
            if (handle == IntPtr.Zero)
            {
                diagnostic = WithWin32Error(ProcessIdentityDiagnostic.OpenFailed);
                return false;
            }
            if (!GetProcessTimes(handle, out var creation, out _, out _, out _))
            {
                diagnostic = WithWin32Error(ProcessIdentityDiagnostic.TimesUnavailable);
                return false;
            }
            var creationFileTime = unchecked((long)(((ulong)creation.HighDateTime << 32) | creation.LowDateTime));
            if (creationFileTime <= 0)
            {
                diagnostic = ProcessIdentityDiagnostic.TimesUnavailable;
                return false;
            }

            var imageBuffer = new StringBuilder(33000);
            uint imageLength = (uint)imageBuffer.Capacity;
            if (!QueryFullProcessImageNameW(handle, 0, imageBuffer, ref imageLength) || imageLength == 0)
            {
                diagnostic = WithWin32Error(ProcessIdentityDiagnostic.ImagePathUnavailable);
                return false;
            }
            var normalizedImage = NormalizeImagePath(imageBuffer.ToString());
            if (normalizedImage is null)
            {
                diagnostic = ProcessIdentityDiagnostic.ImagePathUnavailable;
                return false;
            }

            if (!ProcessIdToSessionId((uint)pid, out uint sessionId))
            {
                diagnostic = WithWin32Error(ProcessIdentityDiagnostic.SessionUnavailable);
                return false;
            }

            identity = new OwnedProcessIdentity
            {
                ProcessId = pid,
                CreationFileTimeUtc = creationFileTime,
                ImagePath = normalizedImage,
                SessionId = unchecked((int)sessionId),
            };
            diagnostic = ProcessIdentityDiagnostic.Ok;
            return true;
        }
        catch (Exception ex)
        {
            identity = null;
            diagnostic = ProcessIdentityDiagnostic.CaptureFailed + ":" + ex.GetType().Name;
            return false;
        }
        finally
        {
            if (handle != IntPtr.Zero) CloseHandle(handle);
        }
    }

    /// <summary>重新只读查询同一 PID，并核验 PID、创建时间、镜像路径、会话四项全部一致。</summary>
    public bool Matches(Process? process) => Matches(process, out _);

    public bool Matches(Process? process, out string diagnostic)
    {
        if (!TryCapture(process, out var current, out diagnostic)) return false;
        if (!Matches(current))
        {
            diagnostic = ProcessIdentityDiagnostic.IdentityMismatch;
            return false;
        }
        diagnostic = ProcessIdentityDiagnostic.Ok;
        return true;
    }

    /// <summary>纯比较：PID、创建时间、会话精确相等，规范化镜像路径忽略大小写。</summary>
    public bool Matches(OwnedProcessIdentity? current)
    {
        if (current is null) return false;
        var expectedPath = NormalizeImagePath(ImagePath);
        var currentPath = NormalizeImagePath(current.ImagePath);
        return expectedPath is not null && currentPath is not null &&
               ProcessId == current.ProcessId &&
               CreationFileTimeUtc == current.CreationFileTimeUtc &&
               SessionId == current.SessionId &&
               string.Equals(expectedPath, currentPath, StringComparison.OrdinalIgnoreCase);
    }

    public override string ToString() =>
        $"OwnedProcessIdentity(pid={ProcessId}, creationFileTimeUtc={CreationFileTimeUtc}, sessionId={SessionId}, imagePath={ImagePath})";

    /// <summary>只做词法路径规范化；异常/空路径返回 null。不进行文件系统 I/O。</summary>
    private static string? NormalizeImagePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            var value = path.Trim();
            if (value.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
                value = @"\\" + value.Substring(8);
            else if (value.StartsWith(@"\\?\", StringComparison.Ordinal))
                value = value.Substring(4);
            var fullPath = Path.GetFullPath(value);
            return Path.TrimEndingDirectorySeparator(fullPath);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string WithWin32Error(string code)
    {
        var error = Marshal.GetLastWin32Error();
        return code + ":" + error.ToString(CultureInfo.InvariantCulture);
    }

    private const uint ProcessQueryLimitedInformation = 0x1000;

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME
    {
        public uint LowDateTime;
        public uint HighDateTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessTimes(
        IntPtr hProcess,
        out FILETIME lpCreationTime,
        out FILETIME lpExitTime,
        out FILETIME lpKernelTime,
        out FILETIME lpUserTime);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageNameW(
        IntPtr hProcess,
        uint dwFlags,
        [Out] StringBuilder lpExeName,
        ref uint lpdwSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ProcessIdToSessionId(uint dwProcessId, out uint pSessionId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);
}
