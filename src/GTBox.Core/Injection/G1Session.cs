using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using GTBox.Core.Launching;

namespace GTBox.Core.Injection;

/// <summary>
/// G1 会话编排选项（Round97）：自动建立 token/命名管道会话、注入原生 bootstrap、等待 HMAC 握手回执，
/// 失败/超时回滚并可选等待目标优雅退出。仅用于单机离线自有程序。
/// </summary>
public sealed class G1SessionOptions
{
    public string ExecutablePath { get; set; } = "";
    public string? Arguments { get; set; }
    public string? WorkingDirectory { get; set; }

    /// <summary>可选：显式指定 bootstrap DLL；默认按目标位数取 &lt;BootstrapBaseDirectory&gt;\g1\{x64,x86}\gtbox_g1_bootstrap.dll。</summary>
    public string? BootstrapDllPath { get; set; }

    /// <summary>默认 bootstrap 基目录；省略时为 AppContext.BaseDirectory（产品布局 g1\ 所在目录）。</summary>
    public string? BootstrapBaseDirectory { get; set; }

    public TimeSpan InjectionTimeout { get; set; } = TimeSpan.FromSeconds(10);
    public TimeSpan HandshakeTimeout { get; set; } = TimeSpan.FromSeconds(10);
    public TimeSpan ExitTimeout { get; set; } = TimeSpan.FromSeconds(5);
    public bool InheritEnvironment { get; set; } = true;

    /// <summary>true 时等待目标退出（自测目标支持优雅退出事件）；真实游戏通常应保持 false。</summary>
    public bool WaitForTargetExit { get; set; } = false;

    /// <summary>握手失败/超时/等待退出超时时是否终止目标（默认 true，失败必须回滚）。</summary>
    public bool TerminateOnFailure { get; set; } = true;

    /// <summary>是否启用自测目标的优雅退出事件（GTBOX_G1_GRACEFUL=1）；真实目标会忽略该环境变量。</summary>
    public bool GracefulShutdownEvent { get; set; } = true;

    /// <summary>
    /// 是否在握手时执行真实桥命令 `command(g1.echo)`（Round98，GTBOX_G1_BRIDGE_CMD=1）：
    /// ping→capabilities→command→shutdown；默认 false 保持 Round96/97 的 3 步握手（3 条审计）不变。
    /// </summary>
    public bool EnableBridgeCommand { get; set; } = false;

    /// <summary>桥命令 g1.echo 的参数（默认 gtbox-g1）；宿主 gate 返回 echo:&lt;args&gt;。</summary>
    public string BridgeCommandArgs { get; set; } = "gtbox-g1";

    public IDictionary<string, string>? EnvironmentOverrides { get; set; }
    public bool KeepTempFiles { get; set; }
}

/// <summary>原生 bootstrap 回写的握手状态（已按其 HMAC 验签结果采信；不含密钥）。</summary>
public sealed class G1HandshakeInfo
{
    public string Stage { get; init; } = "";
    public bool PingOk { get; init; }
    public bool CapabilitiesOk { get; init; }
    public bool CommandOk { get; init; }
    public bool CommandSkipped { get; init; }
    public string? CommandPayload { get; init; }
    public bool ShutdownOk { get; init; }
    public string? CapabilitiesPayload { get; init; }
    public int CapabilitiesBytes { get; init; }
    public bool StopEventSignaled { get; init; }
    public long NativeElapsedMs { get; init; }
    public string? Error { get; init; }
    public string? FailedOperation { get; init; }
    public string RawJson { get; init; } = "";
}

/// <summary>G1 会话结果：成功包含 PID/架构/bootstrap/模块基址/线程/握手/审计/归属；失败含阶段、回滚事实。</summary>
public sealed class G1SessionResult
{
    public bool Success { get; init; }
    public string Stage { get; init; } = "";
    public string? Error { get; init; }
    public int ProcessId { get; init; }
    public string TargetArch { get; init; } = "";
    public string SessionId { get; init; } = "";
    public string BootstrapDllPath { get; init; } = "";
    public long ModuleBase { get; init; }
    public uint InjectionThreadId { get; init; }
    public bool EntryGateUsed { get; init; }
    public long InjectionElapsedMs { get; init; }
    public G1HandshakeInfo? Handshake { get; init; }
    public IReadOnlyList<BridgeAuditRecord> Audit { get; init; } = Array.Empty<BridgeAuditRecord>();
    public bool ShutdownRequested { get; init; }
    /// <summary>注入后捕获的目标归属（PID+创建 FILETIME+镜像路径+会话）；无法捕获时为 null。</summary>
    public OwnedProcessIdentity? ProcessIdentity { get; init; }
    public bool TargetExited { get; init; }
    public int? TargetExitCode { get; init; }
    public bool RolledBack { get; init; }
    public string? RollbackDetail { get; init; }
    public string? StatusJson { get; init; }
    public long ElapsedMs { get; init; }
}

