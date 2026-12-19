#requires -Version 5.1
<#
GTBox 1.87.2 真实 UI 点击回归第二轮（隔离数据）：
  1) 原生 Save/Open #32770 对话框：恢复前台 + SendKeys Alt+N/Ctrl+A/Ctrl+V/Enter 粘贴完整路径；
  2) 资产包/汉化补丁包导出到审计 out、真实导入预检确认、落盘与重启持久化；
  3) 本地假慢 OpenAI 服务 + 真实 UIA 点击「开始翻译」→确认→「暂停或继续翻译」→继续→完成。
只写审计根与 r2 证据目录。必须用 Windows PowerShell 5.1 STA 运行。
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = 'E:\Downloads\DeepSeek\GTBox',
    [string]$AuditRoot = 'E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-realclick-r2',
    [string]$Stamp = '',
    [string]$SettingsTemplate = 'E:\Downloads\DeepSeek\gtbox-audit-20261218\queue-ui-selftest-iso\settings.json',
    [string]$ExePath = ''
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.IO.Compression.FileSystem

if (-not ('UrNative' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class UrNative {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int n);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr GetParent(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern int GetDlgCtrlID(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr SetFocus(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);
    [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, string lParam);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")] public static extern IntPtr SendMessageSb(IntPtr hWnd, uint msg, IntPtr wParam, StringBuilder lParam);
    public static IntPtr[] WindowsOf(int pid) {
        var list = new List<IntPtr>();
        EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == (uint)pid) list.Add(h); return true; }, IntPtr.Zero);
        return list.ToArray();
    }
    public static IntPtr[] ChildrenOf(IntPtr parent) {
        var list = new List<IntPtr>();
        EnumChildWindows(parent, (h, l) => { list.Add(h); return true; }, IntPtr.Zero);
        return list.ToArray();
    }
    public static string TitleOf(IntPtr h) { var sb = new StringBuilder(512); GetWindowText(h, sb, sb.Capacity); return sb.ToString(); }
    public static string ClassOf(IntPtr h) { var sb = new StringBuilder(256); GetClassName(h, sb, sb.Capacity); return sb.ToString(); }
}
'@
}
[void][UrNative]::SetProcessDPIAware()

