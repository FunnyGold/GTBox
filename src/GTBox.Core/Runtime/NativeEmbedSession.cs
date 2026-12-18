using System.Diagnostics;
using System.Runtime.InteropServices;
using GTBox.Core.Launching;
using GTBox.Core.Models;

namespace GTBox.Core.Runtime;

/// <summary>
/// 原生游戏窗口嵌入：启动进程 → 等主窗口 → 去标题栏/边框 + WS_CHILD → SetParent 到宿主子窗口。
/// 只负责 Win32 部分，宿主 HWND 由界面层提供。
/// </summary>
public sealed class NativeEmbedSession : IDisposable
{
    public GameEntry Game { get; }
    public Process Process { get; }
    public IntPtr GameHwnd { get; private set; }
    public IntPtr HostHwnd { get; private set; }
    public bool IsEmbedded { get; private set; }
    public string? FullscreenWarning { get; private set; }

    /// <summary>
    /// 游戏进程是否**不是** DPI 感知的（Windows 会替它按系统缩放虚拟化）。
    /// 这种时候窗口要按逻辑像素设，否则内容比面板大、点击会偏。
    /// </summary>
    public bool GameIsDpiUnaware { get; private set; }

    /// <summary>
    /// 游戏的**设计比例**（16:9 = 1.778 之类）。&gt;0 时缩放一律按它来：
    /// 窗口始终保持这个比例，在面板里居中留黑边 —— 这样游戏按原生比例渲染，不会被面板压扁。
    /// </summary>
    public double DesignAspect { get; init; }

    /// <summary>这次是接管了已经在跑的游戏窗口（而不是新启动的）。</summary>
    public bool AdoptedExisting { get; init; }

    /// <summary>本次启动时传给游戏的分辨率（物理像素），界面用来显示/排查。</summary>
    public (int width, int height) LastLaunchSize { get; init; }

    /// <summary>嵌入时刻游戏窗口的宽高比（用于等比缩放）；0 表示未知。</summary>
    public double GameAspect { get; private set; }

    private long _styleBefore;
    private long _exStyleBefore;
    private bool _disposed;

    private NativeEmbedSession(GameEntry game, Process process, IntPtr hwnd)
    {
        Game = game;
        Process = process;
        GameHwnd = hwnd;
        _styleBefore = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
        _exStyleBefore = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
    }


