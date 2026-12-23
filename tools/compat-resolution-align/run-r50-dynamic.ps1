#requires -Version 5.1
param(
 [string]$OutRoot='H:\File\DeepSeek\gtbox-audit-20261224\r50-dynamic-res',
 [ValidateSet('WOLF','UTW')][string]$Engine='WOLF',
 [int]$NewClientWidth=1280,
 [int]$NewClientHeight=720,
 [string]$Tag='R50-Baseline-H18763-WOLF',
 [switch]$ExpectFixed
)
$ErrorActionPreference='Stop'
. (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) 'r50-common.ps1')
$script:OutRoot=$OutRoot
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Win32R50 {
 [StructLayout(LayoutKind.Sequential)] public struct RECT{public int Left,Top,Right,Bottom;}
 [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hWnd,out RECT r);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd,out RECT r);
 [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd,int X,int Y,int W,int H,bool repaint);
 [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd,IntPtr after,int X,int Y,int cx,int cy,uint flags);
 [DllImport("user32.dll")] public static extern IntPtr SetParent(IntPtr child,IntPtr parent);
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd,int cmd);
 [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
}
'@
function Get-ClientR50([long]$h){ $r=New-Object Win32R50+RECT; [void][Win32R50]::GetClientRect([IntPtr]$h,[ref]$r); return [ordered]@{w=($r.Right-$r.Left);h=($r.Bottom-$r.Top)} }
function Get-WinRectR50([long]$h){ $r=New-Object Win32R50+RECT; [void][Win32R50]::GetWindowRect([IntPtr]$h,[ref]$r); return [ordered]@{l=$r.Left;t=$r.Top;w=($r.Right-$r.Left);h=($r.Bottom-$r.Top)} }
function Set-WidthR50([long]$h){ $w=Get-WinRectR50 $h; [void][Win32R50]::SetWindowPos([IntPtr]$h,[IntPtr]::Zero,0,0,$w,$h,(0x0002 -bor 0x0004 -bor 0x0010)); Start-Sleep -Milliseconds 350 }
function Save-R50Txt($env,$summary){
 $L=New-Object System.Collections.ArrayList
 [void]$L.Add('verifier=r50-dynamic-resolution'); [void]$L.Add("test=$($summary.test)"); [void]$L.Add("status=$($summary.status)"); [void]$L.Add("error=$($summary.error)"); [void]$L.Add("startedAt=$($summary.startedAt)"); [void]$L.Add("finishedAt=$((Get-Date).ToString('o'))"); [void]$L.Add("H.productVersion=$($env.hMeta.productVersion)"); [void]$L.Add("H.sha256=$($env.hMeta.sha256)")
 foreach($k in $summary.Keys){ if($k -in @('verifier','test','status','error','startedAt','events','checks','hMeta')){ continue }; $v=$summary[$k]; if($v -is [string] -or $v -is [int] -or $v -is [long] -or $v -is [double] -or $v -is [bool] -or $null -eq $v){ [void]$L.Add("$k=$v") } else { [void]$L.Add("$k=$($v | ConvertTo-Json -Compress -Depth 4)") } }
 foreach($c in @($summary.checks)){ [void]$L.Add("CHECK $($c.id)=$($c.ok) :: $($c.detail)") }
 [IO.File]::WriteAllText((Join-Path $env.ev 'summary.txt'),($L -join "`n")+"`n",(New-Object System.Text.UTF8Encoding($false)))
 [IO.File]::WriteAllText((Join-Path $env.ev 'events.log'),((@($script:notes) -join "`n")+"`n"),(New-Object System.Text.UTF8Encoding($false)))
 [IO.File]::WriteAllText((Join-Path $env.ev 'checks.txt'),((@($summary.checks)|ForEach-Object{"$($_.id)=$($_.ok) :: $($_.detail)"}) -join "`n"),(New-Object System.Text.UTF8Encoding($false)))
 Write-Host "[SAVED] $(Join-Path $env.ev 'summary.txt')"
}
$isWolf=($Engine -eq 'WOLF')
if($isWolf){ $env=New-R47Env $Tag 'E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe' 'E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12' '' '変態兎頭巾' 'WOLF' } else { $env=New-R47Env $Tag 'E:\Other\Game\魔女的侵袭\库洛的房间\PC\UTW_Gothic_KurosRoom_Ver_0_5_2\UTW_Gothic\Binaries\Win64\UTW_Gothic-Win64-Shipping.exe' 'E:\Other\Game\魔女的侵袭\库洛的房间\PC\UTW_Gothic_KurosRoom_Ver_0_5_2\UTW_Gothic\Binaries\Win64' '' 'UTW Kuros Room 0.5.2 (Unreal Shipping)' 'UTW' }
$checks=New-Object System.Collections.ArrayList
$summary=[ordered]@{test="dynamic-resize-then-align-$Engine";engine=$Engine;status='pending';error='';startedAt=(Get-Date).ToString('o');targetNewClient="$NewClientWidth×$NewClientHeight";checks=@();childHwnd='';initialClient='';afterResizeBeforeAlign='';afterSetWindowPosActual='';alignState=@{};afterAlignActualClient='';alignLogLines=@();gapEvidence=@{};restore=@{};closeHost=@{};cleanup=@{}}
$env.ownedGame=@(); $gpList=@(); $childHwnd=0; $childIntPtr=[IntPtr]::Zero; $hostW=$null; $summaryOk=$false
try{
 if(@(Get-Process -Name GTBox -ErrorAction SilentlyContinue).Count -gt 0){ throw '已有GTBox运行，拒绝并发' }
 if(@(Get-Process -Name 'Game','UTW_Gothic-Win64-Shipping' -ErrorAction SilentlyContinue).Count -gt 0){ throw '已有目标游戏进程运行，拒绝并发' }
 Start-R47H $env
 $click=Invoke-UiaButton ([long]$env.mainW.hwndValue) '注入运行' 10; if(-not $click){ throw '注入运行不可点击' }; N47 "[$($env.tag)] 点注入运行 clicked=$click"
 # wait host ready on screen & embedded own game window
 $sw=[Diagnostics.Stopwatch]::StartNew(); $hostReady=$false; $child=$null; $gamePids=@()
 while($sw.Elapsed.TotalSeconds -lt 40){
  $ws=@(Get-WinInfoList $env.pid); $hw=@($ws|Where-Object{$_.title -like 'GTBox · *' -and $_.title -notmatch '启动加载|加载窗口'})|Select-Object -First 1; $li=Get-R47Loading $env
  if($hw -and -not $li -and @(Get-R47HostsOnScreen $env).Count -gt 0){
   $games=@(Get-Process -ErrorAction SilentlyContinue | Where-Object { try{ $_.Path -and ([IO.Path]::GetFullPath($_.Path)).StartsWith($env.cfg.gameRoot.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) }catch{$false} }); $pids=@($games|ForEach-Object{[int]$_.Id});
   if($pids.Count -gt 0){ $desc=@([CompatAspect.WinAspect]::Descendants([long]$hw.hwndValue)); $gk=@($desc|Where-Object{$_.visible -and ($pids -contains [int]$_.pid) -and $_.rect[2] -gt 100 -and $_.rect[3] -gt 80 -and $_.cls -ne 'Static'}|Sort-Object @{Expression={$_.rect[2]*$_.rect[3]};Descending=$true}); if($gk.Count -gt 0){ $hostW=$hw; $child=$gk[0]; $gamePids=$pids; $hostReady=$true; break } }
  }; Start-Sleep -Milliseconds 80
 }
 if(-not $hostReady -or -not $child){ throw '未等到宿主上屏与嵌入自有游戏子窗' }
 $childHwnd=[long]$child.hwndValue; $childIntPtr=[IntPtr]$childHwnd; $env.ownedGame=$gamePids; $summary.childHwnd=$child.hwnd; $summary.childPid=[int]$child.pid; $summary.childClass=$child.cls; $summary.childTitle=$child.title; N47 "[$($env.tag)] host ready t+$($sw.ElapsedMilliseconds)ms host=$($hostW.hwnd) child=$($child.hwnd) pid=$($child.pid) cls=$($child.cls) title='$($child.title)'"
 Start-Sleep -Milliseconds 900
 # expand overlay for later align click/screenshots
 [void](Open-OverlayPanel $env.pid $env.ev 'open'); Start-Sleep -Milliseconds 400
 Save-DesktopFile (Join-Path $env.ev 'S-desktop-before-resize.png'); Save-ShotFile $hostW.hwndValue (Join-Path $env.ev 'S-host-before-resize.png')
 $cc0=Get-ClientR50 $childHwnd; $wr0=Get-WinRectR50 $childHwnd; $origOuterW=$wr0.w; $origOuterH=$wr0.h; $summary.initialClient="$($cc0.w)×$($cc0.h)"; $summary.initialOuter="$($wr0.w)×$($wr0.h)"; $summary.initialChildWindowRect="$($wr0.l),$($wr0.t),$($wr0.w)x$($wr0.h)"
 $st0=Measure-State 'before' $env.pid $gamePids $env.ev $false; $summary.beforeMeasure=[ordered]@{host="$($st0.host.widthPx)×$($st0.host.heightPx)";area="$($st0.hostArea.widthPx)×$($st0.hostArea.heightPx)";gameClient="$($st0.game.clientWidthPx)×$($st0.game.clientHeightPx)"}
 Ack47 $checks 'normal-self-start-host-ready-embedded-own-game' ($hostReady -and $child.pid -and ($gamePids -contains [int]$child.pid) -and $cc0.w -gt 300 -and $cc0.h -gt 200) "host=$($hostW.hwnd) child=$($child.hwnd) pid=$($child.pid) GetClientRect=$($cc0.w)×$($cc0.h) outer=$($wr0.w)×$($wr0.h) beforeHost=$($summary.beforeMeasure.host) beforeArea=$($summary.beforeMeasure.area)"
 # compute nonclient deltas and SetWindowPos/MoveWindow to target client while keeping position; verify GetClientRect
 $extraW=$wr0.w-$cc0.w; $extraH=$wr0.h-$cc0.h; $targetOuterW=$NewClientWidth+$extraW; $targetOuterH=$NewClientHeight+$extraH; $summary.nonClientEstimate="$extraW×$extraH"; $summary.targetOuter="$targetOuterW×$targetOuterH"
 $snaps=New-Object System.Collections.ArrayList; for($i=0;$i -lt 4;$i++){ [void][Win32R50]::SetWindowPos($childIntPtr,[IntPtr]::Zero,0,0,$targetOuterW,$targetOuterH,(0x0002 -bor 0x0004 -bor 0x0010)); Start-Sleep -Milliseconds 450; $ci=Get-ClientR50 $childHwnd; $wi=Get-WinRectR50 $childHwnd; [void]$snaps.Add("try$($i+1): client=$($ci.w)x$($ci.h) outer=$($wi.w)x$($wi.h) at=$($wi.l),$($wi.t)"); if($ci.w -eq $NewClientWidth -and $ci.h -eq $NewClientHeight){ break } }
 $cc1=Get-ClientR50 $childHwnd; $wr1=Get-WinRectR50 $childHwnd; $summary.afterResizeBeforeAlign="$($cc1.w)×$($cc1.h)"; $summary.afterSetWindowPosActual="$($cc1.w)×$($cc1.h)"; $summary.resizeSnaps=@($snaps.ToArray()); $summary.resizedOuter="$($wr1.w)×$($wr1.h)"; $summary.resizedAt="$($wr1.l),$($wr1.t)"
 Save-DesktopFile (Join-Path $env.ev 'S-desktop-after-resize.png'); Save-ShotFile $hostW.hwndValue (Join-Path $env.ev 'S-host-after-resize.png')
 $st1=Measure-State 'resized' $env.pid $gamePids $env.ev $false; $summary.resizedMeasure=[ordered]@{host="$($st1.host.widthPx)×$($st1.host.heightPx)";area="$($st1.hostArea.widthPx)×$($st1.hostArea.heightPx)";gameClient="$($st1.game.clientWidthPx)×$($st1.game.clientHeightPx)"}
 Ack47 $checks 'child-hwnd-resized-to-target-new-client-via-SetWindowPos-verified-GetClientRect' ($cc1.w -eq $NewClientWidth -and $cc1.h -eq $NewClientHeight) "targetClient=$NewClientWidth×$NewClientHeight actualGetClientRect=$($cc1.w)×$($cc1.h) outer=$($wr1.w)×$($wr1.h) snaps=[$($snaps -join '; ')] MeasureStateGame=$($summary.resizedMeasure.gameClient)"
 if(-not ($cc1.w -eq $NewClientWidth -and $cc1.h -eq $NewClientHeight)){ throw "SetWindowPos后GetClientRect未达到目标($($cc1.w)×$($cc1.h))" }
 # real click align
 $act=Click-OverlayAction $env.pid $env.ev '对齐游戏分辨率' 'align' $false; if(-not $act.clicked){ throw "对齐点击失败：$($act.reason)" }; N47 "[$($env.tag)] 已真实点击 对齐游戏分辨率 clicked=$($act.clicked)"
 Start-Sleep -Milliseconds 1700; $st2=Measure-State 'after-align' $env.pid $gamePids $env.ev $false; $cc2=Get-ClientR50 $childHwnd
 $logLines=@(); foreach($lf in @(Get-ChildItem (Join-Path $env.data 'logs') -File -ErrorAction SilentlyContinue)){ $logLines+=@(Get-Content -LiteralPath $lf.FullName -Encoding UTF8 -ErrorAction SilentlyContinue) }; Write-Utf8 (Join-Path $env.ev 'hostlog.txt') ((($logLines|ForEach-Object{[string]$_}) -join "`n")+"`n"); $alignLines=@($logLines|Where-Object{$_ -match '已对齐游戏分辨率'}|ForEach-Object{[string]$_}|Select-Object -Last 4)
 $summary.alignState=[ordered]@{host="$($st2.host.widthPx)×$($st2.host.heightPx)";hostRect="$($st2.host.leftPx),$($st2.host.topPx),$($st2.host.widthPx)x$($st2.host.heightPx)";area="$($st2.hostArea.widthPx)×$($st2.hostArea.heightPx)";areaRect="$($st2.hostArea.leftPx),$($st2.hostArea.topPx),$($st2.hostArea.widthPx)x$($st2.hostArea.heightPx)";gameClient="$($st2.game.clientWidthPx)×$($st2.game.clientHeightPx)";gameOuter="$($st2.game.widthPx)×$($st2.game.heightPx)";inside=[bool]$st2.game.insideHostArea;centered=[bool]$st2.game.centeredInHostArea;samePx=[bool]$st2.game.samePixelsAsHostArea}
 $summary.afterAlignActualClient="$($cc2.w)×$($cc2.h)"; $summary.alignLogLines=@($alignLines)
 Save-DesktopFile (Join-Path $env.ev 'S-desktop-after-align.png'); Save-ShotFile $hostW.hwndValue (Join-Path $env.ev 'S-host-after-align.png')
 if($Engine -eq 'UTW'){ $oldArea=($st2.hostArea.widthPx -eq 1520 -and $st2.hostArea.heightPx -eq 825); $oldHost=($st2.host.widthPx -eq 1536 -and $st2.host.heightPx -eq 863); $oldLabel='oldHost1536x863_oldArea1520x825' } else { $oldArea=($st2.hostArea.widthPx -eq 960 -and $st2.hostArea.heightPx -eq 540); $oldHost=($st2.host.widthPx -eq 976 -and $st2.host.heightPx -eq 578); $oldLabel='oldHost976x578_oldArea960x540' }
 $summary.gapEvidence=[ordered]@{targetChildGetClientBeforeClick="$($cc1.w)×$($cc1.h)";afterAlignHost="$($st2.host.widthPx)×$($st2.host.heightPx)";afterAlignArea="$($st2.hostArea.widthPx)×$($st2.hostArea.heightPx)";afterAlignActualChildClient="$($cc2.w)×$($cc2.h)";oldExpectedLabel=$oldLabel;oldHostMatch=$oldHost;oldAreaMatch=$oldArea;gapDetected=($oldHost -and $oldArea)}
 $expHostW=if($NewClientWidth -eq 1280 -and $NewClientHeight -eq 720){1296}elseif($NewClientWidth -eq 1024 -and $NewClientHeight -eq 768){1040}else{$NewClientWidth+16}; $expHostH=if($NewClientWidth -eq 1280 -and $NewClientHeight -eq 720){758}elseif($NewClientWidth -eq 1024 -and $NewClientHeight -eq 768){806}else{$NewClientHeight+38}
 $fixedOK=($st2.host.widthPx -eq $expHostW -and $st2.host.heightPx -eq $expHostH -and $st2.hostArea.widthPx -eq $NewClientWidth -and $st2.hostArea.heightPx -eq $NewClientHeight -and $st2.game.clientWidthPx -eq $NewClientWidth -and $st2.game.clientHeightPx -eq $NewClientHeight -and $st2.game.insideHostArea -and $st2.game.centeredInHostArea -and $st2.game.samePixelsAsHostArea)
 $fixedLogOK=(($alignLines -join ' ') -match ("游戏\s*$NewClientWidth×$NewClientHeight"))
 $summary.gapEvidence.fixedExpectedHost="$expHostW×$expHostH"; $summary.gapEvidence.fixedExpectedArea="$NewClientWidth×$NewClientHeight"; $summary.gapEvidence.fixedGeometryOK=$fixedOK; $summary.gapEvidence.fixedLogMentionsNewClient=$fixedLogOK
 if($ExpectFixed){ Ack47 $checks "fixed-align-uses-current-resized-client-$($NewClientWidth)x$($NewClientHeight)" ($act.clicked -and $fixedOK -and $fixedLogOK) "clicked=$($act.clicked) targetNewClient=$($NewClientWidth)x$($NewClientHeight) actualGetClientBeforeClick=$($cc1.w)x$($cc1.h) afterAlignHost=$($st2.host.widthPx)x$($st2.host.heightPx) expectedHost=${expHostW}x${expHostH} afterAlignArea=$($st2.hostArea.widthPx)x$($st2.hostArea.heightPx) expectedArea=${NewClientWidth}x${NewClientHeight} gameClient=$($st2.game.clientWidthPx)x$($st2.game.clientHeightPx) inside=$($st2.game.insideHostArea) centered=$($st2.game.centeredInHostArea) samePx=$($st2.game.samePixelsAsHostArea) logMentionsNew=$fixedLogOK alignLog=[$($alignLines -join ' || ')]" } else { Ack47 $checks 'real-align-click-baseline-uses-old-cached-size-not-new-resized-client' ($act.clicked -and $oldHost -and $oldArea) ("clicked=$($act.clicked) targetNewClientBeforeClick=$($cc1.w)x$($cc1.h) afterAlignHost=$($st2.host.widthPx)x$($st2.host.heightPx) afterAlignArea=$($st2.hostArea.widthPx)x$($st2.hostArea.heightPx) afterAlignActualChildClient=$($cc2.w)x$($cc2.h) inside=$($st2.game.insideHostArea) centered=$($st2.game.centeredInHostArea) samePx=$($st2.game.samePixelsAsHostArea) alignLog=[$($alignLines -join ' || ')]") }
 # restore child to original client/outer before closing (normal cleanup)
 $wrNow=Get-WinRectR50 $childHwnd; [void][Win32R50]::SetWindowPos($childIntPtr,[IntPtr]::Zero,0,0,$origOuterW,$origOuterH,(0x0002 -bor 0x0004 -bor 0x0010)); Start-Sleep -Milliseconds 400; $ccR=Get-ClientR50 $childHwnd; $summary.restore=[ordered]@{restoredClient="$($ccR.w)×$($ccR.h)";restoredOuterTarget="$($origOuterW)×$($origOuterH)";originalClient="$($cc0.w)×$($cc0.h)"}
 Ack47 $checks 'restore-child-client-back-to-original' ($ccR.w -eq $cc0.w -and $ccR.h -eq $cc0.h) "restoredGetClientRect=$($ccR.w)x$($ccR.h) (original=$($cc0.w)x$($cc0.h))"
 # close host normally so H ends its own game, then verify
 $hNow=Get-HostWindow $env.pid; $sent=$false; if($hNow){ $sent=[CompatTriage.WinProbe]::CloseWindow([IntPtr][long]$hNow.hwndValue) }; $swc=[Diagnostics.Stopwatch]::StartNew(); $gameGone=-1; $hostGone=-1; $fgMs=-1; while($swc.Elapsed.TotalSeconds -lt 18){ $gp=@(Get-R47Games $env); $hAlive=($null -ne (Get-HostWindow $env.pid)); $fg=[R41Native]::GetForegroundWindow(); if($gameGone -lt 0 -and $gp.Count -eq 0){$gameGone=[int]$swc.ElapsedMilliseconds}; if($hostGone -lt 0 -and -not $hAlive){$hostGone=[int]$swc.ElapsedMilliseconds}; if($fgMs -lt 0 -and $fg.ToInt64() -eq [long]$env.mainW.hwndValue){$fgMs=[int]$swc.ElapsedMilliseconds}; if($gameGone -ge 0 -and $hostGone -ge 0 -and $fgMs -ge 0){break}; Start-Sleep -Milliseconds 85 }; $env.app.Refresh(); $summary.closeHost=[ordered]@{sent=$sent;gameGoneMs=$gameGone;hostGoneMs=$hostGone;mainForegroundMs=$fgMs;appAlive=(-not $env.app.HasExited);residualPids=@(Get-R47Games $env|ForEach-Object{[int]$_.Id})}
 Ack47 $checks 'normal-close-host-ends-own-game-returns-main-resid0' ($sent -and $gameGone -ge 0 -and $hostGone -ge 0 -and $fgMs -ge 0 -and (-not $env.app.HasExited) -and @(Get-R47Games $env).Count -eq 0) "sent=$sent gameGoneMs=$gameGone hostGoneMs=$hostGone mainFgMs=$fgMs appAlive=$(-not $env.app.HasExited) residual=[$(@($summary.closeHost.residualPids) -join ',')]"
 $summary.status='completed'
} catch { $summary.error="$($_.Exception.Message)"; $summary.status='error'; N47 "[$($env.tag)] ERROR $($summary.error)" }
finally{
 $summary.checks=@($checks); Save-R50Txt $env $summary
 # cleanup separate & safe: if own H/game still alive: detach child top-level before killing H to avoid hidden orphan; prefer normal close already done
 foreach($p in @(Get-R47Games $env)){ try{ [void][Win32R50]::SetParent([IntPtr][long]$p.MainWindowHandle,[IntPtr]::Zero); [void][Win32R50]::ShowWindow([IntPtr][long]$p.MainWindowHandle,5) }catch{} }
 if($env.app -and -not $env.app.HasExited){ try{ $h=Get-HostWindow $env.pid; if($h){ [void][CompatTriage.WinProbe]::CloseWindow([IntPtr][long]$h.hwndValue); Start-Sleep -Milliseconds 1200 } }catch{}; try{ if(-not $env.app.HasExited){ Stop-Process -Id $env.pid -Force -ErrorAction SilentlyContinue } }catch{} }
 Start-Sleep -Milliseconds 300; foreach($p in @(Get-R47Games $env)){ try{ Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }catch{} }; Start-Sleep -Milliseconds 400
 $summary.cleanup=[ordered]@{gtboxPids=@(Get-Process -Name GTBox -ErrorAction SilentlyContinue|ForEach-Object{[int]$_.Id});gamePids=@(Get-R47Games $env|ForEach-Object{[int]$_.Id})}; Save-R50Txt $env $summary
 foreach($c in $checks){ Write-Host ("[{0}] {1} :: {2}" -f $(if($c.ok){'PASS'}else{'FAIL'}),$c.id,$c.detail) }; Write-Host ("TAG=$($env.tag) status=$($summary.status) error=$($summary.error)")
 if($summary.status -ne 'completed' -or @($checks|Where-Object{-not $_.ok}).Count -gt 0){ exit 1 } else { exit 0 }
}
