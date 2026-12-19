using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

// P2-5 B / Phase 1 只读侦察探针的实验入口。
// 本程序只申请 PROCESS_QUERY_INFORMATION | PROCESS_VM_READ，不调用任何写入、注入、线程创建 API。
namespace GTBox.Core.NativeMemory;

internal static class NativeReadOnlyProbeProgram
{
    private const uint ProcessQueryInformation = 0x0400;
    private const uint ProcessVmRead = 0x0010;
    private const uint MemCommit = 0x1000;
    private const uint MemPrivate = 0x20000;
    private const uint MemImage = 0x1000000;
    private const uint PageGuard = 0x100;
    private const uint PageNoAccess = 0x01;
    private const uint ReadableMask = 0xEE; // R/W/X-read combinations; no guard/noaccess.

    public static int Run(string[] args)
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

            if (args.Length >= 3 && args[1] == "--scan-int32" && int.TryParse(args[2], out var needleInt))
                ScanPattern(h, BitConverter.GetBytes(needleInt), privateWritableOnly: true, $"int32({needleInt})");
            else if (args.Length >= 3 && args[1] == "--scan-utf16" && args[2].Length > 0)
                ScanPattern(h, Encoding.Unicode.GetBytes(args[2]), privateWritableOnly: false, $"utf16(\"{args[2]}\")");
            else if (args.Length >= 3 && args[1] == "--scan-utf8" && args[2].Length > 0)
                ScanPattern(h, Encoding.UTF8.GetBytes(args[2]), privateWritableOnly: false, $"utf8(\"{args[2]}\")");
            else if (args.Length >= 4 && args[1] == "--locate-pair"
                     && int.TryParse(args[2], out var pairGold) && int.TryParse(args[3], out var pairSteps))
                LocatePair(h, pairGold, pairSteps);
            else if (args.Length >= 4 && args[1] == "--locate-names")
                LocateByNames(h, args[2], args[3]);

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