    /// <summary>启动游戏并等主窗口出现。timeout 默认 90 秒（Ren'Py/引擎冷启动、杀软扫描都可能慢）。</summary>
    public static async Task<NativeEmbedSession> StartAsync(GameEntry game, TimeSpan? timeout = null,
        CancellationToken ct = default, string extraArgs = "",
        int launchWidth = 0, int launchHeight = 0)
    {
        if (string.IsNullOrWhiteSpace(game.ExePath) || !File.Exists(game.ExePath))
            throw new FileNotFoundException("找不到游戏 exe：" + game.ExePath);

        // 嵌入的前提是"窗口模式"：Unity/Godot 默认可能是独占全屏，SetParent 进去会显示异常。
        // 这两个引擎都认命令行窗口化参数，启动时带上就不会以全屏跑。
        var embedArgs = EmbedDisplay.UnitArgs(game.EngineId,
            launchWidth > 0 ? launchWidth : 1280,
            launchHeight > 0 ? launchHeight : 720);
        var launchSize = (launchWidth > 0 ? launchWidth : 1280, launchHeight > 0 ? launchHeight : 720);
        if (!string.IsNullOrWhiteSpace(extraArgs))
            embedArgs = string.IsNullOrWhiteSpace(embedArgs) ? extraArgs : embedArgs + " " + extraArgs;

        // 已经在跑？直接接管，别再起第二个。
        // 实测：A Small Village 这类单实例 Unity 游戏，第二次启动会立刻 exit=0，
        // 宿主只会报"游戏启动后退出了（exit=0）"，看着像 GTBox 坏了。
        if (TryAdoptRunning(game, out var adopted) && adopted is not null)
        {
            Log.Info($"检测到 {Path.GetFileName(game.ExePath)} 已在运行，直接接管现有窗口");
            return new NativeEmbedSession(game, adopted, adopted.MainWindowHandle)
            {
                LastLaunchSize = launchSize,
                AdoptedExisting = true,
                DesignAspect = launchSize.Item2 > 0 ? (double)launchSize.Item1 / launchSize.Item2 : 0
            };
        }

        var useLocale = game.RunInJapanese;
        string? localeConfig = null;
        ProcessStartInfo psi;
        if (useLocale)
        {
            // 日语区：走 Locale Emulator。Process.Start 返回的是 LEProc（它会等待游戏退出），不是游戏本体，
            // 因此下面必须轮询找到新启动的真实游戏进程；窗口、嵌入与退避重试全部针对该目标进程。
            localeConfig = LoadLocaleEmulatorPath();
            psi = LocaleEmulator.BuildStartInfo(game, localeConfig, embedArgs, out var leError)
                  ?? throw new InvalidOperationException(leError);
        }
        else
        {
            // 默认 UseShellExecute=false：实测 shell 启动在本机会卡几十秒（新拷贝的大 exe 尤其明显），
            // 直接 CreateProcess 秒开。只有直接启动失败（如需要提权）才退回 shell。
            psi = new ProcessStartInfo
            {
                FileName = game.ExePath,
                WorkingDirectory = Path.GetDirectoryName(game.ExePath)!,
                UseShellExecute = false
            };
            if (embedArgs.Length > 0) psi.Arguments = embedArgs;
        }

        Process? proc = null;
        Process? launcher = null;
        if (useLocale)
        {
            (proc, launcher) = await StartViaLocaleEmulatorAsync(game, localeConfig, embedArgs, TimeSpan.FromSeconds(30), ct);
        }
        else
        {
            // Process.Start 在杀软扫描大 exe 时可能阻塞几十秒；放后台线程，避免卡死界面
            var startTask = Task.Run(() =>
            {
                try { return Process.Start(psi); }
                catch
                {
                    // 少数游戏要求 shell 启动（提权/关联），退回老方式
                    var shellPsi = new ProcessStartInfo
                    {
                        FileName = psi.FileName,
                        WorkingDirectory = psi.WorkingDirectory,
                        Arguments = psi.Arguments,
                        UseShellExecute = true
                    };
                    return Process.Start(shellPsi);
                }
            });
            var started = await Task.WhenAny(startTask, Task.Delay(TimeSpan.FromSeconds(45), ct));
            if (started == startTask && startTask.Result is { } direct)
            {
                proc = direct;
            }
            else
            {
                // Process.Start 迟迟不返回：多半是大 exe / 杀软首次扫描（新拷贝的游戏常见）。
                // 不要再杀那个"迟到的进程"（它可能就是游戏本体），改为按 exe 名接管已经在跑的那个。
                var exeName = Path.GetFileNameWithoutExtension(game.ExePath);
                for (var i = 0; i < 30 && proc is null; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        proc = Process.GetProcessesByName(exeName)
                            .FirstOrDefault(p => !p.HasExited);
                    }
                    catch { }
                    if (proc is null) await Task.Delay(500, ct);
                }
                // 迟到的启动任务以后成功了也别乱杀：只在接管失败（真没起来）时兜底清理
                _ = startTask.ContinueWith(t =>
                {
                    try { if (t.Status == TaskStatus.Faulted) { /* 失败无需清理 */ } }
                    catch { }
                }, TaskScheduler.Default);
                if (proc is null)
                    throw new TimeoutException("启动游戏进程超时（可能被安全软件扫描），请稍后重试");
            }
        }

        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(90));
        var gameHwnd = IntPtr.Zero;
        var retriedAfterQuickExit = false;
        try
        {
            while (DateTime.UtcNow < deadline)
            {
                ct.ThrowIfCancellationRequested();
                if (proc.HasExited)
                {
                    // 实测：刚关掉游戏就立刻再点「运行」，单实例/带锁的游戏会立刻 exit=0（锁还没释放）。
                    // 等 3 秒重试一次，能救掉这类"用户手快了"的情况。
                    if (proc.ExitCode == 0 && !retriedAfterQuickExit)
                    {
                        retriedAfterQuickExit = true;
                        Log.Warn("游戏启动后立刻退出（exit=0）：可能是上一个实例还没完全释放，等 3 秒重试一次");
                        await Task.Delay(3000, ct);
                        try
                        {
                            if (useLocale)
                            {
                                // 旧 LEProc 等的是旧目标；先收掉它，再按同一套流程启动并找到新的真实目标。
                                CleanupProcessTree(launcher);
                                launcher = null;
                                (proc, launcher) = await StartViaLocaleEmulatorAsync(game, localeConfig, embedArgs, TimeSpan.FromSeconds(30), ct);
                                deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
                                continue;
                            }
                            var retry = Process.Start(psi);
                            if (retry is not null && !retry.HasExited)
                            {
                                proc = retry;
                                deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
                                continue;
                            }
                        }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception ex) { Log.Warn("重试启动失败：" + ex.Message); }
                    }
                    var tail = GameLogTail.Read(game);
                    if (!string.IsNullOrWhiteSpace(tail)) Log.Warn("游戏日志：\n" + tail);
                    var exitMessage = proc.ExitCode == 0
                        ? "游戏启动后自己退出了（exit=0）：常见原因是它已经在跑（单实例游戏会直接退出），" +
                          "或需要先在本机正常跑通一次（缺运行库/要过登入器）"
                        : "游戏启动后退出了（exit=" + proc.ExitCode + "），可能缺运行库或被安全软件拦下";
                    if (useLocale) exitMessage = "Locale Emulator 启动的" + exitMessage;
                    throw new InvalidOperationException(exitMessage + (string.IsNullOrWhiteSpace(tail) ? "" : "\n\n" + tail));
                }
                proc.Refresh();
                // RGSS / 部分引擎的 MainWindowHandle 可能指向隐藏外壳：优先枚举真实可见窗口
                gameHwnd = PickGameWindow(proc);
                if (gameHwnd == IntPtr.Zero) gameHwnd = proc.MainWindowHandle;
                if (gameHwnd != IntPtr.Zero) break;
                await Task.Delay(400, ct);
            }
            if (gameHwnd == IntPtr.Zero)
            {
                try { proc.Kill(true); } catch { }
                throw new TimeoutException("等不到游戏主窗口（可能启动很慢或被安全软件拦截）");
            }
            // RGSS VX Ace 的窗口会早于引擎首帧初始化出现；若宿主立刻 SetParent/改窗口样式，实测偶发停在黑屏。
            // 等引擎把首帧/标题画面初始化稳定后再把窗口交给宿主嵌入。
            if (game.EngineId == "vxace")
            {
                await Task.Delay(6000, ct);
                if (proc.HasExited) throw new InvalidOperationException("游戏在初始化期间退出了");
                if (!IsWindow(gameHwnd)) throw new InvalidOperationException("游戏窗口在初始化期间消失");
            }
            return new NativeEmbedSession(game, proc, gameHwnd)
            {
                LastLaunchSize = launchSize,
                DesignAspect = launchSize.Item2 > 0 ? (double)launchSize.Item1 / launchSize.Item2 : 0
            };
        }
        catch
        {
            // 失败/超时/取消：清理本会话启动的真实目标，以及仍存活的 LEProc（连同其进程树），不留孤儿。
            try { if (!proc.HasExited) { proc.Kill(true); proc.WaitForExit(3000); } } catch { }
            CleanupProcessTree(launcher);
            throw;
        }
    }

    private static string LoadLocaleEmulatorPath()
    {
        try { return SettingsStore.Load().LocaleEmulatorPath ?? ""; }
        catch { return ""; }
    }

    /// <summary>结束并释放一个由本会话启动的进程；kill=true 时连同子进程树。已退出或已释放的进程忽略。</summary>
    private static void CleanupProcessTree(Process? proc)
    {
        if (proc is null) return;
        try
        {
            if (!proc.HasExited)
            {
                proc.Kill(true);
                proc.WaitForExit(3000);
            }
        }
        catch { }
        try { proc.Dispose(); } catch { }
    }

    private static HashSet<int> SnapshotPids()
    {
        var set = new HashSet<int>();
        try
        {
            foreach (var p in Process.GetProcesses())
            {
                try { set.Add(p.Id); }
                finally { try { p.Dispose(); } catch { } }
            }
        }
        catch { }
        return set;
    }

    /// <summary>
    /// 用 LEProc 启动游戏，并轮询找到本次新出现的真实目标进程。
    /// 匹配规则：优先可执行文件完整路径等于 game.ExePath；路径读不到时退化为进程名（不含扩展名）相同；
    /// 启动前已拍下 PID 快照，旧进程、LEProc 自己与当前宿主一律排除。失败/超时/取消时清理本次启动的 LEProc 进程树。
    /// </summary>
    private static async Task<(Process Target, Process Launcher)> StartViaLocaleEmulatorAsync(
        GameEntry game, string? configuredPath, string extraArguments, TimeSpan waitTimeout, CancellationToken ct)
    {
        var exeFull = Path.GetFullPath(game.ExePath);
        var exeName = Path.GetFileNameWithoutExtension(game.ExePath);
        var before = SnapshotPids();
        var psi = LocaleEmulator.BuildStartInfo(game, configuredPath, extraArguments, out var leError)
                  ?? throw new InvalidOperationException(leError);

        Process? launcher;
        try { launcher = Process.Start(psi); }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                "以日语区启动失败：" + ex.Message + "（请确认 Locale Emulator 安装完整并检查 LEProc.exe 的权限）", ex);
        }
        if (launcher is null)
            throw new InvalidOperationException("以日语区启动失败：系统未返回 Locale Emulator 进程信息。");

        try
        {
            var deadline = DateTime.UtcNow + waitTimeout;
            while (DateTime.UtcNow < deadline)
            {
                ct.ThrowIfCancellationRequested();
                Process? exact = null;
                Process? fallback = null;
                try
                {
                    foreach (var p in Process.GetProcesses())
                    {
                        if (p.Id == launcher.Id || p.Id == Environment.ProcessId || before.Contains(p.Id))
                        {
                            p.Dispose();
                            continue;
                        }
                        string? path = null;
                        try { path = p.MainModule?.FileName; } catch { }
                        if (!string.IsNullOrEmpty(path))
                        {
                            var matched = false;
                            try { matched = string.Equals(Path.GetFullPath(path), exeFull, StringComparison.OrdinalIgnoreCase); }
                            catch { }
                            if (matched) exact = p;
                            else p.Dispose();
                            continue;
                        }
                        // 路径不可读：先记一个按进程名匹配的候选；同一轮里若另有完整路径匹配则优先用它。
                        if (fallback is null && string.Equals(p.ProcessName, exeName, StringComparison.OrdinalIgnoreCase))
                            fallback = p;
                        else
                            p.Dispose();
                    }
                }
                catch { }
                if (exact is not null)
                {
                    try { fallback?.Dispose(); } catch { }
                    return (exact, launcher);
                }
                if (fallback is not null) return (fallback, launcher);
                if (launcher.HasExited)
                {
                    var code = -1;
                    try { code = launcher.ExitCode; } catch { }
                    throw new InvalidOperationException(
                        "Locale Emulator 启动器已退出（exit=" + code + "），未能找到新启动的游戏进程。"
                        + "请检查 LE 的 Run in Japanese 配置（LEConfig.xml）、游戏路径与安全软件拦截。");
                }
                await Task.Delay(120, ct);
            }
            throw new TimeoutException("Locale Emulator 未能在 " + (int)waitTimeout.TotalSeconds
                + " 秒内启动游戏进程（LEProc 可能弹出了配置/错误窗口，或游戏被安全软件拦截）。");
        }
        catch
        {
            CleanupProcessTree(launcher);
            throw;
        }
    }
    /// <summary>嵌到宿主的子窗口里。宿主窗口要做成 WS_CHILD 才能被正确合成。</summary>
    public (bool ok, string message) Embed(IntPtr host)
    {
        if (GameHwnd == IntPtr.Zero || !IsWindow(GameHwnd))
            return (false, "游戏窗口已不存在");

        // 全屏窗口嵌进来会黑屏/错位；先尝试把它"降级成窗口"（无边框全屏大多数能救），救不了才拒绝
        if (IsLikelyFullScreen(GameHwnd) && !TryDerestrictFullscreen(GameHwnd) && IsLikelyFullScreen(GameHwnd))
        {
            FullscreenWarning = "游戏是独占全屏（D3D 独占，改不了窗口样式）。请先在游戏里按 Alt+Enter 切成窗口模式，再点「重新嵌入」。";
            return (false, FullscreenWarning!);
        }

        // 记下游戏窗口的宽高比（等比缩放时用）。
        // 注意：如果这个比例**恰好等于我们启动时给的分辨率**，说明它就是"我们摆的"，
        // 不是游戏原生比例；这种时候按"填满面板"处理（游戏自己会适配），否则会被莫名加上黑边。
        try
        {
            if (GetWindowRect(GameHwnd, out var wr) && wr.Right > wr.Left && wr.Bottom > wr.Top)
            {
                var aspect = (double)(wr.Right - wr.Left) / (wr.Bottom - wr.Top);
                var launchAspect = LastLaunchSize.height > 0
                    ? (double)LastLaunchSize.width / LastLaunchSize.height
                    : 0;
                var trustworthy = EmbedDisplay.IsTrustworthyAspect(aspect, launchAspect);
                GameAspect = trustworthy ? aspect : 0;   // 0 = 没有可信的原生比例 → 填满面板
                Log.Info($"嵌入宽高比：窗口 {aspect:0.000}，启动 {launchAspect:0.000} → " +
                         (trustworthy ? "按原生比例等比" : "按填满面板处理"));
            }
        }
        catch { }

        HostHwnd = host;
        long style = _styleBefore;
        style &= ~(WS_CAPTION | WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_SYSMENU | WS_POPUP | WS_BORDER | WS_DLGFRAME);
        style |= WS_CHILD | WS_VISIBLE | WS_CLIPCHILDREN | WS_CLIPSIBLINGS;
        SetWindowLongPtr(GameHwnd, GWL_STYLE, new IntPtr(style));
        // 让样式生效（否则标题栏/边框可能还留着）
        SetWindowPos(GameHwnd, IntPtr.Zero, 0, 0, 0, 0,
            SWP_FRAMECHANGED | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER);

        var prev = SetParent(GameHwnd, host);
        if (prev == IntPtr.Zero && Marshal.GetLastWin32Error() != 0)
        {
            // 样式已经改成 WS_CHILD 了，不还原的话游戏窗口会变成没有标题栏、挪不动的残废窗口
            RestoreStyle();
            return (false, "SetParent 失败（错误码 " + Marshal.GetLastWin32Error() + "）");
        }

        IsEmbedded = true;
        GameIsDpiUnaware = GetProcessDpiAwareness(GameHwnd) == 0;
        MoveWindow(GameHwnd, _lastX, _lastY, Math.Max(64, _lastWidth), Math.Max(64, _lastHeight), true);
        SetForegroundWindow(GameHwnd);
        return (true, "已嵌入游戏窗口");
    }

    private int _lastWidth = 800, _lastHeight = 600;
    // 记住摆放的位置：ReapplyChrome（去标题栏）也会 MoveWindow，不能重新变成 (0,0)
    private int _lastX, _lastY;

    /// <summary>把窗口样式还原成嵌入前的样子（嵌入失败时用）。</summary>
    private void RestoreStyle()
    {
        try
        {
            SetWindowLongPtr(GameHwnd, GWL_STYLE, new IntPtr(_styleBefore));
            SetWindowPos(GameHwnd, IntPtr.Zero, 0, 0, 0, 0,
                SWP_FRAMECHANGED | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER);
        }
        catch { }
    }

    /// <summary>
    /// 找"同一个 exe 且已经有窗口"的进程。找到就接管（复用它的窗口），避免单实例游戏被二次启动后自己退出。
    /// 路径能读到时必须一致，防止把别的目录里的同名游戏认成这个。
    /// </summary>
    private static bool TryAdoptRunning(GameEntry game, out Process? proc)
    {
        proc = null;
        var scanned = 0;
        var readable = 0;
        var sameName = 0;
        try
        {
            var full = Path.GetFullPath(game.ExePath);
            var nameNoExt = Path.GetFileNameWithoutExtension(game.ExePath);
            // 不依赖 GetProcessesByName：实测在宿主进程里它返回 0 个（同名进程明明在跑）。
            // 这里枚举所有进程、按可执行文件完整路径匹配，最可靠。
            foreach (var p in Process.GetProcesses())
            {
                scanned++;
                try
                {
                    if (p.Id == Environment.ProcessId) continue;
                    string? path = null;
                    try { path = p.MainModule?.FileName; if (path is not null) readable++; } catch { }
                    try { if (string.Equals(p.ProcessName, nameNoExt, StringComparison.OrdinalIgnoreCase)) sameName++; } catch { }
                    if (path is null || !string.Equals(Path.GetFullPath(path), full, StringComparison.OrdinalIgnoreCase))
                        continue;
                    var hwnd = p.MainWindowHandle;
                    Log.Info($"[接管检查] 命中 pid={p.Id} hwnd=0x{hwnd.ToInt64():X}");
                    if (hwnd == IntPtr.Zero) continue;   // 还在启动、还没有主窗口
                    proc = p;
                    return true;
                }
                catch { }
            }
            Log.Info($"[接管检查] 扫描 {scanned} 个进程，可读路径 {readable}，同名 {sameName}，未命中 {Path.GetFileName(game.ExePath)}");
            // 正常桌面会话有几百个进程；只看到很少说明当前环境限制了进程枚举（沙箱/受限令牌），
            // 这时"检测已在运行"必然失效，但功能本身没错 —— 记一条便于排查。
            if (scanned < 50)
                Log.Warn($"当前环境只可见 {scanned} 个进程：进程枚举被限制，「检测已在运行」的接管功能在此环境无效");

        }
        catch (Exception ex) { Log.Warn("接管检查失败：" + ex.Message); }
        return false;
    }

    /// <summary>
    /// 读游戏进程的 DPI 感知级别（Win10 1703+ 的 GetProcessDpiAwareness）。
    /// 返回 0=Unaware（会被系统虚拟化）、1=System aware、2=PerMonitor aware；拿不到时返回 -1。
    /// </summary>
    public static int GetProcessDpiAwareness(IntPtr hwnd)
    {
        try
        {
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == 0) return -1;
            var proc = System.Diagnostics.Process.GetProcessById((int)pid);
            var handle = proc.Handle;
            var hr = SHCoreGetProcessDpiAwareness(handle, out var awareness);
            return hr == 0 ? awareness : -1;
        }
        catch { return -1; }
    }

    [DllImport("shcore.dll")] private static extern int SHCoreGetProcessDpiAwareness(IntPtr hProcess, out int awareness);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

    /// <summary>把键盘焦点交给游戏窗口（嵌入后 GTBox 会抢焦点，游戏可能收不到按键）。</summary>
    public void FocusGame()
    {
        if (!IsEmbedded || GameHwnd == IntPtr.Zero) return;
        try { SetForegroundWindow(GameHwnd); } catch { }
    }

    /// <summary>有些引擎启动后会自己把标题栏/边框加回来：重新去一次。</summary>
    public void ReapplyChrome()
    {
        if (!IsEmbedded) return;
        try
        {
            var style = _styleBefore & ~(WS_CAPTION | WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_SYSMENU | WS_POPUP | WS_BORDER | WS_DLGFRAME);
            style |= WS_CHILD | WS_VISIBLE | WS_CLIPCHILDREN | WS_CLIPSIBLINGS;
            SetWindowLongPtr(GameHwnd, GWL_STYLE, new IntPtr(style));
            SetWindowPos(GameHwnd, IntPtr.Zero, 0, 0, 0, 0,
                SWP_FRAMECHANGED | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER);
            MoveWindow(GameHwnd, _lastX, _lastY, _lastWidth, _lastHeight, true);
        }
        catch { }
    }

    /// <summary>
    /// 把游戏窗口放进 width×height 的面板。
    /// stretch=false 时按嵌入时的宽高比等比缩放并居中（留黑边），避免画面变形/裁切。
    /// </summary>
    public void Resize(int width, int height, bool stretch = true,
        int calibrationOffsetX = 0, int calibrationOffsetY = 0, int calibrationScalePercent = 100)
    {
        (int x, int y, int width, int height) box;
        // 优先锁定嵌入时观察到的可信游戏原生比例：有些引擎不认启动参数、按自己的分辨率开窗
        // （例如 4:3/16:10），此时仍按启动面板比例 FitAspect 会把画面错误拉伸。GameAspect=0 表示
        // 窗口比例等于启动比例或不可信，这时才回退到 DesignAspect。
        var lockedAspect = GameAspect > 0 ? GameAspect : DesignAspect;
        if (lockedAspect > 0 && !stretch)
        {
            // 锁定设计比例：不放大到面板，按比例放进去并居中（黑边看起来才对称）
            var (w, h) = EmbedDisplay.FitAspect(lockedAspect, width, height);
            box = ((width - w) / 2, (height - h) / 2, w, h);
        }
        else
        {
            var srcW = GameAspect > 0 ? (int)Math.Round(GameAspect * 1000) : 0;
            var srcH = srcW > 0 ? 1000 : 0;
            box = EmbedDisplay.Fit(srcW, srcH, width, height, stretch);
        }
        box = EmbedDisplay.ApplyCalibration(box.x, box.y, box.width, box.height, width, height,
            calibrationOffsetX, calibrationOffsetY, calibrationScalePercent);
        _lastWidth = box.width;
        _lastHeight = box.height;
        _lastX = box.x;
        _lastY = box.y;
        if (!IsEmbedded) return;
        try { MoveWindow(GameHwnd, _lastX, _lastY, box.width, box.height, true); } catch { }
    }

    /// <summary>
    /// 强制重排：把游戏窗口按「缩小一点 → 回目标尺寸」来回抖几次。
    /// 多数引擎（Unity/Godot）在收到 <c>WM_SIZE</c> 后会重建渲染目标/交换链，
    /// 用来解决"游戏自己存了分辨率偏好、嵌入后仍按旧尺寸渲染"的情况。
    /// 返回实际发出的尺寸序列（方便测试与日志）。
    /// </summary>
    public IReadOnlyList<(int width, int height)> ForceRelayout(int rounds = 3)
    {
        var sent = new List<(int, int)>();
        if (!IsEmbedded) return sent;
        var targetW = Math.Max(64, _lastWidth);
        var targetH = Math.Max(64, _lastHeight);
        foreach (var (w, h) in RelayoutPlan(targetW, targetH, rounds))
        {
            try
            {
                MoveWindow(GameHwnd, _lastX, _lastY, w, h, true);
                sent.Add((w, h));
                Thread.Sleep(70);   // Core 不是 WPF，别用 Dispatcher；70ms 足够消息泵处理 WM_SIZE
            }
            catch { break; }
        }
        // 最后一定落回目标尺寸
        try { MoveWindow(GameHwnd, _lastX, _lastY, targetW, targetH, true); } catch { }
        return sent;
    }

    /// <summary>
    /// 单步重排：把窗口摆成 width×height（只发一次 WM_SIZE）。
    /// 给界面的"异步节奏"用——界面上不能在 UI 线程 Thread.Sleep，要 Await 间隔。
    /// </summary>
    public void ApplyRelayoutStep(int width, int height)
    {
        if (!IsEmbedded) return;
        try { MoveWindow(GameHwnd, _lastX, _lastY, Math.Max(64, width), Math.Max(64, height), true); } catch { }
    }

    /// <summary>这次嵌入的目标尺寸（给异步重排收尾用）。</summary>
    public (int width, int height) TargetSize => (_lastWidth, _lastHeight);

    /// <summary>
    /// 重排用的尺寸序列：以目标尺寸为基准，每次先减 2 像素再回到目标，重复 rounds 轮。
    /// 抽出纯函数是为了能确定性自测（不依赖真实窗口）。
    /// </summary>
    public static IReadOnlyList<(int width, int height)> RelayoutPlan(int targetW, int targetH, int rounds = 3)
    {
        var w = Math.Max(64, targetW);
        var h = Math.Max(64, targetH);
        var list = new List<(int, int)>();
        for (var i = 0; i < Math.Clamp(rounds, 1, 6); i++)
        {
            list.Add((Math.Max(64, w - 2), Math.Max(64, h - 2)));
            list.Add((w, h));
        }
        return list;
    }

    /// <summary>解除父子关系并还原窗口样式（游戏变成独立窗口继续跑）。</summary>
    public void Detach()
    {
        if (!IsEmbedded) return;
        try
        {
            SetParent(GameHwnd, IntPtr.Zero);
            SetWindowLongPtr(GameHwnd, GWL_STYLE, new IntPtr(_styleBefore));
            SetWindowLongPtr(GameHwnd, GWL_EXSTYLE, new IntPtr(_exStyleBefore));
            ShowWindow(GameHwnd, SW_SHOW);
            MoveWindow(GameHwnd, 80, 80, _lastWidth, _lastHeight, true);
        }
        catch { }
        IsEmbedded = false;
        HostHwnd = IntPtr.Zero;
    }

    public void Stop(bool killGame)
    {
        if (killGame)
        {
            try
            {
                if (!Process.HasExited)
                {
                    // 先请游戏自己正常退出/落盘；等 2.5 秒仍不退出才强杀进程树，降低存档写到一半被终止的风险。
                    try { if (GameHwnd != IntPtr.Zero && IsWindow(GameHwnd)) PostMessage(GameHwnd, 0x0010, IntPtr.Zero, IntPtr.Zero); } catch { }
                    if (!Process.WaitForExit(2500))
                    {
                        try { if (!Process.HasExited) { Process.Kill(true); Process.WaitForExit(5000); } } catch { }
                    }
                }
            }
            catch { }
        }
        else
        {
            Detach();
        }
        try { Process.Dispose(); } catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { Detach(); } catch { }
        try { if (!Process.HasExited) Stop(true); } catch { }
        try { Process.Dispose(); } catch { }
    }

    // ── Win32 ──

    /// <summary>枚举该进程的可见窗口，挑面积最大的那个（有些引擎的 MainWindowHandle 指向隐藏外壳）。</summary>
    private static IntPtr PickGameWindow(Process proc)
    {
        IntPtr best = IntPtr.Zero;
        long bestArea = 0;
        try
        {
            EnumWindows((h, _) =>
            {
                GetWindowThreadProcessId(h, out var pid);
                if (pid != (uint)proc.Id) return true;
                if (!IsWindowVisible(h)) return true;
                if (!GetWindowRect(h, out var r)) return true;
                long area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
                if (area > bestArea) { bestArea = area; best = h; }
                return true;
            }, IntPtr.Zero);
        }
        catch { }
        return bestArea > 10000 ? best : IntPtr.Zero;
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
    private const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
    private const long WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000, WS_MINIMIZEBOX = 0x00020000,
        WS_MAXIMIZEBOX = 0x00010000, WS_SYSMENU = 0x00080000, WS_POPUP = unchecked((int)0x80000000),
        WS_BORDER = 0x00800000, WS_DLGFRAME = 0x00400000,
        WS_CHILD = 0x40000000, WS_VISIBLE = 0x10000000, WS_CLIPCHILDREN = 0x02000000, WS_CLIPSIBLINGS = 0x04000000;
    private const int SW_SHOW = 5;
    private const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOZORDER = 0x0004, SWP_FRAMECHANGED = 0x0020;
    /// <summary>ShowWindow：还原被最大化的窗口。</summary>
    private const int SW_RESTORE = 9;
    /// <summary>标准带边框窗口样式（去掉 WS_POPUP 后用它恢复边框）。</summary>
    private const long WS_OVERLAPPEDWINDOW = 0x00CF0000;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public int dwFlags;
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);
    [DllImport("user32.dll")] private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value);
    [DllImport("user32.dll")] private static extern bool MoveWindow(IntPtr hWnd, int x, int y, int w, int h, bool repaint);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

    /// <summary>
    /// 把"无边框全屏"降级成普通窗口：还原窗口、去掉 WS_POPUP、恢复边框，再摆成 80% 屏幕大小。
    /// 返回是否动过样式（真正的独占全屏通常无效——那种只能游戏内切窗口）。
    /// </summary>
    public static bool TryDerestrictFullscreen(IntPtr hwnd)
    {
        try
        {
            long style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
            if ((style & WS_POPUP) == 0 && IsLikelyFullScreen(hwnd) is false) return false;
            ShowWindow(hwnd, SW_RESTORE);
            var fixedStyle = (style & ~(long)WS_POPUP) | WS_OVERLAPPEDWINDOW;
            SetWindowLongPtr(hwnd, GWL_STYLE, new IntPtr(fixedStyle));
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
                SWP_FRAMECHANGED | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER);
            // 摆成屏幕 80%（够让引擎重建渲染目标，也不需要用户手动拖）
            var mon = MonitorFromWindow(hwnd, 2);
            if (mon != IntPtr.Zero)
            {
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (GetMonitorInfo(mon, ref mi))
                {
                    var m = mi.rcWork;
                    var w = Math.Max(640, (int)((m.Right - m.Left) * 0.8));
                    var h = Math.Max(480, (int)((m.Bottom - m.Top) * 0.8));
                    var x = m.Left + ((m.Right - m.Left) - w) / 2;
                    var y = m.Top + ((m.Bottom - m.Top) - h) / 2;
                    MoveWindow(hwnd, x, y, w, h, true);
                    Log.Info($"已把全屏窗口降级为窗口：{w}×{h} @({x},{y})");
                }
            }
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn("解除全屏失败：" + ex.Message);
            return false;
        }
    }

    /// <summary>窗口矩形≈显示器矩形 → 判定为全屏（独占或边框全屏），不适合嵌入。</summary>
    public static bool IsLikelyFullScreen(IntPtr hwnd)
    {
        try
        {
            if (!GetWindowRect(hwnd, out var wr)) return false;
            var mon = MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
            if (mon == IntPtr.Zero) return false;
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(mon, ref mi)) return false;
            var m = mi.rcMonitor;
            return Math.Abs(wr.Left - m.Left) <= 2 && Math.Abs(wr.Top - m.Top) <= 2 &&
                   Math.Abs(wr.Right - m.Right) <= 2 && Math.Abs(wr.Bottom - m.Bottom) <= 2;
        }
        catch { return false; }
    }
}
