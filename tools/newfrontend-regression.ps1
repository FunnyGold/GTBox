param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
Write-Host '[1/2] build GTBox.App (Debug)...'
& dotnet build (Join-Path $root 'src\GTBox.App\GTBox.App.csproj') -c Debug -t:Build --nologo | Out-Host
if ($LASTEXITCODE -ne 0) { Write-Host 'FAIL build'; exit 1 }

$exe = Join-Path $root 'src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe'
$log = Join-Path (Split-Path $exe) 'uidump-new.log'
if (-not (Test-Path $exe)) { Write-Host "FAIL executable missing: $exe"; exit 1 }

Write-Host '[2/2] --uidump-new for the 5 new-frontend pages...'
$failed = $false
foreach ($page in 0..4) {
    $env:GTBOX_NEWFRONT_PAGE = "$page"
    Remove-Item Env:GTBOX_NEWFRONT_GLOSSARY_TAB -ErrorAction SilentlyContinue
    Remove-Item Env:GTBOX_NEWFRONT_SETTINGS_SECTION -ErrorAction SilentlyContinue
    if (Test-Path $log) { Remove-Item $log -Force }
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $exe
    $psi.Arguments = '--uidump-new'
    $psi.UseShellExecute = $false
    $proc = [System.Diagnostics.Process]::Start($psi)
    if (-not $proc.WaitForExit(60000)) {
        try { $proc.Kill() } catch { }
        Write-Host "page=$page FAIL timeout"
        $failed = $true
        continue
    }
    if (-not (Test-Path $log)) {
        Write-Host "page=$page FAIL no uidump-new.log (exit=$($proc.ExitCode))"
        $failed = $true
        continue
    }
    $text = Get-Content $log -Raw -Encoding UTF8
    $bind = ([regex]::Matches($text, 'BIND')).Count
    $hasRoot = $text.Contains('ConstructivistShellWindow#Root')
    if ($proc.ExitCode -ne 0 -or $bind -ne 0 -or -not $hasRoot) {
        Write-Host "page=$page FAIL exit=$($proc.ExitCode) BIND=$bind root=$hasRoot"
        $failed = $true
    } else {
        Write-Host "page=$page PASS exit=0 BIND=0 chars=$($text.Length)"
    }
}
if ($failed) { Write-Host 'FAIL new-frontend regression'; exit 1 }
Write-Host 'PASS new-frontend regression: 5 pages, BIND=0'
exit 0
