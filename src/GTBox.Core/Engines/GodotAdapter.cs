using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using GTBox.Core.Models;
using GTBox.Core.Saves;

namespace GTBox.Core.Engines;

/// <summary>
/// 运行时 i18n 读取方式探测结果（只读扫描 PCK 目录 + 解压 .gdc 里出现的加载器/内置英文标记）。
/// 2026-12-21 Going Flat 实证：PCK 内没有 .translation；游戏自研 core/loc.gdc 直接读
/// <c>res://i18n/%s.json</c>，且 export_selftest.gdc 标注 <c>English=built-in</c> —— 英文界面
/// 由编译脚本内置，运行时不会用 i18n/en.json 显示英文；写 en.json 属于“写入成功但不生效”。
/// </summary>
public sealed class GodotI18nRuntime
{
    public bool HasJsonTables { get; set; }
    public bool CustomJsonLoader { get; set; }
    public bool EnglishBuiltin { get; set; }
    public List<string> CompiledTranslations { get; } = new();
    public bool HasCompiledTranslations => CompiledTranslations.Count > 0;
    /// <summary>标准 Godot 编译表存在且未发现自读 JSON 的加载器：纯文本写 JSON 不会生效。</summary>
    public bool CompiledOnly => HasCompiledTranslations && !CustomJsonLoader;
    /// <summary>英文是内置文案（不读 i18n/en.json），源表就地替换无效。</summary>
    public bool EnglishTableIneffective => CustomJsonLoader && EnglishBuiltin;
}

