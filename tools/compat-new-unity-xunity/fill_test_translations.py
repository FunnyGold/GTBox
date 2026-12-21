#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""给隔离副本的 Unity 项目补测试译文（只改 --project 指定的隔离项目 JSON）。

--only-xunity：只处理 xunity --import 回填的 xunity-auto|* 片段；
--prefix "【GT译】"：测试译文格式；--excluded "A,B"：这些原文标 Excluded=true（用于只走后端的命中验证）；
--only "A,B"：只补译指定原文（用于分阶段实验）。
"""
import argparse
import json


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--project", required=True)
    ap.add_argument("--prefix", default="【GT译】")
    ap.add_argument("--excluded", default="")
    ap.add_argument("--only", default="")
    ap.add_argument("--only-xunity", action="store_true")
    ap.add_argument("--real", action="store_true", help="改为真实中文短译文（测试字体）")
    args = ap.parse_args()
    real = {
        "Continue": "继续", "Credits": "制作人员", "Display Mode:": "显示模式：", "Full Window": "全屏窗口",
        "Gallery": "画廊", "High Scores": "高分榜", "New Game": "新游戏", "Quit": "退出", "v6d": "v6d",
    }
    excluded = {x for x in args.excluded.split(",") if x}
    only = {x for x in args.only.split(",") if x}
    with open(args.project, "r", encoding="utf-8-sig") as f:
        project = json.load(f)
    changed = []
    for s in project.get("Segments", []):
        if args.only_xunity and not str(s.get("File", "")).startswith("xunity|"):
            continue
        orig = s.get("Original", "")
        if not orig or (only and orig not in only):
            continue
        # 只处理短键或 only 指定的键
        if not only and len(orig) > 200:
            continue
        text = real.get(orig, args.prefix + orig) if args.real else args.prefix + orig
        s["Translated"] = text
        s["Excluded"] = orig in excluded
        s["Failed"] = False
        s["Error"] = ""
        changed.append({"Original": orig, "Translated": text, "Excluded": s["Excluded"]})
    with open(args.project, "w", encoding="utf-8") as f:
        json.dump(project, f, ensure_ascii=False, indent=2)
    print(json.dumps({"changed": len(changed), "segments": len(project.get("Segments", [])), "items": changed}, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
