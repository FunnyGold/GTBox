<#
GTBox 更新页真实按钮交互验证（隔离副本 + 隔离 data + 本地 HTTP 更新源）。

只读仓库源码作为行为参考；本脚本只写 WorkRoot 下的隔离目录与自己的证据文件，不修改安装源目录，
不 build、不提交、不触碰其他 GTBox 实例。需要用 Windows PowerShell 5.1 运行（UIAutomation 托管程序集）。

用法：
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File E:\Downloads\DeepSeek\GTBox\tools\update-ui-interaction-test.ps1
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File ... -Scenario CancelRecover|ShaRetry|InstallFail5|PendingInject

退出码：0 = 所有已执行场景 PASS；2 = 至少一个 FAIL；3 = 仅 UNVERIFIED（未执行任何断言场景）。
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = 'E:\Downloads\DeepSeek\GTBox',
    [string]$WorkRoot = 'E:\Downloads\DeepSeek\update-ui-e2e',
    [string]$InstallSource = 'E:\Downloads\DeepSeek\GTBox-1.85.20-installtest',
    [ValidateSet('All', 'CancelRecover', 'ShaRetry', 'InstallFail5', 'PendingInject', 'LockUnavailable', 'InsecureFeed')]
    [string]$Scenario = 'All',
    [string]$Version = '1.85.21',
    [string]$CurrentVersion = ''
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

if (-not $CurrentVersion) {
    $fv = (Get-Item -LiteralPath (Join-Path $InstallSource 'GTBox.exe')).VersionInfo.FileVersion
    if ($fv -match '(\d+)\.(\d+)\.(\d+)') { $CurrentVersion = "$($Matches[1]).$($Matches[2]).$($Matches[3])" } else { $CurrentVersion = '0.0.0' }
}
$script:CurrentVersion = $CurrentVersion
$script:StartedAt = Get-Date
$script:RunDir = Join-Path $WorkRoot ('runs\' + $script:StartedAt.ToString('yyyyMMdd-HHmmss'))
$script:ServerScript = Join-Path $script:RunDir 'server\ui_update_server.py'
$script:ResultList = New-Object System.Collections.ArrayList
$script:FakeDir = Join-Path $script:RunDir 'fake-setup'
$script:Fake0 = Join-Path $script:FakeDir 'FakeSetup0.exe'
$script:Fake5 = Join-Path $script:FakeDir 'FakeSetup5.exe'
$script:SlowPayload = Join-Path $script:RunDir 'payloads\slow-4mb.bin'

# ============================================================================
# 基础工具
# ============================================================================
function Write-Utf8File {
    param([string]$Path, [string]$Text)
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void](New-Item -ItemType Directory -Path $dir -Force) }
    [IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($false)))
}

function Read-TextShared {
    param([string]$Path)
    # 轮询读取时 App 可能正 File.Move/删除 pending.json：短暂占用/不存在一律当作本次读不到，下一轮再抓。
    try {
        if (-not (Test-Path -LiteralPath $Path)) { return '' }
        $fs = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, ([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
        $sr = $null
        try { $sr = New-Object System.IO.StreamReader($fs, [Text.Encoding]::UTF8, $true); return $sr.ReadToEnd() }
        finally { if ($sr) { $sr.Dispose() }; $fs.Dispose() }
    } catch { return '' }
}

function Save-JsonFile {
    param([string]$Path, $Object, [int]$Depth = 14)
    Write-Utf8File -Path $Path -Text ($Object | ConvertTo-Json -Depth $Depth)
}

function Get-FileSha256 { param([string]$Path) return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }

function Get-FreeTcpPort {
    $listener = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, 0)
    $listener.Start(); $port = ([System.Net.IPEndPoint]$listener.LocalEndpoint).Port; $listener.Stop(); return [int]$port
}

function Add-Check {
    param($Ctx, [string]$Name, $Ok, [string]$Detail = '')
    [void]$Ctx.Checks.Add([ordered]@{ name = $Name; ok = [bool]$Ok; detail = [string]$Detail })
    $tag = if ($Ok) { 'PASS' } else { 'FAIL' }
    Write-Host ("    [{0}] {1}  {2}" -f $tag, $Name, $Detail)
}

function Add-Note { param($Ctx, [string]$Text) [void]$Ctx.Notes.Add($Text) }

function Join-Text { param($Snap) return (($Snap.texts | Where-Object { $_ }) -join "`n") }

# ============================================================================
# 本地更新源（Python，仅 127.0.0.1）：普通文件秒回；/slow/ 路径按块慢速发送，用来测下载中取消
# ============================================================================
$serverPy = @'
import argparse, http.server, json, os, socketserver, time, urllib.parse

ROOT = ''
LOG = ''
CHUNK = 16384
DELAY = 0.08

def log(rec):
    rec['t'] = round(time.time(), 3)
    try:
        with open(LOG, 'a', encoding='utf-8') as f:
            f.write(json.dumps(rec, ensure_ascii=False) + '\n')
    except Exception:
        pass

class H(http.server.BaseHTTPRequestHandler):
    protocol_version = 'HTTP/1.1'
    def log_message(self, *a):
        pass
    def do_GET(self):
        path = urllib.parse.urlsplit(self.path).path
        if path == '/gtbox-update.json':
            try:
                with open(os.path.join(ROOT, 'gtbox-update.json'), 'rb') as f:
                    b = f.read()
            except Exception:
                self.send_error(500); return
            self.send_response(200)
            self.send_header('Content-Type', 'application/json')
            self.send_header('Content-Length', str(len(b)))
            self.end_headers()
            self.wfile.write(b)
            log({'method': 'GET', 'path': path, 'status': 200, 'bytes': len(b), 'manifest': True})
            return
        slow = path.startswith('/slow/')
        name = path.lstrip('/')
        fpath = os.path.normpath(os.path.join(ROOT, name))
        if not fpath.startswith(os.path.normpath(ROOT) + os.sep) or not os.path.isfile(fpath):
            self.send_error(404); log({'method': 'GET', 'path': path, 'status': 404}); return
        size = os.path.getsize(fpath)
        self.send_response(200)
        self.send_header('Content-Type', 'application/octet-stream')
        self.send_header('Content-Length', str(size))
        self.end_headers()
        sent = 0
        try:
            with open(fpath, 'rb') as f:
                while True:
                    chunk = f.read(CHUNK)
                    if not chunk:
                        break
                    self.wfile.write(chunk); self.wfile.flush(); sent += len(chunk)
                    if slow:
                        time.sleep(DELAY)
            log({'method': 'GET', 'path': path, 'status': 200, 'event': 'complete', 'bytes_sent': sent, 'total': size, 'slow': slow})
        except Exception as e:
            try:
                log({'method': 'GET', 'path': path, 'status': 499, 'event': 'client_disconnected' if slow else 'send_failed', 'bytes_sent': sent, 'total': size, 'slow': slow, 'error': type(e).__name__})
            except Exception:
                pass

class S(socketserver.ThreadingMixIn, http.server.HTTPServer):
    daemon_threads = True
    allow_reuse_address = True

if __name__ == '__main__':
    ap = argparse.ArgumentParser()
    ap.add_argument('--port', type=int, required=True)
    ap.add_argument('--root', required=True)
    ap.add_argument('--log', required=True)
    ap.add_argument('--chunk', type=int, default=16384)
    ap.add_argument('--delay', type=float, default=0.08)
    ap.add_argument('--bind', default='127.0.0.1')
    a = ap.parse_args()
    ROOT = a.root; LOG = a.log; CHUNK = a.chunk; DELAY = a.delay
    srv = S((a.bind, a.port), H)
    log({'event': 'server_start', 'port': a.port, 'root': ROOT, 'chunk': CHUNK, 'delay': DELAY})
    srv.serve_forever()
'@

function Start-ScenarioServer {
    param($Ctx, [string]$BindHost = '127.0.0.1')
    Write-Utf8File -Path $script:ServerScript -Text $serverPy
    $py = (Get-Command python.exe -ErrorAction Stop).Source
    $Ctx.Port = Get-FreeTcpPort
    $Ctx.ServerLog = Join-Path $Ctx.ServerLogDir 'http.jsonl'
    $stdout = Join-Path $Ctx.ServerLogDir 'http.stdout.log'
    $stderr = Join-Path $Ctx.ServerLogDir 'http.stderr.log'
    $argList = @('-u', $script:ServerScript, '--port', [string]$Ctx.Port, '--root', $Ctx.WwwDir, '--log', $Ctx.ServerLog, '--bind', $BindHost)
    $proc = Start-Process -FilePath $py -ArgumentList $argList -PassThru -WindowStyle Hidden -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    $Ctx.ServerPid = [int]$proc.Id
    $ready = $false
    for ($i = 0; $i -lt 80; $i++) {
        if ($proc.HasExited) { break }
        $probeHost = $BindHost; if ($probeHost -eq '0.0.0.0') { $probeHost = '127.0.0.1' }
        try { $c = New-Object System.Net.Sockets.TcpClient; $c.Connect($probeHost, $Ctx.Port); $c.Close(); $ready = $true; break } catch { Start-Sleep -Milliseconds 150 }
    }
    if (-not $ready) { throw "本地 HTTP 更新源启动失败，端口 $($Ctx.Port)，见 $stderr" }
    $Ctx.PublicHost = $BindHost
    $Ctx.FeedUrl = "http://$BindHost`:$($Ctx.Port)/gtbox-update.json"
}

# ============================================================================
# 假安装器（真实可执行文件，返回 0 或 5；记录收到的参数，便于断言安装链真的被启动）
# ============================================================================
function Build-FakeSetup {
    param([int]$Rc, [string]$OutExe)
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path -LiteralPath $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
    if (-not (Test-Path -LiteralPath $csc)) { throw "缺少 .NET Framework csc.exe" }
    [void](New-Item -ItemType Directory -Path (Split-Path -Parent $OutExe) -Force)
    $cs = Join-Path $script:FakeDir ("FakeSetup$Rc.cs")
    $code = @'
using System;
using System.IO;
using System.Text;
class FakeSetup
{
    static int Main(string[] args)
    {
        int rc = __RC__;
        try
        {
            string log = Environment.GetEnvironmentVariable("GTBOX_UI_FAKE_LOG");
            if (!string.IsNullOrEmpty(log))
            {
                string line = DateTime.Now.ToString("o") + " pid=" + System.Diagnostics.Process.GetCurrentProcess().Id + " rc=" + rc + " exe=" + System.Reflection.Assembly.GetExecutingAssembly().Location + " argv: " + string.Join(" ", args) + "\r\n";
                File.AppendAllText(log, line, new UTF8Encoding(false));
            }
        }
        catch { }
        return rc;
    }
}
'@
    $code = $code.Replace('__RC__', [string]$Rc)
    Write-Utf8File -Path $cs -Text $code
    $outText = & $csc /nologo /target:exe "/out:$OutExe" $cs 2>&1
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $OutExe)) { throw "编译 FakeSetup$Rc 失败：$($outText -join ' ')" }
}

# ============================================================================
# 场景目录 / App 启停
# ============================================================================
function New-Scenario {
    param([string]$Name, [string]$Title)
    $dir = Join-Path $script:RunDir $Name
    $app = Join-Path $dir 'app'; $data = Join-Path $dir 'data'; $www = Join-Path $dir 'www'
    $ctx = [pscustomobject]@{
        Name = $Name; Title = $Title; Dir = $dir; AppDir = $app; DataDir = $data; WwwDir = $www
        EvidenceDir = (Join-Path $dir 'evidence'); ServerLogDir = (Join-Path $dir 'server-logs')
        AppExe = (Join-Path $app 'GTBox.exe'); FakeLog = (Join-Path $dir 'fake-setup.log')
        ServerPid = 0; Port = 0; FeedUrl = ''; ServerLog = ''; CurrentPid = 0
        Checks = (New-Object System.Collections.ArrayList); Notes = (New-Object System.Collections.ArrayList)
        SnapSeq = 0; CapturedPending = ''; CapturedResult = ''; Started = (Get-Date); StatusOverride = ''; PublicHost = '127.0.0.1'
    }
    foreach ($d in @($ctx.Dir, $ctx.AppDir, $ctx.DataDir, $ctx.WwwDir, (Join-Path $www 'slow'), (Join-Path $www 'fast'), $ctx.EvidenceDir, $ctx.ServerLogDir)) { [void](New-Item -ItemType Directory -Path $d -Force) }
    foreach ($f in @('GTBox.exe', 'unins000.exe', 'unins000.dat', 'gtbox-cli.exe', 'README.md', 'checksums.txt', '安装说明.txt')) {
        $src = Join-Path $InstallSource $f
        if (Test-Path -LiteralPath $src) { Copy-Item -LiteralPath $src -Destination (Join-Path $app $f) -Force }
    }
    if (-not (Test-Path -LiteralPath $ctx.AppExe)) { throw "隔离安装副本缺少 GTBox.exe：$($ctx.AppExe)" }
    return $ctx
}

function Write-IsolatedSettings {
    param($Ctx)
    $s = [ordered]@{
        Version = 1; SourceLang = 'ja'; TargetLang = 'zh-CN'; ProviderId = 'mymemory'; Concurrency = 3; RetryCount = 5
        WindowWidth = 1360; WindowHeight = 980; UpdateFeedUrl = $Ctx.FeedUrl; UpdateAutoCheck = $false
        UpdateSkippedVersion = ''; UpdateLastCheck = ''; LastGameId = ''
    }
    Write-Utf8File -Path (Join-Path $Ctx.DataDir 'settings.json') -Text ($s | ConvertTo-Json)
}

