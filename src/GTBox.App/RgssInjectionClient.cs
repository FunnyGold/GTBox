using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using GTBox.Core;

namespace GTBox.App;

/// <summary>
/// P2-5 B 注入桥（RGSS VX Ace）：把内嵌的 32 位探针 DLL 通过 LoadLibraryW 远程线程加载到 Game.exe，
/// 再以 GTBoxRgssRun(stdcall 单参数) 让 RGSSEval 在目标主线程执行 Ruby。
/// 不使用 Scripts.gtbox.rvdata2 / Game.ini 补丁；仅用于用户授权的离线单机样本。
/// </summary>
internal sealed class RgssInjectionClient : IDisposable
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
    private const uint StillActive = 0x102;
    private const uint AuthMagic = 0x47545541; // 'AUTG' 小端，与探针 AUTH_MAGIC 一致

    private IntPtr _hProcess;
    private IntPtr _exportAddr;        // 认证执行入口 GTBoxRgssRunAuth
    private IntPtr _disableAddr;       // 软禁用入口 GTBoxRgssDisable（不远程 FreeLibrary）
    private byte[]? _sessionKey;       // 32B 随机会话密钥（仅宿主与探针内存持有）
    private bool _disposed;
    private static readonly Lazy<string> ProbeVersionLazy = new(() =>
    {
        try
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("GTBoxRgssProbe32.dll");
            if (s is null) return "";
            var bytes = new byte[s.Length];
            s.ReadExactly(bytes);
            return Convert.ToHexString(SHA256.HashData(bytes))[..12].ToLowerInvariant();
        }
        catch { return ""; }
    });
    public static string ProbeVersion => ProbeVersionLazy.Value;
    // 探针只有一个全局脚本缓冲并临时子类化窗口；把远程 Eval 串行化，避免状态轮询/按钮动作/地图hook 并发互踩。
    private readonly object _evalLock = new();

    public bool Loaded => _hProcess != IntPtr.Zero && _exportAddr != IntPtr.Zero && _sessionKey is { Length: 32 };
    public bool AuthEnabled => Loaded;
    public string SessionId { get; } = "";

    private RgssInjectionClient(IntPtr hProcess, IntPtr exportAddr, IntPtr disableAddr, byte[] sessionKey, string sessionId)
    {
        _hProcess = hProcess;
        _exportAddr = exportAddr;
        _disableAddr = disableAddr;
        _sessionKey = sessionKey;
        SessionId = sessionId;
    }

    public static RgssInjectionClient? TryAttach(Process process)
    {
        var access = ProcessCreateThread | ProcessQueryInformation | ProcessVmOperation | ProcessVmRead | ProcessVmWrite;
        var h = OpenProcess(access, false, process.Id);
        if (h == IntPtr.Zero) return null;
        IntPtr remoteDllPath = IntPtr.Zero;
        try
        {
            if (!IsWow64Process(h, out var wow64) || !wow64) { CloseHandle(h); return null; }
            var dllPath = ExtractProbeDll();
            var before = GetModules(h);
            var kernel32 = before.FirstOrDefault(x => x.Name.Equals("kernel32.dll", StringComparison.OrdinalIgnoreCase) && x.Base > 0 && x.Base <= 0xFFFFFFFFL);
            if (kernel32.Name is null) { CloseHandle(h); return null; }
            var sysWowKernel = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "SysWOW64", "kernel32.dll");
            var loadRva = PeExportRva(sysWowKernel, "LoadLibraryW");
            var dllBytes = Encoding.Unicode.GetBytes(dllPath + "\0");
            remoteDllPath = VirtualAllocEx(h, IntPtr.Zero, (nuint)dllBytes.Length, MemCommit | MemReserve, PageReadWrite);
            if (remoteDllPath == IntPtr.Zero) { CloseHandle(h); return null; }
            if (!WriteProcessMemory(h, remoteDllPath, dllBytes, (nuint)dllBytes.Length, out _)) { CloseHandle(h); return null; }
            var loadThread = CreateRemoteThread(h, IntPtr.Zero, UIntPtr.Zero, (IntPtr)(kernel32.Base + (long)loadRva), remoteDllPath, 0, out _);
            if (loadThread == IntPtr.Zero) { CloseHandle(h); return null; }
            try
            {
                if (WaitForSingleObject(loadThread, 8000) != WaitObject0 || !GetExitCodeThread(loadThread, out var moduleBase) || moduleBase == 0)
                {
                    CloseHandle(h); return null;
                }
                // T2 HMAC 认证会话：32B 随机密钥 -> 远程 GTBoxRgssAuthInit（一次性锁定）-> 后续 Eval 一律走 GTBoxRgssRunAuth。
                // 若认证初始化失败，拒绝回退到未认证旧入口（关闭句柄并返回 null）。
                var authInitRva = PeExportRva(dllPath, "GTBoxRgssAuthInit");
                var authRunRva = PeExportRva(dllPath, "GTBoxRgssRunAuth");
                var disableRva = PeExportRva(dllPath, "GTBoxRgssDisable");
                var key = RandomNumberGenerator.GetBytes(32);
                var sid = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
                IntPtr remoteKey = IntPtr.Zero;
                try
                {
                    remoteKey = VirtualAllocEx(h, IntPtr.Zero, (nuint)key.Length, MemCommit | MemReserve, PageReadWrite);
                    if (remoteKey == IntPtr.Zero) { CloseHandle(h); return null; }
                    if (!WriteProcessMemory(h, remoteKey, key, (nuint)key.Length, out _)) { CloseHandle(h); return null; }
                    var initThread = CreateRemoteThread(h, IntPtr.Zero, UIntPtr.Zero, (IntPtr)((long)moduleBase + authInitRva), remoteKey, 0, out _);
                    if (initThread == IntPtr.Zero) { CloseHandle(h); return null; }
                    try
                    {
                        uint initCode = 0;
                        if (WaitForSingleObject(initThread, 8000) != WaitObject0 || !GetExitCodeThread(initThread, out initCode) || initCode != 0)
                        {
                            Log.Warn($"RGSS 探针认证会话初始化失败（code=0x{initCode:X}）；拒绝使用未认证旧入口");
                            CloseHandle(h); return null;
                        }
                    }
                    finally { CloseHandle(initThread); }
                    RgssAudit.Write("attach", sid, "auto:attach", result: "ok", probeVersion: ProbeVersion, pid: process.Id);
                    return new RgssInjectionClient(h, (IntPtr)((long)moduleBase + authRunRva), (IntPtr)((long)moduleBase + disableRva), key, sid);
                }
                finally
                {
                    if (remoteKey != IntPtr.Zero) { try { VirtualFreeEx(h, remoteKey, 0, MemRelease); } catch { } }
                }
            }
            finally { CloseHandle(loadThread); }
        }
        catch
        {
            try { CloseHandle(h); } catch { }
            return null;
        }
        finally
        {
            if (remoteDllPath != IntPtr.Zero) { try { VirtualFreeEx(h, remoteDllPath, 0, MemRelease); } catch { } }
        }
    }

    public static RgssInjectionClient? TryAttachByGameWindow(IntPtr gameHwnd, Process fallback)
    {
        try
        {
            uint pid = 0;
            GetWindowThreadProcessId(gameHwnd, out pid);
            if (pid != 0)
            {
                var real = Process.GetProcessById((int)pid);
                return TryAttach(real);
            }
        }
        catch { }
        return TryAttach(fallback);
    }

    /// <summary>认证执行 Ruby：HMAC-SHA256(会话密钥, script UTF-8) → GTBoxRgssRunAuth → RGSSEval；返回 RGSSEval 返回码（0=成功；-2011/-2012 等=认证失败）。</summary>
    public int Eval(string ruby)
    {
        lock (_evalLock)
        {
            if (_disposed || !Loaded || _sessionKey is null) return -1100;
            var scriptBytes = Encoding.UTF8.GetBytes(ruby + "\0");
            var plain = Encoding.UTF8.GetBytes(ruby);
            var mac = HMACSHA256.HashData(_sessionKey, plain);
            var macBytes = Encoding.ASCII.GetBytes(Convert.ToHexString(mac).ToLowerInvariant()); // 64 ASCII
            const int reqSize = 16; // Magic(4) + ScriptPtr(4) + MacPtr(4) + MacLen(4)
            var total = scriptBytes.Length + macBytes.Length + reqSize;
            var remote = VirtualAllocEx(_hProcess, IntPtr.Zero, (nuint)total, MemCommit | MemReserve, PageReadWrite);
            if (remote == IntPtr.Zero) return -1101;
            try
            {
                var block = new byte[total];
                Buffer.BlockCopy(scriptBytes, 0, block, 0, scriptBytes.Length);
                Buffer.BlockCopy(macBytes, 0, block, scriptBytes.Length, macBytes.Length);
                var reqOff = scriptBytes.Length + macBytes.Length;
                BitConverter.TryWriteBytes(block.AsSpan(reqOff, 4), AuthMagic);
                BitConverter.TryWriteBytes(block.AsSpan(reqOff + 4, 4), (uint)(long)remote);
                BitConverter.TryWriteBytes(block.AsSpan(reqOff + 8, 4), (uint)((long)remote + scriptBytes.Length));
                BitConverter.TryWriteBytes(block.AsSpan(reqOff + 12, 4), 64);
                if (!WriteProcessMemory(_hProcess, remote, block, (nuint)block.Length, out _)) return -1102;
                var thread = CreateRemoteThread(_hProcess, IntPtr.Zero, UIntPtr.Zero, _exportAddr, (IntPtr)((long)remote + reqOff), 0, out _);
                if (thread == IntPtr.Zero) return -1103;
                try
                {
                    var wait = WaitForSingleObject(thread, 8000);
                    if (wait != WaitObject0 || !GetExitCodeThread(thread, out var exitCode)) return -1104;
                    return unchecked((int)exitCode);
                }
                finally { CloseHandle(thread); }
            }
            finally { VirtualFreeEx(_hProcess, remote, 0, MemRelease); }
        }
    }

    internal static string ExtractProbeDll()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("GTBoxRgssProbe32.dll")
                      ?? throw new InvalidOperationException("内嵌 RGSS 注入探针缺失");
        var bytes = new byte[s.Length];
        s.ReadExactly(bytes);
        var hashBytes = SHA256.HashData(bytes);
        var hash = Convert.ToHexString(hashBytes)[..12];
        var path = Path.Combine(AppPaths.DataDir, "tmp", $"GTBoxRgssProbe32-{hash}.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // 复用已有临时探针前校验内容哈希；旧版/被篡改/截断文件会被覆盖，避免加载过期探针。
        var needWrite = true;
        try
        {
            if (File.Exists(path))
            {
                var existing = File.ReadAllBytes(path);
                needWrite = existing.Length != bytes.Length || !SHA256.HashData(existing).AsSpan().SequenceEqual(hashBytes);
            }
        }
        catch { needWrite = true; }
        if (needWrite) File.WriteAllBytes(path, bytes);
        return path;
    }

    internal readonly record struct ModuleEntry(string Name, long Base);

    internal static List<ModuleEntry> GetModules(IntPtr h)
    {
        var list = new List<ModuleEntry>();
        var mods = new IntPtr[2048];
        if (!EnumProcessModulesEx(h, mods, (uint)(mods.Length * IntPtr.Size), out var needed, 0x03)) return list;
        var count = Math.Min((int)(needed / (uint)IntPtr.Size), mods.Length);
        for (var i = 0; i < count; i++)
        {
            var sb = new StringBuilder(1024);
            if (GetModuleFileNameExW(h, mods[i], sb, (uint)sb.Capacity) == 0) continue;
            if (GetModuleInformation(h, mods[i], out var info, (uint)Marshal.SizeOf<ModuleInfo>()))
                list.Add(new ModuleEntry(Path.GetFileName(sb.ToString()), info.lpBaseOfDll.ToInt64()));
        }
        return list;
    }

    internal static uint PeExportRva(string filePath, string exportName)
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

    /// <summary>
    /// 关闭注入桥（软卸载边界）：先 best-effort 调用探针 GTBoxRgssDisable（清零探针会话密钥并使后续 Init/RunAuth/Run 一律拒绝），
    /// 再清零托管会话密钥、关闭句柄。探针 DLL / Ruby aliases 仍驻留到游戏进程退出；不调用远程 FreeLibrary（风险高）。
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var h = _hProcess;
        if (h != IntPtr.Zero)
        {
            if (_disableAddr != IntPtr.Zero)
            {
                try
                {
                    // 始终先尝试软禁用（目标退出瞬间可能仍短暂可调用探针；不能因退出码提前跳过）。
                    var th = CreateRemoteThread(h, IntPtr.Zero, UIntPtr.Zero, _disableAddr, IntPtr.Zero, 0, out _);
                    if (th == IntPtr.Zero)
                    {
                        uint state = 0;
                        if (GetExitCodeProcess(h, out state) && state != StillActive)
                        {
                            Log.Info("RGSS 探针软禁用跳过：目标进程已退出（探针随进程消失）");
                            RgssAudit.Write("disable_skip", SessionId, "auto:dispose", result: "target_exited", probeVersion: ProbeVersion);
                        }
                        else
                        {
                            Log.Warn("RGSS 探针软禁用线程创建失败；已关闭客户端句柄（探针可能驻留至游戏退出）");
                            RgssAudit.Write("disable_fail", SessionId, "auto:dispose", result: "thread_create_failed", probeVersion: ProbeVersion);
                        }
                    }
                    else
                    {
                        try
                        {
                            uint code = 0;
                            var wait = WaitForSingleObject(th, 2000);
                            if (wait != WaitObject0 || !GetExitCodeThread(th, out code) || code != 0)
                            {
                                uint state = 0;
                                if (GetExitCodeProcess(h, out state) && state != StillActive)
                                {
                                    Log.Info("RGSS 探针软禁用跳过：目标进程已退出（探针随进程消失）");
                                    RgssAudit.Write("disable_skip", SessionId, "auto:dispose", result: "target_exited", probeVersion: ProbeVersion);
                                }
                                else
                                {
                                    Log.Warn($"RGSS 探针软禁用未确认完成（timeout/exit=0x{code:X}）；已关闭客户端句柄（探针可能驻留至游戏退出）");
                                    RgssAudit.Write("disable_fail", SessionId, "auto:dispose", result: "timeout_or_exit", probeVersion: ProbeVersion, note: $"exit=0x{code:X}");
                                }
                            }
                            else
                            {
                                Log.Info("RGSS 探针已软禁用（AuthDisabled/密钥清零；DLL 驻留至游戏退出）");
                                RgssAudit.Write("disable", SessionId, "auto:dispose", result: "ok", probeVersion: ProbeVersion);
                            }
                        }
                        finally { CloseHandle(th); }
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn("RGSS 探针软禁用异常：" + ex.Message);
                    RgssAudit.Write("disable_fail", SessionId, "auto:dispose", result: "exception", probeVersion: ProbeVersion, note: ex.Message);
                }
            }
            try { CloseHandle(h); } catch { }
            _hProcess = IntPtr.Zero;
        }
        _exportAddr = IntPtr.Zero;
        _disableAddr = IntPtr.Zero;
        if (_sessionKey is not null)
        {
            CryptographicOperations.ZeroMemory(_sessionKey);
            _sessionKey = null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ModuleInfo { public IntPtr lpBaseOfDll; public uint SizeOfImage; public IntPtr EntryPoint; }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWow64Process(IntPtr h, [MarshalAs(UnmanagedType.Bool)] out bool wow64);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr VirtualAllocEx(IntPtr h, IntPtr addr, nuint size, uint type, uint protect);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool VirtualFreeEx(IntPtr h, IntPtr addr, nuint size, uint freeType);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool WriteProcessMemory(IntPtr h, IntPtr addr, byte[] buf, nuint size, out nuint written);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateRemoteThread(IntPtr h, IntPtr attrs, UIntPtr stack, IntPtr start, IntPtr param, uint flags, out uint tid);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetExitCodeThread(IntPtr h, out uint exitCode);
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetExitCodeProcess(IntPtr h, out uint exitCode);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("psapi.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool EnumProcessModulesEx(IntPtr h, [Out] IntPtr[] mods, uint cb, out uint needed, uint filter);
    [DllImport("psapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern uint GetModuleFileNameExW(IntPtr h, IntPtr module, StringBuilder filename, uint size);
    [DllImport("psapi.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetModuleInformation(IntPtr h, IntPtr module, out ModuleInfo info, uint cb);
}
