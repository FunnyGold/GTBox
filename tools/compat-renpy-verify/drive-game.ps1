#requires -Version 5.1
# Ren'Py 1.87.23 正文真机验证驱动器：只操作隔离副本/H 隔离数据，不触碰 H 真实数据或原件。
param(
    [Parameter(Mandatory = $true)][string]$Key,
    [int]$TimeoutSec = 150,
    [double]$ObserveUntilSec = -1,
    [int]$ScanOnly = 0,
    [string]$HostExePath = ''
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if (-not ('CompatTriage.WinProbe' -as [type])) { Add-Type -Path (Join-Path $repoRoot 'tools\compat-triage\WinProbe.cs') -ReferencedAssemblies @('System.Drawing.dll') }
[void][CompatTriage.WinProbe]::SetProcessDPIAware()
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }
Add-Type -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
public static class DriveNative {
    [DllImport("user32.dll")] static extern bool SetCursorPos(int X, int Y);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, uint dx, uint dy, uint d, UIntPtr e);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr e);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder sb, int n);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p, EnumProc cb, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int n);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    delegate bool EnumProc(IntPtr h, IntPtr l);
    public static long FindHost(int pid) {
        long found = 0;
        EnumWindows((h, l) => {
            uint p; GetWindowThreadProcessId(h, out p);
            if (p == (uint)pid && IsWindowVisible(h)) {
                var sb = new System.Text.StringBuilder(512); GetWindowText(h, sb, 512);
                if (sb.ToString().StartsWith("GTBox \u00b7 ")) { found = h.ToInt64(); return false; }
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }
    public static int[] RectOf(long hwnd) { RECT r; if (!GetWindowRect(new IntPtr(hwnd), out r)) return new int[0]; return new int[] { r.L, r.T, r.R - r.L, r.B - r.T }; }
    public static long FindGame(long hostHwnd) {
        long found = 0;
        EnumChildWindows(new IntPtr(hostHwnd), (h, l) => {
            var sb = new System.Text.StringBuilder(128); GetClassName(h, sb, 128);
            if (sb.ToString() == "SDL_app" && IsWindowVisible(h)) { RECT r; if (GetWindowRect(h, out r) && r.R - r.L > 900 && r.B - r.T > 500) { found = h.ToInt64(); return false; } }
            return true;
        }, IntPtr.Zero);
        return found;
    }
    public static bool PostEnter(long hwnd) {
        IntPtr h = new IntPtr(hwnd);
        bool a = PostMessage(h, 0x0100, (IntPtr)0x0D, (IntPtr)0x001C0001); Thread.Sleep(60);
        PostMessage(h, 0x0102, (IntPtr)0x0D, (IntPtr)0x001C0001); Thread.Sleep(60);
        return PostMessage(h, 0x0101, (IntPtr)0x0D, (IntPtr)0xC01C0001);
    }
    public static void Move(int x, int y) { SetCursorPos(x, y); Thread.Sleep(25); mouse_event(1, 1, 0, 0, UIntPtr.Zero); Thread.Sleep(25); mouse_event(1, 0, 0, 0, UIntPtr.Zero); }
    public static void Click(int x, int y, int hold = 80) {
        SetCursorPos(x, y); Thread.Sleep(100);
        mouse_event(1, 1, 0, 0, UIntPtr.Zero); Thread.Sleep(40);
        mouse_event(1, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(50);
        mouse_event(2, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(hold); mouse_event(4, 0, 0, 0, UIntPtr.Zero);
    }
    public static void Key(byte vk) { keybd_event(vk, 0, 0, UIntPtr.Zero); Thread.Sleep(50); keybd_event(vk, 0, 2, UIntPtr.Zero); }
    static int bx, by, bw, bh; static byte[] baseBytes;
    static byte[] Grab(int x, int y, int w, int h) {
        using (var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb)) {
            using (var g = Graphics.FromImage(bmp)) { g.CopyFromScreen(x, y, 0, 0, new Size(w, h)); }
            var d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            var arr = new byte[d.Stride * h]; Marshal.Copy(d.Scan0, arr, 0, arr.Length); bmp.UnlockBits(d); return arr;
        }
    }
    public static void Baseline(int x, int y, int w, int h) { bx = x; by = y; bw = w; bh = h; baseBytes = Grab(x, y, w, h); }
    public static double Diff() {
        var cur = Grab(bx, by, bw, bh); long sum = 0; int n = 0;
        for (int i = 0; i < cur.Length; i += 7) { sum += Math.Abs(cur[i] - baseBytes[i]); n++; }
        return (double)sum / Math.Max(1, n);
    }
}
'@ -ReferencedAssemblies @('System.Drawing.dll') -ErrorAction Stop

$fix = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\vn-custom\fix'
$gameRoot = Join-Path $fix "games\$Key"
$gameRootSlash = [IO.Path]::GetFullPath($gameRoot).TrimEnd('\') + '\'
$exeName = if ($Key -eq 'brokensky') { 'BrokenSky.exe' } elseif ($Key -eq 'heroine') { 'TheHeroine.exe' } else { 'FromWifetoWench.exe' }
$outDir = Join-Path $fix "evidence\body-$Key-driver"
if (Test-Path -LiteralPath $outDir) { Remove-Item -LiteralPath $outDir -Recurse -Force }
[void](New-Item -ItemType Directory -Force -Path $outDir)
$ocrExe = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\other\tools\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'
$utf8 = New-Object System.Text.UTF8Encoding($false)
$timeline = New-Object System.Collections.ArrayList
function Note([string]$m) { $line = "$(Get-Date -Format 'HH:mm:ss.fff') $m"; [void]$timeline.Add($line); Write-Host $line }

function Ocr([string]$png, [string]$lang) {
    $o = & $ocrExe $png $lang 2>&1 | Out-String
    $text = ''; $boxes = @()
    foreach ($l in ($o -split "`r?`n")) {
        if ($l.StartsWith('TEXT=')) { $text = $l.Substring(5) }
        elseif ($l.StartsWith("BOX`t")) { $p = $l -split "`t"; if ($p.Count -ge 6) { $boxes += [ordered]@{ x = [int]$p[1]; y = [int]$p[2]; w = [int]$p[3]; h = [int]$p[4]; text = ($p[5..($p.Count - 1)] -join ' ') } } }
    }
    return @{ text = $text; boxes = @($boxes); raw = $o }
}
function Get-GameWindow {
    # 只按 PID 枚举 GTBox 顶层窗（不遍历全部桌面窗口读取标题，避免被其它无响应窗口阻塞）
    $gt = Get-Process -Name GTBox -ErrorAction SilentlyContinue
    if ($HostExePath) { $gt = @($gt | Where-Object { $_.Path -and ($_.Path -ieq $HostExePath) }) }
    $gt = @($gt) | Sort-Object StartTime -Descending | Select-Object -First 1
    if (-not $gt) { return $null }
    $hLong = [DriveNative]::FindHost([int]$gt.Id)
    if ($hLong -eq 0) { return $null }
    $hr = @([DriveNative]::RectOf([long]$hLong))
    if ($hr.Count -lt 4 -or $hr[2] -lt 600 -or $hr[3] -lt 400) { return $null }
    $hostObj = [pscustomobject]@{ hwnd = ('0x' + $hLong.ToString('X')); hwndValue = $hLong; pid = [int]$gt.Id; cls = 'GTBoxHost'; title = 'GTBox host'; visible = $true; rect = $hr }
    # 不再枚举 WebView2 深树（实测 EnumChildWindows 每次可达数十秒）。H 1.87.23 的嵌入布局固定为宿主客户区内
    # (8,85,1264,711)（与 wife2wench-body-h/03-observed.geometry.json、brokensky-h18722 实测一致），直接按宿主 rect 计算。
    $fallback = [pscustomobject]@{ hwnd = ''; hwndValue = 0; pid = 0; cls = 'SDL_app(embed-rect)'; title = '(H嵌入区域 1264x711)'; visible = $true; rect = @([int]($hr[0] + 8), [int]($hr[1] + 85), [int]($hr[2] - 16), [int]($hr[3] - 149)) }
    return @{ host = $hostObj; game = $fallback }
}
$script:stageNo = 0
function Shot([string]$tag) {
    $st = Get-GameWindow
    if (-not $st) { Note "[$tag] 未找到 H 宿主内的 SDL_app 游戏子窗"; return $null }
    $script:stageNo++
    $hi = [CompatTriage.WinProbe]::Info([IntPtr]$st.host.hwndValue, $true)
    if ([long]$st.game.hwndValue -ne 0) { $gi = [CompatTriage.WinProbe]::Info([IntPtr]$st.game.hwndValue, $false) } else { $gi = $st.game }
    $hpng = Join-Path $outDir ("{0:000}-{1}-host.png" -f $script:stageNo, $tag)
    $gpn = Join-Path $outDir ("{0:000}-{1}-game.png" -f $script:stageNo, $tag)
    # 直接屏幕拷贝宿主外框（H 已在最前；不用 WinProbe.Capture 的 ActivateWindow/topmost，避免 Ren'Py 换窗瞬间阻塞）
    try {
        $full = New-Object System.Drawing.Bitmap([int]$hi.rect[2], [int]$hi.rect[3], [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $fg2 = [System.Drawing.Graphics]::FromImage($full); $fg2.CopyFromScreen([int]$hi.rect[0], [int]$hi.rect[1], 0, 0, (New-Object System.Drawing.Size([int]$hi.rect[2], [int]$hi.rect[3])), [System.Drawing.CopyPixelOperation]::SourceCopy); $fg2.Dispose(); $full.Save($hpng, [System.Drawing.Imaging.ImageFormat]::Png); $full.Dispose()
    } catch { Note ("[$tag] 截图失败：" + $_.Exception.Message); return $null }
    $rx = $gi.rect[0] - $hi.rect[0]; $ry = $gi.rect[1] - $hi.rect[1]; $rw = [Math]::Min($gi.rect[2], $hi.rect[2] - $rx); $rh = [Math]::Min($gi.rect[3], $hi.rect[3] - $ry)
    $src = [System.Drawing.Bitmap]::FromFile($hpng)
    try {
        $rect = New-Object System.Drawing.Rectangle([int]$rx, [int]$ry, [int]$rw, [int]$rh)
        $crop = $src.Clone($rect, $src.PixelFormat)
        $crop.Save($gpn, [System.Drawing.Imaging.ImageFormat]::Png); $crop.Dispose()
    } finally { $src.Dispose() }
    $zh = Ocr $gpn 'zh-Hans-CN'; $en = Ocr $gpn 'en-US'
    [IO.File]::WriteAllText((Join-Path $outDir ("{0:000}-{1}-game.zh.ocr.txt" -f $script:stageNo, $tag)), $zh.raw, $utf8)
    [IO.File]::WriteAllText((Join-Path $outDir ("{0:000}-{1}-game.en.ocr.txt" -f $script:stageNo, $tag)), $en.raw, $utf8)
    Note ("[{0}#{1}] game={2},{3} {4}x{5} host='{6}' gameTitle='{7}'" -f $tag, $script:stageNo, $gi.rect[0], $gi.rect[1], $gi.rect[2], $gi.rect[3], $hi.title, $gi.title)
    Note ("  ZH: " + $zh.text)
    Note ("  EN: " + $en.text)
    return @{ host = $hi; game = $gi; zh = $zh; en = $en; gpng = $gpn; hpng = $hpng }
}
function ClickRel($shot, [double]$fx, [double]$fy) {
    $x = [int]($shot.game.rect[0] + $fx * $shot.game.rect[2]); $y = [int]($shot.game.rect[1] + $fy * $shot.game.rect[3])
    [void][DriveNative]::Click($x, $y); Note ("  CLICK rel=({0:0.000},{1:0.000}) screen=({2},{3})" -f $fx, $fy, $x, $y)
}
function ClickBox($shot, $box) {
    $x = [int]($shot.game.rect[0] + $box.x + $box.w / 2); $y = [int]($shot.game.rect[1] + $box.y + $box.h / 2)
    [void][DriveNative]::Click($x, $y); Note ("  CLICK box center screen=({0},{1}) text='{2}' box=({3},{4},{5},{6})" -f $x, $y, $box.text, $box.x, $box.y, $box.w, $box.h)
}
function HasMarker($shot) { $n = (($shot.zh.text + ' ' + $shot.en.text) -replace '\s+', ''); return ($n -match '实测|测〗|测】|重要提示|浏览器|开发者|早期版本|莉莉|本游戏中的一切|年满18|自己边玩边摸索|最后一件事|你认真的吗|酒馆女招待|乡绅|圣女|丹顿|男主角的名字|取名为|你知道她的名字') }

function Scan-BrokenSkyStart($shot) {
    $gi = $shot.game
    $gw = $gi.rect[2]; $gh = $gi.rect[3]
    # screen start_main: image "start_main_glitch" xpos 350 ypos 325（虚拟 1920x1080），悬停 Start 热区时出现
    $rx = [int]($gi.rect[0] + 350.0 * $gw / 1920.0); $ry = [int]($gi.rect[1] + 325.0 * $gh / 1080.0)
    $rw = [int](350.0 * $gw / 1920.0); $rh = [int](125.0 * $gh / 1080.0)
    [void][DriveNative]::Move(4, 4); Start-Sleep -Milliseconds 700
    [DriveNative]::Baseline($rx, $ry, $rw, $rh)
    $best = -1.0; $bestx = 0; $besty = 0; $hits = 0
    for ($iy = 0.05; $iy -le 0.951; $iy += 0.06) {
        for ($ix = 0.04; $ix -le 0.961; $ix += 0.05) {
            $sx = [int]($gi.rect[0] + $ix * $gw); $sy = [int]($gi.rect[1] + $iy * $gh)
            [void][DriveNative]::Move($sx, $sy); Start-Sleep -Milliseconds 65
            $d = [DriveNative]::Diff()
            if ($d -gt $best) { $best = $d; $bestx = $sx; $besty = $sy }
            if ($d -gt 3.0) {
                $hits++
                Note ("  HOVER hit rel=({0:0.00},{1:0.00}) screen=({2},{3}) diff={4:0.00}" -f $ix, $iy, $sx, $sy, $d)
                if ($ScanOnly -eq 0 -and $d -gt 4.0) {
                    Note ("  HOVER 选中最强点 screen=({0},{1}) diff={2:0.00}（扫描点 hits={3}）" -f $sx, $sy, $d, $hits)
                    [void][DriveNative]::Click($sx, $sy); return $true
                }
            }
        }
    }
    Note ("  悬停扫描结束：best diff={0:0.00} at screen=({1},{2}) hits={3}" -f $best, $bestx, $besty, $hits)
    if ($ScanOnly -eq 0 -and $best -gt 1.2) {
        Note ("  以最佳点尝试点击 screen=({0},{1})" -f $bestx, $besty)
        [void][DriveNative]::Click($bestx, $besty); return $true
    }
    return $false
}

$script:sw = [Diagnostics.Stopwatch]::StartNew()
try {
    if ($Key -eq 'brokensky') {
        $appeared = $false; $firstAt = 0.0; $bsAge = $false; $bsStarted = $false; $bsSuccessAt = -1.0; $bsEmpty = 0; $bsLastClick = 0.0
        while ($script:sw.Elapsed.TotalSeconds -lt $TimeoutSec) {
            $t = $script:sw.Elapsed.TotalSeconds
            $st = Get-GameWindow
            if ($st -and -not $appeared) { $appeared = $true; $firstAt = $script:sw.Elapsed.TotalSeconds; Note ("t+{0:0.00}s 首次看到 H 宿主内 SDL_app 子窗：title='{1}' rect={2}" -f $firstAt, $st.game.title, ($st.game.rect -join ',')); Start-Sleep -Milliseconds 3500 }
            if (-not $st) { Start-Sleep -Milliseconds 250; continue }
            [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$st.host.hwndValue)
            $shot = Shot 'bs'
            $zh = $shot.zh.text; $en = $shot.en.text; $all = $zh + ' ' + $en
            $zhN = $zh -replace '\s+', ''; $enN = $en -replace '\s+', ''; $allN = $zhN + ' ' + $enN
            if ($bsStarted) {
                if ($bsSuccessAt -lt 0 -and (HasMarker $shot)) { $bsSuccessAt = $t; Note ("  判定：Start后正常say画面出现中文/实测 OCR（t+{0:0.00}s）：{1}" -f $t, $zh) }
                if ($bsSuccessAt -ge 0 -and $t -lt ($bsSuccessAt + 12.0)) {
                    if (($t - $bsLastClick) -gt 1.8) { ClickRel $shot 0.25 0.35; $bsLastClick = $t }
                    Start-Sleep -Milliseconds 900; continue
                }
                if ($ObserveUntilSec -gt 0 -and $t -lt $ObserveUntilSec) { Start-Sleep -Milliseconds 2500; continue }
                break
            }
            $isAge = (($zhN -match '年满|同意继续|是的|Withallthatsaid|atleast18|areyou.*18') -or ($enN -match 'Yes,Iam|atleast18|Withallthatsaid'))
            if ($isAge) {
                $cand = @($shot.zh.boxes | Where-Object { ($_.text -replace '\s+', '') -match '实测|测〗|是的|年满|同意|继续' -and $_.y -gt 0.18 * $shot.game.rect[3] -and $_.y -lt 0.72 * $shot.game.rect[3] } | Sort-Object @{ Expression = { $_.y }; Descending = $true })
                if ($cand.Count -gt 0) { ClickBox $shot $cand[0] } else { ClickRel $shot 0.24 0.35 }
                Note '  判定：年龄确认选项 → 点选第一项'; $bsAge = $true; Start-Sleep -Milliseconds 2600; continue
            }
            $titleOnly = ($allN -match 'BrokenSky|ROKENSKY|开始游戏') -and ($zhN -notmatch '重要提示|你正尝试|虽然游戏|你好|本游戏|这是游戏|是的|莉莉|三名|冒险|乡绅|圣女|酒馆|开发者|最后一件事|年满') -and (($enN -replace 'BrokenSky|ROKENSKY|[^A-Za-z]','').Length -lt 14)
            if ($titleOnly) {
                Note ("  判定：主菜单标题画面（titleOnly={0}）→ 开始悬停扫描 Start 热区" -f $titleOnly)
                $scan = Scan-BrokenSkyStart $shot
                if ($scan) {
                    Start-Sleep -Milliseconds 2500; $verify = Shot 'bs-after-start'
                    if (HasMarker $verify) { $bsStarted = $true; $bsSuccessAt = $script:sw.Elapsed.TotalSeconds; Note ("  判定：悬停点击 Start 成功，出现正常say中文/实测 OCR：{0}" -f $verify.zh.text) }
                    else { Note '  悬停点击后尚未见标记对白，继续循环' }
                }
                Start-Sleep -Milliseconds 1000; continue
            }
            if (HasMarker $shot) { ClickRel $shot 0.5 0.5; Start-Sleep -Milliseconds 1700; continue }
            $plain = $all.Trim()
            if ($plain.Length -lt 3) {
                if ($bsAge) { $bsEmpty++ } else { $bsEmpty = 0 }
                if ($bsEmpty -ge 3) {
                    Note '  判定：年龄确认后连续空帧（影片结束）→ 尝试主菜单悬停扫描'
                    if (Scan-BrokenSkyStart $shot) { Start-Sleep -Milliseconds 2500; $verify = Shot 'bs-after-start'; if (HasMarker $verify) { $bsStarted = $true; $bsSuccessAt = $script:sw.Elapsed.TotalSeconds; Note ("  判定：悬停点击 Start 成功，出现正常say中文/实测 OCR：{0}" -f $verify.zh.text) } }
                    $bsEmpty = 0; Start-Sleep -Milliseconds 1000; continue
                }
                Note '  判定：无文字（影片/过渡）→ 点击跳过'; ClickRel $shot 0.5 0.5; Start-Sleep -Milliseconds 2000; continue
            }
            Note '  判定：非对白画面（无实测）→ 尝试悬停扫描 Start 热区'
            if (Scan-BrokenSkyStart $shot) { Start-Sleep -Milliseconds 2500; $verify = Shot 'bs-after-start'; if (HasMarker $verify) { $bsStarted = $true; $bsSuccessAt = $script:sw.Elapsed.TotalSeconds; Note ("  判定：悬停点击 Start 成功，出现正常say中文/实测 OCR：{0}" -f $verify.zh.text) } }
            Start-Sleep -Milliseconds 1000
        }
    } elseif ($Key -eq 'wife2wench') {
        $phase = 0; $clickAfter = 0; $successAt = -1.0; $lastClick = -100.0; $nameHit = -1.0
        while ($script:sw.Elapsed.TotalSeconds -lt $TimeoutSec) {
            $st = Get-GameWindow
            if (-not $st) { Start-Sleep -Milliseconds 250; continue }
            [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$st.host.hwndValue)
            $t = $script:sw.Elapsed.TotalSeconds
            $shot = Shot 'wife'
            $en = $shot.en.text; $zh = $shot.zh.text
            $looksMenu = ($en -match 'PATREON|patreon|Netorase|Chapter 9|Preferences|rences|Support Quality' -or $zh -match 'Netorase|PATREON|Chapter 9')
            $looksAgree = ($en -match 'By clicking Continue|don.t agree|You recognize that this game' -or $zh -match 'By clicking Continue|recognize that this game')
            if ($phase -eq 0) {
                if ($looksMenu) { $phase = 1; Note '  判定：主菜单已出现 → 点击 Start 按钮' ; ClickRel $shot 0.093 0.331; $lastClick = $t; $clickAfter = 1; Start-Sleep -Milliseconds 3200; continue }
                # 加载中/等待
                Start-Sleep -Milliseconds 1200; continue
            }
            if ($phase -eq 1) {
                if ($looksMenu) {
                    if (($t - $lastClick) -gt 2.5) { Note '  仍是主菜单 → 再点一次 Start（稍偏右/下自适应）'; ClickRel $shot 0.12 0.34; $lastClick = $t; $clickAfter++ }
                    Start-Sleep -Milliseconds 1500; continue
                }
                # 已离开主菜单
                $phase = 2; Note ("  判定：已离开主菜单（OCR长度 zh={0} en={1}）" -f $zh.Length, $en.Length)
            }
            if ($phase -eq 2) {
                $txt = $zh + ' ' + $en
                if ($txt -match 'Are you sure you want to quit|你确定要退出|确定要退出') {
                    [DriveNative]::Key(0x1B); Note '  判定：退出确认框 → 发送 Escape 取消（不按 Enter）'; Start-Sleep -Milliseconds 1800; continue
                }
                if ($looksAgree) {
                    $gh = $shot.game.rect[3]
                    $ab = @($shot.zh.boxes | Where-Object { $_.text -match '(?i)continue' -and $_.y -gt 0.2 * $gh -and $_.y -lt 0.55 * $gh -and $_.text -notmatch '(?i)clicking' } | Sort-Object y)
                    if ($ab.Count -gt 0) { ClickBox $shot $ab[0] } else { ClickRel $shot 0.5 0.326 }
                    Note '  判定：同意条款画面 → 点击 (1) Continue 复选框'; Start-Sleep -Milliseconds 2600; continue
                }
                if ($looksMenu) { $phase = 1; Note '  又回到主菜单'; continue }
                if ($txt -match 'Enter the name|Enter your name|Enter a name') {
                    $ghw = [DriveNative]::FindGame([long]$shot.host.hwndValue)
                    $posted = $false
                    if ($ghw -ne 0) { $posted = [DriveNative]::PostEnter($ghw) }
                    if (-not $posted) { [DriveNative]::Key(0x0D) }
                    Note ("  判定：名称输入框 → 向 SDL 子窗 hwnd=0x{0:X} PostMessage Enter 接受默认名 posted={1}" -f $ghw, $posted); Start-Sleep -Milliseconds 2600; continue
                }
                # 角色确认菜单：第一项 Yep./Sure is.（已译成带【实测】的纯中文）——用鼠标点选项框，绝不盲按 Enter
                $isWifeChoice = ($txt -match 'Yep\.|Actually, can I change|Sure is\.|Uhh\.\.\. let me fix|没错。|其实，我可以改一下吗|正是。|让我改一下')
                if ($isWifeChoice) {
                    $gh = $shot.game.rect[3]
                    $cb = @($shot.zh.boxes | Where-Object { $_.text -match '没错|正是|其实，我可以改|让我改一下' -and $_.y -gt 0.15 * $gh -and $_.y -lt 0.8 * $gh } | Sort-Object y)
                    if ($cb.Count -eq 0) { $cb = @($shot.en.boxes | Where-Object { $_.text -match '(?i)Yep|Sure is|Actually, can I change|Uhh' -and $_.y -gt 0.15 * $gh -and $_.y -lt 0.8 * $gh } | Sort-Object y) }
                    if ($cb.Count -gt 0) { ClickBox $shot $cb[0] } else { ClickRel $shot 0.5 0.46 }
                    Note '  判定：角色确认菜单 → 点击第一项'; Start-Sleep -Milliseconds 2600; continue
                }
                if ((HasMarker $shot) -and $zh.Length -gt 6) {
                    $phase = 3; $successAt = $t; Note ("  判定：正文画面已出现带「实测」的中文 OCR（t+{0:0.00}s）：{1}" -f $t, $zh)
                } else {
                    # 只用鼠标点击左上空白区推进 say/pause，避免 Enter 激活底部快捷菜单按钮
                    if (($t - $lastClick) -gt 1.6) { ClickRel $shot 0.25 0.35; $lastClick = $t }
                    Start-Sleep -Milliseconds 1000
                }
                continue
            }
            if ($phase -eq 3) {
                $txt = $zh + ' ' + $en
                if ($txt -match '翡翠少女|请输入你的名字|请输入那位') {
                    if ($nameHit -lt 0) { $nameHit = $t; Note ("  判定：此前漏翻的名称屏已显示中文 OCR（t+{0:0.00}s）：{1}" -f $t, $zh) }
                    if ($ObserveUntilSec -gt 0 -and $t -lt $ObserveUntilSec) { Start-Sleep -Milliseconds 2500; continue }
                    break
                }
                # 命中第一句后继续真实点击 10 秒，捕捉带角色名的后续 say 中文帧，然后冻结在最后一句供宿主 observed 截图
                if ($t -lt ($successAt + 10.0)) {
                    if (($t - $lastClick) -gt 1.7) { ClickRel $shot 0.25 0.35; $lastClick = $t }
                    Start-Sleep -Milliseconds 800; continue
                }
                # 名称屏回归：继续点击到角色创建结束（约 7 句），命中名称屏中文即冻结
                if ($t -lt ($successAt + 55.0)) {
                    if (($t - $lastClick) -gt 1.9) { ClickRel $shot 0.25 0.35; $lastClick = $t }
                    Start-Sleep -Milliseconds 900; continue
                }
                if ($ObserveUntilSec -gt 0 -and $t -lt $ObserveUntilSec) { Start-Sleep -Milliseconds 2500; continue }
                break
            }
        }
    } else {
        # TheHeroine 回归：只验证既有中文游戏被新 overlay/FontGroup 包后标题/菜单/快捷栏/正文仍带【实测】正常显示
        $phase = 0; $hSuccessAt = -1.0; $hLastClick = -100.0
        while ($script:sw.Elapsed.TotalSeconds -lt $TimeoutSec) {
            $t = $script:sw.Elapsed.TotalSeconds
            $st = Get-GameWindow
            if (-not $st) { Start-Sleep -Milliseconds 250; continue }
            [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$st.host.hwndValue)
            $shot = Shot 'heroine'
            $zh = $shot.zh.text; $en = $shot.en.text; $n = ($zh + ' ' + $en) -replace '\s+', ''
            if ($phase -eq 0) {
                if ($n -match '开始游戏|读取游戏|画廊|设置|退出|TheHeroine|Vendetta|实测') {
                    Note ("  heroine 标题/菜单画面 OCR：{0}" -f $zh.Substring(0, [Math]::Min(200, $zh.Length)))
                    $btn = @($shot.zh.boxes | Where-Object { ($_.text -replace '\s+', '') -match '开始游戏|开始|Start' } | Sort-Object y)
                    if ($btn.Count -gt 0) { ClickBox $shot $btn[0]; $phase = 1; $hLastClick = $t; Note '  heroine 点击「开始游戏」'; Start-Sleep -Milliseconds 2800; continue }
                }
                Start-Sleep -Milliseconds 900; continue
            }
            if ($phase -eq 1) {
                if ($n -match '实测|测〗|测】') {
                    if ($hSuccessAt -lt 0) { $hSuccessAt = $t; Note ("  heroine 进入正文后出现带实测的中文 OCR（t+{0:0.00}s）：{1}" -f $t, $zh.Substring(0, [Math]::Min(260, $zh.Length))) }
                    if ($t -lt ($hSuccessAt + 10.0)) { if (($t - $hLastClick) -gt 1.8) { ClickRel $shot 0.25 0.35; $hLastClick = $t }; Start-Sleep -Milliseconds 900; continue }
                    if ($ObserveUntilSec -gt 0 -and $t -lt $ObserveUntilSec) { Start-Sleep -Milliseconds 2500; continue }
                    break
                }
                if (($t - $hLastClick) -gt 1.8) { ClickRel $shot 0.25 0.35; $hLastClick = $t }
                Start-Sleep -Milliseconds 900; continue
            }
        }
    }
} catch {
    Note ("驱动异常：" + $_.Exception.Message + ' @ ' + $_.InvocationInfo.PositionMessage)
}
finally {
    Note ("END elapsed={0:0.00}s stages={1}" -f $script:sw.Elapsed.TotalSeconds, $script:stageNo)
    [IO.File]::WriteAllLines((Join-Path $outDir 'timeline.txt'), [string[]]$timeline, $utf8)
}
