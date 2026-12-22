"""Convert a real GTBox TranslationProject JSON into the experimental native bridge map.

Usage:
  python project_to_map.py --project <id>.project.json --out <file.map> [--capture <baseline capture.jsonl>] [--report stats.json]

Rules mirror GTBox.Core.Runtime.RuntimeDictionary for keys (NFKC + whitespace collapse + trim,
skip whitespace-only / trimmed-identical entries), exclude Excluded/Failed entries before any
grouping even if stale Translated is non-empty, plus fail-closed validation for the bridge's
strict UTF-8 line map: bridge table capacity GTBOX_MAP_MAX (currently 64), from < 128 bytes,
to < 256 bytes, no line breaks/control
characters, no "=>" ambiguity, no leading "#", no lossy ASCII edge whitespace in target, and
only keys that are already byte-identical to the normalized GTBox key. The native bridge compares
the raw Label string exactly; entries GTBox would only hit after normalization are skipped and counted.
"""
from __future__ import annotations

import argparse
from collections import Counter, defaultdict
import json
import os
from pathlib import Path
import re
import sys
import unicodedata


def _header_uint(name: str) -> int:
    """Read one u32 limit from the single shared-memory layout header (no duplicate Python magic)."""
    header = Path(__file__).resolve().parent / "src" / "shm_ring.h"
    m = re.search(rf"\b{re.escape(name)}\s*=\s*(\d+)u?\s*;", header.read_text(encoding="utf-8"))
    if not m:
        raise RuntimeError(f"missing {name} in {header}")
    return int(m.group(1))


MAX_MAP_ENTRIES = _header_uint("GTBOX_MAP_MAX")
MAX_FROM_BYTES = _header_uint("GTBOX_MAP_FROM_MAX") - 1   # C buffer includes terminating NUL
MAX_TO_BYTES = _header_uint("GTBOX_MAP_TO_MAX") - 1


def normalize_key(text: str) -> str:
    """Same key normalization as GTBox RuntimeDictionary.Normalize (NFKC + collapse whitespace + trim)."""
    out: list[str] = []
    space = False
    for c in unicodedata.normalize("NFKC", text):
        if c.isspace():
            if not space and out:
                out.append(" ")
                space = True
        else:
            out.append(c)
            space = False
    return "".join(out).strip()


def _wire_problem(key: str, translated: str) -> str | None:
    if len(key.encode("utf-8")) > MAX_FROM_BYTES:
        return "from_too_long"
    if len(translated.encode("utf-8")) > MAX_TO_BYTES:
        return "to_too_long"
    if any((ord(c) < 32 or ord(c) == 127) for c in key + translated):
        return "control_char_or_newline"
    if "=>" in key or "=>" in translated:
        return "contains_arrow_delimiter"
    if key.startswith("#"):
        return "from_starts_with_hash"
    # Injector's trim_ascii strips leading/trailing spaces/tabs/CR around each side.
    if translated[:1] in (" ", "\t") or translated[-1:] in (" ", "\t"):
        return "to_edge_ascii_whitespace"
    return None


def _load_capture_counts(path: str | os.PathLike | None) -> Counter:
    counts: Counter = Counter()
    if path is None:
        return counts
    with open(path, "r", encoding="utf-8", errors="replace") as f:
        for line in f:
            try:
                row = json.loads(line)
            except json.JSONDecodeError:
                continue
            if isinstance(row, dict) and row.get("event") == "text_captured":
                text = row.get("text")
                if isinstance(text, str) and text:
                    counts[text] += 1
    return counts