function Start-App {
    param($Ctx, [string]$DataDirOverride = '', [hashtable]$ExtraEnv = @{})
    $dataDir = $Ctx.DataDir; if ($DataDirOverride) { $dataDir = $DataDirOverride }
    $env:GTBOX_DATA_DIR = $dataDir
    $env:GTBOX_NEWFRONT_PAGE = '5'
    $env:GTBOX_UI_FAKE_LOG = $Ctx.FakeLog
    foreach ($k in @($ExtraEnv.Keys)) { Set-Item -Path ("Env:\" + $k) -Value ([string]$ExtraEnv[$k]) }
    $p = Start-Process -FilePath $Ctx.AppExe -WorkingDirectory $Ctx.AppDir -PassThru
    Remove-Item Env:\GTBOX_DATA_DIR -ErrorAction SilentlyContinue
    Remove-Item Env:\GTBOX_NEWFRONT_PAGE -ErrorAction SilentlyContinue
    Remove-Item Env:\GTBOX_UI_FAKE_LOG -ErrorAction SilentlyContinue
    foreach ($k in @($ExtraEnv.Keys)) { Remove-Item -Path ("Env:\" + $k) -ErrorAction SilentlyContinue }
    $Ctx.CurrentPid = [int]$p.Id
    return $p
}

function Stop-ScenarioOwned {
    param($Ctx)
    # 只结束本场景隔离目录下启动的进程：GTBox 按 exe 完整路径匹配；wscript/cmd/假安装器按命令行包含场景目录匹配。
    try {
        foreach ($p in @(Get-Process -Name 'GTBox' -ErrorAction SilentlyContinue)) {
            try { if ($p.Path -eq $Ctx.AppExe) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue } } catch { }
        }
    } catch { }
    try {
        foreach ($c in @(Get-CimInstance Win32_Process -ErrorAction SilentlyContinue)) {
            if ($c.ProcessId -eq $PID) { continue }
            $cmd = [string]$c.CommandLine
            if ($cmd -and $cmd.IndexOf($Ctx.Dir, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                if ($c.Name -in @('wscript.exe', 'cmd.exe', 'csc.exe') -or $c.Name -like 'GTBox-*-Setup.exe') {
                    Stop-Process -Id ([int]$c.ProcessId) -Force -ErrorAction SilentlyContinue
                }
            }
        }
    } catch { }
    if ($Ctx.ServerPid -gt 0) {
        try { $sp = Get-Process -Id $Ctx.ServerPid -ErrorAction SilentlyContinue; if ($sp -and -not $sp.HasExited) { Stop-Process -Id $Ctx.ServerPid -Force -ErrorAction SilentlyContinue } } catch { }
    }
}

# ============================================================================
# UI Automation 读取/操作
# ============================================================================
function Get-TopWindows {
    param([int]$AppPid)
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $AppPid)
    return @([System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children, $cond))
}

function Find-MainWindowForPid {
    param([int]$AppPid)
    try {
        foreach ($w in @(Get-TopWindows $AppPid)) {
            try {
                $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
                $btns = $w.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
                foreach ($b in $btns) { if ([string]$b.Current.Name -eq '立即更新') { return $w } }
            } catch { }
        }
    } catch { }
    return $null
}

function Wait-MainWindow {
    param($Ctx, [double]$TimeoutSec = 30)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        $w = Find-MainWindowForPid $Ctx.CurrentPid
        if ($null -ne $w) { return $w }
        Start-Sleep -Milliseconds 200
    }
    return $null
}

function Get-UiSnapshot {
    param($Win)
    $texts = New-Object System.Collections.ArrayList
    $buttons = New-Object System.Collections.ArrayList
    $progress = New-Object System.Collections.ArrayList
    $all = $Win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    foreach ($e in $all) {
        try {
            $ct = $e.Current.ControlType.ProgrammaticName -replace '^ControlType\.', ''
            if ($ct -eq 'Text') {
                $n = [string]$e.Current.Name
                if ($n) { [void]$texts.Add($n) }
            } elseif ($ct -eq 'Button') {
                [void]$buttons.Add([ordered]@{ name = [string]$e.Current.Name; enabled = [bool]$e.Current.IsEnabled; offscreen = [bool]$e.Current.IsOffscreen })
            } elseif ($ct -eq 'ProgressBar') {
                $val = $null
                try { $rv = $e.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern); $val = [double]$rv.Current.Value } catch { }
                [void]$progress.Add([ordered]@{ value = $val; name = [string]$e.Current.Name; offscreen = [bool]$e.Current.IsOffscreen })
            }
        } catch { }
    }
    return [pscustomobject]@{ capturedAt = (Get-Date).ToString('o'); texts = @($texts); buttons = @($buttons); progress = @($progress) }
}

function Save-Snapshot {
    param($Ctx, [string]$Label, $Win)
    $snap = Get-UiSnapshot -Win $Win
    $Ctx.SnapSeq++
    $path = Join-Path $Ctx.EvidenceDir ("{0:00}-{1}.ui.json" -f $Ctx.SnapSeq, $Label)
    Save-JsonFile -Path $path -Object $snap
    return $snap
}

function Save-SharedSnapshot {
    param($Ctx, [string]$Label, $SnapObj)
    $Ctx.SnapSeq++
    $path = Join-Path $Ctx.EvidenceDir ("{0:00}-{1}.json" -f $Ctx.SnapSeq, $Label)
    Save-JsonFile -Path $path -Object $SnapObj
}

function Find-UiButton {
    param($Win, [string]$Name)
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
    foreach ($e in @($Win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond))) {
        try { if ([string]$e.Current.Name -eq $Name) { return $e } } catch { }
    }
    return $null
}

function Invoke-UiButton {
    param($Win, [string]$Name)
    $e = Find-UiButton -Win $Win -Name $Name
    if ($null -eq $e) { return $false }
    try {
        if (-not $e.Current.IsEnabled) { return $false }
        $e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        return $true
    } catch { return $false }
}

function Get-UiButtonInfo { param($Snap, [string]$Name) foreach ($b in @($Snap.buttons)) { if ($b.name -eq $Name) { return $b } }; return $null }
function Test-ButtonEnabled { param($Snap, [string]$Name) $b = Get-UiButtonInfo $Snap $Name; return ($null -ne $b -and $b.enabled -eq $true) }
function Test-ButtonDisabled { param($Snap, [string]$Name) $b = Get-UiButtonInfo $Snap $Name; return ($null -ne $b -and $b.enabled -eq $false) }

function Get-StageText { param($Snap) foreach ($t in @($Snap.texts)) { if ($t -like '阶段：*') { return $t } }; return '' }

function Get-Dialogs {
    param([int]$AppPid)
    $out = New-Object System.Collections.ArrayList
    try {
        foreach ($w in @(Get-TopWindows $AppPid)) {
            try {
                $ok = $null; $cancel = $null; $msgEl = $null; $titleEl = $null
                $desc = $w.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
                foreach ($e in $desc) {
                    try {
                        $aid = [string]$e.Current.AutomationId
                        if ($aid -eq 'OkButton' -and $null -eq $ok) { $ok = $e }
                        elseif ($aid -eq 'CancelButton' -and $null -eq $cancel) { $cancel = $e }
                        elseif ($aid -eq 'MessageText') { $msgEl = $e }
                        elseif ($aid -eq 'TitleText') { $titleEl = $e }
                    } catch { }
                }
                if ($null -eq $ok) { continue }
                $msg = ''; if ($msgEl) { $msg = [string]$msgEl.Current.Name }
                $title = ''; if ($titleEl) { $title = [string]$titleEl.Current.Name }
                $cancelUsable = $false
                if ($cancel) { try { $cancelUsable = (-not [bool]$cancel.Current.IsOffscreen) } catch { } }
                [void]$out.Add([pscustomobject]@{ Element = $w; Title = $title; Message = $msg; OkElement = $ok; CancelElement = $(if ($cancelUsable) { $cancel } else { $null }); OkName = [string]$ok.Current.Name; CancelName = $(if ($cancelUsable) { [string]$cancel.Current.Name } else { '' }) })
            } catch { }
        }
    } catch { }
    return @($out)
}

function Save-DialogEvidence {
    param($Ctx, [string]$Label, $Dialog)
    $obj = [ordered]@{ label = $Label; capturedAt = (Get-Date).ToString('o'); title = $Dialog.Title; message = $Dialog.Message; okName = $Dialog.OkName; cancelName = $Dialog.CancelName }
    Save-SharedSnapshot -Ctx $Ctx -Label ("$Label.dialog") -SnapObj $obj
}

function Wait-Dialog {
    param([int]$AppPid, [string]$Pattern, [double]$TimeoutSec = 10)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        foreach ($d in @(Get-Dialogs $AppPid)) {
            if (([string]$d.Message) -match $Pattern) { return $d }
        }
        Start-Sleep -Milliseconds 120
    }
    return $null
}

function Invoke-DialogButton {
    param($Dialog, [ValidateSet('Ok', 'Cancel')][string]$Which)
    $el = if ($Which -eq 'Ok') { $Dialog.OkElement } else { $Dialog.CancelElement }
    if ($null -eq $el) { return $false }
    try { $el.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); return $true } catch { return $false }
}

function Wait-GoneDialogs {
    param([int]$AppPid, [double]$TimeoutSec = 5)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        if (@(Get-Dialogs $AppPid).Count -eq 0) { return $true }
        Start-Sleep -Milliseconds 120
    }
    return (@(Get-Dialogs $AppPid).Count -eq 0)
}

# ============================================================================
# 文件与进程观测
# ============================================================================
function Get-ScenarioProcesses {
    param($Ctx)
    $out = @()
    try {
        foreach ($c in @(Get-CimInstance Win32_Process -ErrorAction SilentlyContinue)) {
            if ($c.ProcessId -eq $PID) { continue }
            $cmd = [string]$c.CommandLine; $exe = [string]$c.ExecutablePath
            $hit = $false
            if ($exe -and $exe.StartsWith($Ctx.AppDir, [StringComparison]::OrdinalIgnoreCase)) { $hit = $true }
            if ($cmd -and $cmd.IndexOf($Ctx.Dir, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $hit = $true }
            if ($hit) { $out += [ordered]@{ name = [string]$c.Name; pid = [int]$c.ProcessId; ppid = [int]$c.ParentProcessId; exe = $exe; commandLine = $cmd } }
        }
    } catch { }
    return @($out)
}

function Get-InstallChainProcesses {
    param($Ctx)
    return @(Get-ScenarioProcesses $Ctx | Where-Object { $_.name -in @('wscript.exe', 'cmd.exe') -or $_.name -like 'GTBox-*-Setup.exe' })
}

function Get-UpdatesFiles {
    param($Ctx)
    $upd = Join-Path $Ctx.DataDir 'updates'
    $out = @()
    if (Test-Path -LiteralPath $upd) {
        foreach ($f in @(Get-ChildItem -LiteralPath $upd -Recurse -File -ErrorAction SilentlyContinue)) {
            $out += [ordered]@{ rel = $f.FullName.Substring($upd.Length + 1); size = [long]$f.Length; lastWriteTime = $f.LastWriteTime.ToString('o') }
        }
    }
    return @($out)
}

function Save-Artifacts {
    param($Ctx, [string]$Label)
    $upd = Join-Path $Ctx.DataDir 'updates'
    $obj = [ordered]@{
        label = $Label; capturedAt = (Get-Date).ToString('o')
        pendingExists = (Test-Path -LiteralPath (Join-Path $upd 'pending.json'))
        pendingContent = (Read-TextShared -Path (Join-Path $upd 'pending.json'))
        attemptsDirExists = (Test-Path -LiteralPath (Join-Path $upd 'attempts'))
        files = @(Get-UpdatesFiles $Ctx)
        fakeLog = (Read-TextShared -Path $Ctx.FakeLog)
        processes = @(Get-ScenarioProcesses $Ctx)
    }
    Save-SharedSnapshot -Ctx $Ctx -Label ("$Label.artifacts") -SnapObj $obj
    return $obj
}

function Capture-InstallArtifacts {
    param($Ctx)
    $upd = Join-Path $Ctx.DataDir 'updates'
    $p = Join-Path $upd 'pending.json'
    if (Test-Path -LiteralPath $p) {
        $t = Read-TextShared -Path $p
        if ($t -and $t -ne $Ctx.CapturedPending) {
            $Ctx.CapturedPending = $t
            Write-Utf8File -Path (Join-Path $Ctx.EvidenceDir 'captured-pending.json') -Text $t
        }
    }
    $attRoot = Join-Path $upd 'attempts'
    if (Test-Path -LiteralPath $attRoot) {
        foreach ($f in @(Get-ChildItem -LiteralPath $attRoot -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq 'update-result.txt' -or $_.Name -in @('apply-update.cmd', 'apply-update.vbs') })) {
            if ($f.Name -eq 'update-result.txt') {
                $t = (Read-TextShared -Path $f.FullName).Trim()
                if ($t -and $t -ne $Ctx.CapturedResult) {
                    $Ctx.CapturedResult = $t
                    Write-Utf8File -Path (Join-Path $Ctx.EvidenceDir 'captured-update-result.txt') -Text $t
                }
            } else {
                $dst = Join-Path $Ctx.EvidenceDir ("captured-" + $f.Name)
                if (-not (Test-Path -LiteralPath $dst)) { try { Copy-Item -LiteralPath $f.FullName -Destination $dst -Force } catch { } }
            }
        }
    }
}

function Read-ServerEvents {
    param($Ctx)
    $out = @()
    if (Test-Path -LiteralPath $Ctx.ServerLog) {
        foreach ($l in @((Read-TextShared -Path $Ctx.ServerLog) -split "`n")) {
            $t = $l.Trim(); if (-not $t) { continue }
            try { $out += ($t | ConvertFrom-Json) } catch { }
        }
    }
    return @($out)
}

