#requires -Version 5.1
<#
.SYNOPSIS
  GTBox 自动更新端到端隔离演练（真实 GUI 触发 → 下载/校验 → wscript → cmd → Inno 静默安装 → 重启 → pending/result 收尾）。

.DESCRIPTION
  只做隔离演练：
    * 绝不启动真实游戏，绝不读写 H:\Game\Other\GTBox 及其 data。
    * 不修改 GTBox 生产源码/现有构建产物；只写入本脚本和 -WorkRoot（默认 E:\Downloads\DeepSeek\update-e2e）下的临时目录/结果。
    * 只结束本脚本自己启动并记录了路径的 GTBox / cmd / wscript / Inno / 探针进程；不会结束其他无关 GTBox 进程。
    * 默认旧版取已有安装测试副本（-OldInstallDir），新版本取 dist 里版本号最高的 GTBox-<ver>-Setup.exe。
    * 场景：
        S1 旧版 1.85.10 更新器 + ASCII 路径（真实 Inno）              目标：PASS
        S2 旧版 1.85.10 更新器 + 中文和空格路径（真实 Inno）          目标：若旧版缺陷仍在则 FAIL（真实问题证据），若已修好则 PASS
        S3 当前源码构建的“降版本新更新器”+ 中文和空格路径（真实 Inno） 目标：PASS（UNVERIFIED 若无法构建）
        S4 正式新版自动更新到“更高版本号”，但源 Setup 实际是当前版本   目标：PASS（安装成功但版本不匹配时不得误报成功，应提示失败）
        S5 正式新版 + 假 Setup（真实可执行文件返回 5）                 目标：PASS（update-result.txt=FAIL 5，重启后提示失败；Inno 部分由假程序替代，备注说明）
        S6 正式新版 + 真实 Setup 但清单 sha256 错误                    目标：PASS（拒绝下载/校验，不产生 pending，不启动安装器，明确报错）
        S7 可选：若 dist 存在高于 1.85.10 且低于目标版的官方构建，则用该官方构建更新到目标版（中文路径，真实 Inno）
  依赖：Windows PowerShell 5.1+、Python 3（被测机已安装）、.NET SDK（仅 S3/S7 需要构建缓存时）、.NET Framework csc.exe（仅 S5 编译假安装器）。
  不依赖截图/视觉验收：通过 UI Automation 读取对话框文本并 Invoke 按钮，结合 HTTP 访问日志、进程观测、安装日志、文件哈希/版本/标记文件判定。

.PARAMETER RepoRoot
  GTBox 仓库根目录，默认 E:\Downloads\DeepSeek\GTBox。

.PARAMETER WorkRoot
  隔离输出根目录，默认 E:\Downloads\DeepSeek\update-e2e；所有临时目录/证据都在其 runs\<runId> 下。

.PARAMETER OldInstallDir
  旧版安装副本来源目录（含 GTBox.exe / unins000.exe），默认 E:\Downloads\DeepSeek\GTBox-1.85.10-installtest。

.PARAMETER SetupPath
  可选：显式指定新版本 Setup.exe；默认自动选取 dist 下版本最高的 GTBox-<x.y.z>-Setup.exe。

.PARAMETER SkipOldAscii / SkipOldChinese / SkipNewUpdatedBuild / SkipNewFailurePaths
  跳过对应场景（被跳过的场景会在结果中记为 UNVERIFIED 并写明 skipped，不伪造 PASS）。

.EXAMPLE
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File E:\Downloads\DeepSeek\GTBox\tools\update-e2e-isolated.ps1
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = 'E:\Downloads\DeepSeek\GTBox',
    [string]$WorkRoot = 'E:\Downloads\DeepSeek\update-e2e',
    [string]$OldInstallDir = 'E:\Downloads\DeepSeek\GTBox-1.85.10-installtest',
    [string]$SetupPath = '',
    [switch]$SkipOldAscii,
    [switch]$SkipOldChinese,
    [switch]$SkipNewUpdatedBuild,
    [switch]$SkipNewFailurePaths,
    [switch]$SkipOfficialSuccess
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

# ============================================================================
# 基础工具
# ============================================================================
function Write-Utf8File {
    param([string]$Path, [string]$Text)
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void](New-Item -ItemType Directory -Path $dir -Force) }
    [IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($false)))
}

function Read-Utf8File {
    param([string]$Path)
    # 以 FileShare.ReadWrite 打开：python http.server 在运行期间仍持有 stderr 日志的写句柄，
    # 用 File.ReadAllText（只共享 Read）会因共享冲突读不到访问日志，导致“HTTP 200”检查误判。
    $fs = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
    $sr = $null
    try {
        $sr = New-Object System.IO.StreamReader($fs, [Text.Encoding]::UTF8, $true)
        return $sr.ReadToEnd()
    } finally {
        if ($sr) { $sr.Dispose() }
        $fs.Dispose()
    }
}

function Save-JsonFile {
    param([string]$Path, $Object, [int]$Depth = 12)
    Write-Utf8File -Path $Path -Text ($Object | ConvertTo-Json -Depth $Depth)
}

function Get-FileSha256 {
    param([string]$Path)
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Link-Or-CopyFile {
    param([string]$Source, [string]$Destination)
    try {
        if (Test-Path -LiteralPath $Destination) { Remove-Item -LiteralPath $Destination -Force }
        [void](New-Item -ItemType HardLink -Path $Destination -Target $Source -ErrorAction Stop)
    } catch {
        Copy-Item -LiteralPath $Source -Destination $Destination -Force
    }
}

function Get-ExeVersion3 {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return '' }
    $fv = (Get-Item -LiteralPath $Path).VersionInfo.FileVersion
    if ($fv -match '(\d+)\.(\d+)\.(\d+)') { return ('{0}.{1}.{2}' -f $Matches[1], $Matches[2], $Matches[3]) }
    return ''
}

function Get-NextPatchVersion {
    param([string]$Version3)
    $v = [version]$Version3
    return ('{0}.{1}.{2}' -f $v.Major, $v.Minor, ($v.Build + 1))
}

function Get-PrevPatchVersion {
    param([string]$Version3)
    $v = [version]$Version3
    if ($v.Build -le 0) { throw "版本 $Version3 无法再降一个 patch 作为基线" }
    return ('{0}.{1}.{2}' -f $v.Major, $v.Minor, ($v.Build - 1))
}

function Get-FreeTcpPort {
    $listener = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, 0)
    $listener.Start()
    $port = ([System.Net.IPEndPoint]$listener.LocalEndpoint).Port
    $listener.Stop()
    return [int]$port
}

function Get-Check {
    param([string]$Name, [bool]$Ok, [string]$Detail = '')
    return [ordered]@{ name = $Name; ok = [bool]$Ok; detail = $Detail }
}

function Add-Check {
    param($List, [string]$Name, [bool]$Ok, [string]$Detail = '')
    $List.Add((Get-Check -Name $Name -Ok $Ok -Detail $Detail)) | Out-Null
}

function Get-ChecksStatus {
    param($Checks)
    if ($null -eq $Checks -or @($Checks).Count -eq 0) { return 'FAIL' }
    $bad = @($Checks | Where-Object { $_.ok -ne $true })
    if ($bad.Count -eq 0) { return 'PASS' }
    return 'FAIL'
}

function New-ScenarioResult {
    param([string]$Name, [string]$Title, [string]$Status, $Checks, [string]$Notes, [string]$EvidenceDir, [double]$DurationSec)
    return [ordered]@{
        name        = $Name
        title       = $Title
        status      = $Status
        checks      = @($Checks)
        notes       = $Notes
        evidenceDir = $EvidenceDir
        durationSec = [math]::Round($DurationSec, 1)
    }
}

