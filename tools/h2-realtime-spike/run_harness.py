"""H2 实时补译 PoC 的本地验证工具。

设计边界（重要）：
- 只用 Python 标准库；不访问外网；只监听 127.0.0.1 随机端口。
- 真实 MV 样本只从“仓库外隔离副本”只读加载 `rpg_windows.js`（由 --mv-js 指定），不写回样本。
- mock_translation_server 仅模拟“GTBox 本机翻译服务 + 上游 Provider”的契约：
  鉴权(401/403)、CORS 预检、预算(429 budget_exhausted)、服务端缓存命中不计费、
  延迟/超时/失败注入。它不调用真实 API，也不产生真实费用/翻译。

工具三个子部件都在本文件：
1. StaticServer     —— 模拟游戏页面的 origin（例如 http://127.0.0.1:A/）
2. MockTranslation  —— 模拟本机翻译服务 origin（例如 http://127.0.0.1:B/h2/translate）
3. run_browser()    —— 启动 Edge(headless=new)+CDP(websocket-client) 驱动页面测试并取回 JSON 结果

用法：
  py -X utf8 run_harness.py --engine real-mv --out evidence/run-real-mv.json
  py -X utf8 run_harness.py --engine stub    --out evidence/run-stub.json
  py -X utf8 run_harness.py --security-probe --out evidence/security-probe.json
"""

from __future__ import annotations

import argparse
import json
import os
import socket
import subprocess
import sys
import tempfile
import threading
import time
import urllib.parse
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

HERE = Path(__file__).resolve().parent
SPIKE_DIR = HERE
REPO_ROOT = SPIKE_DIR.parent.parent
DEFAULT_MV_JS = Path(r"E:\Downloads\DeepSeek\gtbox-audit-20261220\h2-realtime-spike\mv-sample\www\js\rpg_windows.js")
EDGE_CANDIDATES = [
    r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
    r"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
]
H2_TOKEN = "h2-spike-session-token-0123456789abcdef"
MOCK_TRANSLATIONS = {
    "The old gate is locked from the inside.": "这扇旧门从里面锁上了。",
    "The old gate is locked from the inside. Please find another way.": "这扇旧门从里面锁上了。请另寻他路。",
    "A soft breeze passes through the quiet village.": "微风拂过宁静的村庄。",
    "Where did everyone go?": "大家都去哪儿了？",
    "The lantern flickers twice, then dies.": "提灯闪了两下，然后熄灭了。",
    "Retry me once after a timeout.": "超时后请再试我一次。",
    "Server budget should cut this line.": "服务端预算应当拦住这一行。",
    "This line must never be requested because budget is spent.": "预算已用尽，这一行绝不应被请求。",
}


def _free_port() -> int:
    s = socket.socket()
    s.bind(("127.0.0.1", 0))
    p = s.getsockname()[1]
    s.close()
    return p


def _is_loopback_origin(origin: str | None) -> bool:
    if not origin:
        return False
    try:
        u = urllib.parse.urlparse(origin)
        return u.scheme in ("http", "https") and u.hostname in ("127.0.0.1", "localhost", "::1")
    except Exception:
        return False


# --------------------------------------------------------------------------
# 1) 静态服务：模拟 LocalHttpServer 的游戏 origin，同时暴露 harness 文件
# --------------------------------------------------------------------------
class StaticState:
    def __init__(self, mv_js: Path | None, bridge_js: Path | None = None):
        self.mv_js = mv_js
        self.h2_js = (bridge_js or (SPIKE_DIR / "h2_bridge.js")).read_bytes()
        self.runtime_injection_js = build_runtime_injection_script(
            {"Welcome to the village.": "欢迎来到村庄。"},
            engine_patch=True,
        ).encode("utf-8")


