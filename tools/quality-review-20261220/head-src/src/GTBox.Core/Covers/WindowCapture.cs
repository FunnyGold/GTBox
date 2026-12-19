using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GTBox.Core.Covers;

/// <summary>抓到的一帧（BGRA，行优先，从上到下）。</summary>
public sealed class CapturedFrame
{
    public int Width { get; init; }
    public int Height { get; init; }
    public byte[] Bgra { get; init; } = Array.Empty<byte>();
    /// <summary>平均亮度 0-255。</summary>
    public double Luma { get; init; }
    /// <summary>相邻像素差的平均值，越大越"有内容"（纯色/黑屏接近 0）。</summary>
    public double EdgeEnergy { get; init; }
    /// <summary>和前一帧的差异比例（0-1）。</summary>
    public double DiffFromPrevious { get; set; }
    public bool FromPrintWindow { get; init; }

    public bool LooksBlank => Luma < 12 || EdgeEnergy < 1.2;
    public override string ToString() =>
        $"{Width}x{Height} 亮度 {Luma:F0} 细节 {EdgeEnergy:F1} 变化 {DiffFromPrevious:P0}";
}

/// <summary>等待「画面稳定」的参数。</summary>
public sealed class CaptureReadiness
{
    public TimeSpan MinWait { get; set; } = TimeSpan.FromSeconds(4);
    public TimeSpan MaxWait { get; set; } = TimeSpan.FromSeconds(30);
    public TimeSpan Interval { get; set; } = TimeSpan.FromMilliseconds(500);
    public int StableFrames { get; set; } = 3;
    public double DiffThreshold { get; set; } = 0.02;
    public double MinLuma { get; set; } = 20;
}

/// <summary>
/// 抓游戏窗口的画面。用屏幕 BitBlt 为主（D3D/Chromium 都能抓，但要求窗口在前台），
/// PrintWindow 作为后台兜底（老 GDI 游戏有效，新游戏常全黑）。
/// 不依赖 System.Drawing / WinRT，纯 P/Invoke。
/// </summary>
public static class WindowCapture
{
    private const int SRCCOPY = 0x00CC0020;
    private const int CAPTUREBLT = 0x40000000;
    private const uint PW_RENDERFULLCONTENT = 0x2;
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x00000080;
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private const int SW_RESTORE = 9;
    private static readonly IntPtr DPI_PMV2 = new(-4);

    // ───────────────────────── 找窗口 ─────────────────────────

    /// <summary>在指定进程里找「最像游戏主窗口」的顶层窗口。</summary>
    public static IntPtr FindGameWindow(int pid)
    {
        IntPtr best = IntPtr.Zero;
        long bestArea = 0;
        var prev = SetThreadDpiAwarenessContext(DPI_PMV2);
        try
        {
            EnumWindows((hwnd, _) =>
            {
                GetWindowThreadProcessId(hwnd, out var winPid);
                if (winPid != pid) return true;
                if (!IsWindowVisible(hwnd) || IsIconic(hwnd)) return true;
                if (GetWindow(hwnd, 4 /*GW_OWNER*/) != IntPtr.Zero) return true;
                var ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
                if ((ex & WS_EX_TOOLWINDOW) != 0) return true;
                if (!TryGetWindowBounds(hwnd, out var w, out var h)) return true;
                if ((long)w * h > bestArea) { bestArea = (long)w * h; best = hwnd; }
                return true;
            }, IntPtr.Zero);
        }
        finally { SetThreadDpiAwarenessContext(prev); }

        if (best != IntPtr.Zero) return best;

        // 兜底：有些引擎的主窗口带 owner 或工具窗口样式，第二轮放宽条件
        prev = SetThreadDpiAwarenessContext(DPI_PMV2);
        try
        {
            EnumWindows((hwnd, _) =>
            {
                GetWindowThreadProcessId(hwnd, out var winPid);
                if (winPid != pid) return true;
                if (!IsWindowVisible(hwnd) || IsIconic(hwnd)) return true;
                if (!TryGetWindowBounds(hwnd, out var w, out var h)) return true;
                if ((long)w * h > bestArea) { bestArea = (long)w * h; best = hwnd; }
                return true;
            }, IntPtr.Zero);
        }
        finally { SetThreadDpiAwarenessContext(prev); }
        return best;
    }

