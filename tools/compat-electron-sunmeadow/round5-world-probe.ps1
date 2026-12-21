#requires -Version 5.1
# Round5 世界场景探测：在后台 run-electron-sunmeadow.ps1 跑到标题页后，真实鼠标点 Continue → 等开局选择画面 →
# 真实按 Space 进入世界 → 分时刻采 DOM/按钮/__gtboxStats/console 事件/PrintWindow+CopyFromScreen+OCR/像素统计。
# 只操作隔离副本进程；不改游戏文件；不主动联网。
param([string]$Tag = 'round5-world', [int]$ClickWaitSec = 40, [int]$PostSpaceSec = 20, [int]$ListenerSec = 38, [switch]$AdvanceNarration, [int]$AdvanceAt = 12, [switch]$RepeatSpace)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Add-Type -Path (Join-Path $root 'tools\compat-triage\WinProbe.cs') -ReferencedAssemblies @('System.Drawing.dll')
Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CdpProbe.cs'), [Text.Encoding]::UTF8))
. (Join-Path $PSScriptRoot 'CdpDeepProbe.ps1')
if (-not ('Round5.Input' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
namespace Round5 {
    public static class Input {
        [DllImport("user32.dll")] static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
        public static void Space() {
            keybd_event(0x20, 0x39, 0, UIntPtr.Zero);
            System.Threading.Thread.Sleep(90);
            keybd_event(0x20, 0x39, 2, UIntPtr.Zero);
        }
    }
}
'@
}
$ev = Join-Path $root "docs\evidence\electron-sunmeadow\$Tag"
[void](New-Item -ItemType Directory -Force -Path $ev)
$gameDir = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\new-electron\games\electron-sunmeadow'
$ocrExe = Join-Path $root 'tools\compat-other-engine\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'
function Note([string]$m) { Write-Host ("{0} {1}" -f (Get-Date -Format 'HH:mm:ss.fff'), $m) }
function Eval([string]$ws, [string]$expr, [int]$timeout = 1200) {
    $q = ConvertTo-Json -InputObject $expr -Compress
    $msg = '{"id":7,"method":"Runtime.evaluate","params":{"expression":' + $q + ',"returnByValue":true,"awaitPromise":false}}'
    try { $raw = [ElectronProbe.Cdp2]::Exchange($ws, @($msg), $timeout) } catch { return '' }
    foreach ($line in ($raw -split "`n")) {
        $line = $line.Trim(); if (-not $line) { continue }
        try { $n = $line | ConvertFrom-Json } catch { continue }
        if ($n.PSObject.Properties.Name -contains 'id' -and [int]$n.id -eq 7) {
            if ($n.result.PSObject.Properties.Name -contains 'result' -and $n.result.result.PSObject.Properties.Name -contains 'value') { return [string]$n.result.result.value }
            return ''
        }
    }
    return ''
}
function OcrSave([string]$png, [string]$prefix) {
    $out = [ordered]@{}
    foreach ($lang in 'en-US', 'zh-Hans-CN') {
        $raw = (& $ocrExe $png $lang 2>&1 | Out-String)
        $tag = if ($lang -eq 'zh-Hans-CN') { 'zh' } else { 'en' }
        [IO.File]::WriteAllText(($prefix + ".ocr.$tag.txt"), $raw, (New-Object System.Text.UTF8Encoding($false)))
        $text = ''
        foreach ($line in ($raw -split "`r?`n")) { if ($line.StartsWith('TEXT=')) { $text = $line.Substring(5) } }
        $out[$lang] = $text
    }
    return $out
}
function Save-WorldShot([IntPtr]$hwnd, [IntPtr]$hwndLong, [string]$prefix, [bool]$ScreenToo) {
    $wi = [CompatTriage.WinProbe]::Info($hwnd, $true)
    $w = [int]$wi.rect[2]; $h = [int]$wi.rect[3]
    $info = [ordered]@{ printWindow = $null; screen = $null }
    $pw = $prefix + '-printwindow.png'
    try {
        $bmp = [Drawing.Bitmap]::new($w, $h); $g = [Drawing.Graphics]::FromImage($bmp); $hdc = $g.GetHdc()
        $ok = $false; try { $ok = [CompatTriage.WinProbe]::PrintWindow($hwnd, $hdc, 2) } finally { $g.ReleaseHdc($hdc); $g.Dispose() }
        $bmp.Save($pw, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
        $st = [CompatTriage.WinProbe]::Stats($pw); $oc = OcrSave $pw ($prefix + '-printwindow')
        $info.printWindow = [ordered]@{ ok = $ok; file = (Split-Path -Leaf $pw); stats = $st; ocr = $oc }
    } catch { $info.printWindow = [ordered]@{ error = $_.Exception.Message } }
    if ($ScreenToo) {
        $scr = $prefix + '-screen.png'
        try {
            $ok2 = [CompatTriage.WinProbe]::Capture($hwnd, $scr, $false)
            if ($ok2 -and (Test-Path -LiteralPath $scr)) {
                $st2 = [CompatTriage.WinProbe]::Stats($scr); $oc2 = OcrSave $scr ($prefix + '-screen')
                $info.screen = [ordered]@{ ok = $ok2; file = (Split-Path -Leaf $scr); stats = $st2; ocr = $oc2 }
            } else { $info.screen = [ordered]@{ ok = $ok2; error = 'no file' } }
        } catch { $info.screen = [ordered]@{ error = $_.Exception.Message } }
    }
    return $info
}
$rec = [ordered]@{ startedAt = (Get-Date -Format o); gamePid = 0; port = 0; hwnd = ''; samples = @(); consoleRawFile = ''; consoleEvents = @(); consoleEventCounts = [ordered]@{}; consoleExceptions = @(); errors = @() }
$listenerProc = $null
try {
    $port = 0; $pid0 = 0
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $ClickWaitSec -and -not $port) {
        $procs = @(Get-CimInstance Win32_Process -Filter "Name='Sunmeadow Ranch.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($gameDir, [StringComparison]::OrdinalIgnoreCase) -and ([string]$_.CommandLine -match '--remote-debugging-port=(\d+)') })
        if ($procs.Count -gt 0) { $pid0 = [int]$procs[0].ProcessId; $port = [int]([regex]::Match([string]$procs[0].CommandLine, '--remote-debugging-port=(\d+)').Groups[1].Value) }
        if (-not $port) { Start-Sleep -Milliseconds 500 }
    }
    if (-not $port) { throw '未找到带 --remote-debugging-port 的隔离 Sunmeadow 主进程' }
    $rec.gamePid = $pid0; $rec.port = $port
    Note "gamePid=$pid0 port=$port"
    $ws = $null
    while (-not $ws -and $sw.Elapsed.TotalSeconds -lt $ClickWaitSec) {
        try { $raw = (Invoke-WebRequest -Uri "http://127.0.0.1:$port/json/list" -UseBasicParsing -TimeoutSec 2).Content; $t = @($raw | ConvertFrom-Json) | Where-Object { $_.type -eq 'page' -and $_.webSocketDebuggerUrl } | Select-Object -First 1; if ($t) { $ws = [string]$t.webSocketDebuggerUrl } } catch { }
        if (-not $ws) { Start-Sleep -Milliseconds 400 }
    }
    if (-not $ws) { throw '未取得 CDP page ws' }
    $script:ws = $ws
    $wi = $null
    while ($sw.Elapsed.TotalSeconds -lt $ClickWaitSec -and -not $wi) {
        $l = @([CompatTriage.WinProbe]::WindowsOf(@($pid0)) | Where-Object { $_.rect[2] -gt 800 -and $_.title -eq 'Sunmeadow Ranch' })
        if ($l.Count -gt 0) { $wi = $l[0]; $rec.hwnd = $wi.hwnd; break }
        Start-Sleep -Milliseconds 400
    }
    if (-not $wi) { throw '未找到独立游戏窗口' }

    $preExpr = "JSON.stringify((function(){var ui=document.querySelector('#luminati-ui');return {readyState:document.readyState,url:location.href,title:document.title,timeOrigin:Math.round(performance.timeOrigin),luRoot:ui?ui.className:null,body:(document.body?document.body.innerText:'').slice(0,4000),buttons:Array.from(document.querySelectorAll('button')).map(function(b){var r=b.getBoundingClientRect();return {t:(b.innerText||'').trim(),x:Math.round(r.left),y:Math.round(r.top),w:Math.round(r.width),h:Math.round(r.height),vis:r.width>0&&r.height>0};}).filter(function(b){return b.vis&&b.t;})};})())"
    $statsExpr = "typeof window.__gtboxStats==='function' ? window.__gtboxStats() : 'NO_GTBOX_STATS'"
    $sampleNo = 0
    function Take-Sample([string]$label, [bool]$deep, [bool]$shots, [bool]$screenToo, [string]$ocrPrefix) {
        $script:sampleNo++
        $s = [ordered]@{ label = $label; at = (Get-Date -Format o); eval = $null; statsRaw = ''; deepSummary = $null; shots = $null }
        try {
            $rawList = (Invoke-WebRequest -Uri "http://127.0.0.1:$port/json/list" -UseBasicParsing -TimeoutSec 2).Content
            $tNow = @($rawList | ConvertFrom-Json) | Where-Object { $_.type -eq 'page' -and $_.webSocketDebuggerUrl } | Select-Object -First 1
            if ($tNow) { $script:ws = [string]$tNow.webSocketDebuggerUrl; $s['targetUrl'] = [string]$tNow.url }
        } catch { $s['refreshWsError'] = $_.Exception.Message }
        $wsNow = $script:ws
        $raw = Eval $wsNow $preExpr 1500
        try { $s.eval = $raw | ConvertFrom-Json } catch { $s.evalRaw = $raw }
        $s.statsRaw = Eval $wsNow $statsExpr 1500
        if ($shots) { $s.shots = Save-WorldShot ([IntPtr]$wi.hwndValue) ([IntPtr]$wi.hwndValue) ($ocrPrefix) $screenToo }
        if ($deep) {
            $dp = $null
            for ($try = 1; $try -le 3 -and -not $dp; $try++) {
                try { $dp = Get-DeepProbe $port 1500 } catch { Note ("DeepProbe 失败 try=$try：" + $_.Exception.Message); Start-Sleep -Milliseconds 900 }
            }
            if ($dp) {
                $dp['phase'] = $label
                try { $dp | ConvertTo-Json -Depth 30 | Set-Content -LiteralPath (Join-Path $ev ("deep-" + $label + ".json")) -Encoding UTF8 } catch { }
                $s.deepSummary = [ordered]@{ atSec = $dp.atSec; summary = $dp.summary; errors = $dp.errors; eventCounts = $dp.eventCounts; events = $dp.events }
                $s.deepStats = $dp.gtboxStatsRaw
            } else { $s['deepError'] = 'failed after retries' }
        }
        $rec.samples += $s
        $b = if ($s.eval) { ([string]$s.eval.body -replace "`r?`n", ' | ') } else { '' }
        Write-Host ("[{0}] stats={1}" -f $label, $s.statsRaw)
        if ($s.eval) { Write-Host ("[{0}] meta url={1} timeOrigin={2} luRoot={3}" -f $label, $s.eval.url, $s.eval.timeOrigin, $s.eval.luRoot) }
        Write-Host ("[{0}] body={1}" -f $label, $b.Substring(0, [Math]::Min(900, $b.Length)))
        if ($s.shots -and $s.shots.printWindow -and $s.shots.printWindow.stats) {
            $st = $s.shots.printWindow.stats
            Write-Host ("[{0}] pw meanLuma={1} std={2} colors={3} ocrZh={4}" -f $label, $st.meanLuma, $st.stdLuma, $st.distinctColors, ($s.shots.printWindow.ocr['zh-Hans-CN']))
        }
        return $s
    }
    # 等待标题页与 Continue 按钮
    $before = $null; $btn = $null
    while ($sw.Elapsed.TotalSeconds -lt $ClickWaitSec) {
        $rb = Eval $ws $preExpr 1000
        if ($rb) { try { $b = $rb | ConvertFrom-Json; $before = $b; if ($b.body -match '感谢游玩|Thank you for playing' -and $b.buttons) { $btn = @($b.buttons | Where-Object { $_.t -match 'Continue|继续' -and $_.t -notmatch 'Support|赞助' }) | Select-Object -First 1; if ($btn) { break } } } catch { } }
        Start-Sleep -Milliseconds 500
    }
    if (-not $before -or -not $btn) { throw '未等到标题页 Continue 按钮' }
    $rec['titleBeforeContinue'] = $before; $rec['continueButton'] = $btn
    Note ("标题页就绪；Continue 按钮 [{0}] viewport=({1},{2},{3}x{4})；启动 console 监听进程" -f $btn.t, $btn.x, $btn.y, $btn.w, $btn.h)
    # 启动 console 监听（在点 Continue 之前，覆盖 Continue/Space/进入世界全过程）
    $rawOut = Join-Path $ev 'console-raw.log'
    if (Test-Path -LiteralPath $rawOut) { Remove-Item -LiteralPath $rawOut -Force }
    $rec.consoleRawFile = $rawOut
    $listenerProc = Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'cdp-console-listen.ps1'), '-WsUrl', $ws, '-Seconds', [string]$ListenerSec, '-OutFile', $rawOut) -WindowStyle Hidden -PassThru
    Start-Sleep -Milliseconds 500

    function Click-ViewportButton($btnInfo, [string]$why) {
        [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$wi.hwndValue); Start-Sleep -Milliseconds 350
        $wiNow = [CompatTriage.WinProbe]::Info([IntPtr]$wi.hwndValue, $true)
        $cx = [int]($wiNow.clientScreen[0] + $btnInfo.x + $btnInfo.w / 2); $cy = [int]($wiNow.clientScreen[1] + $btnInfo.y + $btnInfo.h / 2)
        Note ("真实点击[{0}] viewport=({1},{2},{3}x{4}) → screen({5},{6})" -f $btnInfo.t, $btnInfo.x, $btnInfo.y, $btnInfo.w, $btnInfo.h, $cx, $cy)
        [CompatTriage.WinProbe]::RealClick($cx, $cy)
    }
    # 1) 点 Continue
    Click-ViewportButton $btn 'continue'
    Start-Sleep -Milliseconds 1500
    $swc = [Diagnostics.Stopwatch]::StartNew()
    while ($swc.Elapsed.TotalSeconds -lt 8) {
        $rt = Eval $ws $preExpr 1200
        if ($rt) { try { $t = $rt | ConvertFrom-Json; if ($t.body -match '新的旅程|开局|Space|开始' -or ($t.body -ne $before.body)) { break } } catch { } }
        Start-Sleep -Milliseconds 500
    }
    $null = Take-Sample '01-choice' $true $true $true (Join-Path $ev 'world-01-choice')

    # 2) 真实按 Space（放到游戏窗口前台后）
    [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$wi.hwndValue); Start-Sleep -Milliseconds 450
    $fg = [CompatTriage.WinProbe]::Info([CompatTriage.WinProbe]::GetForegroundWindow(), $true)
    $rec['fgBeforeSpace'] = [ordered]@{ hwnd = $fg.hwnd; title = $fg.title; pid = [int]$fg.pid }
    Note ("按 Space 前激活我方游戏窗：fg='{0}' hwnd={1} isOurGame={2}" -f $fg.title, $fg.hwnd, ([int]$fg.pid -eq $pid0))
    [Round5.Input]::Space()
    $spaceAt = Get-Date
    $plan = @(2, 6, 12, 18)
    if ($PostSpaceSec -lt 18) { $plan = @(2, 6, 12) }
    if ($RepeatSpace) { $plan = @(2, 6, 12, 16, 20, 24, 28, 32, 36, 40, 44) } elseif ($AdvanceNarration) { $plan = @(2, 6, 12, 16, 20, 24, 30) }
    $firstAfter = $null; $retried = $false; $advanced = $false
    foreach ($p in $plan) {
        $target = $spaceAt.AddSeconds($p); $waitMs = [int]($target - (Get-Date)).TotalMilliseconds
        if ($waitMs -gt 0) { Start-Sleep -Milliseconds $waitMs }
        $label = ("02-world-t{0:d2}" -f $p)
        $deep = ($p -eq 12 -or $p -eq 18 -or $p -eq 20 -or $p -eq 24 -or $p -eq 30 -or $p -eq 32 -or $p -eq 44)
        $shots = ($p -ne 6) -and (-not $RepeatSpace -or $p -in @(2,12,32,44))
        $screenToo = ($p -eq 2 -or $p -eq 12 -or $p -eq 20 -or $p -eq 30 -or $p -eq 32 -or $p -eq 44)
        $s = Take-Sample $label $deep $shots $screenToo (Join-Path $ev ("world-" + $label))
        if ($RepeatSpace -and $p -ge $AdvanceAt -and $s.eval -and ([string]$s.eval.luRoot -match '--dialog')) {
            [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$wi.hwndValue); Start-Sleep -Milliseconds 350
            $fgR = [CompatTriage.WinProbe]::Info([CompatTriage.WinProbe]::GetForegroundWindow(), $true)
            Note ("按 Space 推进对话（t+{0}s；luRoot='{1}'；fg='{2}' isOurGame={3}）" -f $p, $s.eval.luRoot, $fgR.title, ([int]$fgR.pid -eq $pid0))
            [Round5.Input]::Space()
        }
        if ($AdvanceNarration -and -not $advanced -and $p -ge $AdvanceAt) {
            $advanced = $true
            [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$wi.hwndValue); Start-Sleep -Milliseconds 400
            $fgA = [CompatTriage.WinProbe]::Info([CompatTriage.WinProbe]::GetForegroundWindow(), $true)
            $rec['advanceAtSec'] = $p
            $rec['fgBeforeAdvance'] = [ordered]@{ hwnd = $fgA.hwnd; title = $fgA.title; pid = [int]$fgA.pid; isOurGame = ([int]$fgA.pid -eq $pid0) }
            Note ("旁白后第2次真实按 Space（t+{0}s；fg='{1}' isOurGame={2}）" -f $p, $fgA.title, ([int]$fgA.pid -eq $pid0))
            [Round5.Input]::Space()
        }
        if ($p -eq 2) {
            $firstAfter = $s
            if ($s.eval -and $before -and ($s.eval.body -eq $rec.samples[0].eval.body)) {
                Note 'Space 后 2s 页面正文与开局选择画面相同（可能未收到按键），补发一次真实 Space'
                [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$wi.hwndValue); Start-Sleep -Milliseconds 350
                [Round5.Input]::Space(); $retried = $true
            }
        }
    }
    $rec['spaceRetried'] = $retried
    # 3) 收监听进程并解析 console 事件
    if ($listenerProc -and -not $listenerProc.HasExited) { [void]$listenerProc.WaitForExit(($ListenerSec * 1000 + 8000)) }
    if ($listenerProc -and -not $listenerProc.HasExited) { try { Stop-Process -Id $listenerProc.Id -Force -ErrorAction SilentlyContinue } catch { } }
    $counts = @{}; $events = New-Object System.Collections.ArrayList
    if (Test-Path -LiteralPath $rawOut) {
        foreach ($line in ([IO.File]::ReadAllText($rawOut, [Text.Encoding]::UTF8) -split "`n")) {
            $line = $line.Trim(); if (-not $line) { continue }
            try { $n = $line | ConvertFrom-Json } catch { continue }
            if ($n.PSObject.Properties.Name -contains 'method') {
                $m = [string]$n.method; if (-not $counts.ContainsKey($m)) { $counts[$m] = 0 }; $counts[$m]++
                if ($m -eq 'Runtime.consoleAPICalled') {
                    $at = @(); foreach ($a in $n.params.args) { if ($a.PSObject.Properties.Name -contains 'value') { $at += [string]$a.value } elseif ($a.PSObject.Properties.Name -contains 'description') { $at += [string]$a.description } else { $at += [string]$a.type } }
                    [void]$events.Add([ordered]@{ method = $m; type = $n.params.type; text = ($at -join ' ') })
                } elseif ($m -eq 'Runtime.exceptionThrown') {
                    $d = $n.params.exceptionDetails
                    [void]$events.Add([ordered]@{ method = $m; text = [string]$d.text; url = [string]$d.url; line = $d.lineNumber; col = $d.columnNumber; description = [string]$d.exception.description })
                } elseif ($m -eq 'Log.entryAdded') {
                    $en = $n.params.entry
                    [void]$events.Add([ordered]@{ method = $m; level = $en.level; source = $en.source; text = $en.text; url = $en.url })
                } elseif ($m -eq 'Page.frameNavigated') {
                    [void]$events.Add([ordered]@{ method = $m; url = [string]$n.params.frame.url })
                } elseif ($m -eq 'Runtime.executionContextCreated') {
                    [void]$events.Add([ordered]@{ method = $m; id = $n.params.context.id; origin = [string]$n.params.context.origin; name = [string]$n.params.context.name })
                }
            }
        }
    }
    $rec.consoleEventCounts = $counts; $rec.consoleEvents = @($events); $rec.consoleExceptions = @($events | Where-Object { $_.method -eq 'Runtime.exceptionThrown' })
    Note ("console 事件计数：" + (($counts.Keys | ForEach-Object { "$_=$($counts[$_])" }) -join ', '))
    foreach ($e in @($events | Where-Object { $_.method -ne 'Runtime.executionContextCreated' })) { Note ("console: " + ($e | ConvertTo-Json -Depth 4 -Compress)) }
    $rec.finishedAt = (Get-Date -Format o)
} catch { $rec.error = $_.Exception.ToString(); Note ("脚本异常：" + $_.Exception.Message) }
finally {
    if ($listenerProc -and -not $listenerProc.HasExited) { try { Stop-Process -Id $listenerProc.Id -Force -ErrorAction SilentlyContinue } catch { } }
}
$rec | ConvertTo-Json -Depth 24 | Set-Content -LiteralPath (Join-Path $ev 'world-result.json') -Encoding UTF8
Note ("完成：world-result.json，samples=$($rec.samples.Count) error=[$($rec.error)]")
