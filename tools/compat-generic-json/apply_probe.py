#!/usr/bin/env python3
"""wifes_bedroom GenericAdapter 隔离回写探针（仅操作隔离副本与隔离项目，不触碰原件）。

用法：
  python apply_probe.py fill <隔离项目.project.json>
  python apply_probe.py verify <隔离项目.project.json> <隔离游戏副本目录> <只读原样本目录>

fill 给 4 个已知片段填上带中文的译文；verify 用 Python 严格 json.loads 证明回写结果
去掉了尾逗号，并与“原文容错解析后只替换这 4 处译文”的语义完全相等。
"""
import hashlib
import json
import re
import sys
from pathlib import Path

TRANS = {
    ("dialogue/dialogue_priestess.json", "intro[0]"): ("We must be fruitful and multiply.", "我们要生养众多。"),
    ("dialogue/dialogue_priestess.json", "sex_orgasm[0]"): ("Embrace the holy seed!", "拥抱神圣的种子！"),
    ("dialogue/livestream.json", "message_normal[0]"): ("hello", "你好"),
    ("dialogue/livestream.json", "message_waiting[4]"): ("i wanna suck it so bad", "我太想吸它了"),
}
NOISE = {
    ("dialogue/livestream.json", "message_normal[4]"): "<3",
    ("dialogue/livestream.json", "message_normal[7]"): ":3",
    ("dialogue/livestream.json", "message_waiting[5]"): "8======D",
}


def load_project(path):
    return json.loads(Path(path).read_text(encoding="utf-8-sig"))


def tolerant_load(text):
    """仅去掉字符串外、紧邻 } 或 ] 的多余逗号，再交给严格 json.loads。"""
    out, in_str, esc, i, n = [], False, False, 0, len(text)
    while i < n:
        c = text[i]
        if in_str:
            out.append(c)
            if esc:
                esc = False
            elif c == "\\":
                esc = True
            elif c == '"':
                in_str = False
            i += 1
            continue
        if c == '"':
            in_str = True
        elif c == ",":
            j = i + 1
            while j < n and text[j] in " \t\r\n":
                j += 1
            if j < n and text[j] in "}]":
                i += 1
                continue
        out.append(c)
        i += 1
    return json.loads("".join(out))


def strict_rejects(text):
    try:
        json.loads(text)
        return False
    except json.JSONDecodeError:
        return True


def set_path(root, path, value):
    tokens = [(name or None, int(idx) if idx else None) for name, idx in re.findall(r"([^.\[\]]+)|\[(\d+)\]", path)]
    node = root
    for name, idx in tokens[:-1]:
        node = node[name] if name is not None else node[idx]
    name, idx = tokens[-1]
    if name is not None:
        node[name] = value
    else:
        node[idx] = value


def fill(project_path):
    project = load_project(project_path)
    hit = 0
    for seg in project["Segments"]:
        key = (seg["File"], seg["Locator"])
        if key in TRANS:
            orig, trans = TRANS[key]
            assert seg["Original"] == orig, (key, seg["Original"])
            seg["Translated"] = trans
            hit += 1
    assert hit == len(TRANS), (hit, sorted(TRANS))
    Path(project_path).write_text(json.dumps(project, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"fill ok: {hit} translations in project with {len(project['Segments'])} segments")


def verify(project_path, copy_dir, source_dir):
    project = load_project(project_path)
    copy, source = Path(copy_dir), Path(source_dir)
    segments = project["Segments"]
    assert len(segments) == 537, len(segments)
    assert {seg["File"] for seg in segments}.__len__() == 11
    originals = {seg["Original"] for seg in segments}
    for noise in NOISE.values():
        assert noise not in originals, noise

    rels = sorted({key[0] for key in TRANS})
    applied_docs = {}
    for rel in rels:
        src_text = (source / rel).read_text(encoding="utf-8-sig")
        applied_text = (copy / rel).read_text(encoding="utf-8-sig")
        assert strict_rejects(src_text), f"source is unexpectedly strict-valid: {rel}"
        applied = json.loads(applied_text)  # 严格解析：仍有尾逗号/注释会失败
        applied_docs[rel] = applied
        expected = tolerant_load(src_text)
        for (file, locator), (_, trans) in TRANS.items():
            if file == rel:
                set_path(expected, locator, trans)
        assert applied == expected, f"semantic mismatch: {rel}"
        assert ",\n}" not in applied_text and ",\n]" not in applied_text and ",\r\n}" not in applied_text
        print(f"PASS strict-json + semantic-equal: {rel}")

    # 所有 537 条：译文处为译文，其余（含 533 条未改 JSON/文本）与提取原文一致。
    json_cache = {}
    for seg in segments:
        rel, locator = seg["File"], seg["Locator"]
        expected = TRANS[(rel, locator)][1] if (rel, locator) in TRANS else seg["Original"]
        if rel.endswith(".json"):
            if rel not in json_cache:
                json_cache[rel] = json.loads((copy / rel).read_text(encoding="utf-8-sig"))
            node = json_cache[rel]
            for name, idx in re.findall(r"([^.\[\]]+)|\[(\d+)\]", locator):
                node = node[name] if name else node[int(idx)]
            assert node == expected, (rel, locator)
        else:
            lines = (copy / rel).read_text(encoding="utf-8-sig").splitlines()
            assert lines[int(locator) - 1] == expected, (rel, locator)
    print("PASS project-roundtrip: 537 segments match applied copy (4 translated, 533 unchanged)")

    live = applied_docs["dialogue/livestream.json"]
    assert live["message_normal"][4] == "<3" and live["message_normal"][7] == ":3" and live["message_waiting"][5] == "8======D"
    print("PASS filtered-noise-preserved: <3 / :3 / 8======D stay absent from project, unchanged in rewritten copy")

    for rel in ["language/lang_english.txt", "dialogue/dialogue_alien.json", "dialogue/names.json", "templates/dialogue.json"]:
        h_copy = hashlib.sha256((copy / rel).read_bytes()).hexdigest()
        h_src = hashlib.sha256((source / rel).read_bytes()).hexdigest()
        assert h_copy == h_src, rel
    print("PASS untouched-files-identical: txt / other dialogue / filtered names.json / templates")
    for rel in rels:
        print(f"copy-sha256 {rel} {hashlib.sha256((copy / rel).read_bytes()).hexdigest()}")
        print(f"source-sha256 {rel} {hashlib.sha256((source / rel).read_bytes()).hexdigest()}")


if __name__ == "__main__":
    if len(sys.argv) >= 3 and sys.argv[1] == "fill":
        fill(sys.argv[2])
    elif len(sys.argv) >= 5 and sys.argv[1] == "verify":
        verify(sys.argv[2], sys.argv[3], sys.argv[4])
    else:
        print(__doc__)
        sys.exit(2)
