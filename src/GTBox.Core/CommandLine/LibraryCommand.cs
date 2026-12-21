using System.IO;
using System.Text;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.CommandLine;

/// <summary>
/// 游戏库维护：列库 / 查失效 / 批量导入 / 老路径重连。
///
/// 典型场景：把游戏换到别的盘或改了目录名之后，库里条目的路径就失效了；
/// 用 `library --check` 看哪些失效，`library --relink &lt;新根目录&gt;` 按标题把它们重新指过去
/// （**保留原来的 Id**，所以翻译项目和备份都还在）。
/// </summary>
public static class LibraryCommand
{
    public static int Run(string[] args)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i].TrimStart('-');
            o[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        }

        var store = new LibraryStore();
        store.Load();
        var games = store.Games;

        // ── 列库 / 查失效 ──
        if (!o.ContainsKey("add") && !o.ContainsKey("relink"))
        {
            var broken = games.Where(LibraryOps.IsBroken).ToList();
            var onlyBroken = o.ContainsKey("check");
            Console.WriteLine($"游戏库：{games.Count} 个，路径失效 {broken.Count} 个（{AppPaths.LibraryFile}）");
            var rows = new List<string[]> { new[] { "标题", "引擎", "能力", "状态", "路径" } };
            foreach (var g in (onlyBroken ? broken : games))
                rows.Add(new[] { g.Title, g.EngineId, EngineCatalog.CapabilityText(g.EngineId), LibraryOps.IsBroken(g) ? "失效" : "正常", g.ExePath });
            PrintTable(rows);
            if (broken.Count > 0 && !onlyBroken)
                Console.WriteLine("提示：library --relink <新根目录> 按标题把失效条目重新指过去（保留翻译项目与备份）");
            return 0;
        }

        // ── 批量导入 ──
        if (o.TryGetValue("add", out var addDir))
        {
            if (!Directory.Exists(addDir)) { Console.WriteLine("目录不存在：" + addDir); return 1; }
            var depth = int.TryParse(o.GetValueOrDefault("depth", "3"), out var d) && d > 0 ? d : 3;
            var found = FindGames(addDir, depth);
            var report = new AddFoundReport();
            var added = LibraryOps.AddFound(games, found, report, m => Console.WriteLine(m));
            if (report.Added + report.Relinked > 0) store.Save();
            var relinkText = report.Relinked > 0 ? $"，重连失效旧条目 {report.Relinked} 个（保留原 Id）" : "";
            Console.WriteLine($"扫描到 {found.Count} 个游戏，新加入 {added} 个{relinkText}（库里共 {games.Count} 个）");
            return 0;
        }

        // ── 老路径重连 ──
        if (o.TryGetValue("relink", out var relinkDir))
        {
            if (!Directory.Exists(relinkDir)) { Console.WriteLine("目录不存在：" + relinkDir); return 1; }
            var depth = int.TryParse(o.GetValueOrDefault("depth", "3"), out var d) && d > 0 ? d : 3;
            var dryRun = o.ContainsKey("dry-run");
            var found = FindGames(relinkDir, depth);
            var broken = games.Count(LibraryOps.IsBroken);
            var relinked = LibraryOps.Relink(games, found, m => Console.WriteLine(m), dryRun);
            if (!dryRun && relinked > 0) store.Save();
            Console.WriteLine($"{(dryRun ? "[预览] " : "")}重连 {relinked} 个 / 失效 {broken} 个");
            return 0;
        }

        return 1;
    }

    /// <summary>
    /// 扫描目录里的游戏。直接复用 ScanFolder 的结果（含 generic/自定义引擎与外层标题），
    /// 不再对 exe 重新 Detect（那会把嵌套游戏的标题打回 build/Game/版本目录）；仅当缺 ExePath 时兜底找候选。
    /// </summary>
    private static List<DetectedEngine> FindGames(string dir, int depth)
    {
        var list = new List<DetectedEngine>();
        var seenRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var det in EngineDetector.ScanFolder(dir, depth))
        {
            var exe = !string.IsNullOrEmpty(det.ExePath) && File.Exists(det.ExePath)
                ? det.ExePath
                : EngineDetector.FindCandidateExes(det.RootDir).FirstOrDefault();
            if (exe is null) continue;
            var full = string.Equals(exe, det.ExePath, StringComparison.OrdinalIgnoreCase)
                ? det
                : EngineDetector.Detect(exe);
            var rootKey = LibraryOps.NormalizePath(string.IsNullOrWhiteSpace(full.RootDir) ? Path.GetDirectoryName(exe) ?? exe : full.RootDir);
            if (!seenRoots.Add(rootKey)) continue;
            list.Add(full);
        }
        return list;
    }

    private static void PrintTable(List<string[]> rows)
    {
        if (rows.Count == 0) return;
        var cols = rows.Max(r => r.Length);
        var widths = new int[cols];
        foreach (var row in rows)
            for (var c = 0; c < row.Length; c++)
                widths[c] = Math.Max(widths[c], DisplayWidth(row[c]));
        foreach (var row in rows)
        {
            var sb = new StringBuilder("  ");
            for (var c = 0; c < cols; c++)
            {
                var cell = c < row.Length ? row[c] : "";
                sb.Append(cell).Append(' ', Math.Max(0, widths[c] - DisplayWidth(cell)) + 2);
            }
            Console.WriteLine(sb.ToString().TrimEnd());
        }
    }

    private static int DisplayWidth(string s)
    {
        var w = 0;
        foreach (var ch in s)
            w += ch >= 0x1100 && (ch <= 0x115F || (ch >= 0x2E80 && ch <= 0xA4CF) || (ch >= 0xAC00 && ch <= 0xD7A3) ||
                                  (ch >= 0xF900 && ch <= 0xFAFF) || (ch >= 0xFE30 && ch <= 0xFE6F) ||
                                  (ch >= 0xFF00 && ch <= 0xFF60) || (ch >= 0xFFE0 && ch <= 0xFFE6)) ? 2 : 1;
        return w;
    }
}
