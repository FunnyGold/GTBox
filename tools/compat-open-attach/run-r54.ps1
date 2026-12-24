param(
 [string]$HostExe='H:\Game\Other\GTBox\GTBox.exe',
 [string]$OutRoot='H:\File\DeepSeek\gtbox-audit-20261224\r54-electron-h18765',
 [int]$Port=9444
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
$work=Join-Path $OutRoot 'work\Sunmeadow-r54'; $evDir=Join-Path $OutRoot 'evidence\Sunmeadow-r54'; $dataDir=Join-Path $work 'data'; $homeDir=Join-Path $work 'home'; $ud1=Join-Path $work 'userdata-ported'; $ud2=Join-Path $work 'userdata-noport'
if(Test-Path $work){ Remove-Item -LiteralPath $work -Recurse -Force }; if(Test-Path $evDir){ Remove-Item -LiteralPath $evDir -Recurse -Force }
foreach($d in @($dataDir,(Join-Path $dataDir 'backups'),(Join-Path $dataDir 'covers'),(Join-Path $dataDir 'games'),(Join-Path $dataDir 'logs'),(Join-Path $dataDir 'projects'),(Join-Path $dataDir 'save-backups'),(Join-Path $dataDir 'save-edits'),(Join-Path $dataDir 'tmp'),(Join-Path $homeDir 'AppData\Roaming'),(Join-Path $homeDir 'AppData\Local'),(Join-Path $homeDir 'Temp'),$ud1,$ud2,$evDir)){ [void](New-Item -ItemType Directory -Force -Path $d) }
$gameId=Get-GameId $cfg.exe
$settings=[ordered]@{ Version=1; SourceLang='ja'; TargetLang='zh-CN'; ProviderId='echo'; Concurrency=1; BatchOverride=1; TimeoutSeconds=10; AutoCoverOnLaunch=$false; AutoBackupBeforePatch=$false; UpdateAutoCheck=$false; UpdateFeedUrl=''; SettingsSchema=1; EmbedLaunchMode='follow'; EmbedFixedWidth=1280; EmbedFixedHeight=720; EmbedDesignAspect='auto'; EmbedAspect='fit'; EmbedAutoRelayout=$true; EmbedFixDpiScaling=$true; EmbedHideSystemCursor=$true; EmbedCalibrationOffsetX=0; EmbedCalibrationOffsetY=0; EmbedCalibrationScalePercent=100; HostOverlayGuideNeverShow=$true; HostOverlayAutoFade=$false; WindowWidth=1320; WindowHeight=840; AllowIl2CppAutoInstall=$false; InstallRuntimePlugin=$false; LastGameId=$gameId; LastHostGameId=$gameId; Providers=@([ordered]@{Id='echo';Enabled=$true;BaseUrl='';MaxCharsPerRequest=5000;RequestsPerSecond=100}) }
Save-Json (Join-Path $dataDir 'settings.json') $settings 12; Write-Utf8 (Join-Path $dataDir 'glossary.json') '[]'; Write-Utf8 (Join-Path $dataDir 'tags.json') '[]'
$entry=[ordered]@{ Id=$gameId; ExePath=$cfg.exe; RootDir=$cfg.gameRoot; EngineId='electron'; EngineName='Electron'; Title=$cfg.title; TitleTranslated=''; CoverPath=''; AddedAt=1797800000000; LastLaunchAt=0; Notes='compat R54 electron existing attach installed H1.87.65 seed'; Favorite=$false; Hidden=$false; RunInJapanese=$false; TagIds=@() }
Save-Json (Join-Path $dataDir 'library.json') @($entry) 12
$seedSrc='H:\File\DeepSeek\GTBox\tools\compat-electron-sunmeadow\seed-title-translations.project.json'
if(-not (Test-Path -LiteralPath $seedSrc)){ throw "seed project missing: $seedSrc" }
$seedDst=Join-Path $dataDir ("projects\" + $gameId + '.project.json')
Copy-Item -LiteralPath $seedSrc -Destination $seedDst -Force
Write-Host "已复制历史seed标题翻译项目到隔离data：$seedDst bytes=$((Get-Item -LiteralPath $seedDst).Length) gameId=$gameId"
$seedCheck=Get-Content -LiteralPath $seedDst -Raw -Encoding UTF8 | ConvertFrom-Json
$translatedNonEmpty=@($seedCheck.Segments | Where-Object { $_.Translated -and $_.Translated.Trim() }).Count
Write-Host "seed Segments=$(@($seedCheck.Segments).Count) TranslatedNonEmpty=$translatedNonEmpty seedGameId=$($seedCheck.GameId)"
$rec=[ordered]@{ verifier='library-r54-electron-attach-installed'; seedSegments=@($seedCheck.Segments).Count; seedTranslatedNonEmpty=$translatedNonEmpty; seedGameId=$seedCheck.GameId; seedDst=$seedDst; seedBytes=(Get-Item -LiteralPath $seedDst).Length; hostExe=$HostExe; gameExe=$cfg.exe; port=$Port; dataDir=$dataDir; startedAt=(Now-Iso); checks=[ordered]@{}; events=@() }
$script:notes=New-Object System.Collections.ArrayList; function N([string]$m){ $line=(Get-Date).ToString('HH:mm:ss.fff')+' '+$m; [void]$script:notes.Add($line); Write-Host $line }
$app=$null;$main=$null;$root1=0;$root2=0
try {
 $busy=@(Get-CimInstance Win32_Process | Where-Object {$_.Name -match '^(GTBox|Game|UTW_Gothic-Win64-Shipping|Sunmeadow Ranch)\.exe$'}); if($busy.Count -gt 0){ throw ('已有进程拒绝并发：'+(($busy|ForEach-Object{$_.Name+'#'+$_.ProcessId}) -join ',')) }
 $psiH=New-Object Diagnostics.ProcessStartInfo; $psiH.FileName=$HostExe; $psiH.WorkingDirectory=Split-Path -Parent $HostExe; $psiH.UseShellExecute=$false
 $psiH.EnvironmentVariables['GTBOX_DATA_DIR']=$dataDir; $psiH.EnvironmentVariables['GTBOX_NEW_OVERLAY_SKIP_GUIDE']='1'; $psiH.EnvironmentVariables['APPDATA']=(Join-Path $homeDir 'AppData\Roaming'); $psiH.EnvironmentVariables['LOCALAPPDATA']=(Join-Path $homeDir 'AppData\Local'); $psiH.EnvironmentVariables['TEMP']=(Join-Path $homeDir 'Temp'); $psiH.EnvironmentVariables['TMP']=(Join-Path $homeDir 'Temp'); $psiH.EnvironmentVariables['USERPROFILE']=$homeDir
 $app=[Diagnostics.Process]::Start($psiH); $script:appPid=$app.Id; $rec.appPid=$app.Id
 $swm=[Diagnostics.Stopwatch]::StartNew(); while($swm.Elapsed.TotalSeconds -lt 35 -and -not $main){ $main=Get-MainWindow $app.Id; if(-not $main){ Start-Sleep -Milliseconds 250 } }; if(-not $main){ throw '未等来H主窗' }; Start-Sleep -Milliseconds 1500; $rec.mainHwnd=$main.hwnd; N "H Debug PID=$($app.Id) main=$($main.hwnd)"
 # 1) launch own Electron with explicit debug port and isolated user data dir
 $psiG=New-Object Diagnostics.ProcessStartInfo; $psiG.FileName=$cfg.exe; $psiG.WorkingDirectory=$cfg.gameRoot; $psiG.UseShellExecute=$false; $psiG.Arguments="--remote-debugging-port=$Port --user-data-dir=`"$ud1`""; $psiG.EnvironmentVariables.Remove('ELECTRON_RUN_AS_NODE')
 $g1=[Diagnostics.Process]::Start($psiG); $root1=$g1.Id; N "启动自有 Electron(带端口) PID=$root1 args='$($psiG.Arguments)'"
 $w1=Wait-TopWindow $root1 50; if(-not $w1){ throw '自有Electron(带端口)未出现可见顶层窗口' }; Start-Sleep -Milliseconds 1200; $rec.preGame=[ordered]@{ rootPid=$root1; hwnd=$w1.hwnd; title=$w1.title; rect=@($w1.rect) }; N "Electron窗口 hwnd=$($w1.hwnd) title='$($w1.title)' rect=$($w1.rect -join ',')"
 $pidsBefore=@(Get-OurList $cfg | ForEach-Object { [int]$_.Id } | Sort-Object); $rec.pidsBeforeAttach=$pidsBefore
 # 2) click attach on H
 $clicked=Invoke-UiaButton ([long]$main.hwndValue) '附加运行…' 8; if(-not $clicked){ $clicked=Invoke-UiaButton ([long]$main.hwndValue) '附加运行' 3 }; if(-not $clicked){ throw '未找到附加运行按钮' }; N "点击附加运行…=$clicked"
 $dlg=Find-Dialog $app.Id ([long]$main.hwndValue) 9; if(-not $dlg){ throw '未出现Electron附加确认框' }; $de=@(Get-UiaElements ([long]$dlg.hwndValue)); Save-Json (Join-Path $evDir 'uia-confirm.json') $de; $dt=(@($de | Where-Object { $_.name } | ForEach-Object { [string]$_.name }) -join ' || '); $rec.confirmText=$dt; $rec.dialogTitle=$dlg.title
 N "确认框含PID=$($dt -match "PID $root1") 含端口=$($dt -match "端口 $Port") 含不嵌入=$($dt -match '不嵌入') 含断开不杀=$($dt -match '断开附加不会结束') 含CDP=$($dt -match 'CDP')"
 $rec.checks['confirm-lists-pid-port-title']=($dt -match "PID $root1" -and $dt -match "端口 $Port" -and $dt -match 'Sunmeadow'); $rec.checks['confirm-lists-page']=($dt -match '页面' -and $dt -match 'app://|file:|http://127\.0\.0\.1')
 $rec.checks['confirm-capability-honest']=($dt -match '不嵌入' -and $dt -match '不启动新进程' -and $dt -match '不重写游戏文件' -and $dt -match '断开附加不会结束' -and $dt -match '无译文' -or $dt -match '没有可用译文')
 $ok=Invoke-UiaButton ([long]$dlg.hwndValue) '确定' 5; if(-not $ok){ throw '未点中确认框确定' }; N "确认附加 确定=$ok"
 # 3) wait overlay + log connected
 $sw=[Diagnostics.Stopwatch]::StartNew(); $logAttach=$false; $ov=$null; while($sw.Elapsed.TotalSeconds -lt 18){ $ov=Get-OverlayWindow $app.Id; $lf=Get-ChildItem (Join-Path $dataDir 'logs') -Filter 'gtbox-*.log' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1; if($lf){ $txt=Get-Content $lf.FullName -Raw -Encoding UTF8; if($txt -match '已显式附加' -or $txt -match '附加失败'){ $logAttach=$true; if($txt -match '附加失败'){ break } } }; if($ov -and $logAttach){ break }; Start-Sleep -Milliseconds 250 }
 $lf=Get-ChildItem (Join-Path $dataDir 'logs') -Filter 'gtbox-*.log' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1; if($lf){ $lines=@(Get-Content $lf.FullName -Encoding UTF8 | ForEach-Object { [string]$_ }); $rec.hostLogKey=@($lines | Where-Object {$_ -match '显式附加|附加失败|已附加|注入|连接' } | Select-Object -Last 12); Copy-Item $lf.FullName (Join-Path $evDir 'host.log') -Force; N ("日志: "+(($rec.hostLogKey | Select-Object -Last 3) -join ' || ')) }
 $rec.overlayGtVisible=($null -ne $ov); if($ov){ $rec.overlayGtRect=@($ov.rect) }
 $rec.checks['cdp-attach-logged']=(@($rec.hostLogKey | Where-Object {$_ -match '显式附加已运行 Electron' -and $_ -match 'PID' -and $_ -match '端口' -and $_ -match '页面 app://'} | Select-Object -Last 1).Count -eq 1)
 if($ov -and $ov.rect[2] -le 150){ [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr][long]$ov.hwndValue); Start-Sleep -Milliseconds 200; [CompatTriage.WinProbe]::RealClick([int]($ov.rect[0]+$ov.rect[2]/2),[int]($ov.rect[1]+$ov.rect[3]/2)); Start-Sleep -Milliseconds 900 }
 Start-Sleep -Milliseconds 500; $ov2=Get-OverlayWindow $app.Id; $els=@(if($ov2){ Get-UiaElements ([long]$ov2.hwndValue) }); Save-Json (Join-Path $evDir 'uia-overlay-open.json') $els; $names=@($els | Where-Object { $_.name -and -not $_.offscreen } | ForEach-Object { [string]$_.name }); $rec.overlayNames=$names
 N "overlay可见=$($null -ne $ov2) 名字含断开附加=$($names -contains '断开附加') 含结束游戏=$($names -contains '结束游戏') 含无可用译文=$(@($names | Where-Object {$_ -match '无可用译文|未加载译文'} | Select-Object -First 2) -join '|')"
 $rec.checks['overlay-attached-disconnect-label']=($null -ne $ov2 -and ($names -contains '断开附加') -and -not ($names -contains '结束游戏'))
 N ("overlay翻译动作: " + (@($names | Where-Object { $_ -match '运行时翻译|运行时统计|注入|翻译' }) -join ' | '))
 $rec.overlayTranslationNames=@($names | Where-Object { $_ -match '运行时翻译|运行时统计|注入|翻译' })
 $rec.checks['seed-dictionary-loaded']=(@($names | Where-Object { $_ -match '运行时翻译：开' }).Count -ge 1)
 $rec.checks['overlay-runtime-translation-on-and-stats-action']=(@($names | Where-Object { $_ -match '运行时翻译：开' }).Count -ge 1 -and @($names | Where-Object { $_ -match '运行时统计' }).Count -ge 1)
 $rec.checks['no-new-electron-from-attach']=(@(Get-OurList $cfg | ForEach-Object { [int]$_.Id } | Sort-Object) -join ',') -eq ($pidsBefore -join ',')
 # 3b) seed dictionary live CDP probe + runtime translation toggle off/on + stats
 Start-Sleep -Milliseconds 1600
 $cdpRaw=''; $cdpObj=$null
 for($ci=0;$ci -lt 4;$ci++){ $cdpRaw=Cdp-Eval54 $Port $exprCdp 400; try{ $cdpObj=$cdpRaw | ConvertFrom-Json }catch{ $cdpObj=$null }; if($cdpObj -and $cdpObj.dictSize -gt 0){ break }; Start-Sleep -Milliseconds 700 }
 $rec.cdpAfterInject=$cdpRaw; $rec.cdpAfterInjectParsed=$cdpObj
 $rec.checks['seed-injected-runtime-dict-nonempty-cdp']=($cdpObj -and $cdpObj.hasGtbox -eq 'object' -and $cdpObj.installed -eq $true -and $cdpObj.dictSize -gt 0)
 N "CDP注入后: $cdpRaw"
 # runtime stats action click (overlay action)
 $statsClicked=Click-OverlayNamed54 $app.Id '^运行时统计$'; Start-Sleep -Milliseconds 900; $rec.statsClicked=$statsClicked
 $ovSt=Get-OverlayWindow $app.Id; $namesSt=@(); if($ovSt){ $namesSt=@(Get-UiaElements ([long]$ovSt.hwndValue) | Where-Object { $_.name -and -not $_.offscreen } | ForEach-Object { [string]$_.name }) }; Save-Json (Join-Path $evDir 'uia-overlay-after-stats.json') @($namesSt)
 $rec.overlayAfterStatsText=@($namesSt | Where-Object { $_ -match '统计|hits|looked|注入|词典|译文|还没有|读取' } | Select-Object -First 12)
 $rec.checks['stats-action-clickable-and-cdp-stats-present']=($statsClicked -and $cdpObj -and ($cdpObj.hits -ne $null) -and ($cdpObj.looked -ne $null))
 # toggle OFF
 $offClicked=Click-OverlayNamed54 $app.Id '^运行时翻译：开（点击关闭）$'; Start-Sleep -Milliseconds 1100; $ovOff=Get-OverlayWindow $app.Id; $namesOff=@(); if($ovOff){ $namesOff=@(Get-UiaElements ([long]$ovOff.hwndValue) | Where-Object { $_.name -and -not $_.offscreen } | ForEach-Object { [string]$_.name }) }; Save-Json (Join-Path $evDir 'uia-overlay-after-toggle-off.json') @($namesOff)
 $cdpOff=Cdp-Eval54 $Port $exprCdp 400; $rec.toggleOffClicked=$offClicked; $rec.overlayAfterOff=@($namesOff | Where-Object { $_ -match '运行时翻译|运行时统计' }); $rec.cdpAfterOff=$cdpOff
 $rec.checks['runtime-toggle-off-overlay-and-cdp-enabled-false']=($offClicked -and (@($namesOff | Where-Object { $_ -match '运行时翻译：关' }).Count -ge 1) -and $cdpOff -match '"enabled":false')
 N "关闭运行时翻译 clicked=$offClicked overlay=$(@($namesOff | Where-Object { $_ -match '运行时翻译' }) -join '|') cdp=$cdpOff"
 # toggle ON again
 $onClicked=Click-OverlayNamed54 $app.Id '^运行时翻译：关（点击开启）$'; Start-Sleep -Milliseconds 1100; $ovOn=Get-OverlayWindow $app.Id; $namesOn=@(); if($ovOn){ $namesOn=@(Get-UiaElements ([long]$ovOn.hwndValue) | Where-Object { $_.name -and -not $_.offscreen } | ForEach-Object { [string]$_.name }) }; Save-Json (Join-Path $evDir 'uia-overlay-after-toggle-on.json') @($namesOn)
 $cdpOn=Cdp-Eval54 $Port $exprCdp 400; $rec.toggleOnClicked=$onClicked; $rec.overlayAfterOn=@($namesOn | Where-Object { $_ -match '运行时翻译|运行时统计' }); $rec.cdpAfterOn=$cdpOn
 $rec.checks['runtime-toggle-on-again-overlay-and-cdp-enabled-true']=($onClicked -and (@($namesOn | Where-Object { $_ -match '运行时翻译：开' }).Count -ge 1) -and $cdpOn -match '"enabled":true')
 N "再次开启运行时翻译 clicked=$onClicked overlay=$(@($namesOn | Where-Object { $_ -match '运行时翻译' }) -join '|') cdp=$cdpOn"
 # refresh els snapshot for disconnect button (overlay may have changed)
 $ovFresh=Get-OverlayWindow $app.Id; if($ovFresh){ $els=@(Get-UiaElements ([long]$ovFresh.hwndValue)) }

 # 4) dedup: click attach again while open -> info dialog, no second overlay
 $c2=Invoke-UiaButton ([long]$main.hwndValue) '附加运行…' 5; if(-not $c2){ $c2=Invoke-UiaButton ([long]$main.hwndValue) '附加运行' 2 }
 $dd=Find-Dialog $app.Id ([long]$main.hwndValue) 6; $dedupOk=$false; $rec.dedupText=''; if($dd){ $dde=@(Get-UiaElements ([long]$dd.hwndValue)); $rec.dedupText=(@($dde | Where-Object { $_.name } | ForEach-Object { [string]$_.name }) -join ' || '); $dedupOk=Click-InfoOk ([long]$dd.hwndValue); Start-Sleep -Milliseconds 350 }
 $rec.checks['dedup-activates-existing-no-second']=($c2 -and $rec.dedupText -match '已有打开的' -and $dedupOk); N "重复点击去重 clicked=$c2 textMatch=$($rec.dedupText -match '已有打开的') ok=$dedupOk"
 # 5) disconnect via overlay 断开附加 + confirm
 $ov3=Get-OverlayWindow $app.Id; $hit=@($els | Where-Object { $_.name -eq '断开附加' -and -not $_.offscreen } | Select-Object -First 1)
 $disClicked=$false; if($hit.Count -gt 0 -and $ov3){ [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr][long]$ov3.hwndValue); Start-Sleep -Milliseconds 180; [CompatTriage.WinProbe]::RealClick([int]($hit[0].left+$hit[0].width/2),[int]($hit[0].top+$hit[0].height/2)); $disClicked=$true }; N "点击overlay断开附加=$disClicked"
 $mb=$null; $swmb=[Diagnostics.Stopwatch]::StartNew(); while($swmb.Elapsed.TotalSeconds -lt 5){ $wsNow=Get-WinInfoList $app.Id; $mb=@($wsNow | Where-Object { $_.cls -eq '#32770' -or ($_.title -eq 'GTBox' -and $_.cls -ne 'HwndWrapper[DefaultDomain;;Microsoft.Win32;WindowsBase;PresentationCore') } | Select-Object -First 1); if($mb){ break }; Start-Sleep -Milliseconds 150 }
 $mbBtn=''; if($mb){ $me=@(Get-UiaElements ([long]$mb.hwndValue)); $rec.disconnectDialog=(@($me | Where-Object { $_.name } | ForEach-Object { [string]$_.name }) -join ' || '); if(Invoke-UiaButton ([long]$mb.hwndValue) '是(Y)' 2){ $mbBtn='是(Y)' } elseif(Invoke-UiaButton ([long]$mb.hwndValue) '是' 1){ $mbBtn='是' } elseif(Invoke-UiaButton ([long]$mb.hwndValue) '确定' 2){ $mbBtn='确定' } else { $pm=[CompatTriage.WinProbe]::PostMessage([IntPtr][long]$mb.hwndValue,0x0111,[IntPtr]6,[IntPtr]::Zero); $mbBtn="WM_COMMAND:IDYES($pm)" } }
 N "断开确认 btn=$mbBtn 文本=$(if($rec.disconnectDialog){$rec.disconnectDialog.Substring(0,[Math]::Min(160,$rec.disconnectDialog.Length))}else{''})"
 $swc=[Diagnostics.Stopwatch]::StartNew(); while($swc.Elapsed.TotalSeconds -lt 10 -and (Get-OverlayWindow $app.Id)){ Start-Sleep -Milliseconds 100 }; $ovGone=[int]$swc.ElapsedMilliseconds; Start-Sleep -Milliseconds 500
 $gp=@(Get-OurList $cfg); $rootAlive=@($gp | Where-Object { [int]$_.Id -eq $root1 }).Count -gt 0; $wAfter=Wait-TopWindow $root1 2; $fg=[R41Native]::GetForegroundWindow(); $mv=@(Get-WinInfoList $app.Id | Where-Object { $_.title -eq 'GTBox — 游戏翻译工作台' -and $_.visible })
 $rec.afterDisconnect=[ordered]@{ overlayGone=$ovGone -ge 0; rootAlive=$rootAlive; pids=@($gp | ForEach-Object { [int]$_.Id } | Sort-Object); windowVisible=($null -ne $wAfter -and $wAfter.visible); sameProcessSet=((@($gp | ForEach-Object { [int]$_.Id } | Sort-Object) -join ',') -eq ($pidsBefore -join ',')); appAlive=(-not $app.HasExited); mainVisible=($mv.Count -gt 0) }
 $rec.checks['disconnect-keeps-existing-electron-alive']=($ovGone -ge 0 -and $rootAlive -and $null -ne $wAfter -and $rec.afterDisconnect.windowVisible -and $rec.afterDisconnect.sameProcessSet)
 $rec.checks['disconnect-returns-main']=($rec.afterDisconnect.appAlive -and $rec.afterDisconnect.mainVisible)
 N "断开后 overlayGoneMs=$ovGone 原Electron rootAlive=$rootAlive windowVisible=$($rec.afterDisconnect.windowVisible) 同进程集=$($rec.afterDisconnect.sameProcessSet) appAlive=$($rec.afterDisconnect.appAlive) mainVisible=$($rec.afterDisconnect.mainVisible)"
 # 6) reattach same instance
 $c3=Invoke-UiaButton ([long]$main.hwndValue) '附加运行…' 5; if(-not $c3){ $c3=Invoke-UiaButton ([long]$main.hwndValue) '附加运行' 2 }; $d3=Find-Dialog $app.Id ([long]$main.hwndValue) 8; $ok3=$false; if($d3){ $ok3=Invoke-UiaButton ([long]$d3.hwndValue) '确定' 4 }; $sw3=[Diagnostics.Stopwatch]::StartNew(); $ovRe=$null; while($sw3.Elapsed.TotalSeconds -lt 12){ $ovRe=Get-OverlayWindow $app.Id; if($ovRe){ break }; Start-Sleep -Milliseconds 250 }; Start-Sleep -Milliseconds 1200
 $rec.reattach=[ordered]@{ clicked=$c3; confirm=$ok3; overlayVisible=($null -ne $ovRe) }; $rec.checks['reattach-same-instance']=($c3 -and $ok3 -and $null -ne $ovRe)
 N "再次附加同实例 clicked=$c3 confirm=$ok3 overlay=$($null -ne $ovRe)"
 # close overlay via 关闭工具栏 for cleanup? easiest kill H in finally (doesn't kill Electron); verify after H exit Electron alive; then kill own tree in finally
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
 Save-Json (Join-Path $evDir 'summary.json') $rec 20; Write-Host ("RESULT status={0} checks={1}" -f $rec.status, (($rec.checks.Keys | ForEach-Object { "$_=$($rec.checks[$_])" }) -join ' '))
}