# ============================================================================
# 本地静态 HTTP 更新源（Python http.server，仅 127.0.0.1）
# ============================================================================
function Start-StaticServer {
    param([string]$WwwDir, [string]$LogDir)
    $pyCmd = Get-Command python.exe -ErrorAction SilentlyContinue
    if ($null -eq $pyCmd) { $pyCmd = Get-Command py.exe -ErrorAction SilentlyContinue }
    if ($null -eq $pyCmd) { throw '找不到 python.exe / py.exe，无法启动本地静态 HTTP 更新源' }
    [void](New-Item -ItemType Directory -Path $LogDir -Force)
    $port = Get-FreeTcpPort
    $stdout = Join-Path $LogDir 'http.stdout.log'
    $stderr = Join-Path $LogDir 'http.stderr.log'
    $argList = @('-u', '-m', 'http.server', "$port", '--bind', '127.0.0.1', '--directory', "`"$WwwDir`"")
    $proc = Start-Process -FilePath $pyCmd.Source -ArgumentList $argList -PassThru -WindowStyle Hidden -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    $ready = $false
    for ($i = 0; $i -lt 50; $i++) {
        if ($proc.HasExited) { break }
        try {
            $client = New-Object System.Net.Sockets.TcpClient
            $client.Connect('127.0.0.1', $port)
            $client.Close()
            $ready = $true
            break
        } catch { Start-Sleep -Milliseconds 200 }
    }
    if (-not $ready) {
        try { if (-not $proc.HasExited) { Stop-Process -Id $proc.Id -Force } } catch { }
        throw "本地 HTTP 服务器启动失败（端口 $port），详见 $stderr"
    }
    return [pscustomobject]@{ Process = $proc; Pid = [int]$proc.Id; Port = [int]$port; Stdout = $stdout; Stderr = $stderr; PythonPath = $pyCmd.Source }
}

function Stop-StaticServer {
    param($Server)
    if ($null -eq $Server) { return }
    try {
        $proc = Get-Process -Id $Server.Pid -ErrorAction SilentlyContinue
        if ($proc -and -not $proc.HasExited) { Stop-Process -Id $Server.Pid -Force -ErrorAction SilentlyContinue }
    } catch { }
}

# ============================================================================
# 隔离安装目录与设置
# ============================================================================
function Copy-OldInstall {
    param([string]$AppDir, [string]$OldSource, [string]$ExeOverride = '')
    [void](New-Item -ItemType Directory -Path $AppDir -Force)
    [void](New-Item -ItemType Directory -Path (Join-Path $AppDir 'data\logs') -Force)
    foreach ($f in @('GTBox.exe', 'gtbox-cli.exe', 'unins000.exe', 'unins000.dat', 'README.md', 'checksums.txt', '安装说明.txt')) {
        $src = Join-Path $OldSource $f
        if (Test-Path -LiteralPath $src) { Copy-Item -LiteralPath $src -Destination (Join-Path $AppDir $f) -Force }
    }
    if (-not (Test-Path -LiteralPath (Join-Path $AppDir 'unins000.exe'))) {
        throw "旧版来源目录缺少 unins000.exe（安装版判定需要）：$OldSource"
    }
    if ($ExeOverride) {
        Copy-Item -LiteralPath $ExeOverride -Destination (Join-Path $AppDir 'GTBox.exe') -Force
    }
}

function Write-IsolatedSettings {
    param([string]$AppDir, [string]$FeedUrl)
    $settings = [ordered]@{
        Version            = 1
        SourceLang         = 'ja'
        TargetLang         = 'zh-CN'
        ProviderId         = 'mymemory'
        Concurrency        = 3
        RetryCount         = 5
        WindowWidth        = 1234
        WindowHeight       = 777
        UpdateFeedUrl      = $FeedUrl
        UpdateAutoCheck    = $true
        UpdateSkippedVersion = ''
        UpdateLastCheck    = ''
        LastGameId         = ''
    }
    Write-Utf8File -Path (Join-Path $AppDir 'data\settings.json') -Text ($settings | ConvertTo-Json -Depth 5)
}

function Read-SettingsSnapshot {
    param([string]$AppDir)
    $path = Join-Path $AppDir 'data\settings.json'
    if (-not (Test-Path -LiteralPath $path)) { return $null }
    try { return (Read-Utf8File -Path $path) | ConvertFrom-Json } catch { return $null }
}

function Test-SettingsPreserved {
    param([string]$AppDir, [string]$FeedUrl)
    $s = Read-SettingsSnapshot -AppDir $AppDir
    if ($null -eq $s) { return $false }
    return ([int]$s.Concurrency -eq 3) -and ([int]$s.RetryCount -eq 5) -and ([int]$s.WindowWidth -eq 1234) -and ([int]$s.WindowHeight -eq 777) -and ($s.UpdateFeedUrl -eq $FeedUrl)
}

# ============================================================================
# 进程观测（只针对当前场景目录 token，不碰其他进程）
# ============================================================================
function Get-UpdateChainProcesses {
    param([string]$Token, [int]$ServerPid = 0)
    $out = @()
    try { $list = Get-CimInstance Win32_Process -ErrorAction SilentlyContinue } catch { return @() }
    foreach ($p in @($list)) {
        if ([int]$p.ProcessId -eq $ServerPid -or [int]$p.ProcessId -eq $PID) { continue }
        $n = [string]$p.Name
        if ($n -notmatch '^(GTBox\.exe|wscript\.exe|cmd\.exe|GTBox-[0-9\.]+-Setup\.exe|FakeSetup\.exe)$') { continue }
        $cmd = [string]$p.CommandLine
        $exe = [string]$p.ExecutablePath
        $hit = $false
        if ($cmd -and $cmd.IndexOf($Token, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $hit = $true }
        if (-not $hit -and $exe -and $exe.IndexOf($Token, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $hit = $true }
        if ($hit) { $out += $p }
    }
    return @($out)
}

function Update-Observations {
    param($Ctx)
    $now = (Get-Date).ToString('o')
    foreach ($p in @(Get-UpdateChainProcesses -Token $Ctx.ScenarioDir -ServerPid $Ctx.Server.Pid)) {
        $id = [int]$p.ProcessId
        if (-not $Ctx.State.Processes.ContainsKey($id)) {
            $created = ''
            try { if ($p.CreationDate) { $created = ([datetime]$p.CreationDate).ToString('o') } } catch { }
            $Ctx.State.Processes[$id] = [ordered]@{
                pid            = $id
                name           = [string]$p.Name
                parentPid      = [int]$p.ParentProcessId
                created        = $created
                commandLine    = [string]$p.CommandLine
                executablePath = [string]$p.ExecutablePath
                firstObserved  = $now
                lastObserved   = $now
            }
        } else {
            $Ctx.State.Processes[$id].lastObserved = $now
        }
    }
}

function Get-GTBoxProcessAtPath {
    param([string]$Path)
    if (-not $Path) { return $null }
    $full = [IO.Path]::GetFullPath($Path)
    foreach ($p in @(Get-Process -Name GTBox -ErrorAction SilentlyContinue)) {
        try { if ([IO.Path]::GetFullPath($p.Path) -ieq $full) { return $p } } catch { }
    }
    return $null
}

function Stop-ScenarioOwnedProcesses {
    param($Ctx)
    $stopped = @()
    if ($null -eq $Ctx) { return @() }
    $prefix = [IO.Path]::GetFullPath($Ctx.ScenarioDir).TrimEnd('\') + '\'
    # 反复扫描 12 轮（约 4 秒）：自动检查可能在清理刚开始时又拉起一轮更新脚本/重启进程，需要把新出现的自家进程一并收掉。
    # 判定只依据“可执行文件位于当前场景目录”或“命令行引用当前场景目录”，不会碰其他 GTBox / 用户进程。
    foreach ($round in 1..12) {
        foreach ($p in @(Get-Process -Name GTBox -ErrorAction SilentlyContinue)) {
            try {
                $path = [IO.Path]::GetFullPath($p.Path)
                if ($path.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
                    Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
                    $tag = "GTBox(pid=$($p.Id))"
                    if ($stopped -notcontains $tag) { $stopped += $tag }
                }
            } catch { }
        }
        foreach ($cp in @(Get-UpdateChainProcesses -Token $Ctx.ScenarioDir -ServerPid $Ctx.Server.Pid)) {
            if ([string]$cp.Name -ieq 'GTBox.exe') { continue }
            Stop-Process -Id ([int]$cp.ProcessId) -Force -ErrorAction SilentlyContinue
            $tag = "$($cp.Name)(pid=$($cp.ProcessId))"
            if ($stopped -notcontains $tag) { $stopped += $tag }
        }
        Start-Sleep -Milliseconds 350
    }
    if ($Ctx.Server) { Stop-StaticServer -Server $Ctx.Server }
    return @($stopped)
}

# ============================================================================
# UI Automation：读取并点击 ThemedDialog 的 OkButton
# ============================================================================
function Find-UiByAutomationId {
    param($Root, [string]$AutomationId)
    try {
        $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $AutomationId)
        return $Root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
    } catch { return $null }
}

function Get-UiButtonDialogs {
    param([int]$ProcessId)
    $out = New-Object System.Collections.ArrayList
    try {
        $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $ProcessId)
        $wins = [System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children, $cond)
        foreach ($w in $wins) {
            try {
                $ok = Find-UiByAutomationId -Root $w -AutomationId 'OkButton'
                if ($null -eq $ok) { continue }
                $msgEl = Find-UiByAutomationId -Root $w -AutomationId 'MessageText'
                $titleEl = Find-UiByAutomationId -Root $w -AutomationId 'TitleText'
                $msg = ''; if ($msgEl) { $msg = [string]$msgEl.Current.Name }
                $title = ''; if ($titleEl) { $title = [string]$titleEl.Current.Name }
                $o = New-Object PSObject -Property @{ Title = $title; Message = $msg; ButtonName = [string]$ok.Current.Name; Element = $ok }
                $out.Add($o) | Out-Null
            } catch { }
        }
    } catch { }
    return $out.ToArray()
}

function Watch-UpdateDialogs {
    param(
        [int]$ProcId,
        [System.Collections.ArrayList]$DialogLog,
        [int]$TimeoutSec = 90,
        [switch]$StopAfterAck
    )
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    $seen = @{}
    $confirmClicked = $false
    $ackClicked = $false
    while ((Get-Date) -lt $deadline) {
        $proc = Get-Process -Id $ProcId -ErrorAction SilentlyContinue
        $dialogs = @(Get-UiButtonDialogs -ProcessId $ProcId)
        foreach ($d in $dialogs) {
            $sig = "$($d.Title)|$($d.ButtonName)|$($d.Message)"
            $now = Get-Date
            if ($seen.ContainsKey($sig) -and ($now - $seen[$sig]).TotalSeconds -lt 5) { continue }
            $entry = [ordered]@{
                time    = $now.ToString('o')
                pid     = $ProcId
                title   = [string]$d.Title
                message = [string]$d.Message
                button  = [string]$d.ButtonName
                action  = 'pending'
                error   = ''
            }
            $DialogLog.Add($entry) | Out-Null
            try {
                $invoke = $d.Element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
                $invoke.Invoke()
                $entry['action'] = 'invoked'
                $seen[$sig] = $now
                if ($d.ButtonName -eq '确定' -and $d.Message -match '发现新版本') { $confirmClicked = $true }
                elseif ($d.ButtonName -eq '知道了') { $ackClicked = $true }
                break
            } catch {
                $entry['action'] = 'invoke_failed'
                $entry['error'] = [string]$_.Exception.Message
                [void]$seen.Remove($sig)
            }
        }
        if (-not $proc) {
            return [pscustomobject]@{ OldExited = $true; ConfirmClicked = $confirmClicked; AckClicked = $ackClicked; TimedOut = $false }
        }
        if ($StopAfterAck -and $ackClicked) {
            return [pscustomobject]@{ OldExited = $false; ConfirmClicked = $confirmClicked; AckClicked = $ackClicked; TimedOut = $false }
        }
        Start-Sleep -Milliseconds 250
    }
    $alive = [bool](Get-Process -Id $ProcId -ErrorAction SilentlyContinue)
    return [pscustomobject]@{ OldExited = (-not $alive); ConfirmClicked = $confirmClicked; AckClicked = $ackClicked; TimedOut = $true }
}

function Test-DialogLogged {
    param($Ctx, [string]$ButtonRegex, [string]$MessageRegex, [string]$Action = 'invoked')
    foreach ($d in @($Ctx.DialogLog)) {
        if ($d.action -eq $Action -and ([string]$d.button) -match $ButtonRegex -and ([string]$d.message) -match $MessageRegex) { return $true }
    }
    return $false
}

function Get-DialogMessageLogged {
    param($Ctx, [string]$ButtonRegex, [string]$MessageRegex, [string]$Action = 'invoked')
    $found = @()
    foreach ($d in @($Ctx.DialogLog)) {
        if ($d.action -eq $Action -and ([string]$d.button) -match $ButtonRegex -and ([string]$d.message) -match $MessageRegex) { $found += [string]$d.message }
    }
    return ($found -join "`n---`n")
}

# ============================================================================
# 应用日志与快照
# ============================================================================
function Get-AppLogText {
    param($Ctx)
    $dir = Join-Path $Ctx.AppDir 'data\logs'
    if (-not (Test-Path -LiteralPath $dir)) { return '' }
    $sb = New-Object System.Text.StringBuilder
    foreach ($f in @(Get-ChildItem -LiteralPath $dir -Filter 'gtbox-*.log' -File -ErrorAction SilentlyContinue | Sort-Object Name)) {
        try { [void]$sb.AppendLine((Read-Utf8File -Path $f.FullName)) } catch { }
    }
    return $sb.ToString()
}

function Get-CapturedMarkerText {
    param($Ctx)
    if ($Ctx.Snapshots.ContainsKey('update-result.txt')) { return [string]$Ctx.Snapshots['update-result.txt'] }
    return ''
}

function Save-UpdateSnapshots {
    param($Ctx)
    $upd = Join-Path $Ctx.AppDir 'data\updates'
    if (-not (Test-Path -LiteralPath $upd)) { return }
    # 1.85.20+：pending.json 仍在 updates 根，但 Setup/cmd/vbs/update-result.txt 移入 updates\attempts\<guid>\。
    # 旧版（<=1.85.19）与旧 pending 没有 AttemptDir/ResultPath：继续按 updates 根下固定路径读取。
    $pendingObj = $null
    $pPending = Join-Path $upd 'pending.json'
    if (Test-Path -LiteralPath $pPending) {
        try {
            $content = Read-Utf8File -Path $pPending
            if (-not $Ctx.Snapshots.ContainsKey('pending.json') -or [string]$Ctx.Snapshots['pending.json'] -ne $content) {
                $idx = 0
                if ($Ctx.Snapshots.ContainsKey('pending.json.count')) { $idx = [int]$Ctx.Snapshots['pending.json.count'] }
                $idx++
                $Ctx.Snapshots['pending.json.count'] = $idx
                $Ctx.Snapshots['pending.json'] = $content
                $dest = Join-Path $Ctx.SnapshotsDir ("pending.json.observed-{0}.txt" -f $idx)
                Write-Utf8File -Path $dest -Text $content
                $Ctx.Snapshots['pending.json.lastFile'] = $dest
            }
            $pendingObj = $content | ConvertFrom-Json
        } catch { }
    }
    $attemptDirs = @()
    $resultCandidates = @()
    $legacyResult = Join-Path $upd 'update-result.txt'
    $resultCandidates += $legacyResult
    if ($pendingObj) {
        if ($pendingObj.PSObject.Properties.Name -contains 'AttemptDir' -and $pendingObj.AttemptDir) { $attemptDirs += [string]$pendingObj.AttemptDir }
        if ($pendingObj.PSObject.Properties.Name -contains 'ResultPath' -and $pendingObj.ResultPath) { $resultCandidates += [string]$pendingObj.ResultPath }
        if ($pendingObj.AttemptDir) { $resultCandidates += (Join-Path ([string]$pendingObj.AttemptDir) 'update-result.txt') }
    }
    $attemptsRoot = Join-Path $upd 'attempts'
    if (Test-Path -LiteralPath $attemptsRoot) {
        foreach ($d in @(Get-ChildItem -LiteralPath $attemptsRoot -Directory -ErrorAction SilentlyContinue)) {
            if ($attemptDirs -notcontains $d.FullName) { $attemptDirs += $d.FullName }
            $rp = Join-Path $d.FullName 'update-result.txt'
            if ($resultCandidates -notcontains $rp) { $resultCandidates += $rp }
        }
    }
    # 结果标记：先读 attempt 目录内的 ResultPath 与 attempts\*\update-result.txt，再回落根下旧固定路径；只采纳非空内容。
    $latestMarker = ''
    foreach ($rp in $resultCandidates) {
        if (-not (Test-Path -LiteralPath $rp)) { continue }
        try {
            $c = Read-Utf8File -Path $rp
            if ($c.Trim().Length -gt 0) { $latestMarker = $c; break }
        } catch { }
    }
    if ($latestMarker.Trim().Length -gt 0) {
        if (-not $Ctx.Snapshots.ContainsKey('update-result.txt') -or [string]$Ctx.Snapshots['update-result.txt'] -ne $latestMarker) {
            $idx = 0
            if ($Ctx.Snapshots.ContainsKey('update-result.txt.count')) { $idx = [int]$Ctx.Snapshots['update-result.txt.count'] }
            $idx++
            $Ctx.Snapshots['update-result.txt.count'] = $idx
            $Ctx.Snapshots['update-result.txt'] = $latestMarker
            $dest = Join-Path $Ctx.SnapshotsDir ("update-result.txt.observed-{0}.txt" -f $idx)
            Write-Utf8File -Path $dest -Text $latestMarker
            $Ctx.Snapshots['update-result.txt.lastFile'] = $dest
        }
    }
    # 在 attempt 被 TakePendingReport 清掉前，把其中的 cmd/vbs/结果/fake-setup.log 等小文件快照出来。
    foreach ($ad in $attemptDirs) {
        if (-not (Test-Path -LiteralPath $ad)) { continue }
        $destDir = Join-Path $Ctx.SnapshotsDir 'attempt'
        if (-not (Test-Path -LiteralPath $destDir)) { [void](New-Item -ItemType Directory -Path $destDir -Force) }
        $Ctx.Snapshots['attempt.lastDir'] = $ad
        foreach ($f in @(Get-ChildItem -LiteralPath $ad -File -ErrorAction SilentlyContinue)) {
            if ($f.Length -gt 20MB) { continue }
            if ($f.Extension -in @('.exe', '.part')) { continue }
            try { Copy-Item -LiteralPath $f.FullName -Destination (Join-Path $destDir $f.Name) -Force } catch { }
        }
    }
}

function Get-AttemptSnapshotFile {
    param($Ctx, [string]$Name)
    $p = Join-Path $Ctx.SnapshotsDir ('attempt\' + $Name)
    if (Test-Path -LiteralPath $p) { return $p }
    return ''
}

function Get-AttemptLeftoverDirs {
    param($Ctx)
    $root = Join-Path $Ctx.AppDir 'data\updates\attempts'
    if (-not (Test-Path -LiteralPath $root)) { return @() }
    return @(Get-ChildItem -LiteralPath $root -Directory -ErrorAction SilentlyContinue)
}

function Wait-ForNewApp {
    param([string]$AppExe, [int]$TimeoutSec, $Ctx)
    $full = [IO.Path]::GetFullPath($AppExe)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    $found = $null
    $noChainSince = $null
    while ((Get-Date) -lt $deadline) {
        if ($Ctx) {
            Update-Observations -Ctx $Ctx
            Save-UpdateSnapshots -Ctx $Ctx
        }
        foreach ($p in @(Get-Process -Name GTBox -ErrorAction SilentlyContinue)) {
            try { if ([IO.Path]::GetFullPath($p.Path) -ieq $full) { $found = $p; break } } catch { }
        }
        if ($found) { break }
        # 安装链（cmd / wscript / Setup / 假安装器）已连续 12 秒完全不存在且新进程也没出现，就不空等到 240 秒
        $chain = @(Get-UpdateChainProcesses -Token $Ctx.ScenarioDir -ServerPid $Ctx.Server.Pid | Where-Object { ([string]$_.Name) -ine 'GTBox.exe' })
        if ($chain.Count -eq 0) {
            if ($null -eq $noChainSince) { $noChainSince = Get-Date }
            elseif (((Get-Date) - $noChainSince).TotalSeconds -ge 12) { break }
        } else { $noChainSince = $null }
        Start-Sleep -Milliseconds 300
    }
    return $found
}

function Wait-ForStartupReport {
    param($Ctx, [string]$TargetVersion, [int]$TimeoutSec = 25)
    $updatesDir = Join-Path $Ctx.AppDir 'data\updates'
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        $log = Get-AppLogText -Ctx $Ctx
        $pending = Test-Path -LiteralPath (Join-Path $updatesDir 'pending.json')
        if (-not $pending -and ($log -match '自动升级成功|已升级到|升级成功')) { return $true }
        Start-Sleep -Milliseconds 500
    }
    return $false
}

function Get-InnoLogState {
    param($Ctx)
    $p = Join-Path $Ctx.AppDir 'data\logs\update.log.install.log'
    if (-not (Test-Path -LiteralPath $p)) { return [pscustomobject]@{ Exists = $false; Success = $false; Path = $p; Size = 0 } }
    $text = ''
    try { $text = Read-Utf8File -Path $p } catch { }
    return [pscustomobject]@{ Exists = $true; Success = ($text -match 'Installation process succeeded'); Path = $p; Size = (Get-Item -LiteralPath $p).Length }
}

# ============================================================================
# 场景上下文创建 / 启动 / 证据保存
# ============================================================================
function New-UpdateScenario {
    param(
        [string]$Name,
        [string]$FolderName,
        [string]$BaseExeOverride = '',
        [string]$FeedVersion,
        [string]$PayloadFile,
        [switch]$WrongSha,
        [string]$Notes = ''
    )
    $scnDir = Join-Path $script:RunDir $Name
    $www = Join-Path $scnDir 'www'
    $serverLogDir = Join-Path $scnDir 'server-logs'
    $appDir = Join-Path $scnDir $FolderName
    $snap = Join-Path $scnDir 'snapshots'
    $ev = Join-Path $scnDir 'evidence'
    foreach ($d in @($scnDir, $www, $serverLogDir, $snap, $ev)) { [void](New-Item -ItemType Directory -Path $d -Force) }

    $server = Start-StaticServer -WwwDir $www -LogDir $serverLogDir
    $sha = Get-FileSha256 -Path $PayloadFile
    if ($WrongSha) { $sha = ('0' * 64) }
    $size = (Get-Item -LiteralPath $PayloadFile).Length
    $fileName = "GTBox-$FeedVersion-Setup.exe"
    Link-Or-CopyFile -Source $PayloadFile -Destination (Join-Path $www $fileName)
    $manifest = [ordered]@{
        version         = $FeedVersion
        url             = "http://127.0.0.1:$($server.Port)/$fileName"
        sha256          = $sha
        size            = $size
        notes           = $Notes
        page            = 'http://127.0.0.1/'
        portableUrl     = ''
        portableSha256  = ''
        portableSize    = 0
    }
    Write-Utf8File -Path (Join-Path $www 'gtbox-update.json') -Text ($manifest | ConvertTo-Json -Depth 5)

    Copy-OldInstall -AppDir $appDir -OldSource $script:OldInstallDir -ExeOverride $BaseExeOverride
    Write-IsolatedSettings -AppDir $appDir -FeedUrl "http://127.0.0.1:$($server.Port)/gtbox-update.json"

    $ctx = [pscustomobject]@{
        Name              = $Name
        ScenarioDir       = $scnDir
        WwwDir            = $www
        ServerLogDir      = $serverLogDir
        AppDir            = $appDir
        EvidenceDir       = $ev
        SnapshotsDir      = $snap
        Server            = $server
        FeedUrl           = "http://127.0.0.1:$($server.Port)/gtbox-update.json"
        ManifestVersion   = $FeedVersion
        FeedFileName      = $fileName
        PayloadFile       = $PayloadFile
        ExpectedSha       = $sha
        ExpectedSize      = $size
        AppExe            = (Join-Path $appDir 'GTBox.exe')
        OldPid            = 0
        NewPid            = 0
        OldProcess        = $null
        DialogLog         = (New-Object System.Collections.ArrayList)
        Snapshots         = @{}
        State             = @{ Processes = @{} }
        Cleanup           = @()
        DialogWatch       = $null
        Notes             = $Notes
    }
    return $ctx
}

function Start-IsolatedApp {
    param($Ctx)
    Remove-Item Env:\GTBOX_DATA_DIR -ErrorAction SilentlyContinue
    $p = Start-Process -FilePath $Ctx.AppExe -WorkingDirectory $Ctx.AppDir -PassThru
    $Ctx.OldPid = [int]$p.Id
    $Ctx.OldProcess = $p
    $script:ActiveCtx = $Ctx
    Update-Observations -Ctx $Ctx
    return $p
}

function Save-ScenarioEvidence {
    param($Ctx)
    if ($null -eq $Ctx) { return }
    $ev = $Ctx.EvidenceDir
    [void](New-Item -ItemType Directory -Path $ev -Force)
    # 服务器日志与清单
    foreach ($f in @('http.stderr.log', 'http.stdout.log')) {
        $src = Join-Path $Ctx.ServerLogDir $f
        if (Test-Path -LiteralPath $src) { try { Copy-Item -LiteralPath $src -Destination (Join-Path $ev $f) -Force } catch { } }
    }
    $feed = Join-Path $Ctx.WwwDir 'gtbox-update.json'
    if (Test-Path -LiteralPath $feed) { try { Copy-Item -LiteralPath $feed -Destination (Join-Path $ev 'gtbox-update.json') -Force } catch { } }
    # 应用日志
    $logsDir = Join-Path $Ctx.AppDir 'data\logs'
    $evLogs = Join-Path $ev 'logs'
    if (Test-Path -LiteralPath $logsDir) {
        [void](New-Item -ItemType Directory -Path $evLogs -Force)
        foreach ($f in @(Get-ChildItem -LiteralPath $logsDir -File -ErrorAction SilentlyContinue)) {
            try { Copy-Item -LiteralPath $f.FullName -Destination (Join-Path $evLogs $f.Name) -Force } catch { }
        }
    }
    # updates 目录里的脚本/标记/小日志（不复制 190MB 级别的 Setup 与下载包）
    $upd = Join-Path $Ctx.AppDir 'data\updates'
    $evUpd = Join-Path $ev 'updates'
    if (Test-Path -LiteralPath $upd) {
        [void](New-Item -ItemType Directory -Path $evUpd -Force)
        foreach ($f in @(Get-ChildItem -LiteralPath $upd -File -ErrorAction SilentlyContinue)) {
            if ($f.Length -gt 20MB) { continue }
            if ($f.Extension -in @('.exe', '.part')) { continue }
            try { Copy-Item -LiteralPath $f.FullName -Destination (Join-Path $evUpd $f.Name) -Force } catch { }
        }
        $listing = @(Get-ChildItem -LiteralPath $upd -File -ErrorAction SilentlyContinue | ForEach-Object {
            [ordered]@{ name = $_.Name; size = $_.Length; lastWriteTime = $_.LastWriteTime.ToString('o') }
        })
        Save-JsonFile -Path (Join-Path $ev 'updates-listing.json') -Object $listing
        # 1.85.20+： attempts\<guid> 独立目录（根下文件 + 尝试目录清单/副本）
        $attemptsRoot = Join-Path $upd 'attempts'
        $attemptListing = @()
        if (Test-Path -LiteralPath $attemptsRoot) {
            foreach ($ad in @(Get-ChildItem -LiteralPath $attemptsRoot -Directory -ErrorAction SilentlyContinue)) {
                $attemptListing += [ordered]@{
                    name     = $ad.Name
                    fullPath = $ad.FullName
                    files    = @(Get-ChildItem -LiteralPath $ad.FullName -File -ErrorAction SilentlyContinue | ForEach-Object { [ordered]@{ name = $_.Name; size = $_.Length } })
                }
                $destDir = Join-Path $ev ('attempts\' + $ad.Name)
                foreach ($f in @(Get-ChildItem -LiteralPath $ad.FullName -File -ErrorAction SilentlyContinue)) {
                    if ($f.Length -gt 20MB -or $f.Extension -in @('.exe', '.part')) { continue }
                    [void](New-Item -ItemType Directory -Path $destDir -Force)
                    try { Copy-Item -LiteralPath $f.FullName -Destination (Join-Path $destDir $f.Name) -Force } catch { }
                }
            }
        }
        Save-JsonFile -Path (Join-Path $ev 'attempts-listing.json') -Object $attemptListing
    }
    # 清理后 attempt 目录可能已被删除：保存轮询期间抓到的 attempt 快照（cmd/vbs/result/fake-setup.log）
    $snapAttemptDir = Join-Path $Ctx.SnapshotsDir 'attempt'
    if (Test-Path -LiteralPath $snapAttemptDir) {
        $evAttemptSnap = Join-Path $ev 'attempt-snapshots'
        [void](New-Item -ItemType Directory -Path $evAttemptSnap -Force)
        foreach ($f in @(Get-ChildItem -LiteralPath $snapAttemptDir -File -ErrorAction SilentlyContinue)) {
            try { Copy-Item -LiteralPath $f.FullName -Destination (Join-Path $evAttemptSnap $f.Name) -Force } catch { }
        }
    }
    # 设置快照
    $settings = Join-Path $Ctx.AppDir 'data\settings.json'
    if (Test-Path -LiteralPath $settings) {
        try {
            Copy-Item -LiteralPath $settings -Destination (Join-Path $ev 'settings.after.json') -Force
            $parsed = ((Read-Utf8File -Path $settings) | ConvertFrom-Json)
            $pick = [ordered]@{ Concurrency = $parsed.Concurrency; RetryCount = $parsed.RetryCount; WindowWidth = $parsed.WindowWidth; WindowHeight = $parsed.WindowHeight; UpdateFeedUrl = $parsed.UpdateFeedUrl; UpdateAutoCheck = $parsed.UpdateAutoCheck; UpdateLastCheck = $parsed.UpdateLastCheck }
            Save-JsonFile -Path (Join-Path $ev 'settings.after.selected.json') -Object $pick
        } catch { }
    }
    # pre-update 备份目录清单
    $pre = @(Get-ChildItem -LiteralPath (Join-Path $Ctx.AppDir 'data') -Directory -Filter 'pre-update-*' -ErrorAction SilentlyContinue | ForEach-Object {
        [ordered]@{ name = $_.Name; files = @(Get-ChildItem -LiteralPath $_.FullName -File -ErrorAction SilentlyContinue | ForEach-Object { $_.Name }) }
    })
    Save-JsonFile -Path (Join-Path $ev 'pre-update-backups.json') -Object $pre
    # 安装后 exe 信息
    $exe = Join-Path $Ctx.AppDir 'GTBox.exe'
    $exeInfo = [ordered]@{ exists = $false; path = $exe }
    if (Test-Path -LiteralPath $exe) {
        $it = Get-Item -LiteralPath $exe
        $exeInfo = [ordered]@{
            exists         = $true
            path           = $exe
            fileVersion    = $it.VersionInfo.FileVersion
            productVersion = $it.VersionInfo.ProductVersion
            version3       = (Get-ExeVersion3 -Path $exe)
            size           = $it.Length
            lastWriteTime  = $it.LastWriteTime.ToString('o')
            sha256         = (Get-FileSha256 -Path $exe)
        }
    }
    Save-JsonFile -Path (Join-Path $ev 'installed-gtbox.json') -Object $exeInfo
    # 对话框、观测进程、快照字典
    Save-JsonFile -Path (Join-Path $ev 'dialogs.json') -Object @($Ctx.DialogLog)
    $procs = @($Ctx.State.Processes.Values | Sort-Object { $_['firstObserved'] })
    Save-JsonFile -Path (Join-Path $ev 'observed-processes.json') -Object $procs
    $snapInfo = [ordered]@{}
    foreach ($k in @($Ctx.Snapshots.Keys | Sort-Object)) {
        if ($k -match '\.count$|\.lastFile$|^attempt\.lastDir$') { continue }
        $snapInfo[$k] = [string]$Ctx.Snapshots[$k]
    }
    Save-JsonFile -Path (Join-Path $ev 'marker-snapshots.json') -Object $snapInfo
}

function Get-ScenarioBasics {
    param($Ctx)
    $appLog = Get-AppLogText -Ctx $Ctx
    $updateLogPath = Join-Path $Ctx.AppDir 'data\logs\update.log'
    $updateLog = ''
    if (Test-Path -LiteralPath $updateLogPath) { try { $updateLog = Read-Utf8File -Path $updateLogPath } catch { } }
    $httpLog = ''
    $httpPath = Join-Path $Ctx.ServerLogDir 'http.stderr.log'
    if (Test-Path -LiteralPath $httpPath) { try { $httpLog = Read-Utf8File -Path $httpPath } catch { } }
    return [pscustomobject]@{
        AppLog         = $appLog
        UpdateLog      = $updateLog
        UpdateLogPath  = $updateLogPath
        UpdateLogExists = (Test-Path -LiteralPath $updateLogPath)
        HttpLog        = $httpLog
        PendingPath    = (Join-Path $Ctx.AppDir 'data\updates\pending.json')
        ResultPath     = (Join-Path $Ctx.AppDir 'data\updates\update-result.txt')
        InstalledVer   = (Get-ExeVersion3 -Path $Ctx.AppExe)
        Inno           = (Get-InnoLogState -Ctx $Ctx)
    }
}

# ============================================================================
# 源码快照指纹与“降版本的新更新器”构建（只写 WorkRoot\build，不写生产 bin/obj）
# ============================================================================
function Get-SourceFingerprint {
    param([string]$Repo)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $src = Join-Path $Repo 'src'
    $files = @(Get-ChildItem -LiteralPath $src -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' } | Sort-Object FullName)
    $sb = New-Object System.Text.StringBuilder
    foreach ($f in $files) {
        $rel = $f.FullName.Substring($Repo.Length + 1).Replace('\', '/')
        $h = (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        [void]$sb.Append($rel).Append('=').Append($h).Append("`n")
    }
    $bytes = [Text.Encoding]::UTF8.GetBytes($sb.ToString())
    $hashBytes = $sha.ComputeHash($bytes)
    $hex = -join ($hashBytes | ForEach-Object { $_.ToString('x2') })
    return $hex
}

