#requires -Version 5.1
# 补取宿主「日志」原文：启动 Debug GTBox（GTBOX_NEW_OVERLAY_TAB=log），真实 UIA 点「注入运行」；
# 先试 RawView 读折叠 LogText，读不到则真实鼠标点开覆盖层 GT 按钮（日志页）后读覆盖层文本。
param(
    [string]$ExePath = 'E:\Downloads\DeepSeek\GTBox\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe',
    [string]$Base = 'E:\Downloads\DeepSeek\gtbox-compat-20261221',
    [string]$Tag = 'host-log'
)
. 'E:\Downloads\DeepSeek\GTBox\tools\compat-embed\common.ps1'
$mg = Join-Path $Base 'main-gui-godot'; $data = Join-Path $mg 'data'; $ev = Join-Path $mg "evidence\$Tag"
if (Test-Path -LiteralPath $ev) { Remove-Item -LiteralPath $ev -Recurse -Force }
[void](New-Item -ItemType Directory -Force -Path $ev)
$timeline = New-Object System.Collections.ArrayList
function Note([string]$m) { [void]$timeline.Add("$(Now-Str) $m"); Log $m }
function Get-RawUia([long]$hwndValue) {
    $rows = New-Object System.Collections.ArrayList
    try {
        $el = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$hwndValue)
        $all = $el.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.AutomationElement]::RawViewCondition)
        foreach ($e in $all) {
            try {
                $n = [string]$e.Current.Name
                $ct = $e.Current.ControlType.ProgrammaticName -replace '^ControlType\.', ''
                if ($n -or $ct -in @('Edit', 'Document')) { [void]$rows.Add([ordered]@{ type = $ct; name = $n; aid = [string]$e.Current.AutomationId; offscreen = [bool]$e.Current.IsOffscreen }) }
            } catch { }
        }
    } catch { }
    return @($rows)
}
$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $ExePath; $psi.WorkingDirectory = Split-Path -Parent $ExePath; $psi.UseShellExecute = $false
$psi.EnvironmentVariables['GTBOX_DATA_DIR'] = $data
$psi.EnvironmentVariables['GTBOX_NEWFRONT_PAGE'] = '0'
$psi.EnvironmentVariables['GTBOX_NEW_OVERLAY_TAB'] = 'log'
$psi.EnvironmentVariables['APPDATA'] = (Join-Path $mg 'runtime\appdata')
$psi.EnvironmentVariables['LOCALAPPDATA'] = (Join-Path $mg 'runtime\localappdata')
$baselinePone = @(Get-Process -Name 'pone' -ErrorAction SilentlyContinue | ForEach-Object { $_.Id })
$p = $null
try {
    $p = [System.Diagnostics.Process]::Start($psi)
    Note "启动 Debug GTBox PID=$($p.Id)（GTBOX_NEW_OVERLAY_TAB=log）"
    $main = Get-MainWindow -appPid $p.Id -timeoutSec 40
    if (-not $main) { throw '未等到主窗口' }
    Start-Sleep -Milliseconds 1600
    $ok = Invoke-UiaButton -hwndValue $main.hwndValue -name '注入运行' -timeoutSec 20
    if (-not $ok) { throw '未点中注入运行' }
    $hostWin = $null; $embedded = $null; $pone = $null; $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt 45) {
        $vis = @([EmbedProbe.NativeProbe]::WindowsOf($p.Id) | Where-Object { $_.visible })
        if (-not $hostWin) { $hostWin = $vis | Where-Object { $_.title -like 'GTBox · *' } | Select-Object -First 1 }
        if (-not $pone) { $pone = Get-Process -Name 'pone' -ErrorAction SilentlyContinue | Where-Object { $baselinePone -notcontains $_.Id } | Select-Object -First 1 }
        if ($hostWin -and -not $embedded) { $embedded = @([EmbedProbe.NativeProbe]::ChildrenOf($hostWin.hwndValue) | Where-Object { $_.visible -and $_.cls -eq 'Engine' -and $_.rect[2] -gt 200 }) | Select-Object -First 1 }
        if ($hostWin -and $pone -and $embedded) { break }
        Start-Sleep -Milliseconds 300
    }
    if (-not ($hostWin -and $pone -and $embedded)) { throw "未就绪 host=$([bool]$hostWin) pone=$([bool]$pone) embedded=$([bool]$embedded)" }
    Note "运行中：宿主=$($hostWin.hwnd) pone=$($pone.Id) path=$($pone.Path) 嵌入=$($embedded.hwnd) ($($embedded.rect -join ','))"
    Start-Sleep -Milliseconds 1200
    # 1) RawView 直接读宿主窗口（LogText 在折叠 LeftPanel 内）
    $rawHost = @(Get-RawUia $hostWin.hwndValue)
    Save-Json "$ev\01-raw-host.json" @($rawHost)
    $kw = @('翻译准备', '安全运行副本', 'Godot', '.gdc', '边界', '嵌入宽高比', '游戏主窗口')
    $sel = @(); foreach ($r in $rawHost) { foreach ($k in $kw) { if ($r.name -and $r.name.Contains($k)) { $sel += "[$($r.type)|off=$($r.offscreen)] $($r.name)"; break } } }
    Save-Json "$ev\01-raw-host-keylines.json" @($sel)
    Note ("RawView(折叠) 宿主元素数=$($rawHost.Count)；关键词命中=$($sel.Count)")
    foreach ($l in ($sel | Select-Object -First 20)) { Note ("  RAW: " + $l.Substring(0, [Math]::Min(500, $l.Length))) }
    if ($sel.Count -eq 0) {
        # 2) 真实点击覆盖层 GT 按钮展开面板（初始 tab=log）
        $ov = @([EmbedProbe.NativeProbe]::WindowsOf($p.Id) | Where-Object { $_.title -eq 'GTBox 覆盖层' }) | Select-Object -First 1
        if ($ov) {
            $cx = $ov.rect[0] + [int]($ov.rect[2] / 2); $cy = $ov.rect[1] + [int]($ov.rect[3] / 2)
            Note "真实点击覆盖层 GT 按钮 ($cx,$cy)，原 rect=$($ov.rect -join ',')"
            Invoke-RealClick -x $cx -y $cy
            Start-Sleep -Milliseconds 1500
            $ov2 = @([EmbedProbe.NativeProbe]::WindowsOf($p.Id) | Where-Object { $_.title -eq 'GTBox 覆盖层' }) | Select-Object -First 1
            if ($ov2) {
                Note "覆盖层展开后 rect=$($ov2.rect -join ',') visible=$($ov2.visible)"
                $ovEls = @(Get-UiaElements -hwndValue $ov2.hwndValue)
                Save-Json "$ev\02-overlay-control-uia.json" @($ovEls)
                $ovRaw = @(Get-RawUia $ov2.hwndValue)
                Save-Json "$ev\02-overlay-raw-uia.json" @($ovRaw)
                $ovTexts = @($ovRaw | Where-Object { $_.name -and $_.name.Length -gt 1 } | ForEach-Object { "[$($_.type)|off=$($_.offscreen)] $($_.name)" } | Select-Object -Unique)
                Save-Json "$ev\02-overlay-texts.json" @($ovTexts)
                Note ("覆盖层 RawView 文本行数=$($ovTexts.Count)；ControlView 按钮数=$(@($ovEls | Where-Object { $_.type -eq 'Button' }).Count)")
                foreach ($l in ($ovTexts | Select-Object -First 80)) { Note ("  OVERLAY: " + $l.Substring(0, [Math]::Min(600, $l.Length))) }
                $ovHits = @($ovTexts | Where-Object { $_ -match '翻译准备|安全运行副本|\.gdc|边界|嵌入宽高比|Godot' })
                Save-Json "$ev\02-overlay-keylines.json" @($ovHits)
                Note ("覆盖层关键词命中=$($ovHits.Count)")
            } else { Note '未找到展开后的覆盖层窗口' }
        } else { Note '未找到覆盖层窗口' }
    }
    # 截图记录（可选，只用于留档）：不再做，纯文本模型不目视
    $snap = Get-WinSnapshot -focusPids @([int]$p.Id) -IncludeChildren
    Save-Json "$ev\03-running.windows.json" $snap
    Write-Utf8 "$ev\03-running.windows.txt" ((Format-WinTable $snap) -join "`n")
}
catch { Note ("探针异常：" + $_.Exception.Message + " @ " + $_.InvocationInfo.PositionMessage) }
finally {
    try { Write-Utf8 "$ev\timeline.txt" (($timeline -join "`n") + "`n") } catch { }
    if ($p -and -not $p.HasExited) {
        # 先尝试正常关闭宿主（WM_CLOSE）以便进程收尾
        try { $h = @([EmbedProbe.NativeProbe]::WindowsOf($p.Id) | Where-Object { $_.visible -and $_.title -like 'GTBox · *' }) | Select-Object -First 1; if ($h) { [void][EmbedProbe.NativeProbe]::PostMessage([IntPtr]$h.hwndValue, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero); Start-Sleep -Milliseconds 1500 } } catch { }
        try { if (-not $p.HasExited) { Stop-ProcessTree $p.Id } } catch { }
        Log "清理：结束本次 GTBox 进程树 PID=$($p.Id)"
    }
    foreach ($np in @(Get-Process -Name 'pone' -ErrorAction SilentlyContinue | Where-Object { $baselinePone -notcontains $_.Id })) { Stop-Process -Id $np.Id -Force -ErrorAction SilentlyContinue }
}
