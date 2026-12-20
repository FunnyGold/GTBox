#requires -Version 5.1
# 分辨率/拉伸/内嵌后改尺寸取证：默认等比、铺满、固定启动尺寸、面板模式、宿主缩小/最大化。
param(
    [string]$ExePath = '',
    [string]$Exe = 'H',
    [string]$Tag = 'res-default',
    [string]$GameKey = 'pone',
    [string]$GameDir = '',
    [string]$ExeFileName = 'pone.exe',
    [string]$ProcName = 'pone',
    [string]$EngineId = 'godot',
    [string]$EngineName = 'Godot',
    [string]$GameTitle = 'Pone Godot 隔离样本',
    [string]$Mode = 'default'
)
. (Join-Path $PSScriptRoot 'common.ps1')
$exePath = if ($ExePath) { $ExePath } elseif ($Exe -eq 'H') { $script:HExe } else { $script:DebugExe }
$evDir = Join-Path $script:CompatRoot "evidence\$Tag"
if (Test-Path $evDir) { Remove-Item -LiteralPath $evDir -Recurse -Force }
[void](New-Item -ItemType Directory -Force -Path $evDir)
$dataDir = Join-Path $script:CompatRoot "data-$Tag"
$gameDir = if ($GameDir) { $GameDir } else { Join-Path $script:CompatRoot 'games\pone' }
$gameExe = Join-Path $gameDir $ExeFileName
$override = @{}
switch ($Mode) {
    'stretch' { $override = @{ EmbedAspect = 'stretch' } }
    'fixed' { $override = @{ EmbedLaunchMode = 'fixed'; EmbedFixedWidth = 1024; EmbedFixedHeight = 576 } }
    'fixed-panel' { $override = @{ EmbedDesignAspect = 'panel'; EmbedLaunchMode = 'fixed'; EmbedFixedWidth = 1024; EmbedFixedHeight = 576; EmbedAspect = 'fit' } }
    'panel' { $override = @{ EmbedDesignAspect = 'panel' } }
    'panel-follow' { $override = @{ EmbedDesignAspect = 'panel'; EmbedLaunchMode = 'follow'; EmbedAspect = 'fit' } }
    'noauto' { $override = @{ EmbedAutoRelayout = $false } }
    'large' { $override = @{ WindowWidth = 1700; WindowHeight = 1000 } }
}
if ($Mode -eq 'fixed-stretch') { $override = @{ EmbedLaunchMode = 'fixed'; EmbedFixedWidth = 1024; EmbedFixedHeight = 576; EmbedAspect = 'stretch' } }
Initialize-IsolatedData -dataDir $dataDir -gameId ("embed-$GameKey") -title $GameTitle -engineId $EngineId -engineName $EngineName -exePath $gameExe -rootDir $gameDir -settingsOverride $override
$timeline = New-Object System.Collections.ArrayList
function Note([string]$m) { [void]$timeline.Add("$(Now-Str) $m"); Log $m }

