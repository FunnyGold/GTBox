#requires -Version 5.1
# Read-only Win32 probe for WOLF RPG Editor child-window geometry after SetParent.
# Starts the REAL Game.exe directly (isolated APPDATA/TEMP only, no copy), embeds it into a throwaway
# WinForms host shaped like GTBox's HwndHost Static, and logs when MoveWindow takes effect or is overridden.
param(
    [Parameter(Mandatory = $true)][string]$GameExe,
    [ValidateSet('early', 'late')][string]$Mode = 'early',
    [string]$OutLog = ''
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$code = @'
using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Diagnostics;

public static class WolfWindowProbe
{
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hgt, bool repaint);
    [DllImport("user32.dll", EntryPoint="SetWindowLongPtrW", SetLastError=true)] static extern IntPtr SetWindowLongPtr(IntPtr h, int idx, IntPtr val);
    [DllImport("user32.dll", EntryPoint="GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int idx);
    [DllImport("user32.dll", SetLastError=true)] static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll", SetLastError=true)] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
    [DllImport("user32.dll", SetLastError=true)] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder sb, int cap);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    static string Rect(IntPtr h)
    {
        RECT r, c;
        GetWindowRect(h, out r); GetClientRect(h, out c);
        return "rect=" + r.Left + "," + r.Top + "," + (r.Right - r.Left) + "x" + (r.Bottom - r.Top) + " client=" + (c.Right - c.Left) + "x" + (c.Bottom - c.Top);
    }
    static string Title(IntPtr h)
    {
        var sb = new StringBuilder(512); GetWindowTextW(h, sb, sb.Capacity); return sb.ToString();
    }
    static IntPtr FindVisibleWindow(int pid)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr h, IntPtr l) {
            uint wp; GetWindowThreadProcessId(h, out wp);
            if ((int)wp == pid && IsWindowVisible(h)) { found = h; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static int Run(string exe, string mode, string logPath)
    {
        SetProcessDPIAware();
        var log = new StringBuilder();
        var sw = Stopwatch.StartNew();
        Action<string> L = delegate(string s) { string line = "[" + sw.ElapsedMilliseconds.ToString().PadLeft(5) + "ms] " + s; log.AppendLine(line); Console.WriteLine(line); };
        Form host = null; Process proc = null; IntPtr game = IntPtr.Zero;
        try
        {
            string home = Path.Combine(Path.GetDirectoryName(logPath), "home-" + mode);
            Directory.CreateDirectory(Path.Combine(home, "Roaming"));
            Directory.CreateDirectory(Path.Combine(home, "Temp"));
            host = new Form();
            host.Text = "WolfWindowProbeHost-" + mode;
            host.StartPosition = FormStartPosition.Manual;
            host.Location = new Point(320, 110);
            host.Size = new Size(1296, 899);   // outer ~= 1280x860 client area
            host.BackColor = Color.FromArgb(23, 20, 15);
            host.Show();
            Application.DoEvents();
            L("host hwnd=0x" + host.Handle.ToInt64().ToString("X") + " " + Rect(host.Handle) + " clientScreen=" + host.PointToScreen(new Point(0, 0)));

            var psi = new ProcessStartInfo(exe);
            psi.UseShellExecute = false;
            psi.WorkingDirectory = Path.GetDirectoryName(exe);
            psi.EnvironmentVariables["APPDATA"] = Path.Combine(home, "Roaming");
            psi.EnvironmentVariables["TEMP"] = Path.Combine(home, "Temp");
            psi.EnvironmentVariables["TMP"] = Path.Combine(home, "Temp");
            psi.EnvironmentVariables["LOCALAPPDATA"] = Path.Combine(home, "Local");
            proc = Process.Start(psi);
            L("started pid=" + proc.Id + " mode=" + mode);

            // wait for visible top-level window (same handle WOLF keeps through startup)
            while (sw.ElapsedMilliseconds < 15000)
            {
                Application.DoEvents();
                game = FindVisibleWindow(proc.Id);
                if (game != IntPtr.Zero) break;
                if (proc.HasExited) { L("game exited rc=" + proc.ExitCode); return 2; }
                System.Threading.Thread.Sleep(30);
            }
            if (game == IntPtr.Zero) { L("no visible window in 15s"); return 3; }
            long foundAt = sw.ElapsedMilliseconds;
            L("window found hwnd=0x" + game.ToInt64().ToString("X") + " title='" + Title(game) + "' style=0x" + GetWindowLongPtr(game, -16).ToInt64().ToString("X") + " " + Rect(game));

            if (mode == "late")
            {
                // Wait until WOLF startup finished: title carries the F4/F8 startup menu or startup text gone.
                while (sw.ElapsedMilliseconds < 20000)
                {
                    Application.DoEvents();
                    string t = Title(game);
                    if (t.IndexOf("F4:Change Display", StringComparison.Ordinal) >= 0 || t.IndexOf("Starting up", StringComparison.Ordinal) < 0 && sw.ElapsedMilliseconds - foundAt > 5500) break;
                    System.Threading.Thread.Sleep(50);
                }
                L("late mode: startup finished title='" + Title(game) + "' " + Rect(game));
                System.Threading.Thread.Sleep(300);
                Application.DoEvents();
            }
            else
            {
                // Mimic H: SetParent early while the same window still shows the WOLF startup text.
                long wait = 700 - (sw.ElapsedMilliseconds - foundAt);
                if (wait > 0) System.Threading.Thread.Sleep((int)wait);
            }

            long st = GetWindowLongPtr(game, -16).ToInt64();
            long style = st & ~(0x00C00000L | 0x00040000L | 0x00020000L | 0x00010000L | 0x00080000L | 0x80000000L | 0x00800000L | 0x00400000L);
            style |= 0x40000000L | 0x10000000L | 0x02000000L | 0x04000000L;
            SetWindowLongPtr(game, -16, new IntPtr(style));
            bool swp = SetWindowPos(game, IntPtr.Zero, 0, 0, 0, 0, 0x0020 | 0x0002 | 0x0001 | 0x0004);
            int e1 = Marshal.GetLastWin32Error();
            L("style=0x" + style.ToString("X") + " SetWindowPos(FRAMECHANGED,NOMOVE,NOSIZE,NOZORDER)=" + swp + " err=" + e1 + " " + Rect(game));
            IntPtr prev = SetParent(game, host.Handle);
            int e2 = Marshal.GetLastWin32Error();
            L("SetParent=" + (prev == IntPtr.Zero ? "0" : "0x" + prev.ToInt64().ToString("X")) + " err=" + e2 + " parent=0x" + GetParent(game).ToInt64().ToString("X") + " " + Rect(game));

            // First embed placement exactly like Embed(): default 800x600 at (0,0) in the parent's client coords.
            bool mw1 = MoveWindow(game, 0, 0, 800, 600, true);
            int e3 = Marshal.GetLastWin32Error();
            L("MoveWindow(0,0,800,600)=" + mw1 + " err=" + e3 + " parent=0x" + GetParent(game).ToInt64().ToString("X") + " " + Rect(game));
            L("styleNow=0x" + GetWindowLongPtr(game, -16).ToInt64().ToString("X") + " exNow=0x" + GetWindowLongPtr(game, -20).ToInt64().ToString("X"));
            bool pa = MoveWindow(game, 100, 0, 800, 600, true);
            L("A MoveWindow(100,0,800,600)=" + pa + " " + Rect(game));
            bool pb = MoveWindow(game, 0, 0, 400, 300, true);
            L("B MoveWindow(0,0,400,300)=" + pb + " " + Rect(game));
            bool pc = MoveWindow(game, 0, 0, 1264, 711, true);
            L("C MoveWindow(0,0,1264,711)=" + pc + " " + Rect(game));
            bool pd = SetWindowPos(game, IntPtr.Zero, 0, 0, 1264, 711, 0x0004 | 0x0010);
            L("D SetWindowPos(0,0,1264,711)=" + pd + " " + Rect(game));
            bool pe = SetWindowPos(game, IntPtr.Zero, 100, 50, 0, 0, 0x0001 | 0x0004 | 0x0010);
            L("E SetWindowPos(100,50,NOSIZE)=" + pe + " " + Rect(game));
            // Restore the baseline placement for the timed observation below.
            MoveWindow(game, 0, 0, 800, 600, true);

            string last = "";
            long nextResize = mode == "early" ? 3000 : 1500;
            bool didResize = false;
            while (sw.ElapsedMilliseconds < foundAt + 14000)
            {
                Application.DoEvents();
                long t = sw.ElapsedMilliseconds - foundAt;
                if (!didResize && t >= nextResize)
                {
                    didResize = true;
                    // Later ResizeSessionToHost-like placement: fit 16:9 inside 1264x822 -> 1264x711 at (0,55).
                    bool mw2 = MoveWindow(game, 0, 55, 1264, 711, true);
                    L("re-apply MoveWindow(0,55,1264,711)=" + mw2 + " err=" + Marshal.GetLastWin32Error() + " " + Rect(game));
                }
                string cur = "title='" + Title(game) + "' parent=0x" + GetParent(game).ToInt64().ToString("X") + " " + Rect(game);
                if (cur != last) { last = cur; L("t=" + t + "ms " + cur); }
                System.Threading.Thread.Sleep(80);
            }
            return 0;
        }
        catch (Exception ex) { L("EX " + ex); return 1; }
        finally
        {
            try { if (game != IntPtr.Zero && IsWindow(game)) { PostMessage(game, 0x0010, IntPtr.Zero, IntPtr.Zero); if (proc != null) proc.WaitForExit(2500); if (proc != null && !proc.HasExited) proc.Kill(); } } catch { }
            try { if (host != null) host.Close(); } catch { }
            try { File.WriteAllText(logPath, log.ToString(), new UTF8Encoding(false)); } catch { }
        }
    }
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies @('System.Windows.Forms.dll', 'System.Drawing.dll') -Language CSharp
if ([string]::IsNullOrWhiteSpace($OutLog)) {
    $OutLog = Join-Path $PSScriptRoot ("probe-" + $Mode + ".log")
}
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $OutLog) | Out-Null
[WolfWindowProbe]::Run($GameExe, $Mode, $OutLog)
exit $LASTEXITCODE
