using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

// P2-5 B / Phase 1 只读侦察探针的实验入口。
// 本程序只申请 PROCESS_QUERY_INFORMATION | PROCESS_VM_READ，不调用任何写入、注入、线程创建 API。
namespace GTBox.Experimental.NativeReadOnlyProbe;

internal static class Program
{
    private const uint ProcessQueryInformation = 0x0400;
    private const uint ProcessVmRead = 0x0010;
    private const uint MemCommit = 0x1000;
    private const uint MemPrivate = 0x20000;
    private const uint MemImage = 0x1000000;
    private const uint PageGuard = 0x100;
    private const uint PageNoAccess = 0x01;
    private const uint ReadableMask = 0xEE; // R/W/X-read combinations; no guard/noaccess.

    private static int Main(string[] args)
    {
        if (args.Length < 1 || !int.TryParse(args[0], out var pid))
        {
            Console.Error.WriteLine("用法: NativeReadOnlyProbe.exe <pid> [--no-modules]");
            return 2;
        }

        var h = OpenProcess(ProcessQueryInformation | ProcessVmRead, false, pid);
        if (h == IntPtr.Zero)
        {
            Console.Error.WriteLine($"OpenProcess 失败: Win32Error={Marshal.GetLastWin32Error()}（目标可能已退出或拒绝只读打开）");
            return 3;
        }

        try
        {
            var path = new StringBuilder(2048);
            var pathLen = (uint)path.Capacity;
            var pathOk = QueryFullProcessImageNameW(h, 0, path, ref pathLen);
            var exePath = pathOk ? path.ToString() : "(unavailable)";
            Console.WriteLine($"PID={pid}");
            Console.WriteLine($"ExePath={exePath}");
            Console.WriteLine("Access=PROCESS_QUERY_INFORMATION|PROCESS_VM_READ（未申请 VM_WRITE / VM_OPERATION / CREATE_THREAD）");
            if (pathOk && File.Exists(exePath))
            {
                using var fs = File.OpenRead(exePath);
                Console.WriteLine($"ExeSha256={Convert.ToHexString(SHA256.HashData(fs))}");
            }
            IsWow64Process(h, out var wow64);
            Console.WriteLine($"IsWow64={wow64}");

            if (!args.Contains("--no-modules", StringComparer.OrdinalIgnoreCase))
                DumpModules(h, exePath);

            ScanRegions(h);
            return 0;
        }
        finally
        {
            CloseHandle(h);
        }
    }

    private static void DumpModules(IntPtr h, string exePath)
    {
        const int maxModules = 2048;
        var mods = new IntPtr[maxModules];
        var cb = (uint)(mods.Length * IntPtr.Size);
        // 目标为 32 位 WOW64 进程时普通 EnumProcessModules 只会给出 64 位宿主模块；用 LIST_MODULES_ALL 取全。
        if (!EnumProcessModulesEx(h, mods, cb, out var needed, 0x03))
        {
            Console.WriteLine($"Modules=unavailable Win32Error={Marshal.GetLastWin32Error()}");
            return;
        }
        var count = Math.Min((int)(needed / (uint)IntPtr.Size), mods.Length);
        Console.WriteLine($"Modules={count}");
        for (var i = 0; i < count; i++)
        {
            var name = new StringBuilder(1024);
            if (GetModuleFileNameExW(h, mods[i], name, (uint)name.Capacity) == 0) continue;
            var full = name.ToString();
            var baseName = Path.GetFileName(full);
            if (GetModuleInformation(h, mods[i], out var info, (uint)Marshal.SizeOf<ModuleInfo>()))
                Console.WriteLine($"Module[{i}] {baseName} base=0x{(ulong)info.lpBaseOfDll.ToInt64():X} size={info.SizeOfImage}");
        }
    }

