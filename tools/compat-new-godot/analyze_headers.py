#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""只读检查 Godot exe/pck 头与引擎版本提示（不依赖 H 的输出）。

用法: python analyze_headers.py <triage_root>
输出 stdout + <triage_root>/logs/header-analysis.json
"""
import json
import os
import re
import struct
import sys

MAGIC = 0x43504447  # GDPC
SAMPLES = {
    "agent_feminine": r"E:\Other\Game\F95Zon\GoDot\agent_feminine_0.5.0\agent_feminine_0.5.0.exe",
    "bdcc": r"E:\Other\Game\F95Zon\未玩\Broken_Dreams_CorrectionalC-v0.4.2-windows\BDCC.exe",
    "justannpc": r"E:\Other\Game\F95Zon\未玩\JustanNPC0.2\JustanNPC_0.2.exe",
    "goingflat": r"E:\Other\Game\F95Zon\完结\Going Flat\GoingFlat.exe",
    "byte": r"E:\Other\Game\F95Zon\未玩\Byte - Desktop Pet\0.7.0 LIVE\Byte.exe",
    "mobhent": r"E:\Other\Game\F95Zon\未玩\Mobhent-0.2.4-pc\Mobhent-0.2.4\Mobhent.exe",
    "perfectpair": r"E:\Other\Game\F95Zon\未玩\The Perfect Pair Shall Rise!\build\THE PERFECT PAIR shall rise.exe",
}


def parse_pck_header(buf, off):
    """解析 Godot PCK 头（3.x/4.x 格式版本差异：flags/version 字段位置不同）。"""
    if len(buf) - off < 24 or struct.unpack_from("<I", buf, off)[0] != MAGIC:
        return None
    pack_fmt = struct.unpack_from("<I", buf, off + 4)[0]
    ver_major, ver_minor, ver_patch = struct.unpack_from("<III", buf, off + 8)
    # 4.x: magic, pack_version, ver_major, ver_minor, ver_patch, flags, file_base(8)
    # 3.x: magic, pack_version, ver_major, ver_minor, ver_patch, reserved[16], file_count
    info = {"offset": off, "formatVersion": pack_fmt,
            "godotVersion": f"{ver_major}.{ver_minor}.{ver_patch}"}
    if pack_fmt >= 2:
        flags, file_base = struct.unpack_from("<IQ", buf, off + 20)
        info["flags"] = flags
        info["flagsHex"] = hex(flags)
        info["encryptedDirectory"] = bool(flags & 1)
        info["fileBase"] = file_base
        info["relFileBase"] = bool(flags & 2)
        info["fileCountPreview"] = struct.unpack_from("<I", buf, off + 32)[0]
    else:
        # 3.x header after version: reserved[16], then file count
        info["flags"] = 0
        info["fileCountPreview"] = struct.unpack_from("<I", buf, off + 20 + 16)[0]
    return info


def find_latest_gdpc(buf):
    """找内嵌 pck 头：取文件尾部之前最后一个合法 GDPC 头（后接 file_count 等）。"""
    hits = []
    start = 0
    limit = len(buf)
    while True:
        i = buf.find(b"GDPC", start, limit)
        if i < 0:
            break
        h = None
        if i + 64 <= len(buf):
            try:
                h = parse_pck_header(buf, i)
            except Exception:
                h = None
        if h and h.get("godotVersion", "0.0.0").split(".")[0] in ("3", "4"):
            hits.append(h)
        start = i + 4
    return hits


def engine_strings(buf, max_hits=6):
    pat = re.compile(rb"Godot Engine v\d+\.\d+(?:\.\d+)?[A-Za-z0-9._ +\-]{0,60}")
    out = []
    for m in pat.finditer(buf):
        s = m.group(0).decode("ascii", "replace").split("\x00")[0]
        if s not in out:
            out.append(s)
        if len(out) >= max_hits:
            break
    return out


def main():
    root = sys.argv[1]
    out = {}
    for slug, exe in SAMPLES.items():
        item = {"exe": exe}
        with open(exe, "rb") as f:
            buf = f.read()
        item["exeBytes"] = len(buf)
        item["engineStrings"] = engine_strings(buf)
        # 尾部 12 字节 embedded trailer: u64 pckSize + u32 GDPC
        if len(buf) >= 12:
            tail_magic = buf[-4:]
            if tail_magic == b"GDPC":
                size = struct.unpack_from("<Q", buf, len(buf) - 12)[0]
                item["embeddedTrailer"] = {"pckSize": size, "pckOffset": len(buf) - 12 - size}
                h = parse_pck_header(buf, len(buf) - 12 - size)
                if h:
                    item["embeddedHeader"] = h
        # 找内嵌头（尾部 trailer 之外也可能有错误命中：只保留 offset+size 对齐的）
        hits = find_latest_gdpc(buf)
        # 只保留最可能的候选（最后 3 个）
        item["gdpcCandidatesLast"] = hits[-3:]
        # 外置 pck
        pcks = []
        for name in os.listdir(os.path.dirname(exe)):
            if name.lower().endswith(".pck"):
                pp = os.path.join(os.path.dirname(exe), name)
                with open(pp, "rb") as f:
                    head = f.read(128)
                h = parse_pck_header(head, 0) if len(head) >= 24 else None
                pcks.append({"name": name, "bytes": os.path.getsize(pp), "header": h})
        item["externalPcks"] = pcks
        out[slug] = item
    os.makedirs(os.path.join(root, "logs"), exist_ok=True)
    with open(os.path.join(root, "logs", "header-analysis.json"), "w", encoding="utf-8") as f:
        json.dump(out, f, ensure_ascii=False, indent=2)
    for slug, r in out.items():
        print("===", slug, "exeBytes=", r["exeBytes"], "engineStrings=", r["engineStrings"])
        print("   embeddedTrailer:", r.get("embeddedTrailer"))
        print("   embeddedHeader:", r.get("embeddedHeader"))
        print("   externalPcks:", r["externalPcks"])
        print("   gdpcCandidatesLast:", r["gdpcCandidatesLast"][-2:])


if __name__ == "__main__":
    main()
