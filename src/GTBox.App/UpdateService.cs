using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using GTBox.Core;
using GTBox.Core.Updates;

namespace GTBox.App;

/// <summary>当前版本 / 更新清单地址 / 静默安装。</summary>
public static class UpdateService
{
    /// <summary>程序集版本（来自 csproj 的 &lt;Version&gt;）。</summary>
    public static Version CurrentVersion
    {
        get
        {
            var v = Assembly.GetEntryAssembly()?.GetName().Version;
            return v is null ? new Version(1, 0, 0, 0) : new Version(v.Major, v.Minor, Math.Max(v.Build, 0));
        }
    }

    public static string VersionText => "v" + CurrentVersion.ToString(3);

    public static string FeedUrl(AppSettings settings)
        => string.IsNullOrWhiteSpace(settings.UpdateFeedUrl)
            ? UpdateChecker.DefaultFeedUrl
            : settings.UpdateFeedUrl.Trim();

    /// <summary>是不是安装版（安装目录里有卸载器）。绿色版不自动静默安装。</summary>
    public static bool IsInstalled =>
        File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    /// <summary>下载目录：放在 data\updates 里，避免临时目录被拦。</summary>
    public static string DownloadDirectory => Path.Combine(AppPaths.DataDir, "updates");

    /// <summary>旧版本二进制备份目录名前缀；目录里同时放配置副本与 manifest.json。</summary>
    public const string BackupDirectoryPrefix = "pre-update-";
    public const string BackupManifestFileName = "manifest.json";
    /// <summary>带有效 manifest 的旧版本备份最多保留几份（按目录名/时间从新到旧）。</summary>
    public const int BackupRetentionCount = 3;

    /// <summary>可回滚的旧版本二进制（只备份安装目录顶层这两个文件；其余文件由安装包管理）。</summary>
    public static readonly string[] RollbackBinaryNames = { "GTBox.exe", "gtbox-cli.exe" };

    /// <summary>备份 manifest 里的一个文件条目；RelativePath 相对备份目录，使用正斜杠。</summary>
    public sealed class BackupFileEntry
    {
        public string RelativePath { get; set; } = "";
        public long Size { get; set; }
        public string Sha256 { get; set; } = "";
    }

    /// <summary>旧版本备份 manifest（schema=1）：时间、原版本、源目录与全部文件的大小/SHA-256。</summary>
    public sealed class BackupManifest
    {
        public int Schema { get; set; } = 1;
        public string Kind { get; set; } = "gtbox-pre-update";
        public string CreatedAt { get; set; } = "";
        public string FromVersion { get; set; } = "";
        public string SourceAppDir { get; set; } = "";
        public List<BackupFileEntry> Files { get; set; } = new();
    }

    /// <summary>通过完整性校验的备份候选；DirectoryPath 是 pre-update-* 目录。</summary>
    public sealed class BackupCandidate
    {
        public string DirectoryPath { get; init; } = "";
        public BackupManifest Manifest { get; init; } = new();
    }

    public static string BackupManifestPath(string backupDir) => Path.Combine(backupDir, BackupManifestFileName);

    /// <summary>计算文件 SHA-256（小写十六进制）；调用方负责处理 IO 异常。</summary>
    public static string ComputeFileSha256(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1024 * 128, FileOptions.SequentialScan);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    /// <summary>在 dataDir 下为给定时间创建唯一备份目录；同秒冲突时追加 -2、-3…，避免覆盖已有备份。</summary>
    public static string CreateBackupDirectory(string dataDir, DateTime now)
    {
        var stamp = now.ToString("yyyyMMdd-HHmmss");
        for (int i = 1; i <= 999; i++)
        {
            var name = i == 1 ? BackupDirectoryPrefix + stamp : BackupDirectoryPrefix + stamp + "-" + i;
            var dir = Path.Combine(dataDir, name);
            if (Directory.Exists(dir) || File.Exists(dir)) continue;
            Directory.CreateDirectory(dir);
            return dir;
        }
        throw new IOException("无法创建唯一的升级前备份目录（同名目录过多）");
    }

    /// <summary>
    /// 升级前把关键配置与当前安装目录的 GTBox.exe / gtbox-cli.exe 另存一份，
    /// 并写入带 SHA-256 的 manifest.json。返回备份目录；失败记录警告并返回 null（不阻断升级）。
    /// 重载参数供自测在隔离目录验证：dataDir=数据目录，appDir=当前安装目录，version=原版本。
    /// </summary>
    public static string? BackupBeforeUpdate() => BackupBeforeUpdate(AppPaths.DataDir, AppDirectory, CurrentVersion.ToString(3), DateTime.Now);

    /// <summary>没有生成可恢复备份（缺任一 EXE 或复制/写清单失败）时，升级脚本调用处必须明确记下的警告文案。</summary>
    public const string NoRecoverableBackupWarning =
        "未创建可恢复旧版本备份（缺少 GTBox.exe/gtbox-cli.exe 或备份写入失败）；本次升级仍继续，但升级后无法通过“恢复上次版本”回滚";

    /// <summary>
    /// RunInstaller 备份入口：调用 <see cref="BackupBeforeUpdate(string, string, string, DateTime)"/>，返回 null 时
    /// 额外通过 warn（默认 Log.Warn）记录明确的“未创建可恢复旧版本备份”提示；不阻断升级。warn 可注入以便自测。
    /// </summary>
    public static string? BackupBeforeUpdateOrWarn(string dataDir, string appDir, string version, DateTime now, Action<string>? warn = null)
    {
        var dir = BackupBeforeUpdate(dataDir, appDir, version, now);
        if (dir is null) (warn ?? Log.Warn)(NoRecoverableBackupWarning);
        return dir;
    }

