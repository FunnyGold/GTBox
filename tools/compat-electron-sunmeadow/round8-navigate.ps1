#requires -Version 5.1
# Round8 真实按键导航到 House 门/Claire：仅读 window.__ranch 位置并发送真实 W/A/S/D/Space；不改游戏状态。
param([string]$Tag = 'round8-nav', [int]$WaitSec = 35)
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
function Eval([string]$ws, [string]$expr, [int]$timeout = 900) {
    $q = ConvertTo-Json -InputObject $expr -Compress
    $msg = '{"id":7,"method":"Runtime.evaluate","params":{"expression":' + $q + ',"returnByValue":true,"awaitPromise":false}}'
    try { $raw = [ElectronProbe.Cdp2]::Exchange($ws, @($msg), $timeout) } catch { return '' }
    foreach ($line in ($raw -split "`n")) { $line = $line.Trim(); if (-not $line) { continue }; try { $n = $line | ConvertFrom-Json } catch { continue }; if ($n.PSObject.Properties.Name -contains 'id' -and [int]$n.id -eq 7) { if ($n.result.PSObject.Properties.Name -contains 'result' -and $n.result.result.PSObject.Properties.Name -contains 'value') { return [string]$n.result.result.value }; return '' } }
    return ''
}
$posExpr = @'
JSON.stringify((function(){
  var r=window.__ranch; if(!r||!r.game||!r.game.player||!r.game.player.position) return 'NO_RANCH';
  var p=r.game.player, pos=p.position;
  var spots=(r.spots||[]).map(function(s){return {id:s.id,label:s.label,kind:s.kind,disabled:!!s.disabled,x:s.position.x,z:s.position.z,radius:s.radius};});
  var npcs=[]; try{ if(r.game.npcById) r.game.npcById.forEach(function(n){if(n&&n.position) npcs.push({id:n.id,name:n.name,present:n.present!==false,x:n.position.x,z:n.position.z});}); }catch(e){}
  var out={px:pos.x,py:pos.y,pz:pos.z,yaw:(p.yaw??(p.rotation?p.rotation.y:null)??null),heading:(p.heading??null),level:(r.game.level||(r.state&&r.state.level)||null),spots:spots,npcs:npcs,flags:(r.state&&r.state.flags)||[]};
  return out;
})())
'@
$domExpr = @'
JSON.stringify((function(){
  var ui=document.querySelector('#luminati-ui');var dlg=ui?ui.querySelector('.lu-dialog'):null;var te=dlg?dlg.querySelector('.lu-dialog__text'):null;var ask=dlg?dlg.querySelector('.lu-dialog__ask-text'):null;var sp=dlg?dlg.querySelector('.lu-dialog__speaker'):null;var ti=dlg?dlg.querySelector('.lu-dialog__title'):null;
  var on=function(e){return e?Array.from(e.querySelectorAll('.lu-c')).filter(function(s){return s.classList.contains('is-on');}).length:0;};var all=function(e){return e?e.querySelectorAll('.lu-c').length:0;};
  var choices=Array.from(document.querySelectorAll('.lu-choice')).map(function(c){var r=c.getBoundingClientRect();return {cls:c.className,text:c.textContent,labelHtml:(c.querySelector('.lu-choice__label')?c.querySelector('.lu-choice__label').outerHTML:null),rect:[Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)]};});
  var toasts=Array.from(document.querySelectorAll('.lu-toast')).map(function(t){return {cls:t.className,text:t.textContent,tags:Array.from(t.children).map(function(c){return c.tagName+'.'+(c.className||'');}),canvases:t.querySelectorAll('canvas').length};});
  var rr=function(e){if(!e)return null;var r=e.getBoundingClientRect();return [Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)];};
  var host=document.getElementById('__gtbox_type_overlay');var box=host&&host.shadowRoot?host.shadowRoot.firstElementChild:null;var gt={};try{gt=JSON.parse(window.__gtboxStats());}catch(e){}
  return {luRoot:ui?ui.className:null,dlgClass:dlg?dlg.className:null,text:te?te.innerText:null,textOn:on(te),textAll:all(te),askText:ask?ask.innerText:null,askRect:rr(ask),askOn:on(ask),askAll:all(ask),speaker:sp?sp.textContent:null,speakerHtml:sp?sp.outerHTML:null,title:ti?ti.textContent:null,nameCls:dlg&&dlg.querySelector('.lu-dialog__name')?dlg.querySelector('.lu-dialog__name').className:null,choices:choices,toasts:toasts,overlayText:box?box.textContent:null,overlayDisplay:box?box.style.display:null,body:(document.body?document.body.innerText:'').slice(0,1000),stats:gt};
})())
'@
$rec = [ordered]@{ startedAt = (Get-Date -Format o); steps = @(); samples = @(); errors = @() }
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
    function ActivateGame { [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$wi.hwndValue); Start-Sleep -Milliseconds 380 }
    function Tap([byte]$vk, [byte]$scan) { [Round8.Input]::Tap($vk, $scan) }
    function Hold([byte]$vk, [byte]$scan, [int]$ms) { [Round8.Input]::Hold($vk, $scan, $ms) }
    function GetPos([string]$label) {
        $raw = Eval $ws $posExpr 2400; $o=$null; try{$o=$raw|ConvertFrom-Json}catch{}
        if($o){ Note ("POS[$label] x=$([Math]::Round($o.px,2)) z=$([Math]::Round($o.pz,2)) level=$($o.level) flags=[$($o.flags -join ',')] npcs=$($o.npcs.Count) spots=$($o.spots.Count)") } else { Note "POS[$label] empty" }
        return $o
    }
    function GetDom([string]$label, [int]$timeout = 950) {
        $raw = Eval $ws $domExpr ([Math]::Max($timeout,1500)); $s=$null; try{$s=$raw|ConvertFrom-Json}catch{}
        $rec.samples += [ordered]@{label=$label;at=(Get-Date -Format 'HH:mm:ss.fff');data=$s}
        if($s){ $tx=[string]$s.text;if($tx.Length -gt 70){$tx=$tx.Substring(0,70)}; $ax=[string]$s.askText;if($ax.Length -gt 40){$ax=$ax.Substring(0,40)}; $bd=([string]$s.body -replace "`r?`n",' | ');if($bd.Length -gt 180){$bd=$bd.Substring(0,180)}; Note ("DOM[$label] luRoot='$($s.luRoot)' dlg='$($s.dlgClass)' text=[$tx] textOn=$($s.textOn)/$($s.textAll) ask=[$ax] askRect=$($s.askRect -join ',') askOn=$($s.askOn)/$($s.askAll) speaker=[$($s.speaker)] title=[$($s.title)] nameCls='$($s.nameCls)' overlay=[$($s.overlayText)]/$($s.overlayDisplay) choices=$($s.choices.Count) toasts=$($s.toasts.Count) body=[$bd]") } else { Note "DOM[$label] empty" }
        return $s
    }
    function Shot([string]$prefix) {
        $wiNow=[CompatTriage.WinProbe]::Info([IntPtr]$wi.hwndValue,$true); $w=[int]$wiNow.rect[2]; $h=[int]$wiNow.rect[3]; $png=$prefix+'-printwindow.png'; $bmp=[Drawing.Bitmap]::new($w,$h); $g=[Drawing.Graphics]::FromImage($bmp); $hdc=$g.GetHdc(); try{[void][CompatTriage.WinProbe]::PrintWindow([IntPtr]$wi.hwndValue,$hdc,2)}finally{$g.ReleaseHdc($hdc);$g.Dispose()}; $bmp.Save($png,[Drawing.Imaging.ImageFormat]::Png);$bmp.Dispose(); $raw=(& $ocrExe $png 'zh-Hans-CN' 2>&1 | Out-String); [IO.File]::WriteAllText(($prefix+'.ocr.zh.txt'),$raw,(New-Object System.Text.UTF8Encoding($false))); $t=(($raw -split "`r?`n")|Where-Object{$_ -like 'TEXT=*'}|Select-Object -First 1); if($t.Length -gt 500){$t=$t.Substring(0,500)}; Note "OCR[$prefix] $t"
    }
    $btnExpr = "JSON.stringify({body:(document.body?document.body.innerText:'').slice(0,1500),buttons:Array.from(document.querySelectorAll('button')).map(function(b){var r=b.getBoundingClientRect();return {t:(b.innerText||'').trim(),x:Math.round(r.left),y:Math.round(r.top),w:Math.round(r.width),h:Math.round(r.height),vis:r.width>0&&r.height>0};}).filter(function(b){return b.vis&&b.t;})})"
    $btn=$null; while ($sw.Elapsed.TotalSeconds -lt $WaitSec) { $rb=Eval $ws $btnExpr 300; if($rb){try{$b=$rb|ConvertFrom-Json; if($b.body -match '感谢游玩|Thank you for playing' -and $b.buttons){ $btn=@($b.buttons|Where-Object{$_.t -match 'Continue|继续' -and $_.t -notmatch 'Support|赞助'})|Select-Object -First 1; if($btn){break} }}catch{}}; Start-Sleep -Milliseconds 300 }
    if(-not $btn){throw 'no Continue button'}
    ActivateGame; $wiNow=[CompatTriage.WinProbe]::Info([IntPtr]$wi.hwndValue,$true); [CompatTriage.WinProbe]::RealClick([int]($wiNow.clientScreen[0]+$btn.x+$btn.w/2),[int]($wiNow.clientScreen[1]+$btn.y+$btn.h/2))
    $swC=[Diagnostics.Stopwatch]::StartNew(); $ok=$false; while($swC.Elapsed.TotalSeconds -lt 10 -and -not $ok){Start-Sleep -Milliseconds 300; $rb=Eval $ws "document.body?document.body.innerText.slice(0,900):''" 300; if($rb -match '新的旅程'){$ok=$true}}
    Note "choiceReady=$ok"
    Start-Sleep -Milliseconds 1000
    $inWorld = $false
    ActivateGame; Tap 0x20 0x39
    for($tr=1; $tr -le 10 -and -not $inWorld; $tr++){ Start-Sleep -Milliseconds 900; $rb=Eval $ws "document.body?document.body.innerText.slice(0,900):'" 1600; if($rb -match 'WASD' -or $rb -match '操作'){ $inWorld=$true } else { Note ("waiting world tr=$tr rbLen=" + ([string]$rb).Length) } }
    if(-not $inWorld){ ActivateGame; Tap 0x20 0x39; Start-Sleep -Milliseconds 1600; $rb=Eval $ws "document.body?document.body.innerText.slice(0,900):'" 1600; if($rb -match 'WASD'){ $inWorld=$true } }
    Note "inWorld=$inWorld"
    if(-not $inWorld){ throw 'world not loaded' }
    $p0 = GetPos 'farm-start'
    if(-not $p0){ throw 'no state' }
    $rec.spots0 = $p0.spots; $rec.npcs0 = $p0.npcs
    Note ("spots: " + (($p0.spots | ForEach-Object { "$($_.id)[$($_.label)]($([Math]::Round($_.x,1)),$([Math]::Round($_.z,1))) r=$($_.radius)" }) -join ' ; '))
    Note ("npcs: " + (($p0.npcs | ForEach-Object { "$($_.id)/$($_.name) present=$($_.present)($([Math]::Round($_.x,1)),$([Math]::Round($_.z,1)))" }) -join ' ; '))
    # 用真实 W/A/S/D 校准方向（320ms）
    $keys = @(
        @{ n='W'; vk=0x57; scan=0x11; dx=0.0; dz=0.0 },
        @{ n='S'; vk=0x53; scan=0x1F; dx=0.0; dz=0.0 },
        @{ n='A'; vk=0x41; scan=0x1E; dx=0.0; dz=0.0 },
        @{ n='D'; vk=0x44; scan=0x20; dx=0.0; dz=0.0 }
    )
    foreach($k in $keys){ $before=GetPos ("cal-" + $k.n + '-before'); Hold ([byte]$k.vk) ([byte]$k.scan) 320; Start-Sleep -Milliseconds 140; $after=GetPos ("cal-" + $k.n + '-after'); if($before -and $after){ $k.dx = $after.px - $before.px; $k.dz = $after.pz - $before.pz }; Note ("delta[$($k.n)] dx=$([Math]::Round($k.dx,2)) dz=$([Math]::Round($k.dz,2))") }
    $rec.calib = $keys | ForEach-Object { @{ n=$_.n; dx=$_.dx; dz=$_.dz } }
    # 目标：label 匹配 House/Home 的 spot，否则 door id；从 farm 走到距离 < radius*0.9
    $target = @($p0.spots | Where-Object { $_.label -match 'House|Home' -and $_.id -notmatch 'doorIn' } | Select-Object -First 1)
    if(-not $target){ $target = @($p0.spots | Where-Object { $_.id -match 'ranch:door\d' } | Select-Object -First 1) }
    if(-not $target -or $target.Count -eq 0){ throw 'no House/door spot target' }
    $tg = $target[0]; $rec.target = $tg
    Note ("TARGET id=$($tg.id) label=[$($tg.label)] x=$([Math]::Round($tg.x,2)) z=$([Math]::Round($tg.z,2)) r=$($tg.radius)")
    $pos = $p0
    for($i=1; $i -le 30; $i++){
        $dx = $tg.x - $pos.px; $dz = $tg.z - $pos.pz; $dist = [Math]::Sqrt($dx*$dx+$dz*$dz)
        if($dist -lt ([double]$tg.radius)*0.85 + 0.15){ break }
        $best=$null; $bestDot=-1e9
        foreach($k in $keys){ $dot = $k.dx*$dx + $k.dz*$dz; if($dot -gt $bestDot){ $bestDot=$dot; $best=$k } }
        if(-not $best -or $bestDot -le 0){ Note "no positive direction dot=$bestDot"; break }
        $holdMs = [int]([Math]::Min(520, [Math]::Max(180, ($dist / [Math]::Sqrt($best.dx*$best.dx+$best.dz*$best.dz)) * 320)))
        Hold ([byte]$best.vk) ([byte]$best.scan) $holdMs; Start-Sleep -Milliseconds 140
        $nxt = GetPos ("walk-$i-" + $best.n)
        if(-not $nxt){ break }
        $rec.steps += [ordered]@{ i=$i; key=$best.n; holdMs=$holdMs; fromX=$pos.px; fromZ=$pos.pz; toX=$nxt.px; toZ=$nxt.pz; distBefore=$dist }
        $pos = $nxt
    }
    $dx = $tg.x - $pos.px; $dz = $tg.z - $pos.pz; $dist=[Math]::Sqrt($dx*$dx+$dz*$dz); Note ("arrived dist=$([Math]::Round($dist,2)) player=($([Math]::Round($pos.px,2)),$([Math]::Round($pos.pz,2)))")
    if($dist -lt 1.3){
        ActivateGame; Tap 0x20 0x39; Start-Sleep -Milliseconds 2100; $s1 = GetDom 'after-door-space'
        Shot (Join-Path $ev 'r8-door-space')
        $p1 = GetPos 'after-door'
        if($s1 -and ($s1.luRoot -match '--dialog') -and $s1.dlgClass -match 'is-open'){
            # 若对话已开，按 Space 推进到 ask/choice 出现（最多 12 次）
            for($j=1; $j -le 12; $j++){
                $hasChoice = @($s1.choices).Count -gt 0
                if($hasChoice -or ($s1.askText -and $s1.askText.Trim().Length -gt 0)){ break }
                ActivateGame; Tap 0x20 0x39; Start-Sleep -Milliseconds 1300; $s1 = GetDom ("door-dialog-$j")
            }
            Shot (Join-Path $ev 'r8-door-dialog')
        }
    }
    $rec.finishedAt=(Get-Date -Format o)
} catch { $rec.errors += $_.Exception.ToString(); Note ("ERR: " + $_.Exception.Message) }
$rec | ConvertTo-Json -Depth 24 | Set-Content -LiteralPath (Join-Path $ev 'r8-nav-result.json') -Encoding UTF8
Note "done errors=$($rec.errors.Count)"
