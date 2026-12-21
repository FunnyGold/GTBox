#requires -Version 5.1
# 候选修复版 Debug 的快速非 Lona 回归：rux / sayoko / hent / mogitate（直接使用既有隔离兼容副本，不写 H 真实数据）。
param(
    [string]$ExePath = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\lonarpg\app\fix-debug\GTBox.exe',
    [string]$Keys = 'rux,sayoko,hent,mogitate',
    [string]$SampleOffsets = '18,27,36',
    [double]$WaitSec = 44
)
$ErrorActionPreference = 'Stop'
$root = 'E:\Downloads\DeepSeek\gtbox-compat-20261221'
$evRoot = Join-Path $root 'lonarpg\evidence'
$map = @{
    rux      = 'vxace-black\games\rux'
    sayoko   = 'vxace-black\games\sayoko'
    hent     = 'vxace-black\games\hent'
    mogitate = 'vxace-black\games\mogitate'
}
foreach ($k in ($Keys -split ',')) {
    $key = $k.Trim(); if (-not $map.ContainsKey($key)) { throw "unknown key $key" }
    $gameRoot = Join-Path $root $map[$key]
    if (-not (Test-Path -LiteralPath (Join-Path $gameRoot 'Game.exe'))) { Write-Host "SKIP $key missing $gameRoot"; continue }
    $tag = "fixreg-$key"
    Write-Host ("[{0}] regression {1} start" -f (Get-Date).ToString('HH:mm:ss'), $key)
    & (Join-Path $PSScriptRoot 'run-host.ps1') -Key $key -Tag $tag -GameRoot $gameRoot -ExePath $ExePath -WaitSec $WaitSec -SampleOffsets $SampleOffsets *> (Join-Path $evRoot ("host-$tag.console.txt"))
    Write-Host ("[{0}] regression {1} done exit={2}" -f (Get-Date).ToString('HH:mm:ss'), $key, $LASTEXITCODE)
}
Write-Host ("[{0}] REGRESSIONS DONE" -f (Get-Date).ToString('HH:mm:ss'))
