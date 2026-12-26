using System.IO;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.CommandLine;

/// <summary>
/// Godot 覆盖包（注入式翻译，不改原文件）：生成 / 启动 / 卸载 / 查看。
///
/// 原理：把原 pck 全量复制一份，文本条目换成译文，启动时加 <c>--main-pack</c>。
/// 实测依据见 docs\Godot与Unity注入翻译-可行性-2026-12-13.md。
/// </summary>
public static class GodotOverlayCommand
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
            Console.WriteLine("用法：godotoverlay --game <游戏目录或exe> [--build] [--launch] [--remove] [--check]");
            Console.WriteLine("      godotoverlay --game <游戏目录或exe> --run-copy [--launch-run-copy] [--remove-run-copy] [--check]");
            Console.WriteLine("      --build/--launch：生成 gtbox_overlay.pck（全量副本，原文件不动），启动时加 --main-pack 生效（仅支持路径覆盖的构建）。");
            Console.WriteLine("      --run-copy：安全副本补丁——复制 exe+pck(+旁置运行文件) 到 data\\godot-run\\<游戏ID>\\，只写 .json/.csv/.txt/.tsv/.po/.pot 等白名单纯文本 + i18n 表；");
            Console.WriteLine("                  不改写 .tscn/.tres 场景/资源（需资源系统重建）与 .gdc/.scn/.res 二进制；不改原游戏、不依赖 --main-pack；");
            Console.WriteLine("                  日志如实报告 已填译文N条/实际写入M条/跳过未匹配K条 及按扩展名分布；exit 0 只代表构建落盘，不代表已证实可启动。");
            return 1;
        }

        // 解析游戏（与 Cli.Resolve 一致：目录 → 首选 exe → 探测引擎 → 构造 GameEntry）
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
        // 与 extract/translate 共用新 .gtbproj 路由：工程在游戏根目录，不能只看 legacy data\projects。
        if (!ProjectCliAccess.TryBindProject(game, o.GetValueOrDefault("to"))) return 2;
        if (!string.Equals(game.EngineId, "godot", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine($"这个游戏是 {game.EngineName}（{game.EngineId}），覆盖包只适用于 Godot。");
            return 1;
        }
        if (string.IsNullOrWhiteSpace(game.ExePath) || !File.Exists(game.ExePath))
        {
            Console.WriteLine("找不到 Godot 主程序 exe：" + game.ExePath);
            return 1;
        }

        var overlay = GodotOverlay.OverlayPath(game);

        if (o.ContainsKey("check"))
        {
            Console.WriteLine("这个构建支持 --main-pack 覆盖：" + (GodotOverlay.SupportsPathOverrides(game) ? "是" : "否（导出时禁用了路径覆盖）"));
            var est = GodotOverlay.EstimateSize(game);
            if (est is > 0)
            {
                long free = 0;
                try
                {
                    var d = new DriveInfo(Path.GetPathRoot(game.RootDir) ?? game.RootDir);
                    free = d.AvailableFreeSpace;
                }
                catch { }
                Console.WriteLine($"覆盖包体积：约 {est / 1048576.0:0} MB（原数据副本）" +
                                  (free > 0 ? $"，游戏所在盘剩余 {free / 1048576.0:0} MB" : ""));
            }
            Console.WriteLine(GodotOverlay.IsInstalled(game)
                ? "覆盖包状态：已生成 → " + overlay
                : "覆盖包状态：未生成");
            Console.WriteLine(GodotRunCopy.IsInstalled(game)
                ? "安全运行副本：已生成 → " + GodotRunCopy.RunDir(game) + "（只写白名单纯文本 + i18n，原游戏未改；启动兼容性需实跑确认）"
                : "安全运行副本：未生成");
            return 0;
        }

        // ── 安全运行副本（run-copy）：只写纯文本、副本内原地补丁、不改原游戏 ──
        if (o.ContainsKey("remove-run-copy"))
        {
            var (ok, msg) = GodotRunCopy.Remove(game);
            Console.WriteLine(msg);
            return ok ? 0 : 1;
        }
        if (o.ContainsKey("run-copy"))
        {
            var project = ProjectStore.Load(game.Id);
            if (project is null || project.DoneCount == 0)
            {
                Console.WriteLine("还没有译文：先跑 extract + translate。");
                return 2;
            }
            Console.WriteLine($"项目 {project.Total} 条，已翻译 {project.DoneCount}；开始生成安全运行副本（只写白名单纯文本 + i18n；.tscn/.tres 场景/资源与 .gdc/.scn/.res 二进制不改写）…");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var (ok, msg) = GodotRunCopy.Build(game, project, new Progress<string>(m => Console.WriteLine("  " + m)));
            Console.WriteLine(msg + $"（{sw.Elapsed.TotalSeconds:0.#}s）");
            if (!ok) return 1;
            if (!o.ContainsKey("launch-run-copy")) return 0;
        }
        if (o.ContainsKey("launch-run-copy"))
        {
            var (ok, msg) = GodotRunCopy.Launch(game);
            Console.WriteLine(msg);
            return ok ? 0 : 1;
        }

        if (o.ContainsKey("remove"))
        {
            var (ok, msg) = GodotOverlay.Remove(game);
            Console.WriteLine(msg);
            return ok ? 0 : 1;
        }

        if (o.ContainsKey("build"))
        {
            var project = ProjectStore.Load(game.Id);
            if (project is null || project.DoneCount == 0)
            {
                Console.WriteLine("还没有译文：先跑 extract + translate。");
                return 2;
            }
            Console.WriteLine($"项目 {project.Total} 条，已翻译 {project.DoneCount}；开始生成覆盖包…");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var (ok, msg) = GodotOverlay.Build(game, project, new Progress<string>(m => Console.WriteLine("  " + m)));
            Console.WriteLine(msg + $"（{sw.Elapsed.TotalSeconds:0.#}s）");
            if (!ok) return 1;
            if (!o.ContainsKey("launch")) return 0;
        }

        if (o.ContainsKey("launch"))
        {
            if (!GodotOverlay.IsInstalled(game))
            {
                Console.WriteLine("还没生成覆盖包，先加 --build。");
                return 2;
            }
            var (ok, msg) = GodotOverlay.Launch(game);
            Console.WriteLine(msg);
            return ok ? 0 : 1;
        }

        Console.WriteLine("没指定动作：用 --build / --launch / --remove / --check。");
        return 1;
    }
}
