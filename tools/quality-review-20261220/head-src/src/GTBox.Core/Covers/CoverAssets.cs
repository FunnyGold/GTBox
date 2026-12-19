using System.Text.Json;
using GTBox.Core.Models;
using GTBox.Core.Saves;

namespace GTBox.Core.Covers;

public enum CoverAssetKind
{
    File,
    PckEntry,
    ExeIcon
}

/// <summary>一个封面素材候选。</summary>
public sealed class CoverAsset
{
    public CoverAssetKind Kind { get; init; }
    public string Path { get; init; } = "";          // 文件路径，或 exe 路径
    public string EntryName { get; init; } = "";     // pck 内部路径
    public string Source { get; init; } = "";        // 中文描述，用于界面提示
    public long Size { get; init; }

    public override string ToString() => $"{Source}:{(Kind == CoverAssetKind.PckEntry ? EntryName : Path)}";

    /// <summary>读出图片字节（ExeIcon 走 App 层，这里返回 null）。</summary>
    public byte[]? ReadBytes()
    {
        try
        {
            switch (Kind)
            {
                case CoverAssetKind.File:
                    return File.Exists(Path) ? File.ReadAllBytes(Path) : null;
                case CoverAssetKind.PckEntry:
                {
                    var pck = GodotPck.Read(Path);
                    var entry = pck.Entries.FirstOrDefault(
                        e => e.Path.Equals(EntryName, StringComparison.OrdinalIgnoreCase));
                    return entry is null ? null : pck.ReadData(entry);
                }
                default:
                    return null;
            }
        }
        catch { return null; }
    }
}

/// <summary>
/// 从游戏自己的文件里找封面（标题画面、图标等），找不到再让调用方去截图。
/// 只负责「找到图片」，不解码、不落盘。
/// </summary>
public static class CoverAssets
{
    private static readonly string[] GenericNames =
    {
        "cover.png", "cover.jpg", "cover.jpeg", "icon.png", "icon.jpg",
        "title.png", "title.jpg", "splash.png", "splash.jpg"
    };

    /// <summary>按优先级返回候选（越靠前越像封面）。</summary>
    public static List<CoverAsset> Find(GameEntry game)
    {
        var list = new List<CoverAsset>();
        var root = game.RootDir;
        if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return list;

        try
        {
            switch (game.EngineId)
            {
                case "mv":
                case "mz":
                    AddMvMz(list, root);
                    break;
                case "godot":
                    AddGodot(list, root);
                    break;
                case "renpy":
                    AddRenPy(list, root);
                    break;
                case "rgss":
                    AddRgss(list, root);
                    break;
                case "srpg":
                    AddSrpg(list, root);
                    break;
            }
            AddGeneric(list, root);
        }
        catch { /* 找封面失败不能影响别的功能 */ }

        // 去重，保留首次出现顺序
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return list.Where(a => seen.Add(a.ToString())).ToList();
    }

    /// <summary>RPG Maker 的加密资源（.png_ 之类）改不了，直接跳过。</summary>
    private static bool IsEncryptedAsset(byte[] bytes)
        => bytes.Length >= 4 && bytes[0] == 0x52 && bytes[1] == 0x50 && bytes[2] == 0x47 && bytes[3] == 0x4D;

    /// <summary>取第一个能读出内容的素材。</summary>
    public static (byte[] bytes, string source)? ReadFirst(GameEntry game, int minBytes = 512)
    {
        foreach (var asset in Find(game))
        {
            if (asset.Kind == CoverAssetKind.ExeIcon) continue;
            var bytes = asset.ReadBytes();
            if (bytes is { Length: > 0 } && bytes.Length >= minBytes && !IsEncryptedAsset(bytes))
                return (bytes, asset.Source);
        }
        return null;
    }

    // ───────────────────────── 各引擎 ─────────────────────────