    private static void ScanPattern(IntPtr h, byte[] needle, bool privateWritableOnly, string label, List<long>? collect = null)
    {
        if (needle.Length == 0) return;
        ulong address = 0;
        var mbiSize = (uint)Marshal.SizeOf<MemoryBasicInformation>();
        long scannedBytes = 0;
        int scannedRegions = 0, skippedRegions = 0, hits = 0;
        const int chunkSize = 4 * 1024 * 1024;
        var buffer = new byte[chunkSize + 64];
        var readBuffer = new byte[chunkSize];
        Console.WriteLine($"ScanStart={label} privateWritableOnly={privateWritableOnly}");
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
                var writable = prot is 0x04 or 0x08 or 0x40 or 0x80;
                var eligible = readable && (!privateWritableOnly || (mbi.Type == MemPrivate && writable));
                if (eligible)
                {
                    scannedRegions++;
                    // 分块读取，块之间保留 needle.Length-1 重叠，避免命中跨块边界被漏掉。
                    long regionPos = 0;
                    var regionLen = (long)Math.Min(size, long.MaxValue);
                    var carry = 0;
                    while (regionPos < regionLen)
                    {
                        var toRead = (int)Math.Min(chunkSize, regionLen - regionPos);
                        var ok = ReadProcessMemory(h, (IntPtr)((long)baseAddr + regionPos), readBuffer, (nuint)toRead, out var got) && got > 0;
                        if (!ok)
                        {
                            skippedRegions++;
                            break;
                        }
                        var n = (int)got;
                        scannedBytes += n;
                        Buffer.BlockCopy(readBuffer, 0, buffer, carry, n);
                        // 块内扫描 + 跨块 carry（carry 仅用于接缝，已经统计的旧块内部不重复计数）。
                        var searchLen = carry + n;
                        var spanStart = 0;
                        while (true)
                        {
                            var idx = FindBytes(buffer, spanStart, searchLen - spanStart, needle);
                            if (idx < 0) break;
                            hits++;
                            var hitAddr = baseAddr + (ulong)(regionPos - carry) + (ulong)idx;
                            if (collect is not null) collect.Add((long)hitAddr);
                            if (hits <= 20)
                            {
                                Console.WriteLine($"Hit[{hits}]=0x{hitAddr:X}");
                            }
                            spanStart = idx + 1;
                        }
                        // 保留最后 needle.Length-1 字节到块首，继续下一块。
                        carry = Math.Min(needle.Length - 1, n);
                        Buffer.BlockCopy(readBuffer, n - carry, buffer, 0, carry);
                        regionPos += toRead;
                    }
                }
            }
            address = baseAddr + size;
        }
        Console.WriteLine($"ScanDone={label} scannedRegions={scannedRegions} skippedRegions={skippedRegions} scannedBytes={scannedBytes} hits={hits}");
    }

    private static void LocatePair(IntPtr h, int gold, int steps)
    {
        var goldHits = new List<long>();
        var stepsHits = new List<long>();
        ScanPattern(h, BitConverter.GetBytes(unchecked(gold * 2)), true, $"locate-gold-smi({gold})", goldHits);
        ScanPattern(h, BitConverter.GetBytes(unchecked(steps * 2)), true, $"locate-steps-smi({steps})", stepsHits);
        Console.WriteLine($"LocatePairCandidates gold={gold} goldHits={goldHits.Count} steps={steps} stepsHits={stepsHits.Count}");
        foreach (var a in goldHits.Take(20)) Console.WriteLine($"GoldCandidate=0x{a:X}");
        foreach (var a in stepsHits.Take(20)) Console.WriteLine($"StepsCandidate=0x{a:X}");
        if (goldHits.Count == 0)
        {
            Console.WriteLine("LocatePair=FAIL reason=gold-not-found");
            return;
        }
        long bestGold = 0, bestSteps = 0, bestDist = long.MaxValue;
        foreach (var g in goldHits)
        {
            long nearSteps = 0, nearDist = long.MaxValue;
            foreach (var s in stepsHits)
            {
                var dist = Math.Abs(s - g);
                if (dist < nearDist) { nearDist = dist; nearSteps = s; }
            }
            if (stepsHits.Count > 0)
            {
                Console.WriteLine($"GoldCandidate=0x{g:X} NearestSteps=0x{nearSteps:X} StepsDelta={(nearSteps - g >= 0 ? "+" : "")}{nearSteps - g} Distance=0x{nearDist:X}");
                if (nearDist < bestDist) { bestDist = nearDist; bestGold = g; bestSteps = nearSteps; }
            }
        }
        if (stepsHits.Count == 0 || bestDist > 0x200)
        {
            Console.WriteLine($"LocatePair=FAIL reason=steps-neighbor-not-found nearestSteps={(stepsHits.Count == 0 ? "none" : $"0x{bestSteps:X} dist=0x{bestDist:X}")}");
            return;
        }
        Console.WriteLine($"LocatePair=OK GoldAddress=0x{bestGold:X} StepsAddress=0x{bestSteps:X} Delta={(bestSteps - bestGold >= 0 ? "+" : "")}{bestSteps - bestGold} (0x{bestDist:X})");
    }

    private sealed record NameField(long Address, uint Smi, long KeyRef);

    private static bool TryReadUInt32(IntPtr h, long address, out uint value)
    {
        var bytes = new byte[4];
        value = 0;
        if (ReadProcessMemory(h, (IntPtr)address, bytes, (nuint)bytes.Length, out var got) && got == 4)
        {
            value = BitConverter.ToUInt32(bytes, 0);
            return true;
        }
        return false;
    }

    private static List<NameField> FindNamedFields(IntPtr h, string name)
    {
        // Value-independent anchor: V8 internalized property-name strings "_gold"/"_steps".
        // In this 32-bit V8: object base = content-12; map ptr at -12 (odd), Smi length field at -8.
        var contentHits = new List<long>();
        ScanPattern(h, Encoding.UTF8.GetBytes(name), false, $"name-anchor-string({name})", contentHits);
        var fields = new List<NameField>();
        foreach (var content in contentHits)
        {
            if (content < 12) continue;
            var hdr = new byte[12];
            if (!ReadProcessMemory(h, (IntPtr)(content - 12), hdr, (nuint)hdr.Length, out var got) || got != 12) continue;
            var map = BitConverter.ToUInt32(hdr, 0);
            var len = BitConverter.ToUInt32(hdr, 8);
            if ((map & 1) == 0 || len != (uint)(name.Length * 2)) continue;
            var objBase = content - 12;
            var tagged = (uint)(objBase + 1);
            Console.WriteLine($"NameStringCandidate name={name} objectBase=0x{objBase:X} content=0x{content:X} map=0x{map:X} lengthField={len}");
            var refs = new List<long>();
            ScanPattern(h, BitConverter.GetBytes(tagged), false, $"name-ref({name})", refs);
            foreach (var r in refs)
            {
                // Dictionary entry layout: [key = tagged string][value][details]; value at r+4.
                if (TryReadUInt32(h, r + 4, out var v) && (v & 1) == 0)
                    fields.Add(new NameField(r + 4, v, r));
            }
        }
        return fields;
    }

    private static void LocateByNames(IntPtr h, string goldName, string stepsName)
    {
        var goldFields = FindNamedFields(h, goldName);
        var stepsFields = FindNamedFields(h, stepsName);
        Console.WriteLine($"NameFieldCandidates goldName={goldName} goldHits={goldFields.Count} stepsName={stepsName} stepsHits={stepsFields.Count}");
        foreach (var g in goldFields.Take(20)) Console.WriteLine($"NameFieldCandidate name={goldName} address=0x{g.Address:X} smi=0x{g.Smi:X} game={g.Smi >> 1} keyRef=0x{g.KeyRef:X}");
        foreach (var s in stepsFields.Take(20)) Console.WriteLine($"NameFieldCandidate name={stepsName} address=0x{s.Address:X} smi=0x{s.Smi:X} game={s.Smi >> 1} keyRef=0x{s.KeyRef:X}");
        if (goldFields.Count == 0) { Console.WriteLine("LocateNames=FAIL reason=gold-name-field-not-found"); return; }
        if (stepsFields.Count == 0) { Console.WriteLine("LocateNames=FAIL reason=steps-name-field-not-found"); return; }
        long bestGold = 0, bestSteps = 0, bestDist = long.MaxValue;
        foreach (var g in goldFields)
        foreach (var s in stepsFields)
        {
            var dist = Math.Abs(s.Address - g.Address);
            if (dist < bestDist) { bestDist = dist; bestGold = g.Address; bestSteps = s.Address; }
        }
        Console.WriteLine($"LocateNames=OK GoldAddress=0x{bestGold:X} StepsAddress=0x{bestSteps:X} Delta={(bestSteps - bestGold >= 0 ? "+" : "")}{bestSteps - bestGold} (0x{bestDist:X})");
    }

    private static int FindBytes(byte[] haystack, int offset, int length, byte[] needle)
    {
        if (length < needle.Length) return -1;
        var last = offset + length - needle.Length;
        for (var i = offset; i <= last; i++)
        {
            var ok = true;
            for (var j = 0; j < needle.Length; j++)
            {
                if (haystack[i + j] == needle[j]) continue;
                ok = false;
                break;
            }
            if (ok) return i;
        }
        return -1;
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
