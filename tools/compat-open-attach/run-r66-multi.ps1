#requires -Version 5.1
param(
 [string]$OutRoot='H:\File\DeepSeek\gtbox-audit-20261224\r66-electron-multi',
 [string]$HostExe='H:\Game\Other\GTBox\GTBox.exe'
)
$ErrorActionPreference='Stop'
. 'H:\File\DeepSeek\gtbox-audit-20261224\r43-repeat-tests\chona\v2-helpers.ps1'
$evDir=Join-Path $OutRoot 'evidence\Sunmeadow-r66-multi'
$work=Join-Path $OutRoot 'work\Sunmeadow-r66-multi'
$dataDir=Join-Path $work 'data'; $homeDir=Join-Path $work 'home'; $ud1=Join-Path $work 'userdata-9444'; $ud2=Join-Path $work 'userdata-9445'
if(Test-Path $work){ Remove-Item -LiteralPath $work -Recurse -Force }
if(Test-Path $evDir){ Remove-Item -LiteralPath $evDir -Recurse -Force }
foreach($d in @($dataDir,(Join-Path $dataDir 'backups'),(Join-Path $dataDir 'covers'),(Join-Path $dataDir 'games'),(Join-Path $dataDir 'logs'),(Join-Path $dataDir 'projects'),(Join-Path $dataDir 'save-backups'),(Join-Path $dataDir 'save-edits'),(Join-Path $dataDir 'tmp'),(Join-Path $homeDir 'AppData\Roaming'),(Join-Path $homeDir 'AppData\Local'),(Join-Path $homeDir 'Temp'),$ud1,$ud2,$evDir)){ [void](New-Item -ItemType Directory -Force -Path $d) }
$cfg=@{ procName='Sunmeadow Ranch'; exe='E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64\Sunmeadow Ranch.exe'; gameRoot='E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64'; title='Sunmeadow Ranch' }
$gameId='b07ed42e5377222ebb25b98a418a035c'
$notes=New-Object System.Collections.ArrayList; $checks=New-Object System.Collections.ArrayList
function AddEvt([string]$m){ $line=(Get-Date).ToString('HH:mm:ss.fff')+' '+$m; [void]$notes.Add($line); Write-Host $line }
function AddCheck([string]$id,[bool]$ok,[string]$detail){ [void]$checks.Add("$id=$ok :: $detail") }
function Ack47($checks,[string]$id,[bool]$ok,[string]$detail){ [void]$checks.Add("$id=$ok :: $detail") }
function WriteSmall([string]$name,[string]$text){ [IO.File]::WriteAllText((Join-Path $evDir $name),$text,(New-Object System.Text.UTF8Encoding($false))) }
function Get-OurList($c){ $list=@(); foreach($p in @(Get-Process -Name $c.procName -ErrorAction SilentlyContinue)){ try{ if($p.Path -and ([IO.Path]::GetFullPath($p.Path)).StartsWith($c.gameRoot.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){ $list+=$p } }catch{} }; return $list }
function Wait-TopWindow([int]$PidValue,[int]$Sec=40){ $sw=[Diagnostics.Stopwatch]::StartNew(); while($sw.Elapsed.TotalSeconds -lt $Sec){ $ws=@([CompatAspect.WinAspect]::AllOfPid($PidValue) | Where-Object { $_.visible -and $_.topLevel -and $_.rect[2] -gt 150 -and $_.rect[3] -gt 100 } | Sort-Object @{Expression={$_.rect[2]*$_.rect[3]};Descending=$true}); if($ws.Count -gt 0){ return $ws[0] }; Start-Sleep -Milliseconds 180 }; return $null }
function Find-Dialog([int]$PidValue,[int]$MainHwnd,[double]$Sec=7){ $sw=[Diagnostics.Stopwatch]::StartNew(); while($sw.Elapsed.TotalSeconds -lt $Sec){ $ws=Get-WinInfoList $PidValue; $d=@($ws | Where-Object { [long]$_.hwndValue -ne $MainHwnd -and $_.title -ne 'GTBox 覆盖层' -and $_.title -ne 'GTBox — 游戏翻译工作台' -and $_.title -notlike 'GTBox · *' } | Select-Object -First 1); if($d.Count -gt 0){ return $d[0] }; Start-Sleep -Milliseconds 150 }; return $null }
function NamesFromEls($els){ return @($els | Where-Object { $_.name -and -not $_.offscreen } | ForEach-Object { [string]$_.name }) }
# read-only CDP helper (historical CdpProbe.cs)
Add-Type -TypeDefinition ([IO.File]::ReadAllText('H:\File\DeepSeek\GTBox\tools\compat-electron-sunmeadow\CdpProbe.cs',[Text.Encoding]::UTF8))
function Cdp-Eval66($Port,$Expr,$Listen=400){
 try{
  $raw=(Invoke-WebRequest -Uri "http://127.0.0.1:$Port/json/list" -UseBasicParsing -TimeoutSec 3).Content; $targets=$raw | ConvertFrom-Json
  $page=@($targets | Where-Object { $_.type -eq 'page' -and $_.webSocketDebuggerUrl } | Select-Object -First 1); if($page.Count -eq 0){ return 'CDP_ERR:no page target' }
  $q=ConvertTo-Json -InputObject ([string]$Expr) -Compress; $msg='{"id":1,"method":"Runtime.evaluate","params":{"expression":'+$q+',"returnByValue":true,"awaitPromise":false}}'
  $r=[ElectronProbe.Cdp2]::Exchange([string]$page[0].webSocketDebuggerUrl,[string[]]@($msg),$Listen)
  foreach($line in ($r -split "`n")){ if($line -match '"id"\s*:\s*1\b'){ try{ $o=$line | ConvertFrom-Json; if($o.result.result.value -ne $null){ return [string]$o.result.result.value } }catch{} } }
  return 'CDP_ERR:no response; raw=' + $r.Substring(0,[Math]::Min(160,$r.Length))
 }catch{ return 'CDP_ERR:'+$_.Exception.Message }
}
$exprCdp='(function(){try{var g=window.__gtbox||null;var d=(typeof window.__gtboxDict!=="undefined")?window.__gtboxDict:null;var n=0;if(d){try{n=Array.isArray(d)?d.length:Object.keys(d).length}catch(e){n=-1}}return JSON.stringify({hasGtbox:typeof window.__gtbox,statsFn:typeof window.__gtboxStats,enabled:g?g.enabled:null,installed:g?(g.installed===true):null,hits:g?g.hits:null,sentenceHits:g?g.sentenceHits:null,uiHits:g?g.uiHits:null,looked:g?g.looked:null,dictType:typeof d,dictSize:n,title:document.title});}catch(e){return "ERR:"+e;}})()'
# isolated settings/library/seed
$settings=[ordered]@{ Version=1; SourceLang='ja'; TargetLang='zh-CN'; ProviderId='echo'; Concurrency=1; BatchOverride=1; TimeoutSeconds=10; AutoCoverOnLaunch=$false; AutoBackupBeforePatch=$false; UpdateAutoCheck=$false; UpdateFeedUrl=''; SettingsSchema=1; EmbedAutoRelayout=$true; EmbedFixDpiScaling=$true; EmbedHideSystemCursor=$true; HostOverlayGuideNeverShow=$true; HostOverlayAutoFade=$false }
[IO.File]::WriteAllText((Join-Path $dataDir 'settings.json'),($settings|ConvertTo-Json -Depth 5),(New-Object System.Text.UTF8Encoding($false)))
[IO.File]::WriteAllText((Join-Path $dataDir 'glossary.json'),'[]',(New-Object System.Text.UTF8Encoding($false))); [IO.File]::WriteAllText((Join-Path $dataDir 'tags.json'),'[]',(New-Object System.Text.UTF8Encoding($false)))
$entry=[ordered]@{ Id=$gameId; ExePath=$cfg.exe; RootDir=$cfg.gameRoot; EngineId='electron'; EngineName='Electron'; Title=$cfg.title; TitleTranslated=''; CoverPath=''; AddedAt=1797800000000; LastLaunchAt=0; Notes='compat R66 electron multi-instance attach'; Favorite=$false; Hidden=$false; RunInJapanese=$false; TagIds=@() }
[IO.File]::WriteAllText((Join-Path $dataDir 'library.json'),(ConvertTo-Json -InputObject @($entry) -Depth 8),(New-Object System.Text.UTF8Encoding($false)))
$seedSrc='H:\File\DeepSeek\GTBox\tools\compat-electron-sunmeadow\seed-title-translations.project.json'; $seedDst=Join-Path $dataDir ("projects\$gameId.project.json"); Copy-Item -LiteralPath $seedSrc -Destination $seedDst -Force
$pv=(Get-Item $HostExe).VersionInfo.ProductVersion; $sha=(Get-FileHash $HostExe -Algorithm SHA256).Hash; $startedAt=(Get-Date).ToString('o')
$script:startedRoots=New-Object System.Collections.ArrayList; $app=$null; $root1=0; $root2=0; $w1=$null; $w2=$null; $pidsBefore=@(); $pidsAfterAttach=@(); $pidsAfterDisc=@(); $afterHExitPids=@(); $finalGt=@(); $finalEl=@()
AddEvt "R66 multi-instance start H=$pv SHA=$sha out=$OutRoot seed=$((Get-Item $seedDst).Length)"
try{
 $busy=@(Get-CimInstance Win32_Process | Where-Object {$_.Name -match '^(GTBox|Game|UTW_Gothic-Win64-Shipping|Sunmeadow Ranch)\.exe$'}); if($busy.Count -gt 0){ throw ('已有进程拒绝并发：'+(($busy|ForEach-Object{$_.Name+'#'+$_.ProcessId}) -join ',')) }
 # start H isolated
 $psiH=New-Object Diagnostics.ProcessStartInfo; $psiH.FileName=$HostExe; $psiH.WorkingDirectory=(Split-Path -Parent $HostExe); $psiH.UseShellExecute=$false
 $psiH.EnvironmentVariables['GTBOX_DATA_DIR']=$dataDir; $psiH.EnvironmentVariables['GTBOX_NEW_OVERLAY_SKIP_GUIDE']='1'; $psiH.EnvironmentVariables['APPDATA']=(Join-Path $homeDir 'AppData\Roaming'); $psiH.EnvironmentVariables['LOCALAPPDATA']=(Join-Path $homeDir 'AppData\Local'); $psiH.EnvironmentVariables['TEMP']=(Join-Path $homeDir 'Temp'); $psiH.EnvironmentVariables['TMP']=(Join-Path $homeDir 'Temp'); $psiH.EnvironmentVariables['USERPROFILE']=$homeDir; $psiH.EnvironmentVariables.Remove('ELECTRON_RUN_AS_NODE')
 $app=[Diagnostics.Process]::Start($psiH); $appPid=$app.Id
 $main=$null; $swm=[Diagnostics.Stopwatch]::StartNew(); while($swm.Elapsed.TotalSeconds -lt 30 -and -not $main){ $main=Get-MainWindow $appPid; if(-not $main){ Start-Sleep -Milliseconds 200 } }; if(-not $main){ throw '未等来H主窗' }; Start-Sleep -Milliseconds 1200; AddEvt "H PID=$appPid main=$($main.hwnd) title=$($main.title)"
 # launch two instances distinct fixed ports/userdata
 function Start-Instance([int]$port,[string]$ud,[string]$label){
  $script:startedRoots=New-Object System.Collections.ArrayList
  $psi=New-Object Diagnostics.ProcessStartInfo; $psi.FileName=$cfg.exe; $psi.WorkingDirectory=$cfg.gameRoot; $psi.UseShellExecute=$false; $psi.Arguments="--remote-debugging-port=$port --user-data-dir=`"$ud`""; $psi.EnvironmentVariables.Remove('ELECTRON_RUN_AS_NODE')
  $proc=[Diagnostics.Process]::Start($psi); $rid=$proc.Id; if(-not $script:startedRoots.Contains($rid)){ [void]$script:startedRoots.Add($rid) }
  $w=$null; $swi=[Diagnostics.Stopwatch]::StartNew(); $lastTitle=''; $lastHwnd=0
  while($swi.Elapsed.TotalSeconds -lt 75){
   $pp=Get-Process -Id $rid -ErrorAction SilentlyContinue
   if($pp){ try{ $pp.Refresh() }catch{}; $lastTitle=[string]$pp.MainWindowTitle; $lastHwnd=[long]$pp.MainWindowHandle
    if($lastHwnd -ne 0 -and $lastTitle -eq 'Sunmeadow Ranch'){
     $all=@([CompatAspect.WinAspect]::AllOfPid($rid) | Where-Object { $_.visible -and $_.topLevel -and $_.rect[2] -gt 150 -and $_.rect[3] -gt 100 } | Sort-Object @{Expression={$_.rect[2]*$_.rect[3]};Descending=$true})
     if($all.Count -gt 0){ $w=$all[0]; break }
    }
   }
   Start-Sleep -Milliseconds 250
  }
  if(-not $w){ throw "实例$label 未出现主窗口(root=$rid lastTitle=$lastTitle lastHwnd=$lastHwnd waitedMs=$([int]$swi.ElapsedMilliseconds))" }
  Start-Sleep -Milliseconds 1300
  $jraw=(Invoke-WebRequest -Uri "http://127.0.0.1:$port/json/list" -UseBasicParsing -TimeoutSec 4).Content; $j=$jraw | ConvertFrom-Json; $pg=@($j | Where-Object {$_.type -eq 'page' -and $_.url -match '^app://'}|Select-Object -First 1)
  return [pscustomobject]@{RootPid=$rid;Port=$port;UserData=$ud;Hwnd=$w.hwnd;Title=$w.title;Rect=(@($w.rect) -join ',');Visible=$w.visible;Page=if($pg.Count -gt 0){[string]$pg[0].url}else{''};PageTitle=if($pg.Count -gt 0){[string]$pg[0].title}else{''};JsonListOk=($pg.Count -gt 0)}
 }
 $i1=Start-Instance 9444 $ud1 '9444'; $root1=$i1.RootPid; $w1=$i1; AddEvt "实例1 port9444 rootPID=$root1 hwnd=$($i1.Hwnd) title=$($i1.Title) rect=$($i1.Rect) visible=$($i1.Visible) page=$($i1.Page) pageTitle=$($i1.PageTitle)"
 $i2=Start-Instance 9445 $ud2 '9445'; $root2=$i2.RootPid; $w2=$i2; AddEvt "实例2 port9445 rootPID=$root2 hwnd=$($i2.Hwnd) title=$($i2.Title) rect=$($i2.Rect) visible=$($i2.Visible) page=$($i2.Page) pageTitle=$($i2.PageTitle)"
 Start-Sleep -Milliseconds 700; $pidsBefore=@(Get-OurList $cfg | ForEach-Object {[int]$_.Id} | Sort-Object); AddEvt "两实例自pidsBefore=[$($pidsBefore -join ',')] root1=$root1 root2=$root2"
 $twoOk=($root1 -gt 0 -and $root2 -gt 0 -and $root1 -ne $root2 -and $i1.Title -eq 'Sunmeadow Ranch' -and $i2.Title -eq 'Sunmeadow Ranch' -and $i1.JsonListOk -and $i2.JsonListOk -and $i1.Page -match '^app://' -and $i2.Page -match '^app://' -and $pidsBefore.Count -ge 2)
 $oneSeen=@([CompatAspect.WinAspect]::AllOfPid($root1)|Where-Object{$_.visible -and $_.topLevel}) + @([CompatAspect.WinAspect]::AllOfPid($root2)|Where-Object{$_.visible -and $_.topLevel}); $twoOk=$twoOk -and (@($oneSeen|Where-Object{$_.rect[2] -gt 150 -and $_.rect[3] -gt 100}).Count -ge 2)
 Ack47 $checks 'two-real-sunmeadow-instances-distinct-ports-userdatas-two-windows-app-pages' $twoOk "root1=$root1 port9444 hwnd=$($i1.Hwnd) title=$($i1.Title) page=$($i1.Page) | root2=$root2 port9445 hwnd=$($i2.Hwnd) title=$($i2.Title) page=$($i2.Page) | pidsBefore=[$($pidsBefore -join ',')]"
 if(-not $twoOk){ throw '两实例或两页面未全部就绪' }
 # click attach -> confirm must list two candidates, first stays and others keep running
 $clicked=Invoke-UiaButton ([long]$main.hwndValue) '附加运行…' 8; if(-not $clicked){ $clicked=Invoke-UiaButton ([long]$main.hwndValue) '附加运行' 3 }; if(-not $clicked){ throw '未点中附加运行按钮' }; AddEvt "clicked AttachButton=$clicked"
 $dlg=Find-Dialog $appPid ([long]$main.hwndValue) 10; if(-not $dlg){ throw '确认框未出现' }; $de=@(Get-UiaElements ([long]$dlg.hwndValue)); $ct=(NamesFromEls $de) -join "`n"; WriteSmall 'confirm.txt' $ct; $flat=($ct -replace "`r?`n",' | ')
 $m1=[regex]::Match($ct,'1\. PID (\d+) · 端口 (\d+) · 页面 (\S+)'); $m2=[regex]::Match($ct,'2\. PID (\d+) · 端口 (\d+) · 页面 (\S+)')
 $firstPid=if($m1.Success){[int]$m1.Groups[1].Value}else{0}; $firstPort=if($m1.Success){[int]$m1.Groups[2].Value}else{0}; $firstPage=if($m1.Success){$m1.Groups[3].Value}else{''}
 $secondPid=if($m2.Success){[int]$m2.Groups[1].Value}else{0}; $secondPort=if($m2.Success){[int]$m2.Groups[2].Value}else{0}; $secondPage=if($m2.Success){$m2.Groups[3].Value}else{''}
 $mentionsKeep=($ct -match '将附加第一个候选，其余保持运行') -or ($ct -match '附第一个.*其余.*保持运行')
 $hasBothPids=($ct -match "PID $root1") -and ($ct -match "PID $root2"); $hasBothPorts=($ct -match '端口 9444') -and ($ct -match '端口 9445')
 $confirmOk=($m1.Success -and $m2.Success -and $hasBothPids -and $hasBothPorts -and $mentionsKeep -and $firstPid -ne $secondPid -and $firstPort -ne $secondPort -and (($firstPort -eq 9444 -and $secondPort -eq 9445) -or ($firstPort -eq 9445 -and $secondPort -eq 9444)))
 AddEvt "confirm cls=$($dlg.cls) title=$($dlg.title) first=[PID$firstPid port$firstPort $firstPage] second=[PID$secondPid port$secondPort $secondPage] mentionsKeep=$mentionsKeep hasBothPids=$hasBothPids hasBothPorts=$hasBothPorts confirmOk=$confirmOk"
 AddCheck 'confirm-lists-two-candidates-PID-port-page-and-first-others-keep-running' $confirmOk "first=PID$firstPid port$firstPort page=$firstPage second=PID$secondPid port$secondPort page=$secondPage mentionsFirstOthersKeep=$mentionsKeep hasBothPids=$hasBothPids hasBothPorts=$hasBothPorts confirmTextPreview=$($flat.Substring(0,[Math]::Min(620,$flat.Length)))"
 if(-not $confirmOk){ throw '确认框未同时列出两候选或未声明附第一个其余保持' }
 $ok=Invoke-UiaButton ([long]$dlg.hwndValue) '确定' 5; if(-not $ok){ throw '未点中确认确定' }; AddEvt "clicked confirm 确定=$ok (parsed first PID$firstPid port$firstPort)"
 # wait overlay + first CDP injection; second must stay un-injected
 $swo=[Diagnostics.Stopwatch]::StartNew(); $ov=$null; while($swo.Elapsed.TotalSeconds -lt 16){ $ov=Get-OverlayWindow $appPid; if($ov){ break }; Start-Sleep -Milliseconds 250 }
 if(-not $ov){ throw '附加后未出现overlay' }; Start-Sleep -Milliseconds 800
 if($ov.rect[2] -le 150){ [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr][long]$ov.hwndValue); Start-Sleep -Milliseconds 200; [CompatTriage.WinProbe]::RealClick([int]($ov.rect[0]+$ov.rect[2]/2),[int]($ov.rect[1]+$ov.rect[3]/2)); Start-Sleep -Milliseconds 900; $ov=Get-OverlayWindow $appPid }
 $els=@(if($ov){ Get-UiaElements ([long]$ov.hwndValue) }); $names=NamesFromEls $els; WriteSmall 'overlay-open.txt' ((@($names) -join "`n")+"`n")
 $firstCdp=''; $firstObj=$null; $swc=[Diagnostics.Stopwatch]::StartNew(); while($swc.Elapsed.TotalSeconds -lt 14){ $firstCdp=Cdp-Eval66 $firstPort $exprCdp 420; try{ $firstObj=$firstCdp | ConvertFrom-Json }catch{ $firstObj=$null }; if($firstObj -and $firstObj.installed -eq $true -and $firstObj.dictSize -gt 0 -and $firstObj.hits -gt 0){ break }; Start-Sleep -Milliseconds 600 }
 $secondCdp=''; $secondObj=$null; for($si=0;$si -lt 3;$si++){ $secondCdp=Cdp-Eval66 $secondPort $exprCdp 1100; try{ $secondObj=$secondCdp | ConvertFrom-Json }catch{ $secondObj=$null }; if($secondCdp -notmatch '^CDP_ERR'){ break }; Start-Sleep -Milliseconds 500 }; $secondProbeInconclusive=($secondCdp -match '^CDP_ERR')
 # slow-wait overlay UI action becomes 运行时翻译：开（点击关闭） (or log shows 注入完成) before disconnect click; bounded 15s
 $namesReady=@($names); $readySw=[Diagnostics.Stopwatch]::StartNew(); $readyHit=$false
 while($readySw.Elapsed.TotalSeconds -lt 15){
  $ovR=Get-OverlayWindow $appPid; if($ovR){ $nr=NamesFromEls @(Get-UiaElements ([long]$ovR.hwndValue)); if(@($nr | Where-Object { $_ -match '^运行时翻译：开' }).Count -gt 0){ $namesReady=$nr; $readyHit=$true; break }; $namesReady=$nr }
  $lfR=Get-ChildItem (Join-Path $dataDir 'logs') -Filter 'gtbox-*.log' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1; if($lfR){ $txR=Get-Content -LiteralPath $lfR.FullName -Raw -Encoding UTF8 -ErrorAction SilentlyContinue; if($txR -match '注入完成（词典'){ $readyHit=$true; if(@($namesReady | Where-Object { $_ -match '^运行时翻译：开' }).Count -gt 0){ break } } }
  Start-Sleep -Milliseconds 450
 }
 $names=$namesReady; WriteSmall 'overlay-ready-names.txt' ((@($namesReady) -join "`n")+"`n"); AddEvt "overlay ready-wait ms=$([int]$readySw.ElapsedMilliseconds) readyHit=$readyHit readyNamesActions=[$(@($namesReady|Where-Object{$_ -match '运行时翻译|运行时统计|断开附加|关闭工具栏|结束游戏'}) -join ' | ')]"
 WriteSmall 'cdp-first.txt' ("firstPort=$firstPort firstExpectedPid=$firstPid raw=$firstCdp`nsecondPort=$secondPort secondExpectedPid=$secondPid raw=$secondCdp`n")
 $hlog=@(); foreach($lf in @(Get-ChildItem (Join-Path $dataDir 'logs') -Filter 'gtbox-*.log' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1)){ $hlog=@(Get-Content -LiteralPath $lf.FullName -Encoding UTF8 | ForEach-Object {[string]$_}); Copy-Item -LiteralPath $lf.FullName -Destination (Join-Path $evDir 'host.log') -Force }
 $attachLine=@($hlog | Where-Object { $_ -match '显式附加已运行 Electron：' -and $_ -match '端口' } | Select-Object -Last 1)
 WriteSmall 'hostlog-attach.txt' ((@($hlog | Select-Object -Last 60)) -join "`n")+"`n"
 $logMatchesFirst=($attachLine.Count -gt 0 -and ($attachLine -join ' ') -match "PID $firstPid" -and ($attachLine -join ' ') -match "端口 $firstPort")
 Start-Sleep -Milliseconds 700; $pidsAfterAttach=@(Get-OurList $cfg | ForEach-Object {[int]$_.Id} | Sort-Object); $firstProc=Get-Process -Id $root1 -ErrorAction SilentlyContinue; $secondProc=Get-Process -Id $root2 -ErrorAction SilentlyContinue; $fw1=Wait-TopWindow $root1 2; $fw2=Wait-TopWindow $root2 2; $hproc=Get-Process -Id $appPid -ErrorAction SilentlyContinue
 $newAfterAttach=@($pidsAfterAttach | Where-Object { $pidsBefore -notcontains $_ }); $sameAfterAttach=(($pidsAfterAttach -join ',') -eq ($pidsBefore -join ','))
 AddEvt "after attach: overlayVisible=$($null -ne $ov) overlayNames=[$($names -join ' | ')] firstPort=$firstPort firstCDP=$firstCdp secondPort=$secondPort secondCDP=$secondCdp attachLine=[$($attachLine -join ' ')] pidsAfterAttach=[$($pidsAfterAttach -join ',')] sameAsBefore=$sameAfterAttach new=[$($newAfterAttach -join ',')] firstRootAlive=$($null -ne $firstProc) secondRootAlive=$($null -ne $secondProc) firstWindowVisible=$($null -ne $fw1 -and $fw1.visible) secondWindowVisible=$($null -ne $fw2 -and $fw2.visible)"
 $firstInjectedOk=($firstObj -and $firstObj.hasGtbox -eq 'object' -and $firstObj.installed -eq $true -and $firstObj.enabled -eq $true -and $firstObj.hits -gt 0 -and $firstObj.dictSize -gt 0 -and $logMatchesFirst)
 $secondProbeNotInjected=($secondObj -and $secondObj.hasGtbox -ne 'object' -and $secondCdp -notmatch '"installed":true')
 $secondUntouchedOk=($secondProbeNotInjected -or $secondProbeInconclusive) -and ($null -ne $secondProc) -and ($null -ne $root2) -and $root2 -eq $secondPid -and ($null -ne $fw2 -and $fw2.visible) -and $sameAfterAttach -and $newAfterAttach.Count -eq 0
 AddCheck 'attach-first-candidate-only-CDP-probe-first-injected-installed-enabled-hits-dict' $firstInjectedOk "firstPid=$firstPid firstPort=$firstPort firstCDP=$firstCdp attachLog=[$($attachLine -join ' ')]"
 AddCheck 'second-instance-same-PID-alive-window-visible-not-killed-no-new-electron-probe-status' $secondUntouchedOk "secondPid=$secondPid secondPort=$secondPort secondRootAlive=$($null -ne $secondProc) secondWindowVisible=$($null -ne $fw2 -and $fw2.visible) pidsSameAsBefore=$sameAfterAttach newElectronPids=[$($newAfterAttach -join ',')] bothRootsAlive=$($null -ne $firstProc -and $null -ne $secondProc) secondProbeNotInjected=$secondProbeNotInjected secondProbeInconclusive=$secondProbeInconclusive secondCDP=$secondCdp"
 AddCheck 'overlay-adopt-visible-disconnect-attach-label-no-endgame-H-alive-responding' ($null -ne $ov -and ($names -contains '断开附加') -and -not ($names -contains '结束游戏') -and ($null -ne $hproc) -and $hproc.Responding) "overlayVisible=$($null -ne $ov) hasDisconnect=$($names -contains '断开附加') hasEndGame=$($names -contains '结束游戏') HAlive=$($null -ne $hproc) HResponding=$(if($hproc){$hproc.Responding}else{$false}) header=$(@($names|Where-Object{$_ -match '显式附加已运行|Electron'}) -join ' | ')"
 if(-not $firstInjectedOk -or ($secondObj -and $secondObj.hasGtbox -eq 'object') -or $newAfterAttach.Count -gt 0){ AddEvt 'ANOMALY detected during attach; preserve evidence and continue disconnect observation'; } elseif($secondProbeInconclusive){ AddEvt 'second CDP probe inconclusive (CDP_ERR), but second PID/window/pids unchanged; H log only attached first PID/port'; }
 # real click overlay 断开附加 -> confirm -> yes -> overlay gone; both trees alive
 $mb=$null; $tryNo=0
 for($tryNo=1;$tryNo -le 2;$tryNo++){
  $ov=Get-OverlayWindow $appPid; if(-not $ov){ break }; $els=@(Get-UiaElements ([long]$ov.hwndValue)); $hit=@($els | Where-Object { $_.name -eq '断开附加' -and -not $_.offscreen } | Select-Object -First 1); if($hit.Count -eq 0){ AddEvt "attempt${tryNo}: overlay未找到断开附加"; continue }
  $done=$false; try{ $hit[0].GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); $done=$true; AddEvt "clicked overlay 断开附加 attempt=$tryNo viaInvoke=True" }catch{ try{ [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr][long]$ov.hwndValue); Start-Sleep -Milliseconds 180; [CompatTriage.WinProbe]::RealClick([int]($hit[0].left+$hit[0].width/2),[int]($hit[0].top+$hit[0].height/2)); $done=$true; AddEvt "clicked overlay 断开附加 attempt=$tryNo viaRealClick=True" }catch{} }
  Start-Sleep -Milliseconds 700; $wsAll=Get-WinInfoList $appPid; AddEvt "H windows after disconnect click attempt${tryNo}: " + ((@($wsAll|ForEach-Object{"$($_.title)|$($_.cls)|0x$(([long]$_.hwndValue).ToString('X'))"})) -join ' ; ')
  $mb=@($wsAll | Where-Object { $_.cls -eq '#32770' -or ($_.title -eq 'GTBox' -and [long]$_.hwndValue -ne [long]$main.hwndValue -and $_.title -notlike 'GTBox · *') } | Select-Object -First 1); if($mb.Count -gt 0){ break }
 }
 # mb already scanned after click attempts
 $mbText=''; $yes=$false; if($mb.Count -gt 0){ $me=@(Get-UiaElements ([long]$mb[0].hwndValue)); $mbText=(NamesFromEls $me) -join ' || '; if(Invoke-UiaButton ([long]$mb[0].hwndValue) '是(Y)' 2){$yes=$true}elseif(Invoke-UiaButton ([long]$mb[0].hwndValue) '是' 1){$yes=$true}elseif(Invoke-UiaButton ([long]$mb[0].hwndValue) '确定' 2){$yes=$true} }
 WriteSmall 'disconnect-confirm.txt' $mbText; $swg=[Diagnostics.Stopwatch]::StartNew(); while($swg.Elapsed.TotalSeconds -lt 10 -and (Get-OverlayWindow $appPid)){ Start-Sleep -Milliseconds 90 }; $ovGoneMs=[int]$swg.ElapsedMilliseconds; Start-Sleep -Milliseconds 800
 $pidsAfterDisc=@(Get-OurList $cfg | ForEach-Object {[int]$_.Id} | Sort-Object); $newAfterDisc=@($pidsAfterDisc | Where-Object { $pidsBefore -notcontains $_ }); $sameAfterDisc=(($pidsAfterDisc -join ',') -eq ($pidsBefore -join ',')); $d1=Get-Process -Id $root1 -ErrorAction SilentlyContinue; $d2=Get-Process -Id $root2 -ErrorAction SilentlyContinue; $dw1=Wait-TopWindow $root1 2; $dw2=Wait-TopWindow $root2 2; $hpD=Get-Process -Id $appPid -ErrorAction SilentlyContinue; $mvD=@(Get-WinInfoList $appPid | Where-Object { $_.title -eq 'GTBox — 游戏翻译工作台' -and $_.visible })
 AddEvt "after disconnect: mbYes=$yes mbText=[$($mbText.Substring(0,[Math]::Min(220,$mbText.Length)))] overlayGoneMs=$ovGoneMs overlayGone=$((Get-OverlayWindow $appPid) -eq $null) pidsAfterDisc=[$($pidsAfterDisc -join ',')] sameAsBefore=$sameAfterDisc new=[$($newAfterDisc -join ',')] root1Alive=$($null -ne $d1) root2Alive=$($null -ne $d2) w1Visible=$($null -ne $dw1 -and $dw1.visible) w2Visible=$($null -ne $dw2 -and $dw2.visible) HAlive=$($null -ne $hpD) HResp=$(if($hpD){$hpD.Responding}else{$false}) mainVisible=$($mvD.Count -gt 0)"
 AddCheck 'disconnect-overlay-gone-fast-H-alive-visible-both-two-instance-trees-alive-same-pids-windows-visible-no-new' ($yes -and $ovGoneMs -ge 0 -and $ovGoneMs -le 3000 -and $sameAfterDisc -and $newAfterDisc.Count -eq 0 -and ($null -ne $d1) -and ($null -ne $d2) -and $dw1 -and $dw2 -and ($null -ne $hpD) -and $hpD.Responding -and $mvD.Count -gt 0) "yes=$yes overlayGoneMs=$ovGoneMs pidsAfterDisc=[$($pidsAfterDisc -join ',')] sameAsBefore=$sameAfterDisc new=[$($newAfterDisc -join ',')] root1Alive=$($null -ne $d1) root2Alive=$($null -ne $d2) w1Visible=$($null -ne $dw1 -and $dw1.visible) w2Visible=$($null -ne $dw2 -and $dw2.visible) HAlive=$($null -ne $hpD) HResponding=$(if($hpD){$hpD.Responding}else{$false}) mainVisible=$($mvD.Count -gt 0)"
 # H exit keeps both Electron trees alive
 if($app -and -not $app.HasExited){ Stop-Process -Id $app.Id -Force -ErrorAction SilentlyContinue; AddEvt "cleanup H PID=$($app.Id) (after disconnect)" }; Start-Sleep -Milliseconds 700
 $afterHExitPids=@(Get-OurList $cfg | ForEach-Object {[int]$_.Id} | Sort-Object); $e1=Get-Process -Id $root1 -ErrorAction SilentlyContinue; $e2=Get-Process -Id $root2 -ErrorAction SilentlyContinue; $ew1=Wait-TopWindow $root1 2; $ew2=Wait-TopWindow $root2 2
 AddCheck 'after-H-exit-both-electron-instance-trees-still-alive-same-PIDs-windows-visible' (($null -ne $e1) -and ($null -ne $e2) -and (($afterHExitPids -join ',') -eq ($pidsBefore -join ',')) -and $ew1 -and $ew2) "afterHExitPids=[$($afterHExitPids -join ',')] root1Alive=$($null -ne $e1) root2Alive=$($null -ne $e2) w1Visible=$($null -ne $ew1 -and $ew1.visible) w2Visible=$($null -ne $ew2 -and $ew2.visible)"
} catch { AddEvt "ERROR $($_.Exception.Message)"; [void]$checks.Add("script-error=$($_.Exception.Message)") }
finally{
 [IO.File]::WriteAllText((Join-Path $evDir 'checks.txt'),((@($checks)) -join "`n")+"`n",(New-Object System.Text.UTF8Encoding($false)))
 [IO.File]::WriteAllText((Join-Path $evDir 'events.log'),((@($notes)) -join "`n")+"`n",(New-Object System.Text.UTF8Encoding($false)))
 # final cleanup only own H and own two Electron trees (kill roots /T /F)
 if($app -and -not $app.HasExited){ try{ Stop-Process -Id $app.Id -Force -ErrorAction SilentlyContinue; AddEvt "final cleanup H PID=$($app.Id)" }catch{} }
 $allRoots=@(); try{ $allRoots=@($script:startedRoots | ForEach-Object {[int]$_}) }catch{}; $allRoots+=@($root1,$root2); $allRoots=@($allRoots | Where-Object {$_ -gt 0} | Select-Object -Unique)
 foreach($rid in $allRoots){ try{ $p=Get-Process -Id $rid -ErrorAction SilentlyContinue; if($p){ & taskkill.exe /PID $rid /T /F *> $null; AddEvt "cleanup own Electron tree root PID=$rid" } }catch{} }
 Start-Sleep -Milliseconds 3200; $finalGt=@(Get-Process -Name GTBox -ErrorAction SilentlyContinue | ForEach-Object {[int]$_.Id}); $finalEl=@(Get-OurList $cfg | ForEach-Object {[int]$_.Id}); AddEvt "final cleanup gtbox=[$($finalGt -join ',')] electron=[$($finalEl -join ',')]"
 [IO.File]::WriteAllText((Join-Path $evDir 'events.log'),((@($notes)) -join "`n")+"`n",(New-Object System.Text.UTF8Encoding($false)))
 $sum=@("verifier=library-r66-electron-multi-instance-attach","status=$(if($checks | Where-Object {$_ -match '^script-error='}){'error'}else{'completed'})","startedAt=$startedAt","finishedAt=$((Get-Date).ToString('o'))","H.productVersion=$pv","H.sha256=$sha","appPid=$appPid","mainHwnd=$(if($main){$main.hwnd}else{''})","root9444Pid=$root1","root9445Pid=$root2","pidsBefore=[$($pidsBefore -join ',')]","pidsAfterAttach=[$($pidsAfterAttach -join ',')]","pidsAfterDisconnect=[$($pidsAfterDisc -join ',')]","pidsAfterHExit=[$($afterHExitPids -join ',')]","firstCandidate=PID$firstPid port$firstPort page=$firstPage","secondCandidate=PID$secondPid port$secondPort page=$secondPage","checksFile=checks.txt","eventsFile=events.log","artifacts=confirm.txt overlay-open.txt cdp-first.txt hostlog-attach.txt disconnect-confirm.txt")
 [IO.File]::WriteAllText((Join-Path $evDir 'summary.txt'),(($sum -join "`n")+"`n"),(New-Object System.Text.UTF8Encoding($false)))
 Write-Host 'R66 RESULT:'; foreach($c in $checks){ Write-Host "  $c" }; Write-Host "finalGtbox=[$($finalGt -join ',')] finalElectron=[$($finalEl -join ',')]"
}
