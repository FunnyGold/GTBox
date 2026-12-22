#requires -Version 5.1
# Round8 只读状态/导航探索：Continue→开局选择（记录要素）→进入已有保存 HUD；读取 window.__ranch 状态与位置，尝试交互/移动。
param([string]$Tag = 'round8-state', [int]$WaitSec = 42)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Add-Type -Path (Join-Path $root 'tools\compat-triage\WinProbe.cs') -ReferencedAssemblies @('System.Drawing.dll')
Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CdpProbe.cs'), [Text.Encoding]::UTF8))
if (-not ('Round8.Input' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
namespace Round8 {
    public static class Input {
        [DllImport("user32.dll")] static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
        public static void Tap(byte vk, byte scan) { keybd_event(vk, scan, 0, UIntPtr.Zero); System.Threading.Thread.Sleep(80); keybd_event(vk, scan, 2, UIntPtr.Zero); }
        public static void Hold(byte vk, byte scan, int ms) { keybd_event(vk, scan, 0, UIntPtr.Zero); System.Threading.Thread.Sleep(ms); keybd_event(vk, scan, 2, UIntPtr.Zero); }
    }
}
'@
}
$ev = Join-Path $root "docs\evidence\electron-sunmeadow\$Tag"; [void](New-Item -ItemType Directory -Force -Path $ev)
$gameDir = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\new-electron\games\electron-sunmeadow'
$ocrExe = Join-Path $root 'tools\compat-other-engine\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'
function Note([string]$m) { Write-Host ("{0} {1}" -f (Get-Date -Format 'HH:mm:ss.fff'), $m) }
function Eval([string]$ws, [string]$expr, [int]$timeout = 500) {
    $q = ConvertTo-Json -InputObject $expr -Compress
    $msg = '{"id":7,"method":"Runtime.evaluate","params":{"expression":' + $q + ',"returnByValue":true,"awaitPromise":false}}'
    try { $raw = [ElectronProbe.Cdp2]::Exchange($ws, @($msg), $timeout) } catch { return '' }
    foreach ($line in ($raw -split "`n")) { $line = $line.Trim(); if (-not $line) { continue }; try { $n = $line | ConvertFrom-Json } catch { continue }; if ($n.PSObject.Properties.Name -contains 'id' -and [int]$n.id -eq 7) { if ($n.result.PSObject.Properties.Name -contains 'result' -and $n.result.result.PSObject.Properties.Name -contains 'value') { return [string]$n.result.result.value }; return '' } }
    return ''
}
$expr = @'
JSON.stringify((function(){
  var ui=document.querySelector('#luminati-ui');var dlg=ui?ui.querySelector('.lu-dialog'):null;var te=dlg?dlg.querySelector('.lu-dialog__text'):null;var ask=dlg?dlg.querySelector('.lu-dialog__ask-text'):null;var sp=dlg?dlg.querySelector('.lu-dialog__speaker'):null;var ti=dlg?dlg.querySelector('.lu-dialog__title'):null;
  var spans=te?Array.from(te.querySelectorAll('.lu-c')):[];var askSpans=ask?Array.from(ask.querySelectorAll('.lu-c')):[];
  var choices=Array.from(document.querySelectorAll('.lu-choice')).map(function(c){var r=c.getBoundingClientRect();return {cls:c.className,text:c.textContent,labelHtml:(c.querySelector('.lu-choice__label')?c.querySelector('.lu-choice__label').outerHTML:null),rect:[Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)]};});
  var toasts=Array.from(document.querySelectorAll('.lu-toast')).map(function(t){var r=t.getBoundingClientRect();return {cls:t.className,text:t.textContent,childTags:Array.from(t.children).map(function(c){return c.tagName+'.'+(c.className||'');}),canvasCount:t.querySelectorAll('canvas').length,rect:[Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)]};});
  var rr=function(el){if(!el)return null;var r=el.getBoundingClientRect();return [Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)];};
  var gt={};try{gt=JSON.parse(window.__gtboxStats());}catch(e){}
  var r=window.__ranch;var rs=null;
  try{if(r){var st=r.state||{};var game=r.game||{};var prim=function(o){var a={};for(var k of Object.keys(o||{})){var v=o[k];if(v===null||typeof v==='string'||typeof v==='number'||typeof v==='boolean')a[k]=v;}return a;};rs={ranchKeys:Object.keys(r),statePrim:prim(st),flags:st.flags,day:st.day,time:st.time,gamePrim:prim(game),gameKeys:Object.keys(game).slice(0,80),hasWife:!!r.wife,wifeKeys:r.wife?Object.keys(r.wife):null,actorsType:Object.prototype.toString.call(r.actors),actorsCount:r.actors?r.actors.size:null};}}catch(e){rs={err:String(e)};}
  return {luRoot:ui?ui.className:null,dlgClass:dlg?dlg.className:null,text:te?te.innerText:null,textSpans:spans.length,textOn:spans.filter(function(s){return s.classList.contains('is-on');}).length,
    askText:ask?ask.innerText:null,askRect:rr(ask),askSpans:askSpans.length,askOn:askSpans.filter(function(s){return s.classList.contains('is-on');}).length,speaker:(sp?sp.textContent:null),speakerHtml:(sp?sp.outerHTML:null),title:(ti?ti.textContent:null),
    choices:choices,toasts:toasts,body:(document.body?document.body.innerText:'').slice(0,1200),stats:gt,ranch:rs};
})())
'@
$rec = [ordered]@{ startedAt = (Get-Date -Format o); samples = @(); errors = @() }
try {
    $sw = [Diagnostics.Stopwatch]::StartNew(); $port = 0; $pid0 = 0
    while ($sw.Elapsed.TotalSeconds -lt $WaitSec -and -not $port) { $p = @(Get-CimInstance Win32_Process -Filter "Name='Sunmeadow Ranch.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($gameDir, [StringComparison]::OrdinalIgnoreCase) -and ([string]$_.CommandLine -match '--remote-debugging-port=(\d+)') }); if ($p.Count -gt 0) { $pid0 = [int]$p[0].ProcessId; $port = [int]([regex]::Match([string]$p[0].CommandLine, '--remote-debugging-port=(\d+)').Groups[1].Value) }; if (-not $port) { Start-Sleep -Milliseconds 400 } }
    if (-not $port) { throw 'no port' }
    $ws = $null
    while (-not $ws -and $sw.Elapsed.TotalSeconds -lt $WaitSec) { try { $raw = (Invoke-WebRequest -Uri "http://127.0.0.1:$port/json/list" -UseBasicParsing -TimeoutSec 2).Content; $t = @($raw | ConvertFrom-Json) | Where-Object { $_.type -eq 'page' -and $_.webSocketDebuggerUrl } | Select-Object -First 1; if ($t) { $ws = [string]$t.webSocketDebuggerUrl } } catch { }; if (-not $ws) { Start-Sleep -Milliseconds 400 } }
    if (-not $ws) { throw 'no ws' }
    $wi = $null
    while ($sw.Elapsed.TotalSeconds -lt $WaitSec -and -not $wi) { $l = @([CompatTriage.WinProbe]::WindowsOf(@($pid0)) | Where-Object { $_.rect[2] -gt 800 -and $_.title -eq 'Sunmeadow Ranch' }); if ($l.Count -gt 0) { $wi = $l[0]; break }; Start-Sleep -Milliseconds 400 }
    if (-not $wi) { throw 'no window' }
    function ActivateGame { [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$wi.hwndValue); Start-Sleep -Milliseconds 450 }
    function Tap-Space { ActivateGame; [Round8.Input]::Tap(0x20, 0x39) }
    function Hold-Key([byte]$vk, [byte]$scan, [int]$ms) { ActivateGame; [Round8.Input]::Hold($vk, $scan, $ms) }
    function Take([string]$label, [int]$timeout = 500) {
        $raw = Eval $ws $expr $timeout; $s = $null; try { $s = $raw | ConvertFrom-Json } catch { }
        $rec.samples += [ordered]@{ label = $label; at = (Get-Date -Format 'HH:mm:ss.fff'); data = $s }
        if ($s) { $tx=([string]$s.text); if($tx.Length -gt 46){$tx=$tx.Substring(0,46)}; $ax=([string]$s.askText); if($ax.Length -gt 30){$ax=$ax.Substring(0,30)}; $bd=([string]$s.body -replace "`r?`n",' | '); if($bd.Length -gt 170){$bd=$bd.Substring(0,170)}; Note ("[{0}] luRoot='{1}' dlg='{2}' text=[{3}] ask=[{4}] speaker=[{5}] title=[{6}] choices={7} toasts={8} body=[{9}]" -f $label, $s.luRoot, $s.dlgClass, $tx, $ax, $s.speaker, $s.title, $s.choices.Count, $s.toasts.Count, $bd) } else { Note ("[{0}] eval empty" -f $label) }
        return $s
    }
    function SavePng([string]$prefix) {
        $wiNow = [CompatTriage.WinProbe]::Info([IntPtr]$wi.hwndValue, $true); $w = [int]$wiNow.rect[2]; $h = [int]$wiNow.rect[3]; $png = $prefix + '-printwindow.png'; $bmp = [Drawing.Bitmap]::new($w, $h); $g = [Drawing.Graphics]::FromImage($bmp); $hdc = $g.GetHdc(); try { [void][CompatTriage.WinProbe]::PrintWindow([IntPtr]$wi.hwndValue, $hdc, 2) } finally { $g.ReleaseHdc($hdc); $g.Dispose() }; $bmp.Save($png, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); $raw = (& $ocrExe $png 'zh-Hans-CN' 2>&1 | Out-String); [IO.File]::WriteAllText(($prefix + '.ocr.zh.txt'), $raw, (New-Object System.Text.UTF8Encoding($false))); return (($raw -split "`r?`n") | Where-Object { $_ -like 'TEXT=*' } | Select-Object -First 1)
    }
    $btnExpr = "JSON.stringify({body:(document.body?document.body.innerText:'').slice(0,1500),buttons:Array.from(document.querySelectorAll('button')).map(function(b){var r=b.getBoundingClientRect();return {t:(b.innerText||'').trim(),x:Math.round(r.left),y:Math.round(r.top),w:Math.round(r.width),h:Math.round(r.height),vis:r.width>0&&r.height>0};}).filter(function(b){return b.vis&&b.t;})})"
    $btn = $null
    while ($sw.Elapsed.TotalSeconds -lt $WaitSec) { $rb = Eval $ws $btnExpr 250; if ($rb) { try { $b = $rb | ConvertFrom-Json; if ($b.body -match '感谢游玩|Thank you for playing' -and $b.buttons) { $btn = @($b.buttons | Where-Object { $_.t -match 'Continue|继续' -and $_.t -notmatch 'Support|赞助' }) | Select-Object -First 1; if ($btn) { break } } } catch { } }; Start-Sleep -Milliseconds 300 }
    if (-not $btn) { throw 'no Continue button' }
    ActivateGame; $wiNow = [CompatTriage.WinProbe]::Info([IntPtr]$wi.hwndValue, $true); [CompatTriage.WinProbe]::RealClick([int]($wiNow.clientScreen[0] + $btn.x + $btn.w / 2), [int]($wiNow.clientScreen[1] + $btn.y + $btn.h / 2))
    # 等到 choice 界面（出现 新的旅程）
    $swC = [Diagnostics.Stopwatch]::StartNew(); $okChoice = $false
    while ($swC.Elapsed.TotalSeconds -lt 10 -and -not $okChoice) { Start-Sleep -Milliseconds 300; $rb = Eval $ws "document.body?document.body.innerText.slice(0,900):''" 300; if ($rb -match '新的旅程') { $okChoice = $true } }
    $rec['choiceReady'] = $okChoice
    # choice 界面 DOM 概要（元素/可点）
    $rec.choiceDom = (Eval $ws "JSON.stringify(Array.from(document.querySelectorAll('button,[role=button],.lu-choice,.lu-menu__item,[data-action]')).map(function(e){var r=e.getBoundingClientRect();return {tag:e.tagName,cls:e.className,txt:(e.innerText||'').trim().slice(0,40),rect:[Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)]};}).filter(function(e){return e.txt&&e.rect[2]>0;}).slice(0,40))" 800)
    $null = Take 'choice'
    Start-Sleep -Milliseconds 600
    # 先尝试直接按 Space（默认选项），1.8s 后看世界/HUD
    Tap-Space; Start-Sleep -Milliseconds 1900; $s1 = Take 'after-space-1'
    if (-not ($s1 -and ($s1.body -match 'WASD|操作 |操作\r?\n' -or $s1.luRoot -match '--dialog'))) { Tap-Space; Start-Sleep -Milliseconds 1800; $null = Take 'after-space-2' }
    $ocrHud = SavePng (Join-Path $ev 'r8-hud')
    $rec['hudOcr'] = $ocrHud
    # 在当前状态（若在 HUD）尝试交互与移动
    $null = Take 'hud-before'
    Tap-Space; Start-Sleep -Milliseconds 1500; $null = Take 'hud-space'
    Hold-Key 0x57 0x11 800; Start-Sleep -Milliseconds 200; Tap-Space; Start-Sleep -Milliseconds 1600; $null = Take 'hud-w800-space'
    Hold-Key 0x57 0x11 1000; Start-Sleep -Milliseconds 200; Tap-Space; Start-Sleep -Milliseconds 1600; $null = Take 'hud-w1800-space'
    $rec.finishedAt = (Get-Date -Format o)
} catch { $rec.errors += $_.Exception.ToString(); Note ("ERR: " + $_.Exception.Message) }
$rec | ConvertTo-Json -Depth 24 | Set-Content -LiteralPath (Join-Path $ev 'r8-state-result.json') -Encoding UTF8
Note "done errors=$($rec.errors.Count)"
