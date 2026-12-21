#requires -Version 5.1
# task-86: long bare-launch recheck for slow-loading MZ games (captures many timestamps to find first painted frame).
$ErrorActionPreference = 'Continue'
$here = $PSScriptRoot
$ps = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$logRoot = Join-Path $here 'evidence'
$plan = [ordered]@{
    'abyssal'   = @{ sec = 96; cap = '5,20,30,40,50,60,70,80,90,95' }
    'princess'  = @{ sec = 72; cap = '10,20,30,40,48,56,64,70' }
    'ntrhunter' = @{ sec = 80; cap = '10,25,35,42,50,58,66,74,79' }
    'garden'    = @{ sec = 80; cap = '10,25,35,45,55,65,75,79' }
}
foreach ($key in $plan.Keys) {
    $sec = $plan[$key].sec; $cap = $plan[$key].cap
    Write-Output "$(Get-Date -Format 'HH:mm:ss') [$key] long bare start sec=$sec"
    $args2 = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $here 'run-bare.ps1'), '-Key', $key, '-ObserveSec', "$sec", '-Tag', 'barelong', '-CapturePlan', $cap)
    $out = Join-Path $logRoot "_$key-barelong.log"
    $p = Start-Process -FilePath $ps -ArgumentList $args2 -Wait -PassThru -WindowStyle Hidden -RedirectStandardOutput $out -RedirectStandardError ($out + '.err')
    Write-Output "$(Get-Date -Format 'HH:mm:ss') [$key] long bare exit=$($p.ExitCode)"
}
Write-Output 'BARE-LONG-DONE'
