using System.IO;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.CommandLine;

/// <summary>作弊插件/脚本：MV/MZ 插件、RGSS 脚本、Ren'Py 脚本的查看、安装、卸载。</summary>
public static class CheatCommand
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
            Console.WriteLine("用法：cheat --game <游戏> [--god] [--noclip] [--noencounter] [--dash] [--speed 2] [--panel] [--hotkey F8] [--apply|--remove|--check]");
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

        if (RgssCheats.Supports(game)) return RunRgss(game, opts);

        // Ren'Py：不注入 DLL，只往 game\ 里放一个 gtbox_cheats.rpy（卸 = 删掉它）
        if (RenpyCheats.Supports(game))
        {
            if (opts.ContainsKey("remove"))
            {
                var (rok, rmsg) = RenpyCheats.Uninstall(game);
                Console.WriteLine(rmsg);
                return rok ? 0 : 2;
            }
            if (opts.ContainsKey("check") || !opts.ContainsKey("apply"))
            {
                Console.WriteLine($"游戏：{game.Title}（{game.EngineName}）");
                Console.WriteLine(RenpyCheats.IsInstalled(game)
                    ? "当前：已安装 Ren'Py 作弊脚本（F8 面板 + Shift+O 控制台）"
                    : "当前：未安装");
                return 0;
            }
            var (iok, imsg) = RenpyCheats.Install(game);
            Console.WriteLine(imsg);
            return iok ? 0 : 2;
        }

        if (game.EngineId is not ("mv" or "mz"))
        {
            Console.WriteLine($"作弊只支持 MV/MZ/XP/VX/VX Ace/Ren'Py（当前识别为 {game.EngineName}）。");
            return 1;
        }

        if (opts.ContainsKey("remove"))
        {
            var (ok, msg) = MvMzCheats.Uninstall(game);
            Console.WriteLine(msg);
            return ok ? 0 : 1;
        }

        if (opts.ContainsKey("check") || !opts.ContainsKey("apply"))
        {
            Console.WriteLine($"游戏：{game.Title}（{game.EngineName}）");
            Console.WriteLine(MvMzCheats.IsInstalled(game) ? "当前：已安装作弊插件" : "当前：未安装");
            var content = MvMzCheats.IsInstalled(game) ? File.ReadAllText(MvMzCheats.PluginPath(game)) : "";
            if (content.Contains("var cfg")) Console.WriteLine("配置：" + content.Split('\n').First(l => l.Contains("var cfg")).Trim());
            return 0;
        }

        var options = new CheatOptions
        {
            GodMode = opts.ContainsKey("god"),
            Noclip = opts.ContainsKey("noclip"),
            NoEncounter = opts.ContainsKey("noencounter"),
            AlwaysDash = opts.ContainsKey("dash"),
            SpeedMultiplier = opts.TryGetValue("speed", out var s) && double.TryParse(s, out var sp) ? sp : 1.0,
            InGamePanel = opts.ContainsKey("panel"),
            Hotkey = opts.TryGetValue("hotkey", out var hk) ? hk : "F8"
        };
        var (installed, message) = MvMzCheats.Install(game, options);
        Console.WriteLine(message);
        return installed ? 0 : 1;
    }

    private static int RunRgss(GameEntry game, Dictionary<string, string> opts)
    {
        if (opts.ContainsKey("remove"))
        {
            var (ok, msg) = RgssCheats.Uninstall(game);
            Console.WriteLine(msg);
            return ok ? 0 : 1;
        }
        if (opts.ContainsKey("check") || !opts.ContainsKey("apply"))
        {
            Console.WriteLine($"游戏：{game.Title}（{game.EngineName}）");
            if (RgssCheats.IsInstalled(game)) Console.WriteLine("当前：已安装 RGSS 作弊脚本（F8 面板）");
            else if (RgssCheats.HasResidual(game)) Console.WriteLine("当前：检测到 GTBox 作弊脚本残留/标记缺失（请执行 --remove 恢复）");
            else Console.WriteLine("当前：未安装");
            return 0;
        }

        var options = new CheatOptions
        {
            GodMode = opts.ContainsKey("god"),
            Noclip = opts.ContainsKey("noclip"),
            NoEncounter = opts.ContainsKey("noencounter"),
            SpeedMultiplier = opts.TryGetValue("speed", out var s) && double.TryParse(s, out var sp) ? sp : 1.0,
            InGamePanel = true
        };
        var (installed, message) = RgssCheats.Install(game, options);
        Console.WriteLine(message);
        return installed ? 0 : 1;
    }
}
