#requires -Version 5.1
param(
 [string]$OutRoot='H:\File\DeepSeek\gtbox-audit-20261224\r52-dynamic-multiengine',
 [ValidateSet('RENPY','GODOT','VXACE')][string]$Engine='RENPY',
 [int]$NewClientWidth=1024,
 [int]$NewClientHeight=768,
 [string]$Tag=''
)
$ErrorActionPreference='Stop'
. (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) 'r52-common.ps1')
$script:OutRoot=$OutRoot
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Win32R52 {
 [StructLayout(LayoutKind.Sequential)] public struct RECT{public int Left,Top,Right,Bottom;}
 [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hWnd,out RECT r);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd,out RECT r);
 [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd,IntPtr after,int X,int Y,int cx,int cy,uint flags);
 [DllImport("user32.dll")] public static extern IntPtr SetParent(IntPtr child,IntPtr parent);
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd,int cmd);
}
'@
function Get-ClientR52([long]$h){ $r=New-Object Win32R52+RECT; [void][Win32R52]::GetClientRect([IntPtr]$h,[ref]$r); return [ordered]@{w=($r.Right-$r.Left);h=($r.Bottom-$r.Top)} }
function Get-WinRectR52([long]$h){ $r=New-Object Win32R52+RECT; [void][Win32R52]::GetWindowRect([IntPtr]$h,[ref]$r); return [ordered]@{l=$r.Left;t=$r.Top;w=($r.Right-$r.Left);h=($r.Bottom-$r.Top)} }
function Set-OuterR52([long]$h,[int]$w,[int]$hgt){ [void][Win32R52]::SetWindowPos([IntPtr]$h,[IntPtr]::Zero,0,0,$w,$hgt,(0x0002 -bor 0x0004 -bor 0x0010)); Start-Sleep -Milliseconds 420 }
function LogLinesR52($env){ $a=@(); foreach($lf in @(Get-ChildItem (Join-Path $env.data 'logs') -File -ErrorAction SilentlyContinue)){ foreach($ln in @(Get-Content -LiteralPath $lf.FullName -Encoding UTF8 -ErrorAction SilentlyContinue)){ $a+=[string]$ln } }; return $a }
function Save-R52Txt($env,$summary){
 $L=New-Object System.Collections.ArrayList
 [void]$L.Add('verifier=r52-dynamic-multiengine'); [void]$L.Add("engine=$($summary.engine)"); [void]$L.Add("status=$($summary.status)"); [void]$L.Add("error=$($summary.error)"); [void]$L.Add("startedAt=$($summary.startedAt)"); [void]$L.Add("finishedAt=$((Get-Date).ToString('o'))"); [void]$L.Add("H.productVersion=$($env.hMeta.productVersion)"); [void]$L.Add("H.sha256=$($env.hMeta.sha256)")
 foreach($k in @($summary.Keys)){ if($k -in @('verifier','engine','status','error','startedAt','checks')){ continue }; $v=$summary[$k]; if($null -eq $v){ [void]$L.Add("$k=") } elseif($v -is [string] -or $v -is [int] -or $v -is [long] -or $v -is [double] -or $v -is [bool]){ [void]$L.Add("$k=$v") } elseif($v -is [array]){ [void]$L.Add("$k=$((@($v)|ForEach-Object{[string]$_}) -join ' | ')") } else { [void]$L.Add("$k=$([string]$v)") } }
 foreach($c in @($summary.checks)){ [void]$L.Add("CHECK $($c.id)=$($c.ok) :: $($c.detail)") }
 [IO.File]::WriteAllText((Join-Path $env.ev 'summary.txt'),($L -join "`n")+"`n",(New-Object System.Text.UTF8Encoding($false)))
 [IO.File]::WriteAllText((Join-Path $env.ev 'events.log'),((@($script:notes) -join "`n")+"`n"),(New-Object System.Text.UTF8Encoding($false)))
 [IO.File]::WriteAllText((Join-Path $env.ev 'checks.txt'),((@($summary.checks)|ForEach-Object{"$($_.id)=$($_.ok) :: $($_.detail)"}) -join "`n"),(New-Object System.Text.UTF8Encoding($false)))
 Write-Host "[SAVED] $(Join-Path $env.ev 'summary.txt')"
}
$cfgs=@{
 RENPY=@{title='TheHeroine-0.1.6.5-pc';exe='E:\Other\Game\F95Zon\未玩\TheHeroine-0.1.6.5-pc\TheHeroine.exe';root='E:\Other\Game\F95Zon\未玩\TheHeroine-0.1.6.5-pc';id='fc8e0f13abaa51901e7dca1bc134d40c';engine='renpy';cls='SDL_app'}
 GODOT=@{title='Going Flat';exe='E:\Other\Game\F95Zon\完结\Going Flat\GoingFlat.exe';root='E:\Other\Game\F95Zon\完结\Going Flat';id='2666dcdd787afe4d8daecfd4b8d80d93';engine='godot';cls='Engine'}
 VXACE=@{title='sayoko';exe='E:\Other\Game\F95Zon\玩一半\sayoko\Game.exe';root='E:\Other\Game\F95Zon\玩一半\sayoko';id='5a40c9f25950cfa0fbe0c312696b343d';engine='vxace';cls='RGSS Player'}
}
$cfg=$cfgs[$Engine]; if(-not $Tag){$Tag="R52-$Engine-$($NewClientWidth)x$($NewClientHeight)"}
$env=New-R47Env $Tag $cfg.exe $cfg.root $cfg.id $cfg.title $cfg.engine
$checks=New-Object System.Collections.ArrayList
$summary=[ordered]@{engine=$Engine;sample=$cfg.title;targetClient="$NewClientWidth×$NewClientHeight";status='pending';error='';startedAt=(Get-Date).ToString('o');checks=@();initialClient='';initialOuter='';childHwnd='';childPid=0;childClass='';childTitle='';proxyApplicable=$false;afterResizeActual='';afterResizeOuter='';afterAlignHost='';afterAlignArea='';afterAlignGame='';afterAlignActualChild='';afterAlignInside=$false;afterAlignCentered=$false;afterAlignSamePx=$false;afterAlign2Host='';afterAlign2Area='';afterAlign2Game='';afterAlign2ActualChild='';alignLogLines=@();selfResizeLogLines=@();restoreClient='';closeHost='';cleanup=''}
try{
 if(@(Get-Process -Name GTBox -ErrorAction SilentlyContinue).Count -gt 0){ throw '已有GTBox运行，拒绝并发' }
 if(@(Get-Process -Name 'Game','UTW_Gothic-Win64-Shipping','TheHeroine','GoingFlat' -ErrorAction SilentlyContinue).Count -gt 0){ throw '已有目标游戏进程，拒绝并发' }
 Start-R47H $env; $click=Invoke-UiaButton ([long]$env.mainW.hwndValue) '注入运行' 10; if(-not $click){ throw '注入运行不可点击' }; N47 "[$($env.tag)] 点注入运行 clicked=$click aim=$NewClientWidth×$NewClientHeight"
 $sw=[Diagnostics.Stopwatch]::StartNew(); $hostReady=$false; $hostW=$null; $child=$null; $gamePids=@(); $maxWait=45000
 while($sw.Elapsed.TotalSeconds -lt ($maxWait/1000.0)){ $ws=@(Get-WinInfoList $env.pid); $hw=@($ws|Where-Object{$_.title -like 'GTBox · *' -and $_.title -notmatch '启动加载|加载窗口'})|Select-Object -First 1; $li=Get-R47Loading $env; if($hw -and -not $li -and @(Get-R47HostsOnScreen $env).Count -gt 0){ $games=@(Get-Process -ErrorAction SilentlyContinue | Where-Object { try{ $_.Path -and ([IO.Path]::GetFullPath($_.Path)).StartsWith($cfg.root.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) }catch{$false} }); $pids=@($games|ForEach-Object{[int]$_.Id}); if($pids.Count -gt 0){ $desc=@([CompatAspect.WinAspect]::Descendants([long]$hw.hwndValue)); $gk=@($desc|Where-Object{$_.visible -and ($pids -contains [int]$_.pid) -and $_.rect[2] -gt 100 -and $_.rect[3] -gt 80 -and $_.cls -ne 'Static'}|Sort-Object @{Expression={$_.rect[2]*$_.rect[3]};Descending=$true}); if($gk.Count -gt 0){ $hostW=$hw; $child=$gk[0]; $gamePids=$pids; $hostReady=$true; break } } }; Start-Sleep -Milliseconds 80 }
 if(-not $hostReady -or -not $child){ throw '未等到宿主上屏/嵌入自有游戏子窗' }; $env.ownedGame=$gamePids; $childHwnd=[long]$child.hwndValue; $summary.childHwnd=$child.hwnd; $summary.childPid=[int]$child.pid; $summary.childClass=$child.cls; $summary.childTitle=$child.title; N47 "[$($env.tag)] host ready t+$($sw.ElapsedMilliseconds)ms host=$($hostW.hwnd) child=$($child.hwnd) pid=$($child.pid) cls=$($child.cls) title='$($child.title)'"
 Start-Sleep -Milliseconds 900; [void](Open-OverlayPanel $env.pid $env.ev 'open'); Start-Sleep -Milliseconds 350
 $cc0=Get-ClientR52 $childHwnd; $wr0=Get-WinRectR52 $childHwnd; $origClientW=$cc0.w; $origClientH=$cc0.h; $origOuterW=$wr0.w; $origOuterH=$wr0.h; $summary.initialClient="$($cc0.w)×$($cc0.h)"; $summary.initialOuter="$($wr0.w)×$($wr0.h)"; $extraW=$wr0.w-$cc0.w; $extraH=$wr0.h-$cc0.h; $summary.nonClientEstimate="$extraW×$extraH"; $summary.originalChildRect="$($wr0.l),$($wr0.t),$($wr0.w)x$($wr0.h)"
 $st0=Measure-State 'initial' $env.pid $gamePids $env.ev $false; $summary.initialMeasuredHost="$($st0.host.widthPx)×$($st0.host.heightPx)"; $summary.initialMeasuredArea="$($st0.hostArea.widthPx)×$($st0.hostArea.heightPx)"; $summary.initialMeasuredGame="$($st0.game.clientWidthPx)×$($st0.game.clientHeightPx)"
 Ack47 $checks 'normal-self-start-host-ready-embedded-own-game' ($hostReady -and $child.pid -and ($gamePids -contains [int]$child.pid) -and $cc0.w -gt 300 -and $cc0.h -gt 200) "host=$($hostW.hwnd) child=$($child.hwnd) pid=$($child.pid) cls=$($child.cls) initialGetClientRect=$($cc0.w)x$($cc0.h) initialOuter=$($wr0.w)x$($wr0.h) MeasureHost=$($summary.initialMeasuredHost) MeasureArea=$($summary.initialMeasuredArea) MeasureGame=$($summary.initialMeasuredGame)"
 # proxy resize child to target client using outer = target + nonclient delta; retry multiple times
 $targetOuterW=$NewClientWidth+$extraW; $targetOuterH=$NewClientHeight+$extraH; $summary.targetOuter="$targetOuterW×$targetOuterH"; $snaps=New-Object System.Collections.ArrayList
 for($i=0;$i -lt 5;$i++){ [void][Win32R52]::SetWindowPos([IntPtr]$childHwnd,[IntPtr]::Zero,0,0,$targetOuterW,$targetOuterH,(0x0002 -bor 0x0004 -bor 0x0010)); Start-Sleep -Milliseconds 480; $ci=Get-ClientR52 $childHwnd; $wi=Get-WinRectR52 $childHwnd; $gpNow=Get-Process -ErrorAction SilentlyContinue | Where-Object {$_.Id -eq [int]$child.pid} | Select-Object -First 1; $resp=if($gpNow){[bool]$gpNow.Responding}else{$false}; [void]$snaps.Add("try$($i+1): client=$($ci.w)x$($ci.h) outer=$($wi.w)x$($wi.h) at=$($wi.l),$($wi.t) responding=$resp"); if($ci.w -eq $NewClientWidth -and $ci.h -eq $NewClientHeight){ break } }
 $cc1=Get-ClientR52 $childHwnd; $wr1=Get-WinRectR52 $childHwnd; $gpAfter=Get-Process -ErrorAction SilentlyContinue | Where-Object {$_.Id -eq [int]$child.pid} | Select-Object -First 1; $respAfter=if($gpAfter){[bool]$gpAfter.Responding}else{$false}; $summary.afterResizeActual="$($cc1.w)×$($cc1.h)"; $summary.afterResizeOuter="$($wr1.w)×$($wr1.h)"; $summary.resizeSnaps=@($snaps.ToArray()); $summary.respondingAfterResize=$respAfter; $reached=($cc1.w -eq $NewClientWidth -and $cc1.h -eq $NewClientHeight); $summary.proxyApplicable=$reached
 Ack47 $checks 'proxy-SetWindowPos-child-actual-GetClientRect-target' $reached "target=$NewClientWidth×$NewClientHeight actualGetClientRect=$($cc1.w)×$($cc1.h) outer=$($wr1.w)×$($wr1.h) original=$($cc0.w)×$($cc0.h) outerOriginal=$($wr0.w)×$($wr0.h) responding=$respAfter snaps=[$($snaps -join '; ')]"
 if($reached){
  $stR=Measure-State 'after-resize' $env.pid $gamePids $env.ev $false; $summary.afterResizeMeasuredGame="$($stR.game.clientWidthPx)×$($stR.game.clientHeightPx)"; Save-ShotFile $hostW.hwndValue (Join-Path $env.ev 'S-host-after-resize.png') | Out-Null; Save-DesktopFile (Join-Path $env.ev 'S-desktop-after-resize.png') | Out-Null
  $actA=Click-OverlayAction $env.pid $env.ev '对齐游戏分辨率' 'align' $false; N47 "[$($env.tag)] 真实点 对齐游戏分辨率 clicked=$($actA.clicked) reason=$($actA.reason)"; Start-Sleep -Milliseconds 1800; $stA=Measure-State 'after-align' $env.pid $gamePids $env.ev $false; $ccA=Get-ClientR52 $childHwnd; $logsA=@(LogLinesR52 $env); $alignL=@($logsA|Where-Object{$_ -match '已对齐游戏分辨率'}|ForEach-Object{[string]$_}|Select-Object -Last 4); $selfL=@($logsA|Where-Object{$_ -match '检测到游戏自行改变分辨率'}|ForEach-Object{[string]$_}|Select-Object -Last 4); $summary.alignLogLines=@($alignL); $summary.selfResizeLogLines=@($selfL)
  $expHostW=$NewClientWidth+16; $expHostH=$NewClientHeight+38; $okA=($actA.clicked -and $stA.host.widthPx -eq $expHostW -and $stA.host.heightPx -eq $expHostH -and $stA.hostArea.widthPx -eq $NewClientWidth -and $stA.hostArea.heightPx -eq $NewClientHeight -and $stA.game.clientWidthPx -eq $NewClientWidth -and $stA.game.clientHeightPx -eq $NewClientHeight -and $stA.game.insideHostArea -and $stA.game.centeredInHostArea -and $stA.game.samePixelsAsHostArea)
  $summary.afterAlignHost="$($stA.host.widthPx)×$($stA.host.heightPx)"; $summary.afterAlignArea="$($stA.hostArea.widthPx)×$($stA.hostArea.heightPx)"; $summary.afterAlignGame="$($stA.game.clientWidthPx)×$($stA.game.clientHeightPx)"; $summary.afterAlignActualChild="$($ccA.w)×$($ccA.h)"; $summary.afterAlignInside=[bool]$stA.game.insideHostArea; $summary.afterAlignCentered=[bool]$stA.game.centeredInHostArea; $summary.afterAlignSamePx=[bool]$stA.game.samePixelsAsHostArea
  Save-ShotFile $hostW.hwndValue (Join-Path $env.ev 'S-host-after-align.png') | Out-Null; Save-DesktopFile (Join-Path $env.ev 'S-desktop-after-align.png') | Out-Null
  Ack47 $checks 'align-after-self-resize-log-detects-and-refreshes-target' (($selfL -join ' ') -match '检测到游戏自行改变分辨率' -and ($selfL -join ' ') -match "$NewClientWidth×$NewClientHeight") "selfLog=[$($selfL -join ' || ')] alignLog=[$($alignL -join ' || ')]"
  Ack47 $checks 'align-after-self-resize-host-client-plus-16x38-area-game-client-inside-centered-samePx' $okA "clicked=$($actA.clicked) target=$NewClientWidth×$NewClientHeight actualGetClientBeforeClick=$($cc1.w)x$($cc1.h) afterAlignHost=$($stA.host.widthPx)x$($stA.host.heightPx) expectedHost=${expHostW}x${expHostH} afterAlignArea=$($stA.hostArea.widthPx)x$($stA.hostArea.heightPx) game=$($stA.game.clientWidthPx)x$($stA.game.clientHeightPx) actualChild=$($ccA.w)x$($ccA.h) inside=$($stA.game.insideHostArea) centered=$($stA.game.centeredInHostArea) samePx=$($stA.game.samePixelsAsHostArea) alignLog=[$($alignL -join ' || ')]"
  # idempotent second align
  $actB=Click-OverlayAction $env.pid $env.ev '对齐游戏分辨率' 'align-idempotent' $false; Start-Sleep -Milliseconds 1400; $stB=Measure-State 'after-align-idempotent' $env.pid $gamePids $env.ev $false; $ccB=Get-ClientR52 $childHwnd; $okB=($actB.clicked -and $stB.host.widthPx -eq $stA.host.widthPx -and $stB.host.heightPx -eq $stA.host.heightPx -and $stB.hostArea.widthPx -eq $NewClientWidth -and $stB.hostArea.heightPx -eq $NewClientHeight -and $stB.game.clientWidthPx -eq $NewClientWidth -and $stB.game.clientHeightPx -eq $NewClientHeight -and $stB.game.insideHostArea -and $stB.game.centeredInHostArea -and $stB.game.samePixelsAsHostArea)
  $summary.afterAlign2Host="$($stB.host.widthPx)×$($stB.host.heightPx)"; $summary.afterAlign2Area="$($stB.hostArea.widthPx)×$($stB.hostArea.heightPx)"; $summary.afterAlign2Game="$($stB.game.clientWidthPx)×$($stB.game.clientHeightPx)"; $summary.afterAlign2ActualChild="$($ccB.w)×$($ccB.h)"
  Ack47 $checks 'align-again-idempotent-same-geometry' $okB "clicked=$($actB.clicked) host1=$($stA.host.widthPx)x$($stA.host.heightPx) host2=$($stB.host.widthPx)x$($stB.host.heightPx) area=$($stB.hostArea.widthPx)x$($stB.hostArea.heightPx) game=$($stB.game.clientWidthPx)x$($stB.game.clientHeightPx) actualChild=$($ccB.w)x$($ccB.h) inside=$($stB.game.insideHostArea) centered=$($stB.game.centeredInHostArea) samePx=$($stB.game.samePixelsAsHostArea)"
 } else { N47 "[$($env.tag)] proxy resize not applicable: target=$NewClientWidth×$NewClientHeight actual=$($cc1.w)x$($cc1.h); will cleanup/normal close" }
 # restore original child outer; verify original client
 Set-OuterR52 $childHwnd $origOuterW $origOuterH; $ccR=Get-ClientR52 $childHwnd; $summary.restoreClient="$($ccR.w)×$($ccR.h) (original=$origClientW×$origClientH)"
 Ack47 $checks 'restore-child-client-original' ($ccR.w -eq $origClientW -and $ccR.h -eq $origClientH) "restoredGetClientRect=$($ccR.w)x$($ccR.h) original=$origClientW×$origClientH"
 # save hostlog before close
 $logAll=@(LogLinesR52 $env); [IO.File]::WriteAllText((Join-Path $env.ev 'hostlog.txt'),((@($logAll)|ForEach-Object{[string]$_}) -join "`n")+"`n",(New-Object System.Text.UTF8Encoding($false)))
 $hNow=Get-HostWindow $env.pid; $sent=$false; if($hNow){ $sent=[CompatTriage.WinProbe]::CloseWindow([IntPtr][long]$hNow.hwndValue) }; $swc=[Diagnostics.Stopwatch]::StartNew(); $gameGone=-1; $hostGone=-1; $fgMs=-1; while($swc.Elapsed.TotalSeconds -lt 20){ $gp=@(Get-R47Games $env); $hAlive=($null -ne (Get-HostWindow $env.pid)); $fg=[R41Native]::GetForegroundWindow(); if($gameGone -lt 0 -and $gp.Count -eq 0){$gameGone=[int]$swc.ElapsedMilliseconds}; if($hostGone -lt 0 -and -not $hAlive){$hostGone=[int]$swc.ElapsedMilliseconds}; if($fgMs -lt 0 -and $fg.ToInt64() -eq [long]$env.mainW.hwndValue){$fgMs=[int]$swc.ElapsedMilliseconds}; if($gameGone -ge 0 -and $hostGone -ge 0 -and $fgMs -ge 0){break}; Start-Sleep -Milliseconds 85 }; $env.app.Refresh(); $summary.closeHost="sent=$sent;gameGoneMs=$gameGone;hostGoneMs=$hostGone;mainForegroundMs=$fgMs;appAlive=$(-not $env.app.HasExited);residualPids=[$(@(Get-R47Games $env|ForEach-Object{[int]$_.Id}) -join ',')]"
 Ack47 $checks 'normal-close-host-ends-own-game-returns-main-resid0' ($sent -and $gameGone -ge 0 -and $hostGone -ge 0 -and $fgMs -ge 0 -and (-not $env.app.HasExited) -and @(Get-R47Games $env).Count -eq 0) $summary.closeHost
 $summary.status='completed'
} catch { $summary.error="$($_.Exception.Message)"; $summary.status='error'; N47 "[$($env.tag)] ERROR $($summary.error)" }
finally{
 $summary.checks=@($checks); Save-R52Txt $env $summary
 # save logs even if error
 try{ $la=@(LogLinesR52 $env); if($la.Count -gt 0){ [IO.File]::WriteAllText((Join-Path $env.ev 'hostlog.txt'),((@($la)|ForEach-Object{[string]$_}) -join "`n")+"`n",(New-Object System.Text.UTF8Encoding($false))) } }catch{}
 # cleanup separate/safe: detach own game top-level before force H kill; prefer normal close already done
 foreach($p in @(Get-R47Games $env)){ try{ if($p.MainWindowHandle -and [long]$p.MainWindowHandle -ne 0){ [void][Win32R52]::SetParent([IntPtr][long]$p.MainWindowHandle,[IntPtr]::Zero); [void][Win32R52]::ShowWindow([IntPtr][long]$p.MainWindowHandle,5) } }catch{} }
 if($env.app -and -not $env.app.HasExited){ try{ $h=Get-HostWindow $env.pid; if($h){ [void][CompatTriage.WinProbe]::CloseWindow([IntPtr][long]$h.hwndValue); Start-Sleep -Milliseconds 1200 } }catch{}; try{ if(-not $env.app.HasExited){ Stop-Process -Id $env.pid -Force -ErrorAction SilentlyContinue } }catch{} }
 Start-Sleep -Milliseconds 350; foreach($p in @(Get-R47Games $env)){ try{ Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }catch{} }; Start-Sleep -Milliseconds 400
 $summary.cleanup="gtboxPids=[$(@(Get-Process -Name GTBox -ErrorAction SilentlyContinue|ForEach-Object{[int]$_.Id}) -join ',')];gamePids=[$(@(Get-R47Games $env|ForEach-Object{[int]$_.Id}) -join ',')]"; Save-R52Txt $env $summary
 foreach($c in $checks){ Write-Host ("[{0}] {1} :: {2}" -f $(if($c.ok){'PASS'}else{'FAIL'}),$c.id,$c.detail) }; Write-Host ("TAG=$Tag status=$($summary.status) error=$($summary.error)")
 if($summary.status -ne 'completed' -or @($checks|Where-Object{-not $_.ok}).Count -gt 0){ exit 1 } else { exit 0 }
}
