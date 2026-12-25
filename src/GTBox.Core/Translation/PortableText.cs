using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.IO.Compression;
using GTBox.Core.Models;

namespace GTBox.Core.Translation;

/// <summary>导出交换文件的选项。</summary>
public sealed class ExportOptions
{
    /// <summary>把控制码换成占位符再导出（回填时按段落原文自动还原）。</summary>
    public bool ProtectControlCodes { get; set; }
    /// <summary>同时写一份 glossary.tsv 让外部翻译知道术语。</summary>
    public bool WithGlossary { get; set; }
    /// <summary>术语表内容（WithGlossary 为 true 时用）。</summary>
    public IReadOnlyList<GlossaryEntry>? Glossary { get; set; }
    public string? GameId { get; set; }
    public string? Language { get; set; }
}

public sealed class ImportResult
{
    public int Updated { get; set; }
    public int Matched { get; set; }
    public int Unmatched { get; set; }
    public int RestoredCodes { get; set; }
    /// <summary>译文里残留了没被还原的占位符（⟦G1⟧ 之类）的条数。</summary>
    public int StrayTokens { get; set; }
    public List<string> StraySamples { get; } = new();
    public int Files { get; set; }
    public int Rejected { get; set; }
    public List<string> FileSummaries { get; } = new();
    public List<string> MissingShards { get; } = new();
    public int Total => Updated + Unmatched + Rejected;
    public string SplitDetail => string.Join("\n", FileSummaries.Concat(MissingShards.Select(m => "缺失/跳过分片：" + m)));
    public string Summary => $"更新 {Updated} 条" +
        (Matched > Updated ? $"，{Matched - Updated} 条内容没变" : "") +
        (Unmatched > 0 ? $"，{Unmatched} 行没匹配到（原文被改过？）" : "") +
        (Rejected > 0 ? $"，{Rejected} 条动态模板译文占位符非法已拒绝写入（保留旧译文/空并标失败，可重试）" : "") +
        (RestoredCodes > 0 ? $"，还原控制码 {RestoredCodes} 处" : "") +
        (StrayTokens > 0 ? $"，{StrayTokens} 条残留占位符（⟦G1⟧ 之类没被还原，会原样进游戏；检查是否手写了占位符，示例：{string.Join(" / ", StraySamples.Take(2))}）" : "") +
        (Files > 0 ? $"，分片文件 {Files} 个" : "");
}

/// <summary>
/// 人工/外部 AI 翻译交换文件。三种格式：
/// - JSON：{原文: 译文}，最短，适合整包丢给 AI（不带 id，按原文回填）
/// - CSV：id,原文,译文,文件,定位,类型，适合 Excel
/// - JSONL：一行一条，带 id，适合脚本和 AI 流式处理
/// </summary>
public static class PortableText
{
    public const string MetaKey = "GTBox_Meta_DO_NOT_REMOVE";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly JsonSerializerOptions LineOptions = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    // ───────────────────────── 导出 ─────────────────────────

    /// <summary>取要导出的段落（调用方已经筛好就原样传）。</summary>
    private static List<Segment> Pick(TranslationProject project, IEnumerable<Segment>? segments)
        => (segments ?? project.Segments).Where(s => !s.Excluded).ToList();

    /// <summary>保护控制码：原文换成 ⟦G1⟧，译文里的占位符留给人看。</summary>
    private static (string src, Dictionary<string, string> map) Guard(string original, bool protect)
    {
        if (!protect) return (original, new Dictionary<string, string>());
        return ControlCodeGuard.Protect(original);
    }

    public static int ExportJson(TranslationProject project, string path, ExportOptions? options = null,
        IEnumerable<Segment>? segments = null)
    {
        var opt = options ?? new ExportOptions();
        // JSON 用「原文」当键、没有 id，保护过的原文回填时对不上段落，所以这里一律导原始文本
        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var s in Pick(project, segments))
        {
            if (!dict.ContainsKey(s.Original)) dict[s.Original] = s.Translated;
        }

