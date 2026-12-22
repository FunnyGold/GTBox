#requires -Version 5.1
# Build the isolated TMP CJK dynamic-font POC plugin against the game's Unity netstandard2.1 assemblies.
# Output DLL is written outside the repository (e.g. bastion-font-poc\BepInEx\plugins\GtboxTmpCjkPoc\).
param(
    [Parameter(Mandatory = $true)][string]$BastionDir,
    [Parameter(Mandatory = $true)][string]$OutDll,
    [string]$Project = 'GtboxTmpCjkPoc2.csproj'
)
$ErrorActionPreference = 'Stop'
$proj = Join-Path $PSScriptRoot $Project
$asmName = [IO.Path]::GetFileNameWithoutExtension($Project)
$outDir = Split-Path $OutDll -Parent
if (!(Test-Path $outDir)) { New-Item -ItemType Directory -Force -Path $outDir | Out-Null }
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('gtbox-tmp-poc-' + [Guid]::NewGuid().ToString('N'))
try {
    & dotnet build $proj -c Release --artifacts-path $tmp "-p:BastionDir=$BastionDir" --nologo -v:q
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed exit=$LASTEXITCODE" }
    $dll = Get-ChildItem $tmp -Recurse -Filter ($asmName + '.dll') | Select-Object -First 1
    if ($null -eq $dll) { throw 'built DLL not found' }
    Copy-Item $dll.FullName $OutDll -Force
    Write-Host "built: $OutDll ($((Get-Item $OutDll).Length) bytes)"
}
finally {
    if (Test-Path $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
}
