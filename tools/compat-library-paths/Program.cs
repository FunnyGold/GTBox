using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using GTBox.Core;
using GTBox.Core.CommandLine;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace LibraryPathsHarness;

/// <summary>
/// 游戏库路径迁移/新游戏入库自测工具（只读真实游戏目录；库数据写在调用方指定的隔离目录）。
///   harness scan <目录> [depth]             EngineDetector.ScanFolder 输出（与 UI/CLI 同入口）
///   harness walk <目录> [depth]             独立 BFS：每个有候选 exe 的目录调用 Detect 看原始判定
///   harness detect <exe路径>                单个 exe 的 Detect 结果
///   harness cli <隔离data目录> <参数...>    调用真实 Cli.Run（library --add/--relink/--check/info ...）
///   harness lib <library.json路径>          统计/列表（标题|引擎|ExePath 存在性）
/// </summary>
public static class Program
{
    private static readonly JsonSerializerOptions Opts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        if (args.Length == 0) { Console.WriteLine("用法见 Program.cs 顶部注释"); return 1; }
        var cmd = args[0].ToLowerInvariant();
        var rest = args.Skip(1).ToArray();
        return cmd switch
        {
            "scan" => Scan(rest),
            "walk" => Walk(rest),
            "detect" => DetectOne(rest),
            "cli" => RunCli(rest),
            "lib" => InspectLib(rest),
            _ => Unknown(cmd)
        };
    }

    private static int Unknown(string cmd) { Console.WriteLine("未知命令：" + cmd); return 1; }

    private static int Scan(string[] a)
    {
        var dir = a[0];
        var depth = a.Length > 1 && int.TryParse(a[1], out var d) ? d : int.MaxValue;
        var found = EngineDetector.ScanFolder(dir, depth);
        Console.WriteLine($"ScanFolder({dir}, depth={(depth == int.MaxValue ? "∞" : depth.ToString())}) => {found.Count} 个");
        Console.WriteLine("引擎\t置信\t标题\tExePath");
        foreach (var x in found)
            Console.WriteLine($"{x.EngineId}\t{x.Confidence}\t{x.Title}\t{x.ExePath}");
        return 0;
    }

    private static int Walk(string[] a)
    {
        var dir = a[0];
        var depth = a.Length > 1 && int.TryParse(a[1], out var d) ? d : int.MaxValue;
        var list = new List<(string Dir, int Depth)>();
        var q = new Queue<(string Path, int Depth)>();
        q.Enqueue((dir, 0));
        var total = 0;
        var withExe = 0;
        Console.WriteLine("深度\t引擎\t置信\t标题\tExePath\t判定原因");
        while (q.Count > 0)
        {
            var (path, dep) = q.Dequeue();
            total++;
            List<string> exes;
            try { exes = EngineDetector.FindCandidateExes(path); } catch { exes = new(); }
            if (exes.Count > 0)
            {
                withExe++;
                var det = EngineDetector.Detect(exes[0]);
                Console.WriteLine($"{dep}\t{det.EngineId}\t{det.Confidence}\t{det.Title}\t{exes[0]}\t{det.Reason}");
            }
            if (dep < depth)
            {
                try
                {
                    foreach (var sub in Directory.EnumerateDirectories(path))
                    {
                        var n = Path.GetFileName(sub);
                        if (n.StartsWith('.') || n.Equals("node_modules", StringComparison.OrdinalIgnoreCase) ||
                            n.Equals("__pycache__", StringComparison.OrdinalIgnoreCase) || n.Equals("webview2", StringComparison.OrdinalIgnoreCase) ||
                            n.StartsWith("pre-update-", StringComparison.OrdinalIgnoreCase)) continue;
                        try { if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                        q.Enqueue((sub, dep + 1));
                    }
                }
                catch { }
            }
        }
        Console.WriteLine($"# 共扫描目录 {total}，含候选 exe 的目录 {withExe}");
        return 0;
    }

    private static int DetectOne(string[] a)
    {
        var det = EngineDetector.Detect(a[0]);
        Console.WriteLine($"EngineId={det.EngineId} Confidence={det.Confidence} Title={det.Title}");
        Console.WriteLine($"RootDir={det.RootDir}");
        Console.WriteLine($"ExePath={det.ExePath}");
        Console.WriteLine($"EngineName={det.EngineName}");
        Console.WriteLine($"Reason={det.Reason}");
        return 0;
    }

    private static int RunCli(string[] a)
    {
        if (a.Length < 2) { Console.WriteLine("用法：cli <隔离data目录> <参数...>"); return 1; }
        var dataDir = Path.GetFullPath(a[0]);
        Directory.CreateDirectory(dataDir);
        AppPaths.Initialize(dataDir);
        if (!string.Equals(Path.GetFullPath(AppPaths.DataDir), dataDir, StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("数据目录未按预期隔离：" + AppPaths.DataDir);
            return 2;
        }
        return Cli.Run(a.Skip(1).ToArray());
    }

    private static int InspectLib(string[] a)
    {
        var raw = File.ReadAllText(a[0], Encoding.UTF8);
        var games = JsonSerializer.Deserialize<List<GameEntry>>(raw, Opts) ?? new();
        var broken = games.Count(LibraryOps.IsBroken);
        Console.WriteLine($"库：{games.Count} 条，失效 {broken} 条（{a[0]}）");
        var i = 0;
        foreach (var g in games)
        {
            i++;
            Console.WriteLine($"{i:D3}\t{(LibraryOps.IsBroken(g) ? "失效" : "正常")}\t{g.EngineId}\t{g.Title}\t{g.ExePath}\tID={g.Id}");
        }
        return 0;
    }
}
