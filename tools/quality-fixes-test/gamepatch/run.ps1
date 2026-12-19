# F-05 质量修复验收复现脚本（Release，隔离 %TEMP% 数据目录，无网络、不触碰真实项目/游戏文件）
# 用法：pwsh tools\quality-fixes-test\gamepatch\run.ps1
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$outDir = Join-Path $env:TEMP ('gtbox-gamepatch-quality-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$log = Join-Path $PSScriptRoot 'results.txt'
Push-Location $root
try {
    & dotnet run -c Release --project tools\quality-fixes-test\gamepatch -- $outDir --with-old-large *> $log
    $code = $LASTEXITCODE
    Select-String -Path $log -Pattern '^DATA=|^DOTNET=|^\[PASS\]|^\[FAIL\]|^\[BENCH\]|^SUMMARY|^FAILED' | ForEach-Object { $_.Line }
    "EXIT=$code"
    exit $code
} finally {
    Pop-Location
}