def build_runtime_injection_script(raw: dict, engine_patch: bool = True) -> str:
    """从真实 RuntimeInjection.cs 的原始模板逐字提取脚本，只替换 3 个占位符。
    这样 harness 执行的是 HEAD 上生产 BuildScript 输出的那一份 JS，而不是手抄版本。"""
    cs = (REPO_ROOT / "src" / "GTBox.Core" / "Runtime" / "RuntimeInjection.cs").read_text(encoding="utf-8")
    start = cs.index('$$"""') + len('$$"""')
    end = cs.index('"""', start)
    tpl = cs[start:end]
    out = tpl.replace("{{dictionaryJson}}", json.dumps(raw, ensure_ascii=False))
    out = out.replace("{{rawJson}}", json.dumps(raw, ensure_ascii=False))
    out = out.replace('{{(enginePatch ? "true" : "false")}}', "true" if engine_patch else "false")
    if "{{" in out:
        raise RuntimeError("RuntimeInjection 模板里仍有未替换的插值，请检查提取逻辑")
    return out


def make_static_handler(state: StaticState, translation_port_getter):
    class Handler(BaseHTTPRequestHandler):
        protocol_version = "HTTP/1.1"

        def log_message(self, *a):
            pass

        def _send(self, code, body: bytes, ctype="application/octet-stream"):
            self.send_response(code)
            self.send_header("Content-Type", ctype)
            self.send_header("Content-Length", str(len(body)))
            self.send_header("Cache-Control", "no-store")
            self.end_headers()
            self.wfile.write(body)

        def do_GET(self):
            path = urllib.parse.urlparse(self.path).path
            if path in ("/", "/harness.html"):
                tpl = (HERE / "harness.html").read_text(encoding="utf-8")
                html = (tpl.replace("__TRANSLATION_PORT__", str(translation_port_getter()))
                           .replace("__TOKEN__", H2_TOKEN)
                           .replace("__MV_AVAILABLE__", "true" if state.mv_js and state.mv_js.exists() else "false"))
                return self._send(200, html.encode("utf-8"), "text/html; charset=utf-8")
            if path == "/h2_bridge.js":
                return self._send(200, state.h2_js, "application/javascript; charset=utf-8")
            if path == "/runtime_injection.js":
                return self._send(200, state.runtime_injection_js, "application/javascript; charset=utf-8")
            if path == "/rpg_windows.js":
                if state.mv_js and state.mv_js.exists():
                    return self._send(200, state.mv_js.read_bytes(), "application/javascript; charset=utf-8")
                return self._send(404, b"mv sample not available")
            if path in ("/harness.js", "/engine_adapter.js"):
                p = HERE / path.lstrip("/")
                if p.exists():
                    return self._send(200, p.read_bytes(), "application/javascript; charset=utf-8")
            return self._send(404, b"not found")
    return Handler


# --------------------------------------------------------------------------
# 2) mock 本机翻译服务（独立端口 origin，强制 CORS 预检 + token）
# --------------------------------------------------------------------------
class MockState:
    def __init__(self, token: str):
        self.token = token
        self.lock = threading.Lock()
        self.reset()

    def reset(self):
        with self.lock:
            self.requests = []          # 所有到达 /h2/translate 的请求摘要（不含 token 明文）
            self.provider_calls = 0     # 实际发往（模拟）上游的次数 = 计费次数
            self.cache_hits = 0         # 服务端缓存命中次数（不计费）
            self.tokens_billed = 0
            self.blocked_budget = 0
            self.auth_failures = 0
            self.origin_rejects = 0
            self.preflights = 0
            self.cache = {}             # text -> translation
            self.provider_call_budget = 10**9
            self.latency_ms = 0
            self.fail_next = 0          # 接下来 N 次上游调用模拟 500
            self.auth_fail_next = 0


