using System.Text;
using System.Text.RegularExpressions;

namespace GTBox.Core.Engines;

/// <summary>一个 JS 模板字面量（反引号）的只读词法解析结果。</summary>
public sealed class JsTemplateLiteral
{
    public int Start { get; set; }
    public int Length { get; set; }
    public string RawBody { get; set; } = "";
    /// <summary>literal 片段数量 = Expressions.Count + 1（含空片段）。</summary>
    public List<string> LiteralChunks { get; set; } = new();
    public List<string> Expressions { get; set; } = new();
    public bool HasNestedTemplateInExpression { get; set; }
    /// <summary>0=顶层模板；&gt;0=出现在外层 ${...} 表达式内部的反引号模板（Start/Length 仍是整份 js 的绝对偏移）。</summary>
    public int NestingDepth { get; set; }
}

/// <summary>M1 动态模板候选：Template/Original 与未来 Translated 使用 ⟦0⟧ 占位符。</summary>
public sealed class JsTemplateCandidate
{
    public string File { get; set; } = "";
    public int Start { get; set; }
    public int Length { get; set; }
    /// <summary>dynamic-template（含动态 ${...}）、static-folded（同文件常量全部折叠成具体句）、nested-static（嵌套内层静态分支）或 static-template（玩家上下文中的纯静态反引号短语）。</summary>
    public string Kind { get; set; } = "dynamic-template";
    public string Template { get; set; } = "";
    public string RawTemplate { get; set; } = "";
    public int PlaceholderCount { get; set; }
    public List<string> Expressions { get; set; } = new();
    public List<string> FoldedConstants { get; set; } = new();
    public string Context { get; set; } = "";
}

public sealed class JsTemplateStats
{
    public int TemplateLiterals { get; set; }
    public int NestedTemplateExpressionsSkipped { get; set; }
    public int DynamicCandidates { get; set; }
    public int StaticFoldedCandidates { get; set; }
    public int PureStaticLiteralsSkipped { get; set; }
    public int RejectedNested { get; set; }
    public int RejectedHtml { get; set; }
    public int RejectedCodeLike { get; set; }
    public int RejectedTooShort { get; set; }
    public int RejectedNotProse { get; set; }
    public int RejectedDiagnostic { get; set; }
    public int FoldedExpressionCount { get; set; }
    /// <summary>嵌套反引号模板总数（含被过滤/被丢弃的内层模板；R113 的 TemplateLiterals 只统计顶层）。</summary>
    public int NestedTemplateLiterals { get; set; }
    /// <summary>表达式内嵌套反引号、且排除占位符后的 literal 本身仍构成可译句而被保留下来的外层模板数。</summary>
    public int NestedOuterRetained { get; set; }
    /// <summary>嵌套内层模板产出的 dynamic-template 候选数（按出现顺序、含内层本身还含嵌套的情况）。</summary>
    public int NestedInnerDynamicCandidates { get; set; }
    /// <summary>嵌套内层纯静态模板（顶层纯静态仍由旧静态提取负责）产出的 nested-static 候选数。</summary>
    public int NestedStaticCandidates { get; set; }
    /// <summary>玩家字段/文案收集器上下文中的顶层纯静态反引号短语（Kind=static-template，R118 新增）。</summary>
    public int StaticTemplateCandidates { get; set; }
}

public sealed class JsTemplateExtraction
{
    public List<JsTemplateCandidate> Candidates { get; } = new();
    public JsTemplateStats Stats { get; } = new();
}

/// <summary>
/// M1：Electron 动态模板提取原型（只读、无 JS 依赖/无执行）。
/// - 轻量词法跳过注释/字符串/正则；括号感知解析模板 ${...}（含嵌套 ${}、字符串、注释、嵌套模板）。
/// - 同文件简单常量（Q=Ethan）折叠为具体文本；全部折叠的只输出 static-folded，不重复产出 pattern。
/// - 纯动态模板用稳定标记 ⟦0⟧…⟦n⟧ 保留 expression 数量/顺序；不修改 ElectronAdapter 现有提取，
///   不影响旧的静态模板/普通字符串提取。
/// </summary>
public static class JsTemplateExtractor
{
    /// <summary>嵌套模板解析最大深度（顶层=0）；超过则放弃该顶层模板，避免恶意/病态 JS 造成栈溢出。</summary>
    public const int MaxNestedTemplateDepth = 32;

