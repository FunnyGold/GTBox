param(
 [string]$HostExe = 'H:\File\DeepSeek\GTBox\tools\compat-embed-host-exit\build-debug\GTBox.exe',
 [string]$SourceData = 'H:\File\DeepSeek\gtbox-audit-20261223\data\utw_kuro-h18745-r38a',
 [string]$Tag = 'r38b'
)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing
$repo='H:\File\DeepSeek\GTBox'
if(-not ('CompatTriage.WinProbe' -as [type])){ Add-Type -Path "$repo\tools\compat-triage\WinProbe.cs" -ReferencedAssemblies @('System.Drawing.dll') }
[void][CompatTriage.WinProbe]::SetProcessDPIAware()
$root='H:\File\DeepSeek\GTBox\tools\compat-embed-host-exit'
$ev=Join-Path $root 'evidence'
$work=Join-Path $root ("work-"+$Tag)
if(Test-Path $work){ Remove-Item -LiteralPath $work -Recurse -Force }
$data=Join-Path $work 'data'; $homeDir=Join-Path $work 'home'
New-Item -ItemType Directory -Force -Path $work,$homeDir,(Join-Path $homeDir 'AppData\Roaming'),(Join-Path $homeDir 'Temp') | Out-Null
Copy-Item -LiteralPath $SourceData -Destination $data -Recurse -Force
$rec=[ordered]@{ tag=$Tag; startedAt=(Get-Date).ToString('o'); hostExe=$HostExe; sourceData=$SourceData; events=@() }
function Get-HostExitLogText([IntPtr]$h){
 try{
  $el=[System.Windows.Automation.AutomationElement]::FromHandle($h)
  $tc=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text)
  $ts=$el.FindAll([System.Windows.Automation.TreeScope]::Descendants,$tc)
  foreach($t in $ts){ try{ $n=$t.Current.Name; if($n -and $n -match '游戏进程已退出'){ return $n } }catch{} }
 }catch{}
 return $null
}
function Note([string]$m){ $script:rec.events += ((Get-Date).ToString('HH:mm:ss.fff') + ' ' + $m); Write-Output ((Get-Date).ToString('HH:mm:ss.fff') + ' ' + $m) }
# wait no GTBox/UTW running
$sw=[Diagnostics.Stopwatch]::StartNew()
while($sw.Elapsed.TotalSeconds -lt 90){ $g=@(Get-Process -Name GTBox -ErrorAction SilentlyContinue | Where-Object {$_.Id -ne $PID}); $u=@(Get-CimInstance Win32_Process | Where-Object {$_.Name -match '^UTW_Gothic'}); if($g.Count -eq 0 -and $u.Count -eq 0){ break }; Start-Sleep -Milliseconds 1200 }
if(@(Get-Process -Name GTBox -ErrorAction SilentlyContinue).Count -gt 0){ throw 'other GTBox active' }
$psi=New-Object Diagnostics.ProcessStartInfo; $psi.FileName=$HostExe; $psi.WorkingDirectory=Split-Path -Parent $HostExe; $psi.UseShellExecute=$false
foreach($k in @('GTBOX_DATA_DIR','APPDATA','LOCALAPPDATA','TEMP','TMP')){ $psi.EnvironmentVariables[$k] = switch($k){ 'GTBOX_DATA_DIR'{$data}; 'APPDATA'{(Join-Path $homeDir 'AppData\Roaming')}; default{(Join-Path $homeDir 'Temp')} } }
$app=[Diagnostics.Process]::Start($psi); $rec.appPid=$app.Id; Note "H Debug started PID=$($app.Id)"
try {
 $main=[IntPtr]::Zero; $swm=[Diagnostics.Stopwatch]::StartNew()
 while($swm.Elapsed.TotalSeconds -lt 25){ $app.Refresh(); if($app.MainWindowHandle -ne [IntPtr]::Zero){ $main=$app.MainWindowHandle; break }; Start-Sleep -Milliseconds 250 }
 if($main -eq [IntPtr]::Zero){ throw 'main window not found' }
 $rec.mainHwnd=[CompatTriage.WinProbe]::Hex($main); Note "main hwnd=$($rec.mainHwnd)"
 Start-Sleep -Milliseconds 1200
 # click inject via UIA text + real click
 $rootEl=[System.Windows.Automation.AutomationElement]::FromHandle($main)
 $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,'注入运行')
 $btn=$rootEl.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond)
 if(-not $btn){ throw '注入运行 button not found' }
 $r=$btn.Current.BoundingRectangle; [void][CompatTriage.WinProbe]::ActivateWindow($main); Start-Sleep -Milliseconds 200; [CompatTriage.WinProbe]::RealClick([int]($r.Left+$r.Width/2),[int]($r.Top+$r.Height/2)); Note "clicked 注入运行 at $([int]($r.Left+$r.Width/2)),$([int]($r.Top+$r.Height/2))"
 $logDir=Join-Path $data 'logs'; $gamePid=0; $gameHwnd=[IntPtr]::Zero; $embedded=$false; $swg=[Diagnostics.Stopwatch]::StartNew()
 while($swg.Elapsed.TotalSeconds -lt 60 -and -not $embedded){
   if($gamePid -eq 0){ $u=@(Get-CimInstance Win32_Process | Where-Object {$_.Name -eq 'UTW_Gothic-Win64-Shipping.exe' -and $_.ExecutablePath -like '*库洛的房间*'}); if($u.Count -gt 0){ $gamePid=[int]$u[0].ProcessId; $rec.gamePid=$gamePid; Note "UTW appeared PID=$gamePid t+$([math]::Round($swg.Elapsed.TotalSeconds,2))s" } }
   if($gamePid -ne 0 -and $gameHwnd -eq [IntPtr]::Zero){ $gp=Get-Process -Id $gamePid -ErrorAction SilentlyContinue; if($gp -and $gp.MainWindowHandle -ne [IntPtr]::Zero){ $gameHwnd=$gp.MainWindowHandle; Note "UTW MainWindowHandle=$([CompatTriage.WinProbe]::Hex($gameHwnd))" } else { $ws=@([CompatTriage.WinProbe]::WindowsOf(@($gamePid)) | Where-Object {$_.visible -and $_.cls -eq 'UnrealWindow'}); if($ws.Count -gt 0){ $gameHwnd=[IntPtr][long]$ws[0].hwndValue; Note "UTW UnrealWindow hwnd=$([CompatTriage.WinProbe]::Hex($gameHwnd))" } } }
   $lf=Get-ChildItem $logDir -Filter 'gtbox-*.log' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
   if($lf -and $gameHwnd -ne [IntPtr]::Zero){ $txt=Get-Content $lf.FullName -Raw -Encoding UTF8; if($txt -match '嵌入宽高比'){ $embedded=$true; break } }
   Start-Sleep -Milliseconds 300
 }
 $rec.gameHwnd=[CompatTriage.WinProbe]::Hex($gameHwnd); $rec.embeddedDetected=$embedded; Note "embeddedDetected=$embedded gameHwnd=$($rec.gameHwnd)"
 if(-not $embedded -or $gameHwnd -eq [IntPtr]::Zero){ throw "embedding not detected (gamePid=$gamePid)" }
 Start-Sleep -Milliseconds 600
 $hostWins=@([CompatTriage.WinProbe]::WindowsOf(@($app.Id)) | Where-Object {$_.visible -and $_.title -like 'GTBox · *'})
 $hostHwnd=if($hostWins.Count -gt 0){ [IntPtr][long]$hostWins[0].hwndValue } else { [IntPtr]::Zero }
 $rec.hostHwnd=[CompatTriage.WinProbe]::Hex($hostHwnd); Note "hostHwnd=$($rec.hostHwnd) title=$($hostWins[0].title)"
 $lf=Get-ChildItem $logDir -Filter 'gtbox-*.log' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
 $beforeLog=if($lf){ @(Get-Content $lf.FullName -Encoding UTF8) } else { @() }
 # send WM_CLOSE to embedded game window itself
 $sent=[CompatTriage.WinProbe]::PostMessage($gameHwnd,0x0010,[IntPtr]::Zero,[IntPtr]::Zero); $rec.sentGameWmClose=$sent; $swc=[Diagnostics.Stopwatch]::StartNew(); Note "sent WM_CLOSE to game hwnd=$($rec.gameHwnd) result=$sent"
 $tGame=-1; $tHost=-1; $tFg=-1; $tLog=-1; $exitLine=''; $samples=@()
 while($swc.Elapsed.TotalSeconds -lt 30){
   $ms=[int]$swc.ElapsedMilliseconds
   if($tLog -lt 0 -and $hostHwnd -ne [IntPtr]::Zero -and [CompatTriage.WinProbe]::IsWindow($hostHwnd)){ $lg=Get-HostExitLogText $hostHwnd; if($lg){ $exitLine=$lg; $tLog=$ms; Note "exit UI log ms=$ms : $lg" } }
   $uNow=@(Get-CimInstance Win32_Process | Where-Object {$_.Name -eq 'UTW_Gothic-Win64-Shipping.exe' -and $_.ParentProcessId -eq $app.Id -or ($gamePid -ne 0 -and $_.ProcessId -eq $gamePid)})
   if($tGame -lt 0 -and $uNow.Count -eq 0){ $tGame=$ms; Note "game gone ms=$ms" }
   $hostAlive=$false; if($hostHwnd -ne [IntPtr]::Zero -and [CompatTriage.WinProbe]::IsWindow($hostHwnd)){ $hostAlive=$true }
   if(-not $hostAlive){ $hw=@([CompatTriage.WinProbe]::WindowsOf(@($app.Id)) | Where-Object {$_.visible -and $_.title -like 'GTBox · *'}); if($hw.Count -gt 0){ $hostAlive=$true } }
   if($tHost -lt 0 -and -not $hostAlive){ $tHost=$ms; Note "host gone ms=$ms" }
   $fg=[CompatTriage.WinProbe]::GetForegroundWindow(); if($tFg -lt 0 -and $fg -eq $main){ $tFg=$ms; Note "main foreground ms=$ms" }
   if($tLog -lt 0 -and $lf){ $now=@(Get-Content $lf.FullName -Encoding UTF8); $new=@($now | Where-Object { $beforeLog -notcontains $_ }); $line=$new | Where-Object {$_ -match '游戏进程已退出（exit='} | Select-Object -Last 1; if($line){ $exitLine=$line; $tLog=$ms; Note "exit log ms=$ms : $line" } }
   if(($samples.Count -eq 0) -or ($ms - $samples[-1].ms -ge 500)){ $samples += [ordered]@{ms=$ms; gamePresent=($uNow.Count -gt 0); hostAlive=$hostAlive; mainFg=($fg -eq $main); fg=[CompatTriage.WinProbe]::Hex($fg)} }
   if($tGame -ge 0 -and $tHost -ge 0 -and $tFg -ge 0 -and $tLog -ge 0){ break }
   Start-Sleep -Milliseconds 100
 }
 $rec.gameGoneMs=$tGame; $rec.hostGoneMs=$tHost; $rec.mainForegroundMs=$tFg; $rec.exitLogMs=$tLog; $rec.exitLogLine=$exitLine; $rec.samples=$samples
 $app.Refresh(); $rec.appAliveAfter=$(-not $app.HasExited); $mw=[CompatTriage.WinProbe]::Info($main,$true); $rec.mainVisibleAfter=$mw.visible; $rec.mainIconicAfter=$mw.iconic
 $rec.utwAfter=@(Get-CimInstance Win32_Process | Where-Object {$_.Name -eq 'UTW_Gothic-Win64-Shipping.exe'} | Select-Object ProcessId,ParentProcessId,ExecutablePath)
 $rec.hostWindowsAfter=@([CompatTriage.WinProbe]::WindowsOf(@($app.Id)) | Where-Object {$_.visible} | Select-Object title,hwndValue)
 $rec.foregroundAfter=[CompatTriage.WinProbe]::Hex([CompatTriage.WinProbe]::GetForegroundWindow()); $rec.mainForegroundAfter=([CompatTriage.WinProbe]::GetForegroundWindow() -eq $main)
 if($lf){ $allLines=@(Get-Content $lf.FullName -Encoding UTF8 | ForEach-Object { [string]$_ }); $rec.autoCloseLogLines=@($allLines | Where-Object { $_ -match '宿主自动关闭：游戏进程已退出（exit=' }); $rec.autoCloseLogCount=@($rec.autoCloseLogLines).Count; Copy-Item $lf.FullName (Join-Path $ev ("$Tag-host.log")) -Force }
 Note "RESULT gameGone=$tGame hostGone=$tHost mainFg=$tFg exitLog=$tLog autoCloseLogCount=$($rec.autoCloseLogCount) mainFgAfter=$($rec.mainForegroundAfter) utwAfter=$($rec.utwAfter.Count) appAlive=$($rec.appAliveAfter)"
} catch { $rec.error="$($_.Exception.Message)"; Note "ERROR $($rec.error)" }
finally {
 try { if($app -and -not $app.HasExited){ Stop-Process -Id $app.Id -Force -ErrorAction SilentlyContinue; Note "cleanup: killed H PID=$($app.Id)" } } catch {}
 try { $left=@(Get-CimInstance Win32_Process | Where-Object {$_.Name -eq 'UTW_Gothic-Win64-Shipping.exe' -and $_.ParentProcessId -eq $app.Id}); foreach($x in $left){ Stop-Process -Id ([int]$x.ProcessId) -Force -ErrorAction SilentlyContinue; Note "cleanup: killed residual UTW PID=$($x.ProcessId)" } } catch {}
}
$rec.finishedAt=(Get-Date).ToString('o'); try { $rec | ConvertTo-Json -Depth 6 | Set-Content (Join-Path $ev "$Tag-selfclose-result.json") -Encoding UTF8 } catch { Write-Output ('json error: ' + $_.Exception.Message) }; try { $rec.events | Set-Content (Join-Path $ev "$Tag-selfclose.log") -Encoding UTF8 } catch { }
