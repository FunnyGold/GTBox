# -*- coding: utf-8 -*-
"""Read-only GTBox project analyzer for r123 new-game NW.js (MV/MZ) samples.

Usage: python analyze_project.py <project.zh-CN.gtbproj> <out.json>
Writes only the requested out.json; never touches the game or GTBox data dir.
"""
import collections
import json
import re
import sys

CJK = re.compile(r"[\u3400-\u4dbf\u4e00-\u9fff\uf900-\ufaff]")
KANA = re.compile(r"[\u3040-\u30ff\u31f0-\u31ff]")
HANGUL = re.compile(r"[\uac00-\ud7af\u1100-\u11ff]")
LATIN = re.compile(r"[A-Za-z]")
PERCENT_PH = re.compile(r"%\d+")
ESC_MARKUP = re.compile(r"\\[A-Za-z]+\[[^\]]*\]")
ESC_CTRL = re.compile(r"\\[.|!|>|<|^|\\|{|}]")
HTML_TAG = re.compile(r"</?[A-Za-z][^>]*>")
TEMPLATE_VAR = re.compile(r"\$\{|#\{|%\{")
SCRIPT_LIKE = re.compile(
    r"(=>|\b(?:var|let|const|function|return|new)\s+[A-Za-z_$]|\b(?:window|document|process)\.|require\s*\(|\)\s*;|\)\s*\{)"
)
DIGITS_PUNCT_ONLY = re.compile(r"^[\W\d_]+$", re.UNICODE)


def short(s, n=140):
    if s is None:
        return ""
    s = s.replace("\r", "\\r").replace("\n", "\\n").replace("\t", "\\t")
    return s[:n]