function Get-Geo([string]$label) {
    $appPid = $script:appPid
    $procs = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_ -ne $null -and ($_.Id -eq $appPid -or (($_.ProcessName -eq $ProcName) -and ($_.Path -eq $gameExe))) } | Select-Object -ExpandProperty Id)
    $focus = @([int]$appPid) + $procs
    $snap = Get-WinSnapshot -focusPids $focus -IncludeChildren
    Save-Json (Join-Path $evDir "$label.windows.json") $snap
    $hostWin = $snap.windows | Where-Object { $_.pid -eq $appPid -and $_.title -like 'GTBox · *' -and $_.isTopLevel } | Select-Object -First 1
    $hostArea = $snap.windows | Where-Object { $_.pid -eq $appPid -and $_.cls -eq 'Static' -and -not $_.isTopLevel } | Select-Object -First 1
    $game = $snap.windows | Where-Object { ($procs -contains [int]$_.pid) -and $_.process -eq $ProcName -and $_.visible } | Sort-Object { $_.rect[2] * $_.rect[3] } -Descending | Select-Object -First 1
    $main = $snap.windows | Where-Object { $_.pid -eq $appPid -and $_.title -match '游戏翻译工作台' } | Select-Object -First 1
    $geo = [ordered]@{
        label = $label; at = (Get-Date).ToString('o')
        host = if ($hostWin) { [ordered]@{ hwnd = $hostWin.hwnd; rect = $hostWin.rect; client = $hostWin.client; iconic = $hostWin.iconic; zoomed = $hostWin.zoomed } } else { $null }
        hostArea = if ($hostArea) { [ordered]@{ hwnd = $hostArea.hwnd; rect = $hostArea.rect; client = $hostArea.client } } else { $null }
        game = if ($game) { [ordered]@{ hwnd = $game.hwnd; pid = $game.pid; rect = $game.rect; client = $game.client; clientScreen = $game.clientScreen; parent = $game.parent; style = $game.style; title = $game.title } } else { $null }
        main = if ($main) { [ordered]@{ hwnd = $main.hwnd; visible = $main.visible; iconic = $main.iconic; rect = $main.rect } } else { $null }
        foreground = $snap.foreground
    }
    if ($geo.hostArea -and $geo.game) {
        $aw = $hostArea.rect[2]; $ah = $hostArea.rect[3]
        $g = $game.rect
        $geo.aspect = [ordered]@{
            game = [math]::Round($g[2] / $g[3], 4)
            area = [math]::Round($aw / $ah, 4)
            left = $g[0] - $hostArea.rect[0]; top = $g[1] - $hostArea.rect[1]
            right = ($hostArea.rect[0] + $aw) - ($g[0] + $g[2]); bottom = ($hostArea.rect[1] + $ah) - ($g[1] + $g[3])
            fillW = [math]::Round($g[2] / $aw, 4); fillH = [math]::Round($g[3] / $ah, 4)
        }
    }
    Save-Json (Join-Path $evDir "$label.geo.json") $geo
    $desc = "host=" + $(if ($geo.host) { "rect=$($geo.host.rect -join ',') icon=$($geo.host.iconic) zoom=$($geo.host.zoomed)" } else { '无' }) +
            " | area=" + $(if ($geo.hostArea) { "rect=$($geo.hostArea.rect -join ',')" } else { '无' }) +
            " | game=" + $(if ($geo.game) { "hwnd=$($geo.game.hwnd) rect=$($geo.game.rect -join ',') parent=$($geo.game.parent)" } else { '无' }) +
            " | 比例 game=$($geo.aspect.game) area=$($geo.aspect.area) 边距 L=$($geo.aspect.left) T=$($geo.aspect.top) R=$($geo.aspect.right) B=$($geo.aspect.bottom) fillW=$($geo.aspect.fillW) fillH=$($geo.aspect.fillH)"
    Note "$label：$desc"
    return [pscustomobject]@{ snap = $snap; geo = $geo; host = $hostWin; game = $game; area = $hostArea }
}

