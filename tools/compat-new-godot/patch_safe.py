#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""为隔离 triage 项目填入确定性中文测试译文（仅安全文本条目 + i18n 表）。

不连接任何 Provider，不写原始游戏；只改传入的 *.project.json。
用法: python patch_safe.py <project.json> [marker]
"""
import json
import os
import sys

SAFE_EXT = {".json", ".csv", ".txt", ".tsv", ".po", ".pot"}


def main():
    proj_path = sys.argv[1]
    marker = sys.argv[2] if len(sys.argv) > 2 else "【中】汉化测试文本："
    with open(proj_path, "r", encoding="utf-8") as f:
        proj = json.load(f)
    segs = proj.get("Segments") or proj.get("segments") or []
    safe = 0
    unsafe = 0
    for s in segs:
        f = s.get("File") or s.get("file") or ""
        orig = s.get("Original") or s.get("original") or ""
        low = f.lower()
        is_i18n = low.startswith("i18n/")
        is_safe_pck = low.startswith("pck|") and os.path.splitext(low)[1] in SAFE_EXT
        if is_i18n or is_safe_pck:
            if s.get("Kind") == "other":
                s["Excluded"] = True
            else:
                s["Translated"] = marker + (orig[:40] if orig else "")
                s["Excluded"] = False
                safe += 1
        else:
            # 清掉可能存在的旧译文（保证只验证安全文本写回）
            if s.get("Translated"):
                s["Translated"] = ""
            s["Excluded"] = True
            unsafe += 1
    with open(proj_path, "w", encoding="utf-8") as f:
        json.dump(proj, f, ensure_ascii=False, separators=(",", ":"))
    print("patched safe segments:", safe, "untouched(non-safe):", unsafe, "mode=safe-text+i18n")


if __name__ == "__main__":
    main()
