param([switch]$KeepEvidence)

# 1.85.21 更新/恢复等待过滤运行期验证（不构建 App、不启动真实安装器、不改真实安装目录）：
#   - 在临时目录编译只含 UpdateService.cs / UpdateRunLock.cs 的最小宿主，调用生产 BuildUpdateScript/BuildRestoreScript 生成脚本；
#   - 用改名成 GTBox.exe 的 ping.exe 充当“其他安装目录的 GTBox”“本安装目录的其他 GTBox”；
#   - 用 .cmd 假 Setup 验证更新脚本真的走到了安装步骤；
#   - 中文、空格、&、括号路径经环境变量传入脚本。
# 退出码：0 = 全部 PASS；1 = 存在 FAIL 或运行异常。

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$root = Join-Path ([IO.Path]::GetTempPath()) ('gtbox-waitfilter-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + $PID)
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
function Clear-GtboxEnv {
    @('GTBOX_UPD_SETUP','GTBOX_UPD_APP','GTBOX_UPD_LOG','GTBOX_UPD_RESULT','GTBOX_UPD_PID',
      'GTBOX_RESTORE_BACKUP','GTBOX_RESTORE_APP','GTBOX_RESTORE_LOG','GTBOX_RESTORE_RESULT','GTBOX_RESTORE_PID',
      'GTBOX_WAIT_TARGET','GTBOX_WAIT_PID','GTBOX_WAIT_SECONDS','FAKE_SETUP_LOG') | ForEach-Object {
        Remove-Item "Env:$_" -ErrorAction SilentlyContinue
    }
}
function Start-GtBoxDummy([string]$exePath) {
    # 需要带参数的 ping.exe 副本，进程名（镜像名）由文件名决定为 GTBox.exe。
    $d = Start-Process -FilePath $exePath -ArgumentList '-n','90','127.0.0.1' -WindowStyle Hidden -PassThru
    Start-Sleep -Milliseconds 350
    if ($d.HasExited) { throw "假 GTBox 进程没有保持运行：$exePath" }
    return $d
}
function Stop-Dummy($p) {
    if ($p -and -not $p.HasExited) { try { $p.Kill(); $p.WaitForExit(3000) | Out-Null } catch { } }
    if ($p) { try { $p.Dispose() } catch { } }
}
function Wait-Cmd($proc, [int]$timeoutMs) {
    if (-not $proc.WaitForExit($timeoutMs)) { try { $proc.Kill() } catch { }; throw "cmd 超时未退出：$timeoutMs ms" }
    return $proc.ExitCode
}

try {
    [IO.Directory]::CreateDirectory($root) | Out-Null
    $win = Join-Path $env:WINDIR 'System32'
    $pingExe = Join-Path $win 'ping.exe'
    $hostnameExe = Join-Path $win 'hostname.exe'
    if (-not (Test-Path -LiteralPath $pingExe) -or -not (Test-Path -LiteralPath $hostnameExe)) { throw '找不到 ping.exe / hostname.exe' }

    # ── 0) 生成只链接生产脚本方法的临时宿主并构建 ──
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
    Write-Utf8NoBom (Join-Path $hdir 'waitfilter-harness.csproj') $csproj
    Write-Utf8NoBom (Join-Path $hdir 'Stubs.cs') @'
namespace GTBox.Core
{
    public static class AppPaths { public static string DataDir => Path.Combine(Path.GetTempPath(), "gtbox-waitfilter-harness-data"); }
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
using GTBox.App;

if (args.Length < 2) { Console.Error.WriteLine("usage"); return 2; }
var mode = args[0];
var outDir = args[1];
Directory.CreateDirectory(outDir);
if (mode == "update")
{
    var setup = args[2]; var version = args[3]; var appDir = args[4]; var log = args[5];
    var pid = int.Parse(args[6]); var timeout = int.Parse(args[7]);
    var script = UpdateService.BuildUpdateScript(setup, version, appDir, log, pid > 0 ? pid : null, timeout);
    File.WriteAllText(Path.Combine(outDir, "apply-update.cmd"), script, new UTF8Encoding(false));
    var result = Path.Combine(outDir, "update-result.txt");
    var vbs = UpdateService.BuildUpdateLauncherVbs(Path.Combine(outDir, "apply-update.cmd"), setup, appDir, log, result, pid > 0 ? pid : null);
    File.WriteAllText(Path.Combine(outDir, "apply-update.vbs"), vbs, new UnicodeEncoding(false, true));
    Console.WriteLine($"ascii={script.All(c => c < 128)} len={script.Length}");
    return 0;
}
if (mode == "restore")
{
    var backup = args[2]; var appDir = args[3]; var log = args[4]; var result = args[5];
    var version = args[10];
    var manifest = new UpdateService.BackupManifest { FromVersion = version, SourceAppDir = appDir, CreatedAt = "2026-12-18T10:00:00+08:00" };
    // 新恢复脚本会校验暂存/目标文件大小必须等于 manifest.Size，这里必须写真实文件大小而不是占位值。
    var exePath = Path.Combine(backup, "bin", "GTBox.exe");
    manifest.Files.Add(new UpdateService.BackupFileEntry { RelativePath = "bin/GTBox.exe", Size = new FileInfo(exePath).Length, Sha256 = args[6] });
    if (args[7] != "-")
    {
        var cliPath = Path.Combine(backup, "bin", "gtbox-cli.exe");
        manifest.Files.Add(new UpdateService.BackupFileEntry { RelativePath = "bin/gtbox-cli.exe", Size = new FileInfo(cliPath).Length, Sha256 = args[7] });
    }
    var pid = int.Parse(args[8]); var timeout = int.Parse(args[9]);
    var script = UpdateService.BuildRestoreScript(backup, appDir, log, result, manifest, pid > 0 ? pid : null, timeout);
    File.WriteAllText(Path.Combine(outDir, "restore-last.cmd"), script, new UTF8Encoding(false));
    var vbs = UpdateService.BuildRestoreLauncherVbs(Path.Combine(outDir, "restore-last.cmd"), backup, appDir, log, result, pid > 0 ? pid : null);
    File.WriteAllText(Path.Combine(outDir, "restore-last.vbs"), vbs, new UnicodeEncoding(false, true));
    Console.WriteLine($"ascii={script.All(c => c < 128)} len={script.Length}");
    return 0;
}
return 2;
'@
    $buildOut = & dotnet build (Join-Path $hdir 'waitfilter-harness.csproj') -v q --nologo 2>&1
    if ($LASTEXITCODE -ne 0) { $buildOut | Write-Host; throw '临时宿主构建失败' }
    $dll = Get-ChildItem -LiteralPath (Join-Path $hdir 'bin') -Recurse -Filter 'waitfilter-harness.dll' | Select-Object -First 1
    if (-not $dll) { throw '找不到临时宿主 dll' }
    function Invoke-Gen([string[]]$genArgs) {
        $out = & dotnet $dll.FullName @genArgs 2>&1
        if ($LASTEXITCODE -ne 0) { throw ("脚本生成失败：" + ($out -join ' / ')) }
        return ($out -join ' ')
    }

    # ── 公共：假 Setup（纯 ASCII 内容，写入由 FAKE_SETUP_LOG 指定的 ASCII 日志） ──
    $setupDir = Join-Path $root '安装包 & 空格'
    [IO.Directory]::CreateDirectory($setupDir) | Out-Null
    # 假 Setup 必须是可执行文件：.cmd 若被不带 call 地调用，控制权不会回到更新脚本（真实 Setup 是 exe）。
    $fakeProj = Join-Path $root 'fake-setup-src'
    [IO.Directory]::CreateDirectory($fakeProj) | Out-Null
    Write-Utf8NoBom (Join-Path $fakeProj 'fake-setup.csproj') @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><AssemblyName>fake-setup</AssemblyName></PropertyGroup>
</Project>
"@
    Write-Utf8NoBom (Join-Path $fakeProj 'Program.cs') @'
var log = Environment.GetEnvironmentVariable("FAKE_SETUP_LOG") ?? "";
if (log.Length > 0) File.AppendAllText(log, "FAKE_SETUP_RAN " + string.Join(" ", args) + "\r\n");
return 0;
'@
    $fakeBuild = & dotnet build (Join-Path $fakeProj 'fake-setup.csproj') -v q --nologo 2>&1
    if ($LASTEXITCODE -ne 0) { $fakeBuild | Write-Host; throw '假 Setup 构建失败' }
    $fakeExe = Get-ChildItem -LiteralPath (Join-Path $fakeProj 'bin') -Recurse -Filter 'fake-setup.exe' | Select-Object -First 1
    $setup = Join-Path $setupDir 'fake-setup.exe'
    # apphost 按程序集原名查找 dll/runtimeconfig/deps：保持文件名不变，只把整个输出目录复制到含 & 和空格的目录。
    Get-ChildItem -LiteralPath $fakeExe.DirectoryName -Filter 'fake-setup.*' | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $setupDir $_.Name) -Force
    }
    $otherDir = Join-Path $root '其他 安装 & 目录 (别处)'
    [IO.Directory]::CreateDirectory($otherDir) | Out-Null
    $otherExe = Join-Path $otherDir 'GTBox.exe'
    Copy-Item -LiteralPath $pingExe -Destination $otherExe -Force

    # ── 1) 更新：其他安装目录的 GTBox.exe 在运行，本目录无进程 → 不阻塞，很快进入安装并写 OK ──
    $app1 = Join-Path $root '程序 A & 空格 (主)\GTBox'
    [IO.Directory]::CreateDirectory($app1) | Out-Null
    Copy-Item -LiteralPath $hostnameExe -Destination (Join-Path $app1 'GTBox.exe') -Force
    $run = Join-Path $root 'run-update-other-decoy'
    $gen = Invoke-Gen @('update', $run, $setup, '1.85.25', $app1, (Join-Path $run 'update.log'), '0', '15')
    $decoy = $null
    try {
        $decoy = Start-GtBoxDummy $otherExe
        $env:GTBOX_UPD_SETUP = $setup; $env:GTBOX_UPD_APP = $app1
        $env:GTBOX_UPD_LOG = Join-Path $run 'update.log'; $env:GTBOX_UPD_RESULT = Join-Path $run 'update-result.txt'
        $env:FAKE_SETUP_LOG = Join-Path $run 'fake-setup.log'
        Remove-Item Env:GTBOX_UPD_PID -ErrorAction SilentlyContinue
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $p = Start-Process -FilePath 'cmd.exe' -ArgumentList '/d','/c',"`"$(Join-Path $run 'apply-update.cmd')`"" -WindowStyle Hidden -PassThru
        $rc = Wait-Cmd $p 40000
        $sw.Stop()
        $marker = if (Test-Path -LiteralPath (Join-Path $run 'update-result.txt')) { (Get-Content -Raw -LiteralPath (Join-Path $run 'update-result.txt')).Trim() } else { '<missing>' }
        $log = if (Test-Path -LiteralPath (Join-Path $run 'update.log')) { Get-Content -Raw -LiteralPath (Join-Path $run 'update.log') } else { '' }
        Add-Check '更新：其他目录 GTBox.exe 在运行时不被阻塞并成功写 OK' (
            $rc -eq 0 -and $marker -eq 'OK' -and (Test-Path -LiteralPath (Join-Path $run 'fake-setup.log')) -and
            $log.Contains('installer exit code 0') -and -not $log.Contains('FAIL_TIMEOUT') -and $sw.Elapsed.TotalSeconds -lt 12 -and $gen.Contains('ascii=True')
        ) "rc=$rc marker=[$marker] elapsed=$([math]::Round($sw.Elapsed.TotalSeconds,1))s log=$($log -replace "`r?`n",' / ')"
    } finally { Stop-Dummy $decoy }

    # ── 2) 更新：本安装目录的其他 GTBox.exe 必须等待；退出后才进入安装 ──
    $app2 = Join-Path $root '程序 B & 空格 (主)\GTBox'
    [IO.Directory]::CreateDirectory($app2) | Out-Null
    $app2Exe = Join-Path $app2 'GTBox.exe'
    Copy-Item -LiteralPath $pingExe -Destination $app2Exe -Force
    $run = Join-Path $root 'run-update-same-dir'
    $gen = Invoke-Gen @('update', $run, $setup, '1.85.25', $app2, (Join-Path $run 'update.log'), '0', '30')
    $same = $null
    try {
        $same = Start-GtBoxDummy $app2Exe
        $env:GTBOX_UPD_SETUP = $setup; $env:GTBOX_UPD_APP = $app2
        $env:GTBOX_UPD_LOG = Join-Path $run 'update.log'; $env:GTBOX_UPD_RESULT = Join-Path $run 'update-result.txt'
        $env:FAKE_SETUP_LOG = Join-Path $run 'fake-setup.log'
        Remove-Item Env:GTBOX_UPD_PID -ErrorAction SilentlyContinue
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $p = Start-Process -FilePath 'cmd.exe' -ArgumentList '/d','/c',"`"$(Join-Path $run 'apply-update.cmd')`"" -WindowStyle Hidden -PassThru
        Start-Sleep -Seconds 4
        $blocked = -not $p.HasExited
        $notInstalledYet = -not (Test-Path -LiteralPath (Join-Path $run 'fake-setup.log'))
        $logMid = if (Test-Path -LiteralPath (Join-Path $run 'update.log')) { Get-Content -Raw -LiteralPath (Join-Path $run 'update.log') } else { '' }
        Stop-Dummy $same; $same = $null
        # 让脚本最终重启的是秒退的 hostname.exe，而不是带交互输入的 ping.exe。
        for ($i = 0; $i -lt 20; $i++) { try { Copy-Item -LiteralPath $hostnameExe -Destination $app2Exe -Force; break } catch { Start-Sleep -Milliseconds 150 } }
        $rc = Wait-Cmd $p 40000
        $sw.Stop()
        $marker = if (Test-Path -LiteralPath (Join-Path $run 'update-result.txt')) { (Get-Content -Raw -LiteralPath (Join-Path $run 'update-result.txt')).Trim() } else { '<missing>' }
        Add-Check '更新：同目录其他 GTBox.exe 未退出前停在等待阶段（不提前安装）' ($blocked -and $notInstalledYet -and $logMid.Contains('waiting for GTBox to exit') -and -not $logMid.Contains('installer exit code')) "blocked=$blocked notInstalledYet=$notInstalledYet"
        Add-Check '更新：同目录 GTBox.exe 全部退出后才安装并写 OK' ($rc -eq 0 -and $marker -eq 'OK' -and (Test-Path -LiteralPath (Join-Path $run 'fake-setup.log')) -and $sw.Elapsed.TotalSeconds -ge 4) "rc=$rc marker=[$marker] elapsed=$([math]::Round($sw.Elapsed.TotalSeconds,1))s"
    } finally { Stop-Dummy $same }

    # ── 3) 更新：同目录实例一直不退出 → 超时写 FAIL_TIMEOUT，不运行安装器、不写 OK ──
    $app3 = Join-Path $root '程序 C & 空格 (主)\GTBox'
    [IO.Directory]::CreateDirectory($app3) | Out-Null
    $app3Exe = Join-Path $app3 'GTBox.exe'
    Copy-Item -LiteralPath $pingExe -Destination $app3Exe -Force
    $run = Join-Path $root 'run-update-timeout'
    $gen = Invoke-Gen @('update', $run, $setup, '1.85.25', $app3, (Join-Path $run 'update.log'), '0', '4')
    $same = $null
    try {
        $same = Start-GtBoxDummy $app3Exe
        $env:GTBOX_UPD_SETUP = $setup; $env:GTBOX_UPD_APP = $app3
        $env:GTBOX_UPD_LOG = Join-Path $run 'update.log'; $env:GTBOX_UPD_RESULT = Join-Path $run 'update-result.txt'
        $env:FAKE_SETUP_LOG = Join-Path $run 'fake-setup.log'
        Remove-Item Env:GTBOX_UPD_PID -ErrorAction SilentlyContinue
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $p = Start-Process -FilePath 'cmd.exe' -ArgumentList '/d','/c',"`"$(Join-Path $run 'apply-update.cmd')`"" -WindowStyle Hidden -PassThru
        $rc = Wait-Cmd $p 30000
        $sw.Stop()
        $marker = if (Test-Path -LiteralPath (Join-Path $run 'update-result.txt')) { (Get-Content -Raw -LiteralPath (Join-Path $run 'update-result.txt')).Trim() } else { '<missing>' }
        $log = if (Test-Path -LiteralPath (Join-Path $run 'update.log')) { Get-Content -Raw -LiteralPath (Join-Path $run 'update.log') } else { '' }
        Add-Check '更新：等待超时写 FAIL_TIMEOUT、不运行安装器、不误报成功' (
            $rc -ne 0 -and $marker -eq 'FAIL_TIMEOUT' -and -not (Test-Path -LiteralPath (Join-Path $run 'fake-setup.log')) -and $log.Contains('FAIL_TIMEOUT') -and $sw.Elapsed.TotalSeconds -lt 20
        ) "rc=$rc marker=[$marker] elapsed=$([math]::Round($sw.Elapsed.TotalSeconds,1))s"
    } finally { Stop-Dummy $same }

    # ── 恢复公共素材 ──
    $backupDir = Join-Path $root '备份 & 数据\pre-update-20261218-100005'
    $backupBin = Join-Path $backupDir 'bin'
    [IO.Directory]::CreateDirectory($backupBin) | Out-Null
    Copy-Item -LiteralPath $hostnameExe -Destination (Join-Path $backupBin 'GTBox.exe') -Force
    Write-Utf8NoBom (Join-Path $backupBin 'gtbox-cli.exe') 'NEW-CLI-1.85.25'
    $shaExe = (Get-FileHash -LiteralPath (Join-Path $backupBin 'GTBox.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
    $shaCli = (Get-FileHash -LiteralPath (Join-Path $backupBin 'gtbox-cli.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
    function Reset-App([string]$app, [string]$currentCli) {
        [IO.Directory]::CreateDirectory($app) | Out-Null
        Copy-Item -LiteralPath $pingExe -Destination (Join-Path $app 'GTBox.exe') -Force
        Write-Utf8NoBom (Join-Path $app 'gtbox-cli.exe') $currentCli
    }
    function Set-RestoreEnv([string]$runDir, [string]$app) {
        $env:GTBOX_RESTORE_BACKUP = $backupDir; $env:GTBOX_RESTORE_APP = $app
        $env:GTBOX_RESTORE_LOG = Join-Path $runDir 'restore.log'; $env:GTBOX_RESTORE_RESULT = Join-Path $runDir 'restore-result.txt'
        Remove-Item Env:GTBOX_RESTORE_PID -ErrorAction SilentlyContinue
        Remove-Item Env:GTBOX_UPD_PID -ErrorAction SilentlyContinue
    }

    # ── 4) 恢复：其他安装目录的 GTBox.exe 在运行，本目录无进程 → 不阻塞并成功恢复、校验、写 OK ──
    $app4 = Join-Path $root '恢复 程序 & 空格 (主)\GTBox'
    Reset-App $app4 'OLD-CLI-1.85.21'
    $run = Join-Path $root 'run-restore-other-decoy'
    $gen = Invoke-Gen @('restore', $run, $backupDir, $app4, (Join-Path $run 'restore.log'), (Join-Path $run 'restore-result.txt'), $shaExe, $shaCli, '0', '15', '1.85.25')
    $decoy = $null
    try {
        $decoy = Start-GtBoxDummy $otherExe
        Set-RestoreEnv $run $app4
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $p = Start-Process -FilePath 'cmd.exe' -ArgumentList '/d','/c',"`"$(Join-Path $run 'restore-last.cmd')`"" -WindowStyle Hidden -PassThru
        $rc = Wait-Cmd $p 40000
        $sw.Stop()
        $marker = if (Test-Path -LiteralPath (Join-Path $run 'restore-result.txt')) { (Get-Content -Raw -LiteralPath (Join-Path $run 'restore-result.txt')).Trim() } else { '<missing>' }
        $log = if (Test-Path -LiteralPath (Join-Path $run 'restore.log')) { Get-Content -Raw -LiteralPath (Join-Path $run 'restore.log') } else { '' }
        $appExeHash = (Get-FileHash -LiteralPath (Join-Path $app4 'GTBox.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
        $appCliHash = (Get-FileHash -LiteralPath (Join-Path $app4 'gtbox-cli.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
        Add-Check '恢复：其他目录 GTBox.exe 在运行时不阻塞，替换并校验成功写 OK（纯 ASCII 脚本）' (
            $rc -eq 0 -and $marker -eq 'OK v1.85.25' -and $log.Contains('restored to v1.85.25') -and
            $appExeHash -eq $shaExe -and $appCliHash -eq $shaCli -and $sw.Elapsed.TotalSeconds -lt 12 -and $gen.Contains('ascii=True') -and
            -not (Test-Path -LiteralPath (Join-Path $app4 'GTBox.exe.gtbox-restore'))
        ) "rc=$rc marker=[$marker] exeHashMatch=$($appExeHash -eq $shaExe) cliHashMatch=$($appCliHash -eq $shaCli) elapsed=$([math]::Round($sw.Elapsed.TotalSeconds,1))s"
    } finally { Stop-Dummy $decoy }

    # ── 5) 恢复：本目录 GTBox.exe 一直不退出 → 超时写 FAIL_TIMEOUT，旧文件原样保留 ──
    $app5 = Join-Path $root '恢复 程序 D & 空格 (主)\GTBox'
    Reset-App $app5 'OLD-CLI-D'
    $oldExeHash = (Get-FileHash -LiteralPath (Join-Path $app5 'GTBox.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
    $run = Join-Path $root 'run-restore-timeout'
    $gen = Invoke-Gen @('restore', $run, $backupDir, $app5, (Join-Path $run 'restore.log'), (Join-Path $run 'restore-result.txt'), $shaExe, $shaCli, '0', '4', '1.85.25')
    $same = $null
    try {
        $same = Start-GtBoxDummy (Join-Path $app5 'GTBox.exe')
        Set-RestoreEnv $run $app5
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $p = Start-Process -FilePath 'cmd.exe' -ArgumentList '/d','/c',"`"$(Join-Path $run 'restore-last.cmd')`"" -WindowStyle Hidden -PassThru
        $rc = Wait-Cmd $p 30000
        $sw.Stop()
        $marker = if (Test-Path -LiteralPath (Join-Path $run 'restore-result.txt')) { (Get-Content -Raw -LiteralPath (Join-Path $run 'restore-result.txt')).Trim() } else { '<missing>' }
        $log = if (Test-Path -LiteralPath (Join-Path $run 'restore.log')) { Get-Content -Raw -LiteralPath (Join-Path $run 'restore.log') } else { '' }
        $nowExeHash = (Get-FileHash -LiteralPath (Join-Path $app5 'GTBox.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
        $staged = @(Get-ChildItem -LiteralPath $app5 -Filter '*.gtbox-restore' -ErrorAction SilentlyContinue).Count
        Add-Check '恢复：等待本目录 GTBox.exe 超时写 FAIL_TIMEOUT，不写 OK、不动旧文件' (
            $rc -ne 0 -and $marker -eq 'FAIL_TIMEOUT' -and $log.Contains('FAIL_TIMEOUT') -and $nowExeHash -eq $oldExeHash -and $staged -eq 0 -and $sw.Elapsed.TotalSeconds -lt 20
        ) "rc=$rc marker=[$marker] oldExeUnchanged=$($nowExeHash -eq $oldExeHash) staged=$staged elapsed=$([math]::Round($sw.Elapsed.TotalSeconds,1))s"
    } finally { Stop-Dummy $same }

    # ── 6) 恢复：CLI 被“允许读”的句柄占用 → 当前版本备份可通过，GUI 替换成功、CLI move 失败
    #        → 回滚已替换的 GUI → 两文件保持旧版并写 FAIL_REPLACE（不再有 FAIL_MOVE），不误报 OK、不留临时副本 ──
    $app6 = Join-Path $root '恢复 程序 E & 空格 (主)\GTBox'
    Reset-App $app6 'OLD-CLI-E'
    $target6Gui = Join-Path $app6 'GTBox.exe'
    $target6Cli = Join-Path $app6 'gtbox-cli.exe'
    $oldExeHash = (Get-FileHash -LiteralPath $target6Gui -Algorithm SHA256).Hash.ToLowerInvariant()
    $oldCliHash = (Get-FileHash -LiteralPath $target6Cli -Algorithm SHA256).Hash.ToLowerInvariant()
    $run = Join-Path $root 'run-restore-replace-fail'
    $gen = Invoke-Gen @('restore', $run, $backupDir, $app6, (Join-Path $run 'restore.log'), (Join-Path $run 'restore-result.txt'), $shaExe, $shaCli, '0', '10', '1.85.25')
    $lock = $null
    try {
        Set-RestoreEnv $run $app6
        # FileAccess.Read + FileShare.Read：允许读共享（备份当前 CLI、fc 校验可用），但不允许写入/删除，CLI 目标 move 被占用而失败。
        $lock = [IO.File]::Open($target6Cli, 'Open', 'Read', 'Read')
        $p = Start-Process -FilePath 'cmd.exe' -ArgumentList '/d','/c',"`"$(Join-Path $run 'restore-last.cmd')`"" -WindowStyle Hidden -PassThru
        $rc = Wait-Cmd $p 30000
        $lock.Dispose(); $lock = $null
        $marker = if (Test-Path -LiteralPath (Join-Path $run 'restore-result.txt')) { (Get-Content -Raw -LiteralPath (Join-Path $run 'restore-result.txt')).Trim() } else { '<missing>' }
        $log = if (Test-Path -LiteralPath (Join-Path $run 'restore.log')) { Get-Content -Raw -LiteralPath (Join-Path $run 'restore.log') } else { '' }
        $nowExeHash = (Get-FileHash -LiteralPath $target6Gui -Algorithm SHA256).Hash.ToLowerInvariant()
        $nowCliHash = (Get-FileHash -LiteralPath $target6Cli -Algorithm SHA256).Hash.ToLowerInvariant()
        $staged = @(Get-ChildItem -LiteralPath $app6 -Filter '*.gtbox-restore' -ErrorAction SilentlyContinue).Count
        $current = @(Get-ChildItem -LiteralPath $app6 -Filter '*.gtbox-current' -ErrorAction SilentlyContinue).Count
        Add-Check '恢复：CLI 被读共享占用→GUI 替换后回滚两文件、写 FAIL_REPLACE、两文件保持旧版且不误报 OK' (
            $rc -ne 0 -and $marker -eq 'FAIL_REPLACE' -and $log.Contains('FAIL_REPLACE') -and $log.Contains('rollback complete') -and
            $log.Contains('rollback restored GTBox.exe') -and $nowExeHash -eq $oldExeHash -and $nowCliHash -eq $oldCliHash -and
            $staged -eq 0 -and $current -eq 0 -and -not $log.Contains('restored to v')
        ) "rc=$rc marker=[$marker] guiUnchanged=$($nowExeHash -eq $oldExeHash) cliUnchanged=$($nowCliHash -eq $oldCliHash) staged=$staged current=$current log=$($log -replace "`r?`n",' / ')"
    } finally { if ($lock) { $lock.Dispose() } }

    # ── 7) 恢复：manifest 缺少 gtbox-cli.exe 时拒绝生成恢复脚本（成对恢复约束） ──
    $app7 = Join-Path $root '恢复 程序 F & 空格 (主)\GTBox'
    Reset-App $app7 'OLD-CLI-F'
    $run7 = Join-Path $root 'run-restore-manifest-no-cli'
    # 这里故意让生成器抛 InvalidDataException：.NET 未处理异常写 stderr，Windows PowerShell 5.1 在
    # $ErrorActionPreference='Stop' 时会把它当成终止错误，需临时放宽以读取真实退出码与输出。
    $oldEap7 = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $out7 = & dotnet $dll.FullName restore $run7 $backupDir $app7 (Join-Path $run7 'restore.log') (Join-Path $run7 'restore-result.txt') $shaExe '-' '0' '10' '1.85.25' 2>&1
        $code7 = $LASTEXITCODE
    } finally { $ErrorActionPreference = $oldEap7 }
    $text7 = ($out7 | Out-String)
    Add-Check '恢复：manifest 缺 gtbox-cli.exe 时 BuildRestoreScript 拒绝生成（抛 InvalidDataException）' (
        $code7 -ne 0 -and $text7.Contains('gtbox-cli.exe') -and -not (Test-Path -LiteralPath (Join-Path $run7 'restore-last.cmd'))
    ) "code=$code7 output=$($text7 -replace "`r?`n",' / ')"

    # ── 8) 恢复：备份源 gtbox-cli.exe 哈希与 manifest 不符 → FAIL_SOURCE_HASH，现有两文件都不动 ──
    $app8 = Join-Path $root '恢复 程序 G & 空格 (主)\GTBox'
    Reset-App $app8 'OLD-CLI-G'
    $oldExe8 = (Get-FileHash -LiteralPath (Join-Path $app8 'GTBox.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
    $oldCli8 = (Get-FileHash -LiteralPath (Join-Path $app8 'gtbox-cli.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
    $run = Join-Path $root 'run-restore-source-bad'
    $badCliSha = '0' * 64
    $gen = Invoke-Gen @('restore', $run, $backupDir, $app8, (Join-Path $run 'restore.log'), (Join-Path $run 'restore-result.txt'), $shaExe, $badCliSha, '0', '10', '1.85.25')
    Set-RestoreEnv $run $app8
    $p = Start-Process -FilePath 'cmd.exe' -ArgumentList '/d','/c',"`"$(Join-Path $run 'restore-last.cmd')`"" -WindowStyle Hidden -PassThru
    $rc = Wait-Cmd $p 30000
    $marker = if (Test-Path -LiteralPath (Join-Path $run 'restore-result.txt')) { (Get-Content -Raw -LiteralPath (Join-Path $run 'restore-result.txt')).Trim() } else { '<missing>' }
    $log = if (Test-Path -LiteralPath (Join-Path $run 'restore.log')) { Get-Content -Raw -LiteralPath (Join-Path $run 'restore.log') } else { '' }
    $nowExe8 = (Get-FileHash -LiteralPath (Join-Path $app8 'GTBox.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
    $nowCli8 = (Get-FileHash -LiteralPath (Join-Path $app8 'gtbox-cli.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
    $temps8 = @(Get-ChildItem -LiteralPath $app8 -Filter '*.gtbox-*' -ErrorAction SilentlyContinue).Count
    Add-Check '恢复：备份源 CLI 哈希不符写 FAIL_SOURCE_HASH，现有两文件不变、无临时副本' (
        $rc -ne 0 -and $marker -eq 'FAIL_SOURCE_HASH' -and $log.Contains('FAIL_SOURCE_HASH') -and
        $nowExe8 -eq $oldExe8 -and $nowCli8 -eq $oldCli8 -and $temps8 -eq 0
    ) "rc=$rc marker=[$marker] guiUnchanged=$($nowExe8 -eq $oldExe8) cliUnchanged=$($nowCli8 -eq $oldCli8) temps=$temps8"

    # ── 9) 恢复（L1 回归）：当前安装目录缺 gtbox-cli.exe（被删/被杀软隔离）→ 不再 FAIL_APP_MISSING，
    #        仍用备份恢复两旧 EXE（含把备份的旧 CLI 放入 APP），写 OK、退出 0 ──
    $app9 = Join-Path $root '恢复 程序 H & 空格 (主)\GTBox'
    Reset-App $app9 'OLD-CLI-H'
    Remove-Item -LiteralPath (Join-Path $app9 'gtbox-cli.exe') -Force
    $run = Join-Path $root 'run-restore-current-cli-missing-ok'
    $gen = Invoke-Gen @('restore', $run, $backupDir, $app9, (Join-Path $run 'restore.log'), (Join-Path $run 'restore-result.txt'), $shaExe, $shaCli, '0', '10', '1.85.25')
    Set-RestoreEnv $run $app9
    $p = Start-Process -FilePath 'cmd.exe' -ArgumentList '/d','/c',"`"$(Join-Path $run 'restore-last.cmd')`"" -WindowStyle Hidden -PassThru
    $rc = Wait-Cmd $p 30000
    $marker = if (Test-Path -LiteralPath (Join-Path $run 'restore-result.txt')) { (Get-Content -Raw -LiteralPath (Join-Path $run 'restore-result.txt')).Trim() } else { '<missing>' }
    $log = if (Test-Path -LiteralPath (Join-Path $run 'restore.log')) { Get-Content -Raw -LiteralPath (Join-Path $run 'restore.log') } else { '' }
    $nowExe9 = (Get-FileHash -LiteralPath (Join-Path $app9 'GTBox.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
    $nowCli9 = if (Test-Path -LiteralPath (Join-Path $app9 'gtbox-cli.exe')) { (Get-FileHash -LiteralPath (Join-Path $app9 'gtbox-cli.exe') -Algorithm SHA256).Hash.ToLowerInvariant() } else { '<missing>' }
    $temps9 = @(Get-ChildItem -LiteralPath $app9 -Filter '*.gtbox-*' -ErrorAction SilentlyContinue).Count
    Add-Check '恢复：当前目录缺 gtbox-cli.exe 时仍成功恢复备份的两旧 EXE（GUI+CLI 哈希均等于旧版），写 OK、退出 0、无临时副本' (
        $rc -eq 0 -and $marker -eq 'OK v1.85.25' -and $log.Contains('restored to v1.85.25') -and
        -not $log.Contains('FAIL_APP_MISSING') -and $nowExe9 -eq $shaExe -and $nowCli9 -eq $shaCli -and $temps9 -eq 0
    ) "rc=$rc marker=[$marker] guiOld=$($nowExe9 -eq $shaExe) cliOld=$($nowCli9 -eq $shaCli) temps=$temps9 log=$($log -replace "`r?`n",' / ')"

    # ── 10) 恢复（L1 回归）：当前缺 CLI 且 CLI 替换失败（预置的暂存 CLI 被占：允许读写但拒绝删除共享）→
    #        GUI 先替换成功，CLI move 失败 → 回滚 GUI；原本无 CLI，回滚后 CLI 仍不存在、不误报 OK ──
    $app10 = Join-Path $root '恢复 程序 I & 空格 (主)\GTBox'
    Reset-App $app10 'OLD-CLI-I'
    Remove-Item -LiteralPath (Join-Path $app10 'gtbox-cli.exe') -Force
    $target10Gui = Join-Path $app10 'GTBox.exe'
    $oldExe10 = (Get-FileHash -LiteralPath $target10Gui -Algorithm SHA256).Hash.ToLowerInvariant()
    $staged10Cli = Join-Path $app10 'gtbox-cli.exe.gtbox-restore'
    Write-Utf8NoBom $staged10Cli 'PRECREATED-STAGED-CLI'
    $run = Join-Path $root 'run-restore-missing-cli-replace-fail'
    $gen = Invoke-Gen @('restore', $run, $backupDir, $app10, (Join-Path $run 'restore.log'), (Join-Path $run 'restore-result.txt'), $shaExe, $shaCli, '0', '10', '1.85.25')
    $lock10 = $null
    try {
        Set-RestoreEnv $run $app10
        # 允许脚本 copy 覆盖暂存 CLI 并 certutil 读取，但不共享 delete：move 到目标时因句柄占用失败。
        $lock10 = [IO.File]::Open($staged10Cli, 'Open', 'Read', 'ReadWrite')
        $p = Start-Process -FilePath 'cmd.exe' -ArgumentList '/d','/c',"`"$(Join-Path $run 'restore-last.cmd')`"" -WindowStyle Hidden -PassThru
        $log10Path = Join-Path $run 'restore.log'
        # 看到 GUI 已回滚（或脚本结束）就释放暂存文件，让脚本随后的临时文件清理能够删除 CLI 暂存副本。
        $sw10 = [Diagnostics.Stopwatch]::StartNew()
        while (-not $p.HasExited -and $sw10.Elapsed.TotalSeconds -lt 15) {
            $mid = if (Test-Path -LiteralPath $log10Path) { Get-Content -Raw -LiteralPath $log10Path } else { '' }
            if ($mid.Contains('rollback restored GTBox.exe') -or $mid.Contains('FAIL_ROLLBACK')) { break }
            Start-Sleep -Milliseconds 40
        }
        $lock10.Dispose(); $lock10 = $null
        $rc = Wait-Cmd $p 30000
        $marker = if (Test-Path -LiteralPath (Join-Path $run 'restore-result.txt')) { (Get-Content -Raw -LiteralPath (Join-Path $run 'restore-result.txt')).Trim() } else { '<missing>' }
        $log = if (Test-Path -LiteralPath $log10Path) { Get-Content -Raw -LiteralPath $log10Path } else { '' }
        $nowExe10 = (Get-FileHash -LiteralPath $target10Gui -Algorithm SHA256).Hash.ToLowerInvariant()
        $cliExists10 = Test-Path -LiteralPath (Join-Path $app10 'gtbox-cli.exe')
        $temps10 = @(Get-ChildItem -LiteralPath $app10 -Filter '*.gtbox-*' -ErrorAction SilentlyContinue | ForEach-Object { $_.Name } | Sort-Object)
        $currentTemps10 = @($temps10 | Where-Object { $_ -like '*.gtbox-current' })
        $unexpectedRestore10 = @($temps10 | Where-Object { $_ -ne 'gtbox-cli.exe.gtbox-restore' })
        Add-Check '恢复：当前缺 CLI 且 CLI 替换失败→写 FAIL_REPLACE、GUI 从 .gtbox-current 回滚、回滚后 CLI 仍不存在且不误报 OK' (
            $rc -ne 0 -and $marker -eq 'FAIL_REPLACE' -and
            $log.Contains('FAIL_REPLACE') -and $log.Contains('rollback restored GTBox.exe from .gtbox-current') -and
            $log.Contains('rollback complete') -and -not $log.Contains('rollback restored gtbox-cli.exe') -and
            -not $log.Contains('restored to v') -and $nowExe10 -eq $oldExe10 -and -not $cliExists10
        ) "rc=$rc marker=[$marker] guiUnchanged=$($nowExe10 -eq $oldExe10) cliExists=$cliExists10 temps=[$($temps10 -join ',')] log=$($log -replace "`r?`n",' / ')"
        # 注：本用例由测试进程故意长期占用 gtbox-cli.exe.gtbox-restore（不共享 delete），脚本回滚收尾时的 del 无法删除它；
        # 真实场景中占用随即结束，下一轮开始前的 del 会清掉。这里只断言没有 .gtbox-current、没有其他暂存残留，且回滚后无新 CLI；
        # 释放测试句柄后由测试自行清掉注入的暂存文件。
        Add-Check '恢复：缺 CLI 替换失败回滚后不留 .gtbox-current 等回退证据，也不留下新 CLI（仅剩测试故意锁住的 CLI 暂存文件）' (
            -not $cliExists10 -and $currentTemps10.Count -eq 0 -and $unexpectedRestore10.Count -eq 0 -and $temps10.Count -le 1
        ) "cliExists=$cliExists10 temps=[$($temps10 -join ',')]"
    } finally { if ($lock10) { $lock10.Dispose() } }
    try { Remove-Item -LiteralPath $staged10Cli -Force -ErrorAction SilentlyContinue } catch { }

    # ── 11) 恢复：当前安装目录缺 GTBox.exe（GUI）→ 仍必须预检 FAIL_APP_MISSING，不触碰现有 CLI ──
    $app11 = Join-Path $root '恢复 程序 J & 空格 (主)\GTBox'
    Reset-App $app11 'OLD-CLI-J'
    Remove-Item -LiteralPath (Join-Path $app11 'GTBox.exe') -Force
    $oldCli11 = (Get-FileHash -LiteralPath (Join-Path $app11 'gtbox-cli.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
    $run = Join-Path $root 'run-restore-app-missing-gui'
    $gen = Invoke-Gen @('restore', $run, $backupDir, $app11, (Join-Path $run 'restore.log'), (Join-Path $run 'restore-result.txt'), $shaExe, $shaCli, '0', '10', '1.85.25')
    Set-RestoreEnv $run $app11
    $p = Start-Process -FilePath 'cmd.exe' -ArgumentList '/d','/c',"`"$(Join-Path $run 'restore-last.cmd')`"" -WindowStyle Hidden -PassThru
    $rc = Wait-Cmd $p 30000
    $marker = if (Test-Path -LiteralPath (Join-Path $run 'restore-result.txt')) { (Get-Content -Raw -LiteralPath (Join-Path $run 'restore-result.txt')).Trim() } else { '<missing>' }
    $log = if (Test-Path -LiteralPath (Join-Path $run 'restore.log')) { Get-Content -Raw -LiteralPath (Join-Path $run 'restore.log') } else { '' }
    $nowCli11 = (Get-FileHash -LiteralPath (Join-Path $app11 'gtbox-cli.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
    Add-Check '恢复：当前目录缺 GTBox.exe 仍预检写 FAIL_APP_MISSING（仅 GTBox.exe not found），不创建 GUI、不动现有 CLI' (
        $rc -ne 0 -and $marker -eq 'FAIL_APP_MISSING' -and $log.Contains('FAIL_APP_MISSING: current GTBox.exe not found') -and
        -not (Test-Path -LiteralPath (Join-Path $app11 'GTBox.exe')) -and $nowCli11 -eq $oldCli11
    ) "rc=$rc marker=[$marker] cliUnchanged=$($nowCli11 -eq $oldCli11)"
}
catch {
    $script:fail++
    Write-Host ("[FAIL] 运行异常：" + $_.Exception.Message) -ForegroundColor Red
}
finally {
    Clear-GtboxEnv
    if ($KeepEvidence -or $script:fail -gt 0) { Write-Host "证据目录（保留）：$root" }
    else { try { Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue } catch { } }
}
Write-Host ("结果：PASS={0} FAIL={1}" -f $script:pass, $script:fail)
if ($script:fail -gt 0) { exit 1 } else { exit 0 }
