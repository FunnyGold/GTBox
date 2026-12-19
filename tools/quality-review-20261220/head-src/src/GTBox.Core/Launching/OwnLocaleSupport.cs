using System.Diagnostics;
using System.Text;
using GTBox.Core.Models;

namespace GTBox.Core.Launching;

/// <summary>自研日区启动（GTBox.Locale）的支持等级。</summary>
public enum OwnLocaleCapability
{
    /// <summary>当前目标/路线不能使用日区启动；原因见 <see cref="OwnLocaleSupportResult.Reason"/>。</summary>
    Unsupported = 0,
    /// <summary>自研 Hook 注入（OwnLocaleLauncher）：原生目标，进程内回执校验通过后才算成功；具体位数见 Arch。</summary>
    OwnLocaleNativeHook = 1,
    /// <summary>Electron 专属：只附加 --lang=ja-JP --accept-lang=ja-JP,ja 的界面语言参数，不做进程注入、不改 ANSI 代码页。</summary>
    ElectronLanguageArgs = 2,
}

/// <summary>
/// 一次日区启动能力预检的结果。UI 只在 <see cref="Supported"/> 为 true 时允许勾选「日区启动」；
/// 为 false 时 <see cref="Reason"/> 是可直接展示给用户的简体中文原因；为 true 时 <see cref="Hint"/> 说明能力边界。
/// </summary>
public sealed class OwnLocaleSupportResult
{
    public bool Supported { get; init; }
    public OwnLocaleCapability Capability { get; init; }
    /// <summary>不支持时的中文原因（Supported=true 时为空串）。</summary>
    public string Reason { get; init; } = "";
    /// <summary>支持时的使用边界提示（可为空）。</summary>
    public string Hint { get; init; } = "";
    /// <summary>目标 PE 的位数（无法判定时为 Unsupported）。</summary>
    public OwnLocaleTargetArch Arch { get; init; }
    /// <summary>目标是否为 .NET/CLR 托管程序（或 .NET 宿主 apphost）。</summary>
    public bool IsManaged { get; init; }
    /// <summary>预检的可执行文件完整路径（未提供时为空串）。</summary>
    public string ExePath { get; init; } = "";
}

/// <summary>PE 头静态判读结果（不启动目标、不修改目标）。</summary>
public sealed class OwnLocalePeFacts
{
    public bool IsPe { get; init; }
    public ushort Machine { get; init; }
    public bool Is64BitOptionalHeader { get; init; }
    public int EntryPointRva { get; init; }
    public bool HasClrHeader { get; init; }
    public bool IsIlOnly { get; init; }
    public bool Requires32Bit { get; init; }
    public bool LooksLikeDotNetHost { get; init; }
    public OwnLocaleTargetArch Arch { get; init; }
    public string Detail { get; init; } = "";
}

/// <summary>一次自研日区启动（含进程内回执校验）的结果，供各启动路线共用。</summary>
public sealed class OwnLocaleLaunchOutcome
{
    public bool Ok { get; init; }
    /// <summary>成功时由回执中的 PID 取得的进程对象；失败时为 null。调用方拥有该对象并负责 Dispose/Kill。</summary>
    public Process? Process { get; init; }
    /// <summary>底层启动结果（失败时含 Stage/Error/Receipt，仅用于诊断）。</summary>
    public OwnLocaleLaunchResult? Result { get; init; }
    /// <summary>面向用户的简体中文说明（成功/失败都给出明确原因）。</summary>
    public string Message { get; init; } = "";
}

/// <summary>
/// P0-1：GTBox 自研日区启动（GTBox.Locale）的能力预检与统一启动入口。
/// 彻底取代旧的外部 Locale Emulator（LEProc/LEConfig/自动探测均已删除）。
///
/// 集成时的能力矩阵（<c>docs/evidence/p0-1-own-locale-integration.md</c>）：
/// <list type="bullet">
/// <item>原生 x64（有原生入口点的普通 Win32 PE）已实测通过并启用；</item>
/// <item>原生 x86（WOW64）已实测通过并启用（<see cref="X86InjectionEnabled"/>=true）；</item>
/// <item>.NET/CLR 托管目标（.NET 8 x64/x86 apphost、.NET Framework 4.8 x64/x86、AnyCPU）已由引擎方探针实测通过并启用，
/// 但属于**实验性**支持：入口闸门受 CLR/加壳/自保护/TLS 回调限制（<see cref="ManagedInjectionEnabled"/>=true），Hint 会标明；</item>
/// <item>ARM64 等非 x86/x64 目标、非 PE、组件缺失 → 预检返回不支持及原因；</item>
/// <item>Electron：由 GTBox 自己启动时附加 <c>--lang=ja-JP --accept-lang=ja-JP,ja</c>（日语界面语言），不是 OwnLocale 注入；</item>
/// <item>MV/MZ/Twine 的「注入运行」由 GTBox 内置运行时宿主（WebView2）加载，不启动游戏 exe → 该路线无法生效，预检不支持。</item>
/// </list>
/// 后续 x86/.NET 修通后，只需在这里放开对应判定，无需改调用方。
/// </summary>
public static class OwnLocaleSupport
{
    public const string HookDirectoryName = "own-locale";
    public const string HookDllFileName = "gtbox_locale_hook.dll";