/// <summary>
/// Godot 写回覆盖统计（2026-12-22）：让「已填译文 N 条 / 实际写入 M 条 / 跳过未匹配 K 条」可对账。
/// 以前安全文本模式只报告改了哪些文件，Mobhent 已译 8693 实际只写 7987（少 706）在日志里完全看不出来；
/// 同时把非白名单的 .tscn/.tres（文本场景/资源，需 Godot 资源系统重建）与
/// 二进制 .gdc/.scn/.res 分开按扩展名计数，不再统称「二进制资源」。
/// </summary>
public sealed class GodotPatchStats
{
    /// <summary>未排除且已填译文的总数（HasTranslation；含中文空白与与原文相同的条目）。</summary>
    public int FilledTotal { get; set; }
    /// <summary>已填译文但被 Excluded 排除的条数（不写入，也不计入 FilledTotal）。</summary>
    public int ExcludedFilled { get; set; }
    /// <summary>ExcludedFilled 中属于非安全白名单 pck 条目的数量。</summary>
    public int ExcludedUnsafeFilled { get; set; }
    /// <summary>译文与原文相同、无需写入的条数。</summary>
    public int SameAsOriginal { get; set; }
    /// <summary>File 既不是 pck| 也不是 i18n/ 的已填译文条数（写回器不处理）。</summary>
    public int NonPckFilled { get; set; }
    /// <summary>实际写入（进入本次成功落盘结果）的译文条数，与 PatchResult.ValuesChanged 对账。</summary>
    public int Written { get; set; }
    /// <summary>补丁文件是否已成功原子替换落盘（false 时 Build 不得报告成功）。</summary>
    public bool Committed { get; set; }
    public int I18nFilled { get; set; }
    public int I18nWritten { get; set; }
    /// <summary>项目全部条目的扩展名分布（pck| 条目取 ".ext"；i18n 表为 "i18n/*.json"；其它为 "非pck"）。</summary>
    public SortedDictionary<string, int> AllByExt { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>未排除且已填译文的扩展名分布。</summary>
    public SortedDictionary<string, int> FilledByExt { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>实际写入的扩展名分布。</summary>
    public SortedDictionary<string, int> WrittenByExt { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>已填但未写入的原因 → 条数。</summary>
    public SortedDictionary<string, int> UnwrittenByReason { get; } = new(StringComparer.Ordinal);
    /// <summary>非安全白名单的 pck 条目：全部条数（含未翻译）按扩展名。</summary>
    public SortedDictionary<string, int> UnsafeAllByExt { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>非安全白名单的 pck 条目：未排除且已填译文条数按扩展名。</summary>
    public SortedDictionary<string, int> UnsafeFilledByExt { get; } = new(StringComparer.OrdinalIgnoreCase);

    public void AddReason(string reason, int count = 1)
    {
        if (count <= 0) return;
        UnwrittenByReason.TryGetValue(reason, out var n);
        UnwrittenByReason[reason] = n + count;
    }

    public void AddWritten(string extLabel, int count)
    {
        if (count <= 0) return;
        WrittenByExt.TryGetValue(extLabel, out var n);
        WrittenByExt[extLabel] = n + count;
    }
}

/// <summary>
/// Godot 游戏：读 <c>*.pck</c> 或 exe 末尾内嵌的 pck，**可写回**（重打包 pck；内嵌 pck 会整体重写 exe，写前备份）。
///
/// 文本来源：
/// <list type="bullet">
/// <item><c>.json</c> / <c>.csv</c> / <c>.txt</c>：按结构提取（JSON 只取值，CSV/TXT 按行）</item>
/// <item><c>.tscn</c> / <c>.tres</c>：只取引号里的字符串</item>
/// <item><c>.scn</c> / <c>.res</c> / <c>.gdc</c>：二进制资源，字符串是 <c>uint32 长度 + UTF-8</c>，按这个结构扫</item>
/// <item><c>i18n/&lt;语言&gt;.json</c>：挑**源语言**那张表当原文（v1.84.16 起按 --from 选；
///       旧行为是硬编码 en→ja→jp→ru→ko）；非源语言的表跳过，避免把译文当原文</item>
/// </list>
///
/// 写回：
/// - 文本条目（.json/.csv/.txt/PO 与 i18n 表）可重打包；
/// - <c>.scn/.res/.gdc</c> 只能**定长替换**（译文不能比原文长，超长会跳过并提示）；
/// - 另有「覆盖包」注入路线（<see cref="GodotOverlay"/>）：生成 <c>gtbox_overlay.pck</c> 用
///   <c>--main-pack</c> 启动，不改原文件；仅适用于导出时允许路径覆盖的构建。
/// </summary>
public sealed class GodotAdapter : IEngineAdapter
{
    private const long MaxEntryBytes = 32L * 1024 * 1024;
    private const int MinStringLength = 4;
    private const int MaxStringLength = 2000;

    public string Id => "godot";
    public string DisplayName => "Godot";
    public bool CanExtract => true;
    /// <summary>只对"文本条目"（json/csv/txt/tscn/tres）可写；.scn/.res 仍只读。</summary>
    public bool CanPatch => true;

    private static readonly string[] BinaryExt = { ".scn", ".res", ".gdc" };
    private static readonly string[] TextExt = { ".tx", ".tscn", ".tres", ".csv", ".json", ".txt" };

    /// <summary>
    /// 「安全文本」条目：只做纯文本改写（重写 JSON/CSV/TXT/PO 等，不需要重建资源/字节码），
    /// 不碰 <c>.gdc/.scn/.res</c> 这类二进制资源。安全副本补丁（<see cref="GodotRunCopy"/>）只用这些。
    /// </summary>
    private static readonly HashSet<string> SafeTextExt = new(StringComparer.OrdinalIgnoreCase)
    {
        ".json", ".csv", ".txt", ".tsv", ".po", ".pot"
    };

    /// <summary>这个 pck 条目是否属于「只改文本、不重建二进制」的安全集合。</summary>
    public static bool IsSafeTextEntry(string entryPath)
        => SafeTextExt.Contains(Ext(entryPath ?? ""));

    /// <summary>
    /// 只读探测运行时 i18n：统计 .translation 编译表，解压脚本查找自读 JSON 加载器与
    /// “English=built-in”标记。用于避免把无效的 en.json 写入当成功（Going Flat 4.4.1 实证）。
    /// </summary>
    public static GodotI18nRuntime InspectI18nRuntime(GodotPck pck)
    {
        var info = new GodotI18nRuntime();
        foreach (var e in pck.Entries)
        {
            var p = e.Path.Replace('\\', '/').TrimStart('/');
            if (p.StartsWith("res://", StringComparison.OrdinalIgnoreCase)) p = p[6..];
            var low = p.ToLowerInvariant();
            if (low.EndsWith(".translation") || low.EndsWith(".translation.remap"))
                info.CompiledTranslations.Add(p);
            if (low.StartsWith("i18n/") && low.EndsWith(".json"))
                info.HasJsonTables = true;
        }
        foreach (var e in pck.Entries)
        {
            var p = e.Path.Replace('\\', '/').TrimStart('/');
            if (p.StartsWith("res://", StringComparison.OrdinalIgnoreCase)) p = p[6..];
            var ext = Ext(p);
            if (ext is not (".gdc" or ".gd")) continue;
            if (e.Size == 0 || e.Size > 4L * 1024 * 1024) continue;   // 脚本不应这么大；跳过异常巨型条目
            if (p.StartsWith(".godot/", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                var raw = e.Data.Length > 0 ? e.Data : pck.ReadData(e);
                if (ext == ".gdc" && GodotScriptBin.TryUnwrap(raw, out var plain, out _)) raw = plain;
                var text = Encoding.Latin1.GetString(raw);
                if (text.Contains("res://i18n/%s.json", StringComparison.OrdinalIgnoreCase) ||
                    (text.Contains("res://i18n/", StringComparison.OrdinalIgnoreCase) &&
                     text.Contains("Invalid translation file", StringComparison.OrdinalIgnoreCase)))
                    info.CustomJsonLoader = true;
                if (text.Contains("English=built-in", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("English=builtin", StringComparison.OrdinalIgnoreCase) ||
                    text.Contains("English=built in", StringComparison.OrdinalIgnoreCase))
                    info.EnglishBuiltin = true;
            }
            catch { }
        }
        return info;
    }

    /// <summary>找 pck：根目录的 *.pck，或者主 exe 里内嵌的。</summary>
    public static (GodotPck pck, string source)? FindPack(GameEntry game, out string? error)
    {
        error = null;
        var candidates = new List<string>();
        try
        {
            // P1-A（H-3）：gtbox_overlay.pck 是 GTBox 自己生成的覆盖包（内容是已替换过译文的副本）。
            // 它出现在 RootDir 顶层后，绝不能再被当成“原始游戏包”：否则第二次 Prepare/Launch 会以
            // 覆盖包为源（ValuesChanged==0 → 构建失败丢 overlay），Extract 也会把已汉化内容当原文。
            candidates.AddRange(Directory.EnumerateFiles(game.RootDir, "*.pck", SearchOption.TopDirectoryOnly)
                .Where(p => !GodotOverlay.IsGeneratedOverlayPath(p)));
        }
        catch { }

        var exeDirs = new List<string>();
        if (!string.IsNullOrEmpty(game.ExePath))
        {
            if (File.Exists(game.ExePath)) candidates.Add(game.ExePath);
            var d = Path.GetDirectoryName(game.ExePath);
            if (!string.IsNullOrEmpty(d) && Directory.Exists(d)) exeDirs.Add(d);
        }
        if (exeDirs.Count == 0) exeDirs.Add(game.RootDir);
        foreach (var d in exeDirs)
        {
            try
            {
                foreach (var exe in Directory.EnumerateFiles(d, "*.exe", SearchOption.TopDirectoryOnly))
                    if (!candidates.Contains(exe)) candidates.Add(exe);
            }
            catch { }
        }

        foreach (var path in candidates)
        {
            try { return (GodotPck.Read(path), path); }
            catch (Exception ex)
            {
                // 记住第一个"有意义"的原因（比如文件表加密），别只吞掉
                if (string.IsNullOrWhiteSpace(error) || error!.Contains("没找到", StringComparison.Ordinal))
                    error = $"{Path.GetFileName(path)}：{ex.Message}";
            }
        }
        return null;
    }

    private static readonly HashSet<string> LangDirs = new(StringComparer.OrdinalIgnoreCase)
    {
        "i18n", "lang", "langs", "locale", "locales", "localization", "translations",
        "de", "fr", "es", "pt", "pt_br", "pt-br", "ru", "ja", "jp", "zh", "zh_cn", "zh-cn",
        "zh_tw", "zh-tw", "ko", "kr", "it", "pl", "tr", "nl", "cs", "uk", "vi", "th", "id", "ar"
    };

    /// <summary>路径里有没有语言目录（多语言资源目录，里面通常不是原文）。</summary>
    private static bool InLangDir(string path)
    {
        var parts = path.Replace('\\', '/').Split('/');
        // 最后一段是文件名，只看目录部分；最外层如果是 de.json 这种语言文件也跳过
        for (int i = 0; i < parts.Length - 1; i++)
            if (LangDirs.Contains(parts[i])) return true;
        var name = parts[^1];
        var stem = name.Contains('.') ? name[..name.LastIndexOf('.')] : name;
        return LangDirs.Contains(stem);
    }

    private static bool IsI18n(string path)
        => path.StartsWith("i18n/", StringComparison.OrdinalIgnoreCase) ||
           path.Contains("/i18n/", StringComparison.OrdinalIgnoreCase) ||
           path.EndsWith(".translation", StringComparison.OrdinalIgnoreCase);

    public ExtractionResult Extract(GameEntry game, ExtractionOptions options,
        IProgress<string>? progress, CancellationToken ct)
    {
        var result = new ExtractionResult();
        var found = FindPack(game, out var packError);
        if (found is null)
        {
            if (!string.IsNullOrWhiteSpace(packError))
                result.Warnings.Add("⚠ 找到了 Godot 数据包，但读不了：" + packError);
            else
                result.Warnings.Add("没找到可读的 .pck。常见原因：① 单 exe 游戏的 pck 嵌在末尾但读不出来 " +
                                    "② 文件表被加密（作者导出时用了加密密钥，没有密钥谁也读不了）③ 文件损坏。");
            result.Summary = "没有可读的 Godot 数据包";
            return result;
        }

        var (pck, source) = found.Value;
        var all = pck.Entries.ToList();
        var targets = all
            .Where(e => !IsI18n(e.Path) && !InLangDir(e.Path))
            .Where(e => BinaryExt.Contains(Ext(e.Path)) || TextExt.Contains(Ext(e.Path)))
            .ToList();
        var skippedI18n = all.Count(e => IsI18n(e.Path) || InLangDir(e.Path));
        var binaryCount = targets.Count(e => BinaryExt.Contains(Ext(e.Path)));

        foreach (var entry in targets)
        {
            ct.ThrowIfCancellationRequested();
            if (entry.Size == 0 || entry.Size > MaxEntryBytes) continue;
            var rel = "pck|" + entry.Path.TrimStart('/');
            try
            {
                var bytes = pck.ReadData(entry);
                int before = result.Segments.Count;
                var ext = Ext(entry.Path);
                if (BinaryExt.Contains(ext))
                {
                    // Godot 4.4+ 的 .gdc 可能是 zstd 压缩：解压后再扫，定位符用 z 前缀区分
                    if (ext == ".gdc" && GodotScriptBin.TryUnwrap(bytes, out var plainGdc, out _))
                        ScanBinaryStrings(plainGdc, rel, options, result, false, "z");
                    else
                        ScanBinaryStrings(bytes, rel, options, result, ext == ".scn");
                }
                else if (ext == ".json") ScanJson(bytes, rel, options, result);
                else if (ext is ".tscn" or ".tres") ScanQuoted(bytes, rel, options, result);
                else ScanLines(bytes, rel, options, result);
                result.FilesScanned++;
                var added = result.Segments.Count - before;
                if (added > 0) progress?.Report($"{entry.Path}：{added} 条");
            }
            catch (Exception ex)
            {
                result.Warnings.Add($"{entry.Path}：{ex.Message}");
            }
        }

        // i18n/<locale>.json 是 Godot 官方的译文覆盖层（扁平 {"<原文哈希>": "译文"}）。
        // 以前一律跳过（怕把译文当原文），但对这类游戏它**就是**文案本体，所以单独按"源语言"提取。
        // 2026-12-21：先探测运行时读取方式。标准 Godot 编译 .translation 时源 JSON 只是导入材料，
        // 纯文本写回永远不生效 —— 不提取、不假装能翻；只对自读 res://i18n/*.json 的游戏放行。
        var i18nRuntime = InspectI18nRuntime(pck);
        int i18nCount = 0;
        if (i18nRuntime.CompiledOnly)
        {
            result.Warnings.Add($"检测到标准 Godot 编译翻译表（{i18nRuntime.CompiledTranslations.Count} 个 .translation/.remap）：" +
                                "运行时读取编译后的翻译资源，i18n/*.json 源表只用于导入，纯文本回写不会在游戏生效；" +
                                "标准 Godot 编译 i18n 纯文本安全副本不可用，已跳过 i18n 表提取（需原生桥/重新编译方案）。");
        }
        else
        {
            i18nCount = ExtractI18nTables(pck, options, result, progress, ct);
            if (i18nRuntime.EnglishTableIneffective && i18nCount > 0)
                result.Warnings.Add("检测到该游戏英文为内置文案（脚本含 English=built-in，并自读 res://i18n/*.json）：" +
                                    "运行时不会用 i18n/en.json 作为英文界面；安全副本会改写入目标语言表（如 i18n/zh_CN.json），" +
                                    "英文界面保持原文，需在游戏内 Settings → Language 选择目标语言后才会读取该表（不会自动切换；请切换后核对画面）。");
        }

        result.Warnings.Add($"pck 来源：{Path.GetFileName(source)}" + (pck.IsEmbedded ? "（exe 内嵌）" : "") +
                            $"，Godot {pck.GodotVersion}，pck v{pck.FormatVersion}；" +
                            $"扫了 {binaryCount} 个二进制资源 + {targets.Count - binaryCount} 个文本文件" +
                            (skippedI18n > 0 ? $"，其中 i18n 译文表单独处理（收下 {i18nCount} 条）" : "") + "。");
        if (result.Segments.Count == 0)
            result.Warnings.Add("这个包里没找到可翻译的文案：资源里大多是类名/资源名（AbilityData、Texture2D…），" +
                                "剧情可能在代码里生成，或者在加密的文件里。");
        result.Warnings.Add("Godot 写回：文本条目（.json/.csv/.txt/PO）与 i18n 语言表可重打包；" +
                            ".scn/.res 只能定长替换（译文不能比原文长）；内嵌在 exe 里的 pck 会整体重写 exe（写前自动备份）。");

        result.Summary = $"扫描 {result.FilesScanned} 个资源（pck 内共 {pck.Entries.Count} 个文件），提取 {result.Segments.Count} 条";
        Log.Info(result.Summary);
        return result;
    }

    private static string Ext(string path) => Path.GetExtension(path).ToLowerInvariant();

    /// <summary>
    /// 从 <c>i18n/&lt;locale&gt;.json</c> 提取"源语言"文本。
    ///
    /// Godot 官方 i18n 是扁平字典 <c>{"&lt;原文哈希&gt;": "译文"}</c>，各语言同键。
    /// 以前这些表被整体跳过（怕把译文当原文）；但对这类游戏**表就是文案本体**，
    /// 所以挑一个源语言表（优先 en / ja），把它的 value 当原文收进来。
    /// 回写时按同样的键生成目标语言的表即可（见 Apply）。
    /// </summary>
    /// <summary>
    /// 从一堆语言表里挑"原文那张"：优先 sourceLang（来自 --from），再按常见原文语言兜底。
    /// 都不匹配就返回 null（宁可不提，也不把译文当原文翻二次）。
    /// </summary>
    internal static string? PickI18nSource(IEnumerable<string> keys, string? sourceLang)
    {
        var list = keys.ToList();
        static string Primary(string s)
        {
            var norm = s.Replace('-', '_');
            var cut = norm.IndexOf('_');
            return (cut < 0 ? norm : norm[..cut]).ToLowerInvariant();
        }
        if (!string.IsNullOrWhiteSpace(sourceLang))
        {
            var want = Primary(sourceLang!);
            var exact = list.FirstOrDefault(k => string.Equals(k, sourceLang, StringComparison.OrdinalIgnoreCase))
                        ?? list.FirstOrDefault(k => string.Equals(Primary(k), want, StringComparison.Ordinal));
            if (exact is not null) return exact;
        }
        foreach (var lang in new[] { "en", "ja", "jp", "ru", "ko" })
        {
            var hit = list.FirstOrDefault(k => Primary(k) == lang);
            if (hit is not null) return hit;
        }
        return null;
    }


    private static int ExtractI18nTables(GodotPck pck, ExtractionOptions options,
        ExtractionResult result, IProgress<string>? progress, CancellationToken ct)
    {
        var files = pck.Entries.Where(e =>
        {
            var p = e.Path.Replace('\\', '/').TrimStart('/');
            return p.StartsWith("i18n/", StringComparison.OrdinalIgnoreCase) &&
                   p.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
        }).ToList();
        if (files.Count == 0) return 0;

        var dicts = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in files)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var name = Path.GetFileNameWithoutExtension(f.Path.Replace('\\', '/'));
                var bytes = pck.ReadData(f);
                if (JsonNode.Parse(bytes) is not JsonObject obj) continue;
                var map = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var kv in obj)
                    if (kv.Value is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrEmpty(s))
                        map[kv.Key] = s;
                if (map.Count > 0) dicts[name] = map;
            }
            catch { }
        }
        if (dicts.Count == 0) return 0;

        // 源语言：先认 --from（options.SourceLang），再退回"像原文语言"的常见顺序。
        // 绝不退化成"键最多的那个"——只有 zh 表时那是译文，当原文提会翻出二次翻译。
        var src = PickI18nSource(dicts.Keys, options.SourceLang);
        if (src is null)
        {
            progress?.Report($"i18n 里没有可当原文的语言表（只有 {string.Join(", ", dicts.Keys)}）；" +
                             $"可用 --from <语言> 指定，例如 --from {string.Join(" / ", dicts.Keys.Take(3))}");
            return 0;
        }

        var rel = $"i18n/{src}.json";
        int added = 0;
        foreach (var kv in dicts[src])
        {
            if (!TextFilter.ShouldTranslate(kv.Value, options)) continue;
            result.Segments.Add(new Segment
            {
                Id = $"{rel}#{kv.Key}",
                File = rel,
                Locator = kv.Key,
                Original = kv.Value,
                Kind = "message"
            });
            added++;
        }
        result.FilesScanned++;
        progress?.Report($"{rel}：收下 {added} 条（源语言 {src}，包内共 {dicts.Count} 个语言表）");
        return added;
    }

    private static void Add(ExtractionResult result, string rel, string locator, string text, string kind)
        => result.Segments.Add(new Segment
        {
            Id = $"{rel}#{result.Segments.Count}",
            File = rel,
            Locator = locator,
            Original = text,
            Kind = kind
        });

    /// <summary>JSON：只取字符串值（键名只在"像标题"时才收）。</summary>
    private static void ScanJson(byte[] data, string rel, ExtractionOptions options, ExtractionResult result)
    {
        var text = Encoding.UTF8.GetString(data);
        if (text.Contains('\uFFFD')) return;
        JsonNode? root;
        try { root = JsonNode.Parse(text); } catch { ScanLines(data, rel, options, result); return; }
        Walk(root, rel, options, result);
    }

    private static void Walk(JsonNode? node, string rel, ExtractionOptions options, ExtractionResult result)
    {
        switch (node)
        {
            case JsonValue v:
                if (v.GetValueKind() != JsonValueKind.String) return;
                var s = v.GetValue<string>();
                if (!LooksLikeProse(s) || !TextFilter.ShouldTranslate(s, options)) return;
                Add(result, rel, result.Segments.Count.ToString(), s, "message");
                break;
            case JsonArray arr:
                foreach (var item in arr) Walk(item, rel, options, result);
                break;
            case JsonObject obj:
                foreach (var (key, value) in obj)
                {
                    if (key.Length is > 2 and < 60 && key.Contains(' ') && !key.Contains('_') &&
                        LooksLikeProse(key) && TextFilter.ShouldTranslate(key, options))
                        Add(result, rel, result.Segments.Count.ToString(), key, "other");
                    Walk(value, rel, options, result);
                }
                break;
        }
    }

    private static readonly Regex Quoted = new("\"((?:[^\"\\\\]|\\\\.){4,600})\"", RegexOptions.Compiled);

    /// <summary>.tscn/.tres：只取引号里的字符串。</summary>
    private static void ScanQuoted(byte[] data, string rel, ExtractionOptions options, ExtractionResult result)
    {
        var text = Encoding.UTF8.GetString(data);
        if (text.Contains('\uFFFD')) return;
        foreach (Match m in Quoted.Matches(text))
        {
            var s = m.Groups[1].Value;
            if (s.Contains("://") || s.StartsWith("uid:")) continue;
            if (!LooksLikeProse(s) || !TextFilter.ShouldTranslate(s, options)) continue;
            Add(result, rel, result.Segments.Count.ToString(), s, "message");
        }
    }

    /// <summary>.csv/.txt：按行。</summary>
    private static void ScanLines(byte[] data, string rel, ExtractionOptions options, ExtractionResult result)
    {
        var text = Encoding.UTF8.GetString(data);
        if (text.Contains('\uFFFD')) return;
        var lines = text.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            var t = lines[i].Trim().Trim('"', ',');
            if (!LooksLikeProse(t) || !TextFilter.ShouldTranslate(t, options)) continue;
            Add(result, rel, (i + 1).ToString(), t, "other");
        }
    }

    /// <summary>
    /// 二进制资源：字符串是 <c>uint32 长度 + UTF-8 字节</c>。只收严格 UTF-8、
    /// 且有"句子特征"的（有空格 / 有 CJK / 首字母大写且够长）。
    /// </summary>
    private static void ScanBinaryStrings(byte[] data, string rel, ExtractionOptions options,
        ExtractionResult result, bool strictScene, string prefix = "o")
    {
        var span = data.AsSpan();
        var strict = new UTF8Encoding(false, throwOnInvalidBytes: true);
        for (int i = 0; i + 4 <= span.Length; i++)
        {
            var len = BitConverter.ToUInt32(span[i..(i + 4)]);
            if (len < MinStringLength || len > MaxStringLength) continue;
            if (i + 4 + (int)len > span.Length) continue;

            string text;
            try { text = strict.GetString(span.Slice(i + 4, (int)len)).TrimEnd('\0'); }
            catch (DecoderFallbackException) { continue; }
            if (text.Length < MinStringLength) continue;

            if (!LooksLikeDialogue(text) || !TextFilter.ShouldTranslate(text, options)) continue;
            // .scn 里大量是骨骼/节点名（"Forearm - Right"、"IK Joint"）：只认像句子的
            if (strictScene && !LooksLikeSceneDialogue(text)) continue;
            // Locator 记成 "o<偏移>:<字节长度>"，写回时用它在原位定长替换
            Add(result, rel, $"{prefix}{i + 4}:{len}", text, "message");
            i += 3 + (int)len;
        }
    }

    /// <summary>.scn 里只认句子：有 CJK / 以句末标点结尾 / 够长且空格多。</summary>
    private static bool LooksLikeSceneDialogue(string s)
    {
        if (TextFilter.ContainsCjk(s)) return true;
        // "Shadow - Hand - Left" 这类骨骼/节点名：每个词都大写、用 " - " 连接
        var words = s.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                     .Where(w => w != "-").ToArray();
        if (words.Length >= 3 && s.Contains(" - ") &&
            words.Count(w => w.Length > 0 && char.IsUpper(w[0])) >= words.Length - 1) return false;
        if (s.EndsWith('.') || s.EndsWith('!') || s.EndsWith('?') || s.EndsWith('…') ||
            s.EndsWith('。') || s.EndsWith('！') || s.EndsWith('？')) return true;
        var spaces = s.Count(char.IsWhiteSpace);
        return s.Length >= 20 && spaces >= 3;
    }

    /// <summary>
    /// 二进制资源里只认"明显是文案"的：有空格 / 有 CJK / 以句末标点结尾。
    /// Godot 资源里大量是类名（AbilityData、Texture2D、Script），它们也符合"首字母大写"，
    /// 不能算句子，否则提取结果全是噪声。
    /// </summary>
    private static bool LooksLikeDialogue(string s)
    {
        if (!LooksLikeProse(s)) return false;
        if (s.Any(char.IsWhiteSpace)) return true;
        if (TextFilter.ContainsCjk(s)) return true;
        return s.Length >= 12 && (s.EndsWith('.') || s.EndsWith('!') || s.EndsWith('?') ||
                                  s.EndsWith('。') || s.EndsWith('！') || s.EndsWith('？'));
    }

    /// <summary>像自然语言，而不是路径/ID/二进制碎片。</summary>
    private static bool LooksLikeProse(string s)
    {
        if (s.Length < MinStringLength) return false;
        if (s.Contains('\u0000') || s.Contains('\uFFFD')) return false;
        if (s.StartsWith("res://") || s.StartsWith("user://") || s.StartsWith("uid://")) return false;
        if (s.StartsWith('.') && s.Contains('/')) return false;
        if (s.Contains('\\') && s.Contains('/')) return false;
        if (s.Count(c => c == '/') > 2) return false;

        var letters = s.Count(char.IsLetter);
        if (letters < 2) return false;
        // 标点/符号太多（二进制碎片常见 ";Fq>"、"fff?"）
        var odd = s.Count(c => !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c) && c != '.' && c != ',' &&
                                 c != '!' && c != '?' && c != '\'' && c != '"' && c != ':' && c != ';' &&
                                 c != '-' && c != '(' && c != ')' && c != '…');
        if (odd > s.Length * 0.15) return false;

        var hasSpace = s.Any(char.IsWhiteSpace);
        var hasCjk = TextFilter.ContainsCjk(s);
        if (hasSpace || hasCjk) return true;
        // 单个词：要够长且首字母大写（"Resource"、"Pinkie"）；全小写标识符不要
        return s.Length >= 6 && char.IsUpper(s[0]) && letters >= s.Length * 0.7;
    }

