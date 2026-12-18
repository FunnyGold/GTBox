param(
    [string]$GameRoot = 'E:\Other\Game\F95Zon\完结\My_Girlfriend_Advanced_to_the_Dancer_Class_and_She_Buffs_Everybody\Sana_v.1.2_Windows',
    [int]$Gold = 78701,
    [int]$NewGold = 78702,
    [int]$Steps = 44805,
    [switch]$UseNameAnchor
)

# P2-5 B single-command E2E smoke:
# launch Sana -> load slot24 -> locate gold/steps -> agent read/write/undo -> IAT QPC hook -> restore/unload -> close.
$ErrorActionPreference = 'Stop'
$exe = Join-Path $GameRoot 'Game.exe'
$dll = (Resolve-Path (Join-Path $PSScriptRoot '..\bin\GTBoxAgent32.dll')).Path
$probe = (Resolve-Path (Join-Path $PSScriptRoot '..\..\NativeReadOnlyProbe\bin\Debug\net10.0-windows\NativeReadOnlyProbe.exe')).Path
$inj = (Resolve-Path (Join-Path $PSScriptRoot '..\NativeAgentInjector\bin\Debug\net10.0-windows\NativeAgentInjector.exe')).Path
$save = Join-Path $GameRoot 'www\save'
$hashBefore = (Get-FileHash -LiteralPath (Join-Path $save 'file24.rpgsave') -Algorithm SHA256).Hash
$globalBefore = (Get-FileHash -LiteralPath (Join-Path $save 'global.rpgsave') -Algorithm SHA256).Hash

Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class SanaE2EInput {
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);
    [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
}
"@

function Set-SanaForeground([IntPtr]$hwnd) {
    for ($i = 0; $i -lt 12; $i++) {
        $fg = [SanaE2EInput]::GetForegroundWindow()
        if ($fg -eq $hwnd) { return $true }
        [uint32]$fgPid = 0
        $fgThread = [SanaE2EInput]::GetWindowThreadProcessId($fg, [ref]$fgPid)
        $curThread = [SanaE2EInput]::GetCurrentThreadId()
        [SanaE2EInput]::AttachThreadInput($curThread, $fgThread, $true) | Out-Null
        [SanaE2EInput]::ShowWindow($hwnd, 9) | Out-Null
        [SanaE2EInput]::BringWindowToTop($hwnd) | Out-Null
        [SanaE2EInput]::SetForegroundWindow($hwnd) | Out-Null
        [SanaE2EInput]::AttachThreadInput($curThread, $fgThread, $false) | Out-Null
        Start-Sleep -Milliseconds 250
    }
    return ([SanaE2EInput]::GetForegroundWindow() -eq $hwnd)
}

