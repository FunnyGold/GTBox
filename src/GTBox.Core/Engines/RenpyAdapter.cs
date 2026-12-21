using System.Text;
using System.Text.RegularExpressions;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.Engines;

/// <summary>
/// Ren'Py：game/**.rpy、.rpa 内 .rpy、.rpyc 中的对白/选项/界面文案。
/// 写回只生成 <c>game\gtbox_translations.rpy</c> 覆盖层，不改任何原始 .rpy 或 .rpa：
/// 对白/选项走 <c>config.say_menu_text_filter</c> 字典，界面字符串走 <c>translate &lt;lang&gt; strings</c>。
/// </summary>
public sealed class RenpyAdapter : IEngineAdapter
{
    // 说话人（可选：标识符，或带文本标签的引号说话人如 "{color=#BC544B}Voice...{/color}"） + 双引号字符串 + 可选冒号（菜单项）或 if 条件冒号（条件选项），允许尾部注释。
    // Ren'Py 允许 say 语句的 who 直接是字符串字面量（动态角色名/带颜色标签的声部）；旧正则只认标识符，导致 charactercreation.rpy 的整段开场对白漏提。
    private static readonly Regex SayLine = new(
        "^(?<head>\\s*(?:(?<who>[A-Za-z_][\\w.]*)|\"(?<whoq>(?:[^\"\\\\]|\\\\.)*)\")?\\s*)\"(?<text>(?:[^\"\\\\]|\\\\.)*)\"(?<tail>\\s*(?::|if\\s+[^\\r\\n:]+:)?\\s*(?:#.*)?)$",
        RegexOptions.Compiled);

    // Ren'Py 界面文案在 rpyc 的 pickle 里常原样保存为 _("开始游戏") / __("...")（带包装），
    // 通用 RpycScanner 会因括号过短等清洗规则把整条丢掉，导致菜单/按钮/设置页漏翻。
    // 这里只回收明确的 _()/__() 字符串字面量，命中精度高，不拿变量名/属性名凑数。
    private static readonly Regex MarkedUiString = new(
        "(?<![A-Za-z0-9_])_{1,2}\\(\\s*(?<q>[\"'])(?<text>(?:\\\\.|(?!\\k<q>)[^\\\\])*)\\k<q>\\s*\\)",
        RegexOptions.Compiled | RegexOptions.Singleline);