        var root = new JsonObject
        {
            [MetaKey] = new JsonObject
            {
                ["tool"] = "GTBox",
                ["version"] = 2,
                ["game"] = project.GameTitle,
                ["engine"] = project.EngineId,
                ["source"] = project.SourceLang,
                ["target"] = project.TargetLang,
                ["count"] = dict.Count,
                // JSON 不带 id，控制码保护对回填无意义，所以这里恒为 false
                ["protectControlCodes"] = false,
                ["exportedAt"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                ["note"] = "左侧原文不要改；右侧填译文后回到软件点“导入译文”。要保护控制码请用 CSV 或 JSONL。"
            }
        };
        foreach (var kv in dict) root[kv.Key] = kv.Value;
        File.WriteAllText(path, root.ToJsonString(Options), new UTF8Encoding(false));
        WriteGlossarySidecar(path, opt);
        return dict.Count;
    }

    public static int ExportCsv(TranslationProject project, string path, ExportOptions? options = null,
        IEnumerable<Segment>? segments = null)
    {
        var opt = options ?? new ExportOptions();
        var list = Pick(project, segments);
        var sb = new StringBuilder();
        sb.Append('\uFEFF');
        sb.AppendLine("id,原文,译文,文件,定位,类型");
        foreach (var s in list)
        {
            var (src, _) = Guard(s.Original, opt.ProtectControlCodes);
            sb.Append(Csv(s.Id)).Append(',')
              .Append(Csv(src)).Append(',')
              .Append(Csv(s.Translated)).Append(',')
              .Append(Csv(s.File)).Append(',')
              .Append(Csv(s.Locator)).Append(',')
              .Append(Csv(s.Kind)).AppendLine();
        }
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        WriteGlossarySidecar(path, opt);
        return list.Count;
    }

    public static int ExportJsonLines(TranslationProject project, string path, ExportOptions? options = null,
        IEnumerable<Segment>? segments = null)
    {
        var opt = options ?? new ExportOptions();
        var list = Pick(project, segments);
        var sb = new StringBuilder();
        sb.AppendLine(new JsonObject
        {
            [MetaKey] = new JsonObject
            {
                ["tool"] = "GTBox", ["version"] = 2, ["game"] = project.GameTitle,
                ["source"] = project.SourceLang, ["target"] = project.TargetLang,
                ["count"] = list.Count, ["protectControlCodes"] = opt.ProtectControlCodes,
                ["format"] = "jsonl", ["note"] = "每行一条；填好 dst 后导入。src 不要改。"
            }
        }.ToJsonString(LineOptions));

        foreach (var s in list)
        {
            var (src, _) = Guard(s.Original, opt.ProtectControlCodes);
            sb.AppendLine(new JsonObject
            {
                ["id"] = s.Id,
                ["src"] = src,
                ["dst"] = s.Translated,
                ["file"] = s.File,
                ["loc"] = s.Locator,
                ["kind"] = s.Kind
            }.ToJsonString(LineOptions));
        }
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        WriteGlossarySidecar(path, opt);
        return list.Count;
    }

