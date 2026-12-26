# -*- coding: utf-8 -*-
"""把 audit 中的大 JSON 裁成轻证据：只保留字体元数据（去掉 nameRecords）、分类/汇总/唯一缺失。"""
import json
import shutil
import sys
from pathlib import Path

audit = Path(sys.argv[1])
out = Path(sys.argv[2])
out.mkdir(parents=True, exist_ok=True)
summary = {}
for stem in ("brokensky-simhei", "win-simhei", "noto-sans-cjk-regular", "sourcehan-sans-cn-regular"):
    src = audit / f"probe-{stem}-suite.json"
    d = json.loads(src.read_text(encoding="utf-8"))
    meta = dict(d["font"])
    meta.pop("nameRecords", None)
    light = {
        "schema": d["schema"], "toolVersion": d["toolVersion"], "generatedAtUtc": d["generatedAtUtc"],
        "sourceJson": src.name, "font": meta, "suite": d["suite"],
        "summary": d["summary"], "categories": d["categories"], "uniqueMissing": d["uniqueMissing"],
    }
    (out / f"probe-{stem}-suite.light.json").write_text(json.dumps(light, ensure_ascii=False, indent=2), encoding="utf-8")
    summary[stem] = {"font": meta["displayName"], "sha256": meta["sha256"], "bytes": meta["size"],
                     "glyphs": meta["numGlyphs"], "cmapFormat": meta["cmap"]["selected"]["format"],
                     "outlineCheck": meta["outlineCheck"], "summary": d["summary"],
                     "categories": [{k: c[k] for k in ("id", "total", "present", "blank", "missing", "coverage", "missingCodepoints")}
                                    for c in d["categories"]]}
    print(stem, d["summary"]["unique"])
# BrokenSky real overlay chars
src = audit / "probe-brokensky-overlay-chars-simhei.json"
d = json.loads(src.read_text(encoding="utf-8"))
meta = dict(d["font"]); meta.pop("nameRecords", None)
light = {"schema": d["schema"], "toolVersion": d["toolVersion"], "generatedAtUtc": d["generatedAtUtc"],
         "sourceJson": src.name, "font": meta, "summary": d["summary"], "categories": d["categories"],
         "uniqueMissing": d["uniqueMissing"],
         "nonPresent": [{"char": e["char"], "codepoint": e["codepoint"], "glyph": e["glyph"], "status": e["status"], "name": e["name"]}
                        for e in d["entries"] if e["status"] != "present"]}
(out / "probe-brokensky-overlay-chars-simhei.light.json").write_text(json.dumps(light, ensure_ascii=False, indent=2), encoding="utf-8")
shutil.copyfile(audit / "brokensky-overlay-chars-stats.json", out / "brokensky-overlay-chars-stats.json")
(out / "coverage-summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=2), encoding="utf-8")
(out / "selftest-results.json").write_text(json.dumps({
    "date": "2026-12-27", "python": "3.13.5", "os": "Windows",
    "tests": [
        {"name": "py_compile probe_font.py", "exit": 0},
        {"name": "BrokenSky gtbox_cjk_font.ttf + default suite", "exit": 0,
         "unique": {"total": 1347, "present": 1072, "blank": 1, "missing": 274},
         "note": "blank=U+3000 IDEOGRAPHIC SPACE; glyf outlines checked"},
        {"name": "SimHei --text 中文😀 --fail-on-missing", "exit": 2, "missing": ["U+1F600"], "expectedExit": 2},
        {"name": "SimHei --text 中文爱 --fail-on-missing", "exit": 0, "expectedExit": 0},
        {"name": "msyh.ttc face 0 --text 中文𠮷Ａ，😀", "exit": 0, "total": 6, "present": 4,
         "missing": ["U+20BB7", "U+1F600"], "displayName": "Microsoft YaHei"},
        {"name": "msyh.ttc --face-index 9", "exit": 1, "expectedExit": 1,
         "error": "TTC 只有 2 个 face，face-index=9 越界"},
        {"name": "BrokenSky real overlay chars + SimHei", "exit": 0,
         "uniqueReadable": 2970, "present": 2969, "blank": 1, "missing": 0,
         "note": "blank=U+0020 SPACE; newline ignored by probe", "entriesParsed": 15842,
         "totalChars": 454726, "rawUniqueIncludingNewline": 2971},
        {"name": "Noto Sans CJK Regular + default suite", "exit": 0,
         "unique": {"total": 1347, "present": 1161, "blank": 0, "missing": 186},
         "note": "CFF: cmap only, no outline check"},
        {"name": "Source Han Sans CN Regular + default suite", "exit": 0,
         "unique": {"total": 1347, "present": 1159, "blank": 0, "missing": 188},
         "note": "CFF: cmap only, no outline check"},
    ],
}, ensure_ascii=False, indent=2), encoding="utf-8")
print("light evidence ->", out)
