using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.Engines;

/// <summary>通用兜底：扫描 JSON / TXT / CSV / KS 里的可读文本。JSON 与 TXT 支持回写。</summary>
public sealed class GenericAdapter : IEngineAdapter
{
    private const long MaxFileBytes = 24L * 1024 * 1024;
    private static readonly string[] Extensions = { ".json", ".txt", ".csv", ".ks", ".md" };
    private static readonly string[] SkipDirs =
    {
        "node_modules", ".git", "cache", "__pycache__", "plugins",
        // 引擎自带/文档/存档：这些不是剧情文本，扫进来只会让人以为"提取到了"
        "licenses", "license", "renpy", "saves", "save", "_data", "d3d12", "streamingassets",
        "crashlogs", "logs", "replay"
    };

    private static readonly string[] SkipFilePrefixes =
    {
        "readme", "read_me", "changelog", "changes", "license", "licence", "copying", "credits",
        "notice", "version", "third_party", "thirdparty", "save", "slot", "说明", "注意"
    };

    /// <summary>被当成"非游戏文本"跳过的文件数（说明/存档/引擎目录）。</summary>
    public int SkippedNoise { get; private set; }

    public string Id => "generic";
    public string DisplayName => "通用文本";
    public bool CanExtract => true;
    public bool CanPatch => true;

