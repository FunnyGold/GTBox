"""Self-check for project_to_map.py: normalization, wire limits, conflicts, capture ranking, CLI IO."""
import json
from pathlib import Path
import tempfile
import unittest

import project_to_map as p2m


def seg(original, translated, **extra):
    return {"Id": "s", "File": "pck|test", "Locator": "0", "Original": original,
            "Translated": translated, "Kind": "message", **extra}


class ProjectToMapTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.root = Path(self.tmp.name)
        self.project = self.root / "real.project.json"

    def tearDown(self):
        self.tmp.cleanup()

    def write_project(self, segments):
        self.project.write_text(json.dumps({"GameTitle": "fixture", "EngineId": "godot", "Revision": 7,
                                            "SourceLang": "en", "TargetLang": "zh-CN", "Segments": segments},
                                           ensure_ascii=False), encoding="utf-8")

    def test_filters_conflicts_normalization_and_cap(self):
        self.write_project([
            seg("Start", "开始"), seg("Start", "开始"),             # identical duplicate -> one entry, counted duplicate
            {"Original": "SkipMe", "Translated": "", "Excluded": True},
            seg("Load", ""), seg("Load", "   "),
            seg("Same", "Same"), seg("Same2", " Same2 "),
            seg("Line\nBreak", "换行"), seg("Two  Spaces", "空格"), seg("FullＡ", "全角"),  # GTBox normalization changes -> skip
            seg("A=>B", "箭头"), seg("ArrowTarget", "目=>标"),
            seg("#Tag", "标签"), seg("#Tag2", "标签2"),
            seg("  ", "非空译文但原文全空白"),
            seg("X" * 128, "长原文"), seg("LongT", "译" * 86),       # 128B from / 258B to
            seg("LeadSpace", " 前空格"), seg("TrailTab", "后空格\t"),
            seg("Conflict", "冲突一"), seg("Conflict", "冲突二"),    # conflicting key -> excluded entirely
            seg("[b]Hi[/b]", "[b]你好[/b]"),                       # rich markup is opaque, not stripped
            seg("A", "甲"), seg("B", "乙"), seg("C", "丙"), seg("D", "丁"),
            seg("E", "戊"), seg("F", "己"), seg("G", "庚"), seg("H", "辛"), seg("I", "壬"),
        ])
        text, stats = p2m.generate(self.project)
        self.assertEqual(text, "Start=>开始\n[b]Hi[/b]=>[b]你好[/b]\nA=>甲\nB=>乙\nC=>丙\nD=>丁\nE=>戊\nF=>己\nG=>庚\nH=>辛\nI=>壬\n")
        self.assertEqual(len(text.splitlines()), 11)
        for forbidden in ("Load=>", "Same=>", "Line", "Two  Spaces=>", "FullＡ=>", "A=>B", "ArrowTarget=>",
                          "#Tag=>", "XXXX", "LongT=>", "LeadSpace=>", "TrailTab=>", "Conflict=>", "SkipMe=>"):
            self.assertNotIn(forbidden, text)
        self.assertEqual(stats["map_entries"], 11)
        self.assertEqual(stats["eligible_unique_keys"], 11)
        self.assertEqual(stats["omitted_due_to_bridge_cap"], 0)
        self.assertEqual(stats["selected"][0]["occurrences_in_project"], 2)
        self.assertEqual(stats["duplicate_keys_same_translation"], 1)
        self.assertEqual(stats["duplicate_occurrences_same_translation"], 1)
        self.assertEqual(stats["conflicting_translation_keys"], 1)
        self.assertEqual(stats["conflicting_translation_segments"], 2)
        self.assertEqual(stats["normalization_changed_originals"], 3)
        self.assertEqual(stats["original_with_square_brackets"], 1)
        self.assertEqual(stats["excluded_segments"], 1)
        skip = stats["skipped_reason_counts"]
        self.assertEqual(skip["excluded"], 1)       # flagged entries are excluded before emptiness checks
        self.assertEqual(skip["empty_translation"], 2)
        self.assertEqual(skip["empty_original"], 1)
        self.assertEqual(skip["same_as_original"], 2)
        self.assertEqual(skip["normalization_not_wire_exact"], 3)
        self.assertEqual(skip["contains_arrow_delimiter"], 2)
        self.assertEqual(skip["from_starts_with_hash"], 2)
        self.assertEqual(skip["from_too_long"], 1)
        self.assertEqual(skip["to_too_long"], 1)
        self.assertEqual(skip["to_edge_ascii_whitespace"], 1)   # leading space; trailing tab is control_char_or_newline
        self.assertEqual(skip["control_char_or_newline"], 1)
        self.assertEqual(skip["conflicting_translation_key"], 2)

    def test_capacity_64_read_from_header_full_overflow_and_long_edges(self):
        self.assertEqual(p2m.MAX_MAP_ENTRIES, 64)
        self.assertEqual((p2m.MAX_FROM_BYTES, p2m.MAX_TO_BYTES), (127, 255))
        entries = [seg(f"Key{i:02d}", f"译文{i:02d}") for i in range(64)]
        # Exactly-at-limit byte lengths are accepted; one byte over are rejected.
        a127, b255 = "A" * 127, "B" * 255
        entries += [seg(a127, b255), seg("C" * 128, "太长原文"), seg("TooLongTarget", "D" * 256)]
        self.write_project(entries)
        text, stats = p2m.generate(self.project)
        lines = text.splitlines()
        self.assertEqual(len(lines), 64)
        self.assertEqual(lines[0], "Key00=>译文00")
        self.assertEqual(lines[63], "Key63=>译文63")
        self.assertNotIn("TooLongTarget=>", text)
        self.assertEqual(stats["map_entries"], 64)
        self.assertEqual(stats["eligible_unique_keys"], 65)
        self.assertEqual(stats["omitted_due_to_bridge_cap"], 1)
        self.assertEqual(stats["skipped_reason_counts"], {"from_too_long": 1, "to_too_long": 1})
        self.assertEqual(stats["wire_limits"], {"max_entries": 64, "max_from_utf8_bytes": 127, "max_to_utf8_bytes": 255})
        self.write_project([seg(a127, b255), seg("C" * 128, "太长原文"), seg("TooLongTarget", "D" * 256)])
        boundary_text, boundary_stats = p2m.generate(self.project)
        self.assertEqual(boundary_text, a127 + "=>" + b255 + "\n")
        self.assertEqual(boundary_stats["map_entries"], 1)
        # One more eligible project-order key is omitted beyond the 64-entry cap.
        self.write_project([seg(f"Key{i:02d}", f"译文{i:02d}") for i in range(65)])
        text65, stats65 = p2m.generate(self.project)
        self.assertEqual(len(text65.splitlines()), 64)
        self.assertNotIn("Key64=>", text65)
        self.assertEqual((stats65["eligible_unique_keys"], stats65["map_entries"], stats65["omitted_due_to_bridge_cap"]), (65, 64, 1))
        # 70 observed keys ranked by real capture frequency, only best 64 selected.
        self.write_project([seg(f"Key{i:02d}", f"译文{i:02d}") for i in range(70)])
        keys = [f"Key{i:02d}" for i in range(70)]
        capture = self.root / "rank70.jsonl"
        rows = [{"event": "text_captured", "text": k} for i, k in enumerate(keys) for _ in range(70 - i)]
        capture.write_text("\n".join(json.dumps(r) for r in rows) + "\n", encoding="utf-8")
        text70, stats70 = p2m.generate(self.project, capture)
        selected = [x["key"] for x in stats70["selected"]]
        self.assertEqual(len(selected), 64)
        self.assertEqual(selected[:3], ["Key00", "Key01", "Key02"])
        self.assertEqual(selected[-1], "Key63")
        self.assertNotIn("Key64", selected)
        self.assertEqual(stats70["omitted_due_to_bridge_cap"], 6)
        self.assertEqual(len(text70.splitlines()), 64)

    def test_excluded_and_failed_skipped_even_with_nonempty_stale_translations(self):
        self.write_project([
            seg("Keep", "保留正常"),
            seg("Keep", "禁用旧译文", Excluded=True),       # must NOT make Keep conflicting
            seg("Disabled", "禁用译文", Excluded=True),     # stale nonempty translation must not enter map
            seg("Keep2", "正常二"),
            seg("Keep2", "失败旧译文", Failed=True),        # must NOT make Keep2 conflicting
            seg("Broken", "失败旧译文", Failed=True),
            seg("Normal3", "正常三"),
            seg("ExcludedEmpty", "", Excluded=True),
            seg("ExcludedSpaces", "   ", Excluded=True),
            seg("FailedEmpty", "", Failed=True),
            seg("FailedSpaces", " \t ", Failed=True),
            seg("BothFlags", "旧译文", Excluded=True, Failed=True),
        ])
        text, stats = p2m.generate(self.project)
        self.assertEqual(text, "Keep=>保留正常\nKeep2=>正常二\nNormal3=>正常三\n")
        for forbidden in ("禁用旧译文", "禁用译文", "失败旧译文", "ExcludedEmpty=>", "ExcludedSpaces=>", "FailedEmpty=>", "FailedSpaces=>", "BothFlags=>"):
            self.assertNotIn(forbidden, text)
        self.assertEqual(stats["semantic_valid_segments"], 3)
        self.assertEqual(stats["eligible_unique_keys"], 3)
        self.assertEqual(stats["map_entries"], 3)
        self.assertEqual(stats["excluded_segments"], 5)   # Keep(excluded) Disabled ExcludedEmpty ExcludedSpaces BothFlags
        self.assertEqual(stats["failed_segments"], 5)     # Keep2(failed) Broken FailedEmpty FailedSpaces BothFlags
        self.assertEqual(stats["conflicting_translation_keys"], 0)
        self.assertEqual(stats["conflicting_translation_segments"], 0)
        skip = stats["skipped_reason_counts"]
        # BothFlags is counted in both flag totals above but takes excluded priority in skip reasons.
        self.assertEqual(skip["excluded"], 5)
        self.assertEqual(skip["failed"], 4)
        self.assertNotIn("empty_translation", skip)
        self.assertNotIn("conflicting_translation_key", skip)

    def test_capture_ranked_selection_only_observed_keys(self):
        self.write_project([seg("A", "甲A"), seg("B", "乙B"), seg("C", "丙C"), seg("D", "丁D")])
        capture = self.root / "baseline.jsonl"
        rows = [
            {"event": "text_captured", "text": "C"}, {"event": "text_captured", "text": "A"},
            {"event": "text_captured", "text": "C"}, {"event": "text_captured", "text": "B"},
            {"event": "text_captured", "text": "ZZZ"}, {"event": "text_captured", "text": "ZZZ"},
            {"event": "text_applied", "text": "C"}, {"event": "text_captured", "text": ""},
        ]
        capture.write_text("\n".join(json.dumps(r) for r in rows) + "\n{bad-json\n", encoding="utf-8")
        text, stats = p2m.generate(self.project, capture)
        self.assertEqual(text, "C=>丙C\nA=>甲A\nB=>乙B\n")
        self.assertNotIn("D=>", text)
        self.assertEqual(stats["selection_mode"], "observed_capture_ranked")
        self.assertEqual(stats["capture"]["distinct_nonempty_captured_texts"], 4)
        self.assertEqual(stats["capture"]["captured_event_count"], 6)
        self.assertEqual(stats["capture"]["matched_project_distinct_keys"], 3)
        self.assertEqual(stats["capture"]["matched_project_captured_events_before_cap"], 4)
        self.assertEqual(stats["capture"]["selected_keys_observed_events"], 4)
        self.assertAlmostEqual(stats["capture"]["selected_unique_event_coverage"], 4 / 6)
        self.assertEqual([x["observed_captured_count"] for x in stats["selected"]], [2, 1, 1])

    def test_cli_writes_utf8_no_bom_and_report(self):
        self.write_project([seg("Start", "开始\n第二行")])  # newline target is unsafe -> empty map
        out = self.root / "out" / "test.map"
        report = self.root / "out" / "stats.json"
        rc = p2m.main(["--project", str(self.project), "--out", str(out), "--report", str(report)])
        self.assertEqual(rc, 0)
        self.assertEqual(out.read_bytes(), b"")
        stats = json.loads(report.read_text(encoding="utf-8"))
        self.assertEqual(stats["map_entries"], 0)
        self.assertEqual(stats["skipped_reason_counts"].get("control_char_or_newline"), 1)
        # Valid output: LF only, no BOM, one entry per line.
        self.write_project([seg("Start", "开始")])
        rc = p2m.main(["--project", str(self.project), "--out", str(out), "--report", str(report)])
        self.assertEqual(rc, 0)
        self.assertEqual(out.read_bytes(), "Start=>开始\n".encode("utf-8"))

    def test_invalid_schema_is_rejected(self):
        self.project.write_text('{"Segments": 3}', encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "TranslationProject"):
            p2m.generate(self.project)
        rc = p2m.main(["--project", str(self.root / "absent.json"), "--out", str(self.root / "x.map")])
        self.assertEqual(rc, 2)


if __name__ == "__main__":
    unittest.main(verbosity=2)
