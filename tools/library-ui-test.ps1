<#
GTBox 游戏库功能独立 UIA 自动化验收（隔离数据副本）。

范围：只启动现有的 Debug GTBox.exe，读写本次 WorkRoot 下的隔离目录和 docs\evidence；
不 build、不发布、不改生产源码、不写 H 盘真实数据。
请用 Windows PowerShell 5.1 STA 运行：
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File E:\Downloads\DeepSeek\GTBox\tools\library-ui-test.ps1

参数：
  -Scenario All|Core|Scan|Cancel   默认 All
  -EvidenceDir <dir>               默认 docs\evidence\library-ui-e2e-<yyyyMMdd-HHmmss>
  -ScanFillDirs <n>                默认 1800：scan-demo 内额外的非游戏压力目录，使 Progress 可被 UIA 捕获

退出码：0 全部已执行断言 PASS；2 至少一个 FAIL；3 仅 PASS+UNVERIFIED（有未验证项）或执行异常。
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = 'E:\Downloads\DeepSeek\GTBox',
    [string]$WorkRoot = 'E:\Downloads\DeepSeek\library-ui-test',
    [string]$SourceData = 'H:\Game\Other\GTBox\data',
    [ValidateSet('All', 'Core', 'Scan', 'Cancel')]
    [string]$Scenario = 'All',
    [string]$EvidenceDir = '',
    [int]$ScanFillDirs = 1800,
    [int]$LaunchTimeoutSec = 45
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

if (-not ('LibraryUiNative' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class LibraryUiNative {
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
}
'@
}
[void][LibraryUiNative]::SetProcessDPIAware()

$script:StartedAt = Get-Date
$script:Stamp = $script:StartedAt.ToString('yyyyMMdd-HHmmss')
$script:RepoRoot = [IO.Path]::GetFullPath($RepoRoot).TrimEnd('\')
$script:WorkRoot = [IO.Path]::GetFullPath($WorkRoot).TrimEnd('\')
$script:SourceData = [IO.Path]::GetFullPath($SourceData).TrimEnd('\')
$script:RunDir = Join-Path $script:WorkRoot ('runs\' + $script:Stamp)
$script:Exe = Join-Path $script:RepoRoot 'src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe'
$script:AppDir = Split-Path -Parent $script:Exe
if (-not $EvidenceDir) {
    $EvidenceDir = Join-Path $script:RepoRoot ('docs\evidence\library-ui-e2e-' + $script:Stamp)
}
$script:EvidenceDir = [IO.Path]::GetFullPath($EvidenceDir).TrimEnd('\')
$script:Utf8 = New-Object System.Text.UTF8Encoding($false)
$script:Results = New-Object System.Collections.ArrayList
$script:Screenshots = New-Object System.Collections.ArrayList
$script:Cleanup = New-Object System.Collections.ArrayList
$script:Notes = New-Object System.Collections.ArrayList
$script:Findings = New-Object System.Collections.ArrayList
$script:Owned = New-Object System.Collections.ArrayList
$script:Fatal = ''
$script:MenuCache = $null
$script:MenuCacheAt = [datetime]::MinValue

function Write-Utf8File {
    param([string]$Path, [string]$Text)
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void](New-Item -ItemType Directory -Path $dir -Force) }
    [IO.File]::WriteAllText($Path, $Text, $script:Utf8)
}
function Save-Json {
    param([string]$Path, $Object, [int]$Depth = 16)
    Write-Utf8File -Path $Path -Text ($Object | ConvertTo-Json -Depth $Depth)
}
function Save-Text {
    param([string]$Path, [string]$Text)
    Write-Utf8File -Path $Path -Text $Text
}
function Read-JsonPath {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    $fs = $null; $sr = $null
    try {
        $fs = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, ([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
        $sr = New-Object IO.StreamReader($fs, [Text.Encoding]::UTF8, $true)
        $txt = $sr.ReadToEnd()
        if (-not $txt.Trim()) { return $null }
        return ($txt | ConvertFrom-Json)
    } catch { return $null }
    finally { if ($sr) { $sr.Dispose() }; if ($fs) { $fs.Dispose() } }
}
function Get-Sha256File {
    param([string]$Path)
    try {
        if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
        return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
    } catch { return $null }
}
function Get-SourceFingerprint {
    $out = [ordered]@{}
    foreach ($name in @('library.json', 'settings.json', 'glossary.json', 'tags.json')) {
        $p = Join-Path $script:SourceData $name
        $out[$name] = if (Test-Path -LiteralPath $p -PathType Leaf) { Get-Sha256File $p } else { '<absent>' }
    }
    return $out
}

function Initialize-Catalog {
    param([string]$Group, $Items)
    foreach ($it in @($Items)) {
        [void]$script:Results.Add([ordered]@{
            id = $it.id; group = $Group; name = $it.name; status = 'UNVERIFIED';
            detail = '尚未执行（脚本未到达该断言）'; evidence = @()
        })
    }
}
function Set-Result {
    param([string]$Id, [string]$Status, [string]$Detail, [string[]]$Evidence = @())
    $hit = $null
    foreach ($r in $script:Results) { if ($r.id -eq $Id) { $hit = $r; break } }
    if ($null -eq $hit) { throw "内部错误：未登记的结果 ID $Id" }
    $hit.status = $Status
    $hit.detail = $Detail
    $hit.evidence = @($Evidence)
    Write-Host ("[{0}] {1} {2} :: {3}" -f $Status, $Id, $hit.name, $Detail)
}
function Add-Check {
    param([string]$Id, [string]$Name, [bool]$Passed, [string]$Detail, [string[]]$Evidence = @())
    if ($Passed) { Set-Result -Id $Id -Status 'PASS' -Detail $Detail -Evidence $Evidence }
    else { Set-Result -Id $Id -Status 'FAIL' -Detail $Detail -Evidence $Evidence }
}
function Add-Unverified {
    param([string]$Id, [string]$Detail, [string[]]$Evidence = @())
    Set-Result -Id $Id -Status 'UNVERIFIED' -Detail $Detail -Evidence $Evidence
}
function Add-Note([string]$Text) { [void]$script:Notes.Add($Text) }
function Add-Finding([string]$Text) { [void]$script:Findings.Add($Text) }

function Save-EvidenceJson {
    param([string]$Name, $Object)
    $path = Join-Path $script:EvidenceDir $Name
    Save-Json -Path $path -Object $Object
    return $Name
}

# ── 截屏（桌面完整区域可捕获 ContextMenu / ThemedDialog 弹窗）────────────────────
function Capture-Desktop {
    param([string]$Name)
    $bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bmp = New-Object System.Drawing.Bitmap($bounds.Width, $bounds.Height)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.CopyFromScreen($bounds.X, $bounds.Y, 0, 0, $bounds.Size)
        $file = if ($Name.EndsWith('.png')) { $Name } else { $Name + '.png' }
        $full = Join-Path $script:EvidenceDir $file
        $bmp.Save($full, [System.Drawing.Imaging.ImageFormat]::Png)
        [void]$script:Screenshots.Add([ordered]@{ file = $file; kind = 'desktop'; capturedAt = (Get-Date).ToString('o'); width = $bounds.Width; height = $bounds.Height; bytes = (Get-Item -LiteralPath $full).Length })
        return $file
    } finally { $g.Dispose(); $bmp.Dispose() }
}
function Capture-Window {
    param([string]$Name, [IntPtr]$Hwnd)
    if ($Hwnd -eq [IntPtr]::Zero) { return $null }
    $r = New-Object LibraryUiNative+RECT
    if (-not [LibraryUiNative]::GetWindowRect($Hwnd, [ref]$r)) { return $null }
    $w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
    if ($w -le 0 -or $h -le 0) { return $null }
    $bmp = New-Object System.Drawing.Bitmap($w, $h)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.CopyFromScreen($r.Left, $r.Top, 0, 0, (New-Object System.Drawing.Size($w, $h)))
        $file = if ($Name.EndsWith('.png')) { $Name } else { $Name + '-window.png' }
        $full = Join-Path $script:EvidenceDir $file
        $bmp.Save($full, [System.Drawing.Imaging.ImageFormat]::Png)
        [void]$script:Screenshots.Add([ordered]@{ file = $file; kind = 'window'; capturedAt = (Get-Date).ToString('o'); x = $r.Left; y = $r.Top; width = $w; height = $h; bytes = (Get-Item -LiteralPath $full).Length })
        return $file
    } finally { $g.Dispose(); $bmp.Dispose() }
}

# ── UI Automation 基础 ──────────────────────────────────────────────────────────
function Get-TopWindows {
    param([int]$AppPid)
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $AppPid)
    return @([System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children, $cond))
}
function Get-ProcessByAid {
    param([int]$AppPid, [string]$Aid)
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Aid)
    foreach ($w in @(Get-TopWindows $AppPid)) {
        try {
            $el = $w.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
            if ($null -ne $el) { return $el }
        } catch { }
    }
    # 新弹出的 WPF ContextMenu 要从桌面 RootElement 找；只对 3 个菜单项做此回退，
    # 并把一次 RootElement 查询结果缓存约 120ms，避免逐个菜单项/轮询反复全桌面遍历。
    if ($Aid -like 'CardMenu*') {
        try {
            $now = Get-Date
            if ($null -eq $script:MenuCache -or ($now - $script:MenuCacheAt).TotalMilliseconds -gt 120) {
                $pc = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $AppPid)
                $ct = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::MenuItem)
                $both = New-Object System.Windows.Automation.AndCondition($pc, $ct)
                $map = @{}
                $coll = [System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Descendants, $both)
                foreach ($m in @($coll)) {
                    try { $id = [string]$m.Current.AutomationId; if ($id) { $map[$id] = $m } } catch { }
                }
                $script:MenuCache = $map
                $script:MenuCacheAt = $now
            }
            if ($script:MenuCache.ContainsKey($Aid)) { return $script:MenuCache[$Aid] }
        } catch { }
    }
    return $null
}
function Get-ElementsByAid {
    param($Root, [string]$Aid)
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Aid)
    return @($Root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond))
}
function Wait-ProcessByAid {
    param([int]$AppPid, [string]$Aid, [double]$TimeoutSec = 8)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        $el = Get-ProcessByAid $AppPid $Aid
        if ($null -ne $el) { return $el }
        Start-Sleep -Milliseconds 80
    }
    return (Get-ProcessByAid $AppPid $Aid)
}
function Wait-ProcessElementGone {
    param([int]$AppPid, [string]$Aid, [double]$TimeoutSec = 8)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        $el = Get-ProcessByAid $AppPid $Aid
        if ($null -eq $el) { return $true }
        Start-Sleep -Milliseconds 80
    }
    return ($null -eq (Get-ProcessByAid $AppPid $Aid))
}
function Wait-MainWindow {
    param([int]$AppPid, [double]$TimeoutSec = 45)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        foreach ($w in @(Get-TopWindows $AppPid)) {
            try {
                $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'CardMoreButton')
                $el = $w.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
                if ($null -ne $el) { return $w }
            } catch { }
        }
        Start-Sleep -Milliseconds 100
    }
    return $null
}
function Get-CardButtons {
    param($Main)
    $items = @()
    foreach ($el in @(Get-ElementsByAid $Main 'CardMoreButton')) {
        try {
            $b = $el.Current.BoundingRectangle
            $items += [pscustomobject]@{ Element = $el; X = [double]$b.X; Y = [double]$b.Y; Width = [double]$b.Width; Height = [double]$b.Height }
        } catch { }
    }
    return @($items | Sort-Object Y, X | ForEach-Object { $_.Element })
}
function Get-CardForButton {
    param($Button)
    $walk = [System.Windows.Automation.TreeWalker]::RawViewWalker
    $cur = $Button
    for ($i = 0; $i -lt 20; $i++) {
        try { $cur = $walk.GetParent($cur) } catch { break }
        if ($null -eq $cur) { break }
        try {
            $ct = $cur.Current.ControlType.ProgrammaticName
            if ($ct -eq 'ControlType.ListItem' -or $ct -eq 'ControlType.DataItem') { return $cur }
        } catch { break }
    }
    return $null
}
function Find-ByName {
    param($Root, [string]$Name)
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $Name)
    return $Root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
}
function Get-GameForCard {
    param($CardRoot, $LibraryGames)
    if ($null -eq $CardRoot) { return $null }
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $names = @{}
    foreach ($te in @($CardRoot.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond))) {
        try { $n = [string]$te.Current.Name; if ($n) { $names[$n] = $true } } catch { }
    }
    foreach ($g in @($LibraryGames)) {
        try { if ($names.ContainsKey([string]$g.Title)) { return $g } } catch { }
    }
    return $null
}
function Wait-CardCount {
    param($Main, [int]$Expected, [double]$TimeoutSec = 10)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    $count = -1
    while ((Get-Date) -lt $deadline) {
        try { $count = @(Get-CardButtons $Main).Count } catch { $count = -1 }
        if ($count -eq $Expected) { return $count }
        Start-Sleep -Milliseconds 100
    }
    try { return @(Get-CardButtons $Main).Count } catch { return -1 }
}
function Invoke-Uia {
    param($Element)
    if ($null -eq $Element) { return $false }
    try {
        if (-not $Element.Current.IsEnabled) { return $false }
        $Element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        return $true
    } catch { return $false }
}
function Set-UiaValue {
    param($Element, [string]$Value)
    if ($null -eq $Element) { return $false }
    try {
        $Element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($Value)
        return $true
    } catch { return $false }
}
function Get-ToggleState {
    param($Element)
    if ($null -eq $Element) { return 'ABSENT' }
    try { return [string]$Element.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState } catch { return 'UNSUPPORTED' }
}
function Get-BoundsOf {
    param($Element)
    if ($null -eq $Element) { return $null }
    try {
        $b = $Element.Current.BoundingRectangle
        return [ordered]@{ x = [math]::Round($b.X, 1); y = [math]::Round($b.Y, 1); width = [math]::Round($b.Width, 1); height = [math]::Round($b.Height, 1) }
    } catch { return $null }
}
function Get-TopWindowSnapshot {
    param([int]$AppPid)
    $out = @()
    foreach ($w in @(Get-TopWindows $AppPid)) {
        try {
            $out += [ordered]@{
                name = [string]$w.Current.Name; automationId = [string]$w.Current.AutomationId
                controlType = [string]$w.Current.ControlType.ProgrammaticName; className = [string]$w.Current.ClassName
                hwnd = [int64]$w.Current.NativeWindowHandle; offscreen = [bool]$w.Current.IsOffscreen
            }
        } catch { }
    }
    return $out
}
function Find-Dialog {
    param([int]$AppPid)
    foreach ($w in @(Get-TopWindows $AppPid)) {
        try {
            $condMsg = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'MessageText')
            $msgEl = $w.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condMsg)
            if ($null -eq $msgEl) { continue }
            $ok = $w.FindFirst([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'OkButton')))
            $cancel = $w.FindFirst([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'CancelButton')))
            $titleEl = $w.FindFirst([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'TitleText')))
            return [pscustomobject]@{
                Window = $w; Message = [string]$msgEl.Current.Name
                Title = $(if ($titleEl) { [string]$titleEl.Current.Name } else { '' })
                Ok = $ok; Cancel = $cancel
                OkName = $(if ($ok) { [string]$ok.Current.Name } else { '' })
                CancelName = $(if ($cancel) { [string]$cancel.Current.Name } else { '' })
            }
        } catch { }
    }
    return $null
}
function Wait-Dialog {
    param([int]$AppPid, [double]$TimeoutSec = 8)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        $d = Find-Dialog $AppPid
        if ($null -ne $d) { return $d }
        Start-Sleep -Milliseconds 100
    }
    return (Find-Dialog $AppPid)
}
function Wait-DialogGone {
    param([int]$AppPid, [double]$TimeoutSec = 8)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        if ($null -eq (Find-Dialog $AppPid)) { return $true }
        Start-Sleep -Milliseconds 100
    }
    return ($null -eq (Find-Dialog $AppPid))
}
function Get-MenuSnapshot {
    param([int]$AppPid)
    $out = @()
    foreach ($aid in @('CardMenuEditTags', 'CardMenuJapanese', 'CardMenuRemove')) {
        $el = Get-ProcessByAid $AppPid $aid
        if ($null -eq $el) { $out += [ordered]@{ automationId = $aid; present = $false }; continue }
        $out += [ordered]@{
            automationId = $aid; present = $true; name = [string]$el.Current.Name
            controlType = [string]$el.Current.ControlType.ProgrammaticName
            offscreen = [bool]$el.Current.IsOffscreen; enabled = [bool]$el.Current.IsEnabled
            bounds = Get-BoundsOf $el; toggleState = Get-ToggleState $el
        }
    }
    return $out
}

