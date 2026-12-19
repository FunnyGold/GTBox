using System.Text.RegularExpressions;

namespace GTBox.Core.Proofread;

/// <summary>受保护标记的类别（只用于展示与诊断，不参与业务分支）。</summary>
public enum ProtectedSpanKind
{
    /// <summary>ControlCodeGuard 认识的控制码：\N[1] %1 &lt;br&gt; &amp;amp; 等。</summary>
    ControlCode,
    /// <summary>模板/占位符：{0} {name} %s %(name)s ⟦G1⟧ [[link]] 等。</summary>
    Placeholder,
    /// <summary>变量：$name ${name} 等。</summary>
    Variable,
    /// <summary>富文本/标签：[color=red] &lt;b&gt; &lt;/color&gt; 等。</summary>
    RichText
}

/// <summary>文本里一段受保护的标记（[Start, End)）。</summary>
public sealed record ProtectedSpan(int Start, int Length, ProtectedSpanKind Kind, string Text)
{
    public int End => Start + Length;

    public string KindName => Kind switch
    {
        ProtectedSpanKind.ControlCode => "控制码",
        ProtectedSpanKind.Placeholder => "占位符",
        ProtectedSpanKind.Variable => "变量",
        ProtectedSpanKind.RichText => "富文本标记",
        _ => "受保护标记"
    };

    public string Describe() => KindName + " " + Text;
}

/// <summary>
/// 查找替换用的受保护标记扫描器。它**不修改文本**，只回答两件事：
/// ① 文本里哪些区间是控制码/占位符/变量/富文本标签（命中落在这些区间内就不能替换）；
/// ② 替换后的文本是否仍保留与替换前**完全相同的有序标记序列**（数量、顺序、每个标记原文都不变）。
///
/// 控制码规则与 <see cref="GTBox.Core.Translation.ControlCodeGuard"/> 保持一致（那边 Pattern 是 private，
/// 这里按其源码同样的正则镜像；harness 会断言 ControlCodeGuard.Protect 产出的 map.Values 与本扫描器
/// 的 ControlCode 序列一致，防止两边漂移）。
/// ControlCodeGuard 之外补充的是常见模板/富文本形态（{0}、{name}、[color=...]、&lt;b&gt;、$var、
/// printf、Twine/保护占位符），作为额外的保守保护——它们只会让更多命中被跳过，不会放宽控制码保护。
/// </summary>
public static class ProtectedTextScanner
{
    // 与 ControlCodeGuard.Pattern 完全一致：MV/MZ \N[1] \V{2} \C[3] …；裸控制字符；%1；HTML <br>；实体。
    private static readonly Regex ControlCodeRegex = new(
        @"(\\[A-Za-z]+\[\d*\])" +          // \N[1]
        @"|(\\[A-Za-z\\{}|.!^<>%])" +      // \G \{ \} \. \| \! \^ \> \< \% \\
        @"|(%\d+)" +                        // %1
        @"|(<br\s*/?>)" +                   // <br> <br/>
        @"|(&#\d+;)" +                      // &#160;
        @"|(&[a-zA-Z]{2,8};)",              // &amp;
        RegexOptions.Compiled);

    private static readonly (ProtectedSpanKind kind, Regex regex)[] ExtraPatterns =
    {
        // 花括号模板：{0} {0:N2} {name} {name,-10} {{literal}}
        (ProtectedSpanKind.Placeholder, new Regex(
            @"\{\{[^{}\r\n]{0,60}\}\}" +
            @"|\{[A-Za-z_][A-Za-z0-9_.\-]{0,40}(?::[^{}\r\n]{0,30})?\}" +
            @"|\{\d+(?:[:!,][^{}\r\n]{0,30})?\}",
            RegexOptions.Compiled | RegexOptions.CultureInvariant)),

        // 变量：${name} $name（不把 "$5" 这类金额当变量）
        (ProtectedSpanKind.Variable, new Regex(
            @"\$\{[A-Za-z_][A-Za-z0-9_.]*\}|\$[A-Za-z_][A-Za-z0-9_]*",
            RegexOptions.Compiled | RegexOptions.CultureInvariant)),

        // printf：%s %d %.2f %1$s %(name)s %% （%1 已由 ControlCodeGuard 捕获，扫描后会把重叠区间合并）
        (ProtectedSpanKind.Placeholder, new Regex(
            @"%(?:\([A-Za-z_][A-Za-z0-9_]*\)|\d+\$)?" +
            @"[#0\- +']*\d*(?:\.\d+)?" +
            @"(?:hh|h|ll|l|z|t|j)?" +
            @"[diouxXeEfgGaAcspn%]",
            RegexOptions.Compiled | RegexOptions.CultureInvariant)),

        // 方括号标签/占位符：[name] [color=red] [/color] [url=...]
        (ProtectedSpanKind.RichText, new Regex(
            @"\[/?[A-Za-z_][A-Za-z0-9_\-]*(?:=[^\[\]\r\n]{0,80})?\]",
            RegexOptions.Compiled | RegexOptions.CultureInvariant)),

        // 尖括号标签：<b> <color=#fff> </color> <br/> <span ...>（<br> 已由 ControlCodeGuard 捕获）
        (ProtectedSpanKind.RichText, new Regex(
            @"</?[A-Za-z][A-Za-z0-9\-]*(?:\s[^<>\r\n]{0,120})?/?>",
            RegexOptions.Compiled | RegexOptions.CultureInvariant)),

        // 保护占位符与 Twine/Ren'Py 风格括号：⟦G1⟧ 〖…〗 ⟪…⟫ 〔…〕 [[link]] <<macro>> ｛…｝
        (ProtectedSpanKind.Placeholder, new Regex(
            @"⟦[^⟦⟧\r\n]{1,80}⟧|〖[^〖〗\r\n]{1,80}〗|⟪[^⟪⟫\r\n]{1,80}⟫|〔[^〔〕\r\n]{1,80}〕" +
            @"|\[\[[^\[\]\r\n]{1,120}\]\]|<<[^<>\r\n]{1,200}>>|｛[^｛｝\r\n]{1,80}｝",
            RegexOptions.Compiled | RegexOptions.CultureInvariant))
    };

