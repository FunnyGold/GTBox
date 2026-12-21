#requires -Version 5.1
# 把 task-91 隔离运行产生的 7 组回归证据与日志复制到 tools/compat-mz-nw/evidence。
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$dst = Join-Path $PSScriptRoot 'evidence'
$triage = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\triage'
$work = Join-Path $triage 'work-mz-nw-finish'
$map = @(
    @("$triage\mznw-finish\evidence\ntrhunter-f-mznwfinish", 'ntrhunter'),
    @("$triage\mznw-finish\evidence\princess-f-mznwfinish", 'princess'),
    @("$triage\mznw-finish\evidence\pokebreeder-f-mznwfinish", 'pokebreeder'),
    @("$triage\mznw-finish\evidence\abyssal-f-mznwfinish", 'abyssal'),
    @("$triage\evidence\mz-mogitate\f-mznwfinish", 'mogitate'),
    @("$triage\evidence\mv-nursery\f-mznwfinish", 'mv-nursery'),
    @("$triage\evidence\twine-ashfall\f-mznwfinish", 'twine-ashfall')
)
foreach ($m in $map) {
    $t = Join-Path $dst $m[1]
    if (Test-Path -LiteralPath $t) { Remove-Item -LiteralPath $t -Recurse -Force }
    Copy-Item -LiteralPath $m[0] -Destination $t -Recurse -Force
}
$st = Get-ChildItem -LiteralPath "$work\selftest2\data\logs" -Filter 'selftest-*.log' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($st) { Copy-Item -LiteralPath $st.FullName -Destination (Join-Path $dst 'selftest-1411-of-1413.log') -Force }
if (Test-Path -LiteralPath "$work\build.log") { Copy-Item -LiteralPath "$work\build.log" -Destination (Join-Path $dst 'build-debug.log') -Force }
Write-Host "已归档到 $dst"
