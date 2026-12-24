#requires -Version 5.1
<#
GTBox 发布质量门禁：真实 UIA 冒烟（6 个主页面 + 设置页左栏五节真实 Invoke + 36px/溢出规格）。

用法（在仓库根目录）：
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tools\release-ui-smoke\run-release-ui-smoke.ps1
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tools\release-ui-smoke\run-release-ui-smoke.ps1 -ExpectedVersion 1.87.18

说明：
  * 默认 ExePath=H:\Game\Other\GTBox\GTBox.exe，DataDir=H:\File\DeepSeek\gtbox-library-test\data-wiring-visual。
  * DataDir 只作为只读模板；实际运行把模板复制到 %TEMP%\gtbox-release-ui-smoke\<stamp>\data，
    只把该临时副本通过 GTBOX_DATA_DIR 交给本次启动的 GTBox；绝不把真实用户数据/H 数据交给被测进程。
  * 临时副本内：重映射只指向 H 真实 covers 的 CoverPath、关闭启动自动更新检查并把更新源置为回环占位、写入请求的窗口尺寸。
  * 每个主页面单独启动一个自有 PID（GTBOX_NEWFRONT_PAGE=0..5）；只读写自有 PID 的窗口（UIA 按 PID+窗口句柄）；
    检测但不关闭运行前已存在的其他 GTBox。脚本结束时只清理本脚本启动的 PID。
  * 退出码：0=PASS，1=FAIL（包括任何门槛失败/异常/清理失败）。
  * 原始输出：本脚本目录 runs\<stamp>\{console.log,summary.json,summary.txt,page-*.uia.json,settings-section-*.uia.json,app-logs\}。
#>
[CmdletBinding()]
param(
    [string]$ExePath = 'H:\Game\Other\GTBox\GTBox.exe',
    [string]$DataDir = 'H:\File\DeepSeek\gtbox-library-test\data-wiring-visual',
    [string]$OutDir = '',
    [string]$TempRoot = '',
    [int]$WindowWidth = 1100,
    [int]$WindowHeight = 900,
    [string]$ExpectedVersion = '',
    [switch]$KeepTempData,
    [int]$StartupTimeoutSec = 35,
    [int]$PageSettleMs = 1800,
    [int]$SectionSettleMs = 450
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2.0
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
. (Join-Path $PSScriptRoot 'uia-rules.ps1')

if (-not ('GtboxSmokeNative' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class GtboxSmokeNative {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int n);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndAfter, int X, int Y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    public static IntPtr[] WindowsOf(int pid) {
        var list = new List<IntPtr>();
        EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == (uint)pid) list.Add(h); return true; }, IntPtr.Zero);
        return list.ToArray();
    }
    public static string TitleOf(IntPtr h) { var sb = new StringBuilder(512); GetWindowText(h, sb, sb.Capacity); return sb.ToString(); }
}
'@
}
[void][GtboxSmokeNative]::SetProcessDPIAware()

$script:Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$script:StartedAt = Get-Date
$script:Stamp = $script:StartedAt.ToString('yyyyMMdd-HHmmss-fff')
$script:ActionLog = New-Object System.Collections.ArrayList
$script:GlobalChecks = New-Object System.Collections.ArrayList
$script:PageResults = New-Object System.Collections.ArrayList
$script:ResultLines = New-Object System.Collections.ArrayList
$script:OwnedProcesses = New-Object System.Collections.ArrayList
$script:ExpectedDataDir = ''
$script:WorkRoot = ''
$script:WorkData = ''
$script:TempDataRemoved = $false
$script:TempDataRetained = $false
$script:AppLogsDir = ''
$script:AppLogCopied = @()
$script:SourceManifestBefore = $null
$script:SourceManifestAfter = $null
$script:HMetaBefore = @()
$script:HMetaAfter = @()
$script:Fatal = $null
$script:ExitCode = 0
$script:ExistingPidsAtStart = @()
$script:ExeInfo = $null
$script:DataPrep = [ordered]@{}
$script:DataPrep['coverPathsRemapped'] = 0
$script:SourceLogSnapshot = @{}
$script:InFinally = $false

if (-not $OutDir) { $OutDir = Join-Path $PSScriptRoot ("runs\" + $script:Stamp) }
$script:OutDir = [IO.Path]::GetFullPath($OutDir)
if (-not (Test-Path -LiteralPath $script:OutDir)) { [void](New-Item -ItemType Directory -Path $script:OutDir -Force) }
$script:ConsoleLog = Join-Path $script:OutDir 'console.log'
$script:SummaryJson = Join-Path $script:OutDir 'summary.json'
$script:SummaryTxt = Join-Path $script:OutDir 'summary.txt'

function Write-Log {
    param([string]$Message)
    $line = (Get-Date).ToString('HH:mm:ss.fff') + ' ' + $Message
    Write-Host $line
    [IO.File]::AppendAllText($script:ConsoleLog, $line + [Environment]::NewLine, $script:Utf8NoBom)
    [void]$script:ActionLog.Add($line)
}

function Write-ResultLine {
    param([bool]$Ok, [string]$Id, [string]$Detail)
    $tag = 'FAIL'
    if ($Ok) { $tag = 'PASS' }
    $line = "[$tag] $Id :: $Detail"
    Write-Host $line
    [IO.File]::AppendAllText($script:ConsoleLog, $line + [Environment]::NewLine, $script:Utf8NoBom)
    [void]$script:ResultLines.Add($line)
}

function Write-Utf8File {
    param([string]$Path, [string]$Text)
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void](New-Item -ItemType Directory -Path $dir -Force) }
    [IO.File]::WriteAllText($Path, $Text, $script:Utf8NoBom)
}

function Write-JsonFile {
    param([string]$Path, $Object)
    Write-Utf8File -Path $Path -Text (($Object | ConvertTo-Json -Depth 20) + "`n")
}

function Add-GlobalCheck {
    param([string]$Id, [bool]$Ok, [string]$Detail)
    $c = [ordered]@{ id = $Id; ok = $Ok; detail = $Detail; at = (Get-Date).ToString('o') }
    [void]$script:GlobalChecks.Add($c)
    Write-ResultLine -Ok $Ok -Id $Id -Detail $Detail
    return $c
}

