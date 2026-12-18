param(
    [string]$Node = "",
    [switch]$WithHostCompileCheck
)
# P0-3 regression entry: Node runs the real injected JS against mocks; C# receipt self-test runs standalone.
# Optional: type-compile check of the changed RuntimeHostWindow source (does NOT build the App project).
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
if (-not $Node) {
    $cmd = Get-Command node -ErrorAction SilentlyContinue
    if ($cmd) { $Node = $cmd.Source }
}
if (-not $Node) {
    $fallback = 'C:\Users\Administrator\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\node\bin\node.exe'
    if (Test-Path $fallback) { $Node = $fallback }
}
if (-not $Node -or -not (Test-Path $Node)) { throw 'node.exe not found; pass -Node <path>.' }

& $Node (Join-Path $here 'run-injection-js-tests.mjs')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

dotnet run --project (Join-Path $here 'RuntimeInjectionP0.Tests.csproj') -v q --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

if ($WithHostCompileCheck) {
    dotnet build (Join-Path $here 'host-compile-check\HostCompileCheck.csproj') -v q --nologo
    exit $LASTEXITCODE
}
exit 0
