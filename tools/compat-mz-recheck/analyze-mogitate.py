"""task-100: measure H1.87.24 Mogitate title frames and make OCR crops.
Usage: python analyze-mogitate.py <evidence-dir-with-03-tNN.png> <analysis-out-dir>
Reads screenshots only; writes analysis crops only to the given out dir.
"""
import os
import sys
from PIL import Image
import numpy as np

ev, out = sys.argv[1], sys.argv[2]
os.makedirs(out, exist_ok=True)
for t in (30, 45, 60, 75):
    p = os.path.join(ev, f'03-t{t}.png')
    if not os.path.exists(p):
        continue
    im = Image.open(p).convert('RGB')
    a = np.asarray(im).astype(np.float32)
    # WebView2 client area 1264x822 inside the 1280x860 host window screenshot.
    c = a[30:852, 8:1272, :]
    lum = 0.2126 * c[:, :, 0] + 0.7152 * c[:, :, 1] + 0.0722 * c[:, :, 2]
    mask = c.max(axis=2) > 12
    colf = mask.mean(axis=0)
    rowf = mask.mean(axis=1)
    cols = np.where(colf >= 0.30)[0]
    rows = np.where(rowf >= 0.30)[0]
    print(f't{t}: client meanLuma={lum.mean():.2f} canvasCols={int(cols.min())}..{int(cols.max())} '
          f'w={int(cols.max()-cols.min()+1)} canvasRows={int(rows.min())}..{int(rows.max())} '
          f'h={int(rows.max()-rows.min()+1)} centerX={(cols.min()+cols.max())/2:.1f} (client center 631.5)')
    print(f'   sidebars meanLuma L={lum[:, :90].mean():.2f} R={lum[:, 1175:].mean():.2f}; '
          f'canvas mean={lum[rows.min():rows.max()+1, cols.min():cols.max()+1].mean():.2f}')
    canvas = im.crop((103, 30, 1177, 852))
    menu = im.crop((900, 465, 1100, 770))
    canvas.resize((canvas.width * 2, canvas.height * 2), Image.LANCZOS).save(os.path.join(out, f't{t}_canvas_2x.png'))
    menu.save(os.path.join(out, f't{t}_menu_native.png'))
    menu.resize((menu.width * 2, menu.height * 2), Image.LANCZOS).save(os.path.join(out, f't{t}_menu_2x.png'))
    canvas.resize((816, 624), Image.LANCZOS).save(os.path.join(out, f't{t}_canvas_down816x624.png'))
