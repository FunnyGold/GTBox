using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Runtime;

namespace GTBox.App;

/// <summary>悬浮面板里的动作；Category = run / state / cheat。由宿主窗口提供。</summary>
public sealed class HostOverlayAction
{
    public string Label { get; init; } = "";
    public string Category { get; init; } = "run";
    public Func<Task>? Execute { get; init; }
    public bool Enabled { get; init; } = true;
    public string? DisabledReason { get; init; }
    public string? Confirm { get; init; }
    public string? Toast { get; init; }
    /// <summary>normal / primary / danger</summary>
    public string Visual { get; init; } = "normal";
}

/// <summary>
/// P0 新宿主覆盖层：收起态只有可拖动半透明按钮；点开是状态/运行/修改器三 tab 的右侧面板。
/// 这是一个独立顶层小窗（airspace），不改变宿主/游戏尺寸；只覆盖自己的矩形区域。
/// </summary>
public partial class HostOverlayWindow : Window
{
    private readonly IHostOverlayAnchor _anchor;
    private readonly string _gameId;
    private readonly string _gameTitle;
    private readonly string _engineLabel;
    private readonly Func<IReadOnlyList<HostOverlayAction>> _actionsProvider;
    private readonly Func<string> _stateSummary;
    private readonly Func<string> _stateDetails;
    private readonly Func<string> _logProvider;
    private readonly Func<string> _diagnosticsProvider;
    private readonly Func<string> _cheatTextProvider;
    private readonly Func<RuntimeMapSnapshot?>? _mapProvider;
    private readonly Func<int, int, Task<(bool ok, string msg)>>? _mapTeleport;
    private readonly Func<string, Task<(bool ok, string msg)>>? _modifierExecute;
    private readonly Func<Task<RuntimeModifierState?>>? _modifierState;

    private AppSettings _settings = new();
    private HostOverlayPrefs _uiPrefs = new();
    private bool _panelOpen;
    private string _activeTab = "run";
    private bool _dragging;
    private bool _dragMoved;
    private Point _dragGrabOffsetDip;
    private double _buttonLeft = double.NaN;
    private double _buttonTop = double.NaN;

    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer _idleFadeTimer = new() { Interval = TimeSpan.FromMilliseconds(1500) };
    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _mapTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private string _hintText = "";
    private HwndSource? _hwndSource;
    private bool _hotkeyRegistered;
    private IntPtr _hotkeyHwnd;
    private const int HotkeyId = 0x4754;
    private const int WmHotkey = 0x0312;
    private double _mapZoom = 1.0;
    private bool _mapFollow = true;
    private bool _mapShowImpassable = true;
    private bool _mapShowHidden = true;
    private double _mapCellSize = 24;
    private int _mapTargetX = -1;
    private int _mapTargetY = -1;
    private string _mapSig = "";
    private RuntimeMapSnapshot? _lastMap;
    private TextBlock? _mapZoomLabel;
    private Button? _mapTeleportButton;
    private CheckBox? _mapFollowCheck;
    private MapPopupWindow? _mapPopup;
    private bool _mapPanning, _mapPanMoved;
    private Point _mapPanStart;
    private double _mapPanStartH, _mapPanStartV;
    private string _mapEventFilter = "全部";
    private int _mapSelectedEventId = -1;
    private string _mapEventSig = "";
    private TextBlock? _modifierInfoText;
    private bool _modifierStateBusy;
    private bool _guideOpen;
    private bool _guideShownThisProcess;
    private bool _confirmOpen;
    private TaskCompletionSource<bool>? _confirmTcs;
    private const double MapViewW = 360;
    private const double MapViewH = 250;

    public bool IsPanelOpen => _panelOpen;

    public HostOverlayWindow(Window host, FrameworkElement hostArea, string gameId, string gameTitle, string engineLabel,
        Func<IReadOnlyList<HostOverlayAction>> actionsProvider,
        Func<string> stateSummary, Func<string> stateDetails, Func<string> logProvider,
        Func<string> diagnosticsProvider, Func<string> cheatTextProvider,
        Func<RuntimeMapSnapshot?>? mapProvider = null, Func<int, int, Task<(bool ok, string msg)>>? mapTeleport = null,
        Func<string, Task<(bool ok, string msg)>>? modifierExecute = null, Func<Task<RuntimeModifierState?>>? modifierState = null)
        : this(new WpfHostAnchor(host, hostArea), gameId, gameTitle, engineLabel,
            actionsProvider, stateSummary, stateDetails, logProvider, diagnosticsProvider, cheatTextProvider,
            mapProvider, mapTeleport, modifierExecute, modifierState)
    {
    }

