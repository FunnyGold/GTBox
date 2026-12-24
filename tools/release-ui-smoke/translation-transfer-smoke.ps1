#requires -Version 5.1
<#
GTBox 翻译中心「导入译文 / 导出译文」聚焦 UIA 冒烟（task-206 Round36）。
真实 H / 真实 UIA、独立隔离数据；只切到翻译中心并点「导出译文」查看自绘导出弹窗：
  * page1 新按钮存在且启用；旧格式快捷入口 / 四步流水线 / 翻译并导出 JSON 不可见；
  * 弹窗六选项可见（只读，不点击任何格式选项、不实际导出）；
  * 点「取消」应关闭弹窗并回到翻译中心；再次打开后按 Esc 也应关闭并回到翻译中心，进程仍存活。
默认 ExePath=H:\Game\Other\GTBox\GTBox.exe（新版本由 -ExePath 指向 fresh Debug/H）；DataDir 仅作只读模板复制到 %TEMP%\gtbox-translation-transfer\<stamp>\data，
绝不把真实 H 用户数据作为 GTBOX_DATA_DIR。脚本只清理本脚本启动的 PID，不启动任何游戏，不联网，不改源码/版本。

用法（新构建后）：
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tools\release-ui-smoke\translation-transfer-smoke.ps1 -ExePath H:\File\DeepSeek\GTBox\tools\compat-ui-transfer\build-debug\GTBox.exe -ExpectedVersion 1.87.52
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tools\release-ui-smoke\translation-transfer-smoke.ps1 -ExePath H:\Game\Other\GTBox\GTBox.exe -ExpectedVersion 1.87.52
退出码：0=PASS，1=FAIL。输出：tools\release-ui-smoke\runs\<stamp>-translation-transfer\{console.log,summary.json,page1-*.uia.json,export-dialog-*.uia.json,app-logs\}。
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
    [int]$DialogTimeoutMs = 5000
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
. (Join-Path $PSScriptRoot 'uia-rules.ps1')

if (-not ('GtboxTransferNative' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class GtboxTransferNative {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int n);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndAfter, int X, int Y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
    public static IntPtr[] WindowsOf(int pid) {
        var list = new List<IntPtr>();
        EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == (uint)pid) list.Add(h); return true; }, IntPtr.Zero);
        return list.ToArray();
    }
    public static string TitleOf(IntPtr h) { var sb = new StringBuilder(512); GetWindowText(h, sb, sb.Capacity); return sb.ToString(); }
}
'@
}
[void][GtboxTransferNative]::SetProcessDPIAware()

$script:Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$script:StartedAt = Get-Date
$script:Stamp = $script:StartedAt.ToString('yyyyMMdd-HHmmss-fff')
$script:Checks = New-Object System.Collections.ArrayList
$script:LogLines = New-Object System.Collections.ArrayList
$script:OwnedProcesses = New-Object System.Collections.ArrayList
$script:Process = $null
$script:ProcEntry = $null
$script:MainHwnd = [IntPtr]::Zero
$script:MainWindow = $null
$script:WorkRoot = ''
$script:WorkData = ''
$script:TempRootBase = ''
$script:TempRemoved = $false
$script:TempRetained = $false
$script:DialogOptions = @()
$script:EscMethod = ''
$script:InFinally = $false
$script:HMetaBefore = @()
$script:HMetaAfter = @()
$script:Fatal = $null
$script:ExitCode = 0
$script:ExistingPidsAtStart = @()
$script:ExeInfo = $null

