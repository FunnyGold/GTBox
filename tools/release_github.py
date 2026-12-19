# -*- coding: utf-8 -*-
"""把 GTBox 安装包、绿色版和更新清单发布到 GitHub Release（全程不使用 force push）。

用法：
    python tools\\release_github.py <version> [notes-file] [commit-sha]
    python tools\\release_github.py <version> [notes-file] --dry-run [--allow-dirty] [--manifest-out PATH]

发布说明只允许来自版本受控的 docs/release-notes-<version>.md；notes-file 可省略，
显式给出时也必须指向该文件。PowerShell 发布脚本通过 --emit-manifest-out 复用本文件的
规范化 notes 与清单序列化，不再自行拼 JSON。

安全约束：
    * 目标版本只允许 2–3 段数字，与客户端 UpdateChecker.ParseVersion 一致；
    * Setup 的 ProductVersion、ZIP 内 GTBox.exe 的 FileVersion/ProductVersion 必须先与目标
      版本一致，之后才计算产物哈希；
    * 默认要求工作区和提交干净，以当前 HEAD（或显式指定的同一 SHA）作为 target_commitish；
    * 绿色版 ZIP 内 GTBox.exe / gtbox-cli.exe 的 ProductVersion 必须带 +<目标 commit>，
      build-info.json 的 version/sourceCommit/sourceTreeClean 必须与目标一致；旧提交构建的产物
      即使版本数字相同也会被拒绝。提交必须先于构建，构建产物不得回写进同一提交，避免哈希自指；
    * 先准备 draft=true 的 Release，上传并回查全部资产成功后才公开；已公开的同 tag 拒绝覆盖；
    * --dry-run 只在本地（默认系统临时目录）写清单、打印计划，不读取令牌、不访问网络。
"""
import argparse
import hashlib
import http.client
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.parse
import urllib.request
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DIST = os.path.join(ROOT, "dist")
MANIFEST_PATH = os.path.join(DIST, "gtbox-update.json")
OWNER, REPO = "FunnyGold", "GTBox"
API_BASE = "https://api.github.com"
UPLOAD_BASE = "https://uploads.github.com"
REPO_API = f"{API_BASE}/repos/{OWNER}/{REPO}"

# 与 UpdateChecker.ParseVersion 对齐：2–3 段十进制整数，不允许 v 前缀、四段、空白或符号。
VERSION_RE = re.compile(r"(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)(?:\.(?:0|[1-9][0-9]*))?")
COMMIT_RE = re.compile(r"[0-9a-f]{40}")
# Windows 版本资源可为 1.85.11 / 1.85.11.0 / 1.85.11+构建标识。
EMBEDDED_VERSION_RE = re.compile(r"([0-9]+(?:\.[0-9]+){1,3})(?:\+[0-9A-Za-z._-]+)?")
SHA256_RE = re.compile(r"[0-9a-f]{64}")
RELEASE_NOTES_PREFIX = "docs/release-notes-"


class ReleaseError(RuntimeError):
    """可预期的发布前置检查/发布流程错误。"""


class GithubApiError(ReleaseError):
    """GitHub API 返回非 2xx；status 仅 HTTP 404 用于“不存在”判断。"""

    def __init__(self, message, status=None):
        super().__init__(message)
        self.status = status


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def parse_args(argv=None):
    parser = argparse.ArgumentParser(
        description="生成 GTBox 更新清单并原子发布到 GitHub Release（默认真实上传，建议先 --dry-run）。",
        allow_abbrev=False,
    )
    parser.add_argument("version", help="目标版本，只允许 2–3 段数字，例如 1.85.11 或 1.85")
    parser.add_argument("notes_file", nargs="?", default=None,
                        help="可选：只能指向 docs/release-notes-<version>.md（唯一发布说明源）；省略即使用该文件")
    parser.add_argument("commit", nargs="?", default=None,
                        help="可选：完整 40 位 commit SHA；必须与当前 HEAD 一致（默认自动读取 HEAD）")
    parser.add_argument("--commit", dest="commit_option", default=None,
                        help="同上，也可用环境变量 GTBOX_RELEASE_COMMIT 指定")
    parser.add_argument("--dry-run", action="store_true",
                        help="只在本地生成清单并打印计划，不读取令牌、不访问网络")
    parser.add_argument("--allow-dirty", action="store_true",
                        help="显式允许脏工作区（仅用于本地测试；正式发布不要使用）")
    parser.add_argument("--manifest-out", default=None,
                        help="仅 --dry-run：清单输出路径（默认在系统临时目录，不覆盖 dist 正式清单）")
    # 以下参数只供 dist/setup_pkg/publish_release.ps1 调用，保证两套入口使用同一份 notes 规范化
    # 与同一套 JSON 序列化（ensure_ascii=False, indent=2, 末尾 LF）。
    parser.add_argument("--emit-manifest-out", default=None, help=argparse.SUPPRESS)
    parser.add_argument("--setup-sha256", default=None, help=argparse.SUPPRESS)
    parser.add_argument("--setup-size", type=int, default=None, help=argparse.SUPPRESS)
    parser.add_argument("--zip-sha256", default=None, help=argparse.SUPPRESS)
    parser.add_argument("--zip-size", type=int, default=None, help=argparse.SUPPRESS)
    parser.add_argument("--source-commit", default=None, help=argparse.SUPPRESS)
    args = parser.parse_args(argv)
    if args.commit and args.commit_option:
        if args.commit.strip().lower() != args.commit_option.strip().lower():
            parser.error("位置参数 commit 与 --commit 不一致")
    if args.manifest_out and not args.dry_run:
        parser.error("--manifest-out 只允许与 --dry-run 一起使用；正式清单固定写入 dist\\gtbox-update.json")
    if args.emit_manifest_out and (args.dry_run or args.manifest_out or args.allow_dirty):
        parser.error("--emit-manifest-out 仅供发布脚本内部调用，不能与 --dry-run/--manifest-out/--allow-dirty 同时使用")
    return args


