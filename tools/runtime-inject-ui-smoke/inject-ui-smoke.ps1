param(
    [string]$AuditDir = 'H:\File\DeepSeek\gtbox-audit-20261224\r216-inject-metrics'
)
$ErrorActionPreference = 'Stop'
. 'H:\File\DeepSeek\GTBox\tools\compat-embed\common.ps1'
$root = 'H:\File\DeepSeek\gtbox-compat-20261221\embed'
$tag = 'mz-inject-metrics'
$envRoot = Join-Path $root $tag
$dataDir = Join-Path $envRoot 'data'
$appData = Join-Path $envRoot 'appdata'
$localAppData = Join-Path $envRoot 'localappdata'
$resultPath = Join-Path $AuditDir 'mz-inject.result.json'
$timeline = New-Object System.Collections.ArrayList
function Note([string]$m) { [void]$timeline.Add("$(Now-Str) $m"); Log $m }
$gameRoot = 'H:\File\DeepSeek\gtbox-audit-20261224\r127-mz-cdp\copies\kingdom'
$exePath = Join-Path $gameRoot 'Game.exe'
$gameId = 'f848ca69225ab8a170a551a7309e07ea'
if (-not (Test-Path -LiteralPath $exePath)) { throw "MZ 副本不存在：$exePath" }
New-Item -ItemType Directory -Force -Path $AuditDir, $appData, $localAppData | Out-Null
function ListGameFiles {
    # 排除 GTBox 自身在游戏目录 .gtbox 下写的 .write-probe-* 可写性探针（非游戏文件）
    return @(Get-ChildItem -LiteralPath $gameRoot -Recurse -File -Force -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '\\\.gtbox\\\.write-probe-' } | Sort-Object FullName | ForEach-Object {
        "$($_.FullName.Substring($gameRoot.Length))|$($_.Length)|$($_.LastWriteTimeUtc.Ticks)"
    })
}
Initialize-IsolatedData -dataDir $dataDir -gameId $gameId -title 'kingdom' -engineId 'mz' -engineName 'RPG Maker MZ' -exePath $exePath -rootDir $gameRoot
$beforeFiles = ListGameFiles
$p = $null
$final = [ordered]@{ tag = $tag; startedAt = (Get-Date).ToString('o'); ok = $false; appPid = 0; hostFound = $false; hostTitle = ''; injectMetric = $null; hostGone = $false; gameDirUnchanged = $false; error = '' }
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
    $radios = @(Get-UiaElements -hwndValue $dlg.hwndValue -controlType 'RadioButton' | ForEach-Object { "$($_.aid):$($_.name):enabled=$($_.enabled)" })
    Note "运行弹窗='$($dlg.title)' radios=$($radios -join ' ; ')"
    $confirm = Invoke-UiaButton -hwndValue $dlg.hwndValue -name '以所选方式运行' -timeoutSec 5
    if (-not $confirm) { throw '未找到“以所选方式运行”' }
    $hostWin = Wait-Until -timeoutSec 60 -cond { $w = [EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.visible -and $_.isTopLevel -and $_.title -eq 'GTBox · kingdom' } | Select-Object -First 1; if ($w) { $w } }
    if (-not $hostWin) { throw '未等到运行时宿主窗口 GTBox · kingdom' }
    $final.hostFound = $true
    $final.hostTitle = $hostWin.title
    Note "运行时宿主可见 hwnd=$($hostWin.hwndValue) rect=$($hostWin.rect -join ',')"
    $metricsPath = Join-Path $dataDir 'logs\embed-metrics.jsonl'
    $injectMetric = $null
    $deadline = (Get-Date).AddSeconds(75)
    while ((Get-Date) -lt $deadline) {
        if (Test-Path -LiteralPath $metricsPath) {
            $rows = @(Get-Content -LiteralPath $metricsPath -Encoding UTF8 | ForEach-Object { try { $_ | ConvertFrom-Json } catch { $null } } | Where-Object { $_ -and $_.kind -eq 'inject' })
            if ($rows.Count -gt 0) { $injectMetric = $rows[-1]; break }
        }
        Start-Sleep -Milliseconds 500
    }
    $final.injectMetric = $injectMetric
    $injectText = if ($injectMetric) { $injectMetric | ConvertTo-Json -Compress } else { 'null' }
    Note "inject metric=$injectText"
    $closing = Invoke-UiaButton -hwndValue $hostWin.hwndValue -name '关闭' -timeoutSec 4
    if (-not $closing) { [void][EmbedProbe.NativeProbe]::PostMessage([IntPtr]$hostWin.hwndValue, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) }
    $hostGone = Wait-Until -timeoutSec 15 -cond { -not ([EmbedProbe.NativeProbe]::WindowsOf([int]$p.Id) | Where-Object { $_.hwndValue -eq $hostWin.hwndValue -and $_.visible }) }
    Note "关闭宿主后 hostGone=$hostGone"
    $afterFiles = ListGameFiles
    $final.gameDirUnchanged = ([string]::Join("`n", $beforeFiles) -eq [string]::Join("`n", $afterFiles))
    $diff = @(Compare-Object -ReferenceObject $beforeFiles -DifferenceObject $afterFiles | ForEach-Object { "$($_.SideIndicator) $($_.InputObject)" })
    $final.gameDirDiff = $diff
    $final.hostGone = [bool]$hostGone
    Note "gameDirUnchanged=$($final.gameDirUnchanged) diffCount=$($diff.Count)"
    if ($diff.Count -gt 0) { foreach ($d in $diff | Select-Object -First 12) { Note ("DIFF " + $d) } }
    $final.ok = [bool]($hostWin -and $hostGone -and $injectMetric -and ($injectMetric.kind -eq 'inject') -and $injectMetric.ok -and $final.gameDirUnchanged)
} catch {
    $final.error = $_.Exception.Message
    Note ("异常：" + $_.Exception.Message)
} finally {
    try { if ($p) { Stop-ProcessTree $p.Id } } catch { }
    try {
        $prefix = [IO.Path]::GetFullPath($gameRoot).TrimEnd('\') + '\'
        Get-CimInstance Win32_Process -ErrorAction SilentlyContinue | Where-Object { $_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) } | ForEach-Object { try { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue } catch { } }
    } catch { }
    $final.finishedAt = (Get-Date).ToString('o')
    $final.timeline = @($timeline)
    Save-Json $resultPath $final
    Log ("RESULT ok=$($final.ok) error='$($final.error)' -> $resultPath")
}
if (-not $final.ok) { exit 1 }