    public HostOverlayWindow(IHostOverlayAnchor anchor, string gameId, string gameTitle, string engineLabel,
        Func<IReadOnlyList<HostOverlayAction>> actionsProvider,
        Func<string> stateSummary, Func<string> stateDetails, Func<string> logProvider,
        Func<string> diagnosticsProvider, Func<string> cheatTextProvider,
        Func<RuntimeMapSnapshot?>? mapProvider = null, Func<int, int, Task<(bool ok, string msg)>>? mapTeleport = null,
        Func<string, Task<(bool ok, string msg)>>? modifierExecute = null, Func<Task<RuntimeModifierState?>>? modifierState = null)
    {
        InitializeComponent();
        _anchor = anchor;
        _gameId = gameId;
        _gameTitle = gameTitle;
        _engineLabel = engineLabel;
        _actionsProvider = actionsProvider;
        _stateSummary = stateSummary;
        _stateDetails = stateDetails;
        _logProvider = logProvider;
        _diagnosticsProvider = diagnosticsProvider;
        _cheatTextProvider = cheatTextProvider;
        _mapProvider = mapProvider;
        _mapTeleport = mapTeleport;
        _modifierExecute = modifierExecute;
        _modifierState = modifierState;

        if (anchor.OwnerWindow is { } owner && !ReferenceEquals(owner, this))
        {
            try { Owner = owner; } catch { }
        }
        if (anchor.UseExternalTopmost) Topmost = true;
        _settings = SettingsStore.Load();
        _settings.HostOverlayPrefsByGame ??= new();
        if (!string.IsNullOrEmpty(_gameId) && _settings.HostOverlayPrefsByGame.TryGetValue(_gameId, out var savedPrefs) && savedPrefs is not null)
            _uiPrefs = savedPrefs;
        _activeTab = _uiPrefs.LastTab is "state" or "cheat" or "run" ? _uiPrefs.LastTab : "run";
        _mapZoom = _uiPrefs.MapZoom > 0 ? Math.Clamp(_uiPrefs.MapZoom, 0.5, 3.0) : 1.0;
        _mapFollow = _uiPrefs.MapFollow;
        _mapShowImpassable = _uiPrefs.MapShowImpassable;
        _mapShowHidden = _uiPrefs.MapShowHidden;
        _hintText = "Alt+G 开合面板 · 拖动按钮可移动 · Esc 关闭";

        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); ResetToast(); };
        _idleFadeTimer.Tick += (_, _) =>
        {
            _idleFadeTimer.Stop();
            if (!_panelOpen && !ButtonRoot.IsMouseOver && _settings.HostOverlayAutoFade)
            {
                ButtonRoot.BeginAnimation(UIElement.OpacityProperty, null);
                ButtonRoot.Opacity = 0.45;
            }
        };
        _refreshTimer.Tick += (_, _) =>
        {
            if (_panelOpen && _activeTab == "state")
            {
                RefreshState();
                RefreshActions(); // 按钮可用状态随注入/初始化进度更新
            }
            else if (_panelOpen && _activeTab == "cheat")
            {
                try { CheatText.Text = _cheatTextProvider(); } catch { }
                _ = RefreshModifierStateAsync();
            }
        };
        _mapTimer.Tick += (_, _) => { if (_panelOpen && _activeTab == "cheat") RefreshMap(); };
        Loaded += (_, _) =>
        {
            LoadButtonPosition();
            ButtonRoot.Visibility = HideButtonActive ? Visibility.Collapsed : Visibility.Visible;
            FollowHost();
            RefreshPlatformLabels();
            _refreshTimer.Start();
            if (_mapProvider is not null)
            {
                BuildMapControls();
                MapCard.Visibility = Visibility.Visible;
                _mapTimer.Start();
                RefreshMap();
            }
            if (_modifierExecute is not null)
            {
                BuildModifierUi();
                ModifierHost.Visibility = Visibility.Visible;
                _ = RefreshModifierStateAsync();
            }
            // 宿主回归钩子：启动后自动展开面板，便于截屏验证布局/DPI（不参与正常用户路径）。
            if (Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_OPEN_PANEL") == "1")
            {
                var testTab = Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_OVERLAY_TAB");
                if (testTab is "state" or "cheat") _activeTab = testTab;
                Dispatcher.BeginInvoke(new Action(OpenPanel), DispatcherPriority.ApplicationIdle);
            }
            if (Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_OPEN_MAP_POPUP") == "1")
                Dispatcher.BeginInvoke(new Action(() => { if (_mapProvider is not null) ToggleMapPopup(); }),
                    DispatcherPriority.ApplicationIdle);
        };
        SourceInitialized += (_, _) => RegisterGlobalHotkey();
        Closed += (_, _) =>
        {
            _toastTimer.Stop();
            _idleFadeTimer.Stop();
            _refreshTimer.Stop();
            _mapTimer.Stop();
            try
            {
                if (_hotkeyRegistered && _hotkeyHwnd != IntPtr.Zero)
                    UnregisterHotKey(_hotkeyHwnd, HotkeyId);
            }
            catch { }
            try { _hwndSource?.RemoveHook(WndProc); } catch { }
            _anchor.AreaChanged -= OnAnchorAreaChanged;
            _anchor.Closed -= OnAnchorClosed;
            try { _anchor.Dispose(); } catch { }
        };
        _anchor.AreaChanged += OnAnchorAreaChanged;
        _anchor.Closed += OnAnchorClosed;
        _anchor.Attach(this);
        // 拖动中丢失鼠标捕获（Alt+Tab / UAC / 锁屏等）必须取消拖动，避免松手后仍跟随指针。
        ButtonRoot.LostMouseCapture += (_, _) => CancelDrag();
    }

    private static double Clamp(double v, double lo, double hi) => Math.Max(lo, Math.Min(hi, v));
    private void OnAnchorAreaChanged(object? sender, EventArgs e) => FollowHost();
    private void OnAnchorClosed(object? sender, EventArgs e) { try { Close(); } catch { } }

    private double ButtonSize => _settings.HostOverlayButtonSize?.ToLowerInvariant() switch
    {
        "small" => 44,
        "large" => 72,
        _ => 56
    };

    private double BaseOpacity => Clamp(_settings.HostOverlayButtonOpacity, 0.2, 1.0);

    /// <summary>隐藏按钮只在确实保留了一个可用全局热键时生效，避免“无按钮 + 无热键”导致入口永久消失。</summary>
    private bool HideButtonActive => _settings.HostOverlayHideButtonKeepHotkey
        && !string.IsNullOrWhiteSpace(_settings.HostOverlayHotkey)
        && !string.Equals(_settings.HostOverlayHotkey.Trim(), "无", StringComparison.Ordinal);

    private void RefreshPlatformLabels()
    {
        GameTitleText.Text = _gameTitle;
        EngineLineText.Text = _engineLabel;
        ButtonRoot.Width = ButtonSize;
        ButtonRoot.Height = ButtonSize;
        ButtonRoot.Opacity = BaseOpacity;
        ResetToast();
    }

    private void ResetToast()
    {
        ToastText.Text = _hintText;
        ToastText.Foreground = new SolidColorBrush(Color.FromRgb(0xEF, 0xE6, 0xD4));
    }

    public void ShowToast(string text, bool error = false)
    {
        if (!_panelOpen) return;
        ToastText.Text = text;
        ToastText.Foreground = new SolidColorBrush(error ? Color.FromRgb(0xFF, 0xB4, 0xA8) : Color.FromRgb(0xEF, 0xE6, 0xD4));
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    /// <summary>宿主状态变化时主动刷新运行页按钮与状态页（Electron 的异步启动/注入阶段需要）。</summary>
    public void RefreshOverlay()
    {
        if (!_panelOpen) return;
        RefreshActions();
        if (_activeTab == "state") RefreshState();
    }

    private void LoadButtonPosition()
    {
        var key = _gameId ?? "";
        if (_settings.HostOverlayButtonPositions.TryGetValue(key, out var raw) && !string.IsNullOrWhiteSpace(raw))
        {
            var parts = raw.Split(',');
            if (parts.Length == 2 && double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                && double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
            {
                _buttonLeft = x;
                _buttonTop = y;
            }
        }
    }

    /// <summary>只读取最新磁盘设置并 patch 本覆盖层负责的字段，避免整份旧快照覆盖主窗口刚保存的其他设置。</summary>
    private static void PatchSavedSettings(Action<AppSettings> patch)
    {
        try
        {
            var latest = SettingsStore.Load();
            patch(latest);
            SettingsStore.Save(latest);
        }
        catch { /* 偏好保存失败不影响覆盖层使用 */ }
    }

    private void SaveButtonPosition(double x, double y)
    {
        _buttonLeft = x;
        _buttonTop = y;
        var key = _gameId ?? "";
        if (key.Length == 0) return;
        var encoded = x.ToString("0.##", CultureInfo.InvariantCulture) + "," +
                      y.ToString("0.##", CultureInfo.InvariantCulture);
        _settings.HostOverlayButtonPositions ??= new();
        _settings.HostOverlayButtonPositions[key] = encoded;
        PatchSavedSettings(latest =>
        {
            latest.HostOverlayButtonPositions ??= new();
            latest.HostOverlayButtonPositions[key] = encoded;
        });
    }

    private Rect GetHostAreaRectDip()
    {
        return _anchor.GetAreaRectDip();
    }

    /// <summary>宿主移动/缩放时跟着走；面板打开时保持右侧对齐，不改变游戏尺寸。</summary>
    public void FollowHost()
    {
        if (!IsLoaded && !IsVisible) return;
        if (_panelOpen) PositionPanel();
        else PositionButton();
    }

    private void PositionButton()
    {
        var area = GetHostAreaRectDip();
        if (area.Width <= 1 || area.Height <= 1) return;
        var size = ButtonSize;
        if (double.IsNaN(_buttonLeft) || double.IsNaN(_buttonTop))
        {
            _buttonLeft = area.Width - size - 16;
            _buttonTop = area.Height - size - 16;
        }
        _buttonLeft = Clamp(_buttonLeft, 0, Math.Max(0, area.Width - size));
        _buttonTop = Clamp(_buttonTop, 0, Math.Max(0, area.Height - size));
        if (HideButtonActive)
        {
            // 只隐藏按钮、保留快捷键：缩成 1px 并关闭命中测试，避免吞掉宿主右下角点击；面板打开时再恢复。
            RootLayer.IsHitTestVisible = false;
            ButtonRoot.IsHitTestVisible = false;
            Width = 1;
            Height = 1;
            Left = area.X + area.Width - 1;
            Top = area.Y + area.Height - 1;
            return;
        }
        RootLayer.IsHitTestVisible = true;
        ButtonRoot.IsHitTestVisible = true;
        Width = size;
        Height = size;
        Left = area.X + _buttonLeft;
        Top = area.Y + _buttonTop;
    }

    private void PositionPanel()
    {
        var area = GetHostAreaRectDip();
        if (area.Width <= 1 || area.Height <= 1) return;
        RootLayer.IsHitTestVisible = true;
        var pw = Math.Min(420, Math.Max(320, area.Width - 16));
        var ph = Math.Min(765, Math.Max(340, area.Height - 16));
        Width = pw;
        Height = ph;
        Left = area.X + Math.Max(0, area.Width - pw - 8);
        Top = area.Y + 8;
    }

    private void OpenPanel()
    {
        if (_panelOpen) return;
        _panelOpen = true;
        _refreshTimer.Start();
        ButtonRoot.Visibility = Visibility.Collapsed;
        PanelRoot.Visibility = Visibility.Visible;
        PositionPanel();
        RefreshPlatformLabels();
        RefreshActions();
        RefreshState();
        SwitchTab(_activeTab);
        Opacity = 0;
        AnimateWindowTo(1);
        try { Activate(); } catch { }
        var testShowGuide = Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_SHOW_GUIDE") == "1";
        var isTestOpen = Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_OPEN_PANEL") == "1";
        if (testShowGuide || (!isTestOpen && !_guideShownThisProcess && !_settings.HostOverlayGuideNeverShow))
        {
            _guideShownThisProcess = true;
            ShowGuide();
        }
        // 测试钩子：仅回归截图用，展示覆盖层内确认 UI（不自动确认/不执行危险操作）。
        if (Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_SHOW_CONFIRM") == "1" && !_confirmOpen)
            _ = ShowConfirmAsync("游戏正在运行，文件可能被占用，回写可能只写进一部分。\n\n建议先「结束游戏」再回写。仍要继续吗？", "应用译文");
    }

    private void ClosePanel()
    {
        if (!_panelOpen) return;
        _panelOpen = false;
        CloseGuide();
        CancelConfirm(false);
        _refreshTimer.Stop();
        AnimateWindowTo(0, () =>
        {
            PanelRoot.Visibility = Visibility.Collapsed;
            ButtonRoot.Visibility = HideButtonActive ? Visibility.Collapsed : Visibility.Visible;
            ButtonRoot.BeginAnimation(UIElement.OpacityProperty, null);
            ButtonRoot.Opacity = BaseOpacity;
            PositionButton();
            Opacity = 0;
            AnimateWindowTo(1);
            try { _anchor.ActivateHost(); } catch { }
        });
    }

    private void TogglePanel()
    {
        if (_panelOpen) ClosePanel();
        else OpenPanel();
    }

    private void AnimateWindowTo(double value, Action? completed = null)
    {
        var anim = new DoubleAnimation(value, TimeSpan.FromMilliseconds(200));
        anim.Completed += (_, _) =>
        {
            BeginAnimation(UIElement.OpacityProperty, null);
            Opacity = value;
            completed?.Invoke();
        };
        BeginAnimation(UIElement.OpacityProperty, anim);
    }

    private void SwitchTab(string tag)
    {
        _activeTab = tag is "state" or "cheat" ? tag : "run";
        RunScroll.Visibility = _activeTab == "run" ? Visibility.Visible : Visibility.Collapsed;
        StateScroll.Visibility = _activeTab == "state" ? Visibility.Visible : Visibility.Collapsed;
        CheatScroll.Visibility = _activeTab == "cheat" ? Visibility.Visible : Visibility.Collapsed;
        var activeBg = new SolidColorBrush(Color.FromRgb(0xC8, 0x25, 0x1C));
        var activeFg = Brushes.White;
        var idleBg = new SolidColorBrush(Color.FromRgb(0xF5, 0xEE, 0xE0));
        var idleFg = new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F));
        foreach (var (btn, tx, isActive) in new[]
                 {
                     (TabState, TabStateText, _activeTab == "state"),
                     (TabRun, TabRunText, _activeTab == "run"),
                     (TabCheat, TabCheatText, _activeTab == "cheat")
                 })
        {
            btn.Background = isActive ? activeBg : idleBg;
            btn.Foreground = isActive ? activeFg : idleFg;
            tx.Foreground = isActive ? activeFg : idleFg;
        }
        if (_activeTab == "state") RefreshState();
        RefreshActions();
        if (_activeTab == "cheat") RefreshMap();
    }

    private void OnTabClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Tag is string tag)
        {
            SwitchTab(tag);
            SaveUiPrefs();
        }
    }

    private void OnPanelCloseClick(object sender, RoutedEventArgs e) => ClosePanel();

    private void OnHelpClick(object sender, RoutedEventArgs e)
    {
        ShowGuide();
    }

    private void ShowGuide()
    {
        _guideOpen = true;
        GuideOverlay.Visibility = Visibility.Visible;
    }

    private void CloseGuide()
    {
        _guideOpen = false;
        GuideOverlay.Visibility = Visibility.Collapsed;
    }

    private void OnGuideOkClick(object sender, RoutedEventArgs e) => CloseGuide();

    private void OnGuideNeverClick(object sender, RoutedEventArgs e)
    {
        _settings.HostOverlayGuideNeverShow = true;
        PatchSavedSettings(latest => latest.HostOverlayGuideNeverShow = true);
        CloseGuide();
        ShowToast("已设置不再自动显示首用引导；仍可随时点右上角 ? 打开。");
    }

    /// <summary>P0-4：覆盖层内危险确认，返回 Task 由动作按钮 await；不弹出系统/ThemedDialog 模态。</summary>
    private Task<bool> ShowConfirmAsync(string message, string title)
    {
        if (_confirmOpen) return Task.FromResult(false);
        if (_guideOpen) CloseGuide();
        _confirmOpen = true;
        ConfirmTitleText.Text = string.IsNullOrWhiteSpace(title) ? "确认操作" : title;
        ConfirmMessageText.Text = message;
        ConfirmOverlay.Visibility = Visibility.Visible;
        _confirmTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        try { ConfirmCancelButton.Focus(); } catch { }
        return _confirmTcs.Task;
    }

    private void ResolveConfirm(bool result)
    {
        var tcs = _confirmTcs;
        _confirmTcs = null;
        _confirmOpen = false;
        ConfirmOverlay.Visibility = Visibility.Collapsed;
        tcs?.TrySetResult(result);
    }

    private void CancelConfirm(bool result) => ResolveConfirm(result);
    private void OnConfirmCancelClick(object sender, RoutedEventArgs e) => ResolveConfirm(false);
    private void OnConfirmOkClick(object sender, RoutedEventArgs e) => ResolveConfirm(true);

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _confirmOpen)
        {
            e.Handled = true;
            CancelConfirm(false);
            return;
        }
        if (e.Key == Key.Escape && _guideOpen)
        {
            e.Handled = true;
            CloseGuide();
            return;
        }
        if (e.Key == Key.Escape && _panelOpen)
        {
            e.Handled = true;
            ClosePanel();
        }
    }

    // 按钮：拖动 / 松手吸附 / 点击开合
    private void OnButtonMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        _dragging = true;
        _dragMoved = false;
        var p = GetCursorDip();
        _dragGrabOffsetDip = new Point(p.X - Left, p.Y - Top);
        ButtonRoot.CaptureMouse();
        e.Handled = true;
    }

    private void OnButtonMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            CancelDrag();
            return;
        }
        var p = GetCursorDip();
        if (Math.Abs(p.X - Left - _dragGrabOffsetDip.X) > 0 || Math.Abs(p.Y - Top - _dragGrabOffsetDip.Y) > 0)
        {
            // 记录是否超过 4px 的移动阈值（用起始抓取点与当前点比较）
            if (!_dragMoved)
            {
                var dx = p.X - (Left + _dragGrabOffsetDip.X);
                var dy = p.Y - (Top + _dragGrabOffsetDip.Y);
                if (Math.Abs(dx) > 4 || Math.Abs(dy) > 4) _dragMoved = true;
            }
        }
        if (!_dragMoved) return;
        var area = GetHostAreaRectDip();
        var size = ButtonSize;
        var nx = Clamp(p.X - area.X - _dragGrabOffsetDip.X, 0, Math.Max(0, area.Width - size));
        var ny = Clamp(p.Y - area.Y - _dragGrabOffsetDip.Y, 0, Math.Max(0, area.Height - size));
        _buttonLeft = nx; _buttonTop = ny;
        Left = area.X + nx; Top = area.Y + ny;
    }

    private void OnButtonMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        ButtonRoot.ReleaseMouseCapture();
        if (!_dragMoved)
        {
            OpenPanel();
            return;
        }
        if (_settings.HostOverlaySnapEdge) SnapButtonToNearestEdge();
        SaveButtonPosition(_buttonLeft, _buttonTop);
        PositionButton();
        e.Handled = true;
    }

    private void CancelDrag()
    {
        if (!_dragging) return;
        _dragging = false;
        _dragMoved = false;
        try { if (ButtonRoot.IsMouseCaptured) ButtonRoot.ReleaseMouseCapture(); } catch { }
    }

    private void SnapButtonToNearestEdge()
    {
        var area = GetHostAreaRectDip();
        var size = ButtonSize;
        var dl = _buttonLeft;
        var dr = area.Width - size - _buttonLeft;
        var dt = _buttonTop;
        var db = area.Height - size - _buttonTop;
        var m = Math.Min(Math.Min(dl, dr), Math.Min(dt, db));
        const double pad = 12;
        if (m == dl) _buttonLeft = pad;
        else if (m == dr) _buttonLeft = Math.Max(0, area.Width - size - pad);
        else if (m == dt) _buttonTop = pad;
        else _buttonTop = Math.Max(0, area.Height - size - pad);
    }

    private Point GetCursorDip()
    {
        return _anchor.GetCursorDip();
    }

    private void OnButtonMouseEnter(object sender, MouseEventArgs e)
    {
        _idleFadeTimer.Stop();
        DoubleAnimationTo(ButtonRoot, UIElement.OpacityProperty, 1);
    }

    private void OnButtonMouseLeave(object sender, MouseEventArgs e)
    {
        _idleFadeTimer.Stop();
        if (_settings.HostOverlayAutoFade) _idleFadeTimer.Start();
        else DoubleAnimationTo(ButtonRoot, UIElement.OpacityProperty, BaseOpacity);
    }

    private static void DoubleAnimationTo(UIElement el, DependencyProperty prop, double to)
    {
        var anim = new DoubleAnimation(to, TimeSpan.FromMilliseconds(120));
        el.BeginAnimation(prop, anim);
    }

    private void RefreshActions()
    {
        RunActionsPanel.Children.Clear();
        StateActionsPanel.Children.Clear();
        CheatActionsPanel.Children.Clear();
        IReadOnlyList<HostOverlayAction> actions;
        try { actions = _actionsProvider(); }
        catch { actions = Array.Empty<HostOverlayAction>(); }
        foreach (var a in actions.ToList())
        {
            if (a.Category == "state" && a.Label == "复制诊断信息") { /* host 可选，不重复加 */ }
            var b = MakeActionButton(a);
            var target = a.Category switch { "state" => StateActionsPanel, "cheat" => CheatActionsPanel, _ => RunActionsPanel };
            target.Children.Add(b);
        }
        // 通用状态操作：复制诊断 / 打开目录（由覆盖层直接处理，所有宿主都有）
        if (StateActionsPanel.Children.Count == 0 || !actions.Any(x => x.Category == "state" && x.Label == "复制诊断信息"))
        {
            StateActionsPanel.Children.Add(MakeActionButton(new HostOverlayAction
            {
                Label = "复制诊断信息", Category = "state", Toast = "已复制诊断信息",
                Execute = () => { try { Clipboard.SetText(_diagnosticsProvider() ?? ""); } catch (Exception ex) { ShowToast("复制失败：" + ex.Message, true); } return Task.CompletedTask; }
            }));
        }
        AddDirAction(StateActionsPanel, "打开游戏目录", _gameRootDir());
        AddDirAction(StateActionsPanel, "打开数据目录", AppPaths.DataDir);
        AddDirAction(StateActionsPanel, "打开日志目录", Path.Combine(AppPaths.DataDir, "logs"));
        AddDirAction(StateActionsPanel, "打开截图目录", Path.Combine(AppPaths.DataDir, "screenshots"));
        try { CheatText.Text = _cheatTextProvider(); } catch { CheatText.Text = ""; }
    }

    private string _gameRootDir()
    {
        try { return _anchor.GameRootDir ?? ""; }
        catch { return ""; }
    }

    private void AddDirAction(Panel target, string label, string path)
    {
        target.Children.Add(MakeActionButton(new HostOverlayAction
        {
            Label = label, Category = "state",
            Execute = () =>
            {
                try
                {
                    Directory.CreateDirectory(path);
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
                }
                catch (Exception ex) { ShowToast("打开目录失败：" + ex.Message, true); }
                return Task.CompletedTask;
            }
        }));
    }

    private Button MakeActionButton(HostOverlayAction a)
    {
        var b = new Button
        {
            Content = a.Label,
            Style = (Style)FindResource("FlatButton"),
            Width = 176,
            Height = 34,
            Margin = new Thickness(0, 0, 8, 8),
            FontSize = 12,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        if (!a.Enabled || a.Execute is null)
        {
            b.IsEnabled = false;
            b.Background = new SolidColorBrush(Color.FromRgb(0xE4, 0xD8, 0xBF));
            b.Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0x82, 0x70));
            b.BorderBrush = new SolidColorBrush(Color.FromRgb(0xB9, 0xAD, 0x96));
            b.ToolTip = a.DisabledReason ?? "当前状态不可用";
            ToolTipService.SetShowOnDisabled(b, true);
        }
        else if (a.Visual == "primary")
        {
            b.Background = new SolidColorBrush(Color.FromRgb(0xC8, 0x25, 0x1C));
            b.Foreground = Brushes.White;
            b.BorderBrush = new SolidColorBrush(Color.FromRgb(0xC8, 0x25, 0x1C));
        }
        else if (a.Visual == "danger")
        {
            b.Background = new SolidColorBrush(Color.FromRgb(0xF5, 0xEE, 0xE0));
            b.Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0x25, 0x1C));
            b.BorderBrush = new SolidColorBrush(Color.FromRgb(0xC8, 0x25, 0x1C));
        }
        else
        {
            b.Background = new SolidColorBrush(Color.FromRgb(0xF5, 0xEE, 0xE0));
            b.Foreground = new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F));
            b.BorderBrush = new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F));
        }
        // 透明顶层窗口下 Button.Foreground 不一定传给模板里的 ContentPresenter（实测文字发白）；
        // 直接给内容 TextBlock 上色，保证所有按钮文字对比度。
        b.Content = new TextBlock
        {
            Text = a.Label,
            Foreground = b.Foreground,
            FontFamily = new FontFamily("Microsoft YaHei"),
            FontSize = 12,
            FontWeight = FontWeights.Bold,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center
        };
        b.Click += async (_, _) =>
        {
            if (a.Execute is null) return;
            try
            {
                if (!string.IsNullOrWhiteSpace(a.Confirm) &&
                    !await ShowConfirmAsync(a.Confirm, a.Label)) return;
                await a.Execute();
                if (!string.IsNullOrWhiteSpace(a.Toast)) ShowToast(a.Toast!);
                RefreshActions();
                RefreshState();
            }
            catch (Exception ex) { ShowToast("操作失败：" + ex.Message, true); }
        };
        return b;
    }

    private void RefreshState()
    {
        try { StateSummaryText.Text = _stateSummary() ?? ""; } catch { StateSummaryText.Text = ""; }
        try { StateDetailsText.Text = _stateDetails() ?? ""; } catch { StateDetailsText.Text = ""; }
        try { LogBox.Text = _logProvider() ?? ""; LogBox.ScrollToEnd(); } catch { }
    }

    // ── P1-1：MV/MZ 实时地图画布（04D 的 MVP；04E 弹出小地图后续） ──
    private void BuildMapControls()
    {
        if (MapControlsHost.Children.Count > 0) return;
        MapControlsHost.Children.Add(MakeMapButton("−", () => ZoomMap(1 / 1.25)));
        MapControlsHost.Children.Add(MakeMapButton("＋", () => ZoomMap(1.25)));
        _mapZoomLabel = new TextBlock
        {
            Text = $"{_mapZoom * 100:0}%", FontFamily = new FontFamily("Consolas"), FontSize = 11, FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F)), VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2, 0, 10, 6)
        };
        MapControlsHost.Children.Add(_mapZoomLabel);
        _mapFollowCheck = MakeMapCheck("跟随玩家", _mapFollow, v => { _mapFollow = v; SaveUiPrefs(); RefreshMap(); });
        MapControlsHost.Children.Add(_mapFollowCheck);
        MapControlsHost.Children.Add(MakeMapCheck("不可通行", _mapShowImpassable, v =>
        {
            _mapShowImpassable = v;
            _mapSig = "";
            SaveUiPrefs();
            RefreshMap();
        }));
        MapControlsHost.Children.Add(MakeMapCheck("隐藏路径（估算）", _mapShowHidden, v =>
        {
            _mapShowHidden = v;
            SaveUiPrefs();
            RefreshMap();
        }));
        _mapTeleportButton = MakeMapButton("传送到目标", () => _ = TeleportSelectedAsync(), primary: true);
        _mapTeleportButton.IsEnabled = false;
        MapControlsHost.Children.Add(_mapTeleportButton);
        MapControlsHost.Children.Add(MakeMapButton("弹出小地图", ToggleMapPopup));
        foreach (var cat in RuntimeMapClassifier.Categories)
        {
            var b = MakeFilterChip(cat);
            var capture = cat;
            b.Click += (_, _) => SetMapFilter(capture);
            MapFilterHost.Children.Add(b);
        }
        ApplyMapFilterStyles();
        MapTargetText.Text = "点击地图选格，再点「传送到 (x, y)」；仅经 reserveTransfer，不写游戏文件。";
    }

    private Button MakeFilterChip(string category)
    {
        var text = category == "全部" ? "全部" : category;
        var b = new Button
        {
            Tag = category,
            Style = (Style)FindResource("FlatButton"),
            Margin = new Thickness(0, 0, 4, 4),
            Padding = new Thickness(6, 2, 6, 2),
            Content = new TextBlock
            {
                Text = text, FontFamily = new FontFamily("Microsoft YaHei"), FontSize = 10.5, FontWeight = FontWeights.Bold
            }
        };
        return b;
    }

    private void SetMapFilter(string category)
    {
        if (_mapEventFilter == category) return;
        _mapEventFilter = category;
        _mapSelectedEventId = -1;
        _mapEventSig = "";
        ApplyMapFilterStyles();
        if (_lastMap is { HasMap: true } snap) UpdateMapEventList(snap);
    }

    private void ApplyMapFilterStyles()
    {
        var red = new SolidColorBrush(Color.FromRgb(0xC8, 0x25, 0x1C));
        var paper = new SolidColorBrush(Color.FromRgb(0xF5, 0xEE, 0xE0));
        var ink = new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F));
        foreach (var child in MapFilterHost.Children)
        {
            if (child is not Button b) continue;
            var active = string.Equals(b.Tag as string, _mapEventFilter, StringComparison.Ordinal);
            b.Background = active ? red : paper;
            b.BorderBrush = active ? red : ink;
            b.Foreground = active ? Brushes.White : ink;
            if (b.Content is TextBlock tb) tb.Foreground = active ? Brushes.White : ink;
        }
    }

    private void UpdateMapEventList(RuntimeMapSnapshot snap)
    {
        var sig = snap.MapId + "|" + snap.Name + "|" + _mapEventFilter + "|" + _mapSelectedEventId + "|" +
                  string.Join(";", snap.Events.Select(e => e.Id + "@" + e.X + "," + e.Y + ":" + e.Name));
        if (sig == _mapEventSig) return;
        _mapEventSig = sig;
        MapEventListHost.Children.Clear();
        var filtered = snap.Events.Where(e => RuntimeMapClassifier.Matches(e, _mapEventFilter)).ToList();
        if (filtered.Count == 0)
        {
            MapEventListHost.Children.Add(new TextBlock
            {
                Text = snap.Events.Count == 0 ? "当前地图没有事件。" : "此筛选没有事件（事件类型按名称估算）。",
                FontFamily = new FontFamily("Microsoft YaHei"), FontSize = 10.5,
                Foreground = new SolidColorBrush(Color.FromRgb(0x6E, 0x67, 0x58)), Margin = new Thickness(4, 4, 4, 4),
                TextWrapping = TextWrapping.Wrap
            });
        }
        foreach (var ev in filtered.Take(60))
        {
            var name = string.IsNullOrWhiteSpace(ev.Name) ? "(未命名)" : ev.Name;
            var label = $"#{ev.Id:D3} {name} ({ev.X},{ev.Y})";
            var b = new Button
            {
                Style = (Style)FindResource("FlatButton"),
                Width = 168, Height = 26, Margin = new Thickness(0, 0, 4, 4), Padding = new Thickness(2, 1, 2, 1),
                Background = new SolidColorBrush(Color.FromRgb(0xF5, 0xEE, 0xE0)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F)),
                Content = new TextBlock
                {
                    Text = label.Length > 25 ? label[..25] + "…" : label,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F)),
                    FontFamily = new FontFamily("Microsoft YaHei"), FontSize = 10.5,
                    TextTrimming = TextTrimming.CharacterEllipsis
                },
                ToolTip = $"{label} · {RuntimeMapClassifier.Classify(ev)}（按名称估算）"
            };
            var capture = ev;
            b.Click += (_, _) => SelectMapEvent(snap, capture);
            MapEventListHost.Children.Add(b);
        }
        UpdateMapEventDetail(snap);
    }

    private void SelectMapEvent(RuntimeMapSnapshot snap, RuntimeMapEvent ev)
    {
        _mapSelectedEventId = ev.Id;
        _mapTargetX = ev.X;
        _mapTargetY = ev.Y;
        UpdateMapMarkers(snap);
        UpdateMapTarget(snap);
        UpdateMapEventDetail(snap);
        // 详情卡位于面板折叠线下方，选中事件后自动滚动到可见位置（不改详情数据，只改善可见性）。
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try { MapEventDetailCard.BringIntoView(); } catch { }
        }), System.Windows.Threading.DispatcherPriority.Background);
        _mapEventSig = "";
    }

    private void UpdateMapEventDetail(RuntimeMapSnapshot snap)
    {
        var ev = _mapSelectedEventId >= 0 ? snap.Events.FirstOrDefault(e => e.Id == _mapSelectedEventId) : null;
        if (ev is null)
        {
            MapEventDetailText.Text = "选择一个事件查看详情（事件类型按名称估算，不代表官方分类）。";
            return;
        }
        var cat = RuntimeMapClassifier.Classify(ev);
        var pass = snap.IsPassable(ev.X, ev.Y) ? "可通行" : "不可通行";
        var pageText = ev.Pages > 0
            ? $"当前页 {(ev.PageIndex >= 0 ? (ev.PageIndex + 1).ToString() : "?")} / {ev.Pages}"
            : "当前页未采集";
        var triggerText = ev.Trigger >= 0 ? ev.TriggerLabel : "未知";
        var canText = ev.Pages > 0 ? (ev.CanTrigger ? "可触发 ✓" : "当前不可触发") : "可触发未知";
        var cond = string.IsNullOrEmpty(ev.Conditions) ? "未采集" : ev.Conditions;
        MapEventDetailText.Text =
            $"EVENT #{ev.Id:D3} · {(string.IsNullOrWhiteSpace(ev.Name) ? "(未命名)" : ev.Name)}\n" +
            $"类型（按名称估算）：{cat} · 坐标 ({ev.X}, {ev.Y}) · {pass}\n" +
            $"页面：{pageText} · 触发：{triggerText} · {canText}\n" +
            $"出现条件：{cond}\n" +
            $"地图：{snap.Name} · 事件总数 {snap.Events.Count} · 已高亮目标框";
    }

    private void ToggleMapPopup()
    {
        if (_mapPopup is not null)
        {
            try { _mapPopup.Close(); } catch { }
            _mapPopup = null;
            return;
        }
        if (_mapProvider is null) return;
        _mapPopup = new MapPopupWindow(_anchor.OwnerWindow ?? this, _mapProvider, _mapShowImpassable, _mapFollow);
        _mapPopup.Closed += (_, _) => _mapPopup = null;
        _mapPopup.Show();
    }

    private Button MakeMapButton(string text, Action onClick, bool primary = false)
    {
        var fg = primary ? Brushes.White : new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F));
        var bg = primary ? new SolidColorBrush(Color.FromRgb(0xC8, 0x25, 0x1C)) : new SolidColorBrush(Color.FromRgb(0xF5, 0xEE, 0xE0));
        var b = new Button
        {
            Style = (Style)FindResource("FlatButton"),
            Margin = new Thickness(0, 0, 6, 6),
            Padding = new Thickness(7, 2, 7, 2),
            Background = bg,
            BorderBrush = primary ? bg : new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F)),
            Foreground = fg,
            Content = new TextBlock
            {
                Text = text, Foreground = fg, FontFamily = new FontFamily("Microsoft YaHei"), FontSize = 10.5,
                FontWeight = FontWeights.Bold
            }
        };
        b.Click += (_, _) => onClick();
        return b;
    }

    private CheckBox MakeMapCheck(string text, bool initial, Action<bool> changed)
    {
        var fg = new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F));
        var cb = new CheckBox
        {
            IsChecked = initial,
            Margin = new Thickness(0, 0, 10, 6),
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = new TextBlock { Text = text, Foreground = fg, FontFamily = new FontFamily("Microsoft YaHei"), FontSize = 10.5 }
        };
        cb.Checked += (_, _) => changed(true);
        cb.Unchecked += (_, _) => changed(false);
        return cb;
    }

    private void ZoomMap(double factor)
    {
        _mapZoom = Math.Clamp(_mapZoom * factor, 0.5, 3.0);
        SaveUiPrefs();
        RefreshMap();
    }

    /// <summary>P1-4：按游戏持久化悬浮面板 UI 偏好（上次 tab、地图缩放/跟随/不可通行/隐藏路径）。</summary>
    private void SaveUiPrefs()
    {
        if (string.IsNullOrEmpty(_gameId)) return;
        try
        {
            _uiPrefs.LastTab = _activeTab;
            _uiPrefs.MapZoom = _mapZoom;
            _uiPrefs.MapFollow = _mapFollow;
            _uiPrefs.MapShowImpassable = _mapShowImpassable;
            _uiPrefs.MapShowHidden = _mapShowHidden;
            _settings.HostOverlayPrefsByGame ??= new();
            _settings.HostOverlayPrefsByGame[_gameId] = _uiPrefs;
            PatchSavedSettings(latest =>
            {
                latest.HostOverlayPrefsByGame ??= new();
                if (!latest.HostOverlayPrefsByGame.TryGetValue(_gameId, out var saved) || saved is null)
                {
                    saved = new HostOverlayPrefs();
                    latest.HostOverlayPrefsByGame[_gameId] = saved;
                }
                // 只回写本覆盖层负责的 UI 字段，保留运行时宿主刚保存的游戏变速偏好。
                saved.LastTab = _uiPrefs.LastTab;
                saved.MapZoom = _uiPrefs.MapZoom;
                saved.MapFollow = _uiPrefs.MapFollow;
                saved.MapShowImpassable = _uiPrefs.MapShowImpassable;
                saved.MapShowHidden = _uiPrefs.MapShowHidden;
                _uiPrefs.GameSpeed = saved.GameSpeed;
            });
        }
        catch { }
    }

    private void RefreshMap()
    {
        if (_mapProvider is null) return;
        RuntimeMapSnapshot? snap;
        try { snap = _mapProvider(); } catch { return; }
        if (snap is null) { MapStatusText.Text = "实时地图：读取中…"; return; }
        _lastMap = snap;
        if (Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_SELECT_EVENT") == "1"
            && _mapSelectedEventId < 0 && snap.HasMap && snap.Events.Count > 0)
        {
            _mapSelectedEventId = snap.Events[0].Id;
            _mapTargetX = snap.Events[0].X;
            _mapTargetY = snap.Events[0].Y;
        }
        if (!snap.HasMap)
        {
            MapImage.Source = null;
            MapMarkers.Children.Clear();
            MapCanvas.Width = 0; MapCanvas.Height = 0;
            MapStatusText.Text = snap.Waiting ? "等待进入地图（标题/战斗无地图）"
                : (snap.Ok ? "地图数据为空" : "实时地图不可用：" + snap.Error);
            MapTargetText.Text = snap.Waiting ? "进入地图后可查看并点格传送。" : "";
            _mapSig = "";
            _mapTargetX = _mapTargetY = -1;
            _mapSelectedEventId = -1;
            _mapEventSig = "";
            MapEventListHost.Children.Clear();
            MapEventDetailText.Text = "进入地图后显示事件列表与详情。";
            if (_mapTeleportButton is not null)
            {
                _mapTeleportButton.IsEnabled = false;
                SetMapButtonText(_mapTeleportButton, "传送到目标");
            }
            return;
        }
        MapStatusText.Text = $"{snap.Name} · {snap.Width}×{snap.Height} · 事件 {snap.Events.Count} · 玩家 ({snap.PlayerX}, {snap.PlayerY})";
        var sig = $"{snap.MapId}|{snap.Width}x{snap.Height}|{_mapZoom:F2}|{(_mapShowImpassable ? 1 : 0)}";
        if (sig != _mapSig)
        {
            BuildMapImage(snap);
            _mapSig = sig;
            _mapTargetX = _mapTargetY = -1;
        }
        UpdateMapMarkers(snap);
        UpdateMapTarget(snap);
        UpdateMapEventList(snap);
        if (_mapFollow) ScrollMapToPlayer(snap);
    }

    private void BuildMapImage(RuntimeMapSnapshot snap)
    {
        var w = snap.Width;
        var h = snap.Height;
        var baseCell = Math.Min(36.0, Math.Min(MapViewW / w, MapViewH / h));
        if (baseCell <= 0) baseCell = 1;
        _mapCellSize = Math.Max(0.5, baseCell * _mapZoom);
        var cw = w * _mapCellSize;
        var ch = h * _mapCellSize;
        MapCanvas.Width = cw; MapCanvas.Height = ch;
        MapMarkers.Width = cw; MapMarkers.Height = ch;

        var dg = new DrawingGroup();
        var paper = new SolidColorBrush(Color.FromRgb(0xE4, 0xD8, 0xBF));
        var ink = new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F));
        dg.Children.Add(new GeometryDrawing(paper, null, new RectangleGeometry(new Rect(0, 0, cw, ch))));
        if (_mapShowImpassable)
        {
            var geo = new GeometryGroup { FillRule = FillRule.Nonzero };
            for (var y = 0; y < h; y++)
            {
                var x = 0;
                while (x < w)
                {
                    if (snap.Cells[y * w + x] != '0') { x++; continue; }
                    var start = x;
                    while (x < w && snap.Cells[y * w + x] == '0') x++;
                    geo.Children.Add(new RectangleGeometry(new Rect(start * _mapCellSize, y * _mapCellSize, (x - start) * _mapCellSize, _mapCellSize)));
                }
            }
            dg.Children.Add(new GeometryDrawing(ink, null, geo));
        }
        var img = new DrawingImage(dg);
        img.Freeze();
        MapImage.Source = img;
        MapImage.Width = cw; MapImage.Height = ch;
        if (_mapZoomLabel is not null) _mapZoomLabel.Text = $"{_mapZoom * 100:0}%";
    }

    private void UpdateMapMarkers(RuntimeMapSnapshot snap)
    {
        if (!snap.HasMap || _mapCellSize <= 0) return;
        MapMarkers.Children.Clear();
        var cs = _mapCellSize;
        var ochre = new SolidColorBrush(Color.FromRgb(0xD8, 0xA0, 0x3A));
        var ink = new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F));
        var red = new SolidColorBrush(Color.FromRgb(0xC8, 0x25, 0x1C));
        if (_mapShowHidden)
        {
            var hidden = RuntimeMapAnalysis.FindHiddenPathCandidates(snap);
            foreach (var idx in hidden)
            {
                var hx = idx % snap.Width;
                var hy = idx / snap.Width;
                var fr = new System.Windows.Shapes.Rectangle
                {
                    Width = Math.Max(2, cs), Height = Math.Max(2, cs), Stroke = ochre, StrokeThickness = 1.5,
                    StrokeDashArray = new DoubleCollection { 2.2, 1.8 }, Fill = Brushes.Transparent
                };
                Canvas.SetLeft(fr, hx * cs + 0.5);
                Canvas.SetTop(fr, hy * cs + 0.5);
                MapMarkers.Children.Add(fr);
            }
        }
        foreach (var ev in snap.Events)
        {
            if (ev.X < 0 || ev.Y < 0 || ev.X >= snap.Width || ev.Y >= snap.Height) continue;
            var sz = Math.Max(3.5, cs * 0.55);
            var sq = new System.Windows.Shapes.Rectangle
            {
                Width = sz, Height = sz, Fill = ochre, Stroke = ink, StrokeThickness = 1.2
            };
            Canvas.SetLeft(sq, ev.X * cs + (cs - sz) / 2);
            Canvas.SetTop(sq, ev.Y * cs + (cs - sz) / 2);
            MapMarkers.Children.Add(sq);
        }
        // 玩家：红色三角（按朝向旋转；2下 4左 6右 8上）
        var r = Math.Max(4.5, cs * 0.48);
        var cx = (snap.PlayerX + 0.5) * cs;
        var cy = (snap.PlayerY + 0.5) * cs;
        var polygon = new System.Windows.Shapes.Polygon { Fill = red, Stroke = ink, StrokeThickness = 1.2 };
        var d = snap.PlayerDirection;
        double[] pts;
        if (d == 2) pts = new[] { 0.0, r, -0.8 * r, -0.7 * r, 0.8 * r, -0.7 * r };
        else if (d == 4) pts = new[] { -r, 0.0, 0.7 * r, -0.8 * r, 0.7 * r, 0.8 * r };
        else if (d == 6) pts = new[] { r, 0.0, -0.7 * r, -0.8 * r, -0.7 * r, 0.8 * r };
        else pts = new[] { 0.0, -r, -0.8 * r, 0.7 * r, 0.8 * r, 0.7 * r };
        for (var i = 0; i < pts.Length; i += 2) polygon.Points.Add(new Point(cx + pts[i], cy + pts[i + 1]));
        MapMarkers.Children.Add(polygon);

        if (_mapTargetX >= 0 && _mapTargetX < snap.Width && _mapTargetY >= 0 && _mapTargetY < snap.Height)
        {
            var frame = new System.Windows.Shapes.Rectangle
            {
                Width = Math.Max(2, cs), Height = Math.Max(2, cs), Stroke = red, StrokeThickness = 2.5, Fill = Brushes.Transparent
            };
            Canvas.SetLeft(frame, _mapTargetX * cs);
            Canvas.SetTop(frame, _mapTargetY * cs);
            MapMarkers.Children.Add(frame);
        }
    }

    private void UpdateMapTarget(RuntimeMapSnapshot snap)
    {
        if (_mapTeleportButton is null) return;
        if (_mapTargetX < 0 || _mapTargetY < 0 || !snap.HasMap)
        {
            _mapTeleportButton.IsEnabled = false;
            SetMapButtonText(_mapTeleportButton, "传送到目标");
            return;
        }
        var pass = snap.IsPassable(_mapTargetX, _mapTargetY);
        MapTargetText.Text = $"目标 ({_mapTargetX}, {_mapTargetY}) · {(pass ? "可通行" : "不可通行")} · 点击地图选格";
        _mapTeleportButton.IsEnabled = _mapTeleport is not null;
        SetMapButtonText(_mapTeleportButton, $"传送到 ({_mapTargetX}, {_mapTargetY})");
    }

    private static void SetMapButtonText(Button b, string text)
    {
        if (b.Content is TextBlock tb) tb.Text = text; else b.Content = text;
    }

    // 地图：左键拖拽平移；没拖动（位移 ≤4px）则视为点格选目标。
    private void OnMapCanvasMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || _lastMap is not { HasMap: true } || _mapCellSize <= 0) return;
        _mapPanning = true;
        _mapPanMoved = false;
        _mapPanStart = e.GetPosition(MapScroll);
        _mapPanStartH = MapScroll.HorizontalOffset;
        _mapPanStartV = MapScroll.VerticalOffset;
        MapCanvas.CaptureMouse();
        e.Handled = true;
    }

    private void OnMapCanvasMouseMove(object sender, MouseEventArgs e)
    {
        if (!_mapPanning) return;
        var p = e.GetPosition(MapScroll);
        var dx = p.X - _mapPanStart.X;
        var dy = p.Y - _mapPanStart.Y;
        if (!_mapPanMoved && (Math.Abs(dx) > 4 || Math.Abs(dy) > 4)) _mapPanMoved = true;
        if (!_mapPanMoved) return;
        MapScroll.ScrollToHorizontalOffset(_mapPanStartH - dx);
        MapScroll.ScrollToVerticalOffset(_mapPanStartV - dy);
    }

    private void OnMapCanvasMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_mapPanning) return;
        _mapPanning = false;
        MapCanvas.ReleaseMouseCapture();
        if (_mapPanMoved)
        {
            // 手动平移即退出“跟随玩家”，避免下一 tick 把视口拉回玩家。
            if (_mapFollowCheck is not null) _mapFollowCheck.IsChecked = false;
            _mapFollow = false;
        }
        else if (_lastMap is { HasMap: true } snap)
        {
            var p = e.GetPosition(MapCanvas);
            var x = (int)Math.Floor(p.X / _mapCellSize);
            var y = (int)Math.Floor(p.Y / _mapCellSize);
            if (x >= 0 && y >= 0 && x < snap.Width && y < snap.Height)
            {
                _mapTargetX = x;
                _mapTargetY = y;
                UpdateMapMarkers(snap);
                UpdateMapTarget(snap);
            }
        }
        e.Handled = true;
    }

    private void ScrollMapToPlayer(RuntimeMapSnapshot snap)
    {
        if (!snap.HasMap || _mapCellSize <= 0) return;
        var px = (snap.PlayerX + 0.5) * _mapCellSize;
        var py = (snap.PlayerY + 0.5) * _mapCellSize;
        var maxX = Math.Max(0, MapCanvas.Width - MapViewW);
        var maxY = Math.Max(0, MapCanvas.Height - MapViewH);
        MapScroll.ScrollToHorizontalOffset(Math.Max(0, Math.Min(maxX, px - MapViewW / 2)));
        MapScroll.ScrollToVerticalOffset(Math.Max(0, Math.Min(maxY, py - MapViewH / 2)));
    }

    private async Task TeleportSelectedAsync()
    {
        if (_mapTeleport is null || _lastMap is not { HasMap: true }) return;
        if (_mapTargetX < 0 || _mapTargetY < 0) return;
        var x = _mapTargetX;
        var y = _mapTargetY;
        try
        {
            var (ok, msg) = await _mapTeleport(x, y);
            ShowToast(ok ? $"已请求传送到 ({x}, {y})" : "传送失败：" + msg, !ok);
        }
        catch (Exception ex) { ShowToast("传送失败：" + ex.Message, true); }
    }

    // ── P1-4 / 04H：修改器补全（第一批：等级/经验、游戏变速、战斗失败）──
    private void BuildModifierUi()
    {
        if (ModifierHost.Children.Count > 0) return;
        ModifierHost.Children.Add(new TextBlock
        {
            Text = "QUICK MODIFIER · 快速修改", FontFamily = new FontFamily("Consolas"), FontSize = 10.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0x25, 0x1C))
        });
        _modifierInfoText = new TextBlock
        {
            Text = "读取等级/经验/变速…", FontFamily = new FontFamily("Microsoft YaHei"), FontSize = 10.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0x6E, 0x67, 0x58)), TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 4)
        };
        ModifierHost.Children.Add(_modifierInfoText);
        var row = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
        ModifierHost.Children.Add(row);
        row.Children.Add(MakeMapButton("一键满级", () => _ = RunModifierActionAsync(MvMzModifier.ActionMaxLevel), primary: true));
        row.Children.Add(MakeMapButton("经验 +1000", () => _ = RunModifierActionAsync(MvMzModifier.ActionExp1000)));
        row.Children.Add(MakeMapButton("游戏变速 0.5×", () => _ = RunModifierActionAsync("speed:0.5")));
        row.Children.Add(MakeMapButton("1×", () => _ = RunModifierActionAsync("speed:1")));
        row.Children.Add(MakeMapButton("2×", () => _ = RunModifierActionAsync("speed:2")));
        row.Children.Add(MakeMapButton("4×", () => _ = RunModifierActionAsync("speed:4")));
        row.Children.Add(MakeMapButton("战斗失败", () => _ = RunModifierActionAsync(MvMzModifier.ActionBattleDefeat)));
        var presetRow = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 0) };
        ModifierHost.Children.Add(presetRow);
        presetRow.Children.Add(MakeMapButton("金币 + 满血", () => _ = RunModifierActionAsync(MvMzModifier.ActionPresetGold)));
        presetRow.Children.Add(MakeMapButton("全开", () => _ = RunModifierActionAsync(MvMzModifier.ActionPresetAllOn)));
        presetRow.Children.Add(MakeMapButton("我的日常★", () => _ = RunModifierActionAsync(MvMzModifier.ActionPresetDaily)));
        presetRow.Children.Add(MakeMapButton("+ 新建", () => _ = RunModifierActionAsync(MvMzModifier.ActionPresetSaveDaily)));
        var advancedRow = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 0) };
        ModifierHost.Children.Add(advancedRow);
        advancedRow.Children.Add(MakeMapButton("切换全部独立开关", () => _ = RunModifierActionAsync(MvMzModifier.ActionToggleSelfSwitches)));
        advancedRow.Children.Add(MakeMapButton("全部关闭", () => _ = RunModifierActionAsync(MvMzModifier.ActionAllOff)));
        advancedRow.Children.Add(MakeMapButton("全部恢复默认", () => _ = RunModifierActionAsync(MvMzModifier.ActionRestoreDefault)));
    }

    private async Task RunModifierActionAsync(string action)
    {
        if (_modifierExecute is null) return;
        try
        {
            var (ok, msg) = await _modifierExecute(action);
            ShowToast(msg, !ok);
            await RefreshModifierStateAsync();
            RefreshActions();
        }
        catch (Exception ex) { ShowToast("修改器操作失败：" + ex.Message, true); }
    }

    private async Task RefreshModifierStateAsync()
    {
        if (_modifierState is null || _modifierInfoText is null || _modifierStateBusy) return;
        _modifierStateBusy = true;
        try
        {
            var st = await _modifierState();
            if (st is null || !st.Ok)
            {
                _modifierInfoText.Text = "修改器状态不可用：" + (st?.Error ?? "未知");
                return;
            }
            var actor = st.HasActor
                ? $"{st.ActorName} Lv.{st.Level} · EXP {st.Exp:N0} / MAX {st.MaxLevel}"
                : "当前没有可修改角色（先进入游戏/队伍）";
            _modifierInfoText.Text = $"{actor} · 游戏变速 ×{st.GameSpeed:0.##} · {(st.InBattle ? "战斗中" : "非战斗")} · 已修改 {st.ModifiedCount} 项";
        }
        catch { }
        finally { _modifierStateBusy = false; }
    }

    // ── 全局快捷键（Alt+G 等可配置） ──
    private void RegisterGlobalHotkey()
    {
        try
        {
            var hk = (_settings.HostOverlayHotkey ?? "").Trim();
            if (hk.Length == 0 || hk == "无")
            {
                _hintText = "未注册全局快捷键；点击悬浮按钮开合面板。";
                return;
            }
            if (string.Equals(hk, _settings.CheatHotkey, StringComparison.OrdinalIgnoreCase))
            {
                _hintText = $"{hk} 已被游戏内作弊热键占用，悬浮热键未注册；仍可点击按钮开合面板。";
                return;
            }
            uint mods = 0, vk = 0;
            var parts = hk.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0) return;
            foreach (var part in parts.Take(parts.Length - 1))
            {
                if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase)) mods |= 1;
                else if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || part.Equals("Control", StringComparison.OrdinalIgnoreCase)) mods |= 2;
                else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase)) mods |= 4;
                else return;
            }
            var last = parts[^1].ToUpperInvariant();
            if (last.Length == 1) vk = last[0];
            else if (last.StartsWith("F") && int.TryParse(last[1..], out var fn) && fn is >= 1 and <= 12) vk = (uint)(0x70 + fn - 1);
            else return;
            var handle = new WindowInteropHelper(this).Handle;
            _hwndSource = HwndSource.FromHwnd(handle);
            _hwndSource?.AddHook(WndProc);
            if (handle == IntPtr.Zero) return;
            _hotkeyHwnd = handle;
            _hotkeyRegistered = RegisterHotKey(handle, HotkeyId, mods | 0x400, vk);
            _hintText = _hotkeyRegistered
                ? $"{hk} 开合面板 · 拖动按钮可移动 · Esc 关闭"
                : $"{hk} 全局热键注册失败（可能被其他程序占用）；仍可点击按钮开合面板。";
        }
        catch { _hotkeyRegistered = false; }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            TogglePanel();
        }
        return IntPtr.Zero;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }
}