    private static void ScanRegions(IntPtr h)
    {
        ulong address = 0;
        var mbiSize = (uint)Marshal.SizeOf<MemoryBasicInformation>();
        long readableBytes = 0, privateBytes = 0, imageBytes = 0, otherBytes = 0;
        int readableRegions = 0, privateRegions = 0, imageRegions = 0;
        long sampledOffset = -1;
        uint sampledRegionSize = 0, sampledProtect = 0;

        while (address < 0x00007FFFFFFFFFFFUL)
        {
            var res = VirtualQueryEx(h, (IntPtr)(long)address, out var mbi, mbiSize);
            if (res == 0) break;
            var baseAddr = (ulong)mbi.BaseAddress.ToInt64();
            var size = (ulong)mbi.RegionSize.ToUInt64();
            if (size == 0) break;
            if (mbi.State == MemCommit)
            {
                var prot = mbi.Protect & 0xFF;
                var readable = (mbi.Protect & PageGuard) == 0 && prot != PageNoAccess && (prot & ReadableMask) != 0;
                if (readable)
                {
                    readableRegions++;
                    readableBytes += (long)size;
                    if (mbi.Type == MemPrivate)
                    {
                        privateRegions++;
                        privateBytes += (long)size;
                        if (sampledOffset < 0 && size >= 4096)
                        {
                            sampledOffset = (long)baseAddr;
                            sampledRegionSize = (uint)Math.Min(size, uint.MaxValue);
                            sampledProtect = mbi.Protect;
                        }
                    }
                    else if (mbi.Type == MemImage)
                    {
                        imageRegions++;
                        imageBytes += (long)size;
                    }
                    else otherBytes += (long)size;
                }
            }
            address = baseAddr + size;
        }

        Console.WriteLine($"ReadableRegions={readableRegions} (Private={privateRegions}, Image={imageRegions})");
        Console.WriteLine($"ReadableBytes={readableBytes} (Private={privateBytes}, Image={imageBytes}, Other={otherBytes})");
        if (sampledOffset >= 0)
        {
            // 仅读取 4096 字节做可读性证据，不落原始内存内容；不写目标进程。
            var buf = new byte[4096];
            if (ReadProcessMemory(h, (IntPtr)sampledOffset, buf, (nuint)buf.Length, out var got) && got > 0)
            {
                var n = (int)got;
                long nonzero = 0;
                for (var i = 0; i < n; i++) if (buf[i] != 0) nonzero++;
                Console.WriteLine($"SampleRead=OK offset=0x{sampledOffset:X} regionSize={sampledRegionSize} protect=0x{sampledProtect:X} requested=4096 got={n} nonzero={nonzero}");
            }
            else
            {
                Console.WriteLine($"SampleRead=FAILED Win32Error={Marshal.GetLastWin32Error()}");
            }
        }
        else
        {
            Console.WriteLine("SampleRead=SKIPPED no private readable region >= 4096");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ModuleInfo
    {
        public IntPtr lpBaseOfDll;
        public uint SizeOfImage;
        public IntPtr EntryPoint;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryBasicInformation
    {
        public IntPtr BaseAddress;
        public IntPtr AllocationBase;
        public uint AllocationProtect;
        public uint PartitionId;
        public UIntPtr RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageNameW(IntPtr handle, uint flags, StringBuilder path, ref uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool IsWow64Process(IntPtr handle, [MarshalAs(UnmanagedType.Bool)] out bool isWow64);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nuint VirtualQueryEx(IntPtr handle, IntPtr address, out MemoryBasicInformation buffer, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadProcessMemory(IntPtr handle, IntPtr address, [Out] byte[] buffer, nuint size, out nuint bytesRead);

    [DllImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumProcessModulesEx(IntPtr handle, [Out] IntPtr[] modules, uint cb, out uint needed, uint filter);

    [DllImport("psapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint GetModuleFileNameExW(IntPtr handle, IntPtr module, StringBuilder filename, uint size);

    [DllImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetModuleInformation(IntPtr handle, IntPtr module, out ModuleInfo info, uint cb);
}
