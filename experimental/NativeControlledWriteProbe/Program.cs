using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

// P2-5 B 首个受控写入探针：只做 4 字节 V8 Smi 的事务式写入（先校验旧值、写后读回，失败尝试还原）。
// 用户 2026-12-16 已明确允许在 E:\Other\Game 里做写入/注入等此前未允许的测试。
namespace GTBox.Experimental.NativeControlledWriteProbe;

internal static class Program
{
    private const uint ProcessQueryInformation = 0x0400;
    private const uint ProcessVmOperation = 0x0008;
    private const uint ProcessVmRead = 0x0010;
    private const uint ProcessVmWrite = 0x0020;

    private static int Main(string[] args)
    {
        if (args.Length < 4 || !int.TryParse(args[0], out var pid)
            || !TryParseAddress(args[1], out var address)
            || !int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var oldValue)
            || !int.TryParse(args[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var newValue))
        {
            Console.Error.WriteLine("用法: NativeControlledWriteProbe.exe <pid> <0xaddress> <expectedOldGameValue> <newGameValue>");
            return 2;
        }
        if (!TryEncodeSmi(oldValue, out var oldRaw) || !TryEncodeSmi(newValue, out var newRaw))
        {
            Console.Error.WriteLine("只支持 31 位有符号 V8 Smi 范围 [-1073741824, 1073741823]。");
            return 2;
        }

        var access = ProcessQueryInformation | ProcessVmOperation | ProcessVmRead | ProcessVmWrite;
        var h = OpenProcess(access, false, pid);
        if (h == IntPtr.Zero)
        {
            Console.Error.WriteLine($"OpenProcess 失败: Win32Error={Marshal.GetLastWin32Error()}");
            return 3;
        }
        try
        {
            var path = new StringBuilder(2048);
            var len = (uint)path.Capacity;
            var pathOk = QueryFullProcessImageNameW(h, 0, path, ref len);
            Console.WriteLine($"PID={pid} ExePath={(pathOk ? path.ToString() : "(unavailable)")}");
            Console.WriteLine($"Access=PROCESS_QUERY_INFORMATION|PROCESS_VM_OPERATION|PROCESS_VM_READ|PROCESS_VM_WRITE");

            if (!ReadProcessMemory(h, (IntPtr)(long)address, out var before, 4, out var got) || got != 4)
            {
                Console.Error.WriteLine($"ReadProcessMemory(before) 失败: Win32Error={Marshal.GetLastWin32Error()} got={got}");
                return 4;
            }
            Console.WriteLine($"Address=0x{address:X} OldGameValue={oldValue} OldSmi=0x{oldRaw:X8} BeforeRaw=0x{before:X8}");
            if (before != oldRaw)
            {
                Console.Error.WriteLine("旧值不匹配，拒绝写入（地址可能已变化或不是候选槽位）。");
                return 4;
            }

            if (!WriteProcessMemory(h, (IntPtr)(long)address, BitConverter.GetBytes(newRaw), 4, out var written) || written != 4)
            {
                Console.Error.WriteLine($"WriteProcessMemory 失败: Win32Error={Marshal.GetLastWin32Error()} written={written}");
                return 5;
            }
            if (!ReadProcessMemory(h, (IntPtr)(long)address, out var after, 4, out got) || got != 4)
            {
                Console.Error.WriteLine($"ReadProcessMemory(after) 失败: Win32Error={Marshal.GetLastWin32Error()} got={got}；尝试还原旧值。");
                WriteProcessMemory(h, (IntPtr)(long)address, BitConverter.GetBytes(oldRaw), 4, out _);
                return 5;
            }
            if (after != newRaw)
            {
                Console.Error.WriteLine($"读回不一致: expected=0x{newRaw:X8} got=0x{after:X8}；尝试还原旧值。");
                WriteProcessMemory(h, (IntPtr)(long)address, BitConverter.GetBytes(oldRaw), 4, out _);
                return 5;
            }
            Console.WriteLine($"WriteBack=OK NewGameValue={newValue} NewSmi=0x{newRaw:X8} AfterRaw=0x{after:X8}");
            Console.WriteLine("UndoHint=再次以相同 pid/address 运行本工具，参数 expectedOld=newValue、newGameValue=oldValue");
            return 0;
        }
        finally
        {
            CloseHandle(h);
        }
    }

    private static bool TryParseAddress(string text, out long value)
    {
        var t = text.Trim();
        if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) t = t[2..];
        return long.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value) && value > 0;
    }

    private static bool TryEncodeSmi(int gameValue, out uint raw)
    {
        raw = 0;
        if (gameValue < -(1 << 30) || gameValue > (1 << 30) - 1) return false;
        raw = unchecked((uint)(gameValue << 1));
        return true;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageNameW(IntPtr handle, uint flags, StringBuilder path, ref uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadProcessMemory(IntPtr handle, IntPtr address, out uint buffer, nuint size, out nuint bytesRead);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WriteProcessMemory(IntPtr handle, IntPtr address, [In] byte[] buffer, nuint size, out nuint bytesWritten);
}