function Get-FileSha256 {
    param([string]$Path)
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Get-DirManifest {
    param([string]$Dir)
    $root = [IO.Path]::GetFullPath($Dir).TrimEnd('\')
    $files = @(Get-ChildItem -LiteralPath $root -Recurse -Force -File | Sort-Object FullName)
    $lines = New-Object System.Collections.ArrayList
    [long]$totalBytes = 0
    foreach ($f in $files) {
        $rel = $f.FullName.Substring($root.Length + 1).Replace('\', '/')
        [void]$lines.Add(("{0}`0{1}`0{2}" -f $rel, $f.Length, (Get-FileSha256 $f.FullName)))
        $totalBytes += $f.Length
    }
    $payload = $lines.ToArray() -join "`n"
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes($payload)
        $hash = ($sha.ComputeHash($bytes) | ForEach-Object { $_.ToString('x2') }) -join ''
    } finally { $sha.Dispose() }
    return [ordered]@{ dir = $root; fileCount = $files.Count; bytes = $totalBytes; sha256 = $hash }
}

function Get-HRealDataMetadata {
    $dir = 'H:\Game\Other\GTBox\data'
    $out = @()
    if (-not (Test-Path -LiteralPath $dir -PathType Container)) { return $out }
    foreach ($name in @('settings.json', 'library.json', 'glossary.json', 'tags.json', 'settings.json.lock', 'library.json.lock')) {
        $p = Join-Path $dir $name
        if (Test-Path -LiteralPath $p -PathType Leaf) {
            $it = Get-Item -LiteralPath $p -Force
            $out += [ordered]@{ file = $name; length = [long]$it.Length; lastWriteUtc = $it.LastWriteTimeUtc.ToString('o') }
        }
    }
    return $out
}

function Get-MainWindow {
    param([int]$TargetPid, [double]$TimeoutSec)
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $TimeoutSec) {
        $procObj = Get-Process -Id $TargetPid -ErrorAction SilentlyContinue
        if ($null -eq $procObj -or $procObj.HasExited) { throw "被测进程在等待主窗口时已退出 (pid=$TargetPid)" }
        foreach ($h in [GtboxSmokeNative]::WindowsOf($TargetPid)) {
            if (-not [GtboxSmokeNative]::IsWindowVisible($h)) { continue }
            $r = New-Object GtboxSmokeNative+RECT
            if (-not [GtboxSmokeNative]::GetWindowRect($h, [ref]$r)) { continue }
            $w = $r.Right - $r.Left; $hgt = $r.Bottom - $r.Top
            if ($w -ge 600 -and $hgt -ge 400) {
                $title = [GtboxSmokeNative]::TitleOf($h)
                # Round106：测试数据夹具仍含旧工程，首次启动会弹迁移确认；门禁选择暂不迁移，迁移真机验收另行见 library-r106。
                if ($title -like '*旧翻译工程迁移确认*') {
                    try {
                        $dlg = [System.Windows.Automation.AutomationElement]::FromHandle($h)
                        $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, '暂不迁移')
                        $btn = $dlg.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
                        if ($null -ne $btn) {
                            $inv = $btn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
                            $inv.Invoke()
                        }
                    } catch { }
                    continue
                }
                if ($title -like '*GTBox*') { return $h }
            }
        }
        Start-Sleep -Milliseconds 200
    }
    throw "等待 GTBox 主窗口超时 (pid=$TargetPid, ${TimeoutSec}s)"
}

function Get-WindowRectangle {
    param([IntPtr]$Hwnd)
    $r = New-Object GtboxSmokeNative+RECT
    if (-not [GtboxSmokeNative]::GetWindowRect($Hwnd, [ref]$r)) { throw "GetWindowRect 失败 hwnd=$Hwnd" }
    return [ordered]@{ left = $r.Left; top = $r.Top; right = $r.Right; bottom = $r.Bottom; width = ($r.Right - $r.Left); height = ($r.Bottom - $r.Top) }
}

function Wait-UiaStable {
    param($Win, [int]$MinWaitMs = 0, [int]$TimeoutMs = 8000)
    if ($MinWaitMs -gt 0) { Start-Sleep -Milliseconds $MinWaitMs }
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $last = -1; $stable = 0
    while ($sw.ElapsedMilliseconds -lt $TimeoutMs) {
        try { $n = $Win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition).Count } catch { $n = -1 }
        if ($n -gt 4 -and $n -eq $last) { $stable++ } else { $stable = 0 }
        if ($stable -ge 2) { return $n }
        $last = $n
        Start-Sleep -Milliseconds 250
    }
    return $last
}

function Set-MainWindowGeometry {
    param([IntPtr]$Hwnd, [int]$Width, [int]$Height)
    $work = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    $x = 60; $y = 60
    if ($work.Width -lt ($Width + 120) -or $work.Height -lt ($Height + 120)) {
        $x = [math]::Max(0, [int](($work.Width - $Width) / 2))
        $y = [math]::Max(0, [int](($work.Height - $Height) / 2))
    }
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $last = $null
    while ($sw.ElapsedMilliseconds -lt 5000) {
        # SWP_NOZORDER(0x4) | SWP_NOACTIVATE(0x10)
        [void][GtboxSmokeNative]::SetWindowPos($Hwnd, [IntPtr]::Zero, $x, $y, $Width, $Height, 0x14)
        Start-Sleep -Milliseconds 250
        $last = Get-WindowRectangle -Hwnd $Hwnd
        if ($last.width -eq $Width -and $last.height -eq $Height) { return $last }
    }
    [void][GtboxSmokeNative]::SetWindowPos($Hwnd, [IntPtr]::Zero, $x, $y, $Width, $Height, 0x14)
    Start-Sleep -Milliseconds 300
    return (Get-WindowRectangle -Hwnd $Hwnd)
}

function Get-UiaSnapshot {
    param($Win, [IntPtr]$Hwnd, [int]$ProcId, [int]$Page, $SectionIndex = $null, [string]$SectionName = '')
    $elements = New-Object System.Collections.ArrayList
    $all = $Win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    foreach ($e in $all) {
        try {
            $cur = $e.Current
            $wr = $cur.BoundingRectangle
            $x = [double]$wr.X; $y = [double]$wr.Y; $w = [double]$wr.Width; $h = [double]$wr.Height
            $valid = $true
            if ([double]::IsInfinity($x) -or [double]::IsNaN($x) -or [double]::IsInfinity($y) -or [double]::IsNaN($y) -or
                [double]::IsInfinity($w) -or [double]::IsNaN($w) -or [double]::IsInfinity($h) -or [double]::IsNaN($h)) { $valid = $false }
            if (-not $valid) { $x = 0; $y = 0; $w = 0; $h = 0 }
            $ctName = ([string]$cur.ControlType.ProgrammaticName) -replace '^ControlType\.', ''
            $val = $null
            if ($ctName -in @('Edit', 'ComboBox', 'Document')) {
                try {
                    $vp = $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
                    if ($vp) { $val = [string]$vp.Current.Value }
                } catch { }
            }
            [void]$elements.Add([ordered]@{
                ct = $ctName; name = [string]$cur.Name; aid = [string]$cur.AutomationId; cls = [string]$cur.ClassName
                enabled = [bool]$cur.IsEnabled; offscreen = [bool]$cur.IsOffscreen; rectValid = $valid
                x = [math]::Round($x, 2); y = [math]::Round($y, 2); w = [math]::Round($w, 2); h = [math]::Round($h, 2)
                value = $val
            })
        } catch { }
    }
    $rect = Get-WindowRectangle -Hwnd $Hwnd
    return [ordered]@{
        capturedAt = (Get-Date).ToString('o'); page = $Page; sectionIndex = $SectionIndex; sectionName = $SectionName
        pid = $ProcId; hwnd = ('0x' + $Hwnd.ToInt64().ToString('X')); title = [string]$Win.Current.Name
        windowRect = $rect; elementCount = $elements.Count; elements = @($elements.ToArray())
    }
}

function Get-GeometrySummary {
    param($Geometry)
    return [ordered]@{
        ok = $Geometry.ok; visibleCount = $Geometry.visibleCount; byType = $Geometry.byType
        checkedControls = $Geometry.checkedControls; standardControls = $Geometry.standardControls; standardByType = $Geometry.standardByType
        exceptionCounts = $Geometry.exceptionCounts; violations = $Geometry.violations; overflow = $Geometry.overflow
        scrollbarComponentsExcluded = $Geometry.scrollbarComponentsExcluded
    }
}

