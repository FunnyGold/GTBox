#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""读取 Bastion 的 level* 长度前缀字符串（只读原型），按候选规则分类并输出清单，供 UnityAdapter 改造做依据。"""
import argparse
import collections
import json
import os
import re

UI_WORDS = {
    "continue", "quit", "exit", "gallery", "credits", "new game", "high scores", "display mode", "full window",
    "settings", "options", "start", "play", "new game", "load", "save", "resume", "back", "cancel", "submit",
    "finish", "reset", "apply", "confirm", "close", "yes", "no", "skip", "enter", "return", "retry",
    "tutorial", "achievements", "leaderboard", "language", "audio", "video", "graphics", "controls",
    "volume", "fullscreen", "windowed", "main menu", "scene gallery", "credits", "exit", "main menu",
    "start game", "load game", "continue game", "quit game", "new", "delete", "overwrite", "help",
}
TAG_RE = re.compile(r"</?(?:color|size|b|i|u|s|sup|sub|font|material|quad|sprite|indent|align|line-height|link|mark|space|voffset|width|page|style|gradient|pos|alpha|nobr|noparse|u)[^>]*>", re.IGNORECASE)
TECH = re.compile(r"^(?:m_|_)")
NOISE_WORDS = set("""color colours outline bevel bump face dilate softness stencil comparison operation read write mask cull blend zwrite ztest lighting material texture atlas gradient presets sprite sheet style weight bold italic normal map specular glossiness metallic occlusion parallax shader rates scale width height offset speed rotation uv rect clip coordinates mask softness x y z w master volume volume pitch lowpass highpass reverb audio mixer font fallback shadow drop outer inner thin thick fill amount""".split())


def is_prose_like(t):
    if len(t) < 4 or "\ufffd" in t or "\x00" in t:
        return False
    if not (t[0].isalpha() or t[0] in "\"'["):
        return False
    prev = ""
    run = 0
    for c in t:
        if c == prev:
            run += 1
            if run >= 4:
                return False
        else:
            run = 1
            prev = c
    letters = sum(c.isalpha() for c in t)
    if letters < 3 or letters < len(t) * 0.6:
        return False
    if sum(1 for c in t if "\u3040" <= c <= "\u30ff" or "\u4e00" <= c <= "\u9fff") >= 2:
        return True
    words = [w for w in t.split(" ") if any(c.isalpha() for c in w)]
    if len(words) < 2:
        return False
    if not any(c in "aeiouAEIOU" for c in t):
        return False
    return sum(c.isupper() for c in t) <= letters * 0.6


def unity_noise(s):
    if s.startswith(("UnityEngine.", "UnityEditor.", "Assets/", "Packages/", "Library/", "resources/", "m_")):
        return True
    if ".cs" in s and len(s) < 40:
        return True
    if "://" in s or "\\" in s:
        return True
    if len(s) >= 32 and all(c in "0123456789abcdefABCDEF" for c in s):
        return True
    if not any(c.isspace() for c in s):
        if all(c.isupper() or c.isdigit() or c == "_" for c in s):
            return True
        letters = sum(c.isalpha() for c in s)
        upper = sum(c.isupper() for c in s)
        if letters >= 4 and upper >= 2 and len(s) <= 24 and letters == len(s):
            return True
        if "_" in s:
            return True
    return False


def strip_rich(t):
    return TAG_RE.sub("", t)


def candidate(s):
    """原型候选：返回类别或 None。"""
    raw = s.strip()
    if len(raw) < 2:
        return None
    if "<" in raw and ">" in raw:
        plain = strip_rich(raw)
        plain = re.sub(r"<[^>]+>", "", plain)
        # 富文本 TMP 正文：标签剥离后仍需多行/多词自然语言
        lines = [x.strip() for x in plain.splitlines() if x.strip()]
        if len(lines) >= 2 and len(" ".join(lines)) >= 20:
            return "rich-multiline"
        if len(lines) == 1 and len(lines[0]) >= 20 and len(lines[0].split()) >= 4:
            return "rich-line"
        return None
    if UI_WORDS and s.strip().lower() in UI_WORDS:
        return "ui-word"
    if any(c in s for c in "\r\n"):
        plain = s
        lines = [x.strip() for x in plain.splitlines() if x.strip()]
        if " ".join(lines) and len(" ".join(lines)) >= 24 and sum(c.isalpha() for c in " ".join(lines)) >= len(" ".join(lines)) * 0.55:
            if not any(x in plain for x in ("{0}", "{1}", "=>", "::", "://")):
                return "multiline"
    if is_prose_like(s) and not unity_noise(s):
        # Title-case 多词资源属性过滤
        ws = [w.strip(":-!?.,'") for w in s.split()]
        if 1 <= len(ws) <= 4 and all(w and w[0].isupper() for w in ws) and not s.endswith((".", "!", "?", "…")):
            low = {w.lower() for w in ws}
            if low & NOISE_WORDS or any("SDF" in w or "Atlas" in w or "Material" in w for w in ws):
                return None
            return "title-short"
        return "prose"
    return None


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--data", required=True)
    ap.add_argument("--out", required=True)
    args = ap.parse_args()
    uniq = {}
    for fn in sorted(os.listdir(args.data)):
        if not re.fullmatch(r"level[0-9]+", fn):
            continue
        data = open(os.path.join(args.data, fn), "rb").read()
        i = 0
        while i + 4 <= len(data):
            ln = int.from_bytes(data[i:i + 4], "little")
            if 4 <= ln <= 600 and i + 4 + ln <= len(data):
                try:
                    t = data[i + 4:i + 4 + ln].decode("utf-8", "strict")
                except UnicodeDecodeError:
                    i += 1
                    continue
                if "\x00" not in t and sum(c.isalpha() for c in t) >= 2:
                    uniq.setdefault(t, (fn, i))
                    i += 4 + ln
                    continue
            i += 1
    os.makedirs(args.out, exist_ok=True)
    cats = collections.defaultdict(list)
    old_pass = []
    for t in uniq:
        if is_prose_like(t) and not unity_noise(t):
            old_pass.append(t)
        c = candidate(t)
        if c:
            cats[c].append(t)
    with open(os.path.join(args.out, "level-candidates.json"), "w", encoding="utf-8") as f:
        json.dump({"unique": len(uniq), "old_pass": old_pass, "cats": {k: sorted(v) for k, v in cats.items()}}, f, ensure_ascii=False, indent=1)
    print("unique", len(uniq), "old_pass", len(old_pass), "new_candidates", sum(len(v) for v in cats.values()))
    for k, v in cats.items():
        print("CAT", k, len(v))
    print("--- old_pass samples (all if <=80) ---")
    for t in sorted(old_pass, key=lambda x: (len(x), x))[:80]:
        print("OLD", repr(t[:160]))
    print("--- title-short (all) ---")
    for t in sorted(cats.get("title-short", []), key=lambda x: (len(x), x))[:160]:
        print("TITLE", repr(t))
    print("--- ui-word (all) ---")
    print("UI", sorted(cats.get("ui-word", [])))
    print("--- rich samples ---")
    for t in cats.get("rich-multiline", []) + cats.get("rich-line", []):
        print("RICH", repr(t[:200]))
    print("--- prose samples (first 40 by length) ---")
    for t in sorted(cats.get("prose", []), key=lambda x: (len(x), x))[:40]:
        print("PROSE", repr(t[:160]))


if __name__ == "__main__":
    main()
