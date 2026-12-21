#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""只读字节级字符串探针：在 Unity 样本目录里按 UTF-8 / UTF-16LE 搜索关键词，输出文件/偏移/上下文可打印字节，
并可枚举 UTF-16LE 连续可打印串（用于定位 C# #US 堆/DLL 字面量）。不修改任何被扫文件。"""
import argparse
import os
import re


def printable(b):
    return "".join(chr(c) if 32 <= c < 127 else "." for c in b)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--root", required=True)
    ap.add_argument("--terms", nargs="+", default=[])
    ap.add_argument("--utf16-list", action="store_true", help="额外列出命中的 UTF-16LE 连续串")
    ap.add_argument("--max-hits", type=int, default=40)
    ap.add_argument("--context", type=int, default=80)
    ap.add_argument("--limit-mb", type=int, default=96, help="单文件超过此大小跳过")
    args = ap.parse_args()
    root = os.path.abspath(args.root)
    files = []
    if os.path.isfile(root):
        files = [root]
    else:
        for dp, dn, fn in os.walk(root):
            dn[:] = [d for d in dn if d not in ("BepInEx",)]
            for f in fn:
                files.append(os.path.join(dp, f))
    terms = args.terms
    for path in sorted(files):
        try:
            sz = os.path.getsize(path)
        except OSError:
            continue
        if sz > args.limit_mb * 1024 * 1024:
            print("SKIP_LARGE %s %d" % (path, sz))
            continue
        with open(path, "rb") as f:
            data = f.read()
        rel = os.path.relpath(path, root) if os.path.isdir(root) else os.path.basename(path)
        for term in terms:
            for enc, pat in (("utf8", term.encode("utf-8")), ("utf16le", term.encode("utf-16le"))):
                start = 0
                hits = 0
                while hits < args.max_hits:
                    i = data.find(pat, start)
                    if i < 0:
                        break
                    hits += 1
                    lo = max(0, i - args.context)
                    hi = min(len(data), i + len(pat) + args.context)
                    ctx = data[lo:hi]
                    pre_len = i - lo
                    # 上下文：UTF-8 可打印 + UTF-16LE 可打印两种视图
                    print("HIT term=%r enc=%s file=%s off=0x%X pre=%d" % (term, enc, rel, i, pre_len))
                    print("  RAWPRINT " + printable(ctx)[:400])
                    if enc == "utf16le":
                        s = ctx[: len(ctx) // 2 * 2].decode("utf-16le", "replace")
                        print("  UTF16 " + "".join(ch if ord(ch) >= 32 else "." for ch in s)[:260])
                    start = i + max(1, len(pat))
        if args.utf16_list:
            for m in re.finditer(rb"(?:[\x20-\x7e]\x00){8,}", data):
                s = m.group(0).decode("utf-16le", "replace")
                if any(t.lower() in s.lower() for t in terms):
                    print("UTF16RUN file=%s off=0x%X len=%d %r" % (rel, m.start(), len(s), s[:240]))


if __name__ == "__main__":
    main()
