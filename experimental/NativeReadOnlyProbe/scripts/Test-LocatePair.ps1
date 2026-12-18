param(
    [string]$GameRoot = 'E:\Other\Game\F95Zon\完结\My_Girlfriend_Advanced_to_the_Dancer_Class_and_She_Buffs_Everybody\Sana_v.1.2_Windows',
    [int]$Rounds = 3,
    [int]$Gold = 78701,
    [int]$Steps = 44805
)

# P2-5 B: reload Sana slot24 N times and use the read-only --locate-pair locator each time.
# ASCII only so Windows PowerShell 5 does not need a BOM. Read-only on game memory/files.
$ErrorActionPreference = 'Stop'
$exe = Join-Path $GameRoot 'Game.exe'
$probe = (Resolve-Path (Join-Path $PSScriptRoot '..\bin\Debug\net10.0-windows\NativeReadOnlyProbe.exe')).Path
$save = Join-Path $GameRoot 'www\save'

Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class Slot24Input {
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
}
"@

function Send-Enter {
    [Slot24Input]::keybd_event(0x0D, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 80
    [Slot24Input]::keybd_event(0x0D, 0, 2, [UIntPtr]::Zero)
}

function Stop-Game {
    Get-CimInstance Win32_Process -Filter "Name='Game.exe'" |
        Where-Object { $_.ExecutablePath -eq $exe } |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    Start-Sleep -Milliseconds 900
}

$results = @()
for ($round = 1; $round -le $Rounds; $round++) {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $exe
    $psi.WorkingDirectory = $GameRoot
    $psi.UseShellExecute = $false
    $main = [System.Diagnostics.Process]::Start($psi)
    try {
        Start-Sleep -Seconds 9
        $main.Refresh()
        if ($main.MainWindowHandle -eq [IntPtr]::Zero) { throw "main window not ready" }
        [Slot24Input]::SetForegroundWindow($main.MainWindowHandle) | Out-Null
        Start-Sleep -Milliseconds 350
        # title: Continue is highlighted -> enter opens save list (last selected = File24)
        Send-Enter; Start-Sleep -Milliseconds 1000
        # list: File24 -> Load action -> confirm Load
        Send-Enter; Start-Sleep -Milliseconds 900
        Send-Enter; Start-Sleep -Seconds 6

        $renderer = $null
        for ($try = 0; $try -lt 15 -and -not $renderer; $try++) {
            $renderer = Get-CimInstance Win32_Process -Filter "Name='Game.exe'" |
                Where-Object { $_.ParentProcessId -eq $main.Id -and $_.CommandLine -match '--type=renderer' } |
                Select-Object -First 1
            if (-not $renderer) { Start-Sleep -Seconds 1 }
        }
        if (-not $renderer) { throw "renderer not found" }
        $lines = & $probe $renderer.ProcessId --locate-pair $Gold $Steps --no-modules 2>&1
        $loc = ($lines | Where-Object { "$_" -match '^LocatePair=' } | Select-Object -Last 1)
        $cand = ($lines | Where-Object { "$_" -match '^LocatePairCandidates' } | Select-Object -Last 1)
        $main.Refresh()
        $row = [pscustomobject]@{
            Round = $round
            MainPid = $main.Id
            RendererPid = $renderer.ProcessId
            MainResponding = $main.Responding
            Candidates = $cand
            Result = $loc
            File24Sha256 = (Get-FileHash -LiteralPath (Join-Path $save 'file24.rpgsave') -Algorithm SHA256).Hash
        }
        $results += $row
        Write-Output ("ROUND {0}: main={1} renderer={2} responding={3}" -f $round, $main.Id, $renderer.ProcessId, $main.Responding)
        Write-Output ("  {0}" -f $cand)
        Write-Output ("  {0}" -f $loc)
    }
    catch {
        Write-Output ("ROUND {0} ERROR: {1}" -f $round, $_.Exception.Message)
        $results += [pscustomobject]@{ Round = $round; MainPid = $main.Id; RendererPid = 0; MainResponding = $false; Candidates = ''; Result = ('ERROR ' + $_.Exception.Message); File24Sha256 = '' }
    }
    finally {
        Stop-Game
    }
}

$ok = ($results | Where-Object { $_.Result -match '^LocatePair=OK ' }).Count
Write-Output ("SUMMARY ok={0}/{1} file24Hash={2}" -f $ok, $Rounds, $results[0].File24Sha256)
if ($ok -ne $Rounds) { exit 1 }
exit 0
