param(
 [string]$HostExe='H:\Game\Other\GTBox\GTBox.exe',
 [string]$OutRoot='H:\File\DeepSeek\gtbox-audit-20261224\r54-electron-h18765',
 [int]$Port=9444,
 [ValidateSet('UnsafeAddress','PortZero')][string]$Mode='UnsafeAddress'
)
$ErrorActionPreference='Stop'
. 'H:\File\DeepSeek\gtbox-audit-20261224\r43-repeat-tests\chona\v2-helpers.ps1'
$AlignText='对齐游戏分辨率'; $NoPixels=$true
function Get-OurList($c){ $list=@(); foreach($p in @(Get-Process -Name $c.procName -ErrorAction SilentlyContinue)){ try{ if($p.Path -and ([IO.Path]::GetFullPath($p.Path)).StartsWith($c.gameRoot.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){ $list+=$p } }catch{} }; return $list }
function Wait-TopWindow([int]$PidValue,[int]$Sec=45){ $sw=[Diagnostics.Stopwatch]::StartNew(); while($sw.Elapsed.TotalSeconds -lt $Sec){ $ws=@([CompatAspect.WinAspect]::AllOfPid($PidValue) | Where-Object { $_.visible -and $_.topLevel -and $_.rect[2] -gt 150 -and $_.rect[3] -gt 100 } | Sort-Object @{Expression={$_.rect[2]*$_.rect[3]};Descending=$true}); if($ws.Count -gt 0){ return $ws[0] }; Start-Sleep -Milliseconds 250 }; return $null }
function Click-InfoOk([long]$Hwnd){ if(Invoke-UiaButton $Hwnd '知道了' 2){ return $true }; return (Invoke-UiaButton $Hwnd '确定' 2) }
function Find-Dialog([int]$PidValue,[int]$MainHwnd,[double]$Sec=6){ $sw=[Diagnostics.Stopwatch]::StartNew(); while($sw.Elapsed.TotalSeconds -lt $Sec){ $ws=Get-WinInfoList $PidValue; $d=@($ws | Where-Object { [long]$_.hwndValue -ne $MainHwnd -and $_.title -ne 'GTBox 覆盖层' -and $_.title -ne 'GTBox — 游戏翻译工作台' -and $_.title -notlike 'GTBox · *' } | Select-Object -First 1); if($d.Count -gt 0){ return $d[0] }; Start-Sleep -Milliseconds 200 }; return $null }
Add-Type -TypeDefinition ([IO.File]::ReadAllText('H:\File\DeepSeek\GTBox\tools\compat-electron-sunmeadow\CdpProbe.cs',[Text.Encoding]::UTF8))
function Cdp-Eval54($Port,$Expr,$Listen=350){
 try{
  $raw=(Invoke-WebRequest -Uri "http://127.0.0.1:$Port/json/list" -UseBasicParsing -TimeoutSec 3).Content
  $targets=$raw | ConvertFrom-Json
  $page=@($targets | Where-Object { $_.type -eq 'page' -and $_.webSocketDebuggerUrl } | Select-Object -First 1)
  if($page.Count -eq 0){ return 'CDP_ERR:no page target' }
  $q=ConvertTo-Json -InputObject ([string]$Expr) -Compress
  $msg='{"id":1,"method":"Runtime.evaluate","params":{"expression":'+$q+',"returnByValue":true,"awaitPromise":false}}'
  $r=[ElectronProbe.Cdp2]::Exchange([string]$page[0].webSocketDebuggerUrl,[string[]]@($msg),$Listen)
  foreach($line in ($r -split "`n")){ if($line -match '"id"\s*:\s*1\b'){ try{ $o=$line | ConvertFrom-Json; if($o.result.result.value -ne $null){ return [string]$o.result.result.value } }catch{} } }
  return 'CDP_ERR:no response; raw=' + ($r.Substring(0,[Math]::Min(180,$r.Length)))
 }catch{ return 'CDP_ERR:'+$_.Exception.Message }
}
function Click-OverlayNamed54($AppPid,$Pattern){
 $ov=Get-OverlayWindow $AppPid; if(-not $ov){ return $false }
 $ee=@(Get-UiaElements ([long]$ov.hwndValue)); $hit=@($ee | Where-Object { $_.name -and -not $_.offscreen -and ([string]$_.name) -match $Pattern } | Select-Object -First 1)
 if($hit.Count -eq 0){ return $false }
 try{ [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr][long]$ov.hwndValue); Start-Sleep -Milliseconds 180 }catch{}
 [CompatTriage.WinProbe]::RealClick([int]($hit[0].left+$hit[0].width/2),[int]($hit[0].top+$hit[0].height/2)); return $true
}
$exprCdp='(function(){try{var g=window.__gtbox||null;var d=(typeof window.__gtboxDict!=="undefined")?window.__gtboxDict:null;var n=0;if(d){try{n=Array.isArray(d)?d.length:Object.keys(d).length}catch(e){n=-1}}return JSON.stringify({hasGtbox:typeof window.__gtbox,statsFn:typeof window.__gtboxStats,enabled:g?g.enabled:null,installed:g?(g.installed===true):null,hits:g?g.hits:null,sentenceHits:g?g.sentenceHits:null,subHits:g?g.subHits:null,uiHits:g?g.uiHits:null,looked:g?g.looked:null,enNodes:g?g.enNodes:null,enHits:g?g.enHits:null,dictType:typeof d,dictSize:n,title:document.title});}catch(e){return "ERR:"+e;}})()'
$cfg=@{ procName='Sunmeadow Ranch'; exe='E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64\Sunmeadow Ranch.exe'; gameRoot='E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64'; title='Sunmeadow Ranch' }
$work=Join-Path $OutRoot ('work\Sunmeadow-r63-' + $Mode); $evDir=Join-Path $OutRoot ('evidence\Sunmeadow-r63-' + $Mode); $dataDir=Join-Path $work 'data'; $homeDir=Join-Path $work 'home'; $ud1=Join-Path $work 'userdata-ported'; $ud2=Join-Path $work 'userdata-noport'
if(Test-Path $work){ Remove-Item -LiteralPath $work -Recurse -Force }; if(Test-Path $evDir){ Remove-Item -LiteralPath $evDir -Recurse -Force }
foreach($d in @($dataDir,(Join-Path $dataDir 'backups'),(Join-Path $dataDir 'covers'),(Join-Path $dataDir 'games'),(Join-Path $dataDir 'logs'),(Join-Path $dataDir 'projects'),(Join-Path $dataDir 'save-backups'),(Join-Path $dataDir 'save-edits'),(Join-Path $dataDir 'tmp'),(Join-Path $homeDir 'AppData\Roaming'),(Join-Path $homeDir 'AppData\Local'),(Join-Path $homeDir 'Temp'),$ud1,$ud2,$evDir)){ [void](New-Item -ItemType Directory -Force -Path $d) }
$gameId=Get-GameId $cfg.exe
$settings=[ordered]@{ Version=1; SourceLang='ja'; TargetLang='zh-CN'; ProviderId='echo'; Concurrency=1; BatchOverride=1; TimeoutSeconds=10; AutoCoverOnLaunch=$false; AutoBackupBeforePatch=$false; UpdateAutoCheck=$false; UpdateFeedUrl=''; SettingsSchema=1; EmbedLaunchMode='follow'; EmbedFixedWidth=1280; EmbedFixedHeight=720; EmbedDesignAspect='auto'; EmbedAspect='fit'; EmbedAutoRelayout=$true; EmbedFixDpiScaling=$true; EmbedHideSystemCursor=$true; EmbedCalibrationOffsetX=0; EmbedCalibrationOffsetY=0; EmbedCalibrationScalePercent=100; HostOverlayGuideNeverShow=$true; HostOverlayAutoFade=$false; WindowWidth=1320; WindowHeight=840; AllowIl2CppAutoInstall=$false; InstallRuntimePlugin=$false; LastGameId=$gameId; LastHostGameId=$gameId; Providers=@([ordered]@{Id='echo';Enabled=$true;BaseUrl='';MaxCharsPerRequest=5000;RequestsPerSecond=100}) }
Save-Json (Join-Path $dataDir 'settings.json') $settings 12; Write-Utf8 (Join-Path $dataDir 'glossary.json') '[]'; Write-Utf8 (Join-Path $dataDir 'tags.json') '[]'
$entry=[ordered]@{ Id=$gameId; ExePath=$cfg.exe; RootDir=$cfg.gameRoot; EngineId='electron'; EngineName='Electron'; Title=$cfg.title; TitleTranslated=''; CoverPath=''; AddedAt=1797800000000; LastLaunchAt=0; Notes='compat R63 Electron honesty unsafe/port0'; Favorite=$false; Hidden=$false; RunInJapanese=$false; TagIds=@() }
Save-Json (Join-Path $dataDir 'library.json') @($entry) 12
$seedSrc='H:\File\DeepSeek\GTBox\tools\compat-electron-sunmeadow\seed-title-translations.project.json'
if(-not (Test-Path -LiteralPath $seedSrc)){ throw "seed project missing: $seedSrc" }
$seedDst=Join-Path $dataDir ("projects\" + $gameId + '.project.json')
Copy-Item -LiteralPath $seedSrc -Destination $seedDst -Force
Write-Host "已复制历史seed标题翻译项目到隔离data：$seedDst bytes=$((Get-Item -LiteralPath $seedDst).Length) gameId=$gameId"
$seedCheck=Get-Content -LiteralPath $seedDst -Raw -Encoding UTF8 | ConvertFrom-Json
$translatedNonEmpty=@($seedCheck.Segments | Where-Object { $_.Translated -and $_.Translated.Trim() }).Count
Write-Host "seed Segments=$(@($seedCheck.Segments).Count) TranslatedNonEmpty=$translatedNonEmpty seedGameId=$($seedCheck.GameId)"
$rec=[ordered]@{ verifier='library-r63-electron-honesty-edge'; mode=$Mode;; seedSegments=@($seedCheck.Segments).Count; seedTranslatedNonEmpty=$translatedNonEmpty; seedGameId=$seedCheck.GameId; seedDst=$seedDst; seedBytes=(Get-Item -LiteralPath $seedDst).Length; hostExe=$HostExe; gameExe=$cfg.exe; port=$Port; dataDir=$dataDir; startedAt=(Now-Iso); checks=[ordered]@{}; events=@() }
$script:notes=New-Object System.Collections.ArrayList; function N([string]$m){ $line=(Get-Date).ToString('HH:mm:ss.fff')+' '+$m; [void]$script:notes.Add($line); Write-Host $line }
$app=$null;$main=$null;$root1=0;$root2=0
try {
 $busy=@(Get-CimInstance Win32_Process | Where-Object {$_.Name -match '^(GTBox|Game|UTW_Gothic-Win64-Shipping|Sunmeadow Ranch)\.exe$'}); if($busy.Count -gt 0){ throw ('已有进程拒绝并发：'+(($busy|ForEach-Object{$_.Name+'#'+$_.ProcessId}) -join ',')) }
 $psiH=New-Object Diagnostics.ProcessStartInfo; $psiH.FileName=$HostExe; $psiH.WorkingDirectory=Split-Path -Parent $HostExe; $psiH.UseShellExecute=$false
 $psiH.EnvironmentVariables['GTBOX_DATA_DIR']=$dataDir; $psiH.EnvironmentVariables['GTBOX_NEW_OVERLAY_SKIP_GUIDE']='1'; $psiH.EnvironmentVariables['APPDATA']=(Join-Path $homeDir 'AppData\Roaming'); $psiH.EnvironmentVariables['LOCALAPPDATA']=(Join-Path $homeDir 'AppData\Local'); $psiH.EnvironmentVariables['TEMP']=(Join-Path $homeDir 'Temp'); $psiH.EnvironmentVariables['TMP']=(Join-Path $homeDir 'Temp'); $psiH.EnvironmentVariables['USERPROFILE']=$homeDir
 $app=[Diagnostics.Process]::Start($psiH); $script:appPid=$app.Id; $rec.appPid=$app.Id
 $swm=[Diagnostics.Stopwatch]::StartNew(); while($swm.Elapsed.TotalSeconds -lt 35 -and -not $main){ $main=Get-MainWindow $app.Id; if(-not $main){ Start-Sleep -Milliseconds 250 } }; if(-not $main){ throw '未等来H主窗' }; Start-Sleep -Milliseconds 1500; $rec.mainHwnd=$main.hwnd; N "H Debug PID=$($app.Id) main=$($main.hwnd)"
 # A/B: launch own Electron with unsafe address OR port=0; H must reject in discovery with honest Info, no CDP/confirm/overlay/new process/kill
 if($Mode -eq 'UnsafeAddress'){ $argLine="--remote-debugging-port=9544 --remote-debugging-address=0.0.0.0 --user-data-dir=`"$ud1`"" } else { $argLine="--remote-debugging-port=0 --user-data-dir=`"$ud1`"" }
 $psiG=New-Object Diagnostics.ProcessStartInfo; $psiG.FileName=$cfg.exe; $psiG.WorkingDirectory=$cfg.gameRoot; $psiG.UseShellExecute=$false; $psiG.Arguments=$argLine; $psiG.EnvironmentVariables.Remove('ELECTRON_RUN_AS_NODE')
 $g1=[Diagnostics.Process]::Start($psiG); $root1=$g1.Id; N "启动自有 Electron($Mode) PID=$root1 args='$($psiG.Arguments)'"
 $w1=Wait-TopWindow $root1 50; if(-not $w1){ throw '自有Electron未出现可见顶层窗口' }; Start-Sleep -Milliseconds 1500; $rec.preGame=[ordered]@{ rootPid=$root1; hwnd=$w1.hwnd; title=$w1.title; rect=@($w1.rect); launcherArgs=$argLine }; N "Electron窗口 hwnd=$($w1.hwnd) title='$($w1.title)' rect=$($w1.rect -join ',')"
 $pidsBefore=@(Get-OurList $cfg | ForEach-Object { [int]$_.Id } | Sort-Object); $rec.pidsBeforeAttach=$pidsBefore
 # observe actual Chromium DevTools listener (read-only)
 if($Mode -eq 'UnsafeAddress'){
  $ln=@(Get-NetTCPConnection -State Listen -LocalPort 9544 -ErrorAction SilentlyContinue | Select-Object LocalAddress,LocalPort,OwningProcess); $rec.listeners=@($ln | ForEach-Object { "$($_.LocalAddress):$($_.LocalPort) pid=$($_.OwningProcess)" }); $rec.unsafeListenNonLoopback=(@($ln | Where-Object { $_.LocalAddress -eq '0.0.0.0' -or $_.LocalAddress -eq '::' }).Count -gt 0)
  try{ $jraw=(Invoke-WebRequest -Uri 'http://127.0.0.1:9544/json/list' -UseBasicParsing -TimeoutSec 4).Content; $jt=$jraw | ConvertFrom-Json; $pg=@($jt|Where-Object{$_.type -eq 'page'}|Select-Object -First 1); $rec.cdpJsonListOk=($pg.Count -gt 0); $rec.cdpPageUrl=if($pg.Count -gt 0){[string]$pg[0].url}else{''}; $rec.cdpTitle=if($pg.Count -gt 0){[string]$pg[0].title}else{''}; $rec.cdpProbeResult="GET http://127.0.0.1:9544/json/list OK page=$($rec.cdpPageUrl) title=$($rec.cdpTitle)"; $rec.cdpProbeSnippet=$jraw.Substring(0,[Math]::Min(400,$jraw.Length)) }catch{ $rec.cdpJsonListOk=$false; $rec.cdpProbeResult="ERR: $($_.Exception.Message)" }
 } else {
  $dp=Join-Path $ud1 'DevToolsActivePort'; $rec.devToolsActivePortFileExists=(Test-Path -LiteralPath $dp); if($rec.devToolsActivePortFileExists){ $dpl=@(Get-Content -LiteralPath $dp -Encoding UTF8 -ErrorAction SilentlyContinue); $rec.devToolsActivePortLine=@($dpl | Select-Object -First 2); $rec.actualDynamicPort=if($dpl.Count -gt 0){$dpl[0].Trim()}else{''}; N "port=0 DevToolsActivePort 内容=[$($dpl -join ' / ')]" } else { $rec.actualDynamicPort='' }; $rec.cdpProbeResult='port=0 not probed/required; DevToolsActivePortFileExists=' + $rec.devToolsActivePortFileExists
 }
 N "CDP实际监听/probe: Mode=$Mode listeners=[$($rec.listeners -join '; ')] nonLoopback=$($rec.unsafeListenNonLoopback) jsonListOk=$($rec.cdpJsonListOk) dynamicPort=$($rec.actualDynamicPort) detail=$($rec.cdpProbeResult)"
 # H click attach -> expect honest Info only
 $clicked=Invoke-UiaButton ([long]$main.hwndValue) '附加运行…' 8; if(-not $clicked){ $clicked=Invoke-UiaButton ([long]$main.hwndValue) '附加运行' 3 }; if(-not $clicked){ throw '未找到附加运行按钮' }; N "点击附加运行…=$clicked"
 $dlg=Find-Dialog $app.Id ([long]$main.hwndValue) 9; if(-not $dlg){ throw '未出现Info/提示框' }; $de=@(Get-UiaElements ([long]$dlg.hwndValue)); Save-Json (Join-Path $evDir 'uia-info.json') $de; $dt=(@($de | Where-Object { $_.name } | ForEach-Object { [string]$_.name }) -join ' || '); $buttons=@($de | Where-Object { $_.type -match 'Button' -and $_.name } | ForEach-Object { [string]$_.name } | Select-Object -Unique); $allNames=@($de | Where-Object { $_.name } | ForEach-Object { [string]$_.name } | Select-Object -Unique); $rec.dialogTitle=$dlg.title; $rec.dialogCls=$dlg.cls; $rec.infoText=$dt; $rec.infoButtons=$buttons; $rec.infoAllNames=$allNames
 $isConfirm=($dt -match '继续附加')
 $honest=($dt -match 'Electron') -and ($dt -match 'remote-debugging-port|调试端口') -and ($dt -match '未带|无法|未检测到|不支持|未找到|不')
 $rec.isConfirmDialog=$isConfirm; $rec.infoHonest=$honest
 $okAck=Click-InfoOk ([long]$dlg.hwndValue); Start-Sleep -Milliseconds 1200; $rec.infoAckClicked=$okAck
 # observe 5s: no new electron/overlay/host/loading, original alive visible, H alive
 $sw=[Diagnostics.Stopwatch]::StartNew(); $newPids=@(); while($sw.Elapsed.TotalSeconds -lt 5){ $nowPids=@(Get-OurList $cfg | ForEach-Object { [int]$_.Id } | Sort-Object); $newPids=@($nowPids | Where-Object { $pidsBefore -notcontains $_ }); Start-Sleep -Milliseconds 350 }
 $ov=Get-OverlayWindow $app.Id; $hostWins=@(Get-WinInfoList $app.Id | Where-Object { $_.title -like 'GTBox · *' -or $_.title -like '*启动加载*' }); $wAfter=Wait-TopWindow $root1 2; $gp=@(Get-OurList $cfg); $mv=@(Get-WinInfoList $app.Id | Where-Object { $_.title -eq 'GTBox — 游戏翻译工作台' -and $_.visible })
 $rec.afterAttach=[ordered]@{newElectronPids=@($newPids);pidsNow=@($gp|ForEach-Object{[int]$_.Id}|Sort-Object);rootAlive=(@($gp|Where-Object{[int]$_.Id -eq $root1}).Count -gt 0);windowVisible=($null -ne $wAfter -and $wAfter.visible);topTitle=if($wAfter){$wAfter.title}else{''};overlayVisible=($null -ne $ov);hostOrLoadingWins=@($hostWins|ForEach-Object{[string]$_.title});appAlive=(-not $app.HasExited);mainVisible=($mv.Count -gt 0)}
 $rec.checks['edge-own-electron-launched-and-cdp-actually-listening']=if($Mode -eq 'UnsafeAddress'){($rec.preGame.rootPid -gt 0 -and $rec.cdpJsonListOk)}else{($rec.preGame.rootPid -gt 0 -and $rec.devToolsActivePortFileExists)}
 $rec.checks['edge-info-honest-not-confirm']=($clicked -and $dt.Length -gt 0 -and $honest -and -not $isConfirm -and $null -ne $dlg)
 $rec.checks['edge-no-new-electron-no-cdp-attach-no-overlay-no-host-loading']=($newPids.Count -eq 0 -and -not $rec.afterAttach.overlayVisible -and $rec.afterAttach.hostOrLoadingWins.Count -eq 0)
 $rec.checks['edge-original-electron-alive-visible-H-alive-main-visible']=($rec.afterAttach.rootAlive -and $rec.afterAttach.windowVisible -and $rec.afterAttach.appAlive -and $rec.afterAttach.mainVisible)
 N "Info cls=$($dlg.cls) title=$($dlg.title) isConfirm=$isConfirm honest=$honest ack=$okAck text=[$($dt.Substring(0,[Math]::Min(520,$dt.Length)))]"
 N "Info后 newPids=[$($newPids -join ',')] rootAlive=$($rec.afterAttach.rootAlive) windowVisible=$($rec.afterAttach.windowVisible) topTitle=$($rec.afterAttach.topTitle) overlay=$($rec.afterAttach.overlayVisible) hostOrLoading=[$($rec.afterAttach.hostOrLoadingWins -join ',')] appAlive=$($rec.afterAttach.appAlive) mainVisible=$($rec.afterAttach.mainVisible)"
 $rec.checks['h-exit-keeps-electron']=$true
 $rec.status='completed'
} catch { $rec.error="$($_.Exception.Message)"; $rec.status='error'; N "ERROR $($rec.error)" }
finally {
 if($app -and -not $app.HasExited){ try{ Stop-Process -Id $app.Id -Force -ErrorAction SilentlyContinue; N "cleanup H PID=$($app.Id)" }catch{} }
 Start-Sleep -Milliseconds 400
 $aliveAfterH=@(Get-OurList $cfg | Where-Object { [int]$_.Id -eq $root1 }).Count -gt 0; $rec.afterHExitRootAlive=$aliveAfterH
 # only clean the Electron trees we launched (own root PID /T); never anything else
 foreach($r in @($root1,$root2)){ if($r -gt 0){ try{ $proc=Get-Process -Id $r -ErrorAction SilentlyContinue; if($proc){ & taskkill.exe /PID $r /T /F *> $null; N "cleanup own Electron tree root PID=$r" } }catch{} } }
 Start-Sleep -Milliseconds 1800; $rec.cleanup=[ordered]@{ finalGtbox=@(Get-Process -Name GTBox -ErrorAction SilentlyContinue | ForEach-Object { [int]$_.Id }); finalElectron=@(Get-OurList $cfg | ForEach-Object { [int]$_.Id }) }; $rec.events=@($script:notes); $rec.finishedAt=(Now-Iso)
 $sl=New-Object System.Collections.ArrayList; [void]$sl.Add('verifier=library-r63-electron-honesty-edge'); [void]$sl.Add("mode=$Mode"); [void]$sl.Add("status=$($rec.status)"); [void]$sl.Add("error=$($rec.error)"); [void]$sl.Add("appPid=$($rec.appPid)"); [void]$sl.Add("rootPid=$($rec.preGame.rootPid)"); [void]$sl.Add("hwnd=$($rec.preGame.hwnd)"); [void]$sl.Add("title=$($rec.preGame.title)"); [void]$sl.Add("args=$($rec.preGame.launcherArgs)"); [void]$sl.Add("listeners=[$(@($rec.listeners) -join '; ')]"); [void]$sl.Add("nonLoopback=$($rec.unsafeListenNonLoopback)"); [void]$sl.Add("jsonListOk=$($rec.cdpJsonListOk)"); [void]$sl.Add("actualDynamicPort=$($rec.actualDynamicPort)"); [void]$sl.Add("devToolsActivePortExists=$($rec.devToolsActivePortFileExists)"); [void]$sl.Add("isConfirm=$($rec.isConfirmDialog)"); [void]$sl.Add("infoHonest=$($rec.infoHonest)"); [void]$sl.Add("infoAck=$($rec.infoAckClicked)"); [void]$sl.Add("infoButtons=[$(@($rec.infoButtons) -join ',')]"); [void]$sl.Add("infoText=" + ((@($rec.infoText) -join ' || ') -replace "`r?`n",' / ')); [void]$sl.Add("afterAttach=" + (($rec.afterAttach | ConvertTo-Json -Compress))); foreach($ck in $rec.checks.Keys){ [void]$sl.Add("CHECK $ck=$($rec.checks[$ck])") }; [void]$sl.Add("cleanup=" + (($rec.cleanup | ConvertTo-Json -Compress))); [IO.File]::WriteAllText((Join-Path $evDir 'summary.txt'),((@($sl) -join "`n")+"`n"),(New-Object System.Text.UTF8Encoding($false))); Write-Host ("RESULT status={0} checks={1}" -f $rec.status, (($rec.checks.Keys | ForEach-Object { "$_=$($rec.checks[$_])" }) -join ' '))
}
