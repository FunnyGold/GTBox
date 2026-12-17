using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.IO;
using System.Reflection;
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

    /// <summary>
    /// 升级前把关键配置另存一份（settings.json / library.json / glossary.json）。
    /// 返回备份目录；失败返回 null（不阻断升级）。
    /// </summary>
    public static string? BackupBeforeUpdate()
    {
        try
        {
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            var dir = Path.Combine(AppPaths.DataDir, "pre-update-" + stamp);
            Directory.CreateDirectory(dir);
            int n = 0;
            foreach (var name in new[] { "settings.json", "library.json", "glossary.json" })
            {
                var src = Path.Combine(AppPaths.DataDir, name);
                if (File.Exists(src)) { File.Copy(src, Path.Combine(dir, name), overwrite: true); n++; }
            }
            if (n == 0) { Directory.Delete(dir, true); return null; }
            Log.Info($"升级前已备份 {n} 个配置文件 → {dir}");
            return dir;
        }
        catch (Exception ex)
        {
            Log.Warn("升级前备份失败（不影响升级）：" + ex.Message);
            return null;
        }
    }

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
        BackupBeforeUpdate();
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
            File.WriteAllText(script, BuildUpdateScript(setupPath, targetVersion, appDir, log), new UTF8Encoding(false));
            // 用 wscript 跑 VBS 无窗口启动 cmd；WSH 按 ANSI/UTF-16 BOM 读脚本，不能用 UTF-8 无 BOM。
            // 必须写 UTF-16 LE + BOM，VBS 里的中文路径/环境变量赋值才不会被按 GBK 误解码。
            File.WriteAllText(vbs, BuildUpdateLauncherVbs(script, setupPath, appDir, log, resultPath), new UnicodeEncoding(false, true));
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
    public static string BuildUpdateLauncherVbs(string scriptPath, string setupPath, string appDir, string logPath, string resultPath)
    {
        static string Q(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
        return "Set sh = CreateObject(\"WScript.Shell\")\r\n" +
               "Set env = sh.Environment(\"Process\")\r\n" +
               "env(\"GTBOX_UPD_SETUP\") = " + Q(setupPath) + "\r\n" +
               "env(\"GTBOX_UPD_APP\") = " + Q(appDir) + "\r\n" +
               "env(\"GTBOX_UPD_LOG\") = " + Q(logPath) + "\r\n" +
               "env(\"GTBOX_UPD_RESULT\") = " + Q(resultPath) + "\r\n" +
               "sh.Run \"cmd /c \"\"" + scriptPath + "\"\"\", 0, False\r\n";
    }

    /// <summary>wscript.exe 是 GUI 子系统程序，启动它本身不会弹控制台窗口。</summary>
    public static ProcessStartInfo BuildLauncher(string vbsPath)
        => new("wscript.exe", $"//nologo \"{vbsPath}\"")
        {
            UseShellExecute = true,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };

    /// <summary>
    /// 生成更新脚本：等 GTBox 退出 → 静默安装（带日志）→ 重新启动。
    /// 单独拆出来是为了能在自测里检查脚本内容，不用真的跑安装。
    /// </summary>
    public static string BuildUpdateScript(string setupPath, string targetVersion, string appDir, string logPath)
    {
        // 兼容直接运行脚本的调试：ASCII 路径作为 fallback；正常由 VBS 通过 Unicode 环境变量覆盖（支持中文路径）。
        static string Ascii(string s) => s.All(c => c < 128) ? s : "";
        var resultPath = Path.Combine(Path.GetDirectoryName(logPath) ?? "", "..", "updates", "update-result.txt");
        return $"""
@echo off
setlocal enabledelayedexpansion
set "LOG=%GTBOX_UPD_LOG%"
set "SETUP=%GTBOX_UPD_SETUP%"
set "APP=%GTBOX_UPD_APP%"
set "RESULT=%GTBOX_UPD_RESULT%"
if not defined LOG set "LOG={Ascii(logPath)}"
if not defined SETUP set "SETUP={Ascii(setupPath)}"
if not defined APP set "APP={Ascii(appDir)}"
if not defined RESULT set "RESULT={Ascii(resultPath)}"
set TRIES=0
echo [%date% %time%] waiting for GTBox to exit >> "%LOG%"
:waitapp
tasklist /FI "IMAGENAME eq GTBox.exe" 2>nul | find /I "GTBox.exe" >nul
if not errorlevel 1 (
  set /a TRIES+=1
  if !TRIES! GEQ 300 (
    echo [%date% %time%] waited 5 minutes, GTBox still running, abort update >> "%LOG%"
    exit /b 1
  )
  timeout /t 1 /nobreak >nul
  goto waitapp
)
echo [%date% %time%] installing {targetVersion} >> "%LOG%"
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
    echo [%date% %time%] GTBox.exe not found in %APP% >> "%LOG%"
  )
) else (
  echo FAIL %RC% >"%RESULT%"
  echo [%date% %time%] installer failed, still restarting existing GTBox if present >> "%LOG%"
  timeout /t 2 /nobreak >nul
  if exist "%APP%\GTBox.exe" start "" "%APP%\GTBox.exe"
)
endlocal
""";
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string PendingPath => Path.Combine(DownloadDirectory, "pending.json");
    public static string UpdateResultPath => Path.Combine(DownloadDirectory, "update-result.txt");

    /// <summary>每次更新独占 attempt 目录的根：data\updates\attempts（pending.json 仍固定在 updates 根目录）。</summary>
    public static string AttemptsDirectory => Path.Combine(DownloadDirectory, "attempts");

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
        if (pending is null || string.IsNullOrWhiteSpace(pending.Version)) return new PendingReport(null, null);

        if (!Version.TryParse(pending.Version.TrimStart('v', 'V'), out var target))
        {
            ClearPending(pending);
            return new PendingReport(null, null);
        }
        var report = EvaluatePendingReport(pending, target, out var shouldClear);
        if (shouldClear) ClearPending(pending);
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

    /// <summary>打开 Release 页面（绿色版让用户自己下 zip）。</summary>
    public static void OpenReleasePage(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) url = "https://github.com/FunnyGold/GTBox/releases/latest";
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }
}
