#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""G2.1 运行验证：仅给审计副本 bastion-run 工程中的真实菜单条目填少量中文测试译文。

不创建/复制游戏，不改产品源码，不碰原件。输入输出都是调用方传入的副本工程 JSON。
原有的第 0 条测试译文及所有其它片段保持不变；Revision +1、UpdatedAt 刷新。
其中 4 条菜单键标 Excluded=true：仅为测试需要，让它们不进静态 GTBox.txt、
由 xunity-serve 的 CustomTranslate 后端供译（后端 map 不排除 Excluded）。
"""
import argparse
import hashlib
import json
import os
import sys
import time

# 原文 -> (中文测试译文, Excluded)
MENU = {
    "Continue": ("继续游戏", True),
    "Quit": ("退出", True),
    "Gallery": ("画廊", True),
    "High Scores": ("高分榜", True),
    "New Game": ("新游戏", False),
    "Credits": ("制作人员", False),
    "Display Mode:": ("显示模式：", False),
    "Full Window": ("全屏窗口", False),
    "Fullscreen": ("全屏", False),
    "Main Menu": ("主菜单", False),
    "Exit": ("退出", False),
    "Accept and Continue": ("接受并继续", False),
    "Save": ("保存", False),
    "Start": ("开始", False),
    "Cancel": ("取消", False),
    "Submit": ("提交", False),
    "Reset": ("重置", False),
    "Skip": ("跳过", False),
    "Enter": ("进入", False),
}


def sha(path):
    return hashlib.sha256(open(path, "rb").read()).hexdigest()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("project")
    ap.add_argument("--out", help="写到此副本工程路径（默认原地）")
    a = ap.parse_args()
    src = os.path.abspath(a.project)
    dst = os.path.abspath(a.out or a.project)
    raw = open(src, "rb").read()
    had_bom = raw.startswith(b"\xef\xbb\xbf")
    doc = json.loads(raw.decode("utf-8-sig"))
    before = json.loads(raw.decode("utf-8-sig"))
    before_hash = hashlib.sha256(raw).hexdigest()

    seen = {}
    for i, s in enumerate(doc["Segments"]):
        orig = s.get("Original") or ""
        if orig in MENU:
            seen.setdefault(orig, []).append(i)

    missing = [k for k in MENU if k not in seen]
    if missing:
        print("原文未找到，拒绝写入: " + repr(missing), file=sys.stderr)
        return 2

    changed = []
    for orig, (zh, excluded) in MENU.items():
        for i in seen[orig]:
            seg = doc["Segments"][i]
            if i == 0:
                raise SystemExit("拒绝覆盖第 0 条已有测试译文")
            if seg.get("Translated"):
                raise SystemExit(f"第 {i} 条已有译文，拒绝覆盖: {seg.get('Original')!r}")
            seg["Translated"] = zh
            if excluded:
                seg["Excluded"] = True
            changed.append({"index": i, "id": seg["Id"], "original": orig, "translated": zh, "excluded": bool(seg["Excluded"])})

    doc["Revision"] = int(doc["Revision"]) + 1
    doc["UpdatedAt"] = int(time.time() * 1000)

    # 自检：除 Revision/UpdatedAt 和命中片段的 Translated/Excluded 外，不得有任何差异。
    for k in doc:
        if k in ("Revision", "UpdatedAt", "Segments"):
            continue
        assert doc[k] == before[k], f"顶层字段意外变化: {k}"
    assert len(doc["Segments"]) == len(before["Segments"])
    allowed = {c["index"] for c in changed}
    for i, (s, b) in enumerate(zip(doc["Segments"], before["Segments"])):
        if i in allowed:
            s2, b2 = dict(s), dict(b)
            assert s2.pop("Translated") == MENU[b["Original"]][0]
            b2.pop("Translated")
            if MENU[b["Original"]][1]:
                assert s2.pop("Excluded") is True
                b2.pop("Excluded")
            assert s2 == b2, f"片段 {i} 还有其它字段被改"
        else:
            assert s == b, f"未选中的片段 {i} 被改动"

    text = json.dumps(doc, ensure_ascii=False, indent=2) + "\n"
    data = (b"\xef\xbb\xbf" if had_bom else b"") + text.encode("utf-8")
    tmp = dst + ".tmp-g21runtime"
    with open(tmp, "wb") as f:
        f.write(data)
    os.replace(tmp, dst)

    # 写后读回并核对。
    back = json.loads(open(dst, "rb").read().decode("utf-8-sig"))
    assert back["Revision"] == before["Revision"] + 1
    assert back["Segments"][0] == before["Segments"][0]
    summary = {
        "project": dst,
        "sha256Before": before_hash,
        "sha256After": sha(dst),
        "revisionBefore": before["Revision"],
        "revisionAfter": back["Revision"],
        "updatedAtBefore": before["UpdatedAt"],
        "updatedAtAfter": back["UpdatedAt"],
        "segmentCount": len(back["Segments"]),
        "changedCount": len(changed),
        "excludedTestEntries": [c["original"] for c in changed if c["excluded"]],
        "changed": changed,
        "invariants": ["仅选中片段的 Translated/Excluded 变更", "第0条原有译文未动", "其余片段逐字段相等", "Revision+1; UpdatedAt刷新"],
    }
    hashes = {"before": before_hash, "after": summary["sha256After"]}
    return summary, hashes


if __name__ == "__main__":
    out = main()
    print(json.dumps(out[0], ensure_ascii=False, indent=2))
