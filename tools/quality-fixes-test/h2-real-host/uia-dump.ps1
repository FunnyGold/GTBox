param([int]$TargetPid,[string]$Out,[string]$Mode="list")
Add-Type -AssemblyName UIAutomationClient; Add-Type -AssemblyName UIAutomationTypes
$root=[System.Windows.Automation.AutomationElement]::RootElement
$cond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$TargetPid)
$wins=$root.FindAll([System.Windows.Automation.TreeScope]::Children,$cond)
"windows="+$wins.Count
foreach($w in $wins){ "WIN: [$($w.Current.Name)] class=$($w.Current.ClassName) hwnd=$($w.Current.NativeWindowHandle)" }
if($Out){ $all=$wins; $lines=New-Object System.Collections.Generic.List[string]; foreach($w in $wins){ $els=$w.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition); foreach($e in $els){ $n=$e.Current.Name; $ct=$e.Current.ControlType.ProgrammaticName; $aid=$e.Current.AutomationId; if($n -or $ct -match 'Button|CheckBox|Edit|Tab|ListItem'){ $lines.Add("$ct|$aid|$($e.Current.IsEnabled)|$($e.Current.IsOffscreen)|$n") } } }; [IO.File]::WriteAllLines($Out,$lines,[Text.UTF8Encoding]::new($false)); "dumped="+$lines.Count }
