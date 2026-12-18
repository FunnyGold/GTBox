using GTBox.Core.Models;

namespace GTBox.Core.Saves;

/// <summary>存档编辑的快捷填充（只改 NewValue，不落盘）。</summary>
public static class SaveQuickActions
{
    public const int MaxGold = 9999999;
    public const int MaxLevel = 99;
    public const int DefaultItemCount = 99;

    public static bool IsGold(SaveField f) =>
        f.Group == "队伍" && (f.Label.Contains("金钱") || f.Path.Contains("gold", StringComparison.OrdinalIgnoreCase));

    public static bool IsLevel(SaveField f) =>
        f.Group == "角色" && f.Label.EndsWith("· 等级", StringComparison.Ordinal);

    public static bool IsItemCount(SaveField f) => f.Group is "道具" or "武器" or "防具";

    public static int FillGold(IEnumerable<SaveField> fields) => Fill(fields, IsGold, MaxGold);

    public static int FillLevels(IEnumerable<SaveField> fields) => Fill(fields, IsLevel, MaxLevel);

    public static int FillItemCounts(IEnumerable<SaveField> fields, int count = DefaultItemCount)
        => Fill(fields, IsItemCount, count);

    private static int Fill(IEnumerable<SaveField> fields, Func<SaveField, bool> predicate, int value)
    {
        int n = 0;
        foreach (var f in fields)
        {
            if (!predicate(f)) continue;
            if (f.Kind != JsonKind.Number) continue;
            f.NewValue = value.ToString();
            n++;
        }
        return n;
    }
}
