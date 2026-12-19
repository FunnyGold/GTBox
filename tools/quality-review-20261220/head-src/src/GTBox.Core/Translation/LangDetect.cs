using System.Text;

namespace GTBox.Core.Translation;

public enum LangKind
{
    Unknown = 0,
    Japanese,
    Chinese,
    English,
    Russian,
    Korean,
    Thai,
    Arabic,
    Other
}

/// <summary>
/// 按字符集粗略判断一段原文是哪国语言。够用来区分游戏里混排的多语言文本，不做统计模型。
/// </summary>
public static class LangDetect
{
    public static LangKind Detect(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return LangKind.Unknown;

        int kana = 0, han = 0, latin = 0, cyrillic = 0, hangul = 0, thai = 0, arabic = 0, other = 0;

        foreach (var ch in text)
        {
            if (ch is ' ' or '\t' or '\r' or '\n') continue;
            var c = (int)ch;
            if (c >= 0x3040 && c <= 0x30FF) kana++;             // 平假名 + 片假名
            else if (c >= 0x4E00 && c <= 0x9FFF) han++;          // 汉字
            else if (c >= 0x31F0 && c <= 0x31FF) kana++;         // 片假名扩展
            else if (c >= 0xAC00 && c <= 0xD7AF) hangul++;       // 韩文音节
            else if (c >= 0x1100 && c <= 0x11FF) hangul++;
            else if (c >= 0x0400 && c <= 0x04FF) cyrillic++;
            else if (c >= 0x0E00 && c <= 0x0E7F) thai++;
            else if (c >= 0x0600 && c <= 0x06FF) arabic++;
            else if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') ||
                     (c >= 0x00C0 && c <= 0x024F)) latin++;
            else if (c >= 0x3000 && c <= 0x303F) { }             // 全角标点，忽略
            else if (char.IsPunctuation(ch) || char.IsSymbol(ch) || char.IsDigit(ch)) { }
            else other++;
        }

        var total = kana + han + latin + cyrillic + hangul + thai + arabic + other;
        if (total == 0) return LangKind.Unknown;

        // 只要有假名就按日语算（日语里汉字和假名混排）
        if (kana > 0 && kana * 10 >= total) return LangKind.Japanese;
        if (kana > 0) return LangKind.Japanese;
        if (hangul > 0) return LangKind.Korean;
        if (cyrillic > 0) return LangKind.Russian;
        if (thai > 0) return LangKind.Thai;
        if (arabic > 0) return LangKind.Arabic;
        if (han * 10 >= total * 6) return LangKind.Chinese;      // 汉字占多数且没有假名
        if (latin * 10 >= total * 6) return LangKind.English;
        if (han > 0) return LangKind.Chinese;
        if (latin > 0) return LangKind.English;
        return LangKind.Other;
    }

    public static string CodeOf(LangKind kind) => kind switch
    {
        LangKind.Japanese => "ja",
        LangKind.Chinese => "zh",
        LangKind.English => "en",
        LangKind.Russian => "ru",
        LangKind.Korean => "ko",
        LangKind.Thai => "th",
        LangKind.Arabic => "ar",
        LangKind.Other => "other",
        _ => ""
    };

    public static LangKind FromCode(string? code) => (code ?? "").ToLowerInvariant() switch
    {
        "ja" or "jp" => LangKind.Japanese,
        "zh" or "zh-cn" or "zh-tw" or "cn" => LangKind.Chinese,
        "en" => LangKind.English,
        "ru" => LangKind.Russian,
        "ko" or "kr" => LangKind.Korean,
        "th" => LangKind.Thai,
        "ar" => LangKind.Arabic,
        "other" => LangKind.Other,
        _ => LangKind.Unknown
    };

    public static string NativeName(LangKind kind) => kind switch
    {
        LangKind.Japanese => "日语",
        LangKind.Chinese => "中文",
        LangKind.English => "英语",
        LangKind.Russian => "俄语",
        LangKind.Korean => "韩语",
        LangKind.Thai => "泰语",
        LangKind.Arabic => "阿拉伯语",
        LangKind.Other => "其它",
        _ => "未知"
    };

    /// <summary>统计一组文本的语言分布，用于界面提示。</summary>
    public static Dictionary<LangKind, int> Histogram(IEnumerable<string> texts)
    {
        var result = new Dictionary<LangKind, int>();
        foreach (var t in texts)
        {
            var k = Detect(t);
            result[k] = result.GetValueOrDefault(k) + 1;
        }
        return result;
    }

    public static string Describe(Dictionary<LangKind, int> histogram)
    {
        var parts = new StringBuilder();
        foreach (var kv in histogram.OrderByDescending(x => x.Value))
        {
            if (parts.Length > 0) parts.Append(" · ");
            parts.Append(NativeName(kv.Key)).Append(' ').Append(kv.Value);
        }
        return parts.ToString();
    }
}
