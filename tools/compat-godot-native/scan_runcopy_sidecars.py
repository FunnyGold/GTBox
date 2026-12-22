#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""只读统计 Godot 样本目录的旁置结构（供 run-copy 复制策略定值与报告复核）。
不写源目录、不跟随 reparse point。用法: python scan_runcopy_sidecars.py <dir> [<dir> ...]
"""
import json
import os
import sys


def is_reparse(entry):
    try:
        st = entry.stat(follow_symlinks=False)
        return bool(getattr(st, "st_file_attributes", 0) & 0x400) or entry.is_symlink()
    except OSError:
        return False


def scan_dir(path, depth=0, max_depth=2):
    files = 0
    nbytes = 0
    reparse = 0
    children = []
    try:
        entries = list(os.scandir(path))
    except OSError as e:
        return {"error": str(e)}
    for ent in entries:
        if is_reparse(ent):
            reparse += 1
            continue
        if ent.is_dir(follow_symlinks=False):
            sub = scan_dir(ent.path, depth + 1, max_depth) if depth < max_depth else {"files": None, "bytes": None}
            children.append({"name": ent.name, "type": "dir", **{k: sub.get(k) for k in ("files", "bytes", "reparse", "children") if k in sub}})
            if sub.get("files") is not None:
                files += sub["files"]
                nbytes += sub["bytes"]
                reparse += sub.get("reparse", 0)
        elif ent.is_file(follow_symlinks=False):
            try:
                sz = ent.stat(follow_symlinks=False).st_size
            except OSError:
                sz = 0
            files += 1
            nbytes += sz
            children.append({"name": ent.name, "type": "file", "bytes": sz})
    return {"files": files, "bytes": nbytes, "reparse": reparse, "children": children}


def main():
    for root in sys.argv[1:]:
        r = scan_dir(root, 0, 2)
        print("=====", root)
        print(json.dumps({"files": r.get("files"), "bytes": r.get("bytes"), "reparse": r.get("reparse")}, ensure_ascii=False))
        for c in sorted(r.get("children", []), key=lambda x: -(x.get("bytes") or 0)):
            if c["type"] == "file":
                print("  FILE %-46s %14d B" % (c["name"], c["bytes"]))
            else:
                print("  DIR  %-46s %14s B  files=%s reparse=%s" % (c["name"], c.get("bytes"), c.get("files"), c.get("reparse")))
                for g in sorted(c.get("children", []), key=lambda x: -(x.get("bytes") or 0))[:8]:
                    print("       %s %-42s %14s B%s" % ("DIR " if g["type"] == "dir" else "FILE", g["name"], g.get("bytes"), (" files=%s" % g.get("files")) if g["type"] == "dir" else ""))


if __name__ == "__main__":
    main()
