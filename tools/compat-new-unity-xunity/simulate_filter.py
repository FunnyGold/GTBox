#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""在 Python 里预演 UnityAdapter 的过滤规则（与 C# 移植同规则），用于评估 Bastion assets/level* 噪声与召回。"""
import argparse
import collections
import json
import os
import re

UI_LABELS = {
    "new game", "new game+", "continue", "continue game", "load", "load game", "save", "save game", "save changes",
    "settings", "options", "quit", "exit", "quit game", "exit game", "back", "resume", "restart", "retry", "play",
    "start", "start game", "gallery", "scene gallery", "credits", "high scores", "leaderboard", "achievements",
    "tutorial", "help", "about", "main menu", "apply", "confirm", "submit", "cancel", "close", "yes", "no", "ok",
    "skip", "next", "previous", "enter", "return", "finish", "reset", "delete", "overwrite", "display mode",
    "full window", "fullscreen", "full screen", "windowed", "window mode", "master volume", "music volume",
    "sfx volume", "sound volume", "resolution", "language", "audio", "video", "graphics", "controls",
    "key bindings", "edit deck", "accept and continue", "end the adventure", "leave game", "return to title",
    "back to title", "back to menu", "game over",
}
# TMP / UGUI / Shader 属性与资源名常见词（Title Case 短资源名里出现 >=2 个属性词即视为材质/Shader 噪声）
PROPERTY_WORDS = set("""
scale bump face clip rect cull mode base layer color colors mask font fonts atlas normal map stencil id bevel clamp width
height offset offsetx offsety roundness dilate texture light angle weight bold italic outline softness softnessx
softnessy thickness uv speed rotation gradient presets sprite assets settings tmp style sheet default use alpha
perspective correction vertex coordinates char characters leading following linebreaking drop shadow material materials
reflection cubemap ratioa ratiob ratioc ratio glow underlay inner outer fallback mobile distance field antialiased ramp
tiling size spacing margins wrap autosize align lines page mesh hard sharp vertical horizontal horizontaloverflow
verticaloverflow overflow ellipsis richtext enablewordwrapping character width height raycasttarget padding blend
cmp src dst op zwrite ztest cull stencilcomp stencilop stencilreadmask stencilwritemask colorMask fillamount
fillcenter fillmethod fillorigin fillclockwises smoothspeed minvalue maxvalue whole offsetmin offsetmax anchoredposition
anchoredposition3d anchorsiz deltaSize pivot rotation localScale child ForceExpand ChildControl ChildSize Flexible
preferred min max spacing lineSpacing wordSpacing horizontalFit verticalFit fontStyle fontSize enableAutoSizing
""".split())
CONTROL_WORDS = set("""
text card deck image button buttons btn img icon label frame panel area source camera window view info score story hint
room actor result guest hand hover stack tile sliding handle fill act doors door work audit face title cost below
effect care task stats tempt daily menu buttons range knocks chats outfit music sound characters main buttons
background checkmark checkmark item items
""".split())
FONT_WORDS = set("libertationsans liberation sans packard antique chelsea festival lilly monofont monofonts regular bold italic".split())
CONTROL_PREFIX = {"text", "card", "deck", "image", "button", "buttons", "btn", "img", "icon", "label", "frame", "panel",
                  "area", "source", "camera", "window", "title", "cost", "below", "effect", "info", "score", "story",
                  "hint", "room", "actor", "result", "guest", "hand", "hover", "stack", "tile", "sliding", "handle",
                  "fill", "act", "door", "doors", "work", "audit", "menu", "menus", "face", "grinning", "smiling"}
FUNCTION_WORDS = set("""
a an the of to in on at by for from with and or but not no nor is are was were be been being am do does did have has
had will would can could should shall may might must you your yours i me my we our us he she it its they them their
this that these those there here as if than then so because when where who whom which what how why all any some more
most other such only own same too very just also into over under after before about against between through during
""".split())
TAG_RE = re.compile(r"<[^>\r\n]{1,120}>")
UI_TRAIL = " \t\r\n:：.…!！"


def norm_ui(s):
    t = s.strip().rstrip(":：.…!！?？ ")
    t = re.sub(r"\s+", " ", t).strip()
    return t.lower()


def is_ui(s):
    return norm_ui(s) in UI_LABELS


def strip_rich(s):
    return TAG_RE.sub(" ", s)


def looks_like_prose(s):
    if len(s) < 4 or "\ufffd" in s or "\x00" in s:
        return False
    cand = s
    if s.startswith("<"):
        cand = re.sub(r"[ \t]+", " ", strip_rich(s)).strip()
        if len(cand) < 4:
            return False
    if not (cand[0].isalpha() or cand[0] in "\"'["):
        return False
    prev = ""
    run = 0
    for c in cand:
        if c == prev:
            run += 1
            if run >= 4:
                return False
        else:
            run = 1
            prev = c
    letters = sum(c.isalpha() for c in cand)
    if letters < 3 or letters < len(cand) * 0.6:
        return False
    if sum(1 for c in cand if "\u3040" <= c <= "\u30ff" or "\u4e00" <= c <= "\u9fff") >= 2:
        return True
    words = [w for w in cand.split() if any(c.isalpha() for c in w)]
    if len(words) < 2:
        return False
    if not any(c in "aeiouAEIOU" for c in cand):
        return False
    return sum(c.isupper() for c in cand) <= letters * 0.6


def clean_word(w):
    return w.strip(".,;:!?()[]{}\"'…-–—").lower()


