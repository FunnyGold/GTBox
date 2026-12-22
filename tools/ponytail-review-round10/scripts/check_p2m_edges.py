import json, sys, tempfile
from pathlib import Path
sys.path.insert(0, r"E:\Downloads\DeepSeek\GTBox\experimental\godot_bridge")
import project_to_map as p2m

def seg(orig, tr, **extra):
    return {"Id": "s", "File": "pck|test", "Locator": "0", "Original": orig, "Translated": tr, "Kind": "message", **extra}

with tempfile.TemporaryDirectory() as d:
    root = Path(d)
    p = root / "x.project.json"
    p.write_text(json.dumps({"Segments": [
        seg("Visible", "可见"),
        seg("SkipMe", "不应写入", Excluded=True),
        seg("FailedOne", "旧译文", Failed=True),
        seg("Disabled", "禁用译文", Excluded=True),
    ]}, ensure_ascii=False), encoding="utf-8")
    text, stats = p2m.generate(p)
    print("map_text:", repr(text))
    print("excluded_segments:", stats["excluded_segments"], "failed_segments:", stats["failed_segments"], "semantic_valid:", stats["semantic_valid_segments"], "eligible:", stats["eligible_unique_keys"])
    print("LEAK_EXCLUDED:", "SkipMe=>" in text, "LEAK_FAILED:", "FailedOne=>" in text, "LEAK_DISABLED:", "Disabled=>" in text)
    # conflict caused solely by excluded entry
    p.write_text(json.dumps({"Segments": [seg("Key", "正常译文"), seg("Key", "已排除的旧译文", Excluded=True)]}, ensure_ascii=False), encoding="utf-8")
    text2, stats2 = p2m.generate(p)
    print("excluded-vs-visible conflict map_text:", repr(text2), "conflicts:", stats2["conflicting_translation_keys"])
    # non-object segments in array, invalid types
    p3 = root / "y.project.json"
    p3.write_text(json.dumps({"Segments": [None, 3, {"Original": "A", "Translated": "B", "Excluded": "true"}]}, ensure_ascii=False), encoding="utf-8")
    text3, stats3 = p2m.generate(p3)
    print("weird types map:", repr(text3), "skipped:", stats3["skipped_reason_counts"])

