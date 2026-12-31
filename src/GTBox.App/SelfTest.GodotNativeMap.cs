using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using GTBox.Core;
using GTBox.Core.Engines;

namespace GTBox.App;

public static partial class SelfTest
{
    private static JsonObject MapSeg(string original, string translated, bool? excluded = null, bool? failed = null)
    {
        var s = new JsonObject
        {
            ["Id"] = "s", ["File"] = "pck|test", ["Locator"] = "0",
            ["Original"] = original, ["Translated"] = translated, ["Kind"] = "message",
        };
        if (excluded.HasValue) s["Excluded"] = excluded.Value;
        if (failed.HasValue) s["Failed"] = failed.Value;
        return s;
    }

    private static string WriteMapProject(string file, IEnumerable<JsonObject> segments, string title = "fixture")
    {
        var arr = new JsonArray();
        foreach (var s in segments) arr.Add(s);
        var root = new JsonObject
        {
            ["GameTitle"] = title, ["EngineId"] = "godot", ["Revision"] = 7,
            ["SourceLang"] = "en", ["TargetLang"] = "zh-CN", ["Segments"] = arr,
        };
        File.WriteAllText(file, root.ToJsonString(), new UTF8Encoding(false));
        return file;
    }

    private static JsonNode ParseStats(GodotNativeMapResult r) => JsonNode.Parse(r.StatsJson)!;

    private static int StatInt(JsonNode stats, string key, params string[] path)
    {
        var n = stats;
        foreach (var p in path) n = n![p]!;
        return n![key]!.GetValue<int>();
    }

    private static int SkipCount(JsonNode stats, string reason)
    {
        var skip = stats["skipped_reason_counts"]!.AsObject();
        return skip.TryGetPropertyValue(reason, out var v) && v is not null ? v.GetValue<int>() : 0;
    }

