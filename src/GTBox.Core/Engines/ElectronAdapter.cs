using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using GTBox.Core.Models;

namespace GTBox.Core.Engines;

/// <summary>
/// Electron 游戏：读 <c>resources/app.asar</c> 里的文本，**可写回**（重打包 asar，写前自动备份）。
///
/// 提取范围：
/// - <c>game/**/*.json</c>：按结构取字符串（主要文案在这里）
/// - <c>game/i18n/&lt;语言&gt;/**</c>：**源语言**的表当原文收下，非源语言的表跳过（v1.84.15 起）
/// - <c>game/**/*.js</c> / <c>*.html</c>：只取 UI 文案，<c>Kind=runtime</c>，**只读不回写**
///   （打包后的运行时代码，改它风险高；界面文案以 JSON 里的为准）
///
/// 回写：把译文按「带引号的 JSON 字面量」精确替换回包内 JSON，改完必须仍是合法 JSON，
/// 否则放弃该文件；随后重建 asar 头并原子替换，写前备份 app.asar。
/// </summary>
public sealed class ElectronAdapter : IEngineAdapter
{
    private const long MaxJsonBytes = 16L * 1024 * 1024;

    public string Id => "electron";
    public string DisplayName => "Electron";
    public bool CanExtract => true;
    public bool CanPatch => true;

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

