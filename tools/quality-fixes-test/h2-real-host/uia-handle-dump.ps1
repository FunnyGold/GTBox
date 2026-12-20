param([long]$Hwnd,[string]$Out)
Add-Type -AssemblyName UIAutomationClient; Add-Type -AssemblyName UIAutomationTypes
$el=[System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Hwnd)
$lines=New-Object System.Collections.Generic.List[string]
$els=$el.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition)
foreach($e in $els){ $n=$e.Current.Name; $ct=$e.Current.ControlType.ProgrammaticName; if($n){ $lines.Add("$ct|$($e.Current.IsOffscreen)|$n") } }
[IO.File]::WriteAllLines($Out,$lines,[Text.UTF8Encoding]::new($false)); "A windows descendants="+$lines.Count