# ── 数据与进程 ──────────────────────────────────────────────────────────────────
function Copy-IsolatedData {
    param([string]$DestDir)
    if (Test-Path -LiteralPath $DestDir) { throw "隔离数据目录意外已存在：$DestDir" }
    [void](New-Item -ItemType Directory -Path $DestDir -Force)
    foreach ($name in @('library.json', 'settings.json', 'glossary.json', 'tags.json')) {
        $src = Join-Path $script:SourceData $name
        if (Test-Path -LiteralPath $src -PathType Leaf) { Copy-Item -LiteralPath $src -Destination (Join-Path $DestDir $name) -Force }
    }
    foreach ($name in @('covers', 'projects')) {
        $src = Join-Path $script:SourceData $name
        if (Test-Path -LiteralPath $src -PathType Container) {
            Copy-Item -LiteralPath $src -Destination (Join-Path $DestDir $name) -Recurse -Force
        }
    }
}
function Start-TestApp {
    param([string]$DataDir, [string]$AutoScan = '')
    [Environment]::SetEnvironmentVariable('GTBOX_DATA_DIR', $DataDir, 'Process')
    [Environment]::SetEnvironmentVariable('GTBOX_NEWFRONT_PAGE', '0', 'Process')
    if ($AutoScan) {
        [Environment]::SetEnvironmentVariable('GTBOX_LIBRARY_AUTOSCAN', $AutoScan, 'Process')
        [Environment]::SetEnvironmentVariable('GTBOX_LIBRARY_AUTOSCAN_DELAY_MS', '600', 'Process')
    } else {
        [Environment]::SetEnvironmentVariable('GTBOX_LIBRARY_AUTOSCAN', $null, 'Process')
        [Environment]::SetEnvironmentVariable('GTBOX_LIBRARY_AUTOSCAN_DELAY_MS', $null, 'Process')
    }
    $p = Start-Process -FilePath $script:Exe -WorkingDirectory $script:AppDir -PassThru
    [void]$script:Owned.Add($p)
    [Environment]::SetEnvironmentVariable('GTBOX_DATA_DIR', $null, 'Process')
    [Environment]::SetEnvironmentVariable('GTBOX_NEWFRONT_PAGE', $null, 'Process')
    [Environment]::SetEnvironmentVariable('GTBOX_LIBRARY_AUTOSCAN', $null, 'Process')
    [Environment]::SetEnvironmentVariable('GTBOX_LIBRARY_AUTOSCAN_DELAY_MS', $null, 'Process')
    return $p
}
function Stop-TestApp {
    param($Proc, [string]$Label)
    $info = [ordered]@{ label = $Label; pid = 0; closeRequested = $false; forced = $false; exited = $false; exitCode = $null }
    if ($null -eq $Proc) { return $info }
    $info.pid = [int]$Proc.Id
    try {
        $Proc.Refresh()
        if (-not $Proc.HasExited) {
            $info.closeRequested = [bool]$Proc.CloseMainWindow()
            if (-not $Proc.WaitForExit(5000)) {
                $Proc.Refresh()
                if (-not $Proc.HasExited) { Stop-Process -Id ([int]$Proc.Id) -Force -ErrorAction SilentlyContinue; $info.forced = $true }
                [void]$Proc.WaitForExit(3000)
            }
        }
        $Proc.Refresh()
        $info.exited = [bool]$Proc.HasExited
        if ($Proc.HasExited) { $info.exitCode = $Proc.ExitCode }
    } catch {
        $info['error'] = $_.Exception.Message
    }
    return $info
}
function Stop-AllOwned {
    foreach ($p in @($script:Owned)) {
        try {
            $p.Refresh()
            if (-not $p.HasExited) { Stop-Process -Id ([int]$p.Id) -Force -ErrorAction SilentlyContinue; [void]$p.WaitForExit(2000) }
        } catch { }
    }
}
function Wait-LibraryCount {
    param([string]$Path, [int]$Expected, [double]$TimeoutSec = 8)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        $lib = Read-JsonPath $Path
        if ($null -ne $lib) {
            $arr = @($lib)
            if ($arr.Count -eq $Expected) { return $true }
        }
        Start-Sleep -Milliseconds 100
    }
    $lib = Read-JsonPath $Path
    return ($null -ne $lib -and @($lib).Count -eq $Expected)
}
function Wait-TagByName {
    param([string]$Path, [string]$Name, [double]$TimeoutSec = 8)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        $tags = Read-JsonPath $Path
        if ($null -ne $tags) {
            foreach ($t in @($tags)) { if ($t -and [string]$t.Name -eq $Name) { return $t } }
        }
        Start-Sleep -Milliseconds 100
    }
    return $null
}
function Wait-TagAbsent {
    param([string]$Path, [string]$Id, [double]$TimeoutSec = 8)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        $tags = Read-JsonPath $Path
        $found = $false
        if ($null -ne $tags) { foreach ($t in @($tags)) { if ($t -and [string]$t.Id -eq $Id) { $found = $true } } }
        if (-not $found) { return $true }
        Start-Sleep -Milliseconds 100
    }
    return $false
}
function Wait-GameBool {
    param([string]$Path, [string]$Id, [string]$Prop, [bool]$Expected, [double]$TimeoutSec = 8)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        $lib = Read-JsonPath $Path
        if ($null -ne $lib) {
            $g = @($lib | Where-Object { $_.Id -eq $Id }) | Select-Object -First 1
            if ($null -ne $g) {
                $val = [bool]$g.$Prop
                if ($val -eq $Expected) { return $true }
            }
        }
        Start-Sleep -Milliseconds 100
    }
    return $false
}
function Get-DirectorySnapshot {
    param([string]$Dir)
    $exists = Test-Path -LiteralPath $Dir -PathType Container
    $files = 0; $bytes = [int64]0
    if ($exists) {
        try {
            $m = @(Get-ChildItem -LiteralPath $Dir -Recurse -Force -File -ErrorAction SilentlyContinue | Measure-Object Length -Sum)
            $files = [int]$m.Count
            $bytes = [int64]$m.Sum
        } catch { }
    }
    return [ordered]@{ rootDir = $Dir; exists = $exists; fileCount = $files; totalBytes = $bytes }
}
function Get-ProjectFilesSnapshot {
    param([string]$DataDir)
    $p = Join-Path $DataDir 'projects'
    $out = @()
    if (Test-Path -LiteralPath $p) {
        $out = @(Get-ChildItem -LiteralPath $p -Recurse -Force -File -ErrorAction SilentlyContinue | ForEach-Object { $_.FullName.Substring($p.Length + 1) } | Sort-Object)
    }
    return $out
}

function Invoke-OpenMenuByIndex {
    param($Main, [int]$Index)
    $cards = @(Get-CardButtons $Main)
    if ($cards.Count -le $Index) { return $false }
    return (Invoke-Uia $cards[$Index])
}
function Wait-MenuReady {
    param([int]$AppPid, [double]$TimeoutSec = 5)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        $snap = @(Get-MenuSnapshot $AppPid)
        $ok = $true
        foreach ($m in $snap) { if (-not $m.present -or $m.offscreen -or -not $m.enabled) { $ok = $false } }
        if ($snap.Count -eq 3 -and $ok) { return $true }
        Start-Sleep -Milliseconds 80
    }
    return $false
}

