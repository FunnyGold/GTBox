"""Godot 安全副本窗口的隔离输入/截图探测器（仅本机离线样本副本，人工授权验证用）。

用法:
  python drive_scan.py --exe <副本 exe> --appdata <隔离 APPDATA 根> --out <输出目录> \
      --points "x1,y1;x2,y2;..." [--actions "key:enter;click:520,340;move:10,10;wait:1"] \
      [--startup 5.0] [--step-wait 0.6] [--keep-seconds 0]
不修改样本/存档路径以外的任何东西；APPDATA/LOCALAPPDATA 全部指向 --appdata。
窗口坐标为包含标题栏的整窗坐标；点击用真实系统鼠标事件，按键用系统键盘事件。
每步截取该副本自己的 Engine 窗口并输出 capture-log.jsonl（像素差由 analyze_shots.py 另行计算）。
"""
import argparse, ctypes, ctypes.wintypes as wt, json, os, subprocess, sys, time
from PIL import ImageGrab

user32 = ctypes.windll.user32
user32.SetProcessDPIAware()

VK = {"enter": 0x0D, "space": 0x20, "escape": 0x1B, "tab": 0x09, "down": 0x28, "up": 0x26,
      "left": 0x25, "right": 0x27, "backspace": 0x08, "f1": 0x70, "f2": 0x71}
for _c in "abcdefghijklmnopqrstuvwxyz0123456789":
    VK[_c] = ord(_c.upper())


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
    return (engines or found or [None])[0]


def rect(hwnd):
    r = wt.RECT()
    user32.GetWindowRect(hwnd, ctypes.byref(r))
    return r.left, r.top, r.right, r.bottom


def activate(hwnd):
    user32.ShowWindow(hwnd, 9)
    user32.keybd_event(0x12, 0, 0, 0)
    user32.keybd_event(0x12, 0, 2, 0)
    user32.SetForegroundWindow(hwnd)
    user32.BringWindowToTop(hwnd)
    user32.SetActiveWindow(hwnd)
    time.sleep(0.3)
    fg = user32.GetForegroundWindow()
    return fg == hwnd, fg


def grab(hwnd, path):
    l, t, r, b = rect(hwnd)
    im = ImageGrab.grab(bbox=(l, t, r, b), all_screens=True)
    im.save(path)
    return im.size


def key(vk):
    user32.keybd_event(vk, 0, 0, 0)
    time.sleep(0.06)
    user32.keybd_event(vk, 0, 2, 0)
    time.sleep(0.08)


def click(hwnd, x, y, hold=0.06, double=False):
    l, t, _, _ = rect(hwnd)
    user32.SetCursorPos(l + x, t + y)
    time.sleep(0.10)
    for _ in range(2 if double else 1):
        user32.mouse_event(0x0002, 0, 0, 0, 0)
        time.sleep(hold)
        user32.mouse_event(0x0004, 0, 0, 0, 0)
        time.sleep(0.10)


def drag(hwnd, x1, y1, x2, y2, dur=0.8):
    l, t, _, _ = rect(hwnd)
    user32.SetCursorPos(l + x1, t + y1)
    time.sleep(0.12)
    user32.mouse_event(0x0002, 0, 0, 0, 0)
    time.sleep(0.10)
    n = 16
    for i in range(1, n + 1):
        user32.SetCursorPos(l + int(x1 + (x2 - x1) * i / n), t + int(y1 + (y2 - y1) * i / n))
        time.sleep(dur / n)
    time.sleep(0.15)
    user32.mouse_event(0x0004, 0, 0, 0, 0)


