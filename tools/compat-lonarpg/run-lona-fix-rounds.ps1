#requires -Version 5.1
# 连续多轮 LonaRPG 干净/等价副本 + 隔离 Debug 宿主默认运行（VX Ace 12s+稳定2s 候选）。
# 每轮同时启动 monitor.ps1，从游戏进程最早出现起采样 CPU/WS，用于判断停滞发生在嵌入前还是嵌入后。
param(
    [int]$Start = 1,
    [int]$End = 8,
    [double]$WaitSec = 100,
    [string]$Offsets = '20,40,55,62,70,80,90',
    [string]$TagPrefix = 'fix-r',
    [string]$ExePath = '',
    [string]$GameLeaf = 'lona-fix',
    [string]$Key = 'lonarpg',
    [switch]$NoRestore,
    [switch]$ExplicitInject0
)
$ErrorActionPreference = 'Stop'
$root = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\lonarpg'
if (-not $ExePath) { $ExePath = Join-Path $root 'app\fix-debug\GTBox.exe' }
$base = Join-Path $root 'games\baseline'
$work = Join-Path $root ("games\" + $GameLeaf)
$evRoot = Join-Path $root 'evidence'
for ($i = $Start; $i -le $End; $i++) {
    $tag = "$TagPrefix$i"
    Write-Host ("[{0}] round {1}/{2} start tag={3}" -f (Get-Date).ToString('HH:mm:ss'), $i, $End, $tag)
    $sw = [Diagnostics.Stopwatch]::StartNew()
    if (-not $NoRestore) {
        robocopy $base $work /MIR /IT /FFT /COPY:DAT /NFL /NDL /NJH /NP /R:1 /W:1 | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "restore $GameLeaf failed exit=$LASTEXITCODE" }
    }
    $evDir = Join-Path $evRoot ("host-" + $tag)
    $console = Join-Path $evRoot ("host-" + $tag + ".console.txt")
    $errFile = Join-Path $evRoot ("host-" + $tag + ".err.txt")
    $monOut = Join-Path $evRoot ("host-" + $tag + ".monitor.console.txt")
    $monErr = Join-Path $evRoot ("host-" + $tag + ".monitor.err.txt")
    $hostArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'run-host.ps1'), '-Key', $Key, '-Tag', $tag, '-GameRoot', $work, '-ExePath', $ExePath, '-WaitSec', $WaitSec, '-SampleOffsets', $Offsets)
    if ($ExplicitInject0) { $hostArgs += @('-Inject', '0') }
    $hp = Start-Process -FilePath 'powershell.exe' -ArgumentList $hostArgs -PassThru -WindowStyle Hidden -RedirectStandardOutput $console -RedirectStandardError $errFile
    $rt = Join-Path $evDir '00-runtime-process.json'
    $waited = 0.0
    while (-not (Test-Path -LiteralPath $rt) -and -not $hp.HasExited -and $waited -lt 25) { Start-Sleep -Milliseconds 200; $waited += 0.2 }
    $mp = $null
    if (Test-Path -LiteralPath $rt) {
        $monArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'monitor.ps1'), '-Tag', $tag, '-GameRoot', $work, '-DurationSec', ([string]($WaitSec + 25)), '-Interval', '1.5')
        $mp = Start-Process -FilePath 'powershell.exe' -ArgumentList $monArgs -PassThru -WindowStyle Hidden -RedirectStandardOutput $monOut -RedirectStandardError $monErr
    } else {
        Write-Host ("[{0}] round {1} monitor not started: runtime json missing" -f (Get-Date).ToString('HH:mm:ss'), $i)
    }
    [void]$hp.WaitForExit(300000)
    if (-not $hp.HasExited) { try { $hp.Kill() } catch { } }
    if ($mp) {
        [void]$mp.WaitForExit(20000)
        if (-not $mp.HasExited) { try { $mp.Kill() } catch { } }
    }
    Write-Host ("[{0}] round {1} done in {2:0.0}s hostExit={3}" -f (Get-Date).ToString('HH:mm:ss'), $i, $sw.Elapsed.TotalSeconds, $(if ($hp.HasExited) { $hp.ExitCode } else { 'killed' }))
}
Write-Host ("[{0}] ALL ROUNDS DONE" -f (Get-Date).ToString('HH:mm:ss'))