def make_translation_handler(mock: MockState):
    class Handler(BaseHTTPRequestHandler):
        protocol_version = "HTTP/1.1"

        def log_message(self, *a):
            pass

        def _cors(self, origin):
            self.send_header("Access-Control-Allow-Origin", origin)
            self.send_header("Vary", "Origin")

        def _json(self, code, obj, origin=None):
            body = json.dumps(obj, ensure_ascii=False).encode("utf-8")
            self.send_response(code)
            self.send_header("Content-Type", "application/json; charset=utf-8")
            self.send_header("Content-Length", str(len(body)))
            self.send_header("Cache-Control", "no-store")
            if origin and _is_loopback_origin(origin):
                self._cors(origin)
            self.end_headers()
            self.wfile.write(body)

        def do_OPTIONS(self):
            origin = self.headers.get("Origin")
            with mock.lock:
                mock.preflights += 1
            if not _is_loopback_origin(origin):
                with mock.lock:
                    mock.origin_rejects += 1
                return self._json(403, {"ok": False, "error": "origin_forbidden"}, origin)
            self.send_response(204)
            self._cors(origin)
            self.send_header("Access-Control-Allow-Methods", "POST, OPTIONS")
            self.send_header("Access-Control-Allow-Headers", "Content-Type, X-GTBox-H2-Token")
            self.send_header("Access-Control-Max-Age", "60")
            self.send_header("Content-Length", "0")
            self.end_headers()

        def do_GET(self):
            path = urllib.parse.urlparse(self.path).path
            if path == "/mock/stats":
                with mock.lock:
                    return self._json(200, {
                        "ok": True, "providerCalls": mock.provider_calls, "cacheHits": mock.cache_hits,
                        "tokensBilled": mock.tokens_billed, "blockedBudget": mock.blocked_budget,
                        "authFailures": mock.auth_failures, "originRejects": mock.origin_rejects,
                        "preflights": mock.preflights, "requests": list(mock.requests),
                    }, self.headers.get("Origin") or "http://127.0.0.1")
            return self._json(404, {"ok": False, "error": "not_found"})

        def do_POST(self):
            path = urllib.parse.urlparse(self.path).path
            length = int(self.headers.get("Content-Length") or 0)
            raw = self.rfile.read(length) if length > 0 else b""
            origin = self.headers.get("Origin")
            if path == "/mock/control":
                # 仅测试工具用：控制 mock 行为（非生产端点）
                try:
                    cfg = json.loads(raw or b"{}")
                except Exception:
                    cfg = {}
                with mock.lock:
                    if cfg.get("reset"):
                        # 保留 providerCallBudget 设定之外的统计清零；可选清缓存
                        keep_budget = mock.provider_call_budget
                        clear_cache = bool(cfg.get("clearCache"))
                        cache = mock.cache
                        self.__class__  # noqa
                        mock.requests = []
                        mock.provider_calls = 0
                        mock.cache_hits = 0
                        mock.tokens_billed = 0
                        mock.blocked_budget = 0
                        mock.auth_failures = 0
                        mock.origin_rejects = 0
                        mock.preflights = 0
                        mock.provider_call_budget = keep_budget
                        if clear_cache:
                            cache.clear()
                    if "providerCallBudget" in cfg:
                        mock.provider_call_budget = int(cfg["providerCallBudget"])
                    if "latencyMs" in cfg:
                        mock.latency_ms = int(cfg["latencyMs"])
                    if "failNext" in cfg:
                        mock.fail_next = int(cfg["failNext"])
                return self._json(200, {"ok": True}, origin)
            if path != "/h2/translate":
                return self._json(404, {"ok": False, "error": "not_found"}, origin)

            # —— Origin：必须存在且为回环页面 ——
            if not _is_loopback_origin(origin):
                with mock.lock:
                    mock.origin_rejects += 1
                return self._json(403, {"ok": False, "error": "origin_forbidden"}, None)
            # —— token：每会话随机 token，错误/缺失一律 401 ——
            token = self.headers.get("X-GTBox-H2-Token") or ""
            if token != mock.token:
                with mock.lock:
                    mock.auth_failures += 1
                    mock.requests.append({"auth": "rejected"})
                return self._json(401, {"ok": False, "error": "unauthorized"}, origin)

            if len(raw) > 4096:
                return self._json(413, {"ok": False, "error": "body_too_large"}, origin)
            try:
                body = json.loads(raw.decode("utf-8"))
            except Exception:
                return self._json(400, {"ok": False, "error": "bad_json"}, origin)
            text = body.get("text")
            if not isinstance(text, str) or not text.strip() or len(text) > 2000:
                return self._json(400, {"ok": False, "error": "bad_text"}, origin)

            with mock.lock:
                mock.requests.append({"chars": len(text), "auth": "ok", "text": text})
                latency = mock.latency_ms
            if latency > 0:
                time.sleep(latency / 1000.0)

            with mock.lock:
                if text in mock.cache:
                    mock.cache_hits += 1
                    translated = mock.cache[text]
                    return self._json(200, {
                        "ok": True, "text": translated, "cached": True,
                        "usage": {"prompt_tokens": 0, "completion_tokens": 0, "total_tokens": 0},
                    }, origin)
                if mock.provider_calls >= mock.provider_call_budget:
                    mock.blocked_budget += 1
                    return self._json(429, {"ok": False, "error": "budget_exhausted"}, origin)
                if mock.fail_next > 0:
                    mock.fail_next -= 1
                    return self._json(500, {"ok": False, "error": "mock_upstream_error"}, origin)
                mock.provider_calls += 1
                tokens = len(text) + 8
                mock.tokens_billed += tokens
                # 无预置译文时返回可断言的假译文（不是真实翻译）
                translated = MOCK_TRANSLATIONS.get(text, "【机翻】" + text)
                mock.cache[text] = translated
                return self._json(200, {
                    "ok": True, "text": translated, "cached": False,
                    "usage": {"prompt_tokens": len(text), "completion_tokens": 8, "total_tokens": tokens},
                }, origin)
    return Handler