def move(hwnd, x, y):
    l, t, _, _ = rect(hwnd)
    user32.SetCursorPos(l + x, t + y)
    user32.mouse_event(0x0001, 0, 0, 0, 0)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--exe", required=True)
    ap.add_argument("--appdata", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--points", default="")
    ap.add_argument("--actions", default="")
    ap.add_argument("--startup", type=float, default=5.0)
    ap.add_argument("--step-wait", type=float, default=0.6)
    ap.add_argument("--keep-seconds", type=float, default=0)
    ap.add_argument("--args", default="--windowed --resolution 1024x576")
    ap.add_argument("--lang", default="zh-Hans-CN")
    args = ap.parse_args()

    os.makedirs(args.out, exist_ok=True)
    env = dict(os.environ)
    env["APPDATA"] = os.path.abspath(args.appdata)
    env["LOCALAPPDATA"] = os.path.join(os.path.abspath(args.appdata), "LocalAppData")
    exe = os.path.abspath(args.exe)
    logf = open(os.path.join(args.out, "stdout.txt"), "wb")
    errf = open(os.path.join(args.out, "stderr.txt"), "wb")
    t0 = time.time()
    p = subprocess.Popen([exe] + args.args.split(), cwd=os.path.dirname(exe), env=env,
                         stdout=logf, stderr=errf, creationflags=subprocess.CREATE_NO_WINDOW)
    logpath = os.path.join(args.out, "capture-log.jsonl")
    log = open(logpath, "w", encoding="utf-8")
    steps = []
    if args.points.strip():
        for i, pt in enumerate(args.points.split(";")):
            pt = pt.strip()
            if pt:
                x, y = pt.split(",")
                steps.append(("point", int(x), int(y)))
    for a in args.actions.split(";"):
        a = a.strip()
        if not a:
            continue
        op, _, val = a.partition(":")
        steps.append((op, val))

    hwnd = None
    def record(idx, op, val, win, note=""):
        t = time.time() - t0
        path = os.path.join(args.out, f"step{idx:03d}-t{t:.1f}.png")
        size = grab(win, path) if win else None
        rec = {"index": idx, "t": round(t, 2), "op": op, "arg": val, "hwnd": win,
               "foreground": user32.GetForegroundWindow() == win if win else None,
               "shot": os.path.basename(path), "size": size, "note": note}
        log.write(json.dumps(rec, ensure_ascii=False) + "\n"); log.flush()
        return rec

    try:
        time.sleep(args.startup)
        if p.poll() is not None:
            print("exited early", p.returncode); return 2
        w = find_window(p.pid)
        if not w:
            print("no window for pid", p.pid); return 2
        hwnd = w[0]
        ok, fg = activate(hwnd)
        print(f"pid={p.pid} hwnd=0x{hwnd:X} title={w[2]!r} rect={rect(hwnd)} foreground={ok} fg=0x{fg:X}")
        record(0, "base", "", hwnd)
        for i, st in enumerate(steps, 1):
            op = st[0]
            if op == "point":
                x, y = st[1], st[2]; val = f"{x},{y}"
                click(hwnd, x, y)
            elif op == "click":
                x, y = [int(v) for v in st[1].split(",")]; val = st[1]
                click(hwnd, x, y)
            elif op == "dclick":
                x, y = [int(v) for v in st[1].split(",")]; val = st[1]
                click(hwnd, x, y, double=True)
            elif op == "move":
                x, y = [int(v) for v in st[1].split(",")]; val = st[1]
                move(hwnd, x, y)
            elif op == "key":
                val = st[1].lower(); key(VK[val])
            elif op == "drag":
                x1, y1, x2, y2 = [int(v) for v in st[1].split(",")]; val = st[1]
                drag(hwnd, x1, y1, x2, y2)
            elif op == "wait":
                val = st[1]; time.sleep(float(val))
            elif op == "re":
                ok2, _ = activate(hwnd); note = f"foreground={ok2}"
                rec0 = record(i, op, "", hwnd, note)
                continue
            else:
                raise SystemExit("unknown op " + op)
            time.sleep(args.step_wait)
            # 每步前确认前台；若被抢焦点则重新激活
            if user32.GetForegroundWindow() != hwnd:
                activate(hwnd)
            record(i, op, val, hwnd)
        if args.keep_seconds > 0:
            time.sleep(args.keep_seconds)
            record(len(steps) + 1, "final", "", hwnd)
        print("steps", len(steps), "log", logpath)
        return 0
    finally:
        log.close()
        if p.poll() is None:
            try:
                subprocess.run(["taskkill", "/PID", str(p.pid), "/T", "/F"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=8)
            except Exception:
                pass
        for f in (logf, errf):
            try: f.close()
            except Exception: pass


if __name__ == "__main__":
    sys.exit(main())