def run_git(git_args):
    try:
        proc = subprocess.run(
            ["git"] + git_args, cwd=ROOT, capture_output=True, text=True,
            encoding="utf-8", errors="replace",
        )
    except OSError as exc:
        raise ReleaseError(f"无法执行 git：{exc}") from exc
    if proc.returncode != 0:
        detail = (proc.stderr or proc.stdout or "").strip()[:500]
        raise ReleaseError(f"git {' '.join(git_args)} 失败（返回码 {proc.returncode}）：{detail}")
    return proc.stdout


def check_worktree(allow_dirty):
    status = run_git(["status", "--porcelain", "--untracked-files=normal"])
    dirty_lines = [line for line in status.splitlines() if line.strip()]
    if not dirty_lines:
        return
    preview = "\n".join(dirty_lines[:8])
    if not allow_dirty:
        raise ReleaseError(
            "工作区不干净（git status --porcelain 非空），请先提交或清理后再发布；"
            "仅本地测试可显式传 --allow-dirty。\n" + preview
        )
    print("警告：工作区不干净，已显式传 --allow-dirty 继续（仅限测试，不能据此声称产物可追溯）。", file=sys.stderr)


def resolve_commit(args):
    head = run_git(["rev-parse", "--verify", "HEAD^{commit}"]).strip().lower()
    if not COMMIT_RE.fullmatch(head):
        raise ReleaseError(f"无法取得合法 HEAD 提交 SHA：{head!r}")
    explicit = args.commit or args.commit_option or os.environ.get("GTBOX_RELEASE_COMMIT") or ""
    explicit = explicit.strip().lower()
    if not explicit:
        return head
    if not COMMIT_RE.fullmatch(explicit):
        raise ReleaseError("提交 SHA 必须是完整的 40 位十六进制值（不接受短 SHA、分支名或空值）")
    try:
        run_git(["cat-file", "-e", f"{explicit}^{{commit}}"])
    except ReleaseError as exc:
        raise ReleaseError(f"指定的提交不在本地仓库中：{explicit}") from exc
    if explicit != head:
        raise ReleaseError(f"指定提交 {explicit} 与当前 HEAD {head} 不一致；发布产物必须对应当前 HEAD。")
    return explicit


def validate_version(version):
    if not VERSION_RE.fullmatch(version):
        raise ReleaseError(
            f"非法版本号：{version!r}（只允许 2–3 段十进制数字点分版本，且每段不得有前导零；"
            "与客户端 UpdateChecker.ParseVersion 一致，不接受 4 段或 v 前缀）"
        )
    parts = tuple(int(part) for part in version.split("."))
    if any(part > 2147483647 for part in parts):
        raise ReleaseError(f"版本号超出客户端 int 范围：{version}")
    return parts


def require_file(path, label):
    if not os.path.isfile(path):
        raise ReleaseError(f"缺少{label}：{path}")
    try:
        size = os.path.getsize(path)
    except OSError as exc:
        raise ReleaseError(f"无法读取{label}大小：{path}：{exc}") from exc
    if size <= 0:
        raise ReleaseError(f"{label}为空：{path}")
    return size


def canonical_notes_path(version):
    """唯一发布说明源：仓库内 docs/release-notes-<version>.md。"""
    return os.path.join(ROOT, "docs", f"release-notes-{version}.md")


def _same_path(a, b):
    return os.path.normcase(os.path.realpath(os.path.abspath(a))) == os.path.normcase(
        os.path.realpath(os.path.abspath(b)))


def load_notes(notes_file, version):
    """读取唯一 notes 源并规范化为 UTF-8、LF、单个末尾换行；返回 (规范文本, 规范路径)。"""
    canonical = canonical_notes_path(version)
    path = canonical if not notes_file else os.path.abspath(notes_file)
    if notes_file and not _same_path(path, canonical):
        raise ReleaseError(
            f"发布说明只允许来自 {os.path.relpath(canonical, ROOT)}；拒绝使用其他 notes 文件：{path}")
    if not os.path.isfile(path):
        raise ReleaseError(f"发布说明唯一来源文件不存在：{canonical}")
    try:
        with open(path, "r", encoding="utf-8-sig") as f:
            raw = f.read()
    except (OSError, UnicodeError) as exc:
        raise ReleaseError(f"无法按 UTF-8 读取发布说明文件：{path}：{exc}") from exc
    notes = raw.replace("\r\n", "\n").replace("\r", "\n").strip()
    if not notes:
        raise ReleaseError(f"发布说明文件为空：{path}")
    return notes + "\n", path


