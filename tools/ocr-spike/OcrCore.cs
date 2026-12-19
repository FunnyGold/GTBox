using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace OcrSpike;

public sealed record WordInfo(string Text, double X, double Y, double W, double H);
public sealed record LineInfo(string Text, double X, double Y, double W, double H, List<WordInfo> Words);

/// <summary>独立 Windows.Media.Ocr 封装；解码方式与生产 OcrService.RecognizePngAsync 一致（内存流，不落盘、不依赖 StorageFile）。</summary>
public static class OcrCore
{
    public static IReadOnlyList<string> AvailableTags()
    {
        try { return OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag).ToList(); }
        catch { return Array.Empty<string>(); }
    }

    public static OcrEngine TryCreate(string tag, out string error)
    {
        error = null;
        try
        {
            var lang = new Language(tag);
            var engine = OcrEngine.TryCreateFromLanguage(lang);
            if (engine is null) error = "TryCreateFromLanguage 返回 null（语言包未安装、不支持或标签不匹配）";
            return engine;
        }
        catch (Exception ex) { error = ex.GetType().Name + ": " + ex.Message; return null; }
    }

    public static OcrEngine TryCreateProfile(out string error)
    {
        error = null;
        try
        {
            var engine = OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine is null) error = "TryCreateFromUserProfileLanguages 返回 null";
            return engine;
        }
        catch (Exception ex) { error = ex.GetType().Name + ": " + ex.Message; return null; }
    }

    /// <summary>复刻生产 OcrService.CreateEngine 的候选顺序，用来观察 prefer 标签不匹配时会回退到哪个引擎。</summary>
    public static OcrEngine CreateLikeProduction(string prefer, out string chosenTag, out string log)
    {
        chosenTag = null; log = "";
        foreach (var tag in new[] { prefer, "zh-Hans-CN", "zh-Hant-TW", "ja", "en-US" })
        {
            if (string.IsNullOrWhiteSpace(tag)) continue;
            var e = TryCreate(tag, out var err);
            log += $"[{tag}: {(e is null ? "null(" + err + ")" : "OK→" + e.RecognizerLanguage.LanguageTag)}] ";
            if (e is not null) { chosenTag = e.RecognizerLanguage.LanguageTag; return e; }
        }
        var p = TryCreateProfile(out var perr);
        log += $"[profile: {(p is null ? "null(" + perr + ")" : "OK→" + p.RecognizerLanguage.LanguageTag)}]";
        if (p is not null) chosenTag = p.RecognizerLanguage.LanguageTag;
        return p;
    }

    /// <summary>与生产相同的字节→InMemoryRandomAccessStream→BitmapDecoder→SoftwareBitmap→RecognizeAsync 路径。</summary>
    public static async Task<(OcrResult result, string bitmapInfo)> RecognizePngAsync(byte[] png, OcrEngine engine)
    {
        using var ras = new InMemoryRandomAccessStream();
        using (var outStream = ras.GetOutputStreamAt(0))
        using (var dw = new DataWriter(outStream))
        {
            dw.WriteBytes(png);
            await dw.StoreAsync();
            await dw.FlushAsync();
        }
        var decoder = await BitmapDecoder.CreateAsync(ras);
        using var bitmap = await decoder.GetSoftwareBitmapAsync();
        var info = $"{bitmap.BitmapPixelFormat}/{bitmap.BitmapAlphaMode} {bitmap.PixelWidth}x{bitmap.PixelHeight}";
        // Windows OCR 对过小/过大图像有 PixelWidth 限制，超过 MaxImageDimension 会抛；由调用方决定缩放。
        var result = await engine.RecognizeAsync(bitmap);
        return (result, info);
    }

    public static List<LineInfo> ToLines(OcrResult result)
        => result.Lines.Select(l =>
        {
            var ws = l.Words.Select(w => new WordInfo(w.Text, w.BoundingRect.X, w.BoundingRect.Y, w.BoundingRect.Width, w.BoundingRect.Height)).ToList();
            double x = ws.Count > 0 ? ws.Min(w => w.X) : 0, y = ws.Count > 0 ? ws.Min(w => w.Y) : 0;
            double r = ws.Count > 0 ? ws.Max(w => w.X + w.W) : 0, b = ws.Count > 0 ? ws.Max(w => w.Y + w.H) : 0;
            return new LineInfo(l.Text, x, y, r - x, b - y, ws);
        }).ToList();

    public static string TypeShape()
    {
        var sb = new StringBuilder();
        foreach (var t in new[] { typeof(OcrResult), typeof(OcrLine), typeof(OcrWord) })
        {
            sb.AppendLine(t.FullName + " props: " + string.Join(", ", t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name + ":" + p.PropertyType.Name)));
        }
        sb.AppendLine("OcrEngine.MaxImageDimension=" + OcrEngine.MaxImageDimension);
        sb.AppendLine("OcrEngine props: " + string.Join(", ", typeof(OcrEngine).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name + ":" + p.PropertyType.Name)));
        return sb.ToString();
    }
}
