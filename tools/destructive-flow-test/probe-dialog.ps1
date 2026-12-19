Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
$exe = 'E:\Downloads\DeepSeek\GTBox\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe'
$data = 'E:\Downloads\DeepSeek\gtbox-audit-20261218\destructive-flow\data'
$game = 'E:\Downloads\DeepSeek\gtbox-audit-20261218\destructive-flow\games\DemoMv-DF'
$utf8 = New-Object System.Text.UTF8Encoding($false)
# 把样本 Map001 的台词也改成全角空格，与 Map002 的半角空格变体构成重复原文；同时更新项目 df-1 原文
$m1p = Join-Path $game 'www\data\Map001.json'
$m1 = [IO.File]::ReadAllText($m1p, [Text.Encoding]::UTF8)
$fw = [string][char]0x3000
$m1 = $m1.Replace('旅の人、ようこそ。', ('旅の人、' + $fw + 'ようこそ。'))
[IO.File]::WriteAllText($m1p, $m1, $utf8)
$pp = Join-Path $data 'projects\df-demo-mv.project.json'
$p = [IO.File]::ReadAllText($pp, [Text.Encoding]::UTF8) | ConvertFrom-Json
($p.Segments | Where-Object { $_.Id -eq 'df-1' }).Original = ('旅の人、' + $fw + 'ようこそ。')
($p.Segments | Where-Object { $_.Id -eq 'df-2' }).Original = ('旅の人、' + $fw + 'ようこそ。')
# df-2 原文仍是全角；稍后通过 UI 验证
[IO.File]::WriteAllText($pp, ($p | ConvertTo-Json -Depth 12), $utf8)
# 注意：复制后 df-2 与 df-1 相同，Normalize 当然相同；ExpandByText 键也一样——这没问题
$env:GTBOX_DATA_DIR = $data; $env:GTBOX_NEWFRONT_PAGE = '1'
$proc = Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe) -PassThru
Remove-Item Env:\GTBOX_DATA_DIR; Remove-Item Env:\GTBOX_NEWFRONT_PAGE
$appPid = [int]$proc.Id
Start-Sleep -Seconds 4
function GetTops { $c = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $appPid); return @([System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children, $c)) }
function FindBtn($w, $n) { $c = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button); foreach ($e in @($w.FindAll([System.Windows.Automation.TreeScope]::Descendants, $c))) { try { if ([string]$e.Current.Name -eq $n) { return $e } } catch {} }; return $null }
$main = $null
foreach ($w in @(GetTops)) { if (FindBtn $w '写回游戏文件') { $main = $w } }
"main=" + ($null -ne $main) + " tops=" + (@(GetTops).Count)
foreach ($w in @(GetTops)) { "TOP [" + $w.Current.Name + "] class=" + $w.Current.ClassName }
$btn = FindBtn $main '写回游戏文件'
$btn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
"invoked at " + (Get-Date).ToString('HH:mm:ss.fff')
for ($i = 0; $i -lt 24; $i++) {
    Start-Sleep -Milliseconds 500
    $tops = @(GetTops)
    $desc = ""
    foreach ($w in $tops) {
        $els = @($w.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition))
        $b = @(); foreach ($e in $els) { try { $ct = $e.Current.ControlType.ProgrammaticName -replace '^ControlType\.', ''; if ($ct -eq 'Button') { $b += ([string]$e.Current.Name + '/' + [bool]$e.Current.IsEnabled) } } catch {} }
        $desc += (" [win=" + $w.Current.Name + " els=" + $els.Count + " buttons=" + ($b -join ',') + "]")
    }
    Write-Output ((Get-Date).ToString('HH:mm:ss.fff') + " tops=" + $tops.Count + $desc)
    if ($i -eq 8) { try { Add-Type -AssemblyName System.Windows.Forms; Add-Type -AssemblyName System.Drawing; $bmp = New-Object System.Drawing.Bitmap(1600, 1000); $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen(0, 0, 0, 0, $bmp.Size); $bmp.Save('E:\Downloads\DeepSeek\GTBox\tools\destructive-flow-test\probe-screen.png'); $g.Dispose(); $bmp.Dispose() } catch {} }
}
if (-not $proc.HasExited) { Stop-Process -Id $appPid -Force -ErrorAction SilentlyContinue }
