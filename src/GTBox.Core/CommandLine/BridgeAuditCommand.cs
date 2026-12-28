using System.Text.Json;
using GTBox.Core.Injection;

namespace GTBox.Core.CommandLine;

/// <summary>G1 CLI：汇总桥审计 JSONL（按 op/code 计数、成功失败、payload 字符统计；不读取/输出 payload 内容）。</summary>
public static class BridgeAuditCommand
{
    public static int Run(string[] args)
    {
        string? file = null;
        var last = 20;
        var json = false;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--json") { json = true; continue; }
            if (args[i] == "--file" && i + 1 < args.Length) { file = args[++i]; continue; }
            if (args[i] == "--last" && i + 1 < args.Length && int.TryParse(args[++i], out var n))
            {
                last = Math.Clamp(n, 1, 200);
                continue;
            }
            if (args[i] == "--help" || args[i] == "-h")
            {
                Console.WriteLine("用法：bridge-audit --file <审计.jsonl> [--last N] [--json]");
                return 0;
            }
        }
        if (string.IsNullOrWhiteSpace(file))
        {
            Console.WriteLine("用法：bridge-audit --file <审计.jsonl> [--last N] [--json]");
            return 2;
        }
        if (!File.Exists(file))
        {
            if (json) Console.WriteLine(JsonSerializer.Serialize(new { path = file, error = "file_missing" }, new JsonSerializerOptions { WriteIndented = true }));
            else Console.WriteLine("找不到审计文件：" + file);
            return 1;
        }
        var rows = BridgeAuditLog.ReadAll(file);
        var summary = BridgeAuditLog.Summarize(rows);
        var recent = rows.Skip(Math.Max(0, rows.Count - last)).ToList();
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { path = file, summary, recent }, new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }
        Console.WriteLine("桥审计：" + file);
        Console.WriteLine($"  记录 {summary.Records} 条：成功 {summary.Ok}，失败 {summary.Failed}（forbidden {summary.Forbidden}，malformed_payload {summary.Malformed}）；payload 总字符 {summary.PayloadChars}，最大 {summary.MaxPayloadChars}");
        if (summary.Records > 0)
        {
            Console.WriteLine("  按操作：" + string.Join("，", summary.ByOperation.Select(p => p.Key + "=" + p.Value)));
            Console.WriteLine("  按结果：" + string.Join("，", summary.ByCode.Select(p => p.Key + "=" + p.Value)));
        }
        Console.WriteLine($"  最近 {recent.Count} 条：");
        foreach (var r in recent)
        {
            var ts = r.TimestampUnixMs > 0
                ? DateTimeOffset.FromUnixTimeMilliseconds(r.TimestampUnixMs).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")
                : "-";
            Console.WriteLine($"  [{(r.Ok ? "ok" : "FAIL")}] {ts} op={r.Operation} code={r.Code} seq={r.Sequence} payload_chars={r.PayloadChars}");
        }
        return 0;
    }
}
