import sys
from PIL import Image, ImageOps, ImageEnhance
# 用法: ascii_view.py <png> [cols=120] [y0frac=0] [y1frac=1]
p = sys.argv[1]
cols = int(sys.argv[2]) if len(sys.argv) > 2 else 120
y0f = float(sys.argv[3]) if len(sys.argv) > 3 else 0.0
y1f = float(sys.argv[4]) if len(sys.argv) > 4 else 1.0
im = Image.open(p).convert('RGB')
w, h = im.size
y0, y1 = int(h * y0f), int(h * y1f)
im2 = im.crop((0, y0, w, y1))
# 每字符约 2 个像素高
rows = max(1, int(cols * (im2.height / im2.width) * 0.5))
small = im2.resize((cols, rows), Image.BILINEAR)
px = small.load()
ramp = ' .:-=+*#%@'
print(f'# {p} {w}x{h} crop y={y0}..{y1} -> {cols}x{rows}')
for y in range(rows):
    line = []
    for x in range(cols):
        r, g, b = px[x, y]
        lum = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0
        # 色相粗分：暖色用 R，冷色用 B，高亮用 @
        mx, mn = max(r, g, b), min(r, g, b)
        if mx - mn > 55 and lum > 0.22:
            if r > g and r > b:
                ch = 'R'
            elif g > r and g > b:
                ch = 'G'
            elif b > g and b > r:
                ch = 'B'
            else:
                ch = 'Y'
        else:
            ch = ramp[min(9, int(lum * 9.99))]
        line.append(ch)
    print(''.join(line))
# 顺便打印亮度直方图
import numpy as np
arr = np.asarray(im.convert('L'))
print('# luminance: min=%d max=%d mean=%.1f' % (arr.min(), arr.max(), arr.mean()))
