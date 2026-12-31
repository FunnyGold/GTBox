using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GTBox.Core.Engines;

/// <summary>C# project→map 生成结果（T5-C，Round147）。</summary>
public sealed class GodotNativeMapResult
{
    public string MapText { get; init; } = "";
    public string StatsJson { get; init; } = "";
    public int MapEntries { get; init; }
    public int EligibleUniqueKeys { get; init; }
    public int OmittedDueToBridgeCap { get; init; }
    public string SelectionMode { get; init; } = "";
}

/// <summary>
/// T5-C（Round147）C# 版 project→map：语义对齐 experimental/godot_bridge/project_to_map.py。
/// 只读 TranslationProject JSON（及可选 capture.jsonl）；输出严格 UTF-8 行式 map（no BOM/LF，from=&gt;to）。
/// 与桥共享的线缆上限：64 条、from ≤127 UTF-8 字节、to ≤255 UTF-8 字节（对应 shm_ring.h GTBOX_MAP_MAX/FROM_MAX/TO_MAX）。
/// 纯只读/离线生成；不启动游戏、不注入、不改 exe/pck/存档。
/// </summary>
public static class GodotNativeMap
{
    public const int MaxEntries = 64;
    public const int MaxFromBytes = 127;
    public const int MaxToBytes = 255;
    public const int MaxSkipSamplesPerReason = 3;
    public const int MaxSkipSampleChars = 80;

    private sealed class Group
    {
        public int FirstIndex;
        public int Count;
        public bool RawPreserved;
        public string Translated = "";
        public readonly HashSet<string> Translations = new(StringComparer.Ordinal);
        public JsonNode? File;
        public JsonNode? Locator;
    }

    private sealed class Candidate
    {
        public int Count;
        public int FirstIndex;
        public string Key = "";
        public Group Group = null!;
    }

    /// <summary>与 GTBox RuntimeDictionary.Normalize 相同：NFKC + 折叠空白 + trim（空白判定对齐 Python str.isspace）。</summary>
    public static string NormalizeKey(string text)
    {
        var norm = text.Normalize(NormalizationForm.FormKC);
        var sb = new StringBuilder(norm.Length);
        var space = false;
        foreach (var c in norm)
        {
            if (IsPySpace(c))
            {
                if (!space && sb.Length > 0) { sb.Append(' '); space = true; }
            }
            else
            {
                sb.Append(c);
                space = false;
            }
        }
        return PyStrip(sb.ToString());
    }

    /// <summary>桥行式 map 的线缆限制检查；返回 null 表示可写入，否则为统计原因键（与 Python 相同顺序）。</summary>
    public static string? WireProblem(string key, string translated, bool allowLineBreaks = false)
    {
        if (Encoding.UTF8.GetByteCount(key) > MaxFromBytes) return "from_too_long";
        if (Encoding.UTF8.GetByteCount(translated) > MaxToBytes) return "to_too_long";
        foreach (var c in key)
            if ((c < 32 && !(allowLineBreaks && (c == '\n' || c == '\r'))) || c == 127) return "control_char_or_newline";
        foreach (var c in translated)
            if ((c < 32 && !(allowLineBreaks && (c == '\n' || c == '\r'))) || c == 127) return "control_char_or_newline";
        if (key.Contains("=>", StringComparison.Ordinal) || translated.Contains("=>", StringComparison.Ordinal)) return "contains_arrow_delimiter";
        if (key.StartsWith("#", StringComparison.Ordinal)) return "from_starts_with_hash";
        if (translated.Length > 0 && (translated[0] == ' ' || translated[0] == '\t' || translated[^1] == ' ' || translated[^1] == '\t'))
            return "to_edge_ascii_whitespace";
        return null;
    }

    /// <summary>map 行式解析会 trim 边缘空白；raw 保留键若首尾含 ASCII 空白，需要写入精确解析标记。</summary>
    private static bool HasEdgeAsciiWhitespace(string s) =>
        s.Length > 0 && (s[0] == ' ' || s[0] == '\t' || s[^1] == ' ' || s[^1] == '\t');

    private static bool ContainsLineBreak(string s) => s.IndexOf('\n') >= 0 || s.IndexOf('\r') >= 0;

