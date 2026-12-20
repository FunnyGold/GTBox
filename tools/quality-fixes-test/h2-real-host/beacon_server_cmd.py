import json, time, sys, os
from http.server import ThreadingHTTPServer, BaseHTTPRequestHandler
from urllib.parse import urlparse, parse_qs
ROOT = r"E:\Downloads\DeepSeek\gtbox-audit-20261220\h2-real-host\logs"
LOG = os.path.join(ROOT, "probe.jsonl"); CMDF = os.path.join(ROOT, "cmd.json")
GIF = bytes.fromhex("47494638396101000100800000000000ffffff21f90401000000002c00000000010001000002024401003b")
class H(BaseHTTPRequestHandler):
    def log_message(self, *a): pass
    def _json(self, obj, code=200):
        b = json.dumps(obj, ensure_ascii=False).encode("utf-8")
        self.send_response(code); self.send_header("Content-Type", "application/json; charset=utf-8"); self.send_header("Access-Control-Allow-Origin", "*"); self.send_header("Cache-Control", "no-store"); self.send_header("Content-Length", str(len(b))); self.end_headers(); self.wfile.write(b)
    def do_GET(self):
        u = urlparse(self.path); q = parse_qs(u.query)
        if u.path == "/log":
            ev = q.get("ev", [""])[0]; d = q.get("d", [""])[0]
            try: data = json.loads(d)
            except Exception: data = {"raw": d}
            with open(LOG, "a", encoding="utf-8") as f:
                f.write(json.dumps({"at": time.strftime("%Y-%m-%d %H:%M:%S"), "ev": ev, "d": data}, ensure_ascii=False) + "\n")
            self.send_response(200); self.send_header("Content-Type", "image/gif"); self.send_header("Content-Length", str(len(GIF))); self.send_header("Cache-Control", "no-store"); self.end_headers(); self.wfile.write(GIF); return
        if u.path == "/cmd":
            tok = q.get("tok", [""])[0]; out = {}
            try:
                if os.path.exists(CMDF):
                    c = json.load(open(CMDF, encoding="utf-8"))
                    want = c.get("tok", "ANY")
                    if want == "ANY" or want == tok or (isinstance(want, list) and tok in want): out = c
            except Exception as e:
                out = {"error": str(e)}
            self._json(out); return
        self.send_response(404); self.end_headers()
    def do_POST(self):
        n = int(self.headers.get("Content-Length") or 0); body = self.rfile.read(n)
        with open(LOG, "a", encoding="utf-8") as f: f.write(json.dumps({"at": time.strftime("%Y-%m-%d %H:%M:%S"), "ev": "post", "path": self.path, "d": body.decode("utf-8", "replace")[:2000]}, ensure_ascii=False) + "\n")
        self.send_response(204); self.send_header("Access-Control-Allow-Origin", "*"); self.end_headers()
if __name__ == "__main__":
    port = int(sys.argv[1]) if len(sys.argv) > 1 else 18990
    open(LOG, "w", encoding="utf-8").close()
    ThreadingHTTPServer(("127.0.0.1", port), H).serve_forever()
