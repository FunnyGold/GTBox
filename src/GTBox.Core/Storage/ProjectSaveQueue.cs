using System.Text.Json;
using System.Text.Json.Serialization;
using GTBox.Core.Models;

namespace GTBox.Core.Storage;

/// <summary>单条文本的不可变快照（字段与 Segment 持久化契约一致）。</summary>
public sealed record SegmentSnapshot(
    string Id, string File, string Locator, string Original, string Translated,
    string Kind, string Speaker, bool Excluded, bool Failed, string Error)
{
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; init; }
}

/// <summary>项目不可变快照（调用线程只做引用复制；JSON 序列化/备份/写盘都在后台单写线程）。</summary>
public sealed record ProjectSnapshot
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Format { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? FormatVersion { get; init; }
    public string? LastPatchBackupId { get; init; }
    public string GameId { get; init; } = "";
    public string GameTitle { get; init; } = "";
    public string EngineId { get; init; } = "";
    public string SourceLang { get; init; } = "ja";
    public string TargetLang { get; init; } = "zh-CN";
    public string ProviderId { get; init; } = "";
    public long CreatedAt { get; init; }
    public long UpdatedAt { get; init; }
    public long Revision { get; init; }
    public List<SegmentSnapshot> Segments { get; init; } = new();

    [JsonIgnore] public string? BaselineHash { get; init; }
    [JsonIgnore] public long BaselineRevision { get; init; }
    [JsonIgnore] public string? OwnerId { get; init; }
    /// <summary>Round106 must-fix：入队/捕获时固定目标路径；之后切换活动工程/legacy/外部路径不得改变旧 pending 快照的写入目标。</summary>
    [JsonIgnore] public string? ProjectPath { get; init; }
    /// <summary>仅内存：本快照写意图在 gameId+ownerId 租约内单调递增的序号；不写入 JSON。</summary>
    [JsonIgnore] public long LeaseSeq { get; init; }
    /// <summary>仅内存：捕获来源对象，供后台成功写出后把最新基线/修订回写到 live 项目；不写入 JSON。</summary>
    [JsonIgnore] internal TranslationProject? LiveProject { get; init; }
    [JsonIgnore] internal bool AllowLegacyOverwrite { get; init; }
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; init; }

    public static ProjectSnapshot Capture(TranslationProject p)
    {
        var segs = new List<SegmentSnapshot>(p.Segments.Count);
        foreach (var s in p.Segments)
            segs.Add(new SegmentSnapshot(s.Id, s.File, s.Locator, s.Original, s.Translated, s.Kind, s.Speaker, s.Excluded, s.Failed, s.Error)
            {
                Extra = s.Extra is null ? null : new Dictionary<string, JsonElement>(s.Extra)
            });
        if (p.WriteOwnerId is null)
        {
            // 新对象即新租约：清掉该游戏旧租约，避免已失效的 owner 条目长期累积。
            p.WriteOwnerId = Guid.NewGuid().ToString("N");
            ProjectStore.ClearProjectLeases(p.GameId);
        }
        var leaseSeq = ProjectStore.ReserveWriteIntent(p.GameId, p.WriteOwnerId, p.OwnerSeq);
        p.OwnerSeq = leaseSeq;
        return new ProjectSnapshot
        {
            Format = p.Format, FormatVersion = p.FormatVersion,
            LastPatchBackupId = p.LastPatchBackupId, GameId = p.GameId, GameTitle = p.GameTitle,
            EngineId = p.EngineId, SourceLang = p.SourceLang, TargetLang = p.TargetLang,
            ProviderId = p.ProviderId, CreatedAt = p.CreatedAt, UpdatedAt = p.UpdatedAt, Revision = p.Revision,
            Segments = segs, BaselineHash = p.BaselineHash, BaselineRevision = p.BaselineRevision, OwnerId = p.WriteOwnerId,
            ProjectPath = ProjectStore.PathFor(p.GameId),
            LeaseSeq = leaseSeq,
            LiveProject = p,
            AllowLegacyOverwrite = p.AllowLegacyOverwrite,
            Extra = p.Extra is null ? null : new Dictionary<string, JsonElement>(p.Extra)
        };
    }
}

/// <summary>后台检测到项目版本冲突/被外部修改或删除：本次保存未覆盖磁盘，ConflictCopyPath/LocalCopyPath 是保留的双副本。</summary>
public sealed record ProjectSaveConflict(string GameId, string? DiskHash, string? BaselineHash, string? ConflictCopyPath, string? LocalCopyPath = null, string? OwnerId = null);

