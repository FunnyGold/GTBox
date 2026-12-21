#!/usr/bin/env python3
"""汇总 GTBox Godot 原生桥 POC 的 text_captured JSONL 回执（仅标准库）。

用法: python analyze_capture.py <capture.jsonl> [--summary-out summary.json]
只读取本实验自己的回执，不接触游戏数据、网络或第三方 hook 二进制。
"""
import argparse
import collections
import json
import sys


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("capture")
    ap.add_argument("--summary-out")
    args = ap.parse_args()
    rows, applied, bad = [], [], 0
    with open(args.capture, encoding="utf-8-sig") as f:
        for line in f:
            if not line.strip():
                continue
            try:
                obj = json.loads(line)
            except json.JSONDecodeError:
                bad += 1
                continue
            if obj.get("event") == "text_captured":
                rows.append(obj)
            elif obj.get("event") == "text_applied":
                applied.append(obj)
            else:
                bad += 1
    by_hook = collections.Counter(r.get("hook") for r in rows)
    by_tid = collections.Counter(str(r.get("tid")) for r in rows)
    nonempty = [r for r in rows if r.get("text")]
    counts = collections.Counter(r["text"] for r in nonempty)
    first_seen = {}
    for r in nonempty:
        first_seen.setdefault(r["text"], r)
    unique = []
    for text, n in counts.most_common():
        r = first_seen[text]
        unique.append({
            "text": text, "count": n, "length": r.get("length"),
            "first_call_index": r.get("call_index"), "first_tick_ms": r.get("tick_ms"),
            "this": r.get("this"),
        })
    summary = {
        "schema": 1,
        "capture_file": args.capture,
        "total_events": len(rows),
        "text_applied_events": len(applied),
        "bad_or_other_events": bad,
        # M2 的逐条原始探针带 readable 布尔；M3 环形通道中每槽均先解码成功才发布，带 text 即已解码。
        "readable_true": sum(1 for r in rows if r.get("readable") is True or isinstance(r.get("text"), str)),
        "readable_false": sum(1 for r in rows if r.get("readable") is False or not isinstance(r.get("text"), str)),
        "nonempty_events": len(nonempty),
        "empty_string_events": len(rows) - len(nonempty),
        "unique_nonempty_texts": len(counts),
        "by_hook": dict(by_hook),
        "by_thread": dict(by_tid),
        "unique_texts": unique,
        "applied_events": [
            {"seq": r.get("seq"), "pid": r.get("pid"), "tid": r.get("tid"),
             "tick_ms": r.get("tick_ms"), "hook": r.get("hook"),
             "this": r.get("this"), "map_index": r.get("map_index"),
             "length": r.get("length"), "text": r.get("text")}
            for r in applied
        ],
    }
    if args.summary_out:
        with open(args.summary_out, "w", encoding="utf-8", newline="\n") as f:
            json.dump(summary, f, ensure_ascii=False, indent=2)
            f.write("\n")
    print(f"captured={len(rows)} applied={len(applied)} bad={bad} readable={summary['readable_true']} "
          f"nonempty={len(nonempty)} unique={len(counts)} hooks={dict(by_hook)}")
    for item in unique:
        text = item["text"].replace("\n", "\\n")
        if len(text) > 170:
            text = text[:170] + "…"
        print(f"  x{item['count']:<2} idx={item['first_call_index']} {text}")
    for item in applied:
        print(f"  APPLIED seq={item['seq']} map_index={item['map_index']} text={item['text']!r}")
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    raise SystemExit(main())
