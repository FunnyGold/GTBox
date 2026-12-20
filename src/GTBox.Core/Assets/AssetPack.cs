using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.Core.Assets;

/// <summary>资产包校验/格式错误。Code 为稳定的机器可读原因（path_traversal / checksum_mismatch / too_many_entries ...）。</summary>
public sealed class AssetPackValidationException : Exception
{
    public string Code { get; }
    public AssetPackValidationException(string code, string message) : base(message) { Code = code; }
}

/// <summary>资产包读取边界（防 zip 炸弹/超大文件/条目洪水）。检查同时使用 ZIP 声明值与实际解压字节数。</summary>
public sealed class AssetPackLimits
{
    public long MaxArchiveBytes { get; set; } = 16L * 1024 * 1024;
    public int MaxEntries { get; set; } = 16;
    public long MaxEntryUncompressedBytes { get; set; } = 8L * 1024 * 1024;
    public long MaxTotalUncompressedBytes { get; set; } = 16L * 1024 * 1024;
    /// <summary>单个条目 解压大小/压缩大小 的最大倍率；超过视为 zip 炸弹。</summary>
    public int MaxCompressionRatio { get; set; } = 200;
    public int MaxGlossaryEntries { get; set; } = 50_000;
    public int MaxTmEntries { get; set; } = 100_000;
    /// <summary>单个文本字段最大字符数。</summary>
    public int MaxFieldChars { get; set; } = 32_000;
}

public sealed class AssetPackFileRef
{
    public string Path { get; set; } = "";
    public long Size { get; set; }
    public string Sha256 { get; set; } = "";
}

public sealed class AssetPackManifest
{
    public string Format { get; set; } = "";
    public int FormatVersion { get; set; }
    public int MinReaderVersion { get; set; }
    public long CreatedAt { get; set; }
    public string App { get; set; } = "";
    /// <summary>可选游戏名（仅当导出方显式 IncludeGameTitle=true 时写出；绝不含磁盘路径）。</summary>
    public string? GameTitle { get; set; }
    public int GlossaryCount { get; set; }
    public int TmCount { get; set; }
    public List<AssetPackFileRef> Files { get; set; } = new();
}

/// <summary>资产包里的术语条目：只含可携带字段（不含本机 GameId/Hits/历史统计）。</summary>
public sealed class AssetPackGlossaryItem
{
    public string Source { get; set; } = "";
    public string Target { get; set; } = "";
    public string Category { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public string Note { get; set; } = "";
    public bool CaseSensitive { get; set; }
    public string Aliases { get; set; } = "";
    public bool Locked { get; set; }
    /// <summary>global = 全局；project = 导出时的当前项目（导入时映射到目标项目）。</summary>
    public string Scope { get; set; } = "global";
}

/// <summary>资产包里的一行翻译记忆（tm.jsonl）。</summary>
public sealed class AssetPackTmItem
{
    public string Original { get; set; } = "";
    public string Translated { get; set; } = "";
    public string SourceLang { get; set; } = "";
    public string TargetLang { get; set; } = "";
    /// <summary>project = 来自/面向项目；global = 全局记忆。</summary>
    public string Scope { get; set; } = "project";
    public string GameTitle { get; set; } = "";
    public string Engine { get; set; } = "";
    public long CreatedAt { get; set; }
}

public sealed class AssetPackOptions
{
    public bool IncludeGlossary { get; set; } = true;
    public bool IncludeTranslationMemory { get; set; } = true;
    /// <summary>术语导出范围：all（全库）/ global（仅全局）/ project（仅当前项目）。</summary>
    public string GlossaryScope { get; set; } = "all";
    /// <summary>TM 导出范围：project（当前项目已译条目 + 本项目的本地 TM）/ all（额外包含全局 TM）。</summary>
    public string TmScope { get; set; } = "project";
    /// <summary>是否把游戏名写进包（默认不写，保护隐私）。</summary>
    public bool IncludeGameTitle { get; set; }
    /// <summary>覆盖包内游戏名；空则用 project.GameTitle（仅 IncludeGameTitle=true 时生效）。</summary>
    public string? GameTitle { get; set; }
    public AssetPackLimits Limits { get; set; } = new();
}

public sealed class AssetPackExportResult
{
    public string Path { get; set; } = "";
    public int FormatVersion { get; set; } = AssetPack.FormatVersion;
    public long CreatedAt { get; set; }
    public int GlossaryCount { get; set; }
    public int TmCount { get; set; }
    public int SkippedEmpty { get; set; }
    public int DuplicatesRemoved { get; set; }
    public long Bytes { get; set; }
    public string ArchiveSha256 { get; set; } = "";
    public string Summary { get; set; } = "";
}

public sealed class AssetPackImportStrategy
{
    /// <summary>术语冲突策略：skip（只新增，已有同原文+同作用域条目保持不变）| overwrite（覆盖未锁定条目；锁定条目始终跳过）。</summary>
    public string GlossaryConflict { get; set; } = "skip";
    /// <summary>术语导入范围：all / global（只导全局条目）/ project（只导项目条目，映射到 CurrentGameId）。</summary>
    public string GlossaryScope { get; set; } = "all";
    /// <summary>TM 落点：project（包内 project 条目绑定到 CurrentGameId）| global（全部作为全局 TM）。包内 global 条目始终为全局。</summary>
    public string TmScope { get; set; } = "project";
    public bool ImportGlossary { get; set; } = true;
    public bool ImportTranslationMemory { get; set; } = true;
    /// <summary>当前项目 Id：导入的术语/TM 绑定到它。</summary>
    public string? CurrentGameId { get; set; }
    public string? CurrentGameTitle { get; set; }
    /// <summary>只计算变更与校验，不改内存/磁盘。</summary>
    public bool DryRun { get; set; }
}

public sealed class AssetPackImportResult
{
    public string Path { get; set; } = "";
    public int FormatVersion { get; set; }
    public long CreatedAt { get; set; }
    public string GameTitle { get; set; } = "";
    public bool DryRun { get; set; }
    public long ArchiveBytes { get; set; }
    public string ArchiveSha256 { get; set; } = "";
    /// <summary>本次生效的术语冲突策略（规范化）：skip=仅新增；overwrite=覆盖未锁定同作用域条目。</summary>
    public string GlossaryConflictPolicy { get; set; } = "";
    /// <summary>本次生效的术语导入范围（规范化）：all / global / project。</summary>
    public string GlossaryScopePolicy { get; set; } = "";
    public int GlossaryAdded { get; set; }
    public int GlossaryUpdated { get; set; }
    public int GlossaryUnchanged { get; set; }
    public int GlossaryConflictsSkipped { get; set; }
    public int GlossaryLockedSkipped { get; set; }
    public int GlossaryScopeSkipped { get; set; }
    public int GlossaryNoProjectSkipped { get; set; }
    public int GlossaryDuplicatesSkipped { get; set; }
    public int TmAdded { get; set; }
    public int TmUpdated { get; set; }
    public int TmUnchanged { get; set; }
    public int TmSkippedOlder { get; set; }
    public int TmInvalidSkipped { get; set; }
    public int TmNoProjectSkipped { get; set; }
    public int TotalChanges => GlossaryAdded + GlossaryUpdated + TmAdded + TmUpdated;
    public string Summary { get; set; } = "";
}

/// <summary>已通过完整校验的资产包内容（只读视图）。</summary>
public sealed class AssetPackContents
{
    public AssetPackManifest Manifest { get; set; } = new();
    public List<AssetPackGlossaryItem> Glossary { get; set; } = new();
    public List<AssetPackTmItem> Tm { get; set; } = new();
    public long ArchiveBytes { get; set; }
    public string ArchiveSha256 { get; set; } = "";
    public string Path { get; set; } = "";
}

/// <summary>
/// GTBox 翻译记忆 + 术语资产包（.gtbpack，标准 ZIP，也接受 .zip 扩展名）。
/// 布局（全部为扁平条目名，不允许目录/盘符/相对路径）：
///   manifest.json   格式/版本/条目计数/文件清单(大小+SHA-256)
///   glossary.json   可选，术语数组
///   tm.jsonl        可选，每行一条 JSON 翻译记忆
/// 写入：同目录临时文件 → 原子替换；读取：先完整校验所有文件、哈希与计数，再两阶段导入；
/// 任何校验失败都在修改现有术语表/TM 之前抛出，不改动旧数据。
/// </summary>
public static class AssetPack
{
    public const string FormatName = "gtbox-asset-pack";
    public const int FormatVersion = 1;
    public const int ReaderVersion = 1;
    public const string Extension = ".gtbpack";
    public const string ManifestEntry = "manifest.json";
    public const string GlossaryEntryName = "glossary.json";
    public const string TmEntryName = "tm.jsonl";

