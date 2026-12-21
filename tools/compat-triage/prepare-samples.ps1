#requires -Version 5.1
# 只读源目录 -> 隔离副本（robocopy）。绝不写 E:\Other\Game 或 H。
$ErrorActionPreference = 'Continue'
$t = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\triage'
$samples = Get-Content -Raw -Encoding UTF8 (Join-Path $t 'samples.json') | ConvertFrom-Json
foreach ($s in $samples) {
  $marker = Join-Path $s.dstRoot '_copy-complete.txt'
  if (Test-Path -LiteralPath $marker) { Write-Output "SKIP $($s.key)"; continue }
  $dest = $s.dstRoot
  if (Test-Path -LiteralPath $dest) { Remove-Item -LiteralPath $dest -Recurse -Force }
  New-Item -ItemType Directory -Force -Path $dest | Out-Null
  $sw = [Diagnostics.Stopwatch]::StartNew()
  robocopy $s.srcRoot $dest /E /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
  $rc = $LASTEXITCODE
  $srcHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $s.srcExe).Hash
  $dstHash = if (Test-Path -LiteralPath $s.dstExe) { (Get-FileHash -Algorithm SHA256 -LiteralPath $s.dstExe).Hash } else { 'MISSING' }
  $ok = ($rc -lt 8 -and (Test-Path -LiteralPath $s.dstExe) -and ($srcHash -eq $dstHash))
  $rec = "key=$($s.key) rc=$rc seconds=$([math]::Round($sw.Elapsed.TotalSeconds,1)) exeMatch=$($srcHash -eq $dstHash) srcExeSha256=$srcHash ok=$ok"
  Add-Content -LiteralPath (Join-Path $t 'evidence\copy-log.txt') -Value $rec -Encoding UTF8
  Write-Output $rec
  if ($ok) { Set-Content -LiteralPath $marker -Value ("{0} rc={1} sha256={2}" -f (Get-Date).ToString('o'), $rc, $dstHash) -Encoding UTF8 }
}
Write-Output 'ALL DONE'
