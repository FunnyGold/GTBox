#requires -Version 5.1
# 诊断用：等待本次 lona-fix Game.exe 的 RGSS Player 顶层窗出现后，延迟若干秒调用 ActivateWindow（与 probe-bare 的捕获激活等效），验证“激活/前台”是否是脱离静默期的触发条件。不用于产品。
param(
    [string]$GameRoot = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\lonarpg\games\lona-fix',
    [double]$DelaySec = 3.0,
    [double]$WatchSec = 40,
    [double]$RepeatSec = 0,
    [string]$LogPath = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\lonarpg\evidence\nudge.log'
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if (-not ('CompatTriage.WinProbe' -as [type])) { Add-Type -Path (Join-Path $repoRoot 'tools\compat-triage\WinProbe.cs') -ReferencedAssemblies @('System.Drawing.dll') }
[void][CompatTriage.WinProbe]::SetProcessDPIAware()
$utf8 = New-Object System.Text.UTF8Encoding($false)
function Note([string]$m) {
    $line = "$((Get-Date).ToString('HH:mm:ss.fff')) $m"
    Write-Host $line
    [IO.File]::AppendAllText($LogPath, "$line`r`n", $utf8)
}
$rootSlash = [IO.Path]::GetFullPath($GameRoot).TrimEnd('\') + '\'
$sw = [Diagnostics.Stopwatch]::StartNew()
$game = $null
while ($sw.Elapsed.TotalSeconds -lt $WatchSec) {
    $all = @(Get-CimInstance Win32_Process | Where-Object { $_.Name -eq 'Game.exe' -and $_.ExecutablePath -and ([IO.Path]::GetFullPath([string]$_.ExecutablePath)).StartsWith($rootSlash, [StringComparison]::OrdinalIgnoreCase) })
    if ($all.Count -gt 0) { $game = $all[0]; break }
    Start-Sleep -Milliseconds 200
}
if (-not $game) { Note 'NUDGE no game process seen'; exit 1 }
$pidG = [int]$game.ProcessId
$win = $null
while ($sw.Elapsed.TotalSeconds -lt $WatchSec) {
    $w = @([CompatTriage.WinProbe]::WindowsOf([int[]]@($pidG)) | Where-Object { $_.visible -and $_.rect[2] -gt 200 -and $_.rect[3] -gt 100 -and $_.cls -eq 'RGSS Player' } | Select-Object -First 1)
    if ($w.Count -gt 0) { $win = $w[0]; break }
    Start-Sleep -Milliseconds 200
}
if (-not $win) { Note "NUDGE pid=$pidG no RGSS Player window seen"; exit 1 }
Note ("NUDGE pid={0} window seen hwnd={1} title='{2}' rect={3} -> will activate after {4}s" -f $pidG, $win.hwnd, $win.title, ($win.rect -join ','), $DelaySec)
Start-Sleep -Milliseconds ([int]($DelaySec * 1000))
$hw = [IntPtr]$win.hwndValue
$ok = [CompatTriage.WinProbe]::ActivateWindow($hw)
$fg = [CompatTriage.WinProbe]::GetForegroundWindow()
Note ("NUDGE activated ok={0} fg={1} target={2}" -f $ok, [CompatTriage.WinProbe]::Hex($fg), [CompatTriage.WinProbe]::Hex($hw))
if ($RepeatSec -gt 0) {
    $rs = [Diagnostics.Stopwatch]::StartNew()
    $count = 0
    while ($rs.Elapsed.TotalSeconds -lt $RepeatSec) {
        if (-not ([CompatTriage.WinProbe]::IsWindow($hw))) { Note 'NUDGE window gone (embedded?) stop repeat'; break }
        $p = Get-Process -Id $pidG -ErrorAction SilentlyContinue
        if (-not $p) { Note 'NUDGE game exited stop repeat'; break }
        $p.Dispose()
        [void][CompatTriage.WinProbe]::ActivateWindow($hw)
        $count++
        Start-Sleep -Milliseconds 500
    }
    Note ("NUDGE repeat done activations=$count elapsed={0:0.0}s" -f $rs.Elapsed.TotalSeconds)
}
