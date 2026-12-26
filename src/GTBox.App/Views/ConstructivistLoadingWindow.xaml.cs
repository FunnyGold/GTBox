using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace GTBox.App;

/// <summary>Round45 首版：嵌入自启的轻量可取消加载窗（独立 owner 窗，不显示未完成宿主）。</summary>
public partial class ConstructivistLoadingWindow : Window
{
    public event Action? CancelRequested;
    private bool _cancelRequested;
    private bool _allowClose;
    private bool _isError;
    private HwndSource? _hotKeySource;
    private bool _hotKeyRegistered;
    private const int HotKeyId = 0x4754; // "GT"
    private const int WmHotKey = 0x0312;
    private const uint ModNoRepeat = 0x4000;
    private const uint VkEscape = 0x1B;

    public bool IsCancelled => _cancelRequested;
    public bool IsErrorState => _isError;
    /// <summary>全局 Esc 热键是否注册成功（失败时仍有 PreviewKeyDown+按钮/Topmost 兜底）。</summary>
    public bool IsEscHotKeyRegistered => _hotKeyRegistered;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        try
        {
            var h = new WindowInteropHelper(this).Handle;
            if (h == IntPtr.Zero) return;
            _hotKeySource = HwndSource.FromHwnd(h);
            if (_hotKeySource is null) return;
            _hotKeySource.AddHook(WndProc);
            _hotKeyRegistered = RegisterHotKey(h, HotKeyId, ModNoRepeat, VkEscape);
        }
        catch { _hotKeyRegistered = false; }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotKey && wParam.ToInt32() == HotKeyId)
        {
            handled = true;
            try
            {
                if (Dispatcher.CheckAccess()) HandleGlobalEscape();
                else Dispatcher.BeginInvoke(new Action(HandleGlobalEscape));
            }
            catch { }
        }
        return IntPtr.Zero;
    }

    private void HandleGlobalEscape()
    {
        if (_isError || _allowClose)
        {
            _allowClose = true;
            try { Close(); } catch { }
            return;
        }
        RequestCancel();
    }

    protected override void OnClosed(EventArgs e)
    {
        try
        {
            if (_hotKeySource is not null)
            {
                if (_hotKeyRegistered) { try { UnregisterHotKey(_hotKeySource.Handle, HotKeyId); } catch { } _hotKeyRegistered = false; }
                try { _hotKeySource.RemoveHook(WndProc); } catch { }
                _hotKeySource = null;
            }
        }
        catch { }
        base.OnClosed(e);
    }

    public ConstructivistLoadingWindow(string gameTitle)
    {
        InitializeComponent();
        GameTitleText.Text = string.IsNullOrWhiteSpace(gameTitle) ? "游戏" : gameTitle;
    }

    private void OnUi(Action action)
    {
        if (Dispatcher.CheckAccess()) { try { action(); } catch { } return; }
        try { Dispatcher.BeginInvoke(action); } catch { }
    }

    /// <summary>阶段文字+进度（0-100 限幅；结束/错误态后忽略）。可在任意线程调用。</summary>
    public void Report(string stage, int percent)
    {
        OnUi(() =>
        {
            if (_allowClose || _isError) return;
            StageText.Text = string.IsNullOrWhiteSpace(stage) ? StageText.Text : stage;
            LoadingProgress.Value = StartupLoadingPolicy.ClampProgress(percent);
        });
    }

    public void MarkCancelling()
    {
        OnUi(() =>
        {
            _cancelRequested = true;
            CancelButton.IsEnabled = false;
            CancelButton.Content = "正在取消…";
            AutomationPropertiesName(CancelButton, "正在取消…");
            StageText.Text = "正在取消启动…";
            HintText.Text = "正在清理本次由 GTBox 启动的游戏进程；不会结束你已打开的游戏。";
        });
    }

    /// <summary>失败态：保留可读错误，主按钮变为「关闭」，关闭后用户可重新点注入运行重试。</summary>
    public void ShowError(string message)
    {
        OnUi(() =>
        {
            _isError = true;
            StageText.Text = string.IsNullOrWhiteSpace(message) ? "启动失败" : message;
            StageText.Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0x25, 0x1C));
            HintText.Text = "关闭后可在 GTBox 重新点「注入运行」重试；不会残留未完成的宿主窗口。";
            LoadingProgress.Value = 0;
            CancelButton.IsEnabled = true;
            CancelButton.Content = "关闭";
            AutomationPropertiesName(CancelButton, "关闭");
            try { CancelButton.Focus(); } catch { }
        });
    }

    /// <summary>由宿主在成功显示或已清理取消后调用：放行关闭并关闭加载窗。</summary>
    public void CompleteAndClose()
    {
        OnUi(() =>
        {
            _allowClose = true;
            try { Close(); } catch { }
        });
    }

    public void FocusCancelButton()
    {
        OnUi(() => { try { CancelButton.Focus(); } catch { } });
    }

    private static void AutomationPropertiesName(FrameworkElement element, string name)
    {
        System.Windows.Automation.AutomationProperties.SetName(element, name);
    }

    private void RequestCancel()
    {
        if (_isError || _allowClose || _cancelRequested) return;
        MarkCancelling();
        try { CancelRequested?.Invoke(); } catch { }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        if (_isError) { _allowClose = true; try { Close(); } catch { } return; }
        RequestCancel();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        if (_isError) { _allowClose = true; try { Close(); } catch { } return; }
        RequestCancel();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        if (_isError) { _allowClose = true; try { Close(); } catch { } return; }
        RequestCancel();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose && !_isError)
        {
            e.Cancel = true;
            RequestCancel();
            return;
        }
        base.OnClosing(e);
    }
}