function Send-Enter {
    [SanaE2EInput]::keybd_event(0x0D, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 80
    [SanaE2EInput]::keybd_event(0x0D, 0, 2, [UIntPtr]::Zero)
}

$main = $null
$passed = $false
try {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $exe
    $psi.WorkingDirectory = $GameRoot
    $psi.UseShellExecute = $false
    $main = [System.Diagnostics.Process]::Start($psi)
    Start-Sleep -Seconds 10
    $main.Refresh()
    if ($main.MainWindowHandle -eq [IntPtr]::Zero) { throw 'main window not ready' }
    if (-not (Set-SanaForeground $main.MainWindowHandle)) { throw 'SetForegroundWindow failed: game window is not foreground' }
    Start-Sleep -Milliseconds 350
    Send-Enter; Start-Sleep -Milliseconds 1000
    Send-Enter; Start-Sleep -Milliseconds 900
    Send-Enter; Start-Sleep -Seconds 6

    $renderer = $null
    for ($try = 0; $try -lt 15 -and -not $renderer; $try++) {
        $renderer = Get-CimInstance Win32_Process -Filter "Name='Game.exe'" |
            Where-Object { $_.ParentProcessId -eq $main.Id -and $_.CommandLine -match '--type=renderer' } |
            Select-Object -First 1
        if (-not $renderer) { Start-Sleep -Seconds 1 }
    }
    if (-not $renderer) { throw 'renderer not found' }
    $rpid = [int]$renderer.ProcessId
    Write-Output ("E2E mainPid={0} rendererPid={1} window={2} foreground={3}" -f $main.Id, $rpid, $main.MainWindowTitle, ([SanaE2EInput]::GetForegroundWindow() -eq $main.MainWindowHandle))

    # The save may still be loading after the automated Enter sequence. Poll locate for up to ~16s.
    $loc = $null
    $locLine = $null
    if ($UseNameAnchor) {
        Write-Output 'E2E locator=name-anchor(_gold/_steps internalized strings)'
        for ($attempt = 1; $attempt -le 8; $attempt++) {
            $loc = & $probe $rpid --locate-names _gold _steps --no-modules 2>&1
            $locLine = ($loc | Where-Object { "$_" -match '^LocateNames=' } | Select-Object -Last 1)
            if ($LASTEXITCODE -eq 0 -and "$locLine" -match '^LocateNames=OK') { break }
            Write-Output ("E2E locate-names-retry[{0}]={1}" -f $attempt, $locLine)
            Start-Sleep -Seconds 2
        }
        if ($LASTEXITCODE -ne 0) { throw "locate-names probe exit $LASTEXITCODE" }
        ($loc | Where-Object { "$_" -match '^NameFieldCandidates' } | ForEach-Object { Write-Output ("E2E locate-candidates: {0}" -f $_) })
        ($loc | Where-Object { "$_" -match '^NameFieldCandidate' } | ForEach-Object { Write-Output ("E2E locate-field: {0}" -f $_) })
        Write-Output ("E2E locate: {0}" -f $locLine)
        if ($locLine -notmatch '^LocateNames=OK GoldAddress=0x([0-9A-Fa-f]+) StepsAddress=0x([0-9A-Fa-f]+)') { throw 'LocateNames not OK' }
    }
    else {
        for ($attempt = 1; $attempt -le 8; $attempt++) {
            $loc = & $probe $rpid --locate-pair $Gold $Steps --no-modules 2>&1
            $locLine = ($loc | Where-Object { "$_" -match '^LocatePair=' } | Select-Object -Last 1)
            if ($LASTEXITCODE -eq 0 -and "$locLine" -match '^LocatePair=OK') { break }
            Write-Output ("E2E locate-retry[{0}]={1}" -f $attempt, $locLine)
            Start-Sleep -Seconds 2
        }
        if ($LASTEXITCODE -ne 0) { throw "locate probe exit $LASTEXITCODE" }
        ($loc | Where-Object { "$_" -match '^LocatePairCandidates' } | ForEach-Object { Write-Output ("E2E locate-candidates: {0}" -f $_) })
        Write-Output ("E2E locate: {0}" -f $locLine)
        if ($locLine -notmatch '^LocatePair=OK GoldAddress=0x([0-9A-Fa-f]+) StepsAddress=0x([0-9A-Fa-f]+)') { throw 'LocatePair not OK' }
    }
    $goldAddr = '0x' + $Matches[1]
    $stepsAddr = '0x' + $Matches[2]
    Write-Output ("E2E addresses gold={0} steps={1}" -f $goldAddr, $stepsAddr)

    $rt = & $inj roundtrip-smi32 $rpid $dll $goldAddr $Gold $NewGold 2>&1
    $rtExit = $LASTEXITCODE
    $rt | ForEach-Object { Write-Output ("E2E agent | {0}" -f $_) }
    if ($rtExit -ne 0) { throw "agent roundtrip exit $rtExit" }
    $rtText = ($rt -join "`n")
    if ($rtText -notmatch 'AgentWriteUndoBody=OK' -or $rtText -notmatch 'AgentStillLoaded=False' -or $rtText -notmatch 'AgentLifecycle=LOADED_CALLED_UNLOADED') { throw 'agent roundtrip markers missing' }

    $hk = & $inj hook-qpc $rpid $dll nw.dll 2>&1
    $hkExit = $LASTEXITCODE
    $hk | ForEach-Object { Write-Output ("E2E hook | {0}" -f $_) }
    if ($hkExit -ne 0) { throw "hook-qpc exit $hkExit" }
    $hkText = ($hk -join "`n")
    if ($hkText -notmatch 'HookCountIncreasing=True' -or $hkText -notmatch 'MatchesOriginal=True' -or $hkText -notmatch 'AgentStillLoaded=False') { throw 'hook markers missing' }

    $p = Get-Process -Id $rpid -ErrorAction SilentlyContinue
    if (-not $p -or -not $p.Responding) { throw 'renderer not responding after hook unload' }
    Write-Output ("E2E renderer_alive responding={0}" -f $p.Responding)
    $main.Refresh()
    Write-Output ("E2E main_alive responding={0} title={1}" -f $main.Responding, $main.MainWindowTitle)
    $passed = $true
}
catch {
    Write-Output ("E2E_ERROR: {0}" -f $_.Exception.Message)
}
finally {
    if ($main) {
        & taskkill /F /T /PID $main.Id 2>&1 | Out-Null
        Start-Sleep -Milliseconds 1000
    }
}

$hashAfter = (Get-FileHash -LiteralPath (Join-Path $save 'file24.rpgsave') -Algorithm SHA256).Hash
$globalAfter = (Get-FileHash -LiteralPath (Join-Path $save 'global.rpgsave') -Algorithm SHA256).Hash
$hashOk = ($hashBefore -eq $hashAfter) -and ($globalBefore -eq $globalAfter)
Write-Output ("E2E save_hash_before={0} global_before={1}" -f $hashBefore, $globalBefore)
Write-Output ("E2E save_hash_unchanged={0}" -f $hashOk)
$left = Get-Process -Name Game -ErrorAction SilentlyContinue
Write-Output ("E2E game_processes_remaining={0}" -f @($left).Count)
if ($passed -and $hashOk -and @($left).Count -eq 0) {
    Write-Output 'E2E_RESULT=PASS'
    exit 0
}
Write-Output 'E2E_RESULT=FAIL'
exit 1
