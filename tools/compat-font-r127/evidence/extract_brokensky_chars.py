# -*- coding: utf-8 -*-
"""只读扫描 BrokenSky 实际生成的 gtbox_translations.rpy：提取译文中的 Unicode 码点。
不修改游戏、不写出完整译文；只在 audit 目录写出唯一码点清单与统计 JSON。
"""
import ast
import collections
import io
import json
import re
import sys
import unicodedata
from pathlib import Path

overlay = Path(sys.argv[1])
outdir = Path(sys.argv[2])
text = overlay.read_text(encoding="utf-8-sig")
values = []
# say/runtime 字典：    "原文": "译文",   （值总是带双引号的 Python 字符串）
for m in re.finditer(r'^\s{8}"(?:\\.|[^"\\])*"\s*:\s*("(?:\\.|[^"\\])*"),\s*$', text, re.M):
    try:
        values.append(("dict", ast.literal_eval(m.group(1))))
    except Exception:
        pass
# translate strings：old/new 块
for m in re.finditer(r'^\s+new\s+("(?:\\.|[^"\\])*")\s*$', text, re.M):
    try:
        values.append(("new", ast.literal_eval(m.group(1))))
    except Exception:
        pass
chars = collections.Counter()
for _, s in values:
    chars.update(s)
uniq = sorted(chars, key=ord)
(outdir / "brokensky-overlay-chars.txt").write_text("".join(uniq), encoding="utf-8")
nonbmp = [c for c in uniq if ord(c) > 0xFFFF]
stats = {
    "overlay": str(overlay), "overlay_size": overlay.stat().st_size,
    "entries_parsed": len(values),
    "dict_values": sum(1 for k, _ in values if k == "dict"),
    "string_new_values": sum(1 for k, _ in values if k == "new"),
    "total_chars": sum(chars.values()),
    "unique_chars": len(uniq),
    "non_bmp_unique": len(nonbmp),
    "non_bmp_chars": [{"char": c, "cp": "U+%04X" % ord(c), "count": chars[c],
                       "name": unicodedata.name(c, "")} for c in nonbmp],
    "whitespace_or_control": sum(1 for c in uniq if not c.isprintable()),
    "top_non_bmp_ascii": [{"char": c, "cp": "U+%04X" % ord(c), "count": chars[c], "name": unicodedata.name(c, "")}
                          for c in uniq if ord(c) < 0x3000][:40],
}
(outdir / "brokensky-overlay-chars-stats.json").write_text(json.dumps(stats, ensure_ascii=False, indent=2), encoding="utf-8")
print(json.dumps({k: v for k, v in stats.items() if k not in ("top_non_bmp_ascii",)}, ensure_ascii=False, indent=2))
