param(
    [int]$WaitSec = 90,
    [string]$ShotTimes = '8,18,30,45,60,75,90',
    [string]$ChildArgs = '-screen-fullscreen 0 -screen-width 1264 -screen-height 711',
    [Parameter(Mandatory = $true)][string]$Tag
)
# 只启隔离副本 Arrival；只读采样自身 PID，不操作其它窗口。用户目录由调用方负责备份/还原。
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
if (-not ('CompatTriage.WinProbe' -as [type])) {
    Add-Type -Path 'E:\Downloads\DeepSeek\GTBox\tools\compat-triage\WinProbe.cs' -ReferencedAssemblies @('System.Drawing.dll')
}
[void][CompatTriage.WinProbe]::SetProcessDPIAware()
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }
$scratch = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\library5'
$gameRoot = Join-Path $scratch 'games\arrival'
$gameExe = Join-Path $gameRoot 'ArrivaloftheGoddess.exe'
$gameRootSlash = [IO.Path]::GetFullPath($gameRoot).TrimEnd('\') + '\'
$evRoot = Join-Path $scratch 'evidence\arrival-triage-20261222'
$evDir = Join-Path $evRoot $Tag
$homeDir = Join-Path $scratch "home\arrival-triage-$Tag"
$ocrExe = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\other\tools\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'
$realProfile = 'C:\Users\Administrator\AppData\LocalLow\NTRMAN\ArrivaloftheGoddess'
if (@(Get-CimInstance Win32_Process | Where-Object { $_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($gameRootSlash, [StringComparison]::OrdinalIgnoreCase) }).Count -gt 0) { throw '已有 Arrival 隔离副本进程，拒绝并发' }
if (Test-Path -LiteralPath $evDir) { Remove-Item -LiteralPath $evDir -Recurse -Force }
[void](New-Item -ItemType Directory -Force -Path $evDir)
foreach ($d in @('AppData\Roaming', 'AppData\Local', 'Temp')) { [void](New-Item -ItemType Directory -Force -Path (Join-Path $homeDir $d)) }
$log = New-Object System.Collections.ArrayList
$samples = New-Object System.Collections.ArrayList
function Note([string]$m) {
    $line = "$((Get-Date).ToString('HH:mm:ss.fff')) $m"
    Write-Host $line
    [void]$script:log.Add($line)
}
function Get-OurProcs {
    return @(Get-CimInstance Win32_Process | Where-Object { $_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($gameRootSlash, [StringComparison]::OrdinalIgnoreCase) })
}
function Get-ProcMetric([int]$pidValue) {
    $p = Get-Process -Id $pidValue -ErrorAction SilentlyContinue
    if (-not $p) { return $null }
    $p.Refresh()
    $w = Get-CimInstance Win32_Process -Filter "ProcessId=$pidValue" -ErrorAction SilentlyContinue
    return [ordered]@{
        pid = $pidValue
        name = $p.ProcessName
        responding = $p.Responding
        cpuSec = [math]::Round($p.CPU, 3)
        wsMB = [math]::Round($p.WorkingSet64 / 1MB, 2)
        privateMB = [math]::Round($p.PrivateMemorySize64 / 1MB, 2)
        pagedMB = [math]::Round($p.PagedMemorySize64 / 1MB, 2)
        threads = $p.Threads.Count
        handles = $p.HandleCount
        ioReadMB = if ($w) { [math]::Round([double]$w.ReadTransferCount / 1MB, 3) } else { $null }
        ioWriteMB = if ($w) { [math]::Round([double]$w.WriteTransferCount / 1MB, 3) } else { $null }
        pageFaults = if ($w) { [double]$w.PageFaults } else { $null }
        mainWindowTitle = $p.MainWindowTitle
    }
}
function Shoot([int]$idx, [double]$t, $w) {
    $h = [IntPtr]$w.hwndValue
    [void][CompatTriage.WinProbe]::ShowWindow($h, 9)
    [void][CompatTriage.WinProbe]::SetForegroundWindow($h)
    Start-Sleep -Milliseconds 300
    $wi = [CompatTriage.WinProbe]::Info($h, $true)
    $r = $wi.rect
    if ($r[2] -le 0 -or $r[3] -le 0) { Note "[$idx] invalid rect"; return $null }
    $png = Join-Path $evDir ("shot-{0:000}.png" -f $idx)
    $bmp = New-Object System.Drawing.Bitmap($r[2], $r[3])
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try { $g.CopyFromScreen($r[0], $r[1], 0, 0, (New-Object System.Drawing.Size($r[2], $r[3]))) } finally { $g.Dispose() }
    $bmp.Save($png, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $st = [CompatTriage.WinProbe]::Stats($png)
    $ocr = @{}
    foreach ($lang in @('zh-Hans-CN', 'en-US')) {
        $o = & $ocrExe $png $lang 2>&1 | Out-String
        $suf = if ($lang -eq 'zh-Hans-CN') { 'zh' } else { 'en' }
        [IO.File]::WriteAllText((Join-Path $evDir ("shot-{0:000}.{1}.ocr.txt" -f $idx, $suf)), $o, (New-Object System.Text.UTF8Encoding($false)))
        $ocr[$suf] = (($o -split "`r?`n") | Where-Object { $_.StartsWith('TEXT=') } | ForEach-Object { $_.Substring(5) }) -join ' '
    }
    $rec = [ordered]@{
        index = $idx; tSec = [math]::Round($t, 3); png = $png
        hwnd = $wi.hwnd; pid = $wi.pid; cls = $wi.cls; title = $wi.title
        rect = $wi.rect; client = @($wi.client[2], $wi.client[3]); iconic = $wi.iconic; zoomed = $wi.zoomed
        width = $st.width; height = $st.height
        meanLuma = $st.meanLuma; stdLuma = $st.stdLuma; darkRatio = $st.darkRatio
        nearWhiteRatio = $st.nearWhiteRatio; distinctColors = $st.distinctColors
        ocrZh = $ocr['zh']; ocrEn = $ocr['en']
    }
    Note ("[shot {0}] t={1:0.00}s pid={2} rect={3} client={4}x{5} luma={6} std={7} dark={8} white={9} colors={10}" -f $idx, $t, $wi.pid, ($wi.rect -join ','), $wi.client[2], $wi.client[3], $st.meanLuma, $st.stdLuma, $st.darkRatio, $st.nearWhiteRatio, $st.distinctColors)
    Note ("[shot {0}] OCR-en={1}" -f $idx, $ocr['en'])
    Note ("[shot {0}] OCR-zh={1}" -f $idx, $ocr['zh'])
    return $rec
}
function Save-Results {
    [IO.File]::WriteAllLines((Join-Path $evDir 'timeline.txt'), [string[]]$log, (New-Object System.Text.UTF8Encoding($false)))
    [IO.File]::WriteAllText((Join-Path $evDir 'samples.json'), (ConvertTo-Json -InputObject @($samples) -Depth 8), (New-Object System.Text.UTF8Encoding($false)))
}
$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $gameExe
$psi.WorkingDirectory = $gameRoot
$psi.UseShellExecute = $false
$psi.Arguments = $ChildArgs
$psi.EnvironmentVariables['APPDATA'] = (Join-Path $homeDir 'AppData\Roaming')
$psi.EnvironmentVariables['LOCALAPPDATA'] = (Join-Path $homeDir 'AppData\Local')
$psi.EnvironmentVariables['TEMP'] = (Join-Path $homeDir 'Temp')
$psi.EnvironmentVariables['TMP'] = (Join-Path $homeDir 'Temp')
$psi.EnvironmentVariables['USERPROFILE'] = $homeDir
Note "ARRIVAL-TRIAGE wait=$WaitSec args='$ChildArgs' tag=$Tag evDir=$evDir"
Note ("realProfileExistsBefore={0} realProfileFiles={1}" -f (Test-Path -LiteralPath $realProfile), ((Get-ChildItem -LiteralPath $realProfile -Force -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object { $_.FullName.Substring($realProfile.Length + 1) }) -join '; '))
$app = $null
try {
    $app = [System.Diagnostics.Process]::Start($psi)
    Note "PID=$($app.Id) started"
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $times = @($ShotTimes -split ',' | Where-Object { $_ } | ForEach-Object { [double]$_ } | Sort-Object)
    $nextShot = 0; $shotN = 0; $lastW = $null; $seen = @{}; $lastLogLen = -1
    $seenSamples = @{}
    while ($sw.Elapsed.TotalSeconds -lt $WaitSec) {
        $live = @(Get-OurProcs)
        $pids = @($live | ForEach-Object { [int]$_.ProcessId })
        if ($app.HasExited -and $live.Count -eq 0) {
            Note "exited elapsed=$([math]::Round($sw.Elapsed.TotalSeconds,2)) exitCode=$($app.ExitCode)"; break
        }
        $cands = @()
        foreach ($p in $pids) {
            $cands += @([CompatTriage.WinProbe]::WindowsOf([int[]]@($p)) | Where-Object { $_.visible -and $_.rect[2] -gt 200 -and $_.rect[3] -gt 100 -and $_.cls -notin @('IME', 'MSCTFIME UI') })
        }
        $w = $cands | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1
        if ($w) {
            $lastW = $w
            $sig = @($w.hwnd, $w.pid, $w.cls, $w.title, ($w.rect -join ','), ($w.client -join 'x')) -join '|'
            if (-not $seen.ContainsKey($sig)) {
                $seen[$sig] = $true
                Note ("t+{0:0.00}s WIN pid={1} hwnd={2} cls={3} title='{4}' rect={5} client={6}x{7} style={8} exStyle={9}" -f $sw.Elapsed.TotalSeconds, $w.pid, $w.hwnd, $w.cls, $w.title, ($w.rect -join ','), $w.client[2], $w.client[3], $w.style, $w.exStyle)
            }
        }
        $logPath = Join-Path $realProfile 'Player.log'
        if (Test-Path -LiteralPath $logPath) {
            $fi = Get-Item -LiteralPath $logPath -ErrorAction SilentlyContinue
            if ($fi -and $fi.Length -ne $lastLogLen) {
                $lastLogLen = $fi.Length
                Note "Player.log length=$($fi.Length) mtime=$($fi.LastWriteTime.ToString('HH:mm:ss.fff'))"
            }
        }
        if ($nextShot -lt $times.Count -and $sw.Elapsed.TotalSeconds -ge $times[$nextShot] -and $lastW) {
            $shotN++
            $rec = Shoot $shotN $sw.Elapsed.TotalSeconds $lastW
            if ($rec) {
                $m = Get-ProcMetric ([int]$lastW.pid)
                $rec.metric = $m
                $rec.playerLogLength = if (Test-Path -LiteralPath $logPath) { (Get-Item -LiteralPath $logPath).Length } else { $null }
                [void]$samples.Add($rec)
                if ($m) { Note ("[metric] pid={0} responding={1} cpuSec={2} wsMB={3} privateMB={4} threads={5} handles={6} ioReadMB={7} ioWriteMB={8} pageFaults={9}" -f $m.pid, $m.responding, $m.cpuSec, $m.wsMB, $m.privateMB, $m.threads, $m.handles, $m.ioReadMB, $m.ioWriteMB, $m.pageFaults) }
            }
            $nextShot++
        }
        Start-Sleep -Milliseconds 150
    }
    $liveEnd = @(Get-OurProcs)
    $ec = $null; if ($app.HasExited) { $ec = $app.ExitCode }
    Note ("END elapsed={0:0.00}s hasExited={1} exitCode={2} livePids={3}" -f $sw.Elapsed.TotalSeconds, $app.HasExited, $ec, (($liveEnd | ForEach-Object { $_.ProcessId }) -join ','))
    foreach ($p in $liveEnd) { Note ("pid={0} path={1} cmd={2}" -f $p.ProcessId, $p.ExecutablePath, $p.CommandLine) }
    foreach ($lf in @('Player.log', 'Player-prev.log')) {
        $fp = Join-Path $realProfile $lf
        if (Test-Path -LiteralPath $fp) { Copy-Item -LiteralPath $fp -Destination (Join-Path $evDir ($lf + '.final')) -Force }
    }
} finally {
    $liveEnd = @(Get-OurProcs)
    foreach ($p in $liveEnd) { try { Stop-Process -Id ([int]$p.ProcessId) -Force -ErrorAction Stop; Note "killed isolated pid $($p.ProcessId)" } catch { } }
    if ($app -and -not $app.HasExited) { try { [void]$app.WaitForExit(3000) } catch { } }
    Save-Results
}
