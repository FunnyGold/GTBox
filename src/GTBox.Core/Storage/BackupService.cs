using System.Text;
using System.Text.Json;
using GTBox.Core.Models;

namespace GTBox.Core.Storage;

public sealed class BackupService
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    public BackupManifest Create(GameEntry game, IEnumerable<string> relativeFiles, string kind = "patch", string note = "")
    {
        var id = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Random.Shared.Next(100, 999);
        var dir = Path.Combine(AppPaths.BackupsDir, game.Id, id);
        var filesDir = Path.Combine(dir, "files");
        Directory.CreateDirectory(filesDir);

        var manifest = new BackupManifest
        {
            Id = id,
            GameId = game.Id,
            GameTitle = game.DisplayTitle,
            CreatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds(),
            Kind = kind,
            Note = note
        };

        foreach (var rel in relativeFiles.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var src = SafeCombine(game.RootDir, rel);
            if (src is null)
            {
                Log.Warn("备份跳过（路径不合法）：" + rel);
                continue;
            }
            if (!File.Exists(src))
            {
                Log.Warn("备份跳过（文件不存在）：" + rel);
                continue;
            }
            var dst = SafeCombine(filesDir, rel);
            if (dst is null)
            {
                Log.Warn("备份跳过（目标路径不合法）：" + rel);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            try
            {
                File.Copy(src, dst, true);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"备份失败：{rel}（{ex.Message}）", ex);
            }
            manifest.Files.Add(rel.Replace('\\', '/'));
        }

        // 一个文件都没备份上，就不能假装备份成功——调用方看到异常会中止写回
        if (manifest.Files.Count == 0)
            throw new InvalidOperationException("备份失败：没有任何文件被复制（路径可能不在游戏目录里）");

        File.WriteAllText(Path.Combine(dir, "manifest.json"), JsonSerializer.Serialize(manifest, Options), new UTF8Encoding(false));
        Log.Info($"已备份 {manifest.Files.Count} 个文件 → {dir}");
        return manifest;
    }

    public List<BackupManifest> List(string gameId)
    {
        var result = new List<BackupManifest>();
        var dir = Path.Combine(AppPaths.BackupsDir, gameId);
        if (!Directory.Exists(dir)) return result;
        foreach (var sub in Directory.GetDirectories(dir))
        {
            var mf = Path.Combine(sub, "manifest.json");
            if (!File.Exists(mf)) continue;
            try
            {
                var m = JsonSerializer.Deserialize<BackupManifest>(File.ReadAllText(mf), Options);
                if (m != null) result.Add(m);
            }
            catch { }
        }
        return result.OrderByDescending(m => m.CreatedAt).ToList();
    }

    public (bool ok, string message) Restore(GameEntry game, string backupId)
    {
        var dir = Path.Combine(AppPaths.BackupsDir, game.Id, backupId);
        var mf = Path.Combine(dir, "manifest.json");
        if (!File.Exists(mf)) return (false, "找不到备份清单");
        BackupManifest? m;
        try { m = JsonSerializer.Deserialize<BackupManifest>(File.ReadAllText(mf), Options); }
        catch (Exception ex) { return (false, "备份清单损坏：" + ex.Message); }
        if (m is null) return (false, "备份清单为空");

        int restored = 0, missing = 0, failed = 0;
        var errors = new List<string>();
        foreach (var rel in m.Files)
        {
            try
            {
                var src = SafeCombine(Path.Combine(dir, "files"), rel);
                var dst = SafeCombine(game.RootDir, rel);
                if (src is null || dst is null || !File.Exists(src)) { missing++; continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                if (File.Exists(dst)) File.SetAttributes(dst, FileAttributes.Normal);
                File.Copy(src, dst, true);
                restored++;
            }
            catch (Exception ex)
            {
                // 文件被占用 / 只读 / 磁盘满：记下来继续还原其余的，不能整个还原失败甚至崩掉
                failed++;
                if (errors.Count < 3) errors.Add($"{rel}：{ex.Message}");
                Log.Warn("还原文件失败：" + rel + " → " + ex.Message);
            }
        }
        var msg = $"已还原 {restored} 个文件"
                  + (missing > 0 ? $"，{missing} 个备份文件缺失" : "")
                  + (failed > 0 ? $"，{failed} 个还原失败（{string.Join("；", errors)}）" : "");
        Log.Info(msg);
        return (restored > 0 || failed == 0, msg);
    }

    public void Prune(string gameId, int keep)
    {
        if (keep <= 0) return;
        var list = List(gameId);
        foreach (var m in list.Skip(keep))
        {
            try { Directory.Delete(Path.Combine(AppPaths.BackupsDir, gameId, m.Id), true); }
            catch { }
        }
    }

    /// <summary>把存档目录整体复制到数据区，返回备份信息。</summary>
    public SaveBackupInfo? CreateSaveBackup(GameEntry game, string sourceDir, string name)
    {
        if (!Directory.Exists(sourceDir)) return null;
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var target = Path.Combine(AppPaths.SaveBackupsDir, game.Id, stamp);
        Directory.CreateDirectory(target);
        long size = 0;
        foreach (var f in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(sourceDir, f);
            var dst = Path.Combine(target, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            try
            {
                File.Copy(f, dst, true);
                size += new FileInfo(f).Length;
            }
            catch (Exception ex) { Log.Warn("复制存档失败 " + f + "：" + ex.Message); }
        }
        var info = new SaveBackupInfo
        {
            GameId = game.Id, Name = string.IsNullOrWhiteSpace(name) ? stamp : name,
            Path = target, CreatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds(), SizeBytes = size
        };
        File.WriteAllText(Path.Combine(target, "backup.json"), JsonSerializer.Serialize(info, Options), new UTF8Encoding(false));
        Log.Info($"存档备份完成：{target}（{info.SizeText}）");
        return info;
    }

    public List<SaveBackupInfo> ListSaveBackups(string gameId)
    {
        var result = new List<SaveBackupInfo>();
        var dir = Path.Combine(AppPaths.SaveBackupsDir, gameId);
        if (!Directory.Exists(dir)) return result;
        foreach (var sub in Directory.GetDirectories(dir))
        {
            var meta = Path.Combine(sub, "backup.json");
            try
            {
                if (File.Exists(meta))
                {
                    var i = JsonSerializer.Deserialize<SaveBackupInfo>(File.ReadAllText(meta), Options);
                    if (i != null) { result.Add(i); continue; }
                }
                result.Add(new SaveBackupInfo
                {
                    GameId = gameId, Name = Path.GetFileName(sub), Path = sub,
                    CreatedAt = new DateTimeOffset(Directory.GetCreationTime(sub)).ToUnixTimeMilliseconds()
                });
            }
            catch { }
        }
        return result.OrderByDescending(x => x.CreatedAt).ToList();
    }

    public (bool ok, string message) RestoreSaveBackup(GameEntry game, SaveBackupInfo info, string targetDir)
    {
        if (!Directory.Exists(info.Path)) return (false, "备份目录不存在");
        int n = 0;
        foreach (var f in Directory.EnumerateFiles(info.Path, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(info.Path, f);
            if (rel.Equals("backup.json", StringComparison.OrdinalIgnoreCase)) continue;
            var dst = Path.Combine(targetDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            File.Copy(f, dst, true);
            n++;
        }
        return (true, $"已恢复 {n} 个存档文件到 {targetDir}");
    }

    /// <summary>把相对路径安全地拼到根目录下，阻止 ../ 越界。</summary>
    public static string? SafeCombine(string root, string relative)
    {
        try
        {
            var full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) return null;
            return full;
        }
        catch { return null; }
    }
}
