param(
  [Parameter(Mandatory=$true)][string]$Exe,
  [Parameter(Mandatory=$true)][string]$Overlay,
  [Parameter(Mandatory=$true)][string]$AppData,
  [Parameter(Mandatory=$true)][string]$OutDir,
  [int[]]$AtSeconds = @(12, 22, 32)
)
# 只截取本次启动的进程（按 PID 枚举其顶层窗口，PrintWindow 定向抓取，不抓整屏、不切前台）。
Add-Type -AssemblyName System.Drawing
$src = @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Text;
public static class WinCap {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
  public struct RECT { public int L, T, R, B; }
  public static List<IntPtr> WindowsOf(uint pid) {
    var list = new List<IntPtr>();
    EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid) list.Add(h); return true; }, IntPtr.Zero);
    return list;
  }
  public static string Describe(IntPtr h) {
    var t = new StringBuilder(512); GetWindowText(h, t, 512);
    var c = new StringBuilder(256); GetClassName(h, c, 256);
    RECT r; GetWindowRect(h, out r);
    return String.Format("hwnd=0x{0:X} visible={1} class='{2}' title='{3}' rect={4},{5},{6},{7} size={8}x{9}", h.ToInt64(), IsWindowVisible(h), c, t, r.L, r.T, r.R, r.B, r.R-r.L, r.B-r.T);
  }
  public static string Capture(IntPtr h, string path) {
    RECT r; if (!GetWindowRect(h, out r)) return "GetWindowRect failed";
    int w = r.R-r.L, hh = r.B-r.T; if (w <= 0 || hh <= 0) return "empty rect";
    using (var bmp = new Bitmap(w, hh)) using (var g = Graphics.FromImage(bmp)) {
      IntPtr hdc = g.GetHdc();
      bool ok = PrintWindow(h, hdc, 2);
      g.ReleaseHdc(hdc);
      bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
      return "PrintWindow=" + ok + " saved=" + path + " bytes=" + new System.IO.FileInfo(path).Length;
    }
  }
}
"@
Add-Type -TypeDefinition $src -ReferencedAssemblies @('System.Drawing.Common','System.Drawing.Primitives','System.Collections','System.Runtime','System.Private.CoreLib') -ErrorAction Stop
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$env:APPDATA = $AppData
$env:LOCALAPPDATA = Join-Path $AppData 'LocalAppData'
$p = Start-Process -FilePath $Exe -ArgumentList @('--windowed','--resolution','1024x576','--main-pack',$Overlay) -WorkingDirectory (Split-Path $Exe) -PassThru
$log = New-Object System.Collections.Generic.List[string]
$log.Add("started pid=$($p.Id) at $(Get-Date -Format HH:mm:ss.fff)")
$sw = [System.Diagnostics.Stopwatch]::StartNew()
foreach ($t in $AtSeconds) {
  while ($sw.Elapsed.TotalSeconds -lt $t) { Start-Sleep -Milliseconds 250; $p.Refresh(); if ($p.HasExited) { break } }
  $p.Refresh()
  $alive = -not $p.HasExited
  $log.Add("== t=$t alive=$alive title='$($p.MainWindowTitle)' ==")
  $wins = [WinCap]::WindowsOf([uint32]$p.Id)
  $i = 0
  foreach ($h in $wins) {
    $desc = [WinCap]::Describe($h)
    $log.Add("  [$i] $desc")
    if ($desc -match 'visible=True' -and $desc -match 'size=(\d+)x(\d+)') {
      $w = [int]$Matches[1]; $hh = [int]$Matches[2]
      if ($w -ge 200 -and $hh -ge 120) {
        $file = Join-Path $OutDir ("win-t{0}-{1}.png" -f $t, $i)
        $log.Add("      " + [WinCap]::Capture($h, $file))
      }
    }
    $i++
  }
  if (-not $alive) { break }
}
if (-not $p.HasExited) { & taskkill.exe /PID $p.Id /T /F | Out-Null; Start-Sleep -Milliseconds 800 }
$p.Refresh()
$log.Add("final hasExited=$($p.HasExited) exit=$(if($p.HasExited){$p.ExitCode}else{'NA'}) elapsed=$([math]::Round($sw.Elapsed.TotalSeconds,1))")
$log | Set-Content (Join-Path $OutDir 'window-capture.txt') -Encoding UTF8
$log
