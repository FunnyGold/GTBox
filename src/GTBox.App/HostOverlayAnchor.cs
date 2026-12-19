using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GTBox.Core.Covers;

namespace GTBox.App;

/// <summary>
/// 覆盖层的宿主锚点：只隔离“相对谁定位/跟随、焦点还给谁、游戏目录、是否外部置顶”。
/// UI、页签、确认、引导与动作模型由新前端 ConstructivistHostOverlayWindow 统一负责。
/// </summary>
public interface IHostOverlayAnchor : IDisposable
{
    bool UseExternalTopmost { get; }
    string GameRootDir { get; }
    Window? OwnerWindow { get; }
    Rect GetAreaRectDip();
    Point GetCursorDip();
    void ActivateHost();
    void Attach(Window overlay);
    event EventHandler? AreaChanged;
    event EventHandler? Closed;
}

/// <summary>WPF 宿主窗口内的内容区域锚点；为新前端 ConstructivistHostOverlayWindow 提供定位/DPI/焦点行为。</summary>
public sealed class WpfHostAnchor : IHostOverlayAnchor
{
    private readonly Window _host;
    private readonly FrameworkElement _hostArea;
    private bool _attached;
    private bool _disposed;

    public bool UseExternalTopmost => false;
    public Window? OwnerWindow => _host;

    public string GameRootDir
    {
        get
        {
            try
            {
                if (_host is RuntimeHostWindow r) return r.Game.RootDir;
                if (_host is NativeHostWindow n) return n.Game.RootDir;
                return "";
            }
            catch { return ""; }
        }
    }

    public event EventHandler? AreaChanged;
    public event EventHandler? Closed;

    public WpfHostAnchor(Window host, FrameworkElement hostArea)
    {
        _host = host;
        _hostArea = hostArea;
    }

    public void Attach(Window overlay)
    {
        if (_disposed || _attached) return;
        _ = overlay;
        _attached = true;
        _host.SizeChanged += OnHostSizeChanged;
        _host.LocationChanged += OnHostLocationChanged;
        _host.StateChanged += OnHostStateChanged;
        _host.Closed += OnHostClosed;
    }

    public Rect GetAreaRectDip()
    {
        try
        {
            var p = _hostArea.PointToScreen(new Point(0, 0));
            var source = PresentationSource.FromVisual(_host);
            if (source?.CompositionTarget is not null)
                p = source.CompositionTarget.TransformFromDevice.Transform(p);
            return new Rect(p.X, p.Y, _hostArea.ActualWidth, _hostArea.ActualHeight);
        }
        catch
        {
            return new Rect(_host.Left, _host.Top, Math.Max(1, _host.ActualWidth), Math.Max(1, _host.ActualHeight));
        }
    }

    public Point GetCursorDip()
    {
        GetCursorPos(out var p);
        var pt = new Point(p.X, p.Y);
        var source = PresentationSource.FromVisual(_host);
        if (source?.CompositionTarget is not null) pt = source.CompositionTarget.TransformFromDevice.Transform(pt);
        return pt;
    }

    // P1-A（M-7）：原生宿主里把焦点直接还给嵌入的游戏子窗口（WPF 层的鼠标事件被子窗口遮住收不到）；
    // 其它 WPF 宿主（WebView2 运行时）恢复宿主窗口本身即可。
    public void ActivateHost()
    {
        try
        {
            if (_host is NativeHostWindow native) native.FocusGameFromOverlay();
            else _host.Activate();
        }
        catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (!_attached) return;
        _attached = false;
        _host.SizeChanged -= OnHostSizeChanged;
        _host.LocationChanged -= OnHostLocationChanged;
        _host.StateChanged -= OnHostStateChanged;
        _host.Closed -= OnHostClosed;
    }

    private void OnHostSizeChanged(object? sender, SizeChangedEventArgs e) => AreaChanged?.Invoke(this, EventArgs.Empty);
    private void OnHostLocationChanged(object? sender, EventArgs e) => AreaChanged?.Invoke(this, EventArgs.Empty);
    private void OnHostStateChanged(object? sender, EventArgs e) => AreaChanged?.Invoke(this, EventArgs.Empty);
    private void OnHostClosed(object? sender, EventArgs e) => Closed?.Invoke(this, EventArgs.Empty);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }
}

/// <summary>
/// 外部 Electron 游戏窗口的锚点：不创建/嵌入 WPF 宿主窗口，按进程找到主窗口并用客户区定位。
/// 窗口尚未出现或是最小化时暂用主屏工作区；进程退出时触发 Closed。
/// </summary>
public sealed class ElectronWindowAnchor : IHostOverlayAnchor
{
    private static readonly IntPtr PerMonitorV2 = new(-4);
    private readonly string _gameRootDir;
    private int _processId;
    private Func<bool>? _hasExited;
    private Func<IntPtr>? _mainWindowHandleHint;
    private Window? _overlay;
    private DispatcherTimer? _timer;
    private IntPtr _hwnd;
    private Rect _lastArea;
    private bool _bound;
    private bool _attached;
    private bool _disposed;
    private bool _closedRaised;

    public bool UseExternalTopmost => true;
    public Window? OwnerWindow => Application.Current?.MainWindow;
    public string GameRootDir => _gameRootDir;

    public event EventHandler? AreaChanged;
    public event EventHandler? Closed;