    /// <summary>把窗口提到前台并恢复（最小化时）。</summary>
    public static bool TryBringToForeground(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return false;
        try
        {
            if (IsIconic(hwnd)) ShowWindow(hwnd, SW_RESTORE);
            if (GetForegroundWindow() == hwnd) return true;
            SetForegroundWindow(hwnd);
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 1500)
            {
                if (GetForegroundWindow() == hwnd) return true;
                Thread.Sleep(100);
            }
        }
        catch { }
        return GetForegroundWindow() == hwnd;
    }

    public static bool IsForeground(IntPtr hwnd) => hwnd != IntPtr.Zero && GetForegroundWindow() == hwnd;

    /// <summary>窗口是否还活着、可见、没最小化。</summary>
    public static bool IsCapturable(IntPtr hwnd)
        => hwnd != IntPtr.Zero && IsWindow(hwnd) && IsWindowVisible(hwnd) && !IsIconic(hwnd);

    // ───────────────────────── 抓帧 ─────────────────────────

    public static CapturedFrame? Capture(IntPtr hwnd)
    {
        if (!IsCapturable(hwnd)) return null;
        var prev = SetThreadDpiAwarenessContext(DPI_PMV2);
        try
        {
            if (!TryGetWindowBounds(hwnd, out var w, out var h, out var left, out var top)) return null;
            if (w < 32 || h < 32) return null;

            // 1) 前台 → 直接截屏幕上的这块区域（对所有渲染方式都有效）
            if (IsForeground(hwnd))
            {
                var frame = CaptureScreenRegion(left, top, w, h);
                if (frame is not null && !frame.LooksBlank) return frame;
            }

            // 2) 后台兜底：PrintWindow（DWM 渲染的窗口会画得出来）
            return CaptureWithPrintWindow(hwnd);
        }
        catch { return null; }
        finally { SetThreadDpiAwarenessContext(prev); }
    }

    private static bool TryGetWindowBounds(IntPtr hwnd, out int w, out int h)
        => TryGetWindowBounds(hwnd, out w, out h, out _, out _);

    private static bool TryGetWindowBounds(IntPtr hwnd, out int w, out int h, out int left, out int top)
    {
        w = h = left = top = 0;
        if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out var rect,
                Marshal.SizeOf<RECT>()) == 0 && rect.Right > rect.Left && rect.Bottom > rect.Top)
        {
            left = rect.Left; top = rect.Top; w = rect.Right - rect.Left; h = rect.Bottom - rect.Top;
            return true;
        }
        if (GetWindowRect(hwnd, out rect) && rect.Right > rect.Left && rect.Bottom > rect.Top)
        {
            left = rect.Left; top = rect.Top; w = rect.Right - rect.Left; h = rect.Bottom - rect.Top;
            return true;
        }
        return false;
    }

    /// <summary>从屏幕指定矩形抓一帧。</summary>
    public static CapturedFrame? CaptureScreenRegion(int left, int top, int width, int height)
    {
        var prev = SetThreadDpiAwarenessContext(DPI_PMV2);
        var screenDc = GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero) { SetThreadDpiAwarenessContext(prev); return null; }
        var memDc = CreateCompatibleDC(screenDc);
        IntPtr dib = IntPtr.Zero, oldObj = IntPtr.Zero;
        try
        {
            var info = new BITMAPINFO
            {
                bmiHeader = new BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                    biWidth = width,
                    biHeight = -height,            // 负数 = 从上到下
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = 0             // BI_RGB
                }
            };
            dib = CreateDIBSection(memDc, ref info, 0, out var bits, IntPtr.Zero, 0);
            if (dib == IntPtr.Zero) return null;
            oldObj = SelectObject(memDc, dib);

            var ok = BitBlt(memDc, 0, 0, width, height, screenDc, left, top, SRCCOPY | CAPTUREBLT);
            if (!ok) return null;

            var size = width * height * 4;
            var buffer = new byte[size];
            Marshal.Copy(bits, buffer, 0, size);
            return Build(buffer, width, height, false);
        }
        catch { return null; }
        finally
        {
            if (oldObj != IntPtr.Zero) SelectObject(memDc, oldObj);
            if (dib != IntPtr.Zero) DeleteObject(dib);
            DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
            SetThreadDpiAwarenessContext(prev);
        }
    }

    private static CapturedFrame? CaptureWithPrintWindow(IntPtr hwnd)
    {
        if (!TryGetWindowBounds(hwnd, out var w, out var h)) return null;
        if (w <= 0 || h <= 0) return null;

        var screenDc = GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero) return null;
        var memDc = CreateCompatibleDC(screenDc);
        IntPtr dib = IntPtr.Zero, oldObj = IntPtr.Zero;
        try
        {
            var info = new BITMAPINFO
            {
                bmiHeader = new BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                    biWidth = w,
                    biHeight = -h,
                    biPlanes = 1,
                    biBitCount = 32
                }
            };
            dib = CreateDIBSection(memDc, ref info, 0, out var bits, IntPtr.Zero, 0);
            if (dib == IntPtr.Zero) return null;
            oldObj = SelectObject(memDc, dib);
            if (!PrintWindow(hwnd, memDc, PW_RENDERFULLCONTENT)) return null;

            var size = w * h * 4;
            var buffer = new byte[size];
            Marshal.Copy(bits, buffer, 0, size);
            var frame = Build(buffer, w, h, true);
            return frame.LooksBlank ? null : frame;
        }
        catch { return null; }
        finally
        {
            if (oldObj != IntPtr.Zero) SelectObject(memDc, oldObj);
            if (dib != IntPtr.Zero) DeleteObject(dib);
            DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private static CapturedFrame Build(byte[] bgra, int w, int h, bool fromPrint)
    {
        double sum = 0, edges = 0;
        long n = 0, en = 0;
        // 每 4 个像素取一个，够用又省时间
        for (int y = 0; y < h; y += 2)
        {
            for (int x = 0; x < w; x += 2)
            {
                var i = (y * w + x) * 4;
                var luma = 0.114 * bgra[i] + 0.587 * bgra[i + 1] + 0.299 * bgra[i + 2];
                sum += luma; n++;
                if (x + 2 < w)
                {
                    var j = (y * w + x + 2) * 4;
                    var luma2 = 0.114 * bgra[j] + 0.587 * bgra[j + 1] + 0.299 * bgra[j + 2];
                    edges += Math.Abs(luma2 - luma); en++;
                }
            }
        }
        return new CapturedFrame
        {
            Width = w, Height = h, Bgra = bgra, FromPrintWindow = fromPrint,
            Luma = n == 0 ? 0 : sum / n,
            EdgeEnergy = en == 0 ? 0 : edges / en
        };
    }

    /// <summary>按降采样网格比较两帧的差异比例（0-1）。</summary>
    public static double Diff(CapturedFrame a, CapturedFrame b)
    {
        if (a.Width != b.Width || a.Height != b.Height) return 1;
        const int gx = 48, gy = 27;
        int changed = 0, total = 0;
        for (int gyi = 0; gyi < gy; gyi++)
        {
            for (int gxi = 0; gxi < gx; gxi++)
            {
                var x = gxi * a.Width / gx;
                var y = gyi * a.Height / gy;
                var i = (y * a.Width + x) * 4;
                var d = Math.Abs(a.Bgra[i] - b.Bgra[i]) + Math.Abs(a.Bgra[i + 1] - b.Bgra[i + 1]) +
                        Math.Abs(a.Bgra[i + 2] - b.Bgra[i + 2]);
                if (d > 24) changed++;
                total++;
            }
        }
        return total == 0 ? 1 : (double)changed / total;
    }

    /// <summary>
    /// 等画面「亮起来并稳定」：连续 N 帧变化小于阈值、且不是黑屏。
    /// 返回细节最丰富的一帧；超时就返回最后一个非空帧。
    /// </summary>
    public static (CapturedFrame? frame, string log) WaitForStableFrame(
        IntPtr hwnd, CaptureReadiness? options = null, CancellationToken ct = default)
    {
        var opt = options ?? new CaptureReadiness();
        var log = new System.Text.StringBuilder();
        var sw = Stopwatch.StartNew();
        CapturedFrame? prev = null;
        CapturedFrame? best = null;
        var stable = 0;
        var samples = 0;

        while (sw.Elapsed < opt.MaxWait && !ct.IsCancellationRequested)
        {
            if (!IsCapturable(hwnd)) { log.Append("窗口不可见/最小化；"); Thread.Sleep(300); continue; }

            var frame = Capture(hwnd);
            samples++;
            if (frame is null) { log.Append("抓帧失败；"); Thread.Sleep((int)opt.Interval.TotalMilliseconds); continue; }
            if (prev is not null) frame.DiffFromPrevious = Diff(prev, frame);
            prev = frame;

            var settled = sw.Elapsed >= opt.MinWait
                          && frame.DiffFromPrevious <= opt.DiffThreshold
                          && frame.Luma >= opt.MinLuma;
            if (settled) stable++; else stable = 0;

            if (!frame.LooksBlank && (best is null || frame.EdgeEnergy > best.EdgeEnergy)) best = frame;

            if (stable >= opt.StableFrames && best is not null)
            {
                log.Append($"稳定（{samples} 次采样，{sw.ElapsedMilliseconds} ms）；");
                return (best, log.ToString());
            }

            Thread.Sleep((int)opt.Interval.TotalMilliseconds);
        }

        if (best is not null) log.Append($"超时，用最清晰的一帧（{samples} 次采样）；");
        else log.Append($"超时且没有可用画面（{samples} 次采样）；");
        return (best, log.ToString());
    }

    // ───────────────────────── P/Invoke ─────────────────────────

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public BITMAPINFOHEADER bmiHeader;
        public uint bmiColors;
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO info, uint usage,
        out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT value, int size);
}
