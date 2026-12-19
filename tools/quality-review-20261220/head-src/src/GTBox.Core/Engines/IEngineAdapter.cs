using GTBox.Core.Models;

namespace GTBox.Core.Engines;

public sealed class EngineInfo
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Family { get; init; } = "";
    public string Note { get; init; } = "";
    public bool CanExtract { get; init; }
    public bool CanPatch { get; init; }
    public bool ReadOnly { get; init; }
}

public interface IEngineAdapter
{
    string Id { get; }
    string DisplayName { get; }
    bool CanExtract { get; }
    bool CanPatch { get; }

    ExtractionResult Extract(GameEntry game, ExtractionOptions options, IProgress<string>? progress, CancellationToken ct);
    PatchResult Apply(GameEntry game, TranslationProject project, PatchOptions options, IProgress<string>? progress, CancellationToken ct);
    string? FindSaveDirectory(GameEntry game);
}

/// <summary>MV/MZ 额外支持：运行时覆盖插件（不改 data）。</summary>
public interface IRuntimeOverlay
{
    (bool ok, string message) InstallOverlay(GameEntry game, TranslationProject project);
    (bool ok, string message) UninstallOverlay(GameEntry game);
    bool IsOverlayInstalled(GameEntry game);
}

public static class EngineCatalog
{
    public static readonly EngineInfo[] All =
    {
        new() { Id = "mv", Name = "RPG Maker MV", Family = "RPG Maker", CanExtract = true, CanPatch = true, Note = "www/data/*.json，完整支持提取与回写" },
        new() { Id = "mz", Name = "RPG Maker MZ", Family = "RPG Maker", CanExtract = true, CanPatch = true, Note = "data/*.json，完整支持提取与回写" },
        new() { Id = "xp", Name = "RPG Maker XP", Family = "RPG Maker", CanExtract = true, CanPatch = true, Note = "RGSS1：Data/*.rxdata，读写" },
        new() { Id = "vx", Name = "RPG Maker VX", Family = "RPG Maker", CanExtract = true, CanPatch = true, Note = "RGSS2：Data/*.rvdata，读写" },
        new() { Id = "vxace", Name = "RPG Maker VX Ace", Family = "RPG Maker", CanExtract = true, CanPatch = true, Note = "RGSS3：Data/*.rvdata2，读写" },
        new() { Id = "rm2k", Name = "RPG Maker 2000/2003", Family = "RPG Maker", CanExtract = false, CanPatch = false, ReadOnly = true, Note = "LDB 二进制，暂不支持" },
        new() { Id = "wolf", Name = "WOLF RPG Editor", Family = "WOLF", CanExtract = true, CanPatch = false, ReadOnly = true, Note = "Data.wolf/.dat 文本只读提取" },
        new() { Id = "renpy", Name = "Ren'Py", Family = "视觉小说", CanExtract = true, CanPatch = true, Note = "game/*.rpy 对白与选项" },
        new() { Id = "tyrano", Name = "TyranoBuilder / TyranoScript", Family = "视觉小说", CanExtract = true, CanPatch = true, Note = "data/scenario/*.ks" },
        new() { Id = "kirikiri", Name = "Kirikiri 2 / Z", Family = "视觉小说", CanExtract = true, CanPatch = true, Note = "散装 .ks + .xp3 解包/重打包（加密条目除外）" },
        new() { Id = "unity", Name = "Unity", Family = "其它", CanExtract = true, CanPatch = false, ReadOnly = true, Note = "*.unity3d/*.bundle/*.assets 的字符串扫描，只读" },
        new() { Id = "godot", Name = "Godot", Family = "其它", CanExtract = true, CanPatch = true, Note = ".pck / exe 内嵌 pck：文本条目可重打包，.scn/.res 仅在不超长时原位替换" },
        new() { Id = "electron", Name = "Electron", Family = "其它", CanExtract = true, CanPatch = true, Note = "resources/app.asar 的 game/**/*.json，提取与重打包" },
        new() { Id = "twine", Name = "Twine / SugarCube（HTML）", Family = "视觉小说", CanExtract = true, CanPatch = true, Note = "单文件 .html：passage 文案 + story JS 字符串，读写" },
        new() { Id = "bsscript", Name = "BISHOP（BSScript）", Family = "视觉小说", CanExtract = true, CanPatch = true, Note = "bsx.dat：NUL 结尾的 SJIS/GBK 字符串，回写只允许等长或更短" },
        new() { Id = "srpg", Name = "SRPG Studio", Family = "其它", CanExtract = false, CanPatch = false, ReadOnly = true, Note = "暂不支持" },
        new() { Id = "generic", Name = "通用文本", Family = "通用", CanExtract = true, CanPatch = true, Note = "扫描 JSON/CSV/TXT/KS 中的可读文本" },
    };

    public static EngineInfo Get(string id) => All.FirstOrDefault(e => e.Id == id) ?? All[^1];
}
