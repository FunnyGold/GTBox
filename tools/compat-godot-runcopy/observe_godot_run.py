#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""BDCC/Godot run-copy 启动诊断观察器（只操作本脚本启动的进程树）。

与旧 observe_i18n.py 的差异：
  1) Popen 放在后台线程计时：即使 CreateProcess 阻塞（旧记录 30.43 s），主线程仍每 0.25 s 采样；
  2) 不要求窗口标题非空：只要可见的 Engine 窗口出现就记录几何/截图/OCR（旧脚本把空标题窗口丢掉）；
  3) 同时记录同名进程树（PID/PPID/线程/CPU/工作集）、stdout/stderr 增量，判断是加载慢还是卡死；
  4) 观察窗默认 150 s，标题就绪后仍可继续跑 --settle 秒再发 WM_CLOSE；只在结束时清理自己的进程树。

隔离：cwd=exe 所在目录；APPDATA/LOCALAPPDATA/TEMP/USERPROFILE? 仅重定向 AppData 与 TEMP（不改 USERPROFILE）。
用法:
  python observe_godot_run.py --exe <副本 exe> --label run-copy --appdata <runtime 子目录> --out <screenshots 子目录>
      [--args "--windowed"] [--duration 150] [--settle 8] [--ocr-every 15]
"""
import argparse
import ctypes
import ctypes.wintypes as wt
import json
import os
import subprocess
import sys
import threading
import time
import traceback
from PIL import Image, ImageGrab

user32 = ctypes.windll.user32
user32.SetProcessDPIAware()
try:
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    sys.stderr.reconfigure(encoding="utf-8", errors="replace")
except Exception:
    pass
k32 = ctypes.windll.kernel32
OCR = r"E:\Downloads\DeepSeek\gtbox-compat-20261221\other\tools\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe"

TH32CS_SNAPPROCESS = 0x00000002
PROCESS_QUERY_LIMITED_INFORMATION = 0x1000
PROCESS_VM_READ = 0x0010
INVALID_HANDLE_VALUE = ctypes.c_void_p(-1).value


class PROCESSENTRY32W(ctypes.Structure):
    _fields_ = [("dwSize", wt.DWORD), ("cntUsage", wt.DWORD), ("th32ProcessID", wt.DWORD),
                ("th32DefaultHeapID", ctypes.c_void_p), ("th32ModuleID", wt.DWORD),
                ("cntThreads", wt.DWORD), ("th32ParentProcessID", wt.DWORD),
                ("pcPriClassBase", wt.LONG), ("dwFlags", wt.DWORD), ("szExeFile", wt.WCHAR * 260)]


class PROCESS_MEMORY_COUNTERS(ctypes.Structure):
    _fields_ = [("cb", wt.DWORD), ("PageFaultCount", wt.DWORD), ("PeakWorkingSetSize", ctypes.c_size_t),
                ("WorkingSetSize", ctypes.c_size_t), ("QuotaPeakPagedPoolUsage", ctypes.c_size_t),
                ("QuotaPagedPoolUsage", ctypes.c_size_t), ("QuotaPeakNonPagedPoolUsage", ctypes.c_size_t),
                ("QuotaNonPagedPoolUsage", ctypes.c_size_t), ("PagefileUsage", ctypes.c_size_t),
                ("PeakPagefileUsage", ctypes.c_size_t)]


def snapshot_processes():
    snap = k32.CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0)
    out = []
    if snap == INVALID_HANDLE_VALUE or not snap:
        return out
    try:
        pe = PROCESSENTRY32W()
        pe.dwSize = ctypes.sizeof(PROCESSENTRY32W)
        ok = k32.Process32FirstW(snap, ctypes.byref(pe))
        while ok:
            out.append({"pid": int(pe.th32ProcessID), "ppid": int(pe.th32ParentProcessID),
                        "threads": int(pe.cntThreads), "name": pe.szExeFile})
            ok = k32.Process32NextW(snap, ctypes.byref(pe))
    finally:
        k32.CloseHandle(snap)
    return out


def proc_cpu_ws(pid):
    h = k32.OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_VM_READ, False, int(pid))
    if not h:
        return None
    try:
        ft = [wt.FILETIME() for _ in range(4)]
        ok = k32.GetProcessTimes(h, ctypes.byref(ft[0]), ctypes.byref(ft[1]), ctypes.byref(ft[2]), ctypes.byref(ft[3]))
        cpu = None
        if ok:
            def to_sec(f):
                return ((f.dwHighDateTime << 32) | f.dwLowDateTime) / 1e7
            cpu = round(to_sec(ft[2]) + to_sec(ft[3]), 2)
        mem = None
        try:
            pmc = PROCESS_MEMORY_COUNTERS()
            pmc.cb = ctypes.sizeof(PROCESS_MEMORY_COUNTERS)
            if ctypes.windll.psapi.GetProcessMemoryInfo(h, ctypes.byref(pmc), pmc.cb):
                mem = {"wsMB": round(pmc.WorkingSetSize / 1048576.0, 1), "peakWSMB": round(pmc.PeakWorkingSetSize / 1048576.0, 1)}
        except Exception:
            pass
        return {"cpuSec": cpu, "mem": mem}
    finally:
        k32.CloseHandle(h)


def enum_engine_windows(all_procs=None):
    """所有顶层窗口里 class == Engine 的（不要求标题非空、不要求可见才记录）。"""
    found = []

    def cb(hwnd, _):
        cls = ctypes.create_unicode_buffer(256)
        user32.GetClassNameW(hwnd, cls, 256)
        if cls.value == "Engine":
            pid = wt.DWORD()
            user32.GetWindowThreadProcessId(hwnd, ctypes.byref(pid))
            title = ctypes.create_unicode_buffer(1024)
            user32.GetWindowTextW(hwnd, title, 1024)
            r = wt.RECT()
            user32.GetWindowRect(hwnd, ctypes.byref(r))
            found.append({"hwnd": int(hwnd), "pid": int(pid.value), "cls": cls.value, "title": title.value,
                          "visible": bool(user32.IsWindowVisible(hwnd)), "rect": [r.left, r.top, r.right, r.bottom],
                          "size": [r.right - r.left, r.bottom - r.top]})
        return True

    user32.EnumWindows(ctypes.WINFUNCTYPE(ctypes.c_bool, wt.HWND, wt.LPARAM)(cb), 0)
    return found


def screenshot_window(hwnd, path):
    """PrintWindow(PW_RENDERFULLCONTENT) 独占抓本窗口像素；失败时回退屏幕 bbox。"""
    r = wt.RECT()
    user32.GetWindowRect(hwnd, ctypes.byref(r))
    w, h = r.right - r.left, r.bottom - r.top
    if w <= 0 or h <= 0:
        return False, None, "empty-rect"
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
    how = "PrintWindow"
    if not ok:
        try:
            im = ImageGrab.grab(bbox=(r.left, r.top, r.right, r.bottom), all_screens=True).convert("RGB")
            how = "ImageGrab"
        except Exception as e:
            return False, im, f"PrintWindow-failed:{e}"
    im.save(path)
    return bool(ok), im, how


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


def ocr(path, lang):
    try:
        r = subprocess.run([OCR, path, lang], capture_output=True, timeout=60)
        txt = r.stdout.decode("utf-8", "replace")
        with open(os.path.splitext(path)[0] + f".ocr-{lang}.txt", "w", encoding="utf-8") as f:
            f.write(txt)
        text = ""
        for line in txt.splitlines():
            if line.startswith("TEXT="):
                text = line[len("TEXT="):]
        return {"text": text[:1500], "ok": r.returncode == 0, "returncode": r.returncode}
    except Exception as e:
        return {"text": "", "ok": False, "error": str(e)}


def read_tail(path, limit=8000):
    try:
        with open(path, "rb") as f:
            return f.read()[-limit:].decode("utf-8", "replace")
    except Exception as e:
        return f"<read error {e}>"


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--exe", required=True)
    ap.add_argument("--label", default="run")
    ap.add_argument("--appdata", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--args", default="--windowed")
    ap.add_argument("--duration", type=float, default=150.0, help="从调用 Popen 起算的最长观察秒数")
    ap.add_argument("--settle", type=float, default=8.0, help="首次出现『标题非空的可见 Engine 窗口』后再跑多少秒才关窗")
    ap.add_argument("--sample", type=float, default=0.5)
    ap.add_argument("--ocr-every", type=float, default=15.0)
    ap.add_argument("--close", action="store_true", help="到 settle/duration 后用 WM_CLOSE 关闭并等待退出")
    ap.add_argument("--close-after", type=float, default=10.0)
    ap.add_argument("--no-ocr", action="store_true")
    args = ap.parse_args()

    os.makedirs(args.out, exist_ok=True)
    appdata = os.path.abspath(args.appdata)
    os.makedirs(os.path.join(appdata, "LocalAppData"), exist_ok=True)
    os.makedirs(os.path.join(appdata, "Temp"), exist_ok=True)
    env = dict(os.environ)
    env["APPDATA"] = appdata
    env["LOCALAPPDATA"] = os.path.join(appdata, "LocalAppData")
    env["TEMP"] = env["TMP"] = os.path.join(appdata, "Temp")
    exe = os.path.abspath(args.exe)
    exe_name = os.path.basename(exe).lower()
    exe_dir = os.path.dirname(exe)
    outlog = os.path.join(args.out, "stdout.txt")
    errlog = os.path.join(args.out, "stderr.txt")

    summary = {"label": args.label, "exe": exe, "args": args.args, "startedAt": time.strftime("%Y-%m-%d %H:%M:%S"),
               "timeline": [], "notes": []}
    p_holder = {}
    t0 = time.time()

    def launcher():
        try:
            with open(outlog, "wb") as lf, open(errlog, "wb") as ef:
                tt = time.time()
                p = subprocess.Popen([exe] + (args.args.split() if args.args.strip() else []), cwd=exe_dir, env=env,
                                     stdout=lf, stderr=ef)
                p_holder["p"] = p
                p_holder["popenCallAt"] = round(tt - t0, 3)
                p_holder["popenReturnAt"] = round(time.time() - t0, 3)
        except Exception as e:
            p_holder["popenError"] = repr(e)
            p_holder["popenReturnAt"] = round(time.time() - t0, 3)

    th = threading.Thread(target=launcher, daemon=True)
    th.start()

    root_pid = None
    title_ready_at = None
    first_visible_at = None
    last_ocr = -1e9
    shots = 0
    pending_first_shot = False
    last_title = ""
    last_visible_key = None
    last_state_sig = None
    killed_by = None
    while True:
        now = time.time()
        el = now - t0
        procs = snapshot_processes()
        if root_pid is None and "p" in p_holder:
            root_pid = p_holder["p"].pid
            summary["pid"] = root_pid
        # 同名进程（或 root 的后代）
        same = [x for x in procs if x["name"].lower() == exe_name]
        if root_pid is not None:
            fam_pids = {root_pid}
            changed = True
            while changed:
                changed = False
                for x in procs:
                    if x["ppid"] in fam_pids and x["pid"] not in fam_pids:
                        fam_pids.add(x["pid"]); changed = True
            family = [x for x in procs if x["pid"] in fam_pids]
        else:
            family = []
        wins = enum_engine_windows(procs)
        if root_pid is not None:
            mine = [w for w in wins if w["pid"] in {x["pid"] for x in family}]
        else:
            mine = []
        vis = [w for w in mine if w["visible"]]
        nonempty = [w for w in vis if w["title"]]
        exited = p_holder.get("p") is not None and p_holder["p"].poll() is not None
        rc = p_holder["p"].poll() if p_holder.get("p") is not None else None

        # 事件点：首次可见、标题首次非空/变化、首次 CPU 汇报等
        state_sig = None
        if vis:
            w = max(vis, key=lambda x: max(1, x["size"][0] * x["size"][1]))
            state_sig = (w["pid"], w["visible"], w["title"], tuple(w["size"]))
            if first_visible_at is None:
                first_visible_at = round(el, 2)
                pending_first_shot = True
                summary["timeline"].append({"t": round(el, 2), "event": "first-visible-window", "window": w,
                                            "procs": [{k: x[k] for k in ("pid", "ppid", "threads", "name")} for x in family],
                                            "procStats": {str(x["pid"]): proc_cpu_ws(x["pid"]) for x in family}})
            if nonempty and title_ready_at is None:
                title_ready_at = round(el, 2)
                pending_first_shot = True
                summary["timeline"].append({"t": round(el, 2), "event": "title-ready", "window": w,
                                            "procs": [{k: x[k] for k in ("pid", "ppid", "threads", "name")} for x in family],
                                            "procStats": {str(x["pid"]): proc_cpu_ws(x["pid"]) for x in family}})
        if p_holder.get("popenReturnAt") is not None and not summary.get("popenRecorded"):
            summary["popenRecorded"] = True
            summary["popenCallAt"] = p_holder.get("popenCallAt")
            summary["popenReturnAt"] = p_holder.get("popenReturnAt")
            summary["popenElapsedSeconds"] = round(p_holder["popenReturnAt"] - (p_holder.get("popenCallAt") or 0), 2)
            summary["timeline"].append({"t": round(el, 2), "event": "popen-returned", "pid": root_pid,
                                        "popenElapsed": summary["popenElapsedSeconds"]})
        # 定时采样（压缩：状态变化 或 每 5s 或 首次出现关键点）
        bucket = int(el // 5) * 5
        want = state_sig != last_state_sig or bucket != last_state_sig if False else False
        if (state_sig != last_state_sig or not any(e.get("kind") == "sample" and int(e["t"] // 5) == int(el // 5) for e in summary["timeline"])):
            entry = {"t": round(el, 2), "kind": "sample", "alive": root_pid is not None and not exited, "exitCode": rc,
                     "popenDone": "p" in p_holder, "windows": mine,
                     "procs": [dict({k: x[k] for k in ("pid", "ppid", "threads")}, **({"name": x["name"]} if x["name"].lower() != exe_name else {})) for x in family],
                     "procStats": {str(x["pid"]): proc_cpu_ws(x["pid"]) for x in family}}
            summary["timeline"].append(entry)
            last_state_sig = state_sig
        # 截图/OCR
        if vis:
            w = max(vis, key=lambda x: max(1, x["size"][0] * x["size"][1]))
            do_shot = pending_first_shot or (now - last_ocr >= args.ocr_every) or w["title"] != last_title
            if do_shot:
                pending_first_shot = False
                shots += 1
                tag = f"shot-{shots:02d}-t{el:05.1f}"
                path = os.path.join(args.out, tag + ".png")
                try:
                    pw_ok, im, how = screenshot_window(w["hwnd"], path)
                    rec = {"t": round(el, 2), "kind": "capture", "tag": tag, "title": w["title"], "how": how,
                           "printWindowOk": pw_ok, "pixels": img_stats(im)}
                    if not args.no_ocr and (pw_ok or how == "ImageGrab"):
                        rec["ocr_zh"] = ocr(path, "zh-Hans-CN")
                        rec["ocr_en"] = ocr(path, "en-US")
                    summary["timeline"].append(rec)
                except Exception as e:
                    summary["timeline"].append({"t": round(el, 2), "kind": "capture-error", "error": repr(e)})
                last_ocr = time.time()
                last_title = w["title"]
        # 结束条件
        stop = False
        if exited and el > 1.0:
            stop = True
            summary["exitedNaturally"] = True
        limit = args.duration
        if title_ready_at is not None and args.close:
            limit = min(limit, title_ready_at + args.settle)
        if el >= limit:
            stop = True
            summary["durationLimitReached"] = True
        if "popenError" in p_holder:
            stop = True
        if stop:
            break
        time.sleep(args.sample)

    # 收尾：统计最终状态，关闭或清理
    summary["firstVisibleWindowSeconds"] = first_visible_at
    summary["titleReadySeconds"] = title_ready_at
    p = p_holder.get("p")
    final_state = {"alive": p is not None and p.poll() is None, "exitCode": p.poll() if p is not None else None}
    if p is not None and p.poll() is None and args.close:
        wins = enum_engine_windows()
        fam = {root_pid}
        procs = snapshot_processes()
        changed = True
        while changed:
            changed = False
            for x in procs:
                if x["ppid"] in fam and x["pid"] not in fam:
                    fam.add(x["pid"]); changed = True
        mine = [w for w in wins if w["pid"] in fam and w["visible"]]
        if mine:
            w = max(mine, key=lambda x: max(1, x["size"][0] * x["size"][1]))
            ok = user32.PostMessageW(w["hwnd"], 0x0010, 0, 0)
            summary["wmClose"] = {"sent": bool(ok), "t": round(time.time() - t0, 2), "hwnd": hex(w["hwnd"]), "title": w["title"]}
            deadline = time.time() + args.close_after
            while time.time() < deadline and p.poll() is None:
                time.sleep(0.2)
            summary["afterClose"] = {"alive": p.poll() is None, "exitCode": p.poll(),
                                     "waitedSeconds": round(args.close_after - max(0, deadline - time.time()), 2)}
    if p is not None and p.poll() is None:
        killed_by = "harness"
        summary["killedByHarness"] = True
        subprocess.run(["taskkill", "/PID", str(p.pid), "/T", "/F"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=15)
        try:
            p.wait(timeout=8)
        except Exception:
            pass
    summary["final"] = {"alive": p is not None and p.poll() is None, "exitCode": p.poll() if p is not None else None,
                        "killedByHarness": killed_by}
    if "popenError" in p_holder:
        summary["popenError"] = p_holder["popenError"]
    summary["stdoutTail"] = read_tail(outlog)
    summary["stderrTail"] = read_tail(errlog)
    summary["finishedAt"] = time.strftime("%Y-%m-%d %H:%M:%S")
    with open(os.path.join(args.out, "observe-summary.json"), "w", encoding="utf-8") as f:
        json.dump(summary, f, ensure_ascii=False, indent=2)
    # 控制台紧凑摘要
    caps = [{k: e.get(k) for k in ("t", "tag", "title", "how", "printWindowOk", "pixels")} | {"ocr_en": (e.get("ocr_en") or {}).get("text", "")[:120]} for e in summary["timeline"] if e.get("kind") == "capture"]
    compact = {k: summary[k] for k in ("label", "pid", "popenCallAt", "popenReturnAt", "popenElapsedSeconds", "firstVisibleWindowSeconds",
                                       "titleReadySeconds", "wmClose", "afterClose", "killedByHarness", "final") if k in summary}
    compact["captures"] = caps
    print(json.dumps(compact, ensure_ascii=False, indent=1))
    print("STDOUT_TAIL:", summary["stdoutTail"][-800:].replace("\r", ""))
    print("STDERR_TAIL:", summary["stderrTail"][-800:].replace("\r", ""))


if __name__ == "__main__":
    main()
