#requires -Version 5.1
# task-91：MZ NW 垫片与等比适配回归（从 task-86 triage 脚本复制，runnerRoot 改为独立 mznw-finish，结果落盘后归档到 tools\compat-mz-nw\evidence）。
# 仅只读隔离游戏副本与指定 Debug exe；所有运行数据、APPDATA、TEMP、证据均写在 runnerRoot；-AppExe 可指向隔离构建。
param(
    [Parameter(Mandatory = $true)][string]$Key,
    [string]$ShotTimesCsv = '30,45,60',
    [string]$GameRootOverride = '',
    [double]$ObserveAfterHostSec = -1,
    [double]$WaitSec = 55,
    [string]$Tag = 'h18722',
    [string]$ExeRel = '',
    [switch]$MaximizeCenter,
    [switch]$AllowOtherGtbox,
    [string]$AppExe = ''
)
$ErrorActionPreference = 'Stop'
$ShotTimes = @($ShotTimesCsv -split ',' | ForEach-Object { [double]$_.Trim() } | Where-Object { $_ -gt 0 } | Sort-Object -Unique)
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$runnerRoot = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\mzrecheck'
$sharedGamesRoot = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\games'
[void](New-Item -ItemType Directory -Force -Path $runnerRoot)
$winProbePath = Join-Path $repoRoot 'tools\compat-triage\WinProbe.cs'
if (-not ('CompatTriage.WinProbe' -as [type])) { Add-Type -Path $winProbePath -ReferencedAssemblies @('System.Drawing.dll') }
if (-not ('CompatAspect.WinAspect' -as [type])) { Add-Type -Path (Join-Path $repoRoot 'tools\compat-aspect\WinAspect.cs') }
[void][CompatTriage.WinProbe]::SetProcessDPIAware()
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }
$utf8 = New-Object System.Text.UTF8Encoding($false)
$hExe = [IO.Path]::GetFullPath('H:\Game\Other\GTBox\GTBox.exe')
if ($AppExe) { $hExe = [IO.Path]::GetFullPath($AppExe) }
$ocrExe = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\other\tools\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'
$samples = @{
    'mz-mogitate'  = @{ relExe = 'Game.exe'; engine = 'mz'; engineName = 'RPG Maker MZ'; title = 'Mogitate Bearing Fruit v1.01'; observe = 45.0 }
    'abyssal'      = @{ relExe = 'nw.exe'; engine = 'mz'; engineName = 'RPG Maker MZ'; title = '[RPG.官中] Abyssal_Erosion_v0.2.4'; observe = 38.0 }
    'princess'     = @{ relExe = 'Game.exe'; engine = 'mz'; engineName = 'RPG Maker MZ'; title = '[RPG.AI汉化] 连公主大人也能做到'; observe = 42.0 }
    'goddess'      = @{ relExe = 'Game.exe'; engine = 'mz'; engineName = 'RPG Maker MZ'; title = 'This goddess corrupted our horny world 0.3'; observe = 38.0 }
    'milkmaid'     = @{ relExe = 'Game.exe'; engine = 'mz'; engineName = 'RPG Maker MZ'; title = 'The MilkmaidV0.9.1.6'; observe = 38.0 }
    'whispers'     = @{ relExe = 'Game.exe'; engine = 'mz'; engineName = 'RPG Maker MZ'; title = 'Whispers of the Dark Elf Ch.1'; observe = 38.0 }
    'garden'       = @{ relExe = 'Game.exe'; engine = 'mz'; engineName = 'RPG Maker MZ'; title = 'The Garden of Glass'; observe = 48.0 }
    'ntrhunter'    = @{ relExe = 'Game.exe'; engine = 'mz'; engineName = 'RPG Maker MZ'; title = 'NTR Hunter-1.4.0'; observe = 38.0 }
    'lioras'       = @{ relExe = 'Game.exe'; engine = 'mz'; engineName = 'RPG Maker MZ'; title = 'lioras-price-of-dignity-windows'; observe = 38.0 }
    'anamnesis'    = @{ relExe = 'Game.exe'; engine = 'mz'; engineName = 'RPG Maker MZ'; title = 'Anamnesis'; observe = 38.0 }
    'pokebreeder'  = @{ relExe = 'PokeBreeder.exe'; engine = 'mz'; engineName = 'RPG Maker MZ'; title = 'PokeBreeder'; observe = 38.0 }
    'rj01534777'   = @{ relExe = 'Game.exe'; engine = 'mz'; engineName = 'RPG Maker MZ'; title = 'Game'; observe = 38.0 }
    'elf'          = @{ relExe = 'Game.exe'; engine = 'mv'; engineName = 'RPG Maker MV'; title = '[RPG] Elf of Hypnolust ver2.0'; observe = 32.0 }
    'rabbits'      = @{ relExe = 'Game.exe'; engine = 'mv'; engineName = 'RPG Maker MV'; title = '[RPG] Naughty Tales of Rabbits - A cuckold RPG'; observe = 32.0 }
    'familylegacy' = @{ relExe = 'Game.exe'; engine = 'mv'; engineName = 'RPG Maker MV'; title = 'Family Legacy'; observe = 32.0 }
    'bastion'      = @{ relExe = 'Bastion.exe'; engine = 'unity'; engineName = 'Unity'; title = 'Bastion v6d - Win'; observe = 32.0 }
    'gals'         = @{ relExe = 'GALs Naughty Room.exe'; engine = 'unity'; engineName = 'Unity'; title = 'GALs_Naughty_Room_v1.1.0'; observe = 38.0 }
}
if (-not $samples.ContainsKey($Key)) { throw "未知 Key：$Key" }
$s = $samples[$Key]
if ($ExeRel) { $s.relExe = $ExeRel }
if ($ObserveAfterHostSec -lt 0) { $ObserveAfterHostSec = [double]$s.observe }
if (-not (Test-Path -LiteralPath $hExe)) { throw "H 安装版不存在：$hExe" }
if (-not (Test-Path -LiteralPath $ocrExe)) { throw "OcrRead.exe 不存在：$ocrExe" }
$gameRoot = if ($GameRootOverride) { [IO.Path]::GetFullPath($GameRootOverride) } else { Join-Path $sharedGamesRoot $Key }
$gameExe = Join-Path $gameRoot $s.relExe
if (-not (Test-Path -LiteralPath $gameExe)) { throw "隔离副本不存在：$gameExe" }
$gameRootSlash = [IO.Path]::GetFullPath($gameRoot).TrimEnd('\') + '\'
$dataDir = Join-Path $runnerRoot "data\$Key-$Tag"
$homeDir = Join-Path $runnerRoot "home\$Key-$Tag"
$evDir = Join-Path $runnerRoot "evidence\$Key-$Tag"

function Assert-OurPath([string]$p) {
    $full = [IO.Path]::GetFullPath($p)
    if (-not $full.StartsWith($runnerRoot, [StringComparison]::OrdinalIgnoreCase)) { throw "拒绝越界路径：$full" }
    return $full
}
function Write-Utf8([string]$path, [string]$text) {
    [void](New-Item -ItemType Directory -Force -Path (Split-Path -Parent $path))
    [IO.File]::WriteAllText($path, $text, $utf8)
}
function Save-Json([string]$path, $obj, [int]$depth = 50) { Write-Utf8 $path ((ConvertTo-Json -InputObject $obj -Depth $depth) + "`n") }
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
function Get-WinText($w) {
    return ("hwnd={0} pid={1}({2}) vis={3} icon={4} zoomed={5} rect={6},{7},{8},{9} client={10}x{11} clientScreen={12},{13},{14},{15} class='{16}' title='{17}' parent={18}" -f `
        $w.hwnd, $w.pid, $w.process, $w.visible, $w.iconic, $w.zoomed, $w.rect[0], $w.rect[1], $w.rect[2], $w.rect[3], $w.client[2], $w.client[3], $w.clientScreen[0], $w.clientScreen[1], $w.clientScreen[2], $w.clientScreen[3], $w.cls, $w.title, $w.parent)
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
function Invoke-Ocr([string]$Png, [string]$Lang) {
    if (-not (Test-Path -LiteralPath $Png)) { return @{ rc = -1; text = ''; raw = 'png missing'; boxes = @() } }
    $out = & $ocrExe $Png $Lang 2>&1 | Out-String
    $rc = $LASTEXITCODE
    $text = ''
    $boxes = @()
    foreach ($line in ($out -split "`r?`n")) {
        if ($line.StartsWith('TEXT=')) { $text = $line.Substring(5) }
        elseif ($line.StartsWith("BOX`t")) {
            $p = $line -split "`t"
            if ($p.Count -ge 6) { $boxes += [ordered]@{ x = [int]$p[1]; y = [int]$p[2]; w = [int]$p[3]; h = [int]$p[4]; text = ($p[5..($p.Count - 1)] -join ' ') } }
        }
    }
    return @{ rc = $rc; text = $text; raw = $out; boxes = @($boxes) }
}
function Get-AllProcesses {
    return @(Get-CimInstance Win32_Process | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine, CreationDate)
}
function Get-OurGameProcesses([object[]]$All) {
    return @($All | Where-Object { $_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($gameRootSlash, [StringComparison]::OrdinalIgnoreCase) })
}
function Get-HostWindow {
    $ws = @([CompatTriage.WinProbe]::WindowsOf($script:appPid) | Where-Object { $_.visible -and $_.title -like 'GTBox · *' })
    return ($ws | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1)
}
function Convert-Aspect($w) {
    return [ordered]@{ hwnd = $w.hwnd; hwndValue = $w.hwndValue; pid = $w.pid; cls = $w.cls; title = $w.title; visible = $w.visible; topLevel = $w.topLevel; depth = $w.depth; parent = $w.parent; owner = $w.owner; style = $w.style; rect = @($w.rect); client = @($w.client); clientOrigin = @($w.clientOrigin) }
}
function Save-Stage([string]$stage, [string]$langTag = 'zh-Hans-CN') {
    $hw = Get-HostWindow
    if (-not $hw) { Note "[$stage] 宿主窗口不存在"; return $null }
    $hHwnd = [IntPtr]$hw.hwndValue
    $allProc = @(Get-AllProcesses)
    $live = @(Get-OurGameProcesses $allProc)
    $stageRec = [ordered]@{
        stage = $stage; at = (Now-Iso); elapsedSec = [math]::Round($script:sw.Elapsed.TotalSeconds, 2)
        host = $hw; hostDescendants = @([CompatAspect.WinAspect]::Descendants([long]$hw.hwndValue)); liveGamePids = @($live | ForEach-Object { [int]$_.ProcessId })
        gameWindows = @(); foreground = [CompatTriage.WinProbe]::Hex([CompatTriage.WinProbe]::GetForegroundWindow())
        screenshot = ''; pixels = $null; ocr = [ordered]@{}
    }
    foreach ($lp in $live) { $stageRec.gameWindows += [ordered]@{ pid = [int]$lp.ProcessId; tree = @([CompatAspect.WinAspect]::AllOfPid([int]$lp.ProcessId) | ForEach-Object { Convert-Aspect $_ }) } }
    Save-Json (Join-Path $evDir ("03-" + $stage + ".geometry.json")) $stageRec
    $png = Join-Path $evDir ("03-" + $stage + ".png")
    if ([CompatTriage.WinProbe]::Capture($hHwnd, $png, $true)) {
        $stageRec.screenshot = $png
        $stageRec.pixels = [CompatTriage.WinProbe]::Stats($png)
        foreach ($lang in @('zh-Hans-CN', 'en-US')) {
            $suffix = if ($lang -eq 'zh-Hans-CN') { 'zh' } else { 'en' }
            $oc = Invoke-Ocr $png $lang
            Write-Utf8 (Join-Path $evDir ("03-" + $stage + "." + $suffix + ".ocr.txt")) $oc.raw
            $stageRec.ocr[$suffix] = [ordered]@{ lang = $lang; rc = $oc.rc; text = $oc.text; boxes = @($oc.boxes) }
        }
        Note ("[$stage] t+{0:0.00}s host rect={1} client={2} px={3}x{4} meanLuma={5} stdLuma={6} darkRatio={7} nearWhite={8} colors={9}" -f $script:sw.Elapsed.TotalSeconds, ($hw.rect -join ','), ($hw.client -join 'x'), $stageRec.pixels.width, $stageRec.pixels.height, $stageRec.pixels.meanLuma, $stageRec.pixels.stdLuma, $stageRec.pixels.darkRatio, $stageRec.pixels.nearWhiteRatio, $stageRec.pixels.distinctColors)
        Note ("[$stage] OCR-zh(len={0})={1}" -f $stageRec.ocr.zh.text.Length, $stageRec.ocr.zh.text)
        Note ("[$stage] OCR-en(len={0})={1}" -f $stageRec.ocr.en.text.Length, $stageRec.ocr.en.text)
    } else { Note "[$stage] 宿主截图失败" }
    $rel = @($stageRec.hostDescendants | Where-Object { $_.cls -in @('TTVPWindowForm', 'TScrollBox', 'TApplication', 'Static', 'Chrome_RenderWidgetHostHWND', 'Chrome_WidgetWin_0') -and $_.visible })
    foreach ($d in $rel) {
        $line = "  [$stage] hostdesc " + $d.Line()
        Note $line
        $script:allShortLines += $line
    }
    return $stageRec
}
function Copy-GtLogs([string]$label) {
    $logs = @(Get-ChildItem -LiteralPath (Join-Path $dataDir 'logs') -Filter *.log -ErrorAction SilentlyContinue | Sort-Object LastWriteTime)
    if ($logs.Count -eq 0) { return }
    $dst = Join-Path $evDir 'data-logs'
    [void](New-Item -ItemType Directory -Force -Path $dst)
    foreach ($lf in $logs) { Copy-Item -LiteralPath $lf.FullName -Destination (Join-Path $dst $lf.Name) -Force }
    $allText = ($logs | ForEach-Object { Get-Content -LiteralPath $_.FullName -Encoding UTF8 -Raw }) -join "`n"
    Write-Utf8 (Join-Path $evDir ("gtbox-$label.log")) $allText
}