    public ExtractionResult Extract(GameEntry game, ExtractionOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        var result = new ExtractionResult();
        foreach (var file in EnumerateFiles(game))
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(game.RootDir, file).Replace('\\', '/');
            try
            {
                var info = new FileInfo(file);
                if (info.Length > MaxFileBytes) continue;
                var ext = Path.GetExtension(file).ToLowerInvariant();
                int before = result.Segments.Count;
                if (ext == ".json")
                {
                    var (text, _) = EncodingHelper.ReadText(file);
                    var root = JsonNode.Parse(text);
                    WalkJson(root, "", rel, options, result);
                }
                else
                {
                    var (text, _) = EncodingHelper.ReadText(file);
                    var lines = text.Replace("\r\n", "\n").Split('\n');
                    for (int i = 0; i < lines.Length; i++)
                    {
                        var t = lines[i].Trim();
                        if (!TextFilter.ShouldTranslate(t, options)) continue;
                        if (ext == ".csv" && t.StartsWith("#")) continue;
                        result.Segments.Add(new Segment
                        {
                            Id = $"{rel}|L{i + 1}", File = rel, Locator = (i + 1).ToString(),
                            Original = lines[i], Kind = "other"
                        });
                    }
                }
                result.FilesScanned++;
                var n = result.Segments.Count - before;
                if (n > 0) progress?.Report($"{rel}：{n} 条");
            }
            catch (Exception ex) { result.Warnings.Add($"{rel}：{ex.Message}"); }
        }
        result.Summary = $"扫描 {result.FilesScanned} 个文本文件，提取 {result.Segments.Count} 条" +
                         (SkippedNoise > 0 ? $"（已跳过 {SkippedNoise} 个说明/存档类文件）" : "");
        // 打包文件检查要放在"0 条"提示之前：即使提到了散装文本，也可能 99% 内容还在包里
        WarnAboutPackedData(game, result);
        if (result.Segments.Count == 0 && SkippedNoise > 0)
            result.Warnings.Add("这个引擎的正文可能在打包文件里（Unity 的 assets、Godot 的 .pck、Ren'Py 的 .rpa），" +
                                "GTBox 目前只认 MV/MZ、Ren'Py 散装 .rpy、Tyrano、Kirikiri、RGSS 和通用文本/JSON。" +
                                "可以用「外部文件」功能：先用对应工具导出文本，再用 GTBox 翻译。");
        Log.Info(result.Summary);
        return result;
    }

    /// <summary>
    /// 提示"主要内容在打包文件里"。
    /// 典型例子：鬼父2 的 GameData\data0..4.pack 合计 462 MB，散装文本只有 145 条——
    /// 不解释的话用户会以为提取成功了。
    /// </summary>
    private static void WarnAboutPackedData(GameEntry game, ExtractionResult result)
    {
        long total = 0;
        var names = new List<string>();
        var dirs = new List<string> { game.RootDir };
        dirs.Add(Path.Combine(game.RootDir, "GameData"));
        if (!string.IsNullOrWhiteSpace(game.ExePath))
        {
            var exeDir = Path.GetDirectoryName(game.ExePath);
            if (!string.IsNullOrEmpty(exeDir)) dirs.Add(exeDir);
        }
        foreach (var dir in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(dir)) continue;
            try
            {
                foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.TopDirectoryOnly))
                {
                    var ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext is not (".pack" or ".xp3" or ".ipack" or ".arc" or ".pak" or ".rvdata2a")) continue;
                    var len = new FileInfo(f).Length;
                    if (len < 1L << 20) continue;                 // 小于 1 MB 的当配置/资源，忽略
                    total += len;
                    names.Add($"{Path.GetFileName(f)}（{len / 1048576.0:0.#} MB）");
                }
            }
            catch { }
        }
        if (total == 0) return;
        var list = string.Join("、", names.Take(5)) + (names.Count > 5 ? $" 等 {names.Count} 个" : "");
        // 能认出具体归档格式就说得更准（如鬼父2 的 BISHOP/BLUE GALE FilePackVer3.0 + KeyFile）
        var specific = FilePackProbe.DescribeDirectory(Path.Combine(game.RootDir, "GameData"))
                       ?? FilePackProbe.DescribeDirectory(game.RootDir);
        if (specific is not null)
        {
            result.Warnings.Add($"⚠ {specific}\n（文件：{list}，合计 {total / 1048576.0:0} MB；" +
                                $"当前这些条目（{result.Segments.Count} 条）几乎肯定不是全部正文。）");
            return;
        }
        result.Warnings.Add(
            $"⚠ 这个游戏的主要内容在打包文件里：{list}，合计 {total / 1048576.0:0} MB。" +
            $"GTBox 读不了这种格式，所以现在这些条目（{result.Segments.Count} 条）几乎肯定不是全部正文。" +
            "如果这类包能解密/解开（例如 Kirikiri 的 additional.xp3 覆盖机制），才好继续。");
    }

    private static void WalkJson(JsonNode? node, string path, string rel, ExtractionOptions options, ExtractionResult result)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var kv in obj)
                    WalkJson(kv.Value, string.IsNullOrEmpty(path) ? kv.Key : path + "." + kv.Key, rel, options, result);
                break;
            case JsonArray arr:
                for (int i = 0; i < arr.Count; i++)
                    WalkJson(arr[i], $"{path}[{i}]", rel, options, result);
                break;
            case JsonValue v:
                if (v.TryGetValue<string>(out var s) && TextFilter.ShouldTranslate(s, options))
                {
                    result.Segments.Add(new Segment
                    {
                        Id = $"{rel}|{path}", File = rel, Locator = path, Original = s, Kind = "other"
                    });
                }
                break;
        }
    }

    public PatchResult Apply(GameEntry game, TranslationProject project, PatchOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        var result = new PatchResult();
        var groups = project.Segments
            .Where(s => !s.Excluded && s.HasTranslation && s.Original != s.Translated)
            .GroupBy(s => s.File, StringComparer.OrdinalIgnoreCase).ToList();
        if (groups.Count == 0) { result.Warnings.Add("没有需要回写的译文"); return result; }

        if (!options.PreviewOnly && options.CreateBackup)
            result.BackupId = new BackupService().Create(game, groups.Select(g => g.Key), "patch", "通用文本回写前备份").Id;

        foreach (var group in groups)
        {
            if (!options.Allows(group.Key)) continue;
            ct.ThrowIfCancellationRequested();
            var path = BackupService.SafeCombine(game.RootDir, group.Key);
            if (path is null) { result.Warnings.Add("路径不在游戏目录内，已跳过：" + group.Key); continue; }
            if (!File.Exists(path)) { result.Warnings.Add("文件不存在：" + group.Key); continue; }
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".csv") { result.Warnings.Add($"{group.Key}：CSV 仅支持导出，不回写"); continue; }
            try
            {
                if (!options.PreviewOnly && options.ClearReadOnly) File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
                int changed = 0;
                if (ext == ".json")
                {
                    var (text, enc) = EncodingHelper.ReadText(path);
                    var root = JsonNode.Parse(text);
                    foreach (var seg in group)
                    {
                        var cur = JsonPath.AsString(JsonPath.Resolve(root, seg.Locator));
                        if (cur != seg.Original) { result.Warnings.Add($"{seg.File}::{seg.Locator} 原文不匹配，跳过"); continue; }
                        if (!EncodingHelper.CanEncode(enc, seg.Translated))
                        {
                            result.Warnings.Add($"{seg.File}::{seg.Locator} 译文里有 {enc.WebName} 表示不了的字，已跳过");
                            continue;
                        }
                        if (JsonPath.TrySet(root, seg.Locator, seg.Translated)) changed++;
                    }
                    if (changed > 0)
                        if (!options.PreviewOnly) EncodingHelper.WriteText(path, root!.ToJsonString(new JsonSerializerOptions { WriteIndented = text.Contains('\n'), Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }),
                            enc);
                }
                else
                {
                    var (text, enc) = EncodingHelper.ReadText(path);
                    var newline = text.Contains("\r\n") ? "\r\n" : "\n";
                    var lines = text.Replace("\r\n", "\n").Split('\n');
                    foreach (var seg in group)
                    {
                        if (!int.TryParse(seg.Locator, out var ln) || ln < 1 || ln > lines.Length) { result.Warnings.Add($"{seg.File} · {seg.Locator} 定位无效，已跳过"); continue; }
                        if (lines[ln - 1] != seg.Original) { result.Warnings.Add($"{seg.File}:{ln} 原文不匹配，跳过"); continue; }
                        if (!EncodingHelper.CanEncode(enc, seg.Translated))
                        {
                            result.Warnings.Add($"{seg.File}:{ln} 译文里有 {enc.WebName} 表示不了的字，已跳过");
                            continue;
                        }
                        lines[ln - 1] = seg.Translated;
                        changed++;
                    }
                    if (changed > 0 && !options.PreviewOnly) EncodingHelper.WriteText(path, string.Join(newline, lines), enc);
                }
                if (changed > 0)
                {
                    result.ChangedPaths.Add(group.Key);
                    result.FilesChanged++;
                    result.ValuesChanged += changed;
                    progress?.Report($"{group.Key}：{changed} 条");
                }
            }
            catch (Exception ex) { result.Warnings.Add($"{group.Key} 回写失败：{ex.Message}"); }
        }
        Log.Info(result.Summary);
        return result;
    }

    public string? FindSaveDirectory(GameEntry game)
    {
        foreach (var rel in new[] { "save", "saves", "savedata" })
        {
            var d = Path.Combine(game.RootDir, rel);
            if (Directory.Exists(d)) return d;
        }
        return null;
    }

    private IEnumerable<string> EnumerateFiles(GameEntry game)
    {
        var seen = 0;
        foreach (var ext in Extensions)
        {
            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(game.RootDir, "*" + ext, SearchOption.AllDirectories);
            }
            catch { continue; }
            foreach (var f in files)
            {
                var rel = Path.GetRelativePath(game.RootDir, f);
                var lower = rel.ToLowerInvariant();
                var segments = lower.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
                var dirSegments = segments.Length > 0 ? segments[..^1] : Array.Empty<string>();
                if (dirSegments.Any(seg => SkipDirs.Contains(seg)) ||
                    dirSegments.Any(seg => seg.EndsWith("_data", StringComparison.Ordinal)))   // Unity 的 xxx_Data
                {
                    SkippedNoise++;
                    continue;
                }
                var name = Path.GetFileName(lower);
                if (SkipFilePrefixes.Any(p => name.StartsWith(p, StringComparison.Ordinal)))
                {
                    SkippedNoise++;
                    continue;
                }
                if (rel.StartsWith("GTBox", StringComparison.OrdinalIgnoreCase)) continue;
                if (seen++ > 600) yield break;
                yield return f;
            }
        }
    }
}
