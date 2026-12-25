using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.Translation;

/// <summary>术语还原结果：还原后的文本 + 被模型弄丢（或改坏）的术语。</summary>
public sealed class GlossaryRestoreResult
{
    public string Text { get; init; } = "";
    public List<string> LostTerms { get; init; } = new();
}

/// <summary>一条「原文命中术语、译文里却没有术语译文」的记录。</summary>
public sealed class UnfulfilledHit
{
    public Segment Segment { get; init; } = null!;
    public string Source { get; init; } = "";
    public string Expected { get; init; } = "";
    public string Id => Segment.Id;
    public string Preview
    {
        get
        {
            var text = Segment.Translated ?? "";
            return text.Length > 40 ? text[..40] + "…" : text;
        }
    }
}

/// <summary>术语表/翻译缓存共用的原子写与跨进程锁小工具（不改主存档 ProjectStore）。</summary>
internal static class TranslationFileIo
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    public static string LockName(string scope, string path)
        => "Local\\GTBox_" + scope + "_" + Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(path)))[..24];

    private static bool Wait(Mutex mutex)
    {
        try { return mutex.WaitOne(TimeSpan.FromSeconds(10)); }
        catch (AbandonedMutexException) { return true; }   // 上个持有者崩溃：现在本进程持有锁
    }

    /// <summary>进程内/跨进程串行执行；拿不到命名锁时返回 false（调用方保留本地修改，下次重试）。</summary>
    public static bool RunLocked(string scope, string path, Action action)
    {
        using var mutex = new Mutex(false, LockName(scope, path));
        bool held = false;
        try
        {
            held = Wait(mutex);
            if (!held) return false;
            action();
            return true;
        }
        finally { if (held) { try { mutex.ReleaseMutex(); } catch { } } }
    }

    private static bool IsReplaceUnsupported(Exception ex)
    {
        if (ex is NotSupportedException) return true;
        if (ex is not IOException io) return false;
        var code = io.HResult & 0xFFFF;
        return code is 1 or 50 or 87 or 120;   // Windows：替换操作不受支持，才允许回退 Move
    }

    /// <summary>同目录唯一临时文件 + File.Replace 原子替换；失败清 tmp，旧文件保持完整。</summary>
    public static void WriteTextAtomic(string target, string content, bool backupOld = false)
    {
        var tmp = target + "." + Environment.ProcessId + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            File.WriteAllText(tmp, content, Utf8NoBom);
            if (File.Exists(target))
            {
                try
                {
                    File.Replace(tmp, target, backupOld ? target + ".bak" : null, ignoreMetadataErrors: true);
                    return;
                }
                catch (FileNotFoundException) { /* 目标在检查后消失：按不存在走 Move */ }
                catch (DirectoryNotFoundException) { throw; }
                catch (Exception ex) when (IsReplaceUnsupported(ex)) { /* 平台/文件系统不支持替换：回退 Move */ }
                if (backupOld) { try { File.Copy(target, target + ".bak", true); } catch { } }
            }
            if (!File.Exists(target)) File.Move(tmp, target);
            else File.Move(tmp, target, true);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }
}

