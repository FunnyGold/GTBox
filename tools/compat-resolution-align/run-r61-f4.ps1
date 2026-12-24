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
. (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) 'r61-common.ps1')
$script:OutRoot=$OutRoot
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Win32R50 {
 [StructLayout(LayoutKind.Sequential)] public struct RECT{public int Left,Top,Right,Bottom;}
 [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hWnd,out RECT r);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd,out RECT r);
 [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd,int X,int Y,int W,int H,bool repaint);
 [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd,IntPtr after,int X,int Y,int cx,int cy,uint flags);
 [DllImport("user32.dll")] public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
 [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd,int nIndex);
 [DllImport("user32.dll")] public static extern IntPtr GetWindowLongPtr(IntPtr hWnd,int nIndex);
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

 [void](New-Item -ItemType Directory -Force -Path $env.ev)
 $gameTopBefore=@(Get-ChildItem -LiteralPath $env.cfg.gameRoot -File -Force -ErrorAction SilentlyContinue | Sort-Object Name | ForEach-Object { "$($_.Name)|$($_.Length)|$($_.LastWriteTimeUtc.ToString('o'))" })
 [IO.File]::WriteAllText((Join-Path $env.ev 'gamefiles-before.txt'),((@($gameTopBefore) -join "`n")+"`n"),(New-Object System.Text.UTF8Encoding($false)))
 N47 "[$($env.tag)] 游戏目录顶层文件快照before count=$(@($gameTopBefore).Count) dir=$($env.cfg.gameRoot)"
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
 # ----- WOLF real F4 one-shot cautious test -----
 $style0=[Win32R50]::GetWindowLong($childIntPtr,-16); $ex0=[Win32R50]::GetWindowLongPtr($childIntPtr,-20).ToInt64()
 $gp0=@($gamePids)|ForEach-Object{Get-Process -Id $_ -ErrorAction SilentlyContinue}|Select-Object -First 1; $resp0=if($gp0){[bool]$gp0.Responding}else{$false}
 $summary.preF4=[ordered]@{client="$($cc0.w)×$($cc0.h)";outer="$($wr0.w)×$($wr0.h)";outerAt="$($wr0.l),$($wr0.t)";style=('0x{0:X}' -f $style0);exStyle=('0x{0:X}' -f $ex0);responding=$resp0;host="$($hostW.rect[0]),$($hostW.rect[1]),$($hostW.rect[2])x$($hostW.rect[3])";beforeMeasureHost=$($summary.beforeMeasure.host);beforeMeasureArea=$($summary.beforeMeasure.area);beforeMeasureGame=$($summary.beforeMeasure.gameClient)}
 Ack47 $checks 'pre-F4-default-follow-game-960x540-style-responding-recorded' ($cc0.w -eq 960 -and $cc0.h -eq 540 -and $resp0) "GetClientRect=$($cc0.w)x$($cc0.h) outer=$($wr0.w)x$($wr0.h) style=$('0x{0:X}' -f $style0) exStyle=$('0x{0:X}' -f $ex0) responding=$resp0 MeasureStateBefore=$($summary.beforeMeasure.gameClient)/host=$($summary.beforeMeasure.host)/area=$($summary.beforeMeasure.area)"
 Save-DesktopFile (Join-Path $env.ev 'S-desktop-before-F4.png'); Save-ShotFile $hostW.hwndValue (Join-Path $env.ev 'S-host-before-F4.png')
 # ensure game focus: activate host top-level (overlay expanded earlier); check foreground; do NOT use Alt+F4
 try{ [void][Win32R50]::ShowWindow([long]$hostW.hwndValue,9) }catch{}
 $actW=[CompatTriage.WinProbe]::ActivateWindow([IntPtr][long]$hostW.hwndValue); Start-Sleep -Milliseconds 450
 $fgB=[R41Native]::GetForegroundWindow(); if($fgB.ToInt64() -ne [long]$hostW.hwndValue){ Start-Sleep -Milliseconds 250; $actW=[CompatTriage.WinProbe]::ActivateWindow([IntPtr][long]$hostW.hwndValue); Start-Sleep -Milliseconds 350; $fgB=[R41Native]::GetForegroundWindow() }
 $fgBefore=('0x{0:X}' -f $fgB.ToInt64()); $fgIsHost=($fgB.ToInt64() -eq [long]$hostW.hwndValue); $summary.focusBeforeF4="activatedHost=$actW foreground=$fgBefore hostHwnd=$($hostW.hwnd) foregroundIsHost=$fgIsHost childHwnd=$($child.hwnd)"
 N47 "[$($env.tag)] F4前焦点: $($summary.focusBeforeF4)"
 # real keyboard VK_F4 once only (no Alt); keybd_event down/up
 $tF4=[Diagnostics.Stopwatch]::StartNew(); [Win32R50]::keybd_event([byte]0x73,[byte]0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 55; [Win32R50]::keybd_event([byte]0x73,[byte]0,2,[UIntPtr]::Zero); $f4SentAt=Get-Date
 $summary.f4Sent=[ordered]@{vk='VK_F4 0x73';via='Win32 keybd_event down/up once';altUsed=$false;sentAt=$f4SentAt.ToString('HH:mm:ss.fff');foregroundAtSend=$fgBefore;foregroundIsHost=$fgIsHost}
 N47 "[$($env.tag)] 已真实发送 VK_F4 一次（keybd_event，无Alt）at=$($f4SentAt.ToString('HH:mm:ss.fff')) foreground=$fgBefore host=$($hostW.hwnd)"
 $obsF=New-Object System.Collections.ArrayList; $prevSig=''; $changedClientAt=-1; $firstChange=''; $dialogsSeen=@(); $ovSeenAfter=$false
 while($tF4.Elapsed.TotalSeconds -lt 4.15){
  $ms=[int]$tF4.ElapsedMilliseconds; $ci=Get-ClientR50 $childHwnd; $wi=Get-WinRectR50 $childHwnd; $sty=[Win32R50]::GetWindowLong($childIntPtr,-16); $exs=[Win32R50]::GetWindowLongPtr($childIntPtr,-20).ToInt64(); $gp=@(Get-Process -Name Game -ErrorAction SilentlyContinue); $gr=@($gp|Where-Object{ try{ $_.Path -and ([IO.Path]::GetFullPath($_.Path)).StartsWith($env.cfg.gameRoot.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) }catch{$false} }); $resp=if($gr.Count -gt 0){[bool]$gr[0].Responding}else{$false}; $fg=[R41Native]::GetForegroundWindow(); $ovNow=Get-OverlayWindow $env.pid; if($ovNow){$ovSeenAfter=$true}; $dialogs=@(Get-WinInfoList $env.pid | Where-Object { $_.title -ne 'GTBox — 游戏翻译工作台' -and $_.title -ne 'GTBox 覆盖层' -and $_.title -notlike 'GTBox · *' -and [long]$_.hwndValue -ne [long]$env.mainW.hwndValue }); foreach($dd in $dialogs){ if($dialogsSeen -notcontains "$($dd.title)|$($dd.cls)"){ $dialogsSeen+="$($dd.title)|$($dd.cls)" } }; $sig="client=$($ci.w)x$($ci.h) outer=$($wi.w)x$($wi.h) at=$($wi.l),$($wi.t) style=$('0x{0:X}' -f $sty) ex=$('0x{0:X}' -f $exs) resp=$resp fg=$('0x{0:X}' -f $fg.ToInt64()) overlay=$($null -ne $ovNow) dialogs=$($dialogs.Count) gameCount=$($gr.Count)"
  if($sig -ne $prevSig){ [void]$obsF.Add("${ms}ms $sig"); $prevSig=$sig }
  if($changedClientAt -lt 0 -and ($ci.w -ne $cc0.w -or $ci.h -ne $cc0.h -or $wi.w -ne $wr0.w -or $wi.h -ne $wr0.h -or $sty -ne $style0)){ $changedClientAt=$ms; $firstChange=$sig }
  Start-Sleep -Milliseconds 110
 }
 $ccF=Get-ClientR50 $childHwnd; $wrF=Get-WinRectR50 $childHwnd; $styleF=[Win32R50]::GetWindowLong($childIntPtr,-16); $exF=[Win32R50]::GetWindowLongPtr($childIntPtr,-20).ToInt64(); $gpF=@(Get-Process -Name Game -ErrorAction SilentlyContinue|Where-Object{ try{ $_.Path -and ([IO.Path]::GetFullPath($_.Path)).StartsWith($env.cfg.gameRoot.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) }catch{$false} }); $respF=if($gpF.Count -gt 0){[bool]$gpF[0].Responding}else{$false}; $fgF=[R41Native]::GetForegroundWindow(); $ovF=Get-OverlayWindow $env.pid; $hostNow=Get-WinInfoList $env.pid | Where-Object { $_.title -eq "GTBox · 変態兎頭巾" -or $_.title -like 'GTBox · *' -and $_.title -notmatch '启动加载' } | Select-Object -First 1
 $changed=($ccF.w -ne $cc0.w -or $ccF.h -ne $cc0.h -or $wrF.w -ne $wr0.w -or $wrF.h -ne $wr0.h -or $styleF -ne $style0 -or $exF -ne $ex0)
 $summary.afterF4=[ordered]@{observationMs=[int]$tF4.ElapsedMilliseconds;client="$($ccF.w)×$($ccF.h)";outer="$($wrF.w)×$($wrF.h)";outerAt="$($wrF.l),$($wrF.t)";style=('0x{0:X}' -f $styleF);exStyle=('0x{0:X}' -f $exF);responding=$respF;foreground=('0x{0:X}' -f $fgF.ToInt64());overlayPresent=($null -ne $ovF);dialogsSeen=@($dialogsSeen);changed=$changed;firstChangeAtMs=$changedClientAt;firstChange=$firstChange;gameProcessCount=@($gpF).Count;hostAlive=($null -ne $hostNow);hAppAlive=(-not $env.app.HasExited)}
 Save-DesktopFile (Join-Path $env.ev 'S-desktop-after-F4.png'); Save-ShotFile $hostW.hwndValue (Join-Path $env.ev 'S-host-after-F4.png')
 N47 "[$($env.tag)] F4后4.15s观察: client=$($ccF.w)x$($ccF.h) outer=$($wrF.w)x$($wrF.h) at=$($wrF.l),$($wrF.t) style=$('0x{0:X}' -f $styleF) ex=$('0x{0:X}' -f $exF) changed=$changed firstChangeAtMs=$changedClientAt responding=$respF gameCount=$(@($gpF).Count) foreground=$('0x{0:X}' -f $fgF.ToInt64()) overlay=$($null -ne $ovF) dialogs=[$($dialogsSeen -join ';')] HAlive=$(-not $env.app.HasExited)"
 Write-Utf8 (Join-Path $env.ev 'f4-observation.txt') ((@($obsF) -join "`n")+"`n")
 Ack47 $checks 'real-VK-F4-once-keybd_event-no-Alt-recorded' ($summary.f4Sent.sentAt.Length -gt 0 -and -not $summary.f4Sent.altUsed) "VK=0x73 via=keybd_event down/up sentOnce=True altUsed=False foregroundAtSend=$fgBefore foregroundIsHost=$fgIsHost"
 Ack47 $checks 'F4-outcome-observed-4s-H-alive-game-responding-no-dialogs-crash' (($null -ne $hostNow) -and (-not $env.app.HasExited) -and $respF -and @($dialogsSeen).Count -eq 0) "obsMs=$($summary.afterF4.observationMs) changed=$changed client=$($ccF.w)x$($ccF.h) outer=$($wrF.w)x$($wrF.h) style=$('0x{0:X}' -f $styleF) responding=$respF gameCount=$(@($gpF).Count) HAlive=$(-not $env.app.HasExited) overlay=$($null -ne $ovF) dialogs=[$($dialogsSeen -join ';')]"
 # collect logs (main hostlog)
 $logLines=@(); foreach($lf in @(Get-ChildItem (Join-Path $env.data 'logs') -File -ErrorAction SilentlyContinue)){ $logLines+=@(Get-Content -LiteralPath $lf.FullName -Encoding UTF8 -ErrorAction SilentlyContinue) }; [IO.File]::WriteAllText((Join-Path $env.ev 'hostlog.txt'),(((@($logLines)|ForEach-Object{[string]$_}) -join "`n")+"`n"),(New-Object System.Text.UTF8Encoding($false)))
 $selfF4=@($logLines|Where-Object{$_ -match '自行改变分辨率|游戏自行|检测到.*分辨率'}|ForEach-Object{[string]$_}|Select-Object -Last 6); $summary.selfResizeLogAfterF4=@($selfF4); N47 "[$($env.tag)] F4后主日志自改行=[$($selfF4 -join ' || ')]"
 if($changed -and $respF -and @($dialogsSeen).Count -eq 0){
  Ack47 $checks 'F4-changed-client-and-normal-responding' $true "preClient=$($cc0.w)x$($cc0.h) -> afterClient=$($ccF.w)x$($ccF.h); preOuter=$($wr0.w)x$($wr0.h) -> afterOuter=$($wrF.w)x$($wrF.h); style=$('0x{0:X}' -f $style0)->$('0x{0:X}' -f $styleF); responding=$respF"
  $act=Click-OverlayAction $env.pid $env.ev '对齐游戏分辨率' 'align-after-f4' $false; N47 "[$($env.tag)] F4后真实点对齐 clicked=$($act.clicked) reason=$($act.reason)"; Start-Sleep -Milliseconds 1800; $st2=Measure-State 'after-align-f4' $env.pid $gamePids $env.ev $false; $cc2=Get-ClientR50 $childHwnd
  $expHW=$ccF.w+16; $expHH=$ccF.h+38; $okA=($act.clicked -and $st2.host.widthPx -eq $expHW -and $st2.host.heightPx -eq $expHH -and $st2.hostArea.widthPx -eq $ccF.w -and $st2.hostArea.heightPx -eq $ccF.h -and $st2.game.clientWidthPx -eq $ccF.w -and $st2.game.clientHeightPx -eq $ccF.h -and $st2.game.insideHostArea -and $st2.game.centeredInHostArea -and $st2.game.samePixelsAsHostArea)
  $summary.f4Align=[ordered]@{clicked=$act.clicked;host="$($st2.host.widthPx)×$($st2.host.heightPx)";expectedHost="$expHW×$expHH";area="$($st2.hostArea.widthPx)×$($st2.hostArea.heightPx)";game="$($st2.game.clientWidthPx)×$($st2.game.clientHeightPx)";actualChild="$($cc2.w)×$($cc2.h)";inside=[bool]$st2.game.insideHostArea;centered=[bool]$st2.game.centeredInHostArea;samePx=[bool]$st2.game.samePixelsAsHostArea}
  Save-DesktopFile (Join-Path $env.ev 'S-desktop-after-F4-align.png'); Save-ShotFile $hostW.hwndValue (Join-Path $env.ev 'S-host-after-F4-align.png')
  Ack47 $checks 'align-after-real-F4-follows-new-client-normal-inside-centered-samePx' $okA "clicked=$($act.clicked) newClient=$($ccF.w)x$($ccF.h) host=$($st2.host.widthPx)x$($st2.host.heightPx) expectedHost=${expHW}x${expHH} area=$($st2.hostArea.widthPx)x$($st2.hostArea.heightPx) game=$($st2.game.clientWidthPx)x$($st2.game.clientHeightPx) actualChild=$($cc2.w)x$($cc2.h) inside=$($st2.game.insideHostArea) centered=$($st2.game.centeredInHostArea) samePx=$($st2.game.samePixelsAsHostArea)"
  $act2=Click-OverlayAction $env.pid $env.ev '对齐游戏分辨率' 'align-after-f4-idempotent' $false; Start-Sleep -Milliseconds 1300; $st3=Measure-State 'after-align-f4-idempotent' $env.pid $gamePids $env.ev $false; $okB=($act2.clicked -and $st3.host.widthPx -eq $st2.host.widthPx -and $st3.host.heightPx -eq $st2.host.heightPx -and $st3.hostArea.widthPx -eq $st2.hostArea.widthPx -and $st3.hostArea.heightPx -eq $st2.hostArea.heightPx -and $st3.game.clientWidthPx -eq $st2.game.clientWidthPx -and $st3.game.clientHeightPx -eq $st2.game.clientHeightPx)
  Ack47 $checks 'align-after-real-F4-again-idempotent' $okB "clicked=$($act2.clicked) host1=$($st2.host.widthPx)x$($st2.host.heightPx) host2=$($st3.host.widthPx)x$($st3.host.heightPx) area=$($st3.hostArea.widthPx)x$($st3.hostArea.heightPx) game=$($st3.game.clientWidthPx)x$($st3.game.clientHeightPx)"
 } elseif(-not $changed){
  Ack47 $checks 'F4-no-client-outer-style-change-one-shot-not-applicable' $true "one VK_F4 sent; after 4150ms client $($cc0.w)x$($cc0.h) unchanged; outer $($wr0.w)x$($wr0.h); style unchanged; responding=$respF; no more F4 pressed; recorded as no geometry change/not applicable"
 } else {
  Ack47 $checks 'F4-changed-abnormal-or-nonresponding-stopped-safely' (-not $changed) "F4 changed but abnormal/nonresponding/dialog: changed=$changed responding=$respF dialogs=[$($dialogsSeen -join ';')] client=$($ccF.w)x$($ccF.h) outer=$($wrF.w)x$($wrF.h) style=$('0x{0:X}' -f $styleF); stopped no more F4, preserve evidence and normal close"
 }
 # normal close host (no more F4); do NOT SetWindowPos restore artificially on F4 outcome (we did not modify child ourselves)
 $hNow=Get-HostWindow $env.pid; $sent=$false; if($hNow){ $sent=[CompatTriage.WinProbe]::CloseWindow([IntPtr][long]$hNow.hwndValue) }; $swc=[Diagnostics.Stopwatch]::StartNew(); $gameGone=-1; $hostGone=-1; $fgMs=-1; while($swc.Elapsed.TotalSeconds -lt 20){ $gp=@(Get-R47Games $env); $hAlive=($null -ne (Get-HostWindow $env.pid)); $fg=[R41Native]::GetForegroundWindow(); if($gameGone -lt 0 -and $gp.Count -eq 0){$gameGone=[int]$swc.ElapsedMilliseconds}; if($hostGone -lt 0 -and -not $hAlive){$hostGone=[int]$swc.ElapsedMilliseconds}; if($fgMs -lt 0 -and $fg.ToInt64() -eq [long]$env.mainW.hwndValue){$fgMs=[int]$swc.ElapsedMilliseconds}; if($gameGone -ge 0 -and $hostGone -ge 0 -and $fgMs -ge 0){break}; Start-Sleep -Milliseconds 85 }; Start-Sleep -Milliseconds 500; $env.app.Refresh(); $summary.closeHost=[ordered]@{sent=$sent;gameGoneMs=$gameGone;hostGoneMs=$hostGone;mainForegroundMs=$fgMs;appAlive=(-not $env.app.HasExited);residualPids=@(Get-R47Games $env|ForEach-Object{[int]$_.Id})}
 Ack47 $checks 'normal-close-host-ends-own-game-returns-main-resid0' ($sent -and $gameGone -ge 0 -and $hostGone -ge 0 -and $fgMs -ge 0 -and (-not $env.app.HasExited) -and @(Get-R47Games $env).Count -eq 0) "sent=$sent gameGoneMs=$gameGone hostGoneMs=$hostGone mainFgMs=$fgMs appAlive=$(-not $env.app.HasExited) residual=[$(@($summary.closeHost.residualPids) -join ',')]"
 # read-only top-level game dir snapshot AFTER; compare mtime/length; do not edit/delete
 $gameTopAfter=@(Get-ChildItem -LiteralPath $env.cfg.gameRoot -File -Force -ErrorAction SilentlyContinue | Sort-Object Name | ForEach-Object { "$($_.Name)|$($_.Length)|$($_.LastWriteTimeUtc.ToString('o'))" })
 [IO.File]::WriteAllText((Join-Path $env.ev 'gamefiles-after.txt'),((@($gameTopAfter) -join "`n")+"`n"),(New-Object System.Text.UTF8Encoding($false)))
 $diff=@(Compare-Object -ReferenceObject @($gameTopBefore) -DifferenceObject @($gameTopAfter) -ErrorAction SilentlyContinue | ForEach-Object { "$($_.SideIndicator) $($_.InputObject)" })
 [IO.File]::WriteAllText((Join-Path $env.ev 'gamefiles-diff.txt'),((@($diff) -join "`n")+"`n"),(New-Object System.Text.UTF8Encoding($false)))
 $summary.gameDirSnapshot=[ordered]@{dir=$env.cfg.gameRoot;beforeCount=@($gameTopBefore).Count;afterCount=@($gameTopAfter).Count;diffCount=@($diff).Count;diff=@($diff)}
 Ack47 $checks 'game-dir-top-files-before-after-recorded-transparent' ($true) "dir=$($env.cfg.gameRoot) beforeCount=$(@($gameTopBefore).Count) afterCount=$(@($gameTopAfter).Count) diffCount=$(@($diff).Count) diff=[$((@($diff)|Select-Object -First 12) -join ' ;; ')]"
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
