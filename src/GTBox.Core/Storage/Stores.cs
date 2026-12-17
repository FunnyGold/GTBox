using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GTBox.Core.Models;

namespace GTBox.Core.Storage;

public sealed class LibraryStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    public List<GameEntry> Games { get; private set; } = new();

    public void Load()
    {
        try
        {
            if (File.Exists(AppPaths.LibraryFile))
                Games = JsonSerializer.Deserialize<List<GameEntry>>(File.ReadAllText(AppPaths.LibraryFile), Options) ?? new();
        }
        catch (Exception ex)
        {
            Log.Warn("读取游戏库失败：" + ex.Message);
            // 和设置一样：先把坏文件留一份再走默认值，别让下一次 Save 把用户 45 个游戏直接覆盖掉
            try
            {
                if (File.Exists(AppPaths.LibraryFile))
                {
                    var bad = AppPaths.LibraryFile + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    File.Copy(AppPaths.LibraryFile, bad, true);
                    Log.Warn("损坏的游戏库已备份到：" + bad);
                }
            }
            catch { }
            Games = new();
        }
    }

    public void Save()
    {
        try
        {
            var json = JsonSerializer.Serialize(Games, Options);
            var tmp = AppPaths.LibraryFile + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            File.Move(tmp, AppPaths.LibraryFile, true);
        }
        catch (Exception ex) { Log.Warn("保存游戏库失败：" + ex.Message); }
    }

    public GameEntry? Get(string id) => Games.FirstOrDefault(g => g.Id == id);

    public GameEntry? FindByRoot(string root)
        => Games.FirstOrDefault(g => string.Equals(Normalize(g.RootDir), Normalize(root), StringComparison.OrdinalIgnoreCase));

    public GameEntry AddOrUpdate(GameEntry entry, bool save = true)
    {
        var existing = Games.FirstOrDefault(g => g.Id == entry.Id)
                       ?? Games.FirstOrDefault(g => string.Equals(Normalize(g.RootDir), Normalize(entry.RootDir), StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            existing.ExePath = entry.ExePath;
            existing.RootDir = entry.RootDir;
            existing.EngineId = entry.EngineId;
            existing.EngineName = entry.EngineName;
            if (string.IsNullOrWhiteSpace(existing.Title)) existing.Title = entry.Title;
            if (string.IsNullOrWhiteSpace(existing.CoverPath)) existing.CoverPath = entry.CoverPath;
            if (save) Save();
            return existing;
        }
        if (entry.AddedAt == 0) entry.AddedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        Games.Add(entry);
        if (save) Save();
        return entry;
    }

    public void Remove(string id)
    {
        Games.RemoveAll(g => g.Id == id);
        Save();
    }

    public static string ComputeId(string exePath)
    {
        var norm = Normalize(Path.GetFullPath(exePath));
        var hash = MD5.HashData(Encoding.UTF8.GetBytes(norm.ToLowerInvariant()));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static string Normalize(string p)
    {
        try { return Path.GetFullPath(p).TrimEnd('\\', '/'); }
        catch { return p.TrimEnd('\\', '/'); }
    }
}

public sealed class ProjectStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    public static string PathFor(string gameId) => Path.Combine(AppPaths.ProjectsDir, gameId + ".project.json");

    public static TranslationProject? Load(string gameId)
    {
        var f = PathFor(gameId);
        if (!File.Exists(f)) return null;
        try
        {
            var raw = ReadAllTextShared(f);
            var loaded = JsonSerializer.Deserialize<TranslationProject>(raw, Options);
            if (loaded is not null)
            {
                loaded.Revision = ReadRevision(raw);
                loaded.BaselineRevision = loaded.Revision;
                loaded.BaselineHash = NormalizedHash(raw);
                loaded.WriteOwnerId = Guid.NewGuid().ToString("N");
            }
            return loaded;
        }
        catch (Exception ex) { Log.Warn("读取翻译项目失败：" + ex.Message); return null; }
    }

    private static string ReadAllTextShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs, Encoding.UTF8, true);
        return sr.ReadToEnd();
    }

    /// <summary>每个项目保留几份历史备份（轮转，最旧的删掉）。</summary>
    public const int KeepBackups = 5;

    /// <summary>备份目录：data\projects\.backups\&lt;gameId&gt;\</summary>
    public static string BackupDirFor(string gameId) =>
        Path.Combine(AppPaths.ProjectsDir, ".backups", gameId);

    /// <summary>同一项目文件的跨进程命名互斥锁（GUI 后台队列与 CLI 同时写时防止抢同一个 .tmp / 备份轮转交错）。</summary>
    private sealed class ProjectFileGate : IDisposable
    {
        private readonly Mutex _mutex;
        private bool _held;
        private ProjectFileGate(Mutex mutex) { _mutex = mutex; _held = true; }
        public static ProjectFileGate Enter(string gameId)
        {
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(gameId ?? "")))[..24];
            var mutex = new Mutex(false, "Local\\GTBox_Project_" + hash);
            bool taken;
            try { taken = mutex.WaitOne(TimeSpan.FromSeconds(15)); }
            catch (AbandonedMutexException) { taken = true; }
            if (!taken) { mutex.Dispose(); throw new TimeoutException("等待其他 GTBox 进程释放项目文件锁超时"); }
            return new ProjectFileGate(mutex);
        }
        public void Dispose()
        {
            if (_held) { try { _mutex.ReleaseMutex(); } catch { } _held = false; }
            _mutex.Dispose();
        }
    }

    internal enum ProjectWriteResult { Written, SkippedUnchanged, Conflict, Failed }
    internal sealed record ProjectWriteOutcome(ProjectWriteResult Result, string? DiskHash = null, string? ConflictCopyPath = null,
        string? LocalCopyPath = null, string? Hash = null, long Revision = 0, long UpdatedAt = 0);

    /// <summary>把当前磁盘版本（外部进程刚写入的内容）复制到 .conflicts 目录，绝不覆盖已有文件。</summary>
    internal static string? PreserveConflictCopy(string gameId, string currentFile)
    {
        try
        {
            if (!File.Exists(currentFile)) return null;
            var dir = Path.Combine(AppPaths.ProjectsDir, ".conflicts", gameId);
            Directory.CreateDirectory(dir);
            var baseName = "disk-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            var dest = Path.Combine(dir, baseName + ".json");
            var suffix = 0;
            while (File.Exists(dest)) dest = Path.Combine(dir, baseName + "-" + (++suffix) + ".json");
            File.Copy(currentFile, dest, false);
            return dest;
        }
        catch { return null; }
    }

    /// <summary>冲突时把未被接受的本次内存候选另存到独立 .conflicts 目录，重新加载外部版本后仍可找回本地编辑。</summary>
    internal static string? PreserveConflictCandidate(string gameId, string json)
    {
        try
        {
            var dir = Path.Combine(AppPaths.ProjectsDir, ".conflicts", gameId);
            Directory.CreateDirectory(dir);
            var baseName = "local-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            var dest = Path.Combine(dir, baseName + ".json");
            var suffix = 0;
            while (File.Exists(dest)) dest = Path.Combine(dir, baseName + "-" + (++suffix) + ".json");
            File.WriteAllText(dest, json, new UTF8Encoding(false));
            return dest;
        }
        catch { return null; }
    }

    private static readonly Regex UpdatedAtRegex = new("\"UpdatedAt\"\\s*:\\s*\\d+", RegexOptions.Compiled);
    private static readonly Regex RevisionRegex = new("\"Revision\"\\s*:\\s*\\d+", RegexOptions.Compiled);

    private static string NormalizedHash(string json)
    {
        var s = UpdatedAtRegex.Replace(json, "\"UpdatedAt\":0", 1);
        s = RevisionRegex.Replace(s, "\"Revision\":0", 1);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
    }

    private static long ReadRevision(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("Revision", out var rp) && rp.TryGetInt64(out var rev))
                return Math.Max(0, rev);
        }
        catch { }
        return 0;
    }

    /// <summary>
    /// 统一受保护提交原语（同步 Save 与后台队列共用）：在 ProjectFileGate 跨进程锁内完成
    /// 读磁盘版本 -> 无变化跳过/基线+租约冲突判断 -> 分配新 Revision -> 序列化 -> 备份 -> 原子替换。
    /// 同一副本以 BaselineRevision+BaselineHash 和本租约上次成功写出的版本为认可来源；
    /// 文件缺失/损坏/修订不符/内容不符一律判冲突，不静默覆盖；冲突时保留磁盘外部版本与本候选双副本。
    /// </summary>
    internal static ProjectWriteOutcome WriteSnapshotJsonGuarded(string gameId, ProjectSnapshot snapshot, string? ownLastHash, long ownLastRevision)
    {
        if (string.IsNullOrWhiteSpace(gameId) || gameId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return new(ProjectWriteResult.Failed);
        try
        {
            using var fileGate = ProjectFileGate.Enter(gameId);
            var f = PathFor(gameId);
            bool diskExists = File.Exists(f);
            string? diskHash = null; long diskRev = 0; bool diskCorrupt = false;
            if (diskExists)
            {
                try { var raw = ReadAllTextShared(f); diskHash = NormalizedHash(raw); diskRev = ReadRevision(raw); }
                catch { diskCorrupt = true; }
            }
            var candidateForHash = snapshot with { UpdatedAt = 0, Revision = 0 };
            var candidateHash = NormalizedHash(JsonSerializer.Serialize(candidateForHash, Options));
            var baselineHash = snapshot.BaselineHash;
            var baselineRev = snapshot.BaselineRevision;
            bool hasBaseline = baselineHash is not null;
            if (hasBaseline)
            {
                bool sameAsBaseline = diskExists && !diskCorrupt && diskHash == baselineHash && diskRev == baselineRev;
                bool sameAsOwn = ownLastHash is not null && diskExists && !diskCorrupt && diskHash == ownLastHash && diskRev == ownLastRevision;
                if (!sameAsBaseline && !sameAsOwn)
                {
                    var diskCopy = diskExists ? PreserveConflictCopy(gameId, f) : null;
                    var localJson = JsonSerializer.Serialize(snapshot with { Revision = Math.Max(baselineRev, ownLastRevision) }, Options);
                    var localCopy = PreserveConflictCandidate(gameId, localJson);
                    Log.Warn($"项目版本冲突/被外部修改或删除，拒绝覆盖：{gameId}（磁盘版本 r{diskRev}，基线 r{baselineRev}；外部副本 {diskCopy ?? "未生成"}；本地候选 {localCopy ?? "未生成"}）");
                    return new(ProjectWriteResult.Conflict, diskHash, diskCopy, localCopy, null, diskRev);
                }
                // 只有磁盘版本仍属于本副本基线或本租约上次写出时才允许“无变化跳过”；
                // 旧租约遇到同内容但新修订的恢复版本（ABA）必须已在上面判冲突，不能把恢复版本记成自己的当前版本。
                if (diskExists && !diskCorrupt && diskHash == candidateHash)
                    return new(ProjectWriteResult.SkippedUnchanged, diskHash, null, null, diskHash, diskRev, 0);
            }
            else if (diskExists && !diskCorrupt && diskHash == candidateHash)
            {
                return new(ProjectWriteResult.SkippedUnchanged, diskHash, null, null, diskHash, diskRev, 0);
            }
            else if (diskExists && !snapshot.AllowLegacyOverwrite)
            {
                bool sameAsOwn = ownLastHash is not null && !diskCorrupt && diskHash == ownLastHash && diskRev == ownLastRevision;
                if (sameAsOwn)
                {
                    long nextRevOwn = Math.Max(diskRev, ownLastRevision) + 1;
                    long nowOwn = DateTimeOffset.Now.ToUnixTimeMilliseconds();
                    var finalOwn = snapshot with { UpdatedAt = nowOwn, Revision = nextRevOwn };
                    var jsonOwn = JsonSerializer.Serialize(finalOwn, Options);
                    BackupBeforeSave(gameId, f);
                    var tmpOwn = f + ".tmp";
                    File.WriteAllText(tmpOwn, jsonOwn, new UTF8Encoding(false));
                    File.Move(tmpOwn, f, true);
                    return new(ProjectWriteResult.Written, diskHash, null, null, candidateHash, nextRevOwn, nowOwn);
                }
                // 无基线的新对象第一次写时磁盘上已经有同名项目：默认判冲突，不再静默覆盖外部版本。
                var diskCopy = diskCorrupt ? null : PreserveConflictCopy(gameId, f);
                var localJson = JsonSerializer.Serialize(snapshot with { UpdatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds(), Revision = diskRev + 1 }, Options);
                var localCopy = PreserveConflictCandidate(gameId, localJson);
                Log.Warn($"新对象无加载基线但磁盘已有项目，拒绝覆盖：{gameId}（外部副本 {diskCopy ?? "未生成"}；本地候选 {localCopy ?? "未生成"}）");
                return new(ProjectWriteResult.Conflict, diskHash, diskCopy, localCopy, null, diskRev);
            }
            long newRevision = Math.Max(Math.Max(diskRev, baselineRev), ownLastRevision) + 1;
            long now = DateTimeOffset.Now.ToUnixTimeMilliseconds();
            var finalSnap = snapshot with { UpdatedAt = now, Revision = newRevision };
            var finalJson = JsonSerializer.Serialize(finalSnap, Options);
            BackupBeforeSave(gameId, f);
            var tmp = f + ".tmp";
            File.WriteAllText(tmp, finalJson, new UTF8Encoding(false));
            File.Move(tmp, f, true);
            return new(ProjectWriteResult.Written, diskHash, null, null, candidateHash, newRevision, now);
        }
        catch (Exception ex)
        {
            Log.Warn("保存翻译项目失败：" + ex.Message);
            return new(ProjectWriteResult.Failed);
        }
    }

    public static bool Save(TranslationProject project)
    {
        try
        {
            project.WriteOwnerId ??= Guid.NewGuid().ToString("N");
            var snapshot = ProjectSnapshot.Capture(project);
            ProjectSaveQueue.TryGetAccepted(project.GameId, project.WriteOwnerId, out var acceptedHash, out var acceptedRev);
            var outcome = WriteSnapshotJsonGuarded(project.GameId, snapshot, acceptedHash, acceptedRev);
            if (outcome.Result is ProjectWriteResult.Written or ProjectWriteResult.SkippedUnchanged)
            {
                project.BaselineHash = outcome.Hash ?? snapshot.BaselineHash;
                project.BaselineRevision = outcome.Revision;
                project.Revision = outcome.Revision;
                if (outcome.Result == ProjectWriteResult.Written && outcome.UpdatedAt > 0) project.UpdatedAt = outcome.UpdatedAt;
                return true;
            }
            return false;
        }
        catch (Exception ex)
        {
            Log.Warn("保存翻译项目失败：" + ex.Message);
            return false;
        }
    }


    /// <summary>
    /// 把当前文件复制到 .backups\&lt;gameId&gt;\&lt;时间戳&gt;.json，并轮转只留 <see cref="KeepBackups"/> 份。
    /// 一次性写入把项目改坏时（清洗事故就是这么来的），可以拿这里的历史版本回滚。
    /// </summary>
    private static void BackupBeforeSave(string gameId, string currentFile)
    {
        try
        {
            if (!File.Exists(currentFile)) return;
            var dir = BackupDirFor(gameId);
            Directory.CreateDirectory(dir);
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            var dest = Path.Combine(dir, stamp + ".json");
            var suffix = 0;
            while (File.Exists(dest)) dest = Path.Combine(dir, stamp + "-" + (++suffix) + ".json");
            File.Copy(currentFile, dest, false);

            // 轮转：按“时间戳 + 数值序号”排序（stamp.json=0，stamp-1=1，stamp-2=2，stamp-10=10），删最旧。
            var all = Directory.GetFiles(dir, "*.json").OrderBy(BackupSortKey).ToList();
            foreach (var old in all.Take(Math.Max(0, all.Count - KeepBackups)))
            {
                try { File.Delete(old); } catch { }
            }
        }
        catch (Exception ex) { Log.Warn("备份翻译项目失败（继续保存）：" + ex.Message); }
    }

    /// <summary>列出某个项目的历史备份（新→旧）。</summary>
    public static List<(string path, DateTime time)> ListBackups(string gameId)
    {
        var list = new List<(string, DateTime)>();
        try
        {
            var dir = BackupDirFor(gameId);
            if (!Directory.Exists(dir)) return list;
            foreach (var p in Directory.GetFiles(dir, "*.json"))
            {
                var key = BackupSortKey(p);
                var time = key.Stamp.Length == 19 && DateTime.TryParseExact(key.Stamp, "yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed)
                    ? parsed : File.GetLastWriteTime(p);
                list.Add((p, time));
            }
        }
        catch { }
        return list.OrderByDescending(x => BackupSortKey(x.Item1)).ToList();
    }

    private static (string Stamp, int Seq, string Name) BackupSortKey(string path)
    {
        var name = Path.GetFileName(path);
        var m = Regex.Match(name, @"^(?<stamp>\d{8}-\d{6}-\d{3})(?:-(?<seq>\d+))?\.json$");
        if (m.Success)
        {
            int.TryParse(m.Groups["seq"].Value, out var seq);
            return (m.Groups["stamp"].Value, seq, name);
        }
        return ("00000000-000000-000", 0, name);
    }

    /// <summary>
    /// 用某份备份覆盖当前项目（覆盖前**再备份一次**当前状态，防止"恢复错了也回不去"）。
    /// 返回 (是否成功, 说明, 恢复到的项目)。
    /// </summary>
    public static (bool ok, string message, TranslationProject? project) RestoreBackup(string gameId, string? which = null)
    {
        try
        {
            using var fileGate = ProjectFileGate.Enter(gameId);
            var backups = ListBackups(gameId);
            if (backups.Count == 0) return (false, "这个项目还没有历史备份", null);
            var pick = which is null
                ? backups[0]
                : backups.FirstOrDefault(b => Path.GetFileName(b.path) == which || Path.GetFileName(b.path).StartsWith(which));
            if (pick.path is null) return (false, $"没找到备份 {which}（用 --backups 看列表）", null);

            var current = PathFor(gameId);
            long currentRev = 0;
            try { if (File.Exists(current)) currentRev = ReadRevision(ReadAllTextShared(current)); } catch { }
            var backupRaw = ReadAllTextShared(pick.path);
            var restored = JsonSerializer.Deserialize<TranslationProject>(backupRaw, Options);
            if (restored is null) return (false, "备份内容无法解析，已中止恢复", null);
            BackupBeforeSave(gameId, current);      // 先保住现状
            // 恢复等同于一次真实写入：分配比当前和备份都更大的新修订，旧租约即使内容碰巧等于旧基线也会因 Revision 不同被判冲突（防 ABA）。
            restored.Revision = Math.Max(currentRev, restored.Revision) + 1;
            restored.UpdatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds();
            var restoredJson = JsonSerializer.Serialize(restored, Options);
            var tmp = current + ".tmp";
            File.WriteAllText(tmp, restoredJson, new UTF8Encoding(false));
            File.Move(tmp, current, true);
            restored.BaselineRevision = restored.Revision;
            restored.BaselineHash = NormalizedHash(restoredJson);
            restored.WriteOwnerId = Guid.NewGuid().ToString("N");
            return (true, $"已恢复到 {Path.GetFileName(pick.path)}（覆盖前的版本也备份了）", restored);
        }
        catch (Exception ex) { return (false, "恢复失败：" + ex.Message, null); }
    }

    public static void Delete(string gameId)
    {
        try { using var fileGate = ProjectFileGate.Enter(gameId); File.Delete(PathFor(gameId)); } catch { }
    }
}
