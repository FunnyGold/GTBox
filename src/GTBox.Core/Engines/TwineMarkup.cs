using System.Text;
using System.Text.RegularExpressions;
using GTBox.Core.Translation;

namespace GTBox.Core.Engines;

/// <summary>
/// Twine 里"标签 + 文案"混在一起的片段（passage 正文、JS 拼接的 HTML）：
/// 只认标签之间的纯文本和属性值，绝不碰标签名/属性名/选择器。
/// 写回时只替换这些子串，标记结构保持原样。
/// </summary>
public static class TwineMarkup
{
    private static readonly Regex AttrValue = new(
        @"\b(title|aria-label|placeholder|alt)\s*=\s*""([^""]{2,300})""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex TextNode = new(
        @">([^<>]{2,400})<",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static bool LooksLikeMarkup(string s) =>
        s.Contains('<') && s.Contains('>');

    /// <summary>片段里的短标签（Bathroom / EXIT）也算文案；代码形态的排除。</summary>
    public static bool LooksTranslatable(string t)
    {
        if (string.IsNullOrWhiteSpace(t)) return false;
        if (TwineDocument.LooksProse(t)) return true;
        if (t.Length > 60) return false;
        if (t.IndexOfAny(new[] { '<', '>', '{', '}', '=', ';' }) >= 0) return false;
        return Regex.IsMatch(t, @"^[A-Za-z][A-Za-z0-9 '&\-–—!?.,:()/]+$");
    }

    /// <summary>只枚举属性文案（提取 passage 属性用）。</summary>
    public static IEnumerable<string> AttrCandidates(string markup)
    {
        foreach (Match m in AttrValue.Matches(markup))
        {
            var t = m.Groups[2].Value.Trim();
            if (t.Length > 0 && LooksTranslatable(t)) yield return t;
        }
    }

    /// <summary>枚举片段里可翻译的位置：标签间文本 + 指定属性值。</summary>
    public static IEnumerable<(string Kind, string Text)> Candidates(string markup)
    {
        foreach (Match m in TextNode.Matches(markup))
        {
            var t = m.Groups[1].Value.Trim();
            if (t.Length > 0 && LooksTranslatable(t)) yield return ("frag-text", t);
        }
        foreach (Match m in AttrValue.Matches(markup))
        {
            var t = m.Groups[2].Value.Trim();
            if (t.Length > 0 && LooksTranslatable(t)) yield return ("frag-attr", t);
        }
    }

    /// <summary>按词典替换片段里的文本节点与属性值；标签、属性名、引号结构原样保留。</summary>
    public static string Translate(string markup, IReadOnlyDictionary<string, string> dict, out int changed, HashSet<string>? matched = null)
    {
        changed = 0;
        var edits = new List<(int Start, int Length, string Replacement)>();

        foreach (Match m in TextNode.Matches(markup))
        {
            var raw = m.Groups[1].Value;
            var t = raw.Trim();
            var key = Overlay.OverlayPackage.Normalize(t);
            if (!dict.TryGetValue(key, out var zh) || string.IsNullOrWhiteSpace(zh)) continue;
            matched?.Add(key);
            var lead = raw.Length - raw.TrimStart().Length;
            var trail = raw.Length - raw.TrimEnd().Length;
            var rep = raw[..lead] + zh.Trim() + raw[(raw.Length - trail)..];
            edits.Add((m.Groups[1].Index, raw.Length, rep));
        }

        foreach (Match m in AttrValue.Matches(markup))
        {
            var raw = m.Groups[2].Value;
            var key = Overlay.OverlayPackage.Normalize(raw.Trim());
            if (!dict.TryGetValue(key, out var zh) || string.IsNullOrWhiteSpace(zh)) continue;
            matched?.Add(key);
            edits.Add((m.Groups[2].Index, raw.Length, zh.Trim()));
        }

        if (edits.Count == 0) return markup;

        edits.Sort((a, b) => a.Start.CompareTo(b.Start));
        var sb = new StringBuilder(markup.Length + 32);
        var cursor = 0;
        foreach (var (start, length, rep) in edits)
        {
            if (start < cursor) continue;
            sb.Append(markup, cursor, start - cursor).Append(rep);
            cursor = start + length;
            changed++;
        }
        sb.Append(markup, cursor, markup.Length - cursor);
        return sb.ToString();
    }
}
