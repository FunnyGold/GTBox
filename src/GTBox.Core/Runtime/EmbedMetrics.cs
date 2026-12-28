using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GTBox.Core.Runtime;

/// <summary>G4.3 单次原生嵌入启动指标（本地 JSONL；不含密钥/完整路径，note 截断并去换行）。</summary>
public sealed record EmbedLaunchMetric
{
    [JsonPropertyName("ts")] public long TimestampUnixMs { get; init; }
    [JsonPropertyName("ok")] public bool Ok { get; init; }
    [JsonPropertyName("game")] public string GameId { get; init; } = "";
    [JsonPropertyName("engine")] public string EngineId { get; init; } = "";
    [JsonPropertyName("duration_ms")] public long DurationMs { get; init; }
    [JsonPropertyName("adopted")] public bool AdoptedExisting { get; init; }
    [JsonPropertyName("owned")] public int OwnedChildren { get; init; }
    [JsonPropertyName("note")] public string Note { get; init; } = "";
}

public sealed record EmbedMetricsSummary(
    int Launches,
    int Ok,
    int Failed,
    int Adopted,
    int OwnedLaunches,
    double AvgDurationMs,
    long MaxDurationMs,
    long LastTimestampUnixMs)
{
    public double SuccessRate => Launches > 0 ? (double)Ok / Launches : 0;
}

/// <summary>
/// G4.3 嵌入启动指标存储：best-effort JSONL 追加（失败不抛、不影响启动），读取时跳过坏行，汇总成功/失败/耗时/Owned。
/// 仅统计 NativeEmbedSession.StartAsync 的启动结果；不含写盘量/动态覆盖/崩溃（后续扩展）。
/// </summary>
public static class EmbedMetrics
{
    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static string DefaultPath => Path.Combine(GTBox.Core.AppPaths.DataDir, "logs", "embed-metrics.jsonl");

    public static long ElapsedMs(long startTimestamp) =>
        (long)Math.Round((Stopwatch.GetTimestamp() - startTimestamp) * 1000.0 / Stopwatch.Frequency);

    public static bool TryRecordLaunch(bool ok, string? gameId, string? engineId, long durationMs,
        bool adoptedExisting, int ownedChildren, string note = "", string? path = null)
    {
        var record = new EmbedLaunchMetric
        {
            TimestampUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Ok = ok,
            GameId = CleanText(gameId, 80),
            EngineId = CleanText(engineId, 40),
            DurationMs = Math.Max(0, durationMs),
            AdoptedExisting = adoptedExisting,
            OwnedChildren = Math.Max(0, ownedChildren),
            Note = CleanText(note, 200),
        };
        return TryAppend(record, path);
    }

    public static bool TryAppend(EmbedLaunchMetric record, string? path = null)
    {
        ArgumentNullException.ThrowIfNull(record);
        try
        {
            var file = string.IsNullOrWhiteSpace(path) ? DefaultPath : path;
            var line = JsonSerializer.Serialize(record, JsonOptions) + "\n";
            lock (Gate)
            {
                var dir = Path.GetDirectoryName(file);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.AppendAllText(file, line, new UTF8Encoding(false));
            }
            return true;
        }
        catch { return false; }
    }

    public static IReadOnlyList<EmbedLaunchMetric> ReadAll(string? path = null)
    {
        var file = string.IsNullOrWhiteSpace(path) ? DefaultPath : path;
        var rows = new List<EmbedLaunchMetric>();
        try
        {
            if (!File.Exists(file)) return rows;
            var lines = File.ReadAllLines(file, Encoding.UTF8);
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                try
                {
                    var record = JsonSerializer.Deserialize<EmbedLaunchMetric>(line, JsonOptions);
                    if (record is not null) rows.Add(record);
                }
                catch { /* 坏行忽略，保持可读 */ }
                if (rows.Count >= 20000) break;
            }
        }
        catch { }
        return rows;
    }

    public static EmbedMetricsSummary Summarize(IEnumerable<EmbedLaunchMetric> records)
    {
        var list = records.Where(r => r is not null).ToList();
        if (list.Count == 0) return new EmbedMetricsSummary(0, 0, 0, 0, 0, 0, 0, 0);
        var launches = list.Count;
        var ok = list.Count(r => r.Ok);
        var failed = launches - ok;
        var adopted = list.Count(r => r.AdoptedExisting);
        var owned = list.Count(r => r.OwnedChildren > 0);
        var avg = list.Average(r => (double)Math.Max(0, r.DurationMs));
        var max = list.Max(r => Math.Max(0, r.DurationMs));
        var last = list.Max(r => r.TimestampUnixMs);
        return new EmbedMetricsSummary(launches, ok, failed, adopted, owned, Math.Round(avg, 1), max, last);
    }

    private static string CleanText(string? value, int maxChars)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var sb = new StringBuilder(Math.Min(value.Length, maxChars));
        foreach (var c in value)
        {
            if (c == '\r' || c == '\n' || c == '\t') sb.Append(' ');
            else if (c >= ' ' && c != '\u007f') sb.Append(c);
            if (sb.Length >= maxChars) break;
        }
        return sb.ToString();
    }
}
