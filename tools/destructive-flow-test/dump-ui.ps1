Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
$p = @(Get-Process GTBox -ErrorAction SilentlyContinue)
Write-Output ("procs=" + (($p | ForEach-Object { $_.Id.ToString() + ':' + $_.MainWindowTitle }) -join ','))
if ($p.Count -eq 0) { return }
$cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, [int]$p[0].Id)
foreach ($w in @([System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children, $cond))) {
    Write-Output ("WIN name=[" + $w.Current.Name + "] class=" + $w.Current.ClassName)
    $all = $w.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    Write-Output ("count=" + $all.Count)
    $i = 0
    foreach ($e in $all) {
        if ($i -ge 160) { break }
        $i++
        try {
            $ct = $e.Current.ControlType.ProgrammaticName -replace '^ControlType\.', ''
            $n = [string]$e.Current.Name
            if ($n.Length -gt 60) { $n = $n.Substring(0, 60) }
            if ($ct -in @('Button', 'Text', 'Window', 'Edit', 'RadioButton', 'TabItem', 'ListItem', 'ComboBox')) {
                Write-Output ($ct + " | " + $e.Current.AutomationId + " | " + $n)
            }
        } catch { }
    }
}
