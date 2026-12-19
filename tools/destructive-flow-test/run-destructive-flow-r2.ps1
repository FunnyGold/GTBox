#requires -Version 5.1
<#
GTBox 破坏性回归A：真实 UI（Windows UIAutomation + InvokePattern）实测
  扫描重复原文 -> 补齐重复译文（保存验证） -> 写回游戏文件… -> 撤销上次写回 -> 再次写回 -> 还原最近备份…
隔离：全部写操作只发生在 -AuditRoot 下的 games\ / data\；样本来自 tests\fixtures\DemoMv 的副本（不写仓库夹具、不写 H 盘）。
必须用 Windows PowerShell 5.1 STA 运行：
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tools\destructive-flow-test\run-destructive-flow.ps1
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = 'E:\Downloads\DeepSeek\GTBox',
    [string]$AuditRoot = 'E:\Downloads\DeepSeek\gtbox-audit-20261218\destructive-flow-r2',
    [string]$Stamp = '',
    [string]$SettingsTemplate = 'E:\Downloads\DeepSeek\gtbox-audit-20261218\queue-ui-selftest-iso\settings.json'
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

if (-not ('DfNative' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class DfNative {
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
[void][DfNative]::SetProcessDPIAware()

$script:StartedAt = Get-Date
if (-not $Stamp) { $Stamp = $script:StartedAt.ToString('yyyyMMdd-HHmmss') }
$script:RepoRoot = [IO.Path]::GetFullPath($RepoRoot).TrimEnd('\')
$script:AuditRoot = [IO.Path]::GetFullPath($AuditRoot).TrimEnd('\')
$script:DataDir = Join-Path $script:AuditRoot 'data'
$script:GameDir = Join-Path $script:AuditRoot 'games\DemoMv-DF'
$script:RunDir = Join-Path $script:AuditRoot ('runs\' + $Stamp)
$script:EvidenceDir = Join-Path $script:RepoRoot ('tools\destructive-flow-test\runs\' + $Stamp)
$script:Exe = Join-Path $script:RepoRoot 'src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe'
$script:AppDir = Split-Path -Parent $script:Exe
$script:GameId = 'df-demo-mv'
$script:ProjectPath = Join-Path $script:DataDir ('projects\' + $script:GameId + '.project.json')
$script:Utf8 = New-Object System.Text.UTF8Encoding($false)
$script:Checks = New-Object System.Collections.ArrayList
$script:Timeline = New-Object System.Collections.ArrayList
$script:UiSnaps = New-Object System.Collections.ArrayList
$script:Proc = $null
$script:MainWin = $null

foreach ($d in @($script:RunDir, $script:EvidenceDir)) { if (-not (Test-Path -LiteralPath $d)) { [void](New-Item -ItemType Directory -Path $d -Force) } }

function Now { (Get-Date).ToString('HH:mm:ss.fff') }
function Note([string]$m) { [void]$script:Timeline.Add((Now) + ' ' + $m); Write-Host ((Now) + ' ' + $m) }
function Check([string]$id, [string]$desc, [bool]$ok, [string]$detail = '') {
    [void]$script:Checks.Add([ordered]@{ id = $id; desc = $desc; ok = $ok; detail = $detail })
    $tag = if ($ok) { 'PASS' } else { 'FAIL' }
    Write-Host ("[{0}] {1} {2} :: {3}" -f $tag, $id, $desc, $detail)
}
function Write-TextFile([string]$path, [string]$text) {
    $dir = Split-Path -Parent $path; if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void](New-Item -ItemType Directory -Path $dir -Force) }
    [IO.File]::WriteAllText($path, $text, $script:Utf8)
}
function Save-Ev([string]$name, $obj) {
    $p = Join-Path $script:EvidenceDir $name
    Write-TextFile $p (($obj | ConvertTo-Json -Depth 16) + "`n")
    return $p
}
function Get-Sha256([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }
function Get-DirHashes([string]$dir) {
    $out = [ordered]@{}
    foreach ($f in @(Get-ChildItem -LiteralPath $dir -Recurse -File -Force | Sort-Object FullName)) {
        $rel = $f.FullName.Substring($dir.Length + 1).Replace('\', '/')
        $out[$rel] = [ordered]@{ sha256 = (Get-Sha256 $f.FullName); size = [long]$f.Length }
    }
    return $out
}
function Read-SharedText([string]$path) {
    for ($i = 0; $i -lt 20; $i++) {
        try {
            $fs = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)
            $sr = New-Object IO.StreamReader($fs, $script:Utf8); $t = $sr.ReadToEnd(); $sr.Close(); $fs.Close(); return $t
        } catch { Start-Sleep -Milliseconds 100 }
    }
    throw "无法读取文件：$path"
}
function Get-ProjectOnDisk {
    try { return (Read-SharedText $script:ProjectPath) | ConvertFrom-Json } catch { return $null }
}
function Wait-Until([scriptblock]$cond, [double]$timeoutSec = 10, [int]$pollMs = 150) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $timeoutSec) {
        try { if (& $cond) { return $true } } catch { }
        Start-Sleep -Milliseconds $pollMs
    }
    return $false
}

# ---------------- UIA（EnumWindows 枚举该 pid 的全部顶层 HWND，含 ThemedDialog 模态框） ----------------
function Get-PidHwnds([int]$AppPid) {
    $out = @()
    foreach ($h in [DfNative]::WindowsOf($AppPid)) { $out += $h }
    return $out
}
function Get-PidWindowInfos([int]$AppPid) {
    $list = @()
    foreach ($h in Get-PidHwnds $AppPid) {
        $list += [pscustomobject]@{ Hwnd = $h; Visible = [bool][DfNative]::IsWindowVisible($h); Title = [DfNative]::TitleOf($h); Class = [DfNative]::ClassOf($h) }
    }
    return $list
}
function Get-TopWindows([int]$AppPid) {
    # 兼容旧调用：返回可见顶层窗口的 AutomationElement（用 FromHandle，不依赖 UIA Root 树）
    $out = @()
    foreach ($h in Get-PidHwnds $AppPid) {
        try { if ([DfNative]::IsWindowVisible($h)) { $out += [System.Windows.Automation.AutomationElement]::FromHandle($h) } } catch { }
    }
    return $out
}
function Get-UiSnapshot($Win) {
    $texts = New-Object System.Collections.ArrayList
    $buttons = New-Object System.Collections.ArrayList
    $edits = New-Object System.Collections.ArrayList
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
                $val = ''
                try { $val = [string]$e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { }
                [void]$edits.Add([ordered]@{ value = $val; offscreen = [bool]$e.Current.IsOffscreen })
            }
        } catch { }
    }
    return [pscustomobject]@{ at = (Get-Date).ToString('o'); title = [string]$Win.Current.Name; texts = @($texts); buttons = @($buttons); edits = @($edits) }
}
function Save-Ui($Label, $Win = $null) {
    if ($null -eq $Win) { $Win = $script:MainWin }
    $snap = Get-UiSnapshot $Win
    $seq = $script:UiSnaps.Count + 1
    $p = Join-Path $script:EvidenceDir ("{0:00}-{1}.ui.json" -f $seq, $Label)
    Write-TextFile $p (($snap | ConvertTo-Json -Depth 10) + "`n")
    [void]$script:UiSnaps.Add([ordered]@{ seq = $seq; label = $Label; path = $p })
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
function Get-TextsMatching($Snap, [string]$Pattern) { return @($Snap.texts | Where-Object { $_ -match $Pattern }) }

function Get-Dialogs([int]$AppPid) {
    # 通用弹窗识别：不依赖 AutomationId（写回确认框可能使用不同模板/控件名）。
    # 枚举该 pid 的所有可见顶层 HWND（EnumWindows）；排除主窗口后，凡含 确定/知道了/取消 按钮的窗口均视为 ThemedDialog 类弹窗，
    # 文本取该窗口全部 Text 控件拼接，OK/Cancel 按按钮 Name 识别。
    $out = New-Object System.Collections.ArrayList
    try {
        $mainHwnd = [IntPtr]::Zero
        if ($script:MainWin) { try { $mainHwnd = [IntPtr]$script:MainWin.Current.NativeWindowHandle } catch { } }
        foreach ($h in Get-PidHwnds $AppPid) {
            try {
                if (-not [DfNative]::IsWindowVisible($h)) { continue }
                if ($h -eq $mainHwnd) { continue }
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
                [void]$out.Add([pscustomobject]@{ Element = $w; Hwnd = $h; Title = $winTitle; Message = $msg; OkElement = $ok; CancelElement = $(if ($cancelUsable) { $cancel } else { $null }); OkName = [string]$ok.Current.Name; CancelName = $(if ($cancelUsable) { [string]$cancel.Current.Name } else { '' }); WindowClass = [DfNative]::ClassOf($h) })
            } catch { }
        }
    } catch { }
    return @($out)
}
function Save-WindowList([string]$Label, [int]$AppPid) {
    $infos = @()
    foreach ($i in Get-PidWindowInfos $AppPid) { $infos += [ordered]@{ hwnd = ('0x' + $i.Hwnd.ToInt64().ToString('X')); visible = $i.Visible; title = $i.Title; cls = $i.Class } }
    $p = Join-Path $script:EvidenceDir ("{0}.windows.json" -f $Label)
    Write-TextFile $p (($infos | ConvertTo-Json -Depth 6) + "`n")
    return $infos
}
function Wait-Dialog([int]$AppPid, [string]$Pattern, [double]$TimeoutSec = 12) {
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        foreach ($d in @(Get-Dialogs $AppPid)) { if (([string]$d.Message) -match $Pattern) { return $d } }
        Start-Sleep -Milliseconds 120
    }
    $winList = Save-WindowList ('timeout-dialog-' + ($Pattern -replace '[^\w\u4e00-\u9fff]', '_')) $AppPid
    Write-Host ("  ! Wait-Dialog 超时 pattern=«" + $Pattern + "» 顶层窗口=" + (($winList | ForEach-Object { '[' + $_.title + '|' + $_.cls + '|vis=' + $_.visible + ']' }) -join ' '))
    return $null
}
function Invoke-DialogButton($Dialog, [ValidateSet('Ok', 'Cancel')][string]$Which) {
    $el = if ($Which -eq 'Ok') { $Dialog.OkElement } else { $Dialog.CancelElement }
    if ($null -eq $el) { return $false }
    try { $el.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); return $true } catch { return $false }
}
function Wait-DialogsGone([int]$AppPid, [double]$TimeoutSec = 8) {
    return (Wait-Until { @(Get-Dialogs $AppPid).Count -eq 0 } $TimeoutSec 120)
}
function Save-Screenshot([string]$Label, $Win) {
    try {
        $hwnd = [IntPtr]$Win.Current.NativeWindowHandle
        [void][DfNative]::ShowWindow($hwnd, 9)
        [void][DfNative]::SetForegroundWindow($hwnd)
        Start-Sleep -Milliseconds 350
        $r = New-Object DfNative+RECT
        if (-not [DfNative]::GetWindowRect($hwnd, [ref]$r)) { return }
        $w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
        if ($w -le 0 -or $h -le 0) { return }
        $bmp = New-Object System.Drawing.Bitmap($w, $h)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($r.Left, $r.Top, 0, 0, (New-Object System.Drawing.Size($w, $h)))
        $g.Dispose()
        $p = Join-Path $script:EvidenceDir ($Label + '.png')
        $bmp.Save($p, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    } catch { }
}

function Save-DialogEvidence([string]$Label, $Dialog) {
    $obj = [ordered]@{ label = $Label; at = (Get-Date).ToString('o'); hwnd = ('0x' + $Dialog.Hwnd.ToInt64().ToString('X')); title = $Dialog.Title; message = $Dialog.Message; okName = $Dialog.OkName; cancelName = $Dialog.CancelName; windowClass = $Dialog.WindowClass }
    $p = Save-Ev ("{0}.dialog.json" -f $Label) $obj
    Write-Host ("  dialog[{0}] hwnd={1} title=«{2}» ok=«{3}» cancel=«{4}» msg=«{5}»" -f $Label, $obj.hwnd, $Dialog.Title, $Dialog.OkName, $Dialog.CancelName, (($Dialog.Message -replace "`r?`n", ' / ')))
    try {
        $r = New-Object DfNative+RECT
        if ([DfNative]::GetWindowRect($Dialog.Hwnd, [ref]$r)) {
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

# ===================== 1) 准备隔离样本、数据目录 =====================
Note "准备隔离目录 AuditRoot=$script:AuditRoot"
if (-not $script:AuditRoot.StartsWith('E:\Downloads\DeepSeek\gtbox-audit-', [StringComparison]::OrdinalIgnoreCase)) { throw "拒绝清理非审计根：$script:AuditRoot" }
foreach ($p in @($script:DataDir, (Join-Path $script:AuditRoot 'games'))) {
    $full = [IO.Path]::GetFullPath($p)
    if (-not $full.StartsWith($script:AuditRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "隔离路径校验失败：$full" }
    if (Test-Path -LiteralPath $full) { Remove-Item -LiteralPath $full -Recurse -Force }
}
[void](New-Item -ItemType Directory -Path $script:GameDir -Force)
[void](New-Item -ItemType Directory -Path (Join-Path $script:DataDir 'projects') -Force)
[void](New-Item -ItemType Directory -Path (Join-Path $script:DataDir 'backups') -Force)
[void](New-Item -ItemType Directory -Path (Join-Path $script:DataDir 'logs') -Force)

# 1a) 复制 DemoMv 夹具（官方测试用 MV 工程）
$fixture = Join-Path $script:RepoRoot 'tests\fixtures\DemoMv'
if (-not (Test-Path -LiteralPath (Join-Path $fixture 'www\data\Map001.json'))) { throw "找不到 DemoMv 夹具：$fixture" }
Copy-Item -Path (Join-Path $fixture '*') -Destination $script:GameDir -Recurse -Force

# 1b) 构造可在 Normalize 后真正相等的重复原文（原始字符串不同）：
#     Map001 台词改全角空格变体（U+3000），Map002 插入半角空格变体。Normalize 把 U+3000 归一为空格并压缩空白 → 两者都等于「旅の人、 ようこそ。」
#     但原始键不同：不补齐时 ExpandByText 不会替 Map002 写入；补齐后 df-2 才拿到译文并被写回。
$origA = '旅の人、' + [char]0x3000 + 'ようこそ。'
$origB = '旅の人、 ようこそ。'
$map1 = Join-Path $script:GameDir 'www\data\Map001.json'
$m1 = [IO.File]::ReadAllText($map1, [Text.Encoding]::UTF8)
if ($m1.IndexOf('旅の人、ようこそ。') -lt 0) { throw 'Map001.json 找不到改动锚点' }
$m1 = $m1.Replace('旅の人、ようこそ。', $origA)
[IO.File]::WriteAllText($map1, $m1, $script:Utf8)
$map2 = Join-Path $script:GameDir 'www\data\Map002.json'
$m2 = [IO.File]::ReadAllText($map2, [Text.Encoding]::UTF8)
$anchor = '{"code":405,"parameters":["我が名は闇の王。"]}'
$insert = '{"code":401,"parameters":["' + $origB + '"]},' + $anchor
if ($m2.IndexOf($anchor) -lt 0) { throw 'Map002.json 找不到插入锚点' }
$m2new = $m2.Replace($anchor, $insert)
[IO.File]::WriteAllText($map2, $m2new, $script:Utf8)
Note ('样本副本已构造：Map001 list[1]=全角空格变体(len=' + $origA.Length + ')；Map002 list[2]=半角空格变体(len=' + $origB.Length + ')；Normalize 后均为「旅の人、 ようこそ。」')

# 1c) 手工构造项目 JSON（模拟此前扫描得到、含重复原文条目的项目）：df-1/df-3 已译，df-2 重复原文但未译
$nowMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
$projObj = [ordered]@{
    LastPatchBackupId = $null
    GameId = $script:GameId
    GameTitle = 'DemoMv 破坏性回归'
    EngineId = 'mv'
    SourceLang = 'ja'
    TargetLang = 'zh-CN'
    ProviderId = 'echo'
    CreatedAt = $nowMs
    UpdatedAt = $nowMs
    Revision = 0
    Segments = @(
        [ordered]@{ Id = 'df-1'; File = 'www/data/Map001.json'; Locator = 'events[0].pages[0].list[1].parameters[0]'; Original = $origA; Translated = '旅行者，欢迎。'; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' },
        [ordered]@{ Id = 'df-2'; File = 'www/data/Map002.json'; Locator = 'events[0].pages[0].list[2].parameters[0]'; Original = $origB; Translated = ''; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' },
        [ordered]@{ Id = 'df-3'; File = 'www/data/Map002.json'; Locator = 'events[0].pages[0].list[1].parameters[0]'; Original = 'よくぞここまで来たな、勇者よ。'; Translated = '竟能来到这里啊，勇者。'; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' }
    )
}
Write-TextFile $script:ProjectPath (($projObj | ConvertTo-Json -Depth 12) + "`n")

# 1d) 设置：复制既有隔离 settings 模板并覆盖关键字段（禁用自动检查更新/封面扫描，避免干扰）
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

# 1e) 隔离 library.json：只登记这个副本游戏
$lib = @([ordered]@{
    Id = $script:GameId; ExePath = (Join-Path $script:GameDir 'Game.exe'); RootDir = $script:GameDir
    EngineId = 'mv'; EngineName = 'RPG Maker MV'; Title = 'DemoMv 破坏性回归'; TitleTranslated = ''
    CoverPath = ''; AddedAt = $nowMs; LastLaunchAt = 0; Notes = 'destructive-flow-test isolated copy'; Favorite = $false; RunInJapanese = $false; TagIds = @()
})
Write-TextFile (Join-Path $script:DataDir 'library.json') ((ConvertTo-Json -InputObject $lib -Depth 8) + "`n")

# 1f) 原始哈希
$hashInitial = Get-DirHashes $script:GameDir
[void](Save-Ev '00-initial-hashes.json' $hashInitial)
[void](Save-Ev '00-initial-project.json' $projObj)
$shaInitialMap1 = $hashInitial['www/data/Map001.json'].sha256
$shaInitialMap2 = $hashInitial['www/data/Map002.json'].sha256
$origFiles = @($hashInitial.Keys)

# ===================== 2) 启动真实 Debug exe =====================
if (-not (Test-Path -LiteralPath $script:Exe)) { throw "找不到 Debug exe：$script:Exe" }
Note "启动 $script:Exe（GTBOX_DATA_DIR=$script:DataDir，GTBOX_NEWFRONT_PAGE=1）"
$env:GTBOX_DATA_DIR = $script:DataDir
$env:GTBOX_NEWFRONT_PAGE = '1'
$script:Proc = Start-Process -FilePath $script:Exe -WorkingDirectory $script:AppDir -PassThru
Remove-Item Env:\GTBOX_DATA_DIR -ErrorAction SilentlyContinue
Remove-Item Env:\GTBOX_NEWFRONT_PAGE -ErrorAction SilentlyContinue
$appPid = [int]$script:Proc.Id

$found = Wait-Until {
    foreach ($w in @(Get-TopWindows $appPid)) {
        try { if ($null -ne (Find-UiButton $w '写回游戏文件')) { $script:MainWin = $w; return $true } } catch { }
    }
    return $false
} 45 250
if (-not $found) {
    $tops = @(Get-TopWindows $appPid) | ForEach-Object { try { $_.Current.Name } catch { '?' } }
    Check 'UI-01' '启动 Debug GTBox 并进入新 Shell 翻译中心' $false ('top windows=' + ($tops -join ' | '))
    throw '主窗口未在 45 秒内出现'
}
Check 'UI-01' '启动 Debug GTBox 并进入新 Shell 翻译中心' $true ('pid=' + $appPid + ' title=' + $script:MainWin.Current.Name)
$winStartup = Save-WindowList '01-startup-windows' $appPid
Note ('启动后该 pid 顶层窗口：' + (($winStartup | ForEach-Object { '[' + $_.title + '|' + $_.cls + '|vis=' + $_.visible + ']' }) -join ' '))

# 等项目加载：写回按钮可用、撤销按钮禁用
$loaded = Wait-Until {
    $snap = Get-UiSnapshot $script:MainWin
    $apply = Get-ButtonState $snap '写回游戏文件'
    return ($null -ne $apply -and $apply.enabled)
} 30 300
$snap0 = Save-Ui 'loaded'
Save-Screenshot '01-loaded' $script:MainWin
$bApply0 = Get-ButtonState $snap0 '写回游戏文件'
$bUndo0 = Get-ButtonState $snap0 '撤销上次写回'
$bRestore0 = Get-ButtonState $snap0 '还原最近备份'
$bScan0 = Get-ButtonState $snap0 '扫描重复原文'
$bFill0 = Get-ButtonState $snap0 '补齐重复译文'
Note ("loaded: apply=" + $bApply0.enabled + " undo=" + $bUndo0.enabled + " restoreLatest=" + $bRestore0.enabled + " scan=" + $bScan0.enabled + " fill=" + $bFill0.enabled)
Check 'UI-02' '项目随游戏自动载入，翻译工具条按钮状态正确（写回/扫描/补齐/还原可用，撤销初始禁用）' ($loaded -and $bApply0.enabled -and $bUndo0.enabled -eq $false -and $bRestore0.enabled -and $bScan0.enabled -and $bFill0.enabled) ("apply=$($bApply0.enabled) undo=$($bUndo0.enabled) restore=$($bRestore0.enabled) scan=$($bScan0.enabled) fill=$($bFill0.enabled)")
$projBeforeFill = Get-ProjectOnDisk
$beforeFillDone = @($projBeforeFill.Segments | Where-Object { $_.Translated }).Count
Check 'DATA-01' '初始项目：3 条中 2 条已译，重复原文条目 df-2 为空' ($beforeFillDone -eq 2 -and (($projBeforeFill.Segments | Where-Object { $_.Id -eq 'df-2' }).Translated -eq '')) ("已译=$beforeFillDone")

# ===================== 3) 扫描重复原文 =====================
Note '点击「扫描重复原文」'
$okScan = Invoke-UiButton $script:MainWin '扫描重复原文'
Check 'DUP-01' 'UIA InvokePattern 点击「扫描重复原文」成功' $okScan
Start-Sleep -Milliseconds 800
$snap1 = Save-Ui 'after-scan-duplicates'
$dupText1 = @($snap1.texts | Where-Object { $_ -match '组重复' })
$dupStatus1 = ($dupText1 | Select-Object -First 1)
Note ("扫描后 UI 文案：" + ($dupText1 -join ' || '))
Check 'DUP-02' 'UI 显示重复扫描结果：1 组重复、可补齐 1 条' (($dupText1 -join '|') -match '1 组重复' -and ($dupText1 -join '|') -match '可补齐 1 条') ("texts=" + ($dupText1 -join ' || '))

# ===================== 4) 补齐重复译文 =====================
Note '点击「补齐重复译文」并等待 Info 对话框'
$okFill = Invoke-UiButton $script:MainWin '补齐重复译文'
Check 'DUP-03' 'UIA InvokePattern 点击「补齐重复译文」成功' $okFill
$dFill = Wait-Dialog $appPid '重复原文的译文补齐' 12
if ($null -eq $dFill) { $dFill = Wait-Dialog $appPid '补齐' 3 }
$fillOk = $false
if ($dFill) {
    [void](Save-DialogEvidence 'dup-fill-info' $dFill)
    $fillOk = ($dFill.Message -match '补齐：1 条') -and ($dFill.OkName -eq '知道了')
    Check 'DUP-04' '补齐后弹出 Info 提示「…补齐：1 条」并说明需回写' $fillOk (($dFill.Message -replace "`r?`n", ' / '))
    $clicked = Invoke-DialogButton $dFill 'Ok'
    [void](Wait-DialogsGone $appPid 8)
} else {
    Check 'DUP-04' '补齐后弹出 Info 提示' $false '未出现提示对话框'
}

# 等后台保存队列把补齐结果落盘
$savedDisk = Wait-Until {
    $p = Get-ProjectOnDisk
    if ($null -eq $p) { return $false }
    $s2 = $p.Segments | Where-Object { $_.Id -eq 'df-2' }
    return ($null -ne $s2 -and $s2.Translated -eq '旅行者，欢迎。')
} 10 200
$projAfterFill = Get-ProjectOnDisk
[void](Save-Ev '03-project-after-fill.json' $projAfterFill)
$sA = $projAfterFill.Segments | Where-Object { $_.Id -eq 'df-1' }
$sB = $projAfterFill.Segments | Where-Object { $_.Id -eq 'df-2' }
$sC = $projAfterFill.Segments | Where-Object { $_.Id -eq 'df-3' }
Check 'DUP-05' '「补齐重复译文」把已有译文套给空条目并保存到 project JSON（df-2=旅行者，欢迎。）' ($savedDisk -and $sB.Translated -eq '旅行者，欢迎。' -and $sA.Translated -eq '旅行者，欢迎。' -and $sC.Translated -eq '竟能来到这里啊，勇者。') ("df-2='" + $sB.Translated + "'；已译=" + @($projAfterFill.Segments | Where-Object { $_.Translated }).Count + "/3")
$afterFillDone = @($projAfterFill.Segments | Where-Object { $_.Translated }).Count
Start-Sleep -Milliseconds 700
$snap2 = Save-Ui 'after-fill-duplicates'
$dupText2 = @($snap2.texts | Where-Object { $_ -match '组重复|没有可补' })
Note ("补齐后 UI 文案：" + ($dupText2 -join ' || '))
Check 'DUP-06' '补齐后 UI 重复状态刷新（可补齐 0 条 / 无重复）' (($dupText2 -join '|') -match '可补齐 0 条' -or ($dupText2 -join '|') -match '没有可补') ("texts=" + ($dupText2 -join ' || '))

# ===================== 5) 写回游戏文件… =====================
Note '点击「写回游戏文件…」'
$okApply = Invoke-UiButton $script:MainWin '写回游戏文件'
Check 'PATCH-01' 'UIA InvokePattern 点击「写回游戏文件…」成功' $okApply
$dApply = Wait-Dialog $appPid '确定|写回|DemoMv' 12
if ($dApply) {
    [void](Save-DialogEvidence 'patch-confirm' $dApply)
    $hasBoth = ($dApply.Message -match 'Map001\.json') -and ($dApply.Message -match 'Map002\.json')
    $noMissing = ($dApply.Message -notmatch '缺少译文')
    $hasCancel = ($dApply.CancelName -eq '取消')
    Check 'PATCH-02' '写回确认框：列出预演改动文件（Map001.json + Map002.json，含刚补齐的 df-2 不再“缺少译文”）且带取消' ($hasBoth -and $noMissing -and $hasCancel -and $dApply.OkName -eq '确定') ("title=«" + $dApply.Title + "»")
    $clickedApply = Invoke-DialogButton $dApply 'Ok'
    Check 'PATCH-03' '点击确认框「确定」' $clickedApply

    # 写回期间可能弹出警告 Info（例如回写警告）；自动记录并关闭，不让它卡住
    $infoSeen = $null
    $done = Wait-Until {
        $dl = @(Get-Dialogs $appPid)
        if ($dl.Count -gt 0) {
            foreach ($d in $dl) {
                if ($d.OkName -eq '知道了') { if ($null -eq $infoSeen) { $infoSeen = Save-DialogEvidence 'patch-warning-info' $d }; [void](Invoke-DialogButton $d 'Ok') }
            }
        }
        $p = Get-ProjectOnDisk
        if ($null -eq $p) { return $false }
        if (-not $p.LastPatchBackupId) { return $false }
        $h1 = (Get-Sha256 (Join-Path $script:GameDir 'www\data\Map001.json'))
        $h2 = (Get-Sha256 (Join-Path $script:GameDir 'www\data\Map002.json'))
        return ($h1 -ne $shaInitialMap1 -and $h2 -ne $shaInitialMap2)
    } 25 200
    [void](Wait-DialogsGone $appPid 4)
    Start-Sleep -Milliseconds 800
    $hashAfterApply = Get-DirHashes $script:GameDir
    [void](Save-Ev '04-after-apply-hashes.json' $hashAfterApply)
    $projAfterApply = Get-ProjectOnDisk
    [void](Save-Ev '04-project-after-apply.json' $projAfterApply)
    $snap3 = Save-Ui 'after-apply'
    Save-Screenshot '02-after-apply' $script:MainWin
    $backupId = $projAfterApply.LastPatchBackupId
    $hMap1A = $hashAfterApply['www/data/Map001.json'].sha256
    $hMap2A = $hashAfterApply['www/data/Map002.json'].sha256
    Check 'PATCH-04' '写回完成：两个数据文件 SHA-256 均改变，project JSON 记录 LastPatchBackupId' ($done -and $hMap1A -ne $shaInitialMap1 -and $hMap2A -ne $shaInitialMap2 -and $backupId) ("backupId=" + $backupId + " Map001 " + $shaInitialMap1.Substring(0, 12) + '→' + $hMap1A.Substring(0, 12) + " Map002 " + $shaInitialMap2.Substring(0, 12) + '→' + $hMap2A.Substring(0, 12))

    # 检查写回内容真实落入游戏数据（按 JSON 结构定位，而非仅看 hash）
    $dm1 = ([IO.File]::ReadAllText((Join-Path $script:GameDir 'www\data\Map001.json'), [Text.Encoding]::UTF8)) | ConvertFrom-Json
    $dm2 = ([IO.File]::ReadAllText((Join-Path $script:GameDir 'www\data\Map002.json'), [Text.Encoding]::UTF8)) | ConvertFrom-Json
    $map1Line = $dm1.events[0].pages[0].list[1].parameters[0]
    $map2Line1 = $dm2.events[0].pages[0].list[1].parameters[0]
    $map2Line2 = $dm2.events[0].pages[0].list[2].parameters[0]
    $map2Line3 = $dm2.events[0].pages[0].list[3].parameters[0]
    $contentOk = ($map1Line -eq '旅行者，欢迎。') -and ($map2Line1 -eq '竟能来到这里啊，勇者。') -and ($map2Line2 -eq '旅行者，欢迎。') -and ($map2Line3 -eq '我が名は闇の王。')
    Check 'PATCH-05' '写回内容正确：Map001 list[1] 与 Map002 list[2]（补齐的重复原文）都写入「旅行者，欢迎。」，未列入项目的台词保持原文' $contentOk ("Map001[1]=$map1Line | Map002[1]=$map2Line1 | Map002[2]=$map2Line2 | Map002[3]=$map2Line3")

    # 备份目录/清单
    $gameBackupsRoot = Join-Path $script:DataDir ('backups\' + $script:GameId)
    $backupDir = if ($backupId) { Join-Path $gameBackupsRoot $backupId } else { $null }
    $manifestPath = if ($backupDir) { Join-Path $backupDir 'manifest.json' } else { $null }
    $manifestOk = ($manifestPath -and (Test-Path -LiteralPath $manifestPath))
    $manifest = $null
    if ($manifestOk) {
        $manifest = ([IO.File]::ReadAllText($manifestPath, [Text.Encoding]::UTF8)) | ConvertFrom-Json
        [void](Save-Ev '04-backup-manifest.json' $manifest)
    }
    $filesInBackup = @()
    if ($manifest) { $filesInBackup = @($manifest.Files) + @($manifest.Entries | ForEach-Object { $_.Path }) }
    $backupCovers = ($filesInBackup -contains 'www/data/Map001.json') -and ($filesInBackup -contains 'www/data/Map002.json')
    # 备份 blob 必须存的是“写回前原文”的哈希
    $entryOk = $false
    if ($manifest -and $manifest.Entries) {
        $e1 = $manifest.Entries | Where-Object { $_.Path -eq 'www/data/Map001.json' }
        $e2 = $manifest.Entries | Where-Object { $_.Path -eq 'www/data/Map002.json' }
        $entryOk = ($e1 -and $e2 -and $e1.Sha256.ToLowerInvariant() -eq $shaInitialMap1 -and $e2.Sha256.ToLowerInvariant() -eq $shaInitialMap2)
    }
    $backupFilesAll = @()
    if (Test-Path -LiteralPath $gameBackupsRoot) { $backupFilesAll = @(Get-ChildItem -LiteralPath $gameBackupsRoot -Recurse -File -Force | ForEach-Object { $_.FullName.Substring($script:DataDir.Length + 1).Replace('\', '/') + '  ' + $_.Length }) }
    [void](Save-Ev '04-backup-files.json' $backupFilesAll)
    Check 'BAK-01' '写回前自动生成内容寻址备份（manifest + blobs），清单路径为相对路径且记录的 SHA-256 = 写回前原文' ($manifestOk -and $backupCovers -and $entryOk) ("dir=" + $backupDir + " files=" + ($filesInBackup -join ', ') + " blobs=" + $backupFilesAll.Count)

    # 临时文件残留 / 多余文件
    $afterRel = @($hashAfterApply.Keys)
    $extraFiles = @($afterRel | Where-Object { $origFiles -notcontains $_ })
    $missingFiles = @($origFiles | Where-Object { $afterRel -notcontains $_ })
    $tmpFiles = @($afterRel | Where-Object { $_ -match 'gtbox-tmp|\.tmp$|\.bak$' })
    Check 'PATCH-06' '写回后游戏目录文件集合与初始一致（无 .gtbox-tmp / .tmp / .bak 残留、无缺失）' ($extraFiles.Count -eq 0 -and $missingFiles.Count -eq 0 -and $tmpFiles.Count -eq 0) ("extra=[" + ($extraFiles -join ',') + "] missing=[" + ($missingFiles -join ',') + "] tmp=[" + ($tmpFiles -join ',') + "]")

    # Undo 按钮启用 + 状态文案
    $undoEnabledAfterApply = Wait-Until { $s = Get-UiSnapshot $script:MainWin; $b = Get-ButtonState $s '撤销上次写回'; return ($null -ne $b -and $b.enabled) } 8 200
    $snap3 = Save-Ui 'after-apply-settled'
    $bUndoAfterApply = Get-ButtonState $snap3 '撤销上次写回'
    $bRestoreAfterApply = Get-ButtonState $snap3 '还原最近备份'
    $statusTexts = @($snap3.texts | Where-Object { $_ -match '已更新|备份|已写回|回写' }) | Select-Object -First 8
    Check 'UI-03' '写回完成后「撤销上次写回」按钮由禁用变为可用（HasPatchBackup / UndoPatchCommand 状态刷新）' ($undoEnabledAfterApply -and $bUndoAfterApply.enabled) ("undo.enabled=" + $bUndoAfterApply.enabled + " restore.enabled=" + $bRestoreAfterApply.enabled + " status=" + ($statusTexts -join ' || '))
} else {
    Check 'PATCH-02' '写回确认框出现' $false '未等待到写回确认对话框'
}

# ===================== 6) 撤销上次写回 =====================
if ($dApply) {
    Note '点击「撤销上次写回」'
    $okUndo = Invoke-UiButton $script:MainWin '撤销上次写回'
    Check 'UNDO-01' 'UIA InvokePattern 点击「撤销上次写回」成功（按钮可用）' $okUndo
    $dUndo = Wait-Dialog $appPid '还原到|覆盖' 12
    if ($dUndo) {
        [void](Save-DialogEvidence 'undo-confirm' $dUndo)
        $undoConfirmOk = ($dUndo.Message -match '还原到 .+ 的备份？') -and ($dUndo.Message -match '覆盖 2 个游戏文件') -and $dUndo.OkName -eq '确定' -and $dUndo.CancelName -eq '取消'
        Check 'UNDO-02' '撤销前弹出确认框「还原到 … 的备份？将覆盖 2 个游戏文件。」（确定/取消）' $undoConfirmOk (($dUndo.Message -replace "`r?`n", ' / '))
        [void](Invoke-DialogButton $dUndo 'Ok')
        $dUndoInfo = Wait-Dialog $appPid '还原|备份' 15
        if ($dUndoInfo) { [void](Save-DialogEvidence 'undo-result-info' $dUndoInfo); $clickedInfo = Invoke-DialogButton $dUndoInfo 'Ok'; [void](Wait-DialogsGone $appPid 6) } else { Check 'UNDO-03' '撤销后弹出结果提示' $false '未出现 Info 对话框' }
        $restored = Wait-Until {
            $h1 = Get-Sha256 (Join-Path $script:GameDir 'www\data\Map001.json')
            $h2 = Get-Sha256 (Join-Path $script:GameDir 'www\data\Map002.json')
            return ($h1 -eq $shaInitialMap1 -and $h2 -eq $shaInitialMap2)
        } 18 200
        $hashAfterUndo = Get-DirHashes $script:GameDir
        [void](Save-Ev '05-after-undo-hashes.json' $hashAfterUndo)
        $allSameAfterUndo = $true
        foreach ($k in $origFiles) { if ($hashAfterUndo[$k].sha256 -ne $hashInitial[$k].sha256) { $allSameAfterUndo = $false } }
        $sameSetAfterUndo = (@($hashAfterUndo.Keys).Count -eq $origFiles.Count)
        $undoExtra = @($hashAfterUndo.Keys | Where-Object { $origFiles -notcontains $_ })
        Check 'UNDO-03' '撤销后逐文件 SHA-256 与写回前完全一致（所有原始文件），无临时/新增文件残留' ($restored -and $allSameAfterUndo -and $sameSetAfterUndo -and $undoExtra.Count -eq 0) ("Map001=" + $hashAfterUndo['www/data/Map001.json'].sha256.Substring(0, 12) + " Map002=" + $hashAfterUndo['www/data/Map002.json'].sha256.Substring(0, 12) + " initial=" + $shaInitialMap1.Substring(0, 12) + '/' + $shaInitialMap2.Substring(0, 12) + " 文件数=" + @($hashAfterUndo.Keys).Count + "/" + $origFiles.Count + " extra=[" + ($undoExtra -join ',') + "]")
        $projAfterUndo = Get-ProjectOnDisk
        [void](Save-Ev '05-project-after-undo.json' $projAfterUndo)
        Check 'UNDO-04' '撤销后 project JSON 的 LastPatchBackupId 清空，但备份本身保留（仍可手动还原）' ($null -eq $projAfterUndo.LastPatchBackupId -and (Test-Path -LiteralPath $manifestPath)) ("LastPatchBackupId=" + $projAfterUndo.LastPatchBackupId + " 备份仍在=" + (Test-Path -LiteralPath $manifestPath))
        $undoDisabled = Wait-Until { $s = Get-UiSnapshot $script:MainWin; $b = Get-ButtonState $s '撤销上次写回'; return ($null -ne $b -and -not $b.enabled) } 8 200
        Start-Sleep -Milliseconds 500
        $snap4 = Save-Ui 'after-undo'
        Save-Screenshot '03-after-undo' $script:MainWin
        $bUndoAfterUndo = Get-ButtonState $snap4 '撤销上次写回'
        $bRestoreAfterUndo = Get-ButtonState $snap4 '还原最近备份'
        Check 'UI-04' '撤销完成后「撤销上次写回」重新禁用（无待撤销写回），「还原最近备份」仍可用' ($undoDisabled -and -not $bUndoAfterUndo.enabled -and $bRestoreAfterUndo.enabled) ("undo.enabled=" + $bUndoAfterUndo.enabled + " restore.enabled=" + $bRestoreAfterUndo.enabled)
    } else {
        Check 'UNDO-02' '撤销确认框出现' $false '未等待到撤销确认对话框'
    }

    # ===================== 7) 再次写回 → 还原最近备份 =====================
    if ($dUndoInfo) {
        Note '第二次点击「写回游戏文件…」→ 生成新备份'
        $okApply2 = Invoke-UiButton $script:MainWin '写回游戏文件'
        $dApply2 = Wait-Dialog $appPid '确定|写回|DemoMv' 12
        if ($dApply2) {
            [void](Save-DialogEvidence 'patch2-confirm' $dApply2)
            [void](Invoke-DialogButton $dApply2 'Ok')
            $done2 = Wait-Until {
                $dl = @(Get-Dialogs $appPid)
                foreach ($d in $dl) { if ($d.OkName -eq '知道了') { [void](Save-DialogEvidence 'patch2-warning-info' $d); [void](Invoke-DialogButton $d 'Ok') } }
                $p = Get-ProjectOnDisk
                if ($null -eq $p -or -not $p.LastPatchBackupId) { return $false }
                $h1 = Get-Sha256 (Join-Path $script:GameDir 'www\data\Map001.json')
                return ($h1 -ne $shaInitialMap1)
            } 25 200
            [void](Wait-DialogsGone $appPid 4)
            Start-Sleep -Milliseconds 900
            $projAfterApply2 = Get-ProjectOnDisk
            $backupId2 = $projAfterApply2.LastPatchBackupId
            $hashAfterApply2 = Get-DirHashes $script:GameDir
            [void](Save-Ev '06-second-apply-hashes.json' $hashAfterApply2)
            [void](Save-Ev '06-project-after-second-apply.json' $projAfterApply2)
            $snap5 = Save-Ui 'after-second-apply'
            $undoEnabled2 = $false
            try { $undoEnabled2 = (Get-ButtonState $snap5 '撤销上次写回').enabled } catch { }
            $backupDirsNow = @(Get-ChildItem -LiteralPath $gameBackupsRoot -Directory -Force | Where-Object { $_.Name -ne 'blobs' } | ForEach-Object { $_.Name })
            Check 'PATCH-07' '第二次写回成功：再次生成/关联写回备份，两个数据文件再次变更，「撤销上次写回」再次可用' ($okApply2 -and $done2 -and $backupId2 -and $hashAfterApply2['www/data/Map001.json'].sha256 -ne $shaInitialMap1 -and $hashAfterApply2['www/data/Map001.json'].sha256 -eq $hMap1A -and $undoEnabled2) ("backupId2=" + $backupId2 + " backupDirs=" + ($backupDirsNow -join ',') + " undo.enabled=" + $undoEnabled2)

            Note '点击「还原最近备份…」'
            $okRestore = Invoke-UiButton $script:MainWin '还原最近备份'
            Check 'RESTORE-01' 'UIA InvokePattern 点击「还原最近备份…」成功' $okRestore
            $dRestore = Wait-Dialog $appPid '还原到|覆盖' 12
            if ($dRestore) {
                [void](Save-DialogEvidence 'restore-latest-confirm' $dRestore)
                $restoreConfirmOk = ($dRestore.Message -match '还原到 .+ 的备份？') -and ($dRestore.Message -match '覆盖 2 个游戏文件') -and $dRestore.OkName -eq '确定'
                Check 'RESTORE-02' '还原最近备份前弹出确认框（覆盖 2 个游戏文件）' $restoreConfirmOk (($dRestore.Message -replace "`r?`n", ' / '))
                [void](Invoke-DialogButton $dRestore 'Ok')
                $dRestoreInfo = Wait-Dialog $appPid '还原|备份' 15
                if ($dRestoreInfo) { [void](Save-DialogEvidence 'restore-latest-result-info' $dRestoreInfo); [void](Invoke-DialogButton $dRestoreInfo 'Ok'); [void](Wait-DialogsGone $appPid 6) }
                $restored2 = Wait-Until {
                    $h1 = Get-Sha256 (Join-Path $script:GameDir 'www\data\Map001.json')
                    $h2 = Get-Sha256 (Join-Path $script:GameDir 'www\data\Map002.json')
                    return ($h1 -eq $shaInitialMap1 -and $h2 -eq $shaInitialMap2)
                } 18 200
                $hashAfterRestore = Get-DirHashes $script:GameDir
                [void](Save-Ev '07-after-restore-latest-hashes.json' $hashAfterRestore)
                $allSameR = $true
                foreach ($k in $origFiles) { if ($hashAfterRestore[$k].sha256 -ne $hashInitial[$k].sha256) { $allSameR = $false } }
                $restoreExtra = @($hashAfterRestore.Keys | Where-Object { $origFiles -notcontains $_ })
                Check 'RESTORE-03' '「还原最近备份…」后逐文件 SHA-256 与写回前完全一致，无临时/新增文件残留' ($restored2 -and $allSameR -and (@($hashAfterRestore.Keys).Count -eq $origFiles.Count) -and $restoreExtra.Count -eq 0) ("Map001=" + $hashAfterRestore['www/data/Map001.json'].sha256.Substring(0, 12) + " Map002=" + $hashAfterRestore['www/data/Map002.json'].sha256.Substring(0, 12) + " 文件数=" + @($hashAfterRestore.Keys).Count + "/" + $origFiles.Count + " extra=[" + ($restoreExtra -join ',') + "]")
                $projAfterRestore = Get-ProjectOnDisk
                [void](Save-Ev '07-project-after-restore-latest.json' $projAfterRestore)
                $restoreDisabled = Wait-Until { $s = Get-UiSnapshot $script:MainWin; $b = Get-ButtonState $s '撤销上次写回'; return ($null -ne $b -and -not $b.enabled) } 8 200
                Start-Sleep -Milliseconds 600
                $snap6 = Save-Ui 'after-restore-latest'
                Save-Screenshot '04-after-restore-latest' $script:MainWin
                $bUndoAfterRestore = Get-ButtonState $snap6 '撤销上次写回'
                $restoreStatus = @($snap6.texts | Where-Object { $_ -match '还原|备份' }) | Select-Object -First 6
                Check 'RESTORE-04' '还原最近备份后 LastPatchBackupId 清空；「撤销上次写回」禁用；备份记录仍保留' ($null -eq $projAfterRestore.LastPatchBackupId -and $restoreDisabled -and -not $bUndoAfterRestore.enabled -and (Test-Path -LiteralPath $manifestPath)) ("LastPatchBackupId=" + $projAfterRestore.LastPatchBackupId + " undo.enabled=" + $bUndoAfterRestore.enabled + " status=" + ($restoreStatus -join ' || '))
                $restoreDirs = @(Get-ChildItem -LiteralPath $gameBackupsRoot -Directory -Force | Where-Object { $_.Name -ne 'blobs' } | ForEach-Object { $_.Name })
                [void](Save-Ev '07-backup-dirs-after.json' $restoreDirs)
            } else {
                Check 'RESTORE-02' '还原最近备份确认框出现' $false '未等待到确认对话框'
            }
        } else {
            Check 'PATCH-07' '第二次写回确认框出现' $false '未等待到确认对话框'
        }
    }
}

# ===================== 8) 收尾：日志、进程 =====================
Start-Sleep -Milliseconds 600
try {
    if ($script:Proc -and -not $script:Proc.HasExited) {
        [void]$script:Proc.CloseMainWindow()
        if (-not $script:Proc.WaitForExit(6000)) { try { Stop-Process -Id $appPid -Force -ErrorAction SilentlyContinue } catch { } }
    }
} catch { }
Start-Sleep -Milliseconds 500
$logDir = Join-Path $script:DataDir 'logs'
$errLines = @()
if (Test-Path -LiteralPath $logDir) {
    foreach ($lf in @(Get-ChildItem -LiteralPath $logDir -File -Filter '*.log' -ErrorAction SilentlyContinue)) {
        $tail = @(Get-Content -LiteralPath $lf.FullName -Encoding UTF8 -ErrorAction SilentlyContinue | Select-Object -Last 500)
        $hits = @($tail | Where-Object { $_ -match '未处理异常|ERROR|\[错误\]|回写失败|保存翻译项目失败|冲突|Exception' })
        if ($hits.Count -gt 0) { $errLines += ($lf.Name + ': ' + ($hits -join ' || ')) }
    }
}
Check 'LOG-01' '本次运行日志未出现未处理异常/回写失败/保存失败/冲突' ($errLines.Count -eq 0) ($errLines -join ' ;; ')

# 数据目录快照
$dataSnapshot = @(Get-ChildItem -LiteralPath $script:DataDir -Recurse -File -Force -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '\\logs\\' } | ForEach-Object { $_.FullName.Substring($script:DataDir.Length + 1).Replace('\', '/') + '  ' + $_.Length })
[void](Save-Ev '08-data-dir-files.json' $dataSnapshot)
[void](Save-Ev '08-game-dir-final-hashes.json' (Get-DirHashes $script:GameDir))

$failed = @($script:Checks | Where-Object { -not $_.ok })
$pass = @($script:Checks | Where-Object { $_.ok })
$result = [ordered]@{
    stamp = $Stamp; startedAt = $script:StartedAt.ToString('o'); finishedAt = (Get-Date).ToString('o')
    repoRoot = $script:RepoRoot; exe = $script:Exe; exeSha256 = (Get-Sha256 $script:Exe)
    auditRoot = $script:AuditRoot; dataDir = $script:DataDir; gameDir = $script:GameDir
    passed = $pass.Count; failed = $failed.Count
    checks = @($script:Checks); timeline = @($script:Timeline); uiSnapshots = @($script:UiSnaps)
}
Write-TextFile (Join-Path $script:EvidenceDir 'result.json') (($result | ConvertTo-Json -Depth 16) + "`n")
$lines = New-Object System.Collections.ArrayList
[void]$lines.Add("GTBox destructive-flow UI test  $Stamp")
[void]$lines.Add("exe=$($script:Exe)  sha256=$((Get-Sha256 $script:Exe))")
[void]$lines.Add("PASS=$($pass.Count)  FAIL=$($failed.Count)")
foreach ($c in $script:Checks) { [void]$lines.Add(("[{0}] {1} {2} :: {3}" -f $(if ($c.ok) { 'PASS' } else { 'FAIL' }), $c.id, $c.desc, $c.detail)) }
[void]$lines.Add('--- timeline ---')
foreach ($t in $script:Timeline) { [void]$lines.Add($t) }
Write-TextFile (Join-Path $script:EvidenceDir 'summary.txt') (($lines -join "`r`n") + "`r`n")
Write-Host ("RESULT: PASS={0} FAIL={1} evidence={2}" -f $pass.Count, $failed.Count, $script:EvidenceDir)
if ($failed.Count -gt 0) { exit 2 } else { exit 0 }
