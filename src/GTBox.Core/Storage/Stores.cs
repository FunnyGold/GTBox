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
            var raw = File.ReadAllText(f);
            var loaded = JsonSerializer.Deserialize<TranslationProject>(raw, Options);
            if (loaded is not null) loaded.BaselineHash = NormalizedHash(raw);
            return loaded;
        }
        catch (Exception ex) { Log.Warn("读取翻译项目失败：" + ex.Message); return null; }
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
    internal sealed record ProjectWriteOutcome(ProjectWriteResult Result, string? DiskHash = null, string? ConflictCopyPath = null);

    /// <summary>把当前磁盘版本（外部进程刚写入的内容）复制到备份目录，绝不覆盖已有文件。</summary>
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

    /// <summary>
    /// 后台单写队列专用：在跨进程项目锁内读取当前磁盘规范哈希，判断是否被其他进程改成非本次基线/非本队列上次写入；
    /// 冲突时绝不覆盖磁盘外部版本，并复制一份 conflict-*.json 到项目备份目录。
    /// </summary>
    internal static ProjectWriteOutcome WriteSnapshotJsonGuarded(string gameId, string json, string hash, string? baselineHash, string? ownLastHash)
    {
        if (string.IsNullOrWhiteSpace(gameId) || gameId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return new(ProjectWriteResult.Failed);
        try
        {
            using var fileGate = ProjectFileGate.Enter(gameId);
            var f = PathFor(gameId);
            string? diskHash = null;
            try { if (File.Exists(f)) diskHash = NormalizedHash(File.ReadAllText(f, Encoding.UTF8)); } catch { }
            if (diskHash is not null && diskHash == hash)
                return new(ProjectWriteResult.SkippedUnchanged, diskHash);
            if (diskHash is not null && baselineHash is not null && diskHash != baselineHash
                && (ownLastHash is null || diskHash != ownLastHash))
            {
                var copy = PreserveConflictCopy(gameId, f);
                Log.Warn($"项目文件已被其他进程修改，拒绝静默覆盖：{gameId}（外部版本已保留 {copy ?? "备份副本生成失败"}）");
                return new(ProjectWriteResult.Conflict, diskHash, copy);
            }
            BackupBeforeSave(gameId, f);
            var tmp = f + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            File.Move(tmp, f, true);
            return new(ProjectWriteResult.Written, hash);
        }
        catch (Exception ex)
        {
            Log.Warn("保存翻译项目失败：" + ex.Message);
            return new(ProjectWriteResult.Failed);
        }
    }

    private sealed record SavedSignature(string Hash, long WriteTicks, long Length);
    private static readonly Dictionary<string, SavedSignature> SavedSignatures = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object SaveGate = new();
    private static readonly Regex UpdatedAtRegex = new("\"UpdatedAt\"\\s*:\\s*\\d+", RegexOptions.Compiled);

    private static string NormalizedHash(string json)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(UpdatedAtRegex.Replace(json, "\"UpdatedAt\":0", 1))));

    private static bool TryCurrentFileInfo(string path, out long ticks, out long length)
    {
        ticks = 0; length = 0;
        try
        {
            if (!File.Exists(path)) return false;
            var fi = new FileInfo(path);
            ticks = fi.LastWriteTimeUtc.Ticks;
            length = fi.Length;
            return true;
        }
        catch { return false; }
    }

    public static bool Save(TranslationProject project)
    {
        var previousUpdatedAt = project.UpdatedAt;
        var newUpdatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        project.UpdatedAt = newUpdatedAt;
        try
        {
            using var fileGate = ProjectFileGate.Enter(project.GameId);
            var json = JsonSerializer.Serialize(project, Options);
            var f = PathFor(project.GameId);
            var hash = NormalizedHash(json);
            lock (SaveGate)
            {
                // 同一进程内语义内容没变（只有 UpdatedAt 变化）：不更新时间戳、不备份、不写盘。
                if (SavedSignatures.TryGetValue(project.GameId, out var last) && last.Hash == hash
                    && TryCurrentFileInfo(f, out var ticks, out var len) && ticks == last.WriteTicks && len == last.Length)
                {
                    project.UpdatedAt = previousUpdatedAt;
                    project.BaselineHash = hash;
                    return true;
                }
                // 首次（如 Load 后）也对照磁盘旧内容，语义相同则不产生无意义备份。
                var sameAsDisk = false;
                try
                {
                    if (File.Exists(f))
                    {
                        var oldJson = File.ReadAllText(f, Encoding.UTF8);
                        string? oldHash = null;
                        if (string.Equals(oldJson, json, StringComparison.Ordinal)) sameAsDisk = true;
                        else if (oldJson.Contains("\"UpdatedAt\"", StringComparison.Ordinal))
                        {
                            oldHash = NormalizedHash(oldJson);
                            sameAsDisk = oldHash == hash;
                        }
                        if (!sameAsDisk && oldHash is not null && project.BaselineHash is not null && oldHash != project.BaselineHash)
                        {
                            var copy = PreserveConflictCopy(project.GameId, f);
                            var localCopy = PreserveConflictCandidate(project.GameId, json);
                            project.UpdatedAt = previousUpdatedAt;
                            Log.Warn($"项目文件已被其他进程修改，拒绝静默覆盖：{project.GameId}（外部版本已保留 {copy ?? "备份副本生成失败"}；本地候选 {localCopy ?? "备份失败"}）");
                            return false;
                        }
                    }
                }
                catch { }
                if (sameAsDisk)
                {
                    project.UpdatedAt = previousUpdatedAt;
                    if (TryCurrentFileInfo(f, out var st, out var sl)) SavedSignatures[project.GameId] = new(hash, st, sl);
                    project.BaselineHash = hash;
                    return true;
                }
                // 保存前先留一份旧版本
                BackupBeforeSave(project.GameId, f);
                var tmp = f + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                File.Move(tmp, f, true);
                if (TryCurrentFileInfo(f, out var nt, out var nl)) SavedSignatures[project.GameId] = new(hash, nt, nl);
                project.BaselineHash = hash;
                return true;
            }
        }
        catch (Exception ex)
        {
            project.UpdatedAt = previousUpdatedAt;
            Log.Warn("保存翻译项目失败：" + ex.Message);
        }
        return false;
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

            // 轮转：按名字（含时间戳）排序，删掉超出的最旧备份
            var all = Directory.GetFiles(dir, "*.json").OrderBy(p => Path.GetFileName(p), StringComparer.Ordinal).ToList();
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
                list.Add((p, File.GetLastWriteTime(p)));
        }
        catch { }
        return list.OrderByDescending(x => x.Item2).ToList();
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
            BackupBeforeSave(gameId, current);      // 先保住现状
            File.Copy(pick.path, current, true);
            var restored = Load(gameId);
            return (true, $"已恢复到 {Path.GetFileName(pick.path)}（覆盖前的版本也备份了）", restored);
        }
        catch (Exception ex) { return (false, "恢复失败：" + ex.Message, null); }
    }

    public static void Delete(string gameId)
    {
        try { using var fileGate = ProjectFileGate.Enter(gameId); File.Delete(PathFor(gameId)); } catch { }
    }
}