# --------------------------------------------------------------------------
# 3) Edge headless + CDP
# --------------------------------------------------------------------------
def _find_edge() -> str:
    for c in EDGE_CANDIDATES:
        if os.path.exists(c):
            return c
    raise RuntimeError("找不到 msedge.exe")


def run_browser(url: str, timeout_s: float = 90.0) -> dict:
    try:
        import websocket  # websocket-client
    except Exception as e:  # pragma: no cover
        raise RuntimeError("需要 Python 包 websocket-client 来驱动 CDP：" + str(e))
    import urllib.request

    edge = _find_edge()
    cdp_port = _free_port()
    tmp = tempfile.mkdtemp(prefix="gtbox-h2-edge-")
    args = [
        edge, "--headless=new", "--disable-gpu", "--no-first-run", "--no-default-browser-check",
        "--disable-extensions", "--disable-background-networking", "--disable-sync",
        "--disable-component-update", "--disable-features=msEdgeSidebarV2,Translate",
        f"--user-data-dir={tmp}", f"--remote-debugging-port={cdp_port}", "--remote-allow-origins=*",
        "about:blank",
    ]
    creationflags = getattr(subprocess, "CREATE_NO_WINDOW", 0)
    proc = subprocess.Popen(args, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, creationflags=creationflags)
    ws = None
    try:
        target = None
        deadline = time.time() + 25
        while time.time() < deadline:
            try:
                with urllib.request.urlopen(f"http://127.0.0.1:{cdp_port}/json", timeout=2) as r:
                    targets = json.loads(r.read().decode("utf-8"))
                target = next((t for t in targets if t.get("type") == "page"), None)
                if target:
                    break
            except Exception:
                pass
            time.sleep(0.2)
        if not target:
            raise RuntimeError("Edge CDP 未就绪")
        ws = websocket.create_connection(target["webSocketDebuggerUrl"], timeout=timeout_s,
                                         suppress_origin=True, http_no_proxy=["127.0.0.1", "localhost"])
        seq = {"id": 0}

        def call(method, params=None, wait=True):
            seq["id"] += 1
            mid = seq["id"]
            ws.send(json.dumps({"id": mid, "method": method, "params": params or {}}))
            if not wait:
                return mid
            end = time.time() + timeout_s
            while time.time() < end:
                msg = json.loads(ws.recv())
                if msg.get("id") == mid:
                    if "error" in msg:
                        raise RuntimeError(f"CDP {method} error: {msg['error']}")
                    return msg.get("result", {})
            raise TimeoutError("CDP call timeout: " + method)

        call("Page.enable")
        call("Runtime.enable")
        call("Page.navigate", {"url": url})
        # 等页面脚本就绪
        end = time.time() + 30
        ready = False
        while time.time() < end:
            r = call("Runtime.evaluate", {"expression": "document.readyState + '|' + (typeof window.__runH2Tests)", "returnByValue": True})
            val = r.get("result", {}).get("value", "")
            if val == "complete|function":
                ready = True
                break
            time.sleep(0.15)
        if not ready:
            raise RuntimeError("harness 页面未就绪")
        r = call("Runtime.evaluate", {"expression": "window.__runH2Tests()", "awaitPromise": True, "returnByValue": True, "timeout": int(timeout_s * 1000)})
        if "exceptionDetails" in r:
            return {"pageError": r["exceptionDetails"]}
        return r.get("result", {}).get("value") or {"empty": True}
    finally:
        try:
            if ws is not None:
                ws.close()
        except Exception:
            pass
        try:
            subprocess.run(["taskkill", "/PID", str(proc.pid), "/T", "/F"], capture_output=True, timeout=15)
        except Exception:
            try:
                proc.kill()
            except Exception:
                pass