function Wait-ServerEvent {
    param($Ctx, [string]$EventName, [double]$TimeoutSec = 5)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        foreach ($e in @(Read-ServerEvents $Ctx)) { if ([string]$e.event -eq $EventName) { return $e } }
        Start-Sleep -Milliseconds 150
    }
    return $null
}

# ============================================================================
# 复用流程
# ============================================================================
function Set-Payload {
    param($Ctx, [ValidateSet('fast', 'slow')][string]$Kind, [string]$SourceFile)
    $name = "GTBox-$Version-Setup.exe"
    $dest = Join-Path (Join-Path $Ctx.WwwDir $Kind) $name
    Copy-Item -LiteralPath $SourceFile -Destination $dest -Force
    return [pscustomobject]@{ Kind = $Kind; FileName = $name; Size = [long](Get-Item -LiteralPath $dest).Length; Sha256 = (Get-FileSha256 -Path $dest) }
}

function Write-FeedManifest {
    param($Ctx, $Payload, [string]$Sha256Override = '', [string]$Notes = '')
    $sha = $Payload.Sha256; if ($Sha256Override) { $sha = $Sha256Override }
    $m = [ordered]@{
        version = $Version
        url = "http://$($Ctx.PublicHost):$($Ctx.Port)/$($Payload.Kind)/$($Payload.FileName)"
        sha256 = $sha
        size = $Payload.Size
        notes = $Notes
        page = 'http://127.0.0.1/'
        portableUrl = ''; portableSha256 = ''; portableSize = 0
    }
    Write-Utf8File -Path (Join-Path $Ctx.WwwDir 'gtbox-update.json') -Text ($m | ConvertTo-Json -Depth 5)
}

function Invoke-CheckAndSkipConfirm {
    param($Ctx, $Win)
    $s0 = Get-UiSnapshot $Win
    if (-not (Test-ButtonEnabled $s0 '检查更新')) { return $false }
    if (-not (Invoke-UiButton $Win '检查更新')) { return $false }
    $dlg = Wait-Dialog $Ctx.CurrentPid '发现新版本' 12
    if ($null -eq $dlg) { return $false }
    Save-DialogEvidence $Ctx 'check-confirm' $dlg
    if (-not (Invoke-DialogButton $dlg 'Cancel')) { return $false }
    $deadline = (Get-Date).AddSeconds(8); $ok = $false
    while ((Get-Date) -lt $deadline) {
        $s = Get-UiSnapshot $Win
        $all = Join-Text $s
        if ($all -match '有可用更新' -and (Test-ButtonEnabled $s '立即更新') -and (Test-ButtonEnabled $s '检查更新')) { $ok = $true; break }
        Start-Sleep -Milliseconds 150
    }
    if ($ok) { $snap = Save-Snapshot $Ctx 'available-after-check-skip' $Win }
    return $ok
}

function Invoke-ImmediateUpdateAndAckInstall {
    param($Ctx, $Win, [double]$PromptTimeoutSec = 35)
    $s0 = Get-UiSnapshot $Win
    if (-not (Test-ButtonEnabled $s0 '立即更新')) { return $null }
    if (-not (Invoke-UiButton $Win '立即更新')) { return $null }
    $dlg = Wait-Dialog $Ctx.CurrentPid '下载并校验完成' $PromptTimeoutSec
    if ($null -eq $dlg) { return $null }
    Save-DialogEvidence $Ctx 'install-ready-prompt' $dlg
    $behind = Save-Snapshot $Ctx 'install-prompt-behind' $Win
    [void](Invoke-DialogButton $dlg 'Ok')
    return $dlg
}

function Wait-NewApp {
    param($Ctx, [double]$TimeoutSec = 45)
    $deadline = (Get-Date).AddSeconds($TimeoutSec); $oldPid = $Ctx.CurrentPid
    while ((Get-Date) -lt $deadline) {
        Capture-InstallArtifacts $Ctx
        $cand = @(Get-Process -Name 'GTBox' -ErrorAction SilentlyContinue | Where-Object { try { $_.Path -eq $Ctx.AppExe -and $_.Id -ne $oldPid } catch { $false } })
        if ($cand.Count -gt 0) {
            $p = $cand[0]
            $w = Find-MainWindowForPid ([int]$p.Id)
            if ($null -ne $w) {
                $Ctx.CurrentPid = [int]$p.Id
                return [pscustomobject]@{ Pid = [int]$p.Id; Win = $w }
            }
        }
        Start-Sleep -Milliseconds 150
    }
    return $null
}

function Receive-ReportAfterRestart {
    param($Ctx, $NewApp, [string]$Pattern = '上次自动升级|安装器报告成功', [double]$DialogWaitSec = 10)
    $dlg = Wait-Dialog $NewApp.Pid $Pattern $DialogWaitSec
    $result = [ordered]@{ dialogSeen = $false; dialogMessage = ''; dialogTitle = ''; dialogOkName = ''; acked = $false; pageSnapshot = $null; pageText = '' }
    if ($null -ne $dlg) {
        $result.dialogSeen = $true; $result.dialogMessage = $dlg.Message; $result.dialogTitle = $dlg.Title; $result.dialogOkName = $dlg.OkName
        Save-DialogEvidence $Ctx 'after-restart-report-dialog' $dlg
        $result.acked = Invoke-DialogButton $dlg 'Ok'
        [void](Wait-GoneDialogs $NewApp.Pid 5)
    }
    Start-Sleep -Milliseconds 500
    $snap = Save-Snapshot $Ctx 'after-restart-report-page' $NewApp.Win
    $result.pageSnapshot = $snap
    $result.pageText = Join-Text $snap
    return [pscustomobject]$result
}

function Complete-Scenario {
    param($Ctx)
    $bad = @($Ctx.Checks | Where-Object { -not $_.ok })
    $status = if ($Ctx.StatusOverride) { $Ctx.StatusOverride } elseif ($Ctx.Checks.Count -eq 0) { 'UNVERIFIED' } elseif ($bad.Count -eq 0) { 'PASS' } else { 'FAIL' }
    $ev = $Ctx.EvidenceDir
    Write-Utf8File -Path (Join-Path $ev 'http.jsonl') -Text (Read-TextShared -Path $Ctx.ServerLog)
    foreach ($f in @('http.stdout.log', 'http.stderr.log')) { $src = Join-Path $Ctx.ServerLogDir $f; if (Test-Path -LiteralPath $src) { try { Copy-Item -LiteralPath $src -Destination (Join-Path $ev $f) -Force } catch { } } }
    if (Test-Path -LiteralPath $Ctx.FakeLog) { try { Copy-Item -LiteralPath $Ctx.FakeLog -Destination (Join-Path $ev 'fake-setup.log') -Force } catch { } }
    [void](Save-Artifacts $Ctx 'final')
    $logs = Join-Path $Ctx.DataDir 'logs'; $evLogs = Join-Path $ev 'logs'
    if (Test-Path -LiteralPath $logs) { [void](New-Item -ItemType Directory -Path $evLogs -Force); foreach ($f in @(Get-ChildItem -LiteralPath $logs -File -ErrorAction SilentlyContinue)) { try { Copy-Item -LiteralPath $f.FullName -Destination (Join-Path $evLogs $f.Name) -Force } catch { } } }
    $obj = [ordered]@{
        name = $Ctx.Name; title = $Ctx.Title; status = $status; checks = @($Ctx.Checks); notes = @($Ctx.Notes)
        evidenceDir = $ev; durationSec = [math]::Round(((Get-Date) - $Ctx.Started).TotalSeconds, 1)
    }
    Save-JsonFile -Path (Join-Path $ev 'scenario-result.json') -Object $obj
    return $obj
}

function Get-ForeignGtboxProcesses {
    # 其它测试/用户启动的 GTBox.exe（不在本 RunDir 下）。产品 apply-update.cmd 用
    # `tasklist /FI "IMAGENAME eq GTBox.exe"` 等待全机同名进程退出，因此外部实例会阻塞本场景的真实安装链。
    $out = @()
    foreach ($p in @(Get-CimInstance Win32_Process -Filter "Name='GTBox.exe'" -ErrorAction SilentlyContinue)) {
        $exe = [string]$p.ExecutablePath
        if ($exe -and $exe.StartsWith($script:RunDir, [StringComparison]::OrdinalIgnoreCase)) { continue }
        $out += [pscustomobject]@{ pid = [int]$p.ProcessId; exe = $exe; commandLine = [string]$p.CommandLine }
    }
    return @($out)
}

