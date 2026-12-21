#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""task-103 Bastion-r3：给静态菜单/警告、New Game 运行期回填的富文本对白/状态 key 与对白片段填【GT译】测试译文。

只改 --project 指定的隔离项目。写入后由修复后的 `xunity --export auto` 导出（key/value 内 '=' 写为 '\\='）。
"""
import argparse
import json

SHORT = {"Continue", "Quit", "New Game", "High Scores", "Gallery", "Credits", "Display Mode:", "Full Window",
         "Start", "Save", "Submit", "Cancel", "Exit", "Skip", "Enter", "Reset", "Finish"}
LONG = {"The looming shape of the Bastion is finally in sight. Two brothers stand ready to unlock its many doors and unseal the mysteries of this forgotten place...",
        "Draw cards from your deck.", "All companions start with +1 <sprite=5>", "Kennel is immediately open",
        "Amiable composure. The force of personal conviction."}
WARNING_FRAGMENTS = ["Attention!", "This game is intended FOR ADULTS ONLY!",
                     "You must be over the age of 18 to continue past this point.",
                     "It contains a broad range of sexual scenarios, but is primarily focused on voyeurism and NTR.",
                     "The sexual encounter scenes are avoidable and can be skipped.",
                     "All characters are fictional and are over 18 years of age."]
DIALOGUE_FRAGMENTS = ["Ben:", "Oh. Well, there it is."]
COMBINED = "<color=#B67844>Ben:</color> Oh. Well, there it is. "


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--project", required=True)
    ap.add_argument("--prefix", default="【GT译】")
    args = ap.parse_args()
    pfx = args.prefix
    with open(args.project, "r", encoding="utf-8-sig") as f:
        project = json.load(f)
    segs = project.get("Segments", [])
    changed = []

    def set_tr(s, tr):
        s["Translated"] = tr
        s["Excluded"] = False
        s["Failed"] = False
        s["Error"] = ""
        changed.append(s.get("Original", "")[:60])

    existing = set()
    for s in segs:
        o = s.get("Original", "")
        existing.add(o)
        if "Attention!" in o:
            # 前缀 + 原富文本原文（保留标签/换行；key 与提取原文一致）
            set_tr(s, pfx + o)
        elif o.strip() in SHORT or o in LONG:
            set_tr(s, pfx + o)
        elif o == COMBINED:
            # 保留颜色标签与末尾空格；说话人与对白各加测试标记
            set_tr(s, "<color=#B67844>" + pfx + "Ben:</color> " + pfx + "Oh. Well, there it is. ")
        elif o.strip() == "v6d":
            set_tr(s, pfx + o)
        elif o.startswith("<sprite=31> x 0"):
            set_tr(s, pfx + o)
    # 运行期 XUnity 向后端请求的是对白片段（Ben: / Oh. Well, there it is.）；补成独立片段以验证静态片段命中
    for frag in WARNING_FRAGMENTS + DIALOGUE_FRAGMENTS:
        if frag in existing:
            for s in segs:
                if s.get("Original") == frag:
                    set_tr(s, pfx + frag)
            continue
        segs.append({"Id": "xunity-manual|" + frag[:24], "File": "xunity|manual-fragments", "Locator": "manual",
                     "Original": frag, "Translated": pfx + frag, "Kind": "message", "Speaker": "",
                     "Excluded": False, "Failed": False, "Error": ""})
        changed.append("ADD:" + frag[:50])
        existing.add(frag)
    project["Segments"] = segs
    with open(args.project, "w", encoding="utf-8") as f:
        json.dump(project, f, ensure_ascii=False, indent=2)
    print(json.dumps({"total": len(segs), "translated": sum(1 for s in segs if s.get("Translated")), "changed": len(changed)}, ensure_ascii=False))


if __name__ == "__main__":
    main()