def read_version_info(path):
    """用 Windows PowerShell 的 FileVersionInfo 读取 PE 版本资源（不依赖 pefile/网络）。"""
    ps_script = (
        "$ErrorActionPreference='Stop';"
        "$v=(Get-Item -LiteralPath $env:GTBOX_RELEASE_VERSION_PATH).VersionInfo;"
        "$j=[pscustomobject]@{fileVersion=$v.FileVersion;productVersion=$v.ProductVersion} | ConvertTo-Json -Compress;"
        "[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($j))"
    )
    env = os.environ.copy()
    env["GTBOX_RELEASE_VERSION_PATH"] = os.path.abspath(path)
    try:
        proc = subprocess.run(
            ["powershell.exe", "-NoProfile", "-NonInteractive", "-Command", ps_script],
            cwd=ROOT, env=env, capture_output=True, text=True, timeout=120,
        )
    except (OSError, subprocess.TimeoutExpired) as exc:
        raise ReleaseError(f"无法调用 PowerShell 读取版本资源（{path}）：{exc}") from exc
    if proc.returncode != 0:
        detail = (proc.stderr or proc.stdout or "").strip()[:500]
        raise ReleaseError(f"读取版本资源失败（{os.path.basename(path)}，返回码 {proc.returncode}）：{detail}")
    try:
        import base64
        raw = base64.b64decode(proc.stdout.strip()).decode("utf-8")
        info = json.loads(raw)
    except Exception as exc:
        raise ReleaseError(f"无法解析 PowerShell 返回的版本资源（{os.path.basename(path)}）：{exc}") from exc
    if not isinstance(info, dict):
        raise ReleaseError(f"PowerShell 返回的版本资源格式非法：{os.path.basename(path)}")
    return {
        "fileVersion": str(info.get("fileVersion") or ""),
        "productVersion": str(info.get("productVersion") or ""),
    }


def read_zip_main_version_info(zip_path):
    """从绿色版 ZIP 只解出 GTBox.exe 到临时目录读版本资源，读完自动清理。"""
    try:
        with tempfile.TemporaryDirectory(prefix="gtbox-release-verify-") as tmp:
            with zipfile.ZipFile(zip_path, "r") as zf:
                infos = [i for i in zf.infolist() if not i.is_dir()]
                candidates = [
                    i for i in infos
                    if os.path.basename(i.filename.replace("\\", "/")).casefold() == "gtbox.exe"
                ]
                if not candidates:
                    raise ReleaseError(f"绿色版 ZIP 内缺少 GTBox.exe：{zip_path}")
                top = [
                    i for i in candidates
                    if i.filename.replace("\\", "/").lstrip("/").casefold() == "gtbox.exe"
                ]
                if len(top) == 1:
                    entry = top[0]
                elif len(candidates) == 1:
                    entry = candidates[0]
                else:
                    raise ReleaseError(f"绿色版 ZIP 内 GTBox.exe 不唯一，无法确定主程序：{zip_path}")
                dest = os.path.join(tmp, "GTBox.exe")
                with zf.open(entry, "r") as src, open(dest, "wb") as dst:
                    shutil.copyfileobj(src, dst, 1 << 20)
            return read_version_info(dest)
    except ReleaseError:
        raise
    except (OSError, zipfile.BadZipFile, zipfile.LargeZipFile, RuntimeError) as exc:
        raise ReleaseError(f"读取绿色版 ZIP/GTBox.exe 失败：{zip_path}：{exc}") from exc


def read_zip_release_info(zip_path):
    """从绿色版 ZIP 读取两个主程序版本资源与根目录 build-info.json；读完清理临时文件。"""
    names = ("GTBox.exe", "gtbox-cli.exe")
    try:
        with tempfile.TemporaryDirectory(prefix="gtbox-release-verify-") as tmp:
            with zipfile.ZipFile(zip_path, "r") as zf:
                infos = [i for i in zf.infolist() if not i.is_dir()]
                entries = {}
                for name in names:
                    candidates = [i for i in infos if os.path.basename(i.filename.replace("\\", "/")).casefold() == name.casefold()]
                    if not candidates:
                        raise ReleaseError(f"绿色版 ZIP 内缺少 {name}：{zip_path}")
                    top = [i for i in candidates if i.filename.replace("\\", "/").lstrip("/").casefold() == name.casefold()]
                    if len(top) == 1:
                        entries[name] = top[0]
                    elif not top and len(candidates) == 1:
                        entries[name] = candidates[0]
                    else:
                        raise ReleaseError(f"绿色版 ZIP 内 {name} 不唯一，无法确定主程序：{zip_path}")
                build_entries = [i for i in infos if i.filename.replace("\\", "/").lstrip("/").casefold() == "build-info.json"]
                if len(build_entries) != 1:
                    raise ReleaseError(f"绿色版 ZIP 根目录必须恰有一个 build-info.json（实际 {len(build_entries)} 个）：{zip_path}")
                versions = {}
                for name in names:
                    dest = os.path.join(tmp, name)
                    with zf.open(entries[name], "r") as src, open(dest, "wb") as dst:
                        shutil.copyfileobj(src, dst, 1 << 20)
                    versions[name] = read_version_info(dest)
                with zf.open(build_entries[0], "r") as src:
                    raw = src.read(1024 * 1024 + 1)
            if len(raw) > 1024 * 1024:
                raise ReleaseError(f"绿色版 ZIP 内 build-info.json 超过 1 MiB 安全上限：{zip_path}")
            try:
                build_info = json.loads(raw.decode("utf-8-sig"))
            except (UnicodeError, json.JSONDecodeError) as exc:
                raise ReleaseError(f"绿色版 ZIP 内 build-info.json 不是合法 UTF-8 JSON：{zip_path}：{exc}") from exc
            if not isinstance(build_info, dict):
                raise ReleaseError(f"绿色版 ZIP 内 build-info.json 必须是 JSON 对象：{zip_path}")
            return {"exe": versions, "buildInfo": build_info}
    except ReleaseError:
        raise
    except (OSError, zipfile.BadZipFile, zipfile.LargeZipFile, RuntimeError) as exc:
        raise ReleaseError(f"读取绿色版 ZIP 版本/构建信息失败：{zip_path}：{exc}") from exc


