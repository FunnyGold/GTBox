#requires -Version 5.1
# RuntimeHostWindow（MV/MZ WebView2 宿主）关闭后返回主界面验证：使用隔离的自建最小 MV 夹具。
param(
    [string]$ExePath = '',
    [string]$Tag = 'runtimehost-return',
    [switch]$MinimizeMain
)
. (Join-Path $PSScriptRoot 'common.ps1')
if (-not $ExePath) { $ExePath = Join-Path $script:CompatRoot 'app\fix3\GTBox.exe' }
$evDir = Join-Path $script:CompatRoot "evidence\$Tag"
if (Test-Path $evDir) { Remove-Item -LiteralPath $evDir -Recurse -Force }
[void](New-Item -ItemType Directory -Force -Path $evDir)
$dataDir = Join-Path $script:CompatRoot "data-$Tag"
$gameDir = Join-Path $script:CompatRoot 'games\mv-demo'
$gameExe = Join-Path $gameDir 'Game.exe'
Initialize-IsolatedData -dataDir $dataDir -gameId 'embed-mvdemo' -title 'MV 夹具（RuntimeHost）' -engineId 'mv' -engineName 'RPG Maker MV' -exePath $gameExe -rootDir $gameDir
$timeline = New-Object System.Collections.ArrayList
function Note([string]$m) { [void]$timeline.Add("$(Now-Str) $m"); Log $m }
$p = $null
try {
    $p = Start-GtBox -exePath $ExePath -dataDir $dataDir
    $main = Get-MainWindow -appPid $p.Id -timeoutSec 30
    if (-not $main) { throw '未等到主窗口' }
    Note "主窗 hwnd=$($main.hwnd) rect=$($main.rect -join ',')"
    Start-Sleep -Milliseconds 1800
    $ok = Invoke-UiaButton -hwndValue $main.hwndValue -name '注入运行' -timeoutSec 8
    if (-not $ok) { throw '未找到 注入运行' }
    $hostWin = Wait-Until -timeoutSec 20 -cond { $w = [EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.visible -and $_.isTopLevel -and $_.title -like 'GTBox · *' }; if ($w) { $w | Select-Object -First 1 } }
    if (-not $hostWin) { throw '未出现 RuntimeHostWindow' }
    Note "RuntimeHostWindow 出现 hwnd=$($hostWin.hwnd) title='$($hostWin.title)' rect=$($hostWin.rect -join ',')"
    Start-Sleep -Milliseconds 6000
    $s1 = Get-WinSnapshot -focusPids @([int]$p.Id) -IncludeChildren
    Save-Json (Join-Path $evDir '01-running.windows.json') $s1
    $texts = Get-UiaElements -hwndValue $hostWin.hwndValue -controlType 'Text' | ForEach-Object { $_.name } | Where-Object { $_ }
    Save-Json (Join-Path $evDir '01-running.texts.json') @($texts)
    Note ("运行中宿主文本片段：" + (($texts | Select-Object -First 20) -join ' / '))
    Save-Screen (Join-Path $evDir '01-running.png')
    if ($MinimizeMain) {
        [void][EmbedProbe.NativeProbe]::ShowWindow([IntPtr]$main.hwndValue, 6)
        Start-Sleep -Milliseconds 800
        $sMin = Get-WinSnapshot -focusPids @([int]$p.Id)
        $mm = $sMin.windows | Where-Object { $_.hwnd -eq $main.hwnd }
        Note ("运行中最小化主窗：主窗 vis={0} icon={1}；宿主仍在={2}" -f $mm.visible, $mm.iconic, (($sMin.windows | Where-Object { $_.hwnd -eq $hostWin.hwnd }).visible))
    }
    $r = Invoke-UiaButton -hwndValue $hostWin.hwndValue -name '关闭' -timeoutSec 3
    if (-not $r) { [void][EmbedProbe.NativeProbe]::PostMessage([IntPtr]$hostWin.hwndValue, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) }
    $hostGone = Wait-Until -timeoutSec 10 -cond { -not ([EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.hwnd -eq $hostWin.hwnd }) }
    Note "RuntimeHostWindow 关闭=$hostGone"
    $fgTrace = New-Object System.Collections.ArrayList
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt 2600) {
        $fgh = [EmbedProbe.NativeProbe]::GetForegroundWindow()
        $fi = [EmbedProbe.NativeProbe]::Info($fgh, $true)
        $line = "fg=$($fi.hwnd) pid=$($fi.pid)($($fi.process)) title='$($fi.title)' at=$($sw.ElapsedMilliseconds)ms"
        if ($fgTrace.Count -eq 0 -or ($fgTrace[$fgTrace.Count - 1] -notmatch "fg=$($fi.hwnd) ")) { [void]$fgTrace.Add($line); Log ("前台切换: " + $line) }
        Start-Sleep -Milliseconds 100
    }
    Write-Utf8 (Join-Path $evDir '02-foreground-trace.txt') (($fgTrace -join "`n") + "`n")
    $s2 = Get-WinSnapshot -focusPids @([int]$p.Id)
    Save-Json (Join-Path $evDir '02-after-close.windows.json') $s2
    $mainNow = $s2.windows | Where-Object { $_.hwnd -eq $main.hwnd }
    Note ("关闭 RuntimeHostWindow 后：主窗存在={0} vis={1} icon={2} 前台={3} 应用存活={4}" -f ($null -ne $mainNow), $mainNow.visible, $mainNow.iconic, ($mainNow.hwnd -eq $s2.foreground), (-not $p.HasExited))
    Save-Screen (Join-Path $evDir '02-after-close.png')
}
catch {
    Note ("脚本异常：" + $_.Exception.Message + " @ " + $_.InvocationInfo.PositionMessage)
    throw
}
finally {
    try { Write-Utf8 (Join-Path $evDir 'timeline.txt') (($timeline -join "`n") + "`n") } catch { }
    if ($p) { Stop-ProcessTree $p.Id; Log "清理应用进程树 PID=$($p.Id)" }
}
