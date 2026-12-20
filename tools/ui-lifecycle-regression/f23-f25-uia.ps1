#requires -Version 5.1
<#
GTBox 1.87.9 F-23 / F-25 真实 UI 专项（隔离环境；Windows PowerShell 5.1 -STA）
 F-23：本地假慢服务(3500ms) + 真实 Ctrl+Alt+Shift+F9 -> 浮窗加载中(retryEnabled=False) -> 真实关闭主窗
       （A: UIA WindowPattern.Close；B: PostMessage WM_CLOSE），测到进程退出耗时，检查日志/事件日志/弹窗/残留进程。
 F-25：GTBOX_NEWFRONT_PAGE=1 进入翻译中心；隔离项目 4 条；点“失败”筛选 chip 只剩 1 条；打开“查找替换…”；
       检查 CheckBox“整个项目范围”默认 On / Off / On；预览比较 全项目 vs 关闭后当前筛选范围 摘要差异。
只写审计根与 tools\ui-lifecycle-regression\runs\<Stamp>。
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = 'E:\Downloads\DeepSeek\GTBox',
    [string]$AuditRoot = 'E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-f23-f25',
    [string]$Stamp = 'f23-f25-1879-r1',
    [string]$SettingsTemplate = 'E:\Downloads\DeepSeek\gtbox-audit-20261218\queue-ui-selftest-iso\settings.json',
    [string]$ExePath = '',
    [int]$SlowPort = 59883,
    [int]$SlowDelayMs = 3500,
    [switch]$SkipF23,
    [switch]$SkipF25
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

if (-not ('UiF2325Native' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class UiF2325Native {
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
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);
    [DllImport("user32.dll")] public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
    public static IntPtr[] WindowsOf(int pid) {
        var list = new List<IntPtr>();
        EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == (uint)pid) list.Add(h); return true; }, IntPtr.Zero);
        return list.ToArray();
    }
    public static string TitleOf(IntPtr h) { var sb = new StringBuilder(512); GetWindowText(h, sb, sb.Capacity); return sb.ToString(); }
    public static string ClassOf(IntPtr h) { var sb = new StringBuilder(256); GetClassName(h, sb, sb.Capacity); return sb.ToString(); }
    public static string[] DumpVisibleTopWindows() {
        var rows = new List<string>();
        EnumWindows((h, l) => {
            if (!IsWindowVisible(h)) return true;
            uint pid; GetWindowThreadProcessId(h, out pid);
            var t = TitleOf(h);
            if (t.Length == 0) return true;
            rows.Add(pid + "|0x" + h.ToInt64().ToString("X") + "|" + ClassOf(h) + "|" + t);
            return true;
        }, IntPtr.Zero);
        return rows.ToArray();
    }
}
'@
}
[void][UiF2325Native]::SetProcessDPIAware()