    /// <summary>
    /// 写回：只改 pck 里的**文本条目**（json/csv/txt/tscn/tres）——按 JSON/行做精确替换，
    /// 重新打包 pck 后校验再原子替换；<c>.scn/.res</c> 里的文本仍只读（要重建变体表）。
    /// 内嵌在 exe 里的 pck 暂不支持写回（要重写整个 exe）。
    /// </summary>
    public PatchResult Apply(GameEntry game, TranslationProject project, PatchOptions options,
        IProgress<string>? progress, CancellationToken ct)
        => ApplyCore(game, project, options, progress, ct, mergeI18nInPlace: false);

    /// <summary>
    /// 写回主体。<paramref name="mergeI18nInPlace"/> = true 时，i18n 译文**就地替换游戏实际加载的语言表**
    /// （覆盖包用：很多游戏只加载自己配置的 en.json，生成 zh_CN.json 不会生效）。
    /// <paramref name="safeTextOnly"/> = true 时只写纯文本条目（<see cref="SafeTextExt"/>）与 i18n 表，
    /// 跳过 <c>.gdc/.scn/.res</c> 二进制（4.5+/4.6 的重压缩/定长替换可能改坏资源；安全副本补丁走这个模式）。
    /// </summary>
    public PatchResult ApplyCore(GameEntry game, TranslationProject project, PatchOptions options,
        IProgress<string>? progress, CancellationToken ct, bool mergeI18nInPlace, bool safeTextOnly = false,
        GodotPatchStats? statsArg = null)
    {
        var result = new PatchResult();
        var found = FindPack(game, out var packError);
        if (found is null)
        {
            result.Warnings.Add("没找到可读的 .pck，无法写回。");
            return result;
        }

        var (pck, source) = found.Value;
        var i18nRuntime = InspectI18nRuntime(pck);
        // 内嵌 pck 也能写：重写时保留 exe 前缀，追加新 pck 和尾部 12 字节 trailer
        // （[u64 pckSize][u32 "GDPC"]）。见下方写盘段。
        var embedded = pck.IsEmbedded;

        var allGroups = project.Segments
            .Where(s => !s.Excluded && s.HasTranslation && s.Original != s.Translated && s.File.StartsWith("pck|"))
            .GroupBy(s => s.File, StringComparer.OrdinalIgnoreCase)
            .ToList();
        // 覆盖统计：按「所有已填译文」对账（不只是进入写回循环的 pck| 组），
        // 这样非白名单、i18n、键名/未匹配等每一类都能在警告里看到条数。
        var stats = statsArg ?? new GodotPatchStats();
        foreach (var seg in project.Segments)
        {
            var file = seg.File ?? "";
            var label = ExtLabel(file);
            Inc(stats.AllByExt, label);
            var isPck = file.StartsWith("pck|", StringComparison.OrdinalIgnoreCase);
            if (isPck)
            {
                var entryExt = Ext(file["pck|".Length..]);
                var key = string.IsNullOrEmpty(entryExt) ? "(无扩展名)" : entryExt;
                if (!SafeTextExt.Contains(key)) Inc(stats.UnsafeAllByExt, key);
            }
            if (!seg.HasTranslation) continue;
            if (seg.Excluded)
            {
                stats.ExcludedFilled++;
                if (isPck && !SafeTextExt.Contains(Ext(file["pck|".Length..])))
                    stats.ExcludedUnsafeFilled++;
                continue;
            }
            stats.FilledTotal++;
            Inc(stats.FilledByExt, label);
            var same = seg.Original == seg.Translated;
            if (isPck)
            {
                var entryExt = Ext(file["pck|".Length..]);
                var key = string.IsNullOrEmpty(entryExt) ? "(无扩展名)" : entryExt;
                if (!SafeTextExt.Contains(key)) Inc(stats.UnsafeFilledByExt, key);
            }
            else if (file.StartsWith("i18n/", StringComparison.OrdinalIgnoreCase)) stats.I18nFilled++;
            else stats.NonPckFilled++;
            if (same)
            {
                stats.SameAsOriginal++;
                stats.AddReason("译文与原文相同（无需写入）");
                continue;
            }
            if (isPck)
            {
                var entryExt = Ext(file["pck|".Length..]);
                var key = string.IsNullOrEmpty(entryExt) ? "(无扩展名)" : entryExt;
                if (!SafeTextExt.Contains(key))
                    stats.AddReason("不在安全写回白名单（未尝试写入，保持原文）");
            }
            else if (!file.StartsWith("i18n/", StringComparison.OrdinalIgnoreCase))
            {
                stats.AddReason("非 pck|/i18n/ 来源（写回器不处理）");
            }
        }
        // 安全文本模式：只留下纯文本条目组（.json/.csv/.txt/.po…）；二进制 .gdc/.scn/.res 整组排除，
        // 不进入下面的「解压-改-重压缩」或「定长替换」路径。
        var groups = safeTextOnly
            ? allGroups.Where(g => IsSafeTextEntry(g.Key["pck|".Length..])).ToList()
            : allGroups;
        // i18n 表：不做字符串替换，而是生成目标语言的整张表（键 = 原文哈希）
        var i18nSegs = project.Segments
            .Where(s => !s.Excluded && s.HasTranslation && s.Original != s.Translated &&
                        s.File.StartsWith("i18n/", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var targetLocale = (project.TargetLang ?? "zh_CN").Replace('-', '_');
        if (string.IsNullOrWhiteSpace(targetLocale)) targetLocale = "zh_CN";
        var i18nTarget = $"i18n/{targetLocale}.json";

        // 标准 Godot 编译翻译表（.translation）：纯文本改源 JSON 不会生效，明确跳过并警告，不虚报改动。
        if (i18nSegs.Count > 0 && i18nRuntime.CompiledOnly)
        {
            result.Warnings.Add($"标准 Godot 编译 i18n（.translation，{i18nRuntime.CompiledTranslations.Count} 个）：" +
                                $"纯文本安全副本不能修改编译翻译表；已跳过 {i18nSegs.Count} 条 i18n 译文，写入 i18n/*.json 源表不会在游戏生效。");
            stats.AddReason("标准编译翻译表 .translation 不可纯文本写入", i18nSegs.Count);
            i18nSegs.Clear();
        }

        var pending = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (i18nSegs.Count > 0 && mergeI18nInPlace)
        {
            // 覆盖包模式：把译文直接写进**游戏实际加载的那张表**（如 i18n/en.json）。
            // 生成 zh_CN.json 对很多游戏没用 —— 它们只加载自己配置的语言，不会自动切换。
            // 2026-12-21 Going Flat：运行时英文是内置文案，不读 en.json；此时就地替换的目标改成目标语言表，
            // 并明确警告需在游戏内切换语言（不再把 en.json 的写入说成“游戏实际加载的语言表”）。
            var wroteTargetForBuiltin = false;
            foreach (var byFile in i18nSegs.GroupBy(s => s.File, StringComparer.OrdinalIgnoreCase))
            {
                var rel = byFile.Key.Replace('\\', '/');
                var builtinSource = i18nRuntime.EnglishTableIneffective &&
                                    rel.Equals("i18n/en.json", StringComparison.OrdinalIgnoreCase);
                var writeRel = builtinSource ? i18nTarget : rel;
                var entry = pck.Find(writeRel);
                if (entry is null)
                {
                    if (!builtinSource)
                    {
                        result.Warnings.Add($"{rel}：pck 里没有这张语言表，已跳过");
                        stats.AddReason("pck 中缺少对应语言表", byFile.Count());
                        continue;
                    }
                    // 自读 JSON 的游戏若目标语言表尚未随包发布：新建整张目标语言表。
                }
                JsonObject table;
                try
                {
                    var raw = entry is null ? Array.Empty<byte>() : (entry.Data.Length > 0 ? entry.Data : pck.ReadData(entry));
                    table = JsonNode.Parse(raw) as JsonObject ?? new JsonObject();
                }
                catch (Exception ex)
                {
                    result.Warnings.Add($"{writeRel}：语言表解析失败（{ex.Message}），已跳过");
                    stats.AddReason("语言表解析失败", byFile.Count());
                    continue;
                }
                int n = 0;
                foreach (var seg in byFile)
                {
                    if (!builtinSource && table[seg.Locator] is null) { stats.AddReason("语言表中没有对应键"); continue; }
                    table[seg.Locator] = seg.Translated;
                    n++;
                }
                var json = table.ToJsonString(new JsonSerializerOptions
                {
                    WriteIndented = false,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                });
                pending[writeRel] = Encoding.UTF8.GetBytes(json);
                result.FilesChanged++;
                result.ValuesChanged += n;
                stats.AddWritten(I18nLabel, n);
                stats.I18nWritten += n;
                if (builtinSource)
                {
                    progress?.Report($"{writeRel}：写入 {n} 条译文（英文内置、不读 en.json，改为合并目标语言表；需在游戏内切换语言）");
                    wroteTargetForBuiltin = true;
                }
                else progress?.Report($"{rel}：就地替换 {n} 条译文（游戏实际加载的语言表）");
            }
            if (wroteTargetForBuiltin)
                result.Warnings.Add($"检测到英文为内置文案（English=built-in）：写 i18n/en.json 不会改变英文界面，已跳过 en.json、" +
                                    $"改为写入目标语言表 {i18nTarget}；需在游戏内 Settings → Language 选择目标语言后才会读取该表（不会自动切换；英文界面保持原文，请切换后核对画面）。");
        }
        else if (i18nSegs.Count > 0)
        {
            var obj = new JsonObject();
            foreach (var seg in i18nSegs.OrderBy(s => s.Locator, StringComparer.Ordinal))
                obj[seg.Locator] = seg.Translated;
            var json = obj.ToJsonString(new JsonSerializerOptions
            {
                WriteIndented = false,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
            pending[i18nTarget] = Encoding.UTF8.GetBytes(json);
            result.FilesChanged++;
            result.ValuesChanged += i18nSegs.Count;
            stats.AddWritten(I18nLabel, i18nSegs.Count);
            stats.I18nWritten += i18nSegs.Count;
            progress?.Report($"{i18nTarget}：写入 {i18nSegs.Count} 条译文（新建/更新语言表）");
        }

        if (groups.Count == 0 && pending.Count == 0)
        {
            stats.Written = 0;
            result.Warnings.Add(safeTextOnly
                ? "安全文本模式：没有可写入的纯文本译文（非白名单类型/未匹配明细见下，不改写、不重压缩）"
                : "没有需要写回的译文");
            AddCoverageWarnings(result, stats, safeTextOnly);
            return result;
        }
        var skippedBinary = 0;
        int tooLong = 0, binaryChanged = 0;
        foreach (var group in groups)
        {
            ct.ThrowIfCancellationRequested();
            var entryPath = group.Key["pck|".Length..];
            var ext = Ext(entryPath);
            if (BinaryExt.Contains(ext))
            {
                // 二进制资源：只做"定长替换"，长度不变 → 不需要重建变体表
                var binEntry = pck.Find(entryPath);
                if (binEntry is null) { result.Warnings.Add($"{entryPath}：pck 里没有这个文件，跳过"); stats.AddReason("pck 中缺少对应条目", group.Count()); continue; }
                var binRaw = pck.ReadData(binEntry);
                // 压缩脚本：解压后改明文，改完再压回去（头 12 字节原样，解压后大小不变）
                byte[]? gdcHeader = null;
                var bin = binRaw;
                if (ext == ".gdc" && GodotScriptBin.TryUnwrap(binRaw, out var plainBin, out gdcHeader)) bin = plainBin;
                var mutated = (byte[])bin.Clone();
                foreach (var seg in group)
                {
                    if (seg.Kind == "other") { if (options.PreviewOnly) result.Warnings.Add($"{seg.File} · {seg.Locator} 键名，跳过"); stats.AddReason("键名（不写回）"); continue; }
                    if (!TryParseOffset(seg.Locator, out var offset, out var byteLen)) { if (options.PreviewOnly) result.Warnings.Add($"{seg.File} · {seg.Locator} 偏移无效，跳过"); stats.AddReason("偏移无效"); continue; }
                    if (offset < 0 || offset + byteLen > mutated.Length) { if (options.PreviewOnly) result.Warnings.Add($"{seg.File} · {seg.Locator} 偏移越界，跳过"); stats.AddReason("偏移越界"); continue; }

                    var field = mutated.AsSpan(offset, byteLen);
                    // 长度前缀可能把尾部 NUL 也算进去了：把 NUL 尾巴留着，只在可见部分写译文
                    int nulTail = 0;
                    for (int k = byteLen - 1; k >= 0 && field[k] == 0; k--) nulTail++;
                    var visible = field[..(byteLen - nulTail)];
                    var origText = Encoding.UTF8.GetString(visible);
                    if (origText != seg.Original) { if (options.PreviewOnly) result.Warnings.Add($"{seg.File} · {seg.Locator} 原文不匹配，跳过"); stats.AddReason("二进制资源原文不匹配"); continue; }        // 原文对不上（偏移过期/误判），绝不改

                    var newBytes = Encoding.UTF8.GetBytes(seg.Translated);
                    if (newBytes.Length > visible.Length) { if (options.PreviewOnly) result.Warnings.Add($"{seg.File} · {seg.Locator} 译文超出定长字段"); stats.AddReason("译文超出定长字段（.scn/.res 定长替换放不下）"); tooLong++; continue; }
                    newBytes.CopyTo(field);
                    for (int k = newBytes.Length; k < visible.Length; k++) field[k] = (byte)' ';   // 空格补齐
                    binaryChanged++;
                }
                if (!mutated.AsSpan().SequenceEqual(bin))
                {
                    pending[binEntry.Path.TrimStart('/')] =
                                gdcHeader is null ? mutated : GodotScriptBin.Wrap(gdcHeader, mutated);
                    result.FilesChanged++;
                    stats.AddWritten(ext, binaryChanged);
                    progress?.Report($"{entryPath}：{binaryChanged} 处（定长替换）");
                }
                continue;
            }
            if (!TextExt.Contains(ext))
            {
                stats.AddReason("文件类型不支持写回", group.Count());
                skippedBinary += group.Count();
                continue;
            }
            var entry = pck.Find(entryPath);
            if (entry is null) { result.Warnings.Add($"{entryPath}：pck 里没有这个文件，跳过"); stats.AddReason("pck 中缺少对应条目", group.Count()); continue; }

            var text = Encoding.UTF8.GetString(entry.Data.Length > 0 ? entry.Data : pck.ReadData(entry));
            var updated = text;
            int changed = 0;
            foreach (var seg in group)
            {
                if (seg.Kind == "other") { if (options.PreviewOnly) result.Warnings.Add($"{seg.File} · {seg.Locator} 键名，跳过"); stats.AddReason("键名（不写回）"); continue; }      // 键名不动
                var needle = SerializeLiteral(seg.Original);
                var replacement = SerializeLiteral(seg.Translated);
                if (!updated.Contains(needle, StringComparison.Ordinal)) { if (options.PreviewOnly) result.Warnings.Add($"{seg.File} · {seg.Locator} 找不到原文，跳过"); stats.AddReason("原文在文本中未匹配到（转义/重复/序列化写法不同）"); continue; }
                updated = updated.Replace(needle, replacement, StringComparison.Ordinal);
                changed++;
            }
            if (updated == text) continue;

            if (ext == ".json")
            {
                try { JsonNode.Parse(updated); }
                catch (Exception ex)
                {
                    result.Warnings.Add($"{entryPath}：替换后 JSON 不合法，已放弃（{ex.Message}）");
                    stats.AddReason("替换后 JSON 不合法（整文件放弃）", changed);
                    continue;
                }
            }

            pending[entry.Path.TrimStart('/')] = Encoding.UTF8.GetBytes(updated);
            result.ValuesChanged += changed;
            result.FilesChanged++;
            stats.AddWritten(ext, changed);
            progress?.Report($"{entryPath}：{changed} 处");
        }

        result.ValuesChanged += binaryChanged;
        if (tooLong > 0)
            result.Warnings.Add($"有 {tooLong} 条 .scn/.res 译文比原文长（UTF-8 字节），定长替换放不下，已跳过" +
                                "（这些只能靠重建资源，风险太高，暂不做）。");
        if (binaryChanged > 0)
            result.Warnings.Add($"已用定长替换改写 .scn/.res 里的 {binaryChanged} 条文本（长度不变，多余部分补空格）。");
        if (skippedBinary > 0)
            result.Warnings.Add($"有 {skippedBinary} 条译文所在的文件类型不支持写回，已跳过。");
        stats.Written = result.ValuesChanged;
        if (pending.Count == 0)
        {
            AddCoverageWarnings(result, stats, safeTextOnly);
            result.Warnings.Add("没有可写回的内容（文本条目里没匹配到原文，或都落在 .scn/.res 里）。");
            return result;
        }

        // 备份 → Build → 写临时文件 → 校验 → 替换
        var physicalFile = Path.GetRelativePath(game.RootDir, source);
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
                var relSource = Path.GetRelativePath(game.RootDir, source).Replace('\\', '/');
                var manifest = new GTBox.Core.Storage.BackupService()
                    .Create(game, new[] { relSource }, "patch", "Godot 写回前备份 pck/exe");
            result.BackupId = GTBox.Core.Storage.BackupService.NormalizeBackupId(manifest.Id);
                if (manifest.Files.Count == 0)
                {
                    result.Warnings.Add("备份 pck 失败（没有文件被复制），已中止写回。");
                    return result;
                }
            }
            catch (Exception ex)
            {
                result.Warnings.Add("备份 pck 失败，已中止写回：" + ex.Message);
                return result;
            }
        }

        var temp = source + ".gtbox-new";
        try
        {
            foreach (var (name, bytes) in pending) pck.Set(name, bytes);
            var built = pck.Build();

            // 内嵌 pck：新文件 = 原 exe 前缀 + 新 pck + 尾部 [u64 pckSize][u32 "GDPC"]
            byte[] output;
            if (embedded)
            {
                var original = File.ReadAllBytes(source);
                var prefixLen = (long)pck.BaseOffset;
                if (prefixLen <= 0 || prefixLen > original.LongLength)
                    throw new InvalidDataException("内嵌 pck 的起始偏移异常，已中止（原文件未改）");
                var trailer = new byte[12];
                BitConverter.GetBytes((ulong)built.Length).CopyTo(trailer, 0);
                BitConverter.GetBytes(0x43504447u).CopyTo(trailer, 8);      // "GDPC"
                output = new byte[prefixLen + built.Length + 12];
                Array.Copy(original, 0, output, 0, prefixLen);
                Array.Copy(built, 0, output, prefixLen, built.Length);
                Array.Copy(trailer, 0, output, prefixLen + built.Length, 12);
            }
            else
            {
                output = built;
            }

            // 先写临时文件并重新打开校验，通过了再替换
            File.WriteAllBytes(temp, output);
            var check = GodotPck.Read(temp);
            if (check.Entries.Count != pck.Entries.Count)
                throw new InvalidDataException($"条目数不一致（{pck.Entries.Count} → {check.Entries.Count}）");
            foreach (var (name, bytes) in pending)
            {
                var e = check.Find(name);
                if (e is null) throw new InvalidDataException($"{name} 在重打包后找不到");
                var round = Encoding.UTF8.GetString(check.ReadData(e));
                if (round != Encoding.UTF8.GetString(bytes))
                    throw new InvalidDataException($"{name} 回读内容不一致");
            }

            if (options.ClearReadOnly)
            {
                try { File.SetAttributes(source, File.GetAttributes(source) & ~FileAttributes.ReadOnly); }
                catch { }
            }
            File.Move(temp, source, overwrite: true);
            stats.Committed = true;
        }
        catch (Exception ex)
        {
            stats.Written = 0;
            result.Warnings.Add("重打包 pck 失败，原文件未修改：" + ex.Message);
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            return result;
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
        }

        result.Warnings.Add($"已重打包 {Path.GetFileName(source)}，改了 {pending.Count} 个文本文件。" +
                            (result.BackupId is null ? "" : $"（备份：{result.BackupId}）"));
        AddCoverageWarnings(result, stats, safeTextOnly);
        return result;
    }

    private const string I18nLabel = "i18n/*.json";

    private static void Inc(SortedDictionary<string, int> map, string key, int n = 1)
    {
        map.TryGetValue(key, out var old);
        map[key] = old + n;
    }

    /// <summary>统计用扩展名标签：pck| 条目为 ".ext"；i18n 表为 "i18n/*.json"；其它来源单独标出。</summary>
    private static string ExtLabel(string file)
    {
        if (file.StartsWith("pck|", StringComparison.OrdinalIgnoreCase))
        {
            var ext = Ext(file["pck|".Length..]);
            return string.IsNullOrEmpty(ext) ? "(无扩展名)" : ext;
        }
        if (file.StartsWith("i18n/", StringComparison.OrdinalIgnoreCase)) return I18nLabel;
        return "非pck/i18n来源";
    }

    /// <summary>非白名单扩展名的准确类型描述（不再把 .tscn/.tres 文本场景/资源统称二进制资源）。</summary>
    private static string NonSafeKindText(string ext) => ext switch
    {
        ".gdc" => "二进制编译脚本 .gdc",
        ".scn" => "二进制场景 .scn",
        ".res" => "二进制资源 .res",
        ".tscn" => "文本场景 .tscn（文本格式，非 .gdc/.scn/.res，但需 Godot 资源系统重建）",
        ".tres" => "文本资源 .tres（文本格式，非 .gdc/.scn/.res，但需 Godot 资源系统重建）",
        ".gd" => "GDScript 源码 .gd",
        ".translation" or ".remap" => "编译翻译表（.translation/.remap）",
        "(无扩展名)" => "无扩展名条目",
        _ => "其它非白名单 " + ext
    };

    /// <summary>
    /// 安全副本（safeTextOnly）如实告警：已填 N 条（不含 Excluded，已排除项另报）中实际写入 M 条、跳过/未匹配 K 条（按原因），
    /// 并分别按扩展名说明 .tscn/.tres（文本场景/资源，需资源系统重建）与 .gdc/.scn/.res（二进制）等非白名单类型。
    /// 旧全量写回模式不追加这些警告，避免改变既有行为与测试口径。
    /// </summary>
    private static void AddCoverageWarnings(PatchResult result, GodotPatchStats stats, bool safeTextOnly)
    {
        if (!safeTextOnly) return;
        var written = stats.Written;
        var unwritten = Math.Max(0, stats.FilledTotal - written);
        var parts = stats.UnwrittenByReason.Where(kv => kv.Value > 0)
            .OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => $"{kv.Key} {kv.Value} 条").ToList();
        var reasonSum = stats.UnwrittenByReason.Values.Sum();
        if (unwritten > reasonSum) parts.Add($"其它未归类 {unwritten - reasonSum} 条");
        result.Warnings.Add($"已填译文 {stats.FilledTotal} 条：实际写入 {written} 条，跳过/未匹配 {unwritten} 条" +
            (unwritten > 0 && parts.Count > 0 ? "（" + string.Join("；", parts) + "）" : "") + "。");
        if (stats.ExcludedFilled > 0)
            result.Warnings.Add($"已排除 {stats.ExcludedFilled} 条已填译文（不写入、不计入已填统计）。");

        var total = stats.AllByExt.Values.Sum();
        if (total == 0) return;
        result.Warnings.Add("安全文本模式项目条目按扩展名（全部 " + total + " 条）：" +
            string.Join("、", stats.AllByExt.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => $"{kv.Key} {kv.Value} 条")) + "。");

        int unsafeTotal = stats.UnsafeAllByExt.Values.Sum();
        int unsafeFilled = stats.UnsafeFilledByExt.Values.Sum();
        if (unsafeTotal > 0)
        {
            var unsafeParts = stats.UnsafeAllByExt.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv =>
                {
                    stats.UnsafeFilledByExt.TryGetValue(kv.Key, out var filled);
                    return $"{NonSafeKindText(kv.Key)} {kv.Value} 条（其中已填译文 {filled} 条，本次不写入、保持原文）";
                });
            result.Warnings.Add($"非安全写回白名单的条目共 {unsafeTotal} 条：{string.Join("、", unsafeParts)}。" +
                "安全文本白名单只含 .json/.csv/.txt/.tsv/.po/.pot 等纯文本与 i18n 表；" +
                ".tscn/.tres 是文本场景/资源格式（不是二进制 .gdc/.scn/.res，但需要 Godot 资源系统重建，安全副本不改写）；" +
                ".gdc/.scn/.res 是编译脚本/二进制场景/二进制资源，同样不改写、不重压缩。");
        }

