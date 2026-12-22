#requires -Version 5.1
# ntragent/MV 内置 WebView2 宿主隔离探针：只读原始游戏副本，独立 DATA/APPDATA/TEMP/WebView2 UDF。
# 支持 GTBOX_HOSTTEST_SHOT Trace、WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS（CDP）、截图/OCR、关闭后残留检查。
param(
    [string]$Tag = 'r1',
    [string]$Key = 'ntragent',
    [string]$Exe = '',
    [string]$GameRoot = '',
    [string]$GameExeName = '全員寝取2―NTRエージェント.exe',
    [string]$Engine = 'mv',
    [string]$EngineName = 'RPG Maker MV',
    [string]$Title = '全員寝取2-NTRエージェント Ver26.08.21',
    [double]$ObserveSec = 12,
    [int]$CdpPort = 0,
    [double]$WaitFreeSec = 60,
    [switch]$NoShutdown,
    [string[]]$EnvVars = @()
)
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if (-not $Exe) { $Exe = Join-Path $PSScriptRoot 'bin-debug\GTBox.exe' }
$Exe = [IO.Path]::GetFullPath($Exe)
if (-not $GameRoot) { $GameRoot = "E:\Downloads\DeepSeek\gtbox-compat-20261221\library5\games\$Key" }
$GameRoot = [IO.Path]::GetFullPath($GameRoot).TrimEnd('\')
$gameExe = Join-Path $GameRoot $GameExeName
$ocrExe = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\other\tools\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'
$winProbePath = Join-Path $repoRoot 'tools\compat-triage\WinProbe.cs'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing
if (-not ('CompatTriage.WinProbe' -as [type])) { Add-Type -Path $winProbePath -ReferencedAssemblies @('System.Drawing.dll') }
[void][CompatTriage.WinProbe]::SetProcessDPIAware()
$utf8 = New-Object System.Text.UTF8Encoding($false)
function Write-Utf8([string]$path, [string]$text) {
    $dir = Split-Path -Parent $path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void](New-Item -ItemType Directory -Force -Path $dir) }
    [IO.File]::WriteAllText($path, $text, $utf8)
}
function Save-Json([string]$path, $obj) { Write-Utf8 $path ((ConvertTo-Json -InputObject $obj -Depth 30) + "`n") }
$timeline = New-Object System.Collections.ArrayList
function Note([string]$m) { $line = "$(Get-Date -Format 'HH:mm:ss.fff') $m"; [void]$timeline.Add($line); Write-Host $line }
function Get-UiaButtons([long]$Hwnd) {
    $out = @()
    try {
        $root = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Hwnd)
        $all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
        foreach ($e in $all) {
            try { $ct = $e.Current.ControlType.ProgrammaticName -replace '^ControlType\.', ''; if ($ct -eq 'Button' -and $e.Current.Name) { $out += [string]$e.Current.Name } } catch { }
        }
    } catch { }
    return @($out)
}
function Invoke-UiaButton([long]$Hwnd, [string]$Name, [double]$Timeout = 10) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $Timeout) {
        try {
            $root = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Hwnd)
            $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $Name)
            $found = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
            if ($found -ne $null) {
                $p = $found.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern); $p.Invoke(); return $true
            }
        } catch { }
        Start-Sleep -Milliseconds 150
    }
    return $false
}
function Invoke-Ocr([string]$Png, [string]$Lang) {
    if (-not (Test-Path -LiteralPath $Png)) { return '' }
    $out = & $ocrExe $Png $Lang 2>&1 | Out-String
    $text = ''
    foreach ($line in ($out -split "`r?`n")) { if ($line.StartsWith('TEXT=')) { $text = $line.Substring(5) } }
    return $text
}
function Stop-Tree([int]$RootPid) {
    try {
        $all = @(Get-CimInstance Win32_Process -ErrorAction SilentlyContinue)
        $toKill = New-Object System.Collections.ArrayList
        $queue = New-Object System.Collections.Queue
        $queue.Enqueue($RootPid)
        while ($queue.Count -gt 0) {
            $cur = [int]$queue.Dequeue()
            [void]$toKill.Add($cur)
            foreach ($p in $all) { if ([int]$p.ParentProcessId -eq $cur -and $toKill -notcontains [int]$p.ProcessId) { $queue.Enqueue([int]$p.ProcessId) } }
        }
        foreach ($id in @($toKill | Sort-Object -Descending)) { try { Stop-Process -Id $id -Force -ErrorAction SilentlyContinue } catch { } }
    } catch { }
}

