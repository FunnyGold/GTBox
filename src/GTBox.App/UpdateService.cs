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
    public static void RunInstaller(string setupPath, string targetVersion)
    {
        BackupBeforeUpdate();
        var appDir = AppDirectory;
        var updatesDir = DownloadDirectory;
        Directory.CreateDirectory(updatesDir);
        Directory.CreateDirectory(Path.Combine(AppPaths.DataDir, "logs"));

        // 记下"正在升级到哪个版本"，下次启动用来确认升级是否真的成功
        var pending = new PendingUpdate
        {
            Version = targetVersion,
            SetupPath = setupPath,
            AppDir = appDir,
            StartedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds()
        };
        File.WriteAllText(PendingPath, JsonSerializer.Serialize(pending, JsonOptions), new UTF8Encoding(false));

        var script = Path.Combine(updatesDir, "apply-update.cmd");
        var log = Path.Combine(AppPaths.DataDir, "logs", "update.log");
        File.WriteAllText(script, BuildUpdateScript(setupPath, targetVersion, appDir, log), new UTF8Encoding(false));

        // 用 wscript 跑一个 VBS 来"无窗口"启动 cmd 脚本：
        // 直接 Process.Start("cmd.exe") 每次更新都会闪一个黑窗口（timeout/tasklist 还会让它留在任务栏）
        var vbs = Path.Combine(updatesDir, "apply-update.vbs");
        File.WriteAllText(vbs, BuildUpdateLauncherVbs(script), new UTF8Encoding(false));

        var psi = BuildLauncher(vbs);
        var launcher = Process.Start(psi);
        if (launcher is null)
        {
            // 启动器没起来就说明这次升级不会发生，pending 留在磁盘上只会误导下次启动的"升级成功"判断
            Log.Error("更新脚本启动失败（wscript 没有启动），已取消本次升级");
            ClearPending();
            throw new InvalidOperationException("更新脚本启动失败");
        }
        Log.Info($"已安排更新脚本：{script}（目标 {targetVersion}，通过 wscript 隐藏窗口）");
    }

    /// <summary>生成"无窗口"启动器：wscript 用窗口样式 0 跑 cmd，用户看不到黑框。</summary>
    public static string BuildUpdateLauncherVbs(string scriptPath)
        => "Set sh = CreateObject(\"WScript.Shell\")\r\n" +
           "sh.Run \"cmd /c \"\"" + scriptPath + "\"\"\", 0, False\r\n";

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
        return $"""
@echo off
setlocal enabledelayedexpansion
set "LOG={logPath}"
set "SETUP={setupPath}"
set "APP={appDir}"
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
"{setupPath}" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /FORCECLOSEAPPLICATIONS /DIR="%APP%" /LOG="%LOG%.install.log"
set "RC=%ERRORLEVEL%"
echo [%date% %time%] installer exit code %RC% >> "%LOG%"
timeout /t 2 /nobreak >nul
if exist "%APP%\GTBox.exe" (
  echo [%date% %time%] relaunching GTBox >> "%LOG%"
  start "" "%APP%\GTBox.exe"
) else (
  echo [%date% %time%] GTBox.exe not found in %APP% >> "%LOG%"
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

    public sealed class PendingUpdate
    {
        public string Version { get; set; } = "";
        public string SetupPath { get; set; } = "";
        public string AppDir { get; set; } = "";
        public long StartedAt { get; set; }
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

    public static void ClearPending()
    {
        try { if (File.Exists(PendingPath)) File.Delete(PendingPath); } catch { }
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
            ClearPending();
            return new PendingReport(null, null);
        }
        var current = CurrentVersion;
        if (current.CompareTo(new Version(target.Major, target.Minor, Math.Max(target.Build, 0))) >= 0)
        {
            ClearPending();          // 已经更新到位
            return new PendingReport(null, pending.Version);
        }

        var age = DateTimeOffset.Now.ToUnixTimeMilliseconds() - pending.StartedAt;
        if (age >= 0 && age < 10 * 60 * 1000) return new PendingReport(null, null);   // 还在升级窗口内

        ClearPending();

        var log = Path.Combine(AppPaths.DataDir, "logs", "update.log");
        var installLog = log + ".install.log";
        var failure = $"上次自动升级到 {pending.Version} 没有成功（当前仍是 {VersionText}）。\n\n" +
                      "可以试试：\n" +
                      "· 关闭 GTBox 后，手动运行下载好的安装包\n" +
                      $"· 或者用浏览器打开发布页重新下载\n\n" +
                      $"日志：{log}\n安装日志：{installLog}";
        return new PendingReport(failure, null);
    }

    /// <summary>打开 Release 页面（绿色版让用户自己下 zip）。</summary>
    public static void OpenReleasePage(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) url = "https://github.com/FunnyGold/GTBox/releases/latest";
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }
}
