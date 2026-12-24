using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GTBox.Core.Translation;
using GTBox.Core.Storage;

namespace GTBox.Core.Assets;

/// <summary>
/// 一条本地翻译记忆（TM）条目。它只保存人工/已译的项目句子或导入的资产包句子，绝不来自机翻缓存。
/// Original/Translated 原样保存（含控制码），匹配时精确比较。
/// </summary>
public sealed class TranslationMemoryEntry
{
    public string Original { get; set; } = "";
    public string Translated { get; set; } = "";
    public string SourceLang { get; set; } = "";
    public string TargetLang { get; set; } = "";
    /// <summary>空 = 全局；否则只对该游戏 Id 生效（本地内部 Id，不写入资产包）。</summary>
    public string GameId { get; set; } = "";
    public string GameTitle { get; set; } = "";
    public string Engine { get; set; } = "";
    public long CreatedAt { get; set; }
}

public sealed class TranslationMemoryMergeResult
{
    public int Added { get; set; }
    public int Updated { get; set; }
    public int Unchanged { get; set; }
    public int SkippedOlder { get; set; }
    public int InvalidSkipped { get; set; }
    public int TotalChanged => Added + Updated;
}

/// <summary>
/// 独立的人工翻译记忆库（data/translation-memory.json）。
/// 与机翻缓存 TranslationCache（translation-cache.json）完全分离：不读取、不写入、不清空机翻缓存。
/// 线程安全；同一路径的读写用进程内锁 + 原子替换；每次查询前按文件时间戳/长度观察外部修改。
/// </summary>
public sealed class TranslationMemoryStore
{
    public const int StoreVersion = 1;
    public const string FileName = "translation-memory.json";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = false,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    private sealed class TmFileDto
    {
        public int Version { get; set; } = StoreVersion;
        public bool Enabled { get; set; } = true;
        public long UpdatedAt { get; set; }
        public List<TranslationMemoryEntry> Entries { get; set; } = new();
    }

    /// <summary>进程级共享库：文件固定在当前 AppPaths.DataDir 下的 translation-memory.json（测试/运行时均由 AppPaths.Initialize 隔离）。</summary>
    public static TranslationMemoryStore Shared { get; } = new(null);

    private readonly string? _explicitPath;
    private readonly object _gate = new();
    private Dictionary<string, TranslationMemoryEntry> _map = new(StringComparer.Ordinal);
    private string? _loadedPath;
    private bool _loadedOnce;
    private bool _lastExists;
    private long _stampTicks = long.MinValue;
    private long _stampLength = -1;
    private bool _enabled = true;
    private long _hitCount;
    // 非空表示最近一次读取因瞬时 IO/权限错误失败：保留上次成功载入的内存表，拒绝写入以免用空表/旧表覆盖原库。
    private string? _lastReadFailure;
    // R106：存储模式为 off 时不读写磁盘，查询恒不命中、写入安全空操作（不崩）。
    private bool _storageOff;

    /// <summary>显式路径的独立库（测试/多数据目录用）。</summary>
    public TranslationMemoryStore(string? explicitPath = null) { _explicitPath = string.IsNullOrWhiteSpace(explicitPath) ? null : Path.GetFullPath(explicitPath); }

    /// <summary>
    /// 显式路径固定不变；Shared 动态按 GameStorage 当前活动游戏解析（game→.gtbox\tm\，appdata→旧数据目录），
    /// off 时为空串（不读写磁盘、查询关闭）。切换游戏/模式后 EnsureFreshLocked 发现路径变化自动重载新路径，
    /// 旧路径内存不写入新路径；累计 HitCount 为进程内统计不重置。
    /// </summary>
    public string FilePath => _explicitPath ?? GameStorage.ResolveMemoryFile() ?? string.Empty;

    /// <summary>累计命中次数（仅真实查找命中时递增，进程内统计，不落盘）。</summary>
    public long HitCount => Interlocked.Read(ref _hitCount);

    /// <summary>TM 总开关，默认开启；关闭后 TryLookup 恒为 false（翻译服务照常走 provider）。开关状态持久化到库文件。</summary>
    public bool Enabled
    {
        get { lock (_gate) { EnsureFreshLocked(); return !_storageOff && _enabled; } }
        set
        {
            lock (_gate)
            {
                EnsureWritableLocked();
                if (_storageOff) return; // off：TM 已关闭，不写盘且不崩
                if (_enabled == value) return;
                _enabled = value;
                try { PersistLocked(_map); }
                catch { _enabled = !value; throw; }
            }
        }
    }

    /// <summary>当前库内条目数（只统计有效条目）。</summary>
    public int Count
    {
        get { lock (_gate) { EnsureFreshLocked(); return _storageOff ? 0 : _map.Count; } }
    }

