#requires -Version 5.1
<#
  Sunmeadow Ranch（Electron）真机收口脚本 —— 全部只操作隔离副本：
    app   = E:\Downloads\DeepSeek\gtbox-compat-20261221\new-electron\app   （H 1.87.24 GTBox.exe 的只读副本）
    game  = E:\Downloads\DeepSeek\gtbox-compat-20261221\new-electron\games\electron-sunmeadow
    data  = E:\Downloads\DeepSeek\gtbox-compat-20261221\new-electron\data\electron-sunmeadow-<Mode>
    home  = E:\Downloads\DeepSeek\gtbox-compat-20261221\new-electron\runtime\home\<Mode>  (APPDATA/LOCALAPPDATA/TEMP)
  不联网（仅 127.0.0.1 CDP 只读）、不碰原件 / H 真实数据、不改版本、不提交。
  模式：
    wmclose          注入运行 → 抓独立窗口 PrintWindow/CopyFromScreen+OCR+CDP → 对游戏窗口发 WM_CLOSE → 观察进程树/覆盖层/主窗回前
    overlay-wmclose  注入运行 → 对 GTBox 覆盖层窗口发 WM_CLOSE → 观察（设计：只断开 CDP，不结束游戏）
    overlay-toolbar  注入运行 → 真实鼠标点开悬浮 GT 按钮 → 点「关闭工具栏」→ 确认框点是 → 观察
    endgame          注入运行 → 真实鼠标点开悬浮 GT 按钮 → 点「结束游戏」→ 确认框点是 → 观察
#>
param(
    [ValidateSet('wmclose', 'overlay-wmclose', 'overlay-toolbar', 'endgame')][string]$Mode = 'wmclose',
    [string]$Tag = '',
    [double]$WaitSec = 24,
    [switch]$KeepOpen,
    [switch]$RealClickInject,
    [string]$AppDirOverride = '',
    [string]$SeedProjectFrom = '',
    [switch]$DeepProbe,
    [double]$DeepProbeAt = 20
)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)

$ToolsDir = $PSScriptRoot
$Repo = (Resolve-Path (Join-Path $ToolsDir '..\..')).Path
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
. (Join-Path $Repo 'tools\compat-triage\common.ps1')
$ElectronToolsDir = $PSScriptRoot


$script:OcrExe = Join-Path $Repo 'tools\compat-other-engine\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'
$Base = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\new-electron'
$AppDir = if ($AppDirOverride) { $AppDirOverride } else { Join-Path $Base 'app' }
$script:AppExe = Join-Path $AppDir 'GTBox.exe'
$GameDir = Join-Path $Base 'games\electron-sunmeadow'
$GameExe = Join-Path $GameDir 'Sunmeadow Ranch.exe'
if (-not $Tag) { $Tag = $Mode }
$data = Join-Path $Base "data\electron-sunmeadow-$Tag"
$homeBase = Join-Path $Base "runtime\home\$Tag"
$ev = Join-Path $Repo "docs\evidence\electron-sunmeadow\$Tag"

if (-not (Test-Path -LiteralPath $script:AppExe)) { throw "缺少隔离 GTBox.exe：$($script:AppExe)" }
if (-not (Test-Path -LiteralPath $GameExe)) { throw "缺少隔离游戏 exe：$GameExe" }
if (-not (Test-Path -LiteralPath $script:OcrExe)) { throw "缺少 OCR 工具：$($script:OcrExe)" }

if (-not ('ElectronProbe.Cdp' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
namespace ElectronProbe {
    public static class Cdp {
        public static string Eval(string wsUrl, string expression, int timeoutMs) {
            using (var ws = new ClientWebSocket()) {
                ws.Options.KeepAliveInterval = TimeSpan.Zero;
                using (var cts = new CancellationTokenSource(timeoutMs)) {
                    ws.ConnectAsync(new Uri(wsUrl), cts.Token).GetAwaiter().GetResult();
                    string payload = "{\"id\":1,\"method\":\"Runtime.evaluate\",\"params\":{\"expression\":" + Quote(expression) + ",\"returnByValue\":true,\"awaitPromise\":false}}";
                    byte[] bytes = Encoding.UTF8.GetBytes(payload);
                    ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cts.Token).GetAwaiter().GetResult();
                    var buf = new byte[65536];
                    using (var ms = new MemoryStream()) {
                        while (true) {
                            var r = ws.ReceiveAsync(new ArraySegment<byte>(buf), cts.Token).GetAwaiter().GetResult();
                            ms.Write(buf, 0, r.Count);
                            if (r.EndOfMessage) break;
                            if (ms.Length > 8 * 1024 * 1024) break;
                        }
                        try { ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", new CancellationTokenSource(500).Token).GetAwaiter().GetResult(); } catch { }
                        return Encoding.UTF8.GetString(ms.ToArray());
                    }
                }
            }
        }
        static string Quote(string s) {
            var sb = new StringBuilder("\"");
            foreach (char c in s) {
                switch (c) {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default: if (c < 32) sb.Append("\\u" + ((int)c).ToString("x4")); else sb.Append(c); break;
                }
            }
            return sb.Append("\"").ToString();
        }
    }
}
'@
}

if (-not ('ElectronProbe.Cdp2' -as [type])) {
    Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $ElectronToolsDir 'CdpProbe.cs'), [Text.Encoding]::UTF8))
}
. (Join-Path $ElectronToolsDir 'CdpDeepProbe.ps1')
function Save-JsonFile([string]$Path, $Object, [int]$Depth = 30) {
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void](New-Item -ItemType Directory -Force -Path $dir) }
    [IO.File]::WriteAllText($Path, ((ConvertTo-Json -InputObject $Object -Depth $Depth) + "`n"), (New-Object System.Text.UTF8Encoding($false)))
}
function Write-Text([string]$Path, [string]$Text) {
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void](New-Item -ItemType Directory -Force -Path $dir) }
    [IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($false)))
}

$timeline = New-Object System.Collections.ArrayList
function Note([string]$Message) {
    $line = "$(Get-Date -Format 'HH:mm:ss.fff') $Message"
    [void]$timeline.Add($line)
    Write-Host $line
}

