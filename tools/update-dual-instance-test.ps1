#requires -Version 5.1
<#
.SYNOPSIS
  GTBox 1.85.20 真实双实例更新互斥 / 持锁进程被杀恢复 / 升级窗口保护 + FAIL 标记回归（隔离 UIA 端到端测试）。

.DESCRIPTION
  只做隔离测试：
    * 只在 -WorkRoot（默认 E:\Downloads\DeepSeek\update-dual-e2e）下创建隔离副本、独立 data、慢速本地 HTTP 源与证据；
      不读写 H:，不修改生产源码/其他脚本，不 build。
    * 每个“实例”都是 -AppSourceDir 的独立副本，各自使用 <实例目录>\data；绝不使用真实用户数据目录。
    * 本地慢速 HTTP 源（Python ThreadingHTTPServer，仅 127.0.0.1）：清单指向假版本，payload 为任意字节的测试文件
      （不是真实安装包）；每个下载请求发完首块 16KB 后停在 release.<序号> 门闩上，直到测试写入门闩才继续。
      三个场景都只验证到“拿到/没拿到锁、下载是否启动/被干扰、pending/attempt 状态”，并在完成前点“取消下载”，
      因此不会真正启动安装器或改动任何安装目录。
    * 只结束本脚本自己启动并记录了 PID、或可执行路径/命令行位于本次 RunDir 下的进程。

  场景：
    A 同一安装/同一 data 的双进程同时更新：实例1自动检查→确认→下载持锁（服务端暂停）；期间从同一目录启动第二进程并点“检查更新”，
      应提示 update.lock 被占用且不创建新的 attempt/pending、不请求清单、不干扰实例1 的 .part；
      取消实例1后锁释放，第二进程再次检查→确认→开始自己的下载（HTTP 第2次下载、独立 attempt）。
    B 同一安装/同一 data 的持锁进程被杀：实例1进入下载后 Stop-Process -Force；确认 update.lock 文件保留但独占句柄已由 OS 释放；
      第二进程手动检查→确认→拿到锁并开始下载（新建自己的 attempt，不覆盖强杀遗留的孤儿 attempt）。
    C 安装窗口保护：合成 pending.json（Version=1.85.22 > 当前，StartedAt=now，无结果标记，attempt 目录独立）；
      新实例自动检查应静默跳过（无对话框、无 HTTP 请求），更新页出现等待状态；手动检查提示等待（pending 文案）；
      pending 仍保留；随后写入 FAIL 5 结果标记并重启，应立刻提示“上次自动升级到 1.85.22 失败（安装脚本结果：FAIL 5…）”，
      确认后 pending/标记/attempt 一并清除（证明 FAIL 标记没有被 IsUpdateInProgress 吞掉）。
    D 独立安装副本 + 各自独立 data 的双实例同时更新：两副本应共享全局 update-global.lock（锁路径不在各 data 下），
      第二副本自动静默/手动提示等待、不创建 attempt、不发起下载；第一副本取消后第二副本可取得同一全局锁重新发起。
      1.85.20 及更早版本的两把 update.lock 路径不同，本场景会因“不互斥”而 FAIL；
      （1.85.21 起锁路径改为每用户全局 %LOCALAPPDATA%\GTBox\update-global.lock，D 断言两独立 data 副本共享同一全局锁：
      第二副本自动静默/手动提示等待、不建 attempt、不发起下载；第一副本取消后第二副本可取得同一全局锁重新发起）。
  A/B/C/D 的锁路径都按实际全局锁路径 %LOCALAPPDATA%\GTBox\update-global.lock 观测（可用 -GlobalLockPath 显式覆盖）。

.EXAMPLE
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File E:\Downloads\DeepSeek\GTBox\tools\update-dual-instance-test.ps1
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = 'E:\Downloads\DeepSeek\GTBox',
    [string]$WorkRoot = 'E:\Downloads\DeepSeek\update-dual-e2e',
    [string]$AppSourceDir = 'E:\Downloads\DeepSeek\GTBox-1.85.21-installtest',
    [string]$AppSourceExe = '',
    [string]$TargetVersion = '1.85.22',
    [string]$PendingTargetVersion = '1.85.22',
    [string]$GlobalLockPath = '',
    [string]$Only = ''
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)

# ============================================================================
# 基础工具
# ============================================================================
function Write-Utf8File {
    param([string]$Path, [string]$Text)
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void](New-Item -ItemType Directory -Path $dir -Force) }
    [IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($false)))
}
function Read-SharedText {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return '' }
    $fs = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
    try {
        $sr = New-Object System.IO.StreamReader($fs, [Text.Encoding]::UTF8, $true)
        try { return $sr.ReadToEnd() } finally { $sr.Dispose() }
    } finally { $fs.Dispose() }
}
function Save-JsonFile {
    param([string]$Path, $Object, [int]$Depth = 20)
    Write-Utf8File -Path $Path -Text ($Object | ConvertTo-Json -Depth $Depth)
}
function Get-FreeTcpPort {
    $listener = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, 0)
    $listener.Start()
    $port = ([System.Net.IPEndPoint]$listener.LocalEndpoint).Port
    $listener.Stop()
    return [int]$port
}
function Add-Check {
    param($List, [string]$Name, [bool]$Ok, [string]$Detail = '')
    $List.Add([ordered]@{ name = $Name; ok = [bool]$Ok; detail = $Detail }) | Out-Null
}
function Get-ExeVersion3 {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return '' }
    $fv = (Get-Item -LiteralPath $Path).VersionInfo.FileVersion
    if ($fv -match '(\d+)\.(\d+)\.(\d+)') { return ('{0}.{1}.{2}' -f $Matches[1], $Matches[2], $Matches[3]) }
    return ''
}
function Get-ElapsedSec {
    param($Stopwatch)
    return [math]::Round($Stopwatch.Elapsed.TotalSeconds, 1)
}

# ============================================================================
# 慢速本地 HTTP 更新源
# ============================================================================
$script:ServerPy = @'
import sys, os, json, time, threading
from http.server import ThreadingHTTPServer, BaseHTTPRequestHandler

root = sys.argv[1]
port = int(sys.argv[2])
manifest_path = os.path.join(root, 'gtbox-update.json')
payload_path = os.path.join(root, 'payload.bin')
log_path = os.path.join(root, 'server.jsonl')
lock = threading.Lock()
counter = {'downloads': 0, 'manifests': 0}

def log(event, **kw):
    now = time.time()
    rec = {'ts': time.strftime('%Y-%m-%dT%H:%M:%S', time.localtime(now)) + ('.%03d' % int((now % 1) * 1000)), 'event': event}
    rec.update(kw)
    with lock:
        with open(log_path, 'a', encoding='utf-8') as f:
            f.write(json.dumps(rec, ensure_ascii=False) + '\n')

class Handler(BaseHTTPRequestHandler):
    protocol_version = 'HTTP/1.1'
    def log_message(self, *args):
        pass
    def do_GET(self):
        path = self.path.split('?', 1)[0]
        if path == '/gtbox-update.json':
            with lock:
                counter['manifests'] += 1
                m = counter['manifests']
            log('manifest_request', path=path, client_port=self.client_address[1], manifest_ordinal=m)
            data = open(manifest_path, 'rb').read()
            self.send_response(200)
            self.send_header('Content-Type', 'application/json; charset=utf-8')
            self.send_header('Content-Length', str(len(data)))
            self.send_header('Connection', 'close')
            self.end_headers()
            self.wfile.write(data)
            return
        if path.endswith('.exe'):
            with lock:
                counter['downloads'] += 1
                n = counter['downloads']
            log('download_started', path=path, client_port=self.client_address[1], ordinal=n)
            size = os.path.getsize(payload_path)
            self.send_response(200)
            self.send_header('Content-Type', 'application/octet-stream')
            self.send_header('Content-Length', str(size))
            self.send_header('Connection', 'close')
            self.end_headers()
            sent = 0
            stalled = False
            gate = os.path.join(root, 'release.%d' % n)
            try:
                with open(payload_path, 'rb') as f:
                    while True:
                        b = f.read(16384)
                        if not b:
                            break
                        self.wfile.write(b)
                        self.wfile.flush()
                        sent += len(b)
                        if not stalled and sent >= 16384:
                            stalled = True
                            log('download_stalled', ordinal=n, sent=sent)
                            while not os.path.exists(gate):
                                time.sleep(0.05)
                            log('download_resumed', ordinal=n, sent=sent)
                        time.sleep(0.01)
                log('download_completed_by_server', ordinal=n, sent=sent)
            except (BrokenPipeError, ConnectionResetError, ConnectionAbortedError, OSError) as e:
                log('download_aborted', ordinal=n, sent=sent, error=type(e).__name__)
            return
        log('not_found', path=path)
        self.send_response(404)
        self.send_header('Content-Length', '0')
        self.send_header('Connection', 'close')
        self.end_headers()

class Server(ThreadingHTTPServer):
    daemon_threads = True
    allow_reuse_address = True

Server(('127.0.0.1', port), Handler).serve_forever()
'@