if (-not (Test-Path -LiteralPath $Exe)) { throw "exe 不存在：$Exe" }
if (-not (Test-Path -LiteralPath (Join-Path $GameRoot 'www\index.html')) -and -not (Test-Path -LiteralPath (Join-Path $GameRoot 'index.html'))) { throw "未找到游戏 web root：$GameRoot" }
$runRoot = Join-Path $PSScriptRoot "runs\$Tag"
$dataDir = Join-Path $runRoot 'data'
$homeDir = Join-Path $runRoot 'home'
$evDir = Join-Path $runRoot 'evidence'
if (Test-Path -LiteralPath $runRoot) { Remove-Item -LiteralPath $runRoot -Recurse -Force }
foreach ($d in @($evDir, (Join-Path $dataDir 'logs'), (Join-Path $homeDir 'AppData\Roaming'), (Join-Path $homeDir 'AppData\Local'), (Join-Path $homeDir 'Temp'))) { [void](New-Item -ItemType Directory -Force -Path $d) }
$settings = [ordered]@{
    Version = 1; SourceLang = 'ja'; TargetLang = 'zh-CN'; ProviderId = 'echo'
    Concurrency = 1; BatchOverride = 1; TimeoutSeconds = 10
    AutoCoverOnLaunch = $false; AutoBackupBeforePatch = $false
    UpdateAutoCheck = $false; UpdateFeedUrl = ''
    SettingsSchema = 1
    WindowWidth = 1320; WindowHeight = 840
    AllowIl2CppAutoInstall = $false; InstallRuntimePlugin = $false
    Providers = @([ordered]@{ Id = 'echo'; Enabled = $true; BaseUrl = ''; MaxCharsPerRequest = 5000; RequestsPerSecond = 100 })
}
Save-Json (Join-Path $dataDir 'settings.json') $settings
Write-Utf8 (Join-Path $dataDir 'glossary.json') '[]'
Write-Utf8 (Join-Path $dataDir 'tags.json') '[]'
$entry = [ordered]@{
    Id = '6aa1e9f08ad68fd0b2e1f904ef10482e'; ExePath = $gameExe; RootDir = $GameRoot
    EngineId = $Engine; EngineName = $EngineName; Title = $Title
    TitleTranslated = ''; CoverPath = ''; AddedAt = 1797800000000; LastLaunchAt = 0
    Notes = 'compat-ntragent isolated probe'; Favorite = $false; Hidden = $false; RunInJapanese = $false; TagIds = @()
}
Save-Json (Join-Path $dataDir 'library.json') @($entry)

# 等 GTBox 全退，避免与其它 agent 的宿主测试抢焦点/资源。
$swFree = [Diagnostics.Stopwatch]::StartNew()
while ($swFree.Elapsed.TotalSeconds -lt $WaitFreeSec -and @(Get-Process -Name GTBox -ErrorAction SilentlyContinue).Count -gt 0) { Start-Sleep -Milliseconds 1500 }
$preexisting = @(Get-Process -Name GTBox -ErrorAction SilentlyContinue | ForEach-Object Id)
if ($preexisting.Count -gt 0) { throw "已有 GTBox 进程，未启动：$($preexisting -join ',')" }

