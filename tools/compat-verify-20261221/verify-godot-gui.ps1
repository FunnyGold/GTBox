#requires -Version 5.1
# 真实 UIA 点击 Debug GTBox 1.87.21 游戏卡片的「注入运行」，验收 Godot 安全运行副本 GUI 接线。
# 只操作隔离数据 main-gui-godot\data 与隔离运行副本；不写原件、不碰 H 数据。
param(
    [string]$ExePath = 'E:\Downloads\DeepSeek\GTBox\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe',
    [string]$Base = 'E:\Downloads\DeepSeek\gtbox-compat-20261221',
    [string]$Tag = 'godot-gui-integration'
)
. 'E:\Downloads\DeepSeek\GTBox\tools\compat-embed\common.ps1'
$mg = Join-Path $Base 'main-gui-godot'
$data = Join-Path $mg 'data'
$ev = Join-Path $mg "evidence\$Tag"
if (Test-Path -LiteralPath $ev) { Remove-Item -LiteralPath $ev -Recurse -Force }
[void](New-Item -ItemType Directory -Force -Path $ev)
$gameId = '661cf2e5d3e0c701fb960fe09d6e1469'
$runDir = Join-Path $data "godot-run\$gameId"
$pristineDir = Join-Path $Base 'godot\work\pone-pristine'
$timeline = New-Object System.Collections.ArrayList
function Note([string]$m) { [void]$timeline.Add("$(Now-Str) $m"); Log $m }

function Get-UiaDump([int]$gtboxPid) {
    $rows = New-Object System.Collections.ArrayList
    foreach ($w in [EmbedProbe.NativeProbe]::WindowsOf($gtboxPid)) {
        if (-not $w.visible) { continue }
        try { $els = @(Get-UiaElements -hwndValue $w.hwndValue) } catch { $els = @() }
        foreach ($e in $els) {
            if (-not $e.name -and $e.type -notin @('Edit', 'Document')) { continue }
            [void]$rows.Add([ordered]@{ window = $w.title; hwnd = $w.hwnd; type = $e.type; name = $e.name; aid = $e.aid; offscreen = $e.offscreen; enabled = $e.enabled; rect = "$($e.left),$($e.top),$($e.width),$($e.height)" })
        }
    }
    return @($rows)
}
function Find-UiaLines($dump, [string[]]$needles) {
    $hit = @()
    foreach ($r in $dump) { foreach ($n in $needles) { if ($r.name -and $r.name.Contains($n)) { $hit += "[$($r.window)|$($r.type)|off=$($r.offscreen)] $($r.name)"; break } } }
    return @($hit | Select-Object -Unique)
}
function Get-ForegroundTrace([int]$ms) {
    $trace = New-Object System.Collections.ArrayList
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $ms) {
        $fgh = [EmbedProbe.NativeProbe]::GetForegroundWindow()
        $fi = [EmbedProbe.NativeProbe]::Info($fgh, $true)
        $line = "fg=$($fi.hwnd) pid=$($fi.pid)($($fi.process)) title='$($fi.title)'"
        if ($trace.Count -eq 0 -or ($trace[$trace.Count - 1] -notmatch [regex]::Escape("fg=$($fi.hwnd) "))) { [void]$trace.Add("$(Now-Str) $line") }
        Start-Sleep -Milliseconds 100
    }
    return @($trace)
}

