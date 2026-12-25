using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.Assets;

/// <summary>汉化补丁包校验/格式错误；Code 为稳定机器可读原因（path_traversal / checksum_mismatch / unsafe_path ...）。</summary>
public sealed class GamePatchValidationException : Exception
{
    public string Code { get; }
    public GamePatchValidationException(string code, string message) : base(message) { Code = code; }
}

/// <summary>补丁已改内存后保存失败/遇到项目版本冲突并已回滚时抛出；调用方据此显示失败，不当作成功。</summary>
public sealed class GamePatchSaveException : Exception
{
    public GamePatchSaveException(string message, Exception? inner = null) : base(message, inner) { }
}

public sealed class GamePatchLimits
{
    public long MaxArchiveBytes { get; set; } = 16L * 1024 * 1024;
    public int MaxEntries { get; set; } = 8;
    public long MaxEntryUncompressedBytes { get; set; } = 12L * 1024 * 1024;
    public long MaxTotalUncompressedBytes { get; set; } = 16L * 1024 * 1024;
    public int MaxCompressionRatio { get; set; } = 200;
    public int MaxRows { get; set; } = 200_000;
    public int MaxFieldChars { get; set; } = 32_000;
    public int MaxFileChars { get; set; } = 1024;
    public int MaxLocatorChars { get; set; } = 2048;
    public int MaxKindChars { get; set; } = 128;
}

public sealed class GamePatchFileRef
{
    public string Path { get; set; } = "";
    public long Size { get; set; }
    public string Sha256 { get; set; } = "";
}

public sealed class GamePatchManifest
{
    public string Format { get; set; } = "";
    public int FormatVersion { get; set; }
    public int MinReaderVersion { get; set; }
    public long CreatedAt { get; set; }
    public string App { get; set; } = "";
    public string GameTitle { get; set; } = "";
    /// <summary>可选提示，只用于说明补丁来自哪个项目；导入时绝不作为强制信任/匹配依据。</summary>
    public string? GameId { get; set; }
    public string Engine { get; set; } = "";
    public string SourceLang { get; set; } = "";
    public string TargetLang { get; set; } = "";
    public int EntryCount { get; set; }
    public List<GamePatchFileRef> Files { get; set; } = new();
}

/// <summary>translations.jsonl 一行：只有译文补丁与定位元数据，不含任何游戏资源/存档/密钥。</summary>
public sealed class GamePatchRow
{
    public string Original { get; set; } = "";
    public string Translated { get; set; } = "";
    /// <summary>项目内相对文件路径（统一 / 分隔）；空表示无文件定位。绝不允许绝对路径/..。</summary>
    public string File { get; set; } = "";
    public string Locator { get; set; } = "";
    public string Kind { get; set; } = "";
}

public sealed class GamePatchContents
{
    public GamePatchManifest Manifest { get; set; } = new();
    public List<GamePatchRow> Rows { get; set; } = new();
    public long ArchiveBytes { get; set; }
    public string ArchiveSha256 { get; set; } = "";
    public string Path { get; set; } = "";
}

public sealed class GamePatchOptions
{
    /// <summary>只导出指定地图/数据文件（匹配规范化后的项目相对 File）；null/空 = 全项目。</summary>
    public string? FileFilter { get; set; }
    /// <summary>是否把来源项目 GameId 作为提示写入 manifest（默认写；仅提示，不参与信任判断）。</summary>
    public bool IncludeGameIdHint { get; set; } = true;
    public GamePatchLimits Limits { get; set; } = new();
}

public sealed class GamePatchExportResult
{
    public string Path { get; set; } = "";
    public int FormatVersion { get; set; } = GamePatch.FormatVersion;
    public long CreatedAt { get; set; }
    public string GameTitle { get; set; } = "";
    public string Engine { get; set; } = "";
    public string SourceLang { get; set; } = "";
    public string TargetLang { get; set; } = "";
    public int RowCount { get; set; }
    public int SkippedEmpty { get; set; }
    public int SkippedExcluded { get; set; }
    public int SkippedControlCodeMismatch { get; set; }
    public int SkippedUnsafePath { get; set; }
    public int DuplicatesRemoved { get; set; }
    public long Bytes { get; set; }
    public string ArchiveSha256 { get; set; } = "";
    public string Summary { get; set; } = "";
}

public sealed class GamePatchImportStrategy
{
    /// <summary>skipExisting（默认：只填充当前为空的译文，已有译文一律保留）| overwriteExisting（用补丁覆盖已有且不同的译文）。</summary>
    public string ExistingPolicy { get; set; } = "skipExisting";
    /// <summary>
    /// 可选：true = 仅精确匹配（File+Locator+Original，File 规范化/忽略大小写、Locator/Original 区分大小写的规则不变），
    /// 无精确命中的行不回退按原文回填，保持未匹配（计入 Missing）且不写任何段；false（默认）= 现有行为（精确未命中才按原文回填）。
    /// 旧构造/旧设置不传该字段时为 false，默认行为与历史版本完全一致。
    /// </summary>
    public bool ExactOnly { get; set; }
}

public sealed class GamePatchImportResult
{
    public string Path { get; set; } = "";
    public int FormatVersion { get; set; }
    public long CreatedAt { get; set; }
    public string GameTitle { get; set; } = "";
    public string Engine { get; set; } = "";
    public string SourceLang { get; set; } = "";
    public string TargetLang { get; set; } = "";
    public string GameIdHint { get; set; } = "";
    public string ArchiveSha256 { get; set; } = "";
    public bool DryRun { get; set; } = true;
    public bool Saved { get; set; }
    public bool LanguageMismatch { get; set; }
    /// <summary>本次计划是否启用“仅精确匹配（File+Locator）”模式（false=默认：精确未命中时按原文回填）。</summary>
    public bool ExactOnly { get; set; }
    /// <summary>补丁行总数。</summary>
    public int RowsTotal { get; set; }
    /// <summary>至少命中一个当前项目条目的补丁行数（含仅填/保留/已相同的情况）。</summary>
    public int Matched { get; set; }
    /// <summary>当前项目里找不到对应条目的补丁行数（忽略并报告）。</summary>
    public int Missing { get; set; }
    /// <summary>控制码结构与原文不一致而被跳过的补丁行数。</summary>
    public int ControlCodeSkipped { get; set; }
    /// <summary>实际（或预检将）填充的未译条目数（当前译文为空）。</summary>
    public int Filled { get; set; }
    /// <summary>实际（或预检将）覆盖的已有译文条目数（仅 overwriteExisting 且已有译文不同）。</summary>
    public int Updated { get; set; }
    /// <summary>已有译文不同但在 skipExisting 下保留原样的条目数。</summary>
    public int ExistingKept { get; set; }
    /// <summary>已有译文与补丁完全相同的条目数（无需改动）。</summary>
    public int AlreadySame { get; set; }
    /// <summary>第一遍按 File+Locator+Original 精确命中的补丁行数（“精确匹配 X”）。</summary>
    public int MatchedExact { get; set; }
    /// <summary>第二遍精确未命中后按 Original 同原文回填命中的补丁行数（“按原文回填 Y”）；Matched = MatchedExact + MatchedByOriginalFallback。</summary>
    public int MatchedByOriginalFallback { get; set; }
    /// <summary>精确匹配行命中的不同项目段数（含将填充/覆盖/保留/已相同）。</summary>
    public int ExactMatchedSegments { get; set; }
    /// <summary>按原文回填行命中的不同项目段数（含保留/已相同等不会写入的段）。</summary>
    public int FallbackMatchedSegments { get; set; }
    /// <summary>按原文回填最终实际（或预检将）写入的不同项目段数（含新填充与覆盖）。</summary>
    public int FallbackChangedSegments { get; set; }
    /// <summary>按原文回填行中，命中候选含与补丁行 File 不同的段的行数（跨文件风险）。</summary>
    public int FallbackCrossFileRows { get; set; }
    /// <summary>按原文回填行中，命中候选含与补丁行 Locator 不同的段的行数。</summary>
    public int FallbackCrossLocatorRows { get; set; }
    /// <summary>按原文回填行中，一行命中多个项目段的行数（多候选风险）。</summary>
    public int FallbackMultiCandidateRows { get; set; }
    /// <summary>按原文回填行中，命中的已有非空译文存在多种不同值的行数（同原文多义风险）。</summary>
    public int FallbackAmbiguousRows { get; set; }
    /// <summary>命中的目标条目里已有译文且与补丁译文不同的总数 = Updated + ExistingKept。</summary>
    public int ExistingChanged { get; set; }
    /// <summary>预检/实际将写入的条目总数 = Filled + Updated。</summary>
    public int ChangedSegments { get; set; }
    /// <summary>R116：被占位符守卫拒绝的 runtime-template 变更数（整批不应用）。</summary>
    public int RejectedTemplates { get; set; }
    public List<string> MissingSamples { get; set; } = new();
    public List<string> ControlCodeSamples { get; set; } = new();
    public string Summary { get; set; } = "";
}

