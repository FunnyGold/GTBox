#requires -Version 5.1
# LonaRPG 隔离副本裸启动探针：只读基线副本，独立 APPDATA/TEMP；不启动 GTBox。
# 记录 RGSS Player 窗口出现/变化、CPU/内存/IO/消息泵响应、分时截图 luma/colors 与 OCR。
param(
    [Parameter(Mandatory = $true)][string]$Tag,
    [string]$GameRoot = '',
    [double]$WaitSec = 300,
    [double]$Interval = 2.5,
    [double]$CaptureEvery = 10,
    [double]$OcrEvery = 20
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if (-not ('CompatTriage.WinProbe' -as [type])) { Add-Type -Path (Join-Path $repoRoot 'tools\compat-triage\WinProbe.cs') -ReferencedAssemblies @('System.Drawing.dll') }
if (-not ('LonaProbe.Native' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
namespace LonaProbe {
    public static class Native {
        [StructLayout(LayoutKind.Sequential)] public struct IO_COUNTERS { public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount; }
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool GetProcessIoCounters(IntPtr hProcess, out IO_COUNTERS io);
        [DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
        public static long[] Io(int pid) {
            try {
                using (var p = System.Diagnostics.Process.GetProcessById(pid)) {
                    IO_COUNTERS c;
                    if (GetProcessIoCounters(p.Handle, out c)) return new long[] { (long)c.ReadTransferCount, (long)c.WriteTransferCount };
                }
            } catch { }
            return new long[] { -1, -1 };
        }
        public static bool Ping(IntPtr h, uint timeoutMs) {
            IntPtr r;
            return SendMessageTimeout(h, 0, IntPtr.Zero, IntPtr.Zero, 0x0002, timeoutMs, out r) != IntPtr.Zero;
        }
        public static bool Hung(IntPtr h) { try { return IsHungAppWindow(h); } catch { return false; } }
    }
}
'@
}
[void][CompatTriage.WinProbe]::SetProcessDPIAware()
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }
$utf8 = New-Object System.Text.UTF8Encoding($false)
$runnerRoot = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\lonarpg\'
if (-not $GameRoot) { $GameRoot = Join-Path $runnerRoot "games\$Tag" }
$GameRoot = [IO.Path]::GetFullPath($GameRoot)
if (-not $GameRoot.StartsWith($runnerRoot, [StringComparison]::OrdinalIgnoreCase)) { throw "游戏副本必须位于隔离根下：$GameRoot" }
$gameExe = Join-Path $GameRoot 'Game.exe'
if (-not (Test-Path -LiteralPath $gameExe)) { throw "隔离副本不存在：$gameExe" }
$gameRootSlash = $GameRoot.TrimEnd('\') + '\'
$evDir = Join-Path $runnerRoot "evidence\$Tag"
$homeDir = Join-Path $runnerRoot "home\$Tag"
$capDir = Join-Path $evDir 'captures'
$ocrDir = Join-Path $evDir 'ocr'
if (Test-Path -LiteralPath $evDir) { Remove-Item -LiteralPath ([IO.Path]::GetFullPath($evDir)) -Recurse -Force }
foreach ($d in @($evDir, $capDir, $ocrDir, (Join-Path $homeDir 'AppData\Roaming'), (Join-Path $homeDir 'AppData\Local'), (Join-Path $homeDir 'Temp'))) { [void](New-Item -ItemType Directory -Force -Path $d) }
$ocrExe = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\other\tools\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'
$log = New-Object System.Collections.ArrayList
$events = New-Object System.Collections.ArrayList
function Note([string]$m) {
    $line = "$((Get-Date).ToString('HH:mm:ss.fff')) $m"
    Write-Host $line
    [void]$script:log.Add($line)
    [IO.File]::AppendAllText((Join-Path $script:evDir 'timeline.txt'), "$line`r`n", $script:utf8)
}
function Invoke-Ocr([string]$Png, [string]$Lang) {
    if (-not (Test-Path -LiteralPath $Png)) { return @{ rc = -1; text = ''; raw = 'png missing' } }
    $out = & $ocrExe $Png $Lang 2>&1 | Out-String
    $rc = $LASTEXITCODE
    $text = ''
    foreach ($line in ($out -split "`r?`n")) { if ($line.StartsWith('TEXT=')) { $text = $line.Substring(5) } }
    return @{ rc = $rc; text = $text; raw = $out }
}
function Get-OurProcesses {
    return @(Get-CimInstance Win32_Process | Where-Object { $_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($script:gameRootSlash, [StringComparison]::OrdinalIgnoreCase) })
}
Note "BARE tag=$Tag gameRoot=$GameRoot waitSec=$WaitSec interval=$Interval captureEvery=$CaptureEvery ocrEvery=$OcrEvery"
Note "OCR exe exists=$(Test-Path -LiteralPath $ocrExe)"
$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $gameExe
$psi.WorkingDirectory = $GameRoot
$psi.UseShellExecute = $false
$psi.EnvironmentVariables['APPDATA'] = (Join-Path $homeDir 'AppData\Roaming')
$psi.EnvironmentVariables['LOCALAPPDATA'] = (Join-Path $homeDir 'AppData\Local')
$psi.EnvironmentVariables['TEMP'] = (Join-Path $homeDir 'Temp'); $psi.EnvironmentVariables['TMP'] = (Join-Path $homeDir 'Temp')
$psi.EnvironmentVariables['USERPROFILE'] = $homeDir
$proc = [System.Diagnostics.Process]::Start($psi)
$sw = [Diagnostics.Stopwatch]::StartNew()
Note "BARE launched pid=$($proc.Id) exe=$gameExe"
$lastSig = ''; $prevCpu = -1.0; $prevT = 0.0; $prevRead = -1L; $prevWrite = -1L
$nextCapture = 0.0; $nextOcr = 0.0; $captureNo = 0
$firstSeenWin = $false; $firstNonDark = $false; $firstBright = $false; $firstMultiColor = $false
$samples = New-Object System.Collections.ArrayList
try {
    while ($sw.Elapsed.TotalSeconds -lt $WaitSec) {
        if ($proc.HasExited) { Note ("GAME EXITED t+{0:0.00}s exitCode={1}" -f $sw.Elapsed.TotalSeconds, $proc.ExitCode); break }
        $t = $sw.Elapsed.TotalSeconds
        $ours = @(Get-OurProcesses)
        $main = $null
        # 以本次启动的 root PID 为主（LonaRPG 无启动器），同时识别同根任何 Game.exe
        $candPids = @($ours | ForEach-Object { [int]$_.ProcessId })
        if ($candPids.Count -eq 0) { $candPids = @([int]$proc.Id) }
        foreach ($p in $candPids) {
            $w = @([CompatTriage.WinProbe]::WindowsOf([int[]]@($p)) | Where-Object { $_.visible -and $_.rect[2] -gt 200 -and $_.rect[3] -gt 100 } | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1)
            if ($w.Count -gt 0) { $main = $w[0]; break }
        }
        $cpuTotal = -1.0; $wsMb = 0.0; $privMb = 0.0; $threads = 0; $handles = 0; $responding = $null; $readMb = -1.0; $writeMb = -1.0
        $cpuPct = -1.0; $readRate = -1.0; $writeRate = -1.0
        try {
            $gp = Get-Process -Id $proc.Id -ErrorAction Stop
            $cpuTotal = [double]$gp.CPU
            $wsMb = [math]::Round($gp.WorkingSet64 / 1MB, 1)
            $privMb = [math]::Round($gp.PrivateMemorySize64 / 1MB, 1)
            $threads = $gp.Threads.Count; $handles = $gp.HandleCount
            try { $responding = [bool]$gp.Responding } catch { }
            if ($prevCpu -ge 0 -and $t -gt $prevT) { $cpuPct = [math]::Round(($cpuTotal - $prevCpu) / ($t - $prevT) * 100, 1) }
            $prevCpu = $cpuTotal; $prevT = $t
            $io = [LonaProbe.Native]::Io($proc.Id)
            if ($io[0] -ge 0) {
                $readMb = [math]::Round($io[0] / 1MB, 1); $writeMb = [math]::Round($io[1] / 1MB, 1)
                if ($prevRead -ge 0 -and $t -gt 0) { $readRate = [math]::Round(($io[0] - $prevRead) / 1MB / [math]::Max(0.1, ($t - $prevT)), 2); $writeRate = [math]::Round(($io[1] - $prevWrite) / 1MB / [math]::Max(0.1, ($t - $prevT)), 2) }
                $prevRead = $io[0]; $prevWrite = $io[1]
            }
            $gp.Dispose()
        } catch { }
        if ($main) {
            $sig = "$($main.hwnd)|$($main.title)|$($main.rect -join ',')|$($main.client -join 'x')|$($main.style)|$($main.parent)|$($main.visible)|$($main.iconic)"
            if (-not $firstSeenWin) {
                $firstSeenWin = $true
                Note ("t+{0:0.00}s WIN-FIRST hwnd={1} pid={2} cls='{3}' title='{4}' rect={5} client={6}x{7} style={8} parent={9}" -f $t, $main.hwnd, $main.pid, $main.cls, $main.title, ($main.rect -join ','), $main.client[2], $main.client[3], $main.style, $main.parent)
            }
            if ($sig -ne $lastSig) {
                $lastSig = $sig
                Note ("t+{0:0.00}s WIN-CHANGE hwnd={1} pid={2} cls='{3}' title='{4}' rect={5} client={6}x{7} style={8} parent={9}" -f $t, $main.hwnd, $main.pid, $main.cls, $main.title, ($main.rect -join ','), $main.client[2], $main.client[3], $main.style, $main.parent)
            }
        }
        $ping = $false; $hung = $false
        if ($main) {
            $hw = [IntPtr]$main.hwndValue
            $ping = [LonaProbe.Native]::Ping($hw, 800)
            $hung = [LonaProbe.Native]::Hung($hw)
        }
        $sample = [ordered]@{ t = [math]::Round($t, 2); pid = $proc.Id; cpuSec = [math]::Round($cpuTotal, 2); cpuPct1Core = $cpuPct; wsMb = $wsMb; privMb = $privMb; threads = $threads; handles = $handles; responding = $responding; pingOk = $ping; hung = $hung; ioReadMb = $readMb; ioWriteMb = $writeMb; readMBps = $readRate; writeMBps = $writeRate; window = $main; ocr = $null; pixels = $null }
        if (($main -and $t -ge $nextCapture) -or ($nextCapture -eq 0 -and $t -ge 3 -and $main)) {
            $nextCapture = $t + $CaptureEvery; $captureNo++
            $png = Join-Path $capDir ("t{0:000}.png" -f [int][math]::Round($t))
            if ([CompatTriage.WinProbe]::Capture([IntPtr]$main.hwndValue, $png, $true)) {
                $st = [CompatTriage.WinProbe]::Stats($png)
                $sample.pixels = $st
                if (-not $firstNonDark -and $st.meanLuma -gt 8) { $firstNonDark = $true; Note ("t+{0:0.00}s FIRST-NONDARK meanLuma={1} colors={2} dark={3}" -f $t, $st.meanLuma, $st.distinctColors, $st.darkRatio) }
                if (-not $firstBright -and $st.meanLuma -gt 25) { $firstBright = $true; Note ("t+{0:0.00}s FIRST-BRIGHT meanLuma={1} colors={2}" -f $t, $st.meanLuma, $st.distinctColors) }
                if (-not $firstMultiColor -and $st.distinctColors -gt 100) { $firstMultiColor = $true; Note ("t+{0:0.00}s FIRST-MULTICOLOR colors={1} meanLuma={2}" -f $t, $st.distinctColors, $st.meanLuma) }
                if ($t -ge $nextOcr -or $nextOcr -eq 0) {
                    $nextOcr = $t + $OcrEvery
                    $en = Invoke-Ocr $png 'en-US'; $zh = Invoke-Ocr $png 'zh-Hans-CN'
                    [IO.File]::WriteAllText((Join-Path $ocrDir ("t{0:000}.en.txt" -f [int][math]::Round($t))), $en.raw, $utf8)
                    [IO.File]::WriteAllText((Join-Path $ocrDir ("t{0:000}.zh.txt" -f [int][math]::Round($t))), $zh.raw, $utf8)
                    $sample.ocr = [ordered]@{ en = $en.text; zh = $zh.text }
                }
            }
        }
        [void]$samples.Add($sample)
        $wdesc = if ($main) { "title='$($main.title)' rect=$($main.rect -join ',') client=$($main.client[2])x$($main.client[3]) parent=$($main.parent)" } else { 'noWindow' }
        $px = if ($sample.pixels) { " luma=$($sample.pixels.meanLuma) std=$($sample.pixels.stdLuma) dark=$($sample.pixels.darkRatio) colors=$($sample.pixels.distinctColors)" } else { '' }
        $ocrTxt = if ($sample.ocr) { " | OCR-en='$($sample.ocr.en)'" } else { '' }
        Note ("t+{0:0.00}s cpu={1}s(%1core={2}) ws={3}MB priv={4}MB thr={5} respond={6} ping={7} hung={8} ioR={9}MB({10}MB/s) ioW={11}MB | {12}{13}{14}" -f $t, $sample.cpuSec, $cpuPct, $wsMb, $privMb, $threads, $responding, $ping, $hung, $readMb, $readRate, $writeMb, $wdesc, $px, $ocrTxt)
        Start-Sleep -Milliseconds ([int]($Interval * 1000))
    }
} catch {
    Note ("PROBE-ERROR " + $_.Exception.ToString())
} finally {
    try {
        if (-not $proc.HasExited) {
            Note "stopping bare game pid=$($proc.Id)"
            $proc.Kill(); [void]$proc.WaitForExit(5000)
        }
    } catch { Note ("stop error: " + $_.Exception.Message) }
    $result = [ordered]@{ tag = $Tag; mode = 'bare'; gameRoot = $GameRoot; waitSec = $WaitSec; firstSeenWin = $firstSeenWin; firstNonDark = $firstNonDark; firstBright = $firstBright; firstMultiColor = $firstMultiColor; finishedAt = (Get-Date).ToString('o'); samples = @($samples) }
    [IO.File]::WriteAllText((Join-Path $evDir 'result.json'), ((ConvertTo-Json -InputObject $result -Depth 20) + "`n"), $utf8)
    Note ("BARE END elapsed={0:0.00}s firstSeenWin={1} firstNonDark={2} firstBright={3} firstMultiColor={4}" -f $sw.Elapsed.TotalSeconds, $firstSeenWin, $firstNonDark, $firstBright, $firstMultiColor)
}
