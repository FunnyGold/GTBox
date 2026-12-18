using System.Text.RegularExpressions;

namespace GTBox.Core.Translation;

/// <summary>
/// 译文清洗：把本地小模型常见的"格式垃圾"从译文里剥掉。
///
/// 实测（Qwen3-4B 跑 Ashfall 全本）约 8.8% 的译文带这类污染，全部集中在 UI/脚本短串，
/// 剧情段落为 0。典型形态：
/// <list type="bullet">
/// <item><c>["开始新游戏"]</c> —— 模型把 JSON 数组/引号一起吐出来</item>
/// <item><c>开始新游戏 /no_think</c> —— 把提示词尾巴抄进译文</item>
/// <item><c>开始\N[1</c> —— 控制码被截断（缺右括号）</item>
/// <item><c>开始\V</c> / <c>开始\</c> —— 多余的反斜杠碎片（<b>完整</b>的 <c>\V[2]</c> 是合法控制码，必须保留）</item>
/// <item><c>⟦G初⟧</c> —— 保护占位符被模型改坏（正确形态是 <c>⟦G1⟧</c>）</item>
/// </list>
///
/// 原则：**只剥不造**——清洗后如果变空、或者变成和原文一样，调用方应视为失败；
/// 占位符 <c>⟦Gn⟧</c> 一律保留（那是回填控制码用的锚点）。
/// </summary>
public static class TranslationSanitizer
{
    /// <summary>需要平衡的引号字符（成对出现）。</summary>
    private static readonly char[] QuoteChars = { '"', '\'', '“', '”', '‘', '’', '「', '」', '『', '』' };

    /// <summary>
    /// 参与"配对检查"的引号。**只算中日文引号**：
    /// ASCII 的 ' 是英文撇号（don't），" 在译文里也常单独出现，算进去会大量误报。
    /// </summary>
    private static readonly (char open, char close)[] QuotePairs =
    {
        ('“', '”'), ('‘', '’'), ('「', '」'), ('『', '』')
    };

    /// <summary>引号是否配对（对称引号按"偶数个"算）。用来体检存量译文有没有被写坏。</summary>
    public static bool IsQuoteBalanced(string? text)
    {
        if (string.IsNullOrEmpty(text)) return true;
        foreach (var (open, close) in QuotePairs)
        {
            var o = text.Count(c => c == open);
            var c2 = text.Count(c => c == close);
            if (open == close)
            {
                if (o % 2 != 0) return false;
            }
            else if (o != c2) return false;
        }
        return true;
    }

    /// <summary>数一遍每种引号的开/闭数量，用来做"清洗前后配对必须一致"的安全闸。</summary>
    internal static string QuoteSignature(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var counts = new int[QuotePairs.Length * 2];
        for (var i = 0; i < QuotePairs.Length; i++)
        {
            counts[i * 2] = text.Count(c => c == QuotePairs[i].open);
            counts[i * 2 + 1] = text.Count(c => c == QuotePairs[i].close);
        }
        return string.Join(",", counts);
    }

    /// <summary>合法的保护占位符：⟦G12⟧</summary>
    private static readonly Regex PlaceholderRe = new(@"⟦G\d+⟧", RegexOptions.Compiled);

