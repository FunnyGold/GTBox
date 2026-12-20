#requires -Version 5.1
<#
「重新翻译」真实 UI/UIA 验收（GTBox Debug + 隔离 GTBOX_DATA_DIR + 仅 127.0.0.1 假 Provider）
覆盖：
  A. 主夹具（5 条：s1/s2/s3 已有旧译、s4 未译、s5 已排除且有旧译）：
     - 翻译中心页、重新翻译按钮可见/Name/Label/36px、每行「选择此条」CheckBox；
     - 真实 UIA Toggle：勾 s1 →（1）、再勾 s2 →（2）、取消 s2 →（1）；
     - 真实鼠标点击按钮 → 确认框 → 取消：磁盘 SHA/全部字段不变、provider 0 新请求；
     - 再次点击 → 确定 → 完成摘要 → 只替换所选 s1，其余逐字段不变、备份文件 SHA=改前、provider 收到且仅收到 s1 原文；
     - 清空选择，搜索 RT-BETA-02 → 只重译 s2；切到「已翻译」筛选 → 只重译 s1/s2/s3，跳过已排除 s5 与未译 s4；
  B. 大夹具（3005 条：前 3000 未译、末尾 5 条已译，共用搜索标记 RT3000COMMON）：
     - 搜索后列表提示「当前匹配 3,005 条，列表仅显示前 3,000 条」；
     - 不勾选点重新翻译 → 确认框/实际只重译末尾 5 条（不受列表 3000 显示上限影响）；前 3000 仍空、逐字段不变。
不访问外网、不读取/不写入真实 GTBox 数据目录、不修改产品源码/版本号。
必须由 Windows PowerShell 5.1 -STA 运行：powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File run-retranslate-ui.ps1
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = 'E:\Downloads\DeepSeek\GTBox',
    [string]$RunId = '',
    [int]$FakeDelayMs = 120,
    [switch]$SkipBig,
    [switch]$KeepData
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
if (-not ('RtNative' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class RtNative {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int n);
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
    public static IntPtr[] TopWindows(int pid) {
        var list = new List<IntPtr>();
        EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == (uint)pid && IsWindowVisible(h)) list.Add(h); return true; }, IntPtr.Zero);
        return list.ToArray();
    }
    public static string TitleOf(IntPtr h) { var sb = new StringBuilder(512); GetWindowText(h, sb, sb.Capacity); return sb.ToString(); }
    public static bool ForceForeground(IntPtr h) {
        ShowWindow(h, 9); BringWindowToTop(h);
        // 模拟一次 Alt 轻按以解除前台锁（不输入文字、不改数据）
        keybd_event(0x12, 0, 0, UIntPtr.Zero); keybd_event(0x12, 0, 2, UIntPtr.Zero);
        return SetForegroundWindow(h);
    }
    public static void ClickAt(int x, int y) {
        SetCursorPos(x, y);
        System.Threading.Thread.Sleep(80);
        mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
        System.Threading.Thread.Sleep(55);
        mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
    }
}
'@
}
[void][RtNative]::SetProcessDPIAware()

$script:StartedAt = Get-Date
if (-not $RunId) { $RunId = 'run-' + $script:StartedAt.ToString('yyyyMMdd-HHmmss') }
$script:RepoRoot = [IO.Path]::GetFullPath($RepoRoot).TrimEnd('\')
$script:ToolDir = Join-Path $script:RepoRoot 'tools\quality-fixes-test\retranslate-ui'
$script:RunDir = Join-Path $script:ToolDir ('runs\' + $RunId)
$script:SnapDir = Join-Path $script:RunDir 'snapshots'
$script:DocsDir = Join-Path $script:RepoRoot 'docs\evidence'
$script:Exe = Join-Path $script:RepoRoot 'src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe'
$script:AppDir = Split-Path -Parent $script:Exe
$script:Dll = Join-Path $script:AppDir 'GTBox.dll'
$script:FakeLog = Join-Path $script:RunDir 'fake-provider.log'
$script:RawLog = Join-Path $script:RunDir 'raw.log'
$script:Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$script:Utf8Bom = New-Object System.Text.UTF8Encoding($true)
$script:Checks = New-Object System.Collections.ArrayList
$script:Proc = $null
$script:FakeProc = $null
$script:Root = $null
$script:Hwnd = [IntPtr]::Zero
$script:Checks | Out-Null
$script:Fatal = ''
foreach ($d in @($script:RunDir, $script:SnapDir, $script:DocsDir)) { if (-not (Test-Path -LiteralPath $d)) { [void](New-Item -ItemType Directory -Path $d -Force) } }
$script:LogWriter = New-Object System.IO.StreamWriter($script:RawLog, $false, $script:Utf8Bom)
$script:LogWriter.AutoFlush = $true

function Out-Line([string]$m) { $line = ('[{0}] {1}' -f (Get-Date).ToString('HH:mm:ss.fff'), $m); $script:LogWriter.WriteLine($line); Write-Host $line }
function Check([string]$id, [string]$desc, [bool]$ok, [string]$detail = '') {
    [void]$script:Checks.Add([ordered]@{ id = $id; desc = $desc; ok = $ok; detail = $detail; at = (Get-Date).ToString('o') })
    Out-Line ("[{0}] {1} {2} :: {3}" -f $(if ($ok) { 'PASS' } else { 'FAIL' }), $id, $desc, $detail)
}
function Get-Sha256([string]$path) { if (Test-Path -LiteralPath $path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() } else { '' } }
function Write-Utf8([string]$path, [string]$text, [bool]$bom = $false) {
    $dir = Split-Path -Parent $path; if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void](New-Item -ItemType Directory -Path $dir -Force) }
    [IO.File]::WriteAllText($path, $text, $(if ($bom) { $script:Utf8Bom } else { $script:Utf8NoBom }))
}
function Save-Json([string]$name, $obj) { Write-Utf8 (Join-Path $script:RunDir ('snapshots\' + $name + '.json')) (($obj | ConvertTo-Json -Depth 20) + "`n") $false }
function Wait-Until([scriptblock]$cond, [double]$timeoutSec = 10, [int]$pollMs = 100) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $timeoutSec) {
        try { if (& $cond) { return $true } } catch { }
        Start-Sleep -Milliseconds $pollMs
    }
    return $false
}
function Get-RectOf($el) {
    try {
        $b = $el.Current.BoundingRectangle
        if ([double]::IsInfinity($b.X) -or [double]::IsNaN($b.X) -or [double]::IsInfinity($b.Y) -or [double]::IsNaN($b.Y) -or [double]::IsInfinity($b.Width) -or [double]::IsNaN($b.Width) -or [double]::IsInfinity($b.Height) -or [double]::IsNaN($b.Height)) { return $null }
        return [pscustomobject]@{ x = [math]::Round($b.X, 2); y = [math]::Round($b.Y, 2); w = [math]::Round($b.Width, 2); h = [math]::Round($b.Height, 2) }
    } catch { return $null }
}
function Get-HwndRect([IntPtr]$h) {
    $r = New-Object RtNative+RECT
    if (-not [RtNative]::GetWindowRect($h, [ref]$r)) { return $null }
    return [pscustomobject]@{ x = $r.Left; y = $r.Top; w = ($r.Right - $r.Left); h = ($r.Bottom - $r.Top); right = $r.Right; bottom = $r.Bottom }
}
function Find-ByAid($Root, [string]$Aid) {
    try {
        $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Aid)
        return $Root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
    } catch { return $null }
}
function Get-DescByType($Root, $CtrlType) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, $CtrlType)
    try { return @($Root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)) } catch { return @() }
}
function Save-ScreenRect($rect, [string]$name) {
    try {
        if ($null -eq $rect) { throw 'rect=null' }
        $x = [int]$rect.x; $y = [int]$rect.y; $w = [int]$rect.w; $h = [int]$rect.h
        if ($w -le 0 -or $h -le 0 -or $w -gt 4000 -or $h -gt 3000) { throw "invalid rect ${w}x${h}" }
        $bmp = New-Object System.Drawing.Bitmap($w, $h)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($x, $y, 0, 0, (New-Object System.Drawing.Size($w, $h)))
        $g.Dispose()
        $p = Join-Path $script:DocsDir $name
        $bmp.Save($p, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
        Out-Line ("截图已保存：$p")
        return $p
    } catch { Out-Line ("截图失败（不影响 UIA/磁盘断言）：$name :: " + $_.Exception.Message); return '' }
}

# ---------------- UIA 控件读取 ----------------
function Get-TranslateRows($Root) {
    $list = Find-ByAid $Root 'TranslateListBox'
    if ($null -eq $list) { return @() }
    $itemCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
    $items = @($list.FindAll([System.Windows.Automation.TreeScope]::Children, $itemCond))
    $rows = @(); $i = 0
    foreach ($item in $items) {
        $all = @($item.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition))
        $cb = $null; $edit = $null; $orig = ''; $status = ''
        foreach ($e in $all) {
            try {
                $ct = [string]$e.Current.ControlType.ProgrammaticName
                if ($ct -eq 'ControlType.CheckBox' -and $null -eq $cb) { $cb = $e }
                elseif ($ct -eq 'ControlType.Edit' -and $null -eq $edit) { $edit = $e }
                elseif ($ct -eq 'ControlType.Text') {
                    $n = [string]$e.Current.Name
                    if ($n -match '^(已翻译|待翻译|失败|已跳过)$') { $status = $n }
                    elseif ($n.Length -gt 0 -and $orig.Length -eq 0 -and $n -notmatch '^\d+$') { $orig = $n }
                }
            } catch { }
        }
        $tv = '<无Edit>'; if ($null -ne $edit) { try { $tv = [string]$edit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { $tv = '<ValuePattern错误>' } }
        $ts = ''; $cbName = ''
        if ($null -ne $cb) { try { $cbName = [string]$cb.Current.Name; $ts = [string]$cb.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState } catch { } }
        $sel = $false
        try { $sel = [bool]$item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected } catch { }
        $rows += [pscustomobject]@{ index = $i; original = $orig; translated = $tv; status = $status; checkboxName = $cbName; toggleState = $ts; selected = $sel; rect = (Get-RectOf $item); item = $item; checkbox = $cb; edit = $edit }
        $i++
    }
    return @($rows)
}
function Convert-RowView($rows) {
    $out = @()
    foreach ($r in @($rows)) { $out += [ordered]@{ index = $r.index; original = $r.original; translated = $r.translated; status = $r.status; checkboxName = $r.checkboxName; toggleState = $r.toggleState; selected = $r.selected; rect = $r.rect } }
    return @($out)
}
function Get-RowByPrefix($rows, [string]$prefix) {
    foreach ($r in @($rows)) { if ($r.original.StartsWith($prefix, [StringComparison]::Ordinal)) { return $r } }
    return $null
}
function Get-RetranslateState($Root) {
    $btn = Find-ByAid $Root 'RetranslateButton'
    if ($null -eq $btn) { return $null }
    $label = ''; $labelAid = ''
    $texts = @(Get-DescByType $btn ([System.Windows.Automation.ControlType]::Text))
    if ($texts.Count -gt 0) { try { $label = [string]$texts[0].Current.Name; $labelAid = [string]$texts[0].Current.AutomationId } catch { } }
    $enabled = $false; $offscreen = $true
    try { $enabled = [bool]$btn.Current.IsEnabled; $offscreen = [bool]$btn.Current.IsOffscreen } catch { }
    return [pscustomobject]@{ name = [string]$btn.Current.Name; label = $label; labelAid = $labelAid; rect = (Get-RectOf $btn); enabled = $enabled; offscreen = $offscreen; el = $btn }
}
function Get-TranslateExtras($Root) {
    $hint = Find-ByAid $Root 'TranslateLimitHint'; $hintText = ''; $hintOff = $true
    if ($null -ne $hint) { try { $hintText = [string]$hint.Current.Name; $hintOff = [bool]$hint.Current.IsOffscreen } catch { } }
    $chips = [ordered]@{}
    foreach ($aid in @('TranslateAllChipText', 'TranslatePendingChipText', 'TranslateDoneChipText', 'TranslateFailedChipText')) {
        $el = Find-ByAid $Root $aid
        if ($null -ne $el) { try { $chips[$aid] = [string]$el.Current.Name } catch { $chips[$aid] = '<ERR>' } } else { $chips[$aid] = '<缺失>' }
    }
    $sb = Find-ByAid $Root 'TranslateSearchBox'; $search = ''
    if ($null -ne $sb) { try { $search = [string]$sb.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { } }
    return [pscustomobject]@{ limitHintText = $hintText; limitHintOffscreen = $hintOff; chips = $chips; search = $search }
}
function Invoke-MouseClick([IntPtr]$hwnd, $rect, [string]$label = '') {
    if ($null -eq $rect) { throw "点击目标 $label 矩形为空" }
    [void][RtNative]::ForceForeground($hwnd)
    Start-Sleep -Milliseconds 220
    $fg = [RtNative]::GetForegroundWindow()
    $x = [int]($rect.x + $rect.w / 2); $y = [int]($rect.y + $rect.h / 2)
    [RtNative]::ClickAt($x, $y)
    Start-Sleep -Milliseconds 140
    $fgOk = ($fg -eq $hwnd)
    Out-Line ("鼠标点击 $label @ ($x,$y)，目标hwnd=0x$($hwnd.ToInt64().ToString('X'))，前台hwnd=0x$($fg.ToInt64().ToString('X'))，前台匹配=$fgOk")
    if (-not $fgOk) {
        # 再尝试一次激活
        [void][RtNative]::ForceForeground($hwnd); Start-Sleep -Milliseconds 250
        $fg2 = [RtNative]::GetForegroundWindow()
        if ($fg2 -eq $hwnd) { [RtNative]::ClickAt($x, $y); Start-Sleep -Milliseconds 160; Out-Line "二次激活成功后重新点击 $label" }
    }
    return $fgOk
}
function Set-SearchText([string]$text) {
    $sb = Find-ByAid $script:Root 'TranslateSearchBox'
    if ($null -eq $sb) { throw '找不到搜索框 TranslateSearchBox' }
    $vp = $sb.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
    $vp.SetValue($text)
    Out-Line ("搜索框 UIA ValuePattern.SetValue(«$text»)")
}
function Click-Chip([string]$aid) {
    $tb = Find-ByAid $script:Root $aid
    if ($null -eq $tb) { throw "找不到筛选标签 $aid" }
    $walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
    $p = $tb; $btn = $null
    for ($i = 0; $i -lt 8; $i++) {
        $p = $walker.GetParent($p); if ($null -eq $p) { break }
        if ([string]$p.Current.ControlType.ProgrammaticName -eq 'ControlType.Button') { $btn = $p; break }
    }
    if ($null -eq $btn) { throw "找不到 $aid 的按钮祖先" }
    $r = Get-RectOf $btn
    Out-Line ("筛选按钮 $aid 的 Button 矩形：x=$($r.x) y=$($r.y) w=$($r.w) h=$($r.h)")
    [void](Invoke-MouseClick $script:Hwnd $r "筛选按钮 $aid")
}
function Toggle-Row([string]$prefix, [string]$wantState) {
    $rows = @(Get-TranslateRows $script:Root)
    $row = Get-RowByPrefix $rows $prefix
    if ($null -eq $row -or $null -eq $row.checkbox) { throw "找不到行 $prefix 的「选择此条」CheckBox" }
    $tp = $row.checkbox.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
    $before = $row.toggleState
    $tp.Toggle()
    $seen = ''
    for ($i = 0; $i -lt 40; $i++) {
        try { $seen = [string]$tp.Current.ToggleState } catch { }
        if ($seen -eq $wantState) { break }
        Start-Sleep -Milliseconds 70
    }
    Start-Sleep -Milliseconds 160
    try { $seen = [string]$tp.Current.ToggleState } catch { }
    Out-Line ("TogglePattern.Toggle() 行 $prefix：「选择此条」ToggleState $before → $seen（期望 $wantState）")
    return ($seen -eq $wantState)
}

# ---------------- ThemedDialog 读取/点击 ----------------
function Get-DlgInfo($dlg) {
    $texts = @(); $btns = @()
    $all = @($dlg.root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition))
    foreach ($e in $all) {
        try {
            $ct = [string]$e.Current.ControlType.ProgrammaticName; $n = [string]$e.Current.Name
            if ($ct -eq 'ControlType.Text' -and $n.Length -gt 0) { $texts += $n }
            elseif ($ct -eq 'ControlType.Button' -and $n.Length -gt 0) { $btns += $n }
        } catch { }
    }
    $msg = ''
    if ($texts.Count -gt 0) { $msg = [string]($texts | Sort-Object Length -Descending | Select-Object -First 1) }
    return [pscustomobject]@{ hwnd = $dlg.hwnd; title = [RtNative]::TitleOf($dlg.hwnd); texts = @($texts); buttons = @($btns); message = $msg; rect = (Get-HwndRect $dlg.hwnd) }
}
function Find-Dialog([double]$timeoutSec = 15) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $timeoutSec) {
        try {
            if ($null -ne $script:Proc -and -not $script:Proc.HasExited) {
                foreach ($h in @([RtNative]::TopWindows($script:Proc.Id))) {
                    if ($h -eq $script:Hwnd -or $h -eq [IntPtr]::Zero) { continue }
                    try {
                        $root = [System.Windows.Automation.AutomationElement]::FromHandle($h)
                        $btnCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
                        $btns = @($root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $btnCond))
                        if ($btns.Count -gt 0) { return [pscustomobject]@{ hwnd = $h; root = $root } }
                    } catch { }
                }
            }
        } catch { }
        Start-Sleep -Milliseconds 100
    }
    return $null
}
function Click-DialogButton($dlg, [string]$name) {
    $btn = $null
    $btnCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
    foreach ($b in @($dlg.root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $btnCond))) {
        try { if ([string]$b.Current.Name -eq $name) { $btn = $b; break } } catch { }
    }
    if ($null -eq $btn) { throw "对话框没有按钮 «$name»" }
    $r = Get-RectOf $btn
    [void](Invoke-MouseClick $dlg.hwnd $r "对话框按钮«$name»")
    $gone = Wait-Until { return (@([RtNative]::TopWindows($script:Proc.Id)) -notcontains $dlg.hwnd) } 4 90
    Out-Line ("点击对话框按钮«$name»后对话框 hwnd=0x$($dlg.hwnd.ToInt64().ToString('X')) 已关闭=$gone")
    return $gone
}
function Wait-AppIdle([double]$timeoutSec = 15) {
    $ok = Wait-Until {
        if ($script:Proc.HasExited) { return $false }
        $st = Get-RetranslateState $script:Root
        if ($null -eq $st -or -not $st.enabled) { return $false }
        $others = @([RtNative]::TopWindows($script:Proc.Id) | Where-Object { $_ -ne $script:Hwnd })
        return ($others.Count -eq 0)
    } $timeoutSec 150
    return $ok
}

