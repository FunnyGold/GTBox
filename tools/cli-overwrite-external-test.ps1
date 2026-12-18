<#
文件名：cli-overwrite-external-test.ps1
用途：对已发布的 gtbox-cli.exe 做真实进程级 --overwrite-external 集成测试。
范围：只写入脚本自己创建的 E:\Downloads\DeepSeek\cli-overwrite-e2e\run-* 目录，不读取或修改用户真实数据。
说明：脚本兼容 Windows PowerShell 5.1；默认保留 evidence，自动清理 work 和本脚本启动的 mock 进程。
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$EvidenceRoot = '',
    [string]$CliPath = '',
    [int]$MockDelayMs = 2500,
    [int]$CommandTimeoutSec = 45,
    [switch]$KeepWork
)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($EvidenceRoot)) {
    $EvidenceRoot = [System.IO.Path]::GetFullPath((Join-Path $RepoRoot '..\cli-overwrite-e2e'))
}
if ([string]::IsNullOrWhiteSpace($CliPath)) {
    $CliPath = Join-Path $RepoRoot 'dist\GTBox-1.85.23-win-x64\gtbox-cli.exe'
}
$fixturePath = Join-Path $RepoRoot 'tests\fixtures\DemoMv'
if (-not (Test-Path -LiteralPath $CliPath -PathType Leaf)) { throw "找不到 CLI：$CliPath" }
if (-not (Test-Path -LiteralPath $fixturePath -PathType Container)) { throw "找不到测试夹具：$fixturePath" }

$runStamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$runId = '{0}-{1}' -f $runStamp, $PID
$runRoot = Join-Path $EvidenceRoot ("run-$runId")
$workDir = Join-Path $runRoot 'work'
$evidenceDir = Join-Path $runRoot 'evidence'
$commandsDir = Join-Path $evidenceDir 'commands'
$snapshotsDir = Join-Path $evidenceDir 'snapshots'
if (Test-Path -LiteralPath $runRoot) { throw "本次运行目录已经存在：$runRoot" }
New-Item -ItemType Directory -Path $workDir, $commandsDir, $snapshotsDir -Force | Out-Null

$script:RunId = $runId
$script:RunRoot = $runRoot
$script:WorkDir = $workDir
$script:EvidenceDir = $evidenceDir
$script:CommandsDir = $commandsDir
$script:SnapshotsDir = $snapshotsDir
$script:CliPath = [System.IO.Path]::GetFullPath($CliPath)
$script:GameDir = Join-Path $workDir 'DemoMv'
$script:DataDir = Join-Path $workDir 'data'
$script:ProjectPath = $null
$script:Cases = New-Object System.Collections.ArrayList
$script:Checks = New-Object System.Collections.ArrayList
$script:ActiveHelper = $null
$script:ActiveEditResult = $null
$script:ActiveSignalFile = $null
$script:ActiveEditIndex = 0
$script:ActiveEditText = ''
$script:ActiveEditMarker = ''
$script:FatalError = $null
$script:StartedAt = (Get-Date).ToString('o')
$script:FinishedAt = $null
$script:ExitCode = 1
$script:FinalStateBeforeCleanup = $null
$script:Utf8NoBom = [System.Text.UTF8Encoding]::new($false)
$script:PowerShellExe = (Get-Process -Id $PID).Path

# ── 通用辅助函数 ──────────────────────────────────────────────────────────────
function Write-Utf8File {
    param([string]$Path, [string]$Text)
    [System.IO.File]::WriteAllText($Path, [string]$Text, $script:Utf8NoBom)
}

function Get-QuotedArgument {
    param([string]$Value)
    # 传给真实进程的每个参数都加双引号；本测试的路径与令牌不含双引号。
    return '"' + ($Value -replace '"', '\"') + '"'
}

function Get-DisplayCommand {
    param([string[]]$Arguments)
    $shown = @($Arguments | ForEach-Object {
        if ($_ -match '[\s"]') { '"' + ($_ -replace '"', '\"') + '"' } else { $_ }
    })
    return ('"' + $script:CliPath + '" ' + ($shown -join ' '))
}

function Get-ProjectState {
    if ([string]::IsNullOrWhiteSpace($script:ProjectPath) -or -not (Test-Path -LiteralPath $script:ProjectPath -PathType Leaf)) {
        return [pscustomobject][ordered]@{
            Exists = $false; Path = $script:ProjectPath; Sha256 = $null; Length = 0L
            Revision = $null; JsonValid = $false; GameId = $null; ExternalMarker = $null
            Translated = @(); TranslatedCount = 0
        }
    }
    $item = Get-Item -LiteralPath $script:ProjectPath
    $raw = [System.IO.File]::ReadAllText($item.FullName, [System.Text.Encoding]::UTF8)
    $sha = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash.ToUpperInvariant()
    $revision = $null; $valid = $false; $gameId = $null; $marker = $null; $translated = @()
    try {
        $project = $raw | ConvertFrom-Json
        $revision = [long]$project.Revision
        $gameId = [string]$project.GameId
        $translated = @($project.Segments | ForEach-Object { [string]$_.Translated })
        if (@($project.PSObject.Properties.Name) -contains 'ExternalMarker') {
            $marker = [string]$project.ExternalMarker
        }
        $valid = $true
    } catch {
        $valid = $false
    }
    $count = 0
    foreach ($t in $translated) { if (-not [string]::IsNullOrWhiteSpace($t)) { $count++ } }
    return [pscustomobject][ordered]@{
        Exists = $true; Path = $item.FullName; Sha256 = $sha; Length = [long]$item.Length
        Revision = $revision; JsonValid = $valid; GameId = $gameId; ExternalMarker = $marker
        Translated = $translated; TranslatedCount = $count
    }
}

function Save-ProjectSnapshot {
    param([string]$Name)
    if ([string]::IsNullOrWhiteSpace($script:ProjectPath) -or -not (Test-Path -LiteralPath $script:ProjectPath -PathType Leaf)) { return }
    $dest = Join-Path $script:SnapshotsDir ($Name + '.json')
    Copy-Item -LiteralPath $script:ProjectPath -Destination $dest -Force
}

