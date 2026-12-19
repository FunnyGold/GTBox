using System.Text.Json;

namespace GTBox.Core.Saves;

public sealed class SaveEditBackup
{
    public string Id { get; set; } = "";
    public string OriginalPath { get; set; } = "";
    public string BackupPath { get; set; } = "";
    public string GameId { get; set; } = "";
    public long CreatedAt { get; set; }
    public string Note { get; set; } = "";

    public string CreatedText => DateTimeOffset.FromUnixTimeMilliseconds(CreatedAt).LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss");
}

/// <summary>改存档前的备份（存到 data\save-edits\，与游戏目录分离，避免被游戏清掉）。</summary>
public static class SaveBackup
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    public static SaveEditBackup Create(string savePath, string? gameId, string note = "")
    {
        // 原来只有「秒 + 3 位随机数」：连续快速备份（同一秒内 3 次）有约 0.3% 概率撞名，
        // 撞上就静默覆盖掉前一份备份。改成「秒 + 6 位 GUID 片段」，冲突概率可忽略。
        var id = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..6];
        var dir = Path.Combine(AppPaths.SaveEditsDir, gameId ?? "misc", id);
        Directory.CreateDirectory(dir);
        var name = Path.GetFileName(savePath);
        var dest = Path.Combine(dir, name);
        File.Copy(savePath, dest, true);

        var info = new SaveEditBackup
        {
            Id = id,
            OriginalPath = savePath,
            BackupPath = dest,
            GameId = gameId ?? "misc",
            CreatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds(),
            Note = note
        };
        File.WriteAllText(Path.Combine(dir, "backup.json"), JsonSerializer.Serialize(info, Options), new System.Text.UTF8Encoding(false));
        Log.Info($"存档已备份：{dest}");
        return info;
    }

    public static List<SaveEditBackup> List(string? gameId = null)
    {
        var root = gameId is null ? AppPaths.SaveEditsDir : Path.Combine(AppPaths.SaveEditsDir, gameId);
        var result = new List<SaveEditBackup>();
        if (!Directory.Exists(root)) return result;
        foreach (var meta in Directory.EnumerateFiles(root, "backup.json", SearchOption.AllDirectories))
        {
            try
            {
                var info = JsonSerializer.Deserialize<SaveEditBackup>(File.ReadAllText(meta), Options);
                if (info != null) result.Add(info);
            }
            catch { }
        }
        return result.OrderByDescending(x => x.CreatedAt).ToList();
    }

    /// <summary>清理旧备份，保留最近 keep 份（按创建时间倒序）。</summary>
    public static (int deleted, string message) Cleanup(string? gameId, int keep = 10)
    {
        var list = List(gameId);
        if (list.Count <= keep) return (0, $"只有 {list.Count} 份备份，无需清理");
        int deleted = 0;
        foreach (var b in list.Skip(Math.Max(1, keep)))
        {
            try
            {
                var dir = Path.GetDirectoryName(b.BackupPath);
                if (dir is not null && Directory.Exists(dir) && dir.StartsWith(AppPaths.SaveEditsDir, StringComparison.OrdinalIgnoreCase))
                {
                    Directory.Delete(dir, true);
                    deleted++;
                }
            }
            catch (Exception ex) { Log.Warn("清理备份失败：" + ex.Message); }
        }
        return (deleted, $"已清理 {deleted} 份旧备份（保留最近 {keep} 份）");
    }
    public static (bool ok, string message) Restore(SaveEditBackup info, string? targetPath = null)
    {
        if (!File.Exists(info.BackupPath)) return (false, "备份文件不存在：" + info.BackupPath);
        var target = targetPath ?? info.OriginalPath;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(info.BackupPath, target, true);
            return (true, "已还原存档：" + target);
        }
        catch (Exception ex)
        {
            return (false, "还原失败：" + ex.Message);
        }
    }
}