    /// <summary># gtbox-map-exact=2 模式下对 map 字段做反斜杠转义；逆变换见 GodotNativeSession/injector。</summary>
    private static string EscapeMapField(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
        {
            if (c == '\\') sb.Append("\\\\");
            else if (c == '\n') sb.Append("\\n");
            else if (c == '\r') sb.Append("\\r");
            else sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>生成 map 文本与统计；project 只读、capture 可选（只统计 event=="text_captured" 的非空 raw text）。</summary>
    public static GodotNativeMapResult Generate(string projectPath, string? capturePath = null, bool preserveRawKeys = false, bool escapeLineBreaks = false)
    {
        // 严格 UTF-8：无效字节 fail-closed（replacement 不允许），同时自动剥离 UTF-8 BOM。
        string text;
        try { text = File.ReadAllText(projectPath, new UTF8Encoding(false, true)); }
        catch (DecoderFallbackException) { throw new InvalidDataException("project is not valid UTF-8"); }
        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("Segments", out var segsEl) || segsEl.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("not a GTBox TranslationProject: expected object with Segments array");

        var skip = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var skipSamples = new SortedDictionary<string, List<(string Text, int Utf8Bytes)>>(StringComparer.Ordinal);
        void Skip(string reason, int n = 1, string? sample = null)
        {
            skip[reason] = skip.GetValueOrDefault(reason) + n;
            if (string.IsNullOrEmpty(sample)) return;
            if (!skipSamples.TryGetValue(reason, out var list))
            {
                list = new List<(string Text, int Utf8Bytes)>();
                skipSamples[reason] = list;
            }
            if (list.Count >= MaxSkipSamplesPerReason) return;
            var preview = sample.Length > MaxSkipSampleChars ? sample[..MaxSkipSampleChars] + "…" : sample;
            var bytes = Encoding.UTF8.GetByteCount(sample);
            foreach (var existing in list) if (existing.Text == preview && existing.Utf8Bytes == bytes) return;
            list.Add((preview, bytes));
        }

        int markedExcluded = 0, markedFailed = 0, semanticValid = 0, changedByNormalization = 0, origWithSquareBrackets = 0;
        var groups = new Dictionary<string, Group>(StringComparer.Ordinal);
        var groupOrder = new List<string>();
        var index = 0;
        foreach (var seg in segsEl.EnumerateArray())
        {
            var current = index++;
            if (seg.ValueKind != JsonValueKind.Object) { Skip("non_object_segment"); continue; }
            var isExcluded = seg.TryGetProperty("Excluded", out var ex) && ex.ValueKind == JsonValueKind.True;
            var isFailed = seg.TryGetProperty("Failed", out var fa) && fa.ValueKind == JsonValueKind.True;
            if (isExcluded) markedExcluded++;
            if (isFailed) markedFailed++;
            if (!seg.TryGetProperty("Original", out var oEl) || oEl.ValueKind != JsonValueKind.String
                || !seg.TryGetProperty("Translated", out var tEl) || tEl.ValueKind != JsonValueKind.String)
            {
                Skip("non_string_field");
                continue;
            }
            // Excluded/Failed 在任何分组之前排除：即使残留非空 Translated 也不得入 map 或制造冲突。
            if (isExcluded) { Skip("excluded"); continue; }
            if (isFailed) { Skip("failed"); continue; }
            var original = oEl.GetString() ?? "";
            var translated = tEl.GetString() ?? "";
            if (PyStrip(original).Length == 0) { Skip("empty_original"); continue; }
            if (PyStrip(translated).Length == 0) { Skip("empty_translation", 1, original); continue; }
            if (PyStrip(original) == PyStrip(translated)) { Skip("same_as_original", 1, original); continue; }
            semanticValid++;
            if (original.Contains('[') && original.Contains(']')) origWithSquareBrackets++;
            var key = NormalizeKey(original);
            if (key.Length == 0) { Skip("normalized_key_empty"); continue; }
            // 原生 Label 不做规范化：只输出与 GTBox 规范化键逐字节相同的原文。
            if (!string.Equals(key, original, StringComparison.Ordinal))
            {
                changedByNormalization++;
                if (!preserveRawKeys)
                {
                    Skip("normalization_not_wire_exact", 1, original);
                    continue;
                }
                key = original; // opt-in：raw 原样入 map（native 仍 raw-exact，不做隐式规范化）
            }
            if (!groups.TryGetValue(key, out var g))
            {
                g = new Group
                {
                    FirstIndex = current,
                    Count = 1,
                    RawPreserved = !string.Equals(original, NormalizeKey(original), StringComparison.Ordinal),
                    Translated = translated,
                    File = PropNode(seg, "File"),
                    Locator = PropNode(seg, "Locator"),
                };
                g.Translations.Add(translated);
                groups[key] = g;
                groupOrder.Add(key);
            }
            else
            {
                g.Count++;
                g.Translations.Add(translated);
            }
        }

        var conflictKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var key in groupOrder) if (groups[key].Translations.Count > 1) conflictKeys.Add(key);
        int conflictSegments = 0;
        foreach (var key in conflictKeys) conflictSegments += groups[key].Count;

        var safe = new List<Candidate>();
        var longKeys = new List<(string Key, int Count)>();
        int duplicateKeys = 0, duplicateOccurrences = 0;
        foreach (var key in groupOrder)
        {
            var g = groups[key];
            if (conflictKeys.Contains(key)) { Skip("conflicting_translation_key", g.Count, key); continue; }
            if (g.Count > 1) { duplicateKeys++; duplicateOccurrences += g.Count - 1; }
                    var problem = WireProblem(key, g.Translated, escapeLineBreaks);
            if (problem is not null)
            {
                if (problem == "from_too_long") longKeys.Add((key, g.Count));
                Skip(problem, g.Count, problem == "to_too_long" ? g.Translated : key);
                continue;
            }
            safe.Add(new Candidate { Key = key, Group = g, FirstIndex = g.FirstIndex });
        }

        var observed = new Dictionary<string, int>(StringComparer.Ordinal);
        if (capturePath is not null)
        {
            // 与 Python open(..., errors="replace") 一致：替换非法字节而不失败；坏行忽略。
            foreach (var line in File.ReadLines(capturePath, new UTF8Encoding(false, false)))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                try
                {
                    using var rowDoc = JsonDocument.Parse(line);
                    var row = rowDoc.RootElement;
                    if (row.ValueKind != JsonValueKind.Object) continue;
                    if (!row.TryGetProperty("event", out var ev) || ev.ValueKind != JsonValueKind.String || ev.GetString() != "text_captured") continue;
                    if (!row.TryGetProperty("text", out var tx) || tx.ValueKind != JsonValueKind.String) continue;
                    var captured = tx.GetString();
                    if (!string.IsNullOrEmpty(captured)) observed[captured] = observed.GetValueOrDefault(captured) + 1;
                }
                catch (JsonException) { }
            }
        }

        var observedLongKeys = longKeys.Where(x => observed.ContainsKey(x.Key)).ToList();
        var capturedLongSamples = new JsonArray();
        foreach (var item in observedLongKeys.Take(MaxSkipSamplesPerReason))
        {
            var preview = item.Key.Length > MaxSkipSampleChars ? item.Key[..MaxSkipSampleChars] + "…" : item.Key;
            capturedLongSamples.Add(new JsonObject
            {
                ["text"] = preview,
                ["utf8_bytes"] = Encoding.UTF8.GetByteCount(item.Key),
                ["captured_count"] = observed[item.Key],
            });
        }

        List<Candidate> selected;
        var selectionMode = "project_order";
        int observedMatchedDistinct = 0, observedMatchedEvents = 0, selectedEvents = 0, observedDistinct = 0, observedEvents = 0;
        if (capturePath is not null)
        {
            var matched = new List<Candidate>();
            foreach (var c in safe)
            {
                var n = observed.GetValueOrDefault(c.Key);
                if (n > 0) { c.Count = n; matched.Add(c); }
            }
            matched.Sort((a, b) =>
            {
                var cmp = b.Count.CompareTo(a.Count);
                return cmp != 0 ? cmp : a.FirstIndex.CompareTo(b.FirstIndex);
            });
            selected = matched.Take(MaxEntries).ToList();
            selectionMode = "observed_capture_ranked";
            observedMatchedDistinct = matched.Count;
            observedMatchedEvents = matched.Sum(c => c.Count);
            selectedEvents = selected.Sum(c => c.Count);
            observedDistinct = observed.Count;
            observedEvents = observed.Values.Sum();
        }
        else
        {
            selected = safe.OrderBy(c => c.FirstIndex).Take(MaxEntries).ToList();
        }
        var omitted = (capturePath is not null ? observedMatchedDistinct : safe.Count) - selected.Count;

        var multilineSelected = selected.Count(c => ContainsLineBreak(c.Key) || ContainsLineBreak(c.Group.Translated));
        var escapeMap = escapeLineBreaks && multilineSelected > 0;
        var exactWhitespace = escapeMap || selected.Any(c => HasEdgeAsciiWhitespace(c.Key));
        var sb = new StringBuilder();
        if (escapeMap) sb.Append("# gtbox-map-exact=2\n");
        else if (exactWhitespace) sb.Append("# gtbox-map-exact=1\n");
        var selectedArr = new JsonArray();
        foreach (var c in selected)
        {
            var g = c.Group;
            var keyOut = escapeMap ? EscapeMapField(c.Key) : c.Key;
            var translatedOut = escapeMap ? EscapeMapField(g.Translated) : g.Translated;
            sb.Append(keyOut).Append("=>").Append(translatedOut).Append('\n');
            var item = new JsonObject
            {
                ["key"] = c.Key,
                ["translated"] = g.Translated,
                ["raw_preserved"] = g.RawPreserved,
                ["first_segment_index"] = g.FirstIndex,
                ["occurrences_in_project"] = g.Count,
                ["file"] = g.File?.DeepClone() ?? JsonValue.Create(""),
                ["locator"] = g.Locator?.DeepClone() ?? JsonValue.Create(""),
            };
            if (capturePath is not null) item["observed_captured_count"] = c.Count;
            selectedArr.Add(item);
        }

        var skipObj = new JsonObject();
        foreach (var kv in skip) skipObj[kv.Key] = kv.Value;
        var skipSamplesObj = new JsonObject();
        foreach (var kv in skipSamples)
        {
            var arr = new JsonArray();
            foreach (var item in kv.Value) arr.Add(new JsonObject { ["text"] = item.Text, ["utf8_bytes"] = item.Utf8Bytes });
            skipSamplesObj[kv.Key] = arr;
        }

        var captureObj = new JsonObject
        {
            ["file"] = capturePath is null ? null : JsonValue.Create(capturePath),
            ["distinct_nonempty_captured_texts"] = observedDistinct,
            ["captured_event_count"] = observedEvents,
            ["matched_project_distinct_keys"] = observedMatchedDistinct,
            ["matched_project_captured_events_before_cap"] = observedMatchedEvents,
            ["selected_keys_observed_events"] = selectedEvents,
            ["selected_unique_event_coverage"] = observedEvents == 0 ? 0.0 : (double)selectedEvents / observedEvents,
            ["from_too_long_observed_keys"] = observedLongKeys.Count,
            ["from_too_long_observed_events"] = observedLongKeys.Sum(x => observed[x.Key]),
        };

        var stats = new JsonObject
        {
            ["schema"] = 1,
            ["tool"] = "GTBox.Core/Engines/GodotNativeMap.cs (C# port of experimental/godot_bridge/project_to_map.py)",
            ["project"] = new JsonObject
            {
                ["game_title"] = PropNode(root, "GameTitle") ?? JsonValue.Create(""),
                ["engine_id"] = PropNode(root, "EngineId") ?? JsonValue.Create(""),
                ["revision"] = PropNode(root, "Revision"),
                ["source_lang"] = PropNode(root, "SourceLang") ?? JsonValue.Create(""),
                ["target_lang"] = PropNode(root, "TargetLang") ?? JsonValue.Create(""),
            },
            ["selection_mode"] = selectionMode,
            ["project_segments"] = segsEl.GetArrayLength(),
            ["excluded_segments"] = markedExcluded,
            ["failed_segments"] = markedFailed,
            ["semantic_valid_segments"] = semanticValid,
            ["normalization_changed_originals"] = changedByNormalization,
            ["original_with_square_brackets"] = origWithSquareBrackets,
            ["duplicate_keys_same_translation"] = duplicateKeys,
            ["duplicate_occurrences_same_translation"] = duplicateOccurrences,
            ["conflicting_translation_keys"] = conflictKeys.Count,
            ["conflicting_translation_segments"] = conflictSegments,
            ["eligible_unique_keys"] = safe.Count,
            ["map_entries"] = selected.Count,
            ["omitted_due_to_bridge_cap"] = omitted,
            ["preserve_raw_keys"] = preserveRawKeys,
            ["escape_line_breaks"] = escapeLineBreaks,
            ["exact_whitespace_marker"] = exactWhitespace,
            ["multiline_selected_keys"] = multilineSelected,
            ["raw_preserved_eligible_keys"] = safe.Count(c => c.Group.RawPreserved),
            ["raw_preserved_selected_keys"] = selected.Count(c => c.Group.RawPreserved),
            ["skipped_reason_counts"] = skipObj,
            ["skipped_samples"] = skipSamplesObj,
            ["captured_from_too_long_samples"] = capturedLongSamples,
            ["capture"] = captureObj,
            ["selected"] = selectedArr,
            ["wire_limits"] = new JsonObject
            {
                ["max_entries"] = MaxEntries,
                ["max_from_utf8_bytes"] = MaxFromBytes,
                ["max_to_utf8_bytes"] = MaxToBytes,
            },
        };

        var statsJson = stats.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
        return new GodotNativeMapResult
        {
            MapText = sb.ToString(),
            StatsJson = statsJson,
            MapEntries = selected.Count,
            EligibleUniqueKeys = safe.Count,
            OmittedDueToBridgeCap = omitted,
            SelectionMode = selectionMode,
        };
    }

