#requires -Version 5.1
# Round6 真机验证：Continue→Space 进世界后，只读字幕层是否在不改原字符 span 的前提下显示中文；
# 验证 typewriter on 数推进、第二/第三句 overlay 更新、PrintWindow+CopyFromScreen 中文 OCR、统计、开关、console。
param([string]$Tag = 'round6-overlay', [int]$WaitSec = 40)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Add-Type -Path (Join-Path $root 'tools\compat-triage\WinProbe.cs') -ReferencedAssemblies @('System.Drawing.dll')
Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CdpProbe.cs'), [Text.Encoding]::UTF8))
. (Join-Path $PSScriptRoot 'CdpDeepProbe.ps1')
if (-not ('Round6.Input' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
namespace Round6 {
    public static class Input {
        [DllImport("user32.dll")] static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
        public static void Space() { keybd_event(0x20, 0x39, 0, UIntPtr.Zero); System.Threading.Thread.Sleep(90); keybd_event(0x20, 0x39, 2, UIntPtr.Zero); }
    }
}
'@
}
$ev = Join-Path $root "docs\evidence\electron-sunmeadow\$Tag"
[void](New-Item -ItemType Directory -Force -Path $ev)
$gameDir = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\new-electron\games\electron-sunmeadow'
$ocrExe = Join-Path $root 'tools\compat-other-engine\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'
function Note([string]$m) { Write-Host ("{0} {1}" -f (Get-Date -Format 'HH:mm:ss.fff'), $m) }
function Eval([string]$ws, [string]$expr, [int]$timeout = 250) {
    $q = ConvertTo-Json -InputObject $expr -Compress
    $msg = '{"id":7,"method":"Runtime.evaluate","params":{"expression":' + $q + ',"returnByValue":true,"awaitPromise":false}}'
    try { $raw = [ElectronProbe.Cdp2]::Exchange($ws, @($msg), $timeout) } catch { return '' }
    foreach ($line in ($raw -split "`n")) {
        $line = $line.Trim(); if (-not $line) { continue }
        try { $n = $line | ConvertFrom-Json } catch { continue }
        if ($n.PSObject.Properties.Name -contains 'id' -and [int]$n.id -eq 7) { if ($n.result.PSObject.Properties.Name -contains 'result' -and $n.result.result.PSObject.Properties.Name -contains 'value') { return [string]$n.result.result.value }; return '' }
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
function SaveShot([IntPtr]$hwnd, [string]$prefix) {
    $wi = [CompatTriage.WinProbe]::Info($hwnd, $true); $w = [int]$wi.rect[2]; $h = [int]$wi.rect[3]
    $info = [ordered]@{ printWindow = $null; screen = $null }
    $pw = $prefix + '-printwindow.png'
    try {
        $bmp = [Drawing.Bitmap]::new($w, $h); $g = [Drawing.Graphics]::FromImage($bmp); $hdc = $g.GetHdc(); $ok = $false
        try { $ok = [CompatTriage.WinProbe]::PrintWindow($hwnd, $hdc, 2) } finally { $g.ReleaseHdc($hdc); $g.Dispose() }
        $bmp.Save($pw, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
        $info.printWindow = [ordered]@{ ok = $ok; stats = [CompatTriage.WinProbe]::Stats($pw); ocr = (OcrSave $pw $prefix) }
    } catch { $info.printWindow = [ordered]@{ error = $_.Exception.Message } }
    $scr = $prefix + '-screen.png'
    try {
        $ok2 = [CompatTriage.WinProbe]::Capture($hwnd, $scr, $false)
        if ($ok2 -and (Test-Path -LiteralPath $scr)) { $info.screen = [ordered]@{ ok = $ok2; stats = [CompatTriage.WinProbe]::Stats($scr); ocr = (OcrSave $scr $prefix) } }
    } catch { $info.screen = [ordered]@{ error = $_.Exception.Message } }
    return $info
}
$sampleExpr = @'
JSON.stringify((function(){
  var ui=document.querySelector('#luminati-ui');
  var dlg=ui?ui.querySelector('.lu-dialog'):null;
  var te=dlg?dlg.querySelector('.lu-dialog__text'):null;
  var spans=te?Array.from(te.querySelectorAll('.lu-c')):[];
  var on=spans.filter(function(s){return s.classList.contains('is-on');});
  var host=document.getElementById('__gtbox_type_overlay');
  var box=host&&host.shadowRoot?host.shadowRoot.firstElementChild:null;
  var rr=function(el){if(!el)return null;var r=el.getBoundingClientRect();return [Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)];};
  var gt={}; try{gt=typeof window.__gtboxStats==='function'?JSON.parse(window.__gtboxStats()):{missing:1};}catch(e){gt={err:String(e)};}
  return {uiClass:ui?ui.className:null,dlgClass:dlg?dlg.className:null,textRect:rr(te),
    text:te?te.innerText:null, spanCount:spans.length,onCount:on.length,
    firstSpans:spans.slice(0,6).map(function(s){return s.outerHTML;}),
    overlayHost:!!host,overlayText:box?box.textContent:null,
    overlayDisplay:box?box.style.display:null,overlayRect:rr(box),
    overlayMinW:box?box.style.minWidth:null,overlayMinH:box?box.style.minHeight:null,
    overlayInBody:document.body.innerText.indexOf('【GT测试】')>=0 && !!box && document.body.innerText.indexOf(box.textContent||'@@@')>=0,
    bodyText:(document.body?document.body.innerText:'').slice(0,600),
    stats:gt};
})())
'@
$rec = [ordered]@{ startedAt = (Get-Date -Format o); samples = @(); shots = @(); deep = $null; errors = @() }
try {
    $sw = [Diagnostics.Stopwatch]::StartNew(); $port = 0; $pid0 = 0
    while ($sw.Elapsed.TotalSeconds -lt $WaitSec -and -not $port) {
        $p = @(Get-CimInstance Win32_Process -Filter "Name='Sunmeadow Ranch.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($gameDir, [StringComparison]::OrdinalIgnoreCase) -and ([string]$_.CommandLine -match '--remote-debugging-port=(\d+)') })
        if ($p.Count -gt 0) { $pid0 = [int]$p[0].ProcessId; $port = [int]([regex]::Match([string]$p[0].CommandLine, '--remote-debugging-port=(\d+)').Groups[1].Value) }
        if (-not $port) { Start-Sleep -Milliseconds 400 }
    }
    if (-not $port) { throw 'no game port' }
    $rec.port = $port; $rec.gamePid = $pid0
    $ws = $null
    while (-not $ws -and $sw.Elapsed.TotalSeconds -lt $WaitSec) {
        try { $raw = (Invoke-WebRequest -Uri "http://127.0.0.1:$port/json/list" -UseBasicParsing -TimeoutSec 2).Content; $t = @($raw | ConvertFrom-Json) | Where-Object { $_.type -eq 'page' -and $_.webSocketDebuggerUrl } | Select-Object -First 1; if ($t) { $ws = [string]$t.webSocketDebuggerUrl } } catch { }
        if (-not $ws) { Start-Sleep -Milliseconds 400 }
    }
    if (-not $ws) { throw 'no page ws' }
    $wi = $null
    while ($sw.Elapsed.TotalSeconds -lt $WaitSec -and -not $wi) { $l = @([CompatTriage.WinProbe]::WindowsOf(@($pid0)) | Where-Object { $_.rect[2] -gt 800 -and $_.title -eq 'Sunmeadow Ranch' }); if ($l.Count -gt 0) { $wi = $l[0]; break }; Start-Sleep -Milliseconds 400 }
    if (-not $wi) { throw 'no game window' }
    $btnExpr = "JSON.stringify({body:(document.body?document.body.innerText:'').slice(0,1500),buttons:Array.from(document.querySelectorAll('button')).map(function(b){var r=b.getBoundingClientRect();return {t:(b.innerText||'').trim(),x:Math.round(r.left),y:Math.round(r.top),w:Math.round(r.width),h:Math.round(r.height),vis:r.width>0&&r.height>0};}).filter(function(b){return b.vis&&b.t;})})"
    $btn = $null
    while ($sw.Elapsed.TotalSeconds -lt $WaitSec) {
        $rb = Eval $ws $btnExpr 250
        if ($rb) { try { $b = $rb | ConvertFrom-Json; if ($b.body -match '感谢游玩|Thank you for playing' -and $b.buttons) { $btn = @($b.buttons | Where-Object { $_.t -match 'Continue|继续' -and $_.t -notmatch 'Support|赞助' }) | Select-Object -First 1; if ($btn) { break } } } catch { } }
        Start-Sleep -Milliseconds 300
    }
    if (-not $btn) { throw 'no Continue button' }
    function Take([string]$label, [int]$timeout = 220) {
        $raw = Eval $ws $sampleExpr $timeout
        $s = $null; try { $s = $raw | ConvertFrom-Json } catch { }
        $rec.samples += [ordered]@{ label = $label; at = (Get-Date -Format 'HH:mm:ss.fff'); data = $s }
        if ($s) { Note ("[{0}] overlay=[{1}] disp={2} text=[{3}] spans={4} on={5} stats.hits={6} twHits={7} twOverlay={8} body=[{9}]" -f $label, $s.overlayText, $s.overlayDisplay, (([string]$s.text).Substring(0,[Math]::Min(44,([string]$s.text).Length))), $s.spanCount, $s.onCount, $s.stats.hits, $s.stats.typewriterHits, $s.stats.typewriterOverlay, (([string]$s.bodyText -replace "`r?`n",' | ').Substring(0,[Math]::Min(150,([string]$s.bodyText -replace "`r?`n",' | ').Length)))) } else { Note ("[{0}] eval empty" -f $label) }
        return $s
    }
    $null = Take 'title-before'
    [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$wi.hwndValue); Start-Sleep -Milliseconds 300
    $wiNow = [CompatTriage.WinProbe]::Info([IntPtr]$wi.hwndValue, $true)
    [CompatTriage.WinProbe]::RealClick([int]($wiNow.clientScreen[0] + $btn.x + $btn.w / 2), [int]($wiNow.clientScreen[1] + $btn.y + $btn.h / 2))
    $swC = [Diagnostics.Stopwatch]::StartNew(); $okChoice = $false
    while ($swC.Elapsed.TotalSeconds -lt 8 -and -not $okChoice) { Start-Sleep -Milliseconds 250; $rb = Eval $ws "document.body?document.body.innerText.slice(0,500):''" 150; if ($rb -match '新的旅程|回到农场') { $okChoice = $true } }
    Start-Sleep -Milliseconds 700
    $null = Take 'choice-after-continue'
    $rec.shots += [ordered]@{ label = 'choice'; info = (SaveShot ([IntPtr]$wi.hwndValue) (Join-Path $ev 'r6-choice')) }
    # ---- 第一句：按 Space ----
    [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$wi.hwndValue); Start-Sleep -Milliseconds 350
    $fg = [CompatTriage.WinProbe]::Info([CompatTriage.WinProbe]::GetForegroundWindow(), $true); $rec['fgBeforeSpace1'] = [ordered]@{ title = $fg.title; isOurGame = ([int]$fg.pid -eq $pid0) }
    $t0 = Get-Date; [Round6.Input]::Space()
    foreach ($pair in @(@(140, 'line1-early'), @(650, 'line1-mid'), @(1900, 'line1-stable'))) { $ms = $pair[0]; $lbl = $pair[1]; $w = [int](($t0.AddMilliseconds($ms) - (Get-Date)).TotalMilliseconds); if ($w -gt 0) { Start-Sleep -Milliseconds $w }; $null = Take $lbl 180 }
    $rec.shots += [ordered]@{ label = 'line1'; info = (SaveShot ([IntPtr]$wi.hwndValue) (Join-Path $ev 'r6-line1')) }
    # ---- 第二句 ----
    [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$wi.hwndValue); Start-Sleep -Milliseconds 250
    $t1 = Get-Date; [Round6.Input]::Space()
    foreach ($pair in @(@(140, 'line2-early'), @(750, 'line2-mid'), @(1900, 'line2-stable'))) { $ms = $pair[0]; $lbl = $pair[1]; $w = [int](($t1.AddMilliseconds($ms) - (Get-Date)).TotalMilliseconds); if ($w -gt 0) { Start-Sleep -Milliseconds $w }; $null = Take $lbl 180 }
    $rec.shots += [ordered]@{ label = 'line2'; info = (SaveShot ([IntPtr]$wi.hwndValue) (Join-Path $ev 'r6-line2')) }
    # console / deep probe（第二句稳定后）
    try { $dp = Get-DeepProbe $port 1500; $dp | ConvertTo-Json -Depth 30 | Set-Content -LiteralPath (Join-Path $ev 'r6-deep-line2.json') -Encoding UTF8; $rec.deep = [ordered]@{ statsRaw = $dp.gtboxStatsRaw; events = $dp.events; eventCounts = $dp.eventCounts; errors = $dp.errors; summary = $dp.summary } } catch { $rec.errors += ("deep: " + $_.Exception.Message) }
    # ---- 第三句 ----
    [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$wi.hwndValue); Start-Sleep -Milliseconds 250
    $t2 = Get-Date; [Round6.Input]::Space()
    $w = [int](($t2.AddMilliseconds(1900) - (Get-Date)).TotalMilliseconds); if ($w -gt 0) { Start-Sleep -Milliseconds $w }
    $null = Take 'line3-stable' 250
    $rec.shots += [ordered]@{ label = 'line3'; info = (SaveShot ([IntPtr]$wi.hwndValue) (Join-Path $ev 'r6-line3')) }
    # ---- 开关验证（只读字幕层应隐藏/恢复，原文/推进不动） ----
    $off = Eval $ws "window.__gtboxSetEnabled ? window.__gtboxSetEnabled(false) : false" 250
    Start-Sleep -Milliseconds 500; $null = Take 'toggle-off'
    $on = Eval $ws "window.__gtboxSetEnabled ? window.__gtboxSetEnabled(true) : false" 250
    Start-Sleep -Milliseconds 800; $null = Take 'toggle-on'
    $rec['toggleReturn'] = [ordered]@{ off = $off; on = $on }
    $rec.finishedAt = (Get-Date -Format o)
} catch { $rec.errors += $_.Exception.ToString(); Note ("ERR: " + $_.Exception.Message) }
$rec | ConvertTo-Json -Depth 24 | Set-Content -LiteralPath (Join-Path $ev 'r6-verify-result.json') -Encoding UTF8
Note "done; errors=$($rec.errors.Count)"
