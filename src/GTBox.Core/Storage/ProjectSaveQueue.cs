using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GTBox.Core.Models;

namespace GTBox.Core.Storage;

/// <summary>单条文本的不可变快照（字段与 Segment 持久化契约一致）。</summary>
public sealed record SegmentSnapshot(
    string Id, string File, string Locator, string Original, string Translated,
    string Kind, string Speaker, bool Excluded, bool Failed, string Error);

/// <summary>项目不可变快照（调用线程只做引用复制；JSON 序列化/备份/写盘都在后台单写线程）。</summary>
public sealed record ProjectSnapshot
{
    public string? LastPatchBackupId { get; init; }
    public string GameId { get; init; } = "";
    public string GameTitle { get; init; } = "";
    public string EngineId { get; init; } = "";
    public string SourceLang { get; init; } = "ja";
    public string TargetLang { get; init; } = "zh-CN";
    public string ProviderId { get; init; } = "";
    public long CreatedAt { get; init; }
    public long UpdatedAt { get; init; }
    public string? BaselineHash { get; init; }
    public List<SegmentSnapshot> Segments { get; init; } = new();

    public static ProjectSnapshot Capture(TranslationProject p)
    {
        var segs = new List<SegmentSnapshot>(p.Segments.Count);
        foreach (var s in p.Segments)
            segs.Add(new SegmentSnapshot(s.Id, s.File, s.Locator, s.Original, s.Translated, s.Kind, s.Speaker, s.Excluded, s.Failed, s.Error));
        return new ProjectSnapshot
        {
            LastPatchBackupId = p.LastPatchBackupId, GameId = p.GameId, GameTitle = p.GameTitle,
            EngineId = p.EngineId, SourceLang = p.SourceLang, TargetLang = p.TargetLang,
            ProviderId = p.ProviderId, CreatedAt = p.CreatedAt, UpdatedAt = p.UpdatedAt, BaselineHash = p.BaselineHash, Segments = segs
        };
    }
}

/// <summary>后台检测到项目文件被其他进程修改：本次保存未覆盖磁盘，ConflictCopyPath 是保留的外部版本副本。</summary>
public sealed record ProjectSaveConflict(string GameId, string? DiskHash, string? BaselineHash, string? ConflictCopyPath, string? LocalCopyPath = null);