# ---------------- 假 Provider 日志 ----------------
function Read-SharedLines([string]$path) {
    $lines = @(); if (-not (Test-Path -LiteralPath $path)) { return @() }
    $fs = $null; $sr = $null
    try {
        $fs = New-Object IO.FileStream($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, ([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
        $sr = New-Object IO.StreamReader($fs, [Text.Encoding]::UTF8)
        while ($null -ne ($ln = $sr.ReadLine())) { $lines += $ln }
    } catch { } finally { if ($sr) { $sr.Dispose() }; if ($fs) { $fs.Dispose() } }
    return @($lines)
}
function Get-ProviderEvents {
    $ev = @()
    if (Test-Path -LiteralPath $script:FakeLog) {
        foreach ($line in @(Read-SharedLines $script:FakeLog)) {
            if ([string]::IsNullOrWhiteSpace($line)) { continue }
            try { $ev += ($line | ConvertFrom-Json) } catch { }
        }
    }
    return @($ev)
}
function Get-ProviderRequests { return @(Get-ProviderEvents | Where-Object { $_.type -eq 'request' }) }
function Get-NewRequests([int]$afterSeq) { return @(Get-ProviderRequests | Where-Object { [int]$_.seq -gt $afterSeq } | Sort-Object seq) }
function Get-MaxSeq { $r = @(Get-ProviderRequests); if ($r.Count -eq 0) { return 0 }; return [int](($r | Measure-Object -Property seq -Maximum).Maximum) }

# ---------------- 磁盘项目读取/比较 ----------------
function Read-DiskProject([string]$dataDir, [string]$gameId) {
    $p = Join-Path $dataDir ('projects\' + $gameId + '.project.json')
    return (Get-Content -LiteralPath $p -Raw -Encoding UTF8 | ConvertFrom-Json)
}
function J($v) { return ($v | ConvertTo-Json -Depth 12 -Compress) }
function Get-SegmentObjDiff($b, $a) {
    if ($null -eq $b -or $null -eq $a) { return @('条目对象缺失') }
    if ((J $b) -ceq (J $a)) { return @() }
    $names = @($b.PSObject.Properties.Name) + @($a.PSObject.Properties.Name | Where-Object { $b.PSObject.Properties.Name -notcontains $_ })
    $diffs = @()
    foreach ($p in ($names | Select-Object -Unique)) {
        $bv = if ($b.PSObject.Properties.Name -contains $p) { J $b.$p } else { '<缺失>' }
        $av = if ($a.PSObject.Properties.Name -contains $p) { J $a.$p } else { '<缺失>' }
        if ($bv -cne $av) { $diffs += ("{0}: {1} -> {2}" -f $p, $bv, $av) }
    }
    return @($diffs)
}
function Get-SegmentDiff($beforeProj, $afterProj, [string]$segId) {
    $b = @($beforeProj.Segments | Where-Object { $_.Id -eq $segId })[0]
    $a = @($afterProj.Segments | Where-Object { $_.Id -eq $segId })[0]
    if ($null -eq $b -or $null -eq $a) { return @("条目 $segId 在 before 或 after 中缺失") }
    return @(Get-SegmentObjDiff $b $a)
}
function Get-RootOtherDiff($beforeProj, $afterProj) {
    $names = @($beforeProj.PSObject.Properties.Name) + @($afterProj.PSObject.Properties.Name | Where-Object { $beforeProj.PSObject.Properties.Name -notcontains $_ })
    $diffs = @()
    foreach ($p in ($names | Select-Object -Unique)) {
        if ($p -eq 'Revision' -or $p -eq 'UpdatedAt' -or $p -eq 'Segments') { continue }
        $bv = if ($beforeProj.PSObject.Properties.Name -contains $p) { J $beforeProj.$p } else { '<缺失>' }
        $av = if ($afterProj.PSObject.Properties.Name -contains $p) { J $afterProj.$p } else { '<缺失>' }
        if ($bv -cne $av) { $diffs += ("{0}: {1} -> {2}" -f $p, $bv, $av) }
    }
    return @($diffs)
}
function Get-ExpectedTexts($afterProj, [string[]]$ids) {
    $out = @()
    foreach ($id in $ids) { $s = @($afterProj.Segments | Where-Object { $_.Id -eq $id })[0]; $out += [string]$s.Original }
    return @($out | Sort-Object)
}
function Get-RequestTexts($requests) {
    $out = @()
    foreach ($q in @($requests)) { foreach ($t in @($q.texts)) { $out += [string]$t } }
    return @($out | Sort-Object)
}
function Get-BakList([string]$projectsDir) { return @(Get-ChildItem -LiteralPath $projectsDir -Filter '*.bak-retranslate-*' -File -ErrorAction SilentlyContinue | Sort-Object Name) }
function Get-AppLogErrors([string]$dataDir) {
    $logs = Join-Path $dataDir 'logs'; $hits = @()
    if (Test-Path -LiteralPath $logs) {
        foreach ($f in @(Get-ChildItem -LiteralPath $logs -File -ErrorAction SilentlyContinue)) {
            try {
                foreach ($ln in @(Read-SharedLines $f.FullName)) {
                    if ($ln -match '\[(ERR|ERROR|FTL|FATAL)\]') { $hits += ($f.Name + ': ' + $ln.Substring(0, [math]::Min(260, $ln.Length))) }
                }
            } catch { }
        }
    }
    return @($hits)
}

# ---------------- 判断 UI 越界/重叠（翻译中心当前页可见按钮） ----------------
function Get-OverflowInfo($Root) {
    $winRect = Get-HwndRect $script:Hwnd
    $buttons = @(Get-DescByType $Root ([System.Windows.Automation.ControlType]::Button))
    $visible = @(); $outside = @(); $overlapPairs = @(); $ys = @()
    foreach ($b in $buttons) {
        try {
            if ([bool]$b.Current.IsOffscreen) { continue }
            $r = Get-RectOf $b; if ($null -eq $r -or $r.w -le 0 -or $r.h -le 0) { continue }
            $name = [string]$b.Current.Name
            $view = [pscustomobject]@{ name = $name; rect = $r; x = $r.x; y = $r.y; w = $r.w; h = $r.h }
            $visible += $view
            if ($r.x -lt ($winRect.x - 0.5) -or $r.y -lt ($winRect.y - 0.5) -or ($r.x + $r.w) -gt ($winRect.right + 0.5) -or ($r.y + $r.h) -gt ($winRect.bottom + 0.5)) { $outside += $view }
        } catch { }
    }
    return [pscustomobject]@{ winRect = $winRect; visibleButtons = @($visible); outsideButtons = @($outside) }
}
function Seed-Settings([string]$dataDir, [int]$port, [string]$lastGameId) {
    foreach ($sub in @('projects', 'backups', 'logs', 'tmp', 'covers', 'save-backups', 'save-edits', 'games\rttest')) { [void](New-Item -ItemType Directory -Path (Join-Path $dataDir $sub) -Force) }
    $template = 'E:\Downloads\DeepSeek\gtbox-audit-20261218\queue-ui-selftest-iso\settings.json'
    if (-not (Test-Path -LiteralPath $template)) { $template = Join-Path $script:RepoRoot 'tools\clipboard-translate-test\work\data\settings.json' }
    if (-not (Test-Path -LiteralPath $template)) { throw "找不到 settings 模板：$template" }
    $settings = Get-Content -LiteralPath $template -Raw -Encoding UTF8 | ConvertFrom-Json
    $patch = [ordered]@{
        ProviderId = 'openai'; SourceLang = 'ja'; TargetLang = 'zh-CN'; UpdateAutoCheck = $false; UpdateFeedUrl = ''
        AutoCoverOnLaunch = $false; AutoScanGlossary = $false; LastGameId = $lastGameId; UseGlossary = $false
        CacheEnabled = $false; ContextScope = 'off'; WindowWidth = 1320; WindowHeight = 840
        FallbackProviderIds = @(); FallbackAllowPaidProviders = $false; Concurrency = 1; BatchOverride = 1; TimeoutSeconds = 20
        AutoApplyAfterQueue = $false; UsageBudgetTokens = 0; RetryCount = 0; InstallRuntimePlugin = $false
    }
    foreach ($k in $patch.Keys) { $settings | Add-Member -NotePropertyName $k -NotePropertyValue $patch[$k] -Force }
    foreach ($p in @($settings.Providers)) {
        if ($p.Id -eq 'openai') { $p.Enabled = $true; $p.ApiKey = 'sk-local-fake-not-a-secret'; $p.BaseUrl = ("http://127.0.0.1:{0}/v1" -f $port); $p.Model = 'fake-retranslate-model'; $p.DisableThinking = $false }
        else { $p.Enabled = $false; $p.ApiKey = ''; if ($p.Id -eq 'echo') { $p.BaseUrl = ''; $p.Model = '' } }
    }
    Write-Utf8 (Join-Path $dataDir 'settings.json') (($settings | ConvertTo-Json -Depth 12) + "`n") $false
    $nowMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
    $gameDir = Join-Path $dataDir 'games\rttest'
    $lib = @([ordered]@{
        Id = $lastGameId; ExePath = (Join-Path $gameDir 'Game.exe'); RootDir = $gameDir; EngineId = 'mv'; EngineName = 'RPG Maker MV'
        Title = '重新翻译 UIA 隔离验收'; TitleTranslated = ''; CoverPath = ''; AddedAt = $nowMs; LastLaunchAt = 0; Notes = 'retranslate-ui isolated fixture'; Favorite = $false; Hidden = $false; RunInJapanese = $false; TagIds = @()
    })
    Write-Utf8 (Join-Path $dataDir 'library.json') ((ConvertTo-Json -InputObject ([object[]]$lib) -Depth 8) + "`n") $false
    Write-Utf8 (Join-Path $dataDir 'glossary.json') "[]`n" $false
    Write-Utf8 (Join-Path $dataDir 'tags.json') "[]`n" $false
    return $template
}
function New-ProjectFile([string]$dataDir, [string]$gameId, [string]$title, $segments, [long]$revision, [long]$updatedAt, [long]$createdAt) {
    $proj = [ordered]@{
        LastPatchBackupId = $null; GameId = $gameId; GameTitle = $title; EngineId = 'mv'; SourceLang = 'ja'; TargetLang = 'zh-CN'; ProviderId = 'openai'
        CreatedAt = $createdAt; UpdatedAt = $updatedAt; Revision = $revision; Segments = @($segments)
    }
    $json = ConvertTo-Json -InputObject $proj -Depth 12
    $path = Join-Path $dataDir ('projects\' + $gameId + '.project.json')
    Write-Utf8 $path ($json + "`n") $false
    return $path
}
function New-Seg([string]$id, [string]$original, [string]$translated, [bool]$excluded = $false) {
    return [ordered]@{ Id = $id; File = 'www/data/Map001.json'; Locator = ('events[1].pages[0].list[0].parameters[1]#' + $id); Original = $original; Translated = $translated; Kind = 'message'; Speaker = ''; Excluded = $excluded; Failed = $false; Error = '' }
}
function Start-TestApp([string]$dataDir, [int]$timeoutSec = 45) {
    $env:GTBOX_DATA_DIR = $dataDir; $env:GTBOX_NEWFRONT_PAGE = '1'
    try { $script:Proc = Start-Process -FilePath $script:Exe -WorkingDirectory $script:AppDir -PassThru }
    finally { Remove-Item Env:\GTBOX_DATA_DIR -ErrorAction SilentlyContinue; Remove-Item Env:\GTBOX_NEWFRONT_PAGE -ErrorAction SilentlyContinue }
    $script:Hwnd = [IntPtr]::Zero; $script:Root = $null
    $sw = [Diagnostics.Stopwatch]::StartNew(); $found = $false
    while ($sw.Elapsed.TotalSeconds -lt $timeoutSec) {
        try {
            if ($script:Proc.HasExited) { break }
            $h = $script:Proc.MainWindowHandle
            if ($h -eq [IntPtr]::Zero) { $script:Proc.Refresh(); $h = $script:Proc.MainWindowHandle }
            if ($h -ne [IntPtr]::Zero) {
                $root = [System.Windows.Automation.AutomationElement]::FromHandle($h)
                $btn = Find-ByAid $root 'RetranslateButton'
                if ($null -ne $btn) {
                    $rows = @(Get-TranslateRows $root)
                    if ($rows.Count -gt 0) { $script:Root = $root; $script:Hwnd = $h; $found = $true; break }
                }
            }
        } catch { }
        Start-Sleep -Milliseconds 250
    }
    if (-not $found) { throw "主窗口/翻译列表未在 $timeoutSec 秒内就绪（HasExited=$($script:Proc.HasExited)）" }
    [void][RtNative]::ForceForeground($script:Hwnd); Start-Sleep -Milliseconds 450
    Out-Line ("应用已就绪：GTBOX_DATA_DIR=$dataDir；pid=$($script:Proc.Id)；hwnd=0x$($script:Hwnd.ToInt64().ToString('X'))；窗口标题=«$([RtNative]::TitleOf($script:Hwnd))»；主窗矩形=" + (Get-HwndRect $script:Hwnd | ConvertTo-Json -Compress))
    return $found
}
function Stop-TestApp {
    if ($null -eq $script:Proc) { return }
    try {
        if (-not $script:Proc.HasExited) {
            [void]$script:Proc.CloseMainWindow()
            $exited = $script:Proc.WaitForExit(8000)
            if (-not $exited) { Out-Line ("CloseMainWindow 8s 未退出，强制结束本次启动的 pid=$($script:Proc.Id)"); Stop-Process -Id $script:Proc.Id -Force -ErrorAction SilentlyContinue; [void]$script:Proc.WaitForExit(3000) }
            else { Out-Line ("已关闭本次启动的 GTBox pid=$($script:Proc.Id)，exitCode=$($script:Proc.ExitCode)") }
        }
    } catch { Out-Line ("关闭进程异常：" + $_.Exception.Message) }
    try { $script:Proc.Dispose() } catch { }
    $script:Proc = $null
}

$exitCode = 1
try {
    Out-Line '==================== GTBox「重新翻译」真实 UI/UIA 验收 ===================='
    Out-Line ("开始：{0}；RunId={1}；PowerShell={2}；STA={3}" -f $script:StartedAt.ToString('yyyy-MM-dd HH:mm:ss.fff zzz'), $RunId, $PSVersionTable.PSVersion, [System.Threading.Thread]::CurrentThread.GetApartmentState())
    if (-not (Test-Path -LiteralPath $script:Exe)) { throw "找不到 Debug 构建：$($script:Exe)" }
    $pre = [ordered]@{ exeSha = (Get-Sha256 $script:Exe); dllSha = (Get-Sha256 $script:Dll); exeMtime = (Get-Item -LiteralPath $script:Exe).LastWriteTime.ToString('o'); dllMtime = (Get-Item -LiteralPath $script:Dll).LastWriteTime.ToString('o'); exeV = [string](Get-Item -LiteralPath $script:Exe).VersionInfo.ProductVersion; dllV = [string](Get-Item -LiteralPath $script:Dll).VersionInfo.ProductVersion }
    Out-Line ("被测 Debug：$($script:Exe)；ProductVersion=$($pre.exeV)；mtime=$($pre.exeMtime)；SHA256=$($pre.exeSha)")
    Out-Line ("被测 GTBox.dll：ProductVersion=$($pre.dllV)；mtime=$($pre.dllMtime)；SHA256=$($pre.dllSha)")
    $fakeDll = Join-Path $script:ToolDir 'fake-provider\bin\Debug\net10.0\FakeRetranslateProvider.dll'
    if (-not (Test-Path -LiteralPath $fakeDll)) {
        Out-Line '未找到已编译假 Provider，执行 dotnet build（仅写入本工具目录）…'
        $bout = & dotnet build (Join-Path $script:ToolDir 'fake-provider\FakeProvider.csproj') -c Debug -v q --nologo 2>&1 | Out-String
        Write-Utf8 (Join-Path $script:RunDir 'fake-provider-build.log') $bout
        if (-not (Test-Path -LiteralPath $fakeDll)) { throw '假 Provider 构建失败' }
    }
    $tcp = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, 0); $tcp.Start(); $port = ([System.Net.IPEndPoint]$tcp.LocalEndpoint).Port; $tcp.Stop()
    $readyFile = Join-Path $script:RunDir 'fake-provider-ready.txt'
    if (Test-Path -LiteralPath $readyFile) { Remove-Item -LiteralPath $readyFile -Force }
    $dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty Source); if (-not $dotnet) { $dotnet = 'dotnet' }
    $script:FakeProc = Start-Process -FilePath $dotnet -ArgumentList @($fakeDll, '--port', "$port", '--delay', "$FakeDelayMs", '--log', $script:FakeLog, '--ready', $readyFile) -PassThru -WindowStyle Hidden
    $ready = Wait-Until { return (Test-Path -LiteralPath $readyFile) } 15 120
    if (-not $ready) { throw '假 Provider 未就绪' }
    Out-Line ("假 Provider 就绪：监听 http://127.0.0.1:$port/v1（仅回环）；pid=$($script:FakeProc.Id)；delay=${FakeDelayMs}ms；日志=$($script:FakeLog)")

    # ==================== A. 主夹具 5 条 ====================
    $gameId = 'rtui-main'
    $dataMain = Join-Path $script:RunDir 'data-main'
    if (Test-Path -LiteralPath $dataMain) { Remove-Item -LiteralPath $dataMain -Recurse -Force }
    $tpl = Seed-Settings $dataMain $port $gameId
    $past = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() - 3600000
    $orig1 = 'RT-ALPHA-01：已译第一行，旧译文是错误内容。'
    $orig2 = 'RT-BETA-02：已译第二行，搜索只应命中这一行。'
    $orig3 = 'RT-GAMMA-03：已译第三行，未勾选时必须保持旧译文。'
    $orig4 = 'RT-DELTA-04：尚未翻译的一行，重译必须跳过。'
    $orig5 = 'RT-OMIT-05：已排除且有旧译文的一行，重译必须跳过。'
    $old1 = '旧误译一：错误老译文（应被新译替换）'
    $old2 = '旧误译二：错误老译文（应被新译替换）'
    $old3 = '旧译文三：未选中，必须逐字段保持'
    $old5 = '排除项旧译：已排除，即使有译文也不应被重译'
    $segsMain = @(
        (New-Seg 's1' $orig1 $old1 $false),
        (New-Seg 's2' $orig2 $old2 $false),
        (New-Seg 's3' $orig3 $old3 $false),
        (New-Seg 's4' $orig4 '' $false),
        (New-Seg 's5' $orig5 $old5 $true)
    )
    $mainProjPath = New-ProjectFile $dataMain $gameId '重新翻译 UIA 主夹具（隔离）' $segsMain 7 $past ($past - 1000)
    $projectsMain = Join-Path $dataMain 'projects'
    $cur = Read-DiskProject $dataMain $gameId
    $curSha = Get-Sha256 $mainProjPath
    Out-Line ("主夹具项目：$mainProjPath；SHA256=$curSha；Revision=$($cur.Revision)；UpdatedAt=$($cur.UpdatedAt)；settings模板=$tpl")
    Check 'RTUI-01' '隔离夹具与仅回环假 Provider 就绪（5 条：3 普通已译 + 1 未译 + 1 已排除已译；空/假 Key，未读取真实数据）' ($ready -and ((Get-Content -LiteralPath (Join-Path $dataMain 'settings.json') -Raw -Encoding UTF8) -match ('127\.0\.0\.1:' + $port))) ("port=$port；dataDir=$dataMain；projectSha=$curSha；Revision=$($cur.Revision)；fakeReady=$ready")
    Save-Json 'A00-initial-disk' $cur

    [void](Start-TestApp $dataMain 45)
    [void](Wait-AppIdle 15)
    Out-Line '---------- A1. 翻译中心初始状态 ----------'
    $btn0 = Get-RetranslateState $script:Root
    $rows0 = @(Get-TranslateRows $script:Root)
    $extras0 = Get-TranslateExtras $script:Root
    Save-Json 'A01-initial-ui' ([ordered]@{ button = [ordered]@{ name = $btn0.name; label = $btn0.label; labelAid = $btn0.labelAid; rect = $btn0.rect; enabled = $btn0.enabled; offscreen = $btn0.offscreen }; rows = @(Convert-RowView $rows0); extras = $extras0 })
    Out-Line ("按钮：Name=«$($btn0.name)» Label=«$($btn0.label)»（LabelAid=«$($btn0.labelAid)»） rect=$($btn0.rect.x),$($btn0.rect.y) $($btn0.rect.w)x$($btn0.rect.h) enabled=$($btn0.enabled) offscreen=$($btn0.offscreen)")
    foreach ($r in $rows0) { Out-Line ("  行[$($r.index)] «$($r.original)» → «$($r.translated)» 状态=«$($r.status)» CheckBoxName=«$($r.checkboxName)» Toggle=$($r.toggleState) selected=$($r.selected)") }
    Out-Line ("筛选标签：" + (($extras0.chips.GetEnumerator() | ForEach-Object { $_.Key + '=«' + $_.Value + '»' }) -join '；'))
    $winR = Get-HwndRect $script:Hwnd
    $btnInWin = ($null -ne $btn0)
    $inWin = ($null -ne $btn0.rect -and $btn0.rect.x -ge $winR.x -and $btn0.rect.y -ge $winR.y -and ($btn0.rect.x + $btn0.rect.w) -le ($winR.right + 0.5) -and ($btn0.rect.y + $btn0.rect.h) -le ($winR.bottom + 0.5))
    $heightOk = ($null -ne $btn0.rect) -and ([math]::Abs($btn0.rect.h - 36) -le 0.6)
    Check 'RTUI-02' '翻译中心页可见并定位 RetranslateButton：初始 Name=重新翻译、Label=重新翻译…、enabled、不在屏外、在主窗内、高度 36px' ($btnInWin -and $inWin -and $btn0.enabled -and (-not $btn0.offscreen) -and $heightOk -and ($btn0.name -ceq '重新翻译') -and ($btn0.label -ceq '重新翻译…')) ("Name=«$($btn0.name)»；Label=«$($btn0.label)»；rectH=$($btn0.rect.h)；在主窗内=$inWin；主窗 rect=$($winR.x),$($winR.y) $($winR.w)x$($winR.h)；offscreen=$($btn0.offscreen)")
    $cbOk = ($rows0.Count -eq 5)
    foreach ($r in $rows0) { if (-not ($r.checkboxName -ceq '选择此条' -and $r.toggleState -eq 'Off' -and (-not $r.selected))) { $cbOk = $false } }
    $s4row = Get-RowByPrefix $rows0 'RT-DELTA-04'
    $textsOk = ($rows0.Count -eq 5) -and ((Get-RowByPrefix $rows0 'RT-ALPHA-01').translated -ceq $old1) -and ((Get-RowByPrefix $rows0 'RT-BETA-02').translated -ceq $old2) -and ((Get-RowByPrefix $rows0 'RT-GAMMA-03').translated -ceq $old3) -and ($null -ne $s4row) -and ($s4row.translated -eq '') -and ($s4row.status -eq '待翻译') -and ((Get-RowByPrefix $rows0 'RT-OMIT-05').translated -ceq $old5)
    Check 'RTUI-03' '翻译列表 5 行各有「选择此条」CheckBox（初始 Off/未选中）；原文与旧译文/未译空值/状态显示正确' ($cbOk -and $textsOk) ("行数=$($rows0.Count)；全部 CheckBox Name=选择此条 且 Off=$cbOk；译文/状态与夹具一致=$textsOk；s4 状态=«$($s4row.status)» 译文=«$($s4row.translated)»")
    [void](Save-ScreenRect $winR 'retranslate-ui-initial.png')

    Out-Line '---------- A2. 勾选多选与按钮计数 ----------'
    $t1 = Toggle-Row 'RT-ALPHA-01' 'On'; Start-Sleep -Milliseconds 220
    $btn1 = Get-RetranslateState $script:Root; $rows1 = @(Get-TranslateRows $script:Root); $r1s1 = Get-RowByPrefix $rows1 'RT-ALPHA-01'
    Save-Json 'A02-selected-1' ([ordered]@{ button = [ordered]@{ name = $btn1.name; label = $btn1.label; rect = $btn1.rect }; rows = @(Convert-RowView $rows1) })
    Out-Line ("勾 s1 后按钮：Name=«$($btn1.name)» Label=«$($btn1.label)» h=$($btn1.rect.h)；s1 Toggle=$($r1s1.toggleState) selected=$($r1s1.selected)")
    Check 'RTUI-04' '真实 UIA Toggle 勾选 s1 →「选择此条」On、行 IsSelected=True、按钮 Name/Label 同步为「重新翻译所选（1）」、高度仍 36px' ($t1 -and ($r1s1.toggleState -eq 'On') -and $r1s1.selected -and ($btn1.name -ceq '重新翻译所选（1）') -and ($btn1.label -ceq '重新翻译所选（1）') -and ([math]::Abs($btn1.rect.h - 36) -le 0.6)) ("Toggle成功=$t1；Name=«$($btn1.name)»；Label=«$($btn1.label)»；rectH=$($btn1.rect.h)")
    [void](Save-ScreenRect (Get-HwndRect $script:Hwnd) 'retranslate-ui-selected-1.png')
    $t2 = Toggle-Row 'RT-BETA-02' 'On'; Start-Sleep -Milliseconds 220
    $btn2 = Get-RetranslateState $script:Root; $rows2 = @(Get-TranslateRows $script:Root)
    Out-Line ("再勾 s2 后按钮：Name=«$($btn2.name)» Label=«$($btn2.label)»；s1=$((Get-RowByPrefix $rows2 'RT-ALPHA-01').toggleState)/selected=$((Get-RowByPrefix $rows2 'RT-ALPHA-01').selected)；s2=$((Get-RowByPrefix $rows2 'RT-BETA-02').toggleState)/selected=$((Get-RowByPrefix $rows2 'RT-BETA-02').selected)")
    Check 'RTUI-05' '继续勾选 s2 后为多选状态（s1、s2 均 On 且已选中），按钮变为「重新翻译所选（2）」' ($t2 -and ((Get-RowByPrefix $rows2 'RT-ALPHA-01').toggleState -eq 'On') -and ((Get-RowByPrefix $rows2 'RT-BETA-02').toggleState -eq 'On') -and ((Get-RowByPrefix $rows2 'RT-ALPHA-01').selected) -and ((Get-RowByPrefix $rows2 'RT-BETA-02').selected) -and ($btn2.name -ceq '重新翻译所选（2）') -and ($btn2.label -ceq '重新翻译所选（2）')) ("Name=«$($btn2.name)»；Label=«$($btn2.label)»")
    $t3 = Toggle-Row 'RT-BETA-02' 'Off'; Start-Sleep -Milliseconds 220
    $btn3 = Get-RetranslateState $script:Root; $rows3 = @(Get-TranslateRows $script:Root); $r3s1 = Get-RowByPrefix $rows3 'RT-ALPHA-01'; $r3s2 = Get-RowByPrefix $rows3 'RT-BETA-02'
    Save-Json 'A03-selected-after-uncheck' ([ordered]@{ button = [ordered]@{ name = $btn3.name; label = $btn3.label; rect = $btn3.rect }; rows = @(Convert-RowView $rows3) })
    Check 'RTUI-06' '取消勾选 s2 → s2 Off/未选中，s1 仍 On/已选中，按钮回「重新翻译所选（1）」（可取消单行而不影响其他勾选）' ($t3 -and ($r3s2.toggleState -eq 'Off') -and (-not $r3s2.selected) -and ($r3s1.toggleState -eq 'On') -and $r3s1.selected -and ($btn3.name -ceq '重新翻译所选（1）') -and ($btn3.label -ceq '重新翻译所选（1）')) ("Name=«$($btn3.name)»；Label=«$($btn3.label)»；s1=$($r3s1.toggleState)/$($r3s1.selected)；s2=$($r3s2.toggleState)/$($r3s2.selected)")

    Out-Line '---------- A3. 点击按钮 → 确认框 → 取消不改 ----------'
    $reqBeforeCancel = @(Get-ProviderRequests).Count; $baksBeforeCancel = @(Get-BakList $projectsMain | ForEach-Object Name)
    [void](Invoke-MouseClick $script:Hwnd $btn3.rect '主窗「重新翻译所选（1）」')
    $dlg = Find-Dialog 8
    if ($null -eq $dlg) {
        Out-Line '首次点击后 8 秒内未见确认框，重新读按钮并重试一次'
        $btnNow = Get-RetranslateState $script:Root
        [void](Invoke-MouseClick $script:Hwnd $btnNow.rect '主窗「重新翻译所选（1）」(重试)')
        $dlg = Find-Dialog 8
    }
    if ($null -eq $dlg) { throw '点击“重新翻译所选（1）”后未出现确认框' }
    $di = Get-DlgInfo $dlg
    Save-Json 'A04-confirm-selected-dialog' ([ordered]@{ title = $di.title; message = $di.message; texts = $di.texts; buttons = $di.buttons; rect = $di.rect })
    Out-Line ("确认框：窗口标题=«$($di.title)»；hwnd=0x$($dlg.hwnd.ToInt64().ToString('X'))；按钮=«$($di.buttons -join '/')»；正文=«$($di.message)»")
    [void](Save-ScreenRect $di.rect 'retranslate-ui-confirm-selected.png')
    $dm = $di.message
    $confirmOk = ($dm -match '所选 1 条') -and ($dm -match '中的 1 条已译文本') -and ($dm -match '备份当前项目文件') -and ($dm -match '\.bak-retranslate-yyyyMMdd-HHmmss') -and ($dm -match '只改这 1 条，其他条目不动') -and ($dm -match '跳过旧翻译记忆（TM）与旧机翻缓存') -and ($dm -match '不修改人工 TM') -and ($dm -match '翻译失败或被停止时') -and ($dm -match '会消耗翻译额度') -and ($dm -match '继续？') -and ($di.buttons -contains '取消') -and ($di.buttons -contains '确定')
    Check 'RTUI-07' '真实点击后出现 ThemedDialog 确认框，正文含范围「所选 1 条」/1 条已译/备份(.bak-retranslate-时间戳)/仅改这 1 条/强制走 Provider 跳过旧 TM 与旧机翻缓存/失败恢复旧译/耗额度，按钮 取消+确定' $confirmOk ("buttons=«$($di.buttons -join '/')»；message=«$dm»")
    $clickedCancel = Click-DialogButton $dlg '取消'
    Start-Sleep -Milliseconds 700
    $idleAfterCancel = Wait-AppIdle 6
    $curShaCancel = Get-Sha256 $mainProjPath; $curCancel = Read-DiskProject $dataMain $gameId
    $reqAfterCancel = @(Get-ProviderRequests).Count; $baksAfterCancel = @(Get-BakList $projectsMain | ForEach-Object Name)
    $btnAfterCancel = Get-RetranslateState $script:Root
    $diskObj = ($curCancel | ConvertTo-Json -Depth 12 -Compress); $oldObj = ($cur | ConvertTo-Json -Depth 12 -Compress)
    Out-Line ("取消后：SHA $curSha -> $curShaCancel；Revision=$($curCancel.Revision)；UpdatedAt=$($curCancel.UpdatedAt)；provider请求数 $reqBeforeCancel -> $reqAfterCancel；备份文件数 $($baksBeforeCancel.Count) -> $($baksAfterCancel.Count)；按钮=«$($btnAfterCancel.name)»/«$($btnAfterCancel.label)»；idle=$idleAfterCancel")
    Check 'RTUI-08' '确认框点「取消」→ 对话框关闭、应用存活回到空闲；项目磁盘 SHA256 与整份 JSON 完全不变（译文/Revision/UpdatedAt 均不变）' ($clickedCancel -and $idleAfterCancel -and (-not $script:Proc.HasExited) -and ($curShaCancel -ceq $curSha) -and ($diskObj -ceq $oldObj)) ("SHA改前=$curSha；SHA改后=$curShaCancel；整份项目JSON字节语义不变=$($diskObj -ceq $oldObj)；Revision=$($curCancel.Revision)；进程存活=$(-not $script:Proc.HasExited)")
    Check 'RTUI-09' '确认框点「取消」→ 假 Provider 0 个新请求、未生成备份文件、按钮仍显示「重新翻译所选（1）」（选择保留）' (($reqBeforeCancel -eq $reqAfterCancel) -and (($baksAfterCancel -join '|') -ceq ($baksBeforeCancel -join '|')) -and ($btnAfterCancel.name -ceq '重新翻译所选（1）') -and ($btnAfterCancel.label -ceq '重新翻译所选（1）')) ("provider请求数 $reqBeforeCancel→$reqAfterCancel；备份文件数 $($baksAfterCancel.Count)（改前 $($baksBeforeCancel.Count)）；按钮 Name=«$($btnAfterCancel.name)» Label=«$($btnAfterCancel.label)»")

    Out-Line '---------- A4. 再次点击 → 确定 → 仅重译所选 s1 ----------'
    $reqBeforeA = Get-MaxSeq; $baksBeforeA = @(Get-BakList $projectsMain | ForEach-Object Name)
    $btn4 = Get-RetranslateState $script:Root
    [void](Invoke-MouseClick $script:Hwnd $btn4.rect '主窗「重新翻译所选（1）」再次')
    $dlg2 = Find-Dialog 8
    if ($null -eq $dlg2) {
        Out-Line '再次点击后 8 秒内未见确认框，重新读按钮并重试一次'
        $btnNow = Get-RetranslateState $script:Root
        [void](Invoke-MouseClick $script:Hwnd $btnNow.rect '主窗「重新翻译所选（1）」(重试)')
        $dlg2 = Find-Dialog 8
    }
    if ($null -eq $dlg2) { throw '第二次点击“重新翻译所选（1）”后未出现确认框' }
    $di2 = Get-DlgInfo $dlg2
    Save-Json 'A05-confirm-selected-again-dialog' ([ordered]@{ title = $di2.title; message = $di2.message; buttons = $di2.buttons })
    Out-Line ("第二次确认框：按钮=«$($di2.buttons -join '/')» 正文=«$($di2.message)»")
    $clickedOk = Click-DialogButton $dlg2 '确定'
    $infoDlg = Find-Dialog 25
    if ($null -eq $infoDlg) { throw '点击确定后 25 秒内未出现完成摘要弹窗' }
    $ifi = Get-DlgInfo $infoDlg
    Save-Json 'A06-completed-selected-dialog' ([ordered]@{ title = $ifi.title; message = $ifi.message; buttons = $ifi.buttons })
    Out-Line ("完成弹窗：窗口标题=«$($ifi.title)»；按钮=«$($ifi.buttons -join '/')»；正文=«$($ifi.message)»")
    [void](Save-ScreenRect $ifi.rect 'retranslate-ui-completed.png')
    $dismissInfo = if ($ifi.buttons -contains '知道了') { '知道了' } elseif ($ifi.buttons -contains '确定') { '确定' } else { ($ifi.buttons | Select-Object -Last 1) }
    $clickedInfo = Click-DialogButton $infoDlg $dismissInfo
    $idleA = Wait-AppIdle 10
    Start-Sleep -Milliseconds 450
    $curA = Read-DiskProject $dataMain $gameId
    $curASha = Get-Sha256 $mainProjPath
    $newReqsA = @(Get-NewRequests $reqBeforeA)
    $s1New = [string]@($curA.Segments | Where-Object { $_.Id -eq 's1' })[0].Translated
    $s1Diffs = @(Get-SegmentDiff $cur $curA 's1'); $s1Other = @($s1Diffs | Where-Object { $_ -notmatch '^Translated:' })
    $s2DiffsA = @(Get-SegmentDiff $cur $curA 's2'); $s3DiffsA = @(Get-SegmentDiff $cur $curA 's3'); $s4DiffsA = @(Get-SegmentDiff $cur $curA 's4'); $s5DiffsA = @(Get-SegmentDiff $cur $curA 's5')
    $rootOtherA = @(Get-RootOtherDiff $cur $curA)
    $rowsA = @(Get-TranslateRows $script:Root); $btnA = Get-RetranslateState $script:Root
    Save-Json 'A07-after-selected-retranslate' ([ordered]@{ button = [ordered]@{ name = $btnA.name; label = $btnA.label; rect = $btnA.rect }; rows = @(Convert-RowView $rowsA); diskSha = $curASha; revision = $curA.Revision; updatedAt = $curA.UpdatedAt; s1Translated = $s1New; requests = @($newReqsA | ForEach-Object { [ordered]@{ seq = $_.seq; texts = $_.texts; langLine = $_.langLine } }) })
    Check 'RTUI-10' '确定后仅所选 s1 的译文被替换为假 Provider 新译（【新译#N】+原文，且不同于旧误译）；s1 的 Id/File/Locator/Original/Kind/Speaker/Excluded/Failed/Error 不变' ($clickedOk -and $clickedInfo -and $idleA -and ($s1New -cne $old1) -and $s1New.StartsWith('【新译#', [StringComparison]::Ordinal) -and $s1New.EndsWith($orig1, [StringComparison]::Ordinal) -and ($s1Other.Count -eq 0)) ("确定点击=$clickedOk；知道了点击=$clickedInfo；idle=$idleA；s1.Translated=«$s1New»；s1差异=" + ($s1Diffs -join '; '))
    Check 'RTUI-11' '未选中的已译条目 s2/s3、未译 s4、已排除 s5 全部逐字段与重译前一致（旧误译仍在、s4 仍空、s5 排除旧译保留）；项目根除 Revision/UpdatedAt 外无字段变化' ((($s2DiffsA.Count + $s3DiffsA.Count + $s4DiffsA.Count + $s5DiffsA.Count) -eq 0) -and ($rootOtherA.Count -eq 0)) ("s2差异=$(if($s2DiffsA.Count){$s2DiffsA -join '; '}else{'无'})；s3差异=$(if($s3DiffsA.Count){$s3DiffsA -join '; '}else{'无'})；s4差异=$(if($s4DiffsA.Count){$s4DiffsA -join '; '}else{'无'})；s5差异=$(if($s5DiffsA.Count){$s5DiffsA -join '; '}else{'无'})；根其余字段差异=$(if($rootOtherA.Count){$rootOtherA -join '; '}else{'无'})")
    $bakNewA = @(Get-BakList $projectsMain | Where-Object { $baksBeforeA -notcontains $_.Name }); $bakMatchA = @($bakNewA | Where-Object { (Get-Sha256 $_.FullName) -ceq $curSha })
    Check 'RTUI-12' '重译前备份落盘：新增 .bak-retranslate-* 文件，其 SHA256 等于重译前的项目文件；项目 Revision/UpdatedAt 递增且新译已落盘' (($curA.Revision -gt $cur.Revision) -and ($curA.UpdatedAt -gt $cur.UpdatedAt) -and ($bakNewA.Count -ge 1) -and ($bakMatchA.Count -ge 1) -and ($curASha -cne $curSha)) ("Revision $($cur.Revision)→$($curA.Revision)；UpdatedAt $($cur.UpdatedAt)→$($curA.UpdatedAt)；新增备份=" + (($bakNewA | ForEach-Object Name) -join ',') + "；备份SHA=改前SHA=$($bakMatchA.Count -ge 1)；项目SHA 改前=$curSha 改后=$curASha")
    $gotA = @(Get-RequestTexts $newReqsA); $expA = @($orig1 | Sort-Object)
    $responsesA = @(Get-ProviderEvents | Where-Object { $_.type -eq 'response' -and @($newReqsA | ForEach-Object { $_.seq }) -contains $_.seq })
    Check 'RTUI-13' '假 Provider 本轮实际收到且仅收到 1 个请求，请求文本=[s1 原文]（未请求 s2/s3/s4/s5），并返回响应；确认框/完成摘要均无阻塞或错误' (($newReqsA.Count -eq 1) -and (($gotA -join '|') -ceq ($expA -join '|')) -and ($responsesA.Count -eq 1) -and ($ifi.message -match '重新翻译完成：新译 1 条，保留旧译文 0 条') -and ($ifi.message -match '范围「所选 1 条」') -and ($ifi.message -match '备份：.*\.bak-retranslate-') -and ($ifi.message -match '新译已保存')) ("新请求数=$($newReqsA.Count)；seq=" + (($newReqsA | ForEach-Object seq) -join ',') + "；texts=«$($gotA -join ' / ')»；response数=$($responsesA.Count)；摘要=«$($ifi.message)»")
    $uiRow1 = Get-RowByPrefix $rowsA 'RT-ALPHA-01'; $uiRow2 = Get-RowByPrefix $rowsA 'RT-BETA-02'; $uiRow3 = Get-RowByPrefix $rowsA 'RT-GAMMA-03'; $uiRow4 = Get-RowByPrefix $rowsA 'RT-DELTA-04'; $uiRow5 = Get-RowByPrefix $rowsA 'RT-OMIT-05'
    $uiSyncA = ($null -ne $uiRow1) -and ($uiRow1.translated -ceq $s1New) -and ($uiRow1.status -ceq '已翻译') -and ($null -ne $uiRow2) -and ($uiRow2.translated -ceq $old2) -and ($uiRow3.translated -ceq $old3) -and ($uiRow4.translated -eq '') -and ($uiRow4.status -ceq '待翻译') -and ($uiRow5.translated -ceq $old5)
    $hA = ($null -ne $btnA.rect) -and ([math]::Abs($btnA.rect.h - 36) -le 0.6) -and $btnA.enabled -and (-not $btnA.offscreen)
    Check 'RTUI-14' '重译完成后 UI 列表刷新并与磁盘一致：s1 文本框显示新译且状态已翻译；s2/s3/s5 旧译、s4 仍空且待翻译；按钮仍可见/enabled/高度 36px' ($uiSyncA -and $hA -and (-not $script:Proc.HasExited)) ("按钮完成态：Name=«$($btnA.name)» Label=«$($btnA.label)» h=$($btnA.rect.h) enabled=$($btnA.enabled)；UI s1=«$($uiRow1.translated)» 状态=«$($uiRow1.status)»；s2=«$($uiRow2.translated)»；s4=«$($uiRow4.translated)»/«$($uiRow4.status)»；进程存活=$(-not $script:Proc.HasExited)")
    $cur = $curA; $curSha = $curASha

    Out-Line '---------- A5. 清空选择 + 搜索范围重译 ----------'
    $rowsN = @(Get-TranslateRows $script:Root); $s1rN = Get-RowByPrefix $rowsN 'RT-ALPHA-01'
    if ($null -ne $s1rN -and $s1rN.toggleState -eq 'On') { [void](Toggle-Row 'RT-ALPHA-01' 'Off'); Start-Sleep -Milliseconds 250 }
    $rowsClear = @(Get-TranslateRows $script:Root); $btnClear = Get-RetranslateState $script:Root
    $allOff = $true; foreach ($r in $rowsClear) { if ($r.toggleState -ne 'Off' -or $r.selected) { $allOff = $false } }
    Save-Json 'A08-cleared-selection' ([ordered]@{ button = [ordered]@{ name = $btnClear.name; label = $btnClear.label; rect = $btnClear.rect }; rows = @(Convert-RowView $rowsClear) })
    Check 'RTUI-15' '取消勾选 s1 后列表 5 行全部 Off/未选中，按钮恢复 Name=重新翻译、Label=重新翻译…、高度仍 36px' ($allOff -and ($btnClear.name -ceq '重新翻译') -and ($btnClear.label -ceq '重新翻译…') -and ([math]::Abs($btnClear.rect.h - 36) -le 0.6)) ("全部Off=$allOff；Name=«$($btnClear.name)»；Label=«$($btnClear.label)»；h=$($btnClear.rect.h)")
    Set-SearchText 'RT-BETA-02'
    $searchApplied = Wait-Until { $rs = @(Get-TranslateRows $script:Root); return ($rs.Count -eq 1 -and $rs[0].original.StartsWith('RT-BETA-02', [StringComparison]::Ordinal)) } 5 100
    $rowsSearch = @(Get-TranslateRows $script:Root); $extrasSearch = Get-TranslateExtras $script:Root; $btnSearch = Get-RetranslateState $script:Root
    Save-Json 'A09-search-scope-ui' ([ordered]@{ button = [ordered]@{ name = $btnSearch.name; label = $btnSearch.label; rect = $btnSearch.rect }; rows = @(Convert-RowView $rowsSearch); extras = $extrasSearch })
    Out-Line ("搜索 RT-BETA-02 后：UIA 列表行数=$($rowsSearch.Count)；行原文=«$(($rowsSearch | ForEach-Object original) -join ' | ')»；chips=" + (($extrasSearch.chips.GetEnumerator() | ForEach-Object { $_.Key + '=«' + $_.Value + '»' }) -join '；') + "；搜索框=«$($extrasSearch.search)»；按钮=«$($btnSearch.name)»/«$($btnSearch.label)»")
    Check 'RTUI-16' '清空选择后在搜索框输入 RT-BETA-02：列表仅剩 s2 一行；按钮回到未选态「重新翻译」/「重新翻译…」且 36px；其他行未显示' ($searchApplied -and ($rowsSearch.Count -eq 1) -and ($rowsSearch[0].original -ceq $orig2) -and ($rowsSearch[0].translated -ceq $old2) -and ($btnSearch.name -ceq '重新翻译') -and ($btnSearch.label -ceq '重新翻译…') -and ([math]::Abs($btnSearch.rect.h - 36) -le 0.6) -and ($extrasSearch.chips['TranslateDoneChipText'] -ceq '已翻译 4')) ("rows=$($rowsSearch.Count)；行=«$($rowsSearch[0].original)»/«$($rowsSearch[0].translated)»；Name=«$($btnSearch.name)» Label=«$($btnSearch.label)» h=$($btnSearch.rect.h)；已翻译chip=«$($extrasSearch.chips['TranslateDoneChipText'])»")
    [void](Save-ScreenRect (Get-HwndRect $script:Hwnd) 'retranslate-ui-search-scope.png')
    $reqBeforeS = Get-MaxSeq; $baksBeforeS = @(Get-BakList $projectsMain | ForEach-Object Name)
    [void](Invoke-MouseClick $script:Hwnd $btnSearch.rect '主窗「重新翻译」（搜索 RT-BETA-02）')
    $dlgS = Find-Dialog 8
    if ($null -eq $dlgS) { $b = Get-RetranslateState $script:Root; [void](Invoke-MouseClick $script:Hwnd $b.rect '主窗「重新翻译」(搜索范围重试)'); $dlgS = Find-Dialog 8 }
    if ($null -eq $dlgS) { throw '搜索范围点击重新翻译后未出现确认框' }
    $diS = Get-DlgInfo $dlgS; Save-Json 'A10-confirm-search-dialog' ([ordered]@{ title = $diS.title; message = $diS.message; buttons = $diS.buttons })
    Out-Line ("搜索范围确认框：按钮=«$($diS.buttons -join '/')» 正文=«$($diS.message)»")
    [void](Save-ScreenRect $diS.rect 'retranslate-ui-confirm-search.png')
    $confirmSearchOk = ($diS.message -match '当前搜索“RT-BETA-02”范围') -and ($diS.message -match '中的 1 条已译文本') -and ($diS.message -match '只改这 1 条，其他条目不动') -and ($diS.buttons -contains '取消') -and ($diS.buttons -contains '确定')
    Check 'RTUI-17' '无勾选、搜索 RT-BETA-02 时点重新翻译 → 确认框范围为「当前搜索“RT-BETA-02”范围」，仅 1 条已译文本（不是全部 5 条/4 条已译）' $confirmSearchOk ("message=«$($diS.message)»")
    $clickedSOk = Click-DialogButton $dlgS '确定'
    $infoS = Find-Dialog 25
    if ($null -eq $infoS) { throw '搜索范围点确定后 25 秒内未出现完成摘要弹窗' }
    $isInfo = Get-DlgInfo $infoS; Save-Json 'A11-completed-search-dialog' ([ordered]@{ title = $isInfo.title; message = $isInfo.message; buttons = $isInfo.buttons })
    Out-Line ("搜索范围完成弹窗：按钮=«$($isInfo.buttons -join '/')» 正文=«$($isInfo.message)»")
    $dismissS = if ($isInfo.buttons -contains '知道了') { '知道了' } elseif ($isInfo.buttons -contains '确定') { '确定' } else { ($isInfo.buttons | Select-Object -Last 1) }
    $clickedSDone = Click-DialogButton $infoS $dismissS
    $idleS = Wait-AppIdle 10; Start-Sleep -Milliseconds 450
    $curS = Read-DiskProject $dataMain $gameId; $curSSha = Get-Sha256 $mainProjPath
    $newReqsS = @(Get-NewRequests $reqBeforeS); $gotS = @(Get-RequestTexts $newReqsS); $expS = @($orig2 | Sort-Object)
    $s2New = [string]@($curS.Segments | Where-Object { $_.Id -eq 's2' })[0].Translated
    $s2DiffsS = @(Get-SegmentDiff $cur $curS 's2'); $s2Other = @($s2DiffsS | Where-Object { $_ -notmatch '^Translated:' })
    $othersDiffS = @(); foreach ($sid in @('s1', 's3', 's4', 's5')) { $dd = @(Get-SegmentDiff $cur $curS $sid); if ($dd.Count -gt 0) { $othersDiffS += ("${sid}: " + ($dd -join '; ')) } }
    $rootOtherS = @(Get-RootOtherDiff $cur $curS)
    $bakNewS = @(Get-BakList $projectsMain | Where-Object { $baksBeforeS -notcontains $_.Name }); $bakMatchS = @($bakNewS | Where-Object { (Get-Sha256 $_.FullName) -ceq $curSha })
    $rowsS = @(Get-TranslateRows $script:Root); $btnS = Get-RetranslateState $script:Root; $rowS = if ($rowsS.Count -eq 1) { $rowsS[0] } else { $null }
    Save-Json 'A12-after-search-retranslate' ([ordered]@{ button = [ordered]@{ name = $btnS.name; label = $btnS.label; rect = $btnS.rect }; rows = @(Convert-RowView $rowsS); diskSha = $curSSha; revision = $curS.Revision; s2Translated = $s2New; requests = @($newReqsS | ForEach-Object { [ordered]@{ seq = $_.seq; texts = $_.texts } }) })
    Check 'RTUI-18' '搜索范围重译完成摘要范围正确且成功保存；仅 s2 被替换为当轮新译（不同于旧误译且不同于上一轮）；s1（上一轮新译）/s3/s4/s5 逐字段不变；根其余字段不变' ($clickedSOk -and $clickedSDone -and $idleS -and ($isInfo.message -match '重新翻译完成：新译 1 条，保留旧译文 0 条') -and ($isInfo.message -match '范围「当前搜索“RT-BETA-02”范围」') -and ($isInfo.message -match '备份：.*\.bak-retranslate-') -and ($isInfo.message -match '新译已保存') -and ($s2New -cne $old2) -and ($s2New -cne $cur.Segments[1].Translated) -and $s2New.StartsWith('【新译#', [StringComparison]::Ordinal) -and $s2New.EndsWith($orig2, [StringComparison]::Ordinal) -and ($s2Other.Count -eq 0) -and ($othersDiffS.Count -eq 0) -and ($rootOtherS.Count -eq 0)) ("摘要=«$($isInfo.message)»；s2=«$s2New»；s2差异=" + ($s2DiffsS -join '; ') + "；其他条目差异=" + $(if ($othersDiffS.Count) { $othersDiffS -join ' | ' } else { '无' }) + "；根其余差异=" + $(if ($rootOtherS.Count) { $rootOtherS -join ' | ' } else { '无' }))
    Check 'RTUI-19' '搜索范围重译：假 Provider 新增且仅新增 1 个请求=[s2 原文]；备份 SHA=本轮改前项目 SHA；Revision/UpdatedAt 递增且已落盘；UI 单行 s2 新译与磁盘一致' (($newReqsS.Count -eq 1) -and (($gotS -join '|') -ceq ($expS -join '|')) -and ($bakMatchS.Count -ge 1) -and ($bakNewS.Count -ge 1) -and ($curS.Revision -gt $cur.Revision) -and ($curS.UpdatedAt -gt $cur.UpdatedAt) -and ($curSSha -cne $curSha) -and ($null -ne $rowS) -and ($rowS.original -ceq $orig2) -and ($rowS.translated -ceq $s2New) -and ($rowS.status -ceq '已翻译')) ("新请求数=$($newReqsS.Count)；texts=«$($gotS -join ' / ')»；备份=" + (($bakNewS | ForEach-Object Name) -join ',') + "；备份SHA=改前SHA=$($bakMatchS.Count -ge 1)；Revision $($cur.Revision)→$($curS.Revision)；UI s2=«$($rowS.translated)»/«$($rowS.status)»")
    $cur = $curS; $curSha = $curSSha

    Out-Line '---------- A6. 清空搜索 → 「已翻译」筛选范围重译 ----------'
    Set-SearchText ''
    $backAll = Wait-Until { return (@(Get-TranslateRows $script:Root).Count -eq 5) } 5 100
    Out-Line "清空搜索框后列表回到 5 行=$backAll"
    Click-Chip 'TranslateDoneChipText'
    $filterApplied = Wait-Until { $rs = @(Get-TranslateRows $script:Root); return ($rs.Count -eq 4 -and $null -eq (Get-RowByPrefix $rs 'RT-DELTA-04')) } 5 100
    Start-Sleep -Milliseconds 350
    $rowsF = @(Get-TranslateRows $script:Root); $extrasF = Get-TranslateExtras $script:Root; $btnF = Get-RetranslateState $script:Root
    Save-Json 'A13-filter-done-ui' ([ordered]@{ button = [ordered]@{ name = $btnF.name; label = $btnF.label; rect = $btnF.rect }; rows = @(Convert-RowView $rowsF); extras = $extrasF })
    Out-Line ("点「已翻译」筛选后：行数=$($rowsF.Count)；原文=«$(($rowsF | ForEach-Object original) -join ' | ')»；chips=" + (($extrasF.chips.GetEnumerator() | ForEach-Object { $_.Key + '=«' + $_.Value + '»' }) -join '；') + "；chips=" + (($extrasF.chips.GetEnumerator() | ForEach-Object { $_.Key + '=«' + $_.Value + '»' }) -join '；'))
    $f1 = Get-RowByPrefix $rowsF 'RT-ALPHA-01'; $f2 = Get-RowByPrefix $rowsF 'RT-BETA-02'; $f3 = Get-RowByPrefix $rowsF 'RT-GAMMA-03'; $f5 = Get-RowByPrefix $rowsF 'RT-OMIT-05'
    $filterRowsOk = $filterApplied -and ($rowsF.Count -eq 4) -and ($null -ne $f1) -and ($null -ne $f2) -and ($null -ne $f3) -and ($null -ne $f5) -and ($null -eq (Get-RowByPrefix $rowsF 'RT-DELTA-04')) -and ($f1.translated -ceq $cur.Segments[0].Translated) -and ($f2.translated -ceq $s2New) -and ($f3.translated -ceq $old3) -and ($f5.translated -ceq $old5) -and ($extrasF.chips['TranslateDoneChipText'] -ceq '已翻译 4') -and ($btnF.name -ceq '重新翻译') -and ($btnF.label -ceq '重新翻译…')
    Check 'RTUI-20' '点「已翻译」筛选（真实鼠标）：列表剩 4 行（s1/s2/s3/s5，未译 s4 不在其中），chip 显示「已翻译 4」；当前无选择，按钮为「重新翻译」/「重新翻译…」且 36px' $filterRowsOk ("rows=$($rowsF.Count)；原文=" + (($rowsF | ForEach-Object original) -join ' | ') + "；已翻译chip=«$($extrasF.chips['TranslateDoneChipText'])»；Name=«$($btnF.name)» Label=«$($btnF.label)» h=$($btnF.rect.h)")
    [void](Save-ScreenRect (Get-HwndRect $script:Hwnd) 'retranslate-ui-filter-scope.png')
    $reqBeforeF = Get-MaxSeq; $baksBeforeF = @(Get-BakList $projectsMain | ForEach-Object Name)
    [void](Invoke-MouseClick $script:Hwnd $btnF.rect '主窗「重新翻译」（已翻译筛选范围）')
    $dlgF = Find-Dialog 8
    if ($null -eq $dlgF) { $b = Get-RetranslateState $script:Root; [void](Invoke-MouseClick $script:Hwnd $b.rect '主窗「重新翻译」(筛选范围重试)'); $dlgF = Find-Dialog 8 }
    if ($null -eq $dlgF) { throw '筛选范围点击重新翻译后未出现确认框' }
    $diF = Get-DlgInfo $dlgF; Save-Json 'A14-confirm-filter-dialog' ([ordered]@{ title = $diF.title; message = $diF.message; buttons = $diF.buttons })
    Out-Line ("筛选范围确认框：按钮=«$($diF.buttons -join '/')» 正文=«$($diF.message)»")
    [void](Save-ScreenRect $diF.rect 'retranslate-ui-confirm-filter.png')
    $fm = $diF.message
    $confirmFilterOk = ($fm -match '当前“已翻译”筛选范围') -and ($fm -match '中的 3 条已译文本') -and ($fm -match '另有 1 条未译/已排除/不在当前项目或重复，已跳过') -and ($fm -match '只改这 3 条，其他条目不动') -and ($fm -match '跳过旧翻译记忆（TM）与旧机翻缓存') -and ($diF.buttons -contains '取消') -and ($diF.buttons -contains '确定')
    Check 'RTUI-21' '无勾选、处于「已翻译」筛选时点重新翻译 → 确认框范围「当前“已翻译”筛选范围」、3 条已译文本（s1/s2/s3），并提示另有 1 条已排除/未译被跳过（s5 已排除）' $confirmFilterOk ("message=«$fm»")
    $clickedFOk = Click-DialogButton $dlgF '确定'
    $infoF = Find-Dialog 30
    if ($null -eq $infoF) { throw '筛选范围点确定后 30 秒内未出现完成摘要弹窗' }
    $ifInfo = Get-DlgInfo $infoF; Save-Json 'A15-completed-filter-dialog' ([ordered]@{ title = $ifInfo.title; message = $ifInfo.message; buttons = $ifInfo.buttons })
    Out-Line ("筛选范围完成弹窗：按钮=«$($ifInfo.buttons -join '/')» 正文=«$($ifInfo.message)»")
    $dismissF = if ($ifInfo.buttons -contains '知道了') { '知道了' } elseif ($ifInfo.buttons -contains '确定') { '确定' } else { ($ifInfo.buttons | Select-Object -Last 1) }
    $clickedFDone = Click-DialogButton $infoF $dismissF
    $idleF = Wait-AppIdle 10; Start-Sleep -Milliseconds 500
    $curF = Read-DiskProject $dataMain $gameId; $curFSha = Get-Sha256 $mainProjPath
    $newReqsF = @(Get-NewRequests $reqBeforeF); $gotF = @(Get-RequestTexts $newReqsF); $expF = @(($orig1, $orig2, $orig3) | Sort-Object)
    $fChangedOk = $true; $fChangedDetail = @(); $fReplaced = @{}
    foreach ($sid in @('s1', 's2', 's3')) {
        $bs = @($cur.Segments | Where-Object { $_.Id -eq $sid })[0]; $as = @($curF.Segments | Where-Object { $_.Id -eq $sid })[0]
        $dd = @(Get-SegmentDiff $cur $curF $sid); $other = @($dd | Where-Object { $_ -notmatch '^Translated:' })
        $nt = [string]$as.Translated; $fReplaced[$sid] = $nt
        $ok = ($nt.StartsWith('【新译#', [StringComparison]::Ordinal)) -and $nt.EndsWith($bs.Original, [StringComparison]::Ordinal) -and ($nt -cne $bs.Translated) -and ($other.Count -eq 0)
        if (-not $ok) { $fChangedOk = $false }
        $fChangedDetail += ("${sid}: «$nt»")
    }
    $fOthersDiff = @()
    foreach ($sid in @('s4', 's5')) { $dd = @(Get-SegmentDiff $cur $curF $sid); if ($dd.Count -gt 0) { $fOthersDiff += ("${sid}: " + ($dd -join '; ')) } }
    $rootOtherF = @(Get-RootOtherDiff $cur $curF)
    $bakNewF = @(Get-BakList $projectsMain | Where-Object { $baksBeforeF -notcontains $_.Name }); $bakMatchF = @($bakNewF | Where-Object { (Get-Sha256 $_.FullName) -ceq $curSha })
    $rowsFAfter = @(Get-TranslateRows $script:Root); $btnFAfter = Get-RetranslateState $script:Root
    $fa1 = Get-RowByPrefix $rowsFAfter 'RT-ALPHA-01'; $fa2 = Get-RowByPrefix $rowsFAfter 'RT-BETA-02'; $fa3 = Get-RowByPrefix $rowsFAfter 'RT-GAMMA-03'; $fa5 = Get-RowByPrefix $rowsFAfter 'RT-OMIT-05'
    $uiFAfterOk = ($rowsFAfter.Count -eq 4) -and ($null -ne $fa1) -and ($fa1.translated -ceq $fReplaced['s1']) -and ($fa2.translated -ceq $fReplaced['s2']) -and ($fa3.translated -ceq $fReplaced['s3']) -and ($null -ne $fa5) -and ($fa5.translated -ceq $old5) -and ($null -eq (Get-RowByPrefix $rowsFAfter 'RT-DELTA-04'))
    Save-Json 'A16-after-filter-retranslate' ([ordered]@{ button = [ordered]@{ name = $btnFAfter.name; label = $btnFAfter.label; rect = $btnFAfter.rect }; rows = @(Convert-RowView $rowsFAfter); diskSha = $curFSha; revision = $curF.Revision; updatedAt = $curF.UpdatedAt; requests = @($newReqsF | ForEach-Object { [ordered]@{ seq = $_.seq; texts = $_.texts } }) })
    Check 'RTUI-22' '已翻译筛选范围重译完成：摘要「新译 3 条，保留旧译文 0 条」、范围「当前“已翻译”筛选范围」、新译已保存并有备份；s1/s2/s3 均被替换为当轮不同新译且各自其余字段不变；s4 仍未译空、s5 仍为排除旧译；根仅 Revision/UpdatedAt 变化' ($clickedFOk -and $clickedFDone -and $idleF -and ($ifInfo.message -match '重新翻译完成：新译 3 条，保留旧译文 0 条') -and ($ifInfo.message -match '范围「当前“已翻译”筛选范围」') -and ($ifInfo.message -match '备份：.*\.bak-retranslate-') -and ($ifInfo.message -match '新译已保存') -and $fChangedOk -and ($fOthersDiff.Count -eq 0) -and ($rootOtherF.Count -eq 0) -and ($curF.Revision -gt $cur.Revision) -and ($curF.UpdatedAt -gt $cur.UpdatedAt)) ("摘要=«$($ifInfo.message)»；" + ($fChangedDetail -join '；') + "；s4/s5差异=" + $(if ($fOthersDiff.Count) { $fOthersDiff -join ' | ' } else { '无' }) + "；根其余差异=" + $(if ($rootOtherF.Count) { $rootOtherF -join ' | ' } else { '无' }))
    Check 'RTUI-23' '已翻译筛选重译：假 Provider 新增且仅新增 3 个请求（文本恰为 s1/s2/s3 原文，无 s4/s5）；备份 SHA=本轮改前项目 SHA；UI 仍 4 行且 s1/s2/s3 新译、s5 旧译、s4 不在列表' (($newReqsF.Count -eq 3) -and (($gotF -join '|') -ceq ($expF -join '|')) -and ($bakMatchF.Count -ge 1) -and ($bakNewF.Count -ge 1) -and $uiFAfterOk -and (-not $script:Proc.HasExited)) ("新请求数=$($newReqsF.Count)；seq=" + (($newReqsF | ForEach-Object seq) -join ',') + "；请求文本=" + (($gotF | ForEach-Object { $_.Substring(0, [math]::Min(24, $_.Length)) }) -join ' | ') + "；备份=" + (($bakNewF | ForEach-Object Name) -join ',') + "；UI 4行新译/旧译一致=$uiFAfterOk；UI行数=$($rowsFAfter.Count)")
    $cur = $curF; $curSha = $curFSha

    Out-Line '---------- A7. 切回全部 + 最终 UI / 日志核对 ----------'
    Click-Chip 'TranslateAllChipText'
    $allAgain = Wait-Until { return (@(Get-TranslateRows $script:Root).Count -eq 5) } 5 100
    Start-Sleep -Milliseconds 300
    $rowsFinal = @(Get-TranslateRows $script:Root); $btnFinal = Get-RetranslateState $script:Root; $extrasFinal = Get-TranslateExtras $script:Root
    $overflow = Get-OverflowInfo $script:Root
    Save-Json 'A17-final-ui' ([ordered]@{ button = [ordered]@{ name = $btnFinal.name; label = $btnFinal.label; rect = $btnFinal.rect; enabled = $btnFinal.enabled; offscreen = $btnFinal.offscreen }; rows = @(Convert-RowView $rowsFinal); extras = $extrasFinal; overflow = $overflow })
    Out-Line ("切回全部后：行数=$($rowsFinal.Count)；按钮 Name=«$($btnFinal.name)» Label=«$($btnFinal.label)» rect=$($btnFinal.rect.x),$($btnFinal.rect.y) $($btnFinal.rect.w)x$($btnFinal.rect.h) enabled=$($btnFinal.enabled) offscreen=$($btnFinal.offscreen)；主窗矩形=" + ($overflow.winRect | ConvertTo-Json -Compress))
    Out-Line ("可见按钮数=$($overflow.visibleButtons.Count)；越出主窗 rect 的可见按钮数=$($overflow.outsideButtons.Count)" + $(if ($overflow.outsideButtons.Count) { '：' + (($overflow.outsideButtons | ForEach-Object { '«' + $_.name + '»@' + $_.x + ',' + $_.y + ' ' + $_.w + 'x' + $_.h }) -join '；') } else { '' }))
    $finalHeightOk = ([math]::Abs($btnFinal.rect.h - 36) -le 0.6) -and $btnFinal.enabled -and (-not $btnFinal.offscreen) -and ($btnFinal.name -ceq '重新翻译') -and ($btnFinal.label -ceq '重新翻译…')
    $noRowOverflow = $true
    foreach ($r in $rowsFinal) { if ($null -eq $r.rect -or $r.rect.x -lt ($overflow.winRect.x - 0.5) -or ($r.rect.x + $r.rect.w) -gt ($overflow.winRect.right + 0.5)) { $noRowOverflow = $false } }
    Check 'RTUI-24' '全部重译流程结束后切回「全部」：列表 5 行、按钮仍可见/enabled/高度 36px/Name/Label 未选态正常；全部可见按钮与列表行均不越出主窗 rect（无 x 溢出）' ($allAgain -and $finalHeightOk -and $noRowOverflow -and ($overflow.outsideButtons.Count -eq 0) -and (-not $script:Proc.HasExited)) ("allAgain=$allAgain；按钮 h=$($btnFinal.rect.h) enabled=$($btnFinal.enabled) offscreen=$($btnFinal.offscreen)；可见按钮=$($overflow.visibleButtons.Count)；越界按钮=$($overflow.outsideButtons.Count)；行越界=$(-not $noRowOverflow)；进程存活=$(-not $script:Proc.HasExited)")
    [void](Save-ScreenRect $overflow.winRect 'retranslate-ui-final.png')
    $mainErr = @(Get-AppLogErrors $dataMain)
    $logsMain = @(Get-ChildItem -LiteralPath (Join-Path $dataMain 'logs') -File -ErrorAction SilentlyContinue | ForEach-Object { $_.Name + '(' + $_.Length + ')' })
    Check 'RTUI-25' '主夹具全流程结束后进程存活、无错误弹窗残留；隔离数据日志目录无 [ERR]/[ERROR]/[FATAL] 记录' ((-not $script:Proc.HasExited) -and ($mainErr.Count -eq 0) -and (@([RtNative]::TopWindows($script:Proc.Id) | Where-Object { $_ -ne $script:Hwnd }).Count -eq 0)) ("日志文件：$($logsMain -join ', ')；错误命中数=$($mainErr.Count)" + $(if ($mainErr.Count) { '：' + ($mainErr -join ' | ') } else { '' }))
    Save-Json 'A99-final-disk' $cur
    $mainFinalProject = $cur
    Stop-TestApp

    if (-not $SkipBig) {
        Out-Line '---------- B. 大夹具：3005 条（列表仅显示前 3000 条） ----------'
        $bigId = 'rtui-big'; $dataBig = Join-Path $script:RunDir 'data-big'
        if (Test-Path -LiteralPath $dataBig) { Remove-Item -LiteralPath $dataBig -Recurse -Force }
        [void](Seed-Settings $dataBig $port $bigId)
        $segsBig = New-Object System.Collections.ArrayList
        $tag = 'RT3000COMMON'
        for ($i = 1; $i -le 3000; $i++) {
            $suffix = ('{0:D4}' -f $i)
            $o = ($tag + ' 未译缓冲行 U' + $suffix + '：仅用于占满翻译列表 3000 条显示上限。')
            [void]$segsBig.Add((New-Seg ('big-u-' + $suffix) $o '' $false))
        }
        $bigTailOriginals = @()
        for ($j = 3001; $j -le 3005; $j++) {
            $suffix = ('{0:D4}' -f $j)
            $o = ($tag + ' 末尾已译行 T' + $suffix + '：位于列表第 3001 条之后，必须被当前搜索范围重译。')
            [void]$segsBig.Add((New-Seg ('big-t-' + $suffix) $o ('旧译T' + $suffix + '：错误老译文（应被新译替换）') $false))
            $bigTailOriginals += $o
        }
        $bigPath = New-ProjectFile $dataBig $bigId '重新翻译 UIA 大夹具 3005 条（隔离）' @($segsBig.ToArray()) 3 $past ($past - 1000)
        $bigProjects = Join-Path $dataBig 'projects'
        $bigInitial = Read-DiskProject $dataBig $bigId; $bigSha0 = Get-Sha256 $bigPath
        Out-Line ("大夹具：共 $($bigInitial.Segments.Count) 条；末尾5条 Id=big-t-3001..3005；SHA256=$bigSha0；Revision=$($bigInitial.Revision)；UpdatedAt=$($bigInitial.UpdatedAt)")
        Check 'RTUI-26' '大夹具已写入隔离数据目录：3005 条（前 3000 未译、末尾 5 条已译）；项目 SHA 已记录' (($bigInitial.Segments.Count -eq 3005) -and ($bigInitial.Segments[0].Translated -eq '') -and ($bigInitial.Segments[3004].Translated -match '^旧译T3005')) ("count=$($bigInitial.Segments.Count)；data=$dataBig；projectSha=$bigSha0")
        [void](Start-TestApp $dataBig 55)
        [void](Wait-AppIdle 15)
        Set-SearchText $tag
        $limitOk = Wait-Until { $x = Get-TranslateExtras $script:Root; return (($x.limitHintText -match '3,005') -and ($x.limitHintText -match '3,000')) } 8 150
        Start-Sleep -Milliseconds 450
        $rowsBig0 = @(Get-TranslateRows $script:Root); $extrasBig = Get-TranslateExtras $script:Root; $btnBig0 = Get-RetranslateState $script:Root
        $bigOverflow0 = Get-OverflowInfo $script:Root
        Save-Json 'B01-big-initial-ui' ([ordered]@{ button = [ordered]@{ name = $btnBig0.name; label = $btnBig0.label; rect = $btnBig0.rect; enabled = $btnBig0.enabled; offscreen = $btnBig0.offscreen }; limitHint = $extrasBig.limitHintText; limitHintOffscreen = $extrasBig.limitHintOffscreen; search = $extrasBig.search; chips = $extrasBig.chips; renderedRows = @(Convert-RowView $rowsBig0); overflow = $bigOverflow0 })
        Out-Line ("大夹具搜索后：提示=«$($extrasBig.limitHintText)» offscreen=$($extrasBig.limitHintOffscreen)；UIA 实际渲染行数=$($rowsBig0.Count)；搜索框=«$($extrasBig.search)»；chips=" + (($extrasBig.chips.GetEnumerator() | ForEach-Object { $_.Key + '=«' + $_.Value + '»' }) -join '；') + "；按钮=«$($btnBig0.name)»/«$($btnBig0.label)» h=$($btnBig0.rect.h)；越界按钮=$($bigOverflow0.outsideButtons.Count)")
        Check 'RTUI-27' '搜索 RT3000COMMON 后，列表提示「当前匹配 3,005 条，列表仅显示前 3,000 条」且可见；未选择时按钮仍为「重新翻译」/「重新翻译…」、可见/enabled、高度 36px；无可见按钮越出主窗' ($limitOk -and ($extrasBig.limitHintText -match '当前匹配 3,005 条，列表仅显示前 3,000 条') -and (-not $extrasBig.limitHintOffscreen) -and ($extrasBig.search -ceq $tag) -and ($btnBig0.name -ceq '重新翻译') -and ($btnBig0.label -ceq '重新翻译…') -and $btnBig0.enabled -and (-not $btnBig0.offscreen) -and ([math]::Abs($btnBig0.rect.h - 36) -le 0.6) -and ($bigOverflow0.outsideButtons.Count -eq 0)) ("limitHint=«$($extrasBig.limitHintText)» offscreen=$($extrasBig.limitHintOffscreen)；renderedRows=$($rowsBig0.Count)；button=«$($btnBig0.name)»/«$($btnBig0.label)» h=$($btnBig0.rect.h)；越界按钮=$($bigOverflow0.outsideButtons.Count)")
        [void](Save-ScreenRect (Get-HwndRect $script:Hwnd) 'retranslate-ui-big-3000-limit.png')
        $reqBeforeBig = Get-MaxSeq; $baksBeforeBig = @(Get-BakList $bigProjects | ForEach-Object Name)
        [void](Invoke-MouseClick $script:Hwnd $btnBig0.rect '大夹具「重新翻译」（无选择，搜索范围）')
        $dlgB = Find-Dialog 8
        if ($null -eq $dlgB) { $b = Get-RetranslateState $script:Root; [void](Invoke-MouseClick $script:Hwnd $b.rect '大夹具「重新翻译」(重试)'); $dlgB = Find-Dialog 8 }
        if ($null -eq $dlgB) { throw '大夹具点击重新翻译后未出现确认框' }
        $diB = Get-DlgInfo $dlgB; Save-Json 'B02-big-confirm-dialog' ([ordered]@{ title = $diB.title; message = $diB.message; buttons = $diB.buttons })
        Out-Line ("大夹具确认框：按钮=«$($diB.buttons -join '/')» 正文=«$($diB.message)»")
        [void](Save-ScreenRect $diB.rect 'retranslate-ui-big-confirm.png')
        $bm = $diB.message
        $bigConfirmOk = ($bm -match '当前搜索“RT3000COMMON”范围') -and ($bm -match '中的 5 条已译文本') -and (-not ($bm -match '中的 (3,?000|3,?005|3000|3005) 条已译'))
        Check 'RTUI-28' '大夹具无勾选点重新翻译 → 确认框范围「当前搜索“RT3000COMMON”范围」，重译条数为 5（来自整个项目搜索匹配中的已译条目，而非列表可见行/上限 3000）' $bigConfirmOk ("message=«$bm»")
        $clickedBigOk = Click-DialogButton $dlgB '确定'
        $dlgBinfo = Find-Dialog 40
        if ($null -eq $dlgBinfo) { throw '大夹具确定后 40 秒内未出现完成摘要弹窗' }
        $bi = Get-DlgInfo $dlgBinfo; Save-Json 'B03-big-completed-dialog' ([ordered]@{ title = $bi.title; message = $bi.message; buttons = $bi.buttons })
        Out-Line ("大夹具完成弹窗：窗口标题=«$($bi.title)»；按钮=«$($bi.buttons -join '/')»；正文=«$($bi.message)»")
        [void](Save-ScreenRect $bi.rect 'retranslate-ui-big-completed.png')
        $bigDoneOk = ($bi.message -match '重新翻译完成：新译 5 条，保留旧译文 0 条') -and ($bi.message -match '范围「当前搜索“RT3000COMMON”范围」') -and ($bi.message -match '备份：.*\.bak-retranslate-') -and ($bi.message -match '新译已保存')
        Check 'RTUI-29' '大夹具重译完成摘要：「新译 5 条，保留旧译文 0 条」、范围「当前搜索“RT3000COMMON”范围」、新译已保存并生成备份' $bigDoneOk ("message=«$($bi.message)»")
        $dismissB = if ($bi.buttons -contains '知道了') { '知道了' } elseif ($bi.buttons -contains '确定') { '确定' } else { ($bi.buttons | Select-Object -Last 1) }
        $clickedBigDone = Click-DialogButton $dlgBinfo $dismissB
        $idleB = Wait-AppIdle 10; Start-Sleep -Milliseconds 550
        $bigAfter = Read-DiskProject $dataBig $bigId; $bigSha1 = Get-Sha256 $bigPath
        $newReqsB = @(Get-NewRequests $reqBeforeBig)
        $expectBigTexts = @($bigTailOriginals | Sort-Object); $gotBigTexts = @(Get-RequestTexts $newReqsB)
        $bigUntouchedDiffs = @()
        for ($k = 0; $k -lt 3000; $k++) {
            $bU = $bigInitial.Segments[$k]; $aU = $bigAfter.Segments[$k]
            if (($aU.Id -cne $bU.Id) -or ((J $bU) -cne (J $aU))) {
                $d = @(Get-SegmentObjDiff $bU $aU); $bigUntouchedDiffs += ("{0}: {1}" -f $bU.Id, ($d -join '; '))
            }
        }
        $bigTailOk = $true; $bigTailDetail = @(); $bigTailAllNew = @{}
        for ($k = 3000; $k -lt 3005; $k++) {
            $sid = $bigInitial.Segments[$k].Id; $beforeSeg = $bigInitial.Segments[$k]; $afterSeg = $bigAfter.Segments[$k]
            if ($afterSeg.Id -cne $sid) { $bigTailOk = $false }
            $d = @(Get-SegmentObjDiff $beforeSeg $afterSeg); $other = @($d | Where-Object { $_ -notmatch '^Translated:' })
            $newT = [string]$afterSeg.Translated; $bigTailAllNew[$sid] = $newT
            $ok = ($newT.StartsWith('【新译#', [StringComparison]::Ordinal)) -and $newT.EndsWith($beforeSeg.Original, [StringComparison]::Ordinal) -and ($newT -cne $beforeSeg.Translated) -and ($other.Count -eq 0) -and ($afterSeg.Excluded -eq $false)
            if (-not $ok) { $bigTailOk = $false }
            $bigTailDetail += ("{0}: «{1}»" -f $sid, $newT)
        }
        $rootBigDiff = @(Get-RootOtherDiff $bigInitial $bigAfter)
        $baksBigAfter = @(Get-BakList $bigProjects); $newBakBig = @($baksBigAfter | Where-Object { $baksBeforeBig -notcontains $_.Name }); $bakMatchBig = @($newBakBig | Where-Object { (Get-Sha256 $_.FullName) -ceq $bigSha0 })
        $extrasBigAfter = Get-TranslateExtras $script:Root; $btnBigAfter = Get-RetranslateState $script:Root; $rowsBigAfter = @(Get-TranslateRows $script:Root)
        $bigOverflowAfter = Get-OverflowInfo $script:Root
        Save-Json 'B04-big-after-retranslate' ([ordered]@{ button = [ordered]@{ name = $btnBigAfter.name; label = $btnBigAfter.label; rect = $btnBigAfter.rect; enabled = $btnBigAfter.enabled; offscreen = $btnBigAfter.offscreen }; limitHint = $extrasBigAfter.limitHintText; renderedRows = @(Convert-RowView $rowsBigAfter); diskSha = $bigSha1; revision = $bigAfter.Revision; updatedAt = $bigAfter.UpdatedAt; tail5 = $bigTailAllNew; requests = @($newReqsB | ForEach-Object { [ordered]@{ seq = $_.seq; texts = $_.texts } }); overflow = $bigOverflowAfter })
        Check 'RTUI-30' '大夹具重译后磁盘：前 3000 条未译条目逐字段全部与初始一致（仍空），仅末尾 5 条已译条目被替换为当轮新译且各自其余字段不变' (($bigUntouchedDiffs.Count -eq 0) -and $bigTailOk) ("前3000条差异数=$($bigUntouchedDiffs.Count)；末尾5条均替换=$bigTailOk；示例：" + (($bigTailDetail | Select-Object -First 2) -join '；'))
        Check 'RTUI-31' '大夹具项目根仅 Revision/UpdatedAt 更新、其余根字段不变；备份文件 SHA=改前项目 SHA；新译落盘；完成摘要弹窗与按钮状态正常' (($rootBigDiff.Count -eq 0) -and ($bigAfter.Revision -gt $bigInitial.Revision) -and ($bigAfter.UpdatedAt -gt $bigInitial.UpdatedAt) -and ($newBakBig.Count -ge 1) -and ($bakMatchBig.Count -ge 1) -and $clickedBigOk -and $clickedBigDone -and $idleB -and (-not $script:Proc.HasExited)) ("Revision $($bigInitial.Revision)→$($bigAfter.Revision)；UpdatedAt $($bigInitial.UpdatedAt)→$($bigAfter.UpdatedAt)；根其余字段差异数=$($rootBigDiff.Count)；新增备份=" + (($newBakBig | ForEach-Object Name) -join ',') + "；备份SHA=改前SHA=$($bakMatchBig.Count -ge 1)；项目SHA 改前=$bigSha0 改后=$bigSha1；idle=$idleB")
        $bigReqOk = ($newReqsB.Count -eq 5) -and (($gotBigTexts -join '|') -ceq ($expectBigTexts -join '|')) -and (@($gotBigTexts | Where-Object { $_ -match '未译缓冲行 U' }).Count -eq 0)
        Check 'RTUI-32' '大夹具假 Provider 实际新增 5 个请求，请求文本恰为末尾 5 条已译原文；前 3000 条未译行（虽占据列表前 3000 可见槽位）一条也未送往 Provider' $bigReqOk ("新请求数=$($newReqsB.Count)；seq=" + (($newReqsB | ForEach-Object seq) -join ',') + "；请求文本总数=$($gotBigTexts.Count)；含未译缓冲行=" + @($gotBigTexts | Where-Object { $_ -match '未译缓冲行 U' }).Count + "；样例=" + (($gotBigTexts | Select-Object -First 2) -join ' / '))
        $bigUiOk = (-not $script:Proc.HasExited) -and $btnBigAfter.enabled -and (-not $btnBigAfter.offscreen) -and ([math]::Abs($btnBigAfter.rect.h - 36) -le 0.6) -and ($extrasBigAfter.limitHintText -match '3,005') -and ($bigOverflowAfter.outsideButtons.Count -eq 0)
        Check 'RTUI-33' '大夹具完成后主窗存活、按钮仍 36px/可见/enabled、无可见按钮越界；列表上限提示仍在（当前匹配 3,005 条、仅显示前 3,000 条）' $bigUiOk ("按钮 h=$($btnBigAfter.rect.h) enabled=$($btnBigAfter.enabled) offscreen=$($btnBigAfter.offscreen)；limitHint=«$($extrasBigAfter.limitHintText)» offscreen=$($extrasBigAfter.limitHintOffscreen)；渲染行数=$($rowsBigAfter.Count)；越界按钮=$($bigOverflowAfter.outsideButtons.Count)；进程存活=$(-not $script:Proc.HasExited)")
        [void](Save-ScreenRect (Get-HwndRect $script:Hwnd) 'retranslate-ui-big-final.png')
        $bigErr = @(Get-AppLogErrors $dataBig)
        Check 'RTUI-34' '大夹具隔离日志无 [ERR]/[ERROR]/[FATAL] 级错误' ($bigErr.Count -eq 0) ("错误命中数=$($bigErr.Count)" + $(if ($bigErr.Count) { '：' + ($bigErr -join ' | ') } else { '' }))
        Save-Json 'B99-big-disk-summary' ([ordered]@{ GameId = $bigAfter.GameId; Revision = $bigAfter.Revision; UpdatedAt = $bigAfter.UpdatedAt; Total = $bigAfter.Segments.Count; First3 = @($bigAfter.Segments | Select-Object -First 3); Tail5 = @($bigAfter.Segments | Select-Object -Last 5) })
        Stop-TestApp
    } else { Out-Line '按 -SkipBig 跳过大夹具 3005 条场景' }
} catch {
    $script:Fatal = $_.Exception.Message
    Out-Line ('FATAL：' + $script:Fatal)
    Out-Line $_.ScriptStackTrace
    try {
        if ($null -ne $script:Proc -and -not $script:Proc.HasExited) {
            foreach ($h in @([RtNative]::TopWindows($script:Proc.Id))) {
                if ($h -eq $script:Hwnd) { continue }
                try { $r = [System.Windows.Automation.AutomationElement]::FromHandle($h); $diag = [ordered]@{ hwnd = ('0x' + $h.ToInt64().ToString('X')); title = [RtNative]::TitleOf($h); texts = @(); buttons = @() }
                    foreach ($e in @($r.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition))) { try { $ct = [string]$e.Current.ControlType.ProgrammaticName; $n = [string]$e.Current.Name; if ($ct -eq 'ControlType.Text' -and $n) { $diag.texts += $n } elseif ($ct -eq 'ControlType.Button' -and $n) { $diag.buttons += $n } } catch { } }
                    Save-Json ('FATAL-dialog-' + $h.ToInt64().ToString('X')) $diag
                } catch { }
            }
        }
        if ($null -ne $script:Root) { $stF = Get-RetranslateState $script:Root; if ($null -ne $stF) { Out-Line ("FATAL 时按钮：Name=«$($stF.name)» Label=«$($stF.label)» enabled=$($stF.enabled)") } }
    } catch { }
} finally {
    Stop-TestApp
    try {
        if ($null -ne $script:FakeProc -and -not $script:FakeProc.HasExited) {
            Stop-Process -Id $script:FakeProc.Id -Force -ErrorAction SilentlyContinue
            [void]$script:FakeProc.WaitForExit(3000)
            Out-Line ("假 Provider 已停止（pid=$($script:FakeProc.Id)）")
        }
    } catch { Out-Line ("停止假 Provider 异常：" + $_.Exception.Message) }
    try {
        $post = [ordered]@{ exeSha = (Get-Sha256 $script:Exe); dllSha = (Get-Sha256 $script:Dll); exeMtime = (Get-Item -LiteralPath $script:Exe).LastWriteTime.ToString('o'); dllMtime = (Get-Item -LiteralPath $script:Dll).LastWriteTime.ToString('o') }
        $sameBin = ($pre.exeSha -ceq $post.exeSha) -and ($pre.dllSha -ceq $post.dllSha) -and ($pre.exeMtime -ceq $post.exeMtime)
        $left = @(Get-Process GTBox -ErrorAction SilentlyContinue | Where-Object { $_.Path -and ($_.Path -ieq $script:Exe) } | ForEach-Object { $_.Id })
        Check 'RTUI-35' '本次验收未修改/未重建被测 Debug：GTBox.exe、GTBox.dll SHA256 与 mtime 运行前后一致；无本脚本启动的 Debug GTBox 残留进程' ($sameBin -and ($left.Count -eq 0)) ("exe SHA 一致=$($pre.exeSha -ceq $post.exeSha)；dll SHA 一致=$($pre.dllSha -ceq $post.dllSha)；exe mtime 一致=$($pre.exeMtime -ceq $post.exeMtime)；Debug 路径残留进程数=$($left.Count)" + $(if ($left.Count) { '（pid=' + ($left -join ',') + '）' } else { '' }))
        $passN = @($script:Checks | Where-Object { $_.ok }).Count; $totalN = $script:Checks.Count; $failN = $totalN - $passN
        $result = [ordered]@{
            runId = $RunId; startedAt = $script:StartedAt.ToString('o'); finishedAt = (Get-Date).ToString('o'); fatal = $script:Fatal
            pass = $passN; fail = $failN; total = $totalN; exitCode = $(if ($failN -eq 0 -and -not $script:Fatal -and $totalN -ge 10) { 0 } else { 1 })
            repoRoot = $script:RepoRoot; exe = $script:Exe; preBinary = $pre; postBinary = $post; fakeProviderLog = $script:FakeLog; rawLog = $script:RawLog; runDir = $script:RunDir
            checks = @($script:Checks)
        }
        $failList = @($script:Checks | Where-Object { -not $_.ok } | ForEach-Object { $_.id + ' ' + $_.desc + ' :: ' + $_.detail })
        Write-Utf8 (Join-Path $script:RunDir 'checks.json') (($result | ConvertTo-Json -Depth 16) + "`n") $false
        $exitCode = [int]$result.exitCode
        Out-Line ("==================== 汇总：PASS=$passN FAIL=$failN TOTAL=$totalN FATAL=«$($script:Fatal)» exit=$exitCode ====================")
        if ($failN -gt 0) { foreach ($f in $failList) { Out-Line ('FAILED -> ' + $f) } }
        Out-Line ("原始 UIA 日志：$($script:RawLog)")
        Out-Line ("假 Provider 日志：$($script:FakeLog)")
        Out-Line ("结构化结果：$((Join-Path $script:RunDir 'checks.json'))")
        if ($KeepData) { Out-Line '已按 -KeepData 保留隔离数据目录（默认也保留在 runs\<RunId>\ 下供复核）' }
    } catch { Write-Host ("写结果异常：" + $_.Exception.Message); $exitCode = 1 }
    try { $script:LogWriter.Flush(); $script:LogWriter.Dispose() } catch { }
}
exit $exitCode
