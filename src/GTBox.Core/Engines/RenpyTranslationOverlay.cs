using System.IO;
using System.Text;
using GTBox.Core.Models;

namespace GTBox.Core.Engines;

/// <summary>Ren'Py 覆盖层计划：生成内容与统计（不写盘即可预览）。</summary>
public sealed class RenpyOverlayPlan
{
    public string Content { get; init; } = "";
    public int SayEntries { get; init; }
    public int StringEntries { get; init; }
    public int RuntimeEntries { get; init; }
    public int SkippedExisting { get; init; }
    public int SkippedInvalid { get; init; }
    public int SkippedSame { get; init; }
    public int TotalEntries => SayEntries + StringEntries + RuntimeEntries;
    public bool NeedsWrite => Content.Length > 0;
}

/// <summary>
/// Ren'Py 发布版（只有 <c>.rpyc</c>）和松散/归档脚本的"回写"：不改游戏原有脚本或归档，
/// 只往 <c>game\gtbox_translations.rpy</c> 写 GTBox 自己的覆盖层：
/// <list type="bullet">
/// <item><c>init 999 python:</c> 安装 <c>config.say_menu_text_filter</c> 查表（对白/菜单选项）——
/// Ren'Py 8.3.4/8.4.1 的 <c>renpy/ast.py</c> 在 Say.execute 与 Menu.execute 都会调用它，
/// 因此归档 <c>.rpa</c> 里的对白也能生效，无需改归档或重新编译。</item>
/// <item><c>translate &lt;lang&gt; strings:</c> 官方字符串翻译（界面 <c>_()/__()</c>）。生成前
/// 扫描游戏已有 <c>tl\&lt;lang&gt;</c>（含 .rpym 和编译产物），跳过其已注册的 old，避免 Ren'Py
/// 抛 <c>A translation for "..." already exists</c>。</item>
/// </list>
/// 卸载 = 删掉这个文件（连同它编译出的 .rpyc）。
/// </summary>
public static class RenpyTranslationOverlay
{
    public const string FileName = "gtbox_translations.rpy";
    public const string CjkFontName = "gtbox_cjk_font.ttf";
    /// <summary>可选的 ExtB 备用字体（同目录复制自本机 SimSun-ExtB；不存在时不启用，不随仓库/安装包分发）。</summary>
    public const string ExtbFontName = "gtbox_extb_font.ttf";
    /// <summary>可选彩色 emoji 备用字体（本机 Segoe UI Emoji；仅运行时复制到游戏目录，不随仓库/安装包分发）。</summary>
    public const string EmojiFontName = "gtbox_emoji_font.ttf";
    /// <summary>可选符号备用字体（本机 Segoe UI Symbol；仅运行时复制，不随仓库/安装包分发）。</summary>
    public const string SymbolFontName = "gtbox_symbol_font.ttf";
    /// <summary>可选：指定本机中文字体（绝对路径，或 Windows 字体目录内的文件名）；仅运行时复制到游戏目录。</summary>
    public const string CjkFontEnvVar = "GTBOX_CJK_FONT";
    public const string Header = "# GTBox 译文覆盖层（自动生成，删除本文件即可卸载；不要手改）";

    // Ren'Py 8 已实测 FontGroup 可加载 Noto OTF（BrokenSky 8.4.1：覆盖层实际中文渲染）；对 Ren'Py 8 优先覆盖更广的
    // Noto/Source Han（本机存在时），Ren'Py 7/未知版本仍保守优先 SimHei。GTBOX_CJK_FONT 始终最高优先。
    private static readonly string[] WideCjkFontCandidates =
    {
        "NotoSansCJK-Regular.otf", "SourceHanSansCN-Regular.otf"
    };
    private static readonly string[] DefaultCjkFontCandidates =
    {
        "simhei.ttf", "Deng.ttf", "msyh.ttc", "simsun.ttc", "simfang.ttf"
    };

    /// <summary>字体选择结果：供写入回执/覆盖层注释记录实际选中的字体，失败不算致命错误。</summary>
    internal sealed class CjkFontSelection
    {
        public bool Ok { get; init; }
        public string DisplayName { get; init; } = "";
        public bool FromOverride { get; init; }
        public bool Reused { get; init; }
        public string Note { get; init; } = "";

        public string Describe()
        {
            if (!Ok) return "未找到可用中文字体" + (Note.Length > 0 ? "（" + Note + "）" : "");
            var how = FromOverride ? "由 " + CjkFontEnvVar + " 指定" : Reused ? "复用游戏目录已有文件" : "本机系统字体候选";
            return DisplayName + "（" + how + "）" + (Note.Length > 0 ? "；" + Note : "");
        }
    }

