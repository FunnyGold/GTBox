#requires -Version 5.1
<#
Round41 独立重复测试：悬浮栏「对齐游戏分辨率」— H真实安装版 + 真实WOLF2.23/UTW库洛 direct exe，无副本/无备份/不改存档。
准备/运行方式（只写外部audit；不写repo/产品/模板/真实库）：
  powershell -NoProfile -STA -ExecutionPolicy Bypass -File run-resolution-align-r41.ps1 -Engine WOLF -Repeats 3
  powershell -NoProfile -STA -ExecutionPolicy Bypass -File run-resolution-align-r41.ps1 -Engine UTW  -Repeats 3
  （可 -Engines WOLF,UTW -Repeats 3 一次按引擎×轮次执行；需空档，遇到其他GTBox/同引擎进程会等待或拒绝）
每轮全新隔离data/home；启动前确认无其它GTBox/同引擎游戏；输出 evidence\<Engine>-r<n>\result.json+截图+host log，根matrix-summary.json/txt。
本脚本只读测量真实窗口/真实UIA点击/真实日志；不mock。AlignText参数默认「对齐游戏分辨率」，若新UI文案不同可传 -AlignText，并会保存overlay UIA names。
#>
param(
 [string]$HostExe = 'H:\Game\Other\GTBox\GTBox.exe',
 [ValidateSet('WOLF','UTW')] [string[]]$Engines = @('WOLF','UTW'),
 [int]$Repeats = 3,
 [int]$StartRound = 1,
 [string]$OutRoot = 'H:\File\DeepSeek\gtbox-audit-20261224\r41-resolution-align',
 [string]$AlignText = '对齐游戏分辨率',
 [int]$WaitFreeSec = 90,
 [int]$EmbedSettleMs = 1800,
 [int]$AlignSettleMs = 1600,
 [int]$ActionSettleMs = 1800,
 [int]$ReembedSettleMs = 2800,
 [switch]$NoPixels,
 [switch]$KeepWork,
 [switch]$StopOnFail
)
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
function Invoke-R41Round([string]$Eng,[int]$Round,[string]$OutRoot) {
    $cfg=$script:engineCfg[$Eng]; $script:curGameRootSlash=[IO.Path]::GetFullPath($cfg.gameRoot).TrimEnd('\')+'\'
    $roundName=("{0}-r{1}" -f $Eng,$Round); $roundRoot=Join-Path $OutRoot ("work\$roundName"); $dataDir=Join-Path $roundRoot 'data'; $homeDir=Join-Path $roundRoot 'home'; $evDir=Join-Path $OutRoot ("evidence\$roundName")
    if(Test-Path $roundRoot){ Remove-Item -LiteralPath ([IO.Path]::GetFullPath($roundRoot)) -Recurse -Force }
    if(Test-Path $evDir){ Remove-Item -LiteralPath ([IO.Path]::GetFullPath($evDir)) -Recurse -Force }
    foreach($d in @($dataDir,(Join-Path $dataDir 'backups'),(Join-Path $dataDir 'covers'),(Join-Path $dataDir 'games'),(Join-Path $dataDir 'logs'),(Join-Path $dataDir 'projects'),(Join-Path $dataDir 'save-backups'),(Join-Path $dataDir 'save-edits'),(Join-Path $dataDir 'tmp'),$evDir,(Join-Path $homeDir 'AppData\Roaming'),(Join-Path $homeDir 'AppData\Local'),(Join-Path $homeDir 'Temp'))){ [void](New-Item -ItemType Directory -Force -Path $d) }
    $events=New-Object System.Collections.ArrayList; $script:curEvents=$events
    function NoteL([string]$m){ $line=(Get-Date).ToString('HH:mm:ss.fff')+' '+$m; [void]$script:curEvents.Add($line); Write-Host $line }
    $rec=[ordered]@{ verifier='r41-resolution-align'; engine=$Eng; round=$Round; startedAt=(Now-Iso); requestedExe=$HostExe; hMeta=$null; gameExe=$cfg.exe; gameTitle=$cfg.title; dataDir=$dataDir; homeDir=$homeDir; appPid=0; mainHwnd=''; clickedInjectRun=$false; injectAt=$null; gamePids=@(); nativeRef=$null; embeddedAt=$null; embedAtSec=-1; stages=[ordered]@{}; actions=(New-Object System.Collections.ArrayList); overlayUi=@(); close=[ordered]@{}; after=@{}; checks=[ordered]@{}; events=@(); error=''; status='pending'; finishedAt='' }
    $app=$null; $trackedPids=@()
    $script:swRound=[Diagnostics.Stopwatch]::StartNew()
    try {
        # 等空档：无任何GTBox 且无目标引擎游戏/同进程（最多WaitFreeSec；开始时先检查）
        $swFree=[Diagnostics.Stopwatch]::StartNew(); $free=$false
        while($swFree.Elapsed.TotalSeconds -lt $WaitFreeSec){
            $gt=@(Get-Process -Name GTBox -ErrorAction SilentlyContinue); $gp=@(Get-Process -Name $cfg.procName -ErrorAction SilentlyContinue | Where-Object { try { $_.Path -and ([IO.Path]::GetFullPath($_.Path)).StartsWith($script:curGameRootSlash,[StringComparison]::OrdinalIgnoreCase) } catch {$false} })
            if($gt.Count -eq 0 -and $gp.Count -eq 0){ $free=$true; break }
            Start-Sleep -Milliseconds 1000
        }
        if(-not $free){ $busyNames=@(); foreach($bp in @(Get-Process -Name GTBox -ErrorAction SilentlyContinue)){ $busyNames += ($bp.ProcessName+'#'+$bp.Id) }; foreach($bp in @(Get-Process -Name $cfg.procName -ErrorAction SilentlyContinue)){ $busyNames += ($bp.ProcessName+'#'+$bp.Id) }; throw ("等待空档超时：GTBox/游戏仍占用 " + ($busyNames -join ',')) }
        $rec.waitedForFreeSec=[math]::Round($swFree.Elapsed.TotalSeconds,1)
        if(-not(Test-Path -LiteralPath $HostExe)){ throw "HostExe 不存在：$HostExe" }
        $hi=Get-Item -LiteralPath $HostExe; $hh=(Get-FileHash -LiteralPath $HostExe -Algorithm SHA256).Hash
        $rec.hMeta=[ordered]@{ path=$HostExe; length=$hi.Length; mtime=$hi.LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss'); fileVersion=$hi.VersionInfo.FileVersion; productVersion=$hi.VersionInfo.ProductVersion; sha256=$hh }
        NoteL "H=$HostExe FileVersion=$($hi.VersionInfo.FileVersion) ProductVersion=$($hi.VersionInfo.ProductVersion) SHA=$hh data=$dataDir"
        # settings 隔离（echo/provider无网络；不自动更新/不备份；overlay skip guide）
        $settings=[ordered]@{ Version=1; SourceLang='ja'; TargetLang='zh-CN'; ProviderId='echo'; Concurrency=1; BatchOverride=1; TimeoutSeconds=10; AutoCoverOnLaunch=$false; AutoBackupBeforePatch=$false; UpdateAutoCheck=$false; UpdateFeedUrl=''; SettingsSchema=1; EmbedLaunchMode='follow'; EmbedFixedWidth=1280; EmbedFixedHeight=720; EmbedDesignAspect='auto'; EmbedAspect='fit'; EmbedAutoRelayout=$true; EmbedFixDpiScaling=$true; EmbedHideSystemCursor=$true; EmbedCalibrationOffsetX=0; EmbedCalibrationOffsetY=0; EmbedCalibrationScalePercent=100; HostOverlayGuideNeverShow=$true; HostOverlayAutoFade=$false; WindowWidth=1320; WindowHeight=840; AllowIl2CppAutoInstall=$false; InstallRuntimePlugin=$false; Providers=@([ordered]@{Id='echo';Enabled=$true;BaseUrl='';MaxCharsPerRequest=5000;RequestsPerSecond=100}) }
        Save-Json (Join-Path $dataDir 'settings.json') $settings 12; Write-Utf8 (Join-Path $dataDir 'glossary.json') '[]'; Write-Utf8 (Join-Path $dataDir 'tags.json') '[]'
        $entry=[ordered]@{ Id=(Get-GameId $cfg.exe); ExePath=$cfg.exe; RootDir=$cfg.gameRoot; EngineId='generic'; EngineName='自定义/未识别引擎（通用文本）'; Title=$cfg.title; TitleTranslated=''; CoverPath=''; AddedAt=1797800000000; LastLaunchAt=0; Notes="compat Round41 isolated ($Eng)"; Favorite=$false; Hidden=$false; RunInJapanese=$false; TagIds=@() }
        Save-Json (Join-Path $dataDir 'library.json') @($entry) 12
        $psi=New-Object System.Diagnostics.ProcessStartInfo; $psi.FileName=$HostExe; $psi.WorkingDirectory=Split-Path -Parent $HostExe; $psi.UseShellExecute=$false
        $psi.EnvironmentVariables['GTBOX_DATA_DIR']=$dataDir; $psi.EnvironmentVariables['GTBOX_NEW_OVERLAY_SKIP_GUIDE']='1'
        $psi.EnvironmentVariables['APPDATA']=(Join-Path $homeDir 'AppData\Roaming'); $psi.EnvironmentVariables['LOCALAPPDATA']=(Join-Path $homeDir 'AppData\Local'); $psi.EnvironmentVariables['TEMP']=(Join-Path $homeDir 'Temp'); $psi.EnvironmentVariables['TMP']=(Join-Path $homeDir 'Temp'); $psi.EnvironmentVariables['USERPROFILE']=$homeDir
        $app=[Diagnostics.Process]::Start($psi); $rec.appPid=$app.Id; $script:appPid=$app.Id; NoteL "started own H PID=$($app.Id)"
        $swMain=[Diagnostics.Stopwatch]::StartNew(); $mainW=$null
        while($swMain.Elapsed.TotalSeconds -lt 40 -and -not $mainW){ $mainW=Get-MainWindow $app.Id; if(-not $mainW){ Start-Sleep -Milliseconds 250 } }
        if(-not $mainW){ throw 'H主窗未出现(40s)' }; $rec.mainHwnd=[string]$mainW.hwnd; NoteL "main hwnd=$($rec.mainHwnd) title=$($mainW.title)"
        Start-Sleep -Milliseconds 1800
        $clicked=Invoke-UiaButton ([long]$mainW.hwndValue) '注入运行' 10; $rec.clickedInjectRun=$clicked; $rec.injectAt=Now-Iso; NoteL "UIA点击「注入运行」=$clicked"; if(-not $clicked){ throw '未找到/点击注入运行' }
        # 等游戏PID并捕获 nativeRef（嵌入前第一顶层窗口），再等嵌入
        $sw=[Diagnostics.Stopwatch]::StartNew(); $embedded=$false; $nativeCaptured=$false
        while($sw.Elapsed.TotalSeconds -lt $cfg.embedTimeoutSec){
            $gp=@(Get-OurGameProcesses (Get-Process -Name $cfg.procName -ErrorAction SilentlyContinue)); if($gp.Count -gt 0 -and $rec.gamePids.Count -eq 0 -and -not $nativeCaptured){ $rec.gamePids=@($gp | ForEach-Object { [int]$_.Id }); NoteL "游戏进程出现 PID=$($rec.gamePids -join ',') t+$([math]::Round($sw.Elapsed.TotalSeconds,2))s" }
            if(-not $nativeCaptured){
                foreach($gpid in $rec.gamePids){ try{ $tw=@([CompatAspect.WinAspect]::AllOfPid($gpid) | Where-Object { $_.visible -and $_.topLevel -and $_.rect[2] -gt 150 -and $_.rect[3] -gt 100 } | Sort-Object @{Expression={$_.rect[2]*$_.rect[3]};Descending=$true} | Select-Object -First 1); if($tw.Count -gt 0){ $w=$tw[0]; $nw=Measure-NativeWindow ([long]$w.hwndValue) 'nativeRef'; $rec.nativeRef=[ordered]@{ capturedAt=Now-Iso; atSec=[math]::Round($sw.Elapsed.TotalSeconds,2); hwnd=$w.hwnd; cls=$w.cls; title=$w.title; pid=$w.pid; rect=@($w.rect); client=@($nw.clientWidthPx,$nw.clientHeightPx); clientOriginPx=$nw.clientOriginPx; dpi=$nw.dpi; winW=$nw.widthPx; winH=$nw.heightPx; aspectClient=[math]::Round($nw.clientWidthPx/[Math]::Max(1,$nw.clientHeightPx),4) }; $nativeCaptured=$true; NoteL "nativeRef captured t+$($rec.nativeRef.atSec)s hwnd=$($w.hwnd) rect=$($w.rect -join ',') client=$($w.client -join 'x') dpi=$($nw.dpi)"; break } }catch{} }
            }
            if(-not $embedded -and $rec.gamePids.Count -gt 0 -and $nativeCaptured){
                $hw=Get-HostWindow $app.Id
                if($hw){ $desc=@([CompatAspect.WinAspect]::Descendants([long]$hw.hwndValue)); $stat=@($desc | Where-Object { $_.visible -and $_.cls -eq 'Static' -and $_.rect[2] -gt 100 -and $_.rect[3] -gt 80 }); $gk=@($desc | Where-Object { $_.visible -and ($rec.gamePids -contains [int]$_.pid) -and $_.rect[2] -gt 100 -and $_.rect[3] -gt 80 -and $_.cls -ne 'Static' }); if($stat.Count -gt 0 -and $gk.Count -gt 0){ $embedded=$true; $rec.embeddedAt=Now-Iso; $rec.embedAtSec=[math]::Round($sw.Elapsed.TotalSeconds,2); $rec.embeddedHwnd=$gk[0].hwnd; $rec.embeddedPid=[int]$gk[0].pid; NoteL "嵌入完成 t+$($rec.embedAtSec)s host=$($hw.hwnd) gameChild=$($gk[0].hwnd) pid=$($gk[0].pid) rect=$($gk[0].rect -join ',')" } }
            }
            if($embedded){ break }; Start-Sleep -Milliseconds 120
        }
        if(-not $embedded){ throw "嵌入超时($($cfg.embedTimeoutSec)s) gamePids=$($rec.gamePids -join ',') nativeCaptured=$nativeCaptured" }
        if(-not $nativeCaptured){ NoteL '警告：未捕获嵌入前nativeRef（UTW可能窗口已重排）' }
        Start-Sleep -Milliseconds $EmbedSettleMs
        $rec.stages['pre-align']=Measure-State 'pre-align' $app.Id $rec.gamePids $evDir
        NoteL "STAGE[pre-align] host=$($rec.stages['pre-align'].host.widthPx)x$($rec.stages['pre-align'].host.heightPx) area=$(if($rec.stages['pre-align'].hostArea){$rec.stages['pre-align'].hostArea.widthPx.ToString()+'x'+$rec.stages['pre-align'].hostArea.heightPx}else{'-'}) gameClient=$(if($rec.stages['pre-align'].game){$rec.stages['pre-align'].game.clientWidthPx.ToString()+'x'+$rec.stages['pre-align'].game.clientHeightPx}else{'-'})"
        # 展开悬浮栏并点击 对齐游戏分辨率
        $act=Click-OverlayAction $app.Id $evDir $AlignText 'align-1' $true; [void]$rec.actions.Add([ordered]@{name='align-1';at=Now-Iso;result=$act}); NoteL "动作 align-1 clicked=$($act.clicked) actual='$($act.actualName)' reason=$($act.reason)"; if(-not $act.clicked){ throw "悬浮栏未找到/无法点击对齐动作：$($act.reason)；overlayNames=$($act.overlayNames -join ' | ')" }
        Start-Sleep -Milliseconds $AlignSettleMs; $rec.stages['post-align-1']=Measure-State 'post-align-1' $app.Id $rec.gamePids $evDir
        # 幂等第二次对齐
        $act=Click-OverlayAction $app.Id $evDir $AlignText 'align-2' $true; [void]$rec.actions.Add([ordered]@{name='align-2';at=Now-Iso;result=$act}); NoteL "动作 align-2 clicked=$($act.clicked) actual='$($act.actualName)'"; if(-not $act.clicked){ throw '第二次对齐动作未找到/未点击' }
        Start-Sleep -Milliseconds $AlignSettleMs; $rec.stages['post-align-2']=Measure-State 'post-align-2' $app.Id $rec.gamePids $evDir
        # 强制重排 -> 再对齐
        $act=Click-OverlayAction $app.Id $evDir '强制重排' 'force-relayout'; [void]$rec.actions.Add([ordered]@{name='force-relayout';at=Now-Iso;result=$act}); NoteL "动作 强制重排 clicked=$($act.clicked) actual='$($act.actualName)'"; Start-Sleep -Milliseconds $ActionSettleMs; $rec.stages['after-force-relayout']=Measure-State 'after-force-relayout' $app.Id $rec.gamePids $evDir
        $act=Click-OverlayAction $app.Id $evDir $AlignText 'align-after-relayout' $true; [void]$rec.actions.Add([ordered]@{name='align-after-relayout';at=Now-Iso;result=$act}); NoteL "动作 align-after-relayout clicked=$($act.clicked) actual='$($act.actualName)'"; if(-not $act.clicked){ throw '强制重排后找不到对齐动作' }; Start-Sleep -Milliseconds $AlignSettleMs; $rec.stages['post-relayout-align']=Measure-State 'post-relayout-align' $app.Id $rec.gamePids $evDir
        # 分离 -> 重新嵌入 -> 再对齐
        $act=Click-OverlayAction $app.Id $evDir '脱离窗口' 'detach'; if(-not $act.clicked){ $act=Click-OverlayAction $app.Id $evDir '脱离' 'detach2' }; [void]$rec.actions.Add([ordered]@{name='detach';at=Now-Iso;result=$act}); NoteL "动作 脱离 clicked=$($act.clicked) actual='$($act.actualName)'"; Start-Sleep -Milliseconds 1700; $rec.stages['detached']=Measure-State 'detached' $app.Id $rec.gamePids $evDir
        $act=Click-OverlayAction $app.Id $evDir '重新嵌入' 'reembed'; [void]$rec.actions.Add([ordered]@{name='reembed';at=Now-Iso;result=$act}); NoteL "动作 重新嵌入 clicked=$($act.clicked) actual='$($act.actualName)'"; if(-not $act.clicked){ throw '找不到重新嵌入动作' }; Start-Sleep -Milliseconds $ReembedSettleMs; $rec.stages['reembedded']=Measure-State 'reembedded' $app.Id $rec.gamePids $evDir
        $act=Click-OverlayAction $app.Id $evDir $AlignText 'align-after-reembed' $true; [void]$rec.actions.Add([ordered]@{name='align-after-reembed';at=Now-Iso;result=$act}); NoteL "动作 align-after-reembed clicked=$($act.clicked) actual='$($act.actualName)'"; if(-not $act.clicked){ throw '重新嵌入后找不到对齐动作' }; Start-Sleep -Milliseconds $AlignSettleMs; $rec.stages['post-reembed-align']=Measure-State 'post-reembed-align' $app.Id $rec.gamePids $evDir
        # 移动宿主（Win32 SetWindowPos，模拟拖动宿主后位置改变）-> 再对齐
        $hwBefore=Get-HostWindow $app.Id; $hm=Measure-NativeWindow ([long]$hwBefore.hwndValue) 'host-before-move'; $dx=80; $dy=50; $okMove=[R41Native]::SetWindowPos([IntPtr][long]$hwBefore.hwndValue,[IntPtr]::Zero,$hm.leftPx+$dx,$hm.topPx+$dy,0,0,0x0015); $hm2=Measure-NativeWindow ([long]$hwBefore.hwndValue) 'host-after-move'; $rec.actions.Add([ordered]@{name='move-host';at=Now-Iso;result=[ordered]@{dispatched=$okMove;api='SetWindowPos NOSIZE|NOZORDER|NOACTIVATE';delta=@($dx,$dy);beforeRect=@($hm.leftPx,$hm.topPx,$hm.widthPx,$hm.heightPx);afterRect=@($hm2.leftPx,$hm2.topPx,$hm2.widthPx,$hm2.heightPx)}}); NoteL "动作 move-host dispatched=$okMove before=$($hm.leftPx),$($hm.topPx) after=$($hm2.leftPx),$($hm2.topPx)"; Start-Sleep -Milliseconds 700; $rec.stages['moved']=Measure-State 'moved' $app.Id $rec.gamePids $evDir
        $act=Click-OverlayAction $app.Id $evDir $AlignText 'align-after-move' $true; [void]$rec.actions.Add([ordered]@{name='align-after-move';at=Now-Iso;result=$act}); NoteL "动作 align-after-move clicked=$($act.clicked) actual='$($act.actualName)'"; if(-not $act.clicked){ throw '拖宿主后找不到对齐动作' }; Start-Sleep -Milliseconds $AlignSettleMs; $rec.stages['post-move-align']=Measure-State 'post-move-align' $app.Id $rec.gamePids $evDir
        # 检查对齐几何判据
        foreach($sn in @('post-align-1','post-align-2','post-relayout-align','post-reembed-align','post-move-align')){ $rec.checks[$sn]=@(Get-AlignChecks $rec.stages[$sn] $rec.nativeRef) }
        # 关闭宿主观察（真实WM_CLOSE宿主窗口，不杀进程）
        $hwClose=Get-HostWindow $app.Id; $hostHwnds=@($hwClose.hwndValue); $appAliveBefore=(-not $app.HasExited); $sent=[CompatTriage.WinProbe]::CloseWindow([IntPtr][long]$hwClose.hwndValue); $rec.close=[ordered]@{action="host-WM_CLOSE $($hwClose.hwnd) sent=$sent"; at=Now-Iso; gamePidsBefore=@($rec.gamePids); appAliveBefore=$appAliveBefore; gameGoneMs=-1; hostGoneMs=-1; mainForegroundMs=-1; returnedToMain=$false; foregroundAfterOwnPid=$false}; NoteL "关闭宿主测试：$($rec.close.action)"
        $swc=[Diagnostics.Stopwatch]::StartNew(); $hostGoneMs=-1; $gameGoneMs=-1; $fgMs=-1; $fgInfo=''
        while($swc.Elapsed.TotalSeconds -lt 15){
            $gpNow=@(Get-OurGameProcesses (Get-Process -Name $cfg.procName -ErrorAction SilentlyContinue)); $hostAlive=$false; foreach($hh in $hostHwnds){ if([R41Native]::IsWindow([IntPtr][long]$hh)){ $hostAlive=$true } }
            $fg=[R41Native]::GetForegroundWindow(); $mi=if($mw){ $null }else{ $null }; $mainAlive=@($mainW.hwndValue); $mainAliveInfo=Measure-NativeWindow ([long]$mainW.hwndValue) 'main-close-observe'; $isMainFg=($mainAliveInfo.clientWidthPx -gt 0 -and [R41Native]::IsWindow([IntPtr][long]$mainW.hwndValue) -and $fg.ToInt64() -eq [long]$mainW.hwndValue)
            if($gameGoneMs -lt 0 -and $gpNow.Count -eq 0){ $gameGoneMs=[int]$swc.ElapsedMilliseconds }
            if($hostGoneMs -lt 0 -and -not $hostAlive){ $hostGoneMs=[int]$swc.ElapsedMilliseconds }
            if($fgMs -lt 0 -and $isMainFg){ $fgMs=[int]$swc.ElapsedMilliseconds; $fgi=[CompatTriage.WinProbe]::Info([IntPtr][long]$mainW.hwndValue,$false); $fgInfo="0x$($fg.ToInt64().ToString('X')) pid=$($app.Id) title=$($fgi.title)" }
            if($gameGoneMs -ge 0 -and $hostGoneMs -ge 0 -and $fgMs -ge 0){ break }; Start-Sleep -Milliseconds 80
        }
        $app.Refresh(); $rec.after=[ordered]@{appAlive=(-not $app.HasExited); appPid=$app.Id; oldHostWindowsAlive=@($hostHwnds | Where-Object { [R41Native]::IsWindow([IntPtr][long]$_) }); mainForeground=($fgMs -ge 0); foregroundAfter=$fgInfo; residualGamePids=@(Get-OurGameProcesses (Get-Process -Name $cfg.procName -ErrorAction SilentlyContinue) | ForEach-Object {[int]$_.Id}) }
        $rec.close.gameGoneMs=$gameGoneMs; $rec.close.hostGoneMs=$hostGoneMs; $rec.close.mainForegroundMs=$fgMs; $rec.close.returnedToMain=($fgMs -ge 0); $rec.close.foregroundAfterOwnPid=($fgMs -ge 0); $rec.close.observeMs=[int]$swc.ElapsedMilliseconds; $rec.close.foregroundInfo=$fgInfo
        NoteL "关闭观察：gameGoneMs=$gameGoneMs hostGoneMs=$hostGoneMs mainForegroundMs=$fgMs appAlive=$($rec.after.appAlive) mainFg=$($rec.after.mainForeground) residualGame=[$($rec.after.residualGamePids -join ',')]"
        $ld=Join-Path $dataDir 'logs'
        Copy-HostLogs $dataDir $evDir 'final' | Out-Null
        $logKey=@(); foreach($lf in @(Get-ChildItem $ld -File -ErrorAction SilentlyContinue)){ $txt=Get-Content -LiteralPath $lf.FullName -Encoding UTF8 -ErrorAction SilentlyContinue; foreach($line in $txt){ if($line -match '对齐|分辨率|重排|重新嵌入|脱离|宿主自动关闭|嵌入宽高比|失败|错误|WARN|ERROR'){ $logKey += $line } } }; $rec.hostLogKeyLines=@($logKey | Select-Object -Unique)
        $alignLogs=@($logKey | Where-Object { $_ -match '已对齐游戏分辨率|对齐游戏分辨率|受工作区限制' } | Select-Object -Unique); $rec.alignmentLogLines=$alignLogs
        $clampFinal=Get-ClampExpected $rec.stages['post-move-align'] $rec.nativeRef; $logOK=($alignLogs.Count -ge 1) -and ((-not $clampFinal) -or (@($alignLogs | Where-Object { $_ -match '受工作区限制' }).Count -ge 1))
        $rec.checks['host-log']=@([ordered]@{id='align-log-emitted';ok=$logOK;detail=(($alignLogs -join ' || ') + "; clampFinal=$clampFinal")})
        $rec.status='completed'
    } catch { $rec.error="$($_.Exception.Message)"; $rec.status='error'; NoteL "ERROR $($rec.error)" }
    finally {
        $rec.events=@($script:curEvents); $rec.finishedAt=Now-Iso
        $sm=[ordered]@{ engine=$Eng; round=$Round; status=$rec.status; error=$rec.error; appPid=$rec.appPid; embedAtSec=$rec.embedAtSec; stages=[ordered]@{}; checks=$rec.checks; close=$rec.close; after=$rec.after }
        $sm.alignmentLogLines=@($rec.alignmentLogLines)
        if($rec.hMeta){ $sm.hFileVersion=$rec.hMeta.fileVersion; $sm.hProductVersion=$rec.hMeta.productVersion } else { $sm.hFileVersion=''; $sm.hProductVersion='' }
        if($rec.nativeRef){ $sm.nativeRef=[ordered]@{client=$rec.nativeRef.client; rect=$rec.nativeRef.rect; aspect=$rec.nativeRef.aspectClient} } else { $sm.nativeRef=$null }
        foreach($k in @('pre-align','post-align-1','post-align-2','after-force-relayout','post-relayout-align','detached','reembedded','post-reembed-align','moved','post-move-align')){
            $s=$rec.stages[$k]
            if($s){
                $ss=[ordered]@{ host=@($s.host.leftPx,$s.host.topPx,$s.host.widthPx,$s.host.heightPx); hostDip=@($s.host.widthDip,$s.host.heightDip); dpi=$s.host.dpi; error=$s.error }
                if($s.hostArea){ $ss.hostArea=@($s.hostArea.leftPx,$s.hostArea.topPx,$s.hostArea.widthPx,$s.hostArea.heightPx); $ss.hostAreaDip=@($s.hostArea.widthDip,$s.hostArea.heightDip) } else { $ss.hostArea=$null; $ss.hostAreaDip=$null }
                if($s.game){ $ss.game=[ordered]@{hwnd=$s.game.hwnd;pid=$s.game.pid;rect=@($s.game.leftPx,$s.game.topPx,$s.game.widthPx,$s.game.heightPx);client=@($s.game.clientWidthPx,$s.game.clientHeightPx);aspect=$s.game.aspectClient;dpi=$s.game.dpi;insideHostArea=$s.game.insideHostArea;centeredInHostArea=$s.game.centeredInHostArea;samePixelsAsHostArea=$s.game.samePixelsAsHostArea;rel=@($s.game.relLeft,$s.game.relTop,$s.game.relRight,$s.game.relBottom)} } else { $ss.game=$null }
                if($s.pixels){ $ss.pixels=[ordered]@{meanLuma=$s.pixels.meanLuma;stdLuma=$s.pixels.stdLuma;darkRatio=$s.pixels.darkRatio;colors=$s.pixels.distinctColors} } else { $ss.pixels=$null }
                $sm.stages[$k]=$ss
            }
        }
        # 先保存轻量summary/events（不序列化整份rec；避免重对象收尾卡住）
        Save-Json (Join-Path $evDir 'summary.json') $sm 15
        Write-Utf8 (Join-Path $evDir 'events.log') (($rec.events -join "`n") + "`n")
        $rec.summary=$sm
        # 再只清理本轮自有进程
        foreach($gpid in @($rec.gamePids)){ if($gpid -and $gpid -ne $rec.appPid){ $p=Get-Process -Id $gpid -ErrorAction SilentlyContinue; if($p){ try { Stop-Process -Id $gpid -Force -ErrorAction SilentlyContinue; NoteL "finally cleanup own game PID=$gpid" } catch {} } } }
        if($app -and -not $app.HasExited){ try { Stop-Process -Id $app.Id -Force -ErrorAction SilentlyContinue; try { [void]$app.WaitForExit(2500) } catch {}; NoteL "finally cleanup own H PID=$($app.Id)" } catch {} }
        Start-Sleep -Milliseconds 600
        try { Copy-HostLogs $dataDir $evDir 'postcleanup' | Out-Null } catch {}
        Write-Utf8 (Join-Path $evDir 'events.log') (($script:curEvents -join "`n") + "`n")
        if(-not $KeepWork){ try { if(Test-Path $roundRoot){ Remove-Item -LiteralPath ([IO.Path]::GetFullPath($roundRoot)) -Recurse -Force -ErrorAction SilentlyContinue } } catch {} }
    }
    return $sm
}
# ------------------------------ main ------------------------------
if(-not(Test-Path -LiteralPath $OutRoot)){ [void](New-Item -ItemType Directory -Path $OutRoot -Force) }
$script:engineCfg=@{
 WOLF=@{ procName='Game'; exe='E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe'; gameRoot='E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12'; title='変態兎頭巾'; embedTimeoutSec=45 }
 UTW=@{ procName='UTW_Gothic-Win64-Shipping'; exe='E:\Other\Game\魔女的侵袭\库洛的房间\PC\UTW_Gothic_KurosRoom_Ver_0_5_2\UTW_Gothic\Binaries\Win64\UTW_Gothic-Win64-Shipping.exe'; gameRoot='E:\Other\Game\魔女的侵袭\库洛的房间\PC\UTW_Gothic_KurosRoom_Ver_0_5_2\UTW_Gothic\Binaries\Win64'; title='UTW Kuros Room 0.5.2 (Unreal Shipping)'; embedTimeoutSec=60 }
}
$rootRec=[ordered]@{ verifier='r41-resolution-align'; startedAt=(Now-Iso); hostExe=$HostExe; engines=@($Engines); repeats=$Repeats; parameters=[ordered]@{AlignText=$AlignText;EmbedSettleMs=$EmbedSettleMs;AlignSettleMs=$AlignSettleMs;ActionSettleMs=$ActionSettleMs;ReembedSettleMs=$ReembedSettleMs;NoPixels=[bool]$NoPixels}; rounds=@(); finishedAt='' }
foreach($eng in $Engines){
    if(-not $script:engineCfg.ContainsKey($eng)){ throw "未知引擎 $eng" }
    foreach($r in ($StartRound..($StartRound+$Repeats-1))){ $sm=Invoke-R41Round $eng $r $OutRoot; $rootRec.rounds += $sm; Write-Host ("ROUND {0}-r{1}: status={2} error={3} checks={4}" -f $eng,$r,$sm.status,$sm.error,(($sm.checks.Keys | ForEach-Object { $_ + '=' + (@($sm.checks[$_]) | Where-Object { -not $_.ok }).Count.ToString() + 'fail' }) -join ';')); if($sm.status -ne 'completed' -and $StopOnFail){ break } }
}
$rootRec.finishedAt=Now-Iso; Save-Json (Join-Path $OutRoot 'matrix-summary.json') $rootRec 22
$lines=@(); foreach($sm in $rootRec.rounds){ $lines += ("{0}-r{1}: {2} {3} embed={4}s" -f $sm.engine,$sm.round,$sm.status,$sm.error,$sm.embedAtSec); foreach($k in $sm.stages.Keys){ $s=$sm.stages[$k]; $lines += ("  {0}: host={1} dip={2} area={3} gameClient={4} inside={5} centered={6} samePx={7}" -f $k,($s.host -join ','),($s.hostDip -join 'x'),($s.hostArea -join ','),($s.game.client -join 'x'),$s.game.insideHostArea,$s.game.centeredInHostArea,$s.game.samePixelsAsHostArea) }; foreach($k in $sm.checks.Keys){ $bad=@($sm.checks[$k] | Where-Object { -not $_.ok }); if($bad.Count -gt 0){ $lines += ("  CHECK_FAIL {0}: {1}" -f $k,(($bad | ForEach-Object { $_.id + '(' + $_.detail + ')' }) -join '; ')) } }; if($sm.close.action){ $lines += ("  close: {0} gameGoneMs={1} hostGoneMs={2} mainForegroundMs={3} returned={4} appAlive={5} residual={6}" -f $sm.close.action,$sm.close.gameGoneMs,$sm.close.hostGoneMs,$sm.close.mainForegroundMs,$sm.close.returnedToMain,$sm.after.appAlive,($sm.after.residualGamePids -join ',')) } }
$txt=($lines -join "`r`n")+"`r`n"; Write-Utf8 (Join-Path $OutRoot 'matrix-summary.txt') $txt; Write-Host $txt
$errors=@($rootRec.rounds | Where-Object { $_.status -ne 'completed' }); $checkFails=@(); foreach($sm in $rootRec.rounds){ foreach($k in $sm.checks.Keys){ if(@($sm.checks[$k] | Where-Object { -not $_.ok }).Count -gt 0){ $checkFails += "$($sm.engine)-r$($sm.round)/$k" } } }; Write-Host ("SUMMARY rounds={0} errors={1} checkFailStages={2}" -f $rootRec.rounds.Count,$errors.Count,$checkFails.Count)
if($errors.Count -gt 0 -or $checkFails.Count -gt 0){ exit 1 } else { exit 0 }
