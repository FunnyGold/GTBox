using System.Text;
using System.Text.RegularExpressions;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.Engines;

/// <summary>
/// 只读文本提取（WOLF 的 .dat、RGSS 的 .rvdata）。这类格式没有公开的写回方案，
/// 这里做“尽量全”的字符串扫描，用于导出翻译文本，不提供回写。
/// </summary>
public sealed class BinaryTextAdapter : IEngineAdapter
{
    private readonly string _mode;
    private static readonly Regex Utf16Runs = new(
        @"[\u0020-\u007E\u00A0-\u00FF\u3000-\u30FF\u4E00-\u9FFF\uFF01-\uFF60\uAC00-\uD7AF]{2,64}", RegexOptions.Compiled);
    private static readonly Regex Utf8Runs = new(
        @"[\u0020-\u007E\u00A0-\u00FF\u3000-\u30FF\u4E00-\u9FFF\uFF01-\uFF60\uAC00-\uD7AF]{2,64}", RegexOptions.Compiled);

    public BinaryTextAdapter(string mode, string display) { _mode = mode; DisplayName = display; }
    public string Id => _mode;
    public string DisplayName { get; }
    public bool CanExtract => true;
    public bool CanPatch => false;

    public ExtractionResult Extract(GameEntry game, ExtractionOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        var result = new ExtractionResult();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in Enumerate(game))
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(game.RootDir, file).Replace('\\', '/');
            try
            {
                var info = new FileInfo(file);
                if (info.Length > 200L * 1024 * 1024) { result.Warnings.Add($"{rel} 过大，跳过"); continue; }
                var bytes = File.ReadAllBytes(file);
                int before = result.Segments.Count;

                void Collect(string text, string kind)
                {
                    foreach (Match m in Utf16Runs.Matches(text))
                    {
                        var s = m.Value.Trim();
                        if (s.Length < 2) continue;
                        if (!TextFilter.ShouldTranslate(s, options)) continue;
                        if (!seen.Add(s)) continue;
                        result.Segments.Add(new Segment
                        {
                            Id = $"{rel}|{m.Index}", File = rel, Locator = "0x" + m.Index.ToString("X"),
                            Original = s, Kind = kind
                        });
                    }
                }

                if (_mode == "wolf")
                {
                    var text = Encoding.Unicode.GetString(bytes);
                    Collect(text, "other");
                }
                else
                {
                    var text = Encoding.UTF8.GetString(bytes);
                    Collect(text, "other");
                }

                result.FilesScanned++;
                var n = result.Segments.Count - before;
                if (n > 0) progress?.Report($"{rel}：{n} 条");
            }
            catch (Exception ex) { result.Warnings.Add($"{rel}：{ex.Message}"); }
        }
        result.Summary = $"只读扫描 {result.FilesScanned} 个数据文件，提取 {result.Segments.Count} 条唯一文本（不支持回写，可导出人工翻译）";
        Log.Info(result.Summary);
        return result;
    }

    public PatchResult Apply(GameEntry game, TranslationProject project, PatchOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        return new PatchResult
        {
            Warnings = { $"{DisplayName} 暂不支持回写，请使用“导出译文 JSON”后交给人工/外部流程处理。" }
        };
    }

    public string? FindSaveDirectory(GameEntry game)
    {
        foreach (var rel in new[] { "SaveData", "Save", "save" })
        {
            var d = Path.Combine(game.RootDir, rel);
            if (Directory.Exists(d)) return d;
        }
        return null;
    }

    private IEnumerable<string> Enumerate(GameEntry game)
    {
        if (_mode == "wolf")
        {
            var dw = Path.Combine(game.RootDir, "Data.wolf");
            if (File.Exists(dw)) yield return dw;
            var data = Path.Combine(game.RootDir, "Data");
            if (Directory.Exists(data))
                foreach (var f in Directory.EnumerateFiles(data, "*.dat", SearchOption.AllDirectories)) yield return f;
            var basic = Path.Combine(game.RootDir, "BasicData");
            if (Directory.Exists(basic))
                foreach (var f in Directory.EnumerateFiles(basic, "*.dat", SearchOption.AllDirectories)) yield return f;
        }
        else
        {
            var data = Path.Combine(game.RootDir, "Data");
            if (Directory.Exists(data))
            {
                foreach (var f in Directory.EnumerateFiles(data, "*.rvdata*", SearchOption.TopDirectoryOnly)) yield return f;
                foreach (var f in Directory.EnumerateFiles(data, "*.rxdata", SearchOption.TopDirectoryOnly)) yield return f;
            }
        }
    }
}

public static class EngineRegistry
{
    private static readonly Dictionary<string, IEngineAdapter> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        ["mv"] = new MvMzAdapter("mv"),
        ["mz"] = new MvMzAdapter("mz"),
        ["renpy"] = new RenpyAdapter(),
        ["tyrano"] = new TagTextAdapter("tyrano", "TyranoBuilder / TyranoScript"),
        ["kirikiri"] = new Xp3Adapter(),
        ["wolf"] = new BinaryTextAdapter("wolf", "WOLF RPG Editor"),
        ["xp"] = new RgssAdapter("xp"),
        ["vx"] = new RgssAdapter("vx"),
        ["vxace"] = new RgssAdapter("vxace"),
        ["electron"] = new ElectronAdapter(),
        ["godot"] = new GodotAdapter(),
        ["unity"] = new UnityAdapter(),
        ["twine"] = new TwineAdapter(),
        ["bsscript"] = new BsscriptAdapter(),
        ["generic"] = new GenericAdapter()
    };

    public static IEngineAdapter Get(string engineId)
    {
        if (Map.TryGetValue(engineId, out var a)) return a;
        return Map["generic"];
    }

    public static bool Supports(string engineId) => Map.ContainsKey(engineId);
}
