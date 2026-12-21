"""task-91: 对 1280x860 宿主整窗截图测量 WebView 客户区(1264x822)内的主画面带。
用法: python measure-geometry.py <截图1.png> [截图2.png ...]
只读像素，不修改证据。"""
import sys
from PIL import Image
import numpy as np

def runs(idx):
    out = []; s = prev = None
    for i in idx:
        i = int(i)
        if s is None: s = prev = i
        elif i == prev + 1: prev = i
        else: out.append((s, prev)); s = prev = i
    if s is not None: out.append((s, prev))
    return out

for p in sys.argv[1:]:
    a = np.asarray(Image.open(p).convert('RGB')).astype(np.float32)
    if a.shape[:2] != (860, 1280):
        print(f'{p}: 尺寸 {a.shape[1]}x{a.shape[0]}，非 1280x860 整窗截图，跳过')
        continue
    # WebView2 客户区相对整窗截图的偏移: x=8, y=30；尺寸 1264x822
    c = a[30:852, 8:1272, :]
    lum = 0.2126 * c[:, :, 0] + 0.7152 * c[:, :, 1] + 0.0722 * c[:, :, 2]
    mask = c.max(axis=2) > 24
    cr = runs(np.where(mask.mean(axis=0) >= 0.20)[0])
    rr = runs(np.where(mask.mean(axis=1) >= 0.20)[0])
    cb = max(cr, key=lambda r: r[1] - r[0]) if cr else None
    rb = max(rr, key=lambda r: r[1] - r[0]) if rr else None
    print(f'{p}: meanLuma={lum.mean():.2f} cols={cb} w={cb[1]-cb[0]+1 if cb else 0} '
          f'rows={rb} h={rb[1]-rb[0]+1 if rb else 0}')
