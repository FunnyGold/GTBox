param(
    [ValidateSet('close', 'detach', 'game-exit')]
    [string]$Mode = 'close',
    [string]$AuditDir = 'H:\File\DeepSeek\gtbox-audit-20261224\r208-owned-ui'
)
$ErrorActionPreference = 'Stop'
. 'H:\File\DeepSeek\GTBox\tools\compat-embed\common.ps1'
$audit = $AuditDir
$root = 'H:\File\DeepSeek\gtbox-compat-20261221\embed'
$tag = "owned-default-$Mode"
$dataDir = Join-Path $root "$tag\data"
$resultPath = Join-Path $audit "$tag.result.json"
$timeline = New-Object System.Collections.ArrayList
function Note([string]$m) { [void]$timeline.Add("$(Now-Str) $m"); Log $m }
function GameExePath { 'E:\Other\Game\F95Zon\完结\Going Flat\GoingFlat.exe' }
function ListGameFiles {
    $g = Split-Path -Parent (GameExePath)
    return @(Get-ChildItem -LiteralPath $g -Recurse -File -ErrorAction SilentlyContinue | Sort-Object FullName | ForEach-Object {
        "$($_.FullName.Substring($g.Length))|$($_.Length)|$($_.LastWriteTimeUtc.Ticks)"
    })
}
$gameDir = Split-Path -Parent (GameExePath)
Initialize-IsolatedData -dataDir $dataDir -gameId 'owned-ui' -title 'Going Flat Owned UI' -engineId 'godot' -engineName 'Godot' -exePath (GameExePath) -rootDir $gameDir
$beforeFiles = ListGameFiles
$p = $null
$gamePid = 0
$final = [ordered]@{ mode = $Mode; startedAt = (Get-Date).ToString('o'); ok = $false; appPid = 0; gamePid = 0; error = '' }
try {
    # 默认：不设置 GTBOX_OWNED_LAUNCH，验证默认启用 OwnedLaunch
    $p = Start-GtBox -exePath $script:HExe -dataDir $dataDir -envExtra @{ GTBOX_NEW_OVERLAY_OPEN = '1' }
    $final.appPid = $p.Id
    $main = Get-MainWindow -appPid $p.Id -timeoutSec 30
    if (-not $main) { throw '未等到 GTBox 主窗口' }
    Note "主窗 hwnd=$($main.hwndValue) title=$($main.title)"
    Start-Sleep -Milliseconds 2200
    $run = Get-UiaElements -hwndValue $main.hwndValue -controlType 'Button' | Where-Object { $_.aid -eq 'RunModeButton' } | Select-Object -First 1
    if (-not $run) { throw '未找到 RunModeButton' }
    [void](Invoke-UiaButton -hwndValue $main.hwndValue -name $run.name -timeoutSec 5)
    $dlg = Wait-Until -timeoutSec 12 -cond { $w = [EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.visible -and $_.isTopLevel -and $_.title -like '运行 · *' } | Select-Object -First 1; if ($w) { $w } }
    if (-not $dlg) { throw '未出现运行方式弹窗' }
    Note "运行弹窗='$($dlg.title)'；选择嵌入模式（默认选中）+ 以所选方式运行"
    $embedRadio = Get-UiaElements -hwndValue $dlg.hwndValue -controlType 'RadioButton' | Where-Object { $_.aid -eq 'RunModeEmbedButton' } | Select-Object -First 1
    if (-not $embedRadio) { throw '未找到 RunModeEmbedButton' }
    [void](Invoke-UiaButton -hwndValue $dlg.hwndValue -name '以所选方式运行' -timeoutSec 5)
    $hostWin = Wait-Until -timeoutSec 50 -cond { $w = [EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.visible -and $_.isTopLevel -and $_.title -eq 'GTBox · Going Flat Owned UI' -and $_.rect[0] -gt -1000 } | Select-Object -First 1; if ($w) { $w } }
    if (-not $hostWin) { throw '未等到 GTBox · Going Flat Owned UI 宿主窗口可见' }
    Note "宿主可见 hwnd=$($hostWin.hwndValue) rect=$($hostWin.rect -join ',')"
    $embedded = Wait-Until -timeoutSec 70 -cond {
        $pp = @(Get-Process GoingFlat -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (GameExePath) })
        if (-not $pp) { return $false }
        $kids = [EmbedProbe.NativeProbe]::ChildrenOf([long]$hostWin.hwndValue)
        foreach ($ci in $pp) {
            $g = $kids | Where-Object { $_.pid -eq $ci.Id -and $_.visible -and $_.rect[2] -gt 200 } | Select-Object -First 1
            if ($g) { return [pscustomobject]@{ pid = [int]$ci.Id; hwnd = $g.hwndValue; rect = $g.rect } }
        }
        return $false
    }
    if (-not $embedded) { throw '未等到游戏子窗口嵌入宿主' }
    $gamePid = [int]$embedded.pid
    $final.gamePid = $gamePid
    Note "游戏已嵌入 pid=$gamePid hwnd=$($embedded.hwnd) rect=$($embedded.rect -join ',')"
    Start-Sleep -Milliseconds 2500
    if ($Mode -eq 'close') {
        $closing = Invoke-UiaButton -hwndValue $hostWin.hwndValue -name '关闭' -timeoutSec 4
        if (-not $closing) { [void][EmbedProbe.NativeProbe]::PostMessage([IntPtr]$hostWin.hwndValue, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) }
        $hostGone = Wait-Until -timeoutSec 15 -cond { -not ([EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.hwndValue -eq $hostWin.hwndValue -and $_.visible }) }
        $gameGone = Wait-Until -timeoutSec 15 -cond { -not (Get-Process -Id $gamePid -ErrorAction SilentlyContinue) }
        Note "close 后 hostGone=$hostGone gameGone=$gameGone"
        $final.hostGone = [bool]$hostGone
        $final.gameGone = [bool]$gameGone
        $final.ok = [bool]($hostGone -and $gameGone)
    } elseif ($Mode -eq 'detach') {
        $detachWin = $null
        $detachBtn = $null
        foreach ($w in @([EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.visible -and $_.isTopLevel -and $_.rect[2] -gt 100 })) {
            $btn = Get-UiaElements -hwndValue $w.hwndValue | Where-Object { $_.name -eq '脱离窗口' } | Select-Object -First 1
            if ($btn) { $detachWin = $w; $detachBtn = $btn; break }
        }
        if (-not $detachBtn) {
            foreach ($w in @([EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.visible -and $_.isTopLevel -and $_.rect[2] -gt 100 })) {
                Note ("可见窗口 title='$($w.title)' rect=$($w.rect -join ',') hwnd=$($w.hwndValue)")
                foreach ($b in @(Get-UiaElements -hwndValue $w.hwndValue -controlType 'Button')) { Note ("  BTN '$($b.name)' aid='$($b.aid)' rect=$($b.left),$($b.top),$($b.width),$($b.height)") }
            }
            throw '所有可视窗口中未找到 脱离窗口 按钮'
        }
        Note "找到脱离控件 于窗口='$($detachWin.title)' hwnd=$($detachWin.hwndValue) type=$($detachBtn.type) rect=$($detachBtn.left),$($detachBtn.top),$($detachBtn.width),$($detachBtn.height)"
        $cx = [int]($detachBtn.left + $detachBtn.width / 2)
        $cy = [int]($detachBtn.top + $detachBtn.height / 2)
        Invoke-RealClick $cx $cy
        Start-Sleep -Milliseconds 300
        Start-Sleep -Milliseconds 2200
        $kidsAfterDetach = [EmbedProbe.NativeProbe]::ChildrenOf([long]$hostWin.hwndValue)
        $stillChild = @($kidsAfterDetach | Where-Object { $_.pid -eq $gamePid -and $_.visible }).Count -gt 0
        $aliveAfterDetach = [bool](Get-Process -Id $gamePid -ErrorAction SilentlyContinue)
        Note "detach 后 stillChild=$stillChild alive=$aliveAfterDetach"
        $closing = Invoke-UiaButton -hwndValue $hostWin.hwndValue -name '关闭' -timeoutSec 4
        if (-not $closing) { [void][EmbedProbe.NativeProbe]::PostMessage([IntPtr]$hostWin.hwndValue, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) }
        $hostGone = Wait-Until -timeoutSec 15 -cond { -not ([EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.hwndValue -eq $hostWin.hwndValue -and $_.visible }) }
        Start-Sleep -Milliseconds 2200
        $aliveAfterHostClose = [bool](Get-Process -Id $gamePid -ErrorAction SilentlyContinue)
        Note "detach 后 hostGone=$hostGone aliveAfterHostClose=$aliveAfterHostClose"
        $final.hostGone = [bool]$hostGone
        $final.detachedFromHost = -not $stillChild
        $final.gameAliveAfterDetach = $aliveAfterDetach
        $final.gameAliveAfterHostClose = $aliveAfterHostClose
        $final.ok = [bool]($hostGone -and (-not $stillChild) -and $aliveAfterDetach -and $aliveAfterHostClose)
    } else {
        # game-exit：强制结束游戏进程（模拟游戏自行退出，非零退出码）；宿主应自动关闭并记录 exit 指标
        $killed = $false
        try { Stop-Process -Id $gamePid -Force -ErrorAction Stop; $killed = $true } catch { Note ("结束游戏进程失败：" + $_.Exception.Message) }
        $gameGone = Wait-Until -timeoutSec 15 -cond { -not (Get-Process -Id $gamePid -ErrorAction SilentlyContinue) }
        $hostGone = Wait-Until -timeoutSec 15 -cond { -not ([EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.hwndValue -eq $hostWin.hwndValue -and $_.visible }) }
        Start-Sleep -Milliseconds 800
        $metricsPath = Join-Path $dataDir 'logs\embed-metrics.jsonl'
        $exitMetric = $null
        $allRows = @()
        if (Test-Path -LiteralPath $metricsPath) {
            $allRows = @(Get-Content -LiteralPath $metricsPath -Encoding UTF8 | ForEach-Object { try { $_ | ConvertFrom-Json } catch { $null } } | Where-Object { $_ })
            $rows = @($allRows | Where-Object { $_.kind -eq 'exit' })
            if ($rows.Count -gt 0) { $exitMetric = $rows[-1] }
        }
        $stopKillAfterExit = @($allRows | Where-Object { $_.kind -eq 'stop_kill' -and $exitMetric -and $_.ts -ge $exitMetric.ts }).Count -gt 0
        $stopExitedSeen = @($allRows | Where-Object { $_.kind -eq 'stop_exited' }).Count -gt 0
        $exitMetricText = if ($exitMetric) { $exitMetric | ConvertTo-Json -Compress } else { 'null' }
        Note "game-exit 后 killed=$killed gameGone=$gameGone hostGone=$hostGone stopKillAfterExit=$stopKillAfterExit stopExitedSeen=$stopExitedSeen exitMetric=$exitMetricText"
        $final.hostGone = [bool]$hostGone
        $final.gameGone = [bool]$gameGone
        $final.killedByTest = [bool]$killed
        $final.exitMetric = $exitMetric
        $final.stopKillAfterExit = [bool]$stopKillAfterExit
        $final.stopExitedSeen = [bool]$stopExitedSeen
        $final.ok = [bool]($killed -and $gameGone -and $hostGone -and $exitMetric -and ($exitMetric.kind -eq 'exit') -and ($exitMetric.exit_code -ne 0) -and (-not $exitMetric.ok) -and (-not $stopKillAfterExit) -and $stopExitedSeen)
    }
    $afterFiles = ListGameFiles
    $final.gameDirUnchanged = ([string]::Join("`n", $beforeFiles) -eq [string]::Join("`n", $afterFiles))
    $logMatches = @(Get-ChildItem -LiteralPath $dataDir -Recurse -File -Filter '*.log' -ErrorAction SilentlyContinue | Select-String -Pattern 'G1 OwnedJob' -SimpleMatch -ErrorAction SilentlyContinue | ForEach-Object { $_.Line.Trim() } | Select-Object -Unique)
    $final.ownedJobLogCount = $logMatches.Count
    $final.ownedJobLogs = @($logMatches | Select-Object -First 8)
    Note "gameDirUnchanged=$($final.gameDirUnchanged) ownedJobLogCount=$($final.ownedJobLogCount)"
}
catch {
    $final.error = $_.Exception.Message
    Note ("异常：" + $_.Exception.Message)
}
finally {
    try { if ($p) { Stop-ProcessTree $p.Id } } catch { }
    if ($gamePid -gt 0) {
        try { $gp = Get-Process -Id $gamePid -ErrorAction SilentlyContinue; if ($gp) { Stop-Process -Id $gamePid -Force -ErrorAction SilentlyContinue } } catch { }
    }
    Get-Process GoingFlat -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (GameExePath) } | ForEach-Object { try { Stop-Process -Id $_.Id -Force } catch { } }
    $final.finishedAt = (Get-Date).ToString('o')
    $final.timeline = @($timeline)
    Save-Json $resultPath $final
    Log ("RESULT ok=$($final.ok) error='$($final.error)' -> $resultPath")
}
if (-not $final.ok) { exit 1 }