    /// <summary>生成并原子写入 map（UTF-8 no BOM、LF）与可选 stats JSON（UTF-8 no BOM、LF）；返回结果。</summary>
    public static GodotNativeMapResult Write(string projectPath, string outPath, string? capturePath = null, string? reportPath = null, bool preserveRawKeys = false, bool escapeLineBreaks = false)
    {
        var result = Generate(projectPath, capturePath, preserveRawKeys, escapeLineBreaks);
        var mapFull = Path.GetFullPath(outPath);
        var reportFull = string.IsNullOrEmpty(reportPath) ? null : Path.GetFullPath(reportPath!);
        var mapTmp = mapFull + ".tmp";
        var reportTmp = reportFull is null ? null : reportFull + ".tmp";
        try
        {
            WriteTemp(mapFull, mapTmp, result.MapText);
            if (reportFull is not null && reportTmp is not null)
                WriteTemp(reportFull, reportTmp, result.StatsJson.Replace("\r\n", "\n") + "\n");
            // 报告先替换、map 最后替换：map 存在即报告已成功；失败清理 .tmp 且不替换目标文件。
            if (reportFull is not null && reportTmp is not null) File.Move(reportTmp, reportFull, true);
            File.Move(mapTmp, mapFull, true);
        }
        catch
        {
            TryDelete(mapTmp);
            if (reportTmp is not null) TryDelete(reportTmp);
            throw;
        }
        return result;
    }

    private static void WriteTemp(string fullPath, string tmpPath, string content)
    {
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllBytes(tmpPath, new UTF8Encoding(false).GetBytes(content));
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static JsonNode? PropNode(JsonElement obj, string name)
        => obj.TryGetProperty(name, out var v) ? JsonNode.Parse(v.GetRawText()) : null;

    private static bool IsPySpace(char c) => char.IsWhiteSpace(c) || (c >= '\u001c' && c <= '\u001f');

    private static string PyStrip(string s)
    {
        var a = 0;
        var b = s.Length;
        while (a < b && IsPySpace(s[a])) a++;
        while (b > a && IsPySpace(s[b - 1])) b--;
        return s.Substring(a, b - a);
    }
}
