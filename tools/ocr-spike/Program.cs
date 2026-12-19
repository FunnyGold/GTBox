using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using Windows.Media.Ocr;

namespace OcrSpike;

public static class Program
{
    private static readonly JsonSerializerOptions JsonOut = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static void Usage()
    {
        Console.WriteLine("用法：OcrSpike <command> [args]");
        Console.WriteLine("  langs [out.json]                     列出本机 OCR 语言/引擎探测/类型属性");
        Console.WriteLine("  render <outDir>                      用 System.Drawing 渲染日/英/中/竖排/小字样本");
        Console.WriteLine("  ocr <image> [--lang ja-JP] [--prod] [--json]   识别单图（--prod 复刻生产候选回退顺序）");
        Console.WriteLine("  measure <sampleDir>                  三语言引擎 × 样本冷/热耗时 + 原始文本/行/词/坐标，写 ocr-measure.json");
        Console.WriteLine("  flow <image> <lang> <workDir>        OCR→GTBox.Core.LocalTranslationServer→MockOpenAI：缓存/术语/预算闭环");
        Console.WriteLine("  hotkey                               RegisterHotKey+系统键注入+WM_HOTKEY+注销（约 1-3 秒，自动释放）");
        Console.WriteLine("  clipboard                            剪贴板读取/备份/写入标记/监听/读回/恢复");
        Console.WriteLine("  capture <outDir>                     NOACTIVATE 测试卡片→PrintWindow/CopyFromScreen→OCR");
    }

