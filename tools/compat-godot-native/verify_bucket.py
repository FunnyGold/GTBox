#!/usr/bin/env python3
"""只读校验 Godot 4.6.0 x64 样本与 POC 内置版本桶的入口字节是否一致。

不执行目标，不修改目标，不复制任何参考软件代码。仅标准库。
用法: python verify_bucket.py <pone.exe>
"""
import hashlib
import struct
import sys

SAMPLE_SHA256 = "5DC964CB67814202519041CBFD833AFCFD1D6DFEB815DC824876D9891F718BB8"
HOOKS = [
    # 名称, RVA, 搬迁长度, 期望入口字节
    ("RichTextLabel::add_text", 0x17C1070, 19,
     "4157415641554154555756534881ecc8000000"),
    ("RichTextLabel::append_text", 0x17D88D0, 19,
     "4157415641554154555756534881ecf8020000"),
    ("RichTextLabel::set_text", 0x17E1ED0, 14,
     "534883ec304989d0488b124889cb"),
    ("Label::set_text", 0x170BE30, 19,
     "41565756534883ec484889cb488d89d8070000"),
]


def rva_to_raw(rva, sections):
    for name, vsize, va, rsize, raw in sections:
        if va <= rva < va + max(vsize, rsize):
            delta = rva - va
            if delta < rsize:
                return raw + delta
    return None


def main():
    if len(sys.argv) != 2:
        print(__doc__)
        return 2
    path = sys.argv[1]
    data = open(path, "rb").read()
    if data[:2] != b"MZ":
        print("不是 PE")
        return 1
    pe_off = struct.unpack_from("<I", data, 0x3C)[0]
    if data[pe_off:pe_off + 4] != b"PE\0\0":
        print("PE 签名缺失")
        return 1
    machine, nsec = struct.unpack_from("<HH", data, pe_off + 4)
    opt_size = struct.unpack_from("<H", data, pe_off + 20)[0]
    opt = pe_off + 24
    magic = struct.unpack_from("<H", data, opt)[0]
    image_size = struct.unpack_from("<I", data, opt + 56)[0]
    sec_off = opt + opt_size
    sections = []
    for i in range(nsec):
        o = sec_off + i * 40
        name = data[o:o + 8].rstrip(b"\0").decode("ascii", "replace")
        vsize, va, rsize, raw = struct.unpack_from("<IIII", data, o + 8)
        sections.append((name, vsize, va, rsize, raw))
    sha = hashlib.sha256(data).hexdigest().upper()
    print(f"file={path}\nbytes={len(data)} sha256={sha}\nmachine=0x{machine:04x} magic=0x{magic:04x} "
          f"size_of_image=0x{image_size:x}")
    ok = (sha == SAMPLE_SHA256 and machine == 0x8664 and magic == 0x20B
          and image_size == 105877504 and len(data) == 104437248)
    print(f"known_godot_4_6_0_x64_bucket={ok}")
    for name, rva, length, expected in HOOKS:
        raw = rva_to_raw(rva, sections)
        actual = data[raw:raw + length].hex() if raw is not None else None
        match = actual == expected
        print(f"{name}: rva=0x{rva:x} raw=0x{raw:x} stolen={length} bytes={actual} "
              f"matches_bucket={match}")
        ok = ok and match
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
