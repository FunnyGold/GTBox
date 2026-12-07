using System.Text.RegularExpressions;
using GTBox.Core.Models;

namespace GTBox.Core.Engines;

public static class TextFilter
{
    private static readonly Regex OnlySymbols = new(@"^[\s\d\p{P}\p{S}]+$", RegexOptions.Compiled);
    private static readonly Regex EscapeOnly = new(@"^(\\([A-Za-z]+(\[[^\]]*\])?)|<[^<>]{0,40}>|\{[^{}]{0,40}\})+$", RegexOptions.Compiled);
    private static readonly Regex UrlLike = new(@"^(https?://|\\\\|www\.)", RegexOptions.Compiled);
    private static readonly Regex Cjk = new(@"[\u3040-\u30ff\u3400-\u4dbf\u4e00-\u9fff\uf900-\ufaff\uac00-\ud7af]", RegexOptions.Compiled);
    private static readonly Regex LatinWord = new(@"[A-Za-z]{2,}", RegexOptions.Compiled);

    public static bool ShouldTranslate(string? text, ExtractionOptions options)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim();
        if (t.Length == 0) return false;
        if (t.Length > 4000) return false;
        if (t.StartsWith("//") || t.StartsWith("/*")) return false;
        if (UrlLike.IsMatch(t)) return false;
        if (t.StartsWith('<') && t.EndsWith('>') && !t.Contains(' ')) return false;
        if (EscapeOnly.IsMatch(t)) return false;
        if (!options.SkipNonLinguistic) return true;
        if (OnlySymbols.IsMatch(t)) return false;
        if (Cjk.IsMatch(t)) return true;
        if (LatinWord.IsMatch(t) && t.Length >= 2) return true;
        return false;
    }

    public static bool ContainsCjk(string text) => Cjk.IsMatch(text);

    public static bool LooksJapanese(string text) =>
        Regex.IsMatch(text, @"[\u3040-\u30ff]");

    /// <summary>粗略判断整段文本的主语言，用于“自动识别源语言”。</summary>
    public static string GuessLanguage(IEnumerable<string> samples)
    {
        int kana = 0, han = 0, hangul = 0, latin = 0, cyrillic = 0, total = 0;
        foreach (var s in samples.Take(400))
        {
            foreach (var c in s)
            {
                total++;
                if (c >= '\u3040' && c <= '\u30ff') kana++;
                else if (c >= '\u4e00' && c <= '\u9fff') han++;
                else if (c >= '\uac00' && c <= '\ud7af') hangul++;
                else if (c >= '\u0400' && c <= '\u04ff') cyrillic++;
                else if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')) latin++;
            }
        }
        if (total == 0) return "ja";
        if (kana > total * 0.02) return "ja";
        if (hangul > total * 0.05) return "ko";
        if (cyrillic > total * 0.1) return "ru";
        if (han > latin * 0.5) return "zh-CN";
        return "en";
    }
}
