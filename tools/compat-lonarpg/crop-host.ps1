#requires -Version 5.1
# 从宿主整窗截图（WinProbe.Capture 已激活并置顶，避免并发遮挡）裁切 RGSS Player 区域，
# 重算像素统计并 OCR，消除并行桌面遮挡对子窗屏幕直采的污染。
param(
    [Parameter(Mandatory = $true)][string]$Tag
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if (-not ('CompatTriage.WinProbe' -as [type])) { Add-Type -Path (Join-Path $repoRoot 'tools\compat-triage\WinProbe.cs') -ReferencedAssemblies @('System.Drawing.dll') }
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }
$utf8 = New-Object System.Text.UTF8Encoding($false)
$runnerRoot = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\lonarpg\'
$evDir = Join-Path $runnerRoot "evidence\host-$Tag"
$outDir = Join-Path $evDir 'hostcrops'
[void](New-Item -ItemType Directory -Force -Path $outDir)
$ocrExe = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\other\tools\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'
function Invoke-Ocr([string]$Png, [string]$Lang) {
    $out = & $ocrExe $Png $Lang 2>&1 | Out-String
    $text = ''
    foreach ($line in ($out -split "`r?`n")) { if ($line.StartsWith('TEXT=')) { $text = $line.Substring(5) } }
    return @{ rc = $LASTEXITCODE; text = $text; raw = $out }
}
$summary = New-Object System.Collections.ArrayList
$files = Get-ChildItem -LiteralPath $evDir -Filter '03-t*.geometry.json' | Sort-Object { [double](($_.Name -replace '^03-t','') -replace '\.geometry\.json$','') }
foreach ($f in $files) {
    $stage = ($f.Name -replace '^03-','' -replace '\.geometry\.json$','')
    $g = Get-Content -LiteralPath $f.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
    $hostRect = @($g.host.rect); $hostX = [int]$hostRect[0]; $hostY = [int]$hostRect[1]; $hostW = [int]$hostRect[2]; $hostH = [int]$hostRect[3]
    $hostPng = Join-Path $evDir ("03-" + $stage + ".png")
    if (-not (Test-Path -LiteralPath $hostPng)) { continue }
    # 优先 RGSS Player；部分阶段只列出 Static 容器，则取容器
    $game = @($g.hostDescendants | Where-Object { $_.visible -and $_.cls -eq 'RGSS Player' }) | Select-Object -First 1
    $isContainer = $false
    if (-not $game) { $game = @($g.hostDescendants | Where-Object { $_.visible -and $_.cls -eq 'Static' -and $_.width -gt 100 }) | Select-Object -First 1 }
    if (-not $game) { continue }
    $gr = @($game.rect); $x = [int]$gr[0] - $hostX; $y = [int]$gr[1] - $hostY; $w = [int]$gr[2]; $h = [int]$gr[3]
    if ($x -lt 0) { $x = 0 }; if ($y -lt 0) { $y = 0 }
    if ($x + $w -gt $hostW) { $w = $hostW - $x }; if ($y + $h -gt $hostH) { $h = $hostH - $y }
    $outPng = Join-Path $outDir ("$stage.game.png")
    $bmp = New-Object System.Drawing.Bitmap $hostPng
    $crop = $bmp.Clone((New-Object System.Drawing.Rectangle $x, $y, $w, $h), $bmp.PixelFormat)
    $crop.Save($outPng, [System.Drawing.Imaging.ImageFormat]::Png)
    $crop.Dispose(); $bmp.Dispose()
    $st = [CompatTriage.WinProbe]::Stats($outPng)
    $en = Invoke-Ocr $outPng 'en-US'; $zh = Invoke-Ocr $outPng 'zh-Hans-CN'
    [IO.File]::WriteAllText((Join-Path $outDir "$stage.en.txt"), $en.raw, $utf8)
    [IO.File]::WriteAllText((Join-Path $outDir "$stage.zh.txt"), $zh.raw, $utf8)
    $rec = [ordered]@{ stage = $stage; at = $g.at; elapsedSec = $g.elapsedSec; gameHwnd = $game.hwnd; gameCls = $game.cls; gameTitle = $game.title; gameRectScreen = $gr; hostRect = $hostRect; crop = @($x, $y, $w, $h); isContainer = $isContainer; meanLuma = $st.meanLuma; stdLuma = $st.stdLuma; darkRatio = $st.darkRatio; distinctColors = $st.distinctColors; ocrEn = $en.text; ocrZh = $zh.text }
    [void]$summary.Add($rec)
    "{0} atSec={1} crop={2},{3},{4}x{5} luma={6} std={7} dark={8} colors={9} | OCR-en='{10}'" -f $stage, $g.elapsedSec, $x, $y, $w, $h, $st.meanLuma, $st.stdLuma, $st.darkRatio, $st.distinctColors, $en.text
}
[IO.File]::WriteAllText((Join-Path $outDir 'summary.json'), ((ConvertTo-Json -InputObject @($summary) -Depth 10) + "`n"), $utf8)
