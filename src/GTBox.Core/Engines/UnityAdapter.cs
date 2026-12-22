using System.Text;
using GTBox.Core.Models;

namespace GTBox.Core.Engines;

/// <summary>
/// Unity 游戏（只读）：读 <c>*.unity3d</c> / <c>*.bundle</c> 资源包和 <c>*_Data/*.assets</c>，
/// 从解压后的序列化数据里扫出"长度前缀 + UTF-8"的字符串（Unity 的 string 就是这么存的）。
///
/// 不做的事：不解析 MonoBehaviour 的 typetree（IL2CPP 游戏没有，字段名/类型全在 GameAssembly.dll 里），
/// 所以只能做**启发式文本提取**；写回同样不做（改长度会破坏序列化偏移）。
/// </summary>
public sealed class UnityAdapter : IEngineAdapter
{
    private const int MinStringLength = 4;
    private const int MaxStringLength = 2000;
    /// <summary>最多扫多少解压后的字节，避免个别巨型包跑太久。</summary>
    private const long MaxScanBytes = 512L * 1024 * 1024;

    // ───── 短 UI 标签 / TMP·Shader 属性噪声 词表（按词判定，不是“全大写都收/都丢”）─────
    /// <summary>明确的按钮/菜单短标签（忽略大小写、结尾冒号/句点）。只对这张白名单放开单 token 与全大写限制，避免大写类型名/枚举名混入。</summary>
    private static readonly HashSet<string> ShortUiLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        "new game", "new game+", "continue", "continue game", "load", "load game", "save", "save game", "save changes",
        "settings", "options", "quit", "exit", "quit game", "exit game", "back", "resume", "restart", "retry", "play",
        "start", "start game", "gallery", "scene gallery", "credits", "high scores", "leaderboard", "achievements",
        "tutorial", "help", "about", "main menu", "apply", "confirm", "submit", "cancel", "close", "yes", "no", "ok",
        "skip", "next", "previous", "enter", "return", "finish", "reset", "delete", "overwrite", "display mode",
        "full window", "fullscreen", "full screen", "windowed", "window mode", "master volume", "music volume",
        "sfx volume", "sound volume", "resolution", "language", "audio", "video", "graphics", "controls",
        "key bindings", "edit deck", "accept and continue", "end the adventure", "leave game", "return to title",
        "back to title", "back to menu", "game over", "attack enemy",
        // shortcut: 斜杠成对标签（Save/Load、OK/Cancel…）走白名单；新组合出现时补词或扩展短标签模式
        "save/load", "bgm/sfx", "ok/cancel", "yes/no", "play/stop",
        // Naninovel/视觉小说常见设置与存档槽标签（A Small Village 回归实测）
        "basic", "basic settings", "external scripts", "quick load", "quick save", "q.load", "q.save", "cg gallery",
        "bgm volume", "voice volume", "actor name", "author name", "character name", "load game", "save game",
        "new save", "load save", "auto mode", "auto", "system", "config", "preferences", "display", "sound",
        "english", "japanese", "chinese", "simplified chinese", "traditional chinese", "korean", "french", "german",
        "spanish", "italian", "russian", "portuguese", "polish", "turkish", "thai", "vietnamese", "indonesian",
        "ukrainian", "czech", "dutch", "swedish", "norwegian", "danish", "finnish", "hungarian", "romanian",
        "greek", "arabic", "hebrew", "hindi",
    };

    /// <summary>TMP / UGUI / Shader 序列化属性名里的技术词（多词短资源名出现 ≥2 个属性词且无句末标点即视为材质/Shader 噪声）。</summary>
    private static readonly HashSet<string> PropertyWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "scale", "bump", "face", "clip", "rect", "cull", "mode", "base", "layer", "color", "colors", "mask", "font",
        "fonts", "atlas", "normal", "map", "stencil", "id", "bevel", "clamp", "width", "height", "offset", "offsetx",
        "offsety", "roundness", "dilate", "texture", "light", "angle", "weight", "bold", "italic", "outline", "softness",
        "softnessx", "softnessy", "thickness", "uv", "speed", "rotation", "gradient", "presets", "sprite", "assets",
        "settings", "tmp", "style", "sheet", "default", "use", "alpha", "perspective", "correction", "vertex",
        "coordinates", "char", "characters", "leading", "following", "linebreaking", "drop", "shadow", "material",
        "materials", "reflection", "cubemap", "ratioa", "ratiob", "ratioc", "ratio", "glow", "underlay", "inner",
        "outer", "fallback", "mobile", "distance", "field", "antialiased", "ramp", "tiling", "size", "spacing", "margins",
        "wrap", "autosize", "align", "lines", "page", "mesh", "hard", "sharp", "vertical", "horizontal",
        "horizontaloverflow", "verticaloverflow", "overflow", "ellipsis", "richtext", "enablewordwrapping",
        "raycasttarget", "padding", "blend", "cmp", "src", "dst", "op", "zwrite", "ztest", "stencilcomp", "stencilop",
        "stencilreadmask", "stencilwritemask", "colormask", "fillamount", "fillcenter", "fillmethod", "fillorigin",
        "smoothspeed", "minvalue", "maxvalue", "whole", "offsetmin", "offsetmax", "anchoredposition", "anchoredposition3d",
        "anchorsiz", "deltasize", "pivot", "localscale", "x", "y", "z", "w", "border", "comparison", "operation",
    };

    /// <summary>资源里的控件/对象名常用词（Text cost / card Image / deck cards / score Text…），与句末标点/虚词条件联合判定。</summary>
    private static readonly HashSet<string> ControlWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "text", "card", "deck", "image", "button", "buttons", "btn", "img", "icon", "label", "frame", "panel", "area",
        "source", "camera", "window", "view", "info", "score", "story", "hint", "room", "actor", "result", "guest",
        "hand", "hover", "stack", "tile", "sliding", "handle", "fill", "act", "doors", "door", "work", "audit", "face",
        "title", "cost", "below", "effect", "care", "task", "stats", "tempt", "daily", "menu", "menus", "main", "music",
        "sound", "characters", "buttons", "item", "items", "checkmark", "background",
    };
    private static readonly HashSet<string> ControlPrefixes = new(StringComparer.OrdinalIgnoreCase)
    {
        "text", "card", "deck", "image", "button", "buttons", "btn", "img", "icon", "label", "frame", "panel", "area",
        "source", "camera", "window", "title", "cost", "below", "effect", "info", "score", "story", "hint", "room",
        "actor", "result", "guest", "hand", "hover", "stack", "tile", "sliding", "handle", "fill", "act", "door",
        "doors", "work", "audit", "menu", "menus", "face", "grinning", "smiling", "item",
    };
    private static readonly HashSet<string> FontWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "libertationsans", "liberation", "sans", "packard", "antique", "chelsea", "festival", "lilly", "monofont",
        "monofonts", "regular", "bold", "italic",
    };
    /// <summary>只在 TitleCase 短标题噪声规则里算技术词的 effect/shader 参数名（不参与普通句子判定）。shortcut: 新 shader/effect 对象名泄漏时补此词表或改用组件上下文判定。</summary>
    private static readonly HashSet<string> ObjectNameWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "glitch", "intensity", "perform", "screen", "shifting", "soft", "particles", "near", "far", "fade",
        "transition", "parameters", "progress",
    };
    private static readonly HashSet<string> FunctionWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "of", "to", "in", "on", "at", "by", "for", "from", "with", "and", "or", "but", "not", "no",
        "nor", "is", "are", "was", "were", "be", "been", "being", "am", "do", "does", "did", "have", "has", "had",
        "will", "would", "can", "could", "should", "shall", "may", "might", "must", "you", "your", "yours", "i", "me",
        "my", "we", "our", "us", "he", "she", "it", "its", "they", "them", "their", "this", "that", "these", "those",
        "there", "here", "as", "if", "than", "then", "so", "because", "when", "where", "who", "whom", "which", "what",
        "how", "why", "all", "any", "some", "more", "most", "other", "such", "only", "own", "same", "too", "very",
        "just", "also", "into", "over", "under", "after", "before", "about", "against", "between", "through", "during",
    };
    private static readonly System.Text.RegularExpressions.Regex RichTagRegex =
        new(@"<[^>\r\n]{1,120}>", System.Text.RegularExpressions.RegexOptions.Compiled);

    public string Id => "unity";
    public string DisplayName => "Unity";
    public bool CanExtract => true;
    public bool CanPatch => false;      // 只读

    public ExtractionResult Extract(GameEntry game, ExtractionOptions options,
        IProgress<string>? progress, CancellationToken ct)
    {
        var result = new ExtractionResult();
        var sources = FindSources(game);
        if (sources.Count == 0)
        {
            result.Warnings.Add("没找到 Unity 的资源包（*.unity3d / *.bundle / *_Data/*.assets）。");
            // 仍然允许扫 IL2CPP 字面量：有些游戏资源全在 exe/Data 里，只有元数据可读
            if (options.IncludeUnityLiterals)
                ScanIl2CppLiterals(game, options, result, progress, ct);
            if (result.Segments.Count == 0) result.Summary = "没有可读的 Unity 资源";
            return result;
        }

        // Mono 构建：剧情在 Assembly-CSharp.dll 的字符串字面量里，先扫它
        // （resources.assets 里多是 shader 属性名，如 Font Material / Main Color）
        ScanMonoAssemblies(game, options, result, progress, ct);

        long scanned = 0;
        // 同一原文（如 TMP 材质属性、同一句提示）会在多个资源里重复序列化；项目按原文翻译，一次即可。
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (path, isBundle) in sources)
        {
            ct.ThrowIfCancellationRequested();
            if (scanned >= MaxScanBytes)
            {
                result.Warnings.Add($"已扫够 {MaxScanBytes / 1024 / 1024} MB，剩下的资源包跳过（可在设置里再跑一次同一游戏只翻新增）。");
                break;
            }

            var name = Path.GetFileName(path);
            try
            {
                if (isBundle)
                {
                    UnityBundle bundle;
                    try { bundle = UnityBundle.Open(path); }
                    catch (Exception ex)
                    {
                        result.Warnings.Add($"{name}：{ex.Message}");
                        continue;
                    }

                    result.Warnings.Add($"{name}：Unity {bundle.UnityRevision}，UnityFS v{bundle.Version}，" +
                                        $"压缩={CompressionName(bundle.CompressionType)}，{bundle.Blocks.Count} 块，" +
                                        $"解压后约 {bundle.TotalUncompressed / 1024 / 1024} MB");
                    if (bundle.CompressionType == UnityBundle.CompressionLzma)
                    {
                        result.Warnings.Add($"{name}：LZMA 压缩暂不支持，已跳过。");
                        continue;
                    }

                    int index = 0;
                    foreach (var chunk in bundle.ReadChunks(ct))
                    {
                        if (scanned >= MaxScanBytes) break;
                        scanned += chunk.Length;
                        var rel = $"unity|{name}#块{index++}";
                        int before = result.Segments.Count;
                        ScanBytes(chunk, rel, options, result, seen, false);
                        result.FilesScanned++;
                        var added = result.Segments.Count - before;
                        if (added > 0) progress?.Report($"{rel}：{added} 条");
                    }
                }
                else
                {
                    var bytes = File.ReadAllBytes(path);
                    if (scanned + bytes.Length > MaxScanBytes) bytes = bytes[..(int)Math.Max(0, MaxScanBytes - scanned)];
                    scanned += bytes.Length;
                    int before = result.Segments.Count;
                    // Unity 的场景/关卡序列化文件叫 level0、level1…（无扩展名），TMP m_text 与剧情 UI 在这里；
                    // 它们不像普通 .assets 那样满是 Shader 属性，用稍宽的“场景自然语言”规则。
                    var sceneFile = System.Text.RegularExpressions.Regex.IsMatch(name, @"^level\d+$");
                    ScanBytes(bytes, "unity|" + name, options, result, seen, sceneFile);
                    result.FilesScanned++;
                    var added = result.Segments.Count - before;
                    if (added > 0) progress?.Report($"{name}：{added} 条");
                }
            }
            catch (Exception ex)
            {
                result.Warnings.Add($"{name}：{ex.GetType().Name} {ex.Message}");
            }
        }

        // IL2CPP：字符串字面量都在 *_Data/il2cpp_data/Metadata/global-metadata.dat 里。
        // 默认不开：字面量混着大量引擎/.NET 内部报错串，真正的剧情在 assets 的 MonoBehaviour 字段里。
        if (options.IncludeUnityLiterals)
            ScanIl2CppLiterals(game, options, result, progress, ct);
        else
            result.Warnings.Add("提示：Unity 的字符串字面量（IL2CPP 元数据）默认不扫——里面混着大量引擎内部报错串。" +
                                "需要时用命令行 extract --literals 打开。");

        if (result.Segments.Count == 0)
            result.Warnings.Add("资源包里没扫到像剧情的文本：可能是 IL2CPP 把文案编进代码、或文本用了自定义序列化。");

        result.Warnings.Add("Unity 目前只读：能提取、能翻译、能导出；写回不做（改长度会破坏序列化偏移）。");
        result.Summary = $"扫描 {result.FilesScanned} 个资源/块，提取 {result.Segments.Count} 条";
        Log.Info(result.Summary);
        return result;
    }

    private static string CompressionName(int type) => type switch
    {
        UnityBundle.CompressionNone => "无",
        UnityBundle.CompressionLzma => "LZMA",
        UnityBundle.CompressionLz4 => "LZ4",
        UnityBundle.CompressionLz4Hc => "LZ4HC",
        _ => "未知(" + type + ")"
    };

    /// <summary>找资源：优先 *.unity3d/*.bundle，其次 *_Data 下的 *.assets。</summary>
    private static List<(string path, bool isBundle)> FindSources(GameEntry game)
    {
        var list = new List<(string, bool)>();
        var dirs = new List<string> { game.RootDir };
        try
        {
            dirs.AddRange(Directory.EnumerateDirectories(game.RootDir, "*_Data", SearchOption.TopDirectoryOnly));
        }
        catch { }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in dirs.Distinct())
        {
            foreach (var pattern in new[] { "*.unity3d", "*.bundle" })
            {
                try
                {
                    foreach (var f in Directory.EnumerateFiles(dir, pattern, SearchOption.AllDirectories))
                        if (seen.Add(Path.GetFullPath(f))) list.Add((f, true));
                }
                catch { }
            }
        }

        // 没有 bundle 才退回扫 *.assets（有些游戏把资源散着放）
        if (list.Count == 0)
        {
            foreach (var dir in dirs.Distinct())
            {
                try
                {
                    foreach (var f in Directory.EnumerateFiles(dir, "*.assets", SearchOption.AllDirectories))
                        if (seen.Add(Path.GetFullPath(f))) list.Add((f, false));
                }
                catch { }
            }
            // 桌面 Unity 把场景序列化在 *_Data/levelN（无扩展名）。只收严格的 level<数字>，不碰 config/资源旁的杂项。
            foreach (var dir in dirs.Distinct())
            {
                try
                {
                    foreach (var f in Directory.EnumerateFiles(dir, "level*", SearchOption.TopDirectoryOnly))
                    {
                        var fn = Path.GetFileName(f);
                        if (!System.Text.RegularExpressions.Regex.IsMatch(fn, @"^level\d+$")) continue;
                        if (seen.Add(Path.GetFullPath(f))) list.Add((f, false));
                    }
                }
                catch { }
            }
        }
        return list;
    }

    /// <summary>扫"u32 长度 + UTF-8"字符串（Unity 的 string 序列化格式）。<paramref name="sceneFile"/> 为 levelN 场景文件。</summary>
    private static void ScanBytes(byte[] data, string rel, ExtractionOptions options, ExtractionResult result,
        HashSet<string> seen, bool sceneFile)
    {
        var span = data.AsSpan();
        var strict = new UTF8Encoding(false, throwOnInvalidBytes: true);
        for (int i = 0; i + 4 <= span.Length; i++)
        {
            var len = BitConverter.ToUInt32(span[i..(i + 4)]);
            if (len < MinStringLength || len > MaxStringLength) continue;
            if (i + 4 + (int)len > span.Length) continue;

            string text;
            try { text = strict.GetString(span.Slice(i + 4, (int)len)); }
            catch (DecoderFallbackException) { continue; }
            if (text.IndexOf('\0') >= 0) continue;

            var knownUi = IsKnownUiLabel(text);
            if (!knownUi)
            {
                if (sceneFile)
                {
                    if (!LooksLikeSceneText(text)) continue;
                }
                else
                {
                    if (!LooksLikeProse(text) || LooksLikeUnityNoise(text)) continue;
                }
            }
            if (!TextFilter.ShouldTranslate(text, options)) continue;
            if (!seen.Add(text.Trim())) continue;

            result.Segments.Add(new Segment
            {
                Id = $"{rel}#{result.Segments.Count}",
                File = rel,
                Locator = result.Segments.Count.ToString(),
                Original = text,
                Kind = "message"
            });
            i += 3 + (int)len;
        }
    }

    private static string NormalizeUiLabel(string s)
    {
        var t = s.Trim().TrimEnd(':', '：', '.', '…', '!', '！', '?', '？', ' ');
        t = System.Text.RegularExpressions.Regex.Replace(t, @"\s+", " ").Trim();
        return t.ToLowerInvariant();
    }

    /// <summary>是否明确在按钮/菜单短标签白名单里（大小写不敏感、忽略结尾冒号/句点）。</summary>
    private static bool IsKnownUiLabel(string s)
    {
        if (s.Length > 48) return false;
        var raw = s.Trim();
        if (ShortUiLabels.Contains(NormalizeUiLabel(raw))) return true;
        // 选项按钮 / 存档槽 / 分辨率这类格式固定的 UI 文案（不要把任意带数字的短串都收进来）
        if (System.Text.RegularExpressions.Regex.IsMatch(raw, @"^(?:option|slot)\s+[A-Za-z0-9]$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            return true;
        if (System.Text.RegularExpressions.Regex.IsMatch(raw, @"^\d+\.\s*(?:empty|new|empty slot|no data)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            return true;
        if (System.Text.RegularExpressions.Regex.IsMatch(raw, @"^\d{3,4}\s*[x×]\s*\d{3,4}(?:\s*@\s*\d+\s*Hz)?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            return true;
        return false;
    }

    private static string CleanWord(string w)
        => w.Trim(' ', '.', ',', ';', ':', '!', '?', '(', ')', '[', ']', '{', '}', '"', '\'', '…', '-', '–', '—').ToLowerInvariant();

    /// <summary>TMP 富文本整段判定/场景文案判定时去掉 &lt;color&gt;&lt;size&gt;&lt;sprite&gt; 标签，只用于判自然语言；原文（key）仍保留标签。</summary>
    private static string StripRichTags(string s) => RichTagRegex.Replace(s, " ");

    /// <summary>Unity 引擎内部/资源路径/类型名/TMP·Shader 属性名，不是剧情。</summary>
    private static bool LooksLikeUnityNoise(string s)
    {
        if (IsKnownUiLabel(s)) return false;
        if (s.StartsWith("UnityEngine.") || s.StartsWith("UnityEditor.") || s.StartsWith("Assets/") ||
            s.StartsWith("Packages/") || s.StartsWith("Library/") || s.StartsWith("resources/") ||
            s.StartsWith("m_") || s.StartsWith("TextMeshPro/") || s.Contains(".cs") && s.Length < 40)
            return true;
        if (s.Contains("://") || s.Contains("\\")) return true;
        if (s.EndsWith("/", StringComparison.Ordinal) || s.Contains(", Assembly-", StringComparison.Ordinal)) return true;
        if (s.Contains(" SDF", StringComparison.Ordinal)) return true;   // LiberationSans SDF / Chelsea SDF Atlas…
        var split = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (split.Length <= 6 && (s.Contains("Atlas", StringComparison.Ordinal) || s.Contains("Material", StringComparison.Ordinal))) return true;
        // GUID / 16 进制串
        if (s.Length >= 32 && s.All(c => Uri.IsHexDigit(c))) return true;
        // 对象名里的短括号后缀："tile (g)" / "Text (TMP)" / "Info Text (1)"
        if (System.Text.RegularExpressions.Regex.IsMatch(s, @"\([^)]{1,4}\)")) return true;
        if (split.Length >= 1)
        {
            if (System.Text.RegularExpressions.Regex.IsMatch(split[0], @"^[A-Za-z]-")) return true;  // B-end turn / T-u …
            var low = split.Select(CleanWord).ToArray();
            var first = low[0];
            var endsPunct = s.TrimEnd().EndsWith('.') || s.TrimEnd().EndsWith('!') || s.TrimEnd().EndsWith('?') ||
                            s.TrimEnd().EndsWith('…') || s.TrimEnd().EndsWith(':') || s.TrimEnd().EndsWith('：');
            var hasFunction = low.Any(w => FunctionWords.Contains(w));
            // 点号拼接（Base Layer.switch view）只在没有句子线索时算噪声；网址/缩写（example.com / e.g.）留在句子里
            if (System.Text.RegularExpressions.Regex.IsMatch(s, @"[a-z]\.[a-z]") && !hasFunction && !endsPunct) return true;
            // Shader/资源路径名（Legacy Shaders/VertexLit / Particles/Standard Unlit）：只在短标题且无句子线索时过滤
            if (s.Contains('/') && !hasFunction && !endsPunct) return true;
            // 单字母对象名（b card b / F care / B - exit）仅在无句末标点时过滤；非首位独立大写字母是按键/等级提示
            // （Press X / Key Z / Plan B / Stage B / Sample B file），Press X to continue. / Plan B failed 等句子也保留
            if (!endsPunct)
            {
                for (var wi = 0; wi < split.Length; wi++)
                {
                    var rawWord = split[wi];
                    var cw = rawWord.Trim('.', ',', ';', ':', '!', '?', '"', '\'', '(', ')');
                    if (cw.Length != 1 || !char.IsLetter(cw[0])) continue;
                    if (cw[0] is 'I' or 'i' or 'A' or 'a') continue;
                    if (wi > 0 && char.IsUpper(cw[0])) continue;
                    return true;   // "B - exit" / "F care" / "b card b" / "r door"
                }
            }
            // Text cost / card Image / deck cards / score Text / guest chip …
            if (split.Length <= 6 && ControlPrefixes.Contains(first) && !hasFunction && !endsPunct) return true;
            // TMP fallback emoji 纹理名：Grinning face / Smiling face with smiling eyes / Face with tears of joy
            if ((first == "face" || first == "grinning" || first == "smiling") && split.Length <= 7 &&
                (s.Contains("face", StringComparison.OrdinalIgnoreCase) || s.Contains("joy", StringComparison.OrdinalIgnoreCase)))
                return true;
            // Face Color / Stencil Comparison / Scale X / Default Style Sheet / Bevel Offset …
            if (low.Length >= 2 && low.All(lw => lw.Length > 0 && (PropertyWords.Contains(lw) || ControlWords.Contains(lw) || FontWords.Contains(lw))))
                return true;
            var props = low.Count(lw => PropertyWords.Contains(lw));
            if (props >= 2 && !endsPunct) return true;
            // 标题式材质/字体/对象名：只收窄到含属性/控件/字体技术词的短标题串，不再把所有 TitleCase 短语当对象名（Attack Enemy 等保留）
            if (split.Length <= 6 && !hasFunction && !endsPunct &&
                split.All(t => t.Length > 0 && (char.IsUpper(t[0]) || char.IsDigit(t[0]))) &&
                low.Any(lw => lw.Length >= 2 && (PropertyWords.Contains(lw) || ControlWords.Contains(lw) || FontWords.Contains(lw) || ObjectNameWords.Contains(lw))))
                return true;
        }
        // 全大写常量 / 类型名（PureCamelCase 且无空格）；UI 白名单在上面已经放行
        if (!s.Any(char.IsWhiteSpace))
        {
            if (s.All(c => char.IsUpper(c) || char.IsDigit(c) || c == '_')) return true;
            var letters = s.Count(char.IsLetter);
            var upper = s.Count(char.IsUpper);
            if (letters >= 4 && upper >= 2 && s.Length <= 24 && letters == s.Length) return true;  // e.g. "MonoBehaviour"
            if (s.Contains('_')) return true;
        }
        return false;
    }

    /// <summary>
    /// levelN 场景/关卡序列化文件里的自然语言候选：TMP 富文本多行正文、多行纯文本、句子/帮助/提示、短 UI 白名单。
    /// 刻意不放开裸标识符、对象名、时长:说话人:台词 对话脚本（后者需按显示串解析，见报告）。
    /// </summary>
    private static bool LooksLikeSceneText(string s)
    {
        var raw = s.Trim();
        if (raw.Length < 2 || raw.Length > 2000) return false;
        if (IsKnownUiLabel(raw)) return true;
        if (raw.Contains("{0}") || raw.Contains("{1}") || raw.Contains("=>") || raw.Contains("::") || raw.Contains("://")) return false;
        if (raw[0] == '<' && raw.Contains('>'))
        {
            var plain = StripRichTags(raw);
            var lines = plain.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var joined = string.Join(" ", lines);
            var letters = joined.Count(char.IsLetter);
            if (letters < 16) return false;
            if (lines.Length >= 2 || joined.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 4)
                return !LooksLikeUnityNoise(raw);
            return false;
        }
        if (raw.Contains('\n') || raw.Contains('\r'))
        {
            var joined = string.Join(" ", raw.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            return joined.Count(char.IsLetter) >= 24 && !LooksLikeUnityNoise(raw);
        }
        if (!LooksLikeProse(raw) || LooksLikeUnityNoise(raw)) return false;
        var words = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var hasFunc = words.Any(w => FunctionWords.Contains(CleanWord(w)));
        var endsPunct = raw.TrimEnd().EndsWith('.') || raw.TrimEnd().EndsWith('!') || raw.TrimEnd().EndsWith('?') ||
                        raw.TrimEnd().EndsWith('…') || raw.TrimEnd().EndsWith(':') || raw.TrimEnd().EndsWith('：');
        var letters2 = raw.Count(char.IsLetter);
        // 短按键/等级提示（Press X / Key Z / Plan B / Stage B / Sample B file）：非首位独立大写字母是提示信号，不是对象名；
        // 不含 A（A 常是对象/选项后缀，如 Image monster A / Option A，避免回归噪声）
        if (letters2 >= 4 && words.Skip(1).Any(w => w.Length == 1 && w[0] is >= 'B' and <= 'Z')) return true;
        if (endsPunct && words.Length >= 3 && letters2 >= 12) return true;
        if (letters2 >= 20 && words.Length >= 4 && (hasFunc || endsPunct)) return true;
        if (endsPunct && words.Length >= 2 && letters2 >= 20) return true;
        if (letters2 >= 28 && hasFunc && words.Length >= 5) return true;
        return false;
    }

    /// <summary>
    /// 像自然语言。Unity 的二进制数据里"随便 4 个字节当长度"也能解出可打印串，
    /// 所以这里比 Godot 那边严得多：要么有 CJK，要么是"多个词 + 高字母占比 + 有元音"。
    /// TMP 富文本（以 &lt;color&gt;/&lt;size&gt;/&lt;sprite&gt; 开头）先剥标签再判定，原文保留标签供 XUnity 精确匹配。
    /// </summary>
    private static bool LooksLikeProse(string s)
    {
        if (s.Length < MinStringLength) return false;
        if (s.Contains('\uFFFD') || s.Contains('\u0000')) return false;
        var candidate = s;
        if (s[0] == '<')
        {
            candidate = System.Text.RegularExpressions.Regex.Replace(StripRichTags(s), @"[ \t]+", " ").Trim();
            if (candidate.Length < MinStringLength) return false;
        }
        if (!char.IsLetter(candidate[0]) && candidate[0] != '"' && candidate[0] != '\'' && candidate[0] != '[') return false;

        // 太长的字符重复（"NNNNNNN"）基本是压缩数据
        char prev = '\0';
        int run = 0;
        foreach (var c in candidate)
        {
            if (c == prev) { if (++run >= 4) return false; }
            else { run = 1; prev = c; }
        }

        var letters = candidate.Count(char.IsLetter);
        if (letters < 3) return false;
        if (letters < candidate.Length * 0.6) return false;

        // CJK：直接算文案
        if (candidate.Count(c => c >= '\u3040' && c <= '\u30ff' || c >= '\u4e00' && c <= '\u9fff') >= 2)
            return true;

        // 拉丁：至少两个词，且含元音（排除 "4HYbovxyyy" 这种）
        var words = candidate.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                     .Count(w => w.Count(char.IsLetter) >= 1);
        if (words < 2) return false;
        var hasVowel = candidate.Any(c => "aeiouAEIOU".Contains(c));
        if (!hasVowel) return false;
        // 大写占比过高（如 "BHYBOVXY"）不像句子；已知 UI 白名单在调用处已绕过
        var upper = candidate.Count(char.IsUpper);
        return upper <= letters * 0.6;
    }

    public PatchResult Apply(GameEntry game, TranslationProject project, PatchOptions options,
        IProgress<string>? progress, CancellationToken ct)
    {
        var result = new PatchResult();
        result.Warnings.Add("Unity 的写回还没实现：这次没有改动任何游戏文件。" +
                            "（改序列化资源要重算对象偏移，风险很高）");
        return result;
    }

    public string? FindSaveDirectory(GameEntry game) => null;

    // ───────────────────── IL2CPP 字符串字面量 ─────────────────────

    private const uint Il2CppMagic = 0xFAB11BAF;

    /// <summary>代码模板/调试串的特征，用来把 IL2CPP 字面量里的噪音挡掉。</summary>
    private static readonly string[] CodeMarkers =
    {
        "ToString(", "override ", "string[]", "data[\"", "public ", "private ", "protected ",
        "override", "#define", "UnityEngine.", "System.", "get_", "set_", "=>", "::",
        "static ", "virtual ", "class ", "struct ", "var ", "\t\t",
        // Unity 引擎/框架自己的报错和内部提示（实测占 IL2CPP 字面量的大头，不是游戏文案）
        "was not found", "cannot be", "not valid", "is not valid", "Corrupt ", "Invalid ",
        "invalid ", "Failed to", "failed to", "Unsupported ", "must be", "Unable to",
        "doesn't match", "does not match", "TryAdd", "not supported", "not registered",
        "is already", "was called", "IndexOutOfRange", "NullReference", "OutOfMemory"
    };

    /// <summary>
    /// 扫 IL2CPP 的 <c>global-metadata.dat</c>：所有字符串字面量都在这里
    /// （头 24 字节给出 stringLiteral 表偏移/条数与字面量数据区的偏移/大小，
    /// 每条是 <c>uint32 长度 + int32 数据索引</c>，长度包含结尾 NUL）。
    /// </summary>
    private static void ScanIl2CppLiterals(GameEntry game, ExtractionOptions options,
        ExtractionResult result, IProgress<string>? progress, CancellationToken ct)
    {
        foreach (var meta in FindMetadataFiles(game))
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(game.RootDir, meta).Replace('\\', '/');
            byte[] data;
            try { data = File.ReadAllBytes(meta); }
            catch (Exception ex) { result.Warnings.Add($"{rel}：{ex.Message}"); continue; }

            if (data.Length < 32 || BitConverter.ToUInt32(data, 0) != Il2CppMagic)
            {
                result.Warnings.Add($"{rel}：不是 IL2CPP 元数据（magic 不匹配），跳过。");
                continue;
            }

            int version = BitConverter.ToInt32(data, 4);
            int litOffset = BitConverter.ToInt32(data, 8);
            int litCount = BitConverter.ToInt32(data, 12);
            int dataOffset = BitConverter.ToInt32(data, 16);
            int dataSize = BitConverter.ToInt32(data, 20);
            if (litOffset <= 0 || litCount <= 0 || dataOffset <= 0 ||
                litOffset + (long)litCount * 8 > data.Length || dataOffset + (long)dataSize > data.Length)
            {
                result.Warnings.Add($"{rel}：元数据版本 v{version} 的字符串表越界，跳过。");
                continue;
            }

            int added = 0;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < litCount; i++)
            {
                if ((i & 0xFFF) == 0) ct.ThrowIfCancellationRequested();
                int baseIdx = litOffset + i * 8;
                int length = BitConverter.ToInt32(data, baseIdx);
                int dataIndex = BitConverter.ToInt32(data, baseIdx + 4);
                if (length <= 2 || length > MaxStringLength) continue;

                long start = (long)dataOffset + dataIndex;
                if (start < 0 || start + length - 1 > data.Length) continue;

                string text;
                try { text = Encoding.UTF8.GetString(data, (int)start, length - 1); }
                catch { continue; }

                if (!LooksLikeLiteral(text, options)) continue;
                if (!seen.Add(text)) continue;

                result.Segments.Add(new Segment
                {
                    Id = $"{rel}|lit{i}",
                    File = rel,
                    Locator = i.ToString(),
                    Original = text,
                    Kind = "runtime"      // 运行时字面量：只读，配合 XUnity 外挂生效
                });
                added++;
            }
            result.FilesScanned++;
            var msg = $"{rel}：IL2CPP 元数据 v{version}，{litCount:N0} 条字面量，收下 {added:N0} 条";
            result.Warnings.Add(msg);
            if (added > 0) progress?.Report(msg);
        }
    }

    /// <summary>
    /// 扫 Mono 构建的托管程序集（<c>*_Data/Managed/*.dll</c>）：C# 字符串字面量在 CLR 的 #US 堆里，
    /// 是 UTF-16LE。Unity Mono 的剧情/UI 文案基本都在这里；只读，不改 dll。
    /// </summary>
    private void ScanMonoAssemblies(GameEntry game, ExtractionOptions options,
        ExtractionResult result, IProgress<string>? progress, CancellationToken ct)
    {
        var dataDirs = new List<string>();
        try
        {
            dataDirs.AddRange(Directory.EnumerateDirectories(game.RootDir, "*_Data", SearchOption.TopDirectoryOnly));
        }
        catch { }
        foreach (var dataDir in dataDirs)
        {
            var managed = Path.Combine(dataDir, "Managed");
            if (!Directory.Exists(managed)) continue;
            // 只扫游戏自己的程序集。框架程序集（System.* / UnityEngine.* / Mono.* / mscorlib /
            // netstandard）里的字符串是 .NET 与引擎内部报错，扫进来全是噪音（实测 System.Data.dll 就有 794 条）。
            var dlls = new List<string>();
            try
            {
                foreach (var f in Directory.EnumerateFiles(managed, "*.dll", SearchOption.TopDirectoryOnly)
                             .OrderByDescending(x => new FileInfo(x).Length))
                {
                    var fn = Path.GetFileName(f);
                    if (!fn.StartsWith("Assembly-CSharp", StringComparison.OrdinalIgnoreCase) &&
                        !fn.StartsWith("Assembly-CSharp-firstpass", StringComparison.OrdinalIgnoreCase))
                        continue;
                    dlls.Add(f);
                }
            }
            catch { continue; }
            if (dlls.Count == 0) continue;

            foreach (var dll in dlls.Take(8))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var size = new FileInfo(dll).Length;
                    if (size <= 0 || size > 64L * 1024 * 1024) continue;
                    var bytes = File.ReadAllBytes(dll);
                    var already = new HashSet<string>(StringComparer.Ordinal);
                    int before = result.Segments.Count;
                    ScanUtf16Strings(bytes, "mono|" + Path.GetFileName(dll), options, result, already);
                    result.FilesScanned++;
                    var added = result.Segments.Count - before;
                    if (added > 0) progress?.Report($"{Path.GetFileName(dll)}：{added} 条");
                }
                catch (Exception ex)
                {
                    result.Warnings.Add($"{Path.GetFileName(dll)}：{ex.Message}");
                }
            }
        }
    }

    /// <summary>在字节流里找 UTF-16LE 可读字符串（可打印 ASCII + \0 交替）——即 C# 字符串字面量。</summary>
    private void ScanUtf16Strings(byte[] data, string rel, ExtractionOptions options,
        ExtractionResult result, HashSet<string> seen)
    {
        var sb = new System.Text.StringBuilder(256);
        var start = -1;
        for (var i = 0; i + 1 < data.Length; i += 2)
        {
            var lo = data[i];
            var hi = data[i + 1];
            var ok = hi == 0 && (lo == '\t' || lo == '\r' || lo == '\n' || (lo >= 0x20 && lo != 0x7F));
            if (ok)
            {
                if (start < 0) start = i;
                sb.Append((char)lo);
                continue;
            }
            if (start >= 0)
            {
                FlushMonoString(sb.ToString(), rel, start, options, result, seen);
                sb.Clear();
                start = -1;
            }
        }
        if (start >= 0) FlushMonoString(sb.ToString(), rel, start, options, result, seen);
    }

    private void FlushMonoString(string raw, string rel, int offset, ExtractionOptions options,
        ExtractionResult result, HashSet<string> seen)
    {
        var text = raw.Trim('\r', '\n', '\t', ' ');
        if (text.Length < 2 || text.Length > 400) return;
        if (!IsKnownUiLabel(text) && text.Length < 8) return;
        if (!LooksLikeMonoDialogue(text, options)) return;
        if (!seen.Add(text)) return;
        result.Segments.Add(new Segment
        {
            Id = $"{rel}#{result.Segments.Count}",
            File = rel,
            Locator = "us" + offset.ToString("x") + ":" + text.Length,
            Original = text,
            Kind = "message"
        });
    }

    /// <summary>是否为"给人看"的文案：过滤类型名/路径/键名/代码/技术名。</summary>
    private static bool LooksLikeMonoDialogue(string text, ExtractionOptions options)
    {
        // 短 UI 标签（Quit/Continue/New Game/Settings…）在 C# 字面量里也常见；只对明确白名单放开短/全大写限制。
        if (IsKnownUiLabel(text)) return TextFilter.ShouldTranslate(text, options);
        if (text.Contains('/') && !text.Contains(' ')) return false;
        if (text.Contains('\\') || text.Contains("::") || text.Contains("=>")) return false;
        // 日志/异常模板："{0} is not registered"、"ObjectPool: {0} object pooled" 这类不是剧情
        if (text.Contains('{') || text.Contains('`')) return false;
        if (text.Contains("Failed to") || text.Contains("is not ") || text.Contains("could not") ||
            text.Contains("cannot be") || text.Contains("Exception") || text.Contains("null")) return false;
        if (text.StartsWith("UnityEngine") || text.StartsWith("System.") || text.StartsWith("Unity.")) return false;
        if (text.Contains('_') && !text.Contains(' ')) return false;
        if (System.Text.RegularExpressions.Regex.IsMatch(text, @"^[A-Za-z0-9_.\-]+$")) return false;
        if (!TextFilter.ShouldTranslate(text, options)) return false;
        var t = text.Trim();
        if (TextFilter.ContainsCjk(t)) return t.Length >= 2;
        if (t.Length < 12) return false;
        // 语言名清单（"Afrikaans (South Africa)" / "Serbian (Cyrillic) (Serbia and Montenegro)"）
        // ——这是 I18N 表，不是剧情
        if (t.EndsWith(')') && t.Contains(" (")) return false;
        // 框架/资源层报错
        foreach (var noise in new[] { "shader", "Shader", "Naninovel/", "resource not found", "script name",
                                      "already exists", "not initialized", "never pooled" })
            if (t.Contains(noise, StringComparison.Ordinal)) return false;
        // 要求"多词短语"或"像一句话"，挡掉 Mouse ScrollWheel / Converter for resource of type 这类技术串
        var words = t.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        var sentence = t[^1] is '.' or '!' or '?' or '…';
        return words >= 3 || (sentence && t.Length >= 30);
    }


    /// <summary>要不要收这条字面量：过滤代码模板、符号、路径、以及不是"给人看"的串。</summary>
    private static bool LooksLikeLiteral(string text, ExtractionOptions options)
    {
        if (text.Length < 3) return false;
        if (text[0] == '\t') return false;                       // 缩进 = 代码片段
        if (text.StartsWith("//") || text.StartsWith("/*")) return false;
        if (text.Contains("{0}") && text.Contains(" = ")) return false;
        foreach (var marker in CodeMarkers)
            if (text.Contains(marker, StringComparison.Ordinal)) return false;

        foreach (var ch in text)
            if (ch < 0x20 && ch != '\n' && ch != '\r') return false;

        if (!TextFilter.ShouldTranslate(text, options)) return false;

        // 「一个词」的碎片（Famil / AnyUr / BufferLis）几乎都是被截断的类型名，不是文案：
        // 要么是带空格的短语，要么像完整句子（以标点结尾），要么含 CJK。
        var trimmed = text.Trim();
        if (TextFilter.ContainsCjk(trimmed)) return trimmed.Length >= 2;
        if (trimmed.Length < 8) return false;
        var hasSpace = trimmed.Contains(' ');
        var endsLikeSentence = trimmed[^1] is '.' or '!' or '?' or ':' or '…' or '。' or '！' or '？';
        return hasSpace || endsLikeSentence;
    }

    private static IEnumerable<string> FindMetadataFiles(GameEntry game)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IEnumerable<string> found = Array.Empty<string>();
        try
        {
            found = Directory.EnumerateFiles(game.RootDir, "global-metadata.dat", SearchOption.AllDirectories);
        }
        catch { }
        foreach (var f in found)
            if (seen.Add(f)) yield return f;
    }
}
