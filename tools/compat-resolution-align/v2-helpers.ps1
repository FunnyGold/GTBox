#requires -Version 5.1
# R42 follow-persist helpers reused from fixed R41 runner (external audit only)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
$repoRoot = 'H:\File\DeepSeek\GTBox'
if (-not ('CompatTriage.WinProbe' -as [type])) { Add-Type -Path (Join-Path $repoRoot 'tools\compat-triage\WinProbe.cs') -ReferencedAssemblies @('System.Drawing.dll') }
if (-not ('CompatAspect.WinAspect' -as [type])) { Add-Type -Path (Join-Path $repoRoot 'tools\compat-aspect\WinAspect.cs') }
if (-not ('R41Native' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class R41Native {
 [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
 [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
 [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
 [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
 [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
 [DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint action, uint param, out RECT rect, uint flags);
 [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 public static int[] GetWorkArea(){ RECT r; SystemParametersInfo(0x0030,0,out r,0); return new int[]{r.Left,r.Top,r.Right-r.Left,r.Bottom-r.Top}; }
}
'@
}
[void][CompatTriage.WinProbe]::SetProcessDPIAware()
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch {}
$script:utf8 = New-Object System.Text.UTF8Encoding($false)
$script:nowIso = { param($t) ([datetimeoffset]$t).ToString('yyyy-MM-ddTHH:mm:ss.fffzzz') }
function Now-Iso { return [datetimeoffset]::Now.ToString('yyyy-MM-ddTHH:mm:ss.fffzzz') }
function Write-Utf8([string]$path,[string]$text) { [IO.File]::WriteAllText($path,$text,$script:utf8) }
function Set-DKey($dict,[string]$key,$value) { if($dict.Contains($key)){ $dict[$key]=$value } else { $dict.Add($key,$value) } }
function Save-Json([string]$path,$obj,[int]$depth=20) { Write-Utf8 $path ((ConvertTo-Json -InputObject $obj -Depth $depth) + "`n") }
function Get-GameId([string]$exePath) { $norm=[IO.Path]::GetFullPath($exePath).TrimEnd('\','/'); $md5=[Security.Cryptography.MD5]::Create(); $hash=$md5.ComputeHash([Text.Encoding]::UTF8.GetBytes($norm.ToLowerInvariant())); return ((@([BitConverter]::ToString($hash) -replace '-','')) -join '').ToLowerInvariant() }
function Get-AllProcesses { return @(Get-CimInstance Win32_Process | Select-Object ProcessId,ParentProcessId,Name,ExecutablePath,CommandLine) }
function Get-AllGameProcesses { return @(Get-Process -Name 'Game','UTW_Gothic-Win64-Shipping' -ErrorAction SilentlyContinue) }
function Get-OurGameProcesses($procs) { $list=@(); foreach($p in @($procs)){ try{ if($p.Path -and ([IO.Path]::GetFullPath($p.Path)).StartsWith($script:curGameRootSlash,[StringComparison]::OrdinalIgnoreCase)){ $list += $p } }catch{} }; return $list }
function Get-WinInfoList([int]$HwndInt) { try { return @([CompatTriage.WinProbe]::WindowsOf(@($HwndInt)) | Where-Object { $_.visible }) } catch { return @() } }
function Get-MainWindow([int]$ProcId) { $ws=Get-WinInfoList $ProcId; return ($ws | Where-Object { $_.title -eq 'GTBox — 游戏翻译工作台' } | Select-Object -First 1) }
function Get-HostWindow([int]$ProcId) { $ws=Get-WinInfoList $ProcId; $h=@($ws | Where-Object { $_.title -like 'GTBox · *' } | Sort-Object @{Expression={$_.rect[2]*$_.rect[3]};Descending=$true}); if($h.Count -gt 0){return $h[0]}; return $null }
function Get-OverlayWindow([int]$ProcId) { $ws=Get-WinInfoList $ProcId; $h=@($ws | Where-Object { $_.title -eq 'GTBox 覆盖层' } | Sort-Object @{Expression={$_.rect[2]*$_.rect[3]};Descending=$true}); if($h.Count -gt 0){return $h[0]}; return $null }
function Get-UiaElements([long]$Hwnd) {
    $els=@()
    try {
        $root=[System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Hwnd)
        $all=$root.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition)
        foreach($e in $all){
            try { $ct=$e.Current.ControlType.ProgrammaticName -replace '^ControlType\.',''; $r=$e.Current.BoundingRectangle; $els += [ordered]@{ type=$ct; name=[string]$e.Current.Name; aid=[string]$e.Current.AutomationId; cls=[string]$e.Current.ClassName; offscreen=[bool]$e.Current.IsOffscreen; enabled=[bool]$e.Current.IsEnabled; left=[int]$r.Left; top=[int]$r.Top; width=[int]$r.Width; height=[int]$r.Height } } catch {}
        }
    } catch {}
    return @($els)
}
function Invoke-UiaButton([long]$Hwnd,[string]$Name,[double]$Timeout=8) {
    $swb=[Diagnostics.Stopwatch]::StartNew()
    while($swb.Elapsed.TotalSeconds -lt $Timeout) {
        try {
            $root=[System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Hwnd)
            $cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$Name)
            $found=$root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond)
            if($found -ne $null){
                try { $found.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); return $true } catch {
                    $r=$found.Current.BoundingRectangle; if($r.Width -ge 3 -and $r.Height -ge 3){ [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$Hwnd); Start-Sleep -Milliseconds 150; [CompatTriage.WinProbe]::RealClick([int]($r.Left+$r.Width/2),[int]($r.Top+$r.Height/2)); return $true }
                }
            }
        } catch {}
        Start-Sleep -Milliseconds 150
    }
    return $false
}
function Measure-NativeWindow([long]$HwndVal,[string]$label) {
    $hw=[IntPtr][long]$HwndVal
    $wr=New-Object R41Native+RECT; $cr=New-Object R41Native+RECT; $pt=New-Object R41Native+POINT; $pt.X=0; $pt.Y=0
    $okR=[R41Native]::GetWindowRect($hw,[ref]$wr); $okC=[R41Native]::GetClientRect($hw,[ref]$cr); [void][R41Native]::ClientToScreen($hw,[ref]$pt)
    $dpi=[int][R41Native]::GetDpiForWindow($hw); if($dpi -le 0){$dpi=96}
    $w=$wr.Right-$wr.Left; $h=$wr.Bottom-$wr.Top; $cw=$cr.Right; $ch=$cr.Bottom
    return [ordered]@{ label=$label; title=''; cls=''; pid=0; topLevel=$false; parent=''; style=''; hwnd=('0x'+$HwndVal.ToString('X')); hwndValue=$HwndVal; okRect=$okR; okClient=$okC; leftPx=$wr.Left; topPx=$wr.Top; rightPx=$wr.Right; bottomPx=$wr.Bottom; widthPx=$w; heightPx=$h; clientWidthPx=$cw; clientHeightPx=$ch; clientOriginPx=@($pt.X,$pt.Y); dpi=$dpi; widthDip=[math]::Round($w*96.0/$dpi,2); heightDip=[math]::Round($h*96.0/$dpi,2); clientWidthDip=[math]::Round($cw*96.0/$dpi,2); clientHeightDip=[math]::Round($ch*96.0/$dpi,2); centerPx=@([int]($wr.Left+$w/2),[int]($wr.Top+$h/2)); zoomed=[bool][R41Native]::IsZoomed($hw); foreground=[bool]([R41Native]::GetForegroundWindow().ToInt64() -eq $HwndVal) }
}
function Get-RectIntersect([int[]]$a,[int[]]$b){ $l=[Math]::Max($a[0],$b[0]); $t=[Math]::Max($a[1],$b[1]); $r=[Math]::Min($a[0]+$a[2],$b[0]+$b[2]); $b2=[Math]::Min($a[1]+$a[3],$b[1]+$b[3]); return [ordered]@{ inside=($l -ge $a[0] -and $t -ge $a[1] -and $r -le ($a[0]+$a[2]) -and $b2 -le ($a[1]+$a[3])); intersectionW=[Math]::Max(0,$r-$l); intersectionH=[Math]::Max(0,$b2-$t) } }
function Measure-State([string]$label,[int]$ProcId,[int[]]$GamePids,[string]$EvDir,[bool]$CapturePixels=$true) {
    $st=[ordered]@{ label=$label; at=Now-Iso; stageAt=Now-Iso; error=''; host= $null; main=$null; overlay=$null; hostArea=$null; hostAreaUia=$null; game=$null; procStats=@(); nativeRef=$null; pixels=$null }
    $hw=Get-HostWindow $ProcId; if(-not $hw){ $st.error='host window GTBox · * missing'; return $st }
    $st.host=Measure-NativeWindow ([long]$hw.hwndValue) 'host'
    Set-DKey $st.host 'title' ([string]$hw.title); Set-DKey $st.host 'cls' ([string]$hw.cls); Set-DKey $st.host 'pid' ([int]$ProcId)
    $work=[R41Native]::GetWorkArea(); Set-DKey $st.host 'workArea' $work
    $wcx=$work[0]+$work[2]/2.0; $wcy=$work[1]+$work[3]/2.0; Set-DKey $st.host 'workCenterPx' @([int]$wcx,[int]$wcy); Set-DKey $st.host 'centerDeltaPx' @([math]::Round($st.host.centerPx[0]-$wcx,1),[math]::Round($st.host.centerPx[1]-$wcy,1))
    $mw=Get-MainWindow $ProcId; if($mw){ $st.main=Measure-NativeWindow ([long]$mw.hwndValue) 'main'; $st.main.title=[string]$mw.title }
    $ovw=Get-OverlayWindow $ProcId; if($ovw){ $st.overlay=[ordered]@{ hwnd=$ovw.hwnd; rect=@($ovw.rect); visible=$ovw.visible } }
    $desc=@([CompatAspect.WinAspect]::Descendants([long]$hw.hwndValue))
    $stat=@($desc | Where-Object { $_.visible -and $_.cls -eq 'Static' } | Sort-Object @{Expression={$_.rect[2]*$_.rect[3]};Descending=$true})
    if($stat.Count -gt 0){ $s=$stat[0]; $st.hostArea=[ordered]@{ source='Win32Static'; hwnd=$s.hwnd; cls=$s.cls; rect=@($s.rect); client=@($s.client); widthPx=[int]$s.rect[2]; heightPx=[int]$s.rect[3]; leftPx=[int]$s.rect[0]; topPx=[int]$s.rect[1]; widthDip=[math]::Round([double]$s.rect[2]*96.0/$st.host.dpi,2); heightDip=[math]::Round([double]$s.rect[3]*96.0/$st.host.dpi,2) } }
    $uia=Get-UiaElements ([long]$hw.hwndValue); Save-Json (Join-Path $EvDir ("uia-host-$label.json")) $uia
    $ha=@($uia | Where-Object { $_.aid -match 'HostArea|GameArea|HostSurface' -or $_.name -match 'HostArea|GameArea|HostSurface' })
    if($ha.Count -gt 0){ $a=$ha[0]; $st.hostAreaUia=[ordered]@{ name=$a.name; aid=$a.aid; type=$a.type; rect=@($a.left,$a.top,$a.width,$a.height); widthPx=$a.width; heightPx=$a.height; widthDip=[math]::Round($a.width*96.0/$st.host.dpi,2); heightDip=[math]::Round($a.height*96.0/$st.host.dpi,2) } }
    $kids=@($desc | Where-Object { $_.visible -and ($GamePids -contains [int]$_.pid) -and $_.rect[2] -gt 100 -and $_.rect[3] -gt 80 -and $_.cls -ne 'Static' } | Sort-Object @{Expression={$_.rect[2]*$_.rect[3]};Descending=$true})
    if($kids.Count -gt 0){
        $k=$kids[0]; $gm=Measure-NativeWindow ([long]$k.hwndValue) 'game'
        Set-DKey $gm 'cls' ([string]$k.cls); Set-DKey $gm 'title' ([string]$k.title); Set-DKey $gm 'pid' ([int]$k.pid); Set-DKey $gm 'topLevel' ([bool]$k.topLevel); Set-DKey $gm 'parent' ([string]$k.parent); Set-DKey $gm 'style' ([string]$k.style); Set-DKey $gm 'winRect' @($k.rect); Set-DKey $gm 'client' @($k.client); Set-DKey $gm 'aspectWindow' ([math]::Round($gm.widthPx/[Math]::Max(1,$gm.heightPx),4)); Set-DKey $gm 'aspectClient' ([math]::Round($gm.clientWidthPx/[Math]::Max(1,$gm.clientHeightPx),4))
        if($st.hostArea){
            $sr=$st.hostArea.rect; $gr=@($k.rect); $l=$gr[0]-$sr[0]; $t=$gr[1]-$sr[1]; $r=($sr[0]+$sr[2])-($gr[0]+$gr[2]); $b=($sr[1]+$sr[3])-($gr[1]+$gr[3])
            $gm.relLeft=$l; $gm.relTop=$t; $gm.relRight=$r; $gm.relBottom=$b; $gm.insideHostArea=($l -ge -2 -and $t -ge -2 -and $r -ge -2 -and $b -ge -2); $gm.centeredInHostArea=([Math]::Abs($l-$r) -le 2 -and [Math]::Abs($t-$b) -le 2)
            $gm.samePixelsAsHostArea=([Math]::Abs($gr[2]-$sr[2]) -le 1 -and [Math]::Abs($gr[3]-$sr[3]) -le 1)
        }
        $st.game=$gm
        if($CapturePixels -and -not $NoPixels){
            $png=Join-Path $EvDir ("S-$label-game.png")
            if([CompatTriage.WinProbe]::CaptureWindowRect([IntPtr][long]$hw.hwndValue,[int]$k.rect[0],[int]$k.rect[1],[int]$k.rect[2],[int]$k.rect[3],$png)){ try { $ps=[CompatTriage.WinProbe]::Stats($png); $st.pixels=[ordered]@{ meanLuma=$ps.meanLuma; stdLuma=$ps.stdLuma; darkRatio=$ps.darkRatio; distinctColors=$ps.distinctColors; png=$png } } catch { $st.pixels=[ordered]@{ error=$_.Exception.Message; png=$png } } }
        }
    } else { $st.error='embedded game child not found in host descendants' }
    $pids=@($ProcId)+@($GamePids); $psList=@(); foreach($id in $pids){ $gp=Get-Process -Id $id -ErrorAction SilentlyContinue; if($gp){ try { $psList += [ordered]@{ pid=$id; name=$gp.ProcessName; responding=[bool]$gp.Responding; cpuSec=[math]::Round([double]$gp.CPU,2); wsMB=[math]::Round($gp.WorkingSet64/1MB,1); threads=$gp.Threads.Count } }catch{} } }
    $st.procStats=$psList
    return $st
}
function Open-OverlayPanel([int]$ProcId,[string]$EvDir,[string]$suffix) {
    $ov=Get-OverlayWindow $ProcId; if(-not $ov){ return $false }
    $els=@(Get-UiaElements ([long]$ov.hwndValue)); Save-Json (Join-Path $EvDir ("uia-overlay-before-$suffix.json")) $els
    $actionNames=@($els | Where-Object { -not $_.offscreen -and ($_.name -eq '强制重排' -or $_.name -eq '重新嵌入' -or $_.name -eq $AlignText -or ($_.name -like '*对齐*' -and $_.name -like '*分辨率*')) })
    if($ov.rect[2] -gt 150 -and $actionNames.Count -gt 0){ return $true }
    $cx=[int]($ov.rect[0]+$ov.rect[2]/2); $cy=[int]($ov.rect[1]+$ov.rect[3]/2)
    [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$ov.hwndValue); Start-Sleep -Milliseconds 250
    [CompatTriage.WinProbe]::RealClick($cx,$cy); Start-Sleep -Milliseconds 900
    $ov2=Get-OverlayWindow $ProcId; if(-not $ov2){ return $false }
    $els2=@(Get-UiaElements ([long]$ov2.hwndValue)); Save-Json (Join-Path $EvDir ("uia-overlay-open-$suffix.json")) $els2
    $names=@($els2 | Where-Object { $_.name -and -not $_.offscreen } | ForEach-Object { $_.name })
    $has=@($els2 | Where-Object { -not $_.offscreen -and ($_.name -eq '强制重排' -or $_.name -eq '重新嵌入' -or $_.name -eq $AlignText -or ($_.name -like '*对齐*' -and $_.name -like '*分辨率*')) }).Count -gt 0
    return $has
}
function Find-OverlayCenter($els,[string]$text,[bool]$containsAlign=$false){
    $hit=@($els | Where-Object { -not $_.offscreen -and $_.name -eq $text -and $_.width -ge 3 -and $_.height -ge 3 })
    if($hit.Count -eq 0 -and $containsAlign){ $hit=@($els | Where-Object { -not $_.offscreen -and $_.name -like '*对齐*' -and $_.name -like '*分辨率*' -and $_.width -ge 3 -and $_.height -ge 3 }) }
    if($hit.Count -eq 0){ return $null }
    $e=$hit[0]; return @{ name=$e.name; x=[int]($e.left+$e.width/2); y=[int]($e.top+$e.height/2); w=$e.width; h=$e.height }
}
function Click-OverlayAction([int]$ProcId,[string]$EvDir,[string]$text,[string]$suffix,[bool]$containsAlign=$false){
    $ok=Open-OverlayPanel $ProcId $EvDir $suffix; if(-not $ok){ return [ordered]@{ clicked=$false; reason='overlay not open/action controls missing'; text=$text } }
    $c=$null; $ov=$null; $els=@()
    for($try=0; $try -lt 24; $try++){
        Start-Sleep -Milliseconds 200
        $ov=Get-OverlayWindow $ProcId; if(-not $ov){ continue }
        $els=@(Get-UiaElements ([long]$ov.hwndValue)); $c=Find-OverlayCenter $els $text $containsAlign
        if($null -ne $c){ break }
        if($ov.rect[2] -le 150){ [void](Open-OverlayPanel $ProcId $EvDir ($suffix+'-retry')) }
    }
    if($null -eq $c){ Save-Json (Join-Path $EvDir ("uia-overlay-missing-$suffix.json")) $els; $names=@($els | Where-Object { $_.name -and -not $_.offscreen } | ForEach-Object { $_.name }); return [ordered]@{ clicked=$false; reason='target action not found'; text=$text; overlayNames=@($names | Select-Object -Unique) } }
    [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$ov.hwndValue); Start-Sleep -Milliseconds 180; [CompatTriage.WinProbe]::RealClick($c.x,$c.y); Start-Sleep -Milliseconds 200
    return [ordered]@{ clicked=$true; actualName=$c.name; point=@($c.x,$c.y); overlayHwnd=$ov.hwnd }
}
function Copy-HostLogs([string]$DataDir,[string]$EvDir,[string]$suffix) {
    $ld=Join-Path $DataDir 'logs'; if(-not(Test-Path $ld)){ return @() }
    $copied=@(); foreach($f in @(Get-ChildItem $ld -File -ErrorAction SilentlyContinue)){ $dst=Join-Path $EvDir ("host-$suffix-$($f.Name)"); Copy-Item -LiteralPath $f.FullName -Destination $dst -Force; $copied += $dst }; return $copied
}
function Get-ClampExpected($st,$nativeRef) {
    if(-not $st -or -not $st.host -or -not $st.host.workArea -or -not $nativeRef -or -not $nativeRef.client){ return $false }
    $nw=[double]$nativeRef.client[0]; $nh=[double]$nativeRef.client[1]; $aw=[double]$st.host.workArea[2]-16.0; $ah=[double]$st.host.workArea[3]-38.0
    return ($nw -gt ($aw+1) -or $nh -gt ($ah+1))
}
function Get-AlignChecks($st,$nativeRef) {
    $chk=@(); if($st.error -or -not $st.game -or -not $st.hostArea){ $chk += [ordered]@{ id='measured-state-valid'; ok=$false; detail=$st.error }; return $chk }
    $g=$st.game; $ha=$st.hostArea; $work=$st.host.workArea; $clamp=Get-ClampExpected $st $nativeRef
    $nw=$null; $nh=$null; if($nativeRef -and $nativeRef.client){ $nw=[double]$nativeRef.client[0]; $nh=[double]$nativeRef.client[1] }
    # 确认规格：Host总窗DIP = HostAreaDIP + 边框16×38 DIP（侧栏收起）；容差2.5DIP
    $bw=[Math]::Abs(($st.host.widthDip-[double]$ha.widthDip)-16.0); $bh=[Math]::Abs(($st.host.heightDip-[double]$ha.heightDip)-38.0)
    $chk += [ordered]@{ id='host-total-border-plus-area-DIP'; ok=($bw -le 2.5 -and $bh -le 2.5); detail="hostDip=$($st.host.widthDip)x$($st.host.heightDip) areaDip=$($ha.widthDip)x$($ha.heightDip) delta=$([math]::Round($st.host.widthDip-[double]$ha.widthDip,2))x$([math]::Round($st.host.heightDip-[double]$ha.heightDip,2)) expected=16x38 DIP" }
    if($clamp){
        $aw=[double]$work[2]-16.0; $ah=[double]$work[3]-38.0; $aspect=[Math]::Abs($ha.widthDip/[Math]::Max(0.001,$ha.heightDip)-$nw/[Math]::Max(0.001,$nh)); $fits=($ha.widthDip -le ($aw+2.5) -and $ha.heightDip -le ($ah+2.5) -and $ha.widthDip -le ($nw+1) -and $ha.heightDip -le ($nh+1))
        $chk += [ordered]@{ id='hostArea-clamp-fits-workarea-aspect'; ok=($fits -and $aspect -le 0.01); detail="CLAMP expected nativeRef=${nw}x${nh} availableAreaDIP=$([math]::Round($aw,1))x$([math]::Round($ah,1)) hostAreaDip=$($ha.widthDip)x$($ha.heightDip) aspectDelta=$([math]::Round($aspect,4))" }
        $gOK=(([Math]::Abs($g.clientWidthPx-$nw) -le 1 -and [Math]::Abs($g.clientHeightPx-$nh) -le 1) -or ([Math]::Abs($g.aspectClient-$nativeRef.aspectClient) -le 0.01 -and $g.clientWidthPx -le ($nw+1) -and $g.clientHeightPx -le ($nh+1)))
        $chk += [ordered]@{ id='gameClient-native-or-proportional-clamp'; ok=$gOK; detail="CLAMP expected nativeRef=$($nw)x$($nh) gameClient=$($g.clientWidthPx)x$($g.clientHeightPx) aspect=$($g.aspectClient)" }
        $areaOK=($ha.widthDip -le ($aw+2.5) -and $ha.heightDip -le ($ah+2.5) -and $aspect -le 0.01 -and $ha.widthDip -le ($nw+1) -and $ha.heightDip -le ($nh+1))
        $chk += [ordered]@{ id='hostArea-gameClient-clamped-consistency'; ok=($areaOK -and ([Math]::Abs($g.clientWidthPx-$ha.widthPx) -le 2 -or [Math]::Abs($g.clientWidthPx-$nw) -le 1)); detail="hostArea=$($ha.widthPx)x$($ha.heightPx) gameClient=$($g.clientWidthPx)x$($g.clientHeightPx) clamp=$clamp" }
    } else {
        $same=([Math]::Abs($g.clientWidthPx-$ha.widthPx) -le 1 -and [Math]::Abs($g.clientHeightPx-$ha.heightPx) -le 1)
        $chk += [ordered]@{ id='hostArea-equals-gameClient-1to1'; ok=$same; detail="hostArea=$($ha.widthPx)x$($ha.heightPx) gameClient=$($g.clientWidthPx)x$($g.clientHeightPx) nativeRef=$(if($nw){"${nw}x${nh}"}else{'missing'}) clamp=$clamp" }
        if($nw){ $chk += [ordered]@{ id='gameClient-equals-nativeRef'; ok=([Math]::Abs($g.clientWidthPx-$nw) -le 1 -and [Math]::Abs($g.clientHeightPx-$nh) -le 1); detail="nativeRef=${nw}x${nh} gameClient=$($g.clientWidthPx)x$($g.clientHeightPx)" } } else { $chk += [ordered]@{ id='gameClient-equals-nativeRef'; ok=$false; detail='nativeRef missing' } }
    }
    $chk += [ordered]@{ id='game-inside-centered-hostArea'; ok=([bool]$g.insideHostArea -and [bool]$g.centeredInHostArea -and [bool]$g.samePixelsAsHostArea); detail="inside=$($g.insideHostArea) centered=$($g.centeredInHostArea) samePx=$($g.samePixelsAsHostArea) rel=$($g.relLeft)/$($g.relTop)/$($g.relRight)/$($g.relBottom) clamp=$clamp" }
    if($work){ $wr=@($work); $hr=@($st.host.leftPx,$st.host.topPx,$st.host.widthPx,$st.host.heightPx); $ri=Get-RectIntersect $wr $hr; $chk += [ordered]@{ id='host-within-workarea'; ok=[bool]$ri.inside; detail="work=$($wr -join ',') host=$($hr -join ',')" } }
    return $chk
}