    // 非 say 的自定义 screen/名称屏：screen 里直接 text/textbutton/label "..."（没有 _() 包装，Ren'Py 不会自动走 strings），
    // 以及 renpy.input("提示") 的静态字面量。只认行首关键字+字符串，跳过拼接表达式。
    // shortcut: 仅双引号静态字面量；f-string/变量/动态拼接/纯图片仍不提取，出现需求再扩。
    private static readonly Regex ScreenTextLine = new(
        "^\\s*(?:text|textbutton|label)\\s+\"(?<text>(?:[^\"\\\\]|\\\\.)*)\"(?<after>.*)$", RegexOptions.Compiled);
    private static readonly Regex InputCallLine = new(
        "renpy\\.input\\(\\s*\"(?<text>(?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Compiled);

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

    // 这些块里的字符串是界面/样式/资源/代码，不是 say/menu 对白，整块跳过（块内 _() 界面文案另由 MarkedUiString 回收）。
    // label / menu / if / while 等可包含对白与选项的块不在此列。
    private static readonly Regex NonScriptBlockHeader = new(
        @"^(?:screen|style|transform|image|layeredimage|init|python|define|default|testcase|test|session|animate|matrixcolor)\b[^\r\n]*:\s*(?:#.*)?$",
        RegexOptions.Compiled);

    // ───────────── 非文本硬过滤（提取与旧项目回写共用） ─────────────
    private static readonly Regex ColorLiteral = new(
        @"^#(?:[0-9a-fA-F]{3,8})\s*$|^(?:rgba?|hsla?)\s*\(", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex AssetExtension = new(
        @"\.(?:png|jpe?g|webp|gif|bmp|svg|ico|tiff?|psd|ttf|otf|ttc|woff2?|eot|ogg|mp3|wav|opus|flac|m4a|aac|mid|midi|webm|mp4|mkv|avi|mov|ogv|ogm|rvp|moc3|moc|json|rpyc?|rpymc?|rpa|pyd?|so|dll|exe|js|html?|css|zip|7z|rar|xml|ini|txt|csv|log|py|pyc)(?:[?#].*)?$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex UrlLiteral = new(
        @"^(?:(?:https?|ftp|file|res|user|data|mailto):\S+|www\.\S+|\S+://\S+)$|^\\\\[^\\/]+[\\/]\S*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // 资源目录开头的路径片段（允许路径里带空格，如 "images/bg room.png" 已被扩展名规则拦下）。
    private static readonly Regex ResourceDirPath = new(
        @"(?:^|[\s'(\[])(?:gui|images?|audio|sounds?|music|voice|fonts?|video|movies?|videos?|bgm|sfx|se|sprites?|scripts?|cache|saves)/",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // Ren'Py 文本标签 {b}..{/b}、{a=...}..{/a}、{#注释} 与插值 [...]：做路径/字母判断时先去掉标记本身。
    private static readonly Regex TextTags = new(@"\{[^{}\r\n]*\}|\[[^\[\]\r\n]*\]", RegexOptions.Compiled);

    // printf 风格：%s、%(name)s、%1$s、%.2f 等。
    private static readonly Regex PrintfPlaceholder = new(
        @"%(?:\([^)\r\n]+\)[#0\- +']*\d*(?:\.\d+)?[hlL]?[diouxXeEfFgGcrsa]|\d+\$[#0\- +']*\d*(?:\.\d+)?[diouxXeEfFgGcrsa]|[-+#0 ]*\d*(?:\.\d+)?[hlL]?[diouxXeEfFgGcrs]|%\(\w+\)|%[sdifrxX])",
        RegexOptions.Compiled);

    // 典型模板占位：Ren'Py 屏幕样式的 [prefix_] 等小写+下划线方括号变量。
    private static readonly Regex TemplatePlaceholder = new(
        @"\[[a-z][a-z0-9_]*_\]|\{[^{}\r\n]*\}|\[[^\[\]\r\n]*\]", RegexOptions.Compiled);

    private static readonly Regex IdentifierLike = new(
        @"^[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)*$", RegexOptions.Compiled);

    private static readonly Regex RegexLiteralLike = new(
        @"^/.*/[a-zA-Z]*$|\\[dDwWsSbB]|\(\?[=!<:P]|^\[\^?[^\]]+\][*+?{]?$", RegexOptions.Compiled);

    public string Id => "renpy";
    public string DisplayName => "Ren'Py";
    public bool CanExtract => true;
    public bool CanPatch => true;

    /// <summary>最近一次 Apply 是否出现真实失败（覆盖层未写盘/被拒/写失败）；CLI 据此返回非 0。</summary>
    public bool LastPatchFailed { get; private set; }

    // ───────────────────────── 提取 ─────────────────────────

    public ExtractionResult Extract(GameEntry game, ExtractionOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        var result = new ExtractionResult();
        var files = EnumerateScripts(game).ToList();
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(game.RootDir, file).Replace('\\', '/');
            try
            {
                var (text, _) = EncodingHelper.ReadText(file);
                int added = ExtractFromSourceText(text, rel, options, result);
                result.FilesScanned++;
                if (added > 0) progress?.Report($"{rel}：{added} 条");
            }
            catch (Exception ex) { result.Warnings.Add($"{rel}：{ex.Message}"); }
        }

        // 一个字都没有提到（不是"有松散脚本"而是完全没提取到）？先看散装 .rpyc，再看 game/*.rpa。
        // 注意：BrokenSky 这类松散脚本 + 归档并存游戏，松散脚本有对白时不再把归档脚本扫回来重复/越权。
        if (result.Segments.Count == 0 && files.Count == 0)
        {
            ScanLooseCompiled(game, options, result, progress);
            if (result.Segments.Count == 0)
                ExtractFromArchives(game, options, result, progress);
            else
                result.Warnings.Add("脚本是 .rpyc（编译产物）：只读提取，译文走 GTBox 覆盖层。");
        }
        else if (result.Segments.Count == 0 && files.Count > 0)
        {
            // 有松散 .rpy 但没提取到文本（例如脚本主要逻辑在归档里，松散只是兼容层）：
            // 仍允许到归档找回可翻译文本。
            ScanLooseCompiled(game, options, result, progress);
            if (result.Segments.Count == 0)
                ExtractFromArchives(game, options, result, progress);
        }

        DedupeCompiled(result);

        result.Summary = $"扫描 {result.FilesScanned} 个脚本，提取 {result.Segments.Count} 条对白/选项";
        Log.Info(result.Summary);
        return result;
    }

    /// <summary>按 Ren'Py 语句块上下文提取松散/归档 .rpy 文本：只收真正的 say/menu 行 + _()/__() 界面文案。</summary>
    private static int ExtractFromSourceText(string text, string rel, ExtractionOptions options, ExtractionResult result)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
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
            if (trimmed.Length == 0 || trimmed.StartsWith("#", StringComparison.Ordinal)) continue;
            if (trimmed.StartsWith("translate ", StringComparison.Ordinal) && trimmed.EndsWith(":"))
            {
                skipIndent = indent;
                continue;
            }
            if (NonScriptBlockHeader.IsMatch(trimmed))
            {
                skipIndent = indent;
                continue;
            }
            if (SkipPrefixes.Any(p => trimmed.StartsWith(p, StringComparison.Ordinal))) continue;
            var m = SayLine.Match(line);
            if (!m.Success) continue;
            var content = m.Groups["text"].Value;
            var runtime = DecodePyLiteral(content);
            if (!IsSafeOverlayText(runtime, markedUi: false)) continue;
            if (!TextFilter.ShouldTranslate(runtime, options)) continue;
            result.Segments.Add(new Segment
            {
                Id = $"{rel}|L{i + 1}",
                File = rel,
                Locator = (i + 1).ToString(),
                Original = content,
                Kind = m.Groups["tail"].Value.Contains(':') ? "choice" : "message",
                Speaker = m.Groups["who"].Success ? m.Groups["who"].Value : m.Groups["whoq"].Value
            });
            added++;
        }
        // 源码界面同样有 text _("开始游戏") 这类文案，不在 say/menu 行里；
        // 统一标成 rpyc| 前缀（走字符串覆盖层），不能按源码行回写。
        foreach (var ui in ExtractMarkedUiStrings(text))
        {
            if (!IsSafeOverlayText(ui, markedUi: true)) continue;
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
        // 运行时屏幕/输入常量：去重后标 Kind=runtime，由覆盖层字典 + Text/renpy.input 钩子生效。
        var runtimeSeen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < lines.Length; i++)
        {
            var trimmedLine = lines[i].Trim();
            if (trimmedLine.Length == 0 || trimmedLine.StartsWith("#", StringComparison.Ordinal)) continue;
            var candidates = new List<string>();
            var sm = ScreenTextLine.Match(lines[i]);
            if (sm.Success)
            {
                var after = sm.Groups["after"].Value.TrimStart();
                if (!after.StartsWith("+", StringComparison.Ordinal) && !after.StartsWith("%", StringComparison.Ordinal) &&
                    !after.StartsWith(".format", StringComparison.Ordinal) && !after.StartsWith(".replace", StringComparison.Ordinal))
                    candidates.Add(sm.Groups["text"].Value);
            }
            foreach (Match im in InputCallLine.Matches(lines[i])) candidates.Add(im.Groups["text"].Value);
            foreach (var literal in candidates)
            {
                var runtime = DecodePyLiteral(literal);
                if (!runtimeSeen.Add(runtime)) continue;
                if (System.Text.RegularExpressions.Regex.IsMatch(runtime, @"\s(?:==|=|!=)\s")) continue; // 调试/赋值样式的 HUD 不是人类文案
                if (!IsSafeOverlayText(runtime, markedUi: false)) continue;
                if (!TextFilter.ShouldTranslate(runtime, options)) continue;
                result.Segments.Add(new Segment
                {
                    Id = $"{rel}|rt{i + 1}",
                    File = rel,
                    Locator = (i + 1).ToString(),
                    Original = literal,
                    Kind = "runtime"
                });
                added++;
            }
        }
        return added;
    }

    /// <summary>
    /// 是否是能安全写进 Ren'Py 覆盖层的文本：颜色字面量、资源路径/扩展名、URL、printf/模板占位、
    /// 正则/明显代码、未标记来源的纯标识符/属性名一律拒绝。UI 的 _()/__() 单词标签（Back/Skip/Q.Save）放行。
    /// </summary>
    internal static bool IsSafeOverlayText(string? text, bool markedUi)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim();
        if (t.Length == 0) return false;
        if (ColorLiteral.IsMatch(t)) return false;
        if (UrlLiteral.IsMatch(t)) return false;
        // printf 风格占位符（%s、%(name)s、%1$s 等）与样式模板变量 [prefix_] 一律拒绝。
        if (PrintfPlaceholder.IsMatch(t)) return false;
        if (Regex.IsMatch(t, @"\[[a-z][a-z0-9_]*_\]")) return false;
        // 去掉 Ren'Py 文本标签/插值后再判路径、扩展名和是否真有人类文字（保留 {size}..{/size}、{a=url}文字{/a}、[mname]?）。
        var visible = TextTags.Replace(t, "");
        if (string.IsNullOrWhiteSpace(visible)) return false;
        if (!visible.Any(char.IsLetter)) return false;                // 只剩占位/标点/数字/符号
        var vt = visible.Trim();
        if (UrlLiteral.IsMatch(vt)) return false;
        if (vt.StartsWith("/") || vt.StartsWith("\\") || vt.EndsWith("/")) return false;
        if (vt.Contains('\\')) return false;                          // 路径/转义残片
        if (AssetExtension.IsMatch(vt)) return false;
        if (ResourceDirPath.IsMatch(vt)) return false;
        if (vt.Contains('/') && !visible.Any(char.IsWhiteSpace)) return false; // 单个无空格 token 里的斜杠 = 路径/正则，不放行
        if (RegexLiteralLike.IsMatch(t)) return false;
        if (!markedUi && IdentifierLike.IsMatch(t) && (t.Contains('_') || t.Contains('.'))) return false;
        if (!markedUi && IdentifierLike.IsMatch(t) && t.Length > 24 && t.Skip(1).All(c => c < 128) &&
            t.Any(char.IsUpper) && t.Skip(1).Any(char.IsUpper)) return false;
        if (!markedUi && (t.Contains(" = ") || t.StartsWith("def ") || t.StartsWith("class ") ||
                          t.StartsWith("return ") || t.StartsWith("renpy.") || t.StartsWith("store."))) return false;
        return true;
    }

