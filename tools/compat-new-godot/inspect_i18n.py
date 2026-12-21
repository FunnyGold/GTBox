#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""只读核对 Godot 4 PCK v2（Going Flat）运行副本中的 i18n/en.json 实际内容。"""
import json
import re
import struct
import sys

exe = sys.argv[1]
with open(exe, "rb") as f:
    b = f.read()
assert b[-4:] == b"GDPC"
pck_size = struct.unpack_from("<Q", b, len(b) - 12)[0]
pck_off = len(b) - 12 - pck_size
h = b[pck_off:pck_off + 100]
magic, fmt, vmaj, vmin, vpatch, flags = struct.unpack_from("<IIIIII", h, 0)
file_base = struct.unpack_from("<Q", h, 24)[0]
count = struct.unpack_from("<I", h, 92)[0]
print("pckOff", pck_off, "pckSize", pck_size, "fmt", fmt, "ver", f"{vmaj}.{vmin}.{vpatch}",
      "flags", flags, "file_base", file_base, "count", count, "tail", b[-12:].hex())
# 在目录区域搜索 i18n/en.json
region = b[pck_off:pck_off + 2_500_000]
hits = [m.start() for m in re.finditer(rb"i18n/en\.json", region)]
print("i18n/en.json dir hits:", hits[:5])
names = sorted(set(m.group(0).decode("ascii", "replace") for m in re.finditer(rb"i18n/[A-Za-z0-9_./-]+", region)))
print("all i18n names in first 2.5MB:", names[:40])
names2 = sorted(set(m.group(0).decode("ascii", "replace") for m in re.finditer(rb"[A-Za-z0-9_./-]*(?:translation|\.remap)[A-Za-z0-9_./-]*", region[:200000])))
print("translation/remap names near header:", names2[:20])
for hp in hits[:3]:
    plen = struct.unpack_from("<I", region, hp - 4)[0]
    if plen != len(b"i18n/en.json"):
        continue
    p = hp + plen
    p = (p + 3) & ~3  # padded
    off, size = struct.unpack_from("<QQ", region, p)
    md5 = region[p + 16:p + 32]
    fl = struct.unpack_from("<I", region, p + 32)[0]
    print("entry off", off, "size", size, "flags", fl, "md5", md5.hex())
    # 相对偏移：以 pck 起点为基准（relFileBase）
    data_off = pck_off + off if not (flags & 1) or True else off
    # 实际尝试：offset 可能相对 file_base 或相对 pck 起点
    for label, base in (("pck", pck_off), ("abs", 0), ("pck+filebase", pck_off + file_base)):
        pos = base + off
        if 0 <= pos < len(b):
            head = b[pos:pos + 60]
            print(" ", label, pos, head[:60])
            if head[:1] in (b"{", b"\x28", b"\x00", b"\x78"):
                data = b[pos:pos + size]
                try:
                    # 可能 zstd 压缩头 0x28b52ffd
                    if data[:4] == b"\x28\xb5\x2f\xfd":
                        import zstandard  # type: ignore
                        data = zstandard.ZstdDecompressor().decompress(data, max_output_size=100_000_000)
                        print("  zstd decompressed ->", len(data))
                    txt = data.decode("utf-8", "replace")
                    print("  text head:", txt[:160])
                    print("  marker count in entry:", txt.count("汉化测试文本"))
                    try:
                        j = json.loads(txt)
                        print("  json keys:", len(j))
                        for k in list(j)[:3]:
                            print("   ", k, "=>", str(j[k])[:100])
                        for k, v in j.items():
                            if "Going Flat is an adult" in str(v) or str(k) == "148ff617e8fc":
                                print("  KEY148ff =>", str(v)[:160])
                    except Exception as e:
                        print("  json parse error", e)
                    break
                except Exception as e:
                    print("  decode error", e)