/// <summary>
/// 可分享汉化补丁包 `.gtboxpatch`（ZIP；也接受 .zip 扩展名）。
/// 只允许两个扁平条目：manifest.json + translations.jsonl；不包含游戏资源/可执行文件/存档/密钥/绝对路径。
/// 读取完整校验（大小/条目白名单/路径/压缩比/哈希/版本/JSON/行字段/安全相对路径）后才生成计划；
/// 导入为两阶段：先在内存填充/覆盖并生成统计，再 await ProjectSaveQueue 落盘；保存失败/冲突回滚内存并抛 GamePatchSaveException。
/// 不修改游戏文件（写回仍由用户另行触发）。
/// </summary>
public static class GamePatch
{
    public const string FormatName = "gtbox-patch";
    public const int FormatVersion = 1;
    public const int ReaderVersion = 1;
    public const string Extension = ".gtboxpatch";
    public const string ManifestEntry = "manifest.json";
    public const string TranslationsEntryName = "translations.jsonl";
    public const string PolicySkipExisting = "skipExisting";
    public const string PolicyOverwriteExisting = "overwriteExisting";

    private static readonly HashSet<string> AllowedEntries = new(StringComparer.Ordinal) { ManifestEntry, TranslationsEntryName };
    private static readonly UTF8Encoding Utf8NoBom = new(false);
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        AllowTrailingCommas = false,
        MaxDepth = 32
    };
    private static readonly JsonSerializerOptions JsonIndented = new(JsonOpts) { WriteIndented = true };

    // 与 ControlCodeGuard 相同的控制码识别式（MV/MZ \N[1] \C[2]、\% 等裸控制、%1、<br>、&#160;、&amp;）。
    private static readonly Regex CodePattern = new(
        @"(\\[A-Za-z]+\[\d*\])" +
        @"|(\\[A-Za-z\\{}|.!^<>%])" +
        @"|(%\d+)" +
        @"|(<br\s*/?>)" +
        @"|(&#\d+;)" +
        @"|(&[a-zA-Z]{2,8};)",
        RegexOptions.Compiled);

    private static GamePatchValidationException Fail(string code, string message) => new(code, message);

    private static string Lang(string? s) => (s ?? "").Trim().ToLowerInvariant();

    private static bool LooksLikeLanguageTag(string? s)
    {
        var t = (s ?? "").Trim();
        if (t.Length is < 2 or > 16) return false;
        foreach (var c in t)
            if (!(char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_')) return false;
        return true;
    }

    private static string Cut(string? s, int max)
    {
        s ??= "";
        return s.Length <= max ? s : s[..max];
    }

    private static string Required(string? s, string field, int max)
    {
        s ??= "";
        if (s.Length > max) throw Fail("field_too_long", $"{field} 超过 {max} 字符上限");
        return s;
    }

    /// <summary>控制码结构签名：按出现顺序列出全部控制码；只有原文与译文签名完全一致才允许携带/应用。</summary>
    public static string ControlCodeSignature(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var ms = CodePattern.Matches(text);
        if (ms.Count == 0) return "";
        var sb = new StringBuilder();
        for (var i = 0; i < ms.Count; i++)
        {
            if (i > 0) sb.Append('\u0001');
            sb.Append(ms[i].Value);
        }
        return sb.ToString();
    }

    public static bool ControlStructurePreserved(string? original, string? translated)
        => string.Equals(ControlCodeSignature(original), ControlCodeSignature(translated), StringComparison.Ordinal);

    /// <summary>规范化为 / 分隔并去掉前导 ./；不做大小写折叠（比较时用 OrdinalIgnoreCase）。</summary>
    private static string NormalizeFile(string? s)
    {
        var t = (s ?? "").Replace('\\', '/').Trim();
        while (t.StartsWith("./", StringComparison.Ordinal)) t = t[2..];
        return t;
    }

    private static bool IsSafeRelativeFile(string normalized)
    {
        if (normalized.Length == 0) return true;
        if (normalized.StartsWith("/", StringComparison.Ordinal)) return false;
        if (normalized.Contains(':') || normalized.Contains('\0')) return false;
        foreach (var part in normalized.Split('/'))
            if (part is ".." or ".") return false;
        return true;
    }

    private static bool LooksLikeAbsoluteLocator(string? locator)
    {
        var t = (locator ?? "").Trim();
        if (t.Length == 0) return false;
        if (t.StartsWith("/", StringComparison.Ordinal) || t.StartsWith("\\", StringComparison.Ordinal)) return true;
        return t.Length >= 3 && char.IsAsciiLetter(t[0]) && t[1] == ':' && (t[2] == '\\' || t[2] == '/');
    }

    // ═══════════════════════════ 导出 ═══════════════════════════

    /// <summary>
    /// 导出当前项目已译文本为可分享补丁包：只读 project.Segments；跳过未译/空译文/空原文/已排除段落/不安全路径/控制码结构不一致的译文；
    /// 按 (File, Locator, Original) 去重并排序；只写 manifest + translations.jsonl；同目录临时文件 → 原子替换。
    /// </summary>
    public static GamePatchExportResult Export(string path, TranslationProject? project, GamePatchOptions? options = null)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("导出路径不能为空", nameof(path));
        if (project is null) throw new ArgumentNullException(nameof(project), "没有可导出的翻译项目");
        options ??= new GamePatchOptions();
        var limits = options.Limits ?? new GamePatchLimits();
        var fullPath = Path.GetFullPath(path);
        if (Directory.Exists(fullPath)) throw new IOException("导出路径是一个目录：" + fullPath);
        var now = DateTimeOffset.Now.ToUnixTimeMilliseconds();

        var fileFilterRaw = (options.FileFilter ?? "").Trim();
        var fileFilter = fileFilterRaw.Length > 0 ? NormalizeFile(fileFilterRaw) : null;
        if (fileFilter is not null && !IsSafeRelativeFile(fileFilter)) throw Fail("unsafe_path", "FileFilter 必须是安全的项目内相对路径");

        var title = Cut(project.GameTitle ?? "", 500);
        var engine = Cut(project.EngineId ?? "", 64);
        var srcLang = (project.SourceLang ?? "").Trim();
        var tgtLang = (project.TargetLang ?? "").Trim();
        if (!LooksLikeLanguageTag(srcLang) || !LooksLikeLanguageTag(tgtLang))
            throw Fail("invalid_language", "项目的源/目标语言代码缺失或非法，无法导出补丁包");

        int skippedEmpty = 0, skippedExcluded = 0, skippedControl = 0, skippedUnsafe = 0, duplicates = 0;
        var byKey = new Dictionary<string, GamePatchRow>(StringComparer.Ordinal);

        foreach (var seg in project.Segments)
        {
            if (seg is null) continue;
            var original = seg.Original ?? "";
            var translated = seg.Translated ?? "";
            if (seg.Excluded) { skippedExcluded++; continue; }
            if (string.IsNullOrWhiteSpace(original) || string.IsNullOrWhiteSpace(translated)) { skippedEmpty++; continue; }
            var file = NormalizeFile(seg.File);
            if (fileFilter is not null && !string.Equals(file, fileFilter, StringComparison.OrdinalIgnoreCase)) continue;
            var locator = seg.Locator ?? "";
            if (!IsSafeRelativeFile(file) || LooksLikeAbsoluteLocator(locator) || locator.Contains('\0') || file.Length > limits.MaxFileChars || locator.Length > limits.MaxLocatorChars)
            {
                skippedUnsafe++;
                continue;
            }
            if (original.Length > limits.MaxFieldChars || translated.Length > limits.MaxFieldChars)
                throw Fail("field_too_long", "存在超过字段上限的原文/译文，无法导出补丁包");
            // 控制码结构校验：译文控制码必须与原文一致（数量/顺序/种类）；不一致的译文不分享，避免把坏控制码传播给别人。
            if (!ControlStructurePreserved(original, translated)) { skippedControl++; continue; }
            var row = new GamePatchRow
            {
                Original = original,
                Translated = translated,
                File = file,
                Locator = Cut(locator, limits.MaxLocatorChars),
                Kind = Cut(seg.Kind ?? "", limits.MaxKindChars)
            };
            var key = file.ToLowerInvariant() + "\u0001" + row.Locator + "\u0001" + original;
            if (byKey.ContainsKey(key)) { duplicates++; byKey[key] = row; }   // 同定位重复：保留靠后的已译条目
            else byKey[key] = row;
        }

        var rows = byKey.Values
            .OrderBy(r => r.File, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Locator, StringComparer.Ordinal)
            .ThenBy(r => r.Original, StringComparer.Ordinal)
            .ThenBy(r => r.Translated, StringComparer.Ordinal)
            .ToList();
        if (rows.Count > limits.MaxRows)
            throw Fail("too_many_entries", $"补丁条目数 {rows.Count} 超过上限 {limits.MaxRows}");

        var sb = new StringBuilder();
        foreach (var row in rows) sb.Append(JsonSerializer.Serialize(row, JsonOpts)).Append('\n');
        var patchBytes = Utf8NoBom.GetBytes(sb.ToString());
        if (patchBytes.LongLength > limits.MaxEntryUncompressedBytes)
            throw Fail("entry_too_large", $"译文数据 {patchBytes.LongLength} 字节超过单条目上限 {limits.MaxEntryUncompressedBytes} 字节");

        var manifest = new GamePatchManifest
        {
            Format = FormatName,
            FormatVersion = FormatVersion,
            MinReaderVersion = ReaderVersion,
            CreatedAt = now,
            App = "GTBox",
            GameTitle = title,
            GameId = options.IncludeGameIdHint && !string.IsNullOrWhiteSpace(project.GameId) ? Cut(project.GameId, 128) : null,
            Engine = engine,
            SourceLang = srcLang,
            TargetLang = tgtLang,
            EntryCount = rows.Count,
            Files = new List<GamePatchFileRef>
            {
                new() { Path = TranslationsEntryName, Size = patchBytes.LongLength, Sha256 = Convert.ToHexString(SHA256.HashData(patchBytes)).ToLowerInvariant() }
            }
        };
        var manifestBytes = Utf8NoBom.GetBytes(JsonSerializer.Serialize(manifest, JsonIndented));

        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var tmp = fullPath + "." + Environment.ProcessId + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create, leaveOpen: true))
            {
                WriteEntry(zip, ManifestEntry, manifestBytes);
                WriteEntry(zip, TranslationsEntryName, patchBytes);
                fs.Flush(true);
            }
            AtomicMove(tmp, fullPath);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }

        string sha;
        using (var read = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read)) sha = Convert.ToHexString(SHA256.HashData(read)).ToLowerInvariant();
        var summary = $"已导出汉化补丁包：{rows.Count} 条已译文本（仅译文补丁与定位元数据）"
                      + (skippedEmpty > 0 ? $"；跳过未译/空 {skippedEmpty}" : "")
                      + (skippedExcluded > 0 ? $"；跳过排除 {skippedExcluded}" : "")
                      + (skippedControl > 0 ? $"；控制码不一致跳过 {skippedControl}" : "")
                      + (skippedUnsafe > 0 ? $"；不安全路径跳过 {skippedUnsafe}" : "")
                      + (duplicates > 0 ? $"；去重 {duplicates}" : "");
        return new GamePatchExportResult
        {
            Path = fullPath, FormatVersion = FormatVersion, CreatedAt = now, GameTitle = title, Engine = engine,
            SourceLang = srcLang, TargetLang = tgtLang, RowCount = rows.Count,
            SkippedEmpty = skippedEmpty, SkippedExcluded = skippedExcluded, SkippedControlCodeMismatch = skippedControl,
            SkippedUnsafePath = skippedUnsafe, DuplicatesRemoved = duplicates,
            Bytes = new FileInfo(fullPath).Length, ArchiveSha256 = sha, Summary = summary
        };
    }

    private static void WriteEntry(ZipArchive zip, string name, byte[] bytes)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
        using var s = entry.Open();
        s.Write(bytes, 0, bytes.Length);
    }

    private static void AtomicMove(string tmp, string target)
    {
        if (File.Exists(target))
        {
            try { File.Replace(tmp, target, null, ignoreMetadataErrors: true); return; }
            catch (FileNotFoundException) { }
            catch (Exception ex) when (ex is NotSupportedException or PlatformNotSupportedException ||
                                       (ex is IOException io && ((io.HResult & 0xFFFF) is 1 or 50 or 87 or 120))) { }
        }
        File.Move(tmp, target, true);
    }

    // ═══════════════════════════ 读取与校验 ═══════════════════════════

    /// <summary>读取并完整校验补丁包（只读）：任何问题抛 GamePatchValidationException，不触碰项目数据。</summary>
    public static GamePatchContents ReadAndVerify(string path, GamePatchLimits? limits = null)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("补丁包路径不能为空", nameof(path));
        limits ??= new GamePatchLimits();
        var fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath)) throw new FileNotFoundException("找不到补丁包文件", fullPath);

        using var fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (fs.Length > limits.MaxArchiveBytes)
            throw Fail("archive_too_large", $"补丁包大小 {fs.Length} 字节超过上限 {limits.MaxArchiveBytes} 字节");
        if (fs.Length < 22) throw Fail("invalid_archive", "不是有效的 ZIP/补丁包（文件过小）");
        var archiveBytes = fs.Length;
        var archiveSha = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
        fs.Position = 0;

        ZipArchive zip;
        try { zip = new ZipArchive(fs, ZipArchiveMode.Read, leaveOpen: true); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or NotSupportedException or ArgumentException)
        {
            throw Fail("invalid_archive", "不是有效的 ZIP/补丁包：" + ex.Message);
        }
        using (zip)
        {
            if (zip.Entries.Count > limits.MaxEntries)
                throw Fail("too_many_entries", $"补丁包条目数 {zip.Entries.Count} 超过上限 {limits.MaxEntries}");
            var raw = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            long total = 0;
            foreach (var entry in zip.Entries)
            {
                var name = entry.FullName;
                if (!IsSafeFlatName(name))
                    throw Fail("path_traversal", $"补丁包含非法条目路径（拒绝目录/盘符/相对路径）：{name}");
                if (!AllowedEntries.Contains(name))
                    throw Fail("unexpected_entry", $"补丁包含未允许的条目（只允许 manifest.json / translations.jsonl）：{name}");
                if (raw.ContainsKey(name)) throw Fail("duplicate_entry", $"补丁包含重复条目：{name}");
                if (entry.Length < 0 || entry.Length > limits.MaxEntryUncompressedBytes)
                    throw Fail("entry_too_large", $"条目 {name} 声明解压大小 {entry.Length} 超过上限 {limits.MaxEntryUncompressedBytes}");
                if (total + entry.Length > limits.MaxTotalUncompressedBytes)
                    throw Fail("archive_too_large", "补丁包解压总量超过上限");
                if (entry.CompressedLength > 0 && entry.Length > 0 && entry.Length / (double)entry.CompressedLength > limits.MaxCompressionRatio)
                    throw Fail("compression_ratio_exceeded", $"条目 {name} 压缩比过高，疑似 zip 炸弹");
                raw[name] = ReadBounded(entry, name, limits, total);
                total += raw[name].LongLength;
            }

            if (!raw.TryGetValue(ManifestEntry, out var manifestBytes)) throw Fail("missing_manifest", "补丁包缺少 manifest.json");
            GamePatchManifest manifest;
            try
            {
                manifest = JsonSerializer.Deserialize<GamePatchManifest>(DecodeUtf8(manifestBytes), JsonOpts) ?? throw new JsonException("manifest 顶层为 null");
            }
            catch (Exception ex) when (ex is JsonException or DecoderFallbackException or NotSupportedException or ArgumentException)
            {
                throw Fail("invalid_manifest", "manifest.json 不是有效的 JSON 清单：" + ex.Message);
            }
            if (!string.Equals(manifest.Format, FormatName, StringComparison.Ordinal))
                throw Fail("bad_format", $"不是 GTBox 汉化补丁包（format={manifest.Format}）");
            if (manifest.FormatVersion <= 0 || manifest.MinReaderVersion <= 0 || manifest.FormatVersion > FormatVersion || manifest.MinReaderVersion > ReaderVersion)
                throw Fail("unsupported_version", $"不支持的补丁包版本：formatVersion={manifest.FormatVersion}, minReaderVersion={manifest.MinReaderVersion}（当前支持 {FormatVersion}）");
            if (manifest.CreatedAt < 0) throw Fail("invalid_manifest", "manifest.createdAt 非法");
            if (!LooksLikeLanguageTag(manifest.SourceLang) || !LooksLikeLanguageTag(manifest.TargetLang))
                throw Fail("invalid_manifest", "manifest 的源/目标语言缺失或非法");
            manifest.GameTitle ??= "";
            manifest.Engine ??= "";
            if (manifest.GameTitle.Length > 500 || manifest.Engine.Length > 64)
                throw Fail("field_too_long", "manifest 游戏标题/引擎字段超长");
            if (manifest.Files is null) throw Fail("invalid_manifest", "manifest.files 缺失");
            var listed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var f in manifest.Files)
            {
                if (f is null || string.IsNullOrEmpty(f.Path) || f.Path == ManifestEntry || !AllowedEntries.Contains(f.Path))
                    throw Fail("manifest_file_list_mismatch", $"manifest.files 含非法条目：{f?.Path}");
                if (!listed.Add(f.Path)) throw Fail("manifest_file_list_mismatch", $"manifest.files 重复列出：{f.Path}");
                if (!raw.TryGetValue(f.Path, out var bytes)) throw Fail("missing_entry", $"manifest 列出的文件在包内不存在：{f.Path}");
                if (f.Size != bytes.LongLength) throw Fail("size_mismatch", $"文件 {f.Path} 大小不符：清单 {f.Size} / 实际 {bytes.LongLength}");
                var expect = NormalizeSha(f.Sha256);
                if (expect is null) throw Fail("invalid_manifest", $"文件 {f.Path} 的 sha256 字段非法");
                var actual = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
                if (!FixedEquals(expect, actual)) throw Fail("checksum_mismatch", $"文件 {f.Path} 的 SHA-256 校验失败（内容被修改或损坏）");
            }
            foreach (var name in raw.Keys)
                if (name != ManifestEntry && !listed.Contains(name)) throw Fail("unlisted_entry", $"补丁包含 manifest 未列出的文件：{name}");
            if (!raw.TryGetValue(TranslationsEntryName, out var rowBytes))
                throw Fail("missing_entry", "补丁包缺少 translations.jsonl（manifest 必须列出它）");

            string text;
            try { text = DecodeUtf8(rowBytes); }
            catch (DecoderFallbackException) { throw Fail("invalid_translations", "translations.jsonl 不是有效的 UTF-8"); }
            var rows = new List<GamePatchRow>();
            var lines = text.Split('\n');
            for (var li = 0; li < lines.Length; li++)
            {
                var line = lines[li].TrimEnd('\r');
                if (string.IsNullOrWhiteSpace(line)) continue;
                if (rows.Count >= limits.MaxRows) throw Fail("too_many_entries", $"补丁条目数超过上限 {limits.MaxRows}");
                GamePatchRow? row;
                try { row = JsonSerializer.Deserialize<GamePatchRow>(line, JsonOpts); }
                catch (JsonException ex) { throw Fail("invalid_translations", $"translations.jsonl 第 {li + 1} 行不是有效 JSON：{ex.Message}"); }
                if (row is null) throw Fail("invalid_translations", $"translations.jsonl 第 {li + 1} 行为空");
                if (string.IsNullOrWhiteSpace(row.Original)) throw Fail("invalid_row", $"translations.jsonl 第 {li + 1} 行原文为空");
                if (string.IsNullOrWhiteSpace(row.Translated)) throw Fail("invalid_row", $"translations.jsonl 第 {li + 1} 行译文为空（补丁不应包含未译/空译文）");
                if (row.Original.Length > limits.MaxFieldChars || row.Translated.Length > limits.MaxFieldChars)
                    throw Fail("field_too_long", $"translations.jsonl 第 {li + 1} 行原文/译文超长");
                var file = NormalizeFile(row.File);
                if (!IsSafeRelativeFile(file) || file.Length > limits.MaxFileChars)
                    throw Fail("unsafe_path", $"translations.jsonl 第 {li + 1} 行 File 不是安全的项目内相对路径");
                var locator = row.Locator ?? "";
                if (locator.Contains('\0') || LooksLikeAbsoluteLocator(locator) || locator.Length > limits.MaxLocatorChars)
                    throw Fail("unsafe_path", $"translations.jsonl 第 {li + 1} 行 Locator 非法或像绝对路径");
                row.Original ??= "";
                row.Translated ??= "";
                row.File = file;
                row.Locator = locator;
                row.Kind = Cut(row.Kind ?? "", limits.MaxKindChars);
                rows.Add(row);
            }
            if (manifest.EntryCount != rows.Count)
                throw Fail("count_mismatch", $"manifest.entryCount={manifest.EntryCount} 与实际条目数 {rows.Count} 不一致");

            return new GamePatchContents
            {
                Manifest = manifest, Rows = rows, ArchiveBytes = archiveBytes, ArchiveSha256 = archiveSha, Path = fullPath
            };
        }
    }

    private static bool IsSafeFlatName(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 64) return false;
        if (name.Contains('/') || name.Contains('\\') || name.Contains(':') || name.Contains('\0')) return false;
        if (name is "." or ".." || name.StartsWith("..", StringComparison.Ordinal)) return false;
        return true;
    }

    private static byte[] ReadBounded(ZipArchiveEntry entry, string name, GamePatchLimits limits, long alreadyUsed)
    {
        using var s = entry.Open();
        using var ms = new MemoryStream(entry.Length is > 0 and <= 1024 * 1024 ? (int)entry.Length : 0);
        var buf = new byte[81_920];
        long count = 0;
        int n;
        while ((n = s.Read(buf, 0, buf.Length)) > 0)
        {
            count += n;
            if (count > limits.MaxEntryUncompressedBytes)
                throw Fail("entry_too_large", $"条目 {name} 实际解压大小超过上限 {limits.MaxEntryUncompressedBytes}");
            if (alreadyUsed + count > limits.MaxTotalUncompressedBytes)
                throw Fail("archive_too_large", "补丁包实际解压总量超过上限");
            ms.Write(buf, 0, n);
        }
        var data = ms.ToArray();
        if (data.LongLength != entry.Length)
            throw Fail("size_mismatch", $"条目 {name} 实际读出 {data.LongLength} 字节，与 ZIP 声明 {entry.Length} 不符");
        return data;
    }

    private static string DecodeUtf8(byte[] bytes)
    {
        var offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        return StrictUtf8.GetString(bytes, offset, bytes.Length - offset);
    }

    private static string? NormalizeSha(string? sha)
    {
        var t = (sha ?? "").Trim().ToLowerInvariant();
        if (t.Length != 64) return null;
        foreach (var c in t) if (!Uri.IsHexDigit(c)) return null;
        return t;
    }

    private static bool FixedEquals(string a, string b)
    {
        try
        {
            var x = Convert.FromHexString(a);
            var y = Convert.FromHexString(b);
            return x.Length == y.Length && CryptographicOperations.FixedTimeEquals(x, y);
        }
        catch (FormatException) { return false; }
    }

    // ═══════════════════════════ 预检 / 导入 ═══════════════════════════

    private sealed class Change
    {
        public Segment Segment = null!;
        public string OldTranslated = "";
        public bool OldFailed;
        public string OldError = "";
        public string NewTranslated = "";
    }

    private sealed class Plan
    {
        public GamePatchImportResult Result = new();
        public List<Change> Changes = new();
    }

    private static string NormalizePolicy(string? policy) => (policy ?? PolicySkipExisting).Trim().ToLowerInvariant() switch
    {
        "" or "skipexisting" or "skip" or "keep" or "preserve" => PolicySkipExisting,
        "overwriteexisting" or "overwrite" or "replace" => PolicyOverwriteExisting,
        var other => throw new ArgumentException("ExistingPolicy 只能是 skipExisting / overwriteExisting，收到：" + other)
    };

    private static string ShortPreview(string? s, int max = 24)
    {
        var t = (s ?? "").Replace("\r", " ").Replace("\n", " ");
        return t.Length <= max ? t : t[..max] + "…";
    }

    /// <summary>
    /// 匹配输入快照：在调用线程一次性读取项目/段落字段（只复制引用与字符串引用，不拷贝字符内容），
    /// 之后后台线程只访问不可变快照，不再触碰项目的可变集合或 Segment 属性。
    /// </summary>
    private sealed class PlanSnapshot
    {
        public string SourceLang = "";
        public string TargetLang = "";
        public List<SegmentView> Segments = new();
    }

    private sealed class SegmentView
    {
        public Segment Segment = null!;
        public string NormalizedFile = "";
        public string Locator = "";
        public string Original = "";
        public string Translated = "";
        public string Error = "";
        public bool Excluded;
        public bool Failed;
    }

    private static PlanSnapshot CapturePlanSnapshot(TranslationProject project)
    {
        var snapshot = new PlanSnapshot
        {
            SourceLang = project.SourceLang ?? "",
            TargetLang = project.TargetLang ?? ""
        };
        var segments = project.Segments;
        snapshot.Segments = new List<SegmentView>(segments.Count);
        foreach (var seg in segments)
        {
            if (seg is null) continue;
            snapshot.Segments.Add(new SegmentView
            {
                Segment = seg,
                NormalizedFile = NormalizeFile(seg.File),
                Locator = seg.Locator ?? "",
                Original = seg.Original ?? "",
                Translated = seg.Translated ?? "",
                Error = seg.Error ?? "",
                Excluded = seg.Excluded,
                Failed = seg.Failed
            });
        }
        return snapshot;
    }

    /// <summary>
    /// 精确位置索引键：File 用 OrdinalIgnoreCase（旧实现 string.Equals(..., OrdinalIgnoreCase)），
    /// Locator / Original 用 Ordinal（区分大小写），与原逐条比较完全等价。
    /// </summary>
    private readonly struct ExactKey
    {
        public readonly string File;
        public readonly string Locator;
        public readonly string Original;
        public ExactKey(string file, string locator, string original) { File = file; Locator = locator; Original = original; }
    }

    private sealed class ExactKeyComparer : IEqualityComparer<ExactKey>
    {
        public static readonly ExactKeyComparer Instance = new();
        public bool Equals(ExactKey x, ExactKey y) =>
            string.Equals(x.File, y.File, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(x.Locator, y.Locator, StringComparison.Ordinal) &&
            string.Equals(x.Original, y.Original, StringComparison.Ordinal);

        public int GetHashCode(ExactKey k)
        {
            var h = new HashCode();
            h.Add(k.File, StringComparer.OrdinalIgnoreCase);
            h.Add(k.Locator, StringComparer.Ordinal);
            h.Add(k.Original, StringComparer.Ordinal);
            return h.ToHashCode();
        }
    }

    // Preview 入口：同步调用线程（通常是测试/调用方线程）直接快照并规划。交互式 VM 预检已把它放在 Task.Run 中。
    private static Plan BuildPlan(GamePatchContents contents, TranslationProject project, string policy, bool exactOnly = false)
        => BuildPlanFromSnapshot(contents, CapturePlanSnapshot(project), policy, exactOnly);

    /// <summary>
    /// 纯函数规划：只读 <paramref name="snapshot"/> 与补丁内容，不读写任何 live Segment/项目集合，可在后台线程安全调用。
    /// 语义与修复前逐行扫描版本严格一致：
    ///   1) 控制码结构不一致的行在匹配前跳过（计入 ControlCodeSkipped，不参与任何匹配）；
    ///   2) 第一遍：File(规范化、忽略大小写)+Locator+Original 精确命中，对全部命中候选按项目原顺序逐条应用；
    ///   3) 第二遍（仅 exactOnly=false，默认）：第一遍未命中（且非控制码跳过）的行，按 Original 对全部未排除同原文段落按项目原顺序逐条应用；
    ///      exactOnly=true 时跳过第二遍：精确未命中的行不回退按原文回填，不写任何段；
    ///   4) 仍未命中的行计入 Missing。
    /// 索引用字典把每行对全部 segments 的扫描降为 O(segments) 建索引 + O(rows + 命中数)；候选列表保持项目原顺序，
    /// 同样的行顺序与 ApplyRow 状态机保证计数（Filled/Updated/ExistingKept/AlreadySame/Matched）与译文结果完全一致。
    /// </summary>
    private static Plan BuildPlanFromSnapshot(GamePatchContents contents, PlanSnapshot snapshot, string policy, bool exactOnly = false)
    {
        var plan = new Plan();
        var r = plan.Result;
        var m = contents.Manifest;
        r.Path = contents.Path;
        r.FormatVersion = m.FormatVersion;
        r.CreatedAt = m.CreatedAt;
        r.GameTitle = m.GameTitle ?? "";
        r.Engine = m.Engine ?? "";
        r.SourceLang = m.SourceLang;
        r.TargetLang = m.TargetLang;
        r.GameIdHint = m.GameId ?? "";
        r.ArchiveSha256 = contents.ArchiveSha256;
        r.DryRun = true;
        r.ExactOnly = exactOnly;
        r.RowsTotal = contents.Rows.Count;

        if (!string.Equals(Lang(m.SourceLang), Lang(snapshot.SourceLang), StringComparison.Ordinal) ||
            !string.Equals(Lang(m.TargetLang), Lang(snapshot.TargetLang), StringComparison.Ordinal))
        {
            r.LanguageMismatch = true;
            r.Missing = contents.Rows.Count;
            r.Summary = BuildSummary(r, snapshot.SourceLang, snapshot.TargetLang, applied: false);
            return plan;
        }

        // 两个索引都只收未排除段落，并按项目顺序追加候选（与旧版 Where 枚举顺序一致）。
        var exactIndex = new Dictionary<ExactKey, List<SegmentView>>(ExactKeyComparer.Instance);
        var originalIndex = new Dictionary<string, List<SegmentView>>(StringComparer.Ordinal);
        var viewsBySegment = new Dictionary<Segment, SegmentView>(snapshot.Segments.Count);
        foreach (var view in snapshot.Segments)
        {
            viewsBySegment.TryAdd(view.Segment, view);
            if (view.Excluded) continue;
            var exactKey = new ExactKey(view.NormalizedFile, view.Locator, view.Original);
            if (!exactIndex.TryGetValue(exactKey, out var exactBucket))
                exactIndex[exactKey] = exactBucket = new List<SegmentView>();
            exactBucket.Add(view);
            if (!originalIndex.TryGetValue(view.Original, out var originalBucket))
                originalIndex[view.Original] = originalBucket = new List<SegmentView>();
            originalBucket.Add(view);
        }

        var planned = new Dictionary<Segment, string>();
        // F-27：每段最终只有一个状态：Filled / Updated / Kept / AlreadySame（或未命中/改回原值则不计）。
        // planned = 该段当前计划写入的最终译文；sawKept/sawSame 仅记录“不改写”的原因，最终统一由下面的分类产生互斥集合。
        var sawKept = new HashSet<Segment>();
        var sawSame = new HashSet<Segment>();
        var touched = new HashSet<Segment>();
        var exactTouched = new HashSet<Segment>();
        var fallbackTouched = new HashSet<Segment>();

        void ApplyRow(GamePatchRow row, List<SegmentView> candidates)
        {
            foreach (var view in candidates)
            {
                var seg = view.Segment;
                touched.Add(seg);
                var cur = planned.TryGetValue(seg, out var v) ? v : view.Translated;
                if (string.IsNullOrWhiteSpace(cur))
                {
                    planned[seg] = row.Translated;
                    sawSame.Remove(seg);
                    sawKept.Remove(seg);
                }
                else if (string.Equals(cur, row.Translated, StringComparison.Ordinal))
                {
                    sawSame.Add(seg);
                }
                else if (policy == PolicyOverwriteExisting)
                {
                    planned[seg] = row.Translated;
                    sawSame.Remove(seg);
                    sawKept.Remove(seg);
                }
                else
                {
                    sawKept.Add(seg);
                }
            }
        }

        var rows = contents.Rows;
        var handled = new bool[rows.Count];
        int matched = 0;
        int matchedExact = 0;
        int matchedFallback = 0;

        // 第一遍：优先 File + Locator + Original 精确匹配（只填这些精确定位条目）。
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (!ControlStructurePreserved(row.Original, row.Translated))
            {
                r.ControlCodeSkipped++;
                if (r.ControlCodeSamples.Count < 5)
                    r.ControlCodeSamples.Add($"{row.File}:{row.Locator} 「{ShortPreview(row.Original)}」→「{ShortPreview(row.Translated)}」（控制码结构不一致）");
                handled[i] = true;
                continue;
            }
            if (exactIndex.TryGetValue(new ExactKey(row.File ?? "", row.Locator ?? "", row.Original ?? ""), out var exact) && exact.Count > 0)
            {
                foreach (var view in exact) exactTouched.Add(view.Segment);
                ApplyRow(row, exact);
                matched++;
                matchedExact++;
                handled[i] = true;
            }
        }
        // 第二遍：默认（ExactOnly=false）没有 File+Locator 精确命中的行，按相同 Original（+语言对已在上面校验）填充当前项目里所有同原文出现处。
        // ExactOnly=true 时整段跳过：无精确命中的行不回退按原文回填，统一计入 Missing（不写任何段，F28 回填风险统计保持为 0）。
        if (!exactOnly)
        {
            for (var i = 0; i < rows.Count; i++)
            {
                if (handled[i]) continue;
                var row = rows[i];
                if (originalIndex.TryGetValue(row.Original ?? "", out var fallback) && fallback.Count > 0)
                {
                    foreach (var view in fallback) fallbackTouched.Add(view.Segment);
                    var rowFile = NormalizeFile(row.File);
                    var rowLocator = row.Locator ?? "";
                    if (fallback.Any(v => !string.Equals(v.NormalizedFile, rowFile, StringComparison.OrdinalIgnoreCase)))
                        r.FallbackCrossFileRows++;
                    if (fallback.Any(v => !string.Equals(v.Locator, rowLocator, StringComparison.Ordinal)))
                        r.FallbackCrossLocatorRows++;
                    if (fallback.Count > 1)
                        r.FallbackMultiCandidateRows++;
                    var distinctExisting = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var v in fallback)
                        if (!string.IsNullOrWhiteSpace(v.Translated)) distinctExisting.Add(v.Translated);
                    if (distinctExisting.Count > 1)
                        r.FallbackAmbiguousRows++;
                    ApplyRow(row, fallback);
                    matched++;
                    matchedFallback++;
                    handled[i] = true;
                }
            }
        }
        for (var i = 0; i < rows.Count; i++)
        {
            if (handled[i]) continue;
            var row = rows[i];
            r.Missing++;
            if (r.MissingSamples.Count < 5)
                r.MissingSamples.Add($"{row.File}:{row.Locator} 「{ShortPreview(row.Original)}」");
        }

        // F-27：依据“原译文 → 最终计划译文”统一归类，保证 Filled/Updated/ExistingKept/AlreadySame 四个集合互不相交，
        // 且 Filled + Updated == plan.Changes.Count == ChangedSegments（不含改回原值的段）。
        var filled = new HashSet<Segment>();
        var updated = new HashSet<Segment>();
        var kept = new HashSet<Segment>();
        var same = new HashSet<Segment>();
        foreach (var kv in planned)
        {
            var seg = kv.Key;
            var view = viewsBySegment[seg];
            var old = view.Translated;
            if (string.Equals(old, kv.Value, StringComparison.Ordinal))
            {
                // 最终值等于原译文（例如先被覆盖后又改回原值）：没有实际变更，不重复计入 Filled/Updated。
                if (sawKept.Contains(seg)) kept.Add(seg);
                else if (sawSame.Contains(seg)) same.Add(seg);
                continue;
            }
            if (string.IsNullOrWhiteSpace(old)) filled.Add(seg);
            else updated.Add(seg);
            plan.Changes.Add(new Change
            {
                Segment = seg, OldTranslated = old, OldFailed = view.Failed, OldError = view.Error, NewTranslated = kv.Value
            });
        }
        foreach (var seg in touched)
        {
            if (planned.ContainsKey(seg)) continue;
            if (sawKept.Contains(seg)) kept.Add(seg);
            else if (sawSame.Contains(seg)) same.Add(seg);
        }
        r.Matched = matched;
        r.MatchedExact = matchedExact;
        r.MatchedByOriginalFallback = matchedFallback;
        r.ExactMatchedSegments = exactTouched.Count;
        r.FallbackMatchedSegments = fallbackTouched.Count;
        r.FallbackChangedSegments = fallbackTouched.Count(s => filled.Contains(s) || updated.Contains(s));
        r.Filled = filled.Count;
        r.Updated = updated.Count;
        r.ExistingKept = kept.Count;
        r.AlreadySame = same.Count;
        r.ExistingChanged = r.Updated + r.ExistingKept;
        r.ChangedSegments = plan.Changes.Count;
        r.Summary = BuildSummary(r, snapshot.SourceLang, snapshot.TargetLang, applied: false);
        return plan;
    }

    private static string BuildSummary(GamePatchImportResult r, string projectSourceLang, string projectTargetLang, bool applied)
    {
        if (r.LanguageMismatch)
            return $"语言对不匹配：补丁为 {r.SourceLang}→{r.TargetLang}，当前项目为 {projectSourceLang}→{projectTargetLang}，不会导入任何译文（项目未改动）。";
        var sb = new StringBuilder();
        sb.Append(applied ? "已导入汉化补丁：" : "预检汉化补丁：");
        if (r.ExactOnly) sb.Append("仅精确匹配（File+Locator）模式，未命中行不回退按原文回填；");
        sb.Append($"补丁匹配 {r.Matched}/{r.RowsTotal} 行，未匹配忽略 {r.Missing} 行；");
        sb.Append(applied
            ? $"新填充 {r.Filled} 条、覆盖 {r.Updated} 条"
            : $"{r.Filled} 条未译将被填充、{r.ExistingKept} 条已有译文将被保留（不同）");
        if (applied) sb.Append($"、保留已有 {r.ExistingKept} 条");
        sb.Append($"、已相同 {r.AlreadySame} 条");
        if (r.ExistingChanged > 0) sb.Append($"（已有译文不同共 {r.ExistingChanged} 条）");
        sb.Append($"；行匹配分项：精确匹配(File+Locator) {r.MatchedExact} 行 / 按原文回填 {r.MatchedByOriginalFallback} 行");
        if (r.MatchedByOriginalFallback > 0)
        {
            sb.Append($"（精确匹配命中 {r.ExactMatchedSegments} 段；按原文回填命中 {r.FallbackMatchedSegments} 段，其中{(applied ? "已写入" : "预计写入")} {r.FallbackChangedSegments} 段）");
            sb.Append("；风险提示：按原文回填只按相同原文匹配、忽略文件/上下文，可能串到不同角色/上下文的同原文段");
            var risks = new List<string>();
            if (r.FallbackCrossFileRows > 0) risks.Add($"跨文件 {r.FallbackCrossFileRows} 行");
            if (r.FallbackCrossLocatorRows > 0) risks.Add($"位置(Locator)不同 {r.FallbackCrossLocatorRows} 行");
            if (r.FallbackMultiCandidateRows > 0) risks.Add($"一行命中多段 {r.FallbackMultiCandidateRows} 行");
            if (r.FallbackAmbiguousRows > 0) risks.Add($"同原文已有多种译文 {r.FallbackAmbiguousRows} 行");
            if (risks.Count > 0) sb.Append("（" + string.Join("、", risks) + "）");
            sb.Append("，请核对");
        }
        if (r.ControlCodeSkipped > 0) sb.Append($"；控制码结构不一致跳过 {r.ControlCodeSkipped} 行");
        if (r.MissingSamples.Count > 0) sb.Append("；未匹配示例：" + string.Join("；", r.MissingSamples));
        if (r.ControlCodeSamples.Count > 0) sb.Append("；控制码跳过示例：" + string.Join("；", r.ControlCodeSamples));
        if (applied && r.ChangedSegments > 0 && r.Saved) sb.Append("；已保存到项目文件（未修改游戏文件）");
        if (applied && r.ChangedSegments == 0) sb.Append("；没有需要应用的变更");
        return sb.ToString();
    }

    /// <summary>调用线程（await 续体）上校验：live 项目自快照以来没有任何影响规划的改动（引用、顺序、译文、失败状态、定位、语言对）。</summary>
    private static bool IsSnapshotCurrent(PlanSnapshot snapshot, TranslationProject project)
    {
        if (!string.Equals(snapshot.SourceLang, project.SourceLang ?? "", StringComparison.Ordinal) ||
            !string.Equals(snapshot.TargetLang, project.TargetLang ?? "", StringComparison.Ordinal))
            return false;
        var segments = project.Segments;
        if (segments is null) return false;
        var index = 0;
        foreach (var seg in segments)
        {
            if (seg is null) continue;
            if (index >= snapshot.Segments.Count) return false;
            var view = snapshot.Segments[index++];
            if (!ReferenceEquals(view.Segment, seg)) return false;
            if (view.Excluded != seg.Excluded || view.Failed != seg.Failed) return false;
            if (!string.Equals(view.Translated, seg.Translated ?? "", StringComparison.Ordinal) ||
                !string.Equals(view.Error, seg.Error ?? "", StringComparison.Ordinal) ||
                !string.Equals(view.Original, seg.Original ?? "", StringComparison.Ordinal) ||
                !string.Equals(view.Locator, seg.Locator ?? "", StringComparison.Ordinal) ||
                !string.Equals(view.NormalizedFile, NormalizeFile(seg.File), StringComparison.Ordinal))
                return false;
        }
        return index == snapshot.Segments.Count;
    }

    /// <summary>
    /// 只读预检：读取校验补丁包并按当前项目计算匹配与冲突统计，绝不修改项目/磁盘。
    /// 返回结果的 DryRun=true，Saved=false；Filled/Updated/ExistingKept/AlreadySame/Missing/ControlCodeSkipped/LanguageMismatch 等可供确认弹窗显示。
    /// </summary>
    public static GamePatchImportResult Preview(string path, TranslationProject project, GamePatchImportStrategy? strategy = null, GamePatchLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        var policy = NormalizePolicy(strategy?.ExistingPolicy);
        var exactOnly = strategy?.ExactOnly ?? false;
        var contents = ReadAndVerify(path, limits ?? new GamePatchLimits());
        var plan = BuildPlan(contents, project, policy, exactOnly);
        plan.Result.DryRun = true;
        plan.Result.Saved = false;
        return plan.Result;
    }

    /// <summary>
    /// 导入补丁到当前项目：先在内存填充/覆盖，再 await 保存（默认 ProjectSaveQueue.Enqueue）；失败/冲突回滚内存并抛 GamePatchSaveException。
    /// 不会修改游戏文件、不调用翻译服务、不动机翻缓存/人工 TM。expectedArchiveSha256 用于发现“预检后补丁包被替换”。
    /// 线程模型：调用线程只做 O(segments) 的轻量快照；ZIP 解压、SHA-256 校验与匹配规划都在 Task.Run 后台线程上基于该快照计算。
    /// await 默认捕获调用方同步上下文：WPF 下回到 UI 线程后才写 Segment（触发 PropertyChanged）、入队 ProjectSaveQueue.Enqueue
    /// 与失败回滚，因此不后台触碰 UI 绑定对象/集合。后台计算期间若项目被并发修改，会在调用线程检测并丢弃旧计划，
    /// 重新后台规划；极少见的持续并发修改则退回调用线程同步规划，绝不把基于过期快照的译文写回。
    /// </summary>
    public static async Task<GamePatchImportResult> ImportAsync(
        string path, TranslationProject project, GamePatchImportStrategy? strategy = null, GamePatchLimits? limits = null,
        Func<TranslationProject, Task<bool>>? persist = null, string? expectedArchiveSha256 = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        var policy = NormalizePolicy(strategy?.ExistingPolicy);
        var exactOnly = strategy?.ExactOnly ?? false;
        var limitOptions = limits ?? new GamePatchLimits();
        var snapshot = CapturePlanSnapshot(project);
        var firstSnapshot = snapshot; // 固定首个后台任务的快照引用，避免闭包捕获随后可能重算而重新赋值的局部变量

        // 解压 + SHA-256 + 逐行 JSON 校验 + 索引匹配全部离开调用线程；项目对象只在下面的调用线程续体中读写。
        var (contents, plan) = await Task.Run(() =>
        {
            var c = ReadAndVerify(path, limitOptions);
            if (!string.IsNullOrWhiteSpace(expectedArchiveSha256) &&
                !string.Equals(expectedArchiveSha256.Trim(), c.ArchiveSha256, StringComparison.OrdinalIgnoreCase))
                throw Fail("patch_changed", "补丁包在预检后已发生变化（SHA-256 不一致），请重新预检");
            return (Contents: c, Plan: BuildPlanFromSnapshot(c, firstSnapshot, policy, exactOnly));
        });

        // 回到调用方上下文后确认项目未在后台计算期间被改动；若改动则丢弃旧计划并按新状态重新后台规划。
        for (var retry = 0; !IsSnapshotCurrent(snapshot, project); retry++)
        {
            snapshot = CapturePlanSnapshot(project);
            if (retry >= 2)
            {
                // 持续并发修改的极端情形：在调用线程同步规划（与修复前行为一致），保证结果始终针对最新状态。
                plan = BuildPlanFromSnapshot(contents, snapshot, policy, exactOnly);
                break;
            }
            var pending = snapshot;
            plan = await Task.Run(() => BuildPlanFromSnapshot(contents, pending, policy, exactOnly));
        }

        var r = plan.Result;
        r.DryRun = false;
        if (r.LanguageMismatch) { r.Saved = false; return r; }
        if (plan.Changes.Count == 0)
        {
            r.Saved = false;
            r.Summary = BuildSummary(r, snapshot.SourceLang, snapshot.TargetLang, applied: true);
            return r;
        }

        // 以下均在 await 续体所在上下文（WPF 下为 UI 线程）同步完成：应用、入队保存、失败回滚。
        var rejectedTemplates = plan.Changes.Count(c =>
            !GTBox.Core.Translation.TemplatePlaceholderGuard.IsAcceptableSegment(c.Segment.Kind, c.Segment.Original, c.NewTranslated));
        if (rejectedTemplates > 0)
        {
            r.Saved = false;
            r.RejectedTemplates = rejectedTemplates;
            r.Summary = $"补丁导入被拒绝：{rejectedTemplates} 条动态模板译文占位符非法（须保留相同 ⟦n⟧ 编号集合且每个恰好一次），已保留全部原译文、未改动项目。";
            GTBox.Core.Log.Warn(r.Summary);
            return r;
        }
        foreach (var c in plan.Changes)
        {
            c.Segment.Translated = c.NewTranslated;
            c.Segment.Failed = false;
            c.Segment.Error = "";
        }
        bool ok;
        try
        {
            var save = persist ?? (p => ProjectSaveQueue.Enqueue(p, "import-game-patch"));
            ok = await save(project);
        }
        catch (Exception ex)
        {
            Rollback(plan);
            throw new GamePatchSaveException("保存导入的汉化补丁失败，已回滚内存，项目文件未被覆盖：" + ex.Message, ex);
        }
        if (!ok)
        {
            Rollback(plan);
            throw new GamePatchSaveException("保存导入的汉化补丁失败或遇到项目版本冲突，已回滚内存，项目文件未被覆盖。请重新加载项目后再试。");
        }
        r.Saved = true;
        r.DryRun = false;
        r.Summary = BuildSummary(r, snapshot.SourceLang, snapshot.TargetLang, applied: true);
        return r;
    }

    private static void Rollback(Plan plan)
    {
        foreach (var c in plan.Changes)
        {
            c.Segment.Translated = c.OldTranslated;
            c.Segment.Failed = c.OldFailed;
            c.Segment.Error = c.OldError;
        }
    }
}