    public ElectronWindowAnchor(string gameRootDir)
    {
        _gameRootDir = gameRootDir ?? "";
        _lastArea = GetFallbackArea();
    }

    /// <summary>ElectronRuntimeSession 返回后绑定到它；等待调试端口期间仍先用工作区兜底显示。</summary>
    public void Bind(int processId, Func<bool> hasExited, Func<IntPtr>? mainWindowHandle = null)
    {
        if (_disposed) return;
        _processId = processId;
        _hasExited = hasExited;
        _mainWindowHandleHint = mainWindowHandle;
        _bound = true;
        RefreshArea(raiseIfChanged: true);
    }

    public void Attach(Window overlay)
    {
        if (_disposed || _attached) return;
        _attached = true;
        _overlay = overlay;
        if (_bound) RefreshArea(raiseIfChanged: true);
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _timer.Tick += OnTick;
        _timer.Start();
    }

    public Rect GetAreaRectDip()
    {
        if (_lastArea.Width > 1 && _lastArea.Height > 1) return _lastArea;
        return GetFallbackArea();
    }

    public Point GetCursorDip()
    {
        var prev = SetThreadDpiAwarenessContext(PerMonitorV2);
        try
        {
            if (!GetCursorPos(out var p)) return new Point(0, 0);
            var pt = new Point(p.X, p.Y);
            if (_overlay is not null)
            {
                var source = PresentationSource.FromVisual(_overlay);
                if (source?.CompositionTarget is not null)
                    return source.CompositionTarget.TransformFromDevice.Transform(pt);
                var hwnd = new WindowInteropHelper(_overlay).Handle;
                var dpi = hwnd != IntPtr.Zero ? GetDpiForWindow(hwnd) : 0;
                if (dpi > 0) return new Point(pt.X * 96.0 / dpi, pt.Y * 96.0 / dpi);
            }
            return pt;
        }
        catch { return new Point(0, 0); }
        finally { SetThreadDpiAwarenessContext(prev); }
    }

    public void ActivateHost()
    {
        var hwnd = _hwnd;
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;
        try { SetForegroundWindow(hwnd); } catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopTimer();
        _overlay = null;
        _hasExited = null;
        _mainWindowHandleHint = null;
        AreaChanged = null;
        Closed = null;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (_disposed || !_bound) return;
        try
        {
            if (_hasExited is not null && _hasExited())
            {
                RaiseClosed();
                return;
            }
            RefreshArea(raiseIfChanged: true);
        }
        catch { /* 窗口切换/进程退出的瞬时异常不影响后续轮询 */ }
    }

    private void RefreshArea(bool raiseIfChanged)
    {
        if (_disposed) return;
        var area = GetFallbackArea();
        if (_bound)
        {
            if (_hasExited is not null && _hasExited())
            {
                RaiseClosed();
                return;
            }
            IntPtr found = IntPtr.Zero;
            try { found = WindowCapture.FindGameWindow(_processId); } catch { }
            if (found == IntPtr.Zero && _mainWindowHandleHint is not null)
            {
                try
                {
                    var hinted = _mainWindowHandleHint();
                    if (hinted != IntPtr.Zero && IsWindow(hinted)) found = hinted;
                }
                catch { }
            }
            if (found != IntPtr.Zero) _hwnd = found;
            else if (_hwnd != IntPtr.Zero && !IsWindow(_hwnd)) _hwnd = IntPtr.Zero;

            if (_hwnd != IntPtr.Zero && IsWindowVisible(_hwnd) && !IsIconic(_hwnd)
                && TryGetClientAreaDip(_hwnd, out var client))
                area = client;
        }
        if (_lastArea.Equals(area)) return;
        _lastArea = area;
        if (raiseIfChanged) AreaChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RaiseClosed()
    {
        if (_closedRaised || _disposed) return;
        _closedRaised = true;
        StopTimer();
        Closed?.Invoke(this, EventArgs.Empty);
    }

    private void StopTimer()
    {
        if (_timer is null) return;
        _timer.Tick -= OnTick;
        _timer.Stop();
        _timer = null;
    }

    private static Rect GetFallbackArea()
    {
        var area = SystemParameters.WorkArea;
        if (double.IsNaN(area.Width) || double.IsNaN(area.Height) || area.Width <= 1 || area.Height <= 1)
            return new Rect(0, 0, 1280, 720);
        return area;
    }

    private static bool TryGetClientAreaDip(IntPtr hwnd, out Rect rect)
    {
        rect = Rect.Empty;
        if (hwnd == IntPtr.Zero) return false;
        var prev = SetThreadDpiAwarenessContext(PerMonitorV2);
        try
        {
            if (!GetClientRect(hwnd, out var rc)) return false;
            var origin = new POINT { X = 0, Y = 0 };
            if (!ClientToScreen(hwnd, ref origin)) return false;
            var w = rc.Right - rc.Left;
            var h = rc.Bottom - rc.Top;
            if (w < 1 || h < 1) return false;
            var dpi = GetDpiForWindow(hwnd);
            var scale = dpi > 0 ? dpi / 96.0 : 1.0;
            rect = new Rect(origin.X / scale, origin.Y / scale, w / scale, h / scale);
            return true;
        }
        catch { return false; }
        finally { SetThreadDpiAwarenessContext(prev); }
    }

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }
}
