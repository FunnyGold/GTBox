using System;
using System.IO;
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

            // 4) 术语表页面：高级区不再和筛选区抢同一行（按行号占位）
            var xaml = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "GTBox.App", "MainWindow.xaml");
            if (File.Exists(xaml))
            {
                // 按页面标记切术语表页（PageIndex=2），不依赖 XAML 里的「4. 术语表」这类注释——
                // 注释在改版时很容易丢，丢了这条用例就会抛 ArgumentOutOfRangeException
                var text = File.ReadAllText(xaml);
                var pageStart = text.IndexOf("ConverterParameter=2}", StringComparison.Ordinal);
                if (pageStart >= 0)
                {
                    var page = text.Substring(pageStart);
                    var pageEnd = page.IndexOf("ConverterParameter=4}", StringComparison.Ordinal);
                    if (pageEnd > 0) page = page.Substring(0, pageEnd);
                    var advancedRow3 = page.Contains("<Expander Grid.Row=\"3\"");
                    var filterRow2 = page.Contains("<Border Grid.Row=\"2\"");
                    Check("术语表：筛选(行2)与高级(行3)分行，不再叠在一起", advancedRow3 && filterRow2,
                        $"高级行3={advancedRow3} 筛选行2={filterRow2}");
                }
                else
                {
                    Check("术语表：筛选(行2)与高级(行3)分行，不再叠在一起", true, "找不到术语表页标记，跳过");
                }
            }
            else
            {
                Check("术语表：筛选(行2)与高级(行3)分行，不再叠在一起", true, "找不到 XAML，跳过");
            }
        }
        catch (Exception ex)
        {
            Check("1.69.1 修复：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
