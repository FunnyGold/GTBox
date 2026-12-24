#requires -Version 5.1
param(
 [string]$OutRoot='H:\File\DeepSeek\gtbox-audit-20261224\r51-dynamic-edge',
 [ValidateSet('A1','A2','B')][string]$Case='A1'
)
$ErrorActionPreference='Stop'
. (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) 'r51-common.ps1')
$script:OutRoot=$OutRoot
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Win32R51 {
 [StructLayout(LayoutKind.Sequential)] public struct RECT{public int Left,Top,Right,Bottom;}
 [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hWnd,out RECT r);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd,out RECT r);
 [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd,IntPtr after,int X,int Y,int cx,int cy,uint flags);
 [DllImport("user32.dll")] public static extern IntPtr SetParent(IntPtr child,IntPtr parent);
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd,int cmd);
}
'@
function Get-ClientR51([long]$h){ $r=New-Object Win32R51+RECT; [void][Win32R51]::GetClientRect([IntPtr]$h,[ref]$r); return [ordered]@{w=($r.Right-$r.Left);h=($r.Bottom-$r.Top)} }
function Get-WinRectR51([long]$h){ $r=New-Object Win32R51+RECT; [void][Win32R51]::GetWindowRect([IntPtr]$h,[ref]$r); return [ordered]@{l=$r.Left;t=$r.Top;w=($r.Right-$r.Left);h=($r.Bottom-$r.Top)} }
function Set-OuterR51([long]$h,[int]$w,[int]$hgt){ [void][Win32R51]::SetWindowPos([IntPtr]$h,[IntPtr]::Zero,0,0,$w,$hgt,(0x0002 -bor 0x0004 -bor 0x0010)); Start-Sleep -Milliseconds 380 }
function Save-R51Txt($env,$summary){
 $L=New-Object System.Collections.ArrayList
 [void]$L.Add('verifier=r51-dynamic-edge'); [void]$L.Add("case=$($summary.case)"); [void]$L.Add("status=$($summary.status)"); [void]$L.Add("error=$($summary.error)"); [void]$L.Add("startedAt=$($summary.startedAt)"); [void]$L.Add("finishedAt=$((Get-Date).ToString('o'))"); [void]$L.Add("H.productVersion=$($env.hMeta.productVersion)"); [void]$L.Add("H.sha256=$($env.hMeta.sha256)")
 foreach($k in @($summary.Keys)){ if($k -in @('verifier','case','status','error','startedAt','checks')){ continue }; $v=$summary[$k]; if($null -eq $v){ [void]$L.Add("$k=") } elseif($v -is [string] -or $v -is [int] -or $v -is [long] -or $v -is [double] -or $v -is [bool]){ [void]$L.Add("$k=$v") } elseif($v -is [array]){ [void]$L.Add("$k=$((@($v)|ForEach-Object{[string]$_}) -join ' | ')") } else { [void]$L.Add("$k=$([string]$v)") } }
 foreach($c in @($summary.checks)){ [void]$L.Add("CHECK $($c.id)=$($c.ok) :: $($c.detail)") }
 [IO.File]::WriteAllText((Join-Path $env.ev 'summary.txt'),($L -join "`n")+"`n",(New-Object System.Text.UTF8Encoding($false)))
 [IO.File]::WriteAllText((Join-Path $env.ev 'events.log'),((@($script:notes) -join "`n")+"`n"),(New-Object System.Text.UTF8Encoding($false)))
 [IO.File]::WriteAllText((Join-Path $env.ev 'checks.txt'),((@($summary.checks)|ForEach-Object{"$($_.id)=$($_.ok) :: $($_.detail)"}) -join "`n"),(New-Object System.Text.UTF8Encoding($false)))
 Write-Host "[SAVED] $(Join-Path $env.ev 'summary.txt')"
}
function LogLinesR51($env){ $a=@(); foreach($lf in @(Get-ChildItem (Join-Path $env.data 'logs') -File -ErrorAction SilentlyContinue)){ foreach($ln in @(Get-Content -LiteralPath $lf.FullName -Encoding UTF8 -ErrorAction SilentlyContinue)){ $a+=[string]$ln } }; return $a }
function Add-StepR51($summary,$prefix,$st,[string]$actualClient,[string]$extra=''){ $summary["${prefix}_host"]="$($st.host.leftPx),$($st.host.topPx),$($st.host.widthPx)x$($st.host.heightPx)"; $summary["${prefix}_area"]="$($st.hostArea.leftPx),$($st.hostArea.topPx),$($st.hostArea.widthPx)x$($st.hostArea.heightPx)"; $summary["${prefix}_game"]="$($st.game.leftPx),$($st.game.topPx),$($st.game.widthPx)x$($st.game.heightPx) client=$($st.game.clientWidthPx)x$($st.game.clientHeightPx)"; $summary["${prefix}_inside"]=[bool]$st.game.insideHostArea; $summary["${prefix}_centered"]=[bool]$st.game.centeredInHostArea; $summary["${prefix}_samePx"]=[bool]$st.game.samePixelsAsHostArea; $summary["${prefix}_actualChildClient"]=$actualClient; if($extra){$summary["${prefix}_extra"]=$extra} }
$tag="R51-$Case-UTW"; $env=New-R47Env $tag 'E:\Other\Game\魔女的侵袭\库洛的房间\PC\UTW_Gothic_KurosRoom_Ver_0_5_2\UTW_Gothic\Binaries\Win64\UTW_Gothic-Win64-Shipping.exe' 'E:\Other\Game\魔女的侵袭\库洛的房间\PC\UTW_Gothic_KurosRoom_Ver_0_5_2\UTW_Gothic\Binaries\Win64' '' 'UTW Kuros Room 0.5.2 (Unreal Shipping)' 'UTW'
$checks=New-Object System.Collections.ArrayList
$summary=[ordered]@{case=$Case;status='pending';error='';startedAt=(Get-Date).ToString('o');checks=@();initialClient='';initialOuter='';childHwnd='';childPid=0}
try{
 if(@(Get-Process -Name GTBox -ErrorAction SilentlyContinue).Count -gt 0 -or @(Get-Process -Name 'UTW_Gothic-Win64-Shipping' -ErrorAction SilentlyContinue).Count -gt 0){ throw '等待空闲失败:已有GTBox/UTW' }
 Start-R47H $env; $click=Invoke-UiaButton ([long]$env.mainW.hwndValue) '注入运行' 10; if(-not $click){ throw '注入运行不可点击' }; N47 "[$tag] 点注入运行 clicked=$click"
 $sw=[Diagnostics.Stopwatch]::StartNew(); $hostReady=$false; $hostW=$null; $child=$null; $gamePids=@()
 while($sw.Elapsed.TotalSeconds -lt 40){ $ws=@(Get-WinInfoList $env.pid); $hw=@($ws|Where-Object{$_.title -like 'GTBox · *' -and $_.title -notmatch '启动加载|加载窗口'})|Select-Object -First 1; $li=Get-R47Loading $env; if($hw -and -not $li -and @(Get-R47HostsOnScreen $env).Count -gt 0){ $games=@(Get-Process -ErrorAction SilentlyContinue | Where-Object { try{ $_.Path -and ([IO.Path]::GetFullPath($_.Path)).StartsWith($env.cfg.gameRoot.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) }catch{$false} }); $pids=@($games|ForEach-Object{[int]$_.Id}); if($pids.Count -gt 0){ $desc=@([CompatAspect.WinAspect]::Descendants([long]$hw.hwndValue)); $gk=@($desc|Where-Object{$_.visible -and ($pids -contains [int]$_.pid) -and $_.rect[2] -gt 100 -and $_.rect[3] -gt 80 -and $_.cls -ne 'Static'}|Sort-Object @{Expression={$_.rect[2]*$_.rect[3]};Descending=$true}); if($gk.Count -gt 0){ $hostW=$hw; $child=$gk[0]; $gamePids=$pids; $hostReady=$true; break } } }; Start-Sleep -Milliseconds 80 }
 if(-not $hostReady -or -not $child){ throw '未等到宿主/嵌入子窗' }; $env.ownedGame=$gamePids; $childHwnd=[long]$child.hwndValue; $summary.childHwnd=$child.hwnd; $summary.childPid=[int]$child.pid; $summary.childClass=$child.cls; $summary.childTitle=$child.title
 Start-Sleep -Milliseconds 900; [void](Open-OverlayPanel $env.pid $env.ev 'open'); Start-Sleep -Milliseconds 350
 $cc0=Get-ClientR51 $childHwnd; $wr0=Get-WinRectR51 $childHwnd; $origClientW=$cc0.w; $origClientH=$cc0.h; $origOuterW=$wr0.w; $origOuterH=$wr0.h; $summary.initialClient="$($cc0.w)×$($cc0.h)"; $summary.initialOuter="$($wr0.w)×$($wr0.h)"; N47 "[$tag] host ready t+$($sw.ElapsedMilliseconds)ms host=$($hostW.hwnd) child=$($child.hwnd) pid=$($child.pid) client=$($cc0.w)x$($cc0.h) outer=$($wr0.w)x$($wr0.h)"
 $st0=Measure-State 'initial' $env.pid $gamePids $env.ev $false; Add-StepR51 $summary 'initial' $st0 "$($cc0.w)×$($cc0.h)"
 function Click-OverlayR51([string]$name,[string]$tagSuffix){ $a=Click-OverlayAction $env.pid $env.ev $name $tagSuffix $false; N47 "[$tag] 真实点 $name clicked=$($a.clicked) reason=$($a.reason)"; return $a }
 function MeasureStepR51([string]$label){ $w=Get-ClientR51 $childHwnd; $s=Measure-State $label $env.pid $gamePids $env.ev $false; Add-StepR51 $summary $label $s "$($w.w)×$($w.h)"; return $s }

 if($Case -eq 'A1'){
  # resize child 1024x768 then real 强制重排 BEFORE align
  Set-OuterR51 $childHwnd 1024 768; $cc=Get-ClientR51 $childHwnd; $stR=MeasureStepR51 'after-resize'; N47 "[$tag] self-resize -> GetClientRect=$($cc.w)x$($cc.h)"
  Ack47 $checks 'utw-self-resize-1024x768-verified-GetClientRect' ($cc.w -eq 1024 -and $cc.h -eq 768) "target=1024×768 actualGetClientRect=$($cc.w)×$($cc.h) MeasureGame=$($stR.game.clientWidthPx)x$($stR.game.clientHeightPx)"
  $actRL=Click-OverlayR51 '强制重排' 'relayout'; Start-Sleep -Milliseconds 1300; $stRL=MeasureStepR51 'after-relayout'; $ccRL=Get-ClientR51 $childHwnd; $logRL=@(LogLinesR51 $env); $hitSelf=@($logRL|Where-Object{$_ -match '自行改变|游戏改了|游戏自行|自改|检测到.*分辨率'}|Select-Object -Last 5); $summary.relayoutLogHints=$hitSelf
  $aspectRL=if($ccRL.h -gt 0){[math]::Round($ccRL.w/$ccRL.h,3)}else{0}; $logRLTxt=(@($hitSelf) -join ' '); $logRLHit=($logRLTxt -match '检测到游戏自行改变分辨率.*1024×768.*已刷新对齐目标') -or ($logRLTxt -match '已刷新对齐目标')
  Ack47 $checks 'force-relayout-clicked-fits-new-4to3-aspect-and-refresh-log-keeps-new-target' ($actRL.clicked -and $aspectRL -ge 1.32 -and $aspectRL -le 1.35 -and $logRLHit) "clicked=$($actRL.clicked) afterRelayoutActualClient=$($ccRL.w)x$($ccRL.h) aspect=$aspectRL (新4:3 fit) afterRelayoutHost=$($stRL.host.widthPx)x$($stRL.host.heightPx) afterRelayoutArea=$($stRL.hostArea.widthPx)x$($stRL.hostArea.heightPx) afterRelayoutGame=$($stRL.game.clientWidthPx)x$($stRL.game.clientHeightPx) logRefreshHit=$logRLHit log=[$logRLTxt]"
  $actA=Click-OverlayR51 '对齐游戏分辨率' 'align'; Start-Sleep -Milliseconds 1800; $stA=MeasureStepR51 'after-align'; $ccA=Get-ClientR51 $childHwnd; $logA=@(LogLinesR51 $env); $alignL=@($logA|Where-Object{$_ -match '已对齐游戏分辨率'}|Select-Object -Last 4); $summary.alignLog=$alignL
  $okA=($actA.clicked -and $stA.host.widthPx -eq 1040 -and $stA.host.heightPx -eq 806 -and $stA.hostArea.widthPx -eq 1024 -and $stA.hostArea.heightPx -eq 768 -and $stA.game.clientWidthPx -eq 1024 -and $stA.game.clientHeightPx -eq 768 -and $stA.game.insideHostArea -and $stA.game.centeredInHostArea -and $stA.game.samePixelsAsHostArea)
  Ack47 $checks 'after-force-relayout-align-1024x768-host1040x806-no-blackbar-inside-centered-samePx' $okA "clicked=$($actA.clicked) host=$($stA.host.widthPx)x$($stA.host.heightPx) expected=1040x806 area=$($stA.hostArea.widthPx)x$($stA.hostArea.heightPx) game=$($stA.game.clientWidthPx)x$($stA.game.clientHeightPx) actualChild=$($ccA.w)x$($ccA.h) inside=$($stA.game.insideHostArea) centered=$($stA.game.centeredInHostArea) samePx=$($stA.game.samePixelsAsHostArea) alignLog=[$($alignL -join ' || ')]"
 }
 elseif($Case -eq 'A2'){
  # resize child 1280x720 -> align -> resize host 1200x800 -> click align again -> must still 1296x758 / 1280x720
  Set-OuterR51 $childHwnd 1280 720; $cc=Get-ClientR51 $childHwnd; $stR=MeasureStepR51 'after-resize'; Ack47 $checks 'utw-self-resize-1280x720-verified-GetClientRect' ($cc.w -eq 1280 -and $cc.h -eq 720) "actualGetClientRect=$($cc.w)×$($cc.h) MeasureGame=$($stR.game.clientWidthPx)x$($stR.game.clientHeightPx)"
  $actA1=Click-OverlayR51 '对齐游戏分辨率' 'align1'; Start-Sleep -Milliseconds 1800; $stA1=MeasureStepR51 'after-align1'; $okA1=($actA1.clicked -and $stA1.host.widthPx -eq 1296 -and $stA1.host.heightPx -eq 758 -and $stA1.hostArea.widthPx -eq 1280 -and $stA1.hostArea.heightPx -eq 720 -and $stA1.game.clientWidthPx -eq 1280 -and $stA1.game.clientHeightPx -eq 720 -and $stA1.game.insideHostArea -and $stA1.game.centeredInHostArea -and $stA1.game.samePixelsAsHostArea)
  Ack47 $checks 'align1-1280x720-host1296x758-inside-centered-samePx' $okA1 "clicked=$($actA1.clicked) host=$($stA1.host.widthPx)x$($stA1.host.heightPx) area=$($stA1.hostArea.widthPx)x$($stA1.hostArea.heightPx) game=$($stA1.game.clientWidthPx)x$($stA1.game.clientHeightPx) inside=$($stA1.game.insideHostArea) centered=$($stA1.game.centeredInHostArea) samePx=$($stA1.game.samePixelsAsHostArea)"
  # move/resize host via Win32 SetWindowPos to 250,80,1200x800 (flags NOZORDER|NOACTIVATE only, move+size)
  $hwNow=Get-HostWindow $env.pid; $hostHw=[long]$hwNow.hwndValue; $lo=[ordered]@{x=250;y=80;w=1200;h=800}; [void][Win32R51]::SetWindowPos([IntPtr]$hostHw,[IntPtr]::Zero,$lo.x,$lo.y,$lo.w,$lo.h,(0x0004 -bor 0x0010)); Start-Sleep -Milliseconds 1400; $hwi=Get-WinRectR51 $hostHw; $stHR=MeasureStepR51 'after-host-resize'; $ccHR=Get-ClientR51 $childHwnd; N47 "[$tag] Win32 moved/resized host -> GetWindowRect=$($hwi.l),$($hwi.t),$($hwi.w)x$($hwi.h) childClient=$($ccHR.w)x$($ccHR.h)"
  Ack47 $checks 'host-moved-resized-to-1200x800-triggered-resize-session' ($hwi.w -eq 1200 -and $hwi.h -eq 800 -and $stHR.host.widthPx -le 1210) "hostRect=$($hwi.l),$($hwi.t),$($hwi.w)x$($hwi.h) MeasureHost=$($stHR.host.widthPx)x$($stHR.host.heightPx) MeasureArea=$($stHR.hostArea.widthPx)x$($stHR.hostArea.heightPx) MeasureGame=$($stHR.game.clientWidthPx)x$($stHR.game.clientHeightPx) actualChildClient=$($ccHR.w)x$($ccHR.h)"
  [void](Open-OverlayPanel $env.pid $env.ev 'overlay-after-host-resize'); Start-Sleep -Milliseconds 400
  $actA2=Click-OverlayR51 '对齐游戏分辨率' 'align2'; Start-Sleep -Milliseconds 1800; $stA2=MeasureStepR51 'after-align2'; $ccA2=Get-ClientR51 $childHwnd; $logA2=@(LogLinesR51 $env); $alignL2=@($logA2|Where-Object{$_ -match '已对齐游戏分辨率'}|Select-Object -Last 4); $summary.alignLog2=$alignL2
  $okA2=($actA2.clicked -and $stA2.host.widthPx -eq 1296 -and $stA2.host.heightPx -eq 758 -and $stA2.hostArea.widthPx -eq 1280 -and $stA2.hostArea.heightPx -eq 720 -and $stA2.game.clientWidthPx -eq 1280 -and $stA2.game.clientHeightPx -eq 720 -and $stA2.game.insideHostArea -and $stA2.game.centeredInHostArea -and $stA2.game.samePixelsAsHostArea)
  Ack47 $checks 'after-host-moved-resized-align-again-still-1296x758-area-game-1280x720' $okA2 "clicked=$($actA2.clicked) hostAfterMove=$($hwi.w)x$($hwi.h) childActualAfterHostResize=$($ccHR.w)x$($ccHR.h); align2 host=$($stA2.host.widthPx)x$($stA2.host.heightPx) area=$($stA2.hostArea.widthPx)x$($stA2.hostArea.heightPx) game=$($stA2.game.clientWidthPx)x$($stA2.game.clientHeightPx) actualChild=$($ccA2.w)x$($ccA2.h) inside=$($stA2.game.insideHostArea) centered=$($stA2.game.centeredInHostArea) samePx=$($stA2.game.samePixelsAsHostArea) alignLog=[$($alignL2 -join ' || ')]"
 }
 elseif($Case -eq 'B'){
  # self-change 1024x768 -> align -> back 1264x686 -> align follows -> align again idempotent
  Set-OuterR51 $childHwnd 1024 768; $cc=Get-ClientR51 $childHwnd; $stB1pre=MeasureStepR51 'pre-1024x768'; $actB1=Click-OverlayR51 '对齐游戏分辨率' 'align-1024x768'; Start-Sleep -Milliseconds 1800; $stB1=MeasureStepR51 'after-align-1024x768'; $okB1=($actB1.clicked -and $stB1.host.widthPx -eq 1040 -and $stB1.host.heightPx -eq 806 -and $stB1.hostArea.widthPx -eq 1024 -and $stB1.hostArea.heightPx -eq 768 -and $stB1.game.clientWidthPx -eq 1024 -and $stB1.game.clientHeightPx -eq 768 -and $stB1.game.insideHostArea -and $stB1.game.centeredInHostArea -and $stB1.game.samePixelsAsHostArea)
  Ack47 $checks 'B-step1-self-1024x768-align-host1040x806-area-game-1024x768' $okB1 "preActualClient=$($cc.w)x$($cc.h) clicked=$($actB1.clicked) host=$($stB1.host.widthPx)x$($stB1.host.heightPx) area=$($stB1.hostArea.widthPx)x$($stB1.hostArea.heightPx) game=$($stB1.game.clientWidthPx)x$($stB1.game.clientHeightPx) inside=$($stB1.game.insideHostArea) centered=$($stB1.game.centeredInHostArea) samePx=$($stB1.game.samePixelsAsHostArea)"
  Set-OuterR51 $childHwnd 1264 686; $cc2=Get-ClientR51 $childHwnd; N47 "[$tag] self-change back -> GetClientRect=$($cc2.w)x$($cc2.h)"; $stPre2=MeasureStepR51 'pre-back-1264x686'; Ack47 $checks 'B-step2-self-change-back-1264x686-verified' ($cc2.w -eq 1264 -and $cc2.h -eq 686) "actualGetClientRect=$($cc2.w)x$($cc2.h) MeasureGame=$($stPre2.game.clientWidthPx)x$($stPre2.game.clientHeightPx)"
  $actB2=Click-OverlayR51 '对齐游戏分辨率' 'align-back-1264x686'; Start-Sleep -Milliseconds 1800; $stB2=MeasureStepR51 'after-align-back-1264x686'; $cc3=Get-ClientR51 $childHwnd; $logB=@(LogLinesR51 $env); $alignLB=@($logB|Where-Object{$_ -match '已对齐游戏分辨率'}|Select-Object -Last 4); $summary.alignLogBack=$alignLB
  $okB2=($actB2.clicked -and $stB2.host.widthPx -eq 1280 -and $stB2.host.heightPx -eq 724 -and $stB2.hostArea.widthPx -eq 1264 -and $stB2.hostArea.heightPx -eq 686 -and $stB2.game.clientWidthPx -eq 1264 -and $stB2.game.clientHeightPx -eq 686 -and $stB2.game.insideHostArea -and $stB2.game.centeredInHostArea -and $stB2.game.samePixelsAsHostArea)
  Ack47 $checks 'B-step3-align-back-1264x686-host1280x724-area-game-1264x686' $okB2 "clicked=$($actB2.clicked) host=$($stB2.host.widthPx)x$($stB2.host.heightPx) expected1280x724 area=$($stB2.hostArea.widthPx)x$($stB2.hostArea.heightPx) game=$($stB2.game.clientWidthPx)x$($stB2.game.clientHeightPx) actualChild=$($cc3.w)x$($cc3.h) inside=$($stB2.game.insideHostArea) centered=$($stB2.game.centeredInHostArea) samePx=$($stB2.game.samePixelsAsHostArea) alignLog=[$($alignLB -join ' || ')]"
  # align again idempotent
  $actB3=Click-OverlayR51 '对齐游戏分辨率' 'align-idempotent'; Start-Sleep -Milliseconds 1400; $stB3=MeasureStepR51 'after-align-idempotent'; $cc4=Get-ClientR51 $childHwnd
  $okB3=($actB3.clicked -and $stB3.host.widthPx -eq $stB2.host.widthPx -and $stB3.host.heightPx -eq $stB2.host.heightPx -and $stB3.hostArea.widthPx -eq 1264 -and $stB3.hostArea.heightPx -eq 686 -and $stB3.game.clientWidthPx -eq 1264 -and $stB3.game.clientHeightPx -eq 686 -and $stB3.game.insideHostArea -and $stB3.game.centeredInHostArea -and $stB3.game.samePixelsAsHostArea)
  Ack47 $checks 'B-step4-align-again-idempotent-same-1280x724-area1264x686' $okB3 "clicked=$($actB3.clicked) host1=$($stB2.host.widthPx)x$($stB2.host.heightPx) host2=$($stB3.host.widthPx)x$($stB3.host.heightPx) area=$($stB3.hostArea.widthPx)x$($stB3.hostArea.heightPx) game=$($stB3.game.clientWidthPx)x$($stB3.game.clientHeightPx) actualChild=$($cc4.w)x$($cc4.h) inside=$($stB3.game.insideHostArea) centered=$($stB3.game.centeredInHostArea) samePx=$($stB3.game.samePixelsAsHostArea)"
 }
 # save final logs before cleanup
 $logAll=@(LogLinesR51 $env); [IO.File]::WriteAllText((Join-Path $env.ev 'hostlog.txt'),((@($logAll)|ForEach-Object{[string]$_}) -join "`n")+"`n",(New-Object System.Text.UTF8Encoding($false)))
 # restore child original client/outer
 Set-OuterR51 $childHwnd $origOuterW $origOuterH; $ccR=Get-ClientR51 $childHwnd; $summary.restoreClient="$($ccR.w)×$($ccR.h) original=$origClientW×$origClientH"
 Ack47 $checks 'restore-child-client-original-before-close' ($ccR.w -eq $origClientW -and $ccR.h -eq $origClientH) "restoredActualClient=$($ccR.w)x$($ccR.h) original=$origClientW×$origClientH"
 $hNow=Get-HostWindow $env.pid; $sent=$false; if($hNow){ $sent=[CompatTriage.WinProbe]::CloseWindow([IntPtr][long]$hNow.hwndValue) }; $swc=[Diagnostics.Stopwatch]::StartNew(); $gameGone=-1; $hostGone=-1; $fgMs=-1; while($swc.Elapsed.TotalSeconds -lt 18){ $gp=@(Get-R47Games $env); $hAlive=($null -ne (Get-HostWindow $env.pid)); $fg=[R41Native]::GetForegroundWindow(); if($gameGone -lt 0 -and $gp.Count -eq 0){$gameGone=[int]$swc.ElapsedMilliseconds}; if($hostGone -lt 0 -and -not $hAlive){$hostGone=[int]$swc.ElapsedMilliseconds}; if($fgMs -lt 0 -and $fg.ToInt64() -eq [long]$env.mainW.hwndValue){$fgMs=[int]$swc.ElapsedMilliseconds}; if($gameGone -ge 0 -and $hostGone -ge 0 -and $fgMs -ge 0){break}; Start-Sleep -Milliseconds 85 }; $env.app.Refresh(); $summary.closeHost="sent=$sent;gameGoneMs=$gameGone;hostGoneMs=$hostGone;mainForegroundMs=$fgMs;appAlive=$(-not $env.app.HasExited);residualPids=[$(@(Get-R47Games $env|ForEach-Object{[int]$_.Id}) -join ',')]"
 Ack47 $checks 'normal-close-host-ends-own-game-returns-main-resid0' ($sent -and $gameGone -ge 0 -and $hostGone -ge 0 -and $fgMs -ge 0 -and (-not $env.app.HasExited) -and @(Get-R47Games $env).Count -eq 0) $summary.closeHost
 $summary.status='completed'
} catch { $summary.error="$($_.Exception.Message)"; $summary.status='error'; N47 "[$tag] ERROR $($summary.error)" }
finally{
 $summary.checks=@($checks); Save-R51Txt $env $summary
 # cleanup separate & safe: detach own game child top-level before any force H kill; prefer normal close already done
 foreach($p in @(Get-R47Games $env)){ try{ if($p.MainWindowHandle -and [long]$p.MainWindowHandle -ne 0){ [void][Win32R51]::SetParent([IntPtr][long]$p.MainWindowHandle,[IntPtr]::Zero); [void][Win32R51]::ShowWindow([IntPtr][long]$p.MainWindowHandle,5) } }catch{} }
 if($env.app -and -not $env.app.HasExited){ try{ $h=Get-HostWindow $env.pid; if($h){ [void][CompatTriage.WinProbe]::CloseWindow([IntPtr][long]$h.hwndValue); Start-Sleep -Milliseconds 1200 } }catch{}; try{ if(-not $env.app.HasExited){ Stop-Process -Id $env.pid -Force -ErrorAction SilentlyContinue } }catch{} }
 Start-Sleep -Milliseconds 350; foreach($p in @(Get-R47Games $env)){ try{ Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }catch{} }; Start-Sleep -Milliseconds 400
 $summary.cleanup="gtboxPids=[$(@(Get-Process -Name GTBox -ErrorAction SilentlyContinue|ForEach-Object{[int]$_.Id}) -join ',')];gamePids=[$(@(Get-R47Games $env|ForEach-Object{[int]$_.Id}) -join ',')]"; Save-R51Txt $env $summary
 foreach($c in $checks){ Write-Host ("[{0}] {1} :: {2}" -f $(if($c.ok){'PASS'}else{'FAIL'}),$c.id,$c.detail) }; Write-Host ("TAG=$tag status=$($summary.status) error=$($summary.error)")
 if($summary.status -ne 'completed' -or @($checks|Where-Object{-not $_.ok}).Count -gt 0){ exit 1 } else { exit 0 }
}
