#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""只读核对 Bastion 副本工程改动：before 快照 vs 当前工程，写 UTF-8 摘要 JSON。"""
import argparse
import hashlib
import json


def sha(p):
    return hashlib.sha256(open(p, "rb").read()).hexdigest()


def load(p):
    return json.loads(open(p, "rb").read().decode("utf-8-sig"))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--before", required=True)
    ap.add_argument("--after", required=True)
    ap.add_argument("--out", required=True)
    a = ap.parse_args()
    b, c = load(a.before), load(a.after)
    assert set(b) == set(c)
    for k in b:
        if k not in ("Revision", "UpdatedAt", "Segments"):
            assert b[k] == c[k], "顶层字段意外变化: " + k
    assert b["Revision"] == 2 and c["Revision"] == b["Revision"] + 1, "Revision 应为 2->3"
    assert c["UpdatedAt"] >= b["UpdatedAt"]
    assert len(b["Segments"]) == len(c["Segments"]) == 226
    changed, excluded = [], []
    for i, (x, y) in enumerate(zip(b["Segments"], c["Segments"])):
        if x == y:
            continue
        # 只允许 Translated 从空到非空，及 Excluded false->true；其它字段逐项相等。
        extra_x = {k: v for k, v in x.items() if k not in ("Translated", "Excluded")}
        extra_y = {k: v for k, v in y.items() if k not in ("Translated", "Excluded")}
        assert extra_x == extra_y, f"片段 {i} 非译文/排除标记字段被改"
        assert x.get("Translated", "") == "", f"片段 {i} 原有译文被覆盖"
        assert y.get("Translated", "") != "", f"片段 {i} 译文为空"
        assert x.get("Excluded") is False and y.get("Excluded") in (False, True)
        changed.append({"index": i, "id": y["Id"], "original": x["Original"], "translated": y["Translated"], "excluded": bool(y["Excluded"])})
        if y.get("Excluded"):
            excluded.append(x["Original"])
    assert b["Segments"][0] == c["Segments"][0], "第 0 条已有测试译文被改动"
    out = {
        "project": a.after,
        "sha256Before": sha(a.before),
        "sha256After": sha(a.after),
        "revisionBefore": b["Revision"],
        "revisionAfter": c["Revision"],
        "updatedAtBefore": b["UpdatedAt"],
        "updatedAtAfter": c["UpdatedAt"],
        "segmentCount": len(c["Segments"]),
        "existingTranslatedBefore": sum(1 for s in b["Segments"] if s.get("Translated")),
        "translatedAfter": sum(1 for s in c["Segments"] if s.get("Translated")),
        "changedCount": len(changed),
        "excludedTestEntries": excluded,
        "changed": changed,
        "invariants": ["只读核对通过：仅选中片段的 Translated/Excluded 变化", "第0条原有译文未动", "其余片段逐字段相等", "Revision 2->3；UpdatedAt 刷新"],
    }
    with open(a.out, "w", encoding="utf-8", newline="\n") as f:
        json.dump(out, f, ensure_ascii=False, indent=2)
        f.write("\n")
    print(f"OK: {len(changed)} changed, translated {out['existingTranslatedBefore']}->{out['translatedAfter']}, excluded={len(excluded)}; {a.out}")


if __name__ == "__main__":
    main()
