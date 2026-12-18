[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('locate', 'locate-names', 'roundtrip', 'roundtrip-auto', 'roundtrip-names', 'hook-qpc', 'hook-qpc-offset', 'e2e-sana', 'e2e-sana-names', 'save-values')]
    [string]$Action,
    [Alias('Pid')]
    [int]$TargetPid = 0,
    [string]$GameRoot = 'E:\Other\Game\F95Zon\完结\My_Girlfriend_Advanced_to_the_Dancer_Class_and_She_Buffs_Everybody\Sana_v.1.2_Windows',
    [string]$Address = '',
    [int]$Gold = 0,
    [int]$NewGold = 0,
    [int]$Steps = 0,
    [int]$Slot = 24,
    [uint32]$Offset = 250000,
    [string]$Module = 'nw.dll'
)

# P2-5 B experimental CLI (default-off; not called by GTBox main process).
# Always emits one JSON document; exit 0 on success / 1 on failure.
$ErrorActionPreference = 'Stop'
$experimental = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$probe = (Resolve-Path (Join-Path $experimental 'NativeReadOnlyProbe\bin\Debug\net10.0-windows\NativeReadOnlyProbe.exe')).Path
$inj = (Resolve-Path (Join-Path $experimental 'NativeAgent\NativeAgentInjector\bin\Debug\net10.0-windows\NativeAgentInjector.exe')).Path
$dll = (Resolve-Path (Join-Path $experimental 'NativeAgent\bin\GTBoxAgent32.dll')).Path
$e2e = Join-Path $PSScriptRoot 'Test-SanaEndToEnd.ps1'
$gtboxCli = Join-Path (Split-Path $experimental -Parent) 'src\GTBox.Cli\bin\Debug\net10.0\gtbox-cli.exe'

function Read-SaveValues([string]$root, [int]$slot) {
    $savePath = Join-Path $root ("www\save\file{0}.rpgsave" -f $slot)
    if (-not (Test-Path -LiteralPath $savePath)) { throw ("save file not found: " + $savePath) }
    if (-not (Test-Path -LiteralPath $gtboxCli)) { throw ("gtbox-cli not found: " + $gtboxCli) }
    $raw = & $gtboxCli lz --b64file $savePath 2>&1
    if ($LASTEXITCODE -ne 0) { throw ("gtbox-cli lz failed exit " + $LASTEXITCODE) }
    $j = (($raw | ForEach-Object { "$_" }) -join "`n") | ConvertFrom-Json
    return @{ gold = [int]$j.party._gold; steps = [int]$j.party._steps; mapId = [int]$j.map._mapId; saveCount = [int]$j.system._saveCount; savePath = $savePath }
}

$result = [ordered]@{
    action = $Action
    success = $false
    exitCode = -1
    pid = $TargetPid
    output = @()
}

