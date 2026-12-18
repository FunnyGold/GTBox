using System.Text.RegularExpressions;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.Engines;

/// <summary>
/// TyranoBuilder / Kirikiri 的脚本：一行一句，行尾挂控制标签（[p] [l] [r] 等）。
/// 提取时保留标签，回写时只替换正文。
/// </summary>
public sealed class TagTextAdapter : IEngineAdapter
{
    private static readonly Regex TrailingTags = new(@"(?<tags>(\s*\[[a-zA-Z][^\]]*\]\s*)+)$", RegexOptions.Compiled);
    private static readonly Regex TagOnly = new(@"^\s*(\[[^\]]*\]\s*)+$", RegexOptions.Compiled);

    public TagTextAdapter(string id, string display) { Id = id; DisplayName = display; }

    public string Id { get; }
    public string DisplayName { get; }
    public bool CanExtract => true;
    public bool CanPatch => true;

    public ExtractionResult Extract(GameEntry game, ExtractionOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        var result = new ExtractionResult();
        foreach (var file in EnumerateScripts(game))
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(game.RootDir, file).Replace('\\', '/');
            try
            {
                var (text, _) = EncodingHelper.ReadText(file);
                var lines = text.Replace("\r\n", "\n").Split('\n');
                string speaker = "";
                int added = 0;
                for (int i = 0; i < lines.Length; i++)
                {
                    var raw = lines[i];
                    var trimmed = raw.Trim();
                    if (trimmed.Length == 0) continue;
                    if (trimmed.StartsWith("#"))
                    {
                        speaker = trimmed.TrimStart('#').Trim();
                        continue;
                    }
                    if (trimmed.StartsWith("[") || trimmed.StartsWith("@") || trimmed.StartsWith(";") ||
                        trimmed.StartsWith("*") || trimmed.StartsWith("%") || trimmed.StartsWith("//")) continue;
                    if (TagOnly.IsMatch(trimmed)) continue;
                    var body = TrailingTags.Replace(trimmed, "");
                    if (!TextFilter.ShouldTranslate(body, options)) continue;
                    result.Segments.Add(new Segment
                    {
                        Id = $"{rel}|L{i + 1}",
                        File = rel,
                        Locator = (i + 1).ToString(),
                        Original = body,
                        Kind = "message",
                        Speaker = speaker
                    });
                    added++;
                }
                result.FilesScanned++;
                if (added > 0) progress?.Report($"{rel}：{added} 条");
            }
            catch (Exception ex) { result.Warnings.Add($"{rel}：{ex.Message}"); }
        }
        result.Summary = $"扫描 {result.FilesScanned} 个脚本，提取 {result.Segments.Count} 条文本";
        Log.Info(result.Summary);
        return result;
    }

    public PatchResult Apply(GameEntry game, TranslationProject project, PatchOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        var result = new PatchResult();
        var groups = project.Segments
            .Where(s => !s.Excluded && s.HasTranslation && s.Original != s.Translated)
            .GroupBy(s => s.File, StringComparer.OrdinalIgnoreCase).ToList();
        if (groups.Count == 0) { result.Warnings.Add("没有需要回写的译文"); return result; }

        if (!options.PreviewOnly && options.CreateBackup)
            result.BackupId = new BackupService().Create(game, groups.Select(g => g.Key), "patch", "脚本回写前备份").Id;

        foreach (var group in groups)
        {
            if (!options.Allows(group.Key)) continue;
            ct.ThrowIfCancellationRequested();
            var path = BackupService.SafeCombine(game.RootDir, group.Key);
            if (path is null) { result.Warnings.Add("路径不在游戏目录内，已跳过：" + group.Key); continue; }
            if (!File.Exists(path)) { result.Warnings.Add("文件不存在：" + group.Key); continue; }
            try
            {
                if (!options.PreviewOnly && options.ClearReadOnly) File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
                var (text, enc) = EncodingHelper.ReadText(path);
                var newline = text.Contains("\r\n") ? "\r\n" : "\n";
                var lines = text.Replace("\r\n", "\n").Split('\n');
                int changed = 0;
                foreach (var seg in group)
                {
                    if (!int.TryParse(seg.Locator, out var ln) || ln < 1 || ln > lines.Length) { result.Warnings.Add($"{seg.File} · {seg.Locator} 定位无效，已跳过"); continue; }
                    var raw = lines[ln - 1];
                    var leading = raw[..(raw.Length - raw.TrimStart().Length)];
                    var trimmed = raw.Trim();
                    var body = TrailingTags.Replace(trimmed, "");
                    if (body != seg.Original) { result.Warnings.Add($"{seg.File}:{ln} 原文不匹配，跳过"); continue; }
                    if (!EncodingHelper.CanEncode(enc, seg.Translated))
                    {
                        result.Warnings.Add($"{seg.File}:{ln} 译文里有 {enc.WebName} 表示不了的字，已跳过");
                        continue;
                    }
                    var tags = trimmed[body.Length..];
                    lines[ln - 1] = leading + seg.Translated + tags;
                    changed++;
                }
                if (changed > 0)
                {
                    if (!options.PreviewOnly) EncodingHelper.WriteText(path, string.Join(newline, lines), enc);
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
        foreach (var rel in new[] { "savedata", "save", Path.Combine("data", "save"), Path.Combine("data", "savedata") })
        {
            var d = Path.Combine(game.RootDir, rel);
            if (Directory.Exists(d)) return d;
        }
        return null;
    }

    private IEnumerable<string> EnumerateScripts(GameEntry game)
    {
        var roots = Id == "tyrano"
            ? new[] { Path.Combine(game.RootDir, "data", "scenario"), Path.Combine(game.RootDir, "data", "others") }
            : new[] { game.RootDir };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
        {
            if (!Directory.Exists(root)) continue;
            foreach (var f in Directory.EnumerateFiles(root, "*.ks", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(game.RootDir, f).Replace('\\', '/');
                if (seen.Add(rel)) yield return f;
            }
        }
    }
}
