#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
用 GitHub API 推送仓库内容（本机 github.com 被 DNS 污染，`git push` 会 Recv failure: Connection was reset）。

原理：api.github.com 正常 → 用 Git Data API 建 blob/tree/commit，再更新 refs/heads/main。
内容来源 = 本地当前 HEAD 的 git ls-files（即"已提交但没推上去"的树）。

用法：
    python tools/push_api.py                    # 推当前工作区里已提交的文件
    python tools/push_api.py --dry-run          # 只打印会推什么
    python tools/push_api.py --message-file m.txt

依赖：git 凭据里的 GitHub 令牌（`git credential fill`，scope 需 repo）。
注意：这会把远端 main **整体替换**成"本地文件树 + 一个 commit"，
     所以远端独有的文件会被删掉——推之前确认没有别人往这个仓库加东西。
"""
import argparse
import base64
import json
import os
import subprocess
import sys
import time
import urllib.error
import urllib.request

OWNER, REPO = "FunnyGold", "GTBox"
BRANCH = "main"


def repo_root() -> str:
    out = subprocess.run(["git", "rev-parse", "--show-toplevel"],
                         capture_output=True, text=True, encoding="utf-8", errors="replace")
    if out.returncode != 0:
        sys.exit("不在 git 仓库里")
    return out.stdout.strip()


def get_token() -> str:
    out = subprocess.run(["git", "credential", "fill"],
                         input="protocol=https\nhost=github.com\n\n",
                         capture_output=True, text=True, encoding="utf-8", errors="replace")
    for line in out.stdout.splitlines():
        if line.startswith("password="):
            return line[len("password="):]
    sys.exit("拿不到 GitHub 令牌（git credential fill 没返回 password）")


class Api:
    def __init__(self, token: str):
        self.token = token
        self.base = f"https://api.github.com/repos/{OWNER}/{REPO}"

    def call(self, method: str, path: str, payload=None, retries: int = 4):
        url = path if path.startswith("http") else self.base + path
        data = None if payload is None else json.dumps(payload).encode("utf-8")
        for attempt in range(retries):
            req = urllib.request.Request(url, data=data, method=method, headers={
                "Authorization": f"Bearer {self.token}",
                "User-Agent": "gtbox-push-api",
                "Accept": "application/vnd.github+json",
                "Content-Type": "application/json; charset=utf-8",
            })
            try:
                with urllib.request.urlopen(req, timeout=120) as r:
                    return json.load(r)
            except urllib.error.HTTPError as e:
                body = e.read().decode("utf-8", "replace")[:300]
                if e.code in (403, 429, 500, 502, 503) and attempt + 1 < retries:
                    time.sleep(2 * (attempt + 1))
                    continue
                raise SystemExit(f"{method} {url} → {e.code}: {body}")
            except urllib.error.URLError as e:
                if attempt + 1 < retries:
                    time.sleep(2 * (attempt + 1))
                    continue
                raise SystemExit(f"{method} {url} → {e}")


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--dry-run", action="store_true")
    ap.add_argument("--message-file", default="")
    ap.add_argument("--chunk", type=int, default=80, help="每棵树最多多少条（防单请求过大）")
    args = ap.parse_args()

    root = repo_root()
    api = Api(get_token())

    try:
        ref = api.call("GET", f"/git/ref/heads/{BRANCH}")
        head_sha = ref["object"]["sha"]
    except SystemExit:
        head_sha = None

    out = subprocess.run(["git", "ls-files", "-z"], capture_output=True, cwd=root).stdout
    files = [p.decode("utf-8") for p in out.split(b"\x00") if p]
    print(f"本地待推文件 {len(files)} 个；远端 head {(head_sha or '(空)')[:8]}")

    if args.message_file and os.path.exists(args.message_file):
        message = open(args.message_file, encoding="utf-8").read().strip()
    else:
        message = subprocess.run(["git", "log", "-1", "--pretty=%B"],
                                 capture_output=True, text=True,
                                 encoding="utf-8", errors="replace", cwd=root).stdout.strip()

    if args.dry_run:
        size = sum(os.path.getsize(os.path.join(root, f.replace("/", os.sep))) for f in files)
        print(f"  合计 {size / 1024:.1f} KB，提交信息首行：{message.splitlines()[0] if message else '(空)'}")
        return 0

    entries, binary = [], 0
    for i, rel in enumerate(files):
        blob = open(os.path.join(root, rel.replace("/", os.sep)), "rb").read()
        is_binary = b"\x00" in blob[:8192]
        if not is_binary:
            try:
                text = blob.decode("utf-8")
            except UnicodeDecodeError:
                is_binary = True
        if is_binary:
            r = api.call("POST", "/git/blobs",
                         {"content": base64.b64encode(blob).decode("ascii"), "encoding": "base64"})
            entries.append({"path": rel, "mode": "100644", "type": "blob", "sha": r["sha"]})
            binary += 1
        else:
            entries.append({"path": rel, "mode": "100644", "type": "blob", "content": text})
        if (i + 1) % 50 == 0:
            print(f"  … {i + 1}/{len(files)}")
    print(f"二进制 {binary} 个走 blob，其余内联进 tree")

    tree_sha = None
    for start in range(0, len(entries), args.chunk):
        chunk = entries[start:start + args.chunk]
        payload = {"tree": chunk}
        if tree_sha:
            payload["base_tree"] = tree_sha
        tree_sha = api.call("POST", "/git/trees", payload)["sha"]
        print(f"  tree {start}..{start + len(chunk) - 1} → {tree_sha[:8]}")

    full_msg = message + ("\n\n(通过 GitHub API 推送：本机 github.com 被 DNS 污染，git push 会 RST)"
                          if "GitHub API" not in message else "")
    commit = api.call("POST", "/git/commits",
                      {"message": full_msg, "tree": tree_sha,
                       "parents": [head_sha] if head_sha else []})
    print(f"commit {commit['sha'][:8]}")

    if head_sha:
        api.call("PATCH", f"/git/refs/heads/{BRANCH}", {"sha": commit["sha"], "force": False})
    else:
        api.call("POST", "/git/refs", {"ref": f"refs/heads/{BRANCH}", "sha": commit["sha"]})
    print(f"已推送到 {OWNER}/{REPO}#{BRANCH}：{commit['sha'][:8]}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
