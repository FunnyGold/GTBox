#requires -Version 5.1
param([string]$Tag='baseline',[string]$Exe='H:\Game\Other\GTBox\GTBox.exe')
$ErrorActionPreference='Stop'
. 'H:\File\DeepSeek\gtbox-audit-20261224\r43-repeat-tests\chona\v2-helpers.ps1'
$root='H:\File\DeepSeek\gtbox-audit-20261224\r119-runmode'
$work="$root\work"; $ev="$root\evidence"; $data="$work\data"; $homeDir="$work\home"
$log="$ev\probe-$Tag.txt"
function Ev($m){$l=(Get-Date).ToString('HH:mm:ss.fff')+' '+$m;Add-Content -LiteralPath $log -Value $l -Encoding UTF8;Write-Host $l}
function Names($els){return @($els|Where-Object{$_.name -and -not $_.offscreen}|ForEach-Object{[string]$_.name})}
function RealClickEl($hwnd,$el){[void][CompatTriage.WinProbe]::ActivateWindow([IntPtr][long]$hwnd);Start-Sleep -Milliseconds 180;[CompatTriage.WinProbe]::RealClick([int]($el.left+$el.width/2),[int]($el.top+$el.height/2))}
function Snap([string]$name,[int]$x=0,[int]$y=0,[int]$w=0,[int]$h=0){
  $vs=[System.Windows.Forms.SystemInformation]::VirtualScreen
  if($w -le 0){$x=$vs.Left;$y=$vs.Top;$w=$vs.Width;$h=$vs.Height}
  $full=New-Object System.Drawing.Bitmap($vs.Width,$vs.Height)
  $g=[System.Drawing.Graphics]::FromImage($full); $g.CopyFromScreen($vs.Left,$vs.Top,0,0,$full.Size); $g.Dispose()
  $file=Join-Path $ev $name
  if($w -eq $vs.Width -and $h -eq $vs.Height -and $x -eq $vs.Left -and $y -eq $vs.Top){ $full.Save($file,[System.Drawing.Imaging.ImageFormat]::Png) }
  else { $crop=$full.Clone((New-Object System.Drawing.Rectangle($x,$y,$w,$h)),[System.Drawing.Imaging.PixelFormat]::Format24bppRgb); $crop.Save($file,[System.Drawing.Imaging.ImageFormat]::Png); $crop.Dispose() }
  $full.Dispose(); return $file
}
try{
  $existing=@(Get-Process -Name GTBox -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $Exe })
  if($existing.Count -gt 0 -and $Tag -eq 'baseline'){ throw "已有目标 GTBox 进程：$($existing.Id -join ',')" }
  $hi=Get-Item $Exe; Ev "TAG=$Tag exe=$Exe Product=$($hi.VersionInfo.ProductVersion) File=$($hi.VersionInfo.FileVersion) SHA=$((Get-FileHash $Exe -Algorithm SHA256).Hash)"
  $psi=New-Object Diagnostics.ProcessStartInfo; $psi.FileName=$Exe; $psi.WorkingDirectory=(Split-Path -Parent $Exe); $psi.UseShellExecute=$false
  $psi.EnvironmentVariables.Remove('ELECTRON_RUN_AS_NODE')
  $psi.EnvironmentVariables['GTBOX_DATA_DIR']=$data; $psi.EnvironmentVariables['GTBOX_NEW_OVERLAY_SKIP_GUIDE']='1'
  $psi.EnvironmentVariables['APPDATA']="$homeDir\AppData\Roaming"; $psi.EnvironmentVariables['LOCALAPPDATA']="$homeDir\AppData\Local"; $psi.EnvironmentVariables['TEMP']="$homeDir\Temp"; $psi.EnvironmentVariables['TMP']="$homeDir\Temp"; $psi.EnvironmentVariables['USERPROFILE']=$homeDir
  $app=[Diagnostics.Process]::Start($psi); $pidH=$app.Id
  $sw=[Diagnostics.Stopwatch]::StartNew(); $m=$null
  while($sw.Elapsed.TotalSeconds -lt 30 -and -not $m){ $m=Get-MainWindow $pidH; if(-not $m){Start-Sleep -Milliseconds 200} }
  if(-not $m){throw '未出主窗'}
  Start-Sleep -Milliseconds 2800
  Ev "H PID=$pidH main hwnd=$($m.hwnd) rect=$($m.rect -join ',')"
  $els=@(Get-UiaElements ([long]$m.hwndValue)); Save-Json "$ev\$Tag-uia-main.json" $els
  [IO.File]::WriteAllText("$ev\$Tag-main-names.txt",((Names $els) -join "`n"),(New-Object System.Text.UTF8Encoding($false)))
  [void](Snap "$Tag-main.png")
  $rb=@($els|Where-Object{$_.aid -eq 'RunModeButton' -and $_.width -gt 0}|Select-Object -First 1)
  if($rb.Count -eq 0){throw '未找到 RunModeButton'}
  Ev "RunModeButton UIA: name='$($rb[0].name)' rect=$($rb[0].left),$($rb[0].top),$($rb[0].width)x$($rb[0].height) enabled=$($rb[0].enabled)"
  RealClickEl $m.hwndValue $rb[0]
  $w=$null; $sw2=[Diagnostics.Stopwatch]::StartNew()
  while($sw2.Elapsed.TotalSeconds -lt 8 -and -not $w){ $w=@(Get-WinInfoList $pidH|Where-Object{$_.title -like '*运行*' -and $_.title -notlike 'GTBox*'}|Select-Object -First 1)[0]; if(-not $w){Start-Sleep -Milliseconds 150} }
  if(-not $w){throw 'RunModeDialog 未出现'}
  Start-Sleep -Milliseconds 700
  Ev "DIALOG title='$($w.title)' rect=$($w.rect -join ',') hwnd=$($w.hwnd)"
  $de=@(Get-UiaElements ([long]$w.hwndValue)); Save-Json "$ev\$Tag-uia-dialog.json" $de
  [IO.File]::WriteAllText("$ev\$Tag-dialog-names.txt",((Names $de) -join "`n"),(New-Object System.Text.UTF8Encoding($false)))
  [void](Snap "$Tag-screen.png")
  $wr=$w.rect; [void](Snap "$Tag-dialog.png" ([int]$wr[0]) ([int]$wr[1]) ([int]$wr[2]) ([int]$wr[3]))
  foreach($e in $de){ if($e.width -gt 0 -and $e.height -gt 0 -and -not $e.offscreen -and $e.name){ Ev ("UIA {0} aid={1} name='{2}' rect={3},{4},{5}x{6} enabled={7} offscreen={8}" -f $e.type,$e.aid,($e.name -replace "`r?`n",' / '),$e.left,$e.top,$e.width,$e.height,$e.enabled,$e.offscreen) } }
  $c=@($de|Where-Object{$_.aid -eq 'RunModeCancelButton'}|Select-Object -First 1)
  if($c.Count -gt 0){ RealClickEl $w.hwndValue $c[0]; Start-Sleep -Milliseconds 500; Ev 'cancel clicked' }
  $remaining=@(Get-WinInfoList $pidH|ForEach-Object{$_.title}); Ev "windows after cancel: $($remaining -join ' | ')"
}catch{ Ev "ERROR $($_.Exception.Message)" } finally {
  # 只清理本次脚本启动的确切 PID 树；绝不按进程名清理（其他代理/用户可能正在使用 H 或游戏）。
  try{ if($app -and -not $app.HasExited){ & taskkill.exe /PID $app.Id /T /F *> $null } }catch{}
  Start-Sleep -Milliseconds 500
  Ev "cleanup own pid=$($app.Id) alive=$([bool](Get-Process -Id $app.Id -ErrorAction SilentlyContinue))"
}
