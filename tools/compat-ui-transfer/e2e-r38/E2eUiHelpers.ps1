#requires -Version 5.1
# R38 E2E UIA/Win32 helpers (real H1.87.53, isolated data). No product edits.
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
if (-not ('R38E2eNative' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class R38E2eNative {
 public delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
 [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
 [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
 [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L,T,R,B; }
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
 [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h,uint msg,IntPtr w,IntPtr l);
 [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
 public static void Click(int x,int y){ SetCursorPos(x,y); mouse_event(2,0,0,0,UIntPtr.Zero); System.Threading.Thread.Sleep(60); mouse_event(4,0,0,0,UIntPtr.Zero); }
 public static IntPtr[] WindowsOf(int pid) { var list=new List<IntPtr>(); EnumWindows((h,l)=>{uint p;GetWindowThreadProcessId(h,out p);if(p==(uint)pid) list.Add(h);return true;},IntPtr.Zero); return list.ToArray(); }
 public static string TitleOf(IntPtr h){var s=new StringBuilder(512);GetWindowText(h,s,512);return s.ToString();}
 public static string ClassOf(IntPtr h){var s=new StringBuilder(256);GetClassName(h,s,256);return s.ToString();}
}
'@
}
[void][R38E2eNative]::SetProcessDPIAware()
$script:R38Utf8 = New-Object System.Text.UTF8Encoding($false)
function Write-R38Log { param([string]$Message,[string]$LogPath) $line=(Get-Date).ToString('HH:mm:ss.fff')+' '+$Message; Write-Host $line; if($LogPath){ [IO.File]::AppendAllText($LogPath,$line+"`n",$script:R38Utf8) } }
function Get-R38Windows { param([int]$ProcessId) return @([R38E2eNative]::WindowsOf($ProcessId) | Where-Object { [R38E2eNative]::IsWindowVisible($_) }) }
function Get-R38WindowInfo { param([IntPtr]$Hwnd) $r=New-Object R38E2eNative+RECT; [void][R38E2eNative]::GetWindowRect($Hwnd,[ref]$r); return [ordered]@{ hwnd=('0x'+$Hwnd.ToInt64().ToString('X')); title=[R38E2eNative]::TitleOf($Hwnd); cls=[R38E2eNative]::ClassOf($Hwnd); left=$r.L; top=$r.T; width=$r.R-$r.L; height=$r.B-$r.T } }
function Wait-R38MainWindow { param([Diagnostics.Process]$Process,[int]$TimeoutSec=40) $sw=[Diagnostics.Stopwatch]::StartNew(); while($sw.Elapsed.TotalSeconds -lt $TimeoutSec){ $Process.Refresh(); if($Process.HasExited){throw "被测进程提前退出 pid=$($Process.Id)"}; if($Process.MainWindowHandle -ne [IntPtr]::Zero){ return $Process.MainWindowHandle }; Start-Sleep -Milliseconds 250 }; throw "等待主窗口超时 pid=$($Process.Id)" }
function Set-R38WindowSize { param([IntPtr]$Hwnd,[int]$W=1280,[int]$H=860) for($i=0;$i -lt 15;$i++){ $r=New-Object R38E2eNative+RECT; [void][R38E2eNative]::SetWindowPos($Hwnd,[IntPtr]::Zero,40,40,$W,$H,0x14); Start-Sleep -Milliseconds 250; $r=New-Object R38E2eNative+RECT; [void][R38E2eNative]::GetWindowRect($Hwnd,[ref]$r); if(($r.R-$r.L)-eq $W -and ($r.B-$r.T)-eq $H){ return } }; }
function Wait-R38UiaReady { param($Window,[int]$MinWaitMs=1200,[int]$TimeoutMs=12000) Start-Sleep -Milliseconds $MinWaitMs; $sw=[Diagnostics.Stopwatch]::StartNew(); $last=-1; $stable=0; while($sw.ElapsedMilliseconds -lt $TimeoutMs){ try{ $n=$Window.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition).Count }catch{ $n=-1 }; if($n -gt 10 -and $n -eq $last){$stable++}else{$stable=0}; if($stable -ge 2){return $n}; $last=$n; Start-Sleep -Milliseconds 250 }; return $last }
function Get-R38UiaById { param($Root,[string]$Id) $all=$Root.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition); foreach($e in $all){ try{ if([string]$e.Current.AutomationId -eq $Id){ return $e } }catch{} }; return $null }
function Get-R38UiaButton { param($Root,[string]$Name,[string]$Id='') $all=$Root.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition); foreach($e in $all){ try{ $cur=$e.Current; if($cur.ControlType -ne [System.Windows.Automation.ControlType]::Button){continue}; if($Id -and [string]$cur.AutomationId -eq $Id){return $e}; if($Name -and [string]$cur.Name -eq $Name){return $e}; if($Name -and ([string]$cur.Name).StartsWith($Name)){return $e} }catch{} }; return $null }
function Invoke-R38Uia { param($Element,[string]$What='') try{ if($null -eq $Element){throw "元素不存在 $What"}; $Element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); return $true }catch{ throw "Invoke失败 ${What}: $($_.Exception.Message)" } }
function Get-R38UiaSummary { param($Root,[int]$MaxTexts=20) $btns=@(); $texts=@(); try{ $all=$Root.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition); foreach($e in $all){ try{ $cur=$e.Current; if($cur.ControlType -eq [System.Windows.Automation.ControlType]::Button){ if(-not $cur.IsOffscreen){$btns += ("{0}|{1}" -f [string]$cur.Name,[string]$cur.AutomationId) } } elseif($cur.ControlType -eq [System.Windows.Automation.ControlType]::Text){ $t=[string]$cur.Name; if($t -and -not $cur.IsOffscreen -and $texts.Count -lt $MaxTexts){$texts += $t} } }catch{} } }catch{}; return [ordered]@{ buttons=@($btns); texts=@($texts); title=[string]$Root.Current.Name } }
function Get-R38NonMainWindow { param([int]$ProcessId,[IntPtr]$MainHwnd,[string]$ClassLike='',[string]$TitleLike='') foreach($h in @(Get-R38Windows -ProcessId $ProcessId)){ if($h -eq $MainHwnd){continue}; $cls=[R38E2eNative]::ClassOf($h); $title=[R38E2eNative]::TitleOf($h); if($ClassLike -and $cls -notlike $ClassLike){continue}; if($TitleLike -and $title -notlike $TitleLike){continue}; return $h }; return [IntPtr]::Zero }
function Wait-R38Window { param([int]$ProcessId,[IntPtr]$MainHwnd,[int]$TimeoutMs=8000,[scriptblock]$Match) $sw=[Diagnostics.Stopwatch]::StartNew(); while($sw.ElapsedMilliseconds -lt $TimeoutMs){ foreach($h in @(Get-R38Windows -ProcessId $ProcessId)){ if($h -eq $MainHwnd){continue}; try{ if(& $Match $h){ return $h } }catch{} }; Start-Sleep -Milliseconds 150 }; return [IntPtr]::Zero }
function Wait-R38WindowGone { param([IntPtr]$Hwnd,[int]$TimeoutMs=8000) $sw=[Diagnostics.Stopwatch]::StartNew(); while($sw.ElapsedMilliseconds -lt $TimeoutMs){ if(-not [R38E2eNative]::IsWindowVisible($Hwnd)){ return $true }; Start-Sleep -Milliseconds 150 }; return (-not [R38E2eNative]::IsWindowVisible($Hwnd)) }
function Get-R38ButtonNames { return @('确定','取消','知道了') }
function Read-R38ThemedDialog { param([IntPtr]$Hwnd,[int]$ProcessId) $w=[System.Windows.Automation.AutomationElement]::FromHandle($Hwnd); $s=Get-R38UiaSummary -Root $w -MaxTexts 30; $el=Get-R38UiaButton -Root $w -Name '知道了' -Id 'OkButton'; if($null -eq $el){ $el=Get-R38UiaButton -Root $w -Name '确定' -Id 'OkButton' }; return [ordered]@{ hwnd=('0x'+$Hwnd.ToInt64().ToString('X')); winfo=(Get-R38WindowInfo -Hwnd $Hwnd); buttons=$s.buttons; texts=$s.texts; okFound=($null -ne $el) } }
function Invoke-R38ThemedOk { param([IntPtr]$Hwnd,[int]$ProcessId,[string]$Preferred='知道了') $w=[System.Windows.Automation.AutomationElement]::FromHandle($Hwnd); $el=Get-R38UiaButton -Root $w -Name $Preferred -Id 'OkButton'; if($null -eq $el){ $el=Get-R38UiaButton -Root $w -Name '确定' -Id 'OkButton' }; if($null -eq $el){ throw "未找到ThemedDialog确认按钮" }; Invoke-R38Uia -Element $el -What $Preferred | Out-Null; Start-Sleep -Milliseconds 350; return (Wait-R38WindowGone -Hwnd $Hwnd -TimeoutMs 5000) }
function Get-R38NativeDialog { param([int]$ProcessId,[IntPtr]$MainHwnd) return (Get-R38NonMainWindow -ProcessId $ProcessId -MainHwnd $MainHwnd -ClassLike '#32770') }
function Set-R38NativeFilePath {
 param([IntPtr]$DialogHwnd,[string]$FullPath,[int]$ProcessId)
 $w=[System.Windows.Automation.AutomationElement]::FromHandle($DialogHwnd)
 $all=$w.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition)
 $edit=$null
 # SaveFileDialog: filename edit aid=1001 class Edit. OpenFileDialog (Win10/11 common dialog): filename edit aid=1148 class Edit nested in ComboBoxEx32/ComboBox; address bar is aid=1001 ToolbarWindow32 (must NOT use).
 foreach($wantAid in @('1148','1001')){ foreach($e in $all){ try{ $cur=$e.Current; if([string]$cur.AutomationId -eq $wantAid -and [string]$cur.ClassName -eq 'Edit'){ $edit=$e; break } }catch{} }; if($null -ne $edit){ break } }
 if($null -eq $edit){ throw '未找到原生文件对话框文件名Edit(aid=1148/1001,class=Edit)' }
 $br=$edit.Current.BoundingRectangle; $cx=[int]($br.X+$br.Width/2); $cy=[int]($br.Y+$br.Height/2)
 [void][R38E2eNative]::SetForegroundWindow($DialogHwnd); Start-Sleep -Milliseconds 300; [R38E2eNative]::Click($cx,$cy); Start-Sleep -Milliseconds 250
 [System.Windows.Forms.SendKeys]::SendWait('^a'); Start-Sleep -Milliseconds 120; [System.Windows.Forms.SendKeys]::SendWait($FullPath); Start-Sleep -Milliseconds 350
 $nameNow=[string]$edit.Current.Name
 if(-not $nameNow){ $all2=$w.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition); foreach($e in $all2){try{ $cur=$e.Current; if(([string]$cur.AutomationId -eq '1148' -or [string]$cur.AutomationId -eq '1001') -and [string]$cur.ClassName -eq 'Edit'){ $n=[string]$cur.Name; if($n){$nameNow=$n} } }catch{} } }
 return ("editAid=" + [string]$edit.Current.AutomationId + " editClass=" + [string]$edit.Current.ClassName + " name=" + $nameNow)
}
function Send-R38Enter { [System.Windows.Forms.SendKeys]::SendWait('{ENTER}') }
