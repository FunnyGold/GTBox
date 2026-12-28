using System.IO;
using GTBox.Core.Fonts;

namespace GTBox.App;

/// <summary>G7 布局探针自测：真实系统字体（simhei/msyh 与 arial）的 hmtx 度量、换行、溢出、缺字。缺失字体时诚实跳过。</summary>
public static partial class SelfTest
{
    private static void TestFontLayout()
    {
        var winFonts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts");
        var cjk = new[] { "simhei.ttf", "msyh.ttc" }.Select(f => Path.Combine(winFonts, f)).FirstOrDefault(File.Exists);
        var arial = Path.Combine(winFonts, "arial.ttf");
        if (cjk is null)
        {
            Check("G7 布局探针：系统无中文字体（跳过）", true, "skip");
            return;
        }
        try
        {
            var wrap = FontLayoutProbe.Analyze(cjk, "你好你好你好你好", 24, boxWidth: 72, boxHeight: 0);
            var small = FontLayoutProbe.Analyze(cjk, "你好世界", 28, boxWidth: 200, boxHeight: 20);
            var ok = wrap is not null && wrap.MetricsAvailable && wrap.UnitsPerEm > 0 &&
                     wrap.Width > 0 && wrap.Height > 0 && wrap.LineCount >= 2 &&
                     !wrap.OverflowX && wrap.Width <= 72.01 && wrap.LineWidths.Count == wrap.LineCount &&
                     small is not null && small.OverflowY && small.SuggestedScale > 0 && small.SuggestedScale < 1;
            Check("G7 布局探针：CJK hmtx 度量/按框换行不超宽/高度溢出与建议缩放", ok,
                $"wrap lines={wrap?.LineCount} width={wrap?.Width} height={wrap?.Height} overflowX={wrap?.OverflowX} scale={small?.SuggestedScale}");

            var missing = FontLayoutProbe.Analyze(cjk, "中文😀𠮷", 24);
            var none = FontLayoutProbe.Analyze(Path.Combine(winFonts, "definitely-missing-font.ttf"), "x", 24);
            var arialMissing = File.Exists(arial) ? FontLayoutProbe.Analyze(arial, "中文", 24) : null;
            var missOk = missing is not null && missing.MissingGlyphCount > 0 && missing.MissingCodepoints.Count > 0 &&
                         none is null && (!File.Exists(arial) || (arialMissing is not null && arialMissing.MissingGlyphCount > 0));
            Check("G7 布局探针：缺字码点/计数（emoji或Arial缺失）/不存在字体返回null", missOk,
                $"missing={missing?.MissingGlyphCount} codepoints={string.Join(',', (missing?.MissingCodepoints ?? new List<int>()).Select(c => "U+" + c.ToString("X4")))} arialMissing={arialMissing?.MissingGlyphCount}");

            var simsunb = Path.Combine(winFonts, "simsunb.ttf");
            var seguiemj = Path.Combine(winFonts, "seguiemj.ttf");
            if (File.Exists(simsunb) && File.Exists(seguiemj))
            {
                var chain = FontLayoutProbe.Analyze(cjk, FontLayoutProbe.DefaultSample, 24, 0, 0, 0, new[] { simsunb, seguiemj });
                var chainOk = chain is not null && chain.MissingGlyphCount == 0 && chain.FontUsages.Count >= 2 &&
                              chain.FontUsages.Any(u => u.Family != chain.Family && u.Glyphs > 0) && chain.Width > 0 &&
                              chain.FallbackPaths.Count == 2;
                Check("G7 布局探针：fallback 链覆盖常用/ExtB/emoji 后缺字为0并统计各字体用量", chainOk,
                    $"missing={chain?.MissingGlyphCount} usages={string.Join("/", (chain?.FontUsages ?? new List<FontUsage>()).Select(u => u.Family + "=" + u.Glyphs))} width={chain?.Width}");
            }
            else Check("G7 布局探针：fallback链（系统缺少 simsunb/seguiemj，跳过）", true, "skip");
        }
        catch (Exception ex) { Check("G7 布局探针自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
    }
}