function Add-Check {
    param([string]$Id, [string]$Title, [bool]$Condition, [string]$Expected, [string]$Observed)
    $status = 'FAIL'
    if ($Condition) { $status = 'PASS' }
    $check = [pscustomobject][ordered]@{
        id = $Id; title = $Title; status = $status; expected = $Expected
        observed = $Observed; recordedAt = (Get-Date).ToString('o')
    }
    [void]$script:Checks.Add($check)
    Write-Host ("[{0}] {1} {2} — {3}" -f $status, $Id, $Title, $Observed)
    return $check
}

function Get-RetryTokenFromText {
    param([string]$Text)
    $m = [regex]::Match([string]$Text, '--overwrite-external\s+(?<rev>\d+):(?<hash>[0-9a-fA-F]{64})')
    if (-not $m.Success) { return $null }
    return ('{0}:{1}' -f $m.Groups['rev'].Value, $m.Groups['hash'].Value)
}

function Get-CurrentDiskTokenFromText {
    param([string]$Text)
    $m = [regex]::Match([string]$Text, '当前磁盘版本：r(?<rev>\d+):(?<hash>[0-9a-fA-F]{64})')
    if (-not $m.Success) { return $null }
    return ('{0}:{1}' -f $m.Groups['rev'].Value, $m.Groups['hash'].Value)
}

function Invoke-ProcessCapture {
    param(
        [string[]]$Arguments,
        [int]$TimeoutMs = 45000,
        [scriptblock]$AfterStart = $null
    )
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $script:CliPath
    $psi.Arguments = (($Arguments | ForEach-Object { Get-QuotedArgument ([string]$_) }) -join ' ')
    $psi.WorkingDirectory = $script:RunRoot
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.StandardOutputEncoding = $script:Utf8NoBom
    $psi.StandardErrorEncoding = $script:Utf8NoBom
    $psi.EnvironmentVariables['GTBOX_DATA_DIR'] = $script:DataDir

    $process = New-Object System.Diagnostics.Process
    $process.StartInfo = $psi
    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
    $timedOut = $false
    $hookError = $null
    $exitCode = $null
    $stdout = ''; $stderr = ''
    try {
        [void]$process.Start()
        $outTask = $process.StandardOutput.ReadToEndAsync()
        $errTask = $process.StandardError.ReadToEndAsync()
        if ($null -ne $AfterStart) {
            try { & $AfterStart $process }
            catch { $hookError = $_.Exception.Message }
        }
        if (-not $process.WaitForExit($TimeoutMs)) {
            $timedOut = $true
            try { $process.Kill() } catch { }
            [void]$process.WaitForExit(3000)
        }
        $stdout = [string]$outTask.GetAwaiter().GetResult()
        $stderr = [string]$errTask.GetAwaiter().GetResult()
        $exitCode = $process.ExitCode
    } finally {
        $stopwatch.Stop()
        try { $process.Dispose() } catch { }
    }
    return [pscustomobject][ordered]@{
        ExitCode = $exitCode; TimedOut = $timedOut; DurationMs = $stopwatch.ElapsedMilliseconds
        Stdout = $stdout; Stderr = $stderr; HookError = $hookError
    }
}

function Invoke-CliCase {
    param(
        [string]$Id,
        [string]$Title,
        [string]$Scenario,
        [string]$Expected,
        [string[]]$Arguments,
        [int]$TimeoutSec = 45,
        [scriptblock]$AfterStart = $null
    )
    $script:ActiveEditResult = $null
    $before = Get-ProjectState
    $result = Invoke-ProcessCapture -Arguments $Arguments -TimeoutMs ($TimeoutSec * 1000) -AfterStart $AfterStart
    $after = Get-ProjectState
    $unchanged = (($before.Exists -eq $after.Exists) -and (-not $before.Exists -or $before.Sha256 -eq $after.Sha256))
    $case = [pscustomobject][ordered]@{
        id = $Id; title = $Title; scenario = $Scenario; expected = $Expected
        argv = @($Arguments); commandLine = (Get-DisplayCommand -Arguments $Arguments)
        cwd = $script:RunRoot; dataDir = $script:DataDir
        startedAt = (Get-Date).ToString('o')
        exitCode = $result.ExitCode; timedOut = $result.TimedOut; durationMs = $result.DurationMs
        diskBeforeSha256 = $before.Sha256; diskAfterSha256 = $after.Sha256
        diskBeforeRevision = $before.Revision; diskAfterRevision = $after.Revision
        diskUnchanged = $unchanged; jsonValidAfter = $after.JsonValid
        externalMarkerAfter = $after.ExternalMarker
        translatedCountBefore = $before.TranslatedCount; translatedCountAfter = $after.TranslatedCount
        hookError = $result.HookError; externalEdit = $script:ActiveEditResult
        externalEditPreserved = $null
        stdout = $result.Stdout; stderr = $result.Stderr
    }
    if ($null -ne $script:ActiveEditResult) {
        $edit = $script:ActiveEditResult
        $case.externalEditPreserved = ($after.JsonValid -and $after.Sha256 -eq $edit.After.Sha256 -and
            $after.ExternalMarker -eq $edit.Marker -and $after.Translated[$edit.SegmentIndex] -eq $edit.TranslatedText)
    }
    [void]$script:Cases.Add($case)
    Write-Host ("[命令] {0} exit={1} 超时={2} 耗时={3}ms 文件SHA {4} → {5}" -f $Id, $case.exitCode, $case.timedOut, $case.durationMs, $case.diskBeforeSha256, $case.diskAfterSha256)
    return $case
}