$script:StartedAt = Get-Date
if (-not $Stamp) { $Stamp = $script:StartedAt.ToString('yyyyMMdd-HHmmss') }
$script:RepoRoot = [IO.Path]::GetFullPath($RepoRoot).TrimEnd('\')
$script:AuditRoot = [IO.Path]::GetFullPath($AuditRoot).TrimEnd('\')
$script:DataDir = Join-Path $script:AuditRoot 'data'
$script:GameDir = Join-Path $script:AuditRoot 'games\DemoMv-UR'
$script:OutDir = Join-Path $script:AuditRoot 'out'
$script:EvidenceDir = Join-Path $script:RepoRoot ('tools\ui-realclick-regression\r2\runs\' + $Stamp)
$script:Exe = if ($ExePath) { [IO.Path]::GetFullPath($ExePath) } else { Join-Path $script:RepoRoot 'dist\GTBox-1.87.2-win-x64\GTBox.exe' }
$script:AppDir = Split-Path -Parent $script:Exe
$script:GameId = 'ur-demo-mv'
$script:GameTitle = 'DemoMv 真实点击回归'
$script:ProjectPath = Join-Path $script:DataDir ('projects\' + $script:GameId + '.project.json')
$script:GlossaryPath = Join-Path $script:DataDir 'glossary.json'
$script:TmPath = Join-Path $script:DataDir 'translation-memory.json'
$script:AssetPackPath = Join-Path $script:OutDir 'DemoMv-UR.gtbpack'
$script:PatchPath = Join-Path $script:OutDir 'DemoMv-UR.gtboxpatch'
$script:Utf8 = New-Object System.Text.UTF8Encoding($false)
$script:Checks = New-Object System.Collections.ArrayList
$script:Timeline = New-Object System.Collections.ArrayList
$script:Proc = $null
$script:MainWin = $null
$script:AppPid = 0
$script:MainHwnd = [IntPtr]::Zero

foreach ($d in @($script:OutDir, $script:EvidenceDir)) { if (-not (Test-Path -LiteralPath $d)) { [void](New-Item -ItemType Directory -Path $d -Force) } }
if (-not $script:AuditRoot.StartsWith('E:\Downloads\DeepSeek\gtbox-audit-', [StringComparison]::OrdinalIgnoreCase)) { throw "拒绝在非审计根下操作：$script:AuditRoot" }

function Now { (Get-Date).ToString('HH:mm:ss.fff') }
function Note([string]$m) { [void]$script:Timeline.Add((Now) + ' ' + $m); Write-Host ((Now) + ' ' + $m) }
function Check([string]$id, [string]$desc, [bool]$ok, [string]$detail = '') {
    [void]$script:Checks.Add([ordered]@{ id = $id; desc = $desc; ok = $ok; detail = $detail; at = (Get-Date).ToString('o') })
    $tag = if ($ok) { 'PASS' } else { 'FAIL' }
    Write-Host ("[{0}] {1} {2} :: {3}" -f $tag, $id, $desc, $detail)
    try { Flush-Results } catch { }
}
function Flush-Results {
    $dllPath = Join-Path $script:AppDir 'GTBox.dll'
    $dllMtime = if (Test-Path -LiteralPath $dllPath) { (Get-Item -LiteralPath $dllPath).LastWriteTime.ToString('o') } else { 'single-file/n-a' }
    $obj = [ordered]@{ stamp = $Stamp; at = (Get-Date).ToString('o'); checks = @($script:Checks); timeline = @($script:Timeline); pid = $script:AppPid; auditRoot = $script:AuditRoot; dataDir = $script:DataDir; exe = $script:Exe; exeMtime = (Get-Item -LiteralPath $script:Exe).LastWriteTime.ToString('o'); dllMtime = $dllMtime }
    Write-TextFile (Join-Path $script:EvidenceDir 'checks.json') (($obj | ConvertTo-Json -Depth 16) + "`n")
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
function Get-BytesSha256([byte[]]$bytes) { $sha = [Security.Cryptography.SHA256]::Create(); try { ($sha.ComputeHash($bytes) | ForEach-Object { $_.ToString('x2') }) -join '' } finally { $sha.Dispose() } }
function Get-DirHashes([string]$dir) {
    $out = [ordered]@{}
    foreach ($f in @(Get-ChildItem -LiteralPath $dir -Recurse -File -Force | Sort-Object FullName)) {
        $rel = $f.FullName.Substring($dir.Length + 1).Replace('\', '/')
        $out[$rel] = [ordered]@{ sha256 = (Get-Sha256 $f.FullName); size = [long]$f.Length }
    }
    return $out
}
function Read-SharedText([string]$path) {
    for ($i = 0; $i -lt 25; $i++) {
        try {
            $fs = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)
            $sr = New-Object IO.StreamReader($fs, $script:Utf8); $t = $sr.ReadToEnd(); $sr.Close(); $fs.Close(); return $t
        } catch { Start-Sleep -Milliseconds 100 }
    }
    throw "无法读取文件：$path"
}
function Read-JsonFile([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { return $null }
    return ((Read-SharedText $path) | ConvertFrom-Json)
}
function Wait-Until([scriptblock]$cond, [double]$timeoutSec = 10, [int]$pollMs = 150) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $timeoutSec) {
        try { if (& $cond) { return $true } } catch { }
        Start-Sleep -Milliseconds $pollMs
    }
    return $false
}

# ---------------- UIA ----------------
function Get-TopWindows([int]$AppPid) {
    $out = @()
    foreach ($h in [UrNative]::WindowsOf($AppPid)) {
        try { if ([UrNative]::IsWindowVisible($h)) { $out += [System.Windows.Automation.AutomationElement]::FromHandle($h) } } catch { }
    }
    return $out
}
function Get-WindowInfos([int]$AppPid) {
    $list = @()
    foreach ($h in [UrNative]::WindowsOf($AppPid)) {
        $list += [ordered]@{ hwnd = ('0x' + $h.ToInt64().ToString('X')); visible = [bool][UrNative]::IsWindowVisible($h); enabled = [bool][UrNative]::IsWindowEnabled($h); title = [UrNative]::TitleOf($h); cls = [UrNative]::ClassOf($h) }
    }
    return $list
}
function Save-WindowList([string]$Label, [int]$AppPid) {
    $infos = @(Get-WindowInfos $AppPid)
    Write-TextFile (Join-Path $script:EvidenceDir ("{0}.windows.json" -f $Label)) (($infos | ConvertTo-Json -Depth 6) + "`n")
    return $infos
}
function Get-ElValue($e) {
    try { return [string]$e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { return $null }
}
function Get-UiSnapshot($Win) {
    $texts = New-Object System.Collections.ArrayList
    $buttons = New-Object System.Collections.ArrayList
    $edits = New-Object System.Collections.ArrayList
    $checks = New-Object System.Collections.ArrayList
    $all = $Win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    foreach ($e in $all) {
        try {
            $ct = $e.Current.ControlType.ProgrammaticName -replace '^ControlType\.', ''
            if ($ct -eq 'Text') {
                $n = [string]$e.Current.Name
                if ($n) { [void]$texts.Add($n) }
            } elseif ($ct -eq 'Button') {
                [void]$buttons.Add([ordered]@{ name = [string]$e.Current.Name; enabled = [bool]$e.Current.IsEnabled; offscreen = [bool]$e.Current.IsOffscreen })
            } elseif ($ct -eq 'Edit') {
                [void]$edits.Add([ordered]@{ name = [string]$e.Current.Name; automationId = [string]$e.Current.AutomationId; helpText = [string]$e.Current.HelpText; value = (Get-ElValue $e); enabled = [bool]$e.Current.IsEnabled; offscreen = [bool]$e.Current.IsOffscreen; top = [math]::Round($e.Current.BoundingRectangle.Top); left = [math]::Round($e.Current.BoundingRectangle.Left); rect = @([int]$e.Current.BoundingRectangle.Width, [int]$e.Current.BoundingRectangle.Height) })
            } elseif ($ct -eq 'CheckBox') {
                $toggle = $null; try { $toggle = [bool]$e.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState } catch { }
                [void]$checks.Add([ordered]@{ name = [string]$e.Current.Name; helpText = [string]$e.Current.HelpText; toggle = $toggle; enabled = [bool]$e.Current.IsEnabled })
            }
        } catch { }
    }
    return [ordered]@{ at = (Get-Date).ToString('o'); title = [string]$Win.Current.Name; texts = @($texts); buttons = @($buttons); edits = @($edits); checks = @($checks) }
}
function Save-Ui([string]$Label, $Win = $null) {
    if ($null -eq $Win) { $Win = $script:MainWin }
    $snap = Get-UiSnapshot $Win
    $p = Join-Path $script:EvidenceDir ("{0}.ui.json" -f $Label)
    Write-TextFile $p (($snap | ConvertTo-Json -Depth 12) + "`n")
    return $snap
}
function Find-UiButton($Win, [string]$Name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
    foreach ($e in @($Win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond))) {
        try { if ([string]$e.Current.Name -eq $Name) { return $e } } catch { }
    }
    return $null
}
function Invoke-UiButton($Win, [string]$Name) {
    $e = Find-UiButton -Win $Win -Name $Name
    if ($null -eq $e) { return $false }
    try {
        if (-not $e.Current.IsEnabled) { return $false }
        $e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        return $true
    } catch { return $false }
}
function Get-ButtonState($Snap, [string]$Name) {
    foreach ($b in @($Snap.buttons)) { if ($b.name -eq $Name) { return $b } }
    return $null
}
function Save-Screenshot([string]$Label, $Win = $null) {
    try {
        if ($null -eq $Win) { $Win = $script:MainWin }
        $hwnd = [IntPtr]$Win.Current.NativeWindowHandle
        [void][UrNative]::ShowWindow($hwnd, 9)
        [void][UrNative]::SetForegroundWindow($hwnd)
        Start-Sleep -Milliseconds 350
        $r = New-Object UrNative+RECT
        if (-not [UrNative]::GetWindowRect($hwnd, [ref]$r)) { return }
        $w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
        if ($w -le 0 -or $h -le 0 -or $w -gt 4000 -or $h -gt 3000) { return }
        $bmp = New-Object System.Drawing.Bitmap($w, $h)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($r.Left, $r.Top, 0, 0, (New-Object System.Drawing.Size($w, $h)))
        $g.Dispose()
        $bmp.Save((Join-Path $script:EvidenceDir ($Label + '.png')), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    } catch { }
}

# ---------------- ThemedDialog（应用内模态确认/提示框） ----------------
function Get-Dialogs([int]$AppPid) {
    $out = New-Object System.Collections.ArrayList
    try {
        foreach ($h in [UrNative]::WindowsOf($AppPid)) {
            try {
                if (-not [UrNative]::IsWindowVisible($h)) { continue }
                if ($h -eq $script:MainHwnd) { continue }
                if ([UrNative]::ClassOf($h) -eq '#32770') { continue }
                $w = [System.Windows.Automation.AutomationElement]::FromHandle($h)
                $ok = $null; $cancel = $null
                $texts = New-Object System.Collections.ArrayList
                $otherButtons = New-Object System.Collections.ArrayList
                $desc = $w.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
                foreach ($e in $desc) {
                    try {
                        $ct = $e.Current.ControlType.ProgrammaticName -replace '^ControlType\.', ''
                        $n = [string]$e.Current.Name
                        if ($ct -eq 'Button') {
                            if (($n -eq '确定' -or $n -eq '知道了' -or $n -eq '是' -or $n -eq 'OK') -and $null -eq $ok) { $ok = $e }
                            elseif (($n -eq '取消' -or $n -eq '否' -or $n -eq 'Cancel') -and $null -eq $cancel) { $cancel = $e }
                            else { [void]$otherButtons.Add($n) }
                        } elseif (($ct -eq 'Text' -or $ct -eq 'Document') -and $n) { [void]$texts.Add($n) }
                    } catch { }
                }
                if ($null -eq $ok) { continue }
                $msg = ($texts -join "`n")
                $winTitle = ''
                try { $winTitle = [string]$w.Current.Name } catch { }
                $cancelUsable = $false
                if ($cancel) { try { $cancelUsable = [bool]$cancel.Current.IsEnabled } catch { } }
                [void]$out.Add([pscustomobject]@{ Element = $w; Hwnd = $h; Title = $winTitle; Message = $msg; OkElement = $ok; CancelElement = $(if ($cancelUsable) { $cancel } else { $null }); OkName = [string]$ok.Current.Name; CancelName = $(if ($cancelUsable) { [string]$cancel.Current.Name } else { '' }); WindowClass = [UrNative]::ClassOf($h) })
            } catch { }
        }
    } catch { }
    return @($out)
}
function Wait-Dialog([int]$AppPid, [string]$Pattern, [double]$TimeoutSec = 15) {
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        foreach ($d in @(Get-Dialogs $AppPid)) { if (([string]$d.Message) -match $Pattern -or ([string]$d.Title -match $Pattern)) { return $d } }
        Start-Sleep -Milliseconds 120
    }
    $winList = Save-WindowList ('timeout-dialog-' + ((Get-Date).ToString('HHmmssfff'))) $AppPid
    Write-Host ("  ! Wait-Dialog 超时 pattern=«" + $Pattern + "» 顶层窗口=" + (($winList | Where-Object { $_.visible } | ForEach-Object { '[' + $_.title + '|' + $_.cls + '|vis=' + $_.visible + ']' }) -join ' '))
    return $null
}
function Invoke-DialogButton($Dialog, [ValidateSet('Ok', 'Cancel')][string]$Which) {
    $el = if ($Which -eq 'Ok') { $Dialog.OkElement } else { $Dialog.CancelElement }
    if ($null -eq $el) { return $false }
    try { $el.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); return $true } catch { return $false }
}
function Save-DialogEvidence([string]$Label, $Dialog) {
    $obj = [ordered]@{ label = $Label; at = (Get-Date).ToString('o'); hwnd = ('0x' + $Dialog.Hwnd.ToInt64().ToString('X')); title = $Dialog.Title; message = $Dialog.Message; okName = $Dialog.OkName; cancelName = $Dialog.CancelName; windowClass = $Dialog.WindowClass }
    [void](Save-Ev ("{0}.dialog.json" -f $Label) $obj)
    Write-Host ("  dialog[{0}] hwnd={1} title=«{2}» ok=«{3}» cancel=«{4}» msg=«{5}»" -f $Label, $obj.hwnd, $Dialog.Title, $Dialog.OkName, $Dialog.CancelName, (($Dialog.Message -replace "`r?`n", ' / ')))
    try {
        $r = New-Object UrNative+RECT
        if ([UrNative]::GetWindowRect($Dialog.Hwnd, [ref]$r)) {
            $w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
            if ($w -gt 0 -and $h -gt 0 -and $w -lt 4000 -and $h -lt 3000) {
                $bmp = New-Object System.Drawing.Bitmap($w, $h)
                $g = [System.Drawing.Graphics]::FromImage($bmp)
                $g.CopyFromScreen($r.Left, $r.Top, 0, 0, (New-Object System.Drawing.Size($w, $h)))
                $g.Dispose(); $bmp.Save((Join-Path $script:EvidenceDir ("{0}.dialog.png" -f $Label)), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
            }
        }
    } catch { }
    return $obj
}

# ---------------- 原生文件对话框（#32770） ----------------
function Get-DialogTree($Win) {
    $rows = @()
    $all = $Win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    foreach ($e in $all) {
        try {
            $ct = $e.Current.ControlType.ProgrammaticName -replace '^ControlType\.', ''
            $rect = $e.Current.BoundingRectangle
            $rows += [ordered]@{ ct = $ct; name = [string]$e.Current.Name; aid = [string]$e.Current.AutomationId; cls = [string]$e.Current.ClassName; enabled = [bool]$e.Current.IsEnabled; offscreen = [bool]$e.Current.IsOffscreen; rect = @([int]$rect.Left, [int]$rect.Top, [int]$rect.Width, [int]$rect.Height); value = $(if ($ct -eq 'Edit') { Get-ElValue $e } else { $null }) }
        } catch { }
    }
    return $rows
}
function Clear-StrayDialogs {
    foreach ($h in [UrNative]::WindowsOf($script:AppPid)) {
        try {
            if ($h -eq $script:MainHwnd) { continue }
            if (-not [UrNative]::IsWindowVisible($h)) { continue }
            if ([UrNative]::ClassOf($h) -ne '#32770') { continue }
            $t = [UrNative]::TitleOf($h)
            if ($t -eq '重命名') { continue }
            if ($t -match '导出|导入|另存为|保存|打开') { [UrNative]::PostMessage($h, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null; Note ("  清理残留文件对话框[$t] via WM_CLOSE") }
        } catch { }
    }
    Start-Sleep -Milliseconds 350
}

# ---------------- 原生文件对话框：真实键盘 + 剪贴板粘贴（第二轮） ----------------
function Get-Win32EditText([IntPtr]$h) {
    try {
        $sb = New-Object System.Text.StringBuilder 4096
        [void][UrNative]::SendMessageSb($h, 0x000D, [IntPtr]4096, $sb)
        return $sb.ToString()
    } catch { return '' }
}
function Get-ClipboardTextSnapshot {
    for ($i = 0; $i -lt 12; $i++) {
        try {
            if ([System.Windows.Forms.Clipboard]::ContainsText()) {
                return @{ HadText = $true; Text = [System.Windows.Forms.Clipboard]::GetText() }
            }
            return @{ HadText = $false; Text = $null }
        } catch { Start-Sleep -Milliseconds 80 }
    }
    return @{ HadText = $false; Text = $null; ReadFailed = $true }
}
function Restore-ClipboardTextSnapshot($snap) {
    for ($i = 0; $i -lt 12; $i++) {
        try {
            if ($snap.HadText) { [System.Windows.Forms.Clipboard]::SetText([string]$snap.Text) }
            else { [System.Windows.Forms.Clipboard]::Clear() }
            return $true
        } catch { Start-Sleep -Milliseconds 80 }
    }
    return $false
}
function Set-ClipboardTextWithRetry([string]$text) {
    for ($i = 0; $i -lt 12; $i++) {
        try { [System.Windows.Forms.Clipboard]::SetText($text); return $true } catch { Start-Sleep -Milliseconds 80 }
    }
    return $false
}
function Get-FileDialogEdits($dlgHwnd) {
    $out = @()
    foreach ($ch in [UrNative]::ChildrenOf($dlgHwnd)) {
        try {
            if ([UrNative]::ClassOf($ch) -ne 'Edit') { continue }
            if (-not [UrNative]::IsWindowVisible($ch) -or -not [UrNative]::IsWindowEnabled($ch)) { continue }
            $r = New-Object UrNative+RECT
            if (-not [UrNative]::GetWindowRect($ch, [ref]$r)) { continue }
            $w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
            if ($w -lt 100 -or $h -lt 8) { continue }
            $out += [pscustomobject]@{
                Hwnd = $ch; Id = [int][UrNative]::GetDlgCtrlID($ch)
                ParentHandle = [UrNative]::GetParent($ch)
                ParentId = [int][UrNative]::GetDlgCtrlID([UrNative]::GetParent($ch))
                Left = $r.Left; Top = $r.Top; Width = $w; Height = $h
                Text = (Get-Win32EditText $ch)
            }
        } catch { }
    }
    return @($out | Sort-Object @{ Expression = { if ($_.Id -in @(1148, 1001, 1152, 1150) -or $_.ParentId -eq 1148) { 0 } else { 1 } } }, @{ Expression = { $_.Width }; Descending = $true })
}
function Complete-FileDialog([string]$Label, [string]$TargetPath, [string]$ButtonRegex, [double]$TimeoutSec = 18) {
    # 关键：不向 filename Edit 发 WM_SETTEXT。Show/Bring/SetForeground 后，用 SendKeys 真实按键，路径经剪贴板粘贴。
    $dlgHwnd = [IntPtr]::Zero
    $fallback = [IntPtr]::Zero
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $TimeoutSec) {
        foreach ($h in [UrNative]::WindowsOf($script:AppPid)) {
            try {
                if ($h -eq $script:MainHwnd -or -not [UrNative]::IsWindowVisible($h) -or [UrNative]::ClassOf($h) -ne '#32770') { continue }
                $t = [UrNative]::TitleOf($h)
                if ($t -eq '重命名') { continue }
                if ($t -match $ButtonRegex -or $t -match '导出|导入|另存为|打开|保存|Save|Open') { $dlgHwnd = $h; break }
                if ($fallback -eq [IntPtr]::Zero -and $t) { $fallback = $h }
            } catch { }
        }
        if ($dlgHwnd -ne [IntPtr]::Zero) { break }
        Start-Sleep -Milliseconds 120
    }
    if ($dlgHwnd -eq [IntPtr]::Zero) { $dlgHwnd = $fallback }
    if ($dlgHwnd -eq [IntPtr]::Zero) {
        $wl = Save-WindowList ($Label + '-file-dialog-timeout') $script:AppPid
        Note ("  ! 未等到 #32770；可见窗口=" + (($wl | Where-Object { $_.visible } | ForEach-Object { '[' + $_.title + '|' + $_.cls + ']' }) -join ' '))
        return [pscustomobject]@{ Ok = $false; Title = ''; EditName = ''; EditAid = ''; ButtonName = ''; SetMethod = ''; ClickMethod = ''; Reason = 'no-dialog' }
    }
    Start-Sleep -Milliseconds 350
    $title = [UrNative]::TitleOf($dlgHwnd)
    $children = @()
    foreach ($ch in [UrNative]::ChildrenOf($dlgHwnd)) {
        try {
            $cls = [UrNative]::ClassOf($ch); $txt = [UrNative]::TitleOf($ch)
            $r = New-Object UrNative+RECT; [void][UrNative]::GetWindowRect($ch, [ref]$r)
            $children += [ordered]@{ hwnd = ('0x' + $ch.ToInt64().ToString('X')); cls = $cls; text = $txt; id = [int][UrNative]::GetDlgCtrlID($ch); parentId = [int][UrNative]::GetDlgCtrlID([UrNative]::GetParent($ch)); visible = [bool][UrNative]::IsWindowVisible($ch); enabled = [bool][UrNative]::IsWindowEnabled($ch); rect = @($r.Left, $r.Top, ($r.Right - $r.Left), ($r.Bottom - $r.Top)) }
        } catch { }
    }
    [void](Save-Ev ("{0}.file-dialog.win32.json" -f $Label) ([ordered]@{ label = $Label; at = (Get-Date).ToString('o'); title = $title; hwnd = ('0x' + $dlgHwnd.ToInt64().ToString('X')); children = $children }))
    $altN = '%n'
    $btn = @($children | Where-Object { $_.cls -eq 'Button' -and $_.visible -and $_.enabled -and $_.id -eq 1 }) | Select-Object -First 1
    $btnName = if ($btn) { [string]$btn.text } else { '' }
    $clip = Get-ClipboardTextSnapshot
    $clipRestored = $false
    $fgBefore = [UrNative]::GetForegroundWindow()
    [void][UrNative]::ShowWindow($dlgHwnd, 9)
    [void][UrNative]::BringWindowToTop($dlgHwnd)
    [void][UrNative]::SetForegroundWindow($dlgHwnd)
    Start-Sleep -Milliseconds 280
    $fgAfter = [UrNative]::GetForegroundWindow()
    $methodUsed = ''
    $editAfter = @(); $matchedText = ''; $chosen = $null
    $closed = $false; $enterDispatched = $false; $fallbackMouseUsed = $false
    try {
        # 首次：Alt+N 聚焦文件名 -> Ctrl+A -> 剪贴板 Ctrl+V
        [System.Windows.Forms.SendKeys]::SendWait($altN)
        Start-Sleep -Milliseconds 220
        $clipSet = Set-ClipboardTextWithRetry $TargetPath
        if (-not $clipSet) { throw '剪贴板写入失败（被其它程序占用）' }
        [System.Windows.Forms.SendKeys]::SendWait('^a')
        Start-Sleep -Milliseconds 90
        [System.Windows.Forms.SendKeys]::SendWait('^v')
        Start-Sleep -Milliseconds 350
        $editsNow = @(Get-FileDialogEdits $dlgHwnd)
        $editAfter = @($editsNow | ForEach-Object { [ordered]@{ hwnd = ('0x' + $_.Hwnd.ToInt64().ToString('X')); id = $_.Id; parentId = $_.ParentId; rect = @($_.Left, $_.Top, $_.Width, $_.Height); text = $_.Text } })
        $matched = @($editsNow | Where-Object { $_.Text -eq $TargetPath }) | Select-Object -First 1
        if ($matched) { $chosen = $matched; $matchedText = $matched.Text; $methodUsed = 'SendKeys.SendWait: Alt+N -> Ctrl+A -> Clipboard.SetText -> Ctrl+V' }
        else {
            # 回退：真实鼠标点到文件名编辑框中心，再 Ctrl+A / Ctrl+V
            $cand = @($editsNow) | Select-Object -First 1
            if ($cand) {
                $cx = [int]($cand.Left + $cand.Width / 2); $cy = [int]($cand.Top + $cand.Height / 2)
                [void][UrNative]::SetCursorPos($cx, $cy)
                Start-Sleep -Milliseconds 80
                [UrNative]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
                [UrNative]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
                Start-Sleep -Milliseconds 180
                [System.Windows.Forms.SendKeys]::SendWait('^a')
                Start-Sleep -Milliseconds 80
                [System.Windows.Forms.SendKeys]::SendWait('^v')
                Start-Sleep -Milliseconds 350
                $fallbackMouseUsed = $true
                $editsNow2 = @(Get-FileDialogEdits $dlgHwnd)
                $editAfter = @($editsNow2 | ForEach-Object { [ordered]@{ hwnd = ('0x' + $_.Hwnd.ToInt64().ToString('X')); id = $_.Id; parentId = $_.ParentId; rect = @($_.Left, $_.Top, $_.Width, $_.Height); text = $_.Text } })
                $matched = @($editsNow2 | Where-Object { $_.Text -eq $TargetPath }) | Select-Object -First 1
                if ($matched) { $chosen = $matched; $matchedText = $matched.Text; $methodUsed = 'Fallback real mouse click filename Edit -> Ctrl+A -> Ctrl+V' }
            }
        }
        if ($matchedText -eq $TargetPath) {
            [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
            $enterDispatched = $true
            $closed = Wait-Until { -not [UrNative]::IsWindowVisible($dlgHwnd) } 10 120
            if (-not $closed) {
                # 若 Enter 没有触发默认按钮，尝试真实鼠标单击已识别的「保存/打开」按钮一次
                if ($btn) {
                    $bx = [int]$btn.rect[0] + [int]($btn.rect[2] / 2); $by = [int]$btn.rect[1] + [int]($btn.rect[3] / 2)
                    [void][UrNative]::SetCursorPos($bx, $by)
                    Start-Sleep -Milliseconds 80
                    [UrNative]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero); [UrNative]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
                    $closed = Wait-Until { -not [UrNative]::IsWindowVisible($dlgHwnd) } 4 120
                    if ($closed) { $methodUsed += ' -> real mouse click ' + $btnName }
                }
            }
        }
    } catch {
        Note ("  ! 文件对话框键盘粘贴异常[$Label]：" + $_.Exception.Message)
        $methodUsed += ' EXCEPTION=' + $_.Exception.Message
    } finally {
        $clipRestored = Restore-ClipboardTextSnapshot $clip
    }
    $result = [ordered]@{
        label = $Label; at = (Get-Date).ToString('o'); title = $title; path = $TargetPath
        foregroundBefore = ('0x' + $fgBefore.ToInt64().ToString('X')); foregroundAfter = ('0x' + $fgAfter.ToInt64().ToString('X')); dialogHwnd = ('0x' + $dlgHwnd.ToInt64().ToString('X'))
        altNKey = $altN; method = $methodUsed; mouseFallbackUsed = $fallbackMouseUsed; pasteReadbackMatched = ($matchedText -eq $TargetPath)
        editReadback = $matchedText; editsAfterPaste = $editAfter; enterDispatched = $enterDispatched; closed = $closed; finalAttribute = $(if ($chosen) { ('id=' + $chosen.Id + ';parentId=' + $chosen.ParentId + ';w=' + $chosen.Width) } else { '' })
        buttonName = $btnName; clipboardHadText = [bool]$clip.HadText; clipboardOriginalLength = $(if ($clip.HadText) { ([string]$clip.Text).Length } else { 0 }); clipboardRestored = $clipRestored
    }
    [void](Save-Ev ("{0}.file-dialog.result.json" -f $Label) $result)
    Note ("文件对话框[$Label] 标题=«$title» 方法=$methodUsed；回读匹配=$($matchedText -eq $TargetPath)；Enter派发=$enterDispatched；已关闭=$closed；剪贴板恢复=$clipRestored")
    return [pscustomobject]@{
        Ok = [bool](($matchedText -eq $TargetPath) -and $closed); Title = $title
        EditName = $(if ($matchedText) { $matchedText } else { '' }); EditAid = $(if ($chosen) { [string]$chosen.Id } else { '' })
        ButtonName = $btnName; SetMethod = $methodUsed; ClickMethod = $(if ($enterDispatched) { 'SendKeys.SendWait:{ENTER}' } else { '' })
        Reason = $(if ($matchedText -ne $TargetPath) { 'paste-not-accepted' } elseif (-not $closed) { 'dialog-not-closed' } else { '' })
        ForegroundAfter = ('0x' + $fgAfter.ToInt64().ToString('X')); ClipRestored = $clipRestored
    }
}

# ---------------- 应用生命周期（只操作自己启动的 pid） ----------------
function Start-App([string]$Tag) {
    if (-not (Test-Path -LiteralPath $script:Exe)) { throw "找不到 Debug exe：$script:Exe" }
    Note "[$Tag] 启动 $script:Exe（GTBOX_DATA_DIR=$script:DataDir，GTBOX_NEWFRONT_PAGE=1）"
    $env:GTBOX_DATA_DIR = $script:DataDir
    $env:GTBOX_NEWFRONT_PAGE = '1'
    $script:Proc = Start-Process -FilePath $script:Exe -WorkingDirectory $script:AppDir -PassThru
    Remove-Item Env:\GTBOX_DATA_DIR -ErrorAction SilentlyContinue
    Remove-Item Env:\GTBOX_NEWFRONT_PAGE -ErrorAction SilentlyContinue
    $script:AppPid = [int]$script:Proc.Id
    $script:MainWin = $null
    $found = Wait-Until {
        foreach ($w in @(Get-TopWindows $script:AppPid)) {
            try { if ($null -ne (Find-UiButton $w '写回游戏文件')) { $script:MainWin = $w; return $true } } catch { }
        }
        return $false
    } 50 250
    if (-not $found) {
        $wl = Save-WindowList ($Tag + '-startup-failed') $script:AppPid
        throw ("[$Tag] 主窗口未在 50 秒内出现；顶层窗口=" + (($wl | Where-Object { $_.visible } | ForEach-Object { '[' + $_.title + '|' + $_.cls + ']' }) -join ' '))
    }
    $script:MainHwnd = [IntPtr]$script:MainWin.Current.NativeWindowHandle
    [void][UrNative]::SetForegroundWindow($script:MainHwnd)
    Note "[$Tag] 主窗口就绪 pid=$($script:AppPid) title=«$($script:MainWin.Current.Name)» hwnd=0x$($script:MainHwnd.ToInt64().ToString('X'))"
    $loaded = Wait-Until {
        $b = Find-UiButton $script:MainWin '导出翻译记忆术语资产包'
        $p = Find-UiButton $script:MainWin '导出可分享汉化补丁包'
        return ($null -ne $b -and $b.Current.IsEnabled -and $null -ne $p -and $p.Current.IsEnabled)
    } 35 250
    return $loaded
}
function Stop-App([string]$Tag) {
    try {
        if ($script:Proc -and -not $script:Proc.HasExited) {
            try { Clear-StrayDialogs } catch { }
            $script:Proc.CloseMainWindow() | Out-Null
            $exited = $script:Proc.WaitForExit(6000)
            if (-not $exited) {
                Note "[$Tag] CloseMainWindow 后 6s 未退出，Stop-Process 仅 pid=$($script:AppPid)"
                Stop-Process -Id $script:AppPid -Force -ErrorAction SilentlyContinue
                Start-Sleep -Milliseconds 600
            } else { Note "[$Tag] 已通过关闭主窗口正常退出 pid=$($script:AppPid)" }
        }
    } catch { Note "[$Tag] 停止应用异常：$($_.Exception.Message)" }
    $script:Proc = $null; $script:MainWin = $null; $script:MainHwnd = [IntPtr]::Zero
}

# ---------------- r2：任务状态、假服务与辅助断言 ----------------
function Get-TaskStatusText {
    try {
        $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, '翻译任务状态')
        $el = $script:MainWin.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
        if ($null -eq $el) { return '' }
        # 该 TextBlock 的 AutomationProperties.Name 固定为“翻译任务状态”（便于定位），
        # 动态绑定文本由 WPF 暴露在 HelpText（ToolTip 同源）中；不带 Name 的普通 TextBlock 才直接用 Name。
        try { $help = [string]$el.Current.HelpText; if (-not [string]::IsNullOrWhiteSpace($help)) { return $help.Trim() } } catch { }
        try {
            $tp = $el.GetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern)
            $txt = $tp.DocumentRange.GetText(-1)
            if ($null -ne $txt) { return ([string]$txt).Trim() }
        } catch { }
        try { return ([string]$el.Current.Name).Trim() } catch { return '' }
    } catch { return '' }
}
function Test-UiButtonEnabled([string]$Name) {
    try { $b = Find-UiButton $script:MainWin $Name; if ($null -eq $b) { return $false }; return [bool]$b.Current.IsEnabled } catch { return $false }
}
function Get-TmCheckState($Snap) {
    $c = @($Snap.checks | Where-Object { $_.name -match '启用翻译记忆' }) | Select-Object -First 1
    return $c
}
function Get-ScriptFileSha([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }

# ---------------- 本地假慢 OpenAI 服务 ----------------
function Start-FakeOpenAi {
    $listener = New-Object Net.Sockets.TcpListener([Net.IPAddress]::Loopback, 0)
    $listener.Start()
    $port = ([Net.IPEndPoint]$listener.LocalEndpoint).Port
    $listener.Stop()
    $script:FakeExe = Join-Path $script:RepoRoot 'tools\ui-realclick-regression\r2\bin\fake-openai\FakeOpenAi.exe'
    if (-not (Test-Path -LiteralPath $script:FakeExe)) { throw "找不到假服务：$script:FakeExe（请先构建 fake-openai）" }
    $script:FakeLog = Join-Path $script:EvidenceDir 'fake-openai.events.jsonl'
    $ready = Join-Path $script:EvidenceDir 'fake-openai.ready.txt'
    $script:FakeReady = $ready
    if (Test-Path -LiteralPath $script:FakeLog) { Remove-Item -LiteralPath $script:FakeLog -Force }
    if (Test-Path -LiteralPath $ready) { Remove-Item -LiteralPath $ready -Force }
    $script:FakeProc = Start-Process -FilePath $script:FakeExe -ArgumentList @('--port', [string]$port, '--delay', '950', '--log', $script:FakeLog, '--ready', $ready) -WindowStyle Hidden -PassThru
    $up = Wait-Until { (Test-Path -LiteralPath $script:FakeReady) -and ((Get-Content -LiteralPath $script:FakeReady -Raw).Trim() -eq [string]$port) } 8 100
    if (-not $up) { throw "假服务未就绪 pid=$($script:FakeProc.Id) port=$port" }
    Note "假慢 OpenAI 服务已就绪：http://127.0.0.1:$port/v1（延迟 950ms，pid=$($script:FakeProc.Id)）"
    return $port
}
function Stop-FakeOpenAi {
    if ($script:FakeProc) {
        try {
            if (-not $script:FakeProc.HasExited) {
                Stop-Process -Id $script:FakeProc.Id -Force -ErrorAction SilentlyContinue
                [void]$script:FakeProc.WaitForExit(3000)
                Note "已停止本任务启动的假服务 pid=$($script:FakeProc.Id)"
            }
        } catch { Note ("停止假服务异常：" + $_.Exception.Message) }
        $script:FakeProc = $null
    }
}
function Read-FakeEvents {
    if (-not $script:FakeLog -or -not (Test-Path -LiteralPath $script:FakeLog)) { return @() }
    $txt = ''
    try { $txt = Read-SharedText $script:FakeLog } catch { return @() }
    $out = @()
    foreach ($line in @($txt -split "`n")) {
        $s = $line.Trim()
        if (-not $s) { continue }
        try { $out += ($s | ConvertFrom-Json) } catch { }
    }
    return $out
}
function Get-FakeStats {
    $events = @(Read-FakeEvents)
    $req = @($events | Where-Object { $_.type -eq 'request' })
    $resp = @($events | Where-Object { $_.type -eq 'response' })
    $err = @($events | Where-Object { $_.type -eq 'error' })
    $active = 0; $maxActive = 0
    foreach ($e in $events) {
        if ($e.type -eq 'request') { $active++; if ($active -gt $maxActive) { $maxActive = $active } }
        elseif ($e.type -eq 'response' -or $e.type -eq 'error') { if ($active -gt 0) { $active-- } }
    }
    return [pscustomobject]@{ Events = $events; Requests = $req; Responses = $resp; Errors = $err; RequestCount = $req.Count; ResponseCount = $resp.Count; ErrorCount = $err.Count; Active = $active; MaxActive = $maxActive }
}

# ===================== 0) 隔离环境与发送方项目 =====================
$script:FailExpectedPath = 'E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-realclick-r2'
if (-not ($script:AuditRoot.Equals($script:FailExpectedPath, [StringComparison]::OrdinalIgnoreCase))) { throw "拒绝在非 r2 审计根下清理/操作：$($script:AuditRoot)" }
$script:FakeProc = $null; $script:FakeLog = ''
Note "===== r2 准备：Exe=$($script:Exe) Stamp=$Stamp ====="
if (-not (Test-Path -LiteralPath $script:Exe)) { throw "找不到被测可执行文件：$($script:Exe)" }
$exeMeta = Get-Item -LiteralPath $script:Exe
$exeVer = $exeMeta.VersionInfo
Note "被测程序版本：FileVersion=$($exeVer.FileVersion) ProductVersion=$($exeVer.ProductVersion) mtime=$($exeMeta.LastWriteTime.ToString('o')) sha256=$(Get-ScriptFileSha $script:Exe)"
if ($exeVer.FileVersion -ne '1.87.2.0') { throw "被测 exe 不是 1.87.2：$($exeVer.FileVersion)" }
try {
    foreach ($p in @($script:DataDir, (Join-Path $script:AuditRoot 'games'), $script:OutDir)) {
        $full = [IO.Path]::GetFullPath($p)
        if (-not $full.StartsWith($script:AuditRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "隔离路径校验失败：$full" }
        if (Test-Path -LiteralPath $full) { Remove-Item -LiteralPath $full -Recurse -Force }
    }
    [void](New-Item -ItemType Directory -Path $script:GameDir -Force)
    [void](New-Item -ItemType Directory -Path $script:OutDir -Force)
    foreach ($sub in @('projects', 'backups', 'logs', 'tmp', 'covers')) { [void](New-Item -ItemType Directory -Path (Join-Path $script:DataDir $sub) -Force) }
    $fixture = Join-Path $script:RepoRoot 'tests\fixtures\DemoMv'
    if (-not (Test-Path -LiteralPath (Join-Path $fixture 'www\data\Map001.json'))) { throw "找不到 DemoMv 夹具：$fixture" }
    Copy-Item -Path (Join-Path $fixture '*') -Destination $script:GameDir -Recurse -Force
} catch {
    Write-Host ("[FATAL] 隔离准备失败：" + $_.Exception.Message)
    Flush-Results
    throw
}
$hashInitial = Get-DirHashes $script:GameDir
[void](Save-Ev '00-initial-game-hashes.json' $hashInitial)
Note ("DemoMv 仓库外副本：$($script:GameDir)；文件数=$($hashInitial.Keys.Count)")

$nowMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
$segA1 = [ordered]@{ Id = 'ur-1'; File = 'www/data/Map001.json'; Locator = 'ui-realclick-r2/line-1'; Original = '旅の人、ようこそ。'; Translated = '旅行者，欢迎。'; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' }
$segA2 = [ordered]@{ Id = 'ur-2'; File = 'www/data/Map002.json'; Locator = 'ui-realclick-r2/line-2'; Original = 'よくぞここまで来たな、勇者よ。'; Translated = '竟能来到这里啊，勇者。'; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' }
$segA3 = [ordered]@{ Id = 'ur-3'; File = 'www/data/Map002.json'; Locator = 'ui-realclick-r2/line-3'; Original = '我が名は闇の王。'; Translated = '吾乃暗黑之王。'; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' }
function New-ProjectJson($segments) {
    return [ordered]@{ LastPatchBackupId = $null; GameId = $script:GameId; GameTitle = $script:GameTitle; EngineId = 'mv'; SourceLang = 'ja'; TargetLang = 'zh-CN'; ProviderId = 'echo'; CreatedAt = $nowMs; UpdatedAt = $nowMs; Revision = 0; Segments = @($segments) }
}
Write-TextFile $script:ProjectPath (((New-ProjectJson @($segA1, $segA2, $segA3)) | ConvertTo-Json -Depth 14) + "`n")
function New-GlossaryEntry([string]$source, [string]$target, [bool]$locked, [string]$note) {
    return [ordered]@{ Source = $source; Target = $target; CaseSensitive = $false; Enabled = $true; GameId = ''; History = @(); Hits = 0; LastHitAt = 0; Aliases = ''; Category = ''; Note = $note; Locked = $locked; Origin = 'ui-realclick-regression-r2' }
}
$glossA = @(
    (New-GlossaryEntry '勇者' '勇士' $true '锁定术语：导入不得覆盖'),
    (New-GlossaryEntry '旅人' '旅行者' $false '应由资产包新增'),
    (New-GlossaryEntry '魔王' '魔王大人' $false '应由资产包新增')
)
Write-TextFile $script:GlossaryPath (($glossA | ConvertTo-Json -Depth 10) + "`n")
$tmSeed = [ordered]@{ Version = 1; Enabled = $true; UpdatedAt = $nowMs; Entries = @([ordered]@{ Original = 'おはよう'; Translated = '早上好'; SourceLang = 'ja'; TargetLang = 'zh-CN'; GameId = $script:GameId; GameTitle = $script:GameTitle; Engine = 'mv'; CreatedAt = $nowMs }) }
Write-TextFile $script:TmPath (($tmSeed | ConvertTo-Json -Depth 10) + "`n")

$settings = (Read-SharedText $SettingsTemplate) | ConvertFrom-Json
$settings.UpdateAutoCheck = $false; $settings.UpdateFeedUrl = ''; $settings.AutoCoverOnLaunch = $false; $settings.AutoScanGlossary = $false
$settings.LastGameId = $script:GameId; $settings.ProviderId = 'echo'; $settings.SourceLang = 'ja'; $settings.TargetLang = 'zh-CN'
$settings.UseGlossary = $false; $settings.CacheEnabled = $false; $settings.ContextScope = 'file'
$settings.WindowWidth = 1500; $settings.WindowHeight = 980
$settings | Add-Member -NotePropertyName BackupKeepCount -NotePropertyValue 20 -Force
$settings | Add-Member -NotePropertyName FallbackProviderIds -NotePropertyValue @() -Force
$settings | Add-Member -NotePropertyName FallbackAllowPaidProviders -NotePropertyValue $false -Force
$lib = @([ordered]@{
    Id = $script:GameId; ExePath = (Join-Path $script:GameDir 'Game.exe'); RootDir = $script:GameDir
    EngineId = 'mv'; EngineName = 'RPG Maker MV'; Title = $script:GameTitle; TitleTranslated = ''
    CoverPath = ''; AddedAt = $nowMs; LastLaunchAt = 0; Notes = 'ui-realclick-r2 isolated copy'; Favorite = $false; RunInJapanese = $false; TagIds = @()
})
function Write-MainSettings($s) { Write-TextFile (Join-Path $script:DataDir 'settings.json') (($s | ConvertTo-Json -Depth 12) + "`n") }
Write-MainSettings $settings
Write-TextFile (Join-Path $script:DataDir 'library.json') ((ConvertTo-Json -InputObject $lib -Depth 8) + "`n")
foreach ($f in @('translation-cache.json', 'queue.json', 'queue-history.json')) {
    $fp = Join-Path $script:DataDir $f
    if (Test-Path -LiteralPath $fp) { Remove-Item -LiteralPath $fp -Force }
}

# ===================== 1) 会话 1：真实 UI 导出资产包与汉化补丁 =====================
try {
    Note '===== 会话 1：发送方（3 条已译；术语 3 条；人工 TM 1+3 条）====='
    $loaded1 = Start-App 's1'
    Start-Sleep -Milliseconds 600
    $snapS1 = Save-Ui 's1-loaded'
    Save-Screenshot 's1-loaded'
    $versionTextOk = @($snapS1.texts | Where-Object { $_ -eq 'v1.87.2' }).Count -gt 0
    Check 'UI-01' '1.87.2 可执行文件真实启动并进入主界面，隔离项目加载、导出按钮可用' ($loaded1 -and $versionTextOk) ("pid=$($script:AppPid)；exe=$($script:Exe)；FileVersion=$($exeVer.FileVersion)；界面版本文本v1.87.2=$versionTextOk")

    Clear-StrayDialogs
    $btnAssetExport = Find-UiButton $script:MainWin '导出翻译记忆术语资产包'
    Check 'ASSET-EXPORT-01' 'UIA 找到并点击「导出资产包…」' ($null -ne $btnAssetExport -and (Invoke-UiButton $script:MainWin '导出翻译记忆术语资产包')) ("buttonName=«" + $(if ($btnAssetExport) { [string]$btnAssetExport.Current.Name } else { '' }) + "»")
    $fdAssetSave = Complete-FileDialog 'asset-export-save' $script:AssetPackPath '导出|资产包|保存' 18
    Check 'ASSET-EXPORT-02' '原生 SaveFileDialog 中 Alt+N/Ctrl+A/Ctrl+V 粘贴审计绝对路径，回读一致并由 Enter 关闭' $fdAssetSave.Ok ("title=«$($fdAssetSave.Title)» method=«$($fdAssetSave.SetMethod)» editAid=$($fdAssetSave.EditAid) button=«$($fdAssetSave.ButtonName)» foregroundAfter=$($fdAssetSave.ForegroundAfter) clipRestored=$($fdAssetSave.ClipRestored)")
    $dAssetExport = Wait-Dialog $script:AppPid '已导出翻译记忆\+术语资产包|导出资产包失败' 18
    $assetExportMsgOk = $false
    if ($dAssetExport) {
        [void](Save-DialogEvidence 'asset-export-info' $dAssetExport)
        $assetExportMsgOk = ($dAssetExport.Message -match '已导出翻译记忆\+术语资产包') -and ($dAssetExport.Message -match '术语 3 条') -and ($dAssetExport.Message -match '翻译记忆 4 条') -and ($dAssetExport.Message -match '不包含 API Key') -and ($dAssetExport.Message.Contains($script:AssetPackPath))
        Check 'ASSET-EXPORT-03' '导出完成 Info：术语 3、翻译记忆 4，显示的导出路径与指定审计 out 绝对路径完全一致' $assetExportMsgOk (($dAssetExport.Message -replace "`r?`n", ' / '))
        $closedInfo = Invoke-DialogButton $dAssetExport 'Ok'
        Check 'ASSET-EXPORT-04' '点击 Info 框「知道了」关闭' $closedInfo ("okName=«$($dAssetExport.OkName)»")
        [void](Wait-Until { @(Get-Dialogs $script:AppPid).Count -eq 0 } 8 150)
    } else { Check 'ASSET-EXPORT-03' '导出完成 Info 框弹出' $false '未等到 Info 框' }
    $fileExists = Test-Path -LiteralPath $script:AssetPackPath
    $assetSize = if ($fileExists) { (Get-Item -LiteralPath $script:AssetPackPath).Length } else { 0 }
    Check 'ASSET-EXPORT-05' '审计 out 指定路径真实存在 .gtbpack 且大小 > 0' ($fileExists -and $assetSize -gt 0) ("path=$($script:AssetPackPath)；size=$assetSize；bytes")
    if ($fileExists) {
        $zip = [IO.Compression.ZipFile]::OpenRead($script:AssetPackPath)
        try {
            $names = @($zip.Entries | ForEach-Object { $_.FullName })
            $entryBytes = @{}
            foreach ($en in $zip.Entries) {
                $ms = New-Object IO.MemoryStream; $st = $en.Open(); $st.CopyTo($ms); $st.Close(); $entryBytes[$en.FullName] = $ms.ToArray(); $ms.Dispose()
            }
            $manifest = ([Text.Encoding]::UTF8.GetString($entryBytes['manifest.json'])) | ConvertFrom-Json
            $gloss = @(([Text.Encoding]::UTF8.GetString($entryBytes['glossary.json'])) | ConvertFrom-Json)
            $gloss = @($gloss | ForEach-Object { $_ })
            $tmLines = @(([Text.Encoding]::UTF8.GetString($entryBytes['tm.jsonl'])) -split "`n" | Where-Object { $_.Trim() } | ForEach-Object { $_ | ConvertFrom-Json })
            $filesOk = $true; $fileCheck = @()
            foreach ($fr in @($manifest.Files)) {
                if (-not $entryBytes.ContainsKey([string]$fr.Path)) { $filesOk = $false; continue }
                $b = $entryBytes[[string]$fr.Path]; $sha = Get-BytesSha256 $b
                $ok = ($b.Length -eq [int64]$fr.Size) -and ($sha -eq ([string]$fr.Sha256).ToLowerInvariant())
                if (-not $ok) { $filesOk = $false }
                $fileCheck += [ordered]@{ path = $fr.Path; size = $b.Length; declaredSize = $fr.Size; sha256 = $sha; declaredSha256 = $fr.Sha256; ok = $ok }
            }
            $allText = [Text.Encoding]::UTF8.GetString($entryBytes['manifest.json']) + [Text.Encoding]::UTF8.GetString($entryBytes['glossary.json']) + [Text.Encoding]::UTF8.GetString($entryBytes['tm.jsonl'])
            $noSecrets = ($allText -notmatch '[A-Za-z]:\\') -and ($allText -notmatch 'gtbox-audit') -and ($allText -notmatch 'api[_-]?key\s*[":=]') -and ($allText -notmatch 'sk-[A-Za-z0-9]')
            $tmOriginals = @($tmLines | ForEach-Object { $_.Original })
            $tmHasAll = ($tmOriginals -contains '旅の人、ようこそ。') -and ($tmOriginals -contains 'よくぞここまで来たな、勇者よ。') -and ($tmOriginals -contains '我が名は闇の王。') -and ($tmOriginals -contains 'おはよう')
            $glossSources = @($gloss | ForEach-Object { $_.Source })
            [void](Save-Ev '01-asset-pack-validation.json' ([ordered]@{ path = $script:AssetPackPath; size = $assetSize; sha256 = (Get-ScriptFileSha $script:AssetPackPath); names = $names; manifest = $manifest; fileChecks = $fileCheck; glossaryCount = $gloss.Count; glossarySources = $glossSources; tmCount = $tmLines.Count; tmOriginals = $tmOriginals; filesOk = $filesOk; noSecrets = $noSecrets }))
            Check 'ASSET-PACK-01' '.gtbpack 是合法 zip：仅 manifest.json / glossary.json / tm.jsonl' ((($names | Sort-Object) -join ',') -eq 'glossary.json,manifest.json,tm.jsonl') ("entries=" + ($names -join ','))
            Check 'ASSET-PACK-02' 'manifest 自洽：gtbox-asset-pack v1，计数 3/4，Files 大小+SHA-256 匹配' (([string]$manifest.format -eq 'gtbox-asset-pack') -and ([int]$manifest.glossaryCount -eq 3) -and ([int]$manifest.tmCount -eq 4) -and $filesOk) ("format=$($manifest.format) version=$($manifest.formatVersion) glossary=$($manifest.glossaryCount) tm=$($manifest.tmCount) filesOk=$filesOk")
            Check 'ASSET-PACK-03' 'glossary.json 3 条：勇者/旅人/魔王' (($gloss.Count -eq 3) -and ($glossSources -contains '勇者') -and ($glossSources -contains '旅人') -and ($glossSources -contains '魔王')) ("sources=" + ($glossSources -join ','))
            Check 'ASSET-PACK-04' 'tm.jsonl 4 条：3 条项目译文 + おはよう→早上好' (($tmLines.Count -eq 4) -and $tmHasAll) ("originals=" + ($tmOriginals -join ' | '))
            Check 'ASSET-PACK-05' '资产包内无绝对路径/API Key 等敏感内容' $noSecrets
        } finally { $zip.Dispose() }
    }

    Clear-StrayDialogs
    $btnPatchExport = Find-UiButton $script:MainWin '导出可分享汉化补丁包'
    Check 'PATCH-EXPORT-01' 'UIA 找到并点击「导出汉化补丁…」' ($null -ne $btnPatchExport -and (Invoke-UiButton $script:MainWin '导出可分享汉化补丁包'))
    $fdPatchSave = Complete-FileDialog 'patch-export-save' $script:PatchPath '导出|补丁|保存' 18
    Check 'PATCH-EXPORT-02' '原生 SaveFileDialog 真实键盘粘贴补丁审计路径，回读一致并由 Enter 关闭' $fdPatchSave.Ok ("title=«$($fdPatchSave.Title)» method=«$($fdPatchSave.SetMethod)» editAid=$($fdPatchSave.EditAid) button=«$($fdPatchSave.ButtonName)» foregroundAfter=$($fdPatchSave.ForegroundAfter) clipRestored=$($fdPatchSave.ClipRestored)")
    $dPatchExport = Wait-Dialog $script:AppPid '已导出可分享汉化补丁包|导出汉化补丁包失败' 18
    if ($dPatchExport) {
        [void](Save-DialogEvidence 'patch-export-info' $dPatchExport)
        $patchExportMsgOk = ($dPatchExport.Message -match '已导出可分享汉化补丁包') -and ($dPatchExport.Message -match '含 3 条已译文本') -and ($dPatchExport.Message -match '不包含游戏资源') -and ($dPatchExport.Message -match '不会修改游戏文件') -and ($dPatchExport.Message.Contains($script:PatchPath))
        Check 'PATCH-EXPORT-03' '导出完成 Info：含 3 条已译文本，显示指定审计 out 绝对路径，声明不改游戏文件' $patchExportMsgOk (($dPatchExport.Message -replace "`r?`n", ' / '))
        $closedPatchInfo = Invoke-DialogButton $dPatchExport 'Ok'
        Check 'PATCH-EXPORT-04' '点击 Info 框「知道了」关闭' $closedPatchInfo ("okName=«$($dPatchExport.OkName)»")
        [void](Wait-Until { @(Get-Dialogs $script:AppPid).Count -eq 0 } 8 150)
    } else { Check 'PATCH-EXPORT-03' '导出完成 Info 框弹出' $false '未等到 Info 框' }
    $patchExists = Test-Path -LiteralPath $script:PatchPath
    $patchSize = if ($patchExists) { (Get-Item -LiteralPath $script:PatchPath).Length } else { 0 }
    Check 'PATCH-EXPORT-05' '审计 out 指定路径真实存在 .gtboxpatch 且大小 > 0' ($patchExists -and $patchSize -gt 0) ("path=$($script:PatchPath)；size=$patchSize；bytes")
    if ($patchExists) {
        $zip2 = [IO.Compression.ZipFile]::OpenRead($script:PatchPath)
        try {
            $names2 = @($zip2.Entries | ForEach-Object { $_.FullName }); $eb2 = @{}
            foreach ($en in $zip2.Entries) { $ms = New-Object IO.MemoryStream; $st = $en.Open(); $st.CopyTo($ms); $st.Close(); $eb2[$en.FullName] = $ms.ToArray(); $ms.Dispose() }
            $manifest2 = ([Text.Encoding]::UTF8.GetString($eb2['manifest.json'])) | ConvertFrom-Json
            $rows2 = @(([Text.Encoding]::UTF8.GetString($eb2['translations.jsonl'])) -split "`n" | Where-Object { $_.Trim() } | ForEach-Object { $_ | ConvertFrom-Json })
            $filesOk2 = $true; $fileCheck2 = @()
            foreach ($fr in @($manifest2.Files)) {
                $b = $eb2[[string]$fr.Path]; if ($null -eq $b) { $filesOk2 = $false; continue }
                $sha = Get-BytesSha256 $b; $ok = ($b.Length -eq [int64]$fr.Size) -and ($sha -eq ([string]$fr.Sha256).ToLowerInvariant()); if (-not $ok) { $filesOk2 = $false }
                $fileCheck2 += [ordered]@{ path = $fr.Path; size = $b.Length; declaredSize = $fr.Size; ok = $ok }
            }
            $text2 = [Text.Encoding]::UTF8.GetString($eb2['manifest.json']) + [Text.Encoding]::UTF8.GetString($eb2['translations.jsonl'])
            $noAbs2 = ($text2 -notmatch '[A-Za-z]:\\') -and ($text2 -notmatch 'gtbox-audit') -and ($text2 -notmatch 'api[_-]?key\s*[":=]') -and ($text2 -notmatch 'sk-[A-Za-z0-9]')
            $transVals = @($rows2 | ForEach-Object { $_.Translated })
            $rowsOk = ($rows2.Count -eq 3) -and ($transVals -contains '旅行者，欢迎。') -and ($transVals -contains '竟能来到这里啊，勇者。') -and ($transVals -contains '吾乃暗黑之王。')
            $whiteOk = (($names2 | Sort-Object) -join ',') -eq 'manifest.json,translations.jsonl'
            [void](Save-Ev '01-patch-pack-validation.json' ([ordered]@{ path = $script:PatchPath; size = $patchSize; sha256 = (Get-ScriptFileSha $script:PatchPath); names = $names2; manifest = $manifest2; fileChecks = $fileCheck2; rowCount = $rows2.Count; rows = $rows2; filesOk = $filesOk2; noAbs = $noAbs2 }))
            Check 'PATCH-PACK-01' '.gtboxpatch 是合法 zip 且严格白名单：仅 manifest.json + translations.jsonl' $whiteOk ("entries=" + ($names2 -join ','))
            Check 'PATCH-PACK-02' 'manifest 自洽：gtbox-patch，EntryCount=3，Files 大小+SHA-256 匹配' (([string]$manifest2.format -eq 'gtbox-patch') -and ([int]$manifest2.entryCount -eq 3) -and $filesOk2) ("format=$($manifest2.format) version=$($manifest2.formatVersion) entryCount=$($manifest2.entryCount) filesOk=$filesOk2")
            Check 'PATCH-PACK-03' 'translations.jsonl 3 条已译译文且原文/译文正确' $rowsOk ("translated=" + ($transVals -join ' | '))
            Check 'PATCH-PACK-04' '补丁包不含绝对路径/密钥/游戏资源条目' ($noAbs2 -and $names2.Count -eq 2) ("noAbs=$noAbs2")
        } finally { $zip2.Dispose() }
    }
    $hashAfterExport = Get-DirHashes $script:GameDir
    $gameUntouchedByExport = (($hashInitial.Keys | Sort-Object) -join ',') -eq (($hashAfterExport.Keys | Sort-Object) -join ',')
    if ($gameUntouchedByExport) { foreach ($k in $hashInitial.Keys) { if ($hashInitial[$k].sha256 -ne $hashAfterExport[$k].sha256) { $gameUntouchedByExport = $false } } }
    Note "导出后隔离游戏目录 SHA 未变=$gameUntouchedByExport"
} catch {
    Check 'S1-CRASH' '会话 1 执行异常' $false ($_.Exception.Message + ' @ ' + $_.ScriptStackTrace)
} finally {
    Stop-App 's1'
}
Flush-Results
# ===================== 2) 构造接收方隔离数据 =====================
Note '===== 改造接收方隔离数据：术语 2 条（1 锁定冲突 + 1 普通冲突），TM 为空，项目 3 条（2 空译 + 1 旧译）====='
$glossRecv = @(
    (New-GlossaryEntry '勇者' '旧本地译名' $true '锁定且冲突：导入必须保留'),
    (New-GlossaryEntry '史莱姆' '史莱姆旧译' $false '普通冲突：默认 skip 保留')
)
Write-TextFile $script:GlossaryPath (($glossRecv | ConvertTo-Json -Depth 10) + "`n")
foreach ($f in @($script:TmPath, ($script:TmPath + '.bak'), (Join-Path $script:DataDir 'translation-cache.json'))) { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force } }
[void](Save-Ev '02-receiver-glossary-before.json' $glossRecv)
$tmGone = -not (Test-Path -LiteralPath $script:TmPath)
$cacheGone = -not (Test-Path -LiteralPath (Join-Path $script:DataDir 'translation-cache.json'))
Note "接收方初始：translation-memory.json 不存在=$tmGone；translation-cache.json 不存在=$cacheGone"

$segR1 = [ordered]@{ Id = 'ur-1'; File = 'www/data/Map001.json'; Locator = 'ui-realclick-r2/line-1'; Original = '旅の人、ようこそ。'; Translated = ''; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' }
$segR2 = [ordered]@{ Id = 'ur-2'; File = 'www/data/Map002.json'; Locator = 'ui-realclick-r2/line-2'; Original = 'よくぞここまで来たな、勇者よ。'; Translated = '旧译保留值'; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' }
$segR3 = [ordered]@{ Id = 'ur-3'; File = 'www/data/Map002.json'; Locator = 'ui-realclick-r2/line-3'; Original = '我が名は闇の王。'; Translated = ''; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' }
$projRecv = New-ProjectJson @($segR1, $segR2, $segR3)
Write-TextFile $script:ProjectPath (($projRecv | ConvertTo-Json -Depth 14) + "`n")
[void](Save-Ev '02-project-receiver-before.json' $projRecv)
$hashBeforeImport = Get-DirHashes $script:GameDir
[void](Save-Ev '02-game-hashes-before-import.json' $hashBeforeImport)

# ===================== 3) 会话 2：真实 UI 导入资产包与汉化补丁 =====================
try {
    Note '===== 会话 2：接收方启动，真实 UI 导入 ====='
    $loaded2 = Start-App 's2'
    Start-Sleep -Milliseconds 600
    $snapS2 = Save-Ui 's2-loaded'
    Save-Screenshot 's2-loaded'
    $c2 = Get-TmCheckState $snapS2
    Check 'UI-02' '接收方隔离数据启动成功，项目初始 1/3、TM 0 条' ($loaded2 -and $null -ne $c2 -and ([string]$c2.helpText -match '已存 0 条')) ("pid=$($script:AppPid)；tmCheck=«$($c2.helpText)»；texts含1/3=" + (@($snapS2.texts | Where-Object { $_ -match '已译 1 / 3' }).Count -gt 0))

    # ---- 3a. 导入资产包 ----
    Clear-StrayDialogs
    $btnAssetImport = Find-UiButton $script:MainWin '导入翻译记忆术语资产包'
    Check 'ASSET-IMPORT-01' 'UIA 找到并点击「导入资产包…」' ($null -ne $btnAssetImport -and (Invoke-UiButton $script:MainWin '导入翻译记忆术语资产包'))
    $fdAssetOpen = Complete-FileDialog 'asset-import-open' $script:AssetPackPath '导入|资产包|打开|Open' 18
    Check 'ASSET-IMPORT-02' '原生 OpenFileDialog 中真实键盘粘贴资产包审计路径，回读一致并由 Enter 关闭' $fdAssetOpen.Ok ("title=«$($fdAssetOpen.Title)» method=«$($fdAssetOpen.SetMethod)» editAid=$($fdAssetOpen.EditAid) button=«$($fdAssetOpen.ButtonName)» foregroundAfter=$($fdAssetOpen.ForegroundAfter) clipRestored=$($fdAssetOpen.ClipRestored)")
    $dAssetConfirm = Wait-Dialog $script:AppPid '已通过完整性校验' 20
    if ($dAssetConfirm) {
        [void](Save-DialogEvidence 'asset-import-confirm' $dAssetConfirm)
        $assetConfirmOk = ($dAssetConfirm.Message -match '导入资产包') -and ($dAssetConfirm.Message -match '术语 3 条；翻译记忆 4 条') -and ($dAssetConfirm.Message -match '只新增、不覆盖') -and ($dAssetConfirm.Message -match '已锁定条目始终保护') -and ($dAssetConfirm.Message -match '绑定到当前选中游戏') -and ($dAssetConfirm.Message -match '不会调用翻译服务') -and ($dAssetConfirm.Message -match '确认导入吗') -and ($dAssetConfirm.CancelName -eq '取消') -and ($dAssetConfirm.OkName -eq '确定')
        Check 'ASSET-IMPORT-03' '真实导入预检框「导入资产包」：完整性通过、术语 3/TM 4、只新增不覆盖/锁定保护/绑定当前游戏/不调用服务' $assetConfirmOk ("title=«$($dAssetConfirm.Title)» ok=«$($dAssetConfirm.OkName)» cancel=«$($dAssetConfirm.CancelName)»")
        $clickedAssetOk = Invoke-DialogButton $dAssetConfirm 'Ok'
        Check 'ASSET-IMPORT-04' '真实点击预检框「确定」执行导入' $clickedAssetOk
        $dAssetImport = Wait-Dialog $script:AppPid '已导入资产包|导入资产包失败' 20
        if ($dAssetImport) {
            [void](Save-DialogEvidence 'asset-import-info' $dAssetImport)
            $assetImportMsgOk = ($dAssetImport.Message -match '已导入资产包：') -and ($dAssetImport.Message -match '术语 新增 2') -and ($dAssetImport.Message -match '跳过冲突 1') -and ($dAssetImport.Message -match '锁定跳过 0') -and ($dAssetImport.Message -match '翻译记忆 新增 4')
            Check 'ASSET-IMPORT-05' '导入完成 Info：术语新增 2、跳过冲突 1（含锁定冲突，默认 skip 先判冲突）、翻译记忆新增 4' $assetImportMsgOk (($dAssetImport.Message -replace "`r?`n", ' / '))
            $closed = Invoke-DialogButton $dAssetImport 'Ok'
            Check 'ASSET-IMPORT-06' '点击 Info 框「知道了」关闭' $closed ("okName=«$($dAssetImport.OkName)»")
            [void](Wait-Until { @(Get-Dialogs $script:AppPid).Count -eq 0 } 8 150)
        } else { Check 'ASSET-IMPORT-05' '导入完成 Info 框弹出' $false '未等到 Info 框' }
    } else { Check 'ASSET-IMPORT-03' '资产包导入预检确认框弹出' $false '未等到确认框' }

    $gAfter = @(Read-JsonFile $script:GlossaryPath)
    $gByName = @{}; foreach ($g in $gAfter) { $gByName[[string]$g.Source] = $g }
    [void](Save-Ev '03-after-asset-import-glossary.json' $gAfter)
    $tmAfter = Read-JsonFile $script:TmPath
    [void](Save-Ev '03-after-asset-import-tm.json' $tmAfter)
    $tmEntries = @(); if ($tmAfter -and $tmAfter.Entries) { $tmEntries = @($tmAfter.Entries) }
    $tmOriginalsAfter = @($tmEntries | ForEach-Object { [string]$_.Original })
    $gOk = ($gAfter.Count -eq 4) -and $gByName.ContainsKey('勇者') -and ([string]$gByName['勇者'].Target -eq '旧本地译名') -and ([bool]$gByName['勇者'].Locked -eq $true) -and $gByName.ContainsKey('史莱姆') -and ([string]$gByName['史莱姆'].Target -eq '史莱姆旧译') -and $gByName.ContainsKey('旅人') -and ([string]$gByName['旅人'].Target -eq '旅行者') -and $gByName.ContainsKey('魔王') -and ([string]$gByName['魔王'].Target -eq '魔王大人')
    Check 'ASSET-DATA-01' 'glossary.json 落盘：新增 旅人→旅行者、魔王→魔王大人；锁定冲突 勇者→旧本地译名 与普通冲突 史莱姆→史莱姆旧译 均保留' $gOk ("disk=" + (($gAfter | ForEach-Object { "$($_.Source)→$($_.Target)(locked=$($_.Locked))" }) -join '、'))
    $tmOk = ($tmEntries.Count -eq 4) -and ($tmOriginalsAfter -contains '旅の人、ようこそ。') -and ($tmOriginalsAfter -contains 'よくぞここまで来たな、勇者よ。') -and ($tmOriginalsAfter -contains '我が名は闇の王。') -and ($tmOriginalsAfter -contains 'おはよう')
    $tmGameOk = $true; foreach ($e in $tmEntries) { if ([string]$e.GameId -ne $script:GameId) { $tmGameOk = $false } }
    Check 'ASSET-DATA-02' 'translation-memory.json 落盘：4 条人工 TM（含 おはよう→早上好 与 3 条项目译文），全部绑定当前游戏 ur-demo-mv' ($tmOk -and $tmGameOk -and $tmGone) ("count=$($tmEntries.Count)；gameIds=" + ((@($tmEntries | ForEach-Object { [string]$_.GameId }) | Select-Object -Unique) -join ',') + "；originals=" + ($tmOriginalsAfter -join ' | '))
    $cachePath = Join-Path $script:DataDir 'translation-cache.json'
    $cacheExistsAfter = Test-Path -LiteralPath $cachePath
    Check 'ASSET-DATA-03' '资产包导入未写入 translation-cache.json（独立人工 TM，不碰机翻缓存）' ((-not $cacheExistsAfter) -and $cacheGone) ("path=$cachePath；exists=$cacheExistsAfter")
    $snapAfterAsset = Save-Ui 's2-after-asset-import'
    Save-Screenshot 's2-after-asset-import'
    $cAfterAsset = Get-TmCheckState $snapAfterAsset
    Check 'ASSET-UI-01' '导入后 UI 翻译记忆开关刷新为开/已存 4 条' ($null -ne $cAfterAsset -and ([bool]$cAfterAsset.toggle -eq $true) -and ([string]$cAfterAsset.helpText -match '开 · 已存 4 条')) ("helpText=«$($cAfterAsset.helpText)»；toggle=$($cAfterAsset.toggle)")

    # ---- 3b. 导入汉化补丁包 ----
    Clear-StrayDialogs
    $btnPatchImport = Find-UiButton $script:MainWin '导入可分享汉化补丁包'
    Check 'PATCH-IMPORT-01' 'UIA 找到并点击「导入汉化补丁…」' ($null -ne $btnPatchImport -and (Invoke-UiButton $script:MainWin '导入可分享汉化补丁包'))
    $fdPatchOpen = Complete-FileDialog 'patch-import-open' $script:PatchPath '导入|补丁|打开|Open' 18
    Check 'PATCH-IMPORT-02' '原生 OpenFileDialog 中真实键盘粘贴补丁审计路径，回读一致并由 Enter 关闭' $fdPatchOpen.Ok ("title=«$($fdPatchOpen.Title)» method=«$($fdPatchOpen.SetMethod)» editAid=$($fdPatchOpen.EditAid) button=«$($fdPatchOpen.ButtonName)» foregroundAfter=$($fdPatchOpen.ForegroundAfter) clipRestored=$($fdPatchOpen.ClipRestored)")
    $dPatchConfirm = Wait-Dialog $script:AppPid '补丁包已通过完整性校验' 20
    if ($dPatchConfirm) {
        [void](Save-DialogEvidence 'patch-import-confirm' $dPatchConfirm)
        $patchConfirmOk = ($dPatchConfirm.Message -match '导入汉化补丁包') -and ($dPatchConfirm.Message -match '补丁共 3 行，匹配当前项目 3 行；未匹配忽略 0 行') -and ($dPatchConfirm.Message -match '未译将被填充：2 条') -and ($dPatchConfirm.Message -match '已有译文不同、将被保留（默认 skipExisting）：1 条') -and ($dPatchConfirm.Message -match '已有译文与补丁相同（无需改动）：0 条') -and ($dPatchConfirm.Message -match '不会修改游戏文件') -and ($dPatchConfirm.Message -match '不会调用翻译服务') -and ($dPatchConfirm.CancelName -eq '取消')
        Check 'PATCH-IMPORT-03' '补丁预检框「导入汉化补丁包」：3/3 匹配、将填充 2、保留旧译 1、不改游戏文件/不调服务、确定/取消' $patchConfirmOk ("title=«$($dPatchConfirm.Title)» ok=«$($dPatchConfirm.OkName)» cancel=«$($dPatchConfirm.CancelName)»")
        $clickedPatchOk = Invoke-DialogButton $dPatchConfirm 'Ok'
        Check 'PATCH-IMPORT-04' '真实点击预检框「确定」执行导入' $clickedPatchOk
        $dPatchImport = Wait-Dialog $script:AppPid '已导入汉化补丁：|导入汉化补丁包失败' 20
        if ($dPatchImport) {
            [void](Save-DialogEvidence 'patch-import-info' $dPatchImport)
            $patchImportMsgOk = ($dPatchImport.Message -match '已导入汉化补丁：补丁匹配 3/3 行') -and ($dPatchImport.Message -match '新填充 2 条、覆盖 0 条、保留已有 1 条、已相同 0 条') -and ($dPatchImport.Message -match '已保存到项目文件（未修改游戏文件）') -and ($dPatchImport.Message -match '写回游戏文件')
            Check 'PATCH-IMPORT-05' '导入完成 Info：新填充 2、覆盖 0、保留已有 1、已相同 0，已保存项目未改游戏文件' $patchImportMsgOk (($dPatchImport.Message -replace "`r?`n", ' / '))
            $closed2 = Invoke-DialogButton $dPatchImport 'Ok'
            Check 'PATCH-IMPORT-06' '点击 Info 框「知道了」关闭' $closed2 ("okName=«$($dPatchImport.OkName)»")
            [void](Wait-Until { @(Get-Dialogs $script:AppPid).Count -eq 0 } 8 150)
        } else { Check 'PATCH-IMPORT-05' '补丁导入完成 Info 框弹出' $false '未等到 Info 框' }
    } else { Check 'PATCH-IMPORT-03' '补丁导入预检确认框弹出' $false '未等到确认框' }

    $savedPatch = Wait-Until {
        $p = Read-JsonFile $script:ProjectPath
        if ($null -eq $p) { return $false }
        $m1 = @($p.Segments | Where-Object { $_.Id -eq 'ur-1' })[0]
        $m3 = @($p.Segments | Where-Object { $_.Id -eq 'ur-3' })[0]
        return ($m1.Translated -eq '旅行者，欢迎。' -and $m3.Translated -eq '吾乃暗黑之王。')
    } 10 200
    $projAfterPatch = Read-JsonFile $script:ProjectPath
    [void](Save-Ev '03-after-patch-import-project.json' $projAfterPatch)
    $r1 = @($projAfterPatch.Segments | Where-Object { $_.Id -eq 'ur-1' })[0]
    $r2 = @($projAfterPatch.Segments | Where-Object { $_.Id -eq 'ur-2' })[0]
    $r3 = @($projAfterPatch.Segments | Where-Object { $_.Id -eq 'ur-3' })[0]
    Check 'PATCH-DATA-01' '项目落盘：ur-1→旅行者，欢迎。；ur-3→吾乃暗黑之王。；ur-2 旧译保留值 未被覆盖（skipExisting）' ($savedPatch -and ($r1.Translated -eq '旅行者，欢迎。') -and ($r3.Translated -eq '吾乃暗黑之王。') -and ($r2.Translated -eq '旧译保留值')) ("ur-1=«$($r1.Translated)»；ur-2=«$($r2.Translated)»；ur-3=«$($r3.Translated)»")
    $hashAfterImport = Get-DirHashes $script:GameDir
    [void](Save-Ev '03-game-hashes-after-import.json' $hashAfterImport)
    $gameSame = (($hashInitial.Keys | Sort-Object) -join ',') -eq (($hashAfterImport.Keys | Sort-Object) -join ',')
    if ($gameSame) { foreach ($k in $hashInitial.Keys) { if ($hashInitial[$k].sha256 -ne $hashAfterImport[$k].sha256) { $gameSame = $false } } }
    Check 'PATCH-DATA-02' '导出+两次导入前后隔离游戏目录全部 11 个文件 SHA-256 完全一致（不改游戏文件）' ($gameSame -and $hashInitial.Keys.Count -eq 11 -and $hashAfterImport.Keys.Count -eq 11) ("files=$($hashInitial.Keys.Count)；allShaSame=$gameSame")
    $snapAfterAll = Save-Ui 's2-after-all-imports'
    Save-Screenshot 's2-after-all-imports'
    $editVals = @($snapAfterAll.edits | Where-Object { $_.helpText -match '可直接修改译文' } | Sort-Object { [int]$_.top })
    $uiFilledOk = (@($editVals | Where-Object { $_.value -eq '旅行者，欢迎。' }).Count -ge 1) -and (@($editVals | Where-Object { $_.value -eq '吾乃暗黑之王。' }).Count -ge 1) -and (@($editVals | Where-Object { $_.value -eq '旧译保留值' }).Count -ge 1)
    Check 'PATCH-UI-01' '导入后 UI 译文列表即时刷新为 旅行者，欢迎。/旧译保留值/吾乃暗黑之王。' $uiFilledOk ("editors=" + (($editVals | ForEach-Object { '«' + $_.value + '»' }) -join ' ; '))
} catch {
    Check 'S2-CRASH' '会话 2 执行异常' $false ($_.Exception.Message + ' @ ' + $_.ScriptStackTrace)
} finally {
    Stop-App 's2'
}
Flush-Results
# ===================== 4) 会话 3：重启后的持久化（译文/TM/进度） =====================
try {
    Note '===== 会话 3：关闭后重启，验证导入结果仍加载 ====='
    $loaded3 = Start-App 's3'
    Start-Sleep -Milliseconds 700
    $snapS3 = Save-Ui 's3-restarted'
    Save-Screenshot 's3-restarted'
    $editVals3 = @($snapS3.edits | Where-Object { $_.helpText -match '可直接修改译文' } | Sort-Object { [int]$_.top })
    $restartEditsOk = ($editVals3.Count -eq 3) -and (@($editVals3 | Where-Object { $_.value -eq '旅行者，欢迎。' }).Count -eq 1) -and (@($editVals3 | Where-Object { $_.value -eq '吾乃暗黑之王。' }).Count -eq 1) -and (@($editVals3 | Where-Object { $_.value -eq '旧译保留值' }).Count -eq 1)
    Check 'RESTART-01' '重启后 UI 译文编辑框读回补丁导入结果：旅行者，欢迎。/旧译保留值/吾乃暗黑之王。' $restartEditsOk ("pid=$($script:AppPid)；editors=" + (($editVals3 | ForEach-Object { '«' + $_.value + '»' }) -join ' ; '))
    $c3 = Get-TmCheckState $snapS3
    Check 'RESTART-02' '重启后 UI 翻译记忆仍开启并加载 4 条人工 TM（已存 4 条）' ($null -ne $c3 -and ([bool]$c3.toggle -eq $true) -and ([string]$c3.helpText -match '开 · 已存 4 条')) ("helpText=«$($c3.helpText)»；toggle=$($c3.toggle)")
    $progressOk = @($snapS3.texts | Where-Object { $_.Trim() -eq '已译 3 / 3（100%）' }).Count -gt 0
    $g3 = @(Read-JsonFile $script:GlossaryPath); $tm3 = Read-JsonFile $script:TmPath
    $tm3Count = if ($tm3 -and $tm3.Entries) { @($tm3.Entries).Count } else { 0 }
    [void](Save-Ev '04-restart-disk-glossary.json' $g3); [void](Save-Ev '04-restart-disk-tm.json' $tm3)
    Check 'RESTART-03' '重启后 UI 进度 3/3 100%，磁盘 glossary 4 条、translation-memory 4 条仍在' ($loaded3 -and $progressOk -and $g3.Count -eq 4 -and $tm3Count -eq 4) ("glossary=$($g3.Count)；tm=$tm3Count；uiProgress100=$progressOk")
} catch {
    Check 'S3-CRASH' '会话 3 重启验证异常' $false ($_.Exception.Message + ' @ ' + $_.ScriptStackTrace)
} finally {
    Stop-App 's3'
}
Flush-Results
# ===================== 5) 会话 4：真实 UI 开始→暂停→继续→完成 =====================
$script:FakeProc = $null; $script:FakeLog = ''
$pauseOriginals = @(
    'おはよう、旅人。',
    '今日もいい天気だね。',
    'この村には古い井戸がある。',
    '魔王の城は北の山の向こうだ。',
    '準備ができたら出発しよう。',
    'どうか無事でいてくれ。'
)
try {
    Note '===== 会话 4：启动本机假慢 OpenAI，准备 6 条未译小项目 ====='
    $fakePort = Start-FakeOpenAi
    $settings.ProviderId = 'openai'
    $settings.SourceLang = 'ja'; $settings.TargetLang = 'zh-CN'
    $settings.Concurrency = 1; $settings.BatchOverride = 2; $settings.TimeoutSeconds = 30; $settings.RetryCount = 0
    $settings.ContextScope = 'off'; $settings.UseGlossary = $false; $settings.GlossaryEnforce = $false; $settings.CacheEnabled = $false
    $settings.AutoScanGlossary = $false; $settings.AutoApplyAfterQueue = $false; $settings.ProtectControlCodes = $true
    $settings.UsagePromptTokensTotal = 0; $settings.UsageCompletionTokensTotal = 0; $settings.UsageRequestsTotal = 0; $settings.UsageBudgetTokens = 0
    $settings.FallbackProviderIds = @(); $settings.FallbackAllowPaidProviders = $false
    $op = @($settings.Providers | Where-Object { $_.Id -eq 'openai' })[0]
    $op.Enabled = $true; $op.ApiKey = 'sk-local-fake-not-a-secret'; $op.BaseUrl = "http://127.0.0.1:$fakePort/v1"; $op.Model = 'fake-local-model'
    $op.MaxCharsPerRequest = 12000; $op.RequestsPerSecond = 100; $op.MaxTokens = 1024; $op.PromptPricePerMillion = 0; $op.CompletionPricePerMillion = 0
    Write-MainSettings $settings
    $glossPausePath = $script:GlossaryPath
    foreach ($f in @($script:TmPath, ($script:TmPath + '.bak'), (Join-Path $script:DataDir 'translation-cache.json'), (Join-Path $script:DataDir 'queue.json'), (Join-Path $script:DataDir 'queue-history.json'))) {
        if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force }
    }
    Write-TextFile $glossPausePath "[]`n"
    $pauseSegs = @()
    for ($i = 0; $i -lt $pauseOriginals.Count; $i++) {
        $seg = [ordered]@{ Id = ('tr-{0:D2}' -f ($i + 1)); File = $(if ($i -lt 3) { 'www/data/Map001.json' } else { 'www/data/Map002.json' }); Locator = ('ui-realclick-r2/pause-{0:D2}' -f ($i + 1)); Original = $pauseOriginals[$i]; Translated = ''; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' }
        $pauseSegs += $seg
    }
    $projPause = New-ProjectJson @($pauseSegs)
    $projPause.ProviderId = 'openai'
    Write-TextFile $script:ProjectPath (($projPause | ConvertTo-Json -Depth 14) + "`n")
    [void](Save-Ev '05-pause-project-before.json' $projPause)
    [void](Save-Ev '05-pause-provider-config.json' ([ordered]@{ providerId = 'openai'; baseUrl = $op.BaseUrl; model = $op.Model; apiKey = '<local-fake-placeholder>'; delayMs = 950; concurrency = 1; batchOverride = 2; contextScope = 'off'; cacheEnabled = $false; useGlossary = $false; segments = 6; expectedRequests = 3; expectedPromptTokens = 360; expectedCompletionTokens = 180; expectedTotalTokens = 540 }))
    Note "会话 4 设置：ProviderId=openai BaseUrl=$($op.BaseUrl) Model=fake-local-model Concurrency=1 BatchOverride=2 Delay=950ms"

    $loaded4 = Start-App 's4'
    Start-Sleep -Milliseconds 700
    $snapS4 = Save-Ui 's4-loaded'
    Save-Screenshot 's4-loaded'
    $initialProgressOk = @($snapS4.texts | Where-Object { $_.Trim() -eq '已译 0 / 6（0%）' }).Count -gt 0
    Check 'PAUSE-00' '隔离 6 条未译项目启动，UI 进度 0/6，假服务请求数 0，暂停按钮初始禁用' ($loaded4 -and $initialProgressOk -and (Get-FakeStats).RequestCount -eq 0 -and -not (Test-UiButtonEnabled '暂停或继续翻译')) ("pid=$($script:AppPid)；texts含0/6=$initialProgressOk；pauseButtonEnabled=$(Test-UiButtonEnabled '暂停或继续翻译')；fakeRequests=$((Get-FakeStats).RequestCount)")

    # ---- 5a. 真实 UIA 点击「开始翻译」并确认 ----
    $startInvoked = Invoke-UiButton $script:MainWin '开始翻译'
    Check 'PAUSE-01' 'UIA 真实点击「开始翻译」按钮' $startInvoked "button=开始翻译；server=$($op.BaseUrl)"
    $dStartConfirm = $null
    if ($startInvoked) { $dStartConfirm = Wait-Dialog $script:AppPid '全部未翻译：将用「OpenAI 兼容接口」翻译 6 条文本' 15 }
    $startConfirmOk = $false
    if ($dStartConfirm) {
        [void](Save-DialogEvidence 'pause-start-confirm' $dStartConfirm)
        $startConfirmOk = ($dStartConfirm.Message -match '全部未翻译：将用「OpenAI 兼容接口」翻译 6 条文本') -and ($dStartConfirm.Message -match '继续吗') -and ($dStartConfirm.OkName -eq '确定') -and ($dStartConfirm.CancelName -eq '取消')
        Check 'PAUSE-02' '点击后弹出翻译确认框：OpenAI 兼容接口将翻译 6 条，确定/取消' $startConfirmOk ("title=«$($dStartConfirm.Title)» ok=«$($dStartConfirm.OkName)» cancel=«$($dStartConfirm.CancelName)»")
        $startOkClicked = Invoke-DialogButton $dStartConfirm 'Ok'
        Check 'PAUSE-03' '真实点击确认框「确定」启动翻译任务' $startOkClicked
    } else {
        Check 'PAUSE-02' '翻译前确认框弹出' $false '未等到确认框'
        Check 'PAUSE-03' '真实点击确认框「确定」启动翻译任务' $false '无确认框'
    }

    # ---- 5b. 运行中尽快真实点击暂停，先让假服务至少收到 1 个请求 ----
    $pauseClicked = $false; $pauseReqCount = 0; $pauseClickAt = $null; $pauseWait = [Diagnostics.Stopwatch]::StartNew()
    while ($pauseWait.Elapsed.TotalSeconds -lt 8) {
        if (Test-UiButtonEnabled '暂停或继续翻译') {
            $stNow = Get-FakeStats
            if ($stNow.RequestCount -ge 1) {
                $pauseReqCount = $stNow.RequestCount
                $pauseClicked = Invoke-UiButton $script:MainWin '暂停或继续翻译'
                if ($pauseClicked) { $pauseClickAt = Get-Date; break }
            }
        }
        Start-Sleep -Milliseconds 25
    }
    $statsAtClick = Get-FakeStats
    Check 'PAUSE-04' '运行中 UIA 暂停按钮可用后真实点击「暂停或继续翻译」，点击时假服务已有在途请求' ($pauseClicked -and $pauseReqCount -ge 1 -and $statsAtClick.Active -ge 1) ("pauseClicked=$pauseClicked；clickAt=$($pauseClickAt.ToString('HH:mm:ss.fff'))；requests=$($statsAtClick.RequestCount)；responses=$($statsAtClick.ResponseCount)；active=$($statsAtClick.Active)；maxActive=$($statsAtClick.MaxActive)")

    # ---- 5c. 等在途收尾 + 状态到已暂停（已保存），核对请求/落盘 ----
    $statusBag = @{ Samples = New-Object System.Collections.ArrayList }
    $pausedReady = Wait-Until {
        $s = Get-TaskStatusText
        if ($s -and $statusBag.Samples.Count -lt 60) { [void]$statusBag.Samples.Add((Now) + ' ' + $s) }
        return ($s -match '已暂停' -and $s -match '已保存')
    } 8 90
    [void](Wait-Until { $st = Get-FakeStats; return ($st.Active -eq 0 -and $st.ResponseCount -eq $st.RequestCount) } 5 80)
    $pausedStatus = Get-TaskStatusText
    $statsPaused = Get-FakeStats
    $snapPaused = Save-Ui 's4-paused'
    Save-Screenshot 's4-paused'
    $diskPaused = Read-JsonFile $script:ProjectPath
    $pausedDone = @($diskPaused.Segments | Where-Object { -not [string]::IsNullOrWhiteSpace([string]$_.Translated) }).Count
    $pausedSettings = Read-JsonFile (Join-Path $script:DataDir 'settings.json')
    [void](Save-Ev '05-paused-project.json' $diskPaused)
    [void](Save-Ev '05-paused-status.json' ([ordered]@{ at = (Get-Date).ToString('o'); status = $pausedStatus; doneOnDisk = $pausedDone; requests = $statsPaused.RequestCount; responses = $statsPaused.ResponseCount; errors = $statsPaused.ErrorCount; active = $statsPaused.Active; maxActive = $statsPaused.MaxActive; usageAtPause = [ordered]@{ prompt = $pausedSettings.UsagePromptTokensTotal; completion = $pausedSettings.UsageCompletionTokensTotal; requests = $pausedSettings.UsageRequestsTotal }; statusSamples = @($statusBag.Samples); texts = @($snapPaused.texts | Where-Object { $_ -match '暂停|已保存|在途|已译' }) }))
    $pausedUiProgress = @($snapPaused.texts | Where-Object { $_ -match '^已译\s+\d+\s*/\s*6' }) -join ' | '
    Check 'PAUSE-05' '暂停后状态文本含「已暂停」「已保存」，在途请求自然收尾，已译部分已落盘（0<已译<6）' ($pausedReady -and $pausedStatus -match '已暂停' -and $pausedStatus -match '已保存' -and $statsPaused.Active -eq 0 -and $statsPaused.ErrorCount -eq 0 -and $pausedDone -gt 0 -and $pausedDone -lt 6) ("status=«$pausedStatus»；doneOnDisk=$pausedDone/6；requests=$($statsPaused.RequestCount)；responses=$($statsPaused.ResponseCount)；active=$($statsPaused.Active)；errors=$($statsPaused.ErrorCount)；uiProgress=«$pausedUiProgress»")

    Start-Sleep -Milliseconds 1800
    $statsQuiet = Get-FakeStats
    $diskQuiet = Read-JsonFile $script:ProjectPath
    $quietDone = @($diskQuiet.Segments | Where-Object { -not [string]::IsNullOrWhiteSpace([string]$_.Translated) }).Count
    Check 'PAUSE-06' '暂停稳态 1.8s（>950ms 延迟）无新请求/无新响应/无在途，已译落盘条数不再增长' ($statsQuiet.RequestCount -eq $statsPaused.RequestCount -and $statsQuiet.ResponseCount -eq $statsPaused.ResponseCount -and $statsQuiet.Active -eq 0 -and $quietDone -eq $pausedDone) ("requests=$($statsPaused.RequestCount)→$($statsQuiet.RequestCount)；responses=$($statsPaused.ResponseCount)→$($statsQuiet.ResponseCount)；active=$($statsQuiet.Active)；doneOnDisk=$pausedDone→$quietDone")

    # ---- 5d. 再真实点击继续 -> 等全部完成 ----
    $resumeClicked = Invoke-UiButton $script:MainWin '暂停或继续翻译'
    $statusAfterResume = ''
    $leftPaused = Wait-Until { $script:LastResumeStatus = Get-TaskStatusText; return ($script:LastResumeStatus -notmatch '已暂停') } 4 40
    $statusAfterResume = $script:LastResumeStatus
    Check 'PAUSE-07' '再次真实点击「暂停或继续翻译」继续执行，状态离开已暂停' ($resumeClicked -and $leftPaused) ("resumeClicked=$resumeClicked；statusAfterResume=«$statusAfterResume»")

    $completed = Wait-Until {
        $p = Read-JsonFile $script:ProjectPath
        if ($null -eq $p) { return $false }
        $d = @($p.Segments | Where-Object { -not [string]::IsNullOrWhiteSpace([string]$_.Translated) }).Count
        $st = Get-FakeStats
        return ($d -eq 6 -and $st.ResponseCount -ge 3)
    } 20 150
    $usagePersisted = Wait-Until {
        $s = Read-JsonFile (Join-Path $script:DataDir 'settings.json')
        return ($null -ne $s -and [int]$s.UsageRequestsTotal -eq 3)
    } 8 150
    Start-Sleep -Milliseconds 700
    $statsFinal = Get-FakeStats
    $diskFinal = Read-JsonFile $script:ProjectPath
    $settingsFinal = Read-JsonFile (Join-Path $script:DataDir 'settings.json')
    [void](Save-Ev '05-final-project.json' $diskFinal)
    $finalStatus = Get-TaskStatusText
    $snapFinal = Save-Ui 's4-final'
    Save-Screenshot 's4-final'
    $finalSegs = @($diskFinal.Segments)
    $allExpected = $true
    foreach ($sg in $finalSegs) { if ([string]$sg.Translated -ne ('【译】' + [string]$sg.Original)) { $allExpected = $false } }
    $finalDone = @($finalSegs | Where-Object { -not [string]::IsNullOrWhiteSpace([string]$_.Translated) }).Count
    Check 'PAUSE-08' '继续后自动从剩余条目接着翻并完成：6/6 均落盘且译文为假服务确定性结果【译】+原文' ($completed -and $diskFinal -and $finalDone -eq 6 -and $allExpected) ("doneOnDisk=$finalDone/6；allExpected=$allExpected；translated=" + (($finalSegs | ForEach-Object { '«' + $_.Translated + '»' }) -join ' ; '))

    $flatReq = @(); $batchSizes = @()
    foreach ($rq in @($statsFinal.Requests)) {
        $tx = @($rq.texts); $batchSizes += $tx.Count
        foreach ($t in $tx) { $flatReq += [string]$t }
    }
    $uniqueReq = @($flatReq | Select-Object -Unique)
    $allOriginalsOnce = ($flatReq.Count -eq 6) -and ($uniqueReq.Count -eq 6)
    if ($allOriginalsOnce) { foreach ($o in $pauseOriginals) { if ($flatReq -notcontains $o) { $allOriginalsOnce = $false } } }
    $batchesReasonable = ($statsFinal.RequestCount -eq 3) -and ($statsFinal.ResponseCount -eq 3) -and ($statsFinal.ErrorCount -eq 0) -and ($statsFinal.MaxActive -le 1) -and (($batchSizes -join ',') -eq '2,2,2')
    [void](Save-Ev '05-fake-openai-summary.json' ([ordered]@{ port = $fakePort; delayMs = 950; requests = $statsFinal.RequestCount; responses = $statsFinal.ResponseCount; errors = $statsFinal.ErrorCount; active = $statsFinal.Active; maxActive = $statsFinal.MaxActive; requestBatchSizes = $batchSizes; requestedOriginals = $flatReq; uniqueRequested = $uniqueReq; events = @($statsFinal.Events) }))
    Check 'PAUSE-09' '假服务请求数合理：共 3 个请求×2 条、3 个响应、0 错误/取消；每条原文恰好请求一次（暂停不丢不重）' ($batchesReasonable -and $allOriginalsOnce) ("requests=$($statsFinal.RequestCount)；responses=$($statsFinal.ResponseCount)；errors=$($statsFinal.ErrorCount)；maxActive=$($statsFinal.MaxActive)；batchSizes=$($batchSizes -join ',')；flat=$($flatReq.Count)；distinct=$($uniqueReq.Count)")

    $uPrompt = [int]$settingsFinal.UsagePromptTokensTotal; $uCompletion = [int]$settingsFinal.UsageCompletionTokensTotal; $uRequests = [int]$settingsFinal.UsageRequestsTotal
    [void](Save-Ev '05-final-usage.json' ([ordered]@{ persisted = $usagePersisted; promptTokens = $uPrompt; completionTokens = $uCompletion; totalTokens = ($uPrompt + $uCompletion); requests = $uRequests; expected = @{ promptTokens = 360; completionTokens = 180; totalTokens = 540; requests = 3 }; perRequest = @{ promptTokens = 120; completionTokens = 60; totalTokens = 180 } }))
    Check 'PAUSE-10' 'usage 只入账一次且不重复：prompt=360、completion=180、total=540、requests=3（每请求 120/60/180）' ($usagePersisted -and $uPrompt -eq 360 -and $uCompletion -eq 180 -and $uRequests -eq 3) ("prompt=$uPrompt；completion=$uCompletion；total=$($uPrompt + $uCompletion)；requests=$uRequests；perRequestExpected=120/60/180")

    $finalProgressOk = @($snapFinal.texts | Where-Object { $_.Trim() -eq '已译 6 / 6（100%）' }).Count -gt 0
    $finalEdits = @($snapFinal.edits | Where-Object { $_.helpText -match '可直接修改译文' })
    $finalUiEditsOk = ($finalEdits.Count -eq 6) -and (@($finalEdits | Where-Object { -not ([string]$_.value).StartsWith('【译】') }).Count -eq 0)
    $finalPauseDisabled = -not (Test-UiButtonEnabled '暂停或继续翻译')
    Check 'PAUSE-11' '完成后 UI 显示 6/6 100%、6 个译文编辑框均为【译】结果、任务状态空闲且暂停按钮禁用' ($finalProgressOk -and $finalUiEditsOk -and ($finalStatus -match '空闲') -and $finalPauseDisabled) ("status=«$finalStatus»；uiProgress100=$finalProgressOk；editors=$($finalEdits.Count)；allPrefixed=$finalUiEditsOk；pauseDisabled=$finalPauseDisabled")
} catch {
    Check 'S4-CRASH' '会话 4 暂停/继续执行异常' $false ($_.Exception.Message + ' @ ' + $_.ScriptStackTrace)
} finally {
    Stop-App 's4'
    Stop-FakeOpenAi
}
Flush-Results
# 汇总
$all = @($script:Checks)
$passed = @($all | Where-Object { $_.ok }).Count
$failed = @($all | Where-Object { -not $_.ok }).Count
Note ("===== r2 汇总：PASS=$passed FAIL=$failed TOTAL=$($all.Count)；证据目录=$($script:EvidenceDir)；审计目录=$($script:AuditRoot) =====")
Write-Host ("===== r2 汇总：PASS=$passed FAIL=$failed TOTAL=$($all.Count)；证据目录=$($script:EvidenceDir)；审计目录=$($script:AuditRoot) =====")
