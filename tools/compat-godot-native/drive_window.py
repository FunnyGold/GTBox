"""隔离兼容实验的窗口取证与前台输入驱动（仅本机）。

用法: python drive_window.py <pid> screenshot <png>
      python drive_window.py <pid> activate
      python drive_window.py <pid> key <enter|space|escape|tab|down|up|1..9|a..z>
      python drive_window.py <pid> click <x> <y> [--double]
坐标相对游戏窗口左上角（含标题栏的窗口坐标）。仅用于用户自有离线样本副本的界面测试。
"""
import ctypes
import ctypes.wintypes as wt
import sys
import time
from PIL import ImageGrab

user32 = ctypes.windll.user32
user32.SetProcessDPIAware()


def find_window(pid):
    found = []
    proc = ctypes.WINFUNCTYPE(ctypes.c_bool, wt.HWND, wt.LPARAM)

    def cb(hwnd, _):
        p = wt.DWORD()
        user32.GetWindowThreadProcessId(hwnd, ctypes.byref(p))
        if p.value == pid and user32.IsWindowVisible(hwnd):
            cls = ctypes.create_unicode_buffer(256)
            title = ctypes.create_unicode_buffer(256)
            user32.GetClassNameW(hwnd, cls, 256)
            user32.GetWindowTextW(hwnd, title, 256)
            found.append((hwnd, cls.value, title.value))
        return True

    user32.EnumWindows(proc(cb), 0)
    engines = [x for x in found if x[1] == "Engine"]
    return engines[0] if engines else (found[0] if found else None)


def rect(hwnd):
    r = wt.RECT()
    user32.GetWindowRect(hwnd, ctypes.byref(r))
    return r.left, r.top, r.right, r.bottom


def activate(hwnd):
    # ALT 轻敲用于允许后台进程设置前台窗口；不发送到游戏逻辑以外的窗口。
    user32.ShowWindow(hwnd, 9)
    user32.keybd_event(0x12, 0, 0, 0)
    user32.keybd_event(0x12, 0, 2, 0)
    user32.SetForegroundWindow(hwnd)
    user32.BringWindowToTop(hwnd)
    user32.SetActiveWindow(hwnd)
    time.sleep(0.4)
    fg = user32.GetForegroundWindow()
    print(f"hwnd=0x{hwnd:X} foreground=0x{fg:X} is_foreground={fg == hwnd} rect={rect(hwnd)}")


VK = {"enter": 0x0D, "space": 0x20, "escape": 0x1B, "tab": 0x09, "down": 0x28, "up": 0x26,
      "left": 0x25, "right": 0x27, "backspace": 0x08}
for _c in "abcdefghijklmnopqrstuvwxyz0123456789":
    VK[_c] = ord(_c.upper())


def key(name):
    vk = VK[name]
    user32.keybd_event(vk, 0, 0, 0)
    time.sleep(0.06)
    user32.keybd_event(vk, 0, 2, 0)
    time.sleep(0.08)


def click(hwnd, x, y, double=False):
    l, t, _, _ = rect(hwnd)
    user32.SetCursorPos(l + x, t + y)
    time.sleep(0.1)
    n = 2 if double else 1
    for _ in range(n):
        user32.mouse_event(0x0002, 0, 0, 0, 0)
        time.sleep(0.06)
        user32.mouse_event(0x0004, 0, 0, 0, 0)
        time.sleep(0.12)


def main():
    pid = int(sys.argv[1])
    cmd = sys.argv[2]
    win = find_window(pid)
    if not win:
        raise SystemExit(f"找不到 pid={pid} 的可见窗口")
    hwnd = win[0]
    if cmd == "screenshot":
        out = sys.argv[3]
        l, t, r, b = rect(hwnd)
        im = ImageGrab.grab(bbox=(l, t, r, b), all_screens=True)
        im.save(out)
        print(f"screenshot {out} {im.size} window=({l},{t},{r},{b})")
    elif cmd == "activate":
        activate(hwnd)
    elif cmd == "key":
        key(sys.argv[3])
        print("key sent", sys.argv[3])
    elif cmd == "click":
        click(hwnd, int(sys.argv[3]), int(sys.argv[4]), "--double" in sys.argv)
        print("click sent", sys.argv[3], sys.argv[4])
    else:
        raise SystemExit("未知命令")


if __name__ == "__main__":
    main()
