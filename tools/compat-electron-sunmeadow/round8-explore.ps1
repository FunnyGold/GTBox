#requires -Version 5.1
# Round8 只读探索：推进完 intro（记录说话人名 DOM/是否已译），对话关闭瞬间采样 toast DOM/OCR（验证是否 canvas），
# 然后真实按键尝试进屋/交互以到达 ask/选项；每步只读 DOM/截图，不改游戏状态/文件。
param([string]$Tag = 'round8-explore', [int]$WaitSec = 45)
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
function Eval([string]$ws, [string]$expr, [int]$timeout = 450) {
    $q = ConvertTo-Json -InputObject $expr -Compress
    $msg = '{"id":7,"method":"Runtime.evaluate","params":{"expression":' + $q + ',"returnByValue":true,"awaitPromise":false}}'
    try { $raw = [ElectronProbe.Cdp2]::Exchange($ws, @($msg), $timeout) } catch { return '' }
    foreach ($line in ($raw -split "`n")) { $line = $line.Trim(); if (-not $line) { continue }; try { $n = $line | ConvertFrom-Json } catch { continue }; if ($n.PSObject.Properties.Name -contains 'id' -and [int]$n.id -eq 7) { if ($n.result.PSObject.Properties.Name -contains 'result' -and $n.result.result.PSObject.Properties.Name -contains 'value') { return [string]$n.result.result.value }; return '' } }
    return ''
}
$expr = @'
JSON.stringify((function(){
  var ui=document.querySelector('#luminati-ui'); var dlg=ui?ui.querySelector('.lu-dialog'):null;
  var te=dlg?dlg.querySelector('.lu-dialog__text'):null; var ask=dlg?dlg.querySelector('.lu-dialog__ask-text'):null;
  var nameEl=dlg?dlg.querySelector('.lu-dialog__name'):null; var sp=dlg?dlg.querySelector('.lu-dialog__speaker'):null; var ti=dlg?dlg.querySelector('.lu-dialog__title'):null;
  var spans=te?Array.from(te.querySelectorAll('.lu-c')):[]; var askSpans=ask?Array.from(ask.querySelectorAll('.lu-c')):[];
  var choices=Array.from(document.querySelectorAll('.lu-choice')).map(function(c){var r=c.getBoundingClientRect();return {cls:c.className,text:c.textContent,label:(c.querySelector('.lu-choice__label')?c.querySelector('.lu-choice__label').textContent:null),labelHtml:(c.querySelector('.lu-choice__label')?c.querySelector('.lu-choice__label').outerHTML:null),liHtml:c.outerHTML.slice(0,260),rect:[Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)]};});
  var toasts=Array.from(document.querySelectorAll('.lu-toast')).map(function(t){var r=t.getBoundingClientRect();return {cls:t.className,text:t.textContent,innerText:t.innerText,childTags:Array.from(t.children).map(function(c){return c.tagName+'.'+(c.className||'');}),canvasCount:t.querySelectorAll('canvas').length,rect:[Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)],html:t.outerHTML.slice(0,320)};});
  var host=document.getElementById('__gtbox_type_overlay'); var box=host&&host.shadowRoot?host.shadowRoot.firstElementChild:null;
  var gt={}; try{gt=JSON.parse(window.__gtboxStats());}catch(e){gt={err:String(e)};}
  var rr=function(el){if(!el)return null;var r=el.getBoundingClientRect();return [Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)];};
  return {luRoot:ui?ui.className:null,dlgClass:dlg?dlg.className:null,text:te?te.innerText:null,textSpans:spans.length,textOn:spans.filter(function(s){return s.classList.contains('is-on');}).length,
    askText:ask?ask.innerText:null,askRect:rr(ask),askSpans:askSpans.length,askOn:askSpans.filter(function(s){return s.classList.contains('is-on');}).length,
    speaker:(sp?sp.textContent:null),speakerHtml:(sp?sp.outerHTML:null),title:(ti?ti.textContent:null),titleHtml:(ti?ti.outerHTML:null),nameClass:(nameEl?nameEl.className:null),
    choices:choices,toasts:toasts,overlayText:(box?box.textContent:null),overlayDisplay:(box?box.style.display:null),
    body:(document.body?document.body.innerText:'').slice(0,1000),stats:gt};
})())
'@
$rec = [ordered]@{ startedAt = (Get-Date -Format o); samples = @(); notes = @(); errors = @() }
try {
    $sw = [Diagnostics.Stopwatch]::StartNew(); $port = 0; $pid0 = 0
    while ($sw.Elapsed.TotalSeconds -lt $WaitSec -and -not $port) { $p = @(Get-CimInstance Win32_Process -Filter "Name='Sunmeadow Ranch.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($gameDir, [StringComparison]::OrdinalIgnoreCase) -and ([string]$_.CommandLine -match '--remote-debugging-port=(\d+)') }); if ($p.Count -gt 0) { $pid0 = [int]$p[0].ProcessId; $port = [int]([regex]::Match([string]$p[0].CommandLine, '--remote-debugging-port=(\d+)').Groups[1].Value) }; if (-not $port) { Start-Sleep -Milliseconds 400 } }
    if (-not $port) { throw 'no game port' }
    $ws = $null
    while (-not $ws -and $sw.Elapsed.TotalSeconds -lt $WaitSec) { try { $raw = (Invoke-WebRequest -Uri "http://127.0.0.1:$port/json/list" -UseBasicParsing -TimeoutSec 2).Content; $t = @($raw | ConvertFrom-Json) | Where-Object { $_.type -eq 'page' -and $_.webSocketDebuggerUrl } | Select-Object -First 1; if ($t) { $ws = [string]$t.webSocketDebuggerUrl } } catch { }; if (-not $ws) { Start-Sleep -Milliseconds 400 } }
    if (-not $ws) { throw 'no ws' }
    $wi = $null
    while ($sw.Elapsed.TotalSeconds -lt $WaitSec -and -not $wi) { $l = @([CompatTriage.WinProbe]::WindowsOf(@($pid0)) | Where-Object { $_.rect[2] -gt 800 -and $_.title -eq 'Sunmeadow Ranch' }); if ($l.Count -gt 0) { $wi = $l[0]; break }; Start-Sleep -Milliseconds 400 }
    if (-not $wi) { throw 'no window' }
    $btnExpr = "JSON.stringify({body:(document.body?document.body.innerText:'').slice(0,1500),buttons:Array.from(document.querySelectorAll('button')).map(function(b){var r=b.getBoundingClientRect();return {t:(b.innerText||'').trim(),x:Math.round(r.left),y:Math.round(r.top),w:Math.round(r.width),h:Math.round(r.height),vis:r.width>0&&r.height>0};}).filter(function(b){return b.vis&&b.t;})})"
    $btn = $null
    while ($sw.Elapsed.TotalSeconds -lt $WaitSec) { $rb = Eval $ws $btnExpr 250; if ($rb) { try { $b = $rb | ConvertFrom-Json; if ($b.body -match '感谢游玩|Thank you for playing' -and $b.buttons) { $btn = @($b.buttons | Where-Object { $_.t -match 'Continue|继续' -and $_.t -notmatch 'Support|赞助' }) | Select-Object -First 1; if ($btn) { break } } } catch { } }; Start-Sleep -Milliseconds 300 }
    if (-not $btn) { throw 'no Continue button' }
    function ActivateGame { [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$wi.hwndValue); Start-Sleep -Milliseconds 250 }
    function Tap-Space { ActivateGame; [Round8.Input]::Tap(0x20, 0x39) }
    function Hold-Key([byte]$vk, [byte]$scan, [int]$ms) { ActivateGame; [Round8.Input]::Hold($vk, $scan, $ms) }
    function Take([string]$label, [int]$timeout = 480) {
        $raw = Eval $ws $expr $timeout; $s = $null; try { $s = $raw | ConvertFrom-Json } catch { }
        $rec.samples += [ordered]@{ label = $label; at = (Get-Date -Format 'HH:mm:ss.fff'); data = $s }
        if ($s) { Note ("[{0}] luRoot='{1}' dlg='{2}' text=[{3}] spans={4}/{5} ask=[{6}] askRect={7} askOn={8}/{9} speaker=[{10}] title=[{11}] nameCls='{12}' choices={13} toasts={14} body=[{15}]" -f $label, $s.luRoot, $s.dlgClass, (([string]$s.text).Substring(0,[Math]::Min(38,([string]$s.text).Length))), $s.textOn, $s.textSpans, $s.askText, ($s.askRect -join ','), $s.askOn, $s.askSpans, $s.speaker, $s.title, $s.nameClass, $s.choices.Count, $s.toasts.Count, (([string]$s.body -replace "`r?`n",' | ').Substring(0,[Math]::Min(150,([string]$s.body -replace "`r?`n",' | ').Length)))) } else { Note ("[{0}] eval empty" -f $label) }
        return $s
    }
    function SavePng([IntPtr]$hwnd, [string]$prefix, [switch]$Ocr) {
        $wiNow = [CompatTriage.WinProbe]::Info($hwnd, $true); $w = [int]$wiNow.rect[2]; $h = [int]$wiNow.rect[3]; $png = $prefix + '-printwindow.png'; $bmp = [Drawing.Bitmap]::new($w, $h); $g = [Drawing.Graphics]::FromImage($bmp); $hdc = $g.GetHdc(); try { [void][CompatTriage.WinProbe]::PrintWindow($hwnd, $hdc, 2) } finally { $g.ReleaseHdc($hdc); $g.Dispose() }; $bmp.Save($png, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); $info = [ordered]@{ stats = [CompatTriage.WinProbe]::Stats($png); ocrZh = '' }
        if ($Ocr) { $raw = (& $ocrExe $png 'zh-Hans-CN' 2>&1 | Out-String); [IO.File]::WriteAllText(($prefix + '.ocr.zh.txt'), $raw, (New-Object System.Text.UTF8Encoding($false))); $info.ocrZh = (($raw -split "`r?`n") | Where-Object { $_ -like 'TEXT=*' } | Select-Object -First 1) }
        return $info
    }
    # 标题 -> Continue 真实点击
    ActivateGame; $wiNow = [CompatTriage.WinProbe]::Info([IntPtr]$wi.hwndValue, $true); [CompatTriage.WinProbe]::RealClick([int]($wiNow.clientScreen[0] + $btn.x + $btn.w / 2), [int]($wiNow.clientScreen[1] + $btn.y + $btn.h / 2))
    $swC = [Diagnostics.Stopwatch]::StartNew(); $okChoice = $false
    while ($swC.Elapsed.TotalSeconds -lt 8 -and -not $okChoice) { Start-Sleep -Milliseconds 250; $rb = Eval $ws "document.body?document.body.innerText.slice(0,500):''" 150; if ($rb -match '新的旅程|回到农场') { $okChoice = $true } }
    Start-Sleep -Milliseconds 600
    $rec.notes += 'choice-ready=' + $okChoice
    # 第一次 Space 进世界 intro；反复 Space 直到对话关闭（每 1.25s，按过打字中会先 complete）
    Tap-Space; Start-Sleep -Milliseconds 1500
    $closed = $false; $press = 0
    for ($i = 1; $i -le 16; $i++) {
        $s = Take ("intro-{0:d2}" -f $i) 420
        if ($i -eq 8 -or $i -eq 9) { if ($s) { $rec.notes += ("speaker@" + $i + ": sp=[" + $s.speaker + "] title=[" + $s.title + "] nameCls=" + $s.nameClass + " spHtml=" + $s.speakerHtml) } ; try { [void](SavePng ([IntPtr]$wi.hwndValue) (Join-Path $ev ("r8-speaker-" + $i)) -Ocr) } catch { } }
        if ($s -and ($s.luRoot -notmatch '--dialog' -or $s.dlgClass -notmatch 'is-open')) { $closed = $true; $press = $i; break }
        Tap-Space; Start-Sleep -Milliseconds 1100
    }
    $rec.notes += "dialogClosed=$closed atPress=$press"
    # 对话关闭瞬间/后续采样 toast（DOM + OCR）
    Start-Sleep -Milliseconds 180; $t1 = Take 'post-dialog-180ms' 380
    $shotT1 = SavePng ([IntPtr]$wi.hwndValue) (Join-Path $ev 'r8-toast-180ms') -Ocr
    Start-Sleep -Milliseconds 600; $t2 = Take 'post-dialog-800ms' 380
    Start-Sleep -Milliseconds 900; $t3 = Take 'post-dialog-1700ms' 380
    $shotT2 = SavePng ([IntPtr]$wi.hwndValue) (Join-Path $ev 'r8-toast-1700ms') -Ocr
    $rec['toastShots'] = @([ordered]@{ at = '180ms'; info = $shotT1 }, [ordered]@{ at = '1700ms'; info = $shotT2 })
    # 尝试交互：Space（交谈/查看）— 期望在屋前可进屋/触发
    Tap-Space; Start-Sleep -Milliseconds 1500; $null = Take 'try-space' 480
    # 前进 W 1.2s 再 Space
    Hold-Key 0x57 0x11 1200; Start-Sleep -Milliseconds 250; Tap-Space; Start-Sleep -Milliseconds 1400; $sW = Take 'try-w1200-space' 480
    if ($sW -and $sW.luRoot -match '--dialog' -and $sW.dlgClass -match 'is-open') { $rec.notes += 'DIALOG after w1200-space'; try { [void](SavePng ([IntPtr]$wi.hwndValue) (Join-Path $ev 'r8-dialog-after-w') -Ocr) } catch { } }
    else {
        # 再向前 1.2s + Space
        Hold-Key 0x57 0x11 1200; Start-Sleep -Milliseconds 250; Tap-Space; Start-Sleep -Milliseconds 1500; $sW2 = Take 'try-w2400-space' 480
        if ($sW2 -and $sW2.luRoot -match '--dialog' -and $sW2.dlgClass -match 'is-open') { $rec.notes += 'DIALOG after w2400-space'; try { [void](SavePng ([IntPtr]$wi.hwndValue) (Join-Path $ev 'r8-dialog-after-w2') -Ocr) } catch { } }
        else { try { [void](SavePng ([IntPtr]$wi.hwndValue) (Join-Path $ev 'r8-after-walk') -Ocr) } catch { } }
    }
    $rec.finishedAt = (Get-Date -Format o)
} catch { $rec.errors += $_.Exception.ToString(); Note ("ERR: " + $_.Exception.Message) }
$rec | ConvertTo-Json -Depth 24 | Set-Content -LiteralPath (Join-Path $ev 'r8-explore-result.json') -Encoding UTF8
Note "done errors=$($rec.errors.Count)"