    /// <summary>Electron 的日区界面语言参数（Chromium 开关）；只是宿主语言配置，不是进程级区域模拟。</summary>
    public const string ElectronLanguageArguments = "--lang=ja-JP --accept-lang=ja-JP,ja";

    /// <summary>
    /// x86 注入开关：引擎侧已修复 x86 跳板并实测通过（回执 ACP=932 / LCID=0x0411、东京时区、Shift-JIS 路径），
    /// 按最终能力矩阵启用；如需紧急回退可改回 false（预检与 UI 自动禁用 x86 目标）。
    /// </summary>
    public const bool X86InjectionEnabled = true;

    /// <summary>
    /// .NET/CLR 托管目标开关：.NET 8 x64/x86 apphost、.NET Framework 4.8 x64/x86（IAT/降级入口闸门）、AnyCPU 均已由引擎方探针实测通过，
    /// 按最终能力矩阵启用；但托管目标是**实验性**支持（真实游戏受加壳、自保护、TLS 回调等影响），Hint 会明确标注。
    /// 如需紧急回退可改回 false。
    /// </summary>
    public const bool ManagedInjectionEnabled = true;

    private static readonly object EnvGate = new();

    /// <summary>自研 Hook 组件根目录：&lt;程序目录&gt;\own-locale（其下 x64\ 与 x86\）。</summary>
    public static string GetHookDirectory()
        => Path.Combine(AppContext.BaseDirectory, HookDirectoryName);

    /// <summary>检查指定架构的 Hook DLL 是否随包落地（libunwind 已静态链接进 DLL，无额外运行时 DLL）。不抛异常。</summary>
    public static bool AreHookFilesInstalled(OwnLocaleTargetArch arch, out string missingPath)
    {
        missingPath = "";
        var sub = arch == OwnLocaleTargetArch.X64 ? "x64" : arch == OwnLocaleTargetArch.X86 ? "x86" : null;
        if (sub is null) { missingPath = "(不支持的架构)"; return false; }
        var path = Path.Combine(GetHookDirectory(), sub, HookDllFileName);
        if (!File.Exists(path)) { missingPath = path; return false; }
        return true;
    }

    /// <summary>
    /// 供 UI 使用的路线级预检：判断这个游戏的「日区启动」开关是否可以启用、启用后实际是什么能力。
    /// 不会启动任何进程，不写文件。
    /// </summary>
    public static OwnLocaleSupportResult Evaluate(GameEntry? game)
    {
        if (game is null)
            return Unsupported("未提供游戏信息，无法以日区启动。");

        var engine = (game.EngineId ?? "").Trim().ToLowerInvariant();
        switch (engine)
        {
            case "twine":
                return Unsupported("Twine 单 HTML 由 GTBox 内置运行时宿主（WebView2）直接加载，不启动游戏 exe，自研日区启动无法通过进程注入生效。", game.ExePath);
            case "mv":
            case "mz":
                return Unsupported("MV/MZ 在 GTBox 内置运行时宿主中由本地静态服务 + WebView2 加载，不启动游戏 exe，自研日区启动无法生效。", game.ExePath);
            case "electron":
            {
                var exe = (game.ExePath ?? "").Trim();
                if (exe.Length == 0)
                    return Unsupported("游戏主程序路径为空，无法以日区启动。", exe);
                if (!SafeFileExists(exe))
                    return Unsupported("找不到游戏主程序：" + exe, exe);
                return new OwnLocaleSupportResult
                {
                    Supported = true,
                    Capability = OwnLocaleCapability.ElectronLanguageArgs,
                    Hint = "Electron：由 GTBox 启动时附加 " + ElectronLanguageArguments +
                           "（日语界面语言）；不改变系统 ANSI 代码页，也没有进程内注入回执。",
                    Arch = OwnLocaleTargetArch.Unsupported,
                    ExePath = exe,
                };
            }
            default:
                return EvaluateExecutable(game.ExePath);
        }
    }