$script:StartedAt = Get-Date
$script:RepoRoot = [IO.Path]::GetFullPath($RepoRoot).TrimEnd('\')
$script:AuditRoot = [IO.Path]::GetFullPath($AuditRoot).TrimEnd('\')
if (-not $script:AuditRoot.StartsWith('E:\Downloads\DeepSeek\gtbox-audit-', [StringComparison]::OrdinalIgnoreCase)) { throw "拒绝在非审计根下操作：$($script:AuditRoot)" }
$script:OutDir = Join-Path $script:AuditRoot 'out'
$script:EvidenceDir = Join-Path $script:RepoRoot ('tools\ui-lifecycle-regression\runs\' + $Stamp)
$script:Exe = if ($ExePath) { [IO.Path]::GetFullPath($ExePath) } else { Join-Path $script:RepoRoot 'src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe' }
$script:AppDir = Split-Path -Parent $script:Exe
$script:FakeDll = Join-Path $script:RepoRoot 'tools\ui-lifecycle-regression\fake-openai\bin\Debug\net10.0\FakeOpenAi.dll'
$script:Utf8 = New-Object System.Text.UTF8Encoding($false)
$script:Utf8Bom = New-Object System.Text.UTF8Encoding($true)
$script:Checks = New-Object System.Collections.ArrayList
$script:Timeline = New-Object System.Collections.ArrayList
$script:Proc = $null; $script:SlowProc = $null; $script:MainWin = $null; $script:MainHwnd = [IntPtr]::Zero; $script:AppPid = 0
$script:DataDirInUse = ''
$script:LaunchedPids = @()
foreach ($d in @($script:AuditRoot, $script:OutDir, $script:EvidenceDir)) { if (-not (Test-Path -LiteralPath $d)) { [void](New-Item -ItemType Directory -Path $d -Force) } }
$runLog = Join-Path $script:EvidenceDir 'run.log'
Set-Content -LiteralPath $runLog -Value ("# F23/F25 run " + $script:StartedAt.ToString('o')) -Encoding UTF8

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
function Flush-Results {
    $dllPath = Join-Path $script:AppDir 'GTBox.dll'
    $obj = [ordered]@{
        stamp = $Stamp; at = (Get-Date).ToString('o'); repo = $script:RepoRoot; exe = $script:Exe
        exeSha256 = (Get-Sha256 $script:Exe); dllSha256 = (Get-Sha256 $dllPath)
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
function Send-Hotkey([byte]$keyVk) {
    foreach ($m in @(0x11, 0x12, 0x10)) { [UiF2325Native]::keybd_event([byte]$m, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 30 }
    [UiF2325Native]::keybd_event($keyVk, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 40
    [UiF2325Native]::keybd_event($keyVk, 0, 2, [UIntPtr]::Zero); Start-Sleep -Milliseconds 25
    foreach ($m in @(0x10, 0x12, 0x11)) { [UiF2325Native]::keybd_event([byte]$m, 0, 2, [UIntPtr]::Zero); Start-Sleep -Milliseconds 25 }
}
function Set-TextToClipboard([string]$text) {
    for ($i = 0; $i -lt 15; $i++) { try { [System.Windows.Forms.Clipboard]::SetText($text); return $true } catch { Start-Sleep -Milliseconds 90 } }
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
function Get-AppTopWindows([int]$AppPid, [bool]$VisibleOnly = $true) {
    $list = @()
    foreach ($h in [UiF2325Native]::WindowsOf($AppPid)) {
        try {
            $vis = [bool][UiF2325Native]::IsWindowVisible($h)
            if ($VisibleOnly -and -not $vis) { continue }
            $el = [System.Windows.Automation.AutomationElement]::FromHandle($h)
            if ($null -eq $el) { continue }
            $r = New-Object UiF2325Native+RECT; [void][UiF2325Native]::GetWindowRect($h, [ref]$r)
            $list += [pscustomobject]@{ Hwnd = $h; Element = $el; Title = [UiF2325Native]::TitleOf($h); Class = [UiF2325Native]::ClassOf($h); Rect = $r; Visible = $vis }
        } catch { }
    }
    return $list
}
function Get-ElementText($el) {
    if ($null -eq $el) { return '' }
    try { $tp = $el.GetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern); $t = $tp.GetText(-1); if ($null -ne $t -and ([string]$t).Trim().Length -gt 0) { return ([string]$t).Trim() } } catch { }
    try { return ([string]$el.Current.Name).Trim() } catch { return '' }
}
function Save-WindowShot([string]$Label, $Hwnd) {
    try {
        $r = New-Object UiF2325Native+RECT
        if (-not [UiF2325Native]::GetWindowRect($Hwnd, [ref]$r)) { return $null }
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
function Initialize-IsolatedData([string]$Dir, [string]$GameId, [string]$GameTitle, [string]$ProviderId, [string]$BaseUrl = '', [string]$Model = '', $Segments = $null) {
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
            if ($p.Id -eq $ProviderId) { $p.Enabled = $true; $p.ApiKey = $(if ($BaseUrl) { 'sk-local-fake-not-a-secret' } else { '' }); if ($BaseUrl) { $p.BaseUrl = $BaseUrl }; if ($Model) { $p.Model = $Model }; if ($ProviderId -eq 'echo') { $p.BaseUrl = ''; $p.Model = '' } }
            else { $p.Enabled = $false; $p.ApiKey = '' }
        }
    }
    Write-TextFile (Join-Path $full 'settings.json') (($settings | ConvertTo-Json -Depth 12) + "`n")
    $nowMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
    $lib = @([ordered]@{
        Id = $GameId; ExePath = (Join-Path $gameDir 'Game.exe'); RootDir = $gameDir
        EngineId = 'mv'; EngineName = 'RPG Maker MV'; Title = $GameTitle; TitleTranslated = ''
        CoverPath = ''; AddedAt = $nowMs; LastLaunchAt = 0; Notes = 'ui-f23-f25 isolated copy'; Favorite = $false; RunInJapanese = $false; TagIds = @()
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
    $script:DataDirInUse = $Dir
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
    [void][UiF2325Native]::ShowWindow($script:MainHwnd, 9)
    [void][UiF2325Native]::SetForegroundWindow($script:MainHwnd)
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
function Get-LogLines([string]$Dir) {
    $rows = @()
    $ld = Join-Path $Dir 'logs'
    if (Test-Path -LiteralPath $ld) {
        foreach ($f in @(Get-ChildItem -LiteralPath $ld -Filter 'gtbox-*.log' -ErrorAction SilentlyContinue | Sort-Object Name)) {
            try { foreach ($ln in @(Get-Content -LiteralPath $f.FullName -Encoding UTF8 -ErrorAction SilentlyContinue)) { $rows += [string]$ln } } catch { }
        }
    }
    return $rows
}
function Get-FakeRows([string]$LogPath) {
    $rows = @()
    if (Test-Path -LiteralPath $LogPath) {
        try { foreach ($ln in @(Get-Content -LiteralPath $LogPath -Encoding UTF8 -ErrorAction SilentlyContinue)) { if ($ln -and $ln.Trim().Length -gt 0) { try { $rows += ($ln | ConvertFrom-Json) } catch { } } } } catch { }
    }
    return $rows
}
function Get-EventEvidence([datetime]$From, [datetime]$To) {
    $out = @()
    try {
        $evs = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = $From; EndTime = $To } -ErrorAction SilentlyContinue)
        foreach ($e in $evs) {
            $msg = ''
            try { $msg = [string]$e.Message } catch { }
            if (($e.ProviderName -match '\.NET Runtime|Application Error|Windows Error Reporting|Application Hang') -or ($msg -match 'GTBox')) {
                $out += [ordered]@{ time = $e.TimeCreated.ToString('o'); provider = $e.ProviderName; id = $e.Id; level = $e.LevelDisplayName; message = ($msg.Substring(0, [Math]::Min(700, $msg.Length))) }
            }
        }
    } catch { $out += [ordered]@{ error = $_.Exception.Message } }
    return $out
}

# ============================ F-23 ============================
function Run-F23Trial([string]$Method, [string]$Tag, [string]$SlowLog) {
    $res = [ordered]@{ trial = $Tag; method = $Method; at = (Get-Date).ToString('o') }
    $dataDir = Join-Path $script:AuditRoot ('data-f23-' + $Tag)
    [void](Initialize-IsolatedData $dataDir 'ui-life-demo' 'F23 慢在途关闭隔离测试' 'openai' ("http://127.0.0.1:$SlowPort/v1") 'fake-slow-model')
    $logBefore = (Get-FakeRows $SlowLog).Count
    $loaded = Start-App ("F23-$Tag") $dataDir '1'
    $res.mainLoaded = [bool]$loaded
    Check ("F23-$Tag-01") "[$Tag] 隔离会话启动成功（本地假慢 openai 127.0.0.1:$SlowPort，delay=${SlowDelayMs}ms）" ([bool]$loaded) ("pid=$($script:AppPid)；data=$dataDir")
    Start-Sleep -Milliseconds 900
    $text = "F23 slow inflight close $Tag 4321"
    $clipOk = Set-TextToClipboard $text
    $res.clipboardSet = [bool]$clipOk
    $reqBefore = @(Get-FakeRows $SlowLog | Where-Object { $_.type -eq 'request' }).Count
    Send-Hotkey ([byte]0x78)
    # 等待浮窗加载中：retryEnabled=False
    $loadState = $null; $loadWin = $null
    $seenLoading = Wait-Until {
        foreach ($w in @(Get-AppTopWindows $script:AppPid $true)) {
            if ($w.Hwnd -eq $script:MainHwnd) { continue }
            $src = Find-DescByAid $w.Element 'SourceBox'; if ($null -eq $src) { continue }
            $retry = Find-DescByAid $w.Element 'RetryButton'; if ($null -eq $retry) { continue }
            $en = [bool]$retry.Current.IsEnabled
            if (-not $en) {
                $tgt = Find-DescByAid $w.Element 'TargetBox'; $srcV = ''; $tgtV = ''
                try { $srcV = [string]$src.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { }
                try { $tgtV = [string]$tgt.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { }
                $script:F23LoadWin = $w
                $script:F23LoadState = [ordered]@{ hwnd = ('0x' + $w.Hwnd.ToInt64().ToString('X')); title = $w.Title; cls = $w.Class; retryEnabled = $en; source = $srcV; target = $tgtV; rect = (Get-RectOf $src) }
                return $true
            }
        }
        return $false
    } 4 35
    $loadWin = $script:F23LoadWin; $loadState = $script:F23LoadState
    $res.loadingSeen = [bool]$seenLoading; $res.loadingState = $loadState
    if ($seenLoading) { $res.loadingShot = Save-WindowShot ("F23-$Tag-loading-overlay") $loadWin.Hwnd }
    $shotMain = Save-WindowShot ("F23-$Tag-main-before-close") $script:MainHwnd
    Check ("F23-$Tag-02") "[$Tag] 真实 F9 慢请求在途：浮窗已显示加载态且 RetryButton 禁用（retryEnabled=False），译文未返回" ($seenLoading -and $null -ne $loadState -and $loadState.retryEnabled -eq $false -and [string]::IsNullOrEmpty($loadState.target)) ("loadingSeen=$seenLoading；overlay=$($loadState.hwnd)；source=«$($loadState.source)»；target=«$($loadState.target)»；retryEnabled=$($loadState.retryEnabled)")
    # 确认假服务已收到请求且尚未响应
    $fakeAtClose = @(Get-FakeRows $SlowLog)
    $reqRow = $fakeAtClose | Where-Object { $_.type -eq 'request' -and $_.seq -gt $reqBefore } | Select-Object -First 1
    $respBeforeClose = @($fakeAtClose | Where-Object { $_.type -eq 'response' -and $null -ne $reqRow -and $_.seq -eq $reqRow.seq }).Count
    $res.fakeRequestSeq = if ($reqRow) { $reqRow.seq } else { $null }
    $res.fakeRequestTexts = if ($reqRow) { @($reqRow.texts) } else { @() }
    $res.responseBeforeClose = $respBeforeClose
    Check ("F23-$Tag-03") "[$Tag] 关闭前确认慢服务真实在途：假服务已记录请求且尚未写回响应（3500ms 延迟内）" ($null -ne $reqRow -and $respBeforeClose -eq 0) ("seq=$($res.fakeRequestSeq)；请求文本=«$($res.fakeRequestTexts -join '|')»；responseBeforeClose=$respBeforeClose")

    # 记录关闭前窗口列表
    $beforeWindows = @(Get-AppTopWindows $script:AppPid $false | ForEach-Object { [ordered]@{ hwnd = ('0x' + $_.Hwnd.ToInt64().ToString('X')); title = $_.Title; cls = $_.Class; visible = $_.Visible } })
    $res.windowsBeforeClose = $beforeWindows
    $topBefore = @([UiF2325Native]::DumpVisibleTopWindows())
    $closeAt = Get-Date
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $closeError = ''
    if ($Method -eq 'WindowPattern.Close') {
        try {
            $wp = $script:MainWin.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern)
            $wp.Close()
        } catch { $closeError = $_.Exception.Message }
    } elseif ($Method -eq 'WM_CLOSE') {
        $ok = [UiF2325Native]::PostMessage($script:MainHwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
        if (-not $ok) { $closeError = 'PostMessage(WM_CLOSE) returned false' }
    }
    $dispatchMs = $sw.ElapsedMilliseconds
    $res.closeMethod = $Method; $res.closeDispatchError = $closeError; $res.closeDispatchMs = $dispatchMs
    $seenAfter = @{}; $mainGoneMs = $null; $exitMs = $null; $extraWindows = @()
    $baseHwnds = @{}; foreach ($r in $beforeWindows) { $baseHwnds[$r.hwnd] = $true }
    $deadline = [Diagnostics.Stopwatch]::StartNew()
    while ($deadline.ElapsedMilliseconds -lt 12000) {
        $procGone = $false
        try { $script:Proc.Refresh(); $procGone = [bool]$script:Proc.HasExited } catch { $procGone = $true }
        if ($null -eq $mainGoneMs -and (-not [UiF2325Native]::IsWindow($script:MainHwnd))) { $mainGoneMs = $sw.ElapsedMilliseconds }
        if ($procGone) { $exitMs = $sw.ElapsedMilliseconds; break }
        if ($deadline.ElapsedMilliseconds -gt 30) {
            try {
                foreach ($w in @(Get-AppTopWindows $script:AppPid $true)) {
                    $hk = '0x' + $w.Hwnd.ToInt64().ToString('X')
                    if (-not $baseHwnds.ContainsKey($hk) -and -not $seenAfter.ContainsKey($hk)) {
                        $seenAfter[$hk] = $true
                        $extraWindows += [ordered]@{ hwnd = $hk; title = $w.Title; cls = $w.Class; elapsedMs = $sw.ElapsedMilliseconds }
                    }
                }
            } catch { }
        }
        Start-Sleep -Milliseconds 20
    }
    $sw.Stop()
    $deadline.Stop()
    $res.mainWindowGoneMs = $mainGoneMs; $res.processExitMs = $exitMs; $res.newVisibleWindowsAfterClose = $extraWindows
    $exited = $false; $exitCode = $null
    try { $script:Proc.Refresh(); $exited = [bool]$script:Proc.HasExited; if ($exited) { $exitCode = $script:Proc.ExitCode } } catch { $exited = $true }
    $res.processExited = $exited; $res.exitCode = $exitCode; $res.closeAt = $closeAt.ToString('o')
    if (-not $exited) {
        # 超时后采样一次并强制清理，避免遗留进程
        $res.stillAliveWindows = @(Get-AppTopWindows $script:AppPid $true | ForEach-Object { [ordered]@{ hwnd = ('0x' + $_.Hwnd.ToInt64().ToString('X')); title = $_.Title; cls = $_.Class } })
        Stop-AppForce ("F23-$Tag")
    } else {
        $script:Proc = $null; $script:MainWin = $null; $script:MainHwnd = [IntPtr]::Zero
    }
    Check ("F23-$Tag-04") "[$Tag] 真实关闭主窗（$Method）后进程在 3 秒内完全退出（预期 ≤2s gate + 清理；不卡死）" ([bool]$exited -and $null -ne $exitMs -and $exitMs -lt 3000) ("dispatchMs=$dispatchMs；mainWindowGoneMs=$mainGoneMs；processExitMs=$exitMs；exitCode=$exitCode；closeError=«$closeError»")
    $immediateAlive = [bool](Get-Process -Id $script:AppPid -ErrorAction SilentlyContinue)
    $gonePoll = Wait-Until { return (-not [bool](Get-Process -Id $script:AppPid -ErrorAction SilentlyContinue)) } 2 30
    $res.pidListedImmediatelyAfterExit = $immediateAlive; $res.pidGoneAfterPoll = [bool]$gonePoll
    $ok05 = (-not [bool](Get-Process -Id $script:AppPid -ErrorAction SilentlyContinue))
    Check ("F23-$Tag-05") "[$Tag] 关闭后无残留 GTBox 进程（按 pid；退出瞬间快照到 Wait ≤2s 复核）" $ok05 ("pid=$($script:AppPid)；立刻采样仍在=$immediateAlive；≤2s 内消失=$gonePoll")
    Check ("F23-$Tag-06") "[$Tag] 关闭过程中未出现新的可见窗口（无异常/错误对话框）" ($extraWindows.Count -eq 0) ("newWindows=$($extraWindows.Count)" + $(if ($extraWindows.Count -gt 0) { '：' + (($extraWindows | ForEach-Object { $_.title + '/' + $_.cls }) -join '; ') } else { '' }))
    # 等慢服务把在途请求的延迟跑完并记录 response/error（证明它确实在途且超过 3500ms）
    $reqArrival = if ($reqRow -and $reqRow.at) { [datetime]::Parse($reqRow.at).ToLocalTime() } else { $closeAt }
    $waitMs = [int](($reqArrival.AddMilliseconds($SlowDelayMs + 700) - (Get-Date)).TotalMilliseconds)
    if ($waitMs -gt 0) { Start-Sleep -Milliseconds ([Math]::Min($waitMs, 5000)) }
    $fakeAfter = @(Get-FakeRows $SlowLog)
    $rowsForSeq = @($fakeAfter | Where-Object { $null -ne $reqRow -and $_.seq -eq $reqRow.seq })
    $res.fakeRowsForSeq = $rowsForSeq
    $respRow = $rowsForSeq | Where-Object { $_.type -eq 'response' -or $_.type -eq 'error' } | Select-Object -First 1
    $serverElapsed = $null
    if ($null -ne $reqRow -and $null -ne $respRow) { try { $serverElapsed = [int](([datetime]::Parse([string]$respRow.at) - [datetime]::Parse([string]$reqRow.at)).TotalMilliseconds) } catch { } }
    $res.serverElapsedMs = $serverElapsed
    Check ("F23-$Tag-07") "[$Tag] 关闭时请求确实仍在 3500ms 延迟中（关闭时刻早于服务端完成），服务端最终完成/断开该请求耗时≈延迟值" ($null -ne $reqRow -and $respBeforeClose -eq 0 -and $null -ne $respRow -and $null -ne $serverElapsed -and $serverElapsed -ge ($SlowDelayMs - 150)) ("closeAt=$($closeAt.ToString('HH:mm:ss.fff'))；服务端收到请求 at=$($reqRow.at)；最终行类型=$(if($respRow){$respRow.type}else{''})；服务端耗时≈${serverElapsed}ms；行=$($rowsForSeq | ConvertTo-Json -Compress -Depth 5)")
    # 应用日志
    $logAll = @(Get-LogLines $dataDir)
    $closeRelated = @($logAll | Where-Object { $_ -match '关闭前|超时|detach|取消翻译|已取消|剪贴板.*关闭|OnClosing|was canceled|失败（Unknown' })
    $errLines = @($logAll | Where-Object { $_ -match '\bERROR\b|未处理异常|Unhandled|Fatal' })
    $res.appLogLines = $logAll; $res.closeRelatedLines = $closeRelated; $res.errorLines = $errLines
    $hasSafeDetach = @($closeRelated | Where-Object { $_ -match '超时（2000ms）|安全 detach' }).Count -gt 0
    $ok08 = ($errLines.Count -eq 0) -and ($logAll.Count -gt 0)
    $detail08 = "日志行数=$($logAll.Count)；关闭相关=$($closeRelated.Count) 行；ERROR=$($errLines.Count)；安全detach警告=$hasSafeDetach；相关行：" + (($closeRelated | Select-Object -Last 4) -join ' || ')
    Check ("F23-$Tag-08") "[$Tag] 应用日志无 ERROR/未处理异常；取消及时释放（可选 WARN: was canceled / 重试失败）或 2s 超时后安全 detach WARN" $ok08 $detail08
    # 事件日志
    $evs = @(Get-EventEvidence $closeAt.AddSeconds(-2) (Get-Date).AddSeconds(1))
    $res.appEvents = $evs
    $crashEvs = @($evs | Where-Object { ($_.provider -match '\.NET Runtime|Application Error|Windows Error Reporting|Application Hang') -and ($_.message -match 'GTBox') })
    Check ("F23-$Tag-09") "[$Tag] 关闭时段 Windows 应用程序事件日志无 GTBox 崩溃/未处理异常/.NET Runtime 错误" ($crashEvs.Count -eq 0) ("eventsInWindow=$($evs.Count)；crashLike=$($crashEvs.Count)")
    # 全局检查是否残留 GTBox 标题窗口
    $globalNow = @([UiF2325Native]::DumpVisibleTopWindows() | Where-Object { $_ -match '\|GTBox' -and $_ -notmatch [regex]::Escape("|") })
    $res.globalVisibleAfter = $globalNow
    Save-Ev ("f23-$Tag-evidence.json") $res
    return $res
}

if (-not $SkipF23) {
    $slowLog = Join-Path $script:OutDir 'fake-openai-slow-f23.log'
    $slowReady = Join-Path $script:OutDir 'fake-openai-ready-f23.txt'
    foreach ($f in @($slowLog, $slowReady)) { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force } }
    if (-not (Test-Path -LiteralPath $script:FakeDll)) { throw "缺少假慢服务编译产物：$($script:FakeDll)" }
    $script:SlowProc = Start-Process -FilePath 'dotnet' -ArgumentList @($script:FakeDll, '--port', "$SlowPort", '--delay', "$SlowDelayMs", '--log', $slowLog, '--ready', $slowReady) -PassThru -WindowStyle Hidden
    $okReady = Wait-Until { return (Test-Path -LiteralPath $slowReady) } 12 150
    Note "假慢服务 ready=$okReady port=$SlowPort delay=${SlowDelayMs}ms pid=$($script:SlowProc.Id) log=$slowLog"
    if ($okReady) {
        try {
            $r1 = Run-F23Trial 'WindowPattern.Close' 'A-UIA' $slowLog
            Start-Sleep -Milliseconds 400
            $r2 = Run-F23Trial 'WM_CLOSE' 'B-WMCLOSE' $slowLog
            $all = @($r1, $r2)
            $maxExit = ($all | ForEach-Object { if ($null -ne $_.processExitMs) { [int]$_.processExitMs } else { 99999 } } | Measure-Object -Maximum).Maximum
            Check 'F23-SUMMARY' 'F23 汇总：UIA WindowPattern.Close 与原生 PostMessage WM_CLOSE 两种真实主窗关闭在慢 F9 在途时均有界退出且无异常/崩溃弹窗' (($all | Where-Object { $_.processExited -and $null -ne $_.processExitMs -and $_.processExitMs -lt 3000 -and $_.newVisibleWindowsAfterClose.Count -eq 0 }).Count -eq 2) ("exitMs: UIA=$($r1.processExitMs)；WM_CLOSE=$($r2.processExitMs)；max=${maxExit}ms；慢延迟=${SlowDelayMs}ms")
        } catch { Note "F23 异常：$($_.Exception.Message)`n$($_.ScriptStackTrace)"; Check 'F23-EXCEPTION' 'F23 执行未抛异常' $false $_.Exception.Message; Stop-AppForce 'F23' }
    } else { Check 'F23-00' '本地假慢服务启动就绪' $false 'ready 文件未出现' }
    try { if ($script:SlowProc -and -not $script:SlowProc.HasExited) { Stop-Process -Id $script:SlowProc.Id -Force -ErrorAction SilentlyContinue; Note "假慢服务已停止 pid=$($script:SlowProc.Id)" } } catch { }
}

# ============================ F-25 ============================
function Get-ChildRows($Root, [string]$ControlTypeName) {
    $rows = @()
    foreach ($e in @(Find-DescByType $Root $ControlTypeName)) {
        try { $rows += [ordered]@{ name = [string]$e.Current.Name; aid = [string]$e.Current.AutomationId; help = [string]$e.Current.HelpText; enabled = [bool]$e.Current.IsEnabled; offscreen = [bool]$e.Current.IsOffscreen; rect = (Get-RectOf $e) } } catch { }
    }
    return $rows
}
if (-not $SkipF25) {
    $f25Dir = Join-Path $script:AuditRoot 'data-f25'
    $nowMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
    $segs = @(
        [ordered]@{ Id = 'f25-1'; File = 'data/Map001.json'; Locator = '1:0'; Original = 'りんごを食べる'; Translated = '吃苹果'; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' },
        [ordered]@{ Id = 'f25-2'; File = 'data/Map001.json'; Locator = '1:1'; Original = 'アップルパイ'; Translated = '苹果派'; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' },
        [ordered]@{ Id = 'f25-3'; File = 'data/Map002.json'; Locator = '2:0'; Original = 'バナナ'; Translated = '香蕉'; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $false; Error = '' },
        [ordered]@{ Id = 'f25-4'; File = 'data/Map002.json'; Locator = '2:1'; Original = 'みかん'; Translated = '苹果汁'; Kind = 'message'; Speaker = ''; Excluded = $false; Failed = $true; Error = '隔离测试：模拟失败条目' }
    )
    [void](Initialize-IsolatedData $f25Dir 'ui-f25-demo' 'F25 校对安全网隔离项目' 'echo' '' '' $segs)
    try {
        $loaded25 = Start-App 'F25' $f25Dir '1'
        Check 'F25-01' '隔离项目启动并进入翻译中心（GTBOX_NEWFRONT_PAGE=1；PageIndex=1）' ([bool]$loaded25) ("pid=$($script:AppPid)；data=$f25Dir；project=projects\ui-f25-demo.project.json")
        Start-Sleep -Milliseconds 1200
        # 等行渲染：按钮 chip 文本变为带计数
        $chipReady = Wait-Until {
            $btns = Find-DescByType $script:MainWin 'Button'
            foreach ($b in $btns) { try { if ([string]$b.Current.Name -match '^全部\s*4') { return $true } } catch { } }
            return $false
        } 12 200
        $allBtns = @(Get-ChildRows $script:MainWin 'Button')
        $textsBefore = @(Get-ChildRows $script:MainWin 'Text' | ForEach-Object { $_.name } | Where-Object { $_ -match '苹果|香蕉|苹果派|吃苹果|苹果汁|りんご|アップル|バナナ|みかん' } | Select-Object -Unique)
        Save-Ev 'f25-buttons-initial.json' $allBtns
        $ok02 = $chipReady -and (($allBtns | Where-Object { $_.name -match '^失败\s*1' }).Count -ge 1) -and (($textsBefore -join '|') -match 'りんごを食べる') -and (($textsBefore -join '|') -match 'アップルパイ') -and (($textsBefore -join '|') -match 'バナナ') -and (($textsBefore -join '|') -match 'みかん')
        Check 'F25-02' '翻译中心加载隔离项目：筛选 chip 显示 全部 4、失败 1，列表可见 4 条的原文（りんごを食べる/アップルパイ/バナナ/みかん）' $ok02 ("chipReady=$chipReady；chip=" + (($allBtns | Where-Object { $_.name -match '^(全部|待翻译|已翻译|失败)\s*\d+$' } | ForEach-Object { $_.name }) -join ' / ') + "；可见行文本=" + ($textsBefore -join ' | '))
        # 点击“失败”筛选 chip
        $failBtn = $null
        foreach ($b in (Find-DescByType $script:MainWin 'Button')) { try { if ([string]$b.Current.Name -match '^失败\s*1$') { $failBtn = $b; break } } catch { } }
        $invokedFail = $false
        if ($failBtn) { try { $ip = $failBtn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern); $ip.Invoke(); $invokedFail = $true } catch { Note "点击失败 chip 异常：$($_.Exception.Message)" } }
        Start-Sleep -Milliseconds 500
        $textsFiltered = @(Get-ChildRows $script:MainWin 'Text' | ForEach-Object { $_.name } | Where-Object { $_ -match '苹果|香蕉|苹果派|吃苹果|苹果汁|りんご|アップル|バナナ|みかん' } | Select-Object -Unique)
        $rowsFiltered = @(Find-DescByType $script:MainWin 'List' | ForEach-Object { try { [string]$_.Current.Name } catch { '' } })
        Save-Ev 'f25-filtered-rows.json' ([ordered]@{ clickedFail=$invokedFail; texts=$textsFiltered; listItems=$rowsFiltered })
        $onlyFailed = (($textsFiltered -join '|') -match 'みかん') -and (($textsFiltered -join '|') -notmatch 'りんご|アップルパイ|バナナ')
        $ok03 = $invokedFail -and $onlyFailed
        Check 'F25-03' '真实点击翻译中心“失败”筛选 chip 后，当前列表仅显示失败条目 1 条（原文 みかん/译文 苹果汁），已译的 りんごを食べる、アップルパイ、バナナ 不在当前列表中' $ok03 ("invoked=$invokedFail；筛选后可见行文本=" + ($textsFiltered -join ' | '))
        # 打开查找替换面板
        $toggleBtn = Find-DescByName $script:MainWin '展开查找替换面板'
        $invokedToggle = $false
        if ($toggleBtn) { try { $toggleBtn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); $invokedToggle = $true } catch { Note "展开安全网异常：$($_.Exception.Message)" } }
        $panel = $script:MainWin
        $shot25a = Save-WindowShot 'f25-panel-opened' $script:MainHwnd
        # WPF Border(ProofreadPanel) 本身不是 UIA 控件，但其子控件（CheckBox/Edit/Button）直接出现在主窗 UIA 树中；面板展开后定位子控件。
        $panelVisible = Wait-Until { $null -ne (Find-DescByName $script:MainWin '整个项目范围') } 3 100
        function Get-F25CheckBoxes($root) {
            $rows = @()
            foreach ($cb in @(Find-DescByType $root 'CheckBox')) {
                $nm = ''; try { $nm = [string]$cb.Current.Name } catch { }
                if ($nm -notmatch '^(区分大小写|全词|正则|保护控制码/占位符|整个项目范围)$') { continue }
                $ts = ''
                try { $tp = $cb.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern); $ts = [string]$tp.Current.ToggleState } catch { }
                $rows += [ordered]@{ name = $nm; aid = [string]$cb.Current.AutomationId; help = [string]$cb.Current.HelpText; enabled = [bool]$cb.Current.IsEnabled; offscreen = [bool]$cb.Current.IsOffscreen; toggleState = $ts; rect = (Get-RectOf $cb) }
            }
            return $rows
        }
        $cbsBefore = @(Get-F25CheckBoxes $panel)
        Save-Ev 'f25-checkboxes-default.json' $cbsBefore
        $scopeCb = $null
        foreach ($cb in @(Find-DescByType $panel 'CheckBox')) { try { if ([string]$cb.Current.Name -match '整个项目范围') { $scopeCb = $cb; break } } catch { } }
        $scopeRowBefore = $cbsBefore | Where-Object { $_.name -match '整个项目范围' } | Select-Object -First 1
        $ok04 = $invokedToggle -and $panelVisible -and ($null -ne $scopeCb) -and ($null -ne $scopeRowBefore) -and ($scopeRowBefore.toggleState -eq 'On') -and $scopeRowBefore.enabled -and (-not $scopeRowBefore.offscreen)
        $detail04 = "invokedToggle=$invokedToggle；panelVisible=$panelVisible；CheckBox.Name=«$($scopeRowBefore.name)»；AutomationId=«$($scopeRowBefore.aid)»；ToggleState=$($scopeRowBefore.toggleState)；enabled=$($scopeRowBefore.enabled)；offscreen=$($scopeRowBefore.offscreen)；rect=$($scopeRowBefore.rect.x),$($scopeRowBefore.rect.y) $($scopeRowBefore.rect.w)x$($scopeRowBefore.rect.h)；面板内 CheckBox：" + (($cbsBefore | ForEach-Object { $_.name + '=' + $_.toggleState }) -join ' / ')
        Check 'F25-04' '打开“查找替换…”校对安全网面板，定位到可见 CheckBox“整个项目范围”，默认 ToggleState=On（勾选）' $ok04 $detail04
        # 填写查找/替换
        $findEdit = $null; $withEdit = $null
        foreach ($e in @(Find-DescByType $panel 'Edit')) { try { $nm = [string]$e.Current.Name; if ($nm -eq '查找内容') { $findEdit = $e }; if ($nm -eq '替换为') { $withEdit = $e } } catch { } }
        $setFind = $false; $setWith = $false
        try { $findEdit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('苹果'); $setFind = $true } catch { Note "设置查找内容异常：$($_.Exception.Message)" }
        try { $withEdit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('梨'); $setWith = $true } catch { Note "设置替换为异常：$($_.Exception.Message)" }
        Start-Sleep -Milliseconds 300
        $findRead = ''; $withRead = ''
        try { $findRead = [string]$findEdit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { }
        try { $withRead = [string]$withEdit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { }
        Check 'F25-05' '在安全网面板输入查找“苹果”/替换为“梨”（真实 UIA ValuePattern，读回一致）' ($setFind -and $setWith -and $findRead -eq '苹果' -and $withRead -eq '梨') ("查找内容=«$findRead»；替换为=«$withRead»")
        # 预览函数
        function Invoke-F25Preview([string]$Label) {
            $prevTexts = @(Get-ChildRows $panel 'Text' | ForEach-Object { $_.name })
            $btn = $null
            foreach ($b in @(Find-DescByType $panel 'Button')) { try { $nm = [string]$b.Current.Name; if ($nm -eq '预览查找替换') { $btn = $b; break } } catch { } }
            $btnName = if ($btn) { [string]$btn.Current.Name } else { '' }
            if ($btn) { try { $btn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() } catch { Note "预览点击异常：$($_.Exception.Message)" } }
            Start-Sleep -Milliseconds 800
            $texts = @(Get-ChildRows $panel 'Text' | ForEach-Object { $_.name } | Where-Object { $_.Trim().Length -gt 0 })
            $sum = $texts | Where-Object { $_ -match '命中\s*\d+\s*处|没有找到匹配项' } | Select-Object -First 1
            $hit = $null; $scan = $null; $segCount = $null
            if ($sum -and $sum -match '命中\s*(\d+)\s*处') { $hit = [int]$Matches[1] }
            if ($sum -and $sum -match '扫描\s*(\d+)\s*条') { $scan = [int]$Matches[1] }
            if ($sum -and $sum -match '涉及\s*(\d+)\s*条') { $segCount = [int]$Matches[1] }
            $entryTexts = @($texts | Where-Object { $_ -match '→|吃苹果|苹果派|苹果汁|梨派|吃梨|梨汁|受保护|跳过' } | Select-Object -Unique)
            return [ordered]@{ label = $Label; buttonName = $btnName; summary = $sum; hitPlaces = $hit; affectedSegments = $segCount; scannedSegments = $scan; panelTexts = $texts; entryTexts = $entryTexts }
        }
        # 1) 默认勾选 -> 全项目预览
        $prevAll = Invoke-F25Preview 'all-project-default-on'
        $shot25b = Save-WindowShot 'f25-preview-all-on' $script:MainHwnd
        Save-Ev 'f25-preview-all-on.json' $prevAll
        Check 'F25-06' '默认“整个项目范围”勾选时点击预览：全项目 4 条被扫描，命中 3 处/涉及 3 条（吃苹果、苹果派、苹果汁均命中）' ($prevAll.summary -match '命中\s*3\s*处' -and $prevAll.summary -match '涉及\s*3\s*条' -and $prevAll.summary -match '扫描\s*4\s*条' -and $prevAll.summary -notmatch '注意：') ("summary=«$($prevAll.summary)»；命中条数=$($prevAll.hitPlaces)；涉及=$($prevAll.affectedSegments)；扫描=$($prevAll.scannedSegments)")
        # 2) Toggle Off
        $toggleOffOk = $false; $stateAfterOff = ''
        try { $scopeCb.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle(); Start-Sleep -Milliseconds 300; $stateAfterOff = [string]$scopeCb.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState; $toggleOffOk = ($stateAfterOff -eq 'Off') } catch { Note "Toggle Off 异常：$($_.Exception.Message)" }
        $cbsAfterOff = @(Get-F25CheckBoxes $panel)
        $scopeRowAfterOff = $cbsAfterOff | Where-Object { $_.name -match '整个项目范围' } | Select-Object -First 1
        Check 'F25-07' '真实 Toggle CheckBox“整个项目范围”：On → Off（UIA ToggleState 读回 Off，仍可见可用）' ($toggleOffOk -and $scopeRowAfterOff.toggleState -eq 'Off' -and (-not $scopeRowAfterOff.offscreen)) ("ToggleState=$stateAfterOff；rect=$($scopeRowAfterOff.rect.x),$($scopeRowAfterOff.rect.y) $($scopeRowAfterOff.rect.w)x$($scopeRowAfterOff.rect.h)")
        # 关闭范围后预览：期望只扫描当前筛选后的 1 条并警告子集；实测记录
        $prevFiltered = Invoke-F25Preview 'scope-off-after-filter-failed'
        $shot25c = Save-WindowShot 'f25-preview-scope-off' $script:MainHwnd
        Save-Ev 'f25-preview-scope-off.json' $prevFiltered
        $expectFiltered = ($prevFiltered.summary -match '命中\s*1\s*处') -and ($prevFiltered.summary -match '扫描\s*1\s*条') -and ($prevFiltered.summary -match '注意：|当前范围仅')
        Check 'F25-08' '取消勾选“整个项目范围”后，当前列表已筛选为“失败”1 条（苹果汁）：预览摘要应只扫描 1 条且命中 1 处，并带“当前范围仅是界面筛选后的 1 条”警告' $expectFiltered ("summary=«$($prevFiltered.summary)»；命中=$($prevFiltered.hitPlaces)；涉及=$($prevFiltered.affectedSegments)；扫描=$($prevFiltered.scannedSegments)")
        $sameAsAll = ($prevFiltered.summary -eq $prevAll.summary)
        Check 'F25-09' 'F25 范围有效性对照：取消“整个项目范围”后的预览摘要与勾选时不同（能反映当前翻译列表筛选范围）' ((-not $sameAsAll) -and ($prevFiltered.scannedSegments -ne $prevAll.scannedSegments)) ("勾选时=«$($prevAll.summary)»；取消后=«$($prevFiltered.summary)»；相同=$sameAsAll")
        # 3) Toggle On again
        $toggleOnOk = $false; $stateAfterOn = ''
        try { $scopeCb.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle(); Start-Sleep -Milliseconds 300; $stateAfterOn = [string]$scopeCb.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState; $toggleOnOk = ($stateAfterOn -eq 'On') } catch { Note "Toggle On 异常：$($_.Exception.Message)" }
        $cbsAfterOn = @(Get-F25CheckBoxes $panel)
        $scopeRowAfterOn = $cbsAfterOn | Where-Object { $_.name -match '整个项目范围' } | Select-Object -First 1
        Check 'F25-10' '再次 Toggle CheckBox“整个项目范围”：Off → On（UIA ToggleState 读回 On）' ($toggleOnOk -and $scopeRowAfterOn.toggleState -eq 'On') ("ToggleState=$stateAfterOn")
        $prevAgain = Invoke-F25Preview 'all-project-restored-on'
        Save-Ev 'f25-preview-restored-on.json' $prevAgain
        Check 'F25-11' '重新勾选后再次预览恢复全项目范围（扫描 4 条、命中 3 处，无子集警告）' ($prevAgain.summary -match '扫描\s*4\s*条' -and $prevAgain.summary -match '命中\s*3\s*处' -and $prevAgain.summary -notmatch '注意：') ("summary=«$($prevAgain.summary)»")
        # 确认未应用替换：项目文件译文未被改动
        $projPath = Join-Path $f25Dir 'projects\ui-f25-demo.project.json'
        $projNow = Get-Content -LiteralPath $projPath -Raw -Encoding UTF8 | ConvertFrom-Json
        $transNow = @($projNow.Segments | ForEach-Object { [string]$_.Translated }) -join '|'
        Check 'F25-12' '仅预览未应用替换：隔离项目文件译文保持原样（吃苹果|苹果派|香蕉|苹果汁）' ($transNow -eq '吃苹果|苹果派|香蕉|苹果汁') ("磁盘译文=«$transNow»")
        # 关闭应用
        $closeOk = $false
        try { $script:MainWin.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close(); $closeOk = Wait-Until { try { $script:Proc.Refresh(); return [bool]$script:Proc.HasExited } catch { return $true } } 8 120 } catch { Note "F25 关闭主窗异常：$($_.Exception.Message)" }
        if (-not $closeOk) { Stop-AppForce 'F25' }
        Note "F25 主窗关闭完成=$closeOk"
    } catch { Note "F25 异常：$($_.Exception.Message)`n$($_.ScriptStackTrace)"; Check 'F25-EXCEPTION' 'F25 执行未抛异常' $false $_.Exception.Message; Stop-AppForce 'F25' }
}

# ============================ 收尾 ============================
$exeNow = Get-Sha256 $script:Exe; $dllNow = Get-Sha256 (Join-Path $script:AppDir 'GTBox.dll')
$script:AfterHashes = [ordered]@{ exe = $exeNow; dll = $dllNow; exeLength = (Get-Item -LiteralPath $script:Exe).Length; exeMtime = (Get-Item -LiteralPath $script:Exe).LastWriteTime.ToString('o'); dllMtime = (Get-Item -LiteralPath (Join-Path $script:AppDir 'GTBox.dll')).LastWriteTime.ToString('o') }
Check 'HASH-01' '运行前后被测 Debug exe/dll SHA256 一致（未重建、未被替换）' ($exeNow -eq $script:BeforeExeSha -and $dllNow -eq $script:BeforeDllSha) ("exe前=$($script:BeforeExeSha)；exe后=$exeNow；dll前=$($script:BeforeDllSha)；dll后=$dllNow")
$leftover = @()
foreach ($lp in @($script:LaunchedPids)) { $pp = Get-Process -Id $lp -ErrorAction SilentlyContinue; if ($pp) { $leftover += $pp } }
$otherGt = @(Get-Process -Name 'GTBox' -ErrorAction SilentlyContinue | Where-Object { $script:LaunchedPids -notcontains $_.Id } | Select-Object Id, StartTime)
Check 'CLEAN-01' '收尾后本测试启动过的 pid 均无残留 GTBox 进程' ($leftover.Count -eq 0) ("本测试启动=$($script:LaunchedPids -join ',')；残留=$($leftover.Count)" + $(if ($leftover.Count -gt 0) { '：' + (($leftover | ForEach-Object { "$($_.Id):$($_.MainWindowTitle)" }) -join '; ') } else { '' }) + "；同机其他 GTBox 进程(非本测试，未触碰)=$(($otherGt | ForEach-Object { $_.Id }) -join ',')")
try { if ($script:SlowProc -and -not $script:SlowProc.HasExited) { Stop-Process -Id $script:SlowProc.Id -Force -ErrorAction SilentlyContinue } } catch { }
Flush-Results
$pass = @($script:Checks | Where-Object { $_.ok }).Count; $fail = @($script:Checks | Where-Object { -not $_.ok }).Count
Note ("DONE checks: PASS=$pass FAIL=$fail evidence=$($script:EvidenceDir)")
Write-Host ("SUMMARY PASS=$pass FAIL=$fail")