# ---- 严格隔离的数据/环境（全部从零构造，不含 H 真实数据）----
if (Test-Path -LiteralPath $evDir) { Remove-Item -LiteralPath (Assert-OurPath $evDir) -Recurse -Force }
if (Test-Path -LiteralPath $dataDir) { Remove-Item -LiteralPath (Assert-OurPath $dataDir) -Recurse -Force }
if (Test-Path -LiteralPath $homeDir) { Remove-Item -LiteralPath (Assert-OurPath $homeDir) -Recurse -Force }
foreach ($d in @('backups', 'covers', 'games', 'logs', 'projects', 'save-backups', 'save-edits', 'tmp')) { [void](New-Item -ItemType Directory -Force -Path (Join-Path $dataDir $d)) }
[void](New-Item -ItemType Directory -Force -Path $evDir)
$envMap = @{ APPDATA = (Join-Path $homeDir 'AppData\Roaming'); LOCALAPPDATA = (Join-Path $homeDir 'AppData\Local'); TEMP = (Join-Path $homeDir 'Temp'); TMP = (Join-Path $homeDir 'Temp'); USERPROFILE = $homeDir }
foreach ($k in @($envMap.APPDATA, $envMap.LOCALAPPDATA, $envMap.TEMP)) { [void](New-Item -ItemType Directory -Force -Path $k) }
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
    Notes = 'compat-verify-18722 isolated copy'; Favorite = $false; Hidden = $false; RunInJapanese = $false; TagIds = @()
}
Save-Json (Join-Path $dataDir 'library.json') @($entry) 12

