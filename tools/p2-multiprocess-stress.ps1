[CmdletBinding()]
param(
    [ValidateRange(1, 20)]
    [int]$StressRounds = 3,
    [switch]$SkipBuild,
    [switch]$KeepTemp
)

# GTBox.Core 多进程提交协议压力测试。
# 只使用本脚本旁的独立探针项目和其下的隔离临时目录；不编译或启动 WPF/GUI，不修改生产源码。

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
try {
    [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
    $OutputEncoding = New-Object System.Text.UTF8Encoding($false)
} catch { }

$script:RepoRoot = Split-Path -Parent $PSScriptRoot
$script:ProbeRoot = Join-Path (Split-Path -Parent $script:RepoRoot) 'p2-stress-probe'
$script:CoreProject = Join-Path $script:RepoRoot 'src\GTBox.Core\GTBox.Core.csproj'
$script:ProbeProject = Join-Path $script:ProbeRoot 'p2-stress-probe.csproj'
$script:ProbeExe = Join-Path $script:ProbeRoot 'bin\Release\net10.0\p2-stress-probe.exe'
$script:CoreDll = Join-Path $script:RepoRoot 'src\GTBox.Core\bin\Release\net10.0\GTBox.Core.dll'
$script:ResultFile = Join-Path $script:ProbeRoot 'result.txt'
$script:TempRoot = Join-Path $script:ProbeRoot 'tmp'
$script:ArtifactsRoot = Join-Path $script:ProbeRoot 'artifacts'

$script:RunId = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + $PID
$script:RunShort = (Get-Date -Format 'HHmmss') + $PID.ToString()
$script:RunTemp = Join-Path $script:TempRoot ('run-' + $script:RunId)
$script:RunEvidence = Join-Path $script:ArtifactsRoot ('run-' + $script:RunId)
$script:RunPrepared = $false

$script:LogLines = New-Object 'System.Collections.Generic.List[string]'
$script:ActiveHandles = New-Object 'System.Collections.Generic.List[object]'
$script:ScenarioChecks = New-Object 'System.Collections.Generic.List[object]'
$script:ScenarioResults = New-Object 'System.Collections.Generic.List[object]'
$script:EnvFailureCount = 0
$script:Fatal = $false
$script:Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$script:Utf8Bom = New-Object System.Text.UTF8Encoding($true)

function Write-Log {
    param([string]$Text)
    [void]$script:LogLines.Add($Text)
    Write-Host $Text
}

function Get-ModeName {
    param([string]$Mode)
    if ($Mode -eq 'sync') { return '同步Save' }
    return '后台队列Enqueue'
}

function Get-Sha256Bytes {
    param([byte[]]$Bytes)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        return ([System.BitConverter]::ToString($sha.ComputeHash($Bytes)) -replace '-', '').ToLowerInvariant()
    } finally {
        $sha.Dispose()
    }
}

function Get-Sha256File {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
    return Get-Sha256Bytes -Bytes ([System.IO.File]::ReadAllBytes($Path))
}

function Read-TextFile {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return '' }
    try { return [System.IO.File]::ReadAllText($Path, $script:Utf8NoBom) } catch { return '' }
}

function Read-JsonFile {
    param([string]$Path)
    try {
        $raw = Read-TextFile $Path
        if ([string]::IsNullOrWhiteSpace($raw)) { return $null }
        return ($raw | ConvertFrom-Json)
    } catch {
        Write-Log ("ERROR | 读取 JSON 失败：{0}；{1}" -f $Path, $_.Exception.Message)
        return $null
    }
}

function Write-TextNoBom {
    param([string]$Path, [string]$Text)
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) {
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
    }
    [System.IO.File]::WriteAllText($Path, $Text, $script:Utf8NoBom)
}

function ConvertTo-ProcessArgument {
    param([AllowEmptyString()][string]$Value)
    if ($null -eq $Value -or $Value.Length -eq 0) { return '""' }
    if ($Value -notmatch '[\s"]') { return $Value }
    $escaped = [regex]::Replace($Value, '(\\*)"', '$1$1\"')
    $escaped = [regex]::Replace($escaped, '(\\+)$', '$1$1')
    return '"' + $escaped + '"'
}

function Join-ProcessArguments {
    param([string[]]$Arguments)
    $parts = @()
    foreach ($arg in $Arguments) { $parts += ConvertTo-ProcessArgument $arg }
    return ($parts -join ' ')
}