def embedded_version_matches(raw, target_parts):
    match = EMBEDDED_VERSION_RE.fullmatch((raw or "").strip())
    if not match:
        return False
    parts = tuple(int(part) for part in match.group(1).split("."))
    a = parts + (0,) * (4 - len(parts))
    b = target_parts + (0,) * (4 - len(target_parts))
    return a == b


def assert_embedded_version(raw, label, target_parts, version, required):
    text = (raw or "").strip()
    if not text:
        if required:
            raise ReleaseError(f"{label} 为空，无法校验内嵌版本（目标 {version}）")
        return False
    if not EMBEDDED_VERSION_RE.fullmatch(text):
        raise ReleaseError(f"无法解析 {label}：{text!r}（目标 {version}）")
    if not embedded_version_matches(text, target_parts):
        raise ReleaseError(f"{label} 与目标版本不一致：实际 {text!r}，目标 {version}")
    return True


def validate_embedded_versions(setup_info, zip_info, target_parts, version):
    setup_product = (setup_info.get("productVersion") or "").strip()
    setup_file = (setup_info.get("fileVersion") or "").strip()
    zip_file = (zip_info.get("fileVersion") or "").strip()
    zip_product = (zip_info.get("productVersion") or "").strip()
    assert_embedded_version(setup_product, "Setup.ProductVersion", target_parts, version, required=True)
    assert_embedded_version(setup_file, "Setup.FileVersion", target_parts, version, required=False)
    assert_embedded_version(zip_file, "zip 内 GTBox.exe FileVersion", target_parts, version, required=True)
    assert_embedded_version(zip_product, "zip 内 GTBox.exe ProductVersion", target_parts, version, required=True)
    return setup_product, setup_file, zip_file, zip_product


def embedded_commit(raw, label):
    """取版本资源 ProductVersion 的 +<commit>，不接受缺失、短 SHA、非十六进制或附加后缀。"""
    text = (raw or "").strip()
    base, sep, suffix = text.partition("+")
    if not sep or not base:
        raise ReleaseError(
            f"{label} 缺少构建提交元数据（实际 {text!r}）；期望 {base or '<version>'}+<40位 commit>，"
            "请先提交再从干净提交运行 publish.ps1 重新构建")
    suffix = suffix.lower()
    if not COMMIT_RE.fullmatch(suffix):
        raise ReleaseError(f"{label} 的构建提交元数据非法：{text!r}（+ 后必须是完整 40 位 commit SHA）")
    return suffix


def assert_embedded_commit(raw, label, commit):
    actual = embedded_commit(raw, label)
    expected = commit.lower()
    if actual != expected:
        raise ReleaseError(
            f"{label} 对应构建提交 {actual}，与发布目标提交 {expected} 不一致；"
            "该产物不是从当前 HEAD 构建的，请先提交再从干净 HEAD 重新构建，禁止用旧二进制发布")
    return actual


def validate_build_info(info, version, commit):
    """校验构建清单：版本、提交一致，且构建时工作树干净（脏构建永不可发布）。"""
    if not isinstance(info, dict):
        raise ReleaseError("build-info.json 必须是 JSON 对象")
    if info.get("schemaVersion") != 1:
        raise ReleaseError(f"build-info.json schemaVersion 必须为 1，实际 {info.get('schemaVersion')!r}")
    if info.get("product") != "GTBox":
        raise ReleaseError(f"build-info.json product 必须为 GTBox，实际 {info.get('product')!r}")
    if info.get("version") != version:
        raise ReleaseError(f"build-info.json version={info.get('version')!r}，与目标版本 {version} 不一致")
    actual = str(info.get("sourceCommit") or "").lower()
    if actual != commit.lower():
        raise ReleaseError(
            f"build-info.json sourceCommit={actual or '(空)'}，与发布目标提交 {commit} 不一致；请重新构建")
    if info.get("sourceTreeClean") is not True:
        raise ReleaseError(
            "build-info.json sourceTreeClean 不是 true：该产物来自未提交/脏工作树构建，不能发布；"
            "请先提交，再从干净提交运行 publish.ps1 重新构建")
    built = info.get("builtAtUtc")
    if not isinstance(built, str) or not built.strip():
        raise ReleaseError("build-info.json 缺少 builtAtUtc")
    return actual


def validate_sha256_text(value, label):
    text = str(value or "")
    if not SHA256_RE.fullmatch(text):
        raise ReleaseError(f"{label} 必须是 64 位小写十六进制 SHA-256，实际 {value!r}")
    return text


def validate_positive_size(value, label, limit=None):
    if not isinstance(value, int) or isinstance(value, bool) or value <= 0:
        raise ReleaseError(f"{label} 必须是正整数，实际 {value!r}")
    if limit is not None and value > limit:
        raise ReleaseError(f"{label} 超过安全上限 {limit}：{value}")
    return value