function Get-UiaAll([long]$Hwnd) {
    $els = @()
    try {
        $root = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Hwnd)
        $all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
        foreach ($e in $all) {
            try {
                $ct = $e.Current.ControlType.ProgrammaticName -replace '^ControlType\.', ''
                $rect = $e.Current.BoundingRectangle
                $els += [ordered]@{ type = $ct; name = [string]$e.Current.Name; aid = [string]$e.Current.AutomationId; offscreen = [bool]$e.Current.IsOffscreen; enabled = [bool]$e.Current.IsEnabled; left = [int]$rect.Left; top = [int]$rect.Top; width = [int]$rect.Width; height = [int]$rect.Height }
            } catch { }
        }
    } catch { }
    return @($els)
}
function Invoke-UiaButton([long]$Hwnd, [string]$Name, [double]$Timeout = 8) {
    $swb = [Diagnostics.Stopwatch]::StartNew()
    while ($swb.Elapsed.TotalSeconds -lt $Timeout) {
        try {
            $root = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Hwnd)
            $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $Name)
            $found = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
            if ($found -ne $null) {
                $p = $found.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
                $p.Invoke()
                return $true
            }
        } catch { }
        Start-Sleep -Milliseconds 200
    }
    return $false
}
function Invoke-UiaButtonRegex([long]$Hwnd, [string]$Pattern, [double]$Timeout = 5) {
    $swb = [Diagnostics.Stopwatch]::StartNew()
    while ($swb.Elapsed.TotalSeconds -lt $Timeout) {
        try {
            $root = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Hwnd)
            $all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
            foreach ($e in $all) {
                try {
                    if ($e.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and ([string]$e.Current.Name) -match $Pattern) {
                        $p = $e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
                        $p.Invoke()
                        return [string]$e.Current.Name
                    }
                } catch { }
            }
        } catch { }
        Start-Sleep -Milliseconds 200
    }
    return $false
}