function Stop-OwnStaleProbes {
    # 只清理由本探针 Release 目录启动的旧进程，不碰其他 dotnet/GTBox 进程。
    try {
        $binPrefix = [System.IO.Path]::GetFullPath((Join-Path $script:ProbeRoot 'bin')).TrimEnd('\') + '\'
        $old = @(Get-CimInstance Win32_Process -Filter "Name = 'p2-stress-probe.exe'" -ErrorAction SilentlyContinue)
        foreach ($proc in $old) {
            if ($proc.ExecutablePath) {
                $exeFull = [System.IO.Path]::GetFullPath([string]$proc.ExecutablePath)
                if ($exeFull.StartsWith($binPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
                    $procId = [int]$proc.ProcessId
                    if ($procId -ne $PID) {
                        Stop-Process -Id $procId -Force -ErrorAction Stop
                        Write-Log ("INFO | 已终止旧探针进程 PID={0}" -f $procId)
                    }
                }
            }
        }
    } catch {
        Write-Log ("INFO | 检查旧探针进程时出现非致命异常：{0}" -f $_.Exception.Message)
    }
}

function Clear-StaleRunTemps {
    if ($KeepTemp) { return }
    if (-not (Test-Path -LiteralPath $script:TempRoot)) { return }
    try {
        $rootFull = [System.IO.Path]::GetFullPath($script:TempRoot).TrimEnd('\')
        foreach ($dir in @(Get-ChildItem -LiteralPath $script:TempRoot -Directory -Filter 'run-*' -ErrorAction SilentlyContinue)) {
            $dirFull = [System.IO.Path]::GetFullPath($dir.FullName)
            $parent = Split-Path -Parent $dirFull
            if ($parent.TrimEnd('\').Equals($rootFull, [System.StringComparison]::OrdinalIgnoreCase)) {
                Remove-Item -LiteralPath $dirFull -Recurse -Force -ErrorAction Stop
            }
        }
    } catch {
        $script:EnvFailureCount++
        Write-Log ("FAIL | 环境 | 清理历史临时目录失败：{0}" -f $_.Exception.Message)
    }
}

function Clear-RunTemp {
    if (-not $script:RunPrepared) { return }
    if ($KeepTemp) {
        Write-Log ("INFO | 已指定 -KeepTemp，保留本次临时目录：{0}" -f $script:RunTemp)
        return
    }
    try {
        $target = [System.IO.Path]::GetFullPath($script:RunTemp)
        $parent = [System.IO.Path]::GetFullPath($script:TempRoot).TrimEnd('\') + '\'
        if (-not $target.StartsWith($parent, [System.StringComparison]::OrdinalIgnoreCase)) {
            throw "拒绝清理越界目录：$target"
        }
        if (Test-Path -LiteralPath $target) {
            Remove-Item -LiteralPath $target -Recurse -Force -ErrorAction Stop
        }
        if (Test-Path -LiteralPath $target) { throw "清理后目录仍存在：$target" }
        Write-Log ("INFO | 已清理本次临时数据目录：{0}" -f $target)
        if (Test-Path -LiteralPath $script:TempRoot) {
            $left = @(Get-ChildItem -LiteralPath $script:TempRoot -Force -ErrorAction SilentlyContinue)
            if ($left.Count -eq 0) {
                Remove-Item -LiteralPath $script:TempRoot -Force -ErrorAction SilentlyContinue
            }
        }
    } catch {
        $script:EnvFailureCount++
        Write-Log ("FAIL | 环境 | 清理本次临时目录失败：{0}" -f $_.Exception.Message)
    }
}

function Build-Probe {
    Write-Log ("INFO | 构建探针 Release：{0}" -f $script:ProbeProject)
    $dotnet = (Get-Command dotnet -ErrorAction Stop).Source
    $stdout = Join-Path $script:RunEvidence 'build.stdout.log'
    $stderr = Join-Path $script:RunEvidence 'build.stderr.log'
    $buildArgs = @('build', $script:ProbeProject, '-c', 'Release', '--nologo', '-v', 'minimal')
    $argString = Join-ProcessArguments $buildArgs
    $proc = Start-Process -FilePath $dotnet -ArgumentList $argString -PassThru -RedirectStandardOutput $stdout -RedirectStandardError $stderr -WorkingDirectory $script:ProbeRoot -WindowStyle Hidden
    $null = $proc.Handle
    $finished = $proc.WaitForExit(180000)
    if (-not $finished) {
        try { $proc.Kill() } catch { }
        throw 'dotnet build 超时（180000 毫秒）'
    }
    $outText = Read-TextFile $stdout
    if ($outText) {
        foreach ($line in ($outText -split "`r?`n")) {
            if (-not [string]::IsNullOrWhiteSpace($line)) { Write-Log ('  ' + $line) }
        }
    }
    $errText = Read-TextFile $stderr
    if ($errText) {
        foreach ($line in ($errText -split "`r?`n")) {
            if (-not [string]::IsNullOrWhiteSpace($line)) { Write-Log ('  [stderr] ' + $line) }
        }
    }
    if ($proc.ExitCode -ne 0) { throw ("dotnet build 失败，退出码 {0}" -f $proc.ExitCode) }
    if (-not (Test-Path -LiteralPath $script:ProbeExe -PathType Leaf)) {
        throw ("构建成功但找不到探针：{0}" -f $script:ProbeExe)
    }
}

function Start-ProbeActor {
    param(
        [string]$EvidenceDir,
        [string]$LogName,
        [string[]]$Arguments,
        [string]$OutPath
    )
    $stdout = Join-Path $EvidenceDir ($LogName + '.stdout.log')
    $stderr = Join-Path $EvidenceDir ($LogName + '.stderr.log')
    $argString = Join-ProcessArguments $Arguments
    $proc = Start-Process -FilePath $script:ProbeExe -ArgumentList $argString -PassThru -RedirectStandardOutput $stdout -RedirectStandardError $stderr -WorkingDirectory $script:ProbeRoot -WindowStyle Hidden
    $null = $proc.Handle
    $handle = [pscustomobject]@{
        Process = $proc
        LogName = $LogName
        OutPath = $OutPath
        Stdout = $stdout
        Stderr = $stderr
        Arguments = $Arguments
    }
    [void]$script:ActiveHandles.Add($handle)
    return $handle
}

function Complete-ProbeActor {
    param($Handle, [int]$TimeoutMs = 40000)
    $exited = $false
    try {
        $exited = $Handle.Process.WaitForExit($TimeoutMs)
    } catch {
        Write-Log ("ERROR | 等待探针 {0} 时异常：{1}" -f $Handle.LogName, $_.Exception.Message)
    }
    if (-not $exited) {
        try { $Handle.Process.Kill() } catch { }
        try { [void]$Handle.Process.WaitForExit(5000) } catch { }
        [void]$script:ActiveHandles.Remove($Handle)
        $err = (Read-TextFile $Handle.Stderr).Trim()
        Write-Log ("ERROR | 探针 {0} 超时（{1} 毫秒），已终止；stderr={2}" -f $Handle.LogName, $TimeoutMs, $err)
        return $null
    }
    $code = $Handle.Process.ExitCode
    [void]$script:ActiveHandles.Remove($Handle)
    if ($code -ne 0) {
        $err = (Read-TextFile $Handle.Stderr).Trim()
        Write-Log ("ERROR | 探针 {0} 退出码={1}；stderr={2}" -f $Handle.LogName, $code, $err)
        return $null
    }
    $result = Read-JsonFile $Handle.OutPath
    if ($null -eq $result) {
        $err = (Read-TextFile $Handle.Stderr).Trim()
        Write-Log ("ERROR | 探针 {0} 未写出可解析结果；stderr={1}" -f $Handle.LogName, $err)
    }
    return $result
}

function Invoke-ProbeJson {
    param(
        [string]$EvidenceDir,
        [string]$Name,
        [string[]]$Arguments,
        [int]$TimeoutMs = 40000
    )
    $out = Join-Path $EvidenceDir ($Name + '.json')
    $fullArgs = @($Arguments) + @('--out', $out)
    $handle = Start-ProbeActor -EvidenceDir $EvidenceDir -LogName $Name -Arguments $fullArgs -OutPath $out
    $result = Complete-ProbeActor -Handle $handle -TimeoutMs $TimeoutMs
    return $result
}

function Wait-Ready {
    param($Handle, [string]$ReadyPath, [int]$TimeoutMs = 25000)
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $TimeoutMs) {
        if (Test-Path -LiteralPath $ReadyPath) {
            $ready = Read-JsonFile $ReadyPath
            if ($null -ne $ready) { return $ready }
        }
        if ($Handle.Process.HasExited) {
            $err = (Read-TextFile $Handle.Stderr).Trim()
            Write-Log ("ERROR | 进程 {0} 在就绪前退出，退出码={1}；stderr={2}" -f $Handle.LogName, $Handle.Process.ExitCode, $err)
            return $null
        }
        Start-Sleep -Milliseconds 20
    }
    Write-Log ("ERROR | 等待 {0} 就绪超时（{1} 毫秒）：{2}" -f $Handle.LogName, $TimeoutMs, $ReadyPath)
    return $null
}

function Set-Release {
    param([string]$Path)
    Write-TextNoBom -Path $Path -Text 'go'
}

function Stop-ActiveProbes {
    # PowerShell 5.1 对承载 PSObject 的 List[object] 直接套 @(...) 会误报类型不匹配，改用 ToArray()。
    $snapshot = $script:ActiveHandles.ToArray()
    $script:ActiveHandles.Clear()
    foreach ($handle in $snapshot) {
        try {
            if (-not $handle.Process.HasExited) {
                $handle.Process.Kill()
                [void]$handle.Process.WaitForExit(5000)
                Write-Log ("INFO | 场景收尾终止残留探针 {0} PID={1}" -f $handle.LogName, $handle.Process.Id)
            }
        } catch { }
    }
}

function New-Context {
    param([string]$Name)
    $slug = ($Name -replace '[^a-zA-Z0-9]', '').ToLowerInvariant()
    $safeName = ($Name -replace '[^a-zA-Z0-9-]', '-')
    $gameId = 'p2-' + $slug + '-' + $script:RunShort
    $scenarioTemp = Join-Path $script:RunTemp $safeName
    $data = Join-Path $scenarioTemp 'data'
    $sync = Join-Path $scenarioTemp 'sync'
    $evidence = Join-Path $script:RunEvidence $safeName
    New-Item -ItemType Directory -Path $sync -Force | Out-Null
    New-Item -ItemType Directory -Path $evidence -Force | Out-Null
    $projects = Join-Path $data 'projects'
    return [pscustomobject]@{
        Name = $safeName
        GameId = $gameId
        Data = $data
        SyncDir = $sync
        Evidence = $evidence
        DiskPath = Join-Path $projects ($gameId + '.project.json')
        ConflictDir = Join-Path (Join-Path $projects '.conflicts') $gameId
        BackupDir = Join-Path (Join-Path $projects '.backups') $gameId
    }
}

function Read-DiskFile {
    param($Ctx)
    $info = [ordered]@{
        Exists = $false
        Parsed = $false
        Revision = 0
        UpdatedAt = 0
        Content = $null
        RawSha256 = $null
        Error = $null
    }
    if (-not (Test-Path -LiteralPath $Ctx.DiskPath -PathType Leaf)) {
        $info.Error = '项目文件不存在'
        return [pscustomobject]$info
    }
    try {
        $bytes = [System.IO.File]::ReadAllBytes($Ctx.DiskPath)
        $info.Exists = $true
        $info.RawSha256 = Get-Sha256Bytes -Bytes $bytes
        $text = $script:Utf8NoBom.GetString($bytes)
        $json = $text | ConvertFrom-Json
        $info.Revision = [long]$json.Revision
        $info.UpdatedAt = [long]$json.UpdatedAt
        $segments = @($json.Segments)
        if ($segments.Count -gt 0) { $info.Content = [string]$segments[0].Translated }
        $info.Parsed = $true
    } catch {
        $info.Error = $_.Exception.Message
    }
    return [pscustomobject]$info
}

function Get-ConflictFiles {
    param($Ctx)
    $items = @()
    if (-not (Test-Path -LiteralPath $Ctx.ConflictDir)) { return $items }
    foreach ($file in @(Get-ChildItem -LiteralPath $Ctx.ConflictDir -Filter '*.json' -File | Sort-Object Name)) {
        $entry = [pscustomobject]@{
            FileName = $file.Name
            Path = $file.FullName
            Parsed = $false
            Content = $null
            Revision = 0
            RawSha256 = $null
            Error = $null
        }
        try {
            $bytes = [System.IO.File]::ReadAllBytes($file.FullName)
            $entry.RawSha256 = Get-Sha256Bytes -Bytes $bytes
            $json = $script:Utf8NoBom.GetString($bytes) | ConvertFrom-Json
            $entry.Revision = [long]$json.Revision
            $segments = @($json.Segments)
            if ($segments.Count -gt 0) { $entry.Content = [string]$segments[0].Translated }
            $entry.Parsed = $true
        } catch {
            $entry.Error = $_.Exception.Message
        }
        $items += $entry
    }
    return $items
}

function Get-BackupFiles {
    param($Ctx)
    $items = @()
    if (-not (Test-Path -LiteralPath $Ctx.BackupDir)) { return $items }
    foreach ($file in @(Get-ChildItem -LiteralPath $Ctx.BackupDir -Filter '*.json' -File | Sort-Object Name)) {
        $entry = [pscustomobject]@{
            FileName = $file.Name
            Path = $file.FullName
            Content = $null
            Parsed = $false
            RawSha256 = Get-Sha256File $file.FullName
        }
        try {
            $json = Read-TextFile $file.FullName | ConvertFrom-Json
            $segments = @($json.Segments)
            if ($segments.Count -gt 0) { $entry.Content = [string]$segments[0].Translated }
            $entry.Parsed = $true
        } catch { }
        $items += $entry
    }
    return $items
}

function Copy-ConflictEvidence {
    param($Ctx)
    if (-not (Test-Path -LiteralPath $Ctx.ConflictDir)) { return }
    $dest = Join-Path $Ctx.Evidence 'conflicts'
    New-Item -ItemType Directory -Path $dest -Force | Out-Null
    foreach ($file in @(Get-ChildItem -LiteralPath $Ctx.ConflictDir -File -ErrorAction SilentlyContinue)) {
        Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $dest $file.Name) -Force
    }
}

function Add-Check {
    param([string]$Name, [bool]$Condition, [string]$Detail = '')
    [void]$script:ScenarioChecks.Add([pscustomobject]@{
        Name = $Name
        Passed = [bool]$Condition
        Detail = $Detail
    })
}

function Complete-Scenario {
    param([string]$Label)
    $total = $script:ScenarioChecks.Count
    $failed = @($script:ScenarioChecks | Where-Object { -not $_.Passed })
    $passed = $total - $failed.Count
    foreach ($check in $script:ScenarioChecks.ToArray()) {
        $status = 'PASS'
        if (-not $check.Passed) { $status = 'FAIL' }
        $line = "CHECK {0} | {1} | {2}" -f $status, $Label, $check.Name
        if ($check.Detail) { $line += ' | ' + $check.Detail }
        Write-Log $line
    }
    $ok = ($total -gt 0 -and $failed.Count -eq 0)
    $scenarioStatus = 'PASS'
    if (-not $ok) { $scenarioStatus = 'FAIL' }
    Write-Log ("SCENARIO {0} | {1} | {2}/{3} 项检查通过" -f $scenarioStatus, $Label, $passed, $total)
    [void]$script:ScenarioResults.Add([pscustomobject]@{
        Label = $Label
        Passed = $ok
        PassedCount = $passed
        Total = $total
    })
    return $ok
}

function Invoke-Scenario1 {
    param([ValidateSet('sync', 'queue')][string]$Mode)
    $label = "场景1 双进程旧基线冲突[$(Get-ModeName $Mode)]"
    $script:ScenarioChecks = New-Object 'System.Collections.Generic.List[object]'
    $ctx = New-Context -Name ("s1-" + $Mode)
    try {
        $init = Invoke-ProbeJson -EvidenceDir $ctx.Evidence -Name 'init' -Arguments @('init', '--data', $ctx.Data, '--game', $ctx.GameId, '--content', 'BASE')
        if ($null -eq $init -or -not $init.Ok) { throw '初始化 BASE 失败' }
        Add-Check '初始化 BASE 为 Revision=1 且可读' (($init.DiskAfter.Parsed -eq $true) -and ([long]$init.DiskAfter.Revision -eq 1) -and ($init.DiskAfter.Content -eq 'BASE')) ("Revision={0} Content={1}" -f $init.DiskAfter.Revision, $init.DiskAfter.Content)

        $readyA = Join-Path $ctx.SyncDir 'A.ready.json'
        $releaseA = Join-Path $ctx.SyncDir 'A.release'
        $outA = Join-Path $ctx.Evidence 'A.json'
        $argsA = @('lease-save', '--data', $ctx.Data, '--game', $ctx.GameId, '--label', 'A', '--ready', $readyA, '--release', $releaseA, '--mode', $Mode, '--content', 'A-本地候选', '--wait-ms', '25000', '--release-delay-ms', '0', '--out', $outA)
        $hA = Start-ProbeActor -EvidenceDir $ctx.Evidence -LogName 'A' -Arguments $argsA -OutPath $outA

        $readyB = Join-Path $ctx.SyncDir 'B.ready.json'
        $releaseB = Join-Path $ctx.SyncDir 'B.release'
        $outB = Join-Path $ctx.Evidence 'B.json'
        $argsB = @('lease-save', '--data', $ctx.Data, '--game', $ctx.GameId, '--label', 'B', '--ready', $readyB, '--release', $releaseB, '--mode', $Mode, '--content', 'B-新内容', '--wait-ms', '25000', '--release-delay-ms', '0', '--out', $outB)
        $hB = Start-ProbeActor -EvidenceDir $ctx.Evidence -LogName 'B' -Arguments $argsB -OutPath $outB

        $rA = Wait-Ready -Handle $hA -ReadyPath $readyA
        $rB = Wait-Ready -Handle $hB -ReadyPath $readyB
        if ($null -eq $rA -or $null -eq $rB) { throw 'A/B 未全部加载就绪' }
        $bothLoaded = ($rA.Loaded.Revision -eq 1) -and ($rA.Loaded.BaselineRevision -eq 1) -and ($rA.Loaded.Content -eq 'BASE') -and
            ($rB.Loaded.Revision -eq 1) -and ($rB.Loaded.BaselineRevision -eq 1) -and ($rB.Loaded.Content -eq 'BASE') -and
            ($rA.Loaded.BaselineHash -and ($rA.Loaded.BaselineHash -eq $rB.Loaded.BaselineHash)) -and
            $rA.Loaded.WriteOwnerId -and $rB.Loaded.WriteOwnerId -and ($rA.Loaded.WriteOwnerId -ne $rB.Loaded.WriteOwnerId)
        Add-Check 'A/B 同时加载同一 BASE(R1)，租约不同' $bothLoaded ("A: rev={0}, baselineRev={1}, owner={2}; B: rev={3}, baselineRev={4}, owner={5}; hash={6}" -f $rA.Loaded.Revision, $rA.Loaded.BaselineRevision, $rA.Loaded.WriteOwnerId, $rB.Loaded.Revision, $rB.Loaded.BaselineRevision, $rB.Loaded.WriteOwnerId, $rA.Loaded.BaselineHash)

        Set-Release $releaseB
        $b = Complete-ProbeActor -Handle $hB
        $bOk = ($null -ne $b) -and ([bool]$b.SaveResult) -and (($Mode -ne 'queue') -or ([bool]$b.FlushResult)) -and ([long]$b.DiskAfter.Revision -eq 2) -and ($b.DiskAfter.Content -eq 'B-新内容')
        Add-Check 'B 先保存成功，生成 B 内容且 Revision=2' $bOk ("SaveResult={0}; FlushResult={1}; DiskAfter.Content={2}; Revision={3}" -f $b.SaveResult, $b.FlushResult, $b.DiskAfter.Content, $b.DiskAfter.Revision)
        if (-not $bOk) { throw 'B 提前保存的前置条件未满足' }

        Set-Release $releaseA
        $a = Complete-ProbeActor -Handle $hA
        $aRejected = ($null -ne $a) -and (-not [bool]$a.SaveResult) -and (($Mode -ne 'queue') -or (-not [bool]$a.FlushResult))
        Add-Check 'A 使用旧基线保存必须返回冲突(False)' $aRejected ("SaveResult={0}; FlushResult={1}; AttemptedContent={2}; DiskBefore.Revision={3}" -f $a.SaveResult, $a.FlushResult, $a.AttemptedContent, $a.DiskBefore.Revision)

        $disk = Read-DiskFile $ctx
        $diskOk = $disk.Exists -and $disk.Parsed -and ([long]$disk.Revision -eq 2) -and ($disk.Content -eq 'B-新内容') -and
            ($null -ne $a) -and ($disk.RawSha256 -eq $b.DiskAfter.RawSha256) -and ($disk.RawSha256 -eq $a.DiskBefore.RawSha256) -and
            ([long]$disk.Revision -gt [long]$rA.Loaded.BaselineRevision)
        Add-Check '磁盘保持 B 的内容且 Revision 递增，文件可解析' $diskOk ("Disk: parsed={0}, Revision={1}, Content={2}, sha256={3}" -f $disk.Parsed, $disk.Revision, $disk.Content, $disk.RawSha256)

        $conflicts = @(Get-ConflictFiles $ctx)
        Copy-ConflictEvidence -Ctx $ctx
        $diskCopies = @($conflicts | Where-Object { $_.FileName -like 'disk-*' })
        $localCopies = @($conflicts | Where-Object { $_.FileName -like 'local-*' })
        $diskCopyOk = ($diskCopies.Count -eq 1) -and $diskCopies[0].Parsed -and ($diskCopies[0].Content -eq 'B-新内容') -and ([long]$diskCopies[0].Revision -eq 2) -and ($diskCopies[0].RawSha256 -eq $disk.RawSha256)
        $localCopyOk = ($localCopies.Count -eq 1) -and $localCopies[0].Parsed -and ($localCopies[0].Content -eq 'A-本地候选')
        Add-Check '.conflicts/<gameId> 同时保留 disk-*(B) 与 local-*(A) 双副本' ($diskCopyOk -and $localCopyOk -and ($conflicts.Count -eq 2)) ("conflictDir={0}; disk-*={1}({2}/r{3}); local-*={4}({5}/r{6})" -f $ctx.ConflictDir, $diskCopies.Count, $diskCopies[0].Content, $diskCopies[0].Revision, $localCopies.Count, $localCopies[0].Content, $localCopies[0].Revision)
    } catch {
        Add-Check '场景执行未抛出异常' $false $_.Exception.Message
        Write-Log ("ERROR | {0}：{1}" -f $label, $_.Exception.Message)
    } finally {
        Stop-ActiveProbes
    }
    $ok = Complete-Scenario -Label $label
    return $ok
}

function Invoke-Scenario2 {
    param([ValidateSet('sync', 'queue')][string]$Mode)
    $label = "场景2 同一副本连续保存与去重[$(Get-ModeName $Mode)]"
    $script:ScenarioChecks = New-Object 'System.Collections.Generic.List[object]'
    $ctx = New-Context -Name ("s2-" + $Mode)
    try {
        $init = Invoke-ProbeJson -EvidenceDir $ctx.Evidence -Name 'init' -Arguments @('init', '--data', $ctx.Data, '--game', $ctx.GameId, '--content', 'BASE')
        if ($null -eq $init -or -not $init.Ok) { throw '初始化 BASE 失败' }
        Add-Check '初始化 BASE 为 Revision=1' (($init.DiskAfter.Parsed -eq $true) -and ([long]$init.DiskAfter.Revision -eq 1) -and ($init.DiskAfter.Content -eq 'BASE')) ("Revision={0} Content={1}" -f $init.DiskAfter.Revision, $init.DiskAfter.Content)

        $steps = @('OWN-V1', 'OWN-V1', 'OWN-V2', 'OWN-V2', 'OWN-V3')
        $readyA = Join-Path $ctx.SyncDir 'A.ready.json'
        $releaseA = Join-Path $ctx.SyncDir 'A.release'
        $outA = Join-Path $ctx.Evidence 'A-steps.json'
        $argsA = @('lease-sequence', '--data', $ctx.Data, '--game', $ctx.GameId, '--label', 'A', '--ready', $readyA, '--release', $releaseA, '--mode', $Mode, '--steps', ($steps -join ','), '--wait-ms', '25000', '--release-delay-ms', '0', '--out', $outA)
        $hA = Start-ProbeActor -EvidenceDir $ctx.Evidence -LogName 'A-steps' -Arguments $argsA -OutPath $outA
        $rA = Wait-Ready -Handle $hA -ReadyPath $readyA
        if ($null -eq $rA) { throw 'A 未加载就绪' }
        Add-Check '同一进程副本加载旧基线 BASE(R1)' (($rA.Loaded.Revision -eq 1) -and ($rA.Loaded.BaselineRevision -eq 1) -and ($rA.Loaded.Content -eq 'BASE')) ("rev={0}, baselineRev={1}, owner={2}" -f $rA.Loaded.Revision, $rA.Loaded.BaselineRevision, $rA.Loaded.WriteOwnerId)

        Set-Release $releaseA
        $seq = Complete-ProbeActor -Handle $hA
        if ($null -eq $seq) { throw '连续保存探针未返回结果' }
        $actual = @($seq.Steps)
        if ($actual.Count -ne 5) { throw ("期望 5 个保存步骤，实际 {0}" -f $actual.Count) }

        $expectedChanged = @(
            [pscustomobject]@{ Index = 0; Rev = 2; Value = 'OWN-V1' },
            [pscustomobject]@{ Index = 2; Rev = 3; Value = 'OWN-V2' },
            [pscustomobject]@{ Index = 4; Rev = 4; Value = 'OWN-V3' }
        )
        $changedOk = $true
        $changedParts = @()
        foreach ($expected in $expectedChanged) {
            $step = $actual[$expected.Index]
            $flushOk = ($Mode -ne 'queue') -or ([bool]$step.FlushResult)
            $backupBeforeCount = @($step.BackupsBefore).Count
            $backupAfterCount = @($step.BackupsAfter).Count
            $stepOk = ([bool]$step.SaveResult) -and $flushOk -and
                ([long]$step.DiskBefore.Revision -eq ($expected.Rev - 1)) -and
                ([long]$step.DiskAfter.Revision -eq $expected.Rev) -and
                ($step.DiskAfter.Parsed -eq $true) -and ($step.DiskAfter.Content -eq $expected.Value) -and
                ($backupAfterCount -eq ($backupBeforeCount + 1)) -and (@($step.NewConflicts).Count -eq 0)
            if (-not $stepOk) { $changedOk = $false }
            $changedParts += ("步骤{0}: {1}, SaveResult={2}, FlushResult={3}, 修订{4}->{5}, 备份{6}->{7}, 冲突副本+{8}" -f ($expected.Index + 1), $expected.Value, $step.SaveResult, $step.FlushResult, $step.DiskBefore.Revision, $step.DiskAfter.Revision, $backupBeforeCount, $backupAfterCount, @($step.NewConflicts).Count)
        }
        Add-Check '连续三次写入自己的新内容均成功，Revision 递增且各产生一份备份' $changedOk ($changedParts -join '；')

        $expectedDup = @(
            [pscustomobject]@{ Index = 1; Rev = 2; Value = 'OWN-V1' },
            [pscustomobject]@{ Index = 3; Rev = 3; Value = 'OWN-V2' }
        )
        $dupOk = $true
        $dupParts = @()
        foreach ($expected in $expectedDup) {
            $step = $actual[$expected.Index]
            $flushOk = ($Mode -ne 'queue') -or ([bool]$step.FlushResult)
            $sameBackups = (@($step.BackupsBefore) -join "`n") -eq (@($step.BackupsAfter) -join "`n")
            $stepOk = ([bool]$step.SaveResult) -and $flushOk -and
                ([long]$step.DiskBefore.Revision -eq $expected.Rev) -and ([long]$step.DiskAfter.Revision -eq $expected.Rev) -and
                ($step.DiskBefore.RawSha256 -eq $step.DiskAfter.RawSha256) -and
                ($step.DiskAfter.Content -eq $expected.Value) -and
                ($step.FileWriteTicksBefore -eq $step.FileWriteTicksAfter) -and
                ($step.BackupsUnchanged -eq $true) -and $sameBackups -and
                (@($step.BackupsBefore).Count -eq @($step.BackupsAfter).Count) -and
                (@($step.NewConflicts).Count -eq 0)
            if (-not $stepOk) { $dupOk = $false }
            $dupParts += ("步骤{0}: {1} 重复, Save={2}, 修订{3}->{4}, 写盘时间不变={5}, 备份列表不变={6}(n={7}), 冲突副本+{8}" -f ($expected.Index + 1), $expected.Value, $step.SaveResult, $step.DiskBefore.Revision, $step.DiskAfter.Revision, ($step.FileWriteTicksBefore -eq $step.FileWriteTicksAfter), $sameBackups, @($step.BackupsAfter).Count, @($step.NewConflicts).Count)
        }
        Add-Check '相同内容重复保存返回成功(True)，Revision、写盘时间和备份均不变' $dupOk ($dupParts -join '；')

        $disk = Read-DiskFile $ctx
        $backups = @(Get-BackupFiles $ctx)
        $finalOk = $disk.Exists -and $disk.Parsed -and ([long]$disk.Revision -eq 4) -and ($disk.Content -eq 'OWN-V3') -and
            ($disk.RawSha256 -eq $actual[4].DiskAfter.RawSha256) -and ($backups.Count -eq 3) -and (@($seq.ConflictsAfter).Count -eq 0)
        Add-Check '最终磁盘为第三个新内容，Revision=4，仅保留三次真实写入的备份' $finalOk ("Disk parsed={0}, Revision={1}, Content={2}; 备份数={3}; 冲突副本数={4}; 初始租约基线修订={5}" -f $disk.Parsed, $disk.Revision, $disk.Content, $backups.Count, @($seq.ConflictsAfter).Count, $rA.Loaded.BaselineRevision)
    } catch {
        Add-Check '场景执行未抛出异常' $false $_.Exception.Message
        Write-Log ("ERROR | {0}：{1}" -f $label, $_.Exception.Message)
    } finally {
        Stop-ActiveProbes
    }
    $ok = Complete-Scenario -Label $label
    return $ok
}

function Invoke-Scenario3 {
    param([ValidateSet('sync', 'queue')][string]$Mode)
    $label = "场景3 RestoreBackup后旧租约同内容ABA[$(Get-ModeName $Mode)]"
    $script:ScenarioChecks = New-Object 'System.Collections.Generic.List[object]'
    $ctx = New-Context -Name ("s3-" + $Mode)
    $state = [pscustomobject]@{
        Context = $ctx
        Passed = $false
        RestoreOk = $false
        RestoredRevision = 0
        RestoredBaselineHash = $null
        RestoredDiskSha = $null
        OldBaselineRevision = 0
        OldBaselineHash = $null
    }
    try {
        $init = Invoke-ProbeJson -EvidenceDir $ctx.Evidence -Name 'init' -Arguments @('init', '--data', $ctx.Data, '--game', $ctx.GameId, '--content', 'BASE')
        if ($null -eq $init -or -not $init.Ok) { throw '初始化 BASE 失败' }
        Add-Check '初始化 BASE 为 Revision=1' (($init.DiskAfter.Parsed -eq $true) -and ([long]$init.DiskAfter.Revision -eq 1) -and ($init.DiskAfter.Content -eq 'BASE')) ("Revision={0} Content={1}" -f $init.DiskAfter.Revision, $init.DiskAfter.Content)

        $readyA = Join-Path $ctx.SyncDir 'A.ready.json'
        $releaseA = Join-Path $ctx.SyncDir 'A.release'
        $outA = Join-Path $ctx.Evidence 'A-stale-unchanged.json'
        # A 故意不提供 --content：首次保存时内容仍等于它加载的旧基线 BASE。
        # 补充观察：若首次保存被旧租约错误接受，再让同一租约不重载直接改内容保存，检验是否进一步覆盖恢复版本。
        $argsA = @('lease-save', '--data', $ctx.Data, '--game', $ctx.GameId, '--label', 'A', '--ready', $readyA, '--release', $releaseA, '--mode', $Mode, '--wait-ms', '25000', '--release-delay-ms', '0', '--second-content', 'ABA-未重载继续修改', '--out', $outA)
        $hA = Start-ProbeActor -EvidenceDir $ctx.Evidence -LogName 'A-stale-unchanged' -Arguments $argsA -OutPath $outA

        $readyB = Join-Path $ctx.SyncDir 'B.ready.json'
        $releaseB = Join-Path $ctx.SyncDir 'B.release'
        $outB = Join-Path $ctx.Evidence 'B-external.json'
        $argsB = @('lease-save', '--data', $ctx.Data, '--game', $ctx.GameId, '--label', 'B', '--ready', $readyB, '--release', $releaseB, '--mode', $Mode, '--content', 'EXTERNAL-新版本', '--wait-ms', '25000', '--release-delay-ms', '0', '--out', $outB)
        $hB = Start-ProbeActor -EvidenceDir $ctx.Evidence -LogName 'B-external' -Arguments $argsB -OutPath $outB

        $rA = Wait-Ready -Handle $hA -ReadyPath $readyA
        $rB = Wait-Ready -Handle $hB -ReadyPath $readyB
        if ($null -eq $rA -or $null -eq $rB) { throw 'A/B 未全部加载就绪' }
        $state.OldBaselineRevision = [long]$rA.Loaded.BaselineRevision
        $state.OldBaselineHash = $rA.Loaded.BaselineHash
        Add-Check 'A 持有旧基线 BASE(R1)，B 也加载同一版本' (($rA.Loaded.Revision -eq 1) -and ($rA.Loaded.BaselineRevision -eq 1) -and ($rA.Loaded.Content -eq 'BASE') -and ($rB.Loaded.Revision -eq 1) -and ($rB.Loaded.Content -eq 'BASE') -and ($rA.Loaded.BaselineHash -eq $rB.Loaded.BaselineHash)) ("A rev={0}/baselineRev={1}/content={2}/hash={3}; B rev={4}" -f $rA.Loaded.Revision, $rA.Loaded.BaselineRevision, $rA.Loaded.Content, $rA.Loaded.BaselineHash, $rB.Loaded.Revision)

        Set-Release $releaseB
        $b = Complete-ProbeActor -Handle $hB
        $bOk = ($null -ne $b) -and ([bool]$b.SaveResult) -and (($Mode -ne 'queue') -or ([bool]$b.FlushResult)) -and ([long]$b.DiskAfter.Revision -eq 2) -and ($b.DiskAfter.Content -eq 'EXTERNAL-新版本')
        Add-Check 'B 外部保存成功，生成可恢复的 BASE 备份' $bOk ("SaveResult={0}; FlushResult={1}; DiskAfter.Revision={2}; Content={3}" -f $b.SaveResult, $b.FlushResult, $b.DiskAfter.Revision, $b.DiskAfter.Content)
        if (-not $bOk) { throw 'B 外部保存的前置条件未满足' }

        $restore = Invoke-ProbeJson -EvidenceDir $ctx.Evidence -Name 'restore' -Arguments @('restore', '--data', $ctx.Data, '--game', $ctx.GameId)
        if ($null -eq $restore) { throw 'RestoreBackup 探针未返回结果' }
        $restoredDisk = Read-DiskFile $ctx
        $state.RestoreOk = [bool]$restore.RestoreOk
        $state.RestoredRevision = [long]$restore.DiskAfter.Revision
        $state.RestoredDiskSha = $restoredDisk.RawSha256
        if ($null -ne $restore.LoadedAfter) { $state.RestoredBaselineHash = $restore.LoadedAfter.BaselineHash }
        $restoreProof = ($restore.RestoreOk -eq $true) -and $restoredDisk.Exists -and $restoredDisk.Parsed -and
            ($restoredDisk.Content -eq 'BASE') -and ([long]$restoredDisk.Revision -gt [long]$rA.Loaded.BaselineRevision) -and
            ([long]$restore.LoadedAfter.Revision -eq [long]$restoredDisk.Revision) -and
            ([long]$restore.LoadedAfter.BaselineRevision -eq [long]$restoredDisk.Revision) -and
            ($restore.LoadedAfter.BaselineHash -eq $rA.Loaded.BaselineHash) -and
            ($restoredDisk.RawSha256 -eq $restore.DiskAfter.RawSha256)
        Add-Check 'RestoreBackup 恢复旧内容但 Revision 递增，规范哈希仍等于 A 的旧基线' $restoreProof ("restoreOk={0}; 旧基线 r{1} {2}; 恢复后 r{3} {4}; 恢复后 baselineHash={5}; msg={6}" -f $restore.RestoreOk, $rA.Loaded.BaselineRevision, $rA.Loaded.BaselineHash, $restoredDisk.Revision, $restoredDisk.RawSha256, $state.RestoredBaselineHash, $restore.Message)

        $beforeAttempt = Read-DiskFile $ctx
        Set-Release $releaseA
        $a = Complete-ProbeActor -Handle $hA
        $abaRejected = ($null -ne $a) -and (-not [bool]$a.SaveResult) -and (($Mode -ne 'queue') -or (-not [bool]$a.FlushResult))
        Add-Check 'ABA：旧租约保存即使内容等于旧基线也必须返回冲突(False)' $abaRejected ("期望 SaveResult=False；实际 SaveResult={0}, FlushResult={1}; A尝试内容={2}, A旧基线内容={3}, 磁盘已恢复内容={4}; 旧基线修订={5}, 恢复后修订={6}; NewConflicts={7}" -f $a.SaveResult, $a.FlushResult, $a.AttemptedContent, $rA.Loaded.Content, $beforeAttempt.Content, $rA.Loaded.BaselineRevision, $beforeAttempt.Revision, @($a.NewConflicts).Count)

        $firstAttemptDisk = $a.DiskAfter
        $diskKeptAfterFirst = ($null -ne $a) -and (-not [bool]$a.SaveResult) -and $firstAttemptDisk.Exists -and $firstAttemptDisk.Parsed -and
            ($firstAttemptDisk.Content -eq 'BASE') -and ([long]$firstAttemptDisk.Revision -eq [long]$restoredDisk.Revision) -and
            ($firstAttemptDisk.RawSha256 -eq $restoredDisk.RawSha256)
        Add-Check 'ABA 首次尝试被拒绝且磁盘保持已恢复版本(Revision 不变)' $diskKeptAfterFirst ("期望拒绝并保持 r{0}; 首次尝试后 r{1}, content={2}, sha256={3}, A.SaveResult={4}" -f $restoredDisk.Revision, $firstAttemptDisk.Revision, $firstAttemptDisk.Content, $firstAttemptDisk.RawSha256, $a.SaveResult)

        $secondRejected = ($null -ne $a) -and ($a.HasSecondAttempt -eq $true) -and
            (-not [bool]$a.SecondSaveResult) -and (($Mode -ne 'queue') -or (-not [bool]$a.SecondFlushResult)) -and
            $null -ne $a.SecondDiskAfter -and $a.SecondDiskAfter.Parsed -and
            ($a.SecondDiskAfter.Content -eq 'BASE') -and ([long]$a.SecondDiskAfter.Revision -eq [long]$restoredDisk.Revision) -and
            ($a.SecondDiskAfter.RawSha256 -eq $restoredDisk.RawSha256)
        Add-Check '补充：旧租约未重载继续修改，后续保存也不得接受或覆盖恢复版本' $secondRejected ("旧租约第二笔尝试内容={0}; 期望 SecondSaveResult=False 且保持 r{1}/BASE; 实际 SecondSaveResult={2}, SecondFlushResult={3}, 第二笔后 r{4}, content={5}, sha256={6}, SecondNewConflicts={7}" -f $a.SecondAttemptedContent, $restoredDisk.Revision, $a.SecondSaveResult, $a.SecondFlushResult, $a.SecondDiskAfter.Revision, $a.SecondDiskAfter.Content, $a.SecondDiskAfter.RawSha256, @($a.SecondNewConflicts).Count)
        Copy-ConflictEvidence -Ctx $ctx
    } catch {
        Add-Check '场景执行未抛出异常' $false $_.Exception.Message
        Write-Log ("ERROR | {0}：{1}" -f $label, $_.Exception.Message)
    } finally {
        Stop-ActiveProbes
    }
    $ok = Complete-Scenario -Label $label
    $state.Passed = $ok
    return $state
}

function Invoke-Scenario4 {
    param(
        [ValidateSet('sync', 'queue')][string]$Mode,
        $S3State
    )
    $label = "场景4 ABA后全新进程加载并保存[$(Get-ModeName $Mode)]"
    $script:ScenarioChecks = New-Object 'System.Collections.Generic.List[object]'
    $ctx = $S3State.Context
    try {
        # 场景 4 验证“加载当前磁盘修订”这一独立能力，不依赖场景 3 的旧租约是否守规。
        $currentDisk = Read-DiskFile $ctx
        if (-not $currentDisk.Parsed -or [long]$currentDisk.Revision -le 0) { throw '场景3未留下可解析的当前项目文件，无法验证新租约' }
        $expectedRev = [long]$currentDisk.Revision
        $expectedContent = $currentDisk.Content
        $expectedDiskSha = $currentDisk.RawSha256

        $readyF = Join-Path $ctx.SyncDir 'F.ready.json'
        $releaseF = Join-Path $ctx.SyncDir 'F.release'
        $outF = Join-Path $ctx.Evidence 'F-fresh.json'
        $argsF = @('lease-save', '--data', $ctx.Data, '--game', $ctx.GameId, '--label', 'F', '--ready', $readyF, '--release', $releaseF, '--mode', $Mode, '--content', 'FRESH-新内容', '--wait-ms', '25000', '--release-delay-ms', '0', '--out', $outF)
        $hF = Start-ProbeActor -EvidenceDir $ctx.Evidence -LogName 'F-fresh' -Arguments $argsF -OutPath $outF
        $rF = Wait-Ready -Handle $hF -ReadyPath $readyF
        if ($null -eq $rF) { throw '全新进程未加载就绪' }
        $freshLoaded = ([long]$rF.Loaded.Revision -eq $expectedRev) -and
            ([long]$rF.Loaded.BaselineRevision -eq $expectedRev) -and
            $rF.Loaded.BaselineHash -and
            ($rF.Loaded.Content -eq $expectedContent) -and $rF.Loaded.WriteOwnerId
        Add-Check '全新进程加载当前磁盘修订，新租约基线等于当前 Revision 并生成新哈希' $freshLoaded ("Loaded: rev={0}, baselineRev={1}, content={2}, baselineHash={3}; 当前磁盘 rev={4}, content={5}, sha256={6}" -f $rF.Loaded.Revision, $rF.Loaded.BaselineRevision, $rF.Loaded.Content, $rF.Loaded.BaselineHash, $expectedRev, $expectedContent, $expectedDiskSha)

        Set-Release $releaseF
        $f = Complete-ProbeActor -Handle $hF
        $disk = Read-DiskFile $ctx
        $freshSaveOk = ($null -ne $f) -and ([bool]$f.SaveResult) -and (($Mode -ne 'queue') -or ([bool]$f.FlushResult)) -and
            ([long]$f.DiskBefore.Revision -eq $expectedRev) -and ($f.DiskBefore.RawSha256 -eq $expectedDiskSha) -and
            $disk.Exists -and $disk.Parsed -and ([long]$disk.Revision -eq ($expectedRev + 1)) -and ($disk.Content -eq 'FRESH-新内容') -and
            ($disk.RawSha256 -eq $f.DiskAfter.RawSha256) -and (@($f.NewConflicts).Count -eq 0)
        Add-Check '全新进程保存成功，Revision=加载时修订+1，无冲突副本' $freshSaveOk ("SaveResult={0}; FlushResult={1}; DiskBefore rev={2}/sha={3}; DiskAfter rev={4}/content={5}/sha={6}; NewConflicts={7}" -f $f.SaveResult, $f.FlushResult, $f.DiskBefore.Revision, $f.DiskBefore.RawSha256, $disk.Revision, $disk.Content, $disk.RawSha256, @($f.NewConflicts).Count)
    } catch {
        Add-Check '场景执行未抛出异常' $false $_.Exception.Message
        Write-Log ("ERROR | {0}：{1}" -f $label, $_.Exception.Message)
    } finally {
        Stop-ActiveProbes
    }
    $ok = Complete-Scenario -Label $label
    return $ok
}

function Invoke-Scenario5 {
    param([ValidateSet('sync', 'queue')][string]$Mode)
    $label = "场景5 三进程争抢同一旧基线[$(Get-ModeName $Mode)]"
    $script:ScenarioChecks = New-Object 'System.Collections.Generic.List[object]'
    try {
        for ($round = 1; $round -le $StressRounds; $round++) {
            try {
                $ctx = New-Context -Name ("s5-" + $Mode + "-r" + $round)
                $init = Invoke-ProbeJson -EvidenceDir $ctx.Evidence -Name 'init' -Arguments @('init', '--data', $ctx.Data, '--game', $ctx.GameId, '--content', 'BASE')
                if ($null -eq $init -or -not $init.Ok) { throw "第 $round 轮初始化 BASE 失败" }
                Add-Check ("第{0}轮：初始化 BASE 为 Revision=1" -f $round) (($init.DiskAfter.Parsed -eq $true) -and ([long]$init.DiskAfter.Revision -eq 1) -and ($init.DiskAfter.Content -eq 'BASE')) ("Revision={0} Content={1}" -f $init.DiskAfter.Revision, $init.DiskAfter.Content)

                $labels = @('A', 'B', 'C')
                $delays = @(0, 150, 300)
                $actors = @()
                for ($i = 0; $i -lt 3; $i++) {
                    $actorLabel = $labels[$i]
                    $content = "WIN-$actorLabel-r$round"
                    $ready = Join-Path $ctx.SyncDir ($actorLabel + '.ready.json')
                    $release = Join-Path $ctx.SyncDir ($actorLabel + '.release')
                    $out = Join-Path $ctx.Evidence ($actorLabel + '.json')
                    $arguments = @('lease-save', '--data', $ctx.Data, '--game', $ctx.GameId, '--label', $actorLabel, '--ready', $ready, '--release', $release, '--mode', $Mode, '--content', $content, '--wait-ms', '25000', '--release-delay-ms', [string]$delays[$i], '--out', $out)
                    $handle = Start-ProbeActor -EvidenceDir $ctx.Evidence -LogName $actorLabel -Arguments $arguments -OutPath $out
                    $actors += [pscustomobject]@{
                        Label = $actorLabel
                        Content = $content
                        DelayMs = $delays[$i]
                        Handle = $handle
                        Ready = $ready
                        Release = $release
                        ReadyInfo = $null
                        Result = $null
                    }
                }

                $loadedParts = @()
                $allReadyOldBaseline = $true
                foreach ($actor in $actors) {
                    $readyInfo = Wait-Ready -Handle $actor.Handle -ReadyPath $actor.Ready
                    $actor.ReadyInfo = $readyInfo
                    if ($null -eq $readyInfo) {
                        $allReadyOldBaseline = $false
                        $loadedParts += ("{0}=未就绪" -f $actor.Label)
                    } else {
                        $loadedOk = ([long]$readyInfo.Loaded.Revision -eq 1) -and ([long]$readyInfo.Loaded.BaselineRevision -eq 1) -and ($readyInfo.Loaded.Content -eq 'BASE')
                        if (-not $loadedOk) { $allReadyOldBaseline = $false }
                        $loadedParts += ("{0}: r{1}/base r{2}/{3}/延迟{4}ms" -f $actor.Label, $readyInfo.Loaded.Revision, $readyInfo.Loaded.BaselineRevision, $readyInfo.Loaded.Content, $actor.DelayMs)
                    }
                }
                Add-Check ("第{0}轮：3 个独立进程均在放行前加载旧基线 BASE(R1)" -f $round) $allReadyOldBaseline ($loadedParts -join '；')
                if (-not $allReadyOldBaseline) { throw "第 $round 轮未做到三进程同时持有旧基线" }

                foreach ($actor in $actors) { Set-Release $actor.Release }
                $results = @()
                foreach ($actor in $actors) {
                    $result = Complete-ProbeActor -Handle $actor.Handle
                    $actor.Result = $result
                    if ($null -ne $result) { $results += $result }
                }
                $winners = @($results | Where-Object { $_.SaveResult -eq $true })
                $losers = @($results | Where-Object { $_.SaveResult -eq $false })
                $flushOk = $true
                foreach ($result in $results) {
                    if ($Mode -eq 'queue') {
                        if ($result.SaveResult -eq $true -and $result.FlushResult -ne $true) { $flushOk = $false }
                        if ($result.SaveResult -eq $false -and $result.FlushResult -ne $false) { $flushOk = $false }
                    }
                }
                $outcomeParts = @()
                foreach ($actor in $actors) {
                    if ($null -eq $actor.Result) {
                        $outcomeParts += ("{0}=无结果" -f $actor.Label)
                    } else {
                        $outcomeParts += ("{0}: Save={1}, Flush={2}, 内容={3}" -f $actor.Label, $actor.Result.SaveResult, $actor.Result.FlushResult, $actor.Result.AttemptedContent)
                    }
                }
                $raceOk = ($results.Count -eq 3) -and ($winners.Count -eq 1) -and ($losers.Count -eq 2) -and $flushOk
                Add-Check ("第{0}轮：三进程竞争最多/恰好一个成功，其余两个冲突" -f $round) $raceOk ($outcomeParts -join '；')
                if ($winners.Count -ne 1) { throw "第 $round 轮成功者数量不是 1（实际 $($winners.Count)）" }

                $winner = $winners[0]
                $disk = Read-DiskFile $ctx
                $diskOk = $disk.Exists -and $disk.Parsed -and ($disk.Content -eq $winner.AttemptedContent) -and
                    ([long]$disk.Revision -eq [long]$winner.DiskAfter.Revision) -and
                    ($disk.Revision -gt 1) -and ($disk.RawSha256 -eq $winner.DiskAfter.RawSha256)
                Add-Check ("第{0}轮：最终磁盘内容等于成功者且 JSON 可解析（胜者 {1}）" -f $round, $winner.Label) $diskOk ("Winner={0}, content={1}, Revision={2}, parsed={3}, sha256={4}" -f $winner.Label, $disk.Content, $disk.Revision, $disk.Parsed, $disk.RawSha256)

                $conflicts = @(Get-ConflictFiles $ctx)
                Copy-ConflictEvidence -Ctx $ctx
                $diskCopies = @($conflicts | Where-Object { $_.FileName -like 'disk-*' })
                $localCopies = @($conflicts | Where-Object { $_.FileName -like 'local-*' })
                $diskCopiesOk = ($diskCopies.Count -eq $losers.Count) -and ($diskCopies.Count -eq 2)
                foreach ($copy in $diskCopies) {
                    if (-not $copy.Parsed -or $copy.Content -ne $winner.AttemptedContent -or $copy.RawSha256 -ne $disk.RawSha256) { $diskCopiesOk = $false }
                }
                $expectedLocalContents = (@($losers | ForEach-Object { $_.AttemptedContent }) | Sort-Object) -join '|'
                $actualLocalContents = (@($localCopies | ForEach-Object { $_.Content }) | Sort-Object) -join '|'
                $localCopiesOk = ($localCopies.Count -eq $losers.Count) -and ($localCopies.Count -eq 2) -and
                    (@($localCopies | Where-Object { -not $_.Parsed }).Count -eq 0) -and ($actualLocalContents -eq $expectedLocalContents)
                $copiesOk = $diskCopiesOk -and $localCopiesOk -and ($conflicts.Count -eq 4)
                Add-Check ("第{0}轮：冲突目录保留 2 份 disk-*（胜者内容）与 2 份 local-*（败者内容）" -f $round) $copiesOk ("dir={0}; disk-*={1}({2}); local-*={3}({4}); 期望local内容={5}" -f $ctx.ConflictDir, $diskCopies.Count, (($diskCopies | ForEach-Object { $_.Content }) -join ','), $localCopies.Count, (($localCopies | ForEach-Object { $_.Content }) -join ','), $expectedLocalContents)
            } catch {
                Add-Check ("第{0}轮：执行过程未抛出异常" -f $round) $false $_.Exception.Message
                Write-Log ("ERROR | {0} 第{1}轮：{2}" -f $label, $round, $_.Exception.Message)
            } finally {
                Stop-ActiveProbes
            }
        }
    } finally {
        Stop-ActiveProbes
    }
    $ok = Complete-Scenario -Label $label
    return $ok
}

function Invoke-Main {
    Write-Log '===== GTBox.Core 多进程提交协议压力测试 ====='
    Write-Log ("INFO | 开始时间={0}; 脚本PID={1}; 压力轮次={2}; SkipBuild={3}; KeepTemp={4}" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss zzz'), $PID, $StressRounds, [bool]$SkipBuild, [bool]$KeepTemp)
    Write-Log ("INFO | 仓库={0}" -f $script:RepoRoot)
    Write-Log ("INFO | 探针项目={0}" -f $script:ProbeProject)
    Write-Log ("INFO | 探针可执行文件={0}" -f $script:ProbeExe)
    New-Item -ItemType Directory -Path $script:RunEvidence -Force | Out-Null
    try {
        Stop-OwnStaleProbes
        Clear-StaleRunTemps
        if (-not $SkipBuild) {
            Build-Probe
        } elseif (-not (Test-Path -LiteralPath $script:ProbeExe -PathType Leaf)) {
            throw ("-SkipBuild 但探针不存在：{0}" -f $script:ProbeExe)
        }

        $coreHash = Get-Sha256File $script:CoreDll
        if (-not $coreHash) { throw ("找不到发布版 GTBox.Core.dll：{0}" -f $script:CoreDll) }
        $probeHash = Get-Sha256File $script:ProbeExe
        $probeDllHash = Get-Sha256File (Join-Path (Split-Path -Parent $script:ProbeExe) 'p2-stress-probe.dll')
        Write-Log ("INFO | 被测 GTBox.Core.dll={0}" -f $script:CoreDll)
        Write-Log ("INFO | GTBox.Core.dll SHA256={0}" -f $coreHash)
        Write-Log ("INFO | 探针 p2-stress-probe.exe SHA256={0}" -f $probeHash)
        Write-Log ("INFO | 探针 p2-stress-probe.dll SHA256={0}" -f $probeDllHash)
        $storesPath = Join-Path $script:RepoRoot 'src\GTBox.Core\Storage\Stores.cs'
        $queuePath = Join-Path $script:RepoRoot 'src\GTBox.Core\Storage\ProjectSaveQueue.cs'
        Write-Log ("INFO | Stores.cs SHA256={0}" -f (Get-Sha256File $storesPath))
        Write-Log ("INFO | ProjectSaveQueue.cs SHA256={0}" -f (Get-Sha256File $queuePath))
        Write-Log ("INFO | 证据目录={0}" -f $script:RunEvidence)
        Write-Log ("INFO | 临时数据目录={0}" -f $script:RunTemp)

        New-Item -ItemType Directory -Path $script:RunTemp -Force | Out-Null
        $script:RunPrepared = $true

        foreach ($mode in @('sync', 'queue')) {
            Write-Log ''
            Write-Log ("----- 提交路径：{0}（{1}） -----" -f (Get-ModeName $mode), $mode)
            [void](Invoke-Scenario1 -Mode $mode)
            [void](Invoke-Scenario2 -Mode $mode)
            $s3 = Invoke-Scenario3 -Mode $mode
            [void](Invoke-Scenario4 -Mode $mode -S3State $s3)
            [void](Invoke-Scenario5 -Mode $mode)
        }
    } catch {
        $script:Fatal = $true
        Write-Log ("FAIL | 环境 | 未处理异常：{0}" -f $_.Exception.Message)
        if ($_.ScriptStackTrace) { Write-Log ("ERROR | 调用栈：{0}" -f $_.ScriptStackTrace) }
    } finally {
        Stop-ActiveProbes
        Clear-RunTemp
    }

    $total = $script:ScenarioResults.Count
    $failed = @($script:ScenarioResults | Where-Object { -not $_.Passed })
    $passed = $total - $failed.Count
    $allPassed = ($failed.Count -eq 0) -and ($script:EnvFailureCount -eq 0) -and (-not $script:Fatal) -and ($total -gt 0)
    $overall = 'FAIL'
    if ($allPassed) { $overall = 'PASS' }
    Write-Log ''
    Write-Log '===== 压力测试摘要 ====='
    foreach ($result in $script:ScenarioResults.ToArray()) {
        $status = 'FAIL'
        if ($result.Passed) { $status = 'PASS' }
        Write-Log ("RESULT {0} | {1} | {2}/{3}" -f $status, $result.Label, $result.PassedCount, $result.Total)
    }
    Write-Log ("SUMMARY | 场景={0} 通过={1} 失败={2} 环境失败={3} 总体={4}" -f $total, $passed, $failed.Count, $script:EnvFailureCount, $overall)
    Write-Log ("INFO | 证据保留目录={0}" -f $script:RunEvidence)
    if ($allPassed) { return 0 }
    return 1
}

$exitCode = 1
try {
    $exitCode = Invoke-Main
} catch {
    Write-Log ("FAIL | 环境 | 主流程未处理异常：{0}" -f $_.Exception.Message)
    if ($_.ScriptStackTrace) { Write-Log ("ERROR | 调用栈：{0}" -f $_.ScriptStackTrace) }
    $exitCode = 1
}
try {
    [System.IO.File]::WriteAllLines($script:ResultFile, [string[]]$script:LogLines.ToArray(), $script:Utf8Bom)
    Write-Host ("INFO | 结果已写入：{0}（退出码 {1}）" -f $script:ResultFile, $exitCode)
} catch {
    Write-Host ("ERROR | 写结果文件失败：{0}" -f $_.Exception.Message)
    if ($exitCode -eq 0) { $exitCode = 1 }
}
exit $exitCode
