#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""按扩展名 + Kind 统计项目条目，区分“已提取”和“真正可安全写回的译文”。

安全可写 = (i18n/* 或 pck| 下扩展名属于 .json/.csv/.txt/.tsv/.po/.pot) 且 Kind != other 且 Original 非空。
.tscn/.tres/.gdc/.scn/.res 即使被提取也不算安全文本（前两者是文字资源但不在 SafeTextExt）。
"""
import collections
import glob
import json
import os
import sys

SAFE_EXT = {".json", ".csv", ".txt", ".tsv", ".po", ".pot"}
root = sys.argv[1]
out = {}
for k in sorted(os.listdir(os.path.join(root, "data"))):
    pdir = os.path.join(root, "data", k, "projects")
    if not os.path.isdir(pdir):
        continue
    ps = glob.glob(os.path.join(pdir, "*.project.json"))
    if not ps:
        continue
    j = json.load(open(ps[0], encoding="utf-8"))
    c = collections.Counter()
    safe_writable = 0
    tscn_tres = 0
    binary = 0
    other_text = 0
    for s in j["Segments"]:
        f = s.get("File", "")
        low = f.lower()
        is_i18n = low.startswith("i18n/")
        ext = "i18n" if is_i18n else os.path.splitext(low)[1]
        kind = s.get("Kind")
        c[f"{ext}|{kind}"] += 1
        if ext in (".gdc", ".scn", ".res"):
            binary += 1
        elif ext in (".tscn", ".tres", ".tx"):
            tscn_tres += 1
        elif (is_i18n or ext in SAFE_EXT):
            if kind != "other" and s.get("Original"):
                safe_writable += 1
            else:
                other_text += 1
    out[k] = {"byExtKind": dict(c), "safeWritableMessages": safe_writable,
              "binarySegments(gdc/scn/res)": binary,
              "textResourceNotSafe(tscn/tres/tx)": tscn_tres,
              "safeExtButOtherOrEmpty": other_text}
print(json.dumps(out, ensure_ascii=False, indent=2))
