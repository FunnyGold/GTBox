param([switch]$KeepEvidence)

# 1.85.23 恢复脚本事务性/成对备份验证（不构建 App、不启动真实安装器或恢复真实安装目录）：
#   - 在临时目录编译只含生产 UpdateService.cs / UpdateRunLock.cs 的最小宿主，调用生产的
#     BackupBeforeUpdate / TryValidateBackup / BuildRestoreScript 生成真实 cmd；
#   - 在隔离临时目录用真实可执行文件（hostname.exe / whoami.exe）充当假 GTBox.exe，文本充当假 CLI，
#     用 cmd.exe 实际执行生成的恢复脚本，验证成功恢复、CLI 被占用后的回滚、源缺失/哈希错误不改文件；
#   - 路径刻意含中文、空格、&、括号，验证纯 ASCII 脚本 + Unicode 环境变量传参。
# 退出码：0 = 全部 PASS；1 = 存在 FAIL 或运行异常。

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$root = Join-Path ([IO.Path]::GetTempPath()) ('gtbox-restore-tx-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + $PID)
$script:pass = 0
$script:fail = 0
function Add-Check([string]$name, [bool]$ok, [string]$detail = '') {
    if ($ok) { $script:pass++; Write-Host "[PASS] $name" -ForegroundColor Green }
    else { $script:fail++; Write-Host "[FAIL] $name :: $detail" -ForegroundColor Red }
}
function Write-Utf8NoBom([string]$path, [string]$text) {
    $dir = Split-Path -Parent $path
    if ($dir) { [IO.Directory]::CreateDirectory($dir) | Out-Null }
    [IO.File]::WriteAllText($path, $text, [Text.UTF8Encoding]::new($false))
}
function Get-Sha([string]$path) {
    return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}
function Clear-RestoreEnv {
    @('GTBOX_RESTORE_BACKUP','GTBOX_RESTORE_APP','GTBOX_RESTORE_LOG','GTBOX_RESTORE_RESULT','GTBOX_RESTORE_PID',
      'GTBOX_WAIT_TARGET','GTBOX_WAIT_PID','GTBOX_WAIT_SECONDS') | ForEach-Object {
        Remove-Item "Env:$_" -ErrorAction SilentlyContinue
    }
}
function Set-RestoreEnv([string]$backup, [string]$app, [string]$runDir) {
    $env:GTBOX_RESTORE_BACKUP = $backup
    $env:GTBOX_RESTORE_APP = $app
    $env:GTBOX_RESTORE_LOG = Join-Path $runDir 'restore.log'
    $env:GTBOX_RESTORE_RESULT = Join-Path $runDir 'restore-result.txt'
    Remove-Item Env:GTBOX_RESTORE_PID -ErrorAction SilentlyContinue
}
function Wait-Cmd($proc, [int]$timeoutMs) {
    if (-not $proc.WaitForExit($timeoutMs)) { try { $proc.Kill() } catch { }; throw "cmd 超时未退出：$timeoutMs ms" }
    return $proc.ExitCode
}
function New-OldBackup([string]$backupDir, [string]$guiSource) {
    $bin = Join-Path $backupDir 'bin'
    [IO.Directory]::CreateDirectory($bin) | Out-Null
    Copy-Item -LiteralPath $guiSource -Destination (Join-Path $bin 'GTBox.exe') -Force
    Write-Utf8NoBom (Join-Path $bin 'gtbox-cli.exe') "OLD-CLI-1.85.25-$([IO.Path]::GetFileName($backupDir))"
}
function New-CurrentApp([string]$appDir, [string]$guiSource, [string]$cliText = 'CURRENT-CLI-1.85.26') {
    [IO.Directory]::CreateDirectory($appDir) | Out-Null
    Copy-Item -LiteralPath $guiSource -Destination (Join-Path $appDir 'GTBox.exe') -Force
    Write-Utf8NoBom (Join-Path $appDir 'gtbox-cli.exe') $cliText
}
function Get-AppSnapshot([string]$appDir) {
    return [pscustomobject]@{
        GuiSha = Get-Sha (Join-Path $appDir 'GTBox.exe')
        CliSha = Get-Sha (Join-Path $appDir 'gtbox-cli.exe')
        GuiBytes = (Get-Item -LiteralPath (Join-Path $appDir 'GTBox.exe')).Length
        CliBytes = (Get-Item -LiteralPath (Join-Path $appDir 'gtbox-cli.exe')).Length
    }
}
function Get-TempArtifacts([string]$appDir) {
    return @(Get-ChildItem -LiteralPath $appDir -Force -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -like '*.gtbox-restore' -or $_.Name -like '*.gtbox-current' } |
        ForEach-Object { $_.Name } | Sort-Object)
}
function Get-Marker([string]$runDir) {
    $p = Join-Path $runDir 'restore-result.txt'
    if (Test-Path -LiteralPath $p) { return ([IO.File]::ReadAllText($p)).Trim() }
    return '<missing>'
}
function Get-LogText([string]$runDir) {
    $p = Join-Path $runDir 'restore.log'
    if (Test-Path -LiteralPath $p) { return ([IO.File]::ReadAllText($p)) }
    return ''
}
function Invoke-Restore([string]$runDir, [string]$backupDir, [string]$appDir, [int]$timeout = 15, [string]$MutateBackupAfterGenerate = '') {
    $scriptPath = Join-Path $runDir 'restore-last.cmd'
    $log = Join-Path $runDir 'restore.log'
    $result = Join-Path $runDir 'restore-result.txt'
    [IO.Directory]::CreateDirectory($runDir) | Out-Null
    $genOut = & dotnet $script:hostDll gen $backupDir $appDir $scriptPath $log $result $timeout 0 2>&1
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $scriptPath)) { throw ('恢复脚本生成失败：' + ($genOut -join ' / ')) }
    $scriptBytes = [IO.File]::ReadAllBytes($scriptPath)
    # 故障注入放在脚本生成（manifest 已固化哈希/大小）之后、实际执行之前，模拟备份在落盘后被删/被篡改。
    if ($MutateBackupAfterGenerate -eq 'RemoveCli') {
        Remove-Item -LiteralPath (Join-Path $backupDir 'bin\gtbox-cli.exe') -Force
    }
    elseif ($MutateBackupAfterGenerate -eq 'TamperCli') {
        [IO.File]::AppendAllText((Join-Path $backupDir 'bin\gtbox-cli.exe'), 'TAMPERED', [Text.UTF8Encoding]::new($false))
    }
    Set-RestoreEnv $backupDir $appDir $runDir
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $p = Start-Process -FilePath 'cmd.exe' -ArgumentList '/d','/c',"`"$scriptPath`"" -WindowStyle Hidden -PassThru
    $rc = Wait-Cmd $p 40000
    $sw.Stop()
    $markerText = Get-Marker $runDir
    $logText = Get-LogText $runDir
    $asciiOnly = (@($scriptBytes | Where-Object { $_ -ge 128 }).Count -eq 0)
    return [pscustomobject]@{
        Rc = $rc
        Elapsed = $sw.Elapsed.TotalSeconds
        Marker = $markerText
        Log = $logText
        ScriptPath = $scriptPath
        Ascii = $asciiOnly
    }
}

try {
    [IO.Directory]::CreateDirectory($root) | Out-Null
    $win = Join-Path $env:WINDIR 'System32'
    $hostnameExe = Join-Path $win 'hostname.exe'
    $whoamiExe = Join-Path $win 'whoami.exe'
    if (-not (Test-Path -LiteralPath $hostnameExe) -or -not (Test-Path -LiteralPath $whoamiExe)) { throw '找不到 hostname.exe / whoami.exe' }
    Add-Type -AssemblyName System.IO.Compression.FileSystem

    # ── 0) 临时宿主：直接编译生产 UpdateService.cs / UpdateRunLock.cs，只对 GTBox.Core 无关依赖做最小桩 ──
    $hdir = Join-Path $root 'harness'
    [IO.Directory]::CreateDirectory($hdir) | Out-Null
    $repoXml = [Security.SecurityElement]::Escape($repo)
    $csproj = @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <LangVersion>latest</LangVersion>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$repoXml\src\GTBox.App\UpdateService.cs" Link="UpdateService.cs" />
    <Compile Include="$repoXml\src\GTBox.App\UpdateRunLock.cs" Link="UpdateRunLock.cs" />
  </ItemGroup>
</Project>
"@
    Write-Utf8NoBom (Join-Path $hdir 'restore-tx-harness.csproj') $csproj
    Write-Utf8NoBom (Join-Path $hdir 'Stubs.cs') @'
namespace GTBox.Core
{
    public static class AppPaths { public static string DataDir => Path.Combine(Path.GetTempPath(), "gtbox-restore-tx-harness-data"); }
    public sealed class AppSettings { public string UpdateFeedUrl { get; set; } = ""; }
    public static class Log { public static void Warn(string s) { } public static void Info(string s) { } public static void Error(string s) { } }
}
namespace GTBox.Core.Updates
{
    public static class UpdateChecker { public const string DefaultFeedUrl = "https://example.invalid/latest"; }
}
'@
    Write-Utf8NoBom (Join-Path $hdir 'Program.cs') @'
using System.Text;
using System.Text.Json;
using GTBox.App;

if (args.Length < 2) { Console.Error.WriteLine("usage"); return 2; }
var mode = args[0];
if (mode == "validate")
{
    var ok = UpdateService.TryValidateBackup(args[1], out _, out var error);
    Console.WriteLine(ok ? "VALID" : "INVALID|" + error);
    return 0;
}
if (mode == "backup")
{
    var dir = UpdateService.BackupBeforeUpdate(args[1], args[2], args[3], new DateTime(2026, 12, 18, 12, 0, 0));
    Console.WriteLine(dir ?? "NULL");
    return 0;
}
if (mode == "make-manifest")
{
    var backupDir = args[1];
    var manifest = new UpdateService.BackupManifest { CreatedAt = "2026-12-18T12:00:00+08:00", FromVersion = "1.85.25", SourceAppDir = "C:\\app" };
    foreach (var exe in UpdateService.RollbackBinaryNames)
    {
        var p = Path.Combine(backupDir, "bin", exe);
        manifest.Files.Add(new UpdateService.BackupFileEntry { RelativePath = "bin/" + exe, Size = new FileInfo(p).Length, Sha256 = UpdateService.ComputeFileSha256(p) });
    }
    File.WriteAllText(UpdateService.BackupManifestPath(backupDir), JsonSerializer.Serialize(manifest), new UTF8Encoding(false));
    return 0;
}
if (mode == "gen")
{
    var backupDir = args[1]; var appDir = args[2]; var scriptPath = args[3]; var log = args[4]; var result = args[5];
    var timeout = int.Parse(args[6]); var pid = int.Parse(args[7]);
    var manifest = new UpdateService.BackupManifest { CreatedAt = "2026-12-18T12:00:00+08:00", FromVersion = "1.85.25", SourceAppDir = appDir };
    foreach (var exe in UpdateService.RollbackBinaryNames)
    {
        var p = Path.Combine(backupDir, "bin", exe);
        manifest.Files.Add(new UpdateService.BackupFileEntry { RelativePath = "bin/" + exe, Size = new FileInfo(p).Length, Sha256 = UpdateService.ComputeFileSha256(p) });
    }
    var script = UpdateService.BuildRestoreScript(backupDir, appDir, log, result, manifest, pid > 0 ? pid : null, timeout);
    File.WriteAllText(scriptPath, script, new UTF8Encoding(false));
    return 0;
}
if (mode == "gen-only-gui")
{
    var backupDir = args[1];
    var manifest = new UpdateService.BackupManifest { CreatedAt = "2026-12-18T12:00:00+08:00", FromVersion = "1.85.25" };
    var p = Path.Combine(backupDir, "bin", "GTBox.exe");
    manifest.Files.Add(new UpdateService.BackupFileEntry { RelativePath = "bin/GTBox.exe", Size = new FileInfo(p).Length, Sha256 = UpdateService.ComputeFileSha256(p) });
    try
    {
        UpdateService.BuildRestoreScript(backupDir, "C:\\app", "C:\\log", "C:\\result", manifest);
        Console.WriteLine("UNEXPECTED|script generated");
    }
    catch (InvalidDataException ex)
    {
        Console.WriteLine("REJECTED|" + ex.Message);
    }
    return 0;
}
return 2;
'@
    $buildOut = & dotnet build (Join-Path $hdir 'restore-tx-harness.csproj') -v q --nologo 2>&1
    if ($LASTEXITCODE -ne 0) { $buildOut | Write-Host; throw '临时宿主构建失败' }
    $dll = Get-ChildItem -LiteralPath (Join-Path $hdir 'bin') -Recurse -Filter 'restore-tx-harness.dll' | Select-Object -First 1
    if (-not $dll) { throw '找不到临时宿主 dll' }
    $script:hostDll = $dll.FullName
    function Invoke-Host([string[]]$hostArgs) {
        $out = & dotnet $script:hostDll @hostArgs 2>&1
        if ($LASTEXITCODE -ne 0) { throw ("临时宿主返回非零：" + ($out -join ' / ')) }
        return ($out -join "`n").Trim()
    }

    # ── 1) 成对校验：合法双 EXE 备份通过；manifest 只剩 GTBox.exe（文件实际都在）必须拒绝 ──
    $pairBackup = Join-Path $root '成对校验 备份 & 数据\pre-update-20261218-100000'
    New-OldBackup $pairBackup $hostnameExe
    $null = Invoke-Host @('make-manifest', $pairBackup)
    $validText = Invoke-Host @('validate', $pairBackup)
    $onlyGuiBackup = Join-Path $root '成对校验 仅 GUI 清单\pre-update-20261218-100001'
    [IO.Directory]::CreateDirectory($onlyGuiBackup) | Out-Null
    Copy-Item -LiteralPath (Join-Path $pairBackup 'bin') -Destination (Join-Path $onlyGuiBackup 'bin') -Recurse -Force
    $jsonPath = Join-Path $onlyGuiBackup 'manifest.json'
    $manifestObj = [ordered]@{ Schema = 1; Kind = 'gtbox-pre-update'; CreatedAt = '2026-12-18T12:00:00+08:00'; FromVersion = '1.85.25'; SourceAppDir = 'C:\app';
        Files = @([ordered]@{ RelativePath = 'bin/GTBox.exe'; Size = (Get-Item -LiteralPath (Join-Path $onlyGuiBackup 'bin\GTBox.exe')).Length; Sha256 = (Get-Sha (Join-Path $onlyGuiBackup 'bin\GTBox.exe')) }) }
    Write-Utf8NoBom $jsonPath ($manifestObj | ConvertTo-Json -Depth 6)
    $onlyGuiText = Invoke-Host @('validate', $onlyGuiBackup)
    $onlyGuiRejected = $onlyGuiText.StartsWith('INVALID|') -and $onlyGuiText.Contains('gtbox-cli.exe') -and (Test-Path -LiteralPath (Join-Path $onlyGuiBackup 'bin\gtbox-cli.exe'))
    Add-Check '成对校验：双 EXE manifest 通过；manifest 缺 bin/gtbox-cli.exe 条目时即使文件存在也拒绝' ($validText -eq 'VALID' -and $onlyGuiRejected) "valid=[$validText] onlyGui=[$onlyGuiText]"
    $onlyGuiScriptText = Invoke-Host @('gen-only-gui', $pairBackup)
    Add-Check '恢复脚本生成：manifest 缺 gtbox-cli.exe 时抛出 InvalidDataException，不生成只换 GUI 的脚本' ($onlyGuiScriptText.StartsWith('REJECTED|') -and $onlyGuiScriptText.Contains('gtbox-cli.exe')) $onlyGuiScriptText

    # ── 2) 备份完整性：当前安装目录缺 CLI 时不写可恢复 manifest/不返回备份目录；两个都在时正常记录两者 ──
    $missingData = Join-Path $root '缺 CLI 备份 数据'
    $missingApp = Join-Path $root '缺 CLI 备份 程序'
    $completeApp = Join-Path $root '完整备份 程序'
    $completeData = Join-Path $root '完整备份 数据'
    [IO.Directory]::CreateDirectory($missingData) | Out-Null
    [IO.Directory]::CreateDirectory($missingApp) | Out-Null
    [IO.Directory]::CreateDirectory($completeData) | Out-Null
    Copy-Item -LiteralPath $hostnameExe -Destination (Join-Path $missingApp 'GTBox.exe') -Force
    Write-Utf8NoBom (Join-Path $missingData 'settings.json') '{"x":1}'
    $backupWhenMissing = Invoke-Host @('backup', $missingData, $missingApp, '1.85.23')
    $leftoverBackups = @(Get-ChildItem -LiteralPath $missingData -Directory -Filter 'pre-update-*' -ErrorAction SilentlyContinue)
    New-CurrentApp $completeApp $whoamiExe 'COMPLETE-CLI-CONTENT'
    $completeBackup = Invoke-Host @('backup', $completeData, $completeApp, '1.85.23')
    $completeValid = if (Test-Path -LiteralPath (Join-Path $completeBackup 'manifest.json')) { Invoke-Host @('validate', $completeBackup) } else { '<no-manifest>' }
    $completeManifest = if (Test-Path -LiteralPath (Join-Path $completeBackup 'manifest.json')) { Get-Content -Raw -LiteralPath (Join-Path $completeBackup 'manifest.json') | ConvertFrom-Json } else { $null }
    $completeHasBoth = $completeManifest -and (@($completeManifest.Files | Where-Object { $_.RelativePath -eq 'bin/GTBox.exe' }).Count -eq 1) -and (@($completeManifest.Files | Where-Object { $_.RelativePath -eq 'bin/gtbox-cli.exe' }).Count -eq 1)
    Add-Check '备份：当前目录缺 gtbox-cli.exe 时返回 null 且不创建 pre-update-* / manifest；成对时正常写 manifest 并校验通过' (
        $backupWhenMissing -eq 'NULL' -and $leftoverBackups.Count -eq 0 -and $completeBackup -ne 'NULL' -and $completeValid -eq 'VALID' -and $completeHasBoth
    ) "missingResult=[$backupWhenMissing] dirs=$($leftoverBackups.Count) complete=[$completeBackup] valid=[$completeValid] both=$completeHasBoth"

    # ── 3) 成功恢复：两个 EXE 都变旧版、写 OK v版本、清理临时文件，纯 ASCII 脚本经 Unicode 路径实际执行 ──
    $caseDir = Join-Path $root '恢复 成功 (中文 空格)'
    $backup3 = Join-Path $caseDir '旧版 备份 & 数据\pre-update-20261218-100005'
    $app3 = Join-Path $caseDir '当前 程序 & 目录 (测试)'
    $run3 = Join-Path $caseDir '运行 日志 结果'
    New-OldBackup $backup3 $hostnameExe
    New-CurrentApp $app3 $whoamiExe 'CURRENT-CLI-SUCCESS'
    $old3 = [pscustomobject]@{ GuiSha = Get-Sha (Join-Path $backup3 'bin\GTBox.exe'); CliSha = Get-Sha (Join-Path $backup3 'bin\gtbox-cli.exe') }
    $before3 = Get-AppSnapshot $app3
    $r3 = Invoke-Restore $run3 $backup3 $app3 15
    $after3 = Get-AppSnapshot $app3
    $temps3 = Get-TempArtifacts $app3
    Add-Check '恢复成功：两个目标哈希均等于旧版备份，写 OK v1.85.25、退出 0、日志记录 restored、纯 ASCII、无临时副本' (
        $r3.Rc -eq 0 -and $r3.Marker -eq 'OK v1.85.25' -and $after3.GuiSha -eq $old3.GuiSha -and $after3.CliSha -eq $old3.CliSha -and
        $after3.GuiSha -ne $before3.GuiSha -and $after3.CliSha -ne $before3.CliSha -and $r3.Log.Contains('restored to v1.85.25') -and
        $r3.Ascii -and $temps3.Count -eq 0 -and $r3.Elapsed -lt 20
    ) "rc=$($r3.Rc) marker=[$($r3.Marker)] guiOld=$($after3.GuiSha -eq $old3.GuiSha) cliOld=$($after3.CliSha -eq $old3.CliSha) temps=[$($temps3 -join ',')] ascii=$($r3.Ascii) elapsed=$([math]::Round($r3.Elapsed,1))s"

    # ── 3b) L1 回归：当前安装目录缺 CLI（被删/被杀软隔离），备份完整 → 仍成功恢复两旧 EXE（含把备份的旧 CLI 放入 APP）──
    $caseDir = Join-Path $root '恢复 当前缺CLI仍成功'
    $backup3b = Join-Path $caseDir '旧版 备份'
    $app3b = Join-Path $caseDir '当前 程序'
    $run3b = Join-Path $caseDir '运行'
    New-OldBackup $backup3b $hostnameExe
    New-CurrentApp $app3b $whoamiExe 'CURRENT-CLI-THEN-DELETED'
    Remove-Item -LiteralPath (Join-Path $app3b 'gtbox-cli.exe') -Force
    $old3b = [pscustomobject]@{ GuiSha = Get-Sha (Join-Path $backup3b 'bin\GTBox.exe'); CliSha = Get-Sha (Join-Path $backup3b 'bin\gtbox-cli.exe') }
    $before3bGui = Get-Sha (Join-Path $app3b 'GTBox.exe')
    $r3b = Invoke-Restore $run3b $backup3b $app3b 15
    $after3b = Get-AppSnapshot $app3b
    $temps3b = Get-TempArtifacts $app3b
    Add-Check '当前缺 CLI 仍可成功恢复：两旧 EXE 哈希均等于备份、写 OK v1.85.25、退出 0、不再 FAIL_APP_MISSING、无临时副本' (
        $r3b.Rc -eq 0 -and $r3b.Marker -eq 'OK v1.85.25' -and $r3b.Log.Contains('restored to v1.85.25') -and -not $r3b.Log.Contains('FAIL_APP_MISSING') -and
        $after3b.GuiSha -eq $old3b.GuiSha -and $after3b.CliSha -eq $old3b.CliSha -and $after3b.GuiSha -ne $before3bGui -and
        $temps3b.Count -eq 0 -and $r3b.Ascii
    ) "rc=$($r3b.Rc) marker=[$($r3b.Marker)] guiOld=$($after3b.GuiSha -eq $old3b.GuiSha) cliOld=$($after3b.CliSha -eq $old3b.CliSha) temps=[$($temps3b -join ',')] log=$($r3b.Log -replace "`r?`n",' / ')"

    # ── 4) CLI 目标被占用（只允许读、拒绝改写/删除）：GUI 已替换后 CLI move 失败 → 从 .gtbox-current 回滚 GUI，两文件保持当前版本 ──
    $caseDir = Join-Path $root '恢复 回滚 (CLI 占用)'
    $backup4 = Join-Path $caseDir '旧版 备份'
    $app4 = Join-Path $caseDir '当前 程序 & 目录'
    $run4 = Join-Path $caseDir '运行'
    New-OldBackup $backup4 $hostnameExe
    New-CurrentApp $app4 $whoamiExe 'CURRENT-CLI-OCCUPIED'
    $before4 = Get-AppSnapshot $app4
    $old4 = [pscustomobject]@{ GuiSha = Get-Sha (Join-Path $backup4 'bin\GTBox.exe'); CliSha = Get-Sha (Join-Path $backup4 'bin\gtbox-cli.exe') }
    $lock4 = $null
    try {
        # FileAccess.Read + FileShare.Read：允许脚本 copy/fc 读取当前 CLI 作为回退副本，但拒绝随后对它的删除/覆盖（move 失败）。
        $lock4 = [IO.File]::Open((Join-Path $app4 'gtbox-cli.exe'), 'Open', 'Read', 'Read')
        $r4 = Invoke-Restore $run4 $backup4 $app4 15
    }
    finally { if ($lock4) { $lock4.Dispose() } }
    $after4 = Get-AppSnapshot $app4
    $temps4 = Get-TempArtifacts $app4
    $guiWasReplacedAndRolledBack = $r4.Log.Contains('replacing installed binaries with v1.85.25') -and $r4.Log.Contains('rollback restored GTBox.exe from .gtbox-current')
    Add-Check 'CLI 占用回滚：GUI 替换成功后 CLI move 失败 → 写 FAIL_REPLACE、GUI 从 .gtbox-current 回滚，两哈希均保持当前版本且无临时文件' (
        $r4.Rc -ne 0 -and $r4.Marker -eq 'FAIL_REPLACE' -and $after4.GuiSha -eq $before4.GuiSha -and $after4.CliSha -eq $before4.CliSha -and
        $guiWasReplacedAndRolledBack -and $r4.Log.Contains('FAIL_REPLACE') -and $r4.Log.Contains('rollback complete') -and
        -not $r4.Log.Contains('restored to v1.85.25') -and -not $r4.Marker.StartsWith('OK') -and $temps4.Count -eq 0
    ) "rc=$($r4.Rc) marker=[$($r4.Marker)] guiCurrent=$($after4.GuiSha -eq $before4.GuiSha) cliCurrent=$($after4.CliSha -eq $before4.CliSha) rolledBack=$guiWasReplacedAndRolledBack temps=[$($temps4 -join ',')] log=$($r4.Log -replace "`r?`n",' / ')"
    Add-Check 'CLI 占用回滚：回滚只恢复已替换的 GUI，不错误声称回滚了未曾替换的 CLI；旧 CLI 哈希未落到目标' (
        $after4.CliSha -eq $before4.CliSha -and $after4.CliSha -ne $old4.CliSha -and -not $r4.Log.Contains('rollback restored gtbox-cli.exe')
    ) "cliStillCurrent=$($after4.CliSha -eq $before4.CliSha) logHasCliRollback=$($r4.Log.Contains('rollback restored gtbox-cli.exe'))"
    Add-Check '恢复脚本静态断言：包含 FAIL_REPLACE / FAIL_ROLLBACK 标记、独立 .gtbox-current 回退副本与失败保留证据分支' (
        (Get-Content -Raw -LiteralPath $r3.ScriptPath).Contains('copy /Y /B "%APP%\GTBox.exe.gtbox-current" "%APP%\GTBox.exe"') -and
        (Get-Content -Raw -LiteralPath $r3.ScriptPath).Contains('echo FAIL_ROLLBACK>"%RESULT%"') -and
        (Get-Content -Raw -LiteralPath $r3.ScriptPath).Contains('keeping .gtbox-current files for recovery')
    ) '脚本缺少预期回滚分支'

    # ── 4b) L1 回归：当前缺 CLI 且 CLI 替换失败（预置的暂存 CLI 被占：允许读写共享但拒绝删除）→
    #        GUI 已替换后 CLI move 失败 → FAIL_REPLACE、回滚 GUI；原本无 CLI，回滚后 CLI 仍不存在、不误报 OK ──
    $caseDir = Join-Path $root '恢复 当前缺CLI且替换失败'
    $backup4b = Join-Path $caseDir '旧版 备份'
    $app4b = Join-Path $caseDir '当前 程序'
    $run4b = Join-Path $caseDir '运行'
    New-OldBackup $backup4b $hostnameExe
    New-CurrentApp $app4b $whoamiExe 'CURRENT-CLI-WILL-BE-GONE'
    Remove-Item -LiteralPath (Join-Path $app4b 'gtbox-cli.exe') -Force
    $before4bGui = Get-Sha (Join-Path $app4b 'GTBox.exe')
    $staged4bCli = Join-Path $app4b 'gtbox-cli.exe.gtbox-restore'
    Write-Utf8NoBom $staged4bCli 'PRECREATED-STAGED-CLI'
    $lock4b = $null
    try {
        # 只读访问 + 读写共享：脚本 copy 可覆盖暂存文件、certutil 可读，但不共享 delete → 随后 move 到目标失败。
        $lock4b = [IO.File]::Open($staged4bCli, 'Open', 'Read', 'ReadWrite')
        $r4b = Invoke-Restore $run4b $backup4b $app4b 15
    } finally { if ($lock4b) { $lock4b.Dispose() }; try { Remove-Item -LiteralPath $staged4bCli -Force -ErrorAction SilentlyContinue } catch { } }
    $guiAfter4b = Get-Sha (Join-Path $app4b 'GTBox.exe')
    $cliExists4b = Test-Path -LiteralPath (Join-Path $app4b 'gtbox-cli.exe')
    $currentTemps4b = @(Get-ChildItem -LiteralPath $app4b -Filter '*.gtbox-current' -Force -ErrorAction SilentlyContinue)
    Add-Check '当前缺 CLI 且 CLI 替换失败回滚：写 FAIL_REPLACE、GUI 从 .gtbox-current 回滚为当前版本、回滚后 CLI 仍不存在、不误报 OK、不留 .gtbox-current' (
        $r4b.Rc -ne 0 -and $r4b.Marker -eq 'FAIL_REPLACE' -and
        $r4b.Log.Contains('FAIL_REPLACE') -and $r4b.Log.Contains('rollback restored GTBox.exe from .gtbox-current') -and
        $r4b.Log.Contains('rollback complete') -and -not $r4b.Log.Contains('rollback restored gtbox-cli.exe') -and
        -not $r4b.Log.Contains('restored to v') -and -not $r4b.Log.Contains('FAIL_ROLLBACK') -and
        $guiAfter4b -eq $before4bGui -and -not $cliExists4b -and $currentTemps4b.Count -eq 0
    ) "rc=$($r4b.Rc) marker=[$($r4b.Marker)] guiCurrent=$($guiAfter4b -eq $before4bGui) cliExists=$cliExists4b currentTemps=$($currentTemps4b.Count) log=$($r4b.Log -replace "`r?`n",' / ')"

    # ── 4c) 当前缺 GTBox.exe（GUI）→ 仍必须 FAIL_APP_MISSING，不创建 GUI、不动现有 CLI ──
    $caseDir = Join-Path $root '恢复 当前缺GUI'
    $backup4c = Join-Path $caseDir '旧版 备份'
    $app4c = Join-Path $caseDir '当前 程序'
    $run4c = Join-Path $caseDir '运行'
    New-OldBackup $backup4c $hostnameExe
    New-CurrentApp $app4c $whoamiExe 'CURRENT-CLI-KEEP'
    Remove-Item -LiteralPath (Join-Path $app4c 'GTBox.exe') -Force
    $before4cCli = Get-Sha (Join-Path $app4c 'gtbox-cli.exe')
    $r4c = Invoke-Restore $run4c $backup4c $app4c 10
    $after4cCli = Get-Sha (Join-Path $app4c 'gtbox-cli.exe')
    Add-Check '当前缺 GTBox.exe 仍预检 FAIL_APP_MISSING（仅 GUI 缺失），不创建 GUI、现有 CLI 不变' (
        $r4c.Rc -ne 0 -and $r4c.Marker -eq 'FAIL_APP_MISSING' -and $r4c.Log.Contains('FAIL_APP_MISSING: current GTBox.exe not found') -and
        -not (Test-Path -LiteralPath (Join-Path $app4c 'GTBox.exe')) -and $after4cCli -eq $before4cCli
    ) "rc=$($r4c.Rc) marker=[$($r4c.Marker)] cliUnchanged=$($after4cCli -eq $before4cCli) log=$($r4c.Log -replace "`r?`n",' / ')"

    # ── 5) 源缺失：脚本生成后备份缺 CLI → FAIL_MISSING，两个当前目标都不动、无临时副本 ──
    $caseDir = Join-Path $root '恢复 源缺失'
    $backup5 = Join-Path $caseDir '旧版 备份'
    $app5 = Join-Path $caseDir '当前 程序'
    $run5 = Join-Path $caseDir '运行'
    New-OldBackup $backup5 $hostnameExe
    New-CurrentApp $app5 $whoamiExe 'CURRENT-CLI-MISSING'
    $before5 = Get-AppSnapshot $app5
    $r5 = Invoke-Restore $run5 $backup5 $app5 10 'RemoveCli'
    $after5 = Get-AppSnapshot $app5
    $temps5 = Get-TempArtifacts $app5
    Add-Check '源缺失 CLI：写 FAIL_MISSING、退出非零、两目标哈希与大小完全不变、无临时文件' (
        $r5.Rc -ne 0 -and $r5.Marker -eq 'FAIL_MISSING' -and $after5.GuiSha -eq $before5.GuiSha -and $after5.CliSha -eq $before5.CliSha -and
        $r5.Log.Contains('FAIL_MISSING') -and -not $r5.Log.Contains('restored to v') -and $temps5.Count -eq 0
    ) "rc=$($r5.Rc) marker=[$($r5.Marker)] guiSame=$($after5.GuiSha -eq $before5.GuiSha) cliSame=$($after5.CliSha -eq $before5.CliSha) temps=[$($temps5 -join ',')]"

    # ── 6) 源哈希错误：脚本生成后篡改备份 CLI → certutil 源校验失败，FAIL_SOURCE_HASH，两个当前目标都不动 ──
    $caseDir = Join-Path $root '恢复 源哈希错误'
    $backup6 = Join-Path $caseDir '旧版 备份'
    $app6 = Join-Path $caseDir '当前 程序'
    $run6 = Join-Path $caseDir '运行'
    New-OldBackup $backup6 $hostnameExe
    New-CurrentApp $app6 $whoamiExe 'CURRENT-CLI-TAMPER'
    $before6 = Get-AppSnapshot $app6
    $r6 = Invoke-Restore $run6 $backup6 $app6 10 'TamperCli'
    $after6 = Get-AppSnapshot $app6
    $temps6 = Get-TempArtifacts $app6
    Add-Check '源哈希错误：写 FAIL_SOURCE_HASH、退出非零、两目标哈希与大小完全不变、无临时文件' (
        $r6.Rc -ne 0 -and $r6.Marker -eq 'FAIL_SOURCE_HASH' -and $after6.GuiSha -eq $before6.GuiSha -and $after6.CliSha -eq $before6.CliSha -and
        $r6.Log.Contains('FAIL_SOURCE_HASH') -and -not $r6.Log.Contains('restored to v') -and $temps6.Count -eq 0
    ) "rc=$($r6.Rc) marker=[$($r6.Marker)] guiSame=$($after6.GuiSha -eq $before6.GuiSha) cliSame=$($after6.CliSha -eq $before6.CliSha) temps=[$($temps6 -join ',')]"
}
catch {
    $script:fail++
    Write-Host ("[FAIL] 运行异常：" + $_.Exception.Message) -ForegroundColor Red
    Write-Host $_.ScriptStackTrace -ForegroundColor DarkRed
}
finally {
    Clear-RestoreEnv
    if ($KeepEvidence -or $script:fail -gt 0) { Write-Host "证据目录（保留）：$root" }
    else { try { Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue } catch { } }
}
Write-Host ("结果：PASS={0} FAIL={1}" -f $script:pass, $script:fail)
if ($script:fail -gt 0) { exit 1 } else { exit 0 }
