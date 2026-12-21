#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""用全新隔离 LocalLow 玩家配置运行命令（模拟首次启动 Bastion），不写真实 LocalLow/Bastion。

做法：备份真实 `%USERPROFILE%\\AppData\\LocalLow\\Impy\\Bastion` 到 --backup，随后把该目录改名到同父目录的
`Bastion.orig-r4-<pid>`、用目录 junction 把原路径指向空的 --fresh 目录，运行 `-- <command...>`，finally 里删除 junction
并把原目录改回。所有原始文件内容不动；异常/中断时打印备份与 orig 路径供恢复。只用于隔离取证。
"""
import argparse
import os
import shutil
import subprocess
import sys


def real_bastion():
    return os.path.join(os.environ.get("USERPROFILE") or os.path.expanduser("~"), "AppData", "LocalLow", "Impy", "Bastion")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--backup", required=True)
    ap.add_argument("--fresh", required=True)
    ap.add_argument("cmd", nargs=argparse.REMAINDER)
    a = ap.parse_args()
    cmd = a.cmd[1:] if a.cmd and a.cmd[0] == "--" else a.cmd
    if not cmd:
        print("no command", file=sys.stderr); return 2
    real = os.path.abspath(real_bastion())
    parent = os.path.dirname(real)
    orig = os.path.join(parent, "Bastion.orig-r4-%d" % os.getpid())
    backup = os.path.abspath(a.backup)
    fresh = os.path.abspath(a.fresh)
    os.makedirs(parent, exist_ok=True)
    if os.path.exists(orig):
        print("stale orig exists, refusing:", orig, file=sys.stderr); return 3
    had_real = os.path.isdir(real) and not os.path.isjunction(real)
    if os.path.exists(backup):
        print("backup already exists, refusing to overwrite:", backup, file=sys.stderr); return 3
    if had_real:
        shutil.copytree(real, backup)
        os.rename(real, orig)
    os.makedirs(fresh, exist_ok=True)
    subprocess.run(["cmd", "/c", "mklink", "/J", real, fresh], check=True, capture_output=True, text=True)
    rc = 1
    try:
        rc = subprocess.run(cmd).returncode
    finally:
        # 只删 junction（rmdir 对 junction 只移除链接，不进 fresh 删数据）
        subprocess.run(["cmd", "/c", "rmdir", real], capture_output=True, text=True)
        if had_real and os.path.isdir(orig) and not os.path.exists(real):
            os.rename(orig, real)
        print("RESTORE real_exists=%s orig_left=%s backup=%s fresh=%s" % (os.path.isdir(real), os.path.exists(orig), backup, fresh), flush=True)
    return rc


if __name__ == "__main__":
    sys.exit(main())
