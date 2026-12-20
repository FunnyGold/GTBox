import json, time, sys
from http.server import ThreadingHTTPServer, BaseHTTPRequestHandler
from urllib.parse import urlparse, parse_qs
LOG = r"E:\Downloads\DeepSeek\gtbox-audit-20261220\h2-real-host\logs\probe.jsonl"
GIF = bytes.fromhex("47494638396101000100800000000000ffffff21f90401000000002c00000000010001000002024401003b")
class H(BaseHTTPRequestHandler):
    def log_message(self, *a): pass
    def do_GET(self):
        u = urlparse(self.path)
        if u.path == "/log":
            q = parse_qs(u.query)
            ev = q.get("ev", [""])[0]; d = q.get("d", [""])[0]
            try: data = json.loads(d)
            except Exception: data = {"raw": d}
            with open(LOG, "a", encoding="utf-8") as f:
                f.write(json.dumps({"at": time.strftime("%Y-%m-%d %H:%M:%S"), "ev": ev, "d": data}, ensure_ascii=False) + "\n")
        self.send_response(200); self.send_header("Content-Type", "image/gif"); self.send_header("Content-Length", str(len(GIF))); self.send_header("Cache-Control", "no-store"); self.end_headers(); self.wfile.write(GIF)
    def do_POST(self):
        n = int(self.headers.get("Content-Length") or 0); body = self.rfile.read(n)
        with open(LOG, "a", encoding="utf-8") as f: f.write(json.dumps({"at": time.strftime("%Y-%m-%d %H:%M:%S"), "ev": "post", "path": self.path, "d": body.decode("utf-8", "replace")[:2000]}, ensure_ascii=False) + "\n")
        self.send_response(204); self.end_headers()
if __name__ == "__main__":
    port = int(sys.argv[1]) if len(sys.argv) > 1 else 18990
    open(LOG, "w", encoding="utf-8").close()
    ThreadingHTTPServer(("127.0.0.1", port), H).serve_forever()