function Wait-NoForeignGtbox {
    param([double]$TimeoutSec = 20)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ($true) {
        $f = @(Get-ForeignGtboxProcesses)
        if ($f.Count -eq 0) { return @() }
        if ((Get-Date) -ge $deadline) { return $f }
        Start-Sleep -Milliseconds 500
    }
}
# ============================================================================
# 场景 A：检查更新→取消确认（跳过）→立即更新→慢速下载→取消下载→恢复→立即更新→假安装器返回0→重启
# ============================================================================
function Invoke-ScenarioCancelRecover {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $ctx = New-Scenario -Name 'A_cancel_recover' -Title '立即更新→慢速下载→取消下载→恢复→再次立即更新（假安装器返回0）'
    try {
        Start-ScenarioServer $ctx
        Write-IsolatedSettings $ctx
        $slow = Set-Payload $ctx 'slow' $script:SlowPayload
        $fast = Set-Payload $ctx 'fast' $script:Fake0
        Write-FeedManifest -Ctx $ctx -Payload $slow -Notes 'A1: 慢速 4MiB 非安装包载荷，仅用于真实下载进度中点击取消'
        [void](Start-App $ctx)
        $win = Wait-MainWindow $ctx 30
        Add-Check $ctx '主窗口出现并可 UIA 读取' ($null -ne $win) ("pid=$($ctx.CurrentPid)")
        if ($null -eq $win) { throw '主窗口未出现' }
        $s = Save-Snapshot $ctx 'start' $win
        $all = Join-Text $s
        Add-Check $ctx ('更新页（GTBOX_NEWFRONT_PAGE=5）初始：v' + $CurrentVersion + ' / 暂无可用更新 / 检查更新可用 / 立即更新禁用 / 取消下载禁用') (($all -match [regex]::Escape('v' + $CurrentVersion)) -and ($all -match '暂无可用更新') -and (Test-ButtonEnabled $s '检查更新') -and (Test-ButtonDisabled $s '立即更新') -and (Test-ButtonDisabled $s '取消下载')) ("stage=$(Get-StageText $s); buttons=$(($s.buttons | ForEach-Object { $_.name + '=' + $_.enabled }) -join ', ')")
        [void](Save-Artifacts $ctx 'before-check')

        $ok = Invoke-CheckAndSkipConfirm $ctx $win
        $sAvail = Save-Snapshot $ctx 'available-for-immediate-update' $win
        Add-Check $ctx '点击“检查更新”弹发现新版确认框；取消确认后显示“有可用更新”，立即更新恢复可用' ($ok -and ((Join-Text $sAvail) -match '有可用更新') -and (Test-ButtonEnabled $sAvail '立即更新') -and (Test-ButtonEnabled $sAvail '检查更新') -and (Test-ButtonDisabled $sAvail '取消下载')) ("stage=$(Get-StageText $sAvail)")

        $clicked = Invoke-UiButton $win '立即更新'
        $samples = New-Object System.Collections.ArrayList
        $sawDownloading = $false; $maxPct = 0.0; $dlDeadline = (Get-Date).AddSeconds(18)
        while ((Get-Date) -lt $dlDeadline) {
            $sn = Get-UiSnapshot $win
            $stage = Get-StageText $sn
            $pv = $null; if (@($sn.progress).Count -gt 0) { $pv = $sn.progress[0].value }
            [void]$samples.Add([ordered]@{ t = (Get-Date).ToString('o'); stage = $stage; progress = $pv; pctText = (($sn.texts | Where-Object { $_ -match '^正在下载 .*?([0-9]+)%' } | Select-Object -First 1) -replace '.*?([0-9]+)%.*','$1'); status = (($sn.texts | Where-Object { $_ -match '^(正在下载|准备下载|正在取消)' }) -join ' | '); progressBars = @($sn.progress).Count; ok = (Test-ButtonEnabled $sn '立即更新'); check = (Test-ButtonEnabled $sn '检查更新'); cancel = (Test-ButtonEnabled $sn '取消下载') })
            if ($stage -match '^阶段：正在下载') {
                $sawDownloading = $true
                if ($pv -ne $null -and [double]$pv -gt $maxPct) { $maxPct = [double]$pv }
                if ($pv -ne $null -and [double]$pv -ge 4.0) { break }
            }
            if ($stage -match '^阶段：下载失败|^阶段：校验失败') { break }
            Start-Sleep -Milliseconds 120
        }
        $sDl = Save-Snapshot $ctx 'downloading-before-cancel' $win
        $dlAll = Join-Text $sDl
        Add-Check $ctx '点击“立即更新”真实启动下载：阶段/进度文本出现，进度条数值前进，取消下载可用' ($clicked -and $sawDownloading -and $maxPct -ge 1.0 -and (Test-ButtonEnabled $sDl '取消下载') -and (Test-ButtonDisabled $sDl '检查更新') -and (Test-ButtonDisabled $sDl '立即更新')) ("maxPct=$maxPct; stage=$(Get-StageText $sDl); samples=$($samples.Count)")
        [void](Save-Artifacts $ctx 'during-download')
        $preCancelSaved = Save-SharedSnapshot -Ctx $ctx -Label 'download-samples-before-cancel' -SnapObj @($samples)

        $cancelClicked = Invoke-UiButton $win '取消下载'
        $csamples = New-Object System.Collections.ArrayList; $sawCancel = $false; $cDeadline = (Get-Date).AddSeconds(15)
        while ((Get-Date) -lt $cDeadline) {
            $sn = Get-UiSnapshot $win
            $stage = Get-StageText $sn
            [void]$csamples.Add([ordered]@{ t = (Get-Date).ToString('o'); stage = $stage; progressBars = @($sn.progress).Count; progress = $(if (@($sn.progress).Count -gt 0) { $sn.progress[0].value } else { $null }); cancel = (Test-ButtonEnabled $sn '取消下载'); immediate = (Test-ButtonEnabled $sn '立即更新'); check = (Test-ButtonEnabled $sn '检查更新'); status = (($sn.texts | Where-Object { $_ -match '^(已取消|正在取消|正在下载)' }) -join ' | ') })
            if ($stage -match '^阶段：已取消下载') { $sawCancel = $true; break }
            Start-Sleep -Milliseconds 100
        }
        # 再采样两次确认进度/阶段稳定不回跳
        $settle = @()
        for ($i = 0; $i -lt 2; $i++) {
            Start-Sleep -Milliseconds 600
            $sn = Get-UiSnapshot $win
            $settle += [ordered]@{ t = (Get-Date).ToString('o'); stage = (Get-StageText $sn); progressBars = @($sn.progress).Count; immediate = (Test-ButtonEnabled $sn '立即更新'); check = (Test-ButtonEnabled $sn '检查更新'); cancel = (Test-ButtonEnabled $sn '取消下载') }
        }
        $sCancelled = Save-Snapshot $ctx 'after-cancel' $win
        $ca = Join-Text $sCancelled
        Save-SharedSnapshot -Ctx $ctx -Label 'download-samples-after-cancel' -SnapObj @($csamples)
        Save-SharedSnapshot -Ctx $ctx -Label 'cancel-settle-samples' -SnapObj @($settle)
        Add-Check $ctx '下载中点击“取消下载”后进入已取消态：显示“已取消下载更新”与“阶段：已取消下载”' ($cancelClicked -and $sawCancel -and ($ca -match '已取消下载更新') -and ($ca -match '阶段：已取消下载')) ("stage=$(Get-StageText $sCancelled)")
        Add-Check $ctx '取消后进度条收起（UpdateDownloading=false）、进度不再前进（两次稳定采样均为取消态且无进度条）' ((@($sCancelled.progress).Count -eq 0) -and ($settle[0].stage -match '^阶段：已取消下载') -and ($settle[1].stage -match '^阶段：已取消下载') -and ($settle[0].progressBars -eq 0) -and ($settle[1].progressBars -eq 0))
        Add-Check $ctx '取消后按钮恢复：检查更新可用、立即更新可用、取消下载禁用；旧 App 仍存活' ((Test-ButtonEnabled $sCancelled '检查更新') -and (Test-ButtonEnabled $sCancelled '立即更新') -and (Test-ButtonDisabled $sCancelled '取消下载') -and [bool](Get-Process -Id $ctx.CurrentPid -ErrorAction SilentlyContinue)) ("buttons=$(($sCancelled.buttons | ForEach-Object { $_.name + '=' + $_.enabled }) -join ', '); alive=$([bool](Get-Process -Id $ctx.CurrentPid -ErrorAction SilentlyContinue))")
        $leftDialogs = @(Get-Dialogs $ctx.CurrentPid)
        Add-Check $ctx '取消后无残留弹窗/确认框' ($leftDialogs.Count -eq 0) ("dialogs=$($leftDialogs.Count)")

        $disconnect = Wait-ServerEvent $ctx 'client_disconnected' 4
        $evs = @(Read-ServerEvents $ctx)
        $completeSlow = @($evs | Where-Object { $_.event -eq 'complete' -and $_.slow -eq $true })
        Add-Check $ctx 'HTTP 侧真实观察到客户端提前断开（client_disconnected，发送字节 < 总字节）且慢速请求未 complete' (($null -ne $disconnect) -and ([long]$disconnect.bytes_sent -lt [long]$disconnect.total) -and ($completeSlow.Count -eq 0)) $(if ($disconnect) { "bytes_sent=$($disconnect.bytes_sent)/$($disconnect.total) error=$($disconnect.error)" } else { '未见 client_disconnected 事件' })

        Start-Sleep -Milliseconds 500
        $art = Save-Artifacts $ctx 'after-cancel'
        $files = @($art.files)
        $partFiles = @($files | Where-Object { $_.rel -match '\.part$' })
        $exeFiles = @($files | Where-Object { $_.rel -match '\.exe$' })
        $attDirs = @(); if ($art.attemptsDirExists) { $attDirs = @(Get-ChildItem -LiteralPath (Join-Path $ctx.DataDir 'updates\attempts') -Directory -ErrorAction SilentlyContinue) }
        $chain = @(Get-InstallChainProcesses $ctx)
        Add-Check $ctx '取消后未产生 pending.json / update-result.txt' ((-not $art.pendingExists) -and (-not (Test-Path -LiteralPath (Join-Path $ctx.DataDir 'updates\update-result.txt')))) ("pendingExists=$($art.pendingExists)")
        Add-Check $ctx '取消后本次 attempt 目录已清理、无 .part、无下载的 Setup.exe 残留' (($attDirs.Count -eq 0) -and ($partFiles.Count -eq 0) -and ($exeFiles.Count -eq 0)) ("attemptDirs=$($attDirs.Count); partFiles=$($partFiles.Count); exeFiles=$($exeFiles.Count); files=$(($files | ForEach-Object { $_.rel + ':' + $_.size }) -join ', ')")
        Add-Check $ctx '取消后未启动 wscript/cmd/安装器（下载中取消不进入安装链）' ($chain.Count -eq 0) ("chain=$(($chain | ForEach-Object { $_.name + ':' + $_.pid }) -join ', ')")

        # ---------- 恢复：换正常小体积假安装器（返回0），再次检查→跳过确认→立即更新→完成 → 重启 ----------
        Write-FeedManifest -Ctx $ctx -Payload $fast -Notes 'A2: 取消后恢复，正常快速下载假安装器（返回0）'
        $ok2 = Invoke-CheckAndSkipConfirm $ctx $win
        $s2 = Save-Snapshot $ctx 'available-for-recovery-update' $win
        Add-Check $ctx '取消后可重新点击“检查更新”并再次获得可用更新（立即更新可用）' ($ok2 -and (Test-ButtonEnabled $s2 '立即更新')) ("stage=$(Get-StageText $s2)")

        $dlg = Invoke-ImmediateUpdateAndAckInstall $ctx $win 35
        Add-Check $ctx '恢复后再次点击“立即更新”：完成下载与二次校验，出现“下载并校验完成…自动安装新版本”提示' ($null -ne $dlg) $(if ($dlg) { "dialogTitle=$($dlg.Title) message=$(($dlg.Message -replace "`r?`n", ' / '))" } else { '未出现安装提示对话框' })
        if ($null -ne $dlg) {
            $newApp = Wait-NewApp $ctx 50
            Add-Check $ctx '确认提示后旧 App 退出，安装脚本链启动假安装器并重启新 App 窗口' ($null -ne $newApp) ("newPid=$(if ($newApp) { $newApp.Pid } else { 0 })")
            if ($null -ne $newApp) {
                $fakeLog = Read-TextShared -Path $ctx.FakeLog
                $argOk = ($fakeLog -match 'rc=0') -and ($fakeLog -match '/VERYSILENT') -and ($fakeLog.IndexOf('/DIR=' + $ctx.AppDir, [StringComparison]::OrdinalIgnoreCase) -ge 0) -and ($fakeLog -match '/LOG=')
                Add-Check $ctx '假安装器真实被 cmd 启动并收到 /VERYSILENT、/DIR=隔离目录、/LOG 参数（记录 rc=0）' $argOk ("fakeLog=" + (($fakeLog -replace "`r?`n", ' | ').Trim()))
                $rep = Receive-ReportAfterRestart $ctx $newApp '上次自动升级|安装器报告成功' 10
                $pt = $rep.pageText
                $expectWarn = ($pt -match '安装器报告成功，但当前仍是') -or ($rep.dialogMessage -match '安装器报告成功，但当前仍是')
                Add-Check $ctx ('假安装器返回0且未替换真实 exe（仍 ' + $CurrentVersion + ' < ' + $Version + '）：重启后如实提示“安装器报告成功，但当前仍是…未能确认升级”，不误报成功') ($rep.dialogSeen -and $expectWarn -and ($pt -notmatch '上次自动升级成功')) ("dialogSeen=$($rep.dialogSeen); dialogMessage=$(($rep.dialogMessage -replace "`r?`n", ' / ')); pageHasWarn=$($pt -match '安装器报告成功，但当前仍是')")
                Add-Check $ctx '重启报告处理后 pending.json 已清除、attempts 无残留' ((-not (Test-Path -LiteralPath (Join-Path $ctx.DataDir 'updates\pending.json'))) -and (@(Get-ChildItem -LiteralPath (Join-Path $ctx.DataDir 'updates\attempts') -Directory -ErrorAction SilentlyContinue).Count -eq 0)) ("pendingExists=$(Test-Path -LiteralPath (Join-Path $ctx.DataDir 'updates\pending.json'))")
            }
        }
        Add-Note $ctx ('取消前最大进度=' + $maxPct + '%；取消后按钮与状态见快照。')
    } catch {
        Add-Check $ctx '场景 A 执行未抛异常' $false ([string]$_.Exception.Message)
        Add-Note $ctx ('异常堆栈：' + $_.ScriptStackTrace)
    } finally {
        try { [void](Save-Artifacts $ctx 'finally') } catch { }
        Stop-ScenarioOwned $ctx
    }
    $obj = Complete-Scenario $ctx
    $obj['durationSec'] = [math]::Round($sw.Elapsed.TotalSeconds, 1)
    return $obj
}

# ============================================================================
# 场景 B：清单 sha256 错误 → 更新页失败原因 → 关闭错误弹窗 → 修正清单重试成功安装
# ============================================================================
function Invoke-ScenarioShaRetry {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $ctx = New-Scenario -Name 'B_sha_fail_retry' -Title 'sha256 错误失败提示→按钮恢复→修正清单重试成功（假安装器返回0）'
    try {
        Start-ScenarioServer $ctx
        Write-IsolatedSettings $ctx
        $fast = Set-Payload $ctx 'fast' $script:Fake0
        Write-FeedManifest -Ctx $ctx -Payload $fast -Sha256Override ('0' * 64) -Notes 'B1: 故意写错 sha256'
        [void](Start-App $ctx)
        $win = Wait-MainWindow $ctx 30
        Add-Check $ctx '主窗口出现并可 UIA 读取' ($null -ne $win) ("pid=$($ctx.CurrentPid)")
        if ($null -eq $win) { throw '主窗口未出现' }
        [void](Save-Snapshot $ctx 'start' $win)
        $ok = Invoke-CheckAndSkipConfirm $ctx $win
        Add-Check $ctx '点击“检查更新”并取消确认后显示可用更新，立即更新可用' ($ok) ''
        if ($ok) {
            $clicked = Invoke-UiButton $win '立即更新'
            $failDlg = Wait-Dialog $ctx.CurrentPid '下载/校验|SHA-256|校验.*失败' 25
            $sFail = Save-Snapshot $ctx 'sha-failure-page-with-dialog' $win
            $fa = Join-Text $sFail
            Add-Check $ctx '错误 sha256 下载后失败：更新页 UpdateStatusText 显示校验失败原因、UpdateStageText 显示“阶段：下载失败”' (($fa -match '更新失败：SHA-256 或文件大小校验不通过') -and ($fa -match '阶段：下载失败')) ("stage=$(Get-StageText $sFail)")
            Add-Check $ctx '失败时弹出错误对话框说明下载/校验失败及手动下载地址（Ui.Error）' ($null -ne $failDlg -and $failDlg.Message -match '下载/校验' -and $failDlg.Message -match '失败' -and $failDlg.Message -match '稍后重试') $(if ($failDlg) { "dialogMessage=$(($failDlg.Message -replace "`r?`n", ' / '))" } else { '未检测到失败对话框' })
            if ($null -ne $failDlg) {
                Save-DialogEvidence $ctx 'sha-failure-dialog' $failDlg
                [void](Invoke-DialogButton $failDlg 'Ok')
                [void](Wait-GoneDialogs $ctx.CurrentPid 5)
            }
            Start-Sleep -Milliseconds 400
            $sAfter = Save-Snapshot $ctx 'after-sha-failure-dialog-closed' $win
            Add-Check $ctx '关闭失败弹窗后页面错误原因仍保留，按钮恢复：检查更新/立即更新可用、取消下载禁用，进度条收起' (((Join-Text $sAfter) -match '更新失败：SHA-256 或文件大小校验不通过') -and (Test-ButtonEnabled $sAfter '检查更新') -and (Test-ButtonEnabled $sAfter '立即更新') -and (Test-ButtonDisabled $sAfter '取消下载') -and (@($sAfter.progress).Count -eq 0) -and ([bool](Get-Process -Id $ctx.CurrentPid -ErrorAction SilentlyContinue))) ("buttons=$(($sAfter.buttons | ForEach-Object { $_.name + '=' + $_.enabled }) -join ', ')")
            $art = Save-Artifacts $ctx 'after-sha-failure'
            $files = @($art.files); $aDirs = @(); if ($art.attemptsDirExists) { $aDirs = @(Get-ChildItem -LiteralPath (Join-Path $ctx.DataDir 'updates\attempts') -Directory -ErrorAction SilentlyContinue) }
            $chain = @(Get-InstallChainProcesses $ctx)
            Add-Check $ctx 'sha 校验失败后：无 pending、无残留 attempt/.part、未启动 wscript/cmd/安装器' ((-not $art.pendingExists) -and ($aDirs.Count -eq 0) -and (@($files | Where-Object { $_.rel -match '\.(part|exe)$' }).Count -eq 0) -and ($chain.Count -eq 0) -and (-not (Read-TextShared -Path $ctx.FakeLog))) ("attemptDirs=$($aDirs.Count); files=$(($files | ForEach-Object { $_.rel + ':' + $_.size }) -join ', '); chain=$($chain.Count); fakeLogEmpty=$(-not [bool](Read-TextShared -Path $ctx.FakeLog))")
            Add-Check $ctx '无残留失败/确认弹窗' (@(Get-Dialogs $ctx.CurrentPid).Count -eq 0) ("dialogs=$(@(Get-Dialogs $ctx.CurrentPid).Count)")

            # 修正清单 → 重新检查 → 重试立即更新
            Write-FeedManifest -Ctx $ctx -Payload $fast -Notes 'B2: 修正 sha256 后重试'
            $ok2 = Invoke-CheckAndSkipConfirm $ctx $win
            $s2 = Save-Snapshot $ctx 'available-after-sha-fixed' $win
            Add-Check $ctx '修正清单后重新点击“检查更新”成功拿到可用更新，立即更新恢复可用' ($ok2 -and (Test-ButtonEnabled $s2 '立即更新') -and ((Join-Text $s2) -match '有可用更新')) ''
            if ($ok2) {
                $dlg = Invoke-ImmediateUpdateAndAckInstall $ctx $win 35
                Add-Check $ctx '失败后重试“立即更新”成功：下载/二次校验通过并出现安装提示（不再报校验失败）' ($null -ne $dlg) $(if ($dlg) { "dialogMessage=$(($dlg.Message -replace "`r?`n", ' / '))" } else { '未出现安装提示对话框' })
                if ($null -ne $dlg) {
                    $newApp = Wait-NewApp $ctx 50
                    Add-Check $ctx '重试成功后假安装器被启动（rc=0）并重启新 App' ($null -ne $newApp -and (Read-TextShared -Path $ctx.FakeLog) -match 'rc=0') ("newPid=$(if ($newApp) { $newApp.Pid } else { 0 })")
                    if ($null -ne $newApp) {
                        $rep = Receive-ReportAfterRestart $ctx $newApp '上次自动升级|安装器报告成功' 10
                        Add-Check $ctx ('重试成功后重启报告如实显示“安装器报告成功，但当前仍是 ' + $CurrentVersion + '”（未真实替换 exe），不误报成功') ($rep.dialogSeen -and (($rep.pageText -match '安装器报告成功，但当前仍是') -or ($rep.dialogMessage -match '安装器报告成功，但当前仍是')) -and ($rep.pageText -notmatch '上次自动升级成功')) ("dialogSeen=$($rep.dialogSeen); pageHasWarn=$($rep.pageText -match '安装器报告成功，但当前仍是')")
                    }
                }
            }
        }
    } catch {
        Add-Check $ctx '场景 B 执行未抛异常' $false ([string]$_.Exception.Message)
        Add-Note $ctx ('异常堆栈：' + $_.ScriptStackTrace)
    } finally {
        try { [void](Save-Artifacts $ctx 'finally') } catch { }
        Stop-ScenarioOwned $ctx
    }
    $obj = Complete-Scenario $ctx
    $obj['durationSec'] = [math]::Round($sw.Elapsed.TotalSeconds, 1)
    return $obj
}

