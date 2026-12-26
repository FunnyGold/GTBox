#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""【未完成、未执行、禁止直接运行的草稿】G2.1 真实运行验证。

2026-12-27 收口：Lead 要求不再启动/测试，本文件从未执行。临时用户启动分支尚未接入
argparse/start_game；默认旧分支会改真实 LocalLow/注册表，绝对不要运行。保留仅为后续改写参考，
真实运行验证仍未进行。见 docs/evidence/g21-unity-runtime-verify-2026-12-27.md。

原设计意图：Bastion 审计副本 + BepInEx5/XUnity5.6.1 + GTBox H1.87.89 xunity-serve。

只做本轮一次性取证：
  * 只读调用安装版 CLI 起 xunity-serve（GTBOX_DATA_DIR 指向隔离 env\\data-runtime）；
  * 启动的只是审计副本 copies\\bastion-run\\Bastion.exe，记录精确 PID；
  * APPDATA/LOCALAPPDATA/TEMP/TMP/USERPROFILE 指向 env\\bastion-home；
  * Unity 实际写 LocalLow：先把真实 LocalLow\\Impy\\Bastion 备份到副本游戏文件夹内，
    再“改名原目录 + junction 到隔离 fresh”隔离；finally 只移除 junction 并改回原目录；
  * 注册表 HKCU\\Software\\Impy\\Bastion：reg export 备份到游戏文件夹内，再删除真实键，
    finally 导出本次新键到隔离 env 后删除新键、reg import 恢复备份，逐值校验原/后一致；
  * 按计划截图并用 OcrRead.exe zh-Hans-CN/en-US OCR；若识别到 Continue 才真实点击一次进入主菜单；
  * 清理只针对本轮记录的 game PID/子进程、serve PID；不按名杀其它进程。