def generate(project_path: str | os.PathLike, capture_path: str | os.PathLike | None = None):
    """Return (map_text, stats). Reads project/capture only; caller writes the returned map."""
    with open(project_path, "r", encoding="utf-8-sig") as f:
        project = json.load(f)
    if not isinstance(project, dict) or not isinstance(project.get("Segments"), list):
        raise ValueError("not a GTBox TranslationProject: expected object with Segments array")
    segments = project["Segments"]
    skip: Counter = Counter()
    marked_excluded = marked_failed = semantic_valid = changed_by_normalization = 0
    orig_with_square_brackets = 0
    # key -> {first index, occurrence count, distinct translation values}
    groups: dict[str, dict] = {}
    for index, seg in enumerate(segments):
        if not isinstance(seg, dict):
            skip["non_object_segment"] += 1
            continue
        is_excluded = seg.get("Excluded") is True
        is_failed = seg.get("Failed") is True
        if is_excluded:
            marked_excluded += 1
        if is_failed:
            marked_failed += 1
        original = seg.get("Original")
        translated = seg.get("Translated")
        if not isinstance(original, str) or not isinstance(translated, str):
            skip["non_string_field"] += 1
            continue
        # Excluded/Failed entries are disabled even when a stale Translated is still present;
        # keep them out of groups so they neither enter the map nor conflict-delete a live key.
        if is_excluded:
            skip["excluded"] += 1
            continue
        if is_failed:
            skip["failed"] += 1
            continue
        if not original.strip():
            skip["empty_original"] += 1
            continue
        if not translated.strip():
            skip["empty_translation"] += 1
            continue
        if original.strip() == translated.strip():
            skip["same_as_original"] += 1
            continue
        semantic_valid += 1
        if "[" in original and "]" in original:
            orig_with_square_brackets += 1
        key = normalize_key(original)
        if not key:
            skip["normalized_key_empty"] += 1
            continue
        # Native Label::set_text has no normalization layer; only emit keys GTBox would match identically raw.
        if key != original:
            changed_by_normalization += 1
            skip["normalization_not_wire_exact"] += 1
            continue
        g = groups.get(key)
        if g is None:
            groups[key] = {"first_index": index, "count": 1, "translations": {translated},
                           "translated": translated, "file": seg.get("File", ""), "locator": seg.get("Locator", "")}
        else:
            g["count"] += 1
            g["translations"].add(translated)
    conflicts = {k: g for k, g in groups.items() if len(g["translations"]) > 1}
    safe: dict[str, dict] = {}
    duplicate_keys = duplicate_occurrences = 0
    for key, g in groups.items():
        if key in conflicts:
            skip["conflicting_translation_key"] += g["count"]
            continue
        if g["count"] > 1:
            duplicate_keys += 1
            duplicate_occurrences += g["count"] - 1
        translated = g["translated"]
        problem = _wire_problem(key, translated)
        if problem:
            skip[problem] += g["count"]
            continue
        safe[key] = g
    observed = _load_capture_counts(capture_path)
    if capture_path is not None:
        matched = sorted(((observed[k], g["first_index"], k, g) for k, g in safe.items() if observed.get(k, 0) > 0),
                         key=lambda x: (-x[0], x[1]))
        selected = matched[:MAX_MAP_ENTRIES]
        selection_mode = "observed_capture_ranked"
        observed_matched_distinct = len(matched)
        observed_matched_events = sum(n for n, _, _, _ in matched)
        selected_events = sum(n for n, _, _, _ in selected)
        observed_distinct = len(observed)
        observed_events = sum(observed.values())
    else:
        selected = [(0, g["first_index"], k, g) for k, g in safe.items()]
        selected.sort(key=lambda x: x[1])
        selected = selected[:MAX_MAP_ENTRIES]
        selection_mode = "project_order"
        observed_matched_distinct = observed_matched_events = selected_events = 0
        observed_distinct = observed_events = 0
    chosen = []
    for count, _, key, g in selected:
        item = {"key": key, "translated": g["translated"], "first_segment_index": g["first_index"],
                "occurrences_in_project": g["count"], "file": g["file"], "locator": g["locator"]}
        if capture_path is not None:
            item["observed_captured_count"] = count
        chosen.append(item)
    map_text = "".join(item["key"] + "=>" + item["translated"] + "\n" for item in chosen)
    stats = {
        "schema": 1, "tool": "experimental/godot_bridge/project_to_map.py",
        "project": {"game_title": project.get("GameTitle", ""), "engine_id": project.get("EngineId", ""),
                    "revision": project.get("Revision"), "source_lang": project.get("SourceLang", ""),
                    "target_lang": project.get("TargetLang", "")},
        "selection_mode": selection_mode,
        "project_segments": len(segments),
        "excluded_segments": marked_excluded, "failed_segments": marked_failed,
        "semantic_valid_segments": semantic_valid,
        "normalization_changed_originals": changed_by_normalization,
        "original_with_square_brackets": orig_with_square_brackets,
        "duplicate_keys_same_translation": duplicate_keys,
        "duplicate_occurrences_same_translation": duplicate_occurrences,
        "conflicting_translation_keys": len(conflicts),
        "conflicting_translation_segments": sum(g["count"] for g in conflicts.values()),
        "eligible_unique_keys": len(safe),
        "map_entries": len(chosen),
        "omitted_due_to_bridge_cap": len(safe) - len(chosen) if capture_path is None else len(matched) - len(selected),
        "skipped_reason_counts": dict(sorted(skip.items())),
        "capture": {"file": str(capture_path) if capture_path is not None else None,
                    "distinct_nonempty_captured_texts": observed_distinct, "captured_event_count": observed_events,
                    "matched_project_distinct_keys": observed_matched_distinct,
                    "matched_project_captured_events_before_cap": observed_matched_events,
                    "selected_keys_observed_events": selected_events,
                    "selected_unique_event_coverage": (selected_events / observed_events if observed_events else 0.0)},
        "selected": chosen,
        "wire_limits": {"max_entries": MAX_MAP_ENTRIES, "max_from_utf8_bytes": MAX_FROM_BYTES, "max_to_utf8_bytes": MAX_TO_BYTES},
    }
    return map_text, stats


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="GTBox project JSON -> experimental Godot native bridge map")
    parser.add_argument("--project", required=True, help="GTBox TranslationProject JSON (read-only)")
    parser.add_argument("--out", required=True, help="output UTF-8 map file (no BOM, LF)")
    parser.add_argument("--capture", help="baseline capture.jsonl; select only observed project keys by frequency")
    parser.add_argument("--report", help="optional stats JSON output")
    args = parser.parse_args(argv)
    try:
        map_text, stats = generate(args.project, args.capture)
        out = Path(args.out)
        out.parent.mkdir(parents=True, exist_ok=True)
        tmp = out.with_name(out.name + ".tmp")
        # Atomic replace: a running map watcher never sees a half-written table.
        tmp.write_bytes(map_text.encode("utf-8"))
        os.replace(tmp, out)
        if args.report:
            rp = Path(args.report)
            rp.parent.mkdir(parents=True, exist_ok=True)
            rp.write_text(json.dumps(stats, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
    except (OSError, ValueError, json.JSONDecodeError) as e:
        print("project_to_map error:", e, file=sys.stderr)
        return 2
    print(json.dumps(stats, ensure_ascii=True))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