    /// <summary>
    /// 只看可执行文件的预检（不考虑引擎/宿主路线）：x86/x64 原生或 .NET/CLR 托管目标，且对应位数的 Hook 组件已随包落地才算支持。
    /// 托管目标属于实验性支持（Hint 标明）；ARM64/非 PE/组件缺失一律不支持。
    /// 各直接启动 exe 的路线（LaunchGame / NativeEmbedSession / MvMzInjector）使用这个结果，不静默退化成普通启动。
    /// </summary>
    public static OwnLocaleSupportResult EvaluateExecutable(string? exePath)
    {
        var exe = (exePath ?? "").Trim();
        if (exe.Length == 0)
            return Unsupported("游戏主程序路径为空，无法以日区启动。", exe);

        OwnLocalePeFacts facts;
        string full;
        try
        {
            full = Path.GetFullPath(exe);
            if (!File.Exists(full))
                return Unsupported("找不到游戏主程序：" + full, full);
            facts = InspectPe(full);
        }
        catch (Exception ex)
        {
            return Unsupported("读取游戏主程序失败，无法以日区启动：" + ex.Message, exe);
        }

        if (!facts.IsPe)
            return Unsupported("目标不是有效的 Windows PE 可执行文件，无法以日区启动：" + facts.Detail, full, facts);

        var isManaged = facts.HasClrHeader || facts.IsIlOnly || facts.LooksLikeDotNetHost;
        if (facts.Arch != OwnLocaleTargetArch.X86 && facts.Arch != OwnLocaleTargetArch.X64)
            return Unsupported("不支持的目标程序位数（" + facts.Detail + "）：自研日区启动仅支持 x86 / x64（含 .NET 托管目标），不支持 ARM64 等其它架构。", full, facts, isManaged: isManaged);

        if (isManaged)
        {
            if (!ManagedInjectionEnabled)
                return Unsupported("目标为 .NET/CLR 托管程序（或 .NET 宿主）：自研日区启动的托管目标当前未启用（实验性能力被关闭）。", full, facts, isManaged: true);
            // 托管目标可能没有原生入口桩（.NET Framework x64：entry RVA=0），由 launcher 走 IAT/降级入口闸门；
            // 不在这里以 EntryPointRva==0 拒绝（原生非托管 PE 的 entry RVA=0 仍然无效）。
        }
        else if (facts.Arch == OwnLocaleTargetArch.X86)
        {
            if (!X86InjectionEnabled)
                return Unsupported("目标为 x86（32 位）程序：自研日区启动的 x86 注入当前未启用。", full, facts);
        }
        else if (facts.Arch != OwnLocaleTargetArch.X64 || facts.Machine != 0x8664 || !facts.Is64BitOptionalHeader)
        {
            return Unsupported("不支持的目标程序位数（" + facts.Detail + "）：自研日区启动仅支持 x86 / x64（含 .NET 托管目标）。", full, facts);
        }

        if (!isManaged && facts.EntryPointRva == 0)
            return Unsupported("目标 PE 的入口点 RVA 为 0（没有原生入口桩，又不是可识别的 .NET/CLR 托管程序），自研日区启动暂不支持。", full, facts);

        var hookArch = facts.Arch == OwnLocaleTargetArch.X86 ? OwnLocaleTargetArch.X86 : OwnLocaleTargetArch.X64;
        if (!AreHookFilesInstalled(hookArch, out var missing))
            return Unsupported("自研日区启动组件缺失：" + missing + "（请使用完整安装包/发布包，勿只复制主程序）。", full, facts);

        var archLabel = hookArch == OwnLocaleTargetArch.X86 ? "x86" : "x64";
        var hint = isManaged
            ? "自研日区启动（实验性）：.NET/CLR 托管目标（" + archLabel + "，.NET 8 / .NET Framework / AnyCPU）；注入 GTBox 自带 Hook，" +
              "收到目标进程内回执（ACP=932、LCID=0x0411）后才算成功。.NET Framework 走无闸门/降级注入路径、与 CLR 启动存在竞态，托管目标还受加壳、自保护、TLS 回调等限制；未对所有真实游戏验证，遇到失败会明确报错而不会假成功。"
            : "自研日区启动：注入 GTBox 自带 Hook，收到目标进程内回执（ACP=932、LCID=0x0411）后才算成功；当前目标：原生 " + archLabel + "。";
        return new OwnLocaleSupportResult
        {
            Supported = true,
            Capability = OwnLocaleCapability.OwnLocaleNativeHook,
            Hint = hint,
            Arch = facts.Arch,
            IsManaged = isManaged,
            ExePath = full,
        };
    }