def build_manifest(version, notes, setup_sha, setup_size, zip_sha, zip_size, commit):
    tag = f"v{version}"
    if not COMMIT_RE.fullmatch(commit or ""):
        raise ReleaseError(f"清单 sourceCommit 必须是 40 位小写 commit SHA：{commit!r}")
    setup_sha = validate_sha256_text(setup_sha, "Setup SHA-256")
    zip_sha = validate_sha256_text(zip_sha, "ZIP SHA-256")
    setup_size = validate_positive_size(setup_size, "Setup 大小")
    zip_size = validate_positive_size(zip_size, "ZIP 大小")
    if not isinstance(notes, str) or not notes.strip():
        raise ReleaseError("清单 notes 不能为空")
    manifest = {
        "version": version,
        "url": f"https://github.com/{OWNER}/{REPO}/releases/download/{tag}/GTBox-{version}-Setup.exe",
        "sha256": setup_sha,
        "size": setup_size,
        "notes": notes,
        "page": f"https://github.com/{OWNER}/{REPO}/releases/tag/{tag}",
        "portableUrl": f"https://github.com/{OWNER}/{REPO}/releases/download/{tag}/GTBox-{version}-win-x64.zip",
        "portableSha256": zip_sha,
        "portableSize": zip_size,
        "sourceCommit": commit,
    }
    encoded = (json.dumps(manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    if json.loads(encoded.decode("utf-8")) != manifest:
        raise ReleaseError("更新清单 JSON 序列化回读不一致")
    return manifest, encoded


def write_bytes_atomic(path, data):
    full = os.path.abspath(path)
    parent = os.path.dirname(full)
    tmp_path = None
    try:
        os.makedirs(parent, exist_ok=True)
        fd, tmp_path = tempfile.mkstemp(prefix=".gtbox-manifest-", suffix=".tmp", dir=parent)
        with os.fdopen(fd, "wb") as f:
            f.write(data)
            f.flush()
            os.fsync(f.fileno())
        os.replace(tmp_path, full)
        tmp_path = None
        return full
    except OSError as exc:
        raise ReleaseError(f"写入清单失败：{full}：{exc}") from exc
    finally:
        if tmp_path:
            try:
                os.unlink(tmp_path)
            except OSError:
                pass


def get_token():
    env = os.environ.copy()
    env["GIT_TERMINAL_PROMPT"] = "0"
    try:
        proc = subprocess.run(
            ["git", "credential", "fill"], cwd=ROOT, env=env,
            input="protocol=https\nhost=github.com\n\n",
            capture_output=True, text=True, encoding="utf-8", errors="replace",
        )
    except OSError as exc:
        raise ReleaseError(f"无法执行 git credential fill：{exc}") from exc
    if proc.returncode != 0:
        raise ReleaseError(f"取不到 GitHub 令牌（git credential fill 返回码 {proc.returncode}）")
    token = ""
    for line in proc.stdout.splitlines():
        if line.startswith("password="):
            token = line[len("password="):]
            break
    if not token.strip():
        raise ReleaseError("取不到 GitHub 令牌（git credential fill 未返回非空 password）")
    return token


def api(method, url, token, payload=None, raw=None, content_type=None, timeout=180):
    if raw is not None:
        data = raw
    elif payload is not None:
        data = json.dumps(payload, ensure_ascii=False).encode("utf-8")
    else:
        data = None
    headers = {
        "Authorization": f"Bearer {token}",
        "User-Agent": "GTBox-Release",
        "Accept": "application/vnd.github+json",
        "X-GitHub-Api-Version": "2022-11-28",
        "Content-Type": content_type or "application/json; charset=utf-8",
    }
    req = urllib.request.Request(url, data=data, method=method, headers=headers)
    body = None
    for attempt in range(4):
        try:
            with urllib.request.urlopen(req, timeout=timeout) as resp:
                body = resp.read()
            break
        except urllib.error.HTTPError as exc:
            try:
                err_body = exc.read(8192).decode("utf-8", "replace").strip()
            except Exception:
                err_body = ""
            if len(err_body) > 2000:
                err_body = err_body[:2000] + "…"
            raise GithubApiError(
                f"GitHub API {method} {url} 失败：HTTP {exc.code}；响应：{err_body or exc.reason}",
                status=exc.code,
            ) from exc
        except (urllib.error.URLError, TimeoutError, OSError, http.client.IncompleteRead, http.client.RemoteDisconnected) as exc:
            # GET 是幂等读取：大响应被中间网络截断时重试；写请求不盲目重放。
            if method == "GET" and attempt < 3:
                print(f"GitHub API GET 响应读取失败（{type(exc).__name__}），第 {attempt + 1} 次重试：{exc}", file=sys.stderr)
                time.sleep(1.5 * (attempt + 1))
                continue
            raise ReleaseError(f"GitHub API {method} {url} 网络错误：{exc}") from exc
    if body is None:
        raise ReleaseError(f"GitHub API {method} {url} 未取得响应")
    if not body.strip():
        return {}
    try:
        return json.loads(body.decode("utf-8-sig"))
    except (UnicodeError, json.JSONDecodeError) as exc:
        raise ReleaseError(f"GitHub API {method} {url} 返回非 JSON 响应：{exc}") from exc


def find_existing_release(tag, token):
    try:
        rel = api("GET", f"{REPO_API}/releases/tags/{tag}", token)
        return rel
    except GithubApiError as exc:
        if exc.status != 404:
            raise
    # /releases/tags/{tag} 可能不返回草稿；404 后再分页列全部 Release 找同 tag 的 draft。
    drafts = []
    page = 1
    while True:
        releases = api("GET", f"{REPO_API}/releases?per_page=30&page={page}", token)
        if not isinstance(releases, list):
            raise ReleaseError("GitHub API 返回的 Release 列表不是 JSON 数组")
        for candidate in releases:
            if not isinstance(candidate, dict) or candidate.get("tag_name") != tag:
                continue
            if candidate.get("draft") is True:
                drafts.append(candidate)
            else:
                kind = "预发布（prerelease=true）" if candidate.get("prerelease") else "正式版本"
                raise ReleaseError(
                    f"v{tag[1:]} 已存在且已公开（{kind}，draft=false），拒绝覆盖或复用；请升级版本号，"
                    "或先在 GitHub 手动处理该 Release。"
                )
        if len(releases) < 30:
            break
        page += 1
        if page > 100:
            raise ReleaseError("Release 列表分页超过安全上限（100 页），已中止")
    if len(drafts) > 1:
        raise ReleaseError(f"发现 {len(drafts)} 个 tag={tag} 的 draft Release，无法安全确定复用哪一个；请先手动处理")
    return drafts[0] if drafts else None


def ensure_draft_fields(rel, tag, commit):
    if not isinstance(rel, dict) or not isinstance(rel.get("id"), int):
        raise ReleaseError("GitHub API 返回的 Release 缺少合法 id")
    if rel.get("tag_name") != tag:
        raise ReleaseError(f"Release tag 不一致：期望 {tag}，实际 {rel.get('tag_name')!r}")
    if rel.get("draft") is not True:
        raise ReleaseError(f"Release #{rel['id']} 不是 draft=true，已中止，未上传任何资产")
    if str(rel.get("target_commitish") or "").lower() != commit:
        raise ReleaseError(
            f"Release #{rel['id']} 的 target_commitish 为 {rel.get('target_commitish')!r}，"
            f"与目标提交 {commit} 不一致，已中止"
        )
    return rel


def prepare_draft_release(version, notes, commit, token):
    tag = f"v{version}"
    rel = find_existing_release(tag, token)
    if rel is None:
        rel = api("POST", f"{REPO_API}/releases", token, payload={
            "tag_name": tag,
            "target_commitish": commit,
            "name": f"GTBox {version}",
            "body": notes,
            "draft": True,
            "prerelease": False,
        })
        ensure_draft_fields(rel, tag, commit)
        print(f"已创建 draft Release：{rel.get('html_url')}（target_commitish={commit}）")
        return rel
    if not isinstance(rel, dict) or rel.get("draft") is not True:
        kind = "预发布（prerelease=true）" if isinstance(rel, dict) and rel.get("prerelease") else "正式版本"
        raise ReleaseError(
            f"v{version} 已存在且已公开（{kind}，draft=false），拒绝覆盖或复用；请升级版本号，"
            "或先在 GitHub 手动处理该 Release。"
        )
    rel_id = rel.get("id")
    if not isinstance(rel_id, int):
        raise ReleaseError("已存在的 draft Release 缺少合法 id")
    # 复用 draft 时同步目标提交、标题和正文；显式保留 draft=true，绝不在此步公开。
    rel = api("PATCH", f"{REPO_API}/releases/{rel_id}", token, payload={
        "target_commitish": commit,
        "name": f"GTBox {version}",
        "body": notes,
        "draft": True,
        "prerelease": False,
    })
    ensure_draft_fields(rel, tag, commit)
    print(f"已复用并更新 draft Release：{rel.get('html_url')}（target_commitish={commit}）")
    return rel


def upload_asset(rel, asset, token):
    name = asset["name"]
    for existing in rel.get("assets") or []:
        if isinstance(existing, dict) and existing.get("name") == name:
            url = existing.get("url")
            if not url:
                raise ReleaseError(f"draft 中的同名旧资产缺少 API url：{name}")
            api("DELETE", url, token)
            print(f"  已删除 draft 中同名旧资产：{name}")
    try:
        with open(asset["path"], "rb") as f:
            data = f.read()
    except OSError as exc:
        raise ReleaseError(f"读取待上传资产失败：{asset['path']}：{exc}") from exc
    actual_sha = hashlib.sha256(data).hexdigest()
    if len(data) != asset["size"] or actual_sha != asset["sha256"]:
        raise ReleaseError(f"上传前校验失败：{name} 的大小/SHA-256 已变化，与已生成清单不一致")
    upload_url = (
        f"{UPLOAD_BASE}/repos/{OWNER}/{REPO}/releases/{rel['id']}/assets"
        f"?name={urllib.parse.quote(name, safe='')}"
    )
    res = api("POST", upload_url, token, raw=data, content_type="application/octet-stream", timeout=3600)
    if not isinstance(res, dict):
        raise ReleaseError(f"上传 {name} 后 GitHub 返回的资产不是 JSON 对象")
    if res.get("name") != name:
        raise ReleaseError(f"上传响应资产名不一致：期望 {name}，实际 {res.get('name')!r}")
    if res.get("size") != asset["size"]:
        raise ReleaseError(f"上传响应 size 不一致：{name} 期望 {asset['size']}，实际 {res.get('size')!r}")
    digest = res.get("digest")
    if digest and str(digest).lower() != f"sha256:{asset['sha256']}":
        raise ReleaseError(f"上传响应 digest 与本地 SHA-256 不一致：{name}：{digest}")
    extra = "，digest 一致" if digest else "，响应未提供 digest"
    print(f"  已上传 {name}：{asset['size']} 字节（{asset['size'] / 1048576:.2f} MB）{extra}")


def verify_remote_assets(release_id, expected, token):
    fresh = api("GET", f"{REPO_API}/releases/{release_id}", token)
    if not isinstance(fresh, dict):
        raise ReleaseError("上传后回查 Release 返回的不是 JSON 对象")
    if fresh.get("draft") is not True:
        raise ReleaseError(f"上传后回查发现 Release #{release_id} 不是 draft=true，无法继续原子公开")
    assets = fresh.get("assets")
    if not isinstance(assets, list):
        raise ReleaseError(f"上传后回查 Release #{release_id} 返回的 assets 不是数组")
    digest_ok = 0
    missing_digest = []
    for exp in expected:
        matches = [a for a in assets if isinstance(a, dict) and a.get("name") == exp["name"]]
        if len(matches) != 1:
            raise ReleaseError(f"资产回查失败：{exp['name']} 匹配到 {len(matches)} 个（期望 1 个）")
        remote = matches[0]
        if remote.get("size") != exp["size"]:
            raise ReleaseError(
                f"资产回查 size 不一致：{exp['name']} 期望 {exp['size']}，实际 {remote.get('size')!r}"
            )
        digest = remote.get("digest")
        if digest:
            if str(digest).lower() != f"sha256:{exp['sha256']}":
                raise ReleaseError(f"资产回查 digest 与本地 SHA-256 不一致：{exp['name']}：{digest}")
            digest_ok += 1
        else:
            missing_digest.append(exp["name"])
    expected_names = {e["name"] for e in expected}
    extras = [str(a.get("name")) for a in assets if isinstance(a, dict) and a.get("name") not in expected_names]
    print(
        f"资产回查通过：{len(expected)}/{len(expected)} 名称与 size 一致；"
        f"{digest_ok} 个远端 SHA-256 digest 一致"
        + (f"；{len(missing_digest)} 个未返回 digest（仅核对名称/size）：{', '.join(missing_digest)}"
           if missing_digest else "")
    )
    if extras:
        print(f"提示：draft 中还有非本次预期的旧资产（未删除）：{', '.join(extras)}")
    return fresh


def print_manifest_summary(manifest_path, manifest_sha, manifest_size, setup_sha, setup_size,
                           zip_sha, zip_size, commit):
    print(f"清单路径：{manifest_path}")
    print(f"清单 SHA-256：{manifest_sha}（{manifest_size} 字节）")
    print(f"Setup：{setup_size} 字节，SHA-256 {setup_sha}")
    print(f"zip：{zip_size} 字节，SHA-256 {zip_sha}")
    print(f"target_commitish：{commit}（脚本不会执行 git push）")
    print(f"产物来源提交：{commit}（需与 zip 内两个 EXE 的 ProductVersion +<commit>、build-info.json 一致）")


def emit_manifest_command(args):
    """发布脚本内部入口：只做 notes 规范化 + 清单生成，任何字节都不触碰 GitHub/网络。"""
    version = args.version
    validate_version(version)
    commit = (args.source_commit or "").strip().lower()
    if not COMMIT_RE.fullmatch(commit):
        raise ReleaseError("--source-commit 必须是 40 位小写 commit SHA")
    notes, _ = load_notes(args.notes_file, version)
    setup_sha = validate_sha256_text(args.setup_sha256, "--setup-sha256")
    zip_sha = validate_sha256_text(args.zip_sha256, "--zip-sha256")
    setup_size = validate_positive_size(args.setup_size, "--setup-size")
    zip_size = validate_positive_size(args.zip_size, "--zip-size")
    manifest, data = build_manifest(version, notes, setup_sha, setup_size, zip_sha, zip_size, commit)
    written = write_bytes_atomic(args.emit_manifest_out, data)
    if os.path.getsize(written) != len(data) or sha256(written) != hashlib.sha256(data).hexdigest():
        raise ReleaseError("生成清单后回读校验失败")
    print(f"Python 单一序列化器已生成清单：{written}（{len(data)} 字节，sourceCommit={manifest['sourceCommit']}）")
    return 0


def run(args):
    version = args.version
    target_parts = validate_version(version)
    tag = f"v{version}"
    setup = os.path.join(DIST, f"GTBox-{version}-Setup.exe")
    zip_path = os.path.join(DIST, f"GTBox-{version}-win-x64.zip")

    check_worktree(args.allow_dirty)
    commit = resolve_commit(args)

    setup_size = require_file(setup, "安装包")
    zip_size = require_file(zip_path, "绿色版 ZIP")
    notes, _notes_path = load_notes(args.notes_file, version)

    # 顺序很重要：先校验内嵌版本与来源提交，再计算任何发布哈希并生成清单。
    setup_info = read_version_info(setup)
    zip_release = read_zip_release_info(zip_path)
    zip_info = zip_release["exe"]["GTBox.exe"]
    cli_info = zip_release["exe"]["gtbox-cli.exe"]
    setup_pv, setup_fv, zip_fv, zip_pv = validate_embedded_versions(setup_info, zip_info, target_parts, version)
    assert_embedded_version(cli_info.get("fileVersion") or "", "zip 内 gtbox-cli.exe FileVersion", target_parts, version, required=True)
    assert_embedded_version(cli_info.get("productVersion") or "", "zip 内 gtbox-cli.exe ProductVersion", target_parts, version, required=True)
    assert_embedded_commit(zip_pv, "zip 内 GTBox.exe ProductVersion", commit)
    assert_embedded_commit(cli_info.get("productVersion") or "", "zip 内 gtbox-cli.exe ProductVersion", commit)
    validate_build_info(zip_release["buildInfo"], version, commit)
    print(f"内嵌版本校验通过：Setup ProductVersion={setup_pv}"
          + (f"，FileVersion={setup_fv}" if setup_fv else "（未写入 FileVersion，按安装器格式跳过）"))
    print(f"内嵌版本校验通过：zip/GTBox.exe FileVersion={zip_fv}，ProductVersion={zip_pv}")
    print(f"内嵌版本校验通过：zip/gtbox-cli.exe ProductVersion={cli_info.get('productVersion')}")
    print(f"来源可追溯性校验通过：zip 内 GTBox.exe / gtbox-cli.exe ProductVersion 与 build-info.json 均指向 {commit}")

    setup_sha = sha256(setup)
    zip_sha = sha256(zip_path)
    if os.path.getsize(setup) != setup_size or os.path.getsize(zip_path) != zip_size:
        raise ReleaseError("计算哈希期间发布产物大小发生变化，已中止")
    manifest, manifest_bytes = build_manifest(version, notes, setup_sha, setup_size, zip_sha, zip_size, commit)
    manifest_sha = hashlib.sha256(manifest_bytes).hexdigest()
    manifest_size = len(manifest_bytes)

    expected_assets = [
        {"name": f"GTBox-{version}-Setup.exe", "path": setup,
         "sha256": setup_sha, "size": setup_size, "label": "安装包"},
        {"name": f"GTBox-{version}-win-x64.zip", "path": zip_path,
         "sha256": zip_sha, "size": zip_size, "label": "绿色版"},
        {"name": "gtbox-update.json", "path": MANIFEST_PATH,
         "sha256": manifest_sha, "size": manifest_size, "label": "更新清单"},
    ]

    if args.dry_run:
        if args.manifest_out:
            manifest_path = os.path.abspath(args.manifest_out)
            if os.path.normcase(os.path.realpath(manifest_path)) == os.path.normcase(os.path.realpath(MANIFEST_PATH)):
                raise ReleaseError("dry-run 不得覆盖 dist\\gtbox-update.json；请改用其他 --manifest-out 路径或留空")
        else:
            tmp_dir = tempfile.mkdtemp(prefix="gtbox-release-dryrun-")
            manifest_path = os.path.join(tmp_dir, "gtbox-update.json")
        written = write_bytes_atomic(manifest_path, manifest_bytes)
        if os.path.getsize(written) != manifest_size or sha256(written) != manifest_sha:
            raise ReleaseError("dry-run 清单写入后回读校验失败")
        print_manifest_summary(written, manifest_sha, manifest_size, setup_sha, setup_size,
                               zip_sha, zip_size, commit)
        print(f"发布计划：确保 Release {tag} 为 draft=true → 上传 3 个资产 → 回查名称/size/digest（若提供）"
              "→ 全部成功后 PATCH draft=false、prerelease=false。")
        print("dry-run：未读取 GitHub 令牌、未访问网络、未上传或公开 Release。")
        return 0

    token = get_token()
    rel = prepare_draft_release(version, notes, commit, token)
    rel_id = rel["id"]
    manifest_path = MANIFEST_PATH
    try:
        write_bytes_atomic(manifest_path, manifest_bytes)
        if os.path.getsize(manifest_path) != manifest_size or sha256(manifest_path) != manifest_sha:
            raise ReleaseError("写入后的 dist\\gtbox-update.json 与内存清单不一致")
        for asset in expected_assets:
            upload_asset(rel, asset, token)
        verify_remote_assets(rel_id, expected_assets, token)
    except Exception as exc:
        print(f"发布中止：{exc}\nRelease #{rel_id} 仍为 draft=true，未发送公开请求；请检查该草稿。", file=sys.stderr)
        return 1

    try:
        published = api("PATCH", f"{REPO_API}/releases/{rel_id}", token, payload={
            "draft": False, "prerelease": False, "target_commitish": commit,
        })
    except Exception as exc:
        print(
            f"公开失败：{exc}\n公开 PATCH 的响应不确定；请立即在 GitHub 检查 Release #{rel_id} 的当前状态。",
            file=sys.stderr,
        )
        return 1
    if not isinstance(published, dict) or published.get("draft") is not False or published.get("prerelease") is not False:
        print(
            f"发布后状态异常：Release #{rel_id} 响应未表明 draft=false 且 prerelease=false；"
            "请立即在 GitHub 核查。", file=sys.stderr,
        )
        return 1

    print("Release 已公开：" + str(published.get("html_url") or f"https://github.com/{OWNER}/{REPO}/releases/tag/{tag}"))
    print_manifest_summary(manifest_path, manifest_sha, manifest_size, setup_sha, setup_size,
                           zip_sha, zip_size, commit)
    print(f"版本：{manifest['version']}；page：{manifest['page']}")
    print("未执行 git push。")
    return 0


def main(argv=None):
    # 输出在 Windows 重定向/CI 中统一用 UTF-8，避免中文错误信息因本地代码页乱码。
    for stream in (sys.stdout, sys.stderr):
        if hasattr(stream, "reconfigure"):
            try:
                stream.reconfigure(encoding="utf-8", errors="replace")
            except (OSError, ValueError):
                pass
    args = parse_args(argv)
    try:
        if args.emit_manifest_out:
            return emit_manifest_command(args)
        return run(args)
    except ReleaseError as exc:
        print(f"错误：{exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
