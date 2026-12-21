#requires -Version 5.1
# GTBox 真实游戏兼容性 triage 公共函数。
# 纪律：所有副本/证据/环境目录都在 $TriageRoot 下；源游戏根目录与 H 安装数据只读。
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
if (-not ('CompatTriage.WinProbe' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot 'WinProbe.cs') -ReferencedAssemblies @('System.Drawing.dll')
}
[void][CompatTriage.WinProbe]::SetProcessDPIAware()
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }

$script:TriageRoot = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\triage'
$script:ToolsDir = $PSScriptRoot
$script:AppExe = Join-Path $script:TriageRoot 'app\GTBox.exe'
$script:CliExe = Join-Path $script:TriageRoot 'app\gtbox-cli.exe'
$script:OcrExe = Join-Path $PSScriptRoot 'ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe'
$script:Utf8 = New-Object System.Text.UTF8Encoding($false)
$loadedSamples = Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $script:TriageRoot 'samples.json') | ConvertFrom-Json
$script:Samples = New-Object System.Collections.ArrayList
foreach ($row in @($loadedSamples)) {
    if ($row -is [System.Array]) { foreach ($sub in $row) { [void]$script:Samples.Add($sub) } }
    else { [void]$script:Samples.Add($row) }
}

function Assert-UnderTriage([string]$Path) {
    $full = [IO.Path]::GetFullPath($Path)
    $root = [IO.Path]::GetFullPath($script:TriageRoot).TrimEnd('\') + '\'
    if (-not $full.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { throw "拒绝越界路径：$full" }
    return $full
}
function Write-Utf8([string]$Path, [string]$Text) {
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void](New-Item -ItemType Directory -Force -Path $dir) }
    [IO.File]::WriteAllText($Path, $Text, $script:Utf8)
}
function Save-Json([string]$Path, $Object, [int]$Depth = 30) {
    Write-Utf8 $Path ((ConvertTo-Json -InputObject $Object -Depth $Depth) + "`n")
}
function Now-Str { (Get-Date).ToString('HH:mm:ss.fff') }
function Now-Iso { (Get-Date).ToString('o') }
function Note([System.Collections.ArrayList]$Timeline, [string]$Message) {
    $line = "$(Now-Str) $Message"
    [void]$Timeline.Add($line)
    Write-Host $line
}
function Get-Sample([string]$Key) {
    $s = $script:Samples | Where-Object { $_.key -eq $Key } | Select-Object -First 1
    if (-not $s) { throw "未知样本 key：$Key" }
    return $s
}
function Get-GameId([string]$ExePath) {
    $norm = [IO.Path]::GetFullPath($ExePath).TrimEnd('\', '/')
    $md5 = [Security.Cryptography.MD5]::Create()
    $hash = $md5.ComputeHash([Text.Encoding]::UTF8.GetBytes($norm.ToLowerInvariant()))
    return ([BitConverter]::ToString($hash) -replace '-', '').ToLowerInvariant()
}
function New-TriageEnv([string]$Tag) {
    $base = Assert-UnderTriage (Join-Path $script:TriageRoot "runtime\home\$Tag")
    $env = @{
        APPDATA = Join-Path $base 'AppData\Roaming'
        LOCALAPPDATA = Join-Path $base 'AppData\Local'
        TEMP = Join-Path $base 'Temp'
        TMP = Join-Path $base 'Temp'
    }
    foreach ($k in @($env.APPDATA, $env.LOCALAPPDATA, $env.TEMP)) { [void](New-Item -ItemType Directory -Force -Path $k) }
    return $env
}
function New-TriageSettings {
    # 从零构造最小设置，不含任何来自 H 真实数据的 Key/缓存/用量。
    return [ordered]@{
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
}
function Initialize-TriageData($Sample, [string]$Tag = 'gui', [hashtable]$Override = @{}) {
    $data = Assert-UnderTriage (Join-Path $script:TriageRoot "data\$($Sample.key)-$Tag")
    if (Test-Path -LiteralPath $data) { Remove-Item -LiteralPath $data -Recurse -Force }
    foreach ($d in @('backups', 'covers', 'games', 'logs', 'projects', 'save-backups', 'save-edits', 'tmp')) {
        [void](New-Item -ItemType Directory -Force -Path (Join-Path $data $d))
    }
    $s = New-TriageSettings
    foreach ($k in $Override.Keys) { $s[$k] = $Override[$k] }
    Save-Json (Join-Path $data 'settings.json') $s 12
    Write-Utf8 (Join-Path $data 'glossary.json') '[]'
    Write-Utf8 (Join-Path $data 'tags.json') '[]'
    $id = Get-GameId $Sample.dstExe
    $entry = [ordered]@{
        Id = $id; ExePath = $Sample.dstExe; RootDir = $Sample.dstRoot
        EngineId = $Sample.engine; EngineName = $Sample.engineName; Title = $Sample.title
        TitleTranslated = ''; CoverPath = ''; AddedAt = 1797800000000; LastLaunchAt = 0
        Notes = 'compat-triage isolated copy'; Favorite = $false; Hidden = $false; RunInJapanese = $false; TagIds = @()
    }
    Save-Json (Join-Path $data 'library.json') @($entry) 12
    return $data
}
function Start-IsolatedProcess([string]$FileName, [string]$WorkingDir, $EnvMap, [string]$DataDir = '') {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $FileName
    $psi.WorkingDirectory = $WorkingDir
    $psi.UseShellExecute = $false
    if ($DataDir) { $psi.EnvironmentVariables['GTBOX_DATA_DIR'] = $DataDir }
    foreach ($k in $EnvMap.Keys) { $psi.EnvironmentVariables[$k] = [string]$EnvMap[$k] }
    return [System.Diagnostics.Process]::Start($psi)
}
function Get-ProcessTreeRows([int]$RootPid) {
    $all = @(Get-CimInstance Win32_Process | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CommandLine, CreationDate)
    $ids = New-Object 'System.Collections.Generic.HashSet[int]'
    [void]$ids.Add($RootPid)
    $res = New-Object System.Collections.ArrayList
    $front = @($RootPid)
    while ($front.Count -gt 0) {
        $next = @()
        foreach ($f in $front) {
            foreach ($c in $all) {
                if ([int]$c.ParentProcessId -eq [int]$f -and $ids.Add([int]$c.ProcessId)) {
                    [void]$res.Add($c)
                    $next += [int]$c.ProcessId
                }
            }
        }
        $front = $next
    }
    return @($res)
}
function Get-WindowRows([int[]]$Pids) {
    if (-not $Pids -or $Pids.Count -eq 0) { return @() }
    return @([CompatTriage.WinProbe]::WindowsOf([int[]]$Pids))
}
function Select-MainWindow($Windows, [int]$MinW = 120, [int]$MinH = 90) {
    $vis = @($Windows | Where-Object { $_.visible -and $_.cls -ne '#32770' -and $_.rect[2] -ge $MinW -and $_.rect[3] -ge $MinH })
    if ($vis.Count -eq 0) { return $null }
    return ($vis | Sort-Object @{ Expression = { $_.rect[2] * $_.rect[3] }; Descending = $true } | Select-Object -First 1)
}
function Get-WinText($w) {
    return ("hwnd={0} pid={1}({2}) vis={3} icon={4} rect={5},{6},{7},{8} client={9}x{10} class='{11}' title='{12}' parent={13}" -f `
            $w.hwnd, $w.pid, $w.process, $w.visible, $w.iconic, $w.rect[0], $w.rect[1], $w.rect[2], $w.rect[3], $w.clientScreen[2], $w.clientScreen[3], $w.cls, $w.title, $w.parent)
}
function Invoke-Ocr([string]$Png, [string]$Lang = 'zh-Hans-CN') {
    if (-not (Test-Path -LiteralPath $Png)) { return @{ rc = -1; text = ''; raw = 'png missing' } }
    $out = & $script:OcrExe $Png $Lang 2>&1 | Out-String
    $rc = $LASTEXITCODE
    $text = ''
    foreach ($line in ($out -split "`r?`n")) { if ($line.StartsWith('TEXT=')) { $text = $line.Substring(5) } }
    return @{ rc = $rc; text = $text; raw = $out }
}
function Stop-OurTree([int]$RootPid, [string]$AllowedRoot) {
    $allowed = [IO.Path]::GetFullPath($AllowedRoot).TrimEnd('\') + '\'
    $killed = @()
    $rows = @(Get-ProcessTreeRows $RootPid)
    $ids = @($RootPid) + @($rows | ForEach-Object { [int]$_.ProcessId })
    foreach ($id in $ids) {
        $cim = @(Get-CimInstance Win32_Process -Filter "ProcessId=$id" | Select-Object -First 1)
        if (-not $cim) { continue }
        $exe = [string]$cim.ExecutablePath
        if ($id -eq $RootPid -or ($exe -and $exe.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase))) {
            try { Stop-Process -Id $id -Force -ErrorAction Stop; $killed += $id } catch { }
        }
    }
    return $killed
}
function Snapshot-AllPids {
    $rows = @(Get-CimInstance Win32_Process | Where-Object { $_.Name -match 'GTBox|gtbox-cli' } | Select-Object ProcessId, ParentProcessId, Name, ExecutablePath)
    return @($rows)
}
function Get-OurLivePids([int[]]$CandidatePids, [string]$AllowedRoot) {
    # 仅把可执行文件位于隔离副本目录内的进程视为本次游戏进程树；防 PID 复用误判。
    $root = [IO.Path]::GetFullPath($AllowedRoot).TrimEnd('\') + '\'
    $out = @()
    foreach ($id in @($CandidatePids | Select-Object -Unique)) {
        if (-not (Get-Process -Id $id -ErrorAction SilentlyContinue)) { continue }
        $c = @(Get-CimInstance Win32_Process -Filter "ProcessId=$id" | Select-Object -First 1)
        if ($c -and $c.ExecutablePath -and ([string]$c.ExecutablePath).StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { $out += [int]$id }
    }
    return @($out)
}
function Get-DialogInfo($Window) {
    # 读取 #32770 对话框的子控件（Static 正文 + Button 按钮）；并尝试把 Shift-JIS 被按 GBK 解码的 mojibake 还原。
    $children = @([CompatTriage.WinProbe]::ChildrenOf($Window.hwndValue) | Where-Object { $_.title -or $_.cls -in @('Static', 'Edit', 'Button') })
    $texts = @($children | Where-Object { $_.cls -eq 'Static' -and $_.title } | ForEach-Object { $_.title })
    $buttons = @($children | Where-Object { $_.cls -eq 'Button' } | ForEach-Object { [ordered]@{ hwnd = $_.hwnd; hwndValue = $_.hwndValue; text = $_.title; rect = $_.rect } })
    $raw = ($texts -join "`n")
    $decoded = $raw
    try {
        $bytes = [Text.Encoding]::GetEncoding(936).GetBytes($raw)
        $decoded = [Text.Encoding]::GetEncoding(932).GetString($bytes)
    } catch { }
    return [ordered]@{ hwnd = $Window.hwnd; hwndValue = $Window.hwndValue; title = $Window.title; rect = $Window.rect; texts = $texts; decodedJa = $decoded; buttons = $buttons }
}