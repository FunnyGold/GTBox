using System.Collections;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace GTBox.Core.Launching;

/// <summary>目标 PE 的进程位数（仅支持 x86 / x64）。</summary>
public enum OwnLocaleTargetArch
{
    Unsupported = 0,
    X86 = 1,
    X64 = 2,
}

/// <summary>
/// GTBox 自研日区启动（暂名 GTBox.Locale）的启动参数。
/// 只使用 GTBox 自己的 Hook DLL（x64/x86 各一份）与 Windows 自带 API，不调用任何第三方区域启动器。
/// </summary>
public sealed class OwnLocaleLaunchOptions
{
    /// <summary>要启动的 PE 可执行文件（.exe）完整路径。</summary>
    public string ExecutablePath { get; set; } = "";

    /// <summary>原样传给目标进程的命令行参数（不含可执行文件本身）。</summary>
    public string? Arguments { get; set; }

    /// <summary>目标进程工作目录；省略时用可执行文件所在目录。</summary>
    public string? WorkingDirectory { get; set; }

    /// <summary>
    /// 存放 gtbox_locale_hook.dll 的根目录（其下应有 x64\ 与 x86\ 子目录）。
    /// 省略时默认 &lt;AppContext.BaseDirectory&gt;\own-locale。Hook DLL 已静态链接 libunwind，不需要额外运行时 DLL。
    /// </summary>
    public string? HookDirectory { get; set; }

    /// <summary>回执 JSON 写入目录；省略时使用 %TEMP%\GTBox\own-locale\receipts。</summary>
    public string? ReceiptDirectory { get; set; }

    /// <summary>等待进程内回执的超时时间。</summary>
    public TimeSpan ReceiptTimeout { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>等待目标加载器就绪（kernel32 可见）以及远程 LoadLibrary 线程完成注入的超时时间。</summary>
    public TimeSpan InjectionTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>是否继承当前进程环境变量。默认 true。</summary>
    public bool InheritEnvironment { get; set; } = true;

    /// <summary>
    /// 可选：直接指定要注入的 payload DLL（绝对路径）。省略时按 HookDirectory\{x64,x86}\gtbox_locale_hook.dll 选择。
    /// 用于 G1 通用早期注入（任意 payload），不改变 locale 默认行为。
    /// </summary>
    public string? HookDllPath { get; set; }

    /// <summary>
    /// true 时跳过 locale 回执文件校验：以 LoadLibraryW 返回非零模块基址 + 入口放行作为成功（通用 payload/G1）。
    /// 默认 false：保持原 OwnLocale locale 回执校验行为。
    /// </summary>
    public bool SkipReceipt { get; set; }

    /// <summary>追加/覆盖的环境变量（例如游戏所需的区域无关变量）。</summary>
    public IDictionary<string, string>? EnvironmentOverrides { get; set; }

    /// <summary>失败（含回执超时）时是否终止刚创建的目标进程，避免留下未注入的半启动进程。默认 true。</summary>
    public bool TerminateOnFailure { get; set; } = true;

    /// <summary>回执中若有个别 Hook 安装失败，是否视为整个启动失败。默认 true（不把部分生效当成功）。</summary>
    public bool RequireAllHooks { get; set; } = true;

    /// <summary>可选：指定回执令牌（仅测试用）；省略时随机生成。</summary>
    public string? Token { get; set; }

    /// <summary>可选：指定回执文件完整路径（仅测试用）；省略时按令牌生成。</summary>
    public string? ReceiptPath { get; set; }
}

/// <summary>
/// 一次自研日区启动的结果。只有 <see cref="Success"/> 为 true 且 <see cref="Receipt"/> 已通过校验时，
/// 才能向用户显示“日区启动成功”；否则按 <see cref="Stage"/> / <see cref="Error"/> 明确报错。
/// </summary>
public sealed class OwnLocaleLaunchResult
{
    public bool Success { get; set; }
    /// <summary>成功时为 "ok"，失败时为失败阶段标识（如 CreateProcessFailed / InjectFailed / ReceiptTimeout …）。</summary>
    public string Stage { get; set; } = "";
    /// <summary>面向用户的简体中文错误说明；成功时为 null。</summary>
    public string? Error { get; set; }
    public int ProcessId { get; set; }
    public string? TargetArch { get; set; }
    public string? HookDllPath { get; set; }
    /// <summary>LoadLibraryW 返回的模块基址（通用 payload 模式下作为注入成功观测值）。</summary>
    public long ModuleBase { get; set; }
    /// <summary>远程 LoadLibraryW 线程 ID（0 表示未创建）。</summary>
    public uint InjectionThreadId { get; set; }
    /// <summary>是否使用了入口闸门（false = 托管降级路径或未建立闸门）。</summary>
    public bool UsedEntryGate { get; set; }
    /// <summary>是否跳过 locale 回执校验（通用 payload 模式）。</summary>
    public bool ReceiptSkipped { get; set; }
    public string? ReceiptPath { get; set; }
    public OwnLocaleReceipt? Receipt { get; set; }
    public string? WorkingDirectory { get; set; }
}

/// <summary>
/// GTBox 自研日区启动器（独立实现）：
/// <list type="number">
/// <item>CreateProcess(CREATE_SUSPENDED) 创建挂起进程（此时内核态只映射了 ntdll，kernel32 尚未加载）；</item>
/// <item>对普通原生目标：从 PEB 读主模块基址，在入口点写入 14 字节(x64)/5 字节(x86) 跳转，落到我们自己的“入口闸门”桩；</item>
/// <item>恢复主线程：Windows 加载器先完成初始化（kernel32/kernelbase 等加载完毕），随后进入闸门自旋，<b>原始入口点尚未执行</b>；</item>
/// <item>此时用远程 LoadLibraryW 注入与目标位数匹配的 gtbox_locale_hook.dll，Hook 在 DllMain 中安装；</item>
/// <item>等待并严格校验目标进程内回执（令牌、PID、架构、Hook 数量/失败列表、关键实测值）；</item>
/// <item>校验通过后放行闸门：桩恢复入口点原始字节并跳回原始入口点；失败则终止进程并返回明确错误。</item>
/// </list>
/// 托管目标：.NET 8 apphost 是普通原生 exe（不导入 mscoree.dll）→ 仍走入口闸门，可靠。
/// .NET Framework（mscoree.dll 入口桩）与 AddressOfEntryPoint=0 的 IL-only 映像：加载器不按普通入口调用桩，
/// 入口闸门无效 → 走“加载器就绪后立即注入”的降级路径（无闸门可放行，回执通过即成功）。该路径与 CLR 启动竞态，
/// 本机用 .NET Framework 4.8 x86/x64 探针实测通过，但属于实验性支持，不保证在所有托管程序上抢赢。
/// 已知边界：TLS 回调在入口点之前执行，不受闸门覆盖；加壳/反调试/自校验入口的程序不在已实测范围内。
/// </summary>
public static class OwnLocaleLauncher
{
    public const string ReceiptEnvName = "GTBOX_OWN_LOCALE_RECEIPT";
    public const string TokenEnvName = "GTBOX_OWN_LOCALE_TOKEN";
    public const string WorkDirEnvName = "GTBOX_OWN_LOCALE_WORKDIR";
    public const string HookVersion = "0.1.0";

