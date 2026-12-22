# -*- coding: utf-8 -*-
"""只读诊断：连到隔离 GTBox 的 WebView2 CDP 端口，读取 MV 运行时状态；可选加新文档探针后 reload。"""
import argparse, json, sys, time, urllib.request
import websocket


def targets(port):
    with urllib.request.urlopen(f"http://127.0.0.1:{port}/json/list", timeout=5) as r:
        return json.load(r)


class Cdp:
    def __init__(self, ws_url):
        self.ws = websocket.create_connection(ws_url, timeout=30, suppress_origin=True)
        self.id = 0
        self.events = []

    def call(self, method, params=None):
        self.id += 1
        mid = self.id
        self.ws.send(json.dumps({"id": mid, "method": method, "params": params or {}}))
        while True:
            msg = json.loads(self.ws.recv())
            if msg.get("id") == mid:
                if "error" in msg:
                    raise RuntimeError(f"{method}: {msg['error']}")
                return msg.get("result", {})
            self.events.append(msg)

    def ev(self, expr, await_promise=False):
        r = self.call("Runtime.evaluate", {"expression": expr, "returnByValue": True, "awaitPromise": await_promise})
        if "exceptionDetails" in r:
            return {"exception": r["exceptionDetails"]}
        return r.get("result", {}).get("value")

    def close(self):
        try:
            self.ws.close()
        except Exception:
            pass


STATE_JS = r"""(() => {
  const out = { href: location.href, ready: document.readyState, title: document.title, now: performance.now() };
  try {
    out.dataSystemType = typeof window.$dataSystem;
    out.dataSystemIsNull = window.$dataSystem === null;
    out.dataSystemKeys = window.$dataSystem ? Object.keys(window.$dataSystem).length : -1;
    out.dataSystemTitle = window.$dataSystem ? window.$dataSystem.gameTitle : null;
  } catch (e) { out.dataSystemErr = String(e); }
  try {
    out.db = DataManager._databaseFiles.map(f => [f.name, f.src, window[f.name] === null ? 'null' : (window[f.name] ? 'ok' : typeof window[f.name])]);
    out.errorUrl = DataManager._errorUrl || null;
  } catch (e) { out.dbErr = String(e); }
  try {
    out.scene = SceneManager._scene ? SceneManager._scene.constructor.name : null;
    out.stopped = !!SceneManager._stopped;
    out.hasStats = typeof window.__gtboxStats;
    out.dictReady = window.__gtboxDictReady;
  } catch (e) { out.sceneErr = String(e); }
  try {
    out.resources = performance.getEntriesByType('resource').filter(e => /\/data\//.test(e.name)).map(e => ({ n: e.name.split('/').pop(), start: Math.round(e.startTime), dur: Math.round(e.duration), size: e.transferSize, dec: e.decodedBodySize }));
  } catch (e) { out.resErr = String(e); }
  return JSON.stringify(out);
})()"""

FETCH_JS = r"""(async () => {
  const r = await fetch('data/System.json', {cache: 'no-store'});
  const t = await r.text();
  let parsed = 'ERR';
  try { parsed = Object.keys(JSON.parse(t)).length; } catch (e) { parsed = 'ERR ' + e.message; }
  return JSON.stringify({ status: r.status, len: t.length, head: t.slice(0, 60), tail: t.slice(-60), parsed });
})()"""

