using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GTBox.Core.Memory;

/// <summary>G3.6-A 实验性内存扫描门禁（1.89.21 起；仅单机离线自有进程；禁止联机/竞技/反作弊/DRM）。</summary>
public static class MemoryScanGate
{
    public const string EnvName = "GTBOX_MEMSCAN_EXPERIMENTAL";
    public static bool IsEnabled => IsEnabledValue(Environment.GetEnvironmentVariable(EnvName));
    public static bool IsEnabledValue(string? value) => string.Equals(value, "1", StringComparison.Ordinal);
}

public sealed record MemoryScanCandidate(long Address, int Value);
public sealed record MemoryScanFloatCandidate(long Address, float Value);
public sealed record MemoryScanDoubleCandidate(long Address, double Value);

public sealed class MemoryScanStats
{
    public int Regions { get; set; }
    public long ScannedBytes { get; set; }
    public bool TruncatedByCandidates { get; set; }
    public bool TruncatedByBytes { get; set; }
}

/// <summary>
/// G3.6-A：Win32 跨进程内存扫描/读写会话（自有合成 x64/x86 机制已在 experimental/MemoryScan 与 H CLI 验证）。
/// 仅扫描 MEM_PRIVATE+MEM_IMAGE 可读非 GUARD 区域；int32 范围 / float32 精确位模式 / float64 精确位模式；候选/字节上限与截断标记；
/// 默认只读句柄，写需显式 write=true + VM_WRITE/VM_OPERATION。身份（PID+启动时间 UTC ticks+可读时的映像路径）用于写日志恢复前的归属校验，避免 PID 复用误写。
/// </summary>
public sealed class Win32MemorySession : IDisposable
{
    private const uint ProcessQueryInformation = 0x0400;
    private const uint ProcessVmRead = 0x0010;
    private const uint ProcessVmWrite = 0x0020;
    private const uint ProcessVmOperation = 0x0008;

    private IntPtr _h;
    private bool _disposed;

    public int Pid { get; }
    public long StartTimeUtcTicks { get; }
    public string ImagePath { get; }
    public bool CanWrite { get; }

    private Win32MemorySession(IntPtr h, int pid, long startTicks, string imagePath, bool canWrite)
    { _h = h; Pid = pid; StartTimeUtcTicks = startTicks; ImagePath = imagePath; CanWrite = canWrite; }

    public static Win32MemorySession? Open(int pid, bool write, out string error)
    {
        error = "";
        if (pid <= 0) { error = "PID 无效。"; return null; }
        try
        {
            long ticks;
            using (var proc = Process.GetProcessById(pid))
            {
                try { ticks = proc.StartTime.ToUniversalTime().Ticks; }
                catch (Exception ex) { error = "无法读取目标进程启动时间：" + ex.Message; return null; }
            }
            var imagePath = "";
            try { using var p2 = Process.GetProcessById(pid); imagePath = p2.MainModule?.FileName ?? ""; } catch { }
            var access = ProcessQueryInformation | ProcessVmRead | (write ? (ProcessVmWrite | ProcessVmOperation) : 0u);
            var h = OpenProcess(access, false, pid);
            if (h == IntPtr.Zero) { error = "OpenProcess 失败（err=" + Marshal.GetLastWin32Error() + "）；只读扫描需要查询/读权限，写入还需要写/操作权限。"; return null; }
            return new Win32MemorySession(h, pid, ticks, imagePath, write);
        }
        catch (ArgumentException) { error = "目标进程不存在。"; return null; }
        catch (Exception ex) { error = ex.GetType().Name + ": " + ex.Message; return null; }
    }

    /// <summary>扫描全部合格区域中的 int32（含端点）；maxCandidates≤0 时取默认/上限；达到候选或字节预算即停并置对应 Truncated。</summary>
    public List<MemoryScanCandidate> ScanIntRange(int minValue, int maxValue, int maxCandidates, long maxBytes, MemoryScanStats stats)
    {
        var hits = ScanMatches(4, maxCandidates, maxBytes, stats, (buf, i) =>
        {
            var v = BitConverter.ToInt32(buf, i);
            return v >= minValue && v <= maxValue ? (long?)v : null;
        });
        return hits.Select(h => new MemoryScanCandidate(h.Address, (int)h.Value)).ToList();
    }

    /// <summary>float32 精确位模式扫描（4 字节对齐；按 IEEE-754 位模式匹配，不受 -0/+0/NaN 的数值比较影响；调用方应传有限值）。</summary>
    public List<MemoryScanFloatCandidate> ScanFloatExact(float value, int maxCandidates, long maxBytes, MemoryScanStats stats)
    {
        var bits = BitConverter.SingleToInt32Bits(value);
        var hits = ScanMatches(4, maxCandidates, maxBytes, stats, (buf, i) => BitConverter.ToInt32(buf, i) == bits ? (long?)bits : null);
        return hits.Select(h => new MemoryScanFloatCandidate(h.Address, BitConverter.Int32BitsToSingle((int)h.Value))).ToList();
    }

    /// <summary>float64 精确位模式扫描（8 字节对齐；按 IEEE-754 位模式匹配）。</summary>
    public List<MemoryScanDoubleCandidate> ScanDoubleExact(double value, int maxCandidates, long maxBytes, MemoryScanStats stats)
    {
        var bits = BitConverter.DoubleToInt64Bits(value);
        var hits = ScanMatches(8, maxCandidates, maxBytes, stats, (buf, i) => BitConverter.ToInt64(buf, i) == bits ? (long?)bits : null);
        return hits.Select(h => new MemoryScanDoubleCandidate(h.Address, BitConverter.Int64BitsToDouble(h.Value))).ToList();
    }

