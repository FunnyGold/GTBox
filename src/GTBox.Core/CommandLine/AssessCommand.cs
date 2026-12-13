using System.Diagnostics;
using System.IO;
using System.Text.Json;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Saves;
using GTBox.Core.Storage;

namespace GTBox.Core.CommandLine;

/// <summary>体检报告（不写任何东西，只读 + 试提取一次）。</summary>
public sealed class AssessReport
{
    public string Title { get; set; } = "";
    public string EngineId { get; set; } = "";
    public string EngineName { get; set; } = "";
    public int Confidence { get; set; }
    public string EngineReason { get; set; } = "";
    public string ExePath { get; set; } = "";
    public string RootDir { get; set; } = "";
    public string Packaging { get; set; } = "";
    public bool CanExtract { get; set; }
    public bool CanPatch { get; set; }
    public bool RuntimeInjection { get; set; }
    public bool GodotOverlay { get; set; }
    public List<string> Cheats { get; set; } = new();
    public int Segments { get; set; }
    public int Files { get; set; }
    public int Warnings { get; set; }
    public double Seconds { get; set; }
    public string? Error { get; set; }
    public List<string> Notes { get; set; } = new();

    public List<string> Capabilities
    {
        get
        {
            var caps = new List<string>();
            if (CanExtract) caps.Add("提取");
            if (CanPatch) caps.Add("回写");
            if (RuntimeInjection) caps.Add("运行时注入");
            if (Cheats.Count > 0) caps.Add("作弊");
            if (GodotOverlay) caps.Add("Godot 覆盖包");
            return caps;
        }
    }
}

