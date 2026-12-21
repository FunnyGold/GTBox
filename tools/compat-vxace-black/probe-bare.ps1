#requires -Version 5.1
# 裸启动时间线探针：记录目标游戏窗口出现/尺寸变化/首次非黑帧的时刻，用来判断 6s 延迟嵌入落在首帧之前还是之后。
param(
    [string]$Key = 'rux',
    [string]$Tag = 'bare-probe',
    [double]$WaitSec = 20,
    [double]$Interval = 0.35
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if (-not ('CompatTriage.WinProbe' -as [type])) { Add-Type -Path (Join-Path $repoRoot 'tools\compat-triage\WinProbe.cs') -ReferencedAssemblies @('System.Drawing.dll') }
[void][CompatTriage.WinProbe]::SetProcessDPIAware()
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }
$root = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\vxace-black\'
$gameRoot = Join-Path $root "games\$Key"
$gameExe = Join-Path $gameRoot 'Game.exe'
$evDir = Join-Path $root "evidence\$Tag"
$homeDir = Join-Path $root "home\$Tag"
if (Test-Path -LiteralPath $evDir) { Remove-Item -LiteralPath $evDir -Recurse -Force }
foreach ($d in @($evDir, (Join-Path $homeDir 'AppData\Roaming'), (Join-Path $homeDir 'AppData\Local'), (Join-Path $homeDir 'Temp'))) { [void](New-Item -ItemType Directory -Force -Path $d) }
$log = New-Object System.Collections.ArrayList
function Note([string]$m) { $line = "$((Get-Date).ToString('HH:mm:ss.fff')) $m"; Write-Host $line; [void]$script:log.Add($line) }
$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $gameExe; $psi.WorkingDirectory = $gameRoot; $psi.UseShellExecute = $false
$psi.EnvironmentVariables['APPDATA'] = (Join-Path $homeDir 'AppData\Roaming')
$psi.EnvironmentVariables['LOCALAPPDATA'] = (Join-Path $homeDir 'AppData\Local')
$psi.EnvironmentVariables['TEMP'] = (Join-Path $homeDir 'Temp'); $psi.EnvironmentVariables['TMP'] = (Join-Path $homeDir 'Temp')
$psi.EnvironmentVariables['USERPROFILE'] = $homeDir
$proc = [System.Diagnostics.Process]::Start($psi)
$sw = [Diagnostics.Stopwatch]::StartNew()
Note "BARE key=$Key pid=$($proc.Id)"
$lastSig = ''; $shotN = 0; $firstNonBlack = -1.0; $lastTop = $null
while ($sw.Elapsed.TotalSeconds -lt $WaitSec) {
    if ($proc.HasExited) { Note "exited t+$([math]::Round($sw.Elapsed.TotalSeconds,2))"; break }
    $top = @([CompatTriage.WinProbe]::WindowsOf($proc.Id) | Where-Object { $_.visible -and $_.rect[2] -gt 200 -and $_.rect[3] -gt 100 -and $_.cls -notin @('IME', 'MSCTFIME UI', 'ConsoleWindowClass') } | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1)
    if ($top) {
        $w = $top
        $lastTop = $w
        $sig = (@($w.cls, $w.title, ($w.rect -join ','), ($w.client -join 'x'), $w.style) -join '|')
        if ($sig -ne $lastSig) {
            $lastSig = $sig
            Note ("t+{0:0.000}s WIN hwnd={1} cls={2} style=0x{3} rect={4} client={5}x{6}" -f $sw.Elapsed.TotalSeconds, $w.hwnd, $w.cls, ([Convert]::ToInt64($w.style, 16)), ($w.rect -join ','), $w.client[0], $w.client[1])
        }
        $shotN++
        $png = Join-Path $evDir ("t{0:000}.png" -f $shotN)
        $tCap0 = $sw.Elapsed.TotalSeconds
        if ([CompatTriage.WinProbe]::Capture([IntPtr]$w.hwndValue, $png, $true)) {
            $st = [CompatTriage.WinProbe]::Stats($png)
            $el = $sw.Elapsed.TotalSeconds
            $mark = ''
            if ($st.meanLuma -gt 25 -and $st.distinctColors -gt 50 -and $firstNonBlack -lt 0) { $firstNonBlack = $el; $mark = ' *FIRST-NONBLACK*' }
            Note ("t+{0:0.00}s SHOT meanLuma={1} colors={2} std={3} capStart={4:0.00}{5}" -f $el, $st.meanLuma, $st.distinctColors, $st.stdLuma, $tCap0, $mark)
            if ($firstNonBlack -gt 0 -and @($evDir).Count -gt 0) {
                # 首次非黑再隔 0.5s 复采一次确认稳定后即可停止
                Start-Sleep -Milliseconds 400
                $png2 = Join-Path $evDir 'first-nonblack-confirm.png'
                if ([CompatTriage.WinProbe]::Capture([IntPtr]$w.hwndValue, $png2, $true)) {
                    $st2 = [CompatTriage.WinProbe]::Stats($png2)
                    Note ("t+{0:0.00}s CONFIRM meanLuma={1} colors={2} std={3}" -f $sw.Elapsed.TotalSeconds, $st2.meanLuma, $st2.distinctColors, $st2.stdLuma)
                }
                break
            }
        }
        Start-Sleep -Milliseconds ([int]($Interval * 1000))
    } else { Start-Sleep -Milliseconds 80 }
}
Note ("END firstNonBlack={0:0.00}s elapsed={1:0.00}s" -f $firstNonBlack, $sw.Elapsed.TotalSeconds)
try { if (-not $proc.HasExited) { Stop-Process -Id $proc.Id -Force } } catch { }
[IO.File]::WriteAllText((Join-Path $evDir 'timeline.txt'), (($log -join "`n") + "`n"), (New-Object System.Text.UTF8Encoding($false)))
