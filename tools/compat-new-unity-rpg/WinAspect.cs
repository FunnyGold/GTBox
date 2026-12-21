// compat-aspect window-tree probe (C# 5 compatible; loaded by Windows PowerShell 5.1 Add-Type).
// Read-only Win32 inspection for isolated test copies. Used by probe-direct.ps1 / run-real.ps1.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace CompatAspect
{
    public sealed class AspectWin
    {
        public long hwndValue { get; set; }
        public string hwnd { get; set; }
        public int pid { get; set; }
        public int tid { get; set; }
        public string cls { get; set; }
        public string title { get; set; }
        public bool visible { get; set; }
        public bool iconic { get; set; }
        public bool zoomed { get; set; }
        public bool enabled { get; set; }
        public bool topLevel { get; set; }
        public int depth { get; set; }
        public string parent { get; set; }
        public string owner { get; set; }
        public string rootOwner { get; set; }
        public string style { get; set; }
        public string exStyle { get; set; }
        public int[] rect { get; set; }          // L,T,W,H (window rect)
        public int[] client { get; set; }        // client W,H
        public int[] clientOrigin { get; set; }  // screen X,Y of client origin
        public AspectWin()
        {
            hwnd = ""; cls = ""; title = ""; parent = ""; owner = ""; rootOwner = ""; style = ""; exStyle = "";
            rect = new int[4]; client = new int[2]; clientOrigin = new int[2];
        }
        public double aspect { get { return rect[3] > 0 ? (double)rect[2] / rect[3] : 0; } }
        public double clientAspect { get { return client[1] > 0 ? (double)client[0] / client[1] : 0; } }
        public string Line()
        {
            return string.Format("{0}{1} hwnd={2} pid={3} tid={4} cls='{5}' title='{6}' vis={7} iconic={8} zoomed={9} enabled={10} top={11} depth={12} parent={13} owner={14} rootOwner={15} style={16} ex={17} rect={18},{19},{20},{21} client={22}x{23} clientOrigin={24},{25}",
                new string(' ', Math.Max(0, depth) * 2), topLevel ? "TOP" : "SUB", hwnd, pid, tid, cls, title, visible, iconic, zoomed, enabled, topLevel, depth,
                parent, owner, rootOwner, style, exStyle, rect[0], rect[1], rect[2], rect[3], client[0], client[1], clientOrigin[0], clientOrigin[1]);
        }
    }

    public static class WinAspect
    {
        public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr lParam);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int n);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hwnd, ref POINT pt);
        [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }

        public static string Hex(IntPtr h) { return "0x" + h.ToInt64().ToString("X"); }
        public static AspectWin Info(IntPtr h, bool topLevel, int depth)
        {
            var wi = new AspectWin();
            wi.hwndValue = h.ToInt64(); wi.hwnd = Hex(h); wi.topLevel = topLevel; wi.depth = depth;
            uint pid; uint tid = GetWindowThreadProcessId(h, out pid);
            wi.pid = (int)pid; wi.tid = (int)tid;
            var sb = new StringBuilder(1024); GetWindowText(h, sb, sb.Capacity); wi.title = sb.ToString();
            sb = new StringBuilder(256); GetClassName(h, sb, sb.Capacity); wi.cls = sb.ToString();
            wi.visible = IsWindowVisible(h); wi.enabled = IsWindowEnabled(h); wi.iconic = IsIconic(h); wi.zoomed = IsZoomed(h);
            RECT r; if (GetWindowRect(h, out r)) wi.rect = new[] { r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top };
            RECT cr;
            if (GetClientRect(h, out cr))
            {
                wi.client = new[] { cr.Right - cr.Left, cr.Bottom - cr.Top };
                POINT pt = new POINT(); pt.X = 0; pt.Y = 0;
                if (ClientToScreen(h, ref pt)) wi.clientOrigin = new[] { pt.X, pt.Y };
            }
            IntPtr p = GetParent(h), o = GetWindow(h, 4), ro = GetAncestor(h, 3); // GA_ROOTOWNER
            wi.parent = Hex(p); wi.owner = Hex(o); wi.rootOwner = Hex(ro);
            long st = GetWindowLongPtr(h, -16).ToInt64(); long ex = GetWindowLongPtr(h, -20).ToInt64();
            wi.style = "0x" + st.ToString("X8"); wi.exStyle = "0x" + ex.ToString("X8");
            return wi;
        }

        /// <summary>All top-level windows in the system (visible and hidden).</summary>
        public static AspectWin[] TopWindows()
        {
            var raw = new List<IntPtr>();
            EnumWindows((h, l) => { raw.Add(h); return true; }, IntPtr.Zero);
            var list = new List<AspectWin>();
            foreach (var h in raw) list.Add(Info(h, true, 0));
            return list.ToArray();
        }

        /// <summary>All top-level windows owned by pid plus every descendant (EnumChildWindows, any pid, visible or not).</summary>
        public static AspectWin[] AllOfPid(int pid)
        {
            var tops = new List<IntPtr>();
            EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if ((int)p == pid) tops.Add(h); return true; }, IntPtr.Zero);
            var list = new List<AspectWin>();
            var seen = new HashSet<long>();
            foreach (var t in tops)
            {
                foreach (var w in Subtree(t, true)) { if (seen.Add(w.hwndValue)) list.Add(w); }
            }
            return list.ToArray();
        }

        /// <summary>Descendants of any window (EnumChildWindows), with depth derived from GetParent chain relative to root.</summary>
        public static AspectWin[] Descendants(long rootHwnd)
        {
            var list = new List<AspectWin>();
            IntPtr root = new IntPtr(rootHwnd);
            EnumChildWindows(root, (h, l) =>
            {
                int d = 1; IntPtr cur = h;
                for (int i = 0; i < 32; i++)
                {
                    IntPtr p = GetParent(cur);
                    if (p == IntPtr.Zero) break;
                    if (p == root) break;
                    // move up but never count nodes outside the root chain incorrectly
                    cur = p; d++;
                }
                // recompute accurate depth: walk up until root reached
                d = 1; cur = GetParent(h);
                while (cur != IntPtr.Zero && cur != root) { d++; cur = GetParent(cur); }
                if (cur != root) d = -1;
                list.Add(Info(h, false, d < 0 ? 0 : d));
                return true;
            }, IntPtr.Zero);
            return list.ToArray();
        }

        private static IEnumerable<AspectWin> Subtree(IntPtr top, bool isTop)
        {
            var first = Info(top, isTop, isTop ? 0 : 1);
            yield return first;
            foreach (var d in Descendants(top.ToInt64())) yield return d;
        }

        /// <summary>Compact hierarchy lines for timeline logging: one line per window, child depth indented.</summary>
        public static string[] TreeLines(AspectWin[] wins)
        {
            var lines = new string[wins.Length];
            for (int i = 0; i < wins.Length; i++) lines[i] = wins[i].Line();
            return lines;
        }

        public static string[] SystemWindowClasses(string[] classes)
        {
            var set = new HashSet<string>(classes, StringComparer.Ordinal);
            var list = new List<string>();
            foreach (var w in TopWindows()) if (set.Contains(w.cls)) list.Add(w.Line());
            return list.ToArray();
        }
    }
}
