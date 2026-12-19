using System.Text.RegularExpressions;
using GTBox.Core.Models;

namespace GTBox.Core.Engines;

public static class TextFilter
{
    private static readonly Regex OnlySymbols = new(@"^[\s\d\p{P}\p{S}]+$", RegexOptions.Compiled);
    private static readonly Regex EscapeOnly = new(@"^(\\([A-Za-z]+(\[[^\]]*\])?)|<[^<>]{0,40}>|\{[^{}]{0,40}\})+$", RegexOptions.Compiled);
    // UNC 路径才算"像路径"：\\服务器\共享\文件。后面必须还有一层分隔符，
    // 否则会把游戏文本里以 \\ 开头的转义（\\fi*正文）也当成路径丢掉。
    private static readonly Regex UrlLike = new(@"^(https?://|www\.|\\\\[^\\/]+[\\/])", RegexOptions.Compiled);
    private static readonly Regex Cjk = new(@"[\u3040-\u30ff\u3400-\u4dbf\u4e00-\u9fff\uf900-\ufaff\uac00-\ud7af]", RegexOptions.Compiled);
    private static readonly Regex LatinWord = new(@"[A-Za-z]{2,}", RegexOptions.Compiled);
    // 任意语种的"实词"：拉丁之外的俄/泰/阿拉伯/希腊/希伯来等也都能被认成正文。
    // 原来只认 CJK 或拉丁 —— ru/th/ar 的正文会被整条丢掉（ShouldTranslate 返回 false）。
    private static readonly Regex AnyWord = new(@"[\p{L}]{2,}", RegexOptions.Compiled);

    public static bool ShouldTranslate(string? text, ExtractionOptions options)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim();
        if (t.Length == 0) return false;
        if (t.Length > 4000) return false;
        if (t.StartsWith("//") || t.StartsWith("/*")) return false;
        if (UrlLike.IsMatch(t)) return false;
        // <br> / <b> 这类纯标签丢掉；但 <小标识：啊～～> 这种是插件标签里带着要翻译的文案，不能丢
        if (t.StartsWith('<') && t.EndsWith('>') && !t.Contains(' ') && !ContainsCjk(t)) return false;
        // 只有"纯控制码"才算没有正文。\n<\c[4]男人> 的「男人」、<Mini Label: 温室> 的「温室」
        // 都是要翻译的文案（插件会把标签值显示出来），一并丢掉就是"提取不全"。
        if (!ContainsCjk(t) && EscapeOnly.IsMatch(t)) return false;
        if (!options.SkipNonLinguistic) return true;
        if (OnlySymbols.IsMatch(t)) return false;
        if (Cjk.IsMatch(t)) return true;
        if (AnyWord.IsMatch(t) && t.Length >= 2) return true;
        return false;
    }

    public static bool ContainsCjk(string text) => Cjk.IsMatch(text);

    public static bool LooksJapanese(string text) =>
        Regex.IsMatch(text, @"[\u3040-\u30ff]");

    /// <summary>粗略判断整段文本的主语言，用于“自动识别源语言”。</summary>
    public static string GuessLanguage(IEnumerable<string> samples)
    {
        int kana = 0, han = 0, hangul = 0, latin = 0, cyrillic = 0, thai = 0, arabic = 0, total = 0;
        foreach (var s in samples.Take(400))
        {
            foreach (var c in s)
            {
                total++;
                if (c >= '\u3040' && c <= '\u30ff') kana++;
                else if (c >= '\u4e00' && c <= '\u9fff') han++;
                else if (c >= '\uac00' && c <= '\ud7af') hangul++;
                else if (c >= '\u0400' && c <= '\u04ff') cyrillic++;
                else if (c >= '\u0e00' && c <= '\u0e7f') thai++;
                else if (c >= '\u0600' && c <= '\u06ff') arabic++;
                else if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')) latin++;
            }
        }
        if (total == 0) return "ja";
        if (kana > total * 0.02) return "ja";
        if (hangul > total * 0.05) return "ko";
        if (cyrillic > total * 0.1) return "ru";
        if (thai > total * 0.2) return "th";
        if (arabic > total * 0.2) return "ar";
        if (han > latin * 0.5) return "zh-CN";
        return "en";
    }
}
