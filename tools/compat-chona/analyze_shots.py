import sys
from PIL import Image
import numpy as np
E = "E:\\Downloads\\DeepSeek\\gtbox-compat-20261221\\library5\\evidence"
files = {
 "r2a_t24": E + "\\chona-h18732-r2a\\03-t24-game.png",
 "r2b_t28": E + "\\chona-h18732-r2b\\03-t28-game.png",
 "r2b_t24": E + "\\chona-h18732-r2b\\03-t24-game.png",
 "bare_title": E + "\\bare-chona-h18728-args\\shot-003.png",
}
arrs = {}
for k, f in files.items():
    im = Image.open(f).convert("RGB"); a = np.asarray(im).astype(np.float32); arrs[k] = a
    luma = 0.2126*a[:,:,0] + 0.7152*a[:,:,1] + 0.0722*a[:,:,2]
    q = (a.astype(np.uint8)//8).reshape(-1,3); uniq = np.unique(q, axis=0).shape[0]
    print(k, "size", im.size, "meanLuma %.2f" % luma.mean(), "std %.2f" % luma.std(), "dark<16 %.3f" % (luma<16).mean(), "white>240 %.4f" % (luma>240).mean(), "uniqQ8", uniq, "min/max", luma.min(), luma.max())
a = arrs["r2a_t24"]; b = arrs["r2b_t28"]
if a.shape == b.shape:
    d = np.abs(a-b); print("r2a_t24 vs r2b_t28 meanAbsDiff %.2f" % d.mean(), "max", d.max(), "frac>32 %.4f" % (d.max(axis=2)>32).mean())
    la = a.mean(axis=2); lb = b.mean(axis=2)
    for thr in (150,200,230,245):
        print("thr", thr, "r2a", int((la>thr).sum()), "r2b", int((lb>thr).sum()))
    for name, arr in (("r2a", a), ("r2b", b)):
        L = arr.mean(axis=2); print(name, "bright>200 rows top:", [(int(y), int((L[y]>200).sum())) for y in np.argsort(-(L>200).sum(axis=1))[:8]])
# also per-band average color for r2b_t28 (detect dark overlay)
h, w, _ = b.shape
print("r2b band means luma:", [round(float(b[h*i//8:h*(i+1)//8].mean()),1) for i in range(8)])
print("r2a band means luma:", [round(float(a[h*i//8:h*(i+1)//8].mean()),1) for i in range(8)])
