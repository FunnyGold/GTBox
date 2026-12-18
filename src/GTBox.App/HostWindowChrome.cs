using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace GTBox.App;

/// <summary>
/// 独立宿主的 WindowChrome 辅助：最大化时贴合当前显示器工作区（不遮任务栏），
/// 使用 PerMonitorV2 下的真实显示器信息，不缓存 DPI 或工作区。
/// </summary>
public static class HostWindowChrome
{
    private static readonly ConditionalWeakTable<Window, HookRegistration> Registrations = new();

    public static void Attach(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        Registrations.GetValue(window, static w => new HookRegistration(w));
    }

    private sealed class HookRegistration
    {
        private const int WM_GETMINMAXINFO = 0x0024;
        private readonly Window _window;
        private HwndSource? _source;

        public HookRegistration(Window window)
        {
            _window = window;
            _window.SourceInitialized += OnSourceInitialized;
            _window.Closed += OnClosed;
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            var handle = new WindowInteropHelper(_window).Handle;
            if (handle == IntPtr.Zero) return;
            _source = HwndSource.FromHwnd(handle);
            _source?.AddHook(WndProc);
        }

        private void OnClosed(object? sender, EventArgs e)
        {
            _source?.RemoveHook(WndProc);
            _source = null;
            _window.SourceInitialized -= OnSourceInitialized;
            _window.Closed -= OnClosed;
        }

        private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg != WM_GETMINMAXINFO) return IntPtr.Zero;

            var monitor = MonitorFromWindow(hwnd, 2);
            if (monitor == IntPtr.Zero) return IntPtr.Zero;
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(monitor, ref info)) return IntPtr.Zero;

            var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
            mmi.ptMaxPosition.x = info.rcWork.Left - info.rcMonitor.Left;
            mmi.ptMaxPosition.y = info.rcWork.Top - info.rcMonitor.Top;
            mmi.ptMaxSize.x = info.rcWork.Right - info.rcWork.Left;
            mmi.ptMaxSize.y = info.rcWork.Bottom - info.rcWork.Top;
            Marshal.StructureToPtr(mmi, lParam, true);
            handled = true;
            return IntPtr.Zero;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int x;
        public int y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
}