# ============================================================================
# 场景 C：假安装器返回 5 → 重启后更新页显示上次自动升级 FAIL 5 报告；再重启不重复弹旧结果
# ============================================================================
function Invoke-ScenarioInstallFail5 {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $ctx = New-Scenario -Name 'C_installer_fail5' -Title '立即更新→假安装器返回5→重启更新页 FAIL 5 报告→再次重启不重复弹旧结果'
    try {
        $foreign = @(Wait-NoForeignGtbox 20)
        if ($foreign.Count -gt 0) {
            $desc = ($foreign | ForEach-Object { "pid=$($_.pid) exe=$($_.exe)" }) -join '; '
            Add-Note $ctx ("本次未执行安装链：检测到其它 GTBox.exe 实例（非本 RunDir）：" + $desc + "。产品 apply-update.cmd 用 tasklist /FI 'IMAGENAME eq GTBox.exe' 等待全机同名进程退出，外部实例会阻塞本隔离场景的安装链；为避免把环境阻塞误判为产品 FAIL，C 记为 UNVERIFIED（真实链路等待见 run 20261218-035947 的 C_installer_fail5 evidence：pending.json 已写入、update.log 仅停在 waiting for GTBox to exit、fake-setup.log 为空）。")
            Write-Utf8File -Path (Join-Path $ctx.EvidenceDir 'blocked-by-foreign-gtbox.json') -Text ([ordered]@{ capturedAt = (Get-Date).ToString('o'); foreign = @($foreign) } | ConvertTo-Json -Depth 5)
            return [ordered]@{ name = $ctx.Name; title = $ctx.Title; status = 'UNVERIFIED'; checks = @(); notes = @($ctx.Notes); evidenceDir = $ctx.EvidenceDir; durationSec = [math]::Round($sw.Elapsed.TotalSeconds, 1) }
        }
        Start-ScenarioServer $ctx
        Write-IsolatedSettings $ctx
        $fast = Set-Payload $ctx 'fast' $script:Fake5
        Write-FeedManifest -Ctx $ctx -Payload $fast -Notes 'C: 假安装器返回 5，验证失败结果在更新页的报告与消费'
        [void](Start-App $ctx)
        $win = Wait-MainWindow $ctx 30
        Add-Check $ctx '主窗口出现并可 UIA 读取' ($null -ne $win) ("pid=$($ctx.CurrentPid)")
        if ($null -eq $win) { throw '主窗口未出现' }
        [void](Save-Snapshot $ctx 'start' $win)
        $ok = Invoke-CheckAndSkipConfirm $ctx $win
        Add-Check $ctx '点击“检查更新”并取消确认后显示可用更新，立即更新可用' ($ok) ''
        if ($ok) {
            $dlg = Invoke-ImmediateUpdateAndAckInstall $ctx $win 35
            Add-Check $ctx '立即更新完成下载/二次校验并出现安装提示' ($null -ne $dlg) ''
            if ($null -ne $dlg) {
                $newApp = Wait-NewApp $ctx 45
                $fl = Read-TextShared -Path $ctx.FakeLog
                $foreignMid = @(Get-ForeignGtboxProcesses)
                $uLogMid = '' ; $ld = Join-Path $ctx.DataDir 'logs'; if (Test-Path -LiteralPath $ld) { foreach ($f in @(Get-ChildItem -LiteralPath $ld -Filter 'update*.log' -ErrorAction SilentlyContinue)) { $uLogMid += (Read-TextShared -Path $f.FullName) } }
                if ($null -eq $newApp -and -not $fl -and $foreignMid.Count -gt 0 -and $uLogMid -match 'waiting for GTBox to exit' -and $uLogMid -notmatch 'installer exit code') {
                    $ctx.StatusOverride = 'UNVERIFIED'
                    Add-Note $ctx ("安装链被外部 GTBox.exe 阻塞（非本 RunDir）：" + (($foreignMid | ForEach-Object { "pid=$($_.pid) exe=$($_.exe)" }) -join '; ') + "；pending.json 已写入且 fake-setup.log 为空，update.log 停在 waiting for GTBox to exit。此为环境并发干扰，不是 FAIL。")
                    Add-Check $ctx '安装链被外部 GTBox.exe 阻塞（环境限制，C 判 UNVERIFIED）' $true ("foreign=" + $foreignMid.Count)
                    [void](Save-Artifacts $ctx 'blocked-by-foreign-gtbox')
                    throw '__ENV_BLOCKED__'
                }
                Add-Check $ctx '假安装器真实被启动，收到 /VERYSILENT、/DIR=隔离目录、/LOG 且记录 rc=5' ($null -ne $newApp -and $fl -match 'rc=5' -and $fl -match '/VERYSILENT' -and $fl.IndexOf('/DIR=' + $ctx.AppDir, [StringComparison]::OrdinalIgnoreCase) -ge 0 -and $fl -match '/LOG=') ("fakeLog=" + (($fl -replace "`r?`n", ' | ').Trim()))
                Add-Check $ctx ('重启前捕获到 pending.json（含版本 ' + $Version + ' 与隔离路径）与 update-result.txt=FAIL 5') (($ctx.CapturedPending -match ('"Version"\s*:\s*"' + [regex]::Escape($Version) + '"')) -and ($ctx.CapturedResult -eq 'FAIL 5')) ("capturedPendingLen=$($ctx.CapturedPending.Length); capturedResult=[$($ctx.CapturedResult)]")
                $updLog = ''
                $logDir = Join-Path $ctx.DataDir 'logs'
                if (Test-Path -LiteralPath $logDir) { foreach ($f in @(Get-ChildItem -LiteralPath $logDir -Filter 'update*.log' -ErrorAction SilentlyContinue)) { $updLog += (Read-TextShared -Path $f.FullName) } }
                Add-Check $ctx 'update.log 记录 installer exit code 5' ($updLog -match 'installer exit code 5') ("updateLogLen=$($updLog.Length)")
                if ($null -ne $newApp) {
                    $rep = Receive-ReportAfterRestart $ctx $newApp '上次自动升级|安装脚本结果|安装器报告成功' 10
                    $pt = $rep.pageText
                    $hasReport = (($pt -match '安装脚本结果：FAIL 5') -and ($pt -match ('上次自动升级到 ' + [regex]::Escape($Version) + ' 失败')) -and ($pt -match ('当前仍是\s*v?' + [regex]::Escape($CurrentVersion) + '(?!\d)')))
                    Add-Check $ctx ('重启后 App 弹出并在更新页显示“上次自动升级到 ' + $Version + ' 失败（安装脚本结果：FAIL 5，当前仍是 v' + $CurrentVersion + '）”报告，不误报成功') ($rep.dialogSeen -and $hasReport -and ($pt -notmatch '上次自动升级成功')) ("dialogSeen=$($rep.dialogSeen); dialogMessage=$(($rep.dialogMessage -replace "`r?`n", ' / ')); pageHasFail5=$($pt -match '安装脚本结果：FAIL 5')")
                    [void](Save-Artifacts $ctx 'after-report-ack')
                    Add-Check $ctx '报告处理后 pending.json 清除、指定 attempt 被清理（无残留 Setup/.part）' ((-not (Test-Path -LiteralPath (Join-Path $ctx.DataDir 'updates\pending.json'))) -and (@(Get-ChildItem -LiteralPath (Join-Path $ctx.DataDir 'updates\attempts') -Directory -ErrorAction SilentlyContinue).Count -eq 0) -and (@(Get-UpdatedLeftFiles $ctx).Count -eq 0)) ''

                    # 第二次重启：旧结果不得重复弹，页面应为默认报告文案
                    $oldPid2 = $ctx.CurrentPid
                    Stop-Process -Id $oldPid2 -Force -ErrorAction SilentlyContinue
                    Start-Sleep -Milliseconds 500
                    [void](Start-App $ctx)
                    $win2 = Wait-MainWindow $ctx 25
                    if ($null -ne $win2) {
                        $dlg2 = Wait-Dialog $ctx.CurrentPid '上次自动升级|安装脚本结果|安装器报告成功' 6
                        $s2 = Save-Snapshot $ctx 'second-restart-no-repeat' $win2
                        $t2 = Join-Text $s2
                        Add-Check $ctx '再次重启：不重复弹旧报告，UpdateLastResultText 回到默认“暂无自动升级记录”，无旧 FAIL 5 文本' (($null -eq $dlg2) -and ($t2 -match '暂无自动升级记录') -and ($t2 -notmatch '安装脚本结果：FAIL 5') -and ($t2 -notmatch '上次自动升级到')) ("dialogCount=$(@(Get-Dialogs $ctx.CurrentPid).Count); hasDefaultReport=$($t2 -match '暂无自动升级记录'); hasOldFail5=$($t2 -match 'FAIL 5')")
                        Add-Check $ctx '再次重启后无旧结果弹窗，页面初始按钮态正常（检查更新可用/立即更新禁用/取消下载禁用）' ((@(Get-Dialogs $ctx.CurrentPid).Count -eq 0) -and (Test-ButtonEnabled $s2 '检查更新') -and (Test-ButtonDisabled $s2 '立即更新') -and (Test-ButtonDisabled $s2 '取消下载')) ''
                    } else { Add-Check $ctx '第二次启动 App 窗口可用' $false '' }
                }
            }
        }
    } catch {
        if ([string]$_.Exception.Message -eq '__ENV_BLOCKED__') {
            Add-Note $ctx 'C 因外部 GTBox.exe 阻塞真实安装链而判 UNVERIFIED；A（假安装器 rc=0 真实链）与 D（FAIL 5 报告解析/展示）分别覆盖两端。'
        } else {
            Add-Check $ctx '场景 C 执行未抛异常' $false ([string]$_.Exception.Message)
            Add-Note $ctx ('异常堆栈：' + $_.ScriptStackTrace)
        }
    } finally {
        try { [void](Save-Artifacts $ctx 'finally') } catch { }
        Stop-ScenarioOwned $ctx
    }
    $obj = Complete-Scenario $ctx
    $obj['durationSec'] = [math]::Round($sw.Elapsed.TotalSeconds, 1)
    return $obj
}

function Get-UpdatedLeftFiles {
    param($Ctx)
    return @(Get-UpdatesFiles $Ctx | Where-Object { $_.rel -match '\.(part|exe|txt)$' -and $_.rel -notmatch '^attempts\\.*update-result\.txt$' })
}

