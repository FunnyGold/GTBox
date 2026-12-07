using System.Text;
using System.Text.Json.Nodes;
using GTBox.Core.Models;

namespace GTBox.Core.Engines;

/// <summary>
/// Electron 游戏：读 <c>resources/app.asar</c> 里的 JSON 文本（只读）。
///
/// 只处理 <c>game/**/*.json</c>，跳过：
/// - <c>game/i18n/**</c>（那是译文表，不是原文）
/// - <c>package.json</c> / <c>*.js</c> / 字体 / 图片 / 视频
///
/// 回写尚未实现：Electron 包的完整性校验虽然默认关闭，但重打包要自己重建 asar 头，
/// 先只做"能提取 + 能翻译 + 能导出"，写回留给后续版本。
/// </summary>
public sealed class ElectronAdapter : IEngineAdapter
{
    private const long MaxJsonBytes = 16L * 1024 * 1024;

    public string Id => "electron";
    public string DisplayName => "Electron";
    public bool CanExtract => true;
    public bool CanPatch => false;      // 只读

    /// <summary>找到归档：<c>resources/app.asar</c> 或根目录的 <c>app.asar</c>。</summary>
    public static string? FindAsar(GameEntry game)
    {
        var candidates = new[]
        {
            Path.Combine(game.RootDir, "resources", "app.asar"),
            Path.Combine(game.RootDir, "app.asar")
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    private static bool IsGameJson(string name)
    {
        if (!name.StartsWith("game/", StringComparison.OrdinalIgnoreCase)) return false;
        if (!name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) return false;
        if (name.StartsWith("game/i18n/", StringComparison.OrdinalIgnoreCase)) return false;
        if (name.Contains("node_modules/", StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    public ExtractionResult Extract(GameEntry game, ExtractionOptions options,
        IProgress<string>? progress, CancellationToken ct)
    {
        var result = new ExtractionResult();
        var asarPath = FindAsar(game);
        if (asarPath is null)
        {
            result.Warnings.Add("没找到 resources/app.asar，这不是标准 Electron 打包结构。");
            result.Summary = "没有可读的 app.asar";
            return result;
        }

        AsarArchive archive;
        try
        {
            archive = AsarArchive.Open(asarPath);
        }
        catch (Exception ex)
        {
            result.Warnings.Add($"读取 {Path.GetFileName(asarPath)} 失败：{ex.Message}");
            result.Summary = "app.asar 读取失败";
            return result;
        }

        var jsonEntries = archive.Entries.Where(e => IsGameJson(e.Name)).ToList();
        var i18nCount = archive.Entries.Count(e =>
            e.Name.StartsWith("game/i18n/", StringComparison.OrdinalIgnoreCase) &&
            e.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase));

        foreach (var entry in jsonEntries)
        {
            ct.ThrowIfCancellationRequested();
            if (entry.Size > MaxJsonBytes) continue;
            var rel = "app.asar|" + entry.Name;      // 带 | 的路径 Apply 会跳过（只读）
            try
            {
                var text = Encoding.UTF8.GetString(archive.ReadEntry(entry));
                if (text.Contains('\uFFFD')) continue;   // 不是 UTF-8，跳过而不是瞎猜
                var node = JsonNode.Parse(text);
                int before = result.Segments.Count;
                WalkJson(node, rel, options, result);
                result.FilesScanned++;
                var added = result.Segments.Count - before;
                if (added > 0) progress?.Report($"{entry.Name}：{added} 条");
            }
            catch (Exception ex)
            {
                result.Warnings.Add($"{entry.Name}：{ex.Message}");
            }
        }

        if (i18nCount > 0)
            result.Warnings.Add($"跳过 {i18nCount} 个 game/i18n/*.json（那是已有译文，不是原文）。");

        result.Warnings.Add("Electron 目前只读：译文不会写回 app.asar。可以先在 GTBox 里翻译、导出，再自己打回包里；" +
                            "写回功能会在后续版本加。");

        result.Summary = $"扫描 {result.FilesScanned} 个 JSON（app.asar 内共 {archive.Entries.Count} 个文件），" +
                         $"提取 {result.Segments.Count} 条";
        Log.Info(result.Summary);
        return result;
    }

    /// <summary>像指令/资源 ID（@cg、cg_01、q7_trust_1）而不是剧情的字符串。</summary>
    private static bool LooksLikeId(string s)
    {
        if (s.StartsWith('@') || s.StartsWith('#')) return true;          // @cg、#注释
        if (s.StartsWith("luminati-", StringComparison.OrdinalIgnoreCase)) return true;  // 格式标记
        if (System.Text.RegularExpressions.Regex.IsMatch(s, @"^[a-z0-9]+(-[a-z0-9]+)+$")) return true; // kebab 风格 ID
        if (s.Any(char.IsWhiteSpace)) return false;                        // 有空格基本是文案
        if (s.Contains('_')) return true;                                  // cg_01、q7_trust_1
        if (s.Length <= 3) return true;                                    // 过短，多半是标记
        if (s.All(c => char.IsDigit(c) || c == '.' || c == '-' || c == ':') ) return true;
        return false;
    }

    private static void WalkJson(JsonNode? node, string rel, ExtractionOptions options, ExtractionResult result)
    {
        switch (node)
        {
            case JsonValue v:
                {
                    if (v.GetValueKind() != System.Text.Json.JsonValueKind.String) return;
                    var s = v.GetValue<string>();
                    if (!TextFilter.ShouldTranslate(s, options) || LooksLikeId(s)) return;
                    result.Segments.Add(new Segment
                    {
                        Id = $"{rel}#{result.Segments.Count}",
                        File = rel,
                        Locator = result.Segments.Count.ToString(),
                        Original = s,
                        Kind = "message"
                    });
                    break;
                }
            case JsonArray arr:
                foreach (var item in arr) WalkJson(item, rel, options, result);
                break;
            case JsonObject obj:
                foreach (var (key, value) in obj)
                {
                    // 键名本身也可能是要翻的（菜单/选项标题）；只收"看起来像句子"的短键
                    if (TextFilter.ShouldTranslate(key, options) && key.Length is > 2 and < 60 &&
                        key.Contains(' ') && !key.Contains('_') && !key.Contains('.') && !LooksLikeId(key))
                    {
                        result.Segments.Add(new Segment
                        {
                            Id = $"{rel}#k{result.Segments.Count}",
                            File = rel,
                            Locator = result.Segments.Count.ToString(),
                            Original = key,
                            Kind = "other"
                        });
                    }
                    WalkJson(value, rel, options, result);
                }
                break;
        }
    }

    public PatchResult Apply(GameEntry game, TranslationProject project, PatchOptions options,
        IProgress<string>? progress, CancellationToken ct)
    {
        var result = new PatchResult();
        result.Warnings.Add("Electron 的 app.asar 写回还没实现：这次没有改动任何游戏文件。");
        return result;
    }

    public string? FindSaveDirectory(GameEntry game)
        => null;
}
