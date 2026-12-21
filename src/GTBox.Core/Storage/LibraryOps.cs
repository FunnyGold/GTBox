using System.IO;
using System.Text.RegularExpressions;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.Core.Storage;

/// <summary>批量加入的一次性结果统计（保持 AddFound 返回“真正新增数”的旧语义）。</summary>
public sealed class AddFoundReport
{
    /// <summary>真正新增的条目数（AddFound 的返回值）。</summary>
    public int Added { get; set; }
    /// <summary>命中原失效旧条目并原地重连（保留原 Id）的数量，不计入 Added。</summary>
    public int Relinked { get; set; }
    /// <summary>已有/歧义/无效而跳过的探测结果数。</summary>
    public int Skipped { get; set; }
    public List<string> Lines { get; } = new();
}

/// <summary>
/// 游戏库的纯逻辑操作（不碰磁盘，方便自测）：
/// 批量加入、失效条目重连。
/// </summary>
public static class LibraryOps
{
    private static readonly string[] HostStems =
    {
        "game", "game_x64", "game64", "game_x86", "nw", "start", "launch", "launcher"
    };

    // 旧 RootDir 叶子名/新目录叶子名若是这些包装/通用名，不能拿来做“目录名+exe名”匹配依据（否则所有 Game\Game.exe 都会互配）。
    private static readonly HashSet<string> GenericDirectoryLeaves = new(StringComparer.OrdinalIgnoreCase)
    {
        "game", "games", "nw", "start", "launch", "launcher", "build", "dist", "release", "debug",
        "win", "windows", "win32", "win64", "pc", "x64", "x86", "bin", "app", "main", "data", "content", "files"
    };

    /// <summary>条目路径是否失效。</summary>
    public static bool IsBroken(GameEntry g) =>
        string.IsNullOrWhiteSpace(g.ExePath) || !File.Exists(g.ExePath);

    /// <summary>
    /// 把探测结果加入库。已有同 Id/同有效目录的条目跳过（不改旧条目 Id/标题）；
    /// 若某条失效旧条目能被唯一、保守地匹配到本次探测结果，则原地重连它（保留原 Id/标题，不新增重复条目）。
    /// 返回实际新增数；重连数见 <paramref name="report"/>。dryRun 只统计/记录不修改内存。
    /// </summary>
    public static int AddFound(List<GameEntry> games, IEnumerable<DetectedEngine> found,
        AddFoundReport? report = null, Action<string>? log = null, bool dryRun = false)
    {
        report ??= new AddFoundReport();
        var pool = found
            .Where(f => !string.IsNullOrEmpty(f.ExePath) && File.Exists(f.ExePath))
            .ToList();
        var ordered = new List<DetectedEngine>();
        var seenRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in pool)
        {
            var root = DetectedRoot(f);
            if (seenRoots.Add(root)) ordered.Add(f);
        }

        // 失效旧条目 → 本次扫描池中的唯一匹配（按保守分级）。多个旧条目指向同一候选视为歧义，不自动合并。
        var adoptMap = new Dictionary<DetectedEngine, List<GameEntry>>();
        foreach (var g in games.Where(IsBroken))
        {
            var m = FindBestMatch(g, ordered);
            if (m.Candidate is null) continue;
            if (!adoptMap.TryGetValue(m.Candidate, out var list))
            {
                list = new List<GameEntry>();
                adoptMap[m.Candidate] = list;
            }
            list.Add(g);
        }

