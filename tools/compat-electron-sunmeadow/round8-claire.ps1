#requires -Version 5.1
# Round8 真机：Continue→choice→Space→等world加载→真实WASD校准走向Claire(farm 10,10.8)→Space触发对话，
# 继续真实Space推进到 ask/choices，记录DOM/OCR/推进；只读window.__ranch位置，不改游戏状态。
param([string]$Tag = 'round8-claire', [int]$WaitSec = 35, [string]$TargetX = '10.0', [string]$TargetZ = '11.4')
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
$TX=[double]$TargetX; $TZ=[double]$TargetZ
function Note([string]$m) { Write-Host ("{0} {1}" -f (Get-Date -Format 'HH:mm:ss.fff'), $m) }
function Eval([string]$ws, [string]$expr, [int]$timeout = 4000) {
    $q = ConvertTo-Json -InputObject $expr -Compress
    $msg = '{"id":7,"method":"Runtime.evaluate","params":{"expression":' + $q + ',"returnByValue":true,"awaitPromise":false}}'
    try { $raw = [ElectronProbe.Cdp2]::Exchange($ws, @($msg), $timeout) } catch { return '' }
    foreach ($line in ($raw -split "`n")) { $line = $line.Trim(); if (-not $line) { continue }; try { $n = $line | ConvertFrom-Json } catch { continue }; if ($n.PSObject.Properties.Name -contains 'id' -and [int]$n.id -eq 7) { if ($n.result.PSObject.Properties.Name -contains 'result' -and $n.result.result.PSObject.Properties.Name -contains 'value') { return [string]$n.result.result.value }; return '' } }
    return ''
}
$posExpr = "JSON.stringify((function(){var r=window.__ranch;if(!r||!r.game||!r.game.player||!r.game.player.position)return null;var p=r.game.player.position;return {x:p.x,z:p.z,level:r.game.level,flags:(r.state&&r.state.flags)||[]};})())"
$domExpr = @'
JSON.stringify((function(){
  var ui=document.querySelector('#luminati-ui');var dlg=ui?ui.querySelector('.lu-dialog'):null;var te=dlg?dlg.querySelector('.lu-dialog__text'):null;var ask=dlg?dlg.querySelector('.lu-dialog__ask-text'):null;var sp=dlg?dlg.querySelector('.lu-dialog__speaker'):null;var ti=dlg?dlg.querySelector('.lu-dialog__title'):null;
  var on=function(e){return e?Array.from(e.querySelectorAll('.lu-c')).filter(function(s){return s.classList.contains('is-on');}).length:0;};var all=function(e){return e?e.querySelectorAll('.lu-c').length:0;};
  var choices=Array.from(document.querySelectorAll('.lu-choice')).map(function(c){var r=c.getBoundingClientRect();var lab=c.querySelector('.lu-choice__label');return {cls:c.className,text:c.textContent,label:lab?lab.textContent:null,labelHtml:lab?lab.outerHTML:null,labelChildren:lab?Array.from(lab.children).map(function(x){return x.tagName+'.'+x.className;}):[],rect:[Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)]};});
  var choicesEl=document.querySelector('.lu-dialog__choices');var choicesOn=choicesEl?choicesEl.className:null;
  var toasts=Array.from(document.querySelectorAll('.lu-toast')).map(function(t){var r=t.getBoundingClientRect();return {cls:t.className,text:t.textContent,innerText:t.innerText,tags:Array.from(t.children).map(function(c){return c.tagName+'.'+(c.className||'');}),canvases:t.querySelectorAll('canvas').length,rect:[Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)]};});
  var rr=function(e){if(!e)return null;var r=e.getBoundingClientRect();return [Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)];};
  var host=document.getElementById('__gtbox_type_overlay');var box=host&&host.shadowRoot?host.shadowRoot.firstElementChild:null;var gt={};try{gt=JSON.parse(window.__gtboxStats());}catch(e){}
  return {luRoot:ui?ui.className:null,dlgClass:dlg?dlg.className:null,text:te?te.innerText:null,textOn:on(te),textAll:all(te),textRect:rr(te),askText:ask?ask.innerText:null,askRect:rr(ask),askOn:on(ask),askAll:all(ask),askHtml:ask?ask.outerHTML.slice(0,300):null,speaker:sp?sp.textContent:null,speakerHtml:sp?sp.outerHTML:null,title:ti?ti.textContent:null,titleHtml:ti?ti.outerHTML:null,nameCls:dlg&&dlg.querySelector('.lu-dialog__name')?dlg.querySelector('.lu-dialog__name').className:null,choices:choices,choicesClass:choicesOn,toasts:toasts,overlayText:box?box.textContent:null,overlayDisplay:box?box.style.display:null,body:(document.body?document.body.innerText:'').slice(0,1100),stats:gt};
})())
'@
$rec = [ordered]@{ startedAt = (Get-Date -Format o); steps = @(); samples = @(); shots = @(); errors = @() }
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
    function ActivateGame { [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$wi.hwndValue); Start-Sleep -Milliseconds 350 }
    function Tap([byte]$vk, [byte]$scan) { [Round8.Input]::Tap($vk, $scan) }
    function Hold([byte]$vk, [byte]$scan, [int]$ms) { [Round8.Input]::Hold($vk, $scan, $ms) }
    function GetPos([string]$label) { $raw = ''; for($rq=0; $rq -lt 4 -and -not $raw; $rq++){ $raw = Eval $ws $posExpr 5000; if(-not $raw){ Start-Sleep -Milliseconds 400 } }; $o=$null; try{$o=$raw|ConvertFrom-Json}catch{}; if($o){ Note ("POS[$label] x=$([Math]::Round($o.x,2)) z=$([Math]::Round($o.z,2)) flags=[$($o.flags -join ',')]") } else { Note "POS[$label] empty" }; return $o }
    function GetDom([string]$label) {
        $raw = Eval $ws $domExpr 4000; $s=$null; try{$s=$raw|ConvertFrom-Json}catch{}
        $rec.samples += [ordered]@{label=$label;at=(Get-Date -Format 'HH:mm:ss.fff');data=$s}
        if($s){ $tx=[string]$s.text;if($tx.Length -gt 64){$tx=$tx.Substring(0,64)}; $ax=[string]$s.askText;if($ax.Length -gt 56){$ax=$ax.Substring(0,56)}; $bd=([string]$s.body -replace "`r?`n",' | ');if($bd.Length -gt 150){$bd=$bd.Substring(0,150)}; Note ("DOM[$label] luRoot='$($s.luRoot)' dlg='$($s.dlgClass)' text=[$tx] textOn=$($s.textOn)/$($s.textAll) ask=[$ax] askRect=$($s.askRect -join ',') askOn=$($s.askOn)/$($s.askAll) speaker=[$($s.speaker)] title=[$($s.title)] nameCls='$($s.nameCls)' choices=$($s.choices.Count) choicesCls='$($s.choicesClass)' toasts=$($s.toasts.Count) overlay=[$($s.overlayText)]/$($s.overlayDisplay) body=[$bd]") } else { Note "DOM[$label] empty" }
        return $s
    }
    function Shot([string]$prefix) {
        $wiNow=[CompatTriage.WinProbe]::Info([IntPtr]$wi.hwndValue,$true); $w=[int]$wiNow.rect[2]; $h=[int]$wiNow.rect[3]; $png=$prefix+'-printwindow.png'; $bmp=[Drawing.Bitmap]::new($w,$h); $g=[Drawing.Graphics]::FromImage($bmp); $hdc=$g.GetHdc(); try{[void][CompatTriage.WinProbe]::PrintWindow([IntPtr]$wi.hwndValue,$hdc,2)}finally{$g.ReleaseHdc($hdc);$g.Dispose()}; $bmp.Save($png,[Drawing.Imaging.ImageFormat]::Png);$bmp.Dispose(); $raw=(& $ocrExe $png 'zh-Hans-CN' 2>&1 | Out-String); [IO.File]::WriteAllText(($prefix+'.ocr.zh.txt'),$raw,(New-Object System.Text.UTF8Encoding($false))); $t=(($raw -split "`r?`n")|Where-Object{$_ -like 'TEXT=*'}|Select-Object -First 1); if($t.Length -gt 600){$t=$t.Substring(0,600)}; Note "OCR[$prefix] $t"; return $raw
    }
    $btnExpr = "JSON.stringify({body:(document.body?document.body.innerText:'').slice(0,1500),buttons:Array.from(document.querySelectorAll('button')).map(function(b){var r=b.getBoundingClientRect();return {t:(b.innerText||'').trim(),x:Math.round(r.left),y:Math.round(r.top),w:Math.round(r.width),h:Math.round(r.height),vis:r.width>0&&r.height>0};}).filter(function(b){return b.vis&&b.t;})})"
    $btn=$null; while ($sw.Elapsed.TotalSeconds -lt $WaitSec) { $rb=Eval $ws $btnExpr 400; if($rb){try{$b=$rb|ConvertFrom-Json; if($b.body -match '感谢游玩|Thank you for playing' -and $b.buttons){ $btn=@($b.buttons|Where-Object{$_.t -match 'Continue|继续' -and $_.t -notmatch 'Support|赞助'})|Select-Object -First 1; if($btn){break} }}catch{}}; Start-Sleep -Milliseconds 300 }
    if(-not $btn){throw 'no Continue button'}
    ActivateGame; $wiNow=[CompatTriage.WinProbe]::Info([IntPtr]$wi.hwndValue,$true); [CompatTriage.WinProbe]::RealClick([int]($wiNow.clientScreen[0]+$btn.x+$btn.w/2),[int]($wiNow.clientScreen[1]+$btn.y+$btn.h/2))
    $swC=[Diagnostics.Stopwatch]::StartNew(); $ok=$false; while($swC.Elapsed.TotalSeconds -lt 10 -and -not $ok){Start-Sleep -Milliseconds 300; $rb=Eval $ws "document.body?document.body.innerText.slice(0,900):''" 300; if($rb -match '新的旅程'){$ok=$true}}
    Note "choiceReady=$ok"; Start-Sleep -Milliseconds 900; ActivateGame; Tap 0x20 0x39
    # 等 world（加载可 20-40s；只读 body 轮询）
    $inWorld=$false
    for($i=1; $i -le 45 -and -not $inWorld; $i++){ Start-Sleep -Milliseconds 1100; $rb=Eval $ws "document.body?document.body.innerText.slice(0,1000):''" 1200; if($rb -match 'WASD' -or $rb -match '操作'){ $inWorld=$true } }
    Note "inWorld=$inWorld"; if(-not $inWorld){ throw 'world not loaded' }
    Start-Sleep -Milliseconds 600
    $p0=GetPos 'farm-start'; if(-not $p0){ throw 'no player position' }
    $rec.spots0 = (Eval $ws "JSON.stringify((window.__ranch.spots||[]).map(function(s){return {id:s.id,label:s.label,x:s.position.x,z:s.position.z};}))" 1800)
    # 真实WASD校准 280ms
    $keys=@(@{n='W';vk=0x57;scan=0x11;dx=0.0;dz=0.0},@{n='S';vk=0x53;scan=0x1F;dx=0.0;dz=0.0},@{n='A';vk=0x41;scan=0x1E;dx=0.0;dz=0.0},@{n='D';vk=0x44;scan=0x20;dx=0.0;dz=0.0})
    foreach($k in $keys){ $b=GetPos ("cal-"+$k.n+'-b'); ActivateGame; Hold ([byte]$k.vk) ([byte]$k.scan) 280; Start-Sleep -Milliseconds 180; $a=GetPos ("cal-"+$k.n+'-a'); if($b -and $a){$k.dx=$a.x-$b.x;$k.dz=$a.z-$b.z}; Note ("delta[$($k.n)] dx=$([Math]::Round($k.dx,2)) dz=$([Math]::Round($k.dz,2))") }
    $rec.calib=$keys|ForEach-Object{@{n=$_.n;dx=$_.dx;dz=$_.dz}}
    $pos=$p0; $stuck=0
    for($i=1; $i -le 55; $i++){
        $tx=$TX-$pos.x; $tz=$TZ-$pos.z; $dist=[Math]::Sqrt($tx*$tx+$tz*$tz)
        if($dist -lt 0.95){ break }
        $best=$null; $bestDot=-1e9; foreach($k in $keys){ $dot=$k.dx*$tx+$k.dz*$tz; if($dot -gt $bestDot){$bestDot=$dot;$best=$k} }
        if(-not $best -or $bestDot -le 0){ Note "no direction dot=$bestDot"; break }
        $spd=[Math]::Sqrt($best.dx*$best.dx+$best.dz*$best.dz); if($spd -lt 0.05){ Note 'speed too small'; break }
        $ms=[int]([Math]::Min(650,[Math]::Max(160,($dist/$spd)*300))); ActivateGame; Hold ([byte]$best.vk) ([byte]$best.scan) $ms; Start-Sleep -Milliseconds 160
        $nx=GetPos ("walk-$i-"+$best.n); if(-not $nx){break}
        if(([Math]::Abs($nx.x-$pos.x)+[Math]::Abs($nx.z-$pos.z)) -lt 0.05){ $stuck++; if($stuck -ge 3){ Note 'stuck 3x'; break } } else { $stuck=0 }
        $rec.steps += [ordered]@{i=$i;key=$best.n;ms=$ms;fromX=$pos.x;fromZ=$pos.z;toX=$nx.x;toZ=$nx.z;distBefore=$dist}
        $pos=$nx
    }
    $dist=[Math]::Sqrt(($TX-$pos.x)*($TX-$pos.x)+($TZ-$pos.z)*($TZ-$pos.z)); Note ("arrived x=$([Math]::Round($pos.x,2)) z=$([Math]::Round($pos.z,2)) dist=$([Math]::Round($dist,2))")
    Start-Sleep -Milliseconds 700
    $s=GetDom 'at-claire'; if($s -and -not ($s.luRoot -match '--dialog')){ ActivateGame; Tap 0x20 0x39; Start-Sleep -Milliseconds 1600; $s=GetDom 'after-space-at-claire'; Shot (Join-Path $ev 'r8-claire-talk') | Out-Null }
    $shotSpeaker=$false; $shotAsk=$false; $shotChoices=$false; $shotToast=$false
    for($d=1; $d -le 32; $d++){
        if(-not $s){ break }
        $isDialog = ($s.luRoot -match '--dialog') -and ($s.dlgClass -match 'is-open')
        if(-not $isDialog){
            # 若已出现 choices（有些实现 dialog 仍 is-open），上面已包含；否则退出
            if($s.choices.Count -gt 0){ break }
            Note "dialog closed at iter=$d"; break
        }
        if($s.speaker -and $s.speaker.Trim().Length -gt 0 -and -not $shotSpeaker){ try { Shot (Join-Path $ev 'r8-speaker-live') | Out-Null } catch {}; $shotSpeaker=$true; $rec['speakerSeen']=$s.speaker; $rec['speakerHtmlSeen']=$s.speakerHtml; $rec['speakerTitleSeen']=$s.title }
        if($s.askText -and $s.askText.Trim().Length -gt 0 -and -not $shotAsk){ try { Shot (Join-Path $ev 'r8-ask-live') | Out-Null } catch {}; $shotAsk=$true; $rec['askSeen']=$s.askText; $rec['askRectSeen']=$s.askRect }
        if($s.choices.Count -gt 0 -and $s.choicesClass -match 'is-on'){ if(-not $shotChoices){ try { Shot (Join-Path $ev 'r8-choices-live') | Out-Null } catch {}; $shotChoices=$true }; $rec['choicesSeen']=$s.choices; break }
        if($s.toasts.Count -gt 0 -and -not $shotToast){ try { Shot (Join-Path $ev 'r8-toast-live') | Out-Null } catch {}; $shotToast=$true }
        ActivateGame; Tap 0x20 0x39; Start-Sleep -Milliseconds 1150; $s=GetDom ("dialog-press-$d")
    }
    $pEnd=GetPos 'end'; $rec.finishedAt=(Get-Date -Format o)
} catch { $rec.errors += $_.Exception.ToString(); Note ("ERR: " + $_.Exception.Message) }
$rec | ConvertTo-Json -Depth 24 | Set-Content -LiteralPath (Join-Path $ev 'r8-claire-result.json') -Encoding UTF8
Note "done errors=$($rec.errors.Count)"