    private const uint CREATE_SUSPENDED = 0x00000004;
    private const uint CREATE_UNICODE_ENVIRONMENT = 0x00000400;
    private const uint MEM_COMMIT = 0x1000;
    private const uint MEM_RESERVE = 0x2000;
    private const uint PAGE_READWRITE = 0x04;
    private const uint PAGE_EXECUTE_READWRITE = 0x40;
    private const uint WAIT_OBJECT_0 = 0x00000000;
    private const uint WAIT_TIMEOUT = 0x00000102;

    // ------------------------------------------------------------ 构建入口

    /// <summary>启动目标并等待其进程内回执。方法同步阻塞，最长约 InjectionTimeout + ReceiptTimeout。</summary>
    public static OwnLocaleLaunchResult Launch(OwnLocaleLaunchOptions options)
    {
        if (options is null) throw new ArgumentNullException(nameof(options));

        var result = new OwnLocaleLaunchResult();
        IntPtr envPtr = IntPtr.Zero;
        PROCESS_INFORMATION pi = default;
        bool succeeded = false;
        try
        {
            // ---- 1. 基本校验
            if (string.IsNullOrWhiteSpace(options.ExecutablePath))
                return Fail(result, "InvalidTarget", "未指定要启动的程序。");
            var exe = Path.GetFullPath(options.ExecutablePath.Trim());
            if (!File.Exists(exe))
                return Fail(result, "TargetNotFound", "找不到要启动的程序：" + exe);
            if (!OperatingSystem.IsWindows() || !Environment.Is64BitOperatingSystem)
                return Fail(result, "UnsupportedPlatform", "自研日区启动目前只支持 64 位 Windows（可同时拉起 x86 与 x64 目标）。");
            if (options.Arguments is not null && options.Arguments.Contains('\0'))
                return Fail(result, "InvalidArguments", "命令行参数包含非法的 NUL 字符。");

            // ---- 2. 目标位数（含 .NET AnyCPU 判定）
            var arch = DetectTargetArchitecture(exe, out var archDetail);
            bool wow64 = arch == OwnLocaleTargetArch.X86;
            result.TargetArch = arch == OwnLocaleTargetArch.X64 ? "x64" : wow64 ? "x86" : "unsupported";
            if (arch == OwnLocaleTargetArch.Unsupported)
                return Fail(result, "UnsupportedArchitecture", "不支持的目标程序位数：" + archDetail + "（目前仅支持 x86 / x64 原生或 .NET 程序）。");

            // ---- 3. 选择并检查自己的 Hook DLL
            var hookDir = string.IsNullOrWhiteSpace(options.HookDirectory)
                ? Path.Combine(AppContext.BaseDirectory, "own-locale")
                : Path.GetFullPath(options.HookDirectory.Trim());
            hookDir = hookDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var hookDll = !string.IsNullOrWhiteSpace(options.HookDllPath)
                ? Path.GetFullPath(options.HookDllPath!.Trim())
                : Path.Combine(hookDir, wow64 ? "x86" : "x64", "gtbox_locale_hook.dll");
            result.HookDllPath = hookDll;
            if (!File.Exists(hookDll))
                return Fail(result, "MissingHookDll", "找不到要注入的 DLL：" + hookDll);

            // ---- 4. 隔离的回执路径 / 令牌 / 工作目录
            var workDir = Path.GetFullPath(string.IsNullOrWhiteSpace(options.WorkingDirectory)
                ? (Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory)
                : options.WorkingDirectory!.Trim());
            if (!Directory.Exists(workDir))
                return Fail(result, "WorkingDirectoryNotFound", "工作目录不存在：" + workDir);
            result.WorkingDirectory = workDir;
            var token = string.IsNullOrWhiteSpace(options.Token) ? Guid.NewGuid().ToString("N") : options.Token!;
            string receiptPath;
            if (string.IsNullOrWhiteSpace(options.ReceiptPath))
            {
                var receiptDir = string.IsNullOrWhiteSpace(options.ReceiptDirectory)
                    ? Path.Combine(Path.GetTempPath(), "GTBox", "own-locale", "receipts")
                    : Path.GetFullPath(options.ReceiptDirectory!.Trim());
                Directory.CreateDirectory(receiptDir);
                receiptPath = Path.Combine(receiptDir, "receipt-" + token + ".json");
            }
            else
            {
                receiptPath = Path.GetFullPath(options.ReceiptPath!.Trim());
                var rd = Path.GetDirectoryName(receiptPath);
                if (!string.IsNullOrEmpty(rd)) Directory.CreateDirectory(rd);
            }
            result.ReceiptPath = receiptPath;
            if (File.Exists(receiptPath)) TryDelete(receiptPath);

            // ---- 5. CreateProcess(CREATE_SUSPENDED) + 自定义环境块
            envPtr = BuildEnvironmentBlock(options, hookDir, receiptPath, token, workDir);
            var cmd = new StringBuilder();
            cmd.Append('"').Append(exe).Append('"');
            if (!string.IsNullOrEmpty(options.Arguments))
            {
                cmd.Append(' ');
                cmd.Append(options.Arguments);
            }
            var si = new STARTUPINFOW();
            si.cb = Marshal.SizeOf<STARTUPINFOW>();
            if (!CreateProcessW(exe, cmd, IntPtr.Zero, IntPtr.Zero, false,
                    CREATE_SUSPENDED | CREATE_UNICODE_ENVIRONMENT, envPtr, workDir, ref si, out pi))
            {
                var err = Marshal.GetLastWin32Error();
                return Fail(result, "CreateProcessFailed", $"创建挂起进程失败（Win32 {err}：{new Win32Exception(err).Message}）。");
            }
            result.ProcessId = pi.dwProcessId;

            // ---- 6. 入口闸门：只依赖 PEB（此时 Ldr 尚未初始化，不能走模块列表）
            GateInfo? gate;
            IntPtr remotePath;
            try
            {
                // 注意：从 64 位进程查询 WOW64 目标时，ProcessBasicInformation 给的是 64 位 PEB；
                // x86 目标必须用 ProcessWow64Information(26) 取 32 位 PEB32（其 Ldr/ImageBase 才是 32 位布局）。
                ulong peb = wow64
                    ? QueryWow64Peb(pi.hProcess)
                    : (ulong)QueryProcessBasicInformation(pi.hProcess).PebBaseAddress.ToInt64();
                if (peb == 0) return Fail(result, "ResolveImageFailed", "目标 PEB 地址为空，无法定位入口点。");
                ulong imageBase = wow64 ? ReadU32(pi.hProcess, peb + 0x08) : ReadU64(pi.hProcess, peb + 0x10);
                if (imageBase == 0) return Fail(result, "ResolveImageFailed", "目标 PEB 中主模块基址为空。");
                gate = CreateEntryGate(pi.hProcess, wow64, imageBase);
                result.UsedEntryGate = gate is not null;
                var dllBytes = Encoding.Unicode.GetBytes(hookDll + "\0");
                remotePath = VirtualAllocEx(pi.hProcess, IntPtr.Zero, (nuint)dllBytes.Length, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
                if (remotePath == IntPtr.Zero)
                {
                    var err = Marshal.GetLastWin32Error();
                    return Fail(result, "InjectFailed", $"在目标进程分配 DLL 路径内存失败（Win32 {err}：{new Win32Exception(err).Message}）。");
                }
                if (!WriteProcessMemory(pi.hProcess, remotePath, dllBytes, (nuint)dllBytes.Length, out var written) || written != (nuint)dllBytes.Length)
                {
                    var err = Marshal.GetLastWin32Error();
                    return Fail(result, "InjectFailed", $"写入 Hook DLL 路径失败（Win32 {err}：{new Win32Exception(err).Message}）。");
                }
            }
            catch (Exception ex)
            {
                return Fail(result, "GateSetupFailed", "在目标入口点建立闸门失败：" + ex.Message);
            }

            // ---- 7. 恢复主线程：加载器完成初始化后进入闸门自旋（若设了闸门），原始入口点尚未执行
            if (ResumeThread(pi.hThread) == uint.MaxValue)
            {
                var err = Marshal.GetLastWin32Error();
                return Fail(result, "ResumeFailed", $"恢复目标主线程失败（Win32 {err}：{new Win32Exception(err).Message}）。");
            }

            // ---- 8. 等目标加载器就绪（模块列表里能看到 kernel32），再解析远程 LoadLibraryW
            var loadLibraryAddr = IntPtr.Zero;
            string? lastResolveError = null;
            var injSw = Stopwatch.StartNew();
            var injBudget = options.InjectionTimeout <= TimeSpan.Zero ? TimeSpan.FromSeconds(10) : options.InjectionTimeout;
            while (injSw.Elapsed < injBudget)
            {
                if (WaitForSingleObject(pi.hProcess, 0) == WAIT_OBJECT_0)
                {
                    GetExitCodeProcess(pi.hProcess, out var early);
                    return Fail(result, "TargetExitedBeforeHook", $"目标进程在 Hook 安装前已退出（退出码 0x{early:X8}）；入口闸门未生效或程序被提前终止。");
                }
                try
                {
                    loadLibraryAddr = ResolveRemoteLoadLibraryW(pi.hProcess, wow64);
                    break;
                }
                catch (Exception ex)
                {
                    lastResolveError = ex.Message;
                    Thread.Sleep(20);
                }
            }
            if (loadLibraryAddr == IntPtr.Zero)
                return Fail(result, "ResolveLoadLibraryFailed", $"等待目标加载器初始化超时：{lastResolveError}");

            // ---- 9. 远程 LoadLibraryW 注入 Hook DLL，等它返回
            var hRemote = CreateRemoteThread(pi.hProcess, IntPtr.Zero, 0, loadLibraryAddr, remotePath, 0, out var injectionThreadId);
            if (hRemote == IntPtr.Zero)
            {
                var err = Marshal.GetLastWin32Error();
                return Fail(result, "InjectFailed", $"创建远程加载线程失败（Win32 {err}：{new Win32Exception(err).Message}）。");
            }
            uint wait;
            uint exitCode = 0;
                try
                {
                    wait = WaitForSingleObject(hRemote, (uint)Math.Max(1, injBudget.TotalMilliseconds));
                    if (wait == WAIT_OBJECT_0) GetExitCodeThread(hRemote, out exitCode);
                }
            finally
            {
                CloseHandle(hRemote);
            }
            if (wait == WAIT_TIMEOUT)
                return Fail(result, "InjectTimeout", $"等待远程加载 Hook DLL 超时（{injBudget.TotalSeconds:0.#} 秒）；DLL 未确认加载。");
            if (exitCode == 0)
                return Fail(result, "InjectFailed", "目标进程 LoadLibraryW 返回 NULL：Hook DLL 未能加载（可能是位数不匹配、DllMain 拒绝加载或目标在加载完成前已退出）。");
            result.InjectionThreadId = injectionThreadId;
            result.ModuleBase = exitCode;

            // ---- 10. 等待并校验进程内回执（目标主线程此刻仍在闸门自旋，原始入口点尚未执行）
            if (!options.SkipReceipt)
            {
                var timeout = options.ReceiptTimeout <= TimeSpan.Zero ? TimeSpan.FromSeconds(15) : options.ReceiptTimeout;
                var sw = Stopwatch.StartNew();
                string? lastParseError = null;
                OwnLocaleReceipt? receipt = null;
                while (sw.Elapsed < timeout)
                {
                    if (File.Exists(receiptPath))
                    {
                        var json = TryReadAll(receiptPath);
                        if (json.Length > 0)
                        {
                            if (OwnLocaleReceipt.TryParse(json, out var parsed, out var perr) && parsed is not null)
                            {
                                receipt = parsed;
                                break;
                            }
                            lastParseError = perr;
                        }
                    }
                    if (WaitForSingleObject(pi.hProcess, 0) == WAIT_OBJECT_0)
                    {
                        var late = TryReadAll(receiptPath);
                        if (late.Length > 0 && OwnLocaleReceipt.TryParse(late, out var lateReceipt, out _) && lateReceipt is not null)
                        {
                            receipt = lateReceipt;
                            break;
                        }
                        GetExitCodeProcess(pi.hProcess, out var ec);
                        return Fail(result, "TargetExitedBeforeReceipt", $"目标进程在回执落盘前已退出（退出码 0x{ec:X8}），无法确认日区 Hook 生效。");
                    }
                    Thread.Sleep(20);
                }
                if (receipt is null)
                {
                    return Fail(result, "ReceiptTimeout",
                        $"等待进程内回执超时（{timeout.TotalSeconds:0.#} 秒）" + (lastParseError is null ? "，Hook DLL 未写出回执文件。" : "，回执无法解析：" + lastParseError));
                }
                result.Receipt = receipt;

                // ---- 11. 回执必须确属本次启动，且逐项自洽
                if (!receipt.LooksConsistent)
                    return Fail(result, "ReceiptInvalid", "回执缺少必要字段（schema/hookCount/pid/token），无法确认 Hook 生效。");
                if (!string.Equals(receipt.Token, token, StringComparison.Ordinal))
                    return Fail(result, "ReceiptTokenMismatch", "回执令牌与本次启动不一致，拒绝把其它启动的结果当作成功。");
                if (receipt.Pid != pi.dwProcessId)
                    return Fail(result, "ReceiptPidMismatch", $"回执进程号 {receipt.Pid} 与本次启动的进程号 {pi.dwProcessId} 不一致。");
                var expectedArch = wow64 ? "x86" : "x64";
                if (!string.Equals(receipt.Arch, expectedArch, StringComparison.OrdinalIgnoreCase))
                    return Fail(result, "ReceiptArchMismatch", $"回执架构 {receipt.Arch} 与目标架构 {expectedArch} 不一致。");
                if (options.RequireAllHooks && receipt.HookFailures.Count > 0)
                    return Fail(result, "HookPartiallyInstalled", "部分 Hook 安装失败，未把部分生效当作成功：" + string.Join("；", receipt.HookFailures.Take(8)));
            }
            else
            {
                result.ReceiptSkipped = true;
            }

            // ---- 12. 回执通过，放行入口闸门；确认桩已恢复入口点并跳回（或目标已正常退出）
            if (gate is null)
            {
                // 托管降级路径（.NET Framework mscoree 入口桩 / 无原生入口的 IL-only exe）：没有可放行的闸门。
                // 回执已证明 Hook 生效且实测值正确，这里直接按成功返回（实验性支持，见类注释与报告）。
                succeeded = true;
                result.Success = true;
                result.Stage = "ok";
                result.Error = null;
                return result;
            }
            if (!WriteProcessMemory(pi.hProcess, gate.FlagAddress, new byte[] { 1 }, 1, out _))
            {
                var werr = Marshal.GetLastWin32Error();
                var walive = WaitForSingleObject(pi.hProcess, 0) == WAIT_TIMEOUT;
                return Fail(result, "GateReleaseFailed", $"无法向目标入口闸门写入放行标志（Win32 {werr}，目标仍存活={walive}）。");
            }
            var relSw = Stopwatch.StartNew();
            bool released = false;
            while (relSw.ElapsedMilliseconds < 3000)
            {
                if (WaitForSingleObject(pi.hProcess, 0) == WAIT_OBJECT_0) { released = true; break; }
                try
                {
                    var flag = ReadRemote(pi.hProcess, (ulong)gate.FlagAddress.ToInt64(), 1)[0];
                    if (flag == 2) { released = true; break; }
                }
                catch { /* 目标正在退出时可能读失败，下一轮按进程退出处理 */ }
                Thread.Sleep(5);
            }
            if (!released)
                return Fail(result, "GateReleaseTimeout", "已写入放行标志，但入口闸门未在 3 秒内确认恢复入口点。");

            succeeded = true;
            result.Success = true;
            result.Stage = "ok";
            result.Error = null;
            return result;
        }
        catch (Exception ex)
        {
            return Fail(result, "Exception", "自研日区启动出现未预期异常：" + ex.Message);
        }
        finally
        {
            if (!succeeded && options.TerminateOnFailure && pi.hProcess != IntPtr.Zero)
            {
                try { TerminateProcess(pi.hProcess, 1); } catch { /* 清理失败不覆盖原始错误 */ }
            }
            if (pi.hThread != IntPtr.Zero) CloseHandle(pi.hThread);
            if (pi.hProcess != IntPtr.Zero) CloseHandle(pi.hProcess);
            if (envPtr != IntPtr.Zero) Marshal.FreeHGlobal(envPtr);
        }
    }

    private static OwnLocaleLaunchResult Fail(OwnLocaleLaunchResult result, string stage, string message)
    {
        result.Success = false;
        result.Stage = stage;
        result.Error = message;
        return result;
    }

    private static string TryReadAll(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs, Encoding.UTF8);
            return sr.ReadToEnd();
        }
        catch
        {
            return "";
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch { /* 旧回执删不掉时由令牌校验兜底 */ }
    }

