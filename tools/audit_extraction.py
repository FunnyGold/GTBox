# -*- coding: utf-8 -*-
"""通用：对比 GTBox 提取 vs 游戏 data 里实际含 CJK 的字符串，按指令码归类漏项。
用法: python audit.py <游戏目录> <项目json>
"""
import json, os, re, sys, collections

CJK = re.compile(r"[\u3040-\u30ff\u3400-\u4dbf\u4e00-\u9fff\uf900-\ufaff\uac00-\ud7af]")
CODE_REF = {101:"显示文字-头",102:"显示选项",401:"显示文字-行",402:"选项分支",405:"滚动文字-头",
            406:"滚动文字-行",108:"注释",408:"注释续行",355:"脚本",655:"脚本续",356:"插件命令",
            357:"插件命令(MZ)",320:"更改名字",324:"更改昵称",325:"更改简介"}

def main(game, proj_path, data_rel):
    with open(proj_path, encoding="utf-8") as f:
        proj = json.load(f)
    originals = {(s.get("Original") or "") for s in (proj.get("Segments") or [])}
    originals.discard("")
    print(f"提取条目 {len(proj.get('Segments') or [])}，唯一原文 {len(originals)}")

    data_dir = os.path.join(game, data_rel)
    if not os.path.isdir(data_dir):
        print("找不到数据目录", data_dir); return
    files = sorted(x for x in os.listdir(data_dir) if x.lower().endswith(".json"))

    by_code = collections.Counter()
    samples = collections.defaultdict(list)
    uncategorized = collections.Counter()
    total_cjk = 0
    missing = 0
    ctr = [0]

    def note(code, path, val):
        by_code[code] += 1
        if len(samples[code]) < 3:
            samples[code].append((path, val[:60]))

    for fn in files:
        try:
            with open(os.path.join(data_dir, fn), encoding="utf-8-sig") as f:
                doc = json.load(f)
        except Exception:
            continue

        def scan_list(lst, path):
            for i, cmd in enumerate(lst):
                if not isinstance(cmd, dict): continue
                code = cmd.get("code", 0)
                params = cmd.get("parameters")
                if not isinstance(params, list): continue
                for pi, pv in enumerate(params):
                    vals = [pv] if isinstance(pv, str) else (pv if isinstance(pv, list) else [])
                    for ci, cv in enumerate(vals):
                        if isinstance(cv, str) and CJK.search(cv) and len(cv) <= 4000:
                            cand = [cv]
                            # code 122 之类：值可能是带引号的 JS 字符串字面量，提取时只留内文
                            if cv.startswith('"') and cv.endswith('"') and len(cv) > 2:
                                cand.append(cv[1:-1])
                            if not any(c in originals for c in cand):
                                note(code, f"{path}[{i}].p[{pi}]" + (f"[{ci}]" if isinstance(pv, list) else ""), cv)

        def walk(node, path):
            if isinstance(node, dict):
                for k, v in node.items():
                    np = f"{path}.{k}" if path else k
                    if k == "list" and isinstance(v, list):
                        scan_list(v, np)
                    else:
                        walk(v, np)
            elif isinstance(node, list):
                for i, v in enumerate(node):
                    walk(v, f"{path}[{i}]")

        def count_cjk(node):
            if isinstance(node, dict):
                for v in node.values(): count_cjk(v)
            elif isinstance(node, list):
                for v in node: count_cjk(v)
            elif isinstance(node, str):
                if CJK.search(node) and len(node) <= 4000: ctr[0] += 1

        count_cjk(doc)
        if fn.lower().startswith("map") or fn in ("CommonEvents.json", "Troops.json"):
            walk(doc, "")

    missing = sum(by_code.values())
    total_cjk = ctr[0]
    print(f"游戏 data 里含 CJK 的字符串: {total_cjk}")
    print(f"未被提取: {missing}  （{missing/max(total_cjk,1)*100:.1f}%）")
    print("\n按指令码归类：")
    for code, cnt in by_code.most_common():
        print(f"\n  code {code} ({CODE_REF.get(code,'?')}): 漏 {cnt}")
        for p, s in samples[code]:
            print(f"      {p} -> {s}")

if __name__ == "__main__":
    game = sys.argv[1]
    proj = sys.argv[2]
    data_rel = sys.argv[3] if len(sys.argv) > 3 else os.path.join("www", "data")
    main(game, proj, data_rel)
