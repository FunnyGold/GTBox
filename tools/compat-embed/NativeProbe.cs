using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace EmbedProbe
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

    public static class NativeProbe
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
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd, int x, int y, int w, int h, bool repaint);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int index);

        public static string Hex(IntPtr h) { return "0x" + h.ToInt64().ToString("X"); }

        public static WinInfo Info(IntPtr h, bool topLevel)
        {
            var wi = new WinInfo();
            wi.hwnd = Hex(h); wi.hwndValue = h.ToInt64(); wi.isTopLevel = topLevel;
            try
            {
                uint pid; GetWindowThreadProcessId(h, out pid); wi.pid = pid;
                try { var p = Process.GetProcessById((int)pid); wi.process = p.ProcessName; p.Dispose(); } catch { }
                var sb = new StringBuilder(512); GetWindowText(h, sb, sb.Capacity); wi.title = sb.ToString();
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

        public static WinInfo[] TopWindowsOf(int[] pids)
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

        public static WinInfo[] WindowsOf(int pid)
        {
            var raw = new List<IntPtr>();
            EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == (uint)pid) raw.Add(h); return true; }, IntPtr.Zero);
            var list = new List<WinInfo>();
            foreach (var h in raw) list.Add(Info(h, true));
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
    }
}
