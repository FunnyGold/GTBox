using System.Text;
using System.Text.Json;

namespace GTBox.Core.Storage;

public sealed class QueueEntry
{
    public string GameId { get; set; } = "";
    public string GameName { get; set; } = "";
    public string Label { get; set; } = "";
    /// <summary>translate / apply</summary>
    public string Mode { get; set; } = "translate";
    public List<int> MapIds { get; set; } = new();
    public bool Enabled { get; set; } = true;

    public string Display => (string.IsNullOrEmpty(GameName) ? "" : GameName + " · ") + Label +
                             "（" + (Mode == "apply" ? "回写" : "翻译") + "）";
}

/// <summary>队列排序助手。</summary>
public static class QueueOrder
{
    /// <summary>在同一个分组（按 groupKey 相同）内把 item 上移/下移一格。</summary>
    public static bool MoveWithinGroup<T>(IList<T> list, T item, Func<T, string> groupKey, int direction)
    {
        var index = list.IndexOf(item);
        if (index < 0) return false;
        var key = groupKey(item);
        var group = list.Where(x => groupKey(x) == key).ToList();
        var pos = group.IndexOf(item);
        var targetPos = pos + direction;
        if (targetPos < 0 || targetPos >= group.Count) return false;
        var target = group[targetPos];
        var targetIndex = list.IndexOf(target);
        list.RemoveAt(index);
        list.Insert(targetIndex, item);
        return true;
    }

    /// <summary>把 item 在它所属分组内移到最前/最后。</summary>
    public static bool MoveToGroupEdge<T>(IList<T> list, T item, Func<T, string> groupKey, bool toTop)
    {
        var index = list.IndexOf(item);
        if (index < 0) return false;
        var key = groupKey(item);
        var group = list.Where(x => groupKey(x) == key).ToList();
        if (group.Count <= 1) return false;
        var target = toTop ? group[0] : group[^1];
        if (ReferenceEquals(target, item)) return false;
        var targetIndex = list.IndexOf(target);
        list.RemoveAt(index);
        list.Insert(toTop ? targetIndex : targetIndex, item);
        return true;
    }

    /// <summary>把 from 位置的任务移动到 to 位置（越界自动夹取）。</summary>
    public static void Move<T>(List<T> list, int from, int to)
    {
        if (from < 0 || from >= list.Count) return;
        to = Math.Clamp(to, 0, list.Count - 1);
        if (from == to) return;
        var item = list[from];
        list.RemoveAt(from);
        list.Insert(to, item);
    }
}

public static class QueueStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    private static string FilePath => Path.Combine(AppPaths.DataDir, "queue.json");

    public static List<QueueEntry> Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new List<QueueEntry>();
            return JsonSerializer.Deserialize<List<QueueEntry>>(File.ReadAllText(FilePath), Options) ?? new List<QueueEntry>();
        }
        catch (Exception ex)
        {
            Log.Warn("读取队列失败：" + ex.Message);
            return new List<QueueEntry>();
        }
    }

    public static void Save(IEnumerable<QueueEntry> entries)
    {
        try
        {
            var json = JsonSerializer.Serialize(entries.ToList(), Options);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception ex) { Log.Warn("保存队列失败：" + ex.Message); }
    }

    public static void Clear()
    {
        try { File.Delete(FilePath); } catch { }
    }
}
