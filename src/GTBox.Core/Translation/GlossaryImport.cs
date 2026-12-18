using GTBox.Core.Models;

namespace GTBox.Core.Translation;

public sealed class GlossaryImportPlan
{
    public List<GlossaryEntry> Added { get; } = new();
    public List<GlossaryEntry> Updated { get; } = new();
    public int SkippedUpdates { get; set; }
    /// <summary>已锁定而未被覆盖的条数。</summary>
    public int SkippedLocked { get; set; }
    public int Unchanged { get; set; }
    public List<string> Errors { get; } = new();
}

public static class GlossaryImport
{
    /// <summary>按范围筛选导入条目：all / global / game。</summary>
    public static List<GlossaryEntry> FilterByScope(IEnumerable<GlossaryEntry> entries, string? scope, string? currentGameId)
        => scope switch
        {
            "global" => entries.Where(e => string.IsNullOrEmpty(e.GameId)).ToList(),
            "game" => entries.Where(e => !string.IsNullOrEmpty(e.GameId) &&
                                         (currentGameId is null || e.GameId == currentGameId)).ToList(),
            _ => entries.ToList()
        };

    /// <summary>把导入条目合并到现有表：新增/更新/无变化分开统计（同一次导入内也去重）。</summary>
    /// <param name="addOnly">只新增，不覆盖已有译文。</param>
    public static GlossaryImportPlan Plan(IEnumerable<GlossaryEntry> imported, IEnumerable<GlossaryEntry> existing, bool addOnly = false)
    {
        var plan = new GlossaryImportPlan();
        var current = existing.ToList();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var e in imported)
        {
            if (string.IsNullOrWhiteSpace(e.Source))
            {
                plan.Errors.Add("原文为空，已跳过");
                continue;
            }
            var key = e.Source + "\u0001" + (e.GameId ?? "");
            if (!seen.Add(key)) continue;

            var match = current.FirstOrDefault(x => x.Source == e.Source && (x.GameId ?? "") == (e.GameId ?? ""));
            if (match is null)
            {
                current.Add(e);
                plan.Added.Add(e);
                continue;
            }

            if (match.Target == e.Target && match.CaseSensitive == e.CaseSensitive && match.Enabled == e.Enabled)
            {
                plan.Unchanged++;
                continue;
            }

            if (addOnly) { plan.SkippedUpdates++; continue; }
            if (match.Locked) { plan.SkippedLocked++; continue; }   // 已锁定：导入不覆盖
            plan.Updated.Add(e);
        }
        return plan;
    }
}
