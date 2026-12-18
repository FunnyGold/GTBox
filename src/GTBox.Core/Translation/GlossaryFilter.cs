using GTBox.Core.Models;

namespace GTBox.Core.Translation;

/// <summary>术语表过滤（搜索 + 范围 + 启用状态）与导入范围筛选：纯函数，便于自测。</summary>
public static class GlossaryFilter
{
    /// <param name="scope">all / global / game</param>
    /// <param name="enabled">null=全部，true=启用，false=停用</param>
    public static List<GlossaryEntry> Apply(IEnumerable<GlossaryEntry> entries, string? query,
        string scope = "all", bool? enabled = null, string? currentGameId = null)
    {
        var q = (query ?? "").Trim();
        IEnumerable<GlossaryEntry> result = entries;

        if (q.Length > 0)
            result = result.Where(e =>
                (e.Source ?? "").Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (e.Target ?? "").Contains(q, StringComparison.OrdinalIgnoreCase));

        if (scope == "global")
            result = result.Where(e => string.IsNullOrEmpty(e.GameId));
        else if (scope == "game")
            result = result.Where(e => !string.IsNullOrEmpty(e.GameId) &&
                                       (currentGameId is null || e.GameId == currentGameId));

        if (enabled is not null)
            result = result.Where(e => e.Enabled == enabled.Value);

        return result.ToList();
    }
}
