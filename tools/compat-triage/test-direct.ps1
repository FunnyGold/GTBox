#requires -Version 5.1
# 真实游戏副本“裸启动”（不经过 GTBox）triage：启动存活、窗口、截图 OCR、WM_CLOSE 退出与残留。
# 支持 launcher→子进程模型与启动提示对话框（如 BISHOP 的「確認」提示，#32770）自动点“确定”后继续等待。
param(
    [Parameter(Mandatory = $true)][string]$Key,
    [double]$StartupSec = 16,
    [double]$CloseWaitSec = 8,
    [double]$ShotDelaySec = 4,
    [double]$WindowHoldSec = 7,
    [switch]$NoAutoConfirm,
    [switch]$KeepRunning
)
. (Join-Path $PSScriptRoot 'common.ps1')
$s = Get-Sample $Key
$ev = Assert-UnderTriage (Join-Path $script:TriageRoot "evidence\$($s.key)\direct")
New-Item -ItemType Directory -Force -Path $ev | Out-Null
$timeline = New-Object System.Collections.ArrayList
$rec = [ordered]@{
    key = $s.key; engine = $s.engine; title = $s.title; exe = $s.dstExe; at = (Now-Iso)
    status = 'pending'; rootPid = $null; rootExitCode = $null; window = $null; windowsSeen = @(); childPids = @()
    dialogsSeen = @(); dialogActions = @(); screenshot = ''; ocrText = ''; pixels = $null; close = [ordered]@{}
}
$p = $null
$rootPid = 0
$trackedPids = @()
$envMap = New-TriageEnv "$($s.key)-direct"
try {
    if ($s.dstExe -notmatch '\.exe$') {
        Note $timeline "非 exe 样本（$($s.dstExe)）：裸启动=浏览器打开单 HTML，无独立进程；由 GTBox WebFile 宿主路径验证。"
        $rec.status = 'not-an-exe'
        return
    }
    if (-not (Test-Path -LiteralPath $s.dstExe)) { throw "副本 exe 不存在：$($s.dstExe)" }
    $exeDir = Split-Path -Parent $s.dstExe
    $p = Start-IsolatedProcess $s.dstExe $exeDir $envMap
    $rootPid = $p.Id
    $trackedPids = @($rootPid)
    $rec.rootPid = $rootPid
    Note $timeline "裸启动 $($s.dstExe) PID=$rootPid cwd=$exeDir (APPDATA 隔离到 $($envMap.APPDATA))"
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $seenWindowKeys = @{}
    $seenDialogKeys = @{}
    $mainSeen = $null
    $mainSeenAt = 0.0
    $capturedEarly = $false
    $lastSummary = ''
    $graceDone = $false
    $dialogClicks = 0
    while ($sw.Elapsed.TotalSeconds -lt $StartupSec) {
        $rows = @(Get-ProcessTreeRows $rootPid)
        foreach ($r in $rows) {
            if ($trackedPids -notcontains [int]$r.ProcessId) {
                $trackedPids += [int]$r.ProcessId
                if (-not $rec.childPids.Contains([int]$r.ProcessId)) { $rec.childPids += [int]$r.ProcessId }
                Note $timeline ("t+{0:0.0}s 发现子进程 PID={1} {2} cmd={3}" -f $sw.Elapsed.TotalSeconds, $r.ProcessId, $r.Name, ([string]$r.CommandLine).Substring(0, [Math]::Min(160, ([string]$r.CommandLine).Length)))
            }
        }
        $live = @(Get-OurLivePids $trackedPids $s.dstRoot)
        $wins = @(Get-WindowRows $live)
        foreach ($w in $wins) {
            if (-not $w.visible) { continue }
            if ($w.rect[2] -lt 60 -or $w.rect[3] -lt 40) { continue }
            $wk = "$($w.hwnd)|$($w.title)|$($w.rect -join ',')"
            if (-not $seenWindowKeys.ContainsKey($wk)) {
                $seenWindowKeys[$wk] = $true
                $rec.windowsSeen += [ordered]@{ atSec = [math]::Round($sw.Elapsed.TotalSeconds, 1); hwnd = $w.hwnd; pid = $w.pid; process = $w.process; cls = $w.cls; title = $w.title; rect = $w.rect; client = $w.clientScreen }
                Note $timeline ("t+{0:0.0}s 可见窗口：{1}" -f $sw.Elapsed.TotalSeconds, (Get-WinText $w))
            }
        }
        # 启动阶段提示/确认对话框（#32770）：记录完整控件文本，自动按一次「确定/OK/是」以继续真实启动流程。
        $clickedDlg = $false
        $dlgWins = @($wins | Where-Object { $_.visible -and $_.cls -eq '#32770' -and $_.rect[2] -ge 100 -and $_.rect[3] -ge 50 })
        foreach ($dw in $dlgWins) {
            if (-not $seenDialogKeys.ContainsKey($dw.hwnd)) {
                $seenDialogKeys[$dw.hwnd] = $true
                $di = Get-DialogInfo $dw
                $di['atSec'] = [math]::Round($sw.Elapsed.TotalSeconds, 1)
                $rec.dialogsSeen += $di
                Note $timeline ("t+{0:0.0}s 启动对话框 [{1}] title='{2}' text='{3}' decoded='{4}' buttons=[{5}]" -f $sw.Elapsed.TotalSeconds, $dw.cls, $di.title, (($di.texts -join ' / ') -replace "`r?`n", ' '), (($di.decodedJa) -replace "`r?`n", ' '), (($di.buttons | ForEach-Object { $_.text }) -join ','))
            }
            if (-not $NoAutoConfirm -and $dialogClicks -lt 2 -and -not $clickedDlg) {
                $children = @([CompatTriage.WinProbe]::ChildrenOf($dw.hwndValue) | Where-Object { $_.cls -eq 'Button' -and $_.title })
                $btn = $children | Where-Object { $_.title -match '确定|确认|確認|OK|はい|是|开始|開始' } | Select-Object -First 1
                if ($btn) {
                    $okSend = [CompatTriage.WinProbe]::PostMessage([IntPtr]$btn.hwndValue, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero)
                    $rec.dialogActions += [ordered]@{ atSec = [math]::Round($sw.Elapsed.TotalSeconds, 1); hwnd = $dw.hwnd; button = $btn.title; buttonHwnd = $btn.hwnd; sent = $okSend; method = 'BM_CLICK' }
                    Note $timeline ("t+{0:0.0}s 自动点击启动对话框按钮「{1}」（BM_CLICK sent={2}）" -f $sw.Elapsed.TotalSeconds, $btn.title, $okSend)
                    $dialogClicks++
                    $clickedDlg = $true
                }
            }
        }
        if ($clickedDlg) { Start-Sleep -Milliseconds 350 }
        $mw = Select-MainWindow $wins
        if ($mw) {
            if (-not $mainSeen) { $mainSeen = $mw; $mainSeenAt = $sw.Elapsed.TotalSeconds }
            elseif ($sw.Elapsed.TotalSeconds -ge $mainSeenAt + $ShotDelaySec -and -not $capturedEarly) {
                $capturedEarly = $true
                $png = Join-Path $ev 'start.png'
                if ([CompatTriage.WinProbe]::Capture([IntPtr]$mw.hwndValue, $png, $true)) {
                    $stats = [CompatTriage.WinProbe]::Stats($png)
                    $ocr = Invoke-Ocr $png 'zh-Hans-CN'
                    Write-Utf8 (Join-Path $ev 'start.ocr.txt') $ocr.raw
                    $rec.screenshot = $png; $rec.ocrText = $ocr.text; $rec.pixels = $stats
                    Note $timeline ("t+{0:0.0}s 截图: 像素 meanLuma={1} std={2} darkRatio={3} colors={4}; OCR(len={5})={6}" -f $sw.Elapsed.TotalSeconds, $stats.meanLuma, $stats.stdLuma, $stats.darkRatio, $stats.distinctColors, $ocr.text.Length, ($ocr.text.Substring(0, [Math]::Min(200, $ocr.text.Length))))
                } else { Note $timeline ("t+{0:0.0}s 截屏失败" -f $sw.Elapsed.TotalSeconds) }
            }
        }
        $rootAlive = $false
        try { $rootAlive = -not $p.HasExited } catch { }
        $sum = "rootAlive=$rootAlive live=$($live -join ',') tracked=$($trackedPids -join ',') windows=$(($wins | Where-Object { $_.visible -and $_.rect[2] -ge 60 }).Count) dialogs=$($dlgWins.Count)"
        if ($sum -ne $lastSummary) { Note $timeline ("t+{0:0.0}s {1}" -f $sw.Elapsed.TotalSeconds, $sum); $lastSummary = $sum }
        if ($live.Count -eq 0) {
            if (-not $graceDone) {
                $graceDone = $true
                Start-Sleep -Milliseconds 800
                $rowsG = @(Get-ProcessTreeRows $rootPid)
                foreach ($r in $rowsG) {
                    if ($trackedPids -notcontains [int]$r.ProcessId) { $trackedPids += [int]$r.ProcessId; if (-not $rec.childPids.Contains([int]$r.ProcessId)) { $rec.childPids += [int]$r.ProcessId } }
                }
                if (@(Get-OurLivePids $trackedPids $s.dstRoot).Count -gt 0) { Note $timeline ("t+{0:0.0}s 宽限重查发现子进程存活：$((Get-OurLivePids $trackedPids $s.dstRoot) -join ',')" -f $sw.Elapsed.TotalSeconds); continue }
            }
            Note $timeline ("t+{0:0.0}s 进程树（含子进程宽限重查）已全部退出" -f $sw.Elapsed.TotalSeconds)
            break
        }
        if ($mainSeen -and $sw.Elapsed.TotalSeconds -ge $mainSeenAt + $WindowHoldSec) { break }
        Start-Sleep -Milliseconds 250
    }
    $elapsed = [math]::Round($sw.Elapsed.TotalSeconds, 2)
    $rowsEnd = @(Get-ProcessTreeRows $rootPid)
    foreach ($r in $rowsEnd) { if ($trackedPids -notcontains [int]$r.ProcessId) { $trackedPids += [int]$r.ProcessId; if (-not $rec.childPids.Contains([int]$r.ProcessId)) { $rec.childPids += [int]$r.ProcessId } } }
    $aliveEnd = @(Get-OurLivePids $trackedPids $s.dstRoot)
    $rootExited = $true
    try { $rootExited = $p.HasExited } catch { }
    $exitCode = $null
    if ($rootExited) { try { $exitCode = $p.ExitCode } catch { } }
    $winsEnd = @(Get-WindowRows $aliveEnd)
    $mwEnd = Select-MainWindow $winsEnd
    $rec.rootExited = $rootExited; $rec.rootExitCode = $exitCode; $rec.alivePidsAtEnd = $aliveEnd; $rec.observeSeconds = $elapsed; $rec.trackedPids = $trackedPids
    if ($mwEnd) { $rec.window = $mwEnd }
    if ($mwEnd -and -not $rec.screenshot) {
        $png = Join-Path $ev 'start.png'
        if ([CompatTriage.WinProbe]::Capture([IntPtr]$mwEnd.hwndValue, $png, $true)) {
            $stats = [CompatTriage.WinProbe]::Stats($png)
            $ocr = Invoke-Ocr $png 'zh-Hans-CN'
            Write-Utf8 (Join-Path $ev 'start.ocr.txt') $ocr.raw
            $rec.screenshot = $png; $rec.ocrText = $ocr.text; $rec.pixels = $stats
            Note $timeline ("补截图: meanLuma={0} std={1} darkRatio={2} colors={3}; OCR(len={4})={5}" -f $stats.meanLuma, $stats.stdLuma, $stats.darkRatio, $stats.distinctColors, $ocr.text.Length, ($ocr.text.Substring(0, [Math]::Min(220, $ocr.text.Length))))
        }
    }
    # 结束时仍存在的 #32770 / 错误对话框：额外截屏 OCR 作为证据（例如关闭游戏时弹出的退出确认）
    $otherWins = @($winsEnd | Where-Object { $_.visible -and $_.rect[2] -ge 100 -and $_.rect[3] -ge 50 -and (-not $mwEnd -or $_.hwnd -ne $mwEnd.hwnd) -and ($_.cls -eq '#32770' -or $_.title -match '错误|Error|Failed|Fatal|提示|Warning') })
    if ($otherWins.Count -gt 0) {
        $ew = $otherWins[0]
        $epng = Join-Path $ev 'dialog.png'
        if ([CompatTriage.WinProbe]::Capture([IntPtr]$ew.hwndValue, $epng, $true)) {
            $eocr = Invoke-Ocr $epng 'zh-Hans-CN'
            Write-Utf8 (Join-Path $ev 'dialog.ocr.txt') $eocr.raw
            $edi = Get-DialogInfo $ew
            $rec.dialog = [ordered]@{ window = $ew; info = $edi; screenshot = $epng; ocrText = $eocr.text; pixels = [CompatTriage.WinProbe]::Stats($epng) }
            Note $timeline ("附加对话框窗口：{0}；控件文本='{1}'；OCR={2}" -f (Get-WinText $ew), (($edi.texts -join ' / ') -replace "`r?`n", ' '), $eocr.text)
        }
    }
    if ($aliveEnd.Count -eq 0) {
        $rec.status = if ($exitCode -ne $null -and $exitCode -ne 0) { 'exited-nonzero' } else { 'exited-early' }
        Note $timeline "裸启动未存活：全部进程退出，rootExitCode=$exitCode，总耗时 ${elapsed}s"
    } elseif (-not $mwEnd) {
        $rec.status = 'alive-no-window'
        Note $timeline "裸启动存活但未找到可见主窗口（PID=$($aliveEnd -join ',')），总耗时 ${elapsed}s"
    } else {
        $rec.status = 'alive'
        Note $timeline ("裸启动存活并出现可见主窗口：{0}；rootExitCode={1}；alive={2}，总耗时 {3}s" -f (Get-WinText $mwEnd), $exitCode, ($aliveEnd -join ','), $elapsed)
    }
    if (-not $KeepRunning -and $aliveEnd.Count -gt 0) {
        $cs = [ordered]@{ at = (Now-Iso); sent = $false; exited = $false; elapsedMs = -1; forcedKill = $false; residual = @(); windowsAfter = @(); dialogsAfter = @() }
        $target = $null
        if ($mwEnd) { $target = $mwEnd }
        elseif ($otherWins.Count -gt 0) { $target = $otherWins[0] }
        if ($target) {
            $cs.sent = [CompatTriage.WinProbe]::CloseWindow($target.hwndValue)
            Note $timeline "向主窗口 $($target.hwnd) 发送 WM_CLOSE；等待进程树退出最多 ${CloseWaitSec}s"
            $swc = [Diagnostics.Stopwatch]::StartNew()
            while ($swc.Elapsed.TotalSeconds -lt $CloseWaitSec) {
                $rowsC = @(Get-ProcessTreeRows $rootPid)
                foreach ($r in $rowsC) { if ($trackedPids -notcontains [int]$r.ProcessId) { $trackedPids += [int]$r.ProcessId } }
                $aliveC = @(Get-OurLivePids $trackedPids $s.dstRoot)
                if ($aliveC.Count -eq 0) { break }
                Start-Sleep -Milliseconds 150
            }
            $cs.elapsedMs = [int]$swc.ElapsedMilliseconds
            $rowsC = @(Get-ProcessTreeRows $rootPid)
            $aliveC = @(Get-OurLivePids ($trackedPids + @($rowsC | ForEach-Object { [int]$_.ProcessId })) $s.dstRoot)
            $cs.exited = ($aliveC.Count -eq 0)
            $moreWins = @(Get-WindowRows $aliveC)
            $cs.windowsAfter = @($moreWins | Where-Object { $_.visible -and $_.rect[2] -ge 80 } | ForEach-Object { [ordered]@{ hwnd = $_.hwnd; pid = $_.pid; cls = $_.cls; title = $_.title; rect = $_.rect } })
            $afterDialogs = @($moreWins | Where-Object { $_.visible -and $_.cls -eq '#32770' })
            foreach ($ad in $afterDialogs) {
                $adi = Get-DialogInfo $ad
                $cs.dialogsAfter += $adi
                Note $timeline ("WM_CLOSE 后出现对话框 [{0}] text='{1}' decoded='{2}' buttons=[{3}]" -f $ad.title, (($adi.texts -join ' / ') -replace "`r?`n", ' '), (($adi.decodedJa) -replace "`r?`n", ' '), (($adi.buttons | ForEach-Object { $_.text }) -join ','))
            }
            if ($cs.windowsAfter.Count -gt 0) {
                Note $timeline ("WM_CLOSE 后仍可见窗口：" + (($cs.windowsAfter | ForEach-Object { "$($_.hwnd) pid=$($_.pid) '$($_.title)' rect=$($_.rect -join ',')" }) -join ' ; '))
                $cw = Select-MainWindow $moreWins
                if ($cw) {
                    $cpng = Join-Path $ev 'after-close-timeout.png'
                    if ([CompatTriage.WinProbe]::Capture([IntPtr]$cw.hwndValue, $cpng, $true)) {
                        $cocr = Invoke-Ocr $cpng 'zh-Hans-CN'
                        Write-Utf8 (Join-Path $ev 'after-close-timeout.ocr.txt') $cocr.raw
                        $cs.afterCloseOcr = $cocr.text
                        Note $timeline ("关闭后窗口 OCR=" + $cocr.text)
                    }
                }
            }
            if (-not $cs.exited) {
                Note $timeline "WM_CLOSE 后 ${CloseWaitSec}s 仍有进程：$($aliveC -join ',')；仅强杀本次隔离副本进程树"
                $cs.killedPids = @()
                foreach ($id in $aliveC) { try { Stop-Process -Id $id -Force -ErrorAction Stop; $cs.killedPids += $id } catch { } }
                $cs.forcedKill = $true
                Start-Sleep -Milliseconds 600
                $cs.residual = @(Get-OurLivePids ($trackedPids + $aliveC) $s.dstRoot)
            }
            try { if ($p.HasExited) { $cs.rootExitCode = $p.ExitCode } } catch { }
            Note $timeline "关闭结果：sent=$($cs.sent) exited=$($cs.exited) elapsedMs=$($cs.elapsedMs) forcedKill=$($cs.forcedKill) rootExitCode=$($cs.rootExitCode) residual=$($cs.residual -join ',')"
        } else {
            Note $timeline "没有可发送 WM_CLOSE 的窗口，保留结果供人工判断"
        }
        $rec.close = $cs
    }
}
catch {
    $rec.error = $_.Exception.ToString()
    $rec.status = 'script-error'
    Note $timeline ("脚本异常：" + $_.Exception.Message + " @ " + $_.InvocationInfo.PositionMessage + " STACK " + $_.ScriptStackTrace)
}
finally {
    if ($rootPid -and -not $KeepRunning) {
        try { foreach ($id in @(Get-OurLivePids ($trackedPids + @($rootPid)) $s.dstRoot)) { try { Stop-Process -Id $id -Force -ErrorAction SilentlyContinue } catch { } } } catch { }
    }
    $rec.finishedAt = Now-Iso
    try { Save-Json (Join-Path $ev 'result.json') $rec } catch { }
    try { Write-Utf8 (Join-Path $ev 'timeline.txt') (($timeline -join "`n") + "`n") } catch { }
}
