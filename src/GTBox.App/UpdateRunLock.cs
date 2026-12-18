using System.Diagnostics;
using System.IO;
using System.Text;
using GTBox.Core;

namespace GTBox.App;

/// <summary>
/// 跨进程“更新操作”互斥锁：独占打开每用户全局固定的 %LOCALAPPDATA%\GTBox\update-global.lock（FileShare.None）。
/// 锁路径不依赖当前 data 目录：同一 Windows 用户下，不同安装目录 / 独立 data 的所有 GTBox 实例共享同一把锁。
/// 仅在显式测试模式（GTBOX_TEST_MODE=1）下，GTBOX_TEST_UPDATE_LOCK_DIR 才可替换默认锁目录（见 <see cref="GlobalLockDirectory"/>）；
/// 生产进程未显式开启测试模式时一律使用每用户全局锁，不会被子进程继承的普通环境变量静默分裂。
/// 作用域由调用方（MainViewModel.DownloadAndInstallAsync）控制：下载与二次校验 → 写 attempt/pending/脚本 → 启动安装器。
/// 锁由操作系统文件句柄承载：进程正常退出或崩溃时句柄自动关闭，不会留下需要手工删除的死锁。
/// 锁文件不删除（删除会制造“旧句柄仍持有、新进程又创建同名新文件”的竞态）。
/// </summary>
public sealed class UpdateRunLock : IDisposable
{
    /// <summary>全局锁文件名（位于每用户固定的 <see cref="GlobalLockDirectory"/> 下）。</summary>
    public const string LockFileName = "update-global.lock";

    /// <summary>
    /// 测试专用锁目录覆盖变量。仅当 <see cref="TestModeVariable"/> 精确为 1 时才生效；否则忽略并回落默认目录。
    /// 仅替换“默认锁目录”，不覆盖调用方显式传入的 directory。仅用于隔离自测/受控 UI 测试，不构成安全隔离。
    /// </summary>
    public const string LockDirectoryOverrideVariable = "GTBOX_TEST_UPDATE_LOCK_DIR";

    /// <summary>显式测试模式开关：只有值为 "1" 时上述测试锁目录覆盖才生效；生产环境不应设置。</summary>
    public const string TestModeVariable = "GTBOX_TEST_MODE";

    /// <summary>另一个 GTBox 进程持有更新锁时给用户的明确提示。</summary>
    public const string BusyMessage = "另一个 GTBox 进程正在更新，请稍候";

    /// <summary>锁目录不可写/不可用、无法创建更新互斥锁时给用户的明确提示。</summary>
    public const string UnavailableMessage = "无法创建更新互斥锁，请检查 %LOCALAPPDATA%\\GTBox 目录写权限后重试；本次未开始下载";

    /// <summary>即时拿锁也至少重试这么久，避开另一个实例短暂探测锁文件造成的瞬时 sharing violation。</summary>
    private static readonly TimeSpan MinimumRetryWindow = TimeSpan.FromMilliseconds(80);
    private const int RetryIntervalMs = 40;

    private FileStream? _stream;
    private bool _disposed;

    /// <summary>锁文件的完整路径。</summary>
    public string LockPath { get; }

    /// <summary>true = 已拿到独占句柄；false = 锁目录不可用，已按要求降级为不加锁运行。</summary>
    public bool Held { get; }

    /// <summary>是否处于降级（未真正持锁）状态。仅用于诊断/测试。</summary>
    public bool Degraded => !Held;

    /// <summary>最近一次获取失败的原因（降级时用于日志/诊断）；持锁或 Busy 返回 null 时为空。</summary>
    public string? LastError { get; }

    private UpdateRunLock(FileStream? stream, string path, bool held, string? lastError = null)
    {
        _stream = stream;
        LockPath = path;
        Held = held;
        LastError = lastError;
    }

