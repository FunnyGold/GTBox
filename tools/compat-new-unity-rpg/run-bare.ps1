#requires -Version 5.1
# task-86: bare direct launch of isolated copy (no GTBox) - process tree / windows / geometry / screenshot / OCR / pixel stats.
param(
    [Parameter(Mandatory = $true)][string]$Key,
    [string]$ExeRel = '',
    [double]$ObserveSec = 42,
    [string]$Tag = 'bare',
    [string]$ExtraArgs = '',
    [string]$CapturePlan = ''
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
$runnerRoot = [IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\') + '\'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if (-not ('CompatTriage.WinProbe' -as [type])) { Add-Type -Path (Join-Path $runnerRoot 'WinProbe.cs') -ReferencedAssemblies @('System.Drawing.dll') }
if (-not ('CompatAspect.WinAspect' -as [type])) { Add-Type -Path (Join-Path $runnerRoot 'WinAspect.cs') }
[void][CompatTriage.WinProbe]::SetProcessDPIAware()
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }
$utf8 = New-Object System.Text.UTF8Encoding($false)
$ocrExe = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\other\tools\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'
$samples = @{
    'abyssal'      = @{ relExe = 'nw.exe' }
    'princess'     = @{ relExe = 'Game.exe' }
    'goddess'      = @{ relExe = 'Game.exe' }
    'milkmaid'     = @{ relExe = 'Game.exe' }
    'whispers'     = @{ relExe = 'Game.exe' }
    'garden'       = @{ relExe = 'Game.exe' }
    'ntrhunter'    = @{ relExe = 'Game.exe' }
    'lioras'       = @{ relExe = 'Game.exe' }
    'anamnesis'    = @{ relExe = 'Game.exe' }
    'pokebreeder'  = @{ relExe = 'PokeBreeder.exe' }
    'rj01534777'   = @{ relExe = 'Game.exe' }
    'elf'          = @{ relExe = 'Game.exe' }
    'rabbits'      = @{ relExe = 'Game.exe' }
    'familylegacy' = @{ relExe = 'Game.exe' }
    'bastion'      = @{ relExe = 'Bastion.exe' }
    'gals'         = @{ relExe = 'GALs Naughty Room.exe' }
}
if (-not $samples.ContainsKey($Key)) { throw "unknown key: $Key" }
$rel = $samples[$Key].relExe
if ($ExeRel) { $rel = $ExeRel }
$gameRoot = Join-Path $runnerRoot "games\$Key"
$gameExe = Join-Path $gameRoot $rel
if (-not (Test-Path -LiteralPath $gameExe)) { throw "isolated copy missing: $gameExe" }
$gameRootSlash = [IO.Path]::GetFullPath($gameRoot).TrimEnd('\') + '\'
$evDir = Join-Path $runnerRoot "evidence\$Key-$Tag"
$homeDir = Join-Path $runnerRoot "home\$Key-$Tag"
if (Test-Path -LiteralPath $evDir) { Remove-Item -LiteralPath $evDir -Recurse -Force }
if (Test-Path -LiteralPath $homeDir) { Remove-Item -LiteralPath $homeDir -Recurse -Force }
[void](New-Item -ItemType Directory -Force -Path $evDir)
$envMap = @{ APPDATA = (Join-Path $homeDir 'AppData\Roaming'); LOCALAPPDATA = (Join-Path $homeDir 'AppData\Local'); TEMP = (Join-Path $homeDir 'Temp'); TMP = (Join-Path $homeDir 'Temp'); USERPROFILE = $homeDir }
foreach ($k in @($envMap.APPDATA, $envMap.LOCALAPPDATA, $envMap.TEMP)) { [void](New-Item -ItemType Directory -Force -Path $k) }
$utf8b = $utf8
function Write-Utf8([string]$path, [string]$text) { [void](New-Item -ItemType Directory -Force -Path (Split-Path -Parent $path)); [IO.File]::WriteAllText($path, $text, $utf8b) }
function Save-Json([string]$path, $obj, [int]$depth = 40) { Write-Utf8 $path ((ConvertTo-Json -InputObject $obj -Depth $depth) + "`n") }
$timeline = New-Object System.Collections.ArrayList
function Now-Str { (Get-Date).ToString('HH:mm:ss.fff') }
function Note([string]$m) { $line = "$(Now-Str) $m"; [void]$timeline.Add($line); Write-Host $line }
function Now-Iso { (Get-Date).ToString('o') }
function Get-AllProcesses { return @(Get-CimInstance Win32_Process | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine, CreationDate) }
function Get-OurProcs([object[]]$All) { return @($All | Where-Object { $_.ExecutablePath -and ([string]$_.ExecutablePath).StartsWith($gameRootSlash, [StringComparison]::OrdinalIgnoreCase) }) }
function Convert-Aspect($w) { return [ordered]@{ hwnd = $w.hwnd; pid = $w.pid; process = $w.process; cls = $w.cls; title = $w.title; visible = $w.visible; iconic = $w.iconic; topLevel = $w.isTopLevel; depth = $w.depth; parent = $w.parent; owner = $w.owner; style = $w.style; rect = @($w.rect); client = @($w.client); clientOrigin = @($w.clientOrigin) } }
function Invoke-Ocr([string]$png, [string]$lang) {
    if (-not (Test-Path -LiteralPath $png)) { return @{ rc = -1; text = ''; raw = 'png missing'; boxes = @() } }
    $out = & $ocrExe $png $lang 2>&1 | Out-String
    $rc = $LASTEXITCODE
    $text = ''; $boxes = @()
    foreach ($line in ($out -split "`r?`n")) {
        if ($line.StartsWith('TEXT=')) { $text = $line.Substring(5) }
        elseif ($line.StartsWith("BOX`t")) {
            $p = $line -split "`t"
            if ($p.Count -ge 6) { $boxes += [ordered]@{ x = [int]$p[1]; y = [int]$p[2]; w = [int]$p[3]; h = [int]$p[4]; text = ($p[5..($p.Count - 1)] -join ' ') } }
        }
    }
    return @{ rc = $rc; text = $text; raw = $out; boxes = @($boxes) }
}
$screen = [System.Windows.Forms.Screen]::PrimaryScreen
$rec = [ordered]@{
    key = $Key; tag = $Tag; at = (Now-Iso); gameExe = $gameExe; gameRoot = $gameRoot; homeDir = $homeDir; observeSec = $ObserveSec
    screen = [ordered]@{ bounds = @($screen.Bounds.X, $screen.Bounds.Y, $screen.Bounds.Width, $screen.Bounds.Height); workingArea = @($screen.WorkingArea.X, $screen.WorkingArea.Y, $screen.WorkingArea.Width, $screen.WorkingArea.Height); primary = $screen.Primary; deviceName = $screen.DeviceName }
    launcher = $null; processes = @(); windowsSeen = @(); captures = @(); timeline = @(); finalProcesses = @(); error = ''
}
$procTrack = @{}
$winSigs = @{}
$winTrack = @{}
$allPids = @()
$script:rootPid = 0
$app = $null
$script:sw = [Diagnostics.Stopwatch]::new()
try {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $gameExe
    $psi.WorkingDirectory = Split-Path -Parent $gameExe
    $psi.UseShellExecute = $false
    foreach ($k in $envMap.Keys) { $psi.EnvironmentVariables[$k] = [string]$envMap[$k] }
    if ($ExtraArgs) { $psi.Arguments = $ExtraArgs }
    Note ("bare launch: '{0}' cwd='{1}' env APPDATA='{2}' TEMP='{3}'" -f $gameExe, $psi.WorkingDirectory, $envMap.APPDATA, $envMap.TEMP)
    $app = [System.Diagnostics.Process]::Start($psi)
    $script:rootPid = $app.Id
    $rec.launcher = [ordered]@{ pid = $app.Id; path = $gameExe; fileVersion = ''; productVersion = '' }
    try { $vi = (Get-Item -LiteralPath $gameExe).VersionInfo; $rec.launcher.fileVersion = $vi.FileVersion; $rec.launcher.productVersion = $vi.ProductVersion; $rec.launcher.fileDescription = $vi.FileDescription } catch { }
    $script:sw.Restart()
    if ($CapturePlan) { $capturePlan = @($CapturePlan -split ',' | ForEach-Object { [double]$_ }) } else { $capturePlan = @(3.0, 9.0, 18.0, 30.0) }
    $nextCap = 0
    $capIdx = 0
    $rootExitAt = -1; $rootExitCode = $null
    while ($script:sw.Elapsed.TotalSeconds -lt $ObserveSec) {
        $t = $script:sw.Elapsed.TotalSeconds
        $all = @(Get-AllProcesses)
        $ours = @(Get-OurProcs $all)
        foreach ($p in $ours) {
            $id = [int]$p.ProcessId
            if (-not $procTrack.ContainsKey($id)) {
                $procTrack[$id] = [ordered]@{ pid = $id; ppid = [int]$p.ParentProcessId; name = $p.Name; path = $p.ExecutablePath; cmd = $p.CommandLine; created = ([string]$p.CreationDate); firstSeenSec = [math]::Round($t, 2); lastSeenSec = [math]::Round($t, 2); alive = $true; exitCode = $null }
                Note ("t+{0:0.00}s proc + PID={1} ppid={2} name='{3}' path='{4}' cmd='{5}'" -f $t, $id, $p.ParentProcessId, $p.Name, $p.ExecutablePath, $p.CommandLine)
            }
        }
        foreach ($id in @($procTrack.Keys)) { if ($ours.ProcessId -notcontains $id -and [int]$id -ne $script:rootPid) { $procTrack[$id].alive = $false } else { $procTrack[$id].lastSeenSec = [math]::Round($t, 2) } }
        if ($script:rootPid -gt 0 -and $rootExitAt -lt 0 -and -not ($ours.ProcessId -contains $script:rootPid)) { $rootExitAt = [math]::Round($t, 2); try { if ($app.HasExited) { $rootExitCode = $app.ExitCode } } catch { }; Note ("t+{0:0.00}s launcher/root PID={1} exited code={2}" -f $t, $script:rootPid, $rootExitCode) }
        $allPids = @($ours | ForEach-Object { [int]$_.ProcessId })
        if ($rootExitAt -lt 0 -and $rootExitCode -eq $null) { $allPids = @($allPids + $script:rootPid | Select-Object -Unique) }
        $wins = @()
        foreach ($id in $allPids) { $wins += @([CompatTriage.WinProbe]::WindowsOf([int]$id)) }
        foreach ($w in $wins) {
            $sigH = "$($w.hwnd)"
            if (-not $winTrack.ContainsKey($sigH)) { $winTrack[$sigH] = $w; $winSigs[$sigH] = '' }
            $sig = "$($w.title)|$($w.cls)|$($w.visible)|$($w.iconic)|$($w.rect -join ',')|$($w.client -join 'x')"
            if ($winSigs[$sigH] -ne $sig) {
                $winSigs[$sigH] = $sig
                $rec.windowsSeen += [ordered]@{ t = [math]::Round($t, 2); event = if ($winSigs[$sigH]) { 'changed' } else { 'seen' }; window = (Convert-Aspect $w) }
                Note ("t+{0:0.00}s window hwnd={1} pid={2} cls='{3}' vis={4} icon={5} title='{6}' rect={7} client={8}x{9}" -f $t, $w.hwnd, $w.pid, $w.cls, $w.visible, $w.iconic, $w.title, ($w.rect -join ','), $w.client[2], $w.client[3])
            }
        }
        # capture at planned seconds when a sizable visible window exists
        if ($nextCap -lt $capturePlan.Count -and $t -ge $capturePlan[$nextCap]) {
            $cand = @($wins | Where-Object { $_.visible -and -not $_.iconic -and $_.isTopLevel -and $_.rect[2] -ge 120 -and $_.rect[3] -ge 80 -and $_.title -ne '' })
            if ($cand.Count -gt 0) {
                $gw = $cand | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1
                $stage = 'cap{0}-t{1}s' -f ($capIdx + 1), [int][math]::Round($t)
                $png = Join-Path $evDir ("03-" + $stage + ".png")
                $cap = [ordered]@{ stage = $stage; t = [math]::Round($t, 2); hwnd = $gw.hwnd; pid = $gw.pid; title = $gw.title; cls = $gw.cls; rect = @($gw.rect); client = @($gw.client); ok = $false; pixels = $null; ocr = [ordered]@{}; livePids = @($allPids) }
                if ([CompatTriage.WinProbe]::Capture([IntPtr]$gw.hwndValue, $png, $true)) {
                    $cap.ok = $true; $cap.screenshot = $png
                    $cap.pixels = [CompatTriage.WinProbe]::Stats($png)
                    foreach ($lang in @('zh-Hans-CN', 'en-US')) {
                        $suffix = if ($lang -eq 'zh-Hans-CN') { 'zh' } else { 'en' }
                        $oc = Invoke-Ocr $png $lang
                        Write-Utf8 (Join-Path $evDir ("03-" + $stage + "." + $suffix + ".ocr.txt")) $oc.raw
                        $cap.ocr[$suffix] = [ordered]@{ rc = $oc.rc; text = $oc.text; boxes = @($oc.boxes) }
                    }
                    Note ("[{0}] t+{1:0.00}s capture hwnd={2} pid={3} rect={4} client={5} px={6}x{7} meanLuma={8} std={9} darkRatio={10} nearWhite={11} colors={12}" -f $stage, $t, $gw.hwnd, $gw.pid, ($gw.rect -join ','), ($gw.client -join 'x'), $cap.pixels.width, $cap.pixels.height, $cap.pixels.meanLuma, $cap.pixels.stdLuma, $cap.pixels.darkRatio, $cap.pixels.nearWhiteRatio, $cap.pixels.distinctColors)
                    Note ("[{0}] OCR-zh(len={1})={2}" -f $stage, $cap.ocr.zh.text.Length, $cap.ocr.zh.text)
                    Note ("[{0}] OCR-en(len={1})={2}" -f $stage, $cap.ocr.en.text.Length, $cap.ocr.en.text)
                } else { Note ("[{0}] capture failed hwnd={1}" -f $stage, $gw.hwnd) }
                $rec.captures += $cap; $capIdx++; $nextCap++
            }
        }
        # early exit if no processes remain and at least 3s passed
        if ($t -gt 3 -and $ours.Count -eq 0 -and ($rootExitAt -ge 0)) { Note ("t+{0:0.00}s all our processes gone; stop waiting" -f $t); break }
        Start-Sleep -Milliseconds 150
    }
    $rec.observeActualSec = [math]::Round($script:sw.Elapsed.TotalSeconds, 2)
    $rec.rootExitAtSec = $rootExitAt; $rec.rootExitCode = $rootExitCode
} catch {
    $rec.error = $_.Exception.ToString(); Note ("script error: " + $_.Exception.Message + " @ " + $_.InvocationInfo.PositionMessage)
} finally {
    $allF = @(Get-AllProcesses)
    $fin = @(Get-OurProcs $allF)
    $rec.finalProcesses = @($fin | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine)
    $alive = @($fin | ForEach-Object { [int]$_.ProcessId })
    $killed = @()
    foreach ($id in $alive) { try { Stop-Process -Id $id -Force -ErrorAction Stop; $killed += $id } catch { } }
    if ($script:rootPid -gt 0) { try { $rp = Get-Process -Id $script:rootPid -ErrorAction SilentlyContinue; if ($rp) { Stop-Process -Id $script:rootPid -Force -ErrorAction SilentlyContinue; $killed += $script:rootPid } } catch { } }
    $rec.cleanupKilled = @($killed | Select-Object -Unique)
    $rec.processes = @($procTrack.Values | Sort-Object firstSeenSec)
    $rec.finishedAt = Now-Iso
    Save-Json (Join-Path $evDir 'result.json') $rec
    Write-Utf8 (Join-Path $evDir 'timeline.txt') (($timeline -join "`n") + "`n")
    Note ("bare done: captures={0} windowsSeen={1} procs={2} killed={3}" -f $rec.captures.Count, $rec.windowsSeen.Count, $rec.processes.Count, ($rec.cleanupKilled -join ','))
}
if ($rec.captures.Count -eq 0 -and $rec.processes.Count -eq 0) { exit 3 }
exit 0
