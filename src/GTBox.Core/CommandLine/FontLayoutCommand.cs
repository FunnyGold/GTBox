using System.Text;
using System.Text.Json;
using GTBox.Core.Fonts;

namespace GTBox.Core.CommandLine;

/// <summary>G7 CLI：离线布局探针（字体 hmtx 度量 + 按框换行 + 溢出/建议缩放/缺字）。不渲染、不改游戏。</summary>
public static class FontLayoutCommand
{
    public static int Run(string[] args)
    {
        string? font = null, text = null, textFile = null;
        var fallbacks = new List<string>();
        var size = 24;
        var width = 0;
        var height = 0;
        double lineHeight = 0;
        var json = false;
        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (a == "--json") { json = true; continue; }
            if (a == "--help" || a == "-h") { PrintUsage(); return 0; }
            if (a == "--font" && i + 1 < args.Length) { font = args[++i]; continue; }
            if (a == "--fallback" && i + 1 < args.Length) { fallbacks.Add(args[++i]); continue; }
            if (a == "--text" && i + 1 < args.Length) { text = args[++i]; continue; }
            if (a == "--text-file" && i + 1 < args.Length) { textFile = args[++i]; continue; }
            if (a == "--size" && i + 1 < args.Length && int.TryParse(args[++i], out var s)) { size = s; continue; }
            if (a == "--width" && i + 1 < args.Length && int.TryParse(args[++i], out var w)) { width = w; continue; }
            if (a == "--height" && i + 1 < args.Length && int.TryParse(args[++i], out var h)) { height = h; continue; }
            if ((a == "--line-height" || a == "--lineheight") && i + 1 < args.Length &&
                double.TryParse(args[++i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lh)) { lineHeight = lh; continue; }
        }
        if (string.IsNullOrWhiteSpace(font))
        {
            PrintUsage();
            return 2;
        }
        if (!File.Exists(font))
        {
            Console.WriteLine("找不到字体文件：" + font);
            return 1;
        }
        foreach (var fb in fallbacks)
        {
            if (!File.Exists(fb))
            {
                Console.WriteLine("找不到备用字体文件：" + fb);
                return 1;
            }
        }
        if (!string.IsNullOrWhiteSpace(textFile))
        {
            if (!File.Exists(textFile))
            {
                Console.WriteLine("找不到文本文件：" + textFile);
                return 1;
            }
            try { text = File.ReadAllText(textFile, Encoding.UTF8); }
            catch (Exception ex) { Console.WriteLine("读取文本文件失败：" + ex.Message); return 1; }
        }
        text ??= FontLayoutProbe.DefaultSample;
        if (size < 1 || size > 4096 || width < 0 || height < 0 || lineHeight < 0)
        {
            Console.WriteLine("参数超出范围：--size 1..4096，--width/--height/--line-height ≥0");
            return 2;
        }
        var result = FontLayoutProbe.Analyze(font, text, size, width, height, lineHeight, fallbacks.Count > 0 ? fallbacks : null);
        if (result is null)
        {
            Console.WriteLine("字体无法解析（需要 sfnt TTF/OTF/TTC 且含 cmap；WOFF/WOFF2 不支持）：" + font);
            return 1;
        }
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }
        Console.WriteLine("字体布局探针：" + result.FontPath);
        Console.WriteLine($"  字体：{result.Family} / unitsPerEm={result.UnitsPerEm} / 字号={result.FontSize}px / 行高={result.LineHeightPx:0.##}px / hmtx={result.MetricsAvailable}");
        Console.WriteLine("  字形来源：" + string.Join(" / ", result.FontUsages.Select(u => $"{u.Family}={u.Glyphs}")) +
                          (result.FallbackPaths.Count > 0 ? $"（已加载 fallback {result.FallbackPaths.Count} 个）" : ""));
        Console.WriteLine($"  文本：{result.LineCount} 行；宽 {result.Width:0.##}px，高 {result.Height:0.##}px；框 {result.BoxWidth}×{result.BoxHeight}px");
        Console.WriteLine($"  溢出：X={result.OverflowX}，Y={result.OverflowY}；建议缩放={result.SuggestedScale:0.###}（仅按宽度/高度比例估算）");
        Console.WriteLine($"  缺字：{result.MissingGlyphCount} 处（{result.MissingCodepoints.Count} 种）" +
                          (result.MissingCodepoints.Count > 0 ? "：" + string.Join(" ", result.MissingCodepoints.Take(16).Select(c => "U+" + c.ToString("X4"))) + (result.MissingCodepoints.Count > 16 ? " …" : "") : ""));
        Console.WriteLine("  行宽：" + string.Join(" / ", result.LineWidths.Take(20).Select(w => w.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture))) + (result.LineWidths.Count > 20 ? " …" : ""));
        for (var i = 0; i < Math.Min(5, result.Lines.Count); i++)
        {
            var preview = result.Lines[i];
            if (preview.Length > 60) preview = preview[..60] + "…";
            Console.WriteLine($"  行{i + 1}：{preview}");
        }
        return 0;
    }

    private static void PrintUsage() => Console.WriteLine("用法：fontlayout --font <字体.ttf|.ttc|.otf> [--fallback <备用字体>]... [--text <文本>|--text-file <UTF8文件>] [--size 24] [--width 0] [--height 0] [--line-height 0] [--json]\n  无 --text/--text-file 时用内置常用+生僻+假名+emoji样例；fallback 可重复，按顺序取首个有字形的字体度量；仅离线度量，不渲染/不改游戏。");
}
