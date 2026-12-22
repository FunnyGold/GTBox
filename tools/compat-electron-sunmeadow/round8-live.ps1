#requires -Version 5.1
# Round8 live state + optional action sequence. Reads window.__ranch read-only (JSON) and DOM; real key input only.
param([string]$Tag = 'round8-live', [int]$WaitSec = 35, [string]$Mode = 'state')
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
function Eval([string]$ws, [string]$expr, [int]$timeout = 800) {
    $q = ConvertTo-Json -InputObject $expr -Compress
    $msg = '{"id":7,"method":"Runtime.evaluate","params":{"expression":' + $q + ',"returnByValue":true,"awaitPromise":false}}'
    try { $raw = [ElectronProbe.Cdp2]::Exchange($ws, @($msg), $timeout) } catch { return '' }
    foreach ($line in ($raw -split "`n")) { $line = $line.Trim(); if (-not $line) { continue }; try { $n = $line | ConvertFrom-Json } catch { continue }; if ($n.PSObject.Properties.Name -contains 'id' -and [int]$n.id -eq 7) { if ($n.result.PSObject.Properties.Name -contains 'result' -and $n.result.result.PSObject.Properties.Name -contains 'value') { return [string]$n.result.result.value }; return '' } }
    return ''
}
$stateExpr = "JSON.stringify((function(){var r=window.__ranch;if(!r)return {noRanch:true};var st=r.state||{},g=r.game||{};var prim=function(o){var a={};for(var k of Object.keys(o||{})){var v=o[k];if(v===null||typeof v==='string'||typeof v==='number'||typeof v==='boolean')a[k]=v;}return a;};var out={ranchKeys:Object.keys(r).slice(0,90),statePrim:prim(st),flags:st.flags,gamePrim:prim(g),hasDoors:!!r.doors};try{out.level=r.level;out.stateLevel=st.level;out.actorPos=r.game.engine&&r.game.engine.player?null:null;}catch(e){};try{var w=r.game.engine;if(w){out.engineKeys=Object.keys(w).slice(0,60);var p=w.controls||w.player||w.avatar;if(p)out.playerPrim=prim(p);}}catch(e){};try{if(r.doors){out.doorsKeys=Object.keys(r.doors);}if(r._spots)out.spotsKeys=Object.keys(r._spots).slice(0,40);}catch(e){};try{if(r.wife&&r.wife.npc){out.wifeNpcKeys=Object.keys(r.wife.npc);out.wifePos=r.wife.npc.position;}}catch(e){};return out;})())"
$domExpr = "JSON.stringify((function(){var ui=document.querySelector('#luminati-ui');var dlg=ui?ui.querySelector('.lu-dialog'):null;var te=dlg?dlg.querySelector('.lu-dialog__text'):null;var ask=dlg?dlg.querySelector('.lu-dialog__ask-text'):null;var sp=dlg?dlg.querySelector('.lu-dialog__speaker'):null;var ti=dlg?dlg.querySelector('.lu-dialog__title'):null;var on=function(e){return e?Array.from(e.querySelectorAll('.lu-c')).filter(function(s){return s.classList.contains('is-on');}).length:0;};var all=function(e){return e?e.querySelectorAll('.lu-c').length:0;};var choices=Array.from(document.querySelectorAll('.lu-choice')).map(function(c){var r=c.getBoundingClientRect();return {cls:c.className,text:c.textContent,labelHtml:(c.querySelector('.lu-choice__label')?c.querySelector('.lu-choice__label').outerHTML:null),rect:[Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)]};});var toasts=Array.from(document.querySelectorAll('.lu-toast')).map(function(t){return {cls:t.className,text:t.textContent,tags:Array.from(t.children).map(function(c){return c.tagName+'.'+(c.className||'');}),canvases:t.querySelectorAll('canvas').length};});var rr=function(e){if(!e)return null;var r=e.getBoundingClientRect();return [Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)];};var gt={};try{gt=JSON.parse(window.__gtboxStats());}catch(e){};return {luRoot:ui?ui.className:null,dlgClass:dlg?dlg.className:null,text:te?te.innerText:null,textOn:on(te),textAll:all(te),askText:ask?ask.innerText:null,askRect:rr(ask),askOn:on(ask),askAll:all(ask),speaker:sp?sp.textContent:null,speakerHtml:sp?sp.outerHTML:null,title:ti?ti.textContent:null,nameCls:dlg&&dlg.querySelector('.lu-dialog__name')?dlg.querySelector('.lu-dialog__name').className:null,choices:choices,toasts:toasts,body:(document.body?document.body.innerText:'').slice(0,1200),stats:gt};})())"
$rec = [ordered]@{ startedAt = (Get-Date -Format o); samples = @(); states = @(); errors = @() }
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
    function ActivateGame { [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$wi.hwndValue); Start-Sleep -Milliseconds 400 }
    function Tap([byte]$vk, [byte]$scan) { ActivateGame; [Round8.Input]::Tap($vk, $scan) }
    function Hold([byte]$vk, [byte]$scan, [int]$ms) { ActivateGame; [Round8.Input]::Hold($vk, $scan, $ms) }
    function State([string]$label) { $raw = Eval $ws $stateExpr 1600; $o=$null; try{$o=$raw|ConvertFrom-Json}catch{}; $rec.states += [ordered]@{label=$label;at=(Get-Date -Format 'HH:mm:ss.fff');data=$o}; if($o){ Note ("STATE[$label] level=$($o.level) stateLevel=$($o.stateLevel) flags=[$($o.flags -join ',')] statePrim=" + ($o.statePrim | ConvertTo-Json -Compress)); Note ("   gamePrim=" + ($o.gamePrim | ConvertTo-Json -Compress)); if($o.playerPrim){Note ("   playerPrim=" + ($o.playerPrim | ConvertTo-Json -Compress))}; if($o.doorsKeys){Note ("   doorsKeys=" + ($o.doorsKeys -join ','))}; if($o.wifeNpcKeys){Note ("   wifeNpc=" + ($o.wifePos | ConvertTo-Json -Compress))}; if($o.engineKeys){Note ("   engineKeys=" + ($o.engineKeys -join ','))} } else { Note "STATE[$label] empty" } }
    function Take([string]$label) { $raw = Eval $ws $domExpr 900; $s=$null; try{$s=$raw|ConvertFrom-Json}catch{}; $rec.samples += [ordered]@{label=$label;at=(Get-Date -Format 'HH:mm:ss.fff');data=$s}; if($s){$bd=([string]$s.body -replace "`r?`n",' | '); if($bd.Length -gt 180){$bd=$bd.Substring(0,180)}; Note ("DOM[$label] luRoot='$($s.luRoot)' dlg='$($s.dlgClass)' text=[$($s.text)] textOn=$($s.textOn)/$($s.textAll) ask=[$($s.askText)] askRect=$($s.askRect -join ',') askOn=$($s.askOn)/$($s.askAll) speaker=[$($s.speaker)] title=[$($s.title)] choices=$($s.choices.Count) toasts=$($s.toasts.Count) body=[$bd]")} else {Note "DOM[$label] empty"} }
    function Shot([string]$prefix) { $wiNow=[CompatTriage.WinProbe]::Info([IntPtr]$wi.hwndValue,$true); $w=[int]$wiNow.rect[2]; $h=[int]$wiNow.rect[3]; $png=$prefix+'-printwindow.png'; $bmp=[Drawing.Bitmap]::new($w,$h); $g=[Drawing.Graphics]::FromImage($bmp); $hdc=$g.GetHdc(); try{[void][CompatTriage.WinProbe]::PrintWindow([IntPtr]$wi.hwndValue,$hdc,2)}finally{$g.ReleaseHdc($hdc);$g.Dispose()}; $bmp.Save($png,[Drawing.Imaging.ImageFormat]::Png);$bmp.Dispose(); $raw=(& $ocrExe $png 'zh-Hans-CN' 2>&1 | Out-String); [IO.File]::WriteAllText(($prefix+'.ocr.zh.txt'),$raw,(New-Object System.Text.UTF8Encoding($false))); $t=(($raw -split "`r?`n")|Where-Object{$_ -like 'TEXT=*'}|Select-Object -First 1); if($t.Length -gt 450){$t=$t.Substring(0,450)}; Note "OCR[$prefix] $t" }
    $btnExpr = "JSON.stringify({body:(document.body?document.body.innerText:'').slice(0,1500),buttons:Array.from(document.querySelectorAll('button')).map(function(b){var r=b.getBoundingClientRect();return {t:(b.innerText||'').trim(),x:Math.round(r.left),y:Math.round(r.top),w:Math.round(r.width),h:Math.round(r.height),vis:r.width>0&&r.height>0};}).filter(function(b){return b.vis&&b.t;})})"
    $btn=$null; while ($sw.Elapsed.TotalSeconds -lt $WaitSec) { $rb=Eval $ws $btnExpr 300; if($rb){try{$b=$rb|ConvertFrom-Json; if($b.body -match '感谢游玩|Thank you for playing' -and $b.buttons){ $btn=@($b.buttons|Where-Object{$_.t -match 'Continue|继续' -and $_.t -notmatch 'Support|赞助'})|Select-Object -First 1; if($btn){break} }}catch{}}; Start-Sleep -Milliseconds 300 }
    if(-not $btn){throw 'no Continue button'}
    ActivateGame; $wiNow=[CompatTriage.WinProbe]::Info([IntPtr]$wi.hwndValue,$true); [CompatTriage.WinProbe]::RealClick([int]($wiNow.clientScreen[0]+$btn.x+$btn.w/2),[int]($wiNow.clientScreen[1]+$btn.y+$btn.h/2))
    $swC=[Diagnostics.Stopwatch]::StartNew(); $ok=$false; while($swC.Elapsed.TotalSeconds -lt 10 -and -not $ok){Start-Sleep -Milliseconds 300; $rb=Eval $ws "document.body?document.body.innerText.slice(0,900):''" 300; if($rb -match '新的旅程'){$ok=$true}}
    Note "choiceReady=$ok"; $rec['choiceReady']=$ok
    $rec['choiceDom'] = Eval $ws "JSON.stringify(Array.from(document.querySelectorAll('button,[role=button],.lu-choice,.lu-menu__item,[data-action],.lu-title__menu *')).map(function(e){var r=e.getBoundingClientRect();return {tag:e.tagName,cls:String(e.className).slice(0,50),txt:(e.innerText||'').trim().slice(0,30)};}).filter(function(e){return e.txt&&e.txt.length<40;}).slice(0,30))" 800
    Take 'choice'
    Tap 0x20 0x39; Start-Sleep -Milliseconds 1900; Take 'after-space'; Start-Sleep -Milliseconds 700
    State 'hud'
    if ($Mode -ne 'state') {
        # 具体动作由 Mode 决定；均真实按键
        $acts = @()
        if ($Mode -eq 'toward') {
            Shot (Join-Path $ev 'r8-live-start')
        }
    }
    $rec.finishedAt=(Get-Date -Format o)
} catch { $rec.errors += $_.Exception.ToString(); Note ("ERR: " + $_.Exception.Message) }
$rec | ConvertTo-Json -Depth 24 | Set-Content -LiteralPath (Join-Path $ev 'r8-live-result.json') -Encoding UTF8
Note "done errors=$($rec.errors.Count)"
