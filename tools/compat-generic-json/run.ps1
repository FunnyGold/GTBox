#requires -Version 5.1
# wifes_bedroom GenericAdapter JSON tolerance repro: fresh isolated extract, optional isolated apply.
# ASCII-only on purpose: works in Windows PowerShell 5.1 regardless of console code page.
param(
    [string]$Sample = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\new-engines2\games\wifes',
    [string]$Cli = (Join-Path $PSScriptRoot '..\..\src\GTBox.Cli\bin\Debug\net10.0\gtbox-cli.exe'),
    [string]$Root = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\generic-json-tolerance-20261222',
    [switch]$Apply
)
$ErrorActionPreference = 'Stop'
$srcPath = [IO.Path]::GetFullPath($Sample)
$cliPath = [IO.Path]::GetFullPath($Cli)
$rootPath = [IO.Path]::GetFullPath($Root)
if (-not (Test-Path -LiteralPath $srcPath)) { throw "sample missing: $srcPath" }
if (-not (Test-Path -LiteralPath $cliPath)) { throw "Debug CLI missing (build first): $cliPath" }
if (-not (Get-Command python -ErrorAction SilentlyContinue)) { throw 'python is required for this probe' }
$ev = Join-Path $rootPath 'evidence'
foreach ($d in @($rootPath, $ev, (Join-Path $rootPath 'home\AppData\Roaming'), (Join-Path $rootPath 'home\AppData\Local'), (Join-Path $rootPath 'home\Temp'))) {
    [void](New-Item -ItemType Directory -Force -Path $d)
}
$env:APPDATA = Join-Path $rootPath 'home\AppData\Roaming'
$env:LOCALAPPDATA = Join-Path $rootPath 'home\AppData\Local'
$env:TEMP = Join-Path $rootPath 'home\Temp'
$env:TMP = Join-Path $rootPath 'home\Temp'
$env:PYTHONIOENCODING = 'utf-8'
$utf8 = New-Object System.Text.UTF8Encoding($false)
function Save-Lines([string]$path, $lines) {
    [IO.File]::WriteAllLines($path, [string[]]@($lines | ForEach-Object { "$_" }), $utf8)
}
function Get-ProjectPath([string]$dataDir) {
    $pf = Get-ChildItem -LiteralPath (Join-Path $dataDir 'projects') -Filter '*.project.json' | Select-Object -First 1
    if (-not $pf) { throw "project json missing under $dataDir" }
    return $pf.FullName
}
function Invoke-Extract([string]$dataName, [string]$gameDir, [string]$logName) {
    $data = Join-Path $rootPath $dataName
    if (Test-Path -LiteralPath $data) { Remove-Item -LiteralPath $data -Recurse -Force }
    [void](New-Item -ItemType Directory -Force -Path $data)
    $env:GTBOX_DATA_DIR = $data
    $lines = @(& $cliPath --cli extract --game $gameDir 2>&1)
    $rc = $LASTEXITCODE
    Save-Lines (Join-Path $ev $logName) $lines
    $lines | ForEach-Object { Write-Host "$_" }
    if ($rc -ne 0) { throw "extract exit=$rc" }
    $project = Get-Content -LiteralPath (Get-ProjectPath $data) -Raw -Encoding UTF8 | ConvertFrom-Json
    $text = $lines -join "`n"
    $errs = @()
    $groups = @($project.Segments | Group-Object File)
    if ($project.Segments.Count -ne 537) { $errs += "segments=$($project.Segments.Count)" }
    if ($groups.Count -ne 11) { $errs += "files=$($groups.Count)" }
    $pri = @($project.Segments | Where-Object { $_.File -eq 'dialogue/dialogue_priestess.json' }).Count
    $live = @($project.Segments | Where-Object { $_.File -eq 'dialogue/livestream.json' }).Count
    if ($pri -ne 23) { $errs += "priestess=$pri" }
    if ($live -ne 67) { $errs += "livestream=$live" }
    foreach ($noise in @('<3', ':3', '8======D')) {
        if (@($project.Segments | Where-Object { $_.Original -eq $noise }).Count -ne 0) { $errs += "noise leaked: $noise" }
    }
    if ($text -match 'trailing comma') { $errs += 'trailing-comma warning still present' }
    if ($errs.Count -gt 0) { throw ("extract assertions failed: " + ($errs -join '; ')) }
    Write-Host "PASS extract [$dataName]: 537 segments / 11 files (priestess=23, livestream=67, noise absent, no trailing-comma warning)"
}

$watched = @('dialogue/dialogue_priestess.json', 'dialogue/livestream.json')
$before = @{}
foreach ($rel in $watched) { $before[$rel] = (Get-FileHash -LiteralPath (Join-Path $srcPath $rel) -Algorithm SHA256).Hash }

Invoke-Extract 'data-extract' $srcPath 'run-extract.txt'

if ($Apply) {
    $copy = Join-Path $rootPath 'game-apply-copy'
    if (Test-Path -LiteralPath $copy) { Remove-Item -LiteralPath $copy -Recurse -Force }
    Copy-Item -LiteralPath $srcPath -Destination $copy -Recurse
    Invoke-Extract 'data-apply' $copy 'run-apply-extract.txt'
    $pf = Get-ProjectPath (Join-Path $rootPath 'data-apply')
    $probe = Join-Path $PSScriptRoot 'apply_probe.py'
    & python $probe fill $pf
    if ($LASTEXITCODE -ne 0) { throw 'apply_probe fill failed' }
    $applyOut = @(& $cliPath --cli apply --game $copy --no-backup 2>&1)
    $applyRc = $LASTEXITCODE
    Save-Lines (Join-Path $ev 'run-apply.txt') $applyOut
    $applyOut | ForEach-Object { Write-Host "$_" }
    if ($applyRc -ne 0) { throw "apply exit=$applyRc" }
    & python $probe verify $pf $copy $srcPath
    if ($LASTEXITCODE -ne 0) { throw 'apply_probe verify failed' }
}

foreach ($rel in $watched) {
    $after = (Get-FileHash -LiteralPath (Join-Path $srcPath $rel) -Algorithm SHA256).Hash
    if ($after -ne $before[$rel]) { throw "source sample changed: $rel" }
    Write-Host "PASS source unchanged: $rel $($after.ToLowerInvariant())"
}