function Add-OwnedProcess {
    param($Process)
    $entry = [ordered]@{ pid = $Process.Id; hwnd = ''; page = $null; startedAt = (Get-Date).ToString('o'); exited = $false; exitCode = $null; stopReason = '' }
    [void]$script:OwnedProcesses.Add($entry)
    return $entry
}

function Stop-OwnedProcess {
    param($ProcEntry, [string]$Reason = 'capture-complete')
    if ($null -eq $ProcEntry) { return }
    $ownedPid = [int]$ProcEntry.pid
    $p = Get-Process -Id $ownedPid -ErrorAction SilentlyContinue
    if ($null -eq $p -or $p.HasExited) {
        $ProcEntry.exited = $true
        return
    }
    try { Stop-Process -Id $ownedPid -Force -ErrorAction SilentlyContinue } catch { }
    try { [void]$p.WaitForExit(5000) } catch { }
    $p2 = Get-Process -Id $ownedPid -ErrorAction SilentlyContinue
    if ($null -ne $p2 -and -not $p2.HasExited) {
        # 只清理本脚本启动的 PID 及其子进程。
        try { & taskkill.exe /PID $ownedPid /T /F 2>$null | Out-Null } catch { }
        Start-Sleep -Milliseconds 300
        $p2 = Get-Process -Id $ownedPid -ErrorAction SilentlyContinue
    }
    if ($null -eq $p2 -or $p2.HasExited) { $ProcEntry.exited = $true; $ProcEntry.stopReason = $Reason }
    else { $ProcEntry.exited = $false; $ProcEntry.stopReason = $Reason + ' (still-running)' }
}

function Start-GtboxPage {
    param([int]$Page)
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $script:ExeInfo.path
    $psi.WorkingDirectory = Split-Path -Parent $script:ExeInfo.path
    $psi.UseShellExecute = $false
    $psi.EnvironmentVariables['GTBOX_DATA_DIR'] = $script:WorkData
    $psi.EnvironmentVariables['GTBOX_NEWFRONT_PAGE'] = [string]$Page
    $psi.EnvironmentVariables['GTBOX_NEWFRONT_SETTINGS_SECTION'] = '0'
    $swStart = [Diagnostics.Stopwatch]::StartNew()
    $proc = [Diagnostics.Process]::Start($psi)
    if ($null -eq $proc) { throw "Process.Start 返回 null (page=$Page)" }
    $entry = Add-OwnedProcess -Process $proc
    $entry.page = $Page
    try {
        $hwnd = Get-MainWindow -TargetPid $proc.Id -TimeoutSec $StartupTimeoutSec
        $entry.hwnd = ('0x' + $hwnd.ToInt64().ToString('X'))
        $rect = Set-MainWindowGeometry -Hwnd $hwnd -Width $WindowWidth -Height $WindowHeight
        $win = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
        $count = Wait-UiaStable -Win $win -MinWaitMs $PageSettleMs -TimeoutMs ([math]::Max(8000, $StartupTimeoutSec * 1000))
        # 启动后窗口可能被应用持久化尺寸再次覆盖，稳定后再校准一次。
        $rect2 = Set-MainWindowGeometry -Hwnd $hwnd -Width $WindowWidth -Height $WindowHeight
        if ($rect2.width -ne $rect.width -or $rect2.height -ne $rect.height) {
            Start-Sleep -Milliseconds 500
            [void](Wait-UiaStable -Win $win -MinWaitMs 300 -TimeoutMs 5000)
        }
        return [ordered]@{ Process = $proc; Entry = $entry; Hwnd = $hwnd; Window = $win; WindowRect = (Get-WindowRectangle -Hwnd $hwnd); StartupMs = [int]$swStart.ElapsedMilliseconds; StableElements = $count }
    } catch {
        Stop-OwnedProcess -ProcEntry $entry -Reason 'startup-failed'
        throw
    }
}

function Invoke-SettingsSection {
    param($Window, [string]$Name)
    $all = $Window.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    $target = $null
    foreach ($e in $all) {
        try {
            if ($e.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button -and [string]$e.Current.Name -eq $Name) {
                $r = $e.Current.BoundingRectangle
                if ($r.X -lt ($script:WorkWinRect.left + 380) -and $r.Y -gt ($script:WorkWinRect.top + 160)) { $target = $e; break }
            }
        } catch { }
    }
    if ($null -eq $target) { throw "未找到设置左栏按钮：$Name" }
    if (-not $target.Current.IsEnabled) { throw "设置左栏按钮不可用：$Name" }
    $pattern = $target.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
    $pattern.Invoke()
    return $true
}

function Get-PageDefinition {
    param([int]$Page)
    switch ($Page) {
        0 { return @{ key = 'library'; label = '游戏库' } }
        1 { return @{ key = 'translation'; label = '翻译中心' } }
        2 { return @{ key = 'glossary'; label = '术语表' } }
        3 { return @{ key = 'toolbox'; label = '工具箱' } }
        4 { return @{ key = 'settings'; label = '设置' } }
        5 { return @{ key = 'update-about'; label = '更新与关于' } }
        default { throw "bad page $Page" }
    }
}

function Copy-NewAppLogs {
    $srcLogs = Join-Path $script:WorkData 'logs'
    if (-not (Test-Path -LiteralPath $srcLogs -PathType Container)) { return }
    $dst = Join-Path $script:OutDir 'app-logs'
    $copied = New-Object System.Collections.ArrayList
    foreach ($f in @(Get-ChildItem -LiteralPath $srcLogs -File -ErrorAction SilentlyContinue)) {
        $before = $script:SourceLogSnapshot[$f.Name]
        $changed = $true
        if ($null -ne $before -and [long]$before.length -eq [long]$f.Length -and [string]$before.lastWriteUtc -eq $f.LastWriteTimeUtc.ToString('o')) { $changed = $false }
        if ($changed -and $f.Length -gt 0) {
            if (-not (Test-Path -LiteralPath $dst)) { [void](New-Item -ItemType Directory -Path $dst -Force) }
            $target = Join-Path $dst $f.Name
            Copy-Item -LiteralPath $f.FullName -Destination $target -Force
            [void]$copied.Add([ordered]@{ name = $f.Name; bytes = [long]$f.Length; path = $target })
        }
    }
    $script:AppLogCopied = @($copied.ToArray())
}

function Get-AllChecks {
    $all = New-Object System.Collections.ArrayList
    foreach ($c in $script:GlobalChecks) { [void]$all.Add([ordered]@{ area = 'global'; id = $c.id; ok = $c.ok; detail = $c.detail }) }
    foreach ($p in $script:PageResults) {
        foreach ($c in @($p.checks)) { [void]$all.Add([ordered]@{ area = ("page-" + $p.page); id = $c.id; ok = $c.ok; detail = $c.detail }) }
        if ($p.Contains('settingsSections')) {
            foreach ($s in @($p.settingsSections)) {
                foreach ($c in @($s.checks)) { [void]$all.Add([ordered]@{ area = ("settings-section-" + $s.index); id = $c.id; ok = $c.ok; detail = $c.detail }) }
            }
        }
    }
    return @($all.ToArray())
}

