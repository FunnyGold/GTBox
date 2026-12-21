#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""只读统计隔离项目 JSON 里已填译文的扩展名分布（用于告警口径核对；不写项目）。"""
import collections
import glob
import json
import os
import sys


def ext_of(file_name):
    file_name = file_name or ""
    if file_name.startswith("pck|"):
        return os.path.splitext(file_name[4:])[1].lower() or "(无扩展名)"
    if file_name.startswith("i18n/"):
        return "i18n/*.json"
    return "非pck/i18n:" + (os.path.splitext(file_name)[1].lower() or "(无扩展名)")


def main():
    for data_dir in sys.argv[1:]:
        for f in glob.glob(os.path.join(data_dir, "projects", "*.project.json")):
            proj = json.load(open(f, encoding="utf-8-sig"))
            segs = proj.get("Segments") or []
            has = [s for s in segs if (s.get("Translated") or "").strip()]
            filled = [s for s in has if s.get("Original") != s.get("Translated")]
            same = [s for s in has if s.get("Original") == s.get("Translated")]
            print("==", os.path.basename(data_dir), os.path.basename(f))
            print("  total=%d DoneCount(HasTranslation)=%d filled(orig!=trans)=%d same=%d untranslated=%d" % (
                len(segs), len(has), len(filled), len(same), len(segs) - len(has)))
            c = collections.Counter(ext_of(s.get("File")) for s in filled)
            print("  filled by ext:", dict(c.most_common(20)))
            k = collections.Counter(s.get("Kind") for s in filled)
            print("  filled by kind:", dict(k.most_common(10)))
            unsafe = [s for s in filled if ext_of(s.get("File")) not in (".json", ".csv", ".txt", ".tsv", ".po", ".pot", "i18n/*.json")]
            ku = collections.Counter((ext_of(s.get("File")), s.get("Kind")) for s in unsafe)
            print("  non-safe filled by (ext,kind):", dict(ku.most_common(15)))
            # 安全扩展名里 Kind=other（键名）数量
            safe = [s for s in filled if ext_of(s.get("File")) in (".json", ".csv", ".txt", ".tsv", ".po", ".pot")]
            print("  safe filled=%d, of which kind=other:%d, kind!=other:%d" % (
                len(safe), sum(1 for s in safe if s.get("Kind") == "other"),
                sum(1 for s in safe if s.get("Kind") != "other")))
            cg = collections.Counter((ext_of(s.get("File")), s.get("Kind")) for s in safe)
            print("  safe filled by (ext,kind):", dict(cg.most_common(15)))


if __name__ == "__main__":
    main()
