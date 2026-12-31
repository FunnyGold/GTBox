using System.Text.Json.Serialization;

namespace GTBox.Experimental.RgssG1M3;

/// <summary>M3.2 实验宿主审计：与 RgssAudit 字段口径对齐的最小 g1-named-pipe 记录（不写 key/HMAC/nonce/payload/状态原文/地图名）。</summary>
public static class RgssG1Audit
{
    public const string Family = "rgss";
    public const string Transport = "g1-named-pipe";
}

public sealed record RgssG1AuditEvent
{
    public string TimestampUtc { get; init; } = DateTime.UtcNow.ToString("o");
    public int Schema { get; init; } = 1;
    public string Family { get; init; } = RgssG1Audit.Family;
    public string Transport { get; init; } = RgssG1Audit.Transport;
    public string SessionId { get; init; } = "";
    public string Kind { get; init; } = "";
    public string Initiator { get; init; } = "g1-host";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Action { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public long? Seq { get; init; }
    public bool Ok { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Code { get; init; }
    public string Result { get; init; } = "ok";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? EvalRc { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? StateDigest { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Note { get; init; }
}

public interface IRgssG1AuditSink
{
    void Write(RgssG1AuditEvent record);
}

/// <summary>测试/隔离用内存审计 sink；正式接入时由产品 RgssAudit 写入 bridge-audit.jsonl。</summary>
public sealed class ListAuditSink : IRgssG1AuditSink
{
    private readonly object _gate = new();
    private readonly List<RgssG1AuditEvent> _events = new();

    public void Write(RgssG1AuditEvent record)
    {
        ArgumentNullException.ThrowIfNull(record);
        lock (_gate) _events.Add(record);
    }

    public RgssG1AuditEvent[] Snapshot()
    {
        lock (_gate) return _events.ToArray();
    }
}