# ============================================================================
# 场景 D：隔离 data 手工注入 pending + attempt/update-result.txt(FAIL 5) → 重启显示；诱饵目录不被误删；再次重启不重复
# ============================================================================
function Invoke-ScenarioPendingInject {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $ctx = New-Scenario -Name 'D_pending_inject' -Title '手工注入 pending + update-result.txt(FAIL 5)：重启显示、不重复、不误删诱饵'
    try {
        Start-ScenarioServer $ctx
        Write-IsolatedSettings $ctx
        $upd = Join-Path $ctx.DataDir 'updates'
        $att = Join-Path $upd 'attempts\feedface000000000000000000000001'
        $decoy = Join-Path $upd 'attempts\decoy00000000000000000000000000002'
        [void](New-Item -ItemType Directory -Path $att, (Join-Path $decoy 'keep'), $upd -Force)
        $marker = Join-Path $att 'update-result.txt'
        Write-Utf8File -Path $marker -Text "FAIL 5`r`n"
        Write-Utf8File -Path (Join-Path $upd 'update-result.txt') -Text "LEGACY-DECOY`r`n"
        Write-Utf8File -Path (Join-Path $decoy 'keep\unrelated.txt') -Text 'do not delete me'
        $pending = [ordered]@{
            Version = $Version; SetupPath = (Join-Path $att ("GTBox-$Version-Setup.exe")); AppDir = $ctx.AppDir
            StartedAt = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds(); AttemptDir = $att; ResultPath = $marker
        }
        Write-Utf8File -Path (Join-Path $upd 'pending.json') -Text ($pending | ConvertTo-Json -Depth 4)
        [void](Save-Artifacts $ctx 'injected-before-start')

        [void](Start-App $ctx)
        $win = Wait-MainWindow $ctx 30
        Add-Check $ctx '主窗口出现并可 UIA 读取' ($null -ne $win) ("pid=$($ctx.CurrentPid)")
        if ($null -eq $win) { throw '主窗口未出现' }
        $rep = Receive-ReportAfterRestart $ctx ([pscustomobject]@{ Pid = $ctx.CurrentPid; Win = $win }) '上次自动升级|安装脚本结果' 10
        $pt = $rep.pageText
        Add-Check $ctx ('注入 pending + attempt 内 update-result.txt=FAIL 5 后启动：弹窗并在更新页显示“安装脚本结果：FAIL 5”“当前仍是 v' + $CurrentVersion + '”') ($rep.dialogSeen -and ($pt -match '安装脚本结果：FAIL 5') -and ($pt -match ('当前仍是\s*v?' + [regex]::Escape($CurrentVersion) + '(?!\d)')) -and ($pt -match ('上次自动升级到 ' + [regex]::Escape($Version) + ' 失败'))) ("dialogSeen=$($rep.dialogSeen); dialogMessage=$(($rep.dialogMessage -replace "`r?`n", ' / ')); pageHasFail5=$($pt -match '安装脚本结果：FAIL 5')")
        Add-Check $ctx '消费后：pending.json 清除、指定 attempt 清除' ((-not (Test-Path -LiteralPath (Join-Path $upd 'pending.json'))) -and (-not (Test-Path -LiteralPath $att)))
        $legacyStill = Test-Path -LiteralPath (Join-Path $upd 'update-result.txt')
        Add-Check $ctx '未误删：与本次 pending 无关的诱饵 attempt 目录及文件仍在；结果未串到 LEGACY-DECOY' ((Test-Path -LiteralPath (Join-Path $decoy 'keep\unrelated.txt')) -and ($pt -notmatch 'LEGACY-DECOY') -and ($rep.dialogMessage -notmatch 'LEGACY-DECOY')) ("decoyKept=$(Test-Path -LiteralPath (Join-Path $decoy 'keep\unrelated.txt')); legacyRootStillExists=$legacyStill")
        Add-Note $ctx ("行为记录：TakePendingReport 消费后 updates 根下旧固定路径 update-result.txt（本次注入的 LEGACY-DECOY）已被清除（UpdateService.ClearPending 无条件删除 legacy 标记，源 L835）；这属于旧格式根标记的常规清理，未影响 pending.ResultPath 指向的 attempt 结果读取。legacyRootStillExists=$legacyStill")

        Stop-Process -Id $ctx.CurrentPid -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 500
        [void](Start-App $ctx)
        $win2 = Wait-MainWindow $ctx 25
        if ($null -ne $win2) {
            $dlg2 = Wait-Dialog $ctx.CurrentPid '上次自动升级|安装脚本结果' 6
            $s2 = Save-Snapshot $ctx 'second-restart-no-repeat' $win2
            $t2 = Join-Text $s2
            Add-Check $ctx '再次重启：旧结果不重复弹，页面回到默认“暂无自动升级记录”' (($null -eq $dlg2) -and ($t2 -match '暂无自动升级记录') -and ($t2 -notmatch 'FAIL 5')) ("dialogs=$(@(Get-Dialogs $ctx.CurrentPid).Count); hasDefaultReport=$($t2 -match '暂无自动升级记录')")
        } else { Add-Check $ctx '第二次启动 App 窗口可用' $false '' }
    } catch {
        Add-Check $ctx '场景 D 执行未抛异常' $false ([string]$_.Exception.Message)
        Add-Note $ctx ('异常堆栈：' + $_.ScriptStackTrace)
    } finally {
        try { [void](Save-Artifacts $ctx 'finally') } catch { }
        Stop-ScenarioOwned $ctx
    }
    $obj = Complete-Scenario $ctx
    $obj['durationSec'] = [math]::Round($sw.Elapsed.TotalSeconds, 1)
    return $obj
}


# ============================================================================
# 场景 E（保守评估，不执行 UI）：锁目录不可用提示。产品锁目录固定解析到每用户真实
# %LOCALAPPDATA%\GTBox（GetFolderPath），不受 GTBOX_DATA_DIR / LOCALAPPDATA 环境变量隔离；
# 强行使它不可写需触碰真实用户目录并会影响其它 GTBox 实例，超出本测试的隔离写权限，记为 UNVERIFIED。
# ============================================================================
function Invoke-ScenarioLockUnavailable {
    # 1.85.24+ 显式测试模式：GTBOX_TEST_MODE=1 + GTBOX_TEST_UPDATE_LOCK_DIR=<隔离路径>，用普通文件占住锁目录名令
    # TryAcquire 的 Directory.CreateDirectory 失败→Degraded。不触碰真实 %LOCALAPPDATA%\GTBox。
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $ctx = New-Scenario -Name 'E_lock_unavailable' -Title 'GTBOX_TEST_MODE+隔离锁目录被占名：手动检查/立即更新出现无法创建更新互斥锁提示且不下载'
    try {
        Start-ScenarioServer $ctx
        Write-IsolatedSettings $ctx
        # 打开启动自动检查：使用本地回环安全源发现可用更新（不弹不安全源确认），使“立即更新”可用，从而覆盖其锁阻断分支。
        $sp = Join-Path $ctx.DataDir 'settings.json'
        $settingsObj = (Read-TextShared -Path $sp) | ConvertFrom-Json
        $settingsObj.UpdateAutoCheck = $true
        Write-Utf8File -Path $sp -Text ($settingsObj | ConvertTo-Json -Depth 6)
        $fast = Set-Payload $ctx 'fast' $script:Fake0
        Write-FeedManifest -Ctx $ctx -Payload $fast -Notes 'E: 锁目录不可用场景，不应发生任何下载'

        # 在隔离目录内创建普通文件占住“锁目录”这个路径（目录名被同路径文件占用）。
        $lockDirPath = Join-Path $ctx.Dir 'blocked-lock-dir'
        Write-Utf8File -Path $lockDirPath -Text 'occupied-to-force-lock-directory-create-failure'
        Add-Check $ctx '隔离测试锁路径已被普通文件占名（未触碰真实 %LOCALAPPDATA%\GTBox）' ((Test-Path -LiteralPath $lockDirPath -PathType Leaf)) ("lockDirPath(occupiedByFile)=$lockDirPath")

        [void](Start-App $ctx -ExtraEnv @{ GTBOX_TEST_MODE = '1'; GTBOX_TEST_UPDATE_LOCK_DIR = $lockDirPath })
        $win = Wait-MainWindow $ctx 30
        Add-Check $ctx '主窗口出现并可 UIA 读取' ($null -ne $win) ("pid=$($ctx.CurrentPid)")
        if ($null -eq $win) { throw '主窗口未出现' }
        [void](Save-Snapshot $ctx 'start' $win)

        # 等启动自动检查（3s 后）发现新版并弹确认；在确认框点“取消”跳过，得到“有可用更新”且立即更新可用。
        $autoDlg = Wait-Dialog $ctx.CurrentPid '发现新版本' 18
        if ($null -ne $autoDlg) {
            Save-DialogEvidence $ctx 'auto-check-new-version-confirm' $autoDlg
            [void](Invoke-DialogButton $autoDlg 'Cancel')
        }
        $availDeadline = (Get-Date).AddSeconds(8); $avail = $false
        while ((Get-Date) -lt $availDeadline) {
            $sn = Get-UiSnapshot $win
            if (((Join-Text $sn) -match '有可用更新') -and (Test-ButtonEnabled $sn '立即更新')) { $avail = $true; break }
            Start-Sleep -Milliseconds 150
        }
        $sAvail = Save-Snapshot $ctx 'available-before-lock-error' $win
        Add-Check $ctx '启动自动检查（回环安全源）已发现可用更新并弹确认；取消确认后立即更新可用（准备验证立即更新的锁阻断）' ($avail -and ($null -ne $autoDlg)) ("autoDialogSeen=$($null -ne $autoDlg); available=$avail; stage=$(Get-StageText $sAvail)")

        $preEvents = @(Read-ServerEvents $ctx)
        $preManifest = @($preEvents | Where-Object { $_.manifest -eq $true }).Count

        # ---- 路径 1：点击“立即更新” ----
        if ($avail) {
            $clickedImm = Invoke-UiButton $win '立即更新'
            $dlgImm = Wait-Dialog $ctx.CurrentPid '无法创建更新互斥锁' 8
            $sImm = Save-Snapshot $ctx 'immediate-update-lock-error-with-dialog' $win
            $immAll = Join-Text $sImm
            $exact = '无法创建更新互斥锁，请检查 %LOCALAPPDATA%\GTBox 目录写权限后重试；本次未开始下载'
            Add-Check $ctx '点击“立即更新”弹出 Ui.Error：“无法创建更新互斥锁，请检查 %LOCALAPPDATA%\GTBox 目录写权限后重试；本次未开始下载”' ($clickedImm -and ($null -ne $dlgImm) -and ($dlgImm.Message -eq $exact)) $(if ($dlgImm) { "dialogTitle=$($dlgImm.Title) message=$(($dlgImm.Message -replace "`r?`n", ' / '))" } else { '未出现锁错误对话框' })
            Add-Check $ctx '立即更新锁阻断：页面 UpdateStatusText=更新失败：<锁提示>、UpdateStageText=阶段：更新不可用（无法创建更新互斥锁）' (($immAll -match ('更新失败：' + [regex]::Escape($exact))) -and ($immAll -match '阶段：更新不可用（无法创建更新互斥锁）')) ("stage=$(Get-StageText $sImm)")
            if ($null -ne $dlgImm) {
                Save-DialogEvidence $ctx 'immediate-update-lock-error-dialog' $dlgImm
                [void](Invoke-DialogButton $dlgImm 'Ok')
                [void](Wait-GoneDialogs $ctx.CurrentPid 5)
            }
            Start-Sleep -Milliseconds 500
            $sImmAfter = Save-Snapshot $ctx 'after-immediate-update-lock-error' $win
            $afterEvents = @(Read-ServerEvents $ctx)
            $afterManifest = @($afterEvents | Where-Object { $_.manifest -eq $true }).Count
            $dlRequests = @($afterEvents | Where-Object { $_.path -like '/fast/*' -or $_.path -like '/slow/*' })
            Add-Check $ctx '立即更新被锁阻断后：无下载请求（HTTP 无 fast/slow 请求，清单请求数未增加）、未开始下载' (($afterManifest -eq $preManifest) -and ($dlRequests.Count -eq 0)) ("manifestBefore=$preManifest manifestAfter=$afterManifest downloadRequests=$($dlRequests.Count)")
            Add-Check $ctx '关闭立即更新锁错误弹窗后：无残留弹窗、旧 App 存活、取消下载禁用、检查更新/立即更新可用（Busy 已释放）' ((@(Get-Dialogs $ctx.CurrentPid).Count -eq 0) -and [bool](Get-Process -Id $ctx.CurrentPid -ErrorAction SilentlyContinue) -and (Test-ButtonDisabled $sImmAfter '取消下载') -and (Test-ButtonEnabled $sImmAfter '检查更新') -and (Test-ButtonEnabled $sImmAfter '立即更新')) ("dialogs=$(@(Get-Dialogs $ctx.CurrentPid).Count); buttons=$(($sImmAfter.buttons | Where-Object { $_.name -in @('检查更新','立即更新','取消下载') } | ForEach-Object { $_.name + '=' + $_.enabled }) -join ', ')")
        }

        # ---- 路径 2：手动检查更新 ----
        $preEvents2 = @(Read-ServerEvents $ctx)
        $preManifest2 = @($preEvents2 | Where-Object { $_.manifest -eq $true }).Count
        $beforeManual = Get-UiSnapshot $win
        $clickedCheck = Invoke-UiButton $win '检查更新'
        $dlg = Wait-Dialog $ctx.CurrentPid '无法创建更新互斥锁' 8
        $sErr = Save-Snapshot $ctx 'manual-check-lock-error-with-dialog' $win
        $errAll = Join-Text $sErr
        $exact2 = '无法创建更新互斥锁，请检查 %LOCALAPPDATA%\GTBox 目录写权限后重试；本次未开始下载'
        Add-Check $ctx '点击“检查更新”弹出 Ui.Error：“无法创建更新互斥锁，请检查 %LOCALAPPDATA%\GTBox 目录写权限后重试；本次未开始下载”' ($clickedCheck -and ($null -ne $dlg) -and ($dlg.Message -eq $exact2)) $(if ($dlg) { "dialogTitle=$($dlg.Title) message=$(($dlg.Message -replace "`r?`n", ' / '))" } else { '未出现锁错误对话框' })
        Add-Check $ctx '手动检查锁阻断：页面显示“更新失败：无法创建更新互斥锁…”与“阶段：更新不可用（无法创建更新互斥锁）”' (($errAll -match ('更新失败：' + [regex]::Escape($exact2))) -and ($errAll -match '阶段：更新不可用（无法创建更新互斥锁）')) ("stage=$(Get-StageText $sErr)")
        if ($null -ne $dlg) {
            Save-DialogEvidence $ctx 'manual-check-lock-error-dialog' $dlg
            [void](Invoke-DialogButton $dlg 'Ok')
            [void](Wait-GoneDialogs $ctx.CurrentPid 5)
        }
        Start-Sleep -Milliseconds 700
        $sAfter = Save-Snapshot $ctx 'after-manual-check-lock-error' $win
        $afterAll = Join-Text $sAfter
        $postEvents = @(Read-ServerEvents $ctx)
        $postManifest = @($postEvents | Where-Object { $_.manifest -eq $true }).Count
        $dlPost = @($postEvents | Where-Object { $_.path -like '/fast/*' -or $_.path -like '/slow/*' })
        Add-Check $ctx '手动检查被锁阻断：未发清单请求（清单请求数不增加）、未发任何下载请求' (($postManifest -eq $preManifest2) -and ($dlPost.Count -eq 0)) ("manifestBefore=$preManifest2 manifestAfter=$postManifest downloadRequests=$($dlPost.Count)")
        Add-Check $ctx '关闭弹窗后 Busy/按钮恢复：检查更新可用、取消下载禁用、无残留弹窗、App 存活；页面保留失败原因与阶段' ((Test-ButtonEnabled $sAfter '检查更新') -and (Test-ButtonDisabled $sAfter '取消下载') -and (@(Get-Dialogs $ctx.CurrentPid).Count -eq 0) -and [bool](Get-Process -Id $ctx.CurrentPid -ErrorAction SilentlyContinue) -and ($afterAll -match '更新失败：无法创建更新互斥锁') -and ($afterAll -match '阶段：更新不可用（无法创建更新互斥锁）') -and ($afterAll -notmatch '阶段：正在检查更新')) ("buttons=$(($sAfter.buttons | Where-Object { $_.name -in @('检查更新','立即更新','取消下载') } | ForEach-Object { $_.name + '=' + $_.enabled }) -join ', '); dialogs=$(@(Get-Dialogs $ctx.CurrentPid).Count)")
        $art = Save-Artifacts $ctx 'after-lock-errors'
        $files = @($art.files)
        $attExists = Test-Path -LiteralPath (Join-Path $ctx.DataDir 'updates\attempts')
        $chain = @(Get-InstallChainProcesses $ctx)
        Add-Check $ctx '锁目录不可用阻断后：不产生 pending、不创建 attempts/任何下载文件（含 .part/Setup）、无 wscript/cmd/安装器进程、fake log 为空' ((-not $art.pendingExists) -and (-not $attExists) -and ($files.Count -eq 0) -and ($chain.Count -eq 0) -and (-not (Read-TextShared -Path $ctx.FakeLog))) ("pendingExists=$($art.pendingExists); attemptsExists=$attExists; updateFiles=$($files.Count); chain=$($chain.Count); fakeLogEmpty=$(-not [bool](Read-TextShared -Path $ctx.FakeLog))")
        Add-Check $ctx '测试锁目录占名文件仍在（未被删除或改写为目录）' ((Test-Path -LiteralPath $lockDirPath -PathType Leaf)) ''
        Add-Check $ctx '真实默认锁目录未被本场景使用/改写（本场景仅写隔离 blocked-lock-dir）' ($lockDirPath.StartsWith($ctx.Dir, [StringComparison]::OrdinalIgnoreCase)) ''
        Add-Note $ctx '说明：1.85.24 显式测试模式 GTBOX_TEST_MODE=1 + GTBOX_TEST_UPDATE_LOCK_DIR 仅替换更新互斥锁目录；用文件占名令 Directory.CreateDirectory 失败→TryAcquire 返回 Degraded。未触碰真实 %LOCALAPPDATA%\GTBox。'
    } catch {
        Add-Check $ctx '场景 E 执行未抛异常' $false ([string]$_.Exception.Message)
        Add-Note $ctx ('异常堆栈：' + $_.ScriptStackTrace)
    } finally {
        try { [void](Save-Artifacts $ctx 'finally') } catch { }
        Stop-ScenarioOwned $ctx
    }
    $obj = Complete-Scenario $ctx
    $obj['durationSec'] = [math]::Round($sw.Elapsed.TotalSeconds, 1)
    return $obj
}


