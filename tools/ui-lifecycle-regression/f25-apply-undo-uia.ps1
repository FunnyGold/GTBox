#requires -Version 5.1
<#
GTBox 1.87.10 F-25 真实 UI 专项：筛选范围“应用替换 / 撤销替换”
  隔离项目 4 条：りんごを食べる→吃苹果（已译）、アップルパイ→苹果派（已译）、
                 バナナ→香蕉（已译）、みかん→苹果汁（Failed=true）。
  真实流程：
    GTBOX_NEWFRONT_PAGE=1 启动 → 点“失败 1”筛选 chip（仅 1 条）→ 展开查找替换面板
    → 填查找“苹果”/替换为“梨” → 取消勾选“整个项目范围” → 点预览（命中 1/扫描 1/涉及 1 + 子集警告）
    → 真实鼠标点击“应用替换” → 校验磁盘/UIA 仅失败条目 苹果汁→梨汁，其余 3 条不变，项目已保存
    → 真实鼠标点击“撤销替换” → 校验磁盘/UIA 仅失败条目恢复 苹果汁，其余 3 条不变。
  只写审计根 E:\Downloads\DeepSeek\gtbox-audit-* 与 tools\ui-lifecycle-regression\runs\<Stamp>。
  必须用 Windows PowerShell 5.1 -STA 运行。
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = 'E:\Downloads\DeepSeek\GTBox',
    [string]$AuditRoot = 'E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-f25-apply',
    [string]$Stamp = 'f25-apply-18710-final',
    [string]$SettingsTemplate = 'E:\Downloads\DeepSeek\gtbox-audit-20261218\queue-ui-selftest-iso\settings.json',
    [string]$ExePath = ''
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