    private static readonly Regex SimpleIdentRx = new(@"^[A-Za-z_$][\w$]*$", RegexOptions.Compiled);
    private static readonly Regex QuotedMaskRx = new(@"'(?:\\[\s\S]|[^'\\\r\n])*'|""(?:\\[\s\S]|[^""\\\r\n])*""", RegexOptions.Compiled);
    private static readonly Regex CommentMaskRx = new(@"/\*[\s\S]*?\*/|//[^\r\n]*", RegexOptions.Compiled);
    private static readonly Regex WhitespaceRx = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex MarkerRx = new(@"⟦(\d+)⟧", RegexOptions.Compiled);
    private static readonly Regex WordRx = new(@"[A-Za-z]{2,}", RegexOptions.Compiled);
    private static readonly Regex HtmlTagRx = new(@"</?[A-Za-z][A-Za-z0-9-]*(?:\s[^<>]*)?/?>", RegexOptions.Compiled);
    private static readonly Regex CodeKeywordRx = new(@"#(?:include|define|if|ifdef|ifndef|endif|pragma)\b|\b(?:uniform|varying|attribute|precision|sampler2D|samplerCube|vec[234]|mat[234]|gl_FragColor|gl_Position)\b|\b(?:void\s+main|function\s*\(|return\s+|const\s+\w|let\s+\w|var\s+\w|document\.|window\.|console\.|querySelector|addEventListener)\b|=>|&&|\|\||===|!==", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex CssFnRx = new(@"(?:^|\s)(?:calc|var|rgba?|hsla?|url|linear-gradient|image-set|translate(?:3d|[XYZxyz])?|rotate|scale|steps)\s*\(|currentcolor|sans-serif|monospace|cursive|fantasy", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex CssUnitRx = new(@"⟦\d+⟧\s*(?:px|dppx|dpi|rem|em|vh|vw|vmin|vmax|deg|rad|ms|s)\b|\b\d+(?:\.\d+)?(?:px|dppx|dpi|rem|vh|vw|deg|ms)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex AssetRx = new(@"\.(?:png|jpe?g|webp|gif|svg|css|js|mjs|json|wav|mp3|ogg|glb|gltf|woff2?|ttf)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex CssDeclRx = new(@"(?:^|[;{])\s*(?:color|background|display|font-size|font-family|padding|margin|border|width|height|position|z-index|opacity|transform|content)\s*:", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex IdentifierShapeRx = new(@"^[A-Za-z_$][\w$-]*(?:[.:=][^\s]*)?$", RegexOptions.Compiled);
    private static readonly Regex StructuralRx = new(@"[\d·•/|:：—–−×%]|[.?!。！？]", RegexOptions.Compiled);
    private static readonly Regex RegexSourceRx = new(@"\\[sSdDwWbB]|\(\?:|\.\*|\.\+|\[\^", RegexOptions.Compiled);
    // R118 玩家文案字段上下文：仅在模板紧邻玩家可见字段/赋值时放行短句（不把整文件短串都当文案）。
    private static readonly Regex PlayerFieldContextRx = new(
        @"(?:(?:^|[{,(\[])\s*(?:title|text|note|label|objective|subtitle|hint|description|desc|caption|message|prompt|question|tip|journal|entry|summary|speaker)\s*:\s*(?:[A-Za-z_$][\w$]*\s*=>\s*)?$" +
        @"|\.(?:title|textContent|innerText|label|placeholder)\s*=\s*$)", RegexOptions.Compiled);
    // R119：玩家文案调用（对话气泡/toast/选项/旁白）附近窗口；短骨架只在调用窗口内、且不混用“嵌套模板+普通字符串”条件分支时放宽。
    private static readonly Regex PlayerCallContextRx = new(
        @"(?:_say|_toast|_ask|_announce|_bubble\w*|\.say|\.toast|\.announce)\s*\(", RegexOptions.Compiled);
    // 开发者菜单/调试函数（如 devSeason）里的 toast 不算玩家玩法文案。
    private static readonly Regex DevContextRx = new(@"\bdev[A-Z]\w*\s*\(", RegexOptions.Compiled);
    // 收集器 push 的放宽只用于自然语言短句；开发/解析诊断用词仍拒绝，避免把日志当玩家文案。
    private static readonly Regex NonPlayerPushTextRx = new(
        @"\b(?:malformed|invalid|ignored|unexpected|unrecognized|unsupported|deprecated|warning|error|failed|failure|corrupt(?:ed)?|missing|unknown|not\s+found|must\s+be|should\s+be|is\s+not|not\s+an?|dropped|skipped|renamed" +
        @"|used\s+twice|twice|expected|declared|newer\s+than|fetch|hex\s+digits?|leads\s+nowhere|walkable\s+ground|outside\s+the\s+map|is\s+outside|cannot\s+walk|upper\s+case|has\s+length|must\s+start\s+as|text\s+key|bar\s+line|whole\s+number|index\s+lists|already\s+stands|read\s+as|no\s+fetch|no\s+levels|does\s+not\s+match|takes\s+the\s+screen|line\s+longer\s+than|both\s+called|exits\s+find)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    // 诊断/开发日志上下文：模板由 throw Error/console.warn/_warn*/warn*/error*/收集器 push 调用产出，不作为玩家候选。
    private static readonly Regex DiagnosticContextRx = new(@"(?:throw\s+(?:new\s+)?Error\s*\(|new\s+Error\s*\(|console\.(?:warn|error|log|debug)\s*\(|_\w*warn\w*\s*\(|(?<![\w$])(?:warn|error)\s*\(|\.push\s*\([^`]{0,35})$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// 返回 js 中所有模板字面量（注释/字符串/正则里的反引号被跳过）：先外层、后按出现顺序递归列出表达式内的嵌套反引号模板。
    /// 每个模板的 Start/Length 都是相对于整份 js 的绝对偏移；嵌套深度由 NestingDepth 标明，超过 MaxNestedTemplateDepth 的模板不产出。
    /// </summary>
    public static List<JsTemplateLiteral> ScanTemplates(string js)
    {
        var list = new List<JsTemplateLiteral>();
        if (string.IsNullOrEmpty(js)) return list;
        int n = js.Length, i = 0;
        bool exprPos = true;
        while (i < n)
        {
            char c = js[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c == '/' && i + 1 < n && js[i + 1] == '/') { var nl = js.IndexOf('\n', i + 2); i = nl < 0 ? n : nl + 1; continue; }
            if (c == '/' && i + 1 < n && js[i + 1] == '*') { var e = js.IndexOf("*/", i + 2, StringComparison.Ordinal); i = e < 0 ? n : e + 2; continue; }
            if (c == '/' && exprPos) { i = SkipRegex(js, i); exprPos = false; continue; }
            if (c is '\'' or '"') { i = SkipQuoted(js, i, c); exprPos = false; continue; }
            if (c == '`')
            {
                var nested = new List<JsTemplateLiteral>();
                var tpl = ParseTemplate(js, i, 0, nested, out int end);
                if (tpl is not null)
                {
                    list.Add(tpl);
                    if (nested.Count > 0) list.AddRange(nested);
                    i = end; exprPos = false; continue;
                }
                // 未闭合模板：不产出候选，继续向后扫描以免卡死。
                i++;
                continue;
            }
            if ("([{,;:=!&|?+-*%<>^~".IndexOf(c) >= 0) { exprPos = true; i++; continue; }
            if (char.IsLetter(c) || c is '_' or '$')
            {
                int k = i;
                while (k < n && (char.IsLetterOrDigit(js[k]) || js[k] is '_' or '$')) k++;
                string word = js.Substring(i, k - i);
                exprPos = word is "return" or "typeof" or "case" or "delete" or "void" or "in" or "of" or "new" or "instanceof" or "else" or "do" or "yield" or "await" or "throw";
                i = k;
                continue;
            }
            if (char.IsDigit(c)) { while (i < n && (char.IsLetterOrDigit(js[i]) || js[i] is '_' or '.')) i++; exprPos = false; continue; }
            // 右括号/其它字符之后是除法位置，不是 regex 起始；误把 `/` 当 regex 会吞掉后面大量代码与模板。
            exprPos = false;
            i++;
        }
        return list;
    }

    public static JsTemplateExtraction Extract(string js, string file = "")
    {
        var result = new JsTemplateExtraction();
        if (string.IsNullOrEmpty(js)) return result;
        var templates = ScanTemplates(js);
        result.Stats.TemplateLiterals = templates.Count;
        var consts = CollectSimpleConstants(js, templates);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        // R118：static-template 延后合并，保证旧 static-folded / nested-static 文本优先且不重复。
        var staticTemplates = new List<(JsTemplateCandidate Cand, string Text)>();
        var legacyPureTexts = new HashSet<string>(StringComparer.Ordinal);

        foreach (var tpl in templates)
        {
            var stats = result.Stats;
            bool hasNested = tpl.HasNestedTemplateInExpression;
            if (tpl.NestingDepth > 0) stats.NestedTemplateLiterals++;
            bool topLevelPureStatic = tpl.Expressions.Count == 0 && tpl.NestingDepth == 0;
            var contextBefore = ContextBefore(js, tpl.Start, 105);
            bool playerField = PlayerFieldContextRx.IsMatch(contextBefore);
            bool insidePush = IsInsidePushArgument(contextBefore);
            if (topLevelPureStatic && !insidePush)
            {
                // 顶层纯静态默认仍由既有静态提取负责；只有玩家文案收集器 push 里的小写玩家短语走 R118 static-template。
                stats.PureStaticLiteralsSkipped++;
                continue;
            }

            var sb = new StringBuilder();
            var expressions = new List<string>();
            var folded = new List<string>();
            bool anyHole = false;
            for (int k = 0; k < tpl.Expressions.Count; k++)
            {
                sb.Append(tpl.LiteralChunks[k]);
                string expr = tpl.Expressions[k];
                if (SimpleIdentRx.IsMatch(expr) && consts.TryGetValue(expr, out var cv))
                {
                    sb.Append(cv);
                    folded.Add(expr + "=" + cv);
                    stats.FoldedExpressionCount++;
                }
                else
                {
                    sb.Append('⟦').Append(expressions.Count).Append('⟧');
                    expressions.Add(expr);
                    anyHole = true;
                }
            }
            sb.Append(tpl.LiteralChunks[tpl.LiteralChunks.Count - 1]);

            var rawTemplate = js.Substring(tpl.Start, tpl.Length);
            var normalized = NormalizeWhitespace(sb.ToString());
            if (normalized.Length == 0) continue;
            if (normalized.Contains('⟦') && Regex.IsMatch(normalized, @"⟦(?!\d+⟧)")) continue;
            // 原文字符串自身含 marker（几乎不可能）：拒绝避免占位符歧义。
            if (tpl.LiteralChunks.Any(c => c.Contains('⟦') || c.Contains('⟧'))) { stats.RejectedCodeLike++; continue; }
            bool pushDiagText = insidePush && NonPlayerPushTextRx.IsMatch(normalized);
            bool pushPlayer = insidePush && !pushDiagText;
            // R119：对话/toast/选项调用附近的短骨架解除 ≥2 词限制；若表达式把嵌套反引号模板与普通字符串分支混在同一个三元里
            // （如 `name ? \`dear ${name}\` : "friend"`），捕获值会是未翻译的普通字符串，继续按旧规则跳过（自测5保持）。
            var callContextBefore = ContextBefore(js, tpl.Start, 320);
            bool playerCall = tpl.NestingDepth == 0
                && IsInsidePlayerCallArgument(callContextBefore)
                && !DevContextRx.IsMatch(callContextBefore)
                && !HasQuotedBranchWithNestedTemplate(tpl.Expressions);
            bool playerShort = (playerField || playerCall) && tpl.NestingDepth == 0;
            if (topLevelPureStatic && (!pushPlayer || !StartsLowercasePhrase(normalized)))
            {
                // 纯静态只补旧静态提取覆盖不到的小写玩家短语（pi 物品说明等）；大写句/标题仍交旧静态提取，避免重复。
                stats.PureStaticLiteralsSkipped++;
                continue;
            }
            // R118：外层表达式里含嵌套反引号模板时，排除占位符后的 literal 骨架需 >=2 个自然词；
            // 仅在玩家字段上下文（title:/text:/note:/... 或 x=>）才允许短骨架保留（如技能标题 `${r.name} — Lv ${i}${i>=qc?` MAX`:``}`），
            // 旧的 `_say(Hello ${cond?`dear`:...}!)` 短骨架行为保持不变（自测5仍排除）。
            // 纯占位外层（literal 骨架 0 个自然词，如 `_say(`${cond?\`Yes\`:\`No\`}`)`）仍按旧规则跳过并计入 RejectedNested，
            // 其内层模板已独立提取（R115 测试 10/12 统计口径保持）；只有至少 1 个 literal 词的短骨架才借玩家上下文保留。
            if (hasNested && CountTemplateWords(tpl) < 2 && !(playerShort && CountTemplateWords(tpl) >= 1))
            {
                stats.RejectedNested++;
                stats.NestedTemplateExpressionsSkipped++;
                continue;
            }
            if (hasNested)
            {
                // 嵌套外层额外护栏：不把含条件分支的 CSS 类名拼接、正则源串、i18n 键路径或 _warn 诊断句当可译句
                // （只作用于本次新放行的嵌套外层，旧顶层模板的判定保持不变）。
                bool cssClassLike = tpl.LiteralChunks.Any(c => c.Contains("__") || c.Contains("--"));
                bool noNaturalSpace = !tpl.LiteralChunks.Any(c => c.Any(char.IsWhiteSpace));
                bool regexLike = RegexSourceRx.IsMatch(rawTemplate);
                bool warnContext = Regex.IsMatch(contextBefore, @"(?<![\w$])_warn\w*\s*\(");
                if (regexLike || cssClassLike || noNaturalSpace || warnContext) { stats.RejectedCodeLike++; continue; }
            }
            if (DiagnosticContextRx.IsMatch(contextBefore) && !pushPlayer) { stats.RejectedDiagnostic++; continue; }

            string? reject = null;
            if (normalized.Length < 3) reject = "short";
            else if (HtmlTagRx.IsMatch(rawTemplate.Replace("\\<", "<"))) reject = "html";
            else reject = LooksCodeLike(normalized, rawTemplate, expressions, playerField || playerCall);
            if (reject is not null)
            {
                if (reject == "short") stats.RejectedTooShort++;
                else if (reject == "html") stats.RejectedHtml++;
                else stats.RejectedCodeLike++;
                continue;
            }

            var plain = MarkerRx.Replace(normalized, " ");
            var words = WordRx.Matches(plain);
            int letterCount = 0;
            int maxWordLen = 0;
            foreach (Match w in words) { letterCount += w.Length; if (w.Length > maxWordLen) maxWordLen = w.Length; }
            bool letterEnough = words.Count > 0 && (letterCount >= 4 || (playerShort && expressions.Count > 0 && letterCount >= 2));
            if (!letterEnough) { stats.RejectedNotProse++; continue; }
            bool prose = words.Count >= 2
                || (maxWordLen >= 3 && StructuralRx.IsMatch(plain));
            // R118 玩家字段上下文：允许一个短词+占位符/结构标点的目标句（如 `⟦0⟧ — Lv ⟦1⟧⟦2⟧`、`Now: ⟦0⟧`）。
            if (!prose && playerShort && expressions.Count > 0)
                prose = words.Count >= 1 && letterCount >= 2
                    && (StructuralRx.IsMatch(plain) || normalized.Contains('—') || normalized.Contains('–'));
            if (!prose) { stats.RejectedNotProse++; continue; }

            // 占位符数量上限：∞/重复表达式不在此处处理，但单个模板最多 8 个洞，避免 regex 组合爆炸。
            if (expressions.Count > 8) { stats.RejectedCodeLike++; continue; }
            string kind = anyHole ? "dynamic-template"
                : tpl.Expressions.Count == 0
                    ? (tpl.NestingDepth > 0 ? "nested-static" : "static-template")
                    : "static-folded";
            var candidate = new JsTemplateCandidate
            {
                File = file,
                Start = tpl.Start,
                Length = tpl.Length,
                Kind = kind,
                Template = normalized,
                RawTemplate = rawTemplate,
                PlaceholderCount = expressions.Count,
                Expressions = expressions,
                FoldedConstants = folded,
                Context = BuildContext(js, tpl.Start, tpl.Length)
            };
            string seenKey = anyHole ? "D|" + normalized
                : kind == "nested-static" ? "N|" + normalized
                : kind == "static-template" ? "T|" + normalized
                : "S|" + normalized;
            if (!seen.Add(seenKey)) continue;
            if (kind == "static-template")
            {
                // 延后到循环结束：若同文本已是旧 nested-static/static-folded，则不重复产出。
                staticTemplates.Add((candidate, normalized));
                continue;
            }
            result.Candidates.Add(candidate);
            if (anyHole)
            {
                stats.DynamicCandidates++;
                if (hasNested) stats.NestedOuterRetained++;
                if (tpl.NestingDepth > 0) stats.NestedInnerDynamicCandidates++;
            }
            else if (kind == "nested-static") { stats.NestedStaticCandidates++; legacyPureTexts.Add(normalized); }
            else { stats.StaticFoldedCandidates++; legacyPureTexts.Add(normalized); }
        }
        foreach (var (cand, text) in staticTemplates)
        {
            if (legacyPureTexts.Contains(text)) continue;
            result.Candidates.Add(cand);
            result.Stats.StaticTemplateCandidates++;
        }
        return result;
    }

    /// <summary>contextBefore 末尾是否仍位于最近一次 `.push(` 的实参中（未被该调用的 ) 闭合）。</summary>
    private static bool IsInsidePushArgument(string contextBefore)
    {
        int p = contextBefore.LastIndexOf(".push(", StringComparison.Ordinal);
        if (p < 0) return false;
        int balance = 0;
        for (int i = p + 6; i < contextBefore.Length; i++)
        {
            char c = contextBefore[i];
            if (c is '(' or '[' or '{') balance++;
            else if (c is ')' or ']' or '}')
            {
                if (balance == 0) return false;
                balance--;
            }
        }
        return true;
    }

    private static bool StartsLowercasePhrase(string s)
    {
        int i = 0;
        while (i < s.Length && (char.IsWhiteSpace(s[i]) || "\"'‘’“”([{—–-*·…".IndexOf(s[i]) >= 0)) i++;
        return i < s.Length && char.IsLower(s[i]);
    }

    /// <summary>contextBefore 末尾是否仍在最近一次玩家文案调用（_say/_toast/_ask/.say 等）的实参中（括号尚未闭合）。</summary>
    private static bool IsInsidePlayerCallArgument(string contextBefore)
    {
        int searchEnd = contextBefore.Length;
        while (searchEnd > 0)
        {
            Match? last = null;
            foreach (Match m in PlayerCallContextRx.Matches(contextBefore.Substring(0, searchEnd))) last = m;
            if (last is null) return false;
            int open = last.Index + last.Length - 1; // 指向 '('
            int balance = 1;
            for (int i = open + 1; i < contextBefore.Length; i++)
            {
                char c = contextBefore[i];
                if (c == '(') balance++;
                else if (c == ')')
                {
                    balance--;
                    if (balance == 0) break;
                }
            }
            // 最近一次玩家调用在模板开始前仍未闭合 → 模板位于其参数内；否则它在调用外（即使窗口内更早处出现过 _toast/_say）。
            return balance > 0;
        }
        return false;
    }

    /// <summary>表达式含反引号模板，且在模板之外仍有 ' 或 " 普通字符串分支（避免只保留半英文占位外层）。</summary>
    private static bool HasQuotedBranchWithNestedTemplate(List<string> expressions)
    {
        foreach (var expr in expressions)
        {
            if (!expr.Contains('`')) continue;
            var stripped = Regex.Replace(expr, @"`(?:\\.|[^`\\])*`", "``");
            if (stripped.Contains('"') || stripped.Contains('\'')) return true;
        }
        return false;
    }

    private static int CountTemplateWords(JsTemplateLiteral tpl)
    {
        int count = 0;
        foreach (var chunk in tpl.LiteralChunks) count += WordRx.Matches(chunk).Count;
        return count;
    }

    private static string? LooksCodeLike(string template, string rawTemplate, List<string> expressions, bool relaxedLabel = false)
    {
        var plain = MarkerRx.Replace(template, " ");
        var plainTrim = plain.Trim();
        if (CodeKeywordRx.IsMatch(plain)) return "code";
        if (CssFnRx.IsMatch(plain) || CssDeclRx.IsMatch(plain)) return "css";
        if (CssUnitRx.IsMatch(template)) return "css-unit";
        if (AssetRx.IsMatch(plain) || plain.Contains("://", StringComparison.Ordinal)) return "path";
        if (plain.Contains('<') || plain.Contains('>')) return "tag";
        if (plain.IndexOfAny(new[] { '{', '}', '[', ']', '=', ';', '\\' }) >= 0) return "symbols";
        if (plain.Contains("=>") || plain.Contains("&&") || plain.Contains("||")) return "operator";
        if (plain.Contains("--") || plain.Contains('|') && !plain.Contains(' ')) return "css-class";
        if (plain.TrimStart().StartsWith('.') || plain.TrimStart().StartsWith('#') || plain.TrimStart().StartsWith('/')) return "path";
        // 路径/标识符/属性键形态：无自然空白且带连字符/冒号/等号；或整体只有 identifier 形态。
        bool hasSpace = plainTrim.Any(char.IsWhiteSpace);
        // R118：玩家字段里的 `Now: ⟦0⟧` 等“标签: + 占位符”句，去标记后只剩 `Now:`（无空白）；仅在字段上下文按 trailing label 放行。
        bool relaxedTrailingLabel = relaxedLabel && plainTrim.EndsWith(':') && MarkerRx.IsMatch(template);
        if (!hasSpace && !relaxedTrailingLabel && (plainTrim.Contains('-') || plainTrim.Contains(':') || plainTrim.Contains('_') || plainTrim.Contains('/') || plainTrim.Contains('.') || IdentifierShapeRx.IsMatch(plainTrim))) return "identifier";
        if (!hasSpace && plainTrim.Any(ch => "×·|—–−%".Contains(ch)) && WordRx.Matches(plainTrim).Count < 2) return "identifier";
        // 只含少量代码式标点的 minified 片段：至少要有自然词间空格，否则多半是表达式/属性拼接。
        // R119：玩家调用里的单词+标点+占位符短句（如 `upgraded! ⟦1⟧`）去标记后只剩一个 token，按玩家上下文放行。
        bool relaxedSingleWord = relaxedLabel && MarkerRx.IsMatch(template) && plainTrim.Any(char.IsLetter);
        if (!hasSpace && !relaxedTrailingLabel && !relaxedSingleWord) return "nospace";
        // 明确的数据路径/变量命名值（例如 "low", "rain", "en-US"）且无任何句子籽。
        if (!relaxedLabel && plain.Trim().EndsWith(':')) return "labelkey";
        return null;
    }

    private static string NormalizeWhitespace(string s) => WhitespaceRx.Replace(s, " ").Trim();

    private static string BuildContext(string js, int start, int length)
    {
        int from = Math.Max(0, start - 90);
        int to = Math.Min(js.Length, start + length + 60);
        var ctx = WhitespaceRx.Replace(js.Substring(from, to - from), " ");
        if (ctx.Length > 220) ctx = ctx.Substring(0, 220);
        return ctx;
    }

    private static string ContextBefore(string js, int start, int maxLen)
    {
        int from = Math.Max(0, start - maxLen);
        return WhitespaceRx.Replace(js.Substring(from, start - from), " ").Trim();
    }

    private static Dictionary<string, string> CollectSimpleConstants(string js, List<JsTemplateLiteral> templates)
    {
        var consts = new Dictionary<string, string>(StringComparer.Ordinal);
        var chars = js.ToCharArray();
        // 遮住模板字面量（按长度原位替换为空格；保留索引）。
        foreach (var t in templates)
        {
            for (int i = t.Start; i < t.Start + t.Length && i < chars.Length; i++) chars[i] = ' ';
        }
        var masked = new string(chars);
        masked = QuotedMaskRx.Replace(masked, m => new string(' ', m.Length));
        masked = CommentMaskRx.Replace(masked, m => new string(' ', m.Length));
        var rx = new Regex(@"(?:^|[;,{(\s])([A-Za-z_$][\w$]*)\s*=", RegexOptions.Compiled);
        // 安全门槛：只有整个文件恰好赋值一次（排除 == / => 比较/箭头）的简单字面量名才可折叠。
        // 压缩 bundle 里 t/e/n 等局部变量会跨作用域反复赋值；盲用首个赋值会把 ${t} 折成无关颜色/数值。
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (Match am in Regex.Matches(masked, @"(?<![\w$])([A-Za-z_$][\w$]*)\s*=(?!=|>)"))
        {
            var name = am.Groups[1].Value;
            counts[name] = counts.TryGetValue(name, out var c) ? c + 1 : 1;
        }
        foreach (Match m in rx.Matches(masked))
        {
            string name = m.Groups[1].Value;
            if (consts.ContainsKey(name)) continue;
            int q = m.Index + m.Length;
            while (q < js.Length && char.IsWhiteSpace(js[q])) q++;
            if (q >= js.Length || js[q] is not ('\'' or '"' or '`')) continue;
            if (!counts.TryGetValue(name, out var assignCount) || assignCount != 1) continue;
            char quote = js[q];
            int j = q + 1;
            var sb = new StringBuilder();
            bool ok = false;
            while (j < js.Length)
            {
                char ch = js[j];
                if (ch == '\\' && j + 1 < js.Length) { sb.Append(ch).Append(js[j + 1]); j += 2; continue; }
                if (ch == quote) { ok = true; j++; break; }
                if (ch is '\r' or '\n') break;
                sb.Append(ch); j++;
            }
            if (!ok) continue;
            var v = sb.ToString();
            if (v.Length is < 1 or > 80 || v.Contains('$') || v.Contains('\\') || v.Contains('\n') || v.Contains('\r')) continue;
            if (quote == '`' && (v.Contains("${") || v.Contains('`'))) continue;
            consts[name] = v;
        }
        return consts;
    }

    private static int SkipQuoted(string s, int i, char quote)
    {
        int n = s.Length; i++;
        while (i < n)
        {
            char c = s[i];
            if (c == '\\' && i + 1 < n) { i += 2; continue; }
            if (c == quote) return i + 1;
            if (c == '\n') return i;
            i++;
        }
        return n;
    }

    private static int SkipRegex(string s, int i)
    {
        int n = s.Length; i++;
        bool inClass = false;
        while (i < n)
        {
            char c = s[i];
            if (c == '\\' && i + 1 < n) { i += 2; continue; }
            if (c == '\n' || c == '\r') return i;
            if (c == '[') inClass = true;
            else if (c == ']') inClass = false;
            else if (c == '/' && !inClass)
            {
                i++;
                while (i < n && char.IsLetter(s[i])) i++;
                return i;
            }
            i++;
        }
        return n;
    }

    private static JsTemplateLiteral? ParseTemplate(string js, int start, int depth, List<JsTemplateLiteral> nestedOut, out int end)
    {
        end = start;
        int n = js.Length, i = start + 1;
        var tpl = new JsTemplateLiteral { Start = start, NestingDepth = depth };
        var sb = new StringBuilder();
        while (i < n)
        {
            char c = js[i];
            if (c == '\\' && i + 1 < n)
            {
                i = DecodeEscape(js, i, sb);
                continue;
            }
            if (c == '`')
            {
                tpl.LiteralChunks.Add(sb.ToString());
                i++;
                end = i;
                tpl.Length = end - start;
                tpl.RawBody = js.Substring(start + 1, Math.Max(0, tpl.Length - 2));
                return tpl;
            }
            if (c == '$' && i + 1 < n && js[i + 1] == '{')
            {
                tpl.LiteralChunks.Add(sb.ToString());
                sb.Clear();
                int exprStart = i + 2;
                int after = ParseExpression(js, exprStart, depth, nestedOut, out bool nested, out int closeBrace);
                if (after < 0) return null;
                tpl.Expressions.Add(js.Substring(exprStart, closeBrace - exprStart).Trim());
                if (nested) tpl.HasNestedTemplateInExpression = true;
                i = after;
                continue;
            }
            sb.Append(c);
            i++;
        }
        return null;
    }

    /// <summary>从表达式起始（${ 之后）解析到匹配的 }；返回 } 后位置，closeBrace 为 } 的索引。</summary>
    private static int ParseExpression(string js, int start, int depth, List<JsTemplateLiteral> nestedOut, out bool hasNestedTemplate, out int closeBrace)
    {
        hasNestedTemplate = false;
        closeBrace = -1;
        int n = js.Length, i = start, braceDepth = 1;
        char prevSig = '\0';
        while (i < n)
        {
            char c = js[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c == '/' && i + 1 < n && js[i + 1] == '/')
            {
                var nl = js.IndexOf('\n', i + 2);
                i = nl < 0 ? n : nl + 1;
                continue;
            }
            if (c == '/' && i + 1 < n && js[i + 1] == '*')
            {
                var e = js.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = e < 0 ? n : e + 2;
                continue;
            }
            if (c is '\'' or '"')
            {
                i = SkipQuoted(js, i, c);
                prevSig = c;
                continue;
            }
            if (c == '`')
            {
                hasNestedTemplate = true;
                if (depth >= MaxNestedTemplateDepth) return -1; // 深度上限：放弃外层，由顶层扫描继续前进，递归深度固定有界。
                var nestedChildren = new List<JsTemplateLiteral>();
                var nested = ParseTemplate(js, i, depth + 1, nestedChildren, out int nestedEnd);
                if (nested is null) return -1;
                nestedOut.Add(nested);
                if (nestedChildren.Count > 0) nestedOut.AddRange(nestedChildren);
                i = nestedEnd;
                prevSig = '`';
                continue;
            }
            if (c == '/' && (prevSig == '\0' || "([{,;:=!&|?+-*%<>^~".IndexOf(prevSig) >= 0))
            {
                i = SkipRegex(js, i);
                prevSig = '/';
                continue;
            }
            if (c == '{') { braceDepth++; prevSig = c; i++; continue; }
            if (c == '}')
            {
                braceDepth--;
                if (braceDepth == 0) { closeBrace = i; return i + 1; }
                prevSig = c; i++; continue;
            }
            prevSig = c;
            i++;
        }
        return -1;
    }

    private static int DecodeEscape(string s, int i, StringBuilder sb)
    {
        if (i + 1 >= s.Length) { sb.Append('\\'); return i + 1; }
        char e = s[i + 1];
        switch (e)
        {
            case 'n': sb.Append('\n'); return i + 2;
            case 'r': sb.Append('\r'); return i + 2;
            case 't': sb.Append('\t'); return i + 2;
            case 'b': sb.Append('\b'); return i + 2;
            case 'f': sb.Append('\f'); return i + 2;
            case 'v': sb.Append('\v'); return i + 2;
            case '0': sb.Append('\0'); return i + 2;
            case '\n': return i + 2;
            case '\r': return (i + 2 < s.Length && s[i + 2] == '\n') ? i + 3 : i + 2;
            case 'x':
                if (i + 3 < s.Length && IsHex(s[i + 2]) && IsHex(s[i + 3]))
                {
                    sb.Append((char)Convert.ToInt32(s.Substring(i + 2, 2), 16));
                    return i + 4;
                }
                break;
            case 'u':
                if (i + 2 < s.Length && s[i + 2] == '{')
                {
                    int close = s.IndexOf('}', i + 3);
                    if (close > i + 3 && close - (i + 3) <= 6)
                    {
                        var hex = s.Substring(i + 3, close - (i + 3));
                        if (hex.All(IsHex) && int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out int cp) && cp <= 0x10FFFF)
                        {
                            sb.Append(char.ConvertFromUtf32(Math.Max(0, cp)));
                            return close + 1;
                        }
                    }
                }
                else if (i + 5 < s.Length)
                {
                    var hex = s.Substring(i + 2, 4);
                    if (hex.All(IsHex))
                    {
                        sb.Append((char)Convert.ToInt32(hex, 16));
                        return i + 6;
                    }
                }
                break;
        }
        sb.Append(e);
        return i + 2;
    }

    private static bool IsHex(char c) => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
}
