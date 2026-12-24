using System.Text;
using System.Text.RegularExpressions;
using GTBox.Core.Kirikiri;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.Engines;

/// <summary>
/// Kirikiri / TVP：优先处理 .xp3 归档里的 .ks 剧本（解包 → 改文本 → 重打包），
/// 同时也处理散装 .ks。重打包时未修改的条目按原始字节保留（加密条目也不会被破坏）。
/// </summary>
public sealed class Xp3Adapter : IEngineAdapter
{
    private static readonly Regex TrailingTags = new(@"(?<tags>(\s*\[[a-zA-Z][^\]]*\]\s*)+)$", RegexOptions.Compiled);
    private static readonly Regex TagOnly = new(@"^\s*(\[[^\]]*\]\s*)+$", RegexOptions.Compiled);

    public string Id => "kirikiri";
    public string DisplayName => "Kirikiri 2 / Z";
    public bool CanExtract => true;
    public bool CanPatch => true;

    // ───────────────────────── 提取 ─────────────────────────

    public ExtractionResult Extract(GameEntry game, ExtractionOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        var result = new ExtractionResult();
        foreach (var path in EnumerateArchives(game).ToList())
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(game.RootDir, path).Replace('\\', '/');
            Xp3Archive arc;
            try { arc = Xp3Archive.Open(path); }
            catch (Exception ex)
            {
                // 实测：这类包是"文件表加密 + 条目压缩"。原始字节扫描试过多种判据，
                // 要么全是压缩数据解出来的垃圾，要么把真实文本一起滤掉——不可用，所以不做。
                // 唯一可靠的路是先解密索引（见交接文档的 C 项）。
                result.Warnings.Add($"{rel} 打不开：{ex.Message}" +
                                    "（这类包通常是文件表加密；整包内容也大多压缩，硬扫原始字节拿不到可用文本，" +
                                    "需要先解密索引才能提取。）");
                continue;
            }

            int before = result.Segments.Count;
            int encrypted = 0, read = 0;
            foreach (var entry in arc.Entries)
            {
                if (entry.Extension != ".ks") continue;
                if (entry.Encrypted) { encrypted++; continue; }
                try
                {
                    var bytes = arc.Read(entry);
                    var (text, _) = DecodeScript(bytes);
                    AddSegments(result, $"{rel}::{entry.Name}", text, options);
                    read++;
                }
                catch (Exception ex) { result.Warnings.Add($"{rel}::{entry.Name} 读取失败：{ex.Message}"); }
            }
            result.FilesScanned++;
                // 同 MV/MZ：说"扫到 N 条文本"，避免被读成"项目里新增了 N 条"
                progress?.Report($"{rel}：{read} 个脚本，扫到 {result.Segments.Count - before} 条文本");
            if (encrypted > 0)
                result.Warnings.Add($"{rel} 有 {encrypted} 个加密 .ks 条目，无法读取（需要该游戏的 XP3 解密方案）。");
        }

