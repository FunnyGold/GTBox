param(
  [Parameter(Mandatory=$true)][string]$Exe,
  [string]$Arguments = '',
  [Parameter(Mandatory=$true)][string]$AppData,
  [Parameter(Mandatory=$true)][string]$OutDir,
  # 步骤形如 "5:wait" "8:click:512,400" "9:key:Space" "10:move:300,300" "12:shot"；时间单位秒（从启动起算）
  [string[]]$Steps = @('6:shot'),
  [int]$KillAfterSeconds = 0
)
# 启动真实 Godot 样本 -> 在指定时刻对本次启动的窗口发系统鼠标/键盘输入 -> PrintWindow 截图。
# 仅操作本次启动的 PID；不修改原样本；APPDATA/LOCALAPPDATA 由调用方指向隔离目录。
Add-Type -AssemblyName System.Drawing
$src = @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Text;
public static class WinCap2 {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int n);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  public struct RECT { public int L, T, R, B; }
  public static List<IntPtr> WindowsOf(uint pid) {
    var list = new List<IntPtr>();
    EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid) list.Add(h); return true; }, IntPtr.Zero);
    return list;
  }
  public static IntPtr MainOf(uint pid) {
    IntPtr best = IntPtr.Zero; int bestArea = 0;
    foreach (var h in WindowsOf(pid)) {
      if (!IsWindowVisible(h)) continue;
      RECT r; GetWindowRect(h, out r); int a = (r.R-r.L)*(r.B-r.T);
      if (a > bestArea) { bestArea = a; best = h; }
    }
    return best;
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
  public static string GrabScreen(IntPtr h, string path) {
    RECT r; if (!GetWindowRect(h, out r)) return "GetWindowRect failed";
    int w = r.R-r.L, hh = r.B-r.T;
    using (var bmp = new Bitmap(w, hh)) using (var g = Graphics.FromImage(bmp)) {
      g.CopyFromScreen(r.L, r.T, 0, 0, new Size(w, hh));
      bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
      return "CopyFromScreen saved=" + path + " bytes=" + new System.IO.FileInfo(path).Length;
    }
  }
  public static string Focus(IntPtr h) {
    ShowWindow(h, 9); BringWindowToTop(h); SetForegroundWindow(h);
    return "focus fg=0x" + GetForegroundWindow().ToInt64().ToString("X") + " target=0x" + h.ToInt64().ToString("X");
  }
  public static string Click(IntPtr h, int cx, int cy) {
    RECT r; GetWindowRect(h, out r);
    SetCursorPos(r.L + cx, r.T + cy);
    System.Threading.Thread.Sleep(120);
    mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
    System.Threading.Thread.Sleep(70);
    mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
    return "click at window(" + cx + "," + cy + ") screen(" + (r.L+cx) + "," + (r.T+cy) + ")";
  }
  public static string Move(IntPtr h, int cx, int cy) {
    RECT r; GetWindowRect(h, out r);
    SetCursorPos(r.L + cx, r.T + cy);
    mouse_event(0x0001, 0, 0, 0, UIntPtr.Zero);
    return "move at window(" + cx + "," + cy + ") screen(" + (r.L+cx) + "," + (r.T+cy) + ")";
  }
  public static string Drag(IntPtr h, int x1, int y1, int x2, int y2) {
    RECT r; GetWindowRect(h, out r);
    SetCursorPos(r.L + x1, r.T + y1); System.Threading.Thread.Sleep(120);
    mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); System.Threading.Thread.Sleep(100);
    for (int i = 1; i <= 12; i++) { SetCursorPos(r.L + x1 + (x2-x1)*i/12, r.T + y1 + (y2-y1)*i/12); System.Threading.Thread.Sleep(35); }
    System.Threading.Thread.Sleep(150);
    mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
    return "drag (" + x1 + "," + y1 + ")->(" + x2 + "," + y2 + ")";
  }
  public static string Key(byte vk) {
    keybd_event(vk, 0, 0, UIntPtr.Zero); System.Threading.Thread.Sleep(70); keybd_event(vk, 0, 2, UIntPtr.Zero);
    return "key vk=" + vk;
  }
}
"@
Add-Type -TypeDefinition $src -ReferencedAssemblies @('System.Drawing') -ErrorAction Stop
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$env:APPDATA = $AppData
$env:LOCALAPPDATA = Join-Path $AppData 'LocalAppData'
$outFile = Join-Path $OutDir 'stdout.txt'
$errFile = Join-Path $OutDir 'stderr.txt'
$argList = @(); if ($Arguments.Trim().Length -gt 0) { $argList = @($Arguments) }
$p = Start-Process -FilePath $Exe -ArgumentList $argList -WorkingDirectory (Split-Path $Exe) -PassThru -RedirectStandardOutput $outFile -RedirectStandardError $errFile
$log = New-Object System.Collections.Generic.List[string]
$log.Add("started pid=$($p.Id) at $(Get-Date -Format HH:mm:ss.fff) exe=$Exe args=$Arguments")
$sw = [System.Diagnostics.Stopwatch]::StartNew()
$script:main = [IntPtr]::Zero
function Get-Main {
  if ($script:main -ne [IntPtr]::Zero) { return $script:main }
  $script:main = [WinCap2]::MainOf([uint32]$p.Id)
  return $script:main
}
$shotNo = 0
foreach ($st in $Steps) {
  $parts = $st.Split(':', 3)
  $t = [double]$parts[0]; $op = $parts[1]; $arg = if ($parts.Length -gt 2) { $parts[2] } else { '' }
  $wait = $t - $sw.Elapsed.TotalSeconds
  if ($wait -gt 0) { Start-Sleep -Milliseconds ([int]($wait * 1000)) }
  $p.Refresh()
  if ($p.HasExited) { $log.Add("t=$t 进程已退出 exit=$($p.ExitCode)，停止后续步骤"); break }
  $h = Get-Main
  $el = [math]::Round($sw.Elapsed.TotalSeconds, 1); $line = "t=$el op=$op"
  if ($op -eq 'shot') {
    $shotNo++
    $file = Join-Path $OutDir ("step{0:D2}-t{1}-{2}.png" -f $shotNo, $t, $arg)
    $line += " " + [WinCap2]::Capture($h, $file)
  } elseif ($op -eq 'grab') {
    $shotNo++
    $file = Join-Path $OutDir ("grab{0:D2}-t{1}-{2}.png" -f $shotNo, $t, $arg)
    $line += " " + [WinCap2]::Focus($h) + " | " + [WinCap2]::GrabScreen($h, $file)
  } elseif ($op -eq 'click') {    $xy = $arg.Split(','); $line += " " + [WinCap2]::Focus($h) + " | " + [WinCap2]::Click($h, [int]$xy[0], [int]$xy[1])
  } elseif ($op -eq 'move') {
    $xy = $arg.Split(','); $line += " " + [WinCap2]::Focus($h) + " | " + [WinCap2]::Move($h, [int]$xy[0], [int]$xy[1])
  } elseif ($op -eq 'drag') {
    $xy = $arg.Split(','); $line += " " + [WinCap2]::Focus($h) + " | " + [WinCap2]::Drag($h, [int]$xy[0], [int]$xy[1], [int]$xy[2], [int]$xy[3])
  } elseif ($op -eq 'key') {
    $line += " " + [WinCap2]::Focus($h) + " | " + [WinCap2]::Key([byte][int]$arg)
  } elseif ($op -eq 'wait') {
    $line += " (wait)"
  }
  $log.Add($line)
}
if ($KillAfterSeconds -gt 0) {
  $wait = $KillAfterSeconds - $sw.Elapsed.TotalSeconds
  if ($wait -gt 0) { Start-Sleep -Milliseconds ([int]($wait * 1000)) }
  $p.Refresh()
  if (-not $p.HasExited) { $log.Add("t=$KillAfterSeconds 主动结束（清理）"); & taskkill.exe /PID $p.Id /T /F | Out-Null; Start-Sleep -Milliseconds 500 }
}
$p.Refresh()
$log.Add("final hasExited=$($p.HasExited) exit=$(if($p.HasExited){$p.ExitCode}else{'still-running'}) elapsed=$([math]::Round($sw.Elapsed.TotalSeconds,1)) pid=$($p.Id)")
$log | Set-Content (Join-Path $OutDir 'interact-log.txt') -Encoding UTF8
$log