        int unfilled = Math.Max(0, total - stats.FilledTotal - stats.ExcludedFilled);
        if (unfilled > 0)
        {
            int untranslatedUnsafe = Math.Max(0, unsafeTotal - unsafeFilled - stats.ExcludedUnsafeFilled);
            int untranslatedOther = Math.Max(0, unfilled - untranslatedUnsafe);
            result.Warnings.Add($"项目共 {total} 条，只有 {stats.FilledTotal} 条已填译文，其余 {unfilled} 条尚未翻译（不写入）：" +
                $"其中非白名单类型 {untranslatedUnsafe} 条（安全副本不会写回，即使以后翻译也需原生桥/专用方案）、" +
                $"白名单或 i18n 共 {untranslatedOther} 条（可安全写回，待翻译）。");
        }
    }

    /// <summary>解析 Locator 里的 "o<偏移>:<字节长度>"。</summary>
    private static bool TryParseOffset(string locator, out int offset, out int byteLen)
    {
        offset = byteLen = 0;
        if (string.IsNullOrEmpty(locator) || locator[0] != 'o' && locator[0] != 'z') return false;
        var parts = locator[1..].Split(':');
        return parts.Length == 2 &&
               int.TryParse(parts[0], out offset) &&
               int.TryParse(parts[1], out byteLen) &&
               offset >= 0 && byteLen > 0;
    }

    private static readonly JsonSerializerOptions LiteralJson = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>JSON 字面量（带引号），中文保持可读。</summary>
    private static string SerializeLiteral(string s)
        => JsonSerializer.Serialize(s, LiteralJson);

    public string? FindSaveDirectory(GameEntry game) => null;
}
