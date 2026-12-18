using System.IO;
using System.Text;

namespace GTBox.Core.Storage;

/// <summary>
/// 旧数据目录的发现与导入。
///
/// 为什么需要：GTBox 的数据（settings.json / library.json / projects / backups / glossary）都在
/// **程序目录下的 data\**。如果用户从"绿色版文件夹"换成"安装版"（默认装到
/// <c>%LOCALAPPDATA%\Programs\GTBox</c>），程序会看到一个全新的空 data，看起来就像"配置没了"。
/// 这里做两件事：
/// <list type="number">
/// <item>启动时尝试自动找到旧数据目录并把它拷进来（只在当前 data 是空的时候，绝不覆盖）</item>
/// <item>提供手动"从旧目录导入"，用户自己选任何文件夹</item>
/// </list>
/// </summary>
public static class DataMigration
{
    /// <summary>判断一个目录像不像 GTBox 的 data 目录。</summary>
    public static bool LooksLikeData(string dir)
    {
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return false;
        return File.Exists(Path.Combine(dir, "settings.json")) ||
               File.Exists(Path.Combine(dir, "library.json")) ||
               File.Exists(Path.Combine(dir, "glossary.json")) ||
               Directory.Exists(Path.Combine(dir, "projects")) && Directory.EnumerateFiles(
                   Path.Combine(dir, "projects"), "*.json", SearchOption.AllDirectories).Any();
    }

    /// <summary>当前 data 是不是"空的"（没有配置、没有书库、没有项目）。</summary>
    public static bool IsEmpty(string dir)
    {
        if (!Directory.Exists(dir)) return true;
        if (File.Exists(Path.Combine(dir, "settings.json"))) return false;
        if (File.Exists(Path.Combine(dir, "library.json"))) return false;
        var projects = Path.Combine(dir, "projects");
        if (Directory.Exists(projects) &&
            Directory.EnumerateFiles(projects, "*.json", SearchOption.AllDirectories).Any()) return false;
        return true;
    }

    /// <summary>自动找出可能的旧数据目录（按可信度排序，排除自己）。</summary>
    public static List<string> FindCandidates(string currentDataDir, string appDir)
    {
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Normalize(currentDataDir) };

        void Add(string? dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return;
            string full;
            try { full = Normalize(dir); } catch { return; }
            if (!seen.Add(full)) return;
            if (LooksLikeData(full)) list.Add(full);
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roamingAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);

        // 1) 安装版默认位置
        Add(Path.Combine(localAppData, "Programs", "GTBox", "data"));
        Add(Path.Combine(localAppData, "Programs", "GTBox 游戏翻译工作台", "data"));
        // 2) 老版本写回退位置
        Add(Path.Combine(localAppData, "GTBox"));
        Add(Path.Combine(roamingAppData, "GTBox"));
        // 3) Inno Setup 记录的上一个安装目录
        Add(Path.Combine(PreviousInstallPath() ?? "", "data"));
        // 4) 当前 exe 旁边 / 上一级（绿色版换目录的情况）
        try
        {
            var parent = Directory.GetParent(appDir.TrimEnd('\\', '/'))?.FullName;
            if (parent is not null) Add(Path.Combine(parent, "data"));
        }
        catch { }

        return list;
    }

    /// <summary>
    /// 把 <paramref name="source"/> 里的数据拷进 <paramref name="dest"/>：
    /// 只补缺（已存在的文件绝不覆盖），返回拷贝的文件数。
    /// </summary>
    public static int Import(string source, string dest, out long bytes)
    {
        bytes = 0;
        int count = 0;
        var srcFull = Normalize(source);
        var dstFull = Normalize(dest);
        if (srcFull == dstFull) return 0;
        if (!Directory.Exists(srcFull)) return 0;

        foreach (var file in Directory.EnumerateFiles(srcFull, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(srcFull, file);
            if (rel.StartsWith("..")) continue;                       // 不该出现
            if (rel.EndsWith(".write-probe", StringComparison.OrdinalIgnoreCase)) continue;
            if (rel.Contains("updates" + Path.DirectorySeparatorChar)) continue;  // 升级包缓存不用搬
            if (rel.Contains("logs" + Path.DirectorySeparatorChar)) continue;     // 日志不用搬

            var target = Path.Combine(dstFull, rel);
            if (File.Exists(target)) continue;                        // 只补缺
            var dir = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.Copy(file, target, overwrite: false);
            bytes += new FileInfo(target).Length;
            count++;
        }
        return count;
    }

    /// <summary>从注册表读 Inno Setup 记录的安装目录（读不到就 null）。</summary>
    private static string? PreviousInstallPath()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{8F3A21C4-5B7E-4D19-9C2A-7E6D0B41F5A3}_is1");
            return key?.GetValue("Inno Setup: App Path") as string;
        }
        catch { return null; }
    }

    private static string Normalize(string dir)
        => Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    /// <summary>把导入结果写成一句人话（给日志/界面用）。</summary>
    public static string Describe(int files, long bytes, string source)
        => files == 0
            ? $"没有从 {source} 导入任何文件（目标里都已存在）"
            : $"已从 {source} 导入 {files} 个文件（{bytes / 1024.0 / 1024.0:0.0} MB）";
}