function Get-OrBuildNewUpdaterBase {
    param([string]$BaseVersion)
    $result = [ordered]@{ Ok = $false; ExePath = ''; Version = $BaseVersion; Fingerprint = ''; Reason = ''; Reused = $false; BuildLog = ''; Head = ''; Dirty = '' }
    try {
        $dotnet = Get-Command dotnet.exe -ErrorAction SilentlyContinue
        if ($null -eq $dotnet) { $result.Reason = '找不到 dotnet.exe，无法构建当前源码的降版本基线'; return [pscustomobject]$result }
        $result.Head = (& git -C $script:RepoRoot rev-parse HEAD 2>$null | Select-Object -First 1)
        $result.Dirty = (& git -C $script:RepoRoot status --porcelain 2>$null | Out-String)
        $fp = Get-SourceFingerprint -Repo $script:RepoRoot
        $result.Fingerprint = $fp
        $buildRoot = Join-Path $script:WorkRoot 'build'
        $outDir = Join-Path $buildRoot 'out'
        $snapDir = Join-Path $buildRoot 'snapshot'
        $metaPath = Join-Path $buildRoot 'meta.json'
        $exePath = Join-Path $outDir 'GTBox.exe'
        $result.ExePath = $exePath
        if ((Test-Path -LiteralPath $exePath) -and (Test-Path -LiteralPath $metaPath)) {
            try {
                $meta = (Read-Utf8File -Path $metaPath) | ConvertFrom-Json
                if ($meta.fingerprint -eq $fp -and $meta.version -eq $BaseVersion -and (Get-ExeVersion3 -Path $exePath) -eq $BaseVersion) {
                    $result.Ok = $true; $result.Reused = $true; $result.Reason = '复用与当前源码指纹一致的已构建基线'; return [pscustomobject]$result
                }
            } catch { }
        }
        [void](New-Item -ItemType Directory -Path $buildRoot -Force)
        if (Test-Path -LiteralPath $snapDir) { Remove-Item -LiteralPath $snapDir -Recurse -Force }
        if (Test-Path -LiteralPath $outDir) { Remove-Item -LiteralPath $outDir -Recurse -Force }
        [void](New-Item -ItemType Directory -Path $snapDir -Force)
        # 用 robocopy 排除 bin/obj：仓库里的 bin/obj 体积可达数 GB，且不能用 Copy-Item -LiteralPath + -Include 过滤（PS5.1 会误删整个 src）
        $rcSrc = 0; $rcThird = 0
        & robocopy.exe (Join-Path $script:RepoRoot 'src') (Join-Path $snapDir 'src') /E /XD bin obj /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
        $rcSrc = $LASTEXITCODE
        & robocopy.exe (Join-Path $script:RepoRoot 'third_party') (Join-Path $snapDir 'third_party') /E /XD bin obj /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
        $rcThird = $LASTEXITCODE
        foreach ($f in @('GTBox.slnx', 'LICENSE')) { $p = Join-Path $script:RepoRoot $f; if (Test-Path -LiteralPath $p) { Copy-Item -LiteralPath $p -Destination (Join-Path $snapDir $f) -Force } }
        if ($rcSrc -ge 8 -or $rcThird -ge 8 -or -not (Test-Path -LiteralPath (Join-Path $snapDir 'src\GTBox.App\GTBox.App.csproj'))) {
            $result.Reason = "复制源码快照失败（robocopy src exit=$rcSrc, third_party exit=$rcThird，或缺少 GTBox.App.csproj）"
            return [pscustomobject]$result
        }
        $fpAfter = Get-SourceFingerprint -Repo $script:RepoRoot
        if ($fpAfter -ne $fp) {
            $result.Reason = '复制源码期间生产源码发生变化（指纹不一致），为免混合版本未继续构建；请重跑脚本'
            Copy-Item -LiteralPath (Join-Path $snapDir 'src\GTBox.App\UpdateService.cs') -Destination (Join-Path $script:RunDir 'new-base-source-during-copy.txt') -Force -ErrorAction SilentlyContinue
            return [pscustomobject]$result
        }
        $buildLog = Join-Path $buildRoot 'build.log'
        $result.BuildLog = $buildLog
        $proj = Join-Path $snapDir 'src\GTBox.App\GTBox.App.csproj'
        $publishArgs = @(
            'publish', $proj, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
            "-p:Version=$BaseVersion", "-p:FileVersion=$BaseVersion.0", "-p:AssemblyVersion=$BaseVersion.0",
            '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:DebugType=none', '-p:EnableCompressionInSingleFile=true',
            '-o', $outDir
        )
        $oldPref = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        & $dotnet.Source @publishArgs *> $buildLog
        $rc = $LASTEXITCODE
        $ErrorActionPreference = $oldPref
        $builtVer = Get-ExeVersion3 -Path $exePath
        $metaObj = [ordered]@{
            fingerprint = $fp
            version     = $BaseVersion
            builtAt     = (Get-Date).ToString('o')
            head        = $result.Head
            dirty       = $result.Dirty
            exeSha256   = $(if (Test-Path -LiteralPath $exePath) { Get-FileSha256 -Path $exePath } else { '' })
            builtVer    = $builtVer
            publishExit = $rc
            sourceUpdateServiceSha256 = (Get-FileSha256 -Path (Join-Path $snapDir 'src\GTBox.App\UpdateService.cs'))
            sourceUpdateCheckerSha256 = (Get-FileSha256 -Path (Join-Path $snapDir 'src\GTBox.Core\Updates\UpdateChecker.cs'))
        }
        Save-JsonFile -Path $metaPath -Object $metaObj
        if ($rc -ne 0 -or -not (Test-Path -LiteralPath $exePath) -or $builtVer -ne $BaseVersion) {
            $tail = ''
            try { $tail = ((Get-Content -LiteralPath $buildLog -Encoding UTF8 -Tail 15) -join ' | ') } catch { }
            $result.Reason = "dotnet publish 失败或输出异常（exit=$rc，期望版本 $BaseVersion，实际 $builtVer）：$tail"
            return [pscustomobject]$result
        }
        $result.Ok = $true
        $result.Reason = "已从当前源码构建版本号降为 $BaseVersion 的新更新器基线（指纹 $($fp.Substring(0,12))）"
        return [pscustomobject]$result
    } catch {
        $result.Reason = "构建基线异常：$($_.Exception.Message)"
        return [pscustomobject]$result
    }
}