    /// <summary>不支持时返回 true 并给出原因；支持时返回 false 且 reason 为空串。</summary>
    public static bool TryGetUnavailableReason(GameEntry? game, out string reason)
    {
        var r = Evaluate(game);
        reason = r.Supported ? "" : r.Reason;
        return !r.Supported;
    }

    /// <summary>支持时返回 true 且 hint 为边界说明；不支持时返回 false 且 hint 为空串。</summary>
    public static bool TryGetSupportedHint(GameEntry? game, out string hint)
    {
        var r = Evaluate(game);
        hint = r.Supported ? r.Hint : "";
        return r.Supported;
    }

    /// <summary>
    /// 统一启动入口（仅 OwnLocaleNativeHook）：同步阻塞（最长约 InjectionTimeout + ReceiptTimeout），
    /// 调用方在 UI 线程时请包一层 <see cref="Task.Run(Action)"/>。成功必须同时满足：
    /// <c>Success=true</c>、回执存在且自洽（Token/PID/架构与本次启动一致）、回执实测 getAcp=932 且 getUserDefaultLCID=0x0411；
    /// 任一不满足按失败返回，绝不退化成普通启动。
    /// 环境变量 <c>ELECTRON_RUN_AS_NODE</c> / <c>NW_JS_AS_NODE</c> 仅在本次启动期间临时移除并在返回前恢复。
    /// </summary>
    public static OwnLocaleLaunchOutcome LaunchProcess(GameEntry? game, string? arguments = null,
        string? workingDirectory = null, bool stripNodeEnv = true)
    {
        if (game is null)
            return Failed("未提供游戏信息，无法以日区启动。");
        var support = EvaluateExecutable(game.ExePath);
        if (!support.Supported)
            return Failed(support.Reason);

        var exe = support.ExePath;
        string workDir;
        try
        {
            workDir = string.IsNullOrWhiteSpace(workingDirectory)
                ? (Path.GetDirectoryName(exe) ?? "")
                : Path.GetFullPath(workingDirectory.Trim());
        }
        catch (Exception ex)
        {
            return Failed("游戏工作目录无效：" + ex.Message);
        }
        if (workDir.Length == 0 || !Directory.Exists(workDir))
            return Failed("找不到游戏工作目录：" + workDir);

        var options = new OwnLocaleLaunchOptions
        {
            ExecutablePath = exe,
            Arguments = string.IsNullOrWhiteSpace(arguments) ? null : arguments,
            WorkingDirectory = workDir,
            HookDirectory = GetHookDirectory(),
            ReceiptTimeout = TimeSpan.FromSeconds(15),
            InjectionTimeout = TimeSpan.FromSeconds(10),
            RequireAllHooks = true,
            TerminateOnFailure = true,
        };

        OwnLocaleLaunchResult result;
        lock (EnvGate)
        {
            var saved = new List<(string Name, string? Value)>();
            if (stripNodeEnv)
            {
                foreach (var name in new[] { "ELECTRON_RUN_AS_NODE", "NW_JS_AS_NODE" })
                {
                    var old = Environment.GetEnvironmentVariable(name);
                    saved.Add((name, old));
                    if (old is not null) Environment.SetEnvironmentVariable(name, null);
                }
            }
            try
            {
                result = OwnLocaleLauncher.Launch(options);
            }
            catch (Exception ex)
            {
                return Failed("自研日区启动出现未预期异常：" + ex.Message);
            }
            finally
            {
                foreach (var (name, old) in saved)
                {
                    try { Environment.SetEnvironmentVariable(name, old); } catch { /* 恢复失败不覆盖原始结果 */ }
                }
            }
        }

        if (result is null)
            return Failed("自研日区启动未返回结果。");
        if (!result.Success)
            return new OwnLocaleLaunchOutcome
            {
                Ok = false,
                Result = result,
                Message = "以日区启动失败：" + (string.IsNullOrWhiteSpace(result.Error) ? "未知阶段 " + result.Stage : result.Error),
            };

        // 成功也必须由进程内回执自证：不只信 Success 标志。
        var receipt = result.Receipt;
        if (receipt is null || !receipt.LooksConsistent)
            return new OwnLocaleLaunchOutcome { Ok = false, Result = result, Message = "以日区启动失败：启动器报告成功但没有有效的进程内回执，按失败处理。" };
        var acp = receipt.GetInt32("getAcp");
        var lcid = receipt.GetInt32("getUserDefaultLCID");
        if (acp != 932 || lcid != 0x0411)
            return new OwnLocaleLaunchOutcome
            {
                Ok = false,
                Result = result,
                Message = $"以日区启动失败：进程内回执的实测值不是日区（ACP={(acp?.ToString() ?? "缺失")}，LCID={(lcid is null ? "缺失" : "0x" + lcid.Value.ToString("X4"))}），拒绝按成功处理。",
            };

        try
        {
            var proc = Process.GetProcessById(result.ProcessId);
            return new OwnLocaleLaunchOutcome
            {
                Ok = true,
                Process = proc,
                Result = result,
                Message = $"已以日区启动（PID {proc.Id}；回执实测 ACP={acp}、LCID=0x{lcid:X4}）",
            };
        }
        catch (Exception ex)
        {
            return new OwnLocaleLaunchOutcome
            {
                Ok = false,
                Result = result,
                Message = $"以日区启动失败：回执已通过但目标进程（PID {result.ProcessId}）已退出或无法打开：{ex.Message}",
            };
        }
    }