/// <summary>
/// G1 会话生命周期（Round97）：
/// <list type="number">
/// <item>创建 BridgeSessionToken/BridgeSessionGate/BridgePipeServer，生成会话密钥（只经目标进程环境变量传递）；</item>
/// <item>按目标位数选择 bundled bootstrap，用 EarlyInjector 挂起创建→入口闸门→注入→放行；</item>
/// <item>等待原生端 GTB1/HMAC 的 ping→capabilities→shutdown 握手状态文件；</item>
/// <item>握手失败/超时/等待退出超时：按捕获的 OwnedProcessIdentity 校验后安全终止目标，返回回滚事实；</item>
/// <item>成功后可选等待目标退出；临时状态目录默认清理；不写游戏文件。</item>
/// </list>
/// </summary>
public static class G1Session
{
    private const uint ProcessQueryLimitedInformation = 0x1000;

    public static string ResolveBootstrapPath(string arch, string? baseDirectory = null)
        => Path.Combine(string.IsNullOrWhiteSpace(baseDirectory) ? AppContext.BaseDirectory : baseDirectory,
            "g1", arch, "gtbox_g1_bootstrap.dll");

    public static G1SessionResult Launch(G1SessionOptions? options)
    {
        if (options is null) throw new ArgumentNullException(nameof(options));
        var sw = Stopwatch.StartNew();
        var exeInput = options.ExecutablePath?.Trim() ?? "";
        if (exeInput.Length == 0)
            return Fail("InvalidTarget", "未指定要启动/注入的目标程序。", sw);
        string exe;
        try { exe = Path.GetFullPath(exeInput); }
        catch (Exception ex) { return Fail("InvalidTarget", "目标路径无效：" + ex.Message, sw); }
        if (!File.Exists(exe))
            return Fail("TargetNotFound", "找不到要启动的程序：" + exe, sw);

        var arch = OwnLocaleLauncher.DetectTargetArchitecture(exe, out var archDetail);
        if (arch == OwnLocaleTargetArch.Unsupported)
            return Fail("UnsupportedArchitecture", "不支持的目标程序位数：" + archDetail + "（目前仅支持 x86 / x64）。", sw);
        var archName = arch == OwnLocaleTargetArch.X64 ? "x64" : "x86";

        string bootstrap;
        if (!string.IsNullOrWhiteSpace(options.BootstrapDllPath))
        {
            try { bootstrap = Path.GetFullPath(options.BootstrapDllPath.Trim()); }
            catch (Exception ex) { return Fail("InvalidBootstrap", "bootstrap 路径无效：" + ex.Message, sw, archName); }
        }
        else
        {
            bootstrap = ResolveBootstrapPath(archName, options.BootstrapBaseDirectory);
        }
        if (!File.Exists(bootstrap))
            return Fail("MissingBootstrap", "找不到与目标位数匹配的 G1 bootstrap DLL：" + bootstrap, sw, archName, bootstrap: bootstrap);

        var token = BridgeSessionToken.Create();
        var key = token.CopyKey();
        var audit = new List<BridgeAuditRecord>();
        var gate = new BridgeSessionGate(
            token,
            commandHandler: req => req.Name switch
            {
                "g1.echo" => BridgeOperationResult.Success("echo:" + req.Args),
                "g1.host_info" => BridgeOperationResult.Success(
                    $"{{\"host_pid\":{Environment.ProcessId},\"host_arch\":\"{(Environment.Is64BitProcess ? "x64" : "x86")}\",\"session_id\":\"{token.SessionId}\"}}"),
                _ => BridgeOperationResult.Failure(BridgeErrorCodes.Forbidden),
            },
            allowedCommands: new[] { "g1.echo", "g1.host_info" },
            auditSink: r => { lock (audit) audit.Add(r); });
        var server = new BridgePipeServer(token, gate);
        var tempDir = Path.Combine(Path.GetTempPath(), "gtbox-g1", token.SessionId);
        var statusPath = Path.Combine(tempDir, "status.json");
        Process? proc = null;
        try
        {
            Directory.CreateDirectory(tempDir);
            server.Start();
            var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (options.EnvironmentOverrides is not null)
            {
                foreach (var kv in options.EnvironmentOverrides)
                    if (!string.IsNullOrEmpty(kv.Key)) env[kv.Key] = kv.Value ?? "";
            }
            // 会话必需变量最后写入，调用方不能覆盖。
            env["GTBOX_G1_PIPE"] = server.PipeName;
            env["GTBOX_G1_SESSION"] = token.SessionId;
            env["GTBOX_G1_KEY"] = Convert.ToHexString(key).ToLowerInvariant();
            env["GTBOX_G1_STATUS"] = statusPath;
            env["GTBOX_G1_GRACEFUL"] = options.GracefulShutdownEvent ? "1" : "0";
            env["GTBOX_G1_BRIDGE_CMD"] = options.EnableBridgeCommand ? "1" : "0";
            if (options.EnableBridgeCommand)
                env["GTBOX_G1_BRIDGE_ARGS"] = options.BridgeCommandArgs ?? "gtbox-g1";

            var inject = EarlyInjector.Launch(new EarlyInjectorOptions
            {
                ExecutablePath = exe,
                Arguments = options.Arguments,
                WorkingDirectory = options.WorkingDirectory,
                PayloadDllPath = bootstrap,
                InjectionTimeout = options.InjectionTimeout,
                InheritEnvironment = options.InheritEnvironment,
                EnvironmentOverrides = env,
                TerminateOnFailure = options.TerminateOnFailure,
            });
            if (!inject.Success)
            {
                var snap = SnapshotAudit(audit);
                return new G1SessionResult
                {
                    Success = false,
                    Stage = inject.Stage,
                    Error = inject.Error,
                    ProcessId = inject.ProcessId,
                    TargetArch = archName,
                    SessionId = token.SessionId,
                    BootstrapDllPath = bootstrap,
                    ModuleBase = inject.ModuleBase,
                    InjectionThreadId = inject.InjectionThreadId,
                    EntryGateUsed = inject.EntryGateUsed,
                    InjectionElapsedMs = inject.ElapsedMs,
                    Audit = snap,
                    ShutdownRequested = gate.ShutdownRequested,
                    ElapsedMs = sw.ElapsedMilliseconds,
                };
            }

            var pid = inject.ProcessId;
            OwnedProcessIdentity? identity = null;
            try
            {
                proc = Process.GetProcessById(pid);
                if (OwnedProcessIdentity.TryCapture(proc, out var captured, out _)) identity = captured;
            }
            catch (ArgumentException)
            {
                proc = null;
            }

            // ── 等待握手状态文件 ──
            string statusRaw = "";
            G1HandshakeInfo? handshake = null;
            var hsSw = Stopwatch.StartNew();
            while (hsSw.Elapsed < options.HandshakeTimeout)
            {
                if (TryReadHandshake(statusPath, out statusRaw, out handshake)) break;
                if (proc is null || HasExited(proc))
                {
                    // 目标已退出：再读一次状态（可能刚写完），否则按 TargetExitedBeforeHandshake 处理。
                    TryReadHandshake(statusPath, out statusRaw, out handshake);
                    break;
                }
                Thread.Sleep(25);
            }
            if (handshake is null)
                TryReadHandshake(statusPath, out statusRaw, out handshake);

            if (handshake is null)
            {
                var exitedBefore = proc is null || HasExited(proc);
                var rolledBack = false;
                var rollbackDetail = "";
                if (!exitedBefore && options.TerminateOnFailure)
                {
                    rolledBack = SafeTerminate(pid, identity, out rollbackDetail);
                    if (proc is not null) exitedBefore = HasExited(proc);
                }
                return new G1SessionResult
                {
                    Success = false,
                    Stage = exitedBefore && !rolledBack ? "TargetExitedBeforeHandshake" : "HandshakeTimeout",
                    Error = exitedBefore && !rolledBack
                        ? "目标在完成 G1 握手前已退出（未写入状态文件）。"
                        : $"在 {options.HandshakeTimeout.TotalMilliseconds:F0} ms 内未收到原生 bootstrap 的握手状态文件。",
                    ProcessId = pid,
                    TargetArch = archName,
                    SessionId = token.SessionId,
                    BootstrapDllPath = bootstrap,
                    ModuleBase = inject.ModuleBase,
                    InjectionThreadId = inject.InjectionThreadId,
                    EntryGateUsed = inject.EntryGateUsed,
                    InjectionElapsedMs = inject.ElapsedMs,
                    Audit = SnapshotAudit(audit),
                    ShutdownRequested = gate.ShutdownRequested,
                    ProcessIdentity = identity,
                    TargetExited = exitedBefore,
                    TargetExitCode = exitedBefore ? TryGetExitCode(pid) : null,
                    RolledBack = rolledBack,
                    RollbackDetail = rollbackDetail.Length > 0 ? rollbackDetail : null,
                    StatusJson = statusRaw.Length > 0 ? statusRaw : null,
                    ElapsedMs = sw.ElapsedMilliseconds,
                };
            }

            var handshakeOk = handshake.Stage == "ok" && handshake.PingOk && handshake.CapabilitiesOk &&
                handshake.ShutdownOk && (!options.EnableBridgeCommand || handshake.CommandOk);
            if (!handshakeOk)
            {
                var exited = proc is null || HasExited(proc);
                var rolledBack = false;
                var rollbackDetail = "";
                if (!exited && options.TerminateOnFailure)
                {
                    rolledBack = SafeTerminate(pid, identity, out rollbackDetail);
                    if (proc is not null) exited = HasExited(proc);
                }
                return new G1SessionResult
                {
                    Success = false,
                    Stage = "HandshakeFailed",
                    Error = $"{handshake.Stage}: {handshake.Error ?? "原生握手未成功"}",
                    ProcessId = pid,
                    TargetArch = archName,
                    SessionId = token.SessionId,
                    BootstrapDllPath = bootstrap,
                    ModuleBase = inject.ModuleBase,
                    InjectionThreadId = inject.InjectionThreadId,
                    EntryGateUsed = inject.EntryGateUsed,
                    InjectionElapsedMs = inject.ElapsedMs,
                    Handshake = handshake,
                    Audit = SnapshotAudit(audit),
                    ShutdownRequested = gate.ShutdownRequested,
                    ProcessIdentity = identity,
                    TargetExited = exited,
                    TargetExitCode = exited ? TryGetExitCode(pid) : null,
                    RolledBack = rolledBack,
                    RollbackDetail = rollbackDetail.Length > 0 ? rollbackDetail : null,
                    StatusJson = statusRaw,
                    ElapsedMs = sw.ElapsedMilliseconds,
                };
            }

            // ── 握手成功：可选等待目标退出 ──
            var exitedAfter = proc is null || HasExited(proc);
            int? exitCode = null;
            if (options.WaitForTargetExit)
            {
                var exitSw = Stopwatch.StartNew();
                while (!exitedAfter && exitSw.Elapsed < options.ExitTimeout)
                {
                    Thread.Sleep(25);
                    exitedAfter = proc is null || HasExited(proc);
                }
                if (exitedAfter)
                {
                    exitCode = TryGetExitCode(pid);
                }
                else
                {
                    var rolledBack = false;
                    var rollbackDetail = "";
                    if (options.TerminateOnFailure)
                    {
                        rolledBack = SafeTerminate(pid, identity, out rollbackDetail);
                        if (proc is not null) exitedAfter = HasExited(proc);
                    }
                    return new G1SessionResult
                    {
                        Success = false,
                        Stage = "TargetExitTimeout",
                        Error = $"握手成功但目标在 {options.ExitTimeout.TotalMilliseconds:F0} ms 内未退出。",
                        ProcessId = pid,
                        TargetArch = archName,
                        SessionId = token.SessionId,
                        BootstrapDllPath = bootstrap,
                        ModuleBase = inject.ModuleBase,
                        InjectionThreadId = inject.InjectionThreadId,
                        EntryGateUsed = inject.EntryGateUsed,
                        InjectionElapsedMs = inject.ElapsedMs,
                        Handshake = handshake,
                        Audit = SnapshotAudit(audit),
                        ShutdownRequested = gate.ShutdownRequested,
                        ProcessIdentity = identity,
                        TargetExited = exitedAfter,
                        TargetExitCode = exitedAfter ? TryGetExitCode(pid) : null,
                        RolledBack = rolledBack,
                        RollbackDetail = rollbackDetail.Length > 0 ? rollbackDetail : null,
                        StatusJson = statusRaw,
                        ElapsedMs = sw.ElapsedMilliseconds,
                    };
                }
            }
            else if (exitedAfter)
            {
                exitCode = TryGetExitCode(pid);
            }

            return new G1SessionResult
            {
                Success = true,
                Stage = "ok",
                ProcessId = pid,
                TargetArch = archName,
                SessionId = token.SessionId,
                BootstrapDllPath = bootstrap,
                ModuleBase = inject.ModuleBase,
                InjectionThreadId = inject.InjectionThreadId,
                EntryGateUsed = inject.EntryGateUsed,
                InjectionElapsedMs = inject.ElapsedMs,
                Handshake = handshake,
                Audit = SnapshotAudit(audit),
                ShutdownRequested = gate.ShutdownRequested,
                ProcessIdentity = identity,
                TargetExited = exitedAfter,
                TargetExitCode = exitCode,
                RolledBack = false,
                StatusJson = statusRaw,
                ElapsedMs = sw.ElapsedMilliseconds,
            };
        }
        finally
        {
            proc?.Dispose();
            try { server.DisposeAsync().AsTask().GetAwaiter().GetResult(); } catch { }
            CryptographicOperations.ZeroMemory(key);
            if (!options.KeepTempFiles)
            {
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
            }
        }
    }