    /// <summary>
    /// 从本机 Windows 字体目录复制一份中文字体到隔离游戏的 game 目录（仅本地使用、不随安装包分发），
    /// 供覆盖层的 FontGroup 做 CJK 字形回退。GTBOX_CJK_FONT 可指定绝对路径或字体目录内文件名，
    /// 不存在/不可用时记录原因并回退系统候选，不抛异常。找不到则跳过，中文仍会被 filter 替换但可能显示为方框。
    /// </summary>
    internal static CjkFontSelection EnsureCjkFont(string gameDir)
    {
        var dst = Path.Combine(gameDir, CjkFontName);
        var fontsDir = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        if (string.IsNullOrWhiteSpace(fontsDir) || !Directory.Exists(fontsDir))
            fontsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts");
        var notes = new List<string>();
        string? requested = null;
        try { requested = Environment.GetEnvironmentVariable(CjkFontEnvVar)?.Trim().Trim('"'); }
        catch { }
        if (!string.IsNullOrWhiteSpace(requested))
        {
            var src = "";
            try { src = Path.IsPathRooted(requested) ? requested : Path.Combine(fontsDir, requested); }
            catch { }
            if (src.Length > 0 && IsUsableCjkFont(src))
            {
                if (TryCopyCjkFont(src, dst, out var err))
                    return new CjkFontSelection { Ok = true, DisplayName = Path.GetFileName(src), FromOverride = true };
                notes.Add($"复制 {CjkFontEnvVar} 指定字体失败：{err}");
            }
            else notes.Add($"{CjkFontEnvVar} 指定的字体不存在或不可用：{requested}");
        }
        // 环境变量无效时也优先复用游戏目录已有字体（避免一次路径写错把可用回退字体覆盖掉）。
        if (IsUsableCjkFont(dst))
            return new CjkFontSelection { Ok = true, DisplayName = CjkFontName, Reused = true, Note = string.Join("；", notes) };
        var candidates = new List<string>();
        var preferWide = ShouldPreferWideCjkFont(gameDir);
        if (preferWide) candidates.AddRange(WideCjkFontCandidates);
        candidates.AddRange(DefaultCjkFontCandidates);
        if (!preferWide) candidates.AddRange(WideCjkFontCandidates);
        foreach (var name in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var src = Path.Combine(fontsDir, name);
            if (!IsUsableCjkFont(src)) continue;
            if (TryCopyCjkFont(src, dst, out var err))
                return new CjkFontSelection { Ok = true, DisplayName = name, Note = string.Join("；", notes) };
            notes.Add($"复制 {name} 失败：{err}");
        }
        notes.Add("未找到可用中文系统字体（可用 " + CjkFontEnvVar + " 指定 .ttf/.otf/.ttc 绝对路径或字体目录内文件名）");
        return new CjkFontSelection { Ok = false, Note = string.Join("；", notes) };
    }

