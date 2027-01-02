using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Injection;

namespace GTBox.App;

/// <summary>D13：`GTBOX_RGSS_G1=1` 模式开关（默认 OFF；注入启动时读取一次，之后不热切换）。</summary>
internal static class RgssG1Mode
{
    private static readonly Lazy<bool> LazyEnabled =
        new(() => IsEnabledValue(Environment.GetEnvironmentVariable("GTBOX_RGSS_G1")));

    public static bool Enabled => LazyEnabled.Value;

    internal static bool IsEnabledValue(string? value)
        => string.Equals(value, "1", StringComparison.Ordinal);
}

/// <summary>D8：G1 模式下的悬浮层动作 → 固定命令映射（不接受任意 Ruby；speed_set 仅 2/4；全部恢复默认 → restore_all）。</summary>
internal static class RgssG1ActionMap
{
    public static bool TryMap(string? action, out string command, out string args, out string label)
    {
        command = ""; args = ""; label = "";
        var a = (action ?? "").Trim();
        switch (a)
        {
            case RgssModifier.ActionGoldAdd10000:
                command = RgssG1Commands.GoldAdd10000; label = "金钱 +10000"; return true;
            case RgssModifier.ActionToggleGod:
                command = RgssG1Commands.ToggleGod; label = "无敌开关"; return true;
            case RgssModifier.ActionToggleWall:
                command = RgssG1Commands.ToggleWall; label = "穿墙开关"; return true;
            case RgssModifier.ActionToggleNoEncounter:
                command = RgssG1Commands.ToggleNoEncounter; label = "不遇敌开关"; return true;
            case RgssModifier.ActionRestoreAll:
                command = RgssG1Commands.RestoreAll; label = "全部恢复默认（无敌/穿墙/不遇敌/移速）"; return true;
            default:
                if (a.StartsWith(RgssModifier.ActionSpeedPrefix, StringComparison.Ordinal))
                {
                    var s = a.Substring(RgssModifier.ActionSpeedPrefix.Length);
                    if (s == "2" || s == "4")
                    {
                        command = RgssG1Commands.SpeedSet; args = s; label = "移速 " + s + "×"; return true;
                    }
                }
                return false;
        }
    }
}

/// <summary>
/// D14 回退口径（结合探针 G1ModeUsed 锁 + RealGameHarness 断言"G1 使用后 AuthInit=-2019"）：
/// 只有 G1InitV2 **尚未被调用**（本地预检/注入/管道/IsStub 失败）或探针在写任何 G1 状态前拒绝配置（-2100）时，
/// 才算 G1 未建立 → 允许 legacy 回退（使用新的 AuthInit 会话密钥）。
/// 其余任何返回码（-2103/-2104/-2105/-2106/-2110/-2111/-2112 等）探针已置 G1ModeUsed，进程内 legacy AuthInit 永久 -2019，
/// 因此不自动回退（不双发）；-2111/-2112/Faulted/Unknown 尤其禁止回退。
/// </summary>
internal static class RgssG1FallbackPolicy
{
    public const int ErrorCfg = -2100;

    public static bool Allow(int? initRc) => initRc is null or ErrorCfg;
}

/// <summary>
/// 验收/测试用 G1 故障注入（Round418）：仅当设置环境变量 GTBOX_RGSS_G1_FAULT 时生效。
/// 取值：preinit（本地预检前失败=G1 未建立，允许回退）、cfg（模拟探针 -2100 拒绝配置，允许回退）、
/// 2110 / 2111 / 2112（模拟探针错误码；按 D14 均不回退 legacy）。
/// 只促使 G1 失败/回退，不增加任何能力；未设置或未知值不改变正常路径。
/// </summary>
internal static class RgssG1Fault
{
    internal static string? Read()
    {
        try { return Environment.GetEnvironmentVariable("GTBOX_RGSS_G1_FAULT")?.Trim().ToLowerInvariant(); }
        catch { return null; }
    }

    internal static bool TryApply(string? fault, out RgssG1AttachResult result)
    {
        result = new RgssG1AttachResult();
        if (string.IsNullOrEmpty(fault)) return false;
        switch (fault)
        {
            case "preinit":
                result = new RgssG1AttachResult { Error = "injected_fault=preinit", FallbackAllowed = true };
                return true;
            case "cfg":
                result = new RgssG1AttachResult
                {
                    Error = "injected_fault=-2100", InitRc = RgssG1FallbackPolicy.ErrorCfg,
                    FallbackAllowed = RgssG1FallbackPolicy.Allow(RgssG1FallbackPolicy.ErrorCfg),
                };
                return true;
            case "2110":
            case "2111":
            case "2112":
                var rc = -int.Parse(fault, CultureInfo.InvariantCulture);
                result = new RgssG1AttachResult
                {
                    Error = "injected_fault=" + rc.ToString(CultureInfo.InvariantCulture), InitRc = rc,
                    FallbackAllowed = RgssG1FallbackPolicy.Allow(rc),
                };
                return true;
            default:
                return false;
        }
    }
}

