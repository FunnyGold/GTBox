#requires -Version 5.1
# Round6 补充验证：取得 line1 的 DOM 字幕状态；此后持续真实 Space 推进开场全部旁白（含打字中跳过/下一句），
# 观察 overlay 随换句更新并在对话关闭后隐藏；最后截 HUD/世界画面 OCR。只操作隔离副本。
param([string]$Tag = 'round6-advance', [int]$WaitSec = 45, [int]$MaxPresses = 18)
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
$ev = Join-Path $root "docs\evidence\electron-sunmeadow\$Tag"; [void](New-Item -ItemType Directory -Force -Path $ev)
$gameDir = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\new-electron\games\electron-sunmeadow'
$ocrExe = Join-Path $root 'tools\compat-other-engine\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'
function Note([string]$m) { Write-Host ("{0} {1}" -f (Get-Date -Format 'HH:mm:ss.fff'), $m) }
function Eval([string]$ws, [string]$expr, [int]$timeout = 650) {
    $q = ConvertTo-Json -InputObject $expr -Compress
    $msg = '{"id":7,"method":"Runtime.evaluate","params":{"expression":' + $q + ',"returnByValue":true,"awaitPromise":false}}'
    try { $raw = [ElectronProbe.Cdp2]::Exchange($ws, @($msg), $timeout) } catch { return '' }
    foreach ($line in ($raw -split "`n")) { $line = $line.Trim(); if (-not $line) { continue }; try { $n = $line | ConvertFrom-Json } catch { continue }; if ($n.PSObject.Properties.Name -contains 'id' -and [int]$n.id -eq 7) { if ($n.result.PSObject.Properties.Name -contains 'result' -and $n.result.result.PSObject.Properties.Name -contains 'value') { return [string]$n.result.result.value }; return '' } }
    return ''
}
function OcrSave([string]$png, [string]$prefix) {
    $out = [ordered]@{}
    foreach ($lang in 'en-US', 'zh-Hans-CN') { $raw = (& $ocrExe $png $lang 2>&1 | Out-String); $tag = if ($lang -eq 'zh-Hans-CN') { 'zh' } else { 'en' }; [IO.File]::WriteAllText(($prefix + ".ocr.$tag.txt"), $raw, (New-Object System.Text.UTF8Encoding($false))); $text = ''; foreach ($line in ($raw -split "`r?`n")) { if ($line.StartsWith('TEXT=')) { $text = $line.Substring(5) } }; $out[$lang] = $text }; return $out
}
function SaveShot([IntPtr]$hwnd, [string]$prefix) {
    $wi = [CompatTriage.WinProbe]::Info($hwnd, $true); $w = [int]$wi.rect[2]; $h = [int]$wi.rect[3]; $info = [ordered]@{}
    $pw = $prefix + '-printwindow.png'; $bmp = [Drawing.Bitmap]::new($w, $h); $g = [Drawing.Graphics]::FromImage($bmp); $hdc = $g.GetHdc(); try { [void][CompatTriage.WinProbe]::PrintWindow($hwnd, $hdc, 2) } finally { $g.ReleaseHdc($hdc); $g.Dispose() }; $bmp.Save($pw, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); $info.printWindow = [ordered]@{ stats = [CompatTriage.WinProbe]::Stats($pw); ocr = (OcrSave $pw $prefix) }
    $scr = $prefix + '-screen.png'; if ([CompatTriage.WinProbe]::Capture($hwnd, $scr, $false)) { $info.screen = [ordered]@{ stats = [CompatTriage.WinProbe]::Stats($scr); ocr = (OcrSave $scr $prefix) } }
    return $info
}
$sampleExpr = @'
JSON.stringify((function(){
  var ui=document.querySelector('#luminati-ui'); var dlg=ui?ui.querySelector('.lu-dialog'):null; var te=dlg?dlg.querySelector('.lu-dialog__text'):null;
  var spans=te?Array.from(te.querySelectorAll('.lu-c')):[]; var on=spans.filter(function(s){return s.classList.contains('is-on');});
  var host=document.getElementById('__gtbox_type_overlay'); var box=host&&host.shadowRoot?host.shadowRoot.firstElementChild:null;
  var gt={}; try{gt=typeof window.__gtboxStats==='function'?JSON.parse(window.__gtboxStats()):{missing:1};}catch(e){}
  return {luRoot:ui?ui.className:null,dlgClass:dlg?dlg.className:null,text:te?te.innerText:null,spanCount:spans.length,onCount:on.length,firstSpan:spans.length?spans[0].outerHTML:'',
    overlayText:box?box.textContent:null,overlayDisplay:box?box.style.display:null,
    overlayTextInBody:!!box&&document.body.innerText.indexOf(box.textContent||'@@@')>=0,
    bodyText:(document.body?document.body.innerText:'').slice(0,700),stats:gt};
})())
'@
$rec = [ordered]@{ startedAt = (Get-Date -Format o); samples = @(); finalShot = $null; errors = @() }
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
    $btnExpr = "JSON.stringify({body:(document.body?document.body.innerText:'').slice(0,1500),buttons:Array.from(document.querySelectorAll('button')).map(function(b){var r=b.getBoundingClientRect();return {t:(b.innerText||'').trim(),x:Math.round(r.left),y:Math.round(r.top),w:Math.round(r.width),h:Math.round(r.height),vis:r.width>0&&r.height>0};}).filter(function(b){return b.vis&&b.t;})})"
    $btn = $null
    while ($sw.Elapsed.TotalSeconds -lt $WaitSec) { $rb = Eval $ws $btnExpr 250; if ($rb) { try { $b = $rb | ConvertFrom-Json; if ($b.body -match '感谢游玩|Thank you for playing' -and $b.buttons) { $btn = @($b.buttons | Where-Object { $_.t -match 'Continue|继续' -and $_.t -notmatch 'Support|赞助' }) | Select-Object -First 1; if ($btn) { break } } } catch { } }; Start-Sleep -Milliseconds 300 }
    if (-not $btn) { throw 'no Continue button' }
    [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$wi.hwndValue); Start-Sleep -Milliseconds 300
    $wiNow = [CompatTriage.WinProbe]::Info([IntPtr]$wi.hwndValue, $true); [CompatTriage.WinProbe]::RealClick([int]($wiNow.clientScreen[0] + $btn.x + $btn.w / 2), [int]($wiNow.clientScreen[1] + $btn.y + $btn.h / 2))
    $swC = [Diagnostics.Stopwatch]::StartNew(); $okChoice = $false
    while ($swC.Elapsed.TotalSeconds -lt 8 -and -not $okChoice) { Start-Sleep -Milliseconds 250; $rb = Eval $ws "document.body?document.body.innerText.slice(0,500):''" 150; if ($rb -match '新的旅程|回到农场') { $okChoice = $true } }
    Start-Sleep -Milliseconds 600
    function Take([string]$label, [int]$timeout = 650) {
        $raw = Eval $ws $sampleExpr $timeout; $s = $null; try { $s = $raw | ConvertFrom-Json } catch { }
        $rec.samples += [ordered]@{ label = $label; at = (Get-Date -Format 'HH:mm:ss.fff'); data = $s }
        $ov=[string]$s.overlayText; if($ov.Length -gt 46){$ov=$ov.Substring(0,46)}
        $bd=([string]$s.bodyText -replace "`r?`n",' | '); if($bd.Length -gt 180){$bd=$bd.Substring(0,180)}
        if ($s) { Note ("[{0}] luRoot='{1}' dlg='{2}' spans={3} on={4} overlayDisp={5} overlay=[{6}] hits={7} twHits={8} twOverlay={9} body=[{10}]" -f $label, $s.luRoot, $s.dlgClass, $s.spanCount, $s.onCount, $s.overlayDisplay, $ov, $s.stats.hits, $s.stats.typewriterHits, $s.stats.typewriterOverlay, $bd) } else { Note ("[{0}] eval empty" -f $label) }
        return $s
    }
    [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$wi.hwndValue); Start-Sleep -Milliseconds 350
    [Round6.Input]::Space()
    Start-Sleep -Milliseconds 1900
    $null = Take 'line1-dom' 700
    $shot1 = SaveShot ([IntPtr]$wi.hwndValue) (Join-Path $ev 'r6adv-line1')
    $rec['line1Shot'] = [ordered]@{ printWindow = $shot1.printWindow.stats; screen = $shot1.screen.stats; ocrZh = $shot1.printWindow.ocr['zh-Hans-CN'] }
    $closed = $false
    for ($i = 1; $i -le $MaxPresses; $i++) {
        [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$wi.hwndValue); Start-Sleep -Milliseconds 180
        [Round6.Input]::Space(); Start-Sleep -Milliseconds 1250
        $s = Take ("press-{0}" -f $i) 600
        if ($s -and ($s.luRoot -notmatch '--dialog' -or $s.dlgClass -notmatch 'is-open')) { $closed = $true; break }
    }
    Start-Sleep -Milliseconds 1200
    $final = Take 'final' 700
    $fshot = SaveShot ([IntPtr]$wi.hwndValue) (Join-Path $ev 'r6adv-final')
    $rec.finalShot = [ordered]@{ printWindow = $fshot.printWindow.stats; screen = $fshot.screen.stats; ocrZh = $fshot.printWindow.ocr['zh-Hans-CN']; ocrEn = $fshot.printWindow.ocr['en-US'] }
    $rec['dialogClosedDetected'] = $closed
    $rec.finishedAt = (Get-Date -Format o)
} catch { $rec.errors += $_.Exception.ToString(); Note ("ERR: " + $_.Exception.Message) }
$rec | ConvertTo-Json -Depth 24 | Set-Content -LiteralPath (Join-Path $ev 'r6-advance-result.json') -Encoding UTF8
Note "done errors=$($rec.errors.Count)"
