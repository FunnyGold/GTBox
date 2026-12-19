using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace GTBox.Core.Engines;

public sealed class TwinePassage
{
    public int Pid { get; init; }
    public string Name { get; init; } = "";
    public string Tags { get; init; } = "";
    public int BodyStart { get; init; }
    public int BodyLength { get; init; }
    /// <summary>source 里的 body（HTML 转义形式）</summary>
    public string RawBody { get; init; } = "";

    public bool IsScriptPassage => Tags.Contains("script", StringComparison.OrdinalIgnoreCase);
    public bool IsStylesheetPassage => Tags.Contains("stylesheet", StringComparison.OrdinalIgnoreCase);
}

public sealed class TwineScript
{
    public string Type { get; init; } = "";
    public int ContentStart { get; init; }
    public int ContentLength { get; init; }
    public string Content { get; init; } = "";
    public bool IsStoryJavaScript => Type.Contains("twine-javascript", StringComparison.OrdinalIgnoreCase);
    public bool IsBinaryPayload => Type.StartsWith("application/x-", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Twine 单文件 HTML（SugarCube / Harlowe …）的解析与重写。
/// 只认 <c>&lt;tw-storydata&gt;</c> 结构，不引第三方 HTML 解析器。
/// </summary>
public sealed partial class TwineDocument
{
    public string Text { get; init; } = "";
    public string StoryName { get; init; } = "";
    public string Format { get; init; } = "";
    public string FormatVersion { get; init; } = "";
    public List<TwinePassage> Passages { get; } = new();
    public List<TwineScript> Scripts { get; } = new();

    [GeneratedRegex(@"<tw-passagedata\b([^>]*)>", RegexOptions.Singleline)]
    private static partial Regex PassageOpenRegex();

    [GeneratedRegex(@"<script\b([^>]*)>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ScriptOpenRegex();

    [GeneratedRegex(@"<<.*?>>|<[^>]*>", RegexOptions.Singleline)]
    private static partial Regex MarkupRegex();

    public static TwineDocument? Parse(string text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var start = text.IndexOf("<tw-storydata", StringComparison.OrdinalIgnoreCase);
        if (start < 0) return null;
        var openEnd = text.IndexOf('>', start);
        if (openEnd < 0) return null;
        var attrs = text.Substring(start, openEnd - start);
        var doc = new TwineDocument
        {
            Text = text,
            StoryName = Attr(attrs, "name"),
            Format = Attr(attrs, "format"),
            FormatVersion = Attr(attrs, "format-version")
        };

        // passages
        foreach (Match m in PassageOpenRegex().Matches(text))
        {
            var tagStart = m.Index;
            var bodyStart = m.Index + m.Length;
            var close = text.IndexOf("</tw-passagedata>", bodyStart, StringComparison.OrdinalIgnoreCase);
            if (close < 0) break;
            var attrs2 = m.Groups[1].Value;
            doc.Passages.Add(new TwinePassage
            {
                Pid = int.TryParse(Attr(attrs2, "pid"), out var pid) ? pid : doc.Passages.Count + 1,
                Name = Attr(attrs2, "name"),
                Tags = Attr(attrs2, "tags"),
                BodyStart = bodyStart,
                BodyLength = close - bodyStart,
                RawBody = text.Substring(bodyStart, close - bodyStart)
            });
        }

        // 内联 script：只收 twine-javascript，其它（音频/图片 base64）标记但不扫描
        foreach (Match m in ScriptOpenRegex().Matches(text))
        {
            var contentStart = m.Index + m.Length;
            var close = text.IndexOf("</script>", contentStart, StringComparison.OrdinalIgnoreCase);
            if (close < 0) break;
            var attrs3 = m.Groups[1].Value;
            doc.Scripts.Add(new TwineScript
            {
                Type = Attr(attrs3, "type"),
                ContentStart = contentStart,
                ContentLength = close - contentStart,
                Content = text.Substring(contentStart, close - contentStart)
            });
        }

        return doc;
    }

    /// <summary>取标签属性值（只处理双引号形式，够用）。</summary>
    public static string Attr(string tagText, string name)
    {
        var m = Regex.Match(tagText, "\\b" + Regex.Escape(name) + "\\s*=\\s*\"([^\"]*)\"", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : "";
    }

    public static string DecodeBody(string escaped) => WebUtility.HtmlDecode(escaped);

    public static string EncodeBody(string plain) => WebUtility.HtmlEncode(plain);

    /// <summary>
    /// 把 passage 的纯文本切成"可以翻译的片段"（跳过 HTML 标签和 &lt;&lt;宏&gt;&gt;），
    /// 返回每段在纯文本里的起止。
    /// </summary>
    public static List<(int start, int length, string text)> SplitProse(string plain)
    {
        var list = new List<(int, int, string)>();
        int pos = 0;
        foreach (Match m in MarkupRegex().Matches(plain))
        {
            if (m.Index > pos)
            {
                var seg = plain.Substring(pos, m.Index - pos);
                if (seg.Trim().Length > 0) list.Add((pos, seg.Length, seg));
            }
            pos = m.Index + m.Length;
        }
        if (pos < plain.Length)
        {
            var seg = plain.Substring(pos);
            if (seg.Trim().Length > 0) list.Add((pos, seg.Length, seg));
        }
        return list;
    }

    /// <summary>粗略判断：是不是值得翻译的文案（过滤代码、路径、CSS 之类）。</summary>
    public static bool LooksProse(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return false;
        var t = s.Trim();
        if (t.Length < 6 || t.Length > 600) return false;

        int letters = 0, cjk = 0;
        foreach (var c in t)
        {
            if (char.IsLetter(c)) letters++;
            if (c >= '\u3040' && c <= '\u9FFF') cjk++;
        }
        if (letters < 4 && cjk < 3) return false;

        double letterRatio = (double)letters / t.Length;
        if (cjk < 3 && letterRatio < 0.55) return false;

        // 典型代码/样式特征
        if (t.Contains("function(", StringComparison.Ordinal) || t.Contains("=>", StringComparison.Ordinal)) return false;
        if (t.Contains("document.", StringComparison.Ordinal) || t.Contains("window.", StringComparison.Ordinal)) return false;
        if (t.Contains("http://", StringComparison.OrdinalIgnoreCase) || t.Contains("https://", StringComparison.OrdinalIgnoreCase)) return false;
        if (t.Contains("this.", StringComparison.Ordinal) || t.Contains("null", StringComparison.Ordinal)) return false;
        if (t.Contains("</", StringComparison.Ordinal) || t.Contains("<!", StringComparison.Ordinal)) return false;
        if (t.Contains("{{", StringComparison.Ordinal) || t.Contains("}}", StringComparison.Ordinal)) return false;
        if (t.StartsWith('#') || t.StartsWith('.') || t.StartsWith("@")) return false;
        if (t.EndsWith(";", StringComparison.Ordinal) && t.Contains(':')) return false;     // CSS
        // 纯标识符/路径
        if (!t.Any(c => char.IsWhiteSpace(c)) && t.Length < 40 && !t.Any(c => c >= '\u3040' && c <= '\u9FFF')) return false;
        // JS 指令/占位符之类，不是文案
        if (t is "use strict" or "undefined" or "null" or "true" or "false") return false;
        if (t.StartsWith("__", StringComparison.Ordinal) || t.EndsWith("__", StringComparison.Ordinal)) return false;

        return true;
    }

    /// <summary>把一段文本用 JS 字符串规则转义（与扫描时解码规则对应）。</summary>
    public static string EscapeJs(string value, char quote)
    {
        var sb = new StringBuilder(value.Length + 8);
        foreach (var c in value)
        {
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                case '\0': sb.Append("\\0"); break;
                default:
                    if (c == quote) { sb.Append('\\').Append(c); break; }
                    if (c < ' ') sb.Append("\\x").Append(((int)c).ToString("x2"));
                    else sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }
}
