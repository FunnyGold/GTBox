#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
FilePackVer3.0 尾部解析器（BISHOP / BLUE GALE，样本：鬼父2）

已验证的部分（对 4 个真实包全部通过）：
  1. 尾部 = 最后 0x440 字节
  2. tail[0x20:0x24] = u32 索引长度；tail[0x24:0x124] = 256 字节密钥表
  3. h = FUN_00481ac4(表, 0x100) & 0x0FFFFFFF     （MMX 16 位分段累加）
  4. 尾部签名用链式 XOR 解密，seed 参数 uVar2 = 0x20 + h，解出应为
     "8hr48uky,8ugi8ewra4g8d5vbf5hb5s6"
  5. 索引头 16 字节用同一密码、固定 uVar2 = 0x8BA821DE 解出 "hashver1.3"
     （索引 body 的解析未完成，见 docs/FilePack-BISHOP-逆向记录.md §4）

用法：
  python filepack_probe.py <dataN.pack> [...]
"""
import os
import struct
import sys

INIT = 0xA73C5F9DA73C5F9D
DELTA = 0xCE24F523
XORC = 0xFEC9753E
M32 = 0xFFFFFFFF
M64 = 0xFFFFFFFFFFFFFFFF
SIGNATURE = b"8hr48uky,8ugi8ewra4g8d5vbf5hb5s6"
TAIL = 0x440
TABLE_OFF = 0x24
TABLE_LEN = 0x100
INDEX_LEN_OFF = 0x20
INDEX_SEED_UVAR2 = 0x8BA821DE


def _incr(k: int) -> int:
    """每 8 字节块前对 key 做的高低 32 位加法。"""
    hi = ((k >> 32) + DELTA) & M32
    lo = (k + DELTA) & M32
    return (hi << 32) | lo


def _seed64(uvar2: int) -> int:
    return (((uvar2 & M32) << 32) | (uvar2 & M32)) ^ 0xFEC9753EFEC9753E


def decrypt(buf: bytes, uvar2: int) -> bytes:
    """链式 64 位 XOR：每块 plain=cipher^key，下一块的 key 依赖本块**明文**。"""
    out = bytearray(buf)
    key = INIT
    prev = _seed64(uvar2)
    for i in range(len(out) >> 3):
        off = i * 8
        key = _incr(key) ^ prev
        plain = (struct.unpack_from("<Q", out, off)[0] ^ key) & M64
        struct.pack_into("<Q", out, off, plain)
        prev = plain
    return bytes(out)


def table_hash(buf: bytes, off: int, length: int) -> int:
    """FUN_00481ac4：MMX PADDW 逐 16 位 lane 累加。"""
    acc = [0, 0, 0, 0]
    add = [0, 0, 0, 0]
    for i in range(length >> 3):
        lanes = struct.unpack_from("<4H", buf, off + i * 8)
        add = [(a + 0x307) & 0xFFFF for a in add]
        x = [lanes[j] ^ add[j] for j in range(4)]
        acc = [(acc[j] + x[j]) & 0xFFFF for j in range(4)]
    v = acc[0] | (acc[1] << 16) | (acc[2] << 32) | (acc[3] << 48)
    return (v ^ (v >> 32)) & M32


def probe(path: str) -> dict:
    data = open(path, "rb").read()
    n = len(data)
    if n < TAIL:
        raise ValueError("文件太小")
    tail = data[-TAIL:]
    index_len = struct.unpack_from("<I", tail, INDEX_LEN_OFF)[0]
    h = table_hash(tail, TABLE_OFF, TABLE_LEN) & 0x0FFFFFFF
    sig = decrypt(tail[:0x20], (0x20 + h) & M32)

    result = {
        "path": path,
        "size": n,
        "index_len": index_len,
        "index_start": n - TAIL - index_len,
        "table_hash": h,
        "signature_ok": sig == SIGNATURE,
        "signature": sig,
        "version": None,
        "entries": None,
        "index_header": None,
    }

    # 尾部 32 字节里的明文版本表（u32 magic + 16B 版本 + u32 条目数 + u64 偏移）
    if n >= 64:
        marker = data.rfind(b"FilePackVer", n - 256)
        if marker >= 0:
            result["version"] = data[marker:marker + 16].rstrip(b"\0").decode("latin1")
            if marker + 16 + 12 <= n:
                result["entries"] = struct.unpack_from("<I", data, marker + 16)[0]
    if result["version"] is None:
        head = data.rfind(b"KeyFile ver", 0, 64)
        if head >= 0:
            result["version"] = "KeyFile ver1.0（密钥文件）"

    # 索引区头部是**明文**：16 字节 "HashVer1.x" + u32 256 + u32 条目数 + u32 条目数*2 + u32 剩余长度
    start = result["index_start"]
    if 0 <= start and start + 0x20 <= n:
        hdr = data[start:start + 0x20]
        tag = hdr[:16].rstrip(b"\0").decode("latin1", "replace")
        if tag.lower().startswith("hashver"):
            table_size, count, doubled, rest = struct.unpack_from("<4I", hdr, 0x10)
            result["index_header"] = {
                "tag": tag,
                "table_size": table_size,
                "entries": count,
                "doubled": doubled,
                "rest": rest,
                "consistent": (doubled == count * 2) and (rest == index_len - 0x20),
            }
    return result


def main(argv):
    if len(argv) < 2:
        print(__doc__)
        return 1
    for path in argv[1:]:
        try:
            r = probe(path)
        except Exception as exc:  # noqa: BLE001
            print(f"{os.path.basename(path)}: 失败 {exc}")
            continue
        print(f"\n{os.path.basename(path)}  {r['size']:,} 字节")
        print(f"  版本        : {r['version'] or '?'}")
        if r["entries"] is not None:
            print(f"  条目数      : {r['entries']:,}")
        print(f"  表哈希 h    : {r['table_hash']:#x}")
        if (r["version"] or "").startswith("FilePackVer3"):
            print(f"  索引        : 长度 {r['index_len']:,}，起点 {r['index_start']:,}")
            state = "✓ 正确" if r["signature_ok"] else "✗ 不符"
            print(f"  签名        : {state}  {r['signature'][:32]!r}")
            ih = r["index_header"]
            if ih:
                mark = "✓ 自洽" if ih["consistent"] else "✗ 不自洽"
                same = ih["entries"] == r["entries"]
                print(f"  索引头      : 明文 {ih['tag']!r}  表大小 {ih['table_size']}  "
                      f"条目 {ih['entries']:,}{'' if same else '（与尾部不符）'}  "
                      f"剩余 {ih['rest']:,}  {mark}")
        else:
            print("  索引/签名   : （非 v3 格式，尾部布局不同，不做该校验）")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