    private static readonly HashSet<string> AllowedEntries = new(StringComparer.Ordinal) { ManifestEntry, GlossaryEntryName, TmEntryName };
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

    private static AssetPackValidationException Fail(string code, string message) => new(code, message);

    private static string Lang(string? s) => (s ?? "").Trim().ToLowerInvariant();

    private static string Cut(string? s, int max)
    {
        s ??= "";
        return s.Length <= max ? s : s[..max];
    }

    private static string Required(string? s, string field, int maxChars)
    {
        s ??= "";
        if (s.Length > maxChars) throw Fail("field_too_long", $"{field} 超过 {maxChars} 字符上限");
        return s;
    }

    // ═══════════════════════════ 导出 ═══════════════════════════

    public static AssetPackExportResult Export(
        string path, TranslationProject? project, GlossaryStore? glossary, TranslationMemoryStore? tm = null,
        AssetPackOptions? options = null)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("导出路径不能为空", nameof(path));
        options ??= new AssetPackOptions();
        var limits = options.Limits ?? new AssetPackLimits();
        if (!options.IncludeGlossary && !options.IncludeTranslationMemory)
            throw new ArgumentException("术语表与翻译记忆至少包含一项", nameof(options));
        if (options.IncludeGlossary && glossary is null)
            throw new ArgumentNullException(nameof(glossary), "导出术语需要 GlossaryStore");

        var gScope = (options.GlossaryScope ?? "all").Trim().ToLowerInvariant();
        if (gScope is not ("all" or "global" or "project"))
            throw new ArgumentException("GlossaryScope 只能是 all / global / project", nameof(options));
        var tmScope = (options.TmScope ?? "project").Trim().ToLowerInvariant();
        if (tmScope is not ("project" or "all"))
            throw new ArgumentException("TmScope 只能是 project / all", nameof(options));

        var fullPath = Path.GetFullPath(path);
        if (Directory.Exists(fullPath)) throw new IOException("导出路径是一个目录：" + fullPath);
        var now = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        var gameTitle = options.IncludeGameTitle
            ? Cut(options.GameTitle ?? project?.GameTitle ?? "", 200)
            : "";
        if (string.IsNullOrWhiteSpace(gameTitle)) gameTitle = "";

