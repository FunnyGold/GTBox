using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GTBox.Core;

/// <summary>
/// T2 Stage 1 宿主侧统一审计（bridge-audit.jsonl）：记录 RGSS 会话 attach / 悬浮层按钮 action / 软禁用 / 看门狗中止。
/// 仅审计宿主动作与结果码，不记录会话密钥、HMAC、脚本正文或游戏原文；写失败不影响注入/按钮路径。
/// 数据面仍为远程线程 HMAC 会话（transport=remote-thread-hmac-sha256），不代表已接入 G1 命名管道。
/// </summary>
public static class RgssAudit
{
    public const string FileName = "bridge-audit.jsonl";
    public const long RotateBytes = 4 * 1024 * 1024;
    public const string Family = "rgss";
    public const string Transport = "remote-thread-hmac-sha256";
    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = false };

    public static string FilePath => Path.Combine(AppPaths.LogsDir, FileName);

    public static string BuildLine(string kind, string sessionId, string initiator, string? action = null,
        int? evalRc = null, string result = "ok", string? probeVersion = null, int? pid = null,
        string? stateDigest = null, string? note = null)
    {
        var row = new Dictionary<string, object?>
        {
            ["tsUtc"] = DateTime.UtcNow.ToString("o"),
            ["schema"] = 1,
            ["family"] = Family,
            ["transport"] = Transport,
            ["sessionId"] = sessionId ?? "",
            ["kind"] = kind,
            ["initiator"] = initiator,
            ["result"] = result
        };
        if (!string.IsNullOrEmpty(action)) row["action"] = action;
        if (evalRc.HasValue) row["evalRc"] = evalRc.Value;
        if (!string.IsNullOrEmpty(probeVersion)) row["probeVersion"] = probeVersion;
        if (pid.HasValue) row["pid"] = pid.Value;
        if (!string.IsNullOrEmpty(stateDigest)) row["stateDigest"] = stateDigest;
        if (!string.IsNullOrEmpty(note)) row["note"] = note;
        return JsonSerializer.Serialize(row, JsonOpts);
    }

    public static void Write(string kind, string sessionId, string initiator, string? action = null,
        int? evalRc = null, string result = "ok", string? probeVersion = null, int? pid = null,
        string? stateDigest = null, string? note = null)
        => WriteTo(AppPaths.LogsDir, kind, sessionId, initiator, action, evalRc, result, probeVersion, pid, stateDigest, note);

    /// <summary>
    /// 写入指定日志目录（自测用隔离目录；生产路径由 <see cref="Write"/> 固定为 AppPaths.LogsDir）。
    /// 轮转阈值 4MB（旧文件改名 .1）；任何 I/O/序列化异常均吞掉，保证不影响注入/按钮/关闭主流程。
    /// </summary>
    public static void WriteTo(string logsDir, string kind, string sessionId, string initiator, string? action = null,
        int? evalRc = null, string result = "ok", string? probeVersion = null, int? pid = null,
        string? stateDigest = null, string? note = null)
    {
        try
        {
            var line = BuildLine(kind, sessionId, initiator, action, evalRc, result, probeVersion, pid, stateDigest, note);
            lock (Gate)
            {
                Directory.CreateDirectory(logsDir);
                var filePath = Path.Combine(logsDir, FileName);
                try
                {
                    var fi = new FileInfo(filePath);
                    if (fi.Exists && fi.Length >= RotateBytes)
                    {
                        var old = filePath + ".1";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(filePath, old);
                    }
                }
                catch { }
                File.AppendAllText(filePath, line + "\n", new UTF8Encoding(false));
            }
        }
        catch
        {
            // 审计写失败不得影响注入/按钮/关闭路径。
        }
    }

    public static string Digest(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }
}
