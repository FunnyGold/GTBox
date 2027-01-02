using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Runtime;
using GTBox.Core.Storage;

namespace GTBox.App;

/// <summary>
/// 从零新前端运行时覆盖层：独立顶层小窗，不读取已删除的旧 HostOverlayWindow 视觉树。
/// 收起态为红色 GT 按钮（拖动/吸附/设置读取）；展开新构成主义面板，运行/状态/修改/日志/地图页均从宿主回调实时取数。
/// 已接 MV/MZ 快速修改器、地图网格+事件筛选+传送、04E 小地图、04K 引导；小地图缩放等高级细节仍待后续。
/// </summary>
public sealed class ConstructivistHostOverlayWindow : Window
{
    private static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F));
    private static readonly Brush Paper = new SolidColorBrush(Color.FromRgb(0xEF, 0xE6, 0xD4));
    private static readonly Brush Card = new SolidColorBrush(Color.FromRgb(0xF5, 0xEE, 0xE0));
    private static readonly Brush Signal = new SolidColorBrush(Color.FromRgb(0xC8, 0x25, 0x1C));
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x6E, 0x67, 0x58));
    private static readonly Brush Green = new SolidColorBrush(Color.FromRgb(0x35, 0x58, 0x3F));
    private static readonly FontFamily HeadingFont = new FontFamily("Arial Black, Microsoft YaHei");
    private static readonly FontFamily MonoFont = new FontFamily("Consolas");

    private readonly IHostOverlayAnchor _anchor;
    private readonly string _gameId;
    private readonly string _gameTitle;
    private string _engineLabel;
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
    private readonly bool _rgssModifier;
    private readonly bool _rgssG1;
    private bool _lastModifierOk;

    private readonly Border _floatButton;
    private readonly Border _panel;
    private readonly Border _toast;
    private readonly Border _guide;
    private readonly TextBlock _toastText;
    private readonly TextBlock _titleText;
    private readonly TextBlock _engineText;
    private readonly TextBlock _stateText;
    private readonly TextBlock _cheatText;
    private readonly TextBlock _logText;
    private readonly TextBlock _mapText;
    private readonly TextBlock _mapEventsText;
    private readonly StackPanel _mapEventFilterRow;
    private readonly Canvas _mapCanvas;
    private readonly Border _mapFrame;
    private string _mapSig = "";
    private RuntimeMapSnapshot? _lastMapSnap;
    private int _mapEventFilter;
    private int? _selectedMapEventId;
    private double _mapCellSize = 1;
    private int _mapDrawWidth;
    private int _mapDrawHeight;
    private readonly TextBox _mapXBox;
    private readonly TextBox _mapYBox;
    private readonly TextBlock _modifierInfoText;
    private readonly WrapPanel _modifierButtons;
    private readonly WrapPanel _runActions;
    private readonly WrapPanel _stateActions;
    private readonly WrapPanel _cheatActions;
    private readonly StackPanel _tabsPanel;
    private readonly Dictionary<string, (Border Border, TextBlock Text)> _tabs = new();
    private readonly Dictionary<string, FrameworkElement> _hosts = new();
    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private bool _panelOpen;
    private string _activeTab = "run";
    private bool _buttonDragging;
    private bool _buttonDragMoved;
    private Point _buttonDragCursorStart;
    private Point _buttonDragWindowStart;
    private readonly Grid _root;
    private readonly AppSettings _settings = new();
    private readonly DispatcherTimer _fadeTimer = new() { Interval = TimeSpan.FromMilliseconds(1500) };
    private double _buttonOpacity = 0.75;
    private bool _autoFade = true;
    private bool _hideButton;
    private double _buttonWidth = 64;
    private double _buttonHeight = 44;
    private bool _hasCustomButtonPos;
    private double _customButtonRelX;
    private double _customButtonRelY;
    private uint _hotkeyMods;
    private uint _hotkeyVk;
    private string _hotkeyLabel = "";
    private bool _hotkeyRegistered;
    private bool _modifierStateRunning;
    private bool _modifierBusy;
    private bool _guideOpen;
    private bool _guideShownThisProcess;
    private ConstructivistMiniMapWindow? _miniMapWindow;
    private HwndSource? _hwndSource;
    private readonly bool _externalTopmost;
    private DispatcherTimer? _topmostTimer;
    private const int OverlayHotkeyId = 0x4755;
    private const int WmHotkey = 0x0312;

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, int fsModifiers, int vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr value);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int value);
    private static IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr value) =>
        IntPtr.Size == 8 ? SetWindowLongPtr64(hWnd, nIndex, value) : new IntPtr(SetWindowLong32(hWnd, nIndex, value.ToInt32()));
    private static readonly IntPtr HwndTopmost = new(-1);

    /// <summary>Round108：外部悬浮按钮始终置顶（不设Owner、不抢焦点/不激活游戏；SetWindowPos TOPMOST+NOACTIVATE）。</summary>
    private void EnsureExternalTopmost()
    {
        if (!_externalTopmost || !IsLoaded) return;
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            if (!Topmost) Topmost = true;
            // WPF/ShowInTaskbar=false 可能给顶层弹窗挂隐式 owner（GWLP_HWNDPARENT）；外部 topmost 覆盖层显式脱离 owner。
            SetWindowLongPtr(hwnd, -8, IntPtr.Zero);
            // SWP_NOSIZE|SWP_NOMOVE|SWP_NOACTIVATE|SWP_SHOWWINDOW
            SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0040);
        }
        catch { }
    }

    public bool IsPanelOpen => _panelOpen;
    public string GameTitle => _gameTitle;
    public string EngineLabel => _engineLabel;

    /// <summary>Round62：最小动态更新头图引擎/模式说明（失败时首屏直显失败提示；不影响其它布局/标题/调用）。</summary>
    public void SetEngineLabel(string? label)
    {
        try
        {
            var text = string.IsNullOrWhiteSpace(label) ? "" : label.Trim();
            _engineLabel = text;
            if (_engineText.Dispatcher.CheckAccess()) _engineText.Text = text;
            else _engineText.Dispatcher.BeginInvoke(new Action(() => { try { _engineText.Text = text; } catch { } }));
        }
        catch { }
    }

    public ConstructivistHostOverlayWindow(Window host, FrameworkElement hostArea, string gameId, string gameTitle, string engineLabel,
        Func<IReadOnlyList<HostOverlayAction>> actionsProvider,
        Func<string> stateSummary, Func<string> stateDetails, Func<string> logProvider,
        Func<string> diagnosticsProvider, Func<string> cheatTextProvider,
        Func<RuntimeMapSnapshot?>? mapProvider = null, Func<int, int, Task<(bool ok, string msg)>>? mapTeleport = null,
        Func<string, Task<(bool ok, string msg)>>? modifierExecute = null, Func<Task<RuntimeModifierState?>>? modifierState = null,
        bool rgssModifier = false, bool rgssG1 = false)
        : this(new WpfHostAnchor(host, hostArea), gameId, gameTitle, engineLabel,
            actionsProvider, stateSummary, stateDetails, logProvider, diagnosticsProvider, cheatTextProvider,
            mapProvider, mapTeleport, modifierExecute, modifierState, rgssModifier, rgssG1)
    {
    }

    public ConstructivistHostOverlayWindow(IHostOverlayAnchor anchor, string gameId, string gameTitle, string engineLabel,
        Func<IReadOnlyList<HostOverlayAction>> actionsProvider,
        Func<string> stateSummary, Func<string> stateDetails, Func<string> logProvider,
        Func<string> diagnosticsProvider, Func<string> cheatTextProvider,
        Func<RuntimeMapSnapshot?>? mapProvider = null, Func<int, int, Task<(bool ok, string msg)>>? mapTeleport = null,
        Func<string, Task<(bool ok, string msg)>>? modifierExecute = null, Func<Task<RuntimeModifierState?>>? modifierState = null,
        bool rgssModifier = false, bool rgssG1 = false)
    {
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
        _rgssModifier = rgssModifier;
        _rgssG1 = rgssG1;

        Title = "GTBox 覆盖层";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        _externalTopmost = anchor.UseExternalTopmost;
        Topmost = _externalTopmost;
        FontFamily = new FontFamily("Microsoft YaHei");
        Width = 66;
        Height = 46;

        _titleText = new TextBlock { Text = gameTitle, Foreground = Brushes.White, FontFamily = HeadingFont, FontWeight = FontWeights.Bold, FontSize = 15, TextTrimming = TextTrimming.CharacterEllipsis };
        _engineText = new TextBlock { Text = engineLabel, Foreground = new SolidColorBrush(Color.FromRgb(0xB9, 0xAD, 0x96)), FontFamily = MonoFont, FontSize = 9.5, Margin = new Thickness(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        _stateText = MakeReadOnlyText();
        _cheatText = MakeReadOnlyText();
        _logText = MakeReadOnlyText();
        _mapText = MakeReadOnlyText();
        _mapEventsText = MakeReadOnlyText();
        _mapEventFilterRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        _mapCanvas = new Canvas { Background = Card };
        _mapCanvas.MouseLeftButtonDown += OnMapCanvasMouseDown;
        _mapFrame = new Border
        {
            Background = Card, BorderBrush = Ink, BorderThickness = new Thickness(2), Padding = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 6),
            Visibility = Visibility.Collapsed, Child = _mapCanvas
        };
        _mapXBox = new TextBox { Width = 48, Text = "12", Background = Card, Foreground = Ink, BorderBrush = Ink, BorderThickness = new Thickness(2), Padding = new Thickness(3, 1, 3, 1), FontFamily = MonoFont, FontSize = 11, Margin = new Thickness(0, 0, 8, 0) };
        _mapYBox = new TextBox { Width = 48, Text = "3", Background = Card, Foreground = Ink, BorderBrush = Ink, BorderThickness = new Thickness(2), Padding = new Thickness(3, 1, 3, 1), FontFamily = MonoFont, FontSize = 11, Margin = new Thickness(0, 0, 8, 0) };
        _modifierInfoText = new TextBlock { Text = "读取等级/经验/变速…", Foreground = Muted, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 5) };
        if (rgssModifier) _modifierInfoText.Text = rgssG1 ? "等待 RGSS G1 注入桥就绪…（GTBOX_RGSS_G1=1 + GTBOX_RGSS_INJECT=1）" : "等待 RGSS 注入桥就绪…（需 GTBOX_RGSS_INJECT=1）";
        _modifierButtons = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        _runActions = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        _stateActions = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        _cheatActions = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        _tabsPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };

        _floatButton = new Border
        {
            Width = 64, Height = 44, Background = Signal, BorderBrush = Ink, BorderThickness = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand, ToolTip = "GTBox 覆盖层 · 点击打开",
            Child = new TextBlock { Text = "GT", Foreground = Brushes.White, FontFamily = HeadingFont, FontWeight = FontWeights.Bold, FontSize = 17, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        _floatButton.MouseLeftButtonDown += OnFloatButtonMouseDown;
        _floatButton.MouseMove += OnFloatButtonMouseMove;
        _floatButton.MouseLeftButtonUp += OnFloatButtonMouseUp;
        _floatButton.MouseEnter += (_, _) => { _fadeTimer.Stop(); _floatButton.BeginAnimation(OpacityProperty, null); _floatButton.Opacity = 1.0; };
        _floatButton.MouseLeave += (_, _) =>
        {
            if (_panelOpen || _buttonDragging) return;
            if (_autoFade) _fadeTimer.Start();
            else { _floatButton.BeginAnimation(OpacityProperty, null); _floatButton.Opacity = _buttonOpacity; }
        };
        _fadeTimer.Tick += (_, _) =>
        {
            _fadeTimer.Stop();
            if (!_panelOpen && !_buttonDragging && !_floatButton.IsMouseOver)
            {
                _floatButton.BeginAnimation(OpacityProperty, null);
                _floatButton.Opacity = 0.45;
            }
        };

        _panel = BuildPanel();
        _toastText = new TextBlock { Foreground = Brushes.White, FontSize = 11, TextWrapping = TextWrapping.Wrap };
        _toast = new Border
        {
            Background = Ink, Padding = new Thickness(12, 7, 12, 7), HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(8, 0, 8, 8), Visibility = Visibility.Collapsed,
            Child = _toastText
        };
        _guide = BuildGuide();

        _root = new Grid { Background = Brushes.Transparent };
        _root.Children.Add(_floatButton);
        _root.Children.Add(_panel);
        _root.Children.Add(_toast);
        _root.Children.Add(_guide);
        Content = _root;

        try
        {
            _settings = SettingsStore.Load();
            _buttonOpacity = Math.Clamp(_settings.HostOverlayButtonOpacity, 0.2, 1.0);
            _autoFade = _settings.HostOverlayAutoFade;
            _hideButton = _settings.HostOverlayHideButtonKeepHotkey;
            _buttonWidth = _settings.HostOverlayButtonSize?.ToLowerInvariant() switch { "small" => 48, "large" => 78, _ => 64 };
            _buttonHeight = _settings.HostOverlayButtonSize?.ToLowerInvariant() switch { "small" => 36, "large" => 54, _ => 44 };
            _floatButton.Width = _buttonWidth;
            _floatButton.Height = _buttonHeight;
            if (_floatButton.Child is TextBlock ft)
                ft.FontSize = _settings.HostOverlayButtonSize?.ToLowerInvariant() switch { "small" => 13, "large" => 21, _ => 17 };
            _floatButton.Opacity = _buttonOpacity;
            if (Environment.GetEnvironmentVariable("GTBOX_NEW_OVERLAY_SKIP_GUIDE") == "1") _guideShownThisProcess = true;
            try
            {
                _settings.HostOverlayPrefsByGame ??= new Dictionary<string, HostOverlayPrefs>();
                if (_settings.HostOverlayPrefsByGame.TryGetValue(_gameId, out var savedPrefs) && savedPrefs is not null
                    && savedPrefs.LastTab is "run" or "state" or "cheat" or "log" or "map"
                    && _hosts.ContainsKey(savedPrefs.LastTab))
                    _activeTab = savedPrefs.LastTab;
            }
            catch { }
            if (_settings.HostOverlayButtonPositions is not null
                && _settings.HostOverlayButtonPositions.TryGetValue(_gameId, out var savedPos)
                && !string.IsNullOrWhiteSpace(savedPos))
            {
                var xy = savedPos.Split(',');
                if (xy.Length == 2
                    && double.TryParse(xy[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var sx)
                    && double.TryParse(xy[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var sy))
                {
                    _hasCustomButtonPos = true;
                    _customButtonRelX = sx;
                    _customButtonRelY = sy;
                }
            }
            if (_hideButton && !_panelOpen)
            {
                _floatButton.Visibility = Visibility.Collapsed;
                _root.IsHitTestVisible = false;
            }
        }
        catch { }

        if (!_externalTopmost && anchor.OwnerWindow is { } owner && !ReferenceEquals(owner, this))
        {
            try { Owner = owner; } catch { }
        }

        _refreshTimer.Tick += (_, _) => { if (_panelOpen) RefreshOverlay(); };
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); _toast.Visibility = Visibility.Collapsed; };
        Loaded += (_, _) =>
        {
            if (int.TryParse(Environment.GetEnvironmentVariable("GTBOX_NEW_OVERLAY_MAP_FILTER"), out var mapFilter))
                _mapEventFilter = Math.Clamp(mapFilter, 0, 4);
            FollowHost();
            RefreshOverlay();
            _refreshTimer.Start();
            if (_externalTopmost)
            {
                Topmost = true;
                EnsureExternalTopmost();
                _topmostTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                _topmostTimer.Tick += (_, _) => EnsureExternalTopmost();
                _topmostTimer.Start();
            }
            if (Environment.GetEnvironmentVariable("GTBOX_NEW_OVERLAY_OPEN") == "1") Dispatcher.BeginInvoke(new Action(() => SetPanel(true)), DispatcherPriority.ApplicationIdle);
            var initialTab = Environment.GetEnvironmentVariable("GTBOX_NEW_OVERLAY_TAB");
            if (!string.IsNullOrWhiteSpace(initialTab) && _hosts.ContainsKey(initialTab)) { _activeTab = initialTab; UpdateTabs(); }
            if (Environment.GetEnvironmentVariable("GTBOX_NEW_OVERLAY_MINIMAP") == "1") OpenMiniMap();
        };
        SourceInitialized += (_, _) => { RegisterOverlayHotkey(); if (_externalTopmost) EnsureExternalTopmost(); };
        Activated += (_, _) => { if (_externalTopmost) EnsureExternalTopmost(); };
        Deactivated += (_, _) => { if (_externalTopmost) EnsureExternalTopmost(); };
        Closed += (_, _) =>
        {
            _refreshTimer.Stop();
            _toastTimer.Stop();
            try { _topmostTimer?.Stop(); _topmostTimer = null; } catch { }
            UnregisterOverlayHotkey();
            try { _anchor.Dispose(); } catch { }
        };
        try
        {
            _anchor.Attach(this);
            _anchor.AreaChanged += (_, _) => Dispatcher.BeginInvoke(new Action(FollowHost), DispatcherPriority.Background);
            // P1-A（M-2）：锚点报告宿主/游戏已退出时自动关闭覆盖层（以前全仓库没有任何 Closed 订阅者）。
            _anchor.Closed += (_, _) => Dispatcher.BeginInvoke(new Action(() => { try { Close(); } catch { } }));
        }
        catch { }
        UpdateTabs();
    }

    private void OnFloatButtonMouseDown(object sender, MouseButtonEventArgs e)
    {
        _buttonDragging = true;
        _buttonDragMoved = false;
        _buttonDragCursorStart = PointToScreen(e.GetPosition(this));
        _buttonDragWindowStart = new Point(Left, Top);
        Mouse.Capture(_floatButton);
        e.Handled = true;
    }

    private void OnFloatButtonMouseMove(object sender, MouseEventArgs e)
    {
        if (!_buttonDragging || e.LeftButton != MouseButtonState.Pressed) return;
        var p = PointToScreen(e.GetPosition(this));
        var dpi = VisualTreeHelper.GetDpi(this);
        var dx = (p.X - _buttonDragCursorStart.X) / dpi.DpiScaleX;
        var dy = (p.Y - _buttonDragCursorStart.Y) / dpi.DpiScaleY;
        if (Math.Abs(dx) > 3 || Math.Abs(dy) > 3) _buttonDragMoved = true;
        if (_buttonDragMoved)
        {
            Left = _buttonDragWindowStart.X + dx;
            Top = _buttonDragWindowStart.Y + dy;
        }
    }

    private void OnFloatButtonMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_buttonDragging) return;
        _buttonDragging = false;
        Mouse.Capture(null);
        if (!_buttonDragMoved)
        {
            TogglePanel();
        }
        else if (_settings.HostOverlaySnapEdge)
        {
            try
            {
                var area = _anchor.GetAreaRectDip();
                if (area.Width > Width + 8)
                {
                    Left = (Left + Width / 2 < area.Left + area.Width / 2)
                        ? area.Left + 6
                        : area.Right - Width - 14;
                    Top = Math.Max(area.Top + 4, Math.Min(Top, area.Bottom - Height - 4));
                }
            }
            catch { }
        }
        if (_buttonDragMoved)
        {
            var oldHasCustomButtonPos = _hasCustomButtonPos;
            var oldCustomButtonRelX = _customButtonRelX;
            var oldCustomButtonRelY = _customButtonRelY;
            var oldPositions = _settings.HostOverlayButtonPositions is null
                ? new Dictionary<string, string>()
                : new Dictionary<string, string>(_settings.HostOverlayButtonPositions);
            try
            {
                var area = _anchor.GetAreaRectDip();
                if (area.Width > Width + 8)
                {
                    _hasCustomButtonPos = true;
                    _customButtonRelX = Left - area.Left;
                    _customButtonRelY = Top - area.Top;
                    _settings.HostOverlayButtonPositions ??= new Dictionary<string, string>();
                    _settings.HostOverlayButtonPositions[_gameId] = $"{_customButtonRelX:0.#},{_customButtonRelY:0.#}";
                    try
                    {
                        SettingsStore.Save(_settings);
                    }
                    catch (StorageWriteException ex)
                    {
                        // 保存失败：回滚内存中的位置偏好，提示但不打断已完成的拖动/本次覆盖层使用。
                        _hasCustomButtonPos = oldHasCustomButtonPos;
                        _customButtonRelX = oldCustomButtonRelX;
                        _customButtonRelY = oldCustomButtonRelY;
                        _settings.HostOverlayButtonPositions = oldPositions;
                        GTBox.Core.Log.Warn("保存悬浮按钮位置失败：" + ex.Message);
                        ShowToast("悬浮按钮位置未保存：" + ex.Message, true);
                    }
                }
            }
            catch (Exception ex)
            {
                GTBox.Core.Log.Warn("保存悬浮按钮位置失败：" + ex.Message);
                ShowToast("悬浮按钮位置未保存：" + ex.Message, true);
            }
        }
        e.Handled = true;
    }

    private void RegisterOverlayHotkey()
    {
        try
        {
            _hotkeyRegistered = false;
            var hk = (_settings.HostOverlayHotkey ?? "").Trim();
            _hotkeyLabel = hk;
            if (hk.Length == 0 || hk == "无") return;
            if (string.Equals(hk, _settings.CheatHotkey, StringComparison.OrdinalIgnoreCase)) return;
            if (!TryParseOverlayHotkey(hk, out _hotkeyMods, out _hotkeyVk)) return;
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            _hwndSource = HwndSource.FromHwnd(hwnd);
            _hwndSource?.AddHook(OverlayWndProc);
            // MOD_NOREPEAT = 0x4000。此前误写 0x400，RegisterHotKey 会因非法修饰符失败，导致 Alt+G 等全局热键完全不生效。
            _hotkeyRegistered = RegisterHotKey(hwnd, OverlayHotkeyId, (int)(_hotkeyMods | 0x4000), (int)_hotkeyVk);
        }
        catch { }
    }

    private static bool TryParseOverlayHotkey(string hk, out uint mods, out uint vk)
    {
        mods = 0; vk = 0;
        var parts = hk.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return false;
        foreach (var part in parts.Take(parts.Length - 1))
        {
            if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase)) mods |= 1;
            else if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || part.Equals("Control", StringComparison.OrdinalIgnoreCase)) mods |= 2;
            else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase)) mods |= 4;
            else return false;
        }
        var last = parts[^1].ToUpperInvariant();
        if (last.Length == 1 && char.IsLetterOrDigit(last[0])) vk = last[0];
        else if (last.StartsWith("F") && int.TryParse(last[1..], out var fn) && fn is >= 1 and <= 12) vk = (uint)(0x70 + fn - 1);
        else return false;
        return true;
    }

    private void UnregisterOverlayHotkey()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero) UnregisterHotKey(hwnd, OverlayHotkeyId);
            _hwndSource?.RemoveHook(OverlayWndProc);
            _hwndSource = null;
        }
        catch { }
    }

    private IntPtr OverlayWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == OverlayHotkeyId)
        {
            handled = true;
            Dispatcher.BeginInvoke(new Action(TogglePanel), DispatcherPriority.Input);
        }
        return IntPtr.Zero;
    }

    private static TextBlock MakeReadOnlyText() => new()
    {
        Foreground = Ink, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, LineHeight = 19,
        FontFamily = new FontFamily("Microsoft YaHei, Consolas"), Margin = new Thickness(0, 0, 0, 8)
    };

    private Border BuildPanel()
    {
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new Border { Background = Ink, Padding = new Thickness(12, 9, 10, 8) };
        var hg = new Grid();
        hg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titles = new StackPanel();
        titles.Children.Add(new TextBlock { Text = "GTBOX · 运行覆盖层", Foreground = Signal, FontFamily = MonoFont, FontWeight = FontWeights.Bold, FontSize = 9.5 });
        titles.Children.Add(_titleText);
        titles.Children.Add(_engineText);
        hg.Children.Add(titles);
        var close = new TextBlock { Text = "关闭 ×", Foreground = Brushes.White, FontSize = 10.5, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, 0, 0, 0), Cursor = Cursors.Hand };
        close.MouseLeftButtonUp += (_, _) => SetPanel(false);
        Grid.SetColumn(close, 1);
        hg.Children.Add(close);
        header.Child = hg;
        Grid.SetRow(header, 0);
        grid.Children.Add(header);

        var tabHost = new Border { Background = Paper, Padding = new Thickness(10, 10, 10, 2) };
        AddTab("运行", "run");
        AddTab("状态", "state");
        AddTab("修改", "cheat");
        AddTab("日志", "log");
        if (_mapProvider is not null) AddTab("地图", "map");
        tabHost.Child = _tabsPanel;
        Grid.SetRow(tabHost, 1);
        grid.Children.Add(tabHost);

        var content = new Grid { Margin = new Thickness(10, 2, 10, 8) };
        var runHost = MakeHost(_runActions);
        var stateHost = new StackPanel();
        stateHost.Children.Add(new TextBlock { Text = "实时状态 / 诊断", Foreground = Muted, FontFamily = MonoFont, FontWeight = FontWeights.Bold, FontSize = 9.5, Margin = new Thickness(0, 0, 0, 6) });
        var diagButtons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
        var copyDiag = new Border
        {
            Background = Card, BorderBrush = Ink, BorderThickness = new Thickness(2), Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand,
            Child = new TextBlock { Text = "复制诊断", Foreground = Ink, FontWeight = FontWeights.Bold, FontSize = 10.5 }
        };
        copyDiag.MouseLeftButtonUp += (_, _) => CopyDiagnostics();
        diagButtons.Children.Add(copyDiag);
        var openLogs = new Border
        {
            Background = Card, BorderBrush = Ink, BorderThickness = new Thickness(2), Padding = new Thickness(10, 5, 10, 5),
            Cursor = Cursors.Hand,
            Child = new TextBlock { Text = "打开日志目录", Foreground = Ink, FontWeight = FontWeights.Bold, FontSize = 10.5 }
        };
        openLogs.MouseLeftButtonUp += (_, _) => OpenLogsFolder();
        diagButtons.Children.Add(openLogs);
        var openData = new Border
        {
            Background = Card, BorderBrush = Ink, BorderThickness = new Thickness(2), Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(6, 0, 0, 0), Cursor = Cursors.Hand,
            Child = new TextBlock { Text = "数据目录", Foreground = Ink, FontWeight = FontWeights.Bold, FontSize = 10.5 }
        };
        openData.MouseLeftButtonUp += (_, _) => OpenDataFolder();
        diagButtons.Children.Add(openData);
        var openGame = new Border
        {
            Background = Card, BorderBrush = Ink, BorderThickness = new Thickness(2), Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(6, 0, 0, 0), Cursor = Cursors.Hand,
            Child = new TextBlock { Text = "游戏目录", Foreground = Ink, FontWeight = FontWeights.Bold, FontSize = 10.5 }
        };
        openGame.MouseLeftButtonUp += (_, _) => OpenGameFolder();
        diagButtons.Children.Add(openGame);
        var openShots = new Border
        {
            Background = Card, BorderBrush = Ink, BorderThickness = new Thickness(2), Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(6, 0, 0, 0), Cursor = Cursors.Hand,
            Child = new TextBlock { Text = "截图目录", Foreground = Ink, FontWeight = FontWeights.Bold, FontSize = 10.5 }
        };
        openShots.MouseLeftButtonUp += (_, _) => OpenScreenshotsFolder();
        diagButtons.Children.Add(openShots);
        stateHost.Children.Add(diagButtons);
        stateHost.Children.Add(_stateText);
        stateHost.Children.Add(_stateActions);
        var cheatHost = new StackPanel();
        if (_modifierExecute is not null || _modifierState is not null)
        {
            cheatHost.Children.Add(new TextBlock { Text = "QUICK MODIFIER · 快速修改", Foreground = Signal, FontFamily = MonoFont, FontWeight = FontWeights.Bold, FontSize = 9.5 });
            cheatHost.Children.Add(_modifierInfoText);
            cheatHost.Children.Add(_modifierButtons);
            BuildModifierButtons();
            cheatHost.Children.Add(new Border { Height = 2, Background = Ink, Margin = new Thickness(0, 5, 0, 6) });
        }
        cheatHost.Children.Add(new TextBlock { Text = "修改器状态（只读摘要）", Foreground = Muted, FontFamily = MonoFont, FontWeight = FontWeights.Bold, FontSize = 9.5, Margin = new Thickness(0, 0, 0, 6) });
        cheatHost.Children.Add(_cheatText);
        cheatHost.Children.Add(_cheatActions);
        var logHost = MakeHost(_logText);
        var mapHost = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        mapHost.Children.Add(new TextBlock { Text = "实时地图摘要", Foreground = Muted, FontFamily = MonoFont, FontWeight = FontWeights.Bold, FontSize = 9.5, Margin = new Thickness(0, 0, 0, 6) });
        mapHost.Children.Add(_mapFrame);
        mapHost.Children.Add(new TextBlock { Text = "浅色=可通行 · 墨色=不可通行 · 红=玩家 · 赭=事件（只读预览，缩放随摘要刷新）", Foreground = Muted, FontSize = 9.5, Margin = new Thickness(0, 0, 0, 5), TextWrapping = TextWrapping.Wrap });
        mapHost.Children.Add(_mapText);
        BuildMapEventFilters();
        mapHost.Children.Add(_mapEventFilterRow);
        mapHost.Children.Add(_mapEventsText);
        var mapButtons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        if (_mapTeleport is not null)
        {
            mapButtons.Children.Add(new TextBlock { Text = "X", Foreground = Muted, FontSize = 10.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
            mapButtons.Children.Add(_mapXBox);
            mapButtons.Children.Add(new TextBlock { Text = "Y", Foreground = Muted, FontSize = 10.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
            mapButtons.Children.Add(_mapYBox);
            var tp = new Border { Background = Signal, BorderBrush = Ink, BorderThickness = new Thickness(2), Padding = new Thickness(10, 4, 10, 4), Cursor = Cursors.Hand, Child = new TextBlock { Text = "传送到坐标", Foreground = Brushes.White, FontWeight = FontWeights.Bold, FontSize = 10.5 } };
            tp.MouseLeftButtonUp += async (_, _) => await TeleportMapAsync();
            mapButtons.Children.Add(tp);
        }
        if (_mapProvider is not null)
        {
            var mini = new Border { Background = Card, BorderBrush = Ink, BorderThickness = new Thickness(2), Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(8, 0, 0, 0), Cursor = Cursors.Hand, Child = new TextBlock { Text = "弹出小地图", Foreground = Ink, FontWeight = FontWeights.Bold, FontSize = 10.5 } };
            mini.MouseLeftButtonUp += (_, _) => OpenMiniMap();
            mapButtons.Children.Add(mini);
        }
        mapHost.Children.Add(mapButtons);
        _hosts["run"] = runHost;
        _hosts["state"] = MakeHost(stateHost);
        _hosts["cheat"] = MakeHost(cheatHost);
        _hosts["log"] = logHost;
        if (_mapProvider is not null) _hosts["map"] = MakeHost(mapHost);
        foreach (var h in _hosts.Values) content.Children.Add(h);
        Grid.SetRow(content, 2);
        grid.Children.Add(content);

        var footer = new Border { Background = Card, BorderBrush = Ink, BorderThickness = new Thickness(0, 2, 0, 0), Padding = new Thickness(10, 5, 10, 5) };
        footer.Child = new TextBlock
        {
            Text = "新覆盖层 · 实时状态/动作/日志 · 地图网格/事件筛选/传送 · 快速修改器 · 小地图与首次引导已接",
            Foreground = Muted, FontSize = 9.5, TextWrapping = TextWrapping.Wrap
        };
        Grid.SetRow(footer, 3);
        grid.Children.Add(footer);

        return new Border
        {
            Background = Paper, BorderBrush = Ink, BorderThickness = new Thickness(2),
            Visibility = Visibility.Collapsed, Child = grid, Width = 430
        };
    }

    private static ScrollViewer MakeHost(UIElement child) => new()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        Content = child, Focusable = false
    };

    private Border BuildGuide()
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = "04K · 快速上手", Foreground = Signal, FontFamily = MonoFont, FontWeight = FontWeights.Bold, FontSize = 10 });
        stack.Children.Add(new TextBlock { Text = "三步开始", Foreground = Ink, FontFamily = HeadingFont, FontWeight = FontWeights.Bold, FontSize = 22, Margin = new Thickness(0, 4, 0, 10) });
        stack.Children.Add(new TextBlock { Text = "01  游戏库选择游戏，提取文本", Foreground = Ink, FontSize = 12, Margin = new Thickness(0, 0, 0, 5) });
        stack.Children.Add(new TextBlock { Text = "02  翻译中心配置模型并批量翻译", Foreground = Ink, FontSize = 12, Margin = new Thickness(0, 0, 0, 5) });
        stack.Children.Add(new TextBlock { Text = "03  注入运行；Alt+G 开合本面板", Foreground = Ink, FontSize = 12, Margin = new Thickness(0, 0, 0, 9) });
        stack.Children.Add(new Border { Height = 2, Background = Ink, Margin = new Thickness(0, 2, 0, 9) });
        stack.Children.Add(new TextBlock { Text = "拖动红色 GT 按钮可移动；点面板右上角关闭按钮可收起。\n只读状态、诊断和运行动作都来自当前真实宿主。", Foreground = Muted, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, LineHeight = 18 });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        var never = new Border { Background = Card, BorderBrush = Ink, BorderThickness = new Thickness(2), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.Hand, Child = new TextBlock { Text = "不再显示", Foreground = Ink, FontWeight = FontWeights.Bold, FontSize = 11 } };
        never.MouseLeftButtonUp += (_, _) => CloseGuide(neverShow: true);
        var ok = new Border { Background = Signal, BorderBrush = Ink, BorderThickness = new Thickness(2), Padding = new Thickness(12, 6, 12, 6), Cursor = Cursors.Hand, Child = new TextBlock { Text = "知道了", Foreground = Brushes.White, FontWeight = FontWeights.Bold, FontSize = 11 } };
        ok.MouseLeftButtonUp += (_, _) => CloseGuide(neverShow: false);
        buttons.Children.Add(never);
        buttons.Children.Add(ok);
        stack.Children.Add(buttons);
        var guide = new Border { Background = Paper, BorderBrush = Ink, BorderThickness = new Thickness(2), Padding = new Thickness(18, 16, 18, 16), Margin = new Thickness(10), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch, Visibility = Visibility.Collapsed, Child = stack };
        Panel.SetZIndex(guide, 10);
        return guide;
    }

    private void CloseGuide(bool neverShow)
    {
        _guide.Visibility = Visibility.Collapsed;
        _guideOpen = false;
        if (!neverShow) return;
        var oldNeverShow = _settings.HostOverlayGuideNeverShow;
        try
        {
            _settings.HostOverlayGuideNeverShow = true;
            SettingsStore.Save(_settings);
        }
        catch (Exception ex)
        {
            // 没落盘就不能让内存误以为“以后不再显示”；下次打开仍会给出引导。
            _settings.HostOverlayGuideNeverShow = oldNeverShow;
            GTBox.Core.Log.Warn("保存覆盖层引导偏好失败：" + ex.Message);
            ShowToast("未能记住“不再提示”：" + ex.Message, true);
        }
    }

    private void AddTab(string label, string key)
    {
        var text = new TextBlock { Text = label, Foreground = Ink, FontSize = 11, FontWeight = FontWeights.Bold, Margin = new Thickness(12, 5, 12, 5) };
        var b = new Border { BorderBrush = Ink, BorderThickness = new Thickness(2), Margin = new Thickness(0, 0, 6, 6), Child = text, Cursor = Cursors.Hand };
        b.MouseLeftButtonDown += (_, _) => { _activeTab = key; PersistActiveTab(); UpdateTabs(); RefreshOverlay(); };
        _tabs[key] = (b, text);
        _tabsPanel.Children.Add(b);
    }

    private void UpdateTabs()
    {
        foreach (var kv in _tabs)
        {
            var active = kv.Key == _activeTab;
            kv.Value.Border.Background = active ? Signal : Card;
            kv.Value.Text.Foreground = active ? Brushes.White : Ink;
        }
        foreach (var kv in _hosts) kv.Value.Visibility = kv.Key == _activeTab ? Visibility.Visible : Visibility.Collapsed;
    }

    private void PersistActiveTab()
    {
        var prefsExisted = _settings.HostOverlayPrefsByGame is not null
            && _settings.HostOverlayPrefsByGame.TryGetValue(_gameId, out var existingPrefs) && existingPrefs is not null;
        var oldTab = prefsExisted ? _settings.HostOverlayPrefsByGame![_gameId].LastTab : null;
        try
        {
            _settings.HostOverlayPrefsByGame ??= new Dictionary<string, HostOverlayPrefs>();
            if (!_settings.HostOverlayPrefsByGame.TryGetValue(_gameId, out var prefs) || prefs is null)
            {
                prefs = new HostOverlayPrefs();
                _settings.HostOverlayPrefsByGame[_gameId] = prefs;
            }
            prefs.LastTab = _activeTab;
            SettingsStore.Save(_settings);
        }
        catch (Exception ex)
        {
            // 回滚内存里的标签页偏好，避免后续其它保存顺带把本次未落盘的值写入。
            try
            {
                if (prefsExisted && _settings.HostOverlayPrefsByGame is not null
                    && _settings.HostOverlayPrefsByGame.TryGetValue(_gameId, out var prefs) && prefs is not null)
                    prefs.LastTab = oldTab ?? "";
                else
                    _settings.HostOverlayPrefsByGame?.Remove(_gameId);
            }
            catch { }
            GTBox.Core.Log.Warn("保存覆盖层标签页偏好失败：" + ex.Message);
            ShowToast("标签页偏好未保存：" + ex.Message, true);
        }
    }

    public void TogglePanel() => SetPanel(!_panelOpen);

    private void SetPanel(bool open)
    {
        _panelOpen = open;
        _panel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (open)
        {
            _fadeTimer.Stop();
            _floatButton.BeginAnimation(OpacityProperty, null);
            _floatButton.Opacity = 1.0;
            _floatButton.Visibility = Visibility.Collapsed;
            _root.IsHitTestVisible = true;
            RefreshOverlay();
            if (!_settings.HostOverlayGuideNeverShow && !_guideShownThisProcess)
            {
                _guideShownThisProcess = true;
                _guideOpen = true;
                _guide.Visibility = Visibility.Visible;
            }
        }
        else
        {
            _guideOpen = false;
            _guide.Visibility = Visibility.Collapsed;
            _floatButton.Visibility = _hideButton ? Visibility.Collapsed : Visibility.Visible;
            _root.IsHitTestVisible = !_hideButton;
            _floatButton.Opacity = _buttonOpacity;
        }
        Width = open ? 430 : (_hideButton ? 1 : _buttonWidth);
        Height = open ? 560 : (_hideButton ? 1 : _buttonHeight);
        FollowHost();
        // P1-A（M-7）：收起面板后把焦点还给宿主/游戏（Electron 独立窗口 → 游戏窗口；原生宿主 → 嵌入的游戏子窗口）。
        if (!open)
        {
            try { _anchor.ActivateHost(); } catch { }
        }
    }

    public void FollowHost()
    {
        try
        {
            var area = _anchor.GetAreaRectDip();
            if (area.Width < 10 || area.Height < 10) return;
            var width = _panelOpen ? 430 : (_hideButton ? 1 : _buttonWidth);
            var height = _panelOpen ? Math.Min(560, Math.Max(300, area.Height - 32)) : (_hideButton ? 1 : _buttonHeight);
            Width = width;
            Height = height;
            if (!_panelOpen && _hasCustomButtonPos)
            {
                Left = Math.Max(area.Left + 2, Math.Min(area.Left + _customButtonRelX, area.Right - width - 2));
                Top = Math.Max(area.Top + 2, Math.Min(area.Top + _customButtonRelY, area.Bottom - height - 2));
                return;
            }
            var left = Math.Max(area.Left + 6, area.Right - width - 14);
            var top = area.Top + 54;
            if (_panelOpen && top + height > area.Bottom - 8) top = Math.Max(area.Top + 8, area.Bottom - height - 10);
            Left = left;
            Top = top;
        }
        catch { }
    }

    public void ShowToast(string text, bool error = false)
    {
        if (!_panelOpen) return;
        _toastText.Text = text;
        _toast.Background = error ? Signal : Green;
        _toast.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    public void RefreshOverlay()
    {
        try
        {
            _titleText.Text = _gameTitle;
            _engineText.Text = string.IsNullOrWhiteSpace(_engineLabel) ? "" : _engineLabel;
            var summary = Safe(_stateSummary); var details = Safe(_stateDetails); var diag = Safe(_diagnosticsProvider);
            _stateText.Text = "摘要\n" + summary + "\n\n详情\n" + details + "\n\n诊断\n" + diag;
            _cheatText.Text = Safe(_cheatTextProvider);
            _logText.Text = Safe(_logProvider);
            RefreshMapSummary();
            if (_modifierState is not null) _ = RefreshModifierStateAsync();
        }
        catch { }
        if (_panelOpen)
        {
            try { RefreshActions(); } catch { }
            UpdateTabs();
        }
    }

    private void CopyDiagnostics()
    {
        try
        {
            var text = Safe(_diagnosticsProvider);
            if (string.IsNullOrWhiteSpace(text)) { ShowToast("暂无可复制的诊断信息", true); return; }
            Clipboard.SetText(text);
            ShowToast("诊断信息已复制到剪贴板");
        }
        catch (Exception ex) { ShowToast("复制诊断失败：" + ex.Message, true); }
    }

    private void OpenLogsFolder()
    {
        OpenFolder(AppPaths.LogsDir, "日志目录");
    }

    private void OpenDataFolder() => OpenFolder(AppPaths.DataDir, "数据目录");

    private void OpenScreenshotsFolder() => OpenFolder(System.IO.Path.Combine(AppPaths.DataDir, "screenshots"), "截图目录");

    private void OpenGameFolder()
    {
        var root = _anchor.GameRootDir;
        if (string.IsNullOrWhiteSpace(root)) { ShowToast("当前宿主未提供游戏目录。", true); return; }
        OpenFolder(root, "游戏目录");
    }

    private void OpenFolder(string path, string label)
    {
        try
        {
            System.IO.Directory.CreateDirectory(path);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { ShowToast("打开" + label + "失败：" + ex.Message, true); }
    }

    private static string Safe(Func<string> f)
    {
        try { return f() ?? ""; } catch (Exception ex) { return "（读取失败：" + ex.Message + "）"; }
    }

    private void RefreshMapSummary()
    {
        if (_mapProvider is null) return;
        RuntimeMapSnapshot? snap;
        try { snap = _mapProvider(); }
        catch (Exception ex) { _mapText.Text = "地图读取失败：" + ex.Message; _mapEventsText.Text = ""; _lastMapSnap = null; _mapFrame.Visibility = Visibility.Collapsed; _mapSig = ""; return; }
        if (snap is null) { _mapText.Text = "正在等待地图数据…"; _mapEventsText.Text = ""; _lastMapSnap = null; _mapFrame.Visibility = Visibility.Collapsed; _mapSig = ""; return; }
        if (snap.Waiting) { _mapText.Text = "地图读取中…（等待游戏初始化）"; _mapEventsText.Text = ""; _lastMapSnap = null; _mapFrame.Visibility = Visibility.Collapsed; _mapSig = ""; return; }
        if (!snap.Ok || snap.Width <= 0 || snap.Height <= 0)
        {
            _mapText.Text = string.IsNullOrWhiteSpace(snap.Error) ? "暂未获取到实时地图。" : "地图不可用：" + snap.Error;
            _mapEventsText.Text = "";
            _lastMapSnap = null;
            _mapFrame.Visibility = Visibility.Collapsed;
            _mapSig = "";
            return;
        }
        var total = snap.Width * snap.Height;
        var cells = snap.Cells ?? "";
        var passable = cells.Length == total ? cells.Count(c => c == '1') : 0;
        var events = snap.Events ?? new List<RuntimeMapEvent>();
        var dir = snap.PlayerDirection switch { 2 => "下", 4 => "左", 6 => "右", 8 => "上", _ => snap.PlayerDirection.ToString() };
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"地图：{snap.Name}（#{snap.MapId}）");
        sb.AppendLine($"尺寸：{snap.Width} × {snap.Height} · 可通行 {passable}/{total}");
        sb.AppendLine($"玩家：X {snap.PlayerX}, Y {snap.PlayerY} · 朝向 {dir}");
        sb.AppendLine($"事件：{events.Count} 个，其中当前可触发 {events.Count(e => e.CanTrigger)} 个");
        _mapText.Text = sb.ToString();
        if (_lastMapSnap is null || _lastMapSnap.MapId != snap.MapId) _selectedMapEventId = null;
        _lastMapSnap = snap;
        UpdateMapEventText(snap);
        DrawMapPreview(snap);
    }

    private void BuildMapEventFilters()
    {
        if (_mapEventFilterRow.Children.Count > 0) return;
        _mapEventFilterRow.Children.Add(new TextBlock { Text = "事件筛选", Foreground = Muted, FontSize = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 4) });
        AddMapEventFilter("全部", 0);
        AddMapEventFilter("可触发", 1);
        AddMapEventFilter("调查", 2);
        AddMapEventFilter("接触", 3);
        AddMapEventFilter("其他", 4);
    }

    private void AddMapEventFilter(string label, int filter)
    {
        var text = new TextBlock { Text = label, Foreground = Ink, FontSize = 10, FontWeight = FontWeights.Bold, Margin = new Thickness(8, 3, 8, 3) };
        var chip = new Border { Tag = filter, Background = Card, BorderBrush = Ink, BorderThickness = new Thickness(1.5), Margin = new Thickness(0, 0, 5, 4), Cursor = Cursors.Hand, Child = text };
        chip.MouseLeftButtonDown += (_, _) =>
        {
            _mapEventFilter = filter;
            if (_lastMapSnap is not null)
            {
                _mapSig = "";
                UpdateMapEventText(_lastMapSnap);
                DrawMapPreview(_lastMapSnap);
            }
        };
        _mapEventFilterRow.Children.Add(chip);
    }

    private void UpdateMapEventFiltersVisual()
    {
        foreach (var chip in _mapEventFilterRow.Children.OfType<Border>())
        {
            if (chip.Tag is not int f) continue;
            var active = f == _mapEventFilter;
            chip.Background = active ? Signal : Card;
            if (chip.Child is TextBlock t) t.Foreground = active ? Brushes.White : Ink;
        }
    }

    private void UpdateMapEventText(RuntimeMapSnapshot snap)
    {
        var events = snap.Events ?? new List<RuntimeMapEvent>();
        var list = FilterMapEvents(events);
        var sb = new System.Text.StringBuilder();
        var selected = _selectedMapEventId is int selectedId ? events.FirstOrDefault(e => e.Id == selectedId) : null;
        if (selected is not null)
            sb.AppendLine($"已选：#{selected.Id} {selected.Name} ({selected.X},{selected.Y}) {selected.TriggerLabel}{(selected.CanTrigger ? " · 可触发" : "")}{(string.IsNullOrWhiteSpace(selected.Conditions) ? "" : " · 出现条件：" + selected.Conditions)}");
        sb.AppendLine($"事件列表（{list.Count}/{events.Count}）");
        foreach (var ev in list.Take(12))
            sb.AppendLine($"· #{ev.Id} {ev.Name} ({ev.X},{ev.Y}) {ev.TriggerLabel}{(ev.CanTrigger ? " · 可触发" : "")}{(string.IsNullOrWhiteSpace(ev.Conditions) ? "" : " · 出现条件：" + ev.Conditions)}");
        if (list.Count == 0) sb.AppendLine("没有符合当前筛选的事件");
        else if (list.Count > 12) sb.AppendLine($"… 还有 {list.Count - 12} 个未展开");
        _mapEventsText.Text = sb.ToString();
        UpdateMapEventFiltersVisual();
    }

    private List<RuntimeMapEvent> FilterMapEvents(IEnumerable<RuntimeMapEvent> events) => (_mapEventFilter switch
    {
        1 => events.Where(e => e.CanTrigger),
        2 => events.Where(e => e.Trigger == 0),
        3 => events.Where(e => e.Trigger is 1 or 2),
        4 => events.Where(e => e.Trigger is 3 or 4 or -1),
        _ => events
    }).ToList();

    private void OnMapCanvasMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_lastMapSnap is null || _mapCellSize <= 0) return;
        var p = e.GetPosition(_mapCanvas);
        var x = (int)(p.X / _mapCellSize);
        var y = (int)(p.Y / _mapCellSize);
        if (x < 0 || y < 0 || x >= _mapDrawWidth || y >= _mapDrawHeight) return;
        _mapXBox.Text = x.ToString();
        _mapYBox.Text = y.ToString();
        ShowToast($"已选择地图坐标 ({x},{y})；点「传送到坐标」执行", false);
    }

    private void DrawMapPreview(RuntimeMapSnapshot snap)
    {
        var total = snap.Width * snap.Height;
        var cells = snap.Cells ?? "";
        if (cells.Length != total || total <= 0 || total > 12000 || snap.Width > 400 || snap.Height > 400)
        {
            _mapFrame.Visibility = Visibility.Collapsed;
            _mapSig = "";
            return;
        }
        var events = FilterMapEvents(snap.Events ?? new List<RuntimeMapEvent>());
        var sig = $"{snap.MapId}|{snap.Width}x{snap.Height}|{snap.PlayerX},{snap.PlayerY}|{events.Count}|{_mapEventFilter}|{_selectedMapEventId}|{cells.GetHashCode()}";
        if (sig == _mapSig) return;
        _mapSig = sig;
        _mapCanvas.Children.Clear();
        var cell = Math.Min(24.0, Math.Min(380.0 / snap.Width, 180.0 / snap.Height));
        if (cell < 2.0) cell = 2.0;
        _mapCellSize = cell;
        _mapDrawWidth = snap.Width;
        _mapDrawHeight = snap.Height;
        _mapCanvas.Width = snap.Width * cell;
        _mapCanvas.Height = snap.Height * cell;
        for (var y = 0; y < snap.Height; y++)
        {
            for (var x = 0; x < snap.Width; x++)
            {
                var pass = cells[y * snap.Width + x] == '1';
                var rect = new System.Windows.Shapes.Rectangle
                {
                    Width = cell + 0.2, Height = cell + 0.2, Fill = pass ? Card : Ink, StrokeThickness = 0
                };
                Canvas.SetLeft(rect, x * cell);
                Canvas.SetTop(rect, y * cell);
                _mapCanvas.Children.Add(rect);
            }
        }
        foreach (var ev in events)
        {
            if (ev.X < 0 || ev.Y < 0 || ev.X >= snap.Width || ev.Y >= snap.Height) continue;
            var marker = new System.Windows.Shapes.Rectangle
            {
                Width = Math.Max(4, cell * 0.72), Height = Math.Max(4, cell * 0.72),
                Fill = _selectedMapEventId == ev.Id ? Signal : new SolidColorBrush(Color.FromRgb(0xD8, 0xA0, 0x3A)), Stroke = Ink, StrokeThickness = 1,
                Cursor = Cursors.Hand,
                ToolTip = $"#{ev.Id} {ev.Name} ({ev.X},{ev.Y}) {ev.TriggerLabel}"
            };
            marker.MouseLeftButtonDown += (_, me) =>
            {
                _selectedMapEventId = ev.Id;
                _mapXBox.Text = ev.X.ToString();
                _mapYBox.Text = ev.Y.ToString();
                ShowToast($"已选事件 #{ev.Id} {ev.Name} ({ev.X},{ev.Y}) · {ev.TriggerLabel}" + (ev.CanTrigger ? " · 可触发" : ""), false);
                // 重绘以标红当前选中事件；延后一拍避免在点击事件分发中清空 Canvas。
                Dispatcher.BeginInvoke(new Action(() => { _mapSig = ""; if (_lastMapSnap is not null) DrawMapPreview(_lastMapSnap); }), System.Windows.Threading.DispatcherPriority.Background);
                me.Handled = true;
            };
            Canvas.SetLeft(marker, ev.X * cell + cell * 0.14);
            Canvas.SetTop(marker, ev.Y * cell + cell * 0.14);
            Panel.SetZIndex(marker, 2);
            _mapCanvas.Children.Add(marker);
        }
        var player = new System.Windows.Shapes.Rectangle
        {
            Width = Math.Max(5, cell * 0.9), Height = Math.Max(5, cell * 0.9), Fill = Signal, Stroke = Brushes.White, StrokeThickness = 1,
            ToolTip = $"玩家 ({snap.PlayerX},{snap.PlayerY})"
        };
        Canvas.SetLeft(player, snap.PlayerX * cell + cell * 0.05);
        Canvas.SetTop(player, snap.PlayerY * cell + cell * 0.05);
        Panel.SetZIndex(player, 3);
        _mapCanvas.Children.Add(player);
        _mapFrame.Visibility = Visibility.Visible;
    }

    private async Task TeleportMapAsync()
    {
        if (_mapTeleport is null) return;
        if (!int.TryParse(_mapXBox.Text?.Trim(), out var x) || !int.TryParse(_mapYBox.Text?.Trim(), out var y))
        {
            ShowToast("请输入有效的 X / Y 坐标整数。", true);
            return;
        }
        try
        {
            var (ok, msg) = await _mapTeleport(x, y);
            ShowToast(string.IsNullOrWhiteSpace(msg) ? (ok ? "已传送" : "传送失败") : msg, !ok);
            RefreshOverlay();
        }
        catch (Exception ex) { ShowToast("传送失败：" + ex.Message, true); }
    }

    private void OpenMiniMap()
    {
        if (_mapProvider is null) return;
        try
        {
            if (_miniMapWindow is { IsLoaded: true })
            {
                _miniMapWindow.Activate();
                return;
            }
            var mini = new ConstructivistMiniMapWindow(_mapProvider) { Owner = this };
            mini.Closed += (_, _) => { if (ReferenceEquals(_miniMapWindow, mini)) _miniMapWindow = null; };
            _miniMapWindow = mini;
            mini.Show();
        }
        catch (Exception ex) { ShowToast("小地图打开失败：" + ex.Message, true); }
    }

    private void BuildModifierButtons()
    {
        if (_modifierButtons.Children.Count > 0) return;
        if (_rgssModifier)
        {
            _modifierButtons.Children.Add(MakeModifierButton("金钱 +10000", RgssModifier.ActionGoldAdd10000, true));
            _modifierButtons.Children.Add(MakeModifierButton("无敌", RgssModifier.ActionToggleGod));
            _modifierButtons.Children.Add(MakeModifierButton("穿墙", RgssModifier.ActionToggleWall));
            _modifierButtons.Children.Add(MakeModifierButton("不遇敌", RgssModifier.ActionToggleNoEncounter));
            // D8：G1 灰度不暴露 1×（speed_set 白名单仅 2/4；1× 由“全部恢复默认”restore_all 复位）。
            if (!_rgssG1) _modifierButtons.Children.Add(MakeModifierButton("移速 1×", RgssModifier.ActionSpeedPrefix + "1"));
            _modifierButtons.Children.Add(MakeModifierButton("移速 2×", RgssModifier.ActionSpeedPrefix + "2"));
            _modifierButtons.Children.Add(MakeModifierButton("移速 4×", RgssModifier.ActionSpeedPrefix + "4"));
            _modifierButtons.Children.Add(MakeModifierButton("全部恢复默认", RgssModifier.ActionRestoreAll));
            return;
        }
        _modifierButtons.Children.Add(MakeModifierButton("一键满级", MvMzModifier.ActionMaxLevel, true));
        _modifierButtons.Children.Add(MakeModifierButton("经验 +1000", MvMzModifier.ActionExp1000));
        _modifierButtons.Children.Add(MakeModifierButton("游戏变速 0.5×", "speed:0.5"));
        _modifierButtons.Children.Add(MakeModifierButton("1×", "speed:1"));
        _modifierButtons.Children.Add(MakeModifierButton("2×", "speed:2"));
        _modifierButtons.Children.Add(MakeModifierButton("4×", "speed:4"));
        _modifierButtons.Children.Add(MakeModifierButton("战斗失败", MvMzModifier.ActionBattleDefeat));
        _modifierButtons.Children.Add(MakeModifierButton("金币 + 满血", MvMzModifier.ActionPresetGold));
        _modifierButtons.Children.Add(MakeModifierButton("全开", MvMzModifier.ActionPresetAllOn));
        _modifierButtons.Children.Add(MakeModifierButton("我的日常★", MvMzModifier.ActionPresetDaily));
        _modifierButtons.Children.Add(MakeModifierButton("+ 新建", MvMzModifier.ActionPresetSaveDaily));
        _modifierButtons.Children.Add(MakeModifierButton("切换全部独立开关", MvMzModifier.ActionToggleSelfSwitches));
        _modifierButtons.Children.Add(MakeModifierButton("全部关闭", MvMzModifier.ActionAllOff));
        _modifierButtons.Children.Add(MakeModifierButton("全部恢复默认", MvMzModifier.ActionRestoreDefault));
    }

    private Border MakeModifierButton(string label, string action, bool primary = false)
    {
        var b = new Border
        {
            Background = primary ? Signal : Card, BorderBrush = Ink, BorderThickness = new Thickness(2),
            Padding = new Thickness(7, 4, 7, 4), Margin = new Thickness(0, 0, 5, 5), Cursor = Cursors.Hand,
            Child = new TextBlock { Text = label, Foreground = primary ? Brushes.White : Ink, FontWeight = FontWeights.Bold, FontSize = 10 }
        };
        b.MouseLeftButtonUp += async (_, _) => await RunModifierActionAsync(action);
        return b;
    }

    private async Task RunModifierActionAsync(string action)
    {
        if (_modifierExecute is null || _modifierBusy) return;
        // P1-A（M-8）：修改器动作（经验 +1000、+ 新建、独立开关切换…）非幂等，必须串行；
        // 执行期间禁用按钮，快速双击/多点只会执行一次。
        _modifierBusy = true;
        SetModifierButtonsEnabled(false);
        try
        {
            var (ok, msg) = await _modifierExecute(action);
            ShowToast(string.IsNullOrWhiteSpace(msg) ? (ok ? "已执行" : "操作失败") : msg, !ok);
            // 若恰有一次“读状态”在进行，等它结束后再刷新，避免 UI 显示执行前的旧值。
            for (var i = 0; i < 20 && _modifierStateRunning; i++) await Task.Delay(50);
            await RefreshModifierStateAsync();
            RefreshActions();
        }
        catch (Exception ex) { ShowToast("修改器操作失败：" + ex.Message, true); }
        finally
        {
            if (!_rgssModifier || _lastModifierOk) SetModifierButtonsEnabled(true);
            _modifierBusy = false;
        }
    }

    private void SetModifierButtonsEnabled(bool enabled)
    {
        try { _modifierButtons.IsEnabled = enabled; } catch { }
    }

    private async Task RefreshModifierStateAsync()
    {
        if (_modifierState is null || _modifierStateRunning) return;
        _modifierStateRunning = true;
        try
        {
            var st = await _modifierState();
            // RGSS：标题画面/未进入游戏（$game_party/$game_map/$game_player 未就绪）时按钮禁用并提示，避免可点但必然失败。
            _lastModifierOk = st is { Ok: true } && (!_rgssModifier || st.InGame);
            if (_rgssModifier) { try { _modifierButtons.IsEnabled = _lastModifierOk && !_modifierBusy; } catch { } }
            if (st is null || !st.Ok)
            {
                _modifierInfoText.Text = "修改器状态不可用：" + (st?.Error ?? "未知");
                return;
            }
            if (st.IsRgss)
            {
                if (!st.InGame)
                {
                    _modifierInfoText.Text = _rgssG1
                        ? "等待进入游戏（标题画面/尚未开始游戏）… G1 灰度仅“修改”页按钮/状态读回，实时地图/传送暂不支持"
                        : "等待进入游戏（标题画面/尚未开始游戏）… 进入后可修改 金币/无敌/穿墙/不遇敌/移速";
                    return;
                }
                _modifierInfoText.Text = $"金币 {st.Gold:N0} · 无敌 {(st.God ? "开" : "关")} · 穿墙 {(st.Wall ? "开" : "关")} · 不遇敌 {(st.NoEncounter ? "开" : "关")} · 移速 {st.Speed}× · 地图 {st.MapId} {st.MapName} ({st.PlayerX},{st.PlayerY}) · 已修改 {st.ModifiedCount} 项";
                return;
            }
            var actor = st.HasActor
                ? $"{st.ActorName} Lv.{st.Level} · EXP {st.Exp:N0} / MAX {st.MaxLevel}"
                : "当前没有可修改角色（先进入游戏/队伍）";
            _modifierInfoText.Text = $"{actor} · 游戏变速 ×{st.GameSpeed:0.##} · {(st.InBattle ? "战斗中" : "非战斗")} · 已修改 {st.ModifiedCount} 项";
        }
        catch { }
        finally { _modifierStateRunning = false; }
    }

    private void RefreshActions()
    {
        _runActions.Children.Clear(); _stateActions.Children.Clear(); _cheatActions.Children.Clear();
        IReadOnlyList<HostOverlayAction> actions;
        try { actions = _actionsProvider() ?? Array.Empty<HostOverlayAction>(); } catch { actions = Array.Empty<HostOverlayAction>(); }
        foreach (var a in actions)
        {
            var target = a.Category switch { "state" => _stateActions, "cheat" => _cheatActions, _ => _runActions };
            target.Children.Add(MakeActionTile(a));
        }
        if (_runActions.Children.Count == 0) _runActions.Children.Add(new TextBlock { Text = "当前没有可用的运行操作", Foreground = Muted, FontSize = 11 });
    }

    private Border MakeActionTile(HostOverlayAction a)
    {
        var enabled = a.Enabled;
        var bg = !enabled ? new SolidColorBrush(Color.FromRgb(0xD8, 0xCD, 0xB6)) : (a.Visual == "primary" ? Signal : (a.Visual == "danger" ? Ink : Card));
        var fg = !enabled ? Muted : ((a.Visual == "primary" || a.Visual == "danger") ? Brushes.White : Ink);
        var text = new TextBlock { Text = a.Label, Foreground = fg, FontWeight = FontWeights.Bold, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, MaxWidth = 118 };
        var tile = new Border
        {
            MinWidth = 116, MinHeight = 36, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 6, 6),
            VerticalAlignment = VerticalAlignment.Top,
            Background = bg, BorderBrush = Ink, BorderThickness = new Thickness(2), Child = text,
            Cursor = enabled ? Cursors.Hand : Cursors.Arrow, ToolTip = enabled ? null : (string.IsNullOrWhiteSpace(a.DisabledReason) ? "当前不可用" : a.DisabledReason)
        };
        // M3：导出漏译诊断等动作需要稳定的 UI 自动化 Id / 中文可访问名（TextBlock 才是 WPF 暴露的无障碍元素，Border 也同步设置）。
        AutomationProperties.SetName(text, a.Label);
        AutomationProperties.SetName(tile, a.Label);
        if (!string.IsNullOrWhiteSpace(a.AutomationId))
        {
            AutomationProperties.SetAutomationId(text, a.AutomationId);
            AutomationProperties.SetAutomationId(tile, a.AutomationId);
        }
        if (enabled) tile.MouseLeftButtonUp += async (_, _) => await ExecuteActionAsync(a);
        return tile;
    }

    private async Task ExecuteActionAsync(HostOverlayAction a)
    {
        if (!a.Enabled) { ShowToast(string.IsNullOrWhiteSpace(a.DisabledReason) ? "当前不可用" : a.DisabledReason!, true); return; }
        if (!string.IsNullOrWhiteSpace(a.Confirm))
        {
            var r = MessageBox.Show(this, a.Confirm, "GTBox", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;
        }
        try
        {
            if (a.Execute is not null) await a.Execute();
            if (!string.IsNullOrWhiteSpace(a.Toast)) ShowToast(a.Toast!);
            RefreshOverlay();
        }
        catch (Exception ex)
        {
            ShowToast("操作失败：" + ex.Message, true);
        }
    }
}

/// <summary>无主窗口时给新覆盖层预览/冒烟用的虚拟锚点（仅 --new-overlay-runtime-preview）。</summary>
public sealed class ConstructivistOverlayPreviewAnchor : IHostOverlayAnchor
{
    public bool UseExternalTopmost => true;
    public string GameRootDir => "";
    public Window? OwnerWindow => null;
    public Rect GetAreaRectDip() => new(120, 80, 980, 720);
    public Point GetCursorDip() => new(0, 0);
    public void ActivateHost() { }
    public void Attach(Window overlay) { }
    public event EventHandler? AreaChanged { add { } remove { } }
    public event EventHandler? Closed { add { } remove { } }
    public void Dispose() { }
}
