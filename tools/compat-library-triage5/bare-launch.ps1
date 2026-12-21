param(
    [Parameter(Mandatory = $true)][string]$Key,
    [string]$ExeRel = '',
    [int]$WaitSec = 28,
    [string]$ShotTimes = '8,18,28',
    [string]$ClickRegex = '',
    [double]$ClickAfter = 8,
    [string]$ChildArgs = '',
    [string]$Tag = '',
    [switch]$NoActivate
)
# 裸启动隔离副本（不经 GTBox）：捕获真实游戏窗口、截图、OCR、点击、退出码。
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if (-not ('CompatTriage.WinProbe' -as [type])) { Add-Type -Path (Join-Path $repoRoot 'tools\compat-triage\WinProbe.cs') -ReferencedAssemblies @('System.Drawing.dll') }
[void][CompatTriage.WinProbe]::SetProcessDPIAware()
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }
$scratch = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\library5\'
$ocrExe = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\other\tools\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'
$gameRoot = Join-Path $scratch "games\$Key"
if (-not $ExeRel) {
    $cand = @(Get-ChildItem -LiteralPath $gameRoot -Filter *.exe -File | Where-Object { $_.Name -notmatch 'Config|unins|bakinplayer' } | Sort-Object Length -Descending)
    $ExeRel = $cand[0].Name
}
$gameExe = Join-Path $gameRoot $ExeRel
if (-not (Test-Path -LiteralPath $gameExe)) { throw "copy exe missing: $gameExe" }
$gameRootSlash = [IO.Path]::GetFullPath($gameRoot).TrimEnd('\') + '\'
$tagSuffix = if ($Tag) { "-$Tag" } else { '' }
$evDir = Join-Path $scratch "evidence\bare-$Key-h18728$tagSuffix"
$homeDir = Join-Path $scratch "home\bare-$Key-h18728$tagSuffix"
if (@(Get-CimInstance Win32_Process -Filter "Name='GTBox.exe'").Count -gt 0) { throw '已有 GTBox.exe 占用，拒绝裸启以保持无并发证据' }
if (Test-Path -LiteralPath $evDir) { Remove-Item -LiteralPath $evDir -Recurse -Force }
[void](New-Item -ItemType Directory -Force -Path $evDir)
foreach ($d in @('AppData\Roaming', 'AppData\Local', 'Temp')) { [void](New-Item -ItemType Directory -Force -Path (Join-Path $homeDir $d)) }
$log = New-Object System.Collections.ArrayList
function Note([string]$m) { $line = "$((Get-Date).ToString('HH:mm:ss.fff')) $m"; Write-Host $line; [void]$script:log.Add($line) }
function Get-OurProcs {
    return @(Get-CimInstance Win32_Process | Where-Object { $_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($gameRootSlash, [StringComparison]::OrdinalIgnoreCase) })
}
function Save-Shot([string]$label, $w) {
    $h = [IntPtr]$w.hwndValue
    if (-not $NoActivate) { [void][CompatTriage.WinProbe]::ShowWindow($h, 9); [void][CompatTriage.WinProbe]::SetForegroundWindow($h); Start-Sleep -Milliseconds 350 }
    $r = [CompatTriage.WinProbe]::Info($h, $true)
    $x = $r.rect[0]; $y = $r.rect[1]; $ww = $r.rect[2]; $hh = $r.rect[3]
    if ($ww -le 0 -or $hh -le 0) { Note "[$label] invalid rect $x,$y,$ww,$hh"; return $null }
    $png = Join-Path $evDir ("shot-$label.png")
    $bmp = New-Object System.Drawing.Bitmap($ww, $hh)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try { $g.CopyFromScreen($x, $y, 0, 0, (New-Object System.Drawing.Size($ww, $hh))) } finally { $g.Dispose() }
    $bmp.Save($png, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    $st = [CompatTriage.WinProbe]::Stats($png)
    $outOcr = @{}
    foreach ($lang in @('zh-Hans-CN', 'en-US')) {
        $o = & $ocrExe $png $lang 2>&1 | Out-String
        $suf = if ($lang -eq 'zh-Hans-CN') { 'zh' } else { 'en' }
        [IO.File]::WriteAllText((Join-Path $evDir ("shot-$label.$suf.ocr.txt")), $o, (New-Object System.Text.UTF8Encoding($false)))
        $outOcr[$suf] = $o
    }
    $vals = @($x, $y, $ww, $hh, $st.width, $st.height, $st.meanLuma, $st.stdLuma, $st.darkRatio, $st.nearWhiteRatio, $st.distinctColors)
    Note ("[$label] rect={0},{1},{2},{3} px={4}x{5} meanLuma={6} stdLuma={7} dark={8} white={9} colors={10}" -f $vals)
    foreach ($suf in @('zh', 'en')) {
        $txt = ''
        foreach ($ln in ($outOcr[$suf] -split "`r?`n")) { if ($ln.StartsWith('TEXT=')) { $txt = $ln.Substring(5) } }
        Note ("[$label] OCR-$suf=" + $txt)
    }
    return @{ png = $png; rect = $r.rect; ocr = $outOcr }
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
Note "BARE key=$Key exe=$gameExe args='$ChildArgs' APPDATA=$($psi.EnvironmentVariables['APPDATA']) TEMP=$($psi.EnvironmentVariables['TEMP'])"
$app = [System.Diagnostics.Process]::Start($psi)
Note "PID=$($app.Id) started"
$sw = [Diagnostics.Stopwatch]::StartNew()
$times = @($ShotTimes -split ',' | ForEach-Object { [double]$_ } | Sort-Object)
$nextShot = 0
$shotN = 0
$seen = @{}
$clicked = $false
$lastW = $null
while ($sw.Elapsed.TotalSeconds -lt $WaitSec) {
    $live = @(Get-OurProcs)
    $pids = @($live | ForEach-Object { [int]$_.ProcessId })
    if ($app.HasExited -and $live.Count -eq 0) { Note "exited elapsed=$([math]::Round($sw.Elapsed.TotalSeconds,2)) exitCode=$($app.ExitCode)"; break }
    $cands = @()
    foreach ($p in $pids) { $cands += @([CompatTriage.WinProbe]::WindowsOf(@($p)) | Where-Object { $_.visible -and $_.rect[2] -gt 200 -and $_.rect[3] -gt 100 -and $_.cls -notin @('IME', 'MSCTFIME UI', 'ConsoleWindowClass') }) }
    $w = $cands | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1
    if ($w) {
        $lastW = $w
        $sig = @($w.hwnd, $w.pid, $w.cls, $w.title, ($w.rect -join ','), ($w.client -join 'x')) -join '|'
        if (-not $seen.ContainsKey($sig)) {
            $seen[$sig] = $true
            $vs = @($sw.Elapsed.TotalSeconds, $w.pid, $w.hwnd, $w.cls, $w.title, ($w.rect -join ','), $w.client[2], $w.client[3])
            Note ("t+{0:0.00}s WIN pid={1} hwnd={2} cls={3} title='{4}' rect={5} client={6}x{7}" -f $vs)
        }
    }
    if ($nextShot -lt $times.Count -and $sw.Elapsed.TotalSeconds -ge $times[$nextShot] -and $lastW) {
        $shotN++
        $res = Save-Shot ("{0:000}" -f $shotN) $lastW
        $nextShot++
        if ($ClickRegex -and -not $clicked -and $sw.Elapsed.TotalSeconds -ge $ClickAfter -and $res) {
            $rx = [regex]$ClickRegex
            $match = $null
            foreach ($suf in @('zh', 'en')) {
                foreach ($ln in ($res.ocr[$suf] -split "`r?`n")) {
                    if ($ln.StartsWith("BOX`t")) {
                        $parts = $ln -split "`t"
                        if ($parts.Count -ge 6) {
                            $txt = ($parts[5..($parts.Count - 1)] -join ' ')
                            if ($rx.IsMatch($txt)) { $match = @{ x = [int]$parts[1]; y = [int]$parts[2]; w = [int]$parts[3]; h = [int]$parts[4]; text = $txt }; break }
                        }
                    }
                }
                if ($match) { break }
            }
            if ($match) {
                $cx = $res.rect[0] + $match.x + [int]($match.w / 2)
                $cy = $res.rect[1] + $match.y + [int]($match.h / 2)
                if (-not $NoActivate) { [void][CompatTriage.WinProbe]::SetForegroundWindow([IntPtr]$lastW.hwndValue); Start-Sleep -Milliseconds 200 }
                [CompatTriage.WinProbe]::RealClick($cx, $cy)
                $clicked = $true
                Note ("CLICK text='{0}' @({1},{2})" -f $match.text, $cx, $cy)
                Start-Sleep -Milliseconds 1200
            }
        }
    }
    Start-Sleep -Milliseconds 150
}
$liveEnd = @(Get-OurProcs)
$ec = $null; if ($app.HasExited) { $ec = $app.ExitCode }
Note ("END elapsed={0:0.00}s hasExited={1} exitCode={2} livePids={3}" -f $sw.Elapsed.TotalSeconds, $app.HasExited, $ec, (($liveEnd | ForEach-Object { $_.ProcessId }) -join ','))
foreach ($p in $liveEnd) { try { Stop-Process -Id ([int]$p.ProcessId) -Force -ErrorAction Stop; Note "killed isolated pid $($p.ProcessId)" } catch { } }
$keyLogs = @()
foreach ($lf in @('log.txt', 'traceback.txt', 'errors.txt', 'game\traceback.txt', 'game\errors.txt')) {
    $p = Join-Path $gameRoot $lf
    if (Test-Path -LiteralPath $p) {
        $fi = Get-Item -LiteralPath $p
        Note "file $lf length=$($fi.Length) mtime=$($fi.LastWriteTime.ToString('HH:mm:ss'))"
        $keyLogs += "===== $lf"
        $keyLogs += @(Get-Content -LiteralPath $p -Encoding UTF8 -Tail 30)
    }
}
[IO.File]::WriteAllLines((Join-Path $evDir 'timeline.txt'), [string[]]$log, (New-Object System.Text.UTF8Encoding($false)))
[IO.File]::WriteAllLines((Join-Path $evDir 'game-tail.txt'), [string[]]$keyLogs, (New-Object System.Text.UTF8Encoding($false)))
exit 0