    private static bool IsGameJson(string name, string? sourceLang = null)
    {
        if (!name.StartsWith("game/", StringComparison.OrdinalIgnoreCase)) return false;
        if (!name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) return false;
        if (IsNonSourceI18n(name, sourceLang)) return false;
        if (name.Contains("node_modules/", StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    /// <summary>
    /// <c>game/i18n/</c> 下**非源语言**的语言包才算译文表、要跳过；
    /// 源语言（默认 en）的包是原文，必须提取——否则把英文原文放在
    /// <c>game/i18n/en.json</c> 的游戏会被整包跳过，一条都提不到。
    /// 没有语言段的文件（如 <c>game/i18n/index.json</c>）不是文本，跳过。
    /// </summary>
    internal static bool IsNonSourceI18n(string name, string? sourceLang)
    {
        const string prefix = "game/i18n/";
        if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        var rest = name[prefix.Length..];
        var slash = rest.IndexOf('/');
        var seg = slash < 0 ? rest : rest[..slash];
        if (seg.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) seg = seg[..^5];
        if (seg.Length is < 2 or > 8) return true;                       // index 之类
        if (!seg.All(ch => char.IsLetter(ch) || ch == '_' || ch == '-')) return true;
        var src = string.IsNullOrWhiteSpace(sourceLang) ? "en" : sourceLang!;
        return !LocaleMatches(seg, src);
    }

    /// <summary>语言标签是否等价（en / en_US / en-US / pt-BR 这类）。</summary>
    internal static bool LocaleMatches(string a, string b)
    {
        static string Primary(string s)
        {
            var norm = s.Replace('-', '_');
            var cut = norm.IndexOf('_');
            return (cut < 0 ? norm : norm[..cut]).ToLowerInvariant();
        }
        return Primary(a) == Primary(b);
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

        var jsonEntries = archive.Entries.Where(e => IsGameJson(e.Name, options.SourceLang)).ToList();
        // 真正被跳过的数量：按同一套判定算，避免"源语言换了但提示还说 23 个"
        var i18nCount = archive.Entries.Count(e =>
            e.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) &&
            IsNonSourceI18n(e.Name, options.SourceLang));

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

        // 2) game/**/*.js 与 *.html 里的 UI 文案（只读：Kind=runtime，写回不会碰）
        var jsAdded = ScanJsUi(archive, options, result, ct) + ScanHtmlUi(archive, options, result, ct);

        if (i18nCount > 0)
            result.Warnings.Add($"跳过 {i18nCount} 个非源语言的 game/i18n 语言包（那是译文，不是原文）。");

        result.Warnings.Add("Electron 的写回会重打包 app.asar（写前自动备份、写后校验）；" +
                            "游戏语言若仍显示原文，检查游戏内语言设置或 i18n 表是否优先。");

        result.Summary = $"扫描 {result.FilesScanned} 个 JSON（app.asar 内共 {archive.Entries.Count} 个文件），" +
                         $"提取 {result.Segments.Count} 条" + (jsAdded > 0 ? $"（其中 JS 文案 {jsAdded} 条，只读）" : "");
        Log.Info(result.Summary);
        return result;
    }

    private static readonly System.Text.Json.JsonSerializerOptions LiteralJson = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>把字符串序列化成 JSON 字面量（带引号），中文保持可读而不是 \uXXXX。</summary>
    private static string SerializeLiteral(string s)
        => System.Text.Json.JsonSerializer.Serialize(s, LiteralJson);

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

    /// <summary>扫描 game/**/*.js 里的字符串字面量，挑"像文案"的作为只读条目（给运行时注入用）。</summary>
    private static readonly Regex TemplateLiteralRx = new(@"`((?:\\.|[^`\\])*)`", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.CultureInvariant);
    private static readonly Regex TemplateWsRx = new(@"\s+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex TemplateBlockEndRx = new(@"<br\s*/?>|</(?:div|p|li|h[1-6]|tr|button|label|section|article|header|footer|title|option|select|textarea|ul|ol|table|td|th)\s*>", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex TemplateStyleScriptRx = new(@"<(style|script)\b[^>]*>[\s\S]*?</\1\s*>", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex TemplateTagRx = new(@"<[^>]*>", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex TemplateHtmlTagRx = new(@"</?(?:div|span|p|br|b|i|em|strong|a|button|h[1-6]|ul|ol|li|label|section|article|header|footer|small|img|input|style|script|table|tr|td|th|option|select|textarea)\b[^>]*>", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex TemplateTitleLabelRx = new(@"^[A-Z][A-Za-z]{3,39}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex TemplateInterpIdentRx = new(@"\$\{\s*([A-Za-z_$][\w$]*)\s*\}", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex TemplateQuotedRx = new(@"'(?:\\[\s\S]|[^'\\\r\n])*'|""(?:\\[\s\S]|[^""\\\r\n])*""", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex TemplateCommentRx = new(@"/\*[\s\S]*?\*/|//[^\r\n]*", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// 模板字符串（反引号）里硬编码的 UI 文案：JsLiterals 为防误伤整体跳过模板字符串，欢迎页/弹窗的
    /// innerHTML 模板与按钮标签就漏掉了。这里只收：① 含 HTML 标记的模板 → 去标签按块/换行拆成与
    /// DOM 文本节点一致的整句（内联 &lt;b&gt;/&lt;a&gt; 合并进句子）；② 纯文案短标签（如 Continue）。
    /// 同一文件里 `var xn=`0.38.2`` 这类简单字符串常量会先折进插值（A GAME BY…v${xn} → v0.38.2）；
    /// 仍剩动态 ${…} 的行跳过（运行时求值后才成文，静态键匹配不上）；样式/脚本块不提取。
    /// </summary>
    // shortcut: 反引号/同文件字符串常量用正则扫（不解析表达式/跨文件变量），只覆盖硬编码 HTML/纯文案标签与简单常量插值；复杂 JSX/动态数据/拼接 UI 需另做解析。
    internal static List<string> ExtractTemplateUiTexts(string js, ExtractionOptions options)
    {
        var texts = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var bodies = new List<string>();
        foreach (Match tm in TemplateLiteralRx.Matches(js)) bodies.Add(tm.Groups[1].Value);
        // 只在 JS 代码区找“标识符=字面量”：模板/字符串字面量整体抹成等长空格，HTML 属性 id="app" 不再被当成常量。
        var jsCode = TemplateLiteralRx.Replace(js, m => new string(' ', m.Length));
        jsCode = TemplateQuotedRx.Replace(jsCode, m => new string(' ', m.Length));
        jsCode = TemplateCommentRx.Replace(jsCode, m => new string(' ', m.Length));
        var consts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var b in bodies)
        {
            foreach (Match im in TemplateInterpIdentRx.Matches(b))
            {
                var name = im.Groups[1].Value;
                if (consts.ContainsKey(name)) continue;
                var am = Regex.Match(jsCode, @"(?:^|[;,{(\s])" + Regex.Escape(name) + @"\s*=");
                if (!am.Success) continue;
                var p = am.Index + am.Length;
                while (p < js.Length && char.IsWhiteSpace(js[p])) p++;
                if (p >= js.Length) continue;
                var q = js[p];
                if (q != '`' && q != '\'' && q != '"') continue;
                var end = js.IndexOf(q, p + 1);
                if (end < 0) continue;
                var value = js.Substring(p + 1, end - p - 1);
                if (value.Length is < 1 or > 80) continue;
                if (value.IndexOf('$') >= 0 || value.IndexOf('\\') >= 0 || value.IndexOf('\n') >= 0 || value.IndexOf('\r') >= 0) continue;
                consts[name] = value;
            }
        }
        void Add(string raw)
        {
            var s = TemplateWsRx.Replace(raw, " ").Trim();
            if (s.Length < 2 || s.Length > 1000 || s.Contains("${") || s.Contains("{{")) return;
            if (!TextFilter.ShouldTranslate(s, options)) return;
            if (seen.Add(s)) texts.Add(s);
        }
        foreach (var rawBody in bodies)
        {
            var body = TemplateInterpIdentRx.Replace(rawBody, m => consts.TryGetValue(m.Groups[1].Value, out var v) ? v : m.Value);
            if (string.IsNullOrWhiteSpace(body)) continue;
            if (TemplateHtmlTagRx.IsMatch(body))
            {
                var html = TemplateStyleScriptRx.Replace(body, "\u0001");
                html = TemplateBlockEndRx.Replace(html, "\u0001");
                html = TemplateTagRx.Replace(html, "");
                html = WebUtility.HtmlDecode(html).Replace('\u00A0', ' ');
                foreach (var line in html.Split('\u0001')) Add(line);
            }
            else
            {
                // 还原 JS 模板里的引号/反引号转义，再和运行时 DOM 实际显示文本对齐（如 "I don\'t know."）。
                var s = TemplateWsRx.Replace(body, " ").Replace("\\'", "'").Replace("\\\"", "\"").Replace("\\`", "`").Trim();
                if (s.Length < 4 || s.Length > 600 || s.IndexOfAny(new[] { '{', '}', '=', ';', '<', '>', '[', ']', '\\' }) >= 0) continue;
                if (Regex.IsMatch(s, @"[a-z][A-Z]|[A-Z]{3,}[a-z]")) continue;   // 驼峰/缩写标识符（BackgroundCubeMaterial/PMREMGGXConvolution）
                // R107：叙事对白常以省略号/引号开头或超过120字符（如 Sunmeadow `...The farm looks just like I remember.`）；
                // 纯文本模板不再依赖同文件含HTML，去掉前导标点后按 LooksProse 判断，短UI标签仍只放行首字母大写的词。
                var proseCandidate = s.TrimStart('.', '…', '!', '?', '“', '”', '‘', '’', '"', '\'', '(', ')', '-', '–', '—', '*').TrimStart();
                var looksProse = proseCandidate.Length > 0 && TwineDocument.LooksProse(proseCandidate);
                var looksTitle = TemplateTitleLabelRx.IsMatch(s);
                if (!looksProse && !looksTitle) continue;
                // 英文源叙事：首字母必须大写；排除 CSS 选择器/错误标识与已内置的日文/中文变体，避免把非英文资源或代码当文案。
                var narrativeMarker = s.StartsWith("...", StringComparison.Ordinal) || (s.Length > 0 && "*“\"'()…".Contains(s[0]));
                if (proseCandidate.Length == 0 || (!char.IsUpper(proseCandidate[0]) && !narrativeMarker)) continue;
                if (Regex.IsMatch(s, @"[\u3040-\u30ff\u3400-\u9fff\uac00-\ud7af]") && !string.Equals(options.SourceLang, "ja", StringComparison.OrdinalIgnoreCase)) continue;
                if (Regex.IsMatch(s, @"(?:\.[A-Za-z_-][\w-]*\s*[,{]|\b[a-z]+[A-Z][A-Za-z]+\b)")) continue;
                Add(s);
            }
        }
        return texts;
    }

    private static int ScanJsUi(AsarArchive archive, ExtractionOptions options, ExtractionResult result, CancellationToken ct)
    {
        var added = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in archive.Entries)
        {
            ct.ThrowIfCancellationRequested();
            if (!entry.Name.StartsWith("game/", StringComparison.OrdinalIgnoreCase)) continue;
            if (!entry.Name.EndsWith(".js", StringComparison.OrdinalIgnoreCase)) continue;
            if (entry.Name.Contains("node_modules/", StringComparison.OrdinalIgnoreCase)) continue;
            if (entry.Size > 2_000_000) continue;
            try
            {
                var text = Encoding.UTF8.GetString(archive.ReadEntry(entry));
                if (text.Contains('\uFFFD')) continue;
                var codeValues = TwineCodeGuard.CollectCodeValues(text, 0);
                var rel = "app.asar|" + entry.Name;
                foreach (var lit in JsLiterals.Scan(text, 0))
                {
                    var s = lit.Value;
                    if (!TwineDocument.LooksProse(s)) continue;
                    if (!TextFilter.ShouldTranslate(s, options)) continue;
                    if (TwineCodeGuard.WhyUnsafe(text, lit.Start, lit.Length, s, codeValues) is not null) continue;
                    var key = Overlay.OverlayPackage.Normalize(s);
                    if (key.Length == 0 || !seen.Add(key)) continue;
                    result.Segments.Add(new Segment
                    {
                        Id = $"el-js-{entry.Name.GetHashCode():x}-{lit.Start}",
                        File = rel,
                        Locator = $"js:{lit.Start}:{lit.Length}",
                        Original = s.Trim(),
                        Kind = "runtime",
                        Speaker = ""
                    });
                    added++;
                }
                var tplIdx = 0;
                foreach (var s in ExtractTemplateUiTexts(text, options))
                {
                    var key = Overlay.OverlayPackage.Normalize(s);
                    if (key.Length == 0 || !seen.Add(key)) continue;
                    result.Segments.Add(new Segment
                    {
                        Id = $"el-js-tpl-{entry.Name.GetHashCode():x}-{tplIdx}",
                        File = rel,
                        Locator = $"js-tpl:{tplIdx}",
                        Original = s,
                        Kind = "runtime",
                        Speaker = ""
                    });
                    tplIdx++;
                    added++;
                }

                // R113/M1：动态模板（Kind=runtime-template）只收安全上下文的纯文本模板；static-folded 不重复收，
                // 仍由上面的既有静态提取负责。Id/Locator 用稳定文件哈希+Start+Length（不要用进程随机化的 GetHashCode）。
                var dynTemplates = new List<JsTemplateCandidate>();
                try { dynTemplates = JsTemplateExtractor.Extract(text, rel).Candidates; } catch { }
                var fileTag = StableTemplateFileTag(rel);
                foreach (var cand in dynTemplates)
                {
                    if (string.Equals(cand.Kind, "nested-static", StringComparison.Ordinal)
                        || string.Equals(cand.Kind, "static-template", StringComparison.Ordinal))
                    {
                        if (!IsSafeNestedStatic(cand)) continue;
                        var nkey = Overlay.OverlayPackage.Normalize(cand.Template);
                        if (nkey.Length == 0 || !seen.Add(nkey)) continue;
                        var staticKind = string.Equals(cand.Kind, "static-template", StringComparison.Ordinal)
                            ? "static" : "nested";
                        result.Segments.Add(new Segment
                        {
                            Id = $"el-js-tpl-{staticKind}-{fileTag}-{cand.Start}-{cand.Length}",
                            File = rel,
                            Locator = staticKind == "static"
                                ? $"js-tpl-static:{cand.Start}:{cand.Length}"
                                : $"js-tpl-nested-static:{cand.Start}:{cand.Length}",
                            Original = cand.Template,
                            Translated = "",
                            Kind = "runtime",
                            Speaker = ""
                        });
                        added++;
                        continue;
                    }
                    if (!string.Equals(cand.Kind, "dynamic-template", StringComparison.Ordinal)) continue;
                    if (!IsSafeRuntimeTemplate(cand)) continue;
                    var key = Overlay.OverlayPackage.Normalize(cand.Template);
                    if (key.Length == 0 || !seen.Add(key)) continue;
                    result.Segments.Add(new Segment
                    {
                        Id = $"el-js-tpl-dyn-{fileTag}-{cand.Start}-{cand.Length}",
                        File = rel,
                        Locator = $"js-tpl-dynamic:{cand.Start}:{cand.Length}",
                        Original = cand.Template,
                        Translated = "",
                        Kind = "runtime-template",
                        Speaker = ""
                    });
                    added++;
                }
            }
            catch { }
        }
        return added;
    }

    private static readonly Regex RuntimeTemplateMarkerRx = new(@"⟦\d+⟧", RegexOptions.Compiled);
    private static readonly Regex RuntimeTemplateDiagContextRx = new(@"(?:_warn|_error|_log)\w*\s*\(|TypeError|console\.", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex RuntimeTemplateDiagTextRx = new(@"\b(?:ignored|undefined|renamed to|dropped|skipped)\b|does not exist|not valid JSON|\bis not a\b|\bcannot\b|not here|nobody joins|could not join|did not|is not in the party|a value of ⟦|needs the player|is not a name|cannot stand alone|reserved word|the party member|the villager|numbers are plain decimals|the player is the player's", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex RuntimeTemplateInternalShapeRx = new(@"__| › |\(from line|^line ⟦\d+⟧:|^⟦\d+⟧: (?:the |""|nobody)|^Story file ""|^Level "".*"" of campaign|^the ⟦\d+⟧ level$|\bg lu-flat\b|^a rock of ⟦\d+⟧$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Electron 动态模板接入的保守过滤：沿用 R113 原型，并排除明显 CSS/诊断/内部路径模板，避免噪声进入翻译队列。</summary>
    private static bool IsSafeRuntimeTemplate(JsTemplateCandidate cand)
    {
        if (cand.PlaceholderCount is < 1 or > 8) return false;
        if (string.IsNullOrWhiteSpace(cand.Template) || cand.Template.Length > 1200) return false;
        // 必须存在自然空白（把占位替换成 X 后判断；避免把仅有占位分隔的 property/key 拼接当文案）。
        var natural = RuntimeTemplateMarkerRx.Replace(cand.Template, "X");
        if (!natural.Any(char.IsWhiteSpace)) return false;
        if (RuntimeTemplateDiagContextRx.IsMatch(cand.Context ?? "")) return false;
        if (RuntimeTemplateInternalShapeRx.IsMatch(cand.Template)) return false;
        if (RuntimeTemplateDiagTextRx.IsMatch(cand.Template)) return false;
        if (Regex.IsMatch(cand.Template, @"\bnot read\b|\bunknown kind\b|\btables are version\b", RegexOptions.IgnoreCase)) return false;
        if (Regex.IsMatch(cand.Template, @"did you mean|is none\b|these ⟦\d+⟧ lines are|^no version$|^\(gold is built in\)$|\bpose on the\b|\bfestival sheet\b|^this line is$|no ready / cast", RegexOptions.IgnoreCase)) return false;
        return true;
    }

    /// <summary>R115：嵌套反引号表达式里的静态条件分支文案（如天气提示/复数分支）作为普通运行时词典条目。</summary>
    private static bool IsSafeNestedStatic(JsTemplateCandidate cand)
    {
        if (cand.PlaceholderCount != 0 || string.IsNullOrWhiteSpace(cand.Template) || cand.Template.Length > 500) return false;
        var natural = cand.Template.Trim();
        if (!Regex.IsMatch(natural, @"[A-Za-z]{2,}")) return false;
        if (RuntimeTemplateDiagContextRx.IsMatch(cand.Context ?? "")) return false;
        if (RuntimeTemplateInternalShapeRx.IsMatch(natural)) return false;
        if (RuntimeTemplateDiagTextRx.IsMatch(natural)) return false;
        if (Regex.IsMatch(natural, @"\bnot read\b|\bunknown kind\b|\btables are version\b", RegexOptions.IgnoreCase)) return false;
        if (Regex.IsMatch(natural, @"did you mean|is none\b|these ⟦\d+⟧ lines are|^no version$|^\(gold is built in\)$|\bpose on the\b|\bfestival sheet\b|^this line is$|no ready / cast", RegexOptions.IgnoreCase)) return false;
        return true;
    }

    private static string StableTemplateFileTag(string rel)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(rel));
        return Convert.ToHexString(hash, 0, 6).ToLowerInvariant();
    }

    /// <summary>扫描 game/**/*.html 的文本节点与属性文案（只读）。</summary>
    private static int ScanHtmlUi(AsarArchive archive, ExtractionOptions options, ExtractionResult result, CancellationToken ct)
    {
        var added = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in archive.Entries)
        {
            ct.ThrowIfCancellationRequested();
            if (!entry.Name.StartsWith("game/", StringComparison.OrdinalIgnoreCase)) continue;
            if (!entry.Name.EndsWith(".html", StringComparison.OrdinalIgnoreCase)) continue;
            if (entry.Size > 1_000_000) continue;
            try
            {
                var text = Encoding.UTF8.GetString(archive.ReadEntry(entry));
                if (text.Contains('\uFFFD')) continue;
                var rel = "app.asar|" + entry.Name;
                var idx = 0;
                foreach (var pair in TwineMarkup.Candidates(text))
                {
                    idx++;
                    var s = pair.Text;
                    if (!TextFilter.ShouldTranslate(s, options)) continue;
                    var key = Overlay.OverlayPackage.Normalize(s);
                    if (key.Length == 0 || !seen.Add(key)) continue;
                    result.Segments.Add(new Segment
                    {
                        Id = $"el-html-{idx}-{entry.Name.GetHashCode():x}",
                        File = rel,
                        Locator = $"html:{idx}",
                        Original = s.Trim(),
                        Kind = "runtime",
                        Speaker = ""
                    });
                    added++;
                }
                foreach (var v in TwineMarkup.AttrCandidates(text))
                {
                    if (!TextFilter.ShouldTranslate(v, options)) continue;
                    var key = Overlay.OverlayPackage.Normalize(v);
                    if (key.Length == 0 || !seen.Add(key)) continue;
                    result.Segments.Add(new Segment
                    {
                        Id = $"el-html-attr-{entry.Name.GetHashCode():x}-{added}",
                        File = rel,
                        Locator = $"html-attr:{added}",
                        Original = v.Trim(),
                        Kind = "runtime",
                        Speaker = ""
                    });
                    added++;
                }
            }
            catch { }
        }
        return added;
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

    /// <summary>
    /// 写回：只改 <c>game/**/*.json</c> 里的字符串（按 json 转义后的整串精确替换，其余字节不动），
    /// 重新打包 asar；先备份原 asar，再写临时文件、校验能重新读出来，最后原子替换。
    /// </summary>
    public PatchResult Apply(GameEntry game, TranslationProject project, PatchOptions options,
        IProgress<string>? progress, CancellationToken ct)
    {
        var result = new PatchResult();
        var asarPath = FindAsar(game);
        if (asarPath is null)
        {
            result.Warnings.Add("没找到 resources/app.asar，无法写回。");
            return result;
        }

        // 按文件分组：File 形如 app.asar|game/levels/x.json
        var groups = project.Segments
            .Where(s => s.HasTranslation && s.Original != s.Translated && s.File.Contains('|'))
            .GroupBy(s => s.File, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (groups.Count == 0)
        {
            result.Warnings.Add("没有需要写回的译文");
            return result;
        }

        AsarArchive archive;
        try { archive = AsarArchive.Open(asarPath); }
        catch (Exception ex)
        {
            result.Warnings.Add("读取 app.asar 失败：" + ex.Message);
            return result;
        }

        var replacements = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var skippedKeys = 0;
        var jsSkipped = 0;
        foreach (var group in groups)
        {
            ct.ThrowIfCancellationRequested();
            var entryName = group.Key[(group.Key.IndexOf('|') + 1)..];
            var entry = archive.Entries.FirstOrDefault(e => e.Name == entryName);
            if (entry is null || entry.Unpacked)
            {
                result.Warnings.Add($"{entryName}：不在包内，跳过");
                continue;
            }

            // 同一个原文可能有多条译文（不同位置），取第一条非空的
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var seg in group)
            {
                var origin = seg.Original;
                if (origin.Length == 0 || seg.Kind == "other")
                {
                    if (options.PreviewOnly) result.Warnings.Add($"{seg.File} · {seg.Locator} 键名或空原文，已跳过");
                    skippedKeys++;
                    continue;
                }
                if (!map.ContainsKey(origin)) map[origin] = seg.Translated;
            }
            if (map.Count == 0) continue;

            string text;
            try { text = System.Text.Encoding.UTF8.GetString(archive.ReadEntry(entry)); }
            catch (Exception ex) { result.Warnings.Add($"{entryName}：读取失败 {ex.Message}"); continue; }

            var updated = text;
            int changed = 0;
            foreach (var (origin, translated) in map)
            {
                var needle = SerializeLiteral(origin);      // 带引号、已转义（中文保持原样，不转 \uXXXX）
                var replacement = SerializeLiteral(translated);
                if (!updated.Contains(needle, StringComparison.Ordinal))
                {
                    if (options.PreviewOnly) result.Warnings.Add($"{entryName} 找不到原文：{origin}");
                    continue;
                }
                updated = updated.Replace(needle, replacement, StringComparison.Ordinal);
                changed++;
            }
            if (updated == text) continue;

            // .json 必须还是合法 JSON，否则宁可不改这个文件。
            // .js 是打包后的运行时代码（提取时那些 UI 文案是 Kind=runtime、只读），
            // 不能拿 JsonNode.Parse 去校验它 —— 以前对 .js 也解析，导致每个 js 都报
            // 「替换后 JSON 不合法」，既误导用户又白干活。改成明确跳过，并只提示一次。
            if (entryName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                try { System.Text.Json.Nodes.JsonNode.Parse(updated); }
                catch (Exception ex)
                {
                    result.Warnings.Add($"{entryName}：替换后 JSON 不合法，已放弃（{ex.Message}）");
                    continue;
                }
            }
            else
            {
                jsSkipped++;
                continue;
            }

            replacements[entryName] = System.Text.Encoding.UTF8.GetBytes(updated);
            result.ValuesChanged += changed;
            result.FilesChanged++;
            progress?.Report($"{entryName}：{changed} 处");
        }

        if (skippedKeys > 0)
            result.Warnings.Add($"有 {skippedKeys} 条译文对应的是 JSON 键名（不是文案），写回时不动它们。");
        if (jsSkipped > 0)
            result.Warnings.Add($"有 {jsSkipped} 个 .js 里的文案没有回写（打包后的运行时代码，只读；界面文案以 JSON 里的为准）。");
        if (replacements.Count == 0)
        {
            result.Warnings.Add("没有内容可写（原文可能已经变了，建议重新提取）");
            return result;
        }

        // 备份 → 写临时包 → 校验 → 原子替换
        var physicalFile = Path.GetRelativePath(game.RootDir, asarPath);
        if (!options.Allows(physicalFile)) throw new IOException("目标文件在预览后发生变化，请重新预览。");
        result.ChangedPaths.Add(physicalFile);
        if (options.PreviewOnly)
        {
            return result;
        }
        if (options.CreateBackup)
        {
            try
            {
                var relAsar = Path.GetRelativePath(game.RootDir, asarPath).Replace('\\', '/');
                var manifest = new GTBox.Core.Storage.BackupService()
                    .Create(game, new[] { relAsar }, "patch", "Electron 写回前备份 app.asar");
            result.BackupId = GTBox.Core.Storage.BackupService.NormalizeBackupId(manifest.Id);
                if (manifest.Files.Count == 0)
                {
                    result.Warnings.Add("备份 app.asar 失败（没有文件被复制），已中止写回。");
                    return result;
                }
            }
            catch (Exception ex)
            {
                result.Warnings.Add("备份 app.asar 失败，已中止写回：" + ex.Message);
                return result;
            }
        }

        var temp = asarPath + ".gtbox-new";
        try
        {
            archive.Repack(temp, replacements);

            // 校验：能重新打开、条目数一致、抽查写入的 JSON 里确实有新译文
            var check = AsarArchive.Open(temp);
            if (check.Entries.Count != archive.Entries.Count)
                throw new InvalidDataException($"条目数不一致（{archive.Entries.Count} → {check.Entries.Count}）");
            foreach (var (name, bytes) in replacements)
            {
                var e = check.Entries.First(x => x.Name == name);
                var round = System.Text.Encoding.UTF8.GetString(check.ReadEntry(e));
                if (round != System.Text.Encoding.UTF8.GetString(bytes))
                    throw new InvalidDataException($"{name} 回读内容与写入不一致");
            }

            if (options.ClearReadOnly)
            {
                try { File.SetAttributes(asarPath, File.GetAttributes(asarPath) & ~FileAttributes.ReadOnly); }
                catch { }
            }
            File.Move(temp, asarPath, overwrite: true);
        }
        catch (Exception ex)
        {
            result.Warnings.Add("重打包失败，原 app.asar 未被修改：" + ex.Message);
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            return result;
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
        }

        result.Warnings.Add($"已重打包 {Path.GetFileName(asarPath)}" +
                            (result.BackupId is null ? "" : $"（备份：{result.BackupId}）"));
        result.Warnings.Add("Electron 包里若有 game/i18n 语言表且游戏在用，优先显示的是 i18n 译文；" +
                            "必要时在游戏里切到默认语言。");
        return result;
    }

    public string? FindSaveDirectory(GameEntry game)
        => null;
}
