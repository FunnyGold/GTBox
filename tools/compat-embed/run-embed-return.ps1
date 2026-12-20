#requires -Version 5.1
# 基线复现：H 安装版 1.87.20 + 隔离 DATA + Godot 小样本 pone。
# 流程：启动 GTBox -> 真实点击卡片「注入运行」-> 观察宿主/游戏窗口 -> 关闭游戏窗口 -> 观察宿主/主窗 -> 关闭宿主 -> 观察主窗是否回来。
param(
    [string]$Exe = 'H',
    [string]$ExePath = '',
    [string]$Tag = 'baseline-h-godot',
    [switch]$KeepOpenOnEnd,
    [int]$WaitAfterGameCloseMs = 6000,
    [switch]$CloseHostWhileRunning,
    [switch]$MinimizeMainWhileRunning,
    [switch]$EndGameViaOverlayConfirm,
    [string]$GameKey = 'pone',
    [string]$GameDir = '',
    [string]$ExeFileName = 'pone.exe',
    [string]$ProcName = 'pone',
    [string]$EngineId = 'godot',
    [string]$EngineName = 'Godot',
    [string]$GameTitle = 'Pone Godot 隔离样本'
)
. (Join-Path $PSScriptRoot 'common.ps1')
$exePath = if ($ExePath) { $ExePath } elseif ($Exe -eq 'H') { $script:HExe } else { $script:DebugExe }
$evDir = Join-Path $script:CompatRoot "evidence\$Tag"
if (Test-Path $evDir) { Remove-Item -LiteralPath $evDir -Recurse -Force }
[void](New-Item -ItemType Directory -Force -Path $evDir)
$dataDir = Join-Path $script:CompatRoot "data-$Tag"
$gameDir = if ($GameDir) { $GameDir } else { Join-Path $script:CompatRoot 'games\pone' }
$gameExe = Join-Path $gameDir $ExeFileName
Initialize-IsolatedData -dataDir $dataDir -gameId ("embed-$GameKey") -title $GameTitle -engineId $EngineId -engineName $EngineName -exePath $gameExe -rootDir $gameDir
$timeline = New-Object System.Collections.ArrayList
function Note([string]$m) { [void]$timeline.Add("$(Now-Str) $m"); Log $m }
function Snap([string]$label, [switch]$children) {
    $appPid = $script:appPid
    $focus = @([int]$appPid)
    $procs = @()
    try { $procs = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_ -ne $null -and ($_.Id -eq $appPid -or (($_.ProcessName -eq $ProcName) -and ($_.Path -eq $gameExe))) } | Select-Object -ExpandProperty Id) } catch { }
    $focus += $procs
    $snap = Get-WinSnapshot -focusPids $focus -IncludeChildren:$children
    Save-Json (Join-Path $evDir "$label.windows.json") $snap
    $lines = Format-WinTable $snap
    Write-Utf8 (Join-Path $evDir "$label.windows.txt") (($lines -join "`n") + "`n")
    return $snap
}

