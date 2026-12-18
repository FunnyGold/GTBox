using System.IO;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.CommandLine;

/// <summary>
/// 翻译项目本身的管理：查看 / 丢弃。
/// `--forget` 只删项目文件（译文与提取结果），不动游戏文件、也不动备份。
/// </summary>
public static class ProjectCommand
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

        // 先校验一次性令牌格式：裸参数/缺值/错格式一律 exit 2，绝不当作 true 或静默忽略。
        var tokenState = OverwriteExternalOption.Parse(o, out _, out var tokenError);
        if (tokenState == OverwriteExternalParse.Invalid) { ProjectCliAccess.PrintTokenError(tokenError); return 2; }

        if (!o.TryGetValue("game", out var path) || string.IsNullOrWhiteSpace(path))
        {
            Console.WriteLine("用法：project --game <游戏目录或exe> [--info] [--forget] [--backups] [--restore <备份文件名|最新>] [--touch] [--overwrite-external <revision>:<64位hex>]");
            Console.WriteLine("       --forget 只删这个游戏的翻译项目（游戏文件、备份都不动）");
            Console.WriteLine("       --touch  手动拍一份快照（做危险操作前先存一份）");
            Console.WriteLine("       --overwrite-external  一次性期望版本令牌：仅当磁盘当前版本精确匹配时才加载，后续保存仍受冲突保护");
            return 1;
        }

        if (Directory.Exists(path))
        {
            var exes = EngineDetector.FindCandidateExes(path);
            if (exes.Count == 0) { Console.WriteLine("目录里没有找到 exe：" + path); return 1; }
            path = exes[0];
        }
        if (!File.Exists(path)) { Console.WriteLine("找不到文件：" + path); return 1; }

        var det = EngineDetector.Detect(path);
        var id = LibraryStore.ComputeId(path);
        if (!ProjectCliAccess.TryLoad(o, id, out var proj, out var loadExit)) return loadExit;

        // 历史备份：项目文件每次保存前都会自动留一份（轮转保留 5 份）
        if (o.ContainsKey("backups") || o.ContainsKey("restore"))
        {
            if (o.ContainsKey("restore"))
            {
                var which = o.GetValueOrDefault("restore");
                var target = which is null or "true" or "最新" or "latest" ? null : which;
                var (ok, msg, restored) = ProjectStore.RestoreBackup(id, target);
                Console.WriteLine((ok ? "✓ " : "✗ ") + msg);
                if (restored is not null)
                    Console.WriteLine($"  当前项目：{restored.Segments.Count} 条，已译 {restored.Segments.Count(x => !string.IsNullOrWhiteSpace(x.Translated))} 条");
                return ok ? 0 : 2;
            }

            var backups = ProjectStore.ListBackups(id);
            Console.WriteLine($"游戏：{det.Title}（{id[..8]}）");
            if (backups.Count == 0)
            {
                Console.WriteLine("  还没有历史备份（下次保存时会自动生成）");
                return 0;
            }
            Console.WriteLine($"  历史备份 {backups.Count} 份（新→旧）：");
            foreach (var (bak, time) in backups)
                Console.WriteLine($"    {Path.GetFileName(bak)}   {time:yyyy-MM-dd HH:mm:ss}   {new FileInfo(bak).Length / 1024} KB");
            Console.WriteLine("  恢复最新：project --game <游戏> --restore 最新");
            Console.WriteLine("  恢复指定：project --game <游戏> --restore <上面的文件名>");
            return 0;
        }

        // 手动快照：做危险操作（批量清洗/批量替换）前先存一份
        if (o.ContainsKey("touch"))
        {
            if (proj is null) { Console.WriteLine("这个游戏还没有翻译项目，没什么可快照的。"); return 0; }
            if (!ProjectStore.Save(proj))
            {
                ProjectCliAccess.PrintSaveFailureHint(id, "快照保存失败或被外部版本冲突拒绝；磁盘外部版本未被覆盖，冲突双副本见 data\\projects\\.conflicts\\。");
                return 2;
            }
            var n = ProjectStore.ListBackups(id).Count;
            Console.WriteLine($"✓ 已拍快照：{proj.Segments.Count} 条（现有历史备份 {n} 份）");
            Console.WriteLine($"  恢复：project --game <游戏> --restore 最新");
            return 0;
        }

        if (o.ContainsKey("forget"))
        {
            if (proj is null) { Console.WriteLine("这个游戏没有翻译项目，不用删。"); return 0; }
            var n = proj.Segments.Count;
            var done = proj.DoneCount;
            ProjectStore.Delete(id);
            Console.WriteLine($"已丢弃翻译项目：{proj.GameTitle}（{n} 段，其中已译 {done} 段）。游戏文件与备份都没有动。");
            return 0;
        }

        if (proj is null) { Console.WriteLine($"{det.Title}：还没有翻译项目。"); return 0; }
        Console.WriteLine($"{proj.GameTitle}（{proj.EngineId}）");
        Console.WriteLine($"  项目 id：{id}");
        Console.WriteLine($"  段数 {proj.Segments.Count}，已译 {proj.DoneCount}，待译 {proj.PendingCount}");
        Console.WriteLine($"  项目文件：{ProjectStore.PathFor(id)}");
        return 0;
    }
}
