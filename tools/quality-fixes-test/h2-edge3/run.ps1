param(
    [string]$Node = 'C:\Users\Administrator\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\node\bin\node.exe'
)
$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false) } catch { }
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$env:GTBOX_NODE = $Node
$evidence = Join-Path $PSScriptRoot 'evidence'
if (Test-Path -LiteralPath $evidence) { Remove-Item -LiteralPath $evidence -Recurse -Force }
New-Item -ItemType Directory -Path $evidence -Force | Out-Null
$stdout = Join-Path $PSScriptRoot 'results.stdout.tmp'
$stderr = Join-Path $PSScriptRoot 'results.stderr.tmp'
$results = Join-Path $PSScriptRoot 'results.txt'
Push-Location $repo
try {
    # Release console harness; Core reference only writes ignored bin/obj. No Debug rebuild, no real GUI launch.
    $arguments = @('run', '-c', 'Release', '--project', 'tools\quality-fixes-test\h2-edge3\H2Edge3Test.csproj', '--', $evidence)
    $p = Start-Process -FilePath 'dotnet' -ArgumentList $arguments -WorkingDirectory $repo -RedirectStandardOutput $stdout -RedirectStandardError $stderr -NoNewWindow -Wait -PassThru
    $outText = [System.IO.File]::ReadAllText($stdout, [System.Text.UTF8Encoding]::new($false))
    $errText = [System.IO.File]::ReadAllText($stderr, [System.Text.UTF8Encoding]::new($false))
    [System.IO.File]::WriteAllText($results, $outText + $errText, [System.Text.UTF8Encoding]::new($false))
    Write-Output $outText
    if ($errText.Length -gt 0) { [Console]::Error.WriteLine($errText) }
    exit $p.ExitCode
} finally {
    Remove-Item -LiteralPath $stdout, $stderr -Force -ErrorAction SilentlyContinue
    Pop-Location
}
