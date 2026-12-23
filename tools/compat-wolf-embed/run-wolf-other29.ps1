#requires -Version 5.1
# H1.87.40 真实库直接注入：H 安装版 + E:\Other\Game 真实 exe（不复制游戏）；data/home/evidence 仅在新 audit 目录。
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
    [string]$ExePath = 'H:\Game\Other\GTBox\GTBox.exe'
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
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X; public int Y; }
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT pt);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);
        public static void Key(byte vk, int holdMs) { keybd_event(vk, 0, 0, UIntPtr.Zero); System.Threading.Thread.Sleep(holdMs); keybd_event(vk, 0, 2, UIntPtr.Zero); }
        public static void Wheel(int delta) { mouse_event(0x0800, 0, 0, delta, UIntPtr.Zero); }
    }
}
'@
}
[void][CompatTriage.WinProbe]::SetProcessDPIAware()
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }
$utf8 = New-Object System.Text.UTF8Encoding($false)
$hExe = [IO.Path]::GetFullPath($ExePath)
$ocrExe = 'H:\File\DeepSeek\GTBox\tools\compat-other-engine\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'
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
    'hadal'      = @{ relExe = 'Project Hadal V0.3141.exe'; engine = 'godot'; engineName = 'Godot'; title = 'Project Hadal V0.2.5'; observe = 22.0 }
    'erodungeons'= @{ absExe = 'E:\Other\Game\合集\老画风\EroDungeons\PC\EroDungeons.exe'; engine = 'godot'; engineName = 'Godot'; title = 'EroDungeons'; observe = 22.0 }
    'mazecave2'  = @{ absExe = 'E:\Other\Game\合集\New\[RJ01432892][Tokyo Dairy]MazeCave II~肛門の逆襲~\RJ01432892\Maze Cave 2\Maze_Cave_2.exe'; engine = 'unity'; engineName = 'Unity'; title = 'Maze Cave 2'; observe = 22.0 }
    'coc2'       = @{ absExe = 'E:\Other\Game\合集\老画风\COC2 Package\CoC II.exe'; engine = 'electron'; engineName = 'Electron'; title = 'COC2 Package / CoC II'; observe = 22.0 }
    'sunmeadow'  = @{ absExe = 'E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64\Sunmeadow Ranch.exe'; engine = 'electron'; engineName = 'Electron'; title = 'Sunmeadow Ranch'; observe = 8.0 }
    'monstergirls'= @{ absExe = 'E:\Other\Game\SLG\[SLG.官中] 魔法兽娘学院 - Magical Monstergirls Academy\Ma3.0.2\Magical Monstergirls Academy.exe'; engine = 'generic'; engineName = '自定义/未识别引擎（通用文本）'; title = 'Magical Monstergirls Academy'; observe = 22.0 }
    'hentaiusagi'= @{ absExe = 'E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe'; engine = 'generic'; engineName = '自定义/未识别引擎（通用文本）'; title = '変態兎頭巾'; observe = 22.0 }
    'ruins'      = @{ absExe = 'E:\Other\Game\F95Zon\RPG\[RPG] The Ruins of Mist and a Lone Swordsman\Game.exe'; engine = 'wolf'; engineName = 'WOLF RPG Editor'; title = 'The Ruins of Mist and a Lone Swordsman'; observe = 24.0 }
}
if (-not $samples.ContainsKey($Key)) { throw "未知 Key：$Key" }
$s = $samples[$Key]
$isElectron = ($s.engine -eq 'electron')
if ($ObserveAfterHostSec -lt 0) { $ObserveAfterHostSec = [double]$s.observe }
if (-not (Test-Path -LiteralPath $hExe)) { throw "H 安装版不存在：$hExe" }
if (-not (Test-Path -LiteralPath $ocrExe)) { throw "OcrRead.exe 不存在：$ocrExe" }
if ($s.ContainsKey('absExe')) {
    $gameExe = [IO.Path]::GetFullPath($s.absExe)
    $gameRoot = Split-Path -Parent $gameExe
} else {
    $gameRoot = Join-Path $runnerRoot "games\$Key"
    $gameExe = Join-Path $gameRoot $s.relExe
}
if (-not (Test-Path -LiteralPath $gameExe)) { throw "目标游戏 exe 不存在：$gameExe" }
$gameRootSlash = [IO.Path]::GetFullPath($gameRoot).TrimEnd('\') + '\'
$tagSuffix = if ($Tag) { "-$Tag" } else { '' }
$dataDir = Join-Path $runnerRoot "data\$Key-h18740$tagSuffix"
$homeDir = Join-Path $runnerRoot "home\$Key-h18740$tagSuffix"
$evDir = Join-Path $runnerRoot "evidence\$Key-h18740$tagSuffix"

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
function Open-ElectronOverlay([double]$swNow) {
    if ($script:electronPanelDone) { return }
    $ov = @([CompatTriage.WinProbe]::WindowsOf($script:appPid) | Where-Object { $_.visible -and $_.title -eq 'GTBox 覆盖层' } | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1)
    if (-not $ov) { Note 'Electron overlay panel: overlay not found'; return }
    $script:electronPanelDone = $true
    $cx = [int]($ov.rect[0] + $ov.rect[2] / 2); $cy = [int]($ov.rect[1] + $ov.rect[3] / 2)
    $pt = New-Object CompatTriage.InputNative+POINT; $pt.X = $cx; $pt.Y = $cy
    $hit = [CompatTriage.InputNative]::WindowFromPoint($pt); $rootHit = [CompatTriage.InputNative]::GetAncestor($hit, 2)
    $hi = [CompatTriage.WinProbe]::Info($rootHit, $true)
    $pan = [ordered]@{ atSec = [math]::Round($swNow, 2); overlayBefore = $ov; overlayCenter = @($cx, $cy); hitRootHwnd = [CompatTriage.WinProbe]::Hex($rootHit); hitRootPid = $hi.pid; hitRootTitle = $hi.title; hitRootCls = $hi.cls; overlayOnTop = (($rootHit.ToInt64() -eq [long]$ov.hwndValue) -or ([int]$hi.pid -eq [int]$script:appPid)); clicked = $false; overlayAfter = $null; uia = @(); screenshot = ''; ocr = @() }
    Note ("Electron overlay center z-order: point={0},{1} hitRoot={2} pid={3} title='{4}' overlayOnTop={5}" -f $cx, $cy, $pan.hitRootHwnd, $hi.pid, $hi.title, $pan.overlayOnTop)
    if ($pan.overlayOnTop) {
        [CompatTriage.WinProbe]::RealClick($cx, $cy); $pan.clicked = $true
        Start-Sleep -Milliseconds 900
        $ov2 = @([CompatTriage.WinProbe]::WindowsOf($script:appPid) | Where-Object { $_.visible -and $_.title -eq 'GTBox 覆盖层' } | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1)
        if ($ov2) {
            $pan.overlayAfter = $ov2; $script:electronOverlayWindow = $ov2
            $pan.uia = @(Get-UiaElements ([long]$ov2.hwndValue))
            $png = Join-Path $evDir '04-electron-overlay-panel.png'
            if ([CompatTriage.WinProbe]::Capture([IntPtr][long]$ov2.hwndValue, $png, $true)) {
                $pan.screenshot = $png
                foreach ($lang in @('zh-Hans-CN', 'en-US')) {
                    $sfx = if ($lang -eq 'zh-Hans-CN') { 'zh' } else { 'en' }
                    $oc = Invoke-Ocr $png $lang
                    $pan.ocr += [ordered]@{ suffix = $sfx; lang = $lang; rc = $oc.rc; text = $oc.text; boxes = @($oc.boxes) }
                    Write-Utf8 (Join-Path $evDir ("04-electron-overlay-panel." + $sfx + ".ocr.txt")) $oc.raw
                }
                Note ("Electron overlay panel after click rect={0} client={1} OCR-zh(len={2})={3}" -f ($ov2.rect -join ','), ($ov2.client -join 'x'), $pan.ocr[0].text.Length, $pan.ocr[0].text)
            }
            $names = @($pan.uia | Where-Object { $_.name } | ForEach-Object { $_.name })
            Note ("Electron overlay panel UIA names: " + ($names -join ' | '))
        }
    }
    $rec.electronOverlayPanel = $pan
    Save-Json (Join-Path $evDir '04-electron-overlay.json') $pan
}
function Save-Stage([string]$stage, [string]$langTag = 'zh-Hans-CN') {
    $hw = if ($isElectron) { $script:electronGameWindow } else { Get-HostWindow }
    if (-not $hw) { Note ("[$stage] " + $(if ($isElectron) { 'Electron 游戏主窗不存在' } else { '宿主窗口不存在' })); return $null }
    $hHwnd = [IntPtr]$hw.hwndValue
    $allProc = @(Get-AllProcesses)
    $live = @(Get-OurGameProcesses $allProc)
    $stageRec = [ordered]@{
        stage = $stage; at = (Now-Iso); elapsedSec = [math]::Round($script:sw.Elapsed.TotalSeconds, 2)
        mode = if ($isElectron) { 'electron-external-overlay' } else { 'host-embedded' }
        host = if ($isElectron) { $null } else { $hw }; hostDescendants = if ($isElectron) { @() } else { @([CompatAspect.WinAspect]::Descendants([long]$hw.hwndValue)) }; liveGamePids = @($live | ForEach-Object { [int]$_.ProcessId })
        electronGameWindow = if ($isElectron) { $hw } else { $null }; electronOverlay = if ($isElectron) { $script:electronOverlayWindow } else { $null }; embedded = if ($isElectron) { 'not-applicable' } else { $null }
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
        Note ("[$stage] t+{0:0.00}s {1} rect={2} client={3} px={4}x{5} meanLuma={6} stdLuma={7} darkRatio={8} nearWhite={9} colors={10}" -f $script:sw.Elapsed.TotalSeconds, $(if ($isElectron) { 'electron-game' } else { 'host' }), ($hw.rect -join ','), ($hw.client -join 'x'), $stageRec.pixels.width, $stageRec.pixels.height, $stageRec.pixels.meanLuma, $stageRec.pixels.stdLuma, $stageRec.pixels.darkRatio, $stageRec.pixels.nearWhiteRatio, $stageRec.pixels.distinctColors)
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
    Notes = 'compat-verify-18722 isolated copy'; Favorite = $false; Hidden = $false; RunInJapanese = $true; TagIds = @()
}
Save-Json (Join-Path $dataDir 'library.json') @($entry) 12

$script:appPid = 0
$script:sw = [Diagnostics.Stopwatch]::new()
$script:allShortLines = @()
$rec = [ordered]@{
    verifier = 'library-triage5-h18727'; key = $Key; title = $s.title; engine = $s.engine; at = (Now-Iso)
    requestedExe = $hExe; appExe = $hExe; gameExe = $gameExe; gameRoot = $gameRoot; dataDir = $dataDir; homeDir = $homeDir; observeAfterHostSec = $ObserveAfterHostSec
    hBefore = $null; runtimeProcess = $null; appPid = $null; preexistingGtbox = @(); main = $null; clickedInjectRun = $false
    electronMode = $isElectron; electronOverlay = @(); electronOverlayPanel = $null; electronGameWindow = $null; preexistingGame = @()
    stages = [ordered]@{}; hostWindowsSeen = @(); hiddenTopWindows = @(); processes = @(); gameProcessCounts = @(); embedded = $null; timeline = @(); close = [ordered]@{}; after = [ordered]@{}; finally = [ordered]@{}; error = ''; status = 'pending'
}
if ($isElectron) { $rec.embedded = 'not-applicable' }
$app = $null; $main = $null
$procTrack = @{}
$seenHostSigs = @{}
$seenHidden = @{}
$seenElectronOverlay = @{}
$script:electronGameWindow = $null
$script:electronOverlayWindow = $null
$script:electronGameAt = -1.0
$script:electronPanelDone = $false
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
    $existingGame = @($allBefore | Where-Object { $_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($gameRootSlash, [StringComparison]::OrdinalIgnoreCase) })
    $rec.preexistingGame = @($existingGame | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine)
    if ($existingGame.Count -gt 0) { throw "检测到已有目标游戏进程，为防串扰中止：$($existingGame.ProcessId -join ',')" }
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
        $rec.gameProcessCounts += [ordered]@{ t = [math]::Round($swNow, 2); pids = $liveIds }
        if ($isElectron) {
            $emain = $null
            $mp = @($liveGame | Where-Object { $_.CommandLine -match '--remote-debugging-port=' -and $_.CommandLine -notmatch '--type=' } | Select-Object -First 1)
            if ($mp) {
                $ew = @([CompatAspect.WinAspect]::AllOfPid([int]$mp.ProcessId) | Where-Object { $_.cls -eq 'Chrome_WidgetWin_1' -and $_.visible -and $_.depth -eq 0 } | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1)
                if ($ew.Count -gt 0) { $emain = [CompatTriage.WinProbe]::Info([IntPtr][long]$ew[0].hwndValue, $true) }
            }
            if ($emain) {
                $script:electronGameWindow = $emain
                if ($script:electronGameAt -lt 0) { $script:electronGameAt = $swNow; $rec.electronGameWindow = [ordered]@{ atSec = [math]::Round($swNow, 2); window = $emain }; Note ("t+{0:0.00}s Electron 游戏主窗：{1}" -f $swNow, (Get-WinText $emain)) }
            }
        }
        # ---- GTBox 顶层窗口/覆盖层 ----
        $gtWins = @([CompatTriage.WinProbe]::WindowsOf($script:appPid))
        foreach ($w in $gtWins) {
            if ($w.title -eq 'GTBox 覆盖层') {
                if ($isElectron) {
                    $script:electronOverlayWindow = $w
                    $okey = "electron-overlay|$($w.hwnd)|$($w.rect -join ',')"
                    if (-not $seenElectronOverlay.ContainsKey($okey)) {
                        $seenElectronOverlay[$okey] = $true
                        $rec.electronOverlay += [ordered]@{ atSec = [math]::Round($swNow, 2); window = $w }
                        Note ("t+{0:0.00}s Electron 覆盖层：{1}" -f $swNow, (Get-WinText $w))
                    }
                    continue
                }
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
            }
        }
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
        if (($hostSeen -or ($isElectron -and $script:electronGameWindow)) -and $script:sampleIdx -lt $offsets.Count -and $swNow -ge $offsets[$script:sampleIdx]) {
            $off = $offsets[$script:sampleIdx]; $script:sampleIdx++
            $stName = ('t{0}' -f $off)
            $st = Save-Stage $stName 'zh-Hans-CN'
            $rec.stages[$stName] = [ordered]@{ atSec = [math]::Round($swNow, 2); record = $st }
            if ($isElectron) { Open-ElectronOverlay $swNow }
            $observed = $true; $obsAt = $swNow
            $rec.observedAtSec = [math]::Round($swNow, 2)
            if ($script:sampleIdx -ge $offsets.Count) { $done = $true }
        }
        Start-Sleep -Milliseconds 120
    }
    $rec.actions = @($rcActions)
    $rec.timeline = @($timeline)
    $rec.processes = @($procTrack.Values | Sort-Object firstSeenSec)
    $rec.wait = [ordered]@{ elapsedSec = [math]::Round($script:sw.Elapsed.TotalSeconds, 2); hostAtSec = [math]::Round($hostAt, 2); electronGameAtSec = [math]::Round($script:electronGameAt, 2); observedAtSec = if ($observed) { [math]::Round($obsAt, 2) } else { -1 }; observed = $observed; electronPanelDone = $script:electronPanelDone }
    $rec.status = if ($observed -and ($hostSeen -or ($isElectron -and $script:electronGameWindow))) { 'observed' } else { 'not-observed' }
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

    # ---- 关闭（非 Electron：宿主 UIA/WM_CLOSE；Electron：对真实游戏主窗 WM_CLOSE，观察至少 35s）----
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
    if ($isElectron) {
        $egw = $script:electronGameWindow
        $close['mode'] = 'electron-game-window-WM_CLOSE'
        if ($egw) {
            $close['gameHwnd'] = $egw.hwnd; $close['gameTitle'] = $egw.title; $close['gameCls'] = $egw.cls
            $sent = [CompatTriage.WinProbe]::PostMessage([IntPtr][long]$egw.hwndValue, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
            $action = "electron-game-WM_CLOSE $($egw.hwnd) sent=$sent"
        } else { $action = 'Electron 游戏主窗不存在，无法关闭' }
        $ovNow = @([CompatTriage.WinProbe]::WindowsOf($script:appPid) | Where-Object { $_.visible -and $_.title -eq 'GTBox 覆盖层' } | Select-Object -First 1)
        if ($ovNow) { $hostHwnds += $ovNow.hwndValue; $hostHwnds = @($hostHwnds | Select-Object -Unique) }
        $close['overlayHwnds'] = @($hostHwnds)
        $close['hostHwnds'] = @($hostHwnds)
    } elseif ($hBefore) {
        $sent = Invoke-UiaButton $hBefore.hwndValue '关闭' 3
        if ($sent) { $action = "host-UIA-关闭 $($hBefore.hwnd)" }
        else { $sent = [CompatTriage.WinProbe]::CloseWindow($hBefore.hwndValue); $action = "host-WM_CLOSE $($hBefore.hwnd) sent=$sent" }
    } else { $action = '无宿主窗口可关'; Note '关闭测试：宿主窗口已不存在' }
    $close['action'] = $action; $close['sent'] = $sent; $close['actionAt'] = Now-Iso
    Note ("关闭测试：{0} sent={1}；隔离游戏进程={2}" -f $action, $sent, ($ourPidsBefore -join ','))
    $swc = [Diagnostics.Stopwatch]::StartNew()
    $gameGoneMs = -1; $hostGoneMs = -1; $fgMs = -1
    $mainHwndLong = [long]$main.hwndValue
    $closeSamples = @()
    $closeObserveSec = if ($isElectron) { 35 } else { 18 }
    $beforePidMap = @{}
    foreach ($bp in $beforeProcs) { if ([int]$bp.ProcessId -ne $script:appPid) { $beforePidMap[[int]$bp.ProcessId] = $bp } }
    $helperExits = @()
    while ($swc.Elapsed.TotalSeconds -lt $closeObserveSec) {
        $allNow = @(Get-AllProcesses)
        $gameNow = @(Get-OurGameProcesses $allNow)
        $nowIds = @($gameNow | ForEach-Object { [int]$_.ProcessId })
        if ($isElectron) {
            foreach ($kpid in @($beforePidMap.Keys)) {
                if (($nowIds -notcontains [int]$kpid) -and -not @($helperExits | Where-Object { $_.pid -eq [int]$kpid }).Count) {
                    $bp = $beforePidMap[$kpid]
                    $role = if ([string]$bp.CommandLine -match '--type=([a-zA-Z0-9-]+)') { $Matches[1] } elseif ([string]$bp.CommandLine -match '--remote-debugging-port=') { 'main' } else { 'unknown' }
                    $oneExit = [ordered]@{ pid = [int]$kpid; ppid = [int]$bp.ParentProcessId; name = $bp.Name; role = $role; cmd = [string]$bp.CommandLine; firstSeenSec = $(if ($procTrack.ContainsKey([int]$kpid)) { $procTrack[[int]$kpid].firstSeenSec } else { -1 }); exitMs = [int]$swc.ElapsedMilliseconds; selfExited = $true }
                    $helperExits += $oneExit
                    Note ("ms={0} 游戏进程自退 PID={1} role={2} cmd={3}" -f $oneExit.exitMs, $oneExit.pid, $oneExit.role, $oneExit.cmd)
                }
            }
        }
        $hostAlive = $false
        foreach ($hh in $hostHwnds) { if ([CompatTriage.WinProbe]::IsWindow([IntPtr][long]$hh)) { $hostAlive = $true } }
        $fg = [CompatTriage.WinProbe]::GetForegroundWindow()
        $mi = [CompatTriage.WinProbe]::Info([IntPtr]$mainHwndLong, $true)
        $isMainFg = ($mi.visible -and -not $mi.iconic -and $fg.ToInt64() -eq $mainHwndLong)
        if ($gameGoneMs -lt 0 -and $gameNow.Count -eq 0) { $gameGoneMs = [int]$swc.ElapsedMilliseconds }
        if ($hostGoneMs -lt 0 -and -not $hostAlive) { $hostGoneMs = [int]$swc.ElapsedMilliseconds }
        if ($fgMs -lt 0 -and $isMainFg) { $fgMs = [int]$swc.ElapsedMilliseconds }
        if (($closeSamples.Count -eq 0) -or ($swc.ElapsedMilliseconds - $closeSamples[-1].ms -ge 150)) {
            $closeSamples += [ordered]@{ ms = [int]$swc.ElapsedMilliseconds; liveGamePids = @($gameNow | ForEach-Object { [int]$_.ProcessId }); hostAlive = $hostAlive; hostVisibleTitles = @([CompatTriage.WinProbe]::WindowsOf($script:appPid) | Where-Object { $_.visible -and $_.title -like 'GTBox · *' } | ForEach-Object title); mainIsForeground = $isMainFg; mainVisible = $mi.visible; mainIconic = $mi.iconic; fgHwnd = [CompatTriage.WinProbe]::Hex($fg) }
        }
        # Electron 关闭至少观察满 35s（即使主进程/覆盖层已快速退出，也确认没有延迟 helper/晚退进程）。
        if (-not $isElectron -and $gameGoneMs -ge 0 -and $hostGoneMs -ge 0 -and $fgMs -ge 0) { break }
        Start-Sleep -Milliseconds 80
    }
    Start-Sleep -Milliseconds 700
    $close['observeMs'] = [int]$swc.ElapsedMilliseconds; $close['gameGoneMs'] = $gameGoneMs; $close['hostGoneMs'] = $hostGoneMs; $close['mainForegroundMs'] = $fgMs
    $close['observeTargetSec'] = $closeObserveSec
    if ($isElectron) { $close['overlayGoneMs'] = $hostGoneMs; $close['helperExits'] = @($helperExits) }
    $close['samples'] = $closeSamples
    $allAfter = @(Get-AllProcesses)
    $gameAfter = @(Get-OurGameProcesses $allAfter)
    $appNow = @($allAfter | Where-Object { [int]$_.ProcessId -eq $script:appPid } | Select-Object -First 1)
    $appAlive = $appNow.Count -gt 0
    $oldHostsAlive = @($hostHwnds | Where-Object { [CompatTriage.WinProbe]::IsWindow([IntPtr][long]$_) })
    $miFinal = [CompatTriage.WinProbe]::Info([IntPtr]$mainHwndLong, $true)
    $fgFinal = [CompatTriage.WinProbe]::GetForegroundWindow()
    $fgInfo = [CompatTriage.WinProbe]::Info($fgFinal, $true)
    if ($isElectron) {
        $close['residualHelpers'] = @($gameAfter | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine, CreationDate)
        $close['residualHelperCount'] = $gameAfter.Count
    }
    $close['returnedToMain'] = ($miFinal.visible -and -not $miFinal.iconic -and $fgFinal.ToInt64() -eq $mainHwndLong)
    $close['mainAfter'] = [ordered]@{ visible = $miFinal.visible; iconic = $miFinal.iconic; enabled = $miFinal.enabled; isForeground = ($fgFinal.ToInt64() -eq $mainHwndLong); rect = $miFinal.rect }
    $close['foregroundAfter'] = [ordered]@{ hwnd = [CompatTriage.WinProbe]::Hex($fgFinal); pid = $fgInfo.pid; process = $fgInfo.process; title = $fgInfo.title }
    $close['foregroundAfterIsOwnPid'] = ([int]$fgInfo.pid -eq [int]$script:appPid)
    $rec.after = [ordered]@{ observedAt = Now-Iso; appAlive = $appAlive; appPid = if ($appNow.Count -gt 0) { [int]$appNow[0].ProcessId } else { 0 }; appPath = if ($appNow.Count -gt 0) { $appNow[0].ExecutablePath } else { '' }; oldHostWindowsAlive = $oldHostsAlive; hostVisibleTitles = @([CompatTriage.WinProbe]::WindowsOf($script:appPid) | Where-Object { $_.visible -and $_.title -like 'GTBox · *' } | ForEach-Object title); residualGameProcesses = @($gameAfter | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine) }
    if ($miFinal.visible) {
        [void][CompatTriage.WinProbe]::Capture([IntPtr]$mainHwndLong, (Join-Path $evDir '05-after-close.png'), $true)
        $afterBtns = @(Get-UIAElements $mainHwndLong | Where-Object { $_.type -eq 'Button' -and $_.name } | ForEach-Object { $_.name })
        $close['mainButtonsAfterCount'] = $afterBtns.Count
        Save-Json (Join-Path $evDir '05-after-close.buttons.json') $afterBtns
    }
    Note ("关闭后最终：appAlive={0} oldHostsAlive={1} hostVisibleTitles=[{2}] residualGamePids=[{3}] mainAfter.visible={4} mainAfter.iconic={5} mainFg={6} fg='{7}' pid={8}" -f $appAlive, ($oldHostsAlive -join ','), (($rec.after.hostVisibleTitles) -join '|'), (($gameAfter | ForEach-Object { $_.ProcessId }) -join ','), $miFinal.visible, $miFinal.iconic, $close['returnedToMain'], $fgInfo.title, $fgInfo.pid)
    Note ("关闭观察毫秒：gameGoneMs={0} hostGoneMs={1} mainForegroundMs={2}" -f $gameGoneMs, $hostGoneMs, $fgMs)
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
            try { Stop-Process -Id ([int]$gp.ProcessId) -Force -ErrorAction Stop; $cleanup.killedGamePids += [int]$gp.ProcessId; Note "finally 清理本轮真实游戏残留 PID=$($gp.ProcessId)（启动前已确认无既有目标进程，仅清本轮路径进程）" } catch { }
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
    Start-Sleep -Milliseconds 800
    $allFinal = @(Get-AllProcesses)
    $rec.finalResidual = @($allFinal | Where-Object { [int]$_.ProcessId -eq $script:appPid -or ($_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($gameRootSlash, [StringComparison]::OrdinalIgnoreCase)) } | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine)
    $rec.timeline = @($timeline)
    $rec.processes = @($procTrack.Values | Sort-Object firstSeenSec)
    $rec.finishedAt = Now-Iso
    try { Save-Json (Join-Path $evDir '03-processes.json') $rec.processes } catch { }
    try { Save-Json (Join-Path $evDir 'result.json') $rec } catch { }
    try { Write-Utf8 (Join-Path $evDir 'timeline.txt') (($timeline -join "`n") + "`n") } catch { }
}
if ($rec.status -eq 'script-error') { exit 2 }
exit 0