# ── 断言目录（所有项目预先登记，未执行即 UNVERIFIED，不丢项）────────────────────
Initialize-Catalog -Group '1-初始库与更多菜单' -Items @(
    @{ id='M01'; name='初始库 45 张卡且 CardMoreButton 为可见方框' },
    @{ id='M02'; name='首卡更多菜单三项顺序、文案、可见启用' },
    @{ id='M03'; name='CardMenuJapanese 可勾选（TogglePattern）且初始 Off' },
    @{ id='M04'; name='初始无旧遗留模态框' }
)
Initialize-Catalog -Group '2-标签库' -Items @(
    @{ id='T01'; name='打开标签编辑层且 TagEditorTitle 含首卡游戏名' },
    @{ id='T02'; name='新建绿色 RPG：TagCheck 勾选、tags.json 与 library.json 写入' },
    @{ id='T03'; name='空名与重名提示且不写入' },
    @{ id='T04'; name='完成关闭弹层，首卡显示 RPG chip' },
    @{ id='T05'; name='TagFilter_RPG 仅 1 张卡，TagFilterAll 恢复 45 卡' },
    @{ id='T06'; name='删除临时标签后定义/关联/筛选/chip 均清除' }
)
Initialize-Catalog -Group '3-日语区' -Items @(
    @{ id='J01'; name='开启后 library=true、首卡显示日语区徽标、重开菜单为 On' },
    @{ id='J02'; name='再次切换关闭后 false 且徽标消失' }
)
Initialize-Catalog -Group '4-只移库删除' -Items @(
    @{ id='D01'; name='第二卡删除确认弹窗文案与取消/确定按钮' },
    @{ id='D02'; name='取消后 UI/library 仍 45、文件仍在、无残留弹窗' },
    @{ id='D03'; name='确认后 library/UI 减为 44、Id 删除、标题与计数更新' },
    @{ id='D04'; name='确认后 RootDir/Exe/文件元信息与项目记录仍在、无残留弹窗' }
)
Initialize-Catalog -Group '5-扫描夹具' -Items @(
    @{ id='S01'; name='scan-demo 扫描中可见进度文本/进度条/可用取消按钮' },
    @{ id='S02'; name='扫描进行中取得窗口截图证据' },
    @{ id='S03'; name='扫描结束面板消失、按钮恢复、进程有响应' },
    @{ id='S04'; name='库仅新增 DemoMv（+1）且 ExePath 非空存在' }
)
Initialize-Catalog -Group '6-扫描取消' -Items @(
    @{ id='X01'; name='H:\Game\Other 扫描中可见进度且取消按钮可用' },
    @{ id='X02'; name='取消后进度面板消失、按钮恢复、进程有响应' },
    @{ id='X03'; name='取消后 UI/library 仍 45 且无 H:\Game\Other 条目' }
)
Initialize-Catalog -Group '7-收尾' -Items @(
    @{ id='G01'; name='原 H 数据关键文件哈希全程未变' },
    @{ id='G02'; name='仅关闭本次启动的 Debug 进程，证据保留' }
)

