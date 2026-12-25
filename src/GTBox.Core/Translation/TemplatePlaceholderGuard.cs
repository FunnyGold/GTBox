using System.Text.RegularExpressions;

namespace GTBox.Core.Translation;

/// <summary>M1：runtime-template 占位符安全校验（⟦0⟧…⟦n⟧ 编号集合一致、每个恰好一次；普通段恒通过）。</summary>
public static class TemplatePlaceholderGuard
{
    private static readonly Regex MarkerRx = new(@"⟦(\d+)⟧", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    public const string TemplateKind = "runtime-template";
    public const string InvalidMessage = "动态模板译文占位符缺失、重复、多余或编号不一致，已拒绝写入/保存（须保留与原文相同的 ⟦n⟧ 编号集合且每个恰好一次）";

    public static bool IsTemplateKind(string? kind)
        => string.Equals(kind, TemplateKind, StringComparison.OrdinalIgnoreCase);

    /// <summary>非模板段恒接受；模板段允许空译文（待译），非空则必须通过 IsValid。</summary>
    public static bool IsAcceptableSegment(string? kind, string? original, string? translated)
    {
        if (!IsTemplateKind(kind)) return true;
        if (string.IsNullOrWhiteSpace(translated)) return true;
        return IsValid(original, translated);
    }

    public static bool IsValid(string? original, string? translated)
    {
        if (string.IsNullOrEmpty(original) || string.IsNullOrEmpty(translated)) return false;
        var oms = MarkerRx.Matches(original);
        var tms = MarkerRx.Matches(translated);
        if (oms.Count is < 1 or > 8 || tms.Count != oms.Count) return false;
        var os = new HashSet<int>();
        foreach (Match m in oms)
        {
            if (!int.TryParse(m.Groups[1].Value, out int idx) || idx < 0 || idx >= oms.Count || !os.Add(idx)) return false;
        }
        var ts = new HashSet<int>();
        foreach (Match m in tms)
        {
            if (!int.TryParse(m.Groups[1].Value, out int idx) || !os.Contains(idx) || !ts.Add(idx)) return false;
        }
        if (ts.Count != os.Count) return false;
        // 未配对/非法 marker 不得残留页面。
        if (MarkerRx.Replace(original, "").IndexOfAny(new[] { '⟦', '⟧' }) >= 0) return false;
        if (MarkerRx.Replace(translated, "").IndexOfAny(new[] { '⟦', '⟧' }) >= 0) return false;
        return true;
    }
}
