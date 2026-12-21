param(
  [string]$VisualRoot = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\godot-visual',
  [string]$Cli = 'E:\Downloads\DeepSeek\GTBox\src\GTBox.Cli\bin\Debug\net10.0\gtbox-cli.exe',
  [string]$Samples = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\godot\samples'
)
# 隔离数据目录采集：extract（若尚未提取）→ 全量填确定性中文测试译文 → godotoverlay --run-copy。
# 只写 $VisualRoot\data-ext；原始 samples 只读。可重复运行：已提取项目不重复 extract；已填过译文检测【中】前缀跳过。
$ErrorActionPreference = 'Continue'
$env:GTBOX_DATA_DIR = Join-Path $VisualRoot 'data-ext'
$env:APPDATA = Join-Path $VisualRoot 'runtime\appdata-cli'
$env:LOCALAPPDATA = Join-Path $VisualRoot 'runtime\localappdata-cli'
$logs = Join-Path $VisualRoot 'out\cli'; New-Item -ItemType Directory -Force -Path $logs, $env:GTBOX_DATA_DIR, $env:APPDATA, $env:LOCALAPPDATA | Out-Null
$map = [ordered]@{
  'interdimensional' = Join-Path $Samples 'interdimensional\InterdimensionalTFRogueWIN.exe'
  'sachiko'          = Join-Path $Samples 'sachiko\SachikoNoKoufukuron.exe'
  'zombie-survival'  = Join-Path $Samples 'zombie-survival\ZombieSurvivalGame.exe'
  'succubus-manor'   = Join-Path $Samples 'succubus-manor\Succ.exe'
}
$patchPy = 'E:\Downloads\DeepSeek\GTBox\tools\compat-godot\patch_project.py'
foreach ($name in $map.Keys) {
  $game = $map[$name]; $log = Join-Path $logs "$name.log"
  Write-Output "================ $name ================"
  if (-not (Test-Path $game)) { Write-Output "missing $game"; continue }
  $projsBefore = @(Get-ChildItem (Join-Path $env:GTBOX_DATA_DIR 'projects') -Filter '*.project.json' -ErrorAction SilentlyContinue | ForEach-Object { $_.FullName })
  # info 只读
  "`n### info`n" + (& $Cli info --game $game 2>&1 | Out-String) | Add-Content $log -Encoding UTF8
  $preLog = Join-Path $logs "extract-$name.log"
  if ((Test-Path $preLog) -and -not (Select-String -Path $log -SimpleMatch 'pck 来源' -Quiet)) { Get-Content $preLog -Raw -Encoding UTF8 | Add-Content $log -Encoding UTF8 }
  if (-not (Test-Path $log) -or -not (Select-String -Path $log -SimpleMatch 'pck 来源' -Quiet)) {
    "`n### extract`n" + (& $Cli extract --game $game --from en 2>&1 | Out-String) | Add-Content $log -Encoding UTF8
  }
  $projsAfter = @(Get-ChildItem (Join-Path $env:GTBOX_DATA_DIR 'projects') -Filter '*.project.json' -ErrorAction SilentlyContinue)
  # 为新出现的项目（或日志里刚提取的）填译文。
  $newProj = $projsAfter | Where-Object { $projsBefore -notcontains $_.FullName }
  if (-not $newProj) { $newProj = $projsAfter | Sort-Object LastWriteTime -Descending | Select-Object -First 1 }
  foreach ($p in $newProj) {
    $raw = Get-Content $p.FullName -Raw -Encoding UTF8
    if ($raw -match '【中】') { Write-Output "project already marked: $($p.Name)" }
    else {
      $out = python $patchPy $p.FullName all 2>&1
      "`n### patch $($p.Name)`n$out" | Add-Content $log -Encoding UTF8
      Write-Output "patched $($p.Name): $out"
    }
    $pj = $raw | ConvertFrom-Json
    $segs = $pj.Segments; if (-not $segs) { $segs = $pj.segments }
    $sum = $segs | Group-Object { ($_.File -replace '\|.*','') } -NoElement | ForEach-Object { "$($_.Name)=$($_.Count)" }
    Write-Output ("segments total={0}; by source: {1}" -f $segs.Count, ($sum -join ', '))
    "`n### segments total=$($segs.Count); by source: $($sum -join ', ')" | Add-Content $log -Encoding UTF8
  }
  # run-copy（全量译文情况下观察跳过二进制）
  $rc = (& $Cli godotoverlay --game $game --run-copy 2>&1 | Out-String)
  "`n### run-copy`n$rc" | Add-Content $log -Encoding UTF8
  Write-Output $rc
}
