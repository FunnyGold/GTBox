using System.Text;

namespace GTBox.Core.Engines;

public readonly record struct JsLiteral(int Start, int Length, string Value, char Quote);

/// <summary>
/// 轻量 JS 词法扫描：只为了"精确找到字符串字面量的起止与解码值"。
///
/// 处理：行注释、块注释、单/双引号字符串（含转义）、模板字符串（整体跳过一个，
/// 含 <c>${…}</c> 里的嵌套）、正则字面量（按前一个有意义字符判断是不是除号）。
/// 不做语法分析，也不执行任何代码。
/// </summary>
public static class JsLiterals
{
    /// <summary>扫描一段 JS 文本；返回的字面量位置都加上 <paramref name="baseOffset"/>。</summary>
    public static List<JsLiteral> Scan(string js, int baseOffset = 0)
    {
        var list = new List<JsLiteral>();
        if (string.IsNullOrEmpty(js)) return list;

        int n = js.Length;
        int i = 0;
        bool exprPos = true;   // 下一个位置是否"允许出现表达式"（决定 / 是除号还是正则）

        while (i < n)
        {
            char c = js[i];

            if (char.IsWhiteSpace(c)) { i++; continue; }

            // 注释
            if (c == '/' && i + 1 < n && js[i + 1] == '/')
            {
                var nl = js.IndexOf('\n', i + 2);
                i = nl < 0 ? n : nl + 1;
                continue;
            }
            if (c == '/' && i + 1 < n && js[i + 1] == '*')
            {
                var end = js.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = end < 0 ? n : end + 2;
                continue;
            }

            // 正则字面量
            if (c == '/' && exprPos)
            {
                i = SkipRegex(js, i);
                exprPos = false;
                continue;
            }

            // 普通字符串
            if (c is '\'' or '"')
            {
                int start = i;
                var sb = new StringBuilder();
                int j = i + 1;
                bool closed = false;
                while (j < n)
                {
                    char ch = js[j];
                    if (ch == '\\' && j + 1 < n)
                    {
                        j = UnescapeOne(js, j, sb);
                        continue;
                    }
                    if (ch == c) { closed = true; j++; break; }
                    if (ch == '\n') break;            // 未闭合，放弃
                    sb.Append(ch);
                    j++;
                }
                if (closed) list.Add(new JsLiteral(start + baseOffset, j - start, sb.ToString(), c));
                i = j;
                exprPos = false;
                continue;
            }

            // 模板字符串：整块跳过（含 ${...}）
            if (c == '`')
            {
                i = SkipTemplate(js, i);
                exprPos = false;
                continue;
            }

            // 其它字符：更新"表达式位置"状态
            if ("([{,;:=!&|?+-*%<>^~".IndexOf(c) >= 0)
            {
                exprPos = true;
            }
            else if (char.IsLetterOrDigit(c) || c is '_' or '$' or ')' or ']' or '}')
            {
                // 关键字 return/typeof/case/delete/void/in/of/new 之后仍可接表达式
                if (char.IsLetter(c))
                {
                    int k = i;
                    while (k < n && (char.IsLetterOrDigit(js[k]) || js[k] is '_' or '$')) k++;
                    var word = js[i..k];
                    exprPos = word is "return" or "typeof" or "case" or "delete" or "void" or "in" or "of" or "new"
                        or "instanceof" or "else" or "do" or "yield" or "await" or "throw";
                    i = k;
                    continue;
                }
                exprPos = false;
            }
            else
            {
                exprPos = false;
            }
            i++;
        }

        return list;
    }