    private static G1SessionResult Fail(string stage, string error, Stopwatch sw,
        string targetArch = "", string? bootstrap = null)
        => new()
        {
            Success = false,
            Stage = stage,
            Error = error,
            TargetArch = targetArch,
            BootstrapDllPath = bootstrap ?? "",
            ElapsedMs = sw.ElapsedMilliseconds,
        };

    private static IReadOnlyList<BridgeAuditRecord> SnapshotAudit(List<BridgeAuditRecord> audit)
    {
        lock (audit) return audit.ToArray();
    }

    private static bool TryReadHandshake(string statusPath, out string raw, out G1HandshakeInfo? info)
    {
        raw = "";
        info = null;
        try
        {
            if (!File.Exists(statusPath)) return false;
            var text = File.ReadAllText(statusPath);
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;
            var stage = GetString(root, "stage");
            if (string.IsNullOrEmpty(stage)) return false;
            string? GetStr(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            var ping = GetStr("ping") ?? "";
            var capabilities = GetStr("capabilities") ?? "";
            var command = GetStr("command") ?? "";
            var shutdown = GetStr("shutdown") ?? "";
            var bytes = root.TryGetProperty("capabilitiesBytes", out var b) && b.TryGetInt32(out var bi) ? bi : 0;
            var nativeMs = root.TryGetProperty("elapsedMs", out var em) && em.TryGetInt64(out var emi) ? emi : 0;
            var stopSignaled = root.TryGetProperty("stopEventSignaled", out var se) && se.ValueKind == JsonValueKind.True;
            info = new G1HandshakeInfo
            {
                Stage = stage,
                PingOk = ping == "ok",
                CapabilitiesOk = capabilities == "ok",
                CommandOk = command == "ok",
                CommandSkipped = command == "skipped" || command.Length == 0,
                CommandPayload = GetStr("commandPayload"),
                ShutdownOk = shutdown == "ok",
                CapabilitiesPayload = GetStr("capabilitiesPayload"),
                CapabilitiesBytes = bytes,
                StopEventSignaled = stopSignaled,
                NativeElapsedMs = nativeMs,
                Error = GetStr("error"),
                FailedOperation = GetStr("failedOperation"),
                RawJson = text,
            };
            raw = text;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool HasExited(Process proc)
    {
        try { return proc.HasExited; }
        catch { return true; }
    }

    private static string? GetString(JsonElement root, string name)
        => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? TryGetExitCode(int pid)
    {
        var handle = OpenProcess(ProcessQueryLimitedInformation, false, (uint)pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            if (!GetExitCodeProcess(handle, out var code)) return null;
            return unchecked((int)code);
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    /// <summary>仅当捕获到的 OwnedProcessIdentity 仍与当前 PID 匹配（或无法捕获身份时按刚创建的 PID）才终止。</summary>
    private static bool SafeTerminate(int pid, OwnedProcessIdentity? identity, out string detail)
    {
        detail = "";
        try
        {
            using var proc = Process.GetProcessById(pid);
            if (identity is not null && !identity.Matches(proc))
            {
                detail = "identity mismatch: refused to terminate";
                return false;
            }
            proc.Kill(entireProcessTree: true);
            if (!proc.WaitForExit(3000))
            {
                detail = "kill requested but process did not exit within 3000 ms";
                return false;
            }
            detail = "terminated";
            return true;
        }
        catch (ArgumentException)
        {
            detail = "process already exited";
            return false;
        }
        catch (Exception ex)
        {
            detail = ex.GetType().Name + ": " + ex.Message;
            return false;
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);
}