INSTRUMENT_JS = r"""
(function () {
  if (window.top !== window) return;
  var d = window.__diag = { base: performance.now(), xhr: [], sets: [], errors: [], fetches: [] };
  try {
    var v;
    Object.defineProperty(window, '$dataSystem', {
      configurable: true, enumerable: true,
      get: function () { return v; },
      set: function (x) { v = x; d.sets.push([Math.round(performance.now()), x === null ? 'null' : (x === undefined ? 'undefined' : typeof x)]); }
    });
  } catch (e) { d.defineErr = String(e); }
  try {
    var origParse = JSON.parse;
    JSON.parse = function (text) {
      try { var r = origParse.apply(this, arguments); return r; }
      catch (e) { d.parseErr = { msg: String(e), head: String(text).slice(0, 80), len: String(text).length }; throw e; }
    };
  } catch (e) {}
  try {
    var XO = XMLHttpRequest.prototype.open, XS = XMLHttpRequest.prototype.send;
    XMLHttpRequest.prototype.open = function (method, url) { this.__u = String(url); return XO.apply(this, arguments); };
    XMLHttpRequest.prototype.send = function () {
      var x = this, rec = { u: x.__u, t0: Math.round(performance.now()) };
      if (/\/data\/|save_snapshot/.test(rec.u)) {
        d.xhr.push(rec);
        x.addEventListener('load', function () {
          rec.ms = Math.round(performance.now() - rec.t0); rec.status = x.status;
          rec.len = x.responseText ? x.responseText.length : -1;
          if (/System\.json|Hakubox/.test(rec.u)) rec.tail = x.responseText ? x.responseText.slice(-50) : '';
        });
        x.addEventListener('error', function () { rec.ms = Math.round(performance.now() - rec.t0); rec.err = true; });
        x.addEventListener('abort', function () { rec.err = 'abort'; });
        x.addEventListener('timeout', function () { rec.err = 'timeout'; });
      }
      return XS.apply(this, arguments);
    };
  } catch (e) { d.xhrErr = String(e); }
  try {
    window.addEventListener('error', function (e) {
      d.errors.push([Math.round(performance.now()), e.message, e.filename ? e.filename.split('/').pop() : '', e.lineno, typeof window.$dataSystem, !!(window.$dataSystem && window.$dataSystem.gameTitle)]);
    });
  } catch (e) {}
  try {
    var origST = window.setTimeout;
    window.setTimeout = function (fn, ms) {
      var args = Array.prototype.slice.call(arguments, 2);
      if (typeof fn === 'function') {
        return origST.call(window, function () {
          try { return fn.apply(this, args); }
          catch (e) { d.errors.push([Math.round(performance.now()), 'TIMEOUT_THROW ' + String(e && e.message || e), typeof window.$dataSystem, !!(window.$dataSystem && window.$dataSystem.gameTitle), String(fn).slice(0, 80)]); throw e; }
        }, ms);
      }
      return origST.apply(window, arguments);
    };
  } catch (e) { d.stErr = String(e); }
})();
"""


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, required=True)
    ap.add_argument("--mode", choices=["state", "fetch", "instrument", "reload"], default="state")
    ap.add_argument("--wait", type=float, default=0)
    ap.add_argument("--out", default="")
    a = ap.parse_args()
    ts = targets(a.port)
    pages = [t for t in ts if t.get("type") == "page"]
    print("targets:", [(t.get("type"), t.get("url", "")[:90], t.get("title", "")[:40]) for t in ts], flush=True)
    if not pages:
        print("NO PAGE TARGET")
        return 1
    page = pages[0]
    c = Cdp(page["webSocketDebuggerUrl"])
    res = {}
    try:
        if a.mode == "state":
            res["state"] = json.loads(c.ev(STATE_JS))
        elif a.mode == "fetch":
            res["fetch"] = json.loads(c.ev(FETCH_JS, await_promise=True))
        elif a.mode == "reload":
            c.call("Page.reload")
            time.sleep(a.wait or 6)
            res["state"] = json.loads(c.ev(STATE_JS))
            res["consoleErrors"] = [e for e in c.events if e.get("method") == "Runtime.exceptionThrown"][:5]
        elif a.mode == "instrument":
            c.call("Runtime.enable")
            c.call("Log.enable")
            c.call("Page.enable")
            c.call("Page.addScriptToEvaluateOnNewDocument", {"source": INSTRUMENT_JS})
            c.call("Page.reload")
            time.sleep(a.wait or 5)
            state = c.ev(STATE_JS)
            diag = c.ev("JSON.stringify(window.__diag || null)")
            try:
                res["state"] = json.loads(state)
            except Exception:
                res["stateRaw"] = state
            try:
                res["diag"] = json.loads(diag) if diag else None
            except Exception:
                res["diagRaw"] = diag
            res["events"] = [e for e in c.events if e.get("method") in ("Runtime.exceptionThrown", "Log.entryAdded")]
    finally:
        c.close()
    txt = json.dumps(res, ensure_ascii=False, indent=1)
    if a.out:
        open(a.out, "w", encoding="utf-8").write(txt)
    print(txt)
    return 0


if __name__ == "__main__":
    sys.exit(main())
