using System.Text;
using System.Text.RegularExpressions;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.Engines;

/// <summary>Ren'Py：game/**.rpy 里的对白与选项。行内替换，写前备份。</summary>
public sealed class RenpyAdapter : IEngineAdapter
{
    // 说话人（可选） + 双引号字符串 + 可选冒号（菜单项）
    private static readonly Regex SayLine = new(
        "^(?<head>\\s*(?<who>[A-Za-z_][\\w.]*)?\\s*)\"(?<text>(?:[^\"\\\\]|\\\\.)*)\"(?<tail>\\s*:?\\s*)$",
        RegexOptions.Compiled);

    private static readonly string[] SkipPrefixes =
    {
        "define ", "default ", "image ", "scene ", "show ", "hide ", "play ", "stop ", "queue ",
        "style ", "screen ", "transform ", "label ", "jump ", "call ", "return", "python", "init",
        "$ ", "window ", "font ", "text ", "add ", "if ", "elif ", "else", "while ", "for ",
        "menu", "pause", "with ", "voice ", "nvl ", "old ", "new ", "translate ", "except ", "pass"
    };

    public string Id => "renpy";
    public string DisplayName => "Ren'Py";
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
                int skipIndent = -1;
                int added = 0;
                for (int i = 0; i < lines.Length; i++)
                {
                    var line = lines[i];
                    var indent = line.Length - line.TrimStart().Length;
                    var trimmed = line.Trim();
                    if (skipIndent >= 0)
                    {
                        if (trimmed.Length > 0 && indent <= skipIndent) skipIndent = -1;
                        else continue;
                    }
                    if (trimmed.Length == 0) continue;
                    if (trimmed.StartsWith("translate ") && trimmed.EndsWith(":")) { skipIndent = indent; continue; }
                    if (SkipPrefixes.Any(p => trimmed.StartsWith(p, StringComparison.Ordinal))) continue;
                    var m = SayLine.Match(line);
                    if (!m.Success) continue;
                    var content = m.Groups["text"].Value;
                    if (!TextFilter.ShouldTranslate(Unescape(content), options)) continue;
                    result.Segments.Add(new Segment
                    {
                        Id = $"{rel}|L{i + 1}",
                        File = rel,
                        Locator = (i + 1).ToString(),
                        Original = content,
                        Kind = m.Groups["tail"].Value.Contains(':') ? "choice" : "message",
                        Speaker = m.Groups["who"].Value
                    });
                    added++;
                }
                result.FilesScanned++;
                if (added > 0) progress?.Report($"{rel}：{added} 条");
            }
            catch (Exception ex) { result.Warnings.Add($"{rel}：{ex.Message}"); }
        }
        // 散装 .rpy 一条都没提到？那就看 game/*.rpa（Ren'Py 通常把脚本打进归档）
        if (result.Segments.Count == 0)
            ExtractFromArchives(game, options, result, progress);

        result.Summary = $"扫描 {result.FilesScanned} 个 .rpy，提取 {result.Segments.Count} 条对白/选项";
        Log.Info(result.Summary);
        return result;
    }

    /// <summary>
    /// 从 game/*.rpa 里读 .rpy 脚本（只读：译文不写回归档，回写会被 Apply 跳过并提示）。
    /// 归档里只有 .rpyc（编译脚本）时给出明确说明，而不是静默 0 条。
    /// </summary>
    private static void ExtractFromArchives(GameEntry game, ExtractionOptions options,
        ExtractionResult result, IProgress<string>? progress)
    {
        var archives = new List<string>();
        foreach (var dir in new[] { Path.Combine(game.RootDir, "game"), game.RootDir })
        {
            if (!Directory.Exists(dir)) continue;
            archives.AddRange(Directory.EnumerateFiles(dir, "*.rpa", SearchOption.TopDirectoryOnly));
        }
        if (archives.Count == 0) return;

        var foundScripts = 0;
        var foundCompiled = 0;
        var splitScripts = 0;
        foreach (var archivePath in archives)
        {
            RpaArchive archive;
            try { archive = RpaArchive.Open(archivePath); }
            catch (Exception ex) { result.Warnings.Add($"{Path.GetFileName(archivePath)}：{ex.Message}"); continue; }

            var scripts = archive.ByExtension(".rpy").ToList();
            foundCompiled += archive.ByExtension(".rpyc").Count();
            foundScripts += scripts.Count;
            foreach (var entry in scripts)
            {
                // 分片存储的脚本只读首段会得到截断内容，直接跳过并记下来
                if (entry.Split)
                {
                    splitScripts++;
                    continue;
                }
                var rel = Path.GetFileName(archivePath) + "|" + entry.Name;   // 带 | 的路径 Apply 会跳过
                try
                {
                    var text = System.Text.Encoding.UTF8.GetString(archive.ReadEntry(entry));
                    if (text.Contains('\uFFFD')) text = System.Text.Encoding.Latin1.GetString(archive.ReadEntry(entry));
                    var lines = text.Replace("\r\n", "\n").Split('\n');
                    int skipIndent = -1, added = 0;
                    for (int i = 0; i < lines.Length; i++)
                    {
                        var line = lines[i];
                        var indent = line.Length - line.TrimStart().Length;
                        var trimmed = line.Trim();
                        if (skipIndent >= 0)
                        {
                            if (trimmed.Length > 0 && indent <= skipIndent) skipIndent = -1;
                            else continue;
                        }
                        if (trimmed.Length == 0) continue;
                        if (trimmed.StartsWith("translate ") && trimmed.EndsWith(":")) { skipIndent = indent; continue; }
                        if (SkipPrefixes.Any(p => trimmed.StartsWith(p, StringComparison.Ordinal))) continue;
                        var m = SayLine.Match(line);
                        if (!m.Success) continue;
                        var content = m.Groups["text"].Value;
                        if (!TextFilter.ShouldTranslate(Unescape(content), options)) continue;
                        result.Segments.Add(new Segment
                        {
                            Id = $"{rel}|L{i + 1}",
                            File = rel,
                            Locator = (i + 1).ToString(),
                            Original = content,
                            Kind = m.Groups["tail"].Value.Contains(':') ? "choice" : "message",
                            Speaker = m.Groups["who"].Value
                        });
                        added++;
                    }
                    result.FilesScanned++;
                    if (added > 0) progress?.Report($"{entry.Name}（归档）：{added} 条");
                }
                catch (Exception ex) { result.Warnings.Add($"{entry.Name}：{ex.Message}"); }
            }
        }

        if (splitScripts > 0)
            result.Warnings.Add($"有 {splitScripts} 个脚本在归档里分了多段存储，GTBox 只支持单段，已跳过（可先解包成散装 .rpy 再提取）。");

        if (foundScripts > 0)
        {
            result.Warnings.Add($"有 {foundScripts} 个 .rpy 在 .rpa 归档里，已提取可翻译文本；" +
                                "译文不会写回归档（回写会被跳过），请解包后手动替换再打包。");
            Log.Info($"从 .rpa 提取：{foundScripts} 个脚本");
        }
        else if (foundCompiled > 0)
        {
            result.Warnings.Add($"归档里只有 {foundCompiled} 个 .rpyc（Ren'Py 编译脚本），没有源码 .rpy。" +
                                "GTBox 不能直接读编译脚本；可以先解包再反编译，例如：" +
                                $"gtbox-cli rpa --file \"{Path.Combine("game", Path.GetFileName(archives[0]))}\" --extract 输出目录 --only .rpyc，" +
                                "然后用 unrpyc 反编译成 .rpy，再用「外部文件」流程翻译。");
            Log.Warn($"Ren'Py 归档只有 .rpyc：{foundCompiled} 个");
        }
    }

    public PatchResult Apply(GameEntry game, TranslationProject project, PatchOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        var result = new PatchResult();
        var groups = project.Segments
            .Where(s => !s.Excluded && s.HasTranslation && s.Original != s.Translated)
            .GroupBy(s => s.File, StringComparer.OrdinalIgnoreCase).ToList();
        if (groups.Count == 0) { result.Warnings.Add("没有需要回写的译文"); return result; }

        if (options.CreateBackup)
            result.BackupId = new BackupService().Create(game, groups.Select(g => g.Key), "patch", "Ren'Py 回写前备份").Id;

        foreach (var group in groups)
        {
            ct.ThrowIfCancellationRequested();
            var path = Path.Combine(game.RootDir, group.Key.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path)) { result.Warnings.Add("文件不存在：" + group.Key); continue; }
            try
            {
                if (options.ClearReadOnly) File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
                var (text, enc) = EncodingHelper.ReadText(path);
                var newline = text.Contains("\r\n") ? "\r\n" : "\n";
                var lines = text.Replace("\r\n", "\n").Split('\n');
                int changed = 0;
                foreach (var seg in group)
                {
                    if (!int.TryParse(seg.Locator, out var ln) || ln < 1 || ln > lines.Length) continue;
                    var line = lines[ln - 1];
                    var m = SayLine.Match(line);
                    if (!m.Success || m.Groups["text"].Value != seg.Original) { result.Warnings.Add($"{seg.File}:{ln} 原文不匹配，跳过"); continue; }
                    var g = m.Groups["text"];
                    var replaced = line[..g.Index] + Escape(seg.Translated) + line[(g.Index + g.Length)..];
                    lines[ln - 1] = replaced;
                    changed++;
                }
                if (changed > 0)
                {
                    EncodingHelper.WriteText(path, string.Join(newline, lines), enc);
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
        var d = Path.Combine(game.RootDir, "game", "saves");
        return Directory.Exists(d) ? d : null;
    }

    internal static IEnumerable<string> EnumerateScripts(GameEntry game)
    {
        var roots = new[] { Path.Combine(game.RootDir, "game"), game.RootDir };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
        {
            if (!Directory.Exists(root)) continue;
            foreach (var f in Directory.EnumerateFiles(root, "*.rpy", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(game.RootDir, f).Replace('\\', '/');
                if (rel.StartsWith("game/tl/", StringComparison.OrdinalIgnoreCase)) continue;
                // renpy/ 是引擎自带的脚本（00style.rpy 等），extracted 出来全是引擎文案
                if (rel.StartsWith("renpy/", StringComparison.OrdinalIgnoreCase)) continue;
                if (rel.Contains("/cache/") || rel.Contains("/saves/") || rel.Contains("python-packages")) continue;
                if (seen.Add(rel)) yield return f;
            }
        }
    }

    internal static string Unescape(string s) =>
        s.Replace("\\n", "\n").Replace("\\\"", "\"").Replace("\\\\", "\\");

    internal static string Escape(string s) =>
        s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "\\n");
}