    /// <summary>T5-C（Round147）：C# project→map 自测——语义对齐实验 project_to_map.py（过滤/冲突/规范化/64槽/线缆/capture 排序/IO）。</summary>
    private static void TestGodotNativeMap()
    {
        var root = Path.Combine(AppPaths.DataDir, "selftest-godotnative-map");
        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            Directory.CreateDirectory(root);
            var project = Path.Combine(root, "real.project.json");

            // 1) 过滤/冲突/规范化/线缆限制（与实验 test_project_to_map.py 相同夹具）。
            var segs = new List<JsonObject>
            {
                MapSeg("Start", "开始"), MapSeg("Start", "开始"),
                MapSeg("SkipMe", "", excluded: true),
                MapSeg("Load", ""), MapSeg("Load", "   "),
                MapSeg("Same", "Same"), MapSeg("Same2", " Same2 "),
                MapSeg("Line\nBreak", "换行"), MapSeg("Two  Spaces", "空格"), MapSeg("FullＡ", "全角"),
                MapSeg("A=>B", "箭头"), MapSeg("ArrowTarget", "目=>标"),
                MapSeg("#Tag", "标签"), MapSeg("#Tag2", "标签2"),
                MapSeg("  ", "非空译文但原文全空白"),
                MapSeg(new string('X', 128), "长原文"), MapSeg("LongT", new string('译', 86)),
                MapSeg("LeadSpace", " 前空格"), MapSeg("TrailTab", "后空格\t"),
                MapSeg("Conflict", "冲突一"), MapSeg("Conflict", "冲突二"),
                MapSeg("[b]Hi[/b]", "[b]你好[/b]"),
                MapSeg("A", "甲"), MapSeg("B", "乙"), MapSeg("C", "丙"), MapSeg("D", "丁"),
                MapSeg("E", "戊"), MapSeg("F", "己"), MapSeg("G", "庚"), MapSeg("H", "辛"), MapSeg("I", "壬"),
            };
            WriteMapProject(project, segs);
            var r1 = GodotNativeMap.Generate(project);
            var expected1 = "Start=>开始\n[b]Hi[/b]=>[b]你好[/b]\nA=>甲\nB=>乙\nC=>丙\nD=>丁\nE=>戊\nF=>己\nG=>庚\nH=>辛\nI=>壬\n";
            var s1 = ParseStats(r1);
            var filtersOk = r1.MapText == expected1
                && r1.MapEntries == 11 && r1.EligibleUniqueKeys == 11 && r1.OmittedDueToBridgeCap == 0
                && s1["selected"]![0]!["occurrences_in_project"]!.GetValue<int>() == 2
                && StatInt(s1, "duplicate_keys_same_translation") == 1
                && StatInt(s1, "duplicate_occurrences_same_translation") == 1
                && StatInt(s1, "conflicting_translation_keys") == 1
                && StatInt(s1, "conflicting_translation_segments") == 2
                && StatInt(s1, "normalization_changed_originals") == 3
                && StatInt(s1, "original_with_square_brackets") == 1
                && StatInt(s1, "excluded_segments") == 1
                && SkipCount(s1, "excluded") == 1 && SkipCount(s1, "empty_translation") == 2 && SkipCount(s1, "empty_original") == 1
                && SkipCount(s1, "same_as_original") == 2 && SkipCount(s1, "normalization_not_wire_exact") == 3
                && SkipCount(s1, "contains_arrow_delimiter") == 2 && SkipCount(s1, "from_starts_with_hash") == 2
                && SkipCount(s1, "from_too_long") == 1 && SkipCount(s1, "to_too_long") == 1
                && SkipCount(s1, "to_edge_ascii_whitespace") == 1 && SkipCount(s1, "control_char_or_newline") == 1
                && SkipCount(s1, "conflicting_translation_key") == 2;
            Check("Godot 原生桥 project→map：过滤/冲突/规范化/线缆限制与实验夹具一致", filtersOk,
                $"entries={r1.MapEntries} eligible={r1.EligibleUniqueKeys} len={r1.MapText.Length}");

            var ss1 = s1["skipped_samples"]!.AsObject();
            var normArr = ss1["normalization_not_wire_exact"]?.AsArray();
            var fromLongArr = ss1["from_too_long"]?.AsArray();
            var toLongArr = ss1["to_too_long"]?.AsArray();
            var normSampleFound = false;
            if (normArr is not null) foreach (var n in normArr) if (n is not null && n["text"]!.GetValue<string>().Contains("FullＡ", StringComparison.Ordinal)) normSampleFound = true;
            var samplesSubsetOk = true;
            foreach (var kv in ss1) if (SkipCount(s1, kv.Key) <= 0) samplesSubsetOk = false;
            var samplesOk = samplesSubsetOk && normArr is { Count: >= 1 and <= GodotNativeMap.MaxSkipSamplesPerReason }
                && normSampleFound && fromLongArr is { Count: 1 } && toLongArr is { Count: 1 }
                && fromLongArr[0]!["text"]!.GetValue<string>().EndsWith("…", StringComparison.Ordinal)
                && fromLongArr[0]!["utf8_bytes"]!.GetValue<int>() == 128
                && toLongArr[0]!["utf8_bytes"]!.GetValue<int>() == 258;
            Check("Godot 原生桥 project→map：skipped_samples 每类最多3条/预览截断且含原始UTF-8字节", samplesOk,
                $"normSamples={normArr?.Count ?? 0} from128={fromLongArr?.Count ?? 0} to258={toLongArr?.Count ?? 0} subset={samplesSubsetOk}");

            // 3c) --preserve-raw-keys：默认 OFF 与 1.89.9 行为一致；ON 时 raw 省略号/尾部空格/全角入 map，冲突/控制符/超长仍拒。
            WriteMapProject(project, new[]
            {
                MapSeg("Skipping…", "跳过…"), MapSeg("Start", "开始"), MapSeg("Start ", "开始空格"),
                MapSeg("FullＡ", "全角"), MapSeg("Dup…", "冲突一"), MapSeg("Dup…", "冲突二"),
                MapSeg("Line\nBreak", "换行"), MapSeg(new string('X', 128), "太长原文"), MapSeg("Ok", "好"),
            });
            var rawOff = GodotNativeMap.Generate(project);
            var rawOn = GodotNativeMap.Generate(project, null, true);
            var sRawOff = ParseStats(rawOff);
            var sRawOn = ParseStats(rawOn);
            var rawOnLines = rawOn.MapText.TrimEnd('\n').Split('\n');
            var selRawOn = sRawOn["selected"]!.AsArray();
            var rawPreservedSelKeys = selRawOn
                .Where(x => x!["raw_preserved"]!.GetValue<bool>())
                .Select(x => x!["key"]!.GetValue<string>())
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToArray();
            var rawSelectedFlagsOk = selRawOn.Count == 5
                && selRawOn.All(x => x!["raw_preserved"] is not null)
                && rawPreservedSelKeys.SequenceEqual(new[] { "FullＡ", "Skipping…", "Start " })
                && sRawOff["selected"]!.AsArray().All(x => !x!["raw_preserved"]!.GetValue<bool>());
            var rawOk = rawOff.MapText == "Start=>开始\nOk=>好\n" && rawOff.MapEntries == 2
                && SkipCount(sRawOff, "normalization_not_wire_exact") == 6 && rawOff.StatsJson.Contains("\"preserve_raw_keys\": false", StringComparison.Ordinal)
                && rawOn.MapEntries == 5 && rawOnLines.Length == 6
                && rawOnLines[0] == "# gtbox-map-exact=1"
                && rawOn.MapText.Contains("Skipping…=>跳过…", StringComparison.Ordinal)
                && rawOn.MapText.Contains("Start =>开始空格", StringComparison.Ordinal)
                && rawOn.MapText.Contains("FullＡ=>全角", StringComparison.Ordinal)
                && rawOn.MapText.Contains("Start=>开始", StringComparison.Ordinal)
                && rawOn.MapText.Contains("Ok=>好", StringComparison.Ordinal)
                && !rawOn.MapText.Contains("Dup…=>", StringComparison.Ordinal) && !rawOn.MapText.Contains("Line\nBreak=>", StringComparison.Ordinal)
                && !rawOn.MapText.Contains("TooLong", StringComparison.Ordinal) && !rawOn.MapText.Contains(new string('X', 128), StringComparison.Ordinal)
                && StatInt(sRawOn, "raw_preserved_eligible_keys") == 3 && StatInt(sRawOn, "raw_preserved_selected_keys") == 3
                && StatInt(sRawOn, "conflicting_translation_keys") == 1 && SkipCount(sRawOn, "normalization_not_wire_exact") == 0
                && SkipCount(sRawOn, "control_char_or_newline") == 1 && SkipCount(sRawOn, "from_too_long") == 1
                && rawSelectedFlagsOk
                && rawOn.StatsJson.Contains("\"preserve_raw_keys\": true", StringComparison.Ordinal)
                && rawOn.StatsJson.Contains("\"exact_whitespace_marker\": true", StringComparison.Ordinal)
                && rawOff.StatsJson.Contains("\"exact_whitespace_marker\": false", StringComparison.Ordinal);
            Check("Godot 原生桥 project→map：--preserve-raw-keys 默认OFF/开启保留raw键且冲突控制符超长仍拒", rawOk,
                $"off_entries={rawOff.MapEntries} on_entries={rawOn.MapEntries} on_lines={rawOnLines.Length} rawPreservedEligible={sRawOn["raw_preserved_eligible_keys"]} rawSelectedFlags={rawSelectedFlagsOk} exactMarker={rawOnLines[0] == "# gtbox-map-exact=1"}");

            // 3d) --escape-line-breaks：多行/CRLF/反斜杠转义 marker=2；默认/仅preserve raw 仍拒换行。
            WriteMapProject(project, new[]
            {
                MapSeg("Line\nBreak", "换\n行"), MapSeg("CRLF\r\nTwo", "一\r\n二"),
                MapSeg("Back\\Slash", "译\\文"), MapSeg("Normal", "正常"),
            });
            var escOff = GodotNativeMap.Generate(project);
            var escRawOnly = GodotNativeMap.Generate(project, null, true, false);
            var escOn = GodotNativeMap.Generate(project, null, true, true);
            var sEscOn = ParseStats(escOn);
            var escOnLines = escOn.MapText.TrimEnd('\n').Split('\n');
            var escMarker2 = escOnLines.Length > 0 && escOnLines[0] == "# gtbox-map-exact=2";
            var escOk = escOff.MapEntries == 2 && escRawOnly.MapEntries == 2
                && !escOff.MapText.Contains("Line", StringComparison.Ordinal)
                && escOff.MapText.Contains("Back\\Slash=>译\\文", StringComparison.Ordinal)
                && escOn.MapEntries == 4 && escOnLines.Length == 5
                && escMarker2
                && escOn.MapText.Contains("Line\\nBreak=>换\\n行", StringComparison.Ordinal)
                && escOn.MapText.Contains("CRLF\\r\\nTwo=>一\\r\\n二", StringComparison.Ordinal)
                && escOn.MapText.Contains("Back\\\\Slash=>译\\\\文", StringComparison.Ordinal)
                && escOn.MapText.Contains("Normal=>正常", StringComparison.Ordinal)
                && StatInt(sEscOn, "multiline_selected_keys") == 2
                && sEscOn["escape_line_breaks"]!.GetValue<bool>()
                && sEscOn["exact_whitespace_marker"]!.GetValue<bool>();
            Check("Godot 原生桥 project→map：--escape-line-breaks 多行/CRLF/反斜杠转义且默认仍拒控制符", escOk,
                $"off={escOff.MapEntries} rawOnly={escRawOnly.MapEntries} on={escOn.MapEntries} onLines={escOnLines.Length} marker2={escMarker2}");

            // 2) 64 槽 + 127/255 字节边界 + 溢出拒绝 + 项目顺序截断。
            var a127 = new string('A', 127);
            var b255 = new string('B', 255);
            var capSegs = new List<JsonObject>();
            for (var i = 0; i < 64; i++) capSegs.Add(MapSeg($"Key{i:00}", $"译文{i:00}"));
            capSegs.Add(MapSeg(a127, b255));
            capSegs.Add(MapSeg(new string('C', 128), "太长原文"));
            capSegs.Add(MapSeg("TooLongTarget", new string('D', 256)));
            WriteMapProject(project, capSegs);
            var r2 = GodotNativeMap.Generate(project);
            var s2 = ParseStats(r2);
            var lines2 = r2.MapText.TrimEnd('\n').Split('\n');
            var capOk = lines2.Length == 64 && lines2[0] == "Key00=>译文00" && lines2[63] == "Key63=>译文63"
                && !r2.MapText.Contains("TooLongTarget=>", StringComparison.Ordinal)
                && StatInt(s2, "map_entries") == 64 && StatInt(s2, "eligible_unique_keys") == 65
                && StatInt(s2, "omitted_due_to_bridge_cap") == 1
                && SkipCount(s2, "from_too_long") == 1 && SkipCount(s2, "to_too_long") == 1
                && StatInt(s2, "max_entries", "wire_limits") == 64
                && StatInt(s2, "max_from_utf8_bytes", "wire_limits") == 127
                && StatInt(s2, "max_to_utf8_bytes", "wire_limits") == 255;
            WriteMapProject(project, new[] { MapSeg(a127, b255), MapSeg(new string('C', 128), "太长原文"), MapSeg("TooLongTarget", new string('D', 256)) });
            var r2b = GodotNativeMap.Generate(project);
            var boundaryOk = r2b.MapText == a127 + "=>" + b255 + "\n" && r2b.MapEntries == 1;
            var seg65 = new List<JsonObject>();
            for (var i = 0; i < 65; i++) seg65.Add(MapSeg($"Key{i:00}", $"译文{i:00}"));
            WriteMapProject(project, seg65);
            var r2c = GodotNativeMap.Generate(project);
            var cap65Ok = r2c.MapText.TrimEnd('\n').Split('\n').Length == 64 && !r2c.MapText.Contains("Key64=>", StringComparison.Ordinal)
                && r2c.EligibleUniqueKeys == 65 && r2c.MapEntries == 64 && r2c.OmittedDueToBridgeCap == 1;
            Check("Godot 原生桥 project→map：64 槽/127B/255B 边界与溢出截断", capOk && boundaryOk && cap65Ok,
                $"cap64={capOk} boundary={boundaryOk} cap65={cap65Ok}");

            // 3) capture 频次排序（只选观察到的键；坏行忽略；applied/空文本不计）。
            WriteMapProject(project, new[] { MapSeg("A", "甲A"), MapSeg("B", "乙B"), MapSeg("C", "丙C"), MapSeg("D", "丁D") });
            var capture = Path.Combine(root, "baseline.jsonl");
            var rows = "{\"event\":\"text_captured\",\"text\":\"C\"}\n{\"event\":\"text_captured\",\"text\":\"A\"}\n"
                + "{\"event\":\"text_captured\",\"text\":\"C\"}\n{\"event\":\"text_captured\",\"text\":\"B\"}\n"
                + "{\"event\":\"text_captured\",\"text\":\"ZZZ\"}\n{\"event\":\"text_captured\",\"text\":\"ZZZ\"}\n"
                + "{\"event\":\"text_applied\",\"text\":\"C\"}\n{\"event\":\"text_captured\",\"text\":\"\"}\n{bad-json\n";
            File.WriteAllText(capture, rows, new UTF8Encoding(false));
            var r3 = GodotNativeMap.Generate(project, capture);
            var s3 = ParseStats(r3);
            var sel3 = s3["selected"]!.AsArray();
            var capRankOk = r3.MapText == "C=>丙C\nA=>甲A\nB=>乙B\n"
                && r3.SelectionMode == "observed_capture_ranked"
                && StatInt(s3, "distinct_nonempty_captured_texts", "capture") == 4
                && StatInt(s3, "captured_event_count", "capture") == 6
                && StatInt(s3, "matched_project_distinct_keys", "capture") == 3
                && StatInt(s3, "matched_project_captured_events_before_cap", "capture") == 4
                && StatInt(s3, "selected_keys_observed_events", "capture") == 4
                && Math.Abs(s3["capture"]!["selected_unique_event_coverage"]!.GetValue<double>() - 4.0 / 6.0) < 1e-9
                && sel3.Count == 3 && sel3[0]!["observed_captured_count"]!.GetValue<int>() == 2
                && sel3[1]!["observed_captured_count"]!.GetValue<int>() == 1 && sel3[2]!["observed_captured_count"]!.GetValue<int>() == 1;
            Check("Godot 原生桥 project→map：capture 频次排序/坏行容忍/覆盖统计", capRankOk,
                $"mode={r3.SelectionMode} text={r3.MapText.Replace("\n", "|")}");

            // 3a2) capture 观察到的 from_too_long 长键：计数/事件/有界样例（Phase2 D 重评依据）。
            var longObs = new string('L', 128);
            var longUnobs = new string('U', 128);
            WriteMapProject(project, new[] { MapSeg(longObs, "长文"), MapSeg(longUnobs, "未观察长文"), MapSeg("Mid", "中") });
            var longCap = Path.Combine(root, "baseline-long.jsonl");
            File.WriteAllText(longCap,
                "{\"event\":\"text_captured\",\"text\":\"" + longObs + "\"}\n"
                + "{\"event\":\"text_captured\",\"text\":\"Mid\"}\n"
                + "{\"event\":\"text_captured\",\"text\":\"" + longObs + "\"}\n", new UTF8Encoding(false));
            var rLong = GodotNativeMap.Generate(project, longCap);
            var sLong = ParseStats(rLong);
            var longSamples = sLong["captured_from_too_long_samples"]!.AsArray();
            var longCapOk = rLong.MapEntries == 1 && SkipCount(sLong, "from_too_long") == 2
                && StatInt(sLong, "from_too_long_observed_keys", "capture") == 1
                && StatInt(sLong, "from_too_long_observed_events", "capture") == 2
                && longSamples.Count == 1
                && longSamples[0]!["text"]!.GetValue<string>() == new string('L', 80) + "…"
                && longSamples[0]!["utf8_bytes"]!.GetValue<int>() == 128
                && longSamples[0]!["captured_count"]!.GetValue<int>() == 2;
            Check("Godot 原生桥 project→map：capture观察到的from_too_long长键计数/事件/有界样例", longCapOk,
                $"entries={rLong.MapEntries} skipLong={SkipCount(sLong, "from_too_long")} obsKeys={StatInt(sLong, "from_too_long_observed_keys", "capture")} obsEvents={StatInt(sLong, "from_too_long_observed_events", "capture")} samples={longSamples.Count}");

            // 3b) capture 排序超过 64 槽：频次降序 + 同频首现序稳定；只选已观察键；omitted/覆盖统计与截断顺序。
            var segsBig = new List<JsonObject>();
            for (var i = 0; i < 73; i++) segsBig.Add(MapSeg($"K{i:00}", $"T{i:00}"));
            WriteMapProject(project, segsBig);
            var bigCapture = Path.Combine(root, "baseline-big.jsonl");
            var bigRows = new StringBuilder();
            for (var i = 0; i < 60; i++) bigRows.Append("{\"event\":\"text_captured\",\"text\":\"K").Append(i.ToString("00")).Append("\"}\n");
            for (var i = 60; i < 70; i++)
                for (var n = 0; n < 3; n++) bigRows.Append("{\"event\":\"text_captured\",\"text\":\"K").Append(i.ToString("00")).Append("\"}\n");
            for (var n = 0; n < 10; n++) bigRows.Append("{\"event\":\"text_captured\",\"text\":\"UNKNOWN\"}\n");
            File.WriteAllText(bigCapture, bigRows.ToString(), new UTF8Encoding(false));
            var rBig = GodotNativeMap.Generate(project, bigCapture);
            var sBig = ParseStats(rBig);
            var linesBig = rBig.MapText.TrimEnd('\n').Split('\n');
            var selBig = sBig["selected"]!.AsArray();
            var bigCapOk = linesBig.Length == 64
                && linesBig[0] == "K60=>T60" && linesBig[9] == "K69=>T69"
                && linesBig[10] == "K00=>T00" && linesBig[63] == "K53=>T53"
                && !rBig.MapText.Contains("K54=>", StringComparison.Ordinal) && !rBig.MapText.Contains("K59=>", StringComparison.Ordinal)
                && !rBig.MapText.Contains("K70=>", StringComparison.Ordinal) && !rBig.MapText.Contains("UNKNOWN=>", StringComparison.Ordinal)
                && rBig.SelectionMode == "observed_capture_ranked" && rBig.MapEntries == 64 && rBig.EligibleUniqueKeys == 73 && rBig.OmittedDueToBridgeCap == 6
                && StatInt(sBig, "omitted_due_to_bridge_cap") == 6 && StatInt(sBig, "map_entries") == 64 && StatInt(sBig, "eligible_unique_keys") == 73
                && StatInt(sBig, "distinct_nonempty_captured_texts", "capture") == 71
                && StatInt(sBig, "captured_event_count", "capture") == 100
                && StatInt(sBig, "matched_project_distinct_keys", "capture") == 70
                && StatInt(sBig, "matched_project_captured_events_before_cap", "capture") == 90
                && StatInt(sBig, "selected_keys_observed_events", "capture") == 84
                && Math.Abs(sBig["capture"]!["selected_unique_event_coverage"]!.GetValue<double>() - 0.84) < 1e-9
                && selBig.Count == 64
                && selBig[0]!["key"]!.GetValue<string>() == "K60" && selBig[0]!["observed_captured_count"]!.GetValue<int>() == 3
                && selBig[9]!["key"]!.GetValue<string>() == "K69" && selBig[9]!["observed_captured_count"]!.GetValue<int>() == 3
                && selBig[10]!["key"]!.GetValue<string>() == "K00" && selBig[10]!["observed_captured_count"]!.GetValue<int>() == 1
                && selBig[63]!["key"]!.GetValue<string>() == "K53" && selBig[63]!["observed_captured_count"]!.GetValue<int>() == 1;
            Check("Godot 原生桥 project→map：capture >64槽频次降序/首现序稳定/只选已观察键/omitted与覆盖统计", bigCapOk,
                $"entries={rBig.MapEntries} eligible={rBig.EligibleUniqueKeys} omitted={rBig.OmittedDueToBridgeCap} first={linesBig[0]} last={linesBig[^1]} sel={selBig.Count}");

            // 4) Excluded/Failed 在分组前排除：残留译文不生成冲突/不入 map。
            WriteMapProject(project, new[]
            {
                MapSeg("Keep", "保留正常"), MapSeg("Keep", "禁用旧译文", excluded: true),
                MapSeg("Disabled", "禁用译文", excluded: true), MapSeg("Keep2", "正常二"),
                MapSeg("Keep2", "失败旧译文", failed: true), MapSeg("Broken", "失败旧译文", failed: true),
                MapSeg("Normal3", "正常三"), MapSeg("ExcludedEmpty", "", excluded: true),
                MapSeg("ExcludedSpaces", "   ", excluded: true), MapSeg("FailedEmpty", "", failed: true),
                MapSeg("FailedSpaces", " \t ", failed: true), MapSeg("BothFlags", "旧译文", excluded: true, failed: true),
            });
            var r4 = GodotNativeMap.Generate(project);
            var s4 = ParseStats(r4);
            var flagOk = r4.MapText == "Keep=>保留正常\nKeep2=>正常二\nNormal3=>正常三\n"
                && StatInt(s4, "semantic_valid_segments") == 3 && StatInt(s4, "eligible_unique_keys") == 3 && StatInt(s4, "map_entries") == 3
                && StatInt(s4, "excluded_segments") == 5 && StatInt(s4, "failed_segments") == 5
                && StatInt(s4, "conflicting_translation_keys") == 0 && StatInt(s4, "conflicting_translation_segments") == 0
                && SkipCount(s4, "excluded") == 5 && SkipCount(s4, "failed") == 4
                && SkipCount(s4, "empty_translation") == 0 && SkipCount(s4, "conflicting_translation_key") == 0;
            Check("Godot 原生桥 project→map：Excluded/Failed 优先排除且不制造冲突", flagOk,
                $"entries={r4.MapEntries} excluded={StatInt(s4, "excluded_segments")} failed={StatInt(s4, "failed_segments")}");

            // 5) 无效 schema/缺失文件 fail-closed；输出 UTF-8 no BOM/LF；新行译文→空 map；BOM 项目可读；规范化行为。
            var invalidThrown = false;
            File.WriteAllText(project, "{\"Segments\": 3}", new UTF8Encoding(false));
            try { GodotNativeMap.Generate(project); } catch (InvalidDataException) { invalidThrown = true; }
            var absentThrown = false;
            try { GodotNativeMap.Generate(Path.Combine(root, "absent.json")); } catch (FileNotFoundException) { absentThrown = true; }
            WriteMapProject(project, new[] { MapSeg("Start", "开始\n第二行") });
            var outMap = Path.Combine(root, "out", "test.map");
            var report = Path.Combine(root, "out", "stats.json");
            var w1 = GodotNativeMap.Write(project, outMap, null, report);
            var newlineMap = File.ReadAllBytes(outMap);
            var report1 = JsonNode.Parse(File.ReadAllText(report))!;
            var newlineOk = w1.MapEntries == 0 && newlineMap.Length == 0 && SkipCount(report1, "control_char_or_newline") == 1
                && StatInt(report1, "map_entries") == 0;
            var bomProject = Path.Combine(root, "bom.project.json");
            File.WriteAllText(bomProject, new JsonObject
            {
                ["GameTitle"] = "bom", ["EngineId"] = "godot",
                ["Segments"] = new JsonArray { MapSeg("Start", "开始") },
            }.ToJsonString(), new UTF8Encoding(true));
            var w2 = GodotNativeMap.Write(bomProject, outMap, null, report);
            var bytes2 = File.ReadAllBytes(outMap);
            var expectedBytes = new UTF8Encoding(false).GetBytes("Start=>开始\n");
            var ioOk = w2.MapEntries == 1 && bytes2.SequenceEqual(expectedBytes) && bytes2.Length > 0 && bytes2[0] == (byte)'S' && bytes2[^1] == (byte)'\n'
                && !(bytes2.Length >= 3 && bytes2[0] == 0xEF && bytes2[1] == 0xBB && bytes2[2] == 0xBF);
            var normOk = GodotNativeMap.NormalizeKey("  Ａ  B ") == "A B" && GodotNativeMap.NormalizeKey("  Start ") == "Start"
                && GodotNativeMap.WireProblem(new string('A', 127), new string('B', 255)) is null
                && GodotNativeMap.WireProblem(new string('C', 128), "x") == "from_too_long"
                && GodotNativeMap.WireProblem("x", new string('D', 256)) == "to_too_long";
            Check("Godot 原生桥 project→map：无效输入 fail-closed/UTF-8 no BOM/LF/规范化断言", invalidThrown && absentThrown && newlineOk && ioOk && normOk,
                $"invalid={invalidThrown} absent={absentThrown} newline={newlineOk} io={ioOk} norm={normOk}");

            Directory.Delete(root, true);
        }
        catch (Exception ex)
        {
            Check("Godot 原生桥 project→map 自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
