#requires -Version 5.1
# task-86 matrix runner: sequential (bare then H GUI) per key; each sample in a child powershell.exe.
param(
    [string]$Keys = 'abyssal,princess,goddess,milkmaid,whispers,garden,ntrhunter,lioras,anamnesis,pokebreeder,rj01534777,elf,rabbits,familylegacy,bastion,gals',
    [ValidateSet('both', 'bare', 'gui')][string]$Mode = 'both',
    [double]$BareSec = 34,
    [double]$GuiWait = 55,
    [switch]$SkipExistingBare,
    [switch]$SkipExistingGui
)
$ErrorActionPreference = 'Continue'
$here = $PSScriptRoot
$ps = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$logRoot = Join-Path $here 'evidence'
function Log([string]$m) { $line = "$(Get-Date -Format 'HH:mm:ss') $m"; Write-Output $line; Add-Content -LiteralPath (Join-Path $logRoot '_matrix.log') -Value $line -Encoding UTF8 }
function RunPs([string]$script, [string[]]$argList, [string]$outFile) {
    $errFile = $outFile + '.err'
    $args2 = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $here $script)) + $argList
    $p = Start-Process -FilePath $ps -ArgumentList $args2 -Wait -PassThru -WindowStyle Hidden -RedirectStandardOutput $outFile -RedirectStandardError $errFile
    return $p.ExitCode
}
function Wait-NoGtbox([int]$maxSec = 100) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $maxSec) {
        $g = @(Get-CimInstance Win32_Process | Where-Object { $_.Name -match '^GTBox' })
        if ($g.Count -eq 0) { return $true }
        Start-Sleep -Milliseconds 1500
    }
    return $false
}
foreach ($key in ($Keys -split ',')) {
    $key = $key.Trim(); if (-not $key) { continue }
    Log "=== $key mode=$Mode ==="
    if (($Mode -eq 'both' -or $Mode -eq 'bare')) {
        $bareRes = Join-Path $logRoot "$key-bare\result.json"
        if (-not ($SkipExistingBare -and (Test-Path -LiteralPath $bareRes))) {
            if (Test-Path -LiteralPath $bareRes) { Remove-Item -LiteralPath $bareRes -Force }
            # remove old evidence dir is done inside run-bare
            $rc = RunPs 'run-bare.ps1' @('-Key', $key, '-ObserveSec', "$BareSec", '-Tag', 'bare') (Join-Path $logRoot "_$key-bare.log")
            Log "[$key] bare exit=$rc"
            Start-Sleep -Milliseconds 800
        }
        if (Test-Path -LiteralPath $bareRes) {
            try {
                $b = Get-Content -LiteralPath $bareRes -Raw -Encoding UTF8 | ConvertFrom-Json
                $wins = @($b.windowsSeen | Where-Object { $_.window.visible -and $_.window.isTopLevel -and $_.window.title } | ForEach-Object { "t=$($_.t):'$($_.window.title)'(pid=$($_.window.pid),rect=$($_.window.rect -join ','),client=$($_.window.client[2])x$($_.window.client[3]))" } | Select-Object -Unique)
                $caps = @($b.captures | ForEach-Object { "$($_.stage)[t=$($_.t)]:${($_.pixels.width)}x$($_.pixels.height) luma=$($_.pixels.meanLuma) dark=$($_.pixels.darkRatio) colors=$($_.pixels.distinctColors) ocrzh=$($_.ocr.zh.text)" }) -join ' || '
                Log "[$key] BARE procs=$($b.processes.Count) windows=[$($wins -join ' ; ')] caps=[$caps] err=$($b.error)"
            } catch { Log "[$key] bare summary parse failed: $($_.Exception.Message)" }
        } else { Log "[$key] BARE result missing" }
    }
    if (($Mode -eq 'both' -or $Mode -eq 'gui')) {
        $guiDir = Join-Path $logRoot "$key-h18722"
        $guiRes = Join-Path $guiDir 'result.json'
        if ($SkipExistingGui -and (Test-Path -LiteralPath $guiRes)) { Log "[$key] gui exists; skipped"; continue }
        $free = Wait-NoGtbox 100
        if (-not $free) { Log "[$key] GTBox preexisting still running after wait; skip gui"; continue }
        Start-Sleep -Milliseconds 600
        $rc = RunPs 'run-gui.ps1' @('-Key', $key, '-WaitSec', "$GuiWait") (Join-Path $logRoot "_$key-h18722.log")
        Log "[$key] gui exit=$rc"
        Start-Sleep -Milliseconds 500
        if (Test-Path -LiteralPath $guiRes) {
            try {
                $g = Get-Content -LiteralPath $guiRes -Raw -Encoding UTF8 | ConvertFrom-Json
                $obs = $g.stages.observed.record
                $errFlag = if ($g.error) { $g.error.Substring(0, [Math]::Min(160, $g.error.Length)) } else { '' }
                $cap = if ($obs -and $obs.pixels) { "px=$($obs.pixels.width)x$($obs.pixels.height) luma=$($obs.pixels.meanLuma) dark=$($obs.pixels.darkRatio) nearWhite=$($obs.pixels.nearWhiteRatio) colors=$($obs.pixels.distinctColors) ocrzh=[$($obs.ocr.zh.text)]" } else { 'NO-OBSERVED' }
                $hdesc = @($obs.hostDescendants | Where-Object { $_.visible -and $_.cls -in @('Chrome_WidgetWin_0','Static') } | ForEach-Object { "$($_.cls):$($_.rect[2])x$($_.rect[3])" })
                $titleSeen = @($g.hostWindowsSeen | ForEach-Object { $_.window.title } | Select-Object -Unique) -join ' / '
                $gameProcCnt = $g.processes.Count
                Log "[$key] GUI status=$($g.status) host='$titleSeen' hostAt=$($g.wait.hostAtSec) obsAt=$($g.observedAtSec) procs=$gameProcCnt embedded=$($g.embedded -ne $null) $cap hostDesc=[$($hdesc -join ',')] close: gameGone=$($g.close.gameGoneMs) hostGone=$($g.close.hostGoneMs) mainFg=$($g.close.mainForegroundMs) returned=$($g.close.returnedToMain) residual=[$($g.after.residualGameProcesses.Count)] err=$errFlag"
            } catch { Log "[$key] gui summary parse failed: $($_.Exception.Message)" }
        } else { Log "[$key] GUI result missing" }
    }
}
Log 'MATRIX-DONE'