    [STAThread]
    public static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        if (args.Length == 0) { Usage(); return 1; }
        var cmd = args[0].ToLowerInvariant();
        try
        {
            switch (cmd)
            {
                case "langs": return Langs(args.Length > 1 ? args[1] : null);
                case "render": return Render(args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "ocr-spike-samples"));
                case "ocr": return OcrOne(args);
                case "measure": return Measure(args.Length > 1 ? args[1] : throw new ArgumentException("measure 需要 sampleDir")).GetAwaiter().GetResult();
                case "flow": return CoreFlow.Run(args[1], args[2], args[3]);
                case "hotkey": return HotkeySpike.Run();
                case "clipboard": return ClipboardSpike.Run();
                case "capture":
                    Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                    return CaptureSpike.Run(args.Length > 1 ? args[1] : throw new ArgumentException("capture 需要 outDir"));
                default: Usage(); return 1;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("FATAL " + ex.GetType().Name + ": " + ex.Message);
            Console.WriteLine(ex.StackTrace);
            return 99;
        }
    }

    private static int Langs(string outFile)
    {
        var sb = new StringBuilder();
        void W(string s = "") { Console.WriteLine(s); sb.AppendLine(s); }
        W("== 环境 ==");
        W($"time={DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} os={RuntimeInformation.OSDescription} arch={RuntimeInformation.ProcessArchitecture} framework={RuntimeInformation.FrameworkDescription} culture={System.Globalization.CultureInfo.CurrentUICulture.Name}");
        W($"OcrEngine.MaxImageDimension={OcrEngine.MaxImageDimension}");
        W("== OcrEngine.AvailableRecognizerLanguages（Windows.Media.Ocr 实际枚举） ==");
        var langs = OcrEngine.AvailableRecognizerLanguages.ToList();
        W($"count={langs.Count}");
        foreach (var l in langs) W($"  tag={l.LanguageTag} display={l.DisplayName} native={l.NativeName}");
        W("== TryCreateFromLanguage(tag) 探测 ==");
        foreach (var tag in new[] { "ja-JP", "ja", "en-US", "en", "zh-Hans-CN", "zh-CN", "zh-Hant-TW", "zh-HK", "ko-KR" })
        {
            var e = OcrCore.TryCreate(tag, out var err);
            W($"  {tag} => {(e is null ? "null [" + err + "]" : "OK recognizer=" + e.RecognizerLanguage.LanguageTag)}");
        }
        {
            var p = OcrCore.TryCreateProfile(out var perr);
            W($"  TryCreateFromUserProfileLanguages => {(p is null ? "null [" + perr + "]" : "OK recognizer=" + p.RecognizerLanguage.LanguageTag)}");
        }
        W("== 复刻生产 OcrService.CreateEngine(prefer)：按 prefer→zh-Hans-CN→zh-Hant-TW→ja→en-US→UserProfile 回退 ==");
        foreach (var prefer in new[] { "(null)", "ja", "ja-JP", "en-US", "zh-Hans-CN", "zh-CN", "ko-KR" })
        {
            var engine = OcrCore.CreateLikeProduction(prefer == "(null)" ? null : prefer, out var chosen, out var log);
            W($"  prefer={prefer} => chosen={(engine is null ? "null" : chosen)}  log: {log}");
        }
        W("== WinRT 类型属性（CLR 反射） ==");
        W(OcrCore.TypeShape());
        if (outFile is not null) { Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outFile))!); File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(false)); }
        return 0;
    }

    // ───────── 样本渲染 ─────────
    private static void Draw(string path, int w, int h, Color bg, Action<Graphics> draw)
    {
        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(bg);
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            draw(g);
        }
        bmp.Save(path, ImageFormat.Png);
        Console.WriteLine($"rendered {Path.GetFileName(path)} {w}x{h}");
    }

    private static int Render(string outDir)
    {
        Directory.CreateDirectory(outDir);
        foreach (var n in new[] { "ja_dialog_white.png", "ja_dialog_dark.png", "ja_small.png", "ja_vertical.png", "en_dialog.png", "zh_dialog.png", "mixed_ja_en.png" })
        {
            var p = Path.Combine(outDir, n);
            if (File.Exists(p)) File.Delete(p);
        }
        using var ink = new SolidBrush(Color.FromArgb(20, 22, 26));
        using var white = new SolidBrush(Color.FromArgb(246, 246, 242));

        Draw(Path.Combine(outDir, "ja_dialog_white.png"), 780, 300, Color.White, g =>
        {
            using var f = new Font("Yu Gothic", 40, FontStyle.Regular, GraphicsUnit.Pixel);
            g.DrawString("勇者よ、目を覚ませ。", f, ink, 24, 18);
            g.DrawString("ここは始まりの村だ。", f, ink, 24, 84);
            g.DrawString("宿屋で休んでいくかい？", f, ink, 24, 150);
            g.DrawString("薬草を三つ持っている。", f, ink, 24, 216);
        });
        Draw(Path.Combine(outDir, "ja_dialog_dark.png"), 780, 240, Color.FromArgb(27, 32, 44), g =>
        {
            using var f = new Font("Meiryo UI", 40, FontStyle.Regular, GraphicsUnit.Pixel);
            g.DrawString("おはようございます、勇者さま。", f, white, 24, 24);
            g.DrawString("今日も冒険に出かけましょう。", f, white, 24, 96);
            g.DrawString("HP 120  MP 45  Gold 300", f, white, 24, 168);
        });
        Draw(Path.Combine(outDir, "ja_small.png"), 780, 150, Color.White, g =>
        {
            using var f = new Font("Yu Gothic", 20, FontStyle.Regular, GraphicsUnit.Pixel);
            g.DrawString("小さい文字は読めるでしょうか。", f, ink, 24, 22);
            g.DrawString("宿屋で休んでいくかい？", f, ink, 24, 70);
        });
        Draw(Path.Combine(outDir, "ja_vertical.png"), 380, 400, Color.White, g =>
        {
            using var f = new Font("Yu Gothic", 36, FontStyle.Regular, GraphicsUnit.Pixel);
            var col1 = "勇者よ目を覚ませ";
            for (int i = 0; i < col1.Length; i++) g.DrawString(col1[i].ToString(), f, ink, 300, 8 + i * 43);
            var col2 = "ここは始まりの村だ";
            for (int i = 0; i < col2.Length; i++) g.DrawString(col2[i].ToString(), f, ink, 236, 8 + i * 43);
        });
        Draw(Path.Combine(outDir, "en_dialog.png"), 780, 240, Color.White, g =>
        {
            using var f1 = new Font("Arial", 34, FontStyle.Regular, GraphicsUnit.Pixel);
            using var f2 = new Font("Arial", 30, FontStyle.Regular, GraphicsUnit.Pixel);
            g.DrawString("The quick brown fox jumps over the lazy dog.", f1, ink, 24, 20);
            g.DrawString("Press any key to continue.", f1, ink, 24, 90);
            g.DrawString("HP 120 / MP 45 / Gold 300", f2, ink, 24, 160);
        });
        Draw(Path.Combine(outDir, "zh_dialog.png"), 780, 220, Color.White, g =>
        {
            using var f = new Font("Microsoft YaHei UI", 40, FontStyle.Regular, GraphicsUnit.Pixel);
            g.DrawString("勇者，你终于醒了。", f, ink, 24, 24);
            g.DrawString("这里是起始之村，先休息一下吧。", f, ink, 24, 104);
        });
        Draw(Path.Combine(outDir, "mixed_ja_en.png"), 780, 280, Color.White, g =>
        {
            using var f1 = new Font("Yu Gothic", 38, FontStyle.Regular, GraphicsUnit.Pixel);
            using var f2 = new Font("Arial", 34, FontStyle.Regular, GraphicsUnit.Pixel);
            g.DrawString("勇者よ、目を覚ませ。", f1, ink, 24, 18);
            g.DrawString("Welcome to the village.", f2, ink, 24, 88);
            g.DrawString("薬草を三つ持っている。", f1, ink, 24, 154);
            g.DrawString("Press any key to continue.", f2, ink, 24, 216);
        });
        // 实际解析到的字体族（防字体回退后不知道画了什么）
        foreach (var name in new[] { "Yu Gothic", "Meiryo UI", "Microsoft YaHei UI", "Arial" })
        {
            using var f = new Font(name, 30, FontStyle.Regular, GraphicsUnit.Pixel);
            Console.WriteLine($"font requested='{name}' resolved='{f.Name}' original='{f.OriginalFontName}' gdiCharset={f.GdiCharSet}");
        }
        Console.WriteLine($"samples_dir={Path.GetFullPath(outDir)}");
        return 0;
    }

    private static int OcrOne(string[] args)
    {
        var image = args[1];
        string lang = "ja-JP"; bool prod = false, wantJson = false;
        for (int i = 2; i < args.Length; i++)
        {
            if (args[i] == "--lang" && i + 1 < args.Length) lang = args[++i];
            else if (args[i] == "--prod") prod = true;
            else if (args[i] == "--json") wantJson = true;
        }
        var bytes = File.ReadAllBytes(image);
        OcrEngine engine; string chosen = lang, log = "";
        if (prod) { engine = OcrCore.CreateLikeProduction(lang, out chosen, out log); Console.WriteLine($"prod_create_engine prefer={lang} chosen={chosen} log={log}"); }
        else { engine = OcrCore.TryCreate(lang, out var err); if (engine is null) { Console.WriteLine($"engine null for {lang}: {err}"); return 3; } chosen = engine.RecognizerLanguage.LanguageTag; }
        if (engine is null) { Console.WriteLine("no OCR engine"); return 3; }
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var (res, info) = OcrCore.RecognizePngAsync(bytes, engine).GetAwaiter().GetResult();
        sw.Stop();
        var lines = OcrCore.ToLines(res);
        if (wantJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { image = Path.GetFileName(image), requestedLang = lang, engine = chosen, ms = sw.ElapsedMilliseconds, bitmap = info, textAngle = res.TextAngle, rawText = res.Text, lines }, JsonOut));
        }
        else
        {
            Console.WriteLine($"engine={chosen} ms={sw.ElapsedMilliseconds} bitmap={info} lineCount={lines.Count} wordCount={lines.Sum(l => l.Words.Count)}");
            Console.WriteLine($"result.Text=<<<{res.Text}>>>");
            Console.WriteLine($"result.TextAngle={res.TextAngle}");
            foreach (var l in lines)
            {
                Console.WriteLine($"LINE text='{l.Text}' rect=({l.X:0.0},{l.Y:0.0},{l.W:0.0},{l.H:0.0}) words={l.Words.Count}");
                foreach (var w in l.Words) Console.WriteLine($"   WORD text='{w.Text}' rect=({w.X:0.0},{w.Y:0.0},{w.W:0.0},{w.H:0.0})");
            }
        }
        return lines.Count > 0 ? 0 : 4;
    }

    private static async Task<int> Measure(string sampleDir)
    {
        var files = new[] { "ja_dialog_white.png", "ja_dialog_dark.png", "ja_small.png", "ja_vertical.png", "en_dialog.png", "zh_dialog.png", "mixed_ja_en.png" }.Select(n => Path.Combine(sampleDir, n)).Where(File.Exists).ToList();
        if (files.Count == 0) { Console.WriteLine("没有样本，先跑 render"); return 1; }
        var engTags = new[] { "ja-JP", "en-US", "zh-Hans-CN" };
        var results = new List<object>();
        foreach (var tag in engTags)
        {
            var engine = OcrCore.TryCreate(tag, out var err);
            if (engine is null) { Console.WriteLine($"engine {tag} null: {err}"); continue; }
            foreach (var file in files)
            {
                var bytes = File.ReadAllBytes(file);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var (res, info) = await OcrCore.RecognizePngAsync(bytes, engine);
                sw.Stop();
                long cold = sw.ElapsedMilliseconds;
                var warm = new List<long>();
                for (int i = 0; i < 3; i++)
                {
                    var sw2 = System.Diagnostics.Stopwatch.StartNew();
                    await OcrCore.RecognizePngAsync(bytes, engine);
                    sw2.Stop();
                    warm.Add(sw2.ElapsedMilliseconds);
                }
                var lines = OcrCore.ToLines(res);
                var sortedWarm = warm.OrderBy(x => x).ToList();
                Console.WriteLine($"[{tag} engine={engine.RecognizerLanguage.LanguageTag}] {Path.GetFileName(file)} {info} cold={cold}ms warm=[{string.Join(",", warm)}]ms median={sortedWarm[1]}ms lines={lines.Count} words={lines.Sum(l => l.Words.Count)}");
                Console.WriteLine($"    RAW<<<{res.Text}>>>");
                results.Add(new
                {
                    sample = Path.GetFileName(file), requestedLang = tag, engine = engine.RecognizerLanguage.LanguageTag,
                    coldMs = cold, warmMs = warm, warmMedianMs = sortedWarm[1], bitmap = info, textAngle = res.TextAngle,
                    lineCount = lines.Count, wordCount = lines.Sum(l => l.Words.Count), rawText = res.Text, lines
                });
            }
        }
        var doc = new
        {
            generatedAt = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz"),
            os = RuntimeInformation.OSDescription, arch = RuntimeInformation.ProcessArchitecture, framework = RuntimeInformation.FrameworkDescription,
            availableTags = OcrCore.AvailableTags(), maxImageDimension = OcrEngine.MaxImageDimension,
            note = "Mock-free 实测。时间含 PNG 字节→InMemoryRandomAccessStream→BitmapDecoder→SoftwareBitmap→RecognizeAsync 全路径；cold=该引擎该样本首次调用，warm=随后 3 次；单进程同机数据，非正式基准。",
            results
        };
        var outPath = Path.Combine(sampleDir, "ocr-measure.json");
        File.WriteAllText(outPath, JsonSerializer.Serialize(doc, JsonOut));
        Console.WriteLine($"wrote {outPath}");
        return 0;
    }
}
