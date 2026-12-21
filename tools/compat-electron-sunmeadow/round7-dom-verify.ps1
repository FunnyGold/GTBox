#requires -Version 5.1
# Round7 P1 real-DOM regression: isolated app-r7 + seed-r7-p1 (whole sentence + standalone prefix conflict + translated anchor).
# Reads title inline sentence <div>Follow the development on <b>Patreon</b> ...</div> before/off/on via CDP, plus PrintWindow OCR.
param([string]$Tag = 'round7-dom', [int]$WaitSec = 38)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Add-Type -Path (Join-Path $root 'tools\compat-triage\WinProbe.cs') -ReferencedAssemblies @('System.Drawing.dll')
Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CdpProbe.cs'), [Text.Encoding]::UTF8))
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
  var bolds=Array.from(document.querySelectorAll('b')).map(function(b){return {text:b.textContent,html:b.outerHTML.slice(0,160),parentText:(b.parentElement?b.parentElement.textContent:'').slice(0,320)};});
  var body=document.body?document.body.innerText:'';
  var hitEls=Array.from(document.querySelectorAll('div,p')).filter(function(e){var t=e.textContent||'';return (t.indexOf('关注开发进展')>=0||t.indexOf('【P1冲突】')>=0)&&e.children.length>0;}).slice(-4).map(function(e){return {tag:e.tagName,cls:String(e.className).slice(0,80),text:(e.textContent||'').slice(0,360),html:e.outerHTML.slice(0,520),childTags:Array.from(e.children).map(function(c){return c.tagName;})};});
  var gt={}; try{gt=JSON.parse(window.__gtboxStats());}catch(e){gt={err:String(e)};}
  return {title:document.title,url:location.href,body:body.slice(0,1300),bolds:bolds,hitEls:hitEls,stats:gt};
})())
'@
$rec = [ordered]@{ startedAt = (Get-Date -Format o); before = $null; off = $null; on = $null; shot = $null; errors = @() }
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
    # 等标题页内联句翻译出现
    $before = $null
    while ($sw.Elapsed.TotalSeconds -lt $WaitSec) {
        $rb = Eval $ws $expr 350
        if ($rb) { try { $b = $rb | ConvertFrom-Json; if ($b.body -match '关注开发进展|P1冲突|Follow the development|感谢游玩|Thank you for playing') { $before = $b; if ($b.body -match '感谢游玩|关注开发进展') { break } } } catch { } }
        Start-Sleep -Milliseconds 350
    }
    if (-not $before) { throw 'title page not ready' }
    $rec.before = $before
    Note ("[before] inline: " + (($before.hitEls | Select-Object -Last 1).text))
    Note ("[before] bolds: " + (($before.bolds | ForEach-Object { "[$($_.text)]" }) -join ' '))
    # OCR title PrintWindow
    $wiNow = [CompatTriage.WinProbe]::Info([IntPtr]$wi.hwndValue, $true); $w = [int]$wiNow.rect[2]; $h = [int]$wiNow.rect[3]
    $png = Join-Path $ev 'r7-title-printwindow.png'; $bmp = [Drawing.Bitmap]::new($w, $h); $g = [Drawing.Graphics]::FromImage($bmp); $hdc = $g.GetHdc(); try { [void][CompatTriage.WinProbe]::PrintWindow([IntPtr]$wi.hwndValue, $hdc, 2) } finally { $g.ReleaseHdc($hdc); $g.Dispose() }; $bmp.Save($png, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    $oraw = (& $ocrExe $png 'zh-Hans-CN' 2>&1 | Out-String); [IO.File]::WriteAllText((Join-Path $ev 'r7-title-printwindow.ocr.zh.txt'), $oraw, (New-Object System.Text.UTF8Encoding($false)))
    $rec.shot = [ordered]@{ stats = [CompatTriage.WinProbe]::Stats($png); ocrZh = (($oraw -split "`r?`n") | Where-Object { $_ -like 'TEXT=*' } | Select-Object -First 1) }
    # 关闭/恢复
    $offRet = Eval $ws "window.__gtboxSetEnabled ? window.__gtboxSetEnabled(false) : false" 1200; Start-Sleep -Milliseconds 800
    $roff = Eval $ws $expr 1800; if ($roff) { $rec.off = $roff | ConvertFrom-Json }
    $onRet = Eval $ws "window.__gtboxSetEnabled ? window.__gtboxSetEnabled(true) : false" 1200; Start-Sleep -Milliseconds 1200
    $ron = Eval $ws $expr 2200; if ($ron) { $rec.on = $ron | ConvertFrom-Json }
    $rec.toggleReturn = [ordered]@{ off = $offRet; on = $onRet }
    Note ("[off] inline: " + (($rec.off.hitEls | Select-Object -Last 1).text))
    Note ("[on] inline: " + (($rec.on.hitEls | Select-Object -Last 1).text))
    $rec.finishedAt = (Get-Date -Format o)
} catch { $rec.errors += $_.Exception.ToString(); Note ("ERR: " + $_.Exception.Message) }
$rec | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath (Join-Path $ev 'r7-dom-result.json') -Encoding UTF8
Note "done errors=$($rec.errors.Count)"