/// <summary>
/// 进程内项目后台单写队列：同 GameId 连续保存合并为最新快照，后台串行原子写；
/// 语义内容未变（忽略 UpdatedAt）跳过备份与写盘；跳过/写入成功后只唤醒已真正持久化的等待者。
/// </summary>
public static class ProjectSaveQueue
{
    private static readonly JsonSerializerOptions SnapshotOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };
    private static readonly Regex UpdatedAtRegex = new("\"UpdatedAt\"\\s*:\\s*\\d+", RegexOptions.Compiled);

    private sealed class Waiter
    {
        public long Gen;
        public TaskCompletionSource<bool> Tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class Slot
    {
        public ProjectSnapshot? Pending;
        public long PendingGen;
        public long RunningGen;
        public long LastDoneGen;
        public long LastEnqueuedGen;
        public string? LastHash;
        public long LastWriteTicks;
        public long LastLength;
        public bool Queued;
        public bool Running;
        public readonly List<Waiter> Waiters = new();
    }

    private static readonly object Gate = new();
    private static readonly Dictionary<string, Slot> Slots = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Queue<string> Ready = new();
    private static readonly SemaphoreSlim Signal = new(0);
    private static Task? _worker;
    private static long _nextGen;

    /// <summary>仅 selftest 使用的故障/时序注入：替代实际写盘委托；生产保持 null。</summary>
    internal static Func<string, string, bool>? TestWriteOverride;
    /// <summary>仅 selftest 使用：写盘前阻塞点（如慢盘），生产保持 null。</summary>
    internal static Action<string>? TestBeforeWrite;
    /// <summary>发生跨进程旧内容覆盖冲突时在工作线程触发；UI 层需自行 Dispatcher 到 UI 线程提示用户。</summary>
    public static event Action<ProjectSaveConflict>? ConflictDetected;

    private static string NormalizedHash(string json)
        => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(UpdatedAtRegex.Replace(json, "\"UpdatedAt\":0", 1))));

    private static bool TryFileInfo(string path, out long ticks, out long length)
    {
        ticks = 0; length = 0;
        try
        {
            if (!File.Exists(path)) return false;
            var fi = new FileInfo(path);
            ticks = fi.LastWriteTimeUtc.Ticks; length = fi.Length;
            return true;
        }
        catch { return false; }
    }

    private static void EnsureWorker()
    {
        if (_worker is not null) return;
        lock (Gate)
        {
            if (_worker is not null) return;
            _worker = Task.Factory.StartNew(WorkerLoop, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }
    }

    /// <summary>在调用线程（UI）捕获当前项目快照并入队；不做 JSON/磁盘 I/O。</summary>
    public static Task<bool> Enqueue(TranslationProject project, string reason = "save")
        => Enqueue(ProjectSnapshot.Capture(project), reason);

    public static Task<bool> Enqueue(ProjectSnapshot snapshot, string reason = "save")
    {
        if (snapshot is null || string.IsNullOrWhiteSpace(snapshot.GameId)
            || snapshot.GameId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return Task.FromResult(false);
        EnsureWorker();
        lock (Gate)
        {
            var gen = ++_nextGen;
            if (!Slots.TryGetValue(snapshot.GameId, out var s)) { s = new Slot(); Slots[snapshot.GameId] = s; }
            s.Pending = snapshot;
            s.PendingGen = gen;
            s.LastEnqueuedGen = gen;
            var waiter = new Waiter { Gen = gen };
            s.Waiters.Add(waiter);
            if (!s.Queued)
            {
                s.Queued = true;
                Ready.Enqueue(snapshot.GameId);
                Signal.Release();
            }
            return waiter.Tcs.Task;
        }
    }

    /// <summary>等待某游戏截至当前已入队/正在写的内容全部落盘。</summary>
    public static Task<bool> FlushAsync(string gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId)) return Task.FromResult(true);
        lock (Gate)
        {
            if (!Slots.TryGetValue(gameId, out var s)) return Task.FromResult(true);
            if (!s.Running && s.Pending is null)
                return Task.FromResult(s.LastEnqueuedGen > 0 && s.LastDoneGen >= s.LastEnqueuedGen);
            var target = Math.Max(s.Pending is not null ? s.PendingGen : 0, s.Running ? s.RunningGen : 0);
            if (target <= s.LastDoneGen) return Task.FromResult(true);
            var waiter = new Waiter { Gen = target };
            s.Waiters.Add(waiter);
            return waiter.Tcs.Task;
        }
    }

    public static async Task<bool> FlushAllAsync()
    {
        List<Task<bool>> tasks;
        lock (Gate)
            tasks = Slots.Keys.Select(FlushAsync).ToList();
        var results = await Task.WhenAll(tasks).ConfigureAwait(false);
        return results.All(x => x);
    }

    private static void WorkerLoop()
    {
        while (true)
        {
            Signal.Wait();
            while (true)
            {
                string? id = null; ProjectSnapshot? snap = null; long gen = 0;
                lock (Gate)
                {
                    if (Ready.Count == 0) break;
                    id = Ready.Dequeue();
                    var s0 = Slots[id];
                    s0.Queued = false;
                    if (s0.Pending is null) continue;
                    snap = s0.Pending;
                    gen = s0.PendingGen;
                    s0.Pending = null;
                    s0.Running = true;
                    s0.RunningGen = gen;
                }

                bool ok = false; string? hash = null; ProjectSaveConflict? conflict = null;
                try
                {
                    TestBeforeWrite?.Invoke(id!);
                    var withTime = snap! with { UpdatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds() };
                    var json = JsonSerializer.Serialize(withTime, SnapshotOptions);
                    hash = NormalizedHash(json);
                    var file = ProjectStore.PathFor(id!);
                    // 不在锁外做 skip 判定：是否无变化/是否冲突/是否写入必须在 ProjectFileGate 内统一决定。
                    var writeOverride = TestWriteOverride;
                    string? ownLastHash;
                    lock (Gate) ownLastHash = Slots[id!].LastHash;
                    if (writeOverride is not null)
                    {
                        ok = writeOverride(id!, json);
                    }
                    else
                    {
                        var outcome = ProjectStore.WriteSnapshotJsonGuarded(id!, json, hash, snap!.BaselineHash, ownLastHash);
                        if (outcome.Result is ProjectStore.ProjectWriteResult.Written or ProjectStore.ProjectWriteResult.SkippedUnchanged)
                            ok = true;
                        else if (outcome.Result == ProjectStore.ProjectWriteResult.Conflict)
                            conflict = new ProjectSaveConflict(id!, outcome.DiskHash, snap!.BaselineHash, outcome.ConflictCopyPath,
                                ProjectStore.PreserveConflictCandidate(id!, json));
                    }
                    if (ok && TryFileInfo(file, out var ticks, out var length))
                    {
                        lock (Gate)
                        {
                            var s2 = Slots[id!];
                            s2.LastWriteTicks = ticks; s2.LastLength = length;
                        }
                    }
                }
                catch (Exception ex) { Log.Warn("后台保存翻译项目失败：" + ex.Message); ok = false; }

                // 冲突提示事件先于等待者完成触发：调用方 await 返回 false 时，UI 已经收到外部修改信息。
                if (conflict is not null)
                {
                    try { ConflictDetected?.Invoke(conflict); } catch { }
                }

                List<Waiter> completed;
                lock (Gate)
                {
                    var s = Slots[id!];
                    s.Running = false;
                    if (ok)
                    {
                        s.LastDoneGen = gen;
                        if (hash is not null) s.LastHash = hash;
                    }
                    completed = new List<Waiter>();
                    foreach (var w in s.Waiters)
                        if ((ok && w.Gen <= s.LastDoneGen) || (!ok && w.Gen <= gen))
                        {
                            completed.Add(w);
                            if (ok) w.Tcs.TrySetResult(true); else w.Tcs.TrySetResult(false);
                        }
                    foreach (var w in completed) s.Waiters.Remove(w);
                    if (s.Pending is not null && !s.Queued)
                    {
                        s.Queued = true;
                        Ready.Enqueue(id!);
                        Signal.Release();
                    }
                }
            }
        }
    }
}
