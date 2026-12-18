using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.Engines;

/// <summary>
/// Twine / SugarCube 单文件 HTML：文本分布在
/// <list type="bullet">
/// <item>passage 正文（多数游戏只是宏调用，少数会写散文）</item>
/// <item>内联的 <c>twine-javascript</c> 脚本（SugarCube 游戏的剧情通常在脚本里）</item>
/// </list>
/// 提取时只挑"像文案"的片段；写回时按字面量的精确位置替换（JS 字符串按转义规则重写），
/// 音频/图片那种 <c>application/x-*</c> 的 base64 script 块完全不碰。
/// </summary>
public sealed class TwineAdapter : IEngineAdapter
{
    private readonly string _id;

    public TwineAdapter(string id = "twine")
    {
        _id = id;
        DisplayName = "Twine / SugarCube";
    }

    public string Id => _id;
    public string DisplayName { get; }
    public bool CanExtract => true;
    public bool CanPatch => true;

    /// <summary>找到游戏的那个 HTML（优先用 ExePath，否则在根目录找含 tw-storydata 的 .html）。</summary>
    public static string? FindHtml(GameEntry game)
    {
        if (!string.IsNullOrWhiteSpace(game.ExePath) && game.ExePath.EndsWith(".html", StringComparison.OrdinalIgnoreCase) &&
            File.Exists(game.ExePath))
            return game.ExePath;

        try
        {
            foreach (var f in Directory.EnumerateFiles(game.RootDir, "*.html", SearchOption.TopDirectoryOnly))
                if (LooksLikeTwine(f)) return f;
            foreach (var f in Directory.EnumerateFiles(game.RootDir, "*.htm", SearchOption.TopDirectoryOnly))
                if (LooksLikeTwine(f)) return f;
        }
        catch { }
        return null;
    }