        var skippedEmpty = 0;
        var duplicates = 0;

        // ── 术语：只带可携带字段；不写本机 GameId/Hits/History ──
        var glossaryItems = new List<AssetPackGlossaryItem>();
        if (options.IncludeGlossary)
        {
            // 经 GlossaryStore 的受锁快照读取，避免与后台导入/保存交错读出半更新列表（F-08）。
            var entries = glossary!.SnapshotEntries();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var e in entries)
            {
                if (e is null || string.IsNullOrWhiteSpace(e.Source)) { skippedEmpty++; continue; }
                var isGlobal = string.IsNullOrWhiteSpace(e.GameId);
                if (gScope == "global" && !isGlobal) continue;
                if (gScope == "project" && (isGlobal || project is null ||
                    !string.Equals(e.GameId, project.GameId, StringComparison.OrdinalIgnoreCase))) continue;

                var source = Required(e.Source.Trim(), "术语原文", limits.MaxFieldChars);
                var target = Required(e.Target ?? "", "术语译文", limits.MaxFieldChars);
                var item = new AssetPackGlossaryItem
                {
                    Source = source,
                    Target = target,
                    Category = Cut(e.Category, limits.MaxFieldChars),
                    Enabled = e.Enabled,
                    Note = Cut(e.Note, limits.MaxFieldChars),
                    CaseSensitive = e.CaseSensitive,
                    Aliases = Cut(e.Aliases, limits.MaxFieldChars),
                    Locked = e.Locked,
                    Scope = isGlobal ? "global" : "project"
                };
                if (!seen.Add(source + "\u0001" + item.Scope)) { duplicates++; continue; }
                glossaryItems.Add(item);
            }
            if (glossaryItems.Count > limits.MaxGlossaryEntries)
                throw Fail("too_many_entries", $"术语条目 {glossaryItems.Count} 超过上限 {limits.MaxGlossaryEntries}");
        }

        // ── 翻译记忆：只来自项目已译段落 + 本地人工 TM，绝不读取机翻缓存 ──
        var tmItems = new List<AssetPackTmItem>();
        var tmIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        if (options.IncludeTranslationMemory)
        {
            void AddTm(string? original, string? translated, string? src, string? tgt, string scope,
                string? itemTitle, string? engine, long createdAt)
            {
                if (string.IsNullOrWhiteSpace(original) || string.IsNullOrWhiteSpace(translated)) { skippedEmpty++; return; }
                if (!LooksLikeLanguageTag(src) || !LooksLikeLanguageTag(tgt)) { skippedEmpty++; return; }
                var item = new AssetPackTmItem
                {
                    Original = Required(original, "TM 原文", limits.MaxFieldChars),
                    Translated = Required(translated, "TM 译文", limits.MaxFieldChars),
                    SourceLang = src!.Trim(),
                    TargetLang = tgt!.Trim(),
                    Scope = scope,
                    GameTitle = options.IncludeGameTitle ? Cut(itemTitle ?? gameTitle, 200) : "",
                    Engine = Cut(engine ?? "", 64),
                    CreatedAt = createdAt > 0 ? createdAt : now
                };
                var key = Lang(item.SourceLang) + "|" + Lang(item.TargetLang) + "|" + item.Original;
                if (tmIndex.TryGetValue(key, out var idx))
                {
                    duplicates++;
                    var old = tmItems[idx];
                    bool replace;
                    if (old.Scope == "global" && item.Scope == "project") replace = true;           // 项目条目更具体
                    else if (old.Scope == "project" && item.Scope == "global") replace = item.CreatedAt > old.CreatedAt;
                    else replace = item.CreatedAt >= old.CreatedAt;                               // 同作用域：较新/后出现者胜
                    if (replace) tmItems[idx] = item;
                }
                else
                {
                    tmIndex[key] = tmItems.Count;
                    tmItems.Add(item);
                }
            }

            var fallbackTime = project is { UpdatedAt: > 0 } ? project.UpdatedAt : now;
            // 先放本地 TM（项目作用域 + 可选全局），再放项目段落：同一原文冲突时较新者/项目当前译文胜出。
            if (tm is not null)
            {
                foreach (var e in tm.Snapshot().OrderBy(x => x.CreatedAt))
                {
                    if (e is null || string.IsNullOrWhiteSpace(e.Original) || string.IsNullOrWhiteSpace(e.Translated)) continue;
                    var isGlobal = string.IsNullOrWhiteSpace(e.GameId);
                    if (isGlobal)
                    {
                        if (tmScope != "all") continue;
                    }
                    else if (project is null || !string.Equals(e.GameId, project.GameId, StringComparison.OrdinalIgnoreCase))
                        continue;
                    AddTm(e.Original, e.Translated, e.SourceLang, e.TargetLang, isGlobal ? "global" : "project",
                        e.GameTitle, e.Engine, e.CreatedAt > 0 ? e.CreatedAt : fallbackTime);
                }
            }
            if (project is not null)
            {
                foreach (var seg in project.Segments)
                {
                    if (seg is null) continue;
                    if (string.IsNullOrWhiteSpace(seg.Original) || string.IsNullOrWhiteSpace(seg.Translated)) { skippedEmpty++; continue; }
                    AddTm(seg.Original, seg.Translated, project.SourceLang, project.TargetLang, "project",
                        gameTitle, project.EngineId, fallbackTime);
                }
            }
            if (tmItems.Count > limits.MaxTmEntries)
                throw Fail("too_many_entries", $"翻译记忆条目 {tmItems.Count} 超过上限 {limits.MaxTmEntries}");
        }