    /// <summary>库的最近一次落盘时间（毫秒）——便于自测/诊断。</summary>
    public long LastSavedAt { get; private set; }

    public static TranslationMemoryStore ForDataDir(string dataDir) => new(Path.Combine(Path.GetFullPath(dataDir), FileName));

    // ───────────── 键与规范化 ─────────────

    private static string Lang(string? s) => (s ?? "").Trim().ToLowerInvariant();

    private static string KeyOf(string sourceLang, string targetLang, string gameId, string original)
        => $"{Lang(sourceLang)}|{Lang(targetLang)}|{(gameId ?? "").Trim().ToLowerInvariant()}|{original}";

    public static string KeyOf(TranslationMemoryEntry e)
        => KeyOf(e.SourceLang, e.TargetLang, e.GameId, e.Original ?? "");

    private static TranslationMemoryEntry Clone(TranslationMemoryEntry e) => new()
    {
        Original = e.Original ?? "",
        Translated = e.Translated ?? "",
        SourceLang = (e.SourceLang ?? "").Trim(),
        TargetLang = (e.TargetLang ?? "").Trim(),
        GameId = (e.GameId ?? "").Trim(),
        GameTitle = e.GameTitle ?? "",
        Engine = e.Engine ?? "",
        CreatedAt = e.CreatedAt
    };

    private static bool IsUsable(TranslationMemoryEntry e)
        => !string.IsNullOrWhiteSpace(e.Original) && !string.IsNullOrWhiteSpace(e.Translated)
           && !string.IsNullOrWhiteSpace(e.SourceLang) && !string.IsNullOrWhiteSpace(e.TargetLang);

