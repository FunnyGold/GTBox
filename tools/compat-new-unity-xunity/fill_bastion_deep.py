#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Bastion-deep 真机复验：给隔离项目里新提取的警告富文本 + 菜单短 UI + 若干长句填【GT译】测试译文。

用法：python fill_bastion_deep.py --project <隔离项目.json>
只改 --project 指定的隔离项目；随后由 xunity --export auto 导出到隔离副本。
"""
import argparse
import json

SHORT = {"Continue", "Quit", "New Game", "High Scores", "Gallery", "Credits", "Display Mode:", "Full Window",
         "Start", "Save", "Submit", "Cancel", "Exit", "Skip", "Enter", "Reset", "Finish"}
LONG = {"The looming shape of the Bastion is finally in sight. Two brothers stand ready to unlock its many doors and unseal the mysteries of this forgotten place...",
        "Draw cards from your deck.", "All companions start with +1 <sprite=5>", "Kennel is immediately open",
        "Amiable composure. The force of personal conviction."}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--project", required=True)
    ap.add_argument("--prefix", default="【GT译】")
    args = ap.parse_args()
    with open(args.project, "r", encoding="utf-8-sig") as f:
        project = json.load(f)
    changed = []
    for s in project.get("Segments", []):
        o = s.get("Original", "")
        if "Attention!" in o:
            s["Translated"] = args.prefix + o          # 方案 A：前缀 + 原富文本原文（key 保持原样）
            s["Excluded"] = False
            changed.append(("WARNING", len(o), s["Translated"][:80]))
        elif o.strip() in SHORT or o in LONG:
            s["Translated"] = args.prefix + o
            s["Excluded"] = False
            changed.append(("TEXT", len(o), o[:60]))
    with open(args.project, "w", encoding="utf-8") as f:
        json.dump(project, f, ensure_ascii=False, indent=2)
    print(json.dumps({"changed": len(changed), "total": len(project.get("Segments", [])), "items": changed}, ensure_ascii=False, indent=1))


if __name__ == "__main__":
    main()