    public bool ReadInt32(long addr, out int value)
    {
        value = 0;
        if (!ReadBytes(addr, 4, out var b)) return false;
        value = BitConverter.ToInt32(b, 0); return true;
    }

    public bool ReadFloat32(long addr, out float value)
    {
        value = 0;
        if (!ReadBytes(addr, 4, out var b)) return false;
        value = BitConverter.ToSingle(b, 0); return true;
    }

    public bool ReadDouble64(long addr, out double value)
    {
        value = 0;
        if (!ReadBytes(addr, 8, out var b)) return false;
        value = BitConverter.ToDouble(b, 0); return true;
    }

    public bool ReadBytes(long addr, int len, out byte[] bytes)
    {
        bytes = new byte[len];
        if (_disposed || _h == IntPtr.Zero || addr <= 0) return false;
        return ReadProcessMemory(_h, (IntPtr)addr, bytes, (nuint)len, out var read) && read == (nuint)len;
    }

    public bool WriteInt32(long addr, int value) => WriteBytes(addr, BitConverter.GetBytes(value));
    public bool WriteFloat32(long addr, float value) => WriteBytes(addr, BitConverter.GetBytes(value));
    public bool WriteDouble64(long addr, double value) => WriteBytes(addr, BitConverter.GetBytes(value));

    public bool WriteBytes(long addr, byte[] bytes)
    {
        if (_disposed || _h == IntPtr.Zero || !CanWrite || addr <= 0) return false;
        return WriteProcessMemory(_h, (IntPtr)addr, bytes, (nuint)bytes.Length, out var written) && written == (nuint)bytes.Length;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var h = _h; _h = IntPtr.Zero;
        if (h != IntPtr.Zero) { try { CloseHandle(h); } catch { } }
    }

    /// <summary>
    /// 共享区域枚举：遍历 MEM_PRIVATE+MEM_IMAGE 可读非 GUARD 区域，按 stride 步进交给 extract 提取匹配项（返回载荷或 null）。
    /// 达到候选上限 → TruncatedByCandidates；字节预算耗尽 → TruncatedByBytes。
    /// </summary>
    private List<(long Address, long Value)> ScanMatches(int stride, int maxCandidates, long maxBytes, MemoryScanStats stats, Func<byte[], int, long?> extract)
    {
        var r = new List<(long Address, long Value)>();
        if (_disposed || _h == IntPtr.Zero) return r;
        maxCandidates = Math.Clamp(maxCandidates <= 0 ? 20000 : maxCandidates, 1, 1_000_000);
        maxBytes = Math.Clamp(maxBytes <= 0 ? 256L * 1024 * 1024 : maxBytes, 1L * 1024 * 1024, 2048L * 1024 * 1024);
        ulong addr = 0; const ulong maxUser = 0x7FFFFFFFFFFFUL;
        var buf = new byte[4 * 1024 * 1024];
        var stop = false;
        while (addr < maxUser && !stop)
        {
            if (VirtualQueryEx(_h, (IntPtr)(long)addr, out var mbi, (nuint)Marshal.SizeOf<MemBasicInfo64>()) == 0) break;
            var baseAddr = mbi.BaseAddress; var size = mbi.RegionSize;
            if (size == 0) break;
            var next = baseAddr + size;
            if (next <= baseAddr) break;
            var prot = mbi.Protect & 0xFF;
            var readable = (mbi.Protect & 0x100) == 0 && (prot == 0x02 || prot == 0x04 || prot == 0x08 || prot == 0x20 || prot == 0x40 || prot == 0x80);
            if (mbi.State == 0x1000 && (mbi.Type == 0x20000 || mbi.Type == 0x1000000) && readable)
            {
                if (stats.ScannedBytes >= maxBytes) { stats.TruncatedByBytes = true; stop = true; break; }
                stats.Regions++;
                ulong off = 0;
                while (off < size && stats.ScannedBytes < maxBytes && !stop)
                {
                    var chunk = (int)Math.Min((ulong)buf.Length, Math.Min(size - off, (ulong)(maxBytes - stats.ScannedBytes)));
                    chunk &= ~7;
                    if (chunk < 8) break;
                    if (!ReadProcessMemory(_h, (IntPtr)(long)(baseAddr + off), buf, (nuint)chunk, out var read) || read == 0) { off += 4096; continue; }
                    var n = (int)read;
                    stats.ScannedBytes += n;
                    for (var i = 0; i + stride <= n; i += stride)
                    {
                        var v = extract(buf, i);
                        if (v.HasValue)
                        {
                            r.Add(((long)(baseAddr + off + (ulong)i), v.Value));
                            if (r.Count >= maxCandidates) { stats.TruncatedByCandidates = true; stop = true; break; }
                        }
                    }
                    off += (ulong)chunk;
                }
            }
            addr = next;
        }
        return r;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemBasicInfo64
    {
        public ulong BaseAddress; public ulong AllocationBase; public uint AllocationProtect; public uint Alignment1;
        public ulong RegionSize; public uint State; public uint Protect; public uint Type; public uint Alignment2;
    }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern nuint VirtualQueryEx(IntPtr hProcess, IntPtr lpAddress, out MemBasicInfo64 lpBuffer, nuint dwLength);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, [Out] byte[] lpBuffer, nuint nSize, out nuint lpNumberOfBytesRead);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, nuint nSize, out nuint lpNumberOfBytesWritten);
}
