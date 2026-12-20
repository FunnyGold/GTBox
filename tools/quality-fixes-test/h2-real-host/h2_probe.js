(function () {
  var REPORT = 'http://127.0.0.1:18990/log';
  function rep(ev, data) { try { (new Image()).src = REPORT + '?ev=' + encodeURIComponent(ev) + '&d=' + encodeURIComponent(JSON.stringify(data || {})); } catch (e) { } }
  window.addEventListener('error', function (e) { rep('window-error', { m: String(e.message), src: String(e.filename || '').slice(-60), line: e.lineno }); });
  window.addEventListener('unhandledrejection', function (e) { rep('unhandled-rejection', { m: String(e.reason).slice(0, 200) }); });
  var origErr = console.error; console.error = function () { try { rep('console-error', { m: Array.prototype.slice.call(arguments).map(String).join(' ').slice(0, 240) }); } catch (e) { } return origErr.apply(console, arguments); };
  var TARGET = '古い門は内側から施錠されている。';
  var EP = 'http://127.0.0.1:18971/h2/translate';
  function fnv(s) { var h = 0x811c9dc5; for (var i = 0; i < s.length; i++) { h ^= s.charCodeAt(i); h = Math.imul(h, 0x01000193) >>> 0; } return ('00000000' + h.toString(16)).slice(-8); }
  var tick = 0, triggered = false, win = null, startAt = 0, t0 = Date.now();
  var lastTok = null, prevTok = null, lastOldCheck = '';
  function wm() { try { return window.Window_Message && Window_Message.prototype; } catch (e) { return null; } }
  function summary() {
    var o = { ms: Date.now() - t0, scene: (window.SceneManager && SceneManager._scene && SceneManager._scene.constructor && SceneManager._scene.constructor.name) || null, gt: (window.__gtbox && window.__gtbox.installed) || null, h2: typeof window.__gtboxH2, receipt: null, wrapped: null, enabled: null, stats: null, cache: null, text: null, tokHash: null };
    try { var r = window.__gtboxH2LastReceipt; o.receipt = r ? { ok: r.ok, enabled: r.enabled, wrapped: r.wrapped, error: r.error || '' } : null; } catch (e) { }
    try { var p = wm(); o.wrapped = !!(p && p.startMessage && p.startMessage.__h2Wrapped); } catch (e) { }
    try {
      if (window.__gtboxH2) {
        o.enabled = window.__gtboxH2.enabled; o.stats = window.__gtboxH2.stats(); o.cache = window.__gtboxH2.cached(TARGET);
        var tok = window.__gtboxH2.cfg && window.__gtboxH2.cfg.token;
        if (tok) { o.tokHash = fnv(tok); if (tok !== lastTok) { prevTok = lastTok; lastTok = tok; } }
      }
    } catch (e) { o.statsErr = String(e).slice(0, 80); }
    try { if (win && win._textState) o.text = String(win._textState.text || '').slice(0, 160); } catch (e) { }
    return o;
  }
  function maybeOldToken(s) {
    if (!lastTok) return;
    var cur = s.tokHash;
    var check = cur ? (prevTok && prevTok !== lastTok ? prevTok : null) : lastTok;
    if (!check) return;
    var sig = cur + '|' + fnv(check) + '|' + s.h2 + '|' + s.enabled;
    if (sig === lastOldCheck) return;
    lastOldCheck = sig;
    rep('oldtoken-send', { current: cur, h2: s.h2, oldHash: fnv(check) });
    fetch(EP, { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-GTBox-H2-Token': check }, body: JSON.stringify({ v: 1, text: TARGET }) })
      .then(function (r) { return r.text().then(function (t) { rep('oldtoken-result', { current: cur, h2: s.h2, status: r.status, body: String(t).slice(0, 140), oldHash: fnv(check) }); }); })
      .catch(function (e) { rep('oldtoken-result', { current: cur, h2: s.h2, status: 0, error: String(e && e.message || e).slice(0, 80), oldHash: fnv(check) }); });
  }
  function run() {
    var sc = SceneManager._scene;
    var p = wm();
    rep('trigger', { target: TARGET, scene: sc && sc.constructor && sc.constructor.name, wrapped: !!(p && p.startMessage.__h2Wrapped) });
    win = new Window_Message(new Rectangle(0, 300, Graphics.boxWidth, 178));
    win.z = 999;
    sc.addChild(win);
    $gameMessage.clear();
    $gameMessage.add(TARGET);
    win.startMessage();
    startAt = Date.now();
    var mpoll = 0, lastText = null;
    var timer = setInterval(function () {
      mpoll++;
      var cur = null, cache = null, stats = null;
      try { cur = win._textState ? String(win._textState.text || '') : null; } catch (e) { }
      try { if (window.__gtboxH2) { cache = window.__gtboxH2.cached(TARGET); stats = window.__gtboxH2.stats(); } } catch (e) { }
      if (mpoll === 1 || cur !== lastText || mpoll % 8 === 0) {
        lastText = cur;
        rep('msg', { n: mpoll, dt: Date.now() - startAt, text: cur ? cur.slice(0, 160) : null, cache: cache, requestsSent: stats && stats.requestsSent, responsesOk: stats && stats.responsesOk, restarts: stats && stats.restarts, applied: stats && stats.applied, providerTokens: stats && stats.providerTokens });
      }
      if (mpoll >= 60) { clearInterval(timer); rep('msg-end', { dt: Date.now() - startAt, text: cur ? cur.slice(0, 160) : null, cache: cache, stats: stats }); }
    }, 150);
  }
  var timer = setInterval(function () {
    tick++;
    var s = summary();
    if (tick === 1 || tick % 4 === 0) rep('snap', s);
    maybeOldToken(s);
    if (!triggered && s.wrapped && window.__gtboxH2 && window.__gtboxH2.enabled && window.$gameMessage) {
      triggered = true;
      try { run(); } catch (e) { rep('trigger-error', { m: String(e), stack: String(e && e.stack || '').slice(0, 400) }); }
    }
    if (tick > 2400) clearInterval(timer);
  }, 250);
})();
