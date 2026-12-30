using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.Core.Storage;

public sealed class LibraryStore
{
    private readonly object _gate = new();
    private List<GameEntry> _baseline = new();
    private bool _blocked;
    private bool _resetFromCorrupt;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    public List<GameEntry> Games { get; private set; } = new();

    /// <summary>最近一次 Load 因 JSON 损坏而唯一留档的路径；未发生损坏为 null。</summary>
    public string? LastCorruptArchivePath { get; private set; }

    /// <summary>最近一次 Load 失败原因（读失败/留档失败）；成功后为 null。</summary>
    public string? LastLoadError { get; private set; }

    /// <summary>最近一次 Save/Remove 失败原因；成功后为 null。</summary>
    public string? LastSaveError { get; private set; }

    /// <summary>true 表示读取失败或损坏留档失败，已禁止写入；重新 Load 成功可解除。</summary>
    public bool IsWriteBlocked => _blocked;

    /// <summary>
    /// P0-2：读取游戏库。读失败（锁/共享冲突）不归档、不写空库并禁写；JSON 真损坏先唯一留档，
    /// 留档失败同样禁写；留档成功才按空库继续（由后续保存写入新状态）。
    /// </summary>
    public void Load()
    {
        lock (_gate)
        {
            LastCorruptArchivePath = null;
            LastLoadError = null;
            var file = AppPaths.LibraryFile;
            try
            {
                using var gate = StorageFiles.AcquireLock(file);
                var raw = StorageFiles.ReadAllTextOrNull(file);
                if (raw is null)
                {
                    Games = new List<GameEntry>();
                    _baseline = new List<GameEntry>();
                    _blocked = false;
                    _resetFromCorrupt = false;
                    return;
                }

                List<GameEntry>? loaded;
                try
                {
                    loaded = JsonSerializer.Deserialize<List<GameEntry>>(raw, Options);
                    if (loaded is null) throw new JsonException("顶层不是游戏数组");
                    loaded = loaded.Where(g => g is not null).ToList();
                }
                catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException or ArgumentException)
                {
                    Log.Warn("读取游戏库发现 JSON 损坏：" + ex.Message);
                    if (!StorageFiles.TryArchiveCorrupt(file, out var archived, out var err))
                    {
                        _blocked = true;
                        LastLoadError = "游戏库文件损坏，且唯一留档失败（" + err + "）；已禁止写入，原文件保持不变。";
                        Games = new List<GameEntry>();
                        _baseline = new List<GameEntry>();
                        Log.Warn(LastLoadError);
                        return;
                    }
                    LastCorruptArchivePath = archived;
                    Log.Warn("损坏的游戏库已唯一留档到：" + archived);
                    Games = new List<GameEntry>();
                    _baseline = new List<GameEntry>();
                    _blocked = false;
                    _resetFromCorrupt = true;
                    return;
                }

                Games = loaded;
                _baseline = CloneGames(loaded);
                _blocked = false;
                _resetFromCorrupt = false;
            }
            catch (Exception ex)
            {
                _blocked = true;
                LastLoadError = "读取游戏库失败：" + ex.Message + "（未视为损坏，原文件保留且已禁止写入；请稍后重试）";
                Log.Warn(LastLoadError);
            }
        }
    }

    /// <summary>保存游戏库；失败抛出 <see cref="StorageWriteException"/>，不再吞异常。</summary>
    public void Save()
    {
        if (!TrySave(out var error)) throw new StorageWriteException(error);
    }

    /// <summary>
    /// P0-2：跨进程锁内读改写合并后原子保存。成功返回 true；失败返回 false 并给出可展示给用户的原因（原文件未被破坏）。
    /// </summary>
    public bool TrySave(out string error)
    {
        lock (_gate)
        {
            error = "";
            if (_blocked)
            {
                error = LastLoadError ?? "游戏库尚未成功读取，已禁止写入以避免覆盖原文件。请稍后重试。";
                LastSaveError = error;
                return false;
            }
            try
            {
                using var gate = StorageFiles.AcquireLock(AppPaths.LibraryFile);
                var raw = StorageFiles.ReadAllTextOrNull(AppPaths.LibraryFile);
                var diskCorrupt = false;
                var diskJson = "[]";
                if (raw is not null)
                {
                    try
                    {
                        var parsed = JsonSerializer.Deserialize<List<GameEntry>>(raw, Options);
                        if (parsed is null) throw new JsonException("顶层不是游戏数组");
                        diskJson = JsonSerializer.Serialize(parsed.Where(g => g is not null).ToList(), Options);
                    }
                    catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException or ArgumentException)
                    {
                        Log.Warn("保存游戏库时发现磁盘 JSON 损坏：" + ex.Message);
                        diskCorrupt = true;
                    }
                }

                if (diskCorrupt)
                {
                    if (!_resetFromCorrupt)
                    {
                        error = "当前游戏库文件无法解析（可能被其它程序改坏），已取消保存且未覆盖原文件。";
                        LastSaveError = error;
                        Log.Warn(error);
                        return false;
                    }
                    // 本次 Load 已留档成功；写入前再次唯一留档同一份损坏内容，绝不覆盖已有留档。
                    if (!StorageFiles.TryArchiveCorrupt(AppPaths.LibraryFile, out var archived, out var archiveErr))
                    {
                        _blocked = true;
                        error = "游戏库文件损坏，且写入前再次留档失败（" + archiveErr + "）；已禁止写入，原文件保持不变。";
                        LastSaveError = error;
                        Log.Warn(error);
                        return false;
                    }
                    if (archived is not null) LastCorruptArchivePath = archived;
                    diskJson = "[]";
                }

                var localJson = JsonSerializer.Serialize(Games, Options);
                // 损坏恢复时基线为空；普通情况按“加载基线 / 当前磁盘 / 本次内存”三方合并，保留其它实例的新增/修改。
                var baselineJson = _resetFromCorrupt || diskCorrupt ? "[]" : JsonSerializer.Serialize(_baseline, Options);
                var mergedJson = StorageJsonMerge.Merge(baselineJson, diskJson, localJson);
                var merged = JsonSerializer.Deserialize<List<GameEntry>>(mergedJson, Options) ?? new List<GameEntry>();

                // 保持当前进程持有的对象引用不变（UI 的 Games 集合与 Library.Games 共享对象）。
                var localById = Games.GroupBy(g => g.Id ?? "", StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(gr => gr.Key, gr => gr.First(), StringComparer.OrdinalIgnoreCase);
                var result = new List<GameEntry>();
                foreach (var item in merged)
                {
                    if (item is null) continue;
                    if (localById.TryGetValue(item.Id ?? "", out var existing))
                    {
                        StorageJsonMerge.CopyObjectValues(existing, item);
                        result.Add(existing);
                    }
                    else result.Add(item);
                }
                Games = result;
                StorageFiles.WriteTextAtomic(AppPaths.LibraryFile, mergedJson);
                _baseline = CloneGames(Games);
                _resetFromCorrupt = false;
                _blocked = false;
                LastSaveError = null;
                error = "";
                return true;
            }
            catch (Exception ex)
            {
                error = "保存游戏库失败：" + ex.Message + "。原游戏库未被覆盖，请检查 data 目录写入权限或磁盘空间。";
                LastSaveError = error;
                Log.Warn(error);
                return false;
            }
        }
    }

    private static List<GameEntry> CloneGames(List<GameEntry> source) =>
        JsonSerializer.Deserialize<List<GameEntry>>(JsonSerializer.Serialize(source, Options), Options) ?? new List<GameEntry>();

    private void RestoreSnapshot(List<GameEntry> snapshot)
    {
        var oldById = snapshot.GroupBy(g => g.Id ?? "", StringComparer.OrdinalIgnoreCase)
            .ToDictionary(gr => gr.Key, gr => gr.First(), StringComparer.OrdinalIgnoreCase);
        var result = new List<GameEntry>();
        foreach (var old in snapshot)
        {
            var current = Games.FirstOrDefault(g => string.Equals(g.Id ?? "", old.Id ?? "", StringComparison.OrdinalIgnoreCase));
            if (current is not null)
            {
                StorageJsonMerge.CopyObjectValues(current, old);
                result.Add(current);
            }
            else
            {
                var restored = JsonSerializer.Deserialize<GameEntry>(JsonSerializer.Serialize(old, Options), Options);
                if (restored is not null) result.Add(restored);
            }
        }
        Games = result;
    }

    public GameEntry? Get(string id) => Games.FirstOrDefault(g => g.Id == id);

    public GameEntry? FindByRoot(string root)
        => Games.FirstOrDefault(g => string.Equals(Normalize(g.RootDir), Normalize(root), StringComparison.OrdinalIgnoreCase));

    public GameEntry AddOrUpdate(GameEntry entry, bool save = true)
    {
        lock (_gate)
        {
            if (_blocked)
                throw new StorageWriteException(LastLoadError ?? "游戏库尚未成功读取，已禁止写入以避免覆盖原文件。请稍后重试。");
            var snapshot = CloneGames(Games);
            var existing = Games.FirstOrDefault(g => g.Id == entry.Id)
                           ?? Games.FirstOrDefault(g => string.Equals(Normalize(g.RootDir), Normalize(entry.RootDir), StringComparison.OrdinalIgnoreCase));
            GameEntry result;
            if (existing != null)
            {
                existing.ExePath = entry.ExePath;
                existing.RootDir = entry.RootDir;
                existing.EngineId = entry.EngineId;
                existing.EngineName = entry.EngineName;
                if (string.IsNullOrWhiteSpace(existing.Title)) existing.Title = entry.Title;
                if (string.IsNullOrWhiteSpace(existing.CoverPath)) existing.CoverPath = entry.CoverPath;
                result = existing;
            }
            else
            {
                if (entry.AddedAt == 0) entry.AddedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds();
                Games.Add(entry);
                result = entry;
            }
            if (save)
            {
                try { Save(); }
                catch
                {
                    RestoreSnapshot(snapshot);
                    throw;
                }
                // Save 可能并入别的实例新增条目；返回当前库里的同一对象引用。
                result = Games.FirstOrDefault(g => string.Equals(g.Id ?? "", result.Id ?? "", StringComparison.OrdinalIgnoreCase)) ?? result;
            }
            return result;
        }
    }

    public void Remove(string id)
    {
        if (!TryRemove(id, out var error)) throw new StorageWriteException(error);
    }

    /// <summary>从库中移除条目并保存；失败时恢复原内存顺序并返回 false，原磁盘文件保持不变。</summary>
    public bool TryRemove(string id, out string error)
    {
        lock (_gate)
        {
            error = "";
            if (_blocked)
            {
                error = LastLoadError ?? "游戏库尚未成功读取，已禁止写入以避免覆盖原文件。请稍后重试。";
                LastSaveError = error;
                return false;
            }
            var snapshot = CloneGames(Games);
            Games.RemoveAll(g => g.Id == id);
            try
            {
                Save();
                return true;
            }
            catch (Exception ex)
            {
                RestoreSnapshot(snapshot);
                error = ex.Message;
                return false;
            }
        }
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

/// <summary>按期望版本精确加载的结果状态。</summary>
public enum ProjectExactLoadStatus { Ok, NotFound, Corrupt, RevisionMismatch, HashMismatch, Failed }

/// <summary>
/// LoadExactVersion 的结果：失败时在磁盘内容可解析的情况下携带当前修订/哈希（DiskRevision/DiskHash），
/// 供 CLI 打印可重试的 --overwrite-external 令牌；Ok 时 Project 已绑定该磁盘版本的新基线/新写租约。
/// </summary>
public sealed record ProjectExactLoadResult(ProjectExactLoadStatus Status, TranslationProject? Project, long DiskRevision, string? DiskHash, string? Message)
{
    public bool Ok => Status == ProjectExactLoadStatus.Ok;
}

/// <summary>只读磁盘版本快照：Readable=true 时 Revision/Hash 可用于生成 --overwrite-external 令牌。</summary>
public sealed record ProjectDiskVersion(bool Exists, bool Readable, long Revision, string? Hash);

public sealed class ProjectStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    private sealed class GameRootRegistration
    {
        public string RootDir = "";
        public string Title = "";
        public string TargetLang = "zh-CN";
    }
    private static readonly object RegistryGate = new();
    private static readonly Dictionary<string, GameRootRegistration> GameRoots = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string?> ActiveProjectPaths = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Round106：注册真实游戏根目录/标题/目标语言；仅注册后 PathFor 走游戏根首层 .gtbproj，未注册（如 fake selftest id）保持 legacy data\projects。</summary>
    public static void RegisterGameRoot(string gameId, string rootDir, string? title = null, string? targetLang = null)
    {
        if (string.IsNullOrWhiteSpace(gameId)) return;
        lock (RegistryGate)
        {
            var oldDefault = GameRoots.TryGetValue(gameId, out var old)
                ? Path.Combine(old.RootDir, ProjectFileFormat.DefaultFileName(old.Title, old.TargetLang)) : null;
            var reg = new GameRootRegistration
            {
                RootDir = string.IsNullOrWhiteSpace(rootDir) ? "" : rootDir,
                Title = string.IsNullOrWhiteSpace(title) ? (old?.Title ?? gameId) : title!,
                TargetLang = string.IsNullOrWhiteSpace(targetLang) ? (old?.TargetLang ?? "zh-CN") : targetLang!
            };
            GameRoots[gameId] = reg;
            var newDefault = string.IsNullOrWhiteSpace(reg.RootDir) ? null : Path.Combine(reg.RootDir, ProjectFileFormat.DefaultFileName(reg.Title, reg.TargetLang));
            if (ActiveProjectPaths.TryGetValue(gameId, out var active) && active is not null && oldDefault is not null
                && string.Equals(Path.GetFullPath(active), Path.GetFullPath(oldDefault), StringComparison.OrdinalIgnoreCase)
                && !string.Equals(oldDefault, newDefault, StringComparison.OrdinalIgnoreCase))
                ActiveProjectPaths[gameId] = null;
        }
    }

    public static void RegisterGame(GameEntry game, string? targetLang = null)
    {
        if (game is null || string.IsNullOrWhiteSpace(game.Id)) return;
        // Round106 must-fix：与迁移/列表/DefaultFileName 统一使用 DisplayTitle 规则（TitleTranslated 优先，空则 Title）。
        RegisterGameRoot(game.Id, game.RootDir, game.DisplayTitle, targetLang);
    }

    public static void UnregisterGameRoot(string gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId)) return;
        lock (RegistryGate) { GameRoots.Remove(gameId); ActiveProjectPaths.Remove(gameId); }
    }

    /// <summary>显式外部工程/已选工程路径覆盖（仅影响已注册真实游戏）；null 恢复默认根目录路径。</summary>
    public static void SetActiveProjectPath(string gameId, string? path)
    {
        if (string.IsNullOrWhiteSpace(gameId)) return;
        lock (RegistryGate)
        {
            if (string.IsNullOrWhiteSpace(path)) ActiveProjectPaths[gameId] = null;
            else ActiveProjectPaths[gameId] = path;
        }
    }

    public static string? GetActiveProjectPath(string gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId)) return null;
        lock (RegistryGate) return ActiveProjectPaths.TryGetValue(gameId, out var p) ? p : null;
    }

    public static string PathFor(string gameId)
    {
        lock (RegistryGate)
        {
            if (GameRoots.TryGetValue(gameId, out var reg) && !string.IsNullOrWhiteSpace(reg.RootDir))
            {
                if (ActiveProjectPaths.TryGetValue(gameId, out var active) && !string.IsNullOrWhiteSpace(active)) return active!;
                return Path.Combine(reg.RootDir, ProjectFileFormat.DefaultFileName(reg.Title, reg.TargetLang));
            }
        }
        return Path.Combine(AppPaths.ProjectsDir, gameId + ".project.json");
    }

    private sealed class LeaseState
    {
        public string? Hash;
        public long Revision;
        public long LastSeq;
        public long IssuedSeq;
    }

    private readonly record struct LeaseInfo(string Hash, long Revision, long LastSeq);

    /// <summary>进程内写入租约表：键为 gameId+ownerId，值为该租约最近一次成功写出/确认的磁盘版本与写意图序号。</summary>
    private static readonly object LeaseGate = new();
    private static readonly Dictionary<string, LeaseState> LeaseStates = new(StringComparer.OrdinalIgnoreCase);

    private static string LeaseKey(string gameId, string? ownerId) =>
        gameId.ToLowerInvariant() + "\u0001" + (ownerId ?? "");

    /// <summary>Capture/Save 每次形成写意图时分配一个按 gameId+ownerId 单调递增的序号（同一对象也单调，且不依赖是否写成功）。</summary>
    internal static long ReserveWriteIntent(string gameId, string? ownerId, long objectSeq)
    {
        if (string.IsNullOrWhiteSpace(gameId) || gameId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return 0;
        lock (LeaseGate)
        {
            var key = LeaseKey(gameId, ownerId);
            if (!LeaseStates.TryGetValue(key, out var state))
            {
                state = new LeaseState();
                LeaseStates[key] = state;
            }
            var baseline = Math.Max(state.IssuedSeq, objectSeq);
            if (baseline == long.MaxValue) throw new InvalidOperationException("写入意图序号已达到上限");
            state.IssuedSeq = baseline + 1;
            return state.IssuedSeq;
        }
    }

    /// <summary>清理某游戏的全部旧租约：仅用于 Delete/RestoreBackup 这类真实版本切换。
    /// 只读 Load/LoadExactVersion 绝不能调用它，否则会误伤同进程仍活跃的编辑对象（统计/宿主窗口反复 Load 后保存被误判为外部修改）。</summary>
    internal static void ClearProjectLeases(string gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId)) return;
        var prefix = gameId.ToLowerInvariant() + "\u0001";
        lock (LeaseGate)
        {
            var stale = LeaseStates.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList();
            foreach (var key in stale) LeaseStates.Remove(key);
        }
    }

    private static LeaseInfo? GetLeaseInfo(string gameId, string? ownerId)
    {
        lock (LeaseGate)
        {
            if (LeaseStates.TryGetValue(LeaseKey(gameId, ownerId), out var state) && state.Hash is not null)
                return new LeaseInfo(state.Hash, state.Revision, state.LastSeq);
            return null;
        }
    }

    private static void CommitLease(string gameId, string? ownerId, long seq, string hash, long revision)
    {
        lock (LeaseGate)
        {
            var key = LeaseKey(gameId, ownerId);
            if (!LeaseStates.TryGetValue(key, out var state))
            {
                state = new LeaseState();
                LeaseStates[key] = state;
            }
            state.Hash = hash;
            state.Revision = revision;
            state.LastSeq = Math.Max(state.LastSeq, seq);
            state.IssuedSeq = Math.Max(state.IssuedSeq, seq);
        }
    }

    /// <summary>
    /// 后台队列成功写入/确认某快照后，把该 owner 的最新基线/修订同步回被捕获的 live TranslationProject。
    /// 仅当 live 仍是同一 owner、其 Revision 仍等于快照 Revision（期间没有较新的同步 Save/队列回写推进它），
    /// 且租约表里该 owner 的当前版本仍就是本次结果（快照序号不早于租约最后序号）时才回写；
    /// 任一条件不满足（旧快照晚到、并发 Save 已完成、租约已被恢复/删除清理）一律跳过，绝不回退较新基线。
    /// </summary>
    internal static bool TrySyncLiveBaseline(TranslationProject? project, ProjectSnapshot snapshot, string? hash, long revision, long updatedAt)
    {
        if (project is null || string.IsNullOrEmpty(snapshot.OwnerId) || hash is null) return false;
        lock (project)
        {
            if (!string.Equals(project.GameId, snapshot.GameId, StringComparison.Ordinal)) return false;
            if (!string.Equals(project.WriteOwnerId, snapshot.OwnerId, StringComparison.Ordinal)) return false;
            if (project.Revision != snapshot.Revision) return false;
            lock (LeaseGate)
            {
                if (!LeaseStates.TryGetValue(LeaseKey(snapshot.GameId, snapshot.OwnerId), out var state) || state.Hash is null)
                    return false;
                if (snapshot.LeaseSeq < state.LastSeq) return false;
                if (state.Revision != revision || !string.Equals(state.Hash, hash, StringComparison.OrdinalIgnoreCase)) return false;
            }
            project.BaselineHash = hash;
            project.BaselineRevision = revision;
            project.Revision = revision;
            if (updatedAt > 0) project.UpdatedAt = updatedAt;
            return true;
        }
    }

    public static TranslationProject? Load(string gameId)
    {
        try
        {
            var f = PathFor(gameId);
            if (!File.Exists(f)) return null;
            var raw = ReadAllTextShared(f);
            if (ProjectFileFormat.IsGtbprojPath(f) && !ProjectFileFormat.TryReadValidProject(raw, out _, out var fmtErr))
            {
                Log.Warn("读取 .gtbproj 失败（格式签名/版本/必要段落无效）：" + fmtErr);
                return null;
            }
            if (!TryReadProjectState(raw, out var hash, out var rev) || hash is null)
            {
                Log.Warn("读取翻译项目失败：JSON 损坏或 Revision 非法，未加载且原文件保留");
                return null;
            }
            return ApplyLoadedLease(gameId, raw, hash, rev);
        }
        catch (Exception ex) { Log.Warn("读取翻译项目失败：" + ex.Message); return null; }
    }

    /// <summary>
    /// 磁盘内容已由 TryReadProjectState 校验通过后的公共加载收尾：反序列化并绑定新基线/新写租约。
    /// Load 与 LoadExactVersion 共用，避免两处行为漂移。
    /// </summary>
    private static TranslationProject? ApplyLoadedLease(string gameId, string raw, string hash, long revision)
    {
        var loaded = JsonSerializer.Deserialize<TranslationProject>(raw, Options);
        if (loaded is null) return null;
        loaded.Revision = revision;
        loaded.BaselineRevision = revision;
        loaded.BaselineHash = hash;
        loaded.WriteOwnerId = Guid.NewGuid().ToString("N");
        // Round133（T4-D）：复制游戏目录后，随目录带过来的 .gtbproj 里 GameId 仍是旧路径的 id；
        // 若按新目录 id 加载却保留旧 GameId，保存会写到旧 id 的 legacy 路径并误判外部版本冲突。
        // 仅当工程文件就在当前游戏注册根目录内时按当前 id 重绑；显式外部工程（目录外）保持自己的 GameId。
        RebindGameIdIfInsideGameRoot(loaded, gameId);
        // 只读加载不得清空该 gameId 的其他 owner 租约：同进程的统计 worker/LaunchLastHost/NativeHostWindow 都会 Load，
        // 清掉正在编辑对象的租约会让其后续保存被误判为“外部修改”。新 owner 尚未写入、不会命中任何旧租约；
        // 旧条目保留（内存增长可接受），只在 Delete/RestoreBackup 这类真实版本切换时清理。
        return loaded;
    }

    private static void RebindGameIdIfInsideGameRoot(TranslationProject loaded, string gameId)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(gameId) || string.IsNullOrWhiteSpace(loaded.GameId)) return;
            if (string.Equals(loaded.GameId, gameId, StringComparison.OrdinalIgnoreCase)) return;
            string root;
            lock (RegistryGate)
            {
                if (!GameRoots.TryGetValue(gameId, out var reg) || string.IsNullOrWhiteSpace(reg.RootDir)) return;
                root = reg.RootDir;
            }
            var projectPath = Path.GetFullPath(PathFor(gameId));
            var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                           + Path.DirectorySeparatorChar;
            if (!projectPath.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) return;
            Log.Info($"项目 GameId 与当前游戏目录不一致（{loaded.GameId} → {gameId}），工程在游戏目录内，按当前目录重绑");
            loaded.GameId = gameId;
        }
        catch { }
    }

    /// <summary>
    /// 仅当 ProjectFileGate 内读到的磁盘当前版本与期望 Revision + 规范化哈希（忽略大小写）完全一致时才加载项目，
    /// 并把该版本设为新基线/新写租约；不匹配、损坏或缺失时不反序列化、不改租约、不写盘。
    /// 这里只消费一次“期望版本”令牌：加载成功后的保存仍走普通基线/租约 Guard，不携带任何永久强制覆盖标志。
    /// </summary>
    public static ProjectExactLoadResult LoadExactVersion(string gameId, long expectedRevision, string expectedHash)
    {
        long currentRev = 0;
        string? currentHash = null;
        try
        {
            using var fileGate = ProjectFileGate.Enter(gameId);
            var f = PathFor(gameId);
            if (!File.Exists(f))
                return new(ProjectExactLoadStatus.NotFound, null, 0, null, "项目文件不存在，无法按期望版本加载");
            string raw;
            try { raw = ReadAllTextShared(f); }
            catch (Exception ex)
            {
                return new(ProjectExactLoadStatus.Failed, null, 0, null, "读取项目文件失败：" + ex.Message);
            }
            if (!TryReadProjectState(raw, out currentHash, out currentRev) || currentHash is null)
                return new(ProjectExactLoadStatus.Corrupt, null, 0, null, "当前项目文件 JSON 损坏或 Revision 非法，已拒绝按期望版本加载（原文件未改动）");
            if (ProjectFileFormat.IsGtbprojPath(f) && !ProjectFileFormat.TryReadValidProject(raw, out _, out var fmtErr))
                return new(ProjectExactLoadStatus.Corrupt, null, currentRev, currentHash, "当前 .gtbproj 格式签名/版本无效：" + fmtErr + "（原文件未改动）");
            var expected = (expectedHash ?? "").Trim();
            if (currentRev != expectedRevision)
                return new(ProjectExactLoadStatus.RevisionMismatch, null, currentRev, currentHash,
                    $"期望版本 r{expectedRevision} 与当前磁盘版本 r{currentRev} 不一致（原文件未改动）");
            if (!string.Equals(currentHash, expected, StringComparison.OrdinalIgnoreCase))
                return new(ProjectExactLoadStatus.HashMismatch, null, currentRev, currentHash,
                    "期望内容哈希与当前磁盘版本不一致（原文件未改动）");
            var loaded = ApplyLoadedLease(gameId, raw, currentHash, currentRev);
            if (loaded is null)
                return new(ProjectExactLoadStatus.Corrupt, null, currentRev, currentHash, "项目内容无法解析（原文件未改动）");
            return new(ProjectExactLoadStatus.Ok, loaded, currentRev, currentHash, null);
        }
        catch (Exception ex)
        {
            return new(ProjectExactLoadStatus.Failed, null, currentRev, currentHash, "按期望版本加载失败：" + ex.Message);
        }
    }

    /// <summary>只读查看磁盘当前版本（不反序列化、不加载/清理租约、不写盘），用于 CLI 冲突失败后提示可重试令牌。</summary>
    public static ProjectDiskVersion ReadDiskVersion(string gameId)
    {
        try
        {
            using var fileGate = ProjectFileGate.Enter(gameId);
            return ReadDiskVersionUnderGate(gameId);
        }
        catch { return new ProjectDiskVersion(false, false, 0, null); }
    }

    private static ProjectDiskVersion ReadDiskVersionUnderGate(string gameId)
    {
        var f = PathFor(gameId);
        if (!File.Exists(f)) return new ProjectDiskVersion(false, false, 0, null);
        try
        {
            var raw = ReadAllTextShared(f);
            if (TryReadProjectState(raw, out var hash, out var rev) && hash is not null
                && (!ProjectFileFormat.IsGtbprojPath(f) || ProjectFileFormat.TryReadValidProject(raw, out _, out _)))
                return new ProjectDiskVersion(true, true, rev, hash);
        }
        catch { }
        return new ProjectDiskVersion(true, false, 0, null);
    }

    private static string ReadAllTextShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs, Encoding.UTF8, true);
        return sr.ReadToEnd();
    }

    /// <summary>每个项目保留几份历史备份（轮转，最旧的删掉）。</summary>
    public const int KeepBackups = 5;

    /// <summary>Round106：项目历史备份目录走 GameStorage（game→&lt;root&gt;\.gtbox\project-backups\gameId；appdata→旧 data\projects\.backups\gameId；off→不写；未注册/无活动回退旧目录）。</summary>
    public static string BackupDirFor(string gameId) =>
        GameStorage.ResolveProjectBackupsDir(gameId) ?? Path.Combine(AppPaths.ProjectsDir, ".backups", gameId);
    public static bool IsProjectBackupDisabled => GameStorage.IsPatchBackupDisabled;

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
            if (IsProjectBackupDisabled || !File.Exists(currentFile)) return null;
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

    private static readonly JsonDocumentOptions StrictJsonOptions = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow
    };

    /// <summary>严格解析项目 JSON 并计算结构化规范化哈希：根必须是对象；Revision 大小写不敏感且必须为非负整数；
    /// 仅忽略根 UpdatedAt/Revision，对象键递归排序、数组保持原顺序，不再用文本正则替换。</summary>
    private static bool TryReadProjectState(string json, out string? hash, out long revision)
    {
        hash = null; revision = 0;
        try
        {
            var node = JsonNode.Parse(json, documentOptions: StrictJsonOptions);
            if (node is not JsonObject root) return false;
            bool sawRevision = false;
            foreach (var kv in root)
            {
                if (!string.Equals(kv.Key, "Revision", StringComparison.OrdinalIgnoreCase)) continue;
                if (sawRevision || kv.Value is not JsonValue rv || !rv.TryGetValue<long>(out var r) || r < 0) return false;
                sawRevision = true; revision = r;
            }
            hash = CanonicalHash(root);
            return true;
        }
        catch { return false; }
    }

    private static string CanonicalHash(JsonObject root)
    {
        var sb = new StringBuilder();
        WriteCanonical(root, sb, true);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    private static void WriteCanonical(JsonNode? node, StringBuilder sb, bool isRoot)
    {
        switch (node)
        {
            case null: sb.Append("null"); break;
            case JsonObject obj:
                sb.Append('{');
                bool first = true;
                foreach (var kv in obj.OrderBy(k => k.Key, StringComparer.Ordinal))
                {
                    if (isRoot && (string.Equals(kv.Key, "UpdatedAt", StringComparison.OrdinalIgnoreCase)
                                   || string.Equals(kv.Key, "Revision", StringComparison.OrdinalIgnoreCase))) continue;
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append(JsonSerializer.Serialize(kv.Key));
                    sb.Append(':');
                    WriteCanonical(kv.Value, sb, false);
                }
                sb.Append('}');
                break;
            case JsonArray arr:
                sb.Append('[');
                for (int i = 0; i < arr.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    WriteCanonical(arr[i], sb, false);
                }
                sb.Append(']');
                break;
            default:
                sb.Append(node.ToJsonString());
                break;
        }
    }

    private static string CandidateHash(ProjectSnapshot candidate)
    {
        var node = JsonSerializer.SerializeToNode(candidate with { UpdatedAt = 0, Revision = 0 }, Options);
        if (node is not JsonObject root) throw new InvalidOperationException("候选项目序列化结果不是对象");
        return CanonicalHash(root);
    }

    private static long NextRevision(params long[] revisions)
    {
        var max = revisions.Length == 0 ? 0 : revisions.Max();
        if (max == long.MaxValue) throw new OverflowException("项目修订号已达到上限");
        return max + 1;
    }

    /// <summary>
    /// 把完整文本写入同目录的 .tmp 后原子替换到目标文件。目标存在时优先使用 File.Replace：
    /// 与 File.Move(overwrite:true) 不同，它在其他句柄以 FileShare.ReadWrite|FileShare.Delete 共享读打开期间仍可完成替换。
    /// 仅在平台/文件系统明确不支持原子替换时回退 Move；真正的权限/共享冲突/IO 错误原样抛出，由调用方报告失败。
    /// finally 保证本次 .tmp 无论成功失败都不残留（失败时尽力删除、忽略清理异常）。
    /// </summary>
    private static void WriteTextAtomic(string target, string content)
    {
        var tmp = target + ".tmp";
        try
        {
            File.WriteAllText(tmp, content, new UTF8Encoding(false));
            if (File.Exists(target))
            {
                try
                {
                    File.Replace(tmp, target, null, ignoreMetadataErrors: true);
                    return;
                }
                catch (FileNotFoundException) { /* 目标在检查后消失：按不存在走不覆盖 Move */ }
                catch (DirectoryNotFoundException) { /* 交给后面 Move 抛出并清理 tmp */ }
                catch (Exception ex) when (IsReplaceUnsupported(ex))
                {
                    // 平台/特殊文件系统不支持替换：仅这种情况允许回退到 Move。
                }
            }
            if (!File.Exists(target)) File.Move(tmp, target);
            else File.Move(tmp, target, true);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }

    private static bool IsReplaceUnsupported(Exception ex)
    {
        if (ex is NotSupportedException) return true; // 含 PlatformNotSupportedException
        if (ex is not IOException io) return false;
        var code = io.HResult & 0xFFFF;
        // 仅把明确表示“替换操作不受支持”的错误视为可回退：
        // Windows: ERROR_INVALID_FUNCTION(1)/ERROR_NOT_SUPPORTED(50)/ERROR_INVALID_PARAMETER(87)/ERROR_CALL_NOT_IMPLEMENTED(120)；
        // Unix 原始 errno: ENOSYS(38)/EOPNOTSUPP(95)。
        // 共享冲突、磁盘满、权限不足等其余 IOException 不回退，避免吞掉真实写入故障。
        return OperatingSystem.IsWindows()
            ? code is 1 or 50 or 87 or 120
            : code is 38 or 95;
    }

    /// <summary>
    /// 统一受保护提交原语（同步 Save 与后台队列共用）：在 ProjectFileGate 跨进程锁内完成
    /// 读磁盘版本 -> 无变化跳过/基线+租约冲突判断 -> 分配新 Revision -> 序列化 -> 备份 -> 原子替换。
    /// 认可来源只有两个：本快照的 BaselineHash+BaselineRevision，或同一进程内租约表记录的
    /// 该 owner 上次成功写出/确认的磁盘版本（还要求 snapshot.LeaseSeq 不早于租约最后序号）。
    /// 文件缺失/损坏/修订不符/内容不符/旧序号晚到一律判冲突，不静默覆盖；冲突时保留磁盘外部版本与本候选双副本。
    /// 成功（写入或确认无变化跳过）后在同一 ProjectFileGate 临界区内更新租约。
    /// </summary>
    internal static ProjectWriteOutcome WriteSnapshotJsonGuarded(string gameId, ProjectSnapshot snapshot)
    {
        if (string.IsNullOrWhiteSpace(gameId) || gameId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return new(ProjectWriteResult.Failed);
        // M1 全路径落盘防线：runtime-template 非法占位绝不写盘（其他路径已提前拦截，此处兜底 Save/队列/延迟保存/工具调用）。
        var invalidTemplate = snapshot.Segments?.FirstOrDefault(s =>
            TemplatePlaceholderGuard.IsTemplateKind(s.Kind)
            && !TemplatePlaceholderGuard.IsAcceptableSegment(s.Kind, s.Original, s.Translated));
        if (invalidTemplate is not null)
        {
            Log.Warn($"拒绝保存翻译项目：动态模板 {invalidTemplate.Id}（{invalidTemplate.File} · {invalidTemplate.Locator}）" + TemplatePlaceholderGuard.InvalidMessage);
            return new(ProjectWriteResult.Failed);
        }
        try
        {
            using var fileGate = ProjectFileGate.Enter(gameId);
            // Round106 must-fix：优先使用快照捕获时固定的路径；避免切工程/改active后旧pending写到新工程或legacy。
            var f = !string.IsNullOrWhiteSpace(snapshot.ProjectPath) ? snapshot.ProjectPath! : PathFor(gameId);
            bool gtbproj = ProjectFileFormat.IsGtbprojPath(f);
            if (gtbproj) snapshot = snapshot with { Format = ProjectFileFormat.Name, FormatVersion = ProjectFileFormat.Version };
            bool diskExists = File.Exists(f);
            string? diskHash = null; long diskRev = 0; bool diskCorrupt = false;
            if (diskExists)
            {
                try
                {
                    var raw = ReadAllTextShared(f);
                    if (TryReadProjectState(raw, out diskHash, out diskRev) && (!gtbproj || ProjectFileFormat.TryReadValidProject(raw, out _, out _))) { }
                    else diskCorrupt = true;
                }
                catch { diskCorrupt = true; }
            }
            var candidateHash = CandidateHash(snapshot);
            var baselineHash = snapshot.BaselineHash;
            var baselineRev = snapshot.BaselineRevision;
            bool hasBaseline = baselineHash is not null;

            // 租约表是“本副本上次成功写出的磁盘版本”的唯一权威来源；在跨进程文件锁内读取并校验。
            var lease = GetLeaseInfo(gameId, snapshot.OwnerId);
            bool sameAsOwn = lease is { } ownLease && diskExists && !diskCorrupt
                && diskHash == ownLease.Hash && diskRev == ownLease.Revision
                && snapshot.LeaseSeq >= ownLease.LastSeq;

            if (hasBaseline)
            {
                bool sameAsBaseline = diskExists && !diskCorrupt && diskHash == baselineHash && diskRev == baselineRev;
                if (!sameAsBaseline && !sameAsOwn)
                {
                    var diskCopy = diskExists ? PreserveConflictCopy(gameId, f) : null;
                    var localJson = JsonSerializer.Serialize(snapshot with { Revision = Math.Max(baselineRev, lease?.Revision ?? 0) }, Options);
                    var localCopy = PreserveConflictCandidate(gameId, localJson);
                    Log.Warn($"项目版本冲突/被外部修改或删除，拒绝覆盖：{gameId}（磁盘版本 r{diskRev}，基线 r{baselineRev}；外部副本 {diskCopy ?? "未生成"}；本地候选 {localCopy ?? "未生成"}）");
                    return new(ProjectWriteResult.Conflict, diskHash, diskCopy, localCopy, null, diskRev);
                }
                // 只有磁盘版本仍属于本副本基线或本租约认可的当前版本时才允许“无变化跳过”；
                // 旧租约遇到同内容但新修订的恢复版本（ABA）必须已在上面判冲突，不能把恢复版本记成自己的当前版本。
                if (diskExists && !diskCorrupt && diskHash == candidateHash)
                {
                    CommitLease(gameId, snapshot.OwnerId, snapshot.LeaseSeq, diskHash!, diskRev);
                    return new(ProjectWriteResult.SkippedUnchanged, diskHash, null, null, diskHash, diskRev, 0);
                }
            }
            else
            {
                if (diskExists && !diskCorrupt && diskHash == candidateHash)
                {
                    CommitLease(gameId, snapshot.OwnerId, snapshot.LeaseSeq, diskHash!, diskRev);
                    return new(ProjectWriteResult.SkippedUnchanged, diskHash, null, null, diskHash, diskRev, 0);
                }
                if (diskExists && !snapshot.AllowLegacyOverwrite && !sameAsOwn)
                {
                    // 无基线的新对象第一次写时磁盘上已经有同名项目：默认判冲突，不再静默覆盖外部版本。
                    var diskCopy = diskExists ? PreserveConflictCopy(gameId, f) : null;
                    var localJson = JsonSerializer.Serialize(snapshot with { UpdatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds(), Revision = NextRevision(diskRev) }, Options);
                    var localCopy = PreserveConflictCandidate(gameId, localJson);
                    Log.Warn($"新对象无加载基线但磁盘已有项目，拒绝覆盖：{gameId}（外部副本 {diskCopy ?? "未生成"}；本地候选 {localCopy ?? "未生成"}）");
                    return new(ProjectWriteResult.Conflict, diskHash, diskCopy, localCopy, null, diskRev);
                }
                // 显式兼容覆盖也不能绕过同一租约的写意图顺序：已有更高序号成功写入后，旧快照不得回退覆盖。
                if (lease is { } leaseOrder && snapshot.LeaseSeq < leaseOrder.LastSeq)
                {
                    var diskCopy = diskExists ? PreserveConflictCopy(gameId, f) : null;
                    var localJson = JsonSerializer.Serialize(snapshot with { UpdatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds(), Revision = Math.Max(leaseOrder.Revision, snapshot.Revision) }, Options);
                    var localCopy = PreserveConflictCandidate(gameId, localJson);
                    Log.Warn($"旧写意图晚到，拒绝覆盖同一租约的更新版本：{gameId}（快照序号 {snapshot.LeaseSeq} < 租约序号 {leaseOrder.LastSeq}；外部副本 {diskCopy ?? "未生成"}；本地候选 {localCopy ?? "未生成"}）");
                    return new(ProjectWriteResult.Conflict, diskHash, diskCopy, localCopy, null, diskRev);
                }
            }
            long newRevision = NextRevision(diskRev, baselineRev, sameAsOwn ? lease.GetValueOrDefault().Revision : 0);
            long now = DateTimeOffset.Now.ToUnixTimeMilliseconds();
            var finalSnap = snapshot with { UpdatedAt = now, Revision = newRevision };
            var finalJson = JsonSerializer.Serialize(finalSnap, Options);
            BackupBeforeSave(gameId, f, rotate: true, out _);
            WriteTextAtomic(f, finalJson);
            CommitLease(gameId, snapshot.OwnerId, snapshot.LeaseSeq, candidateHash, newRevision);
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
            var snapshot = ProjectSnapshot.Capture(project);
            var outcome = WriteSnapshotJsonGuarded(project.GameId, snapshot);
            if (outcome.Result is ProjectWriteResult.Written or ProjectWriteResult.SkippedUnchanged)
            {
                // 与后台队列的基线回写共用 project 锁，避免旧快照的延迟回写覆盖较新同步 Save 的基线。
                lock (project)
                {
                    var writtenPath = !string.IsNullOrWhiteSpace(snapshot.ProjectPath) ? snapshot.ProjectPath! : PathFor(project.GameId);
                    if (ProjectFileFormat.IsGtbprojPath(writtenPath)) { project.Format = ProjectFileFormat.Name; project.FormatVersion = ProjectFileFormat.Version; }
                    project.BaselineHash = outcome.Hash ?? snapshot.BaselineHash;
                    project.BaselineRevision = outcome.Revision;
                    project.Revision = outcome.Revision;
                    if (outcome.Result == ProjectWriteResult.Written && outcome.UpdatedAt > 0) project.UpdatedAt = outcome.UpdatedAt;
                }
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

    /// <summary>Round106：导出/另存完整工程到指定路径（原子写；.gtbproj 强制格式签名；不改变当前活动工程/租约基线）。</summary>
    public static bool SaveCopyToPath(TranslationProject project, string path, out string error)
    {
        error = "";
        try
        {
            if (project is null || string.IsNullOrWhiteSpace(path)) { error = "工程或目标路径为空"; return false; }
            var invalidTemplate = project.Segments?.FirstOrDefault(s =>
                TemplatePlaceholderGuard.IsTemplateKind(s.Kind)
                && !TemplatePlaceholderGuard.IsAcceptableSegment(s.Kind, s.Original, s.Translated));
            if (invalidTemplate is not null)
            {
                error = $"拒绝保存：动态模板 {invalidTemplate.Id} " + TemplatePlaceholderGuard.InvalidMessage;
                Log.Warn(error);
                return false;
            }
            var target = Path.GetFullPath(path);
            if (ProjectFileFormat.IsGtbprojPath(target)) { project.Format = ProjectFileFormat.Name; project.FormatVersion = ProjectFileFormat.Version; }
            var dir = Path.GetDirectoryName(target);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            WriteTextAtomic(target, JsonSerializer.Serialize(project, Options));
            return true;
        }
        catch (Exception ex) { error = "保存工程失败：" + ex.Message; Log.Warn(error); return false; }
    }


    /// <summary>
    /// 把当前文件复制到 .backups\&lt;gameId&gt;\&lt;时间戳&gt;.json，并轮转只留 <see cref="KeepBackups"/> 份。
    /// 一次性写入把项目改坏时（清洗事故就是这么来的），可以拿这里的历史版本回滚。
    /// <paramref name="rotate"/>=false 时只复制当前状态不删除任何旧备份（恢复流程写入成功后再显式 <see cref="PruneBackups"/>）。
    /// 返回本次新建的当前状态备份路径；无当前文件时返回 null 且 error 为 null；
    /// 复制/校验失败时返回 null 且 error 给出原因（调用方据此决定是否允许继续覆盖）。
    /// </summary>
    private static string? BackupBeforeSave(string gameId, string currentFile, bool rotate, out string? error)
    {
        error = null;
        try
        {
            if (IsProjectBackupDisabled || !File.Exists(currentFile)) return null;
            var dir = BackupDirFor(gameId);
            Directory.CreateDirectory(dir);
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            var dest = Path.Combine(dir, stamp + ".json");
            var suffix = 0;
            while (File.Exists(dest)) dest = Path.Combine(dir, stamp + "-" + (++suffix) + ".json");
            File.Copy(currentFile, dest, false);
            // 校验留档确实是完整副本（期间源文件若被截断/改写则视为备份失败）。
            var srcLength = new FileInfo(currentFile).Length;
            var dstLength = new FileInfo(dest).Length;
            if (srcLength != dstLength)
                throw new IOException($"备份副本大小不一致（源 {srcLength} 字节 / 备份 {dstLength} 字节）");
            if (rotate) PruneBackups(gameId);
            return dest;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            Log.Warn("备份翻译项目失败：" + ex.Message);
            return null;
        }
    }

    /// <summary>轮转备份目录至 <see cref="KeepBackups"/> 份；只应在当前状态已成功备份/写入后调用。</summary>
    private static void PruneBackups(string gameId)
    {
        try
        {
            if (IsProjectBackupDisabled) return;
            var dir = BackupDirFor(gameId);
            if (!Directory.Exists(dir)) return;
            // 轮转：按“时间戳 + 数值序号”排序（stamp.json=0，stamp-1=1，stamp-2=2，stamp-10=10），删最旧。
            var all = Directory.GetFiles(dir, "*.json").OrderBy(BackupSortKey).ToList();
            foreach (var old in all.Take(Math.Max(0, all.Count - KeepBackups)))
            {
                try { File.Delete(old); } catch { }
            }
        }
        catch (Exception ex) { Log.Warn("轮转翻译项目备份失败：" + ex.Message); }
    }

    /// <summary>列出某个项目的历史备份（新→旧）。</summary>
    public static List<(string path, DateTime time)> ListBackups(string gameId)
    {
        var list = new List<(string, DateTime)>();
        try
        {
            if (IsProjectBackupDisabled) return list;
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
            if (IsProjectBackupDisabled) return (false, "项目历史备份已关闭（存储位置 off），未恢复", null);
            var backups = ListBackups(gameId);
            if (backups.Count == 0) return (false, "这个项目还没有历史备份", null);
            (string path, DateTime time) pick;
            if (which is null)
            {
                // 未指定（或 CLI 传“最新/latest”）才选最新一份。
                pick = backups[0];
            }
            else if (string.IsNullOrWhiteSpace(which))
            {
                return (false, "备份文件名不能为空；要恢复最新请省略名称或使用“最新/latest”", null);
            }
            else
            {
                // 1) 精确文件名优先（即使它同时也是其他备份名的前缀，例如 stamp.json 与 stamp-1.json 并存）。
                var exact = backups.FirstOrDefault(b => string.Equals(Path.GetFileName(b.path), which, StringComparison.Ordinal));
                if (exact.path is not null)
                {
                    pick = exact;
                }
                else
                {
                    // 2) 否则按前缀匹配：必须唯一命中；多个候选时明确失败且不写盘、不备份，绝不静默选“最新匹配”。
                    var matches = backups.Where(b => Path.GetFileName(b.path).StartsWith(which, StringComparison.Ordinal)).ToList();
                    if (matches.Count == 0)
                        return (false, $"没找到备份 {which}（用 --backups 看列表）", null);
                    if (matches.Count > 1)
                    {
                        var names = string.Join("、", matches.Select(b => Path.GetFileName(b.path)));
                        return (false, $"备份名“{which}”不唯一，匹配到 {matches.Count} 份：{names}；请给出完整文件名或更具体的前缀（未改动当前项目）", null);
                    }
                    pick = matches[0];
                }
            }

            var current = PathFor(gameId);
            long currentRev = 0;
            if (File.Exists(current))
            {
                if (!TryReadProjectState(ReadAllTextShared(current), out _, out currentRev))
                    return (false, "当前项目文件 JSON 损坏或 Revision 非法，已中止恢复（原文件保留）", null);
            }
            var backupRaw = ReadAllTextShared(pick.path);
            if (!TryReadProjectState(backupRaw, out _, out var backupRev))
                return (false, "备份文件 JSON 损坏或 Revision 非法，已中止恢复", null);
            var restored = JsonSerializer.Deserialize<TranslationProject>(backupRaw, Options);
            if (restored is null) return (false, "备份内容无法解析，已中止恢复", null);
            // 恢复等同于一次真实写入：分配比当前和备份都更大的新修订，旧租约即使内容碰巧等于旧基线也会因 Revision 不同被判冲突（防 ABA）。
            // 修订计算与恢复内容校验必须在任何备份/轮转/写盘之前完成：例如备份为 long.MaxValue 时 NextRevision 溢出，
            // 此时不得新增当前状态备份、轮转旧备份或改动当前项目文件。
            restored.Revision = NextRevision(currentRev, Math.Max(backupRev, restored.Revision));
            restored.UpdatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds();
            var restoredJson = JsonSerializer.Serialize(restored, Options);
            if (!TryReadProjectState(restoredJson, out var restoredHash, out _) || restoredHash is null)
                return (false, "恢复内容校验失败", null);
            // 先复制当前状态保住现状，但写入成功前绝不轮转：目标只读/共享占用导致写入失败时，
            // 必须保留所有旧备份（尤其是用户选中的最旧一份），不得先删后写。
            var createdBackup = BackupBeforeSave(gameId, current, rotate: false, out var backupError);
            // P0-6：当前文件存在但备份未成功时必须中止恢复，不能覆盖后还宣称“已备份当前版本”。
            if (createdBackup is null && File.Exists(current))
                return (false, "恢复前备份当前项目失败，已中止恢复（未改动当前项目）：" + (backupError ?? "未生成备份文件"), null);
            try
            {
                WriteTextAtomic(current, restoredJson);
            }
            catch
            {
                // 写入失败时仅移除本次 BackupBeforeSave 新建的那一份当前状态备份，避免失败重试导致备份无限增长；
                // 先确认路径确属本次新建的备份文件（不在原备份列表、不是被选备份、位于本项目备份目录），原备份全部保留。
                // 清理失败只记日志，不掩盖原始写入异常。
                try
                {
                    if (createdBackup is not null)
                    {
                        var createdFull = Path.GetFullPath(createdBackup);
                        var backupDirFull = Path.GetFullPath(BackupDirFor(gameId)).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                        var isThisAttemptBackup = !backups.Any(b => string.Equals(Path.GetFullPath(b.path), createdFull, StringComparison.OrdinalIgnoreCase))
                            && !string.Equals(createdFull, Path.GetFullPath(pick.path), StringComparison.OrdinalIgnoreCase)
                            && string.Equals(Path.GetDirectoryName(createdFull), backupDirFull, StringComparison.OrdinalIgnoreCase);
                        if (isThisAttemptBackup) File.Delete(createdBackup);
                        else Log.Warn($"跳过清理非本次新建的恢复备份：{createdBackup}");
                    }
                }
                catch (Exception cleanupEx) { Log.Warn("清理恢复失败时新增的当前状态备份失败：" + cleanupEx.Message); }
                throw;
            }
            // 恢复真正落盘成功后才轮转至配额，并保留本次新建的当前状态备份供回退。
            if (createdBackup is not null) PruneBackups(gameId);
            restored.BaselineRevision = restored.Revision;
            restored.BaselineHash = restoredHash;
            restored.WriteOwnerId = Guid.NewGuid().ToString("N");
            ClearProjectLeases(gameId);
            var backupNotice = createdBackup is not null ? "覆盖前的版本也备份了" : "当前项目原先不存在，无需备份";
            return (true, $"已恢复到 {Path.GetFileName(pick.path)}（{backupNotice}）", restored);
        }
        catch (Exception ex) { return (false, "恢复失败：" + ex.Message, null); }
    }

    public static void Delete(string gameId)
    {
        try
        {
            using var fileGate = ProjectFileGate.Enter(gameId);
            File.Delete(PathFor(gameId));
            ClearProjectLeases(gameId);
        }
        catch { }
    }
}