function Set-ExternalProjectEdit {
    param([int]$SegmentIndex, [string]$TranslatedText, [string]$Marker)
    $before = Get-ProjectState
    if (-not $before.Exists) { throw '外部修改失败：项目文件不存在' }
    $raw = [System.IO.File]::ReadAllText($script:ProjectPath, [System.Text.Encoding]::UTF8)
    $project = $raw | ConvertFrom-Json
    $oldRev = [long]$project.Revision
    if ($project.Segments.Count -le $SegmentIndex) { throw "外部修改失败：不存在段索引 $SegmentIndex" }
    $project.Revision = [long]($oldRev + 1)
    $project.UpdatedAt = [long][DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
    $project.Segments[$SegmentIndex].Translated = $TranslatedText
    $project | Add-Member -MemberType NoteProperty -Name 'ExternalMarker' -Value $Marker -Force
    $json = $project | ConvertTo-Json -Depth 100
    [System.IO.File]::WriteAllText($script:ProjectPath, $json, $script:Utf8NoBom)
    $after = Get-ProjectState
    if (-not $after.JsonValid -or $after.Revision -ne ($oldRev + 1) -or $after.Sha256 -eq $before.Sha256) {
        throw '外部修改后校验失败：JSON、Revision 或文件 SHA 未按预期变化'
    }
    return [pscustomobject][ordered]@{
        SegmentIndex = $SegmentIndex; TranslatedText = $TranslatedText; Marker = $Marker
        Before = $before; After = $after; EditedAt = (Get-Date).ToString('o')
    }
}

# ── mock 提供方：可控地拉长“加载后、保存前”的窗口 ─────────────────────────────
$mockScriptPath = Join-Path $workDir 'mock-provider.ps1'
$mockScript = @'
param([int]$Port, [string]$ReadyFile, [int]$DelayMs = 2500, [int]$MaxSeconds = 60)
$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)
$signalPath = Join-Path (Split-Path -Parent $ReadyFile) ((Split-Path -Leaf $ReadyFile) -replace '^mock-ready-', 'mock-signal-')
$listener = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, $Port)
$listener.Start()
try {
    [System.IO.File]::WriteAllText($ReadyFile, 'ready', $utf8)
    $deadline = [DateTime]::UtcNow.AddSeconds($MaxSeconds)
    $client = $null
    while ($null -eq $client) {
        $accept = $listener.AcceptTcpClientAsync()
        while (-not $accept.Wait(200)) {
            if ([DateTime]::UtcNow -gt $deadline) { throw 'mock 等待请求超时' }
        }
        $client = $accept.Result
    }
    try {
        $stream = $client.GetStream()
        $stream.ReadTimeout = 10000
        $stream.WriteTimeout = 10000
        $buffer = New-Object byte[] 8192
        $memory = New-Object System.IO.MemoryStream
        $headerEnd = -1
        $contentLength = 0
        while ($true) {
            $read = $stream.Read($buffer, 0, $buffer.Length)
            if ($read -le 0) { break }
            $memory.Write($buffer, 0, $read)
            $all = $memory.ToArray()
            if ($headerEnd -lt 0) {
                $text = [System.Text.Encoding]::ASCII.GetString($all)
                $idx = $text.IndexOf("`r`n`r`n")
                if ($idx -ge 0) {
                    $headerEnd = $idx + 4
                    $head = $text.Substring(0, $idx)
                    $m = [regex]::Match($head, '(?im)^Content-Length:\s*(\d+)')
                    if ($m.Success) { $contentLength = [int]$m.Groups[1].Value }
                }
            }
            if ($headerEnd -ge 0 -and $all.Length -ge ($headerEnd + $contentLength)) { break }
        }
        # 请求已完整到达：此时 CLI 已加载项目并正在等待翻译响应。
        [System.IO.File]::WriteAllText($signalPath, 'request-received', $utf8)
        Start-Sleep -Milliseconds $DelayMs
        $body = '{"choices":[{"message":{"role":"assistant","content":"[\"MOCK-并发测试译文\"]"},"finish_reason":"stop"}],"usage":{"prompt_tokens":10,"completion_tokens":5,"total_tokens":15}}'
        $bodyBytes = [System.Text.Encoding]::UTF8.GetBytes($body)
        $head = "HTTP/1.1 200 OK`r`nContent-Type: application/json; charset=utf-8`r`nContent-Length: $($bodyBytes.Length)`r`nConnection: close`r`n`r`n"
        $headBytes = [System.Text.Encoding]::ASCII.GetBytes($head)
        $stream.Write($headBytes, 0, $headBytes.Length)
        $stream.Write($bodyBytes, 0, $bodyBytes.Length)
        $stream.Flush()
    } finally {
        if ($null -ne $client) { $client.Close() }
    }
} finally {
    $listener.Stop()
}
'@
[System.IO.File]::WriteAllText($mockScriptPath, $mockScript, [System.Text.UTF8Encoding]::new($true))

function Stop-MockProvider {
    if ($null -eq $script:ActiveHelper) { return }
    $p = $script:ActiveHelper
    try {
        $p.Refresh()
        if (-not $p.HasExited) {
            try { $p.Kill() } catch { }
            [void]$p.WaitForExit(3000)
        }
    } catch { } finally {
        try { $p.Dispose() } catch { }
        $script:ActiveHelper = $null
    }
}

function Start-MockProvider {
    Stop-MockProvider
    $probe = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, 0)
    $probe.Start()
    $port = ([System.Net.IPEndPoint]$probe.LocalEndpoint).Port
    $probe.Stop()
    $token = [Guid]::NewGuid().ToString('N')
    $ready = Join-Path $script:WorkDir ("mock-ready-$token.txt")
    $signal = Join-Path $script:WorkDir ("mock-signal-$token.txt")
    $outLog = Join-Path $script:WorkDir ("mock-out-$token.log")
    $errLog = Join-Path $script:WorkDir ("mock-err-$token.log")
    $argLine = '-NoProfile -ExecutionPolicy Bypass -File "{0}" -Port {1} -ReadyFile "{2}" -DelayMs {3} -MaxSeconds 60' -f $mockScriptPath, $port, $ready, $script:MockDelayMs
    $p = Start-Process -FilePath $script:PowerShellExe -ArgumentList $argLine -WindowStyle Hidden -PassThru -RedirectStandardOutput $outLog -RedirectStandardError $errLog
    $script:ActiveHelper = $p
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    while (-not (Test-Path -LiteralPath $ready) -and -not $p.HasExited -and $sw.ElapsedMilliseconds -lt 10000) {
        Start-Sleep -Milliseconds 50
    }
    if (-not (Test-Path -LiteralPath $ready)) {
        $detail = ''
        if (Test-Path -LiteralPath $errLog) { $detail = [System.IO.File]::ReadAllText($errLog, [System.Text.Encoding]::UTF8) }
        Stop-MockProvider
        throw "mock 提供方启动失败：$detail"
    }
    return [pscustomobject][ordered]@{ Port = $port; ReadyFile = $ready; SignalFile = $signal; Process = $p; StdoutLog = $outLog; StderrLog = $errLog }
}