public sealed class GlossaryStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    public List<GlossaryEntry> Entries { get; private set; } = new();

    // 同一进程内 GUI 线程保存与后台读取串行；跨进程由 glossary.json 路径派生的命名锁串行。
    private readonly object _gate = new();

    /// <summary>
    /// 在术语表进程内互斥锁内执行一段同步事务（同一线程可重入，Save/SaveOrThrow/Load 可嵌套调用）。
    /// 供资产包导入把「读当前表→计算冲突→应用→落盘→失败回滚」包成一个原子区间：
    /// 后台翻译的 ActiveFor/Protect/SnapshotEntries 以及 Save/Load/RefreshIfChanged 都使用同一把 _gate，
    /// 在事务结束前无法取得快照或重读，只能看到事务之前的完整术语表或提交之后的完整术语表。
    /// 调用方不得在锁外直接增删 Entries（既有 UI 的公开绑定列表暂保持原样）。
    /// </summary>
    public T WithGate<T>(Func<T> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        lock (_gate) return action();
    }

    // P1-B：磁盘术语表的最近一次观察值；本机翻译服务用 RefreshIfChanged 在每次请求前检查用户是否改过术语。
    private long _diskStampTicks = long.MinValue;
    private long _diskLength = -1;

    private void RememberDiskStamp(string path)
    {
        try
        {
            var fi = new FileInfo(path);
            if (fi.Exists) { _diskStampTicks = fi.LastWriteTimeUtc.Ticks; _diskLength = fi.Length; }
            else { _diskStampTicks = 0; _diskLength = -1; }
        }
        catch { /* 只是刷新提示，失败时下次仍会重读 */ }
    }

    /// <summary>
    /// P1-B：术语表文件被其它实例/UI 保存后重新加载（本机翻译服务每个请求前调用；文件没变时不读盘）。
    /// 读锁超时/读取失败时保留旧表，下一次请求继续重试。
    /// </summary>
    public bool RefreshIfChanged()
    {
        var path = AppPaths.GlossaryFile;
        long ticks, len;
        try
        {
            var fi = new FileInfo(path);
            if (fi.Exists) { ticks = fi.LastWriteTimeUtc.Ticks; len = fi.Length; }
            else { ticks = 0; len = -1; }
        }
        catch { return false; }
        if (ticks == _diskStampTicks && len == _diskLength) return false;
        Load();
        return true;
    }

    /// <summary>
    /// 读取端快照（受 _gate 保护，返回当前条目的浅拷贝列表）：后台 Protect/Restore 遍历时 UI 仍可增删 Entries，
    /// 不能直接枚举同一个 List；资产包导出与导入计划也通过它读取一致的术语表视图。
    /// </summary>
    public List<GlossaryEntry> SnapshotEntries()
    {
        lock (_gate)
        {
            // 直接复制正在被 UI Add/Remove 的 List，可能遇到数组扩容/缩容的中间态：
            // ArgumentException（长度在 Count 后变化）或复制出空槽（RemoveAt 先减 Count 再清槽）。
            // 逐个校验非空并在短时间内重试，直到拿到完整快照；UI 持续修改超过 3 秒才放弃。
            var deadline = Environment.TickCount64 + 3000;
            Exception? lastError = null;
            while (true)
            {
                try
                {
                    var copy = new GlossaryEntry[Entries.Count];
                    Entries.CopyTo(copy, 0);
                    var complete = true;
                    for (var i = 0; i < copy.Length; i++)
                    {
                        if (copy[i] is null) { complete = false; break; }
                    }
                    if (complete) return new List<GlossaryEntry>(copy);
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NullReferenceException or IndexOutOfRangeException)
                {
                    lastError = ex;
                }
                if (Environment.TickCount64 >= deadline)
                    throw new InvalidOperationException("术语表正在被其它线程修改，暂时无法取得一致快照", lastError);
                Thread.Sleep(1);   // UI 正在 Add/Remove：稍等后重试快照
            }
        }
    }

    // P2-C：跨进程三方合并的本地基线 = 最近一次 Load / 成功 Save 时全部条目的深拷贝。
    // 用内容键（Source 去空白 + GameId）匹配、同键按出现顺序配对，兼容没有 Id 的旧数据；不改 GlossaryEntry/JSON 结构。
    private List<GlossaryEntry> _baseline = new();
    private List<string> _baselineKeys = new();
    // 基线时本地 Entries 里的对象引用：同一对象才算“同一条目被编辑”；Clear 后重新 Add 的新对象按新增处理。
    private HashSet<GlossaryEntry> _baselineRefs = new();
    private bool _baselineLoaded;

    private void ResetSnapshot()
    {
        _baseline = CloneEntries(Entries);
        _baselineKeys = _baseline.Select(EntryKey).ToList();
        _baselineRefs = new HashSet<GlossaryEntry>(Entries);
        _baselineLoaded = true;
    }

    private static List<GlossaryEntry> CloneEntries(IEnumerable<GlossaryEntry> entries)
        => JsonSerializer.Deserialize<List<GlossaryEntry>>(JsonSerializer.Serialize(entries, Options), Options) ?? new();

    private static string EntryKey(GlossaryEntry e)
        => (e.Source ?? "").Trim() + "\u0001" + (e.GameId ?? "").Trim();

    /// <summary>新增去重/是否改动的比较键：忽略 Hits/LastHitAt 这类统计字段。</summary>
    private static string EntryContentKey(GlossaryEntry e) => JsonSerializer.Serialize(new
    {
        s = e.Source ?? "", t = e.Target ?? "", cs = e.CaseSensitive, en = e.Enabled, g = e.GameId ?? "",
        a = e.Aliases ?? "", c = e.Category ?? "", n = e.Note ?? "", l = e.Locked, o = e.Origin ?? "",
        h = (e.History ?? new List<GlossaryHistoryItem>()).Select(h => (h.OldTarget ?? "") + "@" + h.ChangedAt).ToArray()
    }, Options);

    private static bool EntryContentEquals(GlossaryEntry a, GlossaryEntry b)
        => string.Equals(EntryContentKey(a), EntryContentKey(b), StringComparison.Ordinal);

    /// <summary>把 list 中每条映射到基线条目下标（同键按出现顺序配对）；-1 表示相对基线是新增。</summary>
    private static int[] MapToBaseline(IReadOnlyList<GlossaryEntry> list, List<string> baseKeys,
        HashSet<GlossaryEntry>? knownLocal = null)
    {
        var next = new Dictionary<string, Queue<int>>(StringComparer.Ordinal);
        for (var i = 0; i < baseKeys.Count; i++)
        {
            if (!next.TryGetValue(baseKeys[i], out var q)) next[baseKeys[i]] = q = new Queue<int>();
            q.Enqueue(i);
        }
        var map = new int[list.Count];
        for (var i = 0; i < list.Count; i++)
        {
            // 本地列表：不在基线的对象（Clear 后重新 Add / 导入的新条目）一律视为新增，不冒充旧条目的修改。
            if (knownLocal is not null && !knownLocal.Contains(list[i])) { map[i] = -1; continue; }
            map[i] = next.TryGetValue(EntryKey(list[i]), out var q) && q.Count > 0 ? q.Dequeue() : -1;
        }
        return map;
    }

    private static string MergeField(string b, string? d, string? l)
        => string.Equals(l ?? "", b ?? "", StringComparison.Ordinal) ? (d ?? "") : (l ?? "");

    private static bool MergeField(bool b, bool d, bool l) => l == b ? d : l;

    private static bool HistoryEquals(List<GlossaryHistoryItem>? a, List<GlossaryHistoryItem>? b)
    {
        var x = a ?? new List<GlossaryHistoryItem>();
        var y = b ?? new List<GlossaryHistoryItem>();
        if (x.Count != y.Count) return false;
        for (var i = 0; i < x.Count; i++)
            if (!string.Equals(x[i]?.OldTarget ?? "", y[i]?.OldTarget ?? "", StringComparison.Ordinal) || x[i]?.ChangedAt != y[i]?.ChangedAt)
                return false;
        return true;
    }

    private static List<GlossaryHistoryItem> CloneHistory(List<GlossaryHistoryItem>? h)
        => (h ?? new List<GlossaryHistoryItem>()).Where(x => x is not null)
            .Select(x => new GlossaryHistoryItem { OldTarget = x.OldTarget ?? "", ChangedAt = x.ChangedAt }).ToList();

    private static void RecordTargetChange(GlossaryEntry b, GlossaryEntry l, long now)
    {
        if (string.Equals(b.Target ?? "", l.Target ?? "", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(b.Target)) return;
        l.History ??= new List<GlossaryHistoryItem>();
        l.History.RemoveAll(h => h.OldTarget == l.Target);   // 改回来了就不留重复
        // 双方并发改成同一个新译文时，磁盘方已记过这条旧译法：不重复追加。
        if (!l.History.Any(h => h.OldTarget == b.Target))
            l.History.Add(new GlossaryHistoryItem { OldTarget = b.Target, ChangedAt = now });
        while (l.History.Count > 5) l.History.RemoveAt(0);
        Log.Info($"术语「{l.Source}」译文改动：{b.Target} → {l.Target}（旧译法已记录，可用于替换已有译文）");
    }

    /// <summary>
    /// P2-C：同一条目双方都改了 → 逐字段三方合并。本地未改的字段取磁盘；本地改过的字段以本地为准
    /// （同一字段双方改成不同值时后写者胜，非冲突字段双方修改都保留）。
    /// </summary>
    private static GlossaryEntry MergeEntry(GlossaryEntry b, GlossaryEntry d, GlossaryEntry l, long now)
    {
        l.Source = MergeField(b.Source, d.Source, l.Source);
        l.Target = MergeField(b.Target, d.Target, l.Target);
        l.CaseSensitive = MergeField(b.CaseSensitive, d.CaseSensitive, l.CaseSensitive);
        l.Enabled = MergeField(b.Enabled, d.Enabled, l.Enabled);
        l.GameId = MergeField(b.GameId, d.GameId, l.GameId);
        l.Aliases = MergeField(b.Aliases, d.Aliases, l.Aliases);
        l.Category = MergeField(b.Category, d.Category, l.Category);
        l.Note = MergeField(b.Note, d.Note, l.Note);
        l.Locked = MergeField(b.Locked, d.Locked, l.Locked);
        l.Origin = MergeField(b.Origin, d.Origin, l.Origin);

        // History 按整体字段处理（与 Target 同理）：本地没改过就取磁盘（含对方新记的旧译法），本地改过以本地为准。
        l.History = HistoryEquals(b.History, l.History) ? CloneHistory(d.History) : CloneHistory(l.History);
        RecordTargetChange(b, l, now);

        // 命中次数是统计量：把双方相对基线的增量相加，LastHitAt 取较新值；不因并发保存丢命中。
        var bh = b.Hits; var dh = d.Hits; var lh = l.Hits;
        l.Hits = bh + Math.Max(0, lh - bh) + Math.Max(0, dh - bh);
        l.LastHitAt = lh == bh ? (dh == bh ? l.LastHitAt : d.LastHitAt) : Math.Max(l.LastHitAt, d.LastHitAt);
        return l;
    }

    /// <summary>合并用本地列表 = 本地当前 Entries 的当前引用（保留 UI 里的对象引用），不含基线之外的“凭空删除”。</summary>
    private List<GlossaryEntry> MergeWithDisk(List<GlossaryEntry> disk, long now)
    {
        var local = Entries.ToList();
        var localSlots = MapToBaseline(local, _baselineKeys, _baselineRefs);
        var diskSlots = MapToBaseline(disk, _baselineKeys);
        var lBySlot = new GlossaryEntry?[_baseline.Count];
        var dBySlot = new GlossaryEntry?[_baseline.Count];
        for (var i = 0; i < local.Count; i++) if (localSlots[i] >= 0) lBySlot[localSlots[i]] = local[i];
        for (var i = 0; i < disk.Count; i++) if (diskSlots[i] >= 0) dBySlot[diskSlots[i]] = disk[i];

        var result = new List<GlossaryEntry>();
        for (var s = 0; s < _baseline.Count; s++)
        {
            var b = _baseline[s]; var l = lBySlot[s]; var d = dBySlot[s];
            if (l is null && d is null) continue;                       // 双方都删了 → 删除
            if (l is null)
            {
                // 本地删除：磁盘未改则删除生效；磁盘改过则保留磁盘版本（改胜过删，不静默丢对方修改）
                if (!EntryContentEquals(d!, b)) result.Add(d!);
                continue;
            }
            if (d is null)
            {
                // 磁盘删除：本地未改则删除生效；本地改过则保留本地版本
                if (!EntryContentEquals(l, b))
                {
                    RecordTargetChange(b, l, now);
                    result.Add(l);
                }
                continue;
            }
            result.Add(MergeEntry(b, d, l, now));
        }
        // 新增：两边都保留（先磁盘后本地）；只有“内容完全相同”的并发重复新增才去重，绝不把不同新增合成一条。
        var seenAdditions = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < disk.Count; i++)
            if (diskSlots[i] < 0 && seenAdditions.Add(EntryContentKey(disk[i]))) result.Add(disk[i]);
        for (var i = 0; i < local.Count; i++)
            if (localSlots[i] < 0 && seenAdditions.Add(EntryContentKey(local[i]))) result.Add(local[i]);
        return result;
    }

    /// <summary>不合并的旧路径（首次保存/磁盘文件缺失/损坏留档后恢复）也照旧记录本地改译文的历史。</summary>
    private void RecordLocalTargetChanges(IReadOnlyList<GlossaryEntry> list, long now)
    {
        if (_baseline.Count == 0) return;
        var slots = MapToBaseline(list, _baselineKeys, _baselineRefs);
        for (var i = 0; i < list.Count; i++)
            if (slots[i] >= 0) RecordTargetChange(_baseline[slots[i]], list[i], now);
    }

    /// <summary>把所有条目的原文写法摊平（Source + Aliases）。</summary>
    public static IEnumerable<string> SourcesOf(GlossaryEntry e)
    {
        if (!string.IsNullOrWhiteSpace(e.Source)) yield return e.Source.Trim();
        if (string.IsNullOrWhiteSpace(e.Aliases)) yield break;
        foreach (var part in e.Aliases.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            var s = part.Trim();
            if (s.Length > 0) yield return s;
        }
    }

    public void Load()
    {
        lock (_gate)
        {
            var path = AppPaths.GlossaryFile;
            var seed = false;
            bool acquired;
            try
            {
                acquired = TranslationFileIo.RunLocked("Glossary", path, () =>
                {
                    if (!File.Exists(path))
                    {
                        // 第一次运行：留一条示例，告诉用户这个表怎么填（锁外再 Save，避免同线程重复获取命名锁）
                        Entries = new List<GlossaryEntry> { new() { Source = "勇者", Target = "勇士", Enabled = true } };
                        ResetSnapshot();
                        seed = true;
                        return;
                    }
                    try
                    {
                        Entries = ReadEntries(path);
                    }
                    catch (Exception ex)
                    {
                        // 坏档：留唯一命名的 .corrupt 副本、保留原文件，再当作空表；下次 Save 前还会重新检查。
                        Log.Warn("读取术语表失败：" + ex.Message);
                        QuarantineCorrupt(path, "加载时解析失败：" + ex.Message);
                        Entries = new List<GlossaryEntry>();
                    }
                    ResetSnapshot();
                    RememberDiskStamp(path);
                });
            }
            catch (Exception ex)
            {
                Log.Warn("读取术语表失败：" + ex.Message);
                acquired = false;
            }
            if (!acquired) { Log.Warn("读取术语表失败：等待其他 GTBox 进程释放术语表文件锁超时"); return; }
            if (seed) Save();
        }
    }

    private static List<GlossaryEntry> ReadEntries(string path)
    {
        var list = JsonSerializer.Deserialize<List<GlossaryEntry>>(File.ReadAllText(path, Encoding.UTF8), Options);
        if (list is null) throw new InvalidDataException("术语表顶层不是数组");
        if (list.Any(e => e is null)) throw new InvalidDataException("术语表里包含空条目");
        return list;
    }

    /// <summary>把损坏文件复制成唯一命名的 .corrupt-* 留档（保留原文件供排障）；失败返回 null。</summary>
    private static string? QuarantineCorrupt(string path, string reason)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var backup = path + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") +
                         "-" + Environment.ProcessId + "-" + Guid.NewGuid().ToString("N")[..8];
            File.Copy(path, backup, false);
            Log.Warn($"原术语表已留档为：{backup}（{reason}）");
            return backup;
        }
        catch (Exception ex)
        {
            Log.Warn("术语表损坏留档失败：" + ex.Message);
            return null;
        }
    }

    public void Save()
    {
        try { SaveOrThrow(); }
        catch (Exception ex) { Log.Warn("保存术语表失败：" + ex.Message); }
    }

    /// <summary>
    /// 严格保存：锁超时、IO/权限错误、损坏留档失败等一律抛出，供资产包导入等需要“失败即回滚并报错”的事务使用。
    /// 普通 UI 保存继续走 <see cref="Save"/>（只记录警告，不崩溃界面）。
    /// </summary>
    public void SaveOrThrow()
    {
        lock (_gate)
        {
            var path = AppPaths.GlossaryFile;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var acquired = TranslationFileIo.RunLocked("Glossary", path, () =>
            {
                var now = DateTimeOffset.Now.ToUnixTimeMilliseconds();
                // P2-C：在跨进程命名锁内重读磁盘 → 与本地基线/本地当前表三方合并 → 原子写。
                // 旧实例/旧格式/磁盘缺失/损坏留档后的路径都保留原语义，不做破坏性重写。
                List<GlossaryEntry>? disk = null;
                if (File.Exists(path))
                {
                    try { disk = ReadEntries(path); }
                    catch (Exception ex)
                    {
                        // 损坏：先留档；留档失败就放弃覆盖，绝不丢证据。留档成功后按本地表恢复写出（不做合并）。
                        if (QuarantineCorrupt(path, "保存前发现损坏：" + ex.Message) is null)
                            throw new IOException("术语表损坏且留档失败，保留原文件不覆盖");
                        disk = null;
                    }
                }

                List<GlossaryEntry> final;
                var merged = disk is not null && _baselineLoaded;
                if (merged)
                {
                    final = MergeWithDisk(disk!, now);
                }
                else
                {
                    // 首次保存（未 Load）/ 磁盘文件不存在：按原行为写本地表；仍记录本地译文改动历史。
                    final = Entries.ToList();
                    RecordLocalTargetChanges(final, now);
                }

                var json = JsonSerializer.Serialize(final, Options);
                TranslationFileIo.WriteTextAtomic(path, json, backupOld: true);
                RememberDiskStamp(path);
                if (merged)
                {
                    // 写盘成功后再替换内存列表（保留本地对象引用，UI 的条目绑定不失效），然后更新基线。
                    Entries.Clear();
                    Entries.AddRange(final);
                }
                ResetSnapshot();
            });
            if (!acquired)
                throw new IOException("保存术语表失败：等待其他 GTBox 进程释放术语表文件锁超时");
        }
    }

    public IReadOnlyList<GlossaryEntry> ActiveFor(string? gameId) => SnapshotEntries()
        .Where(e => e.Enabled
                    && !string.IsNullOrWhiteSpace(e.Source)
                    && !string.IsNullOrWhiteSpace(e.Target)   // 只填了原文的半成品不能生效，否则译文里这个词会直接消失
                    && (string.IsNullOrEmpty(e.GameId) || e.GameId == gameId))
        // 同一原文：本游戏优先于全局，其次长的优先
        .OrderByDescending(e => string.IsNullOrEmpty(e.GameId) ? 0 : 1)
        .ToList();

    public string VersionFor(string? gameId) => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(
        string.Join("|", ActiveFor(gameId).Select(e => e.Source + "=" + e.Target))))).ToLowerInvariant()[..8];

    /// <summary>
    /// 缓存签名：只看这一段文本「实际命中了哪些术语」。
    /// 改一条无关术语不会让整局缓存失效。
    /// </summary>
    public static string Signature(string protectedText, IReadOnlyDictionary<string, string> map)
    {
        var sb = new StringBuilder(protectedText);
        foreach (var kv in map.OrderBy(k => k.Key, StringComparer.Ordinal))
            sb.Append('\u0001').Append(kv.Key).Append('=').Append(kv.Value);
        return Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant()[..8];
    }

    /// <summary>占位符括号：挑一对原文里没出现过的，避免和游戏原文撞车。</summary>
    private static (string open, string close) PickDelimiters(string text)
    {
        foreach (var pair in new[]
                 {
                     ("⟦", "⟧"), ("〖", "〗"), ("⟪", "⟫"), ("〔", "〕"), ("[[", "]]"), ("<<", ">>")
                 })
        {
            if (!text.Contains(pair.Item1, StringComparison.Ordinal)) return pair;
        }
        return ("⟦", "⟧");
    }

    /// <summary>把术语替换成占位符，避免被机翻改掉（支持别名，长写法优先）。</summary>
    public (string text, Dictionary<string, string> map) Protect(string text, string? gameId = null, bool countHits = true)
    {
        var map = new Dictionary<string, string>();
        var active = ActiveFor(gameId);
        if (active.Count == 0) return (text, map);

        // 把「原文 + 别名」摊平成 (写法, 条目)，长写法优先，避免「勇者」先吃掉「勇者王」
        var pieces = active
            .SelectMany(e => SourcesOf(e).Select(src => (src, e)))
            .OrderByDescending(x => x.src.Length)
            .ToList();

        var result = text;
        var (open, close) = PickDelimiters(text);
        var counted = new HashSet<GlossaryEntry>();
        int idx = 1;
        foreach (var (src, e) in pieces)
        {
            if (result.IndexOf(src, e.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase) < 0) continue;
            var token = open + idx + close;
            map[token] = e.Target;
            result = Replace(result, src, token, e.CaseSensitive);
            if (countHits && counted.Add(e)) e.RecordHit();
            idx++;
        }
        return (result, map);
    }

    public string Restore(string translated, Dictionary<string, string> map, string? gameId = null)
        => RestoreDetailed(translated, map, gameId).Text;

    /// <summary>还原占位符；顺手报告"模型把占位符改坏/弄丢"的术语。</summary>
    public GlossaryRestoreResult RestoreDetailed(string translated, Dictionary<string, string> map, string? gameId = null)
    {
        var result = translated;
        var lost = new List<string>();
        if (map.Count > 0)
        {
            foreach (var kv in map)
            {
                if (result.Contains(kv.Key)) result = result.Replace(kv.Key, kv.Value);
                else lost.Add(kv.Value);
            }
        }

        // 模型有时会改掉括号：兜底把残留的原文术语直接换成目标术语。
        // 长词优先，且跳过「译文里包含原文」的自映射，避免出现「英雄王王」。
        foreach (var e in ActiveFor(gameId))
        {
            foreach (var src in SourcesOf(e).OrderByDescending(x => x.Length))
            {
                if (src == e.Target) continue;
                if (e.Target.Contains(src, StringComparison.Ordinal)) continue;
                if (result.Contains(src, StringComparison.Ordinal) ||
                    (!e.CaseSensitive && result.Contains(src, StringComparison.OrdinalIgnoreCase)))
                    result = Replace(result, src, e.Target, e.CaseSensitive);
            }
        }
        return new GlossaryRestoreResult { Text = result, LostTerms = lost };
    }

    /// <summary>这段原文里有没有命中任何术语（含别名）。</summary>
    public bool HitsAny(string text, string? gameId = null)
        => ActiveFor(gameId).Any(e => SourcesOf(e).Any(src =>
            text.Contains(src, e.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase)));

    /// <summary>
    /// 强制覆盖：把译文里出现的术语原文（含别名）直接换成术语译文。
    /// 用于「术语表翻译出来的词要强制落到译文里」——保护占位符管不到的地方（比如术语是后来才加的、
    /// 或者模型把词连同上下文一起改写了）都能被纠回来。返回替换次数。
    /// </summary>
    public string Enforce(string text, string? gameId, out int replacements)
        => EnforceWith(BuildEnforceIndex(gameId), text, out replacements, gameId);

    /// <summary>强制覆盖用的索引（按首字符分桶）。一次批量翻译只建一次，逐段复用。</summary>
    /// <summary>
    /// 强制覆盖用的前缀树索引。一次批量翻译只建一次，逐段复用；
    /// 匹配是 O(文本长度 × 最长术语)，即使术语表上千条也不会退化。
    /// </summary>
    public sealed class EnforceIndex
    {
        internal sealed class Node
        {
            public Dictionary<char, Node>? Next;
            /// <summary>同一归一化原文可能对应多条（本游戏/全局、锁定/未锁定）：都留着，命中时按优先级挑。</summary>
            public List<GlossaryEntry>? Entries;
        }

        internal readonly Node Root = new();
        public bool IsEmpty => Root.Next is null;

        /// <summary>
        /// 匹配用的字符键：大写 + 全角转半角（NFKC 的常见部分）。
        /// 只用于"比对"，输出仍用原文/术语原样，不改用户文本。
        /// </summary>
        internal static char Key(char c)
        {
            if (c >= '\uFF01' && c <= '\uFF5E') c = (char)(c - 0xFEE0);
            else if (c == '\u3000') c = ' ';
            return char.ToUpperInvariant(c);
        }

        internal static string KeyOf(string s)
        {
            var chars = s.ToCharArray();
            for (int i = 0; i < chars.Length; i++) chars[i] = Key(chars[i]);
            return new string(chars);
        }
    }

    public EnforceIndex BuildEnforceIndex(string? gameId)
    {
        var index = new EnforceIndex();
        foreach (var e in ActiveFor(gameId))
        {
            if (string.IsNullOrWhiteSpace(e.Source) || string.IsNullOrWhiteSpace(e.Target)) continue;
            if (e.Locked && string.IsNullOrWhiteSpace(e.Target)) continue;
            if (string.Equals(GlossaryAudit.Key(e.Source), GlossaryAudit.Key(e.Target), StringComparison.Ordinal))
                continue;   // 原文=译文：换上去也没意义（还会破坏占位符）
            foreach (var src in SourcesOf(e))
            {
                if (string.IsNullOrWhiteSpace(src)) continue;
                var node = index.Root;
                foreach (var c in src)
                {
                    node.Next ??= new Dictionary<char, EnforceIndex.Node>();
                    var key = EnforceIndex.Key(c);
                    if (!node.Next.TryGetValue(key, out var next))
                        node.Next[key] = next = new EnforceIndex.Node();
                    node = next;
                }
                node.Entries ??= new List<GlossaryEntry>();
                node.Entries.Add(e);
            }
        }
        return index;
    }

    /// <summary>
    /// 同一条原文对应多条术语时挑哪条：
    /// 本游戏 &gt; 全局 → 已锁定 &gt; 未锁定 → 命中多 &gt; 命中少 → 表里靠前 &gt; 靠后。
    /// （旧实现是"后写入覆盖先写入"，实际让全局盖住了本游戏，这里修掉。）
    /// </summary>
    private static GlossaryEntry? Pick(IEnumerable<GlossaryEntry> entries, string? gameId)
    {
        GlossaryEntry? best = null;
        int bestScore = int.MinValue;
        foreach (var e in entries)
        {
            var score = (string.IsNullOrEmpty(e.GameId) ? 0 : 1000)
                        + (e.GameId.Length > 0 && e.GameId == gameId ? 500 : 0)
                        + (e.Locked ? 200 : 0)
                        + Math.Min(e.Hits, 99);
            if (score > bestScore) { bestScore = score; best = e; }
        }
        return best;
    }

    /// <summary>拉丁字母/数字术语要卡词边界：术语「Cat」不该命中「Category」。</summary>
    private static bool IsLatinTerm(string source)
    {
        foreach (var c in source)
            if (c >= 128 || !(char.IsLetterOrDigit(c) || c == '_' || c == '-')) return false;
        return source.Length > 0;
    }

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    public string EnforceWith(EnforceIndex index, string text, out int replacements, string? gameId = null)
    {
        replacements = 0;
        if (string.IsNullOrEmpty(text) || index.IsEmpty) return text;

        var sb = new System.Text.StringBuilder(text.Length);
        int i = 0;
        while (i < text.Length)
        {
            var node = index.Root;
            EnforceIndex.Node? bestNode = null;
            int bestEnd = i;
            var j = i;
            while (j < text.Length && node.Next is not null &&
                   node.Next.TryGetValue(EnforceIndex.Key(text[j]), out var next))
            {
                node = next;
                j++;
                if (node.Entries is null) continue;

                var picked = Pick(node.Entries, gameId);
                if (picked is null) continue;

                // 原文写法要能在文本里对上（区分大小写的条目按原样比；其余按归一化比）
                var length = j - i;
                var slice = text.Substring(i, length);
                var match = picked.CaseSensitive
                    ? SourcesOf(picked).Any(s => string.Equals(s, slice, StringComparison.Ordinal))
                    : SourcesOf(picked).Any(s => EnforceIndex.KeyOf(s) == EnforceIndex.KeyOf(slice));
                if (!match) continue;

                // 拉丁术语卡词边界
                var latin = IsLatinTerm(slice);
                if (latin)
                {
                    if (i > 0 && IsWordChar(text[i - 1])) continue;
                    if (j < text.Length && IsWordChar(text[j])) continue;
                }

                bestNode = node;
                bestEnd = j;
            }

            if (bestNode is not null)
            {
                var entry = Pick(bestNode.Entries!, gameId)!;
                sb.Append(entry.Target);
                i = bestEnd;
                replacements++;
                entry.RecordHit();
            }
            else
            {
                sb.Append(text[i]);
                i++;
            }
        }
        return sb.ToString();
    }

