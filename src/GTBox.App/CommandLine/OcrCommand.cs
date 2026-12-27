using System.Diagnostics;
using System.IO;
using System.Text;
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
        // JSON/OCR文本统一以UTF-8输出，避免GBK控制台在UTF-8管道中被误读；失败不影响OCR（例如无控制台句柄时）。
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i].TrimStart('-');
            o[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        }

        var lang = o.GetValueOrDefault("lang");
        var wantJson = o.ContainsKey("json");
        var outPath = o.GetValueOrDefault("out");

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
            return Report(lines, null, wantJson, "图片 " + Path.GetFileName(image), outPath);
        }

        // ② 启动游戏 → 截窗口 → 识别 → 查词典
        if (!o.TryGetValue("game", out var path) || string.IsNullOrWhiteSpace(path))
        {
            Console.WriteLine("用法：ocr --image <图片> [--lang zh-Hans-CN] [--json] [--out <UTF8 JSON文件>]");
            Console.WriteLine("      ocr --langs                                      （列出本机可用的 OCR 语言）");
            Console.WriteLine("      ocr --game <游戏> [--seconds 8] [--lang ...] [--json] [--out <UTF8 JSON文件>]");
            Console.WriteLine("      ocr --game <游戏> --click \"I AGREE\" [--after 3]   在画面上找到文字并点它（过启动门）");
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
        var attach = o.ContainsKey("attach");
        Process? proc = null;
        if (attach)
        {
            // --attach：复用已经在跑的游戏窗口（反复交互时别每次都新开一个）
            var exeName = Path.GetFileNameWithoutExtension(det.ExePath);
            proc = Process.GetProcessesByName(exeName).FirstOrDefault();
            if (proc is null) { Console.WriteLine($"没有正在运行的 {exeName}，请先启动游戏（或去掉 --attach）。"); return 1; }
            Console.WriteLine($"附加到已在运行的游戏（PID {proc.Id}），不新开进程…");
            Thread.Sleep(800);
        }
        else
        {
            Console.WriteLine($"启动 {det.Title}（{det.EngineName}），等 {seconds} 秒后截图…");
            proc = Process.Start(new ProcessStartInfo
            {
                FileName = det.ExePath,
                WorkingDirectory = det.RootDir,
                UseShellExecute = false
            });
            if (proc is null) { Console.WriteLine("启动失败"); return 1; }
        }

        // 等到出现主窗口（最多 seconds 秒），再等 2 秒让画面稳定
        var sw = Stopwatch.StartNew();
        var waitBudget = attach ? 5 : seconds;
        while (sw.Elapsed.TotalSeconds < waitBudget && !proc.HasExited)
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

        // --click <文字>：在画面上找到这段文字并点它（用来过 18+ 警告页之类的启动门）
        if (o.TryGetValue("click", out var clickText) && !string.IsNullOrWhiteSpace(clickText))
        {
          var want = clickText.Trim();
          var times = int.TryParse(o.GetValueOrDefault("click-times", "1"), out var ct) && ct > 0 ? ct : 1;
          var wait = int.TryParse(o.GetValueOrDefault("after", "3"), out var aw) && aw >= 0 ? aw : 3;
          var rect = default(OcrService.NativeRect);
          var okRect = OcrService.TryGetWindowRect(hwnd, out rect);

          // click=center：点窗口正中间（很多 Unity 启动门是"任意点击继续"）
          if (want.Equals("center", StringComparison.OrdinalIgnoreCase))
          {
              if (!okRect) { Console.WriteLine("拿不到窗口矩形，没法点中心"); }
              else
              {
                  var ccx = (rect.Left + rect.Right) / 2;
                  var ccy = (rect.Top + rect.Bottom) / 2;
                  for (var i = 0; i < times; i++)
                  {
                      OcrService.ClickAt(hwnd, ccx, ccy);
                      Console.WriteLine($"点击窗口中心 @({ccx},{ccy})  第 {i + 1}/{times} 次");
                      Thread.Sleep(900);
                  }
              }
          }
          else
          {
              for (var round = 0; round < times; round++)
              {
                  var hitLine = ocrLines.FirstOrDefault(l => LineContains(l.Text, want));
                  if (hitLine is null)
                  {
                      Console.WriteLine(round == 0 ? $"画面里没有找到「{want}」，不点。" : $"第 {round + 1} 轮没找到「{want}」，停止。");
                      break;
                  }
                  var cx = (int)(hitLine.Left + hitLine.Width / 2) + (okRect ? rect.Left : 0);
                  var cy = (int)(hitLine.Top + hitLine.Height / 2) + (okRect ? rect.Top : 0);
                  Console.WriteLine($"点击「{hitLine.Text.Trim()}」@({cx},{cy})  第 {round + 1}/{times} 次");
                  OcrService.ClickAt(hwnd, cx, cy);
                  Thread.Sleep(1200);
                  var pngN = OcrService.CaptureWindow(hwnd);
                  if (pngN is not null)
                      ocrLines = OcrService.RecognizePngAsync(pngN, lang).GetAwaiter().GetResult();
              }
          }

          Thread.Sleep(wait * 1000);
          var png2 = OcrService.CaptureWindow(hwnd);
          if (png2 is not null)
              ocrLines = OcrService.RecognizePngAsync(png2, lang).GetAwaiter().GetResult();
        }

        if (!attach) { try { if (!proc.HasExited) proc.Kill(true); } catch { } }

        return Report(ocrLines, project, wantJson, det.Title, outPath);
    }

    /// <summary>输出识别结果；给了项目就顺带报"能查到译文多少条"。</summary>
    private static int Report(List<OcrLineText> lines, TranslationProject? project, bool wantJson, string title, string? outPath = null)
    {
        if (OcrService.LastError is not null)
            Console.WriteLine("[OCR 诊断] " + OcrService.LastError);
        var (pairs, hit) = MatchProjectLines(lines, project);

        if (wantJson || !string.IsNullOrWhiteSpace(outPath))
        {
            var json = SerializeOcrJson(title, pairs, hit);
            if (!string.IsNullOrWhiteSpace(outPath))
            {
                try
                {
                    var full = Path.GetFullPath(outPath);
                    var dir = Path.GetDirectoryName(full);
                    if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(full, json, new UTF8Encoding(false));
                    Console.WriteLine("已写入 UTF-8 JSON：" + full);
                }
                catch (Exception ex) { Console.WriteLine("写入 --out 失败：" + ex.Message); return 1; }
            }
            if (wantJson) Console.WriteLine(json);
            return pairs.Count > 0 ? 0 : 3;
        }

        Console.WriteLine($"识别到 {pairs.Count} 行" + (project is not null ? $"，其中 {hit} 行能在项目里查到译文" : ""));
        foreach (var (src, dst) in pairs)
            Console.WriteLine(dst is null ? $"  {src}" : $"  {src}  →  {dst}");
        return pairs.Count > 0 ? 0 : 3;
    }

    /// <summary>OCR CLI匹配口径：复用已测的CJK归一化并Trim；保留ASCII单词间空格。</summary>
    internal static string NormalizeForMatch(string? text)
    {
        var normalized = OcrTextNormalizer.NormalizeText(text ?? "").Trim();
        // NormalizeText 保留数字/ASCII前后的空格（保护英文单词）；用于匹配/点击时若该行含CJK/全角字符，再收拢剩余空白，
        // 这样“说 了 这 么 多 ， 18 岁”可与“说了这么多，18岁”匹配。纯英文行仍保留词间空格，避免 anykey 误命中 any。
        var hasCjk = false;
        foreach (var c in normalized)
            if ((c is >= '\u3000' and <= '\u303F') || (c is >= '\u3040' and <= '\u30FF') || (c is >= '\u3400' and <= '\u9FFF') || (c is >= '\uF900' and <= '\uFAFF') || (c is >= '\uFF00' and <= '\uFFEF')) { hasCjk = true; break; }
        return hasCjk ? new string(normalized.Where(c => !char.IsWhiteSpace(c)).ToArray()) : normalized;
    }

    /// <summary>点击目标行匹配：对OCR行与期望文字都做CJK空白归一化后不区分大小写包含。</summary>
    internal static bool LineContains(string? ocrLine, string? want)
    {
        var line = NormalizeForMatch(ocrLine);
        var w = NormalizeForMatch(want);
        return w.Length > 0 && line.Contains(w, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>OCR行→项目译文匹配（可单测）：Windows OCR字间空格归一化后与项目Original按同一口径比较；未加转/无项目保留null。</summary>
    internal static (List<(string src, string? dst)> pairs, int hit) MatchProjectLines(IReadOnlyList<OcrLineText> lines, TranslationProject? project)
    {
        var hit = 0;
        var pairs = new List<(string src, string? dst)>();
        foreach (var l in lines)
        {
            // Windows OCR 常把中文识别成“说 了 这 么 多”；复用项目已有的 CJK 空白归一化，避免词典精确匹配/中文点击全落空。
            var src = OcrTextNormalizer.NormalizeText(l.Text).Trim();
            if (src.Length == 0) src = l.Text.Trim();
            string? dst = null;
            if (project is not null)
            {
                var seg = project.Segments.FirstOrDefault(s =>
                    !string.IsNullOrWhiteSpace(s.Translated) &&
                    string.Equals(NormalizeForMatch(s.Original), NormalizeForMatch(src), StringComparison.OrdinalIgnoreCase));
                if (seg is not null) { dst = seg.Translated; hit++; }
            }
            pairs.Add((src, dst));
        }
        return (pairs, hit);
    }

    /// <summary>结构化JSON文本（UTF-8无BOM写盘用；中文保持可读，字段title/lines(text,translated)/total/matched）。</summary>
    internal static string SerializeOcrJson(string title, IReadOnlyList<(string src, string? dst)> pairs, int matched)
        => System.Text.Json.JsonSerializer.Serialize(new
        {
            title,
            lines = pairs.Select(p => new { text = p.src, translated = p.dst }),
            total = pairs.Count,
            matched
        }, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
}
