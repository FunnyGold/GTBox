using System.IO;
using GTBox.Core.Models;

namespace GTBox.Core.Translation;

/// <summary>一条可清洗的译文（只读快照，界面列表直接绑它）。</summary>
public sealed class CleanCandidate
{
    public string File { get; init; } = "";
    public string Locator { get; init; } = "";
    public string Original { get; init; } = "";
    public string Before { get; init; } = "";
    public string After { get; init; } = "";
    public List<string> Why { get; init; } = new();

    /// <summary>界面上显示的"原因"（用顿号连起来）。</summary>
    public string WhyText => string.Join("、", Why);

    /// <summary>界面上显示的"改前 → 改后"（各自截断，长串不撑破列表）。</summary>
    public string ChangeText => Short(Before) + "  →  " + Short(After);

    private static string Short(string s)
    {
        s = (s ?? "").Replace("\r", "").Replace("\n", "⏎");
        return s.Length <= 46 ? s : s[..46] + "…";
    }
}

/// <summary>
/// 清洗计划的**唯一实现**：CLI（clean 命令）和界面（翻译中心）都调它。
///
/// 为什么不各写一份：清洗规则本来就容易改来改去（引号、占位符、控制码），
/// 两处实现迟早不一致 —— 而那意味着"界面上看着清了，实际没清"。
/// </summary>
public static class CleanPlanner
{
    /// <summary>扫一遍项目，列出"可清洗"的条目（**不改任何东西**）。</summary>
    public static CleanPlan Build(TranslationProject? project, int scanLimit = int.MaxValue)
    {
        var plan = new CleanPlan
        {
            Total = project?.Segments.Count ?? 0
        };
        if (project is null) return plan;

        foreach (var seg in project.Segments)
        {
            var cur = seg.Translated;
            if (string.IsNullOrWhiteSpace(cur)) continue;

            // 顺手体检：引号被写坏的存量译文（不属于清洗范围，单独计数给用户看）
            if (!TranslationSanitizer.IsQuoteBalanced(cur)) plan.Unbalanced++;

            var (clean, why) = TranslationSanitizer.Sanitize(cur, seg.Original);
            if (why.Count == 0 || string.Equals(clean, cur, StringComparison.Ordinal)) continue;
            // 清洗器在"清成空/清成原文"时会放弃并返回原因，这里要排除掉（那不是可执行的修改）
            if (why.Any(w => w.Contains("放弃"))) continue;

            plan.Changes.Add(new CleanCandidate
            {
                File = seg.File ?? "",
                Locator = seg.Locator ?? "",
                Original = seg.Original ?? "",
                Before = cur!,
                After = clean,
                Why = why
            });
            if (plan.Changes.Count >= scanLimit) break;
        }
        return plan;
    }

    /// <summary>
    /// 把计划落到项目上（**只改内存**，调用方自己决定何时 Save）。
    /// 用 Before 精确匹配，避免"扫描后又改过译文"时覆盖掉新内容。
    /// 返回实际改了几条。
    /// </summary>
    public static int ApplyTo(TranslationProject project, CleanPlan plan)
    {
        if (project is null || plan is null || plan.Changes.Count == 0) return 0;
        var byKey = plan.Changes
            .GroupBy(c => (c.File, c.Locator))
            .ToDictionary(g => g.Key, g => g.First());
        var applied = 0;
        foreach (var seg in project.Segments)
        {
            if (!byKey.TryGetValue((seg.File ?? "", seg.Locator ?? ""), out var c)) continue;
            // 只有内容仍然等于"扫描时的样子"才改（防止覆盖用户刚手工改过的译文）
            if (!string.Equals(seg.Translated, c.Before, StringComparison.Ordinal)) continue;
            seg.Translated = c.After;
            applied++;
        }
        return applied;
    }
}

/// <summary>一次清洗扫描的结果。</summary>
public sealed class CleanPlan
{
    /// <summary>项目总条数。</summary>
    public int Total { get; init; }
    /// <summary>引号不配平的条数（体检，不参与清洗）。</summary>
    public int Unbalanced { get; set; }
    /// <summary>可清洗的条目。</summary>
    public List<CleanCandidate> Changes { get; } = new();

    public int Count => Changes.Count;
    public bool Any => Changes.Count > 0;
}