function Get-OfficialAppExeBelowTarget {
    param([string]$TargetVersion, [string]$MinExclusiveVersion)
    $best = $null
    $dist = Join-Path $script:RepoRoot 'dist'
    foreach ($d in @(Get-ChildItem -LiteralPath $dist -Directory -Filter 'GTBox-*-win-x64' -ErrorAction SilentlyContinue)) {
        $exe = Join-Path $d.FullName 'GTBox.exe'
        if (-not (Test-Path -LiteralPath $exe)) { continue }
        $v = Get-ExeVersion3 -Path $exe
        if (-not $v) { continue }
        try {
            if ([version]$v -lt [version]$TargetVersion -and [version]$v -gt [version]$MinExclusiveVersion) {
                if ($null -eq $best -or [version]$v -gt [version]$best.Version) { $best = [pscustomobject]@{ Version = $v; ExePath = $exe } }
            }
        } catch { }
    }
    return $best
}

# ============================================================================
# 场景实现
# ============================================================================
function Invoke-Scenario-OldAscii {
    $name = 'S1_old_ascii_update'
    $title = '旧版 1.85.10 更新器：ASCII 路径真实自动更新'
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $ctx = $null; $checks = New-Object System.Collections.ArrayList; $notes = ''
    try {
        $ctx = New-UpdateScenario -Name $name -FolderName 'Old-ASCII 1.85.10' -FeedVersion $script:TargetVersion -PayloadFile $script:SetupPath -Notes 'E2E S1 旧版 ASCII 路径'
        $oldVer = Get-ExeVersion3 -Path $ctx.AppExe
        [void](Start-IsolatedApp -Ctx $ctx)
        $watch = Watch-UpdateDialogs -ProcId $ctx.OldPid -DialogLog $ctx.DialogLog -TimeoutSec 90
        $ctx.DialogWatch = $watch
        $newProc = $null
        if ($watch.OldExited) {
            $newProc = Wait-ForNewApp -AppExe $ctx.AppExe -TimeoutSec 240 -Ctx $ctx
        }
        if ($newProc) { $ctx.NewPid = [int]$newProc.Id; [void](Wait-ForStartupReport -Ctx $ctx -TargetVersion $script:TargetVersion -TimeoutSec 25) }
        Start-Sleep -Milliseconds 1000
        Update-Observations -Ctx $ctx
        $b = Get-ScenarioBasics -Ctx $ctx
        $targetEsc = [regex]::Escape($script:TargetVersion)
        $httpOk = $b.HttpLog -match ('GET /' + [regex]::Escape($ctx.FeedFileName) + ' HTTP/1\.1" 200')
        $newAlive = $false; if ($ctx.NewPid -gt 0) { $newAlive = [bool](Get-Process -Id $ctx.NewPid -ErrorAction SilentlyContinue) }
        $cmdObserved = @($ctx.State.Processes.Values | Where-Object { $_.name -ieq 'cmd.exe' }).Count -gt 0
        $setupObserved = @($ctx.State.Processes.Values | Where-Object { $_.name -match '^GTBox-.*-Setup\.exe$' }).Count -gt 0
        Add-Check $checks '旧版启动版本为 1.85.10' ($oldVer -eq $script:OldVersion) "AppExe 初始版本=$oldVer"
        Add-Check $checks '发现新版并点击“确定”' (Test-DialogLogged -Ctx $ctx -ButtonRegex '^确定$' -MessageRegex '发现新版本') (Get-DialogMessageLogged -Ctx $ctx -ButtonRegex '^确定$' -MessageRegex '发现新版本')
        Add-Check $checks '点击“知道了”确认下载并校验完成' (Test-DialogLogged -Ctx $ctx -ButtonRegex '^知道了$' -MessageRegex '下载并校验完成') (Get-DialogMessageLogged -Ctx $ctx -ButtonRegex '^知道了$' -MessageRegex '下载并校验完成')
        Add-Check $checks 'HTTP 更新源真实返回 Setup 200' $httpOk ("GET /$($ctx.FeedFileName) 200=" + $httpOk)
        Add-Check $checks '旧进程在安排更新后退出' ([bool]$watch.OldExited) "oldPid=$($ctx.OldPid) exited=$($watch.OldExited) timedOut=$($watch.TimedOut)"
        Add-Check $checks '更新链观测到 cmd.exe' $cmdObserved ("观测到: " + ((@($ctx.State.Processes.Values | ForEach-Object { $_.name + '#' + $_.pid })) -join ', '))
        Add-Check $checks '更新链观测到真实 Setup 安装器进程' $setupObserved ("观测到: " + ((@($ctx.State.Processes.Values | ForEach-Object { $_.name + '#' + $_.pid })) -join ', '))
        Add-Check $checks 'update.log 位于预期路径且记录 installer exit code 0' ($b.UpdateLog -match 'installer exit code 0') ("exists=$($b.UpdateLogExists) log=" + ($b.UpdateLog -replace "`r?`n", ' | '))
        Add-Check $checks 'Inno 安装日志记录 Installation process succeeded' ([bool]$b.Inno.Success) "exists=$($b.Inno.Exists) size=$($b.Inno.Size) path=$($b.Inno.Path)"
        Add-Check $checks '安装目录 GTBox.exe 版本已变为目标版本' ($b.InstalledVer -eq $script:TargetVersion) "installed=$($b.InstalledVer) expected=$($script:TargetVersion)"
        Add-Check $checks '重启后的新版 GTBox 进程在运行' ([bool]$newAlive) "newPid=$($ctx.NewPid) alive=$newAlive"
        Add-Check $checks '新版启动后报告升级成功且 pending.json 已清除' (($b.AppLog -match ('自动升级成功[：:]\s*v?' + $targetEsc)) -and -not (Test-Path -LiteralPath $b.PendingPath)) ("pendingExists=" + (Test-Path -LiteralPath $b.PendingPath) + " appLogHasSuccess=" + ($b.AppLog -match '自动升级成功'))
        Add-Check $checks '升级后用户设置保留（Concurrency/RetryCount/窗口尺寸/UpdateFeedUrl）' (Test-SettingsPreserved -AppDir $ctx.AppDir -FeedUrl $ctx.FeedUrl) 'settings.after.selected.json'
        $notes = '旧版 1.85.10 更新器在 ASCII 路径下完整链路：GUI 确认→下载校验→wscript→cmd→Inno→重启新版→成功提示/pending 清除。'
    } catch {
        Add-Check $checks '场景执行未抛异常' $false ("$($_.Exception.Message) @ line $($_.InvocationInfo.ScriptLineNumber)")
        Write-Host ("  [场景异常] " + $_.Exception.Message + " @ line " + $_.InvocationInfo.ScriptLineNumber) -ForegroundColor Yellow
    } finally {
        if ($ctx) {
            try { $ctx.Cleanup = @(Stop-ScenarioOwnedProcesses -Ctx $ctx) } catch { $notes += " 清理异常:$($_.Exception.Message)" }
            try { Save-ScenarioEvidence -Ctx $ctx } catch { $notes += " 证据保存异常:$($_.Exception.Message)" }
        }
    }
    $status = Get-ChecksStatus -Checks $checks
    $evDir = if ($ctx) { $ctx.EvidenceDir } else { '' }
    $r = New-ScenarioResult -Name $name -Title $title -Status $status -Checks $checks -Notes $notes -EvidenceDir $evDir -DurationSec $sw.Elapsed.TotalSeconds
    try { Save-JsonFile -Path (Join-Path $script:RunDir ($name + '\result.json')) -Object $r } catch { }
    Write-Host ("[{0}] {1} — {2}" -f $status, $name, $title) -ForegroundColor $(if ($status -eq 'PASS') { 'Green' } else { 'Red' })
    return $r
}

function Invoke-Scenario-OldChinese {
    $name = 'S2_old_chinese_path_update'
    $title = '旧版 1.85.10 更新器：中文和空格路径真实自动更新'
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $ctx = $null; $checks = New-Object System.Collections.ArrayList; $notes = ''
    try {
        $ctx = New-UpdateScenario -Name $name -FolderName '旧版 测试' -FeedVersion $script:TargetVersion -PayloadFile $script:SetupPath -Notes 'E2E S2 旧版 中文路径'
        $oldVer = Get-ExeVersion3 -Path $ctx.AppExe
        [void](Start-IsolatedApp -Ctx $ctx)
        $watch = Watch-UpdateDialogs -ProcId $ctx.OldPid -DialogLog $ctx.DialogLog -TimeoutSec 90
        $ctx.DialogWatch = $watch
        $newProc = $null
        if ($watch.OldExited) {
            $deadline = (Get-Date).AddSeconds(40)
            $quiet = 0
            while ((Get-Date) -lt $deadline) {
                Update-Observations -Ctx $ctx
                Save-UpdateSnapshots -Ctx $ctx
                $newProc = Get-GTBoxProcessAtPath -Path $ctx.AppExe
                if ($newProc) { break }
                $chain = @(Get-UpdateChainProcesses -Token $ctx.ScenarioDir -ServerPid $ctx.Server.Pid)
                if ($chain.Count -eq 0) { $quiet++; if ($quiet -ge 8) { break } } else { $quiet = 0 }
                Start-Sleep -Milliseconds 400
            }
            Start-Sleep -Milliseconds 800
            if ($newProc) { $ctx.NewPid = [int]$newProc.Id }
        }
        Update-Observations -Ctx $ctx
        $b = Get-ScenarioBasics -Ctx $ctx
        $targetEsc = [regex]::Escape($script:TargetVersion)
        $httpOk = $b.HttpLog -match ('GET /' + [regex]::Escape($ctx.FeedFileName) + ' HTTP/1\.1" 200')
        $newAlive = $false; if ($ctx.NewPid -gt 0) { $newAlive = [bool](Get-Process -Id $ctx.NewPid -ErrorAction SilentlyContinue) }
        Add-Check $checks '旧版启动版本为 1.85.10' ($oldVer -eq $script:OldVersion) "AppExe 初始版本=$oldVer，工作目录=$($ctx.AppDir)"
        Add-Check $checks '发现新版并点击“确定”' (Test-DialogLogged -Ctx $ctx -ButtonRegex '^确定$' -MessageRegex '发现新版本') (Get-DialogMessageLogged -Ctx $ctx -ButtonRegex '^确定$' -MessageRegex '发现新版本')
        Add-Check $checks '点击“知道了”确认下载并校验完成' (Test-DialogLogged -Ctx $ctx -ButtonRegex '^知道了$' -MessageRegex '下载并校验完成') (Get-DialogMessageLogged -Ctx $ctx -ButtonRegex '^知道了$' -MessageRegex '下载并校验完成')
        Add-Check $checks 'HTTP 更新源真实返回 Setup 200（下载成功）' $httpOk ("GET /$($ctx.FeedFileName) 200=" + $httpOk)
        Add-Check $checks 'update.log 在中文预期路径生成且记录 installer exit code 0' (($b.UpdateLog -match 'installer exit code 0')) "exists=$($b.UpdateLogExists) log=" + ($b.UpdateLog -replace "`r?`n", ' | ')
        Add-Check $checks 'Inno 安装日志记录 Installation process succeeded' ([bool]$b.Inno.Success) "exists=$($b.Inno.Exists) size=$($b.Inno.Size)"
        Add-Check $checks '安装目录 GTBox.exe 版本已变为目标版本' ($b.InstalledVer -eq $script:TargetVersion) "installed=$($b.InstalledVer) expected=$($script:TargetVersion)"
        Add-Check $checks '重启后的新版 GTBox 进程在运行' ([bool]$newAlive) "newPid=$($ctx.NewPid) alive=$newAlive"
        Add-Check $checks '新版启动后报告升级成功且 pending.json 已清除' (($b.AppLog -match ('自动升级成功[：:]\s*v?' + $targetEsc)) -and -not (Test-Path -LiteralPath $b.PendingPath)) ("pendingExists=" + (Test-Path -LiteralPath $b.PendingPath) + " appLogHasSuccess=" + ($b.AppLog -match '自动升级成功'))
        $failedCount = @($checks | Where-Object { $_.ok -ne $true }).Count
        if ($failedCount -gt 0) {
            $notes = "旧版 1.85.10 在含中文和空格的路径下未完成自动更新：pending/apply-update 脚本已写入且下载成功，但旧版把 UTF-8 批处理中的中文路径直接写进 cmd（未用 Unicode 环境变量传递），cmd 找不到 setup/日志路径，未执行安装、未重启，pending.json 残留。证据：app 日志、updates 目录脚本、HTTP 日志与缺失的 update.log。当前源码已改为 VBS Process 环境变量传递，见 S3。"
        } else {
            $notes = '旧版 1.85.10 在本机中文+空格路径下意外完整成功。'
        }
    } catch {
        Add-Check $checks '场景执行未抛异常' $false ("$($_.Exception.Message) @ line $($_.InvocationInfo.ScriptLineNumber)")
        Write-Host ("  [场景异常] " + $_.Exception.Message + " @ line " + $_.InvocationInfo.ScriptLineNumber) -ForegroundColor Yellow
    } finally {
        if ($ctx) {
            try { $ctx.Cleanup = @(Stop-ScenarioOwnedProcesses -Ctx $ctx) } catch { $notes += " 清理异常:$($_.Exception.Message)" }
            try { Save-ScenarioEvidence -Ctx $ctx } catch { $notes += " 证据保存异常:$($_.Exception.Message)" }
        }
    }
    $status = Get-ChecksStatus -Checks $checks
    $evDir = if ($ctx) { $ctx.EvidenceDir } else { '' }
    $r = New-ScenarioResult -Name $name -Title $title -Status $status -Checks $checks -Notes $notes -EvidenceDir $evDir -DurationSec $sw.Elapsed.TotalSeconds
    try { Save-JsonFile -Path (Join-Path $script:RunDir ($name + '\result.json')) -Object $r } catch { }
    Write-Host ("[{0}] {1} — {2}" -f $status, $name, $title) -ForegroundColor $(if ($status -eq 'PASS') { 'Green' } else { 'Red' })
    return $r
}

