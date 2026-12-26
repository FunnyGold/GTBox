#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""GTBox G7 缺字探针（R127）：纯标准库、只读、不联网、不复制字体。

检查一个 .ttf/.otf/.ttc 字体对测试串（或文件）里每个 Unicode 码点的 cmap 覆盖，
对 TrueType(glyf) 额外检查轮廓是否为空（空格等空字形不算缺字），并输出字体
名称、许可元数据、各分类覆盖率与缺失码点。可用 --json 落盘完整轻证据。
"""
from __future__ import annotations

import argparse
import bisect
import datetime as _dt
import hashlib
import json
import os
import struct
import sys
import unicodedata
from pathlib import Path

TOOL_VERSION = "1.0.0"


class FontFormatError(Exception):
    pass


def _u16(data: bytes, off: int) -> int:
    return struct.unpack_from(">H", data, off)[0]


def _s16(data: bytes, off: int) -> int:
    return struct.unpack_from(">h", data, off)[0]


def _u32(data: bytes, off: int) -> int:
    return struct.unpack_from(">I", data, off)[0]


def _s32(data: bytes, off: int) -> int:
    return struct.unpack_from(">i", data, off)[0]


def _cp(c: str) -> str:
    return "U+%04X" % ord(c)


def _uname(c: str) -> str:
    try:
        return unicodedata.name(c)
    except ValueError:
        return ""


class CmapTable:
    """一个 cmap 子表。format 4/12 用 bisect 二分，其余线性/直接索引。"""

    def __init__(self, data: bytes, base: int, platform: int, encoding: int, offset: int):
        self.data = data
        self.platform = platform
        self.encoding = encoding
        self.offset = offset
        self.format = _u16(data, offset)
        self.valid = True
        self.note = ""
        if self.format == 4:
            seg_x2 = _u16(data, offset + 6)
            self.seg_count = seg_x2 // 2
            end_base = offset + 14
            start_base = end_base + seg_x2 + 2
            delta_base = start_base + seg_x2
            range_base = delta_base + seg_x2
            self.end_codes = [_u16(data, end_base + i * 2) for i in range(self.seg_count)]
            self.start_codes = [_u16(data, start_base + i * 2) for i in range(self.seg_count)]
            self.deltas = [_s16(data, delta_base + i * 2) for i in range(self.seg_count)]
            self.range_offsets = [_u16(data, range_base + i * 2) for i in range(self.seg_count)]
            self.range_positions = [range_base + i * 2 for i in range(self.seg_count)]
        elif self.format in (12, 13):
            n = _u32(data, offset + 12)
            if offset + 16 + n * 12 > len(data):
                raise FontFormatError("cmap format %d 分组越界" % self.format)
            self.starts = []
            self.ends = []
            self.start_glyphs = []
            for i in range(n):
                p = offset + 16 + i * 12
                self.starts.append(_u32(data, p))
                self.ends.append(_u32(data, p + 4))
                self.start_glyphs.append(_u32(data, p + 8))
        elif self.format == 6:
            self.first = _u16(data, offset + 6)
            self.count = _u16(data, offset + 8)
            self.array_pos = offset + 10
        elif self.format == 10:
            self.first = _u32(data, offset + 12)
            self.count = _u32(data, offset + 16)
            self.array_pos = offset + 20
        elif self.format == 0:
            self.array_pos = offset + 6
        elif self.format == 14:
            self.valid = False
            self.note = "format 14 是变体序列表，不是基础 cmap"
        else:
            self.valid = False
            self.note = "不支持的 cmap format %d" % self.format

    def lookup(self, cp: int) -> int:
        if not self.valid:
            return 0
        try:
            if self.format == 4:
                if cp > 0xFFFF:
                    return 0
                i = bisect.bisect_left(self.end_codes, cp)
                if i >= self.seg_count or cp < self.start_codes[i]:
                    return 0
                ro = self.range_offsets[i]
                if ro == 0:
                    return (cp + self.deltas[i]) & 0xFFFF
                pos = self.range_positions[i] + ro + (cp - self.start_codes[i]) * 2
                if pos + 2 > len(self.data):
                    return 0
                gid = _u16(self.data, pos)
                if gid == 0:
                    return 0
                return (gid + self.deltas[i]) & 0xFFFF
            if self.format in (12, 13):
                i = bisect.bisect_right(self.starts, cp) - 1
                if i < 0 or cp > self.ends[i]:
                    return 0
                if self.format == 13:
                    return self.start_glyphs[i]
                gid = self.start_glyphs[i] + (cp - self.starts[i])
                return gid if gid else 0
            if self.format == 6:
                if cp < self.first or cp >= self.first + self.count:
                    return 0
                return _u16(self.data, self.array_pos + (cp - self.first) * 2)
            if self.format == 10:
                if cp < self.first or cp >= self.first + self.count:
                    return 0
                return _u32(self.data, self.array_pos + (cp - self.first) * 4)
            if self.format == 0:
                return self.data[self.array_pos + cp] if 0 <= cp < 256 else 0
        except (IndexError, struct.error):
            return 0
        return 0


class FontProbe:
    def __init__(self, path: str, face_index: int = 0):
        self.path = path
        self.face_index = face_index
        with open(path, "rb") as fh:
            self.data = fh.read()
        self.size = len(self.data)
        self.sha256 = hashlib.sha256(self.data).hexdigest()
        self.tables: dict[str, tuple[int, int]] = {}
        self._parse_sfnt()
        self.names = self._parse_names()
        self.os2 = self._parse_os2()
        self.head = self._parse_head()
        self.num_glyphs = self._parse_maxp()
        self.cmaps: list[CmapTable] = []
        self._parse_cmap()
        self.outline_kind = "无 glyf/CFF/bitmap 轮廓表（仅 cmap）"
        self.loca = None
        self._init_outline()

    # ---------- sfnt / tables ----------
    def _parse_sfnt(self) -> None:
        data = self.data
        if len(data) < 12:
            raise FontFormatError("文件太小，不是 sfnt 字体")
        tag0 = data[:4]
        if tag0 == b"wOFF" or tag0 == b"wOF2":
            raise FontFormatError("检测到 WOFF/WOFF2 压缩字体，本探针不支持；请先解压为 TTF/OTF")
        if tag0 == b"ttcf":
            if len(data) < 16:
                raise FontFormatError("TTC 头部不完整")
            n = _u32(data, 8)
            if self.face_index < 0 or self.face_index >= n:
                raise FontFormatError("TTC 只有 %d 个 face，face-index=%d 越界" % (n, self.face_index))
            face = _u32(data, 12 + self.face_index * 4)
        else:
            if self.face_index != 0:
                raise FontFormatError("非 TTC 字体没有 face-index=%d" % self.face_index)
            face = 0
        if face + 12 > len(data):
            raise FontFormatError("sfnt 表目录越界")
        version = data[face:face + 4]
        if version not in (b"\x00\x01\x00\x00", b"OTTO", b"true", b"typ1"):
            raise FontFormatError("无法识别的 sfnt 版本标记 %r" % version)
        self.sfnt_version = {b"\x00\x01\x00\x00": "TrueType", b"OTTO": "OpenType/CFF",
                             b"true": "TrueType(apple)", b"typ1": "Type1"}[version]
        n_tables = _u16(data, face + 4)
        if face + 12 + n_tables * 16 > len(data):
            raise FontFormatError("表记录越界")
        for i in range(n_tables):
            rec = face + 12 + i * 16
            tag = data[rec:rec + 4].decode("latin-1")
            off = _u32(data, rec + 8)
            length = _u32(data, rec + 12)
            if off + length > len(data):
                raise FontFormatError("表 %s 越界（offset=%d length=%d）" % (tag, off, length))
            self.tables[tag] = (off, length)

    def _table(self, tag: str):
        return self.tables.get(tag)

    # ---------- name ----------
    def _parse_names(self) -> dict:
        reg = self._table("name")
        if not reg:
            return {"present": False, "records": [], "by_id": {}}
        off, length = reg
        data = self.data
        count = _u16(data, off + 2)
        str_base = off + _u16(data, off + 4)
        records = []
        for i in range(count):
            p = off + 6 + i * 12
            if p + 12 > len(data):
                break
            platform, encoding, language, name_id, slen, soff = struct.unpack_from(">HHHHHH", data, p)
            start = str_base + soff
            raw = data[start:start + slen]
            try:
                if platform in (0, 3):
                    text = raw.decode("utf-16-be", errors="replace")
                elif platform == 1 and encoding == 0:
                    text = raw.decode("mac_roman", errors="replace")
                else:
                    text = raw.decode("latin-1", errors="replace")
            except Exception:
                text = raw.decode("latin-1", errors="replace")
            text = text.replace("\x00", "").strip()
            records.append({"platform": platform, "encoding": encoding, "language": language,
                            "nameId": name_id, "text": text})
        # 每种 nameId 选择一个显示值：优先英文 Windows，然后任意 Windows/Unicode，再其它。
        by_id: dict[int, str] = {}
        keys = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 11, 12, 13, 14, 16, 17, 18, 19]
        for nid in keys:
            cand = [r for r in records if r["nameId"] == nid and r["text"]]
            if not cand:
                continue
            def rank(r):
                p = r["platform"]; lang = r["language"]
                return (0 if (p == 3 and lang == 0x0409) else 1 if p == 3 else 2 if p == 0 else 3, r["text"])
            by_id[nid] = sorted(cand, key=rank)[0]["text"]
        return {"present": True, "format": _u16(data, off), "records": records, "by_id": {str(k): v for k, v in by_id.items()}}

    # ---------- OS/2, head, maxp ----------
    def _parse_os2(self) -> dict:
        reg = self._table("OS/2")
        if not reg:
            return {"present": False}
        off, length = reg
        d = self.data
        out = {"present": True, "length": length, "version": _u16(d, off),
               "xAvgCharWidth": _s16(d, off + 2), "usWeightClass": _u16(d, off + 4),
               "usWidthClass": _u16(d, off + 6), "fsType": _u16(d, off + 8)}
        if length >= 64:
            out["achVendID"] = d[off + 58:off + 62].decode("latin-1", errors="replace").strip()
            out["fsSelection"] = _u16(d, off + 62)
        if length >= 78:
            out["sTypoAscender"] = _s16(d, off + 68)
            out["sTypoDescender"] = _s16(d, off + 70)
            out["sTypoLineGap"] = _s16(d, off + 72)
            out["usWinAscent"] = _u16(d, off + 74)
            out["usWinDescent"] = _u16(d, off + 76)
        if length >= 96 and out["version"] >= 2:
            out["ulCodePageRange1"] = _u32(d, off + 78)
            out["ulCodePageRange2"] = _u32(d, off + 82)
            out["sxHeight"] = _s16(d, off + 86)
            out["sCapHeight"] = _s16(d, off + 88)
        fs = out["fsType"]
        labels = []
        if fs & 0x0001: labels.append("Restricted License embedding")
        if fs & 0x0002: labels.append("Preview & Print embedding")
        if fs & 0x0004: labels.append("Editable embedding")
        if fs & 0x0008: labels.append("No subsetting")
        if fs & 0x0100: labels.append("Bitmap embedding only")
        out["fsTypeLabels"] = labels or ["Installable embedding（仅 fsType 元数据，不等于授权可再分发）"]
        return out

    def _parse_head(self) -> dict:
        reg = self._table("head")
        if not reg:
            return {"present": False}
        off, _ = reg
        d = self.data
        return {"present": True, "majorVersion": _u16(d, off), "minorVersion": _u16(d, off + 2),
                "unitsPerEm": _u16(d, off + 18), "xMin": _s16(d, off + 36), "yMin": _s16(d, off + 38),
                "xMax": _s16(d, off + 40), "yMax": _s16(d, off + 42),
                "indexToLocFormat": _s16(d, off + 50), "glyphDataFormat": _s16(d, off + 52)}

    def _parse_maxp(self) -> int:
        reg = self._table("maxp")
        if not reg:
            return 0
        return _u16(self.data, reg[0] + 4)

    def _parse_post(self) -> dict:
        reg = self._table("post")
        if not reg:
            return {"present": False}
        off, _ = reg
        d = self.data
        ver = _u32(d, off)
        angle = _s32(d, off + 4) / 65536.0
        return {"present": True, "version": "0x%08X" % ver, "italicAngle": angle,
                "underlinePosition": _s16(d, off + 8), "isFixedPitch": _u32(d, off + 12)}

    # ---------- cmap ----------
    def _parse_cmap(self) -> None:
        reg = self._table("cmap")
        if not reg:
            raise FontFormatError("字体缺少 cmap 表，无法检查字形覆盖")
        off, length = reg
        data = self.data
        n = _u16(data, off + 2)
        seen = {}
        for i in range(n):
            rec = off + 4 + i * 8
            platform, encoding, suboff = struct.unpack_from(">HHI", data, rec)
            abs_off = off + suboff
            key = (platform, encoding, abs_off)
            if key in seen:
                continue
            try:
                t = CmapTable(data, off, platform, encoding, abs_off)
            except Exception as exc:
                t = None
                seen[key] = None
                continue
            seen[key] = t
            self.cmaps.append(t)
        usable = [t for t in self.cmaps if t.valid]
        if not usable:
            raise FontFormatError("没有可用的 Unicode cmap 子表（仅发现：%s）" % ", ".join(sorted({str(t.format) for t in self.cmaps})))

        def score(t: CmapTable) -> tuple:
            # 优先完整 Unicode(12/13) 再 BMP(4)；平台 3 enc10/1、平台 0 优先；symbol 最后。
            fmt = {12: 5, 13: 2, 4: 4, 10: 3, 6: 2, 0: 1}.get(t.format, 0)
            if t.platform == 3 and t.encoding == 10:
                plat = 5
            elif t.platform == 0:
                plat = 4
            elif t.platform == 3 and t.encoding == 1:
                plat = 3
            elif t.platform == 3 and t.encoding == 0:
                plat = 1
            else:
                plat = 0
            if fmt == 2:
                plat = 0
            return (fmt, plat)
        self.best_cmap = max(usable, key=score)

    def glyph_id(self, cp: int) -> int:
        return self.best_cmap.lookup(cp)

    def cmap_summary(self) -> list[dict]:
        out = []
        for t in self.cmaps:
            out.append({"platform": t.platform, "encoding": t.encoding, "format": t.format,
                        "valid": t.valid, "selected": t is self.best_cmap,
                        "note": t.note})
        return out

    # ---------- outlines ----------
    def _init_outline(self) -> None:
        data = self.data
        if "glyf" in self.tables and "loca" in self.tables:
            self.outline_kind = "glyf（已检查空轮廓）"
            loca_off, _ = self.tables["loca"]
            glyf_off, glyf_len = self.tables["glyf"]
            long_fmt = self.head.get("indexToLocFormat", 1) == 1
            count = self.num_glyphs + 1
            if long_fmt:
                self.loca = [_u32(data, loca_off + i * 4) for i in range(count)]
            else:
                self.loca = [_u16(data, loca_off + i * 2) * 2 for i in range(count)]
            self.glyf_off = glyf_off
            self.glyf_len = glyf_len
        elif "CFF " in self.tables or "CFF2" in self.tables:
            self.outline_kind = "CFF/CFF2（仅查 cmap，不判定空轮廓）"
        elif any(t in self.tables for t in ("CBDT", "CBLC", "EBDT", "EBLC", "sbix", "COLR")):
            self.outline_kind = "bitmap/color（仅查 cmap，不判定空轮廓）"

    def outline_is_empty(self, gid: int) -> bool | None:
        """仅 glyf 可判定：True=空轮廓（空格类）；False=有轮廓；None=无法判断。"""
        if self.loca is None or gid < 0 or gid + 1 >= len(self.loca):
            return None
        start, end = self.loca[gid], self.loca[gid + 1]
        if end <= start:
            return True
        if self.glyf_off + start + 10 > len(self.data):
            return None
        ncontours = _s16(self.data, self.glyf_off + start)
        return ncontours == 0

    # ---------- metadata ----------
    def display_name(self) -> str:
        b = self.names.get("by_id", {})
        for k in ("16", "1", "4", "6"):
            if b.get(k):
                return b[k]
        return Path(self.path).name

    def metadata(self) -> dict:
        b = self.names.get("by_id", {})
        nb = self.names
        return {
            "path": os.path.abspath(self.path), "size": self.size, "sha256": self.sha256,
            "faceIndex": self.face_index, "sfntVersion": self.sfnt_version,
            "displayName": self.display_name(),
            "tables": sorted(self.tables.keys()),
            "numGlyphs": self.num_glyphs,
            "head": self.head,
            "post": self._parse_post(),
            "os2": self.os2,
            "outlineCheck": self.outline_kind,
            "cmap": {"selected": {"platform": self.best_cmap.platform, "encoding": self.best_cmap.encoding,
                                  "format": self.best_cmap.format},
                     "subtables": self.cmap_summary()},
            "names": {str(k): b.get(str(k), "") for k in (0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 11, 12, 13, 14, 16, 17, 18, 19)},
            "nameRecords": nb.get("records", []),
            "license": {
                "copyright": b.get("0", ""), "licenseDescription": b.get("13", ""),
                "licenseUrl": b.get("14", ""), "manufacturer": b.get("8", ""),
                "designer": b.get("9", ""), "vendorID": self.os2.get("achVendID", ""),
                "fsType": self.os2.get("fsType"), "fsTypeLabels": self.os2.get("fsTypeLabels", []),
                "note": "name/OS.2 元数据原样读出，不等于法律许可结论；是否允许再分发请查原始授权文本。",
            },
        }

    def probe_char(self, c: str) -> dict:
        cp = ord(c)
        gid = self.glyph_id(cp)
        status = "missing"
        outline = None
        if gid:
            empty = self.outline_is_empty(gid)
            if empty is True:
                status = "blank"
                outline = "empty"
            else:
                status = "present"
                outline = "unknown" if empty is None else "nonempty"
        return {"char": c, "codepoint": _cp(c), "glyph": gid, "status": status,
                "outline": outline, "name": _uname(c), "category": unicodedata.category(c)}


def _load_suite(path: str) -> list[dict]:
    with open(path, "r", encoding="utf-8-sig") as fh:
        obj = json.load(fh)
    cats = obj.get("categories", [])
    if not cats:
        raise ValueError("suite JSON 缺少 categories")
    return [{"id": c["id"], "label": c.get("label", c["id"]), "description": c.get("description", ""),
             "chars": c.get("chars", "")} for c in cats]


def _build_results(font: FontProbe, categories: list[dict]) -> dict:
    entries: list[dict] = []
    overall_unique: dict[str, dict] = {}
    cat_stats = []
    for cat in categories:
        counts = {"total": 0, "present": 0, "blank": 0, "missing": 0}
        missing_list = []
        for c in cat["chars"]:
            if c == "\r" or c == "\n":
                continue
            r = font.probe_char(c)
            r["category"] = cat["id"]  # 覆盖为测试分类 id（unicodedata category 另存）
            r["unicodeCategory"] = unicodedata.category(c)
            counts["total"] += 1
            counts[r["status"]] = counts.get(r["status"], 0) + 1
            entries.append(r)
            if r["status"] == "missing":
                missing_list.append(_cp(c))
            overall_unique.setdefault(_cp(c), {"char": c, "codepoint": _cp(c), "glyph": r["glyph"],
                                                "status": r["status"], "name": r["name"]})
        judged = counts["total"]
        cat_stats.append({"id": cat["id"], "label": cat["label"], "description": cat.get("description", ""),
                          "total": counts["total"], "present": counts["present"], "blank": counts["blank"],
                          "missing": counts["missing"],
                          "coverage": round(counts["present"] / judged, 4) if judged else None,
                          "missingCodepoints": missing_list})
    uniq_counts = {"total": len(overall_unique), "present": 0, "blank": 0, "missing": 0}
    for v in overall_unique.values():
        uniq_counts[v["status"]] += 1
    n = uniq_counts["total"]
    uniq_counts["coverage"] = round(uniq_counts["present"] / n, 4) if n else None
    uniq_counts["mappedCoverage"] = round((uniq_counts["present"] + uniq_counts["blank"]) / n, 4) if n else None
    return {"summary": {"unique": uniq_counts, "occurrences": sum(c["total"] for c in cat_stats)},
            "categories": cat_stats, "entries": entries,
            "uniqueMissing": [v for v in overall_unique.values() if v["status"] == "missing"]}


def _render_text(meta: dict, results: dict, show_entries: bool = True, quiet: bool = False) -> str:
    lic = meta["license"]
    cm = meta["cmap"]["selected"]
    lines = []
    lines.append("GTBox G7 缺字探针 v%s" % TOOL_VERSION)
    lines.append("字体：%s | %s" % (meta["displayName"], meta["path"]))
    lines.append("大小/哈希：%d 字节 | sha256=%s | face=%d | %s | glyphs=%d" % (
        meta["size"], meta["sha256"], meta["faceIndex"], meta["sfntVersion"], meta["numGlyphs"]))
    lines.append("名称：family=%s | full=%s | version=%s | PostScript=%s" % (
        meta["names"].get("1", ""), meta["names"].get("4", ""), meta["names"].get("5", ""), meta["names"].get("6", "")))
    lines.append("许可元数据：copyright=%s" % (lic["copyright"] or "（空）"))
    lines.append("            licenseDescription=%s | licenseUrl=%s" % (lic["licenseDescription"] or "（空）", lic["licenseUrl"] or "（空）"))
    lines.append("            manufacturer=%s | designer=%s | vendorID=%s | fsType=0x%04X %s" % (
        lic["manufacturer"] or "（空）", lic["designer"] or "（空）", lic["vendorID"] or "（空）",
        lic["fsType"] if lic["fsType"] is not None else 0, ", ".join(lic["fsTypeLabels"])))
    lines.append("cmap：选中 platform=%d encoding=%d format=%d；全部=%s" % (
        cm["platform"], cm["encoding"], cm["format"],
        ", ".join("%d/%d fmt%d%s" % (t["platform"], t["encoding"], t["format"], "*" if t["selected"] else "") for t in meta["cmap"]["subtables"])))
    lines.append("轮廓检查：%s" % meta["outlineCheck"])
    u = results["summary"]["unique"]
    lines.append("唯一码点：%d | present=%d | blank=%d | missing=%d | 覆盖率(present)=%s | 映射率(present+blank)=%s" % (
        u["total"], u["present"], u["blank"], u["missing"], u["coverage"], u["mappedCoverage"]))
    lines.append("")
    lines.append("分类覆盖率：")
    for c in results["categories"]:
        cov = "n/a" if c["coverage"] is None else "%.1f%%" % (c["coverage"] * 100)
        lines.append("  %-18s %3d/%3d = %s | missing=%d %s" % (
            c["id"], c["present"], c["total"], cov, c["missing"], " ".join(c["missingCodepoints"])))
    if results["uniqueMissing"]:
        lines.append("")
        lines.append("缺失码点（唯一）：" + " ".join("%s %s(%s)" % (m["codepoint"], m["char"], m["name"]) for m in results["uniqueMissing"]))
    if show_entries and not quiet:
        lines.append("")
        lines.append("逐字符（occurrence）：序号\t字符\t码点\tglyph\t状态\t分类\tUnicode 名称")
        for i, e in enumerate(results["entries"], 1):
            ch = e["char"] if e["char"].isprintable() else repr(e["char"])
            lines.append("%d\t%s\t%s\t%d\t%s\t%s\t%s" % (i, ch, e["codepoint"], e["glyph"], e["status"], e["category"], e["name"]))
    return "\n".join(lines)


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description="GTBox G7 缺字探针：只读解析字体 cmap/名称/许可元数据，逐码点报告覆盖")
    ap.add_argument("font", nargs="?", help="字体路径（.ttf/.otf/.ttc）；也可用 --font")
    ap.add_argument("--font", dest="font_opt", help="字体路径")
    g = ap.add_mutually_exclusive_group()
    g.add_argument("--text", help="直接给测试串（可重复 --text 累加）", action="append")
    g.add_argument("--text-file", help="UTF-8 文本文件，逐字符检查（自动去重统计）")
    g.add_argument("--suite", help="测试串 JSON（默认同目录 test-suite.json）")
    ap.add_argument("--face-index", type=int, default=0, help="TTC face 序号（默认 0）")
    ap.add_argument("--json", dest="json_out", help="把完整结果写入 JSON 文件")
    ap.add_argument("--quiet", action="store_true", help="不打印逐字符列表，只打印字体元数据与分类/缺失统计")
    ap.add_argument("--fail-on-missing", action="store_true", help="有缺失码点时退出码 2（CI 门禁用）")
    ap.add_argument("--version", action="version", version="gtbox-probe-font " + TOOL_VERSION)
    args = ap.parse_args(argv)
    font_path = args.font or args.font_opt
    if not font_path:
        ap.error("需要字体路径（位置参数或 --font）")
    if not Path(font_path).is_file():
        ap.error("字体文件不存在：%s" % font_path)
    categories = []
    mode = "suite"
    if args.text:
        categories = [{"id": "cli", "label": "命令行测试串", "description": "--text", "chars": "".join(args.text)}]
        mode = "text"
    elif args.text_file:
        with open(args.text_file, "r", encoding="utf-8-sig") as fh:
            categories = [{"id": "file", "label": "文本文件", "description": args.text_file, "chars": fh.read()}]
        mode = "text-file"
    else:
        suite_path = args.suite or str(Path(__file__).with_name("test-suite.json"))
        categories = _load_suite(suite_path)
        mode = "suite"
    try:
        font = FontProbe(font_path, args.face_index)
    except (FontFormatError, OSError, struct.error) as exc:
        print("ERROR: 字体解析失败：%s" % exc, file=sys.stderr)
        return 1
    meta = font.metadata()
    results = _build_results(font, categories)
    report = {"schema": "gtbox-g7-font-probe/1", "toolVersion": TOOL_VERSION,
              "generatedAtUtc": _dt.datetime.now(_dt.timezone.utc).isoformat(timespec="seconds"),
              "mode": mode, "font": meta, "suite": [{"id": c["id"], "label": c["label"], "description": c.get("description", "")} for c in categories],
              **results}
    print(_render_text(meta, results, show_entries=not args.quiet, quiet=args.quiet))
    if args.json_out:
        out = Path(args.json_out)
        out.parent.mkdir(parents=True, exist_ok=True)
        out.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
        print("\nJSON 已写入：%s" % out)
    if args.fail_on_missing and results["uniqueMissing"]:
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main())