function Start-SlowServer {
    param($Scn, [string]$Version)
    $serverDir = $Scn.ServerDir
    foreach ($d in @($serverDir, $Scn.EvidenceDir, $Scn.SnapshotsDir)) { [void](New-Item -ItemType Directory -Path $d -Force) }
    $serverPy = Join-Path $serverDir 'slow-server.py'
    Write-Utf8File -Path $serverPy -Text $script:ServerPy
    $port = Get-FreeTcpPort
    $payload = Join-Path $serverDir 'payload.bin'
    if (-not (Test-Path -LiteralPath $payload)) {
        $bytes = New-Object byte[] (2MB)
        (New-Object System.Random 20261218).NextBytes($bytes)
        [IO.File]::WriteAllBytes($payload, $bytes)
    }
    $sha = (Get-FileHash -LiteralPath $payload -Algorithm SHA256).Hash.ToLowerInvariant()
    $size = (Get-Item -LiteralPath $payload).Length
    $fileName = "GTBox-$Version-Setup.exe"
    $manifest = [ordered]@{
        version        = $Version
        url            = "http://127.0.0.1:$port/$fileName"
        sha256         = $sha
        size           = $size
        notes          = 'update-dual-e2e 本地慢速更新源测试数据（不是真实安装包，不会执行安装）'
        page           = ''
        portableUrl    = ''
        portableSha256 = ''
        portableSize   = 0
    }
    Write-Utf8File -Path (Join-Path $serverDir 'gtbox-update.json') -Text ($manifest | ConvertTo-Json -Depth 6)
    $python = (Get-Command python.exe -ErrorAction Stop).Source
    $stdout = Join-Path $serverDir 'http.stdout.log'
    $stderr = Join-Path $serverDir 'http.stderr.log'
    $proc = Start-Process -FilePath $python -ArgumentList @('-u', "`"$serverPy`"", "`"$serverDir`"", "$port") -PassThru -WindowStyle Hidden -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    $ready = $false
    for ($i = 0; $i -lt 60; $i++) {
        if ($proc.HasExited) { break }
        try {
            $client = New-Object System.Net.Sockets.TcpClient
            $client.Connect('127.0.0.1', $port)
            $client.Close()
            $ready = $true
            break
        } catch { Start-Sleep -Milliseconds 150 }
    }
    if (-not $ready) {
        try { if (-not $proc.HasExited) { Stop-Process -Id $proc.Id -Force } } catch { }
        throw "本地慢速 HTTP 服务器启动失败（端口 $port），详见 $stderr"
    }
    return [pscustomobject]@{ Process = $proc; Pid = [int]$proc.Id; Port = [int]$port; PayloadFile = $payload; PayloadSha256 = $sha; PayloadSize = $size; FileName = $fileName; FeedUrl = "http://127.0.0.1:$port/gtbox-update.json" }
}
function Stop-SlowServer {
    param($Scn)
    if ($null -eq $Scn -or $null -eq $Scn.Server) { return }
    try { if (-not $Scn.Server.Process.HasExited) { Stop-Process -Id $Scn.Server.Pid -Force -ErrorAction SilentlyContinue } } catch { }
}
function Get-ServerEvents {
    param($Scn)
    $p = Join-Path $Scn.ServerDir 'server.jsonl'
    $t = Read-SharedText -Path $p
    $list = New-Object System.Collections.ArrayList
    foreach ($line in @($t -split "`n")) {
        if (-not $line.Trim()) { continue }
        try { $list.Add(($line | ConvertFrom-Json)) | Out-Null } catch { }
    }
    return @($list.ToArray())
}
function Get-ServerEventsNamed {
    param($Scn, [string]$EventName)
    return @(Get-ServerEvents -Scn $Scn | Where-Object { $_.event -eq $EventName })
}

# ============================================================================
# 隔离实例
# ============================================================================
function Write-InstanceSettings {
    param([string]$DataDir, [string]$FeedUrl, [bool]$AutoCheck)
    $settings = [ordered]@{
        Version = 1; SourceLang = 'ja'; TargetLang = 'zh-CN'; ProviderId = 'mymemory'; Concurrency = 3; RetryCount = 5
        WindowWidth = 1234; WindowHeight = 777; UpdateFeedUrl = $FeedUrl; UpdateAutoCheck = $AutoCheck
        UpdateSkippedVersion = ''; UpdateLastCheck = ''; LastGameId = ''
    }
    Write-Utf8File -Path (Join-Path $DataDir 'settings.json') -Text ($settings | ConvertTo-Json -Depth 5)
}
function New-Instance {
    param($Scn, [string]$DisplayName, [string]$FolderName, [string]$FeedUrl, [bool]$AutoCheck)
    $dir = Join-Path $Scn.Root $FolderName
    foreach ($d in @($dir, (Join-Path $dir 'data'), (Join-Path $dir 'data\logs'))) { [void](New-Item -ItemType Directory -Path $d -Force) }
    $sourceExe = if ($script:AppSourceExe) { $script:AppSourceExe } else { Join-Path $script:AppSourceDir 'GTBox.exe' }
    Copy-Item -LiteralPath $sourceExe -Destination (Join-Path $dir 'GTBox.exe') -Force
    foreach ($f in @('gtbox-cli.exe', 'unins000.exe', 'unins000.dat', 'README.md', 'checksums.txt', '安装说明.txt')) {
        $src = Join-Path $script:AppSourceDir $f
        if (Test-Path -LiteralPath $src) { Copy-Item -LiteralPath $src -Destination (Join-Path $dir $f) -Force }
    }
    Write-InstanceSettings -DataDir (Join-Path $dir 'data') -FeedUrl $FeedUrl -AutoCheck $AutoCheck
    $dataDir = Join-Path $dir 'data'
    return [pscustomobject]@{
        Name = $DisplayName; FolderName = $FolderName; Dir = $dir; Exe = (Join-Path $dir 'GTBox.exe'); DataDir = $dataDir
        UpdatesDir = (Join-Path $dataDir 'updates'); Pid = 0; Proc = $null; Win = $null
        LockPath = $script:GlobalLockPath; PendingPath = (Join-Path $dataDir 'updates\pending.json')
    }
}
function Start-Instance {
    param($Inst)
    Remove-Item Env:\GTBOX_DATA_DIR -ErrorAction SilentlyContinue
    $p = Start-Process -FilePath $Inst.Exe -WorkingDirectory $Inst.Dir -PassThru
    $Inst.Proc = $p
    $Inst.Pid = [int]$p.Id
    $script:RunState.Processes.Add([ordered]@{ time = (Get-Date).ToString('o'); scenario = $script:Scn.Name; instance = $Inst.Name; pid = $Inst.Pid; path = $Inst.Exe; action = 'started' }) | Out-Null
    return $p
}
function Get-AttemptDirs {
    param($Inst)
    $root = Join-Path $Inst.UpdatesDir 'attempts'
    if (-not (Test-Path -LiteralPath $root)) { return @() }
    return @(Get-ChildItem -LiteralPath $root -Directory -ErrorAction SilentlyContinue | ForEach-Object { $_.Name })
}
function Get-AttemptBytes {
    param($Inst)
    $root = Join-Path $Inst.UpdatesDir 'attempts'
    if (-not (Test-Path -LiteralPath $root)) { return [long]0 }
    $files = @(Get-ChildItem -LiteralPath $root -Recurse -File -ErrorAction SilentlyContinue)
    if ($files.Count -eq 0) { return [long]0 }
    $sum = ($files | Measure-Object -Property Length -Sum).Sum
    if ($null -eq $sum) { return [long]0 }
    return [long]$sum
}
function Get-LockState {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return 'missing' }
    try {
        $fs = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
        $fs.Dispose()
        return 'free'
    } catch [System.IO.IOException] {
        return 'busy'
    } catch {
        return ('error:' + $_.Exception.Message)
    }
}
function Get-InstanceStateSnapshot {
    param($Inst)
    $pendingText = ''
    if (Test-Path -LiteralPath $Inst.PendingPath) { try { $pendingText = Read-SharedText -Path $Inst.PendingPath } catch { $pendingText = '<read-failed>' } }
    $lockText = ''
    try { $lockText = Read-SharedText -Path $Inst.LockPath } catch { $lockText = '<held-exclusive>' }
    $alive = $false
    if ($Inst.Pid -gt 0) { $alive = [bool](Get-Process -Id $Inst.Pid -ErrorAction SilentlyContinue) }
    return [ordered]@{
        time         = (Get-Date).ToString('o')
        instance     = $Inst.Name
        dir          = $Inst.Dir
        pid          = $Inst.Pid
        alive        = $alive
        attempts     = @(Get-AttemptDirs $Inst)
        attemptBytes = [long](Get-AttemptBytes $Inst)
        pendingExists = [bool](Test-Path -LiteralPath $Inst.PendingPath)
        pendingText  = $pendingText
        lockState    = (Get-LockState $Inst.LockPath)
        lockText     = $lockText
        updateLockExists = [bool](Test-Path -LiteralPath $Inst.LockPath)
    }
}

# ============================================================================
# UIA：主窗口、更新页、对话框、页面文本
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
                $out.Add((New-Object PSObject -Property @{ Title = $title; Message = $msg; ButtonName = [string]$ok.Current.Name; Element = $ok })) | Out-Null
            } catch { }
        }
    } catch { }
    return $out.ToArray()
}
function Invoke-DialogTick {
    param([int[]]$Pids)
    foreach ($procId in @($Pids)) {
        if ($procId -le 0) { continue }
        if (-not (Get-Process -Id $procId -ErrorAction SilentlyContinue)) { continue }
        foreach ($d in @(Get-UiButtonDialogs -ProcessId $procId)) {
            $sig = "$procId|$($d.Title)|$($d.ButtonName)|$($d.Message)"
            $now = Get-Date
            if ($script:SeenDialogs.ContainsKey($sig) -and ($now - $script:SeenDialogs[$sig]).TotalSeconds -lt 3) { continue }
            $entry = [ordered]@{ time = $now.ToString('o'); pid = $procId; title = [string]$d.Title; message = [string]$d.Message; button = [string]$d.ButtonName; action = 'pending'; error = '' }
            $script:DialogLog.Add($entry) | Out-Null
            try {
                $d.Element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
                $entry['action'] = 'invoked'
                $script:SeenDialogs[$sig] = $now
            } catch {
                $entry['action'] = 'invoke_failed'
                $entry['error'] = [string]$_.Exception.Message
                [void]$script:SeenDialogs.Remove($sig)
            }
        }
    }
}
function Get-MainWindow {
    param([int]$ProcessId, [int]$TimeoutSec = 20)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        try {
            $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $ProcessId)
            $wins = [System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children, $cond)
            foreach ($w in $wins) {
                if ($w.Current.ControlType -eq [System.Windows.Automation.ControlType]::Window -and ([string]$w.Current.Name) -eq 'GTBox — 游戏翻译工作台') { return $w }
            }
        } catch { }
        Start-Sleep -Milliseconds 250
    }
    return $null
}
function Select-UpdatePage {
    param($Win)
    if ($null -eq $Win) { return $false }
    try {
        $items = $Win.FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)))
        foreach ($li in $items) {
            $txts = $li.FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)))
            $names = @($txts | ForEach-Object { [string]$_.Current.Name })
            if ($names -contains '更新与关于') {
                $li.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
                Start-Sleep -Milliseconds 500
                return $true
            }
        }
    } catch { }
    return $false
}
function Get-UiTexts {
    param($Win)
    if ($null -eq $Win) { return @() }
    try {
        $texts = $Win.FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)))
        return @($texts | ForEach-Object { [string]$_.Current.Name })
    } catch { return @() }
}
function Get-UiButton {
    param($Win, [string]$Name)
    if ($null -eq $Win) { return $null }
    try {
        $btns = $Win.FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)))
        foreach ($b in $btns) {
            if (([string]$b.Current.Name) -eq $Name) { return $b }
        }
    } catch { }
    return $null
}
function Invoke-UiButtonByName {
    param($Win, [string]$Name)
    $b = Get-UiButton -Win $Win -Name $Name
    if ($null -eq $b) { return [pscustomobject]@{ ok = $false; enabled = $false; detail = "按钮不存在: $Name" } }
    $enabled = [bool]$b.Current.IsEnabled
    try {
        $b.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        return [pscustomobject]@{ ok = $true; enabled = $enabled; detail = "Invoke 成功: $Name (enabled=$enabled)" }
    } catch {
        return [pscustomobject]@{ ok = $false; enabled = $enabled; detail = "Invoke 失败: $Name ($($_.Exception.Message))" }
    }
}
function Save-UiSnapshot {
    param($Scn, [string]$Label, $Inst)
    $texts = @()
    if ($Inst -and $Inst.Win) { $texts = @(Get-UiTexts -Win $Inst.Win) }
    $obj = [ordered]@{ time = (Get-Date).ToString('o'); label = $Label; instance = $(if ($Inst) { $Inst.Name } else { '' }); pid = $(if ($Inst) { $Inst.Pid } else { 0 }); texts = @($texts) }
    $file = Join-Path $Scn.SnapshotsDir ("ui-{0}-{1}.json" -f (Get-Date -Format 'HHmmssfff'), $Label)
    Save-JsonFile -Path $file -Object $obj
    return $obj
}
function Wait-For {
    param([scriptblock]$Condition, [double]$TimeoutSec = 15, [int[]]$DialogPids = @(), [int]$PollMs = 120)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ($true) {
        if ($DialogPids.Count -gt 0) { Invoke-DialogTick -Pids $DialogPids }
        try { if (& $Condition) { return $true } } catch { }
        if ((Get-Date) -ge $deadline) { return $false }
        Start-Sleep -Milliseconds $PollMs
    }
}
function Wait-ForDialogs {
    param([double]$Seconds, [int[]]$DialogPids = @())
    $end = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $end) {
        if ($DialogPids.Count -gt 0) { Invoke-DialogTick -Pids $DialogPids }
        Start-Sleep -Milliseconds 120
    }
    if ($DialogPids.Count -gt 0) { Invoke-DialogTick -Pids $DialogPids }
}
function Get-DialogByPid {
    param([int]$ProcessId, [string]$MessageRegex = '', [string]$Action = '')
    return @($script:DialogLog | Where-Object {
        ($_.pid -eq $ProcessId) -and (-not $MessageRegex -or ([string]$_.message -match $MessageRegex)) -and (-not $Action -or ([string]$_.action -eq $Action))
    })
}

