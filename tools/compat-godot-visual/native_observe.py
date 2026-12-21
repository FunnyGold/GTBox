"""只读 Label::set_text 观测 + 前台输入（安全副本诊断用，非画面证明）。
用现有 experimental/godot_bridge/out/gtbox_inject64.exe 启动隔离安全副本并记录 set_text，
同时由本脚本对窗口发真实 Enter/Space/点击并截屏。不修改任何游戏/译文文件。
用法: python native_observe.py --exe <安全副本 exe> --appdata <隔离 APPDATA> --out <输出目录> [--observe-ms 42000]
"""
import argparse, ctypes, ctypes.wintypes as wt, json, os, subprocess, sys, time, shutil
from PIL import ImageGrab

REPO = r"E:\Downloads\DeepSeek\GTBox"
INJ = os.path.join(REPO, r"experimental\godot_bridge\out\gtbox_inject64.exe")
DLL = os.path.join(REPO, r"experimental\godot_bridge\out\gtbox_godot_bridge.dll")
user32 = ctypes.windll.user32
user32.SetProcessDPIAware()
VK = {"enter": 0x0D, "space": 0x20, "escape": 0x1B, "tab": 0x09, "down": 0x28, "up": 0x26, "left": 0x25, "right": 0x27}


def list_engines():
    out = []
    proc = ctypes.WINFUNCTYPE(ctypes.c_bool, wt.HWND, wt.LPARAM)

    def cb(hwnd, _):
        if not user32.IsWindowVisible(hwnd):
            return True
        cls = ctypes.create_unicode_buffer(256); title = ctypes.create_unicode_buffer(256)
        user32.GetClassNameW(hwnd, cls, 256); user32.GetWindowTextW(hwnd, title, 256)
        if cls.value == "Engine":
            p = wt.DWORD(); user32.GetWindowThreadProcessId(hwnd, ctypes.byref(p))
            out.append((hwnd, p.value, title.value))
        return True
    user32.EnumWindows(proc(cb), 0)
    return out


def rect(hwnd):
    r = wt.RECT(); user32.GetWindowRect(hwnd, ctypes.byref(r)); return r.left, r.top, r.right, r.bottom


def activate(hwnd):
    user32.ShowWindow(hwnd, 9)
    user32.keybd_event(0x12, 0, 0, 0); user32.keybd_event(0x12, 0, 2, 0)
    user32.SetForegroundWindow(hwnd); user32.BringWindowToTop(hwnd); user32.SetActiveWindow(hwnd)
    time.sleep(0.35)
    return user32.GetForegroundWindow() == hwnd


def grab(hwnd, path):
    l, t, r, b = rect(hwnd)
    ImageGrab.grab(bbox=(l, t, r, b), all_screens=True).save(path)


def key(name):
    vk = VK[name]; user32.keybd_event(vk, 0, 0, 0); time.sleep(0.06); user32.keybd_event(vk, 0, 2, 0); time.sleep(0.08)


def click(hwnd, x, y):
    l, t, _, _ = rect(hwnd); user32.SetCursorPos(l + x, t + y); time.sleep(0.10)
    user32.mouse_event(0x0002, 0, 0, 0, 0); time.sleep(0.06); user32.mouse_event(0x0004, 0, 0, 0, 0)


