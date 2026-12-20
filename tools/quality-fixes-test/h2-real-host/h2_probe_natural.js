(function () {
  var REPORT = 'http://127.0.0.1:18990/log';
  function rep(ev, data) { try { (new Image()).src = REPORT + '?ev=' + encodeURIComponent(ev) + '&d=' + encodeURIComponent(JSON.stringify(data || {})); } catch (e) { } }
  window.addEventListener('error', function (e) { rep('window-error', { m: String(e.message), src: String(e.filename || '').slice(-60), line: e.lineno }); });
  window.addEventListener('unhandledrejection', function (e) { rep('unhandled-rejection', { m: String(e.reason).slice(0, 200) }); });
  var origErr = console.error; console.error = function () { try { rep('console-error', { m: Array.prototype.slice.call(arguments).map(String).join(' ').slice(0, 240) }); } catch (e) { } return origErr.apply(console, arguments); };
  var tick = 0, t0 = Date.now(), phase = 'wait-ready', newGameSentAt = 0, lastText = null, lastMsgAll = null, lastSnapStats = '';
  function wm() { try { return window.Window_Message && Window_Message.prototype; } catch (e) { return null; } }
  function state() {
    var sc = window.SceneManager && SceneManager._scene;
    var scene = sc && sc.constructor && sc.constructor.name || null;
    var map = window.$gameMap;
    var msg = window.$gameMessage;
    var w = sc && sc._messageWindow;
    var ts = w && w._textState;
    var o = { ms: Date.now() - t0, phase: phase, scene: scene, mapId: (map && typeof map.mapId === 'function') ? map.mapId() : null,
      px: window.$gamePlayer && $gamePlayer.x, py: window.$gamePlayer && $gamePlayer.y,
      interpreterRunning: !!(map && map._interpreter && map._interpreter.isRunning && map._interpreter.isRunning()),
      msgAll: (msg && typeof msg.allText === 'function') ? String(msg.allText() || '').slice(0, 180) : null,
      msgWindow: !!w, msgWinText: ts ? String(ts.text || '').slice(0, 180) : null, msgWinOpen: w ? (typeof w.openness === 'number' ? w.openness : null) : null,
      msgWinVisible: w ? !!w.visible : null, h2: typeof window.__gtboxH2, enabled: window.__gtboxH2 ? window.__gtboxH2.enabled : null,
      wrapped: !!(wm() && wm().startMessage && wm().startMessage.__h2Wrapped), receipt: null, tokHash: null, stats: null };
    try { var r = window.__gtboxH2LastReceipt; o.receipt = r ? { ok: r.ok, enabled: r.enabled, wrapped: r.wrapped, error: r.error || '' } : null; } catch (e) { }
    try {
      if (window.__gtboxH2) {
        var st = window.__gtboxH2.stats();
        o.stats = { looked: st.looked, queued: st.queued, requestsSent: st.requestsSent, responsesOk: st.responsesOk, applied: st.applied, restarts: st.restarts, failures: st.failures, cacheHits: st.cacheHits, staleResponses: st.staleResponses, authFailed: st.authFailed, lastError: st.lastError, requestsInFlight: st.requestsInFlight, providerTokens: st.providerTokens, blockedBudget: st.blockedBudget, blockedQueue: st.blockedQueue, blockedLength: st.blockedLength, blockedPattern: st.blockedPattern, blockedNoState: st.blockedNoState, clientBudgetExhausted: st.clientBudgetExhausted, serverBudgetExhausted: st.serverBudgetExhausted, dedupeHits: st.dedupeHits, charsSent: st.charsSent };
      }
    } catch (e) { o.statsErr = String(e).slice(0, 80); }
    return o;
  }
  var timer = setInterval(function () {
    tick++;
    var s = state();
    if (tick === 1 || tick % 4 === 0) rep('snap', s);
    if (s.msgWinText !== null && (s.msgWinText !== lastText)) { lastText = s.msgWinText; rep('msgwin-text', { ms: s.ms, scene: s.scene, mapId: s.mapId, msgWinText: s.msgWinText, msgAll: s.msgAll, stats: s.stats }); }
    if (s.msgAll !== null && s.msgAll !== lastMsgAll) { lastMsgAll = s.msgAll; rep('gamemessage-text', { ms: s.ms, scene: s.scene, mapId: s.mapId, msgAll: s.msgAll, msgWinText: s.msgWinText, stats: s.stats }); }
    if (phase === 'wait-ready' && s.h2 === 'object' && s.enabled === true && s.wrapped === true && s.scene === 'Scene_Title') {
      phase = 'newgame-sent'; newGameSentAt = s.ms;
      rep('newgame-call', { via: 'SceneManager._scene.commandNewGame()', scene: s.scene, ms: s.ms, receipt: s.receipt, stats: s.stats });
      try { SceneManager._scene.commandNewGame(); } catch (e) { rep('newgame-error', { m: String(e), stack: String(e && e.stack || '').slice(0, 300) }); }
    }
    if (phase === 'newgame-sent' && s.scene && s.scene !== 'Scene_Title') { phase = 'in-' + s.scene; rep('scene-changed', { ms: s.ms, scene: s.scene, mapId: s.mapId, px: s.px, py: s.py }); }
    if (phase !== 'done' && phase !== 'wait-ready' && phase !== 'newgame-sent' && newGameSentAt && s.ms - newGameSentAt > 45000) { phase = 'done'; rep('natural-end', s); }
  }, 250);
})();
