using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GTBox.Core.Models;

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

    // 上次保存时的译文快照：用来发现"改了哪条译文"，并把旧译法记进 History
    private readonly Dictionary<GlossaryEntry, string> _snapshot = new();

    private void ResetSnapshot()
    {
        _snapshot.Clear();
        foreach (var e in Entries) _snapshot[e] = e.Target;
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
        lock (_gate)
        {
            try
            {
                var path = AppPaths.GlossaryFile;
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var acquired = TranslationFileIo.RunLocked("Glossary", path, () =>
                {
                    // 写前若磁盘文件损坏（例如 Load 之后被外部改坏），先留档；留档失败就放弃覆盖，绝不丢证据。
                    if (File.Exists(path))
                    {
                        string? bad = null;
                        try { ReadEntries(path); }
                        catch (Exception ex) { bad = ex.Message; }
                        if (bad is not null && QuarantineCorrupt(path, "保存前发现损坏：" + bad) is null)
                            throw new IOException("术语表损坏且留档失败，保留原文件不覆盖");
                    }

                    // 先记历史：谁改了译文，旧译法存进去（最多留 5 条）
                    var now = DateTimeOffset.Now.ToUnixTimeMilliseconds();
                    foreach (var e in Entries)
                    {
                        if (_snapshot.TryGetValue(e, out var old) && old != e.Target && !string.IsNullOrWhiteSpace(old))
                        {
                            e.History.RemoveAll(h => h.OldTarget == e.Target);   // 改回来了就不留重复
                            e.History.Add(new GlossaryHistoryItem { OldTarget = old, ChangedAt = now });
                            while (e.History.Count > 5) e.History.RemoveAt(0);
                            Log.Info($"术语「{e.Source}」译文改动：{old} → {e.Target}（旧译法已记录，可用于替换已有译文）");
                        }
                        _snapshot[e] = e.Target;
                    }

                    var json = JsonSerializer.Serialize(Entries, Options);
                    TranslationFileIo.WriteTextAtomic(path, json, backupOld: true);
                });
                if (!acquired) Log.Warn("保存术语表失败：等待其他 GTBox 进程释放术语表文件锁超时");
            }
            catch (Exception ex) { Log.Warn("保存术语表失败：" + ex.Message); }
        }
    }

    public IReadOnlyList<GlossaryEntry> ActiveFor(string? gameId) => Entries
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
        foreach (var e in Entries.Where(e => e.Enabled && !string.IsNullOrWhiteSpace(e.Target)))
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

    public int Count { get { lock (_gate) return _map.Count; } }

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
            var path = AppPaths.CacheFile;
            if (!File.Exists(path)) return;   // 首次运行：保持内存现状（新实例为空）
            bool acquired;
            try
            {
                acquired = TranslationFileIo.RunLocked("Cache", path, () =>
                {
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
    }

    public void Save(bool force = false)
    {
        lock (_gate)
        {
            if (!_dirty && !force) return;
            if (!force && (DateTime.UtcNow - _lastSave).TotalSeconds < 5) return;
            try
            {
                var path = AppPaths.CacheFile;
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                // GUI 与 CLI 共用同一缓存文件：命名互斥锁内“读磁盘最新有效表 → 按 key 合并 → 原子替换”。
                var acquired = TranslationFileIo.RunLocked("Cache", path, () =>
                {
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
            _map.Clear();
            _pendingWrites.Clear();
            _dirty = false;
            try
            {
                // Clear 是显式清空：删除缓存文件，不能走合并保存（否则刚清掉的内存会被磁盘旧条目补回来）。
                var path = AppPaths.CacheFile;
                var acquired = TranslationFileIo.RunLocked("Cache", path, () =>
                {
                    if (File.Exists(path)) File.Delete(path);
                });
                if (!acquired)
                {
                    _dirty = true;
                    Log.Warn("清空翻译缓存失败：等待其他 GTBox 进程释放翻译缓存文件锁超时");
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
        lock (_gate) return _map.TryGetValue(key, out value!);
    }

    public void Set(string key, string value)
    {
        lock (_gate)
        {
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

    public TranslationService() { }

    /// <summary>自测/宿主注入用：复用给定 HttpClient（生产默认按设置自行创建）。</summary>
    internal TranslationService(HttpClient http) { _http = http; }

    /// <summary>本次运行里每个请求的耗时（按请求顺序）。</summary>
    public List<ChunkTiming> ChunkTimings { get; } = new();

    /// <summary>本次运行是否因为模型只吐思考内容而自动改用 /no_think 重试过。</summary>
    public bool UsedThinkingFallback { get; private set; }

    /// <summary>本次运行是否自动放大过 max_tokens（思考模型把额度吃光时）。</summary>
    public int EscalatedTokens { get; private set; }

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
        Interlocked.Exchange(ref _runPromptTokens, 0);
        Interlocked.Exchange(ref _runCompletionTokens, 0);
        Interlocked.Exchange(ref _runTotalTokens, 0);
        Interlocked.Exchange(ref _runUsageResponses, 0);

        var targets = project.Segments.Where(selector).ToList();
        if (targets.Count == 0)
        {
            progress?.Report(new TranslationProgress { Done = 0, Total = 0, Message = "没有待翻译的条目" });
            return 0;
        }

        var provider = TranslationProviders.Create(settings.ProviderId);
        var providerSettings = settings.GetProvider(settings.ProviderId);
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

        progress?.Report(new TranslationProgress { Done = 0, Total = total, Message = $"使用 {provider.Name} 开始翻译" });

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
            await gate.WaitAsync(ct);
            var chunkSw = System.Diagnostics.Stopwatch.StartNew();
            progress?.Report(new TranslationProgress
            {
                Done = Volatile.Read(ref done), Total = total, Failed = Volatile.Read(ref failed),
                Message = $"请求 {chunkNo}/{totalChunks} 出发（{chunk.Segments.Count} 条）"
            });
            try
            {
                ct.ThrowIfCancellationRequested();
                var pending = new List<PendingItem>();

                foreach (var seg in chunk.Segments)
                {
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
                    if (!preview && settings.CacheEnabled && cache.TryGet(key, out var hit) && !string.IsNullOrWhiteSpace(hit))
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

                var chunkCtx = new ProviderContext
                {
                    Settings = ctx.Settings, Http = ctx.Http, TimeoutSeconds = ctx.TimeoutSeconds,
                    GlossaryHint = ctx.GlossaryHint
                };
                IReadOnlyList<string>? results;
                Exception? lastError;
                try
                {
                    (results, lastError) = await TranslatePendingAsync(provider, pending,
                        project.SourceLang, project.TargetLang, chunkCtx, chunk.Hint, settings.RetryCount, ct);
                }
                finally { AccumulateUsage(chunkCtx); }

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
                        p.Seg.Translated = restored;
                        p.Seg.Failed = false;
                        p.Seg.Error = "";
                        if (!preview && settings.CacheEnabled) cache.Set(p.CacheKey, restored);
                    }
                    done++;
                    MaybeReport(done, total, failed, provider.Name);
                }
                progress?.Report(new TranslationProgress { Done = done, Total = total, Failed = failed, Message = provider.Name });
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
        var finishMessage = problems.Count == 0 ? "翻译完成" : "翻译完成（" + string.Join("；", problems) + "）";
        progress?.Report(new TranslationProgress { Done = done, Total = total, Failed = failed, Message = finishMessage });
        Log.Info($"翻译任务结束：{done}/{total} 条，失败 {failed}" + (lostTerms > 0 ? $"，术语占位符丢失 {lostTerms} 处" : ""));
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
        ProviderContext ctx, string? hint, int retries, CancellationToken ct)
    {
        // 自动关思考 / 放大 max_tokens 重试会克隆上下文；无论成功、失败还是取消，
        // 都把克隆里累计的全部 usage 回写到调用方的 chunkCtx（重试用完即写，避免丢最终响应）。
        var rootContext = ctx;
        try
        {
            Exception? lastError = null;
            for (int attempt = 0; attempt <= Math.Max(0, retries); attempt++)
            {
                try
                {
                    var r = await provider.TranslateBatchAsync(pending.Select(p => p.ProtectedText).ToList(),
                        source, target, ctx, ct, hint);
                    return (r, null);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    lastError = ex;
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
                            catch (OperationCanceledException) { throw; }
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
                                catch (OperationCanceledException) { throw; }
                                catch (Exception ex3) { lastError = ex3; }
                            }
                            finally { ctx.ReplaceAccumulatedFrom(roomy); }
                            // 保留原有行为：放大额度重试仍失败后，后续普通重试继续使用更大的 max_tokens。
                            ctx = WithMoreTokens(ctx, bigger);
                        }
                    }
                    if (attempt < retries) await Task.Delay(400 * (attempt + 1), ct);
                }
            }

            if (pending.Count > 1)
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
