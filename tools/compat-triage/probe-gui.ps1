#requires -Version 5.1
# 隔离 GTBox 主窗探测：启动 --new-frontend，dump UIA 按钮/文本与主窗截图。
param([string]$Key = 'vxace-sayoko', [string]$Tag = 'gui')
. (Join-Path $PSScriptRoot 'common.ps1')
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
function Get-UiaAll([long]$Hwnd) {
    $els = @()
    try {
        $root = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Hwnd)
        $all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
        foreach ($e in $all) {
            try {
                $ct = $e.Current.ControlType.ProgrammaticName -replace '^ControlType\.', ''
                $rect = $e.Current.BoundingRectangle
                $els += [ordered]@{ type = $ct; name = [string]$e.Current.Name; aid = [string]$e.Current.AutomationId; offscreen = [bool]$e.Current.IsOffscreen; enabled = [bool]$e.Current.IsEnabled; left = [int]$rect.Left; top = [int]$rect.Top; width = [int]$rect.Width; height = [int]$rect.Height }
            } catch { }
        }
    } catch { }
    return @($els)
}
$s = Get-Sample $Key
$ev = Assert-UnderTriage (Join-Path $script:TriageRoot "evidence\$($s.key)\gui-probe")
New-Item -ItemType Directory -Force -Path $ev | Out-Null
$data = Initialize-TriageData $s "$Tag"
$envMap = New-TriageEnv "$($s.key)-$Tag"
$p = $null
try {
    $p = Start-IsolatedProcess $script:AppExe (Split-Path -Parent $script:AppExe) $envMap $data
    Write-Output "GTBox PID=$($p.Id) data=$data"
    $sw = [Diagnostics.Stopwatch]::StartNew(); $main = $null
    while ($sw.Elapsed.TotalSeconds -lt 35) {
        if ($p.HasExited) { Write-Output "GTBox exited early code=$($p.ExitCode)"; break }
        $wins = @([CompatTriage.WinProbe]::WindowsOf($p.Id) | Where-Object { $_.visible -and $_.rect[2] -gt 300 -and $_.rect[3] -gt 200 })
        $m = $wins | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1
        if ($m) { $main = $m; break }
        Start-Sleep -Milliseconds 300
    }
    if (-not $main) { throw '未等到 GTBox 主窗口' }
    Write-Output ("主窗: " + (Get-WinText $main))
    Start-Sleep -Milliseconds 2200
    $els = @(Get-UiaAll $main.hwndValue)
    Save-Json (Join-Path $ev 'main.uia.json') $els
    $btns = @($els | Where-Object { $_.type -eq 'Button' -and $_.name } | ForEach-Object { "$($_.name) [off=$($_.offscreen) en=$($_.enabled) $($_.left),$($_.top),$($_.width),$($_.height)]" })
    Write-Output ("按钮(" + $btns.Count + "): " + ($btns -join ' | '))
    $texts = @($els | Where-Object { $_.type -eq 'Text' -and $_.name } | ForEach-Object { $_.name } | Select-Object -Unique -First 40)
    Write-Output ("文本前40: " + ($texts -join ' | '))
    $png = Join-Path $ev 'main.png'
    [void][CompatTriage.WinProbe]::Capture([IntPtr]$main.hwndValue, $png, $true)
    $ocr = Invoke-Ocr $png 'zh-Hans-CN'
    Write-Utf8 (Join-Path $ev 'main.ocr.txt') $ocr.raw
    Write-Output ("OCR: " + $ocr.text)
    Save-Json (Join-Path $ev 'main.window.json') $main
}
finally {
    if ($p -and -not $p.HasExited) {
        [void][CompatTriage.WinProbe]::PostMessage([IntPtr]$main.hwndValue, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
        if (-not $p.WaitForExit(3000)) { try { Stop-Process -Id $p.Id -Force } catch { } }
    }
    Get-ChildItem -LiteralPath (Join-Path $data 'logs') -Filter *.log -ErrorAction SilentlyContinue | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $ev ("data-" + $_.Name)) -Force }
}