    // ─────────────────────────── PE 静态判读 ───────────────────────────

    /// <summary>
    /// 读取 PE 头（不执行目标）：位数、是否带 CLR 头（.NET）、入口点 RVA，以及 .NET apphost 的字符串特征。
    /// 任何异常都折成 IsPe=false + Detail，不抛出。
    /// </summary>
    public static OwnLocalePeFacts InspectPe(string exePath)
    {
        try
        {
            using var fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var br = new BinaryReader(fs, Encoding.UTF8, leaveOpen: true);
            if (fs.Length < 0x100)
                return new OwnLocalePeFacts { Detail = "文件过小，不是 PE 可执行文件" };
            fs.Position = 0x3C;
            var peOff = br.ReadInt32();
            if (peOff <= 0 || peOff + 24 + 2 > fs.Length)
                return new OwnLocalePeFacts { Detail = "PE 头偏移非法" };
            fs.Position = peOff;
            if (br.ReadUInt32() != 0x00004550)
                return new OwnLocalePeFacts { Detail = "缺少 PE 签名" };
            var machine = br.ReadUInt16();
            fs.Position = peOff + 20;
            var sizeOfOptionalHeader = br.ReadUInt16();
            if (sizeOfOptionalHeader < 2 || peOff + 24 + sizeOfOptionalHeader > fs.Length)
                return new OwnLocalePeFacts { Detail = "可选头长度非法" };
            fs.Position = peOff + 24;
            var optMagic = br.ReadUInt16();
            if (optMagic != 0x10B && optMagic != 0x20B)
                return new OwnLocalePeFacts { Detail = $"未知可选头魔数 0x{optMagic:X}" };
            var is64 = optMagic == 0x20B;
            fs.Position = peOff + 24 + 16;
            var entryRva = br.ReadInt32();

            var comRva = 0u;
            var comSize = 0u;
            var ddOff = peOff + 24 + (is64 ? 112 : 96);
            if (ddOff + 14 * 8 + 8 <= fs.Length)
            {
                fs.Position = ddOff + 14 * 8;
                comRva = br.ReadUInt32();
                comSize = br.ReadUInt32();
            }
            var hasClr = comRva != 0 && comSize != 0;
            var isIlOnly = false;
            var requires32 = false;
            if (hasClr && comRva + 20 <= fs.Length)
            {
                fs.Position = comRva + 16;
                var flags = br.ReadUInt32();
                isIlOnly = (flags & 0x00000001) != 0;
                requires32 = (flags & 0x00000002) != 0;
            }

            OwnLocaleTargetArch arch;
            var detail = "";
            if (machine == 0x8664)
            {
                arch = OwnLocaleTargetArch.X64;
                detail = "PE32+ x64";
            }
            else if (machine == 0x14C)
            {
                if (hasClr && isIlOnly && !requires32)
                {
                    // AnyCPU：64 位系统上按 x64 运行（与 OwnLocaleLauncher.DetectTargetArchitecture 一致）。
                    arch = OwnLocaleTargetArch.X64;
                    detail = "PE32 IL-only AnyCPU（64 位系统上按 x64 运行）";
                }
                else
                {
                    arch = OwnLocaleTargetArch.X86;
                    detail = hasClr && isIlOnly && requires32 ? "PE32 IL-only x86（32BITREQUIRED）" : "PE32 x86";
                }
            }
            else
            {
                arch = OwnLocaleTargetArch.Unsupported;
                detail = $"不支持的机器类型 0x{machine:X4}";
            }

            var dotnetHost = !hasClr && LooksLikeDotNetHost(fs);
            return new OwnLocalePeFacts
            {
                IsPe = true,
                Machine = machine,
                Is64BitOptionalHeader = is64,
                EntryPointRva = entryRva,
                HasClrHeader = hasClr,
                IsIlOnly = isIlOnly,
                Requires32Bit = requires32,
                LooksLikeDotNetHost = dotnetHost,
                Arch = arch,
                Detail = detail,
            };
        }
        catch (Exception ex)
        {
            return new OwnLocalePeFacts { Detail = "读取 PE 头失败：" + ex.Message };
        }
    }