$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $ExePath
$psi.WorkingDirectory = Split-Path -Parent $ExePath
$psi.UseShellExecute = $false
$psi.EnvironmentVariables['GTBOX_DATA_DIR'] = $data
$psi.EnvironmentVariables['GTBOX_NEWFRONT_PAGE'] = '0'
$psi.EnvironmentVariables['APPDATA'] = (Join-Path $mg 'runtime\appdata')
$psi.EnvironmentVariables['LOCALAPPDATA'] = (Join-Path $mg 'runtime\localappdata')
$baselinePone = @(Get-Process -Name 'pone' -ErrorAction SilentlyContinue | ForEach-Object { $_.Id })
Note ("基线 pone PID: [" + ($baselinePone -join ',') + "]；隔离数据=$data；APPDATA=$($psi.EnvironmentVariables['APPDATA'])")
$p = $null
$newPids = New-Object System.Collections.ArrayList
$summary = [ordered]@{ at = (Get-Date).ToString('o'); exe = $ExePath; data = $data; cycles = @() }
try {
    $p = [System.Diagnostics.Process]::Start($psi)
    Note "启动 Debug GTBox PID=$($p.Id)"
    $main = Get-MainWindow -appPid $p.Id -timeoutSec 40
    if (-not $main) { throw '未等到 GTBox 主窗口' }
    Note "主窗出现 hwnd=$($main.hwnd) title='$($main.title)' rect=$($main.rect -join ',')"
    Start-Sleep -Milliseconds 1800
    $mainDump = @(Get-UiaDump $p.Id)
    Save-Json "$ev\01-main-elements.json" @($mainDump)
    $buttons = @($mainDump | Where-Object { $_.type -eq 'Button' -and $_.name } | ForEach-Object { $_.name } | Select-Object -Unique)
    Note ("主窗按钮：" + ($buttons -join ' | '))
    Save-Json "$ev\01-main-buttons.json" @($buttons)

    for ($cycle = 1; $cycle -le 2; $cycle++) {
        $cs = [ordered]@{ cycle = $cycle }
        Note "===== 第 $cycle 轮：点击「注入运行」 ====="
        Start-Sleep -Milliseconds 600
        $ok = Invoke-UiaButton -hwndValue $main.hwndValue -name '注入运行' -timeoutSec 20
        $cs.clicked = $ok
        if (-not $ok) { Note '未找到/未点中「注入运行」按钮'; break }
        $cs.clickedAt = (Get-Date).ToString('o')
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $hostWin = $null; $pone = $null; $embedded = $null; $lastSig = ''; $dialogDumped = $false; $prepDumped = $false; $cycleTexts = @()
        $cycleEv = "$ev\cycle$cycle"
        [void](New-Item -ItemType Directory -Force -Path $cycleEv)
        while ($sw.Elapsed.TotalSeconds -lt 55) {
            $winsAll = [EmbedProbe.NativeProbe]::WindowsOf($p.Id)
            $wins = @($winsAll | Where-Object { $_.visible })
            $sig = (@($wins | Sort-Object hwnd | ForEach-Object { "$($_.hwnd)|$($_.title)|$($_.rect -join ',')" }) -join ' ; ')
            if ($sig -ne $lastSig) { Note ("t+{0:0.0}s 可见顶层窗口：{1}" -f $sw.Elapsed.TotalSeconds, $sig); $lastSig = $sig }
            if (-not $hostWin) {
                $hw = $wins | Where-Object { $_.title -like 'GTBox · *' } | Select-Object -First 1
                if ($hw) { $hostWin = $hw; $cs.hostAppearedMs = [int]$sw.ElapsedMilliseconds; Note ("宿主窗口出现 t+{0:0.0}s hwnd={1} title='{2}' rect={3}" -f $sw.Elapsed.TotalSeconds, $hw.hwnd, $hw.title, ($hw.rect -join ',')) }
            }
            # 任何既非主窗、非宿主、非覆盖层的可见顶层窗口 → 可能是对话框，留证据
            if (-not $dialogDumped) {
                $maybe = @($wins | Where-Object { $_.hwnd -ne $main.hwnd -and $_.title -notlike 'GTBox · *' -and $_.title -ne 'GTBox 覆盖层' -and $_.rect[2] -gt 40 -and $_.rect[3] -gt 40 -and $_.title })
                if ($maybe.Count -gt 0) {
                    $dialogDumped = $true
                    Note ("检测到其他可见窗口（可能对话框）：" + (($maybe | ForEach-Object { "$($_.hwnd) '$($_.title)' $($_.rect -join ',')" }) -join ' ; '))
                    Save-Json "$cycleEv\possible-dialog.windows.json" @($maybe)
                    $dd = @(Get-UiaDump $p.Id)
                    Save-Json "$cycleEv\possible-dialog.uia.json" @($dd)
                    $dtext = @($dd | Where-Object { $_.window -notlike 'GTBox — *' -and $_.name } | ForEach-Object { "[$($_.window)|$($_.type)] $($_.name)" })
                    Note ("可能对话框文本（前30行）：" + (($dtext | Select-Object -First 30) -join ' || '))
                }
            }
            if (-not $pone) {
                $np = @(Get-Process -Name 'pone' -ErrorAction SilentlyContinue | Where-Object { $baselinePone -notcontains $_.Id })
                if ($np.Count -gt 0) {
                    $first = $np | Select-Object -First 1
                    $cim = Get-CimInstance Win32_Process -Filter "ProcessId=$($first.Id)"
                    $pone = [ordered]@{
                        at = (Get-Date).ToString('o'); sinceClickMs = [int]$sw.ElapsedMilliseconds; pid = $first.Id
                        path = $first.Path; startTime = $first.StartTime.ToString('o'); cimExecutablePath = $cim.ExecutablePath; commandLine = $cim.CommandLine; parentPid = $cim.ParentProcessId
                        isUnderRunCopy = ($first.Path -eq (Join-Path $runDir 'pone.exe'))
                    }
                    [void]$newPids.Add($first.Id)
                    $cs.pone = $pone
                    Note ("t+{0:0.0}s 游戏进程出现 PID={1} Path='{2}' isUnderRunCopy={3} cmd='{4}'" -f $sw.Elapsed.TotalSeconds, $first.Id, $first.Path, $pone.isUnderRunCopy, $cim.CommandLine)
                    Save-Json "$cycleEv\pone-process.json" $pone
                }
            }
            if ($hostWin -and -not $embedded) {
                $kids = @([EmbedProbe.NativeProbe]::ChildrenOf($hostWin.hwndValue) | Where-Object { $_.visible -and ($_.cls -eq 'Engine' -or ($pone -and $_.pid -eq $pone.pid)) -and $_.rect[2] -gt 200 })
                if ($kids.Count -gt 0) {
                    $embedded = $kids | Select-Object -First 1
                    $cs.embeddedAppearedMs = [int]$sw.ElapsedMilliseconds; $cs.embedded = $embedded
                    Note ("t+{0:0.0}s 游戏窗口已嵌入宿主：hwnd={1} pid={2}({3}) cls='{4}' title='{5}' parent={6} rect={7}" -f $sw.Elapsed.TotalSeconds, $embedded.hwnd, $embedded.pid, $embedded.process, $embedded.cls, $embedded.title, $embedded.parent, ($embedded.rect -join ','))
                }
            }
            if ($hostWin -and -not $prepDumped -and $pone -and $sw.Elapsed.TotalSeconds -gt 2.5) {
                $dump = @(Get-UiaDump $p.Id)
                $hit = @(Find-UiaLines $dump @('翻译准备', '安全运行副本', '运行时翻译', '先写回', '边界', '.gdc', '纯文本'))
                if ($hit.Count -gt 0) {
                    $prepDumped = $true
                    Note ("UIA 文本命中（t+{0:0.0}s，{1} 行）：" -f $sw.Elapsed.TotalSeconds, $hit.Count)
                    foreach ($h in ($hit | Select-Object -First 20)) { Note ("  UIA: " + $h.Substring(0, [Math]::Min(360, $h.Length))) }
                    Save-Json "$cycleEv\02-uia-texts-with-prep.json" @($hit)
                    Save-Json "$cycleEv\02-uia-all.json" @($dump)
                }
            }
            if ($hostWin -and $pone -and $embedded -and $sw.Elapsed.TotalSeconds -ge 3.5) {
                if (-not $prepDumped) {
                    $dump = @(Get-UiaDump $p.Id)
                    Save-Json "$cycleEv\02-uia-all.json" @($dump)
                    $hit = @(Find-UiaLines $dump @('翻译准备', '安全运行副本', '运行时翻译', '先写回', '边界', '.gdc', '纯文本'))
                    if ($hit.Count -eq 0) { Note 'UIA 树未直接暴露宿主日志文本（未命中关键词），继续用文件/进程/meta 取证' }
                    else { $prepDumped = $true; Save-Json "$cycleEv\02-uia-texts-with-prep.json" @($hit) }
                }
                break
            }
            Start-Sleep -Milliseconds 350
        }
        $cs.observeSeconds = [Math]::Round($sw.Elapsed.TotalSeconds, 1)
        # 运行中快照
        $snap = Get-WinSnapshot -focusPids @([int]$p.Id) -IncludeChildren
        Save-Json "$cycleEv\03-running.windows.json" $snap
        Write-Utf8 "$cycleEv\03-running.windows.txt" ((Format-WinTable $snap) -join "`n")
        $uiaNow = @(Get-UiaDump $p.Id)
        Save-Json "$cycleEv\03-running.uia.json" @($uiaNow)
        $hitNow = @(Find-UiaLines $uiaNow @('翻译准备', '安全运行副本', '运行时翻译', '先写回', '边界', '.gdc', '纯文本', 'GodotRunCopy', 'Godot：'))
        if ($hitNow.Count -gt 0) { Save-Json "$cycleEv\03-running.uia-keylines.json" @($hitNow); Note ("运行中 UIA 关键词命中 " + $hitNow.Count + " 行"); foreach ($h in ($hitNow | Select-Object -First 16)) { Note ("  UIA: " + $h.Substring(0, [Math]::Min(400, $h.Length))) } }
        # 进程表（该 GTBox pid 以及全部 pone 进程）
        $allProcs = @(Get-CimInstance Win32_Process | Where-Object { $_.Name -eq 'pone.exe' -or $_.ProcessId -eq $p.Id } | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine, CreationDate)
        Save-Json "$cycleEv\03-processes.json" @($allProcs)
        $roots = @([EmbedProbe.NativeProbe]::TopWindowsOf([int[]]@($p.Id)) | Where-Object { $_.visible -and $_.title -like 'GTBox*' })
        $cs.runningWindows = @($roots | ForEach-Object { [ordered]@{ hwnd = $_.hwnd; pid = $_.pid; title = $_.title; cls = $_.cls; rect = $_.rect; client = $_.client; clientScreen = $_.clientScreen; owner = $_.owner } })
        Note ("运行中可见 GTBox 顶层窗口：" + (($roots | ForEach-Object { "'$($_.title)'(hwnd=$($_.hwnd), owner=$($_.owner), rect=$($_.rect -join ','))" }) -join ' ; '))
        # 运行副本文件/元数据/日志/哈希
        if (Test-Path -LiteralPath $runDir) {
            $listing = @(Get-ChildItem -LiteralPath $runDir -Force | ForEach-Object { [ordered]@{ Name = $_.Name; Length = $_.Length; LastWriteTime = $_.LastWriteTime.ToString('o'); SHA256 = (Get-FileHash -Algorithm SHA256 -LiteralPath $_.FullName).Hash } })
            Save-Json "$cycleEv\03-run-dir-listing.json" @($listing)
            if (Test-Path -LiteralPath "$runDir\gtbox-run-copy.json") { Copy-Item -LiteralPath "$runDir\gtbox-run-copy.json" -Destination "$cycleEv\03-run-copy-meta.json" -Force; Note ("运行副本 meta: " + ((Get-Content -Raw -Encoding UTF8 -LiteralPath "$runDir\gtbox-run-copy.json") -replace '\s+', ' ')) }
        } else { Note "运行副本目录不存在：$runDir" }
        & (Join-Path $PSScriptRoot 'capture-hashes.ps1') -OutFile "$cycleEv\03-hash-during.json" -Base $Base | Out-Host
        Get-ChildItem -LiteralPath "$data\logs" -Filter *.log -ErrorAction SilentlyContinue | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination "$cycleEv\03-$($_.Name)" -Force }
        if (Test-Path -LiteralPath "$data\logs") { $logText = (@(Get-ChildItem -LiteralPath "$data\logs" -Filter *.log | ForEach-Object { Get-Content -Raw -Encoding UTF8 -LiteralPath $_.FullName }) -join "`n"); Note ("数据日志含'安全运行副本'=" + $logText.Contains('安全运行副本') + "，含'翻译准备'=" + $logText.Contains('翻译准备')) }

        if (-not ($hostWin -and $pone -and $embedded)) { Note ("第 $cycle 轮未达到'宿主+游戏进程+嵌入窗口'全部就绪；停止后续关闭测试。host=$([bool]$hostWin) pone=$([bool]$pone) embedded=$([bool]$embedded)"); $summary.cycles += $cs; break }

        # --- 关闭测试：第1轮关闭游戏窗口本身；第2轮关闭宿主窗口 ---
        if ($cycle -eq 1) {
            Note "关闭方式：向已嵌入的游戏窗口 $($embedded.hwnd) 发送 WM_CLOSE（模拟用户关闭游戏）"
            [void][EmbedProbe.NativeProbe]::PostMessage([IntPtr]$embedded.hwndValue, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
            $cs.closeKind = 'game-window-WM_CLOSE'
        } else {
            $r = Invoke-UiaButton -hwndValue $hostWin.hwndValue -name '关闭' -timeoutSec 3
            if ($r) { $cs.closeKind = 'host-UIA-关闭' }
            else {
                [void][EmbedProbe.NativeProbe]::PostMessage([IntPtr]$hostWin.hwndValue, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
                $cs.closeKind = 'host-WM_CLOSE'
            }
            Note "关闭方式：$($cs.closeKind)（host hwnd=$($hostWin.hwnd)）"
        }
        $swClose = [Diagnostics.Stopwatch]::StartNew()
        $hostGoneMs = -1; $gameGoneMs = -1; $exitedMs = -1
        while ($swClose.ElapsedMilliseconds -lt 15000) {
            $hostStill = @([EmbedProbe.NativeProbe]::WindowsOf($p.Id) | Where-Object { $_.hwnd -eq $hostWin.hwnd -and $_.visible })
            if ($hostGoneMs -lt 0 -and $hostStill.Count -eq 0) { $hostGoneMs = [int]$swClose.ElapsedMilliseconds; Note "宿主窗口已消失（关闭后 ${hostGoneMs}ms）" }
            $gp = Get-Process -Id $pone.pid -ErrorAction SilentlyContinue
            if ($gameGoneMs -lt 0 -and $null -eq $gp) { $gameGoneMs = [int]$swClose.ElapsedMilliseconds; Note "pone 进程已退出（关闭后 ${gameGoneMs}ms）" }
            if ($hostGoneMs -ge 0 -and $gameGoneMs -ge 0) { break }
            Start-Sleep -Milliseconds 100
        }
        $cs.hostGoneMs = $hostGoneMs; $cs.gameGoneMs = $gameGoneMs
        $fgTrace = @(Get-ForegroundTrace -ms 3200)
        Write-Utf8 "$cycleEv\04-foreground-trace.txt" (($fgTrace -join "`n") + "`n")
        $fgNow = [EmbedProbe.NativeProbe]::Info([EmbedProbe.NativeProbe]::GetForegroundWindow(), $true)
        Note ("关闭后前台轨迹（首次切换）：" + ($fgTrace -join ' | '))
        $snapAfter = Get-WinSnapshot -focusPids @([int]$p.Id)
        Save-Json "$cycleEv\04-after-close.windows.json" $snapAfter
        Write-Utf8 "$cycleEv\04-after-close.windows.txt" ((Format-WinTable $snapAfter) -join "`n")
        $mainNow = @($snapAfter.windows | Where-Object { $_.hwnd -eq $main.hwnd })
        $remaining = @(Get-CimInstance Win32_Process | Where-Object { $_.Name -eq 'pone.exe' -and $baselinePone -notcontains $_.ProcessId } | Select-Object ProcessId, ParentProcessId, ExecutablePath, CommandLine)
        $cs.hostGone = ($hostGoneMs -ge 0); $cs.gameGone = ($gameGoneMs -ge 0)
        $cs.mainExists = ($mainNow.Count -gt 0); $cs.mainVisible = if ($mainNow.Count) { $mainNow[0].visible } else { $false }
        $cs.mainIconic = if ($mainNow.Count) { $mainNow[0].iconic } else { $null }
        $cs.mainIsForeground = ($fgNow.hwnd -eq $main.hwnd)
        $cs.foregroundAtEnd = [ordered]@{ hwnd = $fgNow.hwnd; pid = $fgNow.pid; process = $fgNow.process; title = $fgNow.title }
        $cs.appAlive = (-not $p.HasExited)
        $cs.remainingPone = @($remaining)
        Note ("关闭后：宿主消失=$($cs.hostGone)(${hostGoneMs}ms) 游戏退出=$($cs.gameGone)(${gameGoneMs}ms) 主窗存在=$($cs.mainExists) 可见=$($cs.mainVisible) 最小化=$($cs.mainIconic) 主窗在前台=$($cs.mainIsForeground) 实际前台='$($fgNow.title)'($($fgNow.process)/$($fgNow.pid)) 应用存活=$($cs.appAlive) 残留pone=$($remaining.Count)")
        $mainDump2 = @(Get-UiaDump $p.Id)
        $mainOnScreen = @($mainDump2 | Where-Object { $_.window -like 'GTBox — *' })
        Save-Json "$cycleEv\04-after-close.main-uia.json" @($mainOnScreen)
        $summary.cycles += $cs
        Start-Sleep -Milliseconds 800
    }
}
catch {
    Note ("脚本异常：" + $_.Exception.Message + " @ " + $_.InvocationInfo.PositionMessage)
    $summary.error = $_.Exception.Message
}
finally {
    $summary.finishedAt = (Get-Date).ToString('o')
    try { Write-Utf8 "$ev\timeline.txt" (($timeline -join "`n") + "`n") } catch { }
    try { Save-Json "$ev\summary.json" $summary } catch { }
    # 清理：只杀本次启动的 GTBox 进程树和本次新出现的 pone
    if ($p -and -not $p.HasExited) { Stop-ProcessTree $p.Id; Log "清理：结束本次 GTBox 进程树 PID=$($p.Id)" }
    foreach ($np in $newPids) { Stop-Process -Id $np -Force -ErrorAction SilentlyContinue }
    try {
        $left = @(Get-CimInstance Win32_Process | Where-Object { $_.Name -eq 'pone.exe' -and $baselinePone -notcontains $_.ProcessId } | Select-Object ProcessId, ExecutablePath)
        Write-Utf8 "$ev\05-final-leftover.txt" ("leftoverNewPone=" + $left.Count + "`n" + (($left | ForEach-Object { "pid=$($_.ProcessId) path=$($_.ExecutablePath)" }) -join "`n") + "`n")
    } catch { }
}
Write-Host '=== SUMMARY ==='
$summary | ConvertTo-Json -Depth 8
