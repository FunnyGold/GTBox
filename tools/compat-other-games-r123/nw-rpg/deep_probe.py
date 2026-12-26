# -*- coding: utf-8 -*-
"""Deeper, per-sample noise/language/overlap probe for the three r123 NW.js projects.
Read-only; emits one JSON to argv[2] and prints a compact text summary.
"""
import collections
import json
import re
import sys

CJK = re.compile(r"[\u3400-\u4dbf\u4e00-\u9fff\uf900-\ufaff]")
KANA = re.compile(r"[\u3040-\u30ff\u31f0-\u31ff]")
LATIN = re.compile(r"[A-Za-z]")
PIPE = re.compile(r"\|")
IF_V = re.compile(r"\bif\s*\(|\bv\[\d+\]")
COLOR_TAG = re.compile(r"\\[Cc]\[\d+\]")
STRICT_SCRIPT = re.compile(
    r"(=>|\b(?:function|var|const|let|return|new|typeof|Math\.|window\.|document\.|\$game|\$data|\$this)\b|"
    r"\bif\s*\(|\bfor\s*\(|\bwhile\s*\()"
)


def norm(s):
    return re.sub(r"\s+", " ", s or "").strip()


def load(gid, ev):
    p = ev + "\\" + gid + "-analysis.json"
    with open(p, encoding="utf-8-sig") as f:
        return json.load(f)


