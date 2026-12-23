#requires -Version 5.1
# Round47 B: Chona Unity gate -> give foreground to top-level Chona game -> real global Esc -> cancel own only -> same H retry inject success -> close residual0
param([string]$OutRoot='H:\File\DeepSeek\gtbox-audit-20261224\r47-edge-coverage',[int]$CancelTimeoutMs=10000,[int]$RetryTimeoutMs=65000)
. (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) 'r47-common.ps1')
$script:OutRoot=$OutRoot
$tag='R47B-Chona-Gate-EscCancel-Retry'; $env=New-R47Env $tag 'E:\Other\Game\合集\NTRMAN合集\Chona\Chona.exe' 'E:\Other\Game\合集\NTRMAN合集\Chona' '0e2d6e6391d788c66b290b65af532d38' 'Chona' 'CHONA'
$checks=New-Object System.Collections.ArrayList
$summary=[ordered]@{verifier='r47-edge-coverage';test='B-Chona-gate-globalEsc-cancel-sameH-retry';engine='CHONA';status='pending';error='';startedAt=(Get-Date).ToString('o');checks=@();gate=@{};cancel=@{};retry=@{};retryHost=@{};cleanup=@{}}
try{
 if(@(Get-Process -Name GTBox -ErrorAction SilentlyContinue).Count -gt 0 -or @(Get-Process -Name Chona -ErrorAction SilentlyContinue).Count -gt 0){ throw '等待空闲失败:已有GTBox/Chona' }
 Start-R47H $env
 $click=Invoke-UiaButton ([long]$env.mainW.hwndValue) '注入运行' 10; if(-not $click){ throw '注入运行不可点击' }; N47 "[$tag] 点注入运行 clicked=$click"
 $sw=[Diagnostics.Stopwatch]::StartNew(); $loadFirst=-1; $firstInfo=$null; $gateInfo=$null; $chonaWin=$null; $hostEver=$false; $gameFirst=-1; $triggerAt=-1
 while($sw.ElapsedMilliseconds -lt 9000){
  $li=Get-R47LoadInfo $env; $hosts=Get-R47HostsOnScreen $env; if($hosts.Count -gt 0){$hostEver=$true}; $games=@(Get-R47Games $env); if($games.Count -gt 0 -and $gameFirst -lt 0){$gameFirst=$sw.ElapsedMilliseconds}
  if($li -and $loadFirst -lt 0){ $loadFirst=$sw.ElapsedMilliseconds; $firstInfo=$li; Save-R47Shot $env 'gate-first-loading'; N47 "[$tag] loading首见 ms=$loadFirst title='$($li.title)' rect=$($li.rect -join ',') stage='$($li.stage)' isForeground=$($li.isForeground) fgHwnd=$($li.fgHwnd) gamePids=[$($games|ForEach-Object{$_.Id}) -join ',']" }
  if($li -and $games.Count -gt 0){
   # find visible top-level Chona game window (title/UnityWndClass etc)
   $cand=@(); foreach($gp in $games){ try{ foreach($w in @([CompatAspect.WinAspect]::AllOfPid([int]$gp.Id))){ if($w.visible -and $w.topLevel -and $w.rect[2] -gt 200 -and $w.rect[3] -gt 150){ $cand += $w } } }catch{} }
   $top=$cand | Where-Object { $_.cls -match 'UnityWndClass' -or $_.title -match 'Chona' } | Select-Object -First 1; if(-not $top){ $top=$cand | Sort-Object @{Expression={$_.rect[2]*$_.rect[3]};Descending=$true} | Select-Object -First 1 }
   if($top){ $chonaWin=$top; $gateInfo=$li; $triggerAt=$sw.ElapsedMilliseconds }; if($li.stage -match '启动游戏并等待主窗口|等待游戏启动就绪|等待游戏画面稳定'){ if(-not $gateInfo){ $gateInfo=$li; $triggerAt=$sw.ElapsedMilliseconds } }
  }
  if($gateInfo -and $sw.ElapsedMilliseconds -ge 3000){ break }; if($sw.ElapsedMilliseconds -ge 5000 -and $gateInfo){ break }; Start-Sleep -Milliseconds 80
 }
 if(-not $gateInfo){ throw 'Chona门控加载窗/阶段未出现' }
 if(-not $chonaWin){ # fallback: use H main as non-loading foreground target if game top-level not found
  $chonaWin=$env.mainW; N47 "[$tag] 未找到Chona顶层窗，改用H主窗作为非loading前台对照"
 }
 $summary.gate=[ordered]@{loadingFirstMs=$loadFirst;firstTitle=$firstInfo.title;firstRect=$firstInfo.rect;firstIsForeground=$firstInfo.isForeground;firstFgHwnd=$firstInfo.fgHwnd;gameFirstMs=$gameFirst;triggerAtMs=$triggerAt;triggerStage=$gateInfo.stage;triggerTexts=$gateInfo.texts;triggerIsForeground=$gateInfo.isForeground;chonaWinHwnd=$chonaWin.hwnd;chonaWinTitle=$chonaWin.title;chonaWinCls=$chonaWin.cls;chonaWinRect=@($chonaWin.rect);hostEverBeforeGate=($hostEver -or @(Get-R47HostsOnScreen $env).Count -gt 0);gamePids=@(Get-R47Games $env|ForEach-Object{[int]$_.Id})}
 Save-R47Shot $env 'gate-before-giving-foreground'
 # Step1 give foreground to Chona top-level game (or main fallback) and verify loading is NOT foreground
 $targetHwnd=[long]$chonaWin.hwndValue; $fgOk=$false; for($i=0;$i -lt 8;$i++){ try{ [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$targetHwnd) }catch{}; Start-Sleep -Milliseconds 180; $fg=[R41Native]::GetForegroundWindow().ToInt64(); if($fg -eq $targetHwnd){ $fgOk=$true; break } }
 $fgBeforeEsc=[R41Native]::GetForegroundWindow().ToInt64(); $loadNow=Get-R47Loading $env; $loadingIsFgBeforeEsc=($loadNow -and $fgBeforeEsc -eq [long]$loadNow.hwndValue); Save-R47Shot $env 'gate-after-giving-foreground'
 $summary.gate.foregroundGivenTarget=('0x{0:X}' -f $targetHwnd); $summary.gate.foregroundGivenOk=$fgOk; $summary.gate.foregroundBeforeEsc=('0x{0:X}' -f $fgBeforeEsc); $summary.gate.loadingIsForegroundBeforeEsc=$loadingIsFgBeforeEsc; $summary.gate.chonaStillVisible=(@([CompatAspect.WinAspect]::AllOfPid([int]$chonaWin.pidValue)) | Where-Object { $_.visible -and $_.topLevel }).Count -gt 0; N47 "[$tag] 给前台 target=0x$(([long]$targetHwnd).ToString('X')) fgOk=$fgOk fgBeforeEsc=0x$($fgBeforeEsc.ToString('X')) loadingIsForegroundBeforeEsc=$loadingIsFgBeforeEsc"
 # Real global Esc keypress while Chona/main has foreground (loading NOT foreground)
 [System.Windows.Forms.SendKeys]::SendWait('{ESC}'); $escAt=(Get-Date).ToString('o'); N47 "[$tag] 已向当前非loading前台真实SendKeys Esc fg=0x$($fgBeforeEsc.ToString('X'))"
 Ack47 $checks 'chona-gate-loading-was-foreground-and-visible-then-foreground-given-to-chona' ($firstInfo -and $firstInfo.isForeground -and $gateInfo -and (-not $loadingIsFgBeforeEsc) -and ($fgBeforeEsc -eq $targetHwnd)) "firstLoading fg=$($firstInfo.isForeground) ms=$loadFirst; target='$($chonaWin.title)' cls=$($chonaWin.cls) hwnd=0x$($targetHwnd.ToString('X')) fgOk=$fgOk fgBeforeEsc=0x$($fgBeforeEsc.ToString('X')) loadingIsFgBeforeEsc=$loadingIsFgBeforeEsc stage='$($gateInfo.stage)'"
 # Step2 observe cancel result
 $swC=[Diagnostics.Stopwatch]::StartNew(); $loaderGone=-1; $gameGone=-1; $fgMainAt=-1; $hostAfter=$false; $lastLoad=$null
 while($swC.ElapsedMilliseconds -lt $CancelTimeoutMs){ $lw=Get-R47Loading $env; if($lw){ $lastLoad=Get-R47LoadInfo $env }; if(@(Get-R47HostsOnScreen $env).Count -gt 0){$hostAfter=$true}; if(-not $lw -and $loaderGone -lt 0){$loaderGone=[int]$swC.ElapsedMilliseconds}; if(@(Get-R47Games $env).Count -eq 0 -and $gameGone -lt 0){$gameGone=[int]$swC.ElapsedMilliseconds}; $fg=[R41Native]::GetForegroundWindow().ToInt64(); if($fg -eq [long]$env.mainW.hwndValue -and $fgMainAt -lt 0){$fgMainAt=[int]$swC.ElapsedMilliseconds}; if($loaderGone -ge 0 -and $gameGone -ge 0 -and $fgMainAt -ge 0){ break }; Start-Sleep -Milliseconds 80 }
 Start-Sleep -Milliseconds 250; $hostAfter=$hostAfter -or (@(Get-R47HostsOnScreen $env).Count -gt 0); $env.app.Refresh(); $resid=@(Get-R47Games $env|ForEach-Object{[int]$_.Id}); $loadStill=[bool](Get-R47Loading $env); $mainAlive=(-not $env.app.HasExited); $mainFg=([R41Native]::GetForegroundWindow().ToInt64() -eq [long]$env.mainW.hwndValue)
 Save-R47Shot $env 'gate-after-esc'
 $summary.cancel=[ordered]@{escAt=$escAt;loaderGoneMs=$loaderGone;gameGoneMs=$gameGone;mainForegroundMs=$fgMainAt;loadingStillVisible=$loadStill;lastLoadingStage=$(if($lastLoad){$lastLoad.stage}else{''});hostOnScreenEver=($hostEver -or $hostAfter);residualChonaRelatedPids=$resid;mainAlive=$mainAlive;mainForeground=$mainFg;appPid=$env.pid}
 Ack47 $checks 'gate-globalEsc-cancels-loading-no-host-onscreen-own-chona-residual0-main-alive-foreground' (($loaderGone -ge 0) -and (-not $loadStill) -and $gameGone -ge 0 -and $resid.Count -eq 0 -and (-not ($hostEver -or $hostAfter)) -and $mainAlive -and $mainFg) "loaderGoneMs=$loaderGone gameGoneMs=$gameGone mainFgMs=$fgMainAt loadingStill=$loadStill hostEver=$($hostEver -or $hostAfter) residualPids=[$($resid -join ',')] mainAlive=$mainAlive mainForeground=$mainFg appPid=$($env.pid)"
 if($loadStill -or (-not $mainAlive)){ throw '门控期间全局Esc未取消loading/main已退，停止重试以便保留失败证据' }
 # Step3 same H retry inject Chona success
 $click2=Invoke-UiaButton ([long]$env.mainW.hwndValue) '注入运行' 10; if(-not $click2){ throw '重试注入不可点击' }; N47 "[$tag] 同一H PID=$($env.pid) 未退出再点注入运行 clicked=$click2"
 $swR=[Diagnostics.Stopwatch]::StartNew(); $rLoad=-1; $rStages=New-Object System.Collections.ArrayList; $lastSt=''; $rHost=-1; $rHostDuring=$false; $rGame=-1; $rOk=$false; $rFirstFocus=$null
 while($swR.ElapsedMilliseconds -lt $RetryTimeoutMs){ $li=Get-R47LoadInfo $env; $hosts=Get-R47HostsOnScreen $env; $games=@(Get-R47Games $env); if($li -and $rLoad -lt 0){$rLoad=$swR.ElapsedMilliseconds; $rFirstFocus=$li.isForeground; Save-R47Shot $env 'retry-loading'}; if($li -and $li.stage -and $li.stage -ne $lastSt){ $lastSt=$li.stage; [void]$rStages.Add([ordered]@{ms=$swR.ElapsedMilliseconds;stage=$li.stage}) }; if($hosts.Count -gt 0 -and $rHost -lt 0){$rHost=$swR.ElapsedMilliseconds}; if($hosts.Count -gt 0 -and $li){$rHostDuring=$true}; if($games.Count -gt 0 -and $rGame -lt 0){$rGame=$swR.ElapsedMilliseconds}; if($rHost -ge 0 -and -not $li){ $rOk=$true; break }; Start-Sleep -Milliseconds 80 }
 $summary.retry=[ordered]@{injectClicked=$click2;sameHAlive=$mainAlive;loadingFirstMs=$rLoad;loadingFirstIsForeground=$rFirstFocus;stages=@($rStages.ToArray());hostOnScreenFirstMs=$rHost;hostOnScreenDuringLoading=$rHostDuring;gameFirstMs=$rGame;success=$rOk;observeMs=$swR.ElapsedMilliseconds}
 Ack47 $checks 'same-H-retry-Chona-loading-host-onscreen-after-ready' ($rOk -and $rLoad -ge 0 -and $rHost -ge 0) "loadingFirstMs=$rLoad hostFirstMs=$rHost hostDuringLoading=$rHostDuring stages=[$(@($rStages|ForEach-Object{$_.ms.ToString()+'ms:'+$_.stage}) -join ' → ')]"
 if(-not $rOk){ throw '同H重试Chona未成功上屏' }; Start-Sleep -Milliseconds 800
 for($i=0;$i -lt 32;$i++){ Start-Sleep -Milliseconds 250; $ov=Get-OverlayWindow $env.pid; if($ov){ $ovEls=@(Get-UiaElements ([long]$ov.hwndValue)); $ovNames=@($ovEls|Where-Object{$_.name -and -not $_.offscreen}|ForEach-Object{$_.name}|Select-Object -Unique); if($ovNames -contains '结束游戏'){ break }; [void](Open-OverlayPanel $env.pid $env.ev ("retry-overlay-attempt$i")) } }
 $rg=@(Get-R47Games $env|ForEach-Object{[int]$_.Id}); $st=Measure-State 'default' $env.pid $rg $env.ev $false; Save-Json (Join-Path $env.ev 'state-retry-default.json') $st 15; $geomOK=($st.host.widthPx -gt 200 -and $st.host.heightPx -gt 150 -and $st.game.insideHostArea -and $st.game.centeredInHostArea -and $st.game.clientWidthPx -gt 150); $summary.retryHost=[ordered]@{overlayNames=$ovNames;hasEndGame=($ovNames -contains '结束游戏');host=@($st.host.leftPx,$st.host.topPx,$st.host.widthPx,$st.host.heightPx);area=@($st.hostArea.leftPx,$st.hostArea.topPx,$st.hostArea.widthPx,$st.hostArea.heightPx);game=@($st.game.leftPx,$st.game.topPx,$st.game.widthPx,$st.game.heightPx,$st.game.clientWidthPx,$st.game.clientHeightPx);inside=$st.game.insideHostArea;centered=$st.game.centeredInHostArea;gamePid=[int]$st.game.pid;geomOK=$geomOK}
 Ack47 $checks 'retry-Chona-host-overlay-endgame-geometry-reasonable' (($ovNames -contains '结束游戏') -and $geomOK) "overlayHasEnd=$($ovNames -contains '结束游戏') geomOK=$geomOK host=$($st.host.widthPx)x$($st.host.heightPx) area=$($st.hostArea.widthPx)x$($st.hostArea.heightPx) game=$($st.game.clientWidthPx)x$($st.game.clientHeightPx) inside=$($st.game.insideHostArea) centered=$($st.game.centeredInHostArea) gamePid=$($st.game.pid)"
 $hw=Get-R47HostWindow $env; $sent=$false; $gameGone2=-1; $hostGone=-1; $fg2=-1; if($hw){ $sent=[CompatTriage.WinProbe]::CloseWindow([IntPtr][long]$hw.hwndValue); $swZ=[Diagnostics.Stopwatch]::StartNew(); while($swZ.Elapsed.TotalSeconds -lt 18){ $gp=@(Get-R47Games $env); $hAlive=[R41Native]::IsWindow([IntPtr][long]$hw.hwndValue); $fgNow=[R41Native]::GetForegroundWindow().ToInt64(); if($gameGone2 -lt 0 -and $gp.Count -eq 0){$gameGone2=[int]$swZ.ElapsedMilliseconds}; if($hostGone -lt 0 -and -not $hAlive){$hostGone=[int]$swZ.ElapsedMilliseconds}; if($fg2 -lt 0 -and $fgNow -eq [long]$env.mainW.hwndValue){$fg2=[int]$swZ.ElapsedMilliseconds}; if($gameGone2 -ge 0 -and $hostGone -ge 0 -and $fg2 -ge 0){break}; Start-Sleep -Milliseconds 80 } }; $env.app.Refresh(); $summary.closeHost=[ordered]@{sent=$sent;gameGoneMs=$gameGone2;hostGoneMs=$hostGone;mainForegroundMs=$fg2;appAlive=(-not $env.app.HasExited);residualChonaRelatedPids=@(Get-R47Games $env|ForEach-Object{[int]$_.Id})}
 Ack47 $checks 'retry-close-host-Chona-ends-own-returns-main-resid0' ($sent -and $gameGone2 -ge 0 -and $hostGone -ge 0 -and $fg2 -ge 0 -and (-not $env.app.HasExited) -and @(Get-R47Games $env).Count -eq 0) "sent=$sent gameGoneMs=$gameGone2 hostGoneMs=$hostGone hostFgMs=$fg2 appAlive=$(-not $env.app.HasExited) residual=[$(@($summary.closeHost.residualChonaRelatedPids) -join ',')]"
 $summary.status='completed'
} catch { $summary.error="$($_.Exception.Message)"; $summary.status='error'; N47 "[$tag] ERROR $($summary.error)" }
finally{
 $summary.checks=@($checks); Save-R47Ev $env $summary
 Stop-R47Force $env; Start-Sleep -Milliseconds 500
 $summary.cleanup=[ordered]@{gtboxPids=@(Get-Process -Name GTBox -ErrorAction SilentlyContinue|ForEach-Object{[int]$_.Id});chonaRelatedPids=@(Get-R47Games $env|ForEach-Object{[int]$_.Id})}; Save-R47Ev $env $summary
 if(-not $env.app.HasExited -or @(Get-R47Games $env).Count -gt 0){ try{ Stop-R47Force $env }catch{} }
 foreach($c in $checks){ Write-Host ("[{0}] {1} :: {2}" -f $(if($c.ok){'PASS'}else{'FAIL'}),$c.id,$c.detail) }; Write-Host ("TAG=$tag status=$($summary.status) error=$($summary.error)")
 if($summary.status -ne 'completed' -or @($checks|Where-Object{-not $_.ok}).Count -gt 0){ exit 1 } else { exit 0 }
}