function Get-MockOpenAiArguments {
    param([int]$Port)
    return [string[]]@(
        'translate', '--game', $script:GameDir, '--provider', 'openai',
        '--base-url', ("http://127.0.0.1:{0}/v1" -f $Port), '--model', 'e2e-mock',
        '--api-key', 'e2e-test-key', '--limit', '1', '--no-cache', '--concurrency', '1', '--max-tokens', '512'
    )
}

function Write-Evidence {
    param([int]$ExitCode)
    $script:FinishedAt = (Get-Date).ToString('o')
    foreach ($case in $script:Cases) {
        $base = Join-Path $script:CommandsDir $case.id
        Write-Utf8File -Path ($base + '.json') -Text (ConvertTo-Json -InputObject $case -Depth 25)
        Write-Utf8File -Path ($base + '.stdout.txt') -Text ([string]$case.stdout)
        Write-Utf8File -Path ($base + '.stderr.txt') -Text ([string]$case.stderr)
    }
    $passed = @($script:Checks | Where-Object { $_.status -eq 'PASS' }).Count
    $failed = @($script:Checks | Where-Object { $_.status -eq 'FAIL' }).Count
    $unverified = @($script:Checks | Where-Object { $_.status -eq 'UNVERIFIED' }).Count
    $cliInfo = Get-Item -LiteralPath $script:CliPath
    $finalState = $script:FinalStateBeforeCleanup
    if ($null -eq $finalState) { $finalState = Get-ProjectState }
    $summary = [pscustomobject][ordered]@{
        runId = $script:RunId; startedAt = $script:StartedAt; finishedAt = $script:FinishedAt
        overall = $(if ($ExitCode -eq 0 -and $failed -eq 0 -and $unverified -eq 0 -and $null -eq $script:FatalError) { 'PASS' } else { 'FAIL' })
        scriptExitCode = $ExitCode; fatalError = $script:FatalError
        counts = [pscustomobject][ordered]@{ pass = $passed; fail = $failed; unverified = $unverified }
        cliPath = $script:CliPath; cliVersion = $cliInfo.VersionInfo.FileVersion
        cliProductVersion = $cliInfo.VersionInfo.ProductVersion
        cliSha256 = (Get-FileHash -LiteralPath $script:CliPath -Algorithm SHA256).Hash.ToUpperInvariant()
        fixturePath = $fixturePath; runRoot = $script:RunRoot; evidenceDir = $script:EvidenceDir
        workDirectoryRemoved = (-not (Test-Path -LiteralPath $script:WorkDir))
        mockDelayMs = $script:MockDelayMs; commandTimeoutSec = $script:CommandTimeoutSec
        gameId = $finalState.GameId; dataDir = $script:DataDir; finalProjectSha256 = $finalState.Sha256
        finalProjectRevision = $finalState.Revision
        checks = @($script:Checks)
    }
    Write-Utf8File -Path (Join-Path $script:EvidenceDir 'summary.json') -Text (ConvertTo-Json -InputObject $summary -Depth 30)
    Write-Utf8File -Path (Join-Path $script:EvidenceDir 'transcript.json') -Text (ConvertTo-Json -InputObject ([object[]]$script:Cases.ToArray()) -Depth 30)
    $lines = New-Object System.Collections.ArrayList
    [void]$lines.Add(('运行 {0}；整体 {1}；脚本退出码 {2}；PASS={3} FAIL={4} UNVERIFIED={5}' -f $script:RunId, $summary.overall, $ExitCode, $passed, $failed, $unverified))
    [void]$lines.Add(('CLI：{0}（{1}）' -f $script:CliPath, $summary.cliVersion))
    [void]$lines.Add(('游戏ID：{0}；数据目录：{1}' -f $summary.gameId, $script:DataDir))
    if ($script:FatalError) { [void]$lines.Add(('致命错误：{0}' -f $script:FatalError)) }
    [void]$lines.Add('')
    foreach ($check in $script:Checks) {
        [void]$lines.Add(('[{0}] {1} {2}：{3}' -f $check.status, $check.id, $check.title, $check.observed))
    }
    [void]$lines.Add('')
    [void]$lines.Add('各命令：')
    foreach ($case in $script:Cases) {
        [void]$lines.Add(('  {0} | exit={1} | 超时={2} | 前后SHA {3} -> {4}' -f $case.id, $case.exitCode, $case.timedOut, $case.diskBeforeSha256, $case.diskAfterSha256))
        [void]$lines.Add(('    命令：{0}' -f $case.commandLine))
    }
    Write-Utf8File -Path (Join-Path $script:EvidenceDir 'summary.txt') -Text ($lines -join "`r`n")
}