$p = $null
try {
    $p = Start-GtBox -exePath $exePath -dataDir $dataDir
    $script:appPid = $p.Id
    $main = Get-MainWindow -appPid $p.Id -timeoutSec 30
    if (-not $main) { throw '未等到 GTBox 主窗口' }
    Note "主窗出现 hwnd=$($main.hwnd) title=$($main.title) rect=$($main.rect -join ',')"
    Start-Sleep -Milliseconds 1800
    $btns = Get-UiaElements -hwndValue $main.hwndValue -controlType 'Button'
    Save-Json (Join-Path $evDir 'main-buttons-before.json') $btns
    Note ("主窗按钮：" + (($btns | ForEach-Object { $_.name }) -join ' | '))
    $snap = Snap '01-main-ready'
    Save-Screen (Join-Path $evDir '01-main-ready.png')
    $ok = Invoke-UiaButton -hwndValue $main.hwndValue -name '注入运行' -timeoutSec 8
    if (-not $ok) { throw '未找到/点击 注入运行' }
    Note '已点击 注入运行，等待宿主窗口与游戏进程…'

    # 等待宿主窗口（NativeHostWindow）出现：同 PID 的可见顶层窗口，标题形如「GTBox · 游戏名」。
    $hostWin = Wait-Until -timeoutSec 25 -cond {
        $w = [EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.visible -and $_.hwnd -ne $main.hwnd -and $_.isTopLevel -and $_.title -like 'GTBox · *' }
        if ($w) { return ($w | Select-Object -First 1) }
        return $false
    }
    if ($hostWin) { Note "宿主窗口出现 hwnd=$($hostWin.hwnd) title=$($hostWin.title) rect=$($hostWin.rect -join ',')" } else { Note '25 秒内未出现可见宿主窗口' }
    $gameProc = Wait-Until -timeoutSec 30 -cond {
        $gp = Get-Process -Name $ProcName -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $gameExe } | Select-Object -First 1
        if ($gp) { return $gp } else { return $false }
    }
    if ($gameProc) { Note "游戏进程出现 PID=$($gameProc.Id) hwnd=$($gameProc.MainWindowHandle)" } else { Note '30 秒内未出现游戏进程 pone' }

    # 每 2 秒记录一次，共约 16 秒
    for ($i = 1; $i -le 8; $i++) {
        Start-Sleep -Milliseconds 2000
        $s = Snap ("02-running-$('{0:00}' -f $i)") -children
        $hostRow = $s.windows | Where-Object { $_.pid -eq $p.Id -and $_.title -like 'GTBox · *' -and $_.hwnd -ne $main.hwnd -and $_.isTopLevel } | Select-Object -First 1
        $gameRow = $s.windows | Where-Object { $_.process -eq $ProcName -and $_.isTopLevel } | Select-Object -First 1
        $gameChild = $s.windows | Where-Object { $_.process -eq $ProcName -and -not $_.isTopLevel } | Select-Object -First 1
        Note ("t+{0}s 宿主: vis={1} icon={2} rect={3} | 游戏顶层: {4} rect={5} parent={6} | 游戏子窗: {7} rect={8} | 主窗: vis={9} icon={10} fg={11}" -f ($i * 2), $hostRow.visible, $hostRow.iconic, ($hostRow.rect -join ','), $(if ($gameRow) { $gameRow.hwnd } else { '无' }), $(if ($gameRow) { $gameRow.rect -join ',' } else { '-' }), $(if ($gameRow) { $gameRow.parent } else { '-' }), $(if ($gameChild) { $gameChild.hwnd } else { '无' }), $(if ($gameChild) { $gameChild.rect -join ',' } else { '-' }), ($s.windows | Where-Object { $_.hwnd -eq $main.hwnd }).visible, ($s.windows | Where-Object { $_.hwnd -eq $main.hwnd }).iconic, $s.foreground)
        if ($i -eq 3 -or $i -eq 8) { Save-Screen (Join-Path $evDir ("02-running-$('{0:00}' -f $i).png")) }
    }
    Write-Utf8 (Join-Path $evDir 'timeline.txt') (($timeline -join "`n") + "`n")

    $sBefore = Snap '03-before-close-game' -children
    $ourPonePids = @(Get-Process -Name $ProcName -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $gameExe } | Select-Object -ExpandProperty Id)
    $hostBefore = $sBefore.windows | Where-Object { $_.pid -eq $p.Id -and $_.title -like 'GTBox · *' -and $_.isTopLevel -and $_.hwnd -ne $main.hwnd } | Select-Object -First 1
    if ($MinimizeMainWhileRunning) {
        [void][EmbedProbe.NativeProbe]::ShowWindow([IntPtr]$main.hwndValue, 6)   # SW_MINIMIZE：模拟游戏运行中主窗被最小化/挤到后面
        Start-Sleep -Milliseconds 900
        $sMin = Snap '03b-main-minimized-while-running' -children
        $mainMin = $sMin.windows | Where-Object { $_.hwnd -eq $main.hwnd }
        Note ("游戏运行中把主窗最小化后：主窗 vis={0} icon={1} 前台={2}；宿主 vis={3}" -f $mainMin.visible, $mainMin.iconic, ($mainMin.hwnd -eq $sMin.foreground), (($sMin.windows | Where-Object { $_.hwnd -eq $hostBefore.hwnd }).visible))
    }

    if ($CloseHostWhileRunning) {
        # ---- 场景：游戏运行中，用户直接点宿主标题栏关闭（应结束游戏并把主界面带回来）----
        Note "场景=运行中关闭宿主窗口 $($hostBefore.hwnd)（UIA 按钮「关闭」）"
        $r = $false
        if ($hostBefore) { $r = Invoke-UiaButton -hwndValue $hostBefore.hwndValue -name '关闭' -timeoutSec 3 }
        if (-not $r) { Note '未找到宿主关闭按钮，改发 WM_CLOSE'; [void][EmbedProbe.NativeProbe]::PostMessage([IntPtr]$hostBefore.hwndValue, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) }
        $closed = Wait-Until -timeoutSec 12 -cond { -not (Get-Process -Name $ProcName -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $gameExe }) }
        Note "关闭宿主后游戏进程已退出=$closed"
        $hostGone = Wait-Until -timeoutSec 10 -cond { -not ([EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.hwnd -eq $hostBefore.hwnd }) }
        Note "宿主窗口已销毁=$hostGone"
    } elseif ($EndGameViaOverlayConfirm) {
        # ---- 场景：用覆盖层「结束游戏」按钮（真实点击 GT 悬浮按钮 -> 面板「运行」页 -> 结束游戏 -> 确认）----
        $overlay = $sBefore.windows | Where-Object { $_.pid -eq $p.Id -and $_.isTopLevel -and $_.title -eq 'GTBox 覆盖层' } | Select-Object -First 1
        if ($overlay) {
            Note "场景=点击覆盖层结束游戏。覆盖层 rect=$($overlay.rect -join ',')"
            $cx = $overlay.rect[0] + [int]($overlay.rect[2] / 2); $cy = $overlay.rect[1] + [int]($overlay.rect[3] / 2)
            Invoke-RealClick -x $cx -y $cy
            Start-Sleep -Milliseconds 900
            $ovAfter = [EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.title -eq 'GTBox 覆盖层' }
            Note "点击 GT 悬浮按钮后覆盖层 rect=$($ovAfter.rect -join ',')"
            $ovButtons = Get-UiaElements -hwndValue $ovAfter.hwndValue -controlType 'Button'
            Save-Json (Join-Path $evDir '03c-overlay-buttons.json') $ovButtons
            Note ("覆盖层面板按钮：" + (($ovButtons | Where-Object { -not $_.offscreen } | ForEach-Object { $_.name }) -join ' | '))
            $endBtn = $ovButtons | Where-Object { $_.name -eq '结束游戏' -and -not $_.offscreen } | Select-Object -First 1
            if ($endBtn) {
                Invoke-RealClick -x ($endBtn.left + [int]($endBtn.width / 2)) -y ($endBtn.top + [int]($endBtn.height / 2))
                Start-Sleep -Milliseconds 900
                Save-Screen (Join-Path $evDir '03d-after-click-endgame.png')
                # 确认弹窗（ThemedDialog）可能是独立 WPF 窗口；查找 GTBox 进程内新出现的小窗并点击「确定/是」
                $wins = [EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.visible -and $_.hwnd -ne $main.hwnd -and $_.hwnd -ne $hostBefore.hwnd -and $_.title -notlike 'GTBox · *' -and $_.title -ne 'GTBox 覆盖层' }
                $dlg = $wins | Select-Object -First 1
                if ($dlg) {
                    $dlgBtns = Get-UiaElements -hwndValue $dlg.hwndValue -controlType 'Button'
                    Save-Json (Join-Path $evDir '03e-confirm-dialog.json') ([ordered]@{ window = $dlg; buttons = $dlgBtns })
                    Note ("确认弹窗 '$($dlg.title)' 按钮：" + (($dlgBtns | ForEach-Object { $_.name }) -join ' | '))
                    $yes = $dlgBtns | Where-Object { $_.name -match '确定|是|确认|OK|Yes' } | Select-Object -First 1
                    if ($yes) { Invoke-RealClick -x ($yes.left + [int]($yes.width / 2)) -y ($yes.top + [int]($yes.height / 2)); Note "已真实点击确认按钮「$($yes.name)」" }
                } else { Note '未发现确认弹窗（可能已直接执行）' }
            } else { Note '覆盖层面板中未找到可见的「结束游戏」按钮' }
        } else { Note '未找到覆盖层窗口' }
        $closed = Wait-Until -timeoutSec 12 -cond { -not (Get-Process -Name $ProcName -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $gameExe }) }
        Note "结束游戏后进程已退出=$closed"
        $hostGone = Wait-Until -timeoutSec 10 -cond { -not ([EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.hwnd -eq $hostBefore.hwnd }) }
        Note "结束游戏后宿主窗口已销毁=$hostGone"
    } else {
        # ---- 关闭游戏窗口（像用户点关闭/Alt+F4）：PostMessage WM_CLOSE 到游戏窗口 ----
        $gameTop = $sBefore.windows | Where-Object { ($ourPonePids -contains [int]$_.pid) -and $_.isTopLevel -and $_.visible } | Select-Object -First 1
        if ($gameTop) {
            Note "向游戏窗口 $($gameTop.hwnd) 发送 WM_CLOSE"
            [void][EmbedProbe.NativeProbe]::PostMessage([IntPtr]$gameTop.hwndValue, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
        }
        # 若游戏窗口是嵌入式子窗（isTopLevel=false），EnumWindows 也能枚举到，取所有 pone 窗口里第一个可见的。
        if (-not $gameTop) {
            $any = $sBefore.windows | Where-Object { ($ourPonePids -contains [int]$_.pid) -and $_.visible } | Select-Object -First 1
            if ($any) { Note "向游戏窗口(子) $($any.hwnd) 发送 WM_CLOSE"; [void][EmbedProbe.NativeProbe]::PostMessage([IntPtr]$any.hwndValue, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) }
        }
        $closed = Wait-Until -timeoutSec 10 -cond { -not (Get-Process -Name $ProcName -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $gameExe }) }
        Note "游戏进程已退出=$closed （等待 ${WaitAfterGameCloseMs}ms 观察宿主/主窗）"
    }
    # 记录关闭后的前台切换轨迹
    $fgTrace = New-Object System.Collections.ArrayList
    $swFg = [Diagnostics.Stopwatch]::StartNew()
    while ($swFg.ElapsedMilliseconds -lt 3500) {
        $fgh = [EmbedProbe.NativeProbe]::GetForegroundWindow()
        $fi = [EmbedProbe.NativeProbe]::Info($fgh, $true)
        $line = "fg=$($fi.hwnd) pid=$($fi.pid)($($fi.process)) title='$($fi.title)' vis=$($fi.visible) at=$($swFg.ElapsedMilliseconds)ms"
        if ($fgTrace.Count -eq 0 -or ($fgTrace[$fgTrace.Count - 1] -notmatch "fg=$($fi.hwnd) ")) { [void]$fgTrace.Add($line); Log ("前台切换: " + $line) }
        Start-Sleep -Milliseconds 120
    }
    Write-Utf8 (Join-Path $evDir '04-foreground-trace.txt') (($fgTrace -join "`n") + "`n")
    $remain = $WaitAfterGameCloseMs - 3500; if ($remain -gt 0) { Start-Sleep -Milliseconds $remain }
    $sAfter = Snap '04-after-close-game' -children
    Save-Screen (Join-Path $evDir '04-after-close-game.png')
    foreach ($w in $sAfter.windows | Where-Object { $_.isTopLevel -and ($w.pid -eq $p.Id -or $w.process -match 'pone|GTBox') }) {
        Note ("关游戏后顶层：hwnd={0} pid={1} title='{2}' vis={3} icon={4} rect={5} fg={6}" -f $w.hwnd, $w.pid, $w.title, $w.visible, $w.iconic, ($w.rect -join ','), ($w.hwnd -eq $sAfter.foreground))
    }
    # 主窗当前按钮/文本，确认宿主窗口内容
    if ($hostWin) {
        $hostStill = $sAfter.windows | Where-Object { $_.hwnd -eq $hostWin.hwnd }
        if ($hostStill) {
            $hostTexts = Get-UiaElements -hwndValue $hostStill.hwndValue -controlType 'Text' | ForEach-Object { $_.name } | Where-Object { $_ }
            Save-Json (Join-Path $evDir '04-host-texts.json') @($hostTexts)
            Note ("关游戏后宿主窗口仍存在，文本片段：" + (($hostTexts | Select-Object -First 25) -join ' / '))
        } else { Note '关游戏后宿主窗口已不存在' }
    }

    # ---- 关闭宿主窗口：优先 UIA 关闭按钮，否则 WM_CLOSE ----
    $hostNow = $sAfter.windows | Where-Object { $_.pid -eq $p.Id -and $_.title -like 'GTBox · *' -and $_.isTopLevel -and $_.hwnd -ne $main.hwnd } | Select-Object -First 1
    if ($hostNow) {
        Note "尝试关闭宿主窗口 $($hostNow.hwnd)（UIA 按钮「关闭」）"
        $r = Invoke-UiaButton -hwndValue $hostNow.hwndValue -name '关闭' -timeoutSec 3
        if (-not $r) { Note '未找到宿主关闭按钮，改发 WM_CLOSE'; [void][EmbedProbe.NativeProbe]::PostMessage([IntPtr]$hostNow.hwndValue, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) }
        $hostGone = Wait-Until -timeoutSec 8 -cond { -not ([EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.hwnd -eq $hostNow.hwnd }) }
        Note "宿主窗口关闭=$hostGone"
    } else { Note '没有可关闭的宿主窗口（可能从未出现）' }
    Start-Sleep -Milliseconds 2500
    $sEnd = Snap '05-after-close-host' -children
    Save-Screen (Join-Path $evDir '05-after-close-host.png')
    $mainNow = $sEnd.windows | Where-Object { $_.hwnd -eq $main.hwnd }
    Note ("关宿主后：主窗存在={0} vis={1} icon={2} enabled={3} rect={4} 前台={5} 应用存活={6}" -f ($null -ne $mainNow), $mainNow.visible, $mainNow.iconic, $mainNow.enabled, ($mainNow.rect -join ','), ($mainNow.hwnd -eq $sEnd.foreground), (-not $p.HasExited))
    if ($mainNow) {
        $mainEl = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$main.hwndValue)
        try { $off = $mainEl.Current.IsOffscreen; Note "主窗 UIA IsOffscreen=$off" } catch { Note "主窗 UIA 读取失败：$($_.Exception.Message)" }
        $btns2 = Get-UiaElements -hwndValue $main.hwndValue -controlType 'Button'
        Save-Json (Join-Path $evDir '05-main-buttons.json') $btns2
        if ($sEnd.foreground -ne $main.hwnd -or $mainNow.iconic -or -not $mainNow.visible) {
            # 应用未能自己带回主窗时，记录"任务栏点击/Alt+Tab"是否还能救回（恢复路径可用性）
            [void][EmbedProbe.NativeProbe]::ShowWindow([IntPtr]$main.hwndValue, 9)
            Start-Sleep -Milliseconds 400
            [void][EmbedProbe.NativeProbe]::SetForegroundWindow([IntPtr]$main.hwndValue)
            Start-Sleep -Milliseconds 700
            $sTry = Snap '06-after-activate-main'
            Save-Screen (Join-Path $evDir '06-after-activate-main.png')
            $mainTry = $sTry.windows | Where-Object { $_.hwnd -eq $main.hwnd }
            Note ("外部手动还原/激活主窗后：vis={0} icon={1} 前台={2} fgHwnd={3}" -f $mainTry.visible, $mainTry.iconic, ($sTry.foreground -eq $main.hwnd), $sTry.foreground)
        } else { Note '主窗已由应用自动还原并位于前台，无需外部激活' }
    }
    # 残留进程树
    $tree = Get-TreeLines -rootPid $p.Id
    Write-Utf8 (Join-Path $evDir '07-process-tree.txt') (($tree -join "`n") + "`n")
    Note ("残留子进程数：" + @($tree).Count); if ($tree) { $tree | ForEach-Object { Note $_ } }
    $procsNow = Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -match '^GTBox$|^pone$' } | ForEach-Object { "pid=$($_.Id) name=$($_.ProcessName) path=$($_.Path)" }
    Write-Utf8 (Join-Path $evDir '07-processes.txt') (($procsNow -join "`n") + "`n"); $procsNow | ForEach-Object { Note "进程: $_" }
    Write-Utf8 (Join-Path $evDir 'timeline.txt') (($timeline -join "`n") + "`n")
}
catch {
    Note ("脚本异常：" + $_.Exception.Message + " @ " + $_.InvocationInfo.PositionMessage)
    try { Write-Utf8 (Join-Path $evDir 'timeline.txt') (($timeline -join "`n") + "`n") } catch { }
    throw
}
finally {
    if ($p -and -not $KeepOpenOnEnd) { Stop-ProcessTree $p.Id; Log "已清理应用进程树 PID=$($p.Id)" }
    Get-Process -Name $ProcName -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $gameExe } | ForEach-Object { Log "清理隔离样本 pone PID=$($_.Id)"; Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue }
}
