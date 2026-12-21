#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""GoingFlat 语言切换真实驱动（task-98）。

目的：弥补上一轮（task-93）的缺口——上轮在 Language 列表尚未停稳时点击 (110,846)，
命中了仍在惯性滚动中的“Español”。本脚本每轮重新 OCR 取 BOX 坐标，
只在“简体中文”行可见、且连续两次观测（间隔 >= settle 秒）该行 y 坐标稳定、
底部返回按钮同时可见时，才按 BOX 中心换算成客户区坐标点击。

- 只操作本脚本启动的 PID；APPDATA/LOCALAPPDATA/TEMP 指向隔离目录；不写原游戏。
- 截图：PrintWindow(PW_RENDERFULLCONTENT) 本窗口像素；OCR：Windows.Media.Ocr（zh-Hans-CN / en-US）。
- 关键帧额外做裁剪放大（2x）OCR，输出 *.zoom.ocr-zh-Hans-CN.txt。
- 所有步骤截图、OCR 原文（含 BOX 坐标）、状态机事件写入 --out。
"""
import argparse
import ctypes
import ctypes.wintypes as wt
import json
import os
import subprocess
import sys
import time
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import observe_i18n as ob  # noqa: E402

user32 = ctypes.windll.user32
user32.SetProcessDPIAware()

MARKERS = ("【中】", "汉化", "测试文本", "汉化测试文本")
CANDS = ("简体中文", "简 体 中 文", "简体中 文", "简体 中文")


def parse_ocr(raw):
    text, boxes = "", []
    for line in raw.splitlines():
        if line.startswith("TEXT="):
            text = line[5:]
        elif line.startswith("BOX\t"):
            p = line.split("\t")
            if len(p) >= 6:
                try:
                    boxes.append({"x": int(p[1]), "y": int(p[2]), "w": int(p[3]), "h": int(p[4]), "text": p[5]})
                except ValueError:
                    pass
    return text, boxes


def run_ocr(path, lang):
    try:
        r = subprocess.run([ob.OCR, path, lang], capture_output=True, timeout=60)
        raw = r.stdout.decode("utf-8", "replace")
        err = r.stderr.decode("utf-8", "replace")
        if err.strip():
            raw += "\n[stderr]\n" + err
        return raw
    except Exception as e:  # noqa: BLE001
        return "ERROR=" + str(e)


def client_offset(hwnd):
    """PrintWindow 图像坐标(窗口 rect 原点) -> 客户区坐标 的偏移。"""
    wr = wt.RECT()
    user32.GetWindowRect(hwnd, ctypes.byref(wr))
    pt = wt.POINT(0, 0)
    user32.ClientToScreen(hwnd, ctypes.byref(pt))
    return pt.x - wr.left, pt.y - wr.top


def click_img(hwnd, ix, iy, log):
    """按截图(窗口)像素坐标点击：换算为客户区坐标后 PostMessage 到本窗口。"""
    ox, oy = client_offset(hwnd)
    cx, cy = int(round(ix - ox)), int(round(iy - oy))
    ob.click(hwnd, cx, cy)
    log.append({"act": "click", "img": [round(ix, 1), round(iy, 1)], "client": [cx, cy], "offset": [ox, oy]})


def esc(hwnd):
    lp = 1
    user32.PostMessageW(hwnd, 0x0100, 0x1B, lp)
    time.sleep(0.06)
    user32.PostMessageW(hwnd, 0x0101, 0x1B, lp)


def post_wheel(hwnd, notches, cx=280, imgy=600):
    """PostMessage WM_MOUSEWHEEL（屏幕坐标），不移动系统光标。notches<0 向下。"""
    l, t, r, b = ob.rect(hwnd)
    sx, sy = l + cx + 8, t + imgy + 31
    for _ in range(abs(int(notches))):
        delta = -120 if notches < 0 else 120
        wp = ((delta & 0xFFFF) << 16) & 0xFFFFFFFF
        lp = ((sy & 0xFFFF) << 16) | (sx & 0xFFFF)
        user32.PostMessageW(hwnd, 0x020A, wp, lp)
        time.sleep(0.09)


def sys_wheel(hwnd, notches, cx=280, cy=600):
    """系统级滚轮（需前景）。仅当 PostMessage 滚轮无效时使用。"""
    ob.activate(hwnd)
    ob.wheel(hwnd, cx, cy, notches)


class Session:
    def __init__(self, args):
        self.args = args
        self.out = os.path.abspath(args.out)
        os.makedirs(self.out, exist_ok=True)
        self.appdata = os.path.abspath(args.appdata)
        os.makedirs(os.path.join(self.appdata, "LocalAppData"), exist_ok=True)
        os.makedirs(os.path.join(self.appdata, "Temp"), exist_ok=True)
        self.log = []
        self.steps = []
        self.seq = 0
        self.t0 = 0.0
        self.hwnd = None
        self.last_simplified = None  # (y, t_wall)
        self.wheel_mode = getattr(args, "wheel_mode", "sys")
        self.wheel_count = 0
        self.switched = False
        self.done_zh = False
        self.zh_switch_at = None
        self.last_state = None
        self.state_since = 0.0
        self.act_cooldown_until = 0.0

    def elapsed(self):
        return round(time.time() - self.t0, 2)

    def event(self, **kw):
        kw["t"] = self.elapsed()
        self.log.append(kw)

    def save_summary(self, extra=None):
        data = {"exe": self.args.exe, "out": self.out, "appdata": self.appdata, "events": self.log,
                "steps": self.steps, "switched": self.switched, "wheelMode": self.wheel_mode,
                "wheelCount": self.wheel_count}
        if extra:
            data.update(extra)
        with open(os.path.join(self.out, "drive-summary.json"), "w", encoding="utf-8") as f:
            json.dump(data, f, ensure_ascii=False, indent=2)

    def snap(self, tag, en=False, zoom=False):
        self.seq += 1
        idx = self.seq
        shot = os.path.join(self.out, f"step-{idx:02d}-{tag}.png")
        ok, im = ob.screenshot_window(self.hwnd, shot)
        raw_zh = run_ocr(shot, "zh-Hans-CN")
        with open(os.path.join(self.out, f"step-{idx:02d}-{tag}.ocr-zh-Hans-CN.txt"), "w", encoding="utf-8") as f:
            f.write(raw_zh)
        text_zh, boxes_zh = parse_ocr(raw_zh)
        rec = {"step": idx, "t": self.elapsed(), "tag": tag, "shot": os.path.basename(shot), "capture": "PrintWindow" if ok else "failed",
               "size": list(im.size) if ok else None,
               "text_zh": text_zh, "boxes_zh": boxes_zh}
        if en:
            raw_en = run_ocr(shot, "en-US")
            with open(os.path.join(self.out, f"step-{idx:02d}-{tag}.ocr-en-US.txt"), "w", encoding="utf-8") as f:
                f.write(raw_en)
            rec["text_en"] = parse_ocr(raw_en)[0]
        if zoom and ok:
            w, h = im.size
            crop = im.crop((0, 60, w, h)).resize((int(w * 2), int((h - 60) * 2)), Image.LANCZOS)
            zp = os.path.join(self.out, f"step-{idx:02d}-{tag}.zoom2x.png")
            crop.save(zp)
            raw_z = run_ocr(zp, "zh-Hans-CN")
            with open(os.path.join(self.out, f"step-{idx:02d}-{tag}.zoom2x.ocr-zh-Hans-CN.txt"), "w", encoding="utf-8") as f:
                f.write(raw_z)
            rec["text_zoom_zh"] = parse_ocr(raw_z)[0]
        norm = "".join(text_zh.split())
        rec["cjkCount"] = sum(1 for ch in norm if "\u4e00" <= ch <= "\u9fff")
        rec["markerHits"] = {m: (m in norm) for m in MARKERS}
        rec["hasMarker"] = any(m in norm for m in ("汉化测试文本", "测试文本", "汉化"))
        self.steps.append(rec)
        return rec

    # -------- 画面判定 --------
    @staticmethod
    def find_box(boxes, needles, exclude_y_lt=None, max_y=None, min_y=None):
        for b in boxes:
            t = b["text"].lower().replace(" ", "")
            if any(n.lower().replace(" ", "") in t for n in needles):
                cy = b["y"] + b["h"] / 2.0
                if exclude_y_lt is not None and cy < exclude_y_lt:
                    continue
                if max_y is not None and cy > max_y:
                    continue
                if min_y is not None and cy < min_y:
                    continue
                return b
        return None

    @staticmethod
    def find_simplified(boxes):
        for b in boxes:
            t = "".join(b["text"].split())
            if "简体中文" in t or ("简体" in t and "中文" in t) or ("简" in t and "体中" in t and "文" in t):
                return b
        # 宽松回退：识别到“体中 文”的碎片行
        for b in boxes:
            t = "".join(b["text"].split())
            if "体中" in t and "文" in t:
                return b
        return None

    def classify(self, rec):
        text, boxes = rec["text_zh"], rec["boxes_zh"]
        low = text.lower()
        norm = "".join(text.split())
        normlow = "".join(low.split())
        if rec["hasMarker"]:
            return "zh_marker"
        # 主菜单优先：含 Desk mode / New game + Saves / Settings。不能因 “Support on Patreon” 的 port 把它当语言列表。
        if "deskmode" in normlow or ("newga" in normlow and ("saves" in normlow or "settings" in normlow)):
            # 已点击 Language 打开的页面标题含 PHONE SETTINGS、选项含 Deutsch/Português；主菜单没有这些
            if not any(k in normlow for k in ("deutsch", "portugues", "português", "english", "türk", "turk")):
                return "main"
        if "phonesettings" in normlow:
            return "lang_menu"
        if "language" in low and any(k in normlow for k in ("english", "deutsch", "portugues", "português", "espan", "españ", "espahol", "espafio", "espano", "français", "francais", "franqais", "日本", "简体", "体中", "türk", "turk", "рус", "arab", "عرب")):
            return "lang_menu"
        if ("older" in low and ("18" in low or "yes" in low)) or ("before we start" in low):
            return "age"
        if "understand" in low and ("adult themes" in low or "content" in low):
            return "content"
        if "new in this update" in low or ("experimental" in low and "continue" in low):
            return "update"
        if any(k in norm for k in ("设置", "語言", "语言", "存檔", "存档", "退出", "继续", "返回")):
            return "zh_no_marker"
        return "unknown"

    # -------- 主循环 --------
    def run(self, timeout=210.0):
        args = self.args
        env = dict(os.environ)
        env["APPDATA"] = self.appdata
        env["LOCALAPPDATA"] = os.path.join(self.appdata, "LocalAppData")
        env["TEMP"] = env["TMP"] = os.path.join(self.appdata, "Temp")
        exe = os.path.abspath(args.exe)
        outlog = os.path.join(args.out, "stdout.txt")
        errlog = os.path.join(args.out, "stderr.txt")
        logf = open(outlog, "wb")
        errf = open(errlog, "wb")
        cmd = [exe] + (args.args.split() if args.args.strip() else [])
        tlaunch = time.time()
        p = subprocess.Popen(cmd, cwd=os.path.dirname(exe), env=env, stdout=logf, stderr=errf)
        self.t0 = time.time()
        self.event(act="launch", pid=p.pid, cmd=cmd)
        deadline = self.t0 + timeout
        hwnd = None
        try:
            # 等窗口出现
            while time.time() < deadline and p.poll() is None:
                w, _ = ob.pick_window(p.pid)
                if w:
                    hwnd = w["hwnd"]
                    break
                time.sleep(0.8)
            if not hwnd:
                self.event(act="no_window", alive=p.poll() is None)
                return 1
            self.hwnd = hwnd
            l, t, r, b = ob.rect(hwnd)
            self.event(act="window", hwnd=hex(hwnd), rect=[l, t, r, b], size=[r - l, b - t],
                       offset=list(client_offset(hwnd)), popenElapsed=round(time.time() - tlaunch, 2))
            # 首帧（启动加载）
            settle = args.settle
            while time.time() < deadline and p.poll() is None:
                rec = self.snap("poll")
                state = self.classify(rec)
                now = time.time()
                if state != self.last_state:
                    self.event(act="state", state=state, step=rec["step"], text=rec["text_zh"][:220])
                    self.last_state = state
                    self.state_since = now
                tag = f"s{rec['step']:02d}-{state}"
                # 命名归档（复制关键帧摘要到 log）
                boxes = rec["boxes_zh"]

                if state == "unknown":
                    time.sleep(1.2)
                    continue

                if state == "age":
                    # 只点按钮“Yes, I'm 18 or older”（旧脚本误点标题行导致空转）；标题 “Are you 18 or older?” 不可点。
                    bx = self.find_box(boxes, ["yes"])
                    if bx is None:
                        bx = self.find_box(boxes, ["older"], min_y=400)
                    if bx and now >= self.act_cooldown_until:
                        self.event(act="click_age", step=rec["step"], box=bx)
                        click_img(hwnd, bx["x"] + bx["w"] / 2.0, bx["y"] + bx["h"] / 2.0, self.log)
                        self.act_cooldown_until = now + 3.2
                    time.sleep(1.2)
                    continue

                if state == "content":
                    bx = self.find_box(boxes, ["understand"])
                    if bx and now >= self.act_cooldown_until:
                        self.event(act="click_content", step=rec["step"], box=bx)
                        click_img(hwnd, bx["x"] + bx["w"] / 2.0, bx["y"] + bx["h"] / 2.0, self.log)
                        self.act_cooldown_until = now + 3.5
                    time.sleep(1.2)
                    continue

                if state == "update":
                    bx = self.find_box(boxes, ["continue"])
                    if bx and now >= self.act_cooldown_until:
                        self.event(act="click_update", step=rec["step"], box=bx)
                        click_img(hwnd, bx["x"] + bx["w"] / 2.0, bx["y"] + bx["h"] / 2.0, self.log)
                        self.act_cooldown_until = now + 3.5
                    time.sleep(1.2)
                    continue

                if state == "main":
                    bx = self.find_box(boxes, ["language", "langua", "lan6i", "l-anguage", "l-aeguage", "eanguage", "landuage", "la ng age", "l anguage"])
                    if bx is None:
                        # OCR 把 Language 认花时的位置回退：主菜单右列与 Settings 同行（旧 lang2 t64 实测中心 407,758）
                        sb = self.find_box(boxes, ["settings", "seqqings", "seqings", "setlings", "se ttings"])
                        if sb is not None:
                            bx = {"x": 345, "y": sb["y"] + sb["h"] / 2.0 - 18, "w": 120, "h": 36, "text": "<fallback-right-of-settings>"}
                        else:
                            bx = {"x": 345, "y": 740, "w": 120, "h": 36, "text": "<fallback-main-language-405,758>"}
                    if now >= self.act_cooldown_until:
                        self.snap("main-before-language-en", en=True, zoom=True)
                        self.event(act="click_language", step=rec["step"], box=bx)
                        click_img(hwnd, bx["x"] + bx["w"] / 2.0, bx["y"] + bx["h"] / 2.0, self.log)
                        self.act_cooldown_until = now + 3.2
                        self.last_simplified = None
                    time.sleep(1.2)
                    continue

                if state == "lang_menu":
                    simp = self.find_simplified(boxes)
                    back = self.find_box(boxes, ["back"])
                    if simp:
                        cy = simp["y"] + simp["h"] / 2.0
                        same_as_before = (self.last_simplified is not None and abs(cy - self.last_simplified[0]) <= 2.0)
                        stable = same_as_before and (now - self.last_simplified[1] >= settle)
                        if stable and back and now >= self.act_cooldown_until:
                            self.snap("lang-menu-stable-before-zh", en=True, zoom=True)
                            self.event(act="click_simplified", step=rec["step"], box=simp, back=back,
                                       waitedStableSeconds=round(now - self.last_simplified[1], 2))
                            click_img(hwnd, simp["x"] + simp["w"] / 2.0, cy, self.log)
                            self.act_cooldown_until = now + 4.0
                            self.zh_switch_at = now
                            time.sleep(2.8)
                            continue
                        # 记录新的锚点（坐标变化则重置稳定计时）
                        if not same_as_before:
                            self.last_simplified = (cy, now)
                            self.event(act="simplified_anchor", step=rec["step"], cy=cy, box=simp)
                        time.sleep(0.9)
                        continue
                    # 简体尚不可见：滚动
                    if now >= self.act_cooldown_until and self.wheel_count < args.max_wheels:
                        self.wheel_count += 1
                        self.event(act="wheel", mode=self.wheel_mode, count=self.wheel_count, step=rec["step"])
                        if self.wheel_mode == "post":
                            post_wheel(hwnd, -8)
                        else:
                            sys_wheel(hwnd, -8)
                        self.act_cooldown_until = now + 2.2
                    elif now >= self.act_cooldown_until and self.wheel_mode == "post":
                        # PostMessage 滚轮未让简体出现 -> 切系统滚轮再试
                        self.event(act="fallback_sys_wheel", step=rec["step"])
                        self.wheel_mode = "sys"
                        self.act_cooldown_until = now + 0.5
                    time.sleep(1.2)
                    continue

                if state == "zh_marker":
                    if not self.switched:
                        self.switched = True
                        self.event(act="ZH_MARKER_FIRST_SEEN", step=rec["step"], cjk=rec["cjkCount"], text=rec["text_zh"][:400])
                        self.snap("zh-first-seen-en-zoom", en=True, zoom=True)
                        time.sleep(2.5)
                        continue
                    # 切换已确认：如果还没做“回主菜单/再进设置”的后处理
                    if not self.done_zh:
                        self.done_zh = True
                        self.post_zh(rec)
                        break
                    break

                if state == "zh_no_marker":
                    # 界面已是中文但没有测试标记（例如切到了别的语言或只有部分文字中文）
                    self.event(act="ZH_NO_MARKER", step=rec["step"], text=rec["text_zh"][:300])
                    time.sleep(1.5)
                    continue

            self.event(act="loop_end", alive=(p.poll() is None), exitCode=p.poll())
        finally:
            try:
                logf.close()
                errf.close()
            except Exception:
                pass
            if p.poll() is None and not args.keep_open:
                w, _ = ob.pick_window(p.pid)
                if w:
                    user32.PostMessageW(w["hwnd"], 0x0010, 0, 0)
                    dl = time.time() + 7
                    while time.time() < dl and p.poll() is None:
                        time.sleep(0.25)
                self.event(act="after_close", alive=(p.poll() is None), exitCode=p.poll())
            if p.poll() is None:
                self.event(act="harness_kill", pid=p.pid)
                subprocess.run(["taskkill", "/PID", str(p.pid), "/T", "/F"], stdout=subprocess.DEVNULL,
                               stderr=subprocess.DEVNULL, timeout=10)
                try:
                    p.wait(timeout=5)
                except Exception:
                    pass
            try:
                with open(outlog, "rb") as f:
                    st = f.read()[-3000:].decode("utf-8", "replace")
                with open(errlog, "rb") as f:
                    se = f.read()[-3000:].decode("utf-8", "replace")
                self.stdoutTail, self.stderrTail = st, se
            except Exception:
                self.stdoutTail = self.stderrTail = ""
            self.save_summary({"stdoutTail": self.stdoutTail, "stderrTail": self.stderrTail})
        return 0

    @staticmethod
    def pick_back(boxes):
        """优先点含 Back 文字的框（中文测试标记为 `【中】汉化测试文本：Back`，可能被 OCR 拆成两框）；
        不能取“最靠下的 OCR 框”——那会取到杂散数字框而误点别的语言项（attempt3 的教训）。"""
        back = Session.find_box(boxes, ["back"], min_y=880)
        if back is not None:
            return back
        cands = [b for b in boxes if b["y"] + b["h"] / 2.0 > 890 and
                 ("汉化" in b["text"] or "测试" in b["text"] or "返回" in b["text"] or "back" in b["text"].lower())]
        if cands:
            return cands[0]
        return {"x": 230, "y": 915, "w": 100, "h": 30, "text": "<fallback-position>"}

    @staticmethod
    def still_langpage(r):
        norm = "".join(r["text_zh"].split()).lower()
        return r["hasMarker"] and ("phonesettings" in norm or "language" in norm) and any(
            k in norm for k in ("english", "deutsch", "espa", "fran", "简体", "体中", "back", "рус", "pycc"))

    def post_zh(self, rec):
        """切换成功后：等待稳定 -> 截语言页 -> 点 Back 文字 -> 截主菜单 -> 再进 Settings→Language -> 截设置页 -> 回主菜单。"""
        args = self.args
        hwnd = self.hwnd
        time.sleep(2.2)
        r1 = self.snap("zh-lang-page", en=True, zoom=True)
        self.event(act="post_zh_langpage", step=r1["step"], hasMarker=r1["hasMarker"], cjk=r1["cjkCount"],
                   text=r1["text_zh"][:400])
        target = self.pick_back(r1["boxes_zh"])
        self.event(act="click_zh_back", step=r1["step"], box=target)
        click_img(hwnd, target["x"] + target["w"] / 2.0, target["y"] + target["h"] / 2.0, self.log)
        time.sleep(3.2)
        r2 = self.snap("zh-after-back", en=True, zoom=True)
        state2 = self.classify(r2)
        self.event(act="post_zh_after_back", step=r2["step"], state=state2, text=r2["text_zh"][:500])
        if self.still_langpage(r2):
            self.event(act="back_retry_escape", step=r2["step"])
            esc(hwnd)
            time.sleep(2.2)
            r2b = self.snap("zh-after-escape", en=True, zoom=True)
            self.event(act="post_zh_after_escape", step=r2b["step"], state=self.classify(r2b), text=r2b["text_zh"][:500])
            r2 = r2b
        if args.stop_after_back:
            return
        # 中文主菜单里再找 Language 入口（测试标记保留英文原文后缀 `…：Language`；OCR 也可能认成中文“语言”）
        target_lang = self.find_box(r2["boxes_zh"], ["language", "语言", "語言"], min_y=600)
        if target_lang is None:
            sb = self.find_box(r2["boxes_zh"], ["settings", "设置"], min_y=600)
            if sb is not None:
                target_lang = {"x": 345, "y": sb["y"] + sb["h"] / 2.0 - 16, "w": 120, "h": 32, "text": "<fallback-right-of-settings>"}
            else:
                target_lang = {"x": 350, "y": 735, "w": 120, "h": 40, "text": "<fallback-main-language-pos>"}
        self.event(act="click_zh_language_again", step=r2["step"], box=target_lang)
        click_img(hwnd, target_lang["x"] + target_lang["w"] / 2.0, target_lang["y"] + target_lang["h"] / 2.0, self.log)
        time.sleep(3.2)
        r3 = self.snap("zh-settings-again", en=True, zoom=True)
        self.event(act="post_zh_settings_again", step=r3["step"], state=self.classify(r3), text=r3["text_zh"][:500])
        # 再点 Back 回主菜单留最终画面（仅当当前确实在 Language 页面）
        if self.still_langpage(r3):
            t3 = self.pick_back(r3["boxes_zh"])
            self.event(act="click_zh_back_again", step=r3["step"], box=t3)
            click_img(hwnd, t3["x"] + t3["w"] / 2.0, t3["y"] + t3["h"] / 2.0, self.log)
            time.sleep(3.0)
            r4 = self.snap("zh-main-final", en=True, zoom=True)
            self.event(act="post_zh_final", step=r4["step"], state=self.classify(r4), text=r4["text_zh"][:500])


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--exe", required=True)
    ap.add_argument("--appdata", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--args", default="--windowed --resolution 563x1011")
    ap.add_argument("--timeout", type=float, default=210.0)
    ap.add_argument("--settle", type=float, default=2.4)
    ap.add_argument("--max-wheels", type=int, default=3)
    ap.add_argument("--wheel-mode", choices=["post", "sys"], default="sys")
    ap.add_argument("--keep-open", action="store_true")
    ap.add_argument("--stop-after-back", action="store_true")
    a = ap.parse_args()
    s = Session(a)
    rc = s.run(a.timeout)
    # stdout 仅 ASCII 摘要，完整中文在 drive-summary.json / OCR 文件
    brief = [{"step": r["step"], "t": r["t"], "tag": r["tag"], "marker": r["hasMarker"], "cjk": r["cjkCount"],
              "text": r["text_zh"][:90].encode("ascii", "backslashreplace").decode()} for r in s.steps[-14:]]
    print(json.dumps({"rc": rc, "switched": s.switched, "wheelMode": s.wheel_mode, "wheelCount": s.wheel_count,
                      "steps": len(s.steps), "events": s.log[-18:], "tail": brief}, ensure_ascii=True))
    return rc


if __name__ == "__main__":
    sys.exit(main())
