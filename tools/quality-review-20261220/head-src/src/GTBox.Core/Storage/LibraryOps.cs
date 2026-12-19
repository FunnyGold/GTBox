using System.IO;
using System.Text.RegularExpressions;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.Core.Storage;

/// <summary>
/// 游戏库的纯逻辑操作（不碰磁盘，方便自测）：
/// 批量加入、失效条目重连。
/// </summary>
public static class LibraryOps
{
    /// <summary>条目路径是否失效。</summary>
    public static bool IsBroken(GameEntry g) =>
        string.IsNullOrWhiteSpace(g.ExePath) || !File.Exists(g.ExePath);

    /// <summary>把探测结果加入库（同 id 或同目录视为已有，跳过）。返回实际加入数。</summary>
    public static int AddFound(List<GameEntry> games, IEnumerable<DetectedEngine> found)
    {
        var added = 0;
        foreach (var det in found)
        {
            if (string.IsNullOrEmpty(det.ExePath) || !File.Exists(det.ExePath)) continue;
            var id = LibraryStore.ComputeId(det.ExePath);
            if (games.Any(g => g.Id == id)) continue;
            if (games.Any(g => string.Equals(NormalizePath(g.RootDir), NormalizePath(det.RootDir), StringComparison.OrdinalIgnoreCase))) continue;
            games.Add(new GameEntry
            {
                Id = id,
                ExePath = det.ExePath,
                RootDir = det.RootDir,
                EngineId = det.EngineId,
                EngineName = det.EngineName,
                Title = det.Title
            });
            added++;
        }
        return added;
    }

    /// <summary>
    /// 把失效条目按标题重新指到新路径（**保留原 Id**，翻译项目和备份都还挂着）。
    /// 找不到或匹配到多个的都跳过并写日志。
    /// </summary>
    public static int Relink(List<GameEntry> games, IEnumerable<DetectedEngine> found,
        Action<string>? log = null, bool dryRun = false)
    {
        var pool = found.Where(f => !string.IsNullOrEmpty(f.ExePath) && File.Exists(f.ExePath)).ToList();
        var relinked = 0;
        foreach (var g in games.Where(IsBroken))
        {
            var key = NormalizeTitle(g.Title);
            if (key.Length < 4) { log?.Invoke($"  跳过（标题太短，无法可靠匹配）：{g.Title}"); continue; }
            var candidates = pool
                .Where(f => NormalizeTitle(f.Title) == key ||
                            (f.EngineId == g.EngineId && NormalizeTitle(f.Title).Contains(key, StringComparison.Ordinal)))
                .ToList();
            if (candidates.Count != 1)
            {
                log?.Invoke($"  {(candidates.Count == 0 ? "找不到" : $"匹配到 {candidates.Count} 个，跳过")}：{g.Title}");
                continue;
            }
            var c = candidates[0];
            log?.Invoke($"  {(dryRun ? "[预览] " : "")}{g.Title} → {c.RootDir}");
            if (!dryRun)
            {
                g.ExePath = c.ExePath;
                g.RootDir = c.RootDir;
                g.EngineId = c.EngineId;
                g.EngineName = c.EngineName;
            }
            relinked++;
        }
        return relinked;
    }

    private static string NormalizePath(string p) => (p ?? "").TrimEnd('\\', '/');

    /// <summary>去掉 "[RPG.官中]" 这类前缀与空白，用于标题匹配。</summary>
    public static string NormalizeTitle(string title)
    {
        var s = Regex.Replace(title ?? "", @"^\s*\[[^\]]*\]\s*", "");
        s = Regex.Replace(s, @"\s+", "");
        return s.ToLowerInvariant();
    }
}
