param(
    [string]$Configuration = 'Debug',
    [switch]$KeepWork
)
# XUnity GUI install backend isolated offline regression.
# Uses only temp fake Unity games / fake BepInEx outside the repo; real CLI runs only the already-installed or --from local stub paths (no downloads).
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$env:GTBOX_CLI_EXE = Join-Path $root "src\GTBox.Cli\bin\$Configuration\net10.0\gtbox-cli.exe"
$proj = Join-Path $PSScriptRoot 'XUnityGuiTest.csproj'
$results = Join-Path $PSScriptRoot 'results.txt'

Write-Host "[1/3] build App/CLI ($Configuration)..."
dotnet build (Join-Path $root 'src\GTBox.App\GTBox.App.csproj') -c $Configuration --no-restore -v q -nologo | Out-Host
if ($LASTEXITCODE -ne 0) { throw "GTBox.App build failed (exit $LASTEXITCODE)" }
dotnet build (Join-Path $root 'src\GTBox.Cli\GTBox.Cli.csproj') -c $Configuration --no-restore -v q -nologo | Out-Host
if ($LASTEXITCODE -ne 0) { throw "GTBox.Cli build failed (exit $LASTEXITCODE)" }

Write-Host "[2/3] build isolated harness..."
dotnet build $proj -c $Configuration -v q -nologo | Out-Host
if ($LASTEXITCODE -ne 0) { throw "XUnityGuiTest build failed (exit $LASTEXITCODE)" }

$exe = Join-Path $PSScriptRoot "bin\$Configuration\net10.0-windows10.0.19041.0\XUnityGuiTest.exe"
Write-Host "[3/3] run regression: $exe"
$extra = @()
if ($KeepWork) { $extra += '--keep' }
& $exe --results $results @extra
$code = $LASTEXITCODE
Write-Host "harness exit=$code ; results=$results"
exit $code