/// <summary>
/// 进程内项目后台单写队列：同一写入租约（ownerId）的连续保存才合并为最新 Pending；不同副本/不同游戏各自建槽但由同一后台单写线程串行提交。
/// </summary>
public static class ProjectSaveQueue
{
    private static readonly JsonSerializerOptions SnapshotOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    private sealed class Waiter
    {
        public long Gen;
        public TaskCompletionSource<bool> Tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class Slot
    {
        public string GameId = "";
        public string OwnerId = "";
        public ProjectSnapshot? Pending;
        public long PendingGen;
        public long RunningGen;
        public long LastDoneGen;
        public long LastEnqueuedGen;
        public bool Queued;
        public bool Running;
        public bool Abandoned;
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

    private static string KeyFor(string gameId, string? ownerId) => gameId.ToLowerInvariant() + "\u0001" + (ownerId ?? "");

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
        var key = KeyFor(snapshot.GameId, snapshot.OwnerId);
        lock (Gate)
        {
            var gen = ++_nextGen;
            if (!Slots.TryGetValue(key, out var s))
            {
                s = new Slot { GameId = snapshot.GameId, OwnerId = snapshot.OwnerId ?? "" };
                // 同游戏新租约开始写入时，旧租约若已空闲（含历史失败）则标记作废，避免旧失败永久污染该游戏的 Flush。
                foreach (var old in Slots.Values)
                    if (!ReferenceEquals(old, s) && string.Equals(old.GameId, snapshot.GameId, StringComparison.OrdinalIgnoreCase)
                        && !old.Running && old.Pending is null)
                        old.Abandoned = true;
                Slots[key] = s;
            }
            s.Pending = snapshot;
            s.PendingGen = gen;
            s.LastEnqueuedGen = gen;
            var waiter = new Waiter { Gen = gen };
            s.Waiters.Add(waiter);
            if (!s.Queued)
            {
                s.Queued = true;
                Ready.Enqueue(key);
                Signal.Release();
            }
            return waiter.Tcs.Task;
        }
    }

    private static Task<bool> FlushSlotLocked(Slot s)
    {
        if (s.Abandoned && !s.Running && s.Pending is null) return Task.FromResult(true);
        // Flush 只等待“调用时仍在途/待写”的工作并返回这次等待的结果；空闲后的历史上一次失败由那次 Enqueue/Flush 的返回值承担，
        // 不能永久污染后续 Flush（重载/新租约成功后仍应可确认已落盘）。
        if (!s.Running && s.Pending is null) return Task.FromResult(true);
        var target = Math.Max(s.Pending is not null ? s.PendingGen : 0, s.Running ? s.RunningGen : 0);
        if (target <= s.LastDoneGen && !s.Running && s.Pending is null) return Task.FromResult(true);
        var waiter = new Waiter { Gen = target };
        s.Waiters.Add(waiter);
        return waiter.Tcs.Task;
    }

    /// <summary>等待某游戏所有写入租约截至当前已入队/正在写的内容全部落盘；任一租约最新一代失败则返回 false。</summary>
    public static async Task<bool> FlushAsync(string gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId)) return true;
        List<Task<bool>> tasks;
        lock (Gate)
        {
            var matched = Slots.Values.Where(s => string.Equals(s.GameId, gameId, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matched.Count == 0) return true;
            tasks = matched.Select(FlushSlotLocked).ToList();
        }
        var results = await Task.WhenAll(tasks).ConfigureAwait(false);
        return results.All(x => x);
    }

    public static async Task<bool> FlushAllAsync()
    {
        List<Task<bool>> tasks;
        lock (Gate) tasks = Slots.Values.Select(FlushSlotLocked).ToList();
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
                string? key = null; ProjectSnapshot? snap = null; long gen = 0;
                lock (Gate)
                {
                    if (Ready.Count == 0) break;
                    key = Ready.Dequeue();
                    var s0 = Slots[key];
                    s0.Queued = false;
                    if (s0.Pending is null) continue;
                    snap = s0.Pending;
                    gen = s0.PendingGen;
                    s0.Pending = null;
                    s0.Running = true;
                    s0.RunningGen = gen;
                }
                var gameId = snap!.GameId;
                bool ok = false; ProjectSaveConflict? conflict = null;
                ProjectStore.ProjectWriteOutcome outcome = default;
                bool fromGuardedWrite = false;
                try
                {
                    TestBeforeWrite?.Invoke(gameId);
                    var writeOverride = TestWriteOverride;
                    if (writeOverride is not null)
                    {
                        var json = JsonSerializer.Serialize(snap, SnapshotOptions);
                        ok = writeOverride(gameId, json);
                    }
                    else
                    {
                        outcome = ProjectStore.WriteSnapshotJsonGuarded(gameId, snap!);
                        fromGuardedWrite = true;
                        if (outcome.Result is ProjectStore.ProjectWriteResult.Written or ProjectStore.ProjectWriteResult.SkippedUnchanged)
                        {
                            ok = true;
                        }
                        else if (outcome.Result == ProjectStore.ProjectWriteResult.Conflict)
                        {
                            conflict = new ProjectSaveConflict(gameId, outcome.DiskHash, snap!.BaselineHash, outcome.ConflictCopyPath, outcome.LocalCopyPath, snap!.OwnerId);
                        }
                    }
                }
                catch (Exception ex) { Log.Warn("后台保存翻译项目失败：" + ex.Message); ok = false; }

                // 冲突提示事件先于等待者完成触发：调用方 await 返回 false 时，UI 已经收到外部修改信息。
                if (conflict is not null)
                {
                    try { ConflictDetected?.Invoke(conflict); } catch { }
                }

                // 成功写出/确认后把本 owner 的最新基线/修订同步回 live 项目；旧快照若已被较新的同步 Save/队列写入超越则跳过，
                // 不会把对象基线回退到旧版本。测试写盘替身（TestWriteOverride）并不真正提交租约，故不回写。
                if (ok && fromGuardedWrite && snap!.LiveProject is not null)
                {
                    try { ProjectStore.TrySyncLiveBaseline(snap.LiveProject, snap, outcome.Hash, outcome.Revision, outcome.UpdatedAt); }
                    catch (Exception ex) { Log.Warn("同步后台保存基线失败：" + ex.Message); }
                }

                lock (Gate)
                {
                    var s = Slots[key!];
                    s.Running = false;
                    if (ok)
                    {
                        s.LastDoneGen = gen;
                    }
                    var completed = new List<Waiter>();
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
                        Ready.Enqueue(key!);
                        Signal.Release();
                    }
                }
            }
        }
    }
}
