#requires -Version 5.1
<#
    P0-2 真实 Inno 失败场景测试（隔离目录；只操作本脚本创建的临时副本，不碰 H:，不杀用户已有进程）

    测试内容：
      1) success_control：真实 GTBox Setup 静默安装到带中文/空格的隔离目录，作为正常成功对照；
      2) readonly_acl：对隔离安装目标目录显式拒绝当前用户写入/删除/替换，再运行真实 Setup；
      3) locked_exe：由本 PowerShell 进程独占打开目标 GTBox.exe / gtbox-cli.exe（只读且不允许写入/删除共享），再运行真实 Setup；
      4) disk_full：未执行，明确标为 UNVERIFIED（小卷/目录配额依赖环境）。

    update-result.txt 由与生产 UpdateService.BuildUpdateScript 同为“等 GTBox 退出→静默安装→按退出码写 OK / FAIL %RC% / FAIL_NOBINARY”
    的 ASCII cmd harness 产出；脚本同时静态断言生产源码仍包含这些标记。harness 不自动重启 GTBox，避免测试抢前台。
    每次失败后检查：旧 exe 哈希是否保留、FileVersion 是否可读、旧 exe 用 --version 是否可运行、日志与结果标记是否一致。

    退出码：0 = 所有可执行场景 PASS（disk_full 仍为 UNVERIFIED）；1 = 有 FAIL；2 = 环境/脚本错误。
#>
param(
    [string]$SetupPath = "",
    [string]$WorkRoot = "",
    [string]$EvidenceDir = "",
    [int]$TimeoutSeconds = 90,
    [switch]$KeepWork
)

$ErrorActionPreference = 'Stop'
$script:RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if ([string]::IsNullOrWhiteSpace($SetupPath)) { $SetupPath = Join-Path $script:RepoRoot 'dist\GTBox-1.85.20-Setup.exe' }
$SetupPath = (Resolve-Path -LiteralPath $SetupPath).Path
if (-not (Test-Path -LiteralPath $SetupPath -PathType Leaf)) { throw "找不到安装包：$SetupPath" }
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
if ([string]::IsNullOrWhiteSpace($WorkRoot)) {
    $WorkRoot = Join-Path ([IO.Path]::GetTempPath()) ("GTBox-Inno故障测试-{0}-{1}" -f $PID, ([guid]::NewGuid().ToString('N').Substring(0, 8)))
}
if ([string]::IsNullOrWhiteSpace($EvidenceDir)) { $EvidenceDir = Join-Path $script:RepoRoot "docs\evidence\update-inno-failure-$stamp" }
$WorkRoot = [IO.Path]::GetFullPath($WorkRoot)
$EvidenceDir = [IO.Path]::GetFullPath($EvidenceDir)
New-Item -ItemType Directory -Force -Path $WorkRoot, $EvidenceDir | Out-Null

