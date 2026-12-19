/* harness.js —— 在真实 Chromium(Edge headless) 中跑 H2 实时补译 PoC 场景。
 * 由 run_harness.py 用 CDP 调起 window.__runH2Tests()；mock 服务统计由 Python 侧交叉核对。
 */
(function () {
  'use strict';
  const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
  const BOOT = window.__H2_BOOT__;
  const TR = 'http://127.0.0.1:' + BOOT.trPort;
  const ENDPOINT = TR + '/h2/translate';

  async function waitFor(fn, timeoutMs, label) {
    const start = Date.now();
    while (Date.now() - start < timeoutMs) {
      let v = false;
      try { v = fn(); } catch (e) { v = false; }
      if (v) return { ok: true, elapsed: Date.now() - start };
      await sleep(15);
    }
    return { ok: false, elapsed: Date.now() - start, label };
  }

  async function mockControl(obj) {
    try {
      const r = await fetch(TR + '/mock/control', {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(obj || {}), cache: 'no-store'
      });
      return await r.json().catch(() => null);
    } catch (e) { return { error: String(e && e.message || e) }; }
  }
  async function mockStats() {
    const r = await fetch(TR + '/mock/stats', { cache: 'no-store' });
    return await r.json();
  }
  function snapMock() {
    return mockStats().then((s) => ({
      requests: s.requests.length, providerCalls: s.providerCalls, cacheHits: s.cacheHits,
      tokensBilled: s.tokensBilled, blockedBudget: s.blockedBudget,
      authFailures: s.authFailures, originRejects: s.originRejects, preflights: s.preflights,
      lastText: s.requests.length ? (s.requests[s.requests.length - 1].text || null) : null
    }));
  }

  function baseConfig() {
    return {
      enabled: true, autoInstall: false, endpoint: ENDPOINT, token: BOOT.token,
      timeoutMs: 1500, minSourceChars: 2, maxSourceChars: 300,
      maxRequestsPerSession: 30, maxCharsPerSession: 10000, minIntervalMs: 20,
      maxInFlight: 1, maxQueue: 4, failureCooldownMs: 60000,
      sourcePattern: '[A-Za-z]{2,}', wrap: true, abortStale: true
    };
  }
  function installH2(overrides) {
    return window.__gtboxH2Install(Object.assign(baseConfig(), overrides || {}));
  }
  function h2stats() {
    if (!window.__gtboxH2) return null;
    try { return JSON.parse(JSON.stringify(window.__gtboxH2.stats())); } catch (e) { return null; }
  }
  function setLine(text) { window.__h2SetMessage(text); }
  function start(win, text) { setLine(text); win.startMessage(); }
  function pump(win, frames) {
    let n = 0;
    while (win._textState && n < frames) { win.updateMessage(); n++; }
    return n;
  }
  function finishTyping(win, maxFrames) {
    let n = 0;
    while (win._textState && n < (maxFrames || 2000)) { win.updateMessage(); n++; }
    return n;
  }

  window.__runH2Tests = async function () {
    const checks = [];
    const snaps = {};
    function check(id, cond, detail) {
      const pass = !!cond;
      checks.push({ id: id, pass: pass, detail: detail === undefined ? '' : detail });
      if (!pass) console.log('FAIL ' + id + ' ' + JSON.stringify(detail === undefined ? '' : detail));
      return pass;
    }
    let win = null;
    try {
      // ---------- 0. 引擎 + 真实 RuntimeInjection（从 HEAD 模板逐字提取） ----------
      const engineInfo = await window.__h2SetupEngine(BOOT.engine);
      check('engine.loaded', !!window.Window_Message && !!window.Window_Base, engineInfo);
      window.__gtboxDictData = { 'Welcome to the village.': '欢迎来到村庄。' };
      window.__gtboxRawData = { 'Welcome to the village.': '欢迎来到村庄。' };
      const riCode = await (await fetch('/runtime_injection.js', { cache: 'no-store' })).text();
      let riReply = null;
      try { riReply = (0, eval)(riCode); } catch (e) { riReply = 'EVAL_ERROR:' + String(e && e.message || e); }
      const gt = window.__gtbox;
      const st0 = window.__gtboxStats ? JSON.parse(window.__gtboxStats()) : null;
      check('runtimeInjection.installed', riReply === 'ok' && !!gt && gt.installed === true && st0 && st0.installed === true,
        { reply: riReply, stats: st0 });
      check('runtimeInjection.enginePatched', !!(window.Window_Message && window.Window_Message.__gtboxMsgPatched) && !!(gt && gt.enginePatched),
        { messageWrapped: !!(window.Window_Message && window.Window_Message.__gtboxMsgPatched), statsEnginePatched: gt && gt.enginePatched });
      win = window.__h2CreateWindow();
      check('engine.window', !!win && typeof win.startMessage === 'function' && typeof win.updateMessage === 'function', engineInfo);

      // ---------- 1. H2 脚本（library 模式）默认不安装：零行为 ----------
      const h2Code = await (await fetch('/h2_bridge.js', { cache: 'no-store' })).text();
      let h2Reply = null;
      try { h2Reply = (0, eval)(h2Code); } catch (e) { h2Reply = 'EVAL_ERROR:' + String(e && e.message || e); }
      const libReceipt = window.__gtboxH2LastReceipt;
      check('h2.library.boot.noop', libReceipt && libReceipt.enabled === false && !libReceipt.wrapped &&
        (libReceipt.library === true || libReceipt.ok === true) && typeof window.__gtboxH2Install === 'function',
        { reply: String(h2Reply).slice(0, 160), receipt: libReceipt });
      check('h2.library.zero-behavior', window.__gtboxH2 === undefined && !window.Window_Message.prototype.startMessage.__h2Wrapped, null);

      // T1: 安装但 enabled=false → 无包装/无请求/原样显示
      await mockControl({ reset: true, clearCache: true, latencyMs: 0, providerCallBudget: 1000000 });
      const offReceipt = installH2({ enabled: false });
      check('T1.off.install.receipt', offReceipt.ok === true && offReceipt.enabled === false && offReceipt.wrapped === false, offReceipt);
      check('T1.off.no.api.no.wrap', window.__gtboxH2 === undefined && !window.Window_Message.prototype.startMessage.__h2Wrapped, null);
      let m0 = await snapMock();
      start(win, 'Where did everyone go?');
      finishTyping(win);
      let m1 = await snapMock();
      check('T1.off.displays.original', win._drawn === 'Where did everyone go?', win._drawn);
      check('T1.off.zero.network', m1.requests === m0.requests && m0.requests === 0, { before: m0.requests, after: m1.requests });

      // ---------- T2. H2 开启：字典未命中 → 原文先同步显示 → 本机 mock 返回 → 自动回填重绘 ----------
      const onReceipt = installH2({});
      check('T2.on.receipt', onReceipt.ok === true && onReceipt.enabled === true && onReceipt.wrapped === true, onReceipt);
      check('T2.on.wrapped', !!window.Window_Message.prototype.startMessage.__h2Wrapped && !!window.__gtboxH2 && window.__gtboxH2.enabled === true, null);
      await mockControl({ reset: true, clearCache: true, latencyMs: 200, providerCallBudget: 1000000 });
      const MISS1 = 'The old gate is locked from the inside.';
      start(win, MISS1);
      const syncState = { text: win._textState && win._textState.text, h2: h2stats(), gtHits: window.__gtbox.messageHits || 0 };
      check('T2.miss.sync.original-first', syncState.text === MISS1 && syncState.h2 && syncState.h2.requestsSent === 1 && syncState.h2.restarts === 0 && syncState.gtHits === 0,
        { text: syncState.text, requestsSent: syncState.h2 && syncState.h2.requestsSent, gtHits: syncState.gtHits });
      pump(win, 3);
      const partialEnglish = win._drawn;
      check('T2.miss.typing.english.visible.while.pending', partialEnglish.length > 0 && MISS1.indexOf(partialEnglish) === 0, partialEnglish);
      const waited = await waitFor(() => { const s = h2stats(); return s && s.restarts >= 1; }, 3500, 'restart');
      check('T2.miss.response.restart', waited.ok === true, waited);
      const afterRestartState = win._textState && win._textState.text;
      check('T2.miss.restart.state.translated', typeof afterRestartState === 'string' && afterRestartState.indexOf('这扇旧门从里面锁上了。') >= 0, afterRestartState);
      pump(win, 500);
      let st2 = h2stats();
      m1 = await snapMock();
      check('T2.miss.final.drawn.chinese', win._drawn === '这扇旧门从里面锁上了。', win._drawn);
      check('T2.miss.stats', st2.requestsSent === 1 && st2.responsesOk === 1 && st2.restarts === 1 && st2.failures === 0 && st2.staleResponses === 0,
        { requestsSent: st2.requestsSent, responsesOk: st2.responsesOk, restarts: st2.restarts, applied: st2.applied, cacheHits: st2.cacheHits });
      check('T2.miss.mock.single.provider.call', m1.requests === 1 && m1.providerCalls === 1 && m1.preflights >= 1 && m1.lastText === MISS1,
        { mock: m1, stats: { cacheHits: st2.cacheHits, serverCacheHits: st2.serverCacheHits, providerTokens: st2.providerTokens } });
      snaps.t2 = { drawn: win._drawn, h2: st2, mock: m1 };

      // T2b: 打字已结束(_textState 被置空)后译文才到 → 仍识别为当前消息并重绘
      await mockControl({ latencyMs: 60 });
      const MISS2 = 'A soft breeze passes through the quiet village.';
      start(win, MISS2);
      finishTyping(win);
      const finishedEnglish = win._drawn;
      const w2b = await waitFor(() => { const s = h2stats(); return s && s.restarts >= 2; }, 2500, 'restart-after-typing');
      pump(win, 500);
      check('T2b.typing-done-then-restart', w2b.ok && finishedEnglish === MISS2 && win._drawn === '微风拂过宁静的村庄。',
        { finishedEnglish: finishedEnglish, final: win._drawn });

      // ---------- T3. 同一原文再次出现：会话缓存命中，首帧即中文、零 HTTP、零额外计费 ----------
      await mockControl({ latencyMs: 0 });
      m0 = await snapMock();
      const st3a = h2stats();
      start(win, MISS1);
      const cachedSyncText = win._textState && win._textState.text;
      pump(win, 500);
      m1 = await snapMock();
      const st3b = h2stats();
      check('T3.cache.first-frame-chinese', typeof cachedSyncText === 'string' && cachedSyncText.indexOf('这扇旧门从里面锁上了。') >= 0, cachedSyncText);
      check('T3.cache.final-chinese', win._drawn === '这扇旧门从里面锁上了。', win._drawn);
      check('T3.cache.no-http-no-billing', m1.requests === m0.requests && m1.providerCalls === m0.providerCalls && st3b.requestsSent === st3a.requestsSent && st3b.cacheHits === st3a.cacheHits + 1,
        { mockBefore: m0.requests, mockAfter: m1.requests, requestsSent: st3b.requestsSent, cacheHitsBefore: st3a.cacheHits, cacheHitsAfter: st3b.cacheHits });

      // ---------- T4. 预翻字典命中：仍是原逻辑，H2 不请求、不重复改写 ----------
      m0 = await snapMock();
      const st4a = h2stats();
      const gtHitsBefore = window.__gtbox.messageHits || 0;
      start(win, 'Welcome to the village.');
      pump(win, 500);
      m1 = await snapMock();
      const st4b = h2stats();
      check('T4.dict.chinese-original-path', win._drawn === '欢迎来到村庄。', win._drawn);
      check('T4.dict.messageHits.incremented', (window.__gtbox.messageHits || 0) === gtHitsBefore + 1,
        { before: gtHitsBefore, after: window.__gtbox.messageHits || 0 });
      check('T4.dict.no.h2.request.or.override', m1.requests === m0.requests && m1.providerCalls === m0.providerCalls && st4b.requestsSent === st4a.requestsSent &&
        st4b.cacheHits === st4a.cacheHits && st4b.applied === st4a.applied,
        { requestsSent: st4b.requestsSent, cacheHits: st4b.cacheHits, applied: st4b.applied });

      // ---------- T5. H2 运行时开关：关→零行为；再开→恢复 ----------
      const offRet = window.__gtboxH2.setEnabled(false);
      check('T5.runtime-off.no.wrap', offRet === false && !window.Window_Message.prototype.startMessage.__h2Wrapped && h2stats().enabled === false, null);
      m0 = await snapMock();
      const st5a = h2stats();
      start(win, 'Where did everyone go?');
      finishTyping(win);
      m1 = await snapMock();
      const st5b = h2stats();
      check('T5.runtime-off.zero-behavior', win._drawn === 'Where did everyone go?' && m1.requests === m0.requests && st5b.requestsSent === st5a.requestsSent,
        { drawn: win._drawn, requestsBefore: m0.requests, requestsAfter: m1.requests });
      const onRet = window.__gtboxH2.setEnabled(true);
      start(win, 'Where did everyone go?');
      const w5 = await waitFor(() => { const s = h2stats(); return s && s.requestsSent === st5a.requestsSent + 1 && s.restarts >= 3; }, 2500, 're-enable');
      pump(win, 500);
      m1 = await snapMock();
      check('T5.runtime-on.works', onRet === true && w5.ok === true && win._drawn === '大家都去哪儿了？' && m1.requests === m0.requests + 1,
        { onRet: onRet, drawn: win._drawn, mockRequests: m1.requests, wait: w5 });

      // ---------- T5b. 与现有总开关 __gtboxSetEnabled(false) 的交互（集成注意点） ----------
      m0 = await snapMock();
      window.__gtboxSetEnabled(false);
      await sleep(40);
      const wrapAfterGtOff = !!(window.Window_Message.prototype.startMessage && window.Window_Message.prototype.startMessage.__h2Wrapped);
      start(win, 'The lantern flickers twice, then dies.');
      finishTyping(win);
      m1 = await snapMock();
      check('T5b.gtbox-off.zero-request', wrapAfterGtOff === false && win._drawn === 'The lantern flickers twice, then dies.' && m1.requests === m0.requests,
        { wrapAfterGtOff: wrapAfterGtOff, drawn: win._drawn, mockRequests: m1.requests });
      window.__gtboxSetEnabled(true);
      await sleep(40);
      const wrapAfterGtOn = !!(window.Window_Message.prototype.startMessage && window.Window_Message.prototype.startMessage.__h2Wrapped);
      // 记录发现：现有 unpatchEngine 会把原型换回原始 startMessage；GTBox 再开只重挂自己的补丁，H2 外层已丢，需宿主重装 H2
      snaps.t5b = { wrapAfterGtOff: wrapAfterGtOff, wrapAfterGtOn: wrapAfterGtOn,
        note: 'existing __gtboxSetEnabled(false) restores original startMessage; re-enable does not reinstall H2 outer wrapper (host must re-install H2)' };
      // 显式重装 H2 后应恢复
      const reinstall = installH2({});
      start(win, 'The lantern flickers twice, then dies.');
      const w5b = await waitFor(() => { const s = h2stats(); return s && s.restarts >= 1; }, 2500, 'after-gtbox-reenable-reinstall');
      pump(win, 500);
      check('T5b.reinstall-h2.restores', reinstall.ok && reinstall.wrapped && w5b.ok && win._drawn === '提灯闪了两下，然后熄灭了。',
        { reinstall: reinstall, drawn: win._drawn });

      // ---------- T6. 客户端会话预算耗尽：新原文不发请求，原文保留；缓存命中仍可用 ----------
      await mockControl({ reset: true, clearCache: true, latencyMs: 0, providerCallBudget: 1000000 });
      installH2({ maxRequestsPerSession: 1, maxCharsPerSession: 100000, minIntervalMs: 10, timeoutMs: 1500 });
      const B1 = 'Fresh line one for budget.';
      start(win, B1);
      const w6 = await waitFor(() => { const s = h2stats(); return s && s.responsesOk >= 1 && s.restarts >= 1; }, 2500, 'budget-first');
      pump(win, 500);
      const firstDrawn = win._drawn;
      m0 = await snapMock();
      const st6a = h2stats();
      const B2 = 'Fresh line two must be blocked.';
      start(win, B2);
      finishTyping(win);
      m1 = await snapMock();
      const st6b = h2stats();
      check('T6.client-budget.first-ok', w6.ok && firstDrawn.indexOf('【机翻】') >= 0 && m0.providerCalls === 1,
        { firstDrawn: firstDrawn, providerCalls: m0.providerCalls });
      check('T6.client-budget.second-blocked-no-request', win._drawn === B2 && st6b.blockedBudget === 1 && st6b.clientBudgetExhausted === true &&
        st6b.requestsSent === st6a.requestsSent && m1.requests === m0.requests,
        { drawn: win._drawn, blockedBudget: st6b.blockedBudget, requestsSent: st6b.requestsSent, mockRequests: m1.requests });
      // 预算耗尽后缓存命中仍展示且不发请求
      start(win, B1);
      const cachedFirst = win._textState && win._textState.text;
      pump(win, 500);
      m1 = await snapMock();
      const st6c = h2stats();
      check('T6.client-budget.cache-still-served', typeof cachedFirst === 'string' && cachedFirst.indexOf('【机翻】') >= 0 && m1.requests === m0.requests && st6c.cacheHits >= st6b.cacheHits + 1,
        { text: cachedFirst, cacheHits: st6c.cacheHits });

      // ---------- T7. 服务端缓存命中（跨页面会话/重装桥后）：返回 cached:true、usage=0、不计费 ----------
      // 先“预热”一次正常请求，让 mock 服务端缓存写入；随后只清统计不清缓存，再作为新页面会话重装 H2 桥。
      await mockControl({ reset: true, clearCache: true, latencyMs: 0, providerCallBudget: 1000000 });
      installH2({});
      start(win, 'A soft breeze passes through the quiet village.');
      const w7warm = await waitFor(() => { const s = h2stats(); return s && s.responsesOk >= 1 && s.restarts >= 1; }, 2500, 'server-cache-warm');
      pump(win, 500);
      const warmMock = await snapMock();
      await mockControl({ reset: true, clearCache: false, latencyMs: 0, providerCallBudget: 1000000 });
      const before7 = await snapMock();
      installH2({});
      check('T7.fresh-session-cache-empty', window.__gtboxH2.cacheSize() === 0, window.__gtboxH2.cacheSize());
      start(win, 'A soft breeze passes through the quiet village.');
      const w7 = await waitFor(() => { const s = h2stats(); return s && s.responsesOk >= 1 && s.restarts >= 1; }, 2500, 'server-cache');
      pump(win, 500);
      m1 = await snapMock();
      const st7 = h2stats();
      check('T7.server-cache-hit-not-billed', w7warm.ok && w7.ok && win._drawn === '微风拂过宁静的村庄。' && st7.serverCacheHits === 1 && st7.providerTokens === 0 &&
        m1.providerCalls === 0 && m1.cacheHits === 1 && m1.tokensBilled === 0 && m1.requests === 1,
        { drawn: win._drawn, warmMock: warmMock, h2: { serverCacheHits: st7.serverCacheHits, providerTokens: st7.providerTokens, responsesOk: st7.responsesOk }, mock: m1, before7: before7 });

      // ---------- T8. 服务端预算拒绝(429 budget_exhausted)：保留原文，后续不再发请求 ----------
      await mockControl({ reset: true, clearCache: true, latencyMs: 0, providerCallBudget: 1 });
      installH2({});
      const S1 = 'Server budget first line.';
      start(win, S1);
      const w8a = await waitFor(() => { const s = h2stats(); return s && s.responsesOk >= 1 && s.restarts >= 1; }, 2500, 'server-budget-first');
      pump(win, 500);
      const S2 = 'Server budget should cut this line.';
      start(win, S2);
      const w8b = await waitFor(() => { const s = h2stats(); return s && s.serverBudgetExhausted === true; }, 2500, 'server-budget-cut');
      finishTyping(win);
      m0 = await snapMock();
      const st8b = h2stats();
      check('T8.server-budget.429-keeps-original', w8a.ok && w8b.ok && win._drawn === S2 && st8b.blockedBudget >= 1 && st8b.lastError === 'budget_exhausted',
        { drawn: win._drawn, blockedBudget: st8b.blockedBudget, lastError: st8b.lastError });
      const S3 = 'This line must never be requested because budget is spent.';
      start(win, S3);
      finishTyping(win);
      m1 = await snapMock();
      const st8c = h2stats();
      check('T8.server-budget.subsequent-zero-request', win._drawn === S3 && m0.requests === 2 && m1.requests === 2 && m0.blockedBudget === 1 && st8c.requestsSent === 2 && st8c.serverBudgetExhausted === true,
        { drawn: win._drawn, mockBefore: m0, mockAfter: m1, requestsSent: st8c.requestsSent });

      // ---------- T9. 超时/失败隔离：不卡主线程、原文保留、冷却期内不重复请求 ----------
      await mockControl({ reset: true, clearCache: true, latencyMs: 700, providerCallBudget: 1000000 });
      installH2({ timeoutMs: 250, minIntervalMs: 10, failureCooldownMs: 60000, maxRequestsPerSession: 10 });
      const TO = 'Retry me once after a timeout.';
      start(win, TO);
      finishTyping(win);
      const w9 = await waitFor(() => { const s = h2stats(); return s && (s.timeouts >= 1 || s.failures >= 1); }, 2500, 'timeout');
      const st9a = h2stats();
      check('T9.timeout.original-intact', w9.ok && win._drawn === TO && st9a.timeouts === 1 && st9a.failures === 0 && st9a.restarts === 0 && st9a.requestsSent === 1,
        { drawn: win._drawn, timeouts: st9a.timeouts, failures: st9a.failures, restarts: st9a.restarts, requestsSent: st9a.requestsSent });
      start(win, TO);
      finishTyping(win);
      m1 = await snapMock();
      const st9b = h2stats();
      check('T9.timeout.cooldown-dedupe', st9b.failedDedupe >= 1 && st9b.requestsSent === 1 && m1.requests === 1 && win._drawn === TO,
        { failedDedupe: st9b.failedDedupe, requestsSent: st9b.requestsSent, mockRequests: m1.requests, drawn: win._drawn });
      await mockControl({ latencyMs: 0 });
      await sleep(650); // 等 mock 端那次 700ms 的慢调用自然结束（说明：客户端超时不等于上游零计费）
      const NEXT = 'A fresh line after timeout works.';
      start(win, NEXT);
      const w9c = await waitFor(() => { const s = h2stats(); return s && s.responsesOk >= 1 && s.restarts >= 1; }, 2500, 'after-timeout-next-line');
      pump(win, 500);
      check('T9.after-timeout.next-line-ok', w9c.ok && h2stats().requestsSent === 2 && win._drawn.indexOf('【机翻】') >= 0, { drawn: win._drawn, requestsSent: h2stats().requestsSent });

      // ---------- T10. 上游 500：原文保留、失败冷却去重 ----------
      await mockControl({ reset: true, clearCache: false, latencyMs: 0, failNext: 1, providerCallBudget: 1000000 });
      installH2({});
      const F1 = 'A 500 should leave the original text intact.';
      start(win, F1);
      finishTyping(win);
      const w10 = await waitFor(() => { const s = h2stats(); return s && s.failures >= 1; }, 2500, 'http500');
      const st10a = h2stats();
      check('T10.http500.original-intact', w10.ok && win._drawn === F1 && st10a.failures === 1 && st10a.restarts === 0 && st10a.requestsSent === 1,
        { drawn: win._drawn, failures: st10a.failures, lastError: st10a.lastError });
      start(win, F1);
      finishTyping(win);
      m1 = await snapMock();
      check('T10.http500.cooldown-dedupe', h2stats().failedDedupe >= 1 && h2stats().requestsSent === 1 && m1.requests === 1, { mockRequests: m1.requests, stats: h2stats().failedDedupe });

      // ---------- T11. 失败关闭：非回环地址/弱 token 拒绝安装；错误 token 401 后不再发请求 ----------
      const badEp = installH2({ endpoint: 'http://example.com/h2/translate' });
      check('T11.non-loopback.rejected', badEp.ok === false && badEp.enabled === false && badEp.error === 'endpoint-not-loopback-http' && window.__gtboxH2 === undefined,
        badEp);
      const badTok = installH2({ token: 'short' });
      check('T11.short-token.rejected', badTok.ok === false && badTok.enabled === false && badTok.error === 'token-too-short' && window.__gtboxH2 === undefined,
        badTok);
      m0 = await snapMock();
      const wrongTok = installH2({ token: 'wrong-token-0123456789' });
      start(win, 'Where is the inn?');
      finishTyping(win);
      const w11 = await waitFor(() => { const s = h2stats(); return s && s.authFailed === true; }, 2500, '401');
      m1 = await snapMock();
      const st11 = h2stats();
      check('T11.401.fail-closed', wrongTok.ok === true && wrongTok.wrapped === true && w11.ok && win._drawn === 'Where is the inn?' &&
        st11.failures >= 1 && st11.requestsSent === 1 && m1.authFailures === m0.authFailures + 1,
        { drawn: win._drawn, h2: { authFailed: st11.authFailed, failures: st11.failures, requestsSent: st11.requestsSent }, authFailuresBefore: m0.authFailures, authFailuresAfter: m1.authFailures });
      start(win, 'Another line after auth failure.');
      finishTyping(win);
      m1 = await snapMock();
      check('T11.after-401.no-more-requests', win._drawn === 'Another line after auth failure.' && h2stats().requestsSent === 1 && m1.requests === 2,
        { drawn: win._drawn, requestsSent: h2stats().requestsSent, mockRequests: m1.requests });

      // ---------- T13（仅 stub 引擎）：原文含 \C[2] 等控制码 → 发往本机服务的必须是纯文本，且译文能显示 ----------
      if (engineInfo.engine === 'stub') {
        await mockControl({ reset: true, clearCache: true, latencyMs: 0, providerCallBudget: 1000000 });
        installH2({});
        const RAW = '\\C[2]Hello there, traveler.\\C[0]';
        start(win, RAW);
        const w13 = await waitFor(() => { const s = h2stats(); return s && s.responsesOk >= 1 && s.restarts >= 1; }, 2500, 'control-code-sanitize');
        pump(win, 500);
        m1 = await snapMock();
        check('T13.control-codes.stripped-before-send', w13.ok && m1.lastText === 'Hello there, traveler.' && win._drawn === '【机翻】Hello there, traveler.',
          { sent: m1.lastText, drawn: win._drawn });
      }

      // 清理：dispose 后原型恢复
      window.__gtboxH2.dispose();
      check('T12.dispose.restores-original', window.__gtboxH2 === undefined && !window.Window_Message.prototype.startMessage.__h2Wrapped, null);

      const pass = checks.every((c) => c.pass);
      return { ok: pass, engine: engineInfo, checks: checks, passCount: checks.filter((c) => c.pass).length, total: checks.length, snapshots: snaps, logs: window.__H2_LOGS__ };
    } catch (e) {
      checks.push({ id: 'harness.exception', pass: false, detail: String(e && e.stack || e) });
      return { ok: false, checks: checks, passCount: checks.filter((c) => c.pass).length, total: checks.length, exception: String(e && e.stack || e), logs: window.__H2_LOGS__ };
    }
  };
})();
