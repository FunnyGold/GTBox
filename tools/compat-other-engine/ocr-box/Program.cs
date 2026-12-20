using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;

internal static class Program {
    static async Task<int> Main(string[] args) {
        Console.OutputEncoding = new UTF8Encoding(false);
        if (args.Length < 1) { Console.WriteLine("usage: OcrBox <png> [lang]"); return 2; }
        string path = System.IO.Path.GetFullPath(args[0]);
        string lang = args.Length > 1 ? args[1] : "";
        OcrEngine engine = null;
        foreach (var tag in new[] { lang, "zh-Hans-CN", "zh-CN", "en-US", "ja-JP" }.Where(t => !string.IsNullOrWhiteSpace(t))) {
            try { engine = OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language(tag)); } catch { }
            if (engine != null) break;
        }
        if (engine == null) engine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine == null) { Console.WriteLine("NO_OCR_ENGINE"); return 3; }
        var file = await StorageFile.GetFileFromPathAsync(path);
        using var stream = await file.OpenAsync(FileAccessMode.Read);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        using var bmp = await decoder.GetSoftwareBitmapAsync();
        var res = await engine.RecognizeAsync(bmp);
        Console.WriteLine("ENGINE=" + engine.RecognizerLanguage.LanguageTag);
        Console.WriteLine("TEXT=" + (res.Text ?? "").Replace("\n", " "));
        foreach (var line in res.Lines) {
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = 0, y1 = 0;
            foreach (var w in line.Words) {
                var r = w.BoundingRect;
                x0 = Math.Min(x0, (int)r.X); y0 = Math.Min(y0, (int)r.Y);
                x1 = Math.Max(x1, (int)(r.X + r.Width)); y1 = Math.Max(y1, (int)(r.Y + r.Height));
            }
            Console.WriteLine($"BOX\t{x0}\t{y0}\t{x1 - x0}\t{y1 - y0}\t{line.Text}");
        }
        return 0;
    }
}
