param([string]$Key,[string[]]$Tags,[string]$Offsets='24,28,32,38,44',[int]$WaitSec=52)
$b='E:\Downloads\DeepSeek\GTBox\tools\compat-chona\build-debug\GTBox.exe'
$root='E:\Downloads\DeepSeek\GTBox'
$ev='E:\Downloads\DeepSeek\GTBox\tools\compat-chona\evidence'
foreach($tag in $Tags){
  $out=Join-Path $env:TEMP ("round-$tag.log")
  Set-Location $root
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools\compat-chona\run-host-chona.ps1') -Key $Key -HostExe $b -SampleOffsets $Offsets -WaitSec $WaitSec -WaitFreeSec 180 -Tag $tag *> $out
  Copy-Item $out (Join-Path $env:TEMP ("round-keep-$tag.log")) -Force -ErrorAction SilentlyContinue
  $lines=@(Get-Content $out -Encoding UTF8 -ErrorAction SilentlyContinue)
  $sub=@(); foreach($l in $lines){ if($l -match '\[t(\d+)\] 子窗 0x.*meanLuma=([\d.]+).*colors=(\d+)'){ $sub += [pscustomobject]@{t=[int]$Matches[1];luma=[double]$Matches[2];colors=[int]$Matches[3]} } }
  $ocrT=@(); foreach($l in $lines){ if($l -match '\[t(\d+)\] 子窗OCR\(len=(\d+)\)=(.*)$'){ if([int]$Matches[2] -gt 0){ $ocrT += "$($Matches[1]):$($Matches[3])" } } }
  $hostOcr=@(); foreach($l in $lines){ if($l -match '\[t(\d+)\] OCR-en\(len=\d+\)=(.*)$'){ $hostOcr += "$($Matches[1]):$($Matches[2])" } }
  $close=@($lines | Where-Object {$_ -match '关闭观察毫秒|关闭后最终|检测到已有|异常'} | ForEach-Object { if($_.Length -gt 260){$_.Substring(0,260)}else{$_} })
  $gate=@(Get-ChildItem "E:\Downloads\DeepSeek\gtbox-compat-20261221\library5\data\$Key-h18732-$tag\logs\*.log" -ErrorAction SilentlyContinue | ForEach-Object { Get-Content $_.FullName -Encoding UTF8 | Select-String -Pattern 'Unity 启动门控|嵌入宽高比' | ForEach-Object {$_.Line} })
  $pl="$env:USERPROFILE\AppData\LocalLow\NTRMAN\$(if($Key -eq 'chona'){'Chona'}elseif($Key -eq 'christa'){'ChristaAndTonyo'}elseif($Key -eq 'adelaideinn'){'Adelaide Inn'}elseif($Key -eq 'ruralhome'){'Rural Homecoming'}else{'Adelaide Remake'})\Player.log"
  if(Test-Path $pl){ Copy-Item $pl (Join-Path $ev "player-$tag.log") -Force -ErrorAction SilentlyContinue }
  $minL=80; $minC=500; $setL=80; $setC=500; if($Key -eq 'christa'){ $minL=70; $minC=380; $setL=60; $setC=350 }
  $titleOcr=$false; foreach($s in $ocrT){ if($s -match 'Anywhere|Start|Click|Chona|Christa|Continue|Config|Extra|Credits'){ $titleOcr=$true } }
  $first=($sub | Select-Object -First 1)
  $good=($sub | Where-Object { $_.t -le 35 -and $_.luma -gt $minL -and $_.colors -gt $minC })
  $settled=($sub | Where-Object { $_.luma -gt $setL -and $_.colors -gt $setC }).Count
  $closeOk=($close -join "`n") -match 'residualGamePids=\[\]' -and ($close -join "`n") -match 'mainFg=True'
  Write-Output "===== $Key $tag"
  $gate | ForEach-Object { Write-Output ("GATE " + $_) }
  Write-Output ("SUB " + (($sub | ForEach-Object { "t$($_.t):l$($_.luma)/c$($_.colors)" }) -join ' '))
  Write-Output ("CHILD_OCR " + ($ocrT -join ' | '))
  Write-Output ("HOST_OCR " + (($hostOcr | Select-Object -First 3) -join ' | '))
  $close | ForEach-Object { Write-Output ("CLOSE " + $_) }
  Write-Output ("VERDICT $Key $tag titleOcr=$titleOcr earlyGood=$($good.Count) settledSamples=$settled closeOk=$closeOk")
  if(-not ($titleOcr -and $good.Count -gt 0 -and $settled -ge 3 -and $closeOk)){ Write-Output "STOP: $tag FAILED"; break }
}