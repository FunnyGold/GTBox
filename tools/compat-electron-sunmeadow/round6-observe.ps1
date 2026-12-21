#requires -Version 5.1
# Round6 只读观测：Continue→Space 进世界后高频采样 Luminati `.lu-dialog__text` 的 rect/样式/innerText/textContent/span 数/is-on 数，
# 并用页面内 MutationObserver 记录 typewriter 的节点/类变化（仅观察，不改游戏状态/文件）。
param([string]$Tag = 'round6-observe', [int]$WaitSec = 36)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Add-Type -Path (Join-Path $root 'tools\compat-triage\WinProbe.cs') -ReferencedAssemblies @('System.Drawing.dll')
Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CdpProbe.cs'), [Text.Encoding]::UTF8))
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
function Note([string]$m) { Write-Host ("{0} {1}" -f (Get-Date -Format 'HH:mm:ss.fff'), $m) }
function Eval([string]$ws, [string]$expr, [int]$timeout = 1500) {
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
$out = [ordered]@{ startedAt = (Get-Date -Format o); samples = @(); error = $null }
try {
    $port = 0; $pid0 = 0; $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $WaitSec -and -not $port) {
        $p = @(Get-CimInstance Win32_Process -Filter "Name='Sunmeadow Ranch.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($gameDir, [StringComparison]::OrdinalIgnoreCase) -and ([string]$_.CommandLine -match '--remote-debugging-port=(\d+)') })
        if ($p.Count -gt 0) { $pid0 = [int]$p[0].ProcessId; $port = [int]([regex]::Match([string]$p[0].CommandLine, '--remote-debugging-port=(\d+)').Groups[1].Value) }
        if (-not $port) { Start-Sleep -Milliseconds 400 }
    }
    if (-not $port) { throw 'no game port' }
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
        $rb = Eval $ws $btnExpr 1000
        if ($rb) { try { $b = $rb | ConvertFrom-Json; if ($b.body -match '感谢游玩|Thank you for playing' -and $b.buttons) { $btn = @($b.buttons | Where-Object { $_.t -match 'Continue|继续' -and $_.t -notmatch 'Support|赞助' }) | Select-Object -First 1; if ($btn) { break } } } catch { } }
        Start-Sleep -Milliseconds 400
    }
    if (-not $btn) { throw 'no Continue button' }
    [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$wi.hwndValue); Start-Sleep -Milliseconds 300
    $wiNow = [CompatTriage.WinProbe]::Info([IntPtr]$wi.hwndValue, $true)
    [CompatTriage.WinProbe]::RealClick([int]($wiNow.clientScreen[0] + $btn.x + $btn.w / 2), [int]($wiNow.clientScreen[1] + $btn.y + $btn.h / 2))
    Start-Sleep -Milliseconds 1800
    # 等开局/title 画面（Continue 点击后）
    $ready = $false; $sw2 = [Diagnostics.Stopwatch]::StartNew()
    while ($sw2.Elapsed.TotalSeconds -lt 8 -and -not $ready) { $rb = Eval $ws "document.body?document.body.innerText.slice(0,500):''" 1000; if ($rb -match '新的旅程|Space|开始') { $ready = $true } else { Start-Sleep -Milliseconds 400 } }
    Note ("choice ready=$ready body=$((Eval $ws "document.body?document.body.innerText.slice(0,300):''" 1000) -replace "`r?`n",' | ')")
    $obsExpr = "if(!window.__r6mut){window.__r6mut=[];window.__r6obs=new MutationObserver(function(ms){for(var i=0;i<ms.length&&window.__r6mut.length<900;i++){var m=ms[i];var e={t:Math.round(performance.now()),type:m.type};if(m.type==='attributes'){e.target=(m.target.className&&String(m.target.className).slice(0,50));e.attr=m.attributeName;}else if(m.type==='childList'){e.added=m.addedNodes.length;e.removed=m.removedNodes.length;e.target=(m.target&&m.target.className)?String(m.target.className).slice(0,50):String(m.target&&m.target.nodeName);}else if(m.type==='characterData'){e.target=m.target.nodeName;}window.__r6mut.push(e);}});window.__r6obs.observe(document.body,{childList:true,subtree:true,characterData:true,attributes:true,attributeFilter:['class']});} 'observer-ok'"
    Note ("observer=" + (Eval $ws $obsExpr 1000))
    [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$wi.hwndValue); Start-Sleep -Milliseconds 300
    [Round6.Input]::Space()
    $t0 = Get-Date
    $sampleExpr = "JSON.stringify((function(){var ui=document.querySelector('#luminati-ui');var dlg=ui?ui.querySelector('.lu-dialog'):null;var te=dlg?dlg.querySelector('.lu-dialog__text'):null;var ask=dlg?dlg.querySelector('.lu-dialog__ask-text'):null;var spans=te?Array.from(te.querySelectorAll('.lu-c')):[];var on=spans.filter(function(s){return s.classList.contains('is-on');});var rr=function(r){return r?[Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)]:null;};var cs=te?getComputedStyle(te):null;var muts=(window.__r6mut||[]);return {uiClass:ui?ui.className:null,dlgClass:dlg?dlg.className:null,dlgRect:dlg?rr(dlg.getBoundingClientRect()):null,panelRect:dlg?rr(dlg.querySelector('.lu-dialog__panel').getBoundingClientRect()):null,textRect:te?rr(te.getBoundingClientRect()):null,textStyle:cs?{display:cs.display,position:cs.position,fontSize:cs.fontSize,lineHeight:cs.lineHeight,color:cs.color,overflow:cs.overflow,whiteSpace:cs.whiteSpace}:null,innerText:te?te.innerText:null,textContent:te?te.textContent:null,spanCount:spans.length,onCount:on.length,firstSpans:spans.slice(0,8).map(function(s){return s.outerHTML;}),lastSpans:spans.slice(-4).map(function(s){return s.outerHTML;}),textHtml:te?te.outerHTML.slice(0,260):null,askText:ask?ask.innerText:null,mutCount:muts.length,mutsTail:muts.slice(-25),body:(document.body?document.body.innerText:'').slice(0,600)};})())"
    foreach ($ms in @(180, 500, 1100, 2200, 4000, 6000)) {
        $target = $t0.AddMilliseconds($ms); $w = [int]($target - (Get-Date)).TotalMilliseconds; if ($w -gt 0) { Start-Sleep -Milliseconds $w }
        $raw = Eval $ws $sampleExpr 1500
        if ($raw) { try { $s = $raw | ConvertFrom-Json } catch { $s = $null } } else { $s = $null }
        $out.samples += [ordered]@{ ms = $ms; at = (Get-Date -Format 'HH:mm:ss.fff'); data = $s }
        if ($s) { Note ("t+{0}ms spans={1} on={2} textRect={3} innerText=[{4}] textContentLen={5} muts={6}" -f $ms, $s.spanCount, $s.onCount, ($s.textRect -join ','), (([string]$s.innerText) -replace "`r?`n",' / '), ([string]$s.textContent).Length, $s.mutCount) } else { Note ("t+{0}ms eval empty" -f $ms) }
    }
    $out.finishedAt = (Get-Date -Format o)
} catch { $out.error = $_.Exception.ToString(); Note ("ERR: " + $_.Exception.Message) }
$out | ConvertTo-Json -Depth 24 | Set-Content -LiteralPath (Join-Path $ev 'observe-result.json') -Encoding UTF8
