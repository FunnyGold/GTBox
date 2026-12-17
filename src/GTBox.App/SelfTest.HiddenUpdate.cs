using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using GTBox.Core;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>v1.69.10：更新不再弹 cmd 窗口（wscript 隐藏启动）+ 提取防呆。</summary>
    private static void TestHiddenUpdateAndExtractGuard()
    {
        try
        {
            // 1) 更新启动器：用 wscript 跑 VBS，cmd 窗口样式 0（隐藏）
            var script = @"H:\Game\Other\GTBox\data\updates\apply-update.cmd";
            var vbs = UpdateService.BuildUpdateLauncherVbs(script);
            var hasRun = vbs.Contains("sh.Run \"cmd /c \"\"" + script + "\"\"\", 0, False");
            Check("更新：VBS 启动器用窗口样式 0 隐藏 cmd", hasRun, vbs.Replace("\r\n", " / "));

            var psi = UpdateService.BuildLauncher(@"H:\Game\Other\GTBox\data\updates\apply-update.vbs");
            Check("更新：用 wscript.exe 启动（不产生控制台窗口）",
                psi.FileName.Equals("wscript.exe", StringComparison.OrdinalIgnoreCase) &&
                psi.Arguments.Contains("//nologo") &&
                psi.Arguments.Contains("apply-update.vbs") &&
                psi.CreateNoWindow &&
                psi.WindowStyle == System.Diagnostics.ProcessWindowStyle.Hidden,
                psi.FileName + " " + psi.Arguments);

            // 中文/非 ASCII 路径：cmd 脚本保持纯 ASCII，实际路径由 VBS 的 Unicode 环境变量传入
            var cnSetup = @"C:\用户\下载\GTBox-1.2.3-Setup.exe";
            var cnApp = @"C:\用户\应用\GTBox";
            var cnLog = @"C:\用户\应用\GTBox\data\logs\update.log";
            var cnResult = @"C:\用户\应用\GTBox\data\updates\update-result.txt";
            var cnScript = UpdateService.BuildUpdateScript(cnSetup, "1.2.3", cnApp, cnLog);
            var cnVbs = UpdateService.BuildUpdateLauncherVbs(script, cnSetup, cnApp, cnLog, cnResult);
            Check("更新：中文路径由 VBS Unicode 环境变量传入，cmd 脚本本身保持纯 ASCII",
                cnScript.All(c => c < 128) && cnScript.Contains("GTBOX_UPD_SETUP") && cnScript.Contains("GTBOX_UPD_RESULT")
                && cnVbs.Contains("GTBOX_UPD_SETUP") && cnVbs.Contains("GTBOX_UPD_APP") && cnVbs.Contains("GTBOX_UPD_RESULT")
                && cnVbs.Contains("C:\\用户\\下载\\GTBox-1.2.3-Setup.exe") && cnVbs.Contains("C:\\用户\\应用\\GTBox"),
                $"ascii={cnScript.All(c => c < 128)} scriptEnv={cnScript.Contains("GTBOX_UPD_SETUP")}/{cnScript.Contains("GTBOX_UPD_RESULT")} vbsEnv={cnVbs.Contains("GTBOX_UPD_SETUP")}/{cnVbs.Contains("GTBOX_UPD_APP")}/{cnVbs.Contains("GTBOX_UPD_RESULT")} vbsSetup={cnVbs.Contains("C:\\用户\\下载\\GTBox-1.2.3-Setup.exe")} vbsApp={cnVbs.Contains("C:\\用户\\应用\\GTBox")}");
            Check("更新：安装失败回写 RC 标记时数字与重定向符之间有空格，避免 5> 被 cmd 当句柄重定向",
                cnScript.Contains("echo FAIL %RC% >\"%RESULT%\"") && !cnScript.Contains("echo FAIL %RC%>\"%RESULT%\""), "rc-echo-spacing");

            // 2) 提取防呆用的语言判断
            Check("提取防呆：源语言判断正确",
                MainViewModel.IsCjkLanguage("ja") && MainViewModel.IsCjkLanguage("zh-CN") &&
                MainViewModel.IsCjkLanguage("ko") && !MainViewModel.IsCjkLanguage("en") &&
                !MainViewModel.IsCjkLanguage("ru"),
                "ja/zh/ko = CJK，en/ru = 非 CJK");

            Check("提取防呆：能识别原文里的中日韩字符",
                MainViewModel.HasCjk("勇者が来た") && MainViewModel.HasCjk("你好，旅人") &&
                MainViewModel.HasCjk("안녕하세요") && !MainViewModel.HasCjk("Hello there"),
                "");

            TestUpdateConcurrencyGuards();
        }
        catch (Exception ex)
        {
            Check("v1.69.10 修复：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }

    /// <summary>
    /// 1.85.20：更新互斥回归——跨进程文件锁（双句柄互斥/释放/降级）、升级窗口判断、
    /// 旧 pending 兼容、新 AttemptDir/ResultPath 读取与 attempt 清理边界。
    /// 不启动任何真实安装器；涉及全局 pending 的用例先备份、finally 还原。
    /// </summary>
    private static void TestUpdateConcurrencyGuards()
    {
        var lockDir = Path.Combine(AppPaths.DataDir, "selftest-update-lock");
        try
        {
            if (Directory.Exists(lockDir)) Directory.Delete(lockDir, true);

            // ── 1) 文件锁：默认路径 + 同一进程两个独占句柄互斥 + 等待预算 + 释放后可再获取 ──
            var defaultLock = UpdateRunLock.ResolveLockPath();
            Check("更新锁：默认锁文件在 data\\updates 下",
                string.Equals(defaultLock, Path.Combine(UpdateService.DownloadDirectory, "update.lock"), StringComparison.OrdinalIgnoreCase) &&
                string.Equals(Path.GetDirectoryName(defaultLock), UpdateService.DownloadDirectory, StringComparison.OrdinalIgnoreCase),
                defaultLock);

            var first = UpdateRunLock.TryAcquire(TimeSpan.Zero, lockDir);
            try
            {
                Check("更新锁：第一个句柄能拿到独占锁",
                    first is not null && first.Held && !first.Degraded && File.Exists(first.LockPath),
                    first is null ? "null" : $"Held={first.Held} Path={first.LockPath}");
                var second = UpdateRunLock.TryAcquire(TimeSpan.Zero, lockDir);
                Check("更新锁：持锁期间第二个实例拿不到锁（不会进入下载/安装）",
                    second is null, second is null ? "返回 null" : "错误地拿到了锁");
                Check("更新锁：IsBusy 能探测到另一个实例占用", UpdateRunLock.IsBusy(lockDir));
                var sw = Stopwatch.StartNew();
                var waited = UpdateRunLock.TryAcquire(TimeSpan.FromMilliseconds(180), lockDir);
                sw.Stop();
                Check("更新锁：等待预算内仍拿不到（超时返回 null，不无限阻塞）",
                    waited is null && sw.ElapsedMilliseconds >= 120,
                    $"waited={waited is not null} elapsed={sw.ElapsedMilliseconds}ms");
            }
            finally
            {
                first?.Dispose();
            }

            Check("更新锁：释放后 IsBusy=false", !UpdateRunLock.IsBusy(lockDir));
            var next = UpdateRunLock.TryAcquire(TimeSpan.Zero, lockDir);
            try
            {
                Check("更新锁：释放后另一个实例能立即拿到（无残留死锁）",
                    next is not null && next.Held, next is null ? "null" : $"Held={next.Held}");
            }
            finally
            {
                next?.Dispose();
            }

            // ── 2) 锁目录不可用（路径中间是文件）时降级放行、不抛异常 ──
            var blocker = Path.Combine(lockDir, "not-a-directory");
            File.WriteAllText(blocker, "x");
            var degraded = UpdateRunLock.TryAcquire(TimeSpan.Zero, Path.Combine(blocker, "nested"));
            try
            {
                Check("更新锁：锁目录不可写/不可用时降级为不加锁运行、不崩",
                    degraded is not null && !degraded.Held && degraded.Degraded,
                    degraded is null ? "null" : $"Held={degraded.Held} Degraded={degraded.Degraded}");
            }
            finally
            {
                degraded?.Dispose();
            }
            try { File.Delete(blocker); } catch { }

            // ── 3) 升级窗口纯逻辑判断 ──
            var now = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.FromHours(8));
            var cur = new Version(1, 85, 19);
            const string future = "1.85.20";
            UpdateService.PendingUpdate MakePending(long ageMs, string version = future) => new()
            {
                Version = version, SetupPath = "x", AppDir = "y",
                StartedAt = now.ToUnixTimeMilliseconds() - ageMs
            };
            Check("更新窗口：刚安排（0 秒）且当前低于目标 → 进行中",
                UpdateService.IsUpdateInProgress(MakePending(0), cur, now));
            Check("更新窗口：9 分 59.999 秒内 → 进行中",
                UpdateService.IsUpdateInProgress(MakePending(UpdateService.UpdateWindowMs - 1), cur, now));
            Check("更新窗口：正好 10 分钟 → 不再视为进行中（交回旧失败逻辑）",
                !UpdateService.IsUpdateInProgress(MakePending(UpdateService.UpdateWindowMs), cur, now));
            Check("更新窗口：超过 10 分钟的旧 pending → 不再视为进行中",
                !UpdateService.IsUpdateInProgress(MakePending(UpdateService.UpdateWindowMs + 1), cur, now));
            Check("更新窗口：目标版本已等于/低于当前 → 不视为进行中",
                !UpdateService.IsUpdateInProgress(MakePending(0, cur.ToString(3)), cur, now) &&
                !UpdateService.IsUpdateInProgress(MakePending(0, "1.85.18"), cur, now));
            Check("更新窗口：StartedAt 在未来/为 0/版本非法/pending 为空 → 不视为进行中",
                !UpdateService.IsUpdateInProgress(MakePending(-1000), cur, now) &&
                !UpdateService.IsUpdateInProgress(new UpdateService.PendingUpdate { Version = future, StartedAt = 0 }, cur, now) &&
                !UpdateService.IsUpdateInProgress(MakePending(0, "abc"), cur, now) &&
                !UpdateService.IsUpdateInProgress(null, cur, now));
            Check("更新窗口：结果标记（即时 FAIL/OK）已落盘 → 不算进行中，交回 TakePendingReport 立即报告",
                !UpdateService.IsUpdateInProgress(MakePending(0), cur, now, "FAIL 5") &&
                !UpdateService.IsUpdateInProgress(MakePending(0), cur, now, "OK"));

            // ── 4) 文件版：旧 pending 兼容、新 AttemptDir/ResultPath 读取与清理 ──
            var pendingPath = UpdateService.PendingPath;
            var legacyResultPath = UpdateService.UpdateResultPath;
            var pendingBackup = File.Exists(pendingPath) ? File.ReadAllText(pendingPath) : null;
            var legacyBackup = File.Exists(legacyResultPath) ? File.ReadAllText(legacyResultPath) : null;
            var createdAttempts = new List<string>();
            try
            {
                try { if (File.Exists(pendingPath)) File.Delete(pendingPath); } catch { }
                try { if (File.Exists(legacyResultPath)) File.Delete(legacyResultPath); } catch { }
                Directory.CreateDirectory(Path.GetDirectoryName(pendingPath)!);
                var current = UpdateService.CurrentVersion;
                var curText = current.ToString(3);
                var targetText = new Version(current.Major, current.Minor, current.Build + 1).ToString(3);
                var freshMs = DateTimeOffset.Now.ToUnixTimeMilliseconds();

                // 4a) 新格式 pending：AttemptDir + ResultPath；窗口内不误报、不清理进行中的 attempt。
                var activeAttempt = UpdateService.CreateAttemptDirectory();
                createdAttempts.Add(activeAttempt);
                var activeSetup = UpdateService.GetSetupPath(activeAttempt, targetText);
                var activeResult = UpdateService.GetResultPath(activeAttempt);
                File.WriteAllBytes(activeSetup, new byte[2048]);
                File.WriteAllText(Path.Combine(activeAttempt, "apply-update.cmd"), "@echo off\r\n");
                File.WriteAllText(Path.Combine(activeAttempt, "apply-update.vbs"), "'vbs");
                File.WriteAllText(pendingPath, JsonSerializer.Serialize(new UpdateService.PendingUpdate
                {
                    Version = targetText, SetupPath = activeSetup, AppDir = "y", StartedAt = freshMs,
                    AttemptDir = activeAttempt, ResultPath = activeResult
                }));
                var readBack = UpdateService.ReadPending();
                Check("新 pending：ReadPending 读回 AttemptDir/ResultPath",
                    readBack is not null && readBack.AttemptDir == activeAttempt && readBack.ResultPath == activeResult,
                    readBack is null ? "null" : $"AttemptDir={readBack.AttemptDir} ResultPath={readBack.ResultPath}");
                Check("新 pending：窗口内文件版判定为升级进行中", UpdateService.IsUpdateInProgress());
                var activePeek = UpdateService.PeekPendingReport();
                var activeTake = UpdateService.TakePendingReport();
                Check("更新窗口：进行中的 pending 与 attempt（Setup/脚本）不被 Peek/Take 清理，也不误报",
                    activePeek.Failure is null && activePeek.Success is null &&
                    activeTake.Failure is null && activeTake.Success is null &&
                    File.Exists(pendingPath) && File.Exists(activeSetup) &&
                    File.Exists(Path.Combine(activeAttempt, "apply-update.cmd")),
                    $"pending={File.Exists(pendingPath)} setup={File.Exists(activeSetup)}");

                // 4b) 新 ResultPath 里的即时 FAIL：即使仍在 10 分钟窗口内，也立即报告并清除 pending + 本次 attempt。
                File.WriteAllText(activeResult, "FAIL 7");
                var otherAttempt = UpdateService.CreateAttemptDirectory();
                createdAttempts.Add(otherAttempt);
                File.WriteAllText(Path.Combine(otherAttempt, "keep.txt"), "keep");
                Check("新 ResultPath：即时 FAIL 落盘后不算进行中（交回报告）", !UpdateService.IsUpdateInProgress());
                var failReport = UpdateService.TakePendingReport();
                Check("新 ResultPath：即时 FAIL 仍按原规则立即报告失败（不吞报告）",
                    failReport.Failure is not null && failReport.Failure.Contains("FAIL 7") && failReport.Success is null,
                    failReport.Failure?.Split('\n')[0] ?? "null");
                Check("attempt 清理：报告后清理 pending 与对应 attempt（大 Setup/脚本/结果），不碰其他 attempt",
                    !File.Exists(pendingPath) && !Directory.Exists(activeAttempt) &&
                    Directory.Exists(otherAttempt) && File.Exists(Path.Combine(otherAttempt, "keep.txt")),
                    $"pending={File.Exists(pendingPath)} own={Directory.Exists(activeAttempt)} other={Directory.Exists(otherAttempt)}");

                // 4c) 新格式 OK 成功：从 attempt 内读取结果，Take 后清理 pending + attempt（含 Setup）。
                var okAttempt = UpdateService.CreateAttemptDirectory();
                createdAttempts.Add(okAttempt);
                var okSetup = UpdateService.GetSetupPath(okAttempt, curText);
                var okResult = UpdateService.GetResultPath(okAttempt);
                File.WriteAllBytes(okSetup, new byte[4096]);
                File.WriteAllText(okResult, "OK");
                File.WriteAllText(pendingPath, JsonSerializer.Serialize(new UpdateService.PendingUpdate
                {
                    Version = curText, SetupPath = okSetup, AppDir = "y", StartedAt = freshMs,
                    AttemptDir = okAttempt, ResultPath = okResult
                }));
                var okPeek = UpdateService.PeekPendingReport();
                Check("新 ResultPath/AttemptDir：从 attempt 内读取 OK，Peek 不消费标记",
                    okPeek.Success == curText && okPeek.Failure is null &&
                    File.Exists(pendingPath) && File.Exists(okResult),
                    okPeek.Success ?? "null");
                var okReport = UpdateService.TakePendingReport();
                Check("新 ResultPath/AttemptDir：Take 报告成功并清理 pending + attempt（含 Setup）",
                    okReport.Success == curText && okReport.Failure is null &&
                    !File.Exists(pendingPath) && !Directory.Exists(okAttempt),
                    $"success={okReport.Success ?? "null"} pending={File.Exists(pendingPath)} attempt={Directory.Exists(okAttempt)}");

                // 4d) 旧格式 JSON（完全没有 AttemptDir/ResultPath 字段）：回落固定 update-result.txt。
                File.WriteAllText(pendingPath,
                    "{\"Version\":\"" + targetText + "\",\"SetupPath\":\"x\",\"AppDir\":\"y\",\"StartedAt\":" + freshMs + "}");
                var oldPending = UpdateService.ReadPending();
                Check("旧 pending 兼容：缺 AttemptDir/ResultPath 字段可读取，并回落旧固定结果路径",
                    oldPending is not null && string.IsNullOrEmpty(oldPending.AttemptDir) && string.IsNullOrEmpty(oldPending.ResultPath) &&
                    string.Equals(UpdateService.ResolveResultPath(oldPending), legacyResultPath, StringComparison.OrdinalIgnoreCase),
                    oldPending is null ? "null" : $"AttemptDir='{oldPending.AttemptDir}' ResultPath='{oldPending.ResultPath}' resolved={UpdateService.ResolveResultPath(oldPending)}");
                Check("旧 pending 兼容：旧格式窗口内仍视为升级进行中", UpdateService.IsUpdateInProgress());
                File.WriteAllText(legacyResultPath, "FAIL 9");
                Check("旧 pending 兼容：固定路径里的即时 FAIL 不算进行中", !UpdateService.IsUpdateInProgress());
                var oldFail = UpdateService.TakePendingReport();
                Check("旧 pending 兼容：仍从固定 update-result.txt 读取即时失败并清除",
                    oldFail.Failure is not null && oldFail.Failure.Contains("FAIL 9") &&
                    !File.Exists(pendingPath) && !File.Exists(legacyResultPath),
                    oldFail.Failure?.Split('\n')[0] ?? "null");

                File.WriteAllText(pendingPath,
                    "{\"Version\":\"" + curText + "\",\"SetupPath\":\"x\",\"AppDir\":\"y\",\"StartedAt\":" + freshMs + "}");
                File.WriteAllText(legacyResultPath, "OK");
                var oldOk = UpdateService.TakePendingReport();
                Check("旧 pending 兼容：固定路径 OK 仍报告成功并清除",
                    oldOk.Success == curText && oldOk.Failure is null &&
                    !File.Exists(pendingPath) && !File.Exists(legacyResultPath),
                    oldOk.Success ?? "null");

                File.WriteAllText(pendingPath,
                    "{\"Version\":\"" + targetText + "\",\"SetupPath\":\"x\",\"AppDir\":\"y\",\"StartedAt\":" +
                    (freshMs - UpdateService.UpdateWindowMs - 60000) + "}");
                Check("旧 pending：超窗后不再判定为进行中", !UpdateService.IsUpdateInProgress());
                var expired = UpdateService.TakePendingReport();
                Check("旧 pending：超窗仍按原失败逻辑报告并清除",
                    expired.Failure is not null && expired.Failure.Contains("没有成功") && !File.Exists(pendingPath),
                    expired.Failure?.Split('\n')[0] ?? "null");

                // 4e) 只有 AttemptDir 没有 ResultPath：回落到 attempt 内 update-result.txt。
                var dirOnlyAttempt = UpdateService.CreateAttemptDirectory();
                createdAttempts.Add(dirOnlyAttempt);
                var dirOnlyResult = UpdateService.GetResultPath(dirOnlyAttempt);
                var dirOnly = new UpdateService.PendingUpdate { Version = targetText, AttemptDir = dirOnlyAttempt };
                Check("新 pending：只有 AttemptDir 没有 ResultPath 时回落到 attempt 内 update-result.txt",
                    string.Equals(UpdateService.ResolveResultPath(dirOnly), dirOnlyResult, StringComparison.OrdinalIgnoreCase),
                    UpdateService.ResolveResultPath(dirOnly));
                File.WriteAllText(dirOnlyResult, "FAIL 2");
                File.WriteAllText(pendingPath, JsonSerializer.Serialize(dirOnly));
                var dirOnlyReport = UpdateService.TakePendingReport();
                Check("新 pending：AttemptDir-only 仍能读取失败标记并清理 attempt",
                    dirOnlyReport.Failure is not null && dirOnlyReport.Failure.Contains("FAIL 2") &&
                    !Directory.Exists(dirOnlyAttempt) && !File.Exists(pendingPath),
                    dirOnlyReport.Failure?.Split('\n')[0] ?? "null");

                // 4f) ClearPending：删除 pending 与本次 attempt（含 Setup/脚本）。
                var clearAttempt = UpdateService.CreateAttemptDirectory();
                createdAttempts.Add(clearAttempt);
                var clearResult = UpdateService.GetResultPath(clearAttempt);
                File.WriteAllBytes(UpdateService.GetSetupPath(clearAttempt, targetText), new byte[1024]);
                File.WriteAllText(Path.Combine(clearAttempt, "apply-update.cmd"), "@echo off");
                File.WriteAllText(pendingPath, JsonSerializer.Serialize(new UpdateService.PendingUpdate
                {
                    Version = targetText, StartedAt = freshMs, AttemptDir = clearAttempt, ResultPath = clearResult
                }));
                UpdateService.ClearPending();
                Check("更新清理：ClearPending 删除 pending 与本次 attempt（含 Setup/脚本）",
                    !File.Exists(pendingPath) && !Directory.Exists(clearAttempt),
                    $"pending={File.Exists(pendingPath)} attempt={Directory.Exists(clearAttempt)}");

                // 4g) 清理边界：attempts 根之外、attempts 根自身都不能被删；非法 ResultPath 回落旧固定路径。
                var outsideDir = Path.Combine(lockDir, "outside-attempt");
                Directory.CreateDirectory(outsideDir);
                File.WriteAllText(Path.Combine(outsideDir, "keep.txt"), "keep");
                UpdateService.TryDeleteOwnAttempt(outsideDir);
                UpdateService.TryDeleteOwnAttempt(UpdateService.AttemptsDirectory);
                var weird = new UpdateService.PendingUpdate
                {
                    Version = "1.0.0", AttemptDir = outsideDir, ResultPath = Path.Combine(outsideDir, "update-result.txt")
                };
                Check("更新清理边界：只接受 attempts 根下的直接子目录，外部目录/attempts 根自身不删",
                    Directory.Exists(outsideDir) && File.Exists(Path.Combine(outsideDir, "keep.txt")) &&
                    Directory.Exists(UpdateService.AttemptsDirectory) &&
                    string.Equals(UpdateService.ResolveResultPath(weird), legacyResultPath, StringComparison.OrdinalIgnoreCase),
                    $"outside={Directory.Exists(outsideDir)} attemptsRoot={Directory.Exists(UpdateService.AttemptsDirectory)} resolved={UpdateService.ResolveResultPath(weird)}");
            }
            finally
            {
                foreach (var a in createdAttempts)
                {
                    try { if (Directory.Exists(a)) Directory.Delete(a, true); } catch { }
                }
                try { if (File.Exists(pendingPath)) File.Delete(pendingPath); } catch { }
                if (pendingBackup is not null) File.WriteAllText(pendingPath, pendingBackup);
                try { if (File.Exists(legacyResultPath)) File.Delete(legacyResultPath); } catch { }
                if (legacyBackup is not null) File.WriteAllText(legacyResultPath, legacyBackup);
            }
        }
        catch (Exception ex)
        {
            Check("更新互斥：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(lockDir)) Directory.Delete(lockDir, true); } catch { }
        }
    }
}
