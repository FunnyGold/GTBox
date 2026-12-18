# P1-A 运行时宿主收口回归入口（仅合成夹具，不启动真实游戏、不读写 H）。
# 说明：只构建/引用 GTBox.Core 与临时测试工程，不构建 App；Electron/焦点/修改器属 App 层，由主代理统一构建验证。
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'RuntimeHostP1.Tests.csproj'
& dotnet run --project $project -v q --nologo
exit $LASTEXITCODE
