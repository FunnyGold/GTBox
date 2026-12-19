using System.Text;
using System.Text.Json;

namespace GTBox.Core.Storage;

public sealed class QueueHistoryEntry
{
    public string Time { get; set; } = "";
    public string GameId { get; set; } = "";
    public string GameName { get; set; } = "";
    public string Label { get; set; } = "";
    public string Mode { get; set; } = "translate";
    /// <summary>queue / manual</summary>
    public string Source { get; set; } = "queue";
    public string Result { get; set; } = "";
    public int Done { get; set; }
    public int Total { get; set; }
    public long ElapsedMs { get; set; }
    public List<int> MapIds { get; set; } = new();

    public string Display => $"{Time}  {(Source == "manual" ? "[手动] " : "")}{GameName} · {Label}" +
                             $"（{(Mode == "apply" ? "回写" : "翻译")}）→ {Result}";
}

/// <summary>队列执行历史，存 data\queue-history.json（最多 200 条）。</summary>
public static class QueueHistoryStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    public const int MaxEntries = 200;

    private static string FilePath => Path.Combine(AppPaths.DataDir, "queue-history.json");

    public static List<QueueHistoryEntry> Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new List<QueueHistoryEntry>();
            return JsonSerializer.Deserialize<List<QueueHistoryEntry>>(File.ReadAllText(FilePath), Options) ?? new();
        }
        catch (Exception ex)
        {
            Log.Warn("读取队列历史失败：" + ex.Message);
            return new List<QueueHistoryEntry>();
        }
    }

    public static void Append(QueueHistoryEntry entry)
    {
        try
        {
            var list = Load();
            list.Insert(0, entry);
            if (list.Count > MaxEntries) list = list.Take(MaxEntries).ToList();
            var json = JsonSerializer.Serialize(list, Options);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception ex) { Log.Warn("写入队列历史失败：" + ex.Message); }
    }

    public static void Clear()
    {
        try { File.Delete(FilePath); } catch { }
    }
}
