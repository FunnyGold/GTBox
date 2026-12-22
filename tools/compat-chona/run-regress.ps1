param([string]$Key,[string[]]$Tags,[string]$Offsets='12,20,28',[int]$WaitSec=32)
$b='E:\Downloads\DeepSeek\GTBox\tools\compat-chona\build-debug\GTBox.exe'
$root='E:\Downloads\DeepSeek\GTBox'; $ev=Join-Path $root 'tools\compat-chona\evidence'
foreach($tag in $Tags){
  $out=Join-Path $env:TEMP ("round-$tag.log"); Set-Location $root
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools\compat-chona\run-host-chona.ps1') -Key $Key -HostExe $b -SampleOffsets $Offsets -WaitSec $WaitSec -WaitFreeSec 180 -Tag $tag *> $out
  $lines=@(Get-Content $out -Encoding UTF8 -ErrorAction SilentlyContinue)
  $sub=@(); foreach($l in $lines){ if($l -match '\[t(\d+)\] 子窗 0x.*meanLuma=([\d.]+).*colors=(\d+)'){ $sub += "t$($Matches[1]):l$($Matches[2])/c$($Matches[3])" } }
  $ocr=@(); foreach($l in $lines){ if($l -match '\[t(\d+)\] OCR-en\(len=(\d+)\)=(.*)$'){ $ocr += "t$($Matches[1]):$($Matches[3])" } }
  $close=@($lines | Where-Object {$_ -match '关闭观察毫秒|关闭后最终|检测到已有|异常|未等到'} | ForEach-Object { if($_.Length -gt 240){$_.Substring(0,240)}else{$_} })
  $gate=@(Get-ChildItem "E:\Downloads\DeepSeek\gtbox-compat-20261221\library5\data\$Key-h18732-$tag\logs\*.log" -ErrorAction SilentlyContinue | ForEach-Object { Get-Content $_.FullName -Encoding UTF8 | Select-String -Pattern 'Unity 启动门控|宽高比' | ForEach-Object {$_.Line} })
  Write-Output "===== $Key $tag"; $gate | ForEach-Object { Write-Output ("GATE " + $_) }
  Write-Output ("SUB " + ($sub -join ' ')); Write-Output ("OCR " + (($ocr | Select-Object -First 3) -join ' | '))
  $close | ForEach-Object { Write-Output ("CLOSE " + $_) }
}