/// <summary>同一原文（含别名）配了不同译文。</summary>
    public List<(string source, List<string> targets)> FindConflicts()
    {
        var groups = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in SnapshotEntries().Where(e => e.Enabled && !string.IsNullOrWhiteSpace(e.Target)))
        {
            foreach (var src in SourcesOf(e))
            {
                var key = src.Trim();
                if (key.Length == 0) continue;
                if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<string>();
                if (!list.Contains(e.Target.Trim(), StringComparer.Ordinal)) list.Add(e.Target.Trim());
            }
        }
        return groups
            .Where(g => g.Value.Count > 1)
            .Select(g => (g.Key, g.Value))
            .ToList();
    }

    /// <summary>术语「未落实」巡检：原文命中了术语，但译文里没出现该术语的译文。</summary>
    public List<UnfulfilledHit> FindUnfulfilled(IEnumerable<Segment> segments, string? gameId, int max = 3000)
    {
        var active = ActiveFor(gameId);
        var hits = new List<UnfulfilledHit>();
        if (active.Count == 0) return hits;

        foreach (var seg in segments)
        {
            if (!seg.HasTranslation || seg.Translated == seg.Original) continue;
            foreach (var e in active)
            {
                string? matched = null;
                foreach (var src in SourcesOf(e))
                {
                    if (seg.Original.Contains(src, e.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase))
                    {
                        matched = src;
                        break;
                    }
                }
                if (matched is null) continue;
                if (seg.Translated.Contains(e.Target, StringComparison.Ordinal)) continue;
                hits.Add(new UnfulfilledHit
                {
                    Segment = seg, Source = matched, Expected = e.Target
                });
                if (hits.Count >= max) return hits;
            }
        }
        return hits;
    }

    public string Hint(string? gameId = null, int max = 40)
    {
        var list = ActiveFor(gameId).Take(max).Select(e => $"{e.Source} → {e.Target}");
        return string.Join("；", list);
    }

    private static string Replace(string input, string from, string to, bool caseSensitive)
    {
        if (string.IsNullOrEmpty(from)) return input;
        if (caseSensitive) return input.Replace(from, to);
        var sb = new StringBuilder();
        int i = 0;
        while (i < input.Length)
        {
            if (i + from.Length <= input.Length && string.Compare(input, i, from, 0, from.Length, StringComparison.OrdinalIgnoreCase) == 0)
            {
                sb.Append(to);
                i += from.Length;
            }
            else { sb.Append(input[i]); i++; }
        }
        return sb.ToString();
    }
}

/// <summary>翻译过程中项目周期/最终保存失败或被外部版本冲突拒绝时抛出，供 CLI 等调用方返回非零退出码。</summary>
public sealed class ProjectSaveFailedException : Exception
{
    public string GameId { get; }
    public ProjectSaveFailedException(string gameId, Exception? inner = null)
        : base($"翻译项目 {gameId} 保存失败或被外部版本冲突拒绝，磁盘未被覆盖", inner)
        => GameId = gameId;
}

