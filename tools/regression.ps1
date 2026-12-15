param(
    [string]$Exe = "",
    [int]$Width = 1100,
    [int]$Height = 720
)

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
if ([string]::IsNullOrWhiteSpace($Exe)) {
    $Exe = Join-Path $root "src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe"
}
if (-not (Test-Path -LiteralPath $Exe)) { throw "GTBox.exe not found: $Exe (build Debug first)" }

Write-Host "[1/3] selftest..."
& $Exe --selftest 2>&1 | Out-Null
$selftestExit = $LASTEXITCODE
if ($selftestExit -ne 0) { Write-Host "FAIL selftest exit=$selftestExit"; exit 1 }
Write-Host "PASS selftest exit=0"

Write-Host "[2/3] command palette real-window automation..."
& $Exe --palette-test 2>&1 | Out-Null
$paletteExit = $LASTEXITCODE
$paletteLog = Join-Path (Split-Path $Exe -Parent) "palette-test.log"
$paletteOk = ($paletteExit -eq 0) -and (Test-Path -LiteralPath $paletteLog)
if ($paletteOk) {
    $paletteText = Get-Content -LiteralPath $paletteLog -Raw -Encoding UTF8
    $paletteOk = $paletteText -match "^PASS "
    Write-Host $paletteText.Trim()
}
if (-not $paletteOk) { Write-Host "FAIL palette-test"; exit 1 }
Write-Host "PASS command palette automation"

Write-Host "[3/3] UI layout/binding regression..."
& (Join-Path $PSScriptRoot "ui-regression.ps1") -Exe $Exe -Width $Width -Height $Height
if ($LASTEXITCODE -ne 0) { Write-Host "FAIL ui-regression"; exit 1 }

Write-Host "PASS regression: selftest + palette-test + UI regression ($Width x $Height)"
exit 0