        // 散装 .ks
        foreach (var file in EnumerateLooseScripts(game))
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(game.RootDir, file).Replace('\\', '/');
            try
            {
                var (text, _) = DecodeScript(File.ReadAllBytes(file));
                int before = result.Segments.Count;
                AddSegments(result, rel, text, options);
                result.FilesScanned++;
                if (result.Segments.Count > before) progress?.Report($"{rel}：{result.Segments.Count - before} 条");
            }
            catch (Exception ex) { result.Warnings.Add($"{rel}：{ex.Message}"); }
        }

        result.Summary = $"扫描 {result.FilesScanned} 个 Kirikiri 资源，提取 {result.Segments.Count} 条文本";
        Log.Info(result.Summary);
        return result;
    }

    private static void AddSegments(ExtractionResult result, string fileKey, string text, ExtractionOptions options)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        string speaker = "";
        for (int i = 0; i < lines.Length; i++)
        {
            var raw = lines[i];
            var trimmed = raw.Trim();
            if (trimmed.Length == 0) continue;
            if (trimmed.StartsWith("#")) { speaker = trimmed.TrimStart('#').Trim(); continue; }
            if (trimmed.StartsWith("[") || trimmed.StartsWith("@") || trimmed.StartsWith(";") ||
                trimmed.StartsWith("*") || trimmed.StartsWith("%") || trimmed.StartsWith("//")) continue;
            if (TagOnly.IsMatch(trimmed)) continue;
            var body = TrailingTags.Replace(trimmed, "");
            if (!TextFilter.ShouldTranslate(body, options)) continue;
            result.Segments.Add(new Segment
            {
                Id = $"{fileKey}|L{i + 1}",
                File = fileKey,
                Locator = (i + 1).ToString(),
                Original = body,
                Kind = "message",
                Speaker = speaker
            });
        }
    }

    // ───────────────────────── 回写 ─────────────────────────

    public PatchResult Apply(GameEntry game, TranslationProject project, PatchOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        var result = new PatchResult();
        var candidates = project.Segments
            .Where(s => !s.Excluded && s.HasTranslation && s.Original != s.Translated)
            .ToList();
        // 「索引加密的 xp3」里扫出来的片段定位是 raw:偏移，没有条目边界，写不了
        var rawCount = candidates.Count(s => s.Locator.StartsWith("raw:", StringComparison.Ordinal));
        if (rawCount > 0)
        {
            result.Warnings.Add($"有 {rawCount} 条来自「索引加密的 xp3」的原始扫描，无法回写（要先解密索引）。已跳过。");
            candidates = candidates.Where(s => !s.Locator.StartsWith("raw:", StringComparison.Ordinal)).ToList();
        }
        var groups = candidates.GroupBy(s => s.File, StringComparer.OrdinalIgnoreCase).ToList();
        if (groups.Count == 0) { result.Warnings.Add("没有需要回写的译文"); return result; }

        var archiveGroups = groups.Where(g => g.Key.Contains("::")).ToList();
        var looseGroups = groups.Where(g => !g.Key.Contains("::")).ToList();
        var backupFiles = archiveGroups.Select(g => g.Key.Split("::")[0])
            .Concat(looseGroups.Select(g => g.Key)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        if (!options.PreviewOnly && options.CreateBackup)
            result.BackupId = BackupService.NormalizeBackupId(new BackupService().Create(game, backupFiles, "patch", "XP3 回写前备份").Id);

        foreach (var group in archiveGroups)
        {
            ct.ThrowIfCancellationRequested();
            var parts = group.Key.Split("::", 2);
            var xp3Rel = parts[0];
            if (!options.Allows(xp3Rel)) continue;
            var entryName = parts[1];
            var xp3Path = BackupService.SafeCombine(game.RootDir, xp3Rel);
            if (xp3Path is null) { result.Warnings.Add("路径不在游戏目录内，已跳过：" + xp3Rel); continue; }
            if (!File.Exists(xp3Path)) { result.Warnings.Add("归档不存在：" + xp3Rel); continue; }
            try
            {
                var arc = Xp3Archive.Open(xp3Path);
                var target = arc.Entries.FirstOrDefault(e => e.Name == entryName);
                if (target is null) { result.Warnings.Add($"{group.Key} 条目不存在"); continue; }
                if (target.Encrypted) { result.Warnings.Add($"{group.Key} 条目已加密，跳过"); continue; }

                var (text, enc) = DecodeScript(arc.Read(target));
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
                    if (body != seg.Original) { result.Warnings.Add($"{group.Key}:{ln} 原文不匹配，跳过"); continue; }
                    var tags = trimmed[body.Length..];
                    lines[ln - 1] = leading + seg.Translated + tags;
                    changed++;
                }
                if (changed == 0) continue;

                var newText = string.Join(newline, lines);
                var newBytes = enc.GetBytes(newText);
                var compress = target.Segments.Any(s => s.IsCompressed);

                // 重建：未修改条目按原始字节保留
                var newEntries = new List<Xp3NewEntry>();
                foreach (var e in arc.Entries)
                {
                    if (e.Name == entryName) newEntries.Add(Xp3NewEntry.FromData(e.Name, newBytes, compress));
                    else newEntries.Add(Xp3NewEntry.FromRaw(e, arc.ReadPackedSegments(e)));
                }
                if (!options.PreviewOnly) Xp3Builder.Build(xp3Path, newEntries);

                result.ChangedPaths.Add(xp3Rel);

                result.FilesChanged++;
                result.ValuesChanged += changed;
                progress?.Report($"{xp3Rel}::{entryName}：{changed} 条（已重打包）");
            }
            catch (Exception ex)
            {
                result.Warnings.Add($"{group.Key} 回写失败：{ex.Message}");
            }
        }

        // 散装脚本
        foreach (var group in looseGroups)
        {
            if (!options.Allows(group.Key)) continue;
            ct.ThrowIfCancellationRequested();
            var path = BackupService.SafeCombine(game.RootDir, group.Key);
            if (!File.Exists(path)) { result.Warnings.Add("文件不存在：" + group.Key); continue; }
            try
            {
                if (!options.PreviewOnly && options.ClearReadOnly) File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
                var (text, enc) = DecodeScript(File.ReadAllBytes(path));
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
                    if (body != seg.Original) { result.Warnings.Add($"{group.Key}:{ln} 原文不匹配，跳过"); continue; }
                    lines[ln - 1] = leading + seg.Translated + trimmed[body.Length..];
                    changed++;
                }
                if (changed > 0)
                {
                    if (!options.PreviewOnly) File.WriteAllBytes(path, enc.GetBytes(string.Join(newline, lines)));
                    result.ChangedPaths.Add(group.Key);
                    result.FilesChanged++;
                    result.ValuesChanged += changed;
                }
            }
            catch (Exception ex) { result.Warnings.Add($"{group.Key} 回写失败：{ex.Message}"); }
        }

        Log.Info(result.Summary);
        return result;
    }

    public string? FindSaveDirectory(GameEntry game)
    {
        foreach (var rel in new[] { "savedata", "save", Path.Combine("data", "save") })
        {
            var d = Path.Combine(game.RootDir, rel);
            if (Directory.Exists(d)) return d;
        }
        return null;
    }

    // ───────────────────────── 工具 ─────────────────────────

    internal static (string text, Encoding encoding) DecodeScript(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return (Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3), new UTF8Encoding(false));
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return (Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2), Encoding.Unicode);
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return (Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2), Encoding.BigEndianUnicode);

        // 没有 BOM 时：大量奇数位为 0 → 当成 UTF-16LE
        int zeros = 0, pairs = 0;
        for (int i = 0; i + 1 < bytes.Length && i < 4000; i += 2)
        {
            pairs++;
            if (bytes[i + 1] == 0) zeros++;
        }
        if (pairs > 8 && zeros > pairs * 0.6)
            return (Encoding.Unicode.GetString(bytes), Encoding.Unicode);

        // 无 BOM：严格 UTF-8 → Shift-JIS → 宽松 UTF-8
        return EncodingHelper.DecodeBytes(bytes);
    }

    private static IEnumerable<string> EnumerateArchives(GameEntry game)
    {
        if (!Directory.Exists(game.RootDir)) yield break;
        foreach (var f in Directory.EnumerateFiles(game.RootDir, "*.xp3", SearchOption.AllDirectories)
                     .OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            yield return f;
    }

    private static IEnumerable<string> EnumerateLooseScripts(GameEntry game)
    {
        foreach (var f in Directory.EnumerateFiles(game.RootDir, "*.ks", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(game.RootDir, f);
            if (rel.StartsWith("GTBox", StringComparison.OrdinalIgnoreCase)) continue;
            yield return f;
        }
    }
}