public sealed class TranslationCache
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };
    private Dictionary<string, string> _map = new();
    // 自上次 Load/成功 Save 后本实例 Set 过的 key：与磁盘同 key 冲突时只有这些才保留内存值。
    // 其余 key 以磁盘为准（别的实例可能刚更新过，旧内存不能把新值盖回去）。
    private readonly HashSet<string> _pendingWrites = new(StringComparer.Ordinal);
    private bool _dirty;
    private DateTime _lastSave = DateTime.MinValue;
    // 翻译是并发的（批量 + 本机 HTTP 服务），Dictionary 不是线程安全的，必须加锁
    private readonly object _gate = new();

    // P1-B：容量上限。条目数或总字符数超限时在 Save 内淘汰最旧的条目；本轮尚未落盘的新条目（_pendingWrites）不淘汰。
    internal const int MaxEntries = 20000;
    internal const long MaxChars = 8_000_000;
    // P1-B：缓存代次（旁路文件 translation-cache.json.gen，旧格式缓存文件仍是纯 JSON 字典）。
    // Clear 在命名锁内把代次 +1；其它实例 Save 时发现磁盘代次比自己认识的新，就丢掉旧内存（只保留本次待写的新 key），不再复活旧键。
    private long _generation;
    // Clear 时若拿不到命名锁：记住“待清空”，下次 Save 拿到锁后先推进代次并删文件，避免旧条目被合并回来。
    private bool _clearPending;
    // R106：显式路径构造（测试/多数据目录）固定不变；未显式时每个操作按 GameStorage 当前解析结果切换路径。
    private readonly string? _explicitPath;
    private string? _currentPath;
    private bool _loadedOnce;
    private string GenerationPath => (_currentPath ?? "") + ".gen";

    public TranslationCache(string? filePath = null)
    {
        _explicitPath = string.IsNullOrWhiteSpace(filePath) ? null : Path.GetFullPath(filePath);
        _currentPath = null; // 首次 Load/访问时才对齐路径；此前不读盘，保持新实例仅内存的旧语义
    }

    /// <summary>当前生效的缓存文件路径；off 模式为 null（不读写磁盘，仅保留内存）。</summary>
    public string? FilePath => _explicitPath ?? GameStorage.ResolveCacheFile();

    private static bool SamePath(string? a, string? b)
        => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>调用方持锁。切换存储路径时丢弃旧路径的内存/待写/代次/待清空状态，防止跨游戏串写。</summary>
    private void ResetPathStateLocked()
    {
        _map = new Dictionary<string, string>(StringComparer.Ordinal);
        _pendingWrites.Clear();
        _dirty = false;
        _clearPending = false;
        _generation = 0;
        _lastSave = DateTime.MinValue;
    }

    /// <summary>
    /// 调用方持锁。路径变化时丢弃旧路径内存并切换；本实例此前 Load 过则自动载入新路径，
    /// 否则保持新实例仅内存（未 Load）的旧语义，避免 Count/TryGet 把磁盘旧条目混入。
    /// </summary>
    private void SyncPathLocked()
    {
        var resolved = FilePath;
        if (SamePath(_currentPath, resolved)) return;
        var hadLoaded = _loadedOnce;
        ResetPathStateLocked();
        _currentPath = resolved;
        if (hadLoaded && resolved is not null) LoadPathLocked(resolved);
    }

    private bool TryReadGeneration(out long generation)
    {
        generation = 0;
        if (_currentPath is null) return true;
        try
        {
            var p = GenerationPath;
            if (!File.Exists(p)) return true;   // 老格式：没有代次旁路文件 = 第 0 代
            generation = long.TryParse(File.ReadAllText(p, Encoding.UTF8).Trim(), out var g) && g > 0 ? g : 0;
            return true;
        }
        catch { return false; }   // 瞬时读失败：不要误判成代次回退到 0
    }

    private void WriteGeneration(long generation)
        => TranslationFileIo.WriteTextAtomic(GenerationPath, generation.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>换代（Clear）后丢掉本实例的旧内存，只保留本次 Set 过、尚未落盘的新 key。</summary>
    private void DropStaleAfterGenerationChange()
    {
        if (_pendingWrites.Count == 0)
        {
            _map.Clear();
            return;
        }
        foreach (var key in _map.Keys.Where(k => !_pendingWrites.Contains(k)).ToList()) _map.Remove(key);
    }

    /// <summary>读写入口顺手观察清空代次：发现别的实例 Clear 过就立刻作废旧内存（避免旧实例继续命中/写回旧键）。</summary>
    private void ObserveGeneration()
    {
        if (_currentPath is null) return;
        if (!TryReadGeneration(out var diskGen)) return;
        if (diskGen == _generation) return;
        DropStaleAfterGenerationChange();
        _generation = diskGen;
    }

    /// <summary>容量淘汰（FIFO，依赖 Dictionary 插入顺序）：优先删最旧的、非本轮写入的条目；本轮新写入一条不删。</summary>
    private void EvictOverflow(Dictionary<string, string> merged)
    {
        long chars = 0;
        foreach (var kv in merged) chars += kv.Key.Length + kv.Value.Length;
        if (merged.Count <= MaxEntries && chars <= MaxChars) return;
        foreach (var key in merged.Keys.ToList())
        {
            if (merged.Count <= MaxEntries && chars <= MaxChars) break;
            if (_pendingWrites.Contains(key)) continue;
            chars -= key.Length + merged[key].Length;
            merged.Remove(key);
        }
    }

    public int Count { get { lock (_gate) { SyncPathLocked(); return _map.Count; } } }

    private static Dictionary<string, string> ParseCache(string text)
    {
        var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(text, Options);
        if (loaded is null) throw new InvalidDataException("翻译缓存顶层不是 JSON 对象");
        foreach (var kv in loaded)
        {
            if (string.IsNullOrEmpty(kv.Key) || kv.Value is null)
                throw new InvalidDataException("翻译缓存包含空键或空值");
        }
        return new Dictionary<string, string>(loaded, StringComparer.Ordinal);
    }

    /// <summary>损坏缓存复制成唯一命名的 translation-cache.corrupt-*.json（保留原文件）；失败返回 null。</summary>
    private static string? QuarantineCorrupt(string path, string reason)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var dir = Path.GetDirectoryName(path)!;
            var name = Path.GetFileNameWithoutExtension(path);
            var backup = Path.Combine(dir, $"{name}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Environment.ProcessId}-{Guid.NewGuid().ToString("N")[..8]}.json");
            File.Copy(path, backup, false);
            Log.Warn($"损坏的翻译缓存已留档为：{backup}（{reason}）");
            return backup;
        }
        catch (Exception ex)
        {
            Log.Warn("翻译缓存损坏留档失败：" + ex.Message);
            return null;
        }
    }

    public void Load()
    {
        lock (_gate)
        {
            var resolved = FilePath;
            if (!SamePath(_currentPath, resolved)) { ResetPathStateLocked(); _currentPath = resolved; }
            _loadedOnce = true;
            if (_currentPath is not null) LoadPathLocked(_currentPath);
        }
    }

    /// <summary>调用方持锁；从指定路径载入缓存（代次跟随同一路径）。</summary>
    private void LoadPathLocked(string path)
    {
        _loadedOnce = true;
        bool acquired;
        try
        {
            acquired = TranslationFileIo.RunLocked("Cache", path, () =>
            {
                // 先看代次：别的实例 Clear 过（或本机服务持有的旧实例）→ 旧内存作废，不能继续当缓存命中/写回。
                if (TryReadGeneration(out var diskGen) && diskGen != _generation)
                {
                    _map.Clear();
                    _pendingWrites.Clear();
                    _dirty = false;
                    _generation = diskGen;
                }
                if (!File.Exists(path)) return;   // 首次运行或刚被清空：保持（已按代次清理过的）内存现状
                string text;
                try { text = File.ReadAllText(path, Encoding.UTF8); }
                catch (Exception ex)
                {
                    Log.Warn("读取翻译缓存失败：" + ex.Message);
                    _map = new Dictionary<string, string>();
                    _pendingWrites.Clear();
                    _dirty = false;
                    return;
                }
                try
                {
                    _map = ParseCache(text);
                    _pendingWrites.Clear();
                    _dirty = false;
                }
                catch (Exception ex) when (ex is JsonException or InvalidDataException or NotSupportedException or ArgumentException or InvalidOperationException)
                {
                    // 损坏：记录警告并把原样内容留档（copy 保留原文件）；当作空缓存，后续 Save 创建新有效缓存。
                    Log.Warn("读取翻译缓存失败（文件损坏）：" + ex.Message);
                    QuarantineCorrupt(path, "加载时解析失败：" + ex.Message);
                    _map = new Dictionary<string, string>();
                    _pendingWrites.Clear();
                    _dirty = false;
                }
            });
        }
        catch (Exception ex)
        {
            Log.Warn("读取翻译缓存失败：" + ex.Message);
            acquired = false;
        }
        if (!acquired) Log.Warn("读取翻译缓存失败：等待其他 GTBox 进程释放翻译缓存文件锁超时");
    }

    public void Save(bool force = false)
    {
        lock (_gate)
        {
            SyncPathLocked();
            if (_currentPath is null)
            {
                // off：不读写磁盘；内存保持可用，待写状态在进程内不落盘。
                _dirty = false;
                _clearPending = false;
                return;
            }
            if (!_dirty && !force && !_clearPending) return;
            if (!force && !_clearPending && (DateTime.UtcNow - _lastSave).TotalSeconds < 5) return;
            try
            {
                var path = _currentPath;
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                // GUI 与 CLI 共用同一缓存文件：命名互斥锁内“读磁盘最新有效表 → 按 key 合并 → 原子替换”。
                var acquired = TranslationFileIo.RunLocked("Cache", path, () =>
                {
                    if (_clearPending)
                    {
                        var clearGen = Math.Max(TryReadGeneration(out var seenGen) ? seenGen : 0, _generation) + 1;
                        WriteGeneration(clearGen);
                        _generation = clearGen;
                        if (File.Exists(path)) File.Delete(path);
                        _clearPending = false;
                    }
                    if (TryReadGeneration(out var diskGen) && diskGen != _generation)
                    {
                        // 其它实例已 Clear：本实例内存里的旧键全部作废（只保留本次新 Set 的待写 key），避免旧键复活。
                        DropStaleAfterGenerationChange();
                        _generation = diskGen;
                    }
                    var merged = new Dictionary<string, string>(_map, StringComparer.Ordinal);
                    if (File.Exists(path))
                    {
                        var diskText = File.ReadAllText(path, Encoding.UTF8);   // IO 异常向上抛：放弃本次写入，不碰磁盘
                        try
                        {
                            var disk = ParseCache(diskText);
                            foreach (var kv in disk)
                            {
                                // 本实例自上次落盘后 Set 过的 key：内存值更新，保留内存值（后写者胜）。
                                // 否则磁盘为准：既补回别的实例新增条目，也用别的实例的新值刷新本实例的陈旧内存。
                                if (!_pendingWrites.Contains(kv.Key)) merged[kv.Key] = kv.Value;
                            }
                        }
                        catch (Exception ex) when (ex is JsonException or InvalidDataException or NotSupportedException or ArgumentException or InvalidOperationException)
                        {
                            // 磁盘缓存是坏的：先留档再继续写本实例的新有效缓存；留档失败则放弃覆盖，保住证据。
                            Log.Warn("保存前发现翻译缓存损坏：" + ex.Message);
                            if (QuarantineCorrupt(path, "保存前发现损坏：" + ex.Message) is null)
                                throw new IOException("翻译缓存损坏且留档失败，放弃覆盖以保留排障证据");
                        }
                    }
                    // 磁盘有而内存没有的条目已在 merged；内存新增的条目也已在 merged；合并后回填内存。
                    EvictOverflow(merged);
                    TranslationFileIo.WriteTextAtomic(path, JsonSerializer.Serialize(merged, Options));
                    _map = merged;
                    _pendingWrites.Clear();
                    _dirty = false;          // 只有原子替换成功后才清脏，失败下次还会重试
                    _lastSave = DateTime.UtcNow;
                });
                if (!acquired) Log.Warn("保存翻译缓存失败：等待其他 GTBox 进程释放翻译缓存文件锁超时");
            }
            catch (Exception ex) { Log.Warn("保存翻译缓存失败：" + ex.Message); }
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            // 先对齐当前存储路径：切换到新游戏后 Clear 只清当前路径，不碰旧游戏缓存。
            SyncPathLocked();
            _map.Clear();
            _pendingWrites.Clear();
            _dirty = false;
            if (_currentPath is null)
            {
                // off：只清内存，不读写任何磁盘文件。
                _clearPending = false;
                return;
            }
            try
            {
                // Clear 是显式清空：先推进代次（让其它仍持有旧内存的实例在下次 Load/Save 时作废旧键），再删除缓存文件。
                var path = _currentPath;
                var acquired = TranslationFileIo.RunLocked("Cache", path, () =>
                {
                    var next = Math.Max(TryReadGeneration(out var seenGen) ? seenGen : 0, _generation) + 1;
                    try { WriteGeneration(next); }
                    catch (Exception ex) { Log.Warn("写入翻译缓存清空代次失败（仍会删除缓存文件）：" + ex.Message); }
                    _generation = next;
                    if (File.Exists(path)) File.Delete(path);
                });
                if (!acquired)
                {
                    _clearPending = true;
                    Log.Warn("清空翻译缓存失败：等待其他 GTBox 进程释放翻译缓存文件锁超时");
                }
                else
                {
                    _dirty = false;
                    _clearPending = false;
                }
            }
            catch (Exception ex)
            {
                _dirty = true;
                Log.Warn("清空翻译缓存失败：" + ex.Message);
            }
        }
    }

    public static string Key(string provider, string src, string dst, string variant, string text)
    {
        var raw = $"{provider}\u0001{src}\u0001{dst}\u0001{variant}\u0001{text}";
        return Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();
    }

    public bool TryGet(string key, out string value)
    {
        lock (_gate)
        {
            SyncPathLocked();
            ObserveGeneration();
            return _map.TryGetValue(key, out value!);
        }
    }

    public void Set(string key, string value)
    {
        lock (_gate)
        {
            SyncPathLocked();
            ObserveGeneration();
            _map[key] = value;
            _pendingWrites.Add(key);
            _dirty = true;
        }
    }
}

