#requires -Version 5.1
# Round30 task-191: real installed H1.87.45 (or -HostExe) + real UTW under E:\Other\Game; close host during cold/loading placeholder,
# then keep observing >= ObserveAfterCloseSec for late UTW processes/children, H log, residual and game-dir changes. No game copy/backup.
# Based on tools/compat-corrupting-close/run-close-test.ps1 (data/home/evidence under H:\File\DeepSeek\gtbox-audit-20261223).
# task-169：从 compat-library-triage5/run-host-test.ps1 复制。新增 -HostExe（隔离 Debug）、-GameRoot（新路径冷启副本）、
# -CloseAtSec（加载期按秒关闭）、-CloseAfterEmbedMs（嵌入检测后再等 N ms 关闭）。
# H1.87.37 部分样本升级复测：真实 H 安装版 + library5 隔离副本/data/home。
# 支持多时点采样、子窗裁切 OCR、真实点击/按键/滚轮；只读 H 安装 exe，数据全部隔离。
param(
    [Parameter(Mandatory = $true)][string]$Key,
    [double]$ObserveAfterHostSec = -1,
    [double]$WaitSec = 40,
    [string]$SampleOffsets = '',
    [string]$ActionsJson = '',
    [string]$Tag = '',
    [int]$WaitFreeSec = 150,
    [switch]$MaximizeCenter,
    [string]$HostExe = '',
    [string]$GameRoot = '',
    [double]$CloseAtSec = -1,
    [double]$CloseAfterEmbedMs = -1,
    [double]$CloseOnFirstGameMs = -1,
    [double]$ObserveAfterCloseSec = 18,
    [switch]$KeepObserving,
    [string]$DirAuditRoot = ''
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$runnerRoot = 'H:\File\DeepSeek\gtbox-audit-20261223\'
$winProbePath = Join-Path $repoRoot 'tools\compat-triage\WinProbe.cs'
if (-not ('CompatTriage.WinProbe' -as [type])) { Add-Type -Path $winProbePath -ReferencedAssemblies @('System.Drawing.dll') }
if (-not ('CompatAspect.WinAspect' -as [type])) { Add-Type -Path (Join-Path $repoRoot 'tools\compat-aspect\WinAspect.cs') }
if (-not ('CompatTriage.InputNative' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
namespace CompatTriage {
    public static class InputNative {
        [DllImport("user32.dll")] public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
        [DllImport("user32.dll")] public static extern void mouse_event(uint dwFlags, int dx, int dy, int dwData, UIntPtr dwExtraInfo);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        public static void Key(byte vk, int holdMs) { keybd_event(vk, 0, 0, UIntPtr.Zero); System.Threading.Thread.Sleep(holdMs); keybd_event(vk, 0, 2, UIntPtr.Zero); }
        public static void Wheel(int delta) { mouse_event(0x0800, 0, 0, delta, UIntPtr.Zero); }
    }
}
'@
}
[void][CompatTriage.WinProbe]::SetProcessDPIAware()
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }
$utf8 = New-Object System.Text.UTF8Encoding($false)
$hExe = if ($HostExe) { [IO.Path]::GetFullPath($HostExe) } else { [IO.Path]::GetFullPath('H:\Game\Other\GTBox\GTBox.exe') }
$ocrExe = 'H:\File\DeepSeek\gtbox-compat-20261221\other\tools\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'
$samples = @{
    'genes'      = @{ relExe = 'GoG_V_0603.exe'; engine = 'generic'; engineName = '资料打进 exe 的游戏（暂不支持）'; title = 'Genes_of_Glory_v0.6.0.3_WINDOWS'; observe = 22.0 }
    'immortal'   = @{ relExe = 'AboveImmortalRealms.exe'; engine = 'unity'; engineName = 'Unity'; title = 'Above The Immortality Realm'; observe = 22.0 }
    'phereon'    = @{ relExe = 'PortalsOfPhereon.exe'; engine = 'unity'; engineName = 'Unity'; title = 'Portals Of Phereon'; observe = 22.0 }
    'phereon-nodoorstop' = @{ relExe = 'PortalsOfPhereon.exe'; engine = 'unity'; engineName = 'Unity'; title = 'Portals Of Phereon'; observe = 22.0 }
    'mother'     = @{ relExe = 'Mother Lessons Mitsuko.exe'; engine = 'unity'; engineName = 'Unity'; title = "Mother's_Lessons_v1.0（杂兵七夜汉化版本）"; observe = 22.0 }
    'lustvoyage' = @{ relExe = 'VoyageOfLust.exe'; engine = 'unity'; engineName = 'Unity'; title = 'The Lust Voyage v1.04'; observe = 22.0 }
    'unholy'     = @{ relExe = 'Game.exe'; engine = 'mz'; engineName = 'RPG Maker MZ'; title = '不洁圣女 Unholy maiden v1.08'; observe = 22.0 }
    'ntragent'   = @{ relExe = '全員寝取2―NTRエージェント.exe'; engine = 'mv'; engineName = 'RPG Maker MV'; title = '全員寝取2-NTRエージェント Ver26.08.21'; observe = 22.0 }
    'adelaide'   = @{ relExe = 'Adelaide Remake.exe'; engine = 'unity'; engineName = 'Unity'; title = 'Adelaide_Remake_v1.01'; observe = 22.0 }
    'tenants'    = @{ relExe = 'TenantsOfTheDead.exe'; engine = 'unity'; engineName = 'Unity'; title = 'Tenants_of_the_Dead_v1.08'; observe = 22.0 }
    'sakura'     = @{ relExe = 'Game.exe'; engine = 'mz'; engineName = 'RPG Maker MZ'; title = '樱子被夺走的故事 桜子寝取られ譚 Ver2.0'; observe = 22.0 }
    'sana'       = @{ relExe = 'Game.exe'; engine = 'mv'; engineName = 'RPG Maker MV'; title = 'Sana v1.2 / My Girlfriend Advanced to the Dancer Class'; observe = 22.0 }
    'seasons'    = @{ relExe = 'SeasonsOfLoss.exe'; engine = 'unity'; engineName = 'Unity'; title = 'Seasons of Loss'; observe = 22.0 }
    'adelaideinn'= @{ relExe = 'Adelaide Inn.exe'; engine = 'unity'; engineName = 'Unity'; title = 'Adelaide_Inn_v1.0'; observe = 22.0 }
    'hc3'        = @{ relExe = 'Game.exe'; engine = 'mv'; engineName = 'RPG Maker MV'; title = 'Henteria Chronicles 3 v20 part 1'; observe = 22.0 }
    'chona'      = @{ relExe = 'Chona.exe'; engine = 'unity'; engineName = 'Unity'; title = 'Chona'; observe = 22.0 }
    'ruralhome'  = @{ relExe = 'Rural Homecoming.exe'; engine = 'unity'; engineName = 'Unity'; title = 'The_Rural_Homecoming_v1.0'; observe = 22.0 }
    'seedwife'   = @{ relExe = 'SeedMyWife.exe'; engine = 'unity'; engineName = 'Unity'; title = 'Seed My Wife'; observe = 22.0 }
    'muichi'     = @{ relExe = 'Game.exe'; engine = 'mv'; engineName = 'RPG Maker MV'; title = '無知っ娘マオと堕落の街 Ver1.00'; observe = 22.0 }
    'campmom'    = @{ relExe = 'CampWithMomExtend.exe'; engine = 'unity'; engineName = 'Unity'; title = 'CampWithMomExtend'; observe = 22.0 }
    'christa'    = @{ relExe = 'ChristaAndTonyo.exe'; engine = 'unity'; engineName = 'Unity'; title = 'ChristaAndTonyo'; observe = 22.0 }
    'queen'      = @{ relExe = 'The Queen.exe'; engine = 'unity'; engineName = 'Unity'; title = 'The_Queen_v1.1'; observe = 22.0 }
    'rh2'        = @{ relExe = 'RuralHomecoming2.exe'; engine = 'unity'; engineName = 'Unity'; title = 'RH2-Win64-Release'; observe = 22.0 }
    'arrival'    = @{ relExe = 'ArrivaloftheGoddess.exe'; engine = 'unity'; engineName = 'Unity'; title = 'Arrival of the Goddess v1.05'; observe = 22.0 }
    'corrupting' = @{ relExe = 'Corrupting_your_Guild_Demo_0.3.exe'; engine = 'godot'; engineName = 'Godot'; title = 'Corrupting_your_Guild_Demo_0.3'; observe = 22.0 }
    'ivav'       = @{ relExe = 'IVAV2.exe'; engine = 'unity'; engineName = 'Unity'; title = '[SLG.官中] IVAV -2nd Girl-_Ver1.2.0'; observe = 22.0 }
    'tane'       = @{ relExe = 'Game.exe'; engine = 'mv'; engineName = 'RPG Maker MV'; title = '[RPG.官中] 种付勇者传2 官方中文版demo'; observe = 22.0 }
    'sachiko'    = @{ relExe = 'SachikoNoKoufukuron.exe'; engine = 'godot'; engineName = 'Godot'; title = "Sachiko's Theory of Happiness"; observe = 22.0 }
    'corruptingcold' = @{ relExe = 'Corrupting_your_Guild_Demo_0.3.exe'; engine = 'godot'; engineName = 'Godot'; title = 'Corrupting_your_Guild_Demo_0.3'; observe = 22.0 }
    'utw_kuro'   = @{ relExe = 'UTW_Gothic-Win64-Shipping.exe'; engine = 'generic'; engineName = '自定义/未识别引擎（通用文本）'; title = 'UTW Kuros Room 0.5.2 (Unreal Shipping)'; observe = 22.0 }
    'utw_zein'   = @{ relExe = 'UTW_Gothic-Win64-Shipping.exe'; engine = 'generic'; engineName = '自定义/未识别引擎（通用文本）'; title = 'UTW Zein Room (Unreal Shipping)'; observe = 22.0 }
}
if (-not $samples.ContainsKey($Key)) { throw "未知 Key：$Key" }
$s = $samples[$Key]
$gameDirOverride = $GameRoot   # PowerShell 变量大小写不敏感：先另存，避免下面 $gameRoot 赋值把 -GameRoot 参数覆盖
if ($ObserveAfterHostSec -lt 0) { $ObserveAfterHostSec = [double]$s.observe }
if (-not (Test-Path -LiteralPath $hExe)) { throw "H 安装版不存在：$hExe" }
if (-not (Test-Path -LiteralPath $ocrExe)) { throw "OcrRead.exe 不存在：$ocrExe" }
$gameRoot = Join-Path $runnerRoot "games\$Key"
if ($gameDirOverride) { $gameRoot = [IO.Path]::GetFullPath($gameDirOverride) }
$gameExe = Join-Path $gameRoot $s.relExe
if (-not (Test-Path -LiteralPath $gameExe)) { throw "隔离副本不存在：$gameExe" }
$gameRootSlash = [IO.Path]::GetFullPath($gameRoot).TrimEnd('\') + '\'
$tagSuffix = if ($Tag) { "-$Tag" } else { '' }
$dataDir = Join-Path $runnerRoot "data\$Key-h18745$tagSuffix"
$homeDir = Join-Path $runnerRoot "home\$Key-h18745$tagSuffix"
$evDir = Join-Path $runnerRoot "evidence\$Key-h18745$tagSuffix"

function Assert-OurPath([string]$p) {
    $full = [IO.Path]::GetFullPath($p)
    if (-not $full.StartsWith($runnerRoot, [StringComparison]::OrdinalIgnoreCase)) { throw "拒绝越界路径：$full" }
    return $full
}
function Write-Utf8([string]$path, [string]$text) {
    [void](New-Item -ItemType Directory -Force -Path (Split-Path -Parent $path))
    [IO.File]::WriteAllText($path, $text, $utf8)
}
function Save-Json([string]$path, $obj, [int]$depth = 50) { Write-Utf8 $path ((ConvertTo-Json -InputObject $obj -Depth $depth) + "`n") }
function Now-Str { (Get-Date).ToString('HH:mm:ss.fff') }
function Now-Iso { (Get-Date).ToString('o') }
$timeline = New-Object System.Collections.ArrayList
function Note([string]$m) { $line = "$(Now-Str) $m"; [void]$timeline.Add($line); Write-Host $line }
function Get-GameId([string]$exePath) {
    $norm = [IO.Path]::GetFullPath($exePath).TrimEnd('\', '/')
    $md5 = [Security.Cryptography.MD5]::Create()
    $hash = $md5.ComputeHash([Text.Encoding]::UTF8.GetBytes($norm.ToLowerInvariant()))
    return ([BitConverter]::ToString($hash) -replace '-', '').ToLowerInvariant()
}
function Get-WinText($w) {
    return ("hwnd={0} pid={1}({2}) vis={3} icon={4} zoomed={5} rect={6},{7},{8},{9} client={10}x{11} clientScreen={12},{13},{14},{15} class='{16}' title='{17}' parent={18}" -f `
        $w.hwnd, $w.pid, $w.process, $w.visible, $w.iconic, $w.zoomed, $w.rect[0], $w.rect[1], $w.rect[2], $w.rect[3], $w.client[2], $w.client[3], $w.clientScreen[0], $w.clientScreen[1], $w.clientScreen[2], $w.clientScreen[3], $w.cls, $w.title, $w.parent)
}
function Get-UiaElements([long]$Hwnd) {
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
        Start-Sleep -Milliseconds 150
    }
    return $false
}
function Invoke-Ocr([string]$Png, [string]$Lang) {
    if (-not (Test-Path -LiteralPath $Png)) { return @{ rc = -1; text = ''; raw = 'png missing'; boxes = @() } }
    $out = & $ocrExe $Png $Lang 2>&1 | Out-String
    $rc = $LASTEXITCODE
    $text = ''
    $boxes = @()
    foreach ($line in ($out -split "`r?`n")) {
        if ($line.StartsWith('TEXT=')) { $text = $line.Substring(5) }
        elseif ($line.StartsWith("BOX`t")) {
            $p = $line -split "`t"
            if ($p.Count -ge 6) { $boxes += [ordered]@{ x = [int]$p[1]; y = [int]$p[2]; w = [int]$p[3]; h = [int]$p[4]; text = ($p[5..($p.Count - 1)] -join ' ') } }
        }
    }
    return @{ rc = $rc; text = $text; raw = $out; boxes = @($boxes) }
}
function Get-AllProcesses {
    return @(Get-CimInstance Win32_Process | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine, CreationDate)
}
function Get-OurGameProcesses([object[]]$All) {
    return @($All | Where-Object { $_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($gameRootSlash, [StringComparison]::OrdinalIgnoreCase) })
}
function Get-HostWindow {
    $ws = @([CompatTriage.WinProbe]::WindowsOf($script:appPid) | Where-Object { $_.visible -and $_.title -like 'GTBox · *' })
    return ($ws | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1)
}
function Convert-Aspect($w) {
    return [ordered]@{ hwnd = $w.hwnd; hwndValue = $w.hwndValue; pid = $w.pid; cls = $w.cls; title = $w.title; visible = $w.visible; topLevel = $w.topLevel; depth = $w.depth; parent = $w.parent; owner = $w.owner; style = $w.style; rect = @($w.rect); client = @($w.client); clientOrigin = @($w.clientOrigin) }
}
function Save-Stage([string]$stage, [string]$langTag = 'zh-Hans-CN') {
    $hw = Get-HostWindow
    if (-not $hw) { Note "[$stage] 宿主窗口不存在"; return $null }
    $hHwnd = [IntPtr]$hw.hwndValue
    $allProc = @(Get-AllProcesses)
    $live = @(Get-OurGameProcesses $allProc)
    $stageRec = [ordered]@{
        stage = $stage; at = (Now-Iso); elapsedSec = [math]::Round($script:sw.Elapsed.TotalSeconds, 2)
        host = $hw; hostDescendants = @([CompatAspect.WinAspect]::Descendants([long]$hw.hwndValue)); liveGamePids = @($live | ForEach-Object { [int]$_.ProcessId })
        gameWindows = @(); foreground = [CompatTriage.WinProbe]::Hex([CompatTriage.WinProbe]::GetForegroundWindow())
        screenshot = ''; pixels = $null; ocr = [ordered]@{}; procStats = @(); foreignGtbox = @(); foregroundAtStage = $null
    }
    $fgStage = [CompatTriage.WinProbe]::Info([CompatTriage.WinProbe]::GetForegroundWindow(), $true)
    $stageRec.foregroundAtStage = [ordered]@{ pid = $fgStage.pid; process = $fgStage.process; title = $fgStage.title }
    $stageRec.foreignGtbox = @($allProc | Where-Object { $_.Name -ieq 'GTBox.exe' -and [int]$_.ProcessId -ne $script:appPid } | ForEach-Object { [ordered]@{ pid = [int]$_.ProcessId; path = $_.ExecutablePath } })
    foreach ($spid in (@($script:appPid) + @($live | ForEach-Object { [int]$_.ProcessId }))) {
        $gpObj = Get-Process -Id $spid -ErrorAction SilentlyContinue
        if ($gpObj) { $stageRec.procStats += [ordered]@{ pid = $spid; name = $gpObj.ProcessName; responding = $gpObj.Responding; cpuSec = [math]::Round([double]$gpObj.CPU, 2); workingSetMB = [math]::Round([double]$gpObj.WorkingSet64 / 1MB, 1); privateMB = [math]::Round([double]$gpObj.PrivateMemorySize64 / 1MB, 1); threads = $gpObj.Threads.Count; handles = $gpObj.HandleCount } }
    }
    Note ("  [$stage] procStats=" + (($stageRec.procStats | ForEach-Object { "$($_.name)#$($_.pid):responding=$($_.responding),cpu=$($_.cpuSec)s,ws=$($_.workingSetMB)MB,priv=$($_.privateMB)MB,threads=$($_.threads)" }) -join ' | ') + " fgStage=$($stageRec.foregroundAtStage.process)#$($stageRec.foregroundAtStage.pid) foreignGtbox=$($stageRec.foreignGtbox.Count)")
    foreach ($lp in $live) { $stageRec.gameWindows += [ordered]@{ pid = [int]$lp.ProcessId; tree = @([CompatAspect.WinAspect]::AllOfPid([int]$lp.ProcessId) | ForEach-Object { Convert-Aspect $_ }) } }
    Save-Json (Join-Path $evDir ("03-" + $stage + ".geometry.json")) $stageRec
    $png = Join-Path $evDir ("03-" + $stage + ".png")
    if ([CompatTriage.WinProbe]::Capture($hHwnd, $png, $true)) {
        $stageRec.screenshot = $png
        $stageRec.pixels = [CompatTriage.WinProbe]::Stats($png)
        foreach ($lang in @('zh-Hans-CN', 'en-US')) {
            $suffix = if ($lang -eq 'zh-Hans-CN') { 'zh' } else { 'en' }
            $oc = Invoke-Ocr $png $lang
            Write-Utf8 (Join-Path $evDir ("03-" + $stage + "." + $suffix + ".ocr.txt")) $oc.raw
            $stageRec.ocr[$suffix] = [ordered]@{ lang = $lang; rc = $oc.rc; text = $oc.text; boxes = @($oc.boxes) }
        }
        Note ("[$stage] t+{0:0.00}s host rect={1} client={2} px={3}x{4} meanLuma={5} stdLuma={6} darkRatio={7} nearWhite={8} colors={9}" -f $script:sw.Elapsed.TotalSeconds, ($hw.rect -join ','), ($hw.client -join 'x'), $stageRec.pixels.width, $stageRec.pixels.height, $stageRec.pixels.meanLuma, $stageRec.pixels.stdLuma, $stageRec.pixels.darkRatio, $stageRec.pixels.nearWhiteRatio, $stageRec.pixels.distinctColors)
        Note ("[$stage] OCR-zh(len={0})={1}" -f $stageRec.ocr.zh.text.Length, $stageRec.ocr.zh.text)
        Note ("[$stage] OCR-en(len={0})={1}" -f $stageRec.ocr.en.text.Length, $stageRec.ocr.en.text)
        try {
            $kidsNow = @($stageRec.hostDescendants | Where-Object { $_.visible -and $_.pid -ne $script:appPid -and $_.rect[2] -gt 150 -and $_.rect[3] -gt 100 -and $_.cls -notin @('Static', 'Chrome_WidgetWin_0', 'Chrome_WidgetHostHWND', 'IME') } | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true })
            if ($kidsNow.Count -gt 0) {
                $k = $kidsNow[0]
                $hr = @($hw.rect)
                $cr = @($k.rect)
                $embW = [ordered]@{ hwnd = $k.hwnd; pid = $k.pid; cls = $k.cls; title = $k.title; rect = $cr; client = @($k.client); relLeft = ($cr[0] - $hr[0]); relTop = ($cr[1] - $hr[1]); relRight = ($hr[0] + $hr[2] - ($cr[0] + $cr[2])); relBottom = ($hr[1] + $hr[3] - ($cr[1] + $cr[3])); winAspect = [math]::Round($cr[2] / [math]::Max(1, $cr[3]), 4); clientAspect = [math]::Round($k.client[0] / [math]::Max(1, $k.client[1]), 4) }
                $stageRec['embeddedGame'] = $embW
                $gp = Join-Path $evDir ("03-" + $stage + "-game.png")
                if ([CompatTriage.WinProbe]::CaptureWindowRect($hHwnd, $cr[0], $cr[1], $cr[2], $cr[3], $gp)) {
                    $gpix = [CompatTriage.WinProbe]::Stats($gp)
                    $stageRec['gamePixels'] = $gpix
                    $gocr = Invoke-Ocr $gp 'zh-Hans-CN'
                    Write-Utf8 (Join-Path $evDir ("03-" + $stage + "-game.zh.ocr.txt")) $gocr.raw
                    $stageRec['gameOcr'] = $gocr
                    Note ("[$stage] 子窗 {0} cls={1} title='{2}' rect={3} client={4}x{5} winAspect={6} relL/T/R/B={7}/{8}/{9}/{10} px meanLuma={11} stdLuma={12} dark={13} white={14} colors={15}" -f $k.hwnd, $k.cls, $k.title, ($cr -join ','), $k.client[0], $k.client[1], $embW.winAspect, $embW.relLeft, $embW.relTop, $embW.relRight, $embW.relBottom, $gpix.meanLuma, $gpix.stdLuma, $gpix.darkRatio, $gpix.nearWhiteRatio, $gpix.distinctColors)
                    Note ("[$stage] 子窗OCR(len={0})={1}" -f $gocr.text.Length, $gocr.text)
                }
            }
        } catch { Note ("[$stage] 子窗裁切分析异常：" + $_.Exception.Message) }
    } else { Note "[$stage] 宿主截图失败" }
    $rel = @($stageRec.hostDescendants | Where-Object { $_.cls -in @('TTVPWindowForm', 'TScrollBox', 'TApplication', 'Static', 'Chrome_RenderWidgetHostHWND', 'Chrome_WidgetWin_0') -and $_.visible })
    foreach ($d in $rel) {
        $line = "  [$stage] hostdesc " + $d.Line()
        Note $line
        $script:allShortLines += $line
    }
    return $stageRec
}
function Copy-GtLogs([string]$label) {
    $logs = @(Get-ChildItem -LiteralPath (Join-Path $dataDir 'logs') -Filter *.log -ErrorAction SilentlyContinue | Sort-Object LastWriteTime)
    if ($logs.Count -eq 0) { return }
    $dst = Join-Path $evDir 'data-logs'
    [void](New-Item -ItemType Directory -Force -Path $dst)
    foreach ($lf in $logs) { Copy-Item -LiteralPath $lf.FullName -Destination (Join-Path $dst $lf.Name) -Force }
    $allText = ($logs | ForEach-Object { Get-Content -LiteralPath $_.FullName -Encoding UTF8 -Raw }) -join "`n"
    Write-Utf8 (Join-Path $evDir ("gtbox-$label.log")) $allText
}

# ---- 严格隔离的数据/环境（全部从零构造，不含 H 真实数据）----
if (Test-Path -LiteralPath $evDir) { Remove-Item -LiteralPath (Assert-OurPath $evDir) -Recurse -Force }
if (Test-Path -LiteralPath $dataDir) { Remove-Item -LiteralPath (Assert-OurPath $dataDir) -Recurse -Force }
if (Test-Path -LiteralPath $homeDir) { Remove-Item -LiteralPath (Assert-OurPath $homeDir) -Recurse -Force }
foreach ($d in @('backups', 'covers', 'games', 'logs', 'projects', 'save-backups', 'save-edits', 'tmp')) { [void](New-Item -ItemType Directory -Force -Path (Join-Path $dataDir $d)) }
[void](New-Item -ItemType Directory -Force -Path $evDir)
$envMap = @{ APPDATA = (Join-Path $homeDir 'AppData\Roaming'); LOCALAPPDATA = (Join-Path $homeDir 'AppData\Local'); TEMP = (Join-Path $homeDir 'Temp'); TMP = (Join-Path $homeDir 'Temp'); USERPROFILE = $homeDir }
foreach ($k in @($envMap.APPDATA, $envMap.LOCALAPPDATA, $envMap.TEMP)) { [void](New-Item -ItemType Directory -Force -Path $k) }
$settings = [ordered]@{
    Version = 1; SourceLang = 'ja'; TargetLang = 'zh-CN'; ProviderId = 'echo'
    Concurrency = 1; BatchOverride = 1; TimeoutSeconds = 10
    AutoCoverOnLaunch = $false; AutoBackupBeforePatch = $false
    UpdateAutoCheck = $false; UpdateFeedUrl = ''
    SettingsSchema = 1
    EmbedLaunchMode = 'follow'; EmbedFixedWidth = 1280; EmbedFixedHeight = 720
    EmbedDesignAspect = 'auto'; EmbedAspect = 'fit'; EmbedAutoRelayout = $true
    EmbedFixDpiScaling = $true; EmbedHideSystemCursor = $true
    EmbedCalibrationOffsetX = 0; EmbedCalibrationOffsetY = 0; EmbedCalibrationScalePercent = 100
    HostOverlayGuideNeverShow = $true; HostOverlayAutoFade = $false
    WindowWidth = 1320; WindowHeight = 840
    AllowIl2CppAutoInstall = $false; InstallRuntimePlugin = $false
    Providers = @([ordered]@{ Id = 'echo'; Enabled = $true; BaseUrl = ''; MaxCharsPerRequest = 5000; RequestsPerSecond = 100 })
}
Save-Json (Join-Path $dataDir 'settings.json') $settings 12
Write-Utf8 (Join-Path $dataDir 'glossary.json') '[]'
Write-Utf8 (Join-Path $dataDir 'tags.json') '[]'
$entry = [ordered]@{
    Id = (Get-GameId $gameExe); ExePath = $gameExe; RootDir = $gameRoot
    EngineId = $s.engine; EngineName = $s.engineName; Title = $s.title
    TitleTranslated = ''; CoverPath = ''; AddedAt = 1797800000000; LastLaunchAt = 0
    Notes = 'compat-verify-18722 isolated copy'; Favorite = $false; Hidden = $false; RunInJapanese = $false; TagIds = @()
}
Save-Json (Join-Path $dataDir 'library.json') @($entry) 12

$script:appPid = 0
$script:sw = [Diagnostics.Stopwatch]::new()
$script:allShortLines = @()
$script:dirBeforeSnapshot = $null
if ($DirAuditRoot -and (Test-Path -LiteralPath $DirAuditRoot)) {
    try { $script:dirBeforeSnapshot = @(Get-ChildItem -LiteralPath $DirAuditRoot -Recurse -File -Force -ErrorAction SilentlyContinue | ForEach-Object { [pscustomobject]@{ rel = $_.FullName.Substring(([IO.Path]::GetFullPath($DirAuditRoot)).TrimEnd('\').Length + 1); len = $_.Length; ticks = $_.LastWriteTimeUtc.Ticks } }) } catch { }
}
$script:preUtwPids = @(Get-CimInstance Win32_Process | Where-Object { $_.Name -match '^UTW_Gothic' } | ForEach-Object { [int]$_.ProcessId })
$rec = [ordered]@{
    verifier = 'library-triage5-h18727'; key = $Key; title = $s.title; engine = $s.engine; at = (Now-Iso)
    requestedExe = $hExe; appExe = $hExe; gameExe = $gameExe; gameRoot = $gameRoot; dataDir = $dataDir; homeDir = $homeDir; observeAfterHostSec = $ObserveAfterHostSec
    hBefore = $null; runtimeProcess = $null; appPid = $null; preexistingGtbox = @(); main = $null; clickedInjectRun = $false
    stages = [ordered]@{}; hostWindowsSeen = @(); hiddenTopWindows = @(); processes = @(); gameProcessCounts = @(); embedded = $null; timeline = @(); close = [ordered]@{}; after = [ordered]@{}; finally = [ordered]@{}; error = ''; status = 'pending'
}
$app = $null; $main = $null
$procTrack = @{}
$seenHostSigs = @{}
$seenHidden = @{}
$script:aspectSigs = @{}
try {
    # 严格无并发：启动前等待所有 GTBox.exe（H 或其它子任务副本）归零；运行中出现的其它 GTBox 记入证据，绝不终止它们。
    $allBefore = @(Get-AllProcesses)
    $swFree = [Diagnostics.Stopwatch]::StartNew()
    while (@($allBefore | Where-Object { $_.Name -ieq 'GTBox.exe' }).Count -gt 0 -and $swFree.Elapsed.TotalSeconds -lt $WaitFreeSec) {
        Start-Sleep -Milliseconds 2000
        $allBefore = @(Get-AllProcesses)
    }
    $rec.waitedForFreeSec = [math]::Round($swFree.Elapsed.TotalSeconds, 1)
    $existing = @($allBefore | Where-Object { $_.Name -ieq 'GTBox.exe' })
    $rec.preexistingGtbox = @($existing | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine)
    if ($existing.Count -gt 0) { throw "检测到已有 GTBox.exe 进程，为防串扰中止：$($existing.ProcessId -join ',')" }
    $rec.otherVisibleAppsBefore = @($allBefore | Where-Object { $_.Name -match 'PortalsOfPhereon|VoyageOfLust|Mother Lessons|LonaRPG|Sunmeadow|msedgewebview2' } | Select-Object ProcessId, Name, ExecutablePath)
    $hInfo = Get-Item -LiteralPath $hExe
    $hHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $hExe).Hash
    $rec.hBefore = [ordered]@{ path = $hExe; length = $hInfo.Length; lastWriteTime = $hInfo.LastWriteTime.ToString('o'); fileVersion = $hInfo.VersionInfo.FileVersion; productVersion = $hInfo.VersionInfo.ProductVersion; sha256 = $hHash }
    Note "验收 H 安装版：$hExe | ProductVersion=$($hInfo.VersionInfo.ProductVersion) | FileVersion=$($hInfo.VersionInfo.FileVersion) | SHA256=$hHash"
    Save-Json (Join-Path $evDir '00-executable.json') $rec.hBefore
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $hExe
    $psi.WorkingDirectory = Split-Path -Parent $hExe
    $psi.UseShellExecute = $false
    $psi.EnvironmentVariables['GTBOX_DATA_DIR'] = $dataDir
    foreach ($k in $envMap.Keys) { $psi.EnvironmentVariables[$k] = [string]$envMap[$k] }
    $app = [System.Diagnostics.Process]::Start($psi)
    $script:appPid = $app.Id
    $rec.appPid = $script:appPid
    Start-Sleep -Milliseconds 250
    $rt = @((Get-AllProcesses) | Where-Object { [int]$_.ProcessId -eq $script:appPid } | Select-Object -First 1)
    if (-not $rt) { throw "启动后找不到 PID=$($script:appPid) 的进程" }
    $rtPath = [IO.Path]::GetFullPath([string]$rt.ExecutablePath)
    $rtHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $rtPath).Hash
    $rec.runtimeProcess = [ordered]@{ pid = [int]$rt.ProcessId; ppid = [int]$rt.ParentProcessId; path = $rt.ExecutablePath; cmd = $rt.CommandLine; sha256 = $rtHash; pathIsHInstall = ($rtPath -ieq $hExe); hashMatchesH = ($rtHash -eq $hHash) }
    Save-Json (Join-Path $evDir '00-runtime-process.json') $rec.runtimeProcess
    Note "实际启动进程 PID=$($script:appPid) path='$($rt.ExecutablePath)' sha256=$rtHash pathIsHInstall=$($rtPath -ieq $hExe) data=$dataDir APPDATA=$($envMap.APPDATA) TEMP=$($envMap.TEMP)"
    if ($rtPath -ine $hExe -or $rtHash -ne $hHash) { throw "实际运行 exe 不是 H 安装版！path=$rtPath" }
    $swApp = [Diagnostics.Stopwatch]::StartNew()
    while ($swApp.Elapsed.TotalSeconds -lt 40) {
        if ($app.HasExited) { break }
        $ws = @([CompatTriage.WinProbe]::WindowsOf($script:appPid) | Where-Object { $_.visible -and $_.rect[2] -gt 400 -and $_.rect[3] -gt 250 -and $_.title -notlike 'GTBox · *' -and $_.title -ne 'GTBox 覆盖层' })
        $m = $ws | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1
        if ($m) { $main = $m; break }
        Start-Sleep -Milliseconds 250
    }
    if (-not $main) { throw "未等到 GTBox 主窗口（appExited=$($app.HasExited)）" }
    $rec.main = $main
    Note ("主窗出现 t+{0:0.0}s：{1}" -f $swApp.Elapsed.TotalSeconds, (Get-WinText $main))
    Start-Sleep -Milliseconds 2200
    $mainButtons = @(Get-UiaElements $main.hwndValue | Where-Object { $_.type -eq 'Button' -and $_.name } | ForEach-Object { $_.name })
    Save-Json (Join-Path $evDir '00-main-buttons.json') $mainButtons
    Note ("主窗按钮：" + ($mainButtons -join ' | '))
    [void][CompatTriage.WinProbe]::Capture([IntPtr]$main.hwndValue, (Join-Path $evDir '00-main.png'), $true)
    $clicked = Invoke-UiaButton $main.hwndValue '注入运行' 8
    $rec.clickedInjectRun = $clicked
    Note "UIA 点击「注入运行」=$clicked"
    if (-not $clicked) { throw ('未找到/点中「注入运行」；按钮：' + ($mainButtons -join ' | ')) }
    function Get-ActionPoint($act, $hwAct, $allProc) {
        $fx = if ($null -ne $act.x) { [double]$act.x } else { 0.5 }
        $fy = if ($null -ne $act.y) { [double]$act.y } else { 0.5 }
        $res = @{ x = 0; y = 0; desc = '' }
        if ($act.target -eq 'game') {
            $gw = $null
            if ($hwAct) {
                $gw = @([CompatAspect.WinAspect]::Descendants([long]$hwAct.hwndValue) | Where-Object { $_.visible -and $_.rect[2] -gt 150 -and $_.rect[3] -gt 100 -and $_.pid -ne $script:appPid -and $_.cls -notin @('Static', 'Chrome_WidgetWin_0', 'Chrome_WidgetHostHWND', 'IME') } | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1)
            }
            if (-not $gw) {
                $gpid = @($allProc | Where-Object { $_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($gameRootSlash, [StringComparison]::OrdinalIgnoreCase) } | Select-Object -First 1)
                if ($gpid) { $gw = @([CompatAspect.WinAspect]::AllOfPid([int]$gpid.ProcessId) | Where-Object { $_.visible -and $_.rect[2] -gt 150 -and $_.rect[3] -gt 100 -and $_.cls -ne 'TApplication' } | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1) }
            }
            if ($gw) { $res.x = [int]($gw.rect[0] + $fx * $gw.rect[2]); $res.y = [int]($gw.rect[1] + $fy * $gw.rect[3]); $res.desc = "game:$($gw.cls) fx=$fx fy=$fy rect=$($gw.rect -join ',')" }
        } else {
            if ($hwAct) { $hr2 = @($hwAct.clientScreen); $res.x = [int]($hr2[0] + $fx * $hr2[2]); $res.y = [int]($hr2[1] + $fy * $hr2[3]); $res.desc = "host:client fx=$fx fy=$fy clientScreen=$($hr2 -join ',')" }
        }
        return $res
    }
    $script:sw.Restart()
    if (-not $SampleOffsets) { $SampleOffsets = [string]$ObserveAfterHostSec }
    $offsets = @($SampleOffsets -split ',' | ForEach-Object { [double]$_.Trim() } | Sort-Object -Unique)
    $actions = @()
    if ($ActionsJson) { foreach ($x in (ConvertFrom-Json -InputObject $ActionsJson)) { $actions += $x } }
    $script:sampleIdx = 0; $script:actionIdx = 0
    $rcActions = @()
    $hostSeen = $null; $hostAt = -1.0; $obsAt = -1.0; $observed = $false
    $done = $false
    $script:closeArmed = $false; $script:closeDue = 0.0; $script:procCloseArmed = $false; $script:procCloseDue = 0.0
    while ($script:sw.Elapsed.TotalSeconds -lt $WaitSec -and -not $done) {
        $swNow = $script:sw.Elapsed.TotalSeconds
        $allProc = @(Get-AllProcesses)
        # ---- 进程追踪（含瞬时 launcher 父进程）----
        $liveGame = @(Get-OurGameProcesses $allProc)
        foreach ($gp in $liveGame) {
            $id = [int]$gp.ProcessId
            if (-not $procTrack.ContainsKey($id)) {
                $procTrack[$id] = [ordered]@{ pid = $id; ppid = [int]$gp.ParentProcessId; name = $gp.Name; path = $gp.ExecutablePath; cmd = $gp.CommandLine; created = ([string]$gp.CreationDate); firstSeenSec = [math]::Round($swNow, 2); lastSeenSec = [math]::Round($swNow, 2) }
                Note ("t+{0:0.00}s 游戏/启动器进程出现：PID={1} parent={2} name='{3}' path='{4}' cmd='{5}'" -f $swNow, $id, $gp.ParentProcessId, $gp.Name, $gp.ExecutablePath, $gp.CommandLine)
            } else { $procTrack[$id].lastSeenSec = [math]::Round($swNow, 2) }
        }
        $liveIds = @($liveGame | ForEach-Object { [int]$_.ProcessId })
        if (-not $script:procCloseArmed -and $CloseOnFirstGameMs -ge 0 -and $procTrack.Count -gt 0) { $script:procCloseArmed = $true; $script:procCloseDue = $swNow + $CloseOnFirstGameMs / 1000.0; Note ("关闭计划：首次看到游戏进程后再等 {0}ms（约 t+{1:0.00}s）关闭宿主" -f $CloseOnFirstGameMs, $script:procCloseDue) }
        $rec.gameProcessCounts += [ordered]@{ t = [math]::Round($swNow, 2); pids = $liveIds }
        # ---- GTBox 顶层窗口/覆盖层 ----
        $gtWins = @([CompatTriage.WinProbe]::WindowsOf($script:appPid))
        foreach ($w in $gtWins) {
            if ($w.title -eq 'GTBox 覆盖层') {
                $keyH = "overlay|$($w.hwnd)"
                if (-not $seenHidden.ContainsKey($keyH)) { $seenHidden[$keyH] = $true; $rec.hiddenTopWindows += [ordered]@{ t = [math]::Round($swNow, 2); kind = 'overlay'; window = $w }; Note ("t+{0:0.00}s 覆盖层：{1}" -f $swNow, (Get-WinText $w)) }
                continue
            }
            if ($w.title -notlike 'GTBox · *') { continue }
            $sig = "$($w.hwnd)|$($w.title)|$($w.cls)|$($w.rect -join ',')"
            if (-not $seenHostSigs.ContainsKey($sig)) {
                $seenHostSigs[$sig] = $true
                $rec.hostWindowsSeen += [ordered]@{ atSec = [math]::Round($swNow, 2); window = $w }
                Note ("t+{0:0.00}s GTBox 宿主顶层窗口：{1}" -f $swNow, (Get-WinText $w))
            }
            if ($w.visible -and $w.title -like 'GTBox · *' -and -not $hostSeen) { $hostSeen = $w; $hostAt = $swNow; $rec.host = $w; Note ("宿主窗口出现 t+{0:0.00}s hwnd={1}" -f $hostAt, $w.hwnd) }
        }
        # ---- 游戏自己窗口树变化（接管前）----
        foreach ($id in $liveIds) {
            $aw = @([CompatAspect.WinAspect]::AllOfPid($id))
            $sigA = (($aw | Where-Object { $_.cls -match 'TTVPWindowForm|TApplication|TScrollBox|TTVPMainForm' -or $_.visible } | ForEach-Object { "$($_.hwnd)|$($_.cls)|$($_.title)|$($_.visible)|$($_.topLevel)|$($_.parent)|$($_.rect -join ',')|$($_.client -join 'x')" }) -join ';')
            if (-not $script:aspectSigs.ContainsKey($id)) { $script:aspectSigs[$id] = '' }
            if ($script:aspectSigs[$id] -ne $sigA) {
                $script:aspectSigs[$id] = $sigA
                $lines = @($aw | Where-Object { $_.cls -in @('TTVPWindowForm', 'TScrollBox', 'TApplication', 'TTVPMainForm') -or ($_.visible -and $_.rect[2] -gt 120) } | ForEach-Object { $_.Line() })
                $rec.stages["tree-$([guid]::NewGuid().ToString('N').Substring(0,6))"] = [ordered]@{ atSec = [math]::Round($swNow, 2); pid = $id; lines = $lines }
                Note ("t+{0:0.00}s 游戏 PID={1} 窗口树变化：" -f $swNow, $id)
                foreach ($ln in $lines) { Note ("    " + $ln) }
            }
        }
        # ---- 宿主嵌入检测（host 的子孙窗口，含跨进程 reparent）----
        if ($hostSeen -and -not $rec.embedded) {
            $kids = @([CompatAspect.WinAspect]::Descendants([long]$hostSeen.hwndValue) | Where-Object { $_.visible -and $_.rect[2] -gt 150 -and $_.rect[3] -gt 100 -and $_.pid -ne $script:appPid -and $_.cls -notin @('Static', 'Chrome_WidgetWin_0', 'Chrome_RenderWidgetHostHWND', 'Intermediate D3D Window') })
            $real = @($kids | Where-Object { $_.cls -in @('TTVPWindowForm', 'TScrollBox') })
            $gameEmbed = $null
            if ($real.Count -gt 0) { $gameEmbed = $real | Where-Object cls -eq 'TTVPWindowForm' | Select-Object -First 1; if (-not $gameEmbed) { $gameEmbed = $real[0] } }
            if (-not $gameEmbed) { $otherKids = @($kids | Where-Object { $_.pid -in $liveIds }); if ($otherKids.Count -gt 0) { $gameEmbed = $otherKids[0] } }
            if ($gameEmbed) {
                $rec.embedded = [ordered]@{ atSec = [math]::Round($swNow, 2); window = $gameEmbed }
                Note ("t+{0:0.00}s 宿主内出现游戏子窗口：{1}" -f $swNow, $gameEmbed.Line())
                if ($CloseAfterEmbedMs -ge 0 -and -not $script:closeArmed) { $script:closeArmed = $true; $script:closeDue = $swNow + $CloseAfterEmbedMs / 1000.0; Note ("关闭计划：嵌入检测后再等 {0}ms（约 t+{1:0.00}s）关闭宿主" -f $CloseAfterEmbedMs, $script:closeDue) }
            }
        }
        if (-not $done -and $CloseAtSec -ge 0 -and $swNow -ge $CloseAtSec) { $done = $true; Note ("关闭计划：到达 t+{0:0.00}s 关闭宿主（加载期）" -f $swNow) }
        if (-not $done -and $script:procCloseArmed -and $swNow -ge $script:procCloseDue) { $done = $true; Note ("关闭计划：首次见进程后到时 t+{0:0.00}s 关闭宿主（启动中）" -f $swNow) }
        if (-not $done -and $script:closeArmed -and $swNow -ge $script:closeDue) { $done = $true; Note ("关闭计划：嵌入后到时 t+{0:0.00}s 关闭宿主" -f $swNow) }
        # ---- 真实交互动作（点击/按键/滚轮，仅作用于本次隔离宿主/副本）----
        while ($script:actionIdx -lt $actions.Count -and $swNow -ge [double]$actions[$script:actionIdx].atSec) {
            $a = $actions[$script:actionIdx]; $script:actionIdx++
            $ar = [ordered]@{ atSec = [math]::Round($swNow, 2); plannedAtSec = [double]$a.atSec; type = [string]$a.type; target = [string]$a.target; param = ''; dispatched = $false; detail = ''; foregroundBefore = ''; foregroundAfter = '' }
            try {
                $hwAct = Get-HostWindow
                if ($hwAct) { [void][CompatTriage.WinProbe]::ActivateWindow([IntPtr]$hwAct.hwndValue); Start-Sleep -Milliseconds 450 }
                $fg0 = [CompatTriage.WinProbe]::GetForegroundWindow()
                $ar.foregroundBefore = [CompatTriage.WinProbe]::Hex($fg0)
                if ($a.type -eq 'key') {
                    $kn = ([string]$a.key).ToUpperInvariant()
                    $vkMap = @{ ENTER = 13; RETURN = 13; SPACE = 32; ESC = 27; ESCAPE = 27; DOWN = 40; UP = 38; LEFT = 37; RIGHT = 39; TAB = 9; Z = 90; X = 88; A = 65; S = 83; D = 68; W = 87; CTRL = 17; ALT = 18; SHIFT = 16; BACK = 8 }
                    $vk = if ($vkMap.ContainsKey($kn)) { [byte]$vkMap[$kn] } else { [byte][Convert]::ToInt32($kn, 16) }
                    $hold = if ($null -ne $a.holdMs) { [int]$a.holdMs } else { 90 }
                    $rep = if ($null -ne $a.repeat) { [int]$a.repeat } else { 1 }
                    for ($ri = 0; $ri -lt $rep; $ri++) { [CompatTriage.InputNative]::Key($vk, $hold); Start-Sleep -Milliseconds 200 }
                    $ar.dispatched = $true; $ar.param = $kn; $ar.detail = "key=$kn vk=$vk holdMs=$hold repeat=$rep"
                } else {
                    $pt = Get-ActionPoint $a $hwAct $allProc
                    if ($pt.x -gt 0 -and $pt.y -gt 0) {
                        [void][CompatTriage.InputNative]::SetCursorPos($pt.x, $pt.y); Start-Sleep -Milliseconds 180
                        if ($a.type -eq 'click') {
                            [CompatTriage.WinProbe]::RealClick($pt.x, $pt.y); $ar.dispatched = $true
                            $ar.param = "$($pt.x),$($pt.y)"; $ar.detail = "click x=$($pt.x) y=$($pt.y) $($pt.desc)"
                        } elseif ($a.type -eq 'wheel') {
                            $delta = if ($null -ne $a.delta) { [int]$a.delta } else { -120 }
                            $rep = if ($null -ne $a.repeat) { [int]$a.repeat } else { 1 }
                            for ($ri = 0; $ri -lt $rep; $ri++) { [CompatTriage.InputNative]::Wheel($delta); Start-Sleep -Milliseconds 140 }
                            $ar.dispatched = $true; $ar.param = "wheel:$delta x$rep"; $ar.detail = "wheel delta=$delta repeat=$rep at $($pt.x),$($pt.y) $($pt.desc)"
                        }
                    } else { $ar.detail = '未找到目标点' }
                }
                Start-Sleep -Milliseconds 250
                $ar.foregroundAfter = [CompatTriage.WinProbe]::Hex([CompatTriage.WinProbe]::GetForegroundWindow())
            } catch { $ar.detail += ' EX:' + $_.Exception.Message }
            $rcActions += $ar
            Note ("ACTION t+{0:0.00}s type={1} param={2} dispatched={3} fg {4}->{5} {6}" -f $swNow, $ar.type, $ar.param, $ar.dispatched, $ar.foregroundBefore, $ar.foregroundAfter, $ar.detail)
        }
        # ---- 多时点观察 ----
        if ($hostSeen -and $script:sampleIdx -lt $offsets.Count -and $swNow -ge $offsets[$script:sampleIdx]) {
            $off = $offsets[$script:sampleIdx]; $script:sampleIdx++
            $stName = ('t{0}' -f $off)
            $st = Save-Stage $stName 'zh-Hans-CN'
            $rec.stages[$stName] = [ordered]@{ atSec = [math]::Round($swNow, 2); record = $st }
            $observed = $true; $obsAt = $swNow
            $rec.observedAtSec = [math]::Round($swNow, 2)
            if ($script:sampleIdx -ge $offsets.Count) { $done = $true }
        }
        Start-Sleep -Milliseconds 120
    }
    $rec.actions = @($rcActions)
    $rec.timeline = @($timeline)
    $rec.processes = @($procTrack.Values | Sort-Object firstSeenSec)
    $rec.wait = [ordered]@{ elapsedSec = [math]::Round($script:sw.Elapsed.TotalSeconds, 2); hostAtSec = [math]::Round($hostAt, 2); observedAtSec = if ($observed) { [math]::Round($obsAt, 2) } else { -1 }; observed = $observed }
    $rec.status = if ($observed -and $hostSeen) { 'observed' } else { 'not-observed' }
    Save-Json (Join-Path $evDir '03-processes.json') $rec.processes
    $logsNow = @(Get-ChildItem -LiteralPath (Join-Path $dataDir 'logs') -Filter *.log -ErrorAction SilentlyContinue)
    if ($logsNow.Count -gt 0) {
        $fullNow = ($logsNow | ForEach-Object { Get-Content -LiteralPath $_.FullName -Encoding UTF8 -Raw }) -join "`n"
        $keyLines = @($fullNow -split "`r?`n" | Where-Object { $_ -match '启动器追踪|接管为会话|重试启动|启动器 PID|已接管|锁定|等不到|启动失败|游戏启动后|\[接管检查\]|嵌入|宽高比|父窗口|游戏进程已退出|已结束游戏|清理本次|未响应关闭|原生窗口|静态服务|覆盖层|错误|失败|异常|警告|WARN|ERROR|FATAL' })
        $rec.logKeyLines = $keyLines
        Note ("GTBox 日志关键行（关闭前）：`n" + ($keyLines -join "`n"))
    }
    Copy-GtLogs 'before-close'

    # ---- 关闭前快照 ----
    $allBeforeClose = @(Get-AllProcesses)
    $beforeProcs = @($allBeforeClose | Where-Object { [int]$_.ProcessId -eq $script:appPid -or ($_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($gameRootSlash, [StringComparison]::OrdinalIgnoreCase)) } | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine, CreationDate)
    Save-Json (Join-Path $evDir '04-before-close.processes.json') $beforeProcs
    $beforeWins = [ordered]@{ gtTop = @([CompatTriage.WinProbe]::WindowsOf($script:appPid) | Where-Object { $_.visible }); gamePids = @($beforeProcs | Where-Object { $_.ProcessId -ne $script:appPid } | ForEach-Object { [int]$_.ProcessId }) }
    Save-Json (Join-Path $evDir '04-before-close.windows.json') $beforeWins

    # ---- 关闭宿主（UIA「关闭」；不依赖 finally 清理）----
    $close = $rec.close
    $hBefore = Get-HostWindow
    $hostHwnds = @($rec.hostWindowsSeen | ForEach-Object { $_.window.hwndValue } | Select-Object -Unique)
    if ($hBefore) { $hostHwnds += $hBefore.hwndValue; $hostHwnds = @($hostHwnds | Select-Object -Unique) }
    $ourPidsBefore = @($beforeProcs | Where-Object { $_.ProcessId -ne $script:appPid } | ForEach-Object { [int]$_.ProcessId })
    $close['hostHwnd'] = if ($hBefore) { $hBefore.hwnd } else { '' }
    $close['hostHwnds'] = $hostHwnds
    $close['gamePidsBeforeClose'] = $ourPidsBefore
    $close['appStillAliveBeforeClose'] = -not $app.HasExited
    $action = ''; $sent = $false
    if ($hBefore) {
        $sent = Invoke-UiaButton $hBefore.hwndValue '关闭' 3
        if ($sent) { $action = "host-UIA-关闭 $($hBefore.hwnd)" }
        else { $sent = [CompatTriage.WinProbe]::CloseWindow($hBefore.hwndValue); $action = "host-WM_CLOSE $($hBefore.hwnd) sent=$sent" }
    } else { $action = '无宿主窗口可关'; Note '关闭测试：宿主窗口已不存在' }
    $close['action'] = $action; $close['sent'] = $sent; $close['actionAt'] = Now-Iso
    Note ("关闭测试：{0} sent={1}；隔离游戏进程={2}" -f $action, $sent, ($ourPidsBefore -join ','))
    $swc = [Diagnostics.Stopwatch]::StartNew()
    $gameGoneMs = -1; $hostGoneMs = -1; $fgMs = -1; $actualGameGoneMs = -1; $namedSeen = $false
    $mainHwndLong = [long]$main.hwndValue
    $closeSamples = @()
    $observeLimit = if ($KeepObserving) { [double]$ObserveAfterCloseSec } else { 18.0 }
    $sampleEveryMs = if ($KeepObserving) { 1000 } else { 150 }
    while ($swc.Elapsed.TotalSeconds -lt $observeLimit) {
        $allNow = @(Get-AllProcesses)
        $gameNow = @(Get-OurGameProcesses $allNow)
        $utwNow = @($allNow | Where-Object { ($_.Name -match '^UTW_Gothic') -or (([string]$_.ExecutablePath).IndexOf('UTW_Gothic', [StringComparison]::OrdinalIgnoreCase) -ge 0) })
        $utwDetail = @()
        foreach ($u in $utwNow) {
            $pr = $null; try { $pr = Get-Process -Id ([int]$u.ProcessId) -ErrorAction SilentlyContinue } catch { }
            $utwDetail += [ordered]@{ pid = [int]$u.ProcessId; ppid = [int]$u.ParentProcessId; name = [string]$u.Name; path = $u.ExecutablePath; cmd = $u.CommandLine; responding = if ($pr) { $pr.Responding } else { $null }; threads = if ($pr) { $pr.Threads.Count } else { $null }; cpuSec = if ($pr) { [math]::Round($pr.TotalProcessorTime.TotalSeconds, 2) } else { $null }; wsMB = if ($pr) { [math]::Round($pr.WorkingSet64 / 1MB, 1) } else { $null } }
            try { $pr.Dispose() } catch { }
        }
        # task-171：WMI ExecutablePath 在进程被安全软件卡在创建早期可能为空，Get-OurGameProcesses 会漏掉真残留；
        # 额外按 exe 名 + 隔离副本路径（命令行或可读路径）核对“实际”是否还有本次副本进程。
        $namedNow = @($allNow | Where-Object { $_.Name -ieq $s.relExe -and ((([string]$_.ExecutablePath) -and ([string]$_.ExecutablePath).StartsWith($gameRootSlash, [StringComparison]::OrdinalIgnoreCase)) -or ((([string]$_.CommandLine) -and ([string]$_.CommandLine).IndexOf($gameRootSlash, [StringComparison]::OrdinalIgnoreCase) -ge 0))) })
        if ($namedNow.Count -gt 0) { $namedSeen = $true }
        if ($actualGameGoneMs -lt 0 -and $namedNow.Count -eq 0 -and ($namedSeen -or $swc.ElapsedMilliseconds -gt 1500)) { $actualGameGoneMs = [int]$swc.ElapsedMilliseconds }
        $hostAlive = $false
        foreach ($hh in $hostHwnds) { if ([CompatTriage.WinProbe]::IsWindow([IntPtr][long]$hh)) { $hostAlive = $true } }
        $fg = [CompatTriage.WinProbe]::GetForegroundWindow()
        $mi = [CompatTriage.WinProbe]::Info([IntPtr]$mainHwndLong, $true)
        $isMainFg = ($mi.visible -and -not $mi.iconic -and $fg.ToInt64() -eq $mainHwndLong)
        if ($gameGoneMs -lt 0 -and $gameNow.Count -eq 0) { $gameGoneMs = [int]$swc.ElapsedMilliseconds }
        if ($hostGoneMs -lt 0 -and -not $hostAlive) { $hostGoneMs = [int]$swc.ElapsedMilliseconds }
        if ($fgMs -lt 0 -and $isMainFg) { $fgMs = [int]$swc.ElapsedMilliseconds }
        if (($closeSamples.Count -eq 0) -or ($swc.ElapsedMilliseconds - $closeSamples[-1].ms -ge $sampleEveryMs)) {
            $closeSamples += [ordered]@{ ms = [int]$swc.ElapsedMilliseconds; liveGamePids = @($gameNow | ForEach-Object { [int]$_.ProcessId }); namedGamePids = @($namedNow | ForEach-Object { [int]$_.ProcessId }); hostAlive = $hostAlive; hostVisibleTitles = @([CompatTriage.WinProbe]::WindowsOf($script:appPid) | Where-Object { $_.visible -and $_.title -like 'GTBox · *' } | ForEach-Object title); mainIsForeground = $isMainFg; mainVisible = $mi.visible; mainIconic = $mi.iconic; fgHwnd = [CompatTriage.WinProbe]::Hex($fg); utwProcs = @($utwDetail); hostProcAlive = (-not $app.HasExited) }
        }
        if (-not $KeepObserving -and $gameGoneMs -ge 0 -and $hostGoneMs -ge 0 -and $fgMs -ge 0 -and $actualGameGoneMs -ge 0) { break }
        if ($KeepObserving) { Start-Sleep -Milliseconds 400 } else { Start-Sleep -Milliseconds 80 }
    }
    Start-Sleep -Milliseconds 700
    $close['observeMs'] = [int]$swc.ElapsedMilliseconds; $close['gameGoneMs'] = $gameGoneMs; $close['hostGoneMs'] = $hostGoneMs; $close['mainForegroundMs'] = $fgMs
    $close['actualGameGoneMs'] = $actualGameGoneMs
    $close['samples'] = $closeSamples
    $utwSeenMs = @(); foreach ($sm in $closeSamples) { if ($sm.utwProcs -and @($sm.utwProcs).Count -gt 0) { $utwSeenMs += [int]$sm.ms } }
    $close['utwSeenSampleCount'] = $utwSeenMs.Count
    $close['utwFirstSeenMs'] = if ($utwSeenMs.Count -gt 0) { $utwSeenMs[0] } else { -1 }
    $close['utwLastSeenMs'] = if ($utwSeenMs.Count -gt 0) { $utwSeenMs[-1] } else { -1 }
    $allAfter = @(Get-AllProcesses)
    $gameAfter = @(Get-OurGameProcesses $allAfter)
    $utwAfter = @($allAfter | Where-Object { ($_.Name -match '^UTW_Gothic') -or (([string]$_.ExecutablePath).IndexOf('UTW_Gothic', [StringComparison]::OrdinalIgnoreCase) -ge 0) })
    $namedAfter = @($allAfter | Where-Object { $_.Name -ieq $s.relExe -and ((([string]$_.ExecutablePath) -and ([string]$_.ExecutablePath).StartsWith($gameRootSlash, [StringComparison]::OrdinalIgnoreCase)) -or ((([string]$_.CommandLine) -and ([string]$_.CommandLine).IndexOf($gameRootSlash, [StringComparison]::OrdinalIgnoreCase) -ge 0))) })
    $appNow = @($allAfter | Where-Object { [int]$_.ProcessId -eq $script:appPid } | Select-Object -First 1)
    $appAlive = $appNow.Count -gt 0
    $oldHostsAlive = @($hostHwnds | Where-Object { [CompatTriage.WinProbe]::IsWindow([IntPtr][long]$_) })
    $miFinal = [CompatTriage.WinProbe]::Info([IntPtr]$mainHwndLong, $true)
    $fgFinal = [CompatTriage.WinProbe]::GetForegroundWindow()
    $fgInfo = [CompatTriage.WinProbe]::Info($fgFinal, $true)
    $close['returnedToMain'] = ($miFinal.visible -and -not $miFinal.iconic -and $fgFinal.ToInt64() -eq $mainHwndLong)
    $close['mainAfter'] = [ordered]@{ visible = $miFinal.visible; iconic = $miFinal.iconic; enabled = $miFinal.enabled; isForeground = ($fgFinal.ToInt64() -eq $mainHwndLong); rect = $miFinal.rect }
    $close['foregroundAfter'] = [ordered]@{ hwnd = [CompatTriage.WinProbe]::Hex($fgFinal); pid = $fgInfo.pid; process = $fgInfo.process; title = $fgInfo.title }
    $close['foregroundAfterIsOwnPid'] = ([int]$fgInfo.pid -eq [int]$script:appPid)
    $rec.after = [ordered]@{ observedAt = Now-Iso; appAlive = $appAlive; appPid = if ($appNow.Count -gt 0) { [int]$appNow[0].ProcessId } else { 0 }; appPath = if ($appNow.Count -gt 0) { $appNow[0].ExecutablePath } else { '' }; oldHostWindowsAlive = $oldHostsAlive; hostVisibleTitles = @([CompatTriage.WinProbe]::WindowsOf($script:appPid) | Where-Object { $_.visible -and $_.title -like 'GTBox · *' } | ForEach-Object title); residualGameProcesses = @($gameAfter | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine); namedGameProcesses = @($namedAfter | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine); utwProcesses = @($utwAfter | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine) }
    if ($miFinal.visible) {
        [void][CompatTriage.WinProbe]::Capture([IntPtr]$mainHwndLong, (Join-Path $evDir '05-after-close.png'), $true)
        $afterBtns = @(Get-UIAElements $mainHwndLong | Where-Object { $_.type -eq 'Button' -and $_.name } | ForEach-Object { $_.name })
        $close['mainButtonsAfterCount'] = $afterBtns.Count
        Save-Json (Join-Path $evDir '05-after-close.buttons.json') $afterBtns
    }
    Note ("关闭后最终：appAlive={0} oldHostsAlive={1} hostVisibleTitles=[{2}] residualGamePids=[{3}] mainAfter.visible={4} mainAfter.iconic={5} mainFg={6} fg='{7}' pid={8}" -f $appAlive, ($oldHostsAlive -join ','), (($rec.after.hostVisibleTitles) -join '|'), (($gameAfter | ForEach-Object { $_.ProcessId }) -join ','), $miFinal.visible, $miFinal.iconic, $close['returnedToMain'], $fgInfo.title, $fgInfo.pid)
    Note ("关闭观察毫秒：gameGoneMs={0} hostGoneMs={1} mainForegroundMs={2}" -f $gameGoneMs, $hostGoneMs, $fgMs)
    Note ("UTW观测：limit={0:0}s 样本={1} utw首见ms={2} 末见ms={3} afterUTW=[{4}]" -f $observeLimit, $closeSamples.Count, $close['utwFirstSeenMs'], $close['utwLastSeenMs'], (($utwAfter | ForEach-Object { "$($_.Name)#$($_.ProcessId) parent=$($_.ParentProcessId)" }) -join ' ; '))
}
catch {
    $rec.error = $_.Exception.ToString()
    if ($rec.status -eq 'pending') { $rec.status = 'script-error' }
    Note ("脚本异常：" + $_.Exception.Message + " @ " + $_.InvocationInfo.PositionMessage)
}
finally {
    # 仅在证据落盘后清理本次隔离副本/本次 app PID；不触碰 H 数据或其它 GTBox。
    $cleanup = [ordered]@{ at = Now-Iso; killedGamePids = @(); killedAppPid = 0 }
    try {
        $allFin = @(Get-AllProcesses)
        foreach ($gp in @(Get-OurGameProcesses $allFin)) {
            try { Stop-Process -Id ([int]$gp.ProcessId) -Force -ErrorAction Stop; $cleanup.killedGamePids += [int]$gp.ProcessId; Note "finally 清理隔离副本残留 PID=$($gp.ProcessId)（仅测试副本）" } catch { }
        }
        foreach ($gp in @($allFin | Where-Object { $_.Name -ieq $s.relExe -and ((([string]$_.ExecutablePath) -and ([string]$_.ExecutablePath).StartsWith($gameRootSlash, [StringComparison]::OrdinalIgnoreCase)) -or ((([string]$_.CommandLine) -and ([string]$_.CommandLine).IndexOf($gameRootSlash, [StringComparison]::OrdinalIgnoreCase) -ge 0))) })) {
            try { Stop-Process -Id ([int]$gp.ProcessId) -Force -ErrorAction Stop; $cleanup.killedGamePids += [int]$gp.ProcessId; Note "finally 清理隔离副本命名残留 PID=$($gp.ProcessId)（仅测试副本）" } catch { }
        }
        foreach ($gp in @($allFin | Where-Object { $_.Name -match '^UTW_Gothic' -and ($script:preUtwPids -notcontains [int]$_.ProcessId) })) {
            try { Stop-Process -Id ([int]$gp.ProcessId) -Force -ErrorAction Stop; $cleanup.killedGamePids += [int]$gp.ProcessId; Note "finally 清理本轮UTW进程 PID=$($gp.ProcessId)（仅本轮）" } catch { }
        }
        if ($script:appPid) {
            $ap = @($allFin | Where-Object { [int]$_.ProcessId -eq $script:appPid } | Select-Object -First 1)
            if ($ap -and $ap.ExecutablePath -and ([IO.Path]::GetFullPath([string]$ap.ExecutablePath) -ieq $hExe)) {
                try { Stop-Process -Id $script:appPid -Force -ErrorAction Stop; $cleanup.killedAppPid = $script:appPid; Note "finally 清理本次验收 GTBox PID=$script:appPid" } catch { }
            }
        }
    } catch { $cleanup.error = $_.Exception.Message }
    $rec.finally = $cleanup
    Copy-GtLogs 'final'
    $allFinal = @(Get-AllProcesses)
    try {
        if ($DirAuditRoot -and (Test-Path -LiteralPath $DirAuditRoot)) {
            $dirAfter = @(Get-ChildItem -LiteralPath $DirAuditRoot -Recurse -File -Force -ErrorAction SilentlyContinue | ForEach-Object { [pscustomobject]@{ rel = $_.FullName.Substring(([IO.Path]::GetFullPath($DirAuditRoot)).TrimEnd('\').Length + 1); len = $_.Length; ticks = $_.LastWriteTimeUtc.Ticks } })
            $beforeMap = @{}; if ($script:dirBeforeSnapshot) { foreach ($b in $script:dirBeforeSnapshot) { $beforeMap[$b.rel] = $b } }
            $afterMap = @{}; foreach ($a in $dirAfter) { $afterMap[$a.rel] = $a }
            $changed = @(); foreach ($a in $dirAfter) { if (-not $beforeMap.ContainsKey($a.rel)) { $changed += [ordered]@{ rel = $a.rel; change = 'new'; len = $a.len; mtime = (New-Object DateTime($a.ticks, 'Utc')).ToString('o') } } elseif ($beforeMap[$a.rel].len -ne $a.len -or $beforeMap[$a.rel].ticks -ne $a.ticks) { $changed += [ordered]@{ rel = $a.rel; change = 'modified'; len = $a.len; mtime = (New-Object DateTime($a.ticks, 'Utc')).ToString('o') } } }
            $removed = @(); foreach ($b in $script:dirBeforeSnapshot) { if (-not $afterMap.ContainsKey($b.rel)) { $removed += $b.rel } }
            $rec.dirAudit = [ordered]@{ root = $DirAuditRoot; beforeCount = @($script:dirBeforeSnapshot).Count; afterCount = $dirAfter.Count; changedCount = $changed.Count; removedCount = $removed.Count; changed = $changed; removed = $removed }
        }
    } catch { $rec.dirAudit = @{ error = $_.Exception.Message } }
    $rec.finalResidual = @($allFinal | Where-Object { [int]$_.ProcessId -eq $script:appPid -or ($_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($gameRootSlash, [StringComparison]::OrdinalIgnoreCase)) } | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath)
    $rec.timeline = @($timeline)
    $rec.processes = @($procTrack.Values | Sort-Object firstSeenSec)
    $rec.finishedAt = Now-Iso
    try { Save-Json (Join-Path $evDir '03-processes.json') $rec.processes } catch { }
    try { Save-Json (Join-Path $evDir 'result.json') $rec } catch { }
    try { Write-Utf8 (Join-Path $evDir 'timeline.txt') (($timeline -join "`n") + "`n") } catch { }
}
if ($rec.status -eq 'script-error') { exit 2 }
exit 0
