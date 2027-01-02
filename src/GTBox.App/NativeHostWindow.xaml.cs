using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using GTBox.App.Views;
using GTBox.Core;
using GTBox.Core.Injection;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Runtime;

namespace GTBox.App;

/// <summary>
/// 原生引擎（Ren'Py / KiriKiri / RGSS / Tyrano…）的三栏宿主：
/// 左=信息/日志，中=SetParent 嵌进来的游戏窗口，右=工具栏（应用译文/还原/重新嵌入/脱离/截图/结束）。
/// 翻译仍用"启动前写回"，嵌入只是让游戏在 GTBox 里跑。
/// </summary>
public partial class NativeHostWindow : Window
{
    private readonly GameEntry _game;
    private readonly Func<Task<(bool ok, string message)>>? _apply;
    private readonly Func<Task<(bool ok, string message)>>? _restore;
    /// <summary>Godot 安全运行副本模式：原游戏不改；禁止侧栏/覆盖层“应用译文”再对原件全量写回（4.5+ 压缩二进制可能损坏）。</summary>
    private bool IsSafeRunCopy => _prep?.RunCopyGame is not null;
    private readonly bool _autoTest;
    private readonly string? _autoShot;
    private readonly bool _adoptOnly;
    private readonly int _attachPid;
    private readonly IntPtr _attachHwnd;
    private readonly bool _deferReveal;
    private readonly ConstructivistLoadingWindow? _loadingWindow;
    private bool _startupReady;
    private bool _startupCanceled;
    private bool _startupFailureHandled;
    private static readonly List<NativeHostWindow> _openHosts = new();
    internal static bool AnyOpenHost => _openHosts.Any(w => !w._hostClosed);
    private NativeEmbedSession? _session;
    private CancellationTokenSource? _startCts;
    private bool _actionBusy;
    private RgssInjectionClient? _rgssInject;
    private RgssG1Client? _rgssG1;
    private int _rgssInjectTick;
    private bool _rgssInjectBusy;
    private bool _rgssInjectHooked;
    private bool _rgssModifierBusy;
    private bool _rgssModifierReading;
    private RuntimeModifierState? _rgssModifierState;
    private string _rgssInjectHookScript = "";
    private readonly System.Windows.Threading.DispatcherTimer FitTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private HostChild? _host;
    private GTBox.Core.Runtime.RuntimeTranslationPrep.Result? _prep;
    private ConstructivistHostOverlayWindow? _overlay;
    private bool _hostClosed;
    private bool _userDetached;
    private bool _embedFailed;
    private bool _gameExitHandled;
    private Process? _watchedProcess;
    private string _lastError = "";
    private RuntimeMapSnapshot? _mapSnapshot;
    private System.Windows.Threading.DispatcherTimer? _rgssMapTimer;
    private System.Windows.Threading.DispatcherTimer? _hwndWatch;
    private string[] _boundaryHints = Array.Empty<string>();

    public NativeHostWindow(GameEntry game, Func<Task<(bool ok, string message)>>? apply,
        Func<Task<(bool ok, string message)>>? restore, bool autoTest = false, bool adoptExistingOnly = false,
        int attachPid = 0, IntPtr attachHwnd = default,
        bool deferRevealUntilReady = false, ConstructivistLoadingWindow? loadingWindow = null)
    {
        InitializeComponent();
        HostWindowChrome.Attach(this);
        Title = "GTBox · " + game.DisplayTitle;
        _game = game;
        _apply = apply;
        _restore = restore;
        _autoTest = autoTest;
        _adoptOnly = adoptExistingOnly;
        _attachPid = attachPid;
        _attachHwnd = attachHwnd;
        _deferReveal = deferRevealUntilReady && !autoTest && !adoptExistingOnly && loadingWindow is not null;
        _loadingWindow = _deferReveal ? loadingWindow : null;
        _openHosts.Add(this);
        if (_deferReveal)
        {
            // 加载期间宿主必须真实存在 HWND/HwndHost 但绝不露在屏幕内：屏幕外、无任务栏、不抢焦点。
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -32000;
            Top = -32000;
            ShowInTaskbar = false;
            ShowActivated = false;
            _loadingWindow!.CancelRequested += OnLoadingCancelRequested;
            _loadingWindow.Topmost = true; // 加载期间压在Unity门控/顶层游戏之上；reveal/错误/取消时复位
            DpiChanged += (_, _) =>
            {
                if (_hostClosed || !_deferReveal || !_startupReady) return;
                try { Dispatcher.BeginInvoke(new Action(() => { if (!_hostClosed && _startupReady) ResizeSessionToHost(); }), System.Windows.Threading.DispatcherPriority.Background); } catch { }
            };
        }
        var ticks = 0;
        FitTimer.Tick += (_, _) =>
        {
            ticks++;
            if (_session is { IsEmbedded: true })
            {
                ResizeSessionToHost();
                _session.ReapplyChrome();
            }
            if (ticks >= 8) FitTimer.Stop();
        };
        Topmost = autoTest;
        _autoShot = Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_SHOT");
        TitleText.Text = game.DisplayTitle;
        ModeText.Text = _adoptOnly ? "原生窗口嵌入（附加运行中游戏 · 仅接管窗口/不写回）" : "原生窗口嵌入（按引擎准备运行时翻译）";
        InfoText.Text = $"引擎：{game.EngineName}\n目录：{game.RootDir}\n{game.ExePath}";
        SetupCheatPanel();
        _host = new HostChild();
        HostArea.Children.Add(_host);
        // 面板尺寸会变（收起侧栏、窗口缩放），但窗口的 SizeChanged 管不到它 ——
        // 不监听这里，收起侧栏后游戏窗口会停在旧位置，看起来"不居中"。
        HostArea.SizeChanged += OnHostAreaSizeChanged;
        Loaded += async (_, _) => await StartAsync();
        if (!_deferReveal)
            Loaded += (_, _) => Dispatcher.BeginInvoke(new Action(EnsureOverlay),
                System.Windows.Threading.DispatcherPriority.Loaded);
        Closed += (_, _) =>
        {
            _hostClosed = true;
            _openHosts.Remove(this);
            try { if (_loadingWindow is not null) _loadingWindow.CancelRequested -= OnLoadingCancelRequested; } catch { }
            try { _rgssInject?.Dispose(); } catch { }
            _rgssInject = null;
            try { _rgssG1?.Dispose(); } catch { }
            _rgssG1 = null;
            try { _overlay?.Close(); } catch { }
            try
            {
                var s = _session;
                if (s is not null) s.Process.Exited -= OnGameProcessExited;
            }
            catch { }
            // 无论用户点关闭、点「结束游戏」还是游戏自己退出：宿主窗口消失后必须把 GTBox 主界面带回前台。
            ReturnToOwnerShell();
        };
        if (RgssCheats.Supports(_game))
        {
            _rgssMapTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _rgssMapTimer.Tick += (_, _) => PollRgssMap();
            _rgssMapTimer.Start();
        }
        Closed += (_, _) => { try { _rgssMapTimer?.Stop(); } catch { } };
        // 有些引擎启动后会自己改窗口尺寸/样式：前几秒持续顶到宿主大小
        FitTimer.Start();
        // P1-A（M-9）：游戏运行中重建窗口（切分辨率/全屏切换）后旧 HWND 失效 —— 每 1.5 秒复核一次并重找、重新嵌入。
        _hwndWatch = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _hwndWatch.Tick += (_, _) =>
        {
            // 退出确认兜底：Exited 事件可能误报/漏报或订阅前已退出；每 1.5s 用 HasActuallyExited 确认，真退出才自动关闭宿主。
            if (_hostClosed || _gameExitHandled) return;
            var watchedSession = _session;
            var watchedProc = _watchedProcess;
            if (watchedSession is not null && watchedProc is not null) HandleGameExited(watchedProc);
            if (_hostClosed || _gameExitHandled) return;
            if (_hostClosed || _session is not { IsEmbedded: true } || _actionBusy) return;
            try
            {
                if (_session.TryRecoverGameWindow())
                {
                    ResizeSessionToHost();
                    Log("游戏窗口句柄已失效：已按同一 PID 重新拾取并嵌入，面板尺寸已重排。");
                    try { if (IsResolutionMatchMode()) _ = AlignHostToGameResolutionAsync(auto: true); } catch { }
                }
            }
            catch { }
        };
        _hwndWatch.Start();
        Closed += (_, _) => { try { _hwndWatch?.Stop(); } catch { } };
    }

    /// <summary>
    /// RGSS VX Ace 运行时注入改为显式 opt-in：只有 GTBOX_RGSS_INJECT=1 才自动加载探针。
    /// 背景（2026-12-22）：探针 DLL（GTBoxRgssProbe32.dll）在嵌入后约 4s 被远程线程 LoadLibrary 进游戏进程；
    /// 对鲁克斯利亚遗迹（RGSS300，4:3 640×480）会偶发让内嵌 RGSS Player 永久停在黑屏，
    /// 而同一副本 GTBOX_RGSS_INJECT=0 时同几何（1096×822）正常显示标题菜单。默认关闭可避免该风险，
    /// 需要 F8 修改器/实时地图时仍可安装补丁脚本，或显式设置 GTBOX_RGSS_INJECT=1 选择启用运行时注入。
    /// </summary>
    private static bool RgssRuntimeInjectionOptIn()
        => string.Equals(Environment.GetEnvironmentVariable("GTBOX_RGSS_INJECT"), "1", StringComparison.Ordinal);

    private void LogRgss(string msg, bool warn = false)
    {
        try { if (warn) GTBox.Core.Log.Warn("RGSS: " + msg); else GTBox.Core.Log.Info("RGSS: " + msg); } catch { }
        Log(msg);
    }

    /// <summary>线程安全的主机文件日志（可在 Task.Run/线程池线程调用；不触碰 UI 绑定对象）。</summary>
    private static void LogRgssSafe(string msg, bool warn = false)
    {
        try { if (warn) GTBox.Core.Log.Warn("RGSS: " + msg); else GTBox.Core.Log.Info("RGSS: " + msg); } catch { }
    }