function Invoke-Scenario-NewSuccess {
    param($BuildInfo)
    $name = 'S3_new_updater_chinese_success'
    $title = '当前源码构建的新更新器（降版本基线）：中文路径真实自动更新成功'
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $ctx = $null; $checks = New-Object System.Collections.ArrayList; $notes = ''
    try {
        $ctx = New-UpdateScenario -Name $name -FolderName '新版更新器 中文 路径' -BaseExeOverride $BuildInfo.ExePath -FeedVersion $script:TargetVersion -PayloadFile $script:SetupPath -Notes 'E2E S3 新更新器 中文路径'
        $oldVer = Get-ExeVersion3 -Path $ctx.AppExe
        [void](Start-IsolatedApp -Ctx $ctx)
        $watch = Watch-UpdateDialogs -ProcId $ctx.OldPid -DialogLog $ctx.DialogLog -TimeoutSec 90
        $ctx.DialogWatch = $watch
        $newProc = $null
        if ($watch.OldExited) {
            $newProc = Wait-ForNewApp -AppExe $ctx.AppExe -TimeoutSec 240 -Ctx $ctx
        }
        if ($newProc) { $ctx.NewPid = [int]$newProc.Id; [void](Wait-ForStartupReport -Ctx $ctx -TargetVersion $script:TargetVersion -TimeoutSec 25) }
        Start-Sleep -Milliseconds 1000
        Update-Observations -Ctx $ctx
        $b = Get-ScenarioBasics -Ctx $ctx
        $targetEsc = [regex]::Escape($script:TargetVersion)
        $httpOk = $b.HttpLog -match ('GET /' + [regex]::Escape($ctx.FeedFileName) + ' HTTP/1\.1" 200')
        $newAlive = $false; if ($ctx.NewPid -gt 0) { $newAlive = [bool](Get-Process -Id $ctx.NewPid -ErrorAction SilentlyContinue) }
        $cmdObserved = @($ctx.State.Processes.Values | Where-Object { $_.name -ieq 'cmd.exe' }).Count -gt 0
        $setupObserved = @($ctx.State.Processes.Values | Where-Object { $_.name -match '^GTBox-.*-Setup\.exe$' }).Count -gt 0
        $markerText = (Get-CapturedMarkerText -Ctx $ctx).Trim()
        # <=1.85.19 脚本在 updates 根；1.85.20+ 在 updates\attempts\<guid>（成功清理后只剩轮询快照）
        $vbsText = ''; $cmdText = ''
        foreach ($cand in @((Join-Path $ctx.AppDir 'data\updates\apply-update.vbs'), (Get-AttemptSnapshotFile -Ctx $ctx -Name 'apply-update.vbs'))) {
            if ($cand -and (Test-Path -LiteralPath $cand)) { try { $vbsText = Read-Utf8File -Path $cand; break } catch { } }
        }
        foreach ($cand in @((Join-Path $ctx.AppDir 'data\updates\apply-update.cmd'), (Get-AttemptSnapshotFile -Ctx $ctx -Name 'apply-update.cmd'))) {
            if ($cand -and (Test-Path -LiteralPath $cand)) { try { $cmdText = Read-Utf8File -Path $cand; break } catch { } }
        }
        $envPassing = ($vbsText -match 'GTBOX_UPD_SETUP') -and ($vbsText -match 'GTBOX_UPD_APP') -and ($vbsText -match 'GTBOX_UPD_RESULT') -and ($cmdText -match '%GTBOX_UPD_SETUP%') -and ($cmdText -match '%GTBOX_UPD_APP%')
        Add-Check $checks '基线 exe 是当前源码构建且版本已降为基线版' (($oldVer -eq $BuildInfo.Version) -and ($BuildInfo.Version -ne $script:TargetVersion)) "runningBase=$oldVer buildVersion=$($BuildInfo.Version) target=$($script:TargetVersion)"
        Add-Check $checks '发现新版并点击“确定”' (Test-DialogLogged -Ctx $ctx -ButtonRegex '^确定$' -MessageRegex '发现新版本') (Get-DialogMessageLogged -Ctx $ctx -ButtonRegex '^确定$' -MessageRegex '发现新版本')
        Add-Check $checks '点击“知道了”确认下载并校验完成' (Test-DialogLogged -Ctx $ctx -ButtonRegex '^知道了$' -MessageRegex '下载并校验完成') (Get-DialogMessageLogged -Ctx $ctx -ButtonRegex '^知道了$' -MessageRegex '下载并校验完成')
        Add-Check $checks 'HTTP 更新源真实返回 Setup 200' $httpOk ("GET /$($ctx.FeedFileName) 200=" + $httpOk)
        Add-Check $checks '旧进程在安排更新后退出' ([bool]$watch.OldExited) "oldPid=$($ctx.OldPid) exited=$($watch.OldExited) timedOut=$($watch.TimedOut)"
        Add-Check $checks '更新链观测到 cmd.exe 与真实 Setup 安装器进程' ($cmdObserved -and $setupObserved) ("观测到: " + ((@($ctx.State.Processes.Values | ForEach-Object { $_.name + '#' + $_.pid })) -join ', '))
        Add-Check $checks '新脚本用 Unicode 环境变量传递路径（VBS Process env + cmd 读取）' ([bool]$envPassing) "vbsHasEnv=$($vbsText -match 'GTBOX_UPD_SETUP') cmdUsesEnv=$($cmdText -match '%GTBOX_UPD_SETUP%')"
        Add-Check $checks 'update.log 位于中文预期路径且记录 installer exit code 0' ($b.UpdateLog -match 'installer exit code 0') ("exists=$($b.UpdateLogExists) log=" + ($b.UpdateLog -replace "`r?`n", ' | '))
        Add-Check $checks 'Inno 安装日志记录 Installation process succeeded' ([bool]$b.Inno.Success) "exists=$($b.Inno.Exists) size=$($b.Inno.Size) path=$($b.Inno.Path)"
        Add-Check $checks '安装目录 GTBox.exe 版本已变为目标版本' ($b.InstalledVer -eq $script:TargetVersion) "installed=$($b.InstalledVer) expected=$($script:TargetVersion)"
        Add-Check $checks '重启后的新版 GTBox 进程在运行' ([bool]$newAlive) "newPid=$($ctx.NewPid) alive=$newAlive"
        Add-Check $checks '安装脚本结果标记 update-result.txt 捕获到 OK' ($markerText -match '^OK$') "capturedMarker=[$markerText]"
        Add-Check $checks '新版启动后报告升级成功且 pending.json 已清除' (($b.AppLog -match ('自动升级成功[：:]\s*v?' + $targetEsc)) -and -not (Test-Path -LiteralPath $b.PendingPath)) ("pendingExists=" + (Test-Path -LiteralPath $b.PendingPath) + " appLogHasSuccess=" + ($b.AppLog -match '自动升级成功'))
        Add-Check $checks 'TakePendingReport 消费后 attempts 目录无本次残留' (@(Get-AttemptLeftoverDirs -Ctx $ctx).Count -eq 0) ("leftoverAttemptDirs=" + (@(Get-AttemptLeftoverDirs -Ctx $ctx).Count))
        Add-Check $checks '升级后用户设置保留' (Test-SettingsPreserved -AppDir $ctx.AppDir -FeedUrl $ctx.FeedUrl) 'settings.after.selected.json'
        Add-Check $checks '升级前自动备份目录存在且含 settings.json' (@((Get-ChildItem -LiteralPath (Join-Path $ctx.AppDir 'data') -Directory -Filter 'pre-update-*' -ErrorAction SilentlyContinue) | Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'settings.json') }).Count -gt 0) 'pre-update-backups.json'
        $notes = "当前源码快照（指纹 $($BuildInfo.Fingerprint.Substring(0,12))，HEAD $($BuildInfo.Head)，含未提交改动）构建为版本号 $($BuildInfo.Version) 的更新器基线，在中文+空格路径下真实走完：VBS Unicode env→cmd→Inno→重启→OK 标记→成功提示/pending 清除。"
    } catch {
        Add-Check $checks '场景执行未抛异常' $false ("$($_.Exception.Message) @ line $($_.InvocationInfo.ScriptLineNumber)")
        Write-Host ("  [场景异常] " + $_.Exception.Message + " @ line " + $_.InvocationInfo.ScriptLineNumber) -ForegroundColor Yellow
    } finally {
        if ($ctx) {
            try { $ctx.Cleanup = @(Stop-ScenarioOwnedProcesses -Ctx $ctx) } catch { $notes += " 清理异常:$($_.Exception.Message)" }
            try { Save-ScenarioEvidence -Ctx $ctx } catch { $notes += " 证据保存异常:$($_.Exception.Message)" }
        }
    }
    $status = Get-ChecksStatus -Checks $checks
    $evDir = if ($ctx) { $ctx.EvidenceDir } else { '' }
    $r = New-ScenarioResult -Name $name -Title $title -Status $status -Checks $checks -Notes $notes -EvidenceDir $evDir -DurationSec $sw.Elapsed.TotalSeconds
    try { Save-JsonFile -Path (Join-Path $script:RunDir ($name + '\result.json')) -Object $r } catch { }
    Write-Host ("[{0}] {1} — {2}" -f $status, $name, $title) -ForegroundColor $(if ($status -eq 'PASS') { 'Green' } else { 'Red' })
    return $r
}

function Invoke-Scenario-NewMismatch {
    param([string]$NewBaseExe, [string]$NewBaseVersion)
    $name = 'S4_new_updater_version_mismatch'
    $title = '正式新版更新器：真实 Inno 成功但版本号不匹配时不得误报成功'
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $ctx = $null; $checks = New-Object System.Collections.ArrayList; $notes = ''
    $fakeTarget = Get-NextPatchVersion -Version3 $NewBaseVersion
    try {
        $ctx = New-UpdateScenario -Name $name -FolderName '正式新版 中文 路径' -BaseExeOverride $NewBaseExe -FeedVersion $fakeTarget -PayloadFile $script:SetupPath -Notes "E2E S4 清单版本 $fakeTarget / Setup 实际为 $($script:TargetVersion)"
        $oldVer = Get-ExeVersion3 -Path $ctx.AppExe
        [void](Start-IsolatedApp -Ctx $ctx)
        $watch = Watch-UpdateDialogs -ProcId $ctx.OldPid -DialogLog $ctx.DialogLog -TimeoutSec 90
        $ctx.DialogWatch = $watch
        $newProc = $null
        if ($watch.OldExited) {
            $newProc = Wait-ForNewApp -AppExe $ctx.AppExe -TimeoutSec 240 -Ctx $ctx
        }
        $watch2 = $null
        if ($newProc) {
            $ctx.NewPid = [int]$newProc.Id
            $watch2 = Watch-UpdateDialogs -ProcId $ctx.NewPid -DialogLog $ctx.DialogLog -TimeoutSec 60 -StopAfterAck
            Start-Sleep -Milliseconds 1800
        }
        Update-Observations -Ctx $ctx
        $b = Get-ScenarioBasics -Ctx $ctx
        $httpOk = $b.HttpLog -match ('GET /' + [regex]::Escape($ctx.FeedFileName) + ' HTTP/1\.1" 200')
        $markerText = (Get-CapturedMarkerText -Ctx $ctx).Trim()
        $newAlive = $false; if ($ctx.NewPid -gt 0) { $newAlive = [bool](Get-Process -Id $ctx.NewPid -ErrorAction SilentlyContinue) }
        $curEsc = [regex]::Escape($NewBaseVersion)
        $failPattern = "(安装器报告成功|未能确认升级|失败|不匹配).*($curEsc|$([regex]::Escape($fakeTarget)))"
        $failDialogShown = Test-DialogLogged -Ctx $ctx -ButtonRegex '^知道了$' -MessageRegex $failPattern
        $failDialogMsg = Get-DialogMessageLogged -Ctx $ctx -ButtonRegex '^知道了$' -MessageRegex $failPattern
        $successLog = $b.AppLog -match ('自动升级成功[：:]\s*v?' + [regex]::Escape($fakeTarget))
        Add-Check $checks '基线为正式新版可执行文件' ($oldVer -eq $NewBaseVersion) "runningBase=$oldVer feedTarget=$fakeTarget payloadSetupVersion=$($script:TargetVersion)"
        Add-Check $checks '发现新版并点击“确定”' (Test-DialogLogged -Ctx $ctx -ButtonRegex '^确定$' -MessageRegex '发现新版本') (Get-DialogMessageLogged -Ctx $ctx -ButtonRegex '^确定$' -MessageRegex '发现新版本')
        Add-Check $checks '点击“知道了”确认下载并校验完成' (Test-DialogLogged -Ctx $ctx -ButtonRegex '^知道了$' -MessageRegex '下载并校验完成') (Get-DialogMessageLogged -Ctx $ctx -ButtonRegex '^知道了$' -MessageRegex '下载并校验完成')
        Add-Check $checks 'HTTP 更新源真实返回 Setup 200' $httpOk ("GET /$($ctx.FeedFileName) 200=" + $httpOk)
        Add-Check $checks '旧进程退出并出现重启后的新版进程' ([bool]($watch.OldExited -and $newProc)) "oldExited=$($watch.OldExited) newPid=$($ctx.NewPid)"
        Add-Check $checks '真实 Inno 安装成功：update.log 记录 installer exit code 0 且 Inno 日志 succeeded' (($b.UpdateLog -match 'installer exit code 0') -and ([bool]$b.Inno.Success)) ("update.log=" + ($b.UpdateLog -replace "`r?`n", ' | ') + " innoSuccess=$($b.Inno.Success)")
        Add-Check $checks '安装后 exe 版本确实达到源 Setup 的真实版本' ($b.InstalledVer -eq $script:TargetVersion) "installed=$($b.InstalledVer) sourceSetupVersion=$($script:TargetVersion)"
        Add-Check $checks '脚本结果标记 update-result.txt 捕获到 OK（或失败对话框明确称安装器报告成功）' (($markerText -match '^OK$') -or ($failDialogMsg -match '安装器报告成功|结果：OK')) "capturedMarker=[$markerText]"
        Add-Check $checks '重启后明确提示失败/未确认升级（含当前版本与目标版本），未误报成功' ([bool]$failDialogShown -and -not $successLog) ("failureDialog=" + $failDialogShown + " falseSuccessLog=" + $successLog + " msg=" + ($failDialogMsg -replace "`r?`n", ' / '))
        Add-Check $checks '提示处理完成后 pending.json 与 update-result.txt 均已清除' ((-not (Test-Path -LiteralPath $b.PendingPath)) -and (-not (Test-Path -LiteralPath $b.ResultPath))) ("pendingExists=" + (Test-Path -LiteralPath $b.PendingPath) + " resultExists=" + (Test-Path -LiteralPath $b.ResultPath))
        Add-Check $checks 'TakePendingReport 消费后 attempts 目录无本次残留' (@(Get-AttemptLeftoverDirs -Ctx $ctx).Count -eq 0) ("leftoverAttemptDirs=" + (@(Get-AttemptLeftoverDirs -Ctx $ctx).Count))
        Add-Check $checks '提示后应用进程仍正常运行' ([bool]$newAlive) "newPid=$($ctx.NewPid) alive=$newAlive"
        $notes = "合成版本错配场景：运行的是 $NewBaseVersion 正式新版更新器，本地清单声称 $fakeTarget 并指向真实 $($script:TargetVersion) Inno Setup（内容与哈希/大小一致）。真实安装到中文路径成功、exit 0、标记 OK、重启后实际版本仍为 $($script:TargetVersion) < $fakeTarget，因此更新器必须提示失败而不是报成功。"
    } catch {
        Add-Check $checks '场景执行未抛异常' $false ("$($_.Exception.Message) @ line $($_.InvocationInfo.ScriptLineNumber)")
        Write-Host ("  [场景异常] " + $_.Exception.Message + " @ line " + $_.InvocationInfo.ScriptLineNumber) -ForegroundColor Yellow
    } finally {
        if ($ctx) {
            try { $ctx.Cleanup = @(Stop-ScenarioOwnedProcesses -Ctx $ctx) } catch { $notes += " 清理异常:$($_.Exception.Message)" }
            try { Save-ScenarioEvidence -Ctx $ctx } catch { $notes += " 证据保存异常:$($_.Exception.Message)" }
        }
    }
    $status = Get-ChecksStatus -Checks $checks
    $evDir = if ($ctx) { $ctx.EvidenceDir } else { '' }
    $r = New-ScenarioResult -Name $name -Title $title -Status $status -Checks $checks -Notes $notes -EvidenceDir $evDir -DurationSec $sw.Elapsed.TotalSeconds
    try { Save-JsonFile -Path (Join-Path $script:RunDir ($name + '\result.json')) -Object $r } catch { }
    Write-Host ("[{0}] {1} — {2}" -f $status, $name, $title) -ForegroundColor $(if ($status -eq 'PASS') { 'Green' } else { 'Red' })
    return $r
}

