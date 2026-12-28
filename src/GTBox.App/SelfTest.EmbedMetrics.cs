using System.IO;
using System.Text;
using GTBox.Core.Runtime;

namespace GTBox.App;

/// <summary>G4.3 指标自测：启动/停止/回写 JSONL 追加、读取、坏行忽略、汇总与写盘字节测量。</summary>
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
            var r6 = EmbedMetrics.TryRecordWriteback(true, "g1", "mz", 150, 2, 10, 4096, "apply-cli", file);
            var r7 = EmbedMetrics.TryRecordWriteback(false, "g2", "renpy", 50, 0, 0, 0, "apply-ui: boom\nline", file);
            var r8 = EmbedMetrics.TryRecordGameExit("g1", "godot", 0, "runtime", file);
            var r9 = EmbedMetrics.TryRecordGameExit("g2", "renpy", -1, "startup", file);
            var r10 = EmbedMetrics.TryRecordStopExited("g3", "renpy", 3100, 0, "cleanup", file);
            var r11 = EmbedMetrics.TryRecordInject(true, "g1", "mz", 500, 10, 2, "webview", file);
            var r12 = EmbedMetrics.TryRecordInject(false, "g2", "mv", 600, 0, 0, "timeout", file);
            File.AppendAllText(file, "{bad json}\n", new UTF8Encoding(false));
            var rows = EmbedMetrics.ReadAll(file);
            var s = EmbedMetrics.Summarize(rows);
            var ok = r1 && r2 && r3 && r4 && r5 && r6 && r7 && r8 && r9 && r10 && r11 && r12 && rows.Count == 12 &&
                     s.Launches == 3 && s.Ok == 2 && s.Failed == 1 &&
                     s.Adopted == 1 && s.OwnedLaunches == 1 && s.AvgDurationMs > 700 && s.MaxDurationMs == 1234 &&
                     s.Stops == 3 && s.StopKill == 1 && s.StopDetach == 1 && s.StopAdopted == 0 && s.StopExited == 1 &&
                     s.Writebacks == 2 && s.WritebackOk == 1 && s.WritebackFailed == 1 &&
                     s.WritebackFiles == 2 && s.WritebackValues == 10 && s.WritebackBytes == 4096 &&
                     s.Injections == 2 && s.InjectOk == 1 && s.InjectFailed == 1 && s.InjectHits == 10 && s.InjectMisses == 2 &&
                     !rows[1].Note.Contains('\n') && rows[1].Note.Contains("fail line") &&
                     !rows[6].Note.Contains('\n') && rows[6].Note.Contains("apply-ui: boom line") &&
                     rows[5].FilesChanged == 2 && rows[5].ValuesChanged == 10 && rows[5].BytesWritten == 4096;
            Check("G4.3 指标：启动/停止/回写/退出追加、忽略坏行、汇总成功失败adopted/owned/停kill/detach/回写files/values/bytes/note净化", ok,
                $"rows={rows.Count} avg={s.AvgDurationMs} max={s.MaxDurationMs} stops={s.Stops} kill={s.StopKill} detach={s.StopDetach} wb={s.Writebacks} wbOk={s.WritebackOk} wbFail={s.WritebackFailed} bytes={s.WritebackBytes} note={rows[6].Note}");
            var exitMetricOk = s.Exits == 2 && s.ExitOk == 1 && s.ExitNonZero == 1 && s.Stops == 3 && s.StopExited == 1 && s.Writebacks == 2 &&
                               EmbedMetrics.IsExit(rows[7]) && rows[7].ExitCode == 0 && rows[7].Ok &&
                               EmbedMetrics.IsExit(rows[8]) && rows[8].ExitCode == -1 && !rows[8].Ok &&
                               rows[8].Note.Contains("startup") && rows[8].Note.Contains("exit=-1") &&
                               rows[9].Kind == "stop_exited" && rows[9].Ok;
            Check("G4.3 退出指标：游戏自行退出(exit_code=0/-1)与停止/回写分开计数；已退出清理记stop_exited不误记kill",
                exitMetricOk, $"exits={s.Exits} exitOk={s.ExitOk} nonZero={s.ExitNonZero} stops={s.Stops} stopExited={s.StopExited} kill={s.StopKill}");
            var injectMetricOk = s.Injections == 2 && s.InjectOk == 1 && s.InjectFailed == 1 && s.InjectHits == 10 && s.InjectMisses == 2 &&
                                 s.Stops == 3 && s.Writebacks == 2 && s.Exits == 2 &&
                                 EmbedMetrics.IsInject(rows[10]) && rows[10].Ok && rows[10].Hits == 10 && rows[10].Misses == 2 &&
                                 EmbedMetrics.IsInject(rows[11]) && !rows[11].Ok && rows[11].Note.Contains("timeout");
            Check("G4.3 动态注入指标：WebView2 inject 成功/失败与 hits/misses 汇总，不混入停止/回写/退出",
                injectMetricOk, $"injects={s.Injections} ok={s.InjectOk} fail={s.InjectFailed} hits={s.InjectHits} misses={s.InjectMisses}");

            var missingPath = Path.Combine(dir, "none.jsonl");
            var missing = EmbedMetrics.ReadAll(missingPath);
            var empty = EmbedMetrics.Summarize(missing);
            var badAppend = !EmbedMetrics.TryRecordLaunch(true, "g", "e", 1, false, 0, "x", dir);
            var badWritebackAppend = !EmbedMetrics.TryRecordWriteback(true, "g", "e", 1, 1, 1, 1, "x", dir);
            Check("G4.3 指标：缺失文件返回空汇总/追加到目录失败返回false不抛",
                missing.Count == 0 && empty.Launches == 0 && empty.SuccessRate == 0 && empty.Writebacks == 0 && badAppend && badWritebackAppend,
                "empty+append-fail");

            var bytesDir = Path.Combine(dir, "bytes");
            Directory.CreateDirectory(bytesDir);
            File.WriteAllText(Path.Combine(bytesDir, "a.json"), "12345", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(bytesDir, "b.txt"), "1234567", new UTF8Encoding(false));
            var measured = EmbedMetrics.SumChangedFileBytes(bytesDir, new[] { "a.json", "b.txt", "missing.txt", "" });
            var measuredNull = EmbedMetrics.SumChangedFileBytes(null, new[] { "a.json" });
            var measuredMissingRoot = EmbedMetrics.SumChangedFileBytes(Path.Combine(dir, "no-root"), new[] { "a.json" });
            Check("G4.3 写盘量：仅统计存在文件字节/缺失路径与空根返回0",
                measured == 12 && measuredNull == 0 && measuredMissingRoot == 0,
                $"bytes={measured} null={measuredNull} missingRoot={measuredMissingRoot}");

            var deltaBefore = EmbedMetrics.Summarize(new[]
            {
                new EmbedLaunchMetric { Kind = "launch", Ok = true, DurationMs = 1000 },
                new EmbedLaunchMetric { Kind = "writeback", Ok = true, FilesChanged = 1, ValuesChanged = 2, BytesWritten = 100 },
                new EmbedLaunchMetric { Kind = "inject", Ok = true, Hits = 5, Misses = 1 },
            });
            var deltaAfter = EmbedMetrics.Summarize(new[]
            {
                new EmbedLaunchMetric { Kind = "launch", Ok = false, DurationMs = 3000 },
                new EmbedLaunchMetric { Kind = "writeback", Ok = false, FilesChanged = 0, ValuesChanged = 0, BytesWritten = 0 },
                new EmbedLaunchMetric { Kind = "exit", Ok = false, ExitCode = -1 },
                new EmbedLaunchMetric { Kind = "inject", Ok = false, Hits = 0, Misses = 0 },
            });
            var d = EmbedMetrics.Diff(deltaBefore, deltaAfter);
            var deltaOk = d.Launches == 0 && d.Ok == -1 && d.Failed == 1 && Math.Abs(d.SuccessRatePp - (-100)) < 0.001 &&
                          d.AvgDurationMs == 2000 && d.MaxDurationMs == 2000 &&
                          d.Stops == 0 && d.Writebacks == 0 && d.WritebackOk == -1 && d.WritebackFailed == 1 &&
                          d.WritebackBytes == -100 && d.Exits == 1 && d.ExitOk == 0 && d.ExitNonZero == 1 &&
                          d.Injections == 0 && d.InjectOk == -1 && d.InjectFailed == 1 && d.InjectHits == -5 && d.InjectMisses == -1;
            Check("G4.3 指标对比：Diff 计算启动/成功率/耗时/回写字节/异常退出/动态注入增量", deltaOk,
                $"launch={d.Launches} ok={d.Ok} fail={d.Failed} srPp={d.SuccessRatePp} avg={d.AvgDurationMs} wbBytes={d.WritebackBytes} exits={d.Exits} nonZero={d.ExitNonZero} injectOk={d.InjectOk} hits={d.InjectHits}");
        }
        catch (Exception ex) { Check("G4.3 指标自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}