    /// <summary>尾部/头部散落的 /no_think（含大小写与前后空格）</summary>
    private static readonly Regex NoThinkRe = new(@"\s*/no_think\s*", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>整体被引号/方括号包住：["x"]、"x"、“x”、『x』</summary>
    private static readonly Regex WrappedRe = new(
        @"^[\s]*[\[\(""'“”‘’「」『』]+(?<inner>[\s\S]*?)[\]\)""'“”‘’「」『』]+[\s]*$",
        RegexOptions.Compiled);

    /// <summary>残缺控制码：反斜杠 + 字母 + 没闭合的 [ （如 \N[1 、 \V[2）</summary>
    private static readonly Regex BrokenCodeRe = new(@"\\[A-Za-z]\[[^\]\s]*$", RegexOptions.Compiled);

    /// <summary>
    /// 裸反斜杠 + 字母 + **没有方括号**：<c>\N</c>、<c>\V</c>。
    /// 注意不能删 <c>\V[2]</c> 这种**合法完整控制码**，所以要求后面不是 <c>[</c>。
    /// </summary>
    private static readonly Regex BareCodeRe = new(@"\\[A-Za-z](?![\[])",
        RegexOptions.Compiled);

    /// <summary>被改坏的占位符：⟦G初⟧ / ⟦G⟧ / ⟦G1⟧ 混入多余字符</summary>
    private static readonly Regex BadPlaceholderRe = new(@"⟦[^⟧]{0,8}⟧", RegexOptions.Compiled);

    /// <summary>模型常见的"解释性前缀"：译文：/ Translation: 之类</summary>
    private static readonly Regex PrefixRe = new(
        @"^\s*(译文|翻译|Translation|Chinese)\s*[:：]\s*", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// 清洗一条译文。<paramref name="original"/> 用来做"没变/变空"的安全判断（可空）。
    /// 返回 (清洗后文本, 改动说明列表)；没改动时说明为空。
    /// </summary>
    public static (string text, List<string> changes) Sanitize(string? text, string? original = null)
    {
        var changes = new List<string>();
        if (string.IsNullOrEmpty(text)) return (text ?? "", changes);

        // 标记/脚本数据不洗：那是资源定义，剥一个字符就可能坏
        if (LooksLikeMarkup(text, original))
            return (text, changes);

        var s = text;

        // ① 去掉提示词尾巴
        if (NoThinkRe.IsMatch(s))
        {
            s = NoThinkRe.Replace(s, " ");
            changes.Add("去掉 /no_think");
        }

        // ② 去掉"译文："这类前缀
        if (PrefixRe.IsMatch(s))
        {
            s = PrefixRe.Replace(s, "");
            changes.Add("去掉解释性前缀");
        }

        s = s.Trim();

        // 记一份"剥壳前"的文本：剥完发现是空壳就还原，别把内容清没了
        var beforeUnwrap = s;

        // ③ 剥整体包裹的引号/方括号（可能套两层，最多剥 3 次）
        for (var i = 0; i < 3; i++)
        {
            var m = WrappedRe.Match(s);
            if (!m.Success || m.Groups["inner"].Value.Trim().Length == 0) break;
            var inner = m.Groups["inner"].Value.Trim();
            // 别把正常台词剥掉：内部只要还有**任何**引号字符就停手。
            // 实测教训：『我仍然梦见营地，』{n}说。『醒来时…』 这种串首尾也是引号，
            // 内层又含引号——剥掉首尾会把台词弄坏（一次跑了 478 条才发现）。
            if (inner.IndexOfAny(QuoteChars) >= 0) break;
            s = inner;
            changes.Add("剥掉外层引号/括号");
        }

        // ③b 残留的数组外框碎片：模型有时只吐了半边（开头 [" 或结尾 "]）
        if (s.StartsWith("[\"", StringComparison.Ordinal) && !s.EndsWith("\"]", StringComparison.Ordinal))
        {
            s = s[2..].Trim();
            changes.Add("剥掉残留的数组开头碎片");
        }
        else if (s.EndsWith("\"]", StringComparison.Ordinal) && !s.StartsWith("[\"", StringComparison.Ordinal))
        {
            s = s[..^2].Trim();
            changes.Add("剥掉残留的数组结尾碎片");
        }

        // ④ 控制码：先修残缺的，再删裸反斜杠
        if (BrokenCodeRe.IsMatch(s))
        {
            s = BrokenCodeRe.Replace(s, "");
            changes.Add("删掉残缺控制码");
        }
        if (BareCodeRe.IsMatch(s))
        {
            s = BareCodeRe.Replace(s, "");
            changes.Add("删掉裸控制码");
        }

        // ⑤ 占位符：合法的保留，改坏的修成 ⟦Gn⟧（编号丢了就没法还原，直接删）
        if (s.Contains('⟦') || s.Contains('⟧'))
        {
            var good = PlaceholderRe.Matches(s).Select(m => m.Value).ToHashSet(StringComparer.Ordinal);
            var fixedText = BadPlaceholderRe.Replace(s, m =>
            {
                if (good.Contains(m.Value)) return m.Value;          // 合法，保留
                var digits = new string(m.Value.Where(char.IsDigit).ToArray());
                if (digits.Length > 0) return $"⟦G{digits}⟧";        // ⟦G1⟧ / ⟦G初⟧ 之外带数字的
                // 模型把编号也糟蹋掉了（如 ⟦G初⟧）：占位符只按出现顺序编号，补成 ⟦G1⟧ 最可能对
                return "⟦G1⟧";
            });
            if (!string.Equals(fixedText, s, StringComparison.Ordinal))
            {
                s = fixedText;
                changes.Add("修掉改坏的保护占位符");
            }
        }

        // ⑥ 收尾：去首尾空白、把 3 个以上空格压成一个
        var beforeTrim = s;
        if (!s.Contains('\n'))            // 多行串不压空白：那多半是数组/分段译文，压了会乱
            s = Regex.Replace(s, @"[ \t]{2,}", " ");
        s = s.Trim();
        if (!string.Equals(beforeTrim, s, StringComparison.Ordinal) && changes.Count == 0)
            changes.Add("整理空白");

        // ⑦ 安全闸（一）：**不能把本来配平的引号弄坏**。
        // 反过来，本来就不配平的（模型抄坏的），清洗后修平是好事，允许。
        if (IsQuoteBalanced(text) && !IsQuoteBalanced(s))
        {
            return (text, new List<string> { "会把成对的引号弄坏，已放弃清洗" });
        }

        // ⑧ 安全闸（二）：清成空、或者清成和原文一样 → 还原（宁可留脏，不要丢内容）
        if (s.Length == 0 && !string.IsNullOrEmpty(text))
        {
            if (changes.Count > 0)
            {
                // 已经剥过壳但结果是空（[""] 这种空壳）：还原成原样再报告
                var restored = text.Trim();
                var reason = restored.Length > 2 && (restored[0] is '[' or '(' or '"' or '“' or '「')
                    ? "剥壳后为空，已放弃清洗"
                    : "清洗后为空，已放弃清洗";
                return (text, new List<string> { reason });
            }
            return (text, new List<string> { "清洗后为空，已放弃清洗" });
        }
        if (!string.IsNullOrEmpty(original) &&
            string.Equals(s.Trim(), original.Trim(), StringComparison.Ordinal))
        {
            return (text, new List<string> { "清洗后与原文相同，已放弃清洗" });
        }

        return (s, changes);
    }

    /// <summary>
    /// 像标记/脚本数据而不是"给人看的文字"——这类串**一律不清洗**。
    /// 实测踩到：SVG 片段 <c>&lt;路径 class="火焰" d="M"]</c> 被剥掉尾巴就坏了，
    /// 而它本来就不是给人读的译文。
    /// </summary>
    public static bool LooksLikeMarkup(string? text, string? original = null)
    {
        foreach (var t in new[] { text, original })
        {
            if (string.IsNullOrEmpty(t)) continue;
            // 含转义引号 " 的，多半是被拼接/序列化过的资源串（实测有 "[, 有一封信…\"大家…"] 这种）
            if (t.Contains("\\\"") || t.Contains("<") || t.Contains("class=") || t.Contains("style=") ||
                t.Contains("transform=") || t.Contains("d=\"M") || t.Contains("opacity="))
                return true;
        }
        return false;
    }

    /// <summary>快速判断"这条译文看起来脏不脏"（不清洗，只判）。</summary>
    public static bool LooksDirty(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        if (NoThinkRe.IsMatch(text)) return true;
        if (PrefixRe.IsMatch(text)) return true;
        if (BrokenCodeRe.IsMatch(text) || BareCodeRe.IsMatch(text)) return true;
        if ((text.Contains('⟦') || text.Contains('⟧')) && !PlaceholderRe.Replace(text, "").Contains('⟧'))
            return false;   // 占位符全合法
        if ((text.Contains('⟦') || text.Contains('⟧')))
        {
            var good = PlaceholderRe.Matches(text).Select(m => m.Value).ToHashSet(StringComparer.Ordinal);
            foreach (Match m in BadPlaceholderRe.Matches(text))
                if (!good.Contains(m.Value)) return true;
        }
        var trimmed = text.Trim();
        if (trimmed.Length >= 2 && (trimmed[0] is '[' or '(' or '"' or '“' or '「') &&
            (trimmed[^1] is ']' or ')' or '"' or '”' or '」'))
            return true;
        return false;
    }
}
