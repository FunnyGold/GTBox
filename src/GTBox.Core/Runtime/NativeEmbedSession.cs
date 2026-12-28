using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using GTBox.Core.Injection;
using GTBox.Core.Launching;
using GTBox.Core.Models;

namespace GTBox.Core.Runtime;

/// <summary>已运行且主窗口可用的同 exe 游戏候选（只读快照；供显式「附加运行中游戏…」选择/确认）。</summary>
public sealed record RunningGameCandidate(int Pid, string Title, IntPtr WindowHandle, DateTime? StartedAt);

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
    /// <summary>游戏被嵌入宿主/被宿主 Resize 之前的真实客户区宽度（Embed 时、TryRecoverGameWindow 重嵌时更新）；用于「对齐游戏分辨率」。</summary>
    public int InitialClientWidth { get; private set; }
    public int InitialClientHeight { get; private set; }

    /// <summary>
    /// 游戏的**设计比例**（16:9 = 1.778 之类）。&gt;0 时缩放一律按它来：
    /// 窗口始终保持这个比例，在面板里居中留黑边 —— 这样游戏按原生比例渲染，不会被面板压扁。
    /// </summary>
    public double DesignAspect { get; init; }

    /// <summary>这次是接管了已经在跑的游戏窗口（而不是新启动的）。</summary>
    public bool AdoptedExisting { get; init; }

    /// <summary>启动器自己退出后，本次改由它新产生的同根子进程作为真实游戏进程（被侵犯的勇者IV 等启动器壳）。</summary>
    public bool TookOverLauncherChild { get; }

    /// <summary>发生启动器→子进程接管时，原启动器 PID；否则为 0。</summary>
    public int LauncherPid { get; }

    /// <summary>启动器快速退出且确认没有可接管子进程后，是否执行过唯一一次重试。</summary>
    public bool RetriedLaunch { get; }

    /// <summary>本次启动时传给游戏的分辨率（物理像素），界面用来显示/排查。</summary>
    public (int width, int height) LastLaunchSize { get; init; }

    /// <summary>嵌入时刻游戏窗口的宽高比（用于等比缩放）；0 表示未知。</summary>
    public double GameAspect { get; private set; }

    private long _styleBefore;
    private long _exStyleBefore;
    private bool _disposed;
    private readonly LaunchState? _launch;
    private readonly List<OwnedChildProcess> _ownedChildren = new();
    private readonly long _sessionStartTimestamp = Stopwatch.GetTimestamp();
    private bool _stopMetricRecorded;

    /// <summary>G1 诊断：本会话通过 OwnedChildProcess 托管的启动次数（opt-in 时为 1 或重试后的 2；adopted existing 为 0）。</summary>
    public int OwnedChildrenCount => _ownedChildren.Count;

    private NativeEmbedSession(GameEntry game, Process process, IntPtr hwnd, LaunchState? launch = null,
        int launcherPid = 0, bool tookOverLauncherChild = false, bool retriedLaunch = false,
        IReadOnlyList<OwnedChildProcess>? ownedChildren = null)
    {
        Game = game;
        Process = process;
        GameHwnd = hwnd;
        _launch = launch;
        LauncherPid = launcherPid;
        TookOverLauncherChild = tookOverLauncherChild;
        RetriedLaunch = retriedLaunch;
        if (ownedChildren is { Count: > 0 }) _ownedChildren.AddRange(ownedChildren);
        _styleBefore = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
        _exStyleBefore = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
    }

    /// <summary>G1/G4：默认启用 OwnedChildProcess（挂起创建+Job）；显式 GTBOX_OWNED_LAUNCH=0/false 可退回旧 Process.Start。日区 OwnLocale 路径不在此列。</summary>
    private static bool OwnedLaunchOptIn()
    {
        var v = Environment.GetEnvironmentVariable("GTBOX_OWNED_LAUNCH");
        if (string.IsNullOrWhiteSpace(v)) return true;
        return !(v == "0" || string.Equals(v, "false", StringComparison.OrdinalIgnoreCase));
    }

    private static List<OwnedChildProcess> SnapshotOwned(List<OwnedChildProcess> owned)
    {
        lock (owned) { return owned.ToList(); }
    }

    private static void DisposeOwnedChildren(IEnumerable<OwnedChildProcess> owned)
    {
        foreach (var o in owned) { try { o.Dispose(); } catch { } }
    }

    /// <summary>G1 opt-in：挂起创建并绑定 Job/身份；失败返回 null，由调用方回退旧 Process.Start。</summary>
    private static Process? TryStartOwned(ProcessStartInfo psi, List<OwnedChildProcess> owned)
    {
        try
        {
            if (OwnedChildProcess.TryStartSuspended(psi, out var child, out var err) && child is not null)
            {
                lock (owned) { owned.Add(child); }
                Log.Info("G1 OwnedJob：CREATE_SUSPENDED 启动并绑定 Job/身份 PID=" + SafePid(child.Process));
                return child.Process;
            }
            Log.Warn("G1 OwnedJob：挂起创建失败，回退 Process.Start：" + err);
        }
        catch (Exception ex) { Log.Warn("G1 OwnedJob：挂起创建异常，回退 Process.Start：" + ex.Message); }
        return null;
    }

    private void DetachOwnedChildren()
    {
        foreach (var owned in _ownedChildren)
        {
            var pid = SafePid(owned.Process);
            try
            {
                if (owned.DetachAndRelease(out var error))
                    Log.Info("G1 OwnedJob：已脱离自有进程（清除 KILL_ON_JOB_CLOSE）PID=" + pid);
                else
                    Log.Warn("G1 OwnedJob：脱离自有进程失败 PID=" + pid + "：" + error);
            }
            catch (Exception ex) { Log.Warn("G1 OwnedJob：脱离自有进程异常 PID=" + pid + "：" + ex.Message); }
        }
        _ownedChildren.Clear();
    }

    private void RecordStopMetric(bool killGame)
    {
        if (_stopMetricRecorded) return;
        _stopMetricRecorded = true;
        var alreadyExited = false;
        if (killGame && !AdoptedExisting)
        {
            try { alreadyExited = HasActuallyExited(Process, out _); } catch { alreadyExited = false; }
        }
        try
        {
            if (alreadyExited)
                EmbedMetrics.TryRecordStopExited(Game.Id, Game.EngineId,
                    EmbedMetrics.ElapsedMs(_sessionStartTimestamp), _ownedChildren.Count, "cleanup");
            else
                EmbedMetrics.TryRecordStop(AdoptedExisting, killGame, Game.Id, Game.EngineId,
                    EmbedMetrics.ElapsedMs(_sessionStartTimestamp), _ownedChildren.Count,
                    AdoptedExisting ? "adopted" : (killGame ? "kill" : "detach"));
        }
        catch { }
    }


    /// <summary>启动游戏并等主窗口出现。timeout 默认 90 秒（Ren'Py/引擎冷启动、杀软扫描都可能慢）。</summary>
    public static async Task<NativeEmbedSession> StartAsync(GameEntry game, TimeSpan? timeout = null,
        CancellationToken ct = default, string extraArgs = "",
        int launchWidth = 0, int launchHeight = 0)
    {
        if (string.IsNullOrWhiteSpace(game.ExePath) || !File.Exists(game.ExePath))
            throw new FileNotFoundException("找不到游戏 exe：" + game.ExePath);
        var metricStart = Stopwatch.GetTimestamp();

        // 每次 StartAsync（含 adopt/日区/普通启动）递增；旧取消清理循环遇到新 launch generation 必须停止，避免误杀新会话接管的旧进程。
        var launchGeneration = Interlocked.Increment(ref _launchGeneration);
        // 嵌入的前提是"窗口模式"：Unity/Godot 默认可能是独占全屏，SetParent 进去会显示异常。
        // 这两个引擎都认命令行窗口化参数，启动时带上就不会以全屏跑。
        var embedArgs = EmbedDisplay.UnitArgs(game.EngineId,
            launchWidth > 0 ? launchWidth : 1280,
            launchHeight > 0 ? launchHeight : 720);
        var launchSize = (launchWidth > 0 ? launchWidth : 1280, launchHeight > 0 ? launchHeight : 720);
        if (!string.IsNullOrWhiteSpace(extraArgs))
            embedArgs = string.IsNullOrWhiteSpace(embedArgs) ? extraArgs : embedArgs + " " + extraArgs;
        var ownedLaunch = OwnedLaunchOptIn();
        var launchedOwned = new List<OwnedChildProcess>();

        // 已经在跑？直接接管，别再起第二个。
        // 实测：A Small Village 这类单实例 Unity 游戏，第二次启动会立刻 exit=0，
        // 宿主只会报"游戏启动后退出了（exit=0）"，看着像 GTBox 坏了。
        var useLocale = game.RunInJapanese;
        if (TryAdoptRunning(game, out var adopted) && adopted is not null)
        {
            if (useLocale)
            {
                // 自研日区启动只对 GTBox 新建并注入的进程生效；接管已在运行的普通实例不能算“日区启动”。
                adopted.Dispose();
                throw new InvalidOperationException(
                    "检测到该游戏已在运行：自研日区启动只能对 GTBox 新建的进程生效，请先关闭正在运行的游戏，再以日区启动。");
            }
            Log.Info($"检测到 {Path.GetFileName(game.ExePath)} 已在运行，直接接管现有窗口");
            // P1-Kirikiri：优先用与 StartAsync 相同的窗口挑选（严格→放宽 owner→可用 MainWindowHandle）。
            // 直接落到 MainWindowHandle 会拿到 Kirikiri 0×0 的 TApplication 壳，而不是 TTVPWindowForm。
            var adoptedHwnd = PickGameWindow(adopted);
            if (adoptedHwnd == IntPtr.Zero) adoptedHwnd = UsableMainWindowHandle(adopted);
            if (adoptedHwnd == IntPtr.Zero) adoptedHwnd = adopted.MainWindowHandle;
            EmbedMetrics.TryRecordLaunch(true, game.Id, game.EngineId, EmbedMetrics.ElapsedMs(metricStart),
                adoptedExisting: true, ownedChildren: 0, note: "adopted");
            return new NativeEmbedSession(game, adopted, adoptedHwnd)
            {
                LastLaunchSize = launchSize,
                AdoptedExisting = true,
                DesignAspect = launchSize.Item2 > 0 ? (double)launchSize.Item1 / launchSize.Item2 : 0
            };
        }

        // 仅 Naninovel 0 字节 Settings：启动前改名备份让游戏重建；失败只告警，不阻塞。
        NaninovelEmptySettingsGuard.TryHeal(game.ExePath);
        // 默认 UseShellExecute=false：实测 shell 启动在本机会卡几十秒（新拷贝的大 exe 尤其明显），
        // 直接 CreateProcess 秒开。只有直接启动失败（如需要提权）才退回 shell。
        var rootDir = Path.GetDirectoryName(Path.GetFullPath(game.ExePath))!;
        // 启动前快照：PID→创建时间。之后只接受“不在快照里、创建时间晚于本次启动”的同根进程，
        // 避免把用户先前就在跑的游戏/工具当成启动器子进程接管或清理。
        var snapshot = await Task.Run(() => CaptureLaunchSnapshot(rootDir), ct);
        var psi = new ProcessStartInfo
        {
            FileName = game.ExePath,
            WorkingDirectory = Path.GetDirectoryName(game.ExePath)!,
            UseShellExecute = false
        };
        if (embedArgs.Length > 0) psi.Arguments = embedArgs;

        Process? proc = null;
        if (useLocale)
        {
            // 自研日区启动（GTBox.Locale）：后台线程同步等进程内回执（最长约 25 秒）；
            // 只有回执自洽且实测 ACP=932 / LCID=0x0411 才算成功，失败时 launcher 已终止刚创建的进程。
            var locale = await Task.Run(() => OwnLocaleSupport.LaunchProcess(game, embedArgs), ct);
            if (!locale.Ok || locale.Process is null)
                throw new InvalidOperationException(locale.Message);
            proc = locale.Process;
        }
        else
        {
            // Process.Start 在杀软扫描大 exe 时可能阻塞几十秒；放后台线程，避免卡死界面
            var exeName = Path.GetFileNameWithoutExtension(game.ExePath);
            // P1-A（M-5）：慢启动兜底只接受“本次新出现 + 完整 exe 路径一致”的进程；
            // 启动前 PID 快照（含创建时间）已在上方统一采集。
            var startTask = Task.Run(() =>
            {
                if (ownedLaunch)
                {
                    var ownedProc = TryStartOwned(psi, launchedOwned);
                    if (ownedProc is not null) return ownedProc;
                }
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
            try
            {
                var started = await Task.WhenAny(startTask, Task.Delay(TimeSpan.FromSeconds(45), ct));
                if (started == startTask && startTask.Result is { } direct)
                {
                    proc = direct;
                }
                else
                {
                    // Process.Start 迟迟不返回：多半是大 exe / 杀软首次扫描（新拷贝的游戏常见）。
                    // 旧实现用 GetProcessesByName 任取一个同名进程 → 会认错别的目录的进程并把它当本会话杀掉。
                    // 现在：只在有限的“迟到吸收窗口”内等 startTask 返回，或接受完整路径一致且 PID 为本次新增的进程。
                    for (var i = 0; i < 40 && proc is null; i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (startTask.IsCompleted)
                        {
                            try
                            {
                                var completed = startTask.Status == TaskStatus.RanToCompletion ? startTask.Result : null;
                                if (completed is not null) { proc = completed; break; }
                            }
                            catch { }
                        }
                        proc = TryPickNewlyLaunched(game, exeName, snapshot);
                        if (proc is null) await Task.Delay(500, ct);
                    }
                    if (proc is null)
                    {
                        // 明确超时：之后若这个启动任务才返回真实进程（它可能是本次创建的游戏本体），显式结束并释放，避免留下无人跟踪的孤儿。
                        int lateSettled = 0, lateCleanupPending = 0;
                        _ = startTask.ContinueWith(t =>
                        {
                            try
                            {
                                if (t.Status == TaskStatus.RanToCompletion && t.Result is { } late)
                                {
                                    var latePid = SafePid(late);
                                    // 防 PID 复用：期望创建时间只取该 Process 身份（句柄）的 StartTime，不按 PID 重开取值；取不到保持 0，ForceTerminate 会安全拒绝。
                                    long lateFt = 0;
                                    try { lateFt = late.StartTime.ToUniversalTime().ToFileTimeUtc(); } catch { }
                                    var lateOk = false; var lateDetail = "";
                                    try { lateOk = KillOwnedProcessNow(late, lateFt, out lateDetail); }
                                    catch (Exception ex) { lateDetail = "KillOwnedProcessNow 异常：" + ex.Message; }
                                    try { late.Dispose(); } catch { }
                                    if (lateOk) Log.Warn($"启动任务迟到返回：已结束该迟到进程（PID={latePid}；{lateDetail}）");
                                    else
                                    {
                                        Volatile.Write(ref lateCleanupPending, 1);
                                        Log.Warn($"启动任务迟到返回：迟到进程未能确认结束（PID={latePid}；{lateDetail}），由周期重扫继续处理");
                                    }
                                }
                            }
                            catch (Exception ex) { try { Log.Warn("启动任务迟到返回清理异常：" + ex.Message); } catch { } }
                            finally
                            {
                                try { DisposeOwnedChildren(SnapshotOwned(launchedOwned)); } catch { }
                                Volatile.Write(ref lateSettled, 1);
                            }
                        }, TaskScheduler.Default);
                        KillNewLaunchedProcess(game, exeName, snapshot, expectedGeneration: launchGeneration);
                        DisposeOwnedChildren(SnapshotOwned(launchedOwned));
                        // Round33：超时分支同样由周期重扫接力（只 PPID==本 GTBox、快照外/新建；startTask 完成 & lateSettled & !pending / 新 generation / 120s 软 deadline 退出）。
                        var timeoutCleanupSw = Stopwatch.StartNew();
                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                while (true)
                                {
                                    await Task.Delay(CancelRescanIntervalMs).ConfigureAwait(false);
                                    var terminalDone = IsLaunchCleanupTerminal(startTask.IsCompleted, Volatile.Read(ref lateSettled) != 0, Volatile.Read(ref lateCleanupPending) != 0);
                                    if (!ShouldContinueCancelCleanup(terminalDone, launchGeneration, Volatile.Read(ref _launchGeneration),
                                            timeoutCleanupSw.ElapsedMilliseconds, CancelRescanMaxMs)) break;
                                    try { KillNewLaunchedProcess(game, exeName, snapshot, requireSelfParent: true, expectedGeneration: launchGeneration); }
                                    catch (Exception ex) { Log.Warn("取消/超时清理周期重扫异常：" + ex.Message); }
                                }
                            }
                            catch (Exception ex) { try { Log.Warn("取消/超时清理周期重扫循环结束异常：" + ex.Message); } catch { } }
                        });
                        throw new TimeoutException("启动游戏进程超时（可能被安全软件扫描），请稍后重试");
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // 宿主关闭/取消时 Process.Start 可能还卡在杀软扫描里（拿不到 Process 对象，WMI 路径也可能读不到）：
                // 结束本次启动前快照里没有、同名且父 PID 为本进程的新进程；并挂上迟到返回时的兜底清理。
                int lateSettled = 0, lateCleanupPending = 0;
                _ = startTask.ContinueWith(t =>
                {
                    try
                    {
                        if (t.Status == TaskStatus.RanToCompletion && t.Result is { } late)
                        {
                            var latePid = SafePid(late);
                            // 防 PID 复用：期望创建时间只取该 Process 身份（句柄）的 StartTime，不按 PID 重开取值；取不到保持 0，ForceTerminate 会安全拒绝。
                            long lateFt = 0;
                            try { lateFt = late.StartTime.ToUniversalTime().ToFileTimeUtc(); } catch { }
                            var lateOk = false; var lateDetail = "";
                            try { lateOk = KillOwnedProcessNow(late, lateFt, out lateDetail); }
                            catch (Exception ex) { lateDetail = "KillOwnedProcessNow 异常：" + ex.Message; }
                            try { late.Dispose(); } catch { }
                            if (lateOk) Log.Warn($"启动被取消后启动任务迟到返回：已结束该迟到进程（PID={latePid}；{lateDetail}）");
                            else
                            {
                                Volatile.Write(ref lateCleanupPending, 1);
                                Log.Warn($"启动被取消后启动任务迟到返回：迟到进程未能确认结束（PID={latePid}；{lateDetail}），由周期重扫继续处理");
                            }
                        }
                    }
                    catch (Exception ex) { try { Log.Warn("启动被取消后迟到清理异常：" + ex.Message); } catch { } }
                    finally
                    {
                        try { DisposeOwnedChildren(SnapshotOwned(launchedOwned)); } catch { }
                        Volatile.Write(ref lateSettled, 1);
                    }
                }, TaskScheduler.Default);
                KillNewLaunchedProcess(game, exeName, snapshot, expectedGeneration: launchGeneration);
                DisposeOwnedChildren(SnapshotOwned(launchedOwned));
                // 周期重扫只认 PPID==本 GTBox 的新进程（explorer 快速重启同路径 exe 不误杀）；startTask 完成/新 launch generation/120s 到点即退出。
                var cancelCleanupSw = Stopwatch.StartNew();
                _ = Task.Run(async () =>
                {
                    try
                    {
                        while (true)
                        {
                            await Task.Delay(CancelRescanIntervalMs).ConfigureAwait(false);
                            var terminalDone = IsLaunchCleanupTerminal(startTask.IsCompleted, Volatile.Read(ref lateSettled) != 0, Volatile.Read(ref lateCleanupPending) != 0);
                            if (!ShouldContinueCancelCleanup(terminalDone, launchGeneration, Volatile.Read(ref _launchGeneration),
                                    cancelCleanupSw.ElapsedMilliseconds, CancelRescanMaxMs)) break;
                            try { KillNewLaunchedProcess(game, exeName, snapshot, requireSelfParent: true, expectedGeneration: launchGeneration); }
                            catch (Exception ex) { Log.Warn("取消/超时清理周期重扫异常：" + ex.Message); }
                        }
                    }
                    catch (Exception ex) { try { Log.Warn("取消/超时清理周期重扫循环结束异常：" + ex.Message); } catch { } }
                });
                throw;
            }
        }

        // 本次启动的归属账本：root 与后来新出现的同根进程都按「PID + 创建时间」记账；
        // 停止/失败时只清理账本里的进程，绝不按进程名/目录批量杀，既有进程或其它目录不会进入账本。
        var state = new LaunchState(rootDir, Path.GetFullPath(game.ExePath));
        RegisterRoot(state, proc);
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(90));
        var gameHwnd = IntPtr.Zero;
        var retriedAfterQuickExit = false;
        var attemptSnapshot = snapshot;
        var root = proc;
        var tookOverLauncherChild = false;
        var exitLogged = false;
        int? rootExitCodeForError = null;
        int pendingChildPid = 0;
        try
        {
            while (DateTime.UtcNow < deadline)
            {
                ct.ThrowIfCancellationRequested();
                var rootExited = false;
                try { rootExited = root.HasExited && HasActuallyExited(root, out _); } catch { rootExited = true; }
                if (!rootExited)
                {
                    root.Refresh();
                    // RGSS / 部分引擎的 MainWindowHandle 可能指向隐藏外壳：优先枚举真实可见窗口
                    gameHwnd = PickGameWindow(root);
                    if (gameHwnd == IntPtr.Zero) gameHwnd = UsableMainWindowHandle(root);
                    if (gameHwnd != IntPtr.Zero)
                    {
                        proc = root;
                        if (retriedAfterQuickExit) Log.Info($"重试启动的游戏主窗口已出现：PID={root.Id} HWND=0x{gameHwnd.ToInt64():X}");
                        break;
                    }
                    // root 还活着且还没出窗：只登记它本次新产生的同根进程（供停止/失败清理），绝不抢先接管。
                    if (!useLocale)
                    {
                        try
                        {
                            var liveRows = QueryProcessTable();
                            DiscoverNewSameRoot(state, attemptSnapshot, liveRows, root.Id);
                        }
                        catch { }
                    }
                    await Task.Delay(350, ct);
                    continue;
                }

                // ── root 退出 ──
                var exitCode = 0;
                try { exitCode = root.ExitCode; } catch { }
                rootExitCodeForError = exitCode;
                if (!exitLogged)
                {
                    exitLogged = true;
                    Log.Info($"[启动器追踪] 启动器 PID={root.Id} 已退出（exit={exitCode}）：先查本次新出现且位于同根目录的子进程，不当作单实例失败立即重试");
                }

                if (useLocale)
                {
                    // 自研日区启动只认可带回执且 ACP/LCID 校验通过的进程；launcher 子进程不继承该保证，不在这里接管。
                    // 保留原行为：exit=0 时等 3 秒完整重做一次注入+回执校验。
                    if (exitCode == 0 && !retriedAfterQuickExit)
                    {
                        retriedAfterQuickExit = true;
                        Log.Warn("自研日区启动进程很快退出（exit=0）：等 3 秒重试一次");
                        await Task.Delay(3000, ct);
                        try { root.Dispose(); } catch { }
                        var retryLocale = await Task.Run(() => OwnLocaleSupport.LaunchProcess(game, embedArgs), ct);
                        if (!retryLocale.Ok || retryLocale.Process is null)
                            throw new InvalidOperationException(retryLocale.Message);
                        proc = retryLocale.Process;
                        root = proc;
                        RegisterRoot(state, proc);
                        exitLogged = false;
                        rootExitCodeForError = null;
                        deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
                        continue;
                    }
                    break;
                }

                // 非日区：root 退出后进入宽限观察。子进程可能比 root 晚一两秒才出现/才出窗。
                var handoffStarted = DateTime.UtcNow;
                var handoffDeadline = handoffStarted + LauncherHandoffGrace;
                var pendingPid = 0;
                var pendingLogged = false;
                var waitBucketLogged = -1;
                var adoptedChild = false;
                var handoffTimedOut = false;
                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    if (DateTime.UtcNow >= deadline) { handoffTimedOut = true; break; }
                    List<ProcInfo> rows;
                    try { rows = QueryProcessTable(); }
                    catch { rows = new List<ProcInfo>(); }
                    var ours = DiscoverNewSameRoot(state, attemptSnapshot, rows, root.Id);
                    var picks = BuildLauncherPicks(state, ours, rows, root.Id);
                    var pick = PickLauncherCandidate(picks, pendingPid);
                    if (pick is not null)
                    {
                        pendingChildPid = pick.Value.Info.Pid;
                        if (pick.Value.Hwnd != IntPtr.Zero)
                        {
                            var child = TryOpenVerifiedProcess(pick.Value.Info);
                            if (child is not null)
                            {
                                var attribution = pick.Value.Strong ? "启动器子进程" : "同根新进程（弱归属：非启动器直系后代但为本次新出现且已有可见窗口）";
                                Log.Info($"检测到{attribution} PID={pick.Value.Info.Pid}（parent={pick.Value.Info.ParentPid}，路径={pick.Value.Info.Path}）已有可见窗口 HWND=0x{pick.Value.Hwnd.ToInt64():X}；启动器 PID={root.Id} 已退出（exit={exitCode}）→ 接管为会话真正的游戏进程");
                                try { root.Dispose(); } catch { }
                                proc = child;
                                tookOverLauncherChild = true;
                                gameHwnd = pick.Value.Hwnd;
                                adoptedChild = true;
                                break;
                            }
                        }
                        if (!pendingLogged || pendingPid != pick.Value.Info.Pid)
                        {
                            pendingPid = pick.Value.Info.Pid;
                            pendingLogged = true;
                            var kind = pick.Value.Strong ? "启动器子进程" : "同根新出现进程（弱归属）";
                            Log.Info($"[启动器追踪] 已锁定{kind} PID={pick.Value.Info.Pid}（parent={pick.Value.Info.ParentPid}，{(pick.Value.Strong ? "同根且为本次启动器产生" : "同根路径")}），尚未出现可见主窗口，继续等窗口到超时…");
                        }
                        var waitedSec = (int)(DateTime.UtcNow - handoffStarted).TotalSeconds;
                        var bucket = waitedSec / 10;
                        if (waitedSec >= 10 && bucket != waitBucketLogged)
                        {
                            waitBucketLogged = bucket;
                            Log.Info($"仍在等待启动器子进程 PID={pendingPid} 的主窗口…（已等待 {waitedSec} 秒）");
                        }
                        await Task.Delay(400, ct);
                        continue;
                    }

                    // 当前没有任何存活的本次新同根子进程。
                    pendingChildPid = 0;
                    if (DateTime.UtcNow < handoffDeadline && DateTime.UtcNow < deadline)
                    {
                        await Task.Delay(350, ct);
                        continue;
                    }
                    break;
                }
                if (adoptedChild) break;
                if (handoffTimedOut) break;

                // 宽限内确认没有任何存活候选：才允许走原来的“单实例未释放等 3 秒重试一次”。
                Log.Warn($"启动器 PID={root.Id} 已退出（exit={exitCode}），宽限 {LauncherHandoffGrace.TotalSeconds:0.#} 秒内没有发现本次新出现且存活的同根子进程");
                CleanupOwnedRemaining(state, root.Id);
                if (exitCode == 0 && !retriedAfterQuickExit)
                {
                    retriedAfterQuickExit = true;
                    Log.Warn("游戏启动后立刻退出（exit=0）且没有可接管的子进程：可能是上一个实例还没完全释放，等 3 秒重试一次");
                    await Task.Delay(3000, ct);
                    state.RetireOwned();
                    try { root.Dispose(); } catch { }
                    attemptSnapshot = await Task.Run(() => CaptureLaunchSnapshot(rootDir), ct);
                    Process? retry = null;
                    if (ownedLaunch) retry = TryStartOwned(psi, launchedOwned);
                    if (retry is null)
                    {
                        try { retry = Process.Start(psi); }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception ex) { Log.Warn("重试启动失败：" + ex.Message); }
                    }
                    if (retry is not null)
                    {
                        proc = retry;
                        root = retry;
                        RegisterRoot(state, proc);
                        exitLogged = false;
                        rootExitCodeForError = null;
                        pendingChildPid = 0;
                        deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
                        Log.Info($"重试启动已发出：PID={retry.Id}（仅此一次）");
                        continue;
                    }
                }
                break;
            }

            if (gameHwnd == IntPtr.Zero)
            {
                if (pendingChildPid != 0)
                    throw new TimeoutException($"启动器子进程已运行（PID={pendingChildPid}），但等不到它的可见主窗口（可能启动很慢或被安全软件拦截）");
                if (rootExitCodeForError is int code)
                {
                    var tail = GameLogTail.Read(game);
                    if (!string.IsNullOrWhiteSpace(tail)) Log.Warn("游戏日志：\n" + tail);
                    var exitMessage = code == 0
                        ? "游戏启动后自己退出了（exit=0）：常见原因是它已经在跑（单实例游戏会直接退出），" +
                          "或需要先在本机正常跑通一次（缺运行库/要过登入器）"
                        : "游戏启动后退出了（exit=" + code + "），可能缺运行库或被安全软件拦下";
                    if (useLocale) exitMessage = "自研日区启动（已收到回执）的" + exitMessage;
                    else exitMessage += "（启动器退出后宽限内未发现本次新出现的同根子进程）";
                    throw new InvalidOperationException(exitMessage + (string.IsNullOrWhiteSpace(tail) ? "" : "\n\n" + tail));
                }
                throw new TimeoutException("等不到游戏主窗口（可能启动很慢或被安全软件拦截）");
            }
            // RGSS VX Ace 的窗口会早于引擎首帧初始化出现；若宿主立刻 SetParent/改窗口样式，实测偶发停在黑屏。
            // 等引擎把首帧/标题画面初始化稳定后再把窗口交给宿主嵌入（保守保留 6s）。
            // 注：2026-12-22 对鲁克斯利亚遗迹实测裸启动 t+3.2s 已有标题，6s 嵌入本身正常；triage 对照显示黑屏
            // 与之后 RGSS 探针 DLL 的远程加载链路相关，已在 NativeHostWindow 将运行时注入改为 GTBOX_RGSS_INJECT=1 显式 opt-in。
            if (game.EngineId == "vxace")
            {
                await Task.Delay(6000, ct);
                if (proc.HasExited && HasActuallyExited(proc, out _)) throw new InvalidOperationException("游戏在初始化期间退出了");
                if (!IsWindow(gameHwnd)) throw new InvalidOperationException("游戏窗口在初始化期间消失");
            }
            // Unity 2021.3.33 Mono 的 NTRMAN 样本（Chona / ChristaAndTonyo）窗口一出现就 SetParent 时，加载期会被
            // 前台切换打断并停在 Loading（CPU/WS 恒定，事后 SetForegroundWindow 也救不回）。先作为独立顶层窗加载完成再嵌入。
            if (TryGetUnityStartupGate(game, out var gateLog, out var gateMarker, out var gateSettleMs))
            {
                await WaitUnityStartupGateAsync(gateLog, gateMarker, gateSettleMs, gameHwnd, proc, ct);
                if (proc.HasExited && HasActuallyExited(proc, out _)) throw new InvalidOperationException("游戏在初始化期间退出了");
                if (!IsWindow(gameHwnd)) throw new InvalidOperationException("游戏窗口在初始化期间消失");
            }
            var ownedSnapshot = SnapshotOwned(launchedOwned);
            EmbedMetrics.TryRecordLaunch(true, game.Id, game.EngineId, EmbedMetrics.ElapsedMs(metricStart),
                adoptedExisting: false, ownedChildren: ownedSnapshot.Count, note: "window");
            return new NativeEmbedSession(game, proc, gameHwnd, state,
                tookOverLauncherChild ? state.RootPid : 0, tookOverLauncherChild, retriedAfterQuickExit, ownedSnapshot)
            {
                LastLaunchSize = launchSize,
                DesignAspect = launchSize.Item2 > 0 ? (double)launchSize.Item1 / launchSize.Item2 : 0
            };
        }
        catch (Exception ex)
        {
            // 失败/超时/取消：清理本会话启动的 root、已接管/已产生的同根子进程（连同各自进程树），不留孤儿；
            // 启动前快照里的既有进程从未进入 state.Owned，不在这里的清理范围内。
            EmbedMetrics.TryRecordLaunch(false, game.Id, game.EngineId, EmbedMetrics.ElapsedMs(metricStart),
                adoptedExisting: false, ownedChildren: SnapshotOwned(launchedOwned).Count,
                note: ex.GetType().Name + ": " + ex.Message);
            CleanupOwnedForFailure(state, proc);
            DisposeOwnedChildren(SnapshotOwned(launchedOwned));
            throw;
        }
    }

    private static readonly TimeSpan UnityStartupGateTimeout = TimeSpan.FromSeconds(45);
    // 每次真实启动递增（adopt 除外，递增在 TryAdoptRunning 之前）；取消后的周期重扫只在 generation 未变时继续，防止用户快速重开同 exe 时旧循环误杀新会话。
    private static long _launchGeneration;
    private const int CancelRescanIntervalMs = 1000;
    internal const long CancelRescanMaxMs = 120000;
    // shortcut: 本轮不做 JobObject / CreateProcess(SUSPENDED) 生命周期改造；win32=5 的“创建卡住态”UTW 进程可能仍要等到迟到 startTask 返回/自行完成创建后才能终止；
    // 何时升级：实测 Process.Start 长期不返回且幽灵子进程持续不退出，或旧 owner 死后仍残留并影响再次启动。

    /// <summary>
    /// Unity 启动门控的窄条件（避免让所有 Unity 都延迟启动）：只认 unity + NTRMAN 的 Chona / ChristaAndTonyo 两个已验证样本。
    /// shortcut: 只覆盖这两个实测样本（同为 Unity 2021.3.33 Mono）；若以后出现同类“嵌入即停 Loading”的 Unity 游戏，再按实测特征扩充/泛化。
    /// </summary>
    public static bool IsUnityStartupGateApp(string? engineId, string? exeName, string? company, string? product)
        => string.Equals(engineId, "unity", StringComparison.OrdinalIgnoreCase)
           && string.Equals(company, "NTRMAN", StringComparison.Ordinal)
           && ((string.Equals(exeName, "Chona.exe", StringComparison.OrdinalIgnoreCase) && string.Equals(product, "Chona", StringComparison.Ordinal))
               || (string.Equals(exeName, "ChristaAndTonyo.exe", StringComparison.OrdinalIgnoreCase) && string.Equals(product, "ChristaAndTonyo", StringComparison.Ordinal)));

    /// <summary>解析 Unity Player.log 路径与加载完成标记（LocalLow 用 KnownFolder，不受测试环境 USERPROFILE 覆盖影响）。</summary>
    private static bool TryGetUnityStartupGate(GameEntry game, out string logPath, out string readyMarker, out int settleMs)
    {
        logPath = "";
        readyMarker = "";
        settleMs = 0;
        if (!string.Equals(game.EngineId, "unity", StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            var full = Path.GetFullPath(game.ExePath);
            var root = Path.GetDirectoryName(full);
            if (string.IsNullOrEmpty(root)) return false;
            var info = Path.Combine(root, Path.GetFileNameWithoutExtension(full) + "_Data", "app.info");
            if (!File.Exists(info)) return false;
            var lines = File.ReadAllLines(info);
            if (lines.Length < 2) return false;
            var company = lines[0].Trim();
            var product = lines[1].Trim();
            if (!IsUnityStartupGateApp(game.EngineId, Path.GetFileName(full), company, product)) return false;
            var low = GetKnownFolderLocalAppDataLow();
            if (string.IsNullOrEmpty(low)) return false;
            logPath = Path.Combine(low!, company, product, "Player.log");
            // Chona 的日志在标题场景创建时写 TITLE_CG created；ChristaAndTonyo 无场景名日志，
            // 以初始场景加载完成后的 Unity 资源卸载标记为准，并多留一点标题淡入渲染时间。
            if (product == "Chona") { readyMarker = "TITLE_CG created"; settleMs = 600; }
            else { readyMarker = "unused Assets to reduce memory usage"; settleMs = 1500; }
            return true;
        }
        catch { return false; }
    }

    private static string? GetKnownFolderLocalAppDataLow()
    {
        var id = new Guid("A520A1A4-1780-4FF6-BD18-167343C5AF16");
        IntPtr p = IntPtr.Zero;
        try
        {
            return SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out p) == 0 && p != IntPtr.Zero ? Marshal.PtrToStringUni(p) : null;
        }
        finally { if (p != IntPtr.Zero) Marshal.FreeCoTaskMem(p); }
    }

    /// <summary>
    /// 等 Player.log 出现加载完成标记再嵌入（Chona 约 15~22s、ChristaAndTonyo 约 10~14s；45s 保底，超时仍按原流程嵌入并记告警）。
    /// 等待期间只在 GTBox 自己抢走前台时把已是顶层窗口的游戏还回前台（此时 SetForegroundWindow 合法；不抢别的应用）。
    /// </summary>
    private static async Task WaitUnityStartupGateAsync(string logPath, string readyMarker, int settleMs, IntPtr gameHwnd, Process proc, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var procStart = DateTime.MinValue;
        try { procStart = proc.StartTime.ToUniversalTime(); } catch { }
        Log.Info($"Unity 启动门控：先以独立窗口加载到 “{readyMarker}” 再嵌入（log={logPath}，保底 {(int)UnityStartupGateTimeout.TotalSeconds}s）");
        var titleSeen = false;
        var returned = 0;
        while (sw.Elapsed < UnityStartupGateTimeout)
        {
            ct.ThrowIfCancellationRequested();
            if (proc.HasExited && HasActuallyExited(proc, out _)) break;
            try
            {
                var fg = GetForegroundWindow();
                if (fg != IntPtr.Zero && fg != gameHwnd)
                {
                    GetWindowThreadProcessId(fg, out var fgPid);
                    if (fgPid == (uint)Environment.ProcessId && GetParent(gameHwnd) == IntPtr.Zero && SetForegroundWindow(gameHwnd))
                    {
                        returned++;
                        if (returned <= 3) Log.Info($"Unity 启动门控：GTBox 抢回前台，已把顶层游戏窗口还回前台（第 {returned} 次，{sw.Elapsed.TotalSeconds:0.0}s）。");
                    }
                }
                if (File.Exists(logPath) && (procStart == DateTime.MinValue || File.GetLastWriteTimeUtc(logPath) >= procStart) &&
                    LogContains(logPath, readyMarker))
                {
                    titleSeen = true;
                    break;
                }
            }
            catch { }
            await Task.Delay(200, ct);
        }
        if (titleSeen)
        {
            await Task.Delay(settleMs, ct);   // 给标题/菜单渲染留一点时间再 SetParent
            Log.Info($"Unity 启动门控：Player.log 已出现 “{readyMarker}”（{sw.Elapsed.TotalSeconds:0.0}s，归还前台 {returned} 次），{settleMs}ms 后转入嵌入。");
        }
        else
        {
            Log.Warn($"Unity 启动门控：{sw.Elapsed.TotalSeconds:0.0}s 内未等到 “{readyMarker}”（保底），按原流程嵌入，可能仍停在 Loading。");
        }
    }

    private static bool LogContains(string path, string marker)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs, Encoding.UTF8);
            return sr.ReadToEnd().Contains(marker, StringComparison.Ordinal);
        }
        catch { return false; }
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
            // 必须用**客户区**算渲染宽高比：GetWindowRect 含标题栏/边框（Godot 实测 1296×759=1.707，
            // 而客户区 1280×720=1.778），拿外框比例去“等比”会把 16:9 画面塞成 1.707 的窗口，画面被轻微拉伸。
            var haveClient = GetClientRect(GameHwnd, out var cr) && cr.Right > cr.Left && cr.Bottom > cr.Top;
            var haveWindow = GetWindowRect(GameHwnd, out var wr) && wr.Right > wr.Left && wr.Bottom > wr.Top;
            // 仅非已嵌入状态记录到宿主前的真实客户区：初次 Embed / TryRecover(先置 IsEmbedded=false) / Detach 后再嵌入会更新；
            // 对同一已嵌入窗口的普通“重新嵌入”不覆盖（否则宿主当前适配尺寸会冒充原生尺寸，对齐后回不到游戏真实分辨率）。
            if (haveClient && !IsEmbedded)
            {
                InitialClientWidth = cr.Right - cr.Left;
                InitialClientHeight = cr.Bottom - cr.Top;
            }
            // P1-Kirikiri：TTVPWindowForm 内的 1024×768 画面不随窗口尺寸缩放（放大窗口只会在右/下留空白，
            // 缩小窗口只会裁掉右下）。因此记住嵌入前的原生客户区尺寸，Resize 时保持 1:1 像素大小并居中，
            // 不再把它等比放大到宿主容器。其它引擎仍走下面的 FitAspect 等比放大。
            if (haveClient && string.Equals(Game.EngineId, "kirikiri", StringComparison.OrdinalIgnoreCase) &&
                IsWindowClass(GameHwnd, "TTVPWindowForm"))
            {
                _keepNativeClientSize = true;
                _nativeClientWidth = cr.Right - cr.Left;
                _nativeClientHeight = cr.Bottom - cr.Top;
                Log.Info($"Kirikiri 原生客户区 {_nativeClientWidth}×{_nativeClientHeight}：保持画面 1:1 像素并在宿主内居中（不放大、不裁切）");
            }
            var clientAspect = haveClient ? (double)(cr.Right - cr.Left) / (cr.Bottom - cr.Top) : 0;
            var windowAspect = haveWindow ? (double)(wr.Right - wr.Left) / (wr.Bottom - wr.Top) : 0;
            var aspect = clientAspect > 0 ? clientAspect : windowAspect;
            if (aspect > 0)
            {
                var launchAspect = LastLaunchSize.height > 0
                    ? (double)LastLaunchSize.width / LastLaunchSize.height
                    : 0;
                var trustworthy = EmbedDisplay.IsTrustworthyAspect(aspect, launchAspect);
                GameAspect = trustworthy ? aspect : 0;   // 0 = 没有可信的原生比例 → 按设计比例/面板等比
                Log.Info($"嵌入宽高比：客户区 {clientAspect:0.000}，窗口 {windowAspect:0.000}，启动 {launchAspect:0.000} → " +
                         (trustworthy ? "按原生比例等比" : "按设计比例等比处理"));
            }
        }
        catch (Exception ex) { Log.Warn("嵌入宽高比探测失败：" + ex.Message); }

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
        // Kirikiri：嵌入后的第一次摆放就按原生客户区尺寸居中，避免先被缩成 800×600 再还原的瞬态。
        if (_keepNativeClientSize && _nativeClientWidth > 0 && _nativeClientHeight > 0 &&
            GetClientRect(host, out var hostCr) && hostCr.Right > hostCr.Left && hostCr.Bottom > hostCr.Top)
        {
            _lastWidth = _nativeClientWidth;
            _lastHeight = _nativeClientHeight;
            _lastX = (hostCr.Right - hostCr.Left - _lastWidth) / 2;
            _lastY = (hostCr.Bottom - hostCr.Top - _lastHeight) / 2;
        }
        ApplyPlacement(_lastX, _lastY, Math.Max(64, _lastWidth), Math.Max(64, _lastHeight), true);
        SetForegroundWindow(GameHwnd);
        return (true, "已嵌入游戏窗口");
    }

    /// <summary>只读探测当前游戏窗口客户区；客户区无效时退到窗口外框；都拿不到返回 (0,0)。「对齐游戏分辨率」在 InitialClientWidth/Height 为0时兜底使用。</summary>
    public (int width, int height) GetGameClientSize()
    {
        try
        {
            if (GameHwnd != IntPtr.Zero && IsWindow(GameHwnd))
            {
                if (GetClientRect(GameHwnd, out var cr) && cr.Right > cr.Left && cr.Bottom > cr.Top)
                    return (cr.Right - cr.Left, cr.Bottom - cr.Top);
                if (GetWindowRect(GameHwnd, out var wr) && wr.Right > wr.Left && wr.Bottom > wr.Top)
                    return (wr.Right - wr.Left, wr.Bottom - wr.Top);
            }
        }
        catch { }
        return (0, 0);
    }

    private int _lastWidth = 800, _lastHeight = 600;
    // 记住摆放的位置：ReapplyChrome（去标题栏）也会 MoveWindow，不能重新变成 (0,0)
    private int _lastX, _lastY;
    // P1-Kirikiri：画面不随窗口缩放的引擎 → 固定为嵌入前原生客户区尺寸，在宿主面板内居中。
    private bool _keepNativeClientSize;
    private int _nativeClientWidth, _nativeClientHeight;
    // Round27：请求缩放后实际尺寸不符（如 WOLF 2.23 固定 960×540 并附带自己的位置偏移）→ 仅按实际原生尺寸居中、只发 SWP_NOSIZE。
    private bool _nativeSizeOnly;

    /// <summary>请求尺寸与实际窗口尺寸差超过该容差即视为窗口拒绝了缩放；4px 容纳取整/边框 1–2px。</summary>
    public const int NativeSizeFallbackTolerance = 4;

    /// <summary>纯判定：请求的宽或高与实际相差超过容差（实际/请求无效时为 false）。</summary>
    public static bool ShouldUseNativeSizeFallback(int requestedWidth, int requestedHeight, int actualWidth, int actualHeight)
        => requestedWidth > 0 && requestedHeight > 0 && actualWidth > 0 && actualHeight > 0 &&
           (Math.Abs(actualWidth - requestedWidth) > NativeSizeFallbackTolerance ||
            Math.Abs(actualHeight - requestedHeight) > NativeSizeFallbackTolerance);

    // Round50：动态切分辨率/游戏自行改变窗口大小后，InitialClient* 不能永久停留在嵌入前旧值。
    public const int MinDynamicClientSize = 64;
    public const int MaxDynamicClientWidth = 7680;
    public const int MaxDynamicClientHeight = 4320;
    public static bool IsValidGameClientSize(int width, int height)
        => width >= MinDynamicClientSize && height >= MinDynamicClientSize &&
           width <= MaxDynamicClientWidth && height <= MaxDynamicClientHeight;

    /// <summary>纯判定：当前窗口外框尺寸与宿主最后一次摆放(planned)相差超过容差 → 视为游戏自行改变了窗口；host缩放后的实际尺寸≈planned不误判。</summary>
    public static bool ShouldTreatAsGameSelfResize(int plannedWidth, int plannedHeight, int currentWidth, int currentHeight,
        int tolerance = NativeSizeFallbackTolerance)
    {
        if (plannedWidth <= 0 || plannedHeight <= 0 || currentWidth <= 0 || currentHeight <= 0 || tolerance < 0) return false;
        return Math.Abs(currentWidth - plannedWidth) > tolerance || Math.Abs(currentHeight - plannedHeight) > tolerance;
    }

    /// <summary>纯解析：游戏自改且当前客户区有效→新目标客户区=currentClient；否则保持旧Initial（host-sized/无效/过小不更新）。</summary>
    public static (int width, int height) ResolveGameResolutionTarget(int initialWidth, int initialHeight,
        int plannedWidth, int plannedHeight, int currentOuterWidth, int currentOuterHeight,
        int currentClientWidth, int currentClientHeight, int tolerance = NativeSizeFallbackTolerance)
    {
        if (IsValidGameClientSize(currentClientWidth, currentClientHeight) &&
            ShouldTreatAsGameSelfResize(plannedWidth, plannedHeight, currentOuterWidth, currentOuterHeight, tolerance))
            return (currentClientWidth, currentClientHeight);
        return (initialWidth, initialHeight);
    }

    /// <summary>纯解析：游戏自改且新客户区有效→宽高比跟随新客户区；否则保持旧 aspect（host缩放/无效不更新）。</summary>
    public static double ResolveGameAspectAfterSelfResize(double currentAspect,
        int plannedWidth, int plannedHeight, int currentOuterWidth, int currentOuterHeight,
        int currentClientWidth, int currentClientHeight, int tolerance = NativeSizeFallbackTolerance)
    {
        if (IsValidGameClientSize(currentClientWidth, currentClientHeight) &&
            ShouldTreatAsGameSelfResize(plannedWidth, plannedHeight, currentOuterWidth, currentOuterHeight, tolerance))
            return (double)currentClientWidth / currentClientHeight;
        return currentAspect;
    }

    /// <summary>
    /// Round50：嵌入后游戏自身改变窗口/客户区（例如切分辨率）→刷新 InitialClientWidth/Height 为当前真实客户区，
    /// 并重置固定尺寸回退/把 _last* 同步到当前外框；host自身缩放后的尺寸≈_last 时不更新（不误当原生）。
    /// 可在 Resize/ReapplyChrome/ForceRelayout/对齐入口重复调用（幂等，无变化不写日志）。
    /// </summary>
    public (int width, int height) RefreshGameResolutionIfSelfResized()
    {
        var oldW = InitialClientWidth;
        var oldH = InitialClientHeight;
        if (!IsEmbedded || GameHwnd == IntPtr.Zero || !IsWindow(GameHwnd)) return (oldW, oldH);
        try
        {
            if (!GetWindowRect(GameHwnd, out var wr) || wr.Right <= wr.Left || wr.Bottom <= wr.Top) return (oldW, oldH);
            if (!GetClientRect(GameHwnd, out var cr) || cr.Right <= cr.Left || cr.Bottom <= cr.Top) return (oldW, oldH);
            var aw = wr.Right - wr.Left;
            var ah = wr.Bottom - wr.Top;
            var cw = cr.Right - cr.Left;
            var ch = cr.Bottom - cr.Top;
            var plannedW = _lastWidth;
            var plannedH = _lastHeight;
            var selfResized = IsValidGameClientSize(cw, ch) &&
                ShouldTreatAsGameSelfResize(plannedW, plannedH, aw, ah, NativeSizeFallbackTolerance);
            if (!selfResized) return (oldW, oldH);
            var target = ResolveGameResolutionTarget(oldW, oldH, plannedW, plannedH, aw, ah, cw, ch, NativeSizeFallbackTolerance);
            InitialClientWidth = target.width;
            InitialClientHeight = target.height;
            // 自改后宽高比也跟随新客户区：默认 fit 模式下 Resize 用 GameAspect 等比适配，否则新比例（如16:9→4:3）会被旧比例加黑边而非 1:1 填满目标面板。
            GameAspect = ResolveGameAspectAfterSelfResize(GameAspect, plannedW, plannedH, aw, ah, target.width, target.height, NativeSizeFallbackTolerance);
            _nativeSizeOnly = false;
            _lastWidth = aw;
            _lastHeight = ah;
            if (target.width != oldW || target.height != oldH)
                Log.Info($"检测到游戏自行改变分辨率：{oldW}×{oldH} → {target.width}×{target.height}（当前窗口 {aw}×{ah}，宿主上次摆放 {plannedW}×{plannedH}）→ 已刷新对齐目标，后续「对齐游戏分辨率」/Resize 按新尺寸计算。");
            return (target.width, target.height);
        }
        catch { return (oldW, oldH); }
    }

    /// <summary>纯计算：实际原生窗口在宿主客户区内居中；宿主/实际无效返回 (0,0)。大于宿主时允许负偏移（两侧裁切）。</summary>
    public static (int x, int y) CenterNativeInHost(int hostWidth, int hostHeight, int actualWidth, int actualHeight)
        => hostWidth <= 0 || hostHeight <= 0 || actualWidth <= 0 || actualHeight <= 0
            ? (0, 0)
            : ((hostWidth - actualWidth) / 2, (hostHeight - actualHeight) / 2);

    private bool TryGetHostSize(out int width, out int height)
    {
        width = height = 0;
        if (HostHwnd == IntPtr.Zero || !GetClientRect(HostHwnd, out var hc)) return false;
        width = hc.Right - hc.Left;
        height = hc.Bottom - hc.Top;
        return width > 0 && height > 0;
    }

    /// <summary>
    /// 固定尺寸窗口（请求缩放被引擎拒绝过）：不再请求改尺寸，按当前实际窗口尺寸在宿主客户区内居中，只发 SWP_NOSIZE 定位。
    /// </summary>
    private bool RepositionNativeActualSize()
    {
        if (!IsEmbedded || GameHwnd == IntPtr.Zero) return false;
        if (!GetWindowRect(GameHwnd, out var actual) || actual.Right <= actual.Left || actual.Bottom <= actual.Top) return false;
        if (!TryGetHostSize(out var hostW, out var hostH)) return false;
        var aw = actual.Right - actual.Left;
        var ah = actual.Bottom - actual.Top;
        var (cx, cy) = CenterNativeInHost(hostW, hostH, aw, ah);
        _lastWidth = aw;
        _lastHeight = ah;
        _lastX = cx;
        _lastY = cy;
        return SetWindowPos(GameHwnd, IntPtr.Zero, cx, cy, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    /// <summary>
    /// 统一摆放出口：先按请求尺寸 MoveWindow；读回实际窗口尺寸，若被拒绝（固定尺寸窗口，如 WOLF 2.23）则转为原生尺寸居中回退，
    /// 只发 SWP_NOSIZE。其它引擎 resize 生效 → 不进回退、行为与原 MoveWindow 完全一致。
    /// </summary>
    private bool ApplyPlacement(int x, int y, int width, int height, bool repaint)
    {
        if (!IsEmbedded || GameHwnd == IntPtr.Zero) return false;
        if (_nativeSizeOnly) return RepositionNativeActualSize();
        var moved = MoveWindow(GameHwnd, x, y, width, height, repaint);
        if (!GetWindowRect(GameHwnd, out var actual) || actual.Right <= actual.Left || actual.Bottom <= actual.Top)
            return moved;
        var actualW = actual.Right - actual.Left;
        var actualH = actual.Bottom - actual.Top;
        if (!ShouldUseNativeSizeFallback(width, height, actualW, actualH)) return moved;
        _nativeSizeOnly = true;
        var ok = RepositionNativeActualSize();
        // shortcut: 4px 容差 + 不区分 DPI 虚拟化/多显示器；只在 1:1 实测（WOLF 2.23 960×540）验证，若高 DPI 下其它固定尺寸出现误判再按进程 DPI 换算容差。
        Log.Info($"嵌入尺寸回退：请求 {width}×{height} 未被采纳（实际 {actualW}×{actualH}，固定尺寸窗口）→ " +
                 $"按原生尺寸在宿主内居中 ({_lastX},{_lastY})，仅 SWP_NOSIZE 定位（结果={ok}）");
        return ok;
    }

    private static bool IsWindowClass(IntPtr hwnd, string expectedClassName)
    {
        try
        {
            var sb = new StringBuilder(128);
            if (GetClassNameW(hwnd, sb, sb.Capacity) <= 0) return false;
            return string.Equals(sb.ToString(), expectedClassName, StringComparison.Ordinal);
        }
        catch { return false; }
    }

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

    /// <summary>显式附加能力：首版仅 Native Embed 支持；WebFile/StaticHttp/CdPAttach/Unsupported 均不支持且不会启动新进程。</summary>
    public static bool SupportsExplicitAttach(RuntimeHostMode mode) => mode == RuntimeHostMode.Embed;

    /// <summary>只读列出同 exe 且主窗口可见可用的运行中游戏候选；不启动任何进程、不修改游戏。</summary>
    public static IReadOnlyList<RunningGameCandidate> FindRunningCandidates(GameEntry game)
    {
        var list = new List<RunningGameCandidate>();
        if (game is null || string.IsNullOrWhiteSpace(game.ExePath)) return list;
        string full;
        try { full = Path.GetFullPath(game.ExePath); } catch { return list; }
        Process[] procs;
        try { procs = Process.GetProcesses(); }
        catch (Exception ex) { Log.Warn("枚举运行中游戏候选失败：" + ex.Message); return list; }
        foreach (var p in procs)
        {
            try
            {
                if (p.Id == Environment.ProcessId) continue;
                string? path = null;
                try { path = p.MainModule?.FileName; } catch { }
                if (path is null || !string.Equals(Path.GetFullPath(path), full, StringComparison.OrdinalIgnoreCase)) continue;
                var hwnd = PickGameWindow(p);
                if (hwnd == IntPtr.Zero) hwnd = UsableMainWindowHandle(p);
                if (hwnd == IntPtr.Zero) hwnd = p.MainWindowHandle;
                if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || !IsWindowVisible(hwnd)) continue;
                string title = "";
                try { title = p.MainWindowTitle; } catch { }
                if (string.IsNullOrWhiteSpace(title)) title = Path.GetFileName(full);
                DateTime? started = null;
                try { started = p.StartTime; } catch { }
                list.Add(new RunningGameCandidate(p.Id, title.Trim(), hwnd, started));
            }
            catch { }
            finally { try { p.Dispose(); } catch { } }
        }
        list.Sort((a, b) => a.Pid.CompareTo(b.Pid));
        return list;
    }

    /// <summary>显式「附加运行中游戏」：只在同 exe 已运行且主窗口可用时返回 AdoptedExisting 会话；绝不启动新进程、不执行Prep/写回/日区逻辑。</summary>
    public static async Task<NativeEmbedSession> AttachExistingAsync(GameEntry game, TimeSpan? timeout = null, CancellationToken ct = default,
        int expectedPid = 0, IntPtr expectedHwnd = default)
    {
        if (game is null || string.IsNullOrWhiteSpace(game.ExePath) || !File.Exists(game.ExePath))
            throw new FileNotFoundException("找不到游戏 exe：" + (game?.ExePath ?? ""));
        var wait = timeout ?? TimeSpan.FromSeconds(2);
        if (wait < TimeSpan.Zero) wait = TimeSpan.Zero;
        var sw = Stopwatch.StartNew();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (expectedPid > 0)
            {
                // 用户确认的是特定实例：只接受这个 PID + HWND（仍须同 exe 路径、HWND 仍属该 PID 且可见）；不匹配绝不回退到其它同 exe 候选。
                Process? proc = null;
                try { proc = Process.GetProcessById(expectedPid); } catch { }
                string? path = null;
                try { path = proc?.MainModule?.FileName; } catch { }
                var hwndStillValid = expectedHwnd != IntPtr.Zero && IsWindow(expectedHwnd) && IsWindowVisible(expectedHwnd);
                uint hwndPid = 0;
                if (hwndStillValid) { try { GetWindowThreadProcessId(expectedHwnd, out hwndPid); } catch { hwndStillValid = false; } }
                if (proc is not null && path is not null &&
                    string.Equals(Path.GetFullPath(path), Path.GetFullPath(game.ExePath), StringComparison.OrdinalIgnoreCase) &&
                    hwndStillValid && hwndPid == (uint)expectedPid)
                {
                    string title = "";
                    try { title = proc.MainWindowTitle; } catch { }
                    if (string.IsNullOrWhiteSpace(title)) title = Path.GetFileName(game.ExePath);
                    Log.Info($"显式附加：命中已确认的运行中游戏 PID={expectedPid} hwnd=0x{expectedHwnd.ToInt64():X} title='{title.Trim()}'（仅接管现有窗口，不启动新进程）");
                    return new NativeEmbedSession(game, proc, expectedHwnd)
                    {
                        LastLaunchSize = (1280, 720),
                        AdoptedExisting = true,
                        DesignAspect = 1280.0 / 720.0
                    };
                }
                try { proc?.Dispose(); } catch { }
                throw new InvalidOperationException("你确认的游戏实例已退出或窗口已变化；未附加且未启动新进程。");
            }
            var candidates = FindRunningCandidates(game);
            foreach (var c in candidates)
            {
                if (!IsWindow(c.WindowHandle) || !IsWindowVisible(c.WindowHandle)) continue;
                Process? proc = null;
                try { proc = Process.GetProcessById(c.Pid); } catch { }
                if (proc is null) continue;
                Log.Info($"显式附加：命中运行中游戏 PID={c.Pid} hwnd=0x{c.WindowHandle.ToInt64():X} title='{c.Title}'（仅接管现有窗口，不启动新进程）");
                return new NativeEmbedSession(game, proc, c.WindowHandle)
                {
                    LastLaunchSize = (1280, 720),
                    AdoptedExisting = true,
                    DesignAspect = 1280.0 / 720.0
                };
            }
            if (sw.Elapsed >= wait)
                throw new InvalidOperationException("未检测到正在运行且主窗口可用的同 exe 游戏；未附加且未启动新进程。");
            await Task.Delay(120, ct);
        }
    }

    private static int SafePid(Process p) { try { return p.Id; } catch { return -1; } }

    /// <summary>
    /// P1-A（M-5）：慢启动兜底用——只接受同一完整 exe 路径、且不在启动前 PID 快照里的进程（本次新启动）。
    /// </summary>
    private static Process? TryPickNewlyLaunched(GameEntry game, string exeName, LaunchSnapshot snapshot)
    {
        try
        {
            var full = Path.GetFullPath(game.ExePath);
            foreach (var p in Process.GetProcessesByName(exeName))
            {
                if (snapshot.Pids.ContainsKey(p.Id)) { try { p.Dispose(); } catch { } continue; }
                try
                {
                    var path = p.MainModule?.FileName;
                    if (path is null || !string.Equals(Path.GetFullPath(path), full, StringComparison.OrdinalIgnoreCase))
                    {
                        try { p.Dispose(); } catch { }
                        continue;
                    }
                    // 不把 HasExited=True 的对象交给会话 root：NativeHostWindow.WatchGameProcess 仍信任 proc.HasExited/Exited 事件，假 True 会立刻自动关宿主。
                    // 这类幽灵由 Round33 timeout/cancel 的 KillNewLaunchedProcess 周期清理（经 HasActuallyExited 核验），这里保持旧逻辑跳过。
                    if (p.HasExited) { try { p.Dispose(); } catch { } continue; }
                    return p;
                }
                catch { try { p.Dispose(); } catch { } }
            }
        }
        catch { }
        return null;
    }

    /// <summary>
    /// 启动中取消/超时的兜底：Process.Start 被安全软件卡住时进程可能已经创建但路径不可读（拿不到 Process 对象）。
    /// 只结束“不在启动前快照里 + 同名 + 父 PID 为本进程（或完整路径一致）”的新进程；绝不按名字清既有/别目录进程。
    /// </summary>
    private static void KillNewLaunchedProcess(GameEntry game, string exeName, LaunchSnapshot snapshot, bool requireSelfParent = false, long expectedGeneration = 0)
    {
        try
        {
            var full = Path.GetFullPath(game.ExePath);
            var self = Environment.ProcessId;
            var parentOf = new Dictionary<int, int>();
            try { foreach (var r in QueryProcessTable()) parentOf[r.Pid] = r.ParentPid; } catch { }
            foreach (var p in Process.GetProcessesByName(exeName))
            {
                try
                {
                    if (expectedGeneration != 0 && Volatile.Read(ref _launchGeneration) != expectedGeneration)
                    {
                        Log.Warn("取消清理：已有新的启动会话（launch generation 变化），停止旧 generation 清理");
                        break;
                    }
                    var pid = p.Id;
                    var seenInSnapshot = snapshot.Pids.TryGetValue(pid, out var oldFt);
                    long curFt = 0;
                    try { curFt = p.StartTime.ToUniversalTime().ToFileTimeUtc(); } catch { }
                    if (curFt == 0) { try { curFt = GetProcessStartFileTime(pid); } catch { } }
                    var parentPid = parentOf.TryGetValue(pid, out var ppid) ? ppid : 0;
                    var pathMatches = false;
                    try
                    {
                        var path = p.MainModule?.FileName;
                        pathMatches = path is not null && string.Equals(Path.GetFullPath(path), full, StringComparison.OrdinalIgnoreCase);
                    }
                    catch { }
                    if (!ShouldKillPendingLaunch(seenInSnapshot, oldFt, curFt, parentPid, self, pathMatches, requireSelfParent)) continue;
                    Log.Warn(requireSelfParent
                        ? $"启动中取消/超时（延迟重扫）：结束仍归属本次启动的子进程 PID={pid}（父 PID={self}）"
                        : $"启动中取消/超时：结束本次仍在创建的进程 PID={pid}");
                    if (expectedGeneration != 0 && Volatile.Read(ref _launchGeneration) != expectedGeneration) break;
                    var ended = KillOwnedProcessNow(p, curFt, out var killDetail);
                    if (ended) Log.Warn($"{(requireSelfParent ? "延迟重扫" : "立即/超时清理")}：PID={pid} 已结束（{killDetail}）");
                    else Log.Warn($"{(requireSelfParent ? "延迟重扫" : "立即/超时清理")}：PID={pid} 终止失败或超时（{killDetail}）");
                }
                catch { }
                finally { try { p.Dispose(); } catch { } }
            }
        }
        catch { }
    }

    /// <summary>
    /// 立即结束一个已确认归属（ShouldKillPendingLaunch 通过）的本次启动进程：先 .NET Kill(true)+WaitForExit(3000)，
    /// 记录异常/超时；未退出则 fallback Win32 OpenProcess + GetProcessTimes 创建时间核对(==expectedStartFileTime) + TerminateProcess(1)
    /// + WaitForSingleObject(5000)。返回是否退出；detail 写明 .NET 异常/超时与 Win32 结果，供调用方 WARN 日志。
    /// </summary>
    internal static bool KillOwnedProcessNow(Process p, long expectedStartFileTime, out string detail)
    {
        detail = "";
        var pid = SafePid(p);
        bool reportedExited = false;
        try { reportedExited = p.HasExited; }
        catch (Exception ex) { detail = "读取 HasExited 异常：" + ex.Message; }
        if (reportedExited)
        {
            if (HasActuallyExited(p, out var exDetail)) { detail = "已退出（Win32核验：" + exDetail + "）"; return true; }
            // p.HasExited 报 True 但 Win32 核验未退出：.NET Kill/WaitForExit 基于同一误报句柄，不能信；直接走 Win32 fallback。
            Log.Warn($"PID={pid} HasExited=True 但未确认退出（{exDetail}），改走 Win32 TerminateProcess fallback");
            var okUntrustedExit = ForceTerminateProcess(p, expectedStartFileTime, out var untrustedFd);
            detail = "HasExited=True但未确认退出（" + exDetail + "）；" + untrustedFd;
            if (okUntrustedExit) { try { p.WaitForExit(1000); } catch { } }
            return okUntrustedExit;
        }
        string first;
        try
        {
            p.Kill(true);
            if (p.WaitForExit(3000)) { detail = "Process.Kill(true) 成功"; return true; }
            first = "Process.Kill(true) 后 WaitForExit(3000) 超时未退出";
        }
        catch (Exception ex) { first = $"Process.Kill(true) 异常（{ex.GetType().Name}: {ex.Message}）"; }
        Log.Warn($"PID={pid} {first}，尝试 Win32 TerminateProcess fallback（需核验创建时间）");
        var ok = ForceTerminateProcess(p, expectedStartFileTime, out var fd);
        detail = first + "；" + fd;
        if (ok) { try { p.WaitForExit(1000); } catch { } }
        return ok;
    }

    /// <summary>
    /// 仅当 Process.HasExited 报 True 时才做 Win32 核验：OpenProcess(SYNCHRONIZE|QUERY_LIMITED)；
    /// handle=0 且 win32=87(ERROR_INVALID_PARAMETER，进程已不存在)→确认退出；其它错误（如 5 Access Denied）无法确认→false；
    /// handle 成功则 WaitForSingleObject(h,0)==0(WAIT_OBJECT_0)→确认退出，0x102 超时或其它→false。绝不因 HasExited 单独返回 true。
    /// </summary>
    internal static bool HasActuallyExited(Process p, out string detail)
    {
        detail = "";
        try
        {
            if (!p.HasExited) { detail = "HasExited=False（仍在运行）"; return false; }
        }
        catch (Exception ex) { detail = "读取 HasExited 异常：" + ex.Message; return false; }
        var pid = SafePid(p);
        if (pid <= 4) { detail = "PID 非法，无法核验"; return false; }
        var h = OpenProcess(SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
        if (h == IntPtr.Zero)
        {
            var err = Marshal.GetLastWin32Error();
            if (err == 87) { detail = "OpenProcess win32=87(ERROR_INVALID_PARAMETER，进程已不存在)→确认已退出"; return true; }
            detail = $"OpenProcess 失败 win32={err}，无法确认已退出";
            return false;
        }
        try
        {
            var wait = WaitForSingleObject(h, 0);
            if (wait == 0) { detail = "Win32 WaitForSingleObject(0)=WAIT_OBJECT_0→确认已退出"; return true; }
            if (wait == 0x102) { detail = "HasExited=True 但 Win32 WaitForSingleObject(0)=WAIT_TIMEOUT（仍存活）→未确认退出"; return false; }
            detail = $"Win32 WaitForSingleObject(0)=0x{wait:X}→未确认退出";
            return false;
        }
        finally { CloseHandle(h); }
    }

    /// <summary>
    /// 仅对传入 Process 的 PID 用 Win32 强杀（不按名查找）：OpenProcess(TERMINATE|SYNCHRONIZE|QUERY_LIMITED) →
    /// GetProcessTimes 核对创建时间严格等于 expectedStartFileTime（防 PID 复用；未知/不可读/不符即跳过并记录）→
    /// TerminateProcess(h,1) → WaitForSingleObject(h,5000)。不抛异常。
    /// </summary>
    internal static bool ForceTerminateProcess(Process p, long expectedStartFileTime, out string detail)
    {
        detail = "";
        var pid = SafePid(p);
        if (pid <= 4) { detail = "PID 非法，跳过"; return false; }
        if (expectedStartFileTime == 0) { detail = "创建时间未知，跳过 Win32 fallback（不按 PID 盲杀）"; return false; }
        IntPtr h = IntPtr.Zero;
        try
        {
            h = OpenProcess(PROCESS_TERMINATE | SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
            if (h == IntPtr.Zero) { detail = $"OpenProcess 失败（win32={Marshal.GetLastWin32Error()}）"; return false; }
            if (!GetProcessTimes(h, out var creation, out _, out _, out _))
            {
                detail = $"GetProcessTimes 失败（win32={Marshal.GetLastWin32Error()}）";
                return false;
            }
            var actual = ((long)creation.dwHighDateTime << 32) | creation.dwLowDateTime;
            if (actual != expectedStartFileTime)
            {
                detail = $"创建时间不符（预期 {expectedStartFileTime} 实际 {actual}），PID 可能已被复用，跳过";
                return false;
            }
            if (!TerminateProcess(h, 1)) { detail = $"TerminateProcess 失败（win32={Marshal.GetLastWin32Error()}）"; return false; }
            var wait = WaitForSingleObject(h, 5000);
            detail = $"Win32 TerminateProcess(PID={pid}) 已调用，WaitForSingleObject=0x{wait:X}（0=已退出，0x102=超时）";
            return wait == 0;
        }
        catch (Exception ex) { detail = "Win32 fallback 异常：" + ex.Message; return false; }
        finally { if (h != IntPtr.Zero) CloseHandle(h); }
    }

    /// <summary>
    /// 启动中取消/超时清理的纯归属判定：启动前快照已有同 PID+同创建时间（或创建时间不可读）→ 既有/不明，不动；
    /// 否则：PPID==本 GTBox 进程 → 本次直接派生的子进程（延迟重扫也只认这种）；requireSelfParent=false（立即/超时清理）时
    /// 允许可读完整路径与游戏 exe 一致的新进程（兼容 shell 启动后父 PID 不是本进程的情况）。
    /// shortcut: 延迟 800ms 重扫要求 PPID 仍为本进程；explorer 手工快速重启（父为 explorer）不会被误杀，若以后需要接管 shell 启动的取消清理，再按显式启动器 PID 归属。
    /// </summary>
    internal static bool ShouldKillPendingLaunch(bool seenInSnapshot, long snapshotFt, long currentFt, int parentPid, int selfPid,
        bool pathMatchesExe, bool requireSelfParent)
    {
        if (seenInSnapshot && (currentFt == 0 || currentFt == snapshotFt)) return false;
        if (selfPid > 4 && parentPid == selfPid) return true;
        if (requireSelfParent) return false;
        return pathMatchesExe;
    }

    /// <summary>
    /// 启动取消后周期重扫的继续条件：startTask 仍未完成、本次 launch generation 未被新启动顶掉、未到总时限且参数合法。
    /// 新 generation 意味着用户可能已从 H 主窗重新启动同一 exe，旧取消清理循环必须停止，不能把新会话的进程当旧幽灵误杀。
    /// </summary>
    internal static bool ShouldContinueCancelCleanup(bool startCompleted, long expectedGeneration, long currentGeneration, long elapsedMs, long maxMs)
        => !startCompleted
           && expectedGeneration > 0
           && expectedGeneration == currentGeneration
           && elapsedMs >= 0
           && elapsedMs < maxMs;

    /// <summary>
    /// 取消/超时后的迟到清理终点判定：仅当 startTask 已完成、迟到 ContinueWith 已 settled、且迟到清理未被标记 pending 时才算结束；
    /// 任一不满足都由周期重扫继续接力，直到 ShouldContinueCancelCleanup 的 120s 软 deadline 或新 launch generation。
    /// </summary>
    internal static bool IsLaunchCleanupTerminal(bool startCompleted, bool lateSettled, bool latePending)
        => startCompleted && lateSettled && !latePending;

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
        RefreshGameResolutionIfSelfResized();
        try
        {
            var style = _styleBefore & ~(WS_CAPTION | WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_SYSMENU | WS_POPUP | WS_BORDER | WS_DLGFRAME);
            style |= WS_CHILD | WS_VISIBLE | WS_CLIPCHILDREN | WS_CLIPSIBLINGS;
            SetWindowLongPtr(GameHwnd, GWL_STYLE, new IntPtr(style));
            SetWindowPos(GameHwnd, IntPtr.Zero, 0, 0, 0, 0,
                SWP_FRAMECHANGED | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER);
            ApplyPlacement(_lastX, _lastY, _lastWidth, _lastHeight, true);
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
        RefreshGameResolutionIfSelfResized(); // 先检测游戏自改窗口并刷新 Initial，再按宿主面板摆放（避免先被 Resize 改回旧尺寸而丢失自改证据）
        (int x, int y, int width, int height) box;
        // 优先锁定嵌入时观察到的可信游戏原生比例：有些引擎不认启动参数、按自己的分辨率开窗
        // （例如 4:3/16:10），此时仍按启动面板比例 FitAspect 会把画面错误拉伸。GameAspect=0 表示
        // 窗口比例等于启动比例或不可信，这时才回退到 DesignAspect。
        var lockedAspect = GameAspect > 0 ? GameAspect : DesignAspect;
        if (!stretch && _keepNativeClientSize && _nativeClientWidth > 0 && _nativeClientHeight > 0)
        {
            // P1-Kirikiri：窗口大小变化时 TTVPWindowForm 内部的 1024×768 画面不会跟着缩放（实测始终 1:1
            // 绘在左上）：放大窗口只会右/下留白，缩小窗口只会裁掉右下。保持嵌入前原生客户区尺寸，在面板
            // 内居中（容器比原生小时居中裁剪，不拉伸）；窗口缩放/最大化时比例不变。
            box = ((width - _nativeClientWidth) / 2, (height - _nativeClientHeight) / 2,
                _nativeClientWidth, _nativeClientHeight);
        }
        else if (lockedAspect > 0 && !stretch)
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
        try { ApplyPlacement(_lastX, _lastY, box.width, box.height, true); } catch { }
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
        RefreshGameResolutionIfSelfResized();
        // 固定尺寸窗口：抖尺寸只会被引擎改回并附带错位；直接重新居中一次，不做尺寸变化。
        if (_nativeSizeOnly) { RepositionNativeActualSize(); return sent; }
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
        try { ApplyPlacement(_lastX, _lastY, targetW, targetH, true); } catch { }
        return sent;
    }

    /// <summary>
    /// 单步重排：把窗口摆成 width×height（只发一次 WM_SIZE）。
    /// 给界面的"异步节奏"用——界面上不能在 UI 线程 Thread.Sleep，要 Await 间隔。
    /// </summary>
    public void ApplyRelayoutStep(int width, int height)
    {
        if (!IsEmbedded) return;
        if (_nativeSizeOnly) { RepositionNativeActualSize(); return; }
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

    /// <summary>
    /// G1/G4：用户显式“脱离窗口”后调用。立即清除自有 Job 的 KILL_ON_JOB_CLOSE 并释放 Job/Process 所有权句柄，
    /// 使游戏作为独立进程继续运行；之后宿主正常关闭或崩溃都不再连带结束该游戏。adopted existing 无自有 Job，调用为空操作。
    /// </summary>
    public void ReleaseOwnedForDetach()
    {
        RecordStopMetric(false);
        DetachOwnedChildren();
    }

    public void Stop(bool killGame)
    {
        RecordStopMetric(killGame);
        // P1-A（M-4）：接管来的既存进程不归本会话所有，即使调用方传 killGame=true 也绝不结束它。
        if (AdoptedExisting)
        {
            if (!killGame) Detach();
            try { Process.Dispose(); } catch { }
            return;
        }
        if (killGame)
        {
            EndLaunchedProcess(Process, GameHwnd);
            // 根进程已退出时 Process 是接管的子进程；还要清掉账本里剩余的本次产生进程（启动器、辅助进程、尚未出窗的候选）。
            // CleanupOwnedRemaining 逐个核对创建时间，PID 被复用的无关进程 / 启动前已存在的进程不会被误杀。
            if (_launch is not null)
            {
                var confirmedExited = false;
                try { confirmedExited = HasActuallyExited(Process, out _); } catch { confirmedExited = false; }
                try { CleanupOwnedRemaining(_launch, confirmedExited ? SafePid(Process) : 0); }
                catch (Exception ex) { Log.Warn("清理本次启动相关进程失败：" + ex.Message); }
            }
            DisposeOwnedChildren(SnapshotOwned(_ownedChildren));
            _ownedChildren.Clear();
        }
        else
        {
            Detach();
            DetachOwnedChildren();
        }
        try { Process.Dispose(); } catch { }
    }

    /// <summary>
    /// 结束本次会话自己启动的目标进程（只作用于传入的 Process 对象，不按进程名找）：已退出直接返回；
    /// 否则先发 WM_CLOSE 请游戏正常落盘退出，等 graceMs（默认 2.5s）仍未退才 Kill(entireProcessTree:true) 并最多再等 5s。
    /// 加载期窗口线程忙/还没嵌入完成时也走同一路径，避免关宿主后留下本次启动的游戏；异常记日志返回 false。
    /// </summary>
    internal static bool EndLaunchedProcess(Process process, IntPtr hwnd, int gracefulWaitMs = 2500)
    {
        try
        {
            if (HasActuallyExited(process, out _)) return true;
            try { if (hwnd != IntPtr.Zero && IsWindow(hwnd)) PostMessage(hwnd, 0x0010, IntPtr.Zero, IntPtr.Zero); } catch { }
            if (process.WaitForExit(gracefulWaitMs) && HasActuallyExited(process, out _)) return true;
            try
            {
                Log.Info($"会话进程未响应关闭请求，强制结束进程树 PID={SafePid(process)}");
                long ft = 0;
                // 防 PID 复用：expectedFt 只取 process 自身身份（句柄）的 StartTime，不按 PID 重开取值；取不到保持 0，ForceTerminate 安全拒绝。
                try { ft = process.StartTime.ToUniversalTime().ToFileTimeUtc(); } catch { }
                var ok = KillOwnedProcessNow(process, ft, out var detail);
                if (!ok) Log.Warn($"强制结束会话进程失败 PID={SafePid(process)}：{detail}");
                else if (detail.Contains("Win32 TerminateProcess")) Log.Warn($"PID={SafePid(process)} .NET Kill(true) 未完成，已用 Win32 fallback：{detail}");
                return ok || HasActuallyExited(process, out _);
            }
            catch (Exception ex) { Log.Warn("强制结束会话进程失败：" + ex.Message); return false; }
        }
        catch (Exception ex) { Log.Warn("结束会话进程出错：" + ex.Message); return false; }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        RecordStopMetric(!AdoptedExisting);
        try { Detach(); } catch { }
        // P1-A（M-4）：接管来的既存进程不归宿主所有，Dispose 也只断开不结束。
        if (!AdoptedExisting)
        {
            var confirmedExited = false;
            try { confirmedExited = HasActuallyExited(Process, out _); } catch { confirmedExited = false; }
            if (!confirmedExited) { try { Stop(true); } catch { } }
            else if (_launch is not null)
            {
                // 目标进程自己先退出了，也把本次启动产生的其余同根进程收干净。
                try { CleanupOwnedRemaining(_launch, SafePid(Process)); } catch { }
            }
            DisposeOwnedChildren(SnapshotOwned(_ownedChildren));
            _ownedChildren.Clear();
        }
        try { Process.Dispose(); } catch { }
    }

    // ── 启动器 → 子进程追踪（按「PID + 创建时间」归属，绝不按名字/目录批量杀） ──

    /// <summary>启动器 root 退出后，等本次新产生的同根子进程出现/出窗的宽限期。</summary>
    private static readonly TimeSpan LauncherHandoffGrace = TimeSpan.FromSeconds(10);
    /// <summary>进程创建时间只做“不早于本次启动”的归属校验，给系统时钟/时间戳精度留 2 秒余量。</summary>
    private const long LauncherCreationSlackTicks = 2 * TimeSpan.TicksPerSecond;

    private readonly record struct ProcInfo(int Pid, int ParentPid, string? Path, long StartFileTime);

    private sealed class LaunchSnapshot
    {
        /// <summary>启动前所有可见 PID → 创建时间（FILETIME UTC）；同 PID 被复用后创建时间会不同。</summary>
        public Dictionary<int, long> Pids { get; } = new();
    }

    private readonly struct CandidatePick
    {
        public ProcInfo Info { get; }
        public bool Strong { get; }
        public IntPtr Hwnd { get; }
        public CandidatePick(ProcInfo info, bool strong, IntPtr hwnd) { Info = info; Strong = strong; Hwnd = hwnd; }
    }

    private sealed class LaunchState
    {
        public LaunchState(string rootDir, string gameExeFull) { RootDir = rootDir; GameExeFull = gameExeFull; }
        public string RootDir { get; }
        public string GameExeFull { get; }
        public int RootPid { get; set; }
        public long RootStartFileTime { get; set; }
        /// <summary>本次启动产生的 root 与同根新进程：PID → 创建时间 FILETIME（100ns UTC）。</summary>
        public Dictionary<int, long> Owned { get; } = new();
        /// <summary>上一次尝试结束后已经清理/退役的进程，不允许重试期间被再次接管或清理。</summary>
        public Dictionary<int, long> Retired { get; } = new();
        public void RetireOwned()
        {
            foreach (var kv in Owned) Retired[kv.Key] = kv.Value;
        }
    }

    private static LaunchSnapshot CaptureLaunchSnapshot(string rootDir)
    {
        var snapshot = new LaunchSnapshot();
        try
        {
            var rows = QueryProcessTable();
            var related = 0;
            foreach (var row in rows)
            {
                snapshot.Pids[row.Pid] = row.StartFileTime;
                if (row.Path is not null && IsUnderDirectory(row.Path, rootDir)) related++;
            }
            Log.Info($"[启动器追踪] 启动前快照：可见进程 {rows.Count} 个，其中位于游戏根目录 {related} 个（PID+创建时间已记录，既有进程不作为本次候选）");
        }
        catch (Exception ex)
        {
            Log.Warn("[启动器追踪] 启动前进程快照失败：" + ex.Message);
        }
        return snapshot;
    }

    private static void RegisterRoot(LaunchState state, Process proc)
    {
        var pid = SafePid(proc);
        state.RootPid = pid;
        long ft = 0;
        // 防 PID 复用：expectedFt 只取 proc 自身身份（句柄）的 StartTime，不按 PID 重开取值；取不到保持 0，后续以当前时间下限追踪、root 由 Process 对象负责。
        try { ft = proc.StartTime.ToUniversalTime().ToFileTimeUtc(); } catch { }
        if (ft != 0)
        {
            state.RootStartFileTime = ft;
            if (pid > 0) state.Owned[pid] = ft;
        }
        else
        {
            // 读不到创建时间：只以“现在”作为子进程创建时间下限；root 自身仍由 Process 对象负责结束。
            state.RootStartFileTime = DateTime.UtcNow.ToFileTimeUtc();
        }
    }

    /// <summary>
    /// 从当前进程表里挑出“本次启动新出现、可读完整路径、位于同一游戏根目录（含子目录）、创建时间不早于本次启动”
    /// 且不在启动前快照/上一轮退役名单里的进程，并把首次发现的进程记入 state.Owned。
    /// 只覆盖自 本次 root 启动以来新出现的同根进程；既有进程从未进入账本。
    /// </summary>
    private static List<ProcInfo> DiscoverNewSameRoot(LaunchState state, LaunchSnapshot snapshot, List<ProcInfo> rows, int rootPid)
    {
        var ours = new List<ProcInfo>();
        try
        {
            var self = Environment.ProcessId;
            foreach (var row in rows)
            {
                if (row.Pid <= 4 || row.Pid == self || row.Pid == rootPid) continue;
                if (row.Path is null || !IsUnderDirectory(row.Path, state.RootDir)) continue;
                if (row.StartFileTime <= 0) continue;
                if (!IsNewSinceSnapshot(row, snapshot)) continue;
                if (state.Retired.TryGetValue(row.Pid, out var retiredFt) && retiredFt == row.StartFileTime) continue;
                if (row.StartFileTime < state.RootStartFileTime - LauncherCreationSlackTicks) continue;
                if (!state.Owned.TryGetValue(row.Pid, out var ownedFt) || ownedFt != row.StartFileTime)
                {
                    state.Owned[row.Pid] = row.StartFileTime;
                    Log.Info($"[启动器追踪] 发现本次新出现的同根进程 PID={row.Pid} parent={row.ParentPid} 路径={row.Path} → 计入本次启动归属（用于接管/清理）");
                }
                ours.Add(row);
            }
        }
        catch (Exception ex)
        {
            Log.Warn("[启动器追踪] 枚举本次新同根进程失败：" + ex.Message);
        }
        return ours;
    }

    private static bool IsNewSinceSnapshot(ProcInfo row, LaunchSnapshot snapshot)
    {
        if (!snapshot.Pids.TryGetValue(row.Pid, out var oldFt)) return true;
        // 同一 PID：创建时间一致就是启动前已存在的进程；只有明确不同的创建时间（PID 复用）才算新进程。
        return oldFt != 0 && row.StartFileTime != 0 && oldFt != row.StartFileTime;
    }

    private static List<CandidatePick> BuildLauncherPicks(LaunchState state, List<ProcInfo> ours, List<ProcInfo> allRows, int rootPid)
    {
        var picks = new List<CandidatePick>();
        var parentOf = new Dictionary<int, int>();
        foreach (var row in allRows)
        {
            try { parentOf[row.Pid] = row.ParentPid; } catch { }
        }
        foreach (var row in ours)
        {
            if (row.Pid == rootPid) continue;
            if (!state.Owned.TryGetValue(row.Pid, out var ownedFt) || ownedFt != row.StartFileTime) continue;
            var strong = IsDescendantOf(row.Pid, rootPid, parentOf) ||
                         string.Equals(row.Path, state.GameExeFull, StringComparison.OrdinalIgnoreCase);
            // 严格枚举（排除 owner/工具窗）优先；部分引擎（实测 Kirikiri TTVPWindowForm）的主窗带 owner，
            // 对“启动器新产生的同根子进程”允许放宽 owner 条件（仍要求可见顶层、非工具窗、面积 >10000 像素²）。
            var hwnd = PickGameWindowByPid(row.Pid);
            if (hwnd == IntPtr.Zero) hwnd = PickCandidateWindowByPid(row.Pid);
            picks.Add(new CandidatePick(row, strong, hwnd));
        }
        return picks;
    }

    /// <summary>沿父 PID 链向上找启动器 root。root 已退出不在进程表里也没关系：直接比较候选的 ParentPid 即可。</summary>
    private static bool IsDescendantOf(int pid, int ancestorPid, Dictionary<int, int> parentOf)
    {
        var cur = pid;
        for (var depth = 0; depth < 32; depth++)
        {
            if (!parentOf.TryGetValue(cur, out var parent)) return false;
            if (parent == ancestorPid) return true;
            if (parent <= 4 || parent == cur) return false;
            cur = parent;
        }
        return false;
    }

    private static CandidatePick? PickLauncherCandidate(List<CandidatePick> picks, int preferredPid)
    {
        if (picks.Count == 0) return null;
        CandidatePick? best = null;
        // 1) 有可见窗口的“强归属”候选（root 后代或与 root 同一 exe 路径）优先。
        foreach (var p in picks)
        {
            if (p.Hwnd == IntPtr.Zero || !p.Strong) continue;
            if (best is null || EarlierCandidate(p, best.Value)) best = p;
        }
        if (best is not null) return best;

        // 2) 强归属候选还活着（只是尚未出窗）：锁定最早的那个或当前已锁定的，继续等窗。
        var anyStrong = false;
        CandidatePick? preferredStrong = null;
        CandidatePick? earliestStrong = null;
        foreach (var p in picks)
        {
            if (!p.Strong) continue;
            anyStrong = true;
            if (p.Info.Pid == preferredPid) preferredStrong = p;
            if (earliestStrong is null || EarlierCandidate(p, earliestStrong.Value)) earliestStrong = p;
        }
        if (anyStrong) return preferredStrong ?? earliestStrong;

        // 3) 没有强归属候选时，才接受已有可见窗口的“弱归属”同根新进程（例如经中间 shell 启动、父链已断）。
        foreach (var p in picks)
        {
            if (p.Hwnd == IntPtr.Zero) continue;
            if (best is null || EarlierCandidate(p, best.Value)) best = p;
        }
        if (best is not null) return best;

        // 4) 只有弱归属候选存活且未出窗：保持当前锁定，否则取最早创建的。
        foreach (var p in picks) if (p.Info.Pid == preferredPid) return p;
        foreach (var p in picks)
        {
            if (best is null || EarlierCandidate(p, best.Value)) best = p;
        }
        return best;
    }

    private static bool EarlierCandidate(CandidatePick a, CandidatePick b)
        => a.Info.StartFileTime != b.Info.StartFileTime
            ? a.Info.StartFileTime < b.Info.StartFileTime
            : a.Info.Pid < b.Info.Pid;

    private static Process? TryOpenVerifiedProcess(ProcInfo info)
    {
        try
        {
            var p = Process.GetProcessById(info.Pid);
            try
            {
                // 与 TryPickNewlyLaunched 同理：NativeHostWindow.WatchGameProcess 仍直接信任 proc.HasExited，不把 HasExited=True 的幽灵交给会话/接管。
                if (p.HasExited) { p.Dispose(); return null; }
                var actual = GetProcessStartFileTime(info.Pid);
                if (actual != 0 && info.StartFileTime != 0 && actual != info.StartFileTime)
                {
                    p.Dispose();
                    return null;   // PID 在选取与打开之间被复用：拒绝认领
                }
                return p;
            }
            catch
            {
                try { p.Dispose(); } catch { }
                return null;
            }
        }
        catch { return null; }
    }

    /// <summary>强制清理账本里仍存活、且创建时间与记账一致的本次启动产生进程（及其进程树）。</summary>
    private static void CleanupOwnedRemaining(LaunchState state, int excludePid)
    {
        // 停止前再补扫一次：root/真实游戏进程正常响应 WM_CLOSE 自行退出时不会走 Kill(true) 的树清理，
        // 它在本会话期间派生、尚未出窗的辅助进程可能还没来得及被轮询登记；按“启动器后代 + 本次创建时间”
        // 补记到账本后再逐个结束（不是启动器后代、启动前已有、其它目录的进程一律不进入账本）。
        try { TrackOwnedDescendants(state); } catch { }
        var self = Environment.ProcessId;
        foreach (var kv in state.Owned.ToArray())
        {
            var pid = kv.Key;
            var expectedFt = kv.Value;
            if (pid <= 4 || pid == self || pid == excludePid) continue;
            try
            {
                Process p;
                try { p = Process.GetProcessById(pid); }
                catch { continue; }   // 已退出
                using (p)
                {
                    if (p.HasExited && HasActuallyExited(p, out _)) continue;
                    var actualFt = GetProcessStartFileTime(pid);
                    if (actualFt == 0 || expectedFt == 0 || actualFt != expectedFt)
                    {
                        // 读不到或创建时间不一致：宁可漏杀也不误杀被复用的 PID。
                        Log.Warn($"[启动器追踪] 跳过 PID={pid}：创建时间与本次归属账本不一致或不可读（不误杀）");
                        continue;
                    }
                    Log.Info($"[启动器追踪] 清理本次启动相关进程 PID={pid}（创建时间匹配，结束进程树）");
                    try
                    {
                        var ended = KillOwnedProcessNow(p, expectedFt, out var detail);
                        if (!ended) Log.Warn($"[启动器追踪] 结束 PID={pid} 失败：{detail}");
                        else Log.Info($"[启动器追踪] 已结束 PID={pid}：{detail}");
                        if (ended && detail.Contains("Win32 TerminateProcess")) Log.Warn($"PID={pid} .NET Kill(true) 未完成，已用 Win32 fallback：{detail}");
                    }
                    catch (Exception ex)
                    {
                        try { if (!HasActuallyExited(p, out _)) Log.Warn($"[启动器追踪] 结束 PID={pid} 失败：{ex.Message}"); } catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"[启动器追踪] 清理 PID={pid} 出错：{ex.Message}");
            }
        }
    }

    private static void TrackOwnedDescendants(LaunchState state)
    {
        if (state.Owned.Count == 0) return;
        var rows = QueryProcessTable();
        var parentOf = new Dictionary<int, int>();
        var byPid = new Dictionary<int, ProcInfo>();
        foreach (var row in rows)
        {
            try { parentOf[row.Pid] = row.ParentPid; byPid[row.Pid] = row; } catch { }
        }
        var self = Environment.ProcessId;
        foreach (var row in rows)
        {
            if (row.Pid <= 4 || row.Pid == self) continue;
            if (state.Owned.ContainsKey(row.Pid)) continue;
            if (row.Path is null || !IsUnderDirectory(row.Path, state.RootDir)) continue;
            if (row.StartFileTime <= 0) continue;
            if (row.StartFileTime < state.RootStartFileTime - LauncherCreationSlackTicks) continue;
            if (!IsDescendantOfAnyOwned(row, parentOf, byPid, state)) continue;
            state.Owned[row.Pid] = row.StartFileTime;
            Log.Info($"[启动器追踪] 停止/清理前补齐本次启动派生的后代进程 PID={row.Pid} parent={row.ParentPid} 路径={row.Path}");
        }
    }

    private static bool IsDescendantOfAnyOwned(ProcInfo row, Dictionary<int, int> parentOf,
        Dictionary<int, ProcInfo> byPid, LaunchState state)
    {
        var cur = row.Pid;
        for (var depth = 0; depth < 32; depth++)
        {
            if (!parentOf.TryGetValue(cur, out var parent)) return false;
            if (state.Owned.TryGetValue(parent, out var ownedFt))
            {
                if (byPid.TryGetValue(parent, out var parentRow))
                {
                    // 父 PID 当前仍存在：必须与账本记录的创建时间一致，防止 PID 复用后误认。
                    if (parentRow.StartFileTime != ownedFt) return false;
                }
                else if (row.StartFileTime < ownedFt - LauncherCreationSlackTicks)
                {
                    // 父进程已退出（ParentPid 只是历史残留）：子进程不可能早于父进程创建。
                    return false;
                }
                // 只有在本根目录内、且为本次启动派生的进程才算（前面已校验路径与创建时间）。
                return true;
            }
            if (parent <= 4 || parent == cur) return false;
            cur = parent;
        }
        return false;
    }

    private static void CleanupOwnedForFailure(LaunchState state, Process? target)
    {
        var targetGone = true;
        if (target is not null)
        {
            try
            {
                targetGone = false;
                try { targetGone = HasActuallyExited(target, out _); } catch { targetGone = false; }
                if (!targetGone)
                {
                    Log.Info($"[启动器追踪] 启动失败，结束会话目标进程树 PID={SafePid(target)}");
                    long ft = 0;
                    // 防 PID 复用：expectedFt 只取 target 自身身份（句柄）的 StartTime，不按 PID 重开取值；取不到保持 0，ForceTerminate 安全拒绝。
                    try { ft = target.StartTime.ToUniversalTime().ToFileTimeUtc(); } catch { }
                    var detail = "";
                    try { targetGone = KillOwnedProcessNow(target, ft, out detail); }
                    catch (Exception ex) { detail = "KillOwnedProcessNow 异常：" + ex.Message; targetGone = false; }
                    if (!targetGone) Log.Warn($"[启动器追踪] 强制结束会话目标 PID={SafePid(target)} 失败：{detail}");
                    else if (detail.Contains("Win32 TerminateProcess")) Log.Warn($"PID={SafePid(target)} .NET Kill(true) 未完成，已用 Win32 fallback：{detail}");
                }
            }
            catch (Exception ex) { Log.Warn($"[启动器追踪] 启动失败清理目标 PID={SafePid(target)} 出错：{ex.Message}"); }
        }
        try { CleanupOwnedRemaining(state, target is not null && targetGone ? SafePid(target) : 0); } catch { }
        try { target?.Dispose(); } catch { }
    }

    private static bool IsUnderDirectory(string path, string directory)
    {
        try
        {
            var dir = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                      + Path.DirectorySeparatorChar;
            var full = Path.GetFullPath(path);
            return full.StartsWith(dir, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    internal static long GetProcessStartFileTime(int pid)
    {
        if (pid <= 0) return 0;
        var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
        if (h == IntPtr.Zero) return 0;
        try
        {
            if (!GetProcessTimes(h, out var creation, out _, out _, out _)) return 0;
            return ((long)creation.dwHighDateTime << 32) | creation.dwLowDateTime;
        }
        finally { CloseHandle(h); }
    }

    private static List<ProcInfo> QueryProcessTable()
    {
        var list = new List<ProcInfo>();
        var snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snap == IntPtr.Zero || snap == new IntPtr(-1))
        {
            // 极少数受限环境拿不到 Toolhelp：退回 Process API（拿不到父 PID，仍可用路径+创建时间做弱归属）。
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    string? path = null;
                    try { path = p.MainModule?.FileName; } catch { }
                    long ft = 0;
                    try { ft = p.StartTime.ToUniversalTime().ToFileTimeUtc(); } catch { }
                    list.Add(new ProcInfo(SafePid(p), 0, path, ft));
                }
                catch { }
                finally { try { p.Dispose(); } catch { } }
            }
            return list;
        }
        try
        {
            var pe = new PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32W>(), szExeFile = string.Empty };
            if (Process32FirstW(snap, ref pe))
            {
                do
                {
                    var pid = (int)pe.th32ProcessID;
                    var ppid = (int)pe.th32ParentProcessID;
                    string? path = null;
                    long ft = 0;
                    if (pid > 4)
                    {
                        var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
                        if (h != IntPtr.Zero)
                        {
                            try
                            {
                                path = TryQueryProcessPath(h);
                                if (GetProcessTimes(h, out var creation, out _, out _, out _))
                                    ft = ((long)creation.dwHighDateTime << 32) | creation.dwLowDateTime;
                            }
                            finally { CloseHandle(h); }
                        }
                    }
                    list.Add(new ProcInfo(pid, ppid, path, ft));
                } while (Process32NextW(snap, ref pe));
            }
        }
        finally { CloseHandle(snap); }
        return list;
    }

    private static string? TryQueryProcessPath(IntPtr process)
    {
        foreach (var capacity in new[] { 1024, 32768 })
        {
            var sb = new StringBuilder(capacity);
            uint size = (uint)capacity;
            if (QueryFullProcessImageNameW(process, 0, sb, ref size)) return sb.ToString();
        }
        return null;
    }

    private const uint TH32CS_SNAPPROCESS = 0x00000002;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME { public uint dwLowDateTime; public uint dwHighDateTime; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PROCESSENTRY32W
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public UIntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool Process32FirstW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool Process32NextW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CloseHandle(IntPtr hObject);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetProcessTimes(IntPtr hProcess, out FILETIME lpCreationTime, out FILETIME lpExitTime, out FILETIME lpKernelTime, out FILETIME lpUserTime);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageNameW(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);
    private const uint PROCESS_TERMINATE = 0x0001;
    private const uint SYNCHRONIZE = 0x00100000;

    // ── Win32 ──

    /// <summary>
    /// 枚举该进程的可见窗口，挑面积最大的那个（有些引擎的 MainWindowHandle 指向隐藏外壳）。
    /// P1-A（M-9）：排除 owner/工具窗口，优先带标题的窗口；启动画面/Media 子窗不再压过真正主窗。
    /// </summary>
    private static IntPtr PickGameWindow(Process proc)
        => PickGameWindowByPid(SafePid(proc));

    private static IntPtr PickGameWindowByPid(int processId)
    {
        // P1-Kirikiri（对魔忍雪风）：实际承载画面的 TTVPWindowForm 是 TApplication 的 owned 顶层窗口；
        // TApplication 是 0×0 的 VCL 应用壳（WS_VISIBLE 且带标题，Process.MainWindowHandle 会指向它）。
        // 严格枚举排除 owner → 返回 0 → 旧调用方回退 MainWindowHandle，把 0×0 壳 SetParent/MoveWindow
        // 成宿主大小，而 TTVPWindowForm 仍是独立顶层窗口浮在外面（看起来像"内容被拉伸"）。
        // 因此严格枚举为空时放宽 owner（仍要求可见顶层、非工具窗、面积 >10000 像素²），与 launcher 子进程同口径。
        var hwnd = PickVisibleMainWindowByPid(processId, allowOwned: false);
        if (hwnd == IntPtr.Zero) hwnd = PickVisibleMainWindowByPid(processId, allowOwned: true);
        return hwnd;
    }

    private static IntPtr PickCandidateWindowByPid(int processId)
        => PickVisibleMainWindowByPid(processId, allowOwned: true);

    /// <summary>MainWindowHandle 兜底前的可用性校验：可见、非工具窗、顶层、面积 >10000 像素²。
    /// 拒绝 Kirikiri 的 0×0 TApplication 壳，避免把壳当成游戏窗口嵌入。</summary>
    private static bool IsUsableTopLevelGameWindow(IntPtr hwnd)
    {
        try
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || !IsWindowVisible(hwnd)) return false;
            var ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
            if ((ex & WS_EX_TOOLWINDOW) != 0) return false;
            if (!GetWindowRect(hwnd, out var r)) return false;
            var area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
            return area > 10000;
        }
        catch { return false; }
    }

    private static IntPtr UsableMainWindowHandle(Process proc)
    {
        try
        {
            var h = proc.MainWindowHandle;
            return IsUsableTopLevelGameWindow(h) ? h : IntPtr.Zero;
        }
        catch { return IntPtr.Zero; }
    }

    private static IntPtr PickVisibleMainWindowByPid(int processId, bool allowOwned)
    {
        IntPtr best = IntPtr.Zero;
        long bestArea = 0;
        var bestScore = long.MinValue;
        if (processId <= 0) return IntPtr.Zero;
        var wantedPid = (uint)processId;
        try
        {
            EnumWindows((h, _) =>
            {
                GetWindowThreadProcessId(h, out var pid);
                if (pid != wantedPid) return true;
                if (!IsWindowVisible(h)) return true;
                if (!allowOwned && GetWindow(h, GW_OWNER) != IntPtr.Zero) return true;
                var ex = GetWindowLongPtr(h, GWL_EXSTYLE).ToInt64();
                if ((ex & WS_EX_TOOLWINDOW) != 0) return true;
                if (!GetWindowRect(h, out var r)) return true;
                long area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
                var titleLen = GetWindowTextLength(h);
                // 有标题的主窗口加权；面积仍是主因子（阈值仍是 >10000 像素²）。
                var score = area * (titleLen > 0 ? 2 : 1);
                if (score > bestScore) { bestScore = score; bestArea = area; best = h; }
                return true;
            }, IntPtr.Zero);
        }
        catch { }
        return bestArea > 10000 ? best : IntPtr.Zero;
    }

    /// <summary>
    /// P1-A（M-9）：运行中游戏重建窗口（切分辨率/全屏切换/Launcher→主进程）后旧 HWND 会失效。
    /// 若当前 GameHwnd 已不是有效窗口，按同一 PID 重新 PickGameWindow 并重新嵌入（回到原宿主子窗口）。
    /// 返回是否发生了重找并成功重新嵌入。可在 UI 定时检查里调用。
    /// </summary>
    public bool TryRecoverGameWindow(bool allowHiddenCurrent = false)
    {
        if (!IsEmbedded || _disposed) return false;
        // 正常运行时只在旧句柄被销毁后重找；启动等待期额外允许“旧窗口还在但已隐藏”：
        // SDL/Godot 等引擎会用临时窗口启动，再隐藏/销毁它并显示真正主窗。
        if (GameHwnd != IntPtr.Zero && IsWindow(GameHwnd) && (!allowHiddenCurrent || IsWindowVisible(GameHwnd))) return false;
        var host = HostHwnd;
        if (host == IntPtr.Zero || !IsWindow(host)) return false;
        IntPtr fresh = IntPtr.Zero;
        try
        {
            fresh = PickGameWindow(Process);
            if (fresh == IntPtr.Zero) fresh = UsableMainWindowHandle(Process);
            if (fresh == IntPtr.Zero) fresh = Process.MainWindowHandle;
            if (fresh == IntPtr.Zero || fresh == GameHwnd) return false;
            _styleBefore = GetWindowLongPtr(fresh, GWL_STYLE).ToInt64();
            _exStyleBefore = GetWindowLongPtr(fresh, GWL_EXSTYLE).ToInt64();
            GameHwnd = fresh;
            IsEmbedded = false;
            var (ok, msg) = Embed(host);
            Log.Info($"游戏窗口句柄失效：已重找 HWND=0x{fresh.ToInt64():X} 并重新嵌入 → {msg}");
            return ok;
        }
        catch (Exception ex)
        {
            Log.Warn("重找游戏窗口失败：" + ex.Message);
            return false;
        }
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
    private const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
    private const uint GW_OWNER = 4;
    private const long WS_EX_TOOLWINDOW = 0x00000080;
    private const long WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000, WS_MINIMIZEBOX = 0x00020000,
        WS_MAXIMIZEBOX = 0x00010000, WS_SYSMENU = 0x00080000, WS_POPUP = unchecked((int)0x80000000),
        WS_BORDER = 0x00800000, WS_DLGFRAME = 0x00400000,
        WS_CHILD = 0x40000000, WS_VISIBLE = 0x10000000, WS_CLIPCHILDREN = 0x02000000, WS_CLIPSIBLINGS = 0x04000000;
    private const int SW_SHOW = 5;
    private const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010, SWP_FRAMECHANGED = 0x0020;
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
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr hWnd);
    [DllImport("shell32.dll")] private static extern int SHGetKnownFolderPath(ref Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out RECT rect);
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
