using System.IO;
using System.Threading;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using GTBox.Core;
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
    private readonly bool _autoTest;
    private readonly string? _autoShot;
    private NativeEmbedSession? _session;
    private bool _actionBusy;
    private readonly System.Windows.Threading.DispatcherTimer FitTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private HostChild? _host;
    private GTBox.Core.Runtime.RuntimeTranslationPrep.Result? _prep;

    public NativeHostWindow(GameEntry game, Func<Task<(bool ok, string message)>>? apply,
        Func<Task<(bool ok, string message)>>? restore, bool autoTest = false)
    {
        InitializeComponent();
        _game = game;
        _apply = apply;
        _restore = restore;
        _autoTest = autoTest;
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
        ModeText.Text = "原生窗口嵌入（翻译走启动前写回）";
        InfoText.Text = $"引擎：{game.EngineName}\n目录：{game.RootDir}\n{game.ExePath}";
        SetupCheatPanel();
        _host = new HostChild();
        HostArea.Children.Add(_host);
        // 面板尺寸会变（收起侧栏、窗口缩放），但窗口的 SizeChanged 管不到它 ——
        // 不监听这里，收起侧栏后游戏窗口会停在旧位置，看起来"不居中"。
        HostArea.SizeChanged += OnHostAreaSizeChanged;
        Loaded += async (_, _) => await StartAsync();
        // 有些引擎启动后会自己改窗口尺寸/样式：前几秒持续顶到宿主大小
        FitTimer.Start();
    }

    private void Log(string msg)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {msg}\n";
        LogText.Text += line;
        if (LogText.Text.Length > 20000) LogText.Text = LogText.Text[^20000..];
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

    private async Task StartAsync()
    {
        try
        {
            Log("启动游戏并等待主窗口…");
            // 按引擎准备翻译：Unity 导出 + 本地后端；Godot 生成覆盖包（不改原文件）
        _prep?.Dispose();
        _prep = null;
        var project = GTBox.Core.Storage.ProjectStore.Load(_game.Id);
        try
        {
            _prep = GTBox.Core.Runtime.RuntimeTranslationPrep.Prepare(_game, project);
            Log("翻译准备：" + _prep.Summary);
            if (!string.IsNullOrWhiteSpace(_prep.Hint)) Log("  → " + _prep.Hint);
            if (_prep.Failure != GTBox.Core.Runtime.RuntimeTranslationPrep.GodotFailure.None)
                Log($"  （失败原因：{_prep.Failure}）");
        }
        catch (Exception ex) { Log("翻译准备失败（照常启动）：" + ex.Message); }

        // 启动分辨率：默认跟随宿主面板（物理像素），也可在设置里钉死。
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
                ? GTBox.Core.Runtime.EmbedDisplay.DetectDesignAspect(_game.EngineId, _game.RootDir, _game.ExePath)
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
                var dpiPre = System.Windows.Media.VisualTreeHelper.GetDpi(this);
                panelW = (int)Math.Round(HostArea.ActualWidth * dpiPre.DpiScaleX);
                panelH = (int)Math.Round(HostArea.ActualHeight * dpiPre.DpiScaleY);
                Log($"启动前已收起侧栏：面板 {panelW}×{panelH}");
            }
            catch (Exception ex) { Log("收起侧栏失败：" + ex.Message); }
        }

        var (launchW, launchH) = aspectName.Equals("panel", StringComparison.OrdinalIgnoreCase)
            ? GTBox.Core.Runtime.EmbedDisplay.PickLaunchSize(panelW, panelH,
                settings.EmbedLaunchMode, settings.EmbedFixedWidth, settings.EmbedFixedHeight)
            : GTBox.Core.Runtime.EmbedDisplay.FitAspect(designAspect, panelW, panelH);
        Log($"游戏比例：{designAspect:0.000}（{aspectName}）→ 启动 {launchW}×{launchH}，面板 {panelW}×{panelH}");
        Log($"启动分辨率：{launchW}×{launchH}（" +
            (aspectName.Equals("panel", StringComparison.OrdinalIgnoreCase) ? "跟随面板" :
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
        try
        {
            _session = await NativeEmbedSession.StartAsync(_game, TimeSpan.FromSeconds(120), default,
                _prep?.ExtraArgs ?? "", launchW, launchH);
        }
        finally { waitingTimer.Stop(); }
        Log("游戏主窗口 HWND=0x" + _session.GameHwnd.ToString("X"));
            await TryEmbedAsync();
            if (_session.IsEmbedded)
            {
                ResizeSessionToHost();
            }
            try
            {
                var dpiNow = System.Windows.Media.VisualTreeHelper.GetDpi(this);
                Log($"显式诊断：游戏{( _session.GameIsDpiUnaware ? "**不是** DPI 感知进程（会按系统缩放虚拟化）" : "是 DPI 感知进程")}，" +
                    $"本期 DPI 缩放 {dpiNow.DpiScaleX * 100:0}%");
            }
            catch { }

            Log("父窗口=0x" + GetParentOf(_session.GameHwnd).ToString("X") +
                "（宿主子窗口=0x" + _host!.Hwnd.ToString("X") + "）");

            // 自测钩子：GTBOX_HOSTTEST_NORELAYOUT=1 → 不做自动重排（排查"尺寸抖动导致崩溃"）
        var noRelayout = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_NORELAYOUT"));

        // 自动重排：引擎建交换链有延迟，等一小会儿再抖（设置里可关）。
        if (GTBox.Core.SettingsStore.Load().EmbedAutoRelayout && !noRelayout)
        {
            try
            {
                await Task.Delay(1200);
                ResizeSessionToHost();
                var sentAuto = _session.ForceRelayout(2);
                ResizeSessionToHost();
                Log($"自动重排完成：发了 {sentAuto.Count} 次尺寸变化。");
            }
            catch (Exception ex) { Log("自动重排失败（可手动点「强制重排」）：" + ex.Message); }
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
                OnCollapseLeft(this, new RoutedEventArgs());
                OnCollapseRight(this, new RoutedEventArgs());
                await Task.Delay(1200);
                ResizeSessionToHost();
                await Task.Delay(400);
                var dpiC = System.Windows.Media.VisualTreeHelper.GetDpi(this);
                var colPanelW = (int)(HostArea.ActualWidth * dpiC.DpiScaleX);
                var colPanelH = (int)(HostArea.ActualHeight * dpiC.DpiScaleY);
                var parentHwnd = GetParentOf(_session.GameHwnd);
                var gw = GetWindowRectOfHwnd(_session.GameHwnd);
                var origin = HostArea.PointToScreen(new Point(0, 0));
                var left = gw.x - (int)origin.X;
                var top = gw.y - (int)origin.Y;
                var right = colPanelW - left - gw.w;
                var bottom = colPanelH - top - gw.h;
                Log($"收起侧栏后：面板 {colPanelW}×{colPanelH}（DIP {HostArea.ActualWidth:0}×{HostArea.ActualHeight:0}），" +
                    $"游戏 {gw.w}×{gw.h} 宽高比 {_session.GameAspect:0.000}");
                Log($"  边距：左 {left} 上 {top} 右 {right} 下 {bottom}（居中时应左右相等、上下相等）");
            }
            catch (Exception ex) { Log("自测收起侧栏失败：" + ex.Message); }
        }

        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_RELAYOUT")))
            {
                try
                {
                    await Task.Delay(700);
                    OnForceRelayout(this, new RoutedEventArgs());
                }
                catch (Exception ex) { Log("自测重排失败：" + ex.Message); }
            }

            if (_autoTest)
            {
                await Task.Delay(9000);
                if (!string.IsNullOrWhiteSpace(_autoShot) && File.Exists(_autoShot + ".pending") == false)
                {
                    try { ScreenCapture.SaveWindow(new WindowInteropHelper(this).Handle, _autoShot); }
                    catch (Exception ex) { Log("自测截图失败：" + ex.Message); }
                }
                var log = "OK\n嵌入=" + _session.IsEmbedded + "\ngameHwnd=0x" + _session.GameHwnd.ToString("X") +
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
        if (_session is null || _host is null) return false;
        var task = Task.Run(() => _session.Embed(_host!.Hwnd));
        var done = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(8)));
        if (done != task)
        {
            Log("嵌入超时（游戏窗口可能还没响应），先按外部窗口运行；可稍后再点「重新嵌入」");
            ModeText.Text = "未嵌入（超时）";
            return false;
        }
        var (ok, msg) = await task;
        Log(msg);
        ModeText.Text = ok
            ? "已嵌入（父窗口 0x" + _host.Hwnd.ToString("X") + "）"
            : "未能嵌入：" + msg;
        if (ok) ResizeSessionToHost();
        return ok;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr hWnd);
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
        var panelW = (int)(HostArea.ActualWidth * dpi.DpiScaleX);
        var panelH = (int)(HostArea.ActualHeight * dpi.DpiScaleY);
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
        }
        catch (Exception ex) { Log("强制重排失败：" + ex.Message); }
    }

    private async void OnApplyClick(object sender, RoutedEventArgs e)
    {
        if (_actionBusy) return;
        if (_apply is null) { Log("当前没有可用的回写入口"); return; }
        if (_session is not null && !ThemedDialog.Confirm(this,
                "游戏正在运行，文件可能被占用，回写可能只写进一部分。\n\n建议先「结束游戏」再回写。仍要继续吗？", "应用译文"))
            return;

        _actionBusy = true;
        SetActionButtons(false);
        try
        {
            Log("开始应用译文（写前自动备份）…");
            var (ok, msg) = await _apply();
            Log(msg);
            if (ok) ThemedDialog.Info(this, msg, "应用译文");
            else ThemedDialog.Error(this, msg, "应用译文");
        }
        catch (Exception ex)
        {
            Log("应用失败：" + ex.Message);
            ThemedDialog.Error(this, "应用失败：" + ex.Message, "应用译文");
        }
        finally { _actionBusy = false; SetActionButtons(true); }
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
            Log(msg);
            if (ok) ThemedDialog.Info(this, msg, "还原最近备份");
            else ThemedDialog.Error(this, "还原没有完全成功：\n" + msg, "还原最近备份");
        }
        catch (Exception ex)
        {
            Log("还原失败：" + ex.Message);
            ThemedDialog.Error(this, "还原失败：" + ex.Message, "还原最近备份");
        }
        finally { _actionBusy = false; SetActionButtons(true); }
    }

    private void SetActionButtons(bool enabled)
    {
        ApplyButton.IsEnabled = enabled;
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
        ModeText.Text = "已脱离（游戏变成独立窗口）";
        Log("已解除父子关系，游戏在独立窗口继续运行");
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
            ThemedDialog.Info(this, "已保存：\n" + file, "截图");
        }
        catch (Exception ex) { Log("截图失败：" + ex.Message); }
    }

    private void OnStopGame(object sender, RoutedEventArgs e)
    {
        if (_session is null) return;
        if (!ThemedDialog.Confirm(this, "结束游戏进程？", "确认")) return;
        _session.Stop(true);
        _session = null;
        Log("已结束游戏");
        Close();
    }

    private void OnCollapseLeft(object sender, RoutedEventArgs e)
    {
        var hide = LeftColumn.Width.Value > 0;
        LeftColumn.Width = hide ? new GridLength(0) : new GridLength(250);
        LeftPanel.Visibility = hide ? Visibility.Collapsed : Visibility.Visible;
        // 列宽变了：布局跑完再按新面板尺寸摆放游戏窗口（否则停在旧位置）
        Dispatcher.BeginInvoke(new Action(() => ResizeSessionToHost()),
            System.Windows.Threading.DispatcherPriority.Loaded);
        CollapseLeftButton.Content = hide ? "展开左侧" : "收起左侧";
    }

    private void OnCollapseRight(object sender, RoutedEventArgs e)
    {
        var hide = RightColumn.Width.Value > 0;
        RightColumn.Width = hide ? new GridLength(0) : new GridLength(210);
        RightPanel.Visibility = hide ? Visibility.Collapsed : Visibility.Visible;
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
                CheatHintText.Text = installed
                    ? "已安装 RGSS 作弊脚本：游戏内按 F8 呼出（金钱/物品/技能/无敌/穿墙/移速…）。\n改的是脚本文件，所以每次改完要重启游戏才生效。"
                    : "RGSS 引擎可装作弊脚本：生成 Data\\Scripts.gtbox.* 并让 Game.ini 指向它，游戏内 F8 呼出面板。";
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
        var s = _session;
        _session = null;
        if (s is null) return;
        // 关掉宿主窗口就该把游戏一起关掉；但用户先点过「脱离窗口」的话，那是他有意让游戏独立继续跑，
        // 这时只做清理、不杀进程。
        var killGame = s.IsEmbedded;
        // 同步等清理做完再让窗口销毁：async void 的话窗口会先没，清理在后台跑，
        // 停不掉游戏进程时用户已经看不到任何提示
        try { Task.Run(() => s.Stop(killGame)).Wait(TimeSpan.FromSeconds(8)); } catch { }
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
