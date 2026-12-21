"""分析 drive_scan.py 输出的逐帧截图：像素差 + Windows OCR。
用法: python analyze_shots.py <输出目录> [--ocr-changed N] [--all-ocr] [--ocr-exe <OcrRead.exe>]
结果写入 <输出目录>/analysis.json 和 ocr/*.txt；stdout 只打印摘要。
"""
import argparse, glob, json, os, subprocess, sys
from PIL import Image, ImageChops

ROOT = r"E:\Downloads\DeepSeek\gtbox-compat-20261221\other\tools\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe"


def diff(a, b):
    if a.size != b.size:
        return -1, None
    d = ImageChops.difference(a.convert("RGB"), b.convert("RGB")).convert("L")
    h = d.histogram()
    changed = sum(h[13:])
    bbox = d.point(lambda p: 255 if p > 12 else 0).getbbox()
    return changed, bbox


def ocr(exe, path, lang):
    try:
        r = subprocess.run([exe, path, lang], capture_output=True, timeout=40)
        txt = r.stdout.decode("utf-8", "replace").strip()
        return txt
    except Exception as e:
        return "OCR_ERROR " + str(e)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("out")
    ap.add_argument("--ocr-changed", type=int, default=2500)
    ap.add_argument("--all-ocr", action="store_true")
    ap.add_argument("--ocr-exe", default=ROOT)
    ap.add_argument("--lang", default="zh-Hans-CN")
    ap.add_argument("--lang2", default="en-US")
    args = ap.parse_args()
    log = os.path.join(args.out, "capture-log.jsonl")
    recs = [json.loads(l) for l in open(log, encoding="utf-8") if l.strip()]
    od = os.path.join(args.out, "ocr")
    os.makedirs(od, exist_ok=True)
    base = Image.open(os.path.join(args.out, recs[0]["shot"])).convert("RGB")
    prev = base
    out = []
    for r in recs:
        p = os.path.join(args.out, r["shot"])
        if not os.path.exists(p):
            continue
        im = Image.open(p).convert("RGB")
        cb, bb = diff(base, im)
        cp, bp = diff(prev, im)
        rec = dict(r); rec.update(diff_base=cb, bbox_base=bb, diff_prev=cp, bbox_prev=bp)
        if args.all_ocr or cb >= args.ocr_changed or cp >= args.ocr_changed:
            t1 = ocr(args.ocr_exe, p, args.lang)
            t2 = ocr(args.ocr_exe, p, args.lang2)
            rec["ocr_zh"] = t1; rec["ocr_en"] = t2
            open(os.path.join(od, r["shot"] + ".zh.txt"), "w", encoding="utf-8").write(t1)
            open(os.path.join(od, r["shot"] + ".en.txt"), "w", encoding="utf-8").write(t2)
        out.append(rec)
        prev = im
    json.dump(out, open(os.path.join(args.out, "analysis.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    # 摘要：只显示有显著变化/含非标题栏 OCR 的帧
    print(f"frames={len(out)} base={recs[0]['shot']}")
    for rec in out:
        zh = (rec.get("ocr_zh") or "").replace("\n", " | ")
        zh_short = zh[:160]
        extra = ""
        if zh:
            extra = " ZH=" + zh_short
        print(f"#{rec['index']:03d} {rec['op']} {rec.get('arg','')}: dbase={rec['diff_base']} dprev={rec['diff_prev']} bbox_prev={rec['bbox_prev']}{extra}")


if __name__ == "__main__":
    main()
