param(
    [Parameter(Mandatory = $true)][string]$Key,
    [Parameter(Mandatory = $true)][string]$ExeName,
    [int]$WaitSec = 40,
    [string]$Shots = '18,32,44',
    [string]$ClickAfterShots = '',
    [switch]$PressEnterAtEnd
)
# 直接枚举全部顶层窗口（不依赖脚本自身进程列表），用于隔离副本裸启动的窗口/截图/OCR 证据。
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if (-not ('CompatTriage.WinProbe' -as [type])) { Add-Type -Path (Join-Path $repoRoot 'tools\compat-triage\WinProbe.cs') -ReferencedAssemblies @('System.Drawing.dll') }
[void][CompatTriage.WinProbe]::SetProcessDPIAware()
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }
$root = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\vn-custom\fix'
$gameRoot = Join-Path $root "games\$Key"
$exe = Join-Path $gameRoot $ExeName
$evDir = Join-Path $root "evidence\probe-$Key"
if (Test-Path $evDir) { Remove-Item -Recurse -Force $evDir }
[void](New-Item -ItemType Directory -Force -Path $evDir)
$homeDir = Join-Path $root "home\probe-$Key"
foreach ($d in @('AppData\Roaming', 'AppData\Local', 'Temp')) { [void](New-Item -ItemType Directory -Force -Path (Join-Path $homeDir $d)) }
$ocrExe = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\other\tools\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'
$log = New-Object System.Collections.ArrayList
function Note([string]$m) { $line = "$(Get-Date -Format 'HH:mm:ss.fff') $m"; Write-Host $line; [void]$script:log.Add($line) }
$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $exe; $psi.WorkingDirectory = $gameRoot; $psi.UseShellExecute = $false
$psi.EnvironmentVariables['APPDATA'] = (Join-Path $homeDir 'AppData\Roaming')
$psi.EnvironmentVariables['LOCALAPPDATA'] = (Join-Path $homeDir 'AppData\Local')
$psi.EnvironmentVariables['TEMP'] = (Join-Path $homeDir 'Temp'); $psi.EnvironmentVariables['TMP'] = (Join-Path $homeDir 'Temp'); $psi.EnvironmentVariables['USERPROFILE'] = $homeDir
$app = [System.Diagnostics.Process]::Start($psi)
Note "BARE-PROBE key=$Key exe=$exe pid=$($app.Id)"
$sw = [Diagnostics.Stopwatch]::StartNew()
$shotTimes = @($Shots -split ',' | ForEach-Object { [double]$_ } | Sort-Object)
$nextShot = 0; $seen = @{}; $last = $null; $shotN = 0
while ($sw.Elapsed.TotalSeconds -lt $WaitSec) {
    $live = @(Get-CimInstance Win32_Process | Where-Object { $_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($gameRoot + '\', [StringComparison]::OrdinalIgnoreCase) })
    $pids = @($live | ForEach-Object { [int]$_.ProcessId })
    if ($app.HasExited -and $live.Count -eq 0) { Note "exited elapsed=$([math]::Round($sw.Elapsed.TotalSeconds,2)) code=$($app.ExitCode)"; break }
    $wins = @([CompatTriage.WinProbe]::TopWindows() | Where-Object { $_.visible -and $_.rect[2] -gt 200 -and $_.rect[3] -gt 100 })
    $ours = @($wins | Where-Object { $_.pid -in $pids -and $_.cls -notin @('IME','MSCTFIME UI','ConsoleWindowClass') })
    $w = $ours | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1
    if (-not $w) {
        # 有些 Ren'Py 启动器会把窗口交给子进程/独立进程：按类名+标题再兜底找一次 SDL_app 新窗口
        $w = $wins | Where-Object { $_.cls -eq 'SDL_app' } | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1
    }
    if ($w) {
        $last = $w
        $sig = @($w.hwnd, $w.pid, $w.cls, $w.title, ($w.rect -join ','), ($w.client -join 'x')) -join '|'
        if (-not $seen.ContainsKey($sig)) {
            $seen[$sig] = $true
            Note ("t+{0:0.00}s WIN pid={1} hwnd={2} cls={3} title='{4}' rect={5} client={6}x{7}" -f $sw.Elapsed.TotalSeconds, $w.pid, $w.hwnd, $w.cls, $w.title, ($w.rect -join ','), $w.client[2], $w.client[3])
        }
    }
    if ($last -and $nextShot -lt $shotTimes.Count -and $sw.Elapsed.TotalSeconds -ge $shotTimes[$nextShot]) {
        $shotN++
        $png = Join-Path $evDir ("shot-{0:000}.png" -f $shotN)
        try { [void][CompatTriage.WinProbe]::Capture([IntPtr]$last.hwndValue, $png, $false) } catch { Note "capture error: $($_.Exception.Message)" }
        foreach ($lang in @('zh-Hans-CN', 'en-US')) {
            $suf = if ($lang -eq 'zh-Hans-CN') { 'zh' } else { 'en' }
            $o = & $ocrExe $png $lang 2>&1 | Out-String
            [IO.File]::WriteAllText((Join-Path $evDir ("shot-{0:000}.{1}.ocr.txt" -f $shotN, $suf)), $o, (New-Object System.Text.UTF8Encoding($false)))
            $txt = ($o -split "`r?`n" | Where-Object { $_.StartsWith('TEXT=') } | ForEach-Object { $_.Substring(5) }) -join ' / '
            Note ("t+{0:0.00}s SHOT#{1} OCR-{2}={3}" -f $sw.Elapsed.TotalSeconds, $shotN, $suf, $txt)
        }
        $nextShot++
    }
    Start-Sleep -Milliseconds 120
}
if ($last -and $PressEnterAtEnd) {
    [void][CompatTriage.WinProbe]::SetForegroundWindow([IntPtr]$last.hwndValue)
    Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
    Note 'sent ENTER'
    Start-Sleep -Seconds 4
    $png = Join-Path $evDir 'shot-enter.png'
    try { [void][CompatTriage.WinProbe]::Capture([IntPtr]$last.hwndValue, $png, $false); $o = & $ocrExe $png 'zh-Hans-CN' 2>&1 | Out-String; Note ("ENTER OCR=" + (($o -split "`r?`n" | Where-Object { $_.StartsWith('TEXT=') } | ForEach-Object { $_.Substring(5) }) -join ' / ')) } catch { Note "enter capture error: $($_.Exception.Message)" }
}
$liveEnd = @(Get-CimInstance Win32_Process | Where-Object { $_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($gameRoot + '\', [StringComparison]::OrdinalIgnoreCase) })
Note ("END elapsed={0:0.00}s livePids={1}" -f $sw.Elapsed.TotalSeconds, (($liveEnd | ForEach-Object { $_.ProcessId }) -join ','))
foreach ($p in $liveEnd) { try { Stop-Process -Id ([int]$p.ProcessId) -Force -ErrorAction Stop } catch { } }
[IO.File]::WriteAllLines((Join-Path $evDir 'timeline.txt'), [string[]]$log, (New-Object System.Text.UTF8Encoding($false)))
foreach ($lf in @('log.txt','traceback.txt','errors.txt','game\traceback.txt','game\errors.txt')) { $p = Join-Path $gameRoot $lf; if (Test-Path $p) { Note "LOG $lf len=$((Get-Item $p).Length)"; Copy-Item $p (Join-Path $evDir ("game-"+($lf -replace '[\\]','_')) ) -Force } }
