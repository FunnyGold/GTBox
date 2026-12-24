using System.Text;
using System.Text.Json;
using GTBox.Core.Assets;

namespace GTBox.Core.Storage;

/// <summary>旧缓存/翻译记忆复制到游戏目录的结果（只复制，不删除旧文件）。</summary>
public sealed class StorageMigrationResult
{
    public int CacheFilesCopied { get; internal set; }
    public int TmEntriesCopied { get; internal set; }
    public int TmEntriesSkipped { get; internal set; }
    public List<string> Messages { get; } = new();
    public string? Error { get; internal set; }
    public bool Ok => Error is null;
}

/// <summary>
/// R106 Phase2B：缓存、翻译记忆（TM）与回写备份的存储位置策略。
/// 三种模式：game（默认，随游戏根下 .gtbox）/ appdata（旧 GTBox 数据目录）/ off（不读写磁盘）。
/// 活动游戏上下文由 UI/Lead 在选中游戏切换时调用 <see cref="SetActiveGame"/>；
/// 未设置活动游戏或根目录不可写时回退旧 AppData 路径并记录 Warn（旧测试 fake id 继续沿用旧路径）。
/// 本类只负责解析路径，不自动迁移旧数据；迁移必须显式调用 <see cref="MigrateLegacyStorageForGame"/>。
/// </summary>
public static class GameStorage
{
    public const string ModeGame = "game";
    public const string ModeAppData = "appdata";
    public const string ModeOff = "off";
    public const string GameDataDirName = ".gtbox";
    public const string CacheDirName = "cache";
    public const string TmDirName = "tm";
    public const string PatchBackupsDirName = "patch-backups";
    public const string ProjectBackupsDirName = "project-backups";

    private static readonly object Gate = new();
    private static string _cacheMode = ModeGame;
    private static string _tmMode = ModeGame;
    private static string _backupMode = ModeGame;
    private static string? _activeGameId;
    private static string? _activeRootDir;
    private static string? _lastFallbackNotice;

    private readonly record struct StorageConfig(
        string CacheMode, string TmMode, string BackupMode, string? ActiveGameId, string? ActiveRootDir);

    private static StorageConfig Snapshot()
    {
        lock (Gate)
            return new StorageConfig(_cacheMode, _tmMode, _backupMode, _activeGameId, _activeRootDir);
    }

    /// <summary>规范化存储模式：仅接受 game / appdata / off（忽略大小写与首尾空白）；非法值回退 fallback。</summary>
    public static string NormalizeMode(string? mode, string fallback = ModeGame)
    {
        var m = (mode ?? "").Trim().ToLowerInvariant();
        return m is ModeGame or ModeAppData or ModeOff ? m : NormalizeFallback(fallback);
    }

    private static string NormalizeFallback(string? fallback)
    {
        var f = (fallback ?? "").Trim().ToLowerInvariant();
        return f is ModeAppData or ModeOff ? f : ModeGame;
    }

    public static string CacheStorageMode { get { lock (Gate) return _cacheMode; } }
    public static string TmStorageMode { get { lock (Gate) return _tmMode; } }
    public static string BackupStorageMode { get { lock (Gate) return _backupMode; } }

    /// <summary>当前活动游戏上下文（未设置时两项均为 null）。</summary>
    public static (string? GameId, string? RootDir) ActiveGame
    {
        get { lock (Gate) return (_activeGameId, _activeRootDir); }
    }

    /// <summary>同步设置里的三种存储模式。SettingsStore.Load/Save 会自动调用；UI 也可在保存后调用。</summary>
    public static void ApplySettings(AppSettings? settings)
    {
        var cache = NormalizeMode(settings?.CacheStorageMode);
        var tm = NormalizeMode(settings?.TmStorageMode);
        var backup = NormalizeMode(settings?.BackupStorageMode);
        lock (Gate)
        {
            _cacheMode = cache;
            _tmMode = tm;
            _backupMode = backup;
        }
    }