    private static int Priority(ProtectedSpanKind kind) => kind switch
    {
        ProtectedSpanKind.ControlCode => 0,
        ProtectedSpanKind.Placeholder => 1,
        ProtectedSpanKind.Variable => 2,
        _ => 3
    };

    /// <summary>扫描一段文本里的受保护标记，按位置升序返回；重叠的规则会合并成一个区间。</summary>
    public static IReadOnlyList<ProtectedSpan> Scan(string? text)
    {
        if (string.IsNullOrEmpty(text)) return Array.Empty<ProtectedSpan>();

        var raw = new List<(int start, int end, ProtectedSpanKind kind)>();
        foreach (Match m in ControlCodeRegex.Matches(text))
            if (m.Success && m.Length > 0) raw.Add((m.Index, m.Index + m.Length, ProtectedSpanKind.ControlCode));

        foreach (var (kind, regex) in ExtraPatterns)
        {
            try
            {
                foreach (Match m in regex.Matches(text))
                    if (m.Success && m.Length > 0) raw.Add((m.Index, m.Index + m.Length, kind));
            }
            catch (RegexMatchTimeoutException)
            {
                // 这些规则都是线性/限长模式，正常不会超时；万一超时，保守把整段视为受保护占位符。
                return new[] { new ProtectedSpan(0, text.Length, ProtectedSpanKind.Placeholder, text) };
            }
        }

        if (raw.Count == 0) return Array.Empty<ProtectedSpan>();

        // 同一位置优先保留更长区间；ControlCode 在重叠合并时保持最高优先级。
        raw.Sort((a, b) => a.start != b.start ? a.start.CompareTo(b.start) : b.end.CompareTo(a.end));

        var result = new List<ProtectedSpan>();
        var curStart = raw[0].start;
        var curEnd = raw[0].end;
        var curKind = raw[0].kind;
        for (var i = 1; i < raw.Count; i++)
        {
            var r = raw[i];
            if (r.start < curEnd)
            {
                if (r.end > curEnd) curEnd = r.end;
                if (Priority(r.kind) < Priority(curKind)) curKind = r.kind;
            }
            else
            {
                result.Add(new ProtectedSpan(curStart, curEnd - curStart, curKind, text.Substring(curStart, curEnd - curStart)));
                curStart = r.start;
                curEnd = r.end;
                curKind = r.kind;
            }
        }
        result.Add(new ProtectedSpan(curStart, curEnd - curStart, curKind, text.Substring(curStart, curEnd - curStart)));
        return result;
    }

    /// <summary>命中区间 [start, start+length) 是否与任何受保护标记相交（包含部分重叠）。</summary>
    public static bool Intersects(IReadOnlyList<ProtectedSpan> spans, int start, int length)
    {
        if (length <= 0 || spans.Count == 0) return false;
        var end = start + length;
        foreach (var s in spans)
        {
            if (start < s.End && end > s.Start) return true;
        }
        return false;
    }

    /// <summary>
    /// 替换前后的保护结构是否一致：按顺序比较每个受保护标记的类别与原文。
    /// 位置可以变化（中文语序重排占位符是合法的），但数量、顺序、每个标记的原文必须一致。
    /// </summary>
    public static bool TryPreserveStructure(string before, string after, out string? reason)
    {
        reason = null;
        var a = Scan(before);
        var b = Scan(after);

        var n = Math.Min(a.Count, b.Count);
        for (var i = 0; i < n; i++)
        {
            if (a[i].Kind != b[i].Kind || !string.Equals(a[i].Text, b[i].Text, StringComparison.Ordinal))
            {
                reason = $"替换会改变受保护标记结构（第 {i + 1} 处：{a[i].Describe()} → {b[i].Describe()}）";
                return false;
            }
        }
        if (a.Count == b.Count) return true;

        if (b.Count > a.Count)
        {
            var added = b.Skip(n).Take(3).Select(s => s.Describe());
            reason = $"替换会引入新的受保护标记（{string.Join("、", added)}），已跳过整条";
        }
        else
        {
            var lost = a.Skip(n).Take(3).Select(s => s.Describe());
            reason = $"替换会丢失或改写受保护标记（{string.Join("、", lost)}），已跳过整条";
        }
        return false;
    }

    /// <summary>提取文本里所有受保护标记的原文（按出现顺序，去重后最多 max 个）。用于预览展示。</summary>
    public static List<string> Marks(string? text, int max = 8)
    {
        var spans = Scan(text);
        if (spans.Count == 0) return new List<string>();
        return spans.Select(s => s.Text).Distinct(StringComparer.Ordinal).Take(Math.Max(1, max)).ToList();
    }

    /// <summary>把文本里所有受保护标记的原文做短展示（如 "\N[1]、{0}"）。</summary>
    public static string DescribeMarks(string? text, int max = 6)
    {
        var marks = Marks(text, max);
        return marks.Count == 0 ? "" : string.Join("、", marks);
    }
}
