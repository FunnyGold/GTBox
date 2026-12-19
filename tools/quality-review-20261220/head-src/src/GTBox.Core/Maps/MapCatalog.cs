using System.Text.Json;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Saves;

namespace GTBox.Core.Maps;

public sealed class MapInfoItem
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string FileName => MapCatalog.FileNameOf(Id);
    public string Display => Id + "：" + (string.IsNullOrWhiteSpace(Name) ? "(未命名)" : Name);
}

/// <summary>读游戏的 MapInfos.json，得到地图 id → 名称（用于"只翻当前地图"）。</summary>
public static class MapCatalog
{
    public static string FileNameOf(int id) => "Map" + id.ToString("D3") + ".json";

    public static List<MapInfoItem> Load(GameEntry game)
    {
        var dataDir = game.EngineId.Equals("mv", StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(game.RootDir, "www", "data")
            : Path.Combine(game.RootDir, "data");
        var path = Path.Combine(dataDir, "MapInfos.json");
        var result = new List<MapInfoItem>();
        if (!File.Exists(path)) return result;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return result;
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                if (el.ValueKind != JsonValueKind.Object) continue;
                if (!el.TryGetProperty("id", out var idEl) || idEl.ValueKind != JsonValueKind.Number) continue;
                var id = idEl.GetInt32();
                var name = el.TryGetProperty("name", out var nameEl) && nameEl.ValueKind == JsonValueKind.String
                    ? nameEl.GetString() ?? ""
                    : "";
                result.Add(new MapInfoItem { Id = id, Name = name });
            }
        }
        catch (Exception ex)
        {
            Log.Warn("读取 MapInfos.json 失败：" + ex.Message);
        }
        return result.OrderBy(m => m.Id).ToList();
    }

    /// <summary>从 startId 起，按 id 顺序取接下来的 count 张已存在地图（中间缺号不影响）。</summary>
    public static List<int> Range(IEnumerable<MapInfoItem> maps, int startId, int count)
        => maps.Where(m => m.Id >= startId)
               .OrderBy(m => m.Id)
               .Take(Math.Max(1, count))
               .Select(m => m.Id)
               .ToList();

    /// <summary>从 startId 到地图尾部的全部地图（按 id 升序）。</summary>
    public static List<int> From(IEnumerable<MapInfoItem> maps, int startId)
        => maps.Where(m => m.Id >= startId).OrderBy(m => m.Id).Select(m => m.Id).ToList();
    /// <summary>判断一个项目内的相对路径是否属于某张地图。</summary>
    public static bool IsMapFile(string relativePath, int mapId)
        => relativePath.EndsWith(FileNameOf(mapId), StringComparison.OrdinalIgnoreCase);
    /// <summary>从最近一个存档里读"当前地图"，读不到返回 null。</summary>
    public static int? CurrentMapFromSaves(GameEntry game)
    {
        try
        {
            foreach (var file in EnumerateSaves(game))
            {
                try
                {
                    if (RgssSaveDocument.IsRgssSave(file))
                    {
                        var doc = RgssSaveDocument.Load(file);
                        var mapId = doc.Doc.Scalars.FirstOrDefault(s => s.ClassName == "Game_Map" && s.Ivar == "@map_id");
                        if (mapId != null && mapId.IntValue > 0) return (int)mapId.IntValue;
                    }
                    else
                    {
                        var engine = game.EngineId is "mz" ? "mz" : "mv";
                        var doc = RpgMakerSave.Load(file, engine);
                        var node = doc.Json.Find("map._mapId");
                        var value = node?.AsNumber();
                        if (value is > 0) return (int)value;
                    }
                }
                catch { }
            }
        }
        catch { }
        return null;
    }

    private static IEnumerable<string> EnumerateSaves(GameEntry game)
    {
        var dirs = new List<string>();
        void Add(string? p)
        {
            if (!string.IsNullOrWhiteSpace(p) && Directory.Exists(p) && !dirs.Contains(p, StringComparer.OrdinalIgnoreCase))
                dirs.Add(p);
        }

        try { Add(EngineRegistry.Get(game.EngineId).FindSaveDirectory(game)); } catch { }
        Add(Path.Combine(game.RootDir, "www", "save"));
        Add(Path.Combine(game.RootDir, "save"));
        Add(Path.Combine(game.RootDir, "SaveData"));
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        Add(Path.Combine(appData, game.Title));
        Add(Path.Combine(appData, new DirectoryInfo(game.RootDir).Name));

        foreach (var dir in dirs)
        {
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(dir, "*", SearchOption.TopDirectoryOnly); }
            catch { continue; }
            foreach (var f in files)
            {
                var ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext is ".rpgsave" or ".rmmzsave" or ".rvdata2" or ".rvdata" or ".rxdata") yield return f;
            }
        }
    }
}