/// <summary>Round45 纯策略：是否延迟显示宿主、阶段进度、启动中标题识别、就绪判定（可隔离 selftest）。</summary>
internal enum StartupRevealStage { Preparing, Launching, Embedding, WaitingReady, Revealing }
internal enum StartupReadinessDecision { Waiting, Ready, TimedOut, Gone }

internal static class StartupLoadingPolicy
{
    public static bool ShouldDeferReveal(GTBox.Core.Runtime.RuntimeHostMode mode, bool autoTest, bool adoptExistingOnly)
        => mode == GTBox.Core.Runtime.RuntimeHostMode.Embed && !autoTest && !adoptExistingOnly;

    public static int ClampProgress(int percent) => Math.Clamp(percent, 0, 100);

    /// <summary>粗粒度阶段进度：准备5→启动30→嵌入65→等待就绪80→显示宿主100（单调递增）。</summary>
    public static int ProgressPercent(StartupRevealStage stage) => stage switch
    {
        StartupRevealStage.Preparing => 5,
        StartupRevealStage.Launching => 30,
        StartupRevealStage.Embedding => 65,
        StartupRevealStage.WaitingReady => 80,
        StartupRevealStage.Revealing => 100,
        _ => 0
    };

    // shortcut: 启动中标题启发式，极少数正常标题含 Loading/Starting 的游戏可能被误判为尚未就绪，最坏等到 maxWait 后按当前状态显示；升级时按引擎/窗口 class 细化。
    public static bool IsTransientStartupTitle(string? title)
    {
        // 空标题（嵌入 child 窗口尚未给出标题/无标题）不永久视为启动中；由响应/窗口有效/稳定窗口决定就绪。
        if (string.IsNullOrWhiteSpace(title)) return false;
        var t = title.Trim().ToLowerInvariant();
        return t.Contains("starting up") || t.Contains("system start-up") || t.Contains("system startup")
            || t.Contains("initializing") || t.Contains("initialising")
            || t.Contains("loading") || t.Contains("please wait")
            || t.Contains("初始化") || t.Contains("启动中") || t.Contains("加载中") || t.Contains("正在加载") || t.Contains("载入中");
    }

    /// <summary>
    /// 就绪判定：游戏已退出/窗口失效→Gone（失败不显示空宿主）；连续响应且标题非启动中达到 stableTargetMs→Ready；
    /// 否则到 maxWaitMs→TimedOut（调用方按当前已嵌入/响应状态显示宿主并写日志，不抛/不谎称完全就绪）；其余 Waiting。
    /// </summary>
    public static StartupReadinessDecision EvaluateStartupReadiness(bool alive, bool windowValid, bool responding, string? title,
        long stableMs, long elapsedMs, long stableTargetMs, long maxWaitMs)
    {
        if (!alive || !windowValid) return StartupReadinessDecision.Gone;
        var transient = IsTransientStartupTitle(title);
        if (responding && !transient && stableMs >= Math.Max(0, stableTargetMs)) return StartupReadinessDecision.Ready;
        if (elapsedMs >= Math.Max(0, maxWaitMs)) return StartupReadinessDecision.TimedOut;
        return StartupReadinessDecision.Waiting;
    }

    /// <summary>
    /// 启动期旧句柄失效/隐藏的恢复宽限：进程还活着就等待引擎重建窗口（调用方会先尝试按同一 PID 重找并重新嵌入），
    /// 只有进程退出或窗口缺失持续超过宽限期才按启动失败处理。运行期即时判失效的 policy 保持不变。
    /// </summary>
    public static bool ShouldAbandonMissingStartupWindow(bool alive, long invalidForMs, long graceMs)
        => !alive || invalidForMs >= Math.Max(0, graceMs);
}