$p = $null
try {
    $p = Start-GtBox -exePath $exePath -dataDir $dataDir
    $script:appPid = $p.Id
    $main = Get-MainWindow -appPid $p.Id -timeoutSec 30
    if (-not $main) { throw '未等到主窗口' }
    Note "模式=$Mode 启动 $exePath PID=$($p.Id) 主窗 rect=$($main.rect -join ',')"
    Start-Sleep -Milliseconds 1800
    $ok = Invoke-UiaButton -hwndValue $main.hwndValue -name '注入运行' -timeoutSec 8
    if (-not $ok) { throw '未找到 注入运行' }
    $hostWin = Wait-Until -timeoutSec 25 -cond { $w = [EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.visible -and $_.isTopLevel -and $_.title -like 'GTBox · *' }; if ($w) { $w | Select-Object -First 1 } }
    if (-not $hostWin) { throw '未出现宿主窗口' }
    Note "宿主出现 hwnd=$($hostWin.hwnd) rect=$($hostWin.rect -join ',')"
    # 等游戏窗口嵌入稳定（找子窗口出现），最多 35 秒
    $embedded = Wait-Until -timeoutSec 35 -cond {
        $pp = @(Get-Process -Name $ProcName -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $gameExe })
        if (-not $pp) { return $false }
        foreach ($ci in $pp) { foreach ($w in [EmbedProbe.NativeProbe]::WindowsOf($ci.Id)) { } ; $kids = [EmbedProbe.NativeProbe]::ChildrenOf(([EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.title -like 'GTBox · *' } | Select-Object -First 1).hwndValue); $g = $kids | Where-Object { $_.pid -eq $ci.Id -and $_.visible -and $_.rect[2] -gt 200 }; if ($g) { return $true } }
        return $false
    }
    Note "检测到游戏子窗口嵌入=$embedded；等待自动重排稳定 11 秒…"
    # 记录游戏启动命令行
    $cmd = Get-CimInstance Win32_Process | Where-Object { $_.Name -eq $ExeFileName -and $_.ExecutablePath -eq $gameExe } | Select-Object -First 1
    if ($cmd) { Write-Utf8 (Join-Path $evDir 'game-commandline.txt') "PID=$($cmd.ProcessId)`nCommandLine=$($cmd.CommandLine)`nParentPID=$($cmd.ParentProcessId)`n"; Note "游戏命令行：$($cmd.CommandLine)" }
    Start-Sleep -Milliseconds 11000
    $g0 = Get-Geo '01-embedded-initial'
    $hwndHost = [IntPtr]$hostWin.hwndValue
    $rect0 = $hostWin.rect
    # ---- 宿主动作 1：缩小为 1040x720 ----
    [void][EmbedProbe.NativeProbe]::MoveWindow($hwndHost, $rect0[0], $rect0[1], 1040, 720, $true)
    Start-Sleep -Milliseconds 1800
    $g1 = Get-Geo '02-host-resized-1040x720'
    # ---- 宿主动作 2：最大化 ----
    [void][EmbedProbe.NativeProbe]::ShowWindow($hwndHost, 3)
    Start-Sleep -Milliseconds 2200
    $g2 = Get-Geo '03-host-maximized'
    # ---- 宿主动作 3：还原 ----
    [void][EmbedProbe.NativeProbe]::ShowWindow($hwndHost, 9)
    Start-Sleep -Milliseconds 1500
    $g3 = Get-Geo '04-host-restored'
    # ---- 宿主动作 4：再次缩到 960x640（仍大于 MinWidth 940）----
    [void][EmbedProbe.NativeProbe]::MoveWindow($hwndHost, $rect0[0], $rect0[1], 960, 640, $true)
    Start-Sleep -Milliseconds 1800
    $g4 = Get-Geo '05-host-resized-960x640'
    Save-Screen (Join-Path $evDir '05-host-960x640.png')

    # 关闭宿主并观察主窗返回
    $closing = Invoke-UiaButton -hwndValue $hostWin.hwndValue -name '关闭' -timeoutSec 3
    if (-not $closing) { [void][EmbedProbe.NativeProbe]::PostMessage($hwndHost, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) }
    $hostGone = Wait-Until -timeoutSec 10 -cond { -not ([EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.hwnd -eq $hostWin.hwnd }) }
    $gameGone = Wait-Until -timeoutSec 10 -cond { -not (Get-Process -Name $ProcName -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $gameExe }) }
    Start-Sleep -Milliseconds 2200
    $g5 = Get-Geo '06-after-host-close'
    Note "关闭宿主后：宿主销毁=$hostGone 游戏退出=$gameGone 主窗前台=$($g5.snap.foreground -eq $main.hwnd) 主窗可见=$($g5.geo.main.visible) 最小化=$($g5.geo.main.iconic)"
    Write-Utf8 (Join-Path $evDir 'timeline.txt') (($timeline -join "`n") + "`n")
}
catch {
    Note ("脚本异常：" + $_.Exception.Message + " @ " + $_.InvocationInfo.PositionMessage)
    try { Write-Utf8 (Join-Path $evDir 'timeline.txt') (($timeline -join "`n") + "`n") } catch { }
    throw
}
finally {
    try { Write-Utf8 (Join-Path $evDir 'timeline.txt') (($timeline -join "`n") + "`n") } catch { }
    if ($p) { Stop-ProcessTree $p.Id; Log "清理应用进程树 PID=$($p.Id)" }
    Get-Process -Name $ProcName -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $gameExe } | ForEach-Object { Log "清理隔离样本 $ProcName PID=$($_.Id)"; Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue }
}