    /// <summary>采样已嵌入游戏窗口的实际屏幕亮度（0..255）；失败返回 -1（不参与看门狗判断）。</summary>
    private static async Task<double> TryRgssLumaAsync(IntPtr hwnd)
    {
        return await Task.Run(() =>
        {
            try
            {
                if (hwnd == IntPtr.Zero || !GTBox.App.Ocr.OcrService.TryGetWindowRect(hwnd, out var r)) return -1.0;
                var w = r.Right - r.Left; var h = r.Bottom - r.Top;
                if (w <= 0 || h <= 0 || w > 10000 || h > 10000) return -1.0;
                // 宿主切全屏/最小化/窗口移到屏幕外（如 -32000 占位）时画面采样不可用，不能当作黑屏计入看门狗。
                if (r.Left <= -30000 || r.Top <= -30000 || r.Right <= 0 || r.Bottom <= 0) return -1.0;
                using var bmp = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = System.Drawing.Graphics.FromImage(bmp))
                    g.CopyFromScreen(r.Left, r.Top, 0, 0, new System.Drawing.Size(w, h));
                double sum = 0; var n = 0;
                var sx = Math.Max(1, w / 64); var sy = Math.Max(1, h / 64);
                for (var y = 0; y < h; y += sy)
                    for (var x = 0; x < w; x += sx)
                    {
                        var c = bmp.GetPixel(x, y);
                        sum += 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
                        n++;
                    }
                return n > 0 ? sum / n : -1.0;
            }
            catch { return -1.0; }
        });
    }

    /// <summary>
    /// T2 嵌入首帧等待（VX Ace）：真机对照显示，sayoko 在 GTBox 嵌入后子窗先黑屏，约 14 秒后由游戏自行完成首帧渲染（标题画面）；
    /// 首帧前任何输入（鼠标/键盘）或宿主每 500ms 的亮度采样循环都会打断渲染并持续黑屏（Round106 真机对照）。
    /// 因此这里只做纯等待（默认 15s，不采样、不发送输入），随后单次采样确认；仍近黑则再等 2.5s 复测一次；
    /// 仍黑且未禁用时才作为兜底激活宿主并向安全区域 (0.85,0.15) 点击一次复测。非黑屏游戏（rux/HeNTeRia）等待后首采样即返回。
    /// 诊断开关：GTBOX_EMBED_FIRSTFRAME_WAIT_MS 调纯等待时长（默认 15000，最小 1000）；GTBOX_EMBED_WAKE=0 禁用兜底点击。
    /// </summary>
    private async Task WaitEmbeddedFirstFrameAsync(NativeEmbedSession session)
    {
        try
        {
            if (session is null || !session.IsEmbedded || _hostClosed || !IsVisible) return;
            if (!string.Equals(_game.EngineId, "vxace", StringComparison.OrdinalIgnoreCase)) return;
            var waitMs = ReadLoadingEnvMs("GTBOX_EMBED_FIRSTFRAME_WAIT_MS", 15000, 1000, 60000);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            await Task.Delay(waitMs);
            if (_hostClosed || _session is null || !ReferenceEquals(_session, session)) return;
            var l1 = await TryRgssLumaAsync(session.GameHwnd);
            if (l1 < 0) { LogRgss("嵌入首帧等待：亮度采集不可用，跳过等待"); return; }
            if (l1 >= 20)
            {
                LogRgss($"嵌入首帧等待完成：{sw.ElapsedMilliseconds}ms 后 luma={l1:F1}（纯等待期未采样/未发送输入，游戏自行渲染）");
                return;
            }
            await Task.Delay(2500);
            if (_hostClosed || _session is null || !ReferenceEquals(_session, session)) return;
            var l2 = await TryRgssLumaAsync(session.GameHwnd);
            if (l2 >= 20)
            {
                LogRgss($"嵌入首帧等待完成：{sw.ElapsedMilliseconds}ms 后 luma={l2:F1}（游戏自行渲染）");
                return;
            }
            LogRgss($"嵌入首帧等待 {sw.ElapsedMilliseconds}ms 后仍近黑（luma={l1:F1}/{l2:F1}）", warn: true);
            if (string.Equals(Environment.GetEnvironmentVariable("GTBOX_EMBED_WAKE"), "0", StringComparison.Ordinal))
            {
                LogRgss("已禁用兜底点击（GTBOX_EMBED_WAKE=0），停止自动操作");
                return;
            }
            // 兜底：仅在长时间等待后仍近黑时，激活宿主并向安全区域 (0.85,0.15) 发送一次点击并复测（失败不重试）。
            if (!GTBox.App.Ocr.OcrService.TryGetWindowRect(session.GameHwnd, out var r) || r.Left <= -30000 || r.Top <= -30000) return;
            var w = r.Right - r.Left; var h = r.Bottom - r.Top;
            if (w <= 0 || h <= 0) return;
            var x = r.Left + (int)(w * 0.85); var y = r.Top + (int)(h * 0.15);
            var fgBefore = GetForegroundWindow();
            var hostHwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            LogRgss($"嵌入首帧等待超时兜底：激活宿主并向安全区域({x},{y})发送一次点击（gameRect={r.Left},{r.Top},{w}x{h}）", warn: true);
            ActivateForWake(hostHwnd);
            await Task.Delay(450);
            await Task.Run(() => ClickScreenPoint(x, y));
            LogRgss($"嵌入首帧等待兜底点击已发送（fgBefore=0x{fgBefore.ToInt64():X} fgAfter=0x{GetForegroundWindow().ToInt64():X} host=0x{hostHwnd.ToInt64():X}）");
            await Task.Delay(1200);
            if (_hostClosed || _session is null || !ReferenceEquals(_session, session)) return;
            var l3 = await TryRgssLumaAsync(session.GameHwnd);
            LogRgss($"嵌入首帧等待兜底点击后 luma={l3:F1}" + (l3 >= 20 ? "（已恢复渲染）" : "（仍偏暗，停止自动操作）"), warn: l3 < 20);
        }
        catch (Exception ex) { LogRgss("嵌入首帧等待失败：" + ex.Message, warn: true); }
    }

    /// <summary>唤醒点击前把宿主窗口带到前台（与外部手动点击测试一致：SetForegroundWindow + BringWindowToTop）。</summary>
    private static void ActivateForWake(IntPtr hostHwnd)
    {
        try
        {
            if (hostHwnd == IntPtr.Zero) return;
            var fg = GetForegroundWindow();
            uint fgPid; var fgThread = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out fgPid) : 0;
            var ourThread = GetWindowThreadProcessId(hostHwnd, out _);
            var attached = fgThread != 0 && fgThread != ourThread && AttachThreadInput(ourThread, fgThread, true);
            SetForegroundWindow(hostHwnd); BringWindowToTop(hostHwnd);
            if (attached) AttachThreadInput(ourThread, fgThread, false);
        }
        catch { }
    }

    private static void ClickScreenPoint(int x, int y)
    {
        try
        {
            if (!GetCursorPos(out var old)) return;
            SetCursorPos(x, y); Thread.Sleep(120);
            mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(80);
            mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(80);
            SetCursorPos(old.X, old.Y);
        }
        catch { }
    }

    private async Task InitRgssInjectionAsync()
    {
        try
        {
            await Task.Delay(4000);
            var session = _session;
            if (session is null || _hostClosed || _game.EngineId != "vxace") return;
            LogRgss($"注入桥开始（{_game.DisplayTitle}，PID {session.Process.Id}）：等待游戏画面稳定后加载探针");
            // 先等嵌入窗口真正亮起（标题/地图），避免在加载暗帧阶段注入探针（历史 rux 偶发黑屏的疑似时机因素）。
            var brightSw = Stopwatch.StartNew(); var lumaBefore = -1.0; var brightStreak = 0; var captureFail = 0;
            while (brightSw.ElapsedMilliseconds < 12000 && brightStreak < 2)
            {
                if (_hostClosed || _session is null || !ReferenceEquals(_session, session) || NativeEmbedSession.HasActuallyExited(session.Process, out _)) return;
                lumaBefore = await TryRgssLumaAsync(session.GameHwnd);
                if (lumaBefore < 0) { captureFail++; if (captureFail >= 4) break; } else if (lumaBefore >= 20) brightStreak++; else brightStreak = 0;
                if (brightStreak < 2) await Task.Delay(500);
            }
            LogRgss($"注入桥：画面稳定检测 luma={lumaBefore:F1} streak={brightStreak} waitMs={brightSw.ElapsedMilliseconds}", warn: brightStreak < 2);
            if (brightStreak < 2 && lumaBefore >= 0)
            {
                // fail-closed：游戏在嵌入后持续近黑（可能为宿主/游戏自身黑屏，尚未证明与探针有关）→ 不向黑屏目标注入探针。
                LogRgss($"注入桥：画面未达到稳定亮帧（luma={lumaBefore:F1}，streak={brightStreak}），跳过探针注入（未加载探针/未执行 Ruby/未写游戏文件；请检查宿主嵌入或游戏自身黑屏）", warn: true);
                return;
            }
            if (brightStreak < 2) LogRgss("注入桥：亮度采集不可用，按等待超时继续注入（已记录 WARN；后续看门狗仍生效）", warn: true);
            if (RgssG1Mode.Enabled)
            {
                LogRgss("注入桥：GTBOX_RGSS_G1=1（G1 灰度：仅“修改”页固定命令+状态读回；实时地图/传送不启用）");
                var g1Result = await RgssG1Client.TryAttachAsync(session.Process, RgssG1Client.BuildStatePath(_game.Id));
                if (g1Result.Client is not null)
                {
                    var g1 = g1Result.Client;
                    var g1Handed = false;
                    try
                    {
                        LogRgss($"注入桥：G1 会话已建立（session {g1.SessionId}，命名管道 g1-named-pipe，G1InitV2=0）");
                        // 与 legacy 相同的注入后 30s 稳定性看门狗：连续 5 次近黑则中止 G1 会话并 Stop→Disable 回滚。
                        var darkStreak = 0; var lumaWatch = -1.0; var waitSw = Stopwatch.StartNew();
                        while (waitSw.ElapsedMilliseconds < 30000)
                        {
                            await Task.Delay(1000);
                            if (_hostClosed || _session is null || !ReferenceEquals(_session, session) || NativeEmbedSession.HasActuallyExited(session.Process, out _))
                            {
                                LogRgss("注入桥：等待期间宿主关闭/游戏退出，放弃 G1 会话");
                                return;
                            }
                            lumaWatch = await TryRgssLumaAsync(session.GameHwnd);
                            if (string.Equals(Environment.GetEnvironmentVariable("GTBOX_RGSS_WATCHDOG_FORCE_DARK"), "1", StringComparison.Ordinal)) lumaWatch = 0.0;
                            if (lumaWatch >= 0 && lumaWatch < 15) darkStreak++; else if (lumaWatch >= 15) darkStreak = 0;
                            if (darkStreak >= 5)
                            {
                                LogRgss($"注入桥：注入后画面连续近黑（luma={lumaWatch:F1}，streak={darkStreak}，连续5秒），中止 G1 会话并回滚（G1Stop→Disable；重启游戏可恢复；未写游戏文件）", warn: true);
                                RgssAudit.Write("watchdog_abort", g1.SessionId, "auto:watchdog", result: "aborted",
                                    probeVersion: RgssInjectionClient.ProbeVersion, pid: session.Process.Id, transport: RgssAudit.G1Transport);
                                return;
                            }
                        }
                        if (_hostClosed || _session is null || !ReferenceEquals(_session, session) || NativeEmbedSession.HasActuallyExited(session.Process, out _)) return;
                        _rgssG1 = g1;
                        g1Handed = true;
                        LogRgss("注入桥已加载（G1 命名管道：悬浮层“修改”页按钮 + 状态读回；实时地图/传送在 G1 灰度下暂不支持；未写脚本）");
                        return;
                    }
                    finally { if (!g1Handed) { try { g1.Dispose(); } catch { } } }
                }
                LogRgss($"注入桥：G1 未建立（{g1Result.Error}）→ {(g1Result.FallbackAllowed ? "按 D14 回退 legacy（新会话密钥）" : "按 D14 不自动回退 legacy（探针 G1 模式已锁定/结果未知）；请重启游戏并取消 GTBOX_RGSS_G1 使用默认 Stage1")}", warn: true);
                if (g1Result.FallbackAllowed)
                {
                    try
                    {
                        RgssAudit.Write("g1_fallback", "-", "auto:attach", result: "fallback_legacy",
                            probeVersion: RgssInjectionClient.ProbeVersion, pid: session.Process.Id, note: g1Result.Error, transport: RgssAudit.Transport);
                    }
                    catch { }
                }
                else return;
            }
            var client = await Task.Run(() => RgssInjectionClient.TryAttachByGameWindow(session.GameHwnd, session.Process));
            if (client is null) { LogRgss("注入桥加载失败（未找到 RGSS301/目标非 WOW64/探针 HMAC 认证会话初始化失败）；仍可使用补丁路径", warn: true); return; }
            LogRgss($"注入桥：探针已附加（gameHwnd=0x{session.GameHwnd.ToInt64():X}，RGSS300/301 双库探针，HMAC-SHA256 会话 {client.SessionId}）");
            // client 从创建起由 finally 统一兜底释放：任何提前 return/异常未转交 _rgssInject 都 Dispose；成功转交后由 Closed 统一 Dispose。
            var handedOver = false;
            try
            {
                if (_hostClosed || NativeEmbedSession.HasActuallyExited(session.Process, out _) || !ReferenceEquals(_session, session)) return;
                // 等待 30s，同时每秒采样一次画面亮度；注入后连续 5 次近黑（<15）则中止后续 Ruby 并回滚客户端（Dispose 软禁用探针/清钥/关句柄；不远程 FreeLibrary，DLL 驻留至游戏退出）。
                var darkStreak = 0; var lumaWatch = -1.0; var waitSw = Stopwatch.StartNew();
                while (waitSw.ElapsedMilliseconds < 30000)
                {
                    await Task.Delay(1000);
                    if (_hostClosed || _session is null || !ReferenceEquals(_session, session) || NativeEmbedSession.HasActuallyExited(session.Process, out _))
                    {
                        LogRgss("注入桥：等待期间宿主关闭/游戏退出，放弃后续 Ruby 执行");
                        return;
                    }
                    lumaWatch = await TryRgssLumaAsync(session.GameHwnd);
                    // 故障注入诊断（Round110）：仅用于真实验证“注入后看门狗”中止/回滚分支；默认不设置，不影响真实亮度判定。
                    if (string.Equals(Environment.GetEnvironmentVariable("GTBOX_RGSS_WATCHDOG_FORCE_DARK"), "1", StringComparison.Ordinal)) lumaWatch = 0.0;
                    if (lumaWatch >= 0 && lumaWatch < 15) darkStreak++; else if (lumaWatch >= 15) darkStreak = 0;
                    if (darkStreak >= 5)
                    {
                        LogRgss($"注入桥：注入后画面连续近黑（luma={lumaWatch:F1}，streak={darkStreak}，连续5秒），中止 Ruby 执行并回滚注入客户端（重启游戏可恢复；未写游戏文件）", warn: true);
                        RgssAudit.Write("watchdog_abort", client.SessionId, "auto:watchdog", result: "aborted", probeVersion: RgssInjectionClient.ProbeVersion, pid: session.Process.Id);
                        return;
                    }
                }
                LogRgss($"注入桥：30s 稳定等待完成 luma={lumaWatch:F1}，开始执行 Ruby");
                // 直接把完整的 RGSS VX Ace 作弊/修改器 Ruby（F8 面板、无敌/穿墙/不遇敌/移速/物品技能开关变量/地图传送 + MapProbe）
                // 经 RGSSEval 注入到游戏内存，不再安装到 Scripts.rvdata2/Game.ini；所有 class/module 显式挂根命名空间，
                // 避免 RGSSEval 在 Scene_Base 调用栈内执行时被嵌套进 Scene_Base 下。
                // 纯注入路径不会走安装脚本/传送逻辑，必须在此先创建 live-map 目录，否则 MapProbe 的 File.open 会因目录缺失被 rescue 静默吞掉。
                try { Directory.CreateDirectory(RgssMapProbe.OutputDir(_game)); } catch { }
                var ruby = RgssCheats.BuildRubyScript(new CheatOptions(), _game);
                var snippet = System.Text.RegularExpressions.Regex.Replace(ruby, @"(?m)^(class|module) ([A-Za-z_][A-Za-z0-9_]*)", "$1 ::$2");
                if (!snippet.StartsWith("# encoding:", StringComparison.Ordinal)) snippet = "# encoding: UTF-8\n" + snippet;
                var r = await Task.Run(() => client.Eval(snippet));
                // Eval 后台可能阻塞数秒；await 期间 Closed 已发生时 _rgssInject 仍为 null，绝不能转交/置 handedOver，直接 return 由 finally Dispose client。
                if (_hostClosed || _session is null || !ReferenceEquals(_session, session)) return;
                if (r == 0)
                {
                    _rgssInjectHookScript = "";
                    _rgssInjectHooked = true;
                    _rgssInject = client;
                    handedOver = true;
                    LogRgss("注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）");
                }
                else LogRgss("注入桥初始化返回 " + r, warn: true);
            }
            finally
            {
                if (!handedOver) { try { client.Dispose(); } catch { } }
            }
        }
        catch (Exception ex)
        {
            LogRgss("注入桥不可用：" + ex.Message, warn: true);
        }
    }

    private void Log(string msg)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {msg}\n";
        LogText.Text += line;
        if (LogText.Text.Length > 20000) LogText.Text = LogText.Text[^20000..];
        if (msg.Contains("失败") || msg.Contains("错误") || msg.Contains("异常") || msg.Contains("超时"))
            _lastError = line.Trim();
    }

    public GameEntry Game => _game;

    private void Notify(string msg, bool error = false)
    {
        if (_overlay is { IsPanelOpen: true }) _overlay.ShowToast(msg, error);
        else if (error) ThemedDialog.Error(this, msg);
        else ThemedDialog.Info(this, msg);
    }

    private void EnsureOverlay()
    {
        if (_deferReveal && !_startupReady) return;
        if (_overlay is not null) return;
        try
        {
            _overlay = new ConstructivistHostOverlayWindow(
                this, HostArea, _game.Id, _game.DisplayTitle, $"原生嵌入 · {_game.EngineName}",
                BuildOverlayActions, OverlaySummary, OverlayDetails, () => LogText.Text,
                OverlayDiagnostics, OverlayCheatText,
                RgssCheats.Supports(_game) ? (Func<RuntimeMapSnapshot?>)(() => _mapSnapshot) : null,
                TeleportRgssMapAsync,
                _game.EngineId == "vxace" && RgssCheats.Supports(_game) ? ExecuteRgssModifierAsync : null,
                _game.EngineId == "vxace" && RgssCheats.Supports(_game) ? ReadRgssModifierStateAsync : null,
                rgssModifier: _game.EngineId == "vxace" && RgssCheats.Supports(_game),
                rgssG1: RgssG1Mode.Enabled && _game.EngineId == "vxace" && RgssCheats.Supports(_game));
            _overlay.Show();
            _overlay.FollowHost();
            var created = _overlay;
            created.Closed += (_, _) =>
            {
                if (!ReferenceEquals(_overlay, created)) return;
                _overlay = null;
                if (_hostClosed || !IsLoaded || !IsVisible) return;
                try { Dispatcher.BeginInvoke(new Action(EnsureOverlay), System.Windows.Threading.DispatcherPriority.Background); } catch { }
            };
        }
        catch (Exception ex) { Log("悬浮面板创建失败：" + ex.Message); }
    }

    private string OverlaySummary()
    {
        if (_session is null) return "正在启动…";
        // P1-A（M-6）：用户主动“脱离窗口”与嵌入失败/超时是两回事，不能都写成“已脱离”。
        if (_session.IsEmbedded) return "运行中 · 已嵌入";
        return _userDetached ? "运行中 · 已脱离（独立窗口）" : "运行中 · 未嵌入（嵌入失败/超时，游戏在独立窗口）";
    }

    private string OverlayDetails()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"引擎：{_game.EngineName}（{_game.EngineId}）");
        sb.AppendLine($"宿主：原生窗口嵌入 · {ModeText.Text}");
        sb.AppendLine($"状态：{OverlaySummary()}");
        sb.AppendLine("最后错误：" + (_lastError.Length > 0 ? _lastError : "无"));
        var rgssPatched = RgssCheats.IsInstalled(_game);
        var rgssInjected = _rgssInject is not null || _rgssG1 is not null;
        var (rgssCheatCap, rgssMapCap) = RgssAdoptHonesty.OverlayCapabilities(
            _game.EngineId == "vxace", RgssCheats.Supports(_game), rgssPatched, rgssInjected, RgssRuntimeInjectionOptIn(),
            _adoptOnly, CheatInstallButton.Visibility == Visibility.Visible, _rgssG1 is not null);
        sb.AppendLine($"能力：运行 ✓ · 翻译 {(_apply is not null ? "写回" : "不适用")} · 作弊 {rgssCheatCap} · 实时地图 {rgssMapCap}");
        foreach (var hint in _boundaryHints)
            sb.AppendLine("边界提示：" + hint);
        if (_rgssG1 is not null)
            sb.AppendLine("RGSS G1 灰度：transport=g1-named-pipe（“修改”页固定命令 + state_read；实时地图/传送暂不支持，D17）");
        sb.AppendLine($"目录：{_game.RootDir}");
        if (!string.IsNullOrWhiteSpace(InfoText.Text)) sb.AppendLine(InfoText.Text);
        return sb.ToString().TrimEnd();
    }

    private string OverlayDiagnostics()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("GTBox 内嵌运行 · 诊断信息");
        sb.AppendLine("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine("版本：" + (System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "?"));
        sb.AppendLine("游戏：" + _game.DisplayTitle + " / " + _game.Id);
        sb.AppendLine(OverlayDetails());
        sb.AppendLine("------ 最近日志 ------");
        sb.AppendLine(LogText.Text);
        return sb.ToString();
    }

    private string OverlayCheatText()
    {
        if (_game.EngineId == "vxace")
        {
            var vxAceText = RgssAdoptHonesty.OverlayCheatTextVxAce(RgssCheats.IsInstalled(_game), _rgssInject is not null || _rgssG1 is not null, RgssRuntimeInjectionOptIn(), _adoptOnly, _rgssG1 is not null);
            if (vxAceText is not null) return vxAceText;
        }
        return string.IsNullOrWhiteSpace(CheatHintText.Text)
            ? "「" + _game.EngineName + "」暂无作弊支持。"
            : CheatHintText.Text + "\n\n更多修改器功能以游戏内 F8 面板为准；RGSS 实时地图会在安装/更新作弊脚本后显示在下方。";
    }

    /// <summary>P1-2：读 RGSS MapProbe 写出的 live-map\&lt;gameId&gt;.json；文件还没出现时给出可操作提示。</summary>
    private void PollRgssMap()
    {
        try
        {
            if (_rgssG1 is not null)
            {
                _mapSnapshot = new RuntimeMapSnapshot { Ok = false, Error = "G1 灰度模式暂不支持实时地图/传送（需切回默认 Stage1 并重启游戏）" };
                return;
            }
            if (_rgssInject is not null && !_rgssInjectHooked && !_rgssInjectBusy)
            {
                _rgssInjectBusy = true;
                var inject = _rgssInject;
                var hookScript = _rgssInjectHookScript;
                _ = Task.Run(() =>
                {
                    try
                    {
                        var marker = Path.Combine(AppPaths.DataDir, "tmp", "rgss_scene_probe.txt");
                        var markerRuby = marker.Replace("\\", "/").Replace("'", "\\'");
                        var probe = $"begin; File.open('{markerRuby}','w'){{|f| f << SceneManager.scene.class.to_s}}; rescue Exception; end";
                        inject.Eval(probe);
                        if (File.Exists(marker) && File.ReadAllText(marker).Trim() == "Scene_Map")
                        {
                            var hr = inject.Eval(hookScript);
                            if (hr == 0) _rgssInjectHooked = true;
                        }
                    }
                    catch { }
                    finally { _rgssInjectBusy = false; }
                });
            }
            var path = RgssMapProbe.OutputPath(_game);
            if (!File.Exists(path))
            {
                if (_mapSnapshot is null || _mapSnapshot.HasMap)
                    _mapSnapshot = new RuntimeMapSnapshot { Ok = false, Error = "等待 RGSS 脚本输出（请安装/更新作弊脚本并进入地图）" };
                return;
            }
            var text = File.ReadAllText(path);
            var snap = MvMzMapProbe.Parse(text);
            if (snap.HasMap) _mapSnapshot = snap;
            else if (_mapSnapshot is null) _mapSnapshot = snap; // 真错误才显示
        }
        catch
        {
            // 脚本写入与读取并发时可能读到半截 JSON；保留上一快照，下个 250ms 重试。
        }
    }

    /// <summary>P1-2：点格传送 -> 写 live-map\&lt;gameId&gt;.cmd；RGSS MapProbe 下一 tick 消费并调 reserve_transfer。</summary>
    private Task<(bool ok, string msg)> TeleportRgssMapAsync(int x, int y)
    {
        if (!RgssCheats.Supports(_game)) return Task.FromResult((false, "当前引擎不支持 RGSS 传送"));
        if (_rgssG1 is not null)
            return Task.FromResult((false, "G1 灰度模式暂不支持地图传送（需切回默认 Stage1 并重启游戏）"));
        if (_mapSnapshot is not { HasMap: true } snap) return Task.FromResult((false, "当前没有地图"));
        if (x < 0 || y < 0 || x >= snap.Width || y >= snap.Height)
            return Task.FromResult((false, "坐标超出地图范围"));
        var inject = _rgssInject;
        if (inject is not null)
        {
            return Task.Run(async () =>
            {
                try
                {
                    var res = inject.Eval($"$game_player.reserve_transfer($game_map.map_id, {x}, {y}, $game_player.direction)");
                    if (res != 0)
                    {
                        LogRgssSafe($"悬浮层地图传送：执行失败（RGSSEval={res}）", warn: true);
                        RgssAudit.Write("action", inject.SessionId, "overlay:map:teleport", "map_teleport", res, "failed",
                            RgssInjectionClient.ProbeVersion, note: $"target=({x},{y})");
                        return (false, "RGSS 注入传送失败：" + res);
                    }
                    // Eval 返回 0 只表示 Ruby 执行成功；reserve_transfer 是否真正迁移玩家取决于游戏场景状态。
                    // 轮询真实状态，仅在玩家坐标到达目标时才报“通过”，避免在对话/事件占用等情况下误报成功。
                    RuntimeModifierState? st = null;
                    for (var i = 0; i < 10; i++)
                    {
                        st = await ReadRgssModifierStateAsync();
                        if (IsTeleportReached(st, x, y))
                        {
                            LogRgssSafe($"悬浮层地图传送：已到达 ({x},{y})（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）");
                            RgssAudit.Write("action", inject.SessionId, "overlay:map:teleport", "map_teleport", 0, "ok",
                                RgssInjectionClient.ProbeVersion, stateDigest: RgssAudit.StateDigest(st), note: $"target=({x},{y})");
                            return (true, "已通过 RGSS 注入传送");
                        }
                        await Task.Delay(250);
                    }
                    var where = st is { Ok: true } ? $"当前 X {st.PlayerX}, Y {st.PlayerY}" : "状态暂不可读";
                    var observed = st is { Ok: true } ? $"({st.PlayerX},{st.PlayerY})" : "unavailable";
                    LogRgssSafe($"悬浮层地图传送：未观察到玩家到达 ({x},{y})（{where}）", warn: true);
                    RgssAudit.Write("action", inject.SessionId, "overlay:map:teleport", "map_teleport", 0, "failed",
                        RgssInjectionClient.ProbeVersion, stateDigest: RgssAudit.StateDigest(st), note: $"target=({x},{y}); observed={observed}");
                    return (false, $"RGSS 注入已执行，但未观察到玩家到达 ({x},{y})（{where}；可能在对话/事件中），请结束对话后再试");
                }
                catch (Exception ex)
                {
                    LogRgssSafe($"悬浮层地图传送：异常：{ex.Message}", warn: true);
                    RgssAudit.Write("action", inject.SessionId, "overlay:map:teleport", "map_teleport", null, "exception",
                        RgssInjectionClient.ProbeVersion, note: $"target=({x},{y}); {ex.Message}");
                    return (false, ex.Message);
                }
            });
        }
        try
        {
            Directory.CreateDirectory(RgssMapProbe.OutputDir(_game));
            File.WriteAllText(RgssMapProbe.CommandPath(_game), $"teleport {x} {y}\n", new System.Text.UTF8Encoding(false));
            return Task.FromResult((true, "已发送到 RGSS 脚本"));
        }
        catch (Exception ex) { return Task.FromResult((false, ex.Message)); }
    }

    /// <summary>传送核对：只有真实状态 Ok 且玩家坐标等于目标坐标才算到达（不能仅凭 Eval 返回 0）。</summary>
    internal static bool IsTeleportReached(RuntimeModifierState? st, int x, int y)
        => x >= 0 && y >= 0 && st is { Ok: true } && st.PlayerX >= 0 && st.PlayerY >= 0
           && st.PlayerX == x && st.PlayerY == y;

    // ── T2 悬浮层 RGSS 修改器（用户需求重定：作弊操作入口必须是 GTBox 悬浮层按钮 → 注入桥 → 真实状态回读） ──
    private string RgssModifierStatePath()
        => Path.Combine(AppPaths.DataDir, "tmp", "rgss-modifier-" + _game.Id + ".json");

    /// <summary>悬浮层修改器按钮：G1 模式经固定命令（命名管道）执行；legacy 模式经 RgssInjectionClient.Eval 执行；未就绪明确失败、不回退装脚本。</summary>
    private async Task<(bool ok, string msg)> ExecuteRgssModifierAsync(string action)
    {
        if (_game.EngineId != "vxace")
            return (false, "当前引擎不支持 RGSS 修改器");
        if (_rgssG1 is { } g1)
        {
            if (!g1.Ready) return (false, g1.Faulted ? "G1 会话已失败，请重开游戏（不自动回退 legacy）" : "G1 会话尚未就绪");
            if (!RgssG1ActionMap.TryMap(action, out var g1Cmd, out var g1Args, out var g1Label))
            {
                var isSpeed1 = string.Equals((action ?? "").Trim(), RgssModifier.ActionSpeedPrefix + "1", StringComparison.Ordinal);
                return (false, isSpeed1 ? "G1 灰度模式不提供“移速 1×”（请用“全部恢复默认”复位移速，或移速 2×/4×）" : "G1 模式不支持的修改器动作：" + action);
            }
            if (_rgssModifierBusy) return (false, "正在处理上一个修改器操作");
            _rgssModifierBusy = true;
            try
            {
                var (ok, code) = await g1.ExecuteCommandAsync(g1Cmd, g1Args);
                if (!ok)
                {
                    LogRgss($"悬浮层修改器：{g1Label} G1 命令失败（{g1Cmd}{(g1Args.Length > 0 ? ":" + g1Args : "")} code={code}）", warn: true);
                    return (false, $"G1 命令失败（{code}）");
                }
                LogRgss($"悬浮层修改器：{g1Label} 已执行（悬浮层按钮→G1 命名管道→{g1Cmd}{(g1Args.Length > 0 ? ":" + g1Args : "")}；未写脚本）");
                var st = await ReadRgssModifierStateAsync();
                if (st is null || !st.Ok) LogRgss($"悬浮层修改器：{g1Label} 已执行但状态回读不可用（{st?.Error ?? "无状态"}）", warn: true);
                return (true, "已执行：" + g1Label);
            }
            catch (Exception ex)
            {
                LogRgss($"悬浮层修改器：{g1Label} G1 异常：{ex.Message}", warn: true);
                return (false, "G1 命令异常：" + ex.Message);
            }
            finally { _rgssModifierBusy = false; }
        }
        var inject = _rgssInject;
        if (inject is null || !inject.Loaded)
            return (false, "RGSS 注入桥未就绪：请以 GTBOX_RGSS_INJECT=1 运行并等待注入完成（不会回退为安装作弊脚本）");
        if (_rgssModifierBusy) return (false, "正在处理上一个修改器操作");
        if (!RgssModifier.TryBuildActionRuby(action, out var ruby, out var label))
            return (false, "不支持的 RGSS 修改器动作：" + action);
        _rgssModifierBusy = true;
        try
        {
            var res = await Task.Run(() => inject.Eval(ruby));
            if (res != 0)
            {
                LogRgss($"悬浮层修改器：{label} 执行失败（RGSSEval={res}）", warn: true);
                RgssAudit.Write("action", inject.SessionId, "overlay:modifier:button", action, res, "failed", RgssInjectionClient.ProbeVersion);
                return (false, $"注入桥执行失败（RGSSEval={res}）");
            }
            LogRgss($"悬浮层修改器：{label} 已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）");
            var st = await ReadRgssModifierStateAsync();
            RgssAudit.Write("action", inject.SessionId, "overlay:modifier:button", action, 0, "ok", RgssInjectionClient.ProbeVersion,
                stateDigest: RgssAudit.StateDigest(st));
            return (true, "已执行：" + label);
        }
        catch (Exception ex)
        {
            LogRgss($"悬浮层修改器：{label} 异常：{ex.Message}", warn: true);
            RgssAudit.Write("action", inject.SessionId, "overlay:modifier:button", action, null, "exception", RgssInjectionClient.ProbeVersion, note: ex.Message);
            return (false, "注入桥执行异常：" + ex.Message);
        }
        finally { _rgssModifierBusy = false; }
    }

    /// <summary>悬浮层状态回读：G1 模式经 state_read 固定命令；legacy 模式经游戏主线程只读 Ruby 写 JSON 后回读；均只反映真实游戏状态。</summary>
    private async Task<RuntimeModifierState?> ReadRgssModifierStateAsync()
    {
        if (_rgssG1 is { } g1)
        {
            if (_rgssModifierReading) return _rgssModifierState;
            _rgssModifierReading = true;
            try
            {
                if (g1.Faulted)
                    return _rgssModifierState = new RuntimeModifierState { IsRgss = true, Ok = false, Error = "G1 会话已失败（需重开游戏；不自动回退 legacy）" };
                try
                {
                    var state = await g1.StateReadAsync();
                    return _rgssModifierState = RgssG1StateDigest.ToRuntimeModifierState(state);
                }
                catch (RgssG1NotStartedException ex)
                {
                    return _rgssModifierState = new RuntimeModifierState { IsRgss = true, Ok = false,
                        Error = $"G1 state_read 未完成（可显式重试，未回退/未双发）：{ex.ResponseCode}" };
                }
                catch (Exception ex)
                {
                    return _rgssModifierState = new RuntimeModifierState { IsRgss = true, Ok = false, Error = "G1 状态读取失败：" + ex.Message };
                }
            }
            finally { _rgssModifierReading = false; }
        }
        var inject = _rgssInject;
        if (_game.EngineId != "vxace" || inject is null || !inject.Loaded)
        {
            var wait = RgssG1Mode.Enabled
                ? "等待 RGSS G1 注入桥就绪（GTBOX_RGSS_G1=1 且 GTBOX_RGSS_INJECT=1；G1 失败时请重启并取消 G1 使用默认 Stage1）"
                : "等待 RGSS 注入桥就绪（GTBOX_RGSS_INJECT=1）";
            return _rgssModifierState = new RuntimeModifierState { IsRgss = true, Ok = false, Error = wait };
        }
        if (_rgssModifierReading) return _rgssModifierState;
        _rgssModifierReading = true;
        try
        {
            var path = RgssModifierStatePath();
            try { Directory.CreateDirectory(Path.GetDirectoryName(path)!); } catch { }
            try { if (File.Exists(path)) File.Delete(path); } catch { }
            var res = await Task.Run(() => inject.Eval(RgssModifier.BuildStateRuby(path)));
            if (res != 0)
                return _rgssModifierState = new RuntimeModifierState { IsRgss = true, Ok = false, Error = $"状态读取失败（RGSSEval={res}）" };
            string? text = null;
            for (var i = 0; i < 20 && text is null; i++)
            {
                try { if (File.Exists(path)) text = File.ReadAllText(path); } catch { }
                if (text is null) await Task.Delay(50);
            }
            if (text is null)
                return _rgssModifierState = new RuntimeModifierState { IsRgss = true, Ok = false, Error = "状态文件未生成" };
            var st = RgssModifier.ParseState(text);
            return _rgssModifierState = st ?? new RuntimeModifierState { IsRgss = true, Ok = false, Error = "状态 JSON 解析失败" };
        }
        catch (Exception ex)
        {
            return _rgssModifierState = new RuntimeModifierState { IsRgss = true, Ok = false, Error = ex.Message };
        }
        finally { _rgssModifierReading = false; }
    }

    // ── 对齐游戏分辨率（一键 1:1） ──
    // NativeHostWindow.xaml 固定边框（DIP）：左右 6 margin + 内 Border 2+2 = 16；上下 标题栏 28 + 下 margin 6 + 内 Border 2+2 = 38。
    internal const double AlignBorderWidthDip = 16;
    internal const double AlignBorderHeightDip = 38;
    private const double DefaultMinWindowWidth = 940;
    private const double DefaultMinWindowHeight = 600;
    internal readonly record struct ResolutionAlignLayout(double HostWidthDip, double HostHeightDip, double WindowWidthDip, double WindowHeightDip);

    /// <summary>纯计算：游戏实际客户区 W×H → 宿主窗口/HostArea 的 DIP 尺寸。DPI 处理与 ResizeSessionToHost 一致（fixDpi & gameDpiUnaware 时客户区物理像素按1:1映射到 HostArea DIP；否则按 dpiScale 折算）。
    /// 若整窗超出当前显示器工作区（DIP），等比缩小 HostArea（保持游戏宽高比），整窗不得超出工作区；非法输入返回 default(0)。</summary>
    internal static ResolutionAlignLayout ComputeResolutionAlignedWindow(int gameW, int gameH, double dpiScale, bool gameDpiUnaware, bool fixDpi, double workWidthDip, double workHeightDip)
    {
        if (gameW < 64 || gameH < 64 || gameW > 7680 || gameH > 4320) return default;
        if (double.IsNaN(dpiScale) || double.IsInfinity(dpiScale) || dpiScale <= 0) return default;
        var usePixels = fixDpi && gameDpiUnaware;
        var hostW = usePixels ? gameW : gameW / dpiScale;
        var hostH = usePixels ? gameH : gameH / dpiScale;
        var clamped = false;
        if (!double.IsNaN(workWidthDip) && !double.IsInfinity(workWidthDip) && !double.IsNaN(workHeightDip) && !double.IsInfinity(workHeightDip) &&
            workWidthDip > 0 && workHeightDip > 0)
        {
            var maxHostW = workWidthDip - AlignBorderWidthDip;
            var maxHostH = workHeightDip - AlignBorderHeightDip;
            if (maxHostW > 0 && maxHostH > 0)
            {
                var scale = Math.Min(1.0, Math.Min(maxHostW / hostW, maxHostH / hostH));
                if (scale < 1.0) { hostW *= scale; hostH *= scale; clamped = true; }
            }
        }
        // clamp 时向下取整确保整窗仍 ≤ 工作区；普通路径四舍五入到整数 DIP。
        var hw = Math.Max(1, clamped ? Math.Floor(hostW) : Math.Round(hostW, MidpointRounding.AwayFromZero));
        var hh = Math.Max(1, clamped ? Math.Floor(hostH) : Math.Round(hostH, MidpointRounding.AwayFromZero));
        return new ResolutionAlignLayout(hw, hh, hw + AlignBorderWidthDip, hh + AlignBorderHeightDip);
    }

    private static bool TryGetMonitorWorkAreaDip(Window window, out double leftDip, out double topDip, out double widthDip, out double heightDip)
    {
        leftDip = topDip = widthDip = heightDip = 0;
        try
        {
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(window);
            var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            if (hwnd != IntPtr.Zero)
            {
                var mon = MonitorFromWindow(hwnd, 2); // MONITOR_DEFAULTTONEAREST
                if (mon != IntPtr.Zero)
                {
                    var mi = new ALIGNMONITORINFO { cbSize = Marshal.SizeOf<ALIGNMONITORINFO>() };
                    if (GetMonitorInfo(mon, ref mi))
                    {
                        var w = mi.rcWork.Right - mi.rcWork.Left;
                        var h = mi.rcWork.Bottom - mi.rcWork.Top;
                        if (w > 0 && h > 0)
                        {
                            leftDip = mi.rcWork.Left / dpi.DpiScaleX;
                            topDip = mi.rcWork.Top / dpi.DpiScaleY;
                            widthDip = w / dpi.DpiScaleX;
                            heightDip = h / dpi.DpiScaleY;
                            return true;
                        }
                    }
                }
            }
            var wa = SystemParameters.WorkArea;
            if (wa.Width > 0 && wa.Height > 0) { leftDip = wa.Left; topDip = wa.Top; widthDip = wa.Width; heightDip = wa.Height; return true; }
        }
        catch { }
        return false;
    }

    [StructLayout(LayoutKind.Sequential)] private struct ALIGNRECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct ALIGNMONITORINFO { public int cbSize; public ALIGNRECT rcMonitor; public ALIGNRECT rcWork; public int dwFlags; }
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref ALIGNMONITORINFO lpmi);

    private static bool SaveResolutionMode(string gameId, string mode)
    {
        try
        {
            var st = GTBox.Core.SettingsStore.Load();
            if (GTBox.Core.SettingsStore.IsWriteBlocked(st)) return false;
            st.SetEmbedResolutionMode(gameId, mode);
            GTBox.Core.SettingsStore.Save(st);
            return true;
        }
        catch { return false; }
    }

    private bool IsResolutionMatchMode()
    {
        try { return GTBox.Core.SettingsStore.Load().IsEmbedResolutionMatch(_game.Id); }
        catch { return false; }
    }

    /// <summary>恢复跟随宿主面板：清除该游戏 match 偏好，恢复默认最小尺寸；若当前窗口小于默认 1280×860 则恢复并按当前显示器工作区居中 clamp，然后按面板重排。</summary>
    private Task RestoreFollowHostPanelAsync()
    {
        if (_hostClosed || _actionBusy) return Task.CompletedTask;
        if (!IsResolutionMatchMode()) { Log("当前已是跟随宿主面板。"); return Task.CompletedTask; }
        _actionBusy = true;
        SetActionButtons(false);
        try
        {
            if (!SaveResolutionMode(_game.Id, "follow"))
            {
                var fail = "切换跟随宿主面板失败：无法保存该游戏的分辨率偏好。";
                Log(fail);
                try { GTBox.Core.Log.Warn(fail); } catch { }
                _overlay?.ShowToast(fail, true);
                return Task.CompletedTask;
            }
            TryGetMonitorWorkAreaDip(this, out var workLeft, out var workTop, out var workWidth, out var workHeight);
            var w = 1280.0;
            var h = 860.0;
            if (workWidth > 0 && workHeight > 0) { w = Math.Min(w, workWidth); h = Math.Min(h, workHeight); }
            MinWidth = DefaultMinWindowWidth;
            MinHeight = DefaultMinWindowHeight;
            var needDefault = Width < 1280 || Height < 860;
            if (needDefault)
            {
                if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
                Width = w;
                Height = h;
                if (workWidth > 0 && workHeight > 0)
                {
                    Left = workLeft + Math.Max(0, (workWidth - w) / 2);
                    Top = workTop + Math.Max(0, (workHeight - h) / 2);
                }
            }
            UpdateLayout();
            ResizeSessionToHost();
            var msg = $"已切回跟随宿主面板：宿主窗口 {ActualWidth:0}×{ActualHeight:0} DIP，游戏等比跟随面板。";
            Log(msg);
            try { GTBox.Core.Log.Info(msg); } catch { }
            _overlay?.ShowToast("已切回跟随宿主面板");
        }
        catch (Exception ex)
        {
            var fail = "切换跟随宿主面板失败：" + ex.Message;
            Log(fail);
            try { GTBox.Core.Log.Warn(fail); } catch { }
            try { _overlay?.ShowToast(fail, true); } catch { }
        }
        finally
        {
            _actionBusy = false;
            if (!_hostClosed) SetActionButtons(true);
        }
        return Task.CompletedTask;
    }

    private async Task AlignHostToGameResolutionAsync(bool auto = false)
    {
        if (_hostClosed || _actionBusy) return;
        // 加载期宿主在屏幕外：任何来源（启动自动/窗口重建 _hwndWatch/未来触发器）的对齐都不得把宿主移回工作区；Reveal 置 _startupReady 后才允许。
        if (_deferReveal && !_startupReady) return;
        var s = _session;
        if (s is not { IsEmbedded: true })
        {
            Log("对齐游戏分辨率：游戏尚未嵌入，无法对齐。");
            try { GTBox.Core.Log.Warn("对齐游戏分辨率失败：游戏尚未嵌入"); } catch { }
            return;
        }
        // Round50：动态切分辨率——游戏自改窗口/客户区时先刷新 Initial 目标，再按新尺寸 1:1 计算宿主；host自身缩放不误判。
        var resolutionTarget = s.RefreshGameResolutionIfSelfResized();
        int gameW = resolutionTarget.width, gameH = resolutionTarget.height;
        if (gameW < 64 || gameH < 64 || gameW > 7680 || gameH > 4320)
        {
            var actual = s.GetGameClientSize();
            gameW = actual.width; gameH = actual.height;
        }
        if (gameW < 64 || gameH < 64 || gameW > 7680 || gameH > 4320)
        {
            var fail = $"对齐游戏分辨率失败：未读取到有效的游戏客户区尺寸（{gameW}×{gameH}），未改动宿主窗口。";
            Log(fail);
            try { GTBox.Core.Log.Warn(fail); } catch { }
            _overlay?.ShowToast("无法对齐游戏分辨率：未读取到有效的游戏尺寸", true);
            return;
        }
        _actionBusy = true;
        SetActionButtons(false);
        try
        {
            // 默认侧栏已永久收起；仍显式收起，确保 HostArea 宽度=整块游戏区域。
            OnCollapseLeft(this, new RoutedEventArgs());
            OnCollapseRight(this, new RoutedEventArgs());
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Loaded);
            if (_hostClosed) return;
            if (_session is null || !ReferenceEquals(_session, s))
            {
                var fail = "对齐游戏分辨率失败：游戏会话已变化，取消本次对齐。";
                Log(fail);
                try { GTBox.Core.Log.Warn(fail); } catch { }
                return;
            }

            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
            var st = GTBox.Core.SettingsStore.Load();
            var fix = st.EmbedFixDpiScaling && s.GameIsDpiUnaware;
            var hadWork = TryGetMonitorWorkAreaDip(this, out var workLeft, out var workTop, out var workWidth, out var workHeight);
            var layout = ComputeResolutionAlignedWindow(gameW, gameH, dpi.DpiScaleX, s.GameIsDpiUnaware, st.EmbedFixDpiScaling, workWidth, workHeight);
            if (layout.WindowWidthDip <= 0 || layout.WindowHeightDip <= 0)
            {
                var fail = $"对齐游戏分辨率失败：分辨率 {gameW}×{gameH} 超出支持范围，未改动宿主窗口。";
                Log(fail);
                try { GTBox.Core.Log.Warn(fail); } catch { }
                _overlay?.ShowToast("无法对齐游戏分辨率：分辨率超出支持范围", true);
                return;
            }
            var rawHostW = fix ? gameW : gameW / dpi.DpiScaleX;
            var rawHostH = fix ? gameH : gameH / dpi.DpiScaleY;
            var clamped = layout.HostWidthDip + 0.5 < rawHostW || layout.HostHeightDip + 0.5 < rawHostH;
            var targetW = layout.WindowWidthDip;
            var targetH = layout.WindowHeightDip;
            var targetLeft = Left;
            var targetTop = Top;
            if (hadWork)
            {
                targetLeft = workLeft + Math.Max(0, (workWidth - targetW) / 2);
                targetTop = workTop + Math.Max(0, (workHeight - targetH) / 2);
            }
            var already = Math.Abs(Width - targetW) <= 1 && Math.Abs(Height - targetH) <= 1 && WindowState == WindowState.Normal;
            if (!already)
            {
                // WOLF 960×540 → 总窗 976×578 小于默认 MinHeight=600：按对齐目标临时调低 MinWidth/MinHeight，
                // 否则 WPF 会强制把窗口撑到 600 高，HostArea/游戏被拉高，无法 1:1。
                MinWidth = Math.Min(DefaultMinWindowWidth, targetW);
                MinHeight = Math.Min(DefaultMinWindowHeight, targetH);
                if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
                Width = targetW;
                Height = targetH;
            }
            // 即使窗口尺寸已在 1px 内对齐，也要按当前显示器工作区重新居中（用户可能把窗口拖到角落/另一显示器）。
            if (hadWork) { Left = targetLeft; Top = targetTop; }
            UpdateLayout();
            ResizeSessionToHost();
            var areaW = (int)Math.Round(HostArea.ActualWidth * dpi.DpiScaleX);
            var areaH = (int)Math.Round(HostArea.ActualHeight * dpi.DpiScaleY);
            // 手动点击成功即记住该游戏为 match；自动对齐仅在已经是 match 时触发，不重复保存。
            if (!auto) SaveResolutionMode(_game.Id, "match");
            // 每次操作恰好一条持久主日志：含“已对齐游戏分辨率”、游戏/宿主/面板尺寸与 1:1 或 受工作区限制。
            try
            {
                var ratioNote = clamped ? "受工作区限制等比缩放" : "1:1";
                GTBox.Core.Log.Info($"已对齐游戏分辨率：游戏 {gameW}×{gameH} → 宿主窗口 {targetW:0}×{targetH:0} DIP，面板 {layout.HostWidthDip:0}×{layout.HostHeightDip:0} DIP（实际 {areaW}×{areaH}px），{ratioNote}" + (already ? "（已在 1px 内对齐）" : ""));
            }
            catch { }
            if (already)
            {
                var same = $"已对齐游戏分辨率（已在 1px 内对齐）：游戏 {gameW}×{gameH} → 宿主窗口 {targetW:0}×{targetH:0} DIP，面板 {layout.HostWidthDip:0}×{layout.HostHeightDip:0} DIP（实际 {areaW}×{areaH}px）";
                Log(same);
                _overlay?.ShowToast("已对齐游戏分辨率（已在 1px 内对齐）：" + gameW + "×" + gameH);
            }
            else if (clamped)
            {
                var msg = $"已对齐游戏分辨率（工作区限制等比缩放）：游戏 {gameW}×{gameH} → 宿主窗口 {targetW:0}×{targetH:0} DIP，面板 {layout.HostWidthDip:0}×{layout.HostHeightDip:0} DIP（实际 {areaW}×{areaH}px）";
                Log(msg);
                _overlay?.ShowToast("已对齐游戏分辨率（受工作区限制等比缩放）：游戏 " + gameW + "×" + gameH);
            }
            else
            {
                var msg = $"已对齐游戏分辨率：游戏 {gameW}×{gameH} → 宿主窗口 {targetW:0}×{targetH:0} DIP，面板 {layout.HostWidthDip:0}×{layout.HostHeightDip:0} DIP（实际 {areaW}×{areaH}px，1:1）";
                Log(msg);
                _overlay?.ShowToast("已对齐游戏分辨率：" + gameW + "×" + gameH);
            }
        }
        catch (Exception ex)
        {
            var fail = "对齐游戏分辨率失败：" + ex.Message;
            Log(fail);
            try { GTBox.Core.Log.Warn(fail); } catch { }
            try { _overlay?.ShowToast("对齐游戏分辨率失败：" + ex.Message, true); } catch { }
        }
        finally
        {
            _actionBusy = false;
            if (!_hostClosed) SetActionButtons(true);
        }
    }

    private IReadOnlyList<HostOverlayAction> BuildOverlayActions()
    {
        var adopted = _session is { AdoptedExisting: true };
        var list = new List<HostOverlayAction>
        {
        new() { Label = "应用译文", Category = "run", Visual = "primary",
            Enabled = _apply is not null && !_actionBusy && !IsSafeRunCopy,
            DisabledReason = IsSafeRunCopy ? "安全运行副本模式：原游戏不改；请更新译文后重新点「注入运行」重建副本"
                : _apply is null ? "当前没有可用的回写入口" : "正在处理上一个操作",
                    Confirm = _session is not null
                        ? "游戏正在运行，文件可能被占用，回写可能只写进一部分。\n\n建议先「结束游戏」再回写。仍要继续吗？"
                        : null,
                    Execute = ApplyFromOverlayAsync },
            new() { Label = "还原最近备份", Category = "run",
                    Enabled = _restore is not null && !_actionBusy,
                    DisabledReason = _restore is null ? "没有备份入口" : "正在处理上一个操作",
                    Execute = () => { OnRestoreClick(this, new RoutedEventArgs()); return Task.CompletedTask; } },
            new() { Label = "重新嵌入", Category = "run", Enabled = _session is not null,
                    DisabledReason = "游戏尚未启动",
                    Execute = () => { OnReEmbedClick(this, new RoutedEventArgs()); return Task.CompletedTask; } },
            new() { Label = "对齐游戏分辨率", Category = "run",
                    Enabled = _session is { IsEmbedded: true } && !_actionBusy,
                    DisabledReason = _session is not { IsEmbedded: true } ? "游戏尚未嵌入，无法对齐游戏分辨率" : "正在处理上一个操作",
                    Execute = () => AlignHostToGameResolutionAsync() },
            new() { Label = "跟随宿主面板", Category = "run",
                    Enabled = !_actionBusy && IsResolutionMatchMode(),
                    DisabledReason = _actionBusy ? "正在处理上一个操作" : "当前已是跟随宿主面板",
                    Execute = RestoreFollowHostPanelAsync },
            new() { Label = "脱离窗口", Category = "run", Enabled = _session is not null,
                    DisabledReason = "游戏尚未启动",
                    Execute = () => { OnDetachClick(this, new RoutedEventArgs()); return Task.CompletedTask; } },
            new() { Label = "强制重排", Category = "run", Enabled = _session is not null,
                    DisabledReason = "游戏尚未启动",
                    Execute = () => { OnForceRelayout(this, new RoutedEventArgs()); return Task.CompletedTask; } },
            new() { Label = "截图", Category = "run", Enabled = _session is not null,
                    DisabledReason = "游戏尚未启动",
                    Execute = () => { OnScreenshot(this, new RoutedEventArgs()); return Task.CompletedTask; } },
            new() { Label = "原生内存工具", Category = "cheat",
                    Execute = () => { OpenNativeMemoryToolbox(); return Task.CompletedTask; } },
            new() { Label = adopted ? "断开附加" : "结束游戏", Category = "run", Visual = "danger", Enabled = _session is not null,
                    DisabledReason = "游戏尚未启动",
                    Confirm = adopted ? "只解除嵌入并关闭宿主，不会结束你已打开的游戏。继续断开附加吗？" : "结束游戏进程？",
                    Execute = () => { if (adopted) Close(); else StopGameCore(); return Task.CompletedTask; } },
            new() { Label = "关闭宿主", Category = "run", Visual = "danger",
                    Confirm = adopted ? "关闭宿主只解除附加并退出嵌入窗口，不会结束你已打开的游戏。确定关闭吗？" : "关闭宿主会结束当前游戏会话并退出嵌入窗口，确定关闭吗？",
                    Execute = () => { Close(); return Task.CompletedTask; } }
        };
        if (CheatInstallButton.Visibility == Visibility.Visible)
        {
            list.Add(new HostOverlayAction
            {
                Label = "安装 / 更新作弊脚本", Category = "cheat",
                Enabled = CheatInstallButton.IsEnabled && !_actionBusy,
                DisabledReason = CheatInstallButton.IsEnabled ? "正在处理上一个操作" : "已安装",
                Execute = () => { OnCheatInstall(this, new RoutedEventArgs()); return Task.CompletedTask; }
            });
            list.Add(new HostOverlayAction
            {
                Label = "卸载作弊脚本", Category = "cheat",
                Enabled = CheatUninstallButton.IsEnabled && !_actionBusy,
                DisabledReason = CheatUninstallButton.IsEnabled ? "正在处理上一个操作" : "未安装",
                Execute = () => { OnCheatUninstall(this, new RoutedEventArgs()); return Task.CompletedTask; }
            });
        }
        return list;
    }

    /// <summary>P2-5 产品化：从原生宿主覆盖层打开主窗口的工具箱「原生内存」页。</summary>
    private void OpenNativeMemoryToolbox()
    {
        try
        {
            var shell = Owner as ConstructivistShellWindow
                        ?? Application.Current?.Windows.OfType<ConstructivistShellWindow>().FirstOrDefault();
            if (shell is null)
            {
                Log("找不到主窗口，无法打开原生内存工具箱");
                return;
            }
            shell.OpenToolboxNativeMemoryTab();
            Log("已从覆盖层打开 GTBox 工具箱 · 原生内存页");
        }
        catch (Exception ex) { Log("打开原生内存工具箱失败：" + ex.Message); }
    }

    protected override void OnClosed(EventArgs e)
    {
        try
        {
            if (_cursorHidden) { System.Windows.Input.Mouse.OverrideCursor = null; _cursorHidden = false; }
        }
        catch { }
        try { _prep?.Dispose(); } catch { }
        _prep = null;
        base.OnClosed(e);
    }

    /// <summary>显式附加去重：同一游戏已有打开的 NativeHostWindow 时激活它而不是再开第二个。</summary>
    internal static bool TryActivateOpenHost(string gameId)
    {
        try
        {
            var existing = _openHosts.FirstOrDefault(w => !w._hostClosed && w._game.Id == gameId);
            if (existing is null) return false;
            if (existing._deferReveal && !existing._startupReady)
            {
                try { existing._loadingWindow?.Activate(); } catch { }
                return true;
            }
            if (existing.WindowState == WindowState.Minimized) existing.WindowState = WindowState.Normal;
            existing.Show();
            existing.Activate();
            existing.Topmost = true;
            existing.Topmost = false;
            existing.Focus();
            return true;
        }
        catch { return false; }
    }

    /// <summary>Round109：普通打开游戏前关闭该游戏由 GTBox 打开的宿主/覆盖层；adopted 外部窗口只解除附加不杀原游戏。</summary>
    internal static void CloseHostsForGame(string gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId)) return;
        foreach (var w in _openHosts.Where(w => !w._hostClosed && string.Equals(w._game.Id, gameId, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            try { w.Close(); } catch { }
        }
    }

    /// <summary>显式附加专用：只接管已运行同 exe 游戏，不跑 Prep/写回/日区/新启动；失败记录后安全关闭，原游戏保持原样。</summary>
    private async Task StartAdoptOnlyAsync()
    {
        try
        {
            Log("显式附加运行中游戏（仅接管窗口，不启动新进程、不写回）…");
            using var attachCts = new CancellationTokenSource();
            _startCts = attachCts;
            NativeEmbedSession session;
            try { session = await NativeEmbedSession.AttachExistingAsync(_game, TimeSpan.FromSeconds(3), attachCts.Token, _attachPid, _attachHwnd); }
            finally { if (ReferenceEquals(_startCts, attachCts)) _startCts = null; }
            if (_hostClosed || !IsLoaded || !IsVisible)
            {
                try { await Task.Run(() => session.Stop(false)); } catch { }
                return;
            }
            _session = session;
            var startedSession = session;
            WatchGameProcess(session);
            int adoptedPid = -1;
            try { adoptedPid = startedSession.Process.Id; } catch { }
            Log($"已附加运行中游戏 PID={adoptedPid} HWND=0x{startedSession.GameHwnd.ToInt64():X}（只接管现有窗口；不写回、不启动新进程、不结束原游戏）");
            try { GTBox.Core.Log.Info($"显式附加宿主已接管：{_game.DisplayTitle}（PID {adoptedPid}，HWND 0x{startedSession.GameHwnd.ToInt64():X}，{_game.EngineId}）；仅接管窗口，不写回、不新启动、不结束原游戏。"); } catch { }
            await TryEmbedAsync();
            if (_hostClosed || _session is null || !ReferenceEquals(_session, startedSession)) return;
            if (startedSession.IsEmbedded) ResizeSessionToHost();
            Log("父窗口=0x" + GetParentOf(startedSession.GameHwnd).ToString("X") + "（宿主子窗口=0x" + _host!.Hwnd.ToString("X") + "）");
            var noRelayout = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_NORELAYOUT"));
            if (GTBox.Core.SettingsStore.Load().EmbedAutoRelayout && !noRelayout)
            {
                try
                {
                    await Task.Delay(1200);
                    if (_hostClosed || _session is null || !ReferenceEquals(_session, startedSession)) return;
                    ResizeSessionToHost();
                    var sent = startedSession.ForceRelayout(2);
                    ResizeSessionToHost();
                    Log($"自动重排完成：发了 {sent.Count} 次尺寸变化。");
                }
                catch (Exception ex) { Log("自动重排失败（可手动点「强制重排」）：" + ex.Message); }
            }
            if (!_hostClosed && _session is not null && ReferenceEquals(_session, startedSession) && startedSession.IsEmbedded && IsResolutionMatchMode())
                await AlignHostToGameResolutionAsync(auto: true);
        }
        catch (OperationCanceledException) { if (!_hostClosed) Log("附加运行中游戏已取消；未启动新进程。"); }
        catch (Exception ex)
        {
            var msg = "附加失败：" + ex.Message + "（未启动新进程；游戏保持原样）";
            Log(msg);
            try { GTBox.Core.Log.Warn(msg); } catch { }
            try { _overlay?.ShowToast(msg, true); } catch { }
            if (!_hostClosed) { try { Close(); } catch { } }
        }
    }

    private void OnLoadingCancelRequested()
    {
        if (_hostClosed || _startupReady || _startupFailureHandled) return;
        _startupCanceled = true;
        _ = CancelStartupAsync();
    }

    /// <summary>假期的加载窗取消：只取消/停止本次自启的 session（AdoptedExisting 只 Detach 不杀）；关闭离屏宿主与加载窗，主窗保持前台。</summary>
    private async Task CancelStartupAsync()
    {
        try { _startCts?.Cancel(); } catch { }
        var s = _session;
        _session = null;
        if (s is not null)
        {
            try { await Task.Run(() => s.Stop(!s.AdoptedExisting)); } catch { }
        }
        try { if (_loadingWindow is not null) _loadingWindow.Topmost = false; } catch { }
        try { _loadingWindow?.CompleteAndClose(); } catch { }
        if (!_hostClosed) { try { Close(); } catch { } }
    }

    private void HandleStartupCancelled()
    {
        if (_startupFailureHandled) return;
        _session = null;
        try { if (_loadingWindow is not null) _loadingWindow.Topmost = false; } catch { }
        try { _loadingWindow?.CompleteAndClose(); } catch { }
        if (!_hostClosed) { try { Close(); } catch { } }
    }

    /// <summary>自启加载期失败：加载窗保留可读错误+关闭按钮，离屏宿主关闭，清理本次自有会话（AdoptedExisting 不杀），不显示空宿主。</summary>
    private async Task HandleStartupFailureAsync(Exception ex)
    {
        if (_startupFailureHandled) return;
        _startupFailureHandled = true;
        var msg = "启动失败：" + (string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message);
        try { Log(msg); } catch { }
        try { GTBox.Core.Log.Warn(msg); } catch { }
        var s = _session;
        _session = null;
        if (s is not null)
        {
            try { await Task.Run(() => s.Stop(!s.AdoptedExisting)); } catch { }
        }
        try { _loadingWindow?.CancelRequested -= OnLoadingCancelRequested; } catch { }
        try { _loadingWindow?.ShowError(msg + "。"); } catch { }
        try { if (_loadingWindow is not null) { _loadingWindow.Topmost = false; _loadingWindow.Show(); _loadingWindow.Activate(); } } catch { }
        if (!_hostClosed) { try { Close(); } catch { } } // 离屏宿主关闭→ReturnToOwnerShell；加载窗保留错误直到用户关闭
    }

    private static int ReadLoadingEnvMs(string name, int fallback, int min, int max)
    {
        if (int.TryParse(Environment.GetEnvironmentVariable(name), out var v) && v > 0)
            return Math.Clamp(v, min, max);
        return fallback;
    }

    /// <summary>就绪判据：进程仍活/窗口有效/Responding/标题不再处于启动中，连续稳定（默认800ms，测试可覆盖）；最长默认12000ms超时按当前状态显示并写日志。</summary>
    private async Task WaitStartupReadyAndRevealAsync(NativeEmbedSession session)
    {
        var stableTarget = ReadLoadingEnvMs("GTBOX_LOADING_STABLE_MS", 800, 50, 10000);
        var maxWait = ReadLoadingEnvMs("GTBOX_LOADING_MAX_WAIT_MS", 12000, 100, 60000);
        _loadingWindow?.Report("等待游戏启动就绪…", StartupLoadingPolicy.ProgressPercent(StartupRevealStage.WaitingReady));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        long stableSince = -1;
        long invalidSince = -1;
        var timedOut = false;
        var lastResponding = false;
        var lastWindowValid = false;
        var lastTitle = "";
        while (true)
        {
            if (_hostClosed || _startupCanceled) throw new OperationCanceledException();
            var alive = true;
            // 绝不单信 .NET HasExited（Round38-40 实证卡创建/冷启动假 True）；只有 HasActuallyExited 确认真实退出才判 Gone，假 True 继续等待。
            try { alive = !NativeEmbedSession.HasActuallyExited(session.Process, out _); } catch { alive = true; }
            var windowValid = false;
            try { windowValid = session.GameHwnd != IntPtr.Zero && IsWindow(session.GameHwnd) && IsWindowVisible(session.GameHwnd); } catch { }
            var responding = false;
            try
            {
                // 嵌入后游戏是 child 窗口，Process.Responding/MainWindowTitle 对无顶层主窗的进程不可靠；直接问实际游戏 HWND。
                var r = SendMessageTimeoutW(session.GameHwnd, 0x0000, IntPtr.Zero, IntPtr.Zero, 0x0003, 200, out _);
                responding = r != IntPtr.Zero;
            }
            catch { }
            var title = "";
            try
            {
                var len = GetWindowTextLengthW(session.GameHwnd);
                if (len > 0)
                {
                    var sb = new System.Text.StringBuilder(Math.Min(1024, len + 2));
                    GetWindowTextW(session.GameHwnd, sb, sb.Capacity);
                    title = sb.ToString();
                }
            }
            catch { }
            lastResponding = responding;
            lastWindowValid = windowValid;
            lastTitle = title;
            if (!alive)
            {
                throw new InvalidOperationException("游戏在启动完成前退出");
            }
            if (!windowValid)
            {
                // 启动期临时窗口/旧句柄被引擎替换：旧句柄失效或隐藏时先按同一 PID 重找并重新嵌入，
                // 不能像运行期那样立即判 Gone —— 就绪轮询120ms，比1.5s的_hwndWatch更早看到失效，
                // 会在它恢复前误报“游戏窗口在启动完成前失效”。（Ren'Py/Godot冷启动实测）
                try
                {
                    if (session.TryRecoverGameWindow(allowHiddenCurrent: true))
                    {
                        ResizeSessionToHost();
                        Log("启动等待：游戏窗口被引擎替换，已按同一 PID 重找并重新嵌入。");
                        GTBox.Core.Log.Info("启动等待：游戏窗口被引擎替换，已按同一 PID 重找并重新嵌入。");
                        stableSince = -1;
                        invalidSince = -1;
                        await Task.Delay(120);
                        continue;
                    }
                }
                catch (Exception ex) { Log("启动等待：重找游戏窗口失败（将重试）：" + ex.Message); }
                if (invalidSince < 0) invalidSince = sw.ElapsedMilliseconds;
                // 给引擎重建主窗口留出时间；进程仍活着时窗口短暂失效/隐藏不是致命错误。
                if (StartupLoadingPolicy.ShouldAbandonMissingStartupWindow(true, sw.ElapsedMilliseconds - invalidSince, maxWait))
                    throw new InvalidOperationException("游戏窗口在启动完成前失效");
                _loadingWindow?.Report("等待游戏重新创建窗口…", StartupLoadingPolicy.ProgressPercent(StartupRevealStage.WaitingReady));
                await Task.Delay(120);
                continue;
            }
            invalidSince = -1;
            var transient = StartupLoadingPolicy.IsTransientStartupTitle(title);
            if (alive && windowValid && responding && !transient)
            {
                if (stableSince < 0) stableSince = sw.ElapsedMilliseconds;
            }
            else stableSince = -1;
            var stableMs = stableSince >= 0 ? sw.ElapsedMilliseconds - stableSince : 0;
            var decision = StartupLoadingPolicy.EvaluateStartupReadiness(alive, windowValid, responding, title,
                stableMs, sw.ElapsedMilliseconds, stableTarget, maxWait);
            if (decision == StartupReadinessDecision.Gone)
                throw new InvalidOperationException(!alive ? "游戏在启动完成前退出" : "游戏窗口在启动完成前失效");
            if (decision == StartupReadinessDecision.Ready) break;
            if (decision == StartupReadinessDecision.TimedOut)
            {
                timedOut = true;
                break;
            }
            var pct = StartupLoadingPolicy.ProgressPercent(StartupRevealStage.WaitingReady)
                + (int)Math.Min(15, sw.ElapsedMilliseconds * 15 / Math.Max(1, maxWait));
            _loadingWindow?.Report(transient ? "等待游戏完成启动（响应中…）…" : "等待游戏画面稳定…", pct);
            await Task.Delay(120);
        }
        if (_hostClosed || _startupCanceled) throw new OperationCanceledException();
        if (timedOut)
        {
            var msg = $"就绪等待超时（{maxWait}ms），按当前窗口状态显示宿主（已嵌入={session.IsEmbedded}，窗口有效={lastWindowValid}，响应={lastResponding}，标题='{lastTitle}'）；不谎称完全就绪。";
            Log(msg);
            try { GTBox.Core.Log.Info("启动加载：" + msg); } catch { }
            _loadingWindow?.Report("就绪等待超时，按当前状态显示…", 98);
        }
        _loadingWindow?.Report("显示宿主…", StartupLoadingPolicy.ProgressPercent(StartupRevealStage.Revealing));
        RevealHostAfterReady();
        try { _loadingWindow?.CompleteAndClose(); } catch { }
        if (timedOut) _ = Dispatcher.BeginInvoke(new Action(() => { try { _overlay?.ShowToast("就绪等待超时：已按当前状态显示宿主", true); } catch { } }), System.Windows.Threading.DispatcherPriority.Background);
    }

    /// <summary>就绪后把离屏宿主移回 owner 居中（并夹在工作区）并显示任务栏/激活；随后才创建悬浮层。</summary>
    private void RevealHostAfterReady()
    {
        if (_hostClosed || _startupReady) return;
        try
        {
            var targetW = Width > 0 ? Width : 1280;
            var targetH = Height > 0 ? Height : 860;
            var owner = Owner as Window;
            var left = Left;
            var top = Top;
            if (TryGetMonitorWorkAreaDip(owner ?? (Window)this, out var wl, out var wt, out var ww, out var wh) && ww > 0 && wh > 0)
            {
                if (owner is not null)
                {
                    left = owner.Left + (owner.ActualWidth - targetW) / 2;
                    top = owner.Top + (owner.ActualHeight - targetH) / 2;
                }
                else
                {
                    left = wl + (ww - targetW) / 2;
                    top = wt + (wh - targetH) / 2;
                }
                left = Math.Max(wl, Math.Min(left, wl + Math.Max(0, ww - targetW)));
                top = Math.Max(wt, Math.Min(top, wt + Math.Max(0, wh - targetH)));
            }
            else if (owner is not null)
            {
                left = owner.Left + (owner.ActualWidth - targetW) / 2;
                top = owner.Top + (owner.ActualHeight - targetH) / 2;
            }
            // 先把加载窗从画面隐藏，再让宿主真正上屏：避免加载窗与宿主同时可见的瞬间（关闭动作在成功后完成；失败会重新显示错误态）。
            try
            {
                var lh = _loadingWindow is null ? IntPtr.Zero : new System.Windows.Interop.WindowInteropHelper(_loadingWindow).Handle;
                if (lh != IntPtr.Zero) ShowWindow(lh, 0); // SW_HIDE：Win32 同步隐藏，立即对窗口枚举不可见
                if (_loadingWindow is not null) _loadingWindow.Topmost = false;
                _loadingWindow?.Hide();
            }
            catch { }
            ShowInTaskbar = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = left;
            Top = top;
            Show();
            Activate();
            UpdateLayout();
            _startupReady = true;
            EnsureOverlay();
            // 已移到owner所在显示器：立即+消息泵Background一次按新显示器DPI重算嵌入尺寸（加载期仍不Resize/Align上屏；非defer不变）。
            try { ResizeSessionToHost(); } catch { }
            try { Dispatcher.BeginInvoke(new Action(() => { if (!_hostClosed && _startupReady) { try { ResizeSessionToHost(); } catch { } } }), System.Windows.Threading.DispatcherPriority.Background); } catch { }
            try { GTBox.Core.Log.Info($"启动加载完成：宿主已显示（{_game.DisplayTitle}，窗口 {ActualWidth:0}×{ActualHeight:0} DIP，位置 {Left:0},{Top:0}）。"); } catch { }
        }
        catch (Exception ex)
        {
            _startupReady = false;
            try
            {
                if (_loadingWindow is not null) { _loadingWindow.Topmost = false; _loadingWindow.Show(); }
                var lh = _loadingWindow is null ? IntPtr.Zero : new System.Windows.Interop.WindowInteropHelper(_loadingWindow).Handle;
                if (lh != IntPtr.Zero) ShowWindow(lh, 5); // SW_SHOW
            }
            catch { }
            Log("显示宿主失败：" + ex.Message);
            try { _loadingWindow?.ShowError("显示宿主失败：" + ex.Message + "。"); } catch { }
            throw new InvalidOperationException("显示宿主失败：" + ex.Message, ex);
        }
    }

    private async Task StartAsync()
    {
        try
        {
            Log("启动游戏并等待主窗口…");
            if (_adoptOnly)
            {
                await StartAdoptOnlyAsync();
                return;
            }
            if (_deferReveal) _loadingWindow?.Report("准备运行时…", StartupLoadingPolicy.ProgressPercent(StartupRevealStage.Preparing));
            if (_deferReveal)
            {
                try { Log($"启动加载窗：Topmost={_loadingWindow?.Topmost}，全局Esc热键注册={_loadingWindow?.IsEscHotKeyRegistered}"); } catch { }
                try { GTBox.Core.Log.Info($"启动加载窗已启用：Topmost={_loadingWindow?.Topmost}，全局Esc热键注册={_loadingWindow?.IsEscHotKeyRegistered}"); } catch { }
            }
            if (RgssCheats.Supports(_game))
            {
                try { if (File.Exists(RgssMapProbe.OutputPath(_game))) File.Delete(RgssMapProbe.OutputPath(_game)); } catch { }
                try { if (File.Exists(RgssMapProbe.CommandPath(_game))) File.Delete(RgssMapProbe.CommandPath(_game)); } catch { }
                _mapSnapshot = null;
            }
            // 按引擎准备翻译：Unity 导出 + 本地后端；Godot 生成覆盖包（不改原文件）
            _prep?.Dispose();
            _prep = null;
            // 读盘、边界预检和运行时准备都可能很慢：先等排队中的项目保存落盘，再放到后台线程；
            // 后台不碰 WPF 控件，只处理项目数据与运行时文件；await 回到 UI 线程并复核窗口有效后才提交结果/启动游戏。
            await GTBox.Core.Storage.ProjectSaveQueue.FlushAsync(_game.Id);
            if (_hostClosed || !IsLoaded || !IsVisible) return;
            var prepared = await Task.Run(() =>
            {
                var project = GTBox.Core.Storage.ProjectStore.Load(_game.Id);
                string[] hints;
                Exception? hintError = null;
                try
                {
                    hints = GTBox.Core.Runtime.EngineBoundaryPreflight.Build(_game, project).ToArray();
                }
                catch (Exception ex)
                {
                    hints = Array.Empty<string>();
                    hintError = ex;
                }

                GTBox.Core.Runtime.RuntimeTranslationPrep.Result? prep = null;
                Exception? prepError = null;
                try
                {
                    prep = GTBox.Core.Runtime.RuntimeTranslationPrep.Prepare(_game, project);
                }
                catch (Exception ex)
                {
                    prepError = ex;
                }
                return (Prep: prep, PrepError: prepError, Hints: hints, HintError: hintError);
            });
            // 后台准备期间窗口可能已关闭：回收刚创建的运行时后端，不再启动游戏或赋字段。
            if (_hostClosed || !IsLoaded || !IsVisible)
            {
                try { prepared.Prep?.Dispose(); } catch { }
                return;
            }

        _boundaryHints = prepared.Hints;
        var launchGame = _game;
        if (prepared.HintError is not null)
            Log("边界提示生成失败（照常启动）：" + prepared.HintError.Message);
            if (prepared.PrepError is not null)
                Log("翻译准备失败（照常启动）：" + prepared.PrepError.Message);
            else if (prepared.Prep is not null)
            {
            _prep = prepared.Prep;
            Log("翻译准备：" + _prep.Summary);
            if (!string.IsNullOrWhiteSpace(_prep.Hint)) Log("  → " + _prep.Hint);
            if (_prep.RunCopyGame is { } runCopyGame)
            {
                launchGame = runCopyGame;
                Log("安全运行副本：" + runCopyGame.ExePath + "（原游戏不改）");
                // 安全副本模式禁止再手动对原游戏全量写回（尤其 Godot 4.5+ 的压缩 .gdc/.scn 可能损坏）。
                ApplyButton.IsEnabled = false;
            }
            if (_prep.Failure != GTBox.Core.Runtime.RuntimeTranslationPrep.GodotFailure.None)
            {
                Log($"  （失败原因：{_prep.Failure}）");
                // 把原因放进边界提示（覆盖层状态页可见）。Godot 覆盖包/安全副本失败时不再自动提议
                // “全量写回”：Godot 3/4.5+ 的压缩 .gdc/.scn/.res 重写可能损坏，宁可先按原文启动并保留原文件。
                var hint = "⚠ 运行时翻译未生效：" + _prep.Summary +
                    (string.IsNullOrWhiteSpace(_prep.Hint) ? "" : " —— " + _prep.Hint);
                _boundaryHints = _boundaryHints.Append(hint).ToArray();
            }
            else if (GTBox.Core.Engines.GodotLanguageAdvisory.ShouldShowHostAdvisory(
                         _prep.Failure == GTBox.Core.Runtime.RuntimeTranslationPrep.GodotFailure.None,
                         _prep.RunCopyGame is not null, _prep.ExtraArgs, _prep.Summary, _prep.Hint))
            {
                // Round86：覆盖包生成成功但英文内置需游戏内切语言——不能只写日志，边界提示/详情/主界面都要直显可操作提示。
                var advisory = GTBox.Core.Engines.GodotLanguageAdvisory.HostAdvisory;
                if (!_boundaryHints.Any(h => h.Contains(GTBox.Core.Engines.GodotLanguageAdvisory.SettingsMarker, StringComparison.Ordinal)
                                             && h.Contains("英文为内置", StringComparison.Ordinal)))
                    _boundaryHints = _boundaryHints.Append(advisory).ToArray();
                if (!InfoText.Text.Contains(advisory, StringComparison.Ordinal))
                    InfoText.Text = InfoText.Text.TrimEnd() + "\n\n" + advisory;
                Log("语言提示：" + advisory);
            }
        }

        // 启动分辨率：默认跟随宿主面板（物理像素），也可在设置里钉死。
        if (_deferReveal) _loadingWindow?.Report("启动游戏并等待主窗口…", StartupLoadingPolicy.ProgressPercent(StartupRevealStage.Launching));
        var settings = GTBox.Core.SettingsStore.Load();
        var panelW = 0;
        var panelH = 0;
        try
        {
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
            panelW = (int)Math.Round(HostArea.ActualWidth * dpi.DpiScaleX);
            panelH = (int)Math.Round(HostArea.ActualHeight * dpi.DpiScaleY);
        }
        catch { }
        // 设计比例：按游戏原生比例启动（面板接近方形时，按面板比例启动会把 16:9 游戏压扁）
        var aspectName = string.IsNullOrWhiteSpace(settings.EmbedDesignAspect) ? "auto" : settings.EmbedDesignAspect;
        var designAspect = aspectName.Equals("panel", StringComparison.OrdinalIgnoreCase)
            ? 0
            : aspectName.Equals("auto", StringComparison.OrdinalIgnoreCase)
            ? GTBox.Core.Runtime.EmbedDisplay.DetectDesignAspect(launchGame.EngineId, launchGame.RootDir, launchGame.ExePath)
                : GTBox.Core.Runtime.EmbedDisplay.AspectByName(aspectName);
        if (designAspect <= 0) designAspect = 16.0 / 9;   // 识别不到就用最常见的 16:9（比面板的 1.07 安全）
        // 自测钩子：启动前就把左右侧栏收起 —— 面板变宽后按原生比例能拿到更大的启动尺寸。
        // 用途：验证"游戏崩溃是不是因为启动尺寸太小/事后被放大"。
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_COLLAPSE_FIRST")))
        {
            try
            {
                OnCollapseLeft(this, new RoutedEventArgs());
                OnCollapseRight(this, new RoutedEventArgs());
                await Task.Delay(350);   // 等布局把面板撑开
                if (_hostClosed || !IsLoaded || !IsVisible) return;
                var dpiPre = System.Windows.Media.VisualTreeHelper.GetDpi(this);
                panelW = (int)Math.Round(HostArea.ActualWidth * dpiPre.DpiScaleX);
                panelH = (int)Math.Round(HostArea.ActualHeight * dpiPre.DpiScaleY);
                Log($"启动前已收起侧栏：面板 {panelW}×{panelH}");
            }
            catch (Exception ex) { Log("收起侧栏失败：" + ex.Message); }
        }

        // 固定宽高优先于「按游戏原生比例跟随面板」：用户取消“跟随宿主面板大小”并填了固定尺寸时，
        // 旧逻辑只有 EmbedDesignAspect=panel 才读取固定宽高，默认 auto 下改了固定尺寸完全不生效。
        var fixedLaunch = string.Equals(settings.EmbedLaunchMode, "fixed", StringComparison.OrdinalIgnoreCase);
        var (launchW, launchH) = fixedLaunch
            ? GTBox.Core.Runtime.EmbedDisplay.PickLaunchSize(panelW, panelH,
                "fixed", settings.EmbedFixedWidth, settings.EmbedFixedHeight)
            : aspectName.Equals("panel", StringComparison.OrdinalIgnoreCase)
                ? GTBox.Core.Runtime.EmbedDisplay.PickLaunchSize(panelW, panelH,
                    settings.EmbedLaunchMode, settings.EmbedFixedWidth, settings.EmbedFixedHeight)
                : GTBox.Core.Runtime.EmbedDisplay.FitAspect(designAspect, panelW, panelH);
        Log($"游戏比例：{designAspect:0.000}（{aspectName}）→ 启动 {launchW}×{launchH}，面板 {panelW}×{panelH}");
        Log($"启动分辨率：{launchW}×{launchH}（" +
            (fixedLaunch ? "固定尺寸" :
             aspectName.Equals("panel", StringComparison.OrdinalIgnoreCase) ? "跟随面板" :
             aspectName.Equals("auto", StringComparison.OrdinalIgnoreCase) ? "游戏原生比例" : aspectName) + "）");

        // 等窗口期间每 10 秒报一次进度：Godot 大包首启动实测能到 80 秒，不打字用户以为卡死了
        var waited = 0;
        var waitingTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        waitingTimer.Tick += (_, _) =>
        {
            waited += 10;
            if (_session is not { IsEmbedded: true }) Log($"仍在等待游戏窗口…（已 {waited} 秒，大引擎首启动可能较慢）");
        };
        waitingTimer.Start();
        NativeEmbedSession session;
        using var startCts = new CancellationTokenSource();
        _startCts = startCts;
        try
        {
            session = await NativeEmbedSession.StartAsync(launchGame, TimeSpan.FromSeconds(120), startCts.Token,
                _prep?.ExtraArgs ?? "", launchW, launchH);
        }
        finally { waitingTimer.Stop(); if (ReferenceEquals(_startCts, startCts)) _startCts = null; }
        if (_hostClosed || !IsLoaded || !IsVisible)
        {
            // P1-A（M-4）：接管的是用户先启动的既存游戏，关闭宿主只断开，不得杀掉它。
            try { await Task.Run(() => session.Stop(!session.AdoptedExisting)); } catch { }
            return;
        }
        if (_startupCanceled || _startupFailureHandled)
        {
            try { await Task.Run(() => session.Stop(!session.AdoptedExisting)); } catch { }
            return;
        }
        _session = session;
        var startedSession = session;
        WatchGameProcess(session);
        Log("游戏主窗口 HWND=0x" + startedSession.GameHwnd.ToString("X"));
            if (_deferReveal) _loadingWindow?.Report("嵌入游戏窗口…", StartupLoadingPolicy.ProgressPercent(StartupRevealStage.Embedding));
            await TryEmbedAsync();
            if (_hostClosed || _session is null || !ReferenceEquals(_session, startedSession)) return;
            if (_deferReveal && !startedSession.IsEmbedded)
            {
                var exitedEarly = false;
                try { exitedEarly = NativeEmbedSession.HasActuallyExited(startedSession.Process, out _); } catch { }
                throw new InvalidOperationException(exitedEarly ? "游戏在启动完成前退出" : "嵌入游戏窗口失败");
            }
            if (_deferReveal && !_startupReady)
            {
                // 嵌入末尾 SetForegroundWindow(GameHwnd)/Unity 门控可能把焦点还给游戏：只恢复一次加载窗键盘焦点；不改/不拦 Unity 门控前台逻辑，靠 Topmost+全局 Esc 仍可取消。
                try { _loadingWindow?.Activate(); _loadingWindow?.Focus(); _loadingWindow?.FocusCancelButton(); } catch { }
            }
            if (startedSession.IsEmbedded)
            {
                ResizeSessionToHost();
            }
            if (_deferReveal) _loadingWindow?.Report("等待游戏启动就绪…", StartupLoadingPolicy.ProgressPercent(StartupRevealStage.WaitingReady));
            try
            {
                var dpiNow = System.Windows.Media.VisualTreeHelper.GetDpi(this);
                Log($"显式诊断：游戏{( startedSession.GameIsDpiUnaware ? "**不是** DPI 感知进程（会按系统缩放虚拟化）" : "是 DPI 感知进程")}，" +
                    $"本期 DPI 缩放 {dpiNow.DpiScaleX * 100:0}%");
            }
            catch { }

            Log("父窗口=0x" + GetParentOf(startedSession.GameHwnd).ToString("X") +
                "（宿主子窗口=0x" + _host!.Hwnd.ToString("X") + "）");

            // 自测钩子：GTBOX_HOSTTEST_NORELAYOUT=1 → 不做自动重排（排查"尺寸抖动导致崩溃"）
        var noRelayout = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_NORELAYOUT"));

        // 自动重排：引擎建交换链有延迟，等一小会儿再抖（设置里可关）。
        if (GTBox.Core.SettingsStore.Load().EmbedAutoRelayout && !noRelayout)
        {
            try
            {
                await Task.Delay(1200);
                if (_hostClosed || _session is null || !ReferenceEquals(_session, startedSession)) return;
                ResizeSessionToHost();
                var sentAuto = startedSession.ForceRelayout(2);
                ResizeSessionToHost();
                Log($"自动重排完成：发了 {sentAuto.Count} 次尺寸变化。");
            }
            catch (Exception ex) { Log("自动重排失败（可手动点「强制重排」）：" + ex.Message); }
        }
        if (_deferReveal)
        {
            await WaitStartupReadyAndRevealAsync(startedSession);
            if (_hostClosed || _session is null || !ReferenceEquals(_session, startedSession)) return;
        }
        // T2 嵌入首帧等待（VX Ace，只读亮度采样，最长 20s）：等游戏自行完成首帧渲染；等待期间不发送输入；超时仍黑才兜底点击一次。
        await WaitEmbeddedFirstFrameAsync(startedSession);
        if (_hostClosed || _session is null || !ReferenceEquals(_session, startedSession)) return;
        // RGSS VX Ace 运行时注入默认关闭（opt-in：仅 GTBOX_RGSS_INJECT=1）；默认保留补丁脚本路径，不自动加载探针 DLL。
        // 注入启动移到首帧等待之后：避免探针/30s 稳定等待在游戏尚未首帧（黑屏期）时被看门狗 fail-closed 跳过。
        if (RgssCheats.Supports(_game) && _game.EngineId == "vxace" && !RgssCheats.IsInstalled(_game) && RgssRuntimeInjectionOptIn())
            _ = InitRgssInjectionAsync();
        // 启动自动对齐：等首次嵌入/Resize 与自动重排结束、宿主可见后，仅对该游戏 mode=match 执行一次；follow 保持默认面板。
        if (!_hostClosed && _session is not null && ReferenceEquals(_session, startedSession) && startedSession.IsEmbedded && IsResolutionMatchMode())
        {
            await AlignHostToGameResolutionAsync(auto: true);
        }

        // 自测钩子：GTBOX_HOSTTEST_RELAYOUT=1 时嵌入后自动点一次「强制重排」，
            // 让自动化测试也能验证这条路（按钮本身要人工点）。
            // 自测钩子：GTBOX_HOSTTEST_COLLAPSE=1 → 收起左右侧栏，然后记录面板/游戏窗口几何，
        // 用来验证"收起侧栏后游戏是否跟随居中"。
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_COLLAPSE")))
        {
            try
            {
                await Task.Delay(800);
                if (_hostClosed || _session is null || !ReferenceEquals(_session, startedSession)) return;
                OnCollapseLeft(this, new RoutedEventArgs());
                OnCollapseRight(this, new RoutedEventArgs());
                await Task.Delay(1200);
                if (_hostClosed || _session is null || !ReferenceEquals(_session, startedSession)) return;
                ResizeSessionToHost();
                await Task.Delay(400);
                if (_hostClosed || _session is null || !ReferenceEquals(_session, startedSession)) return;
                var dpiC = System.Windows.Media.VisualTreeHelper.GetDpi(this);
                var colPanelW = (int)(HostArea.ActualWidth * dpiC.DpiScaleX);
                var colPanelH = (int)(HostArea.ActualHeight * dpiC.DpiScaleY);
                var parentHwnd = GetParentOf(startedSession.GameHwnd);
                var gw = GetWindowRectOfHwnd(startedSession.GameHwnd);
                var origin = HostArea.PointToScreen(new Point(0, 0));
                var left = gw.x - (int)origin.X;
                var top = gw.y - (int)origin.Y;
                var right = colPanelW - left - gw.w;
                var bottom = colPanelH - top - gw.h;
                Log($"收起侧栏后：面板 {colPanelW}×{colPanelH}（DIP {HostArea.ActualWidth:0}×{HostArea.ActualHeight:0}），" +
                    $"游戏 {gw.w}×{gw.h} 宽高比 {startedSession.GameAspect:0.000}");
                Log($"  边距：左 {left} 上 {top} 右 {right} 下 {bottom}（居中时应左右相等、上下相等）");
            }
            catch (Exception ex) { Log("自测收起侧栏失败：" + ex.Message); }
        }

        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_RELAYOUT")))
            {
                try
                {
                    await Task.Delay(700);
                    if (_hostClosed || _session is null || !ReferenceEquals(_session, startedSession)) return;
                    OnForceRelayout(this, new RoutedEventArgs());
                }
                catch (Exception ex) { Log("自测重排失败：" + ex.Message); }
            }

            if (_autoTest)
            {
                // 回归钩子：允许真实宿主长流程测试延长自动退出等待（默认保持原 9 秒，避免影响既有自测）。
                var waitMs = 9000;
                if (int.TryParse(Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_WAIT_MS"), out var parsedWait) &&
                    parsedWait is >= 1000 and <= 120000)
                    waitMs = parsedWait;
                await Task.Delay(waitMs);
                if (_hostClosed || _session is null || !ReferenceEquals(_session, startedSession)) return;
                if (!string.IsNullOrWhiteSpace(_autoShot) && File.Exists(_autoShot + ".pending") == false)
                {
                    try { ScreenCapture.SaveWindow(new WindowInteropHelper(this).Handle, _autoShot); }
                    catch (Exception ex) { Log("自测截图失败：" + ex.Message); }
                }
                var log = "OK\n嵌入=" + startedSession.IsEmbedded + "\ngameHwnd=0x" + startedSession.GameHwnd.ToString("X") +
                          "\nhostHwnd=0x" + _host.Hwnd.ToString("X") + "\n" + LogText.Text;
                if (!string.IsNullOrWhiteSpace(_autoShot))
                {
                    try { File.WriteAllText(_autoShot + ".log", log); } catch { }
                }
                Close();
                Application.Current?.Shutdown();
            }
        }
        catch (Exception ex)
        {
            if (_deferReveal)
            {
                if (_startupFailureHandled) return;
                if (_startupCanceled || ex is OperationCanceledException) { HandleStartupCancelled(); return; }
                await HandleStartupFailureAsync(ex);
                return;
            }
            Log("启动失败：" + ex.Message);
            if (_autoTest)
            {
                try { if (!string.IsNullOrWhiteSpace(_autoShot)) File.WriteAllText(_autoShot + ".log", "FAIL " + ex); } catch { }
                Close();
                Application.Current?.Shutdown();
            }
        }
    }

    /// <summary>SetParent 可能卡在目标窗口的窗口管理器调用上，所以放到后台线程并加超时。</summary>
    private async Task<bool> TryEmbedAsync()
    {
        var session = _session;
        var host = _host;
        if (session is null || host is null) return false;
        _embedFailed = false;
        var hostHwnd = host.Hwnd;
        var task = Task.Run(() => session.Embed(hostHwnd));
        var done = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(8)));
        if (_hostClosed || _session is null || !ReferenceEquals(_session, session) || _host is null || !ReferenceEquals(_host, host)) return false;
        if (done != task)
        {
            _embedFailed = true;
            Log("嵌入超时（游戏窗口可能还没响应），先按外部窗口运行；可稍后再点「重新嵌入」");
            ModeText.Text = "未嵌入（超时）";
            return false;
        }
        bool ok; string msg;
        try { (ok, msg) = await task; }
        catch (Exception ex)
        {
            if (_hostClosed || _session is null || !ReferenceEquals(_session, session) || _host is null || !ReferenceEquals(_host, host)) return false;
            _embedFailed = true;
            Log("嵌入失败：" + ex.Message);
            ModeText.Text = "未能嵌入：" + ex.Message;
            return false;
        }
        if (_hostClosed || _session is null || !ReferenceEquals(_session, session) || _host is null || !ReferenceEquals(_host, host)) return false;
        Log(msg);
        _embedFailed = !ok;
        if (ok) _userDetached = false;
        ModeText.Text = ok
            ? "已嵌入（父窗口 0x" + hostHwnd.ToInt64().ToString("X") + "）"
            : "未能嵌入：" + msg;
        if (ok) ResizeSessionToHost();
        return ok;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLengthW(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(IntPtr hWnd, System.Text.StringBuilder lpString, int nMaxCount);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessageTimeoutW(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);
    private static IntPtr GetParentOf(IntPtr h) => GetParent(h);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT32 { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT32 rect);

    /// <summary>取窗口屏幕矩形（自测日志用）。</summary>
    private static (int x, int y, int w, int h) GetWindowRectOfHwnd(IntPtr hwnd)
    {
        try
        {
            if (GetWindowRect(hwnd, out var r))
                return (r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        }
        catch { }
        return (0, 0, 0, 0);
    }

    /// <summary>按 DPI 换算：WPF 的 ActualWidth 是 DIP，子窗口 MoveWindow 要物理像素。</summary>
    private void ResizeSessionToHost()
    {
        // 缩放方式跟随设置：fit=等比+黑边，stretch=铺满
        if (_session is not { IsEmbedded: true }) return;
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        var st = GTBox.Core.SettingsStore.Load();
        var stretch = !string.Equals(st.EmbedAspect, "fit", StringComparison.OrdinalIgnoreCase);
        var panelW = (int)Math.Round(HostArea.ActualWidth * dpi.DpiScaleX);
        var panelH = (int)Math.Round(HostArea.ActualHeight * dpi.DpiScaleY);
        // DPI 修正：游戏不是 DPI 感知进程时，按逻辑像素设窗口（否则内容比面板大、点击偏）
        if (st.EmbedFixDpiScaling && _session.GameIsDpiUnaware)
        {
            var fixedSize = GTBox.Core.Runtime.EmbedDisplay.DpiAwareSize(panelW, panelH, dpi.DpiScaleX, true);
            panelW = fixedSize.width;
            panelH = fixedSize.height;
        }
        // 校准优先用"这个游戏"的；没存过就用全局默认
        var calib = st.GetEmbedCalibration(_game.Id);
        _session.Resize(panelW, panelH, stretch, calib.OffsetX, calib.OffsetY, calib.ScalePercent);
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e) => ResizeSessionToHost();

    /// <summary>面板尺寸变化（含收起/展开侧栏）：等布局算完再摆放游戏窗口。</summary>
    private void OnHostAreaSizeChanged(object sender, SizeChangedEventArgs e)
    {
        // 布局还在跑，ActualWidth 可能还是旧值：排到布局之后再做
        Dispatcher.BeginInvoke(new Action(() => ResizeSessionToHost()),
            System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>鼠标是否在游戏面板上（用来决定要不要藏光标）。</summary>
    private bool _cursorHidden;

    /// <summary>
    /// 进入游戏面板：藏掉 GTBox 自己的箭头。
    /// 嵌入的游戏窗口是子窗口，鼠标指针由**游戏**画（很多游戏自己画光标），
    /// 不藏就会出现"系统箭头 + 游戏光标"两个，看着像位置偏了。
    /// </summary>
    private void OnHostAreaMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_session is not { IsEmbedded: true }) return;
        try
        {
            // 默认藏系统箭头（避免和游戏自绘光标重影）；设置里关掉就保持系统箭头。
            if (GTBox.Core.SettingsStore.Load().EmbedHideSystemCursor)
            {
                System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.None;
                _cursorHidden = true;
            }
            // 把键盘焦点交回游戏窗口，否则按键还在 GTBox 上（游戏收不到）
            _session.FocusGame();
        }
        catch { }
    }

    /// <summary>离开游戏面板：恢复 GTBox 的箭头。</summary>
    private void OnHostAreaMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        try
        {
            if (_cursorHidden)
            {
                System.Windows.Input.Mouse.OverrideCursor = null;
                _cursorHidden = false;
            }
        }
        catch { }
    }

    /// <summary>点面板时把焦点交给游戏（有些引擎失焦后会暂停/不响应输入）。</summary>
    private void OnHostAreaMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_session is not { IsEmbedded: true }) return;
        try { _session.FocusGame(); } catch { }
    }

    /// <summary>
    /// P1-A（M-7）：覆盖层关闭后把键盘焦点还给嵌入的游戏。嵌入后游戏窗口盖满 HwndHost，
    /// WPF 层的 MouseEnter/MouseDown 收不到，所以由覆盖层通过锚点 ActivateHost 显式调用。
    /// </summary>
    public void FocusGameFromOverlay()
    {
        try
        {
            if (!IsActive) Activate();
            if (_session is { IsEmbedded: true })
            {
                _session.FocusGame();
                Log("覆盖层已收起，焦点归还游戏。");
            }
        }
        catch { }
    }

    /// <summary>强制重排：游戏自己存了分辨率偏好、嵌入后画面尺寸/清晰度不对时用。</summary>
    private async void OnForceRelayout(object sender, RoutedEventArgs e)
    {
        if (_session is not { IsEmbedded: true })
        {
            Log("还没嵌入，无法重排。");
            return;
        }
        try
        {
            // 先按面板重新摆一次，再抖几下去逼引擎重建。
            // 用 await 而不是 Thread.Sleep：原来点一下要卡界面约半秒。
            ResizeSessionToHost();
            await Task.Delay(120);
            var target = _session.TargetSize;
            var sent = 0;
            foreach (var (w, h) in GTBox.Core.Runtime.NativeEmbedSession.RelayoutPlan(target.width, target.height, 3))
            {
                _session.ApplyRelayoutStep(w, h);
                sent++;
                await Task.Delay(70);
            }
            ResizeSessionToHost();
            Log($"强制重排完成：发了 {sent} 次尺寸变化，最后按面板 {target.width}×{target.height} 摆正。");
            Notify("强制重排完成");
        }
        catch (Exception ex) { Log("强制重排失败：" + ex.Message); }
    }

    private async void OnApplyClick(object sender, RoutedEventArgs e) => await ApplyCoreAsync(false);

    private Task ApplyFromOverlayAsync() => ApplyCoreAsync(true);

