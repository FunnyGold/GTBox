using System.Text;

namespace GTBox.Core.Fonts;

/// <summary>G7 离线布局探针结果：基于字体 hmtx 度量估算文本宽度/换行/溢出，不代表引擎实际渲染/字形轮廓/字距调整。</summary>
public sealed record FontLayoutResult(
    string FontPath,
    string Family,
    int UnitsPerEm,
    int FontSize,
    double LineHeightPx,
    int BoxWidth,
    int BoxHeight,
    double Width,
    double Height,
    int LineCount,
    IReadOnlyList<string> Lines,
    IReadOnlyList<double> LineWidths,
    bool OverflowX,
    bool OverflowY,
    int MissingGlyphCount,
    IReadOnlyList<int> MissingCodepoints,
    double SuggestedScale,
    bool MetricsAvailable);

/// <summary>
/// G7 布局探针：按字体 advance width（hmtx）估算中文/英文/emoji 混排宽度，按文本框行宽贪心换行（CJK 逐字、英文按词），
/// 给出溢出/建议缩放/缺字码点。用于区分“无字形”与“文字过长裁切”；不解析 glyph 轮廓、不做 kerning/复杂 shaping。
/// </summary>
public static class FontLayoutProbe
{
    public const string DefaultSample = "常用汉字：你好，世界！生僻字：𠮷𠀀𪚥；假名：こんにちは；emoji：😀🎮✔★";

    private readonly record struct Token(string Text, double Width, bool IsSpace);

    public static FontLayoutResult? Analyze(string fontPath, string? text, int fontSize,
        int boxWidth = 0, int boxHeight = 0, double lineHeightPx = 0)
    {
        var font = TrueTypeFont.Load(fontPath);
        if (font is null) return null;
        fontSize = Math.Clamp(fontSize, 1, 4096);
        boxWidth = Math.Max(0, boxWidth);
        boxHeight = Math.Max(0, boxHeight);
        var scale = (double)fontSize / Math.Max(1, font.UnitsPerEm);
        var input = text ?? "";
        var (tokens, missingOccurrences, missingSet) = Tokenize(font, input, scale);
        var (lines, lineWidths) = Layout(tokens, font, scale, boxWidth);

        double width = 0;
        foreach (var w in lineWidths) if (w > width) width = w;
        double naturalLine = (font.Ascender - font.Descender + Math.Max(0, font.LineGap)) * scale;
        if (naturalLine < fontSize * 0.5 || naturalLine > fontSize * 4.0) naturalLine = fontSize * 1.2;
        var lh = lineHeightPx > 0 ? lineHeightPx : naturalLine;
        var height = lines.Count * lh;
        var overflowX = boxWidth > 0 && width > boxWidth + 0.01;
        var overflowY = boxHeight > 0 && height > boxHeight + 0.01;
        var fit = 1.0;
        if (boxWidth > 0 && width > 0) fit = Math.Min(fit, boxWidth / width);
        if (boxHeight > 0 && height > 0) fit = Math.Min(fit, boxHeight / height);
        fit = Math.Round(Math.Clamp(fit, 0, 1), 3);

        return new FontLayoutResult(
            fontPath,
            string.IsNullOrWhiteSpace(font.FamilyHint) ? Path.GetFileNameWithoutExtension(fontPath) : font.FamilyHint,
            font.UnitsPerEm,
            fontSize,
            Math.Round(lh, 3),
            boxWidth,
            boxHeight,
            Math.Round(width, 3),
            Math.Round(height, 3),
            lines.Count,
            lines,
            lineWidths.Select(w => Math.Round(w, 3)).ToList(),
            overflowX,
            overflowY,
            missingOccurrences,
            missingSet.ToList(),
            fit,
            font.HasHorizontalMetrics);
    }