    /// <summary>
    /// 仅当游戏自带 renpy/vc_version.py 且主版本≥8 时，默认优先更广的 Noto/Source Han OTF；
    /// Ren'Py7/无法识别版本仍用 SimHei，避免把未在本机验证过的字体当默认。
    /// </summary>
    internal static bool ShouldPreferWideCjkFont(string gameDir)
    {
        try
        {
            var root = Directory.GetParent(gameDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))?.FullName;
            if (string.IsNullOrWhiteSpace(root)) return false;
            var versionFile = Path.Combine(root, "renpy", "vc_version.py");
            if (!File.Exists(versionFile)) return false;
            var text = File.ReadAllText(versionFile);
            var m = System.Text.RegularExpressions.Regex.Match(text, @"version\s*=\s*['""]([0-9]+)\.");
            return m.Success && int.TryParse(m.Groups[1].Value, out var major) && major >= 8;
        }
        catch { return false; }
    }

    private static bool IsUsableCjkFont(string? path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            var ext = Path.GetExtension(path);
            if (!ext.Equals(".ttf", StringComparison.OrdinalIgnoreCase) &&
                !ext.Equals(".otf", StringComparison.OrdinalIgnoreCase) &&
                !ext.Equals(".ttc", StringComparison.OrdinalIgnoreCase) &&
                !ext.Equals(".otc", StringComparison.OrdinalIgnoreCase)) return false;
            var fi = new FileInfo(path);
            return fi.Exists && fi.Length > 100000;
        }
        catch { return false; }
    }

    private static bool TryCopyCjkFont(string src, string dst, out string error)
    {
        error = "";
        var tmp = dst + ".tmp";
        try
        {
            File.Copy(src, tmp, true);
            File.Move(tmp, dst, true);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            return false;
        }
    }

    /// <summary>可选：复制本机 SimSun-ExtB 为 game/gtbox_extb_font.ttf，供 FontGroup 只对 ExtB 区段使用；失败/缺字体时返回空串，不影响现有中文字体回退。</summary>
    internal static string EnsureExtbFont(string gameDir)
    {
        try
        {
            var dst = Path.Combine(gameDir, ExtbFontName);
            if (File.Exists(dst) && new FileInfo(dst).Length > 100000) return ExtbFontName;
            var fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            foreach (var name in new[] { "simsunb.ttf", "mingliub.ttc" })
            {
                var src = Path.Combine(fonts, name);
                if (!IsUsableCjkFont(src)) continue;
                if (TryCopyCjkFont(src, dst, out _)) return ExtbFontName;
            }
        }
        catch { }
        return "";
    }

    /// <summary>可选：复制本机Segoe UI Emoji/Symbol为gtbox_emoji_font.ttf/gtbox_symbol_font.ttf，供FontGroup仅对emoji/符号区段使用；失败/缺字体返回各自空串，不影响原CJK/ExtB回退。</summary>
    internal static (string emoji, string symbol) EnsureEmojiFonts(string gameDir)
    {
        static string CopyOne(string gameDir, string dstName, string[] systemCandidates)
        {
            try
            {
                var dst = Path.Combine(gameDir, dstName);
                if (File.Exists(dst) && new FileInfo(dst).Length > 100000) return dstName;
                var fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
                foreach (var name in systemCandidates)
                {
                    var src = Path.Combine(fonts, name);
                    if (!IsUsableCjkFont(src)) continue;
                    if (TryCopyCjkFont(src, dst, out _)) return dstName;
                }
            }
            catch { }
            return "";
        }
        return (CopyOne(gameDir, EmojiFontName, new[] { "seguiemj.ttf" }), CopyOne(gameDir, SymbolFontName, new[] { "seguisym.ttf" }));
    }

    public static string? GameDir(GameEntry game)
    {
        foreach (var root in new[] { game.RootDir, Path.GetDirectoryName(game.ExePath) ?? "" })
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            var dir = Path.Combine(root, "game");
            if (Directory.Exists(dir)) return dir;
        }
        return null;
    }

    public static string? OverlayPath(GameEntry game)
    {
        var dir = GameDir(game);
        return dir is null ? null : Path.Combine(dir, FileName);
    }

    public static bool IsInstalled(GameEntry game)
    {
        var p = OverlayPath(game);
        return p is not null && File.Exists(p);
    }

    // ───────────────────────── 兼容旧 API：纯字符串翻译（translate <lang> strings） ─────────────────────────

    /// <summary>
    /// 生成覆盖层内容。<paramref name="pairs"/> 里的原文会去重（同一句只出一条），
    /// 原文 == 译文的跳过。
    /// </summary>
    public static string Build(IEnumerable<(string Original, string Translated)> pairs, int maxEntries = 200000)
        => Build(pairs, null, maxEntries);

    /// <summary>
    /// 生成覆盖层。<paramref name="language"/> 为空或 "None" 时写 <c>translate None strings</c>
    /// （= 默认语言）；给具体语言名时写 <c>translate &lt;language&gt; strings</c>，
    /// 并加一段 <c>init -999 python: config.language = ...</c> 把游戏切到该语言
    /// （自建语言块不切语言的话，Ren'Py 不会用它）。
    /// </summary>
    public static string Build(IEnumerable<(string Original, string Translated)> pairs,
        string? language, int maxEntries = 200000)
    {
        var lang = NormalizeLanguage(language);
        var sb = new StringBuilder();
        sb.Append(Header).Append('\n');
        AppendLanguageSwitch(sb, lang);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var body = new StringBuilder();
        int n = 0;
        foreach (var (original, translated) in pairs)
        {
            if (string.IsNullOrEmpty(original) || string.IsNullOrEmpty(translated)) continue;
            if (string.Equals(original, translated, StringComparison.Ordinal)) continue;
            if (!seen.Add(original)) continue;
            AppendStringEntry(body, original, translated);
            if (++n >= maxEntries) break;
        }
        if (n == 0) return "";
        sb.Append("translate ").Append(lang).Append(" strings:\n").Append(body);
        return sb.ToString();
    }

    // ───────────────────────── 新 API：按项目统一生成（对白/选项 + 界面字符串 + 去重） ─────────────────────────

    /// <summary>
    /// 从项目生成覆盖层计划：不改磁盘。每条的归属：
    /// <list type="bullet">
    /// <item>Kind=ui（rpyc| 前缀）→ <c>translate &lt;lang&gt; strings</c>；游戏已有 tl 已注册的 old 跳过。</item>
    /// <item>其余（message/choice，含散装 .rpy、.rpa 内 .rpy、.rpyc 文本）→ <c>say_menu_text_filter</c> 字典；
    /// 松散/归档源码的 Original 是源码字面量，先按 Python 转义还原成运行时文本再作 key。</item>
    /// </list>
    /// </summary>
    public static RenpyOverlayPlan PlanForProject(GameEntry game, TranslationProject project, string? language = null)
    {
        var lang = NormalizeLanguage(language);
        var existing = CollectExistingStringTranslations(game, lang);
        var say = new Dictionary<string, string>(StringComparer.Ordinal);
        var strings = new List<(string Old, string New)>();
        var seenStrings = new HashSet<string>(StringComparer.Ordinal);
        var runtimeTexts = new Dictionary<string, string>(StringComparer.Ordinal);
        int skippedExisting = 0, skippedInvalid = 0, skippedSame = 0;

        foreach (var s in project.Segments)
        {
            if (s.Excluded || !s.HasTranslation) continue;
            var translated = s.Translated!;
            var original = s.Original ?? "";
            if (string.IsNullOrEmpty(original) || string.Equals(original, translated, StringComparison.Ordinal))
            {
                skippedSame++;
                continue;
            }
            bool isUi = string.Equals(s.Kind, "ui", StringComparison.OrdinalIgnoreCase);
            bool isRuntime = string.Equals(s.Kind, "runtime", StringComparison.OrdinalIgnoreCase);
            bool isCompiledOrigin = s.File.StartsWith("rpyc|", StringComparison.OrdinalIgnoreCase);
            if (isUi)
            {
                // UI 字符串在提取时已经还原成运行时文本（_()/__() 字面量或 rpyc pickle 字符串）。
                if (!RenpyAdapter.IsSafeOverlayText(original, markedUi: true))
                {
                    skippedInvalid++;
                    continue;
                }
                if (!seenStrings.Add(original)) continue;
                if (existing.Contains(original))
                {
                    skippedExisting++;
                    continue;
                }
                strings.Add((original, translated));
            }
            else if (isRuntime)
            {
                // 屏幕/输入常量：源码字面量需还原为运行时 Python 字符串。
                var runtimeOriginal = RenpyAdapter.DecodePyLiteral(original);
                if (!RenpyAdapter.IsSafeOverlayText(runtimeOriginal, markedUi: false))
                {
                    skippedInvalid++;
                    continue;
                }
                if (!runtimeTexts.ContainsKey(runtimeOriginal)) runtimeTexts[runtimeOriginal] = translated;
            }
            else
            {
                // 松散/归档 .rpy 的 say/menu 文本是源码字面量，要还原成 Ren'Py 运行时 what；
                // .rpyc 的文本来自 pickle，已是运行时字符串，不能再反转义。
                var runtimeOriginal = isCompiledOrigin ? original : RenpyAdapter.DecodePyLiteral(original);
                if (!RenpyAdapter.IsSafeOverlayText(runtimeOriginal, markedUi: false))
                {
                    skippedInvalid++;
                    continue;
                }
                if (!say.ContainsKey(runtimeOriginal)) say[runtimeOriginal] = translated;
            }
        }

        var sb = new StringBuilder();
        if (say.Count > 0 || strings.Count > 0 || runtimeTexts.Count > 0)
        {
            sb.Append(Header).Append('\n');
            sb.Append("# 对白/选项译文 = ").Append(say.Count).Append(" 条（config.say_menu_text_filter，启动后生效）; ");
            sb.Append("界面字符串 = ").Append(strings.Count).Append(" 条（translate ").Append(lang).Append(" strings）\n");
            if (runtimeTexts.Count > 0) sb.Append("# 屏幕/输入运行时常量 = ").Append(runtimeTexts.Count).Append(" 条（Text/renpy.input 钩子）\n");
            AppendLanguageSwitch(sb, lang);
            // 无论 say/ui/runtime 哪种组合，只要写了覆盖层就定义 CJK FontGroup 回退与 _gtbox_wrap_font；
            // 旧实现只在 say>0 的 AppendSayFilter 里写，ui-only/runtime-only 会缺字体甚至引用未定义函数。
            AppendFontFallback(sb);
            if (say.Count > 0) AppendSayFilter(sb, say);
            if (runtimeTexts.Count > 0) AppendRuntimeTexts(sb, runtimeTexts);
            if (strings.Count > 0)
            {
                sb.Append("translate ").Append(lang).Append(" strings:\n");
                foreach (var (old, @new) in strings) AppendStringEntry(sb, old, @new);
            }
        }

        return new RenpyOverlayPlan
        {
            Content = sb.ToString(),
            SayEntries = say.Count,
            StringEntries = strings.Count,
            RuntimeEntries = runtimeTexts.Count,
            SkippedExisting = skippedExisting,
            SkippedInvalid = skippedInvalid,
            SkippedSame = skippedSame,
        };
    }

    private static string NormalizeLanguage(string? language)
    {
        var lang = string.IsNullOrWhiteSpace(language) ? "None" : language.Trim();
        // 语言块名只能是标识符，避免把换行/引号写进脚本头部。
        if (!System.Text.RegularExpressions.Regex.IsMatch(lang, "^[A-Za-z_][A-Za-z0-9_]*$")) lang = "None";
        return lang;
    }

    private static void AppendLanguageSwitch(StringBuilder sb, string lang)
    {
        if (lang.Equals("None", StringComparison.OrdinalIgnoreCase)) return;
        // 自建语言块必须同时把游戏切过去，否则 Ren'Py 不会选它
        sb.Append("init -999 python:\n");
        sb.Append("    config.language = \"").Append(lang).Append("\"\n\n");
    }

    private static void AppendStringEntry(StringBuilder sb, string oldText, string newText)
    {
        sb.Append("    old \"").Append(Escape(oldText)).Append("\"\n");
        sb.Append("    new \"").Append(Escape(newText)).Append("\"\n");
    }

    private static void AppendRuntimeTexts(StringBuilder sb, Dictionary<string, string> map)
    {
        sb.Append("init 999 python:\n");
        sb.Append("    _gtbox_rt_translations = {\n");
        foreach (var (k, v) in map)
            sb.Append("        \"").Append(Escape(k)).Append("\": \"").Append(Escape(v)).Append("\",\n");
        sb.Append("    }\n");
        // 非 say 文本（screen text/textbutton/label、renpy.input 提示）不走 say_menu_text_filter，也不在 _() 自动翻译里。
        // 最小钩子：只对精确命中字典的 Text 文本与 renpy.input prompt 做替换；不命中保持原值。
        sb.Append("    try:\n");
        sb.Append("        import renpy.text.text as _gtbox_tm\n");
        sb.Append("        _gtbox_text_cls = _gtbox_tm.Text\n");
        sb.Append("        if not getattr(_gtbox_text_cls, \"_gtbox_rt_patched\", False):\n");
        sb.Append("            _gtbox_text_init = _gtbox_text_cls.__init__\n");
        sb.Append("            def _gtbox_text_init_rt(self, text, *args, **kwargs):\n");
        sb.Append("                if isinstance(text, _gtbox_string_types):\n");
        sb.Append("                    text = _gtbox_rt_translations.get(text, text)\n");
        sb.Append("                _gtbox_wf = globals().get(\"_gtbox_wrap_font\")\n");
        sb.Append("                if _gtbox_wf is not None and kwargs.get(\"font\"):\n");
        sb.Append("                    kwargs[\"font\"] = _gtbox_wf(kwargs[\"font\"])\n");
        sb.Append("                _gtbox_text_init(self, text, *args, **kwargs)\n");
        sb.Append("            _gtbox_text_cls.__init__ = _gtbox_text_init_rt\n");
        sb.Append("            _gtbox_text_cls._gtbox_rt_patched = True\n");
        sb.Append("    except Exception:\n");
        sb.Append("        pass\n");
        sb.Append("    try:\n");
        sb.Append("        _gtbox_orig_renpy_input = renpy.input\n");
        sb.Append("        def _gtbox_input_rt(prompt=\"\", *args, **kwargs):\n");
        sb.Append("            if isinstance(prompt, _gtbox_string_types):\n");
        sb.Append("                prompt = _gtbox_rt_translations.get(prompt, prompt)\n");
        sb.Append("            return _gtbox_orig_renpy_input(prompt, *args, **kwargs)\n");
        sb.Append("        renpy.input = _gtbox_input_rt\n");
        sb.Append("    except Exception:\n");
        sb.Append("        pass\n\n");
    }

    private static void AppendSayFilter(StringBuilder sb, Dictionary<string, string> map)
    {
        // init 999：晚于游戏自己的 init python（通常 priority 0）赋值，包装游戏已有 filter 而不是覆盖丢失。
        sb.Append("init 999 python:\n");
        sb.Append("    _gtbox_say_translations = {\n");
        foreach (var (k, v) in map)
            sb.Append("        \"").Append(Escape(k)).Append("\": \"").Append(Escape(v)).Append("\",\n");
        sb.Append("    }\n");
        sb.Append("    _gtbox_prev_say_filter = getattr(config, \"say_menu_text_filter\", None)\n");
        sb.Append("    def _gtbox_say_filter(_gtbox_s):\n");
        sb.Append("        if _gtbox_prev_say_filter is not None:\n");
        sb.Append("            try:\n");
        sb.Append("                _gtbox_s = _gtbox_prev_say_filter(_gtbox_s)\n");
        sb.Append("            except Exception:\n");
        sb.Append("                pass\n");
        sb.Append("        return _gtbox_say_translations.get(_gtbox_s, _gtbox_s)\n");
        sb.Append("    config.say_menu_text_filter = _gtbox_say_filter\n\n");
    }

    // 中文字形回退独立成块：say/ui/runtime 任意组合都生成一次，避免缺字体/未定义 _gtbox_wrap_font。
    private static void AppendFontFallback(StringBuilder sb)
    {
        // 中文字形回退：不少英文 Ren'Py 游戏的界面/对白字体（如 Wife 的 Gentium/Philosopher、BrokenSky 的 DejaVuSans）
        // 不含 CJK 字形，filter 命中后中文只会显示成 □□□□。把同目录的 GTBox 中文字体作为 FontGroup 回退：
        // 非 CJK 仍用游戏原字体，CJK 区间改用中文字体；不改游戏任何原脚本/字体文件。
        sb.Append("init 999 python:\n");
        // Ren'Py 7 是 Python 2：str 是字节串、unicode 是文本；Ren'Py 8/Python 3 只有 str。用元组兼容两者。
        sb.Append("    try:\n");
        sb.Append("        _gtbox_string_types = (str, unicode)\n");
        sb.Append("    except NameError:\n");
        sb.Append("        _gtbox_string_types = (str,)\n");
        sb.Append("    import os as _gtbox_os\n");
        sb.Append("    _gtbox_cjk = \"gtbox_cjk_font.ttf\"\n");
        sb.Append("    _gtbox_extb = \"gtbox_extb_font.ttf\"\n");
        sb.Append("    _gtbox_has_extb = _gtbox_os.path.exists(_gtbox_os.path.join(config.gamedir, _gtbox_extb))\n");
        sb.Append("    _gtbox_emoji = \"gtbox_emoji_font.ttf\"\n");
        sb.Append("    _gtbox_symbol = \"gtbox_symbol_font.ttf\"\n");
        sb.Append("    _gtbox_has_emoji = _gtbox_os.path.exists(_gtbox_os.path.join(config.gamedir, _gtbox_emoji))\n");
        sb.Append("    _gtbox_has_symbol = _gtbox_os.path.exists(_gtbox_os.path.join(config.gamedir, _gtbox_symbol))\n");
        sb.Append("    _gtbox_font_cache = {}\n");
        // 额外回退范围只列 SimHei、Noto Sans CJK Regular、Source Han Sans CN Regular 三者都有字形的码位
        // （tools/compat-font-r127/probe_font.py 只读核对：58 段/164 码点全部 present）。FontGroup 按范围选字体，
        // 不做逐字回退；所以不把缺字范围（emoji、ExtB/G 等）划给中文字体，避免把原字体能显示的字变成方框。
        sb.Append("    _gtbox_cjk_extra = (\n");
        sb.Append("        (0x00A4, 0x00A4), (0x00A7, 0x00A8), (0x00B0, 0x00B1), (0x00B7, 0x00B7), (0x00D7, 0x00D7), (0x00F7, 0x00F7),\n");
        sb.Append("        (0x2010, 0x2010), (0x2013, 0x2016), (0x2018, 0x2019), (0x201C, 0x201D), (0x2025, 0x2026), (0x2030, 0x2030), (0x2032, 0x2033), (0x2035, 0x2035), (0x203B, 0x203B),\n");
        sb.Append("        (0x20AC, 0x20AC), (0x2103, 0x2103), (0x2116, 0x2116), (0x2160, 0x216B), (0x2170, 0x2179),\n");
        sb.Append("        (0x2190, 0x2193), (0x2196, 0x2199), (0x2208, 0x2208), (0x220F, 0x220F), (0x2211, 0x2211), (0x2215, 0x2215), (0x221A, 0x221A), (0x221D, 0x2220), (0x2223, 0x2223), (0x2225, 0x2225), (0x2227, 0x222A), (0x222E, 0x222E), (0x2234, 0x2237), (0x223D, 0x223D), (0x2248, 0x2248), (0x224C, 0x224C), (0x2252, 0x2252), (0x2260, 0x2261), (0x2264, 0x2267), (0x226E, 0x226F), (0x2295, 0x2295), (0x2299, 0x2299), (0x22A5, 0x22A5), (0x22BF, 0x22BF),\n");
        sb.Append("        (0x2312, 0x2312), (0x2460, 0x2469), (0x2474, 0x249B), (0x25A0, 0x25A1), (0x25B2, 0x25B3), (0x25BC, 0x25BD), (0x25C6, 0x25C7), (0x25CB, 0x25CB), (0x25CE, 0x25CF), (0x25E2, 0x25E5),\n");
        sb.Append("        (0x2605, 0x2606), (0x2609, 0x2609), (0x2640, 0x2640), (0x2642, 0x2642)\n");
        sb.Append("    )\n");
        sb.Append("    def _gtbox_wrap_font(_gtbox_of):\n");
        sb.Append("        try:\n");
        sb.Append("            if not isinstance(_gtbox_of, _gtbox_string_types) or not _gtbox_of: return _gtbox_of\n");
        sb.Append("            if not _gtbox_os.path.exists(_gtbox_os.path.join(config.gamedir, _gtbox_cjk)): return _gtbox_of\n");
        sb.Append("            if _gtbox_of not in _gtbox_font_cache:\n");
        sb.Append("                _gtbox_fg = FontGroup()\n");
        sb.Append("                _gtbox_fg.add(_gtbox_cjk, 0x2E80, 0x9FFF)\n");
        sb.Append("                _gtbox_fg.add(_gtbox_cjk, 0xF900, 0xFAFF)\n");
        sb.Append("                _gtbox_fg.add(_gtbox_cjk, 0xFF00, 0xFFEF)\n");
        sb.Append("                for _gtbox_a, _gtbox_b in _gtbox_cjk_extra:\n");
        sb.Append("                    _gtbox_fg.add(_gtbox_cjk, _gtbox_a, _gtbox_b)\n");
        // ExtB 区段用本机 SimSun-ExtB 备用字体；旧版/异常 FontGroup.add 不允许增补平面时 fail-open，保留 CJK 回退不破坏。
        sb.Append("                if _gtbox_has_extb:\n");
        sb.Append("                    try:\n");
        sb.Append("                        _gtbox_fg.add(_gtbox_extb, 0x20000, 0x2A6DF)\n");
        sb.Append("                    except Exception:\n");
        sb.Append("                        pass\n");
        // emoji/符号放在既有CJK安全范围之后，避免覆盖原先已由中文字体覆盖的标点/符号；每个区段独立fail-open。
        sb.Append("                if _gtbox_has_emoji:\n");
        sb.Append("                    try:\n");
        sb.Append("                        _gtbox_fg.add(_gtbox_emoji, 0x1F000, 0x1FAFF)\n");
        sb.Append("                    except Exception:\n");
        sb.Append("                        pass\n");
        sb.Append("                if _gtbox_has_symbol:\n");
        sb.Append("                    try:\n");
        sb.Append("                        _gtbox_fg.add(_gtbox_symbol, 0x2600, 0x27BF)\n");
        sb.Append("                    except Exception:\n");
        sb.Append("                        pass\n");
        sb.Append("                _gtbox_fg.add(_gtbox_of, None, None)\n");
        sb.Append("                _gtbox_font_cache[_gtbox_of] = _gtbox_fg\n");
        sb.Append("            return _gtbox_font_cache[_gtbox_of]\n");
        sb.Append("        except Exception:\n");
        sb.Append("            return _gtbox_of\n");
        sb.Append("    if _gtbox_os.path.exists(_gtbox_os.path.join(config.gamedir, _gtbox_cjk)):\n");
        // 前 14 项是原有白名单（顺序不变）；后面追加标准/常见样式名，不存在的名字由下面的 try/except 忽略。
        sb.Append("        for _gtbox_sn in (\"default\", \"say_dialogue\", \"say_label\", \"say_thought\", \"namebox\", \"namebox_label\", \"input\", \"input_prompt\", \"button_text\", \"choice_button_text\", \"choice_label\", \"nvl_dialogue\", \"notify_text\", \"menu_text\", \"text\", \"button\", \"label\", \"label_text\", \"notify\", \"prompt\", \"prompt_text\", \"history\", \"history_text\", \"quick_menu\", \"tooltip\", \"tooltip_text\", \"menu\", \"menu_item\", \"menu_item_text\", \"choice_button\", \"nvl_button\", \"nvl_button_text\", \"say_bubblehead\"):\n");
        sb.Append("            try:\n");
        sb.Append("                _gtbox_st = getattr(style, _gtbox_sn)\n");
        sb.Append("                _gtbox_of = getattr(_gtbox_st, \"font\", None)\n");
        sb.Append("                _gtbox_st.font = _gtbox_wrap_font(_gtbox_of)\n");
        sb.Append("            except Exception:\n");
        sb.Append("                pass\n\n");
    }

    /// <summary>
    /// 扫描游戏已有的目标语言块字符串翻译 old：先读 <c>game\tl\&lt;lang&gt;</c> 下 .rpy/.rpym 源码；
    /// 编译产物（.rpyc/.rpymc）用 pickle 字符串保守地全部当作已占用（宁可少覆盖一条，也不能重复注册崩溃）；
    /// 另外扫描 game 下松散 .rpy/.rpym 里直接写的 <c>translate &lt;lang&gt; strings:</c> 块。
    /// </summary>
    public static HashSet<string> CollectExistingStringTranslations(GameEntry game, string lang)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        var gameDir = GameDir(game);
        if (gameDir is null) return set;
        try
        {
            foreach (var f in Directory.EnumerateFiles(gameDir, "*.rpy", SearchOption.AllDirectories)
                         .Concat(Directory.EnumerateFiles(gameDir, "*.rpym", SearchOption.AllDirectories)))
            {
                var name = Path.GetFileName(f);
                if (name.Equals(FileName, StringComparison.OrdinalIgnoreCase)) continue;
                try { CollectOldStringsFromSource(File.ReadAllText(f, Encoding.UTF8), lang, set); }
                catch { /* 单个脚本读不了不影响其它 */ }
            }
        }
        catch { }
        try
        {
            var tl = Path.Combine(gameDir, "tl");
            if (Directory.Exists(tl))
            {
                foreach (var d in Directory.GetDirectories(tl))
                {
                    if (!Path.GetFileName(d).Equals(lang, StringComparison.OrdinalIgnoreCase)) continue;
                    foreach (var f in Directory.EnumerateFiles(d, "*.*", SearchOption.AllDirectories))
                    {
                        var ext = Path.GetExtension(f);
                        if (!ext.Equals(".rpyc", StringComparison.OrdinalIgnoreCase) &&
                            !ext.Equals(".rpymc", StringComparison.OrdinalIgnoreCase)) continue;
                        try
                        {
                            foreach (var slot in RpycScanner.ReadSlots(File.ReadAllBytes(f)))
                                foreach (var raw in PickleStrings.Extract(slot.Data, out _))
                                    if (raw.Length > 0) set.Add(raw);
                        }
                        catch { }
                    }
                }
            }
        }
        catch { }
        return set;
    }

    internal static void CollectOldStringsFromSource(string text, string lang, HashSet<string> set)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        bool active = false;
        int blockIndent = -1;
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            var indent = line.Length - line.TrimStart().Length;
            if (active && trimmed.Length > 0 && indent <= blockIndent) active = false;
            if (!active)
            {
                var m = System.Text.RegularExpressions.Regex.Match(trimmed,
                    "^translate\\s+([A-Za-z_][A-Za-z0-9_]*)\\s+strings\\s*:");
                if (m.Success && m.Groups[1].Value.Equals(lang, StringComparison.OrdinalIgnoreCase))
                {
                    active = true;
                    blockIndent = indent;
                }
                continue;
            }
            var om = System.Text.RegularExpressions.Regex.Match(trimmed, "^old\\s+(.+?)\\s*$");
            if (!om.Success) continue;
            var lit = om.Groups[1].Value;
            var decoded = RenpyAdapter.DecodePythonLiteralToken(lit);
            if (decoded is not null && decoded.Length > 0) set.Add(decoded);
        }
    }

    /// <summary>把统计写进一句给 CLI/GUI 的说明（成功数、生效数、跳过数都说清楚）。</summary>
    public static string Describe(RenpyOverlayPlan plan)
    {
        var parts = new List<string>();
        if (plan.SayEntries > 0) parts.Add($"对白/选项 {plan.SayEntries} 条（运行时生效）");
        if (plan.StringEntries > 0) parts.Add($"界面字符串 {plan.StringEntries} 条");
        if (plan.RuntimeEntries > 0) parts.Add($"屏幕/输入常量 {plan.RuntimeEntries} 条（运行时）");
        if (parts.Count == 0) parts.Add("0 条可写入");
        var skew = new List<string>();
        if (plan.SkippedExisting > 0) skew.Add($"游戏自带 tl 已定义 {plan.SkippedExisting} 条（已跳过，避免重复）");
        if (plan.SkippedInvalid > 0) skew.Add($"非文本/不安全 {plan.SkippedInvalid} 条（已拒绝）");
        if (plan.SkippedSame > 0) skew.Add($"原文==译文 {plan.SkippedSame} 条（已跳过）");
        return string.Join("、", parts) + (skew.Count > 0 ? "；" + string.Join("、", skew) : "");
    }

    // ───────────────────────── 写入 / 卸载 ─────────────────────────

    /// <summary>按项目生成并写入覆盖层（不改任何原始脚本/归档）。</summary>
    public static (bool ok, string message, int entries, RenpyOverlayPlan plan) WriteForProject(
        GameEntry game, TranslationProject project, string? language = null)
    {
        var plan = PlanForProject(game, project, language);
        var (ok, msg, n) = WritePlan(game, plan);
        return (ok, msg, n, plan);
    }

    /// <summary>把已生成的计划写入覆盖层（先删旧的编译产物，让 Ren'Py 重新编译新内容）。</summary>
    public static (bool ok, string message, int entries) WritePlan(GameEntry game, RenpyOverlayPlan plan)
    {
        var dir = GameDir(game);
        if (dir is null) return (false, "没找到 Ren'Py 的 game 文件夹", 0);
        var path = Path.Combine(dir, FileName);
        try
        {
            if (!plan.NeedsWrite)
            {
                // 没有任何需要写的条目：清理旧覆盖层（若存在），避免遗留过期译文/旧编译产物。
                var had = File.Exists(path) || File.Exists(Path.ChangeExtension(path, ".rpyc"));
                if (File.Exists(path)) File.Delete(path);
                DeleteCompiled(path);
                return (true, had
                    ? "没有新的可写入条目（" + Describe(plan) + "）；已移除旧的 GTBox 覆盖层"
                    : "没有需要写入的覆盖层条目（" + Describe(plan) + "）", 0);
            }
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, plan.Content, new UTF8Encoding(false));
            File.Move(tmp, path, true);
            // 旧 .rpyc 若比新 .rpy 新，Ren'Py 可能仍用旧编译结果 → 直接删掉让它重编
            DeleteCompiled(path);
            var font = EnsureCjkFont(dir);
            var extb = EnsureExtbFont(dir);
            var emoji = EnsureEmojiFonts(dir);
            AppendFontTrace(path, font);
            if (extb.Length > 0) AppendExtbTrace(path, extb);
            if (emoji.emoji.Length > 0 || emoji.symbol.Length > 0) AppendEmojiTrace(path, emoji.emoji, emoji.symbol);
            int entries = plan.TotalEntries;
            return (true, $"已生成 {FileName}（{Describe(plan)}；中文字体：{font.Describe()}；重启游戏生效；卸载请用 renpyoverlay --remove，或手动删除 {FileName}/同名 .rpyc 与本工具生成的 gtbox_*.ttf（CJK/ExtB/Emoji/Symbol备用字体））", entries);
        }
        catch (Exception ex) { return (false, "写入失败：" + ex.Message, 0); }
    }

    /// <summary>写入覆盖层（先删旧的编译产物，让 Ren'Py 重新编译新内容）。</summary>
    public static (bool ok, string message, int entries) Write(GameEntry game,
        IReadOnlyList<(string Original, string Translated)> pairs)
        => Write(game, pairs, null);

    /// <summary>带语言块写入（language 为空 = 默认语言 None）。</summary>
    public static (bool ok, string message, int entries) Write(GameEntry game,
        IReadOnlyList<(string Original, string Translated)> pairs, string? language)
    {
        var dir = GameDir(game);
        if (dir is null) return (false, "没找到 Ren'Py 的 game 文件夹", 0);
        var content = Build(pairs, language);
        if (content.Length == 0) return (false, "没有可写入的译文对", 0);
        var path = Path.Combine(dir, FileName);
        try
        {
            File.WriteAllText(path, content, new UTF8Encoding(false));
            // 旧 .rpyc 若比新 .rpy 新，Ren'Py 可能仍用旧编译结果 → 直接删掉让它重编
            DeleteCompiled(path);
            var font = EnsureCjkFont(dir);
            var extb = EnsureExtbFont(dir);
            var emoji = EnsureEmojiFonts(dir);
            AppendFontTrace(path, font);
            if (extb.Length > 0) AppendExtbTrace(path, extb);
            if (emoji.emoji.Length > 0 || emoji.symbol.Length > 0) AppendEmojiTrace(path, emoji.emoji, emoji.symbol);
            int entries = content.Split('\n').Count(l => l.TrimStart().StartsWith("old \"", StringComparison.Ordinal));
            return (true, $"已生成 {FileName}（{entries} 条译文；中文字体：{font.Describe()}；重启游戏生效）", entries);
        }
        catch (Exception ex) { return (false, "写入失败：" + ex.Message, 0); }
    }

    // 把实际选中字体（及回退原因）记进覆盖层末尾注释；只是 Python/Ren'Py 注释，失败不影响覆盖层写入。
    private static void AppendFontTrace(string rpyPath, CjkFontSelection font)
    {
        try
        {
            static string OneLine(string s) => s.Replace("\r", " ").Replace("\n", " ");
            var trace = font.Ok
                ? "# GTBox CJK 字体：" + OneLine(font.DisplayName) + (font.Note.Length > 0 ? "（" + OneLine(font.Note) + "）" : "")
                : "# GTBox CJK 字体不可用：" + OneLine(font.Note);
            File.AppendAllText(rpyPath, "\n" + trace + "\n", new UTF8Encoding(false));
        }
        catch { }
    }

    private static void AppendExtbTrace(string rpyPath, string extb)
    {
        try { File.AppendAllText(rpyPath, "\n# GTBox ExtB 备用字体：" + extb + "（仅 U+20000–U+2A6DF 区段；SimSun-ExtB 本机系统字体）\n", new UTF8Encoding(false)); }
        catch { }
    }

    private static void AppendEmojiTrace(string rpyPath, string emoji, string symbol)
    {
        try
        {
            var line = "\n# GTBox Emoji/Symbol 备用字体：" + (emoji.Length > 0 ? emoji + "（U+1F000–U+1FAFF）" : "emoji无") + "；" + (symbol.Length > 0 ? symbol + "（U+2600–U+27BF）" : "symbol无") + "\n";
            File.AppendAllText(rpyPath, line, new UTF8Encoding(false));
        }
        catch { }
    }

    /// <summary>卸载：删覆盖层 + 它编译出的 .rpyc。</summary>
    public static (bool ok, string message) Remove(GameEntry game)
    {
        var path = OverlayPath(game);
        if (path is null) return (false, "没找到 game 文件夹");
        try
        {
            var removed = new List<string>();
            foreach (var p in new[] { path, Path.ChangeExtension(path, ".rpyc"), Path.Combine(Path.GetDirectoryName(path)!, CjkFontName), Path.Combine(Path.GetDirectoryName(path)!, ExtbFontName), Path.Combine(Path.GetDirectoryName(path)!, EmojiFontName), Path.Combine(Path.GetDirectoryName(path)!, SymbolFontName) })
            {
                if (!File.Exists(p)) continue;
                File.Delete(p);
                removed.Add(Path.GetFileName(p));
            }
            return (true, removed.Count == 0 ? "本来就没装" : "已删除 " + string.Join("、", removed));
        }
        catch (Exception ex) { return (false, "删除失败：" + ex.Message); }
    }

    private static void DeleteCompiled(string rpyPath)
    {
        try
        {
            var rpyc = Path.ChangeExtension(rpyPath, ".rpyc");
            if (File.Exists(rpyc)) File.Delete(rpyc);
        }
        catch { }
    }

    /// <summary>Ren'Py 的字符串字面量：转义反斜杠、双引号、换行/制表/控制字符。</summary>
    internal static string Escape(string s) => s
        .Replace("\\", "\\\\")
        .Replace("\"", "\\\"")
        .Replace("\r\n", "\\n")
        .Replace("\n", "\\n")
        .Replace("\r", "\\n")
        .Replace("\t", "\\t")
        .Replace("\a", "\\a")
        .Replace("\b", "\\b")
        .Replace("\f", "\\f")
        .Replace("\v", "\\v");

    // ───────────────────────── 保持兼容的辅助 API ─────────────────────────

    /// <summary>
    /// 猜这个游戏有哪些语言块：看 <c>game\tl\</c> 下的子目录。
    /// 返回目录名列表（Ren'Py 的语言块名就是目录名）。没有 tl 目录时返回空。
    /// </summary>
    public static List<string> DetectLanguages(GameEntry game)
    {
        var list = new List<string>();
        var dir = GameDir(game);
        if (dir is null) return list;
        try
        {
            var tl = Path.Combine(dir, "tl");
            if (!Directory.Exists(tl)) return list;
            foreach (var d in Directory.GetDirectories(tl))
            {
                var name = Path.GetFileName(d);
                if (!string.IsNullOrWhiteSpace(name)) list.Add(name);
            }
        }
        catch { }
        return list;
    }

    /// <summary>目标语言（zh/zh-CN 之类）→ 游戏里可能叫的语言块名。</summary>
    public static string? MatchLanguage(IEnumerable<string> gameLanguages, string? targetLang)
    {
        if (string.IsNullOrWhiteSpace(targetLang)) return null;
        var t = targetLang.Trim().ToLowerInvariant();
        var zh = t.StartsWith("zh");
        foreach (var name in gameLanguages)
        {
            // "None" 是默认语言块，不是可选的目标语言
            if (name.Equals("None", StringComparison.OrdinalIgnoreCase)) continue;
            var n = name.ToLowerInvariant();
            if (zh && (n.Contains("schinese") || n.Contains("simp") || n == "zh" || n.StartsWith("zh_") ||
                       n == "chinese" || n.Contains("cn")))
                return name;
            if (!zh && (n == t || n.StartsWith(t + "_") || n.StartsWith(t + "-"))) return name;
        }
        return null;
    }
}
