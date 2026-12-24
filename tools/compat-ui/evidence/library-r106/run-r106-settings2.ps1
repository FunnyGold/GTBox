#requires -Version 5.1
param([string]$World='settings')
$ErrorActionPreference='Stop'
. 'H:\File\DeepSeek\gtbox-audit-20261224\r43-repeat-tests\chona\v2-helpers.ps1'
Add-Type -AssemblyName System.Windows.Forms;Add-Type -AssemblyName System.Drawing
$base='H:\File\DeepSeek\gtbox-audit-20261224\r106-gtbproj-library';$exe=Join-Path $base 'app\GTBox.exe';$root=Join-Path $base ("worlds\$World");$data=Join-Path $root 'data';$homeDir=Join-Path $root 'home';$ev=Join-Path $base "evidence\$World-settings2";if(Test-Path $ev){Remove-Item -LiteralPath $ev -Recurse -Force};[void](New-Item -ItemType Directory -Path $ev -Force)
$script:app=$null
function Ev($m){$l=(Get-Date).ToString('HH:mm:ss.fff')+' '+$m;Add-Content -LiteralPath (Join-Path $ev 'events.log') -Value $l -Encoding UTF8;Write-Host $l}
function Shot($name){try{$b=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds;$bmp=New-Object System.Drawing.Bitmap $b.Width,$b.Height;$g=[System.Drawing.Graphics]::FromImage($bmp);$g.CopyFromScreen($b.Left,$b.Top,0,0,$b.Size);$bmp.Save((Join-Path $ev $name),[System.Drawing.Imaging.ImageFormat]::Png);$g.Dispose();$bmp.Dispose()}catch{}}
function Writes($name,$text){[IO.File]::WriteAllText((Join-Path $ev $name),$text,(New-Object System.Text.UTF8Encoding($false)))}
try{
 $psi=New-Object Diagnostics.ProcessStartInfo;$psi.FileName=$exe;$psi.WorkingDirectory=(Split-Path -Parent $exe);$psi.UseShellExecute=$false;$psi.EnvironmentVariables['GTBOX_DATA_DIR']=$data;$psi.EnvironmentVariables['APPDATA']=(Join-Path $homeDir 'AppData\Roaming');$psi.EnvironmentVariables['LOCALAPPDATA']=(Join-Path $homeDir 'AppData\Local');$psi.EnvironmentVariables['TEMP']=(Join-Path $homeDir 'Temp');$psi.EnvironmentVariables['TMP']=(Join-Path $homeDir 'Temp');$psi.EnvironmentVariables['USERPROFILE']=$homeDir;$psi.EnvironmentVariables['GTBOX_NEW_OVERLAY_SKIP_GUIDE']='1';$psi.EnvironmentVariables['GTBOX_NEWFRONT_PAGE']='4';$psi.EnvironmentVariables['GTBOX_NEWFRONT_SETTINGS_SECTION']='2'
 $script:app=[Diagnostics.Process]::Start($psi);$sw=[Diagnostics.Stopwatch]::StartNew();$main=$null;while($sw.Elapsed.TotalSeconds -lt 25 -and -not $main){$main=Get-MainWindow $script:app.Id;if(-not $main){Start-Sleep -Milliseconds 200}};if(-not $main){throw '未出主窗'};Ev "H PID=$($script:app.Id) hwnd=$($main.hwnd)";Start-Sleep -Milliseconds 5000
 $e0=@(Get-UiaElements ([long]$main.hwndValue));$ge=@($e0|Where-Object{$_.name -eq 'Going Flat' -and $_.width -gt 0 -and -not $_.offscreen}|Select-Object -First 1);if($ge.Count -gt 0){[void][CompatTriage.WinProbe]::ActivateWindow([IntPtr][long]$main.hwndValue);[CompatTriage.WinProbe]::RealClick([int]($ge[0].left+$ge[0].width/2),[int]($ge[0].top+$ge[0].height/2));Ev "clicked Going Flat rect=$($ge[0].left),$($ge[0].top)";Start-Sleep -Milliseconds 1800}
 $rootEl=[System.Windows.Automation.AutomationElement]::FromHandle([IntPtr][long]$main.hwndValue)
 function ByAid([string]$aid){$cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$aid);return $rootEl.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond)}
 function Hint{ $e=ByAid 'StorageLocationHintText'; if($e){return [string]$e.Current.Name}else{return '(no hint)'}}
 function SelName([string]$aid){$e=ByAid $aid;if(-not $e){return '(missing)'};try{$sp=$e.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern);$s=$sp.Current.GetSelection();if($s -and $s.Length -gt 0){return [string]$s[0].Current.Name}}catch{};return '(none)'}
 $h0=Hint;Ev "initial hint=[$h0]";Writes 'hint-initial.txt' $h0;Shot 'settings-initial.png'
 $all=@('StorageCacheModeCombo','StorageTmModeCombo','StorageBackupModeCombo');$rows=New-Object System.Collections.ArrayList;[void]$rows.Add("INITIAL cache=[$(SelName $all[0])] tm=[$(SelName $all[1])] backup=[$(SelName $all[2])] hint=[$h0]")
 foreach($cid in $all){
  $e=ByAid $cid;if(-not $e){[void]$rows.Add("$cid MISSING");continue}
  $ep=$e.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern);$ep.Expand();Start-Sleep -Milliseconds 400
  $items=@();foreach($it in $e.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition)){try{if($it.Current.ControlType.ProgrammaticName -eq 'ControlType.ListItem'){$items+=$it}}catch{}}
  $names=@($items|ForEach-Object{[string]$_.Current.Name});Ev "combo=$cid items=[$($names -join ' / ')]"
  foreach($want in @('appdata','off','game')){
    $target=$null
    foreach($it in $items){$n=[string]$it.Current.Name;$is=($want -eq 'game' -and $n -match '游戏目录') -or ($want -eq 'appdata' -and $n -match '旧|appdata|旧数据') -or ($want -eq 'off' -and $n -match '不写|off');if($is){$target=$it;break}}
    if($target){try{if($ep.Current.ExpandCollapseState -ne 'Expanded'){$ep.Expand();Start-Sleep -Milliseconds 300}}catch{};try{$target.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()}catch{Ev "select err $($_.Exception.Message)"};Start-Sleep -Milliseconds 550}
    try{if($ep.Current.ExpandCollapseState -eq 'Expanded'){$ep.Collapse();Start-Sleep -Milliseconds 200}}catch{}
    $line="combo=$cid want=$want actual=[$(SelName $cid)] cache=[$(SelName $all[0])] tm=[$(SelName $all[1])] backup=[$(SelName $all[2])] hint=[$(Hint)]";[void]$rows.Add($line);Ev $line;Shot ("settings-$cid-$want.png")
  }
 }
 Writes 'settings-modes.txt' ($rows -join "`n");Writes 'settings-after.json' (Get-Content (Join-Path $data 'settings.json') -Raw -Encoding UTF8);$gf=Join-Path $root 'game-root';$fs=@(Get-ChildItem $gf -Force -Recurse -Depth 3 -ErrorAction SilentlyContinue|ForEach-Object{$_.FullName});Writes 'game-root-files-after.txt' ($fs -join "`n");Ev "game-root files after=[$($fs -join ' | ')]"
}catch{Ev "ERROR $($_.Exception.Message)"}finally{try{if($script:app -and -not $script:app.HasExited){Stop-Process -Id $script:app.Id -Force -ErrorAction SilentlyContinue}}catch{};Start-Sleep -Milliseconds 700;Ev ("cleanup GTBoxPids=" + (@(Get-Process -Name GTBox -ErrorAction SilentlyContinue|ForEach-Object{[int]$_.Id}) -join ','))}
