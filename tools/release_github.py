# -*- coding: utf-8 -*-
"""发版上传到 GitHub：python tools\\release_github.py <version> <notes-file>

生成 dist\\gtbox-update.json（version/url/sha256/size/notes/page），
创建/复用 Release 并上传三个资产。
"""
import io
import json
import os
import subprocess
import sys
import hashlib
import urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DIST = os.path.join(ROOT, "dist")
OWNER, REPO = "FunnyGold", "GTBox"


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def main():
    ver = sys.argv[1]
    notes_file = sys.argv[2]
    import re
    if not re.fullmatch(r"\d+(?:\.\d+){1,3}", ver):
        raise SystemExit(f"非法版本号：{ver}（只允许 2-4 段数字点分版本）")
    tag = f"v{ver}"
    setup = os.path.join(DIST, f"GTBox-{ver}-Setup.exe")
    zipf = os.path.join(DIST, f"GTBox-{ver}-win-x64.zip")
    if not os.path.isfile(setup) or not os.path.isfile(zipf):
        raise SystemExit(f"缺少发布产物：{setup} 或 {zipf}")
    notes = io.open(notes_file, encoding="utf-8").read()

    manifest = {
        "version": ver,
        "url": f"https://github.com/{OWNER}/{REPO}/releases/download/{tag}/GTBox-{ver}-Setup.exe",
        "sha256": sha256(setup),
        "size": os.path.getsize(setup),
        "notes": notes,
        "page": f"https://github.com/{OWNER}/{REPO}/releases/tag/{tag}",
        "portableUrl": f"https://github.com/{OWNER}/{REPO}/releases/download/{tag}/GTBox-{ver}-win-x64.zip",
        "portableSha256": sha256(zipf),
        "portableSize": os.path.getsize(zipf),
    }
    with io.open(os.path.join(DIST, "gtbox-update.json"), "w", encoding="utf-8", newline="") as f:
        json.dump(manifest, f, ensure_ascii=False, indent=2)
    print("清单", ver, manifest["sha256"][:16])

    cred = subprocess.run(["git", "credential", "fill"], input="protocol=https\nhost=github.com\n\n",
                          capture_output=True, text=True, encoding="utf-8", errors="replace", cwd=ROOT).stdout
    token = ""
    for line in cred.splitlines():
        if line.startswith("password="):
            token = line[len("password="):]
    if not token:
        raise SystemExit("取不到 GitHub 令牌（git credential fill 失败）")

    def api(method, url, payload=None, raw=None, content_type=None):
        data = raw if raw is not None else (json.dumps(payload, ensure_ascii=False).encode("utf-8") if payload else None)
        req = urllib.request.Request(url, data=data, method=method, headers={
            "Authorization": f"Bearer {token}", "User-Agent": "GTBox-Release",
            "Accept": "application/vnd.github+json",
            "Content-Type": content_type or "application/json; charset=utf-8"})
        with urllib.request.urlopen(req, timeout=3600) as resp:
            body = resp.read().decode("utf-8")
            return json.loads(body) if body.strip() else {}

    repo_url = f"https://api.github.com/repos/{OWNER}/{REPO}"
    try:
        rel = api("GET", f"{repo_url}/releases/tags/{tag}")
        print("Release 已存在")
    except Exception:
        rel = api("POST", f"{repo_url}/releases", {"tag_name": tag, "name": f"GTBox {ver}", "body": notes,
                                                   "draft": False, "prerelease": False, "target_commitish": "main"})
        print("Release 创建:", rel["html_url"])

    def upload(path, name):
        for a in rel.get("assets", []):
            if a["name"] == name:
                api("DELETE", a["url"])
        with open(path, "rb") as f:
            data = f.read()
        res = api("POST", f"https://uploads.github.com/repos/{OWNER}/{REPO}/releases/{rel['id']}/assets?name={name}",
                  raw=data, content_type="application/octet-stream")
        print(f"  上传 {name} {res['size'] / 1048576:.2f} MB")

    upload(setup, f"GTBox-{ver}-Setup.exe")
    upload(zipf, f"GTBox-{ver}-win-x64.zip")
    upload(os.path.join(DIST, "gtbox-update.json"), "gtbox-update.json")
    print("done")


if __name__ == "__main__":
    main()
