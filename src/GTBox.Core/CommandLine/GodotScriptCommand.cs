using System.IO;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Saves;
using GTBox.Core.Storage;

namespace GTBox.Core.CommandLine;

/// <summary>G2.3/G7 Godot 4 外部脚本启动桥 CLI：生成/检查/启动（不写游戏目录、不改 PCK/EXE）。</summary>
public static class GodotScriptCommand
{
    public static int Run(string[] args)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i].TrimStart('-');
            o[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        }
        if (!o.TryGetValue("game", out var path) || string.IsNullOrWhiteSpace(path) || path == "true")
        {
            PrintUsage();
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
            EngineId = o.TryGetValue("engine", out var eng) ? eng : det.EngineId,
            EngineName = EngineCatalog.Get(o.TryGetValue("engine", out var eng2) ? eng2 : det.EngineId).Name,
            Title = det.Title
        };
        if (!string.Equals(game.EngineId, "godot", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine($"这个游戏是 {game.EngineName}（{game.EngineId}），godotscript 只适用于 Godot。");
            return 1;
        }
        if (string.IsNullOrWhiteSpace(game.ExePath) || !File.Exists(game.ExePath))
        {
            Console.WriteLine("找不到 Godot 主程序 exe：" + game.ExePath);
            return 1;
        }
        var (ver, major) = DetectGodotVersion(game);
        var force = o.ContainsKey("force");
        if (major != 4 && !force)
        {
            Console.WriteLine($"godotscript 仅支持 Godot 4（检测到：{ver}）；未识别/加密 PCK/其它版本不默认尝试，确需尝试可加 --force。");
            return 1;
        }
        var overlay = !o.ContainsKey("no-overlay");
        var overlayText = o.TryGetValue("overlay-text", out var ot) && !string.IsNullOrWhiteSpace(ot) && ot != "true"
            ? ot : GodotScriptBridge.DefaultOverlayText;
        string? mainScene = o.TryGetValue("main-scene", out var ms) && !string.IsNullOrWhiteSpace(ms) && ms != "true" ? ms : null;
        var scriptPath = GodotScriptBridge.ScriptPath(game);

        if (o.ContainsKey("check"))
        {
            Console.WriteLine($"Godot 版本：{ver}（仅支持/已实测 Godot 4.4.1）；游戏：{game.Title}");
            Console.WriteLine($"外部脚本位置：{scriptPath}（{(File.Exists(scriptPath) ? "已存在" : "未生成")}）");
            Console.WriteLine("启动方式：\"<游戏exe>\" --script \"<外部.gd>\"；不改 PCK/EXE、不写游戏目录。");
            Console.WriteLine("运行时：Godot 先加载 autoload；脚本在第2帧 change_scene_to_file 加载主场景，并在最上层 CanvasLayer 叠加中文/ExtB/emoji fallback 标签。");
            Console.WriteLine("日志：游戏 user://gtbox_runtime.log（Windows 通常为 %APPDATA%\\Godot\\app_userdata\\<游戏名>\\gtbox_runtime.log）。");
            if (!o.ContainsKey("generate") && !o.ContainsKey("launch")) return 0;
        }
        if (!o.ContainsKey("generate") && !o.ContainsKey("launch"))
        {
            PrintUsage();
            return 1;
        }
        var (ok, msg) = GodotScriptBridge.Generate(game, overlayText, overlay, mainScene);
        Console.WriteLine(msg);
        if (!ok) return 1;
        if (!o.ContainsKey("launch")) return 0;
        var (ok2, msg2) = GodotScriptBridge.Launch(game);
        Console.WriteLine(msg2);
        return ok2 ? 0 : 1;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("用法：godotscript --game <游戏目录或exe> (--check | --generate | --launch) [--overlay-text <文本>] [--no-overlay] [--main-scene <res://...>] [--force]");
        Console.WriteLine("  --generate：在 GTBox 数据目录 data\\godot-script\\<游戏ID>\\gtbox_boot.gd 生成外部启动脚本（不写游戏目录）。");
        Console.WriteLine("  --launch：生成后用 `exe --script <脚本绝对路径>` 启动；Godot 先加载 autoload，脚本手动加载 application/run/main_scene。");
        Console.WriteLine("  --overlay-text/--no-overlay：最上层中文/ExtB/emoji fallback 诊断标签（默认开，可自定义文本或关闭）；--main-scene 可覆盖主场景路径。");
        Console.WriteLine("  仅 Godot 4（实测 4.4.1）：拒绝 Godot 3/未知版本（除非 --force）；不修改 PCK/EXE，不写游戏目录。");
    }

    private static (string version, int major) DetectGodotVersion(GameEntry game)
    {
        static (string, int) FromPck(GodotPck pck) => ($"{pck.GodotMajor}.{pck.GodotMinor}.{pck.GodotPatch}", (int)pck.GodotMajor);
        try
        {
            var pck = GodotPck.Read(game.ExePath);
            if (pck.GodotMajor > 0) return FromPck(pck);
        }
        catch { }
        try
        {
            foreach (var file in Directory.EnumerateFiles(game.RootDir, "*.pck", SearchOption.TopDirectoryOnly))
                try
                {
                    var pck = GodotPck.Read(file);
                    if (pck.GodotMajor > 0) return FromPck(pck);
                }
                catch { }
        }
        catch { }
        return ("未知", 0);
    }
}
