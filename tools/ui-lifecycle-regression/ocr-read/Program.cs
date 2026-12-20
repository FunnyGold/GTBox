using System;
using System.Linq;
using System.Threading.Tasks;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;

internal static class Program {
    static async Task<int> Main(string[] args) {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        if (args.Length > 0 && args[0] == "--list") {
            foreach (var l in OcrEngine.AvailableRecognizerLanguages) Console.WriteLine(l.LanguageTag + " | " + l.DisplayName);
            return 0;
        }
        if (args.Length < 1) { Console.WriteLine("usage: OcrRead <png> [lang]"); return 2; }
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
        Console.WriteLine(res.Text ?? "");
        return 0;
    }
}