$tracePrefix = Join-Path $evDir 'hosttrace'
$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $Exe; $psi.WorkingDirectory = Split-Path -Parent $Exe; $psi.UseShellExecute = $false
$psi.EnvironmentVariables['GTBOX_DATA_DIR'] = $dataDir
$psi.EnvironmentVariables['APPDATA'] = (Join-Path $homeDir 'AppData\Roaming')
$psi.EnvironmentVariables['LOCALAPPDATA'] = (Join-Path $homeDir 'AppData\Local')
$psi.EnvironmentVariables['TEMP'] = (Join-Path $homeDir 'Temp')
$psi.EnvironmentVariables['TMP'] = (Join-Path $homeDir 'Temp')
$psi.EnvironmentVariables['USERPROFILE'] = $homeDir
$psi.EnvironmentVariables['GTBOX_HOSTTEST_SHOT'] = $tracePrefix
if ($CdpPort -gt 0) { $psi.EnvironmentVariables['WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS'] = "--remote-debugging-port=$CdpPort" }
foreach ($ev in $EnvVars) { $kv = $ev -split '=',2; if ($kv.Count -eq 2) { $psi.EnvironmentVariables[$kv[0]] = $kv[1] } }
$app = $null; $hostWin = $null
$swApp = [Diagnostics.Stopwatch]::StartNew()
try {
    $app = [System.Diagnostics.Process]::Start($psi)
    Note "启动 $Exe PID=$($app.Id) data=$dataDir"
    $main = $null
    while ($swApp.Elapsed.TotalSeconds -lt 40) {
        if ($app.HasExited) { break }
        $ws = @([CompatTriage.WinProbe]::WindowsOf($app.Id) | Where-Object { $_.visible -and $_.rect[2] -gt 400 -and $_.rect[3] -gt 250 -and $_.title -notlike 'GTBox · *' -and $_.title -ne 'GTBox 覆盖层' })
        if ($ws.Count -gt 0) { $main = $ws | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1; break }
        Start-Sleep -Milliseconds 200
    }
    if (-not $main) { throw "未等到主窗口（exited=$($app.HasExited)）" }
    Note "主窗 t+$([math]::Round($swApp.Elapsed.TotalSeconds,2))s hwnd=$($main.hwndValue) title='$($main.title)'"
    Start-Sleep -Milliseconds 1800
    $btns = @(Get-UiaButtons $main.hwndValue)
    Note ("按钮：" + ($btns -join ' | '))
    $clicked = Invoke-UiaButton $main.hwndValue '注入运行' 10
    Note "UIA 点击「注入运行」=$clicked"
    if (-not $clicked) { throw '未点中注入运行' }
    $swHost = [Diagnostics.Stopwatch]::StartNew()
    while ($swHost.Elapsed.TotalSeconds -lt 15) {
        $h = @([CompatTriage.WinProbe]::WindowsOf($app.Id) | Where-Object { $_.visible -and $_.title -like 'GTBox · *' } | Select-Object -First 1)
        if ($h.Count -gt 0) { $hostWin = $h[0]; break }
        Start-Sleep -Milliseconds 150
    }
    if (-not $hostWin) { throw '未出现独立宿主窗口' }
    Note "宿主窗出现 t+$([math]::Round($swHost.Elapsed.TotalSeconds,2))s hwnd=$($hostWin.hwndValue) title='$($hostWin.title)' rect=$($hostWin.rect -join ',')"
    if ($CdpPort -gt 0) { Write-Utf8 (Join-Path $evDir 'cdp-port.txt') ([string]$CdpPort) }
    $deadline = [DateTime]::UtcNow.AddSeconds($ObserveSec)
    $i = 0
    while ([DateTime]::UtcNow -lt $deadline) {
        Start-Sleep -Milliseconds 1500
        $i++
        $png = Join-Path $evDir ("shot-{0:00}.png" -f $i)
        [void][CompatTriage.WinProbe]::Capture([IntPtr]$hostWin.hwndValue, $png, $true)
        $ocr = Invoke-Ocr $png 'zh-Hans-CN'
        Note ("t+{0:0.0}s OCR: {1}" -f $swHost.Elapsed.TotalSeconds, ($ocr -replace "`r?`n", ' / '))
    }
    Save-Json (Join-Path $evDir 'windows.json') @([CompatTriage.WinProbe]::WindowsOf($app.Id))
}
catch { Note ("探针异常：" + $_.Exception.Message + " @ " + $_.InvocationInfo.PositionMessage) }
finally {
    if ($hostWin -and -not $NoShutdown -and $app -and -not $app.HasExited) {
        $swClose = [Diagnostics.Stopwatch]::StartNew()
        $usedUia = Invoke-UiaButton ([long]$hostWin.hwndValue) '关闭' 1.5
        if (-not $usedUia) { try { [void][EmbedProbe.NativeProbe]::PostMessage([IntPtr]$hostWin.hwndValue, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) } catch { } }
        $gone = $false
        while ($swClose.Elapsed.TotalSeconds -lt 8) {
            if (-not [CompatTriage.WinProbe]::IsWindow([IntPtr][long]$hostWin.hwndValue)) { $gone = $true; break }
            Start-Sleep -Milliseconds 100
        }
        Note "关闭宿主 method=$(if($usedUia){'UIA-关闭'}else{'WM_CLOSE'}) gone=$gone after=$([math]::Round($swClose.Elapsed.TotalMilliseconds))ms"
        $leftGame = @(Get-Process -Name '全員寝取2―NTRエージェント' -ErrorAction SilentlyContinue | ForEach-Object Id)
        Note ("关闭后本游戏残留进程：" + ($(if ($leftGame) { $leftGame -join ',' } else { '0' })))
    }
    if ($app) {
        $alive = -not $app.HasExited
        if ($alive -and -not $NoShutdown) { Stop-Tree $app.Id; Start-Sleep -Milliseconds 1000 }
        $still = @()
        try { $still = @([CompatTriage.WinProbe]::WindowsOf($app.Id) | Where-Object { $_.visible }) } catch { }
        Note ("清理后 appAlive=$([bool](-not $app.HasExited)) 残留可见窗=$($still.Count) GTBox余量=$(@(Get-Process -Name GTBox -ErrorAction SilentlyContinue).Count)")
    }
    $live = $tracePrefix + '.live'
    if (Test-Path -LiteralPath $live) { Copy-Item -LiteralPath $live -Destination (Join-Path $evDir 'hosttrace.live.txt') -Force }
    Write-Utf8 (Join-Path $evDir 'timeline.txt') (($timeline -join "`r`n") + "`r`n")
    Write-Utf8 (Join-Path $runRoot 'TIMELINE.txt') (($timeline -join "`r`n") + "`r`n")
}