$script:appPid = 0
$script:sw = [Diagnostics.Stopwatch]::new()
$script:allShortLines = @()
$rec = [ordered]@{
    verifier = 'mz-recheck-1.87.24'; key = $Key; title = $s.title; engine = $s.engine; at = (Now-Iso)
    requestedExe = $hExe; appExe = $hExe; gameExe = $gameExe; gameRoot = $gameRoot; dataDir = $dataDir; homeDir = $homeDir; observeAfterHostSec = $ObserveAfterHostSec
    hBefore = $null; runtimeProcess = $null; appPid = $null; preexistingGtbox = @(); main = $null; clickedInjectRun = $false
    stages = [ordered]@{}; hostWindowsSeen = @(); hiddenTopWindows = @(); processes = @(); gameProcessCounts = @(); embedded = $null; timeline = @(); close = [ordered]@{}; after = [ordered]@{}; finally = [ordered]@{}; error = ''; status = 'pending'
}
$app = $null; $main = $null
$procTrack = @{}
$seenHostSigs = @{}
$seenHidden = @{}
$script:aspectSigs = @{}
try {
    $allBefore = @(Get-AllProcesses)
    $existing = @($allBefore | Where-Object { $_.Name -ieq 'GTBox.exe' })
    $rec.preexistingGtbox = @($existing | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine)
    if ($existing.Count -gt 0 -and -not $AllowOtherGtbox) { throw "检测到已有 GTBox.exe 进程，为防串扰中止：$($existing.ProcessId -join ',')" }
    $hInfo = Get-Item -LiteralPath $hExe
    $hHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $hExe).Hash
    $rec.hBefore = [ordered]@{ path = $hExe; length = $hInfo.Length; lastWriteTime = $hInfo.LastWriteTime.ToString('o'); fileVersion = $hInfo.VersionInfo.FileVersion; productVersion = $hInfo.VersionInfo.ProductVersion; sha256 = $hHash }
    Note "验收 H 安装版：$hExe | ProductVersion=$($hInfo.VersionInfo.ProductVersion) | FileVersion=$($hInfo.VersionInfo.FileVersion) | SHA256=$hHash"
    Save-Json (Join-Path $evDir '00-executable.json') $rec.hBefore
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $hExe
    $psi.WorkingDirectory = Split-Path -Parent $hExe
    $psi.UseShellExecute = $false
    $psi.EnvironmentVariables['GTBOX_DATA_DIR'] = $dataDir
    $psi.EnvironmentVariables['GTBOX_HOSTTEST_SHOT'] = (Join-Path $evDir 'hosttrace')
    foreach ($k in $envMap.Keys) { $psi.EnvironmentVariables[$k] = [string]$envMap[$k] }
    $app = [System.Diagnostics.Process]::Start($psi)
    $script:appPid = $app.Id
    $rec.appPid = $script:appPid
    Start-Sleep -Milliseconds 250
    $rt = @((Get-AllProcesses) | Where-Object { [int]$_.ProcessId -eq $script:appPid } | Select-Object -First 1)
    if (-not $rt) { throw "启动后找不到 PID=$($script:appPid) 的进程" }
    $rtPath = [IO.Path]::GetFullPath([string]$rt.ExecutablePath)
    $rtHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $rtPath).Hash
    $rec.runtimeProcess = [ordered]@{ pid = [int]$rt.ProcessId; ppid = [int]$rt.ParentProcessId; path = $rt.ExecutablePath; cmd = $rt.CommandLine; sha256 = $rtHash; pathIsHInstall = ($rtPath -ieq $hExe); hashMatchesH = ($rtHash -eq $hHash) }
    Save-Json (Join-Path $evDir '00-runtime-process.json') $rec.runtimeProcess
    Note "实际启动进程 PID=$($script:appPid) path='$($rt.ExecutablePath)' sha256=$rtHash pathIsHInstall=$($rtPath -ieq $hExe) data=$dataDir APPDATA=$($envMap.APPDATA) TEMP=$($envMap.TEMP)"
    if ($rtPath -ine $hExe -or $rtHash -ne $hHash) { throw "实际运行 exe 不是 H 安装版！path=$rtPath" }
    $swApp = [Diagnostics.Stopwatch]::StartNew()
    while ($swApp.Elapsed.TotalSeconds -lt 40) {
        if ($app.HasExited) { break }
        $ws = @([CompatTriage.WinProbe]::WindowsOf($script:appPid) | Where-Object { $_.visible -and $_.rect[2] -gt 400 -and $_.rect[3] -gt 250 -and $_.title -notlike 'GTBox · *' -and $_.title -ne 'GTBox 覆盖层' })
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
    $script:sw.Restart()
    $hostSeen = $null; $hostAt = -1.0; $obsAt = -1.0; $observed = $false
    $maxPhase = 0; $phaseAt = 0.0; $maxHwnd = [IntPtr]::Zero; $origRect = $null
    $done = $false; $script:nextShotIdx = 0
    while ($script:sw.Elapsed.TotalSeconds -lt $WaitSec -and -not $done) {
        $swNow = $script:sw.Elapsed.TotalSeconds
        $allProc = @(Get-AllProcesses)
        # ---- 进程追踪（含瞬时 launcher 父进程）----
        $liveGame = @(Get-OurGameProcesses $allProc)
        foreach ($gp in $liveGame) {
            $id = [int]$gp.ProcessId
            if (-not $procTrack.ContainsKey($id)) {
                $procTrack[$id] = [ordered]@{ pid = $id; ppid = [int]$gp.ParentProcessId; name = $gp.Name; path = $gp.ExecutablePath; cmd = $gp.CommandLine; created = ([string]$gp.CreationDate); firstSeenSec = [math]::Round($swNow, 2); lastSeenSec = [math]::Round($swNow, 2) }
                Note ("t+{0:0.00}s 游戏/启动器进程出现：PID={1} parent={2} name='{3}' path='{4}' cmd='{5}'" -f $swNow, $id, $gp.ParentProcessId, $gp.Name, $gp.ExecutablePath, $gp.CommandLine)
            } else { $procTrack[$id].lastSeenSec = [math]::Round($swNow, 2) }
        }
        $liveIds = @($liveGame | ForEach-Object { [int]$_.ProcessId })
        $rec.gameProcessCounts += [ordered]@{ t = [math]::Round($swNow, 2); pids = $liveIds }
        # ---- GTBox 顶层窗口/覆盖层 ----
        $gtWins = @([CompatTriage.WinProbe]::WindowsOf($script:appPid))
        foreach ($w in $gtWins) {
            if ($w.title -eq 'GTBox 覆盖层') {
                $keyH = "overlay|$($w.hwnd)"
                if (-not $seenHidden.ContainsKey($keyH)) { $seenHidden[$keyH] = $true; $rec.hiddenTopWindows += [ordered]@{ t = [math]::Round($swNow, 2); kind = 'overlay'; window = $w }; Note ("t+{0:0.00}s 覆盖层：{1}" -f $swNow, (Get-WinText $w)) }
                continue
            }
            if ($w.title -notlike 'GTBox · *') { continue }
            $sig = "$($w.hwnd)|$($w.title)|$($w.cls)|$($w.rect -join ',')"
            if (-not $seenHostSigs.ContainsKey($sig)) {
                $seenHostSigs[$sig] = $true
                $rec.hostWindowsSeen += [ordered]@{ atSec = [math]::Round($swNow, 2); window = $w }
                Note ("t+{0:0.00}s GTBox 宿主顶层窗口：{1}" -f $swNow, (Get-WinText $w))
            }
            if ($w.visible -and $w.title -like 'GTBox · *' -and -not $hostSeen) { $hostSeen = $w; $hostAt = $swNow; $rec.host = $w; Note ("宿主窗口出现 t+{0:0.00}s hwnd={1}" -f $hostAt, $w.hwnd) }
        }
        # ---- 游戏自己窗口树变化（接管前）----
        foreach ($id in $liveIds) {
            $aw = @([CompatAspect.WinAspect]::AllOfPid($id))
            $sigA = (($aw | Where-Object { $_.cls -match 'TTVPWindowForm|TApplication|TScrollBox|TTVPMainForm' -or $_.visible } | ForEach-Object { "$($_.hwnd)|$($_.cls)|$($_.title)|$($_.visible)|$($_.topLevel)|$($_.parent)|$($_.rect -join ',')|$($_.client -join 'x')" }) -join ';')
            if (-not $script:aspectSigs.ContainsKey($id)) { $script:aspectSigs[$id] = '' }
            if ($script:aspectSigs[$id] -ne $sigA) {
                $script:aspectSigs[$id] = $sigA
                $lines = @($aw | Where-Object { $_.cls -in @('TTVPWindowForm', 'TScrollBox', 'TApplication', 'TTVPMainForm') -or ($_.visible -and $_.rect[2] -gt 120) } | ForEach-Object { $_.Line() })
                $rec.stages["tree-$([guid]::NewGuid().ToString('N').Substring(0,6))"] = [ordered]@{ atSec = [math]::Round($swNow, 2); pid = $id; lines = $lines }
                Note ("t+{0:0.00}s 游戏 PID={1} 窗口树变化：" -f $swNow, $id)
                foreach ($ln in $lines) { Note ("    " + $ln) }
            }
        }
        # ---- 宿主嵌入检测（host 的子孙窗口，含跨进程 reparent）----
        if ($hostSeen -and -not $rec.embedded) {
            $kids = @([CompatAspect.WinAspect]::Descendants([long]$hostSeen.hwndValue) | Where-Object { $_.visible -and $_.rect[2] -gt 150 -and $_.rect[3] -gt 100 -and $_.pid -ne $script:appPid -and $_.cls -notin @('Static', 'Chrome_WidgetWin_0', 'Chrome_RenderWidgetHostHWND', 'Intermediate D3D Window') })
            $real = @($kids | Where-Object { $_.cls -in @('TTVPWindowForm', 'TScrollBox') })
            $gameEmbed = $null
            if ($real.Count -gt 0) { $gameEmbed = $real | Where-Object cls -eq 'TTVPWindowForm' | Select-Object -First 1; if (-not $gameEmbed) { $gameEmbed = $real[0] } }
            if (-not $gameEmbed) { $otherKids = @($kids | Where-Object { $_.pid -in $liveIds }); if ($otherKids.Count -gt 0) { $gameEmbed = $otherKids[0] } }
            if ($gameEmbed) {
                $rec.embedded = [ordered]@{ atSec = [math]::Round($swNow, 2); window = $gameEmbed }
                Note ("t+{0:0.00}s 宿主内出现游戏子窗口：{1}" -f $swNow, $gameEmbed.Line())
            }
        }
        # ---- 定时观察阶段 ----
        if ($hostSeen -and -not $observed -and $script:nextShotIdx -lt $ShotTimes.Count -and $swNow -ge ($hostAt + $ShotTimes[$script:nextShotIdx])) {
            $shotT = $ShotTimes[$script:nextShotIdx]; $script:nextShotIdx++
            $src = @(Get-AllProcesses)
            $liveForStage = @(Get-OurGameProcesses $src)
            $script:recStagesTemp = $null
            $stageName = ('t' + ([int]$shotT).ToString('00'))
            $st = Save-Stage $stageName 'zh-Hans-CN'
            $rec.stages[$stageName] = [ordered]@{ atSec = [math]::Round($swNow, 2); plannedSec = $shotT; record = $st }
            if ($script:nextShotIdx -ge $ShotTimes.Count) {
                $observed = $true; $obsAt = $swNow
                $rec.observedAtSec = [math]::Round($swNow, 2)
            }
            if ($MaximizeCenter) {
                $hwNow = Get-HostWindow
                if ($hwNow) {
                    $maxHwnd = [IntPtr]$hwNow.hwndValue; $origRect = @($hwNow.rect)
                    [void][CompatTriage.WinProbe]::ShowWindow($maxHwnd, 3)
                    $maxPhase = 1; $phaseAt = $script:sw.Elapsed.TotalSeconds + 2.0
                    Note ("已对宿主 ShowWindow(SW_MAXIMIZE) hwnd={0} 原rect={1}" -f $hwNow.hwnd, ($origRect -join ','))
                }
            }
        }
        if ($maxPhase -eq 1 -and $script:sw.Elapsed.TotalSeconds -ge $phaseAt) {
            $stMax = Save-Stage 'maximized' 'zh-Hans-CN'
            $rec.stages.maximized = [ordered]@{ atSec = [math]::Round($script:sw.Elapsed.TotalSeconds, 2); record = $stMax }
            [void][CompatTriage.WinProbe]::ShowWindow($maxHwnd, 9)
            $maxPhase = 2; $phaseAt = $script:sw.Elapsed.TotalSeconds + 1.8
            Note ("已对宿主 ShowWindow(SW_RESTORE) hwnd={0}" -f $maxHwnd)
        }
        if ($maxPhase -eq 2 -and $script:sw.Elapsed.TotalSeconds -ge $phaseAt) {
            $stRes = Save-Stage 'restored' 'zh-Hans-CN'
            $rec.stages.restored = [ordered]@{ atSec = [math]::Round($script:sw.Elapsed.TotalSeconds, 2); record = $stRes }
            $maxPhase = 3; $done = $true
        }
        Start-Sleep -Milliseconds 120
    }
    $rec.timeline = @($timeline)
    $rec.processes = @($procTrack.Values | Sort-Object firstSeenSec)
    $rec.wait = [ordered]@{ elapsedSec = [math]::Round($script:sw.Elapsed.TotalSeconds, 2); hostAtSec = [math]::Round($hostAt, 2); observedAtSec = if ($observed) { [math]::Round($obsAt, 2) } else { -1 }; observed = $observed }
    $rec.status = if ($observed -and $hostSeen) { 'observed' } else { 'not-observed' }
    Save-Json (Join-Path $evDir '03-processes.json') $rec.processes
    $logsNow = @(Get-ChildItem -LiteralPath (Join-Path $dataDir 'logs') -Filter *.log -ErrorAction SilentlyContinue)
    if ($logsNow.Count -gt 0) {
        $fullNow = ($logsNow | ForEach-Object { Get-Content -LiteralPath $_.FullName -Encoding UTF8 -Raw }) -join "`n"
        $keyLines = @($fullNow -split "`r?`n" | Where-Object { $_ -match '启动器追踪|接管为会话|重试启动|启动器 PID|已接管|锁定|等不到|启动失败|游戏启动后|\[接管检查\]|嵌入|宽高比|父窗口|游戏进程已退出|已结束游戏|清理本次|未响应关闭|原生窗口|静态服务|覆盖层' })
        $rec.logKeyLines = $keyLines
        Note ("GTBox 日志关键行（关闭前）：`n" + ($keyLines -join "`n"))
    }
    Copy-GtLogs 'before-close'

    # ---- 关闭前快照 ----
    $allBeforeClose = @(Get-AllProcesses)
    $beforeProcs = @($allBeforeClose | Where-Object { [int]$_.ProcessId -eq $script:appPid -or ($_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($gameRootSlash, [StringComparison]::OrdinalIgnoreCase)) } | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine, CreationDate)
    Save-Json (Join-Path $evDir '04-before-close.processes.json') $beforeProcs
    $beforeWins = [ordered]@{ gtTop = @([CompatTriage.WinProbe]::WindowsOf($script:appPid) | Where-Object { $_.visible }); gamePids = @($beforeProcs | Where-Object { $_.ProcessId -ne $script:appPid } | ForEach-Object { [int]$_.ProcessId }) }
    Save-Json (Join-Path $evDir '04-before-close.windows.json') $beforeWins

    # ---- 关闭宿主（UIA「关闭」；不依赖 finally 清理）----
    $close = $rec.close
    $hBefore = Get-HostWindow
    $hostHwnds = @($rec.hostWindowsSeen | ForEach-Object { $_.window.hwndValue } | Select-Object -Unique)
    if ($hBefore) { $hostHwnds += $hBefore.hwndValue; $hostHwnds = @($hostHwnds | Select-Object -Unique) }
    $ourPidsBefore = @($beforeProcs | Where-Object { $_.ProcessId -ne $script:appPid } | ForEach-Object { [int]$_.ProcessId })
    $close['hostHwnd'] = if ($hBefore) { $hBefore.hwnd } else { '' }
    $close['hostHwnds'] = $hostHwnds
    $close['gamePidsBeforeClose'] = $ourPidsBefore
    $close['appStillAliveBeforeClose'] = -not $app.HasExited
    $action = ''; $sent = $false
    if ($hBefore) {
        $sent = Invoke-UiaButton $hBefore.hwndValue '关闭' 3
        if ($sent) { $action = "host-UIA-关闭 $($hBefore.hwnd)" }
        else { $sent = [CompatTriage.WinProbe]::CloseWindow($hBefore.hwndValue); $action = "host-WM_CLOSE $($hBefore.hwnd) sent=$sent" }
    } else { $action = '无宿主窗口可关'; Note '关闭测试：宿主窗口已不存在' }
    $close['action'] = $action; $close['sent'] = $sent; $close['actionAt'] = Now-Iso
    Note ("关闭测试：{0} sent={1}；隔离游戏进程={2}" -f $action, $sent, ($ourPidsBefore -join ','))
    $swc = [Diagnostics.Stopwatch]::StartNew()
    $gameGoneMs = -1; $hostGoneMs = -1; $fgMs = -1
    $mainHwndLong = [long]$main.hwndValue
    $closeSamples = @()
    while ($swc.Elapsed.TotalSeconds -lt 18) {
        $allNow = @(Get-AllProcesses)
        $gameNow = @(Get-OurGameProcesses $allNow)
        $hostAlive = $false
        foreach ($hh in $hostHwnds) { if ([CompatTriage.WinProbe]::IsWindow([IntPtr][long]$hh)) { $hostAlive = $true } }
        $fg = [CompatTriage.WinProbe]::GetForegroundWindow()
        $mi = [CompatTriage.WinProbe]::Info([IntPtr]$mainHwndLong, $true)
        $isMainFg = ($mi.visible -and -not $mi.iconic -and $fg.ToInt64() -eq $mainHwndLong)
        if ($gameGoneMs -lt 0 -and $gameNow.Count -eq 0) { $gameGoneMs = [int]$swc.ElapsedMilliseconds }
        if ($hostGoneMs -lt 0 -and -not $hostAlive) { $hostGoneMs = [int]$swc.ElapsedMilliseconds }
        if ($fgMs -lt 0 -and $isMainFg) { $fgMs = [int]$swc.ElapsedMilliseconds }
        if (($closeSamples.Count -eq 0) -or ($swc.ElapsedMilliseconds - $closeSamples[-1].ms -ge 150)) {
            $closeSamples += [ordered]@{ ms = [int]$swc.ElapsedMilliseconds; liveGamePids = @($gameNow | ForEach-Object { [int]$_.ProcessId }); hostAlive = $hostAlive; hostVisibleTitles = @([CompatTriage.WinProbe]::WindowsOf($script:appPid) | Where-Object { $_.visible -and $_.title -like 'GTBox · *' } | ForEach-Object title); mainIsForeground = $isMainFg; mainVisible = $mi.visible; mainIconic = $mi.iconic; fgHwnd = [CompatTriage.WinProbe]::Hex($fg) }
        }
        if ($gameGoneMs -ge 0 -and $hostGoneMs -ge 0 -and $fgMs -ge 0) { break }
        Start-Sleep -Milliseconds 80
    }
    Start-Sleep -Milliseconds 700
    $close['observeMs'] = [int]$swc.ElapsedMilliseconds; $close['gameGoneMs'] = $gameGoneMs; $close['hostGoneMs'] = $hostGoneMs; $close['mainForegroundMs'] = $fgMs
    $close['samples'] = $closeSamples
    $allAfter = @(Get-AllProcesses)
    $gameAfter = @(Get-OurGameProcesses $allAfter)
    $appNow = @($allAfter | Where-Object { [int]$_.ProcessId -eq $script:appPid } | Select-Object -First 1)
    $appAlive = $appNow.Count -gt 0
    $oldHostsAlive = @($hostHwnds | Where-Object { [CompatTriage.WinProbe]::IsWindow([IntPtr][long]$_) })
    $miFinal = [CompatTriage.WinProbe]::Info([IntPtr]$mainHwndLong, $true)
    $fgFinal = [CompatTriage.WinProbe]::GetForegroundWindow()
    $fgInfo = [CompatTriage.WinProbe]::Info($fgFinal, $true)
    $close['returnedToMain'] = ($miFinal.visible -and -not $miFinal.iconic -and $fgFinal.ToInt64() -eq $mainHwndLong)
    $close['mainAfter'] = [ordered]@{ visible = $miFinal.visible; iconic = $miFinal.iconic; enabled = $miFinal.enabled; isForeground = ($fgFinal.ToInt64() -eq $mainHwndLong); rect = $miFinal.rect }
    $close['foregroundAfter'] = [ordered]@{ hwnd = [CompatTriage.WinProbe]::Hex($fgFinal); pid = $fgInfo.pid; process = $fgInfo.process; title = $fgInfo.title }
    $rec.after = [ordered]@{ observedAt = Now-Iso; appAlive = $appAlive; appPid = if ($appNow.Count -gt 0) { [int]$appNow[0].ProcessId } else { 0 }; appPath = if ($appNow.Count -gt 0) { $appNow[0].ExecutablePath } else { '' }; oldHostWindowsAlive = $oldHostsAlive; hostVisibleTitles = @([CompatTriage.WinProbe]::WindowsOf($script:appPid) | Where-Object { $_.visible -and $_.title -like 'GTBox · *' } | ForEach-Object title); residualGameProcesses = @($gameAfter | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine) }
    if ($miFinal.visible) {
        [void][CompatTriage.WinProbe]::Capture([IntPtr]$mainHwndLong, (Join-Path $evDir '05-after-close.png'), $true)
        $afterBtns = @(Get-UIAElements $mainHwndLong | Where-Object { $_.type -eq 'Button' -and $_.name } | ForEach-Object { $_.name })
        $close['mainButtonsAfterCount'] = $afterBtns.Count
        Save-Json (Join-Path $evDir '05-after-close.buttons.json') $afterBtns
    }
    Note ("关闭后最终：appAlive={0} oldHostsAlive={1} hostVisibleTitles=[{2}] residualGamePids=[{3}] mainAfter.visible={4} mainAfter.iconic={5} mainFg={6} fg='{7}' pid={8}" -f $appAlive, ($oldHostsAlive -join ','), (($rec.after.hostVisibleTitles) -join '|'), (($gameAfter | ForEach-Object { $_.ProcessId }) -join ','), $miFinal.visible, $miFinal.iconic, $close['returnedToMain'], $fgInfo.title, $fgInfo.pid)
    Note ("关闭观察毫秒：gameGoneMs={0} hostGoneMs={1} mainForegroundMs={2}" -f $gameGoneMs, $hostGoneMs, $fgMs)
}
catch {
    $rec.error = $_.Exception.ToString()
    if ($rec.status -eq 'pending') { $rec.status = 'script-error' }
    Note ("脚本异常：" + $_.Exception.Message + " @ " + $_.InvocationInfo.PositionMessage)
}
finally {
    # 仅在证据落盘后清理本次隔离副本/本次 app PID；不触碰 H 数据或其它 GTBox。
    $cleanup = [ordered]@{ at = Now-Iso; killedGamePids = @(); killedAppPid = 0 }
    try {
        $allFin = @(Get-AllProcesses)
        foreach ($gp in @(Get-OurGameProcesses $allFin)) {
            try { Stop-Process -Id ([int]$gp.ProcessId) -Force -ErrorAction Stop; $cleanup.killedGamePids += [int]$gp.ProcessId; Note "finally 清理隔离副本残留 PID=$($gp.ProcessId)（仅测试副本）" } catch { }
        }
        if ($script:appPid) {
            $ap = @($allFin | Where-Object { [int]$_.ProcessId -eq $script:appPid } | Select-Object -First 1)
            if ($ap -and $ap.ExecutablePath -and ([IO.Path]::GetFullPath([string]$ap.ExecutablePath) -ieq $hExe)) {
                try { Stop-Process -Id $script:appPid -Force -ErrorAction Stop; $cleanup.killedAppPid = $script:appPid; Note "finally 清理本次验收 GTBox PID=$script:appPid" } catch { }
            }
        }
    } catch { $cleanup.error = $_.Exception.Message }
    $rec.finally = $cleanup
    Copy-GtLogs 'final'
    $allFinal = @(Get-AllProcesses)
    $rec.finalResidual = @($allFinal | Where-Object { [int]$_.ProcessId -eq $script:appPid -or ($_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($gameRootSlash, [StringComparison]::OrdinalIgnoreCase)) } | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath)
    $rec.timeline = @($timeline)
    $rec.processes = @($procTrack.Values | Sort-Object firstSeenSec)
    $rec.finishedAt = Now-Iso
    try { Save-Json (Join-Path $evDir '03-processes.json') $rec.processes } catch { }
    try { Save-Json (Join-Path $evDir 'result.json') $rec } catch { }
    try { Write-Utf8 (Join-Path $evDir 'timeline.txt') (($timeline -join "`n") + "`n") } catch { }
}
if ($rec.status -eq 'script-error') { exit 2 }
exit 0
