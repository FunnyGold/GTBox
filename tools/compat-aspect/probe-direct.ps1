#requires -Version 5.1
# Bare-launch probe for Kirikiri dual-window geometry. ASCII only (PS 5.1 safe).
# Read-only window inspection; only launches the isolated copy passed in -ExePath.
param(
    [Parameter(Mandatory = $true)][string]$ExePath,
    [Parameter(Mandatory = $true)][string]$OutDir,
    [string]$HomeDir = '',
    [double]$ObserveSec = 12,
    [string]$OcrLang = 'zh-Hans-CN',
    [switch]$NoClose
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$winProbePath = Join-Path $repoRoot 'tools\compat-triage\WinProbe.cs'
if (-not ('CompatTriage.WinProbe' -as [type])) { Add-Type -Path $winProbePath -ReferencedAssemblies @('System.Drawing.dll') }
if (-not ('CompatAspect.WinAspect' -as [type])) { Add-Type -Path (Join-Path $PSScriptRoot 'WinAspect.cs') }
[void][CompatTriage.WinProbe]::SetProcessDPIAware()
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }
$utf8 = New-Object System.Text.UTF8Encoding($false)
function Write-Utf8([string]$path, [string]$text) {
    [void](New-Item -ItemType Directory -Force -Path (Split-Path -Parent $path))
    [IO.File]::WriteAllText($path, $text, $utf8)
}
function Now-Str { (Get-Date).ToString('HH:mm:ss.fff') }
function Now-Iso { (Get-Date).ToString('o') }
$ExePath = [IO.Path]::GetFullPath($ExePath)
$WorkDir = Split-Path -Parent $ExePath
if (-not (Test-Path -LiteralPath $ExePath)) { throw "exe not found: $ExePath" }
if (Test-Path -LiteralPath $OutDir) { Remove-Item -LiteralPath $OutDir -Recurse -Force }
[void](New-Item -ItemType Directory -Force -Path $OutDir)
if (-not $HomeDir) { $HomeDir = Join-Path (Split-Path -Parent $OutDir) 'home\direct' }
$envMap = @{ APPDATA = (Join-Path $HomeDir 'AppData\Roaming'); LOCALAPPDATA = (Join-Path $HomeDir 'AppData\Local'); TEMP = (Join-Path $HomeDir 'Temp'); TMP = (Join-Path $HomeDir 'Temp'); USERPROFILE = $HomeDir }
foreach ($k in @($envMap.APPDATA, $envMap.LOCALAPPDATA, $envMap.TEMP)) { [void](New-Item -ItemType Directory -Force -Path $k) }
$ocrExe = Join-Path $repoRoot 'tools\compat-triage\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'
function Invoke-Ocr([string]$Png, [string]$Lang = 'zh-Hans-CN') {
    if (-not (Test-Path -LiteralPath $ocrExe)) { return @{ rc = -1; text = ''; raw = 'OcrRead.exe missing' } }
    $out = & $ocrExe $Png $Lang 2>&1 | Out-String
    $rc = $LASTEXITCODE; $text = ''
    foreach ($line in ($out -split "`r?`n")) { if ($line.StartsWith('TEXT=')) { $text = $line.Substring(5) } }
    return @{ rc = $rc; text = $text; raw = $out }
}
$timeline = New-Object System.Collections.ArrayList
function Note([string]$m) { $line = "$(Now-Str) $m"; [void]$timeline.Add($line); Write-Host $line }
function Get-ScreenSize {
    $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    return @($b.Width, $b.Height)
}
$rec = [ordered]@{ exe = $ExePath; workDir = $WorkDir; outDir = $OutDir; observeSec = $ObserveSec; startedAt = (Now-Iso); status = 'pending' }

