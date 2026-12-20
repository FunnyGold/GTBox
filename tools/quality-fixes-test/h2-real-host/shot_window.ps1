param([long]$Hwnd,[string]$Out)
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class ShotU { [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L,T,R,B; } [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h,out RECT r); [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h,int n); }
"@
$h=[IntPtr]$Hwnd; [ShotU]::ShowWindow($h,9)|Out-Null; [ShotU]::SetForegroundWindow($h)|Out-Null; Start-Sleep -Milliseconds 900
$r=New-Object ShotU+RECT; [ShotU]::GetWindowRect($h,[ref]$r)|Out-Null; $w=$r.R-$r.L; $hh=$r.B-$r.T; "rect L=$($r.L) T=$($r.T) W=$w H=$hh"
if($w -le 0 -or $hh -le 0){ throw "bad rect" }
$bmp=New-Object System.Drawing.Bitmap($w,$hh); $g=[System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($r.L,$r.T,0,0,(New-Object System.Drawing.Size($w,$hh))); $g.Dispose(); $bmp.Save($Out,[System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); "saved $Out"
