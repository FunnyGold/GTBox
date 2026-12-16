using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

// P2-5 B minimal user-mode in-process agent injector for 32-bit NW.js/MV renderer.
// User authorized injection tests in E:\Other\Game on 2026-12-16. No driver, no hiding.
// Usage:
//   NativeAgentInjector.exe ping <rendererPid> <dllPath>
//   NativeAgentInjector.exe read32 <rendererPid> <dllPath> <0xaddress>
//   NativeAgentInjector.exe roundtrip-smi32 <rendererPid> <dllPath> <0xaddress> <oldGameValue> <newGameValue>
namespace GTBox.Experimental.NativeAgentInjector;

internal static class Program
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
    private const uint AgentMagic = 0x47544241; // GTBA
    private const uint CmdPing = 0, CmdRead32 = 1, CmdTransactionSmi32 = 2;

    private static int Main(string[] args)
    {
        if (args.Length < 3)
        {
            Console.Error.WriteLine("用法: NativeAgentInjector.exe ping|read32|roundtrip-smi32 <pid> <dllPath> [args...]");
            return 2;
        }
        var mode = args[0].ToLowerInvariant();
        if (!int.TryParse(args[1], out var pid)) { Console.Error.WriteLine("pid 无效"); return 2; }
        var dllPath = Path.GetFullPath(args[2]);
        if (!File.Exists(dllPath)) { Console.Error.WriteLine("DLL 不存在: " + dllPath); return 2; }

        long? address = null;
        int oldGame = 0, newGame = 0;
        if (mode == "read32")
        {
            if (args.Length < 4 || !TryParseAddress(args[3], out var a)) { Console.Error.WriteLine("read32 需要地址"); return 2; }
            address = a;
        }
        else if (mode == "roundtrip-smi32")
        {
            if (args.Length < 6 || !TryParseAddress(args[3], out var a)
                || !int.TryParse(args[4], out oldGame) || !int.TryParse(args[5], out newGame))
            { Console.Error.WriteLine("roundtrip-smi32 需要 <0xaddress> <oldGameValue> <newGameValue>"); return 2; }
            address = a;
        }
        else if (mode != "ping") { Console.Error.WriteLine("未知模式: " + mode); return 2; }

        var access = ProcessCreateThread | ProcessQueryInformation | ProcessVmOperation | ProcessVmRead | ProcessVmWrite;
        var h = OpenProcess(access, false, pid);
        if (h == IntPtr.Zero) { Console.Error.WriteLine($"OpenProcess 失败 Win32Error={Marshal.GetLastWin32Error()}"); return 3; }
        IntPtr remoteDllPath = IntPtr.Zero, remoteReq = IntPtr.Zero;
        var loaded = false;
        var unloadDone = false;
        uint moduleBase = 0;
        long freeAddr = 0;
        var dllName = Path.GetFileName(dllPath);
        try
        {
            var path = new StringBuilder(2048); var plen = (uint)path.Capacity;
            var pathOk = QueryFullProcessImageNameW(h, 0, path, ref plen);
            IsWow64Process(h, out var wow64);
            Console.WriteLine($"PID={pid} ExePath={(pathOk ? path.ToString() : "(unavailable)")} IsWow64={wow64}");
            if (!wow64) { Console.Error.WriteLine("本实验 agent 是 32 位 DLL，目标必须为 WOW64 32 位进程。"); return 3; }
            Console.WriteLine("Access=CREATE_THREAD|QUERY_INFORMATION|VM_OPERATION|VM_READ|VM_WRITE");

            var before = GetModuleNames(h);
            Console.WriteLine($"ModulesBefore={before.Count} AgentLoadedBefore={before.Any(x => x.Name.Equals(dllName, StringComparison.OrdinalIgnoreCase))}");

            var kernel32 = before.FirstOrDefault(x => x.Name.Equals("kernel32.dll", StringComparison.OrdinalIgnoreCase) && x.Base <= 0xFFFFFFFFL);
            if (kernel32.Name is null) { Console.Error.WriteLine("未找到 32 位 kernel32 模块"); return 3; }
            var sysWowKernel = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "SysWOW64", "kernel32.dll");
            var loadRva = PeExport.GetExportRva(sysWowKernel, "LoadLibraryW");
            var freeRva = PeExport.GetExportRva(sysWowKernel, "FreeLibrary");
            freeAddr = kernel32.Base + (long)freeRva;
            Console.WriteLine($"Kernel32Base=0x{kernel32.Base:X} LoadLibraryWRva=0x{loadRva:X} FreeLibraryRva=0x{freeRva:X}");
            var agentRva = PeExport.GetExportRva(dllPath, "GTBoxAgentProcess");
            Console.WriteLine($"AgentExportRva=0x{agentRva:X}");

            var dllBytes = Encoding.Unicode.GetBytes(dllPath + "\0");
            remoteDllPath = VirtualAllocEx(h, IntPtr.Zero, (nuint)dllBytes.Length, MemCommit | MemReserve, PageReadWrite);
            if (remoteDllPath == IntPtr.Zero) { Console.Error.WriteLine("VirtualAllocEx(path) 失败"); return 3; }
            if (!WriteProcessMemory(h, remoteDllPath, dllBytes, (nuint)dllBytes.Length, out var bw)) { Console.Error.WriteLine("WriteProcessMemory(path) 失败"); return 3; }

            var loadThread = CreateRemoteThread(h, IntPtr.Zero, UIntPtr.Zero,
                (IntPtr)(kernel32.Base + (long)loadRva), remoteDllPath, 0, out _);
            if (loadThread == IntPtr.Zero) { Console.Error.WriteLine($"CreateRemoteThread(LoadLibraryW) 失败 Win32Error={Marshal.GetLastWin32Error()}"); return 4; }
            if (!WaitAndGetExit(loadThread, out var loadedHandle))
            {
                CloseHandle(loadThread);
                Console.Error.WriteLine("LoadLibraryW 远程线程超时/失败");
                return 4;
            }
            CloseHandle(loadThread);
            if (loadedHandle == 0) { Console.Error.WriteLine("LoadLibraryW 返回 0（远程加载失败）"); return 4; }
            loaded = true;
            moduleBase = loadedHandle;
            Console.WriteLine($"AgentLoaded Handle=0x{moduleBase:X}");
            var afterLoad = GetModuleNames(h);
            Console.WriteLine($"ModulesAfterLoad={afterLoad.Count} AgentLoadedAfterLoad={afterLoad.Any(x => x.Name.Equals(dllName, StringComparison.OrdinalIgnoreCase))}");

            remoteReq = VirtualAllocEx(h, IntPtr.Zero, (nuint)36, MemCommit | MemReserve, PageReadWrite);
            if (remoteReq == IntPtr.Zero) { Console.Error.WriteLine("VirtualAllocEx(req) 失败"); return 4; }
            var agentAddr = (IntPtr)(moduleBase + agentRva);

            var ping = CallAgent(h, agentAddr, remoteReq, CmdPing, 0, 0, 0);
            Console.WriteLine($"AgentPing Exit={ping.Exit} Result=0x{ping.Result:X8} Result2(pid)={ping.Result2}");
            if (ping.Exit != 0 || ping.Result != 0x47544258) { Console.Error.WriteLine("AgentPing 失败"); return 5; }

            if (mode == "ping") { var rc = FinishUnload(h, pid, freeAddr, moduleBase, dllName, out _); unloadDone = true; return rc; }

            var addr = address!.Value;
            var read0 = CallAgent(h, agentAddr, remoteReq, CmdRead32, addr, 0, 0);
            Console.WriteLine($"AgentReadBefore Exit={read0.Exit} Raw=0x{read0.Result:X8} ({read0.Result})");

            if (mode == "read32") { var rc = FinishUnload(h, pid, freeAddr, moduleBase, dllName, out _); unloadDone = true; return rc; }

            var oldRaw = unchecked((uint)(oldGame << 1));
            var newRaw = unchecked((uint)(newGame << 1));
            if (read0.Exit != 0 || read0.Result != oldRaw) { Console.Error.WriteLine($"旧值不匹配: expectedOldRaw=0x{oldRaw:X8} got=0x{read0.Result:X8}；拒绝写入"); return 5; }
            var tx = CallAgent(h, agentAddr, remoteReq, CmdTransactionSmi32, addr, oldRaw, newRaw);
            Console.WriteLine($"AgentWrite Exit={tx.Exit} Result=0x{tx.Result:X8} (newRaw=0x{newRaw:X8})");
            if (tx.Exit != 0 || tx.Result != newRaw) { Console.Error.WriteLine("AgentWrite 失败"); return 5; }
            var read1 = CallAgent(h, agentAddr, remoteReq, CmdRead32, addr, 0, 0);
            Console.WriteLine($"AgentReadAfterWrite Exit={read1.Exit} Raw=0x{read1.Result:X8}");
            var undo = CallAgent(h, agentAddr, remoteReq, CmdTransactionSmi32, addr, newRaw, oldRaw);
            Console.WriteLine($"AgentUndo Exit={undo.Exit} Result=0x{undo.Result:X8} (oldRaw=0x{oldRaw:X8})");
            if (undo.Exit != 0 || undo.Result != oldRaw) { Console.Error.WriteLine("AgentUndo 失败"); return 5; }
            var read2 = CallAgent(h, agentAddr, remoteReq, CmdRead32, addr, 0, 0);
            Console.WriteLine($"AgentReadAfterUndo Exit={read2.Exit} Raw=0x{read2.Result:X8}");
            if (read2.Exit != 0 || read2.Result != oldRaw) { Console.Error.WriteLine("Undo 读回不一致"); return 5; }
            Console.WriteLine($"AgentWriteUndoBody=OK GameOld={oldGame} GameNew={newGame}");

            var finalRc = FinishUnload(h, pid, freeAddr, moduleBase, dllName, out _);
            unloadDone = true;
            return finalRc;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Injector 异常: " + ex.Message);
            return 6;
        }
        finally
        {
            if (loaded && !unloadDone && freeAddr != 0)
            {
                try { FinishUnload(h, pid, freeAddr, moduleBase, dllName, out _); } catch { }
            }
            if (remoteReq != IntPtr.Zero) VirtualFreeEx(h, remoteReq, 0, MemRelease);
            if (remoteDllPath != IntPtr.Zero) VirtualFreeEx(h, remoteDllPath, 0, MemRelease);
            CloseHandle(h);
        }
    }

    private static int SafeThreadCount(int pid)
    {
        try
        {
            var snap = CreateToolhelp32Snapshot(0x00000004, 0); // TH32CS_SNAPTHREAD
            if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return -1;
            try
            {
                var entry = new ThreadEntry { dwSize = (uint)Marshal.SizeOf<ThreadEntry>() };
                var count = 0;
                if (Thread32First(snap, ref entry))
                {
                    do { if (entry.th32OwnerProcessID == (uint)pid) count++; } while (Thread32Next(snap, ref entry));
                }
                return count;
            }
            finally { CloseHandle(snap); }
        }
        catch { return -1; }
    }

    private static int FinishUnload(IntPtr h, int pid, long freeAddr, uint moduleBase, string dllName, out bool unloaded)
    {
        unloaded = false;
        var thread = CreateRemoteThread(h, IntPtr.Zero, UIntPtr.Zero, (IntPtr)freeAddr, (IntPtr)(long)moduleBase, 0, out _);
        if (thread == IntPtr.Zero) { Console.Error.WriteLine($"CreateRemoteThread(FreeLibrary) 失败 Win32Error={Marshal.GetLastWin32Error()}"); return 7; }
        if (!WaitAndGetExit(thread, out var exit))
        {
            CloseHandle(thread);
            Console.Error.WriteLine("FreeLibrary 远程线程超时/失败");
            return 7;
        }
        CloseHandle(thread);
        Console.WriteLine($"AgentUnload Exit={exit}");
        var after = GetModuleNames(h);
        var still = after.Any(x => x.Name.Equals(dllName, StringComparison.OrdinalIgnoreCase));
        Console.WriteLine($"ModulesAfterUnload={after.Count} AgentStillLoaded={still}");
        unloaded = exit != 0 && !still;
        if (!unloaded) { Console.Error.WriteLine("AgentUnload 未确认干净卸载"); return 7; }
        Console.WriteLine("AgentLifecycle=LOADED_CALLED_UNLOADED");
        return 0;
    }

    private static bool WaitAndGetExit(IntPtr thread, out uint exitCode)
    {
        exitCode = 0;
        var wait = WaitForSingleObject(thread, 8000);
        if (wait != WaitObject0) return false;
        return GetExitCodeThread(thread, out exitCode);
    }

    private readonly record struct AgentResult(int Exit, uint Result, uint Result2);

    private static AgentResult CallAgent(IntPtr h, IntPtr agentAddr, IntPtr remoteReq, uint command, long address, uint expected, uint newValue)
    {
        var buf = new byte[36];
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0), AgentMagic);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(4), command);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(8), unchecked((uint)address));
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(12), expected);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(16), newValue);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(32), 0x1234ABCD);
        if (!WriteProcessMemory(h, remoteReq, buf, (nuint)buf.Length, out _)) throw new InvalidOperationException("WriteProcessMemory(req) 失败");
        var thread = CreateRemoteThread(h, IntPtr.Zero, UIntPtr.Zero, agentAddr, remoteReq, 0, out _);
        if (thread == IntPtr.Zero) throw new InvalidOperationException("CreateRemoteThread(agent) 失败 Win32Error=" + Marshal.GetLastWin32Error());
        try
        {
            if (!WaitAndGetExit(thread, out var exit)) throw new InvalidOperationException("agent 远程线程超时");
            var outBuf = new byte[36];
            if (!ReadProcessMemory(h, remoteReq, outBuf, (nuint)outBuf.Length, out _)) throw new InvalidOperationException("ReadProcessMemory(result) 失败");
            var result = BinaryPrimitives.ReadUInt32LittleEndian(outBuf.AsSpan(20));
            var result2 = BinaryPrimitives.ReadUInt32LittleEndian(outBuf.AsSpan(24));
            return new AgentResult(unchecked((int)exit), result, result2);
        }
        finally { CloseHandle(thread); }
    }

    private static bool TryParseAddress(string s, out long value)
    {
        var t = s.Trim();
        if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) t = t[2..];
        return long.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value) && value > 0;
    }

    private readonly record struct ModuleEntry(string Name, long Base);

    private static List<ModuleEntry> GetModuleNames(IntPtr h)
    {
        var list = new List<ModuleEntry>();
        var mods = new IntPtr[2048];
        if (!EnumProcessModulesEx(h, mods, (uint)(mods.Length * IntPtr.Size), out var needed, 0x03)) return list;
        var count = Math.Min((int)(needed / (uint)IntPtr.Size), mods.Length);
        for (var i = 0; i < count; i++)
        {
            var sb = new StringBuilder(1024);
            if (GetModuleFileNameExW(h, mods[i], sb, (uint)sb.Capacity) == 0) continue;
            var baseAddr = 0L;
            if (GetModuleInformation(h, mods[i], out var info, (uint)Marshal.SizeOf<ModuleInfo>())) baseAddr = info.lpBaseOfDll.ToInt64();
            list.Add(new ModuleEntry(Path.GetFileName(sb.ToString()), baseAddr));
        }
        return list;
    }

    [StructLayout(LayoutKind.Sequential)] private struct ModuleInfo { public IntPtr lpBaseOfDll; public uint SizeOfImage; public IntPtr EntryPoint; }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWow64Process(IntPtr h, [MarshalAs(UnmanagedType.Bool)] out bool wow64);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageNameW(IntPtr h, uint flags, StringBuilder path, ref uint size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr VirtualAllocEx(IntPtr h, IntPtr addr, nuint size, uint type, uint protect);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool VirtualFreeEx(IntPtr h, IntPtr addr, nuint size, uint freeType);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool WriteProcessMemory(IntPtr h, IntPtr addr, byte[] buf, nuint size, out nuint written);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ReadProcessMemory(IntPtr h, IntPtr addr, byte[] buf, nuint size, out nuint read);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateRemoteThread(IntPtr h, IntPtr attrs, UIntPtr stack, IntPtr start, IntPtr param, uint flags, out uint tid);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetExitCodeThread(IntPtr h, out uint exitCode);
    [DllImport("psapi.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool EnumProcessModulesEx(IntPtr h, [Out] IntPtr[] mods, uint cb, out uint needed, uint filter);
    [DllImport("psapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern uint GetModuleFileNameExW(IntPtr h, IntPtr module, StringBuilder filename, uint size);
    [DllImport("psapi.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetModuleInformation(IntPtr h, IntPtr module, out ModuleInfo info, uint cb);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool Thread32First(IntPtr snap, ref ThreadEntry entry);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool Thread32Next(IntPtr snap, ref ThreadEntry entry);
    [StructLayout(LayoutKind.Sequential)] private struct ThreadEntry { public uint dwSize; public uint cntUsage; public uint th32ThreadID; public uint th32OwnerProcessID; public int tpBasePri; public int tpDeltaPri; public uint dwFlags; }
}

internal static class PeExport
{
    public static uint GetExportRva(string filePath, string exportName)
    {
        var b = File.ReadAllBytes(filePath);
        int eLfanew = BitConverter.ToInt32(b, 0x3C);
        if (BitConverter.ToUInt32(b, eLfanew) != 0x00004550) throw new InvalidDataException("不是 PE 文件: " + filePath);
        var coff = eLfanew + 4;
        int numSections = BitConverter.ToUInt16(b, coff + 2);
        int sizeOptional = BitConverter.ToUInt16(b, coff + 16);
        int optional = coff + 20;
        int magic = BitConverter.ToUInt16(b, optional);
        int dataDir = optional + (magic == 0x20B ? 112 : 96);
        uint exportRva = BitConverter.ToUInt32(b, dataDir);
        if (exportRva == 0) throw new InvalidDataException("无导出表: " + filePath);
        int secTable = optional + sizeOptional;
        long RvaToOffset(uint rva)
        {
            for (var i = 0; i < numSections; i++)
            {
                var s = secTable + i * 40;
                var va = BitConverter.ToUInt32(b, s + 12);
                var vs = BitConverter.ToUInt32(b, s + 8);
                var rawSize = BitConverter.ToUInt32(b, s + 16);
                var rawPtr = BitConverter.ToUInt32(b, s + 20);
                if (rva >= va && rva < va + Math.Max(vs, rawSize)) return rawPtr + (rva - va);
            }
            throw new InvalidDataException($"RVA 0x{rva:X} 不在节中");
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
        throw new InvalidDataException($"导出 {exportName} 未找到: {filePath}");
    }
}
