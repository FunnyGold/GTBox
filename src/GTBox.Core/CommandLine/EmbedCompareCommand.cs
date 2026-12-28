using System.Globalization;
using System.Text.Json;
using GTBox.Core.Runtime;

namespace GTBox.Core.CommandLine;

/// <summary>G4.3 CLI：对比两份 embed-metrics.jsonl（before/after），输出启动/成功率/耗时/停止/回写/退出增量；文本或 JSON。</summary>
public static class EmbedCompareCommand
{
    public static int Run(string[] args)
    {
        string? beforePath = null;
        string? afterPath = null;
        var json = false;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--json") { json = true; continue; }
            if (args[i] == "--before" && i + 1 < args.Length) { beforePath = args[++i]; continue; }
            if (args[i] == "--after" && i + 1 < args.Length) { afterPath = args[++i]; continue; }
            if (args[i] == "--help" || args[i] == "-h")
            {
                PrintUsage();
                return 0;
            }
        }
        if (string.IsNullOrWhiteSpace(beforePath) || string.IsNullOrWhiteSpace(afterPath))
        {
            PrintUsage();
            return 2;
        }
        if (!File.Exists(beforePath) || !File.Exists(afterPath))
        {
            var missing = !File.Exists(beforePath) ? beforePath : afterPath!;
            if (json)
                Console.WriteLine(JsonSerializer.Serialize(new { error = "file_missing", file = missing }, new JsonSerializerOptions { WriteIndented = true }));
            else
                Console.WriteLine("找不到指标文件：" + missing);
            return 1;
        }
        var beforeRows = EmbedMetrics.ReadAll(beforePath);
        var afterRows = EmbedMetrics.ReadAll(afterPath);
        var before = EmbedMetrics.Summarize(beforeRows);
        var after = EmbedMetrics.Summarize(afterRows);
        var delta = EmbedMetrics.Diff(before, after);
        if (json)
        {
            var payload = new
            {
                before = new { path = beforePath, summary = before },
                after = new { path = afterPath, summary = after },
                delta,
            };
            Console.WriteLine(JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }
        Console.WriteLine("指标对比（after - before）：");
        Console.WriteLine("  before：" + beforePath);
        Console.WriteLine("  after ：" + afterPath);
        Console.WriteLine($"  启动次数：{before.Launches} → {after.Launches}（{S(delta.Launches)}）");
        Console.WriteLine($"  成功/失败：{before.Ok}/{before.Failed} → {after.Ok}/{after.Failed}（成功 {S(delta.Ok)}，失败 {S(delta.Failed)}）");
        Console.WriteLine($"  成功率：{before.SuccessRate * 100:0.0}% → {after.SuccessRate * 100:0.0}%（{S(delta.SuccessRatePp)}pp）");
        Console.WriteLine($"  平均/最大耗时：{before.AvgDurationMs:0.0}/{before.MaxDurationMs} ms → {after.AvgDurationMs:0.0}/{after.MaxDurationMs} ms（平均 {S(delta.AvgDurationMs)} ms，最大 {S(delta.MaxDurationMs)} ms）");
        Console.WriteLine($"  停止：{before.Stops} → {after.Stops}（kill {before.StopKill}→{after.StopKill} [{S(delta.StopKill)}]，detach {before.StopDetach}→{after.StopDetach} [{S(delta.StopDetach)}]，adopted {before.StopAdopted}→{after.StopAdopted} [{S(delta.StopAdopted)}]，已退出清理 {before.StopExited}→{after.StopExited} [{S(delta.StopExited)}]）");
        Console.WriteLine($"  回写：{before.Writebacks} → {after.Writebacks}（成功 {before.WritebackOk}→{after.WritebackOk} [{S(delta.WritebackOk)}]，失败 {before.WritebackFailed}→{after.WritebackFailed} [{S(delta.WritebackFailed)}]；文件 {S(delta.WritebackFiles)}，文本 {S(delta.WritebackValues)}，字节 {S(delta.WritebackBytes)}）");
        Console.WriteLine($"  游戏自行退出：{before.Exits} → {after.Exits}（退出码0 {before.ExitOk}→{after.ExitOk} [{S(delta.ExitOk)}]，非零/未知 {before.ExitNonZero}→{after.ExitNonZero} [{S(delta.ExitNonZero)}]；非零仅异常线索，不等同崩溃确认）");
        Console.WriteLine($"  运行时注入：{before.Injections} → {after.Injections}（成功 {before.InjectOk}→{after.InjectOk} [{S(delta.InjectOk)}]，失败 {before.InjectFailed}→{after.InjectFailed} [{S(delta.InjectFailed)}]；命中 {S(delta.InjectHits)}，漏译 {S(delta.InjectMisses)}）");
        return 0;
    }

    private static void PrintUsage() => Console.WriteLine("用法：embed-compare --before <指标A.jsonl> --after <指标B.jsonl> [--json]");

    private static string S(int value) => (value >= 0 ? "+" : "") + value.ToString(CultureInfo.InvariantCulture);
    private static string S(long value) => (value >= 0 ? "+" : "") + value.ToString(CultureInfo.InvariantCulture);
    private static string S(double value) => (value >= 0 ? "+" : "") + value.ToString("0.#", CultureInfo.InvariantCulture);
}