# ============================================================================
# 场景 F：非回环 IPv4 上的 HTTP 自定义更新源（不安全更新源）
#   1) 启动自动检查跳过、无清单请求；2) 手动检查弹“不安全更新源”，取消→无请求；
#   3) 再手动检查→确定→仅清单请求允许发出；安装包 URL 同为 HTTP 非回环 → 不可下载、立即更新禁用、无下载。
# ============================================================================
function Get-LanIPv4Candidate {
    # 选一个本机可绑定的非回环 IPv4（非 127/169.254，Preferred）；优先常见物理网段，跳过明显虚拟网卡。
    $cands = @(Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object {
        $_.IPAddress -notmatch '^(127\.|169\.254\.|0\.)' -and $_.AddressState -eq 'Preferred' -and $_.PrefixOrigin -ne 'WellKnown'
    })
    $ordered = @($cands | Sort-Object @{ Expression = { if ($_.IPAddress -like '192.168.*' -and $_.InterfaceAlias -notmatch 'VirtualBox|VMware|Hyper-V|WSL|vEthernet') { 0 } else { 1 } } }, @{ Expression = { if ($_.InterfaceAlias -match 'VirtualBox|VMware|Hyper-V|WSL|vEthernet|Meta') { 1 } else { 0 } } })
    foreach ($c in $ordered) {
        try {
            $l = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Parse($c.IPAddress), 0)
            $l.Start(); $l.Stop()
            return [pscustomobject]@{ IP = $c.IPAddress; InterfaceAlias = $c.InterfaceAlias; CandidateCount = $cands.Count }
        } catch { }
    }
    return $null
}

