using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GTBox.Core.CommandLine;

/// <summary>
/// T4-B（Round129）：Unity XUnity 安装的事务备份/回滚。
/// 备份只放在游戏文件夹内（&lt;gameRoot&gt;\_gtbox_backup\xunity-&lt;时间戳&gt;\pre\），不复制到 H/audit；
/// 受保护项 = 安装会新增/覆盖的顶层项：winhttp.dll、version.dll、doorstop_config.ini、.doorstop_version、BepInEx 目录。
/// manifest.json 记录安装前存在与否与文件 sha256；回滚时删除安装新增、还原安装前存在的文件/目录。
/// </summary>
public static class XUnityTransaction
{
    public static readonly string[] ProtectedTopLevel = { "winhttp.dll", "version.dll", "doorstop_config.ini", ".doorstop_version", "BepInEx" };
    private const string BackupDirName = "_gtbox_backup";
    private const string Prefix = "xunity-";

    public static string? CreateBackup(string gameRoot, out string backupDir, out string error)
    {
        backupDir = ""; error = "";
        try
        {
            var root = Path.GetFullPath(gameRoot);
            if (!Directory.Exists(root)) { error = "游戏目录不存在"; return null; }
            var rootB = Path.Combine(root, BackupDirName);
            Directory.CreateDirectory(rootB);
            var baseDir = Path.Combine(rootB, Prefix + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
            var dir = baseDir; var n = 1;
            while (Directory.Exists(dir)) dir = baseDir + "-" + (++n);
            var pre = Path.Combine(dir, "pre"); Directory.CreateDirectory(pre);
            var existed = new JsonObject();
            foreach (var name in ProtectedTopLevel)
            {
                var src = Path.Combine(root, name);
                if (File.Exists(src))
                {
                    File.Copy(src, Path.Combine(pre, name), true);
                    existed[name] = new JsonObject { ["kind"] = "file", ["size"] = new FileInfo(src).Length, ["sha256"] = Sha256File(src) };
                }
                else if (Directory.Exists(src))
                {
                    CopyDirectory(src, Path.Combine(pre, name));
                    existed[name] = new JsonObject { ["kind"] = "dir" };
                }
            }
            var manifest = new JsonObject
            {
                ["version"] = 1,
                ["createdAt"] = DateTime.Now.ToString("o"),
                ["gameRoot"] = root,
                ["existed"] = existed
            };
            File.WriteAllText(Path.Combine(dir, "manifest.json"), manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            backupDir = dir; return dir;
        }
        catch (Exception ex) { error = ex.Message; return null; }
    }

    public static string? FindLatestBackup(string gameRoot)
    {
        try
        {
            var rootB = Path.Combine(Path.GetFullPath(gameRoot), BackupDirName);
            if (!Directory.Exists(rootB)) return null;
            return Directory.EnumerateDirectories(rootB, Prefix + "*")
                .Where(d => File.Exists(Path.Combine(d, "manifest.json")))
                .OrderByDescending(d => Directory.GetLastWriteTimeUtc(d))
                .FirstOrDefault();
        }
        catch { return null; }
    }

    /// <summary>回滚到备份对应的安装前状态。backupDir 必须位于该游戏目录的 _gtbox_backup 下（防误删）。</summary>
    public static (bool ok, string msg) Rollback(string gameRoot, string backupDir)
    {
        try
        {
            var root = Path.GetFullPath(gameRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var rootB = Path.Combine(root, BackupDirName) + Path.DirectorySeparatorChar;
            var bdir = Path.GetFullPath(backupDir);
            if (!bdir.StartsWith(rootB, StringComparison.OrdinalIgnoreCase))
                return (false, "备份目录不在该游戏的 _gtbox_backup 下，拒绝回滚：" + bdir);
            var manifestPath = Path.Combine(bdir, "manifest.json");
            if (!File.Exists(manifestPath)) return (false, "备份缺少 manifest.json：" + bdir);
            var manifest = JsonNode.Parse(File.ReadAllText(manifestPath)) as JsonObject ?? throw new InvalidOperationException("manifest.json 无效");
            var existed = manifest["existed"] as JsonObject ?? new JsonObject();
            var pre = Path.Combine(bdir, "pre");
            foreach (var name in ProtectedTopLevel)
            {
                var target = Path.Combine(root, name);
                try { if (File.Exists(target)) File.Delete(target); else if (Directory.Exists(target)) Directory.Delete(target, true); } catch { }
                if (existed.ContainsKey(name))
                {
                    var kind = existed[name]?["kind"]?.GetValue<string>() ?? "";
                    var src = Path.Combine(pre, name);
                    if (kind == "file")
                    {
                        if (!File.Exists(src)) return (false, "备份缺少原文件：" + name);
                        File.Copy(src, target, true);
                    }
                    else if (kind == "dir")
                    {
                        if (!Directory.Exists(src)) return (false, "备份缺少原目录：" + name);
                        CopyDirectory(src, target);
                    }
                }
            }
            // 校验还原结果：安装前存在的文件 sha256 必须与记录一致。
            foreach (var kv in existed)
            {
                var name = kv.Key; var kind = kv.Value?["kind"]?.GetValue<string>() ?? "";
                var target = Path.Combine(root, name);
                if (kind == "file")
                {
                    if (!File.Exists(target)) return (false, "回滚后缺少文件：" + name);
                    var expected = kv.Value?["sha256"]?.GetValue<string>() ?? "";
                    if (!string.Equals(Sha256File(target), expected, StringComparison.OrdinalIgnoreCase)) return (false, "回滚后哈希不一致：" + name);
                }
                else if (kind == "dir" && !Directory.Exists(target)) return (false, "回滚后缺少目录：" + name);
            }
            return (true, "已回滚到安装前状态（备份：" + bdir + "；已删除安装新增项、恢复安装前文件/目录）");
        }
        catch (Exception ex) { return (false, "回滚失败：" + ex.Message); }
    }

    /// <summary>无备份时的手动卸载：删除安装会写入的顶层项（不触碰 _gtbox_backup 与用户其它文件）。</summary>
    public static (bool ok, string msg) RemoveInstalled(string gameRoot)
    {
        try
        {
            var root = Path.GetFullPath(gameRoot);
            var removed = new List<string>();
            foreach (var name in ProtectedTopLevel)
            {
                var target = Path.Combine(root, name);
                try
                {
                    if (File.Exists(target)) { File.Delete(target); removed.Add(name); }
                    else if (Directory.Exists(target)) { Directory.Delete(target, true); removed.Add(name); }
                }
                catch { }
            }
            return (true, removed.Count == 0 ? "没有发现待卸载的安装项" : "已删除安装项：" + string.Join(" / ", removed));
        }
        catch (Exception ex) { return (false, "卸载失败：" + ex.Message); }
    }

    public static string Sha256File(string path)
    {
        using var sha = SHA256.Create();
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(sha.ComputeHash(fs)).ToLowerInvariant();
    }

    private static void CopyDirectory(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(src, f);
            var to = Path.Combine(dst, rel);
            var dir = Path.GetDirectoryName(to);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.Copy(f, to, true);
        }
    }
}