if (-not ('UiF25ApplyNative' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class UiF25ApplyNative {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int n);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);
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
[void][UiF25ApplyNative]::SetProcessDPIAware()

$script:StartedAt = Get-Date
$script:RepoRoot = [IO.Path]::GetFullPath($RepoRoot).TrimEnd('\')
$script:AuditRoot = [IO.Path]::GetFullPath($AuditRoot).TrimEnd('\')
if (-not $script:AuditRoot.StartsWith('E:\Downloads\DeepSeek\gtbox-audit-', [StringComparison]::OrdinalIgnoreCase)) { throw "拒绝在非审计根下操作：$($script:AuditRoot)" }
$script:OutDir = Join-Path $script:AuditRoot 'out'
$script:EvidenceDir = Join-Path $script:RepoRoot ('tools\ui-lifecycle-regression\runs\' + $Stamp)
$script:Exe = if ($ExePath) { [IO.Path]::GetFullPath($ExePath) } else { Join-Path $script:RepoRoot 'src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe' }
$script:AppDir = Split-Path -Parent $script:Exe
$script:Utf8 = New-Object System.Text.UTF8Encoding($false)
$script:Checks = New-Object System.Collections.ArrayList
$script:Timeline = New-Object System.Collections.ArrayList
$script:Proc = $null; $script:MainWin = $null; $script:MainHwnd = [IntPtr]::Zero; $script:AppPid = 0
$script:LaunchedPids = @()
foreach ($d in @($script:AuditRoot, $script:OutDir, $script:EvidenceDir)) { if (-not (Test-Path -LiteralPath $d)) { [void](New-Item -ItemType Directory -Path $d -Force) } }
$runLog = Join-Path $script:EvidenceDir 'run.log'
Set-Content -LiteralPath $runLog -Value ("# F25 apply/undo real UI run " + $script:StartedAt.ToString('o')) -Encoding UTF8

function Now { (Get-Date).ToString('HH:mm:ss.fff') }
function Note([string]$m) {
    $line = (Now) + ' ' + $m
    [void]$script:Timeline.Add($line)
    Write-Host $line
    Add-Content -LiteralPath $runLog -Value $line -Encoding UTF8
}
function Check([string]$id, [string]$desc, [bool]$ok, [string]$detail = '') {
    [void]$script:Checks.Add([ordered]@{ id = $id; desc = $desc; ok = $ok; detail = $detail; at = (Get-Date).ToString('o') })
    $msg = "[{0}] {1} {2} :: {3}" -f $(if ($ok) { 'PASS' } else { 'FAIL' }), $id, $desc, $detail
    Write-Host $msg
    Add-Content -LiteralPath $runLog -Value ((Now) + ' ' + $msg) -Encoding UTF8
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
function Get-Sha256([string]$path) { if (Test-Path -LiteralPath $path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() } else { '' } }
$script:BeforeExeSha = Get-Sha256 $script:Exe
$script:BeforeDllSha = Get-Sha256 (Join-Path $script:AppDir 'GTBox.dll')
$exeMeta0 = Get-Item -LiteralPath $script:Exe
function Flush-Results {
    $dllPath = Join-Path $script:AppDir 'GTBox.dll'
    $obj = [ordered]@{
        stamp = $Stamp; at = (Get-Date).ToString('o'); repo = $script:RepoRoot; exe = $script:Exe
        exeFileVersion = [string]$exeMeta0.VersionInfo.FileVersion
        exeProductVersion = [string]$exeMeta0.VersionInfo.ProductVersion
        exeMtime = $exeMeta0.LastWriteTime.ToString('o')
        exeShaBefore = $script:BeforeExeSha; exeShaAfter = (Get-Sha256 $script:Exe)
        dllShaBefore = $script:BeforeDllSha; dllShaAfter = (Get-Sha256 $dllPath)
        checks = @($script:Checks); timeline = @($script:Timeline)
    }
    Write-TextFile (Join-Path $script:EvidenceDir 'result.json') (($obj | ConvertTo-Json -Depth 20) + "`n")
}
function Wait-Until([scriptblock]$cond, [double]$timeoutSec = 10, [int]$pollMs = 100) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $timeoutSec) {
        try { if (& $cond) { return $true } } catch { }
        Start-Sleep -Milliseconds $pollMs
    }
    return $false
}
function Get-RectOf($el) {
    try { $b = $el.Current.BoundingRectangle; return [ordered]@{ x = [math]::Round($b.X); y = [math]::Round($b.Y); w = [math]::Round($b.Width); h = [math]::Round($b.Height) } } catch { return $null }
}
function Find-DescByAid($Root, [string]$Aid) {
    try { $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Aid); return $Root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond) } catch { return $null }
}
function Find-DescByName($Root, [string]$Name) {
    try { $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $Name); return $Root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond) } catch { return $null }
}
function Find-DescByType($Root, [string]$TypeName) {
    try { $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::$TypeName); return @($Root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)) } catch { return @() }
}
function Find-BtnByRegex($Root, [string]$Pattern) {
    $cands = @()
    foreach ($b in @(Find-DescByType $Root 'Button')) { try { if ([string]$b.Current.Name -match $Pattern) { $cands += $b } } catch { } }
    foreach ($b in $cands) { try { if ($b.Current.IsEnabled -and -not $b.Current.IsOffscreen) { return $b } } catch { } }
    if ($cands.Count -gt 0) { return $cands[0] }
    return $null
}
function Get-BtnInfo($b) {
    if ($null -eq $b) { return $null }
    try { return [ordered]@{ name = [string]$b.Current.Name; aid = [string]$b.Current.AutomationId; help = [string]$b.Current.HelpText; enabled = [bool]$b.Current.IsEnabled; offscreen = [bool]$b.Current.IsOffscreen; rect = (Get-RectOf $b) } } catch { return $null }
}
function Get-AppTopWindows([int]$AppPid, [bool]$VisibleOnly = $true) {
    $list = @()
    foreach ($h in [UiF25ApplyNative]::WindowsOf($AppPid)) {
        try {
            $vis = [bool][UiF25ApplyNative]::IsWindowVisible($h)
            if ($VisibleOnly -and -not $vis) { continue }
            $el = [System.Windows.Automation.AutomationElement]::FromHandle($h)
            if ($null -eq $el) { continue }
            $r = New-Object UiF25ApplyNative+RECT; [void][UiF25ApplyNative]::GetWindowRect($h, [ref]$r)
            $list += [pscustomobject]@{ Hwnd = $h; Element = $el; Title = [UiF25ApplyNative]::TitleOf($h); Class = [UiF25ApplyNative]::ClassOf($h); Rect = $r; Visible = $vis }
        } catch { }
    }
    return $list
}
function Get-ChildRows($Root, [string]$ControlTypeName) {
    $rows = @()
    foreach ($e in @(Find-DescByType $Root $ControlTypeName)) {
        try { $rows += [ordered]@{ name = [string]$e.Current.Name; aid = [string]$e.Current.AutomationId; help = [string]$e.Current.HelpText; enabled = [bool]$e.Current.IsEnabled; offscreen = [bool]$e.Current.IsOffscreen; rect = (Get-RectOf $e) } } catch { }
    }
    return $rows
}
function Get-UiTexts($Root) {
    return @(Find-DescByType $Root 'Text' | ForEach-Object { try { [string]$_.Current.Name } catch { '' } } | Where-Object { $_.Trim().Length -gt 0 })
}
function Get-ListTexts($Root) {
    # 翻译列表为 WPF ListBox：原文/状态是 TextBlock(Text)，译文单元格是可编辑 TextBox(Edit/ValuePattern)。
    # 只收集 ListBox 后代，避免把查找替换面板的预览明细（如“苹果汁 → 梨汁”）误当成列表行。
    $vals = @()
    try {
        $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::List)
        foreach ($lst in @($Root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond))) {
            foreach ($e in @(Find-DescByType $lst 'Text')) { try { $v = [string]$e.Current.Name; if ($v.Trim().Length -gt 0) { $vals += $v } } catch { } }
            foreach ($e in @(Find-DescByType $lst 'Edit')) { try { $v = [string]$e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value; if ($v.Trim().Length -gt 0) { $vals += $v } } catch { } }
        }
    } catch { }
    return @($vals | Select-Object -Unique)
}
function Save-WindowShot([string]$Label, $Hwnd) {
    try {
        $r = New-Object UiF25ApplyNative+RECT
        if (-not [UiF25ApplyNative]::GetWindowRect($Hwnd, [ref]$r)) { return $null }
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
function Assert-UnderAudit([string]$Path) {
    $full = [IO.Path]::GetFullPath($Path)
    if (-not $full.StartsWith($script:AuditRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "隔离路径校验失败：$full" }
    return $full
}
function Initialize-IsolatedData([string]$Dir, [string]$GameId, [string]$GameTitle, [string]$ProviderId, $Segments = $null) {
    $full = Assert-UnderAudit $Dir
    if (Test-Path -LiteralPath $full) { Remove-Item -LiteralPath $full -Recurse -Force }
    foreach ($sub in @('projects', 'backups', 'logs', 'tmp', 'covers', 'save-backups', 'save-edits')) { [void](New-Item -ItemType Directory -Path (Join-Path $full $sub) -Force) }
    $gameDir = Join-Path $script:AuditRoot ('games\' + $GameId)
    if (-not (Test-Path -LiteralPath $gameDir)) { [void](New-Item -ItemType Directory -Path $gameDir -Force) }
    $settings = Get-Content -LiteralPath $SettingsTemplate -Raw -Encoding UTF8 | ConvertFrom-Json
    $patch = [ordered]@{
        ProviderId = $ProviderId; SourceLang = 'ja'; TargetLang = 'zh-CN'; UpdateAutoCheck = $false; UpdateFeedUrl = ''
        AutoCoverOnLaunch = $false; AutoScanGlossary = $false; LastGameId = $GameId; UseGlossary = $false
        CacheEnabled = $false; ContextScope = 'off'; WindowWidth = 1320; WindowHeight = 840
        FallbackProviderIds = @(); FallbackAllowPaidProviders = $false; Concurrency = 1
        AutoApplyAfterQueue = $false; UsageBudgetTokens = 0
    }
    foreach ($k in $patch.Keys) { $settings | Add-Member -NotePropertyName $k -NotePropertyValue $patch[$k] -Force }
    if ($settings.PSObject.Properties.Name -contains 'Providers' -and $null -ne $settings.Providers) {
        foreach ($p in @($settings.Providers)) {
            if ($p.Id -eq $ProviderId) { $p.Enabled = $true; $p.ApiKey = ''; if ($ProviderId -eq 'echo') { $p.BaseUrl = ''; $p.Model = '' } }
            else { $p.Enabled = $false; $p.ApiKey = '' }
        }
    }
    Write-TextFile (Join-Path $full 'settings.json') (($settings | ConvertTo-Json -Depth 12) + "`n")
    $nowMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
    $lib = @([ordered]@{
        Id = $GameId; ExePath = (Join-Path $gameDir 'Game.exe'); RootDir = $gameDir
        EngineId = 'mv'; EngineName = 'RPG Maker MV'; Title = $GameTitle; TitleTranslated = ''
        CoverPath = ''; AddedAt = $nowMs; LastLaunchAt = 0; Notes = 'ui-f25-apply isolated copy'; Favorite = $false; RunInJapanese = $false; TagIds = @()
    })
    Write-TextFile (Join-Path $full 'library.json') ((ConvertTo-Json -InputObject $lib -Depth 8) + "`n")
    Write-TextFile (Join-Path $full 'glossary.json') "[]`n"
    if ($null -ne $Segments) {
        $proj = [ordered]@{ GameId = $GameId; GameTitle = $GameTitle; EngineId = 'mv'; SourceLang = 'ja'; TargetLang = 'zh-CN'; ProviderId = $ProviderId; CreatedAt = $nowMs; UpdatedAt = $nowMs; Revision = 1; Segments = @($Segments) }
        Write-TextFile (Join-Path $full ('projects\' + $GameId + '.project.json')) ((ConvertTo-Json -InputObject $proj -Depth 12) + "`n")
    }
    return $full
}
function Start-App([string]$Tag, [string]$Dir, [string]$StartPage = '1') {
    if (-not (Test-Path -LiteralPath $script:Exe)) { throw "找不到被测 exe：$($script:Exe)" }
    Note "[$Tag] 启动 $($script:Exe)（GTBOX_DATA_DIR=$Dir；GTBOX_NEWFRONT_PAGE=$StartPage）"
    $env:GTBOX_DATA_DIR = $Dir; $env:GTBOX_NEWFRONT_PAGE = $StartPage
    $script:Proc = Start-Process -FilePath $script:Exe -WorkingDirectory $script:AppDir -PassThru
    Remove-Item Env:\GTBOX_DATA_DIR -ErrorAction SilentlyContinue; Remove-Item Env:\GTBOX_NEWFRONT_PAGE -ErrorAction SilentlyContinue
    $script:AppPid = [int]$script:Proc.Id
    $script:LaunchedPids += $script:AppPid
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
    if (-not $found) { throw "[$Tag] 主窗口未在 50 秒内出现" }
    [void][UiF25ApplyNative]::ShowWindow($script:MainHwnd, 9)
    [void][UiF25ApplyNative]::SetForegroundWindow($script:MainHwnd)
    Note "[$Tag] 主窗口就绪 pid=$($script:AppPid) hwnd=0x$($script:MainHwnd.ToInt64().ToString('X')) title=«$([string]$script:MainWin.Current.Name)»"
    $loaded = Wait-Until { $b = Find-DescByName $script:MainWin '写回游戏文件'; return ($null -ne $b) } 30 250
    Note "[$Tag] 主界面按钮就绪=$loaded"
    return $loaded
}
function Stop-AppForce([string]$Tag) {
    try {
        if ($script:Proc -and -not $script:Proc.HasExited) {
            Stop-Process -Id $script:AppPid -Force -ErrorAction SilentlyContinue
            Note "[$Tag] 测试清理：强制结束本次启动的 pid=$($script:AppPid)"
        }
    } catch { }
    $script:Proc = $null; $script:MainWin = $null; $script:MainHwnd = [IntPtr]::Zero
}
function Invoke-Uia($el) {
    if ($null -eq $el) { return $false }
    try { $el.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); return $true } catch { Note "UIA Invoke 异常：$($_.Exception.Message)"; return $false }
}
function Invoke-Toggle($el) {
    if ($null -eq $el) { return $false }
    try { $el.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle(); return $true } catch { Note "UIA Toggle 异常：$($_.Exception.Message)"; return $false }
}
function Get-ToggleState($el) {
    if ($null -eq $el) { return '' }
    try { return [string]$el.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState } catch { return '' }
}
function Get-ProjectSnapshot([string]$path) {
    $fi = Get-Item -LiteralPath $path
    $raw = [IO.File]::ReadAllText($path, [Text.Encoding]::UTF8)
    $j = $raw | ConvertFrom-Json
    $segs = @()
    foreach ($s in @($j.Segments)) {
        $segs += [ordered]@{ Id = [string]$s.Id; File = [string]$s.File; Locator = [string]$s.Locator; Original = [string]$s.Original; Translated = [string]$s.Translated; Kind = [string]$s.Kind; Speaker = [string]$s.Speaker; Excluded = [bool]$s.Excluded; Failed = [bool]$s.Failed; Error = [string]$s.Error }
    }
    return [ordered]@{
        path = $path; sha256 = (Get-Sha256 $path); length = $fi.Length
        mtimeUtc = $fi.LastWriteTimeUtc.ToString('o'); mtimeLocal = $fi.LastWriteTime.ToString('o')
        gameId = [string]$j.GameId; gameTitle = [string]$j.GameTitle; providerId = [string]$j.ProviderId
        createdAt = $j.CreatedAt; updatedAt = $j.UpdatedAt; revision = $j.Revision
        translations = (@($segs | ForEach-Object { $_.Translated }) -join '|')
        originals = (@($segs | ForEach-Object { $_.Original }) -join '|')
        failedFlags = (@($segs | ForEach-Object { [string]$_.Failed }) -join '|')
        segments = $segs
    }
}
function Compare-SegObjects($a, $b) {
    return ((ConvertTo-Json -InputObject @($a) -Depth 8 -Compress) -eq (ConvertTo-Json -InputObject @($b) -Depth 8 -Compress))
}
function Click-MouseElement($el) {
    $info = [ordered]@{ ok = $false; mode = 'mouse'; rect = $null; cursorX = 0; cursorY = 0; fgBefore = $false }
    if ($null -eq $el) { return $info }
    [void][UiF25ApplyNative]::SetForegroundWindow($script:MainHwnd)
    Start-Sleep -Milliseconds 180
    $info.fgBefore = ([UiF25ApplyNative]::GetForegroundWindow() -eq $script:MainHwnd)
    $r = Get-RectOf $el; $info.rect = $r
    if ($null -eq $r -or $r.w -le 0 -or $r.h -le 0) { return $info }
    $cx = [int]($r.x + $r.w / 2); $cy = [int]($r.y + $r.h / 2)
    $info.cursorX = $cx; $info.cursorY = $cy
    [void][UiF25ApplyNative]::SetCursorPos($cx, $cy)
    Start-Sleep -Milliseconds 140
    [UiF25ApplyNative]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 70
    [UiF25ApplyNative]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
    $info.ok = $true
    return $info
}
function Watch-UnexpectedDialogs([int]$DurationMs = 900) {
    $seen = @()
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $DurationMs) {
        foreach ($w in @(Get-AppTopWindows $script:AppPid $true)) {
            if ($w.Hwnd -eq $script:MainHwnd) { continue }
            $key = '0x' + $w.Hwnd.ToInt64().ToString('X')
            if (-not ($seen | Where-Object { $_.hwnd -eq $key })) { $seen += [ordered]@{ hwnd = $key; title = $w.Title; cls = $w.Class; atMs = $sw.ElapsedMilliseconds } }
        }
        Start-Sleep -Milliseconds 60
    }
    return $seen
}

$f25ExpectedInitial = '吃苹果|苹果派|香蕉|苹果汁'
$f25ExpectedApplied = '吃苹果|苹果派|香蕉|梨汁'
$ready = $false

try {
    Note "被测 exe：FileVersion=$($exeMeta0.VersionInfo.FileVersion) ProductVersion=$($exeMeta0.VersionInfo.ProductVersion) mtime=$($exeMeta0.LastWriteTime.ToString('o')) sha256=$($script:BeforeExeSha) dllSha256=$($script:BeforeDllSha)"
    Check 'F25A-ENV' '被测 Debug exe/dll 版本与 SHA256 已记录（1.87.10）' (([string]$exeMeta0.VersionInfo.FileVersion) -eq '1.87.10.0' -and $script:BeforeExeSha.Length -eq 64 -and $script:BeforeDllSha.Length -eq 64) ("FileVersion=$($exeMeta0.VersionInfo.FileVersion)；ProductVersion=$($exeMeta0.VersionInfo.ProductVersion)；mtime=$($exeMeta0.LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss'))；exeSha=$($script:BeforeExeSha)；dllSha=$($script:BeforeDllSha)")

    $f25Dir = Join-Path $script:AuditRoot 'data-f25'
    $nowMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
    $segs = @(
        [ordered]@{ Id = 'f25-1'; File = 'data/Map001.json'; Locator = '1:0'; Original = 'りんごを食べる'; Translated = '吃苹果'; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' },
        [ordered]@{ Id = 'f25-2'; File = 'data/Map001.json'; Locator = '1:1'; Original = 'アップルパイ'; Translated = '苹果派'; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' },
        [ordered]@{ Id = 'f25-3'; File = 'data/Map002.json'; Locator = '2:0'; Original = 'バナナ'; Translated = '香蕉'; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' },
        [ordered]@{ Id = 'f25-4'; File = 'data/Map002.json'; Locator = '2:1'; Original = 'みかん'; Translated = '苹果汁'; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $true; Error = '隔离测试：模拟失败条目' }
    )
    [void](Initialize-IsolatedData $f25Dir 'ui-f25-demo' 'F25 校对安全网隔离项目' 'echo' $segs)
    $projPath = Join-Path $f25Dir 'projects\ui-f25-demo.project.json'
    $snap0 = Get-ProjectSnapshot $projPath
    [void](Save-Ev '01-baseline-project.json' $snap0)
    Check 'F25A-00' '隔离项目初始磁盘状态：4 条译文=吃苹果|苹果派|香蕉|苹果汁；仅 f25-4 Failed=true；基线 SHA/mtime 已记录' ($snap0.translations -eq $f25ExpectedInitial -and $snap0.failedFlags -eq 'False|False|False|True' -and $snap0.segments[3].Error -eq '隔离测试：模拟失败条目') ("sha=$($snap0.sha256)；mtime=$($snap0.mtimeLocal)；UpdatedAt=$($snap0.updatedAt)；Revision=$($snap0.revision)；data=$f25Dir")

    $loaded = Start-App 'F25A' $f25Dir '1'
    Check 'F25A-01' '隔离项目启动并进入翻译中心（GTBOX_NEWFRONT_PAGE=1）' ([bool]$loaded) ("pid=$($script:AppPid)；hwnd=0x$($script:MainHwnd.ToInt64().ToString('X'))；data=$f25Dir")
    Start-Sleep -Milliseconds 1000
    $chipReady = Wait-Until {
        foreach ($b in @(Find-DescByType $script:MainWin 'Button')) { try { if ([string]$b.Current.Name -match '^全部\s*4$') { return $true } } catch { } }
        return $false
    } 12 200
    $allBtns0 = @(Get-ChildRows $script:MainWin 'Button')
    $texts0 = @(Get-ListTexts $script:MainWin | Where-Object { $_ -match '苹果|香蕉|苹果派|吃苹果|苹果汁|りんご|アップル|バナナ|みかん' } | Select-Object -Unique)
    [void](Save-Ev '02-initial-ui.json' ([ordered]@{ chipReady = $chipReady; buttons = $allBtns0; matchedTexts = $texts0 }))
    $okInit = $chipReady -and (($texts0 -join '|') -match 'りんごを食べる') -and (($texts0 -join '|') -match 'アップルパイ') -and (($texts0 -join '|') -match 'バナナ') -and (($texts0 -join '|') -match 'みかん') -and (($texts0 -join '|') -match '吃苹果') -and (($texts0 -join '|') -match '苹果派') -and (($texts0 -join '|') -match '香蕉') -and (($texts0 -join '|') -match '苹果汁')
    Check 'F25A-02' '翻译中心初始列表：全部 4 / 失败 1；4 条原文与译文可见（吃苹果/苹果派/香蕉/苹果汁）' $okInit ("chip=" + (($allBtns0 | Where-Object { $_.name -match '^(全部|待翻译|已翻译|失败)\s*\d+$' } | ForEach-Object { $_.name }) -join ' / ') + "；可见行文本=" + ($texts0 -join ' | '))

    # 1) 点“失败 1”筛选 chip
    $failBtn = Find-BtnByRegex $script:MainWin '^失败\s*1$'
    $invokedFail = Invoke-Uia $failBtn
    Start-Sleep -Milliseconds 550
    $textsFiltered = @(Get-ListTexts $script:MainWin | Where-Object { $_ -match '苹果|香蕉|苹果派|吃苹果|苹果汁|りんご|アップル|バナナ|みかん' } | Select-Object -Unique)
    [void](Save-Ev '03-filtered-ui.json' ([ordered]@{ clickedFail = $invokedFail; texts = $textsFiltered }))
    $onlyFailed = (($textsFiltered -join '|') -match 'みかん') -and (($textsFiltered -join '|') -match '苹果汁') -and (($textsFiltered -join '|') -notmatch 'りんご|アップルパイ|バナナ|吃苹果|苹果派|香蕉')
    Check 'F25A-03' '真实点击“失败 1”筛选 chip 后当前列表仅 1 条失败条目（みかん / 苹果汁），其余 3 条不在当前列表' ($invokedFail -and $onlyFailed) ("invoked=$invokedFail；筛选后可见行文本=" + ($textsFiltered -join ' | '))

    # 2) 展开查找替换面板，填查找/替换
    $toggleBtn = Find-DescByName $script:MainWin '展开查找替换面板'
    $invokedToggle = Invoke-Uia $toggleBtn
    $panelShown = Wait-Until {
        $n = 0
        foreach ($e in @(Find-DescByType $script:MainWin 'Edit')) { try { if ([string]$e.Current.Name -match '^(查找内容|替换为)$') { $n++ } } catch { } }
        return ($n -ge 2)
    } 5 120
    Start-Sleep -Milliseconds 350
    $findEdit = $null; $withEdit = $null; $scopeCb = $null
    foreach ($e in @(Find-DescByType $script:MainWin 'Edit')) { try { $nm = [string]$e.Current.Name; if ($nm -eq '查找内容') { $findEdit = $e }; if ($nm -eq '替换为') { $withEdit = $e } } catch { } }
    foreach ($cb in @(Find-DescByType $script:MainWin 'CheckBox')) { try { if ([string]$cb.Current.Name -match '^整个项目范围$') { $scopeCb = $cb; break } } catch { } }
    $setFind = $false; $setWith = $false; $findRead = ''; $withRead = ''
    try { $findEdit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('苹果'); $setFind = $true } catch { Note "设置查找内容异常：$($_.Exception.Message)" }
    try { $withEdit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('梨'); $setWith = $true } catch { Note "设置替换为异常：$($_.Exception.Message)" }
    Start-Sleep -Milliseconds 300
    try { $findRead = [string]$findEdit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { }
    try { $withRead = [string]$withEdit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { }
    Check 'F25A-04' '展开查找替换面板，真实 UIA 输入查找“苹果”/替换为“梨”并读回一致' ($invokedToggle -and $panelShown -and $setFind -and $setWith -and $findRead -eq '苹果' -and $withRead -eq '梨' -and $null -ne $scopeCb) ("invokedToggle=$invokedToggle；panelShown=$panelShown；查找内容=«$findRead»；替换为=«$withRead»")

    # 3) 取消勾选“整个项目范围”
    $scopeBefore = Get-ToggleState $scopeCb
    $toggleOffOk = $false
    if ($scopeBefore -eq 'On') { $toggleOffOk = Invoke-Toggle $scopeCb; Start-Sleep -Milliseconds 350 } elseif ($scopeBefore -eq 'Off') { $toggleOffOk = $true }
    $scopeAfter = Get-ToggleState $scopeCb
    $scopeInfo = Get-BtnInfo $scopeCb
    Check 'F25A-05' '取消勾选“整个项目范围”：ToggleState On → Off，CheckBox 仍可见可用' ($scopeBefore -eq 'On' -and $toggleOffOk -and $scopeAfter -eq 'Off' -and $scopeInfo.enabled -and (-not $scopeInfo.offscreen)) ("ToggleState前=$scopeBefore；ToggleState后=$scopeAfter；rect=$($scopeInfo.rect.x),$($scopeInfo.rect.y) $($scopeInfo.rect.w)x$($scopeInfo.rect.h)")

    # 4) 预览：应命中 1/扫描 1 + 子集警告
    $prevBtn = Find-BtnByRegex $script:MainWin '^预览查找替换$'
    $invokedPreview = Invoke-Uia $prevBtn
    $prevOkWait = Wait-Until {
        $t = Get-UiTexts $script:MainWin
        return (@($t | Where-Object { $_ -match '命中\s*\d+\s*处' -and $_ -match '扫描\s*\d+\s*条' }).Count -gt 0)
    } 5 120
    Start-Sleep -Milliseconds 350
    $textsP = @(Get-UiTexts $script:MainWin)
    $sumP = @($textsP | Where-Object { $_ -match '命中\s*\d+\s*处' -and $_ -match '扫描\s*\d+\s*条' } | Select-Object -First 1)
    $sumP = [string]($sumP | Select-Object -First 1)
    $warnP = @($textsP | Where-Object { $_ -match '当前范围仅|当前筛选范围|注意：' } | Select-Object -Unique)
    $entryP = @($textsP | Where-Object { $_ -match '→|苹果汁|梨汁' } | Select-Object -Unique)
    $shotP = Save-WindowShot 'f25-apply-02-preview-filtered' $script:MainHwnd
    [void](Save-Ev '04-preview-ui.json' ([ordered]@{ button = (Get-BtnInfo $prevBtn); summary = $sumP; warningTexts = $warnP; entryTexts = $entryP; allTexts = $textsP; screenshot = $shotP }))
    $okPrev = $invokedPreview -and $prevOkWait -and ($sumP -match '命中\s*1\s*处') -and ($sumP -match '可替换\s*1\s*处') -and ($sumP -match '涉及\s*1\s*条') -and ($sumP -match '扫描\s*1\s*条') -and ($sumP -match '注意：|当前范围仅') -and (($warnP -join '|') -match '筛选后的\s*1\s*条') -and (($entryP -join '|') -match '苹果汁\s*→\s*梨汁')
    Check 'F25A-06' '取消整个项目范围后真实点击“预览查找替换”：命中 1 处/可替换 1 处/涉及 1 条/扫描 1 条，并带“当前范围仅是界面筛选后的 1 条（项目共 4 条）”子集警告；明细仅 苹果汁→梨汁' $okPrev ("summary=«$sumP»；警告=«$($warnP -join ' / ')»；明细=«$($entryP -join ' / ')»")

    # 5) 预览不改磁盘
    $snapPV = Get-ProjectSnapshot $projPath
    [void](Save-Ev '05-after-preview-project.json' $snapPV)
    Check 'F25A-07' '仅预览不应用：磁盘项目 SHA256/mtime 与基线一致，译文仍为 吃苹果|苹果派|香蕉|苹果汁' ($snapPV.sha256 -eq $snap0.sha256 -and $snapPV.mtimeUtc -eq $snap0.mtimeUtc -and $snapPV.translations -eq $f25ExpectedInitial) ("sha预览=$($snapPV.sha256)（基线=$($snap0.sha256)）；mtime预览=$($snapPV.mtimeLocal)（基线=$($snap0.mtimeLocal)）；译文=«$($snapPV.translations)»")

    # 6) 真实鼠标点击“应用替换”
    $applyBtn = Find-BtnByRegex $script:MainWin '^应用替换$'
    $applyInfoBefore = Get-BtnInfo $applyBtn
    $extraApply = @()
    $clickApply = $null
    if ($applyInfoBefore) {
        $clickApply = Click-MouseElement $applyBtn
        $extraApply = @(Watch-UnexpectedDialogs 900)
    }
    $applyWaitOk = Wait-Until { (Get-ProjectSnapshot $projPath).translations -eq $f25ExpectedApplied } 12 120
    Start-Sleep -Milliseconds 650
    $snap1 = Get-ProjectSnapshot $projPath
    $shotApplied = Save-WindowShot 'f25-apply-03-applied' $script:MainHwnd
    $textsApply = @(Get-UiTexts $script:MainWin)
    $sumApply = @($textsApply | Where-Object { $_ -match '已保存到项目文件' } | Select-Object -Unique)
    $undoBtnA = Find-BtnByRegex $script:MainWin '^(撤销查找替换|撤销替换)$'
    $undoInfoAfterApply = Get-BtnInfo $undoBtnA
    [void](Save-Ev '06-after-apply-ui.json' ([ordered]@{ applyButton = $applyInfoBefore; mouseClick = $clickApply; extraWindowsSeen = $extraApply; undoButtonAfterApply = $undoInfoAfterApply; summaryTexts = $sumApply; allTexts = $textsApply; screenshot = $shotApplied }))
    [void](Save-Ev '07-after-apply-project.json' $snap1)
    $okApplyClick = ($null -ne $clickApply) -and $clickApply.ok -and $applyInfoBefore.enabled -and (-not $applyInfoBefore.offscreen) -and $applyWaitOk -and (($sumApply -join '|') -match '已保存到项目文件') -and (($sumApply -join '|') -match '可撤销') -and ($extraApply.Count -eq 0)
    Check 'F25A-08' '真实鼠标点击“应用替换”按钮（点击前 enabled/可见；源码确认命令直连无确认框）：900ms 内无确认弹窗，项目已保存摘要出现“已保存到项目文件/可撤销”，撤销按钮启用' $okApplyClick ("applyButton=$($applyInfoBefore.name) enabled=$($applyInfoBefore.enabled) offscreen=$($applyInfoBefore.offscreen) rect=$($applyInfoBefore.rect.x),$($applyInfoBefore.rect.y) $($applyInfoBefore.rect.w)x$($applyInfoBefore.rect.h)；mouseClick.ok=$($clickApply.ok) fgBefore=$($clickApply.fgBefore) cursor=$($clickApply.cursorX),$($clickApply.cursorY)；新增弹窗数=$($extraApply.Count)；等待磁盘译文变化=$applyWaitOk；保存摘要=«$($sumApply -join ' | ')»；撤销按钮enabled=$($undoInfoAfterApply.enabled)")

    $othersSameAfterApply = Compare-SegObjects @($snap1.segments[0], $snap1.segments[1], $snap1.segments[2]) @($snap0.segments[0], $snap0.segments[1], $snap0.segments[2])
    $f4 = $snap1.segments[3]; $f4Base = $snap0.segments[3]
    $f4OthersSame = ($f4.Id -eq $f4Base.Id -and $f4.File -eq $f4Base.File -and $f4.Locator -eq $f4Base.Locator -and $f4.Original -eq $f4Base.Original -and $f4.Kind -eq $f4Base.Kind -and $f4.Speaker -eq $f4Base.Speaker -and $f4.Excluded -eq $f4Base.Excluded -and $f4.Failed -eq $f4Base.Failed -and $f4.Error -eq $f4Base.Error)
    $okApplyDisk = ($snap1.translations -eq $f25ExpectedApplied) -and $othersSameAfterApply -and $f4OthersSame -and ($f4.Translated -eq '梨汁') -and ($snap1.sha256 -ne $snap0.sha256) -and ($snap1.mtimeUtc -ne $snap0.mtimeUtc)
    Check 'F25A-09' '应用后磁盘：仅失败条目 f25-4 译文 苹果汁→梨汁；其余 3 条（吃苹果/苹果派/香蕉）逐字段不变，f25-4 的原文/Failed/Error 等也不变；项目文件 SHA/mtime 已变化（已落盘）' $okApplyDisk ("译文=«$($snap1.translations)»；其余3条逐字段一致=$othersSameAfterApply；f25-4非译文字段一致=$f4OthersSame；SHA 前=$($snap0.sha256.Substring(0,12)) 后=$($snap1.sha256.Substring(0,12))；mtime 前=$($snap0.mtimeLocal) 后=$($snap1.mtimeLocal)；UpdatedAt 前=$($snap0.updatedAt) 后=$($snap1.updatedAt)；Revision 前=$($snap0.revision) 后=$($snap1.revision)；磁盘mtime等待后稳定=$((Get-ProjectSnapshot $projPath).sha256 -eq $snap1.sha256)")

    # 7) 切换“全部 4”核对内存/UI 中 4 条：仅失败条目变梨汁
    $allChipBtn = Find-BtnByRegex $script:MainWin '^全部\s*4$'
    $invokedAllA = Invoke-Uia $allChipBtn
    $allShownA = Wait-Until {
        $t = Get-ListTexts $script:MainWin
        return (($t -contains '梨汁') -and (($t -join '|') -match 'りんごを食べる') -and (($t -join '|') -match 'バナナ'))
    } 5 150
    Start-Sleep -Milliseconds 400
    $textsAllA = @(Get-ListTexts $script:MainWin | Where-Object { $_ -match '吃苹果|苹果派|香蕉|梨汁|苹果汁|りんご|アップルパイ|バナナ|みかん' -and $_ -notmatch '→' } | Select-Object -Unique)
    $shotAllA = Save-WindowShot 'f25-apply-04-applied-all-rows' $script:MainHwnd
    [void](Save-Ev '08-after-apply-all-rows-ui.json' ([ordered]@{ invokedAll = $invokedAllA; allShown = $allShownA; matchedTexts = $textsAllA; screenshot = $shotAllA }))
    $okUiApplied = $invokedAllA -and $allShownA -and (($textsAllA -join '|') -match '吃苹果') -and (($textsAllA -join '|') -match '苹果派') -and (($textsAllA -join '|') -match '香蕉') -and (($textsAllA -join '|') -match '梨汁') -and (($textsAllA -join '|') -notmatch '苹果汁')
    Check 'F25A-10' '应用后真实点击“全部 4”核对内存/UI 列表：仍为 4 条，译文=吃苹果/苹果派/香蕉/梨汁，不再出现苹果汁（仅失败条目变化）' $okUiApplied ("invokedAll=$invokedAllA；可见行文本=" + ($textsAllA -join ' | '))

    # 切回“失败 1”筛选（核对失败条目仍是 1 条）
    $failBtn2 = Find-BtnByRegex $script:MainWin '^失败\s*1$'
    $invokedFail2 = Invoke-Uia $failBtn2
    $failShown2 = Wait-Until { $t = Get-ListTexts $script:MainWin; return (($t -contains '梨汁') -and (($t -join '|') -match 'みかん') -and (($t -join '|') -notmatch 'りんご|アップルパイ|バナナ|吃苹果|苹果派|香蕉')) } 5 150
    Start-Sleep -Milliseconds 350
    $textsFail2 = @(Get-ListTexts $script:MainWin | Where-Object { $_ -match '吃苹果|苹果派|香蕉|梨汁|苹果汁|りんご|アップルパイ|バナナ|みかん' -and $_ -notmatch '→' } | Select-Object -Unique)
    [void](Save-Ev '09-after-apply-failed-filter-ui.json' ([ordered]@{ invokedFail = $invokedFail2; shown = $failShown2; matchedTexts = $textsFail2 }))
    Note ("切回失败筛选：shown=$failShown2；文本=" + ($textsFail2 -join ' | '))

    # 8) 真实鼠标点击“撤销替换”
    $undoBtn = Find-BtnByRegex $script:MainWin '^(撤销查找替换|撤销替换)$'
    $undoInfoBefore = Get-BtnInfo $undoBtn
    $snapPreUndo = Get-ProjectSnapshot $projPath
    $extraUndo = @(); $clickUndo = $null
    if ($undoInfoBefore) {
        $clickUndo = Click-MouseElement $undoBtn
        $extraUndo = @(Watch-UnexpectedDialogs 900)
    }
    $undoWaitOk = Wait-Until { (Get-ProjectSnapshot $projPath).translations -eq $f25ExpectedInitial } 12 120
    Start-Sleep -Milliseconds 650
    $snap2 = Get-ProjectSnapshot $projPath
    $shotUndone = Save-WindowShot 'f25-apply-05-undone' $script:MainHwnd
    $textsUndo = @(Get-UiTexts $script:MainWin)
    $sumUndo = @($textsUndo | Where-Object { $_ -match '已保存到项目文件' -or $_ -match '撤销' -and $_ -match '恢复' } | Select-Object -Unique)
    $undoBtnAfter = Find-BtnByRegex $script:MainWin '^(撤销查找替换|撤销替换)$'
    $undoInfoAfterUndo = Get-BtnInfo $undoBtnAfter
    [void](Save-Ev '10-after-undo-ui.json' ([ordered]@{ undoButtonBefore = $undoInfoBefore; mouseClick = $clickUndo; extraWindowsSeen = $extraUndo; undoButtonAfter = $undoInfoAfterUndo; summaryTexts = $sumUndo; allTexts = $textsUndo; screenshot = $shotUndone }))
    [void](Save-Ev '11-after-undo-project.json' $snap2)
    $okUndoClick = ($null -ne $clickUndo) -and $clickUndo.ok -and $undoInfoBefore.enabled -and (-not $undoInfoBefore.offscreen) -and $undoWaitOk -and (($sumUndo -join '|') -match '已保存到项目文件') -and ($extraUndo.Count -eq 0)
    Check 'F25A-11' '真实鼠标点击“撤销替换/撤销查找替换”按钮（点击前 enabled/可见）：900ms 内无确认弹窗，撤销结果摘要出现“已保存到项目文件”，磁盘译文在超时内回到初始值' $okUndoClick ("undoButton=$($undoInfoBefore.name) enabled=$($undoInfoBefore.enabled) offscreen=$($undoInfoBefore.offscreen) rect=$($undoInfoBefore.rect.x),$($undoInfoBefore.rect.y) $($undoInfoBefore.rect.w)x$($undoInfoBefore.rect.h)；mouseClick.ok=$($clickUndo.ok) fgBefore=$($clickUndo.fgBefore) cursor=$($clickUndo.cursorX),$($clickUndo.cursorY)；新增弹窗数=$($extraUndo.Count)；等待磁盘译文恢复=$undoWaitOk；摘要=«$($sumUndo -join ' | ')»")

    $allSegsRestored = Compare-SegObjects $snap2.segments $snap0.segments
    $okUndoDisk = ($snap2.translations -eq $f25ExpectedInitial) -and $allSegsRestored -and ($snap2.mtimeUtc -ne $snap1.mtimeUtc) -and ($snap2.sha256 -ne $snap1.sha256)
    Check 'F25A-12' '撤销后磁盘：4 条 Segment 逐字段恢复基线（吃苹果/苹果派/香蕉/苹果汁；原文/状态/错误均恢复）；项目文件 SHA/mtime 再次变化（撤销已落盘）；若项目级 UpdatedAt/Revision 元数据有变化则如实记录' $okUndoDisk ("译文=«$($snap2.translations)»；4条Segment逐字段等于基线=$allSegsRestored；SHA 应用后=$($snap1.sha256.Substring(0,12)) 撤销后=$($snap2.sha256.Substring(0,12)) 基线=$($snap0.sha256.Substring(0,12))；mtime 应用后=$($snap1.mtimeLocal) 撤销后=$($snap2.mtimeLocal) 基线=$($snap0.mtimeLocal)；UpdatedAt 基线=$($snap0.updatedAt) 应用后=$($snap1.updatedAt) 撤销后=$($snap2.updatedAt)；Revision 基线=$($snap0.revision) 应用后=$($snap1.revision) 撤销后=$($snap2.revision)；全文件字节与基线相同=$($snap2.sha256 -eq $snap0.sha256)")

    # 9) 撤销后 UI 内存核对：切“全部 4”
    $allChipBtn2 = Find-BtnByRegex $script:MainWin '^全部\s*4$'
    $invokedAllU = Invoke-Uia $allChipBtn2
    $allShownU = Wait-Until {
        $t = Get-ListTexts $script:MainWin
        return (($t -contains '苹果汁') -and (($t -join '|') -match '吃苹果') -and (($t -join '|') -match 'バナナ'))
    } 5 150
    Start-Sleep -Milliseconds 400
    $textsAllU = @(Get-ListTexts $script:MainWin | Where-Object { $_ -match '吃苹果|苹果派|香蕉|梨汁|苹果汁|りんご|アップルパイ|バナナ|みかん' -and $_ -notmatch '→' } | Select-Object -Unique)
    $shotAllU = Save-WindowShot 'f25-apply-06-undone-all-rows' $script:MainHwnd
    $okUiUndone = $invokedAllU -and $allShownU -and (($textsAllU -join '|') -match '吃苹果') -and (($textsAllU -join '|') -match '苹果派') -and (($textsAllU -join '|') -match '香蕉') -and (($textsAllU -join '|') -match '苹果汁') -and (($textsAllU -join '|') -notmatch '梨汁') -and ($null -ne $undoInfoAfterUndo) -and (-not $undoInfoAfterUndo.enabled)
    [void](Save-Ev '12-after-undo-all-rows-ui.json' ([ordered]@{ invokedAll = $invokedAllU; allShown = $allShownU; matchedTexts = $textsAllU; undoButtonAfter = $undoInfoAfterUndo; screenshot = $shotAllU }))
    Check 'F25A-13' '撤销后真实点击“全部 4”核对内存/UI 列表：4 条译文=吃苹果/苹果派/香蕉/苹果汁，不再出现梨汁；“撤销替换”按钮已置灰（无可撤销批次）' $okUiUndone ("invokedAll=$invokedAllU；可见行文本=" + ($textsAllU -join ' | ') + "；撤销按钮 enabled=$($undoInfoAfterUndo.enabled)")

    # 10) 进程存活、应用日志无 ERROR/未处理异常、正常关闭
    $procAlive = $false
    try { $script:Proc.Refresh(); $procAlive = -not $script:Proc.HasExited } catch { }
    $logs = @()
    foreach ($lf in @(Get-ChildItem -LiteralPath (Join-Path $f25Dir 'logs') -Filter 'gtbox-*.log' -ErrorAction SilentlyContinue | Sort-Object Name)) { $logs += [IO.File]::ReadAllLines($lf.FullName, [Text.Encoding]::UTF8) }
    $logBad = @($logs | Where-Object { $_ -match '\[ERROR\]|\[FATAL\]|未处理异常|Unhandled exception' })
    [void](Save-Ev '13-app-log.json' ([ordered]@{ logFileCount = @(Get-ChildItem -LiteralPath (Join-Path $f25Dir 'logs') -Filter 'gtbox-*.log' -ErrorAction SilentlyContinue).Count; lineCount = $logs.Count; badLines = $logBad }))
    $closeOk = $false
    try { $script:MainWin.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close(); $closeOk = Wait-Until { try { $script:Proc.Refresh(); return [bool]$script:Proc.HasExited } catch { return $true } } 8 120 } catch { Note "关闭主窗异常：$($_.Exception.Message)" }
    if (-not $closeOk) { Stop-AppForce 'F25A' }
    Check 'F25A-14' '应用/撤销全程后进程存活、应用日志无 ERROR/FATAL/未处理异常，最后正常关闭主窗退出' ($procAlive -and $logBad.Count -eq 0 -and $closeOk) ("应用/撤销后alive=$procAlive；日志行数=$($logs.Count)；异常行=$($logBad.Count)；正常关闭=$closeOk")
    $ready = $true
} catch {
    Note "F25A 异常：$($_.Exception.Message)`n$($_.ScriptStackTrace)"
    Check 'F25A-EXCEPTION' 'F25 应用/撤销真实 UI 流程未抛未处理异常' $false $_.Exception.Message
    Stop-AppForce 'F25A'
} finally {
    $exeNow = Get-Sha256 $script:Exe; $dllNow = Get-Sha256 (Join-Path $script:AppDir 'GTBox.dll')
    Check 'F25A-HASH' '运行前后被测 Debug exe/dll SHA256 一致（未重建、未被替换）' ($exeNow -eq $script:BeforeExeSha -and $dllNow -eq $script:BeforeDllSha) ("exe前=$($script:BeforeExeSha)；exe后=$exeNow；dll前=$($script:BeforeDllSha)；dll后=$dllNow")
    $leftover = @()
    foreach ($lp in @($script:LaunchedPids)) { $pp = Get-Process -Id $lp -ErrorAction SilentlyContinue; if ($pp) { $leftover += $pp } }
    Check 'F25A-CLEAN' '收尾后本测试启动的 GTBox pid 均无残留' ($leftover.Count -eq 0) ("本测试启动=$($script:LaunchedPids -join ',')；残留=$($leftover.Count)")
    Flush-Results
    $pass = @($script:Checks | Where-Object { $_.ok }).Count; $fail = @($script:Checks | Where-Object { -not $_.ok }).Count
    Note ("DONE checks: PASS=$pass FAIL=$fail evidence=$($script:EvidenceDir)")
    Write-Host ("SUMMARY PASS=$pass FAIL=$fail")
}