    public static string? BackupBeforeUpdate(string dataDir, string appDir, string version, DateTime now)
    {
        string? dir = null;
        try
        {
            // 恢复会成对替换两个运行 EXE：缺任一文件都不能生成“可自动恢复”的完整备份。
            // 预检必须在创建备份目录之前；宁可不留可恢复备份，也不能让 manifest 看似有效却只含一份。
            var missingRollbackBinaries = RollbackBinaryNames
                .Where(exe => !File.Exists(Path.Combine(appDir, exe)))
                .ToList();
            if (missingRollbackBinaries.Count > 0)
            {
                Log.Warn("升级前备份：当前安装目录缺少 " + string.Join("、", missingRollbackBinaries) + "，无法成对备份程序文件，未创建可恢复旧版本备份（缺少 GTBox.exe/gtbox-cli.exe）");
                return null;
            }

            dir = CreateBackupDirectory(dataDir, now);
            var entries = new List<BackupFileEntry>();

            // 1) 关键配置（存在才备份，不改变原有行为）。
            foreach (var name in new[] { "settings.json", "library.json", "glossary.json" })
            {
                var src = Path.Combine(dataDir, name);
                if (!File.Exists(src)) continue;
                var dst = Path.Combine(dir, name);
                File.Copy(src, dst, overwrite: false);
                entries.Add(new BackupFileEntry { RelativePath = name, Size = new FileInfo(dst).Length, Sha256 = ComputeFileSha256(dst) });
            }

            // 2) 旧版本二进制：两个 EXE 必须都在且一并写入 manifest；任一消失都会抛错并由 catch 清理整个半成品目录。
            var binDir = Path.Combine(dir, "bin");
            foreach (var exe in RollbackBinaryNames)
            {
                var src = Path.Combine(appDir, exe);
                Directory.CreateDirectory(binDir);
                var dst = Path.Combine(binDir, exe);
                File.Copy(src, dst, overwrite: false);
                entries.Add(new BackupFileEntry { RelativePath = "bin/" + exe, Size = new FileInfo(dst).Length, Sha256 = ComputeFileSha256(dst) });
            }

            if (entries.Count == 0)
            {
                Directory.Delete(dir, true);
                Log.Warn("升级前备份：没有可备份的配置文件或程序文件，已跳过");
                return null;
            }

            if (!RollbackBinaryNames.All(exe => entries.Any(e => IsRollbackRelativePath(e.RelativePath, exe))))
                throw new IOException("升级前备份：未能同时记录 GTBox.exe 与 gtbox-cli.exe");

            var manifest = new BackupManifest
            {
                CreatedAt = now.ToString("O"),
                FromVersion = version ?? "",
                SourceAppDir = appDir ?? "",
                Files = entries
            };
            var manifestPath = BackupManifestPath(dir);
            var manifestTmp = manifestPath + ".tmp";
            File.WriteAllText(manifestTmp, JsonSerializer.Serialize(manifest, JsonOptions), new UTF8Encoding(false));
            File.Move(manifestTmp, manifestPath, true);

            // 3) 只轮转通过完整性校验的有效备份；损坏备份、旧的仅配置备份/无 manifest 目录不动，避免误删。
            try { PruneOldBackups(dataDir, BackupRetentionCount, dir); }
            catch (Exception ex) { Log.Warn("升级前备份轮转失败（不影响本次备份）：" + ex.Message); }

            Log.Info($"升级前已备份 {entries.Count} 个文件（原版本 v{version}）→ {dir}");
            return dir;
        }
        catch (Exception ex)
        {
            Log.Warn("升级前备份失败（不影响升级）：" + ex.Message);
            if (dir is not null)
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }
            return null;
        }
    }

    private static bool IsRollbackRelativePath(string? relativePath, string exeName)
        => string.Equals((relativePath ?? "").Replace('\\', '/'), "bin/" + exeName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 只轮转带 manifest.json 且通过 <see cref="TryValidateBackup"/> 的 pre-update-* 备份，按目录名从新到旧保留 keep 份
    /// （时间戳格式保证字典序=时间序）。无效/损坏备份以及无 manifest 的旧式目录不占保留名额、也不在这里删除，
    /// 避免坏备份把唯一可回滚的有效备份挤掉；循环内只调用校验，不反向调用本方法，无递归。
    /// 返回删除的目录数；单个目录删除失败只记警告，不抛出。
    /// </summary>
    public static int PruneOldBackups(string dataDir, int keep = BackupRetentionCount, string? protectedDir = null)
    {
        if (keep < 1) keep = 1;
        if (!Directory.Exists(dataDir)) return 0;
        var protectedFull = string.IsNullOrEmpty(protectedDir) ? null : Path.GetFullPath(protectedDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var dirs = Directory.GetDirectories(dataDir, BackupDirectoryPrefix + "*")
            .Where(d => File.Exists(BackupManifestPath(d)))
            .OrderByDescending(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase)
            .ToList();
        int validSeen = 0, deleted = 0;
        foreach (var d in dirs)
        {
            // 只有完整校验（manifest/schema/路径/大小/SHA-256/成对的可回滚 EXE）通过的备份才占保留名额。
            if (!TryValidateBackup(d, out _, out _)) continue;
            validSeen++;
            if (validSeen <= keep) continue;
            var full = Path.GetFullPath(d).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (protectedFull is not null && string.Equals(full, protectedFull, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                Directory.Delete(d, recursive: true);
                deleted++;
            }
            catch (Exception ex)
            {
                Log.Warn("清理旧升级备份失败：" + d + "：" + ex.Message);
            }
        }
        return deleted;
    }

    /// <summary>
    /// 校验备份目录：manifest 可解析、版本号合法、路径不越界、每个条目存在且大小/SHA-256 一致，
    /// 并且必须同时包含可用于回滚的 bin/GTBox.exe 与 bin/gtbox-cli.exe（成对替换，缺 CLI 的旧备份不可自动恢复）。
    /// </summary>
    public static bool TryValidateBackup(string backupDir, out BackupManifest? manifest, out string error)
    {
        manifest = null;
        error = "";
        try
        {
            if (string.IsNullOrWhiteSpace(backupDir) || !Directory.Exists(backupDir)) { error = "备份目录不存在"; return false; }
            var root = Path.GetFullPath(backupDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var manifestPath = BackupManifestPath(root);
            if (!File.Exists(manifestPath)) { error = "缺少备份清单 manifest.json"; return false; }
            BackupManifest? m;
            try { m = JsonSerializer.Deserialize<BackupManifest>(File.ReadAllText(manifestPath, Encoding.UTF8), JsonOptions); }
            catch (Exception ex) { error = "备份清单损坏：" + ex.Message; return false; }
            if (m is null || m.Schema != 1 || !string.Equals(m.Kind, "gtbox-pre-update", StringComparison.Ordinal)) { error = "备份清单格式或版本不受支持"; return false; }
            if (!DateTime.TryParse(m.CreatedAt, out _)) { error = "备份清单缺少有效时间"; return false; }
            if (!Version.TryParse(m.FromVersion, out var parsedVersion) || parsedVersion.Major < 0) { error = "备份清单缺少有效原版本号"; return false; }
            if (m.Files is null || m.Files.Count == 0) { error = "备份清单没有任何文件"; return false; }

            var rootWithSep = root + Path.DirectorySeparatorChar;
            bool hasMainExe = false;
            bool hasCliExe = false;
            foreach (var f in m.Files)
            {
                var rel = (f.RelativePath ?? "").Replace('\\', '/');
                if (rel.Length == 0 || rel.StartsWith('/') || rel.Contains(':') || rel.Split('/').Any(seg => seg is "" or "." or "..") || Path.IsPathRooted(rel))
                { error = "备份清单包含非法路径：" + f.RelativePath; return false; }
                var full = Path.GetFullPath(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)));
                if (!full.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase)) { error = "备份文件越出备份目录：" + f.RelativePath; return false; }
                if (!File.Exists(full)) { error = "备份文件缺失：" + f.RelativePath; return false; }
                var info = new FileInfo(full);
                if (info.Length != f.Size) { error = "备份文件大小不一致：" + f.RelativePath; return false; }
                if (string.IsNullOrWhiteSpace(f.Sha256) || f.Sha256.Length != 64) { error = "备份清单哈希无效：" + f.RelativePath; return false; }
                string actual;
                try { actual = ComputeFileSha256(full); }
                catch (Exception ex) { error = "备份文件无法读取：" + f.RelativePath + "（" + ex.Message + "）"; return false; }
                if (!string.Equals(actual, f.Sha256, StringComparison.OrdinalIgnoreCase))
                { error = "备份文件校验失败（已损坏或被修改）：" + f.RelativePath; return false; }
                if (IsRollbackRelativePath(rel, "GTBox.exe")) hasMainExe = true;
                if (IsRollbackRelativePath(rel, "gtbox-cli.exe")) hasCliExe = true;
            }
            if (!hasMainExe) { error = "备份中没有可回滚的 bin/GTBox.exe"; return false; }
            if (!hasCliExe) { error = "备份中没有可回滚的 bin/gtbox-cli.exe（必须与 GTBox.exe 成对备份）"; return false; }
            manifest = m;
            return true;
        }
        catch (Exception ex)
        {
            error = "校验备份失败：" + ex.Message;
            return false;
        }
    }

    /// <summary>在指定数据目录的 pre-update-* 中找最新且完整校验通过的旧版本备份；不启动任何恢复动作。</summary>
    public static BackupCandidate? FindLatestValidBackup(string? dataDir = null)
    {
        try
        {
            var root = dataDir ?? AppPaths.DataDir;
            if (!Directory.Exists(root)) return null;
            foreach (var dir in Directory.GetDirectories(root, BackupDirectoryPrefix + "*")
                         .OrderByDescending(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase))
            {
                if (TryValidateBackup(dir, out var manifest, out _) && manifest is not null)
                    return new BackupCandidate { DirectoryPath = dir, Manifest = manifest };
            }
        }
        catch (Exception ex)
        {
            Log.Warn("查找旧版本备份失败：" + ex.Message);
        }
        return null;
    }

    public static string RestoreScriptPath => Path.Combine(DownloadDirectory, "restore-last.cmd");
    public static string RestoreLauncherPath => Path.Combine(DownloadDirectory, "restore-last.vbs");
    public static string RestoreLogPath => Path.Combine(AppPaths.DataDir, "logs", "restore.log");
    public static string RestoreResultPath => Path.Combine(DownloadDirectory, "restore-result.txt");
    /// <summary>一次恢复结果待消费标记的文件名：与 restore-result.txt 同目录，存在才允许展示 restore-result.txt。</summary>
    public const string RestorePendingMarkerFileName = "restore-pending.flag";
    /// <summary>固定恢复结果对应的待消费标记：data\updates\restore-pending.flag。</summary>
    public static string RestorePendingMarkerPath => Path.Combine(DownloadDirectory, RestorePendingMarkerFileName);

    /// <summary>
    /// 当前程序所在目录（更新时要装回这里）。
    /// 注意：不能对 AppContext.BaseDirectory 再取 GetDirectoryName —— 那会得到**上一级**目录。
    /// v1.69.4 及以前就是这么错的：装到 H:\Game\Other\GTBox 的更新会跑到 H:\Game\Other。
    /// </summary>
    public static string ResolveAppDir(string baseDirectory)
        => Path.TrimEndingDirectorySeparator(baseDirectory);

    public static string AppDirectory => ResolveAppDir(AppContext.BaseDirectory);

    /// <summary>
    /// 静默运行安装包：写一个"更新脚本"并把安装交给它，自己随后退出。
    ///
    /// 这样做是因为：直接 <c>Process.Start(setup)</c> 后立刻 Shutdown，安装器要等本进程真正退出
    /// 才能替换 GTBox.exe；而 Inno 静默安装默认不会重新拉起程序（旧版 <c>[Run]</c> 带 skipifsilent），
    /// 于是表现为"更新完不自动启动 / 看起来没更新"。
    /// 现在由脚本负责：等本进程退出 → 静默安装（带日志）→ 检查退出码 → 重新启动 GTBox。
    /// </summary>
    /// <param name="attemptDir">
    /// 本次更新独占的 attempt 目录（由 <see cref="CreateAttemptDirectory"/> 创建）。
    /// 传入时 cmd/vbs/result 与 Setup 都放在该目录里；不传则沿用旧固定路径（兼容旧调用）。
    /// 调用方必须已持有跨进程更新锁 <see cref="UpdateRunLock"/>（MainViewModel.DownloadAndInstallAsync 负责）。
    /// </param>
    public static void RunInstaller(string setupPath, string targetVersion, string? attemptDir = null)
    {
        // 备份返回 null（缺 GTBox.exe/gtbox-cli.exe 或复制失败）时不再静默：调用处明确告警，仍不阻断升级。
        BackupBeforeUpdateOrWarn(AppPaths.DataDir, AppDirectory, CurrentVersion.ToString(3), DateTime.Now);
        var appDir = AppDirectory;
        var updatesDir = DownloadDirectory;
        Directory.CreateDirectory(updatesDir);
        Directory.CreateDirectory(Path.Combine(AppPaths.DataDir, "logs"));

        // 新流程：脚本与结果标记写进本次更新独占的 attempt 目录，不与其他实例共用固定文件名；
        // 只有旧调用不传 attemptDir（或路径不在 attempts 根下）时才回落 updates 根目录的旧固定路径。
        var attempt = NormalizeAttemptDir(attemptDir);
        if (attempt is not null) Directory.CreateDirectory(attempt);
        var scriptDir = attempt ?? updatesDir;
        var script = Path.Combine(scriptDir, "apply-update.cmd");
        var log = Path.Combine(AppPaths.DataDir, "logs", "update.log");
        var vbs = Path.Combine(scriptDir, "apply-update.vbs");
        var resultPath = attempt is not null ? Path.Combine(attempt, "update-result.txt") : UpdateResultPath;
        if (attempt is null)
        {
            try { if (File.Exists(resultPath)) File.Delete(resultPath); } catch { }
        }

        // 记下"正在升级到哪个版本"，下次启动用来确认升级是否真的成功
        var pending = new PendingUpdate
        {
            Version = targetVersion,
            SetupPath = setupPath,
            AppDir = appDir,
            StartedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds(),
            AttemptDir = attempt ?? "",
            ResultPath = resultPath
        };
        try
        {
            var pendingTmp = PendingPath + ".tmp";
            File.WriteAllText(pendingTmp, JsonSerializer.Serialize(pending, JsonOptions), new UTF8Encoding(false));
            File.Move(pendingTmp, PendingPath, true);
            File.WriteAllText(script, BuildUpdateScript(setupPath, targetVersion, appDir, log, Environment.ProcessId), new UTF8Encoding(false));
            // 用 wscript 跑 VBS 无窗口启动 cmd；WSH 按 ANSI/UTF-16 BOM 读脚本，不能用 UTF-8 无 BOM。
            // 必须写 UTF-16 LE + BOM，VBS 里的中文路径/环境变量赋值才不会被按 GBK 误解码。
            File.WriteAllText(vbs, BuildUpdateLauncherVbs(script, setupPath, appDir, log, resultPath, Environment.ProcessId), new UnicodeEncoding(false, true));
        }
        catch (Exception ex)
        {
            Log.Error("写更新脚本失败：" + ex.Message);
            ClearPending();
            TryDeleteOwnAttempt(attempt);
            throw new InvalidOperationException("写更新脚本失败：" + ex.Message, ex);
        }

        var psi = BuildLauncher(vbs);
        Process? launcher;
        try { launcher = Process.Start(psi); }
        catch (Exception ex)
        {
            Log.Error("更新脚本启动失败：" + ex.Message);
            ClearPending();
            TryDeleteOwnAttempt(attempt);
            throw new InvalidOperationException("更新脚本启动失败：" + ex.Message, ex);
        }
        if (launcher is null)
        {
            // 启动器没起来就说明这次升级不会发生，pending 留在磁盘上只会误导下次启动的"升级成功"判断
            Log.Error("更新脚本启动失败（wscript 没有启动），已取消本次升级");
            ClearPending();
            TryDeleteOwnAttempt(attempt);
            throw new InvalidOperationException("更新脚本启动失败");
        }
        Log.Info($"已安排更新脚本：{script}（目标 {targetVersion}，通过 wscript 隐藏窗口）");
    }

    /// <summary>生成"无窗口"启动器：wscript 用窗口样式 0 跑 cmd，用户看不到黑框。</summary>
    public static string BuildUpdateLauncherVbs(string scriptPath)
        => "Set sh = CreateObject(\"WScript.Shell\")\r\n" +
           "sh.Run \"cmd /c \"\"" + scriptPath + "\"\"\", 0, False\r\n";

    /// <summary>
    /// 通过进程级 Unicode 环境变量把路径交给 cmd 脚本，避免 UTF-8 批处理在中文路径/用户名下按 OEM 代码页乱码。
    /// VBS 本身由 wscript 按 Unicode 读取；保留与单参数版本相同的隐藏启动方式。
    /// </summary>
    public static string BuildUpdateLauncherVbs(string scriptPath, string setupPath, string appDir, string logPath, string resultPath, int? currentPid = null)
    {
        static string Q(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
        var sb = new StringBuilder();
        sb.Append("Set sh = CreateObject(\"WScript.Shell\")\r\n" +
               "Set env = sh.Environment(\"Process\")\r\n" +
               "env(\"GTBOX_UPD_SETUP\") = " + Q(setupPath) + "\r\n" +
               "env(\"GTBOX_UPD_APP\") = " + Q(appDir) + "\r\n" +
               "env(\"GTBOX_UPD_LOG\") = " + Q(logPath) + "\r\n" +
               "env(\"GTBOX_UPD_RESULT\") = " + Q(resultPath) + "\r\n");
        // 当前 PID 只用于精准等待发起更新的那个进程；不传则脚本退回只按安装目录路径等待（兼容旧调用）。
        if (currentPid is > 0) sb.Append("env(\"GTBOX_UPD_PID\") = " + Q(currentPid.Value.ToString()) + "\r\n");
        sb.Append("sh.Run \"cmd /c \"\"" + scriptPath + "\"\"\", 0, False\r\n");
        return sb.ToString();
    }

    /// <summary>wscript.exe 是 GUI 子系统程序，启动它本身不会弹控制台窗口。</summary>
    public static ProcessStartInfo BuildLauncher(string vbsPath)
        => new("wscript.exe", $"//nologo \"{vbsPath}\"")
        {
            UseShellExecute = true,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };

    /// <summary>更新脚本等待目标进程退出的默认上限（秒）；1.85.20 之前写死为 300。</summary>
    public const int UpdateWaitTimeoutSeconds = 300;

    /// <summary>恢复脚本等待目标进程退出的默认上限（秒）；1.85.20 之前写死为 120。</summary>
    public const int RestoreWaitTimeoutSeconds = 120;

    /// <summary>
    /// 只等待“本安装目录”的 GTBox.exe 退出（同时覆盖调用方当前 PID），不等待其他安装目录的同名进程。
    ///
    /// 路径与 PID 全部经进程环境变量传入，命令文本本身固定且纯 ASCII：不拼接任何路径，不经过 cmd 的
    /// 二次解析，也不存在单引号/百分号/引号注入；中文、空格、&amp;、括号等路径原样保留。
    /// 返回码约定：0 = 目标进程（当前 PID 或目标路径上的 GTBox.exe）已全部退出；10 = 超时；
    /// 其他/异常 = PowerShell 或 CIM 不可用，由 cmd 侧决定仅等当前 PID 的降级路径。
    /// -Get-Process 检查当前 PID 时要求进程名仍是 GTBox，避免 PID 被复用后误等无关进程；
    /// -Win32_Process.ExecutablePath 为空（无权限读取的进程）时不会把它当作目标目录实例，不会退化成全机等待。
    /// </summary>
    private const string WaitForTargetProcessPowerShell =
        "$ErrorActionPreference='Stop'; " +
        "$target=[System.IO.Path]::GetFullPath($env:GTBOX_WAIT_TARGET); " +
        "$pid0=0; [void][int]::TryParse($env:GTBOX_WAIT_PID,[ref]$pid0); " +
        "$secs=0; [void][int]::TryParse($env:GTBOX_WAIT_SECONDS,[ref]$secs); " +
        "if($secs -le 0){$secs=120}; " +
        "$deadline=(Get-Date).AddSeconds($secs); " +
        "while($true){ " +
        "$alive=$false; " +
        "if($pid0 -gt 0){ $p=Get-Process -Id $pid0 -ErrorAction SilentlyContinue; if($p -and ($p.ProcessName -ieq 'GTBox')){ $alive=$true } }; " +
        "if(-not $alive){ $hits=@(Get-CimInstance Win32_Process -Filter 'Name=''GTBox.exe''' -ErrorAction Stop | Where-Object { $_.ExecutablePath -and ($_.ExecutablePath -ieq $target) }); if($hits.Count -gt 0){ $alive=$true } }; " +
        "if(-not $alive){ exit 0 }; " +
        "if((Get-Date) -ge $deadline){ exit 10 }; " +
        "Start-Sleep -Milliseconds 500 " +
        "}";

    /// <summary>
    /// 生成更新脚本：等本安装目录的 GTBox 退出 → 静默安装（带日志）→ 重新启动。
    /// 单独拆出来是为了能在自测里检查脚本内容，不用真的跑安装。
    /// </summary>
    /// <param name="currentPid">
    /// 本次更新发起进程 PID（<see cref="RunInstaller"/> 传 <see cref="Environment.ProcessId"/>）。脚本会先等它退出，
    /// 再针对 <paramref name="appDir"/>\GTBox.exe 的完整路径等待同目录其他实例；不传则只按路径等待（兼容旧调用）。
    /// </param>
    /// <param name="timeoutSeconds">等待上限（秒），默认 300；仅自测会用较小值验证超时标记。</param>
    public static string BuildUpdateScript(string setupPath, string targetVersion, string appDir, string logPath, int? currentPid = null, int timeoutSeconds = UpdateWaitTimeoutSeconds)
    {
        // 兼容直接运行脚本的调试：ASCII 路径作为 fallback；正常由 VBS 通过 Unicode 环境变量覆盖（支持中文路径）。
        static string Ascii(string s) => s.All(c => c < 128) ? s : "";
        if (timeoutSeconds <= 0) timeoutSeconds = UpdateWaitTimeoutSeconds;
        var resultPath = Path.Combine(Path.GetDirectoryName(logPath) ?? "", "..", "updates", "update-result.txt");
        // 常量 PowerShell 片段经插值占位符写入，片段自身的 { } 不会被 C# 当成插值。
        var waitCommand = WaitForTargetProcessPowerShell;
        // 直接调试脚本时可能没有经过 VBS 的进程环境：把生成脚本时的当前 PID 作为兜底（生产由 GTBOX_UPD_PID 覆盖，值相同）。
        var pidFallback = currentPid is > 0 ? $"if not defined WAIT_PID set \"WAIT_PID={currentPid.Value}\"" : "";
        return $"""
@echo off
setlocal EnableExtensions DisableDelayedExpansion
set "LOG=%GTBOX_UPD_LOG%"
set "SETUP=%GTBOX_UPD_SETUP%"
set "APP=%GTBOX_UPD_APP%"
set "RESULT=%GTBOX_UPD_RESULT%"
if not defined LOG set "LOG={Ascii(logPath)}"
if not defined SETUP set "SETUP={Ascii(setupPath)}"
if not defined APP set "APP={Ascii(appDir)}"
if not defined RESULT set "RESULT={Ascii(resultPath)}"
set "WAIT_PID=%GTBOX_UPD_PID%"
{pidFallback}
set "WAIT_SECONDS={timeoutSeconds}"
set "GTBOX_WAIT_TARGET=%APP%\GTBox.exe"
set "GTBOX_WAIT_PID=%WAIT_PID%"
set "GTBOX_WAIT_SECONDS=%WAIT_SECONDS%"
echo [%date% %time%] waiting for GTBox to exit (install dir only: "%APP%\GTBox.exe"; pid=%WAIT_PID%) >> "%LOG%"
powershell.exe -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -Command "{waitCommand}" 2>>"%LOG%"
set "WAIT_RC=%ERRORLEVEL%"
if "%WAIT_RC%"=="0" goto app_exited
if "%WAIT_RC%"=="10" goto wait_timeout
echo [%date% %time%] WARN: path-aware wait unavailable (rc=%WAIT_RC%), falling back to current PID only >> "%LOG%"
if not defined WAIT_PID goto app_exited
set TRIES=0
:waitpid
tasklist /FI "PID eq %WAIT_PID%" /FO CSV /NH 2>nul | find /I "GTBox.exe" >nul
if errorlevel 1 goto app_exited
set /a TRIES+=1
if %TRIES% GEQ %WAIT_SECONDS% goto wait_timeout
timeout /t 1 /nobreak >nul
goto waitpid
:app_exited
echo [%date% %time%] target GTBox exited, installing {targetVersion} >> "%LOG%"
"%SETUP%" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /FORCECLOSEAPPLICATIONS /DIR="%APP%" /LOG="%LOG%.install.log"
set "RC=%ERRORLEVEL%"
echo [%date% %time%] installer exit code %RC% >> "%LOG%"
if "%RC%"=="0" (
  timeout /t 2 /nobreak >nul
  if exist "%APP%\GTBox.exe" (
    echo OK>"%RESULT%"
    echo [%date% %time%] relaunching GTBox >> "%LOG%"
    start "" "%APP%\GTBox.exe"
  ) else (
    echo FAIL_NOBINARY>"%RESULT%"
    echo [%date% %time%] GTBox.exe not found in "%APP%" >> "%LOG%"
  )
) else (
  echo FAIL %RC% >"%RESULT%"
  echo [%date% %time%] installer failed, still restarting existing GTBox if present >> "%LOG%"
  timeout /t 2 /nobreak >nul
  if exist "%APP%\GTBox.exe" start "" "%APP%\GTBox.exe"
)
endlocal
exit /b 0
:wait_timeout
echo [%date% %time%] FAIL_TIMEOUT: waited %WAIT_SECONDS%s for GTBox in "%APP%" to exit, abort update >> "%LOG%"
echo FAIL_TIMEOUT>"%RESULT%"
exit /b 1
""";
    }

    /// <summary>
    /// 生成“恢复上次版本”的隐藏启动器：通过进程级 Unicode 环境变量传路径（兼容中文路径），
    /// 恢复脚本自身只含 ASCII。沿用 wscript 隐藏 cmd 的无窗口模式。
    /// </summary>
    public static string BuildRestoreLauncherVbs(string scriptPath, string backupDir, string appDir, string logPath, string resultPath, int? currentPid = null)
    {
        static string Q(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
        var sb = new StringBuilder();
        sb.Append("Set sh = CreateObject(\"WScript.Shell\")\r\n" +
               "Set env = sh.Environment(\"Process\")\r\n" +
               "env(\"GTBOX_RESTORE_BACKUP\") = " + Q(backupDir) + "\r\n" +
               "env(\"GTBOX_RESTORE_APP\") = " + Q(appDir) + "\r\n" +
               "env(\"GTBOX_RESTORE_LOG\") = " + Q(logPath) + "\r\n" +
               "env(\"GTBOX_RESTORE_RESULT\") = " + Q(resultPath) + "\r\n");
        // 当前 PID 用于精准等待发起恢复的进程；不传则脚本只按安装目录路径等待（兼容旧调用）。
        if (currentPid is > 0) sb.Append("env(\"GTBOX_RESTORE_PID\") = " + Q(currentPid.Value.ToString()) + "\r\n");
        sb.Append("sh.Run \"cmd /c \"\"" + scriptPath + "\"\"\", 0, False\r\n");
        return sb.ToString();
    }

    /// <summary>
    /// 生成实际恢复脚本（纯 ASCII，路径经环境变量传入）：预校验备份源哈希 → 等 GTBox 退出 →
    /// 把旧版两个 EXE 暂存到 *.gtbox-restore 并验大小/哈希 → 把当前两个 EXE 备份到 *.gtbox-current →
    /// 成对替换并验目标大小/哈希；替换或校验失败时只回滚已替换的文件并写 FAIL_REPLACE/FAIL_VERIFY，
    /// 回滚失败写 FAIL_ROLLBACK 并保留 *.gtbox-current 证据。预检失败不改动现有文件，日志写入 restore.log。
    /// 单独拆出便于自测检查内容，不真的执行复制。
    /// </summary>
    /// <param name="currentPid">发起恢复的当前进程 PID（<see cref="TryScheduleRestoreLastBackup"/> 传 <see cref="Environment.ProcessId"/>）；不传则仅按路径等待。</param>
    /// <param name="timeoutSeconds">等待上限（秒），默认 120；仅自测会用较小值验证超时标记。</param>
    public static string BuildRestoreScript(string backupDir, string appDir, string logPath, string resultPath, BackupManifest manifest, int? currentPid = null, int timeoutSeconds = RestoreWaitTimeoutSeconds)
    {
        static string Ascii(string s) => s.All(c => c < 128) ? s : "";
        if (timeoutSeconds <= 0) timeoutSeconds = RestoreWaitTimeoutSeconds;
        var version = new string((manifest.FromVersion ?? "").Where(c => char.IsDigit(c) || c == '.').ToArray());
        if (version.Length == 0) version = "unknown";

        // 固定顺序：先主程序再 CLI；两者必须成对出现在 manifest 中，哈希必须是 64 位十六进制、大小非负。
        var files = new List<BackupFileEntry>();
        foreach (var exe in RollbackBinaryNames)
        {
            var entry = manifest.Files?.FirstOrDefault(f => IsRollbackRelativePath(f.RelativePath, exe));
            if (entry is null)
                throw new InvalidDataException("恢复清单缺少 " + exe + "（必须成对恢复 GTBox.exe 与 gtbox-cli.exe）");
            if (string.IsNullOrWhiteSpace(entry.Sha256) || entry.Sha256.Length != 64 || !entry.Sha256.All(Uri.IsHexDigit))
                throw new InvalidDataException("恢复清单哈希无效：" + exe);
            if (entry.Size < 0)
                throw new InvalidDataException("恢复清单大小无效：" + exe);
            files.Add(entry);
        }

        var sb = new StringBuilder();
        void AppendDeleteTemps(string suffix)
        {
            foreach (var exe in RollbackBinaryNames)
                sb.AppendLine($"del /F /Q \"%APP%\\{exe}{suffix}\" >nul 2>nul");
        }
        // 每次写出 restore-result.txt 的同一时刻写/刷新 restore-pending.flag（内容含目标版本与时间）：
        // 新进程只展示带本次标记的结果；脚本被直接执行（不经过 TrySchedule）也能一次性展示。
        void AppendResult(string resultLine)
        {
            sb.AppendLine(resultLine);
            sb.AppendLine($"echo v{version} %date% %time%>\"%MARKER%\"");
        }

        sb.AppendLine("@echo off");
        sb.AppendLine("setlocal EnableExtensions DisableDelayedExpansion");
        sb.AppendLine("set \"BACKUP=%GTBOX_RESTORE_BACKUP%\"");
        sb.AppendLine("set \"APP=%GTBOX_RESTORE_APP%\"");
        sb.AppendLine("set \"LOG=%GTBOX_RESTORE_LOG%\"");
        sb.AppendLine("set \"RESULT=%GTBOX_RESTORE_RESULT%\"");
        sb.AppendLine("if not defined BACKUP set \"BACKUP=" + Ascii(backupDir) + "\"");
        sb.AppendLine("if not defined APP set \"APP=" + Ascii(appDir) + "\"");
        sb.AppendLine("if not defined LOG set \"LOG=" + Ascii(logPath) + "\"");
        sb.AppendLine("if not defined RESULT set \"RESULT=" + Ascii(resultPath) + "\"");
        // 标记路径从 RESULT（运行期环境变量或 ASCII 回落值）动态取同目录，避免把中文路径写进纯 ASCII 脚本。
        sb.AppendLine("for %%I in (\"%RESULT%\") do set \"MARKER=%%~dpI" + RestorePendingMarkerFileName + "\"");
        sb.AppendLine("if not defined MARKER set \"MARKER=" + RestorePendingMarkerFileName + "\"");
        sb.AppendLine($"echo [%date% %time%] restore requested: v{version} >> \"%LOG%\"");
        // 恢复前置条件：只要求当前 GTBox.exe 存在（GUI 缺失无法安全替换/重启）；当前 CLI 允许缺失（被删或被杀软隔离），
        // 先记录 HAD_CURRENT_CLI=1/0，缺失时跳过“备份当前 CLI / fc 校验”，回滚时只恢复实际替换过的文件。
        // 备份源两个都必须存在且哈希匹配（只读预检，不触碰目标）。
        sb.AppendLine("set \"HAD_CURRENT_CLI=0\"");
        sb.AppendLine("if exist \"%APP%\\gtbox-cli.exe\" set \"HAD_CURRENT_CLI=1\"");
        sb.AppendLine("if not exist \"%APP%\\GTBox.exe\" goto app_missing");
        sb.AppendLine("if not exist \"%BACKUP%\\bin\\GTBox.exe\" goto backup_missing");
        sb.AppendLine("if not exist \"%BACKUP%\\bin\\gtbox-cli.exe\" goto backup_missing");

        // 1) 替换前先校验备份源，防止拿损坏的备份做“恢复”。
        foreach (var f in files)
        {
            var name = Path.GetFileName(f.RelativePath.Replace('\\', '/'));
            sb.AppendLine($"certutil -hashfile \"%BACKUP%\\bin\\{name}\" SHA256 | findstr /I /C:\"{f.Sha256}\" >nul");
            sb.AppendLine("if errorlevel 1 goto source_bad");
        }

        // 2) 只等本安装目录的 GTBox.exe 退出：先等发起恢复的当前 PID，再按完整路径过滤同目录的其他实例；
        //    其他安装目录的同名进程不参与等待（旧实现按进程名 tasklist 会等全机，恢复会被外部实例阻塞）。
        //    CLI 不在这里等待：若它仍占用目标文件，后续替换会失败并回滚已替换的 GUI，不会留下新旧混搭。
        sb.AppendLine("set \"WAIT_PID=%GTBOX_RESTORE_PID%\"");
        if (currentPid is > 0) sb.AppendLine("if not defined WAIT_PID set \"WAIT_PID=" + currentPid.Value.ToString() + "\"");
        sb.AppendLine("set \"WAIT_SECONDS=" + timeoutSeconds + "\"");
        sb.AppendLine("set \"GTBOX_WAIT_TARGET=%APP%\\GTBox.exe\"");
        sb.AppendLine("set \"GTBOX_WAIT_PID=%WAIT_PID%\"");
        sb.AppendLine("set \"GTBOX_WAIT_SECONDS=%WAIT_SECONDS%\"");
        sb.AppendLine("echo [%date% %time%] waiting for GTBox to exit (install dir only: \"%APP%\\GTBox.exe\"; pid=%WAIT_PID%) >> \"%LOG%\"");
        sb.AppendLine("powershell.exe -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + WaitForTargetProcessPowerShell + "\" 2>>\"%LOG%\"");
        sb.AppendLine("set \"WAIT_RC=%ERRORLEVEL%\"");
        sb.AppendLine("if \"%WAIT_RC%\"==\"0\" goto app_exited");
        sb.AppendLine("if \"%WAIT_RC%\"==\"10\" goto timeout");
        sb.AppendLine("echo [%date% %time%] WARN: path-aware wait unavailable (rc=%WAIT_RC%), falling back to current PID only >> \"%LOG%\"");
        sb.AppendLine("if not defined WAIT_PID goto app_exited");
        sb.AppendLine("set TRIES=0");
        sb.AppendLine(":waitpid");
        sb.AppendLine("tasklist /FI \"PID eq %WAIT_PID%\" /FO CSV /NH 2>nul | find /I \"GTBox.exe\" >nul");
        sb.AppendLine("if errorlevel 1 goto app_exited");
        sb.AppendLine("set /a TRIES+=1");
        sb.AppendLine("if %TRIES% GEQ %WAIT_SECONDS% goto timeout");
        sb.AppendLine("timeout /t 1 /nobreak >nul");
        sb.AppendLine("goto waitpid");
        sb.AppendLine(":app_exited");

        // 3) 先把旧版本两个 EXE 复制到同目录 *.gtbox-restore，并逐个校验大小与 SHA-256；任一失败都还没动现有 exe。
        sb.AppendLine($"echo [%date% %time%] staging v{version} binaries >> \"%LOG%\"");
        foreach (var f in files)
        {
            var name = Path.GetFileName(f.RelativePath.Replace('\\', '/'));
            var sizeText = f.Size.ToString(System.Globalization.CultureInfo.InvariantCulture);
            sb.AppendLine($"if exist \"%APP%\\{name}.gtbox-restore\" del /F /Q \"%APP%\\{name}.gtbox-restore\" >nul 2>nul");
            sb.AppendLine($"copy /Y /B \"%BACKUP%\\bin\\{name}\" \"%APP%\\{name}.gtbox-restore\" >nul");
            sb.AppendLine("if errorlevel 1 goto stage_fail");
            sb.AppendLine("set \"STAGED_SIZE=\"");
            sb.AppendLine($"for %%I in (\"%APP%\\{name}.gtbox-restore\") do set \"STAGED_SIZE=%%~zI\"");
            sb.AppendLine($"if not \"%STAGED_SIZE%\"==\"{sizeText}\" goto stage_verify_fail");
            sb.AppendLine($"certutil -hashfile \"%APP%\\{name}.gtbox-restore\" SHA256 | findstr /I /C:\"{f.Sha256}\" >nul");
            sb.AppendLine("if errorlevel 1 goto stage_verify_fail");
        }

        // 4) 替换前把当前版本中原本存在的 EXE 备份到 *.gtbox-current，并用逐字节比较确认回退副本与当前目标完全一致；
        //    原本没有 CLI（HAD_CURRENT_CLI=0）时跳过 CLI 的回退副本与 fc。
        sb.AppendLine($"echo [%date% %time%] backing up current binaries >> \"%LOG%\"");
        var currentBackupIndex = 0;
        foreach (var exe in RollbackBinaryNames)
        {
            currentBackupIndex++;
            sb.AppendLine($"if exist \"%APP%\\{exe}.gtbox-current\" del /F /Q \"%APP%\\{exe}.gtbox-current\" >nul 2>nul");
            if (!string.Equals(exe, "GTBox.exe", StringComparison.OrdinalIgnoreCase))
                sb.AppendLine($"if \"%HAD_CURRENT_CLI%\"==\"0\" goto current_backup_skip_{currentBackupIndex}");
            sb.AppendLine($"copy /Y /B \"%APP%\\{exe}\" \"%APP%\\{exe}.gtbox-current\" >nul");
            sb.AppendLine("if errorlevel 1 goto current_backup_fail");
            sb.AppendLine($"fc /B \"%APP%\\{exe}\" \"%APP%\\{exe}.gtbox-current\" >nul");
            sb.AppendLine("if errorlevel 1 goto current_backup_fail");
            if (!string.Equals(exe, "GTBox.exe", StringComparison.OrdinalIgnoreCase))
                sb.AppendLine($":current_backup_skip_{currentBackupIndex}");
        }

        // 5) 成对替换并记录每个文件是否已真正 move 成功；后续任一失败只回滚已经替换的文件。
        sb.AppendLine("set \"REPLACED_GTBOX=0\"");
        sb.AppendLine("set \"REPLACED_CLI=0\"");
        sb.AppendLine($"echo [%date% %time%] replacing installed binaries with v{version} >> \"%LOG%\"");
        sb.AppendLine("move /Y \"%APP%\\GTBox.exe.gtbox-restore\" \"%APP%\\GTBox.exe\" >nul");
        sb.AppendLine("if errorlevel 1 goto replace_fail");
        sb.AppendLine("set \"REPLACED_GTBOX=1\"");
        sb.AppendLine("move /Y \"%APP%\\gtbox-cli.exe.gtbox-restore\" \"%APP%\\gtbox-cli.exe\" >nul");
        sb.AppendLine("if errorlevel 1 goto replace_fail");
        sb.AppendLine("set \"REPLACED_CLI=1\"");

        // 6) 替换后再校验两个目标的大小与 SHA-256；任一不匹配同样回滚，不写 OK。
        foreach (var f in files)
        {
            var name = Path.GetFileName(f.RelativePath.Replace('\\', '/'));
            var sizeText = f.Size.ToString(System.Globalization.CultureInfo.InvariantCulture);
            sb.AppendLine("set \"TARGET_SIZE=\"");
            sb.AppendLine($"for %%I in (\"%APP%\\{name}\") do set \"TARGET_SIZE=%%~zI\"");
            sb.AppendLine($"if not \"%TARGET_SIZE%\"==\"{sizeText}\" goto verify_fail");
            sb.AppendLine($"certutil -hashfile \"%APP%\\{name}\" SHA256 | findstr /I /C:\"{f.Sha256}\" >nul");
            sb.AppendLine("if errorlevel 1 goto verify_fail");
        }

        // 7) 成功：写 OK、清理当前版本回退副本与暂存文件、重启旧版本主程序。
        sb.AppendLine($"echo [%date% %time%] restored to v{version}, relaunching GTBox >> \"%LOG%\"");
        AppendResult($"echo OK v{version}>\"%RESULT%\"");
        AppendDeleteTemps(".gtbox-restore");
        AppendDeleteTemps(".gtbox-current");
        sb.AppendLine("start \"\" \"%APP%\\GTBox.exe\"");
        sb.AppendLine("exit /b 0");

        // ── 预检/暂存/当前版本备份失败：尚未替换任何目标，只清理临时副本并重启当前版本 ──
        sb.AppendLine(":backup_missing");
        sb.AppendLine("echo [%date% %time%] FAIL_MISSING: backup binary missing, nothing changed >> \"%LOG%\"");
        AppendResult("echo FAIL_MISSING>\"%RESULT%\"");
        sb.AppendLine("goto relaunch_current");
        sb.AppendLine(":source_bad");
        sb.AppendLine("echo [%date% %time%] FAIL_SOURCE_HASH: backup binary checksum mismatch, nothing changed >> \"%LOG%\"");
        AppendResult("echo FAIL_SOURCE_HASH>\"%RESULT%\"");
        sb.AppendLine("goto relaunch_current");
        sb.AppendLine(":app_missing");
        sb.AppendLine("echo [%date% %time%] FAIL_APP_MISSING: current GTBox.exe not found, nothing changed >> \"%LOG%\"");
        AppendResult("echo FAIL_APP_MISSING>\"%RESULT%\"");
        sb.AppendLine("goto relaunch_current");
        sb.AppendLine(":timeout");
        sb.AppendLine("echo [%date% %time%] FAIL_TIMEOUT: GTBox in install dir still running after %WAIT_SECONDS%s, nothing changed >> \"%LOG%\"");
        AppendResult("echo FAIL_TIMEOUT>\"%RESULT%\"");
        sb.AppendLine("exit /b 1");
        sb.AppendLine(":stage_fail");
        sb.AppendLine("echo [%date% %time%] FAIL_STAGE: staging backup copy failed, nothing replaced >> \"%LOG%\"");
        AppendDeleteTemps(".gtbox-restore");
        AppendResult("echo FAIL_STAGE>\"%RESULT%\"");
        sb.AppendLine("goto relaunch_current");
        sb.AppendLine(":stage_verify_fail");
        sb.AppendLine("echo [%date% %time%] FAIL_STAGE_VERIFY: staged backup size or checksum mismatch, nothing replaced >> \"%LOG%\"");
        AppendDeleteTemps(".gtbox-restore");
        AppendResult("echo FAIL_STAGE_VERIFY>\"%RESULT%\"");
        sb.AppendLine("goto relaunch_current");
        sb.AppendLine(":current_backup_fail");
        sb.AppendLine("echo [%date% %time%] FAIL_CURRENT_BACKUP: could not back up current binaries, nothing replaced >> \"%LOG%\"");
        AppendDeleteTemps(".gtbox-restore");
        AppendDeleteTemps(".gtbox-current");
        AppendResult("echo FAIL_CURRENT_BACKUP>\"%RESULT%\"");
        sb.AppendLine("goto relaunch_current");

        // ── 替换或最终校验失败：进入事务回滚，只把已经替换的文件从当前版本副本恢复 ──
        sb.AppendLine(":replace_fail");
        sb.AppendLine("set \"FAIL_CODE=FAIL_REPLACE\"");
        sb.AppendLine("echo [%date% %time%] FAIL_REPLACE: replacing installed binary failed, rolling back replaced files >> \"%LOG%\"");
        sb.AppendLine("goto rollback");
        sb.AppendLine(":verify_fail");
        sb.AppendLine("set \"FAIL_CODE=FAIL_VERIFY\"");
        sb.AppendLine("echo [%date% %time%] FAIL_VERIFY: restored binary size or checksum mismatch, rolling back >> \"%LOG%\"");
        sb.AppendLine("goto rollback");

        sb.AppendLine(":rollback");
        sb.AppendLine("set \"ROLLBACK_FAILED=0\"");
        sb.AppendLine("if not \"%REPLACED_GTBOX%\"==\"1\" goto rollback_cli");
        sb.AppendLine("set \"ROLLBACK_TRY=0\"");
        sb.AppendLine(":rollback_gui_retry");
        sb.AppendLine("set /a ROLLBACK_TRY+=1");
        sb.AppendLine("copy /Y /B \"%APP%\\GTBox.exe.gtbox-current\" \"%APP%\\GTBox.exe\" >nul");
        sb.AppendLine("if errorlevel 1 goto rollback_gui_retry_wait");
        sb.AppendLine("fc /B \"%APP%\\GTBox.exe.gtbox-current\" \"%APP%\\GTBox.exe\" >nul");
        sb.AppendLine("if not errorlevel 1 goto rollback_gui_ok");
        sb.AppendLine(":rollback_gui_retry_wait");
        sb.AppendLine("if %ROLLBACK_TRY% GEQ 3 goto rollback_gui_failed");
        sb.AppendLine("timeout /t 1 /nobreak >nul");
        sb.AppendLine("goto rollback_gui_retry");
        sb.AppendLine(":rollback_gui_ok");
        sb.AppendLine("echo [%date% %time%] rollback restored GTBox.exe from .gtbox-current >> \"%LOG%\"");
        sb.AppendLine("goto rollback_cli");
        sb.AppendLine(":rollback_gui_failed");
        sb.AppendLine("set \"ROLLBACK_FAILED=1\"");
        sb.AppendLine("echo [%date% %time%] FAIL_ROLLBACK: could not restore GTBox.exe from .gtbox-current >> \"%LOG%\"");
        sb.AppendLine(":rollback_cli");
        sb.AppendLine("if not \"%REPLACED_CLI%\"==\"1\" goto rollback_done");
        // 原本没有 CLI：新放入的 CLI 必须删除，回滚后才与恢复前“只有 GTBox.exe”的状态一致。
        sb.AppendLine("if \"%HAD_CURRENT_CLI%\"==\"1\" goto rollback_cli_restore");
        sb.AppendLine("del /F /Q \"%APP%\\gtbox-cli.exe\" >nul 2>nul");
        sb.AppendLine("if exist \"%APP%\\gtbox-cli.exe\" goto rollback_cli_remove_failed");
        sb.AppendLine("echo [%date% %time%] rollback removed newly placed gtbox-cli.exe (none existed before) >> \"%LOG%\"");
        sb.AppendLine("goto rollback_done");
        sb.AppendLine(":rollback_cli_remove_failed");
        sb.AppendLine("set \"ROLLBACK_FAILED=1\"");
        sb.AppendLine("echo [%date% %time%] FAIL_ROLLBACK: could not remove newly placed gtbox-cli.exe >> \"%LOG%\"");
        sb.AppendLine("goto rollback_done");
        sb.AppendLine(":rollback_cli_restore");
        sb.AppendLine("set \"ROLLBACK_TRY=0\"");
        sb.AppendLine(":rollback_cli_retry");
        sb.AppendLine("set /a ROLLBACK_TRY+=1");
        sb.AppendLine("copy /Y /B \"%APP%\\gtbox-cli.exe.gtbox-current\" \"%APP%\\gtbox-cli.exe\" >nul");
        sb.AppendLine("if errorlevel 1 goto rollback_cli_retry_wait");
        sb.AppendLine("fc /B \"%APP%\\gtbox-cli.exe.gtbox-current\" \"%APP%\\gtbox-cli.exe\" >nul");
        sb.AppendLine("if not errorlevel 1 goto rollback_cli_ok");
        sb.AppendLine(":rollback_cli_retry_wait");
        sb.AppendLine("if %ROLLBACK_TRY% GEQ 3 goto rollback_cli_failed");
        sb.AppendLine("timeout /t 1 /nobreak >nul");
        sb.AppendLine("goto rollback_cli_retry");
        sb.AppendLine(":rollback_cli_ok");
        sb.AppendLine("echo [%date% %time%] rollback restored gtbox-cli.exe from .gtbox-current >> \"%LOG%\"");
        sb.AppendLine("goto rollback_done");
        sb.AppendLine(":rollback_cli_failed");
        sb.AppendLine("set \"ROLLBACK_FAILED=1\"");
        sb.AppendLine("echo [%date% %time%] FAIL_ROLLBACK: could not restore gtbox-cli.exe from .gtbox-current >> \"%LOG%\"");
        sb.AppendLine(":rollback_done");
        sb.AppendLine("if not \"%ROLLBACK_FAILED%\"==\"0\" goto rollback_failed");
        sb.AppendLine("echo [%date% %time%] rollback complete, current binaries restored >> \"%LOG%\"");
        AppendResult("echo %FAIL_CODE%>\"%RESULT%\"");
        AppendDeleteTemps(".gtbox-restore");
        AppendDeleteTemps(".gtbox-current");
        sb.AppendLine("goto relaunch_current");
        sb.AppendLine(":rollback_failed");
        sb.AppendLine("echo [%date% %time%] FAIL_ROLLBACK: rollback incomplete for %FAIL_CODE%, keeping .gtbox-current files for recovery >> \"%LOG%\"");
        AppendResult("echo FAIL_ROLLBACK>\"%RESULT%\"");
        AppendDeleteTemps(".gtbox-restore");
        // 回滚失败时保留 *.gtbox-current 作为当前版本证据；不要删除。
        sb.AppendLine("goto relaunch_current");

        sb.AppendLine(":relaunch_current");
        sb.AppendLine("echo [%date% %time%] relaunching current GTBox >> \"%LOG%\"");
        sb.AppendLine("if exist \"%APP%\\GTBox.exe\" start \"\" \"%APP%\\GTBox.exe\"");
        sb.AppendLine("exit /b 1");
        sb.AppendLine("endlocal");
        return sb.ToString();
    }

    private static UpdateRunLock? _restoreLock;

    /// <summary>
    /// 显式恢复入口：重新校验最新备份 → 取得跨进程更新锁 → 写 restore-last.cmd/.vbs 并以 wscript 隐藏启动。
    /// 成功返回 true 后调用方应关闭当前 GTBox，让脚本等待进程退出后替换 exe 并重启；锁由进程退出自动释放。
    /// 不直接覆盖正在运行的 exe，失败只返回原因、不改变任何已安装文件。
    /// </summary>
    public static bool TryScheduleRestoreLastBackup(out string message)
    {
        message = "";
        if (IsUpdateInProgress()) { message = UpdateInProgressMessage; return false; }
        if (UpdateRunLock.IsBusy()) { message = UpdateRunLock.BusyMessage; return false; }
        var candidate = FindLatestValidBackup();
        if (candidate is null) { message = "没有找到完整且校验通过的旧版本备份。"; return false; }
        if (!TryValidateBackup(candidate.DirectoryPath, out var manifest, out var error) || manifest is null)
        { message = "旧版本备份校验失败：" + error; return false; }

        var restoreLock = UpdateRunLock.TryAcquire(TimeSpan.Zero);
        if (restoreLock is null) { message = UpdateRunLock.BusyMessage; return false; }
        try
        {
            if (IsUpdateInProgress()) { message = UpdateInProgressMessage; return false; }
            var updatesDir = DownloadDirectory;
            Directory.CreateDirectory(updatesDir);
            Directory.CreateDirectory(Path.GetDirectoryName(RestoreLogPath)!);
            var script = RestoreScriptPath;
            var vbs = RestoreLauncherPath;
            var log = RestoreLogPath;
            var result = RestoreResultPath;
            var scriptText = BuildRestoreScript(candidate.DirectoryPath, AppDirectory, log, result, manifest, Environment.ProcessId);
            File.WriteAllText(script, scriptText, new UTF8Encoding(false));
            File.WriteAllText(vbs, BuildRestoreLauncherVbs(script, candidate.DirectoryPath, AppDirectory, log, result, Environment.ProcessId), new UnicodeEncoding(false, true));
            try { if (File.Exists(result)) File.Delete(result); } catch { }
            // 预定本次恢复：先写待消费标记（含目标版本与时间）；脚本稍后写结果时会用实际结果时间刷新它。
            // 启动失败时撤销该标记，避免残留标记把更早/无关的结果误当成本次恢复。
            var markerWritten = false;
            try
            {
                WriteRestorePendingMarker(RestorePendingMarkerPath, manifest.FromVersion, DateTime.Now);
                markerWritten = true;
            }
            catch (Exception ex)
            {
                Log.Warn("写入恢复待消费标记失败（不影响恢复脚本执行）：" + ex.Message);
            }
            Process? launcher;
            try { launcher = Process.Start(BuildLauncher(vbs)); }
            catch (Exception ex)
            {
                Log.Error("恢复脚本启动失败：" + ex.Message);
                if (markerWritten) TryDeleteRestorePendingMarker(RestorePendingMarkerPath);
                message = "恢复脚本启动失败：" + ex.Message;
                return false;
            }
            if (launcher is null)
            {
                Log.Error("恢复脚本启动失败（wscript 没有启动）");
                if (markerWritten) TryDeleteRestorePendingMarker(RestorePendingMarkerPath);
                message = "恢复脚本启动失败（wscript 没有启动）。";
                return false;
            }
            _restoreLock = restoreLock;
            restoreLock = null; // 锁交给进程生命周期持有，不能在这里释放给更新流程并发写入。
            Log.Info($"已安排恢复上次版本 v{manifest.FromVersion}：{candidate.DirectoryPath} → {AppDirectory}（脚本 {script}）");
            message = $"即将关闭 GTBox，等待进程退出后把 v{manifest.FromVersion} 复制回安装目录并自动重启。详细过程见 {log}";
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("安排恢复上次版本失败：" + ex.Message);
            message = "安排恢复失败：" + ex.Message;
            return false;
        }
        finally
        {
            restoreLock?.Dispose();
        }
    }

    /// <summary>把 restore-result.txt 原始结果格式化为展示文案；空内容返回 null。</summary>
    internal static string? FormatRestoreResultReport(string? raw)
    {
        raw = (raw ?? "").Trim();
        if (raw.Length == 0) return null;
        return raw.StartsWith("OK", StringComparison.OrdinalIgnoreCase)
            ? "上次恢复结果：成功（" + raw + "）"
            : "上次恢复结果：未完成（" + raw + "），请查看日志 " + RestoreLogPath;
    }

    /// <summary>恢复待消费标记的内容：目标版本 + 安排/写入时间（纯诊断用途，存在性才是展示门槛）。</summary>
    internal static string RestorePendingMarkerContent(string? version, DateTime when)
    {
        var v = (version ?? "").Trim().TrimStart('v', 'V');
        if (v.Length == 0) v = "unknown";
        return $"v{v} {when:yyyy-MM-dd HH:mm:ss}";
    }

    internal static void WriteRestorePendingMarker(string markerPath, string? version, DateTime when)
    {
        var dir = Path.GetDirectoryName(markerPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(markerPath, RestorePendingMarkerContent(version, when), new UTF8Encoding(false));
    }

    private static void TryDeleteRestorePendingMarker(string markerPath)
    {
        try { if (File.Exists(markerPath)) File.Delete(markerPath); }
        catch (Exception ex) { Log.Warn("清除恢复待消费标记失败：" + ex.Message); }
    }

    /// <summary>
    /// 一次性消费：仅当 markerPath 存在时读取 resultPath 并返回展示文案，随后删除 marker，
    /// 永不删除 restore-result.txt（保留作 E2E/排障证据）。无 marker 时一律返回 null，忽略旧的 restore-result.txt；
    /// marker 存在但结果缺失/为空时同样消费 marker 并返回 null。
    /// </summary>
    internal static string? ConsumeRestorePendingResult(string resultPath, string markerPath)
    {
        try
        {
            if (!File.Exists(markerPath)) return null;
            string? report = null;
            try
            {
                if (File.Exists(resultPath))
                    report = FormatRestoreResultReport(File.ReadAllText(resultPath));
            }
            catch (Exception ex)
            {
                Log.Warn("读取恢复结果失败：" + ex.Message);
            }
            try { File.Delete(markerPath); }
            catch (Exception ex) { Log.Warn("清除恢复待消费标记失败：" + ex.Message); }
            return report;
        }
        catch (Exception ex)
        {
            Log.Warn("读取恢复待消费标记失败：" + ex.Message);
            return null;
        }
    }

    // 仅本次进程启动时捕获的恢复报告（内存态）：让更新与关于页在本次启动内反复刷新仍能显示同一次结果；
    // marker 此时已被消费，下一次重启不会再展示，除非又发生了一次新的恢复。
    private static string? _startupRestoreReport;

    /// <summary>
    /// 应用启动时调用一次：marker 存在才读取 restore-result.txt，消费 marker，并把报告留在内存供本次进程展示；
    /// 无 marker 返回 null（旧结果不展示）。不删除 restore-result.txt。
    /// </summary>
    public static string? CaptureStartupRestoreReport()
    {
        _startupRestoreReport = ConsumeRestorePendingResult(RestoreResultPath, RestorePendingMarkerPath);
        return _startupRestoreReport;
    }

    /// <summary>仅供自测模拟“再次重启的新进程”：清空启动时捕获的内存态恢复报告（不触碰任何文件）。</summary>
    internal static void ResetStartupRestoreReportForTest() => _startupRestoreReport = null;

    /// <summary>更新与关于页的状态文本；canRestore 表示当前是否有完整且校验通过的备份。</summary>
    public static string GetRestoreStatusText(out bool canRestore)
    {
        var candidate = FindLatestValidBackup();
        canRestore = candidate is not null;
        var text = candidate is null
            ? "暂无可恢复的旧版本：每次开始更新前会自动备份当前程序，校验通过后这里才可恢复。"
            : $"可恢复上次版本 v{candidate.Manifest.FromVersion}（备份时间 {FormatBackupTime(candidate.Manifest.CreatedAt)}，已通过 SHA-256 校验）";
        try
        {
            // 展示门槛：只认 pending 标记（本次启动已捕获的内存报告等价于 marker 已被本次启动消费）。
            // 直接调用本方法（尚未经过启动捕获）时也会展示并消费 marker，保证“只展示一次”。
            var report = ConsumeRestorePendingResult(RestoreResultPath, RestorePendingMarkerPath) ?? _startupRestoreReport;
            if (!string.IsNullOrEmpty(report)) text += "；" + report;
        }
        catch { }
        return text;
    }

    private static string FormatBackupTime(string createdAt)
        => DateTime.TryParse(createdAt, out var dt) ? dt.ToString("yyyy-MM-dd HH:mm:ss") : createdAt;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string PendingPath => Path.Combine(DownloadDirectory, "pending.json");
    public static string UpdateResultPath => Path.Combine(DownloadDirectory, "update-result.txt");

    /// <summary>每次更新独占 attempt 目录的根：data\updates\attempts（pending.json 仍固定在 updates 根目录）。</summary>
    public static string AttemptsDirectory => Path.Combine(DownloadDirectory, "attempts");

    /// <summary>孤儿 attempt 默认保留时长：最近 24 小时内的目录一律不清理，避免误删其他实例刚创建、尚未写入 pending 的 attempt。</summary>
    public static readonly TimeSpan OrphanAttemptRetention = TimeSpan.FromHours(24);

    /// <summary>
    /// 升级窗口（毫秒）：pending.json 存在、StartedAt 在这个窗口内、当前版本仍低于目标版本且还没有结果标记时，
    /// 视为安装/升级正在进行（<see cref="IsUpdateInProgress()"/>）；超窗仍按原来的失败报告逻辑处理。
    /// </summary>
    public const int UpdateWindowMs = 10 * 60 * 1000;

    /// <summary>检测到上次升级仍在进行窗口内时给用户的提示（手动检查/立即更新时使用）。</summary>
    public const string UpdateInProgressMessage = "另一个 GTBox 进程正在更新，请稍候（安装完成后程序会自动重启）";

    public sealed class PendingUpdate
    {
        public string Version { get; set; } = "";
        public string SetupPath { get; set; } = "";
        public string AppDir { get; set; } = "";
        public long StartedAt { get; set; }
        /// <summary>本次更新独占的 attempt 目录；旧 pending 没有该字段时为空，相关逻辑回落旧固定路径。</summary>
        public string AttemptDir { get; set; } = "";
        /// <summary>安装脚本写结果标记的位置（在新的 attempt 目录内）；旧 pending 为空时回落 update-result.txt。</summary>
        public string ResultPath { get; set; } = "";
    }

    /// <summary>创建本次更新独占的 attempt 目录：data\updates\attempts\&lt;guid&gt;。失败会抛异常，由调用方按原更新失败流程提示。</summary>
    public static string CreateAttemptDirectory()
    {
        var dir = Path.Combine(AttemptsDirectory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>本次更新安装包路径（在 attempt 目录内，不再与其他实例共用 GTBox-&lt;ver&gt;-Setup.exe）。</summary>
    public static string GetSetupPath(string attemptDir, string versionText)
        => Path.Combine(attemptDir, $"GTBox-{versionText}-Setup.exe");

    /// <summary>attempt 目录内的结果标记路径。</summary>
    public static string GetResultPath(string attemptDir) => Path.Combine(attemptDir, "update-result.txt");

    /// <summary>
    /// 解析 pending 这次升级的结果标记路径：优先 ResultPath，其次 AttemptDir 下的 update-result.txt；
    /// 两者都缺省（旧 pending）或不在 updates 目录内时，回落旧的固定路径 data\updates\update-result.txt。
    /// </summary>
    public static string ResolveResultPath(PendingUpdate? pending)
    {
        if (pending is not null)
        {
            if (!string.IsNullOrWhiteSpace(pending.ResultPath))
            {
                var raw = pending.ResultPath.Trim();
                if (IsUnderUpdates(raw)) return Path.GetFullPath(raw);
            }
            var attempt = NormalizeAttemptDir(pending.AttemptDir);
            if (attempt is not null) return Path.Combine(attempt, "update-result.txt");
        }
        return UpdateResultPath;
    }

    /// <summary>只接受 attempts 根目录下的直接子目录（规范化后的完整路径）；其余返回 null，避免清理越界或删到别的目录。</summary>
    private static string? NormalizeAttemptDir(string? attemptDir)
    {
        if (string.IsNullOrWhiteSpace(attemptDir)) return null;
        try
        {
            var full = Path.GetFullPath(attemptDir.Trim())
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var root = Path.GetFullPath(AttemptsDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var parent = Path.GetDirectoryName(full);
            if (string.IsNullOrEmpty(parent) || !string.Equals(parent, root, StringComparison.OrdinalIgnoreCase)) return null;
            return full;
        }
        catch { return null; }
    }

    private static bool IsUnderUpdates(string path)
    {
        try
        {
            var root = Path.GetFullPath(DownloadDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var full = Path.GetFullPath(path);
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    public static PendingUpdate? ReadPending()
    {
        try
        {
            var path = PendingPath;
            if (!File.Exists(path)) return null;
            return JsonSerializer.Deserialize<PendingUpdate>(File.ReadAllText(path, Encoding.UTF8), JsonOptions);
        }
        catch { return null; }
    }

    /// <summary>
    /// 清掉 pending 与它对应的结果标记、attempt 目录（含大 Setup 与 cmd/vbs）。
    /// 只清理 pending 指向的那一个 attempt；其他目录/其他实例的 attempt 一律不动。
    /// </summary>
    public static void ClearPending()
    {
        ClearPending(ReadPending());
    }

    private static void ClearPending(PendingUpdate? pending)
    {
        // 先删 pending 再删附属文件：中途崩溃时宁可留下孤儿临时文件，也不留下“结果已丢但 pending 仍在”的假失败。
        try { if (File.Exists(PendingPath)) File.Delete(PendingPath); } catch { }
        try { if (File.Exists(UpdateResultPath)) File.Delete(UpdateResultPath); } catch { }
        if (pending is null) return;
        try
        {
            var resultPath = ResolveResultPath(pending);
            if (!string.Equals(resultPath, UpdateResultPath, StringComparison.OrdinalIgnoreCase) && File.Exists(resultPath))
                File.Delete(resultPath);
        }
        catch { }
        TryDeleteOwnAttempt(pending.AttemptDir);
    }

    /// <summary>
    /// 清理调用方自己本次创建的 attempt 目录（取消/下载失败/写脚本失败/报告已消费后）。
    /// 只接受 attempts 根下的直接子目录；删除失败只记日志不抛异常。调用方绝不能传其他实例的 attempt。
    /// </summary>
    public static void TryDeleteOwnAttempt(string? attemptDir)
    {
        var dir = NormalizeAttemptDir(attemptDir);
        if (dir is null) return;
        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
        catch (Exception ex)
        {
            try { Log.Warn("清理更新临时目录失败（不影响更新结果）：" + ex.Message); } catch { }
        }
    }

    /// <summary>
    /// 安全清理 attempts 根下超龄的孤儿 attempt 目录，返回实际删除的目录数量。
    /// 边界与保守策略：
    /// 1) 只枚举 attempts 根的直接子目录；永不删除 attempts 根自身、根外目录或根下的普通文件；
    /// 2) 当前 pending.json 的 AttemptDir 与 ResultPath 所在 attempt 一律保留；pending 存在但读不出时整轮放弃，宁可不清理；
    /// 3) keepDir（仅接受 attempts 根的直接子目录）与最近（LastWriteTime &gt;= now - olderThan）的目录保留；
    /// 4) 跳过重解析点/符号链接/junction（根自身是重解析点时整轮放弃；候选目录或其子树含重解析点时跳过该候选）；
    /// 5) 清理失败只记日志，继续处理其他候选，绝不抛出异常影响更新流程。
    /// olderThan 省略或为负数时使用 <see cref="OrphanAttemptRetention"/>（24 小时）；now 仅用于确定性测试，默认本机当前时间。
    /// </summary>
    public static int CleanupOrphanAttempts(TimeSpan? olderThan = null, string? keepDir = null, DateTime? now = null)
    {
        var removed = 0;
        try
        {
            var retention = olderThan is { } requested && requested >= TimeSpan.Zero ? requested : OrphanAttemptRetention;
            var cutOff = (now ?? DateTime.Now) - retention;
            var root = Path.GetFullPath(AttemptsDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!Directory.Exists(root)) return 0;
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            {
                try { Log.Warn("跳过孤儿更新尝试目录清理：attempts 根是重解析点/符号链接：" + root); } catch { }
                return 0;
            }

            // 受保护目录集合（均为规范化后的 attempts 直接子目录）。
            var protectedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(PendingPath))
            {
                var pending = ReadPending();
                if (pending is null)
                {
                    // pending.json 存在但解析失败：无法确认它引用的 attempt，整轮放弃，避免误删可能仍要用的目录。
                    try { Log.Warn("跳过孤儿更新尝试目录清理：pending.json 无法解析，无法确认受保护的 attempt"); } catch { }
                    return 0;
                }
                AddProtectedAttemptDir(protectedDirs, pending.AttemptDir);
                AddProtectedAttemptDir(protectedDirs, GetAttemptDirForPendingResult(pending.ResultPath));
            }
            AddProtectedAttemptDir(protectedDirs, keepDir);

            foreach (var raw in Directory.EnumerateDirectories(root))
            {
                string? candidate = null;
                try
                {
                    candidate = NormalizeAttemptDir(raw);
                    if (candidate is null) continue;
                    if (protectedDirs.Contains(candidate)) continue;

                    var info = new DirectoryInfo(candidate);
                    // 候选自身是符号链接/junction：绝不递归跟随。
                    if ((info.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    // 只清理“LastWriteTime 早于阈值”的目录；等于阈值边界仍保留。
                    if (info.LastWriteTime >= cutOff) continue;
                    // 子树里若有任何重解析点则整个候选跳过，避免部分删除或跟随到外部。
                    if (ContainsReparsePoint(info)) continue;

                    if (TryDeleteAttemptTree(candidate))
                    {
                        removed++;
                    }
                }
                catch (Exception ex)
                {
                    try { Log.Warn("清理孤儿更新尝试目录失败（继续处理其他目录）：" + (candidate ?? raw) + "；" + ex.Message); } catch { }
                }
            }
            if (removed > 0)
            {
                try { Log.Info("已清理超龄孤儿更新尝试目录：" + removed + " 个"); } catch { }
            }
            return removed;
        }
        catch (Exception ex)
        {
            try { Log.Warn("扫描孤儿更新尝试目录失败（不影响更新流程）：" + ex.Message); } catch { }
            return removed;
        }
    }

    private static void AddProtectedAttemptDir(HashSet<string> protectedDirs, string? path)
    {
        var dir = NormalizeAttemptDir(path);
        if (dir is not null) protectedDirs.Add(dir);
    }

    /// <summary>从 pending.ResultPath 取出它所属的 attempts 直接子目录（支持下层子目录）；越界/非法返回 null。</summary>
    private static string? GetAttemptDirForPendingResult(string? resultPath)
    {
        if (string.IsNullOrWhiteSpace(resultPath)) return null;
        try
        {
            var full = Path.GetFullPath(resultPath.Trim());
            var root = Path.GetFullPath(AttemptsDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var prefix = root + Path.DirectorySeparatorChar;
            if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
            var relative = full.Substring(prefix.Length);
            var separator = relative.IndexOfAny(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar });
            if (separator <= 0) return null;
            return NormalizeAttemptDir(Path.Combine(root, relative.Substring(0, separator)));
        }
        catch { return null; }
    }

    /// <summary>只读扫描子树是否含重解析点（不跟随符号链接/junction）；访问失败向上抛出，由调用方跳过该候选。</summary>
    private static bool ContainsReparsePoint(DirectoryInfo dir)
    {
        foreach (var entry in dir.EnumerateFileSystemInfos())
        {
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) return true;
            if (entry is DirectoryInfo sub && ContainsReparsePoint(sub)) return true;
        }
        return false;
    }

    /// <summary>不跟随重解析点地递归删除候选目录；每层都复核属性，失败返回 false 并交给调用方记日志。</summary>
    private static bool TryDeleteAttemptTree(string dir)
    {
        var info = new DirectoryInfo(dir);
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0) return false;
        foreach (var entry in info.EnumerateFileSystemInfos())
        {
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) return false;
            if (entry is DirectoryInfo sub)
            {
                if (!TryDeleteAttemptTree(sub.FullName)) return false;
            }
            else
            {
                if ((entry.Attributes & FileAttributes.ReadOnly) != 0) entry.Attributes &= ~FileAttributes.ReadOnly;
                entry.Delete();
            }
        }
        info.Refresh();
        if (!info.Exists) return !Directory.Exists(dir);
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0) return false;
        info.Delete(false); // 只删已清空的目录自身，不再递归。
        return !Directory.Exists(dir);
    }

    /// <summary>一次升级的结果：失败原因 / 成功后的新版本（二者最多一个非空）。</summary>
    public sealed record PendingReport(string? Failure, string? Success);

    /// <summary>兼容旧调用：只关心失败。</summary>
    public static string? TakePendingResult() => TakePendingReport().Failure;

    /// <summary>
    /// 启动时确认上一次自动升级的结果：
    /// 成功 → 返回"已升级到 x.y.z"（同时清掉标记）；失败 → 返回失败说明。
    /// 刚安排完不到 10 分钟的升级先不动它（可能安装器还在跑，别误报）。
    /// </summary>
    public static PendingReport TakePendingReport()
    {
        var pending = ReadPending();
        PendingReport report;
        if (pending is null || string.IsNullOrWhiteSpace(pending.Version))
        {
            report = new PendingReport(null, null);
        }
        else if (!Version.TryParse(pending.Version.TrimStart('v', 'V'), out var target))
        {
            ClearPending(pending);
            report = new PendingReport(null, null);
        }
        else
        {
            report = EvaluatePendingReport(pending, target, out var shouldClear);
            if (shouldClear) ClearPending(pending);
        }
        // 启动确认路径顺带清理超龄孤儿 attempt（默认保留最近 24 小时）。
        // 若 pending 仍在升级窗口内则尚未被清除，CleanupOrphanAttempts 会依据当前 pending.json 保留其 AttemptDir/ResultPath 所在目录；
        // pending 存在但无法解析时清理内部也会整轮放弃；任何清理失败只记日志，不影响升级报告。
        try { CleanupOrphanAttempts(); } catch { }
        return report;
    }

    /// <summary>
    /// 只读查看待确认的上次自动升级结果（不消费 pending / result 标记）。
    /// 供更新页在构造函数 TakePendingReport() 之前先展示；版本比较、结果标记与 10 分钟等待窗口的判定与 TakePendingReport 一致。
    /// </summary>
    public static PendingReport PeekPendingReport()
    {
        var pending = ReadPending();
        if (pending is null || string.IsNullOrWhiteSpace(pending.Version)) return new PendingReport(null, null);
        if (!Version.TryParse(pending.Version.TrimStart('v', 'V'), out var target)) return new PendingReport(null, null);
        return EvaluatePendingReport(pending, target, out _);
    }

    /// <summary>根据 pending.json、升级结果标记与当前版本计算报告；shouldClear 表示 TakePendingReport 应清掉标记。</summary>
    private static PendingReport EvaluatePendingReport(PendingUpdate pending, Version target, out bool shouldClear)
    {
        shouldClear = false;
        var current = CurrentVersion;
        var targetVersion = new Version(target.Major, target.Minor, Math.Max(target.Build, 0));
        // 安装脚本结果标记优先于“当前版本已达到目标”：即使安装器已替换 exe 后返回非零，也应按 FAIL 报告而不是误报成功。
        var marker = ReadResultMarker(pending);
        if (marker.Length > 0)
        {
            shouldClear = true;
            if (marker.Equals("OK", StringComparison.OrdinalIgnoreCase) && current.CompareTo(targetVersion) >= 0)
                return new PendingReport(null, pending.Version);
            if (marker.Equals("OK", StringComparison.OrdinalIgnoreCase))
                return new PendingReport($"安装器报告成功，但当前仍是 {VersionText}，未能确认升级到 {pending.Version}。请查看安装日志后手动安装。", null);
            return new PendingReport($"上次自动升级到 {pending.Version} 失败（安装脚本结果：{marker}，当前仍是 {VersionText}）。\n\n请查看安装日志后手动运行安装包。", null);
        }
        if (current.CompareTo(targetVersion) >= 0)
        {
            shouldClear = true;          // 已经更新到位
            return new PendingReport(null, pending.Version);
        }

        var age = DateTimeOffset.Now.ToUnixTimeMilliseconds() - pending.StartedAt;
        if (age >= 0 && age < UpdateWindowMs) return new PendingReport(null, null);   // 还在升级窗口内

        shouldClear = true;

        var log = Path.Combine(AppPaths.DataDir, "logs", "update.log");
        var installLog = log + ".install.log";
        var failure = $"上次自动升级到 {pending.Version} 没有成功（当前仍是 {VersionText}）。\n\n" +
                      "可以试试：\n" +
                      "· 关闭 GTBox 后，手动运行下载好的安装包\n" +
                      $"· 或者用浏览器打开发布页重新下载\n\n" +
                      $"日志：{log}\n安装日志：{installLog}";
        return new PendingReport(failure, null);
    }

    /// <summary>读取本次 pending 对应的结果标记（新 pending 用 attempt 内 ResultPath，旧 pending 回落固定路径）。读不到返回空串。</summary>
    private static string ReadResultMarker(PendingUpdate pending)
    {
        try
        {
            var path = ResolveResultPath(pending);
            return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8).Trim() : "";
        }
        catch { return ""; }
    }

    /// <summary>
    /// 当前是否存在“正在进行的升级/安装”：pending.json 存在、StartedAt 在 <see cref="UpdateWindowMs"/> 内、
    /// 当前版本低于目标版本，并且结果标记尚未落盘。
    /// 自动检查据此静默跳过（不弹确认）；手动检查/立即更新据此提示等待，而不是再次启动安装器。
    /// 结果标记（OK/FAIL/FAIL_n）已存在时返回 false：交回 TakePendingReport 按原规则立即报告并清除。
    /// </summary>
    public static bool IsUpdateInProgress()
    {
        var pending = ReadPending();
        if (pending is null) return false;
        return IsUpdateInProgress(pending, CurrentVersion, DateTimeOffset.Now, ReadResultMarker(pending));
    }

    /// <summary>
    /// 纯逻辑窗口判断（不读写文件，便于自测）：pending 非空、版本可解析、当前版本低于目标、
    /// StartedAt 距 now 在 [0, <see cref="UpdateWindowMs"/>) 内，且尚无结果标记时为 true。
    /// </summary>
    public static bool IsUpdateInProgress(PendingUpdate? pending, Version current, DateTimeOffset now, string? resultMarker = null)
    {
        if (!string.IsNullOrEmpty(resultMarker)) return false;
        if (pending is null || string.IsNullOrWhiteSpace(pending.Version)) return false;
        if (!Version.TryParse(pending.Version.Trim().TrimStart('v', 'V'), out var target)) return false;
        var targetVersion = new Version(target.Major, target.Minor, Math.Max(target.Build, 0));
        var currentVersion = new Version(current.Major, current.Minor, Math.Max(current.Build, 0));
        if (currentVersion.CompareTo(targetVersion) >= 0) return false;   // 已升级到位（或更高）不算进行中
        var age = now.ToUnixTimeMilliseconds() - pending.StartedAt;
        return age >= 0 && age < UpdateWindowMs;
    }

    /// <summary>绿色版发布页默认值，必须与 <see cref="UpdateChecker.DefaultReleasePageUrl"/> 一致（自测断言相等）。</summary>
    public const string DefaultReleasePageUrl = "https://github.com/FunnyGold/GTBox/releases/latest";

    /// <summary>
    /// 打开发布页（绿色版更新只打开这里，不下载/执行安装包）。空值回落默认发布页；仅允许 HTTPS 或回环 HTTP，
    /// 其他协议/非回环 HTTP 一律不改用危险地址，记警告后回落到固定的默认 https 发布页。
    /// </summary>
    public static void OpenReleasePage(string url)
    {
        var target = string.IsNullOrWhiteSpace(url) ? DefaultReleasePageUrl : url.Trim();
        if (!Uri.TryCreate(target, UriKind.Absolute, out var uri) ||
            !(uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
              (uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) && uri.IsLoopback)))
        {
            Log.Warn("拒绝打开发布页（仅允许 HTTPS 或回环 HTTP）：" + target + "，已改用默认发布页");
            target = DefaultReleasePageUrl;
        }
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
    }
}
