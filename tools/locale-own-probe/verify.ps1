# GTBox own-locale automated verification (ASCII only, Windows PowerShell 5.1 compatible).
# Builds the isolated CoreHost and three probe families OUTSIDE the repository, runs all six targets
# through OwnLocaleLauncher.Launch, and validates the in-process receipt values.
# Usage:
#   powershell -ExecutionPolicy Bypass -File tools\locale-own-probe\verify.ps1 [-EvidenceDir <dir>]
param(
    [string]$EvidenceDir = ''
)
$ErrorActionPreference = 'Continue'
$probeDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$repo = Split-Path -Parent (Split-Path -Parent $probeDir)
$hooks = Join-Path $repo 'native\locale\bin'
$work = Join-Path $env:TEMP 'gtbox-locale-verify'
Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
$hostArt = Join-Path $work 'host-artifacts'
$hostProj = Join-Path $probeDir 'CoreHost\CoreHost.csproj'
$runRoot = Join-Path $work 'run'
New-Item -ItemType Directory -Force $runRoot | Out-Null

Write-Host '== build CoreHost (links GTBox.Core Launching\OwnLocale*.cs)'
& dotnet build $hostProj -c Release --artifacts-path $hostArt --no-incremental *> (Join-Path $work 'host-build.log')
if ($LASTEXITCODE -ne 0) { Get-Content (Join-Path $work 'host-build.log') -Tail 15; throw 'CoreHost build failed' }
$hostExe = Join-Path $hostArt 'bin\CoreHost\release\LocaleCoreHost.exe'

# .NET Framework probes via inbox csc (x64 and x86)
$fxDir = Join-Path $runRoot 'fx'
New-Item -ItemType Directory -Force $fxDir | Out-Null
$fxSrc = Join-Path $probeDir 'dotnetfx\Probe.cs'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /platform:x64 /optimize+ /out:"$fxDir\FxProbe64.exe" $fxSrc | Out-Null
& 'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe' /nologo /platform:x86 /optimize+ /out:"$fxDir\FxProbe32.exe" $fxSrc | Out-Null
if (-not (Test-Path "$fxDir\FxProbe64.exe") -or -not (Test-Path "$fxDir\FxProbe32.exe")) { throw 'csc compile of .NET Framework probes failed' }

# .NET 8 probes via dotnet publish (framework-dependent apphost, x64 and x86)
$net8Src = Join-Path $probeDir 'net8\Probe.csproj'
foreach ($rid in 'win-x64', 'win-x86') {
    $art = Join-Path $work "net8-$rid"
    & dotnet publish $net8Src -c Release -r $rid --self-contained false --artifacts-path $art *> (Join-Path $work "net8-$rid.log")
    if ($LASTEXITCODE -ne 0) { Get-Content (Join-Path $work "net8-$rid.log") -Tail 12; throw "dotnet publish $rid failed" }
}
$net8x64 = Join-Path $work 'net8-win-x64\publish\Probe\release_win-x64'
$net8x86 = Join-Path $work 'net8-win-x86\publish\Probe\release_win-x86'

$targets = @(
    @{ name = 'native-x64';    exe = (Join-Path $hooks 'x64\gtbox_locale_probe.exe'); dir = (Join-Path $runRoot 'native-x64'); expect = 'getAcp=932' },
    @{ name = 'native-x86';    exe = (Join-Path $hooks 'x86\gtbox_locale_probe.exe'); dir = (Join-Path $runRoot 'native-x86'); expect = 'getAcp=932' },
    @{ name = 'netfx48-x64';   exe = (Join-Path $fxDir 'FxProbe64.exe');              dir = (Join-Path $fxDir 'x64');        expect = 'currentCulture=ja-JP' },
    @{ name = 'netfx48-x86';   exe = (Join-Path $fxDir 'FxProbe32.exe');              dir = (Join-Path $fxDir 'x86');        expect = 'currentCulture=ja-JP' },
    @{ name = 'net8-x64';      exe = (Join-Path $net8x64 'Net8Probe.exe');            dir = $net8x64;                         expect = 'currentCulture=ja-JP' },
    @{ name = 'net8-x86';      exe = (Join-Path $net8x86 'Net8Probe.exe');            dir = $net8x86;                         expect = 'currentCulture=ja-JP' }
)

$rows = @()
foreach ($t in $targets) {
    $dir = $t.dir
    New-Item -ItemType Directory -Force $dir | Out-Null
    if ($t.name -like 'netfx48-*') { Copy-Item $t.exe (Join-Path $dir ([IO.Path]::GetFileName($t.exe))) -Force }
    $receiptDir = Join-Path $dir 'receipts'
    Remove-Item -Recurse -Force $receiptDir -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force $receiptDir | Out-Null
    $out = Join-Path $dir 'host.txt'
    $exe = if ($t.name -like 'netfx48-*') { Join-Path $dir ([IO.Path]::GetFileName($t.exe)) } else { $t.exe }
    cmd /c "cd /d `"$dir`" && `"$hostExe`" run --hooks `"$hooks`" --receipt-dir `"$receiptDir`" --workdir `"$dir`" --timeout 25 -- `"$exe`" > `"$out`" 2>&1"
    $exit = $LASTEXITCODE
    # CoreHost returns as soon as the receipt is validated; the target keeps printing to the shared
    # redirected file. Wait until the probe prints its end marker (or timeout) before reading it.
    $txt = ""
    for ($w = 0; $w -lt 100; $w++) {
        $txt = Get-Content $out -Raw -Encoding UTF8 -ErrorAction SilentlyContinue
        if ($txt -match "== probe end ==") { break }
        Start-Sleep -Milliseconds 100
    }
    $receipt = Get-ChildItem $receiptDir -Filter 'receipt-*.json' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime | Select-Object -Last 1
    $acp = $null; $lcid = $null; $tz = $null; $hookCount = $null; $procId = $null
    if ($receipt) {
        try {
            $j = Get-Content $receipt.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
            $acp = $j.getAcp; $lcid = $j.getUserDefaultLCID; $tz = $j.tzBias; $hookCount = $j.hookCount; $procId = $j.pid
        } catch { }
    }
    $ok = ($exit -eq 0) -and ($txt -match 'success=True') -and ($txt -match 'stage=ok') -and ($txt -match [regex]::Escape($t.expect)) -and ($acp -eq 932) -and ($lcid -eq 1041) -and ($tz -eq -540) -and ($hookCount -gt 0)
    $rows += [pscustomobject]@{ target = $t.name; pass = $ok; exit = $exit; acp = $acp; lcid = ("0x{0:x4}" -f [int]$lcid); tzBias = $tz; hooks = $hookCount; procId = $procId; expectFound = ($txt -match [regex]::Escape($t.expect)) }
    if ($EvidenceDir) {
        New-Item -ItemType Directory -Force $EvidenceDir | Out-Null
        Copy-Item $out (Join-Path $EvidenceDir ("final-" + $t.name + "-host.txt")) -Force
        if ($receipt) { Copy-Item $receipt.FullName (Join-Path $EvidenceDir ("final-" + $t.name + "-receipt.json")) -Force }
    }
}

''
'=== SUMMARY ==='
$rows | Format-Table -AutoSize | Out-String -Width 200 | Write-Host
$failed = @($rows | Where-Object { -not $_.pass })
if ($failed.Count -gt 0) { Write-Host ("FAILED targets: " + (($failed | ForEach-Object { $_.target }) -join ', ')); exit 1 }
Write-Host 'ALL 6 TARGETS PASSED'
exit 0