try {
    if ($Action -eq 'save-values') {
        $vals = Read-SaveValues $GameRoot $Slot
        $result.success = $true
        $result.exitCode = 0
        $result.slot = $Slot
        $result.savePath = $vals.savePath
        $result.gold = $vals.gold
        $result.steps = $vals.steps
        $result.mapId = $vals.mapId
        $result.saveCount = $vals.saveCount
    }
    elseif (($Action -in @('locate', 'locate-names') -and ($Gold -le 0 -or $Steps -le 0)) -or ($Action -in @('roundtrip', 'roundtrip-auto', 'roundtrip-names') -and ($Gold -le 0 -or $Steps -le 0 -or $NewGold -le 0))) {
        $vals = Read-SaveValues $GameRoot $Slot
        if ($Gold -le 0) { $Gold = $vals.gold }
        if ($Steps -le 0) { $Steps = $vals.steps }
        if ($NewGold -le 0) { $NewGold = $Gold + 1 }
    }

    switch ($Action) {
        'locate' {
            if ($TargetPid -le 0) { throw 'locate requires -Pid <rendererPid>' }
            $out = & $probe $TargetPid --locate-pair $Gold $Steps --no-modules 2>&1
            $code = $LASTEXITCODE
            $result.exitCode = $code
            $result.output = @($out | ForEach-Object { "$_" })
            $line = ($out | Where-Object { "$_" -match '^LocatePair=' } | Select-Object -Last 1)
            if ($code -eq 0 -and "$line" -match '^LocatePair=OK GoldAddress=0x([0-9A-Fa-f]+) StepsAddress=0x([0-9A-Fa-f]+)') {
                $result.success = $true
                $result.goldAddress = '0x' + $Matches[1]
                $result.stepsAddress = '0x' + $Matches[2]
            }
        }
        'locate-names' {
            if ($TargetPid -le 0) { throw 'locate-names requires -Pid <rendererPid>' }
            $out = & $probe $TargetPid --locate-names _gold _steps --no-modules 2>&1
            $code = $LASTEXITCODE
            $result.exitCode = $code
            $result.output = @($out | ForEach-Object { "$_" })
            $line = ($out | Where-Object { "$_" -match '^LocateNames=' } | Select-Object -Last 1)
            if ($code -eq 0 -and "$line" -match '^LocateNames=OK GoldAddress=0x([0-9A-Fa-f]+) StepsAddress=0x([0-9A-Fa-f]+)') {
                $result.success = $true
                $result.goldAddress = '0x' + $Matches[1]
                $result.stepsAddress = '0x' + $Matches[2]
            }
        }
        'roundtrip' {
            if ($TargetPid -le 0 -or -not $Address) { throw 'roundtrip requires -Pid <rendererPid> -Address 0x...' }
            $out = & $inj roundtrip-smi32 $TargetPid $dll $Address $Gold $NewGold 2>&1
            $code = $LASTEXITCODE
            $result.exitCode = $code
            $result.output = @($out | ForEach-Object { "$_" })
            $text = $out -join "`n"
            $result.success = ($code -eq 0 -and $text -match 'AgentWriteUndoBody=OK' -and $text -match 'AgentStillLoaded=False' -and $text -match 'AgentLifecycle=LOADED_CALLED_UNLOADED')
            $result.address = $Address
            $result.gold = $Gold
            $result.newGold = $NewGold
        }
        'roundtrip-auto' {
            if ($TargetPid -le 0) { throw 'roundtrip-auto requires -Pid <rendererPid>' }
            # Always re-resolve via runtime scan first: avoids stale GC/reload addresses.
            $locOut = & $probe $TargetPid --locate-pair $Gold $Steps --no-modules 2>&1
            $locCode = $LASTEXITCODE
            $locText = $locOut -join "`n"
            if ($locCode -ne 0 -or $locText -notmatch 'LocatePair=OK GoldAddress=0x([0-9A-Fa-f]+) StepsAddress=0x([0-9A-Fa-f]+)') {
                $result.exitCode = $locCode
                $result.output = @($locOut | ForEach-Object { "locate| $_" })
                throw 'automatic locate failed; refusing stale-address write'
            }
            $addr = '0x' + $Matches[1]
            $stepsAddr = '0x' + $Matches[2]
            $result.goldAddress = $addr
            $result.stepsAddress = $stepsAddr
            $rtOut = & $inj roundtrip-smi32 $TargetPid $dll $addr $Gold $NewGold 2>&1
            $rtCode = $LASTEXITCODE
            $result.exitCode = $rtCode
            $result.output = @($locOut | ForEach-Object { "locate| $_" }) + @($rtOut | ForEach-Object { "agent| $_" })
            $rtText = $rtOut -join "`n"
            $result.success = ($rtCode -eq 0 -and $rtText -match 'AgentWriteUndoBody=OK' -and $rtText -match 'AgentStillLoaded=False' -and $rtText -match 'AgentLifecycle=LOADED_CALLED_UNLOADED')
            $result.address = $addr
            $result.gold = $Gold
            $result.newGold = $NewGold
        }
        'roundtrip-names' {
            if ($TargetPid -le 0) { throw 'roundtrip-names requires -Pid <rendererPid>' }
            $locOut = & $probe $TargetPid --locate-names _gold _steps --no-modules 2>&1
            $locCode = $LASTEXITCODE
            $locText = $locOut -join "`n"
            if ($locCode -ne 0 -or $locText -notmatch 'LocateNames=OK GoldAddress=0x([0-9A-Fa-f]+) StepsAddress=0x([0-9A-Fa-f]+)') {
                $result.exitCode = $locCode
                $result.output = @($locOut | ForEach-Object { "locate-names| $_" })
                throw 'name-anchor locate failed; refusing stale-address write'
            }
            $addr = '0x' + $Matches[1]
            $stepsAddr = '0x' + $Matches[2]
            $result.goldAddress = $addr
            $result.stepsAddress = $stepsAddr
            $rtOut = & $inj roundtrip-smi32 $TargetPid $dll $addr $Gold $NewGold 2>&1
            $rtCode = $LASTEXITCODE
            $result.exitCode = $rtCode
            $result.output = @($locOut | ForEach-Object { "locate-names| $_" }) + @($rtOut | ForEach-Object { "agent| $_" })
            $rtText = $rtOut -join "`n"
            $result.success = ($rtCode -eq 0 -and $rtText -match 'AgentWriteUndoBody=OK' -and $rtText -match 'AgentStillLoaded=False' -and $rtText -match 'AgentLifecycle=LOADED_CALLED_UNLOADED')
            $result.address = $addr
            $result.gold = $Gold
            $result.newGold = $NewGold
        }
        'hook-qpc' {
            if ($TargetPid -le 0) { throw 'hook-qpc requires -Pid <rendererPid>' }
            $out = & $inj hook-qpc $TargetPid $dll $Module 2>&1
            $code = $LASTEXITCODE
            $result.exitCode = $code
            $result.output = @($out | ForEach-Object { "$_" })
            $text = $out -join "`n"
            $result.success = ($code -eq 0 -and $text -match 'HookCountIncreasing=True' -and $text -match 'MatchesOriginal=True' -and $text -match 'AgentStillLoaded=False')
            $result.module = $Module
        }
        'hook-qpc-offset' {
            if ($TargetPid -le 0) { throw 'hook-qpc-offset requires -Pid <rendererPid>' }
            $out = & $inj hook-qpc-offset $TargetPid $dll $Module $Offset 2>&1
            $code = $LASTEXITCODE
            $result.exitCode = $code
            $result.output = @($out | ForEach-Object { "$_" })
            $text = $out -join "`n"
            $result.success = ($code -eq 0 -and $text -match 'QpcReturnValueModifiedObserved=True' -and $text -match 'MatchesOriginal=True' -and $text -match 'AgentStillLoaded=False')
            $result.module = $Module
            $result.offsetTicks = $Offset
            $m = [regex]::Match($text, 'QpcBehaviorStats ModifiedCalls=(\d+) AppliedOffsetTicks=(\d+)')
            if ($m.Success) {
                $result.modifiedCalls = [int]$m.Groups[1].Value
                $result.appliedOffsetTicks = [int]$m.Groups[2].Value
            }
        }
        'e2e-sana' {
            $out = & powershell -NoProfile -ExecutionPolicy Bypass -File $e2e 2>&1
            $code = $LASTEXITCODE
            $result.exitCode = $code
            $result.output = @($out | ForEach-Object { "$_" })
            $text = $out -join "`n"
            $result.success = ($code -eq 0 -and $text -match 'E2E_RESULT=PASS')
        }
        'e2e-sana-names' {
            $out = & powershell -NoProfile -ExecutionPolicy Bypass -File $e2e -UseNameAnchor 2>&1
            $code = $LASTEXITCODE
            $result.exitCode = $code
            $result.output = @($out | ForEach-Object { "$_" })
            $text = $out -join "`n"
            $result.success = ($code -eq 0 -and $text -match 'E2E_RESULT=PASS')
        }
    }
}
catch {
    $result.error = $_.Exception.Message
}
$result | ConvertTo-Json -Depth 5
if ($result.success) { exit 0 }
exit 1
