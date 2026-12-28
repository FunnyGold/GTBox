using System.IO;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.CommandLine;

/// <summary>G7 RGSS（XP/VX/VX Ace）字体修复 CLI：检查/安装/卸载 Font.default_name fallback（仅散装 Data/Scripts.*，不改加密包）。</summary>
public static class RgssFontCommand
{
    public static int Run(string[] args)
    {
        var opts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i].TrimStart('-');
            opts[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        }
        if (!opts.TryGetValue("game", out var path))
        {
            Console.WriteLine("用法：rgssfont --game <游戏目录> [--check | --install | --uninstall]");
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
        if (!RgssFontFix.Supports(game))
        {
            Console.WriteLine($"RGSS 字体修复只支持 RPG Maker XP/VX/VX Ace（当前识别为 {game.EngineName} / {game.EngineId}）。");
            return 1;
        }
        if (opts.ContainsKey("install") || opts.ContainsKey("apply"))
        {
            var (ok, msg) = RgssFontFix.Install(game);
            Console.WriteLine(msg);
            return ok ? 0 : 1;
        }
        if (opts.ContainsKey("uninstall") || opts.ContainsKey("remove"))
        {
            var (ok, msg) = RgssFontFix.Uninstall(game);
            Console.WriteLine(msg);
            return ok ? 0 : 1;
        }
        var st = RgssFontFix.Status(game);
        Console.WriteLine($"游戏：{game.Title}（{game.EngineName}）");
        Console.WriteLine($"Scripts={st.scriptsValue}；脚本段数={st.sections}；加密包={st.archive}");
        Console.WriteLine(st.message);
        return 0;
    }
}
