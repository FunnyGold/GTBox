#requires -Version 5.1
<#
Round42 v2 (H1.87.58+/chona persistence build) external regression runner:
- Mode WOLF: per-game match/follow persistence, startup auto-align, follow-host restore, log lines, another game isolation, re-enable match + restart auto.
- Mode UTW: align -> restart auto-align (optional UTW repeats), expected effective UTW 1520x825 / host 1536x863 after fullscreen downgrade.
No product/template/real-data writes; run against real installed H + real game direct exe; isolated data/home under OutRoot work.
Requires sibling v2-helpers.ps1 (extracted from fixed R41 helpers). Usage:
  powershell -NoProfile -STA -ExecutionPolicy Bypass -File run-v2-follow-persist.ps1 -Mode WOLF
  powershell -NoProfile -STA -ExecutionPolicy Bypass -File run-v2-follow-persist.ps1 -Mode UTW -UTWRepeats 2
#>
param(
 [string]$HostExe='H:\Game\Other\GTBox\GTBox.exe',
 [ValidateSet('WOLF','UTW')][string]$Mode='WOLF',
 [string]$OutRoot='H:\File\DeepSeek\gtbox-audit-20261224\r42-follow-persist',
 [string]$AlignText='对齐游戏分辨率',
 [int]$WaitFreeSec=90,
 [int]$AlignSettleMs=2200,
 [int]$AutoSettleMs=4500,
 [int]$FollowSettleMs=2600,
 [int]$UTWRepeats=1,
 [switch]$KeepWork
)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'v2-helpers.ps1')
$NoPixels=$true
if(-not(Test-Path -LiteralPath $OutRoot)){ [void](New-Item -ItemType Directory -Path $OutRoot -Force) }
$script:engineCfg=@{
 WOLF=@{ key='WOLF'; procName='Game'; exe='E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe'; gameRoot='E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12'; title='変態兎頭巾'; embedTimeoutSec=45 }
 UTW=@{ key='UTW'; procName='UTW_Gothic-Win64-Shipping'; exe='E:\Other\Game\魔女的侵袭\库洛的房间\PC\UTW_Gothic_KurosRoom_Ver_0_5_2\UTW_Gothic\Binaries\Win64\UTW_Gothic-Win64-Shipping.exe'; gameRoot='E:\Other\Game\魔女的侵袭\库洛的房间\PC\UTW_Gothic_KurosRoom_Ver_0_5_2\UTW_Gothic\Binaries\Win64'; title='UTW Kuros Room 0.5.2 (Unreal Shipping)'; embedTimeoutSec=60 }
}
$script:notes=New-Object System.Collections.ArrayList
function N([string]$m){ $line=(Get-Date).ToString('HH:mm:ss.fff')+' '+$m; [void]$script:notes.Add($line); Write-Host $line }
function Get-OurList($cfg){ $list=@(); foreach($p in @(Get-Process -Name $cfg.procName -ErrorAction SilentlyContinue)){ try{ if($p.Path -and ([IO.Path]::GetFullPath($p.Path)).StartsWith($script:engineCfg[$cfg.key].gameRoot.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){ $list+=$p } }catch{} }; return $list }
function New-IsolatedData([string]$dataDir,[string]$homeDir,[string[]]$EngineKeys,[string]$lastId){
 foreach($d in @($dataDir,(Join-Path $dataDir 'backups'),(Join-Path $dataDir 'covers'),(Join-Path $dataDir 'games'),(Join-Path $dataDir 'logs'),(Join-Path $dataDir 'projects'),(Join-Path $dataDir 'save-backups'),(Join-Path $dataDir 'save-edits'),(Join-Path $dataDir 'tmp'),(Join-Path $homeDir 'AppData\Roaming'),(Join-Path $homeDir 'AppData\Local'),(Join-Path $homeDir 'Temp'))){ [void](New-Item -ItemType Directory -Force -Path $d) }
 $settings=[ordered]@{ Version=1; SourceLang='ja'; TargetLang='zh-CN'; ProviderId='echo'; Concurrency=1; BatchOverride=1; TimeoutSeconds=10; AutoCoverOnLaunch=$false; AutoBackupBeforePatch=$false; UpdateAutoCheck=$false; UpdateFeedUrl=''; SettingsSchema=1; EmbedLaunchMode='follow'; EmbedFixedWidth=1280; EmbedFixedHeight=720; EmbedDesignAspect='auto'; EmbedAspect='fit'; EmbedAutoRelayout=$true; EmbedFixDpiScaling=$true; EmbedHideSystemCursor=$true; EmbedCalibrationOffsetX=0; EmbedCalibrationOffsetY=0; EmbedCalibrationScalePercent=100; HostOverlayGuideNeverShow=$true; HostOverlayAutoFade=$false; WindowWidth=1320; WindowHeight=840; AllowIl2CppAutoInstall=$false; InstallRuntimePlugin=$false; LastGameId=$lastId; LastHostGameId=$lastId; Providers=@([ordered]@{Id='echo';Enabled=$true;BaseUrl='';MaxCharsPerRequest=5000;RequestsPerSecond=100}) }
 Save-Json (Join-Path $dataDir 'settings.json') $settings 12; Write-Utf8 (Join-Path $dataDir 'glossary.json') '[]'; Write-Utf8 (Join-Path $dataDir 'tags.json') '[]'
 $entries=@(); foreach($k in $EngineKeys){ $c=$script:engineCfg[$k]; $entries += [ordered]@{ Id=(Get-GameId $c.exe); ExePath=$c.exe; RootDir=$c.gameRoot; EngineId='generic'; EngineName='自定义/未识别引擎（通用文本）'; Title=$c.title; TitleTranslated=''; CoverPath=''; AddedAt=1797800000000; LastLaunchAt=0; Notes="compat Round42 isolated ($k)"; Favorite=$false; Hidden=$false; RunInJapanese=$false; TagIds=@() } }
 Save-Json (Join-Path $dataDir 'library.json') $entries 12
}
function Start-Session([string]$EngKey,[string]$DataDir,[string]$HomeDir,[string]$EvDir,[string]$Tag,[int]$SettleMs=1800){
 $cfg=$script:engineCfg[$EngKey]; $script:curGameRootSlash=$cfg.gameRoot.TrimEnd('\')+'\'
 $s=[ordered]@{ eng=$EngKey; tag=$Tag; dataDir=$DataDir; homeDir=$HomeDir; evDir=$EvDir; appPid=0; startedAt=(Now-Iso); app=$null; mainW=$null; gamePids=@(); nativeRef=$null; embedAtSec=-1; preState=$null; error='' }
 $sw=[Diagnostics.Stopwatch]::StartNew(); $free=$false
 while($sw.Elapsed.TotalSeconds -lt $WaitFreeSec){ $gt=@(Get-Process -Name GTBox -ErrorAction SilentlyContinue); $gg=@(Get-OurList $cfg); if($gt.Count -eq 0 -and $gg.Count -eq 0){ $free=$true; break }; Start-Sleep -Milliseconds 1000 }
 if(-not $free){ throw '等待空档超时' }
 $psi=New-Object System.Diagnostics.ProcessStartInfo; $psi.FileName=$HostExe; $psi.WorkingDirectory=Split-Path -Parent $HostExe; $psi.UseShellExecute=$false
 $psi.EnvironmentVariables['GTBOX_DATA_DIR']=$DataDir; $psi.EnvironmentVariables['GTBOX_NEW_OVERLAY_SKIP_GUIDE']='1'; $psi.EnvironmentVariables['APPDATA']=(Join-Path $HomeDir 'AppData\Roaming'); $psi.EnvironmentVariables['LOCALAPPDATA']=(Join-Path $HomeDir 'AppData\Local'); $psi.EnvironmentVariables['TEMP']=(Join-Path $HomeDir 'Temp'); $psi.EnvironmentVariables['TMP']=(Join-Path $HomeDir 'Temp'); $psi.EnvironmentVariables['USERPROFILE']=$HomeDir
 $app=[Diagnostics.Process]::Start($psi); $s.app=$app; $s.appPid=$app.Id; N "[$Tag] started own H PID=$($app.Id) eng=$EngKey data=$DataDir"
 $mainW=$null; $swm=[Diagnostics.Stopwatch]::StartNew(); while($swm.Elapsed.TotalSeconds -lt 40 -and -not $mainW){ $mainW=Get-MainWindow $app.Id; if(-not $mainW){ Start-Sleep -Milliseconds 250 } }
 if(-not $mainW){ throw 'H主窗未出现(40s)' }; $s.mainW=$mainW; N "[$Tag] main hwnd=$($mainW.hwnd) title=$($mainW.title)"; Start-Sleep -Milliseconds 1500
 $clicked=Invoke-UiaButton ([long]$mainW.hwndValue) '注入运行' 10; N "[$Tag] UIA点击注入运行=$clicked"; if(-not $clicked){ throw '未找到注入运行' }
 $swg=[Diagnostics.Stopwatch]::StartNew(); $embedded=$false; $nativeCaptured=$false
 while($swg.Elapsed.TotalSeconds -lt $cfg.embedTimeoutSec){
   $gp=@(Get-OurList $cfg); if($gp.Count -gt 0 -and $s.gamePids.Count -eq 0){ $s.gamePids=@($gp | ForEach-Object { [int]$_.Id }); N "[$Tag] game PID=$($s.gamePids -join ',') t+$([math]::Round($swg.Elapsed.TotalSeconds,2))s" }
   if(-not $nativeCaptured){ foreach($gpid in $s.gamePids){ try{ $tw=@([CompatAspect.WinAspect]::AllOfPid($gpid) | Where-Object { $_.visible -and $_.topLevel -and $_.rect[2] -gt 150 -and $_.rect[3] -gt 100 } | Sort-Object @{Expression={$_.rect[2]*$_.rect[3]};Descending=$true} | Select-Object -First 1); if($tw.Count -gt 0){ $w=$tw[0]; $nw=Measure-NativeWindow ([long]$w.hwndValue) 'nativeRef'; $s.nativeRef=[ordered]@{ atSec=[math]::Round($swg.Elapsed.TotalSeconds,2); hwnd=$w.hwnd; cls=$w.cls; title=$w.title; pid=$w.pid; rect=@($w.rect); client=@($nw.clientWidthPx,$nw.clientHeightPx); dpi=$nw.dpi; aspect=[math]::Round($nw.clientWidthPx/[Math]::Max(1,$nw.clientHeightPx),4) }; $nativeCaptured=$true; N "[$Tag] nativeRef hwnd=$($w.hwnd) rect=$($w.rect -join ',') client=$($nw.clientWidthPx)x$($nw.clientHeightPx) t+$($s.nativeRef.atSec)s"; break } }catch{} } }
   if(-not $embedded -and $s.gamePids.Count -gt 0 -and $nativeCaptured){ $hw=Get-HostWindow $app.Id; if($hw){ $desc=@([CompatAspect.WinAspect]::Descendants([long]$hw.hwndValue)); $stat=@($desc | Where-Object { $_.visible -and $_.cls -eq 'Static' -and $_.rect[2] -gt 100 -and $_.rect[3] -gt 80 }); $gk=@($desc | Where-Object { $_.visible -and ($s.gamePids -contains [int]$_.pid) -and $_.rect[2] -gt 100 -and $_.rect[3] -gt 80 -and $_.cls -ne 'Static' }); if($stat.Count -gt 0 -and $gk.Count -gt 0){ $embedded=$true; $s.embedAtSec=[math]::Round($swg.Elapsed.TotalSeconds,2); N "[$Tag] 嵌入完成 t+$($s.embedAtSec)s host=$($hw.hwnd) gameChild=$($gk[0].hwnd) pid=$($gk[0].pid) rect=$($gk[0].rect -join ',')" } } }
   if($embedded){ break }; Start-Sleep -Milliseconds 120
 }
 if(-not $embedded){ throw "嵌入超时($($cfg.embedTimeoutSec)s) gamePids=$($s.gamePids -join ',') nativeCaptured=$nativeCaptured" }
 Start-Sleep -Milliseconds $SettleMs
 $st=Measure-State 'pre' $app.Id $s.gamePids $EvDir $false; $s.preState=$st; Save-Json (Join-Path $EvDir ("state-$Tag-pre.json")) $st 15
 N "[$Tag] pre host=$($st.host.widthPx)x$($st.host.heightPx) area=$(if($st.hostArea){$st.hostArea.widthPx.ToString()+'x'+$st.hostArea.heightPx}else{'-'}) game=$(if($st.game){$st.game.clientWidthPx.ToString()+'x'+$st.game.clientHeightPx}else{'-'})"
 return $s
}
function Save-State([string]$EvDir,[string]$Tag,[string]$Suffix,$sess){ $st=Measure-State $Suffix $sess.appPid $sess.gamePids $EvDir $false; Save-Json (Join-Path $EvDir ("state-$Tag-$Suffix.json")) $st 15; return $st }
function Get-LogView([string]$DataDir,[string]$EvDir,[string]$Tag){ $ld=Join-Path $DataDir 'logs'; $lines=@(); if(Test-Path $ld){ foreach($f in @(Get-ChildItem $ld -File -ErrorAction SilentlyContinue)){ try{ Copy-Item -LiteralPath $f.FullName -Destination (Join-Path $EvDir ("hostlog-$Tag-$($f.Name)")) -Force }catch{}; $c=Get-Content -LiteralPath $f.FullName -Encoding UTF8 -ErrorAction SilentlyContinue; if($c){ $lines+=@($c) } } }; $align=@($lines | Where-Object { $_ -match '已对齐游戏分辨率|受工作区限制|对齐游戏分辨率失败' }); $follow=@($lines | Where-Object { $_ -match '切回跟随宿主面板|跟随宿主面板' }); return [ordered]@{ allLines=@($lines); alignLines=$align; followLines=$follow; alignCount=$align.Count; followCount=$follow.Count } }
function Copy-SettingsSnapshot([string]$DataDir,[string]$EvDir,[string]$tag){ $sp=Join-Path $DataDir 'settings.json'; if(Test-Path $sp){ Copy-Item -LiteralPath $sp -Destination (Join-Path $EvDir "settings-$tag.json") -Force; try{ $j=Get-Content $sp -Raw -Encoding UTF8 | ConvertFrom-Json; $props=@(); foreach($p in $j.PSObject.Properties){ if($p.Name -match 'Align|Resolution|Embed|LastGame|LastHost'){ $props += [ordered]@{name=$p.Name;value=$p.Value} } }; return $props }catch{ return @() } }; return @() }
function Close-Session($sess,[string]$Tag,[string]$EvDir){
 $hw=Get-HostWindow $sess.appPid; $res=[ordered]@{ tag=$Tag; closeAction=''; sent=$false; gameGoneMs=-1; hostGoneMs=-1; mainForegroundMs=-1; observeMs=-1; returnedToMain=$false; appAlive=$false; appPid=$sess.appPid; foregroundAfter=''; residualGamePids=@(); oldHostWindowsAlive=@(); mainClosed=$false; cleanupKilledH=$false }
 if($hw){
   $hostHwnds=@([long]$hw.hwndValue); $mainHwnd=[long]$sess.mainW.hwndValue; $sent=[CompatTriage.WinProbe]::CloseWindow([IntPtr][long]$hw.hwndValue); $res.closeAction="host-WM_CLOSE $($hw.hwnd) sent=$sent"; $res.sent=$sent; N "[$Tag] 关闭宿主：$($res.closeAction)"
   $sw=[Diagnostics.Stopwatch]::StartNew(); while($sw.Elapsed.TotalSeconds -lt 15){ $gp=@(Get-OurList $script:engineCfg[$sess.eng]); $hostAlive=[R41Native]::IsWindow([IntPtr][long]$hw.hwndValue); $fg=[R41Native]::GetForegroundWindow(); $mainAlive=[R41Native]::IsWindow([IntPtr]$mainHwnd); $isFg=($mainAlive -and $fg.ToInt64() -eq $mainHwnd); if($res.gameGoneMs -lt 0 -and $gp.Count -eq 0){$res.gameGoneMs=[int]$sw.ElapsedMilliseconds}; if($res.hostGoneMs -lt 0 -and -not $hostAlive){$res.hostGoneMs=[int]$sw.ElapsedMilliseconds}; if($res.mainForegroundMs -lt 0 -and $isFg){$res.mainForegroundMs=[int]$sw.ElapsedMilliseconds}; if($res.gameGoneMs -ge 0 -and $res.hostGoneMs -ge 0 -and $res.mainForegroundMs -ge 0){ break }; Start-Sleep -Milliseconds 80 }
   $res.observeMs=[int]$sw.ElapsedMilliseconds; $sess.app.Refresh(); $res.appAlive=(-not $sess.app.HasExited); $res.returnedToMain=($res.mainForegroundMs -ge 0); $res.oldHostWindowsAlive=@($hostHwnds | Where-Object { [R41Native]::IsWindow([IntPtr][long]$_) }); $res.residualGamePids=@(Get-OurList $script:engineCfg[$sess.eng] | ForEach-Object { [int]$_.Id }); if($res.returnedToMain){ $res.foregroundAfter=("0x"+$mainHwnd.ToString('X')+" pid=$($sess.appPid)") }; N "[$Tag] 关闭观察 gameGoneMs=$($res.gameGoneMs) hostGoneMs=$($res.hostGoneMs) mainForegroundMs=$($res.mainForegroundMs) appAlive=$($res.appAlive) returned=$($res.returnedToMain) residual=[$($res.residualGamePids -join ',')]"
 } else { N "[$Tag] 关闭时宿主窗口缺失" }
 # 关闭/退出自有H（先正常WM_CLOSE主窗，失败再仅清自有PID）
 try { if($sess.app -and -not $sess.app.HasExited){ [void][CompatTriage.WinProbe]::CloseWindow([IntPtr][long]$sess.mainW.hwndValue); for($i=0;$i -lt 40;$i++){ $sess.app.Refresh(); if($sess.app.HasExited){ $res.mainClosed=$true; break }; Start-Sleep -Milliseconds 200 }; if(-not $sess.app.HasExited){ Stop-Process -Id $sess.appPid -Force -ErrorAction SilentlyContinue; try{ [void]$sess.app.WaitForExit(2000) }catch{}; $res.cleanupKilledH=$true }; if(-not $res.mainClosed -and $sess.app.HasExited){ $res.mainClosed=$true } } else { $res.mainClosed=$true } } catch { try{ if($sess.app -and -not $sess.app.HasExited){ Stop-Process -Id $sess.appPid -Force -ErrorAction SilentlyContinue; $res.cleanupKilledH=$true } }catch{} }
 foreach($gp in @(Get-OurList $script:engineCfg[$sess.eng])){ try{ Stop-Process -Id $gp.Id -Force -ErrorAction SilentlyContinue; N "[$Tag] cleanup residual own game PID=$($gp.Id)" }catch{} }
 Start-Sleep -Milliseconds 500; $l=Get-LogView $sess.dataDir $EvDir "$Tag-final"; $res.hostLogAlignLines=$l.alignLines; $res.hostLogFollowLines=$l.followLines
 return $res
}
function Check-WolfMatch([string]$Tag,$st,$nativeRef){ $ck=Get-AlignChecks $st $nativeRef; $bad=@($ck | Where-Object { -not $_.ok }); return [ordered]@{ tag=$Tag; ok=($bad.Count -eq 0); checks=$ck } }
function Check-WolfFollow([string]$Tag,$st){ $h=$st.host; $ha=$st.hostArea; $g=$st.game; $ok=($h.widthPx -eq 1280 -and $h.heightPx -eq 860 -and $ha -and $ha.widthPx -eq 1264 -and $ha.heightPx -eq 822 -and $g -and $g.clientWidthPx -eq 960 -and $g.clientHeightPx -eq 540 -and [bool]$g.insideHostArea -and [bool]$g.centeredInHostArea -and -not [bool]$g.samePixelsAsHostArea); return [ordered]@{ tag=$Tag; ok=$ok; detail="host=$($h.widthPx)x$($h.heightPx) area=$(if($ha){$ha.widthPx.ToString()+'x'+$ha.heightPx}else{'-'}) gameClient=$(if($g){$g.clientWidthPx.ToString()+'x'+$g.clientHeightPx}else{'-'}) inside=$(if($g){$g.insideHostArea}else{'-'}) centered=$(if($g){$g.centeredInHostArea}else{'-'}) samePx=$(if($g){$g.samePixelsAsHostArea}else{'-'})" } }
function Check-UtwAlign([string]$Tag,$st){ $h=$st.host; $ha=$st.hostArea; $g=$st.game; $ok=($h.widthPx -eq 1536 -and $h.heightPx -eq 863 -and $ha -and $ha.widthPx -eq 1520 -and $ha.heightPx -eq 825 -and $g -and $g.clientWidthPx -eq 1520 -and $g.clientHeightPx -eq 825 -and [bool]$g.insideHostArea -and [bool]$g.centeredInHostArea -and [bool]$g.samePixelsAsHostArea -and ([Math]::Abs(($h.widthDip-[double]$ha.widthDip)-16.0) -le 2.5) -and ([Math]::Abs(($h.heightDip-[double]$ha.heightDip)-38.0) -le 2.5)); return [ordered]@{ tag=$Tag; ok=$ok; detail="host=$($h.widthPx)x$($h.heightPx) dip=$($h.widthDip)x$($h.heightDip) area=$(if($ha){$ha.widthPx.ToString()+'x'+$ha.heightPx}else{'-'}) gameClient=$(if($g){$g.clientWidthPx.ToString()+'x'+$g.clientHeightPx}else{'-'}) inside=$(if($g){$g.insideHostArea}else{'-'}) centered=$(if($g){$g.centeredInHostArea}else{'-'}) samePx=$(if($g){$g.samePixelsAsHostArea}else{'-'})" } }
function Check-UtwFollow([string]$Tag,$st){ $h=$st.host; $ha=$st.hostArea; $g=$st.game; $ok=($h.widthPx -eq 1280 -and $h.heightPx -eq 860 -and $ha -and $ha.widthPx -eq 1264 -and $ha.heightPx -eq 822 -and $g -and [bool]$g.insideHostArea); return [ordered]@{ tag=$Tag; ok=$ok; detail="host=$($h.widthPx)x$($h.heightPx) area=$(if($ha){$ha.widthPx.ToString()+'x'+$ha.heightPx}else{'-'}) gameClient=$(if($g){$g.clientWidthPx.ToString()+'x'+$g.clientHeightPx}else{'-'})" } }



# ------------------------------ WOLF repeat2 full short main ------------------------------
$script:notes=New-Object System.Collections.ArrayList
$OutRoot='H:\File\DeepSeek\gtbox-audit-20261224\r43-repeat-tests'
$evs=Join-Path $OutRoot 'evidence\WOLF-v2-repeat2'; [void](New-Item -ItemType Directory -Force -Path $evs)
function SCK([string]$id,[bool]$ok,[string]$detail){ N "CHECK $id=$ok :: $detail"; try{ Add-Content -LiteralPath (Join-Path $evs 'checks.txt') -Value ("[$([int]$ok)] $id :: $detail") -Encoding UTF8 }catch{} }
function AlCount([string]$data,[string]$ev,[string]$tag){ return [int](Get-LogView $data $ev $tag).alignCount }
try{
 $wr=Join-Path $OutRoot 'work\WOLF-v2-repeat2'; if(Test-Path $wr){ Remove-Item -LiteralPath $wr -Recurse -Force -ErrorAction SilentlyContinue }; $data=Join-Path $wr 'data'; $v2home=Join-Path $wr 'home'
 if(@(Get-Process -Name GTBox -ErrorAction SilentlyContinue).Count -gt 0){ throw 'GTBox busy' }
 $wid=Get-GameId $script:engineCfg['WOLF'].exe; New-IsolatedData $data $v2home @('WOLF') $wid; N "WOLF-v2 repeat2 fresh data=$data gameId=$wid"
 function ModeVal([string]$p){ try{ $j=Get-Content $p -Raw -Encoding UTF8 | ConvertFrom-Json; if($j.PSObject.Properties['EmbedResolutionModePerGame']){ return ($j.EmbedResolutionModePerGame | ConvertTo-Json -Compress) }; return 'missing' }catch{ return 'parse-error' } }
 # s1 manual
 $s1=Start-Session 'WOLF' $data $v2home $evs 's1' 1800; $base1=AlCount $data $evs 's1-base'; $act1=Click-OverlayAction $s1.app.Id $evs '对齐游戏分辨率' 's1-align' $false; Start-Sleep -Milliseconds $AlignSettleMs; $st1=Save-State $evs 's1' 'match' $s1; $ck1=Check-WolfMatch 's1-manual' $st1 $s1.nativeRef; $lv1=Get-LogView $data $evs 's1-after-align'; $d1=$lv1.alignCount-$base1; Copy-Item (Join-Path $data 'settings.json') (Join-Path $evs 'settings-s1-after-match.json') -Force; $m1=ModeVal (Join-Path $data 'settings.json')
 SCK 'repeat2-s1-manual-match' ($act1.clicked -and $ck1.ok -and $d1 -eq 1 -and $m1 -match 'match') ("click=$($act1.clicked) actual='$($act1.actualName)' " + $ck1.detail + " logDelta=$d1 mode=$m1 alignLines=[$($lv1.alignLines -join ' || ')]")
 $c1=Close-Session $s1 's1' $evs; N "s1 close gameGone=$($c1.gameGoneMs) hostGone=$($c1.hostGoneMs) mainFg=$($c1.mainForegroundMs) appAlive=$($c1.appAlive) residual=[$($c1.residualGamePids -join ',')]"
 # s2 restart auto
 $base2=AlCount $data $evs 's2-base'; $s2=Start-Session 'WOLF' $data $v2home $evs 's2' $AutoSettleMs; $st2=Save-State $evs 's2' 'auto' $s2; $ck2=Check-WolfMatch 's2-auto' $st2 $s2.nativeRef; $lv2=Get-LogView $data $evs 's2-auto'; $d2=$lv2.alignCount-$base2; $m2=ModeVal (Join-Path $data 'settings.json'); Copy-Item (Join-Path $data 'settings.json') (Join-Path $evs 'settings-s2-auto.json') -Force
 SCK 'repeat2-s2-restart-auto-match' ($ck2.ok -and $d2 -eq 1 -and $m2 -match 'match') ($ck2.detail + " logDelta=$d2 mode=$m2 newAlign=[$(@($lv2.alignLines | Select-Object -Last 1) -join '')]")
 $c2=Close-Session $s2 's2' $evs; N "s2 close gameGone=$($c2.gameGoneMs) hostGone=$($c2.hostGoneMs) mainFg=$($c2.mainForegroundMs) appAlive=$($c2.appAlive) residual=[$($c2.residualGamePids -join ',')]"
 # s3 restart auto -> click follow
 $base3=AlCount $data $evs 's3-base'; $s3=Start-Session 'WOLF' $data $v2home $evs 's3' $AutoSettleMs; $st3a=Save-State $evs 's3' 'auto' $s3; $ck3a=Check-WolfMatch 's3-auto' $st3a $s3.nativeRef; $lv3=Get-LogView $data $evs 's3-auto'; $d3=$lv3.alignCount-$base3; $actF=Click-OverlayAction $s3.app.Id $evs '跟随宿主面板' 's3-follow' $false; Start-Sleep -Milliseconds $FollowSettleMs; $st3b=Save-State $evs 's3' 'follow' $s3; $ck3b=Check-WolfFollow 's3-follow' $st3b; $lv3b=Get-LogView $data $evs 's3-after-follow'; $fl=@($lv3b.followLines | Select-Object -Unique); $m3=ModeVal (Join-Path $data 'settings.json'); Copy-Item (Join-Path $data 'settings.json') (Join-Path $evs 'settings-s3-after-follow.json') -Force
 SCK 'repeat2-s3-auto-then-follow-restores' ($ck3a.ok -and $d3 -eq 1 -and $actF.clicked -and $ck3b.ok -and $m3 -eq '{}') ("autoOK=$($ck3a.ok) logDelta=$d3 click=$($actF.clicked) actual='$($actF.actualName)' after=" + $ck3b.detail + " mode=$m3 followLogs=[$($fl -join ' || ')]")
 $c3=Close-Session $s3 's3' $evs; N "s3 close gameGone=$($c3.gameGoneMs) hostGone=$($c3.hostGoneMs) mainFg=$($c3.mainForegroundMs) appAlive=$($c3.appAlive) residual=[$($c3.residualGamePids -join ',')]"
 # s4 restart follow default -> no auto; then click align -> match
 $base4=AlCount $data $evs 's4-base'; $s4=Start-Session 'WOLF' $data $v2home $evs 's4' $AutoSettleMs; $st4a=Save-State $evs 's4' 'follow-restart' $s4; $ck4a=Check-WolfFollow 's4-follow-restart' $st4a; $lv4=Get-LogView $data $evs 's4-follow-restart'; $d4=$lv4.alignCount-$base4; $m4=ModeVal (Join-Path $data 'settings.json')
 SCK 'repeat2-s4-follow-restart-no-auto' ($ck4a.ok -and $d4 -eq 0 -and $m4 -eq '{}') ($ck4a.detail + " newAutoLogDelta=$d4 mode=$m4")
 $act4=Click-OverlayAction $s4.app.Id $evs '对齐游戏分辨率' 's4-match-again' $false; Start-Sleep -Milliseconds $AlignSettleMs; $st4b=Save-State $evs 's4' 'match-again' $s4; $ck4b=Check-WolfMatch 's4-match-again' $st4b $s4.nativeRef; $lv4b=Get-LogView $data $evs 's4-after-realign'; $d4b=$lv4b.alignCount-$base4; $m4b=ModeVal (Join-Path $data 'settings.json'); Copy-Item (Join-Path $data 'settings.json') (Join-Path $evs 'settings-s4-after-match-again.json') -Force
 SCK 'repeat2-s4-click-realign-match' ($act4.clicked -and $ck4b.ok -and $m4b -match 'match') ("click=$($act4.clicked) actual='$($act4.actualName)' " + $ck4b.detail + " cumulativeDelta=$d4b mode=$m4b lastLog=[$(@($lv4b.alignLines | Select-Object -Last 1) -join '')]")
 $c4=Close-Session $s4 's4' $evs; N "s4 close gameGone=$($c4.gameGoneMs) hostGone=$($c4.hostGoneMs) mainFg=$($c4.mainForegroundMs) appAlive=$($c4.appAlive) residual=[$($c4.residualGamePids -join ',')]"
 # s5 restart auto match
 $base5=AlCount $data $evs 's5-base'; $s5=Start-Session 'WOLF' $data $v2home $evs 's5' $AutoSettleMs; $st5=Save-State $evs 's5' 'auto' $s5; $ck5=Check-WolfMatch 's5-auto' $st5 $s5.nativeRef; $lv5=Get-LogView $data $evs 's5-auto'; $d5=$lv5.alignCount-$base5; $m5=ModeVal (Join-Path $data 'settings.json'); Copy-Item (Join-Path $data 'settings.json') (Join-Path $evs 'settings-s5-auto.json') -Force
 SCK 'repeat2-s5-match-restart-auto' ($ck5.ok -and $d5 -ge 1 -and $m5 -match 'match') ($ck5.detail + " logDelta=$d5 mode=$m5 lastLog=[$(@($lv5.alignLines | Select-Object -Last 1) -join '')]")
 $c5=Close-Session $s5 's5' $evs; N "s5 close gameGone=$($c5.gameGoneMs) hostGone=$($c5.hostGoneMs) mainFg=$($c5.mainForegroundMs) appAlive=$($c5.appAlive) residual=[$($c5.residualGamePids -join ',')]"
} catch { N "REPEAT ERROR $($_.Exception.Message)"; try{ Add-Content -LiteralPath (Join-Path $evs 'checks.txt') -Value ("ERROR " + $_.Exception.Message) -Encoding UTF8 }catch{} }
"GTBox=$(@(Get-Process -Name GTBox -ErrorAction SilentlyContinue).Count) Game=$(@(Get-Process -Name Game -ErrorAction SilentlyContinue).Count) at $(Get-Date -Format HH:mm:ss)"
