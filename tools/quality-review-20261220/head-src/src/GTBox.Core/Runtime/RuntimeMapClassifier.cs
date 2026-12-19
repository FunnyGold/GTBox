namespace GTBox.Core.Runtime;

/// <summary>
/// 04I 地图事件类型筛选的启发式分类（RPG Maker 事件没有统一的“宝箱/敌人/NPC”字段，只能按事件名估算）。
/// 仅用于列表/筛选，不改变事件或游戏状态；界面会明确标注“按名称估算”。
/// </summary>
public static class RuntimeMapClassifier
{
    public static readonly string[] Categories = { "全部", "宝箱", "敌人", "NPC", "传送点", "其它" };

    private static readonly string[] TreasureWords =
    {
        "宝箱", "寶箱", "chest", "treasure", "宝箱怪", "遺物", "宝物", "宝の", "金库", "木箱"
    };
    private static readonly string[] EnemyWords =
    {
        "敌人", "敵", "enemy", "battle", "战斗", "戦闘", "魔物", "怪物", "boss", "守护", "守卫", "卫兵", "骑士"
    };
    private static readonly string[] NpcWords =
    {
        "npc", "村民", "村人", "店员", "店員", "商人", "老者", "老人", "少女", "少年", "小孩", "孩子", "居民",
        "女人", "男人", "青年", "宿主", "人物", "路人", "姑娘", "爷爷", "奶奶", "母亲", "父亲", "先生", "小姐"
    };
    private static readonly string[] TeleportWords =
    {
        "传送", "傳送", "teleport", "transfer", "warp", "出口", "入口", "楼梯", "階段", "门", "扉", "crystal", "水晶", "gate"
    };

    public static string Classify(RuntimeMapEvent? ev)
    {
        var name = (ev?.Name ?? "").Trim();
        if (name.Length == 0) return "其它";
        var lower = name.ToLowerInvariant();
        if (ContainsAny(name, lower, TreasureWords)) return "宝箱";
        if (ContainsAny(name, lower, TeleportWords)) return "传送点";
        if (ContainsAny(name, lower, EnemyWords)) return "敌人";
        if (ContainsAny(name, lower, NpcWords)) return "NPC";
        return "其它";
    }

    public static bool Matches(RuntimeMapEvent? ev, string filter)
    {
        if (string.IsNullOrWhiteSpace(filter) || filter == "全部") return true;
        return Classify(ev) == filter;
    }

    private static bool ContainsAny(string original, string lower, string[] words)
    {
        foreach (var w in words)
            if (original.Contains(w, StringComparison.OrdinalIgnoreCase) || lower.Contains(w.ToLowerInvariant(), StringComparison.Ordinal))
                return true;
        return false;
    }
}
