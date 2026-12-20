#requires -Version 5.1
<#
GTBox 真实 UI 生命周期回归（1.87.3 生命周期修复）：
  A) 真实热键 Ctrl+Alt+Shift+F9 -> 剪贴板文本 -> 浮窗原文/译文；
  B) 快速连续两次 F9 / F8 遮罩期间 F9 -> 最终内容属于最后一次，不交叉；
  C) 真实热键 Ctrl+Alt+Shift+F8 + 真实鼠标拖选白底 2468 -> OCR 原文/译文；
  D) 真实点击 OCR 原文框 + Ctrl+A / 剪贴板 Ctrl+V 修改原文 -> 真实点击“重新翻译”只重译；
  E) 空白区域 F8 -> 无文字错误态 -> 真实点击“重新翻译”应重新出现全屏遮罩（不是提示原文为空），Esc 取消恢复；
  F) F9 译文浮窗 -> F8 遮罩时旧窗隐藏 -> Esc / 右键取消后旧译文浮窗原样恢复；
  G)（可选）配合本地假慢服务验证 F9 在途时 F8 / Esc 关闭不误报异常、不崩溃。
只写审计根 gtbox-audit-20261220\ui-lifecycle-regression 与 tools\ui-lifecycle-regression\runs\<stamp>。
必须用 Windows PowerShell 5.1 -STA 运行。不改产品源码/版本号。
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = 'E:\Downloads\DeepSeek\GTBox',
    [string]$AuditRoot = 'E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-lifecycle-regression',
    [string]$Stamp = 'r15-18710-final',
    [string]$SettingsTemplate = 'E:\Downloads\DeepSeek\gtbox-audit-20261218\queue-ui-selftest-iso\settings.json',
    [string]$ExePath = '',
    [switch]$SkipSlow
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

if (-not ('UiLifeNative' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class UiLifeNative {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int n);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);
    [DllImport("user32.dll")] public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
    [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    public static IntPtr[] WindowsOf(int pid) {
        var list = new List<IntPtr>();
        EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == (uint)pid) list.Add(h); return true; }, IntPtr.Zero);
        return list.ToArray();
    }
    public static string TitleOf(IntPtr h) { var sb = new StringBuilder(512); GetWindowText(h, sb, sb.Capacity); return sb.ToString(); }
    public static string ClassOf(IntPtr h) { var sb = new StringBuilder(256); GetClassName(h, sb, sb.Capacity); return sb.ToString(); }
}
'@
}
[void][UiLifeNative]::SetProcessDPIAware()