    private static void AddMvMz(List<CoverAsset> list, string root)
    {
        var www = Directory.Exists(Path.Combine(root, "www")) ? Path.Combine(root, "www") : root;
        var titleDir = Path.Combine(www, "img", "titles1");

        // System.json 的 title1Name 最准
        var system = Path.Combine(www, "data", "System.json");
        string? titleName = null;
        if (File.Exists(system))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(system));
                if (doc.RootElement.TryGetProperty("title1Name", out var name) &&
                    name.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(name.GetString()))
                {
                    titleName = name.GetString()!;
                    foreach (var candidate in new[]
                             {
                                 Path.Combine(titleDir, titleName),
                                 Path.Combine(titleDir, Path.ChangeExtension(titleName, ".png")),
                                 Path.Combine(titleDir, Path.ChangeExtension(titleName, ".jpg")),
                                 Path.Combine(titleDir, Path.ChangeExtension(titleName, ".webp"))
                             })
                    {
                        if (AddIfExists(list, candidate, "标题画面")) break;
                    }
                }
            }
            catch { }
        }

        // 扩展名被改过（.png_）时按文件名前缀找，取最大的那张
        if (titleName is not null && Directory.Exists(titleDir))
        {
            try
            {
                var hit = Directory.EnumerateFiles(titleDir)
                    .Where(LooksLikeImage)
                    .Where(f => Path.GetFileName(f).StartsWith(titleName, StringComparison.OrdinalIgnoreCase))
                    .Select(f => new FileInfo(f))
                    .Where(f => f.Length > 0)
                    .OrderByDescending(f => f.Length)
                    .FirstOrDefault();
                if (hit is not null && list.All(a => !a.Path.Equals(hit.FullName, StringComparison.OrdinalIgnoreCase)))
                    list.Add(new CoverAsset
                    {
                        Kind = CoverAssetKind.File, Path = hit.FullName, Source = "标题画面", Size = hit.Length
                    });
            }
            catch { }
        }

        AddLargestInDir(list, titleDir, "标题画面", 2);
        AddIfExists(list, Path.Combine(www, "icon", "icon.png"), "程序图标");
    }

    private static void AddGodot(List<CoverAsset> list, string root)
    {
        AddIfExists(list, Path.Combine(root, "icon.png"), "程序图标");
        AddIfExists(list, Path.Combine(root, "icon.svg.png"), "程序图标");

        var pckPath = FindPck(root);
        if (pckPath is null) return;
        try
        {
            var pck = GodotPck.Read(pckPath);
            foreach (var want in new[] { "icon.png", "icon.svg.png", "splash.png", "boot_splash.png" })
            {
                var hit = pck.Entries.FirstOrDefault(
                    e => e.Path.Equals(want, StringComparison.OrdinalIgnoreCase));
                if (hit is null) continue;
                list.Add(new CoverAsset
                {
                    Kind = CoverAssetKind.PckEntry, Path = pckPath,
                    EntryName = hit.Path, Source = "包内图标", Size = (long)hit.Size
                });
            }
        }
        catch { }
    }

    private static void AddRenPy(List<CoverAsset> list, string root)
    {
        foreach (var rel in new[]
                 {
                     @"game\gui\main_menu.png", @"gui\main_menu.png",
                     @"game\gui\window_icon.png", @"gui\window_icon.png",
                     @"icon.png", @"game\icon.png"
                 })
            AddIfExists(list, Path.Combine(root, rel), "标题画面");
    }

    private static void AddRgss(List<CoverAsset> list, string root)
    {
        AddLargestInDir(list, Path.Combine(root, "Graphics", "Titles"), "标题画面", 2);
        AddIfExists(list, Path.Combine(root, "Graphics", "System", "Title.png"), "标题画面");
        AddIfExists(list, Path.Combine(root, "Graphics", "System", "Icon.png"), "程序图标");
    }

    private static void AddSrpg(List<CoverAsset> list, string root)
    {
        AddIfExists(list, Path.Combine(root, "icon.png"), "程序图标");
        AddIfExists(list, Path.Combine(root, "data", "icon.png"), "程序图标");
    }

    private static void AddGeneric(List<CoverAsset> list, string root)
    {
        foreach (var name in GenericNames)
            AddIfExists(list, Path.Combine(root, name), "封面图片");
    }

    // ───────────────────────── 工具 ─────────────────────────

    /// <summary>改过扩展名的图也要认（汉化/解包工具常把 .png 改成 .png_）。</summary>
    private static bool LooksLikeImage(string path)
    {
        var ext = Path.GetExtension(path).TrimEnd('_').ToLowerInvariant();
        return ext is ".png" or ".jpg" or ".jpeg" or ".webp" or ".bmp" or ".gif";
    }

    private static bool AddIfExists(List<CoverAsset> list, string path, string source)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length == 0) return false;
            list.Add(new CoverAsset
            {
                Kind = CoverAssetKind.File, Path = info.FullName, Source = source, Size = info.Length
            });
            return true;
        }
        catch { return false; }
    }

    private static void AddLargestInDir(List<CoverAsset> list, string dir, string source, int take)
    {
        if (!Directory.Exists(dir)) return;
        try
        {
            var files = Directory.EnumerateFiles(dir)
                .Where(LooksLikeImage)
                .Select(f => new FileInfo(f))
                .Where(f => f.Length > 0)
                .OrderByDescending(f => f.Length)
                .Take(take);
            foreach (var f in files)
                list.Add(new CoverAsset
                {
                    Kind = CoverAssetKind.File, Path = f.FullName, Source = source, Size = f.Length
                });
        }
        catch { }
    }

    public static string? FindPck(string root)
    {
        try
        {
            return Directory.EnumerateFiles(root, "*.pck", SearchOption.TopDirectoryOnly)
                .Select(f => new FileInfo(f))
                .Where(f => f.Length > 0)
                .OrderByDescending(f => f.Length)
                .FirstOrDefault()?.FullName;
        }
        catch { return null; }
    }
}
