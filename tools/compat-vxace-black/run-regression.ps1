#requires -Version 5.1
# 串行回归：修复后的 Debug 构建逐个启动隔离样本，输出到 vxace-black\logs\fixed-debug-<key>.out.txt
param(
    [string]$Games = 'hent,sayoko,lonarpg,mogitate,kirihero4',
    [string]$ExePath = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\vxace-black\app\fixed-debug\GTBox.exe',
    [string]$SampleOffsets = '12,24',
    [int]$WaitSec = 30
)
$s = Join-Path $PSScriptRoot 'run-host.ps1'
$logs = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\vxace-black\logs'
foreach ($k in ($Games -split ',')) {
    $out = Join-Path $logs ("fixed-debug-{0}.out.txt" -f $k)
    & powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File $s -Key $k -Tag ("fixed-debug-" + $k) -ExePath $ExePath -SampleOffsets $SampleOffsets -WaitSec $WaitSec *> $out
    Add-Content -Path (Join-Path $logs 'regression-progress.txt') -Value ("{0} {1} exit={2}" -f (Get-Date).ToString('HH:mm:ss'), $k, $LASTEXITCODE)
}
Add-Content -Path (Join-Path $logs 'regression-progress.txt') -Value ("{0} DONE" -f (Get-Date).ToString('HH:mm:ss'))
