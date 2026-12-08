using System.Text.RegularExpressions;

namespace GTBox.Core.Engines;

/// <summary>
/// Twine 游戏的 JS 里有很多"看起来像文案、其实是控件"的字符串：
/// CSS 选择器（<c>'button, a, select, input'</c>）、class 名（<c>'sc-tip up'</c>）、
/// 事件名、对象键、相等比较里的枚举值。翻译它们会让按钮/样式/逻辑失效。
///
/// 这个守卫按"字面量在源码里的位置 + 形态"判断它是不是代码，提取和写回都要过一遍。
/// </summary>
public static class TwineCodeGuard
{
    private static readonly Regex SelectorBefore = new(
        @"(?:querySelector(?:All)?|getElementById|closest|matches)\(\s*$", RegexOptions.Compiled);

    private static readonly Regex ClassBefore = new(
        @"(?:classList\.(?:add|remove|toggle)|className\s*\+?=|setAttribute\(\s*['""](?:class|id|style|type|name)['""]\s*,\s*)[^;]{0,40}$",
        RegexOptions.Compiled);

    private static readonly Regex EventBefore = new(
        @"(?:addEventListener|removeEventListener|dispatchEvent|new CustomEvent|new Event)\(\s*$",
        RegexOptions.Compiled);

    private static readonly Regex CaseBefore = new(@"\bcase\s*$", RegexOptions.Compiled);
    private static readonly Regex EqualityBefore = new(@"(?:===|!==|==|!=)\s*$", RegexOptions.Compiled);
    private static readonly Regex EqualityAfter = new(@"^(?:===|!==|==|!=)", RegexOptions.Compiled);
    private static readonly Regex ObjectKeyBefore = new(@"[{,]\s*$", RegexOptions.Compiled);

    private static readonly Regex SelectorStart = new(@"^[.#\[:]", RegexOptions.Compiled);
    private static readonly Regex TagList = new(@"^[a-z][a-z0-9-]*(?:,[a-z][a-z0-9-]*)+$", RegexOptions.Compiled);
    private static readonly Regex EventName = new(
        @"^(?:on)?(?:click|dblclick|change|input|keydown|keyup|keypress|submit|focus|blur|" +
        @"mouse\w*|touch\w*|pointer\w*|drag\w*|scroll|wheel|resize|load|error)$", RegexOptions.Compiled);

    /// <summary>
    /// 判断这个字面量是不是代码/控件；是的话返回原因（中文，用于日志），否则 null。
    /// <paramref name="source"/> 是整段 JS，<paramref name="start"/>/<paramref name="length"/> 是字面量（含引号）的位置。
    /// </summary>
    public static string? WhyUnsafe(string source, int start, int length, string value)
    {
        var beforeStart = Math.Max(0, start - 120);
        var before = source.Substring(beforeStart, start - beforeStart);
        var afterLen = Math.Min(30, source.Length - Math.Min(source.Length, start + length));
        var after = afterLen > 0 ? source.Substring(start + length, afterLen) : "";

        if (SelectorBefore.IsMatch(before)) return "CSS 选择器";
        if (ClassBefore.IsMatch(before)) return "class/id";
        if (EventBefore.IsMatch(before)) return "事件名";
        if (CaseBefore.IsMatch(before)) return "case 分支";
        if (EqualityBefore.IsMatch(before) || EqualityAfter.IsMatch(after.TrimStart())) return "相等比较";
        if (after.TrimStart().StartsWith(':') && ObjectKeyBefore.IsMatch(before)) return "对象键";

        // 只看形态的兜底
        if (SelectorStart.IsMatch(value)) return "选择器形态";
        if (TagList.IsMatch(value)) return "标签列表";
        if (EventName.IsMatch(value)) return "事件名";
        if (value.Length < 200 && value.Contains("::", StringComparison.Ordinal)) return "伪类";
        // HTML 片段（里面带标签/属性）不是可翻文案
        if (value.Contains('<') && value.Contains('>')) return "HTML 片段";

        return null;
    }
}
