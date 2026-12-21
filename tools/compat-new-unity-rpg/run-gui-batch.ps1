#requires -Version 5.1
# task-86 H 1.87.22 GUI batch with per-key observe/wait; logs summaries to evidence/_gui-batch.log
param(
    [string]$Keys = 'abyssal,princess,goddess,milkmaid,whispers,garden,ntrhunter,lioras,anamnesis,pokebreeder,rj01534777,elf,rabbits,familylegacy,bastion,gals',
    [int]$MaxWaitSec = 45,
    [switch]$SkipExisting
)
$ErrorActionPreference = 'Continue'
$here = $PSScriptRoot
$ps = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$logRoot = Join-Path $here 'evidence'
# key -> @(observeAfterHostSec, waitSec)
$plan = @{
    'abyssal'      = @(90, 118)
    'princess'     = @(55, 80)
    'goddess'      = @(35, 58)
    'milkmaid'     = @(35, 58)
    'whispers'     = @(35, 58)
    'garden'       = @(75, 100)
    'ntrhunter'    = @(70, 95)
    'lioras'       = @(32, 55)
    'anamnesis'    = @(32, 55)
    'pokebreeder'  = @(32, 55)
    'rj01534777'   = @(32, 55)
    'elf'          = @(28, 50)
    'rabbits'      = @(28, 50)
    'familylegacy' = @(28, 50)
    'bastion'      = @(32, 55)
    'gals'         = @(38, 62)
}
function Log([string]$m) { $line = "$(Get-Date -Format 'HH:mm:ss') $m"; Write-Output $line; Add-Content -LiteralPath (Join-Path $logRoot '_gui-batch.log') -Value $line -Encoding UTF8 }
function Wait-NoGtbox([int]$maxSec) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $maxSec) {
        $g = @(Get-CimInstance Win32_Process | Where-Object { $_.Name -match '^GTBox' })
        if ($g.Count -eq 0) { return $true }
        Start-Sleep -Milliseconds 1200
    }
    $g = @(Get-CimInstance Win32_Process | Where-Object { $_.Name -match '^GTBox' } | ForEach-Object { "$($_.ProcessId)@$($_.ExecutablePath)" })
    Log ("WAIT-TIMEOUT GTBox still: " + ($g -join ' ; '))
    return $false
}
function Summarize([string]$key) {
    $guiDir = Join-Path $logRoot "$key-h18722"
    $guiRes = Join-Path $guiDir 'result.json'
    if (-not (Test-Path -LiteralPath $guiRes)) { Log "[$key] GUI result missing"; return }
    try {
        $g = Get-Content -LiteralPath $guiRes -Raw -Encoding UTF8 | ConvertFrom-Json
        $obs = $g.stages.observed.record
        $errFlag = if ($g.error) { $g.error.Substring(0, [Math]::Min(240, $g.error.Length)) } else { '' }
        if ($obs -and $obs.pixels) { $cap = "px=$($obs.pixels.width)x$($obs.pixels.height) luma=$($obs.pixels.meanLuma) dark=$($obs.pixels.darkRatio) nearWhite=$($obs.pixels.nearWhiteRatio) colors=$($obs.pixels.distinctColors) ocrzh=[$(($obs.ocr.zh.text -replace '\s+',' '))]" } else { $cap = 'NO-OBSERVED' }
        $hdesc = @($obs.hostDescendants | Where-Object { $_.visible -and $_.cls -in @('Chrome_WidgetWin_0','Static','TTVPWindowForm') } | ForEach-Object { "$($_.cls):$($_.rect[2])x$($_.rect[3])@$($_.rect[0]),$($_.rect[1])" })
        $titleSeen = @($g.hostWindowsSeen | ForEach-Object { $_.window.title } | Select-Object -Unique) -join ' / '
        $hostRect = if ($g.stages.observed.record.host) { ($g.stages.observed.record.host.rect -join ',') } else { '' }
        $procs = @($g.processes | ForEach-Object { "$($_.pid):$($_.name)" }) -join ','
        Log "[$key] GUI status=$($g.status) host='$titleSeen' hostRect=$hostRect hostAt=$($g.wait.hostAtSec) obsAt=$($g.observedAtSec) procs=[$procs] embedded=$($g.embedded -ne $null) $cap hostDesc=[$($hdesc -join ',')] close: action=$($g.close.action) gameGone=$($g.close.gameGoneMs) hostGone=$($g.close.hostGoneMs) mainFg=$($g.close.mainForegroundMs) returned=$($g.close.returnedToMain) residual=[$($g.after.residualGameProcesses.Count)] err=$errFlag"
    } catch { Log "[$key] GUI summary parse failed: $($_.Exception.Message)" }
}
foreach ($key in ($Keys -split ',')) {
    $key = $key.Trim(); if (-not $key -or -not $plan.ContainsKey($key)) { continue }
    $obsSec, $waitSec = $plan[$key]
    if ($obsSec -gt $waitSec) { $waitSec = $obsSec + 22 }
    $guiRes = Join-Path $logRoot "$key-h18722\result.json"
    if ($SkipExisting -and (Test-Path -LiteralPath $guiRes)) { Log "[$key] exists skip"; continue }
    Log "=== $key gui observe=$obsSec wait=$waitSec ==="
    $ok = $false
    for ($attempt = 1; $attempt -le 2; $attempt++) {
        if (-not (Wait-NoGtbox $MaxWaitSec)) { Log "[$key] attempt $attempt skipped: other GTBox present"; continue }
        Start-Sleep -Milliseconds 700
        $outFile = Join-Path $logRoot "_$key-h18722.log"
        $args2 = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $here 'run-gui.ps1'), '-Key', $key, '-WaitSec', "$waitSec", '-ObserveAfterHostSec', "$obsSec")
        $p = Start-Process -FilePath $ps -ArgumentList $args2 -Wait -PassThru -WindowStyle Hidden -RedirectStandardOutput $outFile -RedirectStandardError ($outFile + '.err')
        Log "[$key] attempt=$attempt exit=$($p.ExitCode)"
        $ok = $true
        Start-Sleep -Milliseconds 700
        break
    }
    if ($ok) { Summarize $key }
}
Log 'GUI-BATCH-DONE'
