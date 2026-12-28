using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GTBox.Core.Runtime;

/// <summary>G4.3 单次原生嵌入启动指标（本地 JSONL；不含密钥/完整路径，note 截断并去换行）。</summary>
public sealed record EmbedLaunchMetric
{
    [JsonPropertyName("kind")] public string Kind { get; init; } = "launch";
    [JsonPropertyName("ts")] public long TimestampUnixMs { get; init; }
    [JsonPropertyName("ok")] public bool Ok { get; init; }
    [JsonPropertyName("game")] public string GameId { get; init; } = "";
    [JsonPropertyName("engine")] public string EngineId { get; init; } = "";
    [JsonPropertyName("duration_ms")] public long DurationMs { get; init; }
    [JsonPropertyName("adopted")] public bool AdoptedExisting { get; init; }
    [JsonPropertyName("owned")] public int OwnedChildren { get; init; }
    [JsonPropertyName("files")] public int FilesChanged { get; init; }
    [JsonPropertyName("values")] public int ValuesChanged { get; init; }
    [JsonPropertyName("bytes")] public long BytesWritten { get; init; }
    [JsonPropertyName("exit_code")] public int ExitCode { get; init; }
    [JsonPropertyName("hits")] public int Hits { get; init; }
    [JsonPropertyName("misses")] public int Misses { get; init; }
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
    long LastTimestampUnixMs,
    int Stops,
    int StopKill,
    int StopDetach,
    int StopAdopted,
    int Writebacks = 0,
    int WritebackOk = 0,
    int WritebackFailed = 0,
    long WritebackFiles = 0,
    long WritebackValues = 0,
    long WritebackBytes = 0,
    int Exits = 0,
    int ExitOk = 0,
    int ExitNonZero = 0,
    int StopExited = 0,
    int Injections = 0,
    int InjectOk = 0,
    int InjectFailed = 0,
    long InjectHits = 0,
    long InjectMisses = 0)
{
    public double SuccessRate => Launches > 0 ? (double)Ok / Launches : 0;
}

/// <summary>G4.3 两份指标汇总的增量（after - before）；SuccessRatePp 为百分点差，AvgDurationMs 为毫秒差。</summary>
public sealed record EmbedMetricsDelta(
    int Launches,
    int Ok,
    int Failed,
    double SuccessRatePp,
    double AvgDurationMs,
    long MaxDurationMs,
    int Stops,
    int StopKill,
    int StopDetach,
    int StopAdopted,
    int StopExited,
    int Writebacks,
    int WritebackOk,
    int WritebackFailed,
    long WritebackFiles,
    long WritebackValues,
    long WritebackBytes,
    int Exits,
    int ExitOk,
    int ExitNonZero,
    int Injections,
    int InjectOk,
    int InjectFailed,
    long InjectHits,
    long InjectMisses);

