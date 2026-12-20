# 运行 F-35 / F-23 隔离验收 harness（仅回环 HTTP 桩 + 临时数据目录，不联网、不读写真实数据/Key）
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = (Resolve-Path (Join-Path $here '..\..\..')).Path
Set-Location $root
dotnet run --project (Join-Path $here 'F35F23FixTest.csproj') -c Release 2>&1 | Tee-Object -FilePath (Join-Path $here 'results.txt')
exit $LASTEXITCODE