def main():
    src, dst = sys.argv[1], sys.argv[2]
    with open(src, "r", encoding="utf-8") as f:
        d = json.load(f)
    segs = d.get("Segments") or []
    total = len(segs)
    kinds = collections.Counter()
    kind_lang = collections.defaultdict(collections.Counter)
    files = collections.Counter()
    lengths = collections.Counter()
    len_total = 0
    max_len = 0
    max_example = None
    newline_entries = 0

    translated = excluded = failed = 0
    lang = collections.Counter()
    indicators = {k: [] for k in (
        "percent_placeholder", "esc_markup", "esc_ctrl", "html_tag", "template_var",
        "script_like", "digits_punct_only", "empty", "whitespace_only",
    )}
    indicator_counts = collections.Counter()

    groups = collections.defaultdict(list)
    norm_groups = collections.defaultdict(list)
    samples = collections.defaultdict(list)
    cjk_examples = []
    desc_examples = []
    name_examples = []
    longest = []

    for i, s in enumerate(segs):
        o = s.get("Original") or ""
        k = s.get("Kind") or "(none)"
        fi = s.get("File") or "(none)"
        kinds[k] += 1
        files[fi] += 1
        if s.get("Translated"):
            translated += 1
        if s.get("Excluded"):
            excluded += 1
        if s.get("Failed"):
            failed += 1

        n = len(o)
        len_total += n
        if n > max_len:
            max_len, max_example = n, {"index": i, "file": fi, "kind": k, "text": short(o, 300)}
        if n <= 2:
            lengths["<=2"] += 1
        elif n <= 10:
            lengths["3-10"] += 1
        elif n <= 30:
            lengths["11-30"] += 1
        elif n <= 100:
            lengths["31-100"] += 1
        elif n <= 300:
            lengths["101-300"] += 1
        else:
            lengths[">300"] += 1
        if "\n" in o:
            newline_entries += 1

        has_cjk = bool(CJK.search(o))
        has_kana = bool(KANA.search(o))
        has_hangul = bool(HANGUL.search(o))
        has_latin = bool(LATIN.search(o))
        if has_cjk:
            lang["has_cjk"] += 1
            kind_lang[k]["has_cjk"] += 1
        if has_kana:
            lang["has_kana"] += 1
            kind_lang[k]["has_kana"] += 1
        if has_hangul:
            lang["has_hangul"] += 1
        if has_latin:
            lang["has_latin"] += 1
            kind_lang[k]["has_latin"] += 1
        if has_cjk and has_latin:
            lang["cjk_latin_mixed"] += 1
        if o.isascii():
            lang["ascii_only"] += 1
        elif has_cjk:
            lang["non_ascii_with_cjk"] += 1
        else:
            lang["non_ascii_no_cjk"] += 1
        if not o.strip():
            lang["blank"] += 1

        if k == "message" and "\n" in o and len(samples[k]) < 8:
            samples[k].append({"index": i, "file": fi, "locator": s.get("Locator"), "text": short(o, 160)})
        elif len(samples[k]) < 8 and not any(x["text"] == short(o, 160) for x in samples[k]):
            samples[k].append({"index": i, "file": fi, "locator": s.get("Locator"), "text": short(o, 160)})

        if has_cjk and len(cjk_examples) < 25:
            cjk_examples.append({"index": i, "file": fi, "kind": k, "kana": has_kana, "text": short(o, 120)})
        if k == "description" and len(desc_examples) < 15:
            desc_examples.append({"file": fi, "text": short(o, 120)})
        if k == "name" and len(name_examples) < 20:
            name_examples.append({"file": fi, "text": short(o, 120)})

        if not o.strip():
            indicator_counts["blank"] += 1
        if o.strip() == "" and o != "":
            indicator_counts["whitespace_only"] += 1
        if o == "":
            indicator_counts["empty"] += 1
        checks = {
            "percent_placeholder": PERCENT_PH,
            "esc_markup": ESC_MARKUP,
            "esc_ctrl": ESC_CTRL,
            "html_tag": HTML_TAG,
            "template_var": TEMPLATE_VAR,
            "script_like": SCRIPT_LIKE,
            "digits_punct_only": DIGITS_PUNCT_ONLY,
        }
        for nm, rx in checks.items():
            if rx.search(o):
                indicator_counts[nm] += 1
                if len(indicators[nm]) < 12:
                    indicators[nm].append({"index": i, "file": fi, "kind": k, "text": short(o, 120)})

        groups[o].append(i)
        norm_groups[re.sub(r"\s+", " ", o).strip()].append(i)

        # keep 15 longest examples
        if n > 30:
            if len(longest) < 15:
                longest.append({"index": i, "file": fi, "kind": k, "len": n, "text": short(o, 160)})
                longest.sort(key=lambda x: x["len"])
            elif n > longest[0]["len"]:
                longest[0] = {"index": i, "file": fi, "kind": k, "len": n, "text": short(o, 160)}
                longest.sort(key=lambda x: x["len"])

    def dup_stats(g):
        repeated = {k: v for k, v in g.items() if len(v) > 1}
        extras = sum(len(v) - 1 for v in repeated.values())
        top = sorted(repeated.items(), key=lambda kv: -len(kv[1]))[:15]
        out = []
        for k, v in top:
            fs = collections.Counter(segs[i].get("File") for i in v)
            ks = collections.Counter(segs[i].get("Kind") for i in v)
            out.append({
                "count": len(v), "text": short(k, 100),
                "distinct_files": len(fs), "kinds": dict(ks),
                "files_sample": list(fs.keys())[:3],
            })
        return {
            "unique": len(g), "total_occurrences": sum(len(v) for v in g.values()),
            "repeated_groups": len(repeated), "extra_occurrences": extras,
            "occurrences_in_repeated_groups": sum(len(v) for v in repeated.values()),
            "top": out,
        }

    exact = dup_stats(groups)
    norm = dup_stats(norm_groups)

    # duplicates per kind: how much each kind contributes to repeated occurrences
    kind_dup = {}
    for k in kinds:
        sub = collections.Counter()
        for s in segs:
            if (s.get("Kind") or "(none)") == k:
                sub[s.get("Original") or ""] += 1
        kind_dup[k] = {
            "total": sum(sub.values()), "unique": len(sub),
            "extra": sum(c - 1 for c in sub.values() if c > 1),
        }

    result = {
        "project": src,
        "identity": {k: d.get(k) for k in ("Format", "FormatVersion", "GameTitle", "GameId", "EngineId", "SourceLang", "TargetLang", "Revision")},
        "total": total, "translated_nonempty": translated, "excluded": excluded, "failed": failed,
        "kinds": dict(kinds),
        "kind_lang": {k: dict(v) for k, v in kind_lang.items()},
        "kind_duplicates": kind_dup,
        "files": {"count": len(files), "top": files.most_common(15)},
        "lang": dict(lang),
        "length": {"avg": round(len_total / total, 2) if total else 0, "max": max_len, "max_example": max_example,
                   "buckets": dict(lengths), "multiline_entries": newline_entries},
        "exact_duplicates": exact,
        "whitespace_normalized_duplicates": {k: norm[k] for k in ("unique", "repeated_groups", "extra_occurrences")},
        "indicator_counts": dict(indicator_counts),
        "noise_examples": indicators,
        "cjk_examples": cjk_examples,
        "name_examples": name_examples,
        "description_examples": desc_examples,
        "longest_examples": sorted(longest, key=lambda x: -x["len"]),
        "samples_by_kind": dict(samples),
    }
    with open(dst, "w", encoding="utf-8") as f:
        json.dump(result, f, ensure_ascii=False, indent=1)
    print(json.dumps({k: result[k] for k in ("identity", "total", "translated_nonempty", "excluded", "failed", "kinds", "lang", "length", "exact_duplicates", "whitespace_normalized_duplicates", "indicator_counts")}, ensure_ascii=False, indent=1))
    print("files:", result["files"])
    print("samples by kind:")
    for k, v in samples.items():
        print(" ", k)
        for x in v:
            print("   ", x["file"], "|", x["text"][:120])


if __name__ == "__main__":
    main()
