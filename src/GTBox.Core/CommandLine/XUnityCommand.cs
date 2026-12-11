using System.IO;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.Core.CommandLine;

/// <summary>XUnity.AutoTranslator 译文表的导出 / 导入（Unity 游戏运行时汉化用）。</summary>
public static class XUnityCommand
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

        if (!o.TryGetValue("game", out var gamePath) || string.IsNullOrWhiteSpace(gamePath))
        {
            Console.WriteLine("用法：xunity --game <游戏目录> --export <Translation 目录>   导出译文表（给 XUnity.AutoTranslator 用）");
            Console.WriteLine("      xunity --game <游戏目录> --import <Translation 目录>   导入 XUnity 已有的译文");
            return 1;
        }

        // 和 CLI 其它动词一样：目录 → 找主 exe → 识别引擎
        var probe = gamePath;
        if (Directory.Exists(probe))
        {
            var exes = GTBox.Core.Engines.EngineDetector.FindCandidateExes(probe);
            if (exes.Count == 0) { Console.WriteLine("目录里没有找到 exe：" + probe); return 1; }
            probe = exes[0];
        }
        if (!File.Exists(probe)) { Console.WriteLine("找不到文件：" + probe); return 1; }

        var det = GTBox.Core.Engines.EngineDetector.Detect(probe);
        var game = new GTBox.Core.Models.GameEntry
        {
            Id = GTBox.Core.Storage.LibraryStore.ComputeId(probe),
            ExePath = det.ExePath, RootDir = det.RootDir,
            EngineId = det.EngineId, EngineName = det.EngineName, Title = det.Title
        };
        if (game.EngineId != "unity")
            Console.WriteLine($"提示：这个游戏识别为 {game.EngineName}，XUnity 只对 Unity 游戏有意义；仍按你的要求继续。");

        var project = ProjectStore.Load(game.Id);
        if (project is null || project.Segments.Count == 0)
        {
            Console.WriteLine("还没有项目：先跑一次 extract。");
            return 1;
        }

        if (o.TryGetValue("export", out var exportDir))
        {
            var (count, path) = UnityXUnity.Export(project, exportDir);
            Console.WriteLine($"已导出 {count} 条译文 → {path}");
            Console.WriteLine("把 Translation 目录放到 BepInEx\\Translation\\ 下（或游戏根目录\\Translation\\），重启游戏即可。");
            return count > 0 ? 0 : 2;
        }

        if (o.TryGetValue("import", out var importDir))
        {
            var (matched, entries, files) = UnityXUnity.Import(project, importDir);
            ProjectStore.Save(project);
            Console.WriteLine($"读了 {files.Count} 个文件、{entries} 条译文，匹配到 {matched} 条片段（已保存项目）。");
            return 0;
        }

        Console.WriteLine("需要 --export <目录> 或 --import <目录>");
        return 1;
    }
}
