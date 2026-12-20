#requires -Version 5.1
<#
GTBox 真实 UI 点击回归（隔离数据）：资产包 .gtbpack 导出/导入、汉化补丁包 .gtboxpatch 导出/导入、单条译文编辑撤销、重启持久化。
全部真实点击走 Windows UIAutomation（InvokePattern + 原生 #32770 文件对话框填写），只写仓库外审计目录。
必须用 Windows PowerShell 5.1 STA 运行：
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tools\ui-realclick-regression\run-ui-realclick.ps1
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = 'E:\Downloads\DeepSeek\GTBox',
    [string]$AuditRoot = 'E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-realclick',
    [string]$Stamp = '',
    [string]$SettingsTemplate = 'E:\Downloads\DeepSeek\gtbox-audit-20261218\queue-ui-selftest-iso\settings.json'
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
$script:EvidenceDir = Join-Path $script:RepoRoot ('tools\ui-realclick-regression\runs\' + $Stamp)
$script:Exe = Join-Path $script:RepoRoot 'src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe'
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
    $obj = [ordered]@{ stamp = $Stamp; at = (Get-Date).ToString('o'); checks = @($script:Checks); timeline = @($script:Timeline); pid = $script:AppPid; auditRoot = $script:AuditRoot; dataDir = $script:DataDir; exe = $script:Exe; exeMtime = (Get-Item -LiteralPath $script:Exe).LastWriteTime.ToString('o'); dllMtime = (Get-Item -LiteralPath (Join-Path $script:AppDir 'GTBox.dll')).LastWriteTime.ToString('o') }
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
function Complete-FileDialog([string]$Label, [string]$Path, [string]$ButtonRegex, [double]$TimeoutSec = 18) {
    # 纯 Win32 操作原生 #32770 文件对话框（不使用 UIA FindAll：模态期间主线程阻塞会导致 60s 超时）
    $dlgHwnd = [IntPtr]::Zero
    $fallback = [IntPtr]::Zero
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $TimeoutSec) {
        foreach ($h in [UrNative]::WindowsOf($script:AppPid)) {
            try {
                if ($h -eq $script:MainHwnd) { continue }
                if (-not [UrNative]::IsWindowVisible($h)) { continue }
                if ([UrNative]::ClassOf($h) -ne '#32770') { continue }
                $t = [UrNative]::TitleOf($h)
                if ($t -eq '重命名') { continue }
                if ($t -match '导出|导入|另存为|打开|保存|Save|Open') { $dlgHwnd = $h; break }
                if ($fallback -eq [IntPtr]::Zero -and $t) { $fallback = $h }
            } catch { }
        }
        if ($dlgHwnd -ne [IntPtr]::Zero) { break }
        Start-Sleep -Milliseconds 120
    }
    if ($dlgHwnd -eq [IntPtr]::Zero) { $dlgHwnd = $fallback }
    if ($dlgHwnd -eq [IntPtr]::Zero) {
        $wl = Save-WindowList ($Label + '-file-dialog-timeout') $script:AppPid
        Write-Host ("  ! 未等到 #32770 文件对话框；可见窗口：" + (($wl | Where-Object { $_.visible } | ForEach-Object { '[' + $_.title + '|' + $_.cls + ']' }) -join ' '))
        return [pscustomobject]@{ Ok = $false; Reason = 'no-dialog'; Title = ''; Dump = $null; PathSet = $false; SetMethod = ''; ClickMethod = ''; ButtonName = ''; EditName = ''; EditAid = '' }
    }
    Start-Sleep -Milliseconds 550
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
    Note ("文件对话框[$Label] Win32 标题=«$title» 子控件=$($children.Count)（Edit=" + @($children | Where-Object { $_.cls -eq 'Edit' -and $_.visible }).Count + "，Button=" + @($children | Where-Object { $_.cls -eq 'Button' -and $_.visible }).Count + "）")
    # 1) 文件名编辑框：优先 control id 1148/1152/1001 或其父 ComboBox id=1148；否则取可见 Edit 中最宽的
    $edits = @($children | Where-Object { $_.cls -eq 'Edit' -and $_.visible -and $_.enabled -and $_.rect[2] -ge 100 } | Sort-Object @{ Expression = { if ($_.id -eq 1148 -or $_.parentId -eq 1148 -or $_.id -eq 1152 -or $_.id -eq 1001 -or $_.id -eq 1150) { 0 } else { 1 } } }, @{ Expression = { $_.rect[2] }; Descending = $true })
    $pathSet = $false; $setMethod = ''; $chosenEdit = $null
    foreach ($ed in $edits) {
        try {
            $h = [IntPtr][Convert]::ToInt64([string]$ed.hwnd, 16)
            [void][UrNative]::SendMessage($h, 0x000C, [IntPtr]::Zero, $Path)
            Start-Sleep -Milliseconds 200
            $sbRead = New-Object System.Text.StringBuilder 2048
            [void][UrNative]::SendMessageSb($h, 0x000D, [IntPtr]2048, $sbRead)
            $after = $sbRead.ToString()
            if ($after -eq $Path) { $pathSet = $true; $setMethod = 'Win32.WM_SETTEXT(edit=' + $ed.hwnd + ',id=' + $ed.id + ',parentId=' + $ed.parentId + ',w=' + $ed.rect[2] + ')'; $chosenEdit = $ed; break }
            else { Note ("  候选 Edit $($ed.hwnd) id=$($ed.id) parentId=$($ed.parentId) 写入后读回=«$after»") }
        } catch { Note ("  候选 Edit 写入异常：" + $_.Exception.Message) }
    }
    if (-not $pathSet) {
        Note ("  ! 文件名写入失败；可见 Edit 候选=" + (@($edits | ForEach-Object { $_.hwnd + '/id=' + $_.id + '/pid=' + $_.parentId + '/w=' + $_.rect[2] }) -join ' ; '))
        [void](Save-WindowList ($Label + '-pathset-failed') $script:AppPid)
        return [pscustomobject]@{ Ok = $false; Reason = 'path-not-set'; Title = $title; Dump = $children; PathSet = $false; SetMethod = ''; ClickMethod = ''; ButtonName = ''; EditName = ''; EditAid = '' }
    }
    Start-Sleep -Milliseconds 300
    # 2) 保存/打开按钮：class=Button 且文本匹配，或默认按钮 id=1
    $btns = @($children | Where-Object { $_.cls -eq 'Button' -and $_.visible -and $_.enabled })
    $btn = $null
    foreach ($b in $btns) { if ($b.text -match $ButtonRegex -and $b.text -notmatch '下拉|组织|帮助|视图') { $btn = $b; break } }
    if ($null -eq $btn) { foreach ($b in $btns) { if ($b.id -eq 1) { $btn = $b; break } } }
    $clicked = $false; $clickMethod = ''
    if ($null -ne $btn) {
        $bh = [IntPtr][Convert]::ToInt64([string]$btn.hwnd, 16)
        [UrNative]::PostMessage($bh, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
        $clicked = $true; $clickMethod = 'Win32.PostMessage(BM_CLICK,name=' + $btn.text + ',id=' + $btn.id + ')'
    } else {
        [UrNative]::PostMessage($dlgHwnd, 0x0111, [IntPtr]1, [IntPtr]::Zero) | Out-Null
        $clicked = $true; $clickMethod = 'Win32.PostMessage(WM_COMMAND,IDOK)'
    }
    $gone = Wait-Until { -not [UrNative]::IsWindowVisible($dlgHwnd) } 8 120
    if (-not $gone -and $null -ne $btn) {
        $bh = [IntPtr][Convert]::ToInt64([string]$btn.hwnd, 16)
        [UrNative]::PostMessage($dlgHwnd, 0x0111, [IntPtr]1, [IntPtr]::Zero) | Out-Null
        $clickMethod = $clickMethod + '+WM_COMMAND(IDOK)'
        $gone = Wait-Until { -not [UrNative]::IsWindowVisible($dlgHwnd) } 4 120
    }
    Note ("文件对话框[$Label] 路径写入=$setMethod；按钮点击=$clickMethod；已关闭=$gone；按钮=«" + $(if ($btn) { $btn.text } else { '' }) + "»")
    $res = [ordered]@{ label = $Label; at = (Get-Date).ToString('o'); title = $title; path = $Path; pathSet = $pathSet; setMethod = $setMethod; clicked = $clicked; clickMethod = $clickMethod; closed = $gone; editHwnd = $(if ($chosenEdit) { $chosenEdit.hwnd } else { '' }); editId = $(if ($chosenEdit) { $chosenEdit.id } else { 0 }); buttonName = $(if ($btn) { $btn.text } else { '' }); buttonId = $(if ($btn) { $btn.id } else { 0 }) }
    [void](Save-Ev ("{0}.file-dialog.result.json" -f $Label) $res)
    return [pscustomobject]@{ Ok = [bool]($pathSet -and $clicked -and $gone); Reason = ''; Title = $title; Dump = $children; PathSet = $pathSet; SetMethod = $setMethod; ClickMethod = $clickMethod; Closed = $gone; ButtonName = $(if ($btn) { $btn.text } else { '' }); EditName = ''; EditAid = $(if ($chosenEdit) { ('id=' + $chosenEdit.id) } else { '' }) }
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

# ===================== 0) 准备隔离样本 =====================
Note "===== 准备隔离目录 AuditRoot=$($script:AuditRoot) Stamp=$Stamp ====="
foreach ($p in @($script:DataDir, (Join-Path $script:AuditRoot 'games'), $script:OutDir)) {
    $full = [IO.Path]::GetFullPath($p)
    if (-not $full.StartsWith($script:AuditRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "隔离路径校验失败：$full" }
    if (Test-Path -LiteralPath $full) { Remove-Item -LiteralPath $full -Recurse -Force }
}
[void](New-Item -ItemType Directory -Path $script:GameDir -Force)
foreach ($sub in @('projects', 'backups', 'logs', 'tmp', 'covers')) { [void](New-Item -ItemType Directory -Path (Join-Path $script:DataDir $sub) -Force) }

$fixture = Join-Path $script:RepoRoot 'tests\fixtures\DemoMv'
if (-not (Test-Path -LiteralPath (Join-Path $fixture 'www\data\Map001.json'))) { throw "找不到 DemoMv 夹具：$fixture" }
Copy-Item -Path (Join-Path $fixture '*') -Destination $script:GameDir -Recurse -Force
$hashInitial = Get-DirHashes $script:GameDir
[void](Save-Ev '00-initial-game-hashes.json' $hashInitial)
Note ("DemoMv 副本已复制到 $($script:GameDir)，文件数=$($hashInitial.Keys.Count)")

$nowMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
$segA1 = [ordered]@{ Id = 'ur-1'; File = 'www/data/Map001.json'; Locator = 'ui-realclick/line-1'; Original = '旅の人、ようこそ。'; Translated = '旅行者，欢迎。'; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' }
$segA2 = [ordered]@{ Id = 'ur-2'; File = 'www/data/Map002.json'; Locator = 'ui-realclick/line-2'; Original = 'よくぞここまで来たな、勇者よ。'; Translated = '竟能来到这里啊，勇者。'; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' }
$segA3 = [ordered]@{ Id = 'ur-3'; File = 'www/data/Map002.json'; Locator = 'ui-realclick/line-3'; Original = '我が名は闇の王。'; Translated = '吾乃暗黑之王。'; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' }
function New-ProjectJson($segments) {
    return [ordered]@{ LastPatchBackupId = $null; GameId = $script:GameId; GameTitle = $script:GameTitle; EngineId = 'mv'; SourceLang = 'ja'; TargetLang = 'zh-CN'; ProviderId = 'echo'; CreatedAt = $nowMs; UpdatedAt = $nowMs; Revision = 0; Segments = @($segments) }
}
$projA = New-ProjectJson @($segA1, $segA2, $segA3)
Write-TextFile $script:ProjectPath (($projA | ConvertTo-Json -Depth 14) + "`n")
[void](Save-Ev '00-project-A-sender.json' $projA)

function New-GlossaryEntry([string]$source, [string]$target, [bool]$locked, [string]$note) {
    return [ordered]@{ Source = $source; Target = $target; CaseSensitive = $false; Enabled = $true; GameId = ''; History = @(); Hits = 0; LastHitAt = 0; Aliases = ''; Category = ''; Note = $note; Locked = $locked; Origin = 'ui-realclick-regression' }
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
$settings.UpdateAutoCheck = $false
$settings.UpdateFeedUrl = ''
$settings.AutoCoverOnLaunch = $false
$settings.AutoScanGlossary = $false
$settings.LastGameId = $script:GameId
$settings.ProviderId = 'echo'
$settings.SourceLang = 'ja'
$settings.TargetLang = 'zh-CN'
$settings.UseGlossary = $false
$settings.CacheEnabled = $false
$settings.ContextScope = 'file'
$settings.WindowWidth = 1500
$settings.WindowHeight = 980
$settings | Add-Member -NotePropertyName BackupKeepCount -NotePropertyValue 20 -Force
Write-TextFile (Join-Path $script:DataDir 'settings.json') (($settings | ConvertTo-Json -Depth 12) + "`n")

$lib = @([ordered]@{
    Id = $script:GameId; ExePath = (Join-Path $script:GameDir 'Game.exe'); RootDir = $script:GameDir
    EngineId = 'mv'; EngineName = 'RPG Maker MV'; Title = $script:GameTitle; TitleTranslated = ''
    CoverPath = ''; AddedAt = $nowMs; LastLaunchAt = 0; Notes = 'ui-realclick-regression isolated copy'; Favorite = $false; RunInJapanese = $false; TagIds = @()
})
Write-TextFile (Join-Path $script:DataDir 'library.json') ((ConvertTo-Json -InputObject $lib -Depth 8) + "`n")

# ===================== 1) 会话 1：真实 UI 导出资产包 / 汉化补丁包 =====================
try {
    Note '===== 会话1：导出发送方项目（3 条已译；术语 3 条；人工 TM 1+3 条） ====='
    $loaded1 = Start-App 's1'
    Check 'UI-01' '真实 Debug GTBox 启动并进入新 Shell 主界面，加载隔离项目' $loaded1 ("pid=$($script:AppPid)；导出资产包/汉化补丁按钮可用")
    [void](Save-WindowList 's1-startup-windows' $script:AppPid)
    [void](Save-Ui 's1-loaded')
    Save-Screenshot 's1-loaded'

    # ---- 1a. 资产包导出 ----
    Clear-StrayDialogs
    Note '点击「导出资产包…」'
    $btnAssetExport = Find-UiButton $script:MainWin '导出翻译记忆术语资产包'
    Check 'ASSET-EXPORT-01' 'UIA 找到并点击「导出资产包…」' ($null -ne $btnAssetExport -and (Invoke-UiButton $script:MainWin '导出翻译记忆术语资产包')) ("buttonName=«" + $(if ($btnAssetExport) { [string]$btnAssetExport.Current.Name } else { '' }) + "»")
    $fdAssetSave = Complete-FileDialog 'asset-export-save' $script:AssetPackPath '保存|Save' 18
    Check 'ASSET-EXPORT-02' '原生 SaveFileDialog(#32770) 出现，填入输出路径并点「保存」关闭' $fdAssetSave.Ok ("title=«$($fdAssetSave.Title)» edit=«$($fdAssetSave.EditName)»/aid=$($fdAssetSave.EditAid) button=«$($fdAssetSave.ButtonName)» set=$($fdAssetSave.SetMethod) click=$($fdAssetSave.ClickMethod) path=$($script:AssetPackPath)")
    $dAssetExport = Wait-Dialog $script:AppPid '已导出翻译记忆\+术语资产包|导出资产包失败' 18
    $assetExportMsgOk = $false; $assetExportInfo = $null
    if ($dAssetExport) {
        $assetExportInfo = Save-DialogEvidence 'asset-export-info' $dAssetExport
        $assetExportMsgOk = ($dAssetExport.Message -match '已导出翻译记忆\+术语资产包') -and ($dAssetExport.Message -match '术语 3 条') -and ($dAssetExport.Message -match '翻译记忆 4 条') -and ($dAssetExport.Message -match '不包含 API Key')
        Check 'ASSET-EXPORT-03' '导出完成 Info 框：已导出，术语 3 条、翻译记忆 4 条（3 已译 + 1 本地 TM），声明不含密钥/缓存/路径/设置' $assetExportMsgOk (($dAssetExport.Message -replace "`r?`n", ' / '))
        $closedInfo = Invoke-DialogButton $dAssetExport 'Ok'
        Check 'ASSET-EXPORT-04' '点击 Info 框「知道了」关闭' $closedInfo ("okName=«$($dAssetExport.OkName)»")
        [void](Wait-Until { @(Get-Dialogs $script:AppPid).Count -eq 0 } 8 150)
    } else { Check 'ASSET-EXPORT-03' '导出完成 Info 框弹出' $false '未等到 Info 框' }
    $fileExists = Test-Path -LiteralPath $script:AssetPackPath
    $assetSize = if ($fileExists) { (Get-Item -LiteralPath $script:AssetPackPath).Length } else { 0 }
    Check 'ASSET-EXPORT-05' '审计目录存在 .gtbpack 成品文件且大小 > 0' ($fileExists -and $assetSize -gt 0) ("path=$($script:AssetPackPath)；size=$assetSize；bytes")

    # 独立校验 zip 结构
    if ($fileExists) {
        $zip = [IO.Compression.ZipFile]::OpenRead($script:AssetPackPath)
        try {
            $names = @($zip.Entries | ForEach-Object { $_.FullName })
            $entryBytes = @{}
            foreach ($en in $zip.Entries) {
                $ms = New-Object IO.MemoryStream; $s = $en.Open(); $s.CopyTo($ms); $s.Close(); $entryBytes[$en.FullName] = $ms.ToArray(); $ms.Dispose()
            }
            $manifest = ([Text.Encoding]::UTF8.GetString($entryBytes['manifest.json'])) | ConvertFrom-Json
            $gloss = @(([Text.Encoding]::UTF8.GetString($entryBytes['glossary.json'])) | ConvertFrom-Json)
            $tmLines = @(([Text.Encoding]::UTF8.GetString($entryBytes['tm.jsonl'])) -split "`n" | Where-Object { $_.Trim() } | ForEach-Object { $_ | ConvertFrom-Json })
            $filesOk = $true; $fileCheck = @()
            foreach ($fr in @($manifest.Files)) {
                if (-not $entryBytes.ContainsKey([string]$fr.Path)) { $filesOk = $false; continue }
                $b = $entryBytes[[string]$fr.Path]
                $sha = (Get-BytesSha256 $b)
                $ok = ($b.Length -eq [int64]$fr.Size) -and ($sha -eq ([string]$fr.Sha256).ToLowerInvariant())
                if (-not $ok) { $filesOk = $false }
                $fileCheck += [ordered]@{ path = $fr.Path; size = $b.Length; declaredSize = $fr.Size; sha256 = $sha; declaredSha256 = $fr.Sha256; ok = $ok }
            }
            $allText = [Text.Encoding]::UTF8.GetString($entryBytes['manifest.json']) + [Text.Encoding]::UTF8.GetString($entryBytes['glossary.json']) + [Text.Encoding]::UTF8.GetString($entryBytes['tm.jsonl'])
            $noSecrets = ($allText -notmatch '[A-Za-z]:\\\\') -and ($allText -notmatch 'gtbox-audit') -and ($allText -notmatch 'api[_-]?key\s*[":=]') -and ($allText -notmatch 'sk-[A-Za-z0-9]')
            $tmOriginals = @($tmLines | ForEach-Object { $_.Original })
            $tmHasAll = ($tmOriginals -contains '旅の人、ようこそ。') -and ($tmOriginals -contains 'よくぞここまで来たな、勇者よ。') -and ($tmOriginals -contains '我が名は闇の王。') -and ($tmOriginals -contains 'おはよう')
            $glossSources = @($gloss | ForEach-Object { $_.Source })
            $glossOk = ($gloss.Count -eq 3) -and ($glossSources -contains '勇者') -and ($glossSources -contains '旅人') -and ($glossSources -contains '魔王')
            $val = [ordered]@{ path = $script:AssetPackPath; size = $assetSize; names = $names; manifest = $manifest; fileChecks = $fileCheck; glossaryCount = $gloss.Count; glossarySources = $glossSources; tmCount = $tmLines.Count; tmOriginals = $tmOriginals; filesOk = $filesOk; noSecrets = $noSecrets; allTextSample = $allText.Substring(0, [Math]::Min(1500, $allText.Length)) }
            [void](Save-Ev '01-asset-pack-validation.json' $val)
            Check 'ASSET-PACK-01' '.gtbpack 是合法 zip：含 manifest.json / glossary.json / tm.jsonl（无多余条目）' (($names -contains 'manifest.json') -and ($names -contains 'glossary.json') -and ($names -contains 'tm.jsonl') -and $names.Count -eq 3) ("entries=" + ($names -join ','))
            Check 'ASSET-PACK-02' 'manifest 自洽：格式 gtbox-asset-pack、计数 glossary=3/tm=4、Files 大小+SHA-256 全部匹配' (([string]$manifest.FormatName -eq 'gtbox-asset-pack') -and ([int]$manifest.GlossaryCount -eq 3) -and ([int]$manifest.TmCount -eq 4) -and $filesOk) ("format=$($manifest.FormatName) version=$($manifest.FormatVersion) glossary=$($manifest.GlossaryCount) tm=$($manifest.TmCount) filesOk=$filesOk")
            Check 'ASSET-PACK-03' 'glossary.json 合法数组，含 3 条术语（勇者/旅人/魔王）' $glossOk ("sources=" + ($glossSources -join ','))
            Check 'ASSET-PACK-04' 'tm.jsonl 每行合法 JSON 共 4 条：3 条项目译文 + 1 条本地人工 TM（おはよう→早上好）' (($tmLines.Count -eq 4) -and $tmHasAll) ("originals=" + ($tmOriginals -join ' | '))
            Check 'ASSET-PACK-05' '资产包不含绝对路径/API Key 等敏感内容（仅术语/译文/元数据）' $noSecrets
        } finally { $zip.Dispose() }
    }

    # ---- 1b. 汉化补丁导出 ----
    Clear-StrayDialogs
    Note '点击「导出汉化补丁…」'
    $btnPatchExport = Find-UiButton $script:MainWin '导出可分享汉化补丁包'
    Check 'PATCH-EXPORT-01' 'UIA 找到并点击「导出汉化补丁…」' ($null -ne $btnPatchExport -and (Invoke-UiButton $script:MainWin '导出可分享汉化补丁包'))
    $fdPatchSave = Complete-FileDialog 'patch-export-save' $script:PatchPath '保存|Save' 18
    Check 'PATCH-EXPORT-02' '原生 SaveFileDialog(#32770) 出现，填入输出路径并点「保存」关闭' $fdPatchSave.Ok ("title=«$($fdPatchSave.Title)» edit=«$($fdPatchSave.EditName)»/aid=$($fdPatchSave.EditAid) button=«$($fdPatchSave.ButtonName)» set=$($fdPatchSave.SetMethod) click=$($fdPatchSave.ClickMethod) path=$($script:PatchPath)")
    $dPatchExport = Wait-Dialog $script:AppPid '已导出可分享汉化补丁包|导出汉化补丁包失败' 18
    if ($dPatchExport) {
        [void](Save-DialogEvidence 'patch-export-info' $dPatchExport)
        $patchExportMsgOk = ($dPatchExport.Message -match '已导出可分享汉化补丁包') -and ($dPatchExport.Message -match '含 3 条已译文本') -and ($dPatchExport.Message -match '不包含游戏资源') -and ($dPatchExport.Message -match '不会修改游戏文件')
        Check 'PATCH-EXPORT-03' '导出完成 Info 框：含 3 条已译文本，声明不含游戏资源/存档/密钥/路径，导出不改游戏文件' $patchExportMsgOk (($dPatchExport.Message -replace "`r?`n", ' / '))
        $closedPatchInfo = Invoke-DialogButton $dPatchExport 'Ok'
        Check 'PATCH-EXPORT-04' '点击 Info 框「知道了」关闭' $closedPatchInfo ("okName=«$($dPatchExport.OkName)»")
        [void](Wait-Until { @(Get-Dialogs $script:AppPid).Count -eq 0 } 8 150)
    } else { Check 'PATCH-EXPORT-03' '导出完成 Info 框弹出' $false '未等到 Info 框' }
    $patchExists = Test-Path -LiteralPath $script:PatchPath
    $patchSize = if ($patchExists) { (Get-Item -LiteralPath $script:PatchPath).Length } else { 0 }
    Check 'PATCH-EXPORT-05' '审计目录存在 .gtboxpatch 成品文件且大小 > 0' ($patchExists -and $patchSize -gt 0) ("path=$($script:PatchPath)；size=$patchSize；bytes")
    if ($patchExists) {
        $zip2 = [IO.Compression.ZipFile]::OpenRead($script:PatchPath)
        try {
            $names2 = @($zip2.Entries | ForEach-Object { $_.FullName })
            $eb2 = @{}
            foreach ($en in $zip2.Entries) { $ms = New-Object IO.MemoryStream; $s = $en.Open(); $s.CopyTo($ms); $s.Close(); $eb2[$en.FullName] = $ms.ToArray(); $ms.Dispose() }
            $manifest2 = ([Text.Encoding]::UTF8.GetString($eb2['manifest.json'])) | ConvertFrom-Json
            $rows2 = @(([Text.Encoding]::UTF8.GetString($eb2['translations.jsonl'])) -split "`n" | Where-Object { $_.Trim() } | ForEach-Object { $_ | ConvertFrom-Json })
            $filesOk2 = $true; $fileCheck2 = @()
            foreach ($fr in @($manifest2.Files)) {
                $b = $eb2[[string]$fr.Path]; if ($null -eq $b) { $filesOk2 = $false; continue }
                $sha = (Get-BytesSha256 $b); $ok = ($b.Length -eq [int64]$fr.Size) -and ($sha -eq ([string]$fr.Sha256).ToLowerInvariant()); if (-not $ok) { $filesOk2 = $false }
                $fileCheck2 += [ordered]@{ path = $fr.Path; size = $b.Length; declaredSize = $fr.Size; ok = $ok }
            }
            $text2 = [Text.Encoding]::UTF8.GetString($eb2['manifest.json']) + [Text.Encoding]::UTF8.GetString($eb2['translations.jsonl'])
            $noAbs2 = ($text2 -notmatch '[A-Za-z]:\\\\') -and ($text2 -notmatch 'gtbox-audit') -and ($text2 -notmatch 'api[_-]?key\s*[":=]') -and ($text2 -notmatch 'sk-[A-Za-z0-9]')
            $transVals = @($rows2 | ForEach-Object { $_.Translated })
            $rowsOk = ($rows2.Count -eq 3) -and ($transVals -contains '旅行者，欢迎。') -and ($transVals -contains '竟能来到这里啊，勇者。') -and ($transVals -contains '吾乃暗黑之王。')
            $whiteOk = ($names2.Count -eq 2) -and ($names2 -contains 'manifest.json') -and ($names2 -contains 'translations.jsonl')
            [void](Save-Ev '01-patch-pack-validation.json' ([ordered]@{ path = $script:PatchPath; size = $patchSize; names = $names2; manifest = $manifest2; fileChecks = $fileCheck2; rowCount = $rows2.Count; rows = $rows2; filesOk = $filesOk2; noAbs = $noAbs2 }))
            Check 'PATCH-PACK-01' '.gtboxpatch 是合法 zip 且严格白名单：仅 manifest.json + translations.jsonl' $whiteOk ("entries=" + ($names2 -join ','))
            Check 'PATCH-PACK-02' 'manifest 自洽：格式 gtbox-patch、EntryCount=3、Files 大小+SHA-256 匹配' (([string]$manifest2.FormatName -eq 'gtbox-patch') -and ([int]$manifest2.EntryCount -eq 3) -and $filesOk2) ("format=$($manifest2.FormatName) version=$($manifest2.FormatVersion) entryCount=$($manifest2.EntryCount) filesOk=$filesOk2")
            Check 'PATCH-PACK-03' 'translations.jsonl 合法 JSONL 3 行，包含 3 条已译译文（原文/译文/定位元数据）' $rowsOk ("translated=" + ($transVals -join ' | '))
            Check 'PATCH-PACK-04' '补丁包不含绝对路径/密钥/游戏资源条目' ($noAbs2 -and ($names2 -notmatch '\.exe$|\.dll$|\.json$')) ("noAbs=$noAbs2")
        } finally { $zip2.Dispose() }
    }
} catch {
    Check 'S1-CRASH' '会话1执行异常' $false ($_.Exception.Message + ' @ ' + $_.ScriptStackTrace)
} finally {
    Stop-App 's1'
}
Flush-Results

# ===================== 2) 准备接收方隔离数据 =====================
Note '===== 改造隔离数据为接收方：本地术语仅 2 条（1 锁定冲突 + 1 普通冲突），人工 TM 清空，项目 3 条（2 空译 + 1 旧译） ====='
$glossRecv = @(
    (New-GlossaryEntry '勇者' '旧本地译名' $true '锁定且冲突：导入必须保留'),
    (New-GlossaryEntry '史莱姆' '史莱姆旧译' $false '普通冲突：默认 skip 保留')
)
Write-TextFile $script:GlossaryPath (($glossRecv | ConvertTo-Json -Depth 10) + "`n")
foreach ($f in @($script:TmPath, ($script:TmPath + '.bak'))) { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force } }
[void](Save-Ev '02-receiver-glossary-before.json' $glossRecv)
$tmGone = -not (Test-Path -LiteralPath $script:TmPath)
Note "接收方初始 translation-memory.json 不存在=$tmGone"

$segR1 = [ordered]@{ Id = 'ur-1'; File = 'www/data/Map001.json'; Locator = 'ui-realclick/line-1'; Original = '旅の人、ようこそ。'; Translated = ''; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' }
$segR2 = [ordered]@{ Id = 'ur-2'; File = 'www/data/Map002.json'; Locator = 'ui-realclick/line-2'; Original = 'よくぞここまで来たな、勇者よ。'; Translated = '旧译保留值'; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' }
$segR3 = [ordered]@{ Id = 'ur-3'; File = 'www/data/Map002.json'; Locator = 'ui-realclick/line-3'; Original = '我が名は闇の王。'; Translated = ''; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' }
$projRecv = New-ProjectJson @($segR1, $segR2, $segR3)
Write-TextFile $script:ProjectPath (($projRecv | ConvertTo-Json -Depth 14) + "`n")
[void](Save-Ev '02-project-receiver-before.json' $projRecv)
$hashBeforeImport = Get-DirHashes $script:GameDir
[void](Save-Ev '02-game-hashes-before-import.json' $hashBeforeImport)

# ===================== 3) 会话 2：真实 UI 导入资产包 / 汉化补丁 =====================
try {
    Note '===== 会话2：接收方项目启动 ====='
    $loaded2 = Start-App 's2'
    Check 'UI-02' '接收方隔离数据启动成功，项目加载（导出按钮可用）' $loaded2 ("pid=$($script:AppPid)")
    $snapS2 = Save-Ui 's2-loaded'
    Save-Screenshot 's2-loaded'
    $textsS2 = @($snapS2.texts)
    Note ("s2 loaded texts sample: " + (($textsS2 | Select-Object -First 25) -join ' | '))

    # ---- 3a. 导入资产包 ----
    Clear-StrayDialogs
    Note '点击「导入资产包…」'
    $btnAssetImport = Find-UiButton $script:MainWin '导入翻译记忆术语资产包'
    Check 'ASSET-IMPORT-01' 'UIA 找到并点击「导入资产包…」' ($null -ne $btnAssetImport -and (Invoke-UiButton $script:MainWin '导入翻译记忆术语资产包'))
    $fdAssetOpen = Complete-FileDialog 'asset-import-open' $script:AssetPackPath '打开|Open' 18
    Check 'ASSET-IMPORT-02' '原生 OpenFileDialog(#32770) 出现，填入资产包路径并点「打开」关闭' $fdAssetOpen.Ok ("title=«$($fdAssetOpen.Title)» edit=«$($fdAssetOpen.EditName)»/aid=$($fdAssetOpen.EditAid) button=«$($fdAssetOpen.ButtonName)» set=$($fdAssetOpen.SetMethod) click=$($fdAssetOpen.ClickMethod)")
    $dAssetConfirm = Wait-Dialog $script:AppPid '已通过完整性校验' 20
    $assetConfirmOk = $false
    if ($dAssetConfirm) {
        $ev = Save-DialogEvidence 'asset-import-confirm' $dAssetConfirm
        $assetConfirmOk = ($dAssetConfirm.Title -match '导入资产包') -and ($dAssetConfirm.Message -match '术语 3 条；翻译记忆 4 条') -and ($dAssetConfirm.Message -match '只新增、不覆盖') -and ($dAssetConfirm.Message -match '不会调用翻译服务') -and ($dAssetConfirm.Message -match '确认导入吗') -and ($dAssetConfirm.CancelName -eq '取消') -and ($dAssetConfirm.OkName -eq '确定')
        Check 'ASSET-IMPORT-03' '点击导入后弹出预检确认框「导入资产包」：完整性校验通过、术语 3 条/翻译记忆 4 条、只新增不覆盖、确定/取消' $assetConfirmOk ("title=«$($dAssetConfirm.Title)» ok=«$($dAssetConfirm.OkName)» cancel=«$($dAssetConfirm.CancelName)»")
        $clickedAssetOk = Invoke-DialogButton $dAssetConfirm 'Ok'
        Check 'ASSET-IMPORT-04' '点击确认框「确定」执行导入' $clickedAssetOk
        $dAssetImport = Wait-Dialog $script:AppPid '已导入资产包|导入资产包失败' 20
        if ($dAssetImport) {
            $ev2 = Save-DialogEvidence 'asset-import-info' $dAssetImport
            $assetImportMsgOk = ($dAssetImport.Message -match '已导入资产包：') -and ($dAssetImport.Message -match '术语 新增 2') -and ($dAssetImport.Message -match '冲突跳过 1') -and ($dAssetImport.Message -match '锁定跳过 1') -and ($dAssetImport.Message -match '翻译记忆 新增 4')
            Check 'ASSET-IMPORT-05' '导入完成 Info 框：术语新增 2（旅人/魔王）、冲突跳过 1（史莱姆）、锁定跳过 1（勇者）、翻译记忆新增 4' $assetImportMsgOk (($dAssetImport.Message -replace "`r?`n", ' / '))
            $closed = Invoke-DialogButton $dAssetImport 'Ok'
            Check 'ASSET-IMPORT-06' '点击 Info 框按钮关闭' $closed ("okName=«$($dAssetImport.OkName)»")
            [void](Wait-Until { @(Get-Dialogs $script:AppPid).Count -eq 0 } 8 150)
        } else { Check 'ASSET-IMPORT-05' '导入完成 Info 框弹出' $false '未等到 Info 框' }
    } else { Check 'ASSET-IMPORT-03' '资产包导入预检确认框弹出' $false '未等到确认框' }

    # 资产包导入落盘验证（glossary.json / translation-memory.json）
    $gAfter = @(Read-JsonFile $script:GlossaryPath)
    $gByName = @{}; foreach ($g in $gAfter) { $gByName[[string]$g.Source] = $g }
    [void](Save-Ev '03-after-asset-import-glossary.json' $gAfter)
    $tmAfter = Read-JsonFile $script:TmPath
    [void](Save-Ev '03-after-asset-import-tm.json' $tmAfter)
    $tmEntries = @(); if ($tmAfter -and $tmAfter.Entries) { $tmEntries = @($tmAfter.Entries) }
    $tmOriginalsAfter = @($tmEntries | ForEach-Object { [string]$_.Original })
    $gOk = ($gAfter.Count -eq 4) -and ($gByName.ContainsKey('勇者')) -and ([string]$gByName['勇者'].Target -eq '旧本地译名') -and ([bool]$gByName['勇者'].Locked -eq $true) -and ($gByName.ContainsKey('史莱姆')) -and ([string]$gByName['史莱姆'].Target -eq '史莱姆旧译') -and ($gByName.ContainsKey('旅人')) -and ([string]$gByName['旅人'].Target -eq '旅行者') -and ($gByName.ContainsKey('魔王')) -and ([string]$gByName['魔王'].Target -eq '魔王大人')
    Check 'ASSET-DATA-01' 'glossary.json 落盘：新增 旅人→旅行者、魔王→魔王大人；锁定冲突 勇者→旧本地译名 保留；普通冲突 史莱姆→史莱姆旧译 保留（只新增不覆盖）' $gOk ("disk=" + (($gAfter | ForEach-Object { "$($_.Source)→$($_.Target)(locked=$($_.Locked))" }) -join '、'))
    $tmOk = ($tmEntries.Count -eq 4) -and ($tmOriginalsAfter -contains '旅の人、ようこそ。') -and ($tmOriginalsAfter -contains 'よくぞここまで来たな、勇者よ。') -and ($tmOriginalsAfter -contains '我が名は闇の王。') -and ($tmOriginalsAfter -contains 'おはよう')
    $tmGameOk = $true; foreach ($e in $tmEntries) { if ([string]$e.GameId -ne $script:GameId) { $tmGameOk = $false } }
    Check 'ASSET-DATA-02' 'Data\translation-memory.json 落盘：共 4 条人工 TM（含 おはよう→早上好 与 3 条项目已译），全部绑定当前游戏 ur-demo-mv' ($tmOk -and $tmGameOk -and $tmGone) ("count=$($tmEntries.Count)；gameIds=" + ((@($tmEntries | ForEach-Object { [string]$_.GameId }) | Select-Object -Unique) -join ',') + "；originals=" + ($tmOriginalsAfter -join ' | '))
    # 机翻缓存未被写入
    $cacheTouched = Test-Path -LiteralPath (Join-Path $script:DataDir 'translation-cache.json')
    Note "导入后 translation-cache.json 存在=$cacheTouched（资产包导入不应写入机翻缓存）"
    $snapAfterAsset = Save-Ui 's2-after-asset-import'
    $tmCheck = @($snapAfterAsset.checks | Where-Object { $_.name -match '启用翻译记忆' })
    Note ("导入后 TM CheckBox 状态：" + ($tmCheck | ConvertTo-Json -Compress -Depth 5))

    # ---- 3b. 导入汉化补丁包 ----
    Clear-StrayDialogs
    Note '点击「导入汉化补丁…」'
    $btnPatchImport = Find-UiButton $script:MainWin '导入可分享汉化补丁包'
    Check 'PATCH-IMPORT-01' 'UIA 找到并点击「导入汉化补丁…」' ($null -ne $btnPatchImport -and (Invoke-UiButton $script:MainWin '导入可分享汉化补丁包'))
    $fdPatchOpen = Complete-FileDialog 'patch-import-open' $script:PatchPath '打开|Open' 18
    Check 'PATCH-IMPORT-02' '原生 OpenFileDialog(#32770) 出现，填入补丁包路径并点「打开」关闭' $fdPatchOpen.Ok ("title=«$($fdPatchOpen.Title)» edit=«$($fdPatchOpen.EditName)»/aid=$($fdPatchOpen.EditAid) button=«$($fdPatchOpen.ButtonName)» set=$($fdPatchOpen.SetMethod) click=$($fdPatchOpen.ClickMethod)")
    $dPatchConfirm = Wait-Dialog $script:AppPid '补丁包已通过完整性校验' 20
    if ($dPatchConfirm) {
        [void](Save-DialogEvidence 'patch-import-confirm' $dPatchConfirm)
        $patchConfirmOk = ($dPatchConfirm.Title -match '导入汉化补丁包') -and ($dPatchConfirm.Message -match '补丁共 3 行，匹配当前项目 3 行；未匹配忽略 0 行') -and ($dPatchConfirm.Message -match '未译将被填充：2 条') -and ($dPatchConfirm.Message -match '已有译文不同、将被保留（默认 skipExisting）：1 条') -and ($dPatchConfirm.Message -match '已有译文与补丁相同（无需改动）：0 条') -and ($dPatchConfirm.Message -match '不会修改游戏文件') -and ($dPatchConfirm.CancelName -eq '取消')
        Check 'PATCH-IMPORT-03' '补丁导入预检确认框「导入汉化补丁包」：3/3 匹配、将填充 2 条、保留旧译 1 条、不改游戏文件、确定/取消' $patchConfirmOk ("title=«$($dPatchConfirm.Title)» ok=«$($dPatchConfirm.OkName)» cancel=«$($dPatchConfirm.CancelName)»")
        $clickedPatchOk = Invoke-DialogButton $dPatchConfirm 'Ok'
        Check 'PATCH-IMPORT-04' '点击确认框「确定」执行导入' $clickedPatchOk
        $dPatchImport = Wait-Dialog $script:AppPid '已导入汉化补丁：|导入汉化补丁包失败' 20
        if ($dPatchImport) {
            [void](Save-DialogEvidence 'patch-import-info' $dPatchImport)
            $patchImportMsgOk = ($dPatchImport.Message -match '已导入汉化补丁：补丁匹配 3/3 行') -and ($dPatchImport.Message -match '新填充 2 条、覆盖 0 条、保留已有 1 条、已相同 0 条') -and ($dPatchImport.Message -match '已保存到项目文件（未修改游戏文件）') -and ($dPatchImport.Message -match '写回游戏文件')
            Check 'PATCH-IMPORT-05' '导入完成 Info 框：新填充 2、覆盖 0、保留已有 1、已保存到项目文件（未修改游戏文件）' $patchImportMsgOk (($dPatchImport.Message -replace "`r?`n", ' / '))
            $closed2 = Invoke-DialogButton $dPatchImport 'Ok'
            Check 'PATCH-IMPORT-06' '点击 Info 框按钮关闭' $closed2 ("okName=«$($dPatchImport.OkName)»")
            [void](Wait-Until { @(Get-Dialogs $script:AppPid).Count -eq 0 } 8 150)
        } else { Check 'PATCH-IMPORT-05' '补丁导入完成 Info 框弹出' $false '未等到 Info 框' }
    } else { Check 'PATCH-IMPORT-03' '补丁导入预检确认框弹出' $false '未等到确认框' }

    $savedPatch = Wait-Until {
        $p = Read-JsonFile $script:ProjectPath
        if ($null -eq $p) { return $false }
        $m1 = @($p.Segments | Where-Object { $_.Id -eq 'ur-1' })[0]
        $m3 = @($p.Segments | Where-Object { $_.Id -eq 'ur-3' })[0]
        return ($m1.Translated -eq '旅行者，欢迎。' -and $m3.Translated -eq '竟能来到这里啊，勇者。')
    } 10 200
    $projAfterPatch = Read-JsonFile $script:ProjectPath
    [void](Save-Ev '03-after-patch-import-project.json' $projAfterPatch)
    $r1 = @($projAfterPatch.Segments | Where-Object { $_.Id -eq 'ur-1' })[0]
    $r2 = @($projAfterPatch.Segments | Where-Object { $_.Id -eq 'ur-2' })[0]
    $r3 = @($projAfterPatch.Segments | Where-Object { $_.Id -eq 'ur-3' })[0]
    Check 'PATCH-DATA-01' '隔离项目文件落盘：ur-1 空译→旅行者，欢迎。；ur-3 空译→竟能来到这里啊，勇者。；ur-2 旧译保留值 未被覆盖' ($savedPatch -and $r1.Translated -eq '旅行者，欢迎。' -and $r3.Translated -eq '竟能来到这里啊，勇者。' -and $r2.Translated -eq '旧译保留值') ("ur-1=«$($r1.Translated)»；ur-2=«$($r2.Translated)»；ur-3=«$($r3.Translated)»")
    $hashAfterImport = Get-DirHashes $script:GameDir
    [void](Save-Ev '03-game-hashes-after-import.json' $hashAfterImport)
    $gameSame = (($hashInitial.Keys | Sort-Object) -join ',') -eq (($hashAfterImport.Keys | Sort-Object) -join ',')
    if ($gameSame) { foreach ($k in $hashInitial.Keys) { if ($hashInitial[$k].sha256 -ne $hashAfterImport[$k].sha256) { $gameSame = $false } } }
    Check 'PATCH-DATA-02' '两次导入前后隔离游戏目录全部文件 SHA-256 完全一致（不改动游戏文件）' $gameSame ("files=$($hashInitial.Keys.Count)")
    $snapAfterAll = Save-Ui 's2-after-all-imports'
    Save-Screenshot 's2-after-all-imports'
} catch {
    Check 'S2-CRASH' '会话2执行异常' $false ($_.Exception.Message + ' @ ' + $_.ScriptStackTrace)
} finally {
    Stop-App 's2'
}
Flush-Results

# ===================== 4) 会话 3：重启持久化 + 单条译文编辑撤销 =====================
$oldValue = '旅行者，欢迎。'
$newValue = 'UI-EDIT-REPLACED-20261220'
try {
    Note '===== 会话3：重启验证持久化 + 真实编辑/撤销 ====='
    $loaded3 = Start-App 's3'
    Check 'UI-03' '应用重启成功，项目重新载入' $loaded3 ("pid=$($script:AppPid)")
    Start-Sleep -Milliseconds 600
    $snapS3 = Save-Ui 's3-restarted'
    Save-Screenshot 's3-restarted'
    $editVals = @($snapS3.edits | Where-Object { $_.helpText -match '可直接修改译文' })
    $restartEditsOk = ($editVals.Count -ge 3) -and (@($editVals | Where-Object { $_.value -eq '旅行者，欢迎。' }).Count -ge 1) -and (@($editVals | Where-Object { $_.value -eq '竟能来到这里啊，勇者。' }).Count -ge 1) -and (@($editVals | Where-Object { $_.value -eq '旧译保留值' }).Count -ge 1)
    Check 'RESTART-01' '重启后翻译列表 TextBox 读回补丁写入结果：旅行者，欢迎。/旧译保留值/竟能来到这里啊，勇者。' $restartEditsOk ("editors=" + (($editVals | ForEach-Object { '«' + $_.value + '»' }) -join ' ; '))
    $tmCheck3 = @($snapS3.checks | Where-Object { $_.name -match '启用翻译记忆' })
    $tmHelp3 = if ($tmCheck3.Count -gt 0) { [string]$tmCheck3[0].helpText } else { '' }
    $tmTexts3 = @($snapS3.texts | Where-Object { $_ -match '已存 4 条' })
    Note ("重启后 TM 状态：checkbox=" + ($tmCheck3 | ConvertTo-Json -Compress -Depth 4) + "；texts命中=" + ($tmTexts3 -join ' | '))
    $g3 = @(Read-JsonFile $script:GlossaryPath); $tm3 = Read-JsonFile $script:TmPath
    $tm3Count = if ($tm3 -and $tm3.Entries) { @($tm3.Entries).Count } else { 0 }
    Check 'RESTART-02' '重启后隔离数据仍在：glossary.json 4 条、translation-memory.json 4 条' ($g3.Count -eq 4 -and $tm3Count -eq 4) ("glossary=$($g3.Count)；tm=$tm3Count")

    # ---- 4a. 展开查找替换面板 ----
    Note '点击「查找替换…」展开校对面板'
    $btnExpand = Find-UiButton $script:MainWin '展开查找替换面板'
    $expOk = Invoke-UiButton $script:MainWin '展开查找替换面板'
    Start-Sleep -Milliseconds 500
    $snapExp = Save-Ui 's3-proofread-expanded'
    $undoBtnBefore = Get-ButtonState $snapExp '撤销上条编辑'
    Check 'EDIT-01' 'UIA 点击「查找替换…」展开面板，出现「撤销上条编辑」按钮且初始禁用' ($expOk -and $null -ne $undoBtnBefore -and (-not $undoBtnBefore.enabled)) ("enabled=" + $(if ($undoBtnBefore) { $undoBtnBefore.enabled } else { 'missing' }))

    # ---- 4b. 真实焦点 + 键盘输入修改第一行译文 ----
    $editors = @()
    foreach ($e in @($script:MainWin.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition))) {
        try {
            $ct = $e.Current.ControlType.ProgrammaticName -replace '^ControlType\.', ''
            if ($ct -eq 'Edit' -and ([string]$e.Current.HelpText) -match '可直接修改译文') {
                $editors += [pscustomobject]@{ El = $e; Top = $e.Current.BoundingRectangle.Top; Left = $e.Current.BoundingRectangle.Left; Value = (Get-ElValue $e); Off = [bool]$e.Current.IsOffscreen }
            }
        } catch { }
    }
    $editors = @($editors | Sort-Object Top, Left)
    Note ("找到译文编辑框 " + $editors.Count + " 个，第一行值=«" + $(if ($editors.Count -gt 0) { $editors[0].Value } else { '' }) + "»")
    if ($editors.Count -gt 0) {
        $first = $editors[0].El
        [void][UrNative]::SetForegroundWindow($script:MainHwnd)
        Start-Sleep -Milliseconds 250
        try { $first.SetFocus() } catch { Note ("  ! SetFocus 异常：" + $_.Exception.Message) }
        Start-Sleep -Milliseconds 350
        $valBeforeType = Get-ElValue $first
        [System.Windows.Forms.Clipboard]::SetText($newValue)
        [System.Windows.Forms.SendKeys]::SendWait('^a')
        Start-Sleep -Milliseconds 120
        [System.Windows.Forms.SendKeys]::SendWait('^v')
        Start-Sleep -Milliseconds 500
        $valAfterType = Get-ElValue $first
        Check 'EDIT-02' '第一行译文 TextBox 真实获得焦点，Ctrl+A/Ctrl+V 键盘输入新译文' ($valBeforeType -eq $oldValue -and $valAfterType -eq $newValue) ("before=«$valBeforeType» afterKey=«$valAfterType» target=«$newValue»")
        # 切换焦点失焦：聚焦搜索框
        $searchEl = $null
        foreach ($e in @($script:MainWin.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition))) {
            try {
                $ct = $e.Current.ControlType.ProgrammaticName -replace '^ControlType\.', ''
                if ($ct -eq 'Edit' -and [string]$e.Current.Name -eq '搜索原文或译文') { $searchEl = $e; break }
            } catch { }
        }
        if ($searchEl) { try { $searchEl.SetFocus() } catch { Note ("  ! 搜索框 SetFocus 异常：" + $_.Exception.Message) } } else { try { [System.Windows.Forms.SendKeys]::SendWait('{TAB}') } catch { } }
        Start-Sleep -Milliseconds 1600
        $snapAfterEdit = Save-Ui 's3-after-edit'
        Save-Screenshot 's3-after-edit'
        $diskAfterEdit = Read-JsonFile $script:ProjectPath
        $e1 = @($diskAfterEdit.Segments | Where-Object { $_.Id -eq 'ur-1' })[0]
        Check 'EDIT-03' '失焦触发保存：隔离项目文件 ur-1.Translated 变为键盘输入的新值' ($e1.Translated -eq $newValue) ("disk ur-1.Translated=«$($e1.Translated)»；ur-2=«" + (@($diskAfterEdit.Segments | Where-Object { $_.Id -eq 'ur-2' })[0].Translated) + "»")
        $editedVal = (@($snapAfterEdit.edits | Where-Object { $_.helpText -match '可直接修改译文' } | Sort-Object { [int]$_.top } | Select-Object -First 1)).value
        $undoBtnAfter = Get-ButtonState $snapAfterEdit '撤销上条编辑'
        $undoHint = @($snapAfterEdit.texts | Where-Object { $_ -match '撤销后：' })
        Check 'EDIT-04' '编辑后 UI：第一行显示新值，「撤销上条编辑」变为可用，面板显示撤销预览「撤销后：…」' ($editedVal -eq $newValue -and $null -ne $undoBtnAfter -and $undoBtnAfter.enabled -and $undoHint.Count -gt 0) ("row1=«$editedVal»；undoEnabled=" + $(if ($undoBtnAfter) { $undoBtnAfter.enabled } else { 'missing' }) + "；hint=«" + ($undoHint -join ' / ') + "»")

        # ---- 4c. 点击「撤销上条编辑」 ----
        Note '点击「撤销上条编辑」'
        $clickedUndo = Invoke-UiButton $script:MainWin '撤销上条编辑'
        $undone = Wait-Until {
            $p = Read-JsonFile $script:ProjectPath
            if ($null -eq $p) { return $false }
            return (@($p.Segments | Where-Object { $_.Id -eq 'ur-1' })[0].Translated -eq $oldValue)
        } 10 200
        Start-Sleep -Milliseconds 500
        $diskAfterUndo = Read-JsonFile $script:ProjectPath
        $u1 = @($diskAfterUndo.Segments | Where-Object { $_.Id -eq 'ur-1' })[0]
        $snapAfterUndo = Save-Ui 's3-after-undo'
        Save-Screenshot 's3-after-undo'
        $undoRow = (@($snapAfterUndo.edits | Where-Object { $_.helpText -match '可直接修改译文' } | Sort-Object { [int]$_.top } | Select-Object -First 1)).value
        $undoBtnFinal = Get-ButtonState $snapAfterUndo '撤销上条编辑'
        $undoTexts = @($snapAfterUndo.texts | Where-Object { $_ -match '撤销|已恢复|已撤销' })
        Check 'EDIT-05' 'UIA 点击「撤销上条编辑」成功' $clickedUndo
        Check 'EDIT-06' '撤销落盘：隔离项目文件 ur-1.Translated 恢复旧值「旅行者，欢迎。」（其余条目未变）' ($undone -and $u1.Translated -eq $oldValue -and (@($diskAfterUndo.Segments | Where-Object { $_.Id -eq 'ur-2' })[0].Translated -eq '旧译保留值') -and (@($diskAfterUndo.Segments | Where-Object { $_.Id -eq 'ur-3' })[0].Translated -eq '竟能来到这里啊，勇者。')) ("disk ur-1.Translated=«$($u1.Translated)»")
        Check 'EDIT-07' '撤销后 UI 第一行 TextBox 读回旧值「旅行者，欢迎。」' ($undoRow -eq $oldValue) ("row1=«$undoRow»；undoEnabled=" + $(if ($undoBtnFinal) { $undoBtnFinal.enabled } else { 'missing' }) + "；提示=" + (($undoTexts | Select-Object -First 4) -join ' / '))
    } else {
        Check 'EDIT-02' '找到译文编辑框' $false '未找到 HelpText 含「可直接修改译文」的 Edit'
    }
} catch {
    Check 'S3-CRASH' '会话3执行异常' $false ($_.Exception.Message + ' @ ' + $_.ScriptStackTrace)
} finally {
    Stop-App 's3'
}
Flush-Results

# 汇总
$all = @($script:Checks)
$passed = @($all | Where-Object { $_.ok }).Count
$failed = @($all | Where-Object { -not $_.ok }).Count
Write-Host ("===== 汇总：PASS=$passed FAIL=$failed TOTAL=$($all.Count)；证据目录=$($script:EvidenceDir)；审计目录=$($script:AuditRoot) =====")
