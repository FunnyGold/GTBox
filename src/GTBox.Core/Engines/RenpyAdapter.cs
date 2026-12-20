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

    // Ren'Py 界面文案在 rpyc 的 pickle 里常原样保存为 _("开始游戏") / __("...")（带包装），
    // 通用 RpycScanner 会因括号过短等清洗规则把整条丢掉，导致菜单/按钮/设置页漏翻。
    // 这里只回收明确的 _()/__() 字符串字面量，命中精度高，不拿变量名/属性名凑数。
    private static readonly Regex MarkedUiString = new(
        "(?<![A-Za-z0-9_])_{1,2}\\(\\s*(?<q>[\"'])(?<text>(?:\\\\.|(?!\\k<q>)[^\\\\])*)\\k<q>\\s*\\)",
        RegexOptions.Compiled | RegexOptions.Singleline);

    // RpycScanner 偶有 Python 表达式尾巴被当成人话（如 "who is not None" / "d.who is not None"），
    // 这类不是显示文案，进项目只会浪费翻译量和撑大覆盖层。
    private static readonly Regex PythonNoneExpr = new(@"\bis\s+(?:not\s+)?None\b", RegexOptions.Compiled);

    private static bool IsPythonNoise(string s) =>
        PythonNoneExpr.IsMatch(s) || s.StartsWith("d.who", StringComparison.Ordinal);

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
                // 源码界面同样有 text _("开始游戏") 这类文案，SayLine/SkipPrefixes 不会收；
                // 统一标成 rpyc| 前缀（走字符串覆盖层），不能按源码行回写（否则会破坏 screens 逻辑）。
                foreach (var ui in ExtractMarkedUiStrings(text))
                {
                    if (!TextFilter.ShouldTranslate(ui, options)) continue;
                    result.Segments.Add(new Segment
                    {
                        Id = $"rpyc|{rel}#ui{result.Segments.Count}",
                        File = "rpyc|" + rel,
                        Locator = "ui",
                        Original = ui,
                        Kind = "ui"
                    });
                    added++;
                }
                result.FilesScanned++;
                if (added > 0) progress?.Report($"{rel}：{added} 条");
            }
            catch (Exception ex) { result.Warnings.Add($"{rel}：{ex.Message}"); }
        }
        // 散装 .rpy 一条都没提到？先看散装 .rpyc，再看 game/*.rpa（Ren'Py 通常把脚本打进归档）
        if (result.Segments.Count == 0)
        {
            ScanLooseCompiled(game, options, result, progress);
            if (result.Segments.Count == 0)
                ExtractFromArchives(game, options, result, progress);
            else
                result.Warnings.Add("脚本是 .rpyc（编译产物）：只读提取，译文不会写回。");
        }

        DedupeCompiled(result);

        result.Summary = $"扫描 {result.FilesScanned} 个脚本，提取 {result.Segments.Count} 条对白/选项";
        Log.Info(result.Summary);
        return result;
    }

    /// <summary>
    /// 合并重复句：Ren'Py 的译文覆盖层是**按字符串**匹配的，同一句只需要一条译文，
    /// 写一次就覆盖全部出现位置。实测 seeds-of-chaos 重复率 37%（158,273 → 99,699），
    /// 合并后翻译量直接少三分之一。
    /// 只对 rpyc| 片段去重：散装 .rpy 是按行定位的，去重会破坏行号映射。
    /// </summary>
    private static void DedupeCompiled(ExtractionResult result)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var kept = new List<Segment>(result.Segments.Count);
        int removed = 0;
        foreach (var seg in result.Segments)
        {
            if (seg.File.StartsWith("rpyc|", StringComparison.OrdinalIgnoreCase))
            {
                var key = (seg.Original ?? "").Trim();
                if (key.Length > 0 && !seen.Add(key)) { removed++; continue; }
            }
            kept.Add(seg);
        }
        if (removed == 0) return;
        result.Segments.Clear();
        result.Segments.AddRange(kept);
        result.Warnings.Add($"已合并 {removed:N0} 条重复句（Ren'Py 覆盖层按字符串匹配，同一句只翻一次就能覆盖所有出现位置）");
    }

    /// <summary>散装 .rpyc（game 目录下）：只读扫描文本段。</summary>
    private static void ScanLooseCompiled(GameEntry game, ExtractionOptions options,
        ExtractionResult result, IProgress<string>? progress)
    {
        // 根目录用 AllDirectories 会把 game\ 再扫一遍，所以先按完整路径去重
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in new[] { Path.Combine(game.RootDir, "game"), game.RootDir })
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var file in Directory.EnumerateFiles(dir, "*.rpyc", SearchOption.AllDirectories))
            {
                if (!seenPaths.Add(Path.GetFullPath(file))) continue;
                var relCheck = Path.GetRelativePath(game.RootDir, file).Replace('\\', '/');
                // 跳过 Ren'Py 引擎自带脚本（renpy/common/*）、库和缓存，以及译文目录（tl/）
                // 自己生成的覆盖层（.rpyc）不能又被当原文扫回来，否则重提取会出现原文=译文自反馈。
                if (Path.GetFileName(file).Equals("gtbox_translations.rpyc", StringComparison.OrdinalIgnoreCase)) continue;
                if (relCheck.StartsWith("renpy/", StringComparison.OrdinalIgnoreCase) ||
                    relCheck.StartsWith("lib/", StringComparison.OrdinalIgnoreCase) ||
                    relCheck.StartsWith("cache/", StringComparison.OrdinalIgnoreCase) ||
                    relCheck.StartsWith("game/tl/", StringComparison.OrdinalIgnoreCase) ||
                    relCheck.StartsWith("tl/", StringComparison.OrdinalIgnoreCase)) continue;

                try
                {
                    var texts = RpycScanner.Scan(File.ReadAllBytes(file));
                    var rel = "rpyc|" + relCheck;
                    int added = 0;
                    var seenUi = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var text in texts)
                    {
                        if (IsPythonNoise(text)) continue;
                        seenUi.Add(text);
                        if (!TextFilter.ShouldTranslate(text, options)) continue;
                        result.Segments.Add(new Segment
                        {
                            Id = $"{rel}#{result.Segments.Count}",
                            File = rel,
                            Locator = result.Segments.Count.ToString(),
                            Original = text,
                            Kind = "message"
                        });
                        added++;
                    }
                    foreach (var text in ScanMarkedUiStrings(File.ReadAllBytes(file)))
                    {
                        if (!seenUi.Add(text) || !TextFilter.ShouldTranslate(text, options)) continue;
                        result.Segments.Add(new Segment
                        {
                            Id = $"{rel}#ui{result.Segments.Count}",
                            File = rel,
                            Locator = "ui",
                            Original = text,
                            Kind = "ui"
                        });
                        added++;
                    }
                    if (added > 0)
                    {
                        result.FilesScanned++;
                        progress?.Report($"{Path.GetFileName(file)}（编译脚本）：{added} 段");
                    }
                }
                catch (Exception ex) { result.Warnings.Add($"{Path.GetFileName(file)}：{ex.Message}"); }
            }
        }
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
                    // .rpa 归档里的 .rpy 同样可能带 screens 的 _("...") 文案
                    foreach (var ui in ExtractMarkedUiStrings(text))
                    {
                        if (!TextFilter.ShouldTranslate(ui, options)) continue;
                        result.Segments.Add(new Segment
                        {
                            Id = $"{rel}#ui{result.Segments.Count}",
                            File = "rpyc|" + rel,
                            Locator = "ui",
                            Original = ui,
                            Kind = "ui"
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
            // 归档里只有编译脚本：解压后按"文本段"扫，能读的就给（只读）
            var scanned = 0;
            foreach (var archivePath in archives)
            {
                RpaArchive archive;
                try { archive = RpaArchive.Open(archivePath); }
                catch { continue; }
                foreach (var entry in archive.ByExtension(".rpyc"))
                {
                    if (entry.Split) { splitScripts++; continue; }
                    // Ren'Py 的 tl/ 是译文目录（放别的语言），不是原文
                    if (entry.Name.StartsWith("tl/", StringComparison.OrdinalIgnoreCase) ||
                        entry.Name.Contains("/tl/", StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        var bytes = archive.ReadEntry(entry);
                        var texts = RpycScanner.Scan(bytes);
                        var rel = "rpyc|" + Path.GetFileName(archivePath) + "|" + entry.Name;
                        var seenUi = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var text in texts)
                        {
                            if (IsPythonNoise(text)) continue;
                            seenUi.Add(text);
                            if (!TextFilter.ShouldTranslate(text, options)) continue;
                            result.Segments.Add(new Segment
                            {
                                Id = $"{rel}#{result.Segments.Count}",
                                File = rel,
                                Locator = result.Segments.Count.ToString(),
                                Original = text,
                                Kind = "message"
                            });
                        }
                        var uiCount = 0;
                        foreach (var text in ScanMarkedUiStrings(bytes))
                        {
                            if (!seenUi.Add(text) || !TextFilter.ShouldTranslate(text, options)) continue;
                            result.Segments.Add(new Segment
                            {
                                Id = $"{rel}#ui{result.Segments.Count}",
                                File = rel,
                                Locator = "ui",
                                Original = text,
                                Kind = "ui"
                            });
                            uiCount++;
                        }
                        scanned += texts.Count + uiCount;
                        result.FilesScanned++;
                        progress?.Report($"{entry.Name}（编译脚本）：{texts.Count} 段");
                    }
                    catch (Exception ex) { result.Warnings.Add($"{entry.Name}：{ex.Message}"); }
                }
            }
            if (scanned > 0)
                result.Warnings.Add($"归档里没有源码 .rpy，但有 {foundCompiled} 个 .rpyc；已从编译脚本里扫出 {scanned} 段文本" +
                                    "（Ren'Py 编译脚本只读：不写回归档）。");
            else
                result.Warnings.Add($"归档里只有 {foundCompiled} 个 .rpyc，而且没扫到文本" +
                                    "（可能编译脚本里字符串被拆散/分片存储）。可以先解包再 unrpyc 反编译。");
            Log.Warn($"Ren'Py 归档只有 .rpyc：{foundCompiled} 个，扫出 {scanned} 段");
        }
    }

    public PatchResult Apply(GameEntry game, TranslationProject project, PatchOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        var result = new PatchResult();
        // 只有"真正的散装 .rpy"才走按行替换；rpyc|（编译脚本）与 归档|（rpa 内）走覆盖层或跳过
        var groups = project.Segments
            .Where(s => !s.Excluded && s.HasTranslation && s.Original != s.Translated &&
                        !s.File.StartsWith("rpyc|", StringComparison.OrdinalIgnoreCase) &&
                        !s.File.Contains('|'))
            .GroupBy(s => s.File, StringComparer.OrdinalIgnoreCase).ToList();

        // 来自 .rpyc（编译产物）的译文：不改编译产物，按官方机制生成 translate strings 覆盖层
        var compiledPairs = project.Segments
            .Where(s => !s.Excluded && s.HasTranslation && s.Original != s.Translated &&
                        s.File.StartsWith("rpyc|", StringComparison.OrdinalIgnoreCase))
            .Select(s => (Original: s.Original, Translated: s.Translated))
            .ToList();
        if (compiledPairs.Count > 0)
        {
            var preview = RenpyTranslationOverlay.Build(compiledPairs);
            var entries = preview.Split('\n').Count(l => l.TrimStart().StartsWith("old \"", StringComparison.Ordinal));
            if (options.PreviewOnly)
            {
                if (entries > 0)
                {
                    result.Warnings.Add($"预览：将生成 game\\{RenpyTranslationOverlay.FileName}（{entries} 条译文，重启游戏生效；删掉该文件即可卸载）");
                    result.ValuesChanged += entries;
                }
            }
            else if (entries > 0 && options.Allows("game/" + RenpyTranslationOverlay.FileName))
            {
                var (ok, msg, written) = RenpyTranslationOverlay.Write(game, compiledPairs);
                if (ok)
                {
                    result.ChangedPaths.Add("game/" + RenpyTranslationOverlay.FileName);
                    result.FilesChanged++;
                    result.ValuesChanged += written;
                    progress?.Report(msg);
                }
                else result.Warnings.Add(msg);
            }
        }

        if (groups.Count == 0 && compiledPairs.Count == 0)
        {
            result.Warnings.Add("没有需要回写的译文");
            return result;
        }
        if (groups.Count == 0)
        {
            Log.Info(result.Summary);
            return result;      // 纯 .rpyc 项目：覆盖层已处理完
        }

        if (!options.PreviewOnly && options.CreateBackup)
            result.BackupId = new BackupService().Create(game, groups.Select(g => g.Key), "patch", "Ren'Py 回写前备份").Id;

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
                    var line = lines[ln - 1];
                    var m = SayLine.Match(line);
                    if (!m.Success || m.Groups["text"].Value != seg.Original) { result.Warnings.Add($"{seg.File}:{ln} 原文不匹配，跳过"); continue; }
                    if (!EncodingHelper.CanEncode(enc, seg.Translated))
                    {
                        result.Warnings.Add($"{seg.File}:{ln} 译文里有 {enc.WebName} 表示不了的字，已跳过");
                        continue;
                    }
                    var g = m.Groups["text"];
                    var replaced = line[..g.Index] + Escape(seg.Translated) + line[(g.Index + g.Length)..];
                    lines[ln - 1] = replaced;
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
                if (Path.GetFileName(f).Equals(RenpyTranslationOverlay.FileName, StringComparison.OrdinalIgnoreCase)) continue;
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

    /// <summary>从 rpyc 解压槽的 pickle 真实字符串里回收 _("...") / __("...") 界面文案。</summary>
    private static IEnumerable<string> ScanMarkedUiStrings(byte[] file)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var slot in RpycScanner.ReadSlots(file))
        {
            foreach (var raw in PickleStrings.Extract(slot.Data, out _))
            {
                if (!raw.Contains("_(")) continue;
                foreach (var ui in ExtractMarkedUiStrings(raw))
                    if (seen.Add(ui)) yield return ui;
            }
        }
    }

    /// <summary>从源码/表达式文本里取 _("...")、_('...')、__("...") 里的字面量。</summary>
    private static IEnumerable<string> ExtractMarkedUiStrings(string text)
    {
        foreach (Match m in MarkedUiString.Matches(text))
        {
            var t = UnescapePyLiteral(m.Groups["text"].Value).Trim();
            if (t.Length is 0 or > 2000) continue;
            yield return t;
        }
    }

    /// <summary>把 Python 字符串字面量里的常见转义还原成运行时真实字符串（覆盖层 old 必须对得上）。</summary>
    private static string UnescapePyLiteral(string s)
    {
        if (!s.Contains('\\')) return s;
        return Regex.Replace(s, @"\\(.)", m => m.Groups[1].Value switch
        {
            "n" => "\n",
            "t" => "\t",
            "r" => "\r",
            _ => m.Groups[1].Value
        }, RegexOptions.Singleline);
    }
}