    private static (List<Token> Tokens, int MissingOccurrences, SortedSet<int> MissingSet) Tokenize(TrueTypeFont font, string text, double scale)
    {
        var tokens = new List<Token>();
        var missingOccurrences = 0;
        var missingSet = new SortedSet<int>();
        var word = new StringBuilder();
        double wordWidth = 0;
        void FlushWord()
        {
            if (word.Length == 0) return;
            tokens.Add(new Token(word.ToString(), wordWidth, false));
            word.Clear();
            wordWidth = 0;
        }
        void AddSingle(int cp, string s, bool isSpace)
        {
            var w = AdvanceWidth(font, cp, scale, ref missingOccurrences, missingSet);
            if (isSpace) tokens.Add(new Token(s, w, true));
            else tokens.Add(new Token(s, w, false));
        }
        foreach (var rune in text.EnumerateRunes())
        {
            var cp = rune.Value;
            if (cp == '\r') continue;
            if (cp == '\n')
            {
                FlushWord();
                tokens.Add(new Token("\n", 0, false));
                continue;
            }
            if (cp == ' ' || cp == '\t')
            {
                FlushWord();
                AddSingle(cp, rune.ToString(), true);
                continue;
            }
            if (IsBreakable(cp))
            {
                FlushWord();
                AddSingle(cp, rune.ToString(), false);
                continue;
            }
            word.Append(rune.ToString());
            wordWidth += AdvanceWidth(font, cp, scale, ref missingOccurrences, missingSet);
        }
        FlushWord();
        return (tokens, missingOccurrences, missingSet);
    }

    private static (List<string> Lines, List<double> Widths) Layout(List<Token> tokens, TrueTypeFont font, double scale, int boxWidth)
    {
        var lines = new List<string>();
        var widths = new List<double>();
        var cur = new StringBuilder();
        double curW = 0;
        void Flush()
        {
            lines.Add(cur.ToString().TrimEnd());
            widths.Add(curW);
            cur.Clear();
            curW = 0;
        }
        foreach (var t in tokens)
        {
            if (t.Text == "\n")
            {
                Flush();
                continue;
            }
            if (t.IsSpace)
            {
                if (cur.Length == 0) continue;
                cur.Append(t.Text == "\t" ? "    " : " ");
                curW += t.Width * (t.Text == "\t" ? 4 : 1);
                continue;
            }
            if (boxWidth > 0 && cur.Length > 0 && curW + t.Width > boxWidth)
                Flush();
            if (boxWidth > 0 && t.Width > boxWidth && t.Text.Length > 1)
            {
                // 单词本身比框宽：逐字符断开，避免整词溢出。
                foreach (var rune in t.Text.EnumerateRunes())
                {
                    var w = GlyphWidth(font, rune.Value, scale);
                    if (cur.Length > 0 && curW + w > boxWidth) Flush();
                    cur.Append(rune.ToString());
                    curW += w;
                }
                continue;
            }
            cur.Append(t.Text);
            curW += t.Width;
        }
        if (cur.Length > 0 || lines.Count == 0) Flush();
        return (lines, widths);
    }

    private static double GlyphWidth(TrueTypeFont font, int cp, double scale)
    {
        var has = font.TryGetGlyphId(cp, out var gid);
        var adv = has ? font.GetAdvanceWidth(gid) : font.GetAdvanceWidth(0);
        if (!font.HasHorizontalMetrics) adv = Math.Max(1, font.UnitsPerEm / 2);
        else if (adv <= 0 && !has) adv = Math.Max(1, font.UnitsPerEm / 2);
        return adv * scale;
    }

    private static double AdvanceWidth(TrueTypeFont font, int cp, double scale, ref int missingOccurrences, SortedSet<int> missingSet)
    {
        var has = font.TryGetGlyphId(cp, out var gid);
        if (!has)
        {
            missingOccurrences++;
            missingSet.Add(cp);
        }
        var adv = has ? font.GetAdvanceWidth(gid) : font.GetAdvanceWidth(0);
        if (!font.HasHorizontalMetrics) adv = Math.Max(1, font.UnitsPerEm / 2);
        else if (adv <= 0 && !has) adv = Math.Max(1, font.UnitsPerEm / 2);
        return adv * scale;
    }

    private static bool IsBreakable(int cp)
    {
        if (cp >= 0x2E80 && cp <= 0x9FFF) return true;   // CJK radicals / kana / CJK unified
        if (cp >= 0xAC00 && cp <= 0xD7AF) return true;   // Hangul
        if (cp >= 0xF900 && cp <= 0xFAFF) return true;   // compatibility ideographs
        if (cp >= 0xFF00 && cp <= 0xFFEF) return true;   // fullwidth forms
        if (cp >= 0x20000 && cp <= 0x3FFFF) return true; // Ext B+
        if (cp >= 0x1F000 && cp <= 0x1FAFF) return true; // emoji/symbols
        return false;
    }
}