    /// <summary>
    /// 设置当前活动游戏；gameId 或 rootDir 为空/非法时清空上下文（之后按旧 AppData 回退）。
    /// 只影响后续解析；已有 TranslationCache 实例发现路径变化会切到新路径内存，不把旧游戏缓存写入新游戏。
    /// </summary>
    public static void SetActiveGame(string? gameId, string? rootDir)
    {
        if (string.IsNullOrWhiteSpace(gameId) || string.IsNullOrWhiteSpace(rootDir))
        {
            ClearActiveGameCore();
            return;
        }
        var gid = gameId.Trim();
        if (!IsSafeSegment(gid))
        {
            Log.Warn($"忽略非法的活动游戏 Id（含路径分隔符或非法字符）：{gid}");
            ClearActiveGameCore();
            return;
        }
        string full;
        try { full = Path.GetFullPath(rootDir.Trim()); }
        catch (Exception ex)
        {
            Log.Warn($"忽略非法的游戏根目录（{rootDir}）：{ex.Message}");
            ClearActiveGameCore();
            return;
        }
        if (!Directory.Exists(full))
        {
            Log.Warn($"活动游戏根目录不存在，暂不启用游戏存储：{full}");
            ClearActiveGameCore();
            return;
        }
        lock (Gate)
        {
            _activeGameId = gid;
            _activeRootDir = full;
        }
    }

    public static void ClearActiveGame() => ClearActiveGameCore();

    private static void ClearActiveGameCore()
    {
        lock (Gate)
        {
            _activeGameId = null;
            _activeRootDir = null;
        }
    }