def looks_like_noise(s):
    if is_ui(s):
        return False
    if s.startswith(("UnityEngine.", "UnityEditor.", "Assets/", "Packages/", "Library/", "resources/", "m_", "TextMeshPro/")):
        return True
    if ".cs" in s and len(s) < 40:
        return True
    if "://" in s or "\\" in s:
        return True
    if s.endswith("/") or ", Assembly-" in s or " SDF" in s or " SDF " in s or "Atlas" in s or "Material" in s and len(s.split()) <= 6:
        return True
    if re.search(r"[a-z]\.[a-z]", s):
        return True
    if len(s) >= 32 and all(c in "0123456789abcdefABCDEF" for c in s):
        return True
    if re.search(r"\([^)]{1,4}\)", s):
        return True
    toks = s.split()
    if len(toks) >= 1:
        first = clean_word(toks[0])
        if re.match(r"^[A-Za-z]-", toks[0]):
            return True
        if first in CONTROL_PREFIX and len(toks) <= 6 and not is_ui(s):
            return True
        # 单字母词（I/A 除外，或末尾的单个字母编号）
        for w in toks[:-1]:
            if re.fullmatch(r"[B-HJ-Zb-hj-z]", w.strip(".,;:!?\"'()")):
                return True
        low = [clean_word(w) for w in toks]
        if len(low) >= 2 and all(lw in PROPERTY_WORDS or lw in CONTROL_WORDS or lw in FONT_WORDS for lw in low if lw):
            return True
        props = sum(1 for lw in low if lw in PROPERTY_WORDS)
        if props >= 2 and not s.rstrip().endswith((".", "!", "?", "…", ":", "：")):
            return True
    return False


def sentence_candidate(s):
    """level* 场景文本：自然语言短 UI/正文候选（不含信息量不足的裸标识符/对象名）。"""
    raw = s.strip()
    if len(raw) < 2 or len(raw) > 2000:
        return False
    if is_ui(raw):
        return True
    if any(x in raw for x in ("{0}", "{1}", "=>", "::", "://")):
        return False
    if raw.startswith("<") and ">" in raw:
        plain = strip_rich(raw)
        lines = [x.strip() for x in plain.splitlines() if x.strip()]
        joined = " ".join(lines)
        letters = sum(c.isalpha() for c in joined)
        return letters >= 16 and (len(lines) >= 2 or len(joined.split()) >= 4) and not looks_like_noise(raw)
    if "\n" in raw or "\r" in raw:
        lines = [x.strip() for x in raw.splitlines() if x.strip()]
        joined = " ".join(lines)
        letters = sum(c.isalpha() for c in joined)
        return letters >= 24 and len(lines) >= 2 and not looks_like_noise(raw)
    if not looks_like_prose(raw) or looks_like_noise(raw):
        return False
    words = raw.split()
    low = [clean_word(w) for w in words]
    has_func = any(lw in FUNCTION_WORDS for lw in low)
    ends_punct = raw.rstrip().endswith((".", "!", "?", "…", ":", "："))
    letters = sum(c.isalpha() for c in raw)
    if ends_punct and len(words) >= 3 and letters >= 12:
        return True
    if letters >= 20 and len(words) >= 4 and (has_func or ends_punct):
        return True
    if ends_punct and len(words) >= 2 and letters >= 20:
        return True
    # 普通散文（含函数词，足够长）
    if letters >= 28 and has_func and len(words) >= 5:
        return True
    return False


def scan(level_dir):
    uniq = {}
    for fn in sorted(os.listdir(level_dir)):
        if not re.fullmatch(r"level[0-9]+", fn):
            continue
        data = open(os.path.join(level_dir, fn), "rb").read()
        i = 0
        while i + 4 <= len(data):
            ln = int.from_bytes(data[i:i + 4], "little")
            if 4 <= ln <= 2000 and i + 4 + ln <= len(data):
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
    kept = [t for t in uniq if sentence_candidate(t)]
    return uniq, kept


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--data", required=True)
    ap.add_argument("--assets-json", required=True)
    ap.add_argument("--out", required=True)
    a = ap.parse_args()
    uniq, kept = scan(a.data)
    os.makedirs(a.out, exist_ok=True)
    segs = json.load(open(a.assets_json, encoding="utf-8-sig"))["Segments"]
    assets = list(dict.fromkeys(s["Original"] for s in segs if not s["File"].startswith("mono|") and not s["File"].startswith("xunity|")))
    asset_kept = []
    asset_drop = []
    for t in assets:
        if is_ui(t) or (looks_like_prose(t) and not looks_like_noise(t)):
            asset_kept.append(t)
        else:
            asset_drop.append(t)
    print("level unique", len(uniq), "kept", len(kept))
    print("assets unique", len(assets), "kept", len(asset_kept), "dropped", len(asset_drop))
    with open(os.path.join(a.out, "filter-sim.txt"), "w", encoding="utf-8") as f:
        f.write("=== level KEPT (%d) ===\n" % len(kept))
        for t in sorted(kept, key=lambda s: (len(s), s)):
            f.write(repr(t[:240]) + "\n")
        f.write("=== level DROPPED sample (%d total) ===\n" % (len(uniq) - len(kept)))
        for t in sorted(set(uniq) - set(kept), key=lambda s: (len(s), s)):
            f.write(repr(t[:160]) + "\n")
        f.write("=== assets KEPT (%d) ===\n" % len(asset_kept))
        for t in asset_kept:
            f.write(repr(t) + "\n")
        f.write("=== assets DROPPED (%d) ===\n" % len(asset_drop))
        for t in asset_drop:
            f.write(repr(t) + "\n")
    print("rich warning kept:", any("Attention!" in t for t in kept))
    print("menu labels kept:", [t for t in kept if norm_ui(t) in UI_LABELS][:20])
    print("--- assets kept ---")
    for t in asset_kept:
        print(repr(t))
    print("--- assets dropped count", len(asset_drop), "sample", asset_drop[:12])
