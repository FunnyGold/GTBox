param([int]$TargetPid,[string]$Action="click",[string]$Match,[int]$TimeoutSec=15)
Add-Type -AssemblyName UIAutomationClient; Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class M { [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y); [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,uint d,UIntPtr e); [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); }
"@
$root=[System.Windows.Automation.AutomationElement]::RootElement
$pidc=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$TargetPid)
$sw=[Diagnostics.Stopwatch]::StartNew()
function ClickRect($e){ $r=$e.Current.BoundingRectangle; if($r.Width -le 0){ throw "zero rect" }; $x=[int]($r.X+$r.Width/2); $y=[int]($r.Y+$r.Height/2); [M]::SetCursorPos($x,$y)|Out-Null; Start-Sleep -Milliseconds 120; [M]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 60; [M]::mouse_event(4,0,0,0,[UIntPtr]::Zero); return "$x,$y" }
while($sw.Elapsed.TotalSeconds -lt $TimeoutSec){
  $wins=$root.FindAll([System.Windows.Automation.TreeScope]::Children,$pidc)
  foreach($w in $wins){
    $els=$w.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition)
    if($Action -eq "nav"){
      foreach($e in $els){ if($e.Current.ControlType -eq [System.Windows.Automation.ControlType]::ListItem){
        $txts=$e.FindAll([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text)))
        $names=@($txts | ForEach-Object { $_.Current.Name })
        if($names -contains $Match){ "nav found: "+($names -join ' / '); try { $sp=$e.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern); $sp.Select(); "selected via pattern" } catch { "pattern failed: $($_.Exception.Message)"; $p=ClickRect $e; "clicked at $p" }; return }
      } }
    } elseif($Action -eq "button"){
      foreach($e in $els){ if($e.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button -and $e.Current.Name -eq $Match){ "button found: $($e.Current.Name) enabled=$($e.Current.IsEnabled)"; try { $ip=$e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern); $ip.Invoke(); "invoked via pattern" } catch { "invoke failed: $($_.Exception.Message)"; $p=ClickRect $e; "clicked at $p" }; return } }
    } elseif($Action -eq "click"){
      foreach($e in $els){ if($e.Current.Name -eq $Match){ "element found: $($e.Current.ControlType.ProgrammaticName) enabled=$($e.Current.IsEnabled) rect=$($e.Current.BoundingRectangle)"; $p=ClickRect $e; "clicked at $p"; return } }
    } elseif($Action -eq "toggle"){
      foreach($e in $els){ if($e.Current.Name -eq $Match -or ($e.Current.ControlType -eq [System.Windows.Automation.ControlType]::CheckBox -and $Match -eq "*")){ "checkbox found: $($e.Current.Name) state=$($e.GetCurrentPropertyValue([System.Windows.Automation.TogglePattern]::ToggleStateProperty))"; try { $tp=$e.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern); $tp.Toggle(); "toggled" } catch { "toggle failed: $($_.Exception.Message)"; $p=ClickRect $e; "clicked at $p" }; return } }
    }
  }
  Start-Sleep -Milliseconds 300
}
"NOT FOUND: $Action $Match"; exit 3
