using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GTBox.Core.Injection;

/// <summary>G1 桥审计记录：仅操作名/结果码/序号/payload 长度与时间；不保存 payload 文本、译文、命令参数或密钥。</summary>
public sealed record BridgeAuditRecord
{
    [JsonPropertyName("ts")] public long TimestampUnixMs { get; init; }
    [JsonPropertyName("op")] public string Operation { get; init; } = "";
    [JsonPropertyName("ok")] public bool Ok { get; init; }
    [JsonPropertyName("code")] public string Code { get; init; } = "";
    [JsonPropertyName("seq")] public long Sequence { get; init; }
    [JsonPropertyName("payload_chars")] public int PayloadChars { get; init; }
}

/// <summary>桥审计汇总（只统计 op/ok/code/seq/payload_chars，不含任何 payload 内容）。</summary>
public sealed record BridgeAuditSummary(
    int Records,
    int Ok,
    int Failed,
    int Forbidden,
    int Malformed,
    long PayloadChars,
    int MaxPayloadChars,
    long FirstTimestampUnixMs,
    long LastTimestampUnixMs,
    IReadOnlyDictionary<string, int> ByOperation,
    IReadOnlyDictionary<string, int> ByCode);

/// <summary>G1 桥审计 JSONL 追加：best-effort，失败返回 false 不抛；不做轮转；由调用方/测试提供路径。</summary>
public static class BridgeAuditLog
{
    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static bool TryAppend(string? path, BridgeAuditRecord record)
    {
        if (string.IsNullOrWhiteSpace(path) || record is null) return false;
        try
        {
            var safe = record with
            {
                Operation = SafeToken(record.Operation),
                Code = SafeToken(record.Code),
                PayloadChars = Math.Max(0, record.PayloadChars),
                Sequence = Math.Max(0, record.Sequence),
            };
            var line = JsonSerializer.Serialize(safe, JsonOptions) + "\n";
            lock (Gate)
            {
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.AppendAllText(path, line, new UTF8Encoding(false));
            }
            return true;
        }
        catch { return false; }
    }

    public static IReadOnlyList<BridgeAuditRecord> ReadAll(string? path)
    {
        var rows = new List<BridgeAuditRecord>();
        if (string.IsNullOrWhiteSpace(path)) return rows;
        try
        {
            if (!File.Exists(path)) return rows;
            foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                try
                {
                    var record = JsonSerializer.Deserialize<BridgeAuditRecord>(line, JsonOptions);
                    if (record is not null) rows.Add(record);
                }
                catch { }
                if (rows.Count >= 20000) break;
            }
        }
        catch { }
        return rows;
    }

    public static BridgeAuditSummary Summarize(IReadOnlyList<BridgeAuditRecord>? rows)
    {
        var byOperation = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var byCode = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var ok = 0;
        var forbidden = 0;
        var malformed = 0;
        long payloadChars = 0;
        var maxPayload = 0;
        long first = 0;
        long last = 0;
        var count = 0;
        if (rows is not null)
        {
            foreach (var r in rows)
            {
                if (r is null) continue;
                count++;
                if (r.Ok) ok++;
                if (r.Code == BridgeErrorCodes.Forbidden) forbidden++;
                if (r.Code == BridgeErrorCodes.MalformedPayload) malformed++;
                payloadChars += Math.Max(0, r.PayloadChars);
                if (r.PayloadChars > maxPayload) maxPayload = r.PayloadChars;
                if (first == 0 || r.TimestampUnixMs < first) first = r.TimestampUnixMs;
                if (r.TimestampUnixMs > last) last = r.TimestampUnixMs;
                var op = string.IsNullOrEmpty(r.Operation) ? "?" : r.Operation;
                var code = string.IsNullOrEmpty(r.Code) ? "?" : r.Code;
                byOperation[op] = byOperation.TryGetValue(op, out var oc) ? oc + 1 : 1;
                byCode[code] = byCode.TryGetValue(code, out var cc) ? cc + 1 : 1;
            }
        }
        return new BridgeAuditSummary(count, ok, count - ok, forbidden, malformed, payloadChars, maxPayload,
            first, last, byOperation, byCode);
    }

    private static string SafeToken(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "?";
        var sb = new StringBuilder(Math.Min(value.Length, 64));
        foreach (var c in value)
        {
            if (char.IsLetterOrDigit(c) || c == '_' || c == '.' || c == '-') sb.Append(c);
            else sb.Append('?');
            if (sb.Length >= 64) break;
        }
        return sb.Length == 0 ? "?" : sb.ToString();
    }
}