$script:StartedAt = Get-Date
if (-not $Stamp) { $Stamp = $script:StartedAt.ToString('yyyyMMdd-HHmmss') }
$script:RepoRoot = [IO.Path]::GetFullPath($RepoRoot).TrimEnd('\')
$script:AuditRoot = [IO.Path]::GetFullPath($AuditRoot).TrimEnd('\')
$script:DataDir = Join-Path $script:AuditRoot 'data'
$script:SlowDataDir = Join-Path $script:AuditRoot 'data-slow'
$script:GameDir = Join-Path $script:AuditRoot 'games\DemoMv-Lifecycle'
$script:OutDir = Join-Path $script:AuditRoot 'out'
$script:EvidenceDir = Join-Path $script:RepoRoot ('tools\ui-lifecycle-regression\runs\' + $Stamp)
$script:Exe = if ($ExePath) { [IO.Path]::GetFullPath($ExePath) } else { Join-Path $script:RepoRoot 'src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe' }
$script:AppDir = Split-Path -Parent $script:Exe
$script:TestWinScript = Join-Path $script:RepoRoot 'tools\ui-lifecycle-regression\ocr-test-window.ps1'
$script:OcrReadDll = Join-Path $script:RepoRoot 'tools\ui-lifecycle-regression\ocr-read\bin\Debug\net10.0-windows10.0.19041.0\OcrRead.dll'
$script:Utf8 = New-Object System.Text.UTF8Encoding($false)
$script:Checks = New-Object System.Collections.ArrayList
$script:Timeline = New-Object System.Collections.ArrayList
$script:Proc = $null
$script:TwProc = $null
$script:SlowProc = $null
$script:MainWin = $null
$script:MainHwnd = [IntPtr]::Zero
$script:AppPid = 0
$script:TwInfo = $null
$script:OriginalClipboard = $null
$script:DataDirInUse = $script:DataDir
$script:HotkeyThreadPid = 0

foreach ($d in @($script:OutDir, $script:EvidenceDir)) { if (-not (Test-Path -LiteralPath $d)) { [void](New-Item -ItemType Directory -Path $d -Force) } }
if (-not $script:AuditRoot.StartsWith('E:\Downloads\DeepSeek\gtbox-audit-', [StringComparison]::OrdinalIgnoreCase)) { throw "拒绝在非审计根下操作：$($script:AuditRoot)" }
function Assert-UnderAudit([string]$Path) {
    $full = [IO.Path]::GetFullPath($Path)
    if (-not $full.StartsWith($script:AuditRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "隔离路径校验失败：$full" }
    return $full
}

function Now { (Get-Date).ToString('HH:mm:ss.fff') }
function Note([string]$m) {
    $line = (Now) + ' ' + $m
    [void]$script:Timeline.Add($line)
    Write-Host $line
    try { Add-Content -LiteralPath (Join-Path $script:EvidenceDir 'run.log') -Value $line -Encoding UTF8 } catch { }
}
function Check([string]$id, [string]$desc, [bool]$ok, [string]$detail = '') {
    [void]$script:Checks.Add([ordered]@{ id = $id; desc = $desc; ok = $ok; detail = $detail; at = (Get-Date).ToString('o') })
    $tag = if ($ok) { 'PASS' } else { 'FAIL' }
    $msg = "[{0}] {1} {2} :: {3}" -f $tag, $id, $desc, $detail
    Write-Host $msg
    try { Add-Content -LiteralPath (Join-Path $script:EvidenceDir 'run.log') -Value ((Now) + ' ' + $msg) -Encoding UTF8 } catch { }
    try { Flush-Results } catch { }
}
function Write-TextFile([string]$path, [string]$text) {
    $dir = Split-Path -Parent $path; if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void](New-Item -ItemType Directory -Path $dir -Force) }
    [IO.File]::WriteAllText($path, $text, $script:Utf8)
}
function Save-Ev([string]$name, $obj) {
    $p = Join-Path $script:EvidenceDir $name
    Write-TextFile $p (($obj | ConvertTo-Json -Depth 20) + "`n")
    return $p
}
function Get-Sha256([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }
function Flush-Results {
    $exeMeta = if (Test-Path -LiteralPath $script:Exe) { Get-Item -LiteralPath $script:Exe } else { $null }
    $dllPath = Join-Path $script:AppDir 'GTBox.dll'
    $obj = [ordered]@{
        stamp = $Stamp; at = (Get-Date).ToString('o'); checks = @($script:Checks); timeline = @($script:Timeline)
        pid = $script:AppPid; auditRoot = $script:AuditRoot; dataDir = $script:DataDirInUse; exe = $script:Exe
        exeFileVersion = if ($exeMeta) { [string]$exeMeta.VersionInfo.FileVersion } else { '' }
        exeProductVersion = if ($exeMeta) { [string]$exeMeta.VersionInfo.ProductVersion } else { '' }
        exeMtime = if ($exeMeta) { $exeMeta.LastWriteTime.ToString('o') } else { '' }
        exeSha256 = if ($exeMeta) { Get-Sha256 $script:Exe } else { '' }
        dllMtime = if (Test-Path -LiteralPath $dllPath) { (Get-Item -LiteralPath $dllPath).LastWriteTime.ToString('o') } else { 'n/a' }
    }
    Write-TextFile (Join-Path $script:EvidenceDir 'checks.json') (($obj | ConvertTo-Json -Depth 16) + "`n")
}

function Wait-Until([scriptblock]$cond, [double]$timeoutSec = 10, [int]$pollMs = 100) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $timeoutSec) {
        try { if (& $cond) { return $true } } catch { }
        Start-Sleep -Milliseconds $pollMs
    }
    return $false
}

# ---------------- 原生输入：真实热键 / 鼠标 / 键盘 ----------------
function Send-Hotkey([byte]$keyVk) {
    $mods = @(0x11, 0x12, 0x10)  # Ctrl, Alt, Shift
    foreach ($m in $mods) { [UiLifeNative]::keybd_event([byte]$m, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 30 }
    [UiLifeNative]::keybd_event($keyVk, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 40
    [UiLifeNative]::keybd_event($keyVk, 0, 2, [UIntPtr]::Zero); Start-Sleep -Milliseconds 25
    foreach ($m in @(0x10, 0x12, 0x11)) { [UiLifeNative]::keybd_event([byte]$m, 0, 2, [UIntPtr]::Zero); Start-Sleep -Milliseconds 25 }
}
function Send-F9 { Send-Hotkey ([byte]0x78) }
function Send-F8 { Send-Hotkey ([byte]0x77) }
function Send-Esc {
    [UiLifeNative]::keybd_event([byte]0x1B, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 35
    [UiLifeNative]::keybd_event([byte]0x1B, 0, 2, [UIntPtr]::Zero); Start-Sleep -Milliseconds 35
}
function Send-CtrlKey([byte]$keyVk) {
    [UiLifeNative]::keybd_event([byte]0x11, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 35
    [UiLifeNative]::keybd_event($keyVk, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 45
    [UiLifeNative]::keybd_event($keyVk, 0, 2, [UIntPtr]::Zero); Start-Sleep -Milliseconds 30
    [UiLifeNative]::keybd_event([byte]0x11, 0, 2, [UIntPtr]::Zero); Start-Sleep -Milliseconds 35
}
function Invoke-LeftClick([int]$x, [int]$y) {
    [void][UiLifeNative]::SetCursorPos($x, $y); Start-Sleep -Milliseconds 90
    [UiLifeNative]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 50
    [UiLifeNative]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 80
}
function Invoke-RightClick([int]$x, [int]$y) {
    [void][UiLifeNative]::SetCursorPos($x, $y); Start-Sleep -Milliseconds 90
    [UiLifeNative]::mouse_event(0x0008, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 55
    [UiLifeNative]::mouse_event(0x0010, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 80
}
function Invoke-Drag([int]$x1, [int]$y1, [int]$x2, [int]$y2) {
    [void][UiLifeNative]::SetCursorPos($x1, $y1); Start-Sleep -Milliseconds 140
    [UiLifeNative]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 120
    for ($i = 1; $i -le 10; $i++) {
        $mx = [int]($x1 + ($x2 - $x1) * $i / 10); $my = [int]($y1 + ($y2 - $y1) * $i / 10)
        [void][UiLifeNative]::SetCursorPos($mx, $my); Start-Sleep -Milliseconds 40
    }
    Start-Sleep -Milliseconds 120
    [UiLifeNative]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 100
}
function Set-ClipboardText([string]$text) {
    for ($i = 0; $i -lt 15; $i++) {
        try { [System.Windows.Forms.Clipboard]::SetText($text); return $true } catch { Start-Sleep -Milliseconds 90 }
    }
    return $false
}
function Get-ClipboardSnapshot {
    try {
        if ([System.Windows.Forms.Clipboard]::ContainsText()) { return @{ HadText = $true; Text = [System.Windows.Forms.Clipboard]::GetText() } }
        return @{ HadText = $false; Text = '' }
    } catch { return @{ HadText = $false; Text = ''; Error = $_.Exception.Message } }
}
function Restore-ClipboardSnapshot($snap) {
    try { if ($snap -and $snap.HadText) { [void](Set-ClipboardText ([string]$snap.Text)) } else { [System.Windows.Forms.Clipboard]::Clear() } } catch { }
}

# ---------------- UIA 读取 ----------------
function Get-AppTopWindows([int]$AppPid, [bool]$VisibleOnly = $true) {
    $list = @()
    foreach ($h in [UiLifeNative]::WindowsOf($AppPid)) {
        try {
            $vis = [bool][UiLifeNative]::IsWindowVisible($h)
            if ($VisibleOnly -and -not $vis) { continue }
            $el = [System.Windows.Automation.AutomationElement]::FromHandle($h)
            if ($null -eq $el) { continue }
            $r = New-Object UiLifeNative+RECT
            [void][UiLifeNative]::GetWindowRect($h, [ref]$r)
            $list += [pscustomobject]@{ Hwnd = $h; Element = $el; Title = [UiLifeNative]::TitleOf($h); Class = [UiLifeNative]::ClassOf($h); Rect = $r; Visible = $vis }
        } catch { }
    }
    return $list
}
function Find-DescByAid($Root, [string]$Aid) {
    try {
        $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Aid)
        return $Root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
    } catch { return $null }
}
function Find-DescByName($Root, [string]$Name) {
    try {
        $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $Name)
        return $Root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
    } catch { return $null }
}
function Get-ElementText($el) {
    if ($null -eq $el) { return '' }
    try {
        $tp = $el.GetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern)
        $t = $tp.GetText(-1)
        if ($null -ne $t -and ([string]$t).Trim().Length -gt 0) { return ([string]$t).Trim() }
    } catch { }
    try { $h = [string]$el.Current.HelpText; if ($h.Trim().Length -gt 0) { return $h.Trim() } } catch { }
    try { return ([string]$el.Current.Name).Trim() } catch { return '' }
}
function Get-RectOf($el) {
    try {
        $b = $el.Current.BoundingRectangle
        return [ordered]@{ x = [math]::Round($b.X); y = [math]::Round($b.Y); w = [math]::Round($b.Width); h = [math]::Round($b.Height) }
    } catch { return $null }
}
function Get-WindowSnapshot($WinEl) {
    $texts = New-Object System.Collections.ArrayList
    $buttons = New-Object System.Collections.ArrayList
    $edits = New-Object System.Collections.ArrayList
    $all = @()
    try { $all = @($WinEl.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)) } catch { }
    foreach ($e in $all) {
        try {
            $ct = $e.Current.ControlType.ProgrammaticName -replace '^ControlType\.', ''
            $name = [string]$e.Current.Name; $aid = [string]$e.Current.AutomationId; $help = [string]$e.Current.HelpText
            if ($ct -eq 'Edit') {
                $val = ''; $ro = $null
                try { $vp = $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current; $val = [string]$vp.Value; $ro = [bool]$vp.IsReadOnly } catch { }
                [void]$edits.Add([ordered]@{ name = $name; aid = $aid; help = $help; value = $val; isReadOnly = $ro; enabled = [bool]$e.Current.IsEnabled; offscreen = [bool]$e.Current.IsOffscreen; rect = (Get-RectOf $e) })
            } elseif ($ct -eq 'Button') {
                [void]$buttons.Add([ordered]@{ name = $name; aid = $aid; enabled = [bool]$e.Current.IsEnabled; offscreen = [bool]$e.Current.IsOffscreen; rect = (Get-RectOf $e) })
            } elseif ($ct -eq 'Text') {
                [void]$texts.Add([ordered]@{ name = $name; aid = $aid; help = $help; textPattern = (Get-ElementText $e); offscreen = [bool]$e.Current.IsOffscreen })
            }
        } catch { }
    }
    return [ordered]@{ at = (Get-Date).ToString('o'); name = [string]$WinEl.Current.Name; aid = [string]$WinEl.Current.AutomationId; texts = @($texts); buttons = @($buttons); edits = @($edits) }
}
function Save-Ui([string]$Label, $WinEl) {
    $snap = Get-WindowSnapshot $WinEl
    [void](Save-Ev ($Label + '.ui.json') $snap)
    return $snap
}
function Get-ClipboardState($WinEl) {
    $res = [ordered]@{ at = (Get-Date).ToString('o'); status = ''; source = ''; target = ''; sourceReadOnly = $null; retryEnabled = $null; copyEnabled = $null }
    $src = Find-DescByAid $WinEl 'SourceBox'; $tgt = Find-DescByAid $WinEl 'TargetBox'; $status = Find-DescByAid $WinEl 'StatusText'
    $retry = Find-DescByAid $WinEl 'RetryButton'; $copy = Find-DescByAid $WinEl 'CopyButton'
    try { if ($src) { $vp = $src.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current; $res.source = [string]$vp.Value; $res.sourceReadOnly = [bool]$vp.IsReadOnly } } catch { $res.sourceError = $_.Exception.Message }
    try { if ($tgt) { $vp = $tgt.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current; $res.target = [string]$vp.Value } } catch { $res.targetError = $_.Exception.Message }
    try { if ($retry) { $res.retryEnabled = [bool]$retry.Current.IsEnabled; $res.retryRect = (Get-RectOf $retry) } } catch { }
    try { if ($copy) { $res.copyEnabled = [bool]$copy.Current.IsEnabled; $res.copyRect = (Get-RectOf $copy) } } catch { }
    try { if ($src) { $res.sourceRect = (Get-RectOf $src) } } catch { }
    try { if ($tgt) { $res.targetRect = (Get-RectOf $tgt) } } catch { }
    if ($status) {
        $res.status = Get-ElementText $status
        try { $res.statusName = [string]$status.Current.Name; $res.statusHelp = [string]$status.Current.HelpText; $res.statusAid = [string]$status.Current.AutomationId } catch { }
        try { $res.statusRect = Get-RectOf $status } catch { }
    }
    return $res
}

function Find-ClipboardWindow {
    foreach ($w in @(Get-AppTopWindows $script:AppPid $true)) {
        if ($w.Hwnd -eq $script:MainHwnd) { continue }
        try { $s = Find-DescByAid $w.Element 'SourceBox'; if ($null -ne $s) { return $w } } catch { }
    }
    return $null
}
function Find-OverlayWindow {
    foreach ($w in @(Get-AppTopWindows $script:AppPid $true)) {
        if ($w.Hwnd -eq $script:MainHwnd) { continue }
        try {
            if ($w.Title -match '框选') { return $w }
            if ([string]$w.Element.Current.Name -match '遮罩') { return $w }
            $c = Find-DescByAid $w.Element 'RootCanvas'; if ($null -ne $c) { return $w }
        } catch { }
    }
    return $null
}
function Wait-ClipboardWindow([double]$TimeoutSec = 5) {
    $script:WaitClipFound = $null
    [void](Wait-Until { $script:WaitClipFound = Find-ClipboardWindow; return ($null -ne $script:WaitClipFound) } $TimeoutSec 100)
    return $script:WaitClipFound
}
function Wait-Overlay([double]$TimeoutSec = 5) {
    $script:WaitOverlayFound = $null
    [void](Wait-Until { $script:WaitOverlayFound = Find-OverlayWindow; return ($null -ne $script:WaitOverlayFound) } $TimeoutSec 60)
    return $script:WaitOverlayFound
}
function Wait-OverlayGone([double]$TimeoutSec = 6) {
    return (Wait-Until { return ($null -eq (Find-OverlayWindow)) } $TimeoutSec 80)
}
function Wait-ClipboardSettled([double]$TimeoutSec = 25) {
    $script:SettledWin = $null; $script:SettledState = $null
    $ok = Wait-Until {
        $w = Find-ClipboardWindow
        if ($null -ne $w) {
            $st = Get-ClipboardState $w.Element
            $busy = ($st.status -match '正在翻译剪贴板文本|正在识别截图文字|正在翻译修改后的 OCR 原文')
            if (($st.retryEnabled -eq $true) -and (-not $busy)) { $script:SettledWin = $w; $script:SettledState = $st; return $true }
        }
        return $false
    } $TimeoutSec 90
    if ($ok) { return $script:SettledWin }
    return $null
}

function Save-WindowShot([string]$Label, $Win) {
    try {
        $r = New-Object UiLifeNative+RECT
        if (-not [UiLifeNative]::GetWindowRect($Win.Hwnd, [ref]$r)) { return $null }
        $w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
        if ($w -le 0 -or $h -le 0 -or $w -gt 4000 -or $h -gt 3000) { return $null }
        $bmp = New-Object System.Drawing.Bitmap($w, $h)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($r.Left, $r.Top, 0, 0, (New-Object System.Drawing.Size($w, $h)))
        $g.Dispose()
        $p = Join-Path $script:EvidenceDir ($Label + '.png')
        $bmp.Save($p, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
        return $p
    } catch { Note "Save-WindowShot($Label) 异常：$($_.Exception.Message)"; return $null }
}
function Save-FullShot([string]$Label) {
    try {
        $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
        $bmp = New-Object System.Drawing.Bitmap($b.Width, $b.Height)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($b.Left, $b.Top, 0, 0, (New-Object System.Drawing.Size($b.Width, $b.Height)))
        $g.Dispose()
        $p = Join-Path $script:EvidenceDir ($Label + '.png')
        $bmp.Save($p, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
        return $p
    } catch { Note "Save-FullShot($Label) 异常：$($_.Exception.Message)"; return $null }
}

# 状态 TextBlock 用 AutomationProperties.Name 固定为「剪贴板翻译状态」，WPF UIA 只暴露固定标签，
# 不暴露动态 StatusText.Text。这里对已保存窗口截图的状态行裁剪 + 3 倍放大后做本机 Windows OCR，
# 仅作为状态文案的旁证（原文/译文/按钮状态仍全部来自 UIA）。
function Read-StatusOcr([string]$Label, $Win, $Rect) {
    $result = @{ raw = ''; norm = ''; image = '' }
    try {
        $shot = Join-Path $script:EvidenceDir ($Label + '.png')
        if (-not (Test-Path -LiteralPath $shot)) { [void](Save-WindowShot $Label $Win) }
        if ((Test-Path -LiteralPath $shot) -and $Rect -and ($Rect.w -gt 0) -and ($Rect.h -gt 0) -and (Test-Path -LiteralPath $script:OcrReadDll)) {
            $wr = New-Object UiLifeNative+RECT
            [void][UiLifeNative]::GetWindowRect($Win.Hwnd, [ref]$wr)
            $lx = [int]($Rect.x - $wr.Left - 4); $ly = [int]($Rect.y - $wr.Top - 4); $lw = [int]($Rect.w + 8); $lh = [int]($Rect.h + 8)
            $src = [System.Drawing.Image]::FromFile($shot)
            if ($lx -lt 0) { $lx = 0 }; if ($ly -lt 0) { $ly = 0 }
            if ($lx + $lw -gt $src.Width) { $lw = $src.Width - $lx }
            if ($ly + $lh -gt $src.Height) { $lh = $src.Height - $ly }
            if ($lw -gt 0 -and $lh -gt 0) {
                $crop = New-Object System.Drawing.Bitmap($lw, $lh)
                $g = [System.Drawing.Graphics]::FromImage($crop)
                $g.DrawImage($src, (New-Object System.Drawing.Rectangle(0, 0, $lw, $lh)), (New-Object System.Drawing.Rectangle($lx, $ly, $lw, $lh)), [System.Drawing.GraphicsUnit]::Pixel)
                $g.Dispose(); $src.Dispose()
                $scale = 3
                $big = New-Object System.Drawing.Bitmap(($lw * $scale), ($lh * $scale))
                $g2 = [System.Drawing.Graphics]::FromImage($big)
                $g2.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $g2.DrawImage($crop, 0, 0, $big.Width, $big.Height); $g2.Dispose(); $crop.Dispose()
                $tmp = Join-Path $script:EvidenceDir ($Label + '-ocr-status.png')
                $big.Save($tmp, [System.Drawing.Imaging.ImageFormat]::Png); $big.Dispose()
                $out = & dotnet $script:OcrReadDll $tmp zh-Hans-CN 2>$null
                $raw = (($out | Select-Object -Skip 1) -join ' ').Trim()
                $result.raw = $raw; $result.norm = ($raw -replace '\s+', ''); $result.image = $tmp
            } else { $src.Dispose() }
        }
    } catch { $result.raw = 'OCR_ERR:' + $_.Exception.Message }
    return $result
}

function Get-WindowListEvidence([string]$Label) {
    $rows = @()
    foreach ($w in @(Get-AppTopWindows $script:AppPid $false)) {
        $nm = ''; try { $nm = [string]$w.Element.Current.Name } catch { }
        $rows += [ordered]@{ hwnd = ('0x' + $w.Hwnd.ToInt64().ToString('X')); visible = $w.Visible; title = $w.Title; name = $nm; cls = $w.Class; rect = @($w.Rect.Left, $w.Rect.Top, ($w.Rect.Right - $w.Rect.Left), ($w.Rect.Bottom - $w.Rect.Top)) }
    }
    [void](Save-Ev ($Label + '.windows.json') $rows)
    return $rows
}

# ---------------- 环境准备（隔离净化） ----------------
function Initialize-IsolatedData([string]$Dir, [string]$ProviderId, [string]$BaseUrl = '', [string]$Model = '') {
    $full = Assert-UnderAudit $Dir
    if (Test-Path -LiteralPath $full) { Remove-Item -LiteralPath $full -Recurse -Force }
    foreach ($sub in @('projects', 'backups', 'logs', 'tmp', 'covers', 'save-backups', 'save-edits')) { [void](New-Item -ItemType Directory -Path (Join-Path $full $sub) -Force) }
    $settings = Get-Content -LiteralPath $SettingsTemplate -Raw -Encoding UTF8 | ConvertFrom-Json
    $patch = [ordered]@{
        ProviderId = $ProviderId; SourceLang = 'ja'; TargetLang = 'zh-CN'; UpdateAutoCheck = $false; UpdateFeedUrl = ''
        AutoCoverOnLaunch = $false; AutoScanGlossary = $false; LastGameId = 'ui-life-demo'; UseGlossary = $false
        CacheEnabled = $false; ContextScope = 'off'; WindowWidth = 1320; WindowHeight = 840
        FallbackProviderIds = @(); FallbackAllowPaidProviders = $false; Concurrency = 1
        AutoApplyAfterQueue = $false; UsageBudgetTokens = 0
    }
    foreach ($k in $patch.Keys) { $settings | Add-Member -NotePropertyName $k -NotePropertyValue $patch[$k] -Force }
    if ($settings.PSObject.Properties.Name -contains 'Providers' -and $null -ne $settings.Providers) {
        foreach ($p in @($settings.Providers)) {
            if ($p.Id -eq $ProviderId) { $p.Enabled = $true; $p.ApiKey = $(if ($BaseUrl) { 'sk-local-fake-not-a-secret' } else { '' }); if ($BaseUrl) { $p.BaseUrl = $BaseUrl }; if ($Model) { $p.Model = $Model }; if ($ProviderId -eq 'echo') { $p.BaseUrl = ''; $p.Model = '' } }
            else { $p.Enabled = $false; $p.ApiKey = '' }
        }
    }
    Write-TextFile (Join-Path $full 'settings.json') (($settings | ConvertTo-Json -Depth 12) + "`n")
    $nowMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
    $lib = @([ordered]@{
        Id = 'ui-life-demo'; ExePath = (Join-Path $script:GameDir 'Game.exe'); RootDir = $script:GameDir
        EngineId = 'mv'; EngineName = 'RPG Maker MV'; Title = 'DemoMv Lifecycle UI 回归（隔离）'; TitleTranslated = ''
        CoverPath = ''; AddedAt = $nowMs; LastLaunchAt = 0; Notes = 'ui-lifecycle-regression isolated copy'; Favorite = $false; RunInJapanese = $false; TagIds = @()
    })
    Write-TextFile (Join-Path $full 'library.json') ((ConvertTo-Json -InputObject $lib -Depth 8) + "`n")
    Write-TextFile (Join-Path $full 'glossary.json') "[]`n"
    return $full
}
function Start-App([string]$Tag, [string]$Dir) {
    if (-not (Test-Path -LiteralPath $script:Exe)) { throw "找不到被测 exe：$($script:Exe)" }
    $script:DataDirInUse = $Dir
    Note "[$Tag] 启动 $($script:Exe)（GTBOX_DATA_DIR=$Dir）"
    $env:GTBOX_DATA_DIR = $Dir
    $env:GTBOX_NEWFRONT_PAGE = '1'
    $script:Proc = Start-Process -FilePath $script:Exe -WorkingDirectory $script:AppDir -PassThru
    Remove-Item Env:\GTBOX_DATA_DIR -ErrorAction SilentlyContinue
    Remove-Item Env:\GTBOX_NEWFRONT_PAGE -ErrorAction SilentlyContinue
    $script:AppPid = [int]$script:Proc.Id
    $script:MainWin = $null; $script:MainHwnd = [IntPtr]::Zero
    $found = Wait-Until {
        $h = $script:Proc.MainWindowHandle
        if ($h -eq [IntPtr]::Zero) { $script:Proc.Refresh(); $h = $script:Proc.MainWindowHandle }
        if ($h -ne [IntPtr]::Zero) {
            $el = $null; try { $el = [System.Windows.Automation.AutomationElement]::FromHandle($h) } catch { }
            if ($null -ne $el) {
                try { if ([string]$el.Current.Name -match 'GTBox' -or $null -ne (Find-DescByName $el '写回游戏文件') -or $null -ne (Find-DescByName $el '开始翻译')) { $script:MainWin = $el; $script:MainHwnd = $h; return $true } } catch { }
            }
        }
        return $false
    } 50 250
    if (-not $found) {
        [void](Get-WindowListEvidence ($Tag + '-startup-failed'))
        throw "[$Tag] 主窗口未在 50 秒内出现"
    }
    [void][UiLifeNative]::ShowWindow($script:MainHwnd, 9)
    [void][UiLifeNative]::SetForegroundWindow($script:MainHwnd)
    Note "[$Tag] 主窗口就绪 pid=$($script:AppPid) hwnd=0x$($script:MainHwnd.ToInt64().ToString('X')) title=«$([string]$script:MainWin.Current.Name)»"
    $loaded = Wait-Until { $b = Find-DescByName $script:MainWin '写回游戏文件'; return ($null -ne $b) } 30 250
    Note "[$Tag] 主界面按钮就绪=$loaded"
    return $loaded
}
function Stop-App([string]$Tag) {
    try {
        if ($script:Proc -and -not $script:Proc.HasExited) {
            [void]$script:Proc.CloseMainWindow()
            $exited = $script:Proc.WaitForExit(5000)
            if (-not $exited) {
                Note "[$Tag] CloseMainWindow 5s 未退出，仅结束本次启动的 pid=$($script:AppPid)"
                Stop-Process -Id $script:AppPid -Force -ErrorAction SilentlyContinue
            } else { Note "[$Tag] 已正常退出 pid=$($script:AppPid)" }
        }
    } catch { Note "[$Tag] 停止应用异常：$($_.Exception.Message)" }
    $script:Proc = $null; $script:MainWin = $null; $script:MainHwnd = [IntPtr]::Zero
}

function Click-RetryButton($Win) {
    $btn = Find-DescByAid $Win.Element 'RetryButton'
    if ($null -eq $btn) { return $false }
    $r = Get-RectOf $btn
    if ($null -eq $r -or $r.w -le 0 -or $r.h -le 0) { return $false }
    Invoke-LeftClick ([int]($r.x + $r.w / 2)) ([int]($r.y + $r.h / 2))
    return $true
}

function Get-IsolatedSettingsSnapshot {
    $p = Join-Path $script:DataDirInUse 'settings.json'
    for ($i = 0; $i -lt 8; $i++) {
        try {
            if (Test-Path -LiteralPath $p) { return (Get-Content -LiteralPath $p -Raw -Encoding UTF8 | ConvertFrom-Json) }
        } catch { }
        Start-Sleep -Milliseconds 80
    }
    return $null
}
function Wait-IsolatedSourceLang([string]$Expected, [double]$TimeoutSec = 4) {
    $script:F22LastSettings = $null
    $ok = Wait-Until {
        $s = Get-IsolatedSettingsSnapshot
        if ($null -ne $s) { $script:F22LastSettings = $s; if ([string]$s.SourceLang -eq $Expected) { return $true } }
        return $false
    } $TimeoutSec 100
    if (-not $ok) { $script:F22LastSettings = Get-IsolatedSettingsSnapshot }
    return $ok
}
function Get-FakeOpenAiRequests([string]$LogPath) {
    $rows = @()
    if (Test-Path -LiteralPath $LogPath) {
        try {
            foreach ($ln in @(Get-Content -LiteralPath $LogPath -Encoding UTF8 -ErrorAction SilentlyContinue)) {
                if (-not $ln -or $ln.Trim().Length -eq 0) { continue }
                try { $o = $ln | ConvertFrom-Json; if ($o.type -eq 'request') { $rows += $o } } catch { }
            }
        } catch { }
    }
    return $rows
}
function Get-AllCombosEvidence($Root, [string]$Label) {
    $rows = @()
    try {
        foreach ($e in @($Root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition))) {
            try {
                if (($e.Current.ControlType.ProgrammaticName -replace '^ControlType\.', '') -ne 'ComboBox') { continue }
                $sel = @()
                try { $sp = $e.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern); foreach ($si in @($sp.Current.GetSelection())) { $sel += [string]$si.Current.Name } } catch { }
                $rows += [ordered]@{ aid = [string]$e.Current.AutomationId; name = [string]$e.Current.Name; offscreen = [bool]$e.Current.IsOffscreen; enabled = [bool]$e.Current.IsEnabled; selected = @($sel); rect = (Get-RectOf $e) }
            } catch { }
        }
    } catch { }
    [void](Save-Ev ($Label + '.json') $rows)
    return $rows
}

function Select-OcrLanguage([string]$ComboAid, [string]$PreferPattern) {
    $res = @{ ok = $false; chosen = ''; names = @(); error = '' }
    $combo = Find-DescByAid $script:MainWin $ComboAid
    if ($null -eq $combo) { $res.error = 'combo-not-found'; return $res }
    try {
        $ec = $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
        if ($ec.Current.ExpandCollapseState -eq [System.Windows.Automation.ExpandCollapseState]::Collapsed) { $ec.Expand(); Start-Sleep -Milliseconds 400 }
        Start-Sleep -Milliseconds 300
        $ctCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
        $candidates = New-Object System.Collections.ArrayList
        try { foreach ($it in @($combo.FindAll([System.Windows.Automation.TreeScope]::Descendants, $ctCond))) { [void]$candidates.Add($it) } } catch { }
        try { foreach ($it in @([System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Descendants, $ctCond))) { [void]$candidates.Add($it) } } catch { }
        $names = @(); $chosen = $null
        foreach ($it in $candidates) {
            try {
                $nm = [string]$it.Current.Name
                if ($nm) {
                    if (($nm.Length -le 24) -and ($nm -match 'ja-JP|en-US|zh-CN') -and ($names -notcontains $nm)) { $names += $nm }
                    if (($null -eq $chosen) -and ($nm -match $PreferPattern)) { $chosen = $it }
                }
            } catch { }
        }
        $res.names = $names
        if ($null -ne $chosen) {
            try { $chosen.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 300 } catch { $res.error = 'select-failed:' + $_.Exception.Message }
        } else { $res.error = 'item-not-found' }
        try { if ($ec.Current.ExpandCollapseState -ne [System.Windows.Automation.ExpandCollapseState]::Collapsed) { $ec.Collapse() } } catch { }
        Start-Sleep -Milliseconds 200
        try {
            $sel = $combo.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
            if ($sel -and $sel.Length -gt 0) { $res.chosen = [string]$sel[0].Current.Name }
        } catch { }
        $res.ok = ($null -ne $chosen) -and ($res.chosen -match $PreferPattern)
    } catch { $res.error = $_.Exception.Message }
    return $res
}

$exitCode = 0
$slowChecks = @()
try {
    if (-not (Test-Path -LiteralPath $script:TestWinScript)) { throw "缺少测试文字窗脚本：$($script:TestWinScript)" }
    if (-not (Test-Path -LiteralPath $script:Exe)) { throw "找不到被测 exe：$($script:Exe)" }
    if (-not (Test-Path -LiteralPath $SettingsTemplate)) { throw "找不到设置模板：$($SettingsTemplate)" }
    Get-Process GTBox -ErrorAction SilentlyContinue | ForEach-Object { throw "检测到已有 GTBox 进程 pid=$($_.Id)，为避免干扰其它 UI 自动化，退出。" }

    $script:OriginalClipboard = Get-ClipboardSnapshot
    Note "===== 准备隔离环境：$($script:AuditRoot) ====="
    foreach ($p in @($script:DataDir, $script:SlowDataDir, $script:GameDir, $script:OutDir)) { [void](Assert-UnderAudit $p); if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Recurse -Force } }
    [void](New-Item -ItemType Directory -Path $script:GameDir -Force)
    [void](New-Item -ItemType Directory -Path $script:OutDir -Force)
    $fixture = Join-Path $script:RepoRoot 'tests\fixtures\DemoMv'
    if (-not (Test-Path -LiteralPath (Join-Path $fixture 'www\data\Map001.json'))) { throw "找不到 DemoMv 夹具：$fixture" }
    Copy-Item -Path (Join-Path $fixture '*') -Destination $script:GameDir -Recurse -Force
    [void](Initialize-IsolatedData $script:DataDir 'echo')
    Note '隔离数据：仅复制模板 settings.json 并净化（echo、无真实库/项目/密钥）；library.json 仅含 DemoMv 隔离副本；真实 data-wiring-visual 未被修改。'
    $exeMeta = Get-Item -LiteralPath $script:Exe; $vi = $exeMeta.VersionInfo
    Note "被测 exe：FileVersion=$($vi.FileVersion) ProductVersion=$($vi.ProductVersion) mtime=$($exeMeta.LastWriteTime.ToString('o')) sha256=$(Get-Sha256 $script:Exe)"
    Check 'ENV-01' '被测 exe 版本/哈希与隔离数据已记录' ($vi.FileVersion -match '^1\.87\.(?:[3-9]|10)\.0$') ("FileVersion=$($vi.FileVersion)；ProductVersion=$($vi.ProductVersion)；mtime=$($exeMeta.LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss'))；sha256=$(Get-Sha256 $script:Exe)（Debug 输出实际版本以本字段为准）")

    $loadedMain = Start-App 'S1' $script:DataDir
    [void](Save-Ui '00-main-startup' $script:MainWin)
    Check 'ENV-02' 'GTBox 隔离数据启动成功，主窗口可用' ([bool]$loadedMain) ("pid=$($script:AppPid)；title=«$([string]$script:MainWin.Current.Name)»")
    # 记下主窗口 OCR 语言下拉项，便于解释默认语言
    $comboInfo = @()
    try {
        foreach ($e in @($script:MainWin.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition))) {
            try { if (($e.Current.ControlType.ProgrammaticName -replace '^ControlType\.', '') -eq 'ComboBox' -and ([string]$e.Current.AutomationId -match 'Ocr')) { $comboInfo += [ordered]@{ aid = [string]$e.Current.AutomationId; name = [string]$e.Current.Name; rect = (Get-RectOf $e) } } } catch { }
        }
    } catch { }
    [void](Save-Ev '00-ocr-combos.json' $comboInfo)
    # Windows OCR：本机默认选中 ja-JP，但对隔离白底窗的 Arial 数字不识别；通过真实 UI 下拉选择 en-US
    # （本机已安装 en-US / ja / zh-Hans-CN；app 自己的 OCR 探针 ja 读空白、en-US 与 zh-Hans-CN 读 2468）。
    $ocrSel = Select-OcrLanguage 'OcrLanguageCombo' 'en-US|英语|English'
    if (-not $ocrSel.ok) {
        $namesText = @($ocrSel.names) -join ' | '
        Note "OCR 语言 en-US 选择未成功（$($ocrSel.error)）；候选=«$namesText»；尝试 zh-CN"
        $ocrSel2 = Select-OcrLanguage 'OcrLanguageCombo' 'zh-CN|中文|Chinese'
        if ($ocrSel2.ok) { $ocrSel = $ocrSel2 }
    }
    [void](Save-Ev '00-ocr-language-selection.json' $ocrSel)
    Check 'ENV-03' '通过真实 UI 下拉选择 OCR 语言为 en-US（或 zh-CN），用于识别白底窗 2468' ([bool]$ocrSel.ok) ("chosen=«$($ocrSel.chosen)»；候选=«$(@($ocrSel.names) -join ' | ')»；error=«$($ocrSel.error)»")

    # 最小化主窗口，避免遮住被截屏的白底测试窗；全局热键注册在主窗口 HWND 上，最小化仍可用。
    [void][UiLifeNative]::ShowWindow($script:MainHwnd, 6)
    Start-Sleep -Milliseconds 500

    $twReady = Join-Path $script:EvidenceDir 'testwin-ready.json'
    if (Test-Path -LiteralPath $twReady) { Remove-Item -LiteralPath $twReady -Force }
    $psExe = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $twArgs = @('-NoProfile', '-STA', '-ExecutionPolicy', 'Bypass', '-File', $script:TestWinScript, '-X', '1040', '-Y', '130', '-W', '860', '-H', '560', '-Text', '2468', '-ReadyFile', $twReady)
    $script:TwProc = Start-Process -FilePath $psExe -ArgumentList $twArgs -PassThru
    $twOk = Wait-Until { return (Test-Path -LiteralPath $twReady) } 15 150
    if (-not $twOk) { throw 'OCR 白底测试窗未就绪' }
    $script:TwInfo = Get-Content -LiteralPath $twReady -Raw -Encoding UTF8 | ConvertFrom-Json
    Start-Sleep -Milliseconds 350
    Note ("测试文字窗：pid={0} hwnd={1} bounds=({2},{3},{4},{5}) textRegion=({6},{7},{8},{9}) blankRegion=({10},{11},{12},{13})" -f $script:TwInfo.pid, $script:TwInfo.hwnd, $script:TwInfo.bounds.x, $script:TwInfo.bounds.y, $script:TwInfo.bounds.w, $script:TwInfo.bounds.h, $script:TwInfo.textRegion.x, $script:TwInfo.textRegion.y, $script:TwInfo.textRegion.w, $script:TwInfo.textRegion.h, $script:TwInfo.blankRegion.x, $script:TwInfo.blankRegion.y, $script:TwInfo.blankRegion.w, $script:TwInfo.blankRegion.h)
    [void](Save-Ev '00-testwin.json' $script:TwInfo)
    $twHwnd = [IntPtr][Convert]::ToInt64(([string]$script:TwInfo.hwnd).Substring(2), 16)
    [void][UiLifeNative]::SetForegroundWindow($twHwnd)

    # ===================== A) F9 真实热键 -> 剪贴板英文 -> 浮窗原文/译文 =====================
    Note '===== A) F9 真实热键 -> 剪贴板英文 ====='
    $textA = 'Lifecycle A: Hello from clipboard 2468.'
    $setA = Set-ClipboardText $textA
    Start-Sleep -Milliseconds 180
    Send-F9
    $winA = Wait-ClipboardSettled 20
    if ($null -eq $winA) {
        [void](Get-WindowListEvidence 'A-timeout')
        Note 'A 超时：未等到剪贴板浮窗最终态'
        Check 'A-01' 'F9 后出现剪贴板译文浮窗' $false '20s 内未等到 RetryButton 可用的最终态'
    } else {
        $stA = Get-ClipboardState $winA.Element
        [void](Save-WindowShot 'A-f9-result' $winA)
        $oA = Read-StatusOcr 'A-f9-result' $winA $stA.statusRect
        $stA['statusOcrRaw'] = $oA.raw; $stA['statusOcr'] = $oA.norm; $stA['statusOcrImage'] = $oA.image
        [void](Save-Ev 'A-f9-state.json' $stA); [void](Save-Ui 'A-f9-window' $winA.Element)
        Check 'A-01' 'F9 后出现剪贴板译文浮窗（可见）' ($winA.Visible -and $winA.Hwnd -ne [IntPtr]::Zero) ("hwnd=0x$($winA.Hwnd.ToInt64().ToString('X'))；title=«$($winA.Title)»；UIA Name=«$([string]$winA.Element.Current.Name)»")
        Check 'A-02' '原文框显示剪贴板英文（只读）' (($stA.source -eq $textA) -and ($stA.sourceReadOnly -eq $true)) ("source=«$($stA.source)»；readOnly=$($stA.sourceReadOnly)")
        Check 'A-03' '译文框显示 echo 译文且含【译】' (($stA.target -match '【译】') -and ($stA.target -match '2468')) ("target=«$($stA.target)»")
        Check 'A-04' '可见状态行为完成并标明本地测试（回显）引擎' (($stA.statusOcr -match '完成') -and ($stA.statusOcr -match '回显')) ("UIA固定标签=«$($stA.statusName)»（Product 以 AutomationProperties.Name 覆盖动态状态，UIA 读不到正文）；截图状态行OCR=«$($stA.statusOcrRaw)»")
        Check 'A-05' '最终态按钮：复制可用、重新翻译可用' (($stA.copyEnabled -eq $true) -and ($stA.retryEnabled -eq $true)) ("copyEnabled=$($stA.copyEnabled)；retryEnabled=$($stA.retryEnabled)")
    }

    # ===================== B) 快速连续两次 F9 / F8 遮罩期间 F9 =====================
    Note '===== B) 快速连续两次 F9 ====='
    $textB1 = 'B-FIRST-REQUEST ' + ('slow in-flight probe 0123456789 ' * 2600)
    $textB2 = 'B-SECOND-FINAL 8642 wins'
    [void](Set-ClipboardText $textB1); Start-Sleep -Milliseconds 150
    Send-F9
    # 立即更换剪贴板并再次按 F9，不给第一次 echo 请求留空隙
    [void](Set-ClipboardText $textB2)
    Send-F9
    $winB = Wait-ClipboardSettled 20
    if ($null -eq $winB) {
        [void](Get-WindowListEvidence 'B-timeout'); Check 'B-01' '连续两次 F9 后浮窗达到最终态' $false '20s 内未等到最终态'
    } else {
        $stB = Get-ClipboardState $winB.Element
        [void](Save-WindowShot 'B-double-f9-result' $winB)
        $oB = Read-StatusOcr 'B-double-f9-result' $winB $stB.statusRect
        $stB['statusOcrRaw'] = $oB.raw; $stB['statusOcr'] = $oB.norm; $stB['statusOcrImage'] = $oB.image
        [void](Save-Ev 'B-double-f9-state.json' $stB); [void](Save-Ui 'B-double-f9-window' $winB.Element)
        Check 'B-01' '连续两次 F9 后浮窗达到最终态（不卡在加载/异常）' (($stB.retryEnabled -eq $true) -and ($stB.statusOcr -notmatch '异常')) ("retryEnabled=$($stB.retryEnabled)；statusOCR=«$($stB.statusOcrRaw)»")
        Check 'B-02' '最终原文属于最后一次 F9（B2），未被第一次 B1 覆盖' ($stB.source -eq $textB2) ("source=«$($stB.source)»；长度=$($stB.source.Length)")
        Check 'B-03' '最终译文对应 B2（含【译】与 8642，不含 B1 标记）' (($stB.target -match '【译】') -and ($stB.target -match '8642') -and ($stB.target -notmatch 'B-FIRST-REQUEST')) ("target=«$($stB.target)»；长度=$($stB.target.Length)")
        Check 'B-04' '未出现“剪贴板翻译异常/翻译失败”等误报' (($stB.statusOcr -notmatch '异常|翻译失败|已取消') -and ($stB.target.Length -gt 0)) ("statusOCR=«$($stB.statusOcrRaw)»")
        [void](Save-Ev 'B-b1-length.json' @{ b1Chars = $textB1.Length; b2Chars = $textB2.Length; note = 'echo 无网络延迟；连续两次 F9 间隔约一次剪贴板写入+按键；若 B1 在第二次 F9 前已完成也属可接受的快速连按回归' })
    }

    # ===================== C) F8 真实热键 + 真实鼠标拖选白底 2468 =====================
    Note '===== C) F8 真实热键 + 鼠标拖选白底测试窗 2468 ====='
    [void][UiLifeNative]::SetForegroundWindow($twHwnd)
    Start-Sleep -Milliseconds 200
    Send-F8
    $ovC = Wait-Overlay 6
    if ($null -eq $ovC) {
        [void](Save-Ui 'C-overlay' $script:MainWin)
        Save-FullShot 'C-no-overlay'
        Check 'C-01' 'F8 后出现全屏框选遮罩' $false '6s 内未发现遮罩窗口'
    } else {
        $ovSnap = Save-Ui 'C-overlay' $ovC.Element
        [void](Save-Ev 'C-overlay-window.json' @{ hwnd = ('0x' + $ovC.Hwnd.ToInt64().ToString('X')); title = $ovC.Title; name = [string]$ovC.Element.Current.Name; rect = @($ovC.Rect.Left, $ovC.Rect.Top, ($ovC.Rect.Right - $ovC.Rect.Left), ($ovC.Rect.Bottom - $ovC.Rect.Top)); texts = $ovSnap.texts })
        $ovShot = Save-FullShot 'C-overlay-fullscreen'
        Check 'C-01' 'F8 后出现全屏框选遮罩（覆盖主屏且旧浮窗隐藏）' (($ovC.Rect.Left -le 0) -and ($ovC.Rect.Top -le 0) -and (($ovC.Rect.Right - $ovC.Rect.Left) -ge 1900) -and (($ovC.Rect.Bottom - $ovC.Rect.Top) -ge 1000) -and ($null -eq (Find-ClipboardWindow))) ("overlay=«$($ovC.Title)» rect=($($ovC.Rect.Left),$($ovC.Rect.Top),$($ovC.Rect.Right-$ovC.Rect.Left),$($ovC.Rect.Bottom-$ovC.Rect.Top))；clipWindowVisible=$($null -ne (Find-ClipboardWindow))；screenshot=$ovShot")
        $tr = $script:TwInfo.textRegion
        Start-Sleep -Milliseconds 180
        Invoke-Drag ([int]($tr.x + $tr.w - 12)) ([int]($tr.y + $tr.h - 12)) ([int]($tr.x + 12)) ([int]($tr.y + 12))
        $ovGone = Wait-OverlayGone 6
        $winC = Wait-ClipboardSettled 30
        if ($null -eq $winC) {
            [void](Get-WindowListEvidence 'C-timeout'); Save-FullShot 'C-timeout'
            Check 'C-02' '拖选后遮罩关闭并出现 OCR 结果浮窗' $false ("overlayGone=$ovGone；30s 内未等到 OCR 最终态")
        } else {
            $stC = Get-ClipboardState $winC.Element
            [void](Save-WindowShot 'C-ocr-result' $winC)
            $oC = Read-StatusOcr 'C-ocr-result' $winC $stC.statusRect
            $stC['statusOcrRaw'] = $oC.raw; $stC['statusOcr'] = $oC.norm; $stC['statusOcrImage'] = $oC.image
            [void](Save-Ev 'C-ocr-state.json' $stC); [void](Save-Ui 'C-ocr-window' $winC.Element)
            Check 'C-02' '拖选后全屏遮罩关闭' $ovGone ("overlayGone=$ovGone")
            Check 'C-03' 'OCR 原文识别出白底文字窗数字 2468' ($stC.source -match '2468') ("source=«$($stC.source)»；readOnly=$($stC.sourceReadOnly)")
            Check 'C-04' 'OCR 译文含【译】及 2468（echo）' (($stC.target -match '【译】') -and ($stC.target -match '2468')) ("target=«$($stC.target)»")
            Check 'C-05' 'OCR 可见状态行为完成并含 OCR/耗时/本地测试（回显）' (($stC.statusOcr -match '完成') -and ($stC.statusOcr -match 'OCR') -and ($stC.statusOcr -match '回显')) ("statusOCR=«$($stC.statusOcrRaw)»")
            Check 'C-06' 'OCR 结果原文框可编辑（非只读）且重新翻译可用' (($stC.sourceReadOnly -eq $false) -and ($stC.retryEnabled -eq $true)) ("sourceReadOnly=$($stC.sourceReadOnly)；retryEnabled=$($stC.retryEnabled)；copyEnabled=$($stC.copyEnabled)")
        }
    }

    # ===================== D) 真实修改 OCR 原文 -> 真实点击重新翻译 =====================
    Note '===== D) 修改 OCR 原文 -> 重新翻译 ====='
    $winD = Find-ClipboardWindow
    if ($null -eq $winD) {
        Check 'D-01' '修改 OCR 原文并重译' $false '未找到 OCR 结果浮窗（C 未成功）'
    } else {
        $stD0 = Get-ClipboardState $winD.Element
        $sr = $stD0.sourceRect
        $edited = 'Edited OCR source 8642'
        Invoke-LeftClick ([int]($sr.x + $sr.w / 2)) ([int]($sr.y + $sr.h / 2))
        Start-Sleep -Milliseconds 200
        [void](Set-ClipboardText $edited)
        Start-Sleep -Milliseconds 160
        Send-CtrlKey ([byte]0x41)   # Ctrl+A
        Start-Sleep -Milliseconds 120
        Send-CtrlKey ([byte]0x56)   # Ctrl+V
        Start-Sleep -Milliseconds 260
        $stDedit = Get-ClipboardState $winD.Element
        [void](Save-Ev 'D-edited-source-state.json' $stDedit); [void](Save-Ui 'D-edited-source-window' $winD.Element)
        Check 'D-01' '真实鼠标聚焦原文框 + Ctrl+A/Ctrl+V 成功替换为编辑后的原文' ($stDedit.source -eq $edited) ("source=«$($stDedit.source)»；期望=«$edited»；sourceReadOnly=$($stDedit.sourceReadOnly)")
        [void](Save-WindowShot 'D-edited-before-retranslate' $winD)
        $clickedD = Click-RetryButton $winD
        $ovDuringD = $false
        $settleD = Wait-Until {
            if ($null -ne (Find-OverlayWindow)) { $ovDuringD = $true }
            $w = Find-ClipboardWindow
            if ($null -ne $w) { $s = Get-ClipboardState $w.Element; if (($s.retryEnabled -eq $true) -and ($s.target -match '8642') -and ($s.target -notmatch '2468')) { $script:Dfinal = $w; return $true } }
            return $false
        } 20 80
        $winDa = Find-ClipboardWindow
        if ($null -eq $winDa) { $winDa = $winD } else { $winDa = $winDa }
        $stD1 = Get-ClipboardState $winDa.Element
        [void](Save-WindowShot 'D-retranslated-result' $winDa)
        $oD = Read-StatusOcr 'D-retranslated-result' $winDa $stD1.statusRect
        $stD1['statusOcrRaw'] = $oD.raw; $stD1['statusOcr'] = $oD.norm; $stD1['statusOcrImage'] = $oD.image
        [void](Save-Ev 'D-retranslated-state.json' $stD1); [void](Save-Ui 'D-retranslated-window' $winDa.Element)
        Check 'D-02' '真实点击“重新翻译”后进入重译并完成（可见状态含“已完成…修改后的原文”）' ($clickedD -and $settleD -and ($stD1.statusOcr -match '已完成') -and ($stD1.statusOcr -match '修改后的原')) ("clicked=$clickedD；settled=$settleD；statusOCR=«$($stD1.statusOcrRaw)»（本机 Windows OCR 将 重译修改后的原文 个别字误识为 里译/原戈，仅作旁证；原文/译文与完成状态以 UIA 框值为准）")
        Check 'D-03' '重译译文对应修改后的原文（含【译】与 8642，不再是旧 OCR 文本）' (($stD1.target -match '【译】') -and ($stD1.target -match '8642') -and ($stD1.target -notmatch '2468')) ("target=«$($stD1.target)»")
        Check 'D-04' '重译保留编辑后的原文且不回退为 OCR 原文' ($stD1.source -eq $edited) ("source=«$($stD1.source)»")
        Check 'D-05' '重译过程未错误弹出全屏框选遮罩' (-not $ovDuringD) ("overlaySeenDuringRetranslate=$ovDuringD")

        # ===================== E) 空白区域 F8 -> 无文字错误态 -> 重新翻译应重新出现遮罩 -> Esc =====================
        Note '===== E) 空白区域 F8 -> 无文字错误态 -> 重新翻译应重新出现遮罩 ====='
        [void][UiLifeNative]::SetForegroundWindow($twHwnd)
        Start-Sleep -Milliseconds 220
        Send-F8
        $ovE = Wait-Overlay 6
        if ($null -eq $ovE) {
            Check 'E-01' '错误态重试前：F8 出现遮罩' $false '未发现 F8 遮罩'
        } else {
            [void](Save-Ui 'E-blank-overlay' $ovE.Element)
            $oldHwndE = $winDa.Hwnd
            Check 'E-01' 'F8 遮罩出现时旧 OCR 浮窗被隐藏（避免盖住待截区域）' ($null -eq (Find-ClipboardWindow)) ("oldWindowVisible=$($null -ne (Find-ClipboardWindow))")
            $br = $script:TwInfo.blankRegion
            Start-Sleep -Milliseconds 180
            Invoke-Drag ([int]($br.x + 8)) ([int]($br.y + 8)) ([int]($br.x + $br.w - 8)) ([int]($br.y + $br.h - 8))
            $ovGoneE = Wait-OverlayGone 6
            $winE = Wait-ClipboardSettled 30
            if ($null -eq $winE) {
                [void](Get-WindowListEvidence 'E-timeout'); Save-FullShot 'E-timeout'
                Check 'E-02' '空白区域 OCR 后达到最终态（无文字错误提示）' $false '30s 内未等到最终态'
            } else {
                $stE = Get-ClipboardState $winE.Element
                [void](Save-WindowShot 'E-blank-error' $winE)
                $oE = Read-StatusOcr 'E-blank-error' $winE $stE.statusRect
                $stE['statusOcrRaw'] = $oE.raw; $stE['statusOcr'] = $oE.norm; $stE['statusOcrImage'] = $oE.image
                [void](Save-Ev 'E-blank-error-state.json' $stE); [void](Save-Ui 'E-blank-error-window' $winE.Element)
                Check 'E-02' '空白区域 OCR 显示无文字错误态（可见状态含“没有识别到文字”），不是异常/崩溃' (($stE.statusOcr -match '没有识别到文字') -and ($stE.source -eq '') -and ($stE.target -eq '')) ("statusOCR=«$($stE.statusOcrRaw)»；source=«$($stE.source)»；target=«$($stE.target)»")
                Check 'E-03' '无文字错误态原文框只读、复制禁用、重新翻译可用' (($stE.sourceReadOnly -eq $true) -and ($stE.copyEnabled -eq $false) -and ($stE.retryEnabled -eq $true)) ("sourceReadOnly=$($stE.sourceReadOnly)；copyEnabled=$($stE.copyEnabled)；retryEnabled=$($stE.retryEnabled)")
                # 真实鼠标点击“重新翻译”
                $clickedE = Click-RetryButton $winE
                $ovRetry = Wait-Overlay 5
                if ($null -eq $ovRetry) {
                    $stE2 = Get-ClipboardState $winE.Element
                    [void](Save-Ev 'E-after-retry-no-overlay-state.json' $stE2); [void](Save-Ui 'E-after-retry-no-overlay-window' $winE.Element); [void](Save-WindowShot 'E-after-retry-no-overlay' $winE)
                    [void](Get-WindowListEvidence 'E-after-retry-no-overlay')
                    Check 'E-04' '点击“重新翻译”重新出现全屏遮罩（而非仅提示原文为空）' $false ("clicked=$clickedE；5s 内未出现遮罩；当前 status=«$($stE2.status)»；sourceReadOnly=$($stE2.sourceReadOnly)")
                } else {
                    $ovRetrySnap = Save-Ui 'E-retry-overlay' $ovRetry.Element
                    $ovRetryShot = Save-FullShot 'E-retry-overlay-fullscreen'
                    [void](Save-Ev 'E-retry-overlay-window.json' @{ hwnd = ('0x' + $ovRetry.Hwnd.ToInt64().ToString('X')); title = $ovRetry.Title; name = [string]$ovRetry.Element.Current.Name; rect = @($ovRetry.Rect.Left, $ovRetry.Rect.Top, ($ovRetry.Rect.Right - $ovRetry.Rect.Left), ($ovRetry.Rect.Bottom - $ovRetry.Rect.Top)); texts = $ovRetrySnap.texts })
                    $hiddenDuringRetry = ($null -eq (Find-ClipboardWindow))
                    Check 'E-04' '点击“重新翻译”重新出现全屏遮罩（非只提示原文为空）' ($clickedE -and ($ovRetry.Rect.Left -le 0) -and (($ovRetry.Rect.Right - $ovRetry.Rect.Left) -ge 1900) -and (($ovRetry.Rect.Bottom - $ovRetry.Rect.Top) -ge 1000)) ("clicked=$clickedE；overlay=«$($ovRetry.Title)» rect=($($ovRetry.Rect.Left),$($ovRetry.Rect.Top),$($ovRetry.Rect.Right-$ovRetry.Rect.Left),$($ovRetry.Rect.Bottom-$ovRetry.Rect.Top))；screenshot=$ovRetryShot")
                    Check 'E-05' '重新框选遮罩显示期间旧错误浮窗保持隐藏，无“原文为空”新提示窗口' $hiddenDuringRetry ("visibleClipWindow=$($null -ne (Find-ClipboardWindow))")
                    Send-Esc
                    $ovGoneAfterEsc = Wait-OverlayGone 5
                    $winBackE = Wait-Until { $w = Find-ClipboardWindow; return ($null -ne $w) } 5 100
                    if ($winBackE) {
                        $winER = Find-ClipboardWindow; $stER = Get-ClipboardState $winER.Element
                        [void](Save-WindowShot 'E-after-retry-esc' $winER)
                        $oER = Read-StatusOcr 'E-after-retry-esc' $winER $stER.statusRect
                        $stER['statusOcrRaw'] = $oER.raw; $stER['statusOcr'] = $oER.norm; $stER['statusOcrImage'] = $oER.image
                        [void](Save-Ev 'E-after-retry-esc-state.json' $stER); [void](Save-Ui 'E-after-retry-esc-window' $winER.Element)
                        Check 'E-06' '重新框选后按 Esc 取消：遮罩关闭' $ovGoneAfterEsc ("overlayGone=$ovGoneAfterEsc")
                        Check 'E-07' 'Esc 取消后恢复原无文字错误浮窗，状态未被“原文为空”覆盖' (($stER.statusOcr -match '没有识别到文字') -and ($stER.statusOcr -notmatch '原文为空') -and ($stER.source -eq '') -and ($stER.target -eq '')) ("statusOCR=«$($stER.statusOcrRaw)»；source=«$($stER.source)»；target=«$($stER.target)»")
                    } else {
                        Check 'E-06' '重新框选后按 Esc 取消：遮罩关闭并恢复原错误浮窗' $false ("overlayGone=$ovGoneAfterEsc；clipWindowVisible=$($null -ne (Find-ClipboardWindow))")
                    }
                }
            }
        }

        # ===================== F) 取消框选恢复旧剪贴板译文浮窗（Esc 与右键） =====================
        Note '===== F) 取消框选恢复旧剪贴板译文浮窗 ====='
        $textF = 'F old clipboard result 9753 stays intact.'
        [void](Set-ClipboardText $textF); Start-Sleep -Milliseconds 180
        Send-F9
        $winF = Wait-ClipboardSettled 20
        if ($null -eq $winF) {
            Check 'F-01' '先得到旧剪贴板译文浮窗' $false '20s 内未等到 F9 译文'
        } else {
            $stF = Get-ClipboardState $winF.Element; $oldHwndF = $winF.Hwnd
            [void](Save-WindowShot 'F-old-clipboard-result' $winF)
            $oF = Read-StatusOcr 'F-old-clipboard-result' $winF $stF.statusRect
            $stF['statusOcrRaw'] = $oF.raw; $stF['statusOcr'] = $oF.norm; $stF['statusOcrImage'] = $oF.image
            [void](Save-Ev 'F-old-clipboard-state.json' $stF)
            Check 'F-01' '前置：剪贴板译文浮窗可见且内容正确' (($stF.source -eq $textF) -and ($stF.target -match '【译】') -and ($stF.target -match '9753') -and ($stF.retryEnabled -eq $true)) ("hwnd=0x$($oldHwndF.ToInt64().ToString('X'))；source=«$($stF.source)»；target=«$($stF.target)»；statusOCR=«$($stF.statusOcrRaw)»")

            [void][UiLifeNative]::SetForegroundWindow($twHwnd); Start-Sleep -Milliseconds 200
            Send-F8
            $ovF1 = Wait-Overlay 6
            if ($null -eq $ovF1) {
                Check 'F-02' 'F8 出现遮罩' $false '未出现遮罩'
            } else {
                $hiddenF1 = ($null -eq (Find-ClipboardWindow))
                [void](Save-Ui 'F-f8-overlay' $ovF1.Element); Save-FullShot 'F-f8-overlay-fullscreen'
                Check 'F-02' 'F8 进入框选：全屏遮罩可见，旧剪贴板浮窗暂时隐藏' $hiddenF1 ("overlay=«$($ovF1.Title)»；oldClipVisible=$($null -ne (Find-ClipboardWindow))")
                Send-Esc
                $ovGoneF1 = Wait-OverlayGone 5
                $restoredF1 = Wait-Until { $w = Find-ClipboardWindow; return ($null -ne $w) } 5 100
                if ($restoredF1) {
                    $winF1 = Find-ClipboardWindow; $stF1 = Get-ClipboardState $winF1.Element
                    [void](Save-WindowShot 'F-after-esc-restored' $winF1)
                    $oF1 = Read-StatusOcr 'F-after-esc-restored' $winF1 $stF1.statusRect
                    $stF1['statusOcrRaw'] = $oF1.raw; $stF1['statusOcr'] = $oF1.norm; $stF1['statusOcrImage'] = $oF1.image
                    [void](Save-Ev 'F-after-esc-state.json' $stF1); [void](Save-Ui 'F-after-esc-window' $winF1.Element)
                    Check 'F-03' 'Esc 取消框选：遮罩关闭，旧剪贴板浮窗重新可见' ($ovGoneF1 -and $winF1.Visible) ("overlayGone=$ovGoneF1；hwnd=0x$($winF1.Hwnd.ToInt64().ToString('X'))；visible=$($winF1.Visible)")
                    Check 'F-04' 'Esc 取消恢复后：原文/译文/可见状态与旧浮窗完全一致' (($winF1.Hwnd -eq $oldHwndF) -and ($stF1.source -eq $stF.source) -and ($stF1.target -eq $stF.target) -and ($stF1.statusOcr -eq $stF.statusOcr) -and ($stF1.retryEnabled -eq $true) -and ($stF1.copyEnabled -eq $true)) ("sameHwnd=$($winF1.Hwnd -eq $oldHwndF)；source=«$($stF1.source)»；target=«$($stF1.target)»；旧statusOCR=«$($stF.statusOcrRaw)»；新statusOCR=«$($stF1.statusOcrRaw)»")
                } else {
                    [void](Get-WindowListEvidence 'F-after-esc-missing'); Save-FullShot 'F-after-esc-missing'
                    Check 'F-03' 'Esc 取消框选后旧剪贴板浮窗重新可见' $false ("overlayGone=$ovGoneF1；5s 内未重新发现剪贴板浮窗")
                }
            }

            # 右键取消
            [void][UiLifeNative]::SetForegroundWindow($twHwnd); Start-Sleep -Milliseconds 200
            Send-F8
            $ovF2 = Wait-Overlay 6
            if ($null -eq $ovF2) {
                Check 'F-05' '第二次 F8 出现遮罩' $false '未出现遮罩'
            } else {
                $hiddenF2 = ($null -eq (Find-ClipboardWindow))
                Start-Sleep -Milliseconds 200
                $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
                Invoke-RightClick ([int]($b.Width * 0.28)) ([int]($b.Height * 0.88))
                $ovGoneF2 = Wait-OverlayGone 5
                $restoredF2 = Wait-Until { $w = Find-ClipboardWindow; return ($null -ne $w) } 5 100
                if ($restoredF2) {
                    $winF2 = Find-ClipboardWindow; $stF2 = Get-ClipboardState $winF2.Element
                    [void](Save-WindowShot 'F-after-rightclick-restored' $winF2)
                    $oF2 = Read-StatusOcr 'F-after-rightclick-restored' $winF2 $stF2.statusRect
                    $stF2['statusOcrRaw'] = $oF2.raw; $stF2['statusOcr'] = $oF2.norm; $stF2['statusOcrImage'] = $oF2.image
                    [void](Save-Ev 'F-after-rightclick-state.json' $stF2); [void](Save-Ui 'F-after-rightclick-window' $winF2.Element)
                    Check 'F-05' '第二次 F8 遮罩可见且旧浮窗隐藏' ($hiddenF2 -and ($null -ne $ovF2)) ("overlay=«$($ovF2.Title)»；oldClipVisible=$($null -ne (Find-ClipboardWindow))")
                    Check 'F-06' '右键取消框选：遮罩关闭，旧剪贴板浮窗重新可见' ($ovGoneF2 -and $winF2.Visible) ("overlayGone=$ovGoneF2；visible=$($winF2.Visible)")
                    Check 'F-07' '右键取消恢复后：原文/译文/可见状态与旧浮窗完全一致' (($winF2.Hwnd -eq $oldHwndF) -and ($stF2.source -eq $stF.source) -and ($stF2.target -eq $stF.target) -and ($stF2.statusOcr -eq $stF.statusOcr) -and ($stF2.retryEnabled -eq $true) -and ($stF2.copyEnabled -eq $true)) ("sameHwnd=$($winF2.Hwnd -eq $oldHwndF)；source=«$($stF2.source)»；target=«$($stF2.target)»；旧statusOCR=«$($stF.statusOcrRaw)»；新statusOCR=«$($stF2.statusOcrRaw)»")
                } else {
                    [void](Get-WindowListEvidence 'F-after-rightclick-missing'); Save-FullShot 'F-after-rightclick-missing'
                    Check 'F-06' '右键取消框选后旧剪贴板浮窗重新可见' $false ("overlayGone=$ovGoneF2；5s 内未重新发现剪贴板浮窗")
                }
            }

            # F8 遮罩期间按 F9：不得切走/交叉
            $winF3 = Find-ClipboardWindow
            if ($null -ne $winF3) {
                $stF3 = Get-ClipboardState $winF3.Element
                $textF9during = 'F9 during overlay must be ignored 1357'
                [void](Set-ClipboardText $textF9during); Start-Sleep -Milliseconds 150
                [void][UiLifeNative]::SetForegroundWindow($twHwnd); Start-Sleep -Milliseconds 180
                Send-F8
                $ovF3 = Wait-Overlay 6
                if ($null -ne $ovF3) {
                    Send-F9
                    Start-Sleep -Milliseconds 600
                    $ovStill = Find-OverlayWindow
                    $clipWhileOv = Find-ClipboardWindow
                    [void](Save-Ui 'F8-then-F9-overlay-still' $ovF3.Element)
                    Check 'F-08' 'F8 框选遮罩期间按 F9：遮罩仍在，剪贴板浮窗未抢出/内容未被改写' (($null -ne $ovStill) -and ($null -eq $clipWhileOv)) ("overlayStillVisible=$($null -ne $ovStill)；clipWindowVisible=$($null -ne $clipWhileOv)")
                    Send-Esc
                    $ovGoneF3 = Wait-OverlayGone 5
                    $restoredF3 = Wait-Until { $w = Find-ClipboardWindow; return ($null -ne $w) } 5 100
                    if ($restoredF3) {
                        $winF3r = Find-ClipboardWindow; $stF3r = Get-ClipboardState $winF3r.Element
                        [void](Save-Ev 'F-after-f8-f9-esc-state.json' $stF3r)
                        Check 'F-09' 'F8+F9 交错后 Esc 取消：旧剪贴板浮窗恢复且仍是旧内容（不含 1357）' (($stF3r.source -eq $textF) -and ($stF3r.target -eq $stF.target) -and ($stF3r.source -notmatch '1357')) ("source=«$($stF3r.source)»；target=«$($stF3r.target)»")
                    } else { Check 'F-09' 'F8+F9 交错后 Esc 取消恢复旧浮窗' $false '5s 内未重新发现剪贴板浮窗' }
                } else { Check 'F-08' 'F8 框选遮罩期间按 F9 不交叉' $false '未出现遮罩' }
            }
        }
    }

    # ===================== F10) 无旧浮窗时 F8 -> Esc：不应产生僵尸空浮窗 =====================
    Note '===== F10) 无旧浮窗时 F8 -> Esc ====='
    $winNow = Find-ClipboardWindow
    if ($null -ne $winNow) {
        $closeEl = Find-DescByAid $winNow.Element 'CloseButton'
        if ($null -ne $closeEl) {
            $cr = Get-RectOf $closeEl
            Invoke-LeftClick ([int]($cr.x + $cr.w / 2)) ([int]($cr.y + $cr.h / 2))
        } else {
            [void][UiLifeNative]::SetForegroundWindow($winNow.Hwnd); Start-Sleep -Milliseconds 160; Send-Esc
        }
        $closed = Wait-Until { return ($null -eq (Find-ClipboardWindow)) } 5 100
        Note "关闭旧浮窗：closed=$closed（用于后续从无浮窗开始）"
    }
    Start-Sleep -Milliseconds 250
    [void][UiLifeNative]::SetForegroundWindow($twHwnd); Start-Sleep -Milliseconds 180
    Send-F8
    $ovF10 = Wait-Overlay 6
    if ($null -ne $ovF10) {
        Send-Esc
        $ovGoneF10 = Wait-OverlayGone 5
        Start-Sleep -Milliseconds 450
        $ghost = Find-ClipboardWindow
        Check 'F-10' '无旧浮窗时 F8 -> Esc：遮罩关闭且不产生新的空浮窗/异常窗口' ($ovGoneF10 -and ($null -eq $ghost)) ("overlayGone=$ovGoneF10；clipWindowVisible=$($null -ne $ghost)")
    } else { Check 'F-10' '无旧浮窗时 F8 -> Esc' $false '未出现遮罩' }

    # ===================== G) 可选：本地假慢服务下 F9 在途 + Esc / F8 =====================
    if (-not $SkipSlow) {
        Note '===== G) 尝试本地假慢 OpenAI 服务：F9 在途关闭/Esc 不误报异常 ====='
        $slowProj = Join-Path $script:RepoRoot 'tools\ui-lifecycle-regression\fake-openai'
        $slowSrcProj = Join-Path $script:RepoRoot 'tools\ui-realclick-regression\r2\fake-openai\FakeOpenAi.csproj'
        if ((Test-Path -LiteralPath $slowProj) -and (Test-Path -LiteralPath $slowSrcProj)) {
            $dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty Source)
            if (-not $dotnet) { $dotnet = 'dotnet' }
            $slowPort = 59873
            $slowLog = Join-Path $script:OutDir 'fake-openai-slow.log'
            $readySlow = Join-Path $script:OutDir 'fake-openai-ready.txt'
            $dllSlow = Join-Path $slowProj ('bin\Debug\net10.0\FakeOpenAi.dll')
            if (-not (Test-Path -LiteralPath $dllSlow)) {
                Note "编译本地假慢服务（仅工具目录，改产品不动）：$slowProj"
                $buildOut = & $dotnet build (Join-Path $slowProj 'FakeOpenAi.csproj') -c Debug -v q --nologo 2>&1 | Out-String
                Write-TextFile (Join-Path $script:EvidenceDir 'G-fake-openai-build.log') $buildOut
                Note ("假慢服务编译 exit=$LASTEXITCODE；输出末尾：" + ($buildOut.Trim() -split "`n" | Select-Object -Last 3 | Out-String))
            }
            if (Test-Path -LiteralPath $dllSlow) {
                $script:SlowProc = Start-Process -FilePath $dotnet -ArgumentList @($dllSlow, '--port', "$slowPort", '--delay', '3500', '--log', $slowLog, '--ready', $readySlow) -PassThru -WindowStyle Hidden
                $slowReady = Wait-Until { return (Test-Path -LiteralPath $readySlow) } 12 150
                if ($slowReady) {
                    Note "假慢服务已就绪 port=$slowPort delay=3500ms pid=$($script:SlowProc.Id)"
                    Stop-App 'S1-slow-prep'
                    # 关闭 S1 后清理可能残留的浮窗进程已退出；重新以慢数据启动
                    Start-Sleep -Milliseconds 500
                    [void](Initialize-IsolatedData $script:SlowDataDir 'openai' ("http://127.0.0.1:$slowPort/v1") 'fake-slow-model')
                    $script:DataDirInUse = $script:SlowDataDir
                    $loadedSlow = Start-App 'S2-slow' $script:SlowDataDir
                    [void](Save-Ui 'G-slow-main' $script:MainWin)
                    Check 'G-01' '慢 Provider 隔离会话启动成功（本地 127.0.0.1 假慢服务）' ([bool]$loadedSlow -and $slowReady) ("pid=$($script:AppPid)；port=$slowPort；delay=3500ms")
                    if ($loadedSlow) {
                        [void][UiLifeNative]::ShowWindow($script:MainHwnd, 6); Start-Sleep -Milliseconds 450
                        $textG1 = 'G slow request: in-flight close test 4321'
                        [void](Set-ClipboardText $textG1); Start-Sleep -Milliseconds 180
                        # 先让测试文字窗保持
                        [void][UiLifeNative]::SetForegroundWindow($twHwnd); Start-Sleep -Milliseconds 200
                        Send-F9
                        $winG = Wait-ClipboardWindow 5
                        $loadingSeen = $false
                        if ($null -ne $winG) {
                            $stGload = Wait-Until { $w = Find-ClipboardWindow; if ($w) { $s = Get-ClipboardState $w.Element; if ($s.retryEnabled -eq $false) { $script:GloadState = $s; return $true } }; return $false } 3 60
                            $loadingSeen = $stGload
                            if ($stGload) {
                                [void](Save-WindowShot 'G-f9-inflight-loading' $winG)
                                $oGL = Read-StatusOcr 'G-f9-inflight-loading' $winG $script:GloadState.statusRect
                                $script:GloadState['statusOcrRaw'] = $oGL.raw; $script:GloadState['statusOcr'] = $oGL.norm; $script:GloadState['statusOcrImage'] = $oGL.image
                                [void](Save-Ev 'G-f9-inflight-loading-state.json' $script:GloadState); [void](Save-Ui 'G-f9-inflight-loading-window' $winG.Element)
                            }
                        }
                        Check 'G-02' 'F9 在途：浮窗可见、重新翻译禁用，可见状态行为“正在翻译剪贴板文本…”加载态' ($loadingSeen -and $(if ($script:GloadState) { ($script:GloadState.statusOcr -match '正在') -and ($script:GloadState.statusOcr -match '复用当前') } else { $false })) ("loadingSeen=$loadingSeen；retryEnabled=$(if($script:GloadState){$script:GloadState.retryEnabled}else{''})；statusOCR=«$(if($script:GloadState){$script:GloadState.statusOcrRaw}else{''})»（OCR 将 翻译剪贴板 个别字误读为 译剪身，仅作旁证）")
                        # 立即按 Esc 关闭在途浮窗（真实按键）
                        Send-Esc
                        $closedG = Wait-Until { return ($null -eq (Find-ClipboardWindow)) } 3 80
                        Check 'G-03' 'F9 在途时按 Esc：浮窗立即关闭' $closedG ("clipWindowVisible=$($null -ne (Find-ClipboardWindow))")
                        # 等待超过假慢延迟（3.5s）+余量，旧回调不得再弹窗/写入
                        Start-Sleep -Milliseconds 4800
                        $afterG = Find-ClipboardWindow
                        $winsG = Get-AppTopWindows $script:AppPid $true
                        $anyUnexpected = @($winsG | Where-Object { $_.Hwnd -ne $script:MainHwnd -and $_.Hwnd -ne $twHwnd } )
                        [void](Get-WindowListEvidence 'G-after-inflight-esc')
                        Check 'G-04' 'Esc 关闭在途浮窗后等待 4.8s（>3.5s 延迟）：旧回调不重新弹窗、不出现“异常”浮窗' (($null -eq $afterG) -and (($anyUnexpected | Where-Object { $_.Visible }).Count -eq 0)) ("clipWindowVisible=$($null -ne $afterG)；可见非主窗数量=$(($anyUnexpected | Where-Object { $_.Visible }).Count)")
                        $aliveG = ($null -ne (Get-Process -Id $script:AppPid -ErrorAction SilentlyContinue))
                        Check 'G-05' '在途 Esc 关闭后 GTBox 进程存活、未崩溃' $aliveG ("pid=$($script:AppPid) alive=$aliveG")
                        [void](Save-Ui 'G-after-inflight-main-alive' $script:MainWin)

                        # 在途按 F8：先隐藏旧加载窗进遮罩；Esc 取消后旧窗应由 IsBusy 分支重置为「已取消…可重试」而非僵尸加载态，并真实点击 Retry 验证可用。
                        $textG2 = 'G slow request: inflight then F8 overlay 7777'
                        [void](Set-ClipboardText $textG2); Start-Sleep -Milliseconds 180
                        [void][UiLifeNative]::SetForegroundWindow($twHwnd); Start-Sleep -Milliseconds 180
                        Send-F9
                        [void](Wait-ClipboardWindow 4)
                        $loading2 = Wait-Until { $w = Find-ClipboardWindow; if ($w) { $s = Get-ClipboardState $w.Element; if ($s.retryEnabled -eq $false) { return $true } }; return $false } 2 50
                        Send-F8
                        $ovG2 = Wait-Overlay 6
                        if ($null -ne $ovG2) {
                            $hidG2 = ($null -eq (Find-ClipboardWindow))
                            [void](Save-Ui 'G-f8-during-inflight-overlay' $ovG2.Element); Save-FullShot 'G-f8-during-inflight-overlay-fullscreen'
                            Check 'G-06' 'F9 在途时按 F8：进入框选遮罩并隐藏在途加载浮窗' ($loading2 -and $hidG2) ("loadingBeforeF8=$loading2；overlay=«$($ovG2.Title)»；clipVisibleDuringOverlay=$($null -ne (Find-ClipboardWindow))")
                            Send-Esc
                            $ovGoneG2 = Wait-OverlayGone 5
                            Start-Sleep -Milliseconds 4200
                            $winG2 = Find-ClipboardWindow
                            $aliveG2 = ($null -ne (Get-Process -Id $script:AppPid -ErrorAction SilentlyContinue))
                            [void](Get-WindowListEvidence 'G-after-inflight-f8-esc')
                            if ($null -ne $winG2) {
                                $stG2 = Get-ClipboardState $winG2.Element
                                [void](Save-WindowShot 'G-after-inflight-f8-esc' $winG2)
                                $oG2 = Read-StatusOcr 'G-after-inflight-f8-esc' $winG2 $stG2.statusRect
                                $stG2['statusOcrRaw'] = $oG2.raw; $stG2['statusOcr'] = $oG2.norm; $stG2['statusOcrImage'] = $oG2.image
                                [void](Save-Ev 'G-after-inflight-f8-esc-state.json' $stG2); [void](Save-Ui 'G-after-inflight-f8-esc-window' $winG2.Element)
                                $busyAfterCancel = ($stG2.retryEnabled -eq $false)
                                # 本机 Windows OCR 对 13px 状态行的部分汉字会误识（如 已取消→已椒消），故用稳定的结尾“再试”/“F9”关键词 + 可重试/原文保留/target 空等行为断言；完整产品文案见源码 ShowResult(..., "已取消正在进行的剪贴板翻译。…")。
                                $cancelMsgOk = ($stG2.statusOcr -match '再试|重试|重新翻译|里新翻译') -and ($stG2.statusOcr -match 'F9')
                                $sourcePreserved = ($stG2.source -eq $textG2)
                                $g07ok = $aliveG2 -and $ovGoneG2 -and (-not $busyAfterCancel) -and ($stG2.retryEnabled -eq $true) -and ($stG2.copyEnabled -eq $false) -and ($stG2.target -eq '') -and $sourcePreserved -and $cancelMsgOk -and ($stG2.statusOcr -notmatch '异常|正在翻译')
                                Check 'G-07' 'F9 在途时 F8→Esc 取消：恢复旧窗已退出加载态（取消/重试提示含“再试…F9”，原文保留，Retry 可用，无异常，进程存活）' $g07ok ("alive=$aliveG2；overlayGone=$ovGoneG2；retryEnabled=$($stG2.retryEnabled)；copyEnabled=$($stG2.copyEnabled)；sourcePreserved=$sourcePreserved；target=«$($stG2.target)»；restoredStatusOCR=«$($stG2.statusOcrRaw)»（OCR 将 已取消/正在/剪贴板/原文保留/重新翻译 个别字误识，保留原始读数；恢复后 Retry 立即可用并由 G-08 证实）")
                                if ($busyAfterCancel) { Note 'G-07 失败观察：恢复后 retry 仍禁用（僵尸加载态）。' }
                                # G-08：在恢复的窗口真实点击“重新翻译”，应再次进入加载并最终完成（证明 Retry 确实可用）
                                $clickedG2 = Click-RetryButton $winG2
                                $reenterLoading = Wait-Until { $w = Find-ClipboardWindow; if ($w) { $s = Get-ClipboardState $w.Element; if ($s.retryEnabled -eq $false) { return $true } }; return $false } 3 50
                                $retryG2Settled = Wait-Until {
                                    $w = Find-ClipboardWindow
                                    if ($w) { $s = Get-ClipboardState $w.Element; if (($s.retryEnabled -eq $true) -and ($s.target -match '【译】') -and ($s.target -match '7777')) { $script:G2doneWin = $w; $script:G2doneState = $s; return $true } }
                                    return $false
                                } 16 120
                                if ($retryG2Settled) {
                                    $doneWin = $script:G2doneWin; $stG2done = $script:G2doneState
                                    [void](Save-WindowShot 'G-08-retry-completed' $doneWin)
                                    $oG2d = Read-StatusOcr 'G-08-retry-completed' $doneWin $stG2done.statusRect
                                    $stG2done['statusOcrRaw'] = $oG2d.raw; $stG2done['statusOcr'] = $oG2d.norm; $stG2done['statusOcrImage'] = $oG2d.image
                                    [void](Save-Ev 'G-08-retry-completed-state.json' $stG2done); [void](Save-Ui 'G-08-retry-completed-window' $doneWin.Element)
                                    Check 'G-08' 'G-07 恢复后可重试：真实点击“重新翻译”重新进入加载并完成（译文含【译】与 7777，状态含完成）' ($clickedG2 -and $reenterLoading -and $retryG2Settled -and ($stG2done.statusOcr -match '完成') -and ($stG2done.target -match '【译】') -and ($stG2done.target -match '7777')) ("clicked=$clickedG2；reenterLoading=$reenterLoading；settled=$retryG2Settled；source=«$($stG2done.source)»；target=«$($stG2done.target)»；statusOCR=«$($stG2done.statusOcrRaw)»")
                                } else {
                                    $stNow = Get-ClipboardState (Find-ClipboardWindow).Element
                                    [void](Save-Ev 'G-08-retry-not-completed-state.json' $stNow); [void](Save-WindowShot 'G-08-retry-not-completed' (Find-ClipboardWindow))
                                    Check 'G-08' 'G-07 恢复后可重试：真实点击“重新翻译”最终完成' $false ("clicked=$clickedG2；reenterLoading=$reenterLoading；16s 内未完成；当前 target=«$($stNow.target)»；retryEnabled=$($stNow.retryEnabled)")
                                }
                            } else {
                                Check 'G-07' 'F9 在途时 F8→Esc 取消后：不出现“异常”误报、进程存活' ($aliveG2) ("alive=$aliveG2；overlayGone=$ovGoneG2；clipWindowVisible=False（取消后无浮窗）")
                            }
                            # 恢复可交互：真实点击浮窗关闭或直接作收尾
                        } else {
                            Check 'G-06' 'F9 在途时按 F8：进入框选遮罩' $false ("loadingBeforeF8=$loading2；未出现遮罩")
                        }
                    }
                } else {
                    Note '假慢服务未在 12s 内就绪，跳过 G（记未验证）'
                    $slowChecks += '未验证：本地假慢服务未就绪'
                }
            } else {
                Note '假慢服务未编译成功，跳过 G（记未验证）'
                $slowChecks += '未验证：本地假慢服务未编译成功'
            }
        } else {
            Note '未找到可复制的假慢服务源码（r2/fake-openai），G 记未验证'
            $slowChecks += '未验证：缺少假慢服务源码'
        }
    } else { Note '按 -SkipSlow 跳过 G' }

    # ===================== F22) OCR 结果浮窗打开时切换 OCR 语言 → 重新翻译：Settings.SourceLang / 请求方向同步 =====================
    Note '===== F22) OCR 结果浮窗打开时切换 OCR 语言 → 重新翻译：Settings.SourceLang/请求方向同步 ====='
    $f22Log = Join-Path $script:OutDir 'fake-openai-slow.log'
    $f22Alive = ($null -ne $script:Proc) -and (-not $script:Proc.HasExited)
    if (-not $f22Alive) {
        Check 'F22-00' 'F22 前置：慢 Provider 隔离会话仍在运行（用于直接观察翻译请求方向）' $false 'S2 慢会话已退出或未启动，未执行 F22'
    } else {
        $f22Pre = Get-IsolatedSettingsSnapshot
        $f22PreReqs = @(Get-FakeOpenAiRequests $f22Log)
        [void](Save-Ev 'F22-00-before-settings.json' $f22Pre)
        [void](Save-Ev 'F22-00-before-requests.json' $f22PreReqs)
        Check 'F22-01' 'F22 前置：慢会话初始 Settings.SourceLang=ja、TargetLang=zh-CN（OCR 下拉默认 ja-JP，剪贴板模式旧浮窗仍在）' (($f22Pre.SourceLang -eq 'ja') -and ($f22Pre.TargetLang -eq 'zh-CN')) ("settings.SourceLang=«$($f22Pre.SourceLang)»；TargetLang=«$($f22Pre.TargetLang)»；既有请求数=$($f22PreReqs.Count)；settings=$($script:DataDirInUse)\settings.json")
        # 真实 UI 切换到 en-US：此刻旧浮窗是剪贴板(F9)模式，按 F-22 设计不应改写源语言。
        [void][UiLifeNative]::ShowWindow($script:MainHwnd, 9)
        [void][UiLifeNative]::SetForegroundWindow($script:MainHwnd)
        Start-Sleep -Milliseconds 650
        $f22Combos0 = @(Get-AllCombosEvidence $script:MainWin 'F22-01-main-combos-before')
        $f22SelEn0 = Select-OcrLanguage 'OcrLanguageCombo' 'en-US|英语|English'
        [void](Save-Ev 'F22-01-select-en-clipboard-mode.json' $f22SelEn0)
        $f22EnNoSync = Wait-IsolatedSourceLang 'ja' 2
        $f22AfterPreSel = Get-IsolatedSettingsSnapshot
        [void](Save-Ev 'F22-01-settings-after-en-in-clipboard-mode.json' $f22AfterPreSel)
        Check 'F22-02' 'F22 前置：真实下拉选 en-US 成功；此时仅剪贴板旧浮窗，不误改 Settings.SourceLang（仍为 ja）' ($f22SelEn0.ok -and $f22EnNoSync -and ($f22AfterPreSel.SourceLang -eq 'ja')) ("chosen=«$($f22SelEn0.chosen)»；候选=«$(@($f22SelEn0.names) -join ' | ')»；settings.SourceLang=«$($f22AfterPreSel.SourceLang)»；主窗 ComboBox 数=$($f22Combos0.Count)")
        # 最小化主窗，F8 框选白底文字窗 2468 -> OCR(en-US) -> 慢服务翻译完成（约 3.5s）
        [void][UiLifeNative]::ShowWindow($script:MainHwnd, 6)
        Start-Sleep -Milliseconds 550
        [void][UiLifeNative]::SetForegroundWindow($twHwnd)
        Start-Sleep -Milliseconds 220
        Send-F8
        $f22Ov = Wait-Overlay 6
        if ($null -eq $f22Ov) {
            Check 'F22-03' 'F22 进入 OCR 结果浮窗（en-US 识别 2468 并由假慢服务翻译完成）' $false 'F8 后 6s 内未出现框选遮罩'
            [void](Get-WindowListEvidence 'F22-no-overlay')
        } else {
            [void](Save-Ui 'F22-02-overlay' $f22Ov.Element)
            $tr22 = $script:TwInfo.textRegion
            Start-Sleep -Milliseconds 180
            Invoke-Drag ([int]($tr22.x + $tr22.w - 12)) ([int]($tr22.y + $tr22.h - 12)) ([int]($tr22.x + 12)) ([int]($tr22.y + 12))
            $f22OvGone = Wait-OverlayGone 6
            $f22WinBye = Wait-Until { $w = Find-ClipboardWindow; if ($w) { $s = Get-ClipboardState $w.Element; if (($s.retryEnabled -eq $true) -and ($s.source -match '2468') -and ($s.target -match '【译】') -and ($s.target -match '2468')) { $script:F22Win0 = $w; return $true } }; return $false } 30 120
            if (-not $f22WinBye) {
                [void](Get-WindowListEvidence 'F22-ocr-timeout'); Save-FullShot 'F22-ocr-timeout'
                $wNow0 = Find-ClipboardWindow; $sNow0 = if ($wNow0) { Get-ClipboardState $wNow0.Element } else { $null }
                [void](Save-Ev 'F22-ocr-timeout-state.json' $sNow0)
                Check 'F22-03' 'F22 前置：F8 框选 → OCR 结果浮窗（en-US，原文 2468，译文【译】2468，慢服务完成）' $false ("overlayGone=$f22OvGone；30s 内未等到 2468 结果；当前 source=«$(if($sNow0){$sNow0.source}else{''})»；target=«$(if($sNow0){$sNow0.target}else{''})»；retryEnabled=$(if($sNow0){$sNow0.retryEnabled}else{''})")
            } else {
                $winF22 = $script:F22Win0
                $stF22a = Get-ClipboardState $winF22.Element
                [void](Save-WindowShot 'F22-02-ocr-en-translated' $winF22)
                $oF22a = Read-StatusOcr 'F22-02-ocr-en-translated' $winF22 $stF22a.statusRect
                $stF22a['statusOcrRaw'] = $oF22a.raw; $stF22a['statusOcr'] = $oF22a.norm; $stF22a['statusOcrImage'] = $oF22a.image
                [void](Save-Ev 'F22-02-ocr-en-state.json' $stF22a); [void](Save-Ui 'F22-02-ocr-en-window' $winF22.Element)
                $f22Synced = Wait-IsolatedSourceLang 'en' 4
                $f22SAfterOcr = $script:F22LastSettings
                $f22ReqsA = @(Get-FakeOpenAiRequests $f22Log)
                $f22NewA = @($f22ReqsA | Select-Object -Skip $f22PreReqs.Count)
                $f22LastA = if ($f22ReqsA.Count -gt 0) { $f22ReqsA[-1] } else { $null }
                [void](Save-Ev 'F22-02-ocr-en-settings.json' $f22SAfterOcr)
                [void](Save-Ev 'F22-02-ocr-en-new-requests.json' $f22NewA)
                Check 'F22-03' 'F22 前置：F8 框选 → OCR 结果浮窗（en-US，原文 2468 可编辑，译文【译】2468，慢服务完成）' ($f22OvGone -and ($stF22a.source -match '2468') -and ($stF22a.sourceReadOnly -eq $false) -and ($stF22a.target -match '【译】') -and ($stF22a.target -match '2468') -and ($stF22a.retryEnabled -eq $true) -and ($stF22a.statusOcr -match '完成|完\s*[．.·]') -and ($stF22a.statusOcr -match 'OCR') -and ($stF22a.statusOcr -match 'tokens')) ("overlayGone=$f22OvGone；hwnd=0x$($winF22.Hwnd.ToInt64().ToString('X'))；source=«$($stF22a.source)»；readOnly=$($stF22a.sourceReadOnly)；target=«$($stF22a.target)»；statusOCR=«$($stF22a.statusOcrRaw)»")
                Check 'F22-04' 'OCR 成功(en-US)后 Settings.SourceLang 已同步为 en 并落盘；实际翻译请求提示语为「源语言：英语；目标语言：简体中文」' ($f22Synced -and ($f22SAfterOcr.SourceLang -eq 'en') -and ($f22NewA.Count -ge 1) -and ([string]$f22LastA.langLine -match '源语言：英语') -and ([string]$f22LastA.langLine -match '目标语言：简体中文')) ("settings.SourceLang=«$($f22SAfterOcr.SourceLang)»；TargetLang=«$($f22SAfterOcr.TargetLang)»；新增请求=$($f22NewA.Count)；最后请求 seq=$($f22LastA.seq) langLine=«$($f22LastA.langLine)»")

                # F22 主场景 1：OCR 结果浮窗打开时，真实 UI 下拉从 en-US 切到 ja-JP（源语言不同、目标仍 zh-CN）
                [void][UiLifeNative]::ShowWindow($script:MainHwnd, 9)
                [void][UiLifeNative]::SetForegroundWindow($script:MainHwnd)
                Start-Sleep -Milliseconds 650
                $f22CountBeforeJa = @(Get-FakeOpenAiRequests $f22Log).Count
                $f22HwndBeforeJa = $winF22.Hwnd
                $f22SelJa = Select-OcrLanguage 'OcrLanguageCombo' 'ja-JP|日语|Japanese'
                $f22JaSaved = Wait-IsolatedSourceLang 'ja' 4
                $f22SJa = $script:F22LastSettings
                [void](Save-Ev 'F22-05-select-ja.json' $f22SelJa)
                [void](Save-Ev 'F22-05-settings-after-ja.json' $f22SJa)
                Start-Sleep -Milliseconds 300
                $f22WinAfterJa = Find-ClipboardWindow
                $stF22b = if ($f22WinAfterJa) { Get-ClipboardState $f22WinAfterJa.Element } else { $null }
                $f22CountAfterJa = @(Get-FakeOpenAiRequests $f22Log).Count
                if ($f22WinAfterJa) { [void](Save-WindowShot 'F22-05-switched-to-ja' $f22WinAfterJa); [void](Save-Ui 'F22-05-window-after-ja' $f22WinAfterJa.Element) }
                [void](Save-Ev 'F22-05-state-after-ja.json' $stF22b)
                Check 'F22-05' 'OCR 结果浮窗打开时真实 UI 下拉 en-US→ja-JP：Settings.SourceLang 立即同步为 ja 并落盘；浮窗/Settings.TargetLang 仍为 zh-CN；仅切语言尚未发请求' ($f22SelJa.ok -and $f22JaSaved -and ($f22SJa.SourceLang -eq 'ja') -and ($f22SJa.TargetLang -eq 'zh-CN') -and ($null -ne $f22WinAfterJa) -and ($f22WinAfterJa.Hwnd -eq $f22HwndBeforeJa) -and ($f22CountAfterJa -eq $f22CountBeforeJa)) ("chosen=«$($f22SelJa.chosen)»；settings.SourceLang=«$($f22SJa.SourceLang)»；TargetLang=«$($f22SJa.TargetLang)»；sameHwnd=$($null -ne $f22WinAfterJa -and $f22WinAfterJa.Hwnd -eq $f22HwndBeforeJa)；请求数 $f22CountBeforeJa→$f22CountAfterJa")
                # 最小化主窗，让浮窗完整可见；真实点击“重新翻译”
                [void][UiLifeNative]::ShowWindow($script:MainHwnd, 6)
                Start-Sleep -Milliseconds 400
                $winF22 = Find-ClipboardWindow
                if ($null -eq $winF22) {
                    Check 'F22-06' '切到 ja-JP 后真实点击“重新翻译”：重译完成且请求方向为日语→简体中文' $false '切换后未找到 OCR 结果浮窗'
                } else {
                    $clickedJa = Click-RetryButton $winF22
                    $reenterJa = Wait-Until { $w = Find-ClipboardWindow; if ($w) { $s = Get-ClipboardState $w.Element; if ($s.retryEnabled -eq $false) { return $true } }; return $false } 4 50
                    $doneJa = Wait-Until {
                        $w = Find-ClipboardWindow
                        if ($w) { $s = Get-ClipboardState $w.Element; if (($s.retryEnabled -eq $true) -and ($s.target -match '【译】') -and ($s.target -match '2468') -and ($s.source -match '2468')) { $script:F22DoneJaWin = $w; $script:F22DoneJaState = $s; return $true } }
                        return $false
                    } 16 120
                    if ($doneJa) {
                        $winJa = $script:F22DoneJaWin; $stJa = $script:F22DoneJaState
                        [void](Save-WindowShot 'F22-06-retranslate-ja-completed' $winJa)
                        $oJa = Read-StatusOcr 'F22-06-retranslate-ja-completed' $winJa $stJa.statusRect
                        $stJa['statusOcrRaw'] = $oJa.raw; $stJa['statusOcr'] = $oJa.norm; $stJa['statusOcrImage'] = $oJa.image
                        [void](Save-Ev 'F22-06-retranslate-ja-state.json' $stJa); [void](Save-Ui 'F22-06-retranslate-ja-window' $winJa.Element)
                        Start-Sleep -Milliseconds 350
                        $f22ReqsB = @(Get-FakeOpenAiRequests $f22Log)
                        $f22NewB = @($f22ReqsB | Select-Object -Skip $f22CountBeforeJa)
                        $f22LastB = if ($f22ReqsB.Count -gt 0) { $f22ReqsB[-1] } else { $null }
                        [void](Save-Ev 'F22-06-retranslate-ja-new-requests.json' $f22NewB)
                        $f22SJaDone = Get-IsolatedSettingsSnapshot
                        [void](Save-Ev 'F22-06-settings-after-ja-retranslate.json' $f22SJaDone)
                        Check 'F22-06' '切到 ja-JP 后真实点击“重新翻译”：进入加载并完成（【译】2468，状态含完成）；实际翻译请求提示语变为「源语言：日语；目标语言：简体中文」，Settings.SourceLang 保持 ja' ($clickedJa -and $reenterJa -and $doneJa -and ($stJa.statusOcr -match '完成') -and ($stJa.statusOcr -match '重译|修改后的原') -and ($f22NewB.Count -ge 1) -and ([string]$f22LastB.langLine -match '源语言：日语') -and ([string]$f22LastB.langLine -match '目标语言：简体中文') -and ($f22SJaDone.SourceLang -eq 'ja')) ("clicked=$clickedJa；reenterLoading=$reenterJa；settled=$doneJa；source=«$($stJa.source)»；target=«$($stJa.target)»；statusOCR=«$($stJa.statusOcrRaw)»；新增请求=$($f22NewB.Count)；seq=$($f22LastB.seq) langLine=«$($f22LastB.langLine)»；settings.SourceLang=«$($f22SJaDone.SourceLang)»")
                    } else {
                        $wNow = Find-ClipboardWindow; $sNow = if ($wNow) { Get-ClipboardState $wNow.Element } else { $null }
                        [void](Save-Ev 'F22-06-retranslate-ja-not-completed-state.json' $sNow)
                        Check 'F22-06' '切到 ja-JP 后真实点击“重新翻译”最终完成且请求方向为日语→简体中文' $false ("clicked=$clickedJa；reenterLoading=$reenterJa；16s 内未完成；target=«$(if($sNow){$sNow.target}else{''})»；retryEnabled=$(if($sNow){$sNow.retryEnabled}else{''})")
                    }
                }

                # F22 主场景 2：OCR 结果浮窗打开时，真实 UI 下拉 ja-JP→zh-CN（=TargetLang）→ 重译走“源=目标不调用翻译”分支且无新请求
                [void][UiLifeNative]::ShowWindow($script:MainHwnd, 9)
                [void][UiLifeNative]::SetForegroundWindow($script:MainHwnd)
                Start-Sleep -Milliseconds 650
                $f22CountBeforeZh = @(Get-FakeOpenAiRequests $f22Log).Count
                $f22SelZh = Select-OcrLanguage 'OcrLanguageCombo' 'zh-CN|中文|Chinese'
                $f22ZhSaved = Wait-IsolatedSourceLang 'zh-CN' 4
                $f22SZh = $script:F22LastSettings
                [void](Save-Ev 'F22-07-select-zh-CN.json' $f22SelZh)
                [void](Save-Ev 'F22-07-settings-after-zh-CN.json' $f22SZh)
                [void][UiLifeNative]::ShowWindow($script:MainHwnd, 6)
                Start-Sleep -Milliseconds 450
                $winF22z = Find-ClipboardWindow
                if (($null -eq $winF22z) -or (-not $f22ZhSaved)) {
                    Check 'F22-07' '切到 zh-CN 后 Settings.SourceLang 同步为 zh-CN；点击重新翻译进入“源=目标”分支且不发请求' $false ("chosen=«$($f22SelZh.chosen)»；settings.SourceLang=«$($f22SZh.SourceLang)»；clipWindowVisible=$($null -ne $winF22z)")
                } else {
                    $clickedZh = Click-RetryButton $winF22z
                    Start-Sleep -Milliseconds 1400
                    $stZh = Get-ClipboardState $winF22z.Element
                    [void](Save-WindowShot 'F22-07-retranslate-zh-same-language' $winF22z)
                    $oZh = Read-StatusOcr 'F22-07-retranslate-zh-same-language' $winF22z $stZh.statusRect
                    $stZh['statusOcrRaw'] = $oZh.raw; $stZh['statusOcr'] = $oZh.norm; $stZh['statusOcrImage'] = $oZh.image
                    [void](Save-Ev 'F22-07-retranslate-zh-state.json' $stZh); [void](Save-Ui 'F22-07-retranslate-zh-window' $winF22z.Element)
                    $f22CountAfterZh = @(Get-FakeOpenAiRequests $f22Log).Count
                    $f22SZhDone = Get-IsolatedSettingsSnapshot
                    [void](Save-Ev 'F22-07-settings-after-zh-retranslate.json' $f22SZhDone)
                    $sameLangMsg = ($stZh.statusOcr -match '识别完成') -and ($stZh.statusOcr -match '未调用|未调|没有调用') -and (($stZh.statusOcr -match 'zh') -or ($stZh.statusOcr -match '同为'))
                    Check 'F22-07' '切到 zh-CN（=目标语言）后 Settings.SourceLang 落盘为 zh-CN；真实点击“重新翻译”命中“源语言与目标语言同为 zh-CN，未调用翻译”，原文保留、译文清空、无新增翻译请求' ($f22SelZh.ok -and $f22ZhSaved -and ($f22SZh.SourceLang -eq 'zh-CN') -and ($f22SZh.TargetLang -eq 'zh-CN') -and $clickedZh -and $sameLangMsg -and ($stZh.source -match '2468') -and ($stZh.target -eq '') -and ($stZh.retryEnabled -eq $true) -and ($f22CountAfterZh -eq $f22CountBeforeZh) -and ($f22SZhDone.SourceLang -eq 'zh-CN')) ("chosen=«$($f22SelZh.chosen)»；settings.SourceLang=«$($f22SZh.SourceLang)»；TargetLang=«$($f22SZh.TargetLang)»；clicked=$clickedZh；source=«$($stZh.source)»；target=«$($stZh.target)»；retryEnabled=$($stZh.retryEnabled)；statusOCR=«$($stZh.statusOcrRaw)»；请求数 $f22CountBeforeZh→$f22CountAfterZh")
                }

                # F22 主场景 3：再切回 en-US → 重译恢复真实翻译，请求方向回到英语；TargetLang 全程未被改写
                [void][UiLifeNative]::ShowWindow($script:MainHwnd, 9)
                [void][UiLifeNative]::SetForegroundWindow($script:MainHwnd)
                Start-Sleep -Milliseconds 650
                $f22CountBeforeEn2 = @(Get-FakeOpenAiRequests $f22Log).Count
                $f22SelEn2 = Select-OcrLanguage 'OcrLanguageCombo' 'en-US|英语|English'
                $f22En2Saved = Wait-IsolatedSourceLang 'en' 4
                $f22SEn2 = $script:F22LastSettings
                [void](Save-Ev 'F22-08-select-en-again.json' $f22SelEn2)
                [void](Save-Ev 'F22-08-settings-after-en-again.json' $f22SEn2)
                [void][UiLifeNative]::ShowWindow($script:MainHwnd, 6)
                Start-Sleep -Milliseconds 400
                $winF22e = Find-ClipboardWindow
                if (($null -eq $winF22e) -or (-not $f22En2Saved)) {
                    Check 'F22-08' '切回 en-US 后真实点击“重新翻译”恢复翻译：请求方向回到英语→简体中文，Settings.SourceLang=en 且 TargetLang 仍为 zh-CN' $false ("chosen=«$($f22SelEn2.chosen)»；settings.SourceLang=«$($f22SEn2.SourceLang)»；clipWindowVisible=$($null -ne $winF22e)")
                } else {
                    $clickedEn2 = Click-RetryButton $winF22e
                    $reenterEn2 = Wait-Until { $w = Find-ClipboardWindow; if ($w) { $s = Get-ClipboardState $w.Element; if ($s.retryEnabled -eq $false) { return $true } }; return $false } 4 50
                    $doneEn2 = Wait-Until {
                        $w = Find-ClipboardWindow
                        if ($w) { $s = Get-ClipboardState $w.Element; if (($s.retryEnabled -eq $true) -and ($s.target -match '【译】') -and ($s.target -match '2468') -and ($s.source -match '2468')) { $script:F22DoneEn2Win = $w; $script:F22DoneEn2State = $s; return $true } }
                        return $false
                    } 16 120
                    if ($doneEn2) {
                        $winEn2 = $script:F22DoneEn2Win; $stEn2 = $script:F22DoneEn2State
                        [void](Save-WindowShot 'F22-08-back-en-completed' $winEn2)
                        $oEn2 = Read-StatusOcr 'F22-08-back-en-completed' $winEn2 $stEn2.statusRect
                        $stEn2['statusOcrRaw'] = $oEn2.raw; $stEn2['statusOcr'] = $oEn2.norm; $stEn2['statusOcrImage'] = $oEn2.image
                        [void](Save-Ev 'F22-08-back-en-state.json' $stEn2); [void](Save-Ui 'F22-08-back-en-window' $winEn2.Element)
                        Start-Sleep -Milliseconds 350
                        $f22ReqsC = @(Get-FakeOpenAiRequests $f22Log)
                        $f22NewC = @($f22ReqsC | Select-Object -Skip $f22CountBeforeEn2)
                        $f22LastC = if ($f22ReqsC.Count -gt 0) { $f22ReqsC[-1] } else { $null }
                        [void](Save-Ev 'F22-08-back-en-new-requests.json' $f22NewC)
                        $f22SEnd = Get-IsolatedSettingsSnapshot
                        [void](Save-Ev 'F22-08-settings-final.json' $f22SEnd)
                        Check 'F22-08' '再切回 en-US：真实点击“重新翻译”进入加载并完成；实际翻译请求方向回到「源语言：英语；目标语言：简体中文」，最终 Settings.SourceLang=en、TargetLang=zh-CN 全程未被改写' ($f22SelEn2.ok -and $clickedEn2 -and $reenterEn2 -and $doneEn2 -and ($stEn2.statusOcr -match '完成') -and ($stEn2.target -match '【译】') -and ($stEn2.target -match '2468') -and ($f22NewC.Count -ge 1) -and ([string]$f22LastC.langLine -match '源语言：英语') -and ([string]$f22LastC.langLine -match '目标语言：简体中文') -and ($f22SEnd.SourceLang -eq 'en') -and ($f22SEnd.TargetLang -eq 'zh-CN')) ("clicked=$clickedEn2；reenterLoading=$reenterEn2；settled=$doneEn2；source=«$($stEn2.source)»；target=«$($stEn2.target)»；statusOCR=«$($stEn2.statusOcrRaw)»；新增请求=$($f22NewC.Count)；seq=$($f22LastC.seq) langLine=«$($f22LastC.langLine)»；最终 settings.SourceLang=«$($f22SEnd.SourceLang)»；TargetLang=«$($f22SEnd.TargetLang)»")
                    } else {
                        $wNow = Find-ClipboardWindow; $sNow = if ($wNow) { Get-ClipboardState $wNow.Element } else { $null }
                        [void](Save-Ev 'F22-08-back-en-not-completed-state.json' $sNow)
                        Check 'F22-08' '再切回 en-US 后真实点击“重新翻译”恢复完成且请求方向回到英语→简体中文' $false ("clicked=$clickedEn2；reenterLoading=$reenterEn2；16s 内未完成；target=«$(if($sNow){$sNow.target}else{''})»；retryEnabled=$(if($sNow){$sNow.retryEnabled}else{''})")
                    }
                }
            }
        }
    }
}
catch {
    $err = $_.Exception.Message
    Note "FATAL: $err"
    try { [void](Get-WindowListEvidence 'fatal-windows') } catch { }
    try { Save-FullShot 'fatal-fullscreen' | Out-Null } catch { }
    try { Check 'RUN-ERROR' '回归脚本未发生致命异常' $false $err } catch { }
    $exitCode = 2
}
finally {
    try {
        if ($script:TwProc -and -not $script:TwProc.HasExited) { Stop-Process -Id $script:TwProc.Id -Force -ErrorAction SilentlyContinue }
    } catch { }
    try { if ($script:SlowProc -and -not $script:SlowProc.HasExited) { Stop-Process -Id $script:SlowProc.Id -Force -ErrorAction SilentlyContinue } } catch { }
    try { Stop-App 'final' } catch { }
    try { Restore-ClipboardSnapshot $script:OriginalClipboard } catch { }
    try { Flush-Results } catch { }
}
$all = @($script:Checks)
$failCount = @($all | Where-Object { -not $_.ok }).Count
$passCount = @($all | Where-Object { $_.ok }).Count
Note ("===== 完成：PASS=$passCount FAIL=$failCount 共$($all.Count) 项；证据目录=$($script:EvidenceDir) =====")
Write-Host ("SUMMARY PASS=$passCount FAIL=$failCount TOTAL=$($all.Count) EVIDENCE=$($script:EvidenceDir)")
if ($failCount -gt 0 -and $exitCode -eq 0) { $exitCode = 1 }
exit $exitCode
