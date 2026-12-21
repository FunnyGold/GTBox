#requires -Version 5.1
# Archive selected MZ black-screen before/after/regression evidence from the isolated triage root.
$ErrorActionPreference = 'Stop'
$Triage = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\triage'
$EvidenceRoot = Join-Path $Triage 'evidence'
$Destination = Join-Path $PSScriptRoot 'evidence'
[void](New-Item -ItemType Directory -Force -Path $Destination)

$Groups = @(
    @{ Source = 'mz-mogitate\mzdiag-baseline1'; Target = 'before-release-trace'; Files = @('03-host.png', '03-host.ocr.txt', '03-host.uia.json', '03-running-snapshot.json', 'result.json', 'timeline.txt', 'autotest.png.live') },
    @{ Source = 'mz-mogitate\mzdiag-debug3'; Target = 'before-debug-diagnostic'; Files = @('03-host.png', '03-host.ocr.txt', '03-running-snapshot.json', 'result.json', 'timeline.txt', 'autotest.png.live') },
    @{ Source = 'mz-mogitate\mzdiag-fix1'; Target = 'after-debug-diagnostic'; Files = @('03-host.png', '03-host.ocr.txt', '03-running-snapshot.json', 'result.json', 'timeline.txt', 'autotest.png.live') },
    @{ Source = 'mz-mogitate\mzfix-final1'; Target = 'after-final'; Files = @('03-host.png', '03-host.ocr.txt', '03-host.uia.json', '03-running-snapshot.json', '05-after-close.png', 'result.json', 'timeline.txt') },
    @{ Source = 'mv-nursery\mzfix-regress-mv'; Target = 'regression-mv'; Files = @('03-host.png', '03-host.ocr.txt', 'result.json', 'timeline.txt') },
    @{ Source = 'twine-ashfall\mzfix-regress-twine'; Target = 'regression-twine'; Files = @('03-host.png', '03-host.ocr.txt', 'result.json', 'timeline.txt') }
)
foreach ($group in $Groups) {
    $sourceDir = Join-Path $EvidenceRoot $group.Source
    $targetDir = Join-Path $Destination $group.Target
    [void](New-Item -ItemType Directory -Force -Path $targetDir)
    foreach ($file in $group.Files) {
        $source = Join-Path $sourceDir $file
        if (Test-Path -LiteralPath $source) { Copy-Item -LiteralPath $source -Destination (Join-Path $targetDir $file) -Force }
        else { Write-Warning "missing: $source" }
    }
}
$Selftest = Get-ChildItem -LiteralPath (Join-Path $Triage 'data\mz-selftest-final\logs') -Filter 'selftest-*.log' |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($Selftest) { Copy-Item -LiteralPath $Selftest.FullName -Destination (Join-Path $Destination 'selftest-1401.log') -Force }
Write-Host "Evidence archived to $Destination"