/// <summary>一个请求（一批文本）的耗时，用来找出哪个文件把模型卡住了。</summary>
public sealed class ChunkTiming
{
    public int Index { get; init; }
    public int Count { get; init; }
    public long Ms { get; init; }
    public string? Hint { get; init; }
    public string SecondsText => (Ms / 1000.0).ToString("0.0") + "s";
    public string Scope
    {
        get
        {
            if (string.IsNullOrEmpty(Hint)) return "未分组";
            var i = Hint.IndexOf('（');
            var j = Hint.IndexOf('）');
            return i >= 0 && j > i ? Hint[(i + 1)..j] : "一批";
        }
    }
    public string Display => $"请求 {Index}：{Count} 条 / {SecondsText} / {Scope}";
}

public sealed class TranslationProgress
{
    public int Done { get; init; }
    public int Total { get; init; }
    public string Message { get; init; } = "";
    public int Failed { get; init; }
    public double Percent => Total <= 0 ? 0 : Done * 100.0 / Total;
}

public sealed class TranslationService
{
    private HttpClient? _http;
    private long _runTmHits;

    /// <summary>人工翻译记忆库（独立于机翻缓存，绝不把机翻缓存当人工 TM）。默认进程共享库；置 null 或 Enabled=false 即关闭命中。</summary>
    public GTBox.Core.Assets.TranslationMemoryStore? MemoryStore { get; set; } = GTBox.Core.Assets.TranslationMemoryStore.Shared;

    /// <summary>
    /// 强制绕过旧内容读取的段落 Id 集合（重新翻译用；null/空 = 默认行为完全不变）。
    /// 仅跳过「人工 TM 命中」与「机翻缓存命中」这两处读取，仍会正常调用 Provider；
    /// 成功后照常写入新机翻缓存（覆盖旧值），不会改写人工 TM。
    /// </summary>
    public HashSet<string>? ForceProviderSegmentIds { get; set; }

    /// <summary>本次 run 命中人工 TM 的段数（每次 RunAsync 重置）。</summary>
    public long TmHitCount => Interlocked.Read(ref _runTmHits);

    public TranslationService() { }

    /// <summary>自测/宿主注入用：复用给定 HttpClient（生产默认按设置自行创建）。</summary>
    internal TranslationService(HttpClient http) { _http = http; }

    // H5：暂停/任务协调钩子（默认 null = 旧行为完全不变；仅由 MainViewModel.TaskControl 注入）。
    /// <summary>H5：每个批次开始处理（缓存/TM 扫描与发请求）之前的可等待闸门；实现方可在此挂起暂停，必须响应 ct。</summary>
    public Func<CancellationToken, Task>? BeforeBatchAsync { get; set; }
    /// <summary>H5：已通过闸门的批次彻底收尾（结果写回/缓存更新/耗时记录完毕）后回调；用于暂停时保存已译结果。</summary>
    public Action? AfterBatch { get; set; }

    /// <summary>本次运行里每个请求的耗时（按请求顺序）。</summary>
    public List<ChunkTiming> ChunkTimings { get; } = new();

    /// <summary>本次运行是否因为模型只吐思考内容而自动改用 /no_think 重试过。</summary>
    public bool UsedThinkingFallback { get; private set; }

    /// <summary>本次运行是否自动放大过 max_tokens（思考模型把额度吃光时）。</summary>
    public int EscalatedTokens { get; private set; }

    /// <summary>P1-B：本次 run 是否因达到 usage 预算上限而被服务内部叫停（调用方据此显示预算文案）。</summary>
    public bool BudgetStopped { get; private set; }

    // H4：多引擎回退诊断（按 run 重置）。ServedProviderIds 是实际成功产出译文的引擎（按首次使用顺序，去重）。
    private readonly object _providerStatsGate = new();
    private readonly List<string> _servedProviderIds = new();
    /// <summary>本次 run 是否成功使用了非主引擎完成至少一个请求（发生过回退）。</summary>
    public bool FallbackUsed { get; private set; }
    /// <summary>本次 run 是否配置了可用备用引擎（无论是否真的触发回退）。</summary>
    public bool FallbackConfigured { get; private set; }
    /// <summary>本次 run 由备用引擎成功接手的请求数（块数），用于状态/报告。</summary>
    public int FallbackSwitchCount { get; private set; }
    /// <summary>本次 run 实际成功使用过的引擎 Id（含主引擎；失败尝试不计入）。</summary>
    public IReadOnlyList<string> ServedProviderIds { get { lock (_providerStatsGate) return _servedProviderIds.ToList(); } }
    /// <summary>主引擎 Id（本次 run 的 settings.ProviderId）。</summary>
    public string PrimaryProviderId { get; private set; } = "";

    private void RecordServedProvider(string id, bool viaFallback)
    {
        lock (_providerStatsGate)
        {
            if (!_servedProviderIds.Contains(id, StringComparer.OrdinalIgnoreCase)) _servedProviderIds.Add(id);
            if (viaFallback) { FallbackUsed = true; FallbackSwitchCount++; }
        }
    }

    // P1-6：本轮 token 用量（仅在 provider 返回 usage 时累计；每次 RunAsync 重置）。
    private long _runPromptTokens, _runCompletionTokens, _runTotalTokens;
    private int _runUsageResponses;
    public long RunPromptTokens => Interlocked.Read(ref _runPromptTokens);
    public long RunCompletionTokens => Interlocked.Read(ref _runCompletionTokens);
    public long RunTotalTokens => Interlocked.Read(ref _runTotalTokens);
    public int RunUsageResponses => Volatile.Read(ref _runUsageResponses);
    public bool RunHasTokenUsage => RunTotalTokens > 0;

    private void AccumulateUsage(ProviderContext c)
    {
        if (c.AccumulatedTotalTokens <= 0) return;
        Interlocked.Add(ref _runPromptTokens, c.AccumulatedPromptTokens);
        Interlocked.Add(ref _runCompletionTokens, c.AccumulatedCompletionTokens);
        Interlocked.Add(ref _runTotalTokens, c.AccumulatedTotalTokens);
        Interlocked.Add(ref _runUsageResponses, c.UsageResponseCount);
    }

    /// <summary>本轮用量文本；配置了该 provider 的 PromptPricePerMillion/CompletionPricePerMillion 时附估算费用。</summary>
    public string BuildUsageSummary(ProviderSettings ps)
        => FormatUsage(RunPromptTokens, RunCompletionTokens, RunTotalTokens, RunUsageResponses, ps);

    public static string FormatUsage(long prompt, long completion, long total, int responses, ProviderSettings ps)
    {
        if (total <= 0) return "";
        var s = $"Token 本轮 {total:N0}（输入 {prompt:N0} / 输出 {completion:N0}，{responses} 次带 usage）";
        if (ps.PromptPricePerMillion > 0 || ps.CompletionPricePerMillion > 0)
        {
            var cost = (prompt * ps.PromptPricePerMillion + completion * ps.CompletionPricePerMillion) / 1_000_000.0;
            s += $" · 估算费用 {cost:0.####}";
        }
        return s;
    }

    /// <summary>P1-6：累计 token 达到预算时返回提醒后缀；预算 0 或未达到返回空串。</summary>
    public static string FormatBudgetWarning(long cumulativeTokens, long budgetTokens)
        => budgetTokens > 0 && cumulativeTokens >= budgetTokens
            ? $" · ⚠ 已达 token 预算 {budgetTokens:N0}"
            : "";

    /// <summary>模型名看起来是思考型（qwen3-thinking / deepseek-reasoner / r1 / qwq…）。</summary>
    public static bool LooksLikeThinkingModel(string? model)
    {
        if (string.IsNullOrWhiteSpace(model)) return false;
        var m = model.ToLowerInvariant();
        return m.Contains("thinking") || m.Contains("reasoner") || m.Contains("qwq") ||
               m.Contains("-r1") || m.Contains("r1-") || m.Contains("deepseek-r1");
    }

    private static bool IsThinkingOnlyError(Exception ex)
        => ex is TranslationException { FailureKind: "thinking_only" } ||
           ex.Message.Contains("只输出了思考内容", StringComparison.Ordinal);

    /// <summary>输出被截断（finish_reason=length）或条数不匹配——加大 max_tokens 往往就好了。</summary>
    private static bool LooksTruncated(Exception ex)
        => ex is TranslationException { FinishReason: "length" } ||
           ex.Message.Contains("finish=length", StringComparison.Ordinal) ||
           ex.Message.Contains("条数不匹配", StringComparison.Ordinal);

    /// <summary>复制一份把 max_tokens 放大的引擎设置（0 视为 1024 起步）。</summary>
    private static ProviderContext WithMoreTokens(ProviderContext ctx, int tokens)
    {
        var s = ctx.Settings;
        var clone = new ProviderSettings
        {
            Id = s.Id, Enabled = s.Enabled, ApiKey = s.ApiKey, BaseUrl = s.BaseUrl, Model = s.Model,
            MaxCharsPerRequest = s.MaxCharsPerRequest, RequestsPerSecond = s.RequestsPerSecond,
            Extra = s.Extra, DisableThinking = s.DisableThinking, MaxTokens = tokens
        };
        var clonedCtx = new ProviderContext
        {
            Settings = clone, Http = ctx.Http, TimeoutSeconds = ctx.TimeoutSeconds,
            GlossaryHint = ctx.GlossaryHint
        };
        clonedCtx.CopyAccumulatedFrom(ctx);
        return clonedCtx;
    }

    /// <summary>复制一份关掉思考的引擎设置（ProviderContext 是 init-only，只能重建）。</summary>
    private static ProviderContext WithoutThinking(ProviderContext ctx)
    {
        var s = ctx.Settings;
        var clone = new ProviderSettings
        {
            Id = s.Id, Enabled = s.Enabled, ApiKey = s.ApiKey, BaseUrl = s.BaseUrl, Model = s.Model,
            MaxCharsPerRequest = s.MaxCharsPerRequest, RequestsPerSecond = s.RequestsPerSecond,
            Extra = s.Extra, DisableThinking = true, MaxTokens = s.MaxTokens
        };
        var clonedCtx = new ProviderContext
        {
            Settings = clone, Http = ctx.Http, TimeoutSeconds = ctx.TimeoutSeconds,
            GlossaryHint = ctx.GlossaryHint
        };
        clonedCtx.CopyAccumulatedFrom(ctx);
        return clonedCtx;
    }

