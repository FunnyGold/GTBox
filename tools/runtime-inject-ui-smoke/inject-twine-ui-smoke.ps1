param([string]$AuditDir = 'H:\File\DeepSeek\gtbox-audit-20261224\r221-dom-canvas-font-fallback')
$ErrorActionPreference = 'Stop'
. 'H:\File\DeepSeek\GTBox\tools\compat-embed\common.ps1'
$root = 'H:\File\DeepSeek\gtbox-compat-20261221\embed'
$tag = 'twine-inject-metrics'
$envRoot = Join-Path $root $tag
$dataDir = Join-Path $envRoot 'data'
$appData = Join-Path $envRoot 'appdata'
$localAppData = Join-Path $envRoot 'localappdata'
$resultPath = Join-Path $AuditDir 'twine-inject.result.json'
$timeline = New-Object System.Collections.ArrayList
function Note([string]$m) { [void]$timeline.Add("$(Now-Str) $m"); Log $m }
$fixture = 'H:\File\DeepSeek\gtbox-audit-20261224\r221-dom-canvas-font-fallback\twine-fixture'
$html = Join-Path $fixture 'story.html'
New-Item -ItemType Directory -Force -Path $AuditDir, $appData, $localAppData | Out-Null
function ListGameFiles { return @(Get-ChildItem -LiteralPath $fixture -Recurse -File -Force -ErrorAction SilentlyContinue | Sort-Object FullName | ForEach-Object { "$($_.FullName.Substring($fixture.Length))|$($_.Length)|$($_.LastWriteTimeUtc.Ticks)" }) }
Initialize-IsolatedData -dataDir $dataDir -gameId 'twine-fallback-fixture' -title 'twine-fixture' -engineId 'twine' -engineName 'Twine / SugarCube' -exePath $html -rootDir $fixture
$beforeFiles = ListGameFiles
$p = $null
$final = [ordered]@{ tag = $tag; startedAt = (Get-Date).ToString('o'); ok = $false; appPid = 0; hostFound = $false; injectMetric = $null; hostGone = $false; gameDirUnchanged = $false; error = '' }
try {
    $p = Start-GtBox -exePath $script:HExe -dataDir $dataDir -envExtra @{ GTBOX_NEW_OVERLAY_OPEN = '1'; APPDATA = $appData; LOCALAPPDATA = $localAppData }
    $final.appPid = $p.Id
    $main = Get-MainWindow -appPid $p.Id -timeoutSec 30
    if (-not $main) { throw '未等到 GTBox 主窗口' }
    Note "主窗 hwnd=$($main.hwndValue) title=$($main.title)"
    Start-Sleep -Milliseconds 2200
    $run = Get-UiaElements -hwndValue $main.hwndValue -controlType 'Button' | Where-Object { $_.aid -eq 'RunModeButton' } | Select-Object -First 1
    if (-not $run) { throw '未找到 RunModeButton' }
    [void](Invoke-UiaButton -hwndValue $main.hwndValue -name $run.name -timeoutSec 5)
    $dlg = Wait-Until -timeoutSec 12 -cond { $w = [EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.visible -and $_.isTopLevel -and $_.title -like '运行 · *' } | Select-Object -First 1; if ($w) { $w } }
    if (-not $dlg) { throw '未出现运行方式弹窗' }
    Note "运行弹窗='$($dlg.title)'"
    $confirm = Invoke-UiaButton -hwndValue $dlg.hwndValue -name '以所选方式运行' -timeoutSec 5
    if (-not $confirm) { throw '未找到“以所选方式运行”' }
    $hostWin = Wait-Until -timeoutSec 60 -cond { $w = [EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.visible -and $_.isTopLevel -and $_.title -eq 'GTBox · twine-fixture' } | Select-Object -First 1; if ($w) { $w } }
    if (-not $hostWin) { throw '未等到运行时宿主窗口 GTBox · twine-fixture' }
    $final.hostFound = $true
    Note "运行时宿主可见 hwnd=$($hostWin.hwndValue) rect=$($hostWin.rect -join ',')"
    $metricsPath = Join-Path $dataDir 'logs\embed-metrics.jsonl'
    $injectMetric = $null
    $deadline = (Get-Date).AddSeconds(40)
    while ((Get-Date) -lt $deadline) {
        if (Test-Path -LiteralPath $metricsPath) {
            $rows = @(Get-Content -LiteralPath $metricsPath -Encoding UTF8 | ForEach-Object { try { $_ | ConvertFrom-Json } catch { $null } } | Where-Object { $_ -and $_.kind -eq 'inject' })
            if ($rows.Count -gt 0) { $injectMetric = $rows[-1]; break }
        }
        Start-Sleep -Milliseconds 400
    }
    $final.injectMetric = $injectMetric
    Start-Sleep -Milliseconds 1200
    $shot = Join-Path $AuditDir 'twine-host.png'
    try {
        [void][EmbedProbe.NativeProbe]::SetForegroundWindow([IntPtr]$hostWin.hwndValue)
        Start-Sleep -Milliseconds 500
        $r0 = $hostWin.rect
        $bmp = New-Object System.Drawing.Bitmap([int]$r0[2], [int]$r0[3])
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen([int]$r0[0], [int]$r0[1], 0, 0, $bmp.Size)
        $bmp.Save($shot, [System.Drawing.Imaging.ImageFormat]::Png)
        $g.Dispose(); $bmp.Dispose()
        Note "screenshot=$shot"
    } catch { Note ("screenshot failed: " + $_.Exception.Message) }
    Note ("inject metric=" + ($injectMetric | ConvertTo-Json -Compress))
    $closing = Invoke-UiaButton -hwndValue $hostWin.hwndValue -name '关闭' -timeoutSec 4
    if (-not $closing) { [void][EmbedProbe.NativeProbe]::PostMessage([IntPtr]$hostWin.hwndValue, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) }
    $hostGone = Wait-Until -timeoutSec 15 -cond { -not ([EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.hwndValue -eq $hostWin.hwndValue -and $_.visible }) }
    $afterFiles = ListGameFiles
    $final.gameDirUnchanged = ([string]::Join("`n", $beforeFiles) -eq [string]::Join("`n", $afterFiles))
    $final.hostGone = [bool]$hostGone
    $final.ok = [bool]($hostWin -and $hostGone -and $injectMetric -and ($injectMetric.kind -eq 'inject') -and $injectMetric.ok -and ($injectMetric.note -like '*fontFallback=on*') -and $final.gameDirUnchanged)
    Note "hostGone=$hostGone gameDirUnchanged=$($final.gameDirUnchanged)"
} catch { $final.error = $_.Exception.Message; Note ("异常：" + $_.Exception.Message) }
finally {
    try { if ($p) { Stop-ProcessTree $p.Id } } catch { }
    $final.finishedAt = (Get-Date).ToString('o')
    $final.timeline = @($timeline)
    Save-Json $resultPath $final
    Log ("RESULT ok=$($final.ok) error='$($final.error)' -> $resultPath")
}
if (-not $final.ok) { exit 1 }