# 运行 F25 3005 条截断 / F07 回退 tokens UI 格式化 / F23 强制超时 detach 验证 harness。
# 仅 Release 构建；隔离临时目录；不联网、不读写真实数据/Key、不启动真实 WPF 窗口。
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = (Resolve-Path (Join-Path $here '..\..\..')).Path
Set-Location $root
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
dotnet run --project (Join-Path $here 'F25LargeVerify.csproj') -c Release -- $here 2>&1 | Tee-Object -FilePath (Join-Path $here 'results.txt')
exit $LASTEXITCODE