internal sealed class RgssG1AttachResult
{
    public RgssG1Client? Client { get; init; }
    public int? InitRc { get; init; }
    public string Error { get; init; } = "";
    public bool FallbackAllowed { get; init; }
}

/// <summary>
/// M4-2 产品 G1 宿主客户端（默认 OFF；GTBOX_RGSS_G1=1 且目标为 WOW64 vxace + RGSS300/301 才启用）：
/// 远程 LoadLibraryW 加载产品探针（9 导出）→ GTBoxRgssG1IsStub 必须为 0 → G1InitV2（1092B 配置；探针内部执行固定 GTBoxCheats 初始化）
/// → 宿主命名管道连接 / ping / capabilities → 固定命令 + state_read；Dispose 顺序 G1Stop → Disable → 清钥/句柄（不远程 FreeLibrary）。
/// 与 legacy Stage1 完全隔离：G1 模式下不调用任何 RGSSEval/旧 GTBoxRgssRun/RunAuth 入口。
/// </summary>
internal sealed class RgssG1Client : IDisposable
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

    internal const int ConfigSize = 1092;
    internal const uint ConfigMagic = 0x31475447; // 'GTG1'
    internal const int G1InitWaitMs = 15000;
    internal const int G1StopWaitMs = 6000;

    private IntPtr _hProcess;
    private readonly IntPtr _stopAddr;
    private readonly IntPtr _disableAddr;
    private readonly int _pid;
    private BridgeOutboundPipeServer? _server;
    private RgssG1CommandChannel? _channel;
    private bool _disposed;

    public string SessionId { get; }
    public bool Ready => !_disposed && _channel is { Ready: true };
    public bool Faulted => _channel?.Faulted ?? false;
    public bool Unknown => _channel?.Unknown ?? false;
    public RgssG1Capabilities? Capabilities => _channel?.Capabilities;
    public long Sequence => _channel?.Sequence ?? 0;

    private RgssG1Client(IntPtr hProcess, IntPtr stopAddr, IntPtr disableAddr, int pid,
        BridgeOutboundPipeServer server, RgssG1CommandChannel channel, string sessionId)
    {
        _hProcess = hProcess;
        _stopAddr = stopAddr;
        _disableAddr = disableAddr;
        _pid = pid;
        _server = server;
        _channel = channel;
        SessionId = sessionId;
    }

    internal static string BuildStatePath(string gameId)
        => Path.Combine(AppPaths.DataDir, "tmp", "rgss-g1-" + gameId + ".json");

    /// <summary>G1InitV2 配置布局（1092B）：magic/Version=2/PipeName[256]/Sid[16]/Key[32]/StatePath[256]/Flags。</summary>
    internal static byte[] BuildConfigV2(string pipeName, byte[] sid, byte[] key, string statePath)
    {
        if (string.IsNullOrEmpty(pipeName) || pipeName.Length > 255) throw new ArgumentException("PipeName 长度必须为 1..255。", nameof(pipeName));
        foreach (var ch in pipeName)
            if (ch < 0x21 || ch > 0x7E) throw new ArgumentException("PipeName 只允许可打印 ASCII。", nameof(pipeName));
        if (sid is null || sid.Length != 16) throw new ArgumentException("Sid 必须为 16 字节。", nameof(sid));
        if (key is null || key.Length != 32) throw new ArgumentException("Key 必须为 32 字节。", nameof(key));
        if (string.IsNullOrEmpty(statePath) || statePath.Length > 255) throw new ArgumentException("StatePath 长度必须为 1..255。", nameof(statePath));
        foreach (var ch in statePath)
            if (ch < 0x20) throw new ArgumentException("StatePath 不得包含控制字符。", nameof(statePath));
        var cfg = new byte[ConfigSize];
        void U32(int off, uint v) => BitConverter.TryWriteBytes(cfg.AsSpan(off, 4), v);
        U32(0, ConfigMagic);
        U32(4, 2);
        for (var i = 0; i < pipeName.Length; i++) BitConverter.TryWriteBytes(cfg.AsSpan(8 + i * 2, 2), (ushort)pipeName[i]);
        U32(8 + 512, (uint)pipeName.Length);
        Buffer.BlockCopy(sid, 0, cfg, 524, 16);
        Buffer.BlockCopy(key, 0, cfg, 540, 32);
        for (var i = 0; i < statePath.Length; i++) BitConverter.TryWriteBytes(cfg.AsSpan(572 + i * 2, 2), (ushort)statePath[i]);
        U32(572 + 512, (uint)statePath.Length);
        U32(1088, 0);
        return cfg;
    }

    /// <summary>尝试建立产品 G1 会话；任何失败都先清理本端资源再返回（FallbackAllowed 由 D14 策略判定）。</summary>
    public static async Task<RgssG1AttachResult> TryAttachAsync(Process process, string statePath)
    {
        // 验收故障注入（仅 GTBOX_RGSS_G1_FAULT 设置时）：只返回失败/回退策略，不加载/调用探针，不增加能力。
        if (RgssG1Fault.TryApply(RgssG1Fault.Read(), out var injected))
        {
            Log.Warn("RGSS G1 故障注入生效（GTBOX_RGSS_G1_FAULT）：" + injected.Error + " fallbackAllowed=" + injected.FallbackAllowed);
            return injected;
        }
        var access = ProcessCreateThread | ProcessQueryInformation | ProcessVmOperation | ProcessVmRead | ProcessVmWrite;
        var h = OpenProcess(access, false, process.Id);
        if (h == IntPtr.Zero) return new RgssG1AttachResult { Error = "open_process_failed", FallbackAllowed = true };

        IntPtr remoteDllPath = IntPtr.Zero;
        IntPtr remoteCfg = IntPtr.Zero;
        BridgeOutboundPipeServer? server = null;
        RgssG1CommandChannel? channel = null;
        var handed = false;
        var initCalled = false;
        int? initRc = null;
        try
        {
            if (!IsWow64Process(h, out var wow64) || !wow64)
                return Fail("target_not_wow64", null, true);
            // D13：仅 RGSS300/301（RGSS302 或其它模块不启用 G1，回退 legacy）。
            var before = RgssInjectionClient.GetModules(h);
            var has300 = before.Any(x => x.Name.Equals("RGSS300.dll", StringComparison.OrdinalIgnoreCase));
            var has301 = before.Any(x => x.Name.Equals("RGSS301.dll", StringComparison.OrdinalIgnoreCase));
            if (!has300 && !has301) return Fail("not_eligible_rgss300_301", null, true);

            var dllPath = RgssInjectionClient.ExtractProbeDll();
            var kernel32 = before.FirstOrDefault(x => x.Name.Equals("kernel32.dll", StringComparison.OrdinalIgnoreCase) && x.Base > 0 && x.Base <= 0xFFFFFFFFL);
            if (kernel32.Name is null) return Fail("kernel32_not_found", null, true);
            var sysWowKernel = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "SysWOW64", "kernel32.dll");
            var loadRva = RgssInjectionClient.PeExportRva(sysWowKernel, "LoadLibraryW");
            var dllBytes = Encoding.Unicode.GetBytes(dllPath + "\0");
            remoteDllPath = VirtualAllocEx(h, IntPtr.Zero, (nuint)dllBytes.Length, MemCommit | MemReserve, PageReadWrite);
            if (remoteDllPath == IntPtr.Zero) return Fail("alloc_dll_path_failed", null, true);
            if (!WriteProcessMemory(h, remoteDllPath, dllBytes, (nuint)dllBytes.Length, out _)) return Fail("write_dll_path_failed", null, true);
            long moduleBase;
            {
                var loadThread = CreateRemoteThread(h, IntPtr.Zero, UIntPtr.Zero, (IntPtr)(kernel32.Base + (long)loadRva), remoteDllPath, 0, out _);
                if (loadThread == IntPtr.Zero) return Fail("load_thread_failed", null, true);
                try
                {
                    if (WaitForSingleObject(loadThread, 8000) != WaitObject0 || !GetExitCodeThread(loadThread, out var baseCode) || baseCode == 0)
                        return Fail("load_probe_failed", null, true);
                    moduleBase = baseCode;
                }
                finally { CloseHandle(loadThread); }
            }

            var initAddr = (IntPtr)(moduleBase + (long)RgssInjectionClient.PeExportRva(dllPath, "GTBoxRgssG1InitV2"));
            var stopRva = RgssInjectionClient.PeExportRva(dllPath, "GTBoxRgssG1Stop");
            var disableRva = RgssInjectionClient.PeExportRva(dllPath, "GTBoxRgssDisable");
            var stubAddr = (IntPtr)(moduleBase + (long)RgssInjectionClient.PeExportRva(dllPath, "GTBoxRgssG1IsStub"));
            var stopAddr = (IntPtr)(moduleBase + (long)stopRva);
            var disableAddr = (IntPtr)(moduleBase + (long)disableRva);

            // D12：产品探针必须是实模式（G1IsStub=0）；失败视为未进入 G1，允许回退 legacy。
            int stubRc;
            try { stubRc = CallExport(h, stubAddr, IntPtr.Zero, 3000); }
            catch (Exception ex) { return Fail("g1_is_stub_failed: " + ex.Message, null, true); }
            if (stubRc != 0) return Fail("g1_is_stub_nonzero=" + stubRc, null, true);

            var token = BridgeSessionToken.Create();
            var sidBytes = Convert.FromHexString(token.SessionId);
            server = new BridgeOutboundPipeServer(token, requestTimeoutMs: 6500, connectTimeoutMs: 3000);
            RgssG1CommandChannel? ch = null;
            try
            {
                var sink = new RgssAuditG1Sink(AppPaths.LogsDir, () => RgssInjectionClient.ProbeVersion, () => process.Id);
                ch = new RgssG1CommandChannel(token, server, sink);
            }
            catch { ch = new RgssG1CommandChannel(token, server); }
            channel = ch;

            byte[] cfg;
            var keyCopy = token.CopyKey();
            try { cfg = BuildConfigV2(server.PipeName, sidBytes, keyCopy, statePath); }
            catch (Exception ex) { return Fail("config_invalid: " + ex.Message, null, true); }
            finally { CryptographicOperations.ZeroMemory(keyCopy); }

            remoteCfg = VirtualAllocEx(h, IntPtr.Zero, (nuint)cfg.Length, MemCommit | MemReserve, PageReadWrite);
            if (remoteCfg == IntPtr.Zero) return Fail("alloc_cfg_failed", null, true);
            if (!WriteProcessMemory(h, remoteCfg, cfg, (nuint)cfg.Length, out _)) return Fail("write_cfg_failed", null, true);

            var acceptTask = channel.WaitForConnectionAsync();
            initCalled = true;
            var initTask = Task.Run(() => CallExport(h, initAddr, remoteCfg, G1InitWaitMs));
            string? acceptErr = null;
            try { await acceptTask.WaitAsync(TimeSpan.FromSeconds(8)).ConfigureAwait(false); }
            catch (Exception ex) { acceptErr = ex.GetType().Name + ": " + ex.Message; }
            try { initRc = await initTask.ConfigureAwait(false); }
            catch (Exception ex) { acceptErr = (acceptErr is null ? "" : acceptErr + "; ") + "initTask=" + ex.GetType().Name + ": " + ex.Message; }

            if (initRc is null)
            {
                // 远程线程未确认结束（超时/异常）：结果未知，禁止回退；尽力停止。
                try { await Task.Run(() => CallExport(h, stopAddr, IntPtr.Zero, G1StopWaitMs)).ConfigureAwait(false); } catch { }
                return Fail("g1_init_unconfirmed" + (acceptErr is null ? "" : ": " + acceptErr), null, false);
            }
            if (initRc.Value != 0)
            {
                var fb = RgssG1FallbackPolicy.Allow(initRc.Value);
                return Fail("g1_init_rc=" + initRc.Value.ToString(CultureInfo.InvariantCulture) + (acceptErr is null ? "" : "; " + acceptErr), initRc.Value, fb);
            }
            try
            {
                await channel.PingAsync().WaitAsync(TimeSpan.FromSeconds(8)).ConfigureAwait(false);
                await channel.CapabilitiesAsync().WaitAsync(TimeSpan.FromSeconds(8)).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // G1InitV2=0 后首次 ping/capabilities 失败：探针已进入 G1 模式（G1ModeUsed），按 D14 不回退；执行 Stop→Disable 清理后诚实失败。
                await CleanupEstablishedAsync(h, stopAddr, disableAddr, channel, server).ConfigureAwait(false);
                channel = null; server = null;
                return Fail("g1_ready_failed: " + ex.GetType().Name + ": " + ex.Message, 0, false);
            }

            var client = new RgssG1Client(h, stopAddr, disableAddr, process.Id, server, channel, token.SessionId);
            handed = true;
            return new RgssG1AttachResult { Client = client, InitRc = 0 };
        }
        catch (Exception ex)
        {
            var fb = !initCalled || (initRc.HasValue && RgssG1FallbackPolicy.Allow(initRc));
            return new RgssG1AttachResult { InitRc = initRc, Error = ex.GetType().Name + ": " + ex.Message, FallbackAllowed = fb };
        }
        finally
        {
            if (remoteDllPath != IntPtr.Zero) { try { VirtualFreeEx(h, remoteDllPath, 0, MemRelease); } catch { } }
            if (remoteCfg != IntPtr.Zero) { try { VirtualFreeEx(h, remoteCfg, 0, MemRelease); } catch { } }
            if (!handed)
            {
                if (channel is not null) { try { await channel.DisposeAsync().ConfigureAwait(false); } catch { } }
                if (server is not null) { try { await server.DisposeAsync().ConfigureAwait(false); } catch { } }
                try { CloseHandle(h); } catch { }
            }
        }
    }

    private static RgssG1AttachResult Fail(string error, int? rc, bool fallback)
        => new() { Error = error, InitRc = rc, FallbackAllowed = fallback };

    private static async Task CleanupEstablishedAsync(IntPtr h, IntPtr stopAddr, IntPtr disableAddr,
        RgssG1CommandChannel? channel, BridgeOutboundPipeServer? server)
    {
        try
        {
            await Task.Run(() =>
            {
                try { CallExport(h, stopAddr, IntPtr.Zero, G1StopWaitMs); } catch { }
                try { CallExport(h, disableAddr, IntPtr.Zero, 2000); } catch { }
            }).ConfigureAwait(false);
        }
        catch { }
        if (channel is not null) { try { await channel.DisposeAsync().ConfigureAwait(false); } catch { } }
        if (server is not null) { try { await server.DisposeAsync().ConfigureAwait(false); } catch { } }
    }

    /// <summary>执行 G1 固定命令（命令名/参数须已由 RgssG1ActionMap 映射为白名单值）。</summary>
    public async Task<(bool ok, string code)> ExecuteCommandAsync(string name, string args, CancellationToken ct = default)
    {
        if (_disposed || _channel is null) return (false, "disposed");
        if (_channel.Unknown) return (false, "state_unknown");
        try
        {
            var resp = await _channel.CommandAsync(name, args, ct).ConfigureAwait(false);
            return (resp.Ok && resp.Code == BridgeErrorCodes.Ok, resp.Code);
        }
        catch (Exception ex)
        {
            return (false, ex.GetType().Name + ": " + ex.Message);
        }
    }

    /// <summary>G1 state_read：返回探针真实游戏状态（失败类型：RgssG1NotStartedException 可显式重试；其它异常需重建）。</summary>
    public async Task<RgssG1State> StateReadAsync(CancellationToken ct = default)
    {
        if (_disposed || _channel is null) throw new ObjectDisposedException(nameof(RgssG1Client));
        return await _channel.StateReadAsync(ct).ConfigureAwait(false);
    }

    private static int CallExport(IntPtr h, IntPtr addr, IntPtr argPtr, uint waitMs)
    {
        if (h == IntPtr.Zero || addr == IntPtr.Zero) throw new InvalidOperationException("无效句柄/导出地址。");
        var th = CreateRemoteThread(h, IntPtr.Zero, UIntPtr.Zero, addr, argPtr, 0, out _);
        if (th == IntPtr.Zero) throw new InvalidOperationException("CreateRemoteThread failed err=" + Marshal.GetLastWin32Error());
        try
        {
            if (WaitForSingleObject(th, waitMs) != WaitObject0) throw new TimeoutException("remote export timeout " + waitMs + "ms");
            if (!GetExitCodeThread(th, out var code)) throw new InvalidOperationException("GetExitCodeThread failed");
            return unchecked((int)code);
        }
        finally { try { CloseHandle(th); } catch { } }
    }

    /// <summary>
    /// D15：G1Stop（有界 6s，失败记录 g1_stop_fail）→ GTBoxRgssDisable（2s）→ 释放通道/服务端/句柄；不远程 FreeLibrary。
    /// 与 legacy 一致：若目标进程已退出（正常关闭时序），记录 stop_skip/disable_skip(target_exited) 而非误报 WARN。
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var h = _hProcess;
        _hProcess = IntPtr.Zero;
        if (h != IntPtr.Zero)
        {
            var exited = IsTargetExited(h);
            try
            {
                var stopRc = _stopAddr != IntPtr.Zero ? CallExport(h, _stopAddr, IntPtr.Zero, G1StopWaitMs) : -1;
                if (stopRc != 0)
                {
                    if (exited || IsTargetExited(h))
                    {
                        Log.Info("RGSS G1 停止跳过：目标进程已退出（探针随进程消失）");
                        RgssAudit.Write("stop_skip", SessionId, "auto:dispose", result: "target_exited",
                            probeVersion: RgssInjectionClient.ProbeVersion, pid: _pid, transport: RgssAudit.G1Transport);
                    }
                    else
                    {
                        Log.Warn($"RGSS G1 停止未确认（rc={stopRc}）；继续软禁用（DLL 驻留至游戏退出）");
                        RgssAudit.Write("g1_stop_fail", SessionId, "auto:dispose", result: "timeout_or_error",
                            probeVersion: RgssInjectionClient.ProbeVersion, pid: _pid,
                            note: "rc=" + stopRc.ToString(CultureInfo.InvariantCulture), transport: RgssAudit.G1Transport);
                    }
                }
            }
            catch (Exception ex)
            {
                if (exited || IsTargetExited(h))
                {
                    Log.Info("RGSS G1 停止跳过：目标进程已退出（探针随进程消失）");
                    RgssAudit.Write("stop_skip", SessionId, "auto:dispose", result: "target_exited",
                        probeVersion: RgssInjectionClient.ProbeVersion, pid: _pid, transport: RgssAudit.G1Transport);
                }
                else
                {
                    Log.Warn("RGSS G1 停止异常：" + ex.Message);
                    RgssAudit.Write("g1_stop_fail", SessionId, "auto:dispose", result: "exception",
                        probeVersion: RgssInjectionClient.ProbeVersion, pid: _pid, note: ex.Message, transport: RgssAudit.G1Transport);
                }
            }
            try
            {
                var disableRc = _disableAddr != IntPtr.Zero ? CallExport(h, _disableAddr, IntPtr.Zero, 2000) : -1;
                if (disableRc == 0)
                {
                    RgssAudit.Write("disable", SessionId, "auto:dispose", result: "ok",
                        probeVersion: RgssInjectionClient.ProbeVersion, pid: _pid, transport: RgssAudit.G1Transport);
                }
                else if (exited || IsTargetExited(h))
                {
                    Log.Info("RGSS G1 软禁用跳过：目标进程已退出（探针随进程消失）");
                    RgssAudit.Write("disable_skip", SessionId, "auto:dispose", result: "target_exited",
                        probeVersion: RgssInjectionClient.ProbeVersion, pid: _pid, transport: RgssAudit.G1Transport);
                }
                else
                {
                    Log.Warn("RGSS G1 软禁用未确认（rc=" + disableRc + "）；已关闭句柄");
                    RgssAudit.Write("disable_fail", SessionId, "auto:dispose", result: "timeout_or_error",
                        probeVersion: RgssInjectionClient.ProbeVersion, pid: _pid,
                        note: "rc=" + disableRc.ToString(CultureInfo.InvariantCulture), transport: RgssAudit.G1Transport);
                }
            }
            catch (Exception ex)
            {
                if (exited || IsTargetExited(h))
                {
                    Log.Info("RGSS G1 软禁用跳过：目标进程已退出（探针随进程消失）");
                    RgssAudit.Write("disable_skip", SessionId, "auto:dispose", result: "target_exited",
                        probeVersion: RgssInjectionClient.ProbeVersion, pid: _pid, transport: RgssAudit.G1Transport);
                }
                else
                {
                    Log.Warn("RGSS G1 软禁用异常：" + ex.Message);
                    RgssAudit.Write("disable_fail", SessionId, "auto:dispose", result: "exception",
                        probeVersion: RgssInjectionClient.ProbeVersion, pid: _pid, note: ex.Message, transport: RgssAudit.G1Transport);
                }
            }
            try { CloseHandle(h); } catch { }
        }
        try { if (_channel is not null) _channel.DisposeAsync().AsTask().GetAwaiter().GetResult(); } catch { }
        try { if (_server is not null) _server.DisposeAsync().AsTask().GetAwaiter().GetResult(); } catch { }
        _channel = null;
        _server = null;
    }

    private static bool IsTargetExited(IntPtr h)
    {
        try { return GetExitCodeProcess(h, out var state) && state != StillActive; } catch { return false; }
    }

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
}
