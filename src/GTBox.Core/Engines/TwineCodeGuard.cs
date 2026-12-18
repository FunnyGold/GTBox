using System.Text.RegularExpressions;

namespace GTBox.Core.Engines;

/// <summary>
/// Twine 游戏的 JS 里有很多"看起来像文案、其实是控件"的字符串：
/// CSS 选择器、class 名、事件名、对象键、枚举比较值、HTML 片段。
/// 翻译它们会让按钮绑不上事件、样式失效、逻辑走错分支。
///
/// 两层守卫：
/// ① 位置：这个字面量在源码里是不是被当成选择器/class/键/枚举用
/// ② 值：这个字符串在**别处**是否也被当成控件用过（共享常量），是的话所有出现都别翻
/// </summary>
public static class TwineCodeGuard
{
    // ── 位置判定（看字面量前面紧挨着什么） ──
    private static readonly Regex SelectorBefore = new(
        @"(?:\$q|\$qa|\$qs|\$qsa|\$\$|\$|querySelector(?:All)?|getElementById|getElementsByClassName|" +
        @"getElementsByTagName|closest|matches|find|children|parents|filter|not)\(\s*$", RegexOptions.Compiled);

    private static readonly Regex ClassBefore = new(
        @"(?:classList\.(?:add|remove|toggle)|className\s*\+?=|setAttribute\(\s*['""](?:class|id|style|type|name|role)['""]\s*,\s*)[^;]{0,40}$",
        RegexOptions.Compiled);

    private static readonly Regex EventBefore = new(
        @"(?:addEventListener|removeEventListener|dispatchEvent|new CustomEvent|new Event|\.on|\.once|\.trigger)\(\s*$",
        RegexOptions.Compiled);

    private static readonly Regex CaseBefore = new(@"\bcase\s*$", RegexOptions.Compiled);
    private static readonly Regex EqualityBefore = new(@"(?:===|!==|==|!=|\.includes\(|\.startsWith\(|\.endsWith\()\s*$", RegexOptions.Compiled);
    private static readonly Regex EqualityAfter = new(@"^(?:===|!==|==|!=)", RegexOptions.Compiled);
    private static readonly Regex ObjectKeyBefore = new(@"[{,]\s*$", RegexOptions.Compiled);
    private static readonly Regex ComputedKeyBefore = new(@"[\w)\]]\s*\[\s*$", RegexOptions.Compiled);

    // ── 形态判定 ──
    private static readonly Regex SelectorStart = new(@"^[.#\[:]", RegexOptions.Compiled);
    private static readonly Regex CommaTags = new(@"^[a-z][a-z0-9-]*(?:\s*,\s*[a-z][a-z0-9-]*)+$", RegexOptions.Compiled);
    private static readonly Regex EventName = new(
        @"^(?:on)?(?:click|dblclick|change|input|keydown|keyup|keypress|submit|focus|blur|" +
        @"mouse\w*|touch\w*|pointer\w*|drag\w*|scroll|wheel|resize|load|error)$", RegexOptions.Compiled);

