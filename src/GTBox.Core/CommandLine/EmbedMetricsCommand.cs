using System.Text.Json;
using GTBox.Core.Runtime;

namespace GTBox.Core.CommandLine;

/// <summary>G4.3 CLI：读取/汇总嵌入启动指标（embed-metrics.jsonl），支持 --file/--last/--json。</summary>
public static class EmbedMetricsCommand
{
    public static int Run(string[] args)
    {
        string? explicitFile = null;
        var last = 20;
        var json = false;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--json") { json = true; continue; }
            if (args[i] == "--file" && i + 1 < args.Length) { explicitFile = args[++i]; continue; }
            if (args[i] == "--last" && i + 1 < args.Length && int.TryParse(args[++i], out var n))
            {
                last = Math.Clamp(n, 1, 200);
                continue;
            }
        }
        var path = string.IsNullOrWhiteSpace(explicitFile) ? EmbedMetrics.DefaultPath : explicitFile!;
        if (explicitFile is not null && !File.Exists(path))
        {
            Console.WriteLine("找不到指标文件：" + path);
            return 1;
        }
        var rows = EmbedMetrics.ReadAll(path);
        var summary = EmbedMetrics.Summarize(rows);
        var recent = rows.Skip(Math.Max(0, rows.Count - last)).ToList();
        if (json)
        {
            var payload = new
            {
                path,
                summary,
                successRate = summary.SuccessRate,
                recent,
            };
            Console.WriteLine(JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }
        if (rows.Count == 0)
        {
            Console.WriteLine($"暂无嵌入启动指标：{path}");
            return 0;
        }
        Console.WriteLine($"嵌入启动指标：{path}");
        Console.WriteLine($"  启动 {summary.Launches} 次：成功 {summary.Ok}，失败 {summary.Failed}，成功率 {summary.SuccessRate * 100:0.0}%；adopted {summary.Adopted}；OwnedJob 启动 {summary.OwnedLaunches}；平均 {summary.AvgDurationMs:0.0} ms / 最大 {summary.MaxDurationMs} ms");
        if (summary.Stops > 0)
            Console.WriteLine($"  停止 {summary.Stops} 次：kill {summary.StopKill}，detach {summary.StopDetach}，adopted {summary.StopAdopted}" +
                              (summary.StopExited > 0 ? $"，已退出清理 {summary.StopExited}" : ""));
        if (summary.Writebacks > 0)
            Console.WriteLine($"  回写 {summary.Writebacks} 次：成功 {summary.WritebackOk}，失败 {summary.WritebackFailed}；文件 {summary.WritebackFiles} 个，文本 {summary.WritebackValues} 处，变更文件大小合计 {summary.WritebackBytes} 字节");
        if (summary.Exits > 0)
            Console.WriteLine($"  游戏自行退出 {summary.Exits} 次：退出码0 {summary.ExitOk}，非零/未知 {summary.ExitNonZero}（退出码线索，不等同崩溃确认）");
        if (summary.Injections > 0)
            Console.WriteLine($"  运行时注入 {summary.Injections} 次：成功 {summary.InjectOk}，失败 {summary.InjectFailed}；命中 {summary.InjectHits}，漏译 {summary.InjectMisses}（WebView2 动态覆盖；不含 Godot/Ren'Py 覆盖）");
        Console.WriteLine($"  最近 {recent.Count} 条：");
        foreach (var r in recent)
        {
            var ts = DateTimeOffset.FromUnixTimeMilliseconds(r.TimestampUnixMs).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
            var status = EmbedMetrics.IsLaunch(r) ? (r.Ok ? "ok" : "FAIL")
                : EmbedMetrics.IsWriteback(r) ? (r.Ok ? "writeback" : "WRITE-FAIL")
                : EmbedMetrics.IsExit(r) ? (r.Ok ? "exit" : "EXIT-NONZERO")
                : EmbedMetrics.IsInject(r) ? (r.Ok ? "inject" : "INJECT-FAIL")
                : "stop";
            var extra = EmbedMetrics.IsWriteback(r)
                ? $" files={r.FilesChanged} values={r.ValuesChanged} bytes={r.BytesWritten}"
                : EmbedMetrics.IsExit(r) ? $" exit_code={r.ExitCode}"
                : EmbedMetrics.IsInject(r) ? $" hits={r.Hits} misses={r.Misses}"
                : "";
            Console.WriteLine($"  [{status}] {ts} kind={r.Kind} game={r.GameId} engine={r.EngineId} dur={r.DurationMs}ms adopted={r.AdoptedExisting} owned={r.OwnedChildren}{extra} note={r.Note}");
        }
        return 0;
    }
}
