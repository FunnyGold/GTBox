#requires -Version 5.1
# Round29 boundary check on the tested real WOLF: shrink HOST (SetWindowPos) below native 960x540 container,
# verify CenterNativeInHost negative-offset/cropping, Responding, OCR and clean close. Actual H installed, isolated data, direct real game.
param([string]$HostExe = 'H:\Game\Other\GTBox\GTBox.exe', [string]$Tag = 'wolf29-shrink', [int]$WaitFreeSec = 150)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient; Add-Type -AssemblyName UIAutomationTypes; Add-Type -AssemblyName System.Drawing; Add-Type -AssemblyName System.Windows.Forms
$utf8 = New-Object System.Text.UTF8Encoding($false)
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$runnerRoot = 'H:\File\DeepSeek\gtbox-audit-20261223\'
$winProbePath = Join-Path $repoRoot 'tools\compat-triage\WinProbe.cs'
if (-not ('CompatTriage.WinProbe' -as [type])) { Add-Type -Path $winProbePath -ReferencedAssemblies @('System.Drawing.dll') }
if (-not ('CompatAspect.WinAspect' -as [type])) { Add-Type -Path (Join-Path $repoRoot 'tools\compat-aspect\WinAspect.cs') }
[void][CompatTriage.WinProbe]::SetProcessDPIAware()
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }
if (-not ('WolfRobust.Native' -as [type])) { Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
namespace WolfRobust { public static class Native {
 [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
 [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
 [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr w, IntPtr l);
}}
'@ }
$ocrExe = Join-Path $repoRoot 'tools\compat-other-engine\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'
$gameExe = 'E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe'; $gameRoot = Split-Path -Parent $gameExe
$gameRootSlash = [IO.Path]::GetFullPath($gameRoot).TrimEnd('\') + '\'; $hExe = [IO.Path]::GetFullPath($HostExe)
$dataDir = Join-Path $runnerRoot ("data\hentaiusagi-h18740-" + $Tag); $homeDir = Join-Path $runnerRoot ("home\hentaiusagi-h18740-" + $Tag); $evDir = Join-Path $runnerRoot ("evidence\hentaiusagi-h18740-" + $Tag)
function Assert-OurPath([string]$p) { $full = [IO.Path]::GetFullPath($p); if (-not $full.StartsWith($runnerRoot, [StringComparison]::OrdinalIgnoreCase)) { throw "拒绝越界路径：$full" }; return $full }
function Write-Utf8([string]$path, [string]$text) { [void](New-Item -ItemType Directory -Force -Path (Split-Path -Parent $path)); [IO.File]::WriteAllText($path, $text, $utf8) }
function Save-Json([string]$path, $obj, [int]$depth = 50) { Write-Utf8 $path ((ConvertTo-Json -InputObject $obj -Depth $depth) + "`n") }
function Now-Str { (Get-Date).ToString('HH:mm:ss.fff') }
function Now-Iso { (Get-Date).ToString('o') }
$script:timeline = New-Object System.Collections.ArrayList
function Note([string]$m) { $line = "$(Now-Str) $m"; [void]$script:timeline.Add($line); Write-Host $line }
function Get-GameId([string]$exePath) { $norm = [IO.Path]::GetFullPath($exePath).TrimEnd('\', '/'); $md5 = [Security.Cryptography.MD5]::Create(); $hash = $md5.ComputeHash([Text.Encoding]::UTF8.GetBytes($norm.ToLowerInvariant())); return ([BitConverter]::ToString($hash) -replace '-', '').ToLowerInvariant() }
function Get-AllProcesses { @(Get-CimInstance Win32_Process | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine) }
function Get-OurGameProcesses($all) { @($all | Where-Object { $_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($gameRootSlash, [StringComparison]::OrdinalIgnoreCase) }) }
function Get-HostWindow { $ws = @([CompatTriage.WinProbe]::WindowsOf($script:appPid) | Where-Object { $_.visible -and $_.title -like 'GTBox · *' }); return ($ws | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1) }
function Get-UiaElements([long]$Hwnd) { $els = @(); try { $root = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Hwnd); foreach ($e in $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)) { try { $ct = $e.Current.ControlType.ProgrammaticName -replace '^ControlType\.', ''; $r = $e.Current.BoundingRectangle; $els += [ordered]@{ type = $ct; name = [string]$e.Current.Name; offscreen = [bool]$e.Current.IsOffscreen; enabled = [bool]$e.Current.IsEnabled; left = [int]$r.Left; top = [int]$r.Top; width = [int]$r.Width; height = [int]$r.Height } } catch { } } } catch { }; return @($els) }
function Invoke-UiaButton([long]$Hwnd, [string]$Name, [double]$Timeout = 8) { $swb = [Diagnostics.Stopwatch]::StartNew(); while ($swb.Elapsed.TotalSeconds -lt $Timeout) { try { $root = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Hwnd); $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $Name); $found = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond); if ($found -ne $null) { $p = $found.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern); $p.Invoke(); return $true } } catch { }; Start-Sleep -Milliseconds 150 }; return $false }
function Invoke-Ocr([string]$Png, [string]$Lang) { if (-not (Test-Path -LiteralPath $Png)) { return @{ rc = -1; text = ''; raw = 'png missing'; boxes = @() } }; $out = & $ocrExe $Png $Lang 2>&1 | Out-String; $rc = $LASTEXITCODE; $text = ''; $boxes = @(); foreach ($line in ($out -split "`r?`n")) { if ($line.StartsWith('TEXT=')) { $text = $line.Substring(5) } elseif ($line.StartsWith("BOX`t")) { $p = $line -split "`t"; if ($p.Count -ge 5) { $boxes += [ordered]@{ text = ($p[5..($p.Count - 1)] -join ' ') } } } }; return @{ rc = $rc; text = $text; raw = $out; boxes = @($boxes) } }
function Save-Stage([string]$name) {
    $hw = Get-HostWindow; if (-not $hw) { Note "[$name] host missing"; return $null }; $hHwnd = [IntPtr]$hw.hwndValue
    $all = @(Get-AllProcesses); $live = @(Get-OurGameProcesses $all); $desc = @([CompatAspect.WinAspect]::Descendants([long]$hw.hwndValue))
    $stat = @($desc | Where-Object { $_.visible -and $_.cls -eq 'Static' } | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1)
    $kids = @($desc | Where-Object { $_.visible -and $_.pid -ne $script:appPid -and $_.rect[2] -gt 150 -and $_.rect[3] -gt 100 -and $_.cls -notin @('Static', 'Chrome_WidgetWin_0', 'Chrome_RenderWidgetHostHWND', 'IME', 'Intermediate D3D Window') } | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true })
    $st = [ordered]@{ name = $name; at = (Now-Iso); host = [ordered]@{ hwnd = $hw.hwnd; rect = @($hw.rect); client = @($hw.client); title = $hw.title }; procStats = @(); embedded = $null; static = $null; hostPixels = $null; hostOcr = $null; gamePixels = $null; gameOcr = $null }
    foreach ($spid in (@($script:appPid) + @($live | ForEach-Object { [int]$_.ProcessId }))) { $gp = Get-Process -Id $spid -ErrorAction SilentlyContinue; if ($gp) { $st.procStats += [ordered]@{ pid = $spid; name = $gp.ProcessName; responding = $gp.Responding; cpuSec = [math]::Round([double]$gp.CPU, 2); wsMB = [math]::Round($gp.WorkingSet64 / 1MB, 1); threads = $gp.Threads.Count } } }
    if ($stat.Count -gt 0) { $st.static = [ordered]@{ hwnd = $stat[0].hwnd; rect = @($stat[0].rect); client = @($stat[0].client) } }
    if ($stat.Count -gt 0 -and $kids.Count -gt 0) {
        $k = $kids[0]; $sr = @($stat[0].rect); $gr = @($k.rect); $l = $gr[0] - $sr[0]; $t = $gr[1] - $sr[1]; $r = ($sr[0] + $sr[2]) - ($gr[0] + $gr[2]); $b = ($sr[1] + $sr[3]) - ($gr[1] + $gr[3])
        $vw = [Math]::Max(0, [Math]::Min($gr[0] + $gr[2], $sr[0] + $sr[2]) - [Math]::Max($gr[0], $sr[0])); $vh = [Math]::Max(0, [Math]::Min($gr[1] + $gr[3], $sr[1] + $sr[3]) - [Math]::Max($gr[1], $sr[1]))
        $st.embedded = [ordered]@{ hwnd = $k.hwnd; pid = $k.pid; cls = $k.cls; title = $k.title; rect = $gr; client = @($k.client); relLeft = $l; relTop = $t; relRight = $r; relBottom = $b; insideStatic = ($l -ge 0 -and $t -ge 0 -and $r -ge 0 -and $b -ge 0); centeredInStatic = ([Math]::Abs($l - $r) -le 2 -and [Math]::Abs($t - $b) -le 2); winAspect = [math]::Round($gr[2] / [math]::Max(1, $gr[3]), 4); visibleWidth = $vw; visibleHeight = $vh; visibleAreaPct = [math]::Round(100.0 * $vw * $vh / [Math]::Max(1, $gr[2] * $gr[3]), 1) }
        $gp = Join-Path $evDir ("S-$name-game.png"); if ([CompatTriage.WinProbe]::CaptureWindowRect($hHwnd, $gr[0], $gr[1], $gr[2], $gr[3], $gp)) { $st.gamePixels = [CompatTriage.WinProbe]::Stats($gp); $go = Invoke-Ocr $gp 'zh-Hans-CN'; $st.gameOcr = [ordered]@{ lang = 'zh-Hans-CN'; text = $go.text; boxes = @($go.boxes) }; Write-Utf8 (Join-Path $evDir ("S-$name-game.zh.ocr.txt")) $go.raw }
    }
    $hp = Join-Path $evDir ("S-$name-host.png"); if ([CompatTriage.WinProbe]::Capture($hHwnd, $hp, $true)) { $st.hostPixels = [CompatTriage.WinProbe]::Stats($hp); $oz = Invoke-Ocr $hp 'zh-Hans-CN'; $oe = Invoke-Ocr $hp 'en-US'; $st.hostOcr = [ordered]@{ zh = [ordered]@{ text = $oz.text }; en = [ordered]@{ text = $oe.text } }; Write-Utf8 (Join-Path $evDir ("S-$name.zh.ocr.txt")) $oz.raw; Write-Utf8 (Join-Path $evDir ("S-$name.en.ocr.txt")) $oe.raw }
    Save-Json (Join-Path $evDir ("stage-$name.json")) $st
    $emb = if ($st.embedded) { "game=$($st.embedded.hwnd) rect=$($st.embedded.rect -join ',') relStatic=$($st.embedded.relLeft)/$($st.embedded.relTop)/$($st.embedded.relRight)/$($st.embedded.relBottom) inside=$($st.embedded.insideStatic) centered=$($st.embedded.centeredInStatic) visible=$($st.embedded.visibleWidth)x$($st.embedded.visibleHeight)($($st.embedded.visibleAreaPct)%)" } else { 'not-embedded' }
    $resp = @($st.procStats | ForEach-Object { "$($_.name)#$($_.pid):responding=$($_.responding),cpu=$($_.cpuSec),ws=$($_.wsMB)MB" }) -join ' | '
    Note ("STAGE[$name] hostRect=$($st.host.rect -join ',') static=$(if($st.static){$st.static.rect -join ','}else{'-'}) | $emb | $resp")
    if ($st.hostOcr) { Note ("  OCR-host en(len=$($st.hostOcr.en.text.Length))=$($st.hostOcr.en.text) | zh(len=$($st.hostOcr.zh.text.Length))=$($st.hostOcr.zh.text)") }
    if ($st.gameOcr) { Note ("  OCR-game zh(len=$($st.gameOcr.text.Length))=$($st.gameOcr.text)") }
    if ($st.hostPixels) { Note ("  pixels host mean=$($st.hostPixels.meanLuma)/std=$($st.hostPixels.stdLuma)/colors=$($st.hostPixels.distinctColors)") }
    return $st
}
if (Test-Path -LiteralPath $evDir) { Remove-Item -LiteralPath (Assert-OurPath $evDir) -Recurse -Force }
if (Test-Path -LiteralPath $dataDir) { Remove-Item -LiteralPath (Assert-OurPath $dataDir) -Recurse -Force }
if (Test-Path -LiteralPath $homeDir) { Remove-Item -LiteralPath (Assert-OurPath $homeDir) -Recurse -Force }
foreach ($d in @('backups', 'covers', 'games', 'logs', 'projects', 'save-backups', 'save-edits', 'tmp')) { [void](New-Item -ItemType Directory -Force -Path (Join-Path $dataDir $d)) }
[void](New-Item -ItemType Directory -Force -Path $evDir)
$envMap = @{ APPDATA = (Join-Path $homeDir 'AppData\Roaming'); LOCALAPPDATA = (Join-Path $homeDir 'AppData\Local'); TEMP = (Join-Path $homeDir 'Temp'); TMP = (Join-Path $homeDir 'Temp'); USERPROFILE = $homeDir }
foreach ($k in @($envMap.APPDATA, $envMap.LOCALAPPDATA, $envMap.TEMP)) { [void](New-Item -ItemType Directory -Force -Path $k) }
$settings = [ordered]@{ Version = 1; SourceLang = 'ja'; TargetLang = 'zh-CN'; ProviderId = 'echo'; Concurrency = 1; BatchOverride = 1; TimeoutSeconds = 10; AutoCoverOnLaunch = $false; AutoBackupBeforePatch = $false; UpdateAutoCheck = $false; UpdateFeedUrl = ''; SettingsSchema = 1; EmbedLaunchMode = 'follow'; EmbedFixedWidth = 1280; EmbedFixedHeight = 720; EmbedDesignAspect = 'auto'; EmbedAspect = 'fit'; EmbedAutoRelayout = $true; EmbedFixDpiScaling = $true; EmbedHideSystemCursor = $true; EmbedCalibrationOffsetX = 0; EmbedCalibrationOffsetY = 0; EmbedCalibrationScalePercent = 100; HostOverlayGuideNeverShow = $true; HostOverlayAutoFade = $false; WindowWidth = 1320; WindowHeight = 840; AllowIl2CppAutoInstall = $false; InstallRuntimePlugin = $false; Providers = @([ordered]@{ Id = 'echo'; Enabled = $true; BaseUrl = ''; MaxCharsPerRequest = 5000; RequestsPerSecond = 100 }) }
Save-Json (Join-Path $dataDir 'settings.json') $settings 12; Write-Utf8 (Join-Path $dataDir 'glossary.json') '[]'; Write-Utf8 (Join-Path $dataDir 'tags.json') '[]'
$entry = [ordered]@{ Id = (Get-GameId $gameExe); ExePath = $gameExe; RootDir = $gameRoot; EngineId = 'generic'; EngineName = '自定义/未识别引擎（通用文本）'; Title = '変態兎頭巾'; TitleTranslated = ''; CoverPath = ''; AddedAt = 1797800000000; LastLaunchAt = 0; Notes = 'compat-wolf-embed Round29 shrink boundary isolated'; Favorite = $false; Hidden = $false; RunInJapanese = $false; TagIds = @() }
Save-Json (Join-Path $dataDir 'library.json') @($entry) 12
$script:appPid = 0; $app = $null; $main = $null
$rec = [ordered]@{ verifier = 'wolf-shrink-boundary-round29'; at = (Now-Iso); requestedExe = $hExe; gameExe = $gameExe; dataDir = $dataDir; homeDir = $homeDir; hBefore = $null; runtimeProcess = $null; appPid = 0; main = $null; clickedInjectRun = $false; stages = [ordered]@{}; actions = @(); close = [ordered]@{}; after = [ordered]@{}; status = 'pending'; error = '' }
$trackedGamePids = New-Object System.Collections.ArrayList
try {
    $swFree = [Diagnostics.Stopwatch]::StartNew()
    while ($swFree.Elapsed.TotalSeconds -lt $WaitFreeSec) { $busy = @(Get-Process -Name GTBox, Game -ErrorAction SilentlyContinue); if ($busy.Count -eq 0) { break }; Start-Sleep -Seconds 2 }
    $busy = @(Get-Process -Name GTBox, Game -ErrorAction SilentlyContinue); if ($busy.Count -gt 0) { throw ("检测到已有 GTBox/Game 进程： " + (($busy | ForEach-Object { $_.ProcessName + '#' + $_.Id }) -join ',')) }
    $rec.waitedForFreeSec = [math]::Round($swFree.Elapsed.TotalSeconds, 1)
    $hi = Get-Item -LiteralPath $hExe; $hh = (Get-FileHash -LiteralPath $hExe -Algorithm SHA256).Hash
    $rec.hBefore = [ordered]@{ path = $hExe; length = $hi.Length; lastWriteTime = $hi.LastWriteTime.ToString('o'); fileVersion = $hi.VersionInfo.FileVersion; productVersion = $hi.VersionInfo.ProductVersion; sha256 = $hh }
    Note "验收 H：$hExe FileVersion=$($hi.VersionInfo.FileVersion) ProductVersion=$($hi.VersionInfo.ProductVersion) SHA256=$hh"; Save-Json (Join-Path $evDir '00-executable.json') $rec.hBefore
    $psi = New-Object System.Diagnostics.ProcessStartInfo; $psi.FileName = $hExe; $psi.WorkingDirectory = Split-Path -Parent $hExe; $psi.UseShellExecute = $false
    $psi.EnvironmentVariables['GTBOX_DATA_DIR'] = $dataDir; $psi.EnvironmentVariables['GTBOX_NEW_OVERLAY_SKIP_GUIDE'] = '1'; foreach ($k in $envMap.Keys) { $psi.EnvironmentVariables[$k] = [string]$envMap[$k] }
    $app = [System.Diagnostics.Process]::Start($psi); $script:appPid = $app.Id; $rec.appPid = $script:appPid; Start-Sleep -Milliseconds 400
    $rt = @((Get-AllProcesses) | Where-Object { [int]$_.ProcessId -eq $script:appPid } | Select-Object -First 1); if (-not $rt) { throw '启动后找不到 GTBox 进程' }
    $rtPath = [IO.Path]::GetFullPath([string]$rt.ExecutablePath); $rtHash = (Get-FileHash -LiteralPath $rtPath -Algorithm SHA256).Hash
    $rec.runtimeProcess = [ordered]@{ pid = [int]$rt.ProcessId; path = $rt.ExecutablePath; sha256 = $rtHash; pathMatchesRequested = ($rtPath -ieq $hExe); hashMatches = ($rtHash -eq $hh) }
    if ($rtPath -ine $hExe -or $rtHash -ne $hh) { throw "实际运行 exe 不是指定 HostExe：$rtPath" }
    Note "实际启动进程 PID=$($script:appPid) path='$($rt.ExecutablePath)' SHA256=$rtHash data=$dataDir"
    $swMain = [Diagnostics.Stopwatch]::StartNew(); while ($swMain.Elapsed.TotalSeconds -lt 40 -and -not $main) { if ($app.HasExited) { break }; $ws = @([CompatTriage.WinProbe]::WindowsOf($script:appPid) | Where-Object { $_.visible -and $_.rect[2] -gt 400 -and $_.rect[3] -gt 250 -and $_.title -notlike 'GTBox · *' -and $_.title -ne 'GTBox 覆盖层' }); $m = $ws | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1; if ($m) { $main = $m; break }; Start-Sleep -Milliseconds 200 }
    if (-not $main) { throw '等不到 GTBox 主窗' }; $rec.main = $main; Note "主窗 hwnd=$($main.hwnd) rect=$($main.rect -join ',') title='$($main.title)'"
    $clicked = Invoke-UiaButton $main.hwndValue '注入运行' 8; $rec.clickedInjectRun = $clicked; Note "UIA 点击「注入运行」=$clicked"; if (-not $clicked) { throw '未找到/点中「注入运行」' }
    $script:sw = [Diagnostics.Stopwatch]::new(); $script:sw.Restart(); $embOk = $false
    while ($script:sw.Elapsed.TotalSeconds -lt 30) { $hw = Get-HostWindow; if ($hw) { $kd = @([CompatAspect.WinAspect]::Descendants([long]$hw.hwndValue) | Where-Object { $_.visible -and $_.pid -ne $script:appPid -and $_.rect[2] -gt 150 -and $_.rect[3] -gt 100 -and $_.cls -notin @('Static', 'Chrome_WidgetWin_0', 'Chrome_RenderWidgetHostHWND', 'IME') }); if ($kd.Count -gt 0) { $embOk = $true; break } }; Start-Sleep -Milliseconds 250 }
    if (-not $embOk) { throw '未等到游戏子窗嵌入宿主' }
    Start-Sleep -Milliseconds 5200
    $stages = $rec.stages; $stages['initial'] = Save-Stage 'initial'
    $hw0 = Get-HostWindow; $orig = @($hw0.rect); $hHwnd = [IntPtr]$hw0.hwndValue
    $rec.origHostRect = $orig
    $seq = @(@{ name = 'shrink-1024x720'; w = 1024; h = 720 }, @{ name = 'shrink-900x650'; w = 900; h = 650 }, @{ name = 'shrink-760x560'; w = 760; h = 560 })
    foreach ($s in $seq) {
        $hwNow = Get-HostWindow; $hhNow = [IntPtr]$hwNow.hwndValue; $rr = @($hwNow.rect)
        $ok = [WolfRobust.Native]::SetWindowPos($hhNow, [IntPtr]::Zero, [int]$rr[0], [int]$rr[1], [int]$s.w, [int]$s.h, 0x0004 -bor 0x0010)
        $rec.actions += [ordered]@{ name = $s.name; api = "SetWindowPos(host, $($rr[0]),$($rr[1]), $($s.w),$($s.h), NOZORDER|NOACTIVATE)"; requested = "$($s.w)x$($s.h)"; dispatched = $ok }
        Note "ACTION $($s.name)：请求 $($s.w)x$($s.h) dispatched=$ok"
        Start-Sleep -Milliseconds 1900
        $stages[$s.name] = Save-Stage $s.name
    }
    $hwR = Get-HostWindow; $hhR = [IntPtr]$hwR.hwndValue
    $rec.actions += [ordered]@{ name = 'restore-size'; api = "SetWindowPos(host, $($orig[0]),$($orig[1]), $($orig[2]),$($orig[3]), NOZORDER|NOACTIVATE)"; dispatched = [WolfRobust.Native]::SetWindowPos($hhR, [IntPtr]::Zero, [int]$orig[0], [int]$orig[1], [int]$orig[2], [int]$orig[3], 0x0004 -bor 0x0010) }
    Note "ACTION restore-size：请求 $($orig[2])x$($orig[3])"
    Start-Sleep -Milliseconds 1900
    $stages['restored-size'] = Save-Stage 'restored-size'
    foreach ($gp in @(Get-OurGameProcesses (Get-AllProcesses))) { if (-not $trackedGamePids.Contains([int]$gp.ProcessId)) { [void]$trackedGamePids.Add([int]$gp.ProcessId) } }
    $hwBefore = Get-HostWindow
    if ($hwBefore) {
        $hostH = [IntPtr]$hwBefore.hwndValue; $swc = [Diagnostics.Stopwatch]::StartNew(); $sent = [CompatTriage.WinProbe]::CloseWindow($hostH); Note "关闭宿主：CloseWindow($($hwBefore.hwnd)) sent=$sent"
        $gameGone = -1.0; $hostGone = -1.0; $mainFgAt = -1.0
        while ($swc.Elapsed.TotalSeconds -lt 18) {
            Start-Sleep -Milliseconds 120
            $procNow = @(Get-Process -Name GTBox, Game -ErrorAction SilentlyContinue); $ours = @($procNow | Where-Object { $_.Id -eq $script:appPid -or $trackedGamePids.Contains([int]$_.Id) })
            $gameAlive = @($ours | Where-Object { $trackedGamePids.Contains([int]$_.Id) }).Count -gt 0; $hostAlive = [WolfRobust.Native]::IsWindow($hostH)
            if ($gameGone -lt 0 -and -not $gameAlive) { $gameGone = $swc.Elapsed.TotalMilliseconds }
            if ($hostGone -lt 0 -and -not $hostAlive) { $hostGone = $swc.Elapsed.TotalMilliseconds }
            $fg = [CompatTriage.WinProbe]::GetForegroundWindow(); $fi = [CompatTriage.WinProbe]::Info($fg, $true)
            if ($mainFgAt -lt 0 -and [int]$fi.pid -eq $script:appPid -and -not $hostAlive) { $mainFgAt = $swc.Elapsed.TotalMilliseconds }
            if ($gameGone -ge 0 -and $hostGone -ge 0 -and $mainFgAt -ge 0) { break }
        }
        $rec.close = [ordered]@{ mode = 'host-WM_CLOSE'; sent = $sent; gameGoneMs = [int]$gameGone; hostGoneMs = [int]$hostGone; mainForegroundMs = [int]$mainFgAt }
        Note "关闭观察：gameGoneMs=$([int]$gameGone) hostGoneMs=$([int]$hostGone) mainForegroundMs=$([int]$mainFgAt)"
        Start-Sleep -Milliseconds 1200
        $mi = [CompatTriage.WinProbe]::Info([IntPtr][long]$main.hwndValue, $true); $fgf = [CompatTriage.WinProbe]::GetForegroundWindow(); $fgfi = [CompatTriage.WinProbe]::Info($fgf, $true)
        $appNow = @(Get-Process -Id $script:appPid -ErrorAction SilentlyContinue)
        $rec.after = [ordered]@{ observedAt = (Now-Iso); appAlive = ($appNow.Count -gt 0); residualGamePids = @(Get-Process -Name Game -ErrorAction SilentlyContinue | Where-Object { $trackedGamePids.Contains([int]$_.Id) } | ForEach-Object { $_.Id }); mainAfter = [ordered]@{ visible = $mi.visible; iconic = $mi.iconic; isForeground = ([int]$fgfi.pid -eq $script:appPid); rect = @($mi.rect); title = $mi.title }; foregroundAfter = [ordered]@{ pid = $fgfi.pid; process = $fgfi.process; title = $fgfi.title } }
        Note ("关闭后最终：appAlive=$($rec.after.appAlive) residualGamePids=[$($rec.after.residualGamePids -join ',')] mainAfter.visible=$($mi.visible) mainAfter.isForeground=$($mi.isForeground) mainAfter.rect=$($mi.rect -join ',') fg=$($fgfi.process)#$($fgfi.pid) '$($fgfi.title)'")
        try { if ($mi.visible) { [void][CompatTriage.WinProbe]::Capture([IntPtr][long]$main.hwndValue, (Join-Path $evDir 'after-close-main.png'), $true) } } catch { }
    }
    $rec.status = 'observed'
} catch { $rec.error = $_.Exception.ToString(); Note ("EXCEPTION: " + $_.Exception.Message) }
finally {
    try {
        foreach ($g in @(Get-OurGameProcesses (Get-AllProcesses))) { $gid = [int]$g.ProcessId; if (-not $trackedGamePids.Contains($gid)) { [void]$trackedGamePids.Add($gid) } }
        foreach ($gid in @($trackedGamePids)) { $p = Get-Process -Id $gid -ErrorAction SilentlyContinue; if ($p) { try { [void]$p.CloseMainWindow(); if (-not $p.WaitForExit(1200)) { Stop-Process -Id $gid -Force } } catch { try { Stop-Process -Id $gid -Force } catch { } } } }
        if ($script:appPid -gt 0) { $pa = Get-Process -Id $script:appPid -ErrorAction SilentlyContinue; if ($pa) { Note 'finally：本次 GTBox 仍存活，结束之'; try { Stop-Process -Id $script:appPid -Force } catch { } } }
        Start-Sleep -Milliseconds 300; $left = @(Get-Process -Name GTBox, Game -ErrorAction SilentlyContinue)
        $rec.finally = [ordered]@{ cleanedAt = (Now-Iso); leftoverGtboxGameAny = @($left | ForEach-Object { $_.ProcessName + '#' + $_.Id }) }
        Note ("finally 清理完成：本会话 PID app=$($script:appPid) game=[$($trackedGamePids -join ',')]；当前任意 GTBox/Game 进程=[" + (($left | ForEach-Object { $_.ProcessName + '#' + $_.Id }) -join ',') + ']')
    } catch { }
    $rec.timeline = @($script:timeline); try { Save-Json (Join-Path $evDir 'result.json') $rec } catch { }; try { Write-Utf8 (Join-Path $evDir 'timeline.txt') (($script:timeline -join "`n") + "`n") } catch { }
}
if ($rec.error) { exit 1 } else { exit 0 }