    /// <summary>只看文件开头一段，找 &lt;tw-storydata 或 SugarCube 标记。</summary>
    public static bool LooksLikeTwine(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            int take = (int)Math.Min(fs.Length, 8L * 1024 * 1024);
            var buf = new byte[take];
            int read = 0;
            while (read < take)
            {
                int n = fs.Read(buf, read, take - read);
                if (n <= 0) break;
                read += n;
            }
            var text = System.Text.Encoding.UTF8.GetString(buf, 0, read);
            return text.Contains("tw-storydata", StringComparison.OrdinalIgnoreCase) ||
                   text.Contains("application-name\" content=\"SugarCube\"", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    public ExtractionResult Extract(GameEntry game, ExtractionOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        var result = new ExtractionResult();
        var html = FindHtml(game);
        if (html is null)
        {
            result.Warnings.Add("没找到 Twine 的 .html（需要包含 <tw-storydata>）");
            return result;
        }

        var text = File.ReadAllText(html, System.Text.Encoding.UTF8);
        var doc = TwineDocument.Parse(text);
        if (doc is null)
        {
            result.Warnings.Add("HTML 里没有 <tw-storydata>，不是 Twine 导出文件");
            return result;
        }

        var rel = Path.GetRelativePath(game.RootDir, html).Replace('\\', '/');
        result.FilesScanned = 1;
        progress?.Report($"{rel}：passages {doc.Passages.Count} 个，脚本 {doc.Scripts.Count} 段");

        var seen = new HashSet<string>(StringComparer.Ordinal);
        int passages = 0, literals = 0, skippedCode = 0, attrs = 0, fragments = 0;

        // 先扫一遍"这些字符串在别处是不是被当控件用"（共享常量），后面所有出现都跳过
        var codeValues = new HashSet<string>(StringComparer.Ordinal);
        foreach (var script in doc.Scripts)
        {
            if (!script.IsStoryJavaScript) continue;
            foreach (var v in TwineCodeGuard.CollectCodeValues(script.Content, script.ContentStart))
                codeValues.Add(v);
        }

        // 1) passage 正文
        foreach (var p in doc.Passages)
        {
            ct.ThrowIfCancellationRequested();
            if (p.IsScriptPassage || p.IsStylesheetPassage) continue;
            var plain = TwineDocument.DecodeBody(p.RawBody);
            var pieces = TwineDocument.SplitProse(plain);
            for (int i = 0; i < pieces.Count; i++)
            {
                var t = pieces[i].text;
                if (!TwineDocument.LooksProse(t)) continue;
                var key = Overlay.OverlayPackage.Normalize(t);
                if (key.Length == 0 || !seen.Add(key)) continue;
                result.Segments.Add(new Segment
                {
                    Id = $"tw-pg-{p.Pid}-{i}",
                    File = rel,
                    Locator = $"pg:{p.Pid}:{i}",
                    Original = t.Trim(),
                    Kind = "message",
                    Speaker = p.Name
                });
                passages++;
            }
        }

        // 1b) passage 里的属性文案（title / aria-label / placeholder / alt）
        foreach (var p in doc.Passages)
        {
            if (p.IsScriptPassage || p.IsStylesheetPassage) continue;
            var plain = TwineDocument.DecodeBody(p.RawBody);
            int ai = 0;
            foreach (var t in TwineMarkup.AttrCandidates(plain))
            {
                var key = Overlay.OverlayPackage.Normalize(t);
                if (key.Length == 0 || !seen.Add(key)) continue;
                result.Segments.Add(new Segment
                {
                    Id = $"tw-pga-{p.Pid}-{ai}",
                    File = rel,
                    Locator = $"pga:{p.Pid}:{ai}",
                    Original = t,
                    Kind = "ui",
                    Speaker = p.Name
                });
                attrs++;
                ai++;
            }
        }

        // 1c) JS 里拼接的 HTML 片段：只取标签间文本与属性值
        foreach (var script in doc.Scripts)
        {
            ct.ThrowIfCancellationRequested();
            if (!script.IsStoryJavaScript) continue;
            foreach (var lit in JsLiterals.Scan(script.Content, script.ContentStart))
            {
                if (!TwineMarkup.LooksLikeMarkup(lit.Value)) continue;
                int fi = 0;
                foreach (var (_, candidate) in TwineMarkup.Candidates(lit.Value))
                {
                    var key = Overlay.OverlayPackage.Normalize(candidate);
                    if (key.Length == 0 || !seen.Add(key)) continue;
                    result.Segments.Add(new Segment
                    {
                        Id = $"tw-frag-{lit.Start}-{fi}",
                        File = rel,
                        Locator = $"jsf:{lit.Start}:{fi}",
                        Original = candidate,
                        Kind = "ui",
                        Speaker = ""
                    });
                    fragments++;
                    fi++;
                }
            }
        }

        // 2) twine-javascript 里的字符串字面量
        foreach (var script in doc.Scripts)
        {
            ct.ThrowIfCancellationRequested();
            if (!script.IsStoryJavaScript) continue;
            foreach (var lit in JsLiterals.Scan(script.Content, script.ContentStart))
            {
                var t = lit.Value;
                if (!TwineDocument.LooksProse(t)) continue;
                // 控件/代码字符串不能翻：CSS 选择器、class 名、事件名、对象键、枚举比较…
                // 翻错会直接让按钮/样式/逻辑失效
                if (TwineCodeGuard.WhyUnsafe(text, lit.Start, lit.Length, t, codeValues) is not null)
                {
                    skippedCode++;
                    continue;
                }
                var key = Overlay.OverlayPackage.Normalize(t);
                if (key.Length == 0 || !seen.Add(key)) continue;
                result.Segments.Add(new Segment
                {
                    Id = $"tw-js-{lit.Start}",
                    File = rel,
                    Locator = $"js:{lit.Start}:{lit.Length}",
                    Original = t.Trim(),
                    Kind = "message",
                    Speaker = ""
                });
                literals++;
            }
        }

        result.Summary = $"Twine（{doc.Format} {doc.FormatVersion}）：passage 文案 {passages} 条、脚本字符串 {literals} 条、" +
                         $"属性 {attrs} 条、片段文本 {fragments} 条" +
                         (skippedCode > 0 ? $"，跳过 {skippedCode} 条控件/代码字符串（选择器/class/事件/键名）" : "") +
                         $"，共 {result.Segments.Count} 条";
        progress?.Report(result.Summary);
        return result;
    }

    public PatchResult Apply(GameEntry game, TranslationProject project, PatchOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        var result = new PatchResult();
        var html = FindHtml(game);
        if (html is null)
        {
            result.Warnings.Add("没找到 Twine 的 .html");
            return result;
        }

        // 原文 → 译文（归一化后匹配，和写回其它引擎一致）
        var matched = options.PreviewOnly ? new HashSet<string>(StringComparer.Ordinal) : null;
        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var s in project.Segments)
        {
            if (s.Excluded || !s.HasTranslation) continue;
            var key = Overlay.OverlayPackage.Normalize(s.Original);
            if (key.Length == 0) continue;
            dict[key] = s.Translated;
        }
        if (dict.Count == 0)
        {
            result.Warnings.Add("项目里没有已翻译的条目");
            return result;
        }

        var text = File.ReadAllText(html, System.Text.Encoding.UTF8);
        var doc = TwineDocument.Parse(text);
        if (doc is null)
        {
            result.Warnings.Add("HTML 里没有 <tw-storydata>");
            return result;
        }

        // 在原文里的替换点：start / length / 新内容
        var edits = new List<(int start, int length, string replacement)>();

        // 1) passage 正文：解码 → 切片替换 → 重新编码整段 body
        foreach (var p in doc.Passages)
        {
            ct.ThrowIfCancellationRequested();
            if (p.IsScriptPassage || p.IsStylesheetPassage) continue;
            var plain = TwineDocument.DecodeBody(p.RawBody);
            // 正文里如果有"真正的" <script>/<style>，重新编码会把它们变成转义文本、语义就变了，
            // 这类段落直接跳过（宁可少翻一段，也不把游戏改坏）
            if (plain.Contains("<script", StringComparison.OrdinalIgnoreCase) ||
                plain.Contains("<style", StringComparison.OrdinalIgnoreCase))
            {
                result.Warnings.Add($"段落 {p.Name} 里含内联 <script>/<style>，为安全起见没有改写");
                continue;
            }
            var pieces = TwineDocument.SplitProse(plain);
            var sb = new System.Text.StringBuilder(plain.Length + 64);
            int pos = 0;
            bool changed = false;
            foreach (var (start, length, t) in pieces)
            {
                sb.Append(plain, pos, start - pos);
                var key = Overlay.OverlayPackage.Normalize(t);
                if (dict.TryGetValue(key, out var zh) && !string.IsNullOrWhiteSpace(zh))
                {
                    matched?.Add(key);
                    // 保留首尾空白
                    var lead = t.Length - t.TrimStart().Length;
                    var trail = t.Length - t.TrimEnd().Length;
                    sb.Append(t[..lead]).Append(zh.Trim()).Append(t[(t.Length - trail)..]);
                    changed = true;
                }
                else sb.Append(t);
                pos = start + length;
            }
            sb.Append(plain, pos, plain.Length - pos);
            var withAttrs = TwineMarkup.Translate(sb.ToString(), dict, out var attrChanged, matched);
            if (attrChanged > 0) changed = true;
            if (!changed) continue;

            var encoded = TwineDocument.EncodeBody(withAttrs);
            edits.Add((p.BodyStart, p.BodyLength, encoded));
        }

        // 2) 脚本字符串：重新扫描（位置是相对整个文件的）
        var applyCodeValues = new HashSet<string>(StringComparer.Ordinal);
        foreach (var script in doc.Scripts)
        {
            if (!script.IsStoryJavaScript) continue;
            foreach (var v in TwineCodeGuard.CollectCodeValues(script.Content, script.ContentStart))
                applyCodeValues.Add(v);
        }
        foreach (var script in doc.Scripts)
        {
            ct.ThrowIfCancellationRequested();
            if (!script.IsStoryJavaScript) continue;
            foreach (var lit in JsLiterals.Scan(script.Content, script.ContentStart))
            {
                // 防空：旧项目里可能还留着"控件字符串"的译文，写回时一律跳过
                if (TwineCodeGuard.WhyUnsafe(text, lit.Start, lit.Length, lit.Value, applyCodeValues) is not null) continue;
                var key = Overlay.OverlayPackage.Normalize(lit.Value);
                if (!dict.TryGetValue(key, out var zh) || string.IsNullOrWhiteSpace(zh)) continue;
                matched?.Add(key);
                var escaped = TwineDocument.EscapeJs(zh.Trim(), lit.Quote);
                edits.Add((lit.Start, lit.Length, $"{lit.Quote}{escaped}{lit.Quote}"));
            }
        }

        // 2b) JS 里拼接的 HTML 片段：只替换标签间文本与属性值，标签/属性名/引号不动
        foreach (var script in doc.Scripts)
        {
            ct.ThrowIfCancellationRequested();
            if (!script.IsStoryJavaScript) continue;
            foreach (var lit in JsLiterals.Scan(script.Content, script.ContentStart))
            {
                if (!TwineMarkup.LooksLikeMarkup(lit.Value)) continue;
                var translated = TwineMarkup.Translate(lit.Value, dict, out var fragChanged, matched);
                if (fragChanged == 0) continue;
                var escaped = TwineDocument.EscapeJs(translated, lit.Quote);
                edits.Add((lit.Start, lit.Length, $"{lit.Quote}{escaped}{lit.Quote}"));
            }
        }

        if (matched != null)
            foreach (var seg in project.Segments.Where(s => !matched.Contains(Overlay.OverlayPackage.Normalize(s.Original))))
                result.Warnings.Add($"{seg.File} · {seg.Locator} 没有可替换的原文：{seg.Original}");

        if (edits.Count == 0)
        {
            result.Warnings.Add("没有可替换的文本（译文和原文都对不上）");
            return result;
        }

        // 单趟拼接（20 MB 文件 + 上万处替换，逐处 Remove/Insert 会慢到不可用）
        edits.Sort((a, b) => a.start.CompareTo(b.start));
        var outText = new System.Text.StringBuilder(text.Length + edits.Count * 8);
        int cursor = 0, applied = 0;
        foreach (var (start, length, replacement) in edits)
        {
            if (start < cursor || start + length > text.Length) continue;   // 重叠或越界，跳过
            outText.Append(text, cursor, start - cursor).Append(replacement);
            cursor = start + length;
            applied++;
        }
        outText.Append(text, cursor, text.Length - cursor);

        // 备份
        string? backupId = options.PreparedBackupId;
        var physicalFile = Path.GetRelativePath(game.RootDir, html);
        if (!options.Allows(physicalFile)) throw new IOException("目标文件在预览后发生变化，请重新预览。");
        result.ChangedPaths.Add(physicalFile);
        if (options.PreviewOnly)
        {
            result.ValuesChanged = applied;
            result.FilesChanged = 1;
            return result;
        }
        if (options.CreateBackup)
        {
            try
            {
                var rel = Path.GetRelativePath(game.RootDir, html).Replace('\\', '/');
                backupId = new BackupService().Create(game, new[] { rel }, "patch", "写回 Twine HTML 前备份").Id;
            }
            catch (Exception ex)
            {
                // 备份失败就绝不能覆盖游戏文件：写下去就没有可还原的原版了
                result.Warnings.Add("备份失败，已中止写回（游戏文件未被修改）：" + ex.Message);
                return result;
            }
        }

        // 写回 + 自校验
        var bytes = new System.Text.UTF8Encoding(false).GetBytes(outText.ToString());
        EncodingHelper.WriteBytes(html, bytes);

        var check = TwineDocument.Parse(File.ReadAllText(html, System.Text.Encoding.UTF8));
        if (check is null || check.Passages.Count != doc.Passages.Count)
        {
            // 校验不过就用备份还原（备份失败时上面已经中止写回，走不到这里）
            var msg = check is null
                ? "写回后无法解析 <tw-storydata>"
                : $"passage 数变化（{doc.Passages.Count} → {check.Passages.Count}）";
            var restored = false;
            if (backupId is not null)
            {
                try { restored = new BackupService().Restore(game, backupId).ok; } catch { }
            }
            if (!restored)
                throw new InvalidOperationException(msg + "，自动还原失败，游戏文件当前处于已改写状态，请手动用备份还原");
            result.Warnings.Add(msg + "，已自动从备份还原");
            result.FilesChanged = 0;
            result.ValuesChanged = 0;
            return result;
        }

        result.FilesChanged = 1;
        result.ValuesChanged = edits.Count;
        result.BackupId = backupId;
        progress?.Report($"Twine 写回：{edits.Count} 处（备份 {backupId ?? "无"}）");
        return result;
    }

    public string? FindSaveDirectory(GameEntry game) => null;   // SugarCube 存在浏览器 localStorage 里
}