def security_probe(base: str, token: str) -> dict:
    """用原始 HTTP 验证 mock 服务的鉴权/CORS/预算/缓存契约（不经过浏览器）。"""
    import http.client

    def req(method, path, body=None, headers=None):
        u = urllib.parse.urlparse(base)
        c = http.client.HTTPConnection(u.hostname, u.port, timeout=10)
        h = {"Origin": f"http://127.0.0.1:{_free_port()}"}
        h.update(headers or {})
        data = None
        if body is not None:
            data = json.dumps(body, ensure_ascii=False).encode("utf-8")
            h.setdefault("Content-Type", "application/json")
        c.request(method, path, body=data, headers=h)
        r = c.getresponse()
        raw = r.read()
        out = {"status": r.status, "headers": {k.lower(): v for k, v in r.getheaders()}, "body": raw.decode("utf-8", "replace")}
        c.close()
        return out

    out = {}
    out["no_token"] = req("POST", "/h2/translate", {"text": "The old gate is locked from the inside."})
    out["wrong_token"] = req("POST", "/h2/translate", {"text": "The old gate is locked from the inside."},
                             {"X-GTBox-H2-Token": "wrong-token-0123456789"})
    out["evil_origin_with_valid_token"] = req("POST", "/h2/translate", {"text": "The old gate is locked from the inside."},
                                              {"Origin": "https://evil.example", "X-GTBox-H2-Token": token})
    out["missing_origin_with_valid_token"] = req("POST", "/h2/translate", {"text": "The old gate is locked from the inside."},
                                                 {"Origin": "", "X-GTBox-H2-Token": token})
    out["preflight_local"] = req("OPTIONS", "/h2/translate", None, {
        "Origin": "http://127.0.0.1:45678",
        "Access-Control-Request-Method": "POST",
        "Access-Control-Request-Headers": "content-type,x-gtbox-h2-token",
    })
    out["preflight_evil"] = req("OPTIONS", "/h2/translate", None, {
        "Origin": "https://evil.example", "Access-Control-Request-Method": "POST"})
    ok_headers = {"X-GTBox-H2-Token": token}
    out["first_call"] = req("POST", "/h2/translate", {"text": "Where did everyone go?"}, ok_headers)
    out["second_call_cache_hit"] = req("POST", "/h2/translate", {"text": "Where did everyone go?"}, ok_headers)
    out["stats"] = req("GET", "/mock/stats")
    return out


