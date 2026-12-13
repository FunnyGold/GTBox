using System.Diagnostics;
using System.IO;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core;
using GTBox.App.Ocr;

namespace GTBox.App.CommandLine;

/// <summary>
/// OCR 兜底通道（命令行）：拿不到文本的游戏（加密 pck / Unity / 未知引擎）用「截屏 → 识别 → 查词典」顶上。
///
/// 用法：
///   ocr --image &lt;图片&gt; [--lang zh-Hans-CN] [--game &lt;游戏&gt;] [--json]
///   ocr --game &lt;游戏&gt; [--seconds 8] [--lang ...]      （启动游戏 → 截窗口 → 识别 → 查词典）
/// </summary>
public static class OcrCommand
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

        var lang = o.GetValueOrDefault("lang");
        var wantJson = o.ContainsKey("json");

        if (o.TryGetValue("langs", out _))
        {
            var langs = OcrService.AvailableLanguages();
            Console.WriteLine($"本机可用的 OCR 语言（{langs.Count} 个）：");
            foreach (var l in langs) Console.WriteLine("  " + l);
            return 0;
        }

        // ① 只识别图片
        if (o.TryGetValue("image", out var image))
        {
            if (!File.Exists(image)) { Console.WriteLine("找不到图片：" + image); return 1; }
            var lines = OcrService.RecognizeFileAsync(image, lang).GetAwaiter().GetResult();
            return Report(lines, null, wantJson, "图片 " + Path.GetFileName(image));
        }

        // ② 启动游戏 → 截窗口 → 识别 → 查词典
        if (!o.TryGetValue("game", out var path) || string.IsNullOrWhiteSpace(path))
        {
            Console.WriteLine("用法：ocr --image <图片> [--lang zh-Hans-CN] [--json]");
            Console.WriteLine("      ocr --langs                                      （列出本机可用的 OCR 语言）");
            Console.WriteLine("      ocr --game <游戏> [--seconds 8] [--lang ...] [--json]");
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
        var gameId = LibraryStore.ComputeId(det.ExePath);
        var project = ProjectStore.Load(gameId);

        var seconds = int.TryParse(o.GetValueOrDefault("seconds", "8"), out var s) && s > 0 ? s : 8;
        Console.WriteLine($"启动 {det.Title}（{det.EngineName}），等 {seconds} 秒后截图…");

        using var proc = Process.Start(new ProcessStartInfo
        {
            FileName = det.ExePath,
            WorkingDirectory = det.RootDir,
            UseShellExecute = false
        });
        if (proc is null) { Console.WriteLine("启动失败"); return 1; }

        // 等到出现主窗口（最多 seconds 秒），再等 2 秒让画面稳定
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < seconds && !proc.HasExited)
        {
            proc.Refresh();
            if (proc.MainWindowHandle != IntPtr.Zero) break;
            Thread.Sleep(300);
        }
        Thread.Sleep(2000);
        var hwnd = OcrService.FindGameWindow(proc, det.Title);
        Console.WriteLine($"窗口句柄：0x{hwnd.ToInt64():X}（{(hwnd == IntPtr.Zero ? "没找到" : "已找到")}）");

        var (png, note) = OcrService.CaptureWindowSmart(hwnd);
        Console.WriteLine("截图：" + note);
        if (png is null) { Console.WriteLine("截图失败（窗口不可见或已关闭）"); return 2; }

        var shotPath = Path.Combine(AppPaths.DataDir, "ocr-" + gameId[..8] + ".png");
        try { File.WriteAllBytes(shotPath, png); Console.WriteLine("截图：" + shotPath); } catch { }

        var ocrLines = OcrService.RecognizePngAsync(png, lang).GetAwaiter().GetResult();
        try { if (!proc.HasExited) proc.Kill(true); } catch { }

        return Report(ocrLines, project, wantJson, det.Title);
    }

    /// <summary>输出识别结果；给了项目就顺带报"能查到译文多少条"。</summary>
    private static int Report(List<OcrLineText> lines, TranslationProject? project, bool wantJson, string title)
    {
        if (OcrService.LastError is not null)
            Console.WriteLine("[OCR 诊断] " + OcrService.LastError);
        int hit = 0;
        var pairs = new List<(string src, string? dst)>();
        foreach (var l in lines)
        {
            string? dst = null;
            if (project is not null)
            {
                var seg = project.Segments.FirstOrDefault(s =>
                    !string.IsNullOrWhiteSpace(s.Translated) &&
                    string.Equals((s.Original ?? "").Trim(), l.Text.Trim(), StringComparison.OrdinalIgnoreCase));
                if (seg is not null) { dst = seg.Translated; hit++; }
            }
            pairs.Add((l.Text, dst));
        }

        if (wantJson)
        {
            var json = System.Text.Json.JsonSerializer.Serialize(new
            {
                title,
                lines = pairs.Select(p => new { text = p.src, translated = p.dst }),
                total = pairs.Count,
                matched = hit
            }, new System.Text.Json.JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
            Console.WriteLine(json);
            return pairs.Count > 0 ? 0 : 3;
        }

        Console.WriteLine($"识别到 {pairs.Count} 行" + (project is not null ? $"，其中 {hit} 行能在项目里查到译文" : ""));
        foreach (var (src, dst) in pairs)
            Console.WriteLine(dst is null ? $"  {src}" : $"  {src}  →  {dst}");
        return pairs.Count > 0 ? 0 : 3;
    }
}