$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $ExePath
$psi.WorkingDirectory = $WorkDir
$psi.UseShellExecute = $false
foreach ($k in $envMap.Keys) { $psi.EnvironmentVariables[$k] = [string]$envMap[$k] }
# Do NOT pass any arguments: bare launch.
$proc = [System.Diagnostics.Process]::Start($psi)
$pid0 = $proc.Id
$rec.pid = $pid0
Note "bare launch: $ExePath PID=$pid0 cwd=$WorkDir"
$sw = [Diagnostics.Stopwatch]::StartNew()
$lastSig = ''
$snapIdx = 0
$changes = New-Object System.Collections.ArrayList
$targetHwnd = [long]0
try {
    while ($sw.Elapsed.TotalSeconds -lt $ObserveSec) {
        if ($proc.HasExited) { Note ("t+{0:0.00}s process exited code={1}" -f $sw.Elapsed.TotalSeconds, $proc.ExitCode); break }
        $wins = @([CompatAspect.WinAspect]::AllOfPid($pid0))
        $sys = @([CompatAspect.WinAspect]::SystemWindowClasses(@('TTVPWindowForm', 'TApplication')))
        $sig = (($wins | ForEach-Object { $_.Line() }) -join "`n") + "`n#SYS#`n" + (($sys | Where-Object { $_ -notmatch "pid=$pid0 " }) -join "`n")
        if ($sig -ne $lastSig) {
            $t = [math]::Round($sw.Elapsed.TotalSeconds, 2)
            $snapIdx++
            $txt = "t+${t}s windows (pid $pid0; all top-level + descendants incl. hidden):`n" + (($wins | ForEach-Object { $_.Line() }) -join "`n") + "`n# system TTVPWindowForm/TApplication not in pid#`n" + (($sys | Where-Object { $_ -notmatch "pid=$pid0 " }) -join "`n")
            Write-Utf8 (Join-Path $OutDir ("windows-{0:000}.txt" -f $snapIdx)) ($txt + "`n")
            Note ("t+{0:0.00}s window tree changed (#{1}):" -f $t, $snapIdx)
            foreach ($ln in ($wins | ForEach-Object { $_.Line() })) { [void]$timeline.Add("    $ln"); Write-Host "    $ln" }
            foreach ($ln in ($sys | Where-Object { $_ -notmatch "pid=$pid0 " })) { [void]$timeline.Add("    SYS $ln"); Write-Host "    SYS $ln" }
            [void]$changes.Add([ordered]@{ t = $t; index = $snapIdx; windows = @($wins | ForEach-Object { $_.Line() }); other = @($sys | Where-Object { $_ -notmatch "pid=$pid0 " }) })
            $lastSig = $sig
        }
        Start-Sleep -Milliseconds 120
    }
    $wins = @([CompatAspect.WinAspect]::AllOfPid($pid0))
    $visibleTop = @($wins | Where-Object { $_.topLevel -and $_.visible })
    $largest = $visibleTop | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1
    if ($largest) {
        $targetHwnd = [long]$largest.hwndValue
        $rec.targetHwnd = $largest.hwnd; $rec.targetClass = $largest.cls
        $rec.targetRect = @($largest.rect[0], $largest.rect[1], $largest.rect[2], $largest.rect[3])
        $rec.targetClient = @($largest.client[0], $largest.client[1])
        $rec.targetClientOrigin = @($largest.clientOrigin[0], $largest.clientOrigin[1])
        $rec.targetAspect = [math]::Round([double]$largest.client[0] / [math]::Max(1, $largest.client[1]), 4)
        # Full screen screenshot (real pixels) + window screenshot.
        try {
            Add-Type -AssemblyName System.Windows.Forms
            $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
            $bmp = New-Object System.Drawing.Bitmap($b.Width, $b.Height)
            $g = [System.Drawing.Graphics]::FromImage($bmp)
            $g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
            $g.Dispose(); $bmp.Save((Join-Path $OutDir 'screen.png'), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
            $rec.screenSize = @($b.Width, $b.Height)
        }
        catch { Note ("screen capture failed: " + $_.Exception.Message) }
        $png = Join-Path $OutDir 'window.png'
        $ok = [CompatTriage.WinProbe]::Capture([IntPtr]$targetHwnd, $png, $true)
        Note ("capture largest visible top window $($largest.hwnd) ok=$ok")
        if ($ok -and (Test-Path -LiteralPath $png)) {
            $st = [CompatTriage.WinProbe]::Stats($png)
            $rec.windowPixels = $st
            foreach ($f in @('window.png', 'screen.png')) {
                $p = Join-Path $OutDir $f
                if (Test-Path -LiteralPath $p) {
                    $oc = Invoke-Ocr $p $OcrLang
                    Write-Utf8 (Join-Path $OutDir ($f -replace '\.png$', '.ocr.txt')) $oc.raw
                    Note ("OCR $f rc=$($oc.rc) len=$($oc.text.Length) text=$($oc.text)")
                }
            }
        }
        # Also capture each other large visible top window (e.g. TApplication) for comparison.
        foreach ($w in $visibleTop | Where-Object { $_.rect[2] -gt 200 -and $_.rect[3] -gt 150 -and $_.hwndValue -ne $targetHwnd }) {
            $p2 = Join-Path $OutDir ("win-" + $w.cls + "-" + $w.hwndValue.ToString('X') + ".png")
            try { [void][CompatTriage.WinProbe]::Capture([IntPtr]$w.hwndValue, $p2, $true) } catch { }
        }
    } else { Note 'no visible top window found' }
    if (-not $NoClose -and $targetHwnd -ne 0) {
        $sent = [CompatTriage.WinProbe]::CloseWindow($targetHwnd)
        Note "WM_CLOSE sent to largest visible top window=$sent"
        $sw2 = [Diagnostics.Stopwatch]::StartNew()
        $dlgSig = ''
        while ($sw2.Elapsed.TotalSeconds -lt 4) {
            $wins2 = @([CompatAspect.WinAspect]::AllOfPid($pid0))
            $s2 = ($wins2 | ForEach-Object { $_.Line() }) -join "`n"
            if ($s2 -ne $dlgSig) {
                $dlgSig = $s2
                Note ("after WM_CLOSE t+{0:0.00}s window tree:" -f $sw2.Elapsed.TotalSeconds)
                foreach ($w in $wins2) { [void]$timeline.Add("    " + $w.Line()); Write-Host "    " + $w.Line() }
                $dlgWins = @($wins2 | Where-Object { $_.cls -eq '#32770' -and $_.visible })
                $snapIdx++
                Write-Utf8 (Join-Path $OutDir ("windows-{0:000}.txt" -f $snapIdx)) ($s2 + "`n")
                foreach ($dw in $dlgWins) {
                    $durl = Join-Path $OutDir ("dialog-" + $dw.hwndValue.ToString('X') + ".png")
                    if ([CompatTriage.WinProbe]::Capture([IntPtr]$dw.hwndValue, $durl, $true)) {
                        $oc = Invoke-Ocr $durl $OcrLang
                        Write-Utf8 ($durl -replace '\.png$', '.ocr.txt') $oc.raw
                        Note ("dialog ocr: " + $oc.text)
                    }
                }
            }
            if ($proc.HasExited) { Note ("process exited during close wait code={0}" -f $proc.ExitCode); break }
            Start-Sleep -Milliseconds 150
        }
        $rec.exitedOnClose = $proc.HasExited
    }
    $rec.status = 'done'
}
catch {
    $rec.error = $_.Exception.ToString()
    Note ("script error: " + $_.Exception.Message + " @ " + $_.InvocationInfo.PositionMessage)
}
finally {
    try { if (-not $proc.HasExited) { Stop-Process -Id $pid0 -Force -ErrorAction SilentlyContinue; Note "forced kill isolated PID=$pid0" } } catch { }
    $rec.changes = $changes
    $rec.finishedAt = Now-Iso
    try { Write-Utf8 (Join-Path $OutDir 'windows.log') ((($changes | ForEach-Object { "t+$($_.t)s #$($_.index)`n" + ($_.windows -join "`n") }) -join "`n`n") + "`n") } catch { }
    try { Write-Utf8 (Join-Path $OutDir 'timeline.txt') (($timeline -join "`n") + "`n") } catch { }
    try { [IO.File]::WriteAllText((Join-Path $OutDir 'result.json'), ((ConvertTo-Json -InputObject $rec -Depth 20) + "`n"), $utf8) } catch { }
}