    /// <summary>
    /// .NET 8+ apphost 是原生 PE（没有 CLR 头），但文件里带有 hostfxr/runtimeconfig 字符串；
    /// 这类目标实测远程 LoadLibraryW 返回 NULL，必须按「托管宿主」保守判为暂不支持，而不是误判成原生 x64。
    /// 只看文件头 2MB 与尾部 512KB，避免对大游戏做整文件扫描。
    /// </summary>
    private static bool LooksLikeDotNetHost(FileStream fs)
    {
        try
        {
            var first = ReadWindow(fs, 0, (int)Math.Min(2 * 1024 * 1024, fs.Length));
            if (ContainsAny(first)) return true;
            if (fs.Length > 2 * 1024 * 1024)
            {
                var tailLen = (int)Math.Min(512 * 1024, fs.Length);
                var tail = ReadWindow(fs, fs.Length - tailLen, tailLen);
                if (ContainsAny(tail)) return true;
            }
            return false;

            static bool ContainsAny(byte[] data)
            {
                // ASCII 与 UTF-16LE 都查；这些都是 .NET apphost/单文件宿主的特征字符串，原生游戏不会带。
                return ContainsAscii(data, "hostfxr.dll")
                       || ContainsAscii(data, ".runtimeconfig.json")
                       || ContainsUtf16(data, "hostfxr.dll");
            }
        }
        catch { return false; }
        finally { fs.Position = 0; }
    }

    private static byte[] ReadWindow(FileStream fs, long offset, int length)
    {
        var buf = new byte[length];
        fs.Position = offset;
        var read = 0;
        while (read < length)
        {
            var n = fs.Read(buf, read, length - read);
            if (n <= 0) break;
            read += n;
        }
        if (read == length) return buf;
        var trimmed = new byte[read];
        Array.Copy(buf, trimmed, read);
        return trimmed;
    }

    private static bool ContainsAscii(byte[] data, string needle)
    {
        var pattern = Encoding.ASCII.GetBytes(needle);
        return IndexOf(data, pattern) >= 0;
    }

    private static bool ContainsUtf16(byte[] data, string needle)
    {
        var pattern = Encoding.Unicode.GetBytes(needle);
        return IndexOf(data, pattern) >= 0;
    }

    private static int IndexOf(byte[] data, byte[] pattern)
    {
        if (pattern.Length == 0 || data.Length < pattern.Length) return -1;
        var first = pattern[0];
        var last = data.Length - pattern.Length;
        for (var i = 0; i <= last; i++)
        {
            if (data[i] != first) continue;
            var ok = true;
            for (var j = 1; j < pattern.Length; j++)
                if (data[i + j] != pattern[j]) { ok = false; break; }
            if (ok) return i;
        }
        return -1;
    }

    private static OwnLocaleSupportResult Unsupported(string reason, string exePath = "",
        OwnLocalePeFacts? facts = null, bool? isManaged = null) => new()
    {
        Supported = false,
        Capability = OwnLocaleCapability.Unsupported,
        Reason = reason,
        Arch = facts?.Arch ?? OwnLocaleTargetArch.Unsupported,
        IsManaged = isManaged ?? (facts is not null && (facts.HasClrHeader || facts.IsIlOnly || facts.LooksLikeDotNetHost)),
        ExePath = exePath,
    };

    private static OwnLocaleLaunchOutcome Failed(string message) => new()
    {
        Ok = false,
        Message = message,
    };

    private static bool SafeFileExists(string path)
    {
        try { return File.Exists(path); } catch { return false; }
    }
}
