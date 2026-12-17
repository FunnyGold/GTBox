using System.Diagnostics;
using System.IO;
using System.Text;
using GTBox.Core;

namespace GTBox.App;

/// <summary>
/// 跨进程“更新操作”互斥锁：独占打开每用户全局固定的 %LOCALAPPDATA%\GTBox\update-global.lock（FileShare.None）。
/// 锁路径不依赖当前 data 目录：同一 Windows 用户下，不同安装目录 / 独立 data 的所有 GTBox 实例共享同一把锁。
/// 作用域由调用方（MainViewModel.DownloadAndInstallAsync）控制：下载与二次校验 → 写 attempt/pending/脚本 → 启动安装器。
/// 锁由操作系统文件句柄承载：进程正常退出或崩溃时句柄自动关闭，不会留下需要手工删除的死锁。
/// 锁文件不删除（删除会制造“旧句柄仍持有、新进程又创建同名新文件”的竞态）。
/// </summary>
public sealed class UpdateRunLock : IDisposable
{
    /// <summary>全局锁文件名（位于每用户固定的 <see cref="GlobalLockDirectory"/> 下）。</summary>
    public const string LockFileName = "update-global.lock";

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
    /// 每用户全局固定的锁目录：%LOCALAPPDATA%\GTBox（不依赖当前 data 目录）。
    /// 同一用户的所有 GTBox 安装/实例都会解析到同一路径；LocalApplicationData 取不到时退回 LOCALAPPDATA 环境变量，再退回系统临时目录。
    /// </summary>
    public static string GlobalLockDirectory
    {
        get
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(root)) root = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "";
            if (string.IsNullOrWhiteSpace(root)) root = Path.GetTempPath();
            return Path.Combine(root, "GTBox");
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
