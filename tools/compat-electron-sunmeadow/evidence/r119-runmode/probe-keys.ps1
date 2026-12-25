#requires -Version 5.1
$ErrorActionPreference='Stop'
. 'H:\File\DeepSeek\gtbox-audit-20261224\r43-repeat-tests\chona\v2-helpers.ps1'
$root='H:\File\DeepSeek\gtbox-audit-20261224\r119-runmode'; $work="$root\work"; $ev="$root\evidence"; $exe="$root\build-debug\GTBox.exe"
Add-Type -AssemblyName System.Windows.Forms
function Ev($m){$l=(Get-Date).ToString('HH:mm:ss.fff')+' '+$m;Add-Content -LiteralPath "$ev\probe-keys.txt" -Value $l -Encoding UTF8;Write-Host $l}
function Snap([string]$name,[int]$x,[int]$y,[int]$w,[int]$h){
  $full=New-Object System.Drawing.Bitmap($w,$h); $g=[System.Drawing.Graphics]::FromImage($full); $g.CopyFromScreen($x,$y,0,0,$full.Size); $g.Dispose(); $full.Save((Join-Path $ev $name),[System.Drawing.Imaging.ImageFormat]::Png); $full.Dispose()
}
function ReadState([long]$hwnd){
  $rootEl=[System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$hwnd)
  $out=[ordered]@{}
  foreach($aid in @('RunModeEmbedButton','RunModeLaunchAttachButton','RunModeLaunchOnlyButton','RunModeAttachExistingButton','RunModeCancelButton','RunModeConfirmButton')){
    $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$aid)
    $e=$rootEl.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond)
    if($e -eq $null){ continue }
    $sel=$null
    try { $sel=$e.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected } catch {}
    if($sel -eq $null){ try { $sel=[string]$e.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState } catch {} }
    $out[$aid]=[ordered]@{ selected=$sel; focus=[bool]$e.Current.HasKeyboardFocus; enabled=[bool]$e.Current.IsEnabled; name=[string]$e.Current.Name }
  }
  $fe=[System.Windows.Automation.AutomationElement]::FocusedElement
  $out['_focused']=[ordered]@{aid=[string]$fe.Current.AutomationId; name=[string]$fe.Current.Name; type=[string]$fe.Current.ControlType.ProgrammaticName}
  return $out
}
function RealKey([string]$keys){ [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr][long]$w.hwndValue); Start-Sleep -Milliseconds 220; [System.Windows.Forms.SendKeys]::SendWait($keys); Start-Sleep -Milliseconds 450 }
$app=$null
try{
  $psi=New-Object Diagnostics.ProcessStartInfo; $psi.FileName=$exe; $psi.WorkingDirectory=(Split-Path -Parent $exe); $psi.UseShellExecute=$false
  $homeDir="$work\home"; $psi.EnvironmentVariables['GTBOX_DATA_DIR']="$work\data"; $psi.EnvironmentVariables['GTBOX_NEW_OVERLAY_SKIP_GUIDE']='1'; $psi.EnvironmentVariables['APPDATA']="$homeDir\AppData\Roaming"; $psi.EnvironmentVariables['LOCALAPPDATA']="$homeDir\AppData\Local"; $psi.EnvironmentVariables['TEMP']="$homeDir\Temp"; $psi.EnvironmentVariables['TMP']="$homeDir\Temp"; $psi.EnvironmentVariables['USERPROFILE']=$homeDir
  $app=[Diagnostics.Process]::Start($psi); $pidH=$app.Id; Ev "own pid=$pidH exe=$exe"
  $m=$null; $sw=[Diagnostics.Stopwatch]::StartNew(); while($sw.Elapsed.TotalSeconds -lt 30 -and -not $m){ $m=Get-MainWindow $pidH; if(-not $m){Start-Sleep -Milliseconds 200} }; if(-not $m){throw '未出主窗'}; Start-Sleep -Milliseconds 1800
  $els=@(Get-UiaElements ([long]$m.hwndValue)); $rb=@($els|Where-Object{$_.aid -eq 'RunModeButton' -and $_.width -gt 0}|Select-Object -First 1); if($rb.Count -eq 0){throw '未找到RunModeButton'}
  [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr][long]$m.hwndValue); Start-Sleep -Milliseconds 180; [void][CompatTriage.WinProbe]::RealClick([int]($rb[0].left+$rb[0].width/2),[int]($rb[0].top+$rb[0].height/2))
  $w=$null; $sw2=[Diagnostics.Stopwatch]::StartNew(); while($sw2.Elapsed.TotalSeconds -lt 8 -and -not $w){ $w=@(Get-WinInfoList $pidH|Where-Object{$_.title -like '运行*' -and $_.title -notlike 'GTBox*'}|Select-Object -First 1)[0]; if(-not $w){Start-Sleep -Milliseconds 150} }; if(-not $w){throw '运行弹窗未出现'}; Start-Sleep -Milliseconds 600
  $wr=$w.rect; $rx=[int]$wr[0]; $ry=[int]$wr[1]; $rw=[int]$wr[2]; $rh=[int]$wr[3]
  Ev "dialog title='$($w.title)' rect=$rx,$ry,$rw,$rh"
  $s0=ReadState ([long]$w.hwndValue); $s0 | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$ev\keys-01-default.json" -Encoding UTF8; Snap 'keys-01-default.png' $rx $ry $rw $rh
  Ev "default selected: $((($s0.Keys | Where-Object {$_ -notlike '_*' -and $s0[$_].selected -eq $true}) -join ',')) focused=$($s0['_focused'].aid)"
  # Hover on third radio (LaunchOnly) via real cursor position; no click.
  $hoverX=900; $hoverY=([int]$ry+595-175+20); [void][CompatTriage.WinProbe]::SetCursorPos($hoverX,$hoverY); Start-Sleep -Milliseconds 550; Snap 'keys-02-hover-third.png' $rx $ry $rw $rh; Ev "hover cursor at $hoverX,$hoverY"
  [void][CompatTriage.WinProbe]::SetCursorPos(($rx+$rw-24),($ry+12)); Start-Sleep -Milliseconds 350
  RealKey '{DOWN}'; $s1=ReadState ([long]$w.hwndValue); $s1 | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$ev\keys-03-after-down.json" -Encoding UTF8; Snap 'keys-03-after-down.png' $rx $ry $rw $rh
  Ev "after DOWN selected=$((($s1.Keys | Where-Object {$_ -notlike '_*' -and $s1[$_].selected -eq $true}) -join ',')) focused=$($s1['_focused'].aid)"
  RealKey ' '; $s1b=ReadState ([long]$w.hwndValue); $s1b | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$ev\keys-03b-after-space.json" -Encoding UTF8; Snap 'keys-03b-after-space.png' $rx $ry $rw $rh
  Ev "after SPACE selected=$((($s1b.Keys | Where-Object {$_ -notlike '_*' -and $s1b[$_].selected -eq $true}) -join ',')) focused=$($s1b['_focused'].aid)"
  RealKey '{UP}'; $s2=ReadState ([long]$w.hwndValue); $s2 | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$ev\keys-04-after-up.json" -Encoding UTF8; Snap 'keys-04-after-up.png' $rx $ry $rw $rh
  Ev "after UP selected=$((($s2.Keys | Where-Object {$_ -notlike '_*' -and $s2[$_].selected -eq $true}) -join ',')) focused=$($s2['_focused'].aid)"
  RealKey '{TAB}'; $s3=ReadState ([long]$w.hwndValue); $s3 | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$ev\keys-05-after-tab.json" -Encoding UTF8; Snap 'keys-05-after-tab.png' $rx $ry $rw $rh
  Ev "after TAB focused=$($s3['_focused'].aid) name=$($s3['_focused'].name)"
  RealKey '{ESC}'; Start-Sleep -Milliseconds 550
  $remaining=@(Get-WinInfoList $pidH|ForEach-Object{$_.title}); Ev "after ESC windows: $($remaining -join ' | ')"
}catch{ Ev "ERROR $($_.Exception.Message)" } finally {
  try{ if($app -and -not $app.HasExited){ & taskkill.exe /PID $app.Id /T /F *> $null } }catch{}
  Start-Sleep -Milliseconds 500
  Ev "cleanup own pid=$pidH alive=$([bool](Get-Process -Id $pidH -ErrorAction SilentlyContinue))"
}