function Build-FakeSetupExe {
    param([string]$OutExe)
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path -LiteralPath $csc)) { throw "缺少 .NET Framework csc.exe：$csc" }
    $dir = Split-Path -Parent $OutExe
    [void](New-Item -ItemType Directory -Path $dir -Force)
    $cs = Join-Path $dir 'FakeSetup.cs'
    $code = @'
using System;
using System.IO;
using System.Text;
class FakeSetup
{
    static int Main(string[] args)
    {
        try
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            string log = Path.Combine(dir, "fake-setup.log");
            string line = DateTime.Now.ToString("o") + " argv: " + string.Join(" ", args) + "\r\n";
            File.AppendAllText(log, line, new UTF8Encoding(false));
        }
        catch { }
        return 5;
    }
}
'@
    Write-Utf8File -Path $cs -Text $code
    $oldPref = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $outText = & $csc /nologo /target:exe "/out:$OutExe" $cs 2>&1
    $rc = $LASTEXITCODE
    $ErrorActionPreference = $oldPref
    if ($rc -ne 0 -or -not (Test-Path -LiteralPath $OutExe)) { throw "编译 FakeSetup 失败（exit=$rc）：$($outText -join ' ')" }
}

function Invoke-Scenario-NewInstallerFail {
    param([string]$NewBaseExe, [string]$NewBaseVersion)
    $name = 'S5_new_updater_installer_nonzero'
    $title = '正式新版更新器：假安装器返回 5 → FAIL 标记 → 重启提示失败'
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $ctx = $null; $checks = New-Object System.Collections.ArrayList; $notes = ''
    $fakeTarget = Get-NextPatchVersion -Version3 $NewBaseVersion
    try {
        $fakeExe = Join-Path $script:RunDir 'fake-setup\FakeSetup.exe'
        Build-FakeSetupExe -OutExe $fakeExe
        $ctx = New-UpdateScenario -Name $name -FolderName '安装失败 中文 路径' -BaseExeOverride $NewBaseExe -FeedVersion $fakeTarget -PayloadFile $fakeExe -Notes 'E2E S5 假安装器返回 5'
        [void](Start-IsolatedApp -Ctx $ctx)
        $watch = Watch-UpdateDialogs -ProcId $ctx.OldPid -DialogLog $ctx.DialogLog -TimeoutSec 90
        $ctx.DialogWatch = $watch
        $newProc = $null
        if ($watch.OldExited) {
            $newProc = Wait-ForNewApp -AppExe $ctx.AppExe -TimeoutSec 120 -Ctx $ctx
        }
        $watch2 = $null
        if ($newProc) {
            $ctx.NewPid = [int]$newProc.Id
            $watch2 = Watch-UpdateDialogs -ProcId $ctx.NewPid -DialogLog $ctx.DialogLog -TimeoutSec 60 -StopAfterAck
            Start-Sleep -Milliseconds 1800
        }
        Update-Observations -Ctx $ctx
        $b = Get-ScenarioBasics -Ctx $ctx
        $httpOk = $b.HttpLog -match ('GET /' + [regex]::Escape($ctx.FeedFileName) + ' HTTP/1\.1" 200')
        $markerText = (Get-CapturedMarkerText -Ctx $ctx).Trim()
        $newAlive = $false; if ($ctx.NewPid -gt 0) { $newAlive = [bool](Get-Process -Id $ctx.NewPid -ErrorAction SilentlyContinue) }
        # <=1.85.19 假安装器日志在 updates 根；1.85.20+ 在 attempts\<guid>（消费后目录被清理，只剩轮询快照）
        $fakeLog = ''
        foreach ($cand in @((Join-Path $ctx.AppDir 'data\updates\fake-setup.log'), (Get-AttemptSnapshotFile -Ctx $ctx -Name 'fake-setup.log'))) {
            if ($cand -and (Test-Path -LiteralPath $cand)) { try { $fakeLog = Read-Utf8File -Path $cand; break } catch { } }
        }
        $targetEsc = [regex]::Escape($fakeTarget)
        $failDialogShown = Test-DialogLogged -Ctx $ctx -ButtonRegex '^知道了$' -MessageRegex ('上次自动升级到\s*' + $targetEsc + '.*(失败|FAIL)')
        $failDialogMsg = Get-DialogMessageLogged -Ctx $ctx -ButtonRegex '^知道了$' -MessageRegex ('上次自动升级到\s*' + $targetEsc)
        $successLog = $b.AppLog -match ('自动升级成功[：:]\s*v?' + $targetEsc)
        Add-Check $checks '假安装器为真实可执行文件且清单哈希/大小与实际一致' ((Test-Path -LiteralPath $fakeExe) -and ($ctx.ExpectedSha -eq (Get-FileSha256 -Path $fakeExe))) "sha=$($ctx.ExpectedSha.Substring(0,12))… size=$($ctx.ExpectedSize)"
        Add-Check $checks '发现新版并点击“确定”' (Test-DialogLogged -Ctx $ctx -ButtonRegex '^确定$' -MessageRegex '发现新版本') (Get-DialogMessageLogged -Ctx $ctx -ButtonRegex '^确定$' -MessageRegex '发现新版本')
        Add-Check $checks '点击“知道了”确认下载并校验完成' (Test-DialogLogged -Ctx $ctx -ButtonRegex '^知道了$' -MessageRegex '下载并校验完成') (Get-DialogMessageLogged -Ctx $ctx -ButtonRegex '^知道了$' -MessageRegex '下载并校验完成')
        Add-Check $checks 'HTTP 更新源真实返回假 Setup 200' $httpOk ("GET /$($ctx.FeedFileName) 200=" + $httpOk)
        Add-Check $checks '旧进程退出并出现重启后的进程' ([bool]($watch.OldExited -and $newProc)) "oldExited=$($watch.OldExited) newPid=$($ctx.NewPid)"
        Add-Check $checks '假安装器真实被启动，参数含 /VERYSILENT、/DIR 中文路径与 /LOG' (($fakeLog -match '/VERYSILENT') -and ($fakeLog -match [regex]::Escape('/DIR=' + $ctx.AppDir)) -and ($fakeLog -match '/LOG=')) ("fakeLog: " + ($fakeLog -replace "`r?`n", ' | '))
        Add-Check $checks 'update.log 位于中文预期路径且记录 installer exit code 5' ($b.UpdateLog -match 'installer exit code 5') ("exists=$($b.UpdateLogExists) log=" + ($b.UpdateLog -replace "`r?`n", ' | '))
        Add-Check $checks '更新脚本结果标记 update-result.txt 捕获到 FAIL 5' ($markerText -match '^FAIL 5$') "capturedMarker=[$markerText]"
        Add-Check $checks '重启后明确提示失败（含目标版本、FAIL 5 与当前版本），未误报成功' ([bool]$failDialogShown -and -not $successLog) ("failureDialog=" + $failDialogShown + " falseSuccessLog=" + $successLog + " msg=" + ($failDialogMsg -replace "`r?`n", ' / '))
        Add-Check $checks '提示处理完成后 pending.json 与 update-result.txt 均已清除' ((-not (Test-Path -LiteralPath $b.PendingPath)) -and (-not (Test-Path -LiteralPath $b.ResultPath))) ("pendingExists=" + (Test-Path -LiteralPath $b.PendingPath) + " resultExists=" + (Test-Path -LiteralPath $b.ResultPath))
        Add-Check $checks 'TakePendingReport 消费后 attempts 目录无本次残留' (@(Get-AttemptLeftoverDirs -Ctx $ctx).Count -eq 0) ("leftoverAttemptDirs=" + (@(Get-AttemptLeftoverDirs -Ctx $ctx).Count))
        Add-Check $checks '提示后应用仍为原版本并可正常运行' ($newAlive -and ($b.InstalledVer -eq $NewBaseVersion)) "alive=$newAlive installed=$($b.InstalledVer)"
        $notes = "失败路径：Setup 由真实可执行 FakeSetup.exe 替代（清单哈希/大小正确，实际被 cmd 启动，返回 5 并在 updates\fake-setup.log 记录收到的参数；不是 Inno 安装包，因此本场景只证明非零退出处理，不证明 Inno 失败语义）。真实 Inno 成功路径由 S1/S3/S4 覆盖。"
    } catch {
        Add-Check $checks '场景执行未抛异常' $false ("$($_.Exception.Message) @ line $($_.InvocationInfo.ScriptLineNumber)")
        Write-Host ("  [场景异常] " + $_.Exception.Message + " @ line " + $_.InvocationInfo.ScriptLineNumber) -ForegroundColor Yellow
    } finally {
        if ($ctx) {
            try { $ctx.Cleanup = @(Stop-ScenarioOwnedProcesses -Ctx $ctx) } catch { $notes += " 清理异常:$($_.Exception.Message)" }
            try { Save-ScenarioEvidence -Ctx $ctx } catch { $notes += " 证据保存异常:$($_.Exception.Message)" }
        }
    }
    $status = Get-ChecksStatus -Checks $checks
    $evDir = if ($ctx) { $ctx.EvidenceDir } else { '' }
    $r = New-ScenarioResult -Name $name -Title $title -Status $status -Checks $checks -Notes $notes -EvidenceDir $evDir -DurationSec $sw.Elapsed.TotalSeconds
    try { Save-JsonFile -Path (Join-Path $script:RunDir ($name + '\result.json')) -Object $r } catch { }
    Write-Host ("[{0}] {1} — {2}" -f $status, $name, $title) -ForegroundColor $(if ($status -eq 'PASS') { 'Green' } else { 'Red' })
    return $r
}