$mainStarted = $false
try {
    New-Item -ItemType Directory -Path $script:WorkDir -Force | Out-Null
    Copy-Item -LiteralPath $fixturePath -Destination $script:GameDir -Recurse
    Write-Host "本次运行：$runId"
    Write-Host "CLI：$($script:CliPath)"
    Write-Host "隔离游戏副本：$($script:GameDir)"
    Write-Host "隔离数据目录：$($script:DataDir)"
    Write-Host "证据目录：$($script:EvidenceDir)"

    # 00 提取：只复制夹具到隔离目录，并由真实 CLI 生成项目。
    $extract = Invoke-CliCase -Id '00-extract' -Title '隔离提取 DemoMv' -Scenario 'SETUP' -Expected 'exit 0，创建唯一项目 JSON' -Arguments @('extract', '--game', $script:GameDir) -TimeoutSec $script:CommandTimeoutSec
    $projects = @(Get-ChildItem -LiteralPath (Join-Path $script:DataDir 'projects') -Filter '*.project.json' -File -ErrorAction SilentlyContinue)
    if ($projects.Count -eq 1) { $script:ProjectPath = $projects[0].FullName }
    $state0 = Get-ProjectState
    $setupOk = ($extract.exitCode -eq 0 -and -not $extract.timedOut -and $projects.Count -eq 1 -and $state0.JsonValid -and
        [System.IO.Path]::GetFullPath($script:ProjectPath).StartsWith([System.IO.Path]::GetFullPath($script:WorkDir) + [System.IO.Path]::DirectorySeparatorChar, [System.StringComparison]::OrdinalIgnoreCase))
    $obs = "exit=$($extract.exitCode)，项目数=$($projects.Count)，游戏ID=$($state0.GameId)，Revision=$($state0.Revision)，JSON有效=$($state0.JsonValid)"
    [void](Add-Check -Id 'SETUP' -Title '真实 CLI extract 生成隔离项目' -Condition $setupOk -Expected 'exit 0，项目位于隔离数据目录且 JSON 可解析' -Observed $obs)
    if (-not $setupOk) { throw '隔离提取失败，无法继续后续场景' }
    $extract | Add-Member -NotePropertyName gameId -NotePropertyValue $state0.GameId -Force
    Write-Host ("项目文件：{0}；GameId={1}；初始 SHA={2}" -f $script:ProjectPath, $state0.GameId, $state0.Sha256)
    Save-ProjectSnapshot -Name '01-extract-r1'

    # A 正常无令牌保存：touch 与 echo 翻译都应成功。
    $a1 = Invoke-CliCase -Id 'A1-touch' -Title '无令牌 project --touch' -Scenario 'A 正常保存' -Expected 'exit 0，快照命令成功' -Arguments @('project', '--game', $script:GameDir, '--touch') -TimeoutSec $script:CommandTimeoutSec
    $a1Ok = ($a1.exitCode -eq 0 -and -not $a1.timedOut -and $a1.jsonValidAfter -and $a1.stdout -match '已拍快照')
    [void](Add-Check -Id 'A1' -Title '无令牌正常保存：project --touch' -Condition $a1Ok -Expected 'exit 0，输出“已拍快照”，项目 JSON 仍有效' -Observed ("exit=$($a1.exitCode)，JSON有效=$($a1.jsonValidAfter)，SHA未变=$($a1.diskUnchanged)"))

    $a2 = Invoke-CliCase -Id 'A2-echo' -Title '无令牌 echo 翻译写盘' -Scenario 'A 正常保存' -Expected 'exit 0，Revision+1，译文落盘' -Arguments @('translate', '--game', $script:GameDir, '--provider', 'echo', '--limit', '1') -TimeoutSec $script:CommandTimeoutSec
    $a2Ok = ($a2.exitCode -eq 0 -and -not $a2.timedOut -and $a2.jsonValidAfter -and
        $a2.diskAfterRevision -eq ([long]$a2.diskBeforeRevision + 1) -and
        $a2.translatedCountAfter -gt $a2.translatedCountBefore -and $a2.diskAfterSha256 -ne $a2.diskBeforeSha256 -and
        $a2.stdout -match '完成：已翻译')
    [void](Add-Check -Id 'A2' -Title '无令牌正常保存：translate --provider echo --limit 1' -Condition $a2Ok -Expected 'exit 0，Revision+1，已译数增加，文件 SHA 变化' -Observed ("exit=$($a2.exitCode)，Revision=$($a2.diskBeforeRevision)→$($a2.diskAfterRevision)，已译=$($a2.translatedCountBefore)→$($a2.translatedCountAfter)"))
    Save-ProjectSnapshot -Name '02-A2-echo-r2'

    # B0 按 lead 澄清：先外部改盘，再启动新进程无令牌，新进程会读取最新磁盘当作基线，正常 exit 0。
    $staticText = "外部静态译文-B0-$runId"
    $staticMarker = "B0-外部修改证据-$runId"
    $staticEdit = Set-ExternalProjectEdit -SegmentIndex 0 -TranslatedText $staticText -Marker $staticMarker
    Save-ProjectSnapshot -Name '03a-B0-external-before-fresh-process'
    $b0 = Invoke-CliCase -Id 'B0-static-fresh' -Title '外部先改盘后启动新无令牌进程' -Scenario 'B0 新进程加载最新版本（非并发）' -Expected '按 lead 澄清：无冲突预期；exit 0，外部内容成为基线' -Arguments @('translate', '--game', $script:GameDir, '--provider', 'echo', '--limit', '1') -TimeoutSec $script:CommandTimeoutSec
    $stateB0 = Get-ProjectState
    $b0Ok = ($b0.exitCode -eq 0 -and -not $b0.timedOut -and $stateB0.JsonValid -and
        $stateB0.Revision -eq ([long]$staticEdit.After.Revision + 1) -and
        $stateB0.ExternalMarker -eq $staticMarker -and $stateB0.Translated[0] -eq $staticText -and
        $b0.diskAfterSha256 -ne $staticEdit.After.Sha256 -and $b0.translatedCountAfter -gt $b0.translatedCountBefore)
    [void](Add-Check -Id 'B0' -Title '字面“先外部改盘、后新进程无令牌写”= 正常加载最新基线（非缺陷）' -Condition $b0Ok -Expected 'exit 0，不要求冲突；外部外部字段与译文保留，Revision 在外部修订上+1' -Observed ("exit=$($b0.exitCode)，外部修订 r$($staticEdit.After.Revision) → r$($stateB0.Revision)，ExternalMarker 保留=$($stateB0.ExternalMarker -eq $staticMarker)，外部译文保留=$($stateB0.Translated[0] -eq $staticText)"))
    Save-ProjectSnapshot -Name '03b-B0-fresh-result'

    # B 真冲突：mock 令同一 CLI 进程停在“已加载、未保存”窗口；主脚本在收到请求信号后修改磁盘。
    $mockB = Start-MockProvider
    $bArgs = Get-MockOpenAiArguments -Port $mockB.Port
    $bText = "外部并发译文-B-$runId"
    $bMarker = "B-并发外部标记-$runId"
    $script:ActiveSignalFile = $mockB.SignalFile
    $script:ActiveEditIndex = 2
    $script:ActiveEditText = $bText
    $script:ActiveEditMarker = $bMarker
    $afterStartB = {
        param($proc)
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        while (-not (Test-Path -LiteralPath $script:ActiveSignalFile) -and -not $proc.HasExited -and $sw.ElapsedMilliseconds -lt 15000) {
            Start-Sleep -Milliseconds 25
        }
        if (-not (Test-Path -LiteralPath $script:ActiveSignalFile)) { throw '15 秒内未观察到 mock 收到请求，不能证明 CLI 已加载旧基线' }
        $script:ActiveEditResult = Set-ExternalProjectEdit -SegmentIndex $script:ActiveEditIndex -TranslatedText $script:ActiveEditText -Marker $script:ActiveEditMarker
        Save-ProjectSnapshot -Name '04-B-conflict-disk-external'
    }
    $b1 = $null
    try {
        $b1 = Invoke-CliCase -Id 'B1-concurrent-conflict' -Title '同一 CLI 进程加载后保存前被外部改盘（无令牌）' -Scenario 'B 真实并发冲突' -Expected 'exit 2；输出当前磁盘令牌与 --overwrite-external 提示；磁盘保持外部版本' -Arguments $bArgs -TimeoutSec $script:CommandTimeoutSec -AfterStart $afterStartB
    } finally {
        Stop-MockProvider
    }
    $editB = $script:ActiveEditResult
    $bToken = $null; $bDiskToken = $null
    if ($null -ne $b1) { $bToken = Get-RetryTokenFromText $b1.stdout; $bDiskToken = Get-CurrentDiskTokenFromText $b1.stdout }
    $b1Ok = ($null -ne $b1 -and $null -eq $b1.hookError -and $null -ne $editB -and
        $b1.exitCode -eq 2 -and -not $b1.timedOut -and $b1.jsonValidAfter -and
        $b1.externalEditPreserved -eq $true -and $b1.stdout -match '--overwrite-external\s+\d+:[0-9a-fA-F]{64}' -and
        $b1.stdout -match '当前磁盘版本：r\d+:[0-9a-fA-F]{64}' -and $null -ne $bToken -and $bToken -eq $bDiskToken)
    [void](Add-Check -Id 'B1' -Title '真实并发冲突：加载旧基线后外部改盘，无令牌保存 exit 2' -Condition $b1Ok -Expected 'exit 2；stdout 含当前 r{rev}:{hash} 和可重试令牌提示；项目 SHA 等于外部改盘后的 SHA，外部译文/标记都在' -Observed ("exit=$($b1.exitCode)，钩子错误=$($b1.hookError)，令牌=$bToken，磁盘令牌=$bDiskToken，外部内容保留=$($b1.externalEditPreserved)，外部改盘前SHA=$($editB.Before.Sha256)，外部改盘后SHA=$($editB.After.Sha256)，命令后SHA=$($b1.diskAfterSha256)"))
    if ([string]::IsNullOrWhiteSpace($bToken)) { throw '真实冲突未产生可重试令牌，无法继续 C/D/E' }
    $extRevB = [long]$editB.After.Revision
    Save-ProjectSnapshot -Name '04b-B-conflict-disk-external-preserved'

    # C 用 B 输出的当前磁盘令牌重跑原 mock 命令，应成功写盘，外部内容成为基线。
    $mockC = Start-MockProvider
    $cArgs = [string[]]@((Get-MockOpenAiArguments -Port $mockC.Port) + @('--overwrite-external', $bToken))
    $c1 = $null
    try {
        $c1 = Invoke-CliCase -Id 'C1-token-retry' -Title '用冲突输出的当前令牌重跑原命令' -Scenario 'C 正确令牌一次加载并写盘' -Expected 'exit 0，Revision+1，外部内容保留，新译文落盘' -Arguments $cArgs -TimeoutSec $script:CommandTimeoutSec
    } finally {
        Stop-MockProvider
    }
    $stateC = Get-ProjectState
    $c1Ok = ($c1.exitCode -eq 0 -and -not $c1.timedOut -and $stateC.JsonValid -and
        $stateC.Revision -eq ($extRevB + 1) -and $stateC.ExternalMarker -eq $bMarker -and
        $stateC.Translated[2] -eq $bText -and $stateC.Translated[3] -match 'MOCK-并发测试译文' -and
        $c1.translatedCountAfter -gt $c1.translatedCountBefore -and
        $stateC.Sha256 -ne $editB.After.Sha256 -and $c1.stdout -match '完成：已翻译')
    [void](Add-Check -Id 'C1' -Title '正确令牌重试：加载成功、正常写盘、外部内容成为新基线' -Condition $c1Ok -Expected 'exit 0，JSON 可解析；Revision+1；外部 ExternalMarker/段[2] 保留；原未译段[3] 由 mock 译文写入' -Observed ("exit=$($c1.exitCode)，Revision=$($c1.diskBeforeRevision)→$($c1.diskAfterRevision)，JSON有效=$($stateC.JsonValid)，标记保留=$($stateC.ExternalMarker -eq $bMarker)，段2保留=$($stateC.Translated[2] -eq $bText)，段3新译文=$($stateC.Translated[3])，已译=$($c1.translatedCountBefore)→$($c1.translatedCountAfter)"))
    Save-ProjectSnapshot -Name '05-C-token-retry-result'
    if ($c1.exitCode -ne 0) { throw '正确令牌重试未成功，无法继续后续旧令牌/非法令牌验证' }

    # E1 B 使用的旧令牌在 C 写入新 Revision 后失效；并从输出中取得当前磁盘版本供 D/E2 使用。
    $e1 = Invoke-CliCase -Id 'E1-old-token-invalid' -Title 'C 写盘后旧令牌应失效' -Scenario 'E 一次性令牌旧版本失效' -Expected 'exit 2；旧 r5 令牌拒绝；输出当前 r6 令牌；磁盘不变' -Arguments ([string[]]@('translate', '--game', $script:GameDir, '--provider', 'echo', '--limit', '1', '--overwrite-external', $bToken)) -TimeoutSec $script:CommandTimeoutSec
    $currentToken = Get-CurrentDiskTokenFromText $e1.stdout
    $e1Ok = ($e1.exitCode -eq 2 -and -not $e1.timedOut -and $e1.diskUnchanged -and $e1.jsonValidAfter -and
        $e1.stdout -match '期望版本' -and $null -ne $currentToken -and $currentToken -ne $bToken -and
        $currentToken.StartsWith(("{0}:" -f $stateC.Revision)) -and
        $e1.stdout.Contains("--overwrite-external $currentToken"))
    [void](Add-Check -Id 'E1' -Title '旧令牌在磁盘修订改变后失效 exit 2，不写盘' -Condition $e1Ok -Expected 'exit 2，stdout 给出当前磁盘版本及新令牌，原文件 SHA 不变' -Observed ("旧令牌=$bToken，当前令牌=$currentToken，exit=$($e1.exitCode)，SHA不变=$($e1.diskUnchanged)"))
    if ([string]::IsNullOrWhiteSpace($currentToken)) { throw '旧令牌失败输出中未找到当前令牌，无法继续 D/E2' }
    $parts = $currentToken.Split(':')
    $currentRev = [long]$parts[0]
    $currentHash = [string]$parts[1]
    $baseWriteArgs = [string[]]@('translate', '--game', $script:GameDir, '--provider', 'echo', '--limit', '1')

    # D 各类非法/不匹配令牌：全部 exit 2，项目文件 SHA 保持不变。
    $wrongHash = '0' + $currentHash.Substring(1)
    if ($wrongHash -eq $currentHash) { $wrongHash = '1' + $currentHash.Substring(1) }
    $dCases = @(
        [pscustomobject]@{ Id = 'D1-wrong-hash'; Title = '错 hash（64 位合法 hex 但不匹配）'; Token = ("{0}:{1}" -f $currentRev, $wrongHash); Pattern = '期望内容哈希与当前磁盘版本不一致' },
        [pscustomobject]@{ Id = 'D2-wrong-revision'; Title = '错 revision（hash 正确，修订+1）'; Token = ("{0}:{1}" -f ($currentRev + 1), $currentHash); Pattern = '期望版本' },
        [pscustomobject]@{ Id = 'D3-format-error'; Title = '格式错（无冒号）'; Token = 'not-a-token'; Pattern = '令牌格式非法' },
        [pscustomobject]@{ Id = 'D4-short-hash'; Title = '短 hash（仅 8 位）'; Token = ("{0}:{1}" -f $currentRev, $currentHash.Substring(0, 8)); Pattern = '恰好 64 位十六进制' },
        [pscustomobject]@{ Id = 'D5-negative-revision'; Title = '负 revision'; Token = ("-1:{0}" -f $currentHash); Pattern = '必须是非负十进制整数' }
    )
    foreach ($d in $dCases) {
        $dArgs = [string[]]@($baseWriteArgs + @('--overwrite-external', $d.Token))
        $dc = Invoke-CliCase -Id $d.Id -Title $d.Title -Scenario 'D 非法或不匹配令牌拒绝' -Expected 'exit 2；原项目文件字节不变' -Arguments $dArgs -TimeoutSec $script:CommandTimeoutSec
        $dOk = ($dc.exitCode -eq 2 -and -not $dc.timedOut -and $dc.diskUnchanged -and $dc.jsonValidAfter -and $dc.stdout -match $d.Pattern -and $dc.stdout -match '令牌格式非法|未按 --overwrite-external 令牌加载项目')
        $extra = ''
        if ($d.Id -eq 'D1-wrong-hash' -or $d.Id -eq 'D2-wrong-revision') {
            $dOk = $dOk -and $dc.stdout.Contains("当前磁盘版本：r$currentToken") -and $dc.stdout.Contains("--overwrite-external $currentToken")
            $extra = '；输出含当前版本和新令牌提示'
        }
        [void](Add-Check -Id $d.Id -Title $d.Title -Condition $dOk -Expected 'exit 2，原项目 SHA 不变，stdout 含对应拒绝原因' -Observed ("exit=$($dc.exitCode)，SHA不变=$($dc.diskUnchanged)，原因匹配=$($dc.stdout -match $d.Pattern)$extra"))
    }

    # 裸 --overwrite-external：CLI 通用解析会把尾随裸参数补成 true，但必须由严格解析拒绝为 exit 2。
    $bare = Invoke-CliCase -Id 'D6-bare-toggle' -Title '裸 --overwrite-external（无值）' -Scenario 'D 非法或不匹配令牌拒绝' -Expected 'exit 2；不得把 true 当令牌；原项目字节不变' -Arguments ([string[]]@($baseWriteArgs + @('--overwrite-external'))) -TimeoutSec $script:CommandTimeoutSec
    $bareOk = ($bare.exitCode -eq 2 -and -not $bare.timedOut -and $bare.diskUnchanged -and $bare.jsonValidAfter -and $bare.stdout -match '令牌格式非法' -and $bare.stdout -match '令牌缺少冒号')
    [void](Add-Check -Id 'D6' -Title '裸 --overwrite-external（无值）' -Condition $bareOk -Expected 'exit 2，令牌格式非法消息，原项目 SHA 不变' -Observed ("exit=$($bare.exitCode)，SHA不变=$($bare.diskUnchanged)，格式拒绝=$($bare.stdout -match '令牌格式非法')"))

    # 额外覆盖等号写法：不得被当未知 flag 静默忽略。
    $equalsArg = "--overwrite-external=$currentRev`:$currentHash"
    $eq = Invoke-CliCase -Id 'D7-equals-syntax' -Title '等号写法 --overwrite-external=<令牌>' -Scenario 'D 非法或不匹配令牌拒绝' -Expected 'exit 2；明确拒绝等号写法；原项目字节不变' -Arguments ([string[]]@($baseWriteArgs + @($equalsArg))) -TimeoutSec $script:CommandTimeoutSec
    $eqOk = ($eq.exitCode -eq 2 -and -not $eq.timedOut -and $eq.diskUnchanged -and $eq.jsonValidAfter -and $eq.stdout -match '不支持 --overwrite-external=<令牌> 写法')
    [void](Add-Check -Id 'D7' -Title '等号写法被显式拒绝' -Condition $eqOk -Expected 'exit 2，提示改用空格分隔，原项目 SHA 不变' -Observed ("exit=$($eq.exitCode)，SHA不变=$($eq.diskUnchanged)，显式拒绝=$($eq.stdout -match '不支持 --overwrite-external=')"))

    # E2 正确令牌先完成加载，随后保存前再次被外部改盘；令牌只允许本次加载，普通保存仍必须冲突。
    $mockE = Start-MockProvider
    $eArgs = [string[]]@((Get-MockOpenAiArguments -Port $mockE.Port) + @('--overwrite-external', $currentToken))
    $eText = "外部再次改盘-E2-$runId"
    $eMarker = "E2-令牌加载后再改盘-$runId"
    $script:ActiveSignalFile = $mockE.SignalFile
    $script:ActiveEditIndex = 2
    $script:ActiveEditText = $eText
    $script:ActiveEditMarker = $eMarker
    $afterStartE = {
        param($proc)
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        while (-not (Test-Path -LiteralPath $script:ActiveSignalFile) -and -not $proc.HasExited -and $sw.ElapsedMilliseconds -lt 15000) {
            Start-Sleep -Milliseconds 25
        }
        if (-not (Test-Path -LiteralPath $script:ActiveSignalFile)) { throw '15 秒内未观察到 mock 收到请求，不能证明正确令牌已加载且正在等待保存' }
        $script:ActiveEditResult = Set-ExternalProjectEdit -SegmentIndex $script:ActiveEditIndex -TranslatedText $script:ActiveEditText -Marker $script:ActiveEditMarker
        Save-ProjectSnapshot -Name '06-E2-token-then-external-conflict-disk'
    }
    $e2 = $null
    try {
        $e2 = Invoke-CliCase -Id 'E2-token-loaded-then-conflict' -Title '正确令牌加载后保存前再次外部改盘' -Scenario 'E 一次性令牌不强制后续保存' -Expected 'exit 2；当前磁盘令牌；磁盘保持第二次外部内容' -Arguments $eArgs -TimeoutSec $script:CommandTimeoutSec -AfterStart $afterStartE
    } finally {
        Stop-MockProvider
    }
    $editE = $script:ActiveEditResult
    $eDiskToken = $null
    if ($null -ne $e2) { $eDiskToken = Get-CurrentDiskTokenFromText $e2.stdout }
    $e2Ok = ($null -ne $e2 -and $null -eq $e2.hookError -and $null -ne $editE -and
        $e2.exitCode -eq 2 -and -not $e2.timedOut -and $e2.jsonValidAfter -and
        $e2.externalEditPreserved -eq $true -and $e2.stdout -match '--overwrite-external\s+\d+:[0-9a-fA-F]{64}' -and
        $e2.stdout -match '当前磁盘版本：r\d+:[0-9a-fA-F]{64}' -and
        $e2.stdout.Contains("--overwrite-external $eDiskToken") -and
        $eDiskToken.StartsWith(("{0}:" -f $editE.After.Revision)))
    [void](Add-Check -Id 'E2' -Title '正确令牌加载后再次外部改盘：后续普通保存仍冲突、绝不静默覆盖' -Condition $e2Ok -Expected 'exit 2；输出第二次外部改盘后的当前令牌；项目 SHA 等于第二次外部改盘 SHA，外部新译文与标记保留' -Observed ("exit=$($e2.exitCode)，钩子错误=$($e2.hookError)，一次性加载令牌=$currentToken，冲突磁盘令牌=$eDiskToken，外部内容保留=$($e2.externalEditPreserved)，第二次外部SHA=$($editE.After.Sha256)，命令后SHA=$($e2.diskAfterSha256)"))
    Save-ProjectSnapshot -Name '06b-E2-conflict-disk-external-preserved'

    $stateEnd = Get-ProjectState
    [void](Add-Check -Id 'FINAL' -Title '收尾项目磁盘状态' -Condition ($stateEnd.JsonValid -and $stateEnd.ExternalMarker -eq $eMarker -and $stateEnd.Translated[2] -eq $eText) -Expected '最终 JSON 可解析，E2 外部内容保留，未被测试收尾误清理' -Observed ("JSON有效=$($stateEnd.JsonValid)，Revision=$($stateEnd.Revision)，ExternalMarker=$($stateEnd.ExternalMarker)，最终SHA=$($stateEnd.Sha256)"))
} catch {
    $script:FatalError = $_.Exception.Message
    Write-Host ("[FATAL] {0}" -f $script:FatalError)
} finally {
    Stop-MockProvider
    try {
        # 清理前先采集最终项目状态；摘要同时记录“临时目录已清理”的实际结果。
        $script:FinalStateBeforeCleanup = Get-ProjectState
        $failedChecks = @($script:Checks | Where-Object { $_.status -ne 'PASS' }).Count
        if ($null -eq $script:FatalError -and $failedChecks -eq 0) { $script:ExitCode = 0 } else { $script:ExitCode = 1 }
        if (-not $KeepWork) {
            $resolvedWork = [System.IO.Path]::GetFullPath($script:WorkDir)
            $resolvedRoot = [System.IO.Path]::GetFullPath($script:RunRoot)
            $expectedLeaf = 'work'
            if ($resolvedWork.StartsWith($resolvedRoot + [System.IO.Path]::DirectorySeparatorChar, [System.StringComparison]::OrdinalIgnoreCase) -and
                (Split-Path -Leaf $resolvedWork) -eq $expectedLeaf -and (Test-Path -LiteralPath $resolvedWork)) {
                try { Remove-Item -LiteralPath $resolvedWork -Recurse -Force }
                catch { Write-Host ("[清理警告] 临时目录未能完全删除：{0}；{1}" -f $resolvedWork, $_.Exception.Message); $script:ExitCode = 1 }
            }
        }
        # 在清理完成后写证据，确保 summary.json 的 workDirectoryRemoved 是实际结果。
        Write-Evidence -ExitCode $script:ExitCode
    } catch {
        Write-Host ("[证据写入失败] {0}" -f $_.Exception.Message)
        $script:ExitCode = 1
    }
}

Write-Host ("证据目录：{0}" -f $script:EvidenceDir)
Write-Host ("汇总：{0}" -f (Join-Path $script:EvidenceDir 'summary.txt'))
exit $script:ExitCode
