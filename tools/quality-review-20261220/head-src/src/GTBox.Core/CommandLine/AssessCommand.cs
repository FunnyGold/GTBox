using System.Diagnostics;
using System.IO;
using System.Text.Json;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Saves;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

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
    /// <summary>抽样原文里"已经是中文"的比例（0~1）。用来判断这个游戏是不是已经汉化过。</summary>
    public double ChineseShare { get; set; }
    public int Sampled { get; set; }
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

        var timeoutSec = int.TryParse(o.GetValueOrDefault("timeout", "180"), out var t) && t > 0 ? t : 180;
        var wantJson = o.ContainsKey("json");
        var extract = !o.ContainsKey("no-extract");

        // ── 批量：--scan <目录> ──
        if (o.TryGetValue("scan", out var scanDir))
        {
            if (!Directory.Exists(scanDir)) { Console.WriteLine("目录不存在：" + scanDir); return 1; }
            var depth = int.TryParse(o.GetValueOrDefault("depth", "2"), out var d) && d > 0 ? d : 2;
            var list = Scan(scanDir, depth, timeoutSec, extract);
            if (wantJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(list, JsonOpts));
                return list.Any(r => r.Error is not null) ? 2 : 0;
            }
            Console.WriteLine($"目录：{scanDir}（深度 {depth}，找到 {list.Count} 个游戏）");
            if (!extract) Console.WriteLine("  注：--no-extract 只读包头，「能力」是引擎声明值（加密包可能实际提不出）");
            if (list.Count == 0) { Console.WriteLine("  没识别出游戏（可试 --depth 3，或直接 --game 指定具体目录）"); return 0; }
            var rows = new List<string[]>
            {
                new[] { "游戏", "引擎", "能力", "实测提取", "已汉化", "耗时" }
            };
            foreach (var r in list)
            {
                var caps = r.Capabilities;
                rows.Add(new[]
                {
                    r.Title,
                    r.EngineName.Length > 0 ? r.EngineName : r.EngineId,
                    caps.Count == 0 ? "只读/未支持" : string.Join("·", caps),
                    r.Error is not null ? "失败" : (extract ? $"{r.Segments:N0} 条" : "未测"),
                    !extract || r.Sampled == 0 ? "-" : r.ChineseShare >= 0.8 ? "是" : r.ChineseShare >= 0.3 ? "部分" : "否",
                    extract ? $"{r.Seconds:F1}s" : ""
                });
            }
            PrintTable(rows);
            var okCount = list.Count(r => r.Error is null);
            Console.WriteLine($"汇总：{okCount} 个可处理 / {list.Count - okCount} 个有问题");
            foreach (var r in list.Where(x => x.Error is not null))
                Console.WriteLine($"  ! {r.Title}：{r.Error}");
            return list.Any(r => r.Error is not null) ? 2 : 0;
        }

        // ── 单个：--game <目录或 exe> ──
        if (!o.TryGetValue("game", out var path) || string.IsNullOrWhiteSpace(path))
        {
            Console.WriteLine("用法：assess --game <游戏目录或exe> [--json] [--timeout 180] [--no-extract]");
            Console.WriteLine("      assess --scan <目录> [--depth 2] [--json] [--timeout 60] [--no-extract]");
            Console.WriteLine("  只读：识别引擎/打包格式/能力，并试提取一次统计条数（不建项目、不改文件）");
            return 1;
        }

        AssessReport report;
        try
        {
            report = Probe(path, timeoutSec, extract);
        }
        catch (Exception ex)
        {
            Console.WriteLine("体检失败：" + ex.Message);
            return 1;
        }

        if (wantJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(report, JsonOpts));
            return report.Error is null ? 0 : 2;
        }

        Console.WriteLine($"游戏：{report.Title}");
        Console.WriteLine($"  引擎：{report.EngineName}（{report.EngineId}，置信度 {report.Confidence}）");
        Console.WriteLine($"  主程序：{report.ExePath}");
        Console.WriteLine($"  打包：{report.Packaging}");
        var capsOne = report.Capabilities;
        Console.WriteLine($"  能力：{(capsOne.Count == 0 ? "只读/未支持" : string.Join(" · ", capsOne))}");
        if (report.Cheats.Count > 0) Console.WriteLine($"  作弊方式：{string.Join("、", report.Cheats)}");
        Console.WriteLine(report.Error is not null ? $"  实测提取：失败（{report.Error}）"
            : extract ? $"  实测提取：{report.Segments:N0} 条 / {report.Files:N0} 个文件（{report.Seconds:F1} 秒）"
            : "  实测提取：未测（--no-extract）");
        if (report.Sampled > 0) Console.WriteLine($"  原文中文：{report.ChineseShare:P0}（抽样 {report.Sampled} 段）");
        if (report.Warnings > 0) Console.WriteLine($"  提取警告：{report.Warnings} 条");
        foreach (var n in report.Notes) Console.WriteLine($"  备注：{n}");
        return report.Error is null ? 0 : 2;
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>等宽表格（中文按 2 列算）。</summary>
    private static void PrintTable(List<string[]> rows)
    {
        if (rows.Count == 0) return;
        var cols = rows.Max(r => r.Length);
        var widths = new int[cols];
        foreach (var row in rows)
            for (var c = 0; c < row.Length; c++)
                widths[c] = Math.Max(widths[c], DisplayWidth(row[c]));
        foreach (var row in rows)
        {
            var sb = new System.Text.StringBuilder("  ");
            for (var c = 0; c < cols; c++)
            {
                var cell = c < row.Length ? row[c] : "";
                sb.Append(cell);
                sb.Append(' ', Math.Max(0, widths[c] - DisplayWidth(cell)) + 2);
            }
            Console.WriteLine(sb.ToString().TrimEnd());
        }
    }

    private static int DisplayWidth(string s)
    {
        var w = 0;
        foreach (var ch in s) w += ch >= 0x1100 && (ch <= 0x115F || (ch >= 0x2E80 && ch <= 0xA4CF) || (ch >= 0xAC00 && ch <= 0xD7A3) || (ch >= 0xF900 && ch <= 0xFAFF) || (ch >= 0xFE30 && ch <= 0xFE6F) || (ch >= 0xFF00 && ch <= 0xFF60) || (ch >= 0xFFE0 && ch <= 0xFFE6)) ? 2 : 1;
        return w;
    }

    /// <summary>体检（不打印）。失败只体现在 <see cref="AssessReport.Error"/>。</summary>
    public static AssessReport Probe(string path, int timeoutSec = 180, bool extract = true)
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
            Title = BetterTitle(det),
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
        if (!extract)
        {
            report.Notes.Add("未实测提取（--no-extract）");
            if (report.Sampled >= 30)
        {
            if (report.ChineseShare >= 0.8)
                report.Notes.Add($"原文 {report.ChineseShare:P0} 是中文：这个游戏看起来已经汉化过了，重做前先确认");
            else if (report.ChineseShare >= 0.3)
                report.Notes.Add($"原文 {report.ChineseShare:P0} 是中文：部分已汉化（可能只汉化了一部分）");
        }
        report.Notes.AddRange(PackagingNotes(report.Packaging));
            return report;
        }
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSec));
            var res = adapter.Extract(game, new ExtractionOptions { SourceLang = "en" },
                new Progress<string>(m => lastMessage = m), cts.Token);
            report.Segments = res.Segments.Count;
            report.Files = res.FilesScanned;
            report.Warnings = res.Warnings.Count;
            // 抽样看原文是不是已经是中文（判断"这游戏已经汉化过"）
            var sample = res.Segments.Where(sg => !string.IsNullOrWhiteSpace(sg.Original)).Take(400).ToList();
            if (sample.Count > 0)
            {
                var zh = sample.Count(sg => LangDetect.Detect(sg.Original) == LangKind.Chinese);
                report.Sampled = sample.Count;
                report.ChineseShare = Math.Round((double)zh / sample.Count, 3);
            }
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
        if (report.Sampled >= 30)
        {
            if (report.ChineseShare >= 0.8)
                report.Notes.Add($"原文 {report.ChineseShare:P0} 是中文：这个游戏看起来已经汉化过了，重做前先确认");
            else if (report.ChineseShare >= 0.3)
                report.Notes.Add($"原文 {report.ChineseShare:P0} 是中文：部分已汉化（可能只汉化了一部分）");
        }
        report.Notes.AddRange(PackagingNotes(report.Packaging));
        return report;
    }

    /// <summary>批量体检：扫一个目录（默认 2 层）里的所有游戏。</summary>
    public static List<AssessReport> Scan(string dir, int depth = 2, int timeoutSec = 60, bool extract = true)
    {
        var list = new List<AssessReport>();
        foreach (var det in EngineDetector.ScanFolder(dir, depth))
        {
            // ScanFolder 只保证 RootDir/EngineId：ExePath 可能为空，这里补找主程序
            var exe = !string.IsNullOrEmpty(det.ExePath) && File.Exists(det.ExePath)
                ? det.ExePath
                : EngineDetector.FindCandidateExes(det.RootDir).FirstOrDefault();
            if (exe is null || !File.Exists(exe))
            {
                list.Add(new AssessReport
                {
                    Title = Path.GetFileName(det.RootDir), EngineId = det.EngineId,
                    EngineName = det.EngineName, RootDir = det.RootDir,
                    Error = "目录里没找到可执行主程序"
                });
                continue;
            }
            try { list.Add(Probe(exe, timeoutSec, extract)); }
            catch (Exception ex)
            {
                list.Add(new AssessReport
                {
                    Title = det.Title, EngineId = det.EngineId, EngineName = det.EngineName,
                    ExePath = exe, RootDir = det.RootDir, Error = ex.GetType().Name + "：" + ex.Message
                });
            }
        }
        return list;
    }

    /// <summary>「完结」「未玩」「PC」这类分类夹被当成游戏时，用 exe 名当标题更清楚。</summary>
    private static readonly HashSet<string> CategoryDirs = new(StringComparer.OrdinalIgnoreCase)
    {
        "完结", "未玩", "玩一半", "合集", "New", "老画风", "PC", "ACT", "RPG", "SLG",
        "ADV", "其他", "其它", "游戏", "Games", "games", "bin", "win32", "win64"
    };

    private static string BetterTitle(DetectedEngine det)
    {
        var dirName = Path.GetFileName(det.RootDir.TrimEnd('\\', '/'));
        var exeStem = Path.GetFileNameWithoutExtension(det.ExePath);
        if (string.IsNullOrWhiteSpace(dirName)) return det.Title;
        if (CategoryDirs.Contains(dirName) && !string.IsNullOrWhiteSpace(exeStem)) return exeStem;
        return string.IsNullOrWhiteSpace(det.Title) ? dirName : det.Title;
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
        if (packaging.Contains("IL2CPP")) yield return "Unity IL2CPP：只能提取，回写未实现（中文走下面的运行时路线）";
        // Unity 的正确中文路线是运行时替换（XUnity）。看到"只读"容易以为没救，这里直接给出下一步。
        if (packaging.StartsWith("Unity", StringComparison.OrdinalIgnoreCase))
        {
            yield return "中文路线：xunity --install（装 BepInEx+XUnity）→ extract/translate → xunity --export auto";
            yield return "（IL2CPP 需要 BepInEx 6 BE，GTBox 只给手动步骤，不自动装）";
        }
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