def main():
    work, ev, out = sys.argv[1], sys.argv[2], sys.argv[3]
    projects = {}
    for gid, fn in (("seedmaster", "www"), ("kingdom", ""), ("cavesntr", "")):
        base = work + "\\copies\\" + gid
        path = base + "\\" + gid + ".zh-CN.gtbproj"
        with open(path, encoding="utf-8-sig") as f:
            d = json.load(f)
        projects[gid] = d["Segments"]

    res = {}

    # ---------------- Seedmaster (already-Chinese localization) ----------------
    s = projects["seedmaster"]
    choices = [x for x in s if x["Kind"] == "choice"]
    sm_tech_choices = [x for x in choices if PIPE.search(x["Original"]) or IF_V.search(x["Original"]) or "===" in x["Original"]]
    names = [x for x in s if x["Kind"] == "name"]
    kana_names = [x for x in names if KANA.search(x["Original"])]
    kana_desc = [x for x in s if x["Kind"] == "description" and KANA.search(x["Original"])]
    kana_msg = [x for x in s if x["Kind"] == "message" and KANA.search(x["Original"])]
    ascii_names = [x for x in names if x["Original"].isascii() and re.search(r"[A-Za-z]", x["Original"])]
    # likely untranslated English messages: ascii + >=2 words and no CJK
    ascii_msg = [x for x in s if x["Kind"] == "message" and x["Original"].isascii() and len(re.findall(r"[A-Za-z]+", x["Original"])) >= 2]
    # messages that still look like developer commands (pipe / equals / test)
    sm_code_like_msgs = [x for x in s if x["Kind"] == "message" and (PIPE.search(x["Original"]) or IF_V.search(x["Original"]))]
    res["seedmaster"] = {
        "choices_total": len(choices),
        "choices_technical_pipe_or_if": len(sm_tech_choices),
        "choices_technical_examples": [{"file": x["File"], "locator": x["Locator"], "text": x["Original"][:100]} for x in sm_tech_choices[:18]],
        "choices_text_examples": [{"file": x["File"], "text": x["Original"][:80]} for x in choices if x not in sm_tech_choices][:15],
        "names_total": len(names), "names_with_kana": len(kana_names),
        "names_with_kana_by_file": collections.Counter(x["File"] for x in kana_names).most_common(8),
        "names_with_kana_examples": [{"file": x["File"], "text": x["Original"][:80]} for x in kana_names[:25]],
        "names_ascii_total": len(ascii_names),
        "names_ascii_examples": [{"file": x["File"], "text": x["Original"][:80]} for x in ascii_names[:20]],
        "names_technical_pipe_or_if": sum(1 for x in names if PIPE.search(x["Original"]) or IF_V.search(x["Original"])),
        "descriptions_total": len([x for x in s if x["Kind"] == "description"]),
        "descriptions_with_kana": len(kana_desc),
        "descriptions_with_kana_by_file": collections.Counter(x["File"] for x in kana_desc).most_common(8),
        "descriptions_with_kana_examples": [{"file": x["File"], "text": x["Original"][:110].replace("\n", "\\n")} for x in kana_desc[:16]],
        "messages_with_kana": len(kana_msg),
        "messages_with_kana_examples": [{"file": x["File"], "locator": x["Locator"], "text": x["Original"][:100].replace("\n", "\\n")} for x in kana_msg[:15]],
        "messages_ascii_multiword": len(ascii_msg),
        "messages_ascii_multiword_examples": [{"file": x["File"], "text": x["Original"][:90]} for x in ascii_msg[:20]],
        "messages_code_like": len(sm_code_like_msgs),
        "messages_code_like_examples": [{"file": x["File"], "text": x["Original"][:90]} for x in sm_code_like_msgs[:10]],
        "short_entries_le2": [x["Original"] for x in s if len(x["Original"]) <= 2][:40],
    }

    # ---------------- Caves NTR (English, dev placeholders) ----------------
    c = projects["cavesntr"]
    c_msgs = [x for x in c if x["Kind"] == "message"]
    c_common = [x for x in c_msgs if x["File"].endswith("CommonEvents.json")]
    c_placeholder_rx = re.compile(r"this is event|its pass event|sex event is going|coruption|corruption|placeholder|\btest\b|todo", re.I)
    c_placeholder = [x for x in c_msgs if c_placeholder_rx.search(x["Original"])]
    c_all_lower = [x for x in c_msgs if re.fullmatch(r"[a-z0-9 _\-+.,:/!?']+", x["Original"]) and LATIN.search(x["Original"])]
    c_non_common = [x for x in c_msgs if not x["File"].endswith("CommonEvents.json")]
    c_names = [x for x in c if x["Kind"] == "name"]
    c_choices = [x for x in c if x["Kind"] == "choice"]
    res["cavesntr"] = {
        "messages_total": len(c_msgs), "messages_common": len(c_common), "messages_non_common": len(c_non_common),
        "placeholder_rx_count": len(c_placeholder),
        "placeholder_examples": [{"file": x["File"], "locator": x["Locator"], "text": x["Original"][:110]} for x in c_placeholder[:30]],
        "all_lowercase_messages": len(c_all_lower),
        "all_lowercase_examples": [{"file": x["File"], "locator": x["Locator"], "text": x["Original"][:110]} for x in c_all_lower[:35]],
        "common_first_40": [x["Original"][:90].replace("\n", "\\n") for x in c_common[:40]],
        "non_common_message_examples": [{"file": x["File"], "text": x["Original"][:110].replace("\n", "\\n")} for x in c_non_common[:12]],
        "names_total": len(c_names), "names_by_file": collections.Counter(x["File"] for x in c_names).most_common(10),
        "names_examples": [{"file": x["File"], "text": x["Original"][:80]} for x in c_names[:30]],
        "names_technical_pipe_or_if": sum(1 for x in c_names if PIPE.search(x["Original"]) or IF_V.search(x["Original"])),
        "choices_technical_pipe_or_if": sum(1 for x in c_choices if PIPE.search(x["Original"]) or IF_V.search(x["Original"])),
        "strict_script_all_kinds": [{"file": x["File"], "kind": x["Kind"], "text": x["Original"][:110]} for x in c if STRICT_SCRIPT.search(x["Original"])][:20],
        "strict_script_count": sum(1 for x in c if STRICT_SCRIPT.search(x["Original"])),
        "kana_entries": [{"file": x["File"], "kind": x["Kind"], "text": x["Original"][:110]} for x in c if KANA.search(x["Original"])],
        "description_examples_15": [{"file": x["File"], "text": x["Original"][:110].replace("\n", "\\n")} for x in c if x["Kind"] == "description"][:15],
    }

    # ---------------- Kingdom of Collars (English with Japanese dev labels) ----------------
    k = projects["kingdom"]
    k_msgs = [x for x in k if x["Kind"] == "message"]
    k_cjk = [x for x in k if CJK.search(x["Original"])]
    k_kana = [x for x in k if KANA.search(x["Original"])]
    k_kana_msgs = [x for x in k if x["Kind"] == "message" and KANA.search(x["Original"])]
    k_kana_desc = [x for x in k if x["Kind"] == "description" and KANA.search(x["Original"])]
    k_strict_script = [x for x in k if STRICT_SCRIPT.search(x["Original"])]
    k_names = [x for x in k if x["Kind"] == "name"]
    k_choices = [x for x in k if x["Kind"] == "choice"]
    res["kingdom"] = {
        "messages_total": len(k_msgs),
        "strict_script_count": len(k_strict_script),
        "strict_script_examples": [{"file": x["File"], "kind": x["Kind"], "text": x["Original"][:130].replace("\n", "\\n")} for x in k_strict_script[:25]],
        "cjk_by_file": collections.Counter(x["File"] for x in k_cjk).most_common(12),
        "cjk_by_kind": dict(collections.Counter(x["Kind"] for x in k_cjk)),
        "kana_by_kind": dict(collections.Counter(x["Kind"] for x in k_kana)),
        "kana_message_examples": [{"file": x["File"], "locator": x["Locator"], "text": x["Original"][:120]} for x in k_kana_msgs],
        "kana_description_examples": [{"file": x["File"], "text": x["Original"][:100].replace("\n", "\\n")} for x in k_kana_desc[:10]],
        "cjk_non_name_examples": [{"file": x["File"], "kind": x["Kind"], "text": x["Original"][:100]} for x in k_cjk if x["Kind"] != "name"][:15],
        "names_cjk_in_which_files": collections.Counter(x["File"] for x in k_names if CJK.search(x["Original"])).most_common(8),
        "names_technical_pipe_or_if": sum(1 for x in k_names if PIPE.search(x["Original"]) or IF_V.search(x["Original"])),
        "choices_technical_pipe_or_if": sum(1 for x in k_choices if PIPE.search(x["Original"]) or IF_V.search(x["Original"])),
    }

    # ---------------- Cross-game duplicate overlap (post-dedup unique originals) ----------------
    sets = {g: {norm(x["Original"]) for x in v if norm(x["Original"])} for g, v in projects.items()}
    overlap = {}
    for a, b in (("kingdom", "cavesntr"), ("kingdom", "seedmaster"), ("cavesntr", "seedmaster")):
        inter = sets[a] & sets[b]
        overlap[a + "__" + b] = {
            "count": len(inter),
            "examples": sorted(inter, key=lambda t: (len(t), t))[:50],
        }
    all3 = sets["kingdom"] & sets["cavesntr"] & sets["seedmaster"]
    overlap["all_three"] = {"count": len(all3), "examples": sorted(all3, key=lambda t: (len(t), t))[:50]}
    # Kinds of overlapping strings for kingdom/cavesntr
    idx_a = {}
    for x in projects["kingdom"]:
        idx_a.setdefault(norm(x["Original"]), []).append(x["Kind"])
    idx_b = {}
    for x in projects["cavesntr"]:
        idx_b.setdefault(norm(x["Original"]), []).append(x["Kind"])
    inter_kc = sets["kingdom"] & sets["cavesntr"]
    kc_kinds = collections.Counter()
    for t in inter_kc:
        kc_kinds[(idx_a[t][0], idx_b[t][0])] += 1
    overlap["kingdom__cavesntr"]["kind_pairs"] = [{"kinds": list(k), "count": v} for k, v in kc_kinds.most_common()]
    overlap["unique_normalized_counts"] = {g: len(v) for g, v in sets.items()}
    res["overlap"] = overlap

    with open(out, "w", encoding="utf-8") as f:
        json.dump(res, f, ensure_ascii=False, indent=1)

    def head(gid, keys):
        print("=" * 18, gid, "=" * 18)
        r = res[gid]
        for kk in keys:
            v = r[kk]
            if isinstance(v, list):
                print(kk, ":", len(v))
                for e in v[:12]:
                    if isinstance(e, (str, tuple)):
                        print("   ", e)
                    else:
                        print("   ", e.get("file", "") + " [" + str(e.get("kind", e.get("locator", ""))) + "] " + e.get("text", ""))
            else:
                print(kk, ":", v)

    head("seedmaster", ["choices_total", "choices_technical_pipe_or_if", "choices_technical_examples", "names_total", "names_with_kana", "names_with_kana_by_file", "names_with_kana_examples", "names_ascii_total", "names_ascii_examples", "descriptions_total", "descriptions_with_kana", "descriptions_with_kana_by_file", "descriptions_with_kana_examples", "messages_with_kana", "messages_with_kana_examples", "messages_ascii_multiword", "messages_ascii_multiword_examples", "messages_code_like", "messages_code_like_examples"])
    head("cavesntr", ["messages_total", "messages_common", "messages_non_common", "placeholder_rx_count", "placeholder_examples", "all_lowercase_messages", "all_lowercase_examples", "common_first_40", "non_common_message_examples", "names_total", "names_by_file", "names_examples", "strict_script_count", "strict_script_all_kinds", "kana_entries"])
    head("kingdom", ["messages_total", "strict_script_count", "strict_script_examples", "cjk_by_kind", "kana_by_kind", "cjk_by_file", "kana_message_examples", "kana_description_examples", "cjk_non_name_examples", "names_cjk_in_which_files"])
    print("=" * 18, "overlap", "=" * 18)
    for kk, v in overlap.items():
        print(kk, ":", v if not isinstance(v, dict) else (str(v.get("count")) + " " + str(v.get("examples", []))[:650] + " " + str(v.get("kind_pairs", ""))[:300]))


if __name__ == "__main__":
    main()
