namespace GTBox.App;

/// <summary>P2-3：Ctrl+K 命令面板的纯逻辑（过滤 / 上下移动），供窗口与自测共用。</summary>
public static class CommandPaletteLogic
{
    public static List<T> Filter<T>(IEnumerable<T> all, string? query, Func<T, string> title, Func<T, string> hint)
    {
        var list = all.ToList();
        var q = (query ?? "").Trim();
        if (q.Length == 0) return list;
        return list.Where(i => title(i).Contains(q, StringComparison.OrdinalIgnoreCase)
                               || hint(i).Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>将选中索引移动 delta（夹在 [0, count-1]）；空列表返回 -1。</summary>
    public static int MoveIndex(int currentIndex, int count, int delta)
    {
        if (count <= 0) return -1;
        return Math.Clamp(currentIndex + delta, 0, count - 1);
    }
}
