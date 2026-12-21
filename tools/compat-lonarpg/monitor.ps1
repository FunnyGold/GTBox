#requires -Version 5.1
# 宿主/游戏进程高频监视：读 evidence\host-<Tag>\00-runtime-process.json 的 appPid，
# 每 2 秒把 GTBox 与本次游戏副本进程的 CPU/内存/IO/响应/窗口几何写入 monitor.csv。
param(
    [Parameter(Mandatory = $true)][string]$Tag,
    [string]$GameRoot = '',
    [double]$DurationSec = 380,
    [double]$Interval = 2.0
)
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if (-not ('CompatTriage.WinProbe' -as [type])) { Add-Type -Path (Join-Path $repoRoot 'tools\compat-triage\WinProbe.cs') -ReferencedAssemblies @('System.Drawing.dll') }
if (-not ('LonaProbe.Native' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
namespace LonaProbe {
    public static class Native {
        [StructLayout(LayoutKind.Sequential)] public struct IO_COUNTERS { public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount; }
        [DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
        public static bool Ping(IntPtr h, uint timeoutMs) { IntPtr r; return SendMessageTimeout(h, 0, IntPtr.Zero, IntPtr.Zero, 0x0002, timeoutMs, out r) != IntPtr.Zero; }
        public static bool Hung(IntPtr h) { try { return IsHungAppWindow(h); } catch { return false; } }
    }
}
'@
}
[void][CompatTriage.WinProbe]::SetProcessDPIAware()
$runnerRoot = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\lonarpg\'
$evDir = Join-Path $runnerRoot "evidence\host-$Tag"
if (-not $GameRoot) { $gameRoot = Join-Path $runnerRoot "games\$Tag" } else { $gameRoot = [IO.Path]::GetFullPath($GameRoot) }
$gameRoot = $gameRoot.TrimEnd('\') + '\'
$sw = [Diagnostics.Stopwatch]::StartNew()
# 等 run-host 写出 app PID 再建 CSV（避免在 evDir 被清理前创建文件而丢失）
$waitRt = [Diagnostics.Stopwatch]::StartNew()
while (-not (Test-Path -LiteralPath (Join-Path $evDir '00-runtime-process.json')) -and $waitRt.Elapsed.TotalSeconds -lt 30) { Start-Sleep -Milliseconds 200 }
$sw.Restart()
$csv = Join-Path $evDir 'monitor.csv'
"at,t,role,pid,parent,cpuSec,cpuPct1Core,wsMb,privMb,thr,pingOk,hung,cls,title,rect,client,cmd" | Set-Content -LiteralPath $csv -Encoding UTF8
$prev = @{}
function Add-Row([string]$role, $p, [int]$parent, [string]$cls, [string]$title, [string]$rect, [string]$client, [string]$cmd, [bool]$noPing = $false) {
    $key = "$role`:$($p.Id)"
    $cpu = [double]$p.CPU
    $nowT = $script:sw.Elapsed.TotalSeconds
    $pct = -1.0
    if ($script:prev.ContainsKey($key)) { $dt = [math]::Max(0.1, $nowT - $script:prev[$key].t); $pct = [math]::Round(($cpu - $script:prev[$key].cpu) / $dt * 100, 1) }
    $script:prev[$key] = @{ t = $nowT; cpu = $cpu }
    $ping = ''; $hung = ''
    if (-not $noPing) {
        $win = @([CompatTriage.WinProbe]::WindowsOf([int[]]@([int]$p.Id)) | Where-Object { $_.visible -and $_.rect[2] -gt 100 -and $_.rect[3] -gt 80 } | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1)
        if ($win.Count -gt 0) {
            $w = $win[0]; $hw = [IntPtr]$w.hwndValue
            $ping = [LonaProbe.Native]::Ping($hw, 500); $hung = [LonaProbe.Native]::Hung($hw)
            $cls = $w.cls; $title = $w.title; $rect = ($w.rect -join 'x'); $client = "$($w.client[2])x$($w.client[3])"
        }
    }
    $line = "$((Get-Date).ToString('HH:mm:ss.fff')),$([math]::Round($nowT,2)),$role,$($p.Id),$parent,$([math]::Round($cpu,2)),$pct,$([math]::Round($p.WorkingSet64/1MB,1)),$([math]::Round($p.PrivateMemorySize64/1MB,1)),$($p.Threads.Count),$ping,$hung,'$cls','$title',$rect,$client,'$cmd'"
    Add-Content -LiteralPath $script:csv -Value $line -Encoding UTF8
}
while ($sw.Elapsed.TotalSeconds -lt $DurationSec) {
    $rtPath = Join-Path $evDir '00-runtime-process.json'
    if (-not (Test-Path -LiteralPath $rtPath)) { Start-Sleep -Milliseconds 300; continue }
    try { $rt = Get-Content -LiteralPath $rtPath -Raw -Encoding UTF8 | ConvertFrom-Json } catch { Start-Sleep -Milliseconds 300; continue }
    $appPid = [int]$rt.pid
    $all = @(Get-CimInstance Win32_Process)
    $rp = @($all | Where-Object { [int]$_.ProcessId -eq $appPid } | Select-Object -First 1)
    if ($rp.Count -eq 0) { break }
    try { $ap = Get-Process -Id $appPid -ErrorAction Stop; Add-Row 'app' $ap 0 '' '' '' '' '' $true; $ap.Dispose() } catch { break }
    $gameProcs = @($all | Where-Object { $_.ExecutablePath -and ([IO.Path]::GetFullPath([string]$_.ExecutablePath)).StartsWith($gameRoot, [StringComparison]::OrdinalIgnoreCase) })
    foreach ($gp in $gameProcs) {
        try { $p = Get-Process -Id ([int]$gp.ProcessId) -ErrorAction Stop; Add-Row 'game' $p ([int]$gp.ParentProcessId) '' '' '' '' ([string]$gp.CommandLine) $false; $p.Dispose() } catch { }
    }
    Start-Sleep -Milliseconds ([int]($Interval * 1000))
}