    /// <summary>是否单个安全目录段（非空、非 . / ..、不含分隔符/冒号及非法文件名字符）。</summary>
    private static bool IsSafeSegment(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return false;
        if (!string.Equals(s, s.Trim(), StringComparison.Ordinal)) return false;
        if (s is "." or "..") return false;
        if (s.Contains("..", StringComparison.Ordinal)) return false;
        if (s.IndexOfAny(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }) >= 0) return false;
        try { return s.IndexOfAny(Path.GetInvalidFileNameChars()) < 0; } catch { return false; }
    }

    /// <summary>在目录里创建并立即删除一个唯一探针文件；失败返回 false 与原因。</summary>
    private static bool TryProbeWritable(string dir, out string why)
    {
        why = "";
        try
        {
            Directory.CreateDirectory(dir);
            var probe = Path.Combine(dir, ".write-probe-" + Environment.ProcessId + "-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                using (var fs = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    fs.WriteByte(0);
            }
            finally { try { if (File.Exists(probe)) File.Delete(probe); } catch { } }
            return true;
        }
        catch (Exception ex)
        {
            why = ex.GetType().Name + "：" + ex.Message;
            return false;
        }
    }

    /// <summary>
    /// 解析游戏根并验证 .gtbox 可写。显式 rootDir 优先；否则仅当提供的是当前活动游戏的 gameId（或未提供 gameId）时使用活动根。
    /// </summary>
    private static bool TryResolveGameRoot(
        string? gameId, string? rootDir, bool requireGameId,
        out string fullRoot, out string gid, out string reason)
    {
        var cfg = Snapshot();
        fullRoot = "";
        gid = string.IsNullOrWhiteSpace(gameId) ? (cfg.ActiveGameId ?? "") : gameId.Trim();
        reason = "";

        if (requireGameId && gid.Length == 0)
        {
            reason = "未设置活动游戏（gameId 为空）";
            return false;
        }
        if (requireGameId && !IsSafeSegment(gid))
        {
            reason = "gameId 不是安全的目录名";
            return false;
        }

        string? candidate = string.IsNullOrWhiteSpace(rootDir) ? null : rootDir.Trim();
        if (candidate is null && cfg.ActiveRootDir is not null &&
            (string.IsNullOrWhiteSpace(gameId) || string.Equals(gid, cfg.ActiveGameId, StringComparison.OrdinalIgnoreCase)))
            candidate = cfg.ActiveRootDir;
        if (string.IsNullOrWhiteSpace(candidate))
        {
            reason = "没有活动游戏或游戏根目录为空";
            return false;
        }

        try { fullRoot = Path.GetFullPath(candidate); }
        catch (Exception ex)
        {
            reason = "游戏根目录路径非法：" + ex.Message;
            return false;
        }
        if (!Directory.Exists(fullRoot))
        {
            reason = "游戏根目录不存在：" + fullRoot;
            return false;
        }
        var gameDataDir = Path.Combine(fullRoot, GameDataDirName);
        if (!TryProbeWritable(gameDataDir, out var why))
        {
            reason = $"游戏目录不可写（{gameDataDir}：{why}）";
            return false;
        }
        return true;
    }

    private static void LogFallbackOnce(string key, string message)
    {
        bool write;
        lock (Gate)
        {
            write = !string.Equals(_lastFallbackNotice, key, StringComparison.Ordinal);
            if (write) _lastFallbackNotice = key;
        }
        if (write) Log.Warn(message);
    }

    /// <summary>
    /// 翻译缓存路径。off 返回 null（不落盘）；appdata 返回旧 AppPaths.CacheFile；
    /// game 返回 &lt;GameRoot&gt;\.gtbox\cache\translation-cache.json，无法使用游戏根时回退旧路径并记录 Warn。
    /// </summary>
    public static string? ResolveCacheFile(string? gameId = null, string? rootDir = null)
    {
        var cfg = Snapshot();
        if (cfg.CacheMode == ModeOff) return null;
        if (cfg.CacheMode == ModeAppData) return AppPaths.CacheFile;
        if (TryResolveGameRoot(gameId, rootDir, requireGameId: false, out var root, out _, out var why))
            return Path.Combine(root, GameDataDirName, CacheDirName, "translation-cache.json");
        LogFallbackOnce("cache:" + why, $"翻译缓存无法使用游戏目录（{why}），已回退旧数据目录：{AppPaths.CacheFile}");
        return AppPaths.CacheFile;
    }

    /// <summary>
    /// 翻译记忆库路径。off 返回 null（TM 关闭）；appdata 返回旧 AppPaths.DataDir\translation-memory.json；
    /// game 返回 &lt;GameRoot&gt;\.gtbox\tm\translation-memory.json，失败回退旧路径并记录 Warn。
    /// </summary>
    public static string? ResolveMemoryFile(string? gameId = null, string? rootDir = null)
    {
        var cfg = Snapshot();
        if (cfg.TmMode == ModeOff) return null;
        if (cfg.TmMode == ModeAppData) return Path.Combine(AppPaths.DataDir, TranslationMemoryStore.FileName);
        if (TryResolveGameRoot(gameId, rootDir, requireGameId: false, out var root, out _, out var why))
            return Path.Combine(root, GameDataDirName, TmDirName, TranslationMemoryStore.FileName);
        var legacy = Path.Combine(AppPaths.DataDir, TranslationMemoryStore.FileName);
        LogFallbackOnce("tm:" + why, $"翻译记忆无法使用游戏目录（{why}），已回退旧数据目录：{legacy}");
        return legacy;
    }

    /// <summary>
    /// 回写备份根。off 返回 null；appdata 返回旧 AppPaths.BackupsDir；
    /// game 返回 &lt;GameRoot&gt;\.gtbox\patch-backups，无法使用游戏根时回退旧备份根并记录 Warn。
    /// </summary>
    public static string? ResolvePatchBackupsRoot(string? gameId = null, string? rootDir = null)
    {
        var cfg = Snapshot();
        if (cfg.BackupMode == ModeOff) return null;
        if (cfg.BackupMode == ModeAppData) return AppPaths.BackupsDir;
        if (TryResolveGameRoot(gameId, rootDir, requireGameId: true, out var root, out _, out var why))
            return Path.Combine(root, GameDataDirName, PatchBackupsDirName);
        LogFallbackOnce("backup:" + why, $"回写备份无法使用游戏目录（{why}），已回退旧备份目录：{AppPaths.BackupsDir}");
        return AppPaths.BackupsDir;
    }

    /// <summary>
    /// 某游戏的回写备份目录。off 返回 null；否则为备份根下的 &lt;gameId&gt; 子目录（与 .backup.lock 同根）。
    /// </summary>
    public static string? ResolveGameBackupsDir(string gameId, string? rootDir = null)
    {
        if (string.IsNullOrWhiteSpace(gameId)) return null;
        var root = ResolvePatchBackupsRoot(gameId, rootDir);
        if (root is null) return null;
        return Path.Combine(root, gameId.Trim());
    }

    /// <summary>回写备份总开关是否为 off（off 时不创建历史备份，也不读写旧备份）。</summary>
    public static bool IsPatchBackupDisabled
    {
        get { lock (Gate) return _backupMode == ModeOff; }
    }

    /// <summary>Round106：项目历史备份目录（.backups）。off→null；appdata→旧 ProjectsDir\.backups\gameId；game→&lt;root&gt;\.gtbox\project-backups\gameId（无法使用游戏根回退旧目录）。</summary>
    public static string? ResolveProjectBackupsDir(string gameId, string? rootDir = null)
    {
        if (string.IsNullOrWhiteSpace(gameId)) return null;
        var legacy = Path.Combine(AppPaths.ProjectsDir, ".backups", gameId.Trim());
        var cfg = Snapshot();
        if (cfg.BackupMode == ModeOff) return null;
        if (cfg.BackupMode == ModeAppData) return legacy;
        if (TryResolveGameRoot(gameId, rootDir, requireGameId: true, out var root, out _, out var why))
            return Path.Combine(root, GameDataDirName, ProjectBackupsDirName, gameId.Trim());
        LogFallbackOnce("project-backup:" + why, $"项目历史备份无法使用游戏目录（{why}），已回退旧项目备份目录：{legacy}");
        return legacy;
    }

    /// <summary>Round106：目录级原子复制（同父级 .tmp-guid 完成+校验文件数/大小后 Directory.Move；目标已存在只校验不覆盖；保留旧源；失败清理临时目录）。</summary>
    public static bool TryCopyDirectoryAtomic(string sourceDir, string destDir, out string error)
    {
        error = "";
        string? tmp = null;
        try
        {
            if (!Directory.Exists(sourceDir)) { error = "源目录不存在"; return false; }
            if (Directory.Exists(destDir))
            {
                var sFiles = Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories);
                var dFiles = Directory.GetFiles(destDir, "*", SearchOption.AllDirectories);
                if (sFiles.Length != dFiles.Length) { error = "目标目录已存在但文件数不一致，跳过不覆盖"; return false; }
                foreach (var sf in sFiles)
                {
                    var rel = Path.GetRelativePath(sourceDir, sf);
                    var df = Path.Combine(destDir, rel);
                    if (!File.Exists(df) || new FileInfo(df).Length != new FileInfo(sf).Length) { error = "目标目录已存在但关键文件大小不一致，跳过不覆盖：" + rel; return false; }
                }
                return true;
            }
            var parent = Path.GetDirectoryName(Path.GetFullPath(destDir));
            if (string.IsNullOrWhiteSpace(parent)) { error = "目标父目录无效"; return false; }
            Directory.CreateDirectory(parent);
            tmp = Path.Combine(parent, "." + Path.GetFileName(destDir) + ".tmp-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(tmp);
            var sourceFiles = Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories);
            long total = 0;
            foreach (var sf in sourceFiles)
            {
                var rel = Path.GetRelativePath(sourceDir, sf);
                var df = Path.Combine(tmp, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(df)!);
                File.Copy(sf, df, false);
                if (new FileInfo(df).Length != new FileInfo(sf).Length) throw new IOException("复制后大小不一致：" + rel);
                total += new FileInfo(sf).Length;
            }
            var copied = Directory.GetFiles(tmp, "*", SearchOption.AllDirectories);
            if (copied.Length != sourceFiles.Length) throw new IOException("复制后文件数不一致");
            Directory.Move(tmp, destDir);
            tmp = null;
            return true;
        }
        catch (Exception ex) { error = ex.Message; return false; }
        finally { if (tmp is not null) { try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { } } }
    }

    private sealed class LegacyTmFileDto
    {
        public int Version { get; set; } = TranslationMemoryStore.StoreVersion;
        public bool Enabled { get; set; } = true;
        public long UpdatedAt { get; set; }
        public List<TranslationMemoryEntry>? Entries { get; set; }
    }

    private static readonly JsonSerializerOptions MigrationJsonOptions = new()
    {
        WriteIndented = false,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    /// <summary>仅当目标不存在时复制到唯一临时文件再原子改名；永不覆盖已有目标。</summary>
    private static bool TryCopyAsNewFile(string source, string destination, out string? problem)
    {
        problem = null;
        string? tmp = null;
        try
        {
            if (File.Exists(destination) || Directory.Exists(destination))
            {
                problem = "目标已存在，跳过（不覆盖）";
                return false;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            tmp = destination + ".migrate-" + Guid.NewGuid().ToString("N")[..8];
            File.Copy(source, tmp, false);
            try { File.Move(tmp, destination, false); }
            catch (IOException) when (File.Exists(destination) || Directory.Exists(destination))
            {
                problem = "目标已存在，跳过（不覆盖）";
                return false;
            }
            tmp = null;
            return true;
        }
        catch (Exception ex)
        {
            problem = ex.GetType().Name + "：" + ex.Message;
            return false;
        }
        finally
        {
            if (tmp is not null) { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }
    }

    /// <summary>仅当目标不存在时把文本原子写入新文件；不覆盖已有目标。</summary>
    private static bool TryWriteAsNewFile(string destination, string text, out string? problem)
    {
        problem = null;
        string? tmp = null;
        try
        {
            if (File.Exists(destination) || Directory.Exists(destination))
            {
                problem = "目标已存在，跳过（不覆盖）";
                return false;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            tmp = destination + ".migrate-" + Guid.NewGuid().ToString("N")[..8];
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            try { File.Move(tmp, destination, false); }
            catch (IOException) when (File.Exists(destination) || Directory.Exists(destination))
            {
                problem = "目标已存在，跳过（不覆盖）";
                return false;
            }
            tmp = null;
            return true;
        }
        catch (Exception ex)
        {
            problem = ex.GetType().Name + "：" + ex.Message;
            return false;
        }
        finally
        {
            if (tmp is not null) { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }
    }

    /// <summary>
    /// 显式迁移旧数据（绝不自动调用，绝不删除/改写旧文件）：
    /// 1) 旧缓存 translation-cache.json（及 .gen 代次旁路）在目标不存在时原样复制到 &lt;root&gt;\.gtbox\cache\。
    ///    旧缓存键是 SHA1(provider/src/dst/variant/text) 的哈希，不含 gameId，无法判定归属；因此整份安全复制，
    ///    旧文件保留，后续由用户确认清理。
    /// 2) 旧 TM 仅复制 GameId 为空（全局）或等于本 gameId 的条目到 &lt;root&gt;\.gtbox\tm\translation-memory.json。
    ///    全局条目本就对所有游戏生效，复制进每个显式迁移的游戏库可保留其全局语义；其它游戏的条目跳过，
    ///    避免把别的游戏记忆带进来（但旧 TM 文件本身不删，仍可被其它游戏迁移）。目标已存在时整份跳过，不合并。
    /// 3) 旧回写备份不自动迁移（体积大且备份可能跨位置引用）；需要时用户手动移动，旧备份保持原样可用。
    /// 无旧缓存/TM 时不创建任何目录或文件。错误只记录在返回结果与日志，不抛出。
    /// </summary>
    public static StorageMigrationResult MigrateLegacyStorageForGame(string? gameId, string? rootDir = null)
    {
        var result = new StorageMigrationResult();
        try
        {
            var cfg = Snapshot();
            var gid = string.IsNullOrWhiteSpace(gameId) ? (cfg.ActiveGameId ?? "") : gameId.Trim();
            if (gid.Length == 0 || !IsSafeSegment(gid))
            {
                result.Error = "缺少或非法的 gameId，未迁移";
                return result;
            }
            var cfgRoot = cfg.ActiveRootDir;
            string? candidate = string.IsNullOrWhiteSpace(rootDir) ? null : rootDir.Trim();
            if (candidate is null && cfgRoot is not null &&
                string.Equals(gid, cfg.ActiveGameId, StringComparison.OrdinalIgnoreCase))
                candidate = cfgRoot;
            if (string.IsNullOrWhiteSpace(candidate))
            {
                result.Error = "缺少游戏根目录（未提供 rootDir 且不是当前活动游戏），未迁移";
                return result;
            }
            string fullRoot;
            try { fullRoot = Path.GetFullPath(candidate); }
            catch (Exception ex)
            {
                result.Error = "游戏根目录路径非法：" + ex.Message;
                return result;
            }
            if (!Directory.Exists(fullRoot))
            {
                result.Error = "游戏根目录不存在：" + fullRoot;
                return result;
            }

            var cacheSource = AppPaths.CacheFile;
            var tmSource = Path.Combine(AppPaths.DataDir, TranslationMemoryStore.FileName);

            // 1) 缓存（整份复制；kernel 键不含 gameId）
            if (File.Exists(cacheSource))
            {
                var cacheDest = Path.Combine(fullRoot, GameDataDirName, CacheDirName, "translation-cache.json");
                if (string.Equals(Path.GetFullPath(cacheSource), Path.GetFullPath(cacheDest), StringComparison.OrdinalIgnoreCase))
                {
                    result.Messages.Add("旧缓存与目标为同一文件，无需迁移");
                }
                else if (TryCopyAsNewFile(cacheSource, cacheDest, out var cacheProblem))
                {
                    result.CacheFilesCopied++;
                    result.Messages.Add("已复制旧缓存：" + cacheDest + "（旧文件保留）");
                    var genSource = cacheSource + ".gen";
                    var genDest = cacheDest + ".gen";
                    if (File.Exists(genSource) && !File.Exists(genDest))
                    {
                        if (TryCopyAsNewFile(genSource, genDest, out var genProblem)) result.CacheFilesCopied++;
                        else result.Messages.Add("未复制旧缓存代次：" + genProblem);
                    }
                }
                else
                {
                    result.Messages.Add("未复制旧缓存：" + cacheProblem);
                }
            }

            // 2) TM：只保留本游戏 + 全局条目
            if (File.Exists(tmSource))
            {
                var tmDest = Path.Combine(fullRoot, GameDataDirName, TmDirName, TranslationMemoryStore.FileName);
                if (string.Equals(Path.GetFullPath(tmSource), Path.GetFullPath(tmDest), StringComparison.OrdinalIgnoreCase))
                {
                    result.Messages.Add("旧翻译记忆与目标为同一文件，无需迁移");
                }
                else if (File.Exists(tmDest))
                {
                    result.Messages.Add("目标翻译记忆已存在，跳过（不覆盖、不合并）：" + tmDest);
                }
                else
                {
                    LegacyTmFileDto? old;
                    try { old = JsonSerializer.Deserialize<LegacyTmFileDto>(File.ReadAllText(tmSource, Encoding.UTF8), MigrationJsonOptions); }
                    catch (Exception ex)
                    {
                        result.Messages.Add("旧翻译记忆无法解析，跳过：" + ex.Message);
                        old = null;
                    }
                    if (old is not null)
                    {
                        if (old.Version != TranslationMemoryStore.StoreVersion)
                        {
                            result.Messages.Add($"旧翻译记忆版本 {old.Version} 不受支持，跳过");
                        }
                        else
                        {
                            var kept = new List<TranslationMemoryEntry>();
                            int skipped = 0;
                            foreach (var e in old.Entries ?? new List<TranslationMemoryEntry>())
                            {
                                if (e is null) { skipped++; continue; }
                                var entryGame = (e.GameId ?? "").Trim();
                                if (entryGame.Length == 0 || entryGame.Equals(gid, StringComparison.OrdinalIgnoreCase))
                                    kept.Add(e);
                                else
                                    skipped++;
                            }
                            result.TmEntriesSkipped += skipped;
                            if (kept.Count == 0)
                            {
                                result.Messages.Add("旧翻译记忆没有本游戏或全局条目，未创建目标文件");
                            }
                            else
                            {
                                var dto = new LegacyTmFileDto
                                {
                                    Version = TranslationMemoryStore.StoreVersion,
                                    Enabled = old.Enabled,
                                    UpdatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds(),
                                    Entries = kept.OrderBy(TranslationMemoryStore.KeyOf, StringComparer.Ordinal).ToList()
                                };
                                var json = JsonSerializer.Serialize(dto, MigrationJsonOptions);
                                if (TryWriteAsNewFile(tmDest, json, out var tmProblem))
                                {
                                    result.TmEntriesCopied = kept.Count;
                                    result.Messages.Add($"已复制翻译记忆 {kept.Count} 条（跳过其它游戏 {skipped} 条；旧文件保留）：{tmDest}");
                                }
                                else
                                {
                                    result.Messages.Add("未复制翻译记忆：" + tmProblem);
                                }
                            }
                        }
                    }
                }
            }
            // 3) Round106：项目历史备份 + 回写备份目录级原子复制到游戏根 .gtbox（仅game模式；旧源保留；已存在目标校验一致则跳过；失败不标记成功）。
            if (Snapshot().BackupMode == ModeGame)
            {
                var oldProj = Path.Combine(AppPaths.ProjectsDir, ".backups", gid);
                var newProj = Path.Combine(fullRoot, GameDataDirName, ProjectBackupsDirName, gid);
                if (Directory.Exists(oldProj))
                {
                    if (TryCopyDirectoryAtomic(oldProj, newProj, out var pErr)) result.Messages.Add("已迁移项目历史备份：" + newProj + "（旧源保留）");
                    else { result.Messages.Add("未迁移项目历史备份：" + pErr); Log.Warn("迁移项目历史备份失败（旧源保留）：" + pErr); }
                }
                var oldPatch = Path.Combine(AppPaths.BackupsDir, gid);
                var newPatch = Path.Combine(fullRoot, GameDataDirName, PatchBackupsDirName, gid);
                if (Directory.Exists(oldPatch))
                {
                    if (TryCopyDirectoryAtomic(oldPatch, newPatch, out var bErr)) result.Messages.Add("已迁移回写备份：" + newPatch + "（旧源保留）");
                    else { result.Messages.Add("未迁移回写备份：" + bErr); Log.Warn("迁移回写备份失败（旧源保留）：" + bErr); }
                }
            }
            return result;
        }
        catch (Exception ex)
        {
            result.Error = "迁移旧数据失败：" + ex.Message;
            Log.Warn(result.Error);
            return result;
        }
    }
}
