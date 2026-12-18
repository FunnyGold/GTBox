using GTBox.Core.Models;

namespace GTBox.Core.Translation;

/// <summary>
/// 术语表合并清理（第 2 步）：把重复/冲突的条目**停用**（不删除），可一步撤销。
///
/// 保留规则（同归一化原文）：
/// 本游戏 &gt; 全局 → 已锁定 &gt; 未锁定 → 命中多 &gt; 命中少 → 表里靠前 &gt; 靠后。
/// 另外：原文=译文、译文空 的条目本来就不生效，也一并停用（同样可撤销）。
/// </summary>
public sealed class GlossaryCleanupPlan
{
    public List<GlossaryEntry> Disable { get; } = new();
    public List<string> Reasons { get; } = new();
    public List<string> Errors { get; } = new();
    public int Checked { get; set; }
    public bool IsEmpty => Disable.Count == 0;
}

public static class GlossaryCleanup
{
    /// <summary>只算不改。</summary>
    public static GlossaryCleanupPlan Plan(IEnumerable<GlossaryEntry> entries, string? gameId = null)
    {
        var list = entries.ToList();
        var plan = new GlossaryCleanupPlan { Checked = list.Count };
        var toDisable = new HashSet<GlossaryEntry>();

        void Add(GlossaryEntry e, string reason)
        {
            if (e is null || toDisable.Contains(e)) return;
            toDisable.Add(e);
            plan.Reasons.Add(reason);
        }

        // 1) 原文=译文 / 译文空：本来就不生效，停用免得占位
        foreach (var e in list)
        {
            if (!e.Enabled) continue;
            var src = (e.Source ?? "").Trim();
            var tgt = (e.Target ?? "").Trim();
            if (src.Length == 0) continue;
            if (tgt.Length == 0)
            {
                Add(e, $"「{Trim(src)}」没有译文 → 停用");
                continue;
            }
            if (GlossaryAudit.Key(src) == GlossaryAudit.Key(tgt))
                Add(e, $"「{Trim(src)}」原文=译文 → 停用");
        }

        // 2) 同归一化原文：保留分最高的，其它停用
        // 只在"同一作用范围"内去重：全局一条 + 本游戏一条是合法的覆盖关系，都留着
        var groups = list
            .Where(e => e.Enabled && !string.IsNullOrWhiteSpace(e.Source))
            .GroupBy(e => GlossaryAudit.Key(e.Source) + "\u0001" + (e.GameId ?? ""))
            .Where(g => g.Count() > 1);

        foreach (var g in groups)
        {
            var ordered = g
                .OrderByDescending(e => string.IsNullOrEmpty(e.GameId) ? 0 : (e.GameId == gameId ? 2 : 1))
                .ThenByDescending(e => e.Locked)
                .ThenByDescending(e => e.Hits)
                .ThenBy(e => list.IndexOf(e))
                .ToList();
            var keep = ordered[0];
            if (toDisable.Contains(keep))
            {
                // 保留项本身已被判定停用（原文=译文等），那就从剩下的里再挑一条能用的
                keep = ordered.FirstOrDefault(e => !toDisable.Contains(e)) ?? keep;
            }
            if (keep is null) continue;

            foreach (var e in ordered.Where(e => !ReferenceEquals(e, keep)))
            {
                var why = e.Locked ? "（锁定了，但同原文有更优先的）" : "";
                var scope = string.IsNullOrEmpty(e.GameId) ? "全局" : "本游戏";
                Add(e, $"「{Trim(e.Source)}」→「{Trim(e.Target)}」与「{Trim(keep.Target)}」重复（{scope}） → 停用{why}");
            }
        }

        plan.Disable.AddRange(toDisable);
        return plan;
    }

    /// <summary>执行（只改 Enabled），返回被停用的条目，供撤销。</summary>
    public static List<GlossaryEntry> Apply(GlossaryCleanupPlan plan)
    {
        var changed = new List<GlossaryEntry>();
        foreach (var e in plan.Disable)
        {
            if (!e.Enabled) continue;
            e.Enabled = false;
            changed.Add(e);
        }
        return changed;
    }

    public static void Undo(IEnumerable<GlossaryEntry> changed)
    {
        foreach (var e in changed) e.Enabled = true;
    }

    private static string Trim(string s, int max = 16)
        => string.IsNullOrEmpty(s) ? "" : s.Length <= max ? s : s[..max] + "…";

    public static string Describe(GlossaryCleanupPlan plan)
    {
        if (plan.IsEmpty) return $"检查了 {plan.Checked} 条：没有需要清理的。";
        var head = $"检查了 {plan.Checked} 条，将停用 {plan.Disable.Count} 条（不删除，可撤销）：";
        var lines = plan.Reasons.Take(12).Select(r => "· " + r).ToList();
        if (plan.Reasons.Count > lines.Count) lines.Add($"…还有 {plan.Reasons.Count - lines.Count} 条");
        return head + "\n" + string.Join("\n", lines);
    }
}