    // ------------------------------------------------------------ 目标位数

    /// <summary>
    /// 读取 PE 头判断目标进程位数。x86 机器类型但为 IL-only 且未标 32BITREQUIRED 的 .NET AnyCPU
    /// 程序在 64 位系统上按 x64 进程运行，这里同样判为 x64。
    /// </summary>
    public static OwnLocaleTargetArch DetectTargetArchitecture(string exePath, out string detail)
    {
        detail = "";
        try
        {
            using var fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var br = new BinaryReader(fs);
            if (fs.Length < 0x100) { detail = "文件过小，不是 PE 可执行文件"; return OwnLocaleTargetArch.Unsupported; }
            fs.Position = 0x3C;
            int peOff = br.ReadInt32();
            if (peOff <= 0 || peOff + 0x108 > fs.Length) { detail = "PE 头偏移非法"; return OwnLocaleTargetArch.Unsupported; }
            fs.Position = peOff;
            if (br.ReadUInt32() != 0x00004550) { detail = "缺少 PE 签名"; return OwnLocaleTargetArch.Unsupported; }
            ushort machine = br.ReadUInt16();
            fs.Position = peOff + 24;
            ushort optMagic = br.ReadUInt16();
            if (optMagic != 0x10B && optMagic != 0x20B) { detail = $"未知可选头魔数 0x{optMagic:X}"; return OwnLocaleTargetArch.Unsupported; }
            int ddOff = peOff + 24 + (optMagic == 0x20B ? 112 : 96);
            fs.Position = ddOff + 14 * 8;
            uint comRva = br.ReadUInt32();
            uint comSize = br.ReadUInt32();
            if (machine == 0x8664)
            {
                detail = "PE32+ x64";
                return OwnLocaleTargetArch.X64;
            }
            if (machine == 0x14C && (optMagic == 0x10B || optMagic == 0x20B))
            {
                if (comRva != 0 && comSize >= 20 && comRva + 20 <= fs.Length)
                {
                    fs.Position = comRva + 16;
                    uint flags = br.ReadUInt32();
                    bool ilOnly = (flags & 0x00000001) != 0;
                    bool required32 = (flags & 0x00000002) != 0;
                    bool preferred32 = (flags & 0x00020000) != 0;
                    if (ilOnly && !required32 && !preferred32)
                    {
                        detail = "PE32 IL-only AnyCPU（64 位系统上按 x64 运行）";
                        return OwnLocaleTargetArch.X64;
                    }
                    if (ilOnly && required32)
                    {
                        detail = "PE32 IL-only x86（32BITREQUIRED）";
                        return OwnLocaleTargetArch.X86;
                    }
                }
                detail = "PE32 x86";
                return OwnLocaleTargetArch.X86;
            }
            detail = $"不支持的机器类型 0x{machine:X4}";
            return OwnLocaleTargetArch.Unsupported;
        }
        catch (Exception ex)
        {
            detail = "读取 PE 头失败：" + ex.Message;
            return OwnLocaleTargetArch.Unsupported;
        }
    }

