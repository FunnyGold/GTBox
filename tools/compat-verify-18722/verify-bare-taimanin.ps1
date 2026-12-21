#requires -Version 5.1
# 对魔忍雪风裸启动基线（仅本目录隔离副本；用于核对嵌入后文字框相对坐标）
param([double]$ObserveSec = 8.0)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$runnerRoot = [IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\') + '\'
if (-not ('CompatTriage.WinProbe' -as [type])) { Add-Type -Path (Join-Path $repoRoot 'tools\compat-triage\WinProbe.cs') -ReferencedAssemblies @('System.Drawing.dll') }
if (-not ('CompatAspect.WinAspect' -as [type])) { Add-Type -Path (Join-Path $repoRoot 'tools\compat-aspect\WinAspect.cs') }
[void][CompatTriage.WinProbe]::SetProcessDPIAware()
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }
$utf8 = New-Object System.Text.UTF8Encoding($false)
function Write-Utf8([string]$path, [string]$text) { [void](New-Item -ItemType Directory -Force -Path (Split-Path -Parent $path)); [IO.File]::WriteAllText($path, $text, $utf8) }
function Save-Json([string]$path, $obj) { Write-Utf8 $path ((ConvertTo-Json -InputObject $obj -Depth 40) + "`n") }
function Invoke-Ocr([string]$Png, [string]$Lang) {
    $exe = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\other\tools\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'
    $out = & $exe $Png $Lang 2>&1 | Out-String
    $text = ''; $boxes = @()
    foreach ($line in ($out -split "`r?`n")) {
        if ($line.StartsWith('TEXT=')) { $text = $line.Substring(5) }
        elseif ($line.StartsWith("BOX`t")) { $p = $line -split "`t"; if ($p.Count -ge 6) { $boxes += [ordered]@{ x = [int]$p[1]; y = [int]$p[2]; w = [int]$p[3]; h = [int]$p[4]; text = ($p[5..($p.Count - 1)] -join ' ') } } }
    }
    return @{ rc = $LASTEXITCODE; text = $text; raw = $out; boxes = @($boxes) }
}
$gameRoot = Join-Path $runnerRoot 'games\kiri-taimanin'
$exe = Join-Path $gameRoot 'Taimanin_Yukikaze.exe'
$evDir = Join-Path $runnerRoot 'evidence\kiri-taimanin-bare-h18722'
$homeDir = Join-Path $runnerRoot 'home\kiri-taimanin-bare-h18722'
foreach ($p in @($evDir, $homeDir)) { $full = [IO.Path]::GetFullPath($p); if (-not $full.StartsWith($runnerRoot, [StringComparison]::OrdinalIgnoreCase)) { throw "越界 $full" }; if (Test-Path -LiteralPath $full) { Remove-Item -LiteralPath $full -Recurse -Force } }
[void](New-Item -ItemType Directory -Force -Path $evDir)
$envMap = @{ APPDATA = (Join-Path $homeDir 'AppData\Roaming'); LOCALAPPDATA = (Join-Path $homeDir 'AppData\Local'); TEMP = (Join-Path $homeDir 'Temp'); TMP = (Join-Path $homeDir 'Temp'); USERPROFILE = $homeDir }
foreach ($k in @($envMap.APPDATA, $envMap.LOCALAPPDATA, $envMap.TEMP)) { [void](New-Item -ItemType Directory -Force -Path $k) }
$rec = [ordered]@{ kind = 'bare'; exe = $exe; at = (Get-Date).ToString('o'); pid = 0; runtimeProcess = $null; windowSeenAtSec = -1; observedAtSec = -1; observed = $false; windows = @(); screenshot = ''; pixels = $null; ocr = [ordered]@{}; cleanup = @(); error = '' }
$proc = $null
$sw = [Diagnostics.Stopwatch]::new()
try {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $exe; $psi.WorkingDirectory = $gameRoot; $psi.UseShellExecute = $false
    foreach ($k in $envMap.Keys) { $psi.EnvironmentVariables[$k] = [string]$envMap[$k] }
    $proc = [System.Diagnostics.Process]::Start($psi)
    $rec.pid = $proc.Id
    Start-Sleep -Milliseconds 300
    $rt = @(Get-CimInstance Win32_Process -Filter "ProcessId=$($proc.Id)" | Select-Object -First 1)[0]
    $rec.runtimeProcess = [ordered]@{ pid = [int]$rt.ProcessId; path = $rt.ExecutablePath; cmd = $rt.CommandLine; sha256 = (Get-FileHash -Algorithm SHA256 -LiteralPath $rt.ExecutablePath).Hash }
    $sw.Restart(); $win = $null
    while ($sw.Elapsed.TotalSeconds -lt 20) {
        if ($proc.HasExited) { break }
        $all = @([CompatAspect.WinAspect]::AllOfPid($proc.Id))
        $cand = @($all | Where-Object { $_.visible -and $_.cls -eq 'TTVPWindowForm' -and $_.rect[2] -gt 500 -and $_.rect[3] -gt 400 })
        if ($cand.Count -gt 0) {
            if (-not $win) { $win = $cand[0]; $rec.windowSeenAtSec = [math]::Round($sw.Elapsed.TotalSeconds, 2); Write-Host ("裸启动可见 TTVPWindowForm t+{0:0.00}s {1}" -f $sw.Elapsed.TotalSeconds, $win.Line()) }
            elseif ($win.title -ne $cand[0].title -or ($win.rect -join ',') -ne ($cand[0].rect -join ',')) { $win = $cand[0]; Write-Host ("裸启动窗口变化 t+{0:0.00}s {1}" -f $sw.Elapsed.TotalSeconds, $win.Line()) }
            if ($sw.Elapsed.TotalSeconds -ge $ObserveSec) { break }
        }
        Start-Sleep -Milliseconds 100
    }
    if (-not $win) { throw '未等到裸启动 TTVPWindowForm' }
    $rec.observed = $true; $rec.observedAtSec = [math]::Round($sw.Elapsed.TotalSeconds, 2)
    $rec.windows = @([CompatAspect.WinAspect]::AllOfPid($proc.Id))
    $png = Join-Path $evDir 'bare-start.png'
    if ([CompatTriage.WinProbe]::Capture([IntPtr]$win.hwndValue, $png, $true)) {
        $rec.screenshot = $png; $rec.pixels = [CompatTriage.WinProbe]::Stats($png)
        foreach ($lang in @('zh-Hans-CN', 'en-US')) {
            $suffix = if ($lang -eq 'zh-Hans-CN') { 'zh' } else { 'en' }
            $oc = Invoke-Ocr $png $lang
            Write-Utf8 (Join-Path $evDir ("bare-start." + $suffix + ".ocr.txt")) $oc.raw
            $rec.ocr[$suffix] = [ordered]@{ lang = $lang; rc = $oc.rc; text = $oc.text; boxes = @($oc.boxes) }
        }
        Write-Host ("裸启动 t+{0:0.00}s pixels={1} OCR-zh={2} OCR-en={3}" -f $sw.Elapsed.TotalSeconds, ($rec.pixels | ConvertTo-Json -Compress), $rec.ocr.zh.text, $rec.ocr.en.text)
    }
    $rec.foreground = [CompatTriage.WinProbe]::Hex([CompatTriage.WinProbe]::GetForegroundWindow())
}
catch { $rec.error = $_.Exception.ToString(); Write-Host ("脚本异常：" + $_.Exception.Message) }
finally {
    if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue }
    Start-Sleep -Milliseconds 500
    $all = @(Get-CimInstance Win32_Process | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath)
    foreach ($p in @($all | Where-Object { $_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith((Join-Path $runnerRoot 'games\kiri-taimanin\'), [StringComparison]::OrdinalIgnoreCase) })) {
        try { Stop-Process -Id ([int]$p.ProcessId) -Force -ErrorAction Stop; $rec.cleanup += [int]$p.ProcessId } catch { }
    }
    $rec.finishedAt = (Get-Date).ToString('o')
    Save-Json (Join-Path $evDir 'result.json') $rec
}
if ($rec.error) { exit 2 }
exit 0