        foreach (var det in ordered)
        {
            if (string.IsNullOrEmpty(det.ExePath) || !File.Exists(det.ExePath)) { report.Skipped++; continue; }
            var exe = NormalizePath(det.ExePath);
            var root = NormalizePath(DetectedRoot(det));
            var id = LibraryStore.ComputeId(exe);

            // 已有同 Id（exe 路径相同）或同有效目录的条目：跳过，不动旧条目的标题/Id。
            var existingValid = games.Any(g => g.Id == id)
                || games.Any(g => PathEquals(g.RootDir, root) && !IsBroken(g));
            if (existingValid) { report.Skipped++; continue; }

            if (adoptMap.TryGetValue(det, out var owners))
            {
                if (owners.Count != 1)
                {
                    var msg = $"  跳过（{owners.Count} 个失效旧条目都只能保守匹配到同一新位置，歧义）：{root}";
                    report.Lines.Add(msg);
                    log?.Invoke(msg);
                    report.Skipped++;
                    continue;
                }
                var old = owners[0];
                // 若旧条目 Id 已被另一条占用，则不再替换，按跳过处理（避免制造重复 Id）。
                if (games.Any(g => !ReferenceEquals(g, old) && g.Id == old.Id)) { report.Skipped++; continue; }
                var line = $"  重连旧条目（保留 Id）：{old.Title} → {root}";
                report.Lines.Add(line);
                log?.Invoke(line);
                if (!dryRun)
                {
                    old.ExePath = exe;
                    old.RootDir = root;
                    old.EngineId = det.EngineId;
                    old.EngineName = det.EngineName;
                    if (string.IsNullOrWhiteSpace(old.Title)) old.Title = det.Title;
                }
                report.Relinked++;
                continue;
            }

            if (games.Any(g => PathEquals(g.RootDir, root))) { report.Skipped++; continue; }
            if (!dryRun)
            {
                games.Add(new GameEntry
                {
                    Id = id,
                    ExePath = exe,
                    RootDir = root,
                    EngineId = det.EngineId,
                    EngineName = det.EngineName,
                    Title = string.IsNullOrWhiteSpace(det.Title) ? Path.GetFileName(root) : det.Title
                });
            }
            report.Added++;
        }
        return report.Added;
    }

    /// <summary>
    /// 把失效条目重新指到新路径（**保留原 Id 与原标题**，翻译项目和备份都还挂着）。
    /// 保守分级匹配（每级都必须唯一，歧义/短名一律跳过）：
    ///   1) 归一化标题（去 [..] 前缀/空白/大小写）完全相等；
    ///   2) 同引擎且归一化标题互相包含（较短键至少4字符）；
    ///   3) 同引擎 + exe 文件名相同 + 旧目录叶子名与新目录/标题/叶子名相同或包含；
    ///   4) 同引擎 + 旧 exe 文件名是唯一的具体名（非 Game.exe/nw.exe 等通用宿主名）；
    ///   5) 旧 RootDir 与新 RootDir 存在包含关系（整个旧目录被套进新包装/或旧目录内下钻），且只匹配到唯一候选。
    /// </summary>
    public static int Relink(List<GameEntry> games, IEnumerable<DetectedEngine> found,
        Action<string>? log = null, bool dryRun = false)
    {
        var pool = found.Where(f => !string.IsNullOrEmpty(f.ExePath) && File.Exists(f.ExePath)).ToList();
        var relinked = 0;
        foreach (var g in games.Where(IsBroken))
        {
            var key = NormalizeTitle(g.Title);
            if (key.Length < 4 && NormalizePath(g.RootDir).Length == 0)
            {
                log?.Invoke($"  跳过（标题太短且无旧目录，无法可靠匹配）：{g.Title}");
                continue;
            }
            var m = FindBestMatch(g, pool);
            if (m.Candidate is null)
            {
                log?.Invoke(m.AmbiguousCount > 0
                    ? $"  匹配到 {m.AmbiguousCount} 个（歧义，跳过）：{g.Title}"
                    : $"  找不到：{g.Title}");
                continue;
            }
            var c = m.Candidate;
            log?.Invoke($"  {(dryRun ? "[预览] " : "")}{g.Title} → {NormalizePath(DetectedRoot(c))}（{m.Reason}）");
            if (!dryRun)
            {
                g.ExePath = NormalizePath(c.ExePath);
                g.RootDir = NormalizePath(DetectedRoot(c));
                g.EngineId = c.EngineId;
                g.EngineName = c.EngineName;
                if (string.IsNullOrWhiteSpace(g.Title)) g.Title = c.Title;
            }
            relinked++;
            pool.Remove(c);
        }
        return relinked;
    }

    /// <summary>对一条旧记录在候选池中按最严格等级找唯一匹配。</summary>
    private static (DetectedEngine? Candidate, string Reason, int AmbiguousCount) FindBestMatch(
        GameEntry g, List<DetectedEngine> pool)
    {
        var byLevel = new List<DetectedEngine>[6];
        for (int i = 0; i < byLevel.Length; i++) byLevel[i] = new List<DetectedEngine>();
        foreach (var f in pool)
        {
            var lv = MatchLevel(g, f);
            if (lv is >= 1 and <= 5) byLevel[lv].Add(f);
        }
        for (int lv = 1; lv <= 5; lv++)
        {
            if (byLevel[lv].Count == 0) continue;
            if (byLevel[lv].Count == 1) return (byLevel[lv][0], LevelReason(lv), 0);
            return (null, "", byLevel[lv].Count);
        }
        return (null, "", 0);
    }

    private static string LevelReason(int level) => level switch
    {
        1 => "标题完全匹配",
        2 => "标题包含且同引擎",
        3 => "目录名+exe名匹配",
        4 => "唯一具体 exe 名且同引擎",
        5 => "旧 RootDir 路径关系",
        _ => ""
    };

    /// <summary>返回旧条目与候选探测结果的最强匹配等级（1 最强，0 不匹配）。保守：每一步都要求一定长度/唯一性由调用方处理。</summary>
    private static int MatchLevel(GameEntry g, DetectedEngine f)
    {
        if (string.IsNullOrWhiteSpace(f.ExePath) || !File.Exists(f.ExePath)) return 0;
        var gk = NormalizeTitle(g.Title);
        var fk = NormalizeTitle(f.Title);
        if (gk.Length >= 4 && fk.Length >= 4 && string.Equals(gk, fk, StringComparison.Ordinal)) return 1;
        if (gk.Length >= 4 && fk.Length >= 4 && string.Equals(g.EngineId, f.EngineId, StringComparison.OrdinalIgnoreCase) &&
            (fk.Contains(gk, StringComparison.Ordinal) || gk.Contains(fk, StringComparison.Ordinal)))
            return 2;

        var oldLeaf = NormalizeTitle(LeafName(g.RootDir));
        var newLeaf = NormalizeTitle(LeafName(f.RootDir));
        var newPathLeaf = NormalizeTitle(LeafName(DetectedRoot(f)));
        var newTitle = fk;
        var oldExe = Stem(g.ExePath);
        var newExe = Stem(f.ExePath);
        var exeEqual = oldExe.Length >= 3 && string.Equals(oldExe, newExe, StringComparison.Ordinal);
        var sameEngine = string.Equals(g.EngineId, f.EngineId, StringComparison.OrdinalIgnoreCase);

        if (oldLeaf.Length >= 4 && sameEngine && exeEqual &&
            !GenericDirectoryLeaves.Contains(oldLeaf) && !GenericDirectoryLeaves.Contains(newLeaf) &&
            (oldLeaf == newLeaf || oldLeaf == newPathLeaf ||
             newTitle.Contains(oldLeaf, StringComparison.Ordinal) || oldLeaf.Contains(newTitle, StringComparison.Ordinal) ||
             newLeaf.Contains(oldLeaf, StringComparison.Ordinal) || oldLeaf.Contains(newLeaf, StringComparison.Ordinal) ||
             newPathLeaf.Contains(oldLeaf, StringComparison.Ordinal) || oldLeaf.Contains(newPathLeaf, StringComparison.Ordinal)))
            return 3;

        if (oldExe.Length >= 4 && sameEngine && exeEqual && !HostStems.Contains(oldExe)) return 4;

        var oldRoot = NormalizePath(g.RootDir);
        var newRoot = NormalizePath(DetectedRoot(f));
        if (oldRoot.Length > 0 && newRoot.Length > 0 &&
            (IsSameOrInside(newRoot, oldRoot) || IsSameOrInside(oldRoot, newRoot)))
            return 5;
        return 0;
    }

    private static string DetectedRoot(DetectedEngine det)
    {
        if (!string.IsNullOrWhiteSpace(det.RootDir)) return det.RootDir;
        try { return Path.GetDirectoryName(det.ExePath) ?? ""; } catch { return ""; }
    }

    /// <summary>取目录最后一段（不要求路径真实存在）。</summary>
    private static string LeafName(string path)
    {
        var n = NormalizePath(path);
        try { return Path.GetFileName(n); } catch { return ""; }
    }

    private static string Stem(string path)
    {
        try { return Path.GetFileNameWithoutExtension(path ?? "").ToLowerInvariant(); } catch { return ""; }
    }

    private static bool IsSameOrInside(string child, string parent)
    {
        var c = NormalizePath(child);
        var p = NormalizePath(parent);
        if (c.Length == 0 || p.Length == 0) return false;
        if (string.Equals(c, p, StringComparison.OrdinalIgnoreCase)) return true;
        return c.StartsWith(p + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || c.StartsWith(p + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static bool PathEquals(string? a, string? b)
        => !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) &&
           string.Equals(NormalizePath(a), NormalizePath(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>路径规范化：去首尾空白、GetFullPath、去尾分隔符；空路径返回空串，不抛异常。</summary>
    public static string NormalizePath(string? p)
    {
        if (string.IsNullOrWhiteSpace(p)) return "";
        try { return Path.GetFullPath(p.Trim()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
        catch { return p.Trim().TrimEnd('\\', '/'); }
    }

    /// <summary>去掉 "[RPG.官中]" 这类前缀与空白，用于标题匹配。</summary>
    public static string NormalizeTitle(string title)
    {
        var s = Regex.Replace(title ?? "", @"^\s*\[[^\]]*\]\s*", "");
        s = Regex.Replace(s, @"\s+", "");
        return s.ToLowerInvariant();
    }
}
