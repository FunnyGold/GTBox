#!/usr/bin/env python3
# -*- coding: utf-8 -*-
r"""只读核对三份真实 Godot 项目/历史元数据与 P2 修复后的预览日志。

不写任何项目、游戏包或历史元数据；只读取 project.json / gtbox-run-copy.json / 预览日志。
用法：
  python check_samples.py --baseline-root <...\new-godot-runcopy> --logs-dir <...\ponytail-p2-cleanup\logs>
"""
import argparse
import glob
import json
import os
import sys

sys.stdout.reconfigure(encoding="utf-8")

# 历史基线来自 1.87.25/26 隔离 run-copy（new-godot-runcopy/data-*/），不是本轮写入。
EXPECTED = {
    "Mobhent": {
        "data": "data-mobhent",
        "total": 8849, "excluded": 156, "excluded_filled": 0,
        "filled": 8693, "written": 7987, "skipped": 706, "files": 46,
        "by_ext": {".json": 8693, ".gdc": 156},
        "reasons": {
            "原文在文本中未匹配到（转义/重复/序列化写法不同）": 706,
        },
    },
    "Sachiko": {
        "data": "data-sachiko",
        "total": 1179, "excluded": 0, "excluded_filled": 0,
        "filled": 1179, "written": 657, "skipped": 522, "files": 8,
        "by_ext": {".json": 1152, ".gdc": 24, ".res": 3},
        "reasons": {
            "原文在文本中未匹配到（转义/重复/序列化写法不同）": 495,
            "不在安全写回白名单（未尝试写入，保持原文）": 27,
        },
    },
    "BDCC": {
        "data": "data-bdcc",
        "total": 46801, "excluded": 46591, "excluded_filled": 0,
        "filled": 210, "written": 210, "skipped": 0, "files": 1,
        "by_ext": {".json": 210, ".tres": 1217, ".tscn": 40840, ".txt": 4534},
        "reasons": {},
    },
}


def single(pattern):
    matches = glob.glob(pattern)
    if len(matches) != 1:
        raise AssertionError(f"需要恰好一个匹配 {pattern}，实际 {len(matches)}")
    return matches[0]


def ext_of(file_name):
    file_name = file_name or ""
    if file_name.lower().startswith("pck|"):
        return os.path.splitext(file_name[4:])[1].lower() or "(无扩展名)"
    if file_name.lower().startswith("i18n/"):
        return "i18n/*.json"
    return "非pck/i18n来源"


def check_one(label, baseline_root, logs_dir):
    exp = EXPECTED[label]
    data_dir = os.path.join(baseline_root, exp["data"])
    project_path = single(os.path.join(data_dir, "projects", "*.project.json"))
    meta_path = single(os.path.join(data_dir, "godot-run", "*", "gtbox-run-copy.json"))
    with open(project_path, encoding="utf-8-sig") as f:
        project = json.load(f)
    with open(meta_path, encoding="utf-8-sig") as f:
        meta = json.load(f)
    segs = project.get("Segments") or []
    has = lambda s: bool((s.get("Translated") or "").strip())
    total = len(segs)
    excluded = sum(1 for s in segs if s.get("Excluded"))
    excluded_filled = sum(1 for s in segs if s.get("Excluded") and has(s))
    filled = sum(1 for s in segs if not s.get("Excluded") and has(s))
    ext_counts = {}
    for s in segs:
        k = ext_of(s.get("File"))
        ext_counts[k] = ext_counts.get(k, 0) + 1

    # 只读项目重算 == 历史基线 == 修复后预览。
    assert total == exp["total"], (label, "total", total)
    assert excluded == exp["excluded"], (label, "excluded", excluded)
    assert excluded_filled == exp["excluded_filled"], (label, "excluded_filled", excluded_filled)
    assert filled == exp["filled"], (label, "filled", filled)
    assert ext_counts == exp["by_ext"], (label, "ext", ext_counts)
    assert meta["FilledTranslations"] == exp["filled"], (label, "meta filled")
    assert meta["WrittenTranslations"] == exp["written"], (label, "meta written")
    assert meta["SkippedOrUnmatched"] == exp["skipped"], (label, "meta skipped")
    assert meta["ProjectEntriesTotal"] == exp["total"], (label, "meta total")
    assert meta["ValuesChanged"] == exp["written"], (label, "meta values")
    assert meta["FilesChanged"] == exp["files"], (label, "meta files")
    assert meta["ProjectEntriesByExt"] == exp["by_ext"], (label, "meta ext")
    assert meta["UnwrittenByReason"] == exp["reasons"], (label, "meta reasons")

    log_path = os.path.join(logs_dir, "preview-" + label.lower() + ".log")
    with open(log_path, encoding="utf-8-sig") as f:
        text = f.read()
    preview = json.loads(text[text.index("{"):])
    stats = preview["stats"]
    assert preview["previewOnly"] is True and preview["sampleHashesUnchanged"] is True
    assert preview["segmentsTotal"] == exp["total"]
    assert preview["excluded"] == exp["excluded"]
    assert preview["excludedFilled"] == exp["excluded_filled"]
    assert preview["FilesChanged"] == exp["files"] and preview["ValuesChanged"] == exp["written"]
    assert stats["FilledTotal"] == exp["filled"], (label, "preview FilledTotal", stats["FilledTotal"])
    assert stats["Written"] == exp["written"], (label, "preview Written", stats["Written"])
    assert stats["ExcludedFilled"] == exp["excluded_filled"]
    assert stats["ExcludedUnsafeFilled"] == 0
    assert stats["Committed"] is False  # 只读 PreviewOnly 不提交，符合预期。
    assert stats["AllByExt"] == exp["by_ext"], (label, "preview ext", stats["AllByExt"])
    assert sum(stats["AllByExt"].values()) == exp["total"]
    assert sum(stats["UnwrittenByReason"].values()) == exp["skipped"], (label, "preview reasons", stats["UnwrittenByReason"])
    assert stats["UnwrittenByReason"] == exp["reasons"]
    assert stats["WrittenByExt"].get(".json") == exp["written"]
    if label == "Sachiko":
        assert stats["UnsafeFilledByExt"] == {".gdc": 24, ".res": 3}
    else:
        assert stats["UnsafeFilledByExt"] == {}
    # PreviewOnly 在待写入非空时于提交前返回，不生成 AddCoverageWarnings 文案；覆盖告警由
    # SelfTest.GodotStats / harness godot-runcopy-synthetic 的真实落盘副本断言。这里核对预览不新增排除告警。
    assert not any(w.startswith("已排除 ") for w in preview["warnings"]), (label, "不应有已排除已填告警")
    print(f"PASS {label}: total={total} excluded={excluded} excludedFilled={excluded_filled} "
          f"FilledTotal={stats['FilledTotal']} Written={stats['Written']} "
          f"skipped={stats['FilledTotal'] - stats['Written']} files={preview['FilesChanged']} "
          f"AllByExt={stats['AllByExt']} hashesUnchanged={preview['sampleHashesUnchanged']}")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--baseline-root", required=True)
    ap.add_argument("--logs-dir", required=True)
    args = ap.parse_args()
    for label in EXPECTED:
        check_one(label, args.baseline_root, args.logs_dir)
    print("ALL PASS: 3 份真实项目与历史基线、修复后只读预览统计一致。")


if __name__ == "__main__":
    main()
