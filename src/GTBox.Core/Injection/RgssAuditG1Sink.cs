namespace GTBox.Core.Injection;

/// <summary>
/// M4-2（D16）：把 G1 通道的 <see cref="RgssG1AuditEvent"/> 适配写入产品 bridge-audit.jsonl。
/// 只记 sid/seq/action/code/ok/stateDigest/note 与 transport=g1-named-pipe；不写 key/HMAC/nonce/payload/状态原文/地图名。
/// </summary>
public sealed class RgssAuditG1Sink : IRgssG1AuditSink
{
    private readonly string _logsDir;
    private readonly Func<string>? _probeVersion;
    private readonly Func<int?>? _pid;

    public RgssAuditG1Sink(string logsDir, Func<string>? probeVersion = null, Func<int?>? pid = null)
    {
        if (string.IsNullOrWhiteSpace(logsDir)) throw new ArgumentException("logsDir 不能为空。", nameof(logsDir));
        _logsDir = logsDir;
        _probeVersion = probeVersion;
        _pid = pid;
    }

    /// <summary>通道事件 kind（g1_*）→ 产品审计 kind（D16：attach/ping/capabilities/action/state/stop/fail）。</summary>
    internal static string MapKind(string? kind) => kind switch
    {
        "g1_attach" => "attach",
        "g1_ping" => "ping",
        "g1_capabilities" => "capabilities",
        "g1_action" => "action",
        "g1_state" => "state",
        "g1_stop" => "stop",
        "g1_fail" => "fail",
        _ => string.IsNullOrEmpty(kind) ? "unknown" : kind,
    };

    public void Write(RgssG1AuditEvent record)
    {
        if (record is null) return;
        try
        {
            string probe = "";
            int? pid = null;
            try { probe = _probeVersion?.Invoke() ?? ""; } catch { }
            try { pid = _pid?.Invoke(); } catch { }
            RgssAudit.WriteTo(_logsDir, MapKind(record.Kind), record.SessionId,
                string.IsNullOrEmpty(record.Initiator) ? "g1-host" : record.Initiator,
                record.Action, record.EvalRc, record.Result, probe, pid, record.StateDigest, record.Note,
                RgssG1Audit.Transport, record.Seq, record.Code, record.Ok);
        }
        catch
        {
            // 审计失败不得影响会话/按钮/关闭路径。
        }
    }
}
