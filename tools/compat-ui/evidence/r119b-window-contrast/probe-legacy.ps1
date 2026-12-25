#requires -Version 5.1
param([string]$Tag='cancel',[string]$ClickAid='LegacyMigrationCancelButton',[string]$Exe='H:\File\DeepSeek\gtbox-audit-20261224\r119b-window-contrast\build-debug\GTBox.exe')
$ErrorActionPreference='Stop'
. 'H:\File\DeepSeek\gtbox-audit-20261224\r43-repeat-tests\chona\v2-helpers.ps1'
$root='H:\File\DeepSeek\gtbox-audit-20261224\r119b-window-contrast'; $work="$root\work"; $ev="$root\evidence"; $log="$ev\probe-$Tag.txt"
function Ev($m){$l=(Get-Date).ToString('HH:mm:ss.fff')+' '+$m;Add-Content -LiteralPath $log -Value $l -Encoding UTF8;Write-Host $l}
function Snap([string]$name,[int]$x,[int]$y,[int]$w,[int]$h){
  $full=New-Object System.Drawing.Bitmap($w,$h); $g=[System.Drawing.Graphics]::FromImage($full); $g.CopyFromScreen($x,$y,0,0,$full.Size); $g.Dispose(); $full.Save((Join-Path $ev $name),[System.Drawing.Imaging.ImageFormat]::Png); $full.Dispose()
}
$gid='r119b-legacy-fixture-0001'; $legacy="$work\data\projects\$gid.project.json"; $target="$work\fakegame\R119b迁移夹具.zh-CN.gtbproj"
$app=$null; $pidH=0
try{
  $hi=Get-Item $Exe; Ev "TAG=$Tag exe=$Exe Product=$($hi.VersionInfo.ProductVersion) SHA256=$((Get-FileHash $Exe -Algorithm SHA256).Hash)"
  Ev "BEFORE legacyExists=$([bool](Test-Path -LiteralPath $legacy)) targetExists=$([bool](Test-Path -LiteralPath $target))"
  $psi=New-Object Diagnostics.ProcessStartInfo; $psi.FileName=$Exe; $psi.WorkingDirectory=(Split-Path -Parent $Exe); $psi.UseShellExecute=$false
  $psi.EnvironmentVariables.Remove('ELECTRON_RUN_AS_NODE')
  $homeDir="$work\home"; $psi.EnvironmentVariables['GTBOX_DATA_DIR']="$work\data"; $psi.EnvironmentVariables['GTBOX_NEW_OVERLAY_SKIP_GUIDE']='1'
  $psi.EnvironmentVariables['APPDATA']="$homeDir\AppData\Roaming"; $psi.EnvironmentVariables['LOCALAPPDATA']="$homeDir\AppData\Local"; $psi.EnvironmentVariables['TEMP']="$homeDir\Temp"; $psi.EnvironmentVariables['TMP']="$homeDir\Temp"; $psi.EnvironmentVariables['USERPROFILE']=$homeDir
  $app=[Diagnostics.Process]::Start($psi); $pidH=$app.Id; Ev "own pid=$pidH"
  $d=$null; $sw=[Diagnostics.Stopwatch]::StartNew()
  while($sw.Elapsed.TotalSeconds -lt 25 -and -not $d){ $d=@(Get-WinInfoList $pidH|Where-Object{$_.title -like '*旧翻译工程迁移确认*' -and $_.visible}|Select-Object -First 1)[0]; if(-not $d){Start-Sleep -Milliseconds 180} }
  if(-not $d){ Ev "WINDOWS no dialog: $((Get-WinInfoList $pidH|ForEach-Object{$_.title}) -join ' | ')"; throw '旧翻译工程迁移确认弹窗未出现' }
  Start-Sleep -Milliseconds 650
  $wr=$d.rect; $rx=[int]$wr[0]; $ry=[int]$wr[1]; $rw=[int]$wr[2]; $rh=[int]$wr[3]
  [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr][long]$d.hwndValue); Start-Sleep -Milliseconds 250
  [void](Snap "$Tag.png" $rx $ry $rw $rh)
  $de=@(Get-UiaElements ([long]$d.hwndValue)); Save-Json "$ev\$Tag-uia.json" $de
  Ev "DIALOG title='$($d.title)' rect=$rx,$ry,$rw,$rh"
  foreach($e in $de){ if($e.width -gt 0 -and $e.height -gt 0 -and -not $e.offscreen -and $e.name){ Ev ("UIA {0} aid={1} name='{2}' rect={3},{4},{5}x{6} enabled={7}" -f $e.type,$e.aid,($e.name -replace "`r?`n",' / '),$e.left,$e.top,$e.width,$e.height,$e.enabled) } }
  $hit=@($de|Where-Object{$_.aid -eq $ClickAid -and -not $_.offscreen -and $_.width -gt 2}|Select-Object -First 1)[0]
  if($null -eq $hit){ throw "未找到按钮 $ClickAid" }
  [CompatTriage.WinProbe]::RealClick([int]($hit.left+$hit.width/2),[int]($hit.top+$hit.height/2)); Ev "CLICK $ClickAid '$($hit.name)' at $([int]($hit.left+$hit.width/2)),$([int]($hit.top+$hit.height/2))"
  Start-Sleep -Milliseconds 1800
  $m=$null; $sw2=[Diagnostics.Stopwatch]::StartNew(); while($sw2.Elapsed.TotalSeconds -lt 20 -and -not $m){ $m=Get-MainWindow $pidH; if(-not $m){Start-Sleep -Milliseconds 250} }
  $wins=@(Get-WinInfoList $pidH|ForEach-Object{$_.title}); Ev "AFTER windows: $($wins -join ' | ') main=$([bool]$m)"
  Ev "AFTER legacyExists=$([bool](Test-Path -LiteralPath $legacy)) targetExists=$([bool](Test-Path -LiteralPath $target))"
  if(Test-Path -LiteralPath $target){ $t=Get-Content -LiteralPath $target -Raw -Encoding UTF8 | ConvertFrom-Json; Ev "TARGET format=$($t.Format) version=$($t.FormatVersion) gameId=$($t.GameId) targetLang=$($t.TargetLang) segments=$(@($t.Segments).Count)" }
  if($m){ [void](Snap "$Tag-main.png" ([int]$m.rect[0]) ([int]$m.rect[1]) ([int]$m.rect[2]) ([int]$m.rect[3])); Ev "MAIN title='$($m.title)'" }
}catch{ Ev "ERROR $($_.Exception.Message)" } finally {
  # 只清理本脚本启动的确切 PID 树，绝不按进程名清理。
  try{ if($app -and -not $app.HasExited){ & taskkill.exe /PID $app.Id /T /F *> $null } }catch{}
  Start-Sleep -Milliseconds 500
  Ev "cleanup own pid=$pidH alive=$([bool](Get-Process -Id $pidH -ErrorAction SilentlyContinue))"
}
