#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""隔离启动 Godot 运行副本/对照组：存活、窗口几何、截图、像素统计、Windows OCR、关闭与残留。

只操作本脚本启动的 PID；APPDATA/LOCALAPPDATA/TEMP 强制指向传入的隔离目录；不写原始游戏。
用法:
  python observe.py --exe <exe> --appdata <dir> --out <dir> --times 5,10,15,20 [--args "--windowed --resolution 1024x576"]
                    [--actions "12:click:512,400;15:key:Space"] [--close-at-end]
"""
import argparse
import ctypes
import ctypes.wintypes as wt
import json
import os
import shutil
import subprocess
import sys
import time
from PIL import Image, ImageGrab

user32 = ctypes.windll.user32
user32.SetProcessDPIAware()
OCR = r"E:\Downloads\DeepSeek\gtbox-compat-20261221\other\tools\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe"
VK = {"enter": 0x0D, "space": 0x20, "escape": 0x1B, "tab": 0x09, "down": 0x28, "up": 0x26,
      "left": 0x25, "right": 0x27, "backspace": 0x08, "f1": 0x70, "f2": 0x71}
for _c in "abcdefghijklmnopqrstuvwxyz0123456789":
    VK[_c] = ord(_c.upper())


def windows_of(pid):
    found = []

    def cb(hwnd, _):
        p = wt.DWORD()
        user32.GetWindowThreadProcessId(hwnd, ctypes.byref(p))
        if p.value == pid:
            cls = ctypes.create_unicode_buffer(256)
            title = ctypes.create_unicode_buffer(512)
            user32.GetClassNameW(hwnd, cls, 256)
            user32.GetWindowTextW(hwnd, title, 512)
            visible = bool(user32.IsWindowVisible(hwnd))
            found.append({"hwnd": hwnd, "cls": cls.value, "title": title.value, "visible": visible})
        return True

    user32.EnumWindows(ctypes.WINFUNCTYPE(ctypes.c_bool, wt.HWND, wt.LPARAM)(cb), 0)
    return found


def rect(hwnd):
    r = wt.RECT()
    user32.GetWindowRect(hwnd, ctypes.byref(r))
    return r.left, r.top, r.right, r.bottom


def pick_window(pid):
    ws = windows_of(pid)
    vis = [w for w in ws if w["visible"] and w["title"]]
    eng = [w for w in vis if w["cls"] == "Engine"]
    cand = eng or vis
    best = None
    for w in cand:
        l, t, r, b = rect(w["hwnd"])
        area = (r - l) * (b - t)
        if area > 0 and (best is None or area > best[0]):
            best = (area, w)
    return (best[1] if best else None), ws


def activate(hwnd):
    user32.ShowWindow(hwnd, 9)
    user32.keybd_event(0x12, 0, 0, 0)
    user32.keybd_event(0x12, 0, 2, 0)
    user32.SetForegroundWindow(hwnd)
    user32.BringWindowToTop(hwnd)
    user32.SetActiveWindow(hwnd)
    time.sleep(0.35)
    fg = user32.GetForegroundWindow()
    return fg == hwnd, fg


def click(hwnd, x, y):
    # 并行 GUI 测试会抢焦点：直接向本窗口投递鼠标消息（不依赖前台）。
    lp = ((int(y) & 0xFFFF) << 16) | (int(x) & 0xFFFF)
    user32.PostMessageW(hwnd, 0x0200, 0, lp)          # WM_MOUSEMOVE
    time.sleep(0.08)
    user32.PostMessageW(hwnd, 0x0201, 1, lp)          # WM_LBUTTONDOWN (MK_LBUTTON)
    time.sleep(0.09)
    user32.PostMessageW(hwnd, 0x0202, 0, lp)          # WM_LBUTTONUP


def screenshot_window(hwnd, path):
    """PrintWindow(PW_RENDERFULLCONTENT) 抓本窗口自身像素，不受其它 agent 窗口遮挡影响。"""
    l, t, r, b = rect(hwnd)
    w, h = r - l, b - t
    gdi32 = ctypes.windll.gdi32
    hdc_win = user32.GetWindowDC(hwnd)
    hdc_mem = gdi32.CreateCompatibleDC(hdc_win)
    hbmp = gdi32.CreateCompatibleBitmap(hdc_win, w, h)
    gdi32.SelectObject(hdc_mem, hbmp)
    ok = user32.PrintWindow(hwnd, hdc_mem, 2)

    class BITMAPINFOHEADER(ctypes.Structure):
        _fields_ = [("biSize", wt.DWORD), ("biWidth", wt.LONG), ("biHeight", wt.LONG),
                    ("biPlanes", wt.WORD), ("biBitCount", wt.WORD), ("biCompression", wt.DWORD),
                    ("biSizeImage", wt.DWORD), ("biXPelsPerMeter", wt.LONG),
                    ("biYPelsPerMeter", wt.LONG), ("biClrUsed", wt.DWORD), ("biClrImportant", wt.DWORD)]
    bi = BITMAPINFOHEADER()
    bi.biSize = ctypes.sizeof(BITMAPINFOHEADER)
    bi.biWidth, bi.biHeight = w, -h
    bi.biPlanes, bi.biBitCount, bi.biCompression = 1, 32, 0
    buf = ctypes.create_string_buffer(w * h * 4)
    gdi32.GetDIBits(hdc_mem, hbmp, 0, h, buf, ctypes.byref(bi), 0)
    gdi32.DeleteObject(hbmp)
    gdi32.DeleteDC(hdc_mem)
    user32.ReleaseDC(hwnd, hdc_win)
    im = Image.frombuffer("RGBA", (w, h), buf, "raw", "BGRA", 0, 1).convert("RGB")
    if ok:
        im.save(path)
    return bool(ok), im


def wheel(hwnd, x, y, notches):
    """notches>0 向上滚，<0 向下滚（每次 -120）。"""
    l, t, _, _ = rect(hwnd)
    user32.SetCursorPos(l + x, t + y)
    time.sleep(0.15)
    for _ in range(abs(int(notches))):
        user32.mouse_event(0x0800, 0, 0, ctypes.c_uint32(-120 if notches < 0 else 120).value, 0)
        time.sleep(0.08)


def key(vk):
    user32.keybd_event(vk, 0, 0, 0)
    time.sleep(0.07)
    user32.keybd_event(vk, 0, 2, 0)


def ocr(path, lang):
    try:
        r = subprocess.run([OCR, path, lang], capture_output=True, timeout=45)
        txt = r.stdout.decode("utf-8", "replace")
        err = r.stderr.decode("utf-8", "replace")
        with open(os.path.splitext(path)[0] + f".ocr-{lang}.txt", "w", encoding="utf-8") as f:
            f.write(txt)
            if err.strip():
                f.write("\n[stderr]\n" + err)
        text = ""
        for line in txt.splitlines():
            if line.startswith("TEXT="):
                text = line[len("TEXT="):]
        return {"text": text, "ok": r.returncode == 0, "returncode": r.returncode}
    except Exception as e:
        return {"text": "", "ok": False, "error": str(e)}


def img_stats(im):
    rgb = im.convert("RGB")
    small = rgb.resize((max(1, rgb.width // 4), max(1, rgb.height // 4)))
    px = list(small.getdata())
    n = len(px)
    lum = [0.2126 * r + 0.7152 * g + 0.0722 * b for r, g, b in px]
    mean = sum(lum) / n
    var = sum((v - mean) ** 2 for v in lum) / n
    nonblack = sum(1 for v in lum if v > 12) / n
    bright = sum(1 for v in lum if v > 128) / n
    colors = len(set((r // 16, g // 16, b // 16) for r, g, b in px))
    return {"w": rgb.width, "h": rgb.height, "meanLuma": round(mean, 2), "stdLuma": round(var ** 0.5, 2),
            "nonBlackRatio": round(nonblack, 4), "brightRatio": round(bright, 4), "quantColors": colors}


def read_text_tail(path, limit=4000):
    try:
        with open(path, "rb") as f:
            data = f.read()
        return data[-limit:].decode("utf-8", "replace")
    except Exception as e:
        return f"<read error {e}>"


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--exe", required=True)
    ap.add_argument("--appdata", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--times", default="5,10,15,20,30")
    ap.add_argument("--args", default="--windowed --resolution 1024x576")
    ap.add_argument("--actions", default="")
    ap.add_argument("--close-at-end", action="store_true")
    ap.add_argument("--wait-after-close", type=float, default=6.0)
    ap.add_argument("--kill-grace", type=float, default=1.0)
    args = ap.parse_args()

    os.makedirs(args.out, exist_ok=True)
    os.makedirs(os.path.join(args.appdata, "LocalAppData"), exist_ok=True)
    os.makedirs(os.path.join(args.appdata, "Temp"), exist_ok=True)
    env = dict(os.environ)
    env["APPDATA"] = os.path.abspath(args.appdata)
    env["LOCALAPPDATA"] = os.path.join(os.path.abspath(args.appdata), "LocalAppData")
    env["TEMP"] = env["TMP"] = os.path.join(os.path.abspath(args.appdata), "Temp")
    exe = os.path.abspath(args.exe)
    outlog = os.path.join(args.out, "stdout.txt")
    errlog = os.path.join(args.out, "stderr.txt")
    logf = open(outlog, "wb")
    errf = open(errlog, "wb")
    cmd = [exe] + (args.args.split() if args.args.strip() else [])
    t0 = time.time()
    p = subprocess.Popen(cmd, cwd=os.path.dirname(exe), env=env, stdout=logf, stderr=errf)
    popen_elapsed = round(time.time() - t0, 2)
    t0 = time.time()  # 之后的 t 以 Popen 返回（进程已创建）为基准
    summary = {"exe": exe, "args": args.args, "pid": p.pid, "startedAt": time.strftime("%H:%M:%S"),
               "popenElapsedSeconds": popen_elapsed, "events": []}
    times = [float(x) for x in args.times.split(",") if x.strip()]
    acts = []
    for a in args.actions.split(";"):
        a = a.strip()
        if a:
            t, _, rest = a.partition(":")
            acts.append((float(t), rest))
    acts.sort()
    ai = 0
    hwnd = None
    try:
        for target in times:
            # 到点前执行动作
            while ai < len(acts) and acts[ai][0] <= target:
                at, act = acts[ai]
                wait = at - (time.time() - t0)
                if wait > 0:
                    time.sleep(wait)
                if p.poll() is not None:
                    break
                w, _ = pick_window(p.pid)
                if w:
                    hwnd = w["hwnd"]
                    activate(hwnd)
                    op, _, val = act.partition(":")
                    if op == "click":
                        x, y = [int(v) for v in val.split(",")]
                        click(hwnd, x, y)
                    elif op == "key":
                        key(VK[val.lower()])
                    elif op == "dclick":
                        x, y = [int(v) for v in val.split(",")]
                        click(hwnd, x, y); time.sleep(0.08); click(hwnd, x, y)
                    elif op == "wheel":
                        x, y, n = [int(v) for v in val.split(",")]
                        wheel(hwnd, x, y, n)
                    elif op == "close":
                        user32.PostMessageW(hwnd, 0x0010, 0, 0)
                    summary["events"].append({"t": round(time.time() - t0, 2), "action": act, "sent": True})
                ai += 1
            wait = target - (time.time() - t0)
            if wait > 0:
                time.sleep(wait)
            rc = p.poll()
            ev = {"t": round(time.time() - t0, 2), "target": target, "alive": rc is None, "exitCode": rc}
            if rc is None:
                w, allw = pick_window(p.pid)
                ev["windows"] = [{"cls": x["cls"], "title": x["title"], "visible": x["visible"]} for x in allw if x["visible"]]
                if w:
                    hwnd = w["hwnd"]
                    l, t, r, b = rect(hwnd)
                    ev["window"] = {"hwnd": hex(hwnd), "class": w["cls"], "title": w["title"],
                                    "rect": [l, t, r, b], "size": [r - l, b - t]}
                    ok, fg = activate(hwnd)
                    ev["foreground"] = ok
                    shot = os.path.join(args.out, f"shot-t{target:g}.png")
                    try:
                        pw_ok, im = screenshot_window(hwnd, shot)
                        ev["capture"] = "PrintWindow" if pw_ok else "ImageGrab"
                        if not pw_ok:
                            im = ImageGrab.grab(bbox=(l, t, r, b), all_screens=True)
                            im.save(shot)
                        ev["shot"] = os.path.basename(shot)
                        ev["pixels"] = img_stats(im)
                        if ok or ev.get("capture") == "PrintWindow":
                            ev["ocr_zh"] = ocr(shot, "zh-Hans-CN")
                            ev["ocr_en"] = ocr(shot, "en-US")
                            zt = ev["ocr_zh"].get("text", "").replace(" ", "")
                            ev["markerHits"] = {m: (m in zt) for m in ("汉化", "测试文本", "【中】", "汉化测试文本")}
                            ev["cjkCount"] = sum(1 for ch in zt if "\u4e00" <= ch <= "\u9fff")
                    except Exception as e:
                        ev["shotError"] = str(e)
                else:
                    ev["window"] = None
            summary["events"].append(ev)
            # 退出后不再等待后续时间点
            if rc is not None:
                break
        # 结束时状态
        rc = p.poll()
        summary["beforeClose"] = {"alive": rc is None, "exitCode": rc}
        if rc is None and args.close_at_end and hwnd:
            w, _ = pick_window(p.pid)
            if w:
                hwnd = w["hwnd"]
                user32.PostMessageW(hwnd, 0x0010, 0, 0)  # WM_CLOSE
                summary["closeSent"] = True
                deadline = time.time() + args.wait_after_close
                while time.time() < deadline and p.poll() is None:
                    time.sleep(0.25)
                summary["afterClose"] = {"alive": p.poll() is None, "exitCode": p.poll(),
                                          "waitedSeconds": round(args.wait_after_close - max(0, deadline - time.time()), 2)}
        if p.poll() is None:
            summary["killedByHarness"] = True
            subprocess.run(["taskkill", "/PID", str(p.pid), "/T", "/F"], stdout=subprocess.DEVNULL,
                           stderr=subprocess.DEVNULL, timeout=10)
            try:
                p.wait(timeout=5)
            except Exception:
                pass
        summary["final"] = {"alive": p.poll() is None, "exitCode": p.poll()}
    finally:
        try:
            logf.close(); errf.close()
        except Exception:
            pass
        if p.poll() is None:
            subprocess.run(["taskkill", "/PID", str(p.pid), "/T", "/F"], stdout=subprocess.DEVNULL,
                           stderr=subprocess.DEVNULL, timeout=10)
    summary["stdoutTail"] = read_text_tail(outlog)
    summary["stderrTail"] = read_text_tail(errlog)
    with open(os.path.join(args.out, "observe-summary.json"), "w", encoding="utf-8") as f:
        json.dump(summary, f, ensure_ascii=False, indent=2)
    print(json.dumps({k: summary[k] for k in summary if k not in ("stdoutTail", "stderrTail")}, ensure_ascii=False))
    if summary["stderrTail"].strip():
        print("STDERR_TAIL:", summary["stderrTail"][-1200:])
    if summary["stdoutTail"].strip():
        print("STDOUT_TAIL:", summary["stdoutTail"][-600:])
    return 0


if __name__ == "__main__":
    sys.exit(main())