$script:UserSid = [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$script:Records = New-Object System.Collections.ArrayList
$script:DeniedAclDir = $null
$script:InstallerSetup = $SetupPath

function Get-Sha256([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Get-FileVersionSafe([string]$Path) {
    try { if (Test-Path -LiteralPath $Path -PathType Leaf) { return (Get-Item -LiteralPath $Path).VersionInfo.FileVersion } } catch { }
    return $null
}

function Stop-OwnProcessTree([int]$RootPid) {
    # 只终止本次测试启动的进程及其后代，绝不按镜像名杀用户进程。
    $ids = New-Object 'System.Collections.Generic.List[int]'
    $ids.Add($RootPid)
    for ($round = 0; $round -lt 8; $round++) {
        $procs = @(Get-CimInstance Win32_Process -ErrorAction SilentlyContinue)
        $added = $false
        foreach ($p in $procs) {
            if ($ids -contains [int]$p.ProcessId) { continue }
            if ($ids -contains [int]$p.ParentProcessId) { $ids.Add([int]$p.ProcessId); $added = $true }
        }
        if (-not $added) { break }
    }
    foreach ($id in ($ids | Sort-Object -Descending)) {
        try { Stop-Process -Id $id -Force -ErrorAction SilentlyContinue } catch { }
    }
}

function Invoke-Captured([string]$FilePath, [string]$Arguments, [int]$TimeoutMs, [hashtable]$Env = @{}, [string]$WorkingDirectory = "") {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $FilePath
    $psi.Arguments = $Arguments
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    if ($WorkingDirectory) { $psi.WorkingDirectory = $WorkingDirectory }
    foreach ($k in $Env.Keys) { $psi.EnvironmentVariables[$k] = [string]$Env[$k] }
    $p = [System.Diagnostics.Process]::Start($psi)
    $exited = $p.WaitForExit($TimeoutMs)
    if (-not $exited) { Stop-OwnProcessTree $p.Id; try { [void]$p.WaitForExit(5000) } catch { } }
    $out = ''; $err = ''
    try { $out = $p.StandardOutput.ReadToEnd() } catch { }
    try { $err = $p.StandardError.ReadToEnd() } catch { }
    $code = $null
    if ($exited) { try { $code = $p.ExitCode } catch { } }
    try { $p.Dispose() } catch { }
    return [pscustomobject]@{ Exited = $exited; ExitCode = $code; StdOut = $out; StdErr = $err }
}

function Test-OldExeRuns([string]$ExePath) {
    $r = Invoke-Captured -FilePath $ExePath -Arguments '--version' -TimeoutMs 12000 -WorkingDirectory (Split-Path -Parent $ExePath)
    $text = (($r.StdOut + "`n" + $r.StdErr) -replace "`r?`n", ' ').Trim()
    $ver = Get-FileVersionSafe $ExePath
    # GTBox 是 WinExe；重定向 stdout 可用时核对 GTBox x.y.z，不可用时至少要求 --version 正常退出且文件版本可读。
    $versionTextOk = ($text -match 'GTBox\s+\d+\.\d+\.\d+')
    return [pscustomobject]@{
        Runnable = ($r.Exited -and $r.ExitCode -eq 0 -and ($versionTextOk -or ($text.Length -eq 0 -and $ver)))
        Exited = $r.Exited; ExitCode = $r.ExitCode; Output = $text; FileVersion = $ver
    }
}

$script:HarnessCmd = @'
@echo off
setlocal enabledelayedexpansion
set "LOG=%GTBOX_TEST_LOG%"
set "SETUP=%GTBOX_TEST_SETUP%"
set "APP=%GTBOX_TEST_APP%"
set "RESULT=%GTBOX_TEST_RESULT%"
echo [%date% %time%] harness installing 1.85.20 >> "%LOG%"
"%SETUP%" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART %GTBOX_TEST_CLOSE_FLAGS% /DIR="%APP%" /LOG="%LOG%.install.log"
set "RC=%ERRORLEVEL%"
echo [%date% %time%] installer exit code %RC% >> "%LOG%"
if "%RC%"=="0" (
  ping -n 2 127.0.0.1 >nul
  if exist "%APP%\GTBox.exe" (
    echo OK>"%RESULT%"
    echo [%date% %time%] harness: OK marker written; test harness does not relaunch GUI >> "%LOG%"
  ) else (
    echo FAIL_NOBINARY>"%RESULT%"
    echo [%date% %time%] GTBox.exe not found in %APP% >> "%LOG%"
  )
) else (
  echo FAIL %RC% >"%RESULT%"
  echo [%date% %time%] installer failed, old GTBox should remain present >> "%LOG%"
)
endlocal & exit /b %RC%
'@

function New-Harness([string]$ScenarioDir) {
    $h = Join-Path $ScenarioDir 'run-update-harness.cmd'
    [IO.File]::WriteAllText($h, $script:HarnessCmd.Replace("`r`n", "`n").Replace("`n", "`r`n"), (New-Object System.Text.ASCIIEncoding))
    return $h
}

function Invoke-UpdateAttempt {
    param([string]$ScenarioDir, [string]$TargetDir, [int]$TimeoutSeconds, [switch]$WithoutCloseFlags)
    $logs = Join-Path $ScenarioDir 'logs'
    $updates = Join-Path $ScenarioDir 'updates'
    New-Item -ItemType Directory -Force -Path $logs, $updates | Out-Null
    $logPath = Join-Path $logs 'update.log'
    $resultPath = Join-Path $updates 'update-result.txt'
    if (Test-Path -LiteralPath $resultPath) { Remove-Item -LiteralPath $resultPath -Force }
    $harness = New-Harness $ScenarioDir
    $envs = @{
        GTBOX_TEST_LOG = $logPath; GTBOX_TEST_SETUP = $script:InstallerSetup
        GTBOX_TEST_APP = $TargetDir; GTBOX_TEST_RESULT = $resultPath
        GTBOX_TEST_CLOSE_FLAGS = $(if ($WithoutCloseFlags) { '/NOCLOSEAPPLICATIONS' } else { '/CLOSEAPPLICATIONS /FORCECLOSEAPPLICATIONS' })
    }
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $r = Invoke-Captured -FilePath $env:ComSpec -Arguments ('/d /c ""{0}""' -f $harness) -TimeoutMs ($TimeoutSeconds * 1000) -Env $envs
    $sw.Stop()
    $marker = ''
    if (Test-Path -LiteralPath $resultPath) { $marker = ([IO.File]::ReadAllText($resultPath)).Trim() }
    return [pscustomobject]@{
        Exited = $r.Exited; ExitCode = $r.ExitCode; TimedOut = (-not $r.Exited); DurationSec = [math]::Round($sw.Elapsed.TotalSeconds, 2)
        Marker = $marker; ResultPath = $resultPath; LogPath = $logPath; InstallerLogPath = ($logPath + '.install.log')
        StdOut = $r.StdOut; StdErr = $r.StdErr; HarnessPath = $harness
    }
}

function Copy-Evidence([string]$Scenario, [string]$ScenarioDir, $Attempt, [string]$Extra = '') {
    $dest = Join-Path $EvidenceDir $Scenario
    New-Item -ItemType Directory -Force -Path $dest | Out-Null
    foreach ($pair in @(@($Attempt.LogPath, 'update.log'), @($Attempt.InstallerLogPath, 'update.install.log'), @($Attempt.ResultPath, 'update-result.txt'))) {
        if (Test-Path -LiteralPath $pair[0]) { Copy-Item -LiteralPath $pair[0] -Destination (Join-Path $dest $pair[1]) -Force }
    }
    if ($Extra) { [IO.File]::WriteAllText((Join-Path $dest 'notes.txt'), $Extra, (New-Object System.Text.UTF8Encoding($false))) }
}

function Add-Record {
    param([string]$Scenario, [string]$Status, [string]$Summary, [hashtable]$Data)
    $rec = [ordered]@{ scenario = $Scenario; status = $Status; summary = $Summary }
    foreach ($k in $Data.Keys) { $rec[$k] = $Data[$k] }
    [void]$script:Records.Add([pscustomobject]$rec)
    Write-Host ("[{0}] {1}：{2}" -f $Status, $Scenario, $Summary)
}

function Test-FailureOutcome {
    param([string]$Scenario, [string]$ScenarioDir, [string]$TargetDir, [string]$BeforeHash, $BeforeVer, $Attempt, [string]$ReasonTag = '')
    $exe = Join-Path $TargetDir 'GTBox.exe'
    $cli = Join-Path $TargetDir 'gtbox-cli.exe'
    $afterHash = Get-Sha256 $exe
    $afterVer = Get-FileVersionSafe $exe
    $run = Test-OldExeRuns $exe
    $rc = $Attempt.ExitCode
    $nonZero = $Attempt.Exited -and $rc -ne 0
    $markerOk = $nonZero -and ($Attempt.Marker -eq ("FAIL {0}" -f $rc))
    $preserved = ($BeforeHash -and $afterHash -and ($BeforeHash -eq $afterHash))
    $status = 'PASS'; $summary = ''
    if ($Attempt.TimedOut) {
        $status = 'FAIL'; $summary = "安装器超过 $TimeoutSeconds 秒未退出（可能弹 UI/等待），已终止本次启动的进程树；旧文件保留=$preserved"
    } elseif (-not $nonZero) {
        $status = 'FAIL'; $summary = "预期非零退出但实际 exit=$rc；旧文件保留=$preserved。Inno 未按该限制失败，需要复核限制是否生效。"
    } elseif (-not $markerOk) {
        $status = 'FAIL'; $summary = "exit=$rc 但 update-result.txt='$($Attempt.Marker)' 与生产 FAIL 标记不一致"
    } elseif (-not $preserved) {
        $status = 'FAIL'; $summary = "exit=$rc 且失败标记正确，但 GTBox.exe 哈希改变（旧版未保留）；自动回滚不足"
    } elseif (-not $run.Runnable) {
        $status = 'FAIL'; $summary = "exit=$rc、标记/哈希正确，但旧 exe --version 未正常退出/输出（Exited=$($run.Exited) Code=$($run.ExitCode)）"
    } else {
        $summary = "exit=$rc，结果标记 '$($Attempt.Marker)'，旧 GTBox.exe 哈希未变（v$afterVer），旧 exe --version 可运行"
    }
    if ($ReasonTag) { $summary = $ReasonTag + '；' + $summary }
    $notes = @(
        "场景：$Scenario", "状态：$status", "摘要：$summary",
        "Inno exit code：$rc（cmd exited=$($Attempt.Exited) timedOut=$($Attempt.TimedOut)）",
        "update-result.txt：$($Attempt.Marker)",
        "GTBox.exe 版本：before=$BeforeVer after=$afterVer",
        "GTBox.exe SHA256：before=$BeforeHash after=$afterHash",
        "旧 exe --version：Exited=$($run.Exited) ExitCode=$($run.ExitCode) Output=$($run.Output)",
        "自动回滚：Inno 非零退出后旧 exe 哈希是否保留=$preserved（仅按文件结果认定，不推断 Inno 内部机制）",
        "显式回滚：本测试包为已提交 1.85.20，新恢复入口尚待主代理构建后验证；本次记为 UNVERIFIED",
        "update.log：$($Attempt.LogPath)", "Inno LOG：$($Attempt.InstallerLogPath)"
    ) -join "`r`n"
    Copy-Evidence $Scenario $ScenarioDir $Attempt $notes
    Add-Record -Scenario $Scenario -Status $status -Summary $summary -Data @{
        innoExitCode = $rc; commandExited = $Attempt.Exited; timedOut = $Attempt.TimedOut; durationSec = $Attempt.DurationSec
        updateResultMarker = $Attempt.Marker; markerCorrect = $markerOk
        exeVersionBefore = $BeforeVer; exeVersionAfter = $afterVer
        exeShaBefore = $BeforeHash; exeShaAfter = $afterHash; oldExePreserved = $preserved
        oldExeRuns = $run.Runnable; oldExeVersionOutput = $run.Output
        autoRollbackObserved = $(if ($nonZero -and $preserved) { 'old-binary-retained' } else { 'not-observed' })
        explicitRollbackAvailable = 'UNVERIFIED (new restore feature not in prebuilt 1.85.20)'
        evidenceDirectory = (Join-Path $EvidenceDir $Scenario); notes = $notes
    }
}

try {
    Write-Host "仓库：$script:RepoRoot"
    Write-Host "安装包：$SetupPath"
    Write-Host "隔离工作目录：$WorkRoot"
    Write-Host "证据目录：$EvidenceDir"

    # 生产源码静态断言：更新脚本失败/成功标记仍在（不替代构建后自测，只防测试 harness 与源码漂移）。
    $src = [IO.File]::ReadAllText((Join-Path $script:RepoRoot 'src\GTBox.App\UpdateService.cs'))
    $staticMarkers = $src.Contains('echo FAIL %RC% >"%RESULT%"') -and $src.Contains('echo OK>"%RESULT%"') -and
                     $src.Contains('echo FAIL_NOBINARY>"%RESULT%"') -and $src.Contains('certutil -hashfile')
    [IO.File]::WriteAllText((Join-Path $EvidenceDir 'static-source-check.txt'),
        ("生产 UpdateService.cs 包含 FAIL/OK/FAIL_NOBINARY 标记与 certutil 恢复校验：{0}" -f $staticMarkers), (New-Object System.Text.UTF8Encoding($false)))
    if (-not $staticMarkers) { Write-Warning '生产 UpdateService.cs 的标记/恢复关键字静态断言未通过，请检查源码是否被改动。' }

    # ── 场景 1：正常安装成功对照（同时作为失败场景的旧版本基线） ──
    $successDir = Join-Path $WorkRoot '01-success'
    $successTarget = Join-Path $successDir '中文 路径\GTBox 安装'
    New-Item -ItemType Directory -Force -Path $successTarget | Out-Null
    $att = Invoke-UpdateAttempt -ScenarioDir $successDir -TargetDir $successTarget -TimeoutSeconds $TimeoutSeconds
    $exe = Join-Path $successTarget 'GTBox.exe'
    $ver = Get-FileVersionSafe $exe
    $hashSuccess = Get-Sha256 $exe
    $runSuccess = Test-OldExeRuns $exe
    $okSuccess = ($att.Exited -and $att.ExitCode -eq 0 -and $att.Marker -eq 'OK' -and $hashSuccess -and $ver -and $runSuccess.Runnable)
    $status1 = if ($okSuccess) { 'PASS' } else { 'FAIL' }
    $sum1 = "exit=$($att.ExitCode)，标记 '$($att.Marker)'，GTBox.exe v$ver，--version 可运行=$($runSuccess.Runnable)"
    $notes1 = "正常成功路径对照：安装到 $successTarget；sha256=$hashSuccess；version=$ver；--version Output=$($runSuccess.Output)；证据含 update.log / update.install.log / update-result.txt"
    Copy-Evidence '01-success' $successDir $att $notes1
    Add-Record -Scenario 'success_control' -Status $status1 -Summary $sum1 -Data @{
        innoExitCode = $att.ExitCode; commandExited = $att.Exited; timedOut = $att.TimedOut; durationSec = $att.DurationSec
        updateResultMarker = $att.Marker; markerCorrect = ($att.Marker -eq 'OK'); exeVersionAfter = $ver; exeSha256 = $hashSuccess
        oldExeRuns = $runSuccess.Runnable; explicitRollbackAvailable = 'UNVERIFIED (new restore feature not in prebuilt 1.85.20)'
        evidenceDirectory = (Join-Path $EvidenceDir '01-success'); notes = $notes1
    }

    # ── 场景 2：只读/无写权 ACL 目标目录 ──
    $roDir = Join-Path $WorkRoot '02-readonly-acl'
    $roTarget = Join-Path $roDir '只读目标\GTBox 安装'
    New-Item -ItemType Directory -Force -Path $roDir | Out-Null
    Copy-Item -LiteralPath $successTarget -Destination $roTarget -Recurse -Force
    $roExe = Join-Path $roTarget 'GTBox.exe'; $roCli = Join-Path $roTarget 'gtbox-cli.exe'
    $beforeHash2 = Get-Sha256 $roExe; $beforeCli2 = Get-Sha256 $roCli; $beforeVer2 = Get-FileVersionSafe $roExe
    $aclProbeWritable = $true
    try {
        $script:DeniedAclDir = $roTarget
        & icacls.exe $roTarget /deny ("*{0}:(OI)(CI)(WD,AD,WEA,WA,DE,DC)" -f $script:UserSid) /Q | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "icacls /deny 失败，exit=$LASTEXITCODE" }
        # 只读属性也一并加上，覆盖“只读文件”语义；icacls 仍是主要写入限制。
        & attrib.exe +R (Join-Path $roTarget 'GTBox.exe') (Join-Path $roTarget 'gtbox-cli.exe') | Out-Null
        try { [IO.File]::WriteAllText((Join-Path $roTarget 'write-probe.tmp'), 'probe'); $aclProbeWritable = $true }
        catch { $aclProbeWritable = $false }
    } catch {
        $aclProbeWritable = $true
        Write-Warning ("设置 ACL 失败：" + $_.Exception.Message)
    }
    $att2 = $null
    try {
        if ($aclProbeWritable) {
            Add-Record -Scenario 'readonly_acl' -Status 'UNVERIFIED' -Summary '无法对隔离目标目录建立有效拒绝写 ACL（write probe 仍成功），未执行安装，避免误判。' -Data @{ evidenceDirectory = $EvidenceDir; explicitRollbackAvailable = 'UNVERIFIED' }
        } else {
            $att2 = Invoke-UpdateAttempt -ScenarioDir $roDir -TargetDir $roTarget -TimeoutSeconds $TimeoutSeconds
            $cliAfter2 = Get-Sha256 $roCli
            $tag = if ($beforeCli2 -ne $cliAfter2) { '注意：gtbox-cli.exe 哈希已变化' } else { '' }
            Test-FailureOutcome -Scenario 'readonly_acl' -ScenarioDir $roDir -TargetDir $roTarget -BeforeHash $beforeHash2 -BeforeVer $beforeVer2 -Attempt $att2 -ReasonTag $tag
        }
    } finally {
        # 恢复本测试创建的 ACL 与只读属性，确保临时目录可清理。
        try { & icacls.exe $roTarget /remove:d ("*{0}" -f $script:UserSid) /T /C /Q | Out-Null } catch { }
        try { & icacls.exe $roTarget /grant ("*{0}:(OI)(CI)F" -f $script:UserSid) /T /C /Q | Out-Null } catch { }
        try { & attrib.exe -R (Join-Path $roTarget '*') /S /D | Out-Null } catch { }
        $script:DeniedAclDir = $null
    }

    # ── 场景 3：安装时关键 exe 被另一个进程占用（本测试进程自身持有不允许写入/删除的句柄） ──
    $lockDir2 = Join-Path $WorkRoot '03-locked-exe'
    $lockTarget = Join-Path $lockDir2 '被占用目标\GTBox 安装'
    New-Item -ItemType Directory -Force -Path $lockDir2 | Out-Null
    Copy-Item -LiteralPath $successTarget -Destination $lockTarget -Recurse -Force
    $lockExe = Join-Path $lockTarget 'GTBox.exe'; $lockCli = Join-Path $lockTarget 'gtbox-cli.exe'
    $beforeHash3 = Get-Sha256 $lockExe; $beforeCli3 = Get-Sha256 $lockCli; $beforeVer3 = Get-FileVersionSafe $lockExe
    $fsMain = $null; $fsCli = $null
    try {
        $fsMain = [IO.File]::Open($lockExe, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
        $fsCli = [IO.File]::Open($lockCli, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
        # 持锁者是本测试进程；安装包 [Setup] 默认 CloseApplications=yes，若不加 /NOCLOSEAPPLICATIONS，Restart Manager 会强制终止本 PowerShell，
        # 测试无法继续采集结果。因此该场景加 /NOCLOSEAPPLICATIONS，其余静默/目录/日志参数与生产相同，用来测真实 Inno 文件占用失败。
        $att3 = Invoke-UpdateAttempt -ScenarioDir $lockDir2 -TargetDir $lockTarget -TimeoutSeconds $TimeoutSeconds -WithoutCloseFlags
        $cliAfter3 = Get-Sha256 $lockCli
        $tag3 = '本场景使用 /NOCLOSEAPPLICATIONS（防止 Restart Manager 终止持锁的测试进程；其余参数与生产一致）'
        if ($beforeCli3 -ne $cliAfter3) { $tag3 += '；注意：gtbox-cli.exe 哈希已变化' }
    } finally {
        if ($fsMain) { $fsMain.Dispose() }
        if ($fsCli) { $fsCli.Dispose() }
    }
    Test-FailureOutcome -Scenario 'locked_exe' -ScenarioDir $lockDir2 -TargetDir $lockTarget -BeforeHash $beforeHash3 -BeforeVer $beforeVer3 -Attempt $att3 -ReasonTag $tag3

    # ── 场景 4：磁盘不足（依赖小卷/目录配额，未在本机隔离执行） ──
    Add-Record -Scenario 'disk_full' -Status 'UNVERIFIED' -Summary '未执行：当前环境未提供可安全耗尽的小卷/目录配额；不伪造结果。可在一次性隔离卷上用磁盘配额或小 VHD 复测。' -Data @{
        innoExitCode = $null; updateResultMarker = $null; autoRollbackObserved = 'UNVERIFIED'; explicitRollbackAvailable = 'UNVERIFIED'
        evidenceDirectory = $EvidenceDir
    }
}
catch {
    Write-Error ("测试脚本异常：" + $_.Exception.Message + " @ " + $_.ScriptStackTrace)
    $script:ScriptError = $_.Exception.Message
}
finally {
    # 防御性恢复 ACL/属性（即使上面中途异常）。
    if ($script:DeniedAclDir) {
        try { & icacls.exe $script:DeniedAclDir /remove:d ("*{0}" -f $script:UserSid) /T /C /Q | Out-Null } catch { }
        try { & icacls.exe $script:DeniedAclDir /grant ("*{0}:(OI)(CI)F" -f $script:UserSid) /T /C /Q | Out-Null } catch { }
        try { & attrib.exe -R (Join-Path $script:DeniedAclDir '*') /S /D | Out-Null } catch { }
    }
    $summaryObj = [ordered]@{
        generatedAt = (Get-Date).ToString('o'); setupPath = $SetupPath; workRoot = $WorkRoot; evidenceDir = $EvidenceDir
        staticSourceCheck = $staticMarkers; records = @($script:Records)
        scriptError = $script:ScriptError
    }
    $jsonPath = Join-Path $EvidenceDir 'result.json'
    $summaryObj | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $jsonPath -Encoding UTF8
    $lines = New-Object System.Collections.ArrayList
    [void]$lines.Add("GTBox 真实 Inno 更新失败场景测试 · $stamp")
    [void]$lines.Add("Setup：$SetupPath")
    [void]$lines.Add("隔离工作目录：$WorkRoot")
    [void]$lines.Add("生产脚本标记/恢复关键字静态断言：$staticMarkers")
    foreach ($r in $script:Records) {
        [void]$lines.Add(("[{0}] {1}：{2}" -f $r.status, $r.scenario, $r.summary))
    }
    if ($script:ScriptError) { [void]$lines.Add("脚本异常：" + $script:ScriptError) }
    $summaryText = ($lines -join "`r`n")
    [IO.File]::WriteAllText((Join-Path $EvidenceDir 'summary.txt'), $summaryText, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host "`n===== 汇总 ====="
    Write-Host $summaryText
    Write-Host "证据：$EvidenceDir"
    Write-Host "结果 JSON：$jsonPath"

    if (-not $KeepWork) {
        for ($i = 0; $i -lt 5; $i++) {
            try { if (Test-Path -LiteralPath $WorkRoot) { Remove-Item -LiteralPath $WorkRoot -Recurse -Force -ErrorAction Stop }; break }
            catch { Start-Sleep -Milliseconds 800 }
        }
        if (Test-Path -LiteralPath $WorkRoot) { Write-Warning "临时目录未能完全删除，请手工检查：$WorkRoot" }
    }
}

if ($script:ScriptError) { exit 2 }
if (@($script:Records | Where-Object { $_.status -eq 'FAIL' }).Count -gt 0) { exit 1 }
exit 0