private async Task ApplyCoreAsync(bool confirmedByOverlay)
{
    if (_actionBusy) return;
    if (_apply is null) { Log("当前没有可用的回写入口"); return; }
    if (IsSafeRunCopy)
    {
        const string msg = "当前使用 Godot 安全运行副本：不会改写原游戏文件；请更新译文后重新点「注入运行」重建副本。";
        Log(msg);
        Notify(msg, true);
        return;
    }
        if (!confirmedByOverlay && _session is not null && !ThemedDialog.Confirm(this,
                "游戏正在运行，文件可能被占用，回写可能只写进一部分。\n\n建议先「结束游戏」再回写。仍要继续吗？", "应用译文"))
            return;

        _actionBusy = true;
        SetActionButtons(false);
        try
        {
            Log("开始应用译文（写前自动备份）…");
            var (ok, msg) = await _apply();
            if (_hostClosed) return;
            Log(msg);
            Notify(ok ? "已应用译文" : ("应用失败：" + msg), !ok);
        }
        catch (Exception ex)
        {
            if (!_hostClosed) { Log("应用失败：" + ex.Message); Notify("应用失败：" + ex.Message, true); }
        }
        finally { _actionBusy = false; if (!_hostClosed) SetActionButtons(true); }
    }

    private async void OnRestoreClick(object sender, RoutedEventArgs e)
    {
        if (_actionBusy) return;
        if (_restore is null) { Log("没有备份入口"); return; }

        _actionBusy = true;
        SetActionButtons(false);
        try
        {
            var (ok, msg) = await _restore();
            if (_hostClosed) return;
            Log(msg);
            Notify(ok ? "已还原最近备份" : ("还原没有完全成功：" + msg), !ok);
        }
        catch (Exception ex)
        {
            if (!_hostClosed) { Log("还原失败：" + ex.Message); Notify("还原失败：" + ex.Message, true); }
        }
        finally { _actionBusy = false; if (!_hostClosed) SetActionButtons(true); }
    }

