#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""统计隔离 triage 项目中的安全文本 / 二进制条目（不修改任何文件）。

用法: python summarize_projects.py <triage_root>
输出: stdout 表格 + <triage_root>/logs/project-summary.json
"""
import json
import os
import sys
from collections import Counter, defaultdict

SAFE_EXT = {".json", ".csv", ".txt", ".tsv", ".po", ".pot"}


def ext_key(f):
    low = f.lower()
    if low.startswith("i18n/"):
        return "i18n"
    if low.startswith("pck|"):
        return os.path.splitext(low)[1] or "(noext)"
    return "(other)"


def main():
    root = sys.argv[1]
    out = {}
    for slug in sorted(os.listdir(os.path.join(root, "data"))):
        pdir = os.path.join(root, "data", slug, "projects")
        if not os.path.isdir(pdir):
            continue
        pfiles = [x for x in os.listdir(pdir) if x.endswith(".project.json")]
        if not pfiles:
            continue
        p = os.path.join(pdir, pfiles[0])
        with open(p, "r", encoding="utf-8") as f:
            proj = json.load(f)
        segs = proj.get("Segments") or proj.get("segments") or []
        by_ext = Counter()
        safe_segs = Counter()
        unsafe_segs = Counter()
        other_segs = Counter()
        files = defaultdict(set)
        for s in segs:
            f = s.get("File") or ""
            k = ext_key(f)
            by_ext[k] += 1
            files[k].add(f)
            if k == "i18n" or (k in SAFE_EXT):
                safe_segs[k] += 1
            elif k in (".gdc", ".scn", ".res"):
                unsafe_segs[k] += 1
            else:
                other_segs[k] += 1
        out[slug] = {
            "project": p,
            "gameId": proj.get("GameId"),
            "gameTitle": proj.get("GameTitle"),
            "targetLang": proj.get("TargetLang"),
            "totalSegments": len(segs),
            "segmentsByExt": dict(by_ext),
            "filesByExt": {k: len(v) for k, v in files.items()},
            "safeSegments": sum(safe_segs.values()),
            "safeByExt": dict(safe_segs),
            "binarySegments(.gdc/.scn/.res)": sum(unsafe_segs.values()),
            "binaryByExt": dict(unsafe_segs),
            "otherUnsafeSegments(.tscn/.tres/other)": sum(other_segs.values()),
            "otherByExt": dict(other_segs),
        }
    os.makedirs(os.path.join(root, "logs"), exist_ok=True)
    with open(os.path.join(root, "logs", "project-summary.json"), "w", encoding="utf-8") as f:
        json.dump(out, f, ensure_ascii=False, indent=2)
    for slug, r in out.items():
        print(f"=== {slug} total={r['totalSegments']} safe={r['safeSegments']} "
              f"binary(.gdc/.scn/.res)={r['binarySegments(.gdc/.scn/.res)']} "
              f"otherUnsafe(.tscn/.tres/other)={r['otherUnsafeSegments(.tscn/.tres/other)']}")
        print("   byExt:", r["segmentsByExt"], "files:", r["filesByExt"])


if __name__ == "__main__":
    main()