# ── 场景 1：核心 UI（菜单→标签→日语区→删除）──────────────────────────────────
function Invoke-CoreScenario {
    $dir = Join-Path $script:RunDir 'core'
    $data = Join-Path $dir 'data'
    $tagPath = Join-Path $data 'tags.json'
    $libPath = Join-Path $data 'library.json'
    [void](New-Item -ItemType Directory -Path $dir -Force)
    Copy-IsolatedData -DestDir $data
    Add-Note ("核心隔离数据：{0}（仅复制 library/settings/glossary/covers/projects）" -f $data)
    $p = $null; $hwnd = [IntPtr]::Zero
    try {
        $p = Start-TestApp -DataDir $data
        $appPid = [int]$p.Id
        $main = Wait-MainWindow -AppPid $appPid -TimeoutSec $LaunchTimeoutSec
        if ($null -eq $main) { throw "Debug GTBox 主窗口未在 $LaunchTimeoutSec 秒内出现（pid=$appPid）" }
        $hwnd = [IntPtr][int64]$main.Current.NativeWindowHandle
        [void][LibraryUiNative]::ShowWindow($hwnd, 9)
        [void][LibraryUiNative]::SetForegroundWindow($hwnd)
        $n45 = Wait-CardCount -Main $main -Expected 45 -TimeoutSec 20
        Start-Sleep -Milliseconds 350

        $wire = @(Read-JsonPath $libPath)
        # 以 UIA 实际显示顺序识别前三张卡；不用 PowerShell Sort-Object 猜 .NET 的标题排序规则。
        $cardsForOrder = @(Get-CardButtons $main)
        $firstGame = Get-GameForCard -CardRoot (Get-CardForButton $cardsForOrder[0]) -LibraryGames $wire
        $secondGame = Get-GameForCard -CardRoot (Get-CardForButton $cardsForOrder[1]) -LibraryGames $wire
        $thirdGame = Get-GameForCard -CardRoot (Get-CardForButton $cardsForOrder[2]) -LibraryGames $wire
        if ($null -eq $firstGame -or $null -eq $secondGame -or $null -eq $thirdGame) { throw '无法从 UIA 卡片文本匹配前三张库记录' }
        $initialSnapshot = Save-EvidenceJson 'core-00-initial-library.json' -Object ([ordered]@{
            capturedAt=(Get-Date).ToString('o'); libraryCount=@($wire).Count; uiaCardCount=$n45
            firstExpected=$firstGame.Title; secondExpected=$secondGame.Title; thirdExpected=$thirdGame.Title
            topWindows=@(Get-TopWindowSnapshot $appPid)
        })
        $shotInitial = Capture-Window -Name '01-initial-library' -Hwnd $hwnd
        $shotInitialDesk = Capture-Desktop -Name '01-initial-library-desktop'

        # M01 初始卡片及更多按钮方框
        $cards = @(Get-CardButtons $main)
        $badBox = 0; $visibleButtons = 0; $minW = 99999.0; $minH = 99999.0; $maxW = 0.0; $maxH = 0.0
        foreach ($b in $cards) {
            try {
                $r = $b.Current.BoundingRectangle
                if ($r.Width -lt 20 -or $r.Height -lt 20) { $badBox++ }
                if (-not $b.Current.IsOffscreen) { $visibleButtons++ }
                if ($r.Width -gt 0) { $minW=[math]::Min($minW,$r.Width); $maxW=[math]::Max($maxW,$r.Width) }
                if ($r.Height -gt 0) { $minH=[math]::Min($minH,$r.Height); $maxH=[math]::Max($maxH,$r.Height) }
            } catch { $badBox++ }
        }
        $m01ok = (@($wire).Count -eq 45 -and $cards.Count -eq 45 -and $badBox -eq 0 -and $visibleButtons -ge 1)
        Add-Check -Id 'M01' -Name '初始库与更多按钮' -Passed $m01ok -Detail ("library={0} UIA卡={1} 可见更多按钮={2} 非方框={3} 宽={4}~{5} 高={6}~{7}" -f @($wire).Count,$cards.Count,$visibleButtons,$badBox,$minW,$maxW,$minH,$maxH) -Evidence @('core-00-initial-library.json',$shotInitial,$shotInitialDesk)

        # M04 初始无旧遗留模态 / 弹层
        $ovTitle = Get-ProcessByAid $appPid 'TagEditorTitle'
        $ovDone = Get-ProcessByAid $appPid 'TagEditorDoneButton'
        $overlayVisible = (($null -ne $ovTitle -and -not $ovTitle.Current.IsOffscreen) -or ($null -ne $ovDone -and -not $ovDone.Current.IsOffscreen))
        $dialog0 = Find-Dialog $appPid
        $top0 = @(Get-TopWindowSnapshot $appPid)
        $m04ok = (-not $overlayVisible -and $null -eq $dialog0 -and $top0.Count -eq 1)
        Add-Check -Id 'M04' -Name '初始无旧遗留模态' -Passed $m04ok -Detail ("标签编辑层可见={0}; 确认弹窗={1}; 顶层窗口数={2}" -f $overlayVisible,($null -ne $dialog0),$top0.Count) -Evidence @('core-00-initial-library.json')

        # M02/M03 首卡更多菜单
        $opened = Invoke-OpenMenuByIndex -Main $main -Index 0
        $menuReady = $opened -and (Wait-MenuReady -AppPid $appPid -TimeoutSec 5)
        $menu = @(Get-MenuSnapshot $appPid)
        $menuEvidence = Save-EvidenceJson 'core-01-first-menu.json' -Object ([ordered]@{ opened=$opened; ready=$menuReady; items=$menu; topWindows=@(Get-TopWindowSnapshot $appPid) })
        $shotMenu = Capture-Desktop -Name '02-first-card-menu-desktop'
        $mEdit=@($menu | Where-Object {$_.automationId -eq 'CardMenuEditTags'})[0]
        $mJp=@($menu | Where-Object {$_.automationId -eq 'CardMenuJapanese'})[0]
        $mDel=@($menu | Where-Object {$_.automationId -eq 'CardMenuRemove'})[0]
        $allPresent = ($mEdit.present -and $mJp.present -and $mDel.present)
        $namesOk = ($allPresent -and $mEdit.name -eq '打标签…' -and $mJp.name -eq '日语区启动' -and $mDel.name -eq '删除')
        $orderOk = ($allPresent -and $mEdit.bounds.y -lt $mJp.bounds.y -and $mJp.bounds.y -lt $mDel.bounds.y)
        $visibleOk = ($allPresent -and -not $mEdit.offscreen -and -not $mJp.offscreen -and -not $mDel.offscreen -and $mEdit.enabled -and $mJp.enabled -and $mDel.enabled)
        Add-Check -Id 'M02' -Name '首卡更多菜单三项' -Passed ($menuReady -and $namesOk -and $orderOk -and $visibleOk) -Detail ("顺序={0}/{1}/{2} y={3}/{4}/{5} 文案={6}/{7}/{8} 可见可启用={9}" -f $menu[0].automationId,$menu[1].automationId,$menu[2].automationId,$mEdit.bounds.y,$mJp.bounds.y,$mDel.bounds.y,$mEdit.name,$mJp.name,$mDel.name,$visibleOk) -Evidence @($menuEvidence,$shotMenu)
        $jpToggle0 = $mJp.toggleState
        Add-Check -Id 'M03' -Name '日语区启动为可勾选项且初始Off' -Passed ($menuReady -and $jpToggle0 -eq 'Off') -Detail ("CardMenuJapanese ToggleState={0}（WPF 仅 IsCheckable 才暴露 TogglePattern）" -f $jpToggle0) -Evidence @($menuEvidence,$shotMenu)

        # 进入标签编辑器（使用已打开菜单的同一条路径）
        $invEdit = Invoke-Uia (Get-ProcessByAid $appPid 'CardMenuEditTags')
        $titleEl = Wait-ProcessByAid -AppPid $appPid -Aid 'TagEditorTitle' -TimeoutSec 6
        $titleText = if ($titleEl) { [string]$titleEl.Current.Name } else { '' }
        $doneEl = Get-ProcessByAid $appPid 'TagEditorDoneButton'
        $overlayShown = ($null -ne $titleEl -and -not $titleEl.Current.IsOffscreen -and $null -ne $doneEl)
        $t01ok = ($invEdit -and $overlayShown -and $titleText.Contains([string]$firstGame.Title) -and $titleText.StartsWith('给《'))
        Add-Check -Id 'T01' -Name '标签编辑层标题含游戏名' -Passed $t01ok -Detail ("TagEditorTitle=$titleText" ) -Evidence @('02-first-card-menu-desktop.png')
        if (-not $overlayShown) { throw '标签编辑层未打开，后续标签/日语区/删除断言保持 UNVERIFIED' }

        $nameBox = Get-ProcessByAid $appPid 'NewTagNameBox'
        $setName = Set-UiaValue -Element $nameBox -Value 'RPG'
        $greenEl = Get-ProcessByAid $appPid 'NewTagColorGreen'
        $clickGreen = Invoke-Uia $greenEl
        Start-Sleep -Milliseconds 120
        $hintEl = Get-ProcessByAid $appPid 'NewTagColorHint'
        $hintText = if ($hintEl) { [string]$hintEl.Current.Name } else { '' }
        $clickAdd = Invoke-Uia (Get-ProcessByAid $appPid 'AddTagButton')
        $tagRpg = Wait-TagByName -Path $tagPath -Name 'RPG' -TimeoutSec 8
        $tagId = if ($tagRpg) { [string]$tagRpg.Id } else { '' }
        $tagCheck = $null
        if ($tagId) {
            $deadline = (Get-Date).AddSeconds(5)
            while ((Get-Date) -lt $deadline) {
                $tagCheck = Get-ProcessByAid $appPid ('TagCheck_' + $tagId)
                if ($null -ne $tagCheck) { break }
                Start-Sleep -Milliseconds 80
            }
        }
        $checkState = Get-ToggleState $tagCheck
        $libAfterTag = @(Read-JsonPath $libPath)
        $firstAfterTag = @($libAfterTag | Where-Object { $_.Id -eq $firstGame.Id }) | Select-Object -First 1
        $tagIdsFirst = @()
        if ($firstAfterTag -and $firstAfterTag.TagIds) { $tagIdsFirst = @($firstAfterTag.TagIds) }
        $diskTagOk = ($null -ne $tagRpg -and [string]$tagRpg.Name -eq 'RPG' -and [string]$tagRpg.Color -eq '#2F6B45' -and [string]$tagRpg.Id -eq $tagId)
        $libTagOk = ($null -ne $firstAfterTag -and $tagId -and $tagIdsFirst -contains $tagId)
        $tagEvidence = Save-EvidenceJson 'core-02-tag-after-add.json' -Object ([ordered]@{
            capturedAt=(Get-Date).ToString('o'); title=$titleText; hint=$hintText; nameBoxSet=$setName; colorClicked=$clickGreen; addClicked=$clickAdd
            tagId=$tagId; tag=$tagRpg; tagCheckToggleState=$checkState; libraryCount=$libAfterTag.Count
            firstGameId=$firstGame.Id; firstGameTagIds=$tagIdsFirst
        })
        $shotOverlay = Capture-Window -Name '03-tag-editor-rpg' -Hwnd $hwnd
        Add-Check -Id 'T02' -Name '新建绿色RPG并即时保存、勾选' -Passed ($setName -and $clickGreen -and $clickAdd -and $diskTagOk -and $libTagOk -and $checkState -eq 'On') -Detail ("id={0} color={1} TagCheck={2} tags.json=存在 library.TagIds含={3} 颜色提示={4}" -f $tagId,$(if($tagRpg){$tagRpg.Color}else{''}),$checkState,$libTagOk,$hintText) -Evidence @($tagEvidence,$shotOverlay)
        if (-not $tagId) { throw 'RPG 标签未写入，无法继续标签筛选与删除断言' }

        # T03 空名/重名提示且不写入
        [void](Set-UiaValue -Element $nameBox -Value '')
        [void](Invoke-Uia (Get-ProcessByAid $appPid 'AddTagButton'))
        $msg1 = ''; $msg1Visible = $false
        $dl = (Get-Date).AddSeconds(4)
        while ((Get-Date) -lt $dl) {
            $mEl = Get-ProcessByAid $appPid 'TagEditorMessage'
            if ($mEl) { $msg1 = [string]$mEl.Current.Name; $msg1Visible = -not $mEl.Current.IsOffscreen }
            if ($msg1Visible -and $msg1) { break }
            Start-Sleep -Milliseconds 80
        }
        $shotEmpty = Capture-Window -Name '04-tag-empty-error' -Hwnd $hwnd
        [void](Set-UiaValue -Element $nameBox -Value 'rpg')
        [void](Invoke-Uia (Get-ProcessByAid $appPid 'AddTagButton'))
        $msg2 = ''; $msg2Visible = $false
        $dl = (Get-Date).AddSeconds(4)
        while ((Get-Date) -lt $dl) {
            $mEl = Get-ProcessByAid $appPid 'TagEditorMessage'
            if ($mEl) { $msg2 = [string]$mEl.Current.Name; $msg2Visible = -not $mEl.Current.IsOffscreen }
            if ($msg2Visible -and $msg2 -and $msg2 -ne $msg1) { break }
            Start-Sleep -Milliseconds 80
        }
        $shotDup = Capture-Window -Name '05-tag-duplicate-error' -Hwnd $hwnd
        $tagsAfterBad = @(Read-JsonPath $tagPath)
        $libAfterBad = @(Read-JsonPath $libPath)
        $firstAfterBad = @($libAfterBad | Where-Object { $_.Id -eq $firstGame.Id }) | Select-Object -First 1
        $badIds = @()
        if ($firstAfterBad -and $firstAfterBad.TagIds) { $badIds = @($firstAfterBad.TagIds) }
        $t03ok = ($msg1Visible -and $msg1 -like '*不能为空*' -and $msg2Visible -and $msg2 -like '*已存在*' -and $tagsAfterBad.Count -eq 1 -and $badIds.Count -eq 1 -and $badIds -contains $tagId)
        $badEvidence = Save-EvidenceJson 'core-03-tag-validation.json' -Object ([ordered]@{ emptyVisible=$msg1Visible; emptyMessage=$msg1; duplicateVisible=$msg2Visible; duplicateMessage=$msg2; tagsCountAfter=$tagsAfterBad.Count; firstGameTagIdsAfter=$badIds; tagsAfter=$tagsAfterBad })
        Add-Check -Id 'T03' -Name '空名与重名错误不写入' -Passed $t03ok -Detail ("空名提示=«{0}» 重名提示=«{1}» tags={2} TagIds={3}" -f $msg1,$msg2,$tagsAfterBad.Count,$badIds.Count) -Evidence @($badEvidence,$shotEmpty,$shotDup)

        # T04 完成关闭 → 卡片 chip
        $doneClick = Invoke-Uia (Get-ProcessByAid $appPid 'TagEditorDoneButton')
        $overlayGone = Wait-ProcessElementGone -AppPid $appPid -Aid 'TagEditorTitle' -TimeoutSec 5
        Start-Sleep -Milliseconds 350
        $cards1 = @(Get-CardButtons $main)
        $firstRoot = if ($cards1.Count -gt 0) { Get-CardForButton $cards1[0] } else { $null }
        $chipEl = if ($firstRoot) { Find-ByName $firstRoot 'RPG' } else { $null }
        $chipVisible = ($null -ne $chipEl -and -not $chipEl.Current.IsOffscreen)
        $shotTagged = Capture-Window -Name '06-tagged-library' -Hwnd $hwnd
        $t04ok = ($doneClick -and $overlayGone -and $cards1.Count -eq 45 -and $chipVisible)
        $t04ev = Save-EvidenceJson 'core-04-tagged-library.json' -Object ([ordered]@{ overlayGone=$overlayGone; uiaCardCount=$cards1.Count; chipFound=($null -ne $chipEl); chipVisible=$chipVisible; chipBounds=(Get-BoundsOf $chipEl); chipName=$(if($chipEl){[string]$chipEl.Current.Name}else{''}) })
        Add-Check -Id 'T04' -Name '完成后首卡显示RPG chip' -Passed $t04ok -Detail ("弹层消失={0} 卡数={1} chip可见={2} bounds={3}" -f $overlayGone,$cards1.Count,$chipVisible,($(if($chipEl){(Get-BoundsOf $chipEl).y}else{'n/a'}))) -Evidence @($t04ev,$shotTagged)

        # T05 标签筛选：1 张，再全部 45 张
        $filterEl = Get-ProcessByAid $appPid ('TagFilter_' + $tagId)
        $filterInvoke = Invoke-Uia $filterEl
        $oneCount = Wait-CardCount -Main $main -Expected 1 -TimeoutSec 6
        $cardsOne = @(Get-CardButtons $main)
        $onlyRoot = if ($cardsOne.Count -eq 1) { Get-CardForButton $cardsOne[0] } else { $null }
        $onlyTitleEl = if ($onlyRoot) { Find-ByName $onlyRoot ([string]$firstGame.Title) } else { $null }
        $shotFilter = Capture-Window -Name '07-tag-filter-one' -Hwnd $hwnd
        $allBtn = Get-ProcessByAid $appPid 'TagFilterAll'
        $allInvoke = Invoke-Uia $allBtn
        $restoredCount = Wait-CardCount -Main $main -Expected 45 -TimeoutSec 6
        $t05ok = ($filterInvoke -and $oneCount -eq 1 -and $null -ne $onlyTitleEl -and $allInvoke -and $restoredCount -eq 45)
        $t05ev = Save-EvidenceJson 'core-05-tag-filter.json' -Object ([ordered]@{ tagId=$tagId; filterButtonFound=($null -ne $filterEl); filterInvoke=$filterInvoke; countAfterFilter=$oneCount; onlyCardHasFirstTitle=($null -ne $onlyTitleEl); allInvoke=$allInvoke; countAfterAll=$restoredCount })
        Add-Check -Id 'T05' -Name '标签筛选1张并恢复45张' -Passed $t05ok -Detail ("筛选中={0}; 筛选后={1}; 唯一卡标题匹配={2}; 全部标签后={3}" -f $filterInvoke,$oneCount,($null -ne $onlyTitleEl),$restoredCount) -Evidence @($t05ev,$shotFilter)

        # T06 删除临时标签（重新打开首卡菜单→打标签）
        $openedDelTag = Invoke-OpenMenuByIndex -Main $main -Index 0
        $dtMenu = Wait-MenuReady -AppPid $appPid -TimeoutSec 4
        $toEditor = Invoke-Uia (Get-ProcessByAid $appPid 'CardMenuEditTags')
        $editorAgain = Wait-ProcessByAid -AppPid $appPid -Aid 'TagEditorTitle' -TimeoutSec 5
        $delTagBtn = if ($editorAgain) { Get-ProcessByAid $appPid ('TagDelete_' + $tagId) } else { $null }
        $delTagInvoke = Invoke-Uia $delTagBtn
        $dlgTag = Wait-Dialog -AppPid $appPid -TimeoutSec 6
        $tagDlgMsg = if ($dlgTag) { [string]$dlgTag.Message } else { '' }
        $shotDelTagDlg = if ($dlgTag) { Capture-Desktop -Name '08-delete-tag-dialog-desktop' } else { $null }
        $delTagOk = $false
        if ($dlgTag) { $delTagOk = Invoke-Uia $dlgTag.Ok }
        $tagGoneDlg = Wait-DialogGone -AppPid $appPid -TimeoutSec 6
        $tagGoneDisk = Wait-TagAbsent -Path $tagPath -Id $tagId -TimeoutSec 6
        $tagsAfterDel = @()
        $tj = Read-JsonPath $tagPath
        if ($tj) { $tagsAfterDel = @($tj | Where-Object { $_ }) }
        $libAfterDelTag = @(Read-JsonPath $libPath)
        $anyRef = $false
        foreach ($g in $libAfterDelTag) {
            if ($g.TagIds -and @($g.TagIds) -contains $tagId) { $anyRef = $true }
        }
        $tagCheckGone = Wait-ProcessElementGone -AppPid $appPid -Aid ('TagCheck_' + $tagId) -TimeoutSec 4
        $done2 = Invoke-Uia (Get-ProcessByAid $appPid 'TagEditorDoneButton')
        $ov2Gone = Wait-ProcessElementGone -AppPid $appPid -Aid 'TagEditorTitle' -TimeoutSec 5
        Start-Sleep -Milliseconds 300
        $cardsAfterDelTag = @(Get-CardButtons $main)
        $rootAfterDelTag = if ($cardsAfterDelTag.Count -gt 0) { Get-CardForButton $cardsAfterDelTag[0] } else { $null }
        $chipAfterDel = if ($rootAfterDelTag) { Find-ByName $rootAfterDelTag 'RPG' } else { $null }
        $filterAfterDel = Get-ProcessByAid $appPid ('TagFilter_' + $tagId)
        $filterAllAfterDel = Get-ProcessByAid $appPid 'TagFilterAll'
        $shotAfterTagDel = Capture-Window -Name '09-tag-after-delete' -Hwnd $hwnd
        $t06ok = ($openedDelTag -and $dtMenu -and $toEditor -and $null -ne $editorAgain -and $delTagInvoke -and $null -ne $dlgTag -and $tagDlgMsg.Contains('从标签库删除标签「RPG」？') -and $tagDlgMsg.Contains('会同时从所有游戏移除该标签，不影响游戏文件。') -and $delTagOk -and $tagGoneDlg -and $tagGoneDisk -and $tagsAfterDel.Count -eq 0 -and -not $anyRef -and $tagCheckGone -and $done2 -and $ov2Gone -and $cardsAfterDelTag.Count -eq 45 -and $null -eq $chipAfterDel -and $null -eq $filterAfterDel -and $null -eq $filterAllAfterDel)
        $t06ev = Save-EvidenceJson 'core-06-tag-delete.json' -Object ([ordered]@{ tagId=$tagId; dialogMessage=$tagDlgMsg; dialogOk=$delTagOk; dialogGone=$tagGoneDlg; tagsAfter=$tagsAfterDel; libraryCount=$libAfterDelTag.Count; anyGameStillReferences=$anyRef; cardCount=$cardsAfterDelTag.Count; chipStillPresent=($null -ne $chipAfterDel); filterStillPresent=($null -ne $filterAfterDel); tagFilterAllPresent=($null -ne $filterAllAfterDel) })
        Add-Check -Id 'T06' -Name '删除临时标签后所有引用清除' -Passed $t06ok -Detail ("确认文案含两项承诺={0}; tags剩余={1}; 仍引用={2}; 卡数={3}; chip仍在={4}; 筛选仍在={5}" -f ($tagDlgMsg.Contains('会同时从所有游戏移除该标签，不影响游戏文件。')),$tagsAfterDel.Count,$anyRef,$cardsAfterDelTag.Count,($null -ne $chipAfterDel),($null -ne $filterAfterDel)) -Evidence @($t06ev,$shotAfterTagDel,$(if($shotDelTagDlg){$shotDelTagDlg}else{'none'}))

        # J01 日语区开启
        $openJp1 = Invoke-OpenMenuByIndex -Main $main -Index 0
        $jpMenuReady1 = Wait-MenuReady -AppPid $appPid -TimeoutSec 4
        $jpMenuPre = Get-ProcessByAid $appPid 'CardMenuJapanese'
        $jpStatePre = Get-ToggleState $jpMenuPre
        $jpShotPre = Capture-Desktop -Name '10-japanese-menu-off-desktop'
        $jpClickOn = Invoke-Uia $jpMenuPre
        $jpTrue = Wait-GameBool -Path $libPath -Id $firstGame.Id -Prop 'RunInJapanese' -Expected $true -TimeoutSec 6
        $menuGone1 = $jpTrue
        Start-Sleep -Milliseconds 350
        $cardsJp = @(Get-CardButtons $main)
        $rootJp = if ($cardsJp.Count -gt 0) { Get-CardForButton $cardsJp[0] } else { $null }
        $badgeOn = if ($rootJp) { Find-ByName $rootJp '日语区' } else { $null }
        $badgeOnVisible = ($null -ne $badgeOn -and -not $badgeOn.Current.IsOffscreen)
        $shotJpOn = Capture-Window -Name '11-japanese-on-library' -Hwnd $hwnd
        $openJp2 = Invoke-OpenMenuByIndex -Main $main -Index 0
        $jpMenuReady2 = Wait-MenuReady -AppPid $appPid -TimeoutSec 4
        $jpMenuChecked = Get-ProcessByAid $appPid 'CardMenuJapanese'
        $jpStateChecked = Get-ToggleState $jpMenuChecked
        $jpSnap = Save-EvidenceJson 'core-07-japanese.json' -Object ([ordered]@{ beforeState=$jpStatePre; clickOn=$jpClickOn; libraryTrue=$jpTrue; badgeVisible=$badgeOnVisible; badgeBounds=(Get-BoundsOf $badgeOn); reopenedMenuReady=$jpMenuReady2; reopenedToggleState=$jpStateChecked })
        $shotJpMenu = Capture-Desktop -Name '12-japanese-checked-menu-desktop'
        $j01ok = ($openJp1 -and $jpMenuReady1 -and $jpClickOn -and $menuGone1 -and $jpTrue -and $badgeOnVisible -and $openJp2 -and $jpMenuReady2 -and $jpStateChecked -eq 'On')
        Add-Check -Id 'J01' -Name '开启日语区：保存、徽标、菜单On' -Passed $j01ok -Detail ("点击前={0}; 点击={1}; library=true:{2}; 首卡徽标可见={3}; 重开菜单={4}" -f $jpStatePre,$jpClickOn,$jpTrue,$badgeOnVisible,$jpStateChecked) -Evidence @($jpSnap,$jpShotPre,$shotJpOn,$shotJpMenu)

        # J02 再点一次关闭
        $jpClickOff = Invoke-Uia $jpMenuChecked
        $jpFalse = Wait-GameBool -Path $libPath -Id $firstGame.Id -Prop 'RunInJapanese' -Expected $false -TimeoutSec 6
        $menuGone2 = $jpFalse
        Start-Sleep -Milliseconds 350
        $cardsJp2 = @(Get-CardButtons $main)
        $rootJp2 = if ($cardsJp2.Count -gt 0) { Get-CardForButton $cardsJp2[0] } else { $null }
        $badgeOff = if ($rootJp2) { Find-ByName $rootJp2 '日语区' } else { $null }
        $badgeGone = ($null -eq $badgeOff -or $badgeOff.Current.IsOffscreen)
        $shotJpOff = Capture-Window -Name '13-japanese-off-library' -Hwnd $hwnd
        $jpSnap2 = Save-EvidenceJson 'core-08-japanese-off.json' -Object ([ordered]@{ clickOff=$jpClickOff; libraryFalse=$jpFalse; badgeStillVisible=(-not $badgeGone); libraryCount=@(Read-JsonPath $libPath).Count })
        $j02ok = ($jpClickOff -and $menuGone2 -and $jpFalse -and $badgeGone)
        Add-Check -Id 'J02' -Name '关闭日语区：false且徽标消失' -Passed $j02ok -Detail ("再次点击={0}; library RunInJapanese=false:{1}; 徽标仍可见={2}" -f $jpClickOff,$jpFalse,(-not $badgeGone)) -Evidence @($jpSnap2,$shotJpOff)

        # D01-D04 第二张卡删除只移库
        $rootBefore = Get-DirectorySnapshot -Dir ([string]$secondGame.RootDir)
        $exeBefore = Test-Path -LiteralPath ([string]$secondGame.ExePath) -PathType Leaf
        $projectsBefore = @(Get-ProjectFilesSnapshot -DataDir $data)
        $diskBefore = Save-EvidenceJson 'core-09-delete-before.json' -Object ([ordered]@{ gameId=$secondGame.Id; title=$secondGame.Title; exePath=$secondGame.ExePath; exeExists=$exeBefore; root=$rootBefore; projectsCount=$projectsBefore.Count })
        $openDel1 = Invoke-OpenMenuByIndex -Main $main -Index 1
        $delMenuReady1 = Wait-MenuReady -AppPid $appPid -TimeoutSec 4
        $removeClick1 = Invoke-Uia (Get-ProcessByAid $appPid 'CardMenuRemove')
        $dlg = Wait-Dialog -AppPid $appPid -TimeoutSec 6
        $dlgMsg = if ($dlg) { [string]$dlg.Message } else { '' }
        $dlgTitle = if ($dlg) { [string]$dlg.Title } else { '' }
        $dlgOkName = if ($dlg) { [string]$dlg.OkName } else { '' }
        $dlgCancelName = if ($dlg) { [string]$dlg.CancelName } else { '' }
        $shotDeleteDlg = if ($dlg) { Capture-Desktop -Name '14-delete-game-confirm-desktop' } else { $null }
        $dlgEvidence = Save-EvidenceJson 'core-10-delete-dialog.json' -Object ([ordered]@{ dialogTitle=$dlgTitle; message=$dlgMsg; okName=$dlgOkName; cancelName=$dlgCancelName; hasOnlyRemovePromise=$dlgMsg.Contains('只移除库内记录，不删除游戏本体/文件夹；翻译记录会保留'); mentionsTitle=$dlgMsg.Contains([string]$secondGame.Title) })
        $d01ok = ($openDel1 -and $delMenuReady1 -and $removeClick1 -and $null -ne $dlg -and $dlgMsg.Contains([string]$secondGame.Title) -and $dlgMsg.Contains('只移除库内记录，不删除游戏本体/文件夹；翻译记录会保留') -and $dlgOkName -eq '确定' -and $dlgCancelName -eq '取消')
        Add-Check -Id 'D01' -Name '删除确认弹窗全文与按钮' -Passed $d01ok -Detail ("标题=«{0}» 文案=«{1}» 按钮=«{2}»/«{3}»" -f $dlgTitle,$dlgMsg,$dlgOkName,$dlgCancelName) -Evidence @($dlgEvidence,$shotDeleteDlg)

        # 取消
        $cancel1 = if ($dlg) { Invoke-Uia $dlg.Cancel } else { $false }
        $dlgGoneAfterCancel = Wait-DialogGone -AppPid $appPid -TimeoutSec 6
        Start-Sleep -Milliseconds 350
        $libAfterCancel = @(Read-JsonPath $libPath)
        $cardsAfterCancel = @(Get-CardButtons $main)
        $rootAfterCancel = Get-DirectorySnapshot -Dir ([string]$secondGame.RootDir)
        $exeAfterCancel = Test-Path -LiteralPath ([string]$secondGame.ExePath) -PathType Leaf
        $shotCancel = Capture-Window -Name '15-delete-cancelled-library' -Hwnd $hwnd
        $cancelEvidence = Save-EvidenceJson 'core-11-delete-cancel.json' -Object ([ordered]@{ cancelClicked=$cancel1; dialogGone=$dlgGoneAfterCancel; libraryCount=$libAfterCancel.Count; uiaCardCount=$cardsAfterCancel.Count; exeStillExists=$exeAfterCancel; rootAfter=$rootAfterCancel; dialogPresentAfter=($null -ne (Find-Dialog $appPid)) })
        $d02ok = ($cancel1 -and $dlgGoneAfterCancel -and $libAfterCancel.Count -eq 45 -and $cardsAfterCancel.Count -eq 45 -and $exeAfterCancel -and $rootAfterCancel.exists -and $rootAfterCancel.fileCount -eq $rootBefore.fileCount -and $rootAfterCancel.totalBytes -eq $rootBefore.totalBytes -and $null -eq (Find-Dialog $appPid))
        Add-Check -Id 'D02' -Name '取消删除无任何变化且无残留弹窗' -Passed $d02ok -Detail ("确认取消={0}; library={1} UI={2}; Exe存在={3}; 目录存在={4} 文件{5}->{6}; 残留弹窗={7}" -f $cancel1,$libAfterCancel.Count,$cardsAfterCancel.Count,$exeAfterCancel,$rootAfterCancel.exists,$rootBefore.fileCount,$rootAfterCancel.fileCount,($null -ne (Find-Dialog $appPid))) -Evidence @($cancelEvidence,$shotCancel)

        # 再次执行删除并确定
        $openDel2 = Invoke-OpenMenuByIndex -Main $main -Index 1
        $delMenuReady2 = Wait-MenuReady -AppPid $appPid -TimeoutSec 4
        $removeClick2 = Invoke-Uia (Get-ProcessByAid $appPid 'CardMenuRemove')
        $dlg2 = Wait-Dialog -AppPid $appPid -TimeoutSec 6
        $msg2 = if ($dlg2) { [string]$dlg2.Message } else { '' }
        $ok2 = if ($dlg2) { Invoke-Uia $dlg2.Ok } else { $false }
        $dlgGoneAfterOk = Wait-DialogGone -AppPid $appPid -TimeoutSec 8
        $libCount44 = Wait-LibraryCount -Path $libPath -Expected 44 -TimeoutSec 8
        $cardCount44 = Wait-CardCount -Main $main -Expected 44 -TimeoutSec 8
        Start-Sleep -Milliseconds 400
        $libAfterDelete = @(Read-JsonPath $libPath)
        $removedStill = (@($libAfterDelete | Where-Object { $_.Id -eq $secondGame.Id }).Count -gt 0)
        $cardsAfterDelete = @(Get-CardButtons $main)
        $chip44 = Find-ByName $main '全部 44'
        $secondRootNow = if ($cardsAfterDelete.Count -gt 1) { Get-CardForButton $cardsAfterDelete[1] } else { $null }
        $thirdTitleEl = if ($secondRootNow) { Find-ByName $secondRootNow ([string]$thirdGame.Title) } else { $null }
        $rootAfter = Get-DirectorySnapshot -Dir ([string]$secondGame.RootDir)
        $exeAfter = Test-Path -LiteralPath ([string]$secondGame.ExePath) -PathType Leaf
        $projectsAfter = @(Get-ProjectFilesSnapshot -DataDir $data)
        $sameProjects = (($projectsBefore -join "`n") -eq ($projectsAfter -join "`n"))
        $overlayAfter = Get-ProcessByAid $appPid 'TagEditorTitle'
        $overlayAfterVisible = ($null -ne $overlayAfter -and -not $overlayAfter.Current.IsOffscreen)
        $shotAfterDelete = Capture-Window -Name '16-delete-confirmed-library' -Hwnd $hwnd
        $afterDeleteEv = Save-EvidenceJson 'core-12-delete-after.json' -Object ([ordered]@{
            gameId=$secondGame.Id; title=$secondGame.Title; exePath=$secondGame.ExePath
            reopenMenu=$openDel2; menuReady=$delMenuReady2; removeClick=$removeClick2; secondDialogMessage=$msg2; okClicked=$ok2; dialogGone=$dlgGoneAfterOk
            libraryCount=$libAfterDelete.Count; uiaCardCount=$cardsAfterDelete.Count; removedIdStillInLibrary=$removedStill
            all44TextPresent=($null -ne $chip44); expectedNextTitle=$thirdGame.Title; nextTitlePresentInSecondCard=($null -ne $thirdTitleEl)
            rootAfter=$rootAfter; exeStillExists=$exeAfter; projectsBefore=$projectsBefore.Count; projectsAfter=$projectsAfter.Count; projectsIdentical=$sameProjects
            dialogPresentAfter=($null -ne (Find-Dialog $appPid)); overlayVisibleAfter=$overlayAfterVisible
        })
        $d03ok = ($openDel2 -and $delMenuReady2 -and $removeClick2 -and $null -ne $dlg2 -and $msg2.Contains('只移除库内记录，不删除游戏本体/文件夹；翻译记录会保留') -and $ok2 -and $dlgGoneAfterOk -and $libCount44 -and $cardCount44 -eq 44 -and $libAfterDelete.Count -eq 44 -and -not $removedStill -and $null -ne $chip44 -and $null -ne $thirdTitleEl)
        Add-Check -Id 'D03' -Name '确认删除后库/UI减1且标题计数更新' -Passed $d03ok -Detail ("library={0}; UI={1}; 被删Id仍在库={2}; '全部 44'存在={3}; 第二卡标题更新为«{4}»:{5}" -f $libAfterDelete.Count,$cardsAfterDelete.Count,$removedStill,($null -ne $chip44),$thirdGame.Title,($null -ne $thirdTitleEl)) -Evidence @($afterDeleteEv,$shotAfterDelete)
        $d04ok = ($rootAfter.exists -and $exeAfter -and $rootAfter.fileCount -eq $rootBefore.fileCount -and $rootAfter.totalBytes -eq $rootBefore.totalBytes -and $sameProjects -and $null -eq (Find-Dialog $appPid) -and -not $overlayAfterVisible)
        Add-Check -Id 'D04' -Name '只移库：目录/文件/翻译记录未删且无弹窗' -Passed $d04ok -Detail ("RootDir存在={0}; Exe存在={1}; 文件数={2}->{3}; 总字节={4}->{5}; 项目记录={6}->{7} 完全一致={8}; 残留弹窗={9}" -f $rootAfter.exists,$exeAfter,$rootBefore.fileCount,$rootAfter.fileCount,$rootBefore.totalBytes,$rootAfter.totalBytes,$projectsBefore.Count,$projectsAfter.Count,$sameProjects,($null -ne (Find-Dialog $appPid))) -Evidence @($afterDeleteEv,$diskBefore,$shotAfterDelete)
    } catch {
        $msg = $_.Exception.Message
        Add-Finding ("核心场景异常：" + $msg)
        $un = @($script:Results | Where-Object { $_.status -eq 'UNVERIFIED' -and ($_.id -like 'M*' -or $_.id -like 'T*' -or $_.id -like 'J*' -or $_.id -like 'D*') })
        foreach ($r in $un) { if ($r.detail -eq '尚未执行（脚本未到达该断言）') { $r.detail = '前置步骤异常，未到达该断言：' + $msg } }
        Write-Host ("核心场景异常: " + $msg) -ForegroundColor Red
    } finally {
        $closed = Stop-TestApp -Proc $p -Label 'core'
        [void]$script:Cleanup.Add($closed)
    }
}