private void SetActionButtons(bool enabled)
{
    ApplyButton.IsEnabled = enabled && !IsSafeRunCopy;
    RestoreButton.IsEnabled = enabled;
}

    private async void OnReEmbedClick(object sender, RoutedEventArgs e)
    {
        if (_session is null) return;
        ResizeSessionToHost();
        await TryEmbedAsync();
    }

    private void OnDetachClick(object sender, RoutedEventArgs e)
    {
        _session?.Detach();
        _session?.ReleaseOwnedForDetach();
        _userDetached = true;
        ModeText.Text = "已脱离（游戏变成独立窗口）";
        Log("已解除父子关系，游戏在独立窗口继续运行");
        Notify("已脱离窗口：游戏在独立窗口继续运行");
    }

    private void OnScreenshot(object sender, RoutedEventArgs e)
    {
        try
        {
            var dir = Path.Combine(AppPaths.DataDir, "screenshots");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, $"{_game.Id}-native-{DateTime.Now:yyyyMMdd-HHmmss}.png");
            var host = _host?.Hwnd ?? IntPtr.Zero;
            if (host == IntPtr.Zero || _session is not { IsEmbedded: true })
                ScreenCapture.SaveWindow(new WindowInteropHelper(this).Handle, file);
            else
                ScreenCapture.SaveWindow(new WindowInteropHelper(this).Handle, file);
            Log("截图已保存：" + file);
            Notify("已保存截图：" + file);
        }
        catch (Exception ex) { Log("截图失败：" + ex.Message); }
    }

    private void OnStopGame(object sender, RoutedEventArgs e)
    {
        if (_session is null) return;
        if (_session.AdoptedExisting)
        {
            if (!ThemedDialog.Confirm(this, "只解除嵌入并关闭宿主，不会结束你已打开的游戏。继续断开附加吗？", "断开附加")) return;
        }
        else if (!ThemedDialog.Confirm(this, "结束游戏进程？", "确认")) return;
        StopGameCore();
    }

    private void StopGameCore()
    {
        if (_session is null) return;
        if (_session.AdoptedExisting)
        {
            // 附加的既有游戏绝不结束：只解绑并恢复其独立顶层窗口，再关闭宿主。
            try { _session.Stop(false); } catch { }
            _session = null;
            Log("已断开附加：原游戏保持运行并恢复独立窗口");
            Close();
            return;
        }
        _session.Stop(true);
        _session = null;
        Log("已结束游戏");
        Close();
    }

    private void OnCollapseLeft(object sender, RoutedEventArgs e)
    {
        // P0 起旧左右栏永久收起（新界面由 ConstructivistHostOverlayWindow 接管）；保留方法供旧自测钩子调用。
        LeftColumn.Width = new GridLength(0);
        LeftPanel.Visibility = Visibility.Collapsed;
        Dispatcher.BeginInvoke(new Action(() => ResizeSessionToHost()),
            System.Windows.Threading.DispatcherPriority.Loaded);
        CollapseLeftButton.Content = "收起左侧";
    }

    private void OnCollapseRight(object sender, RoutedEventArgs e)
    {
        RightColumn.Width = new GridLength(0);
        RightPanel.Visibility = Visibility.Collapsed;
        Dispatcher.BeginInvoke(new Action(() => ResizeSessionToHost()),
            System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    // ───────────── 作弊栏（原生嵌进宿主时也能改游戏） ─────────────
    // 原生引擎没有 JS 注入点，能做的是「引擎自带 API + 脚本」这条路：
    // RGSS（XP/VX/Ace）生成 Data\Scripts.gtbox.* 让 Game.ini 指向它，面板 F8 呼出。
    // MV/MZ 不在这里——它们走 WebView2 注入通道，作弊面板直接在游戏画面里。
    private void SetupCheatPanel()
    {
        try
        {
            if (RgssCheats.Supports(_game))
            {
                var installed = RgssCheats.IsInstalled(_game);
                CheatHintText.Text = RgssAdoptHonesty.CheatHint(_game.EngineId == "vxace", installed, _adoptOnly);
                Show(installed, visible: true);
                return;
            }
            if (RenpyCheats.Supports(_game))
            {
                var installed = RenpyCheats.IsInstalled(_game);
                CheatHintText.Text = installed
                    ? "已安装 Ren'Py 作弊脚本 game\\gtbox_cheats.rpy：\n· F8 呼出面板（快进 / 变量一览）\n· Shift+O 开控制台，写 store.变量名 = 值 直接改\n· 改的是脚本文件，装/卸后要重启游戏"
                    : "Ren'Py 可装作弊脚本（只新增 game\\gtbox_cheats.rpy，不动游戏原有脚本）：\n· F8 面板 + 内置控制台（Shift+O）改 store 变量";
                Show(installed, visible: true);
                return;
            }
            CheatHintText.Text = $"「{_game.EngineName}」暂无作弊支持。\n" +
                                 "原生引擎需要引擎内注入/API：现在支持 RGSS（脚本方式）、Ren'Py（脚本方式），" +
                                 "以及 RPG Maker MV/MZ（注入运行通道里的游戏内面板）。";
            Show(false, visible: false);

            void Show(bool installed, bool visible)
            {
                CheatInstallButton.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                CheatUninstallButton.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                CheatInstallButton.IsEnabled = !installed;
                CheatUninstallButton.IsEnabled = installed;
            }
        }
        catch (Exception ex) { CheatHintText.Text = "作弊栏初始化失败：" + ex.Message; }
    }

    private async void OnCheatInstall(object sender, RoutedEventArgs e)
    {
        if (_actionBusy) return;
        _actionBusy = true;
        try
        {
            (bool ok, string msg) r;
            if (RgssCheats.Supports(_game))
            {
                var opts = new CheatOptions { InGamePanel = true, Hotkey = "F8" };
                r = await Task.Run(() => RgssCheats.Install(_game, opts));
            }
            else if (RenpyCheats.Supports(_game))
            {
                r = await Task.Run(() => RenpyCheats.Install(_game));
            }
            else { Log("这个引擎暂不支持作弊"); return; }

            Log((r.ok ? "作弊脚本已安装：" : "作弊脚本安装失败：") + r.msg);
            SetupCheatPanel();
            if (r.ok) await RestartGameAsync("作弊已装好，正在重启游戏让它生效…");
        }
        catch (Exception ex) { Log("安装作弊出错：" + ex.Message); }
        finally { _actionBusy = false; }
    }

    private async void OnCheatUninstall(object sender, RoutedEventArgs e)
    {
        if (_actionBusy) return;
        _actionBusy = true;
        try
        {
            (bool ok, string msg) r;
            if (RgssCheats.Supports(_game)) r = await Task.Run(() => RgssCheats.Uninstall(_game));
            else if (RenpyCheats.Supports(_game)) r = await Task.Run(() => RenpyCheats.Uninstall(_game));
            else { Log("这个引擎暂不支持作弊"); return; }

            Log((r.ok ? "作弊脚本已卸载：" : "卸载失败：") + r.msg);
            SetupCheatPanel();
            if (r.ok) await RestartGameAsync("作弊已移除，正在重启游戏…");
        }
        catch (Exception ex) { Log("卸载作弊出错：" + ex.Message); }
        finally { _actionBusy = false; }
    }

    /// <summary>装/卸作弊脚本后要重启游戏才生效：结束当前进程，再重新启动并嵌入。</summary>
    private async Task RestartGameAsync(string why)
    {
        Log(why);
        var s = _session;
        _session = null;
        if (s is not null)
        {
            try { await Task.Run(() => s.Stop(true)); } catch { }
        }
        await StartAsync();
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        var watched = _watchedProcess;
        _watchedProcess = null;
        if (watched is not null) { try { watched.Exited -= OnGameProcessExited; } catch { } }
        var s = _session;
        _session = null;
        if (s is null)
        {
            // 启动中（NativeEmbedSession.StartAsync 还没返回、_session 尚未赋值）：取消它；它内部会清理本次新建的游戏进程。
            try { _startCts?.Cancel(); } catch { }
            return;
        }
        // 关掉宿主窗口就该把游戏一起关掉；但用户先点过「脱离窗口」的话，那是他有意让游戏独立继续跑，
        // 这时只做清理、不杀进程。
        // P1-A（M-4）：“直接接管”的是用户在 GTBox 启动前就已在运行的游戏（可能已游玩很久），
        // 关闭宿主只解除嵌入/断开，绝不代为结束进程（避免未保存进度被强杀）。
        // 已嵌入、或仍在启动/加载（未嵌入但用户没点「脱离窗口」、嵌入也没失败）时，关闭宿主都结束本次启动的游戏；
        // 否则窗口在游戏真正嵌入前关闭会走 Stop(false)，只 Detach/Dispose，把本次启动的进程遗留成孤儿。
        var killGame = ShouldEndGameOnHostClose(s.IsEmbedded, s.AdoptedExisting, _userDetached, _embedFailed);
        if (s.AdoptedExisting) Log("该游戏是 GTBox 启动前已在运行的既存进程：关闭宿主只解除嵌入，不结束游戏。");
        if (!s.IsEmbedded && killGame) Log("宿主在游戏加载/嵌入完成前关闭：将结束本次启动的游戏进程。");
        // 同步等清理做完再让窗口销毁：async void 的话窗口会先没，清理在后台跑，
        // 停不掉游戏进程时用户已经看不到任何提示
        try { Task.Run(() => s.Stop(killGame)).Wait(TimeSpan.FromSeconds(8)); } catch { }
    }

    /// <summary>
    /// 宿主关闭时是否结束本次启动的游戏：已嵌入，或仍在启动/加载（未嵌入且用户没点「脱离窗口」、嵌入未失败）都结束；
    /// 接管的既存进程、用户手动脱离、嵌入失败后退回外部窗口保持原行为不杀。
    /// </summary>
    internal static bool ShouldEndGameOnHostClose(bool embedded, bool adoptedExisting, bool userDetached, bool embedFailed)
        => !adoptedExisting && !userDetached && (embedded || !embedFailed);

    /// <summary>监听游戏进程退出：用户直接关闭游戏窗口时，宿主不能停在空白/过期状态，必须自动关闭并返回主界面。</summary>
    private void WatchGameProcess(NativeEmbedSession session)
    {
        try
        {
            var proc = session.Process;
            _watchedProcess = proc;
            proc.EnableRaisingEvents = true;
            proc.Exited += OnGameProcessExited;
            // 订阅前可能已经退出：补一次投递，避免错过事件后宿主一直停在过期状态。
            if (NativeEmbedSession.HasActuallyExited(proc, out _)) Dispatcher.BeginInvoke(new Action(() => OnGameProcessExited(proc, EventArgs.Empty)));
        }
        catch (Exception ex) { Log("监听游戏进程退出失败：" + ex.Message); }
    }

    private void OnGameProcessExited(object? sender, EventArgs e)
    {
        try
        {
            if (_hostClosed) return;
            Dispatcher.BeginInvoke(new Action(() => HandleGameExited(sender as Process)));
        }
        catch { }
    }

    private void HandleGameExited(Process? sender)
    {
        if (_hostClosed || _gameExitHandled) return;
        var s = _session;
        if (s is null || (sender is not null && !ReferenceEquals(s.Process, sender))) return;
        // 绝不单信 .NET Process.HasExited / Exited 事件（R30/R31 实证过创建卡住时假 True）：必须经 HasActuallyExited 确认真实退出才 handled/Close。
        if (!ConfirmHostGameExit(s.Process, out _)) return;
        var exitKnown = false;
        var exitCode = -1;
        try { exitCode = s.Process.ExitCode; exitKnown = true; } catch { }
        var startupExit = _deferReveal && !_startupReady;
        try
        {
            GTBox.Core.Runtime.EmbedMetrics.TryRecordGameExit(s.Game.Id, s.Game.EngineId,
                exitKnown ? exitCode : -1, startupExit ? "startup" : "runtime");
        }
        catch { }
        if (startupExit)
        {
            _gameExitHandled = true;
            _ = HandleStartupFailureAsync(new InvalidOperationException("游戏在启动完成前退出"));
            return;
        }
        _gameExitHandled = true;
        var exitText = exitKnown ? exitCode.ToString() : "?";
        Log("游戏进程已退出（exit=" + exitText + "），自动关闭宿主并返回 GTBox 主界面。");
        try { GTBox.Core.Log.Info("宿主自动关闭：游戏进程已退出（exit=" + exitText + "），自动关闭宿主并返回 GTBox 主界面。"); } catch { }
        try { FitTimer.Stop(); _hwndWatch?.Stop(); _rgssMapTimer?.Stop(); } catch { }
        try { Close(); }
        catch (Exception ex) { Log("关闭宿主失败：" + ex.Message); ReturnToOwnerShell(); }
    }

    /// <summary>宿主自动关闭前的退出确认门：仅当 NativeEmbedSession.HasActuallyExited 确认进程真实退出才放行；null/假 HasExited/异常一律拒绝。</summary>
    internal static bool ConfirmHostGameExit(Process? process, out string detail)
    {
        if (process is null) { detail = "进程对象为空"; return false; }
        try { return NativeEmbedSession.HasActuallyExited(process, out detail); }
        catch (Exception ex) { detail = "HasActuallyExited 异常：" + ex.Message; return false; }
    }

    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT32 lpPoint);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int X, int Y);
    [DllImport("user32.dll")] private static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, UIntPtr dwExtraInfo);
    [StructLayout(LayoutKind.Sequential)] private struct POINT32 { public int X; public int Y; }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    private const int SW_RESTORE = 9;
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private static readonly IntPtr HWND_NOTOPMOST = new(-2);
    private const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_SHOWWINDOW = 0x0040;
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    /// <summary>宿主关闭后把主界面还原（含从最小化恢复）并置前；立即一次 + 空闲/300ms 各补一次，避免被前台锁吞掉。</summary>
    private void ReturnToOwnerShell() => ReturnShellToFront(this);

    /// <summary>原生宿主 / 运行时宿主共用：关闭宿主窗口后恢复并激活 GTBox 主窗。</summary>
    internal static void ReturnShellToFront(Window host)
    {
        try
        {
            var app = Application.Current;
            var main = host.Owner as Window
                ?? app?.Windows.OfType<ConstructivistShellWindow>().FirstOrDefault()
                ?? app?.MainWindow;
            if (main is null || ReferenceEquals(main, host) || !main.IsLoaded) return;
            void Bring()
            {
                try
                {
                    if (!main.IsVisible) main.Show();
                    if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal;
                    var hwnd = new WindowInteropHelper(main).Handle;
                    if (hwnd != IntPtr.Zero)
                    {
                        // 前台锁：游戏刚退出时最后输入属于游戏进程，直接 SetForegroundWindow 可能被拒；短暂附加到当前前台线程再置前。
                        var fg = GetForegroundWindow();
                        uint fgPid;
                        var fgThread = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out fgPid) : 0;
                        var ourThread = GetCurrentThreadId();
                        var attached = fgThread != 0 && fgThread != ourThread && AttachThreadInput(ourThread, fgThread, true);
                        try
                        {
                            ShowWindow(hwnd, SW_RESTORE);
                            BringWindowToTop(hwnd);
                            SetForegroundWindow(hwnd);
                            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                            SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                        }
                        finally { if (attached) AttachThreadInput(ourThread, fgThread, false); }
                    }
                    main.Activate();
                    main.Focus();
                }
                catch { }
            }
            Bring();
            host.Dispatcher.BeginInvoke(new Action(Bring), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            var retry = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            retry.Tick += (_, _) => { retry.Stop(); Bring(); };
            retry.Start();
        }
        catch { }
    }

    /// <summary>HwndHost：一个普通子窗口，作为 SetParent 的目标。</summary>
    private sealed class HostChild : System.Windows.Interop.HwndHost
    {
        private IntPtr _hwnd;
        public IntPtr Hwnd => _hwnd;

        protected override HandleRef BuildWindowCore(HandleRef hwndParent)
        {
            _hwnd = CreateWindowEx(0, "static", "", WS_CHILD | WS_VISIBLE | WS_CLIPCHILDREN | WS_CLIPSIBLINGS,
                0, 0, 100, 100, hwndParent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            return new HandleRef(this, _hwnd);
        }

        protected override void DestroyWindowCore(HandleRef hwnd) => DestroyWindow(hwnd.Handle);

        private const uint WS_CHILD = 0x40000000, WS_VISIBLE = 0x10000000,
            WS_CLIPCHILDREN = 0x02000000, WS_CLIPSIBLINGS = 0x04000000;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateWindowEx(uint exStyle, string className, string windowName, uint style,
            int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
    }
}

/// <summary>Round48b：显式附加(adoptOnly)不启用 RGSS 运行时注入——纯文案/能力策略，供 Overlay/作弊面板与 selftest 共用；不改注入行为。</summary>
internal static class RgssAdoptHonesty
{
    public const string AdoptCheatHint = "RGSS VX Ace 显式附加模式仅接管窗口/悬浮栏，不启用 RGSS 运行时注入；F8 修改器/实时地图需由 GTBox「注入运行」自启（在 GTBOX_RGSS_INJECT=1 opt-in 下完成运行时准备）或先安装下方作弊脚本并重启游戏。注意：显式附加不会加载运行时探针；若游戏仍在启动中，请等进入标题/主菜单后再附加。";
    public const string AdoptOverlayCheatText = "RGSS VX Ace：显式附加模式仅接管窗口/悬浮栏，不启用 RGSS 运行时注入；F8 修改器/实时地图需由 GTBox「注入运行」自启（GTBOX_RGSS_INJECT=1 opt-in 后）或先安装下方“作弊脚本”并重启游戏。\n\n显式附加不会加载运行时探针，也不会启用 F8 或实时地图。";

    public static string CheatHint(bool isVxAce, bool installed, bool adoptOnly)
    {
        if (installed)
            return "已安装 RGSS 作弊脚本：游戏内按 F8 呼出（金钱/物品/技能/无敌/穿墙/移速…）。\n改的是脚本文件，所以每次改完要重启游戏才生效。";
        if (adoptOnly && isVxAce) return AdoptCheatHint;
        if (isVxAce)
            return "RGSS VX Ace 运行时注入默认关闭（探针加载曾致部分游戏黑屏）：可安装下方作弊脚本获得 F8 修改器；或显式设置环境变量 GTBOX_RGSS_INJECT=1 后重启游戏选择启用。";
        return "RGSS 引擎可装作弊脚本：生成 Data\\Scripts.gtbox.* 并让 Game.ini 指向它，游戏内 F8 呼出面板。";
    }

    public static (string Cheat, string Map) OverlayCapabilities(bool isVxAce, bool supportsRgss, bool installed, bool injected, bool optIn, bool adoptOnly, bool cheatVisible, bool g1 = false)
    {
        if (!supportsRgss) return ("—", "—");
        if (adoptOnly && isVxAce && !installed)
            return ("显式附加不启用RGSS运行时注入（需注入运行/装脚本）", "显式附加不启用RGSS运行时注入");
        var rgssWillInject = isVxAce && !installed && optIn && !injected;
        if (g1)
        {
            var cheatG1 = injected ? "G1 命名管道 ✓（悬浮层修改器）" : rgssWillInject ? "G1 等待注入就绪" : installed ? "补丁脚本（F8）" : cheatVisible ? "脚本（需安装）" : "—";
            var mapG1 = injected || rgssWillInject ? "G1 灰度暂不支持（D17）" : installed ? "✓ RGSS（补丁脚本）" : supportsRgss ? "需安装脚本" : "—";
            return (cheatG1, mapG1);
        }
        var cheat = injected ? "运行时注入 ✓（悬浮层修改器）" : rgssWillInject ? "运行时注入（等待游戏就绪）" : installed ? "补丁脚本（F8）" : cheatVisible ? "脚本（需安装）" : "—";
        var map = injected ? "✓ RGSS 运行时注入" : rgssWillInject ? "等待注入就绪" : installed ? "✓ RGSS（补丁脚本）" : supportsRgss ? "需安装脚本" : "—";
        return (cheat, map);
    }

    /// <summary>VX Ace 且未安装作弊脚本时的 Overlay 作弊页文案；已安装返回 null 交回原有“已安装”路径；普通自启保留原 opt-in 等待/启用文案。</summary>
    public static string? OverlayCheatTextVxAce(bool installed, bool injected, bool optIn, bool adoptOnly, bool g1 = false)
    {
        if (installed) return null;
        if (adoptOnly) return AdoptOverlayCheatText;
        if (g1)
        {
            if (injected)
                return "RGSS VX Ace：已启用 G1 命名管道注入（灰度）——本悬浮层“修改”页可直接点击 金钱 +10000 / 无敌 / 穿墙 / 不遇敌 / 移速 2×/4× / 全部恢复默认（固定命令经 G1 命名管道在游戏内生效并 state_read 回读真实状态，不写脚本、无需游戏内按键）；G1 灰度下实时地图/传送暂不支持（需切回默认 Stage1 并重启游戏，D17）。\n\n游戏内 F8 修改器仅作辅助；下方“安装作弊脚本”仅作兼容备选。";
            if (optIn)
                return "RGSS VX Ace：已通过 GTBOX_RGSS_G1=1 + GTBOX_RGSS_INJECT=1 启用 G1 命名管道注入（灰度，正在等待稳定/初始化）；就绪后仅悬浮层“修改”页按钮与状态读回可用，实时地图/传送在 G1 灰度下暂不支持（D17）。\n\n游戏内 F8 仅作辅助；下方“安装作弊脚本”仅作兼容备选。";
        }
        if (injected)
            return "RGSS VX Ace：已启用运行时注入——本悬浮层“修改”页可直接点击 金钱 +10000 / 无敌 / 穿墙 / 不遇敌 / 移速 / 全部恢复默认（经注入桥在游戏内生效并回读真实状态，不写脚本、无需游戏内按键）；实时地图自动显示。\n\n游戏内 F8 修改器仅作辅助；下方“安装作弊脚本”仅作兼容备选。";
        if (optIn)
            return "RGSS VX Ace：已通过 GTBOX_RGSS_INJECT=1 启用运行时注入，正在等待游戏启动稳定（约需30秒）；就绪后悬浮层“修改”页的修改器按钮可用，实时地图自动显示。\n\n游戏内 F8 仅作辅助；下方“安装作弊脚本”仅作兼容备选。";
        return "RGSS VX Ace：运行时注入默认关闭（避免部分游戏加载探针后黑屏）。如需修改器/实时地图，请显式设置环境变量 GTBOX_RGSS_INJECT=1 后重启游戏（启用后使用 GTBox 悬浮层“修改”页，无需游戏内按 F8）；或安装下方“作弊脚本”（非注入兼容备选）。";
    }
}
