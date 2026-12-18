using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace PocEmbed;

/// <summary>POC-2：把原生游戏的窗口用 SetParent 嵌进 WPF 宿主，验证画面/缩放/关闭还原。</summary>
public sealed class EmbedWindow : Window
{
    private readonly string _game, _shot, _log;
    private ChildHost? _host;
    private Process? _proc;
    private IntPtr _gameHwnd;
    private long _styleBefore;

    public int ExitCode { get; private set; } = 3;

    public EmbedWindow(string game, string shot, string log)
    {
        _game = game; _shot = shot; _log = log;
        Title = "GTBox POC-2 · 原生游戏窗口嵌入（SetParent）";
        Width = 1200; Height = 860;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var head = new TextBlock
        {
            Text = "正在启动游戏并嵌入…",
            Margin = new Thickness(10, 8, 10, 8),
            FontSize = 14
        };
        Grid.SetRow(head, 0);
        grid.Children.Add(head);
        _host = new ChildHost();
        Grid.SetRow(_host, 1);
        grid.Children.Add(_host);
        Content = grid;
        Loaded += async (_, _) => await RunAsync();
    }

    private void L(string msg)
    {
        File.AppendAllText(_log, $"[{DateTime.Now:HH:mm:ss}] {msg}{Environment.NewLine}", Encoding.UTF8);
    }

    private async Task RunAsync()
    {
        try
        {
            L("宿主窗口就绪，游戏=" + _game);
            if (!File.Exists(_game)) { L("游戏不存在"); ExitCode = 4; Close(); return; }

            var dir = Path.GetDirectoryName(_game)!;
            _proc = Process.Start(new ProcessStartInfo(_game) { WorkingDirectory = dir, UseShellExecute = true });
            L("已启动 PID=" + _proc?.Id);

            var deadline = DateTime.UtcNow.AddSeconds(90);
            while (DateTime.UtcNow < deadline)
            {
                await Task.Delay(500);
                if (_proc is null || _proc.HasExited) { L("游戏进程退出，exit=" + _proc?.ExitCode); ExitCode = 5; Close(); return; }
                _proc.Refresh();
                if (_proc.MainWindowHandle != IntPtr.Zero) break;
            }
            _gameHwnd = _proc?.MainWindowHandle ?? IntPtr.Zero;
            if (_gameHwnd == IntPtr.Zero) { L("等不到游戏主窗口"); ExitCode = 6; Close(); return; }
            L("游戏主窗口 HWND=0x" + _gameHwnd.ToString("X"));

            _host!.LayoutUpdated += (_, _) => ResizeGame();
            var hostHwnd = _host.Hwnd;
            L("宿主子窗口 HWND=0x" + hostHwnd.ToString("X"));

            _styleBefore = GetWindowLongPtr(_gameHwnd, GWL_STYLE).ToInt64();
            L("原窗口样式 0x" + _styleBefore.ToString("X"));
            long style = _styleBefore;
            style &= ~(WS_CAPTION | WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_SYSMENU | WS_POPUP);
            style |= WS_CHILD | WS_VISIBLE | WS_CLIPCHILDREN | WS_CLIPSIBLINGS;
            SetWindowLongPtr(_gameHwnd, GWL_STYLE, new IntPtr(style));
            var prev = SetParent(_gameHwnd, hostHwnd);
            L("SetParent 结果=" + (prev != IntPtr.Zero) + " 错误码=" + Marshal.GetLastWin32Error());
            ResizeGame();
            SetForegroundWindow(_gameHwnd);
            await Task.Delay(6000);

            CaptureScreenshot();
            L("完成：HWND/父窗口 " + _gameHwnd.ToString("X") + " -> " + hostHwnd.ToString("X") +
              "，窗口矩形 " + _gameHwnd);
            ExitCode = 0;
        }
        catch (Exception ex)
        {
            L("ERROR " + ex);
            ExitCode = 2;
        }
        finally
        {
            Detach();
            try { if (_proc is { HasExited: false }) { _proc.Kill(true); L("已结束游戏进程"); } } catch (Exception ex) { L("结束进程失败 " + ex.Message); }
            Close();
            System.Windows.Application.Current?.Shutdown();
        }
    }

    private void ResizeGame()
    {
        if (_gameHwnd == IntPtr.Zero || _host is null || _host.Hwnd == IntPtr.Zero) return;
        var w = (int)Math.Max(64, _host.ActualWidth);
        var h = (int)Math.Max(64, _host.ActualHeight);
        MoveWindow(_gameHwnd, 0, 0, w, h, true);
    }

    private void Detach()
    {
        try
        {
            if (_gameHwnd != IntPtr.Zero)
            {
                SetParent(_gameHwnd, IntPtr.Zero);
                SetWindowLongPtr(_gameHwnd, GWL_STYLE, new IntPtr(_styleBefore));
                L("已解除父子关系并还原窗口样式");
            }
        }
        catch { }
    }

    private void CaptureScreenshot()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        GetWindowRect(hwnd, out var r);
        var w = Math.Max(1, r.Right - r.Left);
        var h = Math.Max(1, r.Bottom - r.Top);
        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
            g.CopyFromScreen(r.Left, r.Top, 0, 0, new System.Drawing.Size(w, h), CopyPixelOperation.SourceCopy);
        bmp.Save(_shot, ImageFormat.Png);
        L("截图已保存 " + _shot + $" ({w}x{h})");
    }

    // ── Win32 ──
    private const int GWL_STYLE = -16;
    private const long WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000, WS_MINIMIZEBOX = 0x00020000,
        WS_MAXIMIZEBOX = 0x00010000, WS_SYSMENU = 0x00080000, WS_POPUP = unchecked((int)0x80000000),
        WS_CHILD = 0x40000000, WS_VISIBLE = 0x10000000, WS_CLIPCHILDREN = 0x02000000, WS_CLIPSIBLINGS = 0x04000000;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);
    [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
    [DllImport("user32.dll")] private static extern bool MoveWindow(IntPtr hWnd, int x, int y, int nWidth, int nHeight, bool repaint);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    /// <summary>HwndHost：创建一个普通子窗口供 SetParent 使用。</summary>
    private sealed class ChildHost : System.Windows.Interop.HwndHost
    {
        private IntPtr _hwnd;
        public IntPtr Hwnd => _hwnd;
        protected override HandleRef BuildWindowCore(HandleRef hwndParent)
        {
            _hwnd = HwndSource.FromHwnd(hwndParent.Handle) is null ? IntPtr.Zero : CreateWindowEx(
                0, "static", "", (uint)(WS_CHILD | WS_VISIBLE | WS_CLIPCHILDREN | WS_CLIPSIBLINGS),
                0, 0, 100, 100, hwndParent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            return new HandleRef(this, _hwnd);
        }
        protected override void DestroyWindowCore(HandleRef hwnd) { DestroyWindow(hwnd.Handle); }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateWindowEx(uint exStyle, string className, string windowName, uint style,
            int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
    }
}
