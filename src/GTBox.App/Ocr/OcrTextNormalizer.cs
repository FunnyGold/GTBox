using System.Text;

namespace GTBox.App.Ocr;

/// <summary>
/// H1-M2：OCR 文本归一化。只做纯文本规则，不依赖 WinRT / UI，便于单测。
/// 规则：日文假名、汉字、日文/中文全角标点之间的水平空白（含全角空格）去掉；
/// ASCII 单词之间的空格、ASCII 标点后的空格以及其它非 CJK 内容原样保留。
/// F-13：ASCII 标点不再作为“主动合并”的左字符——`Hello world. Next`、`Note: 日本語`、`Version 1.0, 世界`
/// 的空格必须保留；仅当 ASCII 标点紧跟在 CJK 字符/全角标点之后（如 `かい ?`）才按 CJK 标点收拢。
/// 例：<c>"勇 者 よ 、 目 を 覚 ま せ 。"</c> → <c>"勇者よ、目を覚ませ。"</c>；
///     <c>"Press any key to continue."</c>、<c>"Note: 日本語"</c> 保持不变。
/// </summary>
public static class OcrTextNormalizer
{
    /// <summary>
    /// 判断一个字符是否属于“CJK 可合并字符集”的并集：
    /// 平假名、片假名（含长音 ー 与半角片假名）、CJK 统一汉字（含扩展 A/兼容区）、
    /// 日文／中文全角标点及常见符号、ASCII 句读。注意：是否能去掉两侧空格由 <see cref="ShouldDropSpace"/> 按方向判定，
    /// ASCII 标点不能主动吞掉其右侧空格。
    /// </summary>
    public static bool IsCjkJoinChar(char c)
    {
        return IsCjkCore(c) || IsCjkFullwidthPunctuation(c) || IsAsciiPunctuation(c);
    }

    /// <summary>CJK 基础字符：假名（含长音 ー、半角片假名）、汉字（含扩展 A/兼容区）、々〆〻。不含标点与 ASCII 标点。</summary>
    private static bool IsCjkCore(char c)
    {
        if (c is >= '\u3040' and <= '\u309F') return true;   // 平假名
        if (c is >= '\u30A0' and <= '\u30FF') return true;   // 片假名（含 ー U+30FC）
        if (c is >= '\u31F0' and <= '\u31FF') return true;   // 片假名语音扩展
        if (c is >= '\u4E00' and <= '\u9FFF') return true;   // CJK 统一汉字
        if (c is >= '\u3400' and <= '\u4DBF') return true;   // CJK 扩展 A
        if (c is >= '\uF900' and <= '\uFAFF') return true;   // CJK 兼容汉字
        if (c is >= '\uFF66' and <= '\uFF9F') return true;   // 半角片假名
        if (c is '\u3005' or '\u3006' or '\u303B') return true; // 々 〆 〻
        return false;
    }

    /// <summary>日文／中文全角标点及常见符号（含半角句读），不主动吞掉右侧的 ASCII 内容前空格。</summary>
    private static bool IsCjkFullwidthPunctuation(char c)
    {
        if (c is >= '\uFF61' and <= '\uFF65') return true;   // 半角句读
        // 全角／日文标点与常见符号。
        if ("、。，．！？：；「」『』（）【】《》〈〉〔〕・…‥〜～".IndexOf(c) >= 0) return true;
        return false;
    }

    /// <summary>ASCII 句读：只能作为 CJK 基础字符/全角标点右侧的收拢对象（如“かい ?”→“かい?”），不能主动连接右侧。</summary>
    private static bool IsAsciiPunctuation(char c) => "?!.,:;".IndexOf(c) >= 0;

    /// <summary>
    /// F-13：判断一段水平空白（位于 <paramref name="prev"/> 与 <paramref name="next"/> 之间）是否应丢弃。
    /// 只有“CJK 基础字符/全角标点”在左时才可能收拢：
    /// - 左侧是 CJK 基础字符：右侧是 CJK 基础字符、全角标点或 ASCII 句读 → 丢弃（`勇 者`、`目 を`、`かい ?`）；
    /// - 左侧是全角标点：右侧是 CJK 基础字符或全角标点 → 丢弃（`「 勇 者 」`、`。 次`）；
    /// - 左侧是 ASCII 标点/英文字母等：一律保留（`Hello world. Next`、`Note: 日本語`、`Version 1.0, 世界`）。
    /// </summary>
    private static bool ShouldDropSpace(char prev, char next)
    {
        if (IsCjkCore(prev))
            return IsCjkCore(next) || IsCjkFullwidthPunctuation(next) || IsAsciiPunctuation(next);
        if (IsCjkFullwidthPunctuation(prev))
            return IsCjkCore(next) || IsCjkFullwidthPunctuation(next);
        return false;
    }

    private static bool IsHorizontalSpace(char c) => c is ' ' or '\t' or '\u3000';

    /// <summary>
    /// 归一化单行：去掉首尾空白，并删除两个 CJK 可合并字符之间的水平空白。
    /// 不在 CJK 字符之间（含中英混排边界、ASCII 词间）的空格原样保留。
    /// </summary>
    public static string NormalizeLine(string? line)
    {
        if (string.IsNullOrEmpty(line)) return "";
        var s = line.Length == 1 ? line : line.Trim();
        if (s.Length == 0) return "";

        var sb = new StringBuilder(s.Length);
        var i = 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (!IsHorizontalSpace(c))
            {
                sb.Append(c);
                i++;
                continue;
            }

            var j = i;
            while (j < s.Length && IsHorizontalSpace(s[j])) j++;
            var prev = sb.Length > 0 ? sb[sb.Length - 1] : '\0';
            var next = j < s.Length ? s[j] : '\0';
            if (prev != '\0' && next != '\0' && ShouldDropSpace(prev, next))
            {
                // CJK 之间（含全角标点旁、以及紧跟 CJK 的 ASCII 句读）的 OCR 插入空格：丢弃整段空白。
            }
            else
            {
                sb.Append(s, i, j - i);
            }
            i = j;
        }
        return sb.Length == 0 ? "" : sb.ToString().Trim();
    }

    /// <summary>归一化多行文本：按 CR/LF 分行，逐行归一化，丢弃空行，用 '\n' 重新连接。</summary>
    public static string NormalizeText(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var parts = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        return NormalizeLines(parts);
    }

    /// <summary>归一化一组行（逐行归一化、丢弃空白行，用 '\n' 连接）。</summary>
    public static string NormalizeLines(IEnumerable<string?> lines)
    {
        if (lines is null) return "";
        var sb = new StringBuilder();
        foreach (var raw in lines)
        {
            var norm = NormalizeLine(raw);
            if (norm.Length == 0) continue;
            if (sb.Length > 0) sb.Append('\n');
            sb.Append(norm);
        }
        return sb.ToString();
    }
}
