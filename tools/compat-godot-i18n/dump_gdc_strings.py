#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""只读解开 Godot 4.4+ 的 zstd 压缩 .gdc（GDSC 头 + zstd 帧），输出可读字符串。

用法: python dump_gdc_strings.py <loc.gdc> <out.plain> [minlen]
不执行脚本、不改源文件。
"""
import re
import sys

try:
    import zstandard
except Exception as e:  # pragma: no cover
    print("需要 zstandard：", e)
    sys.exit(2)


def unwrap(raw):
    if raw[:4] != b"GDSC":
        return raw, "not-gdsc"
    idx = raw.find(b"\x28\xb5\x2f\xfd", 0, 64)
    if idx < 0:
        return raw, "gdsc-plain(no-zstd-frame)"
    d = zstandard.ZstdDecompressor()
    return d.decompress(raw[idx:], max_output_size=64 * 1024 * 1024), "zstd-frame@%d" % idx


def main():
    src, out = sys.argv[1], sys.argv[2]
    minlen = int(sys.argv[3]) if len(sys.argv) > 3 else 3
    raw = open(src, "rb").read()
    plain, how = unwrap(raw)
    open(out, "wb").write(plain)
    print("src=%s raw=%d plain=%d how=%s" % (src, len(raw), len(plain), how))
    for m in re.finditer(rb"[\x20-\x7e]{%d,}" % minlen, plain):
        print(m.group().decode("ascii", "replace"))
    # 顺带找 UTF-8 中文串
    try:
        txt = plain.decode("utf-8", "ignore")
        for m in re.finditer(r"[\u4e00-\u9fff]{2,}", txt):
            print("[zh]", m.group())
    except Exception:
        pass


if __name__ == "__main__":
    main()