# ============================================================================
# 运行状态 / 清理
# ============================================================================
function Save-ScenarioEvidence {
    param($Scn, $Checks, [string]$Status, [string]$Notes, $Sw, [string]$ErrorText = '')
    [void](New-Item -ItemType Directory -Path $Scn.EvidenceDir -Force)
    Save-JsonFile -Path (Join-Path $Scn.EvidenceDir 'dialogs.json') -Object @($script:DialogLog)
    Save-JsonFile -Path (Join-Path $Scn.EvidenceDir 'checks.json') -Object @($Checks)
    Save-JsonFile -Path (Join-Path $Scn.EvidenceDir 'process-log.json') -Object @($script:RunState.Processes)
    foreach ($it in @($Scn.Instances)) {
        if ($null -eq $it) { continue }
        Save-JsonFile -Path (Join-Path $Scn.EvidenceDir ("state-instance-{0}.json" -f $it.FolderName)) -Object (Get-InstanceStateSnapshot -Inst $it)
        $logsDir = Join-Path $it.DataDir 'logs'
        if (Test-Path -LiteralPath $logsDir) {
            $dest = Join-Path $Scn.EvidenceDir ("logs-{0}" -f $it.FolderName)
            [void](New-Item -ItemType Directory -Path $dest -Force)
            foreach ($f in @(Get-ChildItem -LiteralPath $logsDir -File -ErrorAction SilentlyContinue)) { try { Copy-Item -LiteralPath $f.FullName -Destination (Join-Path $dest $f.Name) -Force } catch { } }
        }
    }
    $result = [ordered]@{
        name = $Scn.Name; title = $Scn.Title; status = $Status; durationSec = (Get-ElapsedSec -Stopwatch $Sw)
        checks = @($Checks); notes = $Notes; error = $ErrorText; evidenceDir = $Scn.EvidenceDir
        serverPid = $(if ($Scn.Server) { $Scn.Server.Pid } else { 0 }); serverPort = $(if ($Scn.Server) { $Scn.Server.Port } else { 0 })
        serverErrorLog = $(if ($Scn.Server) { (Read-SharedText -Path (Join-Path $Scn.ServerDir 'http.stderr.log')) } else { '' })
    }
    Save-JsonFile -Path (Join-Path $Scn.Root 'result.json') -Object $result
    return $result
}
function Stop-ScenarioProcesses {
    param($Scn)
    if ($null -eq $Scn) { return }
    $all = New-Object System.Collections.ArrayList
    foreach ($it in @($Scn.Instances)) { if ($it -and $it.Pid -gt 0) { [void]$all.Add($it.Pid) } }
    if ($Scn.Server) { [void]$all.Add($Scn.Server.Pid) }
    foreach ($procId in @($all)) {
        try { $p = Get-Process -Id $procId -ErrorAction SilentlyContinue; if ($p -and -not $p.HasExited) { Stop-Process -Id $procId -Force -ErrorAction SilentlyContinue } } catch { }
    }
    # 兜底：只杀可执行路径/命令行指向本场景目录的 GTBox/wscript/cmd/Setup（含自启重启进程）
    $prefix = [IO.Path]::GetFullPath($Scn.Root).TrimEnd('\') + '\'
    try {
        foreach ($p in @(Get-CimInstance Win32_Process -ErrorAction SilentlyContinue)) {
            $n = [string]$p.Name
            if ($n -notmatch '^(GTBox\.exe|wscript\.exe|cmd\.exe|GTBox-[0-9\.]+-Setup\.exe)$') { continue }
            $exe = [string]$p.ExecutablePath
            $cmd = [string]$p.CommandLine
            if (($exe -and $exe.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) -or ($cmd -and $cmd.IndexOf($prefix, [StringComparison]::OrdinalIgnoreCase) -ge 0)) {
                Stop-Process -Id ([int]$p.ProcessId) -Force -ErrorAction SilentlyContinue
            }
        }
    } catch { }
    try { if ($Scn.Server -and -not $Scn.Server.Process.HasExited) { Stop-Process -Id $Scn.Server.Pid -Force -ErrorAction SilentlyContinue } } catch { }
}
function New-ScenarioEnv {
    param([string]$Name, [string]$Title, [string]$Version, [bool]$CreateServer = $true)
    $root = Join-Path $script:RunDir $Name
    $scn = [pscustomobject]@{
        Name = $Name; Title = $Title; Root = $root; ServerDir = (Join-Path $root 'server'); EvidenceDir = (Join-Path $root 'evidence')
        SnapshotsDir = (Join-Path $root 'snapshots'); Server = $null; Instances = @(); Version = $Version
    }
    foreach ($d in @($root, $scn.ServerDir, $scn.EvidenceDir, $scn.SnapshotsDir)) { [void](New-Item -ItemType Directory -Path $d -Force) }
    if ($CreateServer) { $scn.Server = Start-SlowServer -Scn $scn -Version $Version }
    return $scn
}
function Complete-Scenario {
    param($Scn, $Checks, [string]$Notes, $Sw, [string]$ErrorText = '')
    $bad = @($Checks | Where-Object { $_.ok -ne $true })
    $status = if ($ErrorText -or $bad.Count -gt 0) { 'FAIL' } else { 'PASS' }
    if ($ErrorText) { Add-Check $Checks '场景执行未抛异常' $false $ErrorText }
    $res = Save-ScenarioEvidence -Scn $Scn -Checks $Checks -Status $status -Notes $Notes -Sw $Sw -ErrorText $ErrorText
    Write-Host ("[{0}] {1} ({2}s) - {3}" -f $status, $Scn.Name, $res.durationSec, $Scn.Title)
    foreach ($c in @($Checks)) { Write-Host ("   {0} {1} :: {2}" -f $(if ($c.ok) { 'PASS' } else { 'FAIL' }), $c.name, $c.detail) }
    return $res
}

# ============================================================================
# 场景 A：双实例同时更新（锁被占用 → 取消后可重新发起）
# ============================================================================
function Invoke-ScenarioA {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $checks = New-Object System.Collections.ArrayList
    $script:DialogLog = New-Object System.Collections.ArrayList
    $script:SeenDialogs = @{}
    $scn = New-ScenarioEnv -Name 'A_same_data_dual_process' -Title '同一安装/同一 data 的双进程同时更新：update.lock 互斥、第二进程提示等待且不干扰第一进程；第一进程取消后可重新发起' -Version $script:TargetVersion
    $script:Scn = $scn
    $i1 = New-Instance -Scn $scn -DisplayName '实例1' -FolderName '实例一' -FeedUrl $scn.Server.FeedUrl -AutoCheck $true
    # 第二个进程从同一安装目录/同一 data 启动（模拟重复启动同一份 GTBox）；独立 data 副本的互斥缺口见场景 D。
    $i2 = [pscustomobject]@{ Name = '实例2(同data第二进程)'; FolderName = '实例一'; Dir = $i1.Dir; Exe = $i1.Exe; DataDir = $i1.DataDir; UpdatesDir = $i1.UpdatesDir; Pid = 0; Proc = $null; Win = $null; LockPath = $i1.LockPath; PendingPath = $i1.PendingPath }
    $scn.Instances = @($i1, $i2)
    $notes = ''
    $err = ''
    try {
        [void](Start-Instance $i1)
        $i1.Win = Get-MainWindow -ProcessId $i1.Pid -TimeoutSec 20
        $got1 = Wait-For -Condition { (@(Get-AttemptDirs $script:Scn.Instances[0]).Count -eq 1) -and (@(Get-ServerEventsNamed $script:Scn 'download_started').Count -eq 1) } -TimeoutSec 30 -DialogPids @($i1.Pid)
        $stalled1 = Wait-For -Condition { @(Get-ServerEventsNamed $script:Scn 'download_stalled' | Where-Object { $_.ordinal -eq 1 }).Count -gt 0 } -TimeoutSec 12 -DialogPids @($i1.Pid)
        Add-Check $checks '慢速 HTTP 源已发送首块并暂停（实例1处于下载持锁期）' $stalled1 ("download_stalled(ordinal=1)=" + $stalled1)
        Add-Check $checks '实例1自动检查→确认框点确定→进入下载并创建自己的 attempts\ 与 .part' ($got1 -and $stalled1) ("attemptDirs=[{0}] attemptBytes={1}" -f ((Get-AttemptDirs $i1) -join ','), (Get-AttemptBytes $i1))
        [void](Wait-For -Condition { (Get-AttemptBytes $script:Scn.Instances[0]) -gt 0 } -TimeoutSec 5 -DialogPids @($i1.Pid))
        $m1 = Get-DialogByPid -ProcessId $i1.Pid -MessageRegex '发现新版本' -Action 'invoked'
        Add-Check $checks '实例1出现并确认“发现新版本”对话框（UIA 文本）' ($m1.Count -gt 0) $(if ($m1.Count -gt 0) { (([string]$m1[0].message -split "`n")[0]) } else { '' })
        $before = Get-InstanceStateSnapshot -Inst $i1
        [void](Select-UpdatePage -Win $i1.Win)
        Save-JsonFile -Path (Join-Path $scn.EvidenceDir 'state-A1-instance1-downloading.json') -Object $before
        Save-UiSnapshot -Scn $scn -Label 'A1-实例1下载中' -Inst $i1 | Out-Null
        Add-Check $checks '实例1持锁期间 update.lock 处于 busy（独占打开失败）且本机文件存在' (($before.lockState -eq 'busy') -and $before.updateLockExists) ("lockState={0} exists={1} attempts=[{2}] bytes={3}" -f $before.lockState, $before.updateLockExists, ($before.attempts -join ','), $before.attemptBytes)

        [void](Start-Instance $i2)
        $i2.Win = Get-MainWindow -ProcessId $i2.Pid -TimeoutSec 20
        # 等实例2自己的 3 秒自动检查定时器触发；期间只点击实例2以外的对话框观察
        Wait-ForDialogs -Seconds 6 -DialogPids @($i1.Pid, $i2.Pid)
        $d2auto = @(Get-DialogByPid -ProcessId $i2.Pid)
        Add-Check $checks '实例2自动检查遇到 update.lock 静默跳过：无任何对话框' ($d2auto.Count -eq 0) ("实例2对话框数=" + $d2auto.Count)
        $manifestAfterAuto = @(Get-ServerEventsNamed $scn 'manifest_request').Count
        Add-Check $checks '实例2自动检查被提前拦截：更新源只收到实例1的1次清单请求（无实例2请求/无第二下载）' ($manifestAfterAuto -eq 1) ("manifest_request总数=" + $manifestAfterAuto)
        $s2auto = Get-InstanceStateSnapshot -Inst $i2
        Add-Check $checks '实例2自动检查后没有创建新的 attempt/pending（共享 attempts 仍只有实例1那1个目录）' (($s2auto.attempts.Count -eq 1) -and (-not $s2auto.pendingExists)) ("attempts=[{0}] pending={1}" -f ($s2auto.attempts -join ','), $s2auto.pendingExists)

        $sel2 = Select-UpdatePage -Win $i2.Win
        Save-UiSnapshot -Scn $scn -Label 'A2-实例2手动检查前' -Inst $i2 | Out-Null
        $inv = Invoke-UiButtonByName -Win $i2.Win -Name '检查更新'
        Add-Check $checks '实例2切换到“更新与关于”并点击“检查更新”' ($sel2 -and $inv.ok) $inv.detail
        $busy2 = Wait-For -Condition { @(Get-DialogByPid -ProcessId $script:Scn.Instances[1].Pid -MessageRegex '另一个 GTBox 进程正在更新，请稍候' -Action 'invoked').Count -gt 0 } -TimeoutSec 12 -DialogPids @($i1.Pid, $i2.Pid)
        $busyMsg = @(Get-DialogByPid -ProcessId $i2.Pid -MessageRegex '另一个 GTBox 进程正在更新，请稍候')
        Add-Check $checks '实例2手动检查收到 update.lock 占用提示“另一个 GTBox 进程正在更新，请稍候”' $busy2 $(if ($busyMsg.Count -gt 0) { [string]$busyMsg[0].message } else { '未出现占用提示对话框' })
        Save-UiSnapshot -Scn $scn -Label 'A2-实例2手动检查后-等待提示' -Inst $i2 | Out-Null

        Wait-ForDialogs -Seconds 1.5 -DialogPids @($i1.Pid, $i2.Pid)
        $after2 = Get-InstanceStateSnapshot -Inst $i1
        $s2after = Get-InstanceStateSnapshot -Inst $i2
        $ev = @(Get-ServerEvents -Scn $scn)
        $manifestNow = @($ev | Where-Object { $_.event -eq 'manifest_request' }).Count
        $downloadsNow = @($ev | Where-Object { $_.event -eq 'download_started' }).Count
        Add-Check $checks '实例2手动检查被拒绝且没有请求清单/开始第二个下载' (($manifestNow -eq 1) -and ($downloadsNow -eq 1)) ("manifest_request={0} download_started={1}" -f $manifestNow, $downloadsNow)
        Add-Check $checks '实例2被拒后仍无新 attempt/pending（attempts 仍只有实例1的1个目录，也没有启动第二个下载/安装器）' (($s2after.attempts.Count -eq 1) -and ($s2after.attempts -join ',') -eq ($before.attempts -join ',') -and (-not $s2after.pendingExists) -and (@(Get-ServerEventsNamed $scn 'download_started').Count -eq 1)) ("attempts=[{0}] pending={1}" -f ($s2after.attempts -join ','), $s2after.pendingExists)
        $stillStalled1 = (@(Get-ServerEventsNamed $scn 'download_resumed' | Where-Object { $_.ordinal -eq 1 }).Count -eq 0)
        Add-Check $checks '实例1进程仍存活、下载仍在门闩上（未 resumed），自身 attempt 仍在且 .part 未被截断/清空或缩小' (($after2.alive -eq $true) -and ($after2.attemptBytes -ge $before.attemptBytes) -and ($after2.attempts.Count -eq 1) -and ($after2.attempts -join ',') -eq ($before.attempts -join ',') -and $stillStalled1) ("实例1 alive={0} bytes前={1} bytes后={2} attempts=[{3}] 服务端resumed(1)? {4}" -f $after2.alive, $before.attemptBytes, $after2.attemptBytes, ($after2.attempts -join ','), (-not $stillStalled1))
        Save-JsonFile -Path (Join-Path $scn.EvidenceDir 'state-A2-after-busy-instance1.json') -Object $after2
        Save-JsonFile -Path (Join-Path $scn.EvidenceDir 'state-A2-after-busy-instance2.json') -Object $s2after
        Save-UiSnapshot -Scn $scn -Label 'A2-实例1下载中（被拒绝后）' -Inst $i1 | Out-Null

        # 取消实例1
        $invCancel1 = Invoke-UiButtonByName -Win $i1.Win -Name '取消下载'
        $cancel1 = Wait-For -Condition { (@(Get-UiTexts -Win $script:Scn.Instances[0].Win) -contains '已取消下载更新') -and (@(Get-AttemptDirs $script:Scn.Instances[0]).Count -eq 0) } -TimeoutSec 15 -DialogPids @($i1.Pid, $i2.Pid)
        Add-Check $checks '实例1点击“取消下载”：状态文本=已取消下载更新，且自身 attempt 已清理' ($invCancel1.ok -and $cancel1) ("{0}; cancelled={1}" -f $invCancel1.detail, $cancel1)
        Write-Utf8File -Path (Join-Path $scn.ServerDir 'release.1') -Text 'release'
        $lockFree = Wait-For -Condition { (Get-LockState $script:Scn.Instances[0].LockPath) -eq 'free' } -TimeoutSec 8 -DialogPids @($i1.Pid, $i2.Pid)
        $lock1Text = Read-SharedText -Path $i1.LockPath
        Add-Check $checks '实例1取消后 update.lock 句柄由 OS 释放（独占探测=free），锁文件保留并记录实例1 PID' ($lockFree -and ($lock1Text -match "pid=$($i1.Pid);")) ("lockState=free? $lockFree; lockText=" + ($lock1Text -replace "`r?`n", ' '))
        Save-UiSnapshot -Scn $scn -Label 'A3-实例1取消后' -Inst $i1 | Out-Null

        # 实例2再次手动检查
        $inv3 = Invoke-UiButtonByName -Win $i2.Win -Name '检查更新'
        $confirm2 = Wait-For -Condition { @(Get-DialogByPid -ProcessId $script:Scn.Instances[1].Pid -MessageRegex ('发现新版本 ' + [regex]::Escape($script:TargetVersion)) -Action 'invoked').Count -gt 0 } -TimeoutSec 12 -DialogPids @($i1.Pid, $i2.Pid)
        $cfmMsg = @(Get-DialogByPid -ProcessId $i2.Pid -MessageRegex '发现新版本')
        Add-Check $checks '实例1取消后，实例2再次点“检查更新”不再提示等待，而是弹出并确认“发现新版本”' ($inv3.ok -and $confirm2) $(if ($cfmMsg.Count -gt 0) { (([string]$cfmMsg[0].message -split "`n")[0]) } else { $inv3.detail })
        $got2 = Wait-For -Condition { (@(Get-ServerEventsNamed $script:Scn 'download_started' | Where-Object { $_.ordinal -eq 2 }).Count -gt 0) -and (@(Get-AttemptDirs $script:Scn.Instances[1]).Count -gt 0) -and ((Get-AttemptBytes $script:Scn.Instances[1]) -gt 0) } -TimeoutSec 15 -DialogPids @($i1.Pid, $i2.Pid)
        $s2dl = Get-InstanceStateSnapshot -Inst $i2
        Add-Check $checks '实例2随后取得锁并开始自己的下载：HTTP 第2次 download_started 且实例2出现独立 attempt/.part' $got2 ("download_started total=" + @(Get-ServerEventsNamed $scn 'download_started').Count + "; 实例2 attempts=[" + ($s2dl.attempts -join ',') + "] bytes=" + $s2dl.attemptBytes + "; lockState=" + $s2dl.lockState)
        $stalled2 = Wait-For -Condition { @(Get-ServerEventsNamed $script:Scn 'download_stalled' | Where-Object { $_.ordinal -eq 2 }).Count -gt 0 } -TimeoutSec 8 -DialogPids @($i1.Pid, $i2.Pid)
        Add-Check $checks '实例2下载到达慢速门闩（ordinal=2）' $stalled2 ''
        Save-UiSnapshot -Scn $scn -Label 'A4-实例2重新发起下载中' -Inst $i2 | Out-Null
        Save-JsonFile -Path (Join-Path $scn.EvidenceDir 'state-A4-instance2-downloading.json') -Object $s2dl

        $invCancel2 = Invoke-UiButtonByName -Win $i2.Win -Name '取消下载'
        $cancel2 = Wait-For -Condition { (@(Get-UiTexts -Win $script:Scn.Instances[1].Win) -contains '已取消下载更新') -and (@(Get-AttemptDirs $script:Scn.Instances[1]).Count -eq 0) } -TimeoutSec 15 -DialogPids @($i1.Pid, $i2.Pid)
        Add-Check $checks '实例2取消下载：状态=已取消下载更新，attempt 已清理' ($invCancel2.ok -and $cancel2) ("{0}; cancelled={1}" -f $invCancel2.detail, $cancel2)
        Write-Utf8File -Path (Join-Path $scn.ServerDir 'release.2') -Text 'release'
        $lockFree2 = Wait-For -Condition { (Get-LockState $script:Scn.Instances[1].LockPath) -eq 'free' } -TimeoutSec 8 -DialogPids @($i1.Pid, $i2.Pid)
        $lock2Text = Read-SharedText -Path $i2.LockPath
        Add-Check $checks '实例2取消后锁再次释放，update.lock 内容记录实例2 PID（锁文件按设计保留）' ($lockFree2 -and ($lock2Text -match "pid=$($i2.Pid);")) ("lockState=free? $lockFree2; lockText=" + ($lock2Text -replace "`r?`n", ' '))
        Save-UiSnapshot -Scn $scn -Label 'A5-实例2取消后' -Inst $i2 | Out-Null
        $notes = '同一安装/同一 data 的双进程：实例1持锁下载时实例2自动检查静默跳过、手动检查收到 update.lock 占用提示；实例2无新 attempt/pending/清单请求，实例1 .part 未被干扰；取消实例1后实例2可重新检查、确认并开始自己的下载。未运行安装器（均在下载阶段取消）。注意：此互斥只在两进程共享同一 data 目录时成立；独立 data 的两个副本见场景 D（不互斥）。'
    } catch {
        $err = "$($_.Exception.Message) @ $($_.InvocationInfo.ScriptLineNumber)"
    } finally {
        foreach ($g in @('release.1', 'release.2')) { try { Write-Utf8File -Path (Join-Path $scn.ServerDir $g) -Text 'release' } catch { } }
        Wait-ForDialogs -Seconds 0.3 -DialogPids @($i1.Pid, $i2.Pid)
        Stop-ScenarioProcesses -Scn $scn
        Start-Sleep -Milliseconds 600
    }
    return Complete-Scenario -Scn $scn -Checks $checks -Notes $notes -Sw $sw -ErrorText $err
}

# ============================================================================
# 场景 B：持锁进程被杀 → OS 释放锁 → 实例2可拿到锁开始下载
# ============================================================================
function Invoke-ScenarioB {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $checks = New-Object System.Collections.ArrayList
    $script:DialogLog = New-Object System.Collections.ArrayList
    $script:SeenDialogs = @{}
    $scn = New-ScenarioEnv -Name 'B_same_data_lock_holder_killed' -Title '同一安装/同一 data 的持锁进程被杀：update.lock 文件保留但 OS 释放独占句柄，第二进程可重新取得锁并下载' -Version $script:TargetVersion
    $script:Scn = $scn
    $i1 = New-Instance -Scn $scn -DisplayName '实例1' -FolderName '实例一' -FeedUrl $scn.Server.FeedUrl -AutoCheck $true
    # 第二进程从同一安装目录/同一 data 启动，确保与实例1竞争同一把 update.lock。
    $i2 = [pscustomobject]@{ Name = '实例2(同data第二进程)'; FolderName = '实例一'; Dir = $i1.Dir; Exe = $i1.Exe; DataDir = $i1.DataDir; UpdatesDir = $i1.UpdatesDir; Pid = 0; Proc = $null; Win = $null; LockPath = $i1.LockPath; PendingPath = $i1.PendingPath }
    $scn.Instances = @($i1, $i2)
    $notes = ''
    $err = ''
    try {
        [void](Start-Instance $i1)
        $i1.Win = Get-MainWindow -ProcessId $i1.Pid -TimeoutSec 20
        $got1 = Wait-For -Condition { (@(Get-AttemptDirs $script:Scn.Instances[0]).Count -eq 1) -and (@(Get-ServerEventsNamed $script:Scn 'download_started' | Where-Object { $_.ordinal -eq 1 }).Count -eq 1) } -TimeoutSec 30 -DialogPids @($i1.Pid)
        $stalled1 = Wait-For -Condition { @(Get-ServerEventsNamed $script:Scn 'download_stalled' | Where-Object { $_.ordinal -eq 1 }).Count -gt 0 } -TimeoutSec 12 -DialogPids @($i1.Pid)
        [void](Wait-For -Condition { (Get-AttemptBytes $script:Scn.Instances[0]) -gt 0 } -TimeoutSec 6 -DialogPids @($i1.Pid))
        Add-Check $checks '实例1自动检查→确认→进入下载并持有 update.lock（HTTP 首块后暂停）' ($got1 -and $stalled1) ("attemptDirs=[{0}] bytes={1} stalled={2}" -f ((Get-AttemptDirs $i1) -join ','), (Get-AttemptBytes $i1), $stalled1)
        $before = Get-InstanceStateSnapshot -Inst $i1
        Save-JsonFile -Path (Join-Path $scn.EvidenceDir 'state-B1-instance1-downloading.json') -Object $before
        Add-Check $checks '强杀前 update.lock 为 busy、pending.json 尚未生成（下载阶段只持锁）' (($before.lockState -eq 'busy') -and (-not $before.pendingExists)) ("lockState={0} pendingExists={1}" -f $before.lockState, $before.pendingExists)

        # 强杀实例1（模拟崩溃，不经过取消/正常收尾）
        $killPid = $i1.Pid
        Stop-Process -Id $killPid -Force -ErrorAction Stop
        $killed = Wait-For -Condition { -not (Get-Process -Id $killPid -ErrorAction SilentlyContinue) } -TimeoutSec 10
        Add-Check $checks '实例1在下载持锁期间被 Stop-Process -Force 强制结束（进程已不存在）' $killed ("killedPid=$killPid")
        $released = Wait-For -Condition { ((Test-Path -LiteralPath $script:Scn.Instances[0].LockPath) -and ((Get-LockState $script:Scn.Instances[0].LockPath) -eq 'free')) } -TimeoutSec 10
        $oldLockText = ''
        try { $oldLockText = Read-SharedText -Path $i1.LockPath } catch { $oldLockText = '<read-failed>' }
        Add-Check $checks '强杀后 update.lock 文件仍在（按设计不删除），但独占打开成功=OS 已自动释放死锁' ($released -and ($oldLockText -match "pid=$killPid;")) ("released(free)=$released; lockText=" + ($oldLockText -replace "`r?`n", ' '))
        $orphans1 = @(Get-AttemptDirs $i1)
        $orphanBytes1 = Get-AttemptBytes $i1
        Save-JsonFile -Path (Join-Path $scn.EvidenceDir 'state-B2-after-kill-instance1.json') -Object (Get-InstanceStateSnapshot -Inst $i1)

        # 实例1已死亡：把共享 data 的设置改为关闭自动检查，便于精确验证实例2手动点击
        Write-InstanceSettings -DataDir $i1.DataDir -FeedUrl $scn.Server.FeedUrl -AutoCheck $false
        # 启动实例2（同一安装目录/同一 data）
        [void](Start-Instance $i2)
        $i2.Win = Get-MainWindow -ProcessId $i2.Pid -TimeoutSec 20
        $sel = Select-UpdatePage -Win $i2.Win
        Save-UiSnapshot -Scn $scn -Label 'B3-实例2检查前' -Inst $i2 | Out-Null
        $inv = Invoke-UiButtonByName -Win $i2.Win -Name '检查更新'
        $confirm2 = Wait-For -Condition { @(Get-DialogByPid -ProcessId $script:Scn.Instances[1].Pid -MessageRegex ('发现新版本 ' + [regex]::Escape($script:TargetVersion)) -Action 'invoked').Count -gt 0 } -TimeoutSec 15 -DialogPids @($i2.Pid)
        $cfm = @(Get-DialogByPid -ProcessId $i2.Pid -MessageRegex '发现新版本')
        Add-Check $checks '实例2手动点“检查更新”未被“另一个 GTBox 进程正在更新”拦住，正常弹出并确认“发现新版本”' ($sel -and $inv.ok -and $confirm2) $(if ($cfm.Count -gt 0) { (([string]$cfm[0].message -split "`n")[0]) } else { $inv.detail })
        $noBusy2 = @(Get-DialogByPid -ProcessId $i2.Pid -MessageRegex '另一个 GTBox 进程正在更新').Count -eq 0
        Add-Check $checks '崩溃后实例2没有收到任何 update.lock 占用提示' $noBusy2 ("实例2占用提示数=" + @(Get-DialogByPid -ProcessId $i2.Pid -MessageRegex '另一个 GTBox 进程正在更新').Count)
        $got2 = Wait-For -Condition { (@(Get-ServerEventsNamed $script:Scn 'download_started' | Where-Object { $_.ordinal -eq 2 }).Count -gt 0) -and (@(Get-AttemptDirs $script:Scn.Instances[1]).Count -eq 2) -and ((Get-AttemptBytes $script:Scn.Instances[1]) -gt 0) } -TimeoutSec 15 -DialogPids @($i2.Pid)
        $stalled2 = Wait-For -Condition { @(Get-ServerEventsNamed $script:Scn 'download_stalled' | Where-Object { $_.ordinal -eq 2 }).Count -gt 0 } -TimeoutSec 10 -DialogPids @($i2.Pid)
        $s2dl = Get-InstanceStateSnapshot -Inst $i2
        $newAttempts2 = @($s2dl.attempts | Where-Object { $orphans1 -notcontains $_ })
        Add-Check $checks '实例2重新拿到锁并开始自己的下载（HTTP 第2次下载、在共享 attempts 下新建独立 attempt/.part、lock=busy）' ($got2 -and $stalled2 -and ($s2dl.lockState -eq 'busy') -and ($newAttempts2.Count -eq 1) -and ($s2dl.attemptBytes -gt 0)) ("download_started total=" + @(Get-ServerEventsNamed $scn 'download_started').Count + "; 原有attempt=[" + ($orphans1 -join ',') + "] 新attempt=[" + ($newAttempts2 -join ',') + "] bytes=" + $s2dl.attemptBytes + "; lockState=" + $s2dl.lockState)
        Save-UiSnapshot -Scn $scn -Label 'B4-实例2崩溃恢复后下载中' -Inst $i2 | Out-Null
        Save-JsonFile -Path (Join-Path $scn.EvidenceDir 'state-B4-instance2-downloading.json') -Object $s2dl
        Add-Check $checks '实例1被强杀遗留的孤儿 attempt 未被实例2复用或提前误删（仍在原目录，结束后由测试清理）' (($orphans1.Count -eq 1) -and (@($s2dl.attempts) -contains $orphans1[0]) -and ($newAttempts2.Count -eq 1)) ("实例1孤儿attempt=[" + ($orphans1 -join ',') + "] bytes=$orphanBytes1; 共享 attempts 现存=[" + ($s2dl.attempts -join ',') + "]")

        $invCancel2 = Invoke-UiButtonByName -Win $i2.Win -Name '取消下载'
        $cancel2 = Wait-For -Condition { (@(Get-UiTexts -Win $script:Scn.Instances[1].Win) -contains '已取消下载更新') -and (@(Get-AttemptDirs $script:Scn.Instances[1]).Count -eq $orphans1.Count) -and (@(Get-AttemptDirs $script:Scn.Instances[1]) -contains $orphans1[0]) } -TimeoutSec 15 -DialogPids @($i2.Pid)
        $lockFree2 = Wait-For -Condition { (Get-LockState $script:Scn.Instances[1].LockPath) -eq 'free' } -TimeoutSec 8
        $lock2Text = ''
        try { $lock2Text = Read-SharedText -Path $i2.LockPath } catch { $lock2Text = '<read-failed>' }
        Add-Check $checks '实例2取消后锁释放、自身 attempt 被清理而实例1孤儿 attempt 保留，update.lock 内容已改写为实例2 PID（证明实例2确实取得过锁）' ($invCancel2.ok -and $cancel2 -and $lockFree2 -and ($lock2Text -match "pid=$($i2.Pid);")) ("cancelled=$cancel2; lockFree=$lockFree2; lockText=" + ($lock2Text -replace "`r?`n", ' ') + "; 剩余attempts=[" + ((Get-AttemptDirs $i1) -join ',') + "]")
        Save-UiSnapshot -Scn $scn -Label 'B5-实例2取消后' -Inst $i2 | Out-Null
        Write-Utf8File -Path (Join-Path $scn.ServerDir 'release.1') -Text 'release'
        Write-Utf8File -Path (Join-Path $scn.ServerDir 'release.2') -Text 'release'
        $notes = '同一安装/同一 data：实例1下载持锁时被强杀，update.lock 文件保留但 OS 释放独占句柄；实例2未被占用提示拦截，正常确认并开始自己的下载（共享 attempts 下新建独立 attempt，不覆盖实例1孤儿）。测试结束后清理强杀遗留的孤儿 attempt，update.lock 按设计保留。'
    } catch {
        $err = "$($_.Exception.Message) @ $($_.InvocationInfo.ScriptLineNumber)"
    } finally {
        foreach ($g in @('release.1', 'release.2')) { try { Write-Utf8File -Path (Join-Path $scn.ServerDir $g) -Text 'release' } catch { } }
        Wait-ForDialogs -Seconds 0.3 -DialogPids @($i1.Pid, $i2.Pid)
        Stop-ScenarioProcesses -Scn $scn
        Start-Sleep -Milliseconds 600
    }
    $res = Complete-Scenario -Scn $scn -Checks $checks -Notes $notes -Sw $sw -ErrorText $err
    # 证据已落盘后再清理强杀遗留的实例1孤儿 attempt（锁文件按设计保留；实例2取消已自清）
    try {
        $aRoot = Join-Path $i1.UpdatesDir 'attempts'
        if (Test-Path -LiteralPath $aRoot) {
            foreach ($d in @(Get-ChildItem -LiteralPath $aRoot -Directory -ErrorAction SilentlyContinue)) {
                $full = [IO.Path]::GetFullPath($d.FullName)
                if ($full.StartsWith([IO.Path]::GetFullPath($aRoot).TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) { Remove-Item -LiteralPath $full -Recurse -Force -ErrorAction SilentlyContinue }
            }
        }
    } catch { }
    return $res
}

# ============================================================================
# 场景 C：升级窗口 pending 保护 + FAIL 5 标记不被吞
# ============================================================================
function Invoke-ScenarioC {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $checks = New-Object System.Collections.ArrayList
    $script:DialogLog = New-Object System.Collections.ArrayList
    $script:SeenDialogs = @{}
    $scn = New-ScenarioEnv -Name 'C_pending_window_protection' -Title '升级窗口保护：窗口内 pending 自动静默跳过/手动提示等待且不下载；FAIL 5 标记即时失败提示并确认清除' -Version $script:TargetVersion
    $script:Scn = $scn
    $inst = New-Instance -Scn $scn -DisplayName '实例1' -FolderName '实例一-窗口保护' -FeedUrl $scn.Server.FeedUrl -AutoCheck $true
    $scn.Instances = @($inst)
    $notes = ''
    $err = ''
    try {
        # 合成升级窗口内的 pending（真实布局：pending 在 updates 根，结果/脚本属于 attempts\<guid>）
        $upd = $inst.UpdatesDir
        $attemptDir = Join-Path $upd 'attempts\synthetic-pending-0001'
        [void](New-Item -ItemType Directory -Path $attemptDir -Force)
        $resultPath = Join-Path $attemptDir 'update-result.txt'
        $setupPath = Join-Path $attemptDir ("GTBox-$script:PendingTargetVersion-Setup.exe")
        $pending = [ordered]@{
            Version = $script:PendingTargetVersion; SetupPath = $setupPath; AppDir = $inst.Dir
            StartedAt = [DateTimeOffset]::Now.ToUnixTimeMilliseconds(); AttemptDir = $attemptDir; ResultPath = $resultPath
        }
        $pendingText = $pending | ConvertTo-Json -Depth 5
        Write-Utf8File -Path $inst.PendingPath -Text $pendingText
        Save-JsonFile -Path (Join-Path $scn.EvidenceDir 'synthetic-pending.json') -Object $pending
        Add-Check $checks '已合成升级窗口内 pending.json（Version=1.85.22 > 当前1.85.20，StartedAt=now，无 result 标记，AttemptDir 指向独立合成目录）' ((Test-Path -LiteralPath $inst.PendingPath) -and (-not (Test-Path -LiteralPath $resultPath))) ("pending=" + $inst.PendingPath)

        [void](Start-Instance $inst)
        $inst.Win = Get-MainWindow -ProcessId $inst.Pid -TimeoutSec 20
        # 覆盖启动后 3 秒自动检查定时器与余量
        Wait-ForDialogs -Seconds 7 -DialogPids @($inst.Pid)
        $dAuto = @(Get-DialogByPid -ProcessId $inst.Pid)
        Add-Check $checks '窗口内 pending 时新实例启动：自动检查不弹“发现新版本”确认框/不弹任何对话框（静默跳过）' ($dAuto.Count -eq 0) ("启动后7秒内对话框数=" + $dAuto.Count + $(if ($dAuto.Count -gt 0) { '; 首条=' + [string]$dAuto[0].message } else { '' }))
        $evAuto = Get-ServerEvents -Scn $scn
        Add-Check $checks '自动检查在请求更新源之前被拦截：启动后 HTTP 清单/下载请求均为0，未创建新 attempt' ((@($evAuto | Where-Object { $_.event -in @('manifest_request', 'download_started') }).Count -eq 0) -and (@(Get-AttemptDirs $inst) -join ',') -eq 'synthetic-pending-0001') ("HTTP事件数=" + @($evAuto).Count + "; attempts=[" + ((Get-AttemptDirs $inst) -join ',') + "]")
        $sel = Select-UpdatePage -Win $inst.Win
        $autoSnap = Save-UiSnapshot -Scn $scn -Label 'C1-自动检查后更新页' -Inst $inst
        $waitText = '另一个 GTBox 进程正在更新，请稍候（安装完成后程序会自动重启）'
        Add-Check $checks '自动跳过后更新页状态文本直接显示升级窗口等待提示（不弹确认）' (@($autoSnap.texts) -contains $waitText) ("更新页包含等待提示=" + (@($autoSnap.texts) -contains $waitText))
        Add-Check $checks '自动跳过没有消费/清除 pending 与合成 attempt' ((Test-Path -LiteralPath $inst.PendingPath) -and (-not (Test-Path -LiteralPath $resultPath)) -and (Test-Path -LiteralPath $attemptDir)) ("pendingExists=" + (Test-Path -LiteralPath $inst.PendingPath) + " markerExists=" + (Test-Path -LiteralPath $resultPath) + " attemptExists=" + (Test-Path -LiteralPath $attemptDir))

        # 手动检查：应给 pending 等待提示（文案带“安装完成后程序会自动重启”，区别于 update.lock 的短文案）
        $inv = Invoke-UiButtonByName -Win $inst.Win -Name '检查更新'
        $waitManual = Wait-For -Condition { @(Get-DialogByPid -ProcessId $script:Scn.Instances[0].Pid -MessageRegex '安装完成后程序会自动重启' -Action 'invoked').Count -gt 0 } -TimeoutSec 10 -DialogPids @($inst.Pid)
        $waitMsg = @(Get-DialogByPid -ProcessId $inst.Pid -MessageRegex '安装完成后程序会自动重启')
        Add-Check $checks '手动点“检查更新”应按设计提示等待：另一个 GTBox 进程正在更新，请稍候（安装完成后程序会自动重启）' ($sel -and $inv.ok -and $waitManual) $(if ($waitMsg.Count -gt 0) { [string]$waitMsg[0].message } else { $inv.detail })
        Wait-ForDialogs -Seconds 1 -DialogPids @($inst.Pid)
        $evAfter = @(Get-ServerEvents -Scn $scn | Where-Object { $_.event -in @('manifest_request', 'download_started') })
        Add-Check $checks '手动提示等待后仍未请求清单/下载，pending 与合成 attempt 仍保留（未开第二个安装器/未误删）' (($evAfter.Count -eq 0) -and (Test-Path -LiteralPath $inst.PendingPath) -and (Test-Path -LiteralPath $attemptDir) -and (-not (Test-Path -LiteralPath $resultPath))) ("HTTP清单/下载请求数=" + $evAfter.Count + " pending=" + (Test-Path -LiteralPath $inst.PendingPath) + " attempt=" + (Test-Path -LiteralPath $attemptDir))
        Save-UiSnapshot -Scn $scn -Label 'C2-手动检查等待提示后' -Inst $inst | Out-Null
        Save-JsonFile -Path (Join-Path $scn.EvidenceDir 'state-C2-window-protected.json') -Object (Get-InstanceStateSnapshot -Inst $inst)

        # 结束窗口内实例，写 FAIL 5 结果标记，重启验证即时失败提示并可确认清除
        try { Stop-Process -Id $inst.Pid -Force -ErrorAction SilentlyContinue } catch { }
        [void](Wait-For -Condition { -not (Get-Process -Id $script:Scn.Instances[0].Pid -ErrorAction SilentlyContinue) } -TimeoutSec 8)
        $script:DialogLog.Clear()
        $script:SeenDialogs = @{}
        Write-Utf8File -Path $resultPath -Text "FAIL 5`r`n"
        Write-InstanceSettings -DataDir $inst.DataDir -FeedUrl $scn.Server.FeedUrl -AutoCheck $false
        Save-JsonFile -Path (Join-Path $scn.EvidenceDir 'state-C3-pending-with-fail5.json') -Object (Get-InstanceStateSnapshot -Inst $inst)
        $oldPid = $inst.Pid
        $inst.Win = $null
        [void](Start-Instance $inst)
        # 立即开始轮询对话框（失败报告可能在主窗口可交互前后出现）
        $deadline = (Get-Date).AddSeconds(15)
        while ((Get-Date) -lt $deadline) {
            Invoke-DialogTick -Pids @($inst.Pid)
            if ($null -eq $inst.Win) { $inst.Win = Get-MainWindow -ProcessId $inst.Pid -TimeoutSec 1 }
            $failDialog = @(Get-DialogByPid -ProcessId $inst.Pid -MessageRegex 'FAIL 5' -Action 'invoked')
            if ($failDialog.Count -gt 0) { break }
            Start-Sleep -Milliseconds 150
        }
        Wait-ForDialogs -Seconds 2 -DialogPids @($inst.Pid)
        $failMsgs = @(Get-DialogByPid -ProcessId $inst.Pid -MessageRegex '上次自动升级.*失败' -Action 'invoked')
        $failText = if ($failMsgs.Count -gt 0) { [string]$failMsgs[0].message } else { '' }
        Add-Check $checks '写入 FAIL 5 结果标记后重启：启动即弹出失败报告框（含“上次自动升级到 1.85.22 失败”和“安装脚本结果：FAIL 5”）并已点确认' ($failMsgs.Count -gt 0) $(if ($failText) { $failText -replace "`r?`n", ' | ' } else { '未出现 FAIL 5 失败提示对话框' })
        $consumed = Wait-For -Condition { (-not (Test-Path -LiteralPath $script:Scn.Instances[0].PendingPath)) -and (-not (Test-Path -LiteralPath $resultPath)) -and (-not (Test-Path -LiteralPath $attemptDir)) } -TimeoutSec 8 -DialogPids @($inst.Pid)
        Add-Check $checks '确认失败提示后 pending.json、对应 FAIL 5 result 标记与 attempts\synthetic-pending-0001 均被清除（FAIL 标记未被 IsUpdateInProgress 吞掉）' $consumed ("pendingExists=" + (Test-Path -LiteralPath $inst.PendingPath) + " markerExists=" + (Test-Path -LiteralPath $resultPath) + " attemptExists=" + (Test-Path -LiteralPath $attemptDir))
        if ($inst.Win) {
            [void](Select-UpdatePage -Win $inst.Win)
            $afterSnap = Save-UiSnapshot -Scn $scn -Label 'C4-FAIL5确认清除后更新页' -Inst $inst
            $hasLastResult = @($afterSnap.texts | Where-Object { $_ -match '上次自动升级到 1\.85\.22 失败' }).Count -gt 0
            Add-Check $checks '失败结果保留在更新页“上次自动升级结果”区域供查看' $hasLastResult ("UI含失败结果=" + $hasLastResult)
        } else {
            Add-Check $checks '失败结果保留在更新页“上次自动升级结果”区域供查看' $false '主窗口对象未取得'
        }
        Save-JsonFile -Path (Join-Path $scn.EvidenceDir 'state-C4-after-consume.json') -Object (Get-InstanceStateSnapshot -Inst $inst)
        $notes = '合成升级窗口内 pending（1.85.22，StartedAt=now，无标记）：启动自动检查静默跳过（0 对话框、0 HTTP 请求、pending 保留，更新页显示等待提示）；手动检查提示“另一个 GTBox 进程正在更新，请稍候（安装完成后程序会自动重启）”，仍不下载不清理。随后写 FAIL 5 标记并重启：立即弹出“上次自动升级到 1.85.22 失败（安装脚本结果：FAIL 5…）”，确认后 pending/标记/attempt 全部清除，更新页保留失败结果文本。'
    } catch {
        $err = "$($_.Exception.Message) @ $($_.InvocationInfo.ScriptLineNumber)"
    } finally {
        Stop-ScenarioProcesses -Scn $scn
        Start-Sleep -Milliseconds 600
    }
    return Complete-Scenario -Scn $scn -Checks $checks -Notes $notes -Sw $sw -ErrorText $err
}

# ============================================================================
# 场景 D：独立副本 + 各自独立 data 的双实例同时更新（跨安装互斥要求）
# ============================================================================
function Invoke-ScenarioD {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $checks = New-Object System.Collections.ArrayList
    $script:DialogLog = New-Object System.Collections.ArrayList
    $script:SeenDialogs = @{}
    $scn = New-ScenarioEnv -Name 'D_independent_data_global_lock' -Title '独立安装副本+各自独立 data 的双实例同时更新（1.85.21 每用户全局锁）：共享 update-global.lock，互斥、不干扰，取消后可重新发起' -Version $script:TargetVersion
    $script:Scn = $scn
    $i1 = New-Instance -Scn $scn -DisplayName '独立副本1' -FolderName '副本一' -FeedUrl $scn.Server.FeedUrl -AutoCheck $true
    $i2 = New-Instance -Scn $scn -DisplayName '独立副本2' -FolderName '副本二' -FeedUrl $scn.Server.FeedUrl -AutoCheck $true
    $scn.Instances = @($i1, $i2)
    $notes = ''
    $err = ''
    try {
        $globalExpected = Join-Path $env:LOCALAPPDATA 'GTBox\update-global.lock'
        Add-Check $checks '两独立安装副本/独立 data 解析到同一每用户全局锁 %LOCALAPPDATA%\GTBox\update-global.lock' (($i1.LockPath -eq $i2.LockPath) -and ($i1.LockPath -eq $globalExpected)) ("副本1锁=" + $i1.LockPath + " ; 副本2锁=" + $i2.LockPath + " ; 期望=" + $globalExpected)
        $underData1 = $i1.LockPath.StartsWith($i1.DataDir.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)
        $underData2 = $i2.LockPath.StartsWith($i2.DataDir.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)
        Add-Check $checks '全局锁路径不在任一副本的 data 目录下（不受 install/data 目录影响）' ((-not $underData1) -and (-not $underData2)) ("underData1=$underData1 underData2=$underData2")

        # 副本1：自动检查→确认→下载并持有全局锁（慢速门闩暂停）
        [void](Start-Instance $i1)
        $i1.Win = Get-MainWindow -ProcessId $i1.Pid -TimeoutSec 20
        $started1 = Wait-For -Condition { (@(Get-ServerEventsNamed $script:Scn 'download_started').Count -ge 1) -and (@(Get-AttemptDirs $script:Scn.Instances[0]).Count -eq 1) } -TimeoutSec 30 -DialogPids @($i1.Pid)
        $stalled1 = Wait-For -Condition { @(Get-ServerEventsNamed $script:Scn 'download_stalled' | Where-Object { $_.ordinal -eq 1 }).Count -gt 0 } -TimeoutSec 12 -DialogPids @($i1.Pid)
        [void](Wait-For -Condition { (Get-AttemptBytes $script:Scn.Instances[0]) -gt 0 } -TimeoutSec 6 -DialogPids @($i1.Pid))
        [void](Select-UpdatePage -Win $i1.Win)
        $s1 = Get-InstanceStateSnapshot -Inst $i1
        Save-JsonFile -Path (Join-Path $scn.EvidenceDir 'state-D1-instance1-downloading.json') -Object $s1
        Save-UiSnapshot -Scn $scn -Label 'D1-独立副本1下载持锁' -Inst $i1 | Out-Null
        $cfm1 = @(Get-DialogByPid -ProcessId $i1.Pid -MessageRegex '发现新版本' -Action 'invoked')
        Add-Check $checks '副本1自动检查→确认“发现新版本”→进入下载并在自身 data 下创建 attempts/.part' ($started1 -and $stalled1 -and ($cfm1.Count -gt 0) -and ($s1.attempts.Count -eq 1)) ("attempts1=[" + ($s1.attempts -join ',') + "] bytes=" + $s1.attemptBytes + " stalled=" + $stalled1 + " confirmCount=" + $cfm1.Count)
        Add-Check $checks '副本1持锁期间全局锁文件存在且独占探测=busy' (($s1.lockState -eq 'busy') -and $s1.updateLockExists) ("lockState=" + $s1.lockState + " exists=" + $s1.updateLockExists + " advanceBytes=" + $s1.attemptBytes)

        # 副本1下载期间启动副本2（独立目录/独立 data），自动检查应静默跳过
        [void](Start-Instance $i2)
        $i2.Win = Get-MainWindow -ProcessId $i2.Pid -TimeoutSec 20
        Wait-ForDialogs -Seconds 6 -DialogPids @($i1.Pid, $i2.Pid)
        $d2auto = @(Get-DialogByPid -ProcessId $i2.Pid)
        Add-Check $checks '副本2自动检查遇到全局锁静默跳过：无任何对话框' ($d2auto.Count -eq 0) ("副本2对话框数=" + $d2auto.Count)
        $evAuto = @(Get-ServerEvents -Scn $scn)
        $manAuto = @($evAuto | Where-Object { $_.event -eq 'manifest_request' }).Count
        $dlAuto = @($evAuto | Where-Object { $_.event -eq 'download_started' }).Count
        $s2auto = Get-InstanceStateSnapshot -Inst $i2
        Add-Check $checks '副本2自动检查被提前拦截：清单/下载请求仍只有副本1的1次' (($manAuto -eq 1) -and ($dlAuto -eq 1)) ("manifest_request=$manAuto download_started=$dlAuto")
        Add-Check $checks '副本2自动检查后没有创建 attempt/pending（独立 data 下无自己的下载痕迹）' (($s2auto.attempts.Count -eq 0) -and (-not $s2auto.pendingExists)) ("attempts=[" + ($s2auto.attempts -join ',') + "] pending=" + $s2auto.pendingExists)
        Add-Check $checks '从副本2视角全局锁文件同样存在且独占探测=busy' (($s2auto.lockState -eq 'busy') -and $s2auto.updateLockExists) ("lockState=" + $s2auto.lockState + " exists=" + $s2auto.updateLockExists)

        # 副本2手动检查：应提示全局锁占用
        [void](Select-UpdatePage -Win $i2.Win)
        Save-UiSnapshot -Scn $scn -Label 'D2-副本2手动检查前' -Inst $i2 | Out-Null
        $inv = Invoke-UiButtonByName -Win $i2.Win -Name '检查更新'
        $busy2 = Wait-For -Condition { @(Get-DialogByPid -ProcessId $script:Scn.Instances[1].Pid -MessageRegex '另一个 GTBox 进程正在更新，请稍候' -Action 'invoked').Count -gt 0 } -TimeoutSec 12 -DialogPids @($i1.Pid, $i2.Pid)
        $busyMsg = @(Get-DialogByPid -ProcessId $i2.Pid -MessageRegex '另一个 GTBox 进程正在更新，请稍候')
        Add-Check $checks '副本2手动点“检查更新”收到全局锁占用提示“另一个 GTBox 进程正在更新，请稍候”' ($inv.ok -and $busy2) $(if ($busyMsg.Count -gt 0) { [string]$busyMsg[0].message } else { $inv.detail })
        Save-UiSnapshot -Scn $scn -Label 'D2-副本2手动检查被全局锁拒绝后' -Inst $i2 | Out-Null
        Wait-ForDialogs -Seconds 1.5 -DialogPids @($i1.Pid, $i2.Pid)
        $evAfter = @(Get-ServerEvents -Scn $scn)
        $manNow = @($evAfter | Where-Object { $_.event -eq 'manifest_request' }).Count
        $dlNow = @($evAfter | Where-Object { $_.event -eq 'download_started' }).Count
        $s2after = Get-InstanceStateSnapshot -Inst $i2
        Add-Check $checks '副本2被拒后没有请求清单/开始自己的下载（清单、下载各仍为1次）' (($manNow -eq 1) -and ($dlNow -eq 1)) ("manifest_request=$manNow download_started=$dlNow")
        Add-Check $checks '副本2被拒后仍无 attempt/pending（未触碰副本1下载文件，也未启动第二个安装器）' (($s2after.attempts.Count -eq 0) -and (-not $s2after.pendingExists) -and ($s2after.attemptBytes -eq 0)) ("attempts=[" + ($s2after.attempts -join ',') + "] pending=" + $s2after.pendingExists + " bytes=" + $s2after.attemptBytes)
        $s1after = Get-InstanceStateSnapshot -Inst $i1
        $stalled1Still = (@(Get-ServerEventsNamed $scn 'download_resumed' | Where-Object { $_.ordinal -eq 1 }).Count -eq 0)
        Add-Check $checks '副本1进程仍存活、下载仍在门闩上（未 resumed）；自身 attempt 仍在且 .part 未被截断/缩小/改变' (($s1after.alive -eq $true) -and ($s1after.attempts.Count -eq 1) -and ($s1after.attempts -join ',') -eq ($s1.attempts -join ',') -and ($s1after.attemptBytes -ge $s1.attemptBytes) -and ($s1after.attemptBytes -gt 0) -and $stalled1Still) ("副本1 alive=" + $s1after.alive + " attempts=[" + ($s1after.attempts -join ',') + "] bytes前=" + $s1.attemptBytes + " bytes后=" + $s1after.attemptBytes + " resumed(1)=" + (-not $stalled1Still))
        Save-JsonFile -Path (Join-Path $scn.EvidenceDir 'state-D2-after-busy-instance1.json') -Object $s1after
        Save-JsonFile -Path (Join-Path $scn.EvidenceDir 'state-D2-after-busy-instance2.json') -Object $s2after

        # 副本1取消下载 → 全局锁释放 → 副本2可重新检查并开始自己的下载
        $invC1 = Invoke-UiButtonByName -Win $i1.Win -Name '取消下载'
        $cancel1 = Wait-For -Condition { (@(Get-UiTexts -Win $script:Scn.Instances[0].Win) -contains '已取消下载更新') -and (@(Get-AttemptDirs $script:Scn.Instances[0]).Count -eq 0) } -TimeoutSec 15 -DialogPids @($i1.Pid, $i2.Pid)
        Add-Check $checks '副本1点击“取消下载”：状态文本=已取消下载更新，自身 attempt 已清理' ($invC1.ok -and $cancel1) ("{0}; cancelled={1}" -f $invC1.detail, $cancel1)
        Save-UiSnapshot -Scn $scn -Label 'D3-副本1取消后' -Inst $i1 | Out-Null
        Write-Utf8File -Path (Join-Path $scn.ServerDir 'release.1') -Text 'release'
        $free1 = Wait-For -Condition { (Get-LockState $script:Scn.Instances[0].LockPath) -eq 'free' } -TimeoutSec 8 -DialogPids @($i1.Pid, $i2.Pid)
        $lockText1 = ''
        try { $lockText1 = Read-SharedText -Path $i1.LockPath } catch { $lockText1 = '<read-failed>' }
        Add-Check $checks '副本1取消后全局锁句柄由 OS 释放（独占探测=free），update-global.lock 保留并记录副本1 PID' ($free1 -and ($lockText1 -match "pid=$($i1.Pid);") -and (Test-Path -LiteralPath $i1.LockPath)) ("lockState=free? $free1; lockText=" + ($lockText1 -replace "`r?`n", ' '))

        $inv3 = Invoke-UiButtonByName -Win $i2.Win -Name '检查更新'
        $confirm2 = Wait-For -Condition { @(Get-DialogByPid -ProcessId $script:Scn.Instances[1].Pid -MessageRegex ('发现新版本 ' + [regex]::Escape($script:TargetVersion)) -Action 'invoked').Count -gt 0 } -TimeoutSec 12 -DialogPids @($i1.Pid, $i2.Pid)
        $cfm2 = @(Get-DialogByPid -ProcessId $i2.Pid -MessageRegex '发现新版本')
        Add-Check $checks '副本1取消后，副本2再次点“检查更新”不再提示等待，而是弹出并确认“发现新版本”' ($inv3.ok -and $confirm2) $(if ($cfm2.Count -gt 0) { (([string]$cfm2[0].message -split "`n")[0]) } else { $inv3.detail })
        # 注意：慢速门闩下 .part 长度可能暂时为 0（数据还在缓冲），不能用“已刷新字节>0”作为开始下载的判定；以 HTTP download_started + 新 attempt 目录 + stalled 为准。
        $got2 = Wait-For -Condition { (@(Get-ServerEventsNamed $script:Scn 'download_started' | Where-Object { $_.ordinal -eq 2 }).Count -gt 0) -and (@(Get-AttemptDirs $script:Scn.Instances[1]).Count -eq 1) } -TimeoutSec 15 -DialogPids @($i1.Pid, $i2.Pid)
        $stalled2 = Wait-For -Condition { @(Get-ServerEventsNamed $script:Scn 'download_stalled' | Where-Object { $_.ordinal -eq 2 }).Count -gt 0 } -TimeoutSec 8 -DialogPids @($i1.Pid, $i2.Pid)
        $s2dl = Get-InstanceStateSnapshot -Inst $i2
        Add-Check $checks '副本2随后取得同一全局锁并开始自己的下载：HTTP 第2次 download_started 并到达门闩、在副本2 data 下建独立 attempt/.part、全局锁=busy' ($got2 -and $stalled2 -and ($s2dl.lockState -eq 'busy') -and ($s2dl.attempts.Count -eq 1) -and ($s2dl.attempts -join ',') -ne ($s1.attempts -join ',') -and ($stalled2)) ("download_started total=" + @(Get-ServerEventsNamed $scn 'download_started').Count + " stalled(2)=" + $stalled2 + "; 副本2 attempts=[" + ($s2dl.attempts -join ',') + "] bytes=" + $s2dl.attemptBytes + "; lockState=" + $s2dl.lockState)
        Save-UiSnapshot -Scn $scn -Label 'D4-副本2重新发起下载中' -Inst $i2 | Out-Null
        Save-JsonFile -Path (Join-Path $scn.EvidenceDir 'state-D4-instance2-downloading.json') -Object $s2dl

        $invC2 = Invoke-UiButtonByName -Win $i2.Win -Name '取消下载'
        $cancel2 = Wait-For -Condition { (@(Get-UiTexts -Win $script:Scn.Instances[1].Win) -contains '已取消下载更新') -and (@(Get-AttemptDirs $script:Scn.Instances[1]).Count -eq 0) } -TimeoutSec 15 -DialogPids @($i1.Pid, $i2.Pid)
        Add-Check $checks '副本2取消下载：状态=已取消下载更新，自身 attempt 已清理' ($invC2.ok -and $cancel2) ("{0}; cancelled={1}" -f $invC2.detail, $cancel2)
        Write-Utf8File -Path (Join-Path $scn.ServerDir 'release.2') -Text 'release'
        $free2 = Wait-For -Condition { (Get-LockState $script:Scn.Instances[1].LockPath) -eq 'free' } -TimeoutSec 8 -DialogPids @($i1.Pid, $i2.Pid)
        $lockText2 = ''
        try { $lockText2 = Read-SharedText -Path $i2.LockPath } catch { $lockText2 = '<read-failed>' }
        Add-Check $checks '副本2取消后全局锁再次释放，update-global.lock 内容记录副本2 PID（两独立副本先后复用同一全局锁）' ($free2 -and ($lockText2 -match "pid=$($i2.Pid);")) ("lockState=free? $free2; lockText=" + ($lockText2 -replace "`r?`n", ' '))
        Save-UiSnapshot -Scn $scn -Label 'D5-副本2取消后' -Inst $i2 | Out-Null
        $notes = '1.85.21 全局锁修复验证：两个独立安装副本（各自独立 data）均解析到 %LOCALAPPDATA%\GTBox\update-global.lock（不在任一 data 下）。副本1下载持锁时，副本2自动检查静默跳过、手动检查收到全局锁占用提示，未创建自己的 attempt/pending、未请求清单或发起下载，副本1 .part 不受干扰；副本1取消后全局锁释放，副本2重新检查→确认→取得同一全局锁并开始自己的下载（HTTP 第2次下载、独立 data 下独立 attempt）；副本2取消后锁再次释放，锁文件内容由实例1 PID 更新为实例2 PID。全程在下载阶段取消，未启动安装器。'
    } catch {
        $err = "$($_.Exception.Message) @ $($_.InvocationInfo.ScriptLineNumber)"
    } finally {
        foreach ($g in @('release.1', 'release.2')) { try { Write-Utf8File -Path (Join-Path $scn.ServerDir $g) -Text 'release' } catch { } }
        Wait-ForDialogs -Seconds 0.3 -DialogPids @($i1.Pid, $i2.Pid)
        Stop-ScenarioProcesses -Scn $scn
        Start-Sleep -Milliseconds 600
    }
    return Complete-Scenario -Scn $scn -Checks $checks -Notes $notes -Sw $sw -ErrorText $err
}

# ============================================================================
# 主流程
# ============================================================================
$startedAt = Get-Date
$runId = 'run-' + $startedAt.ToString('yyyyMMdd-HHmmss')
$RunDir = Join-Path $WorkRoot $runId
foreach ($d in @($WorkRoot, $RunDir)) { [void](New-Item -ItemType Directory -Path $d -Force) }
if (-not (Test-Path -LiteralPath (Join-Path $AppSourceDir 'GTBox.exe')) -and -not $AppSourceExe) { throw "找不到 AppSourceDir 下的 GTBox.exe：$AppSourceDir" }
$effectiveExe = if ($AppSourceExe) { $AppSourceExe } else { Join-Path $AppSourceDir 'GTBox.exe' }
$exeInfo = [ordered]@{
    path = $effectiveExe; sha256 = (Get-FileHash -LiteralPath $effectiveExe -Algorithm SHA256).Hash.ToLowerInvariant()
    fileVersion = (Get-Item -LiteralPath $effectiveExe).VersionInfo.FileVersion; productVersion = (Get-Item -LiteralPath $effectiveExe).VersionInfo.ProductVersion
    length = (Get-Item -LiteralPath $effectiveExe).Length; lastWriteTime = (Get-Item -LiteralPath $effectiveExe).LastWriteTime.ToString('o')
}
$script:AppSourceDir = $AppSourceDir
$script:AppSourceExe = $AppSourceExe
$script:TargetVersion = $TargetVersion
$script:PendingTargetVersion = $PendingTargetVersion
$script:RunDir = $RunDir
if (-not $GlobalLockPath) { $GlobalLockPath = Join-Path $env:LOCALAPPDATA 'GTBox\update-global.lock' }
$GlobalLockPath = [IO.Path]::GetFullPath($GlobalLockPath)
$script:GlobalLockPath = $GlobalLockPath
$script:RunState = @{ Processes = (New-Object System.Collections.ArrayList) }

Write-Host "运行目录: $RunDir"
Write-Host "被测程序: $($exeInfo.path) | FileVersion=$($exeInfo.fileVersion) | SHA256=$($exeInfo.sha256)"
Write-Host "全局锁观测路径: $GlobalLockPath | 运行前状态=$(Get-LockState $GlobalLockPath)"
$results = New-Object System.Collections.ArrayList
$fatal = ''
try {
    $runNames = if ($Only) { @($Only -split ',') } else { @('A', 'B', 'C', 'D') }
    foreach ($n in $runNames) {
        switch ($n.Trim().ToUpperInvariant()) {
            'A' { $results.Add((Invoke-ScenarioA)) | Out-Null }
            'B' { $results.Add((Invoke-ScenarioB)) | Out-Null }
            'C' { $results.Add((Invoke-ScenarioC)) | Out-Null }
            'D' { $results.Add((Invoke-ScenarioD)) | Out-Null }
            default { throw "未知场景: $n" }
        }
    }
} catch {
    $fatal = "$($_.Exception.Message) @ $($_.InvocationInfo.ScriptLineNumber)"
    Write-Host "致命错误: $fatal"
}
$finishedAt = Get-Date
$summary = [ordered]@{
    runId = $runId; startedAt = $startedAt.ToString('o'); finishedAt = $finishedAt.ToString('o'); durationSec = [math]::Round(($finishedAt - $startedAt).TotalSeconds, 1)
    appSource = $exeInfo; targetVersion = $TargetVersion; pendingTargetVersion = $PendingTargetVersion; workRoot = $WorkRoot; globalLockPath = $GlobalLockPath
    fatal = $fatal; scenarios = @($results.ToArray())
}
Save-JsonFile -Path (Join-Path $RunDir 'result.json') -Object $summary -Depth 25
$md = New-Object System.Text.StringBuilder
[void]$md.AppendLine("# GTBox 双实例更新与崩溃恢复隔离测试结果（$runId）")
[void]$md.AppendLine('')
[void]$md.AppendLine("- 被测程序：$($exeInfo.path)")
[void]$md.AppendLine("- FileVersion：$($exeInfo.fileVersion)；SHA256：$($exeInfo.sha256)")
[void]$md.AppendLine("- 开始：$($startedAt.ToString('o'))；耗时：$([math]::Round(($finishedAt-$startedAt).TotalSeconds,1)) 秒")
[void]$md.AppendLine("- 证据目录：$RunDir")
if ($fatal) { [void]$md.AppendLine("- 致命错误：$fatal") }
[void]$md.AppendLine('')
foreach ($r in @($results)) {
    [void]$md.AppendLine("## $($r.name)：$($r.status)（$($r.durationSec)s）")
    [void]$md.AppendLine('')
    [void]$md.AppendLine($r.title)
    [void]$md.AppendLine('')
    foreach ($c in @($r.checks)) { [void]$md.AppendLine("- [$(if ($c.ok) { 'PASS' } else { 'FAIL' })] $($c.name) — $($c.detail)") }
    [void]$md.AppendLine('')
    [void]$md.AppendLine("备注：$($r.notes)")
    [void]$md.AppendLine('')
}
Write-Utf8File -Path (Join-Path $RunDir 'summary.md') -Text $md.ToString()
Write-Host ''
Write-Host "结果文件: $(Join-Path $RunDir 'result.json')"
Write-Host "摘要文件: $(Join-Path $RunDir 'summary.md')"
$allPass = (-not $fatal) -and ($results.Count -gt 0) -and (@($results | Where-Object { $_.status -ne 'PASS' }).Count -eq 0)
if ($allPass) { exit 0 } else { exit 1 }
