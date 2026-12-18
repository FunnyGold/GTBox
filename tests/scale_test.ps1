param(
    [int]$Maps = 60,
    [int]$LinesPerMap = 200,
    [string]$Root = ""
)

# 生成一个"大" MV 游戏并用 CLI 跑全流程，记录耗时（用于性能基线，不参与发布）
$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$repo = Split-Path -Parent $here
if ([string]::IsNullOrWhiteSpace($Root)) { $Root = Join-Path $repo "dist\_scale\ScaleMv" }
if (Test-Path $Root) { Remove-Item $Root -Recurse -Force }
$data = Join-Path $Root "www\data"
$js = Join-Path $Root "www\js"
New-Item -ItemType Directory -Force -Path $data, $js | Out-Null
[IO.File]::WriteAllText((Join-Path $Root "Game.exe"), "MZ", (New-Object Text.UTF8Encoding($false)))
[IO.File]::WriteAllText((Join-Path $js "rpg_core.js"), "// core", (New-Object Text.UTF8Encoding($false)))
[IO.File]::WriteAllText((Join-Path $js "plugins.js"), "var `$plugins = [`r`n];", (New-Object Text.UTF8Encoding($false)))
[IO.File]::WriteAllText((Join-Path $data "System.json"), '{"gameTitle":"性能测试","terms":{"basic":["レベル"]}}', (New-Object Text.UTF8Encoding($false)))

$sb = New-Object Text.StringBuilder
for ($m = 1; $m -le $Maps; $m++) {
    $lines = New-Object System.Collections.Generic.List[string]
    for ($i = 0; $i -lt $LinesPerMap; $i++) {
        $lines.Add('{"code":401,"indent":0,"parameters":["これは性能テスト用のテキストです。番号' + $i + '"]},')
    }
    $json = '{"displayName":"マップ' + $m + '","events":[{"id":1,"name":"NPC' + $m + '","pages":[{"list":[' + ($lines -join '') + '{"code":0,"parameters":[]}]}]}]}'
    [IO.File]::WriteAllText((Join-Path $data ("Map{0:D3}.json" -f $m)), $json, (New-Object Text.UTF8Encoding($false)))
}

Write-Host "生成完成：$Maps 个地图 × $LinesPerMap 行 = $($Maps * $LinesPerMap) 条文本"

$cli = Join-Path $repo "src\GTBox.Cli\bin\Debug\net10.0\gtbox-cli.exe"
if (-not (Test-Path $cli)) { throw "找不到 gtbox-cli.exe，先 dotnet build" }

function Time-Step([string]$name, [scriptblock]$block) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $out = & $block 2>&1
    $sw.Stop()
    $proc = Get-Process -Name gtbox-cli -ErrorAction SilentlyContinue | Sort-Object StartTime -Descending | Select-Object -First 1
    Write-Host ("[{0}] {1:N1}s" -f $name, $sw.Elapsed.TotalSeconds)
    $out | Select-Object -Last 3 | ForEach-Object { Write-Host ("    " + $_) }
    return $sw.Elapsed.TotalSeconds
}

$extract = Time-Step "extract" { & $cli extract --game $Root }
$translate = Time-Step "translate(echo)" { & $cli translate --game $Root --provider echo --from ja --to zh-CN }
$apply = Time-Step "apply" { & $cli apply --game $Root }
$restore = Time-Step "restore" { & $cli restore --game $Root }

Write-Host ""
Write-Host ("结果：extract {0:N1}s / translate {1:N1}s / apply {2:N1}s / restore {3:N1}s" -f $extract, $translate, $apply, $restore)
