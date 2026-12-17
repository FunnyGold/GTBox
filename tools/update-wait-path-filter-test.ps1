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
    manifest.Files.Add(new UpdateService.BackupFileEntry { RelativePath = "bin/GTBox.exe", Size = 1, Sha256 = args[6] });
    if (args[7] != "-") manifest.Files.Add(new UpdateService.BackupFileEntry { RelativePath = "bin/gtbox-cli.exe", Size = 1, Sha256 = args[7] });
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

    # ── 6) 恢复：目标 exe 被其他句柄独占导致 move 失败 → FAIL_MOVE，不误报 OK、不留暂存文件 ──
    $app6 = Join-Path $root '恢复 程序 E & 空格 (主)\GTBox'
    Reset-App $app6 'OLD-CLI-E'
    $target6 = Join-Path $app6 'GTBox.exe'
    $oldExeHash = (Get-FileHash -LiteralPath $target6 -Algorithm SHA256).Hash.ToLowerInvariant()
    $run = Join-Path $root 'run-restore-move-fail'
    $gen = Invoke-Gen @('restore', $run, $backupDir, $app6, (Join-Path $run 'restore.log'), (Join-Path $run 'restore-result.txt'), $shaExe, $shaCli, '0', '10', '1.85.25')
    $lock = $null
    try {
        Set-RestoreEnv $run $app6
        $lock = [IO.File]::Open($target6, 'Open', 'ReadWrite', 'None')
        $p = Start-Process -FilePath 'cmd.exe' -ArgumentList '/d','/c',"`"$(Join-Path $run 'restore-last.cmd')`"" -WindowStyle Hidden -PassThru
        $rc = Wait-Cmd $p 30000
        $lock.Dispose(); $lock = $null
        $marker = if (Test-Path -LiteralPath (Join-Path $run 'restore-result.txt')) { (Get-Content -Raw -LiteralPath (Join-Path $run 'restore-result.txt')).Trim() } else { '<missing>' }
        $log = if (Test-Path -LiteralPath (Join-Path $run 'restore.log')) { Get-Content -Raw -LiteralPath (Join-Path $run 'restore.log') } else { '' }
        $nowExeHash = (Get-FileHash -LiteralPath $target6 -Algorithm SHA256).Hash.ToLowerInvariant()
        $staged = @(Get-ChildItem -LiteralPath $app6 -Filter '*.gtbox-restore' -ErrorAction SilentlyContinue).Count
        Add-Check '恢复：目标 exe 被占用导致替换失败写 FAIL_MOVE，不误报成功、清理暂存文件' (
            $rc -ne 0 -and $marker -eq 'FAIL_MOVE' -and $log.Contains('FAIL_MOVE') -and $nowExeHash -eq $oldExeHash -and $staged -eq 0
        ) "rc=$rc marker=[$marker] oldExeUnchanged=$($nowExeHash -eq $oldExeHash) staged=$staged"
    } finally { if ($lock) { $lock.Dispose() } }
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
