# R116：对真实 Edge 截图/Canvas PNG 做外部（Pillow）像素分析，不依赖页面 stats。
import hashlib, json, sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
import numpy as np

AUDIT = Path(__file__).resolve().parent
SHOTS = AUDIT / "shots"
OUT = AUDIT / "pixel-analysis.json"

def load(name):
    p = SHOTS / name
    im = Image.open(p).convert("RGB")
    return im, np.asarray(im).astype(np.int16), hashlib.sha256(p.read_bytes()).hexdigest(), p.stat().st_size

def diff(a, b):
    assert a.shape == b.shape, (a.shape, b.shape)
    d = np.abs(a - b)
    mask = d.max(axis=2) > 0
    n = int(mask.sum())
    out = {"differentPixels": n, "totalPixels": int(mask.size), "differentPixelRatio": round(n / mask.size, 8), "maxAbsChannelDiff": int(d.max())}
    if n:
        ys, xs = np.where(mask)
        out["diffBBox"] = {"x": int(xs.min()), "y": int(ys.min()), "w": int(xs.max() - xs.min() + 1), "h": int(ys.max() - ys.min() + 1)}
        # 最强通道差 > 8 的像素数，避免把纯编码舍入当可见差异
        out["differentPixelsGt8"] = int((d.max(axis=2) > 8).sum())
    else:
        out["diffBBox"] = None
        out["differentPixelsGt8"] = 0
    return out

names = {
    "baselineEn": "00-baseline-english-native.png",
    "expectedZh": "00-expected-chinese-native.png",
    "enabledCanvas": "01-enabled-canvas.png",
    "enabledScreenshot": "01-enabled-screenshot.png",
    "disabledCanvas": "02-disabled-canvas.png",
    "disabledScreenshot": "02-disabled-screenshot.png",
    "reenabledCanvas": "03-reenabled-canvas.png",
    "reenabledScreenshot": "03-reenabled-screenshot.png",
}
data = {k: load(v) for k, v in names.items()}
info = {k: {"file": names[k], "size": list(data[k][0].size), "sha256": data[k][2], "bytes": data[k][3]} for k in names}

# 等宽高（sanity）
for k, (im, arr, sha, sz) in data.items():
    assert im.size == (1000, 560), (k, im.size)

pairs = [
    ("enabledCanvas__vs__expectedZh_native", "enabledCanvas", "expectedZh"),
    ("enabledScreenshot__vs__expectedZh_native", "enabledScreenshot", "expectedZh"),
    ("enabledScreenshot__vs__enabledCanvas", "enabledScreenshot", "enabledCanvas"),
    ("disabledCanvas__vs__baselineEn_native", "disabledCanvas", "baselineEn"),
    ("disabledScreenshot__vs__baselineEn_native", "disabledScreenshot", "baselineEn"),
    ("disabledScreenshot__vs__disabledCanvas", "disabledScreenshot", "disabledCanvas"),
    ("reenabledCanvas__vs__expectedZh_native", "reenabledCanvas", "expectedZh"),
    ("reenabledScreenshot__vs__expectedZh_native", "reenabledScreenshot", "expectedZh"),
    ("reenabledScreenshot__vs__enabledScreenshot", "reenabledScreenshot", "enabledScreenshot"),
    ("enabledScreenshot__vs__baselineEn_native", "enabledScreenshot", "baselineEn"),
    ("disabledScreenshot__vs__expectedZh_native", "disabledScreenshot", "expectedZh"),
    ("baselineEn__vs__expectedZh_native", "baselineEn", "expectedZh"),
    ("enabledScreenshot__vs__disabledScreenshot", "enabledScreenshot", "disabledScreenshot"),
]
comparisons = {name: diff(data[a][1], data[b][1]) for name, a, b in pairs}

