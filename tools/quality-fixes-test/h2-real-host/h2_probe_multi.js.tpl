(function () {
  var TOKEN = '__PROBE_TAG__';
  var NONCE = Math.random().toString(36).slice(2, 8) + '-' + Date.now().toString(36).slice(-4);
  var REPORT = 'http://127.0.0.1:18990/log';
  var CMDURL = 'http://127.0.0.1:18990/cmd';
  var EP = 'http://127.0.0.1:18971/h2/translate';
  function rep(ev, data) { try { (new Image()).src = REPORT + '?ev=' + encodeURIComponent(ev) + '&d=' + encodeURIComponent(JSON.stringify(data || {})); } catch (e) { } }
  window.addEventListener('error', function (e) { rep('window-error', { nonce: NONCE, m: String(e.message), src: String(e.filename || '').slice(-60), line: e.lineno }); });
  window.addEventListener('unhandledrejection', function (e) { rep('unhandled-rejection', { nonce: NONCE, m: String(e.reason).slice(0, 200) }); });
  var origErr = console.error; console.error = function () { try { rep('console-error', { nonce: NONCE, m: Array.prototype.slice.call(arguments).map(String).join(' ').slice(0, 240) }); } catch (e) { } return origErr.apply(console, arguments); };
  function fnv(s) { var h = 0x811c9dc5; for (var i = 0; i < s.length; i++) { h ^= s.charCodeAt(i); h = Math.imul(h, 0x01000193) >>> 0; } return ('00000000' + h.toString(16)).slice(-8); }
  function tokenOf() { try { return (window.__gtboxH2 && window.__gtboxH2.cfg && window.__gtboxH2.cfg.token) || null; } catch (e) { return null; } }
  function tokHashOf() { var t = tokenOf(); return t ? fnv(t) : null; }
  function wm() { try { return window.Window_Message && Window_Message.prototype; } catch (e) { return null; } }
  var tick = 0, t0 = Date.now(), phase = 'wait-ready', newGameAt = 0, lastText = null, lastMsgAll = null, lastH2Sig = '', lastCmdNonce = '', cmdBusy = false, autoStarted = false;
  function statsFull() {
    try {
      if (!window.__gtboxH2) return null; var st = window.__gtboxH2.stats();
      return { looked: st.looked, queued: st.queued, requestsSent: st.requestsSent, responsesOk: st.responsesOk, applied: st.applied, restarts: st.restarts, failures: st.failures, cacheHits: st.cacheHits, staleResponses: st.staleResponses, authFailed: st.authFailed, lastError: st.lastError, requestsInFlight: st.requestsInFlight, providerTokens: st.providerTokens, blockedBudget: st.blockedBudget, blockedQueue: st.blockedQueue, blockedLength: st.blockedLength, blockedPattern: st.blockedPattern, blockedNoState: st.blockedNoState, clientBudgetExhausted: st.clientBudgetExhausted, serverBudgetExhausted: st.serverBudgetExhausted, dedupeHits: st.dedupeHits, charsSent: st.charsSent, enabled: st.enabled, wrapped: st.wrapped };
    } catch (e) { return { err: String(e).slice(0, 80) }; }
  }
  function state() {
    var sc = window.SceneManager && SceneManager._scene; var map = window.$gameMap; var msg = window.$gameMessage; var w = sc && sc._messageWindow; var ts = w && w._textState;
    var o = { tag: TOKEN, nonce: NONCE, ms: Date.now() - t0, phase: phase, scene: sc && sc.constructor && sc.constructor.name || null, mapId: (map && typeof map.mapId === 'function') ? map.mapId() : null,
      px: window.$gamePlayer && $gamePlayer.x, py: window.$gamePlayer && $gamePlayer.y, interpreterRunning: !!(map && map._interpreter && map._interpreter.isRunning && map._interpreter.isRunning()),
      msgAll: (msg && typeof msg.allText === 'function') ? String(msg.allText() || '').slice(0, 180) : null, msgWindow: !!w, msgWinText: ts ? String(ts.text || '').slice(0, 180) : null,
      msgWinOpen: w ? (typeof w.openness === 'number' ? w.openness : null) : null, msgWinVisible: w ? !!w.visible : null, h2: typeof window.__gtboxH2, enabled: window.__gtboxH2 ? window.__gtboxH2.enabled : null,
      wrapped: !!(wm() && wm().startMessage && wm().startMessage.__h2Wrapped), receipt: null, tokHash: tokHashOf(), stats: statsFull() };
    try { var r = window.__gtboxH2LastReceipt; o.receipt = r ? { ok: r.ok, enabled: r.enabled, wrapped: r.wrapped, error: r.error || '' } : null; } catch (e) { }
    return o;
  }
  function pollCmd() {
    if (cmdBusy) return; cmdBusy = true;
    fetch(CMDURL + '?tok=' + encodeURIComponent(tokHashOf() || 'none') + '&nonce=' + NONCE, { cache: 'no-store' }).then(function (r) { return r.json(); }).then(function (c) {
      cmdBusy = false;
      if (!c || !c.action || c.nonce === lastCmdNonce || c.nonce === NONCE + ':' + lastCmdNonce) return;
      lastCmdNonce = c.nonce; rep('cmd-received', { tag: TOKEN, nonce: NONCE, cmd: c });
      try { execute(c); } catch (e) { rep('cmd-error', { tag: TOKEN, nonce: NONCE, action: c.action, m: String(e), stack: String(e && e.stack || '').slice(0, 300) }); }
    }).catch(function (e) { cmdBusy = false; rep('cmd-poll-error', { nonce: NONCE, m: String(e && e.message || e).slice(0, 80) }); });
  }
  function execute(c) {
    if (c.action === 'check') {
      var tk = tokenOf(); if (!tk) { rep('cmd-result', { tag: TOKEN, nonce: NONCE, action: 'check', nonceCmd: c.nonce, status: 0, noToken: true, h2: typeof window.__gtboxH2 }); return; }
      fetch(EP, { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-GTBox-H2-Token': tk }, body: JSON.stringify({ v: 1, text: c.text || '確認用の古い門の一文。' }) })
        .then(function (r) { return r.text().then(function (t) { rep('cmd-result', { tag: TOKEN, nonce: NONCE, action: 'check', nonceCmd: c.nonce, tokHash: tokHashOf(), status: r.status, body: String(t).slice(0, 170), stats: statsFull() }); }); })
        .catch(function (e) { rep('cmd-result', { tag: TOKEN, nonce: NONCE, action: 'check', nonceCmd: c.nonce, tokHash: tokHashOf(), status: 0, error: String(e && e.message || e).slice(0, 90), stats: statsFull() }); });
      return;
    }
    if (c.action === 'state') { rep('cmd-result', { tag: TOKEN, nonce: NONCE, action: 'state', nonceCmd: c.nonce, state: state() }); return; }
    if (c.action === 'reload') { rep('reload-requested', { tag: TOKEN, nonce: NONCE, tokHash: tokHashOf() }); setTimeout(function () { location.reload(); }, 120); return; }
    if (c.action === 'trigger') {
      var sc = SceneManager._scene; var w = sc && (sc._messageWindow || sc._nameWindow);
      if (!w) { rep('cmd-result', { tag: TOKEN, nonce: NONCE, action: 'trigger', nonceCmd: c.nonce, error: 'no-engine-message-window', scene: sc && sc.constructor && sc.constructor.name }); return; }
      $gameMessage.clear(); $gameMessage.add(c.text || '古い門は内側から施錠されている。');
      rep('cmd-trigger', { tag: TOKEN, nonce: NONCE, nonceCmd: c.nonce, tokHash: tokHashOf(), stats: statsFull(), scene: sc.constructor.name });
      w.startMessage(); return;
    }
  }
  var timer = setInterval(function () {
    tick++;
    var s = state();
    if (tick === 1 || tick % 8 === 0) rep('snap', s);
    if (tick % 3 === 0) pollCmd();
    if (s.msgWinText !== null && s.msgWinText !== lastText) { lastText = s.msgWinText; rep('msgwin-text', { tag: TOKEN, nonce: NONCE, ms: s.ms, phase: phase, scene: s.scene, mapId: s.mapId, msgWinText: s.msgWinText, msgAll: s.msgAll, tokHash: s.tokHash, stats: s.stats }); }
    if (s.msgAll !== null && s.msgAll !== lastMsgAll) { lastMsgAll = s.msgAll; rep('gamemessage-text', { tag: TOKEN, nonce: NONCE, ms: s.ms, scene: s.scene, mapId: s.mapId, msgAll: s.msgAll, msgWinText: s.msgWinText, tokHash: s.tokHash }); }
    var hsig = s.h2 + '|' + s.enabled + '|' + s.wrapped + '|' + s.tokHash + '|' + (s.receipt ? JSON.stringify(s.receipt) : '');
    if (hsig !== lastH2Sig) { lastH2Sig = hsig; rep('h2-change', { tag: TOKEN, nonce: NONCE, ms: s.ms, h2: s.h2, enabled: s.enabled, wrapped: s.wrapped, tokHash: s.tokHash, receipt: s.receipt, stats: s.stats, scene: s.scene }); }
    if (!autoStarted && s.h2 === 'object' && s.enabled === true && s.wrapped === true && s.scene === 'Scene_Title') {
      autoStarted = true; phase = 'newgame-sent'; newGameAt = s.ms;
      rep('newgame-call', { tag: TOKEN, nonce: NONCE, via: 'SceneManager._scene.commandNewGame()', scene: s.scene, ms: s.ms, tokHash: s.tokHash, receipt: s.receipt });
      try { SceneManager._scene.commandNewGame(); } catch (e) { rep('newgame-error', { nonce: NONCE, m: String(e) }); }
    }
    if (phase === 'newgame-sent' && s.scene && s.scene !== 'Scene_Title') { phase = 'in-' + s.scene; rep('scene-changed', { tag: TOKEN, nonce: NONCE, ms: s.ms, tokHash: s.tokHash, scene: s.scene, mapId: s.mapId, px: s.px, py: s.py }); }
    if (phase !== 'done' && newGameAt && s.ms - newGameAt > 60000) { phase = 'done'; rep('natural-end', s); }
  }, 250);
})();