if (-not $OutDir) { $OutDir = Join-Path $PSScriptRoot ("runs\" + $script:Stamp + "-translation-transfer") }
$script:OutDir = [IO.Path]::GetFullPath($OutDir)
if (-not (Test-Path -LiteralPath $script:OutDir)) { [void](New-Item -ItemType Directory -Path $script:OutDir -Force) }
$script:ConsoleLog = Join-Path $script:OutDir 'console.log'
[IO.File]::WriteAllText($script:ConsoleLog, '', $script:Utf8NoBom)

function Write-Log {
    param([string]$Message)
    $line = (Get-Date).ToString('HH:mm:ss.fff') + ' ' + $Message
    Write-Host $line
    [IO.File]::AppendAllText($script:ConsoleLog, $line + [Environment]::NewLine, $script:Utf8NoBom)
    [void]$script:LogLines.Add($line)
}
function Add-GlobalCheck {
    param([string]$Id, [bool]$Ok, [string]$Detail)
    $tag = if ($Ok) { 'PASS' } else { 'FAIL' }
    [void]$script:Checks.Add([ordered]@{ id = $Id; ok = $Ok; detail = $Detail; at = (Get-Date).ToString('o') })
    Write-Log ("[{0}] {1} :: {2}" -f $tag, $Id, $Detail)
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
function Get-FileSha256 { param([string]$Path) return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }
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
        foreach ($h in [GtboxTransferNative]::WindowsOf($TargetPid)) {
            if (-not [GtboxTransferNative]::IsWindowVisible($h)) { continue }
            $r = New-Object GtboxTransferNative+RECT
            if (-not [GtboxTransferNative]::GetWindowRect($h, [ref]$r)) { continue }
            $w = $r.Right - $r.Left; $hgt = $r.Bottom - $r.Top
            if ($w -ge 600 -and $hgt -ge 400) {
                $title = [GtboxTransferNative]::TitleOf($h)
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
    $r = New-Object GtboxTransferNative+RECT
    if (-not [GtboxTransferNative]::GetWindowRect($Hwnd, [ref]$r)) { throw "GetWindowRect 失败 hwnd=$Hwnd" }
    return [ordered]@{ left = $r.Left; top = $r.Top; right = $r.Right; bottom = $r.Bottom; width = ($r.Right - $r.Left); height = ($r.Bottom - $r.Top) }
}
function Wait-UiaStable {
    param($Win, [int]$MinWaitMs = 0, [int]$TimeoutMs = 8000)
    if ($MinWaitMs -gt 0) { Start-Sleep -Milliseconds $MinWaitMs }
    $sw = [Diagnostics.Stopwatch]::StartNew(); $last = -1; $stable = 0
    while ($sw.ElapsedMilliseconds -lt $TimeoutMs) {
        try { $n = $Win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition).Count } catch { $n = -1 }
        if ($n -gt 4 -and $n -eq $last) { $stable++ } else { $stable = 0 }
        if ($stable -ge 2) { return $n }
        $last = $n; Start-Sleep -Milliseconds 250
    }
    return $last
}
function Set-MainWindowGeometry {
    param([IntPtr]$Hwnd, [int]$Width, [int]$Height)
    $work = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    $x = 60; $y = 60
    if ($work.Width -lt ($Width + 120) -or $work.Height -lt ($Height + 120)) {
        $x = [math]::Max(0, [int](($work.Width - $Width) / 2)); $y = [math]::Max(0, [int](($work.Height - $Height) / 2))
    }
    $sw = [Diagnostics.Stopwatch]::StartNew(); $last = $null
    while ($sw.ElapsedMilliseconds -lt 5000) {
        [void][GtboxTransferNative]::SetWindowPos($Hwnd, [IntPtr]::Zero, $x, $y, $Width, $Height, 0x14)
        Start-Sleep -Milliseconds 250
        $last = Get-WindowRectangle -Hwnd $Hwnd
        if ($last.width -eq $Width -and $last.height -eq $Height) { return $last }
    }
    [void][GtboxTransferNative]::SetWindowPos($Hwnd, [IntPtr]::Zero, $x, $y, $Width, $Height, 0x14)
    Start-Sleep -Milliseconds 300
    return (Get-WindowRectangle -Hwnd $Hwnd)
}
function Get-UiaSnapshot {
    param($Win, [IntPtr]$Hwnd, [int]$ProcId, [int]$Page, [string]$SectionName = '')
    $elements = New-Object System.Collections.ArrayList
    $all = $Win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    foreach ($e in $all) {
        try {
            $cur = $e.Current; $wr = $cur.BoundingRectangle
            $x = [double]$wr.X; $y = [double]$wr.Y; $w = [double]$wr.Width; $h = [double]$wr.Height
            $valid = $true
            if ([double]::IsInfinity($x) -or [double]::IsNaN($x) -or [double]::IsInfinity($y) -or [double]::IsNaN($y) -or [double]::IsInfinity($w) -or [double]::IsNaN($w) -or [double]::IsInfinity($h) -or [double]::IsNaN($h)) { $valid = $false }
            if (-not $valid) { $x = 0; $y = 0; $w = 0; $h = 0 }
            $ctName = ([string]$cur.ControlType.ProgrammaticName) -replace '^ControlType\.', ''
            $val = $null
            if ($ctName -in @('Edit', 'ComboBox', 'Document')) { try { $vp = $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern); if ($vp) { $val = [string]$vp.Current.Value } } catch { } }
            [void]$elements.Add([ordered]@{ ct = $ctName; name = [string]$cur.Name; aid = [string]$cur.AutomationId; cls = [string]$cur.ClassName; enabled = [bool]$cur.IsEnabled; offscreen = [bool]$cur.IsOffscreen; rectValid = $valid; x = [math]::Round($x, 2); y = [math]::Round($y, 2); w = [math]::Round($w, 2); h = [math]::Round($h, 2); value = $val })
        } catch { }
    }
    $rect = Get-WindowRectangle -Hwnd $Hwnd
    return [ordered]@{ capturedAt = (Get-Date).ToString('o'); page = $Page; sectionName = $SectionName; pid = $ProcId; hwnd = ('0x' + $Hwnd.ToInt64().ToString('X')); title = [string]$Win.Current.Name; windowRect = $rect; elementCount = $elements.Count; elements = @($elements.ToArray()) }
}
function Stop-OwnedProcess {
    param($ProcEntry, [string]$Reason = 'finally')
    if ($null -eq $ProcEntry) { return }
    $pidUse = [int]$ProcEntry.pid
    $p = Get-Process -Id $pidUse -ErrorAction SilentlyContinue
    if ($null -eq $p -or $p.HasExited) { $ProcEntry.exited = $true; return }
    try { Stop-Process -Id $pidUse -Force -ErrorAction SilentlyContinue } catch { }
    try { [void]$p.WaitForExit(5000) } catch { }
    $p2 = Get-Process -Id $pidUse -ErrorAction SilentlyContinue
    if ($null -ne $p2 -and -not $p2.HasExited) { try { & taskkill.exe /PID $pidUse /T /F 2>$null | Out-Null } catch { }; Start-Sleep -Milliseconds 300 }
    $p2 = Get-Process -Id $pidUse -ErrorAction SilentlyContinue
    $ProcEntry.exited = ($null -eq $p2 -or $p2.HasExited); $ProcEntry.stopReason = $Reason
}
function Find-UiaButton {
    param($Root, [string[]]$Names, [string]$ExpectedAid = '')
    $all = $Root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    foreach ($e in $all) {
        try {
            if ($e.Current.ControlType -ne [System.Windows.Automation.ControlType]::Button) { continue }
            $nm = [string]$e.Current.Name; $autoId = [string]$e.Current.AutomationId
            if ($ExpectedAid -and $autoId -eq $ExpectedAid) { return $e }
            if ($Names -contains $nm) { return $e }
        } catch { }
    }
    return $null
}
function Get-TransferDialog {
    param([int]$ProcId, [IntPtr]$MainHwnd)
    foreach ($h in [GtboxTransferNative]::WindowsOf($ProcId)) {
        if ($h -eq $MainHwnd -or -not [GtboxTransferNative]::IsWindowVisible($h)) { continue }
        $r = Get-WindowRectangle -Hwnd $h
        if ($r.width -lt 240 -or $r.height -lt 160) { continue }
        try {
            $w = [System.Windows.Automation.AutomationElement]::FromHandle($h)
            $all = $w.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
            $hasCancel = $false; $hasOption = $false
            foreach ($e in $all) {
                try {
                    if ($e.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button) {
                        $nm = [string]$e.Current.Name; $aid = [string]$e.Current.AutomationId
                        if ($nm -eq '取消' -or $aid -eq 'TransferCancel') { $hasCancel = $true }
                        if ($aid -like 'ExportFormat*' -or $nm -like '导出为*') { $hasOption = $true }
                    }
                } catch { }
            }
            if ($hasCancel -or $hasOption) { return [ordered]@{ Hwnd = $h; Window = $w; Rect = $r; Title = [string]$w.Current.Name } }
        } catch { }
    }
    return $null
}
function Wait-TransferDialog {
    param([int]$ProcId, [IntPtr]$MainHwnd, [int]$TimeoutMs)
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $TimeoutMs) {
        $d = Get-TransferDialog -ProcId $ProcId -MainHwnd $MainHwnd
        if ($null -ne $d) { return $d }
        Start-Sleep -Milliseconds 200
    }
    return $null
}
function Wait-TransferDialogClosed {
    param([int]$ProcId, [IntPtr]$MainHwnd, [int]$TimeoutMs)
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $TimeoutMs) {
        if ($null -eq (Get-TransferDialog -ProcId $ProcId -MainHwnd $MainHwnd)) { return $true }
        Start-Sleep -Milliseconds 200
    }
    return ($null -eq (Get-TransferDialog -ProcId $ProcId -MainHwnd $MainHwnd))
}
function Get-MainWindowSnapshot {
    param([string]$Label)
    $snap = Get-UiaSnapshot -Win $script:MainWindow -Hwnd $script:MainHwnd -ProcId $script:Process.Id -Page 1 -SectionName $Label
    Write-JsonFile -Path (Join-Path $script:OutDir ($Label + '.uia.json')) -Object $snap
    return $snap
}
function Test-Page1TransferState {
    param([string]$Phase, $Snapshot)
    $visible = @(Get-UiaVisibleElements -Snapshot $Snapshot)
    $importBtns = @($visible | Where-Object { [string]$_.ct -eq 'Button' -and [bool]$_.enabled -and [string]$_.name -eq '导入译文' })
    $exportBtns = @($visible | Where-Object { [string]$_.ct -eq 'Button' -and [bool]$_.enabled -and [string]$_.name -eq '导出译文' })
    Add-GlobalCheck -Id ("$Phase-import-button-enabled") -Ok ($importBtns.Count -ge 1) -Detail ("visible enabled Button '导入译文' count={0}" -f $importBtns.Count)
    Add-GlobalCheck -Id ("$Phase-export-button-enabled") -Ok ($exportBtns.Count -ge 1) -Detail ("visible enabled Button '导出译文' count={0}; rect={1}" -f $exportBtns.Count, $(if ($exportBtns.Count -gt 0) { "x=$($exportBtns[0].x),y=$($exportBtns[0].y),w=$($exportBtns[0].w),h=$($exportBtns[0].h)" } else { 'n/a' }))
    $entryHits = @(Find-UiaForbiddenTexts -VisibleElements $visible -Needles @($script:UiaGateSpec.translationForbiddenEntries))
    Add-GlobalCheck -Id ("$Phase-legacy-entry-texts-absent") -Ok ($entryHits.Count -eq 0) -Detail $(if ($entryHits.Count -eq 0) { 'legacy import/export shortcut labels absent from visible UIA names' } else { 'still visible: ' + ($entryHits -join '; ') })
    $flowHits = @(Find-UiaForbiddenTexts -VisibleElements $visible -Needles @($script:UiaGateSpec.translationForbiddenFlow))
    Add-GlobalCheck -Id ("$Phase-legacy-flow-texts-absent") -Ok ($flowHits.Count -eq 0) -Detail $(if ($flowHits.Count -eq 0) { '01-04 pipeline and translate-and-export JSON labels absent from visible UIA names' } else { 'still visible: ' + ($flowHits -join '; ') })
    return [ordered]@{ importCount = $importBtns.Count; exportCount = $exportBtns.Count; entryHits = $entryHits; flowHits = $flowHits; visibleCount = $visible.Count }
}
function Invoke-ExportButton {
    param([string]$Phase)
    $btn = Find-UiaButton -Root $script:MainWindow -Names @('导出译文')
    if ($null -eq $btn) { Add-GlobalCheck -Id ("$Phase-export-button-found") -Ok $false -Detail 'UIA Button named 导出译文 not found in main window'; return $false }
    try {
        $cur = $btn.Current; $enabled = [bool]$cur.IsEnabled; $rect = $cur.BoundingRectangle
        if (-not $enabled) { Add-GlobalCheck -Id ("$Phase-export-button-found") -Ok $false -Detail '导出译文 Button found but disabled'; return $false }
        $pattern = $btn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
        $pattern.Invoke()
        Add-GlobalCheck -Id ("$Phase-export-click-invoked") -Ok $true -Detail ("real UIA InvokePattern on 导出译文 at {0},{1} {2}x{3}" -f [math]::Round($rect.X, 0), [math]::Round($rect.Y, 0), [math]::Round($rect.Width, 0), [math]::Round($rect.Height, 0))
        return $true
    } catch {
        Add-GlobalCheck -Id ("$Phase-export-click-invoked") -Ok $false -Detail $_.Exception.Message
        return $false
    }
}
function Send-EscToDialog {
    param($Dialog)
    $hwnd = $Dialog.Hwnd
    try { [void][GtboxTransferNative]::SetForegroundWindow($hwnd) } catch { }
    try { $Dialog.Window.SetFocus() } catch { }
    Start-Sleep -Milliseconds 300
    if ([GtboxTransferNative]::GetForegroundWindow() -eq $hwnd) {
        [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
        return 'SendKeys-SendWait-ESC (foreground confirmed)'
    }
    # 不向未确认的其它窗口发键；退回只向弹窗句柄投递 WM_KEYDOWN/WM_KEYUP(VK_ESCAPE)。
    [void][GtboxTransferNative]::PostMessage($hwnd, 0x0100, [IntPtr]0x1B, [IntPtr]0x10001)
    [void][GtboxTransferNative]::PostMessage($hwnd, 0x0101, [IntPtr]0x1B, [IntPtr]0xC0010001)
    return ('PostMessage-WM_KEYDOWN/UP-ESC (dialog not foreground; fg=0x' + ([GtboxTransferNative]::GetForegroundWindow().ToInt64().ToString('X')) + ')')
}

$script:DialogOptionDefs = @(
    [ordered]@{ key = 'csv'; aid = 'ExportFormatCsv'; aliases = @('导出为 CSV 表格', 'CSV 表格') },
    [ordered]@{ key = 'jsonl'; aid = 'ExportFormatJsonl'; aliases = @('导出为 JSONL 行式', 'JSONL 行式') },
    [ordered]@{ key = 'split'; aid = 'ExportFormatSplit'; aliases = @('导出为 分片 CSV 索引', '分片 CSV 索引', '导出为分片 CSV', '分片 CSV') },
    [ordered]@{ key = 'json'; aid = 'ExportFormatJson'; aliases = @('导出为 JSON 交换', 'JSON 交换') },
    [ordered]@{ key = 'assetpack'; aid = 'ExportFormatAssetPack'; aliases = @('导出为资产包 .gtbpack', '资产包 .gtbpack') },
    [ordered]@{ key = 'gamepatch'; aid = 'ExportFormatGamePatch'; aliases = @('导出为汉化补丁 .gtboxpatch', '汉化补丁 .gtboxpatch') }
)
function Find-DialogOption {
    param($VisibleButtons, $Def)
    foreach ($b in @($VisibleButtons)) {
        if ([string]$b.ct -ne 'Button' -or -not [bool]$b.enabled) { continue }
        if ([string]$b.aid -eq [string]$Def.aid) { return $b }
        $norm = ConvertTo-UiaNormalizedText ([string]$b.name)
        foreach ($alias in @($Def.aliases)) { if ($norm -eq (ConvertTo-UiaNormalizedText $alias)) { return $b } }
    }
    return $null
}
function Get-DialogOptionChecks {
    param([string]$Phase, $Snap)
    $visible = @(Get-UiaVisibleElements -Snapshot $Snap)
    $buttons = @($visible | Where-Object { [string]$_.ct -eq 'Button' })
    $state = New-Object System.Collections.ArrayList
    $allOk = $true
    foreach ($def in $script:DialogOptionDefs) {
        $hit = Find-DialogOption -VisibleButtons $buttons -Def $def
        $ok = ($null -ne $hit)
        if (-not $ok) { $allOk = $false }
        Add-GlobalCheck -Id ("$Phase-option-$($def.key)-visible") -Ok $ok -Detail $(if ($ok) { "Button name='$([string]$hit.name)' aid='$([string]$hit.aid)' enabled=$([bool]$hit.enabled) rect=$($hit.x),$($hit.y) $($hit.w)x$($hit.h)" } else { "missing export option: expected aid=$($def.aid) name=$($def.aliases -join ' / ')" })
        [void]$state.Add([ordered]@{ key = $def.key; expectedAid = $def.aid; aliases = @($def.aliases); found = $ok; name = $(if ($hit) { [string]$hit.name } else { '' }); aid = $(if ($hit) { [string]$hit.aid } else { '' }) })
    }
    return [ordered]@{ allOk = $allOk; options = @($state.ToArray()) }
}

$script:ExitCode = 0
try {
    Write-Log ("开始翻译中心传输入口聚焦 UIA 冒烟：{0}" -f $script:StartedAt.ToString('o'))
    Write-Log ("PowerShell={0} Apartment={1}" -f $PSVersionTable.PSVersion, [string][System.Threading.Thread]::CurrentThread.GetApartmentState())
    $exeFull = [IO.Path]::GetFullPath((Resolve-Path -LiteralPath $ExePath).ProviderPath)
    $fi = Get-Item -LiteralPath $exeFull
    $vi = $fi.VersionInfo
    $script:ExeInfo = [ordered]@{ path = $exeFull; size = [long]$fi.Length; lastWriteUtc = $fi.LastWriteTimeUtc.ToString('o'); fileVersion = [string]$vi.FileVersion; productVersion = [string]$vi.ProductVersion; sha256 = (Get-FileSha256 $exeFull) }
    Add-GlobalCheck -Id 'preflight-exe' -Ok $true -Detail ("{0} FileVersion={1} ProductVersion={2} bytes={3} sha256={4}" -f $exeFull, $vi.FileVersion, $vi.ProductVersion, $fi.Length, $script:ExeInfo.sha256)
    if ($ExpectedVersion) {
        $verOk = ([string]$vi.FileVersion).StartsWith($ExpectedVersion) -or ([string]$vi.ProductVersion).StartsWith($ExpectedVersion)
        Add-GlobalCheck -Id 'preflight-expected-version' -Ok $verOk -Detail ("expected={0} actualFile={1} actualProduct={2}" -f $ExpectedVersion, $vi.FileVersion, $vi.ProductVersion)
    }
    if (-not (Test-Path -LiteralPath $DataDir -PathType Container)) { throw "DataDir 模板目录不存在：$DataDir" }
    $dataSrc = [IO.Path]::GetFullPath((Resolve-Path -LiteralPath $DataDir).ProviderPath).TrimEnd('\')
    if ($dataSrc.Length -le 3) { throw "拒绝把盘符根目录当作 DataDir 模板：$dataSrc" }
    if ($script:OutDir.StartsWith($dataSrc + '\', [StringComparison]::OrdinalIgnoreCase)) { throw '输出目录不得在 DataDir 模板内' }
    if (-not ($WindowWidth -ge 1100 -and $WindowHeight -ge 720)) { throw "窗口尺寸低于 GTBox MinWidth/MinHeight：${WindowWidth}x${WindowHeight}" }
    Add-GlobalCheck -Id 'preflight-data-template' -Ok $true -Detail ("只读模板 DataDir={0}（实际使用独立临时副本）" -f $dataSrc)
    $existing = @(Get-Process -Name GTBox -ErrorAction SilentlyContinue)
    $script:ExistingPidsAtStart = @($existing | ForEach-Object { [int]$_.Id })
    if ($script:ExistingPidsAtStart.Count -gt 0) { Write-Log ("注意：启动前已有其他 GTBox PID=[{0}]；只按自有 PID/句柄操作，不关闭其它进程。" -f ($script:ExistingPidsAtStart -join ',')) } else { Write-Log '启动前无其它 GTBox 进程。' }
    $script:HMetaBefore = @(Get-HRealDataMetadata)

    $script:TempRootBase = if ($TempRoot) { [IO.Path]::GetFullPath($TempRoot) } else { Join-Path ([IO.Path]::GetTempPath()) 'gtbox-translation-transfer' }
    $script:WorkRoot = Join-Path $script:TempRootBase $script:Stamp
    $script:WorkData = Join-Path $script:WorkRoot 'data'
    if ($script:WorkData.TrimEnd('\') -ieq $dataSrc.TrimEnd('\')) { throw '隔离副本路径不得等于模板目录' }
    if (($script:WorkData + '\').StartsWith($dataSrc + '\', [StringComparison]::OrdinalIgnoreCase)) { throw '隔离副本不得创建在 DataDir 模板内' }
    if (Test-Path -LiteralPath $script:WorkRoot) { throw "临时工作目录已存在：$($script:WorkRoot)" }
    [void](New-Item -ItemType Directory -Path $script:WorkRoot -Force)
    $rcPsi = New-Object System.Diagnostics.ProcessStartInfo
    $rcPsi.FileName = 'robocopy.exe'
    $rcPsi.Arguments = '"{0}" "{1}" /E /COPY:DAT /DCOPY:DAT /R:1 /W:1 /NFL /NDL /NJH /NJS /NP' -f $dataSrc, $script:WorkData
    $rcPsi.UseShellExecute = $false; $rcPsi.CreateNoWindow = $true; $rcPsi.RedirectStandardOutput = $true; $rcPsi.RedirectStandardError = $true
    $rc = [Diagnostics.Process]::Start($rcPsi); $rcOut = $rc.StandardOutput.ReadToEnd(); $rcErr = $rc.StandardError.ReadToEnd(); $rc.WaitForExit()
    if ($rc.ExitCode -ge 8) { throw ("robocopy 复制失败 exit={0} stderr={1} stdout={2}" -f $rc.ExitCode, $rcErr, $rcOut) }
    Add-GlobalCheck -Id 'isolated-data-copy' -Ok $true -Detail ("copied temp '{0}' (robocopy exit {1}); template '{2}' never passed as GTBOX_DATA_DIR" -f $script:WorkData, $rc.ExitCode, $dataSrc)
    $coverDest = Join-Path $script:WorkData 'covers'; $libPath = Join-Path $script:WorkData 'library.json'
    if (Test-Path -LiteralPath $libPath) {
        $libText = [IO.File]::ReadAllText($libPath, $script:Utf8NoBom)
        $libText = $libText.Replace('H:\\Game\\Other\\GTBox\\data\\covers\\', ($coverDest + '\').Replace('\', '\\'))
        $libText = $libText.Replace('H:\Game\Other\GTBox\data\covers\', ($coverDest + '\'))
        $libText = $libText.Replace('H:/Game/Other/GTBox/data/covers/', ($coverDest + '/').Replace('\', '/'))
        [IO.File]::WriteAllText($libPath, $libText, $script:Utf8NoBom)
        if ([regex]::Matches($libText, '(?i)H:(?:\\\\|/)Game(?:\\\\|/)Other(?:\\\\|/)GTBox').Count -gt 0) { throw '临时 library.json 仍残留 H 盘真实路径，拒绝继续运行' }
    }
    $settingsPath = Join-Path $script:WorkData 'settings.json'
    if (-not (Test-Path -LiteralPath $settingsPath -PathType Leaf)) { throw 'DataDir 模板缺少 settings.json（无法关闭自动更新检查）' }
    $settings = ([IO.File]::ReadAllText($settingsPath, $script:Utf8NoBom) | ConvertFrom-Json)
    $settings.UpdateAutoCheck = $false
    $settings.UpdateFeedUrl = 'http://127.0.0.1:9/gtbox-translation-transfer-update-feed-disabled.json'
    $settings.WindowWidth = $WindowWidth; $settings.WindowHeight = $WindowHeight
    [IO.File]::WriteAllText($settingsPath, (($settings | ConvertTo-Json -Depth 30) + "`n"), $script:Utf8NoBom)
    $checkSettings = ([IO.File]::ReadAllText($settingsPath, $script:Utf8NoBom) | ConvertFrom-Json)
    if ($checkSettings.UpdateAutoCheck -ne $false -or ([string]$checkSettings.UpdateFeedUrl) -notlike 'http://127.0.0.1:9/*') { throw '临时 settings.json 未能关闭自动更新检查，拒绝运行' }
    Add-GlobalCheck -Id 'isolated-fixture-prepared' -Ok $true -Detail ("GTBOX_DATA_DIR={0}; updateAutoCheck forced false; updateFeed loopback port 9; window {1}x{2}" -f $script:WorkData, $WindowWidth, $WindowHeight)

    # 启动真实 H / 新构建，直接进入翻译中心（page1）；独立环境和隔离数据。
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $exeFull; $psi.WorkingDirectory = Split-Path -Parent $exeFull; $psi.UseShellExecute = $false
    $psi.EnvironmentVariables['GTBOX_DATA_DIR'] = $script:WorkData
    $psi.EnvironmentVariables['GTBOX_NEWFRONT_PAGE'] = '1'
    $psi.EnvironmentVariables['GTBOX_NEWFRONT_SETTINGS_SECTION'] = '0'
    $swStart = [Diagnostics.Stopwatch]::StartNew()
    $script:Process = [Diagnostics.Process]::Start($psi)
    if ($null -eq $script:Process) { throw 'Process.Start 返回 null（page1）' }
    $script:ProcEntry = [ordered]@{ pid = $script:Process.Id; startedAt = (Get-Date).ToString('o'); exited = $false; stopReason = '' }
    [void]$script:OwnedProcesses.Add($script:ProcEntry)
    Write-Log ("已启动自有 H PID={0}，等待主窗口/翻译中心（timeout={1}s）" -f $script:Process.Id, $StartupTimeoutSec)
    $hwnd = Get-MainWindow -TargetPid $script:Process.Id -TimeoutSec $StartupTimeoutSec
    $script:MainHwnd = $hwnd
    $rect = Set-MainWindowGeometry -Hwnd $hwnd -Width $WindowWidth -Height $WindowHeight
    $script:MainWindow = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    $count = Wait-UiaStable -Win $script:MainWindow -MinWaitMs $PageSettleMs -TimeoutMs ([math]::Max(8000, $StartupTimeoutSec * 1000))
    $rect2 = Set-MainWindowGeometry -Hwnd $hwnd -Width $WindowWidth -Height $WindowHeight
    if ($rect2.width -ne $rect.width -or $rect2.height -ne $rect.height) { Start-Sleep -Milliseconds 500; [void](Wait-UiaStable -Win $script:MainWindow -MinWaitMs 300 -TimeoutMs 5000) }
    Write-Log ("主窗口 hwnd=0x{0} title='{1}' startupMs={2} stableElements={3}" -f $hwnd.ToInt64().ToString('X'), [string]$script:MainWindow.Current.Name, [int]$swStart.ElapsedMilliseconds, $count)

    $snapInitial = Get-MainWindowSnapshot -Label 'page1-initial'
    $stateInitial = Test-Page1TransferState -Phase 'initial' -Snapshot $snapInitial
    $geomInitial = Get-UiaSnapshotGeometry -Snapshot $snapInitial
    $gateInitial = Test-UiaPageGate -Snapshot $snapInitial -Geometry $geomInitial -PageNumber 1 -Spec $script:UiaGateSpec
    $gateFailed = @($gateInitial.checks | Where-Object { -not $_.ok } | ForEach-Object { "$($_.id):$($_.detail)" })
    Add-GlobalCheck -Id 'page1-rule-gate' -Ok ([bool]$gateInitial.ok) -Detail ("page1 checks={0} failed=[{1}]" -f @($gateInitial.checks).Count, ($gateFailed -join ' | '))

    $exportClicked = Invoke-ExportButton -Phase 'cancel'
    $dialog = $null; $cancelClosed = $false; $escClosed = $false
    if ($exportClicked) {
        $dialog = Wait-TransferDialog -ProcId $script:Process.Id -MainHwnd $script:MainHwnd -TimeoutMs $DialogTimeoutMs
        Add-GlobalCheck -Id 'export-dialog-opened' -Ok ($null -ne $dialog) -Detail $(if ($null -ne $dialog) { "separate top-level dialog hwnd=0x$($dialog.Hwnd.ToInt64().ToString('X')) title='$($dialog.Title)' rect=$($dialog.Rect.width)x$($dialog.Rect.height)" } else { "no separate dialog window found within ${DialogTimeoutMs}ms" })
    } else { Add-GlobalCheck -Id 'export-dialog-opened' -Ok $false -Detail 'export button not invoked' }
    if ($null -ne $dialog) {
        $dlgSnap = Get-UiaSnapshot -Win $dialog.Window -Hwnd $dialog.Hwnd -ProcId $script:Process.Id -Page 1 -SectionName 'export-dialog-open'
        Write-JsonFile -Path (Join-Path $script:OutDir 'export-dialog-open.uia.json') -Object $dlgSnap
        $dlgVisible = @(Get-UiaVisibleElements -Snapshot $dlgSnap)
        $titleHit = @($dlgVisible | Where-Object { (ConvertTo-UiaNormalizedText ([string]$_.name)).Contains('导出译文') }).Count -gt 0 -or ([string]$dialog.Title -match '导出译文')
        Add-GlobalCheck -Id 'export-dialog-title' -Ok $titleHit -Detail ("dialog title='{0}'; visible name containing 导出译文={1}" -f $dialog.Title, $titleHit)
        $opt = Get-DialogOptionChecks -Phase 'export-open' -Snap $dlgSnap
        $script:DialogOptions = $opt.options
        $cancelBtn = Find-UiaButton -Root $dialog.Window -Names @('取消') -ExpectedAid 'TransferCancel'
        if ($null -ne $cancelBtn -and [bool]$cancelBtn.Current.IsEnabled) {
            Add-GlobalCheck -Id 'export-dialog-cancel-button-visible' -Ok $true -Detail ("UIA Button name='$([string]$cancelBtn.Current.Name)' aid='$([string]$cancelBtn.Current.AutomationId)' enabled=True" )
            try {
                $cancelBtn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
                Add-GlobalCheck -Id 'export-dialog-cancel-click-invoked' -Ok $true -Detail 'real UIA InvokePattern on 取消（不选择任何格式/不导出）'
                $cancelClosed = Wait-TransferDialogClosed -ProcId $script:Process.Id -MainHwnd $script:MainHwnd -TimeoutMs $DialogTimeoutMs
                Add-GlobalCheck -Id 'export-dialog-cancel-closes' -Ok $cancelClosed -Detail ("dialog closed after cancel={0}" -f $cancelClosed)
            } catch { Add-GlobalCheck -Id 'export-dialog-cancel-click-invoked' -Ok $false -Detail $_.Exception.Message }
        } else { Add-GlobalCheck -Id 'export-dialog-cancel-button-visible' -Ok $false -Detail '取消 Button (TransferCancel) not found or disabled in dialog' }
        try {
            $pAlive = Get-Process -Id $script:Process.Id -ErrorAction SilentlyContinue
            Add-GlobalCheck -Id 'main-alive-after-cancel' -Ok ($null -ne $pAlive -and -not $pAlive.HasExited -and [GtboxTransferNative]::IsWindowVisible($script:MainHwnd)) -Detail ("processAlive={0} mainWindowVisible={1}" -f ($null -ne $pAlive -and -not $pAlive.HasExited), [GtboxTransferNative]::IsWindowVisible($script:MainHwnd))
            if ($cancelClosed) {
                Start-Sleep -Milliseconds 350
                $snapAfterCancel = Get-MainWindowSnapshot -Label 'page1-after-cancel'
                $null = Test-Page1TransferState -Phase 'after-cancel' -Snapshot $snapAfterCancel
            }
        } catch { Add-GlobalCheck -Id 'main-alive-after-cancel' -Ok $false -Detail $_.Exception.Message }
    }
    if ($null -ne $dialog -and $cancelClosed) {
        # 第二次打开：按 Esc 应取消并回到翻译中心。
        $clicked2 = Invoke-ExportButton -Phase 'esc'
        $dialog2 = $null
        if ($clicked2) { $dialog2 = Wait-TransferDialog -ProcId $script:Process.Id -MainHwnd $script:MainHwnd -TimeoutMs $DialogTimeoutMs }
        Add-GlobalCheck -Id 'export-dialog-reopened-for-esc' -Ok ($null -ne $dialog2) -Detail $(if ($null -ne $dialog2) { "dialog reopened hwnd=0x$($dialog2.Hwnd.ToInt64().ToString('X'))" } else { 'dialog did not reopen' })
        if ($null -ne $dialog2) {
            $dlgSnap2 = Get-UiaSnapshot -Win $dialog2.Window -Hwnd $dialog2.Hwnd -ProcId $script:Process.Id -Page 1 -SectionName 'export-dialog-reopen'
            Write-JsonFile -Path (Join-Path $script:OutDir 'export-dialog-reopen.uia.json') -Object $dlgSnap2
            $opt2 = Get-DialogOptionChecks -Phase 'export-reopen' -Snap $dlgSnap2
            Add-GlobalCheck -Id 'export-dialog-reopen-six-options' -Ok ([bool]$opt2.allOk) -Detail ("all six options visible on reopen={0}" -f $opt2.allOk)
            try {
                $script:EscMethod = Send-EscToDialog -Dialog $dialog2
                Add-GlobalCheck -Id 'export-dialog-esc-sent' -Ok $true -Detail $script:EscMethod
                $escClosed = Wait-TransferDialogClosed -ProcId $script:Process.Id -MainHwnd $script:MainHwnd -TimeoutMs $DialogTimeoutMs
                Add-GlobalCheck -Id 'export-dialog-esc-closes' -Ok $escClosed -Detail ("dialog closed after Esc={0} method={1}" -f $escClosed, $script:EscMethod)
            } catch { Add-GlobalCheck -Id 'export-dialog-esc-sent' -Ok $false -Detail $_.Exception.Message }
            try {
                $pAlive2 = Get-Process -Id $script:Process.Id -ErrorAction SilentlyContinue
                Add-GlobalCheck -Id 'main-alive-after-esc' -Ok ($null -ne $pAlive2 -and -not $pAlive2.HasExited -and [GtboxTransferNative]::IsWindowVisible($script:MainHwnd)) -Detail ("processAlive={0} mainWindowVisible={1}" -f ($null -ne $pAlive2 -and -not $pAlive2.HasExited), [GtboxTransferNative]::IsWindowVisible($script:MainHwnd))
                if ($escClosed) {
                    Start-Sleep -Milliseconds 350
                    $snapAfterEsc = Get-MainWindowSnapshot -Label 'page1-after-esc'
                    $null = Test-Page1TransferState -Phase 'after-esc' -Snapshot $snapAfterEsc
                }
            } catch { Add-GlobalCheck -Id 'main-alive-after-esc' -Ok $false -Detail $_.Exception.Message }
        }
    }
} catch {
    $script:Fatal = $_.Exception.Message
    Write-Log ("FATAL: " + $script:Fatal)
    Write-Log (($_ | Out-String))
    Add-GlobalCheck -Id 'fatal' -Ok $false -Detail $script:Fatal
} finally {
    if (-not $script:InFinally) {
        $script:InFinally = $true
        Write-Log '进入清理与收尾。'
        try {
            $srcLogs = Join-Path $script:WorkData 'logs'
            if (Test-Path -LiteralPath $srcLogs -PathType Container) {
                $dstLogs = Join-Path $script:OutDir 'app-logs'
                [void](New-Item -ItemType Directory -Path $dstLogs -Force)
                foreach ($f in @(Get-ChildItem -LiteralPath $srcLogs -File -ErrorAction SilentlyContinue)) { Copy-Item -LiteralPath $f.FullName -Destination (Join-Path $dstLogs $f.Name) -Force -ErrorAction SilentlyContinue }
            }
        } catch { Write-Log ("复制隔离 app 日志失败（不阻断清理）：" + $_.Exception.Message) }
        foreach ($oe in @($script:OwnedProcesses)) { try { Stop-OwnedProcess -ProcEntry $oe -Reason 'finally' } catch { Write-Log ("清理自有 PID=$($oe.pid) 异常：" + $_.Exception.Message) } }
        $stillRunning = @($script:OwnedProcesses | Where-Object { $p = Get-Process -Id ([int]$_.pid) -ErrorAction SilentlyContinue; ($null -ne $p -and -not $p.HasExited) } | ForEach-Object { [int]$_.pid })
        Add-GlobalCheck -Id 'cleanup-owned-processes' -Ok ($stillRunning.Count -eq 0) -Detail ("owned={0}; stillRunning=[{1}]" -f $script:OwnedProcesses.Count, ($stillRunning -join ','))
        try {
            $script:HMetaAfter = @(Get-HRealDataMetadata)
            $bJson = ConvertTo-Json -InputObject @($script:HMetaBefore) -Depth 6 -Compress; $aJson = ConvertTo-Json -InputObject @($script:HMetaAfter) -Depth 6 -Compress
            Add-GlobalCheck -Id 'h-real-data-metadata-unchanged' -Ok ($bJson -eq $aJson) -Detail ("H data top-level metadata before==after: {0} (files={1}; metadata only, never passed as data dir)" -f ($bJson -eq $aJson), $script:HMetaAfter.Count)
        } catch { Write-Log ("H 元数据对比异常：" + $_.Exception.Message) }
        if ($script:WorkRoot -and (Test-Path -LiteralPath $script:WorkRoot)) {
            if ($KeepTempData) { $script:TempRetained = $true; Add-GlobalCheck -Id 'cleanup-temp-data' -Ok $true -Detail ("retained temp per KeepTempData: '{0}'" -f $script:WorkRoot) }
            else {
                try {
                    $resolved = [IO.Path]::GetFullPath($script:WorkRoot)
                    if (-not $resolved.StartsWith($script:TempRootBase + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "拒绝删除非临时根目录：$resolved" }
                    Remove-Item -LiteralPath $resolved -Recurse -Force -ErrorAction Stop
                    $script:TempRemoved = -not (Test-Path -LiteralPath $resolved)
                    Add-GlobalCheck -Id 'cleanup-temp-data' -Ok $script:TempRemoved -Detail ("removed isolated temp '{0}': {1}" -f $resolved, $script:TempRemoved)
                } catch { Add-GlobalCheck -Id 'cleanup-temp-data' -Ok $false -Detail $_.Exception.Message }
            }
        } else { $script:TempRemoved = $true }
        $allChecks = @($script:Checks.ToArray()); $failedChecks = @($allChecks | Where-Object { -not $_.ok })
        $verdict = 'PASS'; if ($failedChecks.Count -gt 0 -or $script:Fatal) { $verdict = 'FAIL'; $script:ExitCode = 1 }
        $finishedAt = Get-Date
        $summary = [ordered]@{
            schemaVersion = 1; tool = 'tools/release-ui-smoke/translation-transfer-smoke.ps1'; task = 'task-206'
            verdict = $verdict; exitCode = $script:ExitCode; startedAt = $script:StartedAt.ToString('o'); finishedAt = $finishedAt.ToString('o'); durationSec = [math]::Round(($finishedAt - $script:StartedAt).TotalSeconds, 1)
            powershell = "$($PSVersionTable.PSVersion) $($PSVersionTable.PSEdition)"; sta = [string][System.Threading.Thread]::CurrentThread.GetApartmentState()
            exe = $script:ExeInfo; expectedVersion = $ExpectedVersion; dataDirTemplate = $DataDir; isolatedDataDir = $script:WorkData
            requestedWindow = [ordered]@{ width = $WindowWidth; height = $WindowHeight }; dialogOptions = $script:DialogOptions; escMethod = $script:EscMethod
            checks = $allChecks; failedChecks = @($failedChecks | ForEach-Object { $_.id }); logLines = @($script:LogLines.ToArray())
        }
        Write-JsonFile -Path (Join-Path $script:OutDir 'summary.json') -Object $summary
        $summaryTxt = @("translation-transfer-smoke verdict=$verdict exit=$($script:ExitCode)", ("exe=$($script:ExeInfo.path) version=$($script:ExeInfo.fileVersion)"), ("checks=$($allChecks.Count) pass=$($allChecks.Count - $failedChecks.Count) fail=$($failedChecks.Count)"), ("out=$($script:OutDir)")) + @($allChecks | ForEach-Object { "[$(if ($_.ok) {'PASS'} else {'FAIL'})] $($_.id) :: $($_.detail)" })
        Write-Utf8File -Path (Join-Path $script:OutDir 'summary.txt') -Text (($summaryTxt -join "`n") + "`n")
        Write-Host ("VERDICT {0} checks={1} pass={2} fail={3} out={4}" -f $verdict, $allChecks.Count, ($allChecks.Count - $failedChecks.Count), $failedChecks.Count, $script:OutDir)
    }
}
exit $script:ExitCode