"""
import argparse
import ctypes
import ctypes.wintypes as wt
import hashlib
import http.client
import json
import os
import re
import secrets
import shutil
import socket
import subprocess
import sys
import threading
import time
import urllib.parse
from datetime import datetime

from PIL import Image, ImageGrab

user32 = ctypes.windll.user32
user32.SetProcessDPIAware()
OCR = r"H:\File\DeepSeek\GTBox\tools\compat-other-engine\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe"


def now_iso():
    return datetime.now().astimezone().isoformat(timespec="seconds")


def sha256_file(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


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
            found.append({"hwnd": int(hwnd), "cls": cls.value, "title": title.value,
                          "visible": bool(user32.IsWindowVisible(hwnd))})
        return True

    user32.EnumWindows(ctypes.WINFUNCTYPE(ctypes.c_bool, wt.HWND, wt.LPARAM)(cb), 0)
    return found


def rect(hwnd):
    r = wt.RECT()
    user32.GetWindowRect(hwnd, ctypes.byref(r))
    return [r.left, r.top, r.right, r.bottom]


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
    time.sleep(0.3)
    return user32.GetForegroundWindow() == hwnd


def ensure_foreground(hwnd, tries=4):
    for i in range(tries):
        if activate(hwnd):
            time.sleep(0.35)
            if user32.GetForegroundWindow() == hwnd:
                return True, i + 1
        time.sleep(0.25)
    return False, tries


def click_abs(x, y):
    user32.SetCursorPos(int(x), int(y))
    time.sleep(0.15)
    user32.mouse_event(0x0002, 0, 0, 0, 0)
    time.sleep(0.07)
    user32.mouse_event(0x0004, 0, 0, 0, 0)


def port_free(port):
    s = socket.socket()
    try:
        s.bind(("127.0.0.1", port))
        return True
    except OSError:
        return False
    finally:
        s.close()


def parse_ocr(raw):
    text = ""
    boxes = []
    for line in raw.splitlines():
        if line.startswith("TEXT="):
            text = line[5:]
        elif line.startswith("BOX\t"):
            parts = line.split("\t")
            if len(parts) >= 6:
                try:
                    boxes.append({"x": int(parts[1]), "y": int(parts[2]), "w": int(parts[3]),
                                  "h": int(parts[4]), "text": parts[5]})
                except ValueError:
                    pass
    return {"text": text, "boxes": boxes, "norm": re.sub(r"\s+", "", text).lower()}


def ocr_file(img_path, lang, out_base):
    try:
        r = subprocess.run([OCR, img_path, lang], capture_output=True, timeout=45)
        raw = r.stdout.decode("utf-8", "replace")
        err = r.stderr.decode("utf-8", "replace")
        txt_path = out_base + f".{lang}.txt"
        with open(txt_path, "w", encoding="utf-8") as f:
            f.write(raw)
            if err.strip():
                f.write("\n[stderr]\n" + err)
        d = parse_ocr(raw)
        d.update({"ok": r.returncode == 0, "returncode": r.returncode, "rawFile": txt_path})
        if err.strip():
            d["stderrHead"] = err[:300]
        return d
    except Exception as e:
        return {"text": "", "boxes": [], "norm": "", "ok": False, "error": repr(e)}


def img_stats(im):
    rgb = im.convert("RGB")
    small = rgb.resize((max(1, rgb.width // 4), max(1, rgb.height // 4)))
    px = list(small.getdata())
    n = len(px)
    lum = [0.2126 * r + 0.7152 * g + 0.0722 * b for r, g, b in px]
    mean = sum(lum) / n
    var = sum((v - mean) ** 2 for v in lum) / n
    return {"w": rgb.width, "h": rgb.height, "meanLuma": round(mean, 2),
            "stdLuma": round(var ** 0.5, 2),
            "nonBlackRatio": round(sum(1 for v in lum if v > 12) / n, 4),
            "brightRatio": round(sum(1 for v in lum if v > 128) / n, 4)}


def ps_json(cmd):
    r = subprocess.run(["powershell.exe", "-NoProfile", "-Command", cmd], capture_output=True, timeout=20)
    s = r.stdout.decode("utf-8", "replace").strip()
    if not s:
        return []
    try:
        d = json.loads(s)
    except Exception:
        return []
    return d if isinstance(d, list) else [d]


def crash_procs():
    return ps_json("Get-CimInstance Win32_Process -Filter \"Name='UnityCrashHandler64.exe'\" | Select-Object ProcessId,ParentProcessId,CreationDate | ConvertTo-Json -Compress")


def kill_pid_tree(pid):
    subprocess.run(["taskkill", "/PID", str(pid), "/T", "/F"], capture_output=True, timeout=15)


def kill_pid_plain(pid):
    subprocess.run(["taskkill", "/PID", str(pid), "/F"], capture_output=True, timeout=15)


def reg_snapshot(path):
    import winreg
    out = {}
    try:
        k = winreg.OpenKey(winreg.HKEY_CURRENT_USER, path, 0, winreg.KEY_READ)
    except FileNotFoundError:
        return {"exists": False, "values": {}}
    with k:
        i = 0
        while True:
            try:
                name, val, typ = winreg.EnumValue(k, i)
            except OSError:
                break
            if isinstance(val, bytes):
                val = val.hex()
            out[name] = {"type": typ, "value": val}
            i += 1
    return {"exists": True, "values": out}


class STARTUPINFOW(ctypes.Structure):
    _fields_ = [("cb", wt.DWORD), ("lpReserved", wt.LPWSTR), ("lpDesktop", wt.LPWSTR), ("lpTitle", wt.LPWSTR),
                ("dwX", wt.DWORD), ("dwY", wt.DWORD), ("dwXSize", wt.DWORD), ("dwYSize", wt.DWORD),
                ("dwXCountChars", wt.DWORD), ("dwYCountChars", wt.DWORD), ("dwFillAttribute", wt.DWORD),
                ("dwFlags", wt.DWORD), ("wShowWindow", wt.WORD), ("cbReserved2", wt.WORD),
                ("lpReserved2", ctypes.POINTER(ctypes.c_byte)), ("hStdInput", wt.HANDLE),
                ("hStdOutput", wt.HANDLE), ("hStdError", wt.HANDLE)]


class PROCESS_INFORMATION(ctypes.Structure):
    _fields_ = [("hProcess", wt.HANDLE), ("hThread", wt.HANDLE), ("dwProcessId", wt.DWORD), ("dwThreadId", wt.DWORD)]


class WinProcess:
    """CreateProcessWithLogonW 产生的进程句柄，仅实现本脚本用到的 pid/poll/wait/returncode。"""
    def __init__(self, pid, hprocess):
        self.pid = int(pid)
        self.hProcess = hprocess
        self.returncode = None
        self.k32 = ctypes.WinDLL("kernel32", use_last_error=True)

    def poll(self):
        if self.returncode is not None:
            return self.returncode
        code = wt.DWORD(0)
        if not self.k32.GetExitCodeProcess(self.hProcess, ctypes.byref(code)):
            return None
        if code.value == 259:  # STILL_ACTIVE
            return None
        self.returncode = int(code.value)
        return self.returncode

    def wait(self, timeout=None):
        ms = 0xFFFFFFFF if timeout is None else int(max(0, timeout) * 1000)
        self.k32.WaitForSingleObject(self.hProcess, ms)
        return self.poll()


def launch_as_user(username, password, cmdline, cwd, env):
    adv = ctypes.WinDLL("advapi32", use_last_error=True)
    adv.CreateProcessWithLogonW.argtypes = [wt.LPCWSTR, wt.LPCWSTR, wt.LPCWSTR, wt.DWORD, wt.LPCWSTR, wt.LPWSTR,
                                            wt.DWORD, ctypes.c_void_p, wt.LPCWSTR, ctypes.POINTER(STARTUPINFOW),
                                            ctypes.POINTER(PROCESS_INFORMATION)]
    adv.CreateProcessWithLogonW.restype = wt.BOOL
    block = "\0".join(f"{k}={v}" for k, v in env.items() if "=" not in k) + "\0\0"
    envbuf = ctypes.create_unicode_buffer(block, len(block))
    si = STARTUPINFOW()
    si.cb = ctypes.sizeof(si)
    si.dwFlags = 0x1  # STARTF_USESHOWWINDOW
    si.wShowWindow = 1  # SW_SHOWNORMAL
    pi = PROCESS_INFORMATION()
    cmd = ctypes.create_unicode_buffer(cmdline)
    LOGON_WITH_PROFILE = 0x1
    CREATE_NEW_PROCESS_GROUP = 0x200
    CREATE_UNICODE_ENVIRONMENT = 0x400
    ok = adv.CreateProcessWithLogonW(username, ".", password, LOGON_WITH_PROFILE, None, cmd,
                                     CREATE_NEW_PROCESS_GROUP | CREATE_UNICODE_ENVIRONMENT, ctypes.cast(envbuf, ctypes.c_void_p),
                                     cwd, ctypes.byref(si), ctypes.byref(pi))
    if not ok:
        err = ctypes.get_last_error()
        raise OSError(err, "CreateProcessWithLogonW 失败: " + ctypes.FormatError(err))
    k32 = ctypes.WinDLL("kernel32", use_last_error=True)
    k32.CloseHandle(pi.hThread)
    return WinProcess(pi.dwProcessId, pi.hProcess)


class Runner:
    def __init__(self, a):
        self.a = a
        self.game = os.path.abspath(a.game)
        self.cli = os.path.abspath(a.cli)
        self.data = os.path.abspath(a.data)
        self.home = os.path.abspath(a.home)
        self.out = os.path.abspath(a.out)
        self.real_ll = os.path.join(os.environ.get("USERPROFILE", r"C:\Users\Administrator"), "AppData", "LocalLow", "Impy", "Bastion")
        self.reg_path = r"Software\Impy\Bastion"
        self.backup_dir = os.path.join(self.game, "_runtime_verify_backup")
        self.orig_ll = self.real_ll + f".gtbox-orig-g21-{os.getpid()}"
        self.fresh_ll = os.path.join(self.home, "LocalLow", "Impy", "Bastion")
        self.prefix = "g21rt"
        self.result = {"case": "G2.1 Unity/Bastion 真实 xunity 运行验证", "startedAt": now_iso(), "tool": "tools/compat-unity-r127/runtime_verify.py",
                       "host": {"pid": os.getpid()}, "steps": [], "samples": [], "actions": []}
        self.srv = None
        self.gamep = None
        self.srv_thread = None
        self.srv_lines = []
        self.srv_t0 = None
        self.phase = {}
        self.before_crash = []
        self.swapped_ll = False
        self.deleted_reg = False
        self.reg_backup_file = None
        self.reg_before = None
        self.started_at_monotonic = time.monotonic()
        self.temp_mode = bool(getattr(a, "temp_user", None))
        self.temp_user = getattr(a, "temp_user", None)
        self.temp_password = getattr(a, "temp_password", None)
        self.temp_created = False
        self.temp_cleanup = {}

    def save(self):
        self.result["updatedAt"] = now_iso()
        tmp = os.path.join(self.out, "result.json.tmp")
        with open(tmp, "w", encoding="utf-8") as f:
            json.dump(self.result, f, ensure_ascii=False, indent=2)
        os.replace(tmp, os.path.join(self.out, "result.json"))

    def step(self, name, **kw):
        d = {"at": now_iso(), "elapsedSeconds": round(time.monotonic() - self.started_at_monotonic, 3), "step": name}
        d.update(kw)
        self.result["steps"].append(d)
        self.save()
        print(json.dumps(d, ensure_ascii=False), flush=True)

    # ---------- 真实（Administrator）用户数据只读基线 ----------
    def admin_baseline(self):
        ll = self.real_ll
        files = []
        if os.path.isdir(ll):
            for name in sorted(os.listdir(ll)):
                p = os.path.join(ll, name)
                if os.path.isfile(p):
                    files.append({"name": name, "length": os.path.getsize(p), "lastWriteTime": datetime.fromtimestamp(os.path.getmtime(p)).astimezone().isoformat(timespec="seconds"), "sha256": sha256_file(p)})
        return {"hkcu": reg_snapshot(self.reg_path), "localLowFiles": files, "localLowIsJunction": bool(os.path.islink(ll))}

    # ---------- 临时本地 Windows 用户（全新 HKCU + 用户配置） ----------
    def create_temp_user(self):
        if not self.temp_mode:
            return
        if not self.temp_password:
            self.temp_password = "Gt!" + secrets.token_urlsafe(18) + "9aA"
        self.result["isolationMode"] = "临时本地 Windows 用户（全新用户配置/HKCU；真实 Administrator LocalLow 与注册表只读不写）"
        self.result["adminDataBefore"] = self.admin_baseline()
        self.result["tempUser"] = {"name": self.temp_user, "passwordLength": len(self.temp_password), "profileDir": os.path.join(r"C:\Users", self.temp_user)}
        r = subprocess.run(["net.exe", "user", self.temp_user, self.temp_password, "/add", "/passwordchg:no", "/expires:never", "/comment:GTBox G2.1 temporary runtime isolation; auto-deleted"], capture_output=True, timeout=30)
        self.result["tempUser"]["netUserAddReturnCode"] = r.returncode
        self.result["tempUser"]["netUserAddStdout"] = r.stdout.decode("mbcs", "replace").strip()
        self.result["tempUser"]["netUserAddStderr"] = r.stderr.decode("mbcs", "replace").strip()
        self.save()
        if r.returncode != 0:
            raise RuntimeError("创建临时本地用户失败: " + self.result["tempUser"]["netUserAddStderr"])
        self.temp_created = True
        r2 = subprocess.run(["net.exe", "localgroup", "Users", self.temp_user, "/add"], capture_output=True, timeout=30)
        self.result["tempUser"]["addToUsersReturnCode"] = r2.returncode
        self.result["tempUser"]["addToUsersStdout"] = r2.stdout.decode("mbcs", "replace").strip()
        self.save()
        if r2.returncode not in (0, 2):
            raise RuntimeError("加入 Users 组失败: " + r2.stderr.decode("mbcs", "replace"))
        self.step("temp-user-created", name=self.temp_user)

    def cleanup_temp_user(self):
        if not self.temp_created:
            return
        info = {}
        # 仅精确清理属于该临时用户名的残留进程（正常路径下应为空）。
        ps = ("Get-CimInstance Win32_Process | Where-Object { $_.Name -match '^(Bastion|UnityCrashHandler64|gtbox-cli)\\.exe$' } | "
              "ForEach-Object { $o = Invoke-CimMethod -InputObject $_ -MethodName GetOwner; if ($o.User -eq '" + self.temp_user + "') { $_ } } | "
              "Select-Object ProcessId,Name | ConvertTo-Json -Compress")
        leftovers = ps_json(ps)
        info["leftoverProcessesOfTempUser"] = leftovers
        for cp in leftovers:
            try:
                pid = int(cp["ProcessId"])
            except Exception:
                continue
            kill_pid_plain(pid)
            info.setdefault("killedLeftoverPids", []).append(pid)
        for attempt in range(3):
            r = subprocess.run(["net.exe", "user", self.temp_user, "/delete"], capture_output=True, timeout=30)
            info["netUserDeleteReturnCode"] = r.returncode
            info["netUserDeleteStdout"] = r.stdout.decode("mbcs", "replace").strip()
            if r.returncode == 0:
                break
            time.sleep(0.7)
        if info.get("netUserDeleteReturnCode") == 0:
            self.temp_created = False
            # 删除仅为该临时用户刚创建的 Windows 用户配置目录（按 LocalPath 精确匹配）。
            profile = os.path.join(r"C:\Users", self.temp_user)
            ps2 = ("Get-CimInstance Win32_UserProfile | Where-Object { $_.LocalPath -eq '" + profile + "' } | "
                   "ForEach-Object { try { Remove-CimInstance -InputObject $_ -ErrorAction Stop; 'removed' } catch { 'failed:' + $_.Exception.Message } }")
            r = subprocess.run(["powershell.exe", "-NoProfile", "-Command", ps2], capture_output=True, timeout=40)
            info["profileRemovalStdout"] = r.stdout.decode("utf-8", "replace").strip()
            info["profileRemovalStderr"] = r.stderr.decode("utf-8", "replace").strip()[:300]
            info["profileDirExistsAfter"] = os.path.isdir(profile)
        self.temp_cleanup = info
        self.result["tempCleanup"] = info
        self.save()

    # ---------- 注册表隔离 ----------
    def isolate_registry(self):
        import winreg
        os.makedirs(self.backup_dir, exist_ok=True)
        self.reg_before = reg_snapshot(self.reg_path)
        self.result["registry"] = {"key": "HKCU\\" + self.reg_path, "before": self.reg_before}
        self.reg_backup_file = os.path.join(self.backup_dir, "HKCU-Software-Impy-Bastion-before.reg")
        if self.reg_before["exists"]:
            if os.path.exists(self.reg_backup_file):
                raise RuntimeError("注册表备份文件已存在，拒绝覆盖: " + self.reg_backup_file)
            r = subprocess.run(["reg.exe", "export", "HKCU\\" + self.reg_path, self.reg_backup_file, "/y"],
                               capture_output=True, timeout=20)
            if r.returncode != 0 or not os.path.exists(self.reg_backup_file):
                raise RuntimeError("reg export 失败 rc=%s %s" % (r.returncode, r.stderr[:300]))
            self.result["registry"]["backupFile"] = self.reg_backup_file
            self.result["registry"]["backupSha256"] = sha256_file(self.reg_backup_file)
            r = subprocess.run(["reg.exe", "delete", "HKCU\\" + self.reg_path, "/f"], capture_output=True, timeout=20)
            if r.returncode != 0:
                raise RuntimeError("reg delete 真实键失败 rc=%s %s" % (r.returncode, r.stderr[:300]))
            self.deleted_reg = True
            self.result["registry"]["deletedForFreshRun"] = True
            self.result["registry"]["freshSnapshotAtStart"] = reg_snapshot(self.reg_path)
        else:
            self.result["registry"]["deletedForFreshRun"] = False
        self.save()

    def restore_registry(self):
        if self.reg_before is None:
            return
        notes = []
        if self.deleted_reg:
            fresh = reg_snapshot(self.reg_path)
            self.result["registry"]["freshAfterRun"] = fresh
            fresh_export = os.path.join(self.out, "registry-fresh-after-run.reg")
            if fresh["exists"]:
                subprocess.run(["reg.exe", "export", "HKCU\\" + self.reg_path, fresh_export, "/y"], capture_output=True, timeout=20)
            r = subprocess.run(["reg.exe", "delete", "HKCU\\" + self.reg_path, "/f"], capture_output=True, timeout=20)
            notes.append(f"delete fresh rc={r.returncode}")
            if self.reg_before["exists"]:
                for attempt in range(3):
                    r = subprocess.run(["reg.exe", "import", self.reg_backup_file], capture_output=True, timeout=30)
                    notes.append(f"import backup attempt={attempt + 1} rc={r.returncode}")
                    if r.returncode == 0:
                        break
                    time.sleep(0.5)
            after = reg_snapshot(self.reg_path)
            self.result["registry"]["afterRestore"] = after
            self.result["registry"]["restoredEqualToBefore"] = (after == self.reg_before)
            self.result["registry"]["restoreNotes"] = notes
            if after != self.reg_before:
                self.result["registry"]["restoreError"] = "恢复后与 before 不一致，备份仍在 " + self.reg_backup_file
            self.deleted_reg = False
        self.save()

    # ---------- LocalLow 隔离 ----------
    def isolate_locallow(self):
        os.makedirs(self.backup_dir, exist_ok=True)
        if not os.path.isdir(self.real_ll):
            raise RuntimeError("真实 LocalLow\\Impy\\Bastion 不存在，与本轮预期不符: " + self.real_ll)
        if os.path.exists(self.orig_ll):
            raise RuntimeError("残留 orig 目录，拒绝继续: " + self.orig_ll)
        backup_ll = os.path.join(self.backup_dir, "LocalLow-Impy-Bastion")
        if os.path.exists(backup_ll):
            raise RuntimeError("LocalLow 备份目录已存在，拒绝覆盖: " + backup_ll)
        before_files = []
        for name in sorted(os.listdir(self.real_ll)):
            p = os.path.join(self.real_ll, name)
            if os.path.isfile(p):
                before_files.append({"name": name, "length": os.path.getsize(p), "lastWriteTime": datetime.fromtimestamp(os.path.getmtime(p)).astimezone().isoformat(timespec="seconds"), "sha256": sha256_file(p)})
        self.result["locallow"] = {"realPath": self.real_ll, "beforeFiles": before_files, "backupDir": backup_ll}
        shutil.copytree(self.real_ll, backup_ll)
        os.rename(self.real_ll, self.orig_ll)
        try:
            os.makedirs(self.fresh_ll, exist_ok=True)
            r = subprocess.run(["cmd.exe", "/c", "mklink", "/J", self.real_ll, self.fresh_ll], capture_output=True, timeout=20)
            if r.returncode != 0:
                raise RuntimeError("mklink /J 失败: " + r.stderr.decode("mbcs", "replace")[:300])
            self.swapped_ll = True
        except Exception:
            if os.path.isdir(self.orig_ll) and not os.path.exists(self.real_ll):
                os.rename(self.orig_ll, self.real_ll)
            raise
        self.result["locallow"]["strategy"] = "备份真实目录到副本游戏文件夹内；原目录改名暂存；真实路径 junction 到隔离 fresh；finally 还原"
        self.result["locallow"]["junctionActive"] = True
        self.save()

    def restore_locallow(self):
        if not self.swapped_ll:
            return
        # 只删 junction（cmd rmdir 对 junction 不进目标），然后改回原名。
        subprocess.run(["cmd.exe", "/c", "rmdir", self.real_ll], capture_output=True, timeout=20)
        for i in range(10):
            if os.path.isdir(self.orig_ll) and not os.path.exists(self.real_ll):
                break
            time.sleep(0.4)
        if os.path.isdir(self.orig_ll) and not os.path.exists(self.real_ll):
            os.rename(self.orig_ll, self.real_ll)
            self.swapped_ll = False
        else:
            self.result["locallow"]["restoreError"] = "无法恢复，orig=" + self.orig_ll
            self.save()
            return
        # 记录本次隔离 fresh 中游戏实际写入的文件（证据留在 env）。
        fresh_files = []
        for root, dirs, files in os.walk(self.fresh_ll):
            for name in sorted(files):
                p = os.path.join(root, name)
                fresh_files.append({"relativePath": os.path.relpath(p, self.fresh_ll), "length": os.path.getsize(p)})
        after_files = []
        for name in sorted(os.listdir(self.real_ll)):
            p = os.path.join(self.real_ll, name)
            if os.path.isfile(p):
                after_files.append({"name": name, "length": os.path.getsize(p), "sha256": sha256_file(p)})
        self.result["locallow"]["freshFilesWrittenByGame"] = fresh_files
        self.result["locallow"]["afterRestoreFiles"] = after_files
        self.result["locallow"]["restoredEqualBefore"] = (after_files == [{"name": x["name"], "length": x["length"], "sha256": x["sha256"]} for x in self.result["locallow"]["beforeFiles"]])
        self.result["locallow"]["junctionActive"] = False
        self.save()

    # ---------- serve ----------
    def choose_port(self):
        cfg = os.path.join(self.game, "BepInEx", "config", "AutoTranslatorConfig.ini")
        self.result["xunityConfig"] = {"path": cfg, "sha256Before": sha256_file(cfg)}
        text = open(cfg, "r", encoding="utf-8-sig").read()
        m = re.search(r"(?m)^\s*Url\s*=\s*http://127\.0\.0\.1:(\d+)/", text)
        cfg_port = int(m.group(1)) if m else None
        self.result["xunityConfig"]["configuredPort"] = cfg_port
        chosen = None
        for p in range(18791, 18820):
            if port_free(p):
                chosen = p
                break
        if chosen is None:
            raise RuntimeError("18791-18819 无空闲端口")
        self.port = chosen
        if chosen != cfg_port:
            new = re.sub(r"(?m)^(\s*(?:ServiceUrl|Url)\s*=\s*http://127\.0\.0\.1:)\d+/", lambda mm: mm.group(1) + str(chosen) + "/", text)
            with open(cfg, "w", encoding="utf-8", newline="") as f:
                f.write(new)
            self.result["xunityConfig"]["patchedToPort"] = chosen
            self.result["xunityConfig"]["sha256After"] = sha256_file(cfg)
        else:
            self.result["xunityConfig"]["patchedToPort"] = None
        self.save()

    def start_serve(self):
        env = dict(os.environ)
        env.update({"GTBOX_DATA_DIR": self.data, "APPDATA": os.path.join(self.home, "Roaming"),
                    "LOCALAPPDATA": os.path.join(self.home, "Local"), "TEMP": os.path.join(self.home, "Temp"),
                    "TMP": os.path.join(self.home, "Temp"), "USERPROFILE": os.path.join(self.home, "User")})
        raw_path = os.path.join(self.out, "backend-stdout.log")
        self.backend_raw_path = raw_path
        self.srv_raw = open(raw_path, "wb")
        cmd = [self.cli, "--cli", "xunity-serve", "--game", self.game, "--port", str(self.port), "--miss-status", "200"]
        self.srv_t0 = time.monotonic()
        self.srv = subprocess.Popen(cmd, cwd=self.game, env=env, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE,
                                    stderr=subprocess.STDOUT, creationflags=subprocess.CREATE_NEW_PROCESS_GROUP)
        self.result["backend"] = {"pid": self.srv.pid, "command": cmd, "port": self.port, "dataDir": self.data,
                                  "launchConfig": {"GTBOX_DATA_DIR": self.data, "USERPROFILE": env["USERPROFILE"], "APPDATA": env["APPDATA"], "LOCALAPPDATA": env["LOCALAPPDATA"], "TEMP": env["TEMP"]}, "lines": []}

        def reader():
            try:
                for bline in iter(self.srv.stdout.readline, b""):
                    try:
                        line = bline.decode("utf-8")
                    except UnicodeDecodeError:
                        line = bline.decode("gb18030", "replace")
                    t = round(time.monotonic() - self.srv_t0, 3)
                    self.srv_raw.write(line.encode("utf-8"))
                    self.srv_raw.flush()
                    self.srv_lines.append({"t": t, "line": line.rstrip("\r\n")})
            except Exception as e:
                self.srv_lines.append({"t": round(time.monotonic() - self.srv_t0, 3), "line": "[reader error] " + repr(e)})

        self.srv_thread = threading.Thread(target=reader, daemon=True)
        self.srv_thread.start()
        ready = False
        deadline = time.time() + 20
        while time.time() < deadline:
            if self.srv.poll() is not None:
                break
            if not port_free(self.port):
                ready = True
                break
            time.sleep(0.2)
        self.result["backend"]["ready"] = ready
        time.sleep(0.7)
        self.result["backend"]["startupLines"] = [x["line"] for x in self.srv_lines]
        self.save()
        if not ready:
            raise RuntimeError("xunity-serve 未在端口就绪，exit=%s" % self.srv.poll())
        self.step("xunity-serve-ready", pid=self.srv.pid, port=self.port, startupLines=[x["line"] for x in self.srv_lines])

    def stop_serve(self):
        if self.srv is None:
            return
        if self.srv.poll() is None:
            self.srv.terminate()
            try:
                self.srv.wait(timeout=5)
            except Exception:
                kill_pid_tree(self.srv.pid)
                try:
                    self.srv.wait(timeout=5)
                except Exception:
                    pass
        if self.srv_thread is not None:
            self.srv_thread.join(timeout=3)
        try:
            self.srv_raw.close()
        except Exception:
            pass
        # 给每行绑定相对 gameStart/probe 的绝对时间戳，便于区分游戏请求与直连探针。
        self.result["backend"]["lines"] = self.srv_lines
        self.result["backend"]["exitCode"] = self.srv.poll()
        self.save()

    # ---------- 游戏 ----------
    def start_game(self):
        game_env = dict(os.environ)
        for k, sub in (("APPDATA", "Roaming"), ("LOCALAPPDATA", "Local"), ("USERPROFILE", "User"), ("TEMP", "Temp"), ("TMP", "Temp")):
            game_env[k] = os.path.join(self.home, sub)
        game_env["GTBOX_DATA_DIR"] = self.data
        self.result["envForGame"] = {k: game_env[k] for k in ("APPDATA", "LOCALAPPDATA", "USERPROFILE", "TEMP", "TMP", "GTBOX_DATA_DIR")}
        exe = os.path.join(self.game, "Bastion.exe")
        args = ["-screen-fullscreen", "0", "-screen-width", "1280", "-screen-height", "750"]
        self.result["game"] = {"exe": exe, "args": args, "exeSha256Before": sha256_file(exe),
                               "assemblyCSharpSha256Before": sha256_file(os.path.join(self.game, "Bastion_Data", "Managed", "Assembly-CSharp.dll"))}
        self.glog = open(os.path.join(self.out, "game-stdout.log"), "wb")
        self.gerr = open(os.path.join(self.out, "game-stderr.log"), "wb")
        self.game_t0 = time.monotonic()
        self.gamep = subprocess.Popen([exe] + args, cwd=self.game, env=game_env, stdin=subprocess.DEVNULL, stdout=self.glog, stderr=self.gerr)
        self.result["game"]["pid"] = self.gamep.pid
        self.result["game"]["startedAt"] = now_iso()
        self.result["game"]["lines"] = []
        self.phase = {"name": "launch", "gameMonotonic": self.game_t0, "serveMonotonic": self.srv_t0}
        self.save()
        self.step("game-started", pid=self.gamep.pid, exe=exe)

    def snapshot(self, label, verbose=False):
        rc = self.gamep.poll()
        ev = {"label": label, "at": now_iso(), "t": round(time.monotonic() - self.game_t0, 2), "alive": rc is None, "exitCode": rc}
        if rc is not None:
            ev["error"] = "game exited"
            return ev
        w, allw = pick_window(self.gamep.pid)
        ev["windows"] = [{"cls": x["cls"], "title": x["title"], "visible": x["visible"]} for x in allw if x["visible"]]
        if not w:
            ev["error"] = "no visible window"
            return ev
        hwnd = w["hwnd"]
        ev["window"] = {"hwnd": hex(hwnd), "cls": w["cls"], "title": w["title"]}
        fg_ok = False
        for attempt in range(3):
            fg, tries = ensure_foreground(hwnd)
            if not fg:
                time.sleep(0.4)
                continue
            l, t, r, b = rect(hwnd)
            ev["window"]["rect"] = [l, t, r, b]
            ev["window"]["size"] = [r - l, b - t]
            try:
                im = ImageGrab.grab(bbox=(l, t, r, b), all_screens=True)
            except Exception as e:
                ev["shotError"] = repr(e)
                break
            # 如果截图时前台已不是目标窗口，重试，避免把其它窗口当证据。
            if user32.GetForegroundWindow() == hwnd:
                fg_ok = True
                break
            time.sleep(0.25)
        if not fg_ok:
            ev["error"] = "could not keep target foreground for screenshot"
            return ev
        base = os.path.join(self.out, f"shot-{label}")
        ev["shot"] = base + ".png"
        im.save(ev["shot"])
        ev["pixels"] = img_stats(im)
        ev["foreground"] = True
        ev["foregroundTries"] = tries
        z = ocr_file(ev["shot"], "zh-Hans-CN", base)
        e = ocr_file(ev["shot"], "en-US", base)
        ev["ocr_zh"] = {k: z.get(k) for k in ("ok", "returncode", "text", "norm", "boxes", "rawFile") if k in z}
        ev["ocr_en"] = {k: e.get(k) for k in ("ok", "returncode", "text", "norm", "boxes", "rawFile") if k in e}
        ev["match"] = self.analyze(ev)
        self.result["samples"].append(ev)
        self.save()
        return ev

    def analyze(self, ev):
        zn = ev["ocr_zh"].get("norm", "")
        en = ev["ocr_en"].get("norm", "")
        expected_zh = ["继续游戏", "退出", "新游戏", "高分榜", "画廊", "制作人员", "显示模式：", "全屏窗口", "全屏", "主菜单", "保存", "开始", "取消", "提交", "重置", "跳过", "进入"]
        zh_hits = [s for s in expected_zh if s in zn]
        expected_en = ["continue", "quit", "newgame", "highscores", "gallery", "credits", "displaymode", "fullwindow", "mainmenu"]
        en_hits = [s for s in expected_en if s in en]
        return {"zhExpectedFound": zh_hits, "enExpectedFound": en_hits}

    def find_continue_box(self, ev):
        # 优先中文 BOX（后端译文），其次英文 BOX（原文）来定位按钮中心。
        for lang, key in (("zh", "ocr_zh"), ("en", "ocr_en")):
            for bx in ev[key].get("boxes", []):
                n = re.sub(r"\s+", "", bx["text"]).lower()
                if lang == "zh" and n in ("继续游戏", "继续"):
                    return bx, lang
                if lang == "en" and n == "continue":
                    return bx, lang
        return None, None

    def click_box(self, ev, bx, why):
        l, t, r, b = ev["window"]["rect"]
        x = l + bx["x"] + bx["w"] / 2.0
        y = t + bx["y"] + bx["h"] / 2.0
        w, _ = pick_window(self.gamep.pid)
        if w:
            ensure_foreground(w["hwnd"])
        click_abs(x, y)
        self.result["actions"].append({"t": round(time.monotonic() - self.game_t0, 2), "type": "click", "why": why,
                                       "screenPoint": [round(x, 1), round(y, 1)], "box": bx})
        self.save()

    def run_observations(self):
        # 1) 等窗口出现
        deadline = time.time() + self.a.window_timeout
        hwnd = None
        while time.time() < deadline:
            if self.gamep.poll() is not None:
                self.result["game"]["earlyExit"] = self.gamep.returncode
                self.save()
                return
            w, _ = pick_window(self.gamep.pid)
            if w:
                hwnd = w["hwnd"]
                self.result["game"]["windowSeenAtSeconds"] = round(time.monotonic() - self.game_t0, 2)
                self.save()
                break
            time.sleep(0.25)
        if hwnd is None:
            self.result["game"]["windowTimeout"] = True
            self.save()
            return

        # 2) 定时/动态采样直到主菜单出现并稳定；若在警告页看到 Continue 按钮则真实点击一次。
        clicked_at = None
        menu_seen_at = None
        last_menu_sig = None
        stable_since = None
        next_t = self.a.first_shot_at
        idx = 0
        idx_menu = 0
        end_deadline = time.monotonic() + self.a.max_observe
        while time.monotonic() < end_deadline:
            if self.gamep.poll() is not None:
                break
            wait = next_t - (time.monotonic() - self.game_t0)
            # 点击后立即安排 +1.8s / +4.2s 两次主菜单截图（首次出现在点击后的动画期间）。
            if clicked_at is not None and wait > 4.6 and len([x for x in self.result["samples"] if x["label"].startswith("after-click")]) == 0:
                wait = max(0.0, clicked_at + 2.0 - time.monotonic())
            if wait < 0:
                wait = 0
            time.sleep(wait)
            elapsed = time.monotonic() - self.game_t0
            if self.gamep.poll() is not None:
                break
            if clicked_at is None:
                idx += 1
                label = f"pre-click-{idx}-t{elapsed:.1f}"
            else:
                idx_menu += 1
                label = f"after-click-{idx_menu}-t{elapsed:.1f}"
            ev = self.snapshot(label)
            if "match" not in ev:
                break
            m = ev["match"]
            en = ev["ocr_en"].get("norm", "")
            zh = ev["ocr_zh"].get("norm", "")
            is_main = any(s in m["zhExpectedFound"] for s in ("新游戏", "高分榜", "画廊", "制作人员", "全屏窗口")) or any(s in en for s in ("newgame", "highscores", "gallery", "credits"))
            is_warning = ("continue" in en or "继续游戏" in zh) and not is_main
            if clicked_at is None and is_warning:
                bx, lang = self.find_continue_box(ev)
                if bx is not None:
                    self.result["actions"].append({"t": round(elapsed, 2), "type": "warning-detected", "via": lang, "zhButtons": [b["text"] for b in ev["ocr_zh"].get("boxes", []) if re.sub(r"\s+", "", b["text"]) in ("继续游戏", "退出", "继续", "退出游戏")]})
                    self.click_box(ev, bx, "警告页 Continue按钮：点击一次进入主菜单")
                    clicked_at = time.monotonic()
                    next_t = self.a.first_shot_at + 10000  # 点击后按 after-click 计划
                    continue
            if clicked_at is not None and is_main:
                if menu_seen_at is None:
                    menu_seen_at = time.monotonic()
                sig = zh[:200]
                if sig != last_menu_sig:
                    last_menu_sig = sig
                    stable_since = time.monotonic()
                # 至少两张 after-click 截图，且最近一张出现在稳定后；再多等一次 1.8s 后收尾。
                after_n = len([x for x in self.result["samples"] if x["label"].startswith("after-click")])
                if after_n >= 2 and (time.monotonic() - (stable_since or time.monotonic())) >= 1.2:
                    break
            # 若首次启动直接进主菜单（无警告页），稳定后也收尾。
            if clicked_at is None and is_main and idx >= 2:
                break
            if clicked_at is not None:
                after_n = len([x for x in self.result["samples"] if x["label"].startswith("after-click")])
                if after_n >= 4:
                    break
                next_t = 0  # 下一次循环立即按 after-click 计划节奏截
                # 固定 1.9s 间隔，避免连续猛截
                time.sleep(max(0.0, clicked_at + 2.0 + after_n * 1.9 - time.monotonic()))
            else:
                next_t = elapsed + self.a.interval
            if elapsed > 35 and clicked_at is None:
                break

    def finalize_game_evidence(self):
        if self.gamep is None:
            return
        rc = self.gamep.poll()
        self.result["game"]["aliveBeforeClose"] = rc is None
        if rc is None:
            w, _ = pick_window(self.gamep.pid)
            if w:
                user32.PostMessageW(w["hwnd"], 0x0010, 0, 0)
                self.result["game"]["wmCloseSent"] = True
            deadline = time.time() + 5
            while time.time() < deadline and self.gamep.poll() is None:
                time.sleep(0.2)
        if self.gamep.poll() is None:
            self.result["game"]["killedTreeByHarness"] = True
            kill_pid_tree(self.gamep.pid)
            try:
                self.gamep.wait(timeout=5)
            except Exception:
                pass
        self.result["game"]["exitCode"] = self.gamep.poll()
        # 只清理本轮 game pid 新派生出的 UnityCrashHandler64。
        for cp in crash_procs():
            try:
                pid = int(cp["ProcessId"]); ppid = int(cp.get("ParentProcessId") or 0)
            except Exception:
                continue
            if ppid == self.gamep.pid and pid not in [int(x["ProcessId"]) for x in self.before_crash]:
                kill_pid_plain(pid)
                self.result["game"].setdefault("killedCrashHandlerPids", []).append(pid)
        self.gamep = None
        for f in (getattr(self, "glog", None), getattr(self, "gerr", None)):
            try:
                if f:
                    f.close()
            except Exception:
                pass
        self.result["game"]["exeSha256After"] = sha256_file(os.path.join(self.game, "Bastion.exe"))
        self.result["game"]["assemblyCSharpSha256After"] = sha256_file(os.path.join(self.game, "Bastion_Data", "Managed", "Assembly-CSharp.dll"))
        self.result["game"]["exeUnchanged"] = self.result["game"]["exeSha256Before"] == self.result["game"]["exeSha256After"]
        self.result["game"]["assemblyCSharpUnchanged"] = self.result["game"]["assemblyCSharpSha256Before"] == self.result["game"]["assemblyCSharpSha256After"]
        # 复制 BepInEx 日志和 XUnity 自缓存/符号链接状态到证据目录。
        be = os.path.join(self.game, "BepInEx")
        for rel in ("LogOutput.log", os.path.join("Translation", "zh", "Text", "_AutoGeneratedTranslations.txt")):
            p = os.path.join(be, rel)
            if os.path.exists(p):
                dst = os.path.join(self.out, os.path.basename(rel))
                shutil.copy2(p, dst)
                self.result.setdefault("bepinexArtifacts", {})[rel] = {"size": os.path.getsize(p), "sha256": sha256_file(p), "copiedTo": dst}
            else:
                self.result.setdefault("bepinexArtifacts", {})[rel] = {"exists": False}
        self.save()

    def probe_latency(self):
        # 仅在游戏已结束、serve 仍存活时直连本机端点测 TTFB（XUnity 实际由插件发起请求，这一步只量本地查询耗时）。
        self.probe_t0 = time.monotonic()
        port = self.port
        keys = {"Continue": "继续游戏", "Quit": "退出", "New Game": "新游戏", "Gallery": "画廊", "High Scores": "高分榜",
                "Credits": "制作人员", "Display Mode:": "显示模式：", "Full Window": "全屏窗口", "Accept and Continue": "接受并继续"}
        results = {}
        conn = http.client.HTTPConnection("127.0.0.1", port, timeout=3)
        for orig, expected in keys.items():
            samples = []
            statuses = []
            body_ok = []
            path = "/?from=en&to=zh&text=" + urllib.parse.quote(orig, safe="")
            for i in range(13):
                t = time.perf_counter()
                conn.request("GET", path)
                resp = conn.getresponse()
                body = resp.read()
                ms = (time.perf_counter() - t) * 1000.0
                statuses.append(resp.status)
                try:
                    text = body.decode("utf-8")
                except Exception:
                    text = ""
                if i >= 3:
                    samples.append(ms)
                    body_ok.append(text == expected)
            samples_s = sorted(samples)
            results[orig] = {"statusAll200": all(s == 200 for s in statuses), "allBodiesMatchExpected": all(body_ok), "expected": expected,
                             "n": len(samples), "minMs": round(min(samples), 3), "medianMs": round(samples_s[len(samples_s) // 2], 3),
                             "p95Ms": round(samples_s[min(len(samples_s) - 1, int(0.95 * len(samples_s)))], 3), "maxMs": round(max(samples), 3)}
        conn.close()
        self.result["directProbe"] = {"note": "游戏进程已结束后直连 serve 的本地 HTTP TTFB；不计入游戏阶段命中数。3 次 warmup + 10 次测量/键。", "port": port, "results": results,
                                      "absoluteStartMonotonicOffsetToServe": round(self.probe_t0 - self.srv_t0, 3)}
        self.save()

    def summarize_backend(self):
        if self.srv_t0 is None:
            return
        lines = self.srv_lines
        hit_re = re.compile(r"^\s*命中\s+(.*?)\s+→\s+(.*?)\s+\[(\d+)/(\d+)\]")
        miss_re = re.compile(r"^\s*未命中累计\s+(\d+)")
        game_start_abs = self.phase.get("gameMonotonic")
        probe_start_abs = getattr(self, "probe_t0", None)
        hits = []
        for x in lines:
            mm = hit_re.match(x["line"])
            if mm:
                abs_t = self.srv_t0 + x["t"]
                phase = "startup/probe-before-game" if (game_start_abs is None or abs_t < game_start_abs) else ("game" if (probe_start_abs is None or abs_t < probe_start_abs - 0.7) else "directProbe")
                hits.append({"tSinceServeStart": x["t"], "source": mm.group(1), "translated": mm.group(2), "cumulativeHits": int(mm.group(3)), "cumulativeMisses": int(mm.group(4)), "phase": phase})
        misses_cum = [int(mm.group(1)) for x in lines if (mm := miss_re.match(x["line"]))]
        game_hits = [h for h in hits if h["phase"] == "game"]
        self.result["backend"]["hits"] = hits
        self.result["backend"]["summary"] = {"cumulativeHitsFromHitLines": max([h["cumulativeHits"] for h in hits], default=0),
                                             "maxCumulativeMisses": max(misses_cum, default=0),
                                             "gamePhaseHitCount": len(game_hits),
                                             "gamePhaseHitSources": [h["source"] for h in game_hits],
                                             "predictedGameMisses": max([h["cumulativeMisses"] for h in game_hits], default=0),
                                             "allHitLinesWithPhase": hits}
        self.result["backend"]["stdoutAttribution"] = "gtbox-cli --cli xunity-serve stdout 的 命中/未命中 实时行；tSinceServeStart 为取证宿主读到该行的时间（插件请求到日志行会受 serve 500ms 轮询影响）"
        self.save()

    def run(self):
        os.makedirs(self.out, exist_ok=True)
        for sub in ("Roaming", "Local", "Temp", "User", "LocalLow\\Impy\\Bastion"):
            os.makedirs(os.path.join(self.home, sub), exist_ok=True)
        os.makedirs(self.data, exist_ok=True)
        self.result["paths"] = {"gameCopy": self.game, "out": self.out, "home": self.home, "data": self.data,
                                "cli": self.cli, "backupInGameFolder": self.backup_dir, "realLocalLow": self.real_ll}
        self.result["cliVersion"] = subprocess.run([self.cli, "--version"], capture_output=True, timeout=20).stdout.decode("utf-8", "replace").strip()
        self.save()
        try:
            self.before_crash = crash_procs()
            self.isolate_registry()
            self.isolate_locallow()
            self.choose_port()
            self.start_serve()
            # 确保 serve 已加载 20 条可用译文、项目 226 条，记录启动原文。
            self.result["backend"]["startupLines"] = [x["line"] for x in self.srv_lines]
            self.save()
            self.start_game()
            self.run_observations()
            self.finalize_game_evidence()
            if self.srv is not None and self.srv.poll() is None and self.result["backend"].get("ready"):
                self.probe_latency()
            self.summarize_backend()
        except Exception as e:
            import traceback
            self.result["error"] = repr(e)
            self.result["traceback"] = traceback.format_exc()
            self.save()
            print(traceback.format_exc(), file=sys.stderr, flush=True)
        finally:
            try:
                if self.gamep is not None:
                    self.finalize_game_evidence()
            except Exception as e:
                self.result.setdefault("cleanupWarnings", []).append("finalize_game: " + repr(e))
            try:
                self.stop_serve()
            except Exception as e:
                self.result.setdefault("cleanupWarnings", []).append("stop_serve: " + repr(e))
            try:
                self.restore_locallow()
            except Exception as e:
                self.result.setdefault("cleanupWarnings", []).append("restore_locallow: " + repr(e))
            try:
                self.restore_registry()
            except Exception as e:
                self.result.setdefault("cleanupWarnings", []).append("restore_registry: " + repr(e))
            # 最终以实时系统状态验证：无本轮 PID 残留、真实 LocalLow 非 junction、原件哈希未变。
            remaining = []
            for pid in (self.result.get("game", {}).get("pid"), self.result.get("backend", {}).get("pid")):
                if pid:
                    p = subprocess.run(["tasklist", "/FI", f"PID eq {pid}", "/FO", "CSV", "/NH"], capture_output=True, timeout=15)
                    txt = p.stdout.decode("mbcs", "replace").strip()
                    if f'"{pid}"' in txt:
                        remaining.append({"pid": pid, "line": txt})
            self.result["final"] = {"remainingTrackedPids": remaining,
                                    "crashHandlersAfter": crash_procs(),
                                    "realLocalLowIsJunction": bool(os.path.islink(self.real_ll)),
                                    "realLocalLowExists": os.path.isdir(self.real_ll),
                                    "staleOrigLeft": os.path.exists(self.orig_ll),
                                    "finishedAt": now_iso()}
            self.save()


def main():
    raise SystemExit("REFUSED: 本文件是未完成、未执行的草稿，未接入临时用户隔离，禁止运行；见 docs/evidence/g21-unity-runtime-verify-2026-12-27.md")
    ap = argparse.ArgumentParser()
    ap.add_argument("--game", required=True)
    ap.add_argument("--cli", default=r"H:\Game\Other\GTBox\gtbox-cli.exe")
    ap.add_argument("--data", required=True)
    ap.add_argument("--home", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--first-shot-at", type=float, default=7.0)
    ap.add_argument("--interval", type=float, default=1.8)
    ap.add_argument("--window-timeout", type=float, default=25.0)
    ap.add_argument("--max-observe", type=float, default=40.0)
    a = ap.parse_args()
    r = Runner(a)
    r.run()
    print(json.dumps({"done": True, "out": r.out, "error": r.result.get("error"), "final": r.result.get("final")}, ensure_ascii=False), flush=True)
    return 0 if not r.result.get("error") and not r.result.get("cleanupWarnings") else 1


if __name__ == "__main__":
    sys.exit(main())