$script:RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$script:GitHead = ''
try {
    $gitOut = & git.exe -C $script:RepoRoot rev-parse HEAD 2>$null
    if ($LASTEXITCODE -eq 0 -and $gitOut) { $script:GitHead = ([string]($gitOut | Select-Object -First 1)).Trim() }
} catch { }

try {
    Write-Log "GTBox 发布 UIA 冒烟开始 stamp=$($script:Stamp) PowerShell=$($PSVersionTable.PSVersion) STA=$([System.Threading.Thread]::CurrentThread.GetApartmentState())"
    Write-Log "参数：ExePath=$ExePath DataDir=$DataDir OutDir=$($script:OutDir) Window=${WindowWidth}x${WindowHeight} ExpectedVersion=$ExpectedVersion"

    # ---------- 1. 预检 ----------
    if (-not (Test-Path -LiteralPath $ExePath -PathType Leaf)) { throw "ExePath 不存在：$ExePath" }
    $exeFull = [IO.Path]::GetFullPath((Resolve-Path -LiteralPath $ExePath).ProviderPath)
    $vi = [Diagnostics.FileVersionInfo]::GetVersionInfo($exeFull)
    $mVer = [regex]::Match([string]$vi.FileVersion, '^(\d+\.\d+\.\d+)')
    $dispVer = ''
    if ($mVer.Success) { $dispVer = $mVer.Groups[1].Value }
    if (-not $dispVer -and $vi.ProductMajorPart -gt 0) { $dispVer = "$($vi.ProductMajorPart).$($vi.ProductMinorPart).$($vi.ProductBuildPart)" }
    $fi = Get-Item -LiteralPath $exeFull
    $script:ExeInfo = [ordered]@{
        path = $exeFull; size = [long]$fi.Length; lastWriteUtc = $fi.LastWriteTimeUtc.ToString('o'); fileVersion = [string]$vi.FileVersion
        productVersion = [string]$vi.ProductVersion; displayVersion = $dispVer; sha256 = (Get-FileSha256 $exeFull)
    }
    [void](Add-GlobalCheck -Id 'preflight-exe' -Ok $true -Detail ("{0} version={1} product={2} bytes={3} sha256={4}" -f $exeFull, $vi.FileVersion, $vi.ProductVersion, $fi.Length, $script:ExeInfo.sha256))
    if ($ExpectedVersion) {
        $verOk = ([string]$vi.FileVersion).StartsWith($ExpectedVersion) -or ([string]$vi.ProductVersion).StartsWith($ExpectedVersion)
        [void](Add-GlobalCheck -Id 'preflight-expected-version' -Ok $verOk -Detail ("expected={0} actualFile={1} actualProduct={2}" -f $ExpectedVersion, $vi.FileVersion, $vi.ProductVersion))
    }
    if (-not (Test-Path -LiteralPath $DataDir -PathType Container)) { throw "DataDir 模板目录不存在：$DataDir" }
    $dataSrc = [IO.Path]::GetFullPath((Resolve-Path -LiteralPath $DataDir).ProviderPath).TrimEnd('\')
    if ($dataSrc.Length -le 3) { throw "拒绝把盘符根目录当作 DataDir 模板：$dataSrc" }
    [void](Add-GlobalCheck -Id 'preflight-data-template' -Ok $true -Detail ("只读模板 DataDir={0}" -f $dataSrc))
    if (-not ($WindowWidth -ge 1100 -and $WindowHeight -ge 720)) { throw "窗口尺寸低于 GTBox MinWidth/MinHeight：${WindowWidth}x${WindowHeight}" }

    $existing = @(Get-Process -Name GTBox -ErrorAction SilentlyContinue)
    $script:ExistingPidsAtStart = @($existing | ForEach-Object { [int]$_.Id })
    if ($script:ExistingPidsAtStart.Count -gt 0) {
        Write-Log ("注意：启动前已有其他 GTBox 进程 PID={0}；脚本不会依赖、激活或关闭它们，只通过自有 PID+句柄定位。" -f ($script:ExistingPidsAtStart -join ','))
    } else {
        Write-Log '启动前未检测到其他 GTBox 进程。'
    }
    $script:HMetaBefore = @(Get-HRealDataMetadata)
    Write-Log ("H 真实数据仅做顶层元数据探针（不读取内容、不写入）：顶层文件元数据条目={0}" -f $script:HMetaBefore.Count)

    # ---------- 2. 隔离副本准备 ----------
    $tempBase = $TempRoot
    if (-not $tempBase) { $tempBase = Join-Path ([IO.Path]::GetTempPath()) 'gtbox-release-ui-smoke' }
    $tempBase = [IO.Path]::GetFullPath($tempBase)
    $script:WorkRoot = Join-Path $tempBase $script:Stamp
    $script:WorkData = Join-Path $script:WorkRoot 'data'
    $script:ExpectedDataDir = $script:WorkData
    $sep = [IO.Path]::DirectorySeparatorChar
    if ($dataSrc.TrimEnd('\') -ieq $script:WorkData.TrimEnd('\')) { throw '隔离副本路径不得等于模板目录' }
    if (($script:WorkData + '\').StartsWith($dataSrc + '\', [StringComparison]::OrdinalIgnoreCase)) { throw '隔离副本不得创建在 DataDir 模板内' }
    if ([IO.Path]::GetFullPath($script:OutDir).StartsWith($dataSrc + '\', [StringComparison]::OrdinalIgnoreCase)) { throw '输出目录不得在 DataDir 模板内' }
    if (Test-Path -LiteralPath $script:WorkRoot) { throw "临时工作目录已存在：$($script:WorkRoot)" }
    [void](New-Item -ItemType Directory -Path $script:WorkRoot -Force)
    Write-Log "创建隔离临时目录：$($script:WorkRoot)（仅临时副本进入 GTBOX_DATA_DIR）"

    if (-not $script:SourceManifestBefore) {
        $script:SourceManifestBefore = Get-DirManifest -Dir $dataSrc
        Write-Log ("模板源哈希（复制前）：files={0} bytes={1} sha256={2}" -f $script:SourceManifestBefore.fileCount, $script:SourceManifestBefore.bytes, $script:SourceManifestBefore.sha256)
    }
    $rcPsi = New-Object System.Diagnostics.ProcessStartInfo
    $rcPsi.FileName = 'robocopy.exe'
    $rcPsi.Arguments = '"{0}" "{1}" /E /COPY:DAT /DCOPY:DAT /R:1 /W:1 /NFL /NDL /NJH /NJS /NP' -f $dataSrc, $script:WorkData
    $rcPsi.UseShellExecute = $false
    $rcPsi.CreateNoWindow = $true
    $rcPsi.RedirectStandardOutput = $true
    $rcPsi.RedirectStandardError = $true
    $rc = [Diagnostics.Process]::Start($rcPsi)
    $rcOut = $rc.StandardOutput.ReadToEnd()
    $rcErr = $rc.StandardError.ReadToEnd()
    $rc.WaitForExit()
    if ($rc.ExitCode -ge 8) { throw ("robocopy 复制失败 exit={0} stderr={1} stdout={2}" -f $rc.ExitCode, $rcErr, $rcOut) }
    Write-Log ("robocopy 复制隔离副本完成 exit={0}" -f $rc.ExitCode)
    [void](Add-GlobalCheck -Id 'isolated-data-copy' -Ok $true -Detail ("copied to temp dir '{0}' (robocopy exit {1}); template '{2}' is never passed as GTBOX_DATA_DIR" -f $script:WorkData, $rc.ExitCode, $dataSrc))

    # 2a. 重映射临时 library.json 中指向 H 真实 covers 的绝对路径
    $coverDest = Join-Path $script:WorkData 'covers'
    $libPath = Join-Path $script:WorkData 'library.json'
    if (Test-Path -LiteralPath $libPath) {
        $libText = [IO.File]::ReadAllText($libPath, $script:Utf8NoBom)
        $beforeCount = [regex]::Matches($libText, '(?i)H:(?:\\\\|/)Game(?:\\\\|/)Other(?:\\\\|/)GTBox').Count
        $libText = $libText.Replace('H:\\Game\\Other\\GTBox\\data\\covers\\', ($coverDest + '\').Replace('\', '\\'))
        $libText = $libText.Replace('H:\Game\Other\GTBox\data\covers\', ($coverDest + '\'))
        $libText = $libText.Replace('H:/Game/Other/GTBox/data/covers/', ($coverDest + '/').Replace('\', '/'))
        [IO.File]::WriteAllText($libPath, $libText, $script:Utf8NoBom)
        $afterCount = [regex]::Matches($libText, '(?i)H:(?:\\\\|/)Game(?:\\\\|/)Other(?:\\\\|/)GTBox').Count
        if ($afterCount -gt 0) { throw "临时 library.json 仍残留 $afterCount 处 H 盘真实路径，拒绝继续运行以避免触碰 H 数据" }
        $script:DataPrep['coverPathsRemapped'] = $beforeCount
        Write-Log ("临时副本 library.json：H 真实 covers 路径重映射 {0} 处，残留 {1}" -f $beforeCount, $afterCount)
    }

    # 2b. 临时 settings.json：关闭启动自动更新检查，更新源指向回环占位；写入请求窗口尺寸
    $settingsPath = Join-Path $script:WorkData 'settings.json'
    $origAutoCheck = $null; $origFeed = ''
    if (Test-Path -LiteralPath $settingsPath) {
        $settingsText = [IO.File]::ReadAllText($settingsPath, $script:Utf8NoBom)
        $settings = $settingsText | ConvertFrom-Json
        $origAutoCheck = $settings.UpdateAutoCheck
        $origFeed = [string]$settings.UpdateFeedUrl
        $settings.UpdateAutoCheck = $false
        $settings.UpdateFeedUrl = 'http://127.0.0.1:9/gtbox-release-ui-smoke-update-feed-disabled.json'
        $settings.WindowWidth = $WindowWidth
        $settings.WindowHeight = $WindowHeight
        [IO.File]::WriteAllText($settingsPath, (($settings | ConvertTo-Json -Depth 30) + "`n"), $script:Utf8NoBom)
        $checkSettings = ([IO.File]::ReadAllText($settingsPath, $script:Utf8NoBom) | ConvertFrom-Json)
        if ($checkSettings.UpdateAutoCheck -ne $false -or ([string]$checkSettings.UpdateFeedUrl) -notlike 'http://127.0.0.1:9/*') { throw '临时 settings.json 未能关闭启动自动更新检查，拒绝运行' }
        $script:DataPrep['autoUpdateCheckOriginal'] = $origAutoCheck
        $script:DataPrep['autoUpdateCheckForced'] = $false
        $script:DataPrep['updateFeedForced'] = [string]$checkSettings.UpdateFeedUrl
        $script:DataPrep['windowSizeWritten'] = @{ width = $WindowWidth; height = $WindowHeight }
        $script:DataPrep['libraryFixtureNote'] = 'CoverPath in isolated copy remapped to isolated covers; H real data is never opened as data dir'
    }
    $srcLogs = Join-Path $script:WorkData 'logs'
    if (Test-Path -LiteralPath $srcLogs -PathType Container) {
        foreach ($f in @(Get-ChildItem -LiteralPath $srcLogs -File -ErrorAction SilentlyContinue)) {
            $script:SourceLogSnapshot[$f.Name] = @{ length = [long]$f.Length; lastWriteUtc = $f.LastWriteTimeUtc.ToString('o') }
        }
    }
    [void](Add-GlobalCheck -Id 'isolated-fixture-prepared' -Ok $true -Detail ("GTBOX_DATA_DIR={0}; covers_remapped={1}; autoUpdateCheck={2}->false; updateFeed={3}; requested_window={4}x{5}" -f $script:WorkData, $script:DataPrep['coverPathsRemapped'], $origAutoCheck, $script:DataPrep['updateFeedForced'], $WindowWidth, $WindowHeight))

    # ---------- 3. 逐页真实启动 + 采集 ----------
    $allNames = @('翻译引擎', '运行参数', '数据与备份', '外观与字体', '本地服务')
    for ($pageNo = 0; $pageNo -le 5; $pageNo++) {
        $pd = Get-PageDefinition -Page $pageNo
        $pageObj = [ordered]@{
            page = $pageNo; key = $pd.key; label = $pd.label; verdict = 'FAIL'; title = ''; pid = $null; hwnd = ''
            startupMs = 0; totalElements = 0; visibleCount = 0; windowRect = $null; rawFile = ''
            geometry = $null; checks = @(); error = $null; startedAt = (Get-Date).ToString('o'); finishedAt = $null
        }
        $launch = $null
        $pageChecks = New-Object System.Collections.ArrayList
        $captureLog = ''
        try {
            Write-Log ("----- 启动 page-{0} ({1})，GTBOX_NEWFRONT_PAGE={0}，自有 PID 启动 -----" -f $pageNo, $pd.label)
            $launch = Start-GtboxPage -Page $pageNo
            $pageObj.pid = $launch.Process.Id
            $pageObj.hwnd = ('0x' + $launch.Hwnd.ToInt64().ToString('X'))
            $pageObj.startupMs = $launch.StartupMs
            $script:WorkWinRect = $launch.WindowRect
            $snap = Get-UiaSnapshot -Win $launch.Window -Hwnd $launch.Hwnd -ProcId $launch.Process.Id -Page $pageNo -SectionIndex $null -SectionName ''
            $rawPath = Join-Path $script:OutDir ("page-{0}.uia.json" -f $pageNo)
            Write-JsonFile -Path $rawPath -Object $snap
            $pageObj.rawFile = $rawPath
            $pageObj.title = $snap.title
            $pageObj.totalElements = $snap.elementCount
            $pageObj.windowRect = $snap.windowRect
            $geom = Get-UiaSnapshotGeometry -Snapshot $snap
            $pageObj.geometry = Get-GeometrySummary -Geometry $geom
            $pageObj.visibleCount = $geom.visibleCount
            $rectOk = ((Test-UiaApprox ([double]$snap.windowRect.width) ([double]$WindowWidth) 1.0) -and (Test-UiaApprox ([double]$snap.windowRect.height) ([double]$WindowHeight) 1.0))
            [void]$pageChecks.Add((New-UiaCheck -Id 'window-geometry' -Ok $rectOk -Detail ("actual window {0},{1} {2}x{3} (requested {4}x{5}, tolerance 1px)" -f $snap.windowRect.left, $snap.windowRect.top, $snap.windowRect.width, $snap.windowRect.height, $WindowWidth, $WindowHeight)))
            [void]$pageChecks.Add((New-UiaCheck -Id 'control-height-36px' -Ok ($geom.violations.Count -eq 0) -Detail ("checked {0} visible Button/Edit/ComboBox: standard36={1} (Button={2},Edit={3},ComboBox={4}); exceptions={5}; violations={6}" -f $geom.checkedControls, $geom.standardControls, $geom.standardByType['Button'], $geom.standardByType['Edit'], $geom.standardByType['ComboBox'], (($geom.exceptionCounts.GetEnumerator() | ForEach-Object { "{0}={1}" -f $_.Key, $_.Value }) -join ', '), $geom.violations.Count)))
            [void]$pageChecks.Add((New-UiaCheck -Id 'no-horizontal-overflow' -Ok ($geom.overflow.Count -eq 0) -Detail ("visible elements checked against window [{0},{1}], tolerance +2px on right; overflow={2}; scrollbar-like excluded={3}" -f $snap.windowRect.left, $snap.windowRect.right, $geom.overflow.Count, $geom.scrollbarComponentsExcluded)))
            foreach ($v in @($geom.violations)) {
                Write-Log ("  尺寸违规：ct={0} Name='{1}' Aid='{2}' Rect=({3},{4}) {5}x{6} Reason={7}" -f $v.ct, $v.name, $v.aid, $v.x, $v.y, $v.w, $v.h, $v.reason)
            }
            foreach ($o in @($geom.overflow)) {
                Write-Log ("  横向越界：ct={0} Name='{1}' Aid='{2}' Rect=({3},{4}) {5}x{6} right={7} window=[{8},{9}]" -f $o.ct, $o.name, $o.aid, $o.x, $o.y, $o.w, $o.h, $o.right, $o.windowLeft, $o.windowRight)
            }
            $pageEval = Test-UiaPageGate -Snapshot $snap -Geometry $geom -PageNumber $pageNo -Spec $script:UiaGateSpec -VersionText $dispVer -ExpectedDataDir $script:WorkData
            foreach ($c in @($pageEval.checks)) { [void]$pageChecks.Add($c) }

            if ($pageNo -eq 4) {
                $sectionsOut = New-Object System.Collections.ArrayList
                for ($si = 0; $si -lt 5; $si++) {
                    $sName = $allNames[$si]
                    $sRule = $script:UiaGateSpec.sections[$si]
                    $secObj = [ordered]@{
                        index = $si; key = $sRule.key; name = $sName; invoked = $false; verdict = 'FAIL'; rawFile = ''
                        visibleCount = 0; geometry = $null; stats = $null; checks = @(); error = $null
                    }
                    $secChecks = New-Object System.Collections.ArrayList
                    try {
                        Write-Log ("点击设置左栏第 {0} 节：{1}（UIA InvokePattern）" -f $si, $sName)
                        $invokedOk = $false
                        try { $invokedOk = Invoke-SettingsSection -Window $launch.Window -Name $sName } catch { $secObj.error = $_.Exception.Message; Write-Log ("  点击失败：{0}" -f $_.Exception.Message) }
                        $secObj.invoked = $invokedOk
                        if ($invokedOk) {
                            [void](Wait-UiaStable -Win $launch.Window -MinWaitMs $SectionSettleMs -TimeoutMs 8000)
                            Start-Sleep -Milliseconds 200
                        }
                        $secSnap = Get-UiaSnapshot -Win $launch.Window -Hwnd $launch.Hwnd -ProcId $launch.Process.Id -Page 4 -SectionIndex $si -SectionName $sName
                        $secRaw = Join-Path $script:OutDir ("settings-section-{0}.uia.json" -f $si)
                        Write-JsonFile -Path $secRaw -Object $secSnap
                        $secObj.rawFile = $secRaw
                        $secGeom = Get-UiaSnapshotGeometry -Snapshot $secSnap
                        $secObj.geometry = Get-GeometrySummary -Geometry $secGeom
                        $secObj.visibleCount = $secGeom.visibleCount
                        [void]$secChecks.Add((New-UiaCheck -Id 'control-height-36px' -Ok ($secGeom.violations.Count -eq 0) -Detail ("checked {0}: standard36={1}; exceptions={2}; violations={3}" -f $secGeom.checkedControls, $secGeom.standardControls, (($secGeom.exceptionCounts.GetEnumerator() | ForEach-Object { "{0}={1}" -f $_.Key, $_.Value }) -join ', '), $secGeom.violations.Count)))
                        [void]$secChecks.Add((New-UiaCheck -Id 'no-horizontal-overflow' -Ok ($secGeom.overflow.Count -eq 0) -Detail ("overflow={0}; scrollbar-like excluded={1}" -f $secGeom.overflow.Count, $secGeom.scrollbarComponentsExcluded)))
                        foreach ($v in @($secGeom.violations)) {
                            Write-Log ("  尺寸违规：ct={0} Name='{1}' Aid='{2}' Rect=({3},{4}) {5}x{6} Reason={7}" -f $v.ct, $v.name, $v.aid, $v.x, $v.y, $v.w, $v.h, $v.reason)
                        }
                        foreach ($o in @($secGeom.overflow)) {
                            Write-Log ("  横向越界：ct={0} Name='{1}' Aid='{2}' Rect=({3},{4}) {5}x{6} right={7} window=[{8},{9}]" -f $o.ct, $o.name, $o.aid, $o.x, $o.y, $o.w, $o.h, $o.right, $o.windowLeft, $o.windowRight)
                        }
                        $secEval = Test-UiaSectionGate -Snapshot $secSnap -Geometry $secGeom -Index $si -Invoked $invokedOk -Spec $script:UiaGateSpec -ExpectedDataDir $script:WorkData
                        $secObj.stats = $secEval.stats
                        foreach ($c in @($secEval.checks)) { [void]$secChecks.Add($c) }
                    } catch {
                        $secObj.error = $_.Exception.Message
                        [void]$secChecks.Add((New-UiaCheck -Id 'section-runtime' -Ok $false -Detail $_.Exception.Message))
                        Write-Log ("settings-section-{0} 异常：{1}" -f $si, $_.Exception.Message)
                    }
                    $secObj.checks = @($secChecks.ToArray())
                    $secOk = $true
                    foreach ($c in $secChecks) { if (-not $c.ok) { $secOk = $false } }
                    if ($secOk) { $secObj.verdict = 'PASS' } else { $secObj.verdict = 'FAIL' }
                    [void]$sectionsOut.Add($secObj)
                }
                $pageObj['settingsSections'] = @($sectionsOut.ToArray())
            }
            $finishedPid = $launch.Process.Id
            Stop-OwnedProcess -ProcEntry $launch.Entry -Reason 'capture-complete'
            $pageObj['processExitedAfterCapture'] = [bool]$launch.Entry.exited
            if (-not $launch.Entry.exited) { [void]$pageChecks.Add((New-UiaCheck -Id 'owned-process-cleanup' -Ok $false -Detail ("PID {0} still running after capture" -f $finishedPid))) }
        } catch {
            $pageObj.error = $_.Exception.Message
            [void]$pageChecks.Add((New-UiaCheck -Id 'page-runtime' -Ok $false -Detail $_.Exception.Message))
            Write-Log ("page-{0} 异常：{1}" -f $pageNo, $_.Exception.Message)
        } finally {
            if ($null -ne $launch) { Stop-OwnedProcess -ProcEntry $launch.Entry -Reason 'page-finally' }
        }
        $pageObj.checks = @($pageChecks.ToArray())
        $pageOk = $true
        foreach ($c in $pageChecks) { if (-not $c.ok) { $pageOk = $false } }
        if ($pageObj.Contains('settingsSections')) {
            foreach ($s in @($pageObj.settingsSections)) { if ($s.verdict -ne 'PASS') { $pageOk = $false } }
        }
        if ($pageOk) { $pageObj.verdict = 'PASS' } else { $pageObj.verdict = 'FAIL' }
        $pageObj.finishedAt = (Get-Date).ToString('o')
        [void]$script:PageResults.Add($pageObj)
        Write-ResultLine -Ok $pageOk -Id ("page-{0} {1}" -f $pageNo, $pd.label) -Detail ("verdict={0} title='{1}' totalElements={2} visible={3} window={4}x{5} pid={6} raw='{7}'" -f $pageObj.verdict, $pageObj.title, $pageObj.totalElements, $pageObj.visibleCount, $(if ($pageObj.windowRect) { $pageObj.windowRect.width } else { '?' }), $(if ($pageObj.windowRect) { $pageObj.windowRect.height } else { '?' }), $pageObj.pid, $pageObj.rawFile)
        if ($pageObj.Contains('settingsSections')) {
            foreach ($s in @($pageObj.settingsSections)) {
                $st = $s.stats
                $opsTxt = 'n/a'
                if ($st) { $opsTxt = ("paneOps={0}/{1} nonNavOps={2}/{3}" -f $st.paneInteractiveCount, $script:UiaGateSpec.sections[$s.index].paneMinOps, $st.nonNavInteractiveCount, $script:UiaGateSpec.sections[$s.index].nonNavMinOps) }
                Write-ResultLine -Ok ($s.verdict -eq 'PASS') -Id ("settings-section-{0} {1}" -f $s.index, $s.name) -Detail ("verdict={0} invoked={1} visible={2} {3} raw='{4}'" -f $s.verdict, $s.invoked, $s.visibleCount, $opsTxt, $s.rawFile)
                foreach ($c in @($s.checks)) {
                    if (-not $c.ok) { Write-Log ("  settings-section-{0} 未通过项：{1} :: {2}" -f $s.index, $c.id, $c.detail) }
                }
            }
        }
        if (-not $pageOk) {
            foreach ($c in @($pageObj.checks)) {
                if (-not $c.ok) { Write-Log ("  page-{0} 未通过项：{1} :: {2}" -f $pageNo, $c.id, $c.detail) }
            }
        }
        # 不让上一页进程残留影响下一页；短暂间隔保证退出可观察。
        Start-Sleep -Milliseconds 350
    }
    $ranAll = ($script:PageResults.Count -eq 6)
    $pagesOk = $ranAll
    if ($ranAll) { foreach ($p in $script:PageResults) { if ($p.verdict -ne 'PASS') { $pagesOk = $false } } }
    [void](Add-GlobalCheck -Id 'all-six-pages' -Ok $pagesOk -Detail ("pages={0}/6; page verdicts={1}" -f $script:PageResults.Count, (($script:PageResults | ForEach-Object { "$($_.page):$($_.verdict)" }) -join ' ')))
} catch {
    $script:Fatal = $_.Exception.Message
    Write-Log ("FATAL: " + $script:Fatal)
    Write-Log (($_ | Out-String))
    [void](Add-GlobalCheck -Id 'fatal' -Ok $false -Detail $script:Fatal)
} finally {
    if (-not $script:InFinally) {
        $script:InFinally = $true
        Write-Log '进入清理与收尾阶段。'
        # 复制本次运行新生成/追加的隔离 app 日志（即使中途异常）
        try { Copy-NewAppLogs } catch { Write-Log ("复制隔离 app 日志失败（不阻断清理）：" + $_.Exception.Message) }

        # 清理本脚本启动且仍存活的进程；只按本脚本记录的 PID 操作
        foreach ($oe in $script:OwnedProcesses) {
            try { Stop-OwnedProcess -ProcEntry $oe -Reason 'finally' } catch { Write-Log ("清理自有进程 PID=$($oe.pid) 异常：" + $_.Exception.Message) }
        }
        $stillRunning = @($script:OwnedProcesses | Where-Object { $p = Get-Process -Id ([int]$_.pid) -ErrorAction SilentlyContinue; ($null -ne $p -and -not $p.HasExited) } | ForEach-Object { [int]$_.pid })
        try { [void](Add-GlobalCheck -Id 'cleanup-owned-processes' -Ok ($stillRunning.Count -eq 0) -Detail ("owned process starts={0}; stillRunning={1}" -f $script:OwnedProcesses.Count, $(if ($stillRunning.Count -eq 0) { 'none' } else { $stillRunning -join ',' }))) } catch { }
        $postOther = @(Get-Process -Name GTBox -ErrorAction SilentlyContinue | ForEach-Object { [int]$_.Id })
        Write-Log ("清理后 GTBox 进程检查：剩余 PID=[{0}]（启动前已有 PID=[{1}]，本脚本自有 PID=[{2}]）" -f ($postOther -join ','), ($script:ExistingPidsAtStart -join ','), (($script:OwnedProcesses | ForEach-Object { $_.pid }) -join ','))

        # H 真实数据顶层元数据对比（只读元数据）
        try {
            if ($script:HMetaBefore.Count -gt 0 -or $script:HMetaAfter.Count -gt 0) {
                $script:HMetaAfter = @(Get-HRealDataMetadata)
                $bJson = ConvertTo-Json -InputObject @($script:HMetaBefore) -Depth 6 -Compress
                $aJson = ConvertTo-Json -InputObject @($script:HMetaAfter) -Depth 6 -Compress
                [void](Add-GlobalCheck -Id 'h-real-data-metadata-unchanged' -Ok ($bJson -eq $aJson) -Detail ("H data top-level metadata before==after: {0} (files monitored={1}; metadata only, never passed as data dir)" -f ($bJson -eq $aJson), $script:HMetaAfter.Count))
            }
        } catch { Write-Log ("H 元数据对比异常：" + $_.Exception.Message) }

        # 模板源完整性复核（复制前后哈希相同，证明脚本只读模板）
        try {
            if ($script:SourceManifestBefore) {
                $script:SourceManifestAfter = Get-DirManifest -Dir $dataSrc
                $same = ($script:SourceManifestAfter.sha256 -eq $script:SourceManifestBefore.sha256 -and $script:SourceManifestAfter.fileCount -eq $script:SourceManifestBefore.fileCount)
                [void](Add-GlobalCheck -Id 'fixture-source-unchanged' -Ok $same -Detail ("template manifest before sha256={0} files={1}; after sha256={2} files={3}; unchanged={4}" -f $script:SourceManifestBefore.sha256, $script:SourceManifestBefore.fileCount, $script:SourceManifestAfter.sha256, $script:SourceManifestAfter.fileCount, $same))
            }
        } catch { Write-Log ("模板源完整性复核异常：" + $_.Exception.Message) }

        # 临时数据清理
        if (-not $KeepTempData -and $script:WorkRoot -and (Test-Path -LiteralPath $script:WorkRoot)) {
            try {
                $resolved = [IO.Path]::GetFullPath($script:WorkRoot)
                if (-not $resolved.StartsWith($tempBase + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "拒绝删除非临时根目录：$resolved" }
                Remove-Item -LiteralPath $resolved -Recurse -Force -ErrorAction Stop
                $script:TempDataRemoved = -not (Test-Path -LiteralPath $resolved)
            } catch { Write-Log ("清理临时数据失败：" + $_.Exception.Message) }
        } elseif ($KeepTempData -and $script:WorkRoot) {
            $script:TempDataRetained = $true
        }
        Write-Log ("临时隔离数据：removed={0} retained={1} path='{2}'" -f $script:TempDataRemoved, $script:TempDataRetained, $script:WorkRoot)

        # 构建最终摘要
        $allChecks = @(Get-AllChecks)
        $failedChecks = @($allChecks | Where-Object { -not $_.ok })
        $verdict = 'PASS'
        if ($failedChecks.Count -gt 0 -or $script:Fatal -or ((-not $script:TempDataRemoved) -and (-not $KeepTempData))) { $verdict = 'FAIL' }
        if ($failedChecks.Count -gt 0 -or $script:Fatal) { $script:ExitCode = 1 } else { $script:ExitCode = 0 }
        $finishedAt = Get-Date
        $summary = [ordered]@{
            schemaVersion = 1
            tool = 'tools/release-ui-smoke/run-release-ui-smoke.ps1'
            repoRoot = $script:RepoRoot; gitHead = $script:GitHead
            verdict = $verdict; exitCode = $script:ExitCode
            startedAt = $script:StartedAt.ToString('o'); finishedAt = $finishedAt.ToString('o'); durationSec = [math]::Round(($finishedAt - $script:StartedAt).TotalSeconds, 1)
            powershell = "$($PSVersionTable.PSVersion) $($PSVersionTable.PSEdition)"; sta = [string][System.Threading.Thread]::CurrentThread.GetApartmentState()
            exe = $script:ExeInfo; expectedVersion = $ExpectedVersion; displayVersion = $dispVer
            requestedWindow = [ordered]@{ width = $WindowWidth; height = $WindowHeight; tolerancePx = 1; position = 'fixed; see per-page windowRect' }
            gateSpec = $script:UiaGateSpec
            data = [ordered]@{
                templateDir = $dataSrc; isolatedDir = $script:WorkData; isolatedDirRemoved = $script:TempDataRemoved; isolatedDirRetained = $script:TempDataRetained
                prep = $script:DataPrep; templateManifestBefore = $script:SourceManifestBefore; templateManifestAfter = $script:SourceManifestAfter
                hRealDataMetadataBefore = @($script:HMetaBefore); hRealDataMetadataAfter = @($script:HMetaAfter)
            }
            existingGtBoxPidsAtStart = @($script:ExistingPidsAtStart)
            pages = @($script:PageResults.ToArray())
            globalChecks = @($script:GlobalChecks.ToArray())
            allChecks = $allChecks
            summary = [ordered]@{ totalChecks = $allChecks.Count; passed = ($allChecks.Count - $failedChecks.Count); failed = $failedChecks.Count; pagesPassed = @($script:PageResults | Where-Object { $_.verdict -eq 'PASS' }).Count; pagesTotal = $script:PageResults.Count }
            cleanup = [ordered]@{
                ownedProcesses = @($script:OwnedProcesses.ToArray()); stillRunningPids = @($stillRunning); postRunGtBoxPids = @($postOther)
                tempDataRemoved = $script:TempDataRemoved; tempDataRetained = $script:TempDataRetained; tempDataPath = $script:WorkRoot
            }
            rawOutputs = [ordered]@{ consoleLog = $script:ConsoleLog; summaryJson = $script:SummaryJson; summaryTxt = $script:SummaryTxt; appLogsDir = (Join-Path $script:OutDir 'app-logs'); appLogsCopied = @($script:AppLogCopied) }
        }
        try { Write-JsonFile -Path $script:SummaryJson -Object $summary } catch { Write-Host ("写 summary.json 失败：" + $_.Exception.Message) }
        $txt = New-Object System.Collections.ArrayList
        [void]$txt.Add("GTBox release UI smoke gate")
        [void]$txt.Add("VERDICT: $verdict (exit $($script:ExitCode))")
        [void]$txt.Add(("time: {0} -> {1} ({2}s); gitHead={3}; exe={4}; fileVersion={5}; productVersion={6}" -f $script:StartedAt.ToString('o'), $finishedAt.ToString('o'), $summary.durationSec, $script:GitHead, $exeFull, $vi.FileVersion, $vi.ProductVersion))
        [void]$txt.Add(("window: requested {0}x{1}; data template='{2}'; isolated dir='{3}' removed={4}" -f $WindowWidth, $WindowHeight, $dataSrc, $script:WorkData, $script:TempDataRemoved))
        [void]$txt.Add(("checks: {0}/{1} passed; pages: {2}/{3} passed; fatal='{4}'" -f $summary.summary.passed, $summary.summary.totalChecks, $summary.summary.pagesPassed, $summary.summary.pagesTotal, $script:Fatal))
        [void]$txt.Add('--- result lines ---')
        foreach ($l in $script:ResultLines) { [void]$txt.Add($l) }
        [void]$txt.Add('--- failed checks ---')
        foreach ($c in $failedChecks) { [void]$txt.Add(("[{0}] {1} :: {2}" -f $c.area, $c.id, $c.detail)) }
        [void]$txt.Add('--- raw outputs ---')
        [void]$txt.Add("console.log: $($script:ConsoleLog)")
        [void]$txt.Add("summary.json: $($script:SummaryJson)")
        [void]$txt.Add("summary.txt: $($script:SummaryTxt)")
        foreach ($p in $script:PageResults) { if ($p.rawFile) { [void]$txt.Add("page-$($p.page): $($p.rawFile)") } }
        try { Write-Utf8File -Path $script:SummaryTxt -Text (($txt.ToArray() -join "`n") + "`n") } catch { Write-Host ("写 summary.txt 失败：" + $_.Exception.Message) }
        Write-Host ("RESULT: {0} (checks {1}/{2} passed, pages {3}/{4} passed, exit {5})" -f $verdict, $summary.summary.passed, $summary.summary.totalChecks, $summary.summary.pagesPassed, $summary.summary.pagesTotal, $script:ExitCode)
        Write-Host ("OUT: {0}" -f $script:OutDir)
        Write-Host ("SUMMARY_JSON: {0}" -f $script:SummaryJson)
        Write-Host ("RAW_TEMPLATE_MODE: aria/uia snapshots page-*.uia.json + settings-section-*.uia.json in {0}" -f $script:OutDir)
    }
}
exit $script:ExitCode