function Focus-OurTopWindow([long]$HwndValue) {
    try {
        $h = [IntPtr]$HwndValue
        [void][CompatTriage.WinProbe]::ShowWindow($h, 5)
        [void][CompatTriage.WinProbe]::SetWindowPos($h, [IntPtr](-1), 0, 0, 0, 0, 0x0001 -bor 0x0002 -bor 0x0040)
        [void][CompatTriage.WinProbe]::ActivateWindow($h)
        Start-Sleep -Milliseconds 180
    } catch { }
}
function Get-GameProcs {
    $prefix = [IO.Path]::GetFullPath($GameDir).TrimEnd('\') + '\'
    $rows = @(Get-CimInstance Win32_Process -Filter "Name='Sunmeadow Ranch.exe'" -ErrorAction SilentlyContinue)
    return @($rows | Where-Object { $_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) })
}
function Get-GameWindow([int[]]$Pids) {
    if (-not $Pids -or $Pids.Count -eq 0) { return $null }
    $ws = @([CompatTriage.WinProbe]::WindowsOf($Pids) | Where-Object { $_.visible -and $_.rect[2] -gt 150 -and $_.rect[3] -gt 100 -and $_.cls -notmatch 'Chrome_WidgetWin_0' })
    if ($ws.Count -eq 0) { $ws = @([CompatTriage.WinProbe]::WindowsOf($Pids) | Where-Object { $_.rect[2] -gt 150 -and $_.rect[3] -gt 100 -and ($_.title -or $_.cls -eq 'Chrome_WidgetWin_1') }) }
    return ($ws | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1)
}
function Get-OverlayWindows([int]$AppPid) {
    return @([CompatTriage.WinProbe]::WindowsOf(@($AppPid)) | Where-Object { $_.title -eq 'GTBox 覆盖层' })
}
function Get-FgInfo {
    $fg = [CompatTriage.WinProbe]::GetForegroundWindow()
    $i = [CompatTriage.WinProbe]::Info($fg, $true)
    return [ordered]@{ hwnd = $i.hwnd; hwndValue = $i.hwndValue; pid = [int]$i.pid; process = $i.process; title = $i.title; cls = $i.cls; rect = $i.rect }
}
function Save-PrintWindow([long]$HwndValue, [string]$Path, [uint32]$Flags = 2) {
    $i = [CompatTriage.WinProbe]::Info([IntPtr]$HwndValue, $true)
    $w = [int]$i.rect[2]; $h = [int]$i.rect[3]
    if ($w -le 0 -or $h -le 0) { return $false }
    $bmp = [Drawing.Bitmap]::new($w, $h)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $hdc = $g.GetHdc()
    $ok = $false
    try { $ok = [CompatTriage.WinProbe]::PrintWindow([IntPtr]$HwndValue, $hdc, $Flags) } finally { $g.ReleaseHdc($hdc); $g.Dispose() }
    $bmp.Save($Path, [Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return $ok
}
function Get-Ocr([string]$Png, [string]$Lang = 'en-US') {
    $raw = (& $script:OcrExe $Png $Lang 2>&1 | Out-String)
    $rc = $LASTEXITCODE
    $text = ''
    foreach ($line in ($raw -split "`r?`n")) { if ($line.StartsWith('TEXT=')) { $text = $line.Substring(5) } }
    return @{ rc = $rc; text = $text; raw = $raw }
}
function Save-GameShots([long]$HwndValue, [string]$Prefix, $Rec, [switch]$ScreenToo) {
    $item = [ordered]@{ at = (Get-Date -Format o); hwnd = ('0x' + $HwndValue.ToString('X')); shots = @() }
    $pw = "$Prefix-printwindow.png"
    try {
        $ok = Save-PrintWindow $HwndValue $pw 2
        $st = [CompatTriage.WinProbe]::Stats($pw)
        $oc = Get-Ocr $pw 'en-US'
        Write-Text "$Prefix-printwindow.ocr.txt" $oc.raw
        $ocz = Get-Ocr $pw 'zh-Hans-CN'
        Write-Text "$Prefix-printwindow.ocr.zh.txt" $ocz.raw
        $item.shots += [ordered]@{ kind = 'PrintWindow(PW_RENDERFULLCONTENT=2)'; ok = $ok; file = (Split-Path -Leaf $pw); stats = $st; ocrEngineRc = $oc.rc; ocrTextLen = $oc.text.Length; ocrText = $oc.text; ocrZhEngineRc = $ocz.rc; ocrTextZh = $ocz.text }
        Note ("PrintWindow ok={0} {1}x{2} meanLuma={3} std={4} darkRatio={5} nearWhiteRatio={6} colors={7}; OCR(len={8})={9}" -f $ok, $st.width, $st.height, $st.meanLuma, $st.stdLuma, $st.darkRatio, $st.nearWhiteRatio, $st.distinctColors, $oc.text.Length, $oc.text.Substring(0, [Math]::Min(300, $oc.text.Length)))
    } catch { $item.shots += [ordered]@{ kind = 'PrintWindow(PW_RENDERFULLCONTENT=2)'; error = $_.Exception.Message }; Note "PrintWindow 失败：$($_.Exception.Message)" }
    if ($ScreenToo) {
        $scr = "$Prefix-screen.png"
        try {
            $fgBefore = Get-FgInfo
            $ok2 = [CompatTriage.WinProbe]::Capture([IntPtr]$HwndValue, $scr, $false)
            $fgAfter = Get-FgInfo
            if ($ok2 -and (Test-Path -LiteralPath $scr)) {
                $st2 = [CompatTriage.WinProbe]::Stats($scr)
                $oc2 = Get-Ocr $scr 'en-US'
                Write-Text "$Prefix-screen.ocr.txt" $oc2.raw
                $ocz2 = Get-Ocr $scr 'zh-Hans-CN'
                Write-Text "$Prefix-screen.ocr.zh.txt" $ocz2.raw
                $item.shots += [ordered]@{ kind = 'CopyFromScreen'; ok = $ok2; file = (Split-Path -Leaf $scr); stats = $st2; ocrText = $oc2.text; ocrTextZh = $ocz2.text; fgBefore = $fgBefore; fgAfter = $fgAfter }
                Note ("CopyFromScreen ok={0} {1}x{2} meanLuma={3} std={4} darkRatio={5} nearWhiteRatio={6} colors={7}; OCR(len={8})={9}; fgAfter='{10}'" -f $ok2, $st2.width, $st2.height, $st2.meanLuma, $st2.stdLuma, $st2.darkRatio, $st2.nearWhiteRatio, $st2.distinctColors, $oc2.text.Length, $oc2.text.Substring(0, [Math]::Min(300, $oc2.text.Length)), $fgAfter.title)
            } else { $item.shots += [ordered]@{ kind = 'CopyFromScreen'; ok = $ok2; error = 'capture returned false or file missing' }; Note "CopyFromScreen 未取得文件：ok=$ok2 fileExists=$(Test-Path -LiteralPath $scr)" }
        } catch { $item.shots += [ordered]@{ kind = 'CopyFromScreen'; error = $_.Exception.Message }; Note "CopyFromScreen 失败：$($_.Exception.Message)" }
    }
    return $item
}
function Get-CdpSnapshot([int]$Port) {
    $snap = [ordered]@{ at = (Get-Date -Format o); port = $Port; httpVersion = $null; jsonListRaw = $null; jsonVersionRaw = $null; evaluateRaw = $null; statsRaw = $null; errors = @() }
    $errors = New-Object System.Collections.ArrayList
    try { $snap.jsonVersionRaw = (Invoke-WebRequest -Uri "http://127.0.0.1:$Port/json/version" -UseBasicParsing -TimeoutSec 3).Content } catch { [void]$errors.Add("json/version: $($_.Exception.Message)") }
    try { $snap.jsonListRaw = (Invoke-WebRequest -Uri "http://127.0.0.1:$Port/json/list" -UseBasicParsing -TimeoutSec 3).Content } catch { [void]$errors.Add("json/list: $($_.Exception.Message)") }
    if ($snap.jsonListRaw) {
        try {
            $targets = @($snap.jsonListRaw | ConvertFrom-Json)
            $page = $targets | Where-Object { $_.type -eq 'page' -and $_.webSocketDebuggerUrl } | Select-Object -First 1
            if ($page) {
                $expr = "JSON.stringify({title:document.title,url:location.href,readyState:document.readyState,bodyText:(document.body?document.body.innerText:'').slice(0,2000),htmlLen:(document.documentElement?document.documentElement.outerHTML.length:0),images:document.images.length,canvases:document.querySelectorAll('canvas').length,videos:document.querySelectorAll('video').length,links:document.querySelectorAll('a').length,buttons:Array.from(document.querySelectorAll('button')).slice(0,12).map(function(b){return b.innerText}),vite:(window.__vite_plugin_react_preamble_installed__!==undefined)})"
                try { $snap.evaluateRaw = [ElectronProbe.Cdp]::Eval([string]$page.webSocketDebuggerUrl, $expr, 6000) } catch { [void]$errors.Add("Runtime.evaluate: $($_.Exception.Message)") }
                try { $snap.statsRaw = [ElectronProbe.Cdp]::Eval([string]$page.webSocketDebuggerUrl, "window.__gtboxStats ? window.__gtboxStats() : 'NO_GTBOX_STATS'", 6000) } catch { [void]$errors.Add("stats evaluate: $($_.Exception.Message)") }
            } else { [void]$errors.Add('no page target with webSocketDebuggerUrl') }
        } catch { [void]$errors.Add("parse targets: $($_.Exception.Message)") }
    }
    $snap.errors = @($errors)
    return $snap
}

# ============ 隔离 data（每轮从零构造，不复制 H 数据） ============
if (Test-Path -LiteralPath $data) { Remove-Item -LiteralPath $data -Recurse -Force }
if (Test-Path -LiteralPath $homeBase) { Remove-Item -LiteralPath $homeBase -Recurse -Force }
foreach ($d in @('backups', 'covers', 'games', 'logs', 'projects', 'save-backups', 'save-edits', 'tmp')) { [void](New-Item -ItemType Directory -Force -Path (Join-Path $data $d)) }
$settings = New-TriageSettings
Save-JsonFile (Join-Path $data 'settings.json') $settings 12
Write-Text (Join-Path $data 'glossary.json') '[]'
Write-Text (Join-Path $data 'tags.json') '[]'
$gid = Get-GameId $GameExe
$entry = [ordered]@{
    Id = $gid; ExePath = $GameExe; RootDir = $GameDir; EngineId = 'electron'; EngineName = 'Electron'
    Title = 'Sunmeadow Ranch-win32-x64'; TitleTranslated = ''; CoverPath = ''; AddedAt = 1797800000000; LastLaunchAt = 0
    Notes = 'compat-electron-sunmeadow isolated copy'; Favorite = $false; Hidden = $false; RunInJapanese = $false; TagIds = @()
}
Save-JsonFile (Join-Path $data 'library.json') @($entry) 12
if ($SeedProjectFrom) {
    if (-not (Test-Path -LiteralPath $SeedProjectFrom)) { throw "缺少测试译文项目种子：$SeedProjectFrom" }
    $dstProj = Join-Path $data ("projects\" + $gid + ".project.json")
    Copy-Item -LiteralPath $SeedProjectFrom -Destination $dstProj -Force
    Note "已放置测试译文项目种子：$SeedProjectFrom => $dstProj"
}
$envMap = @{
    APPDATA = (Join-Path $homeBase 'AppData\Roaming'); LOCALAPPDATA = (Join-Path $homeBase 'AppData\Local')
    TEMP = (Join-Path $homeBase 'Temp'); TMP = (Join-Path $homeBase 'Temp')
}
foreach ($k in @($envMap.APPDATA, $envMap.LOCALAPPDATA, $envMap.TEMP)) { [void](New-Item -ItemType Directory -Force -Path $k) }
if (Test-Path -LiteralPath $ev) { Remove-Item -LiteralPath $ev -Recurse -Force }
[void](New-Item -ItemType Directory -Force -Path $ev)

$rec = [ordered]@{
    key = 'electron-sunmeadow'; mode = $Mode; tag = $Tag; at = (Get-Date -Format o); appExe = $script:AppExe; gameExe = $GameExe; isolatedData = $data
    env = $envMap; status = 'pending'; main = $null; clickedInjectRun = $false; firstGameProcSec = -1; firstGameWindowSec = -1
    windows = @(); processesSeen = @(); overlayEvents = @(); captures = @(); cdp = @(); action = [ordered]@{}; close = [ordered]@{}; logs = @(); errors = @()
}
$swRun = [Diagnostics.Stopwatch]::StartNew()
function RelSec { return [Math]::Round($swRun.Elapsed.TotalSeconds, 2) }

$app = $null; $main = $null; $appPid = 0; $tracked = New-Object System.Collections.ArrayList; $seenProc = @{}; $seenWin = @{}; $overlayFirst = $null; $overlaySeen = $false
try {
    $psi = [System.Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = $script:AppExe; $psi.WorkingDirectory = $AppDir; $psi.UseShellExecute = $false
    $psi.EnvironmentVariables['GTBOX_DATA_DIR'] = $data
    foreach ($k in $envMap.Keys) { $psi.EnvironmentVariables[$k] = [string]$envMap[$k] }
    $app = [System.Diagnostics.Process]::Start($psi)
    $appPid = $app.Id
    $rec.appPid = $appPid
    $appVer = ''; try { $appVer = (Get-Content -LiteralPath (Join-Path $AppDir 'build-info.json') -Raw -Encoding UTF8 | ConvertFrom-Json).version } catch { }; Note "GTBox $appVer 隔离启动 PID=$appPid（data=$data；exe=$script:AppExe）"
    $swApp = [Diagnostics.Stopwatch]::StartNew()
    while ($swApp.Elapsed.TotalSeconds -lt 40) {
        if ($app.HasExited) { break }
        $ws = @([CompatTriage.WinProbe]::WindowsOf($appPid) | Where-Object { $_.visible -and $_.rect[2] -gt 400 -and $_.rect[3] -gt 250 })
        $m = $ws | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1
        if ($m) { $main = $m; break }
        Start-Sleep -Milliseconds 250
    }
    if (-not $main) { throw "未等到 GTBox 主窗口（appExited=$($app.HasExited)）" }
    $rec.main = $main
    Note ("主窗出现 t+{0:0.0}s：{1}" -f $swApp.Elapsed.TotalSeconds, (Get-WinText $main))
    Start-Sleep -Milliseconds 1800
    [void][CompatTriage.WinProbe]::Capture([IntPtr]$main.hwndValue, (Join-Path $ev '00-main.png'), $true)
    $mainUia = @(Get-UiaAll $main.hwndValue)
    Save-JsonFile (Join-Path $ev '00-main.uia.json') $mainUia
    $mainBtns = @($mainUia | Where-Object { $_.type -eq 'Button' -and $_.name } | ForEach-Object { $_.name })
    Save-JsonFile (Join-Path $ev '00-main-buttons.json') $mainBtns
    # 模拟用户从桌面/前台打开 GTBox 主窗：先把我方主窗置前并记录，避免后台启动导致 Windows 不把主窗放入前台 z 序而误判“未回前”。
    try {
        [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$main.hwndValue)
        Start-Sleep -Milliseconds 500
        $fgPre = Get-FgInfo
        $rec['mainForegroundBeforeInject'] = ($fgPre.hwndValue -eq $main.hwndValue)
        $rec['fgBeforeInject'] = $fgPre
        Note ("注入前把我方 GTBox 主窗置前：fg='{0}'({1}) hwnd={2}；是我方主窗={3}" -f $fgPre.title, $fgPre.process, $fgPre.hwnd, ($fgPre.hwndValue -eq $main.hwndValue))
    } catch { Note "注入前置前失败：$($_.Exception.Message)" }
    $clicked = $false
    if ($RealClickInject) {
        # 真实系统鼠标点击「注入运行」按钮中心（模拟真实用户点击，建立真实输入焦点归属）
        $btn = @($mainUia | Where-Object { $_.type -eq 'Button' -and $_.name -eq '注入运行' -and $_.width -gt 0 } | Select-Object -First 1)
        if ($btn.Count -gt 0) {
            $b = $btn[0]; $bx = [int]($b.left + $b.width / 2); $by = [int]($b.top + $b.height / 2)
            Note "真实鼠标点击「注入运行」按钮中心 ($bx,$by)（rect=$($b.left),$($b.top),$($b.width)x$($b.height)）"
            [CompatTriage.WinProbe]::RealClick($bx, $by)
            Start-Sleep -Milliseconds 700
            $clicked = $true
        }
    }
    if (-not $clicked) { $clicked = Invoke-UiaButton $main.hwndValue '注入运行' 8 }
    $rec.clickedInjectRun = $clicked
    Note "UIA 点击「注入运行」=$clicked；等待 Electron 进程/独立窗口…（当前主窗按钮：$((($mainBtns | Select-Object -First 14) -join ' | '))）"
    if (-not $clicked) { throw "未点中「注入运行」按钮：$($mainBtns -join ' | ')" }

    $sw = [Diagnostics.Stopwatch]::StartNew()
    $gameWin = $null; $capturedAt = @(); $didAction = $false; $actionAtSec = 0.0; $capturePlan = @(2, 6, 12, 19, 24); $nextCaptureIdx = 0; $deepDone = $false
    $lastSnapAt = -99.0; $captureTimes = @()
    while ($sw.Elapsed.TotalSeconds -lt $WaitSec) {
        $gt = [Math]::Round($sw.Elapsed.TotalSeconds, 2)
        $procs = @(Get-GameProcs)
        foreach ($p in $procs) {
            $id = [int]$p.ProcessId
            if (-not $seenProc.ContainsKey($id)) {
                $seenProc[$id] = $true; [void]$tracked.Add($p)
                $cmd = [string]$p.CommandLine
                $type = if ($cmd -match '--type=([^\s"]+)') { $Matches[1] } else { 'main' }
                $rec.processesSeen += [ordered]@{ atSec = $gt; pid = $id; ppid = [int]$p.ParentProcessId; type = $type; name = $p.Name; path = $p.ExecutablePath; cmd = $cmd }
                Note ("t+{0:0.0}s 游戏进程出现：PID={1} parent={2} type={3} cmd='{4}'" -f $gt, $id, $p.ParentProcessId, $type, $cmd.Substring(0, [Math]::Min(260, $cmd.Length)))
                if ($rec.firstGameProcSec -lt 0) { $rec.firstGameProcSec = $gt }
            }
        }
        $ovs = @(Get-OverlayWindows $appPid)
        if ($ovs.Count -gt 0 -and -not $overlaySeen) {
            $overlaySeen = $true; $overlayFirst = $ovs[0]
            $rec.overlay = $overlayFirst
            $rec.overlayEvents += [ordered]@{ atSec = $gt; event = 'visible'; info = $overlayFirst }
            Note ("t+{0:0.0}s 覆盖层出现：{1}" -f $gt, (Get-WinText $overlayFirst))
        }
        $pidsNow = @($procs | ForEach-Object { [int]$_.ProcessId })
        if (-not $gameWin -and $pidsNow.Count -gt 0) {
            $gw = Get-GameWindow $pidsNow
            if ($gw) {
                $gameWin = $gw; $rec.firstGameWindowSec = $gt; $rec.gameWindow = $gw
                Note ("t+{0:0.0}s 独立游戏窗口出现：{1}" -f $gt, (Get-WinText $gw))
            }
        }
        if ($gameWin) {
            # 窗口几何/标题/前景在加载早期可能变化：每 2s 记一次快照
            if ($gt - $lastSnapAt -ge 2.0) {
                $lastSnapAt = $gt
                $cur = [CompatTriage.WinProbe]::Info([IntPtr]$gameWin.hwndValue, $true)
                $ovNow = @(Get-OverlayWindows $appPid | Where-Object { $_.visible })
                $fg = Get-FgInfo
                $rec.windows += [ordered]@{ atSec = $gt; game = $cur; overlay = $(if ($ovNow.Count -gt 0) { $ovNow[0] } else { $null }); foreground = $fg; gamePids = @($pidsNow) }
                while ($nextCaptureIdx -lt $capturePlan.Count -and $gt -ge $capturePlan[$nextCaptureIdx]) {
                    $t = [int]$capturePlan[$nextCaptureIdx]; $nextCaptureIdx++
                    $prefix = Join-Path $ev ("03-game-t{0:d2}" -f $t)
                    $shot = Save-GameShots $gameWin.hwndValue $prefix $rec -ScreenToo:($t -in @(6, 19))
                    $rec.captures += $shot
                }
                # 在 t+6~8s 首次探测 CDP（此时页面通常已加载）
                if ($gt -ge 6.5 -and $rec.cdp.Count -eq 0) {
                    $mainProc = $tracked | Where-Object { [string]$_.CommandLine -match '--remote-debugging-port=(\d+)' } | Select-Object -First 1
                    if ($mainProc) {
                        $port = [int]([regex]::Match([string]$mainProc.CommandLine, '--remote-debugging-port=(\d+)').Groups[1].Value)
                        $rec.cdpPort = $port
                        $snap = Get-CdpSnapshot $port
                        $snap['atSec'] = $gt
                        $rec.cdp += $snap
                        Save-JsonFile (Join-Path $ev '06-cdp.json') $snap
                        Note ("t+{0:0.0}s CDP 127.0.0.1:{1}：json/list len={2} version={3} evaluate={4} errors=[{5}]" -f $gt, $port, $(if ($snap.jsonListRaw) { $snap.jsonListRaw.Length } else { 0 }), $snap.jsonVersionRaw, $(if ($snap.evaluateRaw) { $snap.evaluateRaw } else { '' }), ($snap.errors -join '; '))
                    }
                }
                if ($DeepProbe -and -not $deepDone -and $gt -ge $DeepProbeAt) {
                    $deepDone = $true
                    $mainProcD = $tracked | Where-Object { [string]$_.CommandLine -match '--remote-debugging-port=(\d+)' } | Select-Object -First 1
                    if ($mainProcD) {
                        $dport = [int]([regex]::Match([string]$mainProcD.CommandLine, '--remote-debugging-port=(\d+)').Groups[1].Value)
                        $dp = Get-DeepProbe $dport 1800
                        $dp['atSec'] = $gt
                        $rec['deepProbe'] = $dp
                        Save-JsonFile (Join-Path $ev '06-cdp-deep.json') $dp
                        $ds = $dp.summary
                        Note ("t+{0:0.0}s CDP深度探针：statsRaw={1}；console={2} exception={3} log={4}；elements={5} canvases={6}/{7} hasReact={8}；gtboxKeys=[{9}]；markedDomNodes={10}；markedBodyText={11}；errors=[{12}]" -f $gt, $(if ($dp.gtboxStatsRaw) { $dp.gtboxStatsRaw } else { '' }), $ds.consoleEventCount, $ds.exceptionEventCount, $ds.logEventCount, $ds.totalElements, $ds.visibleCanvases, $ds.canvases, $ds.hasReact, ($ds.gtboxKeys -join ','), (@($ds.markedTextNodes).Count), $ds.markedInBodyText, ($dp.errors -join '; '))
                        if (@($ds.markedTextNodes).Count -gt 0) { Note ("CDP深度探针 标记译文DOM节点：" + ((@($ds.markedTextNodes) | Select-Object -First 12) -join ' | ')) }
                    }
                }
            }
        }
        if ($sw.Elapsed.TotalSeconds -ge $WaitSec) { break }
        Start-Sleep -Milliseconds 300
    }
    $rec.wait = [ordered]@{ elapsedSec = (RelSec); firstGameProcSec = $rec.firstGameProcSec; firstGameWindowSec = $rec.firstGameWindowSec }
    if (-not $gameWin) { throw "未等到 Electron 独立游戏窗口（进程数=$($tracked.Count)，覆盖层=$overlaySeen）" }
    $rec.status = 'ran'

    # 运行中再刷新一次 CDP 快照（页面可能异步加载完成）
    $mainProc = $tracked | Where-Object { [string]$_.CommandLine -match '--remote-debugging-port=(\d+)' } | Select-Object -First 1
    if ($mainProc -and $rec.cdpPort) {
        $snap2 = Get-CdpSnapshot ([int]$rec.cdpPort); $snap2['atSec'] = (RelSec)
        $rec.cdp += $snap2
        Save-JsonFile (Join-Path $ev '06-cdp-late.json') $snap2
        Note ("CDP(late) evaluate={0} errors=[{1}]" -f $(if ($snap2.evaluateRaw) { $snap2.evaluateRaw } else { '' }), ($snap2.errors -join '; '))
    }

    # 关闭前快照
    $procsBefore = @(Get-GameProcs)
    $before = [ordered]@{
        atSec = (RelSec); gameProcs = $procsBefore; trackedPids = @($tracked | ForEach-Object { [int]$_.ProcessId })
        topWindows = @([CompatTriage.WinProbe]::TopWindows() | Where-Object { $_.visible }); fg = (Get-FgInfo)
        gtTopWindows = @([CompatTriage.WinProbe]::WindowsOf($appPid)); main = [CompatTriage.WinProbe]::Info([IntPtr]$main.hwndValue, $true)
        overlay = @(Get-OverlayWindows $appPid)
    }
    Save-JsonFile (Join-Path $ev '04-before.windows.json') $before
    Save-JsonFile (Join-Path $ev '04-before.processes.json') $procsBefore
    $overlayBefore = @(Get-OverlayWindows $appPid | Where-Object { $_.visible })
    $beforePids = @($procsBefore | ForEach-Object { [int]$_.ProcessId })
    Note ("关闭前：trackedGamePids=$($beforePids -join ',')；覆盖层=$(if($overlayBefore.Count -gt 0){(Get-WinText $overlayBefore[0])}else{'无'})；fg='$((Get-FgInfo).title)'")
    try {
        $logs = @(Get-ChildItem -LiteralPath (Join-Path $data 'logs') -Filter *.log -ErrorAction SilentlyContinue)
        if ($logs.Count -gt 0) {
            $ld = Join-Path $ev 'data-logs'; [void](New-Item -ItemType Directory -Force -Path $ld)
            foreach ($lf in $logs) { Copy-Item -LiteralPath $lf.FullName -Destination (Join-Path $ld $lf.Name) -Force }
            $tail = ($logs | ForEach-Object { "### $($_.Name)`n" + ((Get-Content -LiteralPath $_.FullName -Encoding UTF8 -Tail 100) -join "`n") }) -join "`n"
            Write-Text (Join-Path $ev 'gtbox-log-tail.txt') $tail
            Note ("GTBox 日志尾(末40行)：`n" + (($tail -split "`r?`n" | Select-Object -Last 40) -join "`n"))
        } else { Note "logs 目录暂无 *.log" }
    } catch { Note "复制日志失败：$($_.Exception.Message)" }

    # 置前我们自己的 Electron 游戏窗口并确认前景，再来做关闭动作，避免并发实例抢焦点造成误判。
    try {
        [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$gameWin.hwndValue)
        Start-Sleep -Milliseconds 450
        $fgPreAction = Get-FgInfo
        $rec['fgBeforeAction'] = $fgPreAction
        $rec['fgBeforeActionIsOurGame'] = ($fgPreAction.hwndValue -eq $gameWin.hwndValue)
        Note ("动作前主动置前我方游戏窗口后：fg='{0}'({1}) hwnd={2}；是我方游戏窗口={3}" -f $fgPreAction.title, $fgPreAction.process, $fgPreAction.hwnd, ($fgPreAction.hwndValue -eq $gameWin.hwndValue))
    } catch { Note "动作前置前失败：$($_.Exception.Message)" }
    $cs = $rec.action
    $cs['actionAtSec'] = (RelSec)
    $targetOk = $false; $targetDesc = ''
    $panelUia = $null

    if ($Mode -eq 'wmclose') {
        $cs['action'] = 'PostMessage WM_CLOSE → Electron 独立游戏窗口'
        $cs['target'] = $gameWin
        $targetOk = [CompatTriage.WinProbe]::CloseWindow($gameWin.hwndValue)
        $targetDesc = "game-window hwnd=$($gameWin.hwnd) pid=$($gameWin.pid) title='$($gameWin.title)'"
    } elseif ($Mode -eq 'overlay-wmclose') {
        if ($overlayBefore.Count -eq 0) { throw '覆盖层未显示，无法 WM_CLOSE' }
        $cs['action'] = 'PostMessage WM_CLOSE → GTBox 覆盖层窗口'
        $cs['target'] = $overlayBefore[0]
        $targetOk = [CompatTriage.WinProbe]::CloseWindow($overlayBefore[0].hwndValue)
        $targetDesc = "overlay hwnd=$($overlayBefore[0].hwnd) title='$($overlayBefore[0].title)'"
    } else {
        # 真实鼠标：点开悬浮 GT 按钮，再点目标动作 tile，再在确认框点“是”
        if ($overlayBefore.Count -eq 0) { throw '覆盖层未显示，无法点开面板' }
        $ov = $overlayBefore[0]
        $want = if ($Mode -eq 'endgame') { '结束游戏' } else { '关闭工具栏' }
        $ovOpen = $null; $panelUia = $null; $tile = $null
        for ($tryOpen = 1; $tryOpen -le 4; $tryOpen++) {
            $ovNow = @(Get-OverlayWindows $appPid | Where-Object { $_.visible }) | Select-Object -First 1
            if (-not $ovNow) { break }
            Focus-OurTopWindow ([long]$ovNow.hwndValue)
            $ovLive = @(Get-OverlayWindows $appPid | Where-Object { $_.visible }) | Select-Object -First 1
            if (-not $ovLive) { break }
            $cx = [int]($ovLive.rect[0] + $ovLive.rect[2] / 2); $cy = [int]($ovLive.rect[1] + $ovLive.rect[3] / 2)
            $fgBeforeClick = Get-FgInfo
            Note "第 $tryOpen 次：真实点击悬浮按钮中心 ($cx,$cy)（覆盖层 $($ovLive.rect -join ',')；点击前 fg='$($fgBeforeClick.title)'）"
            [CompatTriage.WinProbe]::RealClick($cx, $cy)
            Start-Sleep -Milliseconds 900
            $ovOpen = @(Get-OverlayWindows $appPid | Where-Object { $_.visible }) | Select-Object -First 1
            $fgAfterOpen = Get-FgInfo
            Note ("面板打开后：覆盖层={0}；fg='{1}'" -f $(if ($ovOpen) { "$(Get-WinText $ovOpen)" } else { '无' }), $fgAfterOpen.title)
            if ($ovOpen -and $ovOpen.rect[2] -gt 200) {
                $panelUia = @(Get-UiaAll ([long]$ovOpen.hwndValue))
                $tile = $panelUia | Where-Object { $_.name -and $_.name.StartsWith($want) -and $_.width -gt 0 -and $_.height -gt 0 } | Select-Object -First 1
                if ($tile) { break }
            }
            Start-Sleep -Milliseconds 400
        }
        if ($ovOpen -and $ovOpen.rect[2] -gt 200) {
            [void](Save-PrintWindow ([long]$ovOpen.hwndValue) (Join-Path $ev '05-overlay-panel-printwindow.png') 2)
            [void][CompatTriage.WinProbe]::Capture([IntPtr]$ovOpen.hwndValue, (Join-Path $ev '05-overlay-panel-screen.png'), $false)
            $panelUia = @(Get-UiaAll ([long]$ovOpen.hwndValue))
            Save-JsonFile (Join-Path $ev '05-overlay-panel.uia.json') $panelUia
            $names = @($panelUia | Where-Object { $_.name -and $_.width -gt 0 -and $_.height -gt 0 } | ForEach-Object { "[$($_.type)] $($_.name) ($($_.left),$($_.top),$($_.width)x$($_.height))" })
            Note ("覆盖层面板 UIA 可见文本/控件：`n  " + (($names | Select-Object -First 40) -join "`n  "))
            $tile = $panelUia | Where-Object { $_.name -and $_.name.StartsWith($want) -and $_.width -gt 0 -and $_.height -gt 0 } | Select-Object -First 1
        }
        $cs['tile'] = $tile
        $cs['action'] = "RealClick 悬浮按钮→动作「$want」→确认框"
        $targetOk = $true; $targetDesc = "clicked=$want"
        $dlg = $null
        for ($tryClick = 1; $tryClick -le 4 -and -not $dlg; $tryClick++) {
            $ovNow = @(Get-OverlayWindows $appPid | Where-Object { $_.visible }) | Select-Object -First 1
            if (-not $ovNow -or $ovNow.rect[2] -le 200) { Note '重试点击时覆盖层面板不在（可能已关闭）'; break }
            if (-not $tile) {
                $panelUia = @(Get-UiaAll ([long]$ovNow.hwndValue))
                $tile = $panelUia | Where-Object { $_.name -and $_.name.StartsWith($want) -and $_.width -gt 0 -and $_.height -gt 0 } | Select-Object -First 1
            }
            if (-not $tile) { Note "UIA 未找到「$want」tile，放弃点击"; break }
            $tx = [int]($tile.left + $tile.width / 2); $ty = [int]($tile.top + $tile.height / 2)
            Focus-OurTopWindow ([long]$ovNow.hwndValue)
            Note "第 $tryClick 次：UIA 定位动作「$want」type=$($tile.type) rect=($($tile.left),$($tile.top),$($tile.width)x$($tile.height)) → 真实点击 ($tx,$ty)"
            [CompatTriage.WinProbe]::RealClick($tx, $ty)
            $swd = [Diagnostics.Stopwatch]::StartNew()
            while ($swd.Elapsed.TotalSeconds -lt 7) {
                try { $cand = @([CompatTriage.WinProbe]::WindowsOf($appPid) | Where-Object { $_.visible -and ($_.cls -eq '#32770' -or $_.title -eq 'GTBox') -and $_.hwndValue -ne $main.hwndValue }) } catch { $cand = @() }
                if ($cand.Count -gt 0) { $dlg = $cand[0]; break }
                Start-Sleep -Milliseconds 150
            }
            if ($dlg) { Note ("等待 {0}ms 后确认框出现：hwnd={1} cls={2} title='{3}' rect={4}" -f [int]$swd.ElapsedMilliseconds, $dlg.hwnd, $dlg.cls, $dlg.title, ($dlg.rect -join ',')); break }
            Note "本次点击后 7s 未见确认框，准备重试"
        }
        if ($dlg) {
            $du = @(Get-UiaAll ([long]$dlg.hwndValue))
            $cs['dialog'] = [ordered]@{ info = $dlg; uia = $du; atSec = (RelSec) }
            Save-JsonFile (Join-Path $ev '05-confirm-dialog.json') $cs['dialog']
            try { [void](Save-PrintWindow ([long]$dlg.hwndValue) (Join-Path $ev '05-confirm-dialog.png') 2) } catch { }
            $dtexts = @($du | Where-Object { $_.name -and $_.width -gt 0 } | ForEach-Object { "[$($_.type)] $($_.name)" })
            Note ("确认框出现 hwnd=$($dlg.hwnd) title='$($dlg.title)' rect=$($dlg.rect -join ','); 文本/按钮：`n  " + (($dtexts | Select-Object -First 25) -join "`n  "))
            $yes = Invoke-UiaButtonRegex ([long]$dlg.hwndValue) '^(是|Yes|&Yes)' 6
            $cs['confirmClicked'] = $yes
            if ($yes) { Note "确认框 UIA 点击「$yes」成功" } else {
                # 退路：WM_COMMAND IDYES(6)
                $okc = [CompatTriage.WinProbe]::PostMessage([IntPtr]$dlg.hwndValue, 0x0111, [IntPtr]6, [IntPtr]::Zero)
                $cs['confirmFallbackWmCommand'] = $okc
                Note "UIA 未点到「是」，退路 WM_COMMAND IDYES sent=$okc"
            }
            $swCloseDlg = [Diagnostics.Stopwatch]::StartNew()
            while ($swCloseDlg.Elapsed.TotalSeconds -lt 4) {
                $still = @([CompatTriage.WinProbe]::WindowsOf($appPid) | Where-Object { $_.visible -and $_.hwndValue -eq $dlg.hwndValue })
                if ($still.Count -eq 0) { break }
                Start-Sleep -Milliseconds 150
            }
            $cs['dialogDismissedMs'] = [int]$swCloseDlg.ElapsedMilliseconds
            Note "确认框消失等待=$($cs['dialogDismissedMs'])ms"
        } else {
            $cs['dialog'] = $null
            Note '20s 内未出现确认框（可能直接执行）'
        }
        $cs['afterConfirmAtSec'] = (RelSec)
    }
    Note "动作发送：$targetDesc（ dispatched=$targetOk ）；开始观察…"
    $cs['dispatched'] = $targetOk

    # ===== 关闭/动作后观察 =====
    $swo = [Diagnostics.Stopwatch]::StartNew()
    $gameGoneMs = -1; $overlayGoneMs = -1; $mainFgMs = -1; $mainFgStickyMs = -1; $fgSeq = @(); $ovAfterSeen = $false; $lastFgKey = ''
    $extraAfterGone = 0
    while ($swo.Elapsed.TotalSeconds -lt 15) {
        $ms = [int]$swo.ElapsedMilliseconds
        $alive = @(Get-GameProcs | ForEach-Object { [int]$_.ProcessId })
        if ($gameGoneMs -lt 0 -and $alive.Count -eq 0) { $gameGoneMs = $ms; $extraAfterGone = 0 }
        if ($gameGoneMs -ge 0) { $extraAfterGone++ } else { $extraAfterGone = 0 }
        $ovNow = @(Get-OverlayWindows $appPid | Where-Object { $_.visible })
        if ($ovNow.Count -gt 0) { $ovAfterSeen = $true }
        if ($overlayGoneMs -lt 0 -and $ovNow.Count -eq 0) { $overlayGoneMs = $ms }
        $mi = [CompatTriage.WinProbe]::Info([IntPtr]$main.hwndValue, $true)
        $fg = Get-FgInfo
        $fgKey = "$($fg.hwnd)|$($fg.title)|$($fg.process)"
        if ($fgKey -ne $lastFgKey) { $lastFgKey = $fgKey; $fgSeq += [ordered]@{ ms = $ms; fg = $fg }; Note ("动作后 t+{0}ms：aliveGame=[{1}] overlayVisible={2} main.vis={3} fg='{4}'({5}) hwnd={6}" -f $ms, ($alive -join ','), ($ovNow.Count -gt 0), $mi.visible, $fg.title, $fg.process, $fg.hwnd) }
        $mainIsFg = ($fg.hwndValue -eq $main.hwndValue) -and $mi.visible -and -not $mi.iconic
        if ($mainIsFg -and $mainFgMs -lt 0) { $mainFgMs = $ms }
        if ($mainIsFg) { $mainFgStickyMs = $ms } else { $mainFgStickyMs = -1 }
        # 结束条件：游戏已退（或本模式设计为不断开进程）+ 覆盖层已消失 + 主窗已回前并保持 0.8s，且观察至少 2s
        $gameOk = ($gameGoneMs -ge 0) -or ($Mode -in @('overlay-wmclose', 'overlay-toolbar') -and $overlayGoneMs -ge 0 -and $alive.Count -gt 0)
        if ($ms -ge 2000 -and $gameOk -and $overlayGoneMs -ge 0 -and $mainFgStickyMs -ge 0 -and ($ms - $mainFgStickyMs) -ge 800) { break }
        Start-Sleep -Milliseconds 100
    }
    $cs['observeMs'] = [int]$swo.ElapsedMilliseconds
    $cs['gameGoneMs'] = $gameGoneMs; $cs['overlayGoneMs'] = $overlayGoneMs; $cs['mainForegroundMs'] = $mainFgMs; $cs['foregroundSeq'] = $fgSeq
    $aliveAfter = @(Get-GameProcs)
    $cs['aliveGamePidsAfter'] = @($aliveAfter | ForEach-Object { [int]$_.ProcessId })
    $cs['aliveGameAfter'] = @($aliveAfter | Select-Object ProcessId, ParentProcessId, Name, CommandLine)
    $ovFinal = @(Get-OverlayWindows $appPid)
    $miFinal = [CompatTriage.WinProbe]::Info([IntPtr]$main.hwndValue, $true)
    $fgFinal = Get-FgInfo
    $cs['overlayAfter'] = $ovFinal
    $cs['mainAfter'] = [ordered]@{ visible = $miFinal.visible; iconic = $miFinal.iconic; enabled = $miFinal.enabled; rect = $miFinal.rect; isForeground = ($fgFinal.hwndValue -eq $main.hwndValue) }
    $cs['foregroundAfter'] = $fgFinal
    $cs['appAliveAfter'] = (-not $app.HasExited)
    Note ("观察结束（{0}ms）：gameGoneMs={1} overlayGoneMs={2} mainForegroundMs={3}；aliveGame=[{4}]；overlayStillVisible={5}；mainAfter.vis={6} iconic={7} isForeground={8}；fg='{9}'({10}) hwnd={11}；GTBoxAlive={12}" -f $cs['observeMs'], $gameGoneMs, $overlayGoneMs, $mainFgMs, ($cs['aliveGamePidsAfter'] -join ','), ($ovFinal.Count -gt 0), $miFinal.visible, $miFinal.iconic, $cs['mainAfter'].isForeground, $fgFinal.title, $fgFinal.process, $fgFinal.hwnd, (-not $app.HasExited))

    # 动作后窗口/进程/截图/日志
    $afterDump = [ordered]@{ atSec = (RelSec); topWindows = @([CompatTriage.WinProbe]::TopWindows() | Where-Object { $_.visible }); gtWindows = @([CompatTriage.WinProbe]::WindowsOf($appPid)); fg = $fgFinal; gameProcs = $aliveAfter }
    Save-JsonFile (Join-Path $ev '07-after.windows.json') $afterDump
    try {
        if ($miFinal.visible) {
            $afterPng = Join-Path $ev '07-after-main.png'
            if ([CompatTriage.WinProbe]::Capture([IntPtr]$main.hwndValue, $afterPng, $true)) {
                $stA = [CompatTriage.WinProbe]::Stats($afterPng)
                $ocA = Get-Ocr $afterPng 'zh-Hans-CN'
                Write-Text (Join-Path $ev '07-after-main.ocr.txt') $ocA.raw
                $cs['mainAfterScreenshot'] = [ordered]@{ file = '07-after-main.png'; stats = $stA; ocrText = $ocA.text }
                Note ("动作后主窗截图：meanLuma={0} std={1} colors={2}；OCR(len={3})={4}" -f $stA.meanLuma, $stA.stdLuma, $stA.distinctColors, $ocA.text.Length, $ocA.text.Substring(0, [Math]::Min(200, $ocA.text.Length)))
            }
        }
    } catch { Note "动作后主窗截图失败：$($_.Exception.Message)" }
    try {
        $ss = [CompatTriage.WinProbe]::CaptureWindowRect([IntPtr]::Zero, 0, 0, 1920, 1080, (Join-Path $ev '07-after-desktop.png'))
        if ($ss) { $stD = [CompatTriage.WinProbe]::Stats((Join-Path $ev '07-after-desktop.png')); $cs['desktopAfterStats'] = $stD; Note ("动作后整屏截图：meanLuma={0} std={1} colors={2}" -f $stD.meanLuma, $stD.stdLuma, $stD.distinctColors) }
    } catch { Note "整屏截图失败：$($_.Exception.Message)" }

    # 再等 2s 看残留（Chromium 子进程延迟退出 / 覆盖层延迟消失）
    Start-Sleep -Seconds 2
    $resid = @(Get-GameProcs)
    $cs['residualAfterExtra2s'] = @($resid | Select-Object ProcessId, ParentProcessId, Name, CommandLine)
    $cs['overlayAfterExtra2s'] = @(Get-OverlayWindows $appPid | Where-Object { $_.visible })
    $cs['foregroundAfterExtra2s'] = Get-FgInfo
    $cs['mainAfterExtra2s'] = $miFinal = [CompatTriage.WinProbe]::Info([IntPtr]$main.hwndValue, $true)
    Note ("再等 2s：residualGamePids=[{0}]；overlayVisible={1}；fg='{2}'；main.vis={3} enabled={4} isForeground={5}" -f (($cs.residualAfterExtra2s | ForEach-Object { $_.ProcessId }) -join ','), ($cs.overlayAfterExtra2s.Count -gt 0), $cs.foregroundAfterExtra2s.title, $miFinal.visible, $miFinal.enabled, ($cs.foregroundAfterExtra2s.hwndValue -eq $main.hwndValue))
    # 追加一次动作后的 CDP 探测（若游戏仍在则端口是否仍开放；若进程已退则失败是预期）
    if ($rec.cdpPort -and $cs.aliveGamePidsAfter.Count -gt 0) {
        $snap3 = Get-CdpSnapshot ([int]$rec.cdpPort); $snap3['atSec'] = (RelSec); $rec.cdp += $snap3
        Save-JsonFile (Join-Path $ev '07-after-cdp.json') $snap3
        Note ("动作后 CDP 探测：evaluate={0} errors=[{1}]" -f $(if ($snap3.evaluateRaw) { $snap3.evaluateRaw } else { '' }), ($snap3.errors -join '; '))
    }
    $rec.finishedAt = (Get-Date -Format o)
    if ($cs['gameGoneMs'] -ge 0 -and $cs['overlayGoneMs'] -ge 0 -and $cs['mainAfter'].isForeground -and $cs['aliveGamePidsAfter'].Count -eq 0 -and $cs['residualAfterExtra2s'].Count -eq 0) { $rec.status = 'PASS' } else { $rec.status = 'OBSERVED' }
}
catch {
    $rec.error = $_.Exception.ToString()
    if ($rec.status -eq 'pending') { $rec.status = 'script-error' }
    Note ("脚本异常：" + $_.Exception.Message + " @ " + $_.InvocationInfo.PositionMessage)
}
finally {
    if (-not $KeepOpen) {
        try {
            foreach ($p in @(Get-GameProcs)) { try { Stop-Process -Id ([int]$p.ProcessId) -Force -ErrorAction SilentlyContinue } catch { } }
            if ($app -and -not $app.HasExited) {
                try { if ($main) { [void][CompatTriage.WinProbe]::CloseWindow($main.hwndValue) } } catch { }
                if (-not $app.WaitForExit(1800)) { try { Stop-Process -Id $appPid -Force -ErrorAction SilentlyContinue } catch { } }
            }
        } catch { Note "清理异常：$($_.Exception.Message)" }
        Start-Sleep -Milliseconds 400
    }
    try {
        $logs2 = @(Get-ChildItem -LiteralPath (Join-Path $data 'logs') -Filter *.log -ErrorAction SilentlyContinue)
        if ($logs2.Count -gt 0) {
            $ld2 = Join-Path $ev 'data-logs'; [void](New-Item -ItemType Directory -Force -Path $ld2)
            foreach ($lf in $logs2) { try { Copy-Item -LiteralPath $lf.FullName -Destination (Join-Path $ld2 $lf.Name) -Force } catch { } }
        }
    } catch { }
    $rec.leftGamePids = @(Get-GameProcs | ForEach-Object { [int]$_.ProcessId })
    Save-JsonFile (Join-Path $ev 'result.json') $rec
    Write-Text (Join-Path $ev 'timeline.txt') (($timeline -join "`n") + "`n")
    Write-Host ("RESULT status={0} ev={1} leftGamePids=[{2}]" -f $rec.status, $ev, ($rec.leftGamePids -join ','))
}
