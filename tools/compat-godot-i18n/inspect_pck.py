#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""只读检查 Godot PCK（v1/v2/v3/v4，含内嵌 exe 末尾），用于 i18n 根因定位。

用法:
  python inspect_pck.py <exe|pck> --summary
  python inspect_pck.py <exe|pck> --list <out.txt>
  python inspect_pck.py <exe|pck> --extract <regex> <outdir>
  python inspect_pck.py <exe|pck> --read-entry <name> <outfile>

绝不写源文件；所有输出由调用方指定到隔离目录。
"""
import os
import re
import struct
import sys


def read_pack(path):
    size = os.path.getsize(path)
    base = 0
    ps = 0
    with open(path, "rb") as f:
        head = f.read(4)
        if head != b"GDPC":
            # 内嵌：尾部 [u64 pck_size][u32 GDPC]
            if size >= 12:
                f.seek(-12, os.SEEK_END)
                tail = f.read(12)
                ps, mg = struct.unpack("<QI", tail)
                if mg == 0x43504447 and ps and size >= ps + 12:
                    cand = size - 12 - ps
                    f.seek(cand)
                    if f.read(4) == b"GDPC":
                        base = cand
                    else:
                        raise ValueError("不是 GDPC：独立 .pck 应以 GDPC 开头；exe 尾部未找到有效内嵌 PCK")
                else:
                    raise ValueError("不是 GDPC：独立 .pck 应以 GDPC 开头；exe 尾部未找到有效内嵌 PCK")
        f.seek(base)
        hdr = f.read(104)
        magic, fmt, vmaj, vmin, vpatch = struct.unpack_from("<IIIII", hdr, 0)
        flags = 0
        file_base = 0
        dir_off = None
        if fmt >= 2:
            flags, file_base = struct.unpack_from("<IQ", hdr, 20)
        if fmt >= 3:
            dir_off = struct.unpack_from("<Q", hdr, 28)[0]
            f.seek(base + dir_off)
        else:
            f.seek(base + (20 + (12 if fmt >= 2 else 0) + 64))
        count = struct.unpack("<I", f.read(4))[0]
        if count > 2_000_000:
            raise ValueError("条目数异常 %d" % count)
        entries = []
        for _ in range(count):
            plen = struct.unpack("<I", f.read(4))[0]
            p = f.read(plen).rstrip(b"\0").decode("utf-8", "replace")
            pad = (4 - plen % 4) % 4
            if pad:
                f.read(pad)
            off, sz = struct.unpack("<QQ", f.read(16))
            md5 = f.read(16)
            fl = struct.unpack("<I", f.read(4))[0] if fmt >= 2 else 0
            entries.append({"path": p, "offset": off, "size": sz, "md5": md5.hex(), "flags": fl})
        pck_size = ps if base else size
    return {"path": path, "base": base, "pck_size": pck_size, "fmt": fmt,
            "version": "%d.%d.%d" % (vmaj, vmin, vpatch), "flags": flags,
            "file_base": file_base, "dir_off": dir_off, "entries": entries}


def read_entry(pack, e):
    with open(pack["path"], "rb") as f:
        abs_off = pack["base"] + ((pack["file_base"] + e["offset"]) if (pack["flags"] & 2) else e["offset"])
        f.seek(abs_off)
        return f.read(e["size"])


def main():
    args = sys.argv[1:]
    if len(args) < 2:
        print(__doc__)
        return 2
    path = args[0]
    mode = args[1]
    pack = read_pack(path)
    es = pack["entries"]
    if mode == "--summary":
        print("pack=%s base=%d pck_size=%d fmt=%d godot=%s flags=0x%x file_base=%d dir_off=%s entries=%d" % (
            path, pack["base"], pack["pck_size"], pack["fmt"], pack["version"], pack["flags"],
            pack["file_base"], pack["dir_off"], len(es)))
        from collections import Counter
        c = Counter()
        for e in es:
            p = e["path"].replace("\\", "/").lstrip("/")
            if p.startswith("res://"):
                p = p[6:]
            e["_n"] = p
            low = p.lower()
            ext = os.path.splitext(p)[1].lower()
            if low.startswith("i18n/"):
                c["i18n/*"] += 1
            elif "/i18n/" in low:
                c["*/i18n/*"] += 1
            if ext in (".translation", ".remap"):
                c[ext] += 1
            if "translation" in low:
                c["name~translation"] += 1
            if ".translation." in low or ".translation-" in low or low.endswith(".translation"):
                c["translation-ish"] += 1
            if ext in (".po", ".pot", ".csv"):
                c["po-pot-csv"] += 1
            if ext == ".gdc":
                c["gdc"] += 1
            if os.path.basename(low).startswith("project.") or low == "project.godot":
                c["project.*"] += 1
        print("counts:", dict(c))
        print("--- i18n / translation / locale / project / likely scripts:")
        for e in es:
            p = e["_n"]
            low = p.lower()
            if (low.startswith("i18n/") or "/i18n/" in low or "translation" in low or ".po" in low
                    or ".pot" in low or os.path.basename(low).startswith("project.")
                    or low.endswith(".gdc") and not low.startswith(".godot/")
                    or any(k in low for k in ("locale", "language", "langs/", "localization"))):
                if not (low.startswith(".godot/imported/") and not ("translation" in low or ".po" in low)):
                    print("  %10d  %s" % (e["size"], p))
        print("--- extension histogram:")
        extc = Counter()
        for e in es:
            ext = os.path.splitext(e["_n"])[1].lower() or "(none)"
            extc[ext] += 1
        for k, v in extc.most_common(40):
            print("  %6d %s" % (v, k))
    elif mode == "--list":
        out = args[2]
        with open(out, "w", encoding="utf-8") as f:
            f.write("# pack=%s base=%d fmt=%d godot=%s flags=0x%x entries=%d\n" % (
                path, pack["base"], pack["fmt"], pack["version"], pack["flags"], len(es)))
            for e in es:
                f.write("%10d  %s  %s\n" % (e["size"], e["md5"], e["path"]))
        print("wrote", out, len(es))
    elif mode == "--extract":
        pat = re.compile(args[2])
        outdir = args[3]
        os.makedirs(outdir, exist_ok=True)
        n = 0
        for e in es:
            p = e["path"].replace("\\", "/").lstrip("/")
            if p.startswith("res://"):
                p = p[6:]
            if not pat.search(p) or ".." in p.split("/"):
                continue
            target = os.path.join(outdir, p.replace("/", os.sep))
            os.makedirs(os.path.dirname(target), exist_ok=True)
            data = read_entry(pack, e)
            with open(target, "wb") as f:
                f.write(data)
            print("extracted %10d %s" % (len(data), p))
            n += 1
        print("total extracted:", n)
    elif mode == "--read-entry":
        name = args[2]
        out = args[3]
        for e in es:
            p = e["path"].replace("\\", "/").lstrip("/")
            if p.startswith("res://"):
                p = p[6:]
            if p == name:
                data = read_entry(pack, e)
                with open(out, "wb") as f:
                    f.write(data)
                print("read", name, len(data), "->", out)
                return 0
        print("entry not found:", name)
        return 1
    else:
        print(__doc__)
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main())
