#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""递归解开 .gdc（GDSC+zstd），在脚本文本中查找关键词及上下文，用于定位 i18n 加载/首屏字面量。

用法: python scan_gdc_strings.py <root> <out_dir> [pattern ...]
会把每个脚本解压为 out_dir 下同名 .plain，并打印命中。
"""
import os
import re
import sys

import zstandard


def unwrap(raw):
    if raw[:4] != b"GDSC":
        return raw
    idx = raw.find(b"\x28\xb5\x2f\xfd", 0, 64)
    if idx < 0:
        return raw
    try:
        return zstandard.ZstdDecompressor().decompress(raw[idx:], max_output_size=64 * 1024 * 1024)
    except Exception:
        return raw


def main():
    root, outdir = sys.argv[1], sys.argv[2]
    pats = sys.argv[3:] or ["18 or older", "adult story"]
    os.makedirs(outdir, exist_ok=True)
    hits = 0
    for dp, _, fs in os.walk(root):
        for fn in sorted(fs):
            if not fn.lower().endswith(".gdc"):
                continue
            src = os.path.join(dp, fn)
            rel = os.path.relpath(src, root)
            plain = unwrap(open(src, "rb").read())
            dst = os.path.join(outdir, rel + ".plain")
            os.makedirs(os.path.dirname(dst), exist_ok=True)
            open(dst, "wb").write(plain)
            for pat in pats:
                for m in re.finditer(re.escape(pat.encode("utf-8")), plain, re.I):
                    s = max(0, m.start() - 80)
                    e = min(len(plain), m.end() + 120)
                    ctx = plain[s:e].decode("utf-8", "replace").replace("\r", " ").replace("\n", " | ")
                    print("%s :: %s :: %s" % (rel, pat, ctx))
                    hits += 1
    print("TOTAL_HITS", hits)


if __name__ == "__main__":
    main()
