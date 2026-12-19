using System.IO;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.CommandLine;

/// <summary>
/// 备份：列出 / 还原（可只还原指定文件）。界面卡住或想写脚本时用。
/// 还原前会校验 blob 的 SHA-256，内容不符的文件不会被盖到游戏上。
/// </summary>
public static class BackupCommand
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

        if (!o.TryGetValue("game", out var path) || string.IsNullOrWhiteSpace(path))
        {
            Console.WriteLine("用法：backup --game <游戏目录或exe> --list");
            Console.WriteLine("      backup --game <游戏目录或exe> --restore <备份ID> [--only 相对路径]（可重复 --only）");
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
        var game = new GameEntry
        {
            Id = LibraryStore.ComputeId(path),
            ExePath = det.ExePath,
            RootDir = det.RootDir,
            EngineId = det.EngineId,
            EngineName = det.EngineName,
            Title = det.Title
        };
        var svc = new BackupService();

        if (o.ContainsKey("list"))
        {
            var list = svc.List(game.Id);
            if (list.Count == 0) { Console.WriteLine("这个游戏没有备份。"); return 0; }
            Console.WriteLine($"备份 {list.Count} 份（{game.Title}）：");
            foreach (var m in list)
            {
                Console.WriteLine($"  {m.Id}  {m.CreatedText}  {m.KindText,-6} {m.Entries.Count} 个文件  {m.Note}");
                foreach (var e in m.Entries.Take(8))
                    Console.WriteLine($"      {e.Path}  {e.Size:N0} B");
                if (m.Entries.Count > 8) Console.WriteLine($"      … 还有 {m.Entries.Count - 8} 个");
            }
            var usage = svc.Usage(game.Id);
            Console.WriteLine($"占用：{usage.Summary}");
            return 0;
        }

        if (o.TryGetValue("restore", out var backupId) && !string.IsNullOrWhiteSpace(backupId))
        {
            var only = new List<string>();
            for (int i = 0; i < args.Length; i++)
                if (string.Equals(args[i], "--only", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    only.Add(args[i + 1]);
            var (ok, msg) = svc.Restore(game, backupId, only.Count > 0 ? only : null);
            Console.WriteLine((only.Count > 0 ? $"[只还原 {string.Join(", ", only)}] " : "") + msg);
            return ok ? 0 : 1;
        }

        Console.WriteLine("没指定动作：用 --list 或 --restore <备份ID>。");
        return 1;
    }
}