    // ------------------------------------------------------------ 环境块

    private static IntPtr BuildEnvironmentBlock(OwnLocaleLaunchOptions options, string hookDir, string receiptPath, string token, string workDir)
    {
        var env = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (options.InheritEnvironment)
        {
            foreach (DictionaryEntry e in Environment.GetEnvironmentVariables())
            {
                var k = e.Key as string;
                if (string.IsNullOrEmpty(k) || k[0] == '=') continue; // 跳过隐藏的 "=C:" 这类条目
                env[k] = e.Value as string ?? "";
            }
        }
        if (options.EnvironmentOverrides is not null)
        {
            foreach (var kv in options.EnvironmentOverrides)
                if (!string.IsNullOrEmpty(kv.Key)) env[kv.Key] = kv.Value ?? "";
        }
        env[ReceiptEnvName] = receiptPath;
        env[TokenEnvName] = token;
        env[WorkDirEnvName] = workDir;
        // Hook DLL 已静态链接 libunwind，无需额外 DLL 搜索路径；保留继承的 PATH 不变。
        var sb = new StringBuilder();
        foreach (var kv in env) sb.Append(kv.Key).Append('=').Append(kv.Value).Append('\0');
        sb.Append('\0');
        var chars = sb.ToString().ToCharArray();
        var ptr = Marshal.AllocHGlobal(chars.Length * 2);
        Marshal.Copy(chars, 0, ptr, chars.Length);
        return ptr;
    }