def drag(hwnd, x1, y1, x2, y2, dur=0.9):
    l, t, _, _ = rect(hwnd); user32.SetCursorPos(l + x1, t + y1); time.sleep(0.12)
    user32.mouse_event(0x0002, 0, 0, 0, 0); time.sleep(0.1)
    for i in range(1, 17):
        user32.SetCursorPos(l + int(x1 + (x2 - x1) * i / 16), t + int(y1 + (y2 - y1) * i / 16)); time.sleep(dur / 16)
    time.sleep(0.15); user32.mouse_event(0x0004, 0, 0, 0, 0)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--exe", required=True); ap.add_argument("--appdata", required=True); ap.add_argument("--out", required=True)
    ap.add_argument("--observe-ms", type=int, default=42000)
    args = ap.parse_args()
    os.makedirs(args.out, exist_ok=True)
    for f in ("capture.jsonl", "receipt.jsonl", "injection.json"):
        p = os.path.join(args.out, f)
        if os.path.exists(p): os.remove(p)
    env = dict(os.environ); env["APPDATA"] = os.path.abspath(args.appdata)
    env["LOCALAPPDATA"] = os.path.join(os.path.abspath(args.appdata), "LocalAppData")
    before = {x[0] for x in list_engines()}
    fo = open(os.path.join(args.out, "injector.out"), "wb"); fe = open(os.path.join(args.out, "injector.err"), "wb")
    cmd = [INJ, "--exe", os.path.abspath(args.exe), "--dll", DLL, "--receipt", os.path.join(args.out, "receipt.jsonl"),
           "--capture", os.path.join(args.out, "capture.jsonl"), "--report", os.path.join(args.out, "injection.json"),
           "--observe-ms", str(args.observe_ms), "--early-inject", "--graceful-unload",
           "--args", "--windowed --resolution 1024x576", "--env", "APPDATA=" + env["APPDATA"], "--env", "LOCALAPPDATA=" + env["LOCALAPPDATA"]]
    t0 = time.time()
    inj = subprocess.Popen(cmd, stdout=fo, stderr=fe, env=env)
    hwnd = None; pid = None
    for _ in range(150):
        time.sleep(0.25)
        new = [x for x in list_engines() if x[0] not in before]
        pones = [x for x in new if x[2] == "Pone"]
        if pones:
            hwnd, pid, title = pones[0]; break
    if not hwnd:
        print("NO_WINDOW; injector poll", inj.poll()); inj.wait(timeout=10); return 2
    print(f"pid={pid} hwnd=0x{hwnd:X} window_after={time.time()-t0:.1f}s", flush=True)
    log = open(os.path.join(args.out, "inputs.jsonl"), "w", encoding="utf-8")
    n = [0]

    def shot(label):
        time.sleep(0.55); ok = activate(hwnd)
        path = os.path.join(args.out, f"{n[0]:02d}-{label}.png"); grab(hwnd, path); n[0] += 1
        log.write(json.dumps({"t": round(time.time() - t0, 2), "label": label, "fg": ok, "shot": os.path.basename(path)}, ensure_ascii=False) + "\n"); log.flush()
        print(f"t={time.time()-t0:.1f} shot {label} fg={ok}", flush=True)

    shot("t-base")
    actions = [("enter1", "key", "enter"), ("space1", "key", "space"), ("enter2", "key", "enter"),
               ("click520-340", "click", (520, 340)), ("space2", "key", "space"), ("enter3", "key", "enter"),
               ("enter4", "key", "enter"), ("space3", "key", "space"), ("enter5", "key", "enter")]
    for label, op, val in actions:
        activate(hwnd)
        if op == "key":
            if val == "enter": key("enter")
            elif val == "space": key("space")
        elif op == "click":
            click(hwnd, *val)
        elif op == "drag":
            drag(hwnd, *val)
        shot(label)
    # 等注入器结束、卸载
    try:
        inj.wait(timeout=max(5, args.observe_ms / 1000 + 15))
    except Exception:
        inj.kill()
    log.close()
    print("injector_exit", inj.poll(), "elapsed", round(time.time() - t0, 1))
    # 汇总 capture
    cap = os.path.join(args.out, "capture.jsonl")
    if os.path.exists(cap):
        texts = []
        for l in open(cap, encoding="utf-8"):
            try:
                e = json.loads(l)
                if e.get("event") == "text_captured" and e.get("text") and e.get("text") != "hide":
                    texts.append((e.get("call_index"), e.get("text")))
            except Exception:
                pass
        uniq = []
        seen = set()
        for idx, t in texts:
            if t not in seen:
                seen.add(t); uniq.append((idx, t))
        print("capture_events_nonhide", len(texts), "unique", len(uniq))
        for idx, t in uniq:
            print(f"  #{idx}: {t[:140]!r}")
        open(os.path.join(args.out, "capture-unique.txt"), "w", encoding="utf-8").write("\n".join(f"#{i}\t{t}" for i, t in uniq))
    print("done")
    return 0


if __name__ == "__main__":
    sys.exit(main())
