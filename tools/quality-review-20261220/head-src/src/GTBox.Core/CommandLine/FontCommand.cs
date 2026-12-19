using System.IO;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.CommandLine;

/// <summary>字体检查 / 修复命令（MV/MZ）。</summary>
public static class FontCommand
{
    public static int Run(string[] args)
    {
        var opts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i].TrimStart('-');
            opts[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        }
        if (!opts.TryGetValue("game", out var path))
        {
            Console.WriteLine("用法：font --game <游戏目录> [--check | --apply --font <字体> [--size 28]] [--remove]");
            return 1;
        }
        if (Directory.Exists(path))
        {
            var exes = EngineDetector.FindCandidateExes(path);
            path = exes.FirstOrDefault() ?? Path.Combine(path, "Game.exe");
        }
        if (!File.Exists(path)) { Console.WriteLine("找不到游戏主程序：" + path); return 1; }

        var det = EngineDetector.Detect(path);
        var game = new GameEntry
        {
            Id = LibraryStore.ComputeId(path), ExePath = det.ExePath, RootDir = det.RootDir,
            EngineId = det.EngineId, EngineName = det.EngineName, Title = det.Title
        };
        if (game.EngineId is not ("mv" or "mz"))
        {
            Console.WriteLine($"字体修复只支持 RPG Maker MV/MZ（当前识别为 {game.EngineName}）。");
            return 1;
        }

        if (opts.ContainsKey("remove"))
        {
            var (ok, msg) = MvMzFontFix.Uninstall(game);
            Console.WriteLine(msg);
            return ok ? 0 : 1;
        }

        if (opts.ContainsKey("apply"))
        {
            var options = new FontFixOptions
            {
                FontFilePath = opts.TryGetValue("font", out var font) ? font : null,
                FontSize = opts.TryGetValue("size", out var s) && int.TryParse(s, out var size) ? size : null,
                Scale = opts.TryGetValue("scale", out var sc) && double.TryParse(sc, out var scale) ? scale : 1.0
            };
            var (ok, msg) = MvMzFontFix.Install(game, options);
            Console.WriteLine(msg);
            return ok ? 0 : 1;
        }

        // 默认只检查
        var coverage = MvMzFontFix.Check(game);
        Console.WriteLine($"游戏：{game.Title}（{game.EngineName}）");
        Console.WriteLine($"字体目录：{MvMzFontFix.FontsDir(game)}");
        foreach (var f in coverage.Fonts)
            Console.WriteLine($"  {f.Name,-28} {f.Kind,-6} {f.SizeText,8}  CJK={(f.HasCjk switch { true => "有", false => $"缺{f.MissingCount}字", _ => "未知" })}  {f.Family}");
        Console.WriteLine(coverage.Summary);
        Console.WriteLine(MvMzFontFix.IsInstalled(game) ? "当前：已安装字体修复" : "当前：未安装字体修复");
        return 0;
    }
}
