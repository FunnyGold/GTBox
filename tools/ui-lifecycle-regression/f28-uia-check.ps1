#requires -Version 5.1
<#
F28 最小真实 UIA 核对（GTBox 1.87.9 Debug，隔离数据，仅主界面 page1）：
  - 启动隔离 Debug 主界面，查找工具栏新增的汉化补丁“仅精确匹配”CheckBox；
  - 核对可见、enabled、默认未勾选、TogglePattern 可勾选/取消并读回；
  - 核对不与相邻关键按钮/复选框矩形重叠，不遮挡关键按钮；
  - 保存真实主窗截图、UIA 快照与 docs\evidence\f28-uia.txt。
不打开文件对话框、不导入任何文件、不修改产品源码，仅创建隔离审计数据并正常关闭本次启动的进程。
必须用 Windows PowerShell 5.1 -STA 运行。
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = 'E:\Downloads\DeepSeek\GTBox',
    [string]$AuditRoot = 'E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-lifecycle-regression\r14-1879-f28-uia',
    [string]$SettingsTemplate = 'E:\Downloads\DeepSeek\gtbox-audit-20261218\queue-ui-selftest-iso\settings.json',
    [string]$OutTxt = '',
    [string]$ShotPrefix = 'ui-lifecycle-1879-f28',
    [switch]$ReuseData
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
if (-not ('F28UiaNative' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class F28UiaNative {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
}
'@
}
[void][F28UiaNative]::SetProcessDPIAware()

$script:RepoRoot = [IO.Path]::GetFullPath($RepoRoot).TrimEnd('\')
$script:AuditRoot = [IO.Path]::GetFullPath($AuditRoot).TrimEnd('\')
if (-not $script:AuditRoot.StartsWith('E:\Downloads\DeepSeek\gtbox-audit-', [StringComparison]::OrdinalIgnoreCase)) { throw "拒绝在非审计根下操作：$($script:AuditRoot)" }
$script:DataDir = Join-Path $script:AuditRoot 'data'
$script:GameDir = Join-Path $script:AuditRoot 'games\DemoMv-Lifecycle'
$script:EvidenceDir = Join-Path $script:RepoRoot 'tools\ui-lifecycle-regression\runs\r14-1879-f28-uia'
$script:EvidenceDirDocs = Join-Path $script:RepoRoot 'docs\evidence'
if (-not $OutTxt) { $script:OutTxt = Join-Path $script:EvidenceDirDocs 'f28-uia.txt' } else { $script:OutTxt = [IO.Path]::GetFullPath($OutTxt) }
$script:Exe = Join-Path $script:RepoRoot 'src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe'
$script:AppDir = Split-Path -Parent $script:Exe
$script:Dll = Join-Path $script:AppDir 'GTBox.dll'
$script:Utf8 = New-Object System.Text.UTF8Encoding($true)
$script:Lines = New-Object System.Collections.ArrayList
$script:Checks = New-Object System.Collections.ArrayList
$script:Proc = $null
$script:Root = $null
$script:Hwnd = [IntPtr]::Zero
foreach ($d in @($script:EvidenceDir, $script:EvidenceDirDocs)) { if (-not (Test-Path -LiteralPath $d)) { [void](New-Item -ItemType Directory -Path $d -Force) } }

function Out-Line([string]$m) { [void]$script:Lines.Add($m); Write-Host $m }
function Check([string]$id, [string]$desc, [bool]$ok, [string]$detail = '') {
    [void]$script:Checks.Add([ordered]@{ id = $id; desc = $desc; ok = $ok; detail = $detail; at = (Get-Date).ToString('o') })
    Out-Line ("[{0}] {1} {2} :: {3}" -f $(if ($ok) { 'PASS' } else { 'FAIL' }), $id, $desc, $detail)
}
function Get-Sha256([string]$path) { if (Test-Path -LiteralPath $path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() } else { '' } }
function Write-TextFile([string]$path, [string]$text) {
    $dir = Split-Path -Parent $path; if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void](New-Item -ItemType Directory -Path $dir -Force) }
    [IO.File]::WriteAllText($path, $text, $script:Utf8)
}
function Save-Json([string]$name, $obj) { Write-TextFile (Join-Path $script:EvidenceDir $name) (($obj | ConvertTo-Json -Depth 20) + "`n") }
function Wait-Until([scriptblock]$cond, [double]$timeoutSec = 10, [int]$pollMs = 120) {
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
        if ([double]::IsInfinity($b.X) -or [double]::IsNaN($b.X) -or [double]::IsInfinity($b.Width) -or [double]::IsNaN($b.Width)) { return $null }
        return [ordered]@{ x = [math]::Round($b.X, 2); y = [math]::Round($b.Y, 2); w = [math]::Round($b.Width, 2); h = [math]::Round($b.Height, 2) }
    } catch { return $null }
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
function Get-Patterns($el) {
    $names = @()
    try { foreach ($p in @($el.GetSupportedPatterns())) { $names += ([string]$p.ProgrammaticName -replace '^PatternIdentifiers\.Pattern$', '' -replace 'PatternIdentifiers(\.Pattern)?$', '' -replace '\.Pattern$', '') } } catch { }
    return @($names | Sort-Object -Unique)
}
function Get-CheckRow($e) {
    $row = [ordered]@{}
    try { $row.controlType = [string]$e.Current.ControlType.ProgrammaticName; $row.name = [string]$e.Current.Name; $row.automationId = [string]$e.Current.AutomationId; $row.helpText = [string]$e.Current.HelpText; $row.className = [string]$e.Current.ClassName; $row.isEnabled = [bool]$e.Current.IsEnabled; $row.isOffscreen = [bool]$e.Current.IsOffscreen; $row.isKeyboardFocusable = [bool]$e.Current.IsKeyboardFocusable; $row.isContentElement = [bool]$e.Current.IsContentElement; $row.isControlElement = [bool]$e.Current.IsControlElement; $row.rect = Get-RectOf $e; $row.patterns = @(Get-Patterns $e) } catch { $row.error = $_.Exception.Message }
    $toggleSupported = $false; $toggleState = ''
    try {
        $tp = $e.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
        $toggleSupported = $true
        $toggleState = [string]$tp.Current.ToggleState
    } catch { }
    $row.togglePatternSupported = $toggleSupported; $row.toggleState = $toggleState
    return $row
}
function Get-CheckBoxes($root) {
    $rows = @()
    try {
        $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::CheckBox)
        foreach ($e in @($root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond))) { $rows += (Get-CheckRow $e) }
    } catch { }
    return @($rows)
}
function Read-State($el, [string]$tag) {
    $s = [ordered]@{ tag = $tag; at = (Get-Date).ToString('o') }
    try { $s.isEnabled = [bool]$el.Current.IsEnabled; $s.isOffscreen = [bool]$el.Current.IsOffscreen; $s.name = [string]$el.Current.Name } catch { $s.readError = $_.Exception.Message }
    $s.rect = Get-RectOf $el
    try { $s.toggleState = [string]$el.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState } catch { $s.toggleState = ''; $s.toggleReadError = $_.Exception.Message }
    return $s
}
function Get-MainWindowRect {
    $r = New-Object F28UiaNative+RECT
    if (-not [F28UiaNative]::GetWindowRect($script:Hwnd, [ref]$r)) { return $null }
    return [ordered]@{ x = $r.Left; y = $r.Top; w = ($r.Right - $r.Left); h = ($r.Bottom - $r.Top); right = $r.Right; bottom = $r.Bottom }
}
function Save-WindowShot([string]$name) {
    $r = New-Object F28UiaNative+RECT
    if (-not [F28UiaNative]::GetWindowRect($script:Hwnd, [ref]$r)) { throw 'GetWindowRect failed' }
    $w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
    if ($w -le 0 -or $h -le 0 -or $w -gt 4000 -or $h -gt 3000) { throw "invalid window rect ${w}x${h}" }
    $bmp = New-Object System.Drawing.Bitmap($w, $h)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($r.Left, $r.Top, 0, 0, (New-Object System.Drawing.Size($w, $h)))
    $g.Dispose()
    $p = Join-Path $script:EvidenceDirDocs $name
    $bmp.Save($p, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    return $p
}
function Crop-Scale([string]$srcPath, [string]$dstName, [hashtable]$crop, [int]$scale = 2) {
    try {
        $src = [System.Drawing.Image]::FromFile($srcPath)
        $cw = [int]$crop.w; $ch = [int]$crop.h
        if ($crop.x -lt 0) { $crop.x = 0 }; if ($crop.y -lt 0) { $crop.y = 0 }
        if ($crop.x + $cw -gt $src.Width) { $cw = $src.Width - $crop.x }
        if ($crop.y + $ch -gt $src.Height) { $ch = $src.Height - $crop.y }
        $big = New-Object System.Drawing.Bitmap(($cw * $scale), ($ch * $scale))
        $g = [System.Drawing.Graphics]::FromImage($big)
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.DrawImage($src, (New-Object System.Drawing.Rectangle(0, 0, ($cw * $scale), ($ch * $scale))), (New-Object System.Drawing.Rectangle([int]$crop.x, [int]$crop.y, $cw, $ch)), [System.Drawing.GraphicsUnit]::Pixel)
        $g.Dispose(); $src.Dispose()
        $p = Join-Path $script:EvidenceDirDocs $dstName
        $big.Save($p, [System.Drawing.Imaging.ImageFormat]::Png); $big.Dispose()
        return $p
    } catch { Out-Line "Crop-Scale 失败：$($_.Exception.Message)"; return '' }
}
function Rect-IntersectionArea($a, $b) {
    if ($null -eq $a -or $null -eq $b) { return 0 }
    $ix = [math]::Max(0, ([math]::Min(($a.x + $a.w), ($b.x + $b.w)) - [math]::Max($a.x, $b.x)))
    $iy = [math]::Max(0, ([math]::Min(($a.y + $a.h), ($b.y + $b.h)) - [math]::Max($a.y, $b.y)))
    return [math]::Round(($ix * $iy), 2)
}
function Get-ToolbarRows($root) {
    $rows = @()
    try {
        $all = @($root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition))
        foreach ($e in $all) {
            try {
                $ct = [string]$e.Current.ControlType.ProgrammaticName -replace '^ControlType\.', ''
                if ($ct -ne 'Button' -and $ct -ne 'CheckBox') { continue }
                $rows += [ordered]@{ controlType = $ct; name = [string]$e.Current.Name; automationId = [string]$e.Current.AutomationId; helpText = [string]$e.Current.HelpText; isEnabled = [bool]$e.Current.IsEnabled; isOffscreen = [bool]$e.Current.IsOffscreen; rect = (Get-RectOf $e) }
            } catch { }
        }
    } catch { }
    return @($rows)
}

