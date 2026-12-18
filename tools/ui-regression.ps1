param(
    [string]$Exe = "",
    [int]$Width = 1100,
    [int]$Height = 720,
    [int[]]$Pages = @(0, 1, 2, 3, 4)
)

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
if ([string]::IsNullOrWhiteSpace($Exe)) {
    $Exe = Join-Path $root "src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe"
}
if (-not (Test-Path -LiteralPath $Exe)) { throw "GTBox.exe not found: $Exe (build Debug first)" }

$log = Join-Path (Split-Path $Exe -Parent) "uidump.log"
$failed = @()
foreach ($p in $Pages) {
    if (Test-Path -LiteralPath $log) { Remove-Item -LiteralPath $log -Force }
    & $Exe --uidump "--page=$p" "--width=$Width" "--height=$Height" 2>&1 | Out-Null
    if (-not (Test-Path -LiteralPath $log)) { $failed += "page=${p}: uidump.log not generated"; continue }
    $text = Get-Content -LiteralPath $log -Raw -Encoding UTF8
    $first = ($text -split "`r?`n" | Where-Object { $_ -match '^\u7a97\u53e3' } | Select-Object -First 1)
    $expected = "${Width}x${Height}"
    $bindCount = ([regex]::Matches($text, "BIND")).Count
    if ($first -notmatch [regex]::Escape($expected)) { $failed += "page=${p}: window size is not $expected ($first)" }
    if ($bindCount -gt 0) { $failed += "page=${p}: $bindCount BIND errors" }
    Write-Host ("page={0}  {1}  BIND={2}" -f $p, $first, $bindCount)
}
if ($failed.Count -gt 0) {
    $failed | ForEach-Object { Write-Host "FAIL $_" }
    exit 1
}
Write-Host ("PASS UI regression: {0} pages, {1}x{2}, no BIND" -f $Pages.Count, $Width, $Height)
exit 0