    /// <summary>
    /// 合并重复句：Ren'Py 的字符串覆盖层按字符串匹配，同一句只需要一条译文。
    /// 只对 rpyc| 片段去重：松散/归档 .rpy 保留各自行定位（运行时字典会自动去重）。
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
                        if (!IsSafeOverlayText(text, markedUi: false)) continue;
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
                        if (!seenUi.Add(text)) continue;
                        if (!IsSafeOverlayText(text, markedUi: true)) continue;
                        if (!TextFilter.ShouldTranslate(text, options)) continue;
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
    /// 从 game/*.rpa 里读 .rpy 脚本。归档保持只读；翻译通过 GTBox 覆盖层生效：
    /// 归档内对白/选项 → 运行时 say_menu_text_filter 字典；界面字符串 → translate strings。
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

            var scripts = archive.ByExtension(".rpy")
                .Where(e => !e.Name.StartsWith("tl/", StringComparison.OrdinalIgnoreCase) &&
                            !e.Name.Contains("/tl/", StringComparison.OrdinalIgnoreCase)).ToList();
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
                var rel = Path.GetFileName(archivePath) + "|" + entry.Name;
                try
                {
                    var bytes = archive.ReadEntry(entry);
                    var text = System.Text.Encoding.UTF8.GetString(bytes);
                    if (text.Contains('\uFFFD')) text = System.Text.Encoding.Latin1.GetString(bytes);
                    int added = ExtractFromSourceText(text, rel, options, result);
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
            result.Warnings.Add($"有 {foundScripts} 个 .rpy 在 .rpa 归档里，已提取可翻译文本；归档本身不会被修改，" +
                                "译文会写入 GTBox 覆盖层 game\\gtbox_translations.rpy（对白走运行时过滤器、界面走字符串翻译）。");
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
                            if (!IsSafeOverlayText(text, markedUi: false)) continue;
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
                        foreach (var text in ScanMarkedUiStrings(bytes))
                        {
                            if (!seenUi.Add(text)) continue;
                            if (!IsSafeOverlayText(text, markedUi: true)) continue;
                            if (!TextFilter.ShouldTranslate(text, options)) continue;
                            result.Segments.Add(new Segment
                            {
                                Id = $"{rel}#ui{result.Segments.Count}",
                                File = rel,
                                Locator = "ui",
                                Original = text,
                                Kind = "ui"
                            });
                        }
                        scanned += texts.Count;
                        result.FilesScanned++;
                        progress?.Report($"{entry.Name}（编译脚本）：{texts.Count} 段");
                    }
                    catch (Exception ex) { result.Warnings.Add($"{entry.Name}：{ex.Message}"); }
                }
            }
            if (scanned > 0)
                result.Warnings.Add($"归档里没有源码 .rpy，但有 {foundCompiled} 个 .rpyc；已从编译脚本里扫出 {scanned} 段文本" +
                                    "（归档只读，译文走 GTBox 覆盖层）。");
            else
                result.Warnings.Add($"归档里只有 {foundCompiled} 个 .rpyc，而且没扫到文本" +
                                    "（可能编译脚本里字符串被拆散/分片存储）。可以先解包再 unrpyc 反编译。");
            Log.Warn($"Ren'Py 归档只有 .rpyc：{foundCompiled} 个，扫出 {scanned} 段");
        }
    }

    // ───────────────────────── 回写：只写 GTBox 覆盖层，绝不再改原始 .rpy/.rpa ─────────────────────────

    public PatchResult Apply(GameEntry game, TranslationProject project, PatchOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        var result = new PatchResult();
        LastPatchFailed = false;
        ct.ThrowIfCancellationRequested();

        int totalTranslated = project.Segments.Count(s => !s.Excluded && s.HasTranslation && s.Original != s.Translated);
        if (totalTranslated == 0)
        {
            result.Warnings.Add("没有需要回写的译文");
            return result;
        }
        var plan = RenpyTranslationOverlay.PlanForProject(game, project, null);
        var detail = RenpyTranslationOverlay.Describe(plan);
        if (options.PreviewOnly)
        {
            if (plan.TotalEntries > 0)
            {
                result.Warnings.Add($"预览：将生成 game\\{RenpyTranslationOverlay.FileName}（{detail}；重启游戏生效；删掉该文件及 .rpyc 即可卸载）");
                result.ValuesChanged += plan.TotalEntries;
            }
            else
            {
                result.Warnings.Add("预览：" + detail);
            }
            return result;
        }

        var overlayRel = "game/" + RenpyTranslationOverlay.FileName;
        if (plan.TotalEntries > 0 && !options.Allows(overlayRel))
        {
            LastPatchFailed = true;
            result.Warnings.Add("失败：本次未允许写入 " + overlayRel + "，未写任何译文（" + detail + "）");
            return result;
        }

        var (ok, msg, written) = RenpyTranslationOverlay.WritePlan(game, plan);
        if (!ok)
        {
            LastPatchFailed = true;
            result.Warnings.Add("失败：" + msg);
            return result;
        }

        if (written > 0)
        {
            result.ChangedPaths.Add(overlayRel);
            result.FilesChanged = 1;
            result.ValuesChanged += written;
        }
        progress?.Report(msg);
        result.Warnings.Add(msg);

        // 归档来源的对白/选项：明确给出可生效数量，不再让“只落 UI”被误认为全部生效。
        int archiveEntries = project.Segments.Count(s =>
            !s.Excluded && s.HasTranslation && s.Original != s.Translated && s.File.Contains('|'));
        if (archiveEntries > 0)
        {
            int archiveSayTotal = project.Segments.Count(s =>
                !s.Excluded && s.HasTranslation && s.Original != s.Translated && s.File.Contains('|') &&
                !string.Equals(s.Kind, "ui", StringComparison.OrdinalIgnoreCase) &&
                !s.File.StartsWith("rpyc|", StringComparison.OrdinalIgnoreCase));
            result.Warnings.Add($"归档来源译文：{archiveEntries:N0} 条（其中对白/选项 {archiveSayTotal:N0} 条）；" +
                                $"本次覆盖层实际生效 {plan.TotalEntries:N0} 条（对白/选项 {plan.SayEntries:N0}、界面字符串 {plan.StringEntries:N0}），" +
                                $"跳过 {plan.SkippedExisting + plan.SkippedInvalid + plan.SkippedSame:N0} 条（游戏自带 tl 已定义 {plan.SkippedExisting:N0}、非文本 {plan.SkippedInvalid:N0}、原文=译文 {plan.SkippedSame:N0}）。归档文件保持只读未改。");
        }
        else if (plan.SkippedInvalid > 0 || plan.SkippedExisting > 0)
        {
            result.Warnings.Add($"已跳过：游戏自带 tl 已定义 {plan.SkippedExisting:N0} 条、非文本/不安全 {plan.SkippedInvalid:N0} 条。");
        }
        Log.Info(result.Summary);
        return result;
    }

    private static bool RenpyTranslationOverlayIsCompiled(Segment s) =>
        s.File.StartsWith("rpyc|", StringComparison.OrdinalIgnoreCase);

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
                if (rel.StartsWith("game/tl/", StringComparison.OrdinalIgnoreCase) || rel.StartsWith("tl/", StringComparison.OrdinalIgnoreCase)) continue;
                // renpy/ 是引擎自带的脚本（00style.rpy 等），extracted 出来全是引擎文案
                if (rel.StartsWith("renpy/", StringComparison.OrdinalIgnoreCase)) continue;
                if (rel.Contains("/cache/") || rel.Contains("/saves/") || rel.Contains("python-packages")) continue;
                if (seen.Add(rel)) yield return f;
            }
        }
    }

    // ───────────────────────── Python 字符串字面量解码/编码 ─────────────────────────

    internal static string Unescape(string s) =>
        s.Replace("\\n", "\n").Replace("\\\"", "\"").Replace("\\\\", "\\");

    internal static string Escape(string s) =>
        s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "\\n");

    /// <summary>把 Python 字符串字面量的内容（不含外层引号）还原成运行时字符串。</summary>
    internal static string DecodePyLiteral(string s)
    {
        if (!s.Contains('\\')) return s;
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (c != '\\' || i + 1 >= s.Length) { sb.Append(c); continue; }
            var n = s[++i];
            switch (n)
            {
                case 'n': sb.Append('\n'); break;
                case 't': sb.Append('\t'); break;
                case 'r': sb.Append('\r'); break;
                case 'a': sb.Append('\a'); break;
                case 'b': sb.Append('\b'); break;
                case 'f': sb.Append('\f'); break;
                case 'v': sb.Append('\v'); break;
                case '\\': sb.Append('\\'); break;
                case '"': sb.Append('"'); break;
                case '\'': sb.Append('\''); break;
                case '\n': break;                              // 行续接
                case 'x':
                    if (i + 2 < s.Length && TryHex(s, i + 1, 2, out var hx)) { sb.Append((char)hx); i += 2; }
                    else sb.Append('x');
                    break;
                case 'u':
                    if (i + 4 < s.Length && TryHex(s, i + 1, 4, out var hu)) { sb.Append((char)hu); i += 4; }
                    else sb.Append('u');
                    break;
                case 'U':
                    if (i + 8 < s.Length && TryHex(s, i + 1, 8, out var hU) && hU <= 0x10FFFF) { sb.Append(char.ConvertFromUtf32((int)hU)); i += 8; }
                    else sb.Append('U');
                    break;
                default:
                    if (n >= '0' && n <= '7')
                    {
                        int val = n - '0', cnt = 1;
                        while (cnt < 3 && i + 1 < s.Length && s[i + 1] >= '0' && s[i + 1] <= '7') { val = val * 8 + (s[++i] - '0'); cnt++; }
                        sb.Append((char)val);
                    }
                    else sb.Append(n);
                    break;
            }
        }
        return sb.ToString();
    }

    private static bool TryHex(string s, int start, int len, out uint value)
    {
        value = 0;
        if (start + len > s.Length) return false;
        for (int k = 0; k < len; k++)
        {
            var c = s[start + k];
            int d = c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1;
            if (d < 0) return false;
            value = value * 16 + (uint)d;
        }
        return true;
    }

    /// <summary>解码带引号前缀的 Python 字符串字面量（如 old "..." 右侧）；失败返回 null。</summary>
    internal static string? DecodePythonLiteralToken(string token)
    {
        var t = token.Trim();
        int i = 0;
        while (i < t.Length && t[i] is 'r' or 'R' or 'u' or 'U' or 'b' or 'B' or 'f' or 'F') i++;
        if (i >= t.Length) return null;
        var rawPrefix = i > 0 && t[..i].IndexOf('r') >= 0 || i > 0 && t[..i].IndexOf('R') >= 0;
        var q = t[i];
        if (q != '"' && q != '\'') return null;
        bool triple = i + 2 < t.Length && t[i + 1] == q && t[i + 2] == q;
        var start = i + (triple ? 3 : 1);
        var end = t.Length - (triple ? 3 : 1);
        if (end < start || t[end] != q) return null;
        if (triple && (end + 1 >= t.Length || t[end + 1] != q || t[end + 2] != q)) return null;
        if (!triple && end + 1 != t.Length) return null;
        var inner = t[start..end];
        return rawPrefix ? inner : DecodePyLiteral(inner);
    }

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
            var t = DecodePyLiteral(m.Groups["text"].Value).Trim();
            if (t.Length is 0 or > 2000) continue;
            yield return t;
        }
    }
}
