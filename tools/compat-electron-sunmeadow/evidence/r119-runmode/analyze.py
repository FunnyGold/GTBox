# -*- coding: utf-8 -*-
"""R119: measure actual text/indicator pixel colors against their local background.

Usage: python analyze.py <dialog.png> <uia-dialog.json> <originX> <originY> <out.json> [label]
UIA rects and screenshot pixels are both physical pixels (SetProcessDPIAware).
For each Text / RadioButton / Button element:
  bg = most frequent pixel color in the element rectangle
  fg = the color with the largest WCAG contrast to bg among colors occurring >= 3 times
       (anti-aliased fringe pixels occur 1-2 times; glyph stems occur many times)
Also stores the top color clusters and full min/max contrast for auditability.
"""
import sys, json, re
from collections import Counter
from PIL import Image

def srgb_to_lin(c):
    c = c / 255.0
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4

def lum(rgb):
    r, g, b = rgb
    return 0.2126 * srgb_to_lin(r) + 0.7152 * srgb_to_lin(g) + 0.0722 * srgb_to_lin(b)

def contrast(a, b):
    la, lb = lum(a), lum(b)
    hi, lo = max(la, lb), min(la, lb)
    return (hi + 0.05) / (lo + 0.05)

def hexc(rgb):
    return '#%02X%02X%02X' % tuple(int(x) for x in rgb)

img_path, uia_path, ox, oy, out_path = sys.argv[1], sys.argv[2], int(sys.argv[3]), int(sys.argv[4]), sys.argv[5]
label = sys.argv[6] if len(sys.argv) > 6 else 'dialog'
img = Image.open(img_path).convert('RGB')
W, H = img.size
px = img.load()
els = json.load(open(uia_path, encoding='utf-8-sig'))
if isinstance(els, dict):
    els = [els]

def region_stats(x0, y0, x1, y1):
    x0, y0 = max(0, x0), max(0, y0)
    x1, y1 = min(W, x1), min(H, y1)
    cnt = Counter()
    for y in range(y0, y1):
        for x in range(x0, x1):
            cnt[px[x, y]] += 1
    total = sum(cnt.values())
    if total == 0:
        return None
    bg, bg_n = cnt.most_common(1)[0]
    best_fg, best_c, best_n = None, -1.0, 0
    for col, n in cnt.items():
        if n < 3 or col == bg:
            continue
        c = contrast(col, bg)
        if c > best_c:
            best_fg, best_c, best_n = col, c, n
    # raw extremes over all pixels (includes AA fringe)
    raw_fg, raw_c = None, -1.0
    for col in cnt:
        c = contrast(col, bg)
        if c > raw_c:
            raw_fg, raw_c = col, c
    top = [{"color": hexc(col), "count": n, "ratio": round(contrast(col, bg), 2)} for col, n in cnt.most_common(8)]
    return {
        "bg": hexc(bg), "bgCount": bg_n, "pixels": total,
        "fg": hexc(best_fg) if best_fg else None, "fgCount": best_n,
        "ratio": round(best_c, 2) if best_fg else 0.0,
        "rawExtreme": hexc(raw_fg), "rawRatio": round(raw_c, 2),
        "top": top,
    }

regions = []
for e in els:
    if not e.get('name') or e.get('width', 0) <= 0 or e.get('height', 0) <= 0 or e.get('offscreen'):
        continue
    if e.get('type') not in ('Text', 'RadioButton', 'Button'):
        continue
    x0, y0 = e['left'] - ox, e['top'] - oy
    x1, y1 = x0 + e['width'], y0 + e['height']
    # slightly inset Text regions to avoid neighbour backgrounds? Keep exact UIA text rect.
    st = region_stats(x0, y0, x1, y1)
    if not st:
        continue
    regions.append({
        "type": e['type'], "aid": e.get('aid', ''), "name": e['name'],
        "enabled": e.get('enabled'), "rect": [e['left'], e['top'], e['width'], e['height']],
        "relRect": [x0, y0, e['width'], e['height']],
        **st,
    })

# RadioButton indicator sampling: left square area of each radio bounds (32x32 around circle).
radios = []
for e in els:
    if e.get('type') != 'RadioButton' or not e.get('aid'):
        continue
    x0, y0 = e['left'] - ox, e['top'] - oy
    st = region_stats(x0, y0 + 4, x0 + 32, y0 + e['height'] - 4)
    if st:
        radios.append({"aid": e['aid'], "name": e['name'], "enabled": e.get('enabled'), "sampleRect": [x0, y0 + 4, 32, e['height'] - 8], **st})

# Summary for Text entries: are they below 4.5?
texts = [r for r in regions if r['type'] == 'Text']
low = [r for r in texts if r['ratio'] < 4.5]
payload = {
    "label": label, "image": img_path, "imageSize": [W, H], "uiaOrigin": [ox, oy],
    "method": "bg=most frequent color in UIA rect; fg=max-contrast color with count>=3 vs bg; WCAG 2.x relative luminance",
    "counts": {"texts": len(texts), "below45": len(low), "radios": len(radios)},
    "texts": regions,
    "radioIndicators": radios,
}
open(out_path, 'w', encoding='utf-8').write(json.dumps(payload, ensure_ascii=False, indent=1) + '\n')
print(f"== {label}: texts={len(texts)} below4.5={len(low)}")
for r in regions:
    mark = 'OK ' if r['ratio'] >= 4.5 else 'LOW'
    print(f"{mark} {r['type']:11s} {r['ratio']:5.2f} fg={r['fg']} bg={r['bg']} en={r['enabled']} | {r['name'][:64]!r}")
print('-- radio indicator 32px-left samples --')
for r in radios:
    print(f"    {r['aid']:28s} ratio={r['ratio']:5.2f} fg={r['fg']} bg={r['bg']} en={r['enabled']} top={[(t['color'], t['count']) for t in r['top'][:5]]}")
