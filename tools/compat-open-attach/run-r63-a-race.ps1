#requires -Version 5.1
param(
 [string]$OutRoot='H:\File\DeepSeek\gtbox-audit-20261224\r58-electron-attach-race',
 [string]$HostExe='H:\Game\Other\GTBox\GTBox.exe',
 [int]$Port=9555
)
$ErrorActionPreference='Stop'
. 'H:\File\DeepSeek\gtbox-audit-20261224\r43-repeat-tests\chona\v2-helpers.ps1'
$evDir=Join-Path $OutRoot 'evidence\Sunmeadow-r63-A-Race'
$work=Join-Path $OutRoot 'work\Sunmeadow-r63-A-Race'
$dataDir=Join-Path $work 'data'; $homeDir=Join-Path $work 'home'; $ud1=Join-Path $work 'userdata-ported'
if(Test-Path $work){ Remove-Item -LiteralPath $work -Recurse -Force }
if(Test-Path $evDir){ Remove-Item -LiteralPath $evDir -Recurse -Force }
foreach($d in @($dataDir,(Join-Path $dataDir 'backups'),(Join-Path $dataDir 'covers'),(Join-Path $dataDir 'games'),(Join-Path $dataDir 'logs'),(Join-Path $dataDir 'projects'),(Join-Path $dataDir 'save-backups'),(Join-Path $dataDir 'save-edits'),(Join-Path $dataDir 'tmp'),(Join-Path $homeDir 'AppData\Roaming'),(Join-Path $homeDir 'AppData\Local'),(Join-Path $homeDir 'Temp'),$ud1,$evDir)){ [void](New-Item -ItemType Directory -Force -Path $d) }
$cfg=@{ procName='Sunmeadow Ranch'; exe='E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64\Sunmeadow Ranch.exe'; gameRoot='E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64'; title='Sunmeadow Ranch' }
$gameId='b07ed42e5377222ebb25b98a418a035c'
$notes=New-Object System.Collections.ArrayList; $checks=New-Object System.Collections.ArrayList
function AddEvt([string]$m){ $line=(Get-Date).ToString('HH:mm:ss.fff')+' '+$m; [void]$notes.Add($line); Write-Host $line }
function AddCheck([string]$id,[bool]$ok,[string]$detail){ [void]$checks.Add("$id=$ok :: $detail") }
function WriteSmall([string]$name,[string]$text){ [IO.File]::WriteAllText((Join-Path $evDir $name),$text,(New-Object System.Text.UTF8Encoding($false))) }
function Get-OurList($c){ $list=@(); foreach($p in @(Get-Process -Name $c.procName -ErrorAction SilentlyContinue)){ try{ if($p.Path -and ([IO.Path]::GetFullPath($p.Path)).StartsWith($c.gameRoot.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){ $list+=$p } }catch{} }; return $list }
function Wait-TopWindow([int]$PidValue,[int]$Sec=45){ $sw=[Diagnostics.Stopwatch]::StartNew(); while($sw.Elapsed.TotalSeconds -lt $Sec){ $ws=@([CompatAspect.WinAspect]::AllOfPid($PidValue) | Where-Object { $_.visible -and $_.topLevel -and $_.rect[2] -gt 150 -and $_.rect[3] -gt 100 } | Sort-Object @{Expression={$_.rect[2]*$_.rect[3]};Descending=$true}); if($ws.Count -gt 0){ return $ws[0] }; Start-Sleep -Milliseconds 180 }; return $null }
function Find-Dialog([int]$PidValue,[int]$MainHwnd,[double]$Sec=6){ $sw=[Diagnostics.Stopwatch]::StartNew(); while($sw.Elapsed.TotalSeconds -lt $Sec){ $ws=Get-WinInfoList $PidValue; $d=@($ws | Where-Object { [long]$_.hwndValue -ne $MainHwnd -and $_.title -ne 'GTBox 覆盖层' -and $_.title -ne 'GTBox — 游戏翻译工作台' -and $_.title -notlike 'GTBox · *' } | Select-Object -First 1); if($d.Count -gt 0){ return $d[0] }; Start-Sleep -Milliseconds 150 }; return $null }
function NamesFromEls($els){ return @($els | Where-Object { $_.name -and -not $_.offscreen } | ForEach-Object { [string]$_.name }) }
function Click-OverlayPattern([int]$AppPid,[string]$Pattern){ $ov=Get-OverlayWindow $AppPid; if(-not $ov){ return $false }; $ee=@(Get-UiaElements ([long]$ov.hwndValue)); $hit=@($ee | Where-Object { $_.name -and -not $_.offscreen -and ([string]$_.name) -match $Pattern } | Select-Object -First 1); if($hit.Count -eq 0){ return $false }; try{[void][CompatTriage.WinProbe]::ActivateWindow([IntPtr][long]$ov.hwndValue); Start-Sleep -Milliseconds 150}catch{}; [CompatTriage.WinProbe]::RealClick([int]($hit[0].left+$hit[0].width/2),[int]($hit[0].top+$hit[0].height/2)); return $true }

# isolated settings/library/seed
$settings=[ordered]@{ Version=1; SourceLang='ja'; TargetLang='zh-CN'; ProviderId='echo'; Concurrency=1; BatchOverride=1; TimeoutSeconds=10; AutoCoverOnLaunch=$false; AutoBackupBeforePatch=$false; UpdateAutoCheck=$false; UpdateFeedUrl=''; SettingsSchema=1; EmbedLaunchMode='follow'; EmbedAutoRelayout=$true; EmbedFixDpiScaling=$true; EmbedHideSystemCursor=$true; HostOverlayGuideNeverShow=$true; HostOverlayAutoFade=$false }
[IO.File]::WriteAllText((Join-Path $dataDir 'settings.json'),($settings|ConvertTo-Json -Depth 5),(New-Object System.Text.UTF8Encoding($false)))
[IO.File]::WriteAllText((Join-Path $dataDir 'glossary.json'),'[]',(New-Object System.Text.UTF8Encoding($false))); [IO.File]::WriteAllText((Join-Path $dataDir 'tags.json'),'[]',(New-Object System.Text.UTF8Encoding($false)))
$entry=[ordered]@{ Id=$gameId; ExePath=$cfg.exe; RootDir=$cfg.gameRoot; EngineId='electron'; EngineName='Electron'; Title=$cfg.title; TitleTranslated=''; CoverPath=''; AddedAt=1797800000000; LastLaunchAt=0; Notes='compat R58 electron race'; Favorite=$false; Hidden=$false; RunInJapanese=$false; TagIds=@() }
[IO.File]::WriteAllText((Join-Path $dataDir 'library.json'),(ConvertTo-Json -InputObject @($entry) -Depth 8),(New-Object System.Text.UTF8Encoding($false)))
$seedSrc='H:\File\DeepSeek\GTBox\tools\compat-electron-sunmeadow\seed-title-translations.project.json'; $seedDst=Join-Path $dataDir ("projects\$gameId.project.json"); Copy-Item -LiteralPath $seedSrc -Destination $seedDst -Force
$app=$null; $root1=0; $w1=$null; $dlg=$null; $ovFirstMs=-1; $electronExitMs=-1; $confirmClickMs=-1
AddEvt 'seed copied 3.47MB'
$startedAt=(Get-Date).ToString('o'); $pv=(Get-Item $HostExe).VersionInfo.ProductVersion; $sha=(Get-FileHash $HostExe -Algorithm SHA256).Hash
AddEvt "R63-A race start H=$pv SHA=$sha out=$OutRoot port=$Port seed=$(Test-Path $seedDst) size=$((Get-Item $seedDst).Length)"
try{
 $busy=@(Get-CimInstance Win32_Process | Where-Object {$_.Name -match '^(GTBox|Game|UTW_Gothic-Win64-Shipping|Sunmeadow Ranch)\.exe$'}); if($busy.Count -gt 0){ throw ('已有进程拒绝并发：'+(($busy|ForEach-Object{$_.Name+'#'+$_.ProcessId}) -join ',')) }
 # start H isolated
 $psiH=New-Object Diagnostics.ProcessStartInfo; $psiH.FileName=$HostExe; $psiH.WorkingDirectory=Split-Path -Parent $HostExe; $psiH.UseShellExecute=$false
 $psiH.EnvironmentVariables['GTBOX_DATA_DIR']=$dataDir; $psiH.EnvironmentVariables['GTBOX_NEW_OVERLAY_SKIP_GUIDE']='1'; $psiH.EnvironmentVariables['APPDATA']=(Join-Path $homeDir 'AppData\Roaming'); $psiH.EnvironmentVariables['LOCALAPPDATA']=(Join-Path $homeDir 'AppData\Local'); $psiH.EnvironmentVariables['TEMP']=(Join-Path $homeDir 'Temp'); $psiH.EnvironmentVariables['TMP']=(Join-Path $homeDir 'Temp'); $psiH.EnvironmentVariables['USERPROFILE']=$homeDir; $psiH.EnvironmentVariables.Remove('ELECTRON_RUN_AS_NODE')
 $app=[Diagnostics.Process]::Start($psiH); $appPid=$app.Id
 $main=$null; $swm=[Diagnostics.Stopwatch]::StartNew(); while($swm.Elapsed.TotalSeconds -lt 30 -and -not $main){ $main=Get-MainWindow $appPid; if(-not $main){ Start-Sleep -Milliseconds 200 } }; if(-not $main){ throw '未等来H主窗' }; Start-Sleep -Milliseconds 1300; AddEvt "H PID=$appPid main=$($main.hwnd) title=$($main.title)"
 # start own Electron with port9555 + audit userdata
 $psiG=New-Object Diagnostics.ProcessStartInfo; $psiG.FileName=$cfg.exe; $psiG.WorkingDirectory=$cfg.gameRoot; $psiG.UseShellExecute=$false; $psiG.Arguments="--remote-debugging-port=$Port --user-data-dir=`"$ud1`""; $psiG.EnvironmentVariables.Remove('ELECTRON_RUN_AS_NODE')
 $g1=[Diagnostics.Process]::Start($psiG); $root1=$g1.Id; AddEvt "start own Electron(ported) rootPID=$root1 args='$($psiG.Arguments)'"
 $w1=Wait-TopWindow $root1 50; if(-not $w1){ throw '自有Electron未出现主窗口' }; Start-Sleep -Milliseconds 1300; $pidsBefore=@(Get-OurList $cfg | ForEach-Object {[int]$_.Id} | Sort-Object); AddEvt "Electron window hwnd=$($w1.hwnd) title='$($w1.title)' rect=$($w1.rect -join ',') pids=[$($pidsBefore -join ',')]"
 # click attach -> confirm dialog; DO NOT click OK yet
 $clicked=Invoke-UiaButton ([long]$main.hwndValue) '附加运行…' 8; if(-not $clicked){ $clicked=Invoke-UiaButton ([long]$main.hwndValue) '附加运行' 3 }; AddEvt "clicked AttachButton=$clicked"
 if(-not $clicked){ throw '未点中附加运行按钮' }
 $dlg=Find-Dialog $appPid ([long]$main.hwndValue) 9; if(-not $dlg){ throw '确认框未出现' }; $de=@(Get-UiaElements ([long]$dlg.hwndValue)); $ct=(NamesFromEls $de) -join "`n"; WriteSmall 'confirm.txt' $ct; $isConfirm=($ct -match '继续附加') -and ($ct -match "PID $root1") -and ($ct -match "端口 $Port"); AddEvt "confirm dialog cls=$($dlg.cls) title=$($dlg.title) isConfirm=$isConfirm hasPID=$($ct -match "PID $root1") hasPort=$($ct -match "端口 $Port") page=$($ct -match 'app://')"
 AddCheck 'confirm-lists-own-pid-port-page-before-target-exit' ($isConfirm -and ($ct -match 'app://')) "dialog=$($dlg.title) PID=$root1 port=$Port confirmText=$($ct.Substring(0,[Math]::Min(360,$ct.Length)))"
 # external WM_CLOSE only to own Electron main window while confirm is open
 $wm=[CompatTriage.WinProbe]::PostMessage([IntPtr][long]$w1.hwndValue,0x0010,[IntPtr]::Zero,[IntPtr]::Zero); $tw=[Diagnostics.Stopwatch]::StartNew(); while($tw.Elapsed.TotalSeconds -lt 20 -and @(Get-OurList $cfg).Count -gt 0){ Start-Sleep -Milliseconds 100 }; $electronExitMs=[int]$tw.ElapsedMilliseconds; Start-Sleep -Milliseconds 700; $gpAfterKill=@(Get-OurList $cfg); AddEvt "external PostMessage WM_CLOSE to own Electron hwnd=$($w1.hwnd) posted=$wm -> electronGoneMs=$electronExitMs remaining=[$(@($gpAfterKill|ForEach-Object{[int]$_.Id}) -join ',')]"
 AddCheck 'external-WM-CLOSE-own-electron-tree-all-exited-before-confirm' ($wm -and $gpAfterKill.Count -eq 0) "posted=$wm electronGoneMs=$electronExitMs remaining=[$(@($gpAfterKill|ForEach-Object{[int]$_.Id}) -join ',')]"
 # NOW click confirm OK (target PID/port already gone)
 $tclick=[Diagnostics.Stopwatch]::StartNew(); $ok=Invoke-UiaButton ([long]$dlg.hwndValue) '确定' 5; $confirmClickMs=[int]$tclick.ElapsedMilliseconds; AddEvt "clicked confirm 确定=$ok after target exited (clickMs=$confirmClickMs)"
 AddCheck 'confirm-ok-clicked-after-target-exited' $ok "ok=$ok clickMs=$confirmClickMs"
 # observe H/overlay/dialogs/new processes up to 16s
 $tobs=[Diagnostics.Stopwatch]::StartNew(); $eventsObs=New-Object System.Collections.ArrayList; $ovEverSeen=$false; $ovBack=$false; $ovNamesFirst=$null; $ovNamesLater=$null; $hAliveObs=$true; $hRespObs=$true; $mainVisObs=$true; $newPidsObs=@(); $otherDialogsObs=@(); $firstNamesMs=-1; $overlayGoneAtMs=-1
 while($tobs.Elapsed.TotalSeconds -lt 16){
  $ms=[int]$tobs.ElapsedMilliseconds; $hp=Get-Process -Id $appPid -ErrorAction SilentlyContinue; $alive=($null -ne $hp); if(-not $alive){$hAliveObs=$false; [void]$eventsObs.Add("${ms}ms H_PROCESS_GONE"); break}; if(-not $hp.Responding){$hRespObs=$false; [void]$eventsObs.Add("${ms}ms H_NOT_RESPONDING")}
  $mv=@(Get-WinInfoList $appPid | Where-Object { $_.title -eq 'GTBox — 游戏翻译工作台' -and $_.visible }); if($mv.Count -eq 0){$mainVisObs=$false}
  $newp=@(Get-OurList $cfg | ForEach-Object {[int]$_.Id}); if($newp.Count -gt 0){ $newPidsObs=@($newp) }
  $ovNow=Get-OverlayWindow $appPid
  if($ovNow -and -not $ovEverSeen){ $ovEverSeen=$true; $ovFirstMs=$ms; [void]$eventsObs.Add("${ms}ms overlay_first rect=$($ovNow.rect -join ',')"); try{ if($ovNow.rect[2] -le 150){ [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr][long]$ovNow.hwndValue); Start-Sleep -Milliseconds 150; [CompatTriage.WinProbe]::RealClick([int]($ovNow.rect[0]+$ovNow.rect[2]/2),[int]($ovNow.rect[1]+$ovNow.rect[3]/2)); [void]$eventsObs.Add("${ms}ms clicked compact overlay to expand"); Start-Sleep -Milliseconds 450; $ovNow=Get-OverlayWindow $appPid } }catch{} }
  if($ovNow){
   $ee=@(Get-UiaElements ([long]$ovNow.hwndValue)); $nn=NamesFromEls $ee; if($firstNamesMs -lt 0){ $firstNamesMs=$ms; $ovNamesFirst=$nn; [void]$eventsObs.Add("${ms}ms overlay_names_count=$($nn.Count) names=[$($nn -join ' | ')]") } else { $ovNamesLater=$nn }
  } elseif($ovEverSeen -and $overlayGoneAtMs -lt 0){ $overlayGoneAtMs=$ms; [void]$eventsObs.Add("${ms}ms overlay_gone") }
  if(-not $ovNow -and $ovEverSeen -and $overlayGoneAtMs -eq $ms){ break }
  $dialogs=@(Get-WinInfoList $appPid | Where-Object { $_.title -ne 'GTBox — 游戏翻译工作台' -and $_.title -ne 'GTBox 覆盖层' -and $_.title -notlike 'GTBox · *' -and [long]$_.hwndValue -ne [long]$main.hwndValue }); if($dialogs.Count -gt 0){ if($otherDialogsObs.Count -eq 0){ [void]$eventsObs.Add("${ms}ms other_window title=$($dialogs[0].title) cls=$($dialogs[0].cls)") }; $otherDialogsObs=@($dialogs | ForEach-Object { $_.title }) }
  Start-Sleep -Milliseconds 100
 }
 $obsTotal=[int]$tobs.ElapsedMilliseconds; AddEvt "after confirm observation totalMs=$obsTotal overlayEver=$ovEverSeen overlayFirstMs=$ovFirstMs overlayGoneAtMs=$overlayGoneAtMs firstNamesMs=$firstNamesMs hAlive=$hAliveObs hResponding=$hRespObs mainVisible=$mainVisObs newElectronPids=[$($newPidsObs -join ',')] otherDialogs=[$($otherDialogsObs -join ',')]"
 WriteSmall 'overlay-observation.txt' ((@($eventsObs) -join "`n")+"`n")
 if($ovNamesFirst){ WriteSmall 'overlay-first-names.txt' ((@($ovNamesFirst) -join "`n")+"`n") }; if($ovNamesLater){ WriteSmall 'overlay-later-names.txt' ((@($ovNamesLater) -join "`n")+"`n") }
 $finalObsNames=@(); $ovNow=Get-OverlayWindow $appPid; if($ovNow){ $finalObsNames=NamesFromEls @(Get-UiaElements ([long]$ovNow.hwndValue)) }
 $allOvNames=@(); if($ovNamesFirst){$allOvNames+=$ovNamesFirst}; if($ovNamesLater){$allOvNames+=$ovNamesLater}; $allOvNames+=$finalObsNames
 $hasFailureText=(($allOvNames -join ' ') -match '附加失败|失败|进程不存在|已退出|未找到|无法连接|连接失败|已结束|未带|不存在')
 AddCheck 'race-confirm-after-exit-no-new-electron-no-kill' ($ok -and $newPidsObs.Count -eq 0 -and @(Get-OurList $cfg).Count -eq 0) "confirmOk=$ok newElectronPids=[$($newPidsObs -join ',')] currentOwnElectron=[$(@(Get-OurList $cfg|ForEach-Object{[int]$_.Id}) -join ',')] originalExitedBeforeConfirm=$($gpAfterKill.Count -eq 0)"
 AddCheck 'race-H-alive-responding-main-visible-not-hung' ($hAliveObs -and $hRespObs -and $mainVisObs -and (-not $app.HasExited)) "obsMs=$obsTotal hAlive=$hAliveObs hResponding=$hRespObs mainVisible=$mainVisObs appExited=$($app.HasExited)"
 AddEvt "overlayFailureTextSeen=$hasFailureText overlayEver=$ovEverSeen overlayStillVisible=$($null -ne $ovNow) overlayGoneAtMs=$overlayGoneAtMs firstNames=[$((@($ovNamesFirst) | Select-Object -First 30) -join ' | ')]"
 # if overlay is visible, inspect log tab and attempt real close via 关闭工具栏 or close X
 $closedByUs=$false; $closeConfirmText=''; $closeGoneMs=-1; $logTabRead=$false; $logNames=@()
 if($ovNow){
  $ovEls=@(Get-UiaElements ([long]$ovNow.hwndValue)); $namesNow=NamesFromEls $ovEls; WriteSmall 'overlay-failure-names.txt' ((@($namesNow) -join "`n")+"`n")
  # try 日志 tab
  $lt=Click-OverlayPattern $appPid '^日志$'; if($lt){ Start-Sleep -Milliseconds 600; $ovL=Get-OverlayWindow $appPid; if($ovL){ $logNames=NamesFromEls @(Get-UiaElements ([long]$ovL.hwndValue)); WriteSmall 'overlay-log-tab.txt' ((@($logNames) -join "`n")+"`n"); $logTabRead=$true; [void](Click-OverlayPattern $appPid '^运行$'); Start-Sleep -Milliseconds 450 } }
  # try real close via 关闭工具栏 first, then 关闭× variants
  $closeClicked=$false; foreach($pat in @('^关闭工具栏$','^关闭 ×$','^×$','^关闭$')){ if(Click-OverlayPattern $appPid $pat){ $closeClicked=$true; AddEvt "clicked overlay close pattern=$pat"; break } }
  $closedByUs=$closeClicked
  if($closeClicked){
   $swc=[Diagnostics.Stopwatch]::StartNew(); $cdlg=$null; while($swc.Elapsed.TotalSeconds -lt 4){ $ws=Get-WinInfoList $appPid; $cdlg=@($ws | Where-Object { ($_.cls -eq '#32770' -or $_.title -eq 'GTBox') -and [long]$_.hwndValue -ne [long]$main.hwndValue -and $_.title -ne 'GTBox — 游戏翻译工作台' -and $_.title -notlike 'GTBox · *' } | Select-Object -First 1); if($cdlg){ break }; Start-Sleep -Milliseconds 120 }
   if($cdlg){ $ce=@(Get-UiaElements ([long]$cdlg.hwndValue)); $closeConfirmText=(NamesFromEls $ce) -join ' || '; WriteSmall 'overlay-close-confirm.txt' $closeConfirmText; $ack=$false; if(Invoke-UiaButton ([long]$cdlg.hwndValue) '是(Y)' 2){$ack=$true}elseif(Invoke-UiaButton ([long]$cdlg.hwndValue) '是' 1){$ack=$true}elseif(Invoke-UiaButton ([long]$cdlg.hwndValue) '确定' 2){$ack=$true}; AddEvt "overlay close confirm cls=$($cdlg.cls) buttonsAck=$ack text=[$($closeConfirmText.Substring(0,[Math]::Min(280,$closeConfirmText.Length)))]" }
   $swg=[Diagnostics.Stopwatch]::StartNew(); while($swg.Elapsed.TotalSeconds -lt 8 -and (Get-OverlayWindow $appPid)){ Start-Sleep -Milliseconds 100 }; $closeGoneMs=[int]$swg.ElapsedMilliseconds; AddEvt "overlay close result gone=$((Get-OverlayWindow $appPid) -eq $null) afterMs=$closeGoneMs"
  }
 }
 $ovAfter=Get-OverlayWindow $appPid; $hpEnd=Get-Process -Id $appPid -ErrorAction SilentlyContinue; $mvEnd=@(Get-WinInfoList $appPid | Where-Object { $_.title -eq 'GTBox — 游戏翻译工作台' -and $_.visible }); $fgEnd=[R41Native]::GetForegroundWindow()
 AddEvt "final after race: overlayVisible=$($null -ne $ovAfter) closedByUs=$closedByUs closeGoneMs=$closeGoneMs HAlive=$($null -ne $hpEnd) HResponding=$(if($hpEnd){$hpEnd.Responding}else{$false}) mainVisible=$($mvEnd.Count -gt 0) mainForeground=$($fgEnd.ToInt64() -eq [long]$main.hwndValue) logTabRead=$logTabRead ownElectronResidual=[$(@(Get-OurList $cfg|ForEach-Object{[int]$_.Id}) -join ',')]"
 $overlayOkay=$false
 if($ovEverSeen -and -not $ovAfter){
  if($overlayGoneAtMs -ge 0 -or ($closedByUs -and $closeGoneMs -ge 0)){ $overlayOkay=$true }
 }
 $clearFailure=$hasFailureText -or ($logNames -join ' ' -match '附加失败|进程不存在|已退出|无法连接|连接失败|未找到')
 $checks.Add("race-overlay-auto-gone-or-clear-failure-and-really-closable=$overlayOkay :: overlayEver=$ovEverSeen overlayFirstMs=$ovFirstMs overlayGoneAtMs=$overlayGoneAtMs stillVisible=$($null -ne $ovAfter) closedByUs=$closedByUs closeGoneMs=$closeGoneMs clearFailureText=$clearFailure logTabRead=$logTabRead overlayNamesFirst=[$((@($ovNamesFirst) | Select-Object -First 24) -join ' | ')] overlayNamesFinal=[$((@($finalObsNames) | Select-Object -First 20) -join ' | ')] logNames=[$((@($logNames) | Select-Object -First 12) -join ' | ')]") | Out-Null
 $checks.Add("race-H-alive-main-visible-after-overlay-close-or-failure=$($null -ne $hpEnd -and $hpEnd.Responding -and $mvEnd.Count -gt 0) :: HAlive=$($null -ne $hpEnd) responding=$(if($hpEnd){$hpEnd.Responding}else{$false}) mainVisible=$($mvEnd.Count -gt 0)") | Out-Null
 # save host logs small tail
 $lf=Get-ChildItem (Join-Path $dataDir 'logs') -Filter 'gtbox-*.log' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1; if($lf){ $ll=@(Get-Content $lf.FullName -Encoding UTF8 | ForEach-Object {[string]$_}); WriteSmall 'hostlog.txt' ((@($ll | Select-Object -Last 60)) -join "`n")+"`n"; AddEvt "hostlog bytes=$($lf.Length) lines=$($ll.Count)" }
} catch { AddEvt "ERROR $($_.Exception.Message)"; $checks.Add("script-error=$($_.Exception.Message)") | Out-Null }
finally{
 # save small text outputs BEFORE cleanup; no ConvertTo-Json on complex objects
 $summaryLines=@("verifier=library-r63-electron-honesty-A-race","status=$(if($checks | Where-Object {$_ -match '^script-error='}){'error'}else{'completed'})","startedAt=$startedAt","finishedAt=$((Get-Date).ToString('o'))","H.productVersion=$pv","H.sha256=$sha","port=$Port","game=$($cfg.title)","appPid=$appPid","ownElectronRootPid=$root1","ownElectronWindowHwnd=$($w1.hwnd)","confirmClicked=$($checks | Where-Object {$_ -match '^confirm-ok-clicked'})","electronExitBeforeConfirmMs=$electronExitMs","overlayFirstMs=$ovFirstMs","overlayGoneAtMs=$overlayGoneAtMs","checksFile=checks.txt","eventsFile=events.log","summaryLogs=overlay-observation.txt/overlay-first-names.txt/overlay-failure-names.txt/overlay-log-tab.txt")
 [IO.File]::WriteAllText((Join-Path $evDir 'summary.txt'),($summaryLines -join "`n")+"`n",(New-Object System.Text.UTF8Encoding($false)))
 [IO.File]::WriteAllText((Join-Path $evDir 'checks.txt'),((@($checks)) -join "`n")+"`n",(New-Object System.Text.UTF8Encoding($false)))
 [IO.File]::WriteAllText((Join-Path $evDir 'events.log'),((@($notes)) -join "`n")+"`n",(New-Object System.Text.UTF8Encoding($false)))
 Start-Sleep -Milliseconds 300
 if($app -and -not $app.HasExited){ try{ Stop-Process -Id $app.Id -Force -ErrorAction SilentlyContinue; AddEvt "cleanup H PID=$($app.Id)" }catch{} }
 Start-Sleep -Milliseconds 500
 if($root1 -gt 0){ try{ $pr=Get-Process -Id $root1 -ErrorAction SilentlyContinue; if($pr){ & taskkill.exe /PID $root1 /T /F *> $null; AddEvt "cleanup own Electron root PID=$root1" } }catch{} }
 Start-Sleep -Milliseconds 900; $finGt=@(Get-Process -Name GTBox -ErrorAction SilentlyContinue | ForEach-Object {[int]$_.Id}); $finEl=@(Get-OurList $cfg | ForEach-Object {[int]$_.Id}); AddEvt "final cleanup gtbox=[$($finGt -join ',')] electron=[$($finEl -join ',')]"; [IO.File]::WriteAllText((Join-Path $evDir 'events.log'),((@($notes)) -join "`n")+"`n",(New-Object System.Text.UTF8Encoding($false)))
 Write-Host "R63-A RESULT checks:"; foreach($c in $checks){ Write-Host "  $c" }; Write-Host "finalGtbox=[$($finGt -join ',')] finalElectron=[$($finEl -join ',')]"
}