    private HttpClient Http(int timeoutSeconds)
    {
        if (_http != null) return _http;
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            ConnectTimeout = TimeSpan.FromSeconds(Math.Max(5, timeoutSeconds))
        };
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(timeoutSeconds) };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "GTBox/1.0 (+game localization workstation)");
        return _http;
    }

    /// <summary>每完成这么多个请求就落一次盘（失败/取消时靠 finally 兜底）。</summary>
    private const int SaveEveryChunks = 200;
    /// <summary>两次落盘至少间隔这么久（大项目一次落盘几十 MB，别刷盘）。</summary>
    private static readonly TimeSpan SaveEvery = TimeSpan.FromSeconds(15);

    /// <summary>
    /// 兼容旧调用方（无返回值的 checkpoint，或完全不传 checkpoint）：保存失败只能由回调抛异常或内部 ProjectStore.Save 返回 false 表达。
    /// 新代码应使用带返回值的 checkpoint 重载，真实等待落盘结果。
    /// </summary>
    public Task<int> RunAsync(
        TranslationProject project,
        AppSettings settings,
        GlossaryStore glossary,
        TranslationCache cache,
        Func<Segment, bool> selector,
        IProgress<TranslationProgress>? progress,
        CancellationToken ct, bool preview = false,
        Action<TranslationProject, TranslationCache, string>? checkpoint = null)
    {
        var legacy = checkpoint;
        Func<TranslationProject, TranslationCache, string, bool>? result = null;
        if (legacy is not null)
            result = (p, c, reason) => { legacy(p, c, reason); return true; };
        return RunAsyncCore(project, settings, glossary, cache, selector, progress, ct, preview, result);
    }

    /// <summary>
    /// 带保存结果语义的翻译入口：checkpoint 同步等待真实落盘并返回是否成功（false/抛异常均视为保存失败）。
    /// 周期或最终 checkpoint 失败时，RunAsync 在返回前抛 ProjectSaveFailedException；取消与保存失败同时发生时保存失败优先。
    /// 结果回调在线程池执行，允许回调同步等待 ProjectSaveQueue 写盘而不阻塞 UI 线程。
    /// </summary>
    public Task<int> RunAsync(
        TranslationProject project,
        AppSettings settings,
        GlossaryStore glossary,
        TranslationCache cache,
        Func<Segment, bool> selector,
        IProgress<TranslationProgress>? progress,
        CancellationToken ct,
        Func<TranslationProject, TranslationCache, string, bool>? checkpoint,
        bool preview = false)
        => RunAsyncCore(project, settings, glossary, cache, selector, progress, ct, preview, checkpoint);

    private async Task<int> RunAsyncCore(
        TranslationProject project,
        AppSettings settings,
        GlossaryStore glossary,
        TranslationCache cache,
        Func<Segment, bool> selector,
        IProgress<TranslationProgress>? progress,
        CancellationToken ct, bool preview,
        Func<TranslationProject, TranslationCache, string, bool>? checkpoint)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(cache);
        // 捕获进 lambda 之后，可空分析不再认前面的断言，这里换成明确的非空局部变量
        var gl = glossary ?? throw new ArgumentNullException(nameof(glossary));
        // P1-B：诊断状态按 run 重置（队列复用同一个 service 时，后一项不能带出前一项的提示/耗时）。
        UsedThinkingFallback = false;
        EscalatedTokens = 0;
        BudgetStopped = false;
        FallbackUsed = false;
        FallbackConfigured = false;
        FallbackSwitchCount = 0;
        PrimaryProviderId = settings.ProviderId ?? "";
        lock (_providerStatsGate) _servedProviderIds.Clear();
        ChunkTimings.Clear();
        Interlocked.Exchange(ref _runPromptTokens, 0);
        Interlocked.Exchange(ref _runCompletionTokens, 0);
        Interlocked.Exchange(ref _runTotalTokens, 0);
        Interlocked.Exchange(ref _runUsageResponses, 0);
        Interlocked.Exchange(ref _runTmHits, 0);
        using var budgetCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var runCt = budgetCts.Token;

        var targets = project.Segments.Where(selector).ToList();
        if (targets.Count == 0)
        {
            progress?.Report(new TranslationProgress { Done = 0, Total = 0, Message = "没有待翻译的条目" });
            return 0;
        }

        var provider = TranslationProviders.Create(settings.ProviderId);
        var providerSettings = settings.GetProvider(settings.ProviderId);
        // P1-B：预算预检下沉到服务层（试翻/外部/本机服务等都绕不过）；达到预算时不发任何请求。
        if (UsageLedger.IsBudgetReached(settings))
        {
            BudgetStopped = true;
            throw new OperationCanceledException("累计 token 已达到预算上限，已阻止继续翻译。");
        }
        // H4：主引擎 + 已授权/已配置的备用链（默认空链 = 旧行为完全不变）。
        var plan = ProviderFallback.BuildPlan(settings);
        FallbackConfigured = plan.Fallbacks.Count > 0;
        if (FallbackConfigured)
            Log.Info("翻译回退链：" + ProviderFallback.DescribePlan(plan));
        var ctx = new ProviderContext
        {
            Settings = providerSettings,
            Http = Http(settings.TimeoutSeconds),
            TimeoutSeconds = settings.TimeoutSeconds,
            // 关掉「启用术语表」时不要偷偷把术语塞进提示词
            GlossaryHint = settings.UseGlossary && glossary is not null ? glossary.Hint(project.GameId) : ""
        };

        int done = 0, failed = 0, lostTerms = 0, lostCodes = 0, refilledCodes = 0, enforcedTerms = 0, cleanedCount = 0;
        int total = targets.Count;
        var perRequestCap = settings.BatchOverride > 0 ? settings.BatchOverride : provider.MaxBatchSize;
        int batchSize = Math.Max(1, Math.Min(perRequestCap, 20));
        var gate = new SemaphoreSlim(Math.Max(1, settings.Concurrency));
        var saveLock = new object();
        int sinceSave = 0;
        var lastSaveAt = DateTime.UtcNow;

        progress?.Report(new TranslationProgress
        {
            Done = 0, Total = total,
            Message = $"使用 {provider.Name} 开始翻译" +
                      (FallbackConfigured ? $"（备用链：{string.Join(" → ", plan.Fallbacks.Select(f => TranslationProviders.NameOf(f.Id)))}）" : "")
        });

        var chunks = Chunk(targets, batchSize, providerSettings.MaxCharsPerRequest > 0 ? providerSettings.MaxCharsPerRequest : 2000, settings.ContextScope);

        var timings = new System.Collections.Concurrent.ConcurrentBag<ChunkTiming>();
        // 强制覆盖索引：一次批量只建一次（2000 条术语也不会拖慢）
        var enforceIndex = settings.GlossaryEnforce ? gl.BuildEnforceIndex(project.GameId) : null;
        var lastReportAt = 0L;
        void MaybeReport(int d, int tot, int f, string msg)
        {
            var now = Environment.TickCount64;
            var prev = Volatile.Read(ref lastReportAt);
            if (now - prev < 120) return;
            if (Interlocked.CompareExchange(ref lastReportAt, now, prev) != prev) return;
            progress?.Report(new TranslationProgress { Done = d, Total = tot, Failed = f, Message = msg });
        }
        int chunkCounter = 0;
        int totalChunks = chunks.Count;
        int saveFailed = 0;
        Exception? saveFailure = null;
        // P1-B：每个 chunk 完成后在服务层比较“历史累计 + 本轮已用”；达到预算就取消 linked token，
        // 不再依赖 UI Progress 回调（Post 到 UI 线程有延迟，试翻/外部/服务此前甚至没有该回调）。
        void CheckBudgetAfterUsage()
        {
            if (BudgetStopped || !UsageLedger.IsBudgetReached(settings, RunTotalTokens)) return;
            BudgetStopped = true;
            Log.Warn($"翻译达到 token 预算上限（累计 {UsageLedger.CumulativeTokens(settings, RunTotalTokens):N0} / {settings.UsageBudgetTokens:N0}），已停止后续请求");
            try { budgetCts.Cancel(); } catch { }
        }
        // 周期/最终保存串行执行，避免多个 chunk 同时触发 checkpoint 让快照/队列次序错乱。
        var saveGate = new SemaphoreSlim(1, 1);

        // 真实落盘并回报结果：结果回调放在线程池执行（回调内部可能同步等待后台保存队列），
        // 这样即使 RunAsync 从 UI 线程发起，checkpoint 也绝不会在 UI 线程同步阻塞。
        async Task<bool> SaveCheckpointAsync(string reason)
        {
            try
            {
                bool ok;
                if (checkpoint is not null)
                {
                    ok = await Task.Run(() => checkpoint(project, cache, reason)).ConfigureAwait(false);
                }
                else
                {
                    ok = await Task.Run(() =>
                    {
                        project.UpdatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds();
                        if (!Storage.ProjectStore.Save(project)) return false;
                        try { cache.Save(reason == "final"); } catch { }
                        return true;
                    }).ConfigureAwait(false);
                }
                if (!ok)
                {
                    saveFailure ??= new InvalidOperationException($"翻译检查点保存（{reason}）失败或被外部版本冲突拒绝");
                    Interlocked.Exchange(ref saveFailed, 1);
                    Log.Warn($"翻译检查点保存（{reason}）失败或被外部版本冲突拒绝：{project.GameId}");
                }
                return ok;
            }
            catch (Exception ex)
            {
                saveFailure ??= ex;
                Interlocked.Exchange(ref saveFailed, 1);
                Log.Warn($"翻译检查点保存（{reason}）异常：{ex.Message}");
                return false;
            }
        }

        var tasks = chunks.Select(async chunk =>
        {
            var chunkNo = System.Threading.Interlocked.Increment(ref chunkCounter);
            await gate.WaitAsync(runCt);
            var chunkSw = System.Diagnostics.Stopwatch.StartNew();
            bool passedBatchGate = false;
            try
            {
                // H5：暂停点——尚未开始处理的新批在这里等待“继续/取消”；在途批（含内部重试/回退）不受影响。
                if (BeforeBatchAsync is { } beforeBatch)
                {
                    await beforeBatch(runCt).ConfigureAwait(false);
                    passedBatchGate = true;
                    runCt.ThrowIfCancellationRequested();
                    // 暂停期间预算可能被其它途径耗尽（或用户调低了上限）：恢复后先按最新账本预检，禁止再发新批。
                    if (UsageLedger.IsBudgetReached(settings, RunTotalTokens))
                    {
                        BudgetStopped = true;
                        Log.Warn($"恢复后预检达到 token 预算上限（累计 {UsageLedger.CumulativeTokens(settings, RunTotalTokens):N0} / {settings.UsageBudgetTokens:N0}），已阻止后续请求");
                        try { budgetCts.Cancel(); } catch { }
                        throw new OperationCanceledException("累计 token 已达到预算上限，已阻止继续翻译。");
                    }
                }
                progress?.Report(new TranslationProgress
                {
                    Done = Volatile.Read(ref done), Total = total, Failed = Volatile.Read(ref failed),
                    Message = $"请求 {chunkNo}/{totalChunks} 出发（{chunk.Segments.Count} 条）"
                });
                runCt.ThrowIfCancellationRequested();
                var pending = new List<PendingItem>();

                foreach (var seg in chunk.Segments)
                {
                    // TM：只对待翻集合里的段落、在缓存查询之前做精确匹配；命中直接采用人工/导入译文并 continue，
                    // 不调用 provider、不累计 usage、不写机翻缓存、不对已含控制码的 TM 译文再做保护/清洗。
                    if (!preview && ForceProviderSegmentIds?.Contains(seg.Id) != true && MemoryStore is { } tmStore &&
                        tmStore.TryLookup(project.GameId, project.SourceLang, project.TargetLang, seg.Original, out var tmHit))
                    {
                        seg.Translated = tmHit.Translated;
                        seg.Failed = false;
                        seg.Error = "";
                        Interlocked.Increment(ref _runTmHits);
                        done++;
                        continue;
                    }
                    // 先保护控制码（\N[1] 之类），再保护术语：两者用不同的括号，互不干扰
                    var (step1, controlMap) = settings.ProtectControlCodes
                        ? ControlCodeGuard.Protect(seg.Original)
                        : (seg.Original, new Dictionary<string, string>());
                    var (protectedText, map) = settings.UseGlossary
                        ? gl.Protect(step1, project.GameId, countHits: !preview)
                        : (step1, new Dictionary<string, string>());
                    // 签名只看"这段实际命中了哪些术语/控制码"：改无关术语不会让整局缓存失效
                    var signatureMap = new Dictionary<string, string>(map);
                    foreach (var kv in controlMap) signatureMap.TryAdd(kv.Key, kv.Value);
                    var variant = settings.UseGlossary || settings.ProtectControlCodes
                        ? GlossaryStore.Signature(protectedText, signatureMap)
                        : "none";
                    var key = TranslationCache.Key(settings.ProviderId, project.SourceLang, project.TargetLang, variant, seg.Original);
                    if (!preview && settings.CacheEnabled && ForceProviderSegmentIds?.Contains(seg.Id) != true &&
                        cache.TryGet(key, out var hit) && !string.IsNullOrWhiteSpace(hit))
                    {
                        seg.Translated = hit;
                        seg.Failed = false;
                        seg.Error = "";
                        done++;
                        continue;
                    }
                    pending.Add(new PendingItem(seg, protectedText, map, controlMap, key));
                }

                if (pending.Count == 0)
                {
                    progress?.Report(new TranslationProgress { Done = done, Total = total, Failed = failed, Message = "命中缓存" });
                    return;
                }

                runCt.ThrowIfCancellationRequested();
                IReadOnlyList<string>? results = null;
                Exception? lastError = null;
                var servedProviderId = provider.Id;
                var servedProviderName = provider.Name;
                var servedByFallback = false;
                if (!FallbackConfigured)
                {
                    // 未配置回退：保持与 H4 之前完全一致的路径。
                    var chunkCtx = new ProviderContext
                    {
                        Settings = ctx.Settings, Http = ctx.Http, TimeoutSeconds = ctx.TimeoutSeconds,
                        GlossaryHint = ctx.GlossaryHint
                    };
                    try
                    {
                        (results, lastError) = await TranslatePendingAsync(provider, pending,
                            project.SourceLang, project.TargetLang, chunkCtx, chunk.Hint, settings.RetryCount, runCt);
                    }
                    finally
                    {
                        AccumulateUsage(chunkCtx);
                        CheckBudgetAfterUsage();
                    }
                }
                else
                {
                    // H4：按批切换引擎（不拆散同一批文本，保持风格一致）；每个候选各自受限重试，绝不循环回主引擎。
                    var candidates = new List<ProviderSettings>(plan.Fallbacks.Count + 1) { plan.Primary };
                    candidates.AddRange(plan.Fallbacks);
                    var failures = new List<string>();
                    for (int ci = 0; ci < candidates.Count; ci++)
                    {
                        var isFallback = ci > 0;
                        if (isFallback)
                        {
                            // 用户取消、预算熔断（linked CTS）都不再尝试下一个引擎。
                            if (BudgetStopped)
                                throw new OperationCanceledException("累计 token 已达到预算上限，已停止回退。");
                            runCt.ThrowIfCancellationRequested();
                            if (UsageLedger.IsBudgetReached(settings, RunTotalTokens))
                            {
                                BudgetStopped = true;
                                Log.Warn($"回退前达到 token 预算上限（累计 {UsageLedger.CumulativeTokens(settings, RunTotalTokens):N0} / {settings.UsageBudgetTokens:N0}），不再尝试下一个引擎");
                                try { budgetCts.Cancel(); } catch { }
                                throw new OperationCanceledException("累计 token 已达到预算上限，已停止回退。");
                            }
                        }
                        var cand = candidates[ci];
                        var candProvider = isFallback ? TranslationProviders.Create(cand.Id) : provider;
                        var candCtx = new ProviderContext
                        {
                            Settings = cand, Http = ctx.Http, TimeoutSeconds = ctx.TimeoutSeconds,
                            GlossaryHint = ctx.GlossaryHint
                        };
                        try
                        {
                            (results, lastError) = await TranslatePendingAsync(candProvider, pending,
                                project.SourceLang, project.TargetLang, candCtx, chunk.Hint, settings.RetryCount, runCt,
                                allowSplit: false);
                        }
                        finally
                        {
                            // 失败尝试只要拿到 usage 也照常计入本轮总账（不假记：没有 usage 就不计）。
                            AccumulateUsage(candCtx);
                            CheckBudgetAfterUsage();
                        }
                        if (results is not null && results.Count == pending.Count)
                        {
                            servedProviderId = cand.Id;
                            servedProviderName = candProvider.Name;
                            servedByFallback = isFallback;
                            break;
                        }
                        results = null;
                        var err = lastError ?? new TranslationException("返回条数不匹配", "count_mismatch");
                        lastError = err;
                        var role = isFallback ? $"备用引擎「{candProvider.Name}」" : $"主引擎「{candProvider.Name}」";
                        failures.Add($"{role}：{err.Message}");
                        Log.Warn($"请求 {chunkNo}（{pending.Count} 条）：{role}失败（{ProviderFallback.Classify(err, runCt)}）：{ProviderFallback.Brief(err)}");
                        if (ci >= candidates.Count - 1) break;
                        // 预算在 finally 里已熔断/用户已取消：留到下一轮循环顶部抛取消，绝不继续回退。
                        if (BudgetStopped || runCt.IsCancellationRequested) continue;
                        if (!ProviderFallback.CanFallback(err, runCt))
                        {
                            failures.Add($"（{ProviderFallback.NoFallbackReason(err)}，未尝试后续备用引擎）");
                            break;
                        }
                        progress?.Report(new TranslationProgress
                        {
                            Done = done, Total = total, Failed = failed,
                            Message = $"「{candProvider.Name}」不可用，正在尝试备用引擎「{TranslationProviders.NameOf(candidates[ci + 1].Id)}」"
                        });
                    }
                    if (results is not null)
                    {
                        lastError = null;
                        if (failures.Count > 0)
                            Log.Warn($"请求 {chunkNo}：已回退到「{servedProviderName}」（{string.Join("；", failures.Select(f => ProviderFallback.OneLine(f)))}）");
                    }
                    else
                    {
                        var text = failures.Count > 0 ? string.Join("\n", failures) : (lastError?.Message ?? "返回条数不匹配");
                        var kind = lastError is TranslationException te ? te.FailureKind : "";
                        var finish = lastError is TranslationException te2 ? te2.FinishReason : "";
                        lastError = new TranslationException(text, kind, finish);
                    }
                }
                if (results is not null && results.Count == pending.Count)
                    RecordServedProvider(servedProviderId, servedByFallback);
                if (results is null || results.Count != pending.Count)
                {
                    foreach (var p in pending)
                    {
                        p.Seg.Failed = true;
                        p.Seg.Error = lastError?.Message ?? "返回条数不匹配";
                        failed++;
                        done++;
                    }
                    progress?.Report(new TranslationProgress { Done = done, Total = total, Failed = failed, Message = lastError?.Message ?? "失败" });
                    return;
                }

                for (int i = 0; i < pending.Count; i++)
                {
                    var p = pending[i];
                    var text = results[i] ?? "";
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        p.Seg.Failed = true; p.Seg.Error = "返回空译文"; failed++;
                    }
                    else
                    {
                        var restoreResult = settings.UseGlossary
                            ? gl.RestoreDetailed(text, p.Map, project.GameId)
                            : null;
                        var restored = restoreResult?.Text ?? text;
                        if (restoreResult is { LostTerms.Count: > 0 })
                            Interlocked.Add(ref lostTerms, restoreResult.LostTerms.Count);
                        if (settings.ProtectControlCodes)
                        {
                            // 模型把控制码弄丢时，按它在原文里的相对位置补回去（宁可位置略偏也不能丢）
                            var (codeFixed, lostCodeList, refilled) =
                                ControlCodeGuard.RestoreWithRefill(restored, p.ControlMap, p.ProtectedText);
                            restored = codeFixed;
                            if (lostCodeList.Count > 0)
                            {
                                Interlocked.Add(ref lostCodes, lostCodeList.Count);
                                Interlocked.Add(ref refilledCodes, refilled.Count);
                            }
                        }
                        // 术语强制覆盖：译文里还留着术语原文就换成术语译文（保护占位符管不到的情况）
                        if (settings.GlossaryEnforce)
                        {
                            var enforced = gl.EnforceWith(enforceIndex!, restored, out var replacedCount);
                            if (replacedCount > 0)
                            {
                                restored = enforced;
                                Interlocked.Add(ref enforcedTerms, replacedCount);
                            }
                        }
                        // 小模型常把格式垃圾（引号/方括号包裹、/no_think 尾巴、残缺控制码）抄进译文，
                        // 落库前统一剥掉；清空或清成原文时放弃清洗（宁可留脏也不丢内容）。
                        var (cleanText, cleanChanges) = TranslationSanitizer.Sanitize(restored, p.Seg.Original);
                        if (cleanChanges.Count > 0)
                        {
                            restored = cleanText;
                            Interlocked.Increment(ref cleanedCount);
                        }
                        // M1：动态模板译文占位符必须与原文一致；不合法拒绝写入（不污染工程/缓存），标 Failed 可重试。
                        if (string.Equals(p.Seg.Kind, "runtime-template", StringComparison.OrdinalIgnoreCase)
                            && !TemplatePlaceholderGuard.IsValid(p.Seg.Original, restored))
                        {
                            p.Seg.Failed = true;
                            p.Seg.Error = "动态模板译文占位符缺失、重复或编号不一致，已拒绝写入（请重试）";
                            failed++;
                            done++;
                            MaybeReport(done, total, failed, servedByFallback ? $"{servedProviderName}（回退）" : provider.Name);
                            continue;
                        }
                        p.Seg.Translated = restored;
                        p.Seg.Failed = false;
                        p.Seg.Error = "";
                        if (!preview && settings.CacheEnabled) cache.Set(p.CacheKey, restored);
                    }
                    done++;
                    MaybeReport(done, total, failed, servedByFallback ? $"{servedProviderName}（回退）" : provider.Name);
                }
                progress?.Report(new TranslationProgress { Done = done, Total = total, Failed = failed, Message = servedByFallback ? $"{servedProviderName}（回退）" : provider.Name });
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                foreach (var seg in chunk.Segments)
                {
                    if (!seg.HasTranslation) { seg.Failed = true; seg.Error = ex.Message; failed++; done++; }
                }
                progress?.Report(new TranslationProgress { Done = done, Total = total, Failed = failed, Message = ex.Message });
            }
            finally
            {
                chunkSw.Stop();
                var timing = new ChunkTiming
                {
                    Index = chunkNo, Count = chunk.Segments.Count,
                    Ms = chunkSw.ElapsedMilliseconds, Hint = chunk.Hint
                };
                timings.Add(timing);
                Log.Info($"请求 {timing.Index}/{totalChunks}：{timing.Count} 条 / {timing.SecondsText} / " +
                         $"{timing.Scope}（累计 {Volatile.Read(ref done)}/{total}）");
                gate.Release();
                bool checkpointDue;
                lock (saveLock)
                {
                    var nowSave = DateTime.UtcNow;
                    checkpointDue = !preview && (++sinceSave >= SaveEveryChunks || nowSave - lastSaveAt >= SaveEvery);
                    if (checkpointDue)
                    {
                        sinceSave = 0;
                        lastSaveAt = nowSave;
                    }
                }
                if (checkpointDue)
                {
                    await saveGate.WaitAsync().ConfigureAwait(false);
                    try { await SaveCheckpointAsync("periodic").ConfigureAwait(false); }
                    finally { saveGate.Release(); }
                }
                // H5：结果/缓存/耗时全部写完后通知“本批已收尾”；暂停中且无在途批时会触发调用方落盘。
                if (passedBatchGate)
                {
                    try { AfterBatch?.Invoke(); }
                    catch (Exception ex) { Log.Warn("翻译批次结束回调异常：" + ex.Message); }
                }
            }
        });

        Exception? runError = null;
        try
        {
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // 先记住中断/取消原因，等最终保存完成后再统一决定抛哪个异常：取消 + 保存失败时保存失败优先。
            runError = ex;
            Log.Warn($"翻译中断（{ex.GetType().Name}：{ex.Message}），正在保存当前进度");
        }

        // 最终 checkpoint 无论成功、失败还是取消都必须执行并等待真实结果；保存失败不再被取消异常掩盖。
        if (!preview)
        {
            await saveGate.WaitAsync().ConfigureAwait(false);
            try { await SaveCheckpointAsync("final").ConfigureAwait(false); }
            finally { saveGate.Release(); }
        }

        if (Volatile.Read(ref saveFailed) != 0)
            throw new ProjectSaveFailedException(project.GameId, saveFailure);
        if (runError is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(runError).Throw();
        // 每个请求的耗时按顺序收好，慢的排前面方便定位
        ChunkTimings.Clear();
        ChunkTimings.AddRange(timings.OrderBy(t => t.Index));
        if (ChunkTimings.Count > 0)
        {
            var avg = ChunkTimings.Average(t => t.Ms);
            Log.Info($"请求统计：{ChunkTimings.Count} 个请求，平均 {avg/1000.0:0.0}s，最长 {timings.Max(t => t.Ms)/1000.0:0.0}s，" +
                     $"总字符 {targets.Sum(t => t.Original.Length)}");
            foreach (var t in ChunkTimings.OrderByDescending(t => t.Ms).Take(20))
                Log.Info($"  {t.Display}");
        }
        var problems = new List<string>();
        if (lostTerms > 0) problems.Add($"{lostTerms} 处术语占位符被改坏（已用原文兜底）");
        if (lostCodes > 0) problems.Add($"{lostCodes} 处控制码被模型丢失，已按原位置回填 {refilledCodes} 处（建议抽查）");
        if (enforcedTerms > 0) problems.Add($"{enforcedTerms} 处术语按术语表强制覆盖");
        if (UsedThinkingFallback)
            problems.Add("模型默认带思考（正文为空），已自动改用 /no_think；建议在设置里勾上「关闭思考」");
        if (EscalatedTokens > 0)
            problems.Add($"输出被思考内容吃光，已自动把 max_tokens 提到 {EscalatedTokens}（建议在设置里直接设为该值，或换非思考模型）");
        if (FallbackUsed)
        {
            string servedText;
            lock (_providerStatsGate) servedText = string.Join("、", _servedProviderIds.Select(id => TranslationProviders.NameOf(id)));
            problems.Add($"主引擎「{provider.Name}」部分请求失败，已自动回退（{FallbackSwitchCount} 个请求由：{servedText} 完成）");
        }
        var finishMessage = problems.Count == 0 ? "翻译完成" : "翻译完成（" + string.Join("；", problems) + "）";
        progress?.Report(new TranslationProgress { Done = done, Total = total, Failed = failed, Message = finishMessage });
        Log.Info($"翻译任务结束：{done}/{total} 条，失败 {failed}" + (lostTerms > 0 ? $"，术语占位符丢失 {lostTerms} 处" : "")
                 + (FallbackUsed ? $"，回退 {FallbackSwitchCount} 个请求（服务引擎：{string.Join("、", ServedProviderIds)}）" : ""));
        return done;
    }

    /// <summary>给 UI/测试用：预览上下文分组结果（每批多少条、是否带上下文提示）。</summary>
    public static List<(int Count, string? Hint)> PreviewChunks(
        IEnumerable<Segment> segments, int batchSize, int maxChars, bool useContext)
        => PreviewChunks(segments, batchSize, maxChars, useContext ? "event" : "off");

    /// <summary>按上下文范围预览分组：off / event / map。</summary>
    public static List<(int Count, string? Hint)> PreviewChunks(
        IEnumerable<Segment> segments, int batchSize, int maxChars, string scope)
        => Chunk(segments.ToList(), batchSize, maxChars, scope)
            .Select(c => (c.Segments.Count, c.Hint)).ToList();
    private sealed record PendingItem(Segment Seg, string ProtectedText, Dictionary<string, string> Map,
        Dictionary<string, string> ControlMap, string CacheKey);

    /// <summary>批量翻译；整批失败时自动二分重试，避免一个长请求报废整张地图。</summary>
    private async Task<(IReadOnlyList<string>? results, Exception? error)> TranslatePendingAsync(
        ITranslationProvider provider, List<PendingItem> pending, string source, string target,
        ProviderContext ctx, string? hint, int retries, CancellationToken ct, bool allowSplit = true)
    {
        // 自动关思考 / 放大 max_tokens 重试会克隆上下文；无论成功、失败还是取消，
        // 都把克隆里累计的全部 usage 回写到调用方的 chunkCtx（重试用完即写，避免丢最终响应）。
        var rootContext = ctx;
        try
        {
            Exception? lastError = null;
            // F-31：与 GUI/估算保持一致，旧配置或脚本写入的 RetryCount 最多生效 10 次（负值按 0）。
            var retryLimit = Math.Clamp(retries, 0, 10);
            for (int attempt = 0; attempt <= retryLimit; attempt++)
            {
                try
                {
                    var r = await provider.TranslateBatchAsync(pending.Select(p => p.ProtectedText).ToList(),
                        source, target, ctx, ct, hint);
                    return (r, null);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    lastError = ex;
                    // H4：认证/额度/请求配置类错误重试无意义，立即结束本引擎（交给上层决定是否回退；这类错误不回退）。
                    if (!ProviderFallback.IsRetryable(ex, ct)) break;
                    // 模型在思考、正文为空：这类模型每批 1 条还行，一批多条直接报废。
                    // 自动用 /no_think 再试一次，用户不用去改设置。
                    if (!ctx.Settings.DisableThinking && IsThinkingOnlyError(ex))
                    {
                        var quiet = WithoutThinking(ctx);
                        try
                        {
                            try
                            {
                                var r2 = await provider.TranslateBatchAsync(pending.Select(p => p.ProtectedText).ToList(),
                                    source, target, quiet, ct, hint);
                                UsedThinkingFallback = true;
                                Log.Warn("模型只输出思考内容，已自动改用 /no_think 重试（这批 " + pending.Count + " 条）");
                                ctx = quiet;
                                return (r2, null);
                            }
                            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                            catch (Exception ex2) { lastError = ex2; }
                        }
                        finally { ctx.ReplaceAccumulatedFrom(quiet); }
                    }
                    // 思考模型：思考内容把 max_tokens 吃光 → 加大输出额度再试（每批 8 条比 1 条更容易撞上）
                    if (LooksTruncated(ex))
                    {
                        var current = ctx.Settings.MaxTokens <= 0 ? 1024 : ctx.Settings.MaxTokens;
                        var bigger = Math.Min(8192, Math.Max(2048, current * 2));
                        if (bigger > current)
                        {
                            var roomy = WithMoreTokens(ctx, bigger);
                            try
                            {
                                try
                                {
                                    var r3 = await provider.TranslateBatchAsync(pending.Select(p => p.ProtectedText).ToList(),
                                        source, target, roomy, ct, hint);
                                    EscalatedTokens = bigger;
                                    ctx = roomy;
                                    Log.Warn($"输出被截断，已自动把 max_tokens 提到 {bigger} 重试（这批 {pending.Count} 条）");
                                    return (r3, null);
                                }
                                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                                catch (Exception ex3) { lastError = ex3; }
                            }
                            finally { ctx.ReplaceAccumulatedFrom(roomy); }
                            // 保留原有行为：放大额度重试仍失败后，后续普通重试继续使用更大的 max_tokens。
                            ctx = WithMoreTokens(ctx, bigger);
                        }
                    }
                    if (!ProviderFallback.IsRetryable(lastError, ct)) break;
                    if (attempt < retryLimit) await Task.Delay(400 * (attempt + 1), ct);
                }
            }

            if (allowSplit && pending.Count > 1 && lastError is not null && ProviderFallback.IsRetryable(lastError, ct))
            {
                var mid = pending.Count / 2;
                var (left, leftError) = await TranslatePendingAsync(provider, pending.Take(mid).ToList(),
                    source, target, ctx, hint, 0, ct);
                if (left is null) return (null, leftError);
                var (right, rightError) = await TranslatePendingAsync(provider, pending.Skip(mid).ToList(),
                    source, target, ctx, hint, 0, ct);
                if (right is null) return (null, rightError);
                return (left.Concat(right).ToList(), null);
            }
            return (null, lastError);
        }
        finally { rootContext.ReplaceAccumulatedFrom(ctx); }
    }
    private sealed class ChunkItem
    {
        public List<Segment> Segments { get; } = new();
        public string? Hint { get; set; }
    }

    /// <summary>同一事件/同一页的连续文本共用一个上下文 key；其它文本各自独立。</summary>
    private static string ContextKey(Segment s)
    {
        var idx = s.Locator.IndexOf(".list[", StringComparison.Ordinal);
        if (idx > 0) return s.File + "|" + s.Locator[..idx];
        return s.File + "|#" + s.Id;
    }

    private static List<ChunkItem> Chunk(List<Segment> items, int batchSize, int maxChars, string scope)
    {
        var result = new List<ChunkItem>();
        var useContext = scope is "event" or "map" or "file";

        IEnumerable<List<Segment>> groups;
        if (scope == "map")
        {
            // 整张地图：同一文件按原顺序整组；地图模式放宽批次与字符上限
            groups = items.GroupBy(s => s.File).Select(g => g.ToList());
            batchSize = Math.Max(batchSize, 24);
            maxChars = Math.Max(maxChars, 6000);
        }
        else if (scope == "file")
        {
            // 整包：一份数据文件一个请求（文件太大时按字符上限再切），让模型一次看到整段剧情
            groups = items.GroupBy(s => s.File).Select(g => g.ToList());
            batchSize = Math.Max(batchSize, 400);
            maxChars = Math.Max(maxChars, 24000);
        }
        else if (scope == "event")
        {
            groups = items.GroupBy(ContextKey).Select(g => g.ToList());
        }
        else
        {
            groups = new[] { items.ToList() };
        }

        foreach (var group in groups)
        {
            var current = new List<Segment>();
            int chars = 0;
            foreach (var seg in group)
            {
                var len = seg.Original.Length;
                if (current.Count > 0 && (current.Count >= batchSize || chars + len > maxChars))
                {
                    result.Add(MakeChunk(current, useContext, scope));
                    current = new List<Segment>();
                    chars = 0;
                }
                current.Add(seg);
                chars += len;
            }
            if (current.Count > 0) result.Add(MakeChunk(current, useContext, scope));
        }
        return Coalesce(result, batchSize, maxChars, scope is "file" or "map");
    }

    /// <summary>
    /// 把过小的相邻分组合并成一批：名字/说明类条目往往每条自成一个事件组，
    /// 不合并就会变成"一条一个请求"，请求数暴涨、速度被拖死。
    /// </summary>
    private static List<ChunkItem> Coalesce(List<ChunkItem> raw, int batchSize, int maxChars, bool sameFileOnly)
    {
        var merged = new List<ChunkItem>();
        foreach (var chunk in raw)
        {
            if (merged.Count > 0)
            {
                var last = merged[^1];
                var sameFile = string.Equals(last.Segments[0].File, chunk.Segments[0].File,
                    StringComparison.OrdinalIgnoreCase);
                var count = last.Segments.Count + chunk.Segments.Count;
                var chars = last.Segments.Sum(s => s.Original.Length) + chunk.Segments.Sum(s => s.Original.Length);
                // 只合并"没有上下文提示"的小组（名字/说明这类每条自成一组），
                // 真正的场景段落（有 Hint）保持独立，别把事件边界揉掉
                var bothNeutral = last.Hint is null && chunk.Hint is null;
                if (bothNeutral && (!sameFileOnly || sameFile) && count <= batchSize && chars <= maxChars)
                {
                    last.Segments.AddRange(chunk.Segments);
                    continue;
                }
            }
            merged.Add(chunk);
        }
        return merged;
    }

    private static ChunkItem MakeChunk(List<Segment> segments, bool useContext, string scope)
    {
        var chunk = new ChunkItem();
        chunk.Segments.AddRange(segments);
        if (useContext && segments.Count > 1)
        {
            chunk.Hint = scope switch
            {
                "file" =>
                    $"以下 {segments.Count} 行来自同一份数据文件（{segments[0].File}），按游戏内出现顺序排列；" +
                    "它们属于同一段剧情/同一批数据，请保持上下文连贯、人称/称呼/术语一致，并按原顺序逐行输出。",
                "map" =>
                    $"以下 {segments.Count} 行来自同一张地图（{segments[0].File}），已按游戏内出现顺序排列；" +
                    "请保持上下文连贯、人称/称呼/术语一致，并按原顺序逐行输出。",
                _ =>
                    $"以下 {segments.Count} 行是同一事件/同一场景里的连续文本，请保持人称、语气、称呼与术语一致，按原顺序输出。"
            };
        }
        return chunk;
    }
}
