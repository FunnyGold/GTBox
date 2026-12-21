#requires -Version 5.1
# Round4 补充探测：在后台 run-electron-sunmeadow.ps1 运行到标题页时，用 CDP 只读找 Continue 按钮、真实鼠标点击、
# 再取 DeepProbe/PrintWindow/OCR，记录进入游戏后的 DOM/GTBox 状态边界。只操作隔离副本进程。
param([string]$Tag = 'round4-continue', [int]$ClickWaitSec = 30, [int]$AfterSec = 5)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Add-Type -Path (Join-Path $root 'tools\compat-triage\WinProbe.cs') -ReferencedAssemblies @('System.Drawing.dll')
Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CdpProbe.cs'), [Text.Encoding]::UTF8))
. (Join-Path $PSScriptRoot 'CdpDeepProbe.ps1')
$ev = Join-Path $root "docs\evidence\electron-sunmeadow\$Tag"
[void](New-Item -ItemType Directory -Force -Path $ev)
$gameDir = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\new-electron\games\electron-sunmeadow'
$ocrExe = Join-Path $root 'tools\compat-other-engine\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'
function Note([string]$m) { Write-Host ("{0} {1}" -f (Get-Date -Format 'HH:mm:ss.fff'), $m) }
function Eval([string]$ws, [string]$expr, [int]$timeout = 1200) {
    $q = ConvertTo-Json -InputObject $expr -Compress
    $msg = '{"id":7,"method":"Runtime.evaluate","params":{"expression":' + $q + ',"returnByValue":true,"awaitPromise":false}}'
    $raw = [ElectronProbe.Cdp2]::Exchange($ws, @($msg), $timeout)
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
$rec = [ordered]@{ startedAt = (Get-Date -Format o); gamePid = 0; port = 0; hwnd = ''; clicked = $false; button = $null; before = $null; after = $null; ocr = [ordered]@{} }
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
    $probeExpr = "JSON.stringify({readyState:document.readyState,body:(document.body?document.body.innerText:'').slice(0,1200),buttons:Array.from(document.querySelectorAll('button')).map(function(b){var r=b.getBoundingClientRect();return {t:(b.innerText||'').trim(),x:Math.round(r.left),y:Math.round(r.top),w:Math.round(r.width),h:Math.round(r.height),vis:r.width>0&&r.height>0};}).filter(function(b){return b.vis&&b.t;})})"
    $before = $null; $btn = $null
    while ($sw.Elapsed.TotalSeconds -lt $ClickWaitSec) {
        $rawBefore = Eval $ws $probeExpr 800
        if ($rawBefore) {
            try { $b = $rawBefore | ConvertFrom-Json; $before = $b } catch { }
            if ($before -and $before.body -match 'Thank you for playing|感谢游玩' -and $before.buttons) {
                $btn = @($before.buttons | Where-Object { $_.t -match 'Continue|继续' -and $_.t -notmatch 'Support|赞助' }) | Select-Object -First 1
                if ($btn) { break }
            }
        }
        Start-Sleep -Milliseconds 600
    }
    $rec.before = $before; $rec.button = $btn
    $wi = $null
    $wsList = @([CompatTriage.WinProbe]::WindowsOf(@($pid0)) | Where-Object { $_.visible -and $_.rect[2] -gt 800 })
    if ($wsList.Count -gt 0) { $wi = $wsList[0]; $rec.hwnd = $wi.hwnd; [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$wi.hwndValue); Start-Sleep -Milliseconds 350 }
    if (-not $btn) { Note '未等到标题页 Continue 按钮，仅记录 before'; $rec['error'] = 'no continue button'; $rec.beforeBody = ($before.body); }
    else {
        $cx = [int]($wi.clientScreen[0] + $btn.x + $btn.w / 2); $cy = [int]($wi.clientScreen[1] + $btn.y + $btn.h / 2)
        Note ("找到按钮 [{0}] viewport=({1},{2},{3}x{4})；真实点击屏幕({5},{6})" -f $btn.t, $btn.x, $btn.y, $btn.w, $btn.h, $cx, $cy)
        [CompatTriage.WinProbe]::RealClick($cx, $cy)
        $rec.clicked = $true
        Start-Sleep -Seconds $AfterSec
        $rawAfter = Eval $ws "JSON.stringify({readyState:document.readyState,url:location.href,title:document.title,body:(document.body?document.body.innerText:'').slice(0,3000),buttons:Array.from(document.querySelectorAll('button')).map(function(b){var r=b.getBoundingClientRect();return {t:(b.innerText||'').trim(),x:Math.round(r.left),y:Math.round(r.top),w:Math.round(r.width),h:Math.round(r.height),vis:r.width>0&&r.height>0};}).filter(function(b){return b.vis&&b.t;})})" 1500
        try { $rec.after = $rawAfter | ConvertFrom-Json } catch { $rec.afterRaw = $rawAfter }
        if ($wi) {
            $pw = Join-Path $ev '06-after-continue-printwindow.png'
            $bmp = [Drawing.Bitmap]::new([int]$wi.rect[2], [int]$wi.rect[3]); $g = [Drawing.Graphics]::FromImage($bmp); $hdc = $g.GetHdc(); try { [void][CompatTriage.WinProbe]::PrintWindow([IntPtr]$wi.hwndValue, $hdc, 2) } finally { $g.ReleaseHdc($hdc); $g.Dispose() }; $bmp.Save($pw, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
            $scr = Join-Path $ev '06-after-continue-screen.png'; [void][CompatTriage.WinProbe]::Capture([IntPtr]$wi.hwndValue, $scr, $false)
            foreach ($lang in 'en-US', 'zh-Hans-CN') {
                $o1 = (& $ocrExe $pw $lang 2>&1 | Out-String); [IO.File]::WriteAllText((Join-Path $ev ("06-after-continue-printwindow.ocr." + ($lang -replace '-.*','') + ".txt")), $o1, (New-Object System.Text.UTF8Encoding($false)))
                $o2 = (& $ocrExe $scr $lang 2>&1 | Out-String); [IO.File]::WriteAllText((Join-Path $ev ("06-after-continue-screen.ocr." + ($lang -replace '-.*','') + ".txt")), $o2, (New-Object System.Text.UTF8Encoding($false)))
                $txt1 = (($o1 -split "`r?`n") | Where-Object { $_ -like 'TEXT=*' } | Select-Object -First 1); $txt2 = (($o2 -split "`r?`n") | Where-Object { $_ -like 'TEXT=*' } | Select-Object -First 1)
                $rec.ocr[$lang] = [ordered]@{ printWindow = $txt1; screen = $txt2 }
            }
        }
        $dp = Get-DeepProbe $port 1500
        $rec.deepSummary = $dp.summary; $rec.deepStats = $dp.gtboxStatsRaw; $rec.deepBody = $dp.bodyText
        $dp['phase'] = 'after-continue'; $dp | ConvertTo-Json -Depth 30 | Set-Content -LiteralPath (Join-Path $ev '06-after-continue-deep.json') -Encoding UTF8
    }
    $rec.finishedAt = (Get-Date -Format o)
} catch { $rec.error = $_.Exception.ToString(); Note ("脚本异常：" + $_.Exception.Message) }
$rec | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath (Join-Path $ev 'result-continue.json') -Encoding UTF8
$rec | ConvertTo-Json -Depth 6
