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
        self.assertEqual(text, "Start=>开始\n[b]Hi[/b]=>[b]你好[/b]\nA=>甲\nB=>乙\nC=>丙\nD=>丁\nE=>戊\nF=>己\n")
        self.assertEqual(len(text.splitlines()), 8)
        for forbidden in ("Load=>", "Same=>", "Line", "Two  Spaces=>", "FullＡ=>", "A=>B", "ArrowTarget=>",
                          "#Tag=>", "XXXX", "LongT=>", "LeadSpace=>", "TrailTab=>", "Conflict=>", "G=>", "SkipMe=>"):
            self.assertNotIn(forbidden, text)
        self.assertEqual(stats["map_entries"], 8)
        self.assertEqual(stats["eligible_unique_keys"], 11)
        self.assertEqual(stats["omitted_due_to_8_entry_bridge_cap"], 3)
        self.assertEqual(stats["selected"][0]["occurrences_in_project"], 2)
        self.assertEqual(stats["duplicate_keys_same_translation"], 1)
        self.assertEqual(stats["duplicate_occurrences_same_translation"], 1)
        self.assertEqual(stats["conflicting_translation_keys"], 1)
        self.assertEqual(stats["conflicting_translation_segments"], 2)
        self.assertEqual(stats["normalization_changed_originals"], 3)
        self.assertEqual(stats["original_with_square_brackets"], 1)
        self.assertEqual(stats["excluded_segments"], 1)
        skip = stats["skipped_reason_counts"]
        self.assertEqual(skip["empty_translation"], 3)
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
