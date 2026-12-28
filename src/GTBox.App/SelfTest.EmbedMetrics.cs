using System.IO;
using System.Text;
using GTBox.Core.Runtime;

namespace GTBox.App;

/// <summary>G4.3 嵌入启动指标自测：临时目录 JSONL 追加/读取/坏行忽略/汇总/失败不抛。</summary>
public static partial class SelfTest
{
    private static void TestEmbedMetrics()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gtbox-embed-metrics-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "metrics.jsonl");
            var r1 = EmbedMetrics.TryRecordLaunch(true, "g1", "godot", 1234, false, 1, "ok", file);
            var r2 = EmbedMetrics.TryRecordLaunch(false, "g2", "unity", 500, false, 0, "fail\nline", file);
            var r3 = EmbedMetrics.TryRecordLaunch(true, "g3", "renpy", 700, true, 0, "adopted", file);
            var r4 = EmbedMetrics.TryRecordStop(false, true, "g1", "godot", 2000, 1, "kill", file);
            var r5 = EmbedMetrics.TryRecordStop(false, false, "g3", "renpy", 3000, 0, "detach", file);
            File.AppendAllText(file, "{bad json}\n", new UTF8Encoding(false));
            var rows = EmbedMetrics.ReadAll(file);
            var s = EmbedMetrics.Summarize(rows);
            var ok = r1 && r2 && r3 && r4 && r5 && rows.Count == 5 && s.Launches == 3 && s.Ok == 2 && s.Failed == 1 &&
                     s.Adopted == 1 && s.OwnedLaunches == 1 && s.AvgDurationMs > 700 && s.MaxDurationMs == 1234 &&
                     s.Stops == 2 && s.StopKill == 1 && s.StopDetach == 1 && s.StopAdopted == 0 &&
                     !rows[1].Note.Contains('\n') && rows[1].Note.Contains("fail line");
            Check("G4.3 嵌入指标：启动/停止追加、忽略坏行、汇总成功失败adopted/owned/停kill/detach/耗时/note净化", ok,
                $"rows={rows.Count} avg={s.AvgDurationMs} max={s.MaxDurationMs} stops={s.Stops} kill={s.StopKill} detach={s.StopDetach} note={rows[1].Note}");
            var missingPath = Path.Combine(dir, "none.jsonl");
            var missing = EmbedMetrics.ReadAll(missingPath);
            var empty = EmbedMetrics.Summarize(missing);
            var badAppend = !EmbedMetrics.TryRecordLaunch(true, "g", "e", 1, false, 0, "x", dir);
            Check("G4.3 嵌入指标：缺失文件返回空汇总/追加到目录失败返回false不抛",
                missing.Count == 0 && empty.Launches == 0 && empty.SuccessRate == 0 && badAppend, "empty+append-fail");
        }
        catch (Exception ex) { Check("G4.3 嵌入指标自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}
