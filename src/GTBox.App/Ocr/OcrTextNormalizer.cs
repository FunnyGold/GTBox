using System.Text;

namespace GTBox.App.Ocr;

/// <summary>
/// H1-M2：OCR 文本归一化。只做纯文本规则，不依赖 WinRT / UI，便于单测。
/// 规则：日文假名、汉字、日文/中文全角标点之间的水平空白（含全角空格）全部去掉；
/// ASCII 单词之间的空格、ASCII 标点与其它非 CJK 内容原样保留。
/// 例：<c>"勇 者 よ 、 目 を 覚 ま せ 。"</c> → <c>"勇者よ、目を覚ませ。"</c>；
///     <c>"Press any key to continue."</c> 保持不变。
/// </summary>
public static class OcrTextNormalizer
{
    /// <summary>
    /// 判断一个字符是否属于“可与相邻 CJK 字符去空格合并”的字符集：
    /// 平假名、片假名（含长音 ー 与半角片假名）、CJK 统一汉字（含扩展 A/兼容区）、
    /// 日文／中文全角标点及常见符号。
    /// </summary>
    public static bool IsCjkJoinChar(char c)
    {
        if (c is >= '\u3040' and <= '\u309F') return true;   // 平假名
        if (c is >= '\u30A0' and <= '\u30FF') return true;   // 片假名（含 ー U+30FC）
        if (c is >= '\u31F0' and <= '\u31FF') return true;   // 片假名语音扩展
        if (c is >= '\u4E00' and <= '\u9FFF') return true;   // CJK 统一汉字
        if (c is >= '\u3400' and <= '\u4DBF') return true;   // CJK 扩展 A
        if (c is >= '\uF900' and <= '\uFAFF') return true;   // CJK 兼容汉字
        if (c is >= '\uFF66' and <= '\uFF9F') return true;   // 半角片假名
        if (c is >= '\uFF61' and <= '\uFF65') return true;   // 半角句读
        if (c is '\u3005' or '\u3006' or '\u303B') return true; // 々 〆 〻
        // 全角／日文标点与常见符号。
        if ("、。，．！？：；「」『』（）【】《》〈〉〔〕・…‥〜～".IndexOf(c) >= 0) return true;
        // ASCII 句读：仅当它与另一侧 CJK 字符相邻时才会去掉中间空格（如“かい ?”→“かい?”），
        // 英文字母与句读/标点之间不构成“两侧都可合并”，因此英文原有空格与标点全部保留。
        return "?!.,:;".IndexOf(c) >= 0;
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
            if (prev != '\0' && next != '\0' && IsCjkJoinChar(prev) && IsCjkJoinChar(next))
            {
                // CJK 之间（含全角标点旁）的 OCR 插入空格：丢弃整段空白。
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