    /// <summary>按扩展名选格式。.jsonl → JSONL，.csv → CSV，其它 → JSON。</summary>
    public static int Export(TranslationProject project, string path, ExportOptions? options = null,
        IEnumerable<Segment>? segments = null)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".csv" => ExportCsv(project, path, options, segments),
            ".jsonl" or ".ndjson" => ExportJsonLines(project, path, options, segments),
            _ => ExportJson(project, path, options, segments)
        };
    }

    public sealed class SplitExportResult
    {
        public int Files { get; init; }
        public int Segments { get; init; }
        public string Directory { get; init; } = "";
        public string IndexPath { get; init; } = "";
        public string Summary => $"{Files} 个文件、{Segments} 条 → {Directory}";
    }

    /// <summary>
    /// 按「每张地图/每个数据文件」分片导出：一个目录里每份源文件一个 CSV，外加 _index.csv。
    /// 文件名用源文件路径摊平（a/b/Map001.json → a_b_Map001.csv），不会撞名。
    /// </summary>
    public static SplitExportResult ExportSplit(TranslationProject project, string dir,
        ExportOptions? options = null, IEnumerable<Segment>? segments = null)
    {
        var opt = options ?? new ExportOptions();
        var list = Pick(project, segments);
        Directory.CreateDirectory(dir);

        var perFileOpt = new ExportOptions { ProtectControlCodes = opt.ProtectControlCodes };
        var index = new StringBuilder();
        index.Append('\uFEFF').AppendLine("源文件,条数,导出文件");

        int files = 0, rows = 0;
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in list.GroupBy(s => s.File ?? "", StringComparer.OrdinalIgnoreCase)
                     .OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var baseName = FlattenName(g.Key);
            if (baseName.Length == 0) baseName = "未分类";
            var name = baseName;
            var n = 2;
            while (!used.Add(name + ".csv")) name = baseName + "_" + n++;
            var fileName = name + ".csv";
            var path = Path.Combine(dir, fileName);
            var count = ExportCsv(project, path, perFileOpt, g.ToList());
            files++;
            rows += count;
            index.Append(Csv(g.Key)).Append(',').Append(count).Append(',').Append(Csv(fileName)).AppendLine();
        }

        var indexPath = Path.Combine(dir, "_index.csv");
        File.WriteAllText(indexPath, index.ToString(), new UTF8Encoding(false));
        WriteGlossarySidecar(indexPath, opt);   // 术语表一份就够，和 _index.csv 同名旁文件

        return new SplitExportResult { Files = files, Segments = rows, Directory = dir, IndexPath = indexPath };
    }

    private static string FlattenName(string relPath)
    {
        if (string.IsNullOrWhiteSpace(relPath)) return "";
        var s = relPath.Replace('\\', '/');
        var ext = Path.GetExtension(s);
        if (!string.IsNullOrEmpty(ext)) s = s[..^ext.Length];
        foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        s = s.Replace('/', '_').Trim('_');
        return s.Length > 80 ? s[^80..] : s;
    }

    private static void WriteGlossarySidecar(string path, ExportOptions opt)
    {
        if (!opt.WithGlossary || opt.Glossary is null) return;
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(dir)) return;
            var name = Path.GetFileNameWithoutExtension(path) + ".glossary.tsv";
            var target = Path.Combine(dir, name);
            var sb = new StringBuilder();
            sb.Append('\uFEFF').AppendLine("原文\t译文\t范围\t别名");
            foreach (var e in opt.Glossary)
            {
                if (!e.Enabled || string.IsNullOrWhiteSpace(e.Target)) continue;
                if (!string.IsNullOrWhiteSpace(e.GameId) && e.GameId != opt.GameId) continue;
                sb.Append(e.Source.Replace('\t', ' ')).Append('\t')
                  .Append(e.Target.Replace('\t', ' ')).Append('\t')
                  .Append(string.IsNullOrEmpty(e.GameId) ? "全局" : "本游戏").Append('\t')
                  .Append((e.Aliases ?? "").Replace('\t', ' ')).AppendLine();
            }
            File.WriteAllText(target, sb.ToString(), new UTF8Encoding(false));
        }
        catch { }
    }

    // ───────────────────────── 导入 ─────────────────────────

    public static ImportResult Import(TranslationProject project, string path, string? format = null)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        var fmt = (format ?? "").ToLowerInvariant();
        if (fmt is "csv") return ImportCsv(project, path);
        if (fmt is "jsonl" or "ndjson") return ImportJsonLines(project, path);
        if (fmt is "json") return ImportJson(project, path);
        return ext switch
        {
            ".csv" => ImportCsv(project, path),
            ".jsonl" or ".ndjson" => ImportJsonLines(project, path),
            _ => ImportJson(project, path)
        };
    }

    /// <summary>
    /// 只读探测统一导入格式：csv/split/jsonl/json/assetpack/gamepatch；未知/损坏 zip 或不可读文件返回 null（由弹窗让用户手选或报错，绝不回退当成 JSON 译文导入）。
    /// 仅读取（不执行、不解压到磁盘）；zip manifest 读取限制 512KB。
    /// </summary>
    public static string? DetectTranslationFormat(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            var full = Path.GetFullPath(path);
            if (!File.Exists(full)) return null;
            var ext = Path.GetExtension(full).ToLowerInvariant();
            if (ext == ".csv")
            {
                var name = Path.GetFileName(full);
                if (string.Equals(name, "_index.csv", StringComparison.OrdinalIgnoreCase)) return "split";
                return "csv";
            }
            if (ext is ".jsonl" or ".ndjson") return "jsonl";
            if (ext == ".json") return "json";
            if (ext is ".gtbpack" or ".gtboxpatch" or ".zip")
            {
                var manifestFormat = ReadZipManifestFormat(full);
                return manifestFormat switch
                {
                    "gtbox-asset-pack" => "assetpack",
                    "gtbox-patch" => "gamepatch",
                    _ => null
                };
            }
            return null;
        }
        catch { return null; }
    }

    private static string? ReadZipManifestFormat(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            using var zip = new ZipArchive(fs, ZipArchiveMode.Read, leaveOpen: false);
            ZipArchiveEntry? entry = null;
            foreach (var e in zip.Entries)
            {
                if (e.FullName.Equals("manifest.json", StringComparison.OrdinalIgnoreCase) ||
                    (e.FullName.EndsWith("/manifest.json", StringComparison.OrdinalIgnoreCase) && e.FullName.Count(ch => ch == '/') == 1))
                { entry = e; break; }
            }
            if (entry is null || entry.Length <= 0 || entry.Length > 512 * 1024) return null;
            using var s = entry.Open();
            using var ms = new MemoryStream();
            var buf = new byte[8192];
            int read, total = 0;
            while ((read = s.Read(buf, 0, buf.Length)) > 0)
            {
                total += read;
                if (total > 512 * 1024) return null;
                ms.Write(buf, 0, read);
            }
            using var doc = JsonDocument.Parse(ms.ToArray());
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            if (!doc.RootElement.TryGetProperty("format", out var f) || f.ValueKind != JsonValueKind.String) return null;
            return f.GetString();
        }
        catch { return null; }
    }

    /// <summary>
    /// 选单个分片 CSV → 只导入该片；选 _index.csv（或分片目录）→ 以 _index.csv 的「导出文件」列为权威清单导入全部分片
    ///（只接受纯文件名、拒绝路径穿越/缺失分片；绝不含 _index.csv）。每片走 ImportCsv（id 优先/原文兜底/控制码还原），汇总诊断；无索引时不回退枚举整个目录。
    /// </summary>
    public static ImportResult ImportSplit(TranslationProject project, string pathOrDirectory)
    {
        var result = new ImportResult();
        string dir;
        try
        {
            dir = Directory.Exists(pathOrDirectory) ? Path.GetFullPath(pathOrDirectory) : Path.GetDirectoryName(Path.GetFullPath(pathOrDirectory)) ?? "";
        }
        catch { return result; }
        if (dir.Length == 0 || !Directory.Exists(dir)) return result;
        // 用户选的是单个分片 CSV（不是 _index.csv）：只导入这一片，绝不枚举/覆盖同目录其它分片；整套导入请选 _index.csv。
        if (File.Exists(pathOrDirectory))
        {
            var singlePath = Path.GetFullPath(pathOrDirectory);
            if (!string.Equals(Path.GetFileName(singlePath), "_index.csv", StringComparison.OrdinalIgnoreCase))
            {
                var single = ImportCsv(project, singlePath);
                single.Files = 1;
                single.FileSummaries.Add($"{Path.GetFileName(singlePath)}：{single.Summary}");
                return single;
            }
        }
        var fullDir = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var index = Path.Combine(dir, "_index.csv");
        var hasIndex = File.Exists(index);
        var candidates = new List<string>();
        if (hasIndex)
        {
            var (text, _) = Engines.EncodingHelper.ReadText(index);
            var rows = ParseCsv(text);
            if (rows.Count > 0)
            {
                var header = rows[0];
                if (header.Count > 0) header[0] = header[0].TrimStart('\uFEFF');
                var fileCol = IndexOf(header, "导出文件");
                if (fileCol >= 0)
                {
                    foreach (var cells in rows.Skip(1))
                    {
                        if (cells.Count <= fileCol) continue;
                        var name = (cells[fileCol] ?? "").Trim();
                        if (name.Length == 0) continue;
                        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !string.Equals(Path.GetFileName(name), name, StringComparison.Ordinal) ||
                            name.IndexOfAny(new[] { '/', '\\' }) >= 0)
                        { result.MissingShards.Add(name + "（非法路径已跳过）"); continue; }
                        if (string.Equals(name, "_index.csv", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".glossary.tsv", StringComparison.OrdinalIgnoreCase)) continue;
                        string full;
                        try { full = Path.GetFullPath(Path.Combine(dir, name)); } catch { result.MissingShards.Add(name + "（非法路径已跳过）"); continue; }
                        if (!full.StartsWith(fullDir, StringComparison.OrdinalIgnoreCase)) { result.MissingShards.Add(name + "（路径越界已跳过）"); continue; }
                        if (!File.Exists(full)) { result.MissingShards.Add(name); continue; }
                        if (!candidates.Contains(full, StringComparer.OrdinalIgnoreCase)) candidates.Add(full);
                    }
                }
            }
        }
        foreach (var file in candidates)
        {
            var r = ImportCsv(project, file);
            result.Files++;
            result.FileSummaries.Add($"{Path.GetFileName(file)}：{r.Summary}");
            result.Updated += r.Updated;
            result.Matched += r.Matched;
            result.Unmatched += r.Unmatched;
            result.RestoredCodes += r.RestoredCodes;
            result.StrayTokens += r.StrayTokens;
            foreach (var s in r.StraySamples) if (result.StraySamples.Count < 5) result.StraySamples.Add(s);
        }
        return result;
    }

    /// <summary>只读预览：文件里有多少条、前几个 key（用于"没匹配到"时给用户可诊断的信息）。</summary>
    public static (int entries, List<string> sample) PeekKeys(string path, int sampleCount = 3)
    {
        var sample = new List<string>();
        var ext = Path.GetExtension(path).ToLowerInvariant();
        try
        {
            if (ext is ".jsonl" or ".ndjson")
            {
                int n = 0;
                foreach (var line in File.ReadLines(path))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    var node = JsonNode.Parse(line) as JsonObject;
                    if (node is null) continue;
                    foreach (var kv in node)
                    {
                        if (kv.Key is "id" or MetaKey) continue;
                        n++;
                        if (sample.Count < sampleCount) sample.Add(kv.Key);
                        break;
                    }
                }
                return (n, sample);
            }
            if (ext == ".csv")
            {
                var (text, _) = Engines.EncodingHelper.ReadText(path);
                var rows = ParseCsv(text);
                if (rows.Count <= 1) return (0, sample);
                var header = rows[0];
                int srcCol = IndexOf(header, "原文");
                if (srcCol < 0) srcCol = 0;
                for (int i = 1; i < rows.Count && sample.Count < sampleCount; i++)
                    if (rows[i].Count > srcCol) sample.Add(rows[i][srcCol]);
                return (rows.Count - 1, sample);
            }

            var obj = JsonNode.Parse(File.ReadAllText(path)) as JsonObject;
            if (obj is null) return (0, sample);
            int count = 0;
            foreach (var kv in obj)
            {
                if (kv.Key == MetaKey || kv.Key.StartsWith('_')) continue;
                if (kv.Value is not JsonValue jv || !jv.TryGetValue<string>(out _)) continue;
                count++;
                if (sample.Count < sampleCount) sample.Add(kv.Key);
            }
            return (count, sample);
        }
        catch { return (0, sample); }
    }

    private static void Apply(TranslationProject project, Segment seg, string target, ImportResult result)
    {
        if (string.IsNullOrWhiteSpace(target)) return;
        // M1：runtime-template 译文占位符非法拒绝写入；保留旧译文（若有），标 Failed 并汇总提示。
        if (!GTBox.Core.Translation.TemplatePlaceholderGuard.IsAcceptableSegment(seg.Kind, seg.Original, target))
        {
            seg.Failed = true;
            seg.Error = GTBox.Core.Translation.TemplatePlaceholderGuard.InvalidMessage;
            result.Rejected++;
            return;
        }
        result.Matched++;
        seg.Failed = false;
        seg.Error = "";
        if (seg.Translated == target) return;      // 内容没变不算更新
        seg.Translated = target;
        result.Updated++;
    }

    /// <summary>CSV：按表头认列（id/原文/译文），老文件（原文,译文,...）自动兼容。</summary>
    private static ImportResult ImportCsv(TranslationProject project, string path)
    {
        var result = new ImportResult();
        var (text, _) = Engines.EncodingHelper.ReadText(path);
        // 整段解析：原文里带换行时，按行切会把一条拆成两半
        var rows = ParseCsv(text);
        if (rows.Count == 0) return result;

        var header = rows[0];
        if (header.Count > 0) header[0] = header[0].TrimStart('\uFEFF');
        int idCol = IndexOf(header, "id"), srcCol = IndexOf(header, "原文"), dstCol = IndexOf(header, "译文");
        var hasHeader = srcCol >= 0 && dstCol >= 0;
        if (!hasHeader)
        {
            // 老格式：第 1 列原文、第 2 列译文
            srcCol = 0; dstCol = 1; idCol = -1;
        }

        var byId = new Dictionary<string, Segment>(StringComparer.Ordinal);
        if (idCol >= 0)
            foreach (var s in project.Segments) byId[s.Id] = s;
        var bySource = new Dictionary<string, List<Segment>>(StringComparer.Ordinal);
        foreach (var s in project.Segments)
        {
            if (!bySource.TryGetValue(s.Original, out var list)) bySource[s.Original] = list = new List<Segment>();
            list.Add(s);
        }

        foreach (var cells in rows.Skip(1))
        {
            if (cells.Count == 0) continue;
            string? id = idCol >= 0 && idCol < cells.Count ? cells[idCol].Trim() : null;
            var src = srcCol >= 0 && srcCol < cells.Count ? cells[srcCol] : "";
            var dst = dstCol >= 0 && dstCol < cells.Count ? cells[dstCol] : "";
            if (string.IsNullOrWhiteSpace(dst)) continue;

            if (!string.IsNullOrEmpty(id) && byId.TryGetValue(id, out var seg))
            {
                Apply(project, seg, RestoreCodes(seg, dst, result), result);
                continue;
            }
            if (bySource.TryGetValue(src, out var list2))
            {
                foreach (var s in list2) Apply(project, s, RestoreCodes(s, dst, result), result);
                continue;
            }
            result.Unmatched++;
        }
        return result;
    }

    private static ImportResult ImportJsonLines(TranslationProject project, string path)
    {
        var result = new ImportResult();
        var byId = project.Segments.ToDictionary(s => s.Id, s => s, StringComparer.Ordinal);
        var bySource = project.Segments.GroupBy(s => s.Original, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            JsonNode? node;
            try { node = JsonNode.Parse(line); } catch { continue; }
            if (node is not JsonObject obj) continue;
            if (obj.ContainsKey(MetaKey)) continue;

            var id = obj["id"]?.GetValue<string>() ?? "";
            var src = obj["src"]?.GetValue<string>() ?? "";
            var dst = obj["dst"]?.GetValue<string>() ?? "";
            if (string.IsNullOrWhiteSpace(dst)) continue;

            if (!string.IsNullOrEmpty(id) && byId.TryGetValue(id, out var seg))
            {
                Apply(project, seg, RestoreCodes(seg, dst, result), result);
                continue;
            }
            if (bySource.TryGetValue(src, out var list))
            {
                foreach (var s in list) Apply(project, s, RestoreCodes(s, dst, result), result);
                continue;
            }
            result.Unmatched++;
        }
        return result;
    }

    private static ImportResult ImportJson(TranslationProject project, string path)
    {
        var result = new ImportResult();
        var node = JsonNode.Parse(File.ReadAllText(path)) as JsonObject
                   ?? throw new InvalidDataException("不是合法的 JSON 对象");
        var pairs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var kv in node)
        {
            if (kv.Key == MetaKey || kv.Key.StartsWith('_')) continue;
            if (kv.Value is JsonValue jv && jv.TryGetValue<string>(out var s)) pairs[kv.Key] = s;
        }

        var bySource = project.Segments.GroupBy(s => s.Original, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        // 兜底：忽略空白/全半角差异后匹配（译文文件可能被别的工具重新保存过）
        var byNormalized = new Dictionary<string, List<Segment>>(StringComparer.Ordinal);
        foreach (var s in project.Segments)
        {
            var key = GTBox.Core.Overlay.OverlayPackage.Normalize(s.Original);
            if (key.Length == 0) continue;
            if (!byNormalized.TryGetValue(key, out var list)) byNormalized[key] = list = new List<Segment>();
            list.Add(s);
        }
        foreach (var kv in pairs)
        {
            if (string.IsNullOrWhiteSpace(kv.Value)) continue;
            if (bySource.TryGetValue(kv.Key, out var list))
            {
                foreach (var s in list) Apply(project, s, RestoreCodes(s, kv.Value, result), result);
            }
            else if (byNormalized.TryGetValue(GTBox.Core.Overlay.OverlayPackage.Normalize(kv.Key), out var loose))
            {
                foreach (var s in loose) Apply(project, s, RestoreCodes(s, kv.Value, result), result);
            }
            else result.Unmatched++;
        }
        return result;
    }

    private static readonly System.Text.RegularExpressions.Regex StrayToken = new(
        @"[⟦〖⟪〔]\s*G\d+\s*[⟧〗⟫〕]|\[\[\s*G\d+\s*\]\]",
        System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>
    /// 导出的原文可能被保护过（⟦G1⟧），译文里的占位符要按该段原文重建映射再还原。
    /// 用段落自己的 Original 重建，所以不需要在文件里存映射表。
    /// 还原后仍残留占位符形状的东西（手写/编造的 ⟦G9⟧）会记一笔提醒——它会原样进游戏文字。
    /// </summary>
    private static string RestoreCodes(Segment seg, string target, ImportResult result)
    {
        if (!ControlCodeGuard.HasControlCode(seg.Original)) return KeepStray(target, result);
        if (!target.Contains('⟦') && !target.Contains('〖') && !target.Contains('⟪')
            && !target.Contains("[[") && !target.Contains("〔")) return target;
        var (_, map) = ControlCodeGuard.Protect(seg.Original);
        if (map.Count == 0) return KeepStray(target, result);
        var (restored, lost) = ControlCodeGuard.Restore(target, map);
        if (restored != target)
            result.RestoredCodes += map.Count - lost.Count;
        return KeepStray(restored, result);
    }

    /// <summary>还原后仍有占位符形状 → 记一笔（不阻断导入）。</summary>
    private static string KeepStray(string? text, ImportResult result)
    {
        var value = text ?? "";
        var m = StrayToken.Match(value);
        if (!m.Success) return value;
        result.StrayTokens++;
        if (result.StraySamples.Count < 5) result.StraySamples.Add(m.Value);
        return value;
    }

    private static int IndexOf(List<string> header, string name)
    {
        for (int i = 0; i < header.Count; i++)
            if (header[i].Trim().Equals(name, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    // ───────────────────────── 工具 ─────────────────────────

    private static string Csv(string s)
    {
        s = s ?? "";
        if (s.Contains('"') || s.Contains(',') || s.Contains('\n') || s.Contains('\r'))
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        return s;
    }

    private static List<string> ParseCsvLine(string line)
    {
        var cells = new List<string>();
        var sb = new StringBuilder();
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                    else inQuotes = false;
                }
                else sb.Append(c);
            }
            else if (c == '"') inQuotes = true;
            else if (c == ',') { cells.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(c);
        }
        cells.Add(sb.ToString());
        return cells;
    }

    /// <summary>整段 CSV 解析：引号里的换行属于同一个字段，不能按行切。</summary>
    private static List<List<string>> ParseCsv(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var sb = new StringBuilder();
        bool inQuotes = false;
        for (int i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { sb.Append('"'); i++; }
                    else inQuotes = false;
                }
                else sb.Append(c);
            }
            else if (c == '"') inQuotes = true;
            else if (c == ',') { row.Add(sb.ToString()); sb.Clear(); }
            else if (c == '\r') { /* 跳过 */ }
            else if (c == '\n')
            {
                row.Add(sb.ToString());
                sb.Clear();
                if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
                row = new List<string>();
            }
            else sb.Append(c);
        }
        if (sb.Length > 0 || row.Count > 0)
        {
            row.Add(sb.ToString());
            if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
        }
        return rows;
    }
}