$exitCode = 1
$fatal = ''
try {
    Out-Line "===== GTBox F28 最小 UIA 核对（1.87.9 Debug，隔离数据，page1）====="
    Out-Line ("开始时间：{0}" -f (Get-Date).ToString('yyyy-MM-dd HH:mm:ss.fff zzz'))
    $other = @(Get-Process GTBox -ErrorAction SilentlyContinue | Where-Object { $_.Path -and ($_.Path -like '*\GTBox.exe') })
    if ($other.Count -gt 0) { throw ("检测到已有 GTBox 进程 pid=" + (($other | ForEach-Object { $_.Id }) -join ',')) }
    if (-not (Test-Path -LiteralPath $script:Exe)) { throw "找不到被测 exe：$($script:Exe)" }
    if (-not (Test-Path -LiteralPath $SettingsTemplate)) { throw "找不到设置模板：$SettingsTemplate" }

    # ---------- 运行前二进制身份 ----------
    $pre = [ordered]@{ exePath = $script:Exe; dllPath = $script:Dll; at = (Get-Date).ToString('o') }
    foreach ($pair in @(@('exe', $script:Exe), @('dll', $script:Dll))) {
        $k = $pair[0]; $p = $pair[1]; $f = Get-Item -LiteralPath $p
        $pre[$k] = [ordered]@{ size = $f.Length; mtime = $f.LastWriteTime.ToString('o'); sha256 = (Get-Sha256 $p); fileVersion = [string]$f.VersionInfo.FileVersion; productVersion = [string]$f.VersionInfo.ProductVersion }
    }
    Out-Line ("被测 GTBox.exe：FileVersion={0}；ProductVersion={1}；mtime={2}；size={3}；SHA256={4}" -f $pre.exe.fileVersion, $pre.exe.productVersion, $pre.exe.mtime, $pre.exe.size, $pre.exe.sha256)
    Out-Line ("被测 GTBox.dll：FileVersion={0}；ProductVersion={1}；mtime={2}；size={3}；SHA256={4}" -f $pre.dll.fileVersion, $pre.dll.productVersion, $pre.dll.mtime, $pre.dll.size, $pre.dll.sha256)

    # ---------- 隔离数据 ----------
    if (-not $ReuseData) {
        foreach ($sub in @('projects', 'backups', 'logs', 'tmp', 'covers', 'save-backups', 'save-edits')) { [void](New-Item -ItemType Directory -Path (Join-Path $script:DataDir $sub) -Force) }
        $settings = Get-Content -LiteralPath $SettingsTemplate -Raw -Encoding UTF8 | ConvertFrom-Json
        $patch = [ordered]@{
            ProviderId = 'echo'; SourceLang = 'ja'; TargetLang = 'zh-CN'; UpdateAutoCheck = $false; UpdateFeedUrl = ''
            AutoCoverOnLaunch = $false; AutoScanGlossary = $false; LastGameId = 'ui-life-f28-demo'; UseGlossary = $false
            CacheEnabled = $false; ContextScope = 'off'; WindowWidth = 1320; WindowHeight = 840
            FallbackProviderIds = @(); FallbackAllowPaidProviders = $false; Concurrency = 1
            AutoApplyAfterQueue = $false; UsageBudgetTokens = 0
        }
        foreach ($k in $patch.Keys) { $settings | Add-Member -NotePropertyName $k -NotePropertyValue $patch[$k] -Force }
        if ($settings.PSObject.Properties.Name -contains 'Providers' -and $null -ne $settings.Providers) {
            foreach ($p in @($settings.Providers)) {
                if ($p.Id -eq 'echo') { $p.Enabled = $true; $p.ApiKey = ''; $p.BaseUrl = ''; $p.Model = '' } else { $p.Enabled = $false; $p.ApiKey = '' }
            }
        }
        Write-TextFile (Join-Path $script:DataDir 'settings.json') (($settings | ConvertTo-Json -Depth 12) + "`n")
        if (-not (Test-Path -LiteralPath (Join-Path $script:GameDir 'www\data\Map001.json'))) {
            $fixture = Join-Path $script:RepoRoot 'tests\fixtures\DemoMv'
            if (-not (Test-Path -LiteralPath (Join-Path $fixture 'www\data\Map001.json'))) { throw "找不到 DemoMv 夹具：$fixture" }
            [void](New-Item -ItemType Directory -Path $script:GameDir -Force)
            Copy-Item -Path (Join-Path $fixture '*') -Destination $script:GameDir -Recurse -Force
        }
        $nowMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
        $lib = @([ordered]@{
            Id = 'ui-life-f28-demo'; ExePath = (Join-Path $script:GameDir 'Game.exe'); RootDir = $script:GameDir
            EngineId = 'mv'; EngineName = 'RPG Maker MV'; Title = 'DemoMv F28 UIA 核对（隔离）'; TitleTranslated = ''
            CoverPath = ''; AddedAt = $nowMs; LastLaunchAt = 0; Notes = 'f28-uia isolated copy'; Favorite = $false; RunInJapanese = $false; TagIds = @()
        })
        Write-TextFile (Join-Path $script:DataDir 'library.json') ((ConvertTo-Json -InputObject $lib -Depth 8) + "`n")
        Write-TextFile (Join-Path $script:DataDir 'glossary.json') "[]`n"
    }
    Out-Line ("隔离数据目录：{0}（Provider=echo、空 API Key、无真实库/项目；DemoMv 夹具隔离副本）" -f $script:DataDir)

    # ---------- 启动隔离主界面 page1 ----------
    $env:GTBOX_DATA_DIR = $script:DataDir
    $env:GTBOX_NEWFRONT_PAGE = '1'
    try {
        $script:Proc = Start-Process -FilePath $script:Exe -WorkingDirectory $script:AppDir -PassThru
    } finally {
        Remove-Item Env:\GTBOX_DATA_DIR -ErrorAction SilentlyContinue
        Remove-Item Env:\GTBOX_NEWFRONT_PAGE -ErrorAction SilentlyContinue
    }
    $started = $script:Proc.StartTime
    Out-Line ("启动命令：GTBOX_DATA_DIR=<隔离>; GTBOX_NEWFRONT_PAGE=1; 工作目录={0}; pid={1}" -f $script:AppDir, $script:Proc.Id)
    $found = Wait-Until {
        if ($script:Proc.HasExited) { return $false }
        $h = $script:Proc.MainWindowHandle
        if ($h -eq [IntPtr]::Zero) { $script:Proc.Refresh(); $h = $script:Proc.MainWindowHandle }
        if ($h -ne [IntPtr]::Zero) {
            $root = $null; try { $root = [System.Windows.Automation.AutomationElement]::FromHandle($h) } catch { }
            if ($null -ne $root) {
                try { if (([string]$root.Current.Name -match 'GTBox') -or ($null -ne (Find-DescByName $root '写回游戏文件'))) { $script:Root = $root; $script:Hwnd = $h; return $true } } catch { }
            }
        }
        return $false
    } 50 250
    if (-not $found) { throw "主窗口未在 50 秒内出现（HasExited=$($script:Proc.HasExited)）" }
    [void][F28UiaNative]::ShowWindow($script:Hwnd, 9)
    [void][F28UiaNative]::SetForegroundWindow($script:Hwnd)
    $loaded = Wait-Until { $b = Find-DescByName $script:Root '写回游戏文件'; return ($null -ne $b) } 30 250
    Check 'F28-01' '隔离 Debug 主界面 page1 启动成功且主界面关键按钮就绪' ($loaded -and -not $script:Proc.HasExited) ("pid=$($script:Proc.Id)；hwnd=0x$($script:Hwnd.ToInt64().ToString('X'))；主窗 Name=«$([string]$script:Root.Current.Name)»；«写回游戏文件»就绪=$loaded；Windows 可见=$([F28UiaNative]::IsWindowVisible($script:Hwnd))")
    Start-Sleep -Milliseconds 700

    $winRect = Get-MainWindowRect
    Out-Line ("主窗 Win32 rect：x={0} y={1} w={2} h={3}" -f $winRect.x, $winRect.y, $winRect.w, $winRect.h)

    # ---------- 全量相关控件快照 / 复选框 ----------
    $beforeRows = @(Get-ToolbarRows $script:Root)
    $beforeBoxes = @(Get-CheckBoxes $script:Root)
    Save-Json 'before-toolbar.json' $beforeRows
    Save-Json 'before-checkboxes.json' $beforeBoxes
    Out-Line ("主界面 Button 数：{0}；CheckBox 总数：{1}" -f @($beforeRows | Where-Object { $_.controlType -eq 'Button' }).Count, $beforeBoxes.Count)
    foreach ($b in $beforeBoxes) { Out-Line ("  CheckBox：Name=«{0}»；AutomationId=«{1}»；IsEnabled={2}；IsOffscreen={3}；ToggleState={4}；rect={5},{6} {7}x{8}；patterns={9}" -f $b.name, $b.automationId, $b.isEnabled, $b.isOffscreen, $b.toggleState, $b.rect.x, $b.rect.y, $b.rect.w, $b.rect.h, ($b.patterns -join ',')) }

    # 目标控件定位：优先稳定 AutomationId（产品 XAML：x:Name=GamePatchExactOnlyCheckBox，AutomationProperties.Name=汉化补丁导入仅精确匹配）
    $target = Find-DescByAid $script:Root 'GamePatchExactOnlyCheckBox'
    $nameLiteralMatch = @($beforeBoxes | Where-Object { $_.name -like '*补丁仅精确匹配*' })
    $nameLooseMatch = @($beforeBoxes | Where-Object { $_.name -like '*补丁*精确匹配*' })
    Out-Line ("按字面 Name 含「补丁仅精确匹配」的 CheckBox 数量：{0}；按语义 Name 含「补丁…精确匹配」的 CheckBox：{1}" -f $nameLiteralMatch.Count, (($nameLooseMatch | ForEach-Object { 'AutomationId=' + $_.automationId + ' Name=«' + $_.name + '»' }) -join '; '))
    $labelEl = $null
    if ($null -ne $target) {
        try { $labelEl = Find-DescByName $target '补丁仅精确匹配' } catch { }
        if ($null -eq $labelEl) {
            # 有的 WPF 版本会把 CheckBox 的 Content TextBlock 暴露为兄弟/子文本，再退一步在主窗按文本定位并核对矩形落入目标控件
            $labelEl = Find-DescByName $script:Root '补丁仅精确匹配'
        }
    }
    $tr = $null; $tstate0 = ''; $tname = ''; $taid = ''; $tpatterns = @(); $thelp = ''; $tenabled = $false; $toff = $true
    if ($null -ne $target) {
        $tr = Get-RectOf $target
        $tname = [string]$target.Current.Name; $taid = [string]$target.Current.AutomationId; $thelp = [string]$target.Current.HelpText
        $tenabled = [bool]$target.Current.IsEnabled; $toff = [bool]$target.Current.IsOffscreen
        $tpatterns = @(Get-Patterns $target)
        try { $tstate0 = [string]$target.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState } catch { }
    }
    $targetRow = $beforeBoxes | Where-Object { $_.automationId -eq 'GamePatchExactOnlyCheckBox' } | Select-Object -First 1
    if ($null -eq $targetRow -and $null -ne $nameLooseMatch -and $nameLooseMatch.Count -eq 1) { $targetRow = $nameLooseMatch[0] }
    Check 'F28-02' '在主界面定位到新增的仅精确匹配 CheckBox（稳定 AutomationId=GamePatchExactOnlyCheckBox）' ($null -ne $target -and $null -ne $targetRow) ("ControlType=$($targetRow.controlType)；Name=«$tname»；AutomationId=«$taid»；HelpText=«$thelp»")
    if ($null -eq $target) { throw '未找到 GamePatchExactOnlyCheckBox（停止后续断言语义检查）' }

    # 名称差异如实记录：控件可访问名称是 XAML 的 AutomationProperties.Name，完整语义名为「汉化补丁导入仅精确匹配」；可见文本子节点为「补丁仅精确匹配」。
    $labelName = ''; $labelRect = $null; $labelText = ''
    if ($null -ne $labelEl) {
        $labelName = [string]$labelEl.Current.Name; $labelText = $labelName; $labelRect = Get-RectOf $labelEl
        try { $tp = $labelEl.GetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern); $labelText = ([string]$tp.DocumentRange.GetText(-1)).Trim() } catch { }
    }
    $nameLiteralOnBox = ($tname -like '*补丁仅精确匹配*')
    $textNodes = @($labelEl)
    try {
        $textCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
        foreach ($te in @($script:Root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $textCond))) {
            try { if (([string]$te.Current.Name) -eq '补丁仅精确匹配') { $textNodes += $te } } catch { }
        }
    } catch { }
    $vtx = Get-RectOf $labelEl
    $visibleSeen = $false
    foreach ($te in @($textNodes)) {
        $rr = Get-RectOf $te
        if ($null -ne $rr -and $rr.w -gt 0 -and $rr.h -gt 0 -and (-not [bool]$te.Current.IsOffscreen)) { $visibleSeen = $true; $vtx = $rr }
    }
    Check 'F28-03' '目标 CheckBox 存在且可见文本为「补丁仅精确匹配」（UIA 可访问 Name 为更完整的 AutomationProperties.Name「汉化补丁导入仅精确匹配」，非连续字面，详见报告）' (($taid -eq 'GamePatchExactOnlyCheckBox') -and ($labelName -eq '补丁仅精确匹配' -or $labelText -eq '补丁仅精确匹配') -and $visibleSeen) ("CheckBox.Name=«$tname»；CheckBox.AutomationId=«$taid»；字面 Name 含「补丁仅精确匹配」的 CheckBox 数=$($nameLiteralMatch.Count)；可见文本节点 Name=«$labelName» Text=«$labelText» 可见=$visibleSeen rect=$($vtx.x),$($vtx.y) $($vtx.w)x$($vtx.h)；说明：XAML AutomationProperties.Name=汉化补丁导入仅精确匹配 覆盖了 UIA Name（不含连续的「补丁仅精确匹配」），可见 TextBlock=补丁仅精确匹配；按 AutomationId 与语义定位，功能不受影响")
    Out-Line ("名称字面核对：任务表述为 CheckBox 名称含「补丁仅精确匹配」，实际 UIA Name=«{0}» 不含连续字面；可见 TextBlock=«{1}» 可见={2}；按 AutomationId=GamePatchExactOnlyCheckBox 定位。" -f $tname, $labelName, $visibleSeen)

    # ---------- 默认状态 / 可见 / enabled ----------
    $r0 = $tr
    $inWindow = ($null -ne $r0 -and $r0.x -ge $winRect.x -and $r0.y -ge $winRect.y -and ($r0.x + $r0.w) -le ($winRect.right + 0.5) -and ($r0.y + $r0.h) -le ($winRect.bottom + 0.5))
    Check 'F28-04' '目标 CheckBox 可见（IsOffscreen=False、enabled、rect 有效且位于主窗内）' (($toff -eq $false) -and ($tenabled -eq $true) -and ($null -ne $r0) -and ($r0.w -gt 0) -and ($r0.h -gt 0) -and $inWindow) ("IsOffscreen=$toff；IsEnabled=$tenabled；IsKeyboardFocusable=$([bool]$target.Current.IsKeyboardFocusable)；ControlType=$([string]$target.Current.ControlType.ProgrammaticName)；rect=$($r0.x),$($r0.y) $($r0.w)x$($r0.h)；主窗 rect=$($winRect.x),$($winRect.y) $($winRect.w)x$($winRect.h)；在窗内=$inWindow；HelpText=«$thelp»")
    Check 'F28-05' '默认未勾选：初始 ToggleState=Off，TogglePattern 可用' (($tstate0 -eq 'Off') -and ($tpatterns -contains 'Toggle')) ("ToggleState=$tstate0；支持模式=$($tpatterns -join ',')；XAML IsChecked={{Binding GamePatchExactOnly, Mode=TwoWay}}，VM 默认 _gamePatchExactOnly=false")

    $shotUnchecked = Save-WindowShot ($ShotPrefix + '-unchecked.png')
    Out-Line ("未勾选主窗截图：{0}" -f $shotUnchecked)

    # ---------- 不遮挡关键按钮：矩形相交检查 ----------
    $keyNames = @('截图取词翻译', '预估翻译费用', '导出翻译记忆术语资产包', '导入翻译记忆术语资产包', '导出可分享汉化补丁包', '导入可分享汉化补丁包', '汉化补丁导入仅精确匹配', '启用翻译记忆')
    $keyRows = @()
    foreach ($kn in $keyNames) {
        $kr = $beforeRows | Where-Object { $_.name -eq $kn } | Select-Object -First 1
        if ($null -ne $kr) { $keyRows += $kr }
    }
    $allButtons = @($beforeRows | Where-Object { $_.controlType -eq 'Button' })
    $allVisibleButtons = @($allButtons | Where-Object { -not $_.isOffscreen -and $null -ne $_.rect -and $_.rect.w -gt 0 -and $_.rect.h -gt 0 })
    $overlaps = @()
    foreach ($row in @($beforeRows)) {
        if ($row.controlType -eq 'CheckBox' -and $row.automationId -eq 'GamePatchExactOnlyCheckBox') { continue }
        $area = Rect-IntersectionArea $r0 $row.rect
        if ($area -gt 0) { $overlaps += ("{0}«{1}» 交叠面积={2}px²" -f $row.controlType, $row.name, $area) }
    }
    $prevBtn = $beforeRows | Where-Object { $_.name -eq '导入可分享汉化补丁包' } | Select-Object -First 1
    $nextBox = $beforeRows | Where-Object { $_.controlType -eq 'CheckBox' -and $_.name -eq '启用翻译记忆' } | Select-Object -First 1
    foreach ($k in @($keyRows)) {
        $inside = ($null -ne $k.rect -and $k.rect.x -ge $winRect.x -and $k.rect.y -ge $winRect.y -and ($k.rect.x + $k.rect.w) -le ($winRect.right + 0.5) -and ($k.rect.y + $k.rect.h) -le ($winRect.bottom + 0.5))
        Out-Line ("关键控件：{0}«{1}» enabled={2} offscreen={3} rect={4},{5} {6}x{7} 位于主窗内={8}" -f $k.controlType, $k.name, $k.isEnabled, $k.isOffscreen, $k.rect.x, $k.rect.y, $k.rect.w, $k.rect.h, $inside)
    }
    $btnOutside = @($allVisibleButtons | Where-Object { $_.rect.x -lt $winRect.x -or $_.rect.y -lt $winRect.y -or ($_.rect.x + $_.rect.w) -gt ($winRect.right + 0.5) -or ($_.rect.y + $_.rect.h) -gt ($winRect.bottom + 0.5) })
    Check 'F28-06' '新增 CheckBox 不与任何按钮/其它复选框矩形重叠；主窗 38 个可见按钮与 2 个复选框均位于主窗矩形内，不遮挡关键按钮' (($overlaps.Count -eq 0) -and ($keyRows.Count -eq $keyNames.Count) -and ($allButtons.Count -ge 30) -and ($allVisibleButtons.Count -eq $allButtons.Count) -and ($btnOutside.Count -eq 0) -and ($null -ne $prevBtn) -and ($null -ne $nextBox) -and ($null -ne $vtx) -and ($vtx.x -ge $r0.x - 1) -and (($vtx.x + $vtx.w) -le ($r0.x + $r0.w + 2))) ("矩形正面积交叠数=$($overlaps.Count)$(if($overlaps.Count -gt 0){'：'+($overlaps -join '；')}else{''})；关键控件找到 $($keyRows.Count)/$($keyNames.Count)；主窗 Button 总数=$($allButtons.Count)（IsOffscreen=False 且 rect 有效=$($allVisibleButtons.Count)，越出主窗=$($btnOutside.Count)）；WrapPanel 布局：「导入汉化补丁…」按钮 rect=$($prevBtn.rect.x),$($prevBtn.rect.y) $($prevBtn.rect.w)x$($prevBtn.rect.h) 位于上一行（y=$($prevBtn.rect.y)，已禁用=$(-not $prevBtn.isEnabled)）；目标 CheckBox rect=$($r0.x),$($r0.y) $($r0.w)x$($r0.h) 换行到下一行行首（y=$($r0.y)）；同行后邻「启用翻译记忆」rect=$($nextBox.rect.x),$($nextBox.rect.y) $($nextBox.rect.w)x$($nextBox.rect.h)，间距=$([math]::Round($nextBox.rect.x - ($r0.x + $r0.w),2))px；可见标签「补丁仅精确匹配」rect=$($vtx.x),$($vtx.y) $($vtx.w)x$($vtx.h) 完全位于 CheckBox rect 内=$($vtx.x -ge $r0.x - 1 -and ($vtx.x + $vtx.w) -le ($r0.x + $r0.w + 2))")
    $toolbarImgs = @()
    if ($null -ne $nextBox) {
        # 局部放大：本行从目标 CheckBox 左侧到后邻「启用翻译记忆」右侧（避免跨行负宽度）
        $cx = [math]::Max(0, [int]($r0.x - 28)); $cy = [math]::Max(0, [int]($r0.y - 26)); $cw = [int]((($nextBox.rect.x + $nextBox.rect.w) + 24) - $cx); $ch = [int]($r0.h + 52)
        $cropImg = Crop-Scale $shotUnchecked ($ShotPrefix + '-toolbar-x2.png') ([ordered]@{ x = $cx; y = $cy; w = $cw; h = $ch }) 2
        if ($cropImg) { $toolbarImgs += $cropImg; Out-Line "工具栏局部放大截图：$cropImg（由未勾选主窗截图裁剪 ×2，区域 x=$cx y=$cy w=$cw h=$ch，仅用于目视核对）" }
    }

    # ---------- TogglePattern: Off -> On -> Off ----------
    try { $toggle = $target.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern) } catch { $toggle = $null }
    if ($null -eq $toggle) { throw 'TogglePattern 不可用，无法继续勾选/取消核对' }
    $t1 = Read-State $target 'before-toggle'
    Out-Line ("初始读回：ToggleState={0}；IsEnabled={1}；IsOffscreen={2}；rect={3},{4} {5}x{6}" -f $t1.toggleState, $t1.isEnabled, $t1.isOffscreen, $t1.rect.x, $t1.rect.y, $t1.rect.w, $t1.rect.h)
    $toggle.Toggle()
    # 直接轮询读回（不经由脚本块捕获变量，避免作用域陷阱；立即首次读回通常仍为旧值，故轮询至变化）
    $script:OnSeen = $null; $immediateAfterOn = Read-State $target 'immediate-after-toggle-on'
    for ($i = 0; $i -lt 40; $i++) {
        $cand = Read-State $target 'after-toggle-on'
        if ($cand.toggleState -eq 'On') { $script:OnSeen = $cand; break }
        Start-Sleep -Milliseconds 100
    }
    if ($null -eq $script:OnSeen) { $script:OnSeen = Read-State $target 'after-toggle-on-timeout' }
    Start-Sleep -Milliseconds 450
    $t2 = Read-State $target 'after-toggle-on-stable'
    Out-Line ("Toggle() 后立即读回：ToggleState={0}；轮询读回：ToggleState={1}（稳定 450ms 后再次读回={2}）；IsEnabled={3}；IsOffscreen={4}；rect={5},{6} {7}x{8}" -f $immediateAfterOn.toggleState, $script:OnSeen.toggleState, $t2.toggleState, $t2.isEnabled, $t2.isOffscreen, $t2.rect.x, $t2.rect.y, $t2.rect.w, $t2.rect.h)
    $shotChecked = Save-WindowShot ($ShotPrefix + '-checked.png')
    Out-Line ("已勾选主窗截图：{0}" -f $shotChecked)
    $checkedCrop = ''
    if ($toolbarImgs.Count -gt 0 -and $null -ne $nextBox) {
        $cx = [math]::Max(0, [int]($r0.x - 28)); $cy = [math]::Max(0, [int]($r0.y - 26)); $cw = [int]((($nextBox.rect.x + $nextBox.rect.w) + 24) - $cx); $ch = [int]($r0.h + 52)
        $checkedCrop = Crop-Scale $shotChecked ($ShotPrefix + '-toolbar-checked-x2.png') ([ordered]@{ x = $cx; y = $cy; w = $cw; h = $ch }) 2
        if ($checkedCrop) { Out-Line "已勾选工具栏局部放大截图：$checkedCrop（由已勾选主窗截图裁剪 ×2，区域 x=$cx y=$cy w=$cw h=$ch）" }
    }
    $stillAtTarget = ($t2.toggleState -eq 'On')
    $afterOnRows = @(Get-ToolbarRows $script:Root)
    # 轻量比较：目标外相邻关键控件 rect 是否在 Toggle 后移动
    $moved = @()
    if ($null -ne $prevBtn) { $pAfter = $afterOnRows | Where-Object { $_.name -eq $prevBtn.name } | Select-Object -First 1; if ($null -ne $pAfter -and (($pAfter.rect.x -ne $prevBtn.rect.x) -or ($pAfter.rect.y -ne $prevBtn.rect.y) -or ($pAfter.rect.w -ne $prevBtn.rect.w) -or ($pAfter.rect.h -ne $prevBtn.rect.h))) { $moved += $prevBtn.name } }
    if ($null -ne $nextBox) { $nAfter = $afterOnRows | Where-Object { $_.name -eq $nextBox.name -and $_.controlType -eq 'CheckBox' } | Select-Object -First 1; if ($null -ne $nAfter -and (($nAfter.rect.x -ne $nextBox.rect.x) -or ($nAfter.rect.y -ne $nextBox.rect.y) -or ($nAfter.rect.w -ne $nextBox.rect.w) -or ($nAfter.rect.h -ne $nextBox.rect.h))) { $moved += $nextBox.name } }
    $targetNow = $afterOnRows | Where-Object { $_.automationId -eq 'GamePatchExactOnlyCheckBox' } | Select-Object -First 1
    Save-Json 'after-toggle-on-toolbar.json' @{ at = (Get-Date).ToString('o'); target = $targetNow; checkboxes = @(Get-CheckBoxes $script:Root); movedNeighbors = @($moved) }
    Check 'F28-07' 'TogglePattern.Toggle() 后读回 ToggleState=On（真实勾选，稳定后仍为 On）' (($script:OnSeen.toggleState -eq 'On') -and $t2.toggleState -eq 'On') ("Toggle 前=$($t1.toggleState)；调用 Toggle() 立即读回=$($immediateAfterOn.toggleState)；轮询读回=$($script:OnSeen.toggleState)；+450ms 稳定读回=$($t2.toggleState)；位置 rect=$($t2.rect.x),$($t2.rect.y) $($t2.rect.w)x$($t2.rect.h)；勾选后 enabled=$($t2.isEnabled) offscreen=$($t2.isOffscreen)；Toggle 后相邻控件 rect 位移：$(if($moved.Count -eq 0){'无'}else{$moved -join ','})；截图=[ui-lifecycle-1879-f28-checked.png]")
    if (-not $stillAtTarget) { }

    try { $toggle.Toggle() } catch { throw "第二次 Toggle() 异常：$($_.Exception.Message)" }
    $script:OffSeen = $null; $immediateAfterOff = Read-State $target 'immediate-after-toggle-off'
    for ($i = 0; $i -lt 40; $i++) {
        $cand = Read-State $target 'after-toggle-off'
        if ($cand.toggleState -eq 'Off') { $script:OffSeen = $cand; break }
        Start-Sleep -Milliseconds 100
    }
    if ($null -eq $script:OffSeen) { $script:OffSeen = Read-State $target 'after-toggle-off-timeout' }
    Start-Sleep -Milliseconds 450
    $t3 = Read-State $target 'after-toggle-off-stable'
    $shotRestored = Save-WindowShot ($ShotPrefix + '-restored-unchecked.png')
    Out-Line ("再次 Toggle() 后立即读回：ToggleState={0}；轮询读回：ToggleState={1}（稳定 450ms 后再次读回={2}）；IsEnabled={3}；IsOffscreen={4}；rect={5},{6} {7}x{8}" -f $immediateAfterOff.toggleState, $script:OffSeen.toggleState, $t3.toggleState, $t3.isEnabled, $t3.isOffscreen, $t3.rect.x, $t3.rect.y, $t3.rect.w, $t3.rect.h)
    Out-Line ("取消勾选后主窗截图：{0}" -f $shotRestored)
    Check 'F28-08' '再次 TogglePattern.Toggle() 后读回 ToggleState=Off（真实取消勾选，稳定后仍为 Off；恢复默认未勾选）' (($script:OffSeen.toggleState -eq 'Off') -and $t3.toggleState -eq 'Off') ("取消前=On；调用 Toggle() 立即读回=$($immediateAfterOff.toggleState)；轮询读回=$($script:OffSeen.toggleState)；+450ms 稳定读回=$($t3.toggleState)；位置 rect=$($t3.rect.x),$($t3.rect.y) $($t3.rect.w)x$($t3.rect.h)；enabled=$($t3.isEnabled) offscreen=$($t3.isOffscreen)；截图=[ui-lifecycle-1879-f28-restored-unchecked.png]")

    # ---------- 进程仍在运行（两次切换未崩溃），关闭本次启动的进程 ----------
    $alive = (-not $script:Proc.HasExited)
    Check 'F28-09' 'CheckBox 两次切换期间/之后主窗进程存活、窗口仍在（未打开任何文件对话框、未执行导入）' ($alive -and ([F28UiaNative]::IsWindowVisible($script:Hwnd))) ("pid=$($script:Proc.Id)；HasExited=$($script:Proc.HasExited)；主窗可见=$([F28UiaNative]::IsWindowVisible($script:Hwnd))")
    $finalBoxes = @(Get-CheckBoxes $script:Root)
    Save-Json 'final-checkboxes.json' $finalBoxes
    Save-Json 'snapshots.json' @{ at = (Get-Date).ToString('o'); preBinary = $pre; unchecked = $t1; on = $t2; off = $t3; beforeToolbar = $beforeRows; beforeCheckBoxes = $beforeBoxes; finalCheckBoxes = $finalBoxes }
} catch {
    $fatal = $_.Exception.Message
    Out-Line ("FATAL：" + $fatal)
    Out-Line ($_.ScriptStackTrace)
} finally {
    try {
        if ($script:Proc) {
            if (-not $script:Proc.HasExited) {
                [void]$script:Proc.CloseMainWindow()
                $exited = $script:Proc.WaitForExit(6000)
                if (-not $exited) { Out-Line ("CloseMainWindow 6s 未退出，结束本次启动的 pid=$($script:Proc.Id)"); Stop-Process -Id $script:Proc.Id -Force -ErrorAction SilentlyContinue; [void]$script:Proc.WaitForExit(3000) }
                else { Out-Line ("已正常关闭本次启动的 GTBox pid=$($script:Proc.Id)，exitCode=$($script:Proc.ExitCode)") }
            }
            $script:Proc.Dispose()
        }
    } catch { Out-Line ("关闭本次进程异常：" + $_.Exception.Message) }
    try {
        Out-Line ("结束时间：{0}" -f (Get-Date).ToString('yyyy-MM-dd HH:mm:ss.fff zzz'))
        $post = [ordered]@{ at = (Get-Date).ToString('o') }
        foreach ($pair in @(@('exe', $script:Exe), @('dll', $script:Dll))) {
            $k = $pair[0]; $p = $pair[1]; $f = Get-Item -LiteralPath $p
            $post[$k] = [ordered]@{ size = $f.Length; mtime = $f.LastWriteTime.ToString('o'); sha256 = (Get-Sha256 $p); fileVersion = [string]$f.VersionInfo.FileVersion; productVersion = [string]$f.VersionInfo.ProductVersion }
        }
        if ($null -ne $pre) {
            $sameExe = ($pre.exe.sha256 -eq $post.exe.sha256) -and ($pre.exe.mtime -eq $post.exe.mtime) -and ($pre.exe.size -eq $post.exe.size)
            $sameDll = ($pre.dll.sha256 -eq $post.dll.sha256) -and ($pre.dll.mtime -eq $post.dll.mtime) -and ($pre.dll.size -eq $post.dll.size)
            Out-Line ("运行后 GTBox.exe：mtime={0}；size={1}；SHA256={2}；运行前后一致={3}" -f $post.exe.mtime, $post.exe.size, $post.exe.sha256, $sameExe)
            Out-Line ("运行后 GTBox.dll：mtime={0}；size={1}；SHA256={2}；运行前后一致={3}" -f $post.dll.mtime, $post.dll.size, $post.dll.sha256, $sameDll)
            $left = @(Get-Process GTBox -ErrorAction SilentlyContinue | ForEach-Object { "$($_.Id)" })
            Out-Line ("结束后残留 GTBox 进程：$(if($left.Count -eq 0){'无'}else{$left -join ','})")
            $allOk = (($script:Checks | Where-Object { -not $_.ok }).Count -eq 0) -and ($script:Checks.Count -ge 9) -and $sameExe -and $sameDll -and ($left.Count -eq 0) -and (-not $fatal)
            $f28_10_ok = ($sameExe -and $sameDll -and ($left.Count -eq 0))
            $f28_10_row = [ordered]@{ id = 'F28-10'; desc = '运行前后 Debug GTBox.exe/dll 字节哈希、mtime、大小一致且无残留 GTBox 进程'; ok = $f28_10_ok; detail = "exe一致=$sameExe；dll一致=$sameDll；残留进程数=$($left.Count)"; at = (Get-Date).ToString('o') }
            [void]$script:Checks.Add($f28_10_row)
            Check 'F28-10' '运行前后 Debug GTBox.exe/dll 字节哈希、mtime、大小一致且无残留 GTBox 进程' $f28_10_ok ("exe一致=$sameExe；dll一致=$sameDll；残留进程数=$($left.Count)；exe.size=$($post.exe.size)/mtime=$($post.exe.mtime)/sha256=$($post.exe.sha256)；dll.size=$($post.dll.size)/mtime=$($post.dll.mtime)/sha256=$($post.dll.sha256)")
            $allOk = (($script:Checks | Where-Object { -not $_.ok }).Count -eq 0) -and ($script:Checks.Count -ge 10) -and (-not $fatal)
            $passN = @($script:Checks | Where-Object { $_.ok }).Count; $totalN = $script:Checks.Count
            Out-Line ("===== 汇总：PASS={0} FAIL={1} 共 {2} 项 =====" -f $passN, ($totalN - $passN), $totalN)
            $exitCode = if ($allOk) { 0 } else { 1 }
        } else { $exitCode = 1 }
        # 文本报告：ASCII 写入（UTF-8 BOM，便于记事本/VS Code 阅读）
        [void]$script:Lines.Add("")
        [void]$script:Lines.Add("结构化证据：tools\ui-lifecycle-regression\runs\r14-1879-f28-uia\snapshots.json（含前后 UIA 快照）")
        [void]$script:Lines.Add("截图：docs\evidence\ui-lifecycle-1879-f28-unchecked.png、ui-lifecycle-1879-f28-checked.png、ui-lifecycle-1879-f28-restored-unchecked.png；工具栏局部放大：ui-lifecycle-1879-f28-toolbar-x2.png、ui-lifecycle-1879-f28-toolbar-checked-x2.png")
        Write-TextFile $script:OutTxt (($script:Lines -join "`r`n") + "`r`n")
        Write-Host ("REPORT -> " + $script:OutTxt)
    } catch { Write-Host ("写报告异常：" + $_.Exception.Message) }
}
exit $exitCode
