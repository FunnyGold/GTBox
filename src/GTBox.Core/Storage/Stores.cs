using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GTBox.Core.Models;

namespace GTBox.Core.Storage;

public sealed class LibraryStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    public List<GameEntry> Games { get; private set; } = new();

    public void Load()
    {
        try
        {
            if (File.Exists(AppPaths.LibraryFile))
                Games = JsonSerializer.Deserialize<List<GameEntry>>(File.ReadAllText(AppPaths.LibraryFile), Options) ?? new();
        }
        catch (Exception ex)
        {
            Log.Warn("读取游戏库失败：" + ex.Message);
            // 和设置一样：先把坏文件留一份再走默认值，别让下一次 Save 把用户 45 个游戏直接覆盖掉
            try
            {
                if (File.Exists(AppPaths.LibraryFile))
                {
                    var bad = AppPaths.LibraryFile + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    File.Copy(AppPaths.LibraryFile, bad, true);
                    Log.Warn("损坏的游戏库已备份到：" + bad);
                }
            }
            catch { }
            Games = new();
        }
    }

    public void Save()
    {
        try
        {
            var json = JsonSerializer.Serialize(Games, Options);
            var tmp = AppPaths.LibraryFile + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            File.Move(tmp, AppPaths.LibraryFile, true);
        }
        catch (Exception ex) { Log.Warn("保存游戏库失败：" + ex.Message); }
    }

    public GameEntry? Get(string id) => Games.FirstOrDefault(g => g.Id == id);

    public GameEntry? FindByRoot(string root)
        => Games.FirstOrDefault(g => string.Equals(Normalize(g.RootDir), Normalize(root), StringComparison.OrdinalIgnoreCase));

    public GameEntry AddOrUpdate(GameEntry entry, bool save = true)
    {
        var existing = Games.FirstOrDefault(g => g.Id == entry.Id)
                       ?? Games.FirstOrDefault(g => string.Equals(Normalize(g.RootDir), Normalize(entry.RootDir), StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            existing.ExePath = entry.ExePath;
            existing.RootDir = entry.RootDir;
            existing.EngineId = entry.EngineId;
            existing.EngineName = entry.EngineName;
            if (string.IsNullOrWhiteSpace(existing.Title)) existing.Title = entry.Title;
            if (string.IsNullOrWhiteSpace(existing.CoverPath)) existing.CoverPath = entry.CoverPath;
            if (save) Save();
            return existing;
        }
        if (entry.AddedAt == 0) entry.AddedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        Games.Add(entry);
        if (save) Save();
        return entry;
    }

    public void Remove(string id)
    {
        Games.RemoveAll(g => g.Id == id);
        Save();
    }

    public static string ComputeId(string exePath)
    {
        var norm = Normalize(Path.GetFullPath(exePath));
        var hash = MD5.HashData(Encoding.UTF8.GetBytes(norm.ToLowerInvariant()));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static string Normalize(string p)
    {
        try { return Path.GetFullPath(p).TrimEnd('\\', '/'); }
        catch { return p.TrimEnd('\\', '/'); }
    }
}

public sealed class ProjectStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    public static string PathFor(string gameId) => Path.Combine(AppPaths.ProjectsDir, gameId + ".project.json");

    public static TranslationProject? Load(string gameId)
    {
        var f = PathFor(gameId);
        if (!File.Exists(f)) return null;
        try { return JsonSerializer.Deserialize<TranslationProject>(File.ReadAllText(f), Options); }
        catch (Exception ex) { Log.Warn("读取翻译项目失败：" + ex.Message); return null; }
    }

    /// <summary>每个项目保留几份历史备份（轮转，最旧的删掉）。</summary>
    public const int KeepBackups = 5;

    /// <summary>备份目录：data\projects\.backups\&lt;gameId&gt;\</summary>
    public static string BackupDirFor(string gameId) =>
        Path.Combine(AppPaths.ProjectsDir, ".backups", gameId);

    public static void Save(TranslationProject project)
    {
        project.UpdatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        try
        {
            var json = JsonSerializer.Serialize(project, Options);
            var f = PathFor(project.GameId);
            // 保存前先留一份旧版本（内容没变就不留，避免刷出无意义备份）
            BackupBeforeSave(project.GameId, f);
            var tmp = f + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            File.Move(tmp, f, true);
        }
        catch (Exception ex) { Log.Warn("保存翻译项目失败：" + ex.Message); }
    }

    /// <summary>
    /// 把当前文件复制到 .backups\&lt;gameId&gt;\&lt;时间戳&gt;.json，并轮转只留 <see cref="KeepBackups"/> 份。
    /// 一次性写入把项目改坏时（清洗事故就是这么来的），可以拿这里的历史版本回滚。
    /// </summary>
    private static void BackupBeforeSave(string gameId, string currentFile)
    {
        try
        {
            if (!File.Exists(currentFile)) return;
            var dir = BackupDirFor(gameId);
            Directory.CreateDirectory(dir);
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            var dest = Path.Combine(dir, stamp + ".json");
            File.Copy(currentFile, dest, true);

            // 轮转：按名字（含时间戳）排序，删掉超出的最旧备份
            var all = Directory.GetFiles(dir, "*.json").OrderBy(p => Path.GetFileName(p), StringComparer.Ordinal).ToList();
            foreach (var old in all.Take(Math.Max(0, all.Count - KeepBackups)))
            {
                try { File.Delete(old); } catch { }
            }
        }
        catch (Exception ex) { Log.Warn("备份翻译项目失败（继续保存）：" + ex.Message); }
    }

    /// <summary>列出某个项目的历史备份（新→旧）。</summary>
    public static List<(string path, DateTime time)> ListBackups(string gameId)
    {
        var list = new List<(string, DateTime)>();
        try
        {
            var dir = BackupDirFor(gameId);
            if (!Directory.Exists(dir)) return list;
            foreach (var p in Directory.GetFiles(dir, "*.json"))
                list.Add((p, File.GetLastWriteTime(p)));
        }
        catch { }
        return list.OrderByDescending(x => x.Item2).ToList();
    }

    /// <summary>
    /// 用某份备份覆盖当前项目（覆盖前**再备份一次**当前状态，防止"恢复错了也回不去"）。
    /// 返回 (是否成功, 说明, 恢复到的项目)。
    /// </summary>
    public static (bool ok, string message, TranslationProject? project) RestoreBackup(string gameId, string? which = null)
    {
        try
        {
            var backups = ListBackups(gameId);
            if (backups.Count == 0) return (false, "这个项目还没有历史备份", null);
            var pick = which is null
                ? backups[0]
                : backups.FirstOrDefault(b => Path.GetFileName(b.path) == which || Path.GetFileName(b.path).StartsWith(which));
            if (pick.path is null) return (false, $"没找到备份 {which}（用 --backups 看列表）", null);

            var current = PathFor(gameId);
            BackupBeforeSave(gameId, current);      // 先保住现状
            File.Copy(pick.path, current, true);
            var restored = Load(gameId);
            return (true, $"已恢复到 {Path.GetFileName(pick.path)}（覆盖前的版本也备份了）", restored);
        }
        catch (Exception ex) { return (false, "恢复失败：" + ex.Message, null); }
    }

    public static void Delete(string gameId)
    {
        try { File.Delete(PathFor(gameId)); } catch { }
    }
}
