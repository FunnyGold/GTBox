using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace CompatTriage
{
    public sealed class WinInfo
    {
        public string hwnd { get; set; }
        public long hwndValue { get; set; }
        public uint pid { get; set; }
        public string process { get; set; }
        public string title { get; set; }
        public string cls { get; set; }
        public bool visible { get; set; }
        public bool enabled { get; set; }
        public bool iconic { get; set; }
        public bool zoomed { get; set; }
        public bool isTopLevel { get; set; }
        public string parent { get; set; }
        public string owner { get; set; }
        public string style { get; set; }
        public string exStyle { get; set; }
        public int[] rect { get; set; }
        public int[] client { get; set; }
        public int[] clientScreen { get; set; }
        public WinInfo()
        {
            hwnd = ""; process = ""; title = ""; cls = ""; parent = ""; owner = ""; style = ""; exStyle = "";
            rect = new int[4]; client = new int[4]; clientScreen = new int[4];
        }
    }

    public sealed class ShotStats
    {
        public int width { get; set; }
        public int height { get; set; }
        public double meanLuma { get; set; }
        public double stdLuma { get; set; }
        public double darkRatio { get; set; }
        public double nearWhiteRatio { get; set; }
        public int distinctColors { get; set; }
        public double aspect { get; set; }
    }

    /// <summary>兼容性 triage 的只读 Win32 探针：枚举窗口、截屏、像素统计、发送 WM_CLOSE。
    /// 仅用于本次 triage 自己启动的隔离样本进程。</summary>
    public static class WinProbe
    {
        public struct RECT { public int Left, Top, Right, Bottom; }
        public struct POINT { public int X, Y; }
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int n);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hWnd, ref POINT pt);
        [DllImport("user32.dll")] public static extern IntPtr GetParent(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd, int x, int y, int w, int h, bool repaint);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, uint zero);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();

        public static string Hex(IntPtr h) { return "0x" + h.ToInt64().ToString("X"); }

        public static WinInfo Info(IntPtr h, bool topLevel)
        {
            var wi = new WinInfo();
            try
            {
                wi.hwnd = Hex(h); wi.hwndValue = h.ToInt64(); wi.isTopLevel = topLevel;
                try
                {
                    uint pid; GetWindowThreadProcessId(h, out pid); wi.pid = pid;
                    try { var p = Process.GetProcessById((int)pid); wi.process = p.ProcessName; p.Dispose(); } catch { }
                }
                catch { }
                var sb = new StringBuilder(1024); GetWindowText(h, sb, sb.Capacity); wi.title = sb.ToString();
                sb = new StringBuilder(256); GetClassName(h, sb, sb.Capacity); wi.cls = sb.ToString();
                wi.visible = IsWindowVisible(h);
                wi.enabled = IsWindowEnabled(h);
                wi.iconic = IsIconic(h);
                wi.zoomed = IsZoomed(h);
                RECT r; if (GetWindowRect(h, out r)) wi.rect = new[] { r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top };
                RECT cr;
                if (GetClientRect(h, out cr))
                {
                    wi.client = new[] { 0, 0, cr.Right - cr.Left, cr.Bottom - cr.Top };
                    POINT pt = new POINT(); pt.X = 0; pt.Y = 0;
                    if (ClientToScreen(h, ref pt)) wi.clientScreen = new[] { pt.X, pt.Y, cr.Right - cr.Left, cr.Bottom - cr.Top };
                }
                wi.parent = Hex(GetParent(h));
                wi.owner = Hex(GetWindow(h, 4));
                long st = GetWindowLongPtr(h, -16).ToInt64(); long ex = GetWindowLongPtr(h, -20).ToInt64();
                wi.style = "0x" + st.ToString("X8"); wi.exStyle = "0x" + ex.ToString("X8");
            }
            catch { }
            return wi;
        }

        public static WinInfo[] TopWindows()
        {
            var raw = new List<IntPtr>();
            EnumWindows((h, l) => { raw.Add(h); return true; }, IntPtr.Zero);
            var list = new List<WinInfo>();
            foreach (var h in raw) list.Add(Info(h, true));
            return list.ToArray();
        }

        public static WinInfo[] WindowsOf(int[] pids)
        {
            var set = new HashSet<uint>();
            foreach (var p in pids) set.Add((uint)p);
            var list = new List<WinInfo>();
            EnumWindows((h, l) =>
            {
                uint p; GetWindowThreadProcessId(h, out p);
                if (set.Contains(p)) list.Add(Info(h, true));
                return true;
            }, IntPtr.Zero);
            return list.ToArray();
        }

        public static WinInfo[] ChildrenOf(long parentHwnd)
        {
            var parent = new IntPtr(parentHwnd);
            var raw = new List<IntPtr>();
            EnumChildWindows(parent, (h, l) => { raw.Add(h); return true; }, IntPtr.Zero);
            var list = new List<WinInfo>();
            foreach (var h in raw) list.Add(Info(h, false));
            return list.ToArray();
        }

        /// <summary>把窗口置前并按窗口外框截屏（真实屏幕像素，不是游戏自报分辨率）。
        /// 对最小化窗口先恢复；失败返回 false。</summary>
        public static bool Capture(IntPtr h, string path, bool printFallback)
        {
            RECT r;
            if (!GetWindowRect(h, out r)) return false;
            int w = r.Right - r.Left, ht = r.Bottom - r.Top;
            if (w <= 0 || ht <= 0) return false;
            if (IsIconic(h)) ShowWindow(h, 9);
            ActivateWindow(h);
            // 临时置顶：避免被别的窗口遮挡而截到遮挡物；截完恢复非置顶。
            SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0040);
            Thread.Sleep(550);
            GetWindowRect(h, out r);
            w = r.Right - r.Left; ht = r.Bottom - r.Top;
            if (w <= 0 || ht <= 0) return false;
            try { SetWindowPos(h, new IntPtr(-2), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); } catch { }
            using (var bmp = new Bitmap(w, ht, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    try { g.CopyFromScreen(r.Left, r.Top, 0, 0, new Size(w, ht), CopyPixelOperation.SourceCopy); } catch { }
                }
                bool mostlyBlack = MeanLuma(bmp) < 3.0;
                if (mostlyBlack && printFallback)
                {
                    try
                    {
                        using (var b2 = new Bitmap(w, ht, PixelFormat.Format32bppArgb))
                        {
                            using (var g2 = Graphics.FromImage(b2)) { IntPtr hdc = g2.GetHdc(); PrintWindow(h, hdc, 2); g2.ReleaseHdc(hdc); }
                            if (MeanLuma(b2) > MeanLuma(bmp)) b2.Save(path, ImageFormat.Png);
                            else bmp.Save(path, ImageFormat.Png);
                        }
                    }
                    catch { bmp.Save(path, ImageFormat.Png); }
                }
                else bmp.Save(path, ImageFormat.Png);
            }
            return true;
        }

        public static bool CaptureWindowRect(IntPtr host, int x, int y, int w, int ht, string path)
        {
            // host 参数用于确认宿主窗口仍存在；坐标是屏幕绝对坐标。
            if (host != IntPtr.Zero && !IsWindow(host)) return false;
            if (w <= 0 || ht <= 0) return false;
            using (var bmp = new Bitmap(w, ht, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    try { g.CopyFromScreen(x, y, 0, 0, new Size(w, ht), CopyPixelOperation.SourceCopy); } catch { return false; }
                }
                bmp.Save(path, ImageFormat.Png);
            }
            return true;
        }

        public static double MeanLuma(Bitmap bmp)
        {
            int stepx = Math.Max(1, bmp.Width / 80), stepy = Math.Max(1, bmp.Height / 50);
            double sum = 0; int n = 0;
            for (int y = 0; y < bmp.Height; y += stepy)
                for (int x = 0; x < bmp.Width; x += stepx)
                {
                    Color c = bmp.GetPixel(x, y);
                    sum += 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B; n++;
                }
            return n == 0 ? 0 : sum / n;
        }

        public static ShotStats Stats(string path)
        {
            var st = new ShotStats();
            using (var bmp = new Bitmap(path))
            {
                st.width = bmp.Width; st.height = bmp.Height;
                st.aspect = bmp.Height > 0 ? Math.Round((double)bmp.Width / bmp.Height, 4) : 0;
                int stepx = Math.Max(1, bmp.Width / 160), stepy = Math.Max(1, bmp.Height / 100);
                double sum = 0, sum2 = 0; int n = 0, dark = 0, white = 0;
                var distinct = new HashSet<int>();
                for (int y = 0; y < bmp.Height; y += stepy)
                    for (int x = 0; x < bmp.Width; x += stepx)
                    {
                        Color c = bmp.GetPixel(x, y);
                        double l = 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
                        sum += l; sum2 += l * l; n++;
                        if (l < 8) dark++;
                        if (l > 245) white++;
                        distinct.Add(((c.R >> 3) << 10) | ((c.G >> 3) << 5) | (c.B >> 3));
                    }
                st.meanLuma = n == 0 ? 0 : Math.Round(sum / n, 2);
                double variance = n == 0 ? 0 : Math.Max(0, sum2 / n - (sum / n) * (sum / n));
                st.stdLuma = Math.Round(Math.Sqrt(variance), 2);
                st.darkRatio = n == 0 ? 0 : Math.Round((double)dark / n, 4);
                st.nearWhiteRatio = n == 0 ? 0 : Math.Round((double)white / n, 4);
                st.distinctColors = distinct.Count;
            }
            return st;
        }

        public static bool CloseWindow(long hwndValue)
        {
            return PostMessage(new IntPtr(hwndValue), 0x0010, IntPtr.Zero, IntPtr.Zero);
        }

        public static void RealClick(int x, int y)
        {
            SetCursorPos(x, y);
            Thread.Sleep(120);
            mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
            Thread.Sleep(60);
            mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
        }

        public static bool ActivateWindow(IntPtr h)
        {
            if (IsIconic(h)) ShowWindow(h, 9);
            uint fgThread = 0;
            IntPtr fg = GetForegroundWindow();
            if (fg != IntPtr.Zero)
            {
                uint fgPid;
                fgThread = GetWindowThreadProcessId(fg, out fgPid);
            }
            uint ourThread = GetCurrentThreadId();
            bool attached = false;
            if (fgThread != 0 && fgThread != ourThread) attached = AttachThreadInput(ourThread, fgThread, true);
            bool ok = SetForegroundWindow(h);
            BringWindowToTop(h);
            if (attached) AttachThreadInput(ourThread, fgThread, false);
            return ok;
        }
    }
}