    /// <summary>
    /// 默认每用户全局锁目录：%LOCALAPPDATA%\GTBox（不依赖当前 data 目录）。
    /// 同一用户的所有 GTBox 安装/实例都会解析到同一路径；LocalApplicationData 取不到时退回 LOCALAPPDATA 环境变量，再退回系统临时目录。
    /// 仅测试覆盖：必须同时显式设置 GTBOX_TEST_MODE=1 且 GTBOX_TEST_UPDATE_LOCK_DIR 为去除首尾空白后的非空合法绝对路径，
    /// 才用它替换此默认目录，使隔离进程的默认 ResolveLockPath/TryAcquire/IsBusy 指向隔离锁目录；
    /// 未开启测试模式、相对路径、非法值或空值都忽略并回落默认目录（设置了覆盖变量但未开启测试模式时记警告日志）。
    /// 默认 %LOCALAPPDATA%\GTBox 不变；普通生产环境即使继承了旧变量或测试目录变量，也不会分裂每用户全局锁。
    /// 该覆盖只服务于隔离 UI 验证/受控诊断，不构成跨安全边界绕过，不得当作安全隔离或权限校验机制。
    /// </summary>
    public static string GlobalLockDirectory
    {
        get
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(root)) root = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "";
            if (string.IsNullOrWhiteSpace(root)) root = Path.GetTempPath();
            var defaultDirectory = Path.Combine(root, "GTBox");
            return TryResolveOverrideDirectory(out var overrideDirectory) ? overrideDirectory : defaultDirectory;
        }
    }

    /// <summary>
    /// 读取测试专用覆盖目录：先要求 GTBOX_TEST_MODE=1（精确匹配），再接受非空且为合法绝对路径的
    /// GTBOX_TEST_UPDATE_LOCK_DIR；任何读值/校验异常都只记诊断并回落默认目录，不阻断生产加锁。
    /// </summary>
    private static bool TryResolveOverrideDirectory(out string directory)
    {
        directory = "";
        string? raw;
        try
        {
            raw = Environment.GetEnvironmentVariable(LockDirectoryOverrideVariable);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException)
        {
            try { Log.Warn("读取 GTBOX_TEST_UPDATE_LOCK_DIR 失败，回落默认更新锁目录：" + ex.Message); } catch { }
            return false;
        }

        if (string.IsNullOrWhiteSpace(raw)) return false;

        // 显式测试模式门槛：即使子进程继承了 GTBOX_TEST_UPDATE_LOCK_DIR，没有 GTBOX_TEST_MODE=1 也不能绕过全局锁。
        string? testMode;
        try
        {
            testMode = Environment.GetEnvironmentVariable(TestModeVariable);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException)
        {
            try { Log.Warn("读取 GTBOX_TEST_MODE 失败，忽略 GTBOX_TEST_UPDATE_LOCK_DIR，回落默认更新锁目录：" + ex.Message); } catch { }
            return false;
        }
        if (!string.Equals(testMode, "1", StringComparison.Ordinal))
        {
            try { Log.Warn("忽略 GTBOX_TEST_UPDATE_LOCK_DIR：未显式设置 GTBOX_TEST_MODE=1，回落默认更新锁目录"); } catch { }
            return false;
        }

        var candidate = raw.Trim();
        try
        {
            if (!Path.IsPathFullyQualified(candidate))
            {
                try { Log.Warn("忽略 GTBOX_TEST_UPDATE_LOCK_DIR（不是绝对路径），回落默认更新锁目录：" + candidate); } catch { }
                return false;
            }

            var full = Path.GetFullPath(candidate);
            var rootLength = Path.GetPathRoot(full)?.Length ?? 0;
            // 盘符/UNC 根前缀之外不允许文件名非法字符（如 |、?、* 或非根的冒号），避免把非法绝对路径当成受控目录。
            var invalidNameChars = Path.GetInvalidFileNameChars()
                .Where(c => c != Path.DirectorySeparatorChar && c != Path.AltDirectorySeparatorChar)
                .ToArray();
            if (rootLength == 0 ||
                (full.Length > rootLength && full.IndexOfAny(invalidNameChars, rootLength) >= 0))
            {
                try { Log.Warn("忽略 GTBOX_TEST_UPDATE_LOCK_DIR（绝对路径含非法字符），回落默认更新锁目录：" + candidate); } catch { }
                return false;
            }

            directory = full;
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or IOException or System.Security.SecurityException)
        {
            try { Log.Warn("忽略非法的 GTBOX_TEST_UPDATE_LOCK_DIR，回落默认更新锁目录：" + ex.Message); } catch { }
            return false;
        }
    }

    /// <summary>
    /// 默认锁路径：<see cref="GlobalLockDirectory"/>\update-global.lock（每用户全局，不随安装目录/data 目录变化）；
    /// 显式 directory 仅用于测试/特殊场景覆盖（仍为 directory\update-global.lock）。
    /// </summary>
    public static string ResolveLockPath(string? directory = null)
    {
        var dir = string.IsNullOrWhiteSpace(directory) ? GlobalLockDirectory : directory!;
        return Path.Combine(dir, LockFileName);
    }

    /// <summary>
    /// 尝试获取更新操作锁，最多等待 wait（内部至少重试 MinimumRetryWindow）。
    /// 返回 null 表示锁正被另一个进程/实例持有，调用方应提示 BusyMessage 并直接放弃本次更新（不碰任何更新文件）。
    /// 锁目录不可写等异常不会抛出：降级返回 Held=false 的实例并记录 LastError，由调用方在开始下载/写文件前明确阻止。
    /// </summary>
    public static UpdateRunLock? TryAcquire(TimeSpan wait, string? directory = null)
    {
        var path = ResolveLockPath(directory);
        var dir = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(dir)) dir = directory ?? GlobalLockDirectory;
        var maxWait = wait < TimeSpan.Zero ? TimeSpan.Zero : wait;
        if (maxWait < MinimumRetryWindow) maxWait = MinimumRetryWindow;
        var sw = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                Directory.CreateDirectory(dir);
                var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.None);
                try
                {
                    // 写入 PID/时间仅用于事后诊断；写失败不影响持锁。
                    stream.SetLength(0);
                    var info = Encoding.UTF8.GetBytes($"pid={Environment.ProcessId}; at={DateTimeOffset.Now:O}\n");
                    stream.Write(info, 0, info.Length);
                    stream.Flush();
                }
                catch { }
                return new UpdateRunLock(stream, path, held: true);
            }
            catch (IOException ex) when (IsLockBusy(ex))
            {
                if (sw.Elapsed >= maxWait) return null;
                Thread.Sleep(RetryIntervalMs);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException or ArgumentException)
            {
                // 全局锁目录不可写、路径非法等：返回 Held=false 的 Degraded 实例并记录 LastError（不崩溃，由调用方在下载前明确阻止）。
                try { Log.Warn("更新互斥锁不可用，已降级为不加锁运行：" + ex.Message + "；锁路径=" + path); } catch { }
                return new UpdateRunLock(null, path, held: false, lastError: ex.Message);
            }
        }
    }

    /// <summary>
    /// 只读探测锁是否正被独占持有（不创建、不持有锁）。
    /// 用于在下载前/自动检查时提前给出等待提示；真正是否进入更新仍以 TryAcquire 的结果为准。
    /// </summary>
    public static bool IsBusy(string? directory = null)
    {
        var path = ResolveLockPath(directory);
        try
        {
            using var probe = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return false;
        }
        catch (IOException ex) when (IsLockBusy(ex)) { return true; }
        catch
        {
            // 文件不存在、目录不可读等：不认为被占用（不可写场景由 TryAcquire 降级处理）。
            return false;
        }
    }

    private static bool IsLockBusy(IOException ex)
    {
        var code = ex.HResult & 0xFFFF;
        return code is 32 or 33; // ERROR_SHARING_VIOLATION (32) / ERROR_LOCK_VIOLATION (33)
    }

    /// <summary>释放独占句柄（不删除锁文件）。可重复调用。</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var s = _stream;
        _stream = null;
        try { s?.Dispose(); } catch { }
    }
}
