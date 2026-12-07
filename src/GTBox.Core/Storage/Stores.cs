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

    public GameEntry AddOrUpdate(GameEntry entry)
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
            Save();
            return existing;
        }
        if (entry.AddedAt == 0) entry.AddedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        Games.Add(entry);
        Save();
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

    public static void Save(TranslationProject project)
    {
        project.UpdatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        try
        {
            var json = JsonSerializer.Serialize(project, Options);
            var f = PathFor(project.GameId);
            var tmp = f + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            File.Move(tmp, f, true);
        }
        catch (Exception ex) { Log.Warn("保存翻译项目失败：" + ex.Message); }
    }

    public static void Delete(string gameId)
    {
        try { File.Delete(PathFor(gameId)); } catch { }
    }
}
