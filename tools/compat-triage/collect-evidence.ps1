#requires -Version 5.1
# 把隔离 triage 证据复制进仓库 docs\evidence\game-compat-triage\（只写仓库证据目录）。
$ErrorActionPreference = 'Stop'
$src = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\evidence'
$dst = 'E:\Downloads\DeepSeek\GTBox\docs\evidence\game-compat-triage'
if (-not (Test-Path -LiteralPath $src)) { throw "缺少隔离证据目录：$src" }
if (Test-Path -LiteralPath $dst) { Remove-Item -LiteralPath $dst -Recurse -Force }
[void](New-Item -ItemType Directory -Force -Path $dst)
robocopy $src $dst /E /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
if ($LASTEXITCODE -ge 8) { throw "robocopy 失败 rc=$LASTEXITCODE" }
# 证据同时带上样本映射（含隔离路径与源路径），便于复测
Copy-Item -LiteralPath 'E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\samples.json' -Destination (Join-Path $dst 'samples.json') -Force
# 证据目录不应出现任何凭据/密钥文件；若工具临时留下 .key 等，复制后立刻剔除。
$keyDir = Join-Path $dst '.key'
if (Test-Path -LiteralPath $keyDir) { Remove-Item -LiteralPath $keyDir -Recurse -Force }
Get-ChildItem -LiteralPath $dst -Recurse -Force -File -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -match '^\.?key$|\.key$|secret|credential' } |
    ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force }
Write-Output ("证据已复制：{0} 个文件，{1:N1} MB → {2}" -f (Get-ChildItem $dst -Recurse -File).Count, ((Get-ChildItem $dst -Recurse -File | Measure-Object Length -Sum).Sum / 1MB), $dst)