function Invoke-Scenario-NewBadSha {
    param([string]$NewBaseExe, [string]$NewBaseVersion)
    $name = 'S6_new_updater_bad_sha256'
    $title = '正式新版更新器：清单 sha256 错误 → 拒绝校验并明确报错，不产生 pending'
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $ctx = $null; $checks = New-Object System.Collections.ArrayList; $notes = ''
    $fakeTarget = Get-NextPatchVersion -Version3 $NewBaseVersion
    try {
        $ctx = New-UpdateScenario -Name $name -FolderName '校验失败 中文 路径' -BaseExeOverride $NewBaseExe -FeedVersion $fakeTarget -PayloadFile $script:SetupPath -WrongSha -Notes 'E2E S6 错误 sha256'
        [void](Start-IsolatedApp -Ctx $ctx)
        $watch = Watch-UpdateDialogs -ProcId $ctx.OldPid -DialogLog $ctx.DialogLog -TimeoutSec 90 -StopAfterAck
        $ctx.DialogWatch = $watch
        Start-Sleep -Milliseconds 1500
        Update-Observations -Ctx $ctx
        $b = Get-ScenarioBasics -Ctx $ctx
        $httpOk = $b.HttpLog -match ('GET /' + [regex]::Escape($ctx.FeedFileName) + ' HTTP/1\.1" 200')
        $targetEsc = [regex]::Escape($fakeTarget)
        $errorDialogShown = Test-DialogLogged -Ctx $ctx -ButtonRegex '^知道了$' -MessageRegex ('下载/校验\s*v?' + $targetEsc + '\s*失败')
        $errorDialogMsg = Get-DialogMessageLogged -Ctx $ctx -ButtonRegex '^知道了$' -MessageRegex '下载/校验'
        $alive = [bool](Get-Process -Id $ctx.OldPid -ErrorAction SilentlyContinue)
        $finalSetup = Join-Path $ctx.AppDir ('data\updates\' + $ctx.FeedFileName)
        $partSetup = $finalSetup + '.part'
        $nonGtbox = @($ctx.State.Processes.Values | Where-Object { $_.name -notmatch '^GTBox\.exe$' })
        $successLog = $b.AppLog -match '自动升级成功'
        Add-Check $checks '发现新版并点击“确定”' (Test-DialogLogged -Ctx $ctx -ButtonRegex '^确定$' -MessageRegex '发现新版本') (Get-DialogMessageLogged -Ctx $ctx -ButtonRegex '^确定$' -MessageRegex '发现新版本')
        Add-Check $checks 'HTTP 更新源确实返回了 Setup 200（下载发生后校验拒绝）' $httpOk ("GET /$($ctx.FeedFileName) 200=" + $httpOk)
        Add-Check $checks '明确弹出“下载/校验 v<目标> 失败”错误并点击“知道了”' ([bool]$errorDialogShown -and $watch.AckClicked) ("dialog=" + ($errorDialogMsg -replace "`r?`n", ' / '))
        Add-Check $checks '错误对话框说明哈希/大小校验不通过' ($errorDialogMsg -match 'SHA-256|哈希|校验不通过|文件大小') ("msg=" + ($errorDialogMsg -replace "`r?`n", ' / '))
        Add-Check $checks '坏安装包已被删除（最终文件与 .part 均不存在）' ((-not (Test-Path -LiteralPath $finalSetup)) -and (-not (Test-Path -LiteralPath $partSetup))) "finalExists=$(Test-Path -LiteralPath $finalSetup) partExists=$(Test-Path -LiteralPath $partSetup)"
        Add-Check $checks '未产生 pending.json / update-result.txt' ((-not (Test-Path -LiteralPath $b.PendingPath)) -and (-not (Test-Path -LiteralPath $b.ResultPath))) "pendingExists=$(Test-Path -LiteralPath $b.PendingPath) resultExists=$(Test-Path -LiteralPath $b.ResultPath)"
        $leftAttempts = @(Get-AttemptLeftoverDirs -Ctx $ctx)
        $leftParts = @(Get-ChildItem -LiteralPath (Join-Path $ctx.AppDir 'data\updates') -Recurse -File -Filter '*.part' -ErrorAction SilentlyContinue)
        Add-Check $checks '校验失败后本次 attempt 目录已清理且无 .part 残留' (($leftAttempts.Count -eq 0) -and ($leftParts.Count -eq 0)) ("leftoverAttemptDirs=" + $leftAttempts.Count + " leftoverPartFiles=" + $leftParts.Count)
        Add-Check $checks '未启动 wscript/cmd/Setup 安装链（观测进程只有 GTBox 自身）' ($nonGtbox.Count -eq 0) ("观测到: " + ((@($ctx.State.Processes.Values | ForEach-Object { $_.name + '#' + $_.pid })) -join ', '))
        Add-Check $checks '应用仍为原版本且进程存活，未误报升级成功' ($alive -and ($b.InstalledVer -eq $NewBaseVersion) -and (-not $successLog)) "alive=$alive installed=$($b.InstalledVer) successLog=$successLog"
        $notes = '失败路径：清单 sha256 全 0（与实际真实 Setup 的 SHA-256 不符），大小正确。真实下载后校验失败、删除坏包、提示错误并留在原版本，不产生 pending、不进入安装脚本。'
    } catch {
        Add-Check $checks '场景执行未抛异常' $false ("$($_.Exception.Message) @ line $($_.InvocationInfo.ScriptLineNumber)")
        Write-Host ("  [场景异常] " + $_.Exception.Message + " @ line " + $_.InvocationInfo.ScriptLineNumber) -ForegroundColor Yellow
    } finally {
        if ($ctx) {
            try { $ctx.Cleanup = @(Stop-ScenarioOwnedProcesses -Ctx $ctx) } catch { $notes += " 清理异常:$($_.Exception.Message)" }
            try { Save-ScenarioEvidence -Ctx $ctx } catch { $notes += " 证据保存异常:$($_.Exception.Message)" }
        }
    }
    $status = Get-ChecksStatus -Checks $checks
    $evDir = if ($ctx) { $ctx.EvidenceDir } else { '' }
    $r = New-ScenarioResult -Name $name -Title $title -Status $status -Checks $checks -Notes $notes -EvidenceDir $evDir -DurationSec $sw.Elapsed.TotalSeconds
    try { Save-JsonFile -Path (Join-Path $script:RunDir ($name + '\result.json')) -Object $r } catch { }
    Write-Host ("[{0}] {1} — {2}" -f $status, $name, $title) -ForegroundColor $(if ($status -eq 'PASS') { 'Green' } else { 'Red' })
    return $r
}

function Invoke-Scenario-OfficialSuccess {
    param($OfficialBase, [string]$Label)
    $name = "S7_official_$($OfficialBase.Version)_to_$($script:TargetVersion)"
    $title = "官方构建 $($OfficialBase.Version) → $($script:TargetVersion)：中文路径真实自动更新"
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $ctx = $null; $checks = New-Object System.Collections.ArrayList; $notes = ''
    try {
        $ctx = New-UpdateScenario -Name $name -FolderName '官方基线 中文 路径' -BaseExeOverride $OfficialBase.ExePath -FeedVersion $script:TargetVersion -PayloadFile $script:SetupPath -Notes "E2E S7 官方 $($OfficialBase.Version)"
        $oldVer = Get-ExeVersion3 -Path $ctx.AppExe
        [void](Start-IsolatedApp -Ctx $ctx)
        $watch = Watch-UpdateDialogs -ProcId $ctx.OldPid -DialogLog $ctx.DialogLog -TimeoutSec 90
        $ctx.DialogWatch = $watch
        $newProc = $null
        if ($watch.OldExited) {
            $newProc = Wait-ForNewApp -AppExe $ctx.AppExe -TimeoutSec 240 -Ctx $ctx
        }
        if ($newProc) { $ctx.NewPid = [int]$newProc.Id; [void](Wait-ForStartupReport -Ctx $ctx -TargetVersion $script:TargetVersion -TimeoutSec 25) }
        Start-Sleep -Milliseconds 1000
        Update-Observations -Ctx $ctx
        $b = Get-ScenarioBasics -Ctx $ctx
        $targetEsc = [regex]::Escape($script:TargetVersion)
        $httpOk = $b.HttpLog -match ('GET /' + [regex]::Escape($ctx.FeedFileName) + ' HTTP/1\.1" 200')
        $newAlive = $false; if ($ctx.NewPid -gt 0) { $newAlive = [bool](Get-Process -Id $ctx.NewPid -ErrorAction SilentlyContinue) }
        $markerText = (Get-CapturedMarkerText -Ctx $ctx).Trim()
        Add-Check $checks "运行基线为官方构建 $($OfficialBase.Version)" (($oldVer -eq $OfficialBase.Version) -and ($oldVer -ne $script:OldVersion -or $Label -eq 'dist')) "oldVer=$oldVer exe=$($OfficialBase.ExePath)"
        Add-Check $checks '发现新版并点击“确定”' (Test-DialogLogged -Ctx $ctx -ButtonRegex '^确定$' -MessageRegex '发现新版本') (Get-DialogMessageLogged -Ctx $ctx -ButtonRegex '^确定$' -MessageRegex '发现新版本')
        Add-Check $checks '点击“知道了”确认下载并校验完成' (Test-DialogLogged -Ctx $ctx -ButtonRegex '^知道了$' -MessageRegex '下载并校验完成') (Get-DialogMessageLogged -Ctx $ctx -ButtonRegex '^知道了$' -MessageRegex '下载并校验完成')
        Add-Check $checks 'HTTP 更新源真实返回 Setup 200' $httpOk ("GET /$($ctx.FeedFileName) 200=" + $httpOk)
        Add-Check $checks '旧进程退出并出现重启后的新版进程' ([bool]($watch.OldExited -and $newProc)) "oldExited=$($watch.OldExited) newPid=$($ctx.NewPid)"
        Add-Check $checks 'update.log 位于中文预期路径且记录 installer exit code 0' ($b.UpdateLog -match 'installer exit code 0') ("exists=$($b.UpdateLogExists) log=" + ($b.UpdateLog -replace "`r?`n", ' | '))
        Add-Check $checks 'Inno 安装日志记录 Installation process succeeded' ([bool]$b.Inno.Success) "exists=$($b.Inno.Exists) size=$($b.Inno.Size)"
        Add-Check $checks '安装目录 GTBox.exe 版本已变为目标版本' ($b.InstalledVer -eq $script:TargetVersion) "installed=$($b.InstalledVer) expected=$($script:TargetVersion)"
        Add-Check $checks '重启后的新版 GTBox 进程在运行' ([bool]$newAlive) "newPid=$($ctx.NewPid) alive=$newAlive"
        Add-Check $checks '安装脚本结果标记 update-result.txt 捕获到 OK' ($markerText -match '^OK$') "capturedMarker=[$markerText]"
        Add-Check $checks '新版启动后报告升级成功且 pending.json 已清除' (($b.AppLog -match ('自动升级成功[：:]\s*v?' + $targetEsc)) -and -not (Test-Path -LiteralPath $b.PendingPath)) ("pendingExists=" + (Test-Path -LiteralPath $b.PendingPath) + " appLogHasSuccess=" + ($b.AppLog -match '自动升级成功'))
        Add-Check $checks '升级后用户设置保留' (Test-SettingsPreserved -AppDir $ctx.AppDir -FeedUrl $ctx.FeedUrl) 'settings.after.selected.json'
        $notes = "官方构建基线 $($OfficialBase.Version)（来自 dist）在中文+空格路径下自动更新到 $($script:TargetVersion) 成功。"
    } catch {
        Add-Check $checks '场景执行未抛异常' $false ("$($_.Exception.Message) @ line $($_.InvocationInfo.ScriptLineNumber)")
        Write-Host ("  [场景异常] " + $_.Exception.Message + " @ line " + $_.InvocationInfo.ScriptLineNumber) -ForegroundColor Yellow
    } finally {
        if ($ctx) {
            try { $ctx.Cleanup = @(Stop-ScenarioOwnedProcesses -Ctx $ctx) } catch { $notes += " 清理异常:$($_.Exception.Message)" }
            try { Save-ScenarioEvidence -Ctx $ctx } catch { $notes += " 证据保存异常:$($_.Exception.Message)" }
        }
    }
    $status = Get-ChecksStatus -Checks $checks
    $evDir = if ($ctx) { $ctx.EvidenceDir } else { '' }
    $r = New-ScenarioResult -Name $name -Title $title -Status $status -Checks $checks -Notes $notes -EvidenceDir $evDir -DurationSec $sw.Elapsed.TotalSeconds
    try { Save-JsonFile -Path (Join-Path $script:RunDir ($name + '\result.json')) -Object $r } catch { }
    Write-Host ("[{0}] {1} — {2}" -f $status, $name, $title) -ForegroundColor $(if ($status -eq 'PASS') { 'Green' } else { 'Red' })
    return $r
}

function Invoke-Scenario-GcProtection {
    param([string]$NewExe)
    $name = 'S8_gc_orphan_attempt_protection'
    $title = '孤儿 attempts 24h GC：删除超龄孤儿、保留 pending 引用的当前 attempt'
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $ctx = $null; $checks = New-Object System.Collections.ArrayList; $notes = ''
    try {
        $ctx = New-UpdateScenario -Name $name -FolderName 'GC 保护 中文 路径' -BaseExeOverride $NewExe -FeedVersion $script:TargetVersion -PayloadFile $script:SetupPath -Notes 'E2E S8 GC 保护'
        # 暂停自动检查，避免 3 秒后自动弹确认框干扰 GC 观察
        $sp = Join-Path $ctx.AppDir 'data\settings.json'
        $st = (Read-Utf8File -Path $sp) | ConvertFrom-Json
        $st.UpdateAutoCheck = $false
        Write-Utf8File -Path $sp -Text ($st | ConvertTo-Json -Depth 6)
        $upd = Join-Path $ctx.AppDir 'data\updates'
        $attempts = Join-Path $upd 'attempts'
        [void](New-Item -ItemType Directory -Path $attempts -Force)
        $oldOrphan = Join-Path $attempts ('old-orphan-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
        $keepAttempt = Join-Path $attempts ('pending-current-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
        foreach ($d in @($oldOrphan, $keepAttempt)) { [void](New-Item -ItemType Directory -Path $d -Force) }
        Write-Utf8File -Path (Join-Path $oldOrphan 'orphan.txt') -Text 'old orphan should be GCed'
        Write-Utf8File -Path (Join-Path $oldOrphan 'update-result.txt') -Text 'STALE'
        Write-Utf8File -Path (Join-Path $keepAttempt 'apply-update.cmd') -Text '@echo off rem keep'
        $gcTarget = Get-NextPatchVersion -Version3 $script:TargetVersion
        Write-Utf8File -Path (Join-Path $keepAttempt ("GTBox-$gcTarget-Setup.exe")) -Text 'dummy'
        $nowMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
        $pending = [ordered]@{
            Version    = $gcTarget
            SetupPath  = (Join-Path $keepAttempt ("GTBox-$gcTarget-Setup.exe"))
            AppDir     = $ctx.AppDir
            StartedAt  = ($nowMs - 3000)
            AttemptDir = $keepAttempt
            ResultPath = (Join-Path $keepAttempt 'update-result.txt')
        }
        Write-Utf8File -Path (Join-Path $upd 'pending.json') -Text ($pending | ConvertTo-Json -Depth 5)
        $oldTime = (Get-Date).AddHours(-25)
        foreach ($d in @($oldOrphan, $keepAttempt)) { (Get-Item -LiteralPath $d).LastWriteTime = $oldTime }
        [void](Start-IsolatedApp -Ctx $ctx)
        $deadline = (Get-Date).AddSeconds(20)
        $gcLog = ''
        while ((Get-Date) -lt $deadline) {
            $gcLog = Get-AppLogText -Ctx $ctx
            if ((-not (Test-Path -LiteralPath $oldOrphan)) -and ($gcLog -match '已清理超龄孤儿更新尝试目录')) { break }
            Start-Sleep -Milliseconds 500
        }
        Start-Sleep -Milliseconds 500
        $gcLog = Get-AppLogText -Ctx $ctx
        $alive = [bool](Get-Process -Id $ctx.OldPid -ErrorAction SilentlyContinue)
        $keepCmdPath = Join-Path $keepAttempt 'apply-update.cmd'
        $keepAlive = Test-Path -LiteralPath $keepCmdPath
        $keepContent = ''; if ($keepAlive) { try { $keepContent = Read-Utf8File -Path $keepCmdPath } catch { } }
        $pendingTarget = Join-Path $upd 'pending.json'
        $pendingAlive = Test-Path -LiteralPath $pendingTarget
        $pendingOk = $false
        if ($pendingAlive) { try { $pj = (Read-Utf8File -Path $pendingTarget) | ConvertFrom-Json; $pendingOk = ($pj.AttemptDir -eq $keepAttempt -and $pj.Version -eq $gcTarget) } catch { } }
        $unexpectedMarker = Test-Path -LiteralPath (Join-Path $keepAttempt 'update-result.txt')
        Add-Check $checks '应用启动后进程存活（已暂停自动检查）' ([bool]$alive) "pid=$($ctx.OldPid) alive=$alive"
        Add-Check $checks '超龄(25h前)且无 pending 引用的孤儿 attempt 被启动 GC 删除' ((-not (Test-Path -LiteralPath $oldOrphan)) -and ($gcLog -match '已清理超龄孤儿更新尝试目录')) ("oldOrphanExists=" + (Test-Path -LiteralPath $oldOrphan) + " logHasGc=" + ($gcLog -match '已清理超龄孤儿更新尝试目录'))
        Add-Check $checks '即使 mtime 超过 24h，被 pending.AttemptDir/ResultPath 引用的当前 attempt 仍保留且内容完整' ((Test-Path -LiteralPath $keepAttempt) -and $keepAlive -and ($keepContent -match 'keep')) ("keepDirExists=" + (Test-Path -LiteralPath $keepAttempt) + " cmdExists=$keepAlive")
        Add-Check $checks 'GC 后 pending.json 仍存在且 AttemptDir/Version 未被改写' ($pendingAlive -and $pendingOk) "pendingExists=$pendingAlive contentOk=$pendingOk"
        Add-Check $checks '当前 attempt 未被误消费：不产生结果标记，升级窗口内不误报失败' (-not $unexpectedMarker) "unexpectedResultFile=$unexpectedMarker"
        $notes = '真实启动 1.85.23 应用（UpdateAutoCheck=false），预置两个 LastWriteTime=25 小时前的 attempt 目录：一个未被 pending 引用（旧孤儿），一个被 pending.AttemptDir/ResultPath 引用且 StartedAt=当前-3秒、无结果标记（处于 10 分钟升级窗口内，目标 1.85.24 > 当前 1.85.23）。启动 TakePendingReport 在窗口内不清理 pending，并调用 CleanupOrphanAttempts：旧孤儿被删除，被引用 attempt（超 24h 也保留）与 pending.json 均保留，无结果标记被误写/误消费。'
    } catch {
        Add-Check $checks '场景执行未抛异常' $false ("$($_.Exception.Message) @ line $($_.InvocationInfo.ScriptLineNumber)")
        Write-Host ("  [场景异常] " + $_.Exception.Message + " @ line " + $_.InvocationInfo.ScriptLineNumber) -ForegroundColor Yellow
    } finally {
        if ($ctx) {
            try { $ctx.Cleanup = @(Stop-ScenarioOwnedProcesses -Ctx $ctx) } catch { $notes += " 清理异常:$($_.Exception.Message)" }
            try { Save-ScenarioEvidence -Ctx $ctx } catch { $notes += " 证据保存异常:$($_.Exception.Message)" }
        }
    }
    $status = Get-ChecksStatus -Checks $checks
    $evDir = if ($ctx) { $ctx.EvidenceDir } else { '' }
    $r = New-ScenarioResult -Name $name -Title $title -Status $status -Checks $checks -Notes $notes -EvidenceDir $evDir -DurationSec $sw.Elapsed.TotalSeconds
    try { Save-JsonFile -Path (Join-Path $script:RunDir ($name + '\result.json')) -Object $r } catch { }
    Write-Host ("[{0}] {1} — {2}" -f $status, $name, $title) -ForegroundColor $(if ($status -eq 'PASS') { 'Green' } else { 'Red' })
    return $r
}

function New-UnverifiedResult {
    param([string]$Name, [string]$Title, [string]$Reason)
    return (New-ScenarioResult -Name $Name -Title $Title -Status 'UNVERIFIED' -Checks @() -Notes $Reason -EvidenceDir '' -DurationSec 0)
}

# ============================================================================
# 主流程
# ============================================================================
$script:StartedAt = Get-Date
$script:RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path.TrimEnd('\')
if (-not (Test-Path -LiteralPath $OldInstallDir)) { throw "旧版安装目录不存在：$OldInstallDir" }
$OldInstallDir = (Resolve-Path -LiteralPath $OldInstallDir).Path.TrimEnd('\')
$script:OldInstallDir = $OldInstallDir
$script:WorkRoot = $WorkRoot
if (-not (Test-Path -LiteralPath $WorkRoot)) { [void](New-Item -ItemType Directory -Path $WorkRoot -Force) }
$script:WorkRoot = (Resolve-Path -LiteralPath $WorkRoot).Path.TrimEnd('\')
$script:RunDir = Join-Path $script:WorkRoot ('runs\' + ($script:StartedAt.ToString('yyyyMMdd-HHmmss')))
if (Test-Path -LiteralPath $script:RunDir) { $script:RunDir = $script:RunDir + '-' + $PID }
[void](New-Item -ItemType Directory -Path $script:RunDir -Force)

# 解析目标 Setup（默认 dist 下版本最高者）
if (-not $SetupPath) {
    $candidates = @()
    foreach ($f in @(Get-ChildItem -LiteralPath (Join-Path $script:RepoRoot 'dist') -File -Filter 'GTBox-*-Setup.exe' -ErrorAction SilentlyContinue)) {
        if ($f.Name -match '^GTBox-(\d+\.\d+\.\d+)-Setup\.exe$') {
            $candidates += [pscustomobject]@{ File = $f; Version = $Matches[1] }
        }
    }
    if ($candidates.Count -eq 0) { throw 'dist 下找不到 GTBox-<x.y.z>-Setup.exe，请用 -SetupPath 指定新版本安装包' }
    $pick = $candidates | Sort-Object { [version]$_.Version } -Descending | Select-Object -First 1
    $SetupPath = $pick.File.FullName
}
if (-not (Test-Path -LiteralPath $SetupPath)) { throw "找不到新版本 Setup：$SetupPath" }
$SetupPath = (Resolve-Path -LiteralPath $SetupPath).Path
$script:SetupPath = $SetupPath
$script:TargetVersion = ''
if ((Split-Path -Leaf $SetupPath) -match '^GTBox-(\d+\.\d+\.\d+)-Setup\.exe$') { $script:TargetVersion = $Matches[1] }
if (-not $script:TargetVersion) { throw "无法从 Setup 文件名解析三段版本号：$SetupPath" }
$OldVersion = Get-ExeVersion3 -Path (Join-Path $OldInstallDir 'GTBox.exe')
$script:OldVersion = $OldVersion
if (-not $OldVersion) { throw "无法读取旧版 GTBox.exe 版本：$OldInstallDir" }
if (-not ([version]$script:TargetVersion -gt [version]$OldVersion)) { throw "目标 Setup 版本 $($script:TargetVersion) 不高于旧版 $OldVersion" }

$meta = [ordered]@{
    runId                = (Split-Path -Leaf $script:RunDir)
    startedAt            = $script:StartedAt.ToString('o')
    finishedAt           = ''
    computer             = $env:COMPUTERNAME
    user                 = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
    psVersion            = $PSVersionTable.PSVersion.ToString()
    culture              = (Get-Culture).Name
    oemCodePage          = [System.Text.Encoding]::Default.CodePage
    repoRoot             = $script:RepoRoot
    repoHead             = (& git -C $script:RepoRoot rev-parse HEAD 2>$null | Select-Object -First 1)
    repoDirtyPorcelain   = (& git -C $script:RepoRoot status --porcelain 2>$null | Out-String)
    oldInstallSource     = $OldInstallDir
    oldVersion           = $OldVersion
    targetSetupPath      = $SetupPath
    targetVersion        = $script:TargetVersion
    targetSetupSize      = (Get-Item -LiteralPath $SetupPath).Length
    targetSetupSha256    = (Get-FileSha256 -Path $SetupPath)
    targetSetupMtime     = (Get-Item -LiteralPath $SetupPath).LastWriteTime.ToString('o')
    distTargetExeVersion = (Get-ExeVersion3 -Path (Join-Path $script:RepoRoot ("dist\GTBox-$($script:TargetVersion)-win-x64\GTBox.exe")))
    python               = (Get-Command python.exe -ErrorAction SilentlyContinue).Source
    dotnet               = (Get-Command dotnet.exe -ErrorAction SilentlyContinue).Source
}
Write-Host '================ GTBox 自动更新隔离 E2E ================' -ForegroundColor Cyan
Write-Host ("RunId      : {0}" -f $meta.runId)
Write-Host ("Repo HEAD  : {0}" -f $meta.repoHead)
Write-Host ("旧版来源   : {0}（GTBox {1}）" -f $OldInstallDir, $OldVersion)
Write-Host ("目标 Setup : {0}（{1}，{2} bytes，sha256 {3}…）" -f $SetupPath, $script:TargetVersion, $meta.targetSetupSize, $meta.targetSetupSha256.Substring(0, 12))
Write-Host ("输出目录   : {0}" -f $script:RunDir)

# 如果其他代理正在跑 GTBox 自测，先等它自行退出（不结束它）；它可能导致旧 cmd 的全局 tasklist 等待变长。
$foreign = @(Get-Process -Name GTBox -ErrorAction SilentlyContinue)
if ($foreign.Count -gt 0) {
    Write-Host ("检测到其他 GTBox 进程 {0} 个，等待其自行退出（最多 90 秒，不结束无关进程）…" -f $foreign.Count) -ForegroundColor Yellow
    $waitUntil = (Get-Date).AddSeconds(90)
    while ((Get-Date) -lt $waitUntil -and @(Get-Process -Name GTBox -ErrorAction SilentlyContinue).Count -gt 0) { Start-Sleep -Milliseconds 1000 }
}
$meta['foreignGtboxAtStart'] = @($foreign | ForEach-Object { [ordered]@{ pid = $_.Id; path = $_.Path } })

$results = New-Object System.Collections.ArrayList

# ---- S1 / S2：旧版更新器 ----
if ($SkipOldAscii) {
    $results.Add((New-UnverifiedResult -Name 'S1_old_ascii_update' -Title '旧版 1.85.10 更新器：ASCII 路径真实自动更新' -Reason '调用方传入 -SkipOldAscii，未执行')) | Out-Null
} else {
    $results.Add((Invoke-Scenario-OldAscii)) | Out-Null
}
if ($SkipOldChinese) {
    $results.Add((New-UnverifiedResult -Name 'S2_old_chinese_path_update' -Title '旧版 1.85.10 更新器：中文和空格路径真实自动更新' -Reason '调用方传入 -SkipOldChinese，未执行')) | Out-Null
} else {
    $results.Add((Invoke-Scenario-OldChinese)) | Out-Null
}

# ---- S3：当前源码构建的新更新器（降一个 patch 作为可更新基线） ----
$buildInfo = $null
$buildSummary = $null
if ($SkipNewUpdatedBuild) {
    $results.Add((New-UnverifiedResult -Name 'S3_new_updater_chinese_success' -Title '当前源码构建的新更新器（降版本基线）：中文路径真实自动更新成功' -Reason '调用方传入 -SkipNewUpdatedBuild，未执行')) | Out-Null
} else {
    $baseVersion = Get-PrevPatchVersion -Version3 $script:TargetVersion
    $buildInfo = Get-OrBuildNewUpdaterBase -BaseVersion $baseVersion
    $buildSummary = [ordered]@{ ok = $buildInfo.Ok; reason = $buildInfo.Reason; baseVersion = $baseVersion; fingerprint = $buildInfo.Fingerprint; head = $buildInfo.Head; reused = $buildInfo.Reused; exePath = $buildInfo.ExePath; buildLog = $BuildInfo.BuildLog }
    if ($buildInfo.Ok) {
        $results.Add((Invoke-Scenario-NewSuccess -BuildInfo $buildInfo)) | Out-Null
    } else {
        $results.Add((New-UnverifiedResult -Name 'S3_new_updater_chinese_success' -Title '当前源码构建的新更新器（降版本基线）：中文路径真实自动更新成功' -Reason ("无法构建当前源码的新更新器基线，未执行：$($buildInfo.Reason)"))) | Out-Null
    }
}

# ---- 找到正式目标版的新版可执行文件（dist win-x64 或 S3 安装后的文件）用于失败/错配路径 ----
$newOfficialExe = ''
$cand = Join-Path $script:RepoRoot ("dist\GTBox-$($script:TargetVersion)-win-x64\GTBox.exe")
if ((Test-Path -LiteralPath $cand) -and ((Get-ExeVersion3 -Path $cand) -eq $script:TargetVersion)) { $newOfficialExe = $cand }
if (-not $newOfficialExe) {
    $s3installed = Join-Path $script:RunDir ("S3_new_updater_chinese_success\新版更新器 中文 路径\GTBox.exe")
    if ((Test-Path -LiteralPath $s3installed) -and ((Get-ExeVersion3 -Path $s3installed) -eq $script:TargetVersion)) { $newOfficialExe = $s3installed }
}
if (-not $newOfficialExe) {
    foreach ($d in @(Get-ChildItem -LiteralPath (Join-Path $script:RepoRoot 'dist') -Directory -Filter 'GTBox-*-win-x64' -ErrorAction SilentlyContinue)) {
        $exe = Join-Path $d.FullName 'GTBox.exe'
        if ((Test-Path -LiteralPath $exe) -and ((Get-ExeVersion3 -Path $exe) -eq $script:TargetVersion)) { $newOfficialExe = $exe; break }
    }
}

if ($SkipNewFailurePaths) {
    foreach ($n in @('S4_new_updater_version_mismatch', 'S5_new_updater_installer_nonzero', 'S6_new_updater_bad_sha256')) {
        $results.Add((New-UnverifiedResult -Name $n -Title '新版失败/错配路径' -Reason '调用方传入 -SkipNewFailurePaths，未执行')) | Out-Null
    }
} elseif (-not $newOfficialExe) {
    foreach ($n in @('S4_new_updater_version_mismatch', 'S5_new_updater_installer_nonzero', 'S6_new_updater_bad_sha256')) {
        $results.Add((New-UnverifiedResult -Name $n -Title '新版失败/错配路径' -Reason "找不到版本为 $($script:TargetVersion) 的正式新版 GTBox.exe（dist\GTBox-$($script:TargetVersion)-win-x64\GTBox.exe 不存在且 S3 未安装成功），未执行")) | Out-Null
    }
} else {
    $results.Add((Invoke-Scenario-NewMismatch -NewBaseExe $newOfficialExe -NewBaseVersion $script:TargetVersion)) | Out-Null
    $results.Add((Invoke-Scenario-NewInstallerFail -NewBaseExe $newOfficialExe -NewBaseVersion $script:TargetVersion)) | Out-Null
    $results.Add((Invoke-Scenario-NewBadSha -NewBaseExe $newOfficialExe -NewBaseVersion $script:TargetVersion)) | Out-Null
}

# ---- S8：1.85.23+ 孤儿 attempts 24h GC 安全性（仅在正式新版 exe 可用且未跳过失败路径组时执行） ----
if ($newOfficialExe -and (-not $SkipNewFailurePaths)) {
    $results.Add((Invoke-Scenario-GcProtection -NewExe $newOfficialExe)) | Out-Null
}

# ---- S7：若 dist 里存在“高于 1.85.10 且低于目标版”的官方构建，则额外跑一次官方新版成功更新（中文路径） ----
# 1.85.12 的 VBS 仍是 UTF-8 无 BOM 的有缺陷构建；只把 >=1.85.13 的官方构建作为“已含修复的官方基线”，
# 避免 target=1.85.13 时拿有缺陷的 1.85.12 官方包再跑一次 S7 产生重复噪音（其缺陷已由 1.85.13 的 S3/S4/S5 覆盖）。
$officialBase = Get-OfficialAppExeBelowTarget -TargetVersion $script:TargetVersion -MinExclusiveVersion '1.85.12'
if ($SkipOfficialSuccess) {
    # 调用方显式跳过
} elseif ($officialBase) {
    $results.Add((Invoke-Scenario-OfficialSuccess -OfficialBase $officialBase -Label 'dist')) | Out-Null
}

# ---- 汇总输出 ----
$finishedAt = Get-Date
$meta['finishedAt'] = $finishedAt.ToString('o')
$statuses = @($results | ForEach-Object { $_.status })
$overall = 'PASS'; $exitCode = 0
if (@($statuses | Where-Object { $_ -eq 'FAIL' }).Count -gt 0) { $overall = 'FAIL'; $exitCode = 1 }
elseif (@($statuses | Where-Object { $_ -eq 'UNVERIFIED' }).Count -gt 0) { $overall = 'UNVERIFIED'; $exitCode = 2 }

$report = [ordered]@{
    runId       = $meta.runId
    overall     = $overall
    exitCode    = $exitCode
    startedAt   = $meta.startedAt
    finishedAt  = $meta.finishedAt
    meta        = $meta
    newUpdaterBaseBuild = $buildSummary
    officialNewExe = $newOfficialExe
    scenarios   = @($results)
    notes       = @(
        '本报告只基于 UI Automation 文本/按钮操作、HTTP 访问日志、进程观测、安装日志、文件版本/哈希/标记文件；未做截图或视觉验收，未启动真实游戏，未读写 H:\Game\Other\GTBox。',
        'S1/S3/S4/S7 的安装器为 dist 中真实 Inno Setup；S2 同样调用真实 Inno，但旧版 1.85.10 的 cmd 脚本在中文路径下未能定位安装器（故预期 FAIL，属于旧版真实缺陷，已在当前源码通过 VBS Unicode 环境变量修复并由 S3 验证）。S5 使用真实可执行假安装器返回 5，只验证非零退出处理；S6 校验失败未调用安装器。'
    )
}

# JSON
$jsonPath = Join-Path $script:RunDir 'result.json'
Save-JsonFile -Path $jsonPath -Object $report -Depth 14

# Markdown 摘要
$md = New-Object System.Text.StringBuilder
[void]$md.AppendLine("# GTBox 自动更新隔离 E2E 结果")
[void]$md.AppendLine('')
[void]$md.AppendLine("- RunId: $($meta.runId)")
[void]$md.AppendLine("- 总体结果: **$overall**（退出码 $exitCode）")
[void]$md.AppendLine("- 目标版本: $($script:TargetVersion)（Setup: $SetupPath）")
[void]$md.AppendLine("- 旧版来源: $OldInstallDir（GTBox $OldVersion）")
[void]$md.AppendLine("- 仓库 HEAD: $($meta.repoHead)（工作区脏: $(if ($meta.repoDirtyPorcelain.Trim()) { '是' } else { '否' })）")
[void]$md.AppendLine("- 结果 JSON: $jsonPath")
[void]$md.AppendLine('')
foreach ($r in $results) {
    [void]$md.AppendLine("## [$($r.status)] $($r.name) — $($r.title)")
    [void]$md.AppendLine('')
    [void]$md.AppendLine("- 证据目录: $($r.evidenceDir)")
    [void]$md.AppendLine("- 耗时: $($r.durationSec)s")
    if ($r.notes) { [void]$md.AppendLine("- 备注: $($r.notes)") }
    [void]$md.AppendLine('')
    foreach ($c in @($r.checks)) {
        $mark = if ($c.ok) { 'x' } else { ' ' }
        $detail = ([string]$c.detail) -replace "`r?`n", ' / '
        [void]$md.AppendLine("- [$mark] $($c.name)" + $(if ($detail) { " — $detail" } else { '' }))
    }
    [void]$md.AppendLine('')
}
$mdPath = Join-Path $script:RunDir 'result.md'
Write-Utf8File -Path $mdPath -Text $md.ToString()
Write-Utf8File -Path (Join-Path $script:WorkRoot 'latest-run.txt') -Text $script:RunDir

Write-Host ''
Write-Host '================ 汇总 ================' -ForegroundColor Cyan
foreach ($r in $results) {
    $color = switch ($r.status) { 'PASS' { 'Green' } 'FAIL' { 'Red' } default { 'Yellow' } }
    Write-Host ("[{0}] {1} — {2}" -f $r.status, $r.name, $r.title) -ForegroundColor $color
    foreach ($c in @($r.checks)) {
        if (-not $c.ok) { Write-Host ("      未通过: {0} :: {1}" -f $c.name, (([string]$c.detail) -replace "`r?`n", ' / ')) -ForegroundColor DarkYellow }
    }
}
Write-Host ("总体: {0}  退出码: {1}" -f $overall, $exitCode) -ForegroundColor $(if ($overall -eq 'PASS') { 'Green' } elseif ($overall -eq 'FAIL') { 'Red' } else { 'Yellow' })
Write-Host ("结果文件: {0}" -f $jsonPath)
Write-Host ("摘要文件: {0}" -f $mdPath)
Write-Host ("证据目录: {0}" -f $script:RunDir)
exit $exitCode