# 按文本行区域统计“相对原生英文基线”改变的像素（真实绘制像素，不是 stats）。
# 区域覆盖每行文字及其左侧留白；背景色 (244,241,234)。
regions = {
    "01_Options_fillText": (30, 28, 220, 72),
    "02_StartGame_strokeText": (30, 82, 340, 148),
    "03_Planted3turnip_template": (30, 160, 560, 208),
    "04_MeetEthan_template_capture": (30, 208, 360, 256),
    "05_Ethan_direct": (30, 256, 140, 304),
    "06_Rain_parenthesized": (30, 304, 500, 352),
    "07_Unknown_passthrough": (30, 352, 160, 400),
    "08_MeasureWidthBar": (30, 410, 300, 440),
}
BG = np.array([244, 241, 234], dtype=np.int16)

def ink_bbox(arr, region):
    x0, y0, x1, y1 = region
    sub = arr[y0:y1, x0:x1]
    ink = (np.abs(sub - BG).max(axis=2) > 12)
    ys, xs = np.where(ink)
    if not len(xs):
        return None
    return {"x": int(x0 + xs.min()), "y": int(y0 + ys.min()), "w": int(xs.max() - xs.min() + 1), "h": int(ys.max() - ys.min() + 1), "inkPixels": int(len(xs))}

region_stats = {}
for rname, r in regions.items():
    a = data["enabledScreenshot"][1]; b = data["disabledScreenshot"][1]; g = data["baselineEn"][1]; e = data["expectedZh"][1]
    x0, y0, x1, y1 = r
    def rd(u, v):
        d = np.abs(u[y0:y1, x0:x1] - v[y0:y1, x0:x1])
        return int((d.max(axis=2) > 0).sum()), int(d.max())
    en_vs_base = rd(a, g)
    dis_vs_base = rd(b, g)
    en_vs_dis = rd(a, b)
    region_stats[rname] = {
        "region": list(r),
        "enabledVsBaselineEnglish_differentPixels": en_vs_base[0], "enabledVsBaselineEnglish_maxDiff": en_vs_base[1],
        "disabledVsBaselineEnglish_differentPixels": dis_vs_base[0],
        "enabledVsDisabled_differentPixels": en_vs_dis[0],
        "baselineEnglish_inkBBox": ink_bbox(g, r),
        "enabled_inkBBox": ink_bbox(a, r),
        "disabled_inkBBox": ink_bbox(b, r),
    }

# 生成三联赛证据图（A 原生英文基线 / B Hook 启用·真实中文 / C Hook 禁用·下一批重绘回英文），直接取真实截图，不修改像素内容，只加标注条。
panels = [
    ("A. Native baseline (unhooked ref canvas, English)", data["baselineEn"][0]),
    ("B. Real Edge screenshot, hook enabled (translated Canvas2D pixels)", data["enabledScreenshot"][0]),
    ("C. Real Edge screenshot, hook disabled (next frames redrawn in English)", data["disabledScreenshot"][0]),
]
W, H, LABEL = 1000, 560, 34
try:
    font = ImageFont.truetype(r"C:\Windows\Fonts\arial.ttf", 20)
except Exception:
    font = ImageFont.load_default()
montage = Image.new("RGB", (W, len(panels) * (H + LABEL)), (255, 255, 255))
dr = ImageDraw.Draw(montage)
for i, (label, im) in enumerate(panels):
    y = i * (H + LABEL)
    dr.rectangle([0, y, W, y + LABEL - 1], fill=(26, 32, 44))
    dr.text((14, y + 6), label, fill=(255, 255, 255), font=font)
    montage.paste(im, (0, y + LABEL))
montage_path = SHOTS / "r116-comparison-3up.png"
montage.save(montage_path, optimize=True)

result = {"imageInfo": info, "comparisons": comparisons, "regionStats": region_stats, "montage": {"file": montage_path.name, "size": list(montage.size), "bytes": montage_path.stat().st_size, "sha256": hashlib.sha256(montage_path.read_bytes()).hexdigest()}}
OUT.write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
print(json.dumps({"comparisons": comparisons, "regions": {k: {kk: vv for kk, vv in v.items() if kk in ("enabledVsBaselineEnglish_differentPixels", "disabledVsBaselineEnglish_differentPixels", "baselineEnglish_inkBBox", "enabled_inkBBox", "disabled_inkBBox")} for k, v in region_stats.items()}, "montage": result["montage"]}, ensure_ascii=False, indent=1))