/// <summary>
/// G4.3 嵌入启动指标存储：best-effort JSONL 追加（失败不抛、不影响启动），读取时跳过坏行，汇总成功/失败/耗时/Owned。
/// 统计 NativeEmbedSession 启动/停止、翻译回写（writeback）、游戏自行退出（exit，退出码线索）与 WebView2 动态注入（inject）。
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
            Kind = "launch",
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

    /// <summary>记录停止事件：adopted 接管（stop_adopted）、kill（stop_kill，含关闭/结束）、detach（stop_detach，用户脱离）。</summary>
    public static bool TryRecordStop(bool adoptedExisting, bool killGame, string? gameId, string? engineId,
        long durationMs, int ownedChildren, string note = "", string? path = null)
    {
        var kind = adoptedExisting ? "stop_adopted" : killGame ? "stop_kill" : "stop_detach";
        var record = new EmbedLaunchMetric
        {
            Kind = kind,
            TimestampUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Ok = true,
            GameId = CleanText(gameId, 80),
            EngineId = CleanText(engineId, 40),
            DurationMs = Math.Max(0, durationMs),
            AdoptedExisting = adoptedExisting,
            OwnedChildren = Math.Max(0, ownedChildren),
            Note = CleanText(note, 200),
        };
        return TryAppend(record, path);
    }

    /// <summary>记录“宿主清理时游戏已自行退出”的停止事件（kind=stop_exited；不误记为用户/宿主 kill）。</summary>
    public static bool TryRecordStopExited(string? gameId, string? engineId, long durationMs, int ownedChildren,
        string note = "cleanup", string? path = null)
    {
        var record = new EmbedLaunchMetric
        {
            Kind = "stop_exited",
            TimestampUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Ok = true,
            GameId = CleanText(gameId, 80),
            EngineId = CleanText(engineId, 40),
            DurationMs = Math.Max(0, durationMs),
            OwnedChildren = Math.Max(0, ownedChildren),
            Note = CleanText(note, 200),
        };
        return TryAppend(record, path);
    }

    /// <summary>
    /// 记录一次翻译回写（apply）：files/values 来自 PatchResult；bytes 为变更文件写后大小合计（近似写盘量，由调用方测）。
    /// 仅记录元数据，不含文件路径/译文内容。
    /// </summary>
    public static bool TryRecordWriteback(bool ok, string? gameId, string? engineId, long durationMs,
        int filesChanged, int valuesChanged, long bytesWritten, string note = "", string? path = null)
    {
        var record = new EmbedLaunchMetric
        {
            Kind = "writeback",
            TimestampUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Ok = ok,
            GameId = CleanText(gameId, 80),
            EngineId = CleanText(engineId, 40),
            DurationMs = Math.Max(0, durationMs),
            FilesChanged = Math.Max(0, filesChanged),
            ValuesChanged = Math.Max(0, valuesChanged),
            BytesWritten = Math.Max(0, bytesWritten),
            Note = CleanText(note, 200),
        };
        return TryAppend(record, path);
    }

    /// <summary>
    /// 记录宿主观测到的“游戏自行退出”（不是用户关闭宿主）：exit_code=0 正常；非零仅作异常退出/崩溃线索，不等同于确认崩溃。
    /// stage 为 runtime（启动完成后）或 startup（启动完成前）。
    /// </summary>
    public static bool TryRecordGameExit(string? gameId, string? engineId, int exitCode, string stage = "runtime", string? path = null)
    {
        var record = new EmbedLaunchMetric
        {
            Kind = "exit",
            TimestampUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Ok = exitCode == 0,
            GameId = CleanText(gameId, 80),
            EngineId = CleanText(engineId, 40),
            ExitCode = exitCode,
            Note = CleanText("stage=" + (stage ?? "") + ";exit=" + exitCode, 200),
        };
        return TryAppend(record, path);
    }

    /// <summary>
    /// 记录 WebView2 运行时注入（动态覆盖）结果：ok=是否收到 installed=true 回执；hits/misses 来自回执统计。
    /// 当前仅覆盖 RuntimeHostWindow（MV/MZ/Twine），不含 Godot/Ren'Py 覆盖包/字体 hook。
    /// </summary>
    public static bool TryRecordInject(bool ok, string? gameId, string? engineId, long durationMs,
        int hits, int misses, string note = "", string? path = null)
    {
        var record = new EmbedLaunchMetric
        {
            Kind = "inject",
            TimestampUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Ok = ok,
            GameId = CleanText(gameId, 80),
            EngineId = CleanText(engineId, 40),
            DurationMs = Math.Max(0, durationMs),
            Hits = Math.Max(0, hits),
            Misses = Math.Max(0, misses),
            Note = CleanText(note, 200),
        };
        return TryAppend(record, path);
    }

    /// <summary>按变更相对路径合计游戏目录内已存在文件的大小（写后大小，用于写盘量近似）；缺失/越界/异常跳过。</summary>
    public static long SumChangedFileBytes(string? rootDir, IEnumerable<string>? relativePaths)
    {
        if (string.IsNullOrWhiteSpace(rootDir) || relativePaths is null) return 0;
        long total = 0;
        try
        {
            foreach (var rel in relativePaths)
            {
                if (string.IsNullOrWhiteSpace(rel)) continue;
                try
                {
                    var full = Path.IsPathRooted(rel) ? rel : Path.Combine(rootDir, rel);
                    var info = new FileInfo(full);
                    if (info.Exists) total += info.Length;
                }
                catch { }
            }
        }
        catch { }
        return total;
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
        if (list.Count == 0) return new EmbedMetricsSummary(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        var launchList = list.Where(IsLaunch).ToList();
        var writebackList = list.Where(IsWriteback).ToList();
        var exitList = list.Where(IsExit).ToList();
        var injectList = list.Where(IsInject).ToList();
        var stops = list.Count(IsStop);
        var stopKill = list.Count(r => string.Equals(r.Kind, "stop_kill", StringComparison.Ordinal));
        var stopDetach = list.Count(r => string.Equals(r.Kind, "stop_detach", StringComparison.Ordinal));
        var stopAdopted = list.Count(r => string.Equals(r.Kind, "stop_adopted", StringComparison.Ordinal));
        var launches = launchList.Count;
        var ok = launchList.Count(r => r.Ok);
        var failed = launches - ok;
        var adopted = launchList.Count(r => r.AdoptedExisting);
        var owned = launchList.Count(r => r.OwnedChildren > 0);
        var avg = launches > 0 ? launchList.Average(r => (double)Math.Max(0, r.DurationMs)) : 0;
        var max = launches > 0 ? launchList.Max(r => Math.Max(0, r.DurationMs)) : 0;
        var last = list.Max(r => r.TimestampUnixMs);
        var writebackOk = writebackList.Count(r => r.Ok);
        var exitOk = exitList.Count(r => r.Ok);
        var injectOk = injectList.Count(r => r.Ok);
        var stopExited = list.Count(r => string.Equals(r.Kind, "stop_exited", StringComparison.Ordinal));
        return new EmbedMetricsSummary(launches, ok, failed, adopted, owned, Math.Round(avg, 1), max, last, stops, stopKill, stopDetach, stopAdopted,
            writebackList.Count, writebackOk, writebackList.Count - writebackOk,
            writebackList.Sum(r => (long)Math.Max(0, r.FilesChanged)),
            writebackList.Sum(r => (long)Math.Max(0, r.ValuesChanged)),
            writebackList.Sum(r => Math.Max(0, r.BytesWritten)),
            exitList.Count, exitOk, exitList.Count - exitOk, stopExited,
            injectList.Count, injectOk, injectList.Count - injectOk,
            injectList.Sum(r => (long)Math.Max(0, r.Hits)),
            injectList.Sum(r => (long)Math.Max(0, r.Misses)));
    }

    public static EmbedMetricsDelta Diff(EmbedMetricsSummary before, EmbedMetricsSummary after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        return new EmbedMetricsDelta(
            after.Launches - before.Launches,
            after.Ok - before.Ok,
            after.Failed - before.Failed,
            Math.Round((after.SuccessRate - before.SuccessRate) * 100, 1),
            Math.Round(after.AvgDurationMs - before.AvgDurationMs, 1),
            after.MaxDurationMs - before.MaxDurationMs,
            after.Stops - before.Stops,
            after.StopKill - before.StopKill,
            after.StopDetach - before.StopDetach,
            after.StopAdopted - before.StopAdopted,
            after.StopExited - before.StopExited,
            after.Writebacks - before.Writebacks,
            after.WritebackOk - before.WritebackOk,
            after.WritebackFailed - before.WritebackFailed,
            after.WritebackFiles - before.WritebackFiles,
            after.WritebackValues - before.WritebackValues,
            after.WritebackBytes - before.WritebackBytes,
            after.Exits - before.Exits,
            after.ExitOk - before.ExitOk,
            after.ExitNonZero - before.ExitNonZero,
            after.Injections - before.Injections,
            after.InjectOk - before.InjectOk,
            after.InjectFailed - before.InjectFailed,
            after.InjectHits - before.InjectHits,
            after.InjectMisses - before.InjectMisses);
    }

    public static bool IsLaunch(EmbedLaunchMetric record) =>
        string.IsNullOrEmpty(record.Kind) || string.Equals(record.Kind, "launch", StringComparison.Ordinal);

    public static bool IsWriteback(EmbedLaunchMetric record) =>
        string.Equals(record.Kind, "writeback", StringComparison.Ordinal);

    public static bool IsExit(EmbedLaunchMetric record) =>
        string.Equals(record.Kind, "exit", StringComparison.Ordinal);

    public static bool IsInject(EmbedLaunchMetric record) =>
        string.Equals(record.Kind, "inject", StringComparison.Ordinal);

    public static bool IsStop(EmbedLaunchMetric record) => !IsLaunch(record) && !IsWriteback(record) && !IsExit(record) && !IsInject(record);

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