        // ── 组装三个文件 ──
        var fileRefs = new List<AssetPackFileRef>();
        byte[]? glossaryBytes = null, tmBytes = null;
        if (options.IncludeGlossary)
        {
            glossaryBytes = Utf8NoBom.GetBytes(JsonSerializer.Serialize(glossaryItems, JsonOpts));
            fileRefs.Add(MakeFileRef(GlossaryEntryName, glossaryBytes));
        }
        if (options.IncludeTranslationMemory)
        {
            var sb = new StringBuilder();
            foreach (var item in tmItems) sb.Append(JsonSerializer.Serialize(item, JsonOpts)).Append('\n');
            tmBytes = Utf8NoBom.GetBytes(sb.ToString());
            fileRefs.Add(MakeFileRef(TmEntryName, tmBytes));
        }
        var manifest = new AssetPackManifest
        {
            Format = FormatName,
            FormatVersion = FormatVersion,
            MinReaderVersion = ReaderVersion,
            CreatedAt = now,
            App = "GTBox",
            GameTitle = gameTitle.Length > 0 ? gameTitle : null,
            GlossaryCount = glossaryItems.Count,
            TmCount = tmItems.Count,
            Files = fileRefs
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
                if (glossaryBytes is not null) WriteEntry(zip, GlossaryEntryName, glossaryBytes);
                if (tmBytes is not null) WriteEntry(zip, TmEntryName, tmBytes);
                fs.Flush(true);
            }
            AtomicMove(tmp, fullPath);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }

        var fi = new FileInfo(fullPath);
        string sha;
        using (var read = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            sha = Convert.ToHexString(SHA256.HashData(read)).ToLowerInvariant();

        return new AssetPackExportResult
        {
            Path = fullPath,
            FormatVersion = FormatVersion,
            CreatedAt = now,
            GlossaryCount = glossaryItems.Count,
            TmCount = tmItems.Count,
            SkippedEmpty = skippedEmpty,
            DuplicatesRemoved = duplicates,
            Bytes = fi.Length,
            ArchiveSha256 = sha,
            Summary = $"已导出资产包：术语 {glossaryItems.Count} 条、翻译记忆 {tmItems.Count} 条" +
                      (duplicates > 0 ? $"（去重 {duplicates} 条）" : "") +
                      (skippedEmpty > 0 ? $"（跳过空/未译 {skippedEmpty} 条）" : "")
        };
    }

    private static bool LooksLikeLanguageTag(string? s)
    {
        var t = (s ?? "").Trim();
        if (t.Length is < 2 or > 16) return false;
        foreach (var c in t)
            if (!(char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_')) return false;
        return true;
    }

    private static AssetPackFileRef MakeFileRef(string name, byte[] bytes)
        => new() { Path = name, Size = bytes.LongLength, Sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() };

    private static void WriteEntry(ZipArchive zip, string name, byte[] bytes)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);   // 固定时间，包内容可复现
        using var s = entry.Open();
        s.Write(bytes, 0, bytes.Length);
    }

    private static void AtomicMove(string tmp, string target)
    {
        if (File.Exists(target))
        {
            try
            {
                File.Replace(tmp, target, null, ignoreMetadataErrors: true);
                return;
            }
            catch (FileNotFoundException) { }
            catch (Exception ex) when (ex is NotSupportedException or PlatformNotSupportedException ||
                                       (ex is IOException io && ((io.HResult & 0xFFFF) is 1 or 50 or 87 or 120)))
            {
                // 某些文件系统不支持替换：回退同目录 Move 覆盖
            }
        }
        File.Move(tmp, target, true);
    }

    // ═══════════════════════════ 读取与校验 ═══════════════════════════

    /// <summary>读取并完整校验资产包；任何问题抛 AssetPackValidationException（Code 可判别）。只读，不改任何业务数据。</summary>
    public static AssetPackContents ReadAndVerify(string path, AssetPackLimits? limits = null)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("资产包路径不能为空", nameof(path));
        limits ??= new AssetPackLimits();
        var fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath)) throw new FileNotFoundException("找不到资产包文件", fullPath);

        long archiveBytes;
        string archiveSha;
        using (var fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (fs.Length > limits.MaxArchiveBytes)
                throw Fail("archive_too_large", $"资产包大小 {fs.Length} 字节超过上限 {limits.MaxArchiveBytes} 字节");
            archiveBytes = fs.Length;
            if (fs.Length < 22) throw Fail("invalid_archive", "不是有效的 ZIP/资产包（文件过小）");
            archiveSha = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
            fs.Position = 0;

            ZipArchive zip;
            try { zip = new ZipArchive(fs, ZipArchiveMode.Read, leaveOpen: true); }
            catch (Exception ex) when (ex is InvalidDataException or IOException or NotSupportedException or ArgumentException)
            {
                throw Fail("invalid_archive", "不是有效的 ZIP/资产包：" + ex.Message);
            }
            using (zip)
            {
                if (zip.Entries.Count > limits.MaxEntries)
                    throw Fail("too_many_entries", $"资产包条目数 {zip.Entries.Count} 超过上限 {limits.MaxEntries}");

                var raw = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                long total = 0;
                foreach (var entry in zip.Entries)
                {
                    var name = entry.FullName;
                    if (!IsSafeFlatName(name))
                        throw Fail("path_traversal", $"资产包含非法条目路径（拒绝目录/盘符/相对路径）：{name}");
                    if (!AllowedEntries.Contains(name))
                        throw Fail("unexpected_entry", $"资产包含未允许的条目：{name}");
                    if (raw.ContainsKey(name))
                        throw Fail("duplicate_entry", $"资产包含重复条目：{name}");
                    if (entry.Length < 0 || entry.Length > limits.MaxEntryUncompressedBytes)
                        throw Fail("entry_too_large", $"条目 {name} 声明解压大小 {entry.Length} 超过上限 {limits.MaxEntryUncompressedBytes}");
                    if (total + entry.Length > limits.MaxTotalUncompressedBytes)
                        throw Fail("archive_too_large", "资产包解压总量超过上限");
                    if (entry.CompressedLength > 0 && entry.Length > 0 &&
                        entry.Length / (double)entry.CompressedLength > limits.MaxCompressionRatio)
                        throw Fail("compression_ratio_exceeded", $"条目 {name} 压缩比过高，疑似 zip 炸弹");
                    raw[name] = ReadBounded(entry, name, limits, total);
                    total += raw[name].LongLength;
                }

                if (!raw.TryGetValue(ManifestEntry, out var manifestBytes))
                    throw Fail("missing_manifest", "资产包缺少 manifest.json");

                AssetPackManifest manifest;
                try
                {
                    var manText = DecodeUtf8(manifestBytes);
                    manifest = JsonSerializer.Deserialize<AssetPackManifest>(manText, JsonOpts)
                               ?? throw new JsonException("manifest 顶层为 null");
                }
                catch (Exception ex) when (ex is JsonException or DecoderFallbackException or NotSupportedException or ArgumentException)
                {
                    throw Fail("invalid_manifest", "manifest.json 不是有效的 JSON 清单：" + ex.Message);
                }

                if (!string.Equals(manifest.Format, FormatName, StringComparison.Ordinal))
                    throw Fail("bad_format", $"不是 GTBox 资产包（format={manifest.Format}）");
                if (manifest.FormatVersion <= 0 || manifest.MinReaderVersion <= 0 || manifest.FormatVersion > FormatVersion || manifest.MinReaderVersion > ReaderVersion)
                    throw Fail("unsupported_version", $"不支持的资产包版本：formatVersion={manifest.FormatVersion}, minReaderVersion={manifest.MinReaderVersion}（当前支持 {FormatVersion}）");
                if (manifest.CreatedAt < 0)
                    throw Fail("invalid_manifest", "manifest.createdAt 非法");
                // 清单文件列表：只允许 glossary.json / tm.jsonl；与实际条目一一对应，大小 + SHA-256 必须一致。
                if (manifest.Files is null) throw Fail("invalid_manifest", "manifest.files 缺失");
                var listed = new HashSet<string>(StringComparer.Ordinal);
                foreach (var f in manifest.Files)
                {
                    if (f is null || string.IsNullOrEmpty(f.Path) || f.Path == ManifestEntry || !AllowedEntries.Contains(f.Path))
                        throw Fail("manifest_file_list_mismatch", $"manifest.files 含非法条目：{f?.Path}");
                    if (!listed.Add(f.Path))
                        throw Fail("manifest_file_list_mismatch", $"manifest.files 重复列出：{f.Path}");
                    if (!raw.TryGetValue(f.Path, out var bytes))
                        throw Fail("missing_entry", $"manifest 列出的文件在包内不存在：{f.Path}");
                    if (f.Size != bytes.LongLength)
                        throw Fail("size_mismatch", $"文件 {f.Path} 大小不符：清单 {f.Size} / 实际 {bytes.LongLength}");
                    var expect = NormalizeSha(f.Sha256);
                    if (expect is null) throw Fail("invalid_manifest", $"文件 {f.Path} 的 sha256 字段非法");
                    var actual = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
                    if (!FixedEquals(expect, actual))
                        throw Fail("checksum_mismatch", $"文件 {f.Path} 的 SHA-256 校验失败（内容被修改或损坏）");
                }
                foreach (var name in raw.Keys)
                    if (name != ManifestEntry && !listed.Contains(name))
                        throw Fail("unlisted_entry", $"资产包含 manifest 未列出的文件：{name}");

                // 解析 glossary.json
                var glossaryItems = new List<AssetPackGlossaryItem>();
                if (raw.TryGetValue(GlossaryEntryName, out var gbytes))
                {
                    List<AssetPackGlossaryItem>? list;
                    try { list = JsonSerializer.Deserialize<List<AssetPackGlossaryItem>>(DecodeUtf8(gbytes), JsonOpts); }
                    catch (Exception ex) when (ex is JsonException or DecoderFallbackException or NotSupportedException or ArgumentException)
                    {
                        throw Fail("invalid_glossary", "glossary.json 不是有效的术语数组：" + ex.Message);
                    }
                    if (list is null) throw Fail("invalid_glossary", "glossary.json 顶层不是数组");
                    if (list.Count > limits.MaxGlossaryEntries)
                        throw Fail("too_many_entries", $"术语条目数 {list.Count} 超过上限 {limits.MaxGlossaryEntries}");
                    for (var i = 0; i < list.Count; i++)
                    {
                        var g = list[i];
                        if (g is null) throw Fail("invalid_glossary_entry", $"glossary.json 第 {i + 1} 条为空");
                        if (string.IsNullOrWhiteSpace(g.Source)) throw Fail("invalid_glossary_entry", $"glossary.json 第 {i + 1} 条原文为空");
                        if (g.Source.Length > limits.MaxFieldChars || (g.Target ?? "").Length > limits.MaxFieldChars ||
                            (g.Category ?? "").Length > limits.MaxFieldChars || (g.Note ?? "").Length > limits.MaxFieldChars ||
                            (g.Aliases ?? "").Length > limits.MaxFieldChars)
                            throw Fail("field_too_long", $"glossary.json 第 {i + 1} 条存在超长字段");
                        g.Source = g.Source.Trim();
                        g.Target ??= "";
                        g.Category ??= "";
                        g.Note ??= "";
                        g.Aliases ??= "";
                        g.Scope = NormalizeScope(g.Scope, "invalid_glossary_entry");
                        glossaryItems.Add(g);
                    }
                }
                if (manifest.GlossaryCount != glossaryItems.Count)
                    throw Fail("count_mismatch", $"manifest.glossaryCount={manifest.GlossaryCount} 与实际术语数 {glossaryItems.Count} 不一致");

                // 解析 tm.jsonl
                var tmItems = new List<AssetPackTmItem>();
                if (raw.TryGetValue(TmEntryName, out var tbytes))
                {
                    string tmText;
                    try { tmText = DecodeUtf8(tbytes); }
                    catch (DecoderFallbackException) { throw Fail("invalid_tm_entry", "tm.jsonl 不是有效的 UTF-8"); }
                    var lines = tmText.Split('\n');
                    for (var li = 0; li < lines.Length; li++)
                    {
                        var line = lines[li].TrimEnd('\r');
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        if (tmItems.Count >= limits.MaxTmEntries)
                            throw Fail("too_many_entries", $"翻译记忆条目数超过上限 {limits.MaxTmEntries}");
                        AssetPackTmItem? item;
                        try { item = JsonSerializer.Deserialize<AssetPackTmItem>(line, JsonOpts); }
                        catch (JsonException ex) { throw Fail("invalid_tm_entry", $"tm.jsonl 第 {li + 1} 行不是有效 JSON：{ex.Message}"); }
                        if (item is null) throw Fail("invalid_tm_entry", $"tm.jsonl 第 {li + 1} 行为空");
                        if (string.IsNullOrWhiteSpace(item.Original))
                            throw Fail("invalid_tm_entry", $"tm.jsonl 第 {li + 1} 行原文为空");
                        if (string.IsNullOrWhiteSpace(item.Translated))
                            throw Fail("invalid_tm_entry", $"tm.jsonl 第 {li + 1} 行译文为空（资产包不应包含未译/空译文）");
                        if (!LooksLikeLanguageTag(item.SourceLang) || !LooksLikeLanguageTag(item.TargetLang))
                            throw Fail("invalid_tm_entry", $"tm.jsonl 第 {li + 1} 行语言对缺失或非法");
                        if (item.CreatedAt < 0)
                            throw Fail("invalid_tm_entry", $"tm.jsonl 第 {li + 1} 行 createdAt 非法");
                        if (item.Original.Length > limits.MaxFieldChars || item.Translated.Length > limits.MaxFieldChars ||
                            (item.GameTitle ?? "").Length > limits.MaxFieldChars || (item.Engine ?? "").Length > limits.MaxFieldChars)
                            throw Fail("field_too_long", $"tm.jsonl 第 {li + 1} 行存在超长字段");
                        item.SourceLang = item.SourceLang.Trim();
                        item.TargetLang = item.TargetLang.Trim();
                        item.GameTitle ??= "";
                        item.Engine ??= "";
                        item.Scope = NormalizeScope(item.Scope, "invalid_tm_entry");
                        tmItems.Add(item);
                    }
                }
                if (manifest.TmCount != tmItems.Count)
                    throw Fail("count_mismatch", $"manifest.tmCount={manifest.TmCount} 与实际翻译记忆数 {tmItems.Count} 不一致");

                return new AssetPackContents
                {
                    Manifest = manifest,
                    Glossary = glossaryItems,
                    Tm = tmItems,
                    ArchiveBytes = archiveBytes,
                    ArchiveSha256 = archiveSha,
                    Path = fullPath
                };
            }
        }
    }

    /// <summary>只读预检（同 ReadAndVerify，语义化别名）。</summary>
    public static AssetPackContents Inspect(string path, AssetPackLimits? limits = null) => ReadAndVerify(path, limits);

    private static bool IsSafeFlatName(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 64) return false;
        if (name.Contains('/') || name.Contains('\\') || name.Contains(':') || name.Contains('\0')) return false;
        if (name is "." or ".." || name.StartsWith("..", StringComparison.Ordinal)) return false;
        return true;
    }

    private static byte[] ReadBounded(ZipArchiveEntry entry, string name, AssetPackLimits limits, long alreadyUsed)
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
                throw Fail("archive_too_large", "资产包实际解压总量超过上限");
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
        foreach (var c in t)
            if (!Uri.IsHexDigit(c)) return null;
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

    private static string NormalizeScope(string? scope, string errorCode)
    {
        var t = (scope ?? "").Trim().ToLowerInvariant();
        return t switch
        {
            "" or "global" => "global",
            "project" or "game" or "local" => "project",
            _ => throw Fail(errorCode, $"未知的作用域：{scope}")
        };
    }

    // ═══════════════════════════ 导入 ═══════════════════════════

    /// <summary>
    /// 两阶段导入：先完整校验资产包并生成计划（此阶段不写任何东西），再应用。
    /// 术语按策略合并进 GlossaryStore（并保存）；TM 合并进独立的 TranslationMemoryStore（不碰机翻缓存）。
    /// 失败时回滚内存与已落盘部分。
    /// </summary>
    public static AssetPackImportResult Import(
        string path, GlossaryStore glossary, TranslationMemoryStore tm, AssetPackImportStrategy? strategy = null,
        AssetPackLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(glossary);
        ArgumentNullException.ThrowIfNull(tm);
        strategy ??= new AssetPackImportStrategy();

        var conflict = (strategy.GlossaryConflict ?? "skip").Trim().ToLowerInvariant() switch
        {
            "overwrite" or "replace" => "overwrite",
            "skip" or "add" or "addonly" or "onlyadd" or "only-add" => "skip",
            var other => throw new ArgumentException("GlossaryConflict 只能是 skip / overwrite，收到：" + other)
        };
        var gscope = (strategy.GlossaryScope ?? "all").Trim().ToLowerInvariant();
        if (gscope is not ("all" or "global" or "project"))
            throw new ArgumentException("GlossaryScope 只能是 all / global / project");
        var tmscope = (strategy.TmScope ?? "project").Trim().ToLowerInvariant();
        if (tmscope is not ("project" or "global"))
            throw new ArgumentException("TmScope 只能是 project / global");
        var currentGameId = (strategy.CurrentGameId ?? "").Trim();

        // 阶段 1：完整校验 + 解析（无副作用）
        var contents = ReadAndVerify(path, limits ?? new AssetPackLimits());
        var result = new AssetPackImportResult
        {
            Path = contents.Path,
            FormatVersion = contents.Manifest.FormatVersion,
            CreatedAt = contents.Manifest.CreatedAt,
            GameTitle = contents.Manifest.GameTitle ?? "",
            DryRun = strategy.DryRun,
            ArchiveBytes = contents.ArchiveBytes,
            ArchiveSha256 = contents.ArchiveSha256,
            GlossaryConflictPolicy = conflict,
            GlossaryScopePolicy = gscope
        };

        // 计划 TM 变更（字符串作用域映射在本机生效）
        var incomingTm = new List<TranslationMemoryEntry>();
        if (strategy.ImportTranslationMemory)
        {
            foreach (var item in contents.Tm)
            {
                string targetGame;
                if (item.Scope == "global" || tmscope == "global") targetGame = "";
                else
                {
                    targetGame = currentGameId;
                    if (targetGame.Length == 0) { result.TmNoProjectSkipped++; continue; }
                }
                incomingTm.Add(new TranslationMemoryEntry
                {
                    Original = item.Original,
                    Translated = item.Translated,
                    SourceLang = item.SourceLang,
                    TargetLang = item.TargetLang,
                    GameId = targetGame,
                    GameTitle = !string.IsNullOrWhiteSpace(strategy.CurrentGameTitle) ? strategy.CurrentGameTitle! : (item.GameTitle ?? ""),
                    Engine = item.Engine ?? "",
                    CreatedAt = item.CreatedAt
                });
            }
        }

        // 阶段 2：术语计划 → 应用 → 落盘/失败回滚，全部在 GlossaryStore._gate 内作为一次原子事务完成（F-08）。
        // 后台翻译的 ActiveFor/Protect/SnapshotEntries 以及 Save/Load/RefreshIfChanged 都持同一把 _gate，
        // 因此读端只能看到事务前的完整术语表或提交后的完整术语表，不会看到逐个 Add 的中间列表，
        // 也不会看到回滚 Clear/AddRange 时的半列表。SaveOrThrow/Save 内部同为 lock(_gate)（同线程可重入），
        // 跨进程命名锁仍在 SaveOrThrow 内部按“先进程内 _gate、后命名互斥量”的顺序获取。
        return glossary.WithGate(() =>
        {
            // 计划术语变更（锁内读取当前表，避免与保存/其它导入/UI 交错读到半更新状态）
            var toAdd = new List<GlossaryEntry>();
            var toUpdate = new List<(GlossaryEntry existing, AssetPackGlossaryItem incoming)>();
            var seenGlossary = new HashSet<string>(StringComparer.Ordinal);
            var working = new Dictionary<string, GlossaryEntry>(StringComparer.Ordinal);
            foreach (var ex in glossary.Entries)
            {
                if (ex is null || string.IsNullOrWhiteSpace(ex.Source)) continue;
                working.TryAdd((ex.Source ?? "").Trim() + "\u0001" + (ex.GameId ?? "").Trim(), ex);
            }
            if (strategy.ImportGlossary)
            {
                foreach (var item in contents.Glossary)
                {
                    if (gscope == "global" && item.Scope != "global") { result.GlossaryScopeSkipped++; continue; }
                    if (gscope == "project" && item.Scope != "project") { result.GlossaryScopeSkipped++; continue; }
                    var targetGame = item.Scope == "global" ? "" : currentGameId;
                    if (item.Scope == "project" && targetGame.Length == 0) { result.GlossaryNoProjectSkipped++; continue; }
                    var source = item.Source.Trim();
                    var key = source + "\u0001" + targetGame;
                    if (!seenGlossary.Add(key)) { result.GlossaryDuplicatesSkipped++; continue; }

                    if (!working.TryGetValue(key, out var cur))
                    {
                        var ne = new GlossaryEntry
                        {
                            Source = source, Target = item.Target ?? "", Category = item.Category ?? "", Enabled = item.Enabled,
                            Note = item.Note ?? "", CaseSensitive = item.CaseSensitive, Aliases = item.Aliases ?? "",
                            Locked = item.Locked, Origin = "资产包", GameId = targetGame, Hits = 0
                        };
                        working[key] = ne;
                        toAdd.Add(ne);
                        result.GlossaryAdded++;
                        continue;
                    }
                    var same = string.Equals(cur.Target ?? "", item.Target ?? "", StringComparison.Ordinal)
                               && cur.Enabled == item.Enabled && cur.CaseSensitive == item.CaseSensitive
                               && string.Equals(cur.Category ?? "", item.Category ?? "", StringComparison.Ordinal)
                               && string.Equals(cur.Note ?? "", item.Note ?? "", StringComparison.Ordinal)
                               && string.Equals(cur.Aliases ?? "", item.Aliases ?? "", StringComparison.Ordinal);
                    if (same) { result.GlossaryUnchanged++; continue; }
                    if (conflict == "skip") { result.GlossaryConflictsSkipped++; continue; }
                    if (cur.Locked) { result.GlossaryLockedSkipped++; continue; }
                    toUpdate.Add((cur, item));
                    result.GlossaryUpdated++;
                }
            }

            // 应用（DryRun 只算不改）
            TranslationMemoryMergeResult merge;
            if (strategy.DryRun)
            {
                merge = tm.Merge(incomingTm, dryRun: true);
            }
            else
            {
                var glossarySnapshot = glossary.Entries.ToList();
                var updatedBackups = toUpdate.Select(u => (u.existing,
                    Target: u.existing.Target, Enabled: u.existing.Enabled, CaseSensitive: u.existing.CaseSensitive,
                    Category: u.existing.Category, Note: u.existing.Note, Aliases: u.existing.Aliases,
                    Locked: u.existing.Locked, Origin: u.existing.Origin, History: u.existing.History)).ToList();
                var tmSnapshot = tm.Snapshot();
                var glossaryTouched = false;
                try
                {
                    if (toAdd.Count > 0 || toUpdate.Count > 0)
                    {
                        glossaryTouched = true;
                        foreach (var (cur, item) in toUpdate)
                        {
                            cur.Target = item.Target ?? "";
                            cur.Enabled = item.Enabled;
                            cur.CaseSensitive = item.CaseSensitive;
                            cur.Category = item.Category ?? "";
                            cur.Note = item.Note ?? "";
                            cur.Aliases = item.Aliases ?? "";
                            cur.Origin = "资产包";
                            if (item.Locked) cur.Locked = true;
                        }
                        foreach (var ne in toAdd) glossary.Entries.Add(ne);
                        glossary.SaveOrThrow();
                    }
                    merge = tm.Merge(incomingTm, dryRun: false);
                }
                catch (Exception ex)
                {
                    // 回滚：术语表恢复到导入前内存状态并尽力落盘；TM 恢复快照。整个回滚仍在同一把 _gate 内完成。
                    try
                    {
                        if (glossaryTouched)
                        {
                            glossary.Entries.Clear();
                            glossary.Entries.AddRange(glossarySnapshot);
                            foreach (var b in updatedBackups)
                            {
                                b.existing.Target = b.Target; b.existing.Enabled = b.Enabled; b.existing.CaseSensitive = b.CaseSensitive;
                                b.existing.Category = b.Category; b.existing.Note = b.Note; b.existing.Aliases = b.Aliases;
                                b.existing.Locked = b.Locked; b.existing.Origin = b.Origin; b.existing.History = b.History;
                            }
                            glossary.Save();
                        }
                        tm.ReplaceAll(tmSnapshot);
                    }
                    catch (Exception rollbackEx) { Log.Error("资产包导入回滚失败：" + rollbackEx.Message); }
                    throw new IOException("资产包导入落盘失败，已回滚到导入前状态：" + ex.Message, ex);
                }
            }

            result.TmAdded = merge.Added;
            result.TmUpdated = merge.Updated;
            result.TmUnchanged = merge.Unchanged;
            result.TmSkippedOlder = merge.SkippedOlder;
            result.TmInvalidSkipped = merge.InvalidSkipped;
            result.Summary = BuildSummary(result);
            return result;
        });
    }

    private static string BuildSummary(AssetPackImportResult r)
    {
        var sb = new StringBuilder();
        sb.Append(r.DryRun ? "预检资产包：" : "已导入资产包：");
        sb.Append($"术语 新增 {r.GlossaryAdded}、更新 {r.GlossaryUpdated}、无变化 {r.GlossaryUnchanged}、跳过冲突 {r.GlossaryConflictsSkipped}、锁定跳过 {r.GlossaryLockedSkipped}");
        if (r.GlossaryScopeSkipped > 0) sb.Append($"、范围外 {r.GlossaryScopeSkipped}");
        if (r.GlossaryNoProjectSkipped > 0) sb.Append($"、无当前项目跳过 {r.GlossaryNoProjectSkipped}");
        if (r.GlossaryConflictPolicy.Length > 0)
            sb.Append($"（术语策略：{(r.GlossaryConflictPolicy == "overwrite" ? "覆盖未锁定条目" : "仅新增")}；范围：{r.GlossaryScopePolicy switch { "global" => "只全局", "project" => "只项目级", _ => "全部" }}）");
        sb.Append($"；翻译记忆 新增 {r.TmAdded}、替换 {r.TmUpdated}、无变化 {r.TmUnchanged}、保留较新/跳过旧译 {r.TmSkippedOlder}");
        if (r.TmNoProjectSkipped > 0) sb.Append($"、无当前项目跳过 {r.TmNoProjectSkipped}");
        return sb.ToString();
    }
}
