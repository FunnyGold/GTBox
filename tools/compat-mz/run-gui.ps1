#requires -Version 5.1
# 真实 GTBox 主窗（隔离 data）→「注入运行」→ 宿主/嵌入/比例/截图 OCR → 关闭游戏/宿主 → 主窗返回验证。
param(
    [Parameter(Mandatory = $true)][string]$Key,
    [string]$Tag = 'gui',
    [double]$WaitSec = 42,
    [double]$ObserveSec = 10,
    [ValidateSet('game', 'host', 'none')][string]$CloseMode = 'game',
    [switch]$ConfirmGameClose,
    [switch]$KeepOpen,
    [string]$AppExe = ''
)
$customAppExe = $AppExe
. (Join-Path $PSScriptRoot '..\compat-triage\common.ps1')
if ($script:OcrExe -and -not (Test-Path -LiteralPath $script:OcrExe) -and (Test-Path -LiteralPath 'E:\Downloads\DeepSeek\gtbox-compat-20261221\other\tools\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe')) { $script:OcrExe = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\other\tools\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe' }
if ($customAppExe) {
    if (-not (Test-Path -LiteralPath $customAppExe)) { throw "AppExe 不存在：$customAppExe" }
    $script:AppExe = [IO.Path]::GetFullPath($customAppExe)
    Write-Host "使用指定 GTBox.exe：$($script:AppExe)"
}
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
$s = Get-Sample $Key
$ev = Assert-UnderTriage (Join-Path $script:TriageRoot "evidence\$($s.key)\$Tag")
if (Test-Path -LiteralPath $ev) { Remove-Item -LiteralPath $ev -Recurse -Force }
New-Item -ItemType Directory -Force -Path $ev | Out-Null
$timeline = New-Object System.Collections.ArrayList
$rec = [ordered]@{
    key = $s.key; engine = $s.engine; title = $s.title; at = (Now-Iso); tag = $Tag; closeMode = $CloseMode
    status = 'pending'; main = $null; overlay = $null; host = $null; embedded = $null; gameProcs = @(); hostWindowsSeen = @()
    dialogs = @(); screenshot = ''; ocrText = ''; pixels = $null; close = [ordered]@{}
}
function Get-UiaAll([long]$Hwnd) {
    $els = @()
    try {
        $root = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Hwnd)
        $all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
        foreach ($e in $all) {
            try {
                $ct = $e.Current.ControlType.ProgrammaticName -replace '^ControlType\.', ''
                $rect = $e.Current.BoundingRectangle
                $els += [ordered]@{ type = $ct; name = [string]$e.Current.Name; aid = [string]$e.Current.AutomationId; offscreen = [bool]$e.Current.IsOffscreen; enabled = [bool]$e.Current.IsEnabled; left = [int]$rect.Left; top = [int]$rect.Top; width = [int]$rect.Width; height = [int]$rect.Height }
            } catch { }
        }
    } catch { }
    return @($els)
}
function Invoke-UiaButton([long]$Hwnd, [string]$Name, [double]$Timeout = 8) {
    $swb = [Diagnostics.Stopwatch]::StartNew()
    while ($swb.Elapsed.TotalSeconds -lt $Timeout) {
        try {
            $root = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Hwnd)
            $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $Name)
            $found = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
            if ($found -ne $null) {
                $p = $found.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
                $p.Invoke()
                return $true
            }
        } catch { }
        Start-Sleep -Milliseconds 200
    }
    return $false
}
function Get-GameProcs([string]$Root, [int[]]$Already) {
    $rootSlash = [IO.Path]::GetFullPath($Root).TrimEnd('\') + '\'
    $out = @()
    foreach ($p in @(Get-CimInstance Win32_Process | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine)) {
        if ($p.ExecutablePath -and ([string]$p.ExecutablePath).StartsWith($rootSlash, [StringComparison]::OrdinalIgnoreCase) -and ($Already -notcontains [int]$p.ProcessId)) {
            $out += $p
        }
    }
    return @($out)
}
function Get-NewTopWindows([int]$ProcPid, [string]$ExcludeHwnd) {
    return @([CompatTriage.WinProbe]::WindowsOf($ProcPid) | Where-Object { $_.visible -and $_.rect[2] -gt 40 -and $_.rect[3] -gt 30 -and $_.hwnd -ne $ExcludeHwnd })
}
$data = Initialize-TriageData $s $Tag
$envMap = New-TriageEnv "$($s.key)-$Tag"
$appPid = 0; $main = $null; $app = $null
$trackedGamePids = @()
$closeResult = $rec.close
try {
    $app = Start-IsolatedProcess $script:AppExe (Split-Path -Parent $script:AppExe) $envMap $data
    $appPid = $app.Id
    $rec.appPid = $appPid
    Note $timeline "GTBox 启动 PID=$appPid（隔离 data=$data；APPDATA=$($envMap.APPDATA)）"
    $swApp = [Diagnostics.Stopwatch]::StartNew()
    while ($swApp.Elapsed.TotalSeconds -lt 35) {
        if ($app.HasExited) { break }
        $ws = @([CompatTriage.WinProbe]::WindowsOf($appPid) | Where-Object { $_.visible -and $_.rect[2] -gt 400 -and $_.rect[3] -gt 250 })
        $m = $ws | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1
        if ($m) { $main = $m; break }
        Start-Sleep -Milliseconds 300
    }
    if (-not $main) { throw "未等到 GTBox 主窗口（appExited=$($app.HasExited)）" }
    $rec.main = $main
    Note $timeline ("主窗出现 t+{0:0.0}s：{1}" -f $swApp.Elapsed.TotalSeconds, (Get-WinText $main))
    Start-Sleep -Milliseconds 2000
    $mainPng = Join-Path $ev '00-main.png'
    [void][CompatTriage.WinProbe]::Capture([IntPtr]$main.hwndValue, $mainPng, $true)
    $mainBtns = @(Get-UiaAll $main.hwndValue | Where-Object { $_.type -eq 'Button' -and $_.name } | ForEach-Object { $_.name })
    Save-Json (Join-Path $ev '00-main-buttons.json') $mainBtns
    $clicked = Invoke-UiaButton $main.hwndValue '注入运行' 8
    $rec.clickedInjectRun = $clicked
    Note $timeline "UIA 点击「注入运行」=$clicked；开始等待宿主/嵌入…"
    if (-not $clicked) { throw ('未找到/未点中「注入运行」按钮；当前按钮：' + ($mainBtns -join ' | ')) }
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $hostSeen = $null; $hostAt = -1.0; $embSeen = $null; $embAt = -1.0; $procAt = -1.0
    $seenHostSigs = @{}; $seenDialogs = @{}; $observed = $false
    $mainWasMinimized = $false
    while ($sw.Elapsed.TotalSeconds -lt $WaitSec) {
        $gtWins = Get-NewTopWindows $appPid $main.hwnd -ErrorAction SilentlyContinue
        foreach ($w in $gtWins) {
            if ($w.title -eq 'GTBox 覆盖层') {
                if (-not $rec.overlay) { $rec.overlay = $w; Note $timeline ("t+{0:0.0}s 出现覆盖层窗口：{1}" -f $sw.Elapsed.TotalSeconds, (Get-WinText $w)) }
                continue
            }
            $sig = "$($w.hwnd)|$($w.title)|$($w.cls)|$($w.rect -join ',')"
            if (-not $seenHostSigs.ContainsKey($sig)) {
                $seenHostSigs[$sig] = $true
                $rec.hostWindowsSeen += [ordered]@{ atSec = [math]::Round($sw.Elapsed.TotalSeconds, 1); hwnd = $w.hwnd; cls = $w.cls; title = $w.title; rect = $w.rect; pid = $w.pid; owner = $w.owner }
                Note $timeline ("t+{0:0.0}s GTBox 顶层新窗口：{1}" -f $sw.Elapsed.TotalSeconds, (Get-WinText $w))
            }
            if ($w.title -like 'GTBox · *' -and -not $hostSeen) { $hostSeen = $w; $hostAt = $sw.Elapsed.TotalSeconds; $rec.host = $w }
            if ($w.cls -eq '#32770' -or $w.title -match '错误|Error|失败|提示|确认|警告') {
                if (-not $seenDialogs.ContainsKey($w.hwnd)) {
                    $seenDialogs[$w.hwnd] = $true
                    $u = @(Get-UiaAll $w.hwndValue)
                    $di = [ordered]@{ atSec = [math]::Round($sw.Elapsed.TotalSeconds, 1); hwnd = $w.hwnd; cls = $w.cls; title = $w.title; rect = $w.rect; uiaTexts = @($u | Where-Object { $_.name } | ForEach-Object { "[$($_.type)] $($_.name)" } | Select-Object -First 30) }
                    $rec.dialogs += $di
                    Note $timeline ("t+{0:0.0}s GTBox 出现可能对话框：'{1}' 文本={2}" -f $sw.Elapsed.TotalSeconds, $w.title, ($di.uiaTexts -join ' || '))
                }
            }
        }
        if ($sw.Elapsed.TotalSeconds -ge 0.8) {
            $newProcs = @(Get-GameProcs $s.dstRoot $trackedGamePids)
            foreach ($np in $newProcs) {
                $trackedGamePids += [int]$np.ProcessId
                $trackedGamePids = @($trackedGamePids | Select-Object -Unique)
                $rec.gameProcs += [ordered]@{ atSec = [math]::Round($sw.Elapsed.TotalSeconds, 1); pid = [int]$np.ProcessId; ppid = [int]$np.ParentProcessId; name = $np.Name; path = $np.ExecutablePath; cmd = $np.CommandLine }
                Note $timeline ("t+{0:0.0}s 游戏进程出现：PID={1} parent={2} name={3} path='{4}' cmd='{5}'" -f $sw.Elapsed.TotalSeconds, $np.ProcessId, $np.ParentProcessId, $np.Name, $np.ExecutablePath, ([string]$np.CommandLine).Substring(0, [Math]::Min(220, ([string]$np.CommandLine).Length)))
                if ($procAt -lt 0) { $procAt = $sw.Elapsed.TotalSeconds }
            }
        }
        if ($hostSeen -and -not $embSeen) {
            $kids = @([CompatTriage.WinProbe]::ChildrenOf($hostSeen.hwndValue) | Where-Object { $_.visible -and $_.rect[2] -gt 150 -and $_.rect[3] -gt 100 })
            $gameKids = @($kids | Where-Object { $_.pid -ne $appPid -or $_.cls -match 'Chrome_WidgetWin|Chrome_RenderWidget|WebView' })
            if ($gameKids.Count -gt 0) {
                $embSeen = $gameKids | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1
                $embAt = $sw.Elapsed.TotalSeconds; $rec.embedded = $embSeen
                Note $timeline ("t+{0:0.0}s 宿主子窗（嵌入/WebView）：{1}" -f $sw.Elapsed.TotalSeconds, (Get-WinText $embSeen))
            }
        }
        if ($hostSeen -and -not $observed -and $sw.Elapsed.TotalSeconds -ge $hostAt + $ObserveSec) {
            $observed = $true
            # 重新取当前全部窗口与子窗，留运行中快照
            $allGt = @([CompatTriage.WinProbe]::WindowsOf($appPid) | Where-Object { $_.visible })
            $hostNow = $allGt | Where-Object { $_.title -like 'GTBox · *' } | Select-Object -First 1
            $snap = [ordered]@{ atSec = [math]::Round($sw.Elapsed.TotalSeconds, 1); gtTopWindows = $allGt; hostChildren = @(); foreground = [CompatTriage.WinProbe]::Hex([CompatTriage.WinProbe]::GetForegroundWindow()) }
            if ($hostNow) { $snap.hostChildren = @([CompatTriage.WinProbe]::ChildrenOf($hostNow.hwndValue) | Where-Object { $_.visible -and $_.rect[2] -gt 20 }) }
            Save-Json (Join-Path $ev '03-running-snapshot.json') $snap
            if ($hostNow) {
                $hPng = Join-Path $ev '03-host.png'
                if ([CompatTriage.WinProbe]::Capture([IntPtr]$hostNow.hwndValue, $hPng, $true)) {
                    $st = [CompatTriage.WinProbe]::Stats($hPng); $oc = Invoke-Ocr $hPng 'zh-Hans-CN'
                    Write-Utf8 (Join-Path $ev '03-host.ocr.txt') $oc.raw
                    $rec.screenshot = $hPng; $rec.ocrText = $oc.text; $rec.pixels = $st
                    Note $timeline ("t+{0:0.0}s 宿主截图 meanLuma={1} std={2} darkRatio={3} colors={4}; OCR(len={5})={6}" -f $sw.Elapsed.TotalSeconds, $st.meanLuma, $st.stdLuma, $st.darkRatio, $st.distinctColors, $oc.text.Length, ($oc.text.Substring(0, [Math]::Min(240, $oc.text.Length))))
                }
                $hu = @(Get-UiaAll $hostNow.hwndValue)
                Save-Json (Join-Path $ev '03-host.uia.json') $hu
                $hbtns = @($hu | Where-Object { $_.type -eq 'Button' -and $_.name } | ForEach-Object { $_.name } | Select-Object -Unique)
                $htexts = @($hu | Where-Object { $_.type -eq 'Text' -and $_.name } | ForEach-Object { $_.name } | Select-Object -Unique -First 60)
                Note $timeline ("宿主按钮：" + ($hbtns -join ' | '))
                Note $timeline ("宿主文本前60：" + ($htexts -join ' | '))
            }
            # 非 Native 模式（Electron 独立窗口）或内置宿主没抓到子窗时，截游戏进程的主窗口
            if (-not $hostNow) {
                $gpWins = @()
                foreach ($gid in $trackedGamePids) { $gpWins += @([CompatTriage.WinProbe]::WindowsOf($gid) | Where-Object { $_.visible -and $_.rect[2] -gt 150 -and $_.rect[3] -gt 100 }) }
                $gw = $gpWins | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1
                if ($gw) {
                    $gPng = Join-Path $ev '03-game.png'
                    if ([CompatTriage.WinProbe]::Capture([IntPtr]$gw.hwndValue, $gPng, $true)) {
                        $st = [CompatTriage.WinProbe]::Stats($gPng); $oc = Invoke-Ocr $gPng 'zh-Hans-CN'
                        Write-Utf8 (Join-Path $ev '03-game.ocr.txt') $oc.raw
                        $rec.screenshot = $gPng; $rec.ocrText = $oc.text; $rec.pixels = $st
                        Note $timeline ("t+{0:0.0}s 游戏独立窗口截图 meanLuma={1} std={2} darkRatio={3}; OCR(len={4})={5}" -f $sw.Elapsed.TotalSeconds, $st.meanLuma, $st.stdLuma, $st.darkRatio, $oc.text.Length, ($oc.text.Substring(0, [Math]::Min(240, $oc.text.Length))))
                        if (-not $rec.window) { $rec.window = $gw }
                    }
                }
            }
        }
        # 无宿主且游戏进程已全部退出 → 提前结束等待
        if ($sw.Elapsed.TotalSeconds -gt 3 -and -not $hostSeen) {
            $alive = @(Get-OurLivePids $trackedGamePids $s.dstRoot)
            if ($trackedGamePids.Count -gt 0 -and $alive.Count -eq 0) {
                Note $timeline ("t+{0:0.0}s 游戏进程在宿主出现前已全部退出；停止等待" -f $sw.Elapsed.TotalSeconds)
                break
            }
        }
        if ($observed -and $rec.host) { break }
        Start-Sleep -Milliseconds 300
    }
    $rec.wait = [ordered]@{ elapsedSec = [math]::Round($sw.Elapsed.TotalSeconds, 2); hostAtSec = $hostAt; embeddedAtSec = $embAt; firstGameProcAtSec = $procAt; observed = $observed }
    $rec.hostSeen = ($null -ne $rec.host); $rec.embeddedSeen = ($null -ne $rec.embedded)
    if (-not $hostSeen -and -not $rec.overlay) {
        $aliveG = @(Get-OurLivePids $trackedGamePids $s.dstRoot)
        $rec.status = if ($trackedGamePids.Count -eq 0) { 'no-host-no-game-proc' } elseif ($aliveG.Count -eq 0) { 'game-exited-no-host' } else { 'game-alive-no-host' }
        Note $timeline "等待结束未出现宿主窗口；status=$($rec.status)；aliveGamePids=$($aliveG -join ',')"
    } else { $rec.status = 'ran' }
    # 保存当前（关闭前）窗口列表 + 进程列表 + 日志
    $winDump = [ordered]@{ gtTop = @([CompatTriage.WinProbe]::WindowsOf($appPid) | Where-Object { $_.visible }); others = @() }
    foreach ($gid in $trackedGamePids) { $winDump.others += @([CompatTriage.WinProbe]::WindowsOf($gid)) }
    Save-Json (Join-Path $ev '04-before-close.windows.json') $winDump
    $procDump = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -eq $appPid -or ($_.ExecutablePath -and $_.ExecutablePath.StartsWith($s.dstRoot, [StringComparison]::OrdinalIgnoreCase)) } | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine)
    Save-Json (Join-Path $ev '04-before-close.processes.json') $procDump
    $logs = @(Get-ChildItem -LiteralPath (Join-Path $data 'logs') -Filter *.log -ErrorAction SilentlyContinue)
    if ($logs.Count -gt 0) {
        New-Item -ItemType Directory -Force -Path (Join-Path $ev 'data-logs') | Out-Null
        foreach ($lf in $logs) { Copy-Item -LiteralPath $lf.FullName -Destination (Join-Path (Join-Path $ev 'data-logs') $lf.Name) -Force }
        $logTail = ($logs | ForEach-Object { Get-Content -LiteralPath $_.FullName -Encoding UTF8 -Tail 80 }) -join "`n"
        Write-Utf8 (Join-Path $ev 'gtbox-log-tail.txt') $logTail
        Note $timeline ("GTBox 日志尾(最后30行)：`n" + (($logTail -split "`r?`n" | Select-Object -Last 30) -join "`n"))
    }
    # ===== 关闭测试 =====
    if (-not $KeepOpen) {
        $cs = $rec.close
        $cs['closeMode'] = $CloseMode
        $hostBefore = @([CompatTriage.WinProbe]::WindowsOf($appPid) | Where-Object { $_.visible -and $_.title -like 'GTBox · *' } | Select-Object -First 1)
        $overlayBefore = @([CompatTriage.WinProbe]::WindowsOf($appPid) | Where-Object { $_.visible -and $_.title -eq 'GTBox 覆盖层' } | Select-Object -First 1)
        $ourBefore = @(Get-OurLivePids $trackedGamePids $s.dstRoot)
        $cs['gamePidsBeforeClose'] = $ourBefore
        $closeAction = $false; $closeTarget = ''
        if ($CloseMode -eq 'game' -and $ourBefore.Count -gt 0) {
            # 首选给嵌入后的游戏窗口（宿主子窗）发 WM_CLOSE；Electron 时游戏窗口为独立顶层（也属于游戏 pid）
            $gameTargets = @()
            if ($hostBefore.Count -gt 0) { $gameTargets += @([CompatTriage.WinProbe]::ChildrenOf($hostBefore[0].hwndValue) | Where-Object { $_.visible -and ($ourBefore -contains [int]$_.pid) -and $_.rect[2] -gt 100 -and $_.rect[3] -gt 80 }) }
            foreach ($gid in $ourBefore) { $gameTargets += @([CompatTriage.WinProbe]::WindowsOf($gid) | Where-Object { $_.visible -and $_.rect[2] -gt 100 -and $_.rect[3] -gt 80 }) }
            $gt = $gameTargets | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1
            if ($gt) {
                $closeAction = [CompatTriage.WinProbe]::CloseWindow($gt.hwndValue); $closeTarget = "game-window $($gt.hwnd) pid=$($gt.pid) cls='$($gt.cls)' title='$($gt.title)'"
            }
        }
        if (-not $closeAction -and $hostBefore.Count -gt 0) {
            $hb = $hostBefore[0]
            $closeAction = Invoke-UiaButton $hb.hwndValue '关闭' 2
            if ($closeAction) { $closeTarget = "host-UIA-关闭 $($hb.hwnd)" }
            else { $closeAction = [CompatTriage.WinProbe]::CloseWindow($hb.hwndValue); $closeTarget = "host-WM_CLOSE $($hb.hwnd)" }
            $CloseMode = 'host'
        } elseif (-not $closeAction -and $overlayBefore.Count -gt 0) {
            $ovb = $overlayBefore[0]
            $closeAction = Invoke-UiaButton $ovb.hwndValue '关闭' 2
            if (-not $closeAction) { $closeAction = [CompatTriage.WinProbe]::CloseWindow($ovb.hwndValue) }
            $closeTarget = "overlay-close $($ovb.hwnd)"
        } elseif (-not $closeAction) {
            $closeAction = Invoke-UiaButton $main.hwndValue '关闭窗口' 2
            $closeTarget = 'main-关闭窗口'
        }
        $cs['action'] = $closeTarget; $cs['sent'] = $closeAction; $cs['actionAt'] = Now-Iso
        Note $timeline "关闭测试：$closeTarget（sent=$closeAction），closeMode=$CloseMode"
        $swc = [Diagnostics.Stopwatch]::StartNew()
        $hostGoneMs = -1; $gameGoneMs = -1; $fgMs = -1; $confirmSeen = @()
        $confirmClicked = @{}
        while ($swc.Elapsed.TotalSeconds -lt 10) {
            $aliveNow = @(Get-OurLivePids $trackedGamePids $s.dstRoot)
            if ($gameGoneMs -lt 0 -and $aliveNow.Count -eq 0 -and $ourBefore.Count -gt 0) { $gameGoneMs = [int]$swc.ElapsedMilliseconds }
            $hostAlive = $false
            foreach ($hb in $hostBefore) { if ([CompatTriage.WinProbe]::IsWindow([IntPtr]$hb.hwndValue)) { $hostAlive = $true } }
            if ($hostGoneMs -lt 0 -and $hostBefore.Count -gt 0 -and -not $hostAlive) { $hostGoneMs = [int]$swc.ElapsedMilliseconds }
            if ($gameGoneMs -lt 0 -and $CloseMode -eq 'game' -and $ourBefore.Count -gt 0 -and -not $ConfirmGameClose) {
                # 游戏没退：看是否弹了游戏自身的退出确认对话框（记录，不自动点）
                $dlgs = @()
                foreach ($gid in $aliveNow) { $dlgs += @([CompatTriage.WinProbe]::WindowsOf($gid) | Where-Object { $_.visible -and $_.cls -eq '#32770' }) }
                foreach ($d in $dlgs) {
                    if (-not $confirmClicked.ContainsKey($d.hwnd)) {
                        $confirmClicked[$d.hwnd] = $true
                        $di = Get-DialogInfo $d
                        $confirmSeen += $di
                        Note $timeline ("t+{0}ms 游戏关闭时弹出确认框：'{1}' text='{2}' decoded='{3}' buttons=[{4}]" -f $swc.ElapsedMilliseconds, $d.title, (($di.texts -join ' / ') -replace "`r?`n", ' '), (($di.decodedJa) -replace "`r?`n", ' '), (($di.buttons | ForEach-Object { $_.text }) -join ','))
                    }
                }
            }
            $fg = [CompatTriage.WinProbe]::GetForegroundWindow()
            $mainNow = [CompatTriage.WinProbe]::Info([IntPtr]$main.hwndValue, $true)
            if ($fgMs -lt 0 -and $mainNow.visible -and -not $mainNow.iconic -and $fg.ToInt64() -eq $main.hwndValue) { $fgMs = [int]$swc.ElapsedMilliseconds }
            $aliveGt = $false
            try { $aliveGt = -not $app.HasExited } catch { }
            if (($CloseMode -eq 'game' -and $gameGoneMs -ge 0 -and $hostGoneMs -ge 0 -and $fgMs -ge 0) -or ($CloseMode -ne 'game' -and $gameGoneMs -ge 0 -and $fgMs -ge 0 -and -not $aliveGt)) { break }
            Start-Sleep -Milliseconds 100
        }
        $cs['observeMs'] = [int]$swc.ElapsedMilliseconds
        $cs['gameGoneMs'] = $gameGoneMs; $cs['hostGoneMs'] = $hostGoneMs; $cs['mainForegroundMs'] = $fgMs
        $cs['gameConfirmDialogs'] = @($confirmSeen)
        $cs['gameExitedAfterGameClose'] = ($gameGoneMs -ge 0)
        $cs['hostExitedAfterGameClose'] = ($hostGoneMs -ge 0)
        $cs['returnedToMain'] = ($fgMs -ge 0)
        $aliveAfter = @(Get-OurLivePids $trackedGamePids $s.dstRoot)
        $cs['aliveGamePidsAfter'] = $aliveAfter
        $mainInfo = [CompatTriage.WinProbe]::Info([IntPtr]$main.hwndValue, $true)
        $fgInfo = [CompatTriage.WinProbe]::Info([CompatTriage.WinProbe]::GetForegroundWindow(), $true)
        $cs['mainAfter'] = [ordered]@{ visible = $mainInfo.visible; iconic = $mainInfo.iconic; enabled = $mainInfo.enabled; isForeground = ($fgInfo.hwnd -eq $mainInfo.hwnd) }
        $cs['foregroundAfter'] = [ordered]@{ hwnd = $fgInfo.hwnd; pid = $fgInfo.pid; process = $fgInfo.process; title = $fgInfo.title }
        $cs['hostStillAlive'] = @($hostBefore | Where-Object { [CompatTriage.WinProbe]::IsWindow([IntPtr]$_.hwndValue) } | ForEach-Object { $_.hwnd })
        Note $timeline ("关闭观察：gameGoneMs={0} hostGoneMs={1} mainForegroundMs={2} mainAfter.visible={3} iconic={4} isForeground={5} fg='{6}' pid={7}; aliveGamePids={8}; hostStillAlive={9}" -f $gameGoneMs, $hostGoneMs, $fgMs, $mainInfo.visible, $mainInfo.iconic, $cs.mainAfter.isForeground, $fgInfo.title, $fgInfo.pid, ($aliveAfter -join ','), ($cs.hostStillAlive -join ','))
        $afterPng = Join-Path $ev '05-after-close.png'
        if ($mainInfo.visible) {
            [void][CompatTriage.WinProbe]::Capture([IntPtr]$main.hwndValue, $afterPng, $true)
            $afterBtns = @(Get-UiaAll $main.hwndValue | Where-Object { $_.type -eq 'Button' -and $_.name } | ForEach-Object { $_.name })
            $cs['mainButtonsAfterCount'] = $afterBtns.Count
            Note $timeline ("关闭后主窗按钮数=$($afterBtns.Count)；主窗仍存活=$(-not $app.HasExited)")
        }
        # 第二轮（仅当第一轮是 game 且游戏未退出或宿主仍在）：关闭宿主以模拟用户关闭宿主窗口
        if ($CloseMode -eq 'game' -and ($aliveAfter.Count -gt 0 -or @($cs.hostStillAlive).Count -gt 0)) {
            $hb = @([CompatTriage.WinProbe]::WindowsOf($appPid) | Where-Object { $_.visible -and $_.title -like 'GTBox · *' } | Select-Object -First 1)
            if ($hb.Count -gt 0) {
                $r = Invoke-UiaButton $hb[0].hwndValue '关闭' 2
                if (-not $r) { $r = [CompatTriage.WinProbe]::CloseWindow($hb[0].hwndValue) }
                Note $timeline "第二轮：关闭宿主 $($hb[0].hwnd)（UIA/ WM_CLOSE sent=$r）"
                $sw2 = [Diagnostics.Stopwatch]::StartNew(); $g2 = -1; $fg2 = -1
                while ($sw2.Elapsed.TotalSeconds -lt 8) {
                    $a2 = @(Get-OurLivePids $trackedGamePids $s.dstRoot)
                    if ($g2 -lt 0 -and $a2.Count -eq 0) { $g2 = [int]$sw2.ElapsedMilliseconds }
                    $fg = [CompatTriage.WinProbe]::GetForegroundWindow(); $mi = [CompatTriage.WinProbe]::Info([IntPtr]$main.hwndValue, $true)
                    if ($fg2 -lt 0 -and $mi.visible -and -not $mi.iconic -and $fg.ToInt64() -eq $main.hwndValue) { $fg2 = [int]$sw2.ElapsedMilliseconds }
                    if ($g2 -ge 0 -and $fg2 -ge 0) { break }
                    Start-Sleep -Milliseconds 100
                }
                $cs['secondRoundHostClose'] = [ordered]@{ gameGoneMs = $g2; mainForegroundMs = $fg2; aliveGamePidsAfter = @(Get-OurLivePids $trackedGamePids $s.dstRoot) }
                Note $timeline "第二轮关闭宿主后：gameGoneMs=$g2 mainForegroundMs=$fg2 activeGame=$(@(Get-OurLivePids $trackedGamePids $s.dstRoot) -join ',')"
            } else { Note $timeline '第二轮：宿主窗口已不存在，无需关闭' }
        }
    }
}
catch {
    $rec.error = $_.Exception.ToString()
    if ($rec.status -eq 'pending') { $rec.status = 'script-error' }
    Note $timeline ("脚本异常：" + $_.Exception.Message + " @ " + $_.InvocationInfo.PositionMessage + " STACK " + $_.ScriptStackTrace)
}
finally {
    $leftPids = @(Get-OurLivePids ($trackedGamePids + @($appPid)) $s.dstRoot)
    if (-not $KeepOpen) {
        foreach ($id in $leftPids) { try { Stop-Process -Id $id -Force -ErrorAction SilentlyContinue } catch { } }
        foreach ($ep in @(Get-GameProcs $s.dstRoot @())) { try { Stop-Process -Id ([int]$ep.ProcessId) -Force -ErrorAction SilentlyContinue; $leftPids += [int]$ep.ProcessId } catch { } }
        if ($appPid -and -not $app.HasExited) {
            [void][CompatTriage.WinProbe]::PostMessage([IntPtr]$main.hwndValue, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
            if (-not $app.WaitForExit(1800)) { try { [void](Stop-OurTree $appPid $script:TriageRoot); } catch { } }
        }
    }
    $logs2 = @(Get-ChildItem -LiteralPath (Join-Path $data 'logs') -Filter *.log -ErrorAction SilentlyContinue)
    if ($logs2.Count -gt 0) {
        New-Item -ItemType Directory -Force -Path (Join-Path $ev 'data-logs') | Out-Null
        foreach ($lf in $logs2) { Copy-Item -LiteralPath $lf.FullName -Destination (Join-Path (Join-Path $ev 'data-logs') $lf.Name) -Force }
    }
    $rec.finishedAt = Now-Iso; $rec.leftPidsByFinally = @($leftPids)
    try { Save-Json (Join-Path $ev 'result.json') $rec } catch { }
    try { Write-Utf8 (Join-Path $ev 'timeline.txt') (($timeline -join "`n") + "`n") } catch { }
}
