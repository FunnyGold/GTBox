#requires -Version 5.1
# GTBox 内嵌宿主兼容性取证公共函数（隔离目录、只读探测、UIA 操作）。
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch { }

if (-not ('EmbedProbe.NativeProbe' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot 'NativeProbe.cs')
}
[void][EmbedProbe.NativeProbe]::SetProcessDPIAware()

$script:Utf8 = New-Object System.Text.UTF8Encoding($false)
$script:CompatRoot = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\embed'
$script:RepoTools = 'E:\Downloads\DeepSeek\GTBox\tools\compat-embed'
$script:FixtureSettings = 'E:\Downloads\DeepSeek\GTBox\tools\quality-fixes-test\retranslate-ui\runs\run-20261221-043804\data-main\settings.json'
$script:HExe = 'H:\Game\Other\GTBox\GTBox.exe'
$script:DebugExe = 'E:\Downloads\DeepSeek\GTBox\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe'

function Write-Utf8([string]$path, [string]$text) {
    $dir = Split-Path -Parent $path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void](New-Item -ItemType Directory -Force -Path $dir) }
    [IO.File]::WriteAllText($path, $text, $script:Utf8)
}
function Save-Json([string]$path, $obj) {
    Write-Utf8 $path ((ConvertTo-Json -InputObject $obj -Depth 20) + "`n")
}
function Now-Str { (Get-Date).ToString('HH:mm:ss.fff') }
function Log([string]$m) { Write-Host ("[{0}] {1}" -f (Now-Str), $m) }

# 初始化隔离 DATA 目录：只复制模板 settings/空数据，不读 H 真实数据。
function Initialize-IsolatedData([string]$dataDir, [string]$gameId, [string]$title, [string]$engineId, [string]$engineName, [string]$exePath, [string]$rootDir, [hashtable]$settingsOverride = @{}) {
    if (-not ([IO.Path]::GetFullPath($dataDir)).StartsWith($script:CompatRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "数据目录必须位于隔离根 $($script:CompatRoot) 下：$dataDir"
    }
    if (Test-Path -LiteralPath $dataDir) { Remove-Item -LiteralPath $dataDir -Recurse -Force }
    foreach ($d in @('backups','covers','games','logs','projects','save-backups','save-edits','tmp')) {
        [void](New-Item -ItemType Directory -Force -Path (Join-Path $dataDir $d))
    }
    $s = Get-Content -LiteralPath $script:FixtureSettings -Raw -Encoding UTF8 | ConvertFrom-Json
    $s.SettingsSchema = 1
    $s.UpdateAutoCheck = $false
    $s.UpdateFeedUrl = ''
    $s.EmbedLaunchMode = 'follow'; $s.EmbedAspect = 'fit'; $s.EmbedDesignAspect = 'auto'
    $s.EmbedAutoRelayout = $true; $s.EmbedFixDpiScaling = $true; $s.EmbedHideSystemCursor = $true
    $s.EmbedCalibrationScalePercent = 100; $s.EmbedCalibrationOffsetX = 0; $s.EmbedCalibrationOffsetY = 0
    $s.HostOverlayGuideNeverShow = $true
    $s.WindowWidth = 1320; $s.WindowHeight = 840
    foreach ($k in $settingsOverride.Keys) { $s.$k = $settingsOverride[$k] }
    Save-Json (Join-Path $dataDir 'settings.json') $s
    Write-Utf8 (Join-Path $dataDir 'glossary.json') '[]'
    Write-Utf8 (Join-Path $dataDir 'tags.json') '[]'
    $lib = @([ordered]@{
        Id = $gameId; ExePath = $exePath; RootDir = $rootDir; EngineId = $engineId; EngineName = $engineName
        Title = $title; TitleTranslated = ''; CoverPath = ''; AddedAt = 1797800000000; LastLaunchAt = 0; Notes = 'embed-compat isolated fixture'
        Favorite = $false; Hidden = $false; RunInJapanese = $false; TagIds = @()
    })
    Save-Json (Join-Path $dataDir 'library.json') $lib
}

function Start-GtBox([string]$exePath, [string]$dataDir, [hashtable]$envExtra = @{}) {
    if (-not ($exePath.StartsWith('H:\Game\Other\GTBox\', [StringComparison]::OrdinalIgnoreCase) -or $exePath.StartsWith($script:CompatRoot, [StringComparison]::OrdinalIgnoreCase))) {
        throw "拒绝启动非 H 安装版/非隔离副本 exe：$exePath"
    }
    if (-not (([IO.Path]::GetFullPath($dataDir)).StartsWith($script:CompatRoot, [StringComparison]::OrdinalIgnoreCase))) { throw "GTBOX_DATA_DIR 不在隔离根：$dataDir" }
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $exePath
    $psi.WorkingDirectory = Split-Path -Parent $exePath
    $psi.UseShellExecute = $false
    $psi.EnvironmentVariables['GTBOX_DATA_DIR'] = $dataDir
    foreach ($k in $envExtra.Keys) { $psi.EnvironmentVariables[$k] = [string]$envExtra[$k] }
    $p = [System.Diagnostics.Process]::Start($psi)
    Log "启动 $exePath PID=$($p.Id) DATA=$dataDir"
    return $p
}

function Get-MainWindow([int]$appPid, [double]$timeoutSec = 25) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $timeoutSec) {
        $wins = [EmbedProbe.NativeProbe]::WindowsOf($appPid)
        $m = $wins | Where-Object { $_.visible -and $_.title -like 'GTBox*' } | Select-Object -First 1
        if ($m) { return $m }
        if ((Get-Process -Id $appPid -ErrorAction SilentlyContinue) -eq $null) { break }
        Start-Sleep -Milliseconds 250
    }
    return $null
}

function Wait-Until([scriptblock]$cond, [double]$timeoutSec = 15, [int]$pollMs = 200) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $timeoutSec) {
        try { $r = & $cond; if ($r) { return $r } } catch { }
        Start-Sleep -Milliseconds $pollMs
    }
    return $false
}

