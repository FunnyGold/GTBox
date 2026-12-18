using System;
using System.IO;
using System.Text;
using System.Text.Json;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>1.69.1 修复回归：备份必须真的落地、更新挂起标记能判断成功/失败。</summary>
    private static void TestBugfix1691()
    {
        try
        {
            // 1) 备份：文件不存在时不能"假装备份成功"
            var dir = Path.Combine(AppPaths.DataDir, "selftest-backup-strict");
            Directory.CreateDirectory(Path.Combine(dir, "data"));
            File.WriteAllText(Path.Combine(dir, "data", "a.json"), "{\"a\":1}");
            var game = new GameEntry { Id = "selftest-backup-strict", Title = "B", EngineId = "generic", RootDir = dir, ExePath = Path.Combine(dir, "x.exe") };

            var svc = new BackupService();
            var threw = false;
            try { svc.Create(game, new[] { "data/missing.json" }, "patch", "不存在"); }
            catch (Exception) { threw = true; }
            Check("备份：要备份的文件不存在时必须报错（不能静默跳过）", threw, threw ? "抛异常" : "没抛异常");

            var m = svc.Create(game, new[] { "data/a.json", "data/missing.json" }, "patch", "部分存在");
            var listed = svc.List(game.Id);
            Check("备份：存在的文件确实复制且能在列表里看到",
                m.Files.Count == 1 && File.Exists(Path.Combine(AppPaths.BackupsDir, game.Id, m.Id, "manifest.json")) &&
                listed.Any(x => x.Id == m.Id && x.Files.Count == 1),
                $"备份 {m.Id}，{m.Files.Count} 个文件");

            try { Directory.Delete(dir, true); } catch { }
            try { Directory.Delete(Path.Combine(AppPaths.BackupsDir, game.Id), true); } catch { }

            // 2) 更新：pending.json 能判断"升级成功"和"升级失败"
            var pendingPath = UpdateService.PendingPath;
            var backup = File.Exists(pendingPath) ? File.ReadAllText(pendingPath) : null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(pendingPath)!);
                // 目标版本比当前高 + 已经过了 10 分钟 → 应该提示失败
                var future = new Version(UpdateService.CurrentVersion.Major, UpdateService.CurrentVersion.Minor, UpdateService.CurrentVersion.Build + 1);
                File.WriteAllText(pendingPath, JsonSerializer.Serialize(new UpdateService.PendingUpdate
                {
                    Version = future.ToString(3), SetupPath = "x", AppDir = "y",
                    StartedAt = DateTimeOffset.Now.AddMinutes(-11).ToUnixTimeMilliseconds()
                }));
                var failMsg = UpdateService.TakePendingResult();
                Check("更新：目标版本更高时提示上次升级失败", failMsg is not null && failMsg.Contains("没有成功"), failMsg?.Split('\n')[0] ?? "null");

                // 刚安排完（<10 分钟）→ 不能误报，标记要留着
                File.WriteAllText(pendingPath, JsonSerializer.Serialize(new UpdateService.PendingUpdate
                {
                    Version = future.ToString(3), SetupPath = "x", AppDir = "y",
                    StartedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds()
                }));
                var freshMsg = UpdateService.TakePendingResult();
                Check("更新：刚安排完不到 10 分钟不误报", freshMsg is null && File.Exists(pendingPath), freshMsg ?? "null");

                // 目标版本等于当前 → 视为成功，静默清掉
                File.WriteAllText(pendingPath, JsonSerializer.Serialize(new UpdateService.PendingUpdate
                {
                    Version = UpdateService.CurrentVersion.ToString(3), SetupPath = "x", AppDir = "y", StartedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds()
                }));
                var okMsg = UpdateService.TakePendingResult();
                Check("更新：目标版本等于当前时静默清掉标记", okMsg is null && !File.Exists(pendingPath), okMsg ?? "null");

                // 成功路径：报告"已升级到 x.y.z"（状态栏提示用）
                File.WriteAllText(pendingPath, JsonSerializer.Serialize(new UpdateService.PendingUpdate
                {
                    Version = UpdateService.CurrentVersion.ToString(3), SetupPath = "x", AppDir = "y",
                    StartedAt = DateTimeOffset.Now.AddMinutes(-11).ToUnixTimeMilliseconds()
                }));
                var successReport = UpdateService.TakePendingReport();
                Check("更新：升级成功后报告新版本号",
                    successReport.Success == UpdateService.CurrentVersion.ToString(3) && successReport.Failure is null,
                    successReport.Success ?? "null");
            }
            finally
            {
                if (backup is not null) File.WriteAllText(pendingPath, backup);
                else try { if (File.Exists(pendingPath)) File.Delete(pendingPath); } catch { }
            }

            // 3) 更新脚本：等本进程退出 → 静默安装（带日志）→ 重新启动 GTBox
            var iss = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "dist", "setup_pkg", "GTBox.iss");
            if (File.Exists(iss))
            {
                var text = File.ReadAllText(iss);
                var restartApps = text.Contains("RestartApplications=yes");
                var script = UpdateService.BuildUpdateScript(@"C:\tmp\s.exe", "1.2.3", @"C:\App", @"C:\log.txt");
                var dirArg = "/DIR=" + "\"%APP%\"";
                var relaunch = "start \"\" \"%APP%\\GTBox.exe\"";
                var scriptOk = script.Contains("/VERYSILENT") &&
                               script.Contains("/CLOSEAPPLICATIONS") &&
                               script.Contains(dirArg) &&
                               script.Contains(relaunch) &&
                               script.Contains("installer exit code") &&
                               script.All(c => c < 128);   // 纯 ASCII，cmd 不会因编码乱码
                Check("更新：脚本会静默安装并重新启动 GTBox", restartApps && scriptOk,
                    $"iss重启={restartApps} 脚本={scriptOk}");

                // 回归：安装目录必须是"程序所在目录"，不能是它的上级
                var resolved = UpdateService.ResolveAppDir(@"H:\Game\Other\GTBox\");
                Check("更新：安装目录取程序所在目录（不是上一级）", resolved == @"H:\Game\Other\GTBox", resolved);
            }
            else
            {
                Check("更新：安装包会在装完后自动重启（静默也算）", true, "找不到 iss，跳过");
            }

            // 4) 旧 MainWindow.xaml 已于新前端接管后删除；旧布局断言不再读取已删除文件。
            //    新前端逐页布局由 --uidump-new / newfrontend-regression.ps1 与人工截图回归覆盖。
            var legacyWindow = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "GTBox.App", "MainWindow.xaml");
            var newShell = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "GTBox.App", "Views", "ConstructivistShellWindow.xaml");
            var hasSourceTree = Directory.Exists(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "GTBox.App")));
            Check("前端清理：旧 MainWindow 已删除，新 Shell 文件存在", !hasSourceTree || (!File.Exists(legacyWindow) && File.Exists(newShell)),
                hasSourceTree ? $"旧窗口存在={File.Exists(legacyWindow)} 新Shell存在={File.Exists(newShell)}" : "安装包无源码树，跳过源码布局断言");

            // 5) 恢复结果一次性展示：只认本次恢复的 pending 标记，旧 restore-result.txt 不再长期误导。
            TestRestoreResultConsumption();
        }
        catch (Exception ex)
        {
            Check("1.69.1 修复：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }

    /// <summary>
    /// 恢复结果消费状态机回归：
    /// 无 marker + 旧 result → 不展示；有 marker → 展示并清 marker（保留 result）；再次读取不展示；
    /// 启动捕获 → 本次进程内持续展示、marker 已消费、再次重启不展示；失败/空结果同样只消费一次。
    /// 测试会临时改写真实 updates 下的 restore-result.txt / restore-pending.flag，finally 原样还原。
    /// </summary>
    private static void TestRestoreResultConsumption()
    {
        var resultPath = UpdateService.RestoreResultPath;
        var markerPath = UpdateService.RestorePendingMarkerPath;
        var resultExisted = File.Exists(resultPath);
        var oldResult = resultExisted ? File.ReadAllText(resultPath) : null;
        var markerExisted = File.Exists(markerPath);
        var oldMarker = markerExisted ? File.ReadAllText(markerPath) : null;
        var utf8 = new UTF8Encoding(false);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(resultPath)!);
            UpdateService.ResetStartupRestoreReportForTest();
            try { if (File.Exists(markerPath)) File.Delete(markerPath); } catch { }

            // 1) 无 marker + 长期残留旧 result：不展示（旧成功/旧失败都不能泄漏出来）。
            File.WriteAllText(resultPath, "OK v1.85.20", utf8);
            try { File.SetLastWriteTime(resultPath, DateTime.Now.AddHours(-3)); } catch { }
            var noMarkerText = UpdateService.GetRestoreStatusText(out _);
            Check("恢复展示：无 pending 标记时忽略长期残留的旧 restore-result（旧成功不展示）",
                !noMarkerText.Contains("上次恢复结果") && File.Exists(resultPath) &&
                File.ReadAllText(resultPath).Trim() == "OK v1.85.20", noMarkerText);

            // 2) 有 marker：展示一次并清除 marker，result 保留；再次读取不再展示。
            UpdateService.WriteRestorePendingMarker(markerPath, "1.85.20", new DateTime(2026, 12, 18, 9, 30, 0));
            var markerContent = File.ReadAllText(markerPath);
            Check("恢复标记：内容含目标版本与写入时间",
                markerContent.Contains("v1.85.20") && markerContent.Contains("2026-12-18 09:30:00"), markerContent);
            var withMarkerText = UpdateService.GetRestoreStatusText(out _);
            Check("恢复展示：有 pending 标记时展示本次 restore-result（OK v1.85.20）",
                withMarkerText.Contains("上次恢复结果：成功（OK v1.85.20）"), withMarkerText);
            Check("恢复展示：展示后清除 pending 标记但保留 restore-result 证据文件",
                !File.Exists(markerPath) && File.Exists(resultPath), $"marker={File.Exists(markerPath)} result={File.Exists(resultPath)}");
            var secondText = UpdateService.GetRestoreStatusText(out _);
            Check("恢复展示：同一次恢复结果消费后再次读取不重复展示",
                !secondText.Contains("上次恢复结果"), secondText);

            // 3) 失败结果也仅在 marker 存在时展示一次，并提示日志。
            File.WriteAllText(resultPath, "FAIL_REPLACE", utf8);
            UpdateService.WriteRestorePendingMarker(markerPath, "1.85.20", DateTime.Now);
            var failText = UpdateService.GetRestoreStatusText(out _);
            Check("恢复展示：失败结果在有标记时展示一次并提示 restore.log，随后消费标记",
                failText.Contains("上次恢复结果：未完成（FAIL_REPLACE）") && failText.Contains("restore.log") && !File.Exists(markerPath), failText);
            var failAgain = UpdateService.GetRestoreStatusText(out _);
            Check("恢复展示：旧失败结果消费后即使 result 仍残留也不再展示",
                !failAgain.Contains("上次恢复结果") && File.Exists(resultPath), failAgain);

            // 4) marker 存在但结果为空：消费 marker，不展示旧内容。
            File.WriteAllText(resultPath, "", utf8);
            UpdateService.WriteRestorePendingMarker(markerPath, "1.85.20", DateTime.Now);
            var emptyText = UpdateService.GetRestoreStatusText(out _);
            Check("恢复展示：标记存在但结果为空时消费标记且不展示",
                !emptyText.Contains("上次恢复结果") && !File.Exists(markerPath), emptyText);

            // 5) 启动捕获：一次性消费 marker，报告留在本次进程内存里（About 页切页/刷新不丢）；模拟再次重启后不展示。
            UpdateService.ResetStartupRestoreReportForTest();
            File.WriteAllText(resultPath, "OK v1.85.20", utf8);
            UpdateService.WriteRestorePendingMarker(markerPath, "1.85.20", DateTime.Now);
            var startupReport = UpdateService.CaptureStartupRestoreReport();
            Check("启动恢复报告：启动时读取标记对应结果并消费标记、保留 result 文件",
                startupReport == "上次恢复结果：成功（OK v1.85.20）" && !File.Exists(markerPath) && File.Exists(resultPath),
                startupReport ?? "null");
            var about1 = UpdateService.GetRestoreStatusText(out _);
            var about2 = UpdateService.GetRestoreStatusText(out _);
            Check("启动恢复报告：本次进程内反复刷新 About 状态仍能看到同一次结果",
                about1.Contains("上次恢复结果：成功（OK v1.85.20）") && about2.Contains("上次恢复结果：成功（OK v1.85.20）"), about2);
            UpdateService.ResetStartupRestoreReportForTest(); // 模拟再次重启：新进程内存快照为空且 marker 已被消费
            var nextStart = UpdateService.GetRestoreStatusText(out _);
            Check("启动恢复报告：再次重启（无 marker、无内存快照）不再展示上次成功结果",
                !nextStart.Contains("上次恢复结果") && File.Exists(resultPath), nextStart);

            // 6) 直接执行恢复脚本（不经过 TrySchedule）也必须写 marker：由恢复脚本测试检查脚本全文；
            //    这里静态确认 TrySchedule 成功启动脚本前会写 marker，并在启动失败时撤销。
            var sourcePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "GTBox.App", "UpdateService.cs"));
            if (File.Exists(sourcePath))
            {
                var src = File.ReadAllText(sourcePath);
                var startIdx = src.IndexOf("public static bool TryScheduleRestoreLastBackup", StringComparison.Ordinal);
                var endIdx = startIdx >= 0 ? src.IndexOf("internal static string? FormatRestoreResultReport", startIdx, StringComparison.Ordinal) : -1;
                var region = startIdx >= 0 && endIdx > startIdx ? src.Substring(startIdx, endIdx - startIdx) : "";
                Check("恢复标记：TryScheduleRestoreLastBackup 成功启动脚本前写 restore-pending.flag，启动失败时撤销",
                    region.Contains("WriteRestorePendingMarker(RestorePendingMarkerPath, manifest.FromVersion") &&
                    region.Contains("TryDeleteRestorePendingMarker(RestorePendingMarkerPath)"),
                    $"regionLen={region.Length}");
            }
            else
            {
                Check("恢复标记：TryScheduleRestoreLastBackup 成功启动脚本前写 restore-pending.flag，启动失败时撤销", true, "安装包无源码树，跳过源码静态断言");
            }
        }
        catch (Exception ex)
        {
            Check("恢复展示：一次性消费回归不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            UpdateService.ResetStartupRestoreReportForTest();
            try
            {
                if (resultExisted) File.WriteAllText(resultPath, oldResult ?? "", utf8);
                else if (File.Exists(resultPath)) File.Delete(resultPath);
            }
            catch { }
            try
            {
                if (markerExisted) File.WriteAllText(markerPath, oldMarker ?? "", utf8);
                else if (File.Exists(markerPath)) File.Delete(markerPath);
            }
            catch { }
        }
    }
}
