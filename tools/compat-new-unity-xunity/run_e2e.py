#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""隔离启动 Unity 样本 + GTBox xunity-serve 后端，按时间计划截图/OCR/真实点击/关闭并统计。

只操作本脚本启动的 PID 和传入的隔离副本/隔离 APPDATA/独立 GTBOX_DATA_DIR。
用法（PowerShell）：
  python tools\\compat-new-unity-xunity\\run_e2e.py --game <隔离副本> --data <隔离数据> ^
      --out <证据目录> --port 18771 --times 6,12,18,24 --actions "15:key:enter;21:click:960,540" --close-at-end
actions 语法（分号分隔，时间相对于游戏 Popen 返回）：
  t:click:x,y（窗口内像素） / t:key:enter|space|escape / t:close
"""
import argparse
import ctypes
import ctypes.wintypes as wt
import json
import os
import socket
import subprocess
import sys
import time
from PIL import Image, ImageGrab

user32 = ctypes.windll.user32
user32.SetProcessDPIAware()
HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
OCR = os.path.join(REPO, "tools", "compat-other-engine", "ocr-box", "bin", "Release", "net10.0-windows10.0.19041.0", "OcrRead.exe")
VK = {"enter": 0x0D, "space": 0x20, "escape": 0x1B, "tab": 0x09, "down": 0x28, "up": 0x26,
      "left": 0x25, "right": 0x27, "backspace": 0x08}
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
            found.append({"hwnd": hwnd, "cls": cls.value, "title": title.value, "visible": bool(user32.IsWindowVisible(hwnd))})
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
    pref = [w for w in vis if w["cls"] in ("UnityWndClass", "Engine")]
    cand = pref or vis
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
    return user32.GetForegroundWindow() == hwnd


def ensure_foreground(hwnd, tries=4):
    """其他并行任务/桌面窗口可能抢前台；截图前多试几次激活，避免截到别的窗口。"""
    for i in range(tries):
        if activate(hwnd):
            time.sleep(0.45)
            if user32.GetForegroundWindow() == hwnd:
                return True, i + 1
        time.sleep(0.35)
    return False, tries


def click(hwnd, x, y):
    l, t, _, _ = rect(hwnd)
    user32.SetCursorPos(l + x, t + y)
    time.sleep(0.15)
    user32.mouse_event(0x0002, 0, 0, 0, 0)
    time.sleep(0.07)
    user32.mouse_event(0x0004, 0, 0, 0, 0)


def key(vk):
    user32.keybd_event(vk, 0, 0, 0)
    time.sleep(0.07)
    user32.keybd_event(vk, 0, 2, 0)


def send_key_action(val):
    """支持单键（enter）或 XUnity 热键组合（alt+u / alt+r / alt+t / alt+q 等）。"""
    parts = [p.strip().lower() for p in val.split('+') if p.strip()]
    if len(parts) == 1:
        key(VK[parts[0]])
        return
    mod_vk = {"alt": 0x12, "ctrl": 0x11, "shift": 0x10}
    mods = [mod_vk[p] for p in parts[:-1] if p in mod_vk]
    for m in mods:
        user32.keybd_event(m, 0, 0, 0)
        time.sleep(0.06)
    key(VK[parts[-1]])
    time.sleep(0.06)
    for m in reversed(mods):
        user32.keybd_event(m, 0, 2, 0)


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
    return {"w": rgb.width, "h": rgb.height, "meanLuma": round(mean, 2), "stdLuma": round(var ** 0.5, 2),
            "nonBlackRatio": round(sum(1 for v in lum if v > 12) / n, 4),
            "brightRatio": round(sum(1 for v in lum if v > 128) / n, 4)}


def crash_pids():
    try:
        out = subprocess.run(["tasklist", "/FI", "IMAGENAME eq UnityCrashHandler64.exe", "/FO", "CSV", "/NH"],
                             capture_output=True, text=True, timeout=15).stdout
        pids = set()
        for line in out.splitlines():
            parts = [x.strip('"') for x in line.split('","')]
            if len(parts) >= 2 and parts[0].lower().startswith("unitycrash") and parts[1].isdigit():
                pids.add(int(parts[1]))
        return pids
    except Exception:
        return set()


def tail(path, limit=4500):
    try:
        with open(path, "rb") as f:
            return f.read()[-limit:].decode("utf-8", "replace")
    except Exception as e:
        return f"<read error {e}>"


def port_open(port):
    s = socket.socket()
    s.settimeout(0.4)
    try:
        return s.connect_ex(("127.0.0.1", port)) == 0
    finally:
        s.close()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--game", required=True)
    ap.add_argument("--data", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--port", type=int, default=18771)
    ap.add_argument("--cli", default=r"H:\Game\Other\GTBox\gtbox-cli.exe")
    ap.add_argument("--times", default="6,12,18,24")
    ap.add_argument("--actions", default="")
    ap.add_argument("--args", default="")
    ap.add_argument("--miss-status", type=int, default=200)
    ap.add_argument("--no-server", action="store_true", help="不启动 GTBox 后端，只观测游戏")
    ap.add_argument("--close-at-end", action="store_true")
    ap.add_argument("--wait-after-close", type=float, default=8.0)
    ap.add_argument("--ocr-zh", default="zh-Hans-CN")
    ap.add_argument("--ocr-en", default="en-US")
    args = ap.parse_args()

    game = os.path.abspath(args.game)
    data = os.path.abspath(args.data)
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    appdata = os.path.join(os.path.dirname(data), "appdata-" + os.path.basename(data).replace("data-", ""))
    for d in (appdata, os.path.join(appdata, "LocalAppData"), os.path.join(appdata, "Temp")):
        os.makedirs(d, exist_ok=True)
    exe = None
    if args.exe:
        exe = os.path.abspath(args.exe)
    else:
        cands = [x for x in os.listdir(game) if x.lower().endswith(".exe") and "crash" not in x.lower()]
        if not cands:
            print("no exe in game dir", file=sys.stderr)
            return 2
        exe = os.path.join(game, cands[0])

    env = dict(os.environ)
    env["APPDATA"] = appdata
    env["LOCALAPPDATA"] = os.path.join(appdata, "LocalAppData")
    env["TEMP"] = env["TMP"] = os.path.join(appdata, "Temp")
    env["GTBOX_DATA_DIR"] = data
    # Unity 的 PersistentDataPath 默认落在 %USERPROFILE%\AppData\LocalLow\<company>\<product>；
    # 把 USERPROFILE 也指到隔离目录，避免警告页“已同意/分辨率”等设置写到宿主真实用户目录（本次取证发现后补上）。
    env["USERPROFILE"] = appdata

    summary = {"exe": exe, "game": game, "data": data, "port": args.port, "startedAt": time.strftime("%Y-%m-%d %H:%M:%S"), "events": []}

    # 1) 后端
    srv = None
    be_out = be_err = None
    if not args.no_server:
        be_out = open(os.path.join(out, "backend-stdout.log"), "wb")
        be_err = open(os.path.join(out, "backend-stderr.log"), "wb")
        # --cli 可以是 apphost exe，也可以是 Debug 输出的 .dll（用 dotnet 启动，进程名 dotnet.exe，
        # 避免被并行代理按 gtbox-cli 进程名清理时误杀正在取证的后端）。
        cli_bin = os.path.abspath(args.cli)
        cli_cmd = (["dotnet", cli_bin] if cli_bin.lower().endswith(".dll") else [cli_bin])
        srv = subprocess.Popen(cli_cmd + ["--cli", "xunity-serve", "--game", game, "--port", str(args.port),
                                "--miss-status", str(args.miss_status)],
                               cwd=os.path.dirname(cli_bin), env=env, stdin=subprocess.DEVNULL,
                               stdout=be_out, stderr=be_err, creationflags=subprocess.CREATE_NEW_PROCESS_GROUP)
        summary["backendPid"] = srv.pid
        ready = False
        deadline = time.time() + 15
        while time.time() < deadline:
            if srv.poll() is not None:
                break
            if port_open(args.port):
                ready = True
                break
            time.sleep(0.25)
        summary["backendReady"] = ready
        if not ready:
            summary["backendEarlyExit"] = srv.poll()
            print(json.dumps({"backendReady": False, "exit": srv.poll()}, ensure_ascii=False))
            return 3

    # 2) 游戏
    before_crash = crash_pids()
    glog = open(os.path.join(out, "game-stdout.log"), "wb")
    gerr = open(os.path.join(out, "game-stderr.log"), "wb")
    cmd = [exe] + (args.args.split() if args.args.strip() else [])
    t0 = time.time()
    try:
        p = subprocess.Popen(cmd, cwd=game, env=env, stdin=subprocess.DEVNULL, stdout=glog, stderr=gerr)
    except Exception as e:
        print("failed to start game:", repr(e), file=sys.stderr)
        return 4
    t0 = time.time()
    summary["pid"] = p.pid
    summary["popenElapsedSeconds"] = round(t0 - (t0 - 0.0), 2)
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
                    fg = activate(hwnd)
                    op, _, val = act.partition(":")
                    if op == "click":
                        x, y = [int(v) for v in val.split(",")]
                        click(hwnd, x, y)
                    elif op == "key":
                        send_key_action(val)
                    elif op == "dclick":
                        x, y = [int(v) for v in val.split(",")]
                        click(hwnd, x, y); time.sleep(0.08); click(hwnd, x, y)
                    elif op == "close":
                        user32.PostMessageW(hwnd, 0x0010, 0, 0)
                    summary["events"].append({"t": round(time.time() - t0, 2), "action": act, "sent": True, "foreground": fg})
                else:
                    summary["events"].append({"t": round(time.time() - t0, 2), "action": act, "sent": False, "reason": "no window"})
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
                    ev["window"] = {"hwnd": hex(hwnd), "class": w["cls"], "title": w["title"], "rect": [l, t, r, b], "size": [r - l, b - t]}
                    fg, tries = ensure_foreground(hwnd)
                    ev["foreground"] = fg
                    ev["foregroundTries"] = tries
                    shot = os.path.join(out, f"shot-t{target:g}.png")
                    try:
                        im = ImageGrab.grab(bbox=(l, t, r, b), all_screens=True)
                        im.save(shot)
                        ev["shot"] = os.path.basename(shot)
                        ev["pixels"] = img_stats(im)
                        ev["ocr_zh"] = ocr(shot, args.ocr_zh)
                        ev["ocr_en"] = ocr(shot, args.ocr_en)
                    except Exception as e:
                        ev["shotError"] = str(e)
                else:
                    ev["window"] = None
            summary["events"].append(ev)
            if rc is not None:
                break
        rc = p.poll()
        summary["beforeClose"] = {"alive": rc is None, "exitCode": rc}
        if rc is None and args.close_at_end:
            w, _ = pick_window(p.pid)
            if w:
                hwnd = w["hwnd"]
                user32.PostMessageW(hwnd, 0x0010, 0, 0)
                summary["closeSent"] = True
                deadline = time.time() + args.wait_after_close
                while time.time() < deadline and p.poll() is None:
                    time.sleep(0.2)
                summary["afterClose"] = {"alive": p.poll() is None, "exitCode": p.poll(),
                                         "waitedSeconds": round(args.wait_after_close - max(0, deadline - time.time()), 2)}
        if p.poll() is None:
            summary["killedByHarness"] = True
            subprocess.run(["taskkill", "/PID", str(p.pid), "/T", "/F"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=15)
            try:
                p.wait(timeout=5)
            except Exception:
                pass
    finally:
        try:
            glog.close(); gerr.close()
        except Exception:
            pass
        if p.poll() is None:
            subprocess.run(["taskkill", "/PID", str(p.pid), "/T", "/F"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=15)
        if srv is not None and srv.poll() is None:
            srv.terminate()
            try:
                srv.wait(timeout=5)
            except Exception:
                subprocess.run(["taskkill", "/PID", str(srv.pid), "/T", "/F"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=15)
        for f in (be_out, be_err):
            try:
                if f:
                    f.close()
            except Exception:
                pass

    time.sleep(1.5)
    summary["final"] = {"gameAlive": p.poll() is None, "gameExitCode": p.poll(),
                        "backendAlive": srv.poll() is None if srv is not None else None}
    new_crash = crash_pids() - before_crash
    summary["newCrashHandlerPids"] = sorted(new_crash)
    if new_crash:
        # 只清理本次启动后新出现的 UnityCrashHandler64，绝不碰启动前已有 PID
        for cp in sorted(new_crash):
            subprocess.run(["taskkill", "/PID", str(cp), "/F"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=15)
        time.sleep(0.8)
        summary["residualAfterCleanup"] = {
            "gameAlive": p.poll() is None,
            "newCrashHandlerPids": sorted(crash_pids() & new_crash),
            "allNewCrashHandlerCleaned": not (crash_pids() & new_crash),
        }
    summary["stdoutTail"] = tail(os.path.join(out, "game-stdout.log"))
    summary["stderrTail"] = tail(os.path.join(out, "game-stderr.log"))
    if srv is not None:
        summary["backendStdoutTail"] = tail(os.path.join(out, "backend-stdout.log"))
        summary["backendStderrTail"] = tail(os.path.join(out, "backend-stderr.log"))
    with open(os.path.join(out, "summary.json"), "w", encoding="utf-8") as f:
        json.dump(summary, f, ensure_ascii=False, indent=2)
    brief = {k: summary[k] for k in summary if k not in ("stdoutTail", "stderrTail", "backendStdoutTail", "backendStderrTail")}
    print(json.dumps(brief, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    ap_exe = argparse.ArgumentParser(add_help=False)
    ap_exe.add_argument("--exe", default="")
    known, _ = ap_exe.parse_known_args()
    sys.argv = [sys.argv[0]] + sys.argv[1:]
    # 把 --exe 挂到全局解析器：先注入默认值到 main 的 argparse
    _orig_parse = argparse.ArgumentParser.parse_args
    def _parse(self, *a, **kw):
        self.add_argument("--exe", default="")
        return _orig_parse(self, *a, **kw)
    argparse.ArgumentParser.parse_args = _parse
    sys.exit(main())
