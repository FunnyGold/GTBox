using System.IO;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Saves;

namespace GTBox.App;

/// <summary>修改器页用到的存档条目。</summary>
public sealed class SaveFileItem
{
    public string Name { get; init; } = "";
    public string Path { get; init; } = "";
    public long Size { get; init; }
    public DateTime Modified { get; init; }

    public string ModifiedText => Modified.ToString("yyyy-MM-dd HH:mm");
    public string SizeText => Size < 1024 ? Size + " B" : Size < 1024 * 1024 ? $"{Size / 1024.0:F0} KB" : $"{Size / 1024.0 / 1024.0:F1} MB";
    public string Display => $"{Name}    {ModifiedText}    {SizeText}";
}

public static class SaveLocator
{
    public static List<DirectoryInfo> CandidateDirectories(GameEntry game)
    {
        var dirs = new List<DirectoryInfo>();
        void Add(string? p)
        {
            if (string.IsNullOrWhiteSpace(p)) return;
            try
            {
                var d = new DirectoryInfo(p);
                if (d.Exists && dirs.All(x => !x.FullName.Equals(d.FullName, StringComparison.OrdinalIgnoreCase)))
                    dirs.Add(d);
            }
            catch { }
        }

        var adapter = EngineRegistry.Get(game.EngineId);
        Add(adapter.FindSaveDirectory(game));
        Add(Path.Combine(game.RootDir, "www", "save"));
        Add(Path.Combine(game.RootDir, "save"));
        Add(Path.Combine(game.RootDir, "SaveData"));
        Add(Path.Combine(game.RootDir, "Data", "SaveData"));

        // RGSS 常见位置：%APPDATA%\<游戏名>
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        Add(Path.Combine(appData, game.Title));
        Add(Path.Combine(appData, new DirectoryInfo(game.RootDir).Name));
        return dirs;
    }

    public static readonly string[] Extensions =
    {
        "*.rpgsave", "*.rmmzsave", "*.rvdata2", "*.rvdata", "*.rxdata"
    };

    public static List<SaveFileItem> List(GameEntry game)
    {
        var items = new List<SaveFileItem>();
        foreach (var dir in CandidateDirectories(game))
        {
            foreach (var ext in Extensions)
            {
                try
                {
                    foreach (var f in dir.EnumerateFiles(ext, SearchOption.TopDirectoryOnly))
                    {
                        if (items.Any(i => i.Path.Equals(f.FullName, StringComparison.OrdinalIgnoreCase))) continue;
                        items.Add(new SaveFileItem
                        {
                            Name = f.Name,
                            Path = f.FullName,
                            Size = f.Length,
                            Modified = f.LastWriteTime
                        });
                    }
                }
                catch { }
            }
        }
        return items.OrderByDescending(i => i.Modified).ToList();
    }
}
