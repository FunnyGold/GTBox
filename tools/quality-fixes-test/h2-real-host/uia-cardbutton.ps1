param([int]$TargetPid,[string]$CardTitle,[string]$ButtonName="注入运行",[switch]$SelectOnly)
Add-Type -AssemblyName UIAutomationClient; Add-Type -AssemblyName UIAutomationTypes
$root=[System.Windows.Automation.AutomationElement]::RootElement
$pidc=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$TargetPid)
$wins=$root.FindAll([System.Windows.Automation.TreeScope]::Children,$pidc)
foreach($w in $wins){
  $items=$w.FindAll([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem)))
  foreach($it in $items){
    if($it.Current.Name -notmatch 'LibraryCard'){ continue }
    $txts=$it.FindAll([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text)))
    $names=@($txts | ForEach-Object { $_.Current.Name })
    if($names -notcontains $CardTitle){ continue }
    "card found: $CardTitle rect=$($it.Current.BoundingRectangle)"
    if($SelectOnly){ try { $sp=$it.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern); $sp.Select(); "selected card"; "rect=$($it.Current.BoundingRectangle)" } catch { "select failed: $($_.Exception.Message)" }; return }
    $btns=$it.FindAll([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Button)))
    foreach($b in $btns){ if($b.Current.Name -eq $ButtonName){ "button found: $ButtonName enabled=$($b.Current.IsEnabled) rect=$($b.Current.BoundingRectangle)"; try { $ip=$b.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern); $ip.Invoke(); "invoked via pattern" } catch { "invoke failed: $($_.Exception.Message)"; exit 4 }; return } }
    "button not found under card: $ButtonName"; exit 5
  }
}
"card NOT FOUND: $CardTitle"; exit 3
