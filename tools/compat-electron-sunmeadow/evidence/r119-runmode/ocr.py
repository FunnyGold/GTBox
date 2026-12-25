# -*- coding: utf-8 -*-
"""RapidOCR wrapper for R119 run-mode dialog screenshots."""
import sys, json
from rapidocr_onnxruntime import RapidOCR

img = sys.argv[1]
out = sys.argv[2] if len(sys.argv) > 2 else None
eng = RapidOCR()
res, elapse = eng(img)
rows = []
if res:
    for item in res:
        box, text, score = item[0], item[1], item[2]
        rows.append({
            "text": str(text),
            "score": round(float(score), 4),
            "box": [[round(float(v), 1) for v in pt] for pt in box],
        })
payload = {"image": img, "engine": "rapidocr_onnxruntime", "count": len(rows), "rows": rows}
text = json.dumps(payload, ensure_ascii=False, indent=1)
if out:
    open(out, "w", encoding="utf-8").write(text + "\n")
print(text)