# 返回全部顶层窗口 + 关注 PID 的子窗口；附带前台窗口。
function Get-WinSnapshot([int[]]$focusPids = @(), [switch]$IncludeChildren) {
    $top = if ($focusPids.Count -gt 0) { [EmbedProbe.NativeProbe]::TopWindowsOf([int[]]$focusPids) } else { [EmbedProbe.NativeProbe]::TopWindows() }
    $fg = [EmbedProbe.NativeProbe]::Hex([EmbedProbe.NativeProbe]::GetForegroundWindow())
    $rows = New-Object System.Collections.ArrayList
    foreach ($w in $top) {
        $keep = if ($focusPids.Count -gt 0) { $focusPids -contains [int]$w.pid } else { $w.visible -or $w.title }
        if ($keep) {
            [void]$rows.Add($w)
            if ($IncludeChildren -and ($focusPids -contains [int]$w.pid)) {
                foreach ($c in [EmbedProbe.NativeProbe]::ChildrenOf($w.hwndValue)) {
                    if ($c.visible -and $c.client[2] -gt 0) { [void]$rows.Add($c) }
                }
            }
        }
    }
    return [ordered]@{ at = (Get-Date).ToString('o'); foreground = $fg; windows = @($rows) }
}

function Format-WinTable($snap, [int[]]$onlyPids = @()) {
    $lines = @()
    foreach ($w in $snap.windows) {
        if ($onlyPids -and ($onlyPids -notcontains [int]$w.pid)) { continue }
        $mark = if ($w.hwnd -eq $snap.foreground) { '*' } else { ' ' }
        $lines += ("{0}{1} pid={2}({3}) vis={4} icon={5} zoom={6} en={7} top={8} parent={9} owner={10} rect={11},{12},{13},{14} client={15},{16} style={17} ex={18} title='{19}' class='{20}' hwnd={21}" -f `
            $mark, '', $w.pid, $w.process, $w.visible, $w.iconic, $w.zoomed, $w.enabled, $w.isTopLevel, $w.parent, $w.owner, $w.rect[0], $w.rect[1], $w.rect[2], $w.rect[3], $w.clientScreen[2], $w.clientScreen[3], $w.style, $w.exStyle, $w.title, $w.cls, $w.hwnd)
    }
    return $lines
}

# UIA：主窗口下所有按钮（名称、可用、矩形）。
function Get-UiaElements([long]$hwndValue, [string]$controlType = '') {
    $el = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$hwndValue)
    $all = $el.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    $out = New-Object System.Collections.ArrayList
    foreach ($e in $all) {
        try {
            $ct = $e.Current.ControlType.ProgrammaticName -replace '^ControlType\.', ''
            if ($controlType -and $ct -ne $controlType) { continue }
            $r = $e.Current.BoundingRectangle
            [void]$out.Add([ordered]@{
                type = $ct; name = [string]$e.Current.Name; aid = [string]$e.Current.AutomationId; enabled = [bool]$e.Current.IsEnabled; offscreen = [bool]$e.Current.IsOffscreen
                left = [int]$r.Left; top = [int]$r.Top; width = [int]$r.Width; height = [int]$r.Height
            })
        } catch { }
    }
    return @($out)
}

function Invoke-UiaButton([long]$hwndValue, [string]$name, [double]$timeoutSec = 5) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $timeoutSec) {
        $el = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$hwndValue)
        $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
        $found = $el.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
        if ($found -ne $null) {
            try {
                $p = $found.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
                $p.Invoke()
                Log "UIA 点击按钮「$name」ok"
                return $true
            } catch {
                Log "UIA Invoke「$name」失败：$($_.Exception.Message)"
                return $false
            }
        }
        Start-Sleep -Milliseconds 200
    }
    Log "未找到按钮「$name」"
    return $false
}

# 真实鼠标点击（SetCursorPos + mouse_event），用于 UIA 不暴露 Invoke 的自绘控件。
function Invoke-RealClick([int]$x, [int]$y) {
    [void][EmbedProbe.NativeProbe]::SetCursorPos($x, $y)
    Start-Sleep -Milliseconds 120
    [EmbedProbe.NativeProbe]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 60
    [EmbedProbe.NativeProbe]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
    Log "真实鼠标点击 ($x,$y)"
}

function Save-Screen([string]$path, [int]$x = 0, [int]$y = 0, [int]$w = 0, [int]$h = 0) {
    if ($w -le 0 -or $h -le 0) { $b = [System.Windows.Forms.SystemInformation]::VirtualScreen; $x = $b.X; $y = $b.Y; $w = $b.Width; $h = $b.Height }
    $bmp = New-Object System.Drawing.Bitmap($w, $h)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($x, $y, 0, 0, (New-Object System.Drawing.Size($w, $h)))
    $g.Dispose(); $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
}

function Get-TreeLines([int]$rootPid, [int]$depth = 3) {
    $all = Get-CimInstance Win32_Process | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine
    $lines = @()
    function Walk([int]$pid0, [int]$d) {
        foreach ($c in ($all | Where-Object { $_.ParentProcessId -eq $pid0 })) {
            $script:__lines += ("{0}pid={1} ppid={2} {3} cmd={4}" -f ('  ' * $d), $c.ProcessId, $c.ParentProcessId, $c.Name, $c.CommandLine)
            if ($d -lt 4) { Walk $c.ProcessId ($d + 1) }
        }
    }
    $script:__lines = @($lines)
    Walk $rootPid 0
    return $script:__lines
}

function Stop-ProcessTree([int]$rootPid) {
    try {
        $children = Get-CimInstance Win32_Process | Where-Object { $_.ParentProcessId -eq $rootPid }
        foreach ($c in $children) { Stop-ProcessTree $c.ProcessId }
        Stop-Process -Id $rootPid -Force -ErrorAction SilentlyContinue
    } catch { }
}
