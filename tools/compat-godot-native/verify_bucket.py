#!/usr/bin/env python3
"""只读校验 Godot 4.6.0 / 4.7.2 x64 样本与 POC 内置版本桶的入口字节是否一致。

不执行目标，不修改目标，不复制任何参考软件代码。仅标准库。
用法: python verify_bucket.py <pone.exe|Mobhent.exe>
"""
import hashlib
import struct
import sys

BUCKETS = [
    {
        "id": "godot_4_6_0_x64", "sample": "pone.exe", "sha256": "5DC964CB67814202519041CBFD833AFCFD1D6DFEB815DC824876D9891F718BB8",
        "file_size": 104437248, "image_size": 105877504,
        "hooks": [
            # 名称, RVA, 搬迁长度, 期望入口字节
            ("RichTextLabel::add_text", 0x17C1070, 19, "4157415641554154555756534881ecc8000000"),
            ("RichTextLabel::append_text", 0x17D88D0, 19, "4157415641554154555756534881ecf8020000"),
            ("RichTextLabel::set_text", 0x17E1ED0, 14, "534883ec304989d0488b124889cb"),
            ("Label::set_text", 0x170BE30, 19, "41565756534883ec484889cb488d89d8070000"),
        ],
    },
    {
        "id": "godot_4_7_2_mobhent_x64", "sample": "Mobhent.exe (Godot 4.7.2.stable.official)", "sha256": "6908C8C776D92CED51075ACAE33E6D1DB57FF1FD1C7E850F47EC4BAA46E58CE5",
        "file_size": 477538104, "image_size": 110854144,
        "hooks": [
            # 绑定锚点: Label::_bind_methods RVA0x188c0a0; lea function ptr at0x188c457; lea "set_text" RVA0x5358042 at0x188c4aa。
            # Round310：RichTextLabel 绑定 LEA 0x141940ba9/0x141940bd3/0x141943f7a → 0x1969900/0x1974550/0x196a550，均 .pdata 函数起点。
            # 4.7.2 add/append stolen19，set_text 4.7 ABI 变化 stolen16（0x38 栈帧）。
            ("RichTextLabel::add_text", 0x1969900, 19, "4157415641554154555756534881ecd8000000"),
            ("RichTextLabel::append_text", 0x196A550, 19, "4157415641554154555756534881ecf8020000"),
            ("RichTextLabel::set_text", 0x1974550, 16, "4883ec384989d1488b124989c84885d2"),
            ("Label::set_text", 0x18911D0, 14, "415741565756534883ec404889cb"),
        ],
    },
    {
        "id": "godot_4_4_1_goingflat_x64", "sample": "GoingFlat.exe (Godot 4.4.1.stable.official)", "sha256": "6E1B3B97655176F1E3FF6852F82CE4ED868DE1A7E1715813DBE575DEA190A23A",
        "file_size": 682295936, "image_size": 98934784,
        "hooks": [
            # 绑定锚点: Label::_bind_methods RVA0x1622b40; lea member ptr at0x1622d57 ->0x1621f90, "set_text" at0x1622da3。
            # RichTextLabel::_bind_methods RVA0x16b94c0; helper(rax=target,rcx=name) at0x16b986f add_text /0x16b98a1 set_text /0x16bbab9 append_text。
            ("RichTextLabel::add_text", 0x16B6A60, 19, "4157415641554154555756534881ec88000000"),
            ("RichTextLabel::append_text", 0x16C53D0, 19, "4157415641554154555756534881ecf8020000"),
            ("RichTextLabel::set_text", 0x16CD600, 19, "5756534883ec204889d6488b124889cb4885d2"),
            ("Label::set_text", 0x1621F90, 17, "4154555756534883ec40488db968090000"),
        ],
    },
    {
        "id": "godot_4_7_0_justan_x64", "sample": "JustanNPC_0.2.exe (Godot 4.7.stable.official)", "sha256": "5AD34BCFC729B27FCC24302E759C040C1823D347925D154379B0C63E8670D723",
        "file_size": 109387776, "image_size": 110964736,
        "hooks": [
            # JustanNPC独立定位（非4.7.2偏移）：Label::_bind_methods RVA0x18880a0; lea成员指针0x1888457 ->0x188d1c0; "set_text" at0x18884aa。
            # 入口前14B push r15,r14,rdi,rsi,rbx; sub rsp,40; mov rbx,rcx；text成员偏移 this+0x860，现代CowData布局。
            # Round310：RichTextLabel 绑定 LEA 0x14193cba9/0x14193cbd3/0x14193ff7a → 0x1965880/0x1970470/0x19664d0，均 .pdata 函数起点。
            # 4.7.0 add/append stolen19，set_text 4.7 ABI 变化 stolen16（0x38 栈帧）。
            ("RichTextLabel::add_text", 0x1965880, 19, "4157415641554154555756534881ecd8000000"),
            ("RichTextLabel::append_text", 0x19664D0, 19, "4157415641554154555756534881ecf8020000"),
            ("RichTextLabel::set_text", 0x1970470, 16, "4883ec384989d1488b124989c84885d2"),
            ("Label::set_text", 0x188D1C0, 14, "415741565756534883ec404889cb"),
        ],
    },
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
    bucket = next((b for b in BUCKETS if b["sha256"] == sha and b["file_size"] == len(data)), None)
    if bucket is None:
        print("known_bucket=False (unknown sample hash/size; fail-closed)")
        return 1
    ok = (machine == 0x8664 and magic == 0x20B and image_size == bucket["image_size"] and len(data) == bucket["file_size"])
    print(f"bucket={bucket['id']} known_bucket={bucket is not None} header_matches={ok}")
    for name, rva, length, expected in bucket["hooks"]:
        raw = rva_to_raw(rva, sections)
        actual = data[raw:raw + length].hex() if raw is not None else None
        match = actual == expected
        print(f"{name}: rva=0x{rva:x} raw={hex(raw) if raw is not None else None} stolen={length} bytes={actual} "
              f"matches_bucket={match}")
        ok = ok and match
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
