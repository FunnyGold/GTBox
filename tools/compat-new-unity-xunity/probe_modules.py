#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""启动隔离子进程若干秒，枚举其已加载模块（确认 winhttp/Doorstop 是否进入进程、有无 Mono），
随后正常关闭并记录残留。只用于只读兼容性取证。"""
import argparse
import ctypes
import ctypes.wintypes as wt
import json
import os
import subprocess
import time

user32 = ctypes.windll.user32
user32.SetProcessDPIAware()


def windows_of(pid):
    out = []

    def cb(hwnd, _):
        p = wt.DWORD()
        user32.GetWindowThreadProcessId(hwnd, ctypes.byref(p))
        if p.value == pid:
            title = ctypes.create_unicode_buffer(512)
            user32.GetWindowTextW(hwnd, title, 512)
            out.append((hwnd, title.value))
        return True

    user32.EnumWindows(ctypes.WINFUNCTYPE(ctypes.c_bool, wt.HWND, wt.LPARAM)(cb), 0)
    return out


def crash_pids():
    out = subprocess.run(["tasklist", "/FI", "IMAGENAME eq UnityCrashHandler64.exe", "/FO", "CSV", "/NH"],
                         capture_output=True, text=True, timeout=15).stdout
    pids = set()
    for line in out.splitlines():
        parts = [x.strip('"') for x in line.split('","')]
        if len(parts) >= 2 and parts[0].lower().startswith("unitycrash") and parts[1].isdigit():
            pids.add(int(parts[1]))
    return pids


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--exe", required=True)
    ap.add_argument("--appdata", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--seconds", type=float, default=15)
    args = ap.parse_args()
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    env = dict(os.environ)
    env["APPDATA"] = os.path.abspath(args.appdata)
    env["LOCALAPPDATA"] = os.path.join(os.path.abspath(args.appdata), "LocalAppData")
    env["TEMP"] = env["TMP"] = os.path.join(os.path.abspath(args.appdata), "Temp")
    for k in ("APPDATA", "LOCALAPPDATA", "TEMP"):
        os.makedirs(env[k], exist_ok=True)
    exe = os.path.abspath(args.exe)
    before = crash_pids()
    log = open(os.path.join(out, "stdout.log"), "wb")
    err = open(os.path.join(out, "stderr.log"), "wb")
    p = subprocess.Popen([exe], cwd=os.path.dirname(exe), env=env, stdin=subprocess.DEVNULL, stdout=log, stderr=err)
    res = {"pid": p.pid, "exe": exe, "modulePasses": []}
    try:
        for frac in (0.33, 0.66, 1.0):
            time.sleep(args.seconds * (1 if frac == 1.0 else 0.33))
            if p.poll() is not None:
                break
            ps = ("$ErrorActionPreference='SilentlyContinue'; Get-Process -Id %d | ForEach-Object { $_.Modules } | "
                  "ForEach-Object { '{0}|{1:X}|{2}' -f $_.ModuleName,$_.ModuleMemorySize,$_.FileName }" % p.pid)
            r = subprocess.run(["powershell", "-NoProfile", "-Command", ps], capture_output=True, text=True, timeout=30)
            mods = [x for x in r.stdout.splitlines() if "|" in x]
            res["modulePasses"].append({"t": round(frac * args.seconds, 1), "count": len(mods), "modules": mods,
                                         "errors": r.stderr.strip()[:500]})
        alive = p.poll() is None
        res["aliveBeforeClose"] = alive
        if alive:
            for hwnd, title in windows_of(p.pid):
                if title:
                    user32.PostMessageW(hwnd, 0x0010, 0, 0)
            deadline = time.time() + 8
            while time.time() < deadline and p.poll() is None:
                time.sleep(0.2)
            res["afterWmClose"] = {"alive": p.poll() is None, "exitCode": p.poll()}
        if p.poll() is None:
            res["killedByHarness"] = True
            subprocess.run(["taskkill", "/PID", str(p.pid), "/T", "/F"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=15)
            try:
                p.wait(timeout=5)
            except Exception:
                pass
        time.sleep(1.0)
        newcr = crash_pids() - before
        res["newCrashPids"] = sorted(newcr)
        for cp in sorted(newcr):
            subprocess.run(["taskkill", "/PID", str(cp), "/F"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=15)
        time.sleep(0.5)
        res["final"] = {"gameAlive": p.poll() is None, "exitCode": p.poll(), "residualNewCrash": sorted(crash_pids() & newcr)}
    finally:
        log.close(); err.close()
        if p.poll() is None:
            subprocess.run(["taskkill", "/PID", str(p.pid), "/T", "/F"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=15)
    with open(os.path.join(out, "modules-summary.json"), "w", encoding="utf-8") as f:
        json.dump(res, f, ensure_ascii=False, indent=2)
    last = res["modulePasses"][-1]["modules"] if res["modulePasses"] else []
    interesting = [m for m in last if any(k in m.lower() for k in ("winhttp", "doorstop", "bepinex", "mono", "il2cpp", "gameassembly", "0harmony", "xunity", "envbreak"))]
    print(json.dumps({"pid": p.pid, "final": res["final"], "aliveBeforeClose": res.get("aliveBeforeClose"),
                      "moduleCount": len(last), "interesting": interesting,
                      "afterWmClose": res.get("afterWmClose")}, ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