/// <summary>
/// 「新游戏接入体检」：拿到一个游戏，直接告诉用户**这个游戏能做成什么**。
/// 只读（不建项目、不改游戏文件），只试提取一次统计条数。
/// </summary>
public static class AssessCommand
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
            Console.WriteLine("用法：assess --game <游戏目录或exe> [--json] [--timeout 180]");
            Console.WriteLine("  只读：识别引擎/打包格式/能力，并试提取一次统计条数（不建项目、不改文件）");
            return 1;
        }

        var timeoutSec = int.TryParse(o.GetValueOrDefault("timeout", "180"), out var t) && t > 0 ? t : 180;
        AssessReport report;
        try
        {
            report = Probe(path, timeoutSec);
        }
        catch (Exception ex)
        {
            Console.WriteLine("体检失败：" + ex.Message);
            return 1;
        }

        if (o.ContainsKey("json"))
        {
            Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            }));
            return report.Error is null ? 0 : 2;
        }

        Console.WriteLine($"游戏：{report.Title}");
        Console.WriteLine($"  引擎：{report.EngineName}（{report.EngineId}，置信度 {report.Confidence}）");
        Console.WriteLine($"  主程序：{report.ExePath}");
        Console.WriteLine($"  打包：{report.Packaging}");
        var caps = report.Capabilities;
        Console.WriteLine($"  能力：{(caps.Count == 0 ? "只读/未支持" : string.Join(" · ", caps))}");
        if (report.Cheats.Count > 0) Console.WriteLine($"  作弊方式：{string.Join("、", report.Cheats)}");
        Console.WriteLine(report.Error is null
            ? $"  实测提取：{report.Segments:N0} 条 / {report.Files:N0} 个文件（{report.Seconds:F1} 秒）"
            : $"  实测提取：失败（{report.Error}）");
        if (report.Warnings > 0) Console.WriteLine($"  提取警告：{report.Warnings} 条");
        foreach (var n in report.Notes) Console.WriteLine($"  备注：{n}");
        return report.Error is null ? 0 : 2;
    }

    /// <summary>体检（不打印）。失败只体现在 <see cref="AssessReport.Error"/>。</summary>
    public static AssessReport Probe(string path, int timeoutSec = 180)
    {
        string exe;
        if (Directory.Exists(path))
        {
            var exes = EngineDetector.FindCandidateExes(path);
            if (exes.Count == 0) throw new IOException("目录里没有找到 exe：" + path);
            exe = exes[0];
        }
        else if (File.Exists(path)) exe = Path.GetFullPath(path);
        else throw new FileNotFoundException("找不到：" + path);

        var det = EngineDetector.Detect(exe);
        var game = new GameEntry
        {
            Id = LibraryStore.ComputeId(exe),
            Title = det.Title,
            EngineId = det.EngineId,
            RootDir = det.RootDir,
            ExePath = exe
        };
        var adapter = EngineRegistry.Get(det.EngineId);

        var report = new AssessReport
        {
            Title = det.Title,
            EngineId = det.EngineId,
            EngineName = det.EngineName,
            Confidence = det.Confidence,
            EngineReason = det.Reason,
            ExePath = exe,
            RootDir = det.RootDir,
            Packaging = ProbePackaging(game, det),
            CanExtract = adapter.CanExtract,
            CanPatch = adapter.CanPatch,
            RuntimeInjection = adapter is IRuntimeOverlay,
            GodotOverlay = det.EngineId == "godot" && GodotOverlay.SupportsPathOverrides(game),
            Cheats = CheatKinds(det.EngineId)
        };

        var sw = Stopwatch.StartNew();
        var lastMessage = "";
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSec));
            var res = adapter.Extract(game, new ExtractionOptions { SourceLang = "en" },
                new Progress<string>(m => lastMessage = m), cts.Token);
            report.Segments = res.Segments.Count;
            report.Files = res.FilesScanned;
            report.Warnings = res.Warnings.Count;
        }
        catch (OperationCanceledException)
        {
            report.Error = $"提取超时（{timeoutSec} 秒），已中止";
        }
        catch (Exception ex)
        {
            report.Error = ex.GetType().Name + "：" + ex.Message;
        }
        sw.Stop();
        report.Seconds = Math.Round(sw.Elapsed.TotalSeconds, 1);

        if (report.Error is not null) report.Notes.Add(report.Error);
        if (!string.IsNullOrEmpty(lastMessage)) report.Notes.Add("最后进度：" + lastMessage);
        if (report.Segments == 0 && report.Error is null)
            report.Notes.Add("没提取到文案：可能是加密/压缩格式，或文案不在可读位置（可先跑 --cli pck / archive 看包内结构）");
        report.Notes.AddRange(PackagingNotes(report.Packaging));
        return report;
    }

    /// <summary>按引擎探测打包格式（只读 header，不解包）。</summary>
    private static string ProbePackaging(GameEntry game, DetectedEngine det)
    {
        var root = game.RootDir;
        switch (det.EngineId)
        {
            case "godot":
            {
                var pckFile = Directory.EnumerateFiles(root, "*.pck", SearchOption.TopDirectoryOnly).FirstOrDefault();
                var embedded = GodotPck.TryFindEmbedded(game.ExePath) is not null;
                var target = embedded ? game.ExePath : pckFile ?? game.ExePath;
                try
                {
                    var pck = GodotPck.Read(target);
                    var size = new FileInfo(target).Length / 1024.0 / 1024.0;
                    var where = embedded ? "内嵌 pck" : Path.GetFileName(target);
                    return $"Godot {pck.GodotVersion} · pck v{pck.FormatVersion} · {where} · {pck.Entries.Count:N0} 个文件 · {size:N1} MB";
                }
                catch (Exception ex)
                {
                    return $"Godot pck 读取失败：{ex.Message}（加密或损坏）";
                }
            }
            case "electron":
            {
                var asar = Path.Combine(root, "resources", "app.asar");
                if (!File.Exists(asar)) return "没有 resources/app.asar";
                try
                {
                    var a = AsarArchive.Open(asar);
                    var size = new FileInfo(asar).Length / 1024.0 / 1024.0;
                    return $"Electron asar · {a.Entries.Count:N0} 个文件 · {size:N1} MB";
                }
                catch (Exception ex)
                {
                    return $"app.asar 读取失败：{ex.Message}";
                }
            }
            case "renpy":
            {
                var gameDir = Path.Combine(root, "game");
                var rpy = Directory.Exists(gameDir) ? Directory.EnumerateFiles(gameDir, "*.rpy", SearchOption.AllDirectories).Count() : 0;
                var rpyc = Directory.Exists(gameDir) ? Directory.EnumerateFiles(gameDir, "*.rpyc", SearchOption.AllDirectories).Count() : 0;
                var rpa = Directory.Exists(gameDir)
                    ? Directory.EnumerateFiles(gameDir, "*.rpa", SearchOption.AllDirectories)
                        .Select(f => new FileInfo(f).Length).DefaultIfEmpty(0).Sum() / 1024.0 / 1024.0
                    : 0;
                var txt = rpy > 0 ? $"散装 .rpy {rpy} 个（可写回）"
                    : rpa > 0 ? $"脚本在 .rpa 归档里（{rpa:N0} MB，回写不支持归档）"
                    : $".rpyc {rpyc} 个（只有编译产物）";
                return $"Ren'Py · {txt}";
            }
            case "mv":
            case "mz":
            {
                var dataDir = Path.Combine(root, "www", "data");
                if (!Directory.Exists(dataDir)) dataDir = Path.Combine(root, "data");
                if (!Directory.Exists(dataDir)) return "没找到 data 目录";
                var json = Directory.EnumerateFiles(dataDir, "*.json", SearchOption.TopDirectoryOnly).ToList();
                var size = json.Select(f => new FileInfo(f).Length).DefaultIfEmpty(0).Sum() / 1024.0 / 1024.0;
                return $"{Path.GetFileName(dataDir)}/*.json · {json.Count} 个文件 · {size:N1} MB";
            }
            case "xp":
            case "vx":
            case "vxace":
            {
                var dataDir = Path.Combine(root, "Data");
                if (!Directory.Exists(dataDir)) dataDir = Path.Combine(root, "data");
                if (!Directory.Exists(dataDir)) return "没找到 Data 目录";
                return $"{Path.GetFileName(dataDir)}/ · {Directory.EnumerateFiles(dataDir).Count()} 个文件";
            }
            case "kirikiri":
            {
                var xp3 = Directory.EnumerateFiles(root, "*.xp3", SearchOption.TopDirectoryOnly).ToList();
                if (xp3.Count == 0) return "没找到 .xp3";
                var size = xp3.Select(f => new FileInfo(f).Length).DefaultIfEmpty(0).Sum() / 1024.0 / 1024.0;
                return $"XP3 · {xp3.Count} 个归档 · {size:N1} MB";
            }
            case "twine":
            {
                var html = Directory.EnumerateFiles(root, "*.html", SearchOption.TopDirectoryOnly)
                    .OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault();
                return html is null ? "没找到 .html"
                    : $"Twine HTML · {Path.GetFileName(html)} · {new FileInfo(html).Length / 1024.0 / 1024.0:N1} MB";
            }
            case "unity":
            {
                var data = Directory.EnumerateDirectories(root, "*_Data", SearchOption.TopDirectoryOnly).FirstOrDefault();
                var meta = data is null ? null : Directory.EnumerateFiles(data, "global-metadata.dat", SearchOption.AllDirectories).FirstOrDefault();
                return data is null ? "没找到 *_Data"
                    : $"Unity · {Path.GetFileName(data)}" + (meta is null ? "（没有 global-metadata.dat）" : "（IL2CPP，只读）");
            }
            default:
                return $"未识别的打包（目录里 {Directory.EnumerateFiles(root, "*", SearchOption.TopDirectoryOnly).Count()} 个文件）";
        }
    }

    private static IEnumerable<string> PackagingNotes(string packaging)
    {
        if (packaging.Contains("加密或损坏")) yield return "这个包打不开：可能是加密 pck（目前未破）";
        if (packaging.Contains("回写不支持归档")) yield return "Ren'Py 的脚本在 .rpa 里：只能先解包成散装 .rpy 再改";
        if (packaging.Contains("IL2CPP")) yield return "Unity IL2CPP：只能提取，回写未实现";
    }

    /// <summary>各引擎支持的作弊方式。</summary>
    public static List<string> CheatKinds(string engineId) => engineId switch
    {
        "mv" => new List<string> { "宿主作弊面板（F8，GTBox 里运行游戏）", "CDP 注入（仅新版 NW.js）" },
        "mz" => new List<string> { "宿主作弊面板（F8）", "CDP 注入（--cli inject）" },
        "xp" or "vx" or "vxace" => new List<string> { "RGSS 脚本注入（Scripts.gtbox.rvdata2）" },
        "renpy" => new List<string> { "gtbox_cheats.rpy（数值改写）" },
        _ => new List<string>()
    };
}
