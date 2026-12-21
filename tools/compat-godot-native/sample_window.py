"""在隔离实验窗口前台连续截屏并记录相对时刻（仅测试取证）。
用法: python sample_window.py <pid> <out_dir> <count> <interval_ms> [--activate]
"""
import os
import sys
import time
from PIL import ImageGrab
import drive_window as dw

pid = int(sys.argv[1])
out_dir = sys.argv[2]
count = int(sys.argv[3])
interval_ms = int(sys.argv[4])
os.makedirs(out_dir, exist_ok=True)
win = dw.find_window(pid)
if not win:
    raise SystemExit("window not found")
hwnd = win[0]
if "--activate" in sys.argv:
    dw.activate(hwnd)
origin = time.perf_counter()
for i in range(count):
    target = i * interval_ms / 1000.0
    delay = target - (time.perf_counter() - origin)
    if delay > 0:
        time.sleep(delay)
    elapsed = int((time.perf_counter() - origin) * 1000)
    l, t, r, b = dw.rect(hwnd)
    path = os.path.join(out_dir, f"f{i:03d}-{elapsed:05d}ms.png")
    ImageGrab.grab(bbox=(l, t, r, b), all_screens=True).save(path)
    print(elapsed, path, flush=True)