# ── 场景 2：夹具自动扫描到完成 ────────────────────────────────────────────────
function New-ScanDemoFixture {
    $demo = Join-Path $script:WorkRoot 'scan-demo'
    if (Test-Path -LiteralPath $demo) {
        $resolved = [IO.Path]::GetFullPath($demo)
        if (-not $resolved.StartsWith($script:WorkRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "拒绝清理非 WorkRoot 路径：$resolved" }
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
    [void](New-Item -ItemType Directory -Path $demo -Force)
    foreach ($name in @('DemoMv', 'DemoNet')) {
        Copy-Item -LiteralPath (Join-Path $script:RepoRoot ('tests\fixtures\' + $name)) -Destination (Join-Path $demo $name) -Recurse -Force
    }
    if ($ScanFillDirs -gt 0) {
        $fill = Join-Path $demo '_progress_filler'
        [void](New-Item -ItemType Directory -Path $fill -Force)
        for ($i = 0; $i -lt $ScanFillDirs; $i++) {
            $sub = Join-Path $fill ('d{0:d5}' -f $i)
            [void][IO.Directory]::CreateDirectory($sub)
            [IO.File]::WriteAllText((Join-Path $sub 'note.txt'), 'non-game filler for observable scan progress', $script:Utf8)
        }
    }
    return $demo
}
function Invoke-ScanScenario {
    $dir = Join-Path $script:RunDir 'scan'
    $data = Join-Path $dir 'data'
    [void](New-Item -ItemType Directory -Path $dir -Force)
    Copy-IsolatedData -DestDir $data
    $demo = New-ScanDemoFixture
    Add-Note ("扫描夹具：{0}（DemoMv + DemoNet + {1} 个生成的非游戏进度压力目录 _progress_filler）" -f $demo,$ScanFillDirs)
    $p = $null; $hwnd = [IntPtr]::Zero
    try {
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $p = Start-TestApp -DataDir $data -AutoScan $demo
        $appPid = [int]$p.Id
        $main = Wait-MainWindow -AppPid $appPid -TimeoutSec $LaunchTimeoutSec
        if ($null -eq $main) { throw 'scan 场景主窗口未出现' }
        $hwnd = [IntPtr][int64]$main.Current.NativeWindowHandle
        [void][LibraryUiNative]::ShowWindow($hwnd, 9)
        [void][LibraryUiNative]::SetForegroundWindow($hwnd)
        $samples = New-Object System.Collections.ArrayList
        $firstSeen = $null; $lastSeen = $null; $shotScan = $null; $shotScanPending = $true
        $deadline = (Get-Date).AddSeconds(40)
        $sawProgress = $false; $sawText = $false; $sawBar = $false; $sawCancel = $false
        $prevText = ''
        while ((Get-Date) -lt $deadline) {
            $textEl = Get-ProcessByAid $appPid 'ScanProgressStatusText'
            $textVisible = ($null -ne $textEl -and -not $textEl.Current.IsOffscreen)
            $barEl = Get-ProcessByAid $appPid 'ScanProgressBar'
            $barVisible = ($null -ne $barEl -and -not $barEl.Current.IsOffscreen)
            $cancelEl = Get-ProcessByAid $appPid 'CancelScanButton'
            $cancelVisible = ($null -ne $cancelEl -and -not $cancelEl.Current.IsOffscreen)
            if ($textVisible -or $barVisible -or $cancelVisible) {
                $txt = if ($textEl) { [string]$textEl.Current.Name } else { '' }
                $pct = $null
                if ($barEl) { try { $pct = [double]$barEl.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current.Value } catch { } }
                $sample = [ordered]@{
                    tMs = $sw.ElapsedMilliseconds; panelVisible=($textVisible -or $barVisible -or $cancelVisible); textVisible=$textVisible; text=$txt
                    progressBarPresent=($null -ne $barEl); progressPercent=$pct
                    cancelPresent=($null -ne $cancelEl); cancelEnabled=($null -ne $cancelEl -and $cancelEl.Current.IsEnabled)
                }
                if ($txt -ne $prevText -or $samples.Count -eq 0 -or ($sw.ElapsedMilliseconds - ($samples[$samples.Count-1].tMs)) -ge 180) { [void]$samples.Add($sample); $prevText=$txt }
                if (-not $sawProgress) { $sawProgress=$true; $firstSeen=$sample }
                $lastSeen=$sample
                if ($textVisible -and $txt) { $sawText=$true }
                if ($null -ne $barEl) { $sawBar=$true }
                if ($sample.cancelEnabled) { $sawCancel=$true }
                if ($shotScanPending) {
                    $shotScan = Capture-Window -Name '17-scan-progress' -Hwnd $hwnd
                    $shotScanPending = $false
                }
            } elseif ($sawProgress) { break }
            Start-Sleep -Milliseconds 25
        }
        $scanObserved = $sawProgress
        $cardsFinal = Wait-CardCount -Main $main -Expected 46 -TimeoutSec 25
        $lib46 = Wait-LibraryCount -Path (Join-Path $data 'library.json') -Expected 46 -TimeoutSec 10
        # 等待面板消失 / 扫描按钮恢复
        $panelGone = $false; $scanBtnEnabled = $false; $cancelGone = $false; $responding = $false
        $dl = (Get-Date).AddSeconds(15)
        while ((Get-Date) -lt $dl) {
            $textNow = Get-ProcessByAid $appPid 'ScanProgressStatusText'
            $barNow = Get-ProcessByAid $appPid 'ScanProgressBar'
            $panelGone = (($null -eq $textNow -or $textNow.Current.IsOffscreen) -and ($null -eq $barNow -or $barNow.Current.IsOffscreen))
            $scanBtn = Find-ByName $main '扫描文件夹'
            $scanBtnEnabled = ($null -ne $scanBtn -and $scanBtn.Current.IsEnabled)
            $cancelNow = Get-ProcessByAid $appPid 'CancelScanButton'
            $cancelGone = ($null -eq $cancelNow -or $cancelNow.Current.IsOffscreen)
            try { $p.Refresh(); $responding = [bool]$p.Responding } catch { $responding = $false }
            if ($panelGone -and $scanBtnEnabled -and $cancelGone -and $responding) { break }
            Start-Sleep -Milliseconds 120
        }
        $elapsedMs = $sw.ElapsedMilliseconds
        $libFinal = @(Read-JsonPath (Join-Path $data 'library.json'))
        $initialIds = @((Read-JsonPath (Join-Path $SourceData 'library.json')) | ForEach-Object { $_.Id })
        $newGames = @($libFinal | Where-Object { $initialIds -notcontains $_.Id })
        $new = if ($newGames.Count -gt 0) { $newGames[0] } else { $null }
        $newExeOk = ($null -ne $new -and -not [string]::IsNullOrWhiteSpace([string]$new.ExePath) -and (Test-Path -LiteralPath ([string]$new.ExePath) -PathType Leaf))
        $newRootOk = ($null -ne $new -and [string]$new.RootDir -and ([string]$new.RootDir).IndexOf($demo, [StringComparison]::OrdinalIgnoreCase) -ge 0)
        $shotAfter = Capture-Window -Name '18-scan-complete-library' -Hwnd $hwnd
        $scanEvidence = Save-EvidenceJson 'scan-observations.json' -Object ([ordered]@{
            fixture=$demo; scanFillDirs=$ScanFillDirs; autoscanDelayMs=600
            elapsedMs=$elapsedMs; progressObserved=$scanObserved; firstProgress=$firstSeen; lastProgress=$lastSeen; samples=@($samples)
            finalCount=$libFinal.Count; newCount=$newGames.Count; newGame=$new; newExePathNonEmptyAndExists=$newExeOk; newRootUnderFixture=$newRootOk
            uiaCardCount=$cardsFinal; panelGone=$panelGone; scanButtonEnabled=$scanBtnEnabled; cancelButtonGone=$cancelGone; processResponding=$responding
        })
        $s01ok = ($scanObserved -and $sawText -and $sawBar -and $sawCancel)
        Add-Check -Id 'S01' -Name '夹具扫描期间可见进度控件' -Passed $s01ok -Detail ("进度面板出现={0}; 文本={1}; 进度条={2}; 取消按钮可用={3}; 采样数={4}; 首条=«{5}» 100?={6}%; 末条=«{7}» {8}%" -f $scanObserved,$sawText,$sawBar,$sawCancel,$samples.Count,$(if($firstSeen){$firstSeen.text}else{''}),$(if($firstSeen){$firstSeen.progressPercent}else{''}),$(if($lastSeen){$lastSeen.text}else{''}),$(if($lastSeen){$lastSeen.progressPercent}else{''})) -Evidence @($scanEvidence,$shotScan)
        $s02ok = ($null -ne $shotScan -and (Test-Path -LiteralPath (Join-Path $script:EvidenceDir $shotScan)) -and (Get-Item -LiteralPath (Join-Path $script:EvidenceDir $shotScan)).Length -gt 5000)
        Add-Check -Id 'S02' -Name '扫描期间窗口截图已保存' -Passed $s02ok -Detail ("截图={0} 字节={1}" -f $shotScan,$(if($shotScan){(Get-Item -LiteralPath (Join-Path $script:EvidenceDir $shotScan)).Length}else{0})) -Evidence @($shotScan)
        $s03ok = ($panelGone -and $scanBtnEnabled -and $cancelGone -and $responding -and $cardsFinal -eq 46 -and $lib46)
        Add-Check -Id 'S03' -Name '扫描结束面板消失、按钮恢复、无卡死' -Passed $s03ok -Detail ("面板消失={0}; 扫描文件夹按钮可用={1}; 取消按钮消失={2}; Responding={3}; UIA卡={4}; library=46:{5}; 总耗时={6}ms" -f $panelGone,$scanBtnEnabled,$cancelGone,$responding,$cardsFinal,$lib46,$elapsedMs) -Evidence @($scanEvidence,$shotAfter)
        $s04ok = ($libFinal.Count -eq 46 -and $newGames.Count -eq 1 -and $newRootOk -and $newExeOk -and [string]$new.EngineId -eq 'mv')
        Add-Check -Id 'S04' -Name '仅新增DemoMv且ExePath有效' -Passed $s04ok -Detail ("library {0}->{1}; 新增={2}; 标题=«{3}»; EngineId={4}; ExePath=«{5}» 非空存在={6}" -f $initialIds.Count,$libFinal.Count,$newGames.Count,$(if($new){$new.Title}else{''}),$(if($new){$new.EngineId}else{''}),$(if($new){$new.ExePath}else{''}),$newExeOk) -Evidence @($scanEvidence,$shotAfter)
    } catch {
        $msg = $_.Exception.Message
        Add-Finding ("扫描场景异常：" + $msg)
        foreach ($id in @('S01','S02','S03','S04')) {
            $r = @($script:Results | Where-Object { $_.id -eq $id })[0]
            if ($r.status -eq 'UNVERIFIED' -and $r.detail -eq '尚未执行（脚本未到达该断言）') { $r.detail = '扫描场景异常，未完成：' + $msg }
        }
        Write-Host ("扫描场景异常: " + $msg) -ForegroundColor Red
    } finally {
        $closed = Stop-TestApp -Proc $p -Label 'scan'
        [void]$script:Cleanup.Add($closed)
    }
}

# ── 场景 3：H:\Game\Other 只读自动扫描并取消 ──────────────────────────────────
function Invoke-CancelScenario {
    $dir = Join-Path $script:RunDir 'cancel'
    $data = Join-Path $dir 'data'
    [void](New-Item -ItemType Directory -Path $dir -Force)
    Copy-IsolatedData -DestDir $data
    $target = 'H:\Game\Other'
    Add-Note ("取消场景仅只读扫描 {0}，GTBOX_DATA_DIR 指向隔离副本 {1}" -f $target,$data)
    $p = $null; $hwnd = [IntPtr]::Zero
    try {
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $p = Start-TestApp -DataDir $data -AutoScan $target
        $appPid = [int]$p.Id
        $main = Wait-MainWindow -AppPid $appPid -TimeoutSec $LaunchTimeoutSec
        if ($null -eq $main) { throw 'cancel 场景主窗口未出现' }
        $hwnd = [IntPtr][int64]$main.Current.NativeWindowHandle
        [void][LibraryUiNative]::ShowWindow($hwnd, 9)
        [void][LibraryUiNative]::SetForegroundWindow($hwnd)
        $samples = New-Object System.Collections.ArrayList
        $prevText=''; $firstSeen=$null; $lastSeen=$null; $sawProgress=$false; $sawText=$false; $sawBar=$false; $sawCancel=$false
        $shotScan=$null; $shotPending=$true; $deadline=(Get-Date).AddSeconds(30)
        while ((Get-Date) -lt $deadline) {
            $textEl=Get-ProcessByAid $appPid 'ScanProgressStatusText'
            $textVisible=($null -ne $textEl -and -not $textEl.Current.IsOffscreen)
            $barEl=Get-ProcessByAid $appPid 'ScanProgressBar'
            $barVisible=($null -ne $barEl -and -not $barEl.Current.IsOffscreen)
            $cancelEl=Get-ProcessByAid $appPid 'CancelScanButton'
            $cancelVisible=($null -ne $cancelEl -and -not $cancelEl.Current.IsOffscreen)
            if ($textVisible -or $barVisible -or $cancelVisible) {
                $txt=if($textEl){[string]$textEl.Current.Name}else{''}
                $pct=$null
                if($barEl){try{$pct=[double]$barEl.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current.Value}catch{}}
                $sample=[ordered]@{tMs=$sw.ElapsedMilliseconds;panelVisible=($textVisible -or $barVisible -or $cancelVisible);textVisible=$textVisible;text=$txt;progressBarPresent=($null -ne $barEl);progressPercent=$pct;cancelPresent=($null -ne $cancelEl);cancelEnabled=($null -ne $cancelEl -and $cancelEl.Current.IsEnabled)}
                if($txt -ne $prevText -or $samples.Count -eq 0 -or ($sw.ElapsedMilliseconds - ($samples[$samples.Count-1].tMs)) -ge 180){[void]$samples.Add($sample);$prevText=$txt}
                if(-not $sawProgress){$sawProgress=$true;$firstSeen=$sample}
                $lastSeen=$sample
                if($textVisible -and $txt){$sawText=$true}
                if($null -ne $barEl){$sawBar=$true}
                if($sample.cancelEnabled){$sawCancel=$true}
                if($shotPending){$shotScan=Capture-Window -Name '19-cancel-scan-progress' -Hwnd $hwnd;$shotPending=$false}
                if($sample.cancelEnabled){break}
            }
            Start-Sleep -Milliseconds 25
        }
        $cancelElNow=Get-ProcessByAid $appPid 'CancelScanButton'
        $cancelClick=$false; $cancelAtMs=$sw.ElapsedMilliseconds
        if($null -ne $cancelElNow -and $cancelElNow.Current.IsEnabled -and -not $cancelElNow.Current.IsOffscreen){$cancelClick=Invoke-Uia $cancelElNow}
        $cancelAtMs=$sw.ElapsedMilliseconds
        $panelGone=$false;$scanBtnEnabled=$false;$cancelGone=$false;$responding=$false
        $dl=(Get-Date).AddSeconds(20)
        while((Get-Date)-lt $dl){
            $textNow=Get-ProcessByAid $appPid 'ScanProgressStatusText'
            $barNow=Get-ProcessByAid $appPid 'ScanProgressBar'
            $panelGone=(($null -eq $textNow -or $textNow.Current.IsOffscreen) -and ($null -eq $barNow -or $barNow.Current.IsOffscreen))
            $scanBtn=Find-ByName $main '扫描文件夹'
            $scanBtnEnabled=($null -ne $scanBtn -and $scanBtn.Current.IsEnabled)
            $cancelNow=Get-ProcessByAid $appPid 'CancelScanButton'
            $cancelGone=($null -eq $cancelNow -or $cancelNow.Current.IsOffscreen)
            try{$p.Refresh();$responding=[bool]$p.Responding}catch{$responding=$false}
            if($panelGone -and $scanBtnEnabled -and $cancelGone -and $responding){break}
            Start-Sleep -Milliseconds 100
        }
        $endMs=$sw.ElapsedMilliseconds
        Start-Sleep -Milliseconds 350
        $libAfter=@(Read-JsonPath (Join-Path $data 'library.json'))
        $cardsAfter=@(Get-CardButtons $main)
        $hLeaks=@($libAfter | Where-Object { ([string]$_.RootDir).StartsWith($target,[StringComparison]::OrdinalIgnoreCase) -or ([string]$_.ExePath).StartsWith($target,[StringComparison]::OrdinalIgnoreCase) })
        $shotAfter=Capture-Window -Name '20-after-cancel-library' -Hwnd $hwnd
        $evidence=Save-EvidenceJson 'cancel-observations.json' -Object ([ordered]@{
            target=$target; isolatedDataDir=$data; autoScanDelayMs=600; progressObserved=$sawProgress; firstProgress=$firstSeen; lastProgress=$lastSeen; samples=@($samples)
            cancelClicked=$cancelClick; cancelAtMs=$cancelAtMs; finishedAtMs=$endMs; panelGone=$panelGone; scanButtonEnabled=$scanBtnEnabled; cancelButtonGone=$cancelGone; processResponding=$responding
            libraryCount=$libAfter.Count; uiaCardCount=$cardsAfter.Count; hRootEntries=$hLeaks.Count
        })
        $x01ok=($sawProgress -and $sawText -and $sawBar -and $sawCancel -and $cancelClick)
        Add-Check -Id 'X01' -Name 'H盘扫描中进度可见且取消按钮可用' -Passed $x01ok -Detail ("进度出现={0}; 文本={1}; 进度条={2}; 取消可用={3}; 采样数={4}; 首条=«{5}»; 末条=«{6}» {7}%; 点击取消={8} @{9}ms" -f $sawProgress,$sawText,$sawBar,$sawCancel,$samples.Count,$(if($firstSeen){$firstSeen.text}else{''}),$(if($lastSeen){$lastSeen.text}else{''}),$(if($lastSeen){$lastSeen.progressPercent}else{''}),$cancelClick,$cancelAtMs) -Evidence @($evidence,$shotScan)
        $x02ok=($cancelClick -and $panelGone -and $scanBtnEnabled -and $cancelGone -and $responding)
        Add-Check -Id 'X02' -Name '取消后面板消失、扫描按钮恢复、进程响应' -Passed $x02ok -Detail ("面板消失={0}; 扫描文件夹按钮可用={1}; 取消按钮消失={2}; Responding={3}; 取消操作到恢复={4}ms" -f $panelGone,$scanBtnEnabled,$cancelGone,$responding,($endMs-$cancelAtMs)) -Evidence @($evidence,$shotAfter)
        $x03ok=($libAfter.Count -eq 45 -and $cardsAfter.Count -eq 45 -and $hLeaks.Count -eq 0)
        Add-Check -Id 'X03' -Name '取消后库/UI仍45且无H盘新条目' -Passed $x03ok -Detail ("library=45:{0}; UI卡={1}; RootDir/ExePath 指向 H:\game\Other 的条目={2}" -f ($libAfter.Count -eq 45),$cardsAfter.Count,$hLeaks.Count) -Evidence @($evidence,$shotAfter)
    } catch {
        $msg=$_.Exception.Message
        Add-Finding ("取消场景异常：" + $msg)
        foreach($id in @('X01','X02','X03')){
            $r=@($script:Results|Where-Object{$_.id -eq $id})[0]
            if($r.status -eq 'UNVERIFIED' -and $r.detail -eq '尚未执行（脚本未到达该断言）'){$r.detail='取消场景异常，未完成：'+$msg}
        }
        Write-Host ("取消场景异常: "+$msg) -ForegroundColor Red
    } finally {
        $closed=Stop-TestApp -Proc $p -Label 'cancel'
        [void]$script:Cleanup.Add($closed)
    }
}

function Format-MdCell {
    param([string]$Text)
    if ($null -eq $Text) { return '' }
    return (($Text -replace '\|', '\|' -replace "`r?`n", ' ').Trim())
}
function Write-FinalReport {
    $counts = [ordered]@{ PASS=0; FAIL=0; UNVERIFIED=0 }
    foreach ($r in $script:Results) { if ($counts.Contains([string]$r.status)) { $counts[[string]$r.status]++ } }
    $verdict = if ($counts.FAIL -gt 0) { 'FAIL' } elseif ($counts.UNVERIFIED -gt 0) { 'PARTIAL' } else { 'PASS' }
    $finished = Get-Date
    $cleanupPass = $true
    foreach ($c in $script:Cleanup) { if ($c.exited -ne $true) { $cleanupPass = $false } }
    if ($script:Cleanup.Count -eq 0) { $cleanupPass = $false }
    $sourceAfter = Get-SourceFingerprint
    $sourceSame = $true
    foreach ($k in @($script:SourceHashesBefore.Keys)) { if ([string]$script:SourceHashesBefore[$k] -ne [string]$sourceAfter[$k]) { $sourceSame = $false } }
    Add-Check -Id 'G01' -Name '原 H 数据关键文件哈希未变' -Passed $sourceSame -Detail ("library/settings/glossary/tags 指纹前后一致={0}" -f $sourceSame) -Evidence @('source-fingerprints.json')
    Add-Check -Id 'G02' -Name '仅清理本次启动进程且证据保留' -Passed $cleanupPass -Detail ("本次启动并关闭的进程数={0}；全部已退出={1}" -f $script:Cleanup.Count,$cleanupPass) -Evidence @('result.json')
    # counts may be updated by G01/G02
    $counts = [ordered]@{ PASS=0; FAIL=0; UNVERIFIED=0 }
    foreach ($r in $script:Results) { if ($counts.Contains([string]$r.status)) { $counts[[string]$r.status]++ } }
    $verdict = if ($counts.FAIL -gt 0) { 'FAIL' } elseif ($counts.UNVERIFIED -gt 0) { 'PARTIAL' } else { 'PASS' }
    $result = [ordered]@{
        schemaVersion=1; generatedAt=$finished.ToString('o'); startedAt=$script:StartedAt.ToString('o'); finishedAt=$finished.ToString('o')
        durationSec=[math]::Round(($finished-$script:StartedAt).TotalSeconds,1); overall=$verdict; summary=$counts
        scenario=$Scenario; repoRoot=$script:RepoRoot; debugExe=$script:Exe; debugExeSha256=(Get-Sha256File $script:Exe)
        sourceData=$script:SourceData; workRoot=$script:WorkRoot; runDir=$script:RunDir; evidenceDir=$script:EvidenceDir; script=$PSCommandPath
        scanFillDirs=$ScanFillDirs; fatal=$script:Fatal; results=@($script:Results); screenshots=@($script:Screenshots)
        cleanup=@($script:Cleanup); notes=@($script:Notes); findings=@($script:Findings)
    }
    Save-Json -Path (Join-Path $script:EvidenceDir 'result.json') -Object $result
    Save-Json -Path 'E:\Downloads\DeepSeek\library-ui-test\result.json' -Object $result
    $lines = New-Object System.Collections.ArrayList
    [void]$lines.Add('# GTBox 游戏库 UI 自动化验收结果')
    [void]$lines.Add('')
    [void]$lines.Add(('- 生成时间：{0}' -f $finished.ToString('yyyy-MM-dd HH:mm:ss')))
    [void]$lines.Add(('- 结论：**{0}**（PASS {1} / FAIL {2} / UNVERIFIED {3}）' -f $verdict,$counts.PASS,$counts.FAIL,$counts.UNVERIFIED))
    [void]$lines.Add(('- 耗时：{0} 秒；场景：`{1}`' -f $result.durationSec,$Scenario))
    [void]$lines.Add(('- Debug 可执行文件：`{0}`' -f $script:Exe))
    [void]$lines.Add(('- 自动化脚本：`{0}`' -f $PSCommandPath))
    [void]$lines.Add(('- 证据目录：`{0}`' -f $script:EvidenceDir))
    [void]$lines.Add('- 隔离工作区：`E:\Downloads\DeepSeek\library-ui-test\`（未使用 E:\LinShi\AI，未写入真实 H 数据）')
    [void]$lines.Add('')
    [void]$lines.Add('## 断言结果')
    [void]$lines.Add('')
    [void]$lines.Add('| 组别 | ID | 断言 | 结果 | 观测与证据 |')
    [void]$lines.Add('|---|---|---|---|---|')
    foreach ($r in $script:Results) {
        $ev = (@($r.evidence) | Where-Object { $_ -and $_ -ne 'none' }) -join ', '
        [void]$lines.Add(('| {0} | {1} | {2} | **{3}** | {4} |' -f (Format-MdCell $r.group),(Format-MdCell $r.id),(Format-MdCell $r.name),$r.status,(Format-MdCell ($r.detail + $(if($ev){'；证据：' + $ev}else{''})))))
    }
    [void]$lines.Add('')
    [void]$lines.Add('## 截图清单')
    [void]$lines.Add('')
    if ($script:Screenshots.Count -eq 0) { [void]$lines.Add('（无截图）') }
    foreach ($s in $script:Screenshots) {
        [void]$lines.Add(('- [{0}]({1}) — {1}×{2}，{3} 字节，{4}' -f $s.file,$s.file,$s.width,$s.height,$s.bytes,$s.kind))
    }
    [void]$lines.Add('')
    [void]$lines.Add('## 清理与边界')
    [void]$lines.Add('')
    foreach ($c in $script:Cleanup) {
        [void]$lines.Add(('- {0}: pid={1}，closeRequested={2}，forced={3}，exited={4}，exitCode={5}' -f $c.label,$c.pid,$c.closeRequested,$c.forced,$c.exited,$c.exitCode))
    }
    [void]$lines.Add(('- 原 H 数据关键文件指纹前后一致：{0}；详情见 `source-fingerprints.json`。' -f $sourceSame))
    foreach ($n in $script:Notes) { [void]$lines.Add(('- {0}' -f $n)) }
    if ($script:Findings.Count -gt 0) {
        [void]$lines.Add('')
        [void]$lines.Add('## 异常与发现')
        [void]$lines.Add('')
        foreach ($f in $script:Findings) { [void]$lines.Add(('- ' + $f)) }
    }
    [void]$lines.Add('')
    [void]$lines.Add('> 说明：本验收只操作 Debug 程序的隔离数据副本；「扫描夹具」的 `_progress_filler` 是为稳定观察进度条而生成的纯文本非游戏目录，不来自真实库。完整机器可读结果与截图统一见 `result.json` 及同目录 PNG。')
    $md = ($lines -join "`n") + "`n"
    Write-Utf8File -Path (Join-Path $script:EvidenceDir 'result.md') -Text $md
    Write-Utf8File -Path (Join-Path $script:EvidenceDir 'screenshots.txt') -Text ((@($script:Screenshots | ForEach-Object { $_.file }) -join "`n") + "`n")
    Write-Utf8File -Path 'E:\Downloads\DeepSeek\GTBox\docs\evidence\library-ui-test-result.md' -Text $md
    $script:Counts = $counts; $script:Verdict = $verdict
}

# ── 主流程 ──────────────────────────────────────────────────────────────────────
try {
    if (-not (Test-Path -LiteralPath $script:Exe -PathType Leaf)) { throw "Debug GTBox.exe 不存在：$($script:Exe)" }
    if (-not (Test-Path -LiteralPath $script:SourceData -PathType Container)) { throw "源数据目录不存在：$($script:SourceData)" }
    foreach ($d in @($script:WorkRoot,$script:RunDir,$script:EvidenceDir)) {
        if (-not (Test-Path -LiteralPath $d)) { [void](New-Item -ItemType Directory -Path $d -Force) }
    }
    $script:SourceHashesBefore = Get-SourceFingerprint
    $sourceEvidence = Save-EvidenceJson 'source-fingerprints.json' -Object ([ordered]@{ capturedAt=(Get-Date).ToString('o'); before=$script:SourceHashesBefore })
    Add-Note ("源数据关键文件指纹：{0}" -f $sourceEvidence)
    Add-Note ("Debug EXE SHA256={0}，mtime={1}" -f (Get-Sha256File $script:Exe),(Get-Item -LiteralPath $script:Exe).LastWriteTime.ToString('o'))
    if ($Scenario -eq 'All' -or $Scenario -eq 'Core') { Invoke-CoreScenario }
    if ($Scenario -eq 'All' -or $Scenario -eq 'Scan') { Invoke-ScanScenario }
    if ($Scenario -eq 'All' -or $Scenario -eq 'Cancel') { Invoke-CancelScenario }
} catch {
    $script:Fatal = $_.Exception.ToString()
    Add-Finding ("脚本顶层异常：" + $_.Exception.Message)
    Write-Host ("顶层异常: " + $script:Fatal) -ForegroundColor Red
} finally {
    try { Stop-AllOwned } catch { }
    try { [Environment]::SetEnvironmentVariable('GTBOX_DATA_DIR', $null, 'Process'); [Environment]::SetEnvironmentVariable('GTBOX_NEWFRONT_PAGE', $null, 'Process'); [Environment]::SetEnvironmentVariable('GTBOX_LIBRARY_AUTOSCAN', $null, 'Process'); [Environment]::SetEnvironmentVariable('GTBOX_LIBRARY_AUTOSCAN_DELAY_MS', $null, 'Process') } catch { }
}
$script:ExitCode = if ($null -eq $script:Counts) { 3 } elseif ($script:Counts.FAIL -gt 0) { 2 } elseif ($script:Counts.UNVERIFIED -gt 0) { 3 } else { 0 }
try { Write-FinalReport } catch { Write-Host ("报告写入异常: " + $_.Exception.Message) -ForegroundColor Red; $script:ExitCode = 3 }
Write-Host ("SUMMARY PASS={0} FAIL={1} UNVERIFIED={2} VERDICT={3} EXIT={4}" -f $script:Counts.PASS,$script:Counts.FAIL,$script:Counts.UNVERIFIED,$script:Verdict,$script:ExitCode)
Write-Host ("EVIDENCE " + $script:EvidenceDir)
Write-Host ("RESULT " + (Join-Path $script:EvidenceDir 'result.json'))
exit $script:ExitCode
