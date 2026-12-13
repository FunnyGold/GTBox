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

        if (!o.TryGetValue("game", out var path) || string.IsNullOrWhiteSpace(path))
        {
            Console.WriteLine("用法：project --game <游戏目录或exe> [--info] [--forget]");
            Console.WriteLine("       --forget 只删这个游戏的翻译项目（游戏文件、备份都不动）");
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
        var proj = ProjectStore.Load(id);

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
