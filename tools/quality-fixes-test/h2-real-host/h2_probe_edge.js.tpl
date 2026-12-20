(function () {
  var TAG = '__PROBE_TAG__';
  var NONCE = Math.random().toString(36).slice(2, 8) + '-' + Date.now().toString(36).slice(-4);
  var REPORT = 'http://127.0.0.1:18990/log';
  var CMDURL = 'http://127.0.0.1:18990/cmd';
  var EP = 'http://127.0.0.1:18971/h2/translate';
  function rep(ev, data) { try { (new Image()).src = REPORT + '?ev=' + encodeURIComponent(ev) + '&d=' + encodeURIComponent(JSON.stringify(data || {})); } catch (e) { } }
  window.addEventListener('error', function (e) { rep('window-error', { tag: TAG, nonce: NONCE, m: String(e.message), src: String(e.filename || '').slice(-60), line: e.lineno }); });
  window.addEventListener('unhandledrejection', function (e) { rep('unhandled-rejection', { tag: TAG, nonce: NONCE, m: String(e.reason).slice(0, 200) }); });
  var origErr = console.error; console.error = function () { try { rep('console-error', { tag: TAG, nonce: NONCE, m: Array.prototype.slice.call(arguments).map(String).join(' ').slice(0, 240) }); } catch (e) { } return origErr.apply(console, arguments); };
  function fnv(s) { var h = 0x811c9dc5; for (var i = 0; i < s.length; i++) { h ^= s.charCodeAt(i); h = Math.imul(h, 0x01000193) >>> 0; } return ('00000000' + h.toString(16)).slice(-8); }
  function tokenOf() { try { return (window.__gtboxH2 && window.__gtboxH2.cfg && window.__gtboxH2.cfg.token) || null; } catch (e) { return null; } }
  function tokHashOf() { var t = tokenOf(); return t ? fnv(t) : null; }
  function wm() { try { return window.Window_Message && Window_Message.prototype; } catch (e) { return null; } }
  var tick = 0, t0 = Date.now(), phase = 'wait-ready', newGameCount = 0, lastMsgText = null, lastMsgAll = null, lastH2Sig = '', lastCmdNonce = '', cmdBusy = false, autoStarted = false, burstRunning = false, oldChecked = false, readyAt = 0;
  function statsFull() {
    try {
      if (!window.__gtboxH2) return null; var st = window.__gtboxH2.stats();
      return { looked: st.looked, queued: st.queued, requestsSent: st.requestsSent, responsesOk: st.responsesOk, applied: st.applied, restarts: st.restarts, failures: st.failures, cacheHits: st.cacheHits, staleResponses: st.staleResponses, authFailed: st.authFailed, lastError: st.lastError, requestsInFlight: st.requestsInFlight, providerTokens: st.providerTokens, blockedBudget: st.blockedBudget, blockedQueue: st.blockedQueue, blockedLength: st.blockedLength, blockedPattern: st.blockedPattern, blockedNoState: st.blockedNoState, clientBudgetExhausted: st.clientBudgetExhausted, serverBudgetExhausted: st.serverBudgetExhausted, dedupeHits: st.dedupeHits, charsSent: st.charsSent, enabled: st.enabled, wrapped: st.wrapped, failedDedupe: st.failedDedupe };
    } catch (e) { return { err: String(e).slice(0, 80) }; }
  }
  function state() {
    var sc = window.SceneManager && SceneManager._scene; var map = window.$gameMap; var msg = window.$gameMessage; var w = sc && (sc._messageWindow || sc._nameWindow); var ts = w && w._textState;
    var o = { tag: TAG, nonce: NONCE, ms: Date.now() - t0, phase: phase, scene: sc && sc.constructor && sc.constructor.name || null, mapId: (map && typeof map.mapId === 'function') ? map.mapId() : null,
      px: window.$gamePlayer && $gamePlayer.x, py: window.$gamePlayer && $gamePlayer.y, interpreterRunning: !!(map && map._interpreter && map._interpreter.isRunning && map._interpreter.isRunning()),
      msgAll: (msg && typeof msg.allText === 'function') ? String(msg.allText() || '').slice(0, 180) : null, msgWindow: !!w, msgWinText: ts ? String(ts.text || '').slice(0, 180) : null,
      msgWinOpen: w ? (typeof w.openness === 'number' ? w.openness : null) : null, h2: typeof window.__gtboxH2, enabled: window.__gtboxH2 ? window.__gtboxH2.enabled : null,
      wrapped: !!(wm() && wm().startMessage && wm().startMessage.__h2Wrapped), receipt: null, tokHash: tokHashOf(), stats: statsFull() };
    try { var r = window.__gtboxH2LastReceipt; o.receipt = r ? { ok: r.ok, enabled: r.enabled, wrapped: r.wrapped, error: r.error || '' } : null; } catch (e) { }
    return o;
  }
  function checkReloadOldToken() {
    if (oldChecked) return; var tk = tokenOf(); if (!tk) return; oldChecked = true;
    var old = (window.name && window.name.indexOf('h2old:') === 0) ? window.name.slice(6) : '';
    var curHash = fnv(tk);
    if (old && old !== tk) {
      rep('reload-old-token-send', { tag: TAG, nonce: NONCE, oldHash: fnv(old), newHash: curHash });
      fetch(EP, { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-GTBox-H2-Token': old }, body: JSON.stringify({ v: 1, text: '再読み込み後の旧トークン確認文です。' }) })
        .then(function (r) { return r.text().then(function (t) { rep('reload-old-token-result', { tag: TAG, nonce: NONCE, oldHash: fnv(old), newHash: curHash, status: r.status, body: String(t).slice(0, 160) }); }); })
        .catch(function (e) { rep('reload-old-token-result', { tag: TAG, nonce: NONCE, oldHash: fnv(old), newHash: curHash, status: 0, error: String(e && e.message || e).slice(0, 90) }); });
    } else { rep('reload-token-seen', { tag: TAG, nonce: NONCE, tokHash: curHash, hadOld: !!old, sameAsOld: old === tk }); }
    try { window.name = 'h2old:' + tk; } catch (e) { }
  }
  function pollCmd() {
    if (cmdBusy) return; cmdBusy = true;
    fetch(CMDURL + '?tok=' + encodeURIComponent(tokHashOf() || 'none') + '&nonce=' + NONCE, { cache: 'no-store' }).then(function (r) { return r.json(); }).then(function (c) {
      cmdBusy = false;
      if (!c || !c.action || c.nonce === lastCmdNonce) return;
      lastCmdNonce = c.nonce; rep('cmd-received', { tag: TAG, nonce: NONCE, nonceCmd: c.nonce, action: c.action });
      try { execute(c); } catch (e) { rep('cmd-error', { tag: TAG, nonce: NONCE, nonceCmd: c.nonce, action: c.action, m: String(e), stack: String(e && e.stack || '').slice(0, 300) }); }
    }).catch(function (e) { cmdBusy = false; rep('cmd-poll-error', { tag: TAG, nonce: NONCE, m: String(e && e.message || e).slice(0, 80) }); });
  }
  function msgWin() { var sc = SceneManager._scene; return sc && (sc._messageWindow || sc._nameWindow); }
  function burst(c) {
    if (burstRunning) { rep('burst-busy', { tag: TAG, nonce: NONCE, nonceCmd: c.nonce }); return; }
    burstRunning = true; var texts = c.texts || []; var idx = 0, results = [];
    rep('burst-start', { tag: TAG, nonce: NONCE, nonceCmd: c.nonce, count: texts.length, tokHash: tokHashOf(), stats: statsFull() });
    function next() {
      if (idx >= texts.length) { burstRunning = false; rep('burst-end', { tag: TAG, nonce: NONCE, nonceCmd: c.nonce, count: texts.length, results: results, stats: statsFull() }); return; }
      var text = texts[idx]; idx++;
      var w = msgWin(); if (!w) { results.push({ idx: idx, text: text, error: 'no-engine-message-window', scene: SceneManager._scene && SceneManager._scene.constructor.name }); burstRunning = false; rep('burst-end', { tag: TAG, nonce: NONCE, nonceCmd: c.nonce, results: results, stats: statsFull() }); return; }
      var before = statsFull() || {};
      $gameMessage.clear(); $gameMessage.add(text);
      var startedAt = Date.now();
      try { w.startMessage(); } catch (e) { results.push({ idx: idx, text: text, error: String(e) }); burstRunning = false; rep('burst-end', { tag: TAG, nonce: NONCE, nonceCmd: c.nonce, results: results, stats: statsFull() }); return; }
      var immediate = w._textState ? String(w._textState.text || '') : null;
      var beforeSent = before.requestsSent || 0, beforeOk = before.responsesOk || 0, beforeFail = before.failures || 0, beforeApplied = before.applied || 0, beforeCache = before.cacheHits || 0, beforeBlocked = before.blockedBudget || 0;
      var waited = 0;
      var p = setInterval(function () {
        waited += 60; var st = statsFull() || {};
        var responded = ((st.responsesOk || 0) + (st.failures || 0)) > (beforeOk + beforeFail);
        var cacheHit = (st.cacheHits || 0) > beforeCache;
        var blockedNow = (st.blockedBudget || 0) > beforeBlocked || (st.serverBudgetExhausted && !before.serverBudgetExhausted) || (st.clientBudgetExhausted && !before.clientBudgetExhausted);
        if (responded || cacheHit || blockedNow || waited >= 5000) {
          clearInterval(p);
          setTimeout(function () {
            var st2 = statsFull() || {}; var cur = w._textState ? String(w._textState.text || '') : null;
            var cachedVal = null; try { cachedVal = window.__gtboxH2 ? window.__gtboxH2.cached(text) : null; } catch (e) { }
            var item = { idx: idx, text: text, immediateText: immediate, afterText: cur, cache: cachedVal, waitedMs: waited, timedOut: !(responded || cacheHit || blockedNow),
              before: { sent: beforeSent, ok: beforeOk, applied: beforeApplied, cache: beforeCache, blocked: beforeBlocked, charsSent: before.charsSent },
              after: { sent: st2.requestsSent, ok: st2.responsesOk, applied: st2.applied, cache: st2.cacheHits, blocked: st2.blockedBudget, failures: st2.failures, authFailed: st2.authFailed, serverBudgetExhausted: st2.serverBudgetExhausted, clientBudgetExhausted: st2.clientBudgetExhausted, lastError: st2.lastError, providerTokens: st2.providerTokens, charsSent: st2.charsSent } };
            results.push(item); rep('burst-item', { tag: TAG, nonce: NONCE, nonceCmd: c.nonce, item: item });
            setTimeout(next, c.gapMs || 40);
          }, c.settleMs || 80);
        }
      }, 60);
    }
    next();
  }
  function execute(c) {
    if (c.action === 'state') { rep('cmd-result', { tag: TAG, nonce: NONCE, action: 'state', nonceCmd: c.nonce, state: state() }); return; }
    if (c.action === 'title') {
      rep('title-requested', { tag: TAG, nonce: NONCE, nonceCmd: c.nonce, tokHash: tokHashOf(), beforeScene: state().scene, stats: statsFull() });
      phase = 'wait-ready'; autoStarted = false;
      try { SceneManager.goto(Scene_Title); } catch (e) { rep('title-error', { tag: TAG, nonce: NONCE, m: String(e) }); }
      return;
    }
    if (c.action === 'reload') {
      var tk = tokenOf(); if (tk) { try { window.name = 'h2old:' + tk; } catch (e) { } }
      rep('reload-requested', { tag: TAG, nonce: NONCE, nonceCmd: c.nonce, tokHash: tokHashOf(), beforeScene: state().scene });
      setTimeout(function () { location.reload(); }, 150); return;
    }
    if (c.action === 'burst') { burst(c); return; }
    if (c.action === 'trigger') {
      var w = msgWin(); if (!w) { rep('cmd-result', { tag: TAG, nonce: NONCE, nonceCmd: c.nonce, error: 'no-engine-message-window' }); return; }
      $gameMessage.clear(); $gameMessage.add(c.text || '古い門は内側から施錠されている。'); w.startMessage(); return;
    }
  }
  var timer = setInterval(function () {
    tick++;
    var s = state();
    if (tick === 1 || tick % 8 === 0) rep('snap', s);
    if (tick % 3 === 0) pollCmd();
    checkReloadOldToken();
    if (s.msgWinText !== null && s.msgWinText !== lastMsgText) { lastMsgText = s.msgWinText; rep('msgwin-text', { tag: TAG, nonce: NONCE, ms: s.ms, phase: phase, scene: s.scene, mapId: s.mapId, msgWinText: s.msgWinText, msgAll: s.msgAll, tokHash: s.tokHash, stats: s.stats }); }
    if (s.msgAll !== null && s.msgAll !== lastMsgAll) { lastMsgAll = s.msgAll; rep('gamemessage-text', { tag: TAG, nonce: NONCE, ms: s.ms, scene: s.scene, msgAll: s.msgAll, msgWinText: s.msgWinText }); }
    var hsig = s.h2 + '|' + s.enabled + '|' + s.wrapped + '|' + s.tokHash + '|' + (s.receipt ? JSON.stringify(s.receipt) : '');
    if (hsig !== lastH2Sig) { lastH2Sig = hsig; rep('h2-change', { tag: TAG, nonce: NONCE, ms: s.ms, h2: s.h2, enabled: s.enabled, wrapped: s.wrapped, tokHash: s.tokHash, receipt: s.receipt, stats: s.stats, scene: s.scene }); }
    if (!autoStarted && !burstRunning && s.h2 === 'object' && s.enabled === true && s.wrapped === true && s.scene === 'Scene_Title') {
      autoStarted = true; phase = 'newgame-sent'; newGameCount++;
      rep('newgame-call', { tag: TAG, nonce: NONCE, count: newGameCount, via: 'SceneManager._scene.commandNewGame()', scene: s.scene, ms: s.ms, tokHash: s.tokHash, receipt: s.receipt });
      try { SceneManager._scene.commandNewGame(); } catch (e) { rep('newgame-error', { nonce: NONCE, m: String(e) }); }
    }
    if (phase === 'newgame-sent' && s.scene && s.scene !== 'Scene_Title') { phase = 'in-' + s.scene; rep('scene-changed', { tag: TAG, nonce: NONCE, ms: s.ms, tokHash: s.tokHash, scene: s.scene, mapId: s.mapId, px: s.px, py: s.py }); }
  }, 250);
})();
