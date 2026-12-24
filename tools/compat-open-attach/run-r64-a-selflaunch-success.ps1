param(
 [string]$HostExe='H:\Game\Other\GTBox\GTBox.exe',
 [string]$OutRoot='H:\File\DeepSeek\gtbox-audit-20261224\r54-electron-h18765',
 [int]$Port=9444,
 [ValidateSet('EndGame','CloseToolbar')][string]$Action='EndGame'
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
$work=Join-Path $OutRoot ('work\Sunmeadow-r64-A-' + $Action); $evDir=Join-Path $OutRoot ('evidence\Sunmeadow-r64-A-' + $Action); $dataDir=Join-Path $work 'data'; $homeDir=Join-Path $work 'home'; $ud1=Join-Path $work 'userdata-ported'; $ud2=Join-Path $work 'userdata-noport'
if(Test-Path $work){ Remove-Item -LiteralPath $work -Recurse -Force }; if(Test-Path $evDir){ Remove-Item -LiteralPath $evDir -Recurse -Force }
foreach($d in @($dataDir,(Join-Path $dataDir 'backups'),(Join-Path $dataDir 'covers'),(Join-Path $dataDir 'games'),(Join-Path $dataDir 'logs'),(Join-Path $dataDir 'projects'),(Join-Path $dataDir 'save-backups'),(Join-Path $dataDir 'save-edits'),(Join-Path $dataDir 'tmp'),(Join-Path $homeDir 'AppData\Roaming'),(Join-Path $homeDir 'AppData\Local'),(Join-Path $homeDir 'Temp'),$ud1,$ud2,$evDir)){ [void](New-Item -ItemType Directory -Force -Path $d) }
$gameId=Get-GameId $cfg.exe
$settings=[ordered]@{ Version=1; SourceLang='ja'; TargetLang='zh-CN'; ProviderId='echo'; Concurrency=1; BatchOverride=1; TimeoutSeconds=10; AutoCoverOnLaunch=$false; AutoBackupBeforePatch=$false; UpdateAutoCheck=$false; UpdateFeedUrl=''; SettingsSchema=1; EmbedLaunchMode='follow'; EmbedFixedWidth=1280; EmbedFixedHeight=720; EmbedDesignAspect='auto'; EmbedAspect='fit'; EmbedAutoRelayout=$true; EmbedFixDpiScaling=$true; EmbedHideSystemCursor=$true; EmbedCalibrationOffsetX=0; EmbedCalibrationOffsetY=0; EmbedCalibrationScalePercent=100; HostOverlayGuideNeverShow=$true; HostOverlayAutoFade=$false; WindowWidth=1320; WindowHeight=840; AllowIl2CppAutoInstall=$false; InstallRuntimePlugin=$false; LastGameId=$gameId; LastHostGameId=$gameId; Providers=@([ordered]@{Id='echo';Enabled=$true;BaseUrl='';MaxCharsPerRequest=5000;RequestsPerSecond=100}) }
Save-Json (Join-Path $dataDir 'settings.json') $settings 12; Write-Utf8 (Join-Path $dataDir 'glossary.json') '[]'; Write-Utf8 (Join-Path $dataDir 'tags.json') '[]'
$entry=[ordered]@{ Id=$gameId; ExePath=$cfg.exe; RootDir=$cfg.gameRoot; EngineId='electron'; EngineName='Electron'; Title=$cfg.title; TitleTranslated=''; CoverPath=''; AddedAt=1797800000000; LastLaunchAt=0; Notes='compat R64-A Electron selflaunch success header/close toolbar'; Favorite=$false; Hidden=$false; RunInJapanese=$false; TagIds=@() }
Save-Json (Join-Path $dataDir 'library.json') @($entry) 12
$seedSrc='H:\File\DeepSeek\GTBox\tools\compat-electron-sunmeadow\seed-title-translations.project.json'
if(-not (Test-Path -LiteralPath $seedSrc)){ throw "seed project missing: $seedSrc" }
$seedDst=Join-Path $dataDir ("projects\" + $gameId + '.project.json')
Copy-Item -LiteralPath $seedSrc -Destination $seedDst -Force
Write-Host "已复制历史seed标题翻译项目到隔离data：$seedDst bytes=$((Get-Item -LiteralPath $seedDst).Length) gameId=$gameId"
$seedCheck=Get-Content -LiteralPath $seedDst -Raw -Encoding UTF8 | ConvertFrom-Json
$translatedNonEmpty=@($seedCheck.Segments | Where-Object { $_.Translated -and $_.Translated.Trim() }).Count
Write-Host "seed Segments=$(@($seedCheck.Segments).Count) TranslatedNonEmpty=$translatedNonEmpty seedGameId=$($seedCheck.GameId)"
$rec=[ordered]@{ verifier='library-r64-A-selflaunch-success'; action=$Action;; seedSegments=@($seedCheck.Segments).Count; seedTranslatedNonEmpty=$translatedNonEmpty; seedGameId=$seedCheck.GameId; seedDst=$seedDst; seedBytes=(Get-Item -LiteralPath $seedDst).Length; hostExe=$HostExe; gameExe=$cfg.exe; port=$Port; dataDir=$dataDir; startedAt=(Now-Iso); checks=[ordered]@{}; events=@() }
$script:notes=New-Object System.Collections.ArrayList; function N([string]$m){ $line=(Get-Date).ToString('HH:mm:ss.fff')+' '+$m; [void]$script:notes.Add($line); Write-Host $line }
$app=$null;$main=$null;$root1=0;$root2=0
try {
 $busy=@(Get-CimInstance Win32_Process | Where-Object {$_.Name -match '^(GTBox|Game|UTW_Gothic-Win64-Shipping|Sunmeadow Ranch)\.exe$'}); if($busy.Count -gt 0){ throw ('已有进程拒绝并发：'+(($busy|ForEach-Object{$_.Name+'#'+$_.ProcessId}) -join ',')) }
 $psiH=New-Object Diagnostics.ProcessStartInfo; $psiH.FileName=$HostExe; $psiH.WorkingDirectory=Split-Path -Parent $HostExe; $psiH.UseShellExecute=$false
 $psiH.EnvironmentVariables['GTBOX_DATA_DIR']=$dataDir; $psiH.EnvironmentVariables['GTBOX_NEW_OVERLAY_SKIP_GUIDE']='1'; $psiH.EnvironmentVariables['APPDATA']=(Join-Path $homeDir 'AppData\Roaming'); $psiH.EnvironmentVariables['LOCALAPPDATA']=(Join-Path $homeDir 'AppData\Local'); $psiH.EnvironmentVariables['TEMP']=(Join-Path $homeDir 'Temp'); $psiH.EnvironmentVariables['TMP']=(Join-Path $homeDir 'Temp'); $psiH.EnvironmentVariables['USERPROFILE']=$homeDir
 $app=[Diagnostics.Process]::Start($psiH); $script:appPid=$app.Id; $rec.appPid=$app.Id
 $swm=[Diagnostics.Stopwatch]::StartNew(); while($swm.Elapsed.TotalSeconds -lt 35 -and -not $main){ $main=Get-MainWindow $app.Id; if(-not $main){ Start-Sleep -Milliseconds 250 } }; if(-not $main){ throw '未等来H主窗' }; Start-Sleep -Milliseconds 1500; $rec.mainHwnd=$main.hwnd; N "H Debug PID=$($app.Id) main=$($main.hwnd)"
 # 1) NO prelaunch Electron: H selected Sunmeadow -> original 注入运行 (self-launch old path)
 $clicked=Invoke-UiaButton ([long]$main.hwndValue) '注入运行' 10; if(-not $clicked){ $clicked=Invoke-UiaButton ([long]$main.hwndValue) '注入运行…' 3 }; if(-not $clicked){ throw '未找到或未点中注入运行按钮' }; N "点击注入运行=$clicked"
 $sw=[Diagnostics.Stopwatch]::StartNew(); $rootProc=$null; $root1=0; $port=0; $ov=$null
 while($sw.Elapsed.TotalSeconds -lt 65){
  $cims=@(Get-CimInstance Win32_Process -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq 'Sunmeadow Ranch.exe' -and $_.CommandLine -match '--remote-debugging-port=(\d+)' -and $_.ExecutablePath -and ($_.ExecutablePath.StartsWith($cfg.gameRoot.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)) })
  if($cims.Count -gt 0 -and -not $rootProc){ $rootProc=@($cims | Sort-Object CreationDate | Select-Object -First 1)[0]; if($rootProc.CommandLine -match '--remote-debugging-port=(\d+)'){ $port=[int]$Matches[1] }; $root1=[int]$rootProc.ProcessId; N "H已自启Electron root PID=$root1 port=$port cmd=$($rootProc.CommandLine)"; break }
  Start-Sleep -Milliseconds 200
 }
 if(-not $rootProc -or $port -le 0){ throw 'H注入运行后未发现带--remote-debugging-port的自有Sunmeadow进程' }
 $swg=[Diagnostics.Stopwatch]::StartNew(); $w1=$null; while($swg.Elapsed.TotalSeconds -lt 45){ $w1=Wait-TopWindow $root1 1; if($w1){ break }; Start-Sleep -Milliseconds 250 }
 if(-not $w1){ throw 'H自启Electron未出现可见窗口' }; Start-Sleep -Milliseconds 900
 $pidsBefore=@(Get-OurList $cfg | ForEach-Object { [int]$_.Id } | Sort-Object); $rec.pidsBefore=@($pidsBefore); $rec.preGame=[ordered]@{ rootPid=$root1; port=$port; hwnd=$w1.hwnd; title=$w1.title; rect=@($w1.rect); commandLine=[string]$rootProc.CommandLine }; N "自启Electron窗口 hwnd=$($w1.hwnd) title='$($w1.title)' rect=$($w1.rect -join ',') pids=[$($pidsBefore -join ',')]"
 # 2) wait overlay, expand compact toolbar, capture UIA names
 $swo=[Diagnostics.Stopwatch]::StartNew(); while($swo.Elapsed.TotalSeconds -lt 25){ $ov=Get-OverlayWindow $app.Id; if($ov){ break }; Start-Sleep -Milliseconds 250 }
 if(-not $ov){ throw '自启后未出现Electron overlay' }
 if($ov.rect[2] -le 150){ [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr][long]$ov.hwndValue); Start-Sleep -Milliseconds 220; [CompatTriage.WinProbe]::RealClick([int]($ov.rect[0]+$ov.rect[2]/2),[int]($ov.rect[1]+$ov.rect[3]/2)); Start-Sleep -Milliseconds 900 }
 [void](Click-OverlayNamed54 $app.Id '^运行$'); Start-Sleep -Milliseconds 750; $ov2=Get-OverlayWindow $app.Id; $els=@(if($ov2){ Get-UiaElements ([long]$ov2.hwndValue) }); Save-Json (Join-Path $evDir 'uia-overlay-open.json') $els; $names=@($els | Where-Object { $_.name -and -not $_.offscreen } | ForEach-Object { [string]$_.name }); $rec.overlayNames=$names; $rec.overlayGtVisible=($null -ne $ov2); $rec.overlayGtRect=if($ov2){@($ov2.rect)}else{@()}
 N "overlay可见=$($null -ne $ov2) 名字含结束游戏=$($names -contains '结束游戏') 含关闭工具栏=$($names -contains '关闭工具栏') 含断开附加=$($names -contains '断开附加') 翻译动作=$(@($names | Where-Object {$_ -match '运行时翻译|运行时统计|结束游戏|关闭工具栏|断开附加'}) -join ' | ')"
 $rec.checks['oldpath-overlay-has-endgame-close-toolbar-not-disconnect']=($null -ne $ov2 -and ($names -contains '结束游戏') -and ($names -contains '关闭工具栏') -and -not ($names -contains '断开附加'))
 $rec.checks['oldpath-overlay-runtime-translation-on-and-stats']=(@($names | Where-Object {$_ -match '运行时翻译：开'}).Count -ge 1 -and @($names | Where-Object {$_ -match '运行时统计'}).Count -ge 1)
 # 3) real read-only CDP probe: wait for seed dict + installed + enabled + hits>0
 $cdpRaw=''; $cdpObj=$null; $swc0=[Diagnostics.Stopwatch]::StartNew()
 while($swc0.Elapsed.TotalSeconds -lt 16){ $cdpRaw=Cdp-Eval54 $port $exprCdp 400; try{ $cdpObj=$cdpRaw | ConvertFrom-Json }catch{ $cdpObj=$null }; if($cdpObj -and $cdpObj.installed -eq $true -and $cdpObj.dictSize -gt 0 -and $cdpObj.hits -gt 0){ break }; Start-Sleep -Milliseconds 600 }
 $rec.cdpAfterInject=$cdpRaw; $rec.cdpAfterInjectParsed=$cdpObj
 $rec.checks['oldpath-H-selflaunched-electron-with-debug-port']=($clicked -and $root1 -gt 0 -and $port -gt 0 -and ([string]$rootProc.CommandLine -match '--remote-debugging-port='))
 $rec.checks['oldpath-CDP-seed-dict-nonempty-installed-enabled-hits-gt0']=($cdpObj -and $cdpObj.hasGtbox -eq 'object' -and $cdpObj.installed -eq $true -and $cdpObj.enabled -eq $true -and $cdpObj.dictSize -gt 0 -and $cdpObj.hits -gt 0)
 N "CDP注入后: $cdpRaw (port=$port)"
 # 4) read host logs & save
 Start-Sleep -Milliseconds 500; $lf=Get-ChildItem (Join-Path $dataDir 'logs') -Filter 'gtbox-*.log' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1; if($lf){ $lines=@(Get-Content $lf.FullName -Encoding UTF8 | ForEach-Object { [string]$_ }); Copy-Item $lf.FullName (Join-Path $evDir 'host.log') -Force; $rec.hostLogFull=@($lines | Select-Object -Last 80); $rec.hostLogKey=@($lines | Where-Object {$_ -match '注入运行|启动游戏|调试端口|已附加|注入完成|已启动|自启|结束游戏|关闭工具栏|断开|失败'} | Select-Object -Last 20); N ("主日志key: "+((@($rec.hostLogKey) | Select-Object -Last 10) -join ' || ')) }
 $rec.checks['oldpath-hostlog-selflaunch-attach-or-inject']=(@($rec.hostLogKey | Where-Object { $_ -match '已附加|已启动|注入完成|调试端口|注入运行' }).Count -ge 1)
 N "隔离home顶层目录(证实Electron用户数据重定向audit临时): " + ((@(Get-ChildItem $homeDir -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.Name })) -join ', ') + " | Roaming=" + ((@(Get-ChildItem (Join-Path $homeDir 'AppData\Roaming') -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.Name })) -join ', ') + " | Local=" + ((@(Get-ChildItem (Join-Path $homeDir 'AppData\Local') -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.Name })) -join ', ')
 $rec.isolatedHomeRoaming=@(Get-ChildItem (Join-Path $homeDir 'AppData\Roaming') -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.Name }); $rec.isolatedHomeLocal=@(Get-ChildItem (Join-Path $homeDir 'AppData\Local') -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.Name })
 try{ $rec.isolatedHomeRoaming=[IO.Directory]::GetDirectories((Join-Path $homeDir 'AppData\Roaming')) | ForEach-Object { [IO.Path]::GetFileName($_) }; $rec.isolatedHomeLocal=[IO.Directory]::GetDirectories((Join-Path $homeDir 'AppData\Local')) | ForEach-Object { [IO.Path]::GetFileName($_) }; $rec.isolatedHomeRoot=[IO.Directory]::GetDirectories($homeDir) | ForEach-Object { [IO.Path]::GetFileName($_) } }catch{}
 # 4b) real click overlay 日志 tab to capture controller log (已附加/注入完成词典条数), then back to 运行 tab
 $ovLog=Get-OverlayWindow $app.Id; $logClicked=$false; $namesLog=@()
 if($ovLog){ $logClicked=Click-OverlayNamed54 $app.Id '^日志$'; Start-Sleep -Milliseconds 700; $ovLog=Get-OverlayWindow $app.Id; if($ovLog){ $elsLog=@(Get-UiaElements ([long]$ovLog.hwndValue)); Save-Json (Join-Path $evDir 'uia-overlay-log.json') $elsLog; $namesLog=@($elsLog | Where-Object { $_.name -and -not $_.offscreen } | ForEach-Object { [string]$_.name }) } }
 $rec.overlayLogClicked=$logClicked; $rec.overlayLogText=@($namesLog | Where-Object { $_ -match '已附加|注入|词典|端口|启动|连接|CDP|已显式|失败|等待' } | Select-Object -First 20)
 $rec.checks['oldpath-overlay-log-shows-attach-or-inject-dict']=(@($rec.overlayLogText | Where-Object { $_ -match '已附加|注入完成|词典|已显式附加|等待调试端口' }).Count -ge 1)
 N "overlay日志tab clicked=$logClicked | " + ((@($rec.overlayLogText) | Select-Object -First 8) -join ' || ')
 $runTabClicked=$false; if($ovLog){ $runTabClicked=Click-OverlayNamed54 $app.Id '^运行$'; Start-Sleep -Milliseconds 550; $ovBack=Get-OverlayWindow $app.Id; if($ovBack){ $els=@(Get-UiaElements ([long]$ovBack.hwndValue)) } }
 $rec.overlayRunTabBackClicked=$runTabClicked; N "overlay切回运行tab=$runTabClicked"

 # 5) real overlay action
 if($Action -eq 'EndGame'){
  $ovA=Get-OverlayWindow $app.Id; $hit=@($els | Where-Object { $_.name -eq '结束游戏' -and -not $_.offscreen } | Select-Object -First 1); if($hit.Count -eq 0){ $els=@(Get-UiaElements ([long]$ovA.hwndValue)); $hit=@($els | Where-Object { $_.name -eq '结束游戏' -and -not $_.offscreen } | Select-Object -First 1) }
  if($hit.Count -eq 0){ throw 'overlay未找到结束游戏' }; [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr][long]$ovA.hwndValue); Start-Sleep -Milliseconds 180; [CompatTriage.WinProbe]::RealClick([int]($hit[0].left+$hit[0].width/2),[int]($hit[0].top+$hit[0].height/2)); N "点击overlay结束游戏=True"
  $dlgE=Find-Dialog $app.Id ([long]$main.hwndValue) 6; $rec.endConfirmText=''; $rec.endConfirmButtons=@(); $endAck=$false
  if($dlgE){ $deE=@(Get-UiaElements ([long]$dlgE.hwndValue)); $rec.endConfirmText=(@($deE | Where-Object { $_.name } | ForEach-Object { [string]$_.name }) -join ' || '); $rec.endConfirmButtons=@($deE | Where-Object { $_.type -match 'Button' -and $_.name } | ForEach-Object { [string]$_.name } | Select-Object -Unique); if(Invoke-UiaButton ([long]$dlgE.hwndValue) '是(Y)' 2){$endAck=$true}elseif(Invoke-UiaButton ([long]$dlgE.hwndValue) '是' 1){$endAck=$true}elseif(Invoke-UiaButton ([long]$dlgE.hwndValue) '确定' 2){$endAck=$true}; N "结束游戏确认 cls=$($dlgE.cls) buttons=[$($rec.endConfirmButtons -join ',')] ack=$endAck text=[$($rec.endConfirmText.Substring(0,[Math]::Min(280,$rec.endConfirmText.Length)))]" }
  $swe=[Diagnostics.Stopwatch]::StartNew(); while($swe.Elapsed.TotalSeconds -lt 20 -and @(Get-OurList $cfg).Count -gt 0){ Start-Sleep -Milliseconds 100 }; $goneMs=[int]$swe.ElapsedMilliseconds; Start-Sleep -Milliseconds 700
  $gp=@(Get-OurList $cfg); $mv=@(Get-WinInfoList $app.Id | Where-Object { $_.title -eq 'GTBox — 游戏翻译工作台' -and $_.visible }); $ovGone=(Get-OverlayWindow $app.Id)-eq $null; $rec.endgame=[ordered]@{ confirmShown=($null -ne $dlgE); confirmAck=$endAck; allOwnElectronGoneMs=$goneMs; residualPids=@($gp | ForEach-Object { [int]$_.Id }); appAlive=(-not $app.HasExited); mainVisible=($mv.Count -gt 0); overlayGone=$ovGone }
  $rec.checks['oldpath-endgame-confirm-and-own-electron-tree-all-gone']=($endAck -and $gp.Count -eq 0 -and $goneMs -ge 0)
  $rec.checks['oldpath-endgame-H-alive-main-visible']=((-not $app.HasExited) -and $mv.Count -gt 0)
  N "结束游戏后 allOwnElectronGoneMs=$goneMs residualPids=[$(@($gp|ForEach-Object{[int]$_.Id}) -join ',')] appAlive=$(-not $app.HasExited) mainVisible=$($mv.Count -gt 0) overlayGone=$ovGone"
 } else {
  $ovA=Get-OverlayWindow $app.Id; $hit=@($els | Where-Object { $_.name -eq '关闭工具栏' -and -not $_.offscreen } | Select-Object -First 1); if($hit.Count -eq 0){ $els=@(Get-UiaElements ([long]$ovA.hwndValue)); $hit=@($els | Where-Object { $_.name -eq '关闭工具栏' -and -not $_.offscreen } | Select-Object -First 1) }
  if($hit.Count -eq 0){ throw 'overlay未找到关闭工具栏' }; [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr][long]$ovA.hwndValue); Start-Sleep -Milliseconds 180; [CompatTriage.WinProbe]::RealClick([int]($hit[0].left+$hit[0].width/2),[int]($hit[0].top+$hit[0].height/2)); N "点击overlay关闭工具栏=True"
  $dlgC=Find-Dialog $app.Id ([long]$main.hwndValue) 6; $rec.closeConfirmText=''; $rec.closeConfirmButtons=@(); $closeAck=$false
  if($dlgC){ $deC=@(Get-UiaElements ([long]$dlgC.hwndValue)); $rec.closeConfirmText=(@($deC | Where-Object { $_.name } | ForEach-Object { [string]$_.name }) -join ' || '); $rec.closeConfirmButtons=@($deC | Where-Object { $_.type -match 'Button' -and $_.name } | ForEach-Object { [string]$_.name } | Select-Object -Unique); if(Invoke-UiaButton ([long]$dlgC.hwndValue) '是(Y)' 2){$closeAck=$true}elseif(Invoke-UiaButton ([long]$dlgC.hwndValue) '是' 1){$closeAck=$true}elseif(Invoke-UiaButton ([long]$dlgC.hwndValue) '确定' 2){$closeAck=$true}; N "关闭工具栏确认 cls=$($dlgC.cls) buttons=[$($rec.closeConfirmButtons -join ',')] ack=$closeAck text=[$($rec.closeConfirmText.Substring(0,[Math]::Min(320,$rec.closeConfirmText.Length)))]" }
  $swct=[Diagnostics.Stopwatch]::StartNew(); while($swct.Elapsed.TotalSeconds -lt 10 -and (Get-OverlayWindow $app.Id)){ Start-Sleep -Milliseconds 100 }; $ovGoneMs=[int]$swct.ElapsedMilliseconds; Start-Sleep -Milliseconds 900
  $gp=@(Get-OurList $cfg); $rootAlive=@($gp | Where-Object { [int]$_.Id -eq $root1 }).Count -gt 0; $wAfter=Wait-TopWindow $root1 2; $mv=@(Get-WinInfoList $app.Id | Where-Object { $_.title -eq 'GTBox — 游戏翻译工作台' -and $_.visible }); $ovGone=(Get-OverlayWindow $app.Id)-eq $null
  $rec.closetoolbar=[ordered]@{ confirmShown=($null -ne $dlgC); confirmAck=$closeAck; overlayGoneMs=$ovGoneMs; overlayGone=$ovGone; pidsAfter=@($gp | ForEach-Object { [int]$_.Id } | Sort-Object); rootAlive=$rootAlive; windowVisible=($null -ne $wAfter -and $wAfter.visible); appAlive=(-not $app.HasExited); mainVisible=($mv.Count -gt 0) }
  $rec.checks['oldpath-close-toolbar-confirm-overlay-gone-electron-remains-alive']=($closeAck -and $ovGone -and $rootAlive -and $wAfter -and $wAfter.visible -and $gp.Count -gt 0)
  $rec.checks['oldpath-close-toolbar-H-alive-main-visible']=((-not $app.HasExited) -and $mv.Count -gt 0)
  N "关闭工具栏后 overlayGoneMs=$ovGoneMs overlayGone=$ovGone pids=[$(@($gp|ForEach-Object{[int]$_.Id}) -join ',')] rootAlive=$rootAlive windowVisible=$($null -ne $wAfter -and $wAfter.visible) appAlive=$(-not $app.HasExited) mainVisible=$($mv.Count -gt 0)"
 }
 $rec.status='completed'
} catch { $rec.error="$($_.Exception.Message)"; $rec.status='error'; N "ERROR $($rec.error)" }
finally {
 if($app -and -not $app.HasExited){ try{ Stop-Process -Id $app.Id -Force -ErrorAction SilentlyContinue; N "cleanup H PID=$($app.Id)" }catch{} }
 Start-Sleep -Milliseconds 400
 $aliveAfterH=@(Get-OurList $cfg | Where-Object { [int]$_.Id -eq $root1 }).Count -gt 0; $rec.afterHExitRootAlive=$aliveAfterH
 # only clean the Electron trees we launched (own root PID /T); never anything else
 foreach($r in @($root1,$root2)){ if($r -gt 0){ try{ $proc=Get-Process -Id $r -ErrorAction SilentlyContinue; if($proc){ & taskkill.exe /PID $r /T /F *> $null; N "cleanup own Electron tree root PID=$r" } }catch{} } }
 Start-Sleep -Milliseconds 1800; $rec.cleanup=[ordered]@{ finalGtbox=@(Get-Process -Name GTBox -ErrorAction SilentlyContinue | ForEach-Object { [int]$_.Id }); finalElectron=@(Get-OurList $cfg | ForEach-Object { [int]$_.Id }) }; $rec.events=@($script:notes); $rec.finishedAt=(Now-Iso)
 Save-Json (Join-Path $evDir 'summary.json') $rec 20; Write-Host ("RESULT status={0} checks={1}" -f $rec.status, (($rec.checks.Keys | ForEach-Object { "$_=$($rec.checks[$_])" }) -join ' '))
}
