using System.Diagnostics;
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

    /// <summary>静默运行安装包（原地升级），调用方随后应退出程序。</summary>
    public static void RunInstaller(string setupPath)
    {
        BackupBeforeUpdate();
        var dir = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory));
        var args = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS";
        if (IsInstalled && !string.IsNullOrEmpty(dir)) args += $" /DIR=\"{dir}\"";

        var psi = new ProcessStartInfo(setupPath) { UseShellExecute = true, Arguments = args };
        Process.Start(psi);
    }

    /// <summary>打开 Release 页面（绿色版让用户自己下 zip）。</summary>
    public static void OpenReleasePage(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) url = "https://github.com/FunnyGold/GTBox/releases/latest";
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }
}
