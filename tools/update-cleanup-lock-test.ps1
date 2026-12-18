param([switch]$KeepEvidence)

# 1.85.22 P0-3 纯逻辑验证（不构建 App、不启动安装器、不改真实安装目录/data）：
#   - 在临时目录编译只含 UpdateService.cs / UpdateRunLock.cs 的最小宿主，验证：
#     孤儿 attempt 安全 GC（超旧/最近/keepDir/pending 引用/阈值边界/外部路径/根下文件/junction/占用失败）；
#     锁目录不可写返回 Degraded、LockPath、LastError，不抛异常；
#   - 静态核对 MainViewModel.Update.cs 的阻断/清理调用顺序（不执行 UI 弹窗，UI 由主代理构建自测）。
# 退出码：0 = 全部 PASS；1 = 存在 FAIL 或运行异常。

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$root = Join-Path ([IO.Path]::GetTempPath()) ('gtbox-cleanup-lock-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + $PID)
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

try {
    [IO.Directory]::CreateDirectory($root) | Out-Null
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
    Write-Utf8NoBom (Join-Path $hdir 'cleanup-lock-harness.csproj') $csproj
    Write-Utf8NoBom (Join-Path $hdir 'Stubs.cs') @'
namespace GTBox.Core
{
    public static class AppPaths { public static string DataDir => Environment.GetEnvironmentVariable("GTBOX_CLEANUP_TEST_DATA") ?? Path.Combine(Path.GetTempPath(), "gtbox-cleanup-test-data"); }
    public sealed class AppSettings { public string UpdateFeedUrl { get; set; } = ""; }
    public static class Log { public static void Warn(string s) { } public static void Info(string s) { } public static void Error(string s) { } }
}
namespace GTBox.Core.Updates
{
    public static class UpdateChecker { public const string DefaultFeedUrl = "https://example.invalid/latest"; }
}
'@
    Write-Utf8NoBom (Join-Path $hdir 'Program.cs') @'
using System.Diagnostics;
using System.Text.Json;
using GTBox.App;

if (args.Length < 1) { Console.Error.WriteLine("usage: <workroot>"); return 2; }
var root = Path.GetFullPath(args[0]);
Environment.SetEnvironmentVariable("GTBOX_CLEANUP_TEST_DATA", Path.Combine(root, "data"));
Directory.CreateDirectory(Path.Combine(root, "data"));
var pass = 0;
var fail = 0;
void Check(string name, bool ok, string detail = "")
{
    if (ok) { pass++; Console.WriteLine("[PASS] " + name); }
    else { fail++; Console.WriteLine("[FAIL] " + name + " :: " + detail); }
}

string MakeJunction(string link, string target)
{
    try
    {
        var psi = new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + target + "\"")
        { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi);
        if (p is null) return "";
        p.WaitForExit(5000);
        return p.HasExited && p.ExitCode == 0 && Directory.Exists(link) ? link : "";
    }
    catch { return ""; }
}

// ── 1) 无锁/锁目录不可写诊断 ──
var lockDir = Path.Combine(root, "lock-dir");
var first = UpdateRunLock.TryAcquire(TimeSpan.Zero, lockDir);
try
{
    Check("锁：第一个句柄拿到独占锁", first is not null && first.Held && !first.Degraded && File.Exists(first.LockPath),
        first is null ? "null" : $"Held={first.Held}");
    var second = UpdateRunLock.TryAcquire(TimeSpan.Zero, lockDir);
    Check("锁：持锁期间第二个调用返回 null（Busy，不降级）", second is null, second is null ? "" : "unexpected non-null");
}
finally { first?.Dispose(); }
Check("锁：释放后 IsBusy=false 且可再次获取", !UpdateRunLock.IsBusy(lockDir));
var again = UpdateRunLock.TryAcquire(TimeSpan.Zero, lockDir);
try { Check("锁：释放后可重新获取", again is not null && again.Held, again is null ? "null" : $"Held={again.Held}"); }
finally { again?.Dispose(); }

var blocker = Path.Combine(lockDir, "not-a-directory");
File.WriteAllText(blocker, "x");
var blockedDir = Path.Combine(blocker, "nested");
var degraded = UpdateRunLock.TryAcquire(TimeSpan.Zero, blockedDir);
try
{
    Check("锁：目录不可写返回 Degraded 实例且不抛异常",
        degraded is not null && degraded.Degraded && !degraded.Held,
        degraded is null ? "null" : $"Held={degraded.Held} Degraded={degraded.Degraded}");
    Check("锁：降级实例 LockPath 指向预期锁路径且 LastError 非空",
        degraded is not null &&
        string.Equals(degraded.LockPath, UpdateRunLock.ResolveLockPath(blockedDir), StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(degraded.LastError),
        degraded is null ? "null" : $"LockPath={degraded.LockPath} LastError={degraded.LastError ?? "null"}");
    Check("锁：不可用提示包含目录写权限与本次未开始下载",
        UpdateRunLock.UnavailableMessage.Contains("无法创建更新互斥锁") &&
        UpdateRunLock.UnavailableMessage.Contains("%LOCALAPPDATA%\\GTBox") &&
        UpdateRunLock.UnavailableMessage.Contains("本次未开始下载") &&
        !UpdateRunLock.UnavailableMessage.Contains("不妨碍") ,
        UpdateRunLock.UnavailableMessage);
}
finally { degraded?.Dispose(); }

// ── 2) 孤儿 attempt 安全 GC（隔离的临时 data\updates\attempts） ──
var attempts = UpdateService.AttemptsDirectory;
Directory.CreateDirectory(attempts);
var nowTicks = DateTime.Now.Ticks;
var gcNow = new DateTime(nowTicks - nowTicks % TimeSpan.TicksPerSecond, DateTimeKind.Local);
var retention = TimeSpan.FromHours(1);
string MakeDir(string label, DateTime lastWrite, bool nested = false)
{
    var dir = Path.Combine(attempts, label + "-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    File.WriteAllText(Path.Combine(dir, "payload.txt"), "payload");
    if (nested)
    {
        Directory.CreateDirectory(Path.Combine(dir, "nested"));
        File.WriteAllText(Path.Combine(dir, "nested", "deep.bin"), "deep");
    }
    Directory.SetLastWriteTime(dir, lastWrite);
    return dir;
}

var oldOrphan = MakeDir("old", gcNow.AddHours(-2), nested: true);
var recent = MakeDir("recent", gcNow.AddMinutes(-30));
var keep = MakeDir("keep", gcNow.AddHours(-2));
var boundaryKeep = MakeDir("boundary-keep", gcNow - retention);
var boundaryOld = MakeDir("boundary-old", gcNow - retention - TimeSpan.FromSeconds(1));
var pendingA = MakeDir("pending-a", gcNow.AddHours(-2));
var pendingB = MakeDir("pending-b", gcNow.AddHours(-2));
var locked = MakeDir("locked", gcNow.AddHours(-2));

var current = UpdateService.CurrentVersion;
var target = new Version(current.Major, current.Minor, current.Build + 1).ToString(3);
File.WriteAllText(UpdateService.PendingPath, JsonSerializer.Serialize(new UpdateService.PendingUpdate
{
    Version = target, SetupPath = "x", AppDir = "y",
    StartedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds(),
    AttemptDir = pendingA, ResultPath = Path.Combine(pendingB, "update-result.txt")
}));

var outside = Path.Combine(root, "outside-gc");
Directory.CreateDirectory(outside);
File.WriteAllText(Path.Combine(outside, "outside.txt"), "outside");
Directory.SetLastWriteTime(outside, gcNow.AddHours(-2));
var rootFile = Path.Combine(attempts, "stray.txt");
File.WriteAllText(rootFile, "not a directory");
Directory.SetLastWriteTime(attempts, gcNow.AddHours(-2));

var junctionTarget = Path.Combine(root, "junction-target");
Directory.CreateDirectory(junctionTarget);
File.WriteAllText(Path.Combine(junctionTarget, "outside.txt"), "outside");
var junction = MakeJunction(Path.Combine(attempts, "junction-" + Guid.NewGuid().ToString("N")), junctionTarget);
if (junction.Length > 0) { try { Directory.SetLastWriteTime(junction, gcNow.AddHours(-2)); } catch { } }
else { Console.WriteLine("[SKIP] 当前环境无法创建 junction，跳过 junction 用例"); }

int removed;
using (var hold = new FileStream(Path.Combine(locked, "payload.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
{
    removed = UpdateService.CleanupOrphanAttempts(retention, keep, gcNow);
}
Check("GC：隔离目录下只删除超旧孤儿与严格早于阈值的边界目录（返回 2）",
    removed == 2 && !Directory.Exists(oldOrphan) && !Directory.Exists(boundaryOld),
    $"removed={removed} old={Directory.Exists(oldOrphan)} boundaryOld={Directory.Exists(boundaryOld)}");
Check("GC：保留最近目录、keepDir 与等于阈值的边界目录",
    Directory.Exists(recent) && Directory.Exists(keep) && Directory.Exists(boundaryKeep),
    $"recent={Directory.Exists(recent)} keep={Directory.Exists(keep)} boundaryKeep={Directory.Exists(boundaryKeep)}");
Check("GC：保留 pending 的 AttemptDir 与 ResultPath 所在目录（升级窗口内）",
    Directory.Exists(pendingA) && Directory.Exists(pendingB) && UpdateService.IsUpdateInProgress(),
    $"pendingA={Directory.Exists(pendingA)} pendingB={Directory.Exists(pendingB)} inProgress={UpdateService.IsUpdateInProgress()}");
Check("GC：不删 attempts 根、根外目录/文件、根下非目录",
    Directory.Exists(attempts) && Directory.Exists(outside) && File.Exists(Path.Combine(outside, "outside.txt")) && File.Exists(rootFile),
    $"root={Directory.Exists(attempts)} outside={Directory.Exists(outside)} rootFile={File.Exists(rootFile)}");
Check("GC：被占用目录删除失败不抛出、不返回成功计数，目录仍在",
    Directory.Exists(locked) && File.Exists(Path.Combine(locked, "payload.txt")),
    $"locked={Directory.Exists(locked)} payload={File.Exists(Path.Combine(locked, "payload.txt"))}");
if (junction.Length > 0)
{
    Check("GC：junction 被跳过，链接与外部目标均未删除",
        Directory.Exists(junction) && Directory.Exists(junctionTarget) && File.Exists(Path.Combine(junctionTarget, "outside.txt")),
        $"junction={Directory.Exists(junction)} target={Directory.Exists(junctionTarget)}");
    try { Directory.Delete(junction, false); } catch { }
    Check("GC：清理用例后 junction 链接可移除且不影响目标",
        !Directory.Exists(junction) && Directory.Exists(junctionTarget) && File.Exists(Path.Combine(junctionTarget, "outside.txt")),
        $"junction={Directory.Exists(junction)} target={Directory.Exists(junctionTarget)}");
}

var afterUnlock = UpdateService.CleanupOrphanAttempts(retention, keep, gcNow);
Check("GC：占用解除后失败目录可被后续清理（返回 1）",
    afterUnlock == 1 && !Directory.Exists(locked),
    $"removed={afterUnlock} locked={Directory.Exists(locked)}");

// 启动路径 TakePendingReport：把 pending 目录时间改到 48 小时前，证实保护来自 pending 而非“最近”窗口。
Directory.SetLastWriteTime(pendingA, DateTime.Now.AddHours(-48));
Directory.SetLastWriteTime(pendingB, DateTime.Now.AddHours(-48));
var startupOld = MakeDir("startup-old", DateTime.Now.AddHours(-48));
var startupReport = UpdateService.TakePendingReport();
Check("GC 启动入口：TakePendingReport 清理默认 24 小时外的孤儿，但保留窗口内 pending 的旧 attempt",
    startupReport.Failure is null && startupReport.Success is null &&
    !Directory.Exists(startupOld) && Directory.Exists(pendingA) && Directory.Exists(pendingB) &&
    File.Exists(UpdateService.PendingPath) && UpdateService.IsUpdateInProgress(),
    $"startupOld={Directory.Exists(startupOld)} pendingA={Directory.Exists(pendingA)} pendingB={Directory.Exists(pendingB)} pending={File.Exists(UpdateService.PendingPath)}");

// pending 清除后，原受保护目录才会按普通孤儿规则清理（48 小时前 > 1 小时阈值）。
File.Delete(UpdateService.PendingPath);
var afterPendingGone = UpdateService.CleanupOrphanAttempts(retention, keepDir: null, now: DateTime.Now);
Check("GC：pending 消失后原受保护目录可按超龄规则清理，最近目录仍保留",
    !Directory.Exists(pendingA) && !Directory.Exists(pendingB) && Directory.Exists(recent),
    $"pendingA={Directory.Exists(pendingA)} pendingB={Directory.Exists(pendingB)} recent={Directory.Exists(recent)}");

// 异常输入：外部 keepDir、负数阈值不抛出；负数阈值按默认保留策略回落，不误删最近目录。
var outsideKeep = UpdateService.CleanupOrphanAttempts(TimeSpan.FromHours(1), outside, gcNow);
var negative = UpdateService.CleanupOrphanAttempts(TimeSpan.FromSeconds(-5), outside, gcNow);
Check("GC：非法 keepDir/负数阈值不抛出且不误删最近或根外目录",
    outsideKeep >= 0 && negative >= 0 && Directory.Exists(recent) && Directory.Exists(outside) && Directory.Exists(attempts),
    $"outsideKeep={outsideKeep} negative={negative} recent={Directory.Exists(recent)} outside={Directory.Exists(outside)}");

Console.WriteLine($"SUMMARY pass={pass} fail={fail}");
return fail == 0 ? 0 : 1;
'@

    $buildOut = & dotnet build (Join-Path $hdir 'cleanup-lock-harness.csproj') -v q --nologo 2>&1
    if ($LASTEXITCODE -ne 0) { throw "临时宿主构建失败：`n$($buildOut -join "`n")" }
    $dll = Join-Path $hdir 'bin\Debug\net10.0\cleanup-lock-harness.dll'
    $out = & dotnet $dll $root 2>&1
    $out | ForEach-Object { Write-Host $_ }
    if ($LASTEXITCODE -ne 0) { $script:fail++ }

    # ── 3) 静态核对：MainViewModel.Update.cs 的降级阻断与 GC 调用顺序 ──
    $vm = [IO.File]::ReadAllText((Join-Path $repo 'src\GTBox.App\MainViewModel.Update.cs'))
    $dlStart = $vm.IndexOf('private async Task DownloadAndInstallAsync')
    $dl = if ($dlStart -ge 0) { $vm.Substring($dlStart) } else { '' }
    $lockPos = $dl.IndexOf('UpdateRunLock.TryAcquire')
    $degPos = $dl.IndexOf('updateLock.Degraded')
    $attemptPos = $dl.IndexOf('UpdateService.CreateAttemptDirectory')
    $cleanupPos = $dl.IndexOf('UpdateService.CleanupOrphanAttempts')
    $runPos = $dl.IndexOf('UpdateService.RunInstaller')
    $degBranch = if ($degPos -ge 0 -and $attemptPos -gt $degPos) { $dl.Substring($degPos, $attemptPos - $degPos) } else { '' }
    Add-Check '静态：DownloadAndInstallAsync 在取锁后先检查 Degraded，早于创建 attempt/下载/安装' (
        $lockPos -ge 0 -and $degPos -gt $lockPos -and $attemptPos -gt $degPos -and $runPos -gt $attemptPos)
    Add-Check '静态：Degraded 分支含 Ui.Error(UnavailableMessage)、失败/不可用状态与 return' (
        $degBranch.Contains('Ui.Error(UpdateRunLock.UnavailableMessage)') -and
        $degBranch.Contains('UpdateStatusText') -and $degBranch.Contains('UpdateStageText') -and
        $degBranch.Contains('return;') -and $degBranch.Contains('尚未创建 CTS/attempt'))
    Add-Check '静态：GC 调用位于取得全局锁之后、创建新 attempt 之前' (
        $cleanupPos -gt $degPos -and $attemptPos -gt $cleanupPos)
    $blockStart = $vm.IndexOf('private bool BlockUpdateStart')
    $blockEnd = $vm.IndexOf('private void RaiseUpdateCommands')
    $block = if ($blockStart -ge 0 -and $blockEnd -gt $blockStart) { $vm.Substring($blockStart, $blockEnd - $blockStart) } else { '' }
    Add-Check '静态：手动入口 BlockUpdateStart 探测 Degraded 并 Ui.Error；自动入口不弹窗' (
        $block.Contains('else if (manual)') -and $block.Contains('UpdateRunLock.TryAcquire(TimeSpan.Zero)') -and
        $block.Contains('probe.Degraded') -and $block.Contains('Ui.Error(UpdateRunLock.UnavailableMessage)') -and
        $block.Contains('自动检查不在此弹窗'))
    $us = [IO.File]::ReadAllText((Join-Path $repo 'src\GTBox.App\UpdateService.cs'))
    $tpStart = $us.IndexOf('public static PendingReport TakePendingReport()')
    $tpEnd = $us.IndexOf('public static PendingReport PeekPendingReport()')
    $tp = if ($tpStart -ge 0 -and $tpEnd -gt $tpStart) { $us.Substring($tpStart, $tpEnd - $tpStart) } else { '' }
    Add-Check '静态：TakePendingReport 在消费/保留 pending 后调用 CleanupOrphanAttempts()' ($tp.Contains('CleanupOrphanAttempts()'))
    Add-Check "静态：GC 使用 ReparsePoint 检查且先判断保护集合/阈值" (
        $us.Contains('FileAttributes.ReparsePoint') -and $us.Contains('ContainsReparsePoint') -and
        $us.Contains('protectedDirs.Contains(candidate)') -and $us.Contains('info.LastWriteTime >= cutOff'))
}
catch {
    $script:fail++
    Write-Host "[FAIL] 运行异常：$($_.Exception.Message)" -ForegroundColor Red
}
finally {
    if (-not $KeepEvidence) { try { Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue } catch { } }
    else { Write-Host "保留临时目录：$root" }
}
Write-Host ("RESULT pass={0} fail={1}" -f $script:pass, $script:fail)
if ($script:fail -gt 0) { exit 1 } else { exit 0 }