function Invoke-ScenarioInsecureFeed {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $ctx = New-Scenario -Name 'F_insecure_http_feed' -Title '非回环 IPv4 HTTP 更新源：自动跳过→手动确认取消/确定→仅清单可查、安装包不可下载'
    try {
        $lan = Get-LanIPv4Candidate
        if ($null -eq $lan) {
            Add-Note $ctx '本机没有可绑定的非回环 IPv4（仅 127/169.254 或绑定失败），F 未执行，记 UNVERIFIED。'
            $ctx.StatusOverride = 'UNVERIFIED'
            Write-Utf8File -Path (Join-Path $ctx.EvidenceDir 'lan-ip-unavailable.txt') -Text ((Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | ForEach-Object { "$($_.IPAddress)`t$($_.InterfaceAlias)`t$($_.AddressState)" }) -join "`n")
            return (Complete-Scenario $ctx)
        }
        Add-Note $ctx "选择本机非回环 IPv4：$($lan.IP)（接口 $($lan.InterfaceAlias)）"
        Start-ScenarioServer $ctx -BindHost $lan.IP
        $ctx.PublicHost = $lan.IP
        Write-IsolatedSettings $ctx
        # 打开启动自动检查，验证其跳过不安全 HTTP 源
        $sp = Join-Path $ctx.DataDir 'settings.json'
        $settingsObj = (Read-TextShared -Path $sp) | ConvertFrom-Json
        $settingsObj.UpdateAutoCheck = $true
        $settingsObj.UpdateFeedUrl = $ctx.FeedUrl
        Write-Utf8File -Path $sp -Text ($settingsObj | ConvertTo-Json -Depth 6)
        $fast = Set-Payload $ctx 'fast' $script:Fake0
        Write-FeedManifest -Ctx $ctx -Payload $fast -Notes 'F: 非回环 HTTP 清单；安装包 URL 也是非回环 HTTP，应被判不可下载'
        Add-Check $ctx '更新源为 HTTP 非回环地址（不是 127/localhost）且安装包 URL 也是 HTTP 非回环' (($ctx.FeedUrl -match ('^http://' + [regex]::Escape($lan.IP) + ':')) -and ($ctx.FeedUrl -notmatch '127\.0\.0\.1|localhost')) ("feedUrl=$($ctx.FeedUrl); lanIp=$($lan.IP)")

        # 探针：本机经该 LAN IP 访问本地 HTTP 源是否可用（防火墙/网络若拦截则如实 UNVERIFIED）
        $reachable = $false; $probeErr = ''
        try {
            $resp = Invoke-WebRequest -Uri $ctx.FeedUrl -UseBasicParsing -TimeoutSec 6
            if ($resp.StatusCode -eq 200) { $reachable = $true }
        } catch { $probeErr = [string]$_.Exception.Message }
        if (-not $reachable) {
            Add-Note $ctx ("本机经非回环 IP 访问本地 HTTP 源失败（可能防火墙/路由限制）：" + $probeErr + "；F 未执行 UI，记 UNVERIFIED。")
            $ctx.StatusOverride = 'UNVERIFIED'
            Write-Utf8File -Path (Join-Path $ctx.EvidenceDir 'lan-feed-unreachable.txt') -Text ("FeedUrl=$($ctx.FeedUrl)`r`nError=$probeErr")
            return (Complete-Scenario $ctx)
        }
        [void](Save-Artifacts $ctx 'probe-before-start')

        [void](Start-App $ctx)
        $win = Wait-MainWindow $ctx 30
        Add-Check $ctx '主窗口出现并可 UIA 读取' ($null -ne $win) ("pid=$($ctx.CurrentPid)")
        if ($null -eq $win) { throw '主窗口未出现' }
        [void](Save-Snapshot $ctx 'start' $win)

        # ---------- 1) 启动自动检查：跳过，不发请求，不弹任何确认/错误 ----------
        $autoDeadline = (Get-Date).AddSeconds(18); $autoSkipped = $false
        while ((Get-Date) -lt $autoDeadline) {
            $sn = Get-UiSnapshot $win
            if ((Join-Text $sn) -match '自动检查已跳过' -and (Join-Text $sn) -match '更新源不是 HTTPS') { $autoSkipped = $true; break }
            Start-Sleep -Milliseconds 200
        }
        Start-Sleep -Milliseconds 600
        $sAuto = Save-Snapshot $ctx 'auto-check-skipped' $win
        $autoAll = Join-Text $sAuto
        $evAuto = @(Read-ServerEvents $ctx)
        $manifestAuto = @($evAuto | Where-Object { $_.manifest -eq $true -and $_.method -eq 'GET' -and $_.status -eq 200 -and $_.path -eq '/gtbox-update.json' -and $_.bytes -gt 100 }).Count
        $dlAuto = @($evAuto | Where-Object { $_.path -like '/fast/*' -or $_.path -like '/slow/*' }).Count
        $dlgAuto = @(Get-Dialogs $ctx.CurrentPid)
        Add-Check $ctx '启动自动检查跳过不安全 HTTP 源：页面显示“自动检查已跳过…更新源不是 HTTPS…”（阶段：自动检查已跳过（不安全更新源）），无弹窗' ($autoSkipped -and ($autoAll -match '自动检查已跳过') -and ($autoAll -match '更新源不是 HTTPS') -and ($autoAll -match '阶段：自动检查已跳过（不安全更新源）') -and ($dlgAuto.Count -eq 0)) ("autoSkipped=$autoSkipped; dialogs=$($dlgAuto.Count); stage=$(Get-StageText $sAuto)")
        Add-Check $ctx '自动检查阶段未向非回环 HTTP 清单发出 Http 清单请求（探针 curl 计数已扣除：脚本探针 1 次，App 自动检查后清单请求仍为 1 次，无下载请求）' (($manifestAuto -eq 1) -and ($dlAuto -eq 0)) ("httpManifestRequests(total incl. probe)=$manifestAuto; downloadRequests=$dlAuto; events=$($evAuto.Count)")
        Add-Check $ctx '自动检查跳过不产生 pending/attempt，无下载文件、无 wscript/cmd/安装器进程' ((-not (Test-Path -LiteralPath (Join-Path $ctx.DataDir 'updates\pending.json'))) -and (-not (Test-Path -LiteralPath (Join-Path $ctx.DataDir 'updates\attempts'))) -and (@(Get-UpdatesFiles $ctx).Count -eq 0) -and (@(Get-InstallChainProcesses $ctx).Count -eq 0)) ("attemptsExists=$(Test-Path -LiteralPath (Join-Path $ctx.DataDir 'updates\attempts'))")

        # ---------- 2) 手动检查 → 弹“不安全更新源” → 取消，无请求 ----------
        $beforeCancelManifest = @($evAuto | Where-Object { $_.manifest -eq $true -and $_.bytes -gt 100 }).Count
        $clicked1 = Invoke-UiButton $win '检查更新'
        $dlg1 = Wait-Dialog $ctx.CurrentPid '不安全的 HTTP' 10
        $dlgOk = $false; $dlgTitleOk = $false; $msgPhraseOk = $false
        if ($null -ne $dlg1) {
            Save-DialogEvidence $ctx 'insecure-feed-check-notice' $dlg1
            $dlgOk = $true
            $dlgTitleOk = ($dlg1.Title -eq '不安全更新源')
            $msgPhraseOk = ($dlg1.Message -match '仅允许继续检查清单') -and ($dlg1.Message -match '安装包下载仍强制 HTTPS') -and ($dlg1.Message -match '点「确定」仅继续检查') -and ($dlg1.Message -match '点「取消」放弃')
        }
        Add-Check $ctx '手动点“检查更新”弹出标题“不安全更新源”的确认框，正文含“仅允许继续检查清单/安装包下载仍强制HTTPS/点「确定」仅继续检查/点「取消」放弃”' ($clicked1 -and $dlgOk -and $dlgTitleOk -and $msgPhraseOk) $(if ($dlg1) { "title=[$($dlg1.Title)]; message=$(($dlg1.Message -replace "`r?`n", ' / '))" } else { '未出现不安全更新源确认框' })
        if ($null -ne $dlg1) { [void](Invoke-DialogButton $dlg1 'Cancel') }
        $cDead = (Get-Date).AddSeconds(6); $cancelSeen = $false
        while ((Get-Date) -lt $cDead) {
            $sn = Get-UiSnapshot $win
            if ((Join-Text $sn) -match '已取消：更新源不是 HTTPS') { $cancelSeen = $true; break }
            Start-Sleep -Milliseconds 150
        }
        Start-Sleep -Milliseconds 700
        $sCancel = Save-Snapshot $ctx 'manual-check-cancelled' $win
        $cancelAll = Join-Text $sCancel
        $evCancel = @(Read-ServerEvents $ctx)
        $manifestCancel = @($evCancel | Where-Object { $_.manifest -eq $true -and $_.bytes -gt 100 }).Count
        Add-Check $ctx '取消“不安全更新源”确认：状态显示“已取消：更新源不是 HTTPS”、阶段“阶段：已取消检查”，无弹窗，App 存活' ($cancelSeen -and ($cancelAll -match '已取消：更新源不是 HTTPS') -and ($cancelAll -match '阶段：已取消检查') -and (@(Get-Dialogs $ctx.CurrentPid).Count -eq 0) -and [bool](Get-Process -Id $ctx.CurrentPid -ErrorAction SilentlyContinue)) ("cancelSeen=$cancelSeen; stage=$(Get-StageText $sCancel)")
        Add-Check $ctx '取消后不发清单请求（清单请求计数不变）、无下载请求' ($manifestCancel -eq $beforeCancelManifest -and (@($evCancel | Where-Object { $_.path -like '/fast/*' -or $_.path -like '/slow/*' }).Count -eq 0)) ("manifestBefore=$beforeCancelManifest manifestAfter=$manifestCancel")
        Add-Check $ctx '取消后按钮恢复：检查更新可用、立即更新禁用、取消下载禁用' ((Test-ButtonEnabled $sCancel '检查更新') -and (Test-ButtonDisabled $sCancel '立即更新') -and (Test-ButtonDisabled $sCancel '取消下载')) ("buttons=$(($sCancel.buttons | Where-Object { $_.name -in @('检查更新','立即更新','取消下载') } | ForEach-Object { $_.name + '=' + $_.enabled }) -join ', ')")

        # ---------- 3) 再次手动检查 → 确定 → 仅清单请求发出；安装包 HTTP 非回环 → 不可下载 ----------
        $clicked2 = Invoke-UiButton $win '检查更新'
        $dlg2 = Wait-Dialog $ctx.CurrentPid '不安全的 HTTP' 10
        if ($null -ne $dlg2) { [void](Invoke-DialogButton $dlg2 'Ok') }
        $uDead = (Get-Date).AddSeconds(12); $unavailableSeen = $false
        while ((Get-Date) -lt $uDead) {
            $sn = Get-UiSnapshot $win
            $t = Join-Text $sn
            if ($t -match '发现新版但不可下载' -and $t -match '安装包地址不是 HTTPS，无法下载' -and $t -match '阶段：无法下载') { $unavailableSeen = $true; break }
            Start-Sleep -Milliseconds 150
        }
        $dlg3 = Wait-Dialog $ctx.CurrentPid '发现新版本 .*安装包地址不是 HTTPS' 8
        $sUnavail = Save-Snapshot $ctx 'insecure-package-unavailable-with-dialog' $win
        $unavailAll = Join-Text $sUnavail
        Add-Check $ctx ('二次手动检查点确定后发出清单请求：解析到新版 ' + $Version + '，但安装包地址非 HTTPS/非回环 → 页面显示“发现新版但不可下载：安装包地址不是 HTTPS，无法下载”、状态“发现新版 ' + $Version + '，但安装包地址不是 HTTPS，无法下载”、阶段“阶段：无法下载（安装包地址不是 HTTPS，无法下载）”') ($clicked2 -and $unavailableSeen -and ($unavailAll -match '发现新版但不可下载：安装包地址不是 HTTPS，无法下载') -and ($unavailAll -match ('发现新版 ' + [regex]::Escape($Version) + '，但安装包地址不是 HTTPS，无法下载')) -and ($unavailAll -match '阶段：无法下载（安装包地址不是 HTTPS，无法下载）')) ("stage=$(Get-StageText $sUnavail); unavailableSeen=$unavailableSeen")
        Add-Check $ctx '不可下载时弹出 Ui.Info 说明清单源/安装包地址并提示安装包下载只允许 HTTPS（本地回环测试除外）' ($null -ne $dlg3 -and $dlg3.Message -match '安装包地址不是 HTTPS，无法下载' -and $dlg3.Message -match '安装包下载只允许 HTTPS（本地回环测试除外）') $(if ($dlg3) { "title=[$($dlg3.Title)]; message=$(($dlg3.Message -replace "`r?`n", ' / '))" } else { '未出现不可下载提示框' })
        if ($null -ne $dlg3) {
            Save-DialogEvidence $ctx 'insecure-package-unavailable-notice' $dlg3
            [void](Invoke-DialogButton $dlg3 'Ok')
            [void](Wait-GoneDialogs $ctx.CurrentPid 5)
        }
        Start-Sleep -Milliseconds 600
        $sFinal = Save-Snapshot $ctx 'after-unavailable-notice-closed' $win
        $finalAll = Join-Text $sFinal
        $evFinal = @(Read-ServerEvents $ctx)
        $manifestFinal = @($evFinal | Where-Object { $_.manifest -eq $true -and $_.bytes -gt 100 -and $_.path -eq '/gtbox-update.json' })
        $dlFinal = @($evFinal | Where-Object { $_.path -like '/fast/*' -or $_.path -like '/slow/*' })
        Add-Check $ctx '确认后仅清单请求被放行（HTTP 清单 GET 共 2 次：探针 1 次 + 确认后 App 手动检查 1 次），无任何安装包下载请求' (($manifestFinal.Count -eq 2) -and ($dlFinal.Count -eq 0)) ("manifestRequestsWithPayload=$($manifestFinal.Count); downloadRequests=$($dlFinal.Count); paths=$(($evFinal | Where-Object { $_.path } | ForEach-Object { $_.path + '@' + $_.t }) -join ' | ')")
        Add-Check $ctx '不可下载后无残留弹窗、App 存活，按钮：立即更新禁用、取消下载禁用、检查更新可用；页面保留不可下载原因与阶段' ((@(Get-Dialogs $ctx.CurrentPid).Count -eq 0) -and [bool](Get-Process -Id $ctx.CurrentPid -ErrorAction SilentlyContinue) -and (Test-ButtonDisabled $sFinal '立即更新') -and (Test-ButtonDisabled $sFinal '取消下载') -and (Test-ButtonEnabled $sFinal '检查更新') -and ($finalAll -match '发现新版但不可下载：安装包地址不是 HTTPS，无法下载') -and ($finalAll -match '阶段：无法下载（安装包地址不是 HTTPS，无法下载）')) ("buttons=$(($sFinal.buttons | Where-Object { $_.name -in @('检查更新','立即更新','取消下载') } | ForEach-Object { $_.name + '=' + $_.enabled }) -join ', '); dialogs=$(@(Get-Dialogs $ctx.CurrentPid).Count)")
        $art = Save-Artifacts $ctx 'insecure-feed-final'
        $files = @($art.files)
        $attExists = Test-Path -LiteralPath (Join-Path $ctx.DataDir 'updates\attempts')
        $chain = @(Get-InstallChainProcesses $ctx)
        Add-Check $ctx '不安全安装包不触发下载/安装链：无 pending、attempts 未创建、updates 无任何文件、无 wscript/cmd/安装器、fake-setup.log 为空' ((-not $art.pendingExists) -and (-not $attExists) -and ($files.Count -eq 0) -and ($chain.Count -eq 0) -and (-not (Read-TextShared -Path $ctx.FakeLog))) ("pendingExists=$($art.pendingExists); attemptsExists=$attExists; updateFiles=$($files.Count); chain=$($chain.Count); fakeLogEmpty=$(-not [bool](Read-TextShared -Path $ctx.FakeLog))")
        Add-Note $ctx ("清单源与安装包地址均为非回环 HTTP（LAN IP=$($lan.IP)）：源=$($ctx.FeedUrl)，安装包=http://$($lan.IP):$($ctx.Port)/fast/GTBox-$Version-Setup.exe。未测试 清单HTTP非回环+安装包HTTPS 的可用分支。")
    } catch {
        if ([string]$_.Exception.Message -eq '__ENV_BLOCKED__') {
            Add-Note $ctx 'F 因环境原因未完成。'
        } else {
            Add-Check $ctx '场景 F 执行未抛异常' $false ([string]$_.Exception.Message)
            Add-Note $ctx ('异常堆栈：' + $_.ScriptStackTrace)
        }
    } finally {
        try { [void](Save-Artifacts $ctx 'finally') } catch { }
        Stop-ScenarioOwned $ctx
    }
    $obj = Complete-Scenario $ctx
    $obj['durationSec'] = [math]::Round($sw.Elapsed.TotalSeconds, 1)
    return $obj
}

# ============================================================================
# 入口：准备公共载荷、场景调度、写结果
# ============================================================================
function Invoke-Main {
    foreach ($d in @($script:RunDir, (Join-Path $script:RunDir 'server'), $script:FakeDir, (Split-Path -Parent $script:SlowPayload))) { [void](New-Item -ItemType Directory -Path $d -Force) }
    Write-Host "RunDir: $($script:RunDir)"
    Build-FakeSetup -Rc 0 -OutExe $script:Fake0
    Build-FakeSetup -Rc 5 -OutExe $script:Fake5
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $buf = New-Object byte[] 4194304
    $rng.GetBytes($buf); $rng.Dispose()
    [IO.File]::WriteAllBytes($script:SlowPayload, $buf)
    Write-Host ("Fake setups built; slow payload 4MiB sha256=" + (Get-FileSha256 -Path $script:SlowPayload))

    $plan = @()
    if ($Scenario -eq 'All') { $plan = @('CancelRecover', 'ShaRetry', 'InstallFail5', 'PendingInject') } else { $plan = @($Scenario) }
    foreach ($name in $plan) {
        Write-Host "=== 场景 $name ==="
        $obj = $null
        switch ($name) {
            'CancelRecover' { $obj = Invoke-ScenarioCancelRecover }
            'ShaRetry' { $obj = Invoke-ScenarioShaRetry }
            'InstallFail5' { $obj = Invoke-ScenarioInstallFail5 }
            'PendingInject' { $obj = Invoke-ScenarioPendingInject }
            'LockUnavailable' { $obj = Invoke-ScenarioLockUnavailable }
            'InsecureFeed' { $obj = Invoke-ScenarioInsecureFeed }
        }
        if ($null -ne $obj) {
            [void]$script:ResultList.Add($obj)
            Write-Host ("==== 场景结果 {0}: {1} ({2}s) ====" -f $obj.name, $obj.status, $obj.durationSec)
        }
    }
    $fail = @($script:ResultList | Where-Object { $_.status -eq 'FAIL' }).Count
    $pass = @($script:ResultList | Where-Object { $_.status -eq 'PASS' }).Count
    $unv = @($script:ResultList | Where-Object { $_.status -eq 'UNVERIFIED' }).Count
    $meta = [ordered]@{
        tool = 'tools/update-ui-interaction-test.ps1'; startedAt = $script:StartedAt.ToString('o'); finishedAt = (Get-Date).ToString('o')
        runDir = $script:RunDir; installSource = $InstallSource; version = $Version; scenarioParam = $Scenario
        appExeSha256 = (Get-FileSha256 -Path (Join-Path $InstallSource 'GTBox.exe'))
        pass = $pass; fail = $fail; unverified = $unv
        scenarios = @($script:ResultList)
    }
    Save-JsonFile -Path (Join-Path $script:RunDir 'result.json') -Object $meta
    try { Save-JsonFile -Path (Join-Path $WorkRoot 'latest-result.json') -Object $meta } catch { }
    Write-Host ("SUMMARY PASS=$pass FAIL=$fail UNVERIFIED=$unv result=" + (Join-Path $script:RunDir 'result.json'))
    if ($fail -gt 0) { return 2 }
    if ($pass -eq 0) { return 3 }
    return 0
}

$rc = 1
try { $rc = Invoke-Main } catch { Write-Host ("FATAL: " + $_.Exception.Message); Write-Host $_.ScriptStackTrace; $rc = 1 }
exit $rc