    private static readonly HashSet<string> ValidLangs = new(StringComparer.OrdinalIgnoreCase)
        { "ja", "zh-CN", "zh-TW", "en", "ko", "de", "fr", "es", "ru", "pt", "it", "th", "vi", "id", "ar", "nl", "pl", "tr", "uk" };
    // 语言代码仅做长度/字符白名单校验（允许未来新语言），不限定上述集合。
    private static bool LooksLikeLanguageTag(string? s)
    {
        var t = (s ?? "").Trim();
        if (t.Length is < 2 or > 16) return false;
        foreach (var c in t)
            if (!(char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_')) return false;
        return true;
    }

    // ───────────── 载入/刷新 ─────────────

    private static (bool exists, long ticks, long length) Stamp(string path)
    {
        try
        {
            var fi = new FileInfo(path);
            return fi.Exists ? (true, fi.LastWriteTimeUtc.Ticks, fi.Length) : (false, 0, -1);
        }
        catch { return (false, 0, -1); }
    }

    /// <summary>读取文件状态；返回 false 表示连 FileInfo 都失败（瞬时 IO/权限），与“文件不存在”严格区分。</summary>
    private static bool TryReadStamp(string path, out bool exists, out long ticks, out long length)
    {
        exists = false; ticks = 0; length = -1;
        try
        {
            var fi = new FileInfo(path);
            if (fi.Exists) { exists = true; ticks = fi.LastWriteTimeUtc.Ticks; length = fi.Length; }
            return true;
        }
        catch { return false; }
    }

    private void CommitStamp(string path, bool exists, long ticks, long length)
    {
        _loadedOnce = true;
        _loadedPath = path;
        _lastExists = exists;
        _stampTicks = ticks;
        _stampLength = length;
    }

    /// <summary>写路径专用：先确保读到最新库；若读取暂时失败则抛异常，绝不用空表/旧表覆盖磁盘。</summary>
    private void EnsureWritableLocked()
    {
        EnsureFreshLocked();
        if (_lastReadFailure is not null)
            throw new IOException("翻译记忆库暂时无法读取，已拒绝写入以免覆盖原库：" + _lastReadFailure);
    }

    /// <summary>调用方必须持有 _gate。只有文件实际变化（路径/存在性/时间戳/长度）才重读。</summary>
    private void EnsureFreshLocked()
    {
        var path = FilePath;
        if (path.Length == 0)
        {
            // off：不探测/不读文件，关闭查询；内存条目不再作为命中（切回有路径的库时会按路径变化重载）。
            _storageOff = true;
            _lastReadFailure = null;
            _map = new Dictionary<string, TranslationMemoryEntry>(StringComparer.Ordinal);
            _loadedOnce = true;
            _loadedPath = "";
            return;
        }
        _storageOff = false;
        if (!TryReadStamp(path, out var exists, out var ticks, out var length))
        {
            _lastReadFailure = "无法读取翻译记忆库文件状态";
            Log.Warn("读取翻译记忆库状态失败（保留内存现有内容，下次重试，本次拒绝写入覆盖）：" + path);
            return;
        }
        if (_loadedOnce && _loadedPath == path && _lastExists == exists && _stampTicks == ticks && _stampLength == length) return;

        if (!exists)
        {
            _map = new Dictionary<string, TranslationMemoryEntry>(StringComparer.Ordinal);
            _enabled = true;
            _lastReadFailure = null;
            CommitStamp(path, exists, ticks, length);
            return;
        }
        try
        {
            var text = File.ReadAllText(path, Encoding.UTF8);
            var dto = JsonSerializer.Deserialize<TmFileDto>(text, JsonOpts)
                      ?? throw new InvalidDataException("翻译记忆库顶层为空");
            if (dto.Version != StoreVersion)
                throw new InvalidDataException($"不支持的翻译记忆库版本：{dto.Version}");
            var map = new Dictionary<string, TranslationMemoryEntry>(StringComparer.Ordinal);
            foreach (var raw in dto.Entries ?? new List<TranslationMemoryEntry>())
            {
                if (raw is null) continue;
                var e = Clone(raw);
                if (!IsUsable(e) || !LooksLikeLanguageTag(e.SourceLang) || !LooksLikeLanguageTag(e.TargetLang)) continue;
                var key = KeyOf(e);
                // 同键重复：保留 createdAt 较新的；相同时间保留后出现的（与 Merge 的“新者胜”一致）。
                if (!map.TryGetValue(key, out var cur) || e.CreatedAt >= cur.CreatedAt) map[key] = e;
            }
            _map = map;
            _enabled = dto.Enabled;
            _lastReadFailure = null;
            CommitStamp(path, exists, ticks, length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            // 瞬时 IO/权限错误：绝不把内存清空成空库，也不提交新文件戳（下次调用继续重试）；写操作会被 EnsureWritableLocked 拒绝。
            _lastReadFailure = ex.Message;
            Log.Warn("读取翻译记忆库失败（保留内存现有内容，下次重试；本次拒绝写入覆盖）：" + ex.Message);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            // 库损坏：按空库处理，不覆盖磁盘（留给用户/下次导入修复），绝不让翻译流程崩溃。
            Log.Warn("读取翻译记忆库失败（按空库处理，不修改磁盘）：" + ex.Message);
            _map = new Dictionary<string, TranslationMemoryEntry>(StringComparer.Ordinal);
            _enabled = true;
            _lastReadFailure = null;
            CommitStamp(path, exists, ticks, length);
        }
    }

    // ───────────── 查询 ─────────────

    /// <summary>
    /// 翻译流程查询入口：按项目（GameId）+ 源/目标语言对 + 原文精确匹配。
    /// 先查本项目条目，再查全局条目；空原文/空译文/关闭开关时恒不命中。
    /// 原文不做 trim/大小写折叠/控制码改写——必须逐字符相同；控制码原样保留在 Original/Translated 中。
    /// </summary>
    public bool TryLookup(string? gameId, string? sourceLang, string? targetLang, string? original, out TranslationMemoryEntry hit)
    {
        hit = null!;
        if (string.IsNullOrEmpty(original)) return false;
        lock (_gate)
        {
            EnsureFreshLocked();
            if (_storageOff || !_enabled) return false;
            var gid = (gameId ?? "").Trim();
            TranslationMemoryEntry? found = null;
            if (gid.Length > 0)
                _map.TryGetValue(KeyOf(sourceLang ?? "", targetLang ?? "", gid, original), out found);
            if (found is null)
                _map.TryGetValue(KeyOf(sourceLang ?? "", targetLang ?? "", "", original), out found);
            if (found is null || !IsUsable(found)) return false;
            // 双保险：仅接受同一语言对、同一作用域且原文逐字符相同的条目。
            if (!string.Equals(found.Original, original, StringComparison.Ordinal)) return false;
            if (!string.Equals(Lang(found.SourceLang), Lang(sourceLang), StringComparison.Ordinal)) return false;
            if (!string.Equals(Lang(found.TargetLang), Lang(targetLang), StringComparison.Ordinal)) return false;
            if (found.GameId.Length > 0 && !string.Equals(found.GameId, gid, StringComparison.OrdinalIgnoreCase)) return false;
            Interlocked.Increment(ref _hitCount);
            hit = Clone(found);
            return true;
        }
    }

    public TranslationMemoryEntry? Find(string? gameId, string? sourceLang, string? targetLang, string? original)
        => TryLookup(gameId, sourceLang, targetLang, original, out var hit) ? hit : null;

    /// <summary>按原文列出命中的候选（本项目和全局，供冲突排查/管理界面）。不增加命中统计。</summary>
    public List<TranslationMemoryEntry> FindAll(string? gameId, string? sourceLang, string? targetLang, string? original)
    {
        var list = new List<TranslationMemoryEntry>();
        if (string.IsNullOrEmpty(original)) return list;
        lock (_gate)
        {
            EnsureFreshLocked();
            if (_storageOff) return list;
            var gid = (gameId ?? "").Trim();
            if (gid.Length > 0 && _map.TryGetValue(KeyOf(sourceLang ?? "", targetLang ?? "", gid, original), out var own) && IsUsable(own))
                list.Add(Clone(own));
            if (_map.TryGetValue(KeyOf(sourceLang ?? "", targetLang ?? "", "", original), out var glob) && IsUsable(glob))
                list.Add(Clone(glob));
        }
        return list;
    }

    // ───────────── 写入 ─────────────

    private void PersistLocked(Dictionary<string, TranslationMemoryEntry> map)
    {
        var path = FilePath;
        if (path.Length == 0) return; // off：安全空操作，不读写磁盘
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var now = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        var dto = new TmFileDto
        {
            Version = StoreVersion,
            Enabled = _enabled,
            UpdatedAt = now,
            Entries = map.Values.OrderBy(KeyOf, StringComparer.Ordinal).Select(Clone).ToList()
        };
        var json = JsonSerializer.Serialize(dto, JsonOpts);
        TranslationFileIo.WriteTextAtomic(path, json);
        _map = map;
        LastSavedAt = now;
        var (exists, ticks, length) = Stamp(path);
        CommitStamp(path, exists, ticks, length);
        _lastReadFailure = null;
    }

    /// <summary>当前全部条目的深拷贝快照。</summary>
    public List<TranslationMemoryEntry> Snapshot()
    {
        lock (_gate)
        {
            EnsureFreshLocked();
            return _map.Values.Select(Clone).ToList();
        }
    }

    /// <summary>
    /// 合并导入条目（同键 = 语言对 + 作用域 + 原文）：
    /// 新键 → 新增；同译文 → 不变；不同译文且 createdAt 严格更新 → 替换（最新胜出）；否则跳过（保留较新的本地条目）。
    /// dryRun 只计算统计不改内存/磁盘。落盘失败抛出异常且内存保持不变。
    /// </summary>
    public TranslationMemoryMergeResult Merge(IEnumerable<TranslationMemoryEntry> incoming, bool dryRun = false)
    {
        var stats = new TranslationMemoryMergeResult();
        lock (_gate)
        {
            if (dryRun) EnsureFreshLocked(); else EnsureWritableLocked();
            if (_storageOff) return stats; // off：不修改内存/磁盘，返回零变更，不崩
            var map = new Dictionary<string, TranslationMemoryEntry>(_map, StringComparer.Ordinal);
            foreach (var raw in incoming)
            {
                if (raw is null) { stats.InvalidSkipped++; continue; }
                var e = Clone(raw);
                if (!IsUsable(e) || !LooksLikeLanguageTag(e.SourceLang) || !LooksLikeLanguageTag(e.TargetLang)) { stats.InvalidSkipped++; continue; }
                var key = KeyOf(e);
                if (!map.TryGetValue(key, out var cur))
                {
                    map[key] = e;
                    stats.Added++;
                    continue;
                }
                if (string.Equals(cur.Translated, e.Translated, StringComparison.Ordinal))
                {
                    stats.Unchanged++;
                    continue;
                }
                if (e.CreatedAt > cur.CreatedAt)
                {
                    map[key] = e;
                    stats.Updated++;
                }
                else stats.SkippedOlder++;
            }
            if (!dryRun && stats.TotalChanged > 0) PersistLocked(map);
            return stats;
        }
    }

    /// <summary>用给定条目整体替换库（回滚/修复路径；不用于普通导入，普通导入走 Merge）。</summary>
    public void ReplaceAll(IEnumerable<TranslationMemoryEntry> entries)
    {
        lock (_gate)
        {
            EnsureWritableLocked();
            if (_storageOff) return; // off：不读写磁盘
            var map = new Dictionary<string, TranslationMemoryEntry>(StringComparer.Ordinal);
            foreach (var raw in entries ?? Enumerable.Empty<TranslationMemoryEntry>())
            {
                if (raw is null) continue;
                var e = Clone(raw);
                if (!IsUsable(e)) continue;
                map[KeyOf(e)] = e;
            }
            PersistLocked(map);
        }
    }

    /// <summary>仅清空 TM 条目（保留 Enabled 开关）；不触碰机翻缓存。</summary>
    public void Clear()
    {
        lock (_gate)
        {
            EnsureWritableLocked();
            if (_storageOff) return; // off：不读写磁盘
            PersistLocked(new Dictionary<string, TranslationMemoryEntry>(StringComparer.Ordinal));
        }
    }
}
