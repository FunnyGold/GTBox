param(
    [Parameter(Mandatory=$true)][int]$ProcessId,
    [Parameter(Mandatory=$true)][string]$OutFile
)
# 仅用于本机实验窗口的取证截图（Windows PowerShell 5.1 自带 System.Drawing）。
Add-Type -AssemblyName System.Drawing
$src = @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class GtCaptureNative {
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder b, int n);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder b, int n);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public static IntPtr FindEngine(uint pid, out string info) {
        IntPtr found = IntPtr.Zero; string s = "";
        EnumWindows(delegate(IntPtr h, IntPtr l) {
            uint p; GetWindowThreadProcessId(h, out p);
            if (p == pid && IsWindowVisible(h)) {
                var c = new StringBuilder(256); var t = new StringBuilder(256);
                GetClassName(h, c, 256); GetWindowText(h, t, 256); RECT r; GetWindowRect(h, out r);
                s += string.Format("{0}|{1}|{2}|{3},{4},{5},{6}\n", h, c, t, r.Left, r.Top, r.Right-r.Left, r.Bottom-r.Top);
                if (c.ToString() == "Engine") found = h;
            }
            return true;
        }, IntPtr.Zero);
        info = s; return found;
    }
}
'@
Add-Type -TypeDefinition $src -ReferencedAssemblies System.Drawing
$info = ''
$hwnd = [GtCaptureNative]::FindEngine([uint32]$ProcessId, [ref]$info)
Write-Output $info.TrimEnd()
if ($hwnd -eq [IntPtr]::Zero) { throw '没有找到可见的 Engine 窗口' }
$r = New-Object GtCaptureNative+RECT
[void][GtCaptureNative]::GetWindowRect($hwnd, [ref]$r)
$w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
$bmp = New-Object System.Drawing.Bitmap($w, $h)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$hdc = $g.GetHdc()
$ok = [GtCaptureNative]::PrintWindow($hwnd, $hdc, 2)
$g.ReleaseHdc($hdc); $g.Dispose()
$bmp.Save($OutFile, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
Write-Output ("PrintWindow={0} hwnd=0x{1:X} rect={2},{3} {4}x{5} saved={6}" -f $ok, $hwnd.ToInt64(), $r.Left, $r.Top, $w, $h, $OutFile)
