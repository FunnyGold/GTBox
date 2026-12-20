"""把指定窗口前置并按窗口矩形截图；用于 Ren'Py / Unity 运行时复现（只操作隔离副本）。

用法：python capture-window.py "The Heroine's Vendetta" out.png [--click x,y ...]
坐标是窗口内像素（相对窗口左上角）；每次 click 为一次左键点击。
"""
import ctypes
import ctypes.wintypes as wt
import sys
import time

from PIL import ImageGrab


def main() -> int:
    if len(sys.argv) < 3:
        print(__doc__)
        return 2
    title, out = sys.argv[1], sys.argv[2]
    clicks = []
    i = 3
    while i < len(sys.argv):
        if sys.argv[i] == "--click" and i + 1 < len(sys.argv):
            x, y = sys.argv[i + 1].split(",")
            clicks.append((int(x), int(y)))
            i += 2
        else:
            i += 1
    u = ctypes.windll.user32
    hwnd = u.FindWindowW(None, title)
    if not hwnd:
        print("window not found:", title)
        return 3
    u.ShowWindow(hwnd, 9)
    u.SetForegroundWindow(hwnd)
    time.sleep(1.0)
    r = wt.RECT()
    u.GetWindowRect(hwnd, ctypes.byref(r))
    for x, y in clicks:
        u.SetCursorPos(r.left + x, r.top + y)
        time.sleep(0.12)
        u.mouse_event(2, 0, 0, 0, 0)
        time.sleep(0.06)
        u.mouse_event(4, 0, 0, 0, 0)
        time.sleep(2.5)
    im = ImageGrab.grab(bbox=(r.left, r.top, r.right, r.bottom), all_screens=True)
    im.save(out)
    print("saved", out, im.size, "hwnd", hwnd)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
