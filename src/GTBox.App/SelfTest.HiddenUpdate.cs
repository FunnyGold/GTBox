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
            var cnScriptWithPid = UpdateService.BuildUpdateScript(cnSetup, "1.2.3", cnApp, cnLog, 4242);
            var cnVbsWithPid = UpdateService.BuildUpdateLauncherVbs(script, cnSetup, cnApp, cnLog, cnResult, 4242);
            Check("更新：中文路径由 VBS Unicode 环境变量传入，cmd 脚本本身保持纯 ASCII",
                cnScript.All(c => c < 128) && cnScript.Contains("GTBOX_UPD_SETUP") && cnScript.Contains("GTBOX_UPD_RESULT")
                && cnVbs.Contains("GTBOX_UPD_SETUP") && cnVbs.Contains("GTBOX_UPD_APP") && cnVbs.Contains("GTBOX_UPD_RESULT")
                && cnVbs.Contains("C:\\用户\\下载\\GTBox-1.2.3-Setup.exe") && cnVbs.Contains("C:\\用户\\应用\\GTBox"),
                $"ascii={cnScript.All(c => c < 128)} scriptEnv={cnScript.Contains("GTBOX_UPD_SETUP")}/{cnScript.Contains("GTBOX_UPD_RESULT")} vbsEnv={cnVbs.Contains("GTBOX_UPD_SETUP")}/{cnVbs.Contains("GTBOX_UPD_APP")}/{cnVbs.Contains("GTBOX_UPD_RESULT")} vbsSetup={cnVbs.Contains("C:\\用户\\下载\\GTBox-1.2.3-Setup.exe")} vbsApp={cnVbs.Contains("C:\\用户\\应用\\GTBox")}");
            Check("更新：安装失败回写 RC 标记时数字与重定向符之间有空格，避免 5> 被 cmd 当句柄重定向",
                cnScript.Contains("echo FAIL %RC% >\"%RESULT%\"") && !cnScript.Contains("echo FAIL %RC%>\"%RESULT%\""), "rc-echo-spacing");
            // 1.85.21：等待只针对本安装目录（路径经环境变量交给 PowerShell Win32_Process.ExecutablePath 精确比较），
            // 不再出现按进程名等全机 GTBox.exe 的 tasklist；兜底等待也只按当前 PID。
            var updateWaitOk = cnScriptWithPid.All(c => c < 128) &&
                               cnScriptWithPid.Contains("Get-CimInstance Win32_Process") &&
                               cnScriptWithPid.Contains("$_.ExecutablePath -ieq $target") &&
                               cnScriptWithPid.Contains("set \"GTBOX_WAIT_TARGET=%APP%\\GTBox.exe\"") &&
                               cnScriptWithPid.Contains("set \"WAIT_PID=%GTBOX_UPD_PID%\"") &&
                               cnScriptWithPid.Contains("if not defined WAIT_PID set \"WAIT_PID=4242\"") &&
                               cnScriptWithPid.Contains("tasklist /FI \"PID eq %WAIT_PID%\" /FO CSV /NH") &&
                               !cnScriptWithPid.Contains("tasklist /FI \"IMAGENAME eq GTBox.exe\"") &&
                               cnScript.Contains("Get-CimInstance Win32_Process") &&
                               cnVbsWithPid.Contains("env(\"GTBOX_UPD_PID\") = \"4242\"") &&
                               !cnVbs.Contains("GTBOX_UPD_PID");
            Check("更新等待：只等当前 PID 与 %APP%\\GTBox.exe 完整路径，不按进程名等全机同名进程（旧调用兼容）",
                updateWaitOk,
                $"cim={cnScriptWithPid.Contains("Get-CimInstance Win32_Process")} pathEq={cnScriptWithPid.Contains("$_.ExecutablePath -ieq $target")} globalNameWait={cnScriptWithPid.Contains("tasklist /FI \"IMAGENAME eq GTBox.exe\"")} pidEnv={cnVbsWithPid.Contains("GTBOX_UPD_PID")}");
            Check("更新等待：超时写 FAIL_TIMEOUT 结果标记并返回非零，不误报成功",
                cnScript.Contains("echo FAIL_TIMEOUT>\"%RESULT%\"") &&
                cnScript.Contains("if \"%WAIT_RC%\"==\"10\" goto wait_timeout") &&
                cnScript.Contains("if \"%WAIT_RC%\"==\"0\" goto app_exited") &&
                cnScript.Contains("WARN: path-aware wait unavailable") &&
                cnScript.Contains("if %TRIES% GEQ %WAIT_SECONDS% goto wait_timeout"),
                "timeout-marker + rc10 + pid-fallback");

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
            TestUpdateBackupRollbackGuards();
        }
        catch (Exception ex)
        {
            Check("v1.69.10 修复：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }

    /// <summary>
    /// P0-2 旧版本备份与恢复守卫：manifest 时间/原版本/文件 SHA-256、同秒不覆盖、
    /// 保留最近 3 次、中文路径、缺失/损坏/路径越界拒绝、恢复脚本与隐藏启动器静态断言。
    /// 只在自测临时目录做备份/校验，不启动任何真实安装器或恢复脚本。
    /// </summary>
    private static void TestUpdateBackupRollbackGuards()
    {
        var root = Path.Combine(AppPaths.DataDir, "selftest-update-rollback-中文路径");
        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            var dataDir = Path.Combine(root, "用户 数据");
            var appDir = Path.Combine(root, "旧版 安装目录");
            Directory.CreateDirectory(dataDir);
            Directory.CreateDirectory(appDir);
            var exeBytes = Enumerable.Range(0, 4096).Select(i => (byte)(i * 31 % 251)).ToArray();
            var cliBytes = Enumerable.Range(0, 2048).Select(i => (byte)(i * 17 % 241)).ToArray();
            File.WriteAllBytes(Path.Combine(appDir, "GTBox.exe"), exeBytes);
            File.WriteAllBytes(Path.Combine(appDir, "gtbox-cli.exe"), cliBytes);
            File.WriteAllText(Path.Combine(dataDir, "settings.json"), "{\"ok\":true}");
            var t0 = new DateTime(2026, 12, 18, 10, 0, 0);

            var first = UpdateService.BackupBeforeUpdate(dataDir, appDir, "1.85.20", t0);
            var manifestOk = first is not null &&
                             File.Exists(UpdateService.BackupManifestPath(first)) &&
                             first.StartsWith(dataDir, StringComparison.OrdinalIgnoreCase) &&
                             Path.GetFileName(first).StartsWith(UpdateService.BackupDirectoryPrefix, StringComparison.Ordinal);
            Check("旧版备份：在数据目录创建 pre-update-* 并落地 manifest.json（中文路径）", manifestOk, first ?? "null");
            UpdateService.BackupManifest? m1 = null;
            var m1Valid = first is not null && UpdateService.TryValidateBackup(first, out m1, out _) && m1 is not null;
            Check("旧版备份：manifest 含创建时间、原版本、GTBox.exe 与 gtbox-cli.exe 及 SHA-256",
                m1Valid &&
                DateTime.TryParse(m1.CreatedAt, out _) && m1.FromVersion == "1.85.20" &&
                m1.Files.Any(f => f.RelativePath == "bin/GTBox.exe" && f.Sha256 == UpdateService.ComputeFileSha256(Path.Combine(first!, "bin", "GTBox.exe"))) &&
                m1.Files.Any(f => f.RelativePath == "bin/gtbox-cli.exe" && f.Size == cliBytes.Length) &&
                m1.Files.Any(f => f.RelativePath == "settings.json"),
                first is null ? "null" : $"{m1?.CreatedAt} v{m1?.FromVersion} files={m1?.Files.Count}");

            // 同一秒再备份必须换名，不覆盖旧备份。
            var second = UpdateService.BackupBeforeUpdate(dataDir, appDir, "1.85.20", t0);
            var preserved = first is not null && second is not null &&
                            !string.Equals(first, second, StringComparison.OrdinalIgnoreCase) &&
                            File.Exists(UpdateService.BackupManifestPath(first)) &&
                            UpdateService.TryValidateBackup(second, out var m2, out _) && m2 is not null;
            Check("旧版备份：同秒重复备份自动加后缀，不覆盖已有备份", preserved,
                $"first={Path.GetFileName(first ?? "null")} second={Path.GetFileName(second ?? "null")}");

            // 成对备份预检：当前安装目录缺 CLI 时不能生成看似可恢复的半份备份。
            var incompleteRoot = Path.Combine(root, "缺 CLI 安装目录");
            var incompleteData = Path.Combine(incompleteRoot, "data");
            var incompleteApp = Path.Combine(incompleteRoot, "app");
            Directory.CreateDirectory(incompleteData);
            Directory.CreateDirectory(incompleteApp);
            File.WriteAllBytes(Path.Combine(incompleteApp, "GTBox.exe"), exeBytes);
            File.WriteAllText(Path.Combine(incompleteData, "settings.json"), "{\"only\":\"gui\"}");
            var incompleteBackup = UpdateService.BackupBeforeUpdate(incompleteData, incompleteApp, "1.85.23", t0.AddSeconds(30));
            var incompleteBackupDirs = Directory.GetDirectories(incompleteData, UpdateService.BackupDirectoryPrefix + "*");
            Check("旧版备份：当前安装目录缺 gtbox-cli.exe 时不成对，不生成可恢复备份/manifest 并返回 null",
                incompleteBackup is null && incompleteBackupDirs.Length == 0,
                $"backup={incompleteBackup ?? "null"} dirs={incompleteBackupDirs.Length}");

            // L2 回归：备份返回 null 时 RunInstaller 使用的入口必须明确告警“未创建可恢复旧版本备份”，且不阻断（仍返回 null）。
            var missingWarnMessages = new List<string>();
            var warnedBackup = UpdateService.BackupBeforeUpdateOrWarn(incompleteData, incompleteApp, "1.85.23", t0.AddSeconds(30), missingWarnMessages.Add);
            var warnedBackupDirs = Directory.GetDirectories(incompleteData, UpdateService.BackupDirectoryPrefix + "*");
            Check("升级前备份：缺 gtbox-cli.exe 时调用处经 BackupBeforeUpdateOrWarn 明确告警“未创建可恢复旧版本备份（缺少 GTBox.exe/gtbox-cli.exe…）”，仍返回 null 不阻断且不残留备份目录",
                warnedBackup is null && warnedBackupDirs.Length == 0 &&
                missingWarnMessages.Count == 1 &&
                missingWarnMessages[0] == UpdateService.NoRecoverableBackupWarning &&
                UpdateService.NoRecoverableBackupWarning.Contains("未创建可恢复旧版本备份（缺少 GTBox.exe/gtbox-cli.exe") &&
                UpdateService.NoRecoverableBackupWarning.Contains("本次升级仍继续"),
                $"warned={warnedBackup ?? "null"} warns={missingWarnMessages.Count} text={string.Join(" | ", missingWarnMessages)}");

            // 再做 5 次不同时间的备份；带 manifest 的备份轮转后只留最近 3 份。
            var backups = new List<string>();
            for (int i = 1; i <= 5; i++)
            {
                var b = UpdateService.BackupBeforeUpdate(dataDir, appDir, "1.85." + (20 + i), t0.AddSeconds(i));
                if (b is not null) backups.Add(b);
            }
            var manifestDirs = Directory.GetDirectories(dataDir, UpdateService.BackupDirectoryPrefix + "*")
                .Where(d => File.Exists(UpdateService.BackupManifestPath(d))).ToList();
            Check("旧版备份：只保留最近 3 份带 manifest 的备份，旧备份被清理",
                backups.Count == 5 && manifestDirs.Count == UpdateService.BackupRetentionCount &&
                backups.Take(2).All(b => !Directory.Exists(b)) &&
                backups.Skip(2).All(b => Directory.Exists(b)),
                $"dirs={manifestDirs.Count} backups={backups.Count}");

            var latest = UpdateService.FindLatestValidBackup(dataDir);
            Check("旧版备份：FindLatestValidBackup 选中最新且校验通过的备份",
                latest is not null && string.Equals(latest.DirectoryPath, backups[4], StringComparison.OrdinalIgnoreCase) &&
                latest.Manifest.FromVersion == "1.85.25",
                latest?.DirectoryPath ?? "null");
            UpdateService.TryValidateBackup(backups[4], out var validManifest, out _);

            // 损坏/缺失：最新备份的 exe 改一个字节 → 校验失败并回退到上一份有效备份。
            var newestExe = Path.Combine(backups[4], "bin", "GTBox.exe");
            var corrupted = File.ReadAllBytes(newestExe);
            corrupted[100] ^= 0xFF;
            File.WriteAllBytes(newestExe, corrupted);
            var corruptRejected = !UpdateService.TryValidateBackup(backups[4], out _, out var corruptError) &&
                                  corruptError.Contains("校验失败");
            var fallback = UpdateService.FindLatestValidBackup(dataDir);
            Check("旧版备份：损坏文件被 SHA-256 校验拒绝，不会当作可恢复备份",
                corruptRejected, corruptError);
            Check("旧版备份：最新损坏时回退选择上一份有效备份",
                fallback is not null && string.Equals(fallback.DirectoryPath, backups[3], StringComparison.OrdinalIgnoreCase),
                fallback?.DirectoryPath ?? "null");

            // 成对校验：manifest 故意不列 CLI 条目，但 CLI 文件仍在且内容正确 → 仍必须拒绝，不能只换 GUI。
            var onlyGuiDir = Path.Combine(dataDir, "pre-update-19700101-000001");
            CopyDir(backups[2], onlyGuiDir);
            UpdateService.TryValidateBackup(onlyGuiDir, out var onlyGuiManifest, out _);
            onlyGuiManifest!.Files.RemoveAll(f => f.RelativePath == "bin/gtbox-cli.exe");
            File.WriteAllText(UpdateService.BackupManifestPath(onlyGuiDir), JsonSerializer.Serialize(onlyGuiManifest), new UTF8Encoding(false));
            var cliEntryMissingRejected = !UpdateService.TryValidateBackup(onlyGuiDir, out _, out var cliEntryMissingError) &&
                                          cliEntryMissingError.Contains("gtbox-cli.exe") &&
                                          File.Exists(Path.Combine(onlyGuiDir, "bin", "gtbox-cli.exe"));
            Check("旧版备份：manifest 未列 bin/gtbox-cli.exe 时即使 CLI 文件仍在也拒绝（必须成对）",
                cliEntryMissingRejected, cliEntryMissingError);

            // 缺失文件与缺失 manifest 都拒绝。
            File.Delete(Path.Combine(backups[3], "bin", "GTBox.exe"));
            var missingRejected = !UpdateService.TryValidateBackup(backups[3], out _, out var missingError) && missingError.Contains("缺失");
            File.Delete(Path.Combine(backups[2], "bin", "gtbox-cli.exe"));
            var missingCliRejected = !UpdateService.TryValidateBackup(backups[2], out _, out var missingCliError) && missingCliError.Contains("缺失");
            Check("旧版备份：缺少 GTBox.exe 或 gtbox-cli.exe 的备份拒绝恢复",
                missingRejected && missingCliRejected, missingError + " / " + missingCliError);
            // backups[0]/[1] 已被轮转删除；在仍保留的 backups[2] 上制造 manifest 缺失。
            File.Delete(UpdateService.BackupManifestPath(backups[2]));
            File.Delete(Path.Combine(backups[2], "bin", "GTBox.exe"));
            var missingManifestRejected = !UpdateService.TryValidateBackup(backups[2], out _, out var manifestError);
            Check("旧版备份：缺少 manifest 拒绝恢复；全部无效时没有可恢复候选",
                missingManifestRejected && UpdateService.FindLatestValidBackup(dataDir) is null,
                manifestError);

            // ── M1 回归：轮转配额只统计通过 TryValidateBackup 的有效备份 ──
            // 3 份有效旧备份 + 3 个名字更新但损坏/缺文件的带 manifest 备份 + 1 个旧式无 manifest 目录，再新建 1 份备份。
            // 新逻辑应保留“新建的 + 最新的 2 份旧有效”共 3 份；旧逻辑会把损坏目录计入配额而删光旧有效备份。
            var rotationRoot = Path.Combine(root, "配额轮转");
            var rotationData = Path.Combine(rotationRoot, "data");
            var rotationApp = Path.Combine(rotationRoot, "app");
            Directory.CreateDirectory(rotationData);
            Directory.CreateDirectory(rotationApp);
            File.WriteAllBytes(Path.Combine(rotationApp, "GTBox.exe"), exeBytes);
            File.WriteAllBytes(Path.Combine(rotationApp, "gtbox-cli.exe"), cliBytes);
            File.WriteAllText(Path.Combine(rotationData, "settings.json"), "{\"rotation\":true}");
            var rotationStart = new DateTime(2026, 12, 18, 11, 0, 0);
            var oldValid = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                var b = UpdateService.BackupBeforeUpdate(rotationData, rotationApp, "1.85." + (10 + i), rotationStart.AddSeconds(i));
                if (b is not null) oldValid.Add(b);
            }
            // 旧式无 manifest 的仅配置备份：目录名刻意比有效备份新，既不占配额也不得被轮转删除。
            var legacyNoManifest = Path.Combine(rotationData, UpdateService.BackupDirectoryPrefix + "20261218-110050");
            Directory.CreateDirectory(legacyNoManifest);
            File.WriteAllText(Path.Combine(legacyNoManifest, "settings.json"), "{\"legacy\":true}");

            var damagedDirs = new List<string>();
            if (oldValid.Count == 3)
            {
                for (int i = 0; i < 3; i++)
                {
                    var stamp = rotationStart.AddSeconds(10 + i).ToString("yyyyMMdd-HHmmss");
                    var damaged = Path.Combine(rotationData, UpdateService.BackupDirectoryPrefix + stamp);
                    CopyDir(oldValid[0], damaged);
                    if (i == 0)
                        File.WriteAllText(UpdateService.BackupManifestPath(damaged), "{ 这不是有效 JSON");
                    else if (i == 1)
                        File.Delete(Path.Combine(damaged, "bin", "gtbox-cli.exe")); // manifest 仍在但引用文件缺失
                    else
                        File.Delete(Path.Combine(damaged, "bin", "GTBox.exe")); // 缺少可回滚主程序
                    damagedDirs.Add(damaged);
                }
            }
            var newestValid = oldValid.Count == 3
                ? UpdateService.BackupBeforeUpdate(rotationData, rotationApp, "1.85.30", rotationStart.AddSeconds(20))
                : null;
            var expectedValid = newestValid is not null && oldValid.Count == 3
                ? new[] { newestValid, oldValid[2], oldValid[1] }
                : Array.Empty<string>();
            var newestThreeValidAndOlderRemoved = newestValid is not null && oldValid.Count == 3 &&
                expectedValid.All(d => Directory.Exists(d) && UpdateService.TryValidateBackup(d, out _, out _)) &&
                !Directory.Exists(oldValid[0]) &&
                UpdateService.FindLatestValidBackup(rotationData) is { } found &&
                string.Equals(found.DirectoryPath, newestValid, StringComparison.OrdinalIgnoreCase);
            var oldestValidStillExists = oldValid.Count > 0 && Directory.Exists(oldValid[0]);
            Check("备份轮转：只把通过 TryValidateBackup 的备份计入配额，新建后最新 3 份有效备份仍全在且可校验（最旧有效备份被轮转）",
                newestThreeValidAndOlderRemoved,
                $"oldValid={oldValid.Count} newest={Path.GetFileName(newestValid ?? "null")} survivingValid={expectedValid.Count(d => Directory.Exists(d))} oldestStillExists={oldestValidStillExists}");
            Check("备份轮转：损坏 manifest / 缺文件 / 缺主程序的备份不占配额也不被当作有效备份删除，旧式无 manifest 目录保持原策略",
                damagedDirs.Count == 3 && damagedDirs.All(d => Directory.Exists(d) && !UpdateService.TryValidateBackup(d, out _, out _)) &&
                Directory.Exists(legacyNoManifest),
                $"damagedKept={damagedDirs.Count(d => Directory.Exists(d))}/3 legacyKept={Directory.Exists(legacyNoManifest)}");

            // manifest 路径越界（../）必须拒绝，不能读取备份目录之外文件。
            var evilDir = Path.Combine(dataDir, "pre-update-19700101-000000");
            Directory.CreateDirectory(evilDir);
            Directory.CreateDirectory(Path.Combine(evilDir, "bin"));
            File.WriteAllBytes(Path.Combine(evilDir, "bin", "GTBox.exe"), exeBytes);
            var settingsPath = Path.Combine(dataDir, "settings.json");
            var evil = new UpdateService.BackupManifest
            {
                CreatedAt = DateTime.Now.ToString("O"), FromVersion = "1.85.20", SourceAppDir = appDir,
                Files = new List<UpdateService.BackupFileEntry>
                {
                    new() { RelativePath = "bin/GTBox.exe", Size = exeBytes.Length, Sha256 = UpdateService.ComputeFileSha256(Path.Combine(evilDir, "bin", "GTBox.exe")) },
                    new() { RelativePath = "../用户 数据/settings.json", Size = new FileInfo(settingsPath).Length, Sha256 = UpdateService.ComputeFileSha256(settingsPath) }
                }
            };
            File.WriteAllText(UpdateService.BackupManifestPath(evilDir), JsonSerializer.Serialize(evil), new UTF8Encoding(false));
            var evilRejected = !UpdateService.TryValidateBackup(evilDir, out _, out var evilError) && evilError.Contains("非法路径");
            Check("旧版备份：manifest 含 ../ 越界路径时拒绝校验", evilRejected, evilError);

            // 恢复脚本静态断言（用损坏前捕获的有效 manifest，不实际执行）。
            var script = UpdateService.BuildRestoreScript(@"C:\用户\数据\pre-update-20261218-100005", @"C:\程序\GTBox", @"C:\日志\restore.log", @"C:\结果\restore-result.txt", validManifest!);
            var vbs = UpdateService.BuildRestoreLauncherVbs(@"C:\用户\数据\updates\restore-last.cmd", @"C:\用户\数据\pre-update-20261218-100005", @"C:\程序\GTBox", @"C:\日志\restore.log", @"C:\结果\restore-result.txt");
            var scriptWithPid = UpdateService.BuildRestoreScript(@"C:\用户\数据\pre-update-20261218-100005", @"C:\程序\GTBox", @"C:\日志\restore.log", @"C:\结果\restore-result.txt", validManifest!, 4242);
            var vbsWithPid = UpdateService.BuildRestoreLauncherVbs(@"C:\用户\数据\updates\restore-last.cmd", @"C:\用户\数据\pre-update-20261218-100005", @"C:\程序\GTBox", @"C:\日志\restore.log", @"C:\结果\restore-result.txt", 4242);
            var main = validManifest!.Files.First(f => f.RelativePath == "bin/GTBox.exe");
            var cli = validManifest.Files.First(f => f.RelativePath == "bin/gtbox-cli.exe");
            var resultWrites = script.Split(new[] { ">\"%RESULT%\"" }, StringSplitOptions.None).Length - 1;
            var markerWrites = script.Split(new[] { ">\"%MARKER%\"" }, StringSplitOptions.None).Length - 1;
            var scriptOk = script.All(c => c < 128) &&
                           script.Contains("for %%I in (\"%RESULT%\") do set \"MARKER=%%~dpIrestore-pending.flag\"") &&
                           script.Contains("echo v1.85.25 %date% %time%>\"%MARKER%\"") &&
                           resultWrites > 0 && markerWrites == resultWrites &&
                           script.Contains("certutil -hashfile \"%BACKUP%\\bin\\GTBox.exe\" SHA256") &&
                           script.Contains("certutil -hashfile \"%BACKUP%\\bin\\gtbox-cli.exe\" SHA256") &&
                           script.Contains("certutil -hashfile \"%APP%\\GTBox.exe\" SHA256") &&
                           script.Contains("certutil -hashfile \"%APP%\\gtbox-cli.exe\" SHA256") &&
                           script.Contains(main.Sha256) && script.Contains(cli.Sha256) &&
                           script.Contains("Get-CimInstance Win32_Process") &&
                           script.Contains("$_.ExecutablePath -ieq $target") &&
                           script.Contains("set \"GTBOX_WAIT_TARGET=%APP%\\GTBox.exe\"") &&
                           script.Contains("set \"WAIT_PID=%GTBOX_RESTORE_PID%\"") &&
                           script.Contains("tasklist /FI \"PID eq %WAIT_PID%\" /FO CSV /NH") &&
                           !script.Contains("tasklist /FI \"IMAGENAME eq GTBox.exe\"") &&
                           script.Contains("copy /Y /B \"%BACKUP%\\bin\\GTBox.exe\" \"%APP%\\GTBox.exe.gtbox-restore\"") &&
                           script.Contains("copy /Y /B \"%BACKUP%\\bin\\gtbox-cli.exe\" \"%APP%\\gtbox-cli.exe.gtbox-restore\"") &&
                           script.Contains($"if not \"%STAGED_SIZE%\"==\"{main.Size}\" goto stage_verify_fail") &&
                           script.Contains($"if not \"%STAGED_SIZE%\"==\"{cli.Size}\" goto stage_verify_fail") &&
                           script.Contains("if errorlevel 1 goto source_bad") &&
                           script.Contains("if errorlevel 1 goto stage_fail") &&
                           script.Contains("if errorlevel 1 goto current_backup_fail") &&
                           script.Contains("fc /B \"%APP%\\GTBox.exe\" \"%APP%\\GTBox.exe.gtbox-current\"") &&
                           script.Contains("fc /B \"%APP%\\gtbox-cli.exe\" \"%APP%\\gtbox-cli.exe.gtbox-current\"") &&
                           script.Contains("move /Y \"%APP%\\GTBox.exe.gtbox-restore\" \"%APP%\\GTBox.exe\"") &&
                           script.Contains("move /Y \"%APP%\\gtbox-cli.exe.gtbox-restore\" \"%APP%\\gtbox-cli.exe\"") &&
                           script.Contains("if errorlevel 1 goto replace_fail") &&
                           script.Contains("if errorlevel 1 goto verify_fail") &&
                           script.Contains("set \"REPLACED_GTBOX=1\"") && script.Contains("set \"REPLACED_CLI=1\"") &&
                           // L1 回归：只要求当前 GTBox.exe；记录 HAD_CURRENT_CLI，当前缺 CLI 时跳过回退副本/fc，回滚时删除新放入的 CLI。
                           script.Contains("set \"HAD_CURRENT_CLI=0\"") &&
                           script.Contains("if exist \"%APP%\\gtbox-cli.exe\" set \"HAD_CURRENT_CLI=1\"") &&
                           script.Contains("if not exist \"%APP%\\GTBox.exe\" goto app_missing") &&
                           !script.Contains("if not exist \"%APP%\\gtbox-cli.exe\" goto app_missing") &&
                           script.Contains("FAIL_APP_MISSING: current GTBox.exe not found, nothing changed") &&
                           !script.Contains("FAIL_APP_MISSING: current GTBox.exe or gtbox-cli.exe") &&
                           script.Contains("if \"%HAD_CURRENT_CLI%\"==\"0\" goto current_backup_skip_") &&
                           script.Contains("if \"%HAD_CURRENT_CLI%\"==\"1\" goto rollback_cli_restore") &&
                           script.Contains("del /F /Q \"%APP%\\gtbox-cli.exe\" >nul 2>nul") &&
                           script.Contains("if exist \"%APP%\\gtbox-cli.exe\" goto rollback_cli_remove_failed") &&
                           script.Contains("rollback removed newly placed gtbox-cli.exe (none existed before)") &&
                           script.Contains(":rollback_cli_restore") &&
                           script.Contains("copy /Y /B \"%APP%\\GTBox.exe.gtbox-current\" \"%APP%\\GTBox.exe\"") &&
                           script.Contains("copy /Y /B \"%APP%\\gtbox-cli.exe.gtbox-current\" \"%APP%\\gtbox-cli.exe\"") &&
                           script.Contains("if not errorlevel 1 goto rollback_gui_ok") &&
                           script.Contains("if not errorlevel 1 goto rollback_cli_ok") &&
                           script.Contains("set \"ROLLBACK_FAILED=1\"") &&
                           script.Contains("goto rollback_failed") &&
                           script.Contains("set \"FAIL_CODE=FAIL_REPLACE\"") &&
                           script.Contains("set \"FAIL_CODE=FAIL_VERIFY\"") &&
                           script.Contains("echo %FAIL_CODE%>\"%RESULT%\"") &&
                           script.Contains("echo FAIL_ROLLBACK>\"%RESULT%\"") &&
                           script.Contains("echo OK v1.85.25>\"%RESULT%\"") &&
                           script.Contains("echo FAIL_SOURCE_HASH>\"%RESULT%\"") &&
                           script.Contains("echo FAIL_TIMEOUT>\"%RESULT%\"") &&
                           script.Contains("echo FAIL_STAGE_VERIFY>\"%RESULT%\"") &&
                           script.Contains("echo FAIL_CURRENT_BACKUP>\"%RESULT%\"") &&
                           script.Contains("del /F /Q \"%APP%\\GTBox.exe.gtbox-current\" >nul 2>nul") &&
                           script.Contains("del /F /Q \"%APP%\\gtbox-cli.exe.gtbox-current\" >nul 2>nul") &&
                           !script.Contains("echo FAIL_MOVE>\"%RESULT%\"") &&
                           script.Contains("start \"\" \"%APP%\\GTBox.exe\"");
            Check("恢复脚本：先验源哈希→等本目录 GTBox 退出→暂存并验大小/哈希→备份当前双 EXE→成对替换→再验目标→失败按标记回滚并清理→写结果重启（纯 ASCII）", scriptOk,
                $"len={script.Length} mainHash={main.Sha256[..12]}… resultWrites={resultWrites} markerWrites={markerWrites}");
            Check("恢复脚本：每个成功/失败结果写出后都同步写 restore-pending.flag（同目录，直接执行脚本也能一次性展示）",
                resultWrites == 10 && markerWrites == resultWrites &&
                script.Contains("echo FAIL_MISSING>\"%RESULT%\"") &&
                script.Contains("echo FAIL_TIMEOUT>\"%RESULT%\"") &&
                script.Contains("echo FAIL_ROLLBACK>\"%RESULT%\""),
                $"resultWrites={resultWrites} markerWrites={markerWrites}");
            Check("恢复启动器：wscript 隐藏运行，Unicode 环境变量传备份/安装/日志/结果路径",
                vbs.Contains("env(\"GTBOX_RESTORE_BACKUP\")") && vbs.Contains("env(\"GTBOX_RESTORE_APP\")") &&
                vbs.Contains("env(\"GTBOX_RESTORE_LOG\")") && vbs.Contains("env(\"GTBOX_RESTORE_RESULT\")") &&
                vbs.Contains("sh.Run \"cmd /c \"\"" + @"C:\用户\数据\updates\restore-last.cmd" + "\"\"\", 0, False"),
                "Unicode env + window style 0");
            Check("恢复等待：按 %APP%\\GTBox.exe 完整路径与当前 PID 过滤（不按进程名等全机），超时/替换/回滚失败写 FAIL_* 标记",
                scriptWithPid.All(c => c < 128) &&
                scriptWithPid.Contains("if not defined WAIT_PID set \"WAIT_PID=4242\"") &&
                scriptWithPid.Contains("if \"%WAIT_RC%\"==\"10\" goto timeout") &&
                scriptWithPid.Contains("WARN: path-aware wait unavailable") &&
                scriptWithPid.Contains("echo FAIL_TIMEOUT>\"%RESULT%\"") &&
                scriptWithPid.Contains("set \"FAIL_CODE=FAIL_REPLACE\"") &&
                scriptWithPid.Contains("set \"FAIL_CODE=FAIL_VERIFY\"") &&
                scriptWithPid.Contains("echo FAIL_ROLLBACK>\"%RESULT%\"") &&
                scriptWithPid.Contains("copy /Y /B \"%APP%\\gtbox-cli.exe.gtbox-current\" \"%APP%\\gtbox-cli.exe\"") &&
                !scriptWithPid.Contains("echo FAIL_MOVE>\"%RESULT%\"") &&
                vbsWithPid.Contains("env(\"GTBOX_RESTORE_PID\") = \"4242\"") &&
                !vbs.Contains("GTBOX_RESTORE_PID"),
                $"cim={scriptWithPid.Contains("Get-CimInstance Win32_Process")} pathEq={scriptWithPid.Contains("$_.ExecutablePath -ieq $target")} pidFallback={scriptWithPid.Contains("WAIT_PID=4242")} vbsPid={vbsWithPid.Contains("GTBOX_RESTORE_PID")}");

            var invalidScriptRejected = false;
            try { UpdateService.BuildRestoreScript(@"C:\备份", @"C:\程序", @"C:\日志", @"C:\结果", new UpdateService.BackupManifest()); }
            catch (InvalidDataException) { invalidScriptRejected = true; }
            Check("恢复脚本：manifest 缺少 GTBox.exe 或不含有效哈希时拒绝生成", invalidScriptRejected, invalidScriptRejected ? "抛 InvalidDataException" : "未拒绝");
            // 只有 GUI 的有效条目、故意不列 CLI：不能生成“只换主程序”的恢复脚本。
            var onlyGuiScriptManifest = new UpdateService.BackupManifest
            {
                CreatedAt = DateTime.Now.ToString("O"), FromVersion = "1.85.20",
                Files = new List<UpdateService.BackupFileEntry>
                {
                    new() { RelativePath = "bin/GTBox.exe", Size = main.Size, Sha256 = main.Sha256 }
                }
            };
            var missingCliScriptRejected = false;
            try { UpdateService.BuildRestoreScript(@"C:\备份", @"C:\程序", @"C:\日志", @"C:\结果", onlyGuiScriptManifest); }
            catch (InvalidDataException ex) { missingCliScriptRejected = ex.Message.Contains("gtbox-cli.exe"); }
            Check("恢复脚本：manifest 只有 bin/GTBox.exe、缺 gtbox-cli.exe 时拒绝生成（成对替换）", missingCliScriptRejected, missingCliScriptRejected ? "抛 InvalidDataException 含 gtbox-cli.exe" : "未拒绝或缺 CLI 提示");
        }
        catch (Exception ex)
        {
            Check("旧版备份/恢复守卫：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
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

            // ── 1a) 默认锁目录与显式测试模式覆盖（GTBOX_TEST_MODE=1 + GTBOX_TEST_UPDATE_LOCK_DIR）──
            // 先清空进程环境模拟生产默认；任何分支退出都恢复外部原值并清理隔离目录，不干扰后续显式目录用例。
            // 覆盖只服务测试，不构成安全隔离；未显式开启测试模式时必须与生产实例共用默认全局锁。
            var originalOverride = Environment.GetEnvironmentVariable(UpdateRunLock.LockDirectoryOverrideVariable);
            var originalTestMode = Environment.GetEnvironmentVariable(UpdateRunLock.TestModeVariable);
            const string legacyOverrideVariable = "GTBOX_UPDATE_LOCK_DIR";
            var originalLegacyOverride = Environment.GetEnvironmentVariable(legacyOverrideVariable);
            var overrideDir = Path.Combine(lockDir, "env-lock-override");
            try
            {
                Environment.SetEnvironmentVariable(UpdateRunLock.LockDirectoryOverrideVariable, null);
                Environment.SetEnvironmentVariable(UpdateRunLock.TestModeVariable, null);
                Environment.SetEnvironmentVariable(legacyOverrideVariable, null);
                var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrWhiteSpace(localAppData)) localAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "";
                if (string.IsNullOrWhiteSpace(localAppData)) localAppData = Path.GetTempPath();
                var expectedGlobalDir = Path.Combine(localAppData, "GTBox");
                var globalLockDir = UpdateRunLock.GlobalLockDirectory;
                var defaultLock = UpdateRunLock.ResolveLockPath();
                Check("更新锁：未设置测试模式/覆盖变量时 GlobalLockDirectory 为 %LOCALAPPDATA%\\GTBox",
                    string.Equals(globalLockDir, expectedGlobalDir, StringComparison.OrdinalIgnoreCase),
                    $"actual={globalLockDir} expected={expectedGlobalDir}");
                Check("更新锁：默认无 env 时 ResolveLockPath() 为 GlobalLockDirectory\\update-global.lock（不随 data/安装目录变化）",
                    string.Equals(defaultLock, Path.Combine(globalLockDir, UpdateRunLock.LockFileName), StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(defaultLock, Path.Combine(expectedGlobalDir, UpdateRunLock.LockFileName), StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(Path.GetDirectoryName(defaultLock), globalLockDir, StringComparison.OrdinalIgnoreCase) &&
                    !defaultLock.StartsWith(Path.GetFullPath(UpdateService.DownloadDirectory), StringComparison.OrdinalIgnoreCase),
                    defaultLock);

                var isolatedOverrideDir = Path.GetFullPath(overrideDir);
                var overriddenLockPath = Path.Combine(isolatedOverrideDir, UpdateRunLock.LockFileName);
                var explicitDir = Path.Combine(lockDir, "explicit-dir-lock");

                // 仅设置覆盖变量而没有显式测试模式：必须忽略（子进程继承残留变量的生产场景）。
                Environment.SetEnvironmentVariable(UpdateRunLock.LockDirectoryOverrideVariable, isolatedOverrideDir);
                Check("更新锁：仅设置 GTBOX_TEST_UPDATE_LOCK_DIR 而未设置 GTBOX_TEST_MODE=1 时忽略并回落默认目录",
                    string.Equals(UpdateRunLock.GlobalLockDirectory, expectedGlobalDir, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(UpdateRunLock.ResolveLockPath(), defaultLock, StringComparison.OrdinalIgnoreCase) &&
                    !Directory.Exists(isolatedOverrideDir),
                    $"resolved={UpdateRunLock.ResolveLockPath()}");

                // 测试模式必须是精确的 "1"；0/true/yes/空值/带空格等一律不生效。
                var modeNotOneIgnored = true;
                foreach (var notOne in new[] { "0", "true", "yes", "", " 1" })
                {
                    Environment.SetEnvironmentVariable(UpdateRunLock.TestModeVariable, notOne);
                    if (!string.Equals(UpdateRunLock.GlobalLockDirectory, expectedGlobalDir, StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(UpdateRunLock.ResolveLockPath(), defaultLock, StringComparison.OrdinalIgnoreCase))
                        modeNotOneIgnored = false;
                }
                Check("更新锁：GTBOX_TEST_MODE 不是精确的 1（0/true/yes/空/带空格）时覆盖不生效、回落默认目录",
                    modeNotOneIgnored, $"last={Environment.GetEnvironmentVariable(UpdateRunLock.TestModeVariable) ?? "(null)"} → {UpdateRunLock.ResolveLockPath()}");

                // 即使开启测试模式，旧的 GTBOX_UPDATE_LOCK_DIR 名称也不再被读取。
                Environment.SetEnvironmentVariable(UpdateRunLock.TestModeVariable, "1");
                Environment.SetEnvironmentVariable(UpdateRunLock.LockDirectoryOverrideVariable, null);
                Environment.SetEnvironmentVariable(legacyOverrideVariable, isolatedOverrideDir);
                Check("更新锁：GTBOX_TEST_MODE=1 时旧变量 GTBOX_UPDATE_LOCK_DIR 仍不生效（回落默认目录）",
                    string.Equals(UpdateRunLock.GlobalLockDirectory, expectedGlobalDir, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(UpdateRunLock.ResolveLockPath(), defaultLock, StringComparison.OrdinalIgnoreCase),
                    $"legacy={isolatedOverrideDir} resolved={UpdateRunLock.ResolveLockPath()}");
                Environment.SetEnvironmentVariable(legacyOverrideVariable, null);

                // 显式测试模式下，相对路径必须忽略并完整回落到生产默认，不能拼到进程当前目录下。
                Environment.SetEnvironmentVariable(UpdateRunLock.LockDirectoryOverrideVariable, "relative-lock-dir");
                Check("更新锁：测试模式下 GTBOX_TEST_UPDATE_LOCK_DIR 为相对路径时忽略并回落默认目录",
                    string.Equals(UpdateRunLock.GlobalLockDirectory, expectedGlobalDir, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(UpdateRunLock.ResolveLockPath(), defaultLock, StringComparison.OrdinalIgnoreCase),
                    "relative-lock-dir → " + UpdateRunLock.ResolveLockPath());

                // 语法上是绝对路径但含 Windows 非法文件名字符，同样不得采用。
                Environment.SetEnvironmentVariable(UpdateRunLock.LockDirectoryOverrideVariable, @"C:\gtbox-invalid|lock?dir");
                Check("更新锁：测试模式下 GTBOX_TEST_UPDATE_LOCK_DIR 为非法绝对路径时忽略并回落默认目录",
                    string.Equals(UpdateRunLock.GlobalLockDirectory, expectedGlobalDir, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(UpdateRunLock.ResolveLockPath(), defaultLock, StringComparison.OrdinalIgnoreCase),
                    "invalid-absolute → " + UpdateRunLock.ResolveLockPath());

                // 只有测试模式=1 且覆盖目录为合法绝对路径时才替换默认锁目录；显式传入 directory 的解析仍严格使用该 directory。
                Environment.SetEnvironmentVariable(UpdateRunLock.LockDirectoryOverrideVariable, isolatedOverrideDir);
                Check("更新锁：仅 GTBOX_TEST_MODE=1 且 GTBOX_TEST_UPDATE_LOCK_DIR 为隔离绝对目录时默认解析使用隔离目录，显式 directory 不受影响",
                    string.Equals(UpdateRunLock.GlobalLockDirectory, isolatedOverrideDir, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(UpdateRunLock.ResolveLockPath(), overriddenLockPath, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(UpdateRunLock.ResolveLockPath(null), overriddenLockPath, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(UpdateRunLock.ResolveLockPath(explicitDir), Path.Combine(explicitDir, UpdateRunLock.LockFileName), StringComparison.OrdinalIgnoreCase),
                    $"mode={Environment.GetEnvironmentVariable(UpdateRunLock.TestModeVariable)} env={isolatedOverrideDir} resolved={UpdateRunLock.ResolveLockPath()} explicit={UpdateRunLock.ResolveLockPath(explicitDir)}");

                var overriddenFirst = UpdateRunLock.TryAcquire(TimeSpan.Zero);
                try
                {
                    Check("更新锁：测试覆盖下默认 TryAcquire 在隔离目录创建并持有 update-global.lock，IsBusy 默认探测同一把锁",
                        overriddenFirst is not null && overriddenFirst.Held && !overriddenFirst.Degraded &&
                        string.Equals(overriddenFirst.LockPath, overriddenLockPath, StringComparison.OrdinalIgnoreCase) &&
                        File.Exists(overriddenLockPath) && UpdateRunLock.IsBusy(),
                        overriddenFirst is null ? "null" : $"Held={overriddenFirst.Held} Path={overriddenFirst.LockPath}");
                }
                finally
                {
                    overriddenFirst?.Dispose();
                }

                var busyAfterRelease = UpdateRunLock.IsBusy();
                var overriddenAgain = UpdateRunLock.TryAcquire(TimeSpan.Zero);
                try
                {
                    Check("更新锁：测试覆盖释放后 IsBusy=false 且可再次取得同一隔离锁",
                        !busyAfterRelease && overriddenAgain is not null && overriddenAgain.Held &&
                        string.Equals(overriddenAgain.LockPath, overriddenLockPath, StringComparison.OrdinalIgnoreCase) &&
                        File.Exists(overriddenLockPath),
                        overriddenAgain is null ? "null" : $"Held={overriddenAgain.Held} Path={overriddenAgain.LockPath}");
                }
                finally
                {
                    overriddenAgain?.Dispose();
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable(UpdateRunLock.LockDirectoryOverrideVariable, originalOverride);
                Environment.SetEnvironmentVariable(UpdateRunLock.TestModeVariable, originalTestMode);
                Environment.SetEnvironmentVariable(legacyOverrideVariable, originalLegacyOverride);
                try { if (Directory.Exists(overrideDir)) Directory.Delete(overrideDir, true); } catch { }
            }

            // ── 1b) 文件锁（显式目录）：同一进程两个独占句柄互斥 + 等待预算 + 释放后可再获取 ──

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
            var blockedLockDir = Path.Combine(blocker, "nested");
            var degraded = UpdateRunLock.TryAcquire(TimeSpan.Zero, blockedLockDir);
            try
            {
                Check("更新锁：锁目录不可写/不可用时降级为不加锁运行、不崩",
                    degraded is not null && !degraded.Held && degraded.Degraded,
                    degraded is null ? "null" : $"Held={degraded.Held} Degraded={degraded.Degraded}");
                Check("更新锁：降级实例保留 LockPath 与 LastError 诊断信息",
                    degraded is not null && degraded.Degraded && !degraded.Held &&
                    string.Equals(degraded.LockPath, UpdateRunLock.ResolveLockPath(blockedLockDir), StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(degraded.LastError),
                    degraded is null ? "null" : $"LockPath={degraded.LockPath} LastError={degraded.LastError ?? "null"}");
                Check("更新锁：不可用提示明确要求检查 GTBox 目录写权限并说明本次未开始下载",
                    UpdateRunLock.UnavailableMessage.Contains("无法创建更新互斥锁") &&
                    UpdateRunLock.UnavailableMessage.Contains("%LOCALAPPDATA%\\GTBox") &&
                    UpdateRunLock.UnavailableMessage.Contains("本次未开始下载"),
                    UpdateRunLock.UnavailableMessage);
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

                // ── 4h) 孤儿 attempt 安全 GC：只删超龄且不受保护的 attempts 直接子目录 ──
                // 使用整秒的本机当前时间并显式传入 now，阈值边界可确定性验证；默认保留窗口仍为 24 小时。
                var gcNowTicks = DateTime.Now.Ticks;
                var gcNow = new DateTime(gcNowTicks - gcNowTicks % TimeSpan.TicksPerSecond, DateTimeKind.Local);
                var gcRetention = TimeSpan.FromHours(1);
                string MakeGcDir(string name, DateTime lastWrite, bool nested = false)
                {
                    var dir = Path.Combine(UpdateService.AttemptsDirectory, name + "-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(dir);
                    File.WriteAllText(Path.Combine(dir, "payload.txt"), "payload");
                    if (nested)
                    {
                        Directory.CreateDirectory(Path.Combine(dir, "nested"));
                        File.WriteAllText(Path.Combine(dir, "nested", "deep.bin"), "deep");
                    }
                    Directory.SetLastWriteTime(dir, lastWrite);
                    createdAttempts.Add(dir);
                    return dir;
                }

                var gcOldOrphan = MakeGcDir("gc-old", gcNow.AddHours(-2), nested: true);
                var gcRecent = MakeGcDir("gc-recent", gcNow.AddMinutes(-30));
                var gcKeep = MakeGcDir("gc-keep", gcNow.AddHours(-2));
                var gcBoundaryKeep = MakeGcDir("gc-boundary-keep", gcNow - gcRetention);
                var gcBoundaryOld = MakeGcDir("gc-boundary-old", gcNow - gcRetention - TimeSpan.FromSeconds(1));
                var gcPendingA = MakeGcDir("gc-pending-a", gcNow.AddHours(-2));
                var gcPendingB = MakeGcDir("gc-pending-b", gcNow.AddHours(-2));
                var gcLocked = MakeGcDir("gc-locked", gcNow.AddHours(-2));

                var gcCurrent = UpdateService.CurrentVersion;
                var gcTarget = new Version(gcCurrent.Major, gcCurrent.Minor, gcCurrent.Build + 1).ToString(3);
                File.WriteAllText(pendingPath, JsonSerializer.Serialize(new UpdateService.PendingUpdate
                {
                    Version = gcTarget, SetupPath = "x", AppDir = "y",
                    StartedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds(),
                    AttemptDir = gcPendingA, ResultPath = Path.Combine(gcPendingB, "update-result.txt")
                }));

                var gcOutside = Path.Combine(lockDir, "gc-outside-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(gcOutside);
                File.WriteAllText(Path.Combine(gcOutside, "outside.txt"), "outside");
                Directory.SetLastWriteTime(gcOutside, gcNow.AddHours(-2));
                var gcRootFile = Path.Combine(UpdateService.AttemptsDirectory, "gc-stray-" + Guid.NewGuid().ToString("N") + ".txt");
                File.WriteAllText(gcRootFile, "not a directory");
                Directory.SetLastWriteTime(UpdateService.AttemptsDirectory, gcNow.AddHours(-2));

                // 可选 junction：环境允许时验证不会跟随重解析点删到外部目标。
                var gcJunction = Path.Combine(UpdateService.AttemptsDirectory, "gc-junction-" + Guid.NewGuid().ToString("N"));
                var gcJunctionTarget = Path.Combine(lockDir, "gc-junction-target-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(gcJunctionTarget);
                File.WriteAllText(Path.Combine(gcJunctionTarget, "outside.txt"), "outside");
                bool gcJunctionCreated = false;
                try
                {
                    var psi = new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + gcJunction + "\" \"" + gcJunctionTarget + "\"")
                    { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
                    using var proc = Process.Start(psi);
                    if (proc is not null)
                    {
                        proc.WaitForExit(5000);
                        gcJunctionCreated = proc.HasExited && proc.ExitCode == 0 && Directory.Exists(gcJunction);
                    }
                }
                catch { }
                if (gcJunctionCreated) { try { Directory.SetLastWriteTime(gcJunction, gcNow.AddHours(-2)); } catch { } }

                int gcRemoved;
                using (var hold = new FileStream(Path.Combine(gcLocked, "payload.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    gcRemoved = UpdateService.CleanupOrphanAttempts(gcRetention, gcKeep, gcNow);
                }

                Check("孤儿 attempt GC：只删超龄孤儿（含嵌套文件），返回删除数量且不夸大失败项",
                    gcRemoved >= 2 && !Directory.Exists(gcOldOrphan) && !Directory.Exists(gcBoundaryOld),
                    $"removed={gcRemoved} old={Directory.Exists(gcOldOrphan)} boundaryOld={Directory.Exists(gcBoundaryOld)}");
                Check("孤儿 attempt GC：保留 keepDir、最近目录与“LastWriteTime 等于阈值”的边界目录",
                    Directory.Exists(gcKeep) && Directory.Exists(gcRecent) && Directory.Exists(gcBoundaryKeep),
                    $"keep={Directory.Exists(gcKeep)} recent={Directory.Exists(gcRecent)} boundaryKeep={Directory.Exists(gcBoundaryKeep)}");
                Check("孤儿 attempt GC：保留当前 pending 的 AttemptDir 与 ResultPath 所在目录（升级窗口内）",
                    Directory.Exists(gcPendingA) && Directory.Exists(gcPendingB) && UpdateService.IsUpdateInProgress(),
                    $"pendingA={Directory.Exists(gcPendingA)} pendingB={Directory.Exists(gcPendingB)} inProgress={UpdateService.IsUpdateInProgress()}");
                Check("孤儿 attempt GC：不删 attempts 根、根外目录/文件或根下非目录",
                    Directory.Exists(UpdateService.AttemptsDirectory) &&
                    Directory.Exists(gcOutside) && File.Exists(Path.Combine(gcOutside, "outside.txt")) &&
                    File.Exists(gcRootFile),
                    $"root={Directory.Exists(UpdateService.AttemptsDirectory)} outside={Directory.Exists(gcOutside)} rootFile={File.Exists(gcRootFile)}");
                Check("孤儿 attempt GC：单个目录被占用导致删除失败不抛出、其余候选继续，目录保留待下次清理",
                    Directory.Exists(gcLocked) && File.Exists(Path.Combine(gcLocked, "payload.txt")),
                    $"locked={Directory.Exists(gcLocked)} payload={File.Exists(Path.Combine(gcLocked, "payload.txt"))} removed={gcRemoved}");
                if (gcJunctionCreated)
                {
                    Check("孤儿 attempt GC：跳过 junction/符号链接，不跟随进入外部目标",
                        Directory.Exists(gcJunction) && Directory.Exists(gcJunctionTarget) &&
                        File.Exists(Path.Combine(gcJunctionTarget, "outside.txt")),
                        $"junction={Directory.Exists(gcJunction)} target={Directory.Exists(gcJunctionTarget)}");
                    try { Directory.Delete(gcJunction, false); } catch { }
                }

                var gcAfterUnlock = UpdateService.CleanupOrphanAttempts(gcRetention, gcKeep, gcNow);
                Check("孤儿 attempt GC：占用解除后失败目录可被后续清理",
                    gcAfterUnlock >= 1 && !Directory.Exists(gcLocked),
                    $"removed={gcAfterUnlock} locked={Directory.Exists(gcLocked)}");

                // 启动确认路径：TakePendingReport 会顺带 GC，但升级窗口内仍必须保留 pending 及其 attempt。
                var gcStartupOld = MakeGcDir("gc-startup-old", DateTime.Now.AddHours(-48));
                var gcStartupReport = UpdateService.TakePendingReport();
                Check("孤儿 attempt GC 启动入口：TakePendingReport 清理超龄孤儿，但保留窗口内 pending 与其 attempt",
                    gcStartupReport.Failure is null && gcStartupReport.Success is null &&
                    !Directory.Exists(gcStartupOld) && Directory.Exists(gcPendingA) && Directory.Exists(gcPendingB) &&
                    File.Exists(pendingPath) && UpdateService.IsUpdateInProgress(),
                    $"startupOld={Directory.Exists(gcStartupOld)} pendingA={Directory.Exists(gcPendingA)} pendingB={Directory.Exists(gcPendingB)} pending={File.Exists(pendingPath)}");

                // 异常输入不抛异常：keepDir 指向 attempts 外、负阈值（回落默认 24 小时）都只按安全边界处理。
                var gcInvalidKeepResult = UpdateService.CleanupOrphanAttempts(TimeSpan.FromHours(1), gcOutside, gcNow);
                var gcNegativeRetentionResult = UpdateService.CleanupOrphanAttempts(TimeSpan.FromSeconds(-5), gcOutside, gcNow);
                Check("孤儿 attempt GC：非法 keepDir/负数阈值不抛出且不误删受保护或新近目录",
                    gcInvalidKeepResult >= 0 && gcNegativeRetentionResult >= 0 &&
                    Directory.Exists(gcOutside) && Directory.Exists(gcRecent) &&
                    Directory.Exists(gcPendingA) && Directory.Exists(gcPendingB),
                    $"invalidKeep={gcInvalidKeepResult} negative={gcNegativeRetentionResult}");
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
