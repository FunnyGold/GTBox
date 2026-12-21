#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""task-110：在 **1.87.26 转义修复后的 GTBox.txt + 全新隔离 LocalLow** 条件下重测警告页关键 XUnity 配置项。

每个变体只改隔离副本 bastion-r4 的 AutoTranslatorConfig.ini，通过 run_with_fresh_locallow.py 用全新玩家设置启动到警告页（不启动后端），
OCR 统计中文标记数：基线=标题1+Quit1+Continue1=3；若正文5句也替换则明显 >3。结束恢复基线配置。
"""
import json
import os
import re
import subprocess
import sys

REPO = r"E:\Downloads\DeepSeek\GTBox"
ISO = r"E:\Downloads\DeepSeek\gtbox-compat-20261221\new-unity-xunity"
GAME = os.path.join(ISO, "bastion-r4")
DATA = os.path.join(ISO, "data-bastion-r4")
OUT = os.path.join(ISO, "evidence", "r4")
CFG = os.path.join(GAME, "BepInEx", "config", "AutoTranslatorConfig.ini")
TOOLS = os.path.join(REPO, "tools", "compat-new-unity-xunity")


def set_ini(lines, section, key, value):
    out, sec, done = [], None, False
    for line in lines:
        s = line.strip()
        if s.startswith("[") and s.endswith("]"):
            if sec == section and not done:
                out.append(f"{key}={value}"); done = True
            sec = s[1:-1].strip(); out.append(line); continue
        if sec == section and s.split("=", 1)[0].strip() == key:
            out.append(f"{key}={value}"); done = True; continue
        out.append(line)
    if not done:
        out.append(f"[{section}]" if sec != section else f"{key}={value}")
    return out


def main():
    base = open(CFG, "r", encoding="utf-8-sig").read().splitlines()
    if not os.path.exists(os.path.join(OUT, "AutoTranslatorConfig.r4-baseline.ini")):
        open(os.path.join(OUT, "AutoTranslatorConfig.r4-baseline.ini"), "w", encoding="utf-8").write("\n".join(base) + "\n")
    variants = [
        ("f0-baseline-fixedtable", {}, None),
        ("f1-Max600", {("Behaviour", "MaxCharactersPerTranslation"): "600"}, None),
        ("f2-HandleRichTextFalse-Max600", {("Behaviour", "HandleRichText"): "False", ("Behaviour", "MaxCharactersPerTranslation"): "600"}, None),
        ("f3-ForceMonoModHooks", {("Behaviour", "ForceMonoModHooks"): "True"}, None),
        ("f4-AltU", {}, "10:key:alt+u;11:key:alt+u"),
        ("f5-GeneratePartialTranslations", {("Behaviour", "GeneratePartialTranslations"): "True"}, None),
        ("f6-IgnoreVirtualTextSetter", {("Behaviour", "IgnoreVirtualTextSetterCallingRules"): "True"}, None),
        ("f7-DisableTMP_ScrollIn", {("Behaviour", "DisableTextMeshProScrollInEffects"): "True"}, None),
    ]
    only = {x.strip() for x in sys.argv[1:] if x.strip()}
    res = []
    for name, changes, actions in variants:
        if only and name not in only:
            continue
        lines = list(base)
        for (sec, key), val in changes.items():
            lines = set_ini(lines, sec, key, val)
        open(CFG, "w", encoding="utf-8", newline="\n").write("\n".join(lines) + "\n")
        vout = os.path.join(OUT, "cfg-" + name)
        os.makedirs(vout, exist_ok=True)
        cmd = [sys.executable, "-W", "ignore", os.path.join(TOOLS, "run_with_fresh_locallow.py"),
               "--backup", os.path.join(OUT, "backup-" + name), "--fresh", os.path.join(OUT, "fresh-" + name), "--",
               sys.executable, "-W", "ignore", os.path.join(TOOLS, "run_e2e.py"), "--no-server", "--game", GAME, "--data", DATA,
               "--out", vout, "--port", "18821", "--times", "8,12", "--close-at-end", "--wait-after-close", "5"]
        if actions:
            cmd += ["--actions", actions]
        r = subprocess.run(cmd, cwd=TOOLS, capture_output=True, timeout=90)
        rec = {"variant": name, "changes": {f"{s}.{k}": v for (s, k), v in changes.items()}, "actions": actions, "rc": r.returncode}
        try:
            s = json.load(open(os.path.join(vout, "summary.json"), encoding="utf-8"))
            ev = [e for e in s["events"] if e.get("target")][-1]
            rec["en"] = ev.get("ocr_en", {}).get("text", ""); rec["zh"] = ev.get("ocr_zh", {}).get("text", "")
            rec["gt_zh"] = rec["zh"].count("GT"); rec["gt_en"] = rec["en"].count("GT")
            rec["title_marked"] = bool(re.search(r"GT[^A-Za-z]{0,8}Attention", rec["zh"]) or "Attention!" in rec["en"])
            rec["body_marked"] = rec["gt_zh"] > 4 or rec["gt_en"] > 1
            rec["en_has_body_english"] = "This game is intended" in rec["en"]
            rec["close"] = s.get("afterClose")
        except Exception as e:
            rec["error"] = repr(e)
        res.append(rec)
        print("VARIANT", name, "rc", rec.get("rc"), "gt_zh", rec.get("gt_zh"), "body_marked", rec.get("body_marked"), "title_marked", rec.get("title_marked"), flush=True)
        print("  EN:", (rec.get("en") or "")[:260], flush=True)
        print("  ZH:", (rec.get("zh") or "")[:260], flush=True)
        json.dump(res, open(os.path.join(OUT, "config-retest-fixed.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    open(CFG, "w", encoding="utf-8", newline="\n").write("\n".join(base) + "\n")
    print("RETEST_DONE", len(res))


if __name__ == "__main__":
    main()
