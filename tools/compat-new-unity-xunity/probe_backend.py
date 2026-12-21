#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""独立探测 xunity-serve 后端（不经游戏）：起隔离后端，查项目里 Excluded 只走后端的两条，打印响应并停后端。"""
import argparse
import os
import socket
import subprocess
import time
import urllib.parse
import urllib.request


def port_open(port):
    s = socket.socket(); s.settimeout(0.4)
    try:
        return s.connect_ex(("127.0.0.1", port)) == 0
    finally:
        s.close()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--cli", default=r"H:\Game\Other\GTBox\gtbox-cli.exe")
    ap.add_argument("--game", required=True)
    ap.add_argument("--data", required=True)
    ap.add_argument("--port", type=int, default=18774)
    ap.add_argument("--out", required=True)
    ap.add_argument("--texts", nargs="+", required=True)
    args = ap.parse_args()
    env = dict(os.environ); env["GTBOX_DATA_DIR"] = os.path.abspath(args.data)
    log = open(args.out, "wb")
    srv = subprocess.Popen([args.cli, "--cli", "xunity-serve", "--game", os.path.abspath(args.game), "--port", str(args.port)],
                           cwd=os.path.dirname(args.cli), env=env, stdin=subprocess.DEVNULL, stdout=log, stderr=subprocess.STDOUT,
                           creationflags=subprocess.CREATE_NEW_PROCESS_GROUP)
    try:
        deadline = time.time() + 15
        while time.time() < deadline and srv.poll() is None and not port_open(args.port):
            time.sleep(0.2)
        for t in args.texts:
            url = "http://127.0.0.1:%d/?%s" % (args.port, urllib.parse.urlencode({"from": "en", "to": "zh", "text": t}))
            try:
                with urllib.request.urlopen(url, timeout=8) as r:
                    data = r.read()
                    print("STATUS=%s LEN=%d TEXT=%r" % (r.status, len(data), data.decode("utf-8", "replace")))
            except Exception as e:
                print("ERR=%r" % (e,))
            time.sleep(0.2)
    finally:
        if srv.poll() is None:
            srv.terminate()
            try:
                srv.wait(timeout=4)
            except Exception:
                srv.kill()
        log.close()
    with open(args.out, "rb") as f:
        print("--- backend log ---")
        print(f.read().decode("utf-8", "replace"))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