    /// <summary>处理一个反斜杠转义，把解码结果追加到 <paramref name="sb"/>，返回下一个读取位置。</summary>
    private static int UnescapeOne(string s, int i, StringBuilder sb)
    {
        // s[i] == '\\'
        if (i + 1 >= s.Length) { sb.Append('\\'); return i + 1; }
        char e = s[i + 1];
        switch (e)
        {
            case 'n': sb.Append('\n'); return i + 2;
            case 'r': sb.Append('\r'); return i + 2;
            case 't': sb.Append('\t'); return i + 2;
            case 'b': sb.Append('\b'); return i + 2;
            case 'f': sb.Append('\f'); return i + 2;
            case 'v': sb.Append('\v'); return i + 2;
            case '0': sb.Append('\0'); return i + 2;
            case 'x':
                if (i + 3 < s.Length && IsHex(s[i + 2]) && IsHex(s[i + 3]))
                {
                    sb.Append((char)Convert.ToInt32(s.Substring(i + 2, 2), 16));
                    return i + 4;
                }
                sb.Append('x'); return i + 2;
            case 'u':
                if (i + 2 < s.Length && s[i + 2] == '{')
                {
                    var close = s.IndexOf('}', i + 3);
                    if (close > 0 && int.TryParse(s.AsSpan(i + 3, close - i - 3), System.Globalization.NumberStyles.HexNumber, null, out var cp) &&
                        cp >= 0 && cp <= 0x10FFFF)
                    {
                        sb.Append(char.ConvertFromUtf32(cp));
                        return close + 1;
                    }
                    sb.Append('u'); return i + 2;
                }
                if (i + 5 < s.Length && IsHex(s[i + 2]) && IsHex(s[i + 3]) && IsHex(s[i + 4]) && IsHex(s[i + 5]))
                {
                    sb.Append((char)Convert.ToInt32(s.Substring(i + 2, 4), 16));
                    return i + 6;
                }
                sb.Append('u'); return i + 2;
            default:
                sb.Append(e);
                return i + 2;
        }
    }

    private static bool IsHex(char c) => char.IsDigit(c) || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');

    /// <summary>跳过 /regex/flags。</summary>
    private static int SkipRegex(string s, int i)
    {
        int n = s.Length;
        int j = i + 1;
        bool inClass = false;
        while (j < n)
        {
            char ch = s[j];
            if (ch == '\\') { j += 2; continue; }
            if (ch == '\n') return j;            // 不成正则，按除号处理
            if (inClass)
            {
                if (ch == ']') inClass = false;
                j++;
                continue;
            }
            if (ch == '[') { inClass = true; j++; continue; }
            if (ch == '/')
            {
                j++;
                while (j < n && (char.IsLetter(s[j]))) j++;   // flags
                return j;
            }
            j++;
        }
        return n;
    }

    /// <summary>跳过整个模板字符串（处理 ${} 嵌套与里面的字符串/注释）。</summary>
    private static int SkipTemplate(string s, int i)
    {
        int n = s.Length;
        int j = i + 1;
        while (j < n)
        {
            char ch = s[j];
            if (ch == '\\') { j += 2; continue; }
            if (ch == '`') return j + 1;
            if (ch == '$' && j + 1 < n && s[j + 1] == '{')
            {
                j = SkipBraced(s, j + 1);
                continue;
            }
            j++;
        }
        return n;
    }

    /// <summary>从 '{' 开始跳到配对的 '}'（含字符串/注释/正则）。</summary>
    private static int SkipBraced(string s, int i)
    {
        int n = s.Length;
        int depth = 0;
        int j = i;
        while (j < n)
        {
            char ch = s[j];
            if (ch == '/' && j + 1 < n && s[j + 1] == '/') { var nl = s.IndexOf('\n', j + 2); j = nl < 0 ? n : nl + 1; continue; }
            if (ch == '/' && j + 1 < n && s[j + 1] == '*') { var end = s.IndexOf("*/", j + 2, StringComparison.Ordinal); j = end < 0 ? n : end + 2; continue; }
            if (ch is '\'' or '"') { j = SkipQuoted(s, j); continue; }
            if (ch == '`') { j = SkipTemplate(s, j); continue; }
            if (ch == '{') { depth++; j++; continue; }
            if (ch == '}') { depth--; j++; if (depth == 0) return j; continue; }
            j++;
        }
        return n;
    }

    private static int SkipQuoted(string s, int i)
    {
        char q = s[i];
        int j = i + 1;
        while (j < s.Length)
        {
            if (s[j] == '\\') { j += 2; continue; }
            if (s[j] == q) return j + 1;
            if (s[j] == '\n') return j;
            j++;
        }
        return s.Length;
    }
}
