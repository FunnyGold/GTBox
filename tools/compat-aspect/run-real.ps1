#requires -Version 5.1
# compat-aspect: real GTBox main window -> UIA 'inject run' -> host/embedded geometry + OCR -> close game/host -> return to main.
# Uses its own isolated copies/data under E:\Downloads\DeepSeek\gtbox-compat-20261221\aspect-fix.
# Only reads/writes its own isolated copies; never touches H install or real user data.
param(
    [Parameter(Mandatory = $true)][string]$Key,
    [string]$Tag = 'real',
    [string]$AppExe = '',
    [ValidateSet('game', 'host')][string]$CloseMode = 'game',
    [double]$WaitSec = 45,
    [double]$ObserveSec = 8,
    [switch]$StressResize,
    [switch]$KeepOpen
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$winProbePath = Join-Path $repoRoot 'tools\compat-triage\WinProbe.cs'
if (-not ('CompatTriage.WinProbe' -as [type])) {
    Add-Type -Path $winProbePath -ReferencedAssemblies @('System.Drawing.dll')
}
if (-not ('CompatAspect.WinAspect' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot 'WinAspect.cs')
}
[void][CompatTriage.WinProbe]::SetProcessDPIAware()
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }
$utf8 = New-Object System.Text.UTF8Encoding($false)
$blankDir = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\aspect-fix\runtime'
$evDir = Join-Path $PSScriptRoot "evidence\real\$Key-$Tag"
if (Test-Path -LiteralPath $evDir) { Remove-Item -LiteralPath $evDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $evDir | Out-Null
if (-not $AppExe) { $AppExe = Join-Path $PSScriptRoot 'build\src-snapshot\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe' }
$AppExe = [IO.Path]::GetFullPath($AppExe)
if (-not (Test-Path -LiteralPath $AppExe)) { throw "找不到测试 AppExe：$AppExe" }
$ocrExe = Join-Path $repoRoot 'tools\compat-triage\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'

$samples = @{
    'kiri-hero4'   = @{ exe = '犯され勇者Ⅳ～ANOTHER STORY～.exe'; engine = 'kirikiri'; engineName = 'Kirikiri 2 / Z'; title = '[汉化] 被侵犯的勇者IV～ANOTHER STORY～（犯され勇者IV～ANOTHER STORY～）' }
    'vxace-sayoko' = @{ exe = 'Game.exe'; engine = 'vxace'; engineName = 'RPG Maker VX Ace'; title = 'sayoko' }
    'vxace-lonarpg'= @{ exe = 'Game.exe'; engine = 'vxace'; engineName = 'RPG Maker VX Ace'; title = 'LonaRPG' }
    'mv-nursery'   = @{ exe = 'Game.exe'; engine = 'mv'; engineName = 'RPG Maker MV'; title = 'A Nursery Tale Story' }
    'kiri-taimanin'= @{ exe = 'Taimanin_Yukikaze.exe'; engine = 'kirikiri'; engineName = 'Kirikiri 2 / Z'; title = '对魔忍雪风' }
}
if (-not $samples.ContainsKey($Key)) { throw "未知 Key：$Key" }
$s = $samples[$Key]
$gameRoot = Join-Path (Split-Path -Parent $blankDir) "games\$Key"
$gameExe = Join-Path $gameRoot $s.exe
if (-not (Test-Path -LiteralPath $gameExe)) { throw "隔离副本不存在：$gameExe" }
$dataDir = Join-Path $blankDir "data\$Key-$Tag"
$homeDir = Join-Path $blankDir "home\$Key-$Tag"

function Write-Utf8([string]$path, [string]$text) {
    [void](New-Item -ItemType Directory -Force -Path (Split-Path -Parent $path))
    [IO.File]::WriteAllText($path, $text, $utf8)
}
function Save-Json([string]$path, $obj, [int]$depth = 30) { Write-Utf8 $path ((ConvertTo-Json -InputObject $obj -Depth $depth) + "`n") }
function Now-Str { (Get-Date).ToString('HH:mm:ss.fff') }
function Now-Iso { (Get-Date).ToString('o') }
$timeline = New-Object System.Collections.ArrayList
function Note([string]$m) { $line = "$(Now-Str) $m"; [void]$timeline.Add($line); Write-Host $line }
function Get-GameId([string]$exePath) {
    $norm = [IO.Path]::GetFullPath($exePath).TrimEnd('\', '/')
    $md5 = [Security.Cryptography.MD5]::Create()
    $hash = $md5.ComputeHash([Text.Encoding]::UTF8.GetBytes($norm.ToLowerInvariant()))
    return ([BitConverter]::ToString($hash) -replace '-', '').ToLowerInvariant()
}
function Get-UiaElements([long]$Hwnd) {
    $els = @()
    try {
        $root = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Hwnd)
        $all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
        foreach ($e in $all) {
            try {
                $ct = $e.Current.ControlType.ProgrammaticName -replace '^ControlType\.', ''
                $rect = $e.Current.BoundingRectangle
                $els += [ordered]@{ type = $ct; name = [string]$e.Current.Name; aid = [string]$e.Current.AutomationId; offscreen = [bool]$e.Current.IsOffscreen; enabled = [bool]$e.Current.IsEnabled; left = [int]$rect.Left; top = [int]$rect.Top; width = [int]$rect.Width; height = [int]$rect.Height }
            } catch { }
        }
    } catch { }
    return @($els)
}
function Invoke-UiaButton([long]$Hwnd, [string]$Name, [double]$Timeout = 8) {
    $swb = [Diagnostics.Stopwatch]::StartNew()
    while ($swb.Elapsed.TotalSeconds -lt $Timeout) {
        try {
            $root = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Hwnd)
            $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $Name)
            $found = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
            if ($found -ne $null) {
                $p = $found.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
                $p.Invoke()
                return $true
            }
        } catch { }
        Start-Sleep -Milliseconds 150
    }
    return $false
}
function Get-GameProcs([string[]]$Already) {
    $rootSlash = [IO.Path]::GetFullPath($gameRoot).TrimEnd('\') + '\'
    $out = @()
    foreach ($p in @(Get-CimInstance Win32_Process | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine, CreationDate)) {
        if ($p.ExecutablePath -and ([string]$p.ExecutablePath).StartsWith($rootSlash, [StringComparison]::OrdinalIgnoreCase) -and ($Already -notcontains [int]$p.ProcessId)) { $out += $p }
    }
    return @($out)
}
function Get-LiveGamePids([int[]]$Candidates) {
    $rootSlash = [IO.Path]::GetFullPath($gameRoot).TrimEnd('\') + '\'
    $out = @()
    foreach ($id in @($Candidates | Select-Object -Unique)) {
        if (-not (Get-Process -Id $id -ErrorAction SilentlyContinue)) { continue }
        $c = @(Get-CimInstance Win32_Process -Filter "ProcessId=$id" | Select-Object -First 1)
        if ($c -and $c.ExecutablePath -and ([string]$c.ExecutablePath).StartsWith($rootSlash, [StringComparison]::OrdinalIgnoreCase)) { $out += [int]$id }
    }
    return @($out)
}
function Get-NewTopWindows([int]$ProcPid, [string]$ExcludeHwnd) {
    return @([CompatTriage.WinProbe]::WindowsOf($ProcPid) | Where-Object { $_.visible -and $_.rect[2] -gt 40 -and $_.rect[3] -gt 30 -and $_.hwnd -ne $ExcludeHwnd })
}
function Get-WinText($w) {
    return ("hwnd={0} pid={1}({2}) vis={3} icon={4} rect={5},{6},{7},{8} client={9}x{10} class='{11}' title='{12}' parent={13}" -f `
        $w.hwnd, $w.pid, $w.process, $w.visible, $w.iconic, $w.rect[0], $w.rect[1], $w.rect[2], $w.rect[3], $w.clientScreen[2], $w.clientScreen[3], $w.cls, $w.title, $w.parent)
}
function Invoke-Ocr([string]$Png, [string]$Lang = 'zh-Hans-CN') {
    if (-not (Test-Path -LiteralPath $OcrExe)) { return @{ rc = -1; text = ''; raw = 'OcrRead.exe missing' } }
    $out = & $ocrExe $Png $Lang 2>&1 | Out-String
    $rc = $LASTEXITCODE
    $text = ''
    foreach ($line in ($out -split "`r?`n")) { if ($line.StartsWith('TEXT=')) { $text = $line.Substring(5) } }
    return @{ rc = $rc; text = $text; raw = $out }
}

# 隔离数据：只从零写最小设置，不含任何 H 真实数据。
if (Test-Path -LiteralPath $dataDir) { Remove-Item -LiteralPath $dataDir -Recurse -Force }
foreach ($d in @('backups', 'covers', 'games', 'logs', 'projects', 'save-backups', 'save-edits', 'tmp')) { [void](New-Item -ItemType Directory -Force -Path (Join-Path $dataDir $d)) }
$settings = [ordered]@{
    Version = 1; SourceLang = 'ja'; TargetLang = 'zh-CN'; ProviderId = 'echo'
    Concurrency = 1; BatchOverride = 1; TimeoutSeconds = 10
    AutoCoverOnLaunch = $false; AutoBackupBeforePatch = $false
    UpdateAutoCheck = $false; UpdateFeedUrl = ''
    SettingsSchema = 1
    EmbedLaunchMode = 'follow'; EmbedFixedWidth = 1280; EmbedFixedHeight = 720
    EmbedDesignAspect = 'auto'; EmbedAspect = 'fit'; EmbedAutoRelayout = $true
    EmbedFixDpiScaling = $true; EmbedHideSystemCursor = $true
    EmbedCalibrationOffsetX = 0; EmbedCalibrationOffsetY = 0; EmbedCalibrationScalePercent = 100
    HostOverlayGuideNeverShow = $true; HostOverlayAutoFade = $false
    WindowWidth = 1320; WindowHeight = 840
    AllowIl2CppAutoInstall = $false; InstallRuntimePlugin = $false
    Providers = @([ordered]@{ Id = 'echo'; Enabled = $true; BaseUrl = ''; MaxCharsPerRequest = 5000; RequestsPerSecond = 100 })
}
Save-Json (Join-Path $dataDir 'settings.json') $settings 12
Write-Utf8 (Join-Path $dataDir 'glossary.json') '[]'
Write-Utf8 (Join-Path $dataDir 'tags.json') '[]'
$entry = [ordered]@{
    Id = (Get-GameId $gameExe); ExePath = $gameExe; RootDir = $gameRoot
    EngineId = $s.engine; EngineName = $s.engineName; Title = $s.title
    TitleTranslated = ''; CoverPath = ''; AddedAt = 1797800000000; LastLaunchAt = 0
    Notes = 'compat-launcher isolated copy'; Favorite = $false; Hidden = $false; RunInJapanese = $false; TagIds = @()
}
Save-Json (Join-Path $dataDir 'library.json') @($entry) 12
$envMap = @{ APPDATA = (Join-Path $homeDir 'AppData\Roaming'); LOCALAPPDATA = (Join-Path $homeDir 'AppData\Local'); TEMP = (Join-Path $homeDir 'Temp'); TMP = (Join-Path $homeDir 'Temp'); USERPROFILE = $homeDir }
foreach ($k in @($envMap.APPDATA, $envMap.LOCALAPPDATA, $envMap.TEMP)) { [void](New-Item -ItemType Directory -Force -Path $k) }

$rec = [ordered]@{
    key = $Key; tag = $Tag; title = $s.title; engine = $s.engine; at = (Now-Iso); closeMode = $CloseMode
    appExe = $AppExe; gameExe = $gameExe; gameRoot = $gameRoot; dataDir = $dataDir; status = 'pending'
    main = $null; host = $null; embedded = $null; clickedInjectRun = $false; gameProcs = @(); hostWindowsSeen = @()
    wait = $null; hostSeen = $false; embeddedSeen = $false; screenshot = ''; ocrText = ''; pixels = $null
    aspectWindows = @(); aspectStages = @(); aspectGamePid = 0; aspectSamples = @(); exitDialogs = @()
    close = [ordered]@{}; gtboxLogKeyLines = @(); aliveGamePidsAtFinish = @(); leftPidsByFinally = @(); finishedAt = ''
}
$app = $null; $appPid = 0; $main = $null; $trackedGamePids = @()
$aspectSigs = @{}
$close = $rec.close
try {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $AppExe
    $psi.WorkingDirectory = Split-Path -Parent $AppExe
    $psi.UseShellExecute = $false
    $psi.EnvironmentVariables['GTBOX_DATA_DIR'] = $dataDir
    foreach ($k in $envMap.Keys) { $psi.EnvironmentVariables[$k] = [string]$envMap[$k] }
    $app = [System.Diagnostics.Process]::Start($psi)
    $appPid = $app.Id
    $rec.appPid = $appPid
    Note "GTBox(Debug隔离构建) 启动 PID=$appPid data=$dataDir"
    $swApp = [Diagnostics.Stopwatch]::StartNew()
    while ($swApp.Elapsed.TotalSeconds -lt 40) {
        if ($app.HasExited) { break }
        $ws = @([CompatTriage.WinProbe]::WindowsOf($appPid) | Where-Object { $_.visible -and $_.rect[2] -gt 400 -and $_.rect[3] -gt 250 })
        $m = $ws | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1
        if ($m) { $main = $m; break }
        Start-Sleep -Milliseconds 250
    }
    if (-not $main) { throw "未等到 GTBox 主窗口（appExited=$($app.HasExited)）" }
    $rec.main = $main
    Note ("主窗出现 t+{0:0.0}s：{1}" -f $swApp.Elapsed.TotalSeconds, (Get-WinText $main))
    Start-Sleep -Milliseconds 2200
    $mainButtons = @(Get-UiaElements $main.hwndValue | Where-Object { $_.type -eq 'Button' -and $_.name } | ForEach-Object { $_.name })
    Save-Json (Join-Path $evDir '00-main-buttons.json') $mainButtons
    Note ("主窗按钮：" + ($mainButtons -join ' | '))
    [void][CompatTriage.WinProbe]::Capture([IntPtr]$main.hwndValue, (Join-Path $evDir '00-main.png'), $true)
    $clicked = Invoke-UiaButton $main.hwndValue '注入运行' 8
    $rec.clickedInjectRun = $clicked
    Note "UIA 点击「注入运行」=$clicked"
    if (-not $clicked) { throw ('未找到/点中「注入运行」；按钮：' + ($mainButtons -join ' | ')) }

    $sw = [Diagnostics.Stopwatch]::StartNew()
    $hostSeen = $null; $hostAt = -1.0; $embSeen = $null; $obsAt = -1.0; $observed = $false
    $procAt = -1.0; $seenHostSigs = @{}; $seenProcIds = @{}
    while ($sw.Elapsed.TotalSeconds -lt $WaitSec) {
        $gtWins = Get-NewTopWindows $appPid $main.hwnd -ErrorAction SilentlyContinue
        foreach ($w in $gtWins) {
            if ($w.title -eq 'GTBox 覆盖层') { continue }
            $sig = "$($w.hwnd)|$($w.title)|$($w.cls)|$($w.rect -join ',')"
            if (-not $seenHostSigs.ContainsKey($sig)) {
                $seenHostSigs[$sig] = $true
                $rec.hostWindowsSeen += [ordered]@{ atSec = [math]::Round($sw.Elapsed.TotalSeconds, 2); hwnd = $w.hwnd; cls = $w.cls; title = $w.title; rect = $w.rect; pid = $w.pid; owner = $w.owner }
                Note ("t+{0:0.00}s GTBox 顶层新窗口：{1}" -f $sw.Elapsed.TotalSeconds, (Get-WinText $w))
            }
            if ($w.title -like 'GTBox · *' -and -not $hostSeen) { $hostSeen = $w; $hostAt = $sw.Elapsed.TotalSeconds; $rec.host = $w; Note ("宿主窗口出现 t+{0:0.00}s hwnd={1}" -f $hostAt, $w.hwnd) }
        }
        foreach ($np in @(Get-GameProcs $trackedGamePids)) {
            $id = [int]$np.ProcessId
            if (-not $seenProcIds.ContainsKey($id)) {
                $seenProcIds[$id] = $true
                $trackedGamePids += $id
                if ($procAt -lt 0) { $procAt = $sw.Elapsed.TotalSeconds }
                $rec.gameProcs += [ordered]@{ atSec = [math]::Round($sw.Elapsed.TotalSeconds, 2); pid = $id; ppid = [int]$np.ParentProcessId; name = $np.Name; path = $np.ExecutablePath; cmd = $np.CommandLine }
                $cmdShort = ([string]$np.CommandLine).Substring(0, [Math]::Min(180, ([string]$np.CommandLine).Length))
                Note ("t+{0:0.00}s 游戏进程出现 PID={1} parent={2} path='{3}' cmd='{4}'" -f $sw.Elapsed.TotalSeconds, $id, $np.ParentProcessId, $np.ExecutablePath, $cmdShort)
            }
        }
        # --- compat-aspect: watch full window tree of every game process (top-level + descendants, incl. hidden). ---
        foreach ($gpid in @($trackedGamePids)) {
            $aw = @([CompatAspect.WinAspect]::AllOfPid([int]$gpid))
            $sigA = (($aw | ForEach-Object { "$($_.hwnd)|$($_.cls)|$($_.topLevel)|$($_.visible)|$($_.parent)|$($_.owner)|$($_.style)|$($_.rect -join ',')|$($_.client -join 'x')" }) -join ';') + "|H=$($hostSeen.hwnd)"
            if (-not $aspectSigs.ContainsKey([string]$gpid)) { $aspectSigs[[string]$gpid] = '' }
            if ($aspectSigs[[string]$gpid] -ne $sigA) {
                $aspectSigs[[string]$gpid] = $sigA
                $tt = [math]::Round($sw.Elapsed.TotalSeconds, 2)
                if (-not $rec.aspectGamePid) { $rec.aspectGamePid = [int]$gpid }
                $lines = @()
                foreach ($ln in ($aw | ForEach-Object { $_.Line() })) { if ($ln -match "cls='(TTVPWindowForm|TApplication|TScrollBox|TTVPMainForm|Win32|#32770)'") { $lines += $ln } }
                Note ("t+{0:0.00}s [aspect] game pid={1} window tree changed (hostSeen={2}):" -f $tt, $gpid, [bool]$hostSeen)
                foreach ($ln in $lines) { Note ("    " + $ln); $rec.aspectWindows += [ordered]@{ t = $tt; pid = [int]$gpid; line = $ln } }
                $rec.aspectStages += [ordered]@{ t = $tt; pid = [int]$gpid; hostSeen = [bool]$hostSeen; lines = $lines }
            }
        }
        if ($hostSeen -and -not $embSeen) {
            $kids = @([CompatTriage.WinProbe]::ChildrenOf($hostSeen.hwndValue) | Where-Object { $_.visible -and $_.rect[2] -gt 150 -and $_.rect[3] -gt 100 -and $_.pid -ne $appPid })
            if ($kids.Count -gt 0) {
                $embSeen = $kids | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1
                $rec.embedded = $embSeen
                Note ("t+{0:0.00}s 宿主内出现游戏子窗口：{1}" -f $sw.Elapsed.TotalSeconds, (Get-WinText $embSeen))
            }
        }
        if ($hostSeen -and -not $observed -and $sw.Elapsed.TotalSeconds -ge ($hostAt + $ObserveSec)) {
            $observed = $true; $obsAt = $sw.Elapsed.TotalSeconds
            $allGt = @([CompatTriage.WinProbe]::WindowsOf($appPid) | Where-Object { $_.visible })
            $hostNow = $allGt | Where-Object { $_.title -like 'GTBox · *' } | Select-Object -First 1
            $snap = [ordered]@{
                atSec = [math]::Round($sw.Elapsed.TotalSeconds, 2)
                gtTopWindows = $allGt
                hostChildren = if ($hostNow) { @([CompatTriage.WinProbe]::ChildrenOf($hostNow.hwndValue) | Where-Object { $_.visible -and $_.rect[2] -gt 20 }) } else { @() }
                hostDescendants = if ($hostNow) { @([CompatAspect.WinAspect]::Descendants([long]$hostNow.hwndValue)) } else { @() }
                aspectGamePid = $rec.aspectGamePid
                aspectGameTree = if ($rec.aspectGamePid) { @([CompatAspect.WinAspect]::AllOfPid([int]$rec.aspectGamePid)) } else { @() }
                foreground = [CompatTriage.WinProbe]::Hex([CompatTriage.WinProbe]::GetForegroundWindow())
            }
            Save-Json (Join-Path $evDir '03-running-snapshot.json') $snap
            if ($rec.aspectGamePid) {
                $tlines = @("host window: " + (Get-WinText $hostNow))
                $tlines += "--- host descendants (all, any pid) ---"
                $tlines += @($snap.hostDescendants | ForEach-Object { $_.Line() })
                $tlines += "--- game pid $($rec.aspectGamePid) top-level + descendants ---"
                $tlines += @($snap.aspectGameTree | ForEach-Object { $_.Line() })
                Write-Utf8 (Join-Path $evDir '03-window-tree.txt') (($tlines -join "`n") + "`n")
                Note "03-window-tree.txt saved"
                foreach ($ln in @($snap.hostDescendants | Where-Object { $_.cls -match 'TTVPWindowForm|TApplication|TScrollBox' -or $_.title -like 'GTBox · *' } | ForEach-Object { $_.Line() })) { Note ("  [hostdesc] " + $ln) }
                foreach ($ln in @($snap.aspectGameTree | Where-Object { $_.cls -match 'TTVPWindowForm|TApplication|TScrollBox|TTVPMainForm' } | ForEach-Object { $_.Line() })) { Note ("  [game] " + $ln) }
                # Capture the real top-level game window (if it is still a visible independent top-level window, i.e. not embedded).
                foreach ($gw in @($snap.aspectGameTree | Where-Object { $_.topLevel -and $_.visible -and $_.rect[2] -gt 200 -and $_.rect[3] -gt 150 -and $_.cls -ne 'TApplication' })) {
                    $gp = Join-Path $evDir ("03-real-top-" + $gw.hwndValue.ToString('X') + ".png")
                    if ([CompatTriage.WinProbe]::Capture([IntPtr]$gw.hwndValue, $gp, $true)) {
                        $goc = Invoke-Ocr $gp 'zh-Hans-CN'
                        Write-Utf8 ($gp -replace '\.png$', '.ocr.txt') $goc.raw
                        Note ("real top-level game window $($gw.cls) $($gw.hwnd) captured; OCR=" + $goc.text)
                    }
                }
            }
            if ($hostNow) {
                $hPng = Join-Path $evDir '03-host.png'
                if ([CompatTriage.WinProbe]::Capture([IntPtr]$hostNow.hwndValue, $hPng, $true)) {
                    $st = [CompatTriage.WinProbe]::Stats($hPng)
                    $oc = Invoke-Ocr $hPng 'zh-Hans-CN'
                    Write-Utf8 (Join-Path $evDir '03-host.ocr.txt') $oc.raw
                    $rec.screenshot = $hPng; $rec.ocrText = $oc.text; $rec.pixels = $st
                    Note ("t+{0:0.00}s 宿主截图 meanLuma={1} std={2} darkRatio={3} colors={4}; OCR(len={5})={6}" -f $sw.Elapsed.TotalSeconds, $st.meanLuma, $st.stdLuma, $st.darkRatio, $st.distinctColors, $oc.text.Length, ($oc.text.Substring(0, [Math]::Min(300, $oc.text.Length))))
                }
                $hu = @(Get-UiaElements $hostNow.hwndValue)
                Save-Json (Join-Path $evDir '03-host.uia.json') $hu
                $hbtns = @($hu | Where-Object { $_.type -eq 'Button' -and $_.name } | ForEach-Object { $_.name } | Select-Object -Unique)
                $htexts = @($hu | Where-Object { $_.type -eq 'Text' -and $_.name } | ForEach-Object { $_.name } | Select-Object -Unique -First 60)
                Note ("宿主按钮：" + ($hbtns -join ' | '))
                Note ("宿主文本前60：" + ($htexts -join ' | '))
                if ($htexts -match '正在等待游戏|游戏启动失败|等不到游戏主窗口') { Note '宿主 UIA 文本仍含等待/失败提示（需结合截图/子窗口判断）' }
            } else {
                Note '观察时刻宿主窗口已不在（可能游戏/宿主已退出）'
            }
            if ($StressResize -and $hostNow) {
                $hHwnd = [IntPtr]$hostNow.hwndValue
                $origInfo = [CompatTriage.WinProbe]::Info($hHwnd, $true)
                $origRect = $origInfo.rect
                function Save-AspectSample([string]$stage, [string]$pngPath) {
                    $hw = @([CompatTriage.WinProbe]::WindowsOf($appPid) | Where-Object { $_.visible -and $_.title -like 'GTBox · *' } | Select-Object -First 1)
                    if ($hw.Count -eq 0) { return }
                    $sample = [ordered]@{ stage = $stage; at = (Now-Iso); host = $hw[0]; hostDescendants = @([CompatAspect.WinAspect]::Descendants([long]$hw[0].hwndValue)); gameTree = @() }
                    if ($rec.aspectGamePid) { $sample.gameTree = @([CompatAspect.WinAspect]::AllOfPid([int]$rec.aspectGamePid)) }
                    Save-Json (Join-Path $evDir ("03-" + $stage + ".json")) $sample
                    $rec.aspectSamples += $sample
                    if ($pngPath) {
                        if ([CompatTriage.WinProbe]::Capture($hHwnd, $pngPath, $true)) {
                            $st = [CompatTriage.WinProbe]::Stats($pngPath)
                            $oc = Invoke-Ocr $pngPath 'zh-Hans-CN'
                            Write-Utf8 ($pngPath -replace '\.png$', '.ocr.txt') $oc.raw
                            Note ("[$stage] host $($hw[0].rect -join ',') pixels(mean={0:0.0} dark={1:0.000} colors={2}) OCR={3}" -f $st.meanLuma, $st.darkRatio, $st.distinctColors, $oc.text)
                        }
                    }
                    Note ("[$stage] host rect=$($hw[0].rect -join ',') client=$($hw[0].client[2])x$($hw[0].client[3])")
                    foreach ($ln in @($sample.hostDescendants | Where-Object { $_.cls -match 'TTVPWindowForm|TApplication|TScrollBox' -and $_.visible } | ForEach-Object { $_.Line() })) { Note ("[$stage] hostdesc " + $ln) }
                    foreach ($ln in @($sample.gameTree | Where-Object { $_.cls -match 'TTVPWindowForm|TApplication|TScrollBox' -and $_.visible } | ForEach-Object { $_.Line() })) { Note ("[$stage] game " + $ln) }
                }
                Note '[aspect] StressResize: maximize -> restore -> shrink(1100x760) -> original'
                [void][CompatTriage.WinProbe]::ShowWindow($hHwnd, 3)
                Start-Sleep -Milliseconds 1800
                Save-AspectSample 'maximized' (Join-Path $evDir '03-maximized.png')
                [void][CompatTriage.WinProbe]::ShowWindow($hHwnd, 9)
                Start-Sleep -Milliseconds 1800
                Save-AspectSample 'restored' (Join-Path $evDir '03-restored.png')
                [void][CompatTriage.WinProbe]::MoveWindow($hHwnd, $origRect[0], $origRect[1], 1100, 760, $true)
                Start-Sleep -Milliseconds 1800
                Save-AspectSample 'shrunk' (Join-Path $evDir '03-shrunk.png')
                [void][CompatTriage.WinProbe]::MoveWindow($hHwnd, $origRect[0], $origRect[1], $origRect[2], $origRect[3], $true)
                Start-Sleep -Milliseconds 1800
                Save-AspectSample 'regrown' (Join-Path $evDir '03-regrown.png')
            }
        }
        if ($observed -and $rec.host) { break }
        if ($observed -and -not $hostSeen -and $sw.Elapsed.TotalSeconds -gt ($hostAt + $ObserveSec + 2)) { break }
        Start-Sleep -Milliseconds 250
    }
    $rec.wait = [ordered]@{ elapsedSec = [math]::Round($sw.Elapsed.TotalSeconds, 2); hostAtSec = [math]::Round($hostAt, 2); embeddedAtSec = if ($embSeen) { [math]::Round($sw.Elapsed.TotalSeconds, 2) } else { -1 }; firstGameProcAtSec = [math]::Round($procAt, 2); observed = $observed }
    $rec.hostSeen = ($null -ne $hostSeen); $rec.embeddedSeen = ($null -ne $embSeen)
    $rec.status = if ($rec.hostSeen -and $rec.embeddedSeen) { 'ran' } else { 'not-embedded' }

    # 保存关闭前快照 + 日志
    Save-Json (Join-Path $evDir '04-before-close.processes.json') @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -eq $appPid -or ($_.ExecutablePath -and $_.ExecutablePath.StartsWith($gameRoot, [StringComparison]::OrdinalIgnoreCase)) } | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine)
    $logs = @(Get-ChildItem -LiteralPath (Join-Path $dataDir 'logs') -Filter *.log -ErrorAction SilentlyContinue)
    $logText = ''
    if ($logs.Count -gt 0) {
        $logText = ($logs | ForEach-Object { Get-Content -LiteralPath $_.FullName -Encoding UTF8 -Raw }) -join "`n"
        Write-Utf8 (Join-Path $evDir 'gtbox-full.log') $logText
        $keyLines = @($logText -split "`r?`n" | Where-Object { $_ -match '启动器追踪|接管为会话|重试启动|启动器 PID|等不到|启动失败|游戏启动后|\[接管检查\]|嵌入宽高比|父窗口|游戏进程已退出|已结束游戏|清理本次|未响应关闭' })
        $rec.gtboxLogKeyLines = $keyLines
        Note ("GTBox 日志关键行：`n" + ($keyLines -join "`n"))
    }

    # ===== 关闭测试 =====
    $hostBefore = @([CompatTriage.WinProbe]::WindowsOf($appPid) | Where-Object { $_.visible -and $_.title -like 'GTBox · *' } | Select-Object -First 1)
    $ourBefore = @(Get-LiveGamePids $trackedGamePids)
    $close['gamePidsBeforeClose'] = $ourBefore
    $close['hostBeforeHwnd'] = if ($hostBefore.Count -gt 0) { $hostBefore[0].hwnd } else { '' }
    $mainHwndLong = [long]$main.hwndValue
    $appProcRef = $app
    $swc = [Diagnostics.Stopwatch]::StartNew()
    function Get-CloseState {
        $aliveNow = @(Get-LiveGamePids $trackedGamePids)
        $hostAlive = $false
        foreach ($hb in $hostBefore) { if ([CompatTriage.WinProbe]::IsWindow([IntPtr]$hb.hwndValue)) { $hostAlive = $true } }
        $fg = [CompatTriage.WinProbe]::GetForegroundWindow()
        $mi = [CompatTriage.WinProbe]::Info([IntPtr]$mainHwndLong, $true)
        return @{ alive = $aliveNow; hostAlive = $hostAlive; main = $mi; fg = $fg; mainFg = ($mi.visible -and -not $mi.iconic -and $fg.ToInt64() -eq $mainHwndLong) }
    }
    $seenExitDialogs = @{}
    function Invoke-ExitDialogs {
        # Record (and confirm) game exit-confirmation dialogs (#32770) that appear after WM_CLOSE.
        $gids = @(Get-LiveGamePids $trackedGamePids)
        foreach ($gid in $gids) {
            $gwins = @([CompatTriage.WinProbe]::WindowsOf($gid))
            # Any visible top-level game window other than the main frame/application shell is an exit dialog
            # (Kirikiri asks for confirmation; its dialog class is engine-specific, not necessarily #32770).
            foreach ($dw in @($gwins | Where-Object { $_.visible -and $_.cls -notin @('TTVPWindowForm', 'TApplication') -and $_.rect[2] -ge 80 -and $_.rect[3] -ge 40 })) {
                if ($seenExitDialogs.ContainsKey($dw.hwnd)) { continue }
                $seenExitDialogs[$dw.hwnd] = $true
                $kids = @([CompatAspect.WinAspect]::Descendants([long]$dw.hwndValue))
                $texts = @($kids | Where-Object { $_.cls -match 'Static|Label' -and $_.title } | ForEach-Object { $_.title })
                $btns = @($kids | Where-Object { $_.cls -match 'Button' } | ForEach-Object { [ordered]@{ hwnd = $_.hwnd; hwndValue = $_.hwndValue; cls = $_.cls; text = $_.title; rect = $_.rect } })
                $entry = [ordered]@{ at = (Now-Iso); hwnd = $dw.hwnd; title = $dw.title; rect = $dw.rect; texts = $texts; buttons = $btns; screenshot = ''; ocrText = '' }
                $durl = Join-Path $evDir '04-exit-dialog.png'
                if ([CompatTriage.WinProbe]::Capture([IntPtr]$dw.hwndValue, $durl, $true)) {
                    $oc = Invoke-Ocr $durl 'zh-Hans-CN'
                    Write-Utf8 ($durl -replace '\.png$', '.ocr.txt') $oc.raw
                    $entry.screenshot = $durl; $entry.ocrText = $oc.text
                }
                Note ("退出确认框：hwnd={0} title='{1}' rect={2} texts=[{3}] buttons=[{4}] OCR={5}" -f $dw.hwnd, $dw.title, ($dw.rect -join ','), ($texts -join ' / '), (($btns | ForEach-Object { $_.text }) -join ' | '), $entry.ocrText)
                $yes = $btns | Where-Object { $_.text -match '^(是|確定|确定|Yes|OK|はい)' -or $_.text -match '是\(&Y\)|Yes\(&Y\)' } | Select-Object -First 1
                if (-not $yes -and $btns.Count -eq 1) { $yes = $btns[0] }
                if ($yes) {
                    $sentBtn = [CompatTriage.WinProbe]::PostMessage([IntPtr]$yes.hwndValue, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero)
                    $entry.clicked = $yes.text; $entry.clickSent = $sentBtn
                    Note ("自动点击退出确认框按钮 '{0}'（BM_CLICK sent={1}）" -f $yes.text, $sentBtn)
                }
                $rec.exitDialogs += $entry
            }
        }
    }
    function Wait-Close([int]$TimeoutMs, [string]$Phase) {
        $swPhase = [Diagnostics.Stopwatch]::StartNew()
        $gameGoneMs = -1; $hostGoneMs = -1; $fgMs = -1
        while ($swPhase.ElapsedMilliseconds -lt $TimeoutMs) {
            if ($ourBefore.Count -gt 0) { try { Invoke-ExitDialogs } catch { } }
            $st = Get-CloseState
            if ($gameGoneMs -lt 0 -and $ourBefore.Count -gt 0 -and $st.alive.Count -eq 0) { $gameGoneMs = [int]$swPhase.ElapsedMilliseconds }
            if ($hostGoneMs -lt 0 -and $hostBefore.Count -gt 0 -and -not $st.hostAlive) { $hostGoneMs = [int]$swPhase.ElapsedMilliseconds }
            if ($fgMs -lt 0 -and $st.mainFg) { $fgMs = [int]$swPhase.ElapsedMilliseconds }
            $st2 = Get-CloseState
            if ($gameGoneMs -lt 0 -and $ourBefore.Count -gt 0 -and $st2.alive.Count -eq 0) { $gameGoneMs = [int]$swPhase.ElapsedMilliseconds }
            if ($hostGoneMs -lt 0 -and $hostBefore.Count -gt 0 -and -not $st2.hostAlive) { $hostGoneMs = [int]$swPhase.ElapsedMilliseconds }
            if ($fgMs -lt 0 -and $st2.mainFg) { $fgMs = [int]$swPhase.ElapsedMilliseconds }
            if ($st2.alive.Count -eq 0 -and -not $st2.hostAlive -and $st2.mainFg) { break }
            if ($gameGoneMs -ge 0 -and $hostGoneMs -ge 0 -and $fgMs -ge 0) { break }
            Start-Sleep -Milliseconds 100
        }
        return @{ elapsedMs = [int]$swPhase.ElapsedMilliseconds; gameGoneMs = $gameGoneMs; hostGoneMs = $hostGoneMs; mainForegroundMs = $fgMs }
    }
    if (-not $KeepOpen) {
        $action = ''
        if ($CloseMode -eq 'game' -and $ourBefore.Count -gt 0) {
            $gameTargets = @()
            if ($hostBefore.Count -gt 0) {
                # Real game frame is TTVPWindowForm (its child TScrollBox is the scroll surface, not the window to close).
                $gameTargets += @([CompatAspect.WinAspect]::Descendants([long]$hostBefore[0].hwndValue) | Where-Object { $_.visible -and ($ourBefore -contains [int]$_.pid) -and $_.cls -eq 'TTVPWindowForm' -and $_.rect[2] -gt 100 -and $_.rect[3] -gt 80 })
            }
            if ($gameTargets.Count -eq 0) {
                foreach ($gid in $ourBefore) { $gameTargets += @([CompatTriage.WinProbe]::WindowsOf($gid) | Where-Object { $_.visible -and $_.rect[2] -gt 100 -and $_.rect[3] -gt 80 -and $_.cls -ne 'TApplication' }) }
            }
            $gt = $gameTargets | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1
            if ($gt) { $action = 'game-window WM_CLOSE'; $sent = [CompatTriage.WinProbe]::CloseWindow($gt.hwndValue); Note ("关闭测试：向嵌入的游戏窗口 {0}（pid={1} title='{2}'）发 WM_CLOSE sent={3}" -f $gt.hwnd, $gt.pid, $gt.title, $sent) }
        }
        if ($CloseMode -eq 'host' -or -not $action) {
            $hb = @([CompatTriage.WinProbe]::WindowsOf($appPid) | Where-Object { $_.visible -and $_.title -like 'GTBox · *' } | Select-Object -First 1)
            if ($hb.Count -gt 0) {
                $sent = Invoke-UiaButton $hb[0].hwndValue '关闭' 2
                if ($sent) { $action = "host-UIA-关闭 $($hb[0].hwnd)" } else { $sent = [CompatTriage.WinProbe]::CloseWindow($hb[0].hwndValue); $action = "host-WM_CLOSE $($hb[0].hwnd) sent=$sent" }
                Note "关闭测试：$action"
            } else { Note '关闭测试：宿主窗口已不存在' }
        }
        $close['action'] = $action
        $w1 = Wait-Close 12000 'first'
        $close['firstRound'] = $w1
        $stNow = Get-CloseState
        Note ("第一轮关闭观察：gameGoneMs={0} hostGoneMs={1} mainForegroundMs={2} aliveGamePids={3} hostAlive={4} mainFg={5}" -f $w1.gameGoneMs, $w1.hostGoneMs, $w1.mainForegroundMs, ($stNow.alive -join ','), $stNow.hostAlive, $stNow.mainFg)
        if ($stNow.alive.Count -gt 0 -or $stNow.hostAlive) {
            # 游戏不响应关闭或还在退出确认框：按 triage 第二轮关闭宿主，验证宿主 Stop(true) 的强制清理与回主窗。
            $hb = @([CompatTriage.WinProbe]::WindowsOf($appPid) | Where-Object { $_.visible -and $_.title -like 'GTBox · *' } | Select-Object -First 1)
            if ($hb.Count -gt 0) {
                $r = Invoke-UiaButton $hb[0].hwndValue '关闭' 2
                if (-not $r) { $r = [CompatTriage.WinProbe]::CloseWindow($hb[0].hwndValue) }
                Note "第二轮（宿主关闭）：发送=$r hwnd=$($hb[0].hwnd)"
                $w2 = Wait-Close 12000 'second'
                $close['secondRoundHostClose'] = $w2
                $stNow = Get-CloseState
                Note ("第二轮关闭观察：gameGoneMs={0} hostGoneMs={1} mainForegroundMs={2} aliveGamePids={3} hostAlive={4} mainFg={5}" -f $w2.gameGoneMs, $w2.hostGoneMs, $w2.mainForegroundMs, ($stNow.alive -join ','), $stNow.hostAlive, $stNow.mainFg)
            } else { Note '第二轮：宿主窗口已不存在，无法通过宿主关闭清理' }
        }
        $stFinal = Get-CloseState
        $aliveAfter = @($stFinal.alive)
        $close['aliveGamePidsAfter'] = $aliveAfter
        $close['hostStillAlive'] = [bool]$stFinal.hostAlive
        $close['mainAfter'] = [ordered]@{ visible = $stFinal.main.visible; iconic = $stFinal.main.iconic; enabled = $stFinal.main.enabled; isForeground = $stFinal.mainFg }
        $fgInfo = [CompatTriage.WinProbe]::Info($stFinal.fg, $true)
        $close['foregroundAfter'] = [ordered]@{ hwnd = $fgInfo.hwnd; pid = $fgInfo.pid; process = $fgInfo.process; title = $fgInfo.title }
        $close['returnedToMain'] = [bool]$stFinal.mainFg
        Note ("关闭后最终：aliveGamePids={0} hostStillAlive={1} mainAfter.visible={2} isForeground={3} fg='{4}' pid={5}" -f ($aliveAfter -join ','), $stFinal.hostAlive, $stFinal.main.visible, $stFinal.mainFg, $fgInfo.title, $fgInfo.pid)
        if ($stFinal.main.visible) {
            try { [void][CompatTriage.WinProbe]::Capture([IntPtr]$mainHwndLong, (Join-Path $evDir '05-after-close.png'), $true) } catch { }
            $afterBtns = @(Get-UiaElements $mainHwndLong | Where-Object { $_.type -eq 'Button' -and $_.name } | ForEach-Object { $_.name })
            $close['mainButtonsAfterCount'] = $afterBtns.Count
            Note "关闭后主窗按钮数=$($afterBtns.Count)"
        }
        $rec.close = $close
        $criteria = ($rec.hostSeen -and $rec.embeddedSeen -and (-not $close['hostStillAlive']) -and $aliveAfter.Count -eq 0 -and $close['returnedToMain'])
        $rec.verdict = if ($criteria) { 'PASS' } else { 'CHECK' }
    } else { $rec.verdict = if ($rec.embeddedSeen) { 'OBSERVED' } else { 'CHECK' }; Note 'KeepOpen：跳过关闭验证' }
}
catch {
    $rec.error = $_.Exception.ToString()
    if ($rec.status -eq 'pending') { $rec.status = 'script-error' }
    Note ("脚本异常：" + $_.Exception.Message + " @ " + $_.InvocationInfo.PositionMessage)
}
finally {
    if (-not $KeepOpen) {
        $left = @(Get-LiveGamePids $trackedGamePids)
        $rec.leftPidsByFinally = $left
        foreach ($id in $left) { try { Stop-Process -Id $id -Force -ErrorAction Stop; Note "finally 清理隔离副本残留 PID=$id" } catch { } }
        if ($appPid -and $app -and -not $app.HasExited) {
            try { [void][CompatTriage.WinProbe]::PostMessage([IntPtr]$mainHwndLong, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) } catch { }
            if (-not $app.WaitForExit(2000)) { try { Stop-Process -Id $appPid -Force -ErrorAction Stop; Note "finally 结束测试 GTBox PID=$appPid" } catch { } }
        }
    }
    $logs2 = @(Get-ChildItem -LiteralPath (Join-Path $dataDir 'logs') -Filter *.log -ErrorAction SilentlyContinue)
    if ($logs2.Count -gt 0) {
        $logText2 = ($logs2 | ForEach-Object { Get-Content -LiteralPath $_.FullName -Encoding UTF8 -Raw }) -join "`n"
        Write-Utf8 (Join-Path $evDir 'gtbox-full.log') $logText2
        $rec.gtboxLogKeyLines = @($logText2 -split "`r?`n" | Where-Object { $_ -match '启动器追踪|接管为会话|重试启动|启动器 PID|等不到|启动失败|游戏启动后|\[接管检查\]|嵌入宽高比|父窗口|游戏进程已退出|已结束游戏|清理本次|未响应关闭' })
    }
    $rec.aliveGamePidsAtFinish = @(Get-LiveGamePids $trackedGamePids)
    $rec.finishedAt = Now-Iso
    try { Save-Json (Join-Path $evDir 'result.json') $rec } catch { }
    try { Write-Utf8 (Join-Path $evDir 'timeline.txt') (($timeline -join "`n") + "`n") } catch { }
}
if ($rec.status -eq 'script-error') { exit 2 }
if ($rec.verdict -eq 'PASS') { exit 0 }
if ($rec.verdict -eq 'OBSERVED') { exit 0 }
exit 1