def main(argv=None):
    ap = argparse.ArgumentParser()
    ap.add_argument("--engine", choices=["real-mv", "stub", "auto"], default="auto")
    ap.add_argument("--mv-js", default=str(DEFAULT_MV_JS))
    ap.add_argument("--out", default="")
    ap.add_argument("--security-probe", action="store_true")
    ap.add_argument("--bridge", default="", help="用指定的 H2 脚本（例如 C# BuildScript 生成的 evidence/h2_script_from_csharp_lib.js）替代 h2_bridge.js")
    ap.add_argument("--timeout", type=float, default=90.0)
    args = ap.parse_args(argv)

    mock = MockState(H2_TOKEN)
    translation_server = ThreadingHTTPServer(("127.0.0.1", 0), make_translation_handler(mock))
    translation_port = translation_server.server_address[1]
    t_thread = threading.Thread(target=translation_server.serve_forever, daemon=True)
    t_thread.start()

    mv_js = Path(args.mv_js)
    engine = args.engine
    if engine == "auto":
        engine = "real-mv" if mv_js.exists() else "stub"
    state = StaticState(mv_js if engine == "real-mv" else None, Path(args.bridge) if args.bridge else None)
    static_server = ThreadingHTTPServer(("127.0.0.1", 0), make_static_handler(state, lambda: translation_port))
    game_port = static_server.server_address[1]
    s_thread = threading.Thread(target=static_server.serve_forever, daemon=True)
    s_thread.start()

    try:
        if args.security_probe:
            probe = security_probe(f"http://127.0.0.1:{translation_port}", H2_TOKEN)
            # 用一个全新 MockState 做纯安全断言更清晰
            result = {"kind": "security-probe", "translationPort": translation_port, "probes": probe}
            with mock.lock:
                result["mockStats"] = {"providerCalls": mock.provider_calls, "cacheHits": mock.cache_hits,
                                       "blockedBudget": mock.blocked_budget}
            text = json.dumps(result, ensure_ascii=False, indent=2)
            print(text)
            if args.out:
                Path(args.out).parent.mkdir(parents=True, exist_ok=True)
                Path(args.out).write_text(text + "\n", encoding="utf-8")
            return 0

        url = f"http://127.0.0.1:{game_port}/harness.html?engine={engine}&trport={translation_port}"
        result = run_browser(url, timeout_s=args.timeout)
        time.sleep(0.2)
        with mock.lock:
            server_stats = {
                "providerCalls": mock.provider_calls, "cacheHits": mock.cache_hits,
                "tokensBilled": mock.tokens_billed, "blockedBudget": mock.blocked_budget,
                "authFailures": mock.auth_failures, "originRejects": mock.origin_rejects,
                "preflights": mock.preflights, "requests": list(mock.requests),
                "cacheKeys": sorted(mock.cache.keys()),
            }
        bundle = {
            "kind": "h2-harness-run", "engine": engine,
            "mvJs": str(mv_js) if engine == "real-mv" else None,
            "node": None, "browser": "Microsoft Edge headless (Chromium) via CDP",
            "translationPort": translation_port, "gamePort": game_port,
            "page": result, "mockServerStats": server_stats,
            "note": "mock 服务返回预置中文/【机翻】占位译文；仅验证管线/预算/缓存，不代表真实翻译质量。",
        }
        text = json.dumps(bundle, ensure_ascii=False, indent=2)
        print(text)
        if args.out:
            Path(args.out).parent.mkdir(parents=True, exist_ok=True)
            Path(args.out).write_text(text + "\n", encoding="utf-8")
        return 0
    finally:
        try:
            static_server.shutdown()
        except Exception:
            pass
        try:
            translation_server.shutdown()
        except Exception:
            pass


if __name__ == "__main__":
    sys.exit(main())