    /// <summary>HTML 标签名/伪元素这种"选择器专用词"白名单，用来判断逗号分隔串是不是选择器。</summary>
    private static readonly HashSet<string> HtmlTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "abbr", "audio", "b", "body", "br", "button", "canvas", "code", "div", "em", "fieldset", "form",
        "h1", "h2", "h3", "h4", "h5", "h6", "hr", "i", "iframe", "img", "input", "label", "li", "link", "main",
        "nav", "ol", "option", "p", "pre", "section", "select", "small", "source", "span", "strong", "style",
        "svg", "table", "tbody", "td", "textarea", "tfoot", "th", "thead", "tr", "ul", "video", "script", "head",
        "html", "template", "dialog", "details", "summary", "figure", "figcaption", "article", "aside", "header",
        "footer", "title", "meta", "base", "noscript", "picture", "track", "progress", "meter", "output"
    };

    /// <summary>判断这个字面量在当前位置是不是代码；是的话返回原因。</summary>
    public static string? WhyUnsafeAt(string source, int start, int length, string value)
    {
        var beforeStart = Math.Max(0, start - 140);
        var before = source.Substring(beforeStart, start - beforeStart);
        var afterLen = Math.Min(40, source.Length - Math.Min(source.Length, start + length));
        var after = afterLen > 0 ? source.Substring(start + length, afterLen) : "";
        var afterTrim = after.TrimStart();

        if (SelectorBefore.IsMatch(before)) return "CSS 选择器";
        if (ClassBefore.IsMatch(before)) return "class/id";
        if (EventBefore.IsMatch(before)) return "事件名";
        if (CaseBefore.IsMatch(before)) return "case 分支";
        if (EqualityBefore.IsMatch(before) || EqualityAfter.IsMatch(afterTrim)) return "相等比较";
        if (ComputedKeyBefore.IsMatch(before)) return "计算键";
        if (afterTrim.StartsWith(':') && ObjectKeyBefore.IsMatch(before)) return "对象键";

        return WhyUnsafeByShape(value);
    }

    /// <summary>只看形态：像选择器 / 标签列表 / 事件名 / IPv6 伪类 / HTML 片段。</summary>
    public static string? WhyUnsafeByShape(string value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        if (SelectorStart.IsMatch(value)) return "选择器形态";
        if (EventName.IsMatch(value)) return "事件名";
        if (value.Length < 200 && value.Contains("::", StringComparison.Ordinal)) return "伪类";
        if (LooksLikeMarkup(value)) return "HTML 片段";
        if (IsTagList(value)) return "标签列表";
        return null;
    }

    /// <summary>
    /// 含标记特征字符串（哪怕被拆成多段）：
    /// <c>&lt;button</c>、<c>&lt;/div&gt;</c>、<c>class="…"</c>、<c>data-k="…"</c>、<c>aria-</c>、<c>style=</c> 之类。
    /// 这种字符串里同时有标签/属性，整条翻译必然破坏 DOM（真机踩过：&lt;button 被翻成 &lt;按钮）。
    /// </summary>
    private static bool LooksLikeMarkup(string value)
    {
        // 有 "<" 后面紧跟字母 / "/" / "!" → 标签开头（不要求同段里有 ">"，因为常见拼接是 '"<button ... data-k="' + key + '">'）
        for (int i = 0; i < value.Length - 1; i++)
        {
            if (value[i] == '<' && (char.IsLetter(value[i + 1]) || value[i + 1] == '/' || value[i + 1] == '!'))
                return true;
        }
        if (value.Contains('>') && value.Contains("</", StringComparison.Ordinal)) return true;
        if (value.Contains("=\"", StringComparison.Ordinal) || value.Contains("='", StringComparison.Ordinal)) return true;
        foreach (var attr in new[] { "class=", "data-", "aria-", "style=", "type=", "href=", "src=", "&lt;", "&gt;" })
            if (value.Contains(attr, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>逗号分隔、且每一段都是 HTML 标签名/选择器片段 → 选择器。</summary>
    private static bool IsTagList(string value)
    {
        if (!CommaTags.IsMatch(value)) return false;
        foreach (var part in value.Split(','))
        {
            var token = part.Trim().ToLowerInvariant();
            if (token.Length == 0) return false;
            if (token[0] is '.' or '#' or '[' or ':') continue;
            // 允许 "button.btn"、"input[type=text]" 之类
            var name = new string(token.TakeWhile(c => char.IsLetterOrDigit(c) || c == '-').ToArray());
            if (name.Length == 0 || !HtmlTags.Contains(name)) return false;
        }
        return true;
    }

    /// <summary>
    /// 扫一遍 JS，收集"被当成控件用过"的字符串值（选择器/class/键/枚举/事件/HTML 片段）。
    /// 这类值是共享常量，任何位置都不该翻译。
    /// </summary>
    public static HashSet<string> CollectCodeValues(string source, int baseOffset = 0)
    {
        var values = new HashSet<string>(StringComparer.Ordinal);
        foreach (var lit in JsLiterals.Scan(source, baseOffset))
        {
            if (lit.Value.Length == 0) continue;
            if (WhyUnsafeAt(source, lit.Start - baseOffset, lit.Length, lit.Value) is not null)
                values.Add(lit.Value);
        }
        return values;
    }

    /// <summary>提取/写回统一的判断：先看位置，再看"这个值在别处是不是控件"。</summary>
    public static string? WhyUnsafe(string source, int start, int length, string value, HashSet<string>? codeValues = null)
    {
        var why = WhyUnsafeAt(source, start, length, value);
        if (why is not null) return why;
        if (codeValues is not null && codeValues.Contains(value)) return "同值被当作控件使用";
        return null;
    }
}
