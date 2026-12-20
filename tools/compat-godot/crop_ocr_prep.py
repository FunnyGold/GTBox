import sys, os, re, shutil
from PIL import Image, ImageEnhance, ImageFilter
# 用法: crop_ocr_prep.py <png> <outprefix> x y w h scale
src, prefix = sys.argv[1], sys.argv[2]
x, y, w, h = map(int, sys.argv[3:7])
scale = float(sys.argv[7]) if len(sys.argv) > 7 else 3.0
im = Image.open(src).convert('RGB').crop((x, y, x + w, y + h))
im = im.resize((int(w * scale), int(h * scale)), Image.LANCZOS)
im.save(prefix + '.png')
print('saved', prefix + '.png', im.size)