    // ------------------------------------------------------------ 入口闸门（自研机器码桩）

    private sealed class GateInfo
    {
        public IntPtr StubPage;
        public IntPtr FlagAddress;
        public IntPtr EntryPoint;
    }

    /// <summary>
    /// 在目标入口点写入跳转并布置闸门桩。桩布局（同一页内）：
    /// [0..origLen) 入口原始字节；[16] 放行标志字节（0 等待 / 1 已收到回执 / 2 已恢复入口）；
    /// [32..] 桩代码：自旋等待标志 → 把原始字节写回入口点 → 寄存器恢复 → 跳到入口点。
    /// x64 用 FF25+imm64（14 字节）跳桩；x86 用 E9 rel32（5 字节）跳桩，桩页分配在入口 ±2GB 内。
    /// 返回 null 表示该目标不设闸门（.NET Framework mscoree 入口桩 / 无原生入口的 IL-only 映像）。
    /// </summary>
    private static GateInfo? CreateEntryGate(IntPtr hProcess, bool wow64, ulong imageBase)
    {
        var dos = ReadRemote(hProcess, imageBase, 0x40);
        int peOff = BitConverter.ToInt32(dos, 0x3C);
        if (peOff <= 0) throw new InvalidOperationException("目标主模块 PE 头非法。");
        var nt = ReadRemote(hProcess, imageBase + (ulong)peOff, 0x108);
        if (BitConverter.ToUInt32(nt, 0) != 0x00004550) throw new InvalidOperationException("目标主模块缺少 PE 签名。");
        // .NET Framework（csc 生成的 IL-only exe）导入 mscoree.dll!_CorExeMain；实测这类映像的
        // 原生入口桩不会被加载器按普通 EXE 入口调用（打了 E9 也不执行），因此不设闸门，
        // 走“加载器就绪后立即注入”的降级路径（CLR 启动较慢，注入实测能抢在文化初始化之前完成）。
        // 注：.NET 8 apphost 是普通原生 exe（不导入 mscoree），仍走可靠的入口闸门。
        ushort ntMagic = BitConverter.ToUInt16(nt, 24);
        if (ImportTableContainsModule(hProcess, imageBase, nt, ntMagic, "mscoree.dll"))
        {
            return null;
        }
        uint entryRva = BitConverter.ToUInt32(nt, 24 + 16);
        if (entryRva == 0)
        {
            // PE32+ 的 IL-only 托管 exe 可能没有原生入口桩（由 CLR 直接接管），无入口可加闸门。
            return null;
        }
        ulong entryVA = imageBase + entryRva;
        int origLen = wow64 ? 5 : 14;
        var orig = ReadRemote(hProcess, entryVA, origLen);

        // 闸门页：x86 必须靠近入口（rel32）；x64 任意地址即可
        IntPtr page = IntPtr.Zero;
        if (wow64)
        {
            for (ulong delta = 0x10000; delta < 0x70000000 && page == IntPtr.Zero; delta += 0x10000)
            {
                foreach (var candidate in new[] { (entryVA + delta) & ~0xFFFFUL, (entryVA - delta) & ~0xFFFFUL })
                {
                    if (candidate < 0x10000 || candidate > 0x7FFF0000UL) continue;
                    if (Math.Abs((long)candidate - (long)entryVA) > 0x70000000L) continue;
                    var p = VirtualAllocEx(hProcess, (IntPtr)(long)candidate, 0x1000, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
                    if (p != IntPtr.Zero) { page = p; break; }
                }
            }
        }
        else
        {
            page = VirtualAllocEx(hProcess, IntPtr.Zero, 0x1000, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
        }
        if (page == IntPtr.Zero) throw new InvalidOperationException("无法在目标入口附近分配闸门页。");
        ulong stubBase = (ulong)page.ToInt64();
        const int flagOffset = 16;
        const int codeOffset = 32;
        ulong codeAddr = stubBase + codeOffset;
        ulong flagAddr = stubBase + flagOffset;

        var code = new List<byte>();
        if (!wow64)
        {
            // push rax rcx rdx rsi rdi r8 r9 r10 r11
            code.AddRange(new byte[] { 0x50, 0x51, 0x52, 0x56, 0x57, 0x41, 0x50, 0x41, 0x51, 0x41, 0x52, 0x41, 0x53 });
            EmitMovRegImm64(code, 0xB8, flagAddr);                 // mov rax, flagAddr
            int loopStart = code.Count;
            code.AddRange(new byte[] { 0x80, 0x38, 0x01 });       // cmp byte ptr [rax], 1
            int jePos = code.Count; code.Add(0x74); code.Add(0);  // je done
            code.AddRange(new byte[] { 0xF3, 0x90 });             // pause
            int jmpPos = code.Count; code.Add(0xEB); code.Add(0); // jmp loop
            int donePos = code.Count;
            code[jePos + 1] = (byte)(donePos - (jePos + 2));
            code[jmpPos + 1] = unchecked((byte)(sbyte)(loopStart - (jmpPos + 2)));
            EmitMovRegImm64(code, 0xBE, stubBase);                 // mov rsi, origBytesAddr (offset 0)
            EmitMovRegImm64(code, 0xBF, entryVA);                  // mov rdi, entryVA
            EmitMovRegImm64(code, 0xB9, (ulong)origLen);           // mov rcx, origLen
            code.AddRange(new byte[] { 0xF3, 0xA4 });             // rep movsb
            code.AddRange(new byte[] { 0xC6, 0x00, 0x02 });       // mov byte ptr [rax], 2
            code.AddRange(new byte[] { 0x41, 0x5B, 0x41, 0x5A, 0x41, 0x59, 0x41, 0x58, 0x5F, 0x5E, 0x5A, 0x59, 0x58 });
            code.AddRange(new byte[] { 0xFF, 0x25, 0x00, 0x00, 0x00, 0x00 }); // jmp qword ptr [rip+0]
            EmitU64(code, entryVA);
        }
        else
        {
            code.AddRange(new byte[] { 0x50, 0x51, 0x52, 0x56, 0x57 }); // push eax ecx edx esi edi
            code.Add(0xB8); EmitU32(code, (uint)flagAddr);               // mov eax, flagAddr
            int loopStart = code.Count;
            code.AddRange(new byte[] { 0x80, 0x38, 0x01 });             // cmp byte ptr [eax], 1
            int jePos = code.Count; code.Add(0x74); code.Add(0);
            code.AddRange(new byte[] { 0xF3, 0x90 });                   // pause
            int jmpPos = code.Count; code.Add(0xEB); code.Add(0);
            int donePos = code.Count;
            code[jePos + 1] = (byte)(donePos - (jePos + 2));
            code[jmpPos + 1] = unchecked((byte)(sbyte)(loopStart - (jmpPos + 2)));
            code.Add(0xBE); EmitU32(code, (uint)stubBase);              // mov esi, origBytesAddr
            code.Add(0xBF); EmitU32(code, (uint)entryVA);               // mov edi, entryVA
            code.Add(0xB9); EmitU32(code, (uint)origLen);               // mov ecx, origLen
            code.AddRange(new byte[] { 0xF3, 0xA4 });                   // rep movsb
            code.AddRange(new byte[] { 0xC6, 0x00, 0x02 });             // mov byte ptr [eax], 2
            code.AddRange(new byte[] { 0x5F, 0x5E, 0x5A, 0x59, 0x58 }); // pop edi esi edx ecx eax
            code.Add(0x68); EmitU32(code, (uint)entryVA);               // push entryVA
            code.Add(0xC3);                                              // ret
        }

        var pageBytes = new byte[0x1000];
        Array.Copy(orig, 0, pageBytes, 0, origLen);
        pageBytes[flagOffset] = 0;
        code.CopyTo(pageBytes, codeOffset);
        if (!WriteProcessMemory(hProcess, page, pageBytes, (nuint)(codeOffset + code.Count), out var sw) || sw != (nuint)(codeOffset + code.Count))
            throw new InvalidOperationException($"写入闸门桩失败（Win32 {Marshal.GetLastWin32Error()}）。");

        // 入口跳转补丁
        byte[] patch;
        if (!wow64)
        {
            patch = new byte[14];
            patch[0] = 0xFF; patch[1] = 0x25;
            BitConverter.GetBytes((ulong)codeAddr).CopyTo(patch, 6);
        }
        else
        {
            long rel = (long)codeAddr - (long)(entryVA + 5);
            if (rel < int.MinValue || rel > int.MaxValue) throw new InvalidOperationException("闸门页超出入口 rel32 范围。");
            patch = new byte[5];
            patch[0] = 0xE9;
            BitConverter.GetBytes((int)rel).CopyTo(patch, 1);
        }
        if (!VirtualProtectEx(hProcess, (IntPtr)(long)(entryVA & ~0xFFFUL), 0x1000, PAGE_EXECUTE_READWRITE, out _))
            throw new InvalidOperationException($"无法使入口页可写（Win32 {Marshal.GetLastWin32Error()}）。");
        if (!WriteProcessMemory(hProcess, (IntPtr)(long)entryVA, patch, (nuint)patch.Length, out var pw) || pw != (nuint)patch.Length)
            throw new InvalidOperationException($"写入入口跳转失败（Win32 {Marshal.GetLastWin32Error()}）。");
        // 入口页保持 RWX，以便闸门桩把原始字节写回（不放宽其它页的权限）。
        return new GateInfo { StubPage = page, FlagAddress = (IntPtr)(long)flagAddr, EntryPoint = (IntPtr)(long)entryVA };
    }

    /// <summary>判断 PE 导入表是否包含指定 DLL（用于识别 .NET Framework 的 mscoree 入口桩）。</summary>
    private static bool ImportTableContainsModule(IntPtr hProcess, ulong imageBase, byte[] nt, ushort magic, string moduleName)
    {
        int dd = magic == 0x20B ? 24 + 112 : 24 + 96;
        uint importRva = BitConverter.ToUInt32(nt, dd + 8);
        if (importRva == 0) return false;
        for (int i = 0; i < 128; i++)
        {
            var d = ReadRemote(hProcess, imageBase + importRva + (ulong)(i * 20), 20);
            uint nameRva = BitConverter.ToUInt32(d, 12);
            uint firstThunk = BitConverter.ToUInt32(d, 16);
            if (nameRva == 0 || firstThunk == 0) break;
            string n = ReadRemoteAscii(hProcess, imageBase + nameRva);
            if (string.Equals(n, moduleName, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private static void EmitU32(List<byte> b, uint v) => b.AddRange(BitConverter.GetBytes(v));
    private static void EmitU64(List<byte> b, ulong v) => b.AddRange(BitConverter.GetBytes(v));

    private static void EmitMovRegImm64(List<byte> b, byte opcode, ulong imm)
    {
        b.Add(0x48); b.Add(opcode); EmitU64(b, imm);
    }

    // ------------------------------------------------------------ 远程 PEB / 导出解析

    private static PROCESS_BASIC_INFORMATION QueryProcessBasicInformation(IntPtr hProcess)
    {
        int status = NtQueryInformationProcess(hProcess, 0, out PROCESS_BASIC_INFORMATION pbi, Marshal.SizeOf<PROCESS_BASIC_INFORMATION>(), out _);
        if (status != 0) throw new InvalidOperationException($"NtQueryInformationProcess 失败（NTSTATUS 0x{status:X8}）。");
        return pbi;
    }

    /// <summary>取 WOW64（x86 目标）的 32 位 PEB 地址。</summary>
    private static ulong QueryWow64Peb(IntPtr hProcess)
    {
        int status = NtQueryInformationProcessWow64(hProcess, 26 /* ProcessWow64Information */, out var peb, IntPtr.Size, out _);
        if (status != 0) throw new InvalidOperationException($"NtQueryInformationProcess(ProcessWow64Information) 失败（NTSTATUS 0x{status:X8}）。");
        return (ulong)peb.ToInt64();
    }

    /// <summary>在加载器已初始化后，通过 PEB 模块列表定位目标进程的 kernel32!LoadLibraryW（不假设 ASLR 基址）。</summary>
    private static IntPtr ResolveRemoteLoadLibraryW(IntPtr hProcess, bool wow64)
    {
        ulong peb = wow64
            ? QueryWow64Peb(hProcess)
            : (ulong)QueryProcessBasicInformation(hProcess).PebBaseAddress.ToInt64();
        if (peb == 0) throw new InvalidOperationException("目标 PEB 地址为空。");

        ulong head, entry;
        ulong ldr;
        if (wow64)
        {
            ldr = ReadU32(hProcess, peb + 0x0C);
            head = ldr + 0x0C;
        }
        else
        {
            ldr = ReadU64(hProcess, peb + 0x18);
            head = ldr + 0x10;
        }
        if (ldr == 0) throw new InvalidOperationException("目标加载器尚未初始化（PEB.Ldr 为空）。");
        entry = wow64 ? ReadU32(hProcess, head) : ReadU64(hProcess, head);
        var seen = new List<string>();
        try
        {
            for (int i = 0; i < 512 && entry != 0 && entry != head; i++)
            {
                ulong dllBase;
                ushort nameLen;
                ulong nameBuf;
                if (wow64)
                {
                    dllBase = ReadU32(hProcess, entry + 0x18);
                    nameLen = (ushort)ReadU16(hProcess, entry + 0x2C);
                    nameBuf = ReadU32(hProcess, entry + 0x30);
                }
                else
                {
                    dllBase = ReadU64(hProcess, entry + 0x30);
                    nameLen = (ushort)ReadU16(hProcess, entry + 0x58);
                    nameBuf = ReadU64(hProcess, entry + 0x60);
                }
                string baseName = ReadRemoteUnicode(hProcess, nameBuf, nameLen);
                seen.Add(baseName);
                if (string.Equals(baseName, "kernel32.dll", StringComparison.OrdinalIgnoreCase))
                {
                    return (IntPtr)(long)ResolveRemoteExport(hProcess, dllBase, "LoadLibraryW");
                }
                entry = wow64 ? ReadU32(hProcess, entry) : ReadU64(hProcess, entry);
            }
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"读取目标模块列表失败（seen=[{string.Join(",", seen)}]）：{ex.Message}");
        }
        throw new InvalidOperationException($"在目标进程加载模块列表中未找到 kernel32.dll（seen=[{string.Join(",", seen)}]）。");
    }

    private static ulong ResolveRemoteExport(IntPtr hProcess, ulong moduleBase, string exportName)
    {
        var dos = ReadRemote(hProcess, moduleBase, 0x40);
        int peOff = BitConverter.ToInt32(dos, 0x3C);
        if (peOff <= 0) throw new InvalidOperationException("目标 kernel32 PE 头非法。");
        var nt = ReadRemote(hProcess, moduleBase + (ulong)peOff, 0x108);
        if (BitConverter.ToUInt32(nt, 0) != 0x00004550) throw new InvalidOperationException("目标 kernel32 缺少 PE 签名。");
        ushort magic = BitConverter.ToUInt16(nt, 24);
        int ddOff = magic == 0x20B ? 24 + 112 : 24 + 96;
        uint expRva = BitConverter.ToUInt32(nt, ddOff);
        uint expSize = BitConverter.ToUInt32(nt, ddOff + 4);
        if (expRva == 0) throw new InvalidOperationException("目标 kernel32 无导出目录。");
        var exp = ReadRemote(hProcess, moduleBase + expRva, 40);
        uint numNames = BitConverter.ToUInt32(exp, 24);
        uint funcsRva = BitConverter.ToUInt32(exp, 28);
        uint namesRva = BitConverter.ToUInt32(exp, 32);
        uint ordsRva = BitConverter.ToUInt32(exp, 36);
        var names = ReadRemote(hProcess, moduleBase + namesRva, checked((int)(numNames * 4)));
        var ords = ReadRemote(hProcess, moduleBase + ordsRva, checked((int)(numNames * 2)));
        for (int i = 0; i < (int)numNames; i++)
        {
            uint nameRva = BitConverter.ToUInt32(names, i * 4);
            string n = ReadRemoteAscii(hProcess, moduleBase + nameRva);
            if (!string.Equals(n, exportName, StringComparison.Ordinal)) continue;
            ushort ord = BitConverter.ToUInt16(ords, i * 2);
            uint funcRva = ReadU32(hProcess, moduleBase + funcsRva + (ulong)ord * 4);
            if (funcRva >= expRva && funcRva < expRva + expSize)
                throw new InvalidOperationException("LoadLibraryW 是转导出（forwarder），当前实现不接受。");
            return moduleBase + funcRva;
        }
        throw new InvalidOperationException("目标 kernel32 导出表中找不到 " + exportName + "。");
    }

    private static byte[] ReadRemote(IntPtr hProcess, ulong address, int length)
    {
        var buf = new byte[length];
        if (!ReadProcessMemory(hProcess, (IntPtr)(long)address, buf, (nuint)length, out var read) || read != (nuint)length)
        {
            int err = Marshal.GetLastWin32Error();
            throw new InvalidOperationException($"ReadProcessMemory(0x{address:X}, {length}) 失败（Win32 {err}）。");
        }
        return buf;
    }

    private static uint ReadU32(IntPtr h, ulong addr) => BitConverter.ToUInt32(ReadRemote(h, addr, 4), 0);
    private static ushort ReadU16(IntPtr h, ulong addr) => BitConverter.ToUInt16(ReadRemote(h, addr, 2), 0);
    private static ulong ReadU64(IntPtr h, ulong addr) => BitConverter.ToUInt64(ReadRemote(h, addr, 8), 0);

    private static string ReadRemoteUnicode(IntPtr h, ulong addr, int byteLength)
    {
        if (byteLength <= 0 || addr == 0) return "";
        return Encoding.Unicode.GetString(ReadRemote(h, addr, byteLength));
    }

    private static string ReadRemoteAscii(IntPtr h, ulong addr)
    {
        var bytes = new List<byte>(32);
        ulong cur = addr;
        while (bytes.Count < 256)
        {
            var chunk = ReadRemote(h, cur, 32);
            for (int i = 0; i < chunk.Length; i++)
            {
                if (chunk[i] == 0) return Encoding.ASCII.GetString(bytes.ToArray());
                bytes.Add(chunk[i]);
            }
            cur += 32;
        }
        throw new InvalidOperationException("目标导出名过长（缺少 NUL）。");
    }

    // ------------------------------------------------------------ Win32 互操作

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_BASIC_INFORMATION
    {
        public IntPtr ExitStatus;
        public IntPtr PebBaseAddress;
        public IntPtr AffinityMask;
        public IntPtr BasePriority;
        public IntPtr UniqueProcessId;
        public IntPtr InheritedFromUniqueProcessId;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFOW
    {
        public int cb;
        public IntPtr lpReserved;
        public IntPtr lpDesktop;
        public IntPtr lpTitle;
        public int dwX;
        public int dwY;
        public int dwXSize;
        public int dwYSize;
        public int dwXCountChars;
        public int dwYCountChars;
        public int dwFillAttribute;
        public int dwFlags;
        public short wShowWindow;
        public short cbReserved2;
        public IntPtr lpReserved2;
        public IntPtr hStdInput;
        public IntPtr hStdOutput;
        public IntPtr hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION
    {
        public IntPtr hProcess;
        public IntPtr hThread;
        public int dwProcessId;
        public int dwThreadId;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessW(
        string? lpApplicationName, StringBuilder lpCommandLine, IntPtr lpProcessAttributes, IntPtr lpThreadAttributes,
        bool bInheritHandles, uint dwCreationFlags, IntPtr lpEnvironment, string? lpCurrentDirectory,
        ref STARTUPINFOW lpStartupInfo, out PROCESS_INFORMATION lpProcessInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualAllocEx(IntPtr hProcess, IntPtr lpAddress, nuint dwSize, uint flAllocationType, uint flProtect);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualProtectEx(IntPtr hProcess, IntPtr lpAddress, nuint dwSize, uint flNewProtect, out uint lpflOldProtect);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, nuint nSize, out nuint lpNumberOfBytesWritten);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, [Out] byte[] lpBuffer, nuint nSize, out nuint lpNumberOfBytesRead);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateRemoteThread(IntPtr hProcess, IntPtr lpThreadAttributes, nuint dwStackSize, IntPtr lpStartAddress, IntPtr lpParameter, uint dwCreationFlags, out uint lpThreadId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeThread(IntPtr hThread, out uint lpExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint ResumeThread(IntPtr hThread);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(IntPtr processHandle, int processInformationClass, out PROCESS_BASIC_INFORMATION processInformation, int processInformationLength, out int returnLength);

    [DllImport("ntdll.dll", EntryPoint = "NtQueryInformationProcess")]
    private static extern int NtQueryInformationProcessWow64(IntPtr processHandle, int processInformationClass, out IntPtr processInformation, int processInformationLength, out int returnLength);
}
