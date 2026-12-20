// H2 edge3 客户端桥（H2RealtimeBridge.BuildScript 生成的逐字脚本）隔离验证器。
// 仅使用本机回环；failureCooldown 场景经真实 fetch 访问 127.0.0.1 的 LocalTranslationServer + 假 Provider；
// queue/dedupe/abortStale/429 场景使用 vm 内 mock window/Window_Message 与受控 fetch，不启动真实 GUI/浏览器。
import vm from 'node:vm';
import process from 'node:process';

const input = JSON.parse(await readStdin());
const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

async function readStdin() {
  let s = '';
  for await (const chunk of process.stdin) s += chunk;
  return s;
}

function abortError() {
  const e = new Error('This operation was aborted');
  e.name = 'AbortError';
  return e;
}

function plain(x) {
  return JSON.parse(JSON.stringify(x));
}

function pickStats(api) {
  const s = plain(api.stats());
  s.cacheSize = api.cacheSize(); // stats() 本身不含 cacheSize；api.cacheSize() 才是隔离内存缓存条数
  return s;
}

function cfgOf(api) {
  const c = plain(api.cfg);
  delete c.token; // 测试 token 也不写入证据
  return c;
}

async function waitFor(pred, timeoutMs, label) {
  const start = Date.now();
  while (Date.now() - start < timeoutMs) {
    if (await pred()) return true;
    await sleep(10);
  }
  throw new Error('waitFor timeout: ' + label);
}

function setupBridge(script, fetchImpl) {
  const logs = { innerStarts: 0, pages: 0 };
  let rawText = '';
  function WindowMessage() {}
  WindowMessage.prototype.startMessage = function () {
    logs.innerStarts++;
    this._textState = { text: rawText };
    this._open = true;
  };
  WindowMessage.prototype.contentsWidth = function () { return 4096; };
  WindowMessage.prototype.textWidth = function (s) { return Array.from(String(s)).length * 12; };
  WindowMessage.prototype.convertEscapeCharacters = function (s) { return s; };
  WindowMessage.prototype.newPage = function () { logs.pages++; };
  WindowMessage.prototype.isClosing = function () { return false; };
  WindowMessage.prototype.isOpen = function () { return true; };
  const message = { allText: () => rawText };
  const windowObj = {
    __gtbox: { installed: true, enabled: true, messageHits: 0 },
    Window_Message: WindowMessage,
    $gameMessage: message,
  };
  const sandbox = {
    window: windowObj,
    URL,
    AbortController,
    setTimeout,
    clearTimeout,
    setInterval,
    clearInterval,
    fetch: fetchImpl,
    console,
  };
  vm.createContext(sandbox);
  const rawReceipt = vm.runInContext(script, sandbox);
  const receipt = JSON.parse(rawReceipt);
  const api = sandbox.window.__gtboxH2;
  const win = new sandbox.window.Window_Message();
  return {
    logs,
    window: sandbox.window,
    receipt,
    api,
    win,
    trigger(text) {
      rawText = text;
      win.startMessage();
      return win._textState ? win._textState.text : null;
    },
    windowText() {
      return win._textState ? win._textState.text : null;
    },
  };
}

function controlledFetch() {
  const calls = [];
  const fetchFn = (url, init = {}) => {
    let body = null;
    try { body = JSON.parse(init.body); } catch { body = null; }
    const entry = {
      seq: calls.length + 1,
      url: String(url),
      text: body && typeof body.text === 'string' ? body.text : '',
      chars: body && typeof body.text === 'string' ? body.text.length : 0,
      maxChars: body ? body.maxChars : null,
      settled: false,
      aborted: false,
      status: null,
      respondedAt: null,
    };
    entry.promise = new Promise((resolve, reject) => {
      entry._resolve = (v) => { if (entry.settled) return; entry.settled = true; resolve(v); };
      entry._reject = (e) => { if (entry.settled) return; entry.settled = true; reject(e); };
      const sig = init.signal;
      if (sig) {
        if (sig.aborted) {
          entry.aborted = true;
          entry._reject(abortError());
          return;
        }
        sig.addEventListener('abort', () => {
          entry.aborted = true;
          entry._reject(abortError());
        }, { once: true });
      }
    });
    entry.respond = (status, json) => {
      if (entry.settled) return false;
      entry.status = status;
      entry.respondedAt = Date.now();
      entry._resolve({ status, json: async () => json });
      return true;
    };
    entry.networkError = (msg) => {
      if (entry.settled) return false;
      entry._reject(new Error(msg));
      return true;
    };
    calls.push(entry);
    return entry.promise;
  };
  return { calls, fetchFn };
}

function responseUsage(total) {
  return { prompt_tokens: 1, completion_tokens: 1, total_tokens: total || 2 };
}

async function runRateLimited429(script) {
  const t0 = Date.now();
  const events = [];
  const cf = controlledFetch();
  const h = setupBridge(script, cf.fetchFn);
  const receiptOk = !!(h.receipt.ok && h.receipt.enabled && h.receipt.wrapped && h.api);
  const ev = (step, extra = {}) => events.push({ step, atMs: Date.now() - t0, stats: pickStats(h.api), ...extra });
  const first = 'H2 edge3 client rate-limit alpha message';
  const second = 'H2 edge3 client rate-limit beta message';
  h.trigger(first);
  await waitFor(() => cf.calls.length === 1, 1000, 'first fetch');
  ev('before_429', { httpCalls: cf.calls.length });
  cf.calls[0].respond(429, { ok: false, error: 'rate_limited' });
  await waitFor(() => h.api.stats().blockedBudget >= 1, 1000, '429 stats');
  await sleep(80);
  const after429 = pickStats(h.api);
  ev('after_429', { httpCalls: cf.calls.length, lastHttpStatus: cf.calls[0].status, lastBody: { ok: false, error: 'rate_limited' } });
  h.trigger(second);
  await sleep(160);
  const afterSecond = pickStats(h.api);
  ev('after_second_new_message', { httpCalls: cf.calls.length, windowText: h.windowText() });
  const checks = {
    receiptOk,
    oneHttpCallOnly: cf.calls.length === 1,
    firstStatus429: cf.calls[0].status === 429,
    after429_serverBudgetExhausted: after429.serverBudgetExhausted === true,
    after429_blockedBudget1: after429.blockedBudget === 1,
    after429_failures0: after429.failures === 0,
    after429_lastErrorBudgetExhausted: after429.lastError === 'budget_exhausted',
    after429_requestsSent1: after429.requestsSent === 1,
    afterSecond_noNewRequest: afterSecond.requestsSent === 1 && afterSecond.queued === 1 && cf.calls.length === 1,
    afterSecond_blockedBudget1: afterSecond.blockedBudget === 1,
    afterSecond_windowKeepsOriginal: h.windowText() === second,
  };
  return {
    name: 'rateLimited429',
    ok: Object.values(checks).every(Boolean),
    checks,
    receipt: h.receipt,
    cfg: cfgOf(h.api),
    httpStatuses: cf.calls.map((c) => c.status),
    after429,
    afterSecond,
    events,
  };
}

async function runQueueInFlight2(script) {
  const t0 = Date.now();
  const events = [];
  const cf = controlledFetch();
  const h = setupBridge(script, cf.fetchFn);
  const receiptOk = !!(h.receipt.ok && h.receipt.enabled && h.receipt.wrapped && h.api);
  const ev = (step, extra = {}) => events.push({ step, atMs: Date.now() - t0, stats: pickStats(h.api), httpCalls: cf.calls.length, ...extra });
  const names = ['alpha', 'bravo', 'charlie', 'delta', 'echo', 'foxtrot', 'golf'];
  const texts = names.map((n) => 'H2 edge3 queue ' + n + ' message');
  h.trigger(texts[0]);
  await waitFor(() => cf.calls.length === 1, 1000, 'A sent');
  h.trigger(texts[1]);
  await waitFor(() => cf.calls.length === 2, 1500, 'B sent after min interval');
  await sleep(20);
  const beforeBurst = pickStats(h.api);
  const callsBeforeBurst = cf.calls.length;
  ev('two_in_flight_queue_empty');
  h.trigger(texts[0]);
  const afterDedupeInflight = pickStats(h.api);
  const callsAfterDedupeInflight = cf.calls.length;
  ev('duplicate_inflight');
  for (let i = 2; i <= 5; i++) h.trigger(texts[i]);
  const afterFourQueued = pickStats(h.api);
  const callsAfterFourQueued = cf.calls.length;
  ev('four_queued');
  h.trigger(texts[4]);
  const afterDedupeQueued = pickStats(h.api);
  const callsAfterDedupeQueued = cf.calls.length;
  ev('duplicate_queued');
  h.trigger(texts[6]);
  const afterSeventh = pickStats(h.api);
  const callsAfterSeventh = cf.calls.length;
  ev('seventh_rejected', { windowText: h.windowText() });
  const auto = setInterval(() => {
    for (const c of cf.calls) {
      if (c.seq > 2 && !c.settled) c.respond(200, { ok: true, text: '【译】' + c.text, usage: responseUsage(2) });
    }
  }, 20);
  cf.calls[0].respond(200, { ok: true, text: '【译】' + texts[0], usage: responseUsage(2) });
  cf.calls[1].respond(200, { ok: true, text: '【译】' + texts[1], usage: responseUsage(2) });
  let flushed = true;
  try {
    await waitFor(() => {
      const s = h.api.stats();
      return s.requestsSent === 6 && s.requestsInFlight === 0 && cf.calls.every((c) => c.settled);
    }, 6000, 'queue flush');
    await sleep(100);
  } catch (e) {
    flushed = false;
    events.push({ step: 'flush_timeout', error: String(e.message || e), stats: pickStats(h.api), httpCalls: cf.calls.length });
  } finally {
    clearInterval(auto);
  }
  const finalStats = pickStats(h.api);
  const fetchTexts = cf.calls.map((c) => c.text);
  ev('flushed', { final: true });
  const checks = {
    receiptOk,
    cfg_maxInFlight2: h.api.cfg.maxInFlight === 2,
    cfg_maxQueue4: h.api.cfg.maxQueue === 4,
    cfg_abortStaleFalse: h.api.cfg.abortStale === false,
    two_in_flight: beforeBurst.requestsInFlight === 2 && beforeBurst.requestsSent === 2 && beforeBurst.queued === 2 && callsBeforeBurst === 2,
    dedupe_inflight_no_new_call: afterDedupeInflight.dedupeHits === 1 && afterDedupeInflight.queued === 2 && callsAfterDedupeInflight === 2,
    four_queued_with_two_in_flight: afterFourQueued.requestsInFlight === 2 && afterFourQueued.requestsSent === 2 && afterFourQueued.queued === 6 && afterFourQueued.blockedQueue === 0 && callsAfterFourQueued === 2,
    dedupe_queued_no_new_call: afterDedupeQueued.dedupeHits === 2 && afterDedupeQueued.queued === 6 && callsAfterDedupeQueued === 2,
    seventh_blockedQueue1: afterSeventh.blockedQueue === 1 && afterSeventh.queued === 6 && afterSeventh.requestsSent === 2 && afterSeventh.requestsInFlight === 2 && callsAfterSeventh === 2,
    seventh_keeps_original_text: h.windowText() === texts[6],
    flushed,
    only_six_fetches: cf.calls.length === 6,
    fetch_texts_exact_A_to_F: JSON.stringify(fetchTexts) === JSON.stringify(texts.slice(0, 6)),
    golf_never_fetched: !fetchTexts.includes(texts[6]),
    final_requestsSent6_queued6: finalStats.requestsSent === 6 && finalStats.queued === 6 && finalStats.responsesOk === 6 && finalStats.cacheSize === 6,
    final_blockedQueue1_dedupe2: finalStats.blockedQueue === 1 && finalStats.dedupeHits === 2,
    final_golf_not_cached: h.api.cached(texts[6]) === null && h.api.cacheSize() === 6,
    no_failures_aborts: finalStats.failures === 0 && finalStats.aborts === 0,
  };
  return {
    name: 'queueInFlight2',
    ok: Object.values(checks).every(Boolean),
    checks,
    receipt: h.receipt,
    cfg: cfgOf(h.api),
    beforeBurst,
    afterDedupeInflight,
    afterFourQueued,
    afterDedupeQueued,
    afterSeventh,
    callsAtStages: { beforeBurst: callsBeforeBurst, afterDedupeInflight: callsAfterDedupeInflight, afterFourQueued: callsAfterFourQueued, afterDedupeQueued: callsAfterDedupeQueued, afterSeventh: callsAfterSeventh, final: cf.calls.length },
    finalStats,
    fetchTexts,
    windowText: h.windowText(),
    cacheSize: h.api.cacheSize(),
    events,
  };
}

async function runQueueDefault1(script) {
  const t0 = Date.now();
  const events = [];
  const cf = controlledFetch();
  const h = setupBridge(script, cf.fetchFn);
  const receiptOk = !!(h.receipt.ok && h.receipt.enabled && h.receipt.wrapped && h.api);
  const ev = (step, extra = {}) => events.push({ step, atMs: Date.now() - t0, stats: pickStats(h.api), httpCalls: cf.calls.length, ...extra });
  const names = ['alpha', 'bravo', 'charlie', 'delta', 'echo', 'foxtrot'];
  const texts = names.map((n) => 'H2 edge3 default queue ' + n + ' message');
  h.trigger(texts[0]);
  await waitFor(() => cf.calls.length === 1, 1000, 'A sent');
  for (let i = 1; i <= 4; i++) h.trigger(texts[i]);
  const beforeSixth = pickStats(h.api);
  const callsBeforeSixth = cf.calls.length;
  ev('one_in_flight_four_queued');
  h.trigger(texts[5]);
  const afterSixth = pickStats(h.api);
  const callsAfterSixth = cf.calls.length;
  ev('sixth_rejected', { windowText: h.windowText() });
  const auto = setInterval(() => {
    for (const c of cf.calls) {
      if (c.seq > 1 && !c.settled) c.respond(200, { ok: true, text: '【译】' + c.text, usage: responseUsage(2) });
    }
  }, 20);
  cf.calls[0].respond(200, { ok: true, text: '【译】' + texts[0], usage: responseUsage(2) });
  let flushed = true;
  try {
    await waitFor(() => {
      const s = h.api.stats();
      return s.requestsSent === 5 && s.requestsInFlight === 0 && cf.calls.every((c) => c.settled);
    }, 6000, 'default queue flush');
    await sleep(100);
  } catch (e) {
    flushed = false;
    events.push({ step: 'flush_timeout', error: String(e.message || e), stats: pickStats(h.api), httpCalls: cf.calls.length });
  } finally {
    clearInterval(auto);
  }
  const finalStats = pickStats(h.api);
  const fetchTexts = cf.calls.map((c) => c.text);
  const checks = {
    receiptOk,
    cfg_maxInFlight1: h.api.cfg.maxInFlight === 1,
    cfg_maxQueue4: h.api.cfg.maxQueue === 4,
    cfg_abortStaleFalse: h.api.cfg.abortStale === false,
    one_in_flight_four_queued: beforeSixth.requestsInFlight === 1 && beforeSixth.requestsSent === 1 && beforeSixth.queued === 5 && beforeSixth.blockedQueue === 0 && callsBeforeSixth === 1,
    sixth_blockedQueue1: afterSixth.blockedQueue === 1 && afterSixth.queued === 5 && afterSixth.requestsSent === 1 && callsAfterSixth === 1,
    sixth_keeps_original_text: h.windowText() === texts[5],
    flushed,
    only_five_fetches: cf.calls.length === 5,
    fetch_texts_exact_A_to_E: JSON.stringify(fetchTexts) === JSON.stringify(texts.slice(0, 5)),
    foxtrot_never_fetched: !fetchTexts.includes(texts[5]),
    final_counts: finalStats.requestsSent === 5 && finalStats.queued === 5 && finalStats.responsesOk === 5 && finalStats.blockedQueue === 1 && finalStats.cacheSize === 5,
    final_foxtrot_not_cached: h.api.cached(texts[5]) === null,
  };
  return {
    name: 'queueDefault1',
    ok: Object.values(checks).every(Boolean),
    checks,
    receipt: h.receipt,
    cfg: cfgOf(h.api),
    beforeSixth,
    afterSixth,
    callsAtStages: { beforeSixth: callsBeforeSixth, afterSixth: callsAfterSixth, final: cf.calls.length },
    finalStats,
    fetchTexts,
    windowText: h.windowText(),
    events,
  };
}

async function runAbortStale(script) {
  const t0 = Date.now();
  const events = [];
  const cf = controlledFetch();
  const h = setupBridge(script, cf.fetchFn);
  const receiptOk = !!(h.receipt.ok && h.receipt.enabled && h.receipt.wrapped && h.api);
  const ev = (step, extra = {}) => events.push({ step, atMs: Date.now() - t0, stats: pickStats(h.api), httpCalls: cf.calls.length, ...extra });
  const texts = ['alpha', 'bravo', 'charlie'].map((n) => 'H2 edge3 abort ' + n + ' message');
  h.trigger(texts[0]);
  await waitFor(() => cf.calls.length === 1, 1000, 'A sent');
  ev('A_in_flight');
  h.trigger(texts[1]);
  h.trigger(texts[2]);
  await sleep(40);
  const afterAbort = pickStats(h.api);
  ev('A_and_B_aborted_C_queued', { call0Aborted: cf.calls[0].aborted });
  await waitFor(() => cf.calls.length === 2, 1600, 'C sent');
  const cCall = cf.calls[1];
  ev('C_sent', { secondFetchText: cCall.text });
  cCall.respond(200, { ok: true, text: '【译】' + texts[2], usage: responseUsage(2) });
  await waitFor(() => h.api.stats().applied >= 1 && h.api.stats().requestsInFlight === 0, 1500, 'C applied');
  await sleep(80);
  const finalStats = pickStats(h.api);
  const fetchTexts = cf.calls.map((c) => c.text);
  ev('final', { windowText: h.windowText() });
  const checks = {
    receiptOk,
    cfg_abortStaleTrue: h.api.cfg.abortStale === true,
    cfg_maxInFlight1: h.api.cfg.maxInFlight === 1,
    first_fetch_aborted: cf.calls[0].aborted === true,
    exactly_two_fetches: cf.calls.length === 2,
    fetch_texts_A_and_C_only: JSON.stringify(fetchTexts) === JSON.stringify([texts[0], texts[2]]),
    bravo_removed_from_queue_not_fetched: !fetchTexts.includes(texts[1]),
    afterAbort_aborts2_and_queued_1: afterAbort.aborts === 2 && afterAbort.requestsSent === 1 && afterAbort.requestsInFlight === 0,
    final_aborts2: finalStats.aborts === 2 && finalStats.queued === 3 && finalStats.requestsSent === 2,
    final_no_failures_timeouts_stale: finalStats.failures === 0 && finalStats.timeouts === 0 && finalStats.staleResponses === 0,
    final_responses1_applied1_cache1: finalStats.responsesOk === 1 && finalStats.applied === 1 && finalStats.cacheHits === 1 && finalStats.cacheSize === 1,
    cache_A_B_null: h.api.cached(texts[0]) === null && h.api.cached(texts[1]) === null,
    cache_C_translated: h.api.cached(texts[2]) === '【译】' + texts[2],
    window_C_translated: h.windowText() === '【译】' + texts[2],
  };
  return {
    name: 'abortStale',
    ok: Object.values(checks).every(Boolean),
    checks,
    receipt: h.receipt,
    cfg: cfgOf(h.api),
    afterAbort,
    finalStats,
    fetchTexts,
    windowText: h.windowText(),
    callAborted: cf.calls.map((c) => c.aborted),
    events,
  };
}

async function runFailureCooldown() {
  const t0 = Date.now();
  const events = [];
  const httpLog = [];
  const realFetch = globalThis.fetch;
  const wrappedFetch = async (url, init = {}) => {
    const headers = Object.assign({}, init.headers || {}, { Origin: input.origin });
    const entry = { seq: httpLog.length + 1, startedAt: Date.now(), url: String(url), status: null, body: null, error: null };
    httpLog.push(entry);
    try {
      const res = await realFetch(String(url), { ...init, headers });
      entry.status = res.status;
      return {
        status: res.status,
        json: async () => {
          try {
            const j = await res.json();
            entry.body = j;
            return j;
          } catch (e) {
            entry.error = 'json:' + String(e && e.message || e);
            return null;
          }
        },
      };
    } catch (e) {
      entry.error = String(e && e.message || e);
      throw e;
    }
  };
  const h = setupBridge(input.script, wrappedFetch);
  const receiptOk = !!(h.receipt.ok && h.receipt.enabled && h.receipt.wrapped && h.api);
  const ev = (step, extra = {}) => events.push({ step, atMs: Date.now() - t0, stats: pickStats(h.api), httpCalls: httpLog.length, ...extra });
  const A = 'H2 edge3 cooldown alpha line';
  const B = 'H2 edge3 cooldown beta line';
  const cfg = cfgOf(h.api);
  h.trigger(A);
  const immediateA = h.windowText();
  await waitFor(() => h.api.stats().failures >= 1, 3000, 'first 502 failure');
  const firstFailureDetectedAt = Date.now();
  const afterFirst = pickStats(h.api);
  ev('first_failure_detected', { httpStatus: httpLog[0] ? httpLog[0].status : null, body: httpLog[0] ? httpLog[0].body : null });
  // 观察 600ms：失败后不应自动重试（客户端实现只有失败冷却/再次触发，没有请求级自动 retry）。
  await sleep(600);
  const afterNoRetryWindow = pickStats(h.api);
  const noAutoRetry = httpLog.length === 1 && afterNoRetryWindow.requestsSent === 1 && afterNoRetryWindow.failures === 1;
  ev('after_600ms_no_auto_retry', { noAutoRetry, httpStatus: httpLog[0] ? httpLog[0].status : null });
  // 同一原文在冷却期内再次显示：只 failedDedupe++，不发 HTTP，不调用 provider。
  h.trigger(A);
  await sleep(180);
  const afterSameKey = pickStats(h.api);
  const httpCallsAfterSameKey = httpLog.length;
  const sameKeyText = h.windowText();
  ev('same_key_during_cooldown', { windowText: sameKeyText });
  // 另一条原文在冷却期内：失败冷却按 key 记录，不同 key 不受影响，可立即成功。
  h.trigger(B);
  await waitFor(() => h.api.stats().responsesOk >= 1 && h.api.stats().applied >= 1 && h.api.stats().requestsInFlight === 0, 4000, 'different key succeeds');
  await sleep(60);
  const afterOtherKey = pickStats(h.api);
  const httpCallsAfterOtherKey = httpLog.length;
  const otherKeyText = h.windowText();
  ev('different_key_during_cooldown_applied', { windowText: otherKeyText, cacheHits: afterOtherKey.cacheHits });
  // 等待配置的真实默认冷却窗口 15000ms（从首次失败被观察起再多等 400ms 余量）。
  const requestedWait = Number(input.cooldownWaitMs) || 15400;
  while (Date.now() - firstFailureDetectedAt < requestedWait) {
    await sleep(Math.min(100, requestedWait - (Date.now() - firstFailureDetectedAt)));
  }
  const waitElapsed = Date.now() - firstFailureDetectedAt;
  h.trigger(A);
  await waitFor(() => h.api.stats().responsesOk >= 2 && h.api.stats().applied >= 2 && h.api.stats().requestsInFlight === 0, 4000, 'A recovery after cooldown');
  await sleep(80);
  const finalStats = pickStats(h.api);
  const finalText = h.windowText();
  ev('recovered_after_cooldown', { windowText: finalText, waitElapsed });
  const checks = {
    receiptOk,
    cfg_cooldown15000: cfg.failureCooldownMs === 15000,
    cfg_minInterval250: cfg.minIntervalMs === 250,
    cfg_maxInFlight1_maxQueue4: cfg.maxInFlight === 1 && cfg.maxQueue === 4 && cfg.abortStale === true,
    first_request_502: httpLog.length >= 1 && httpLog[0].status === 502 && httpLog[0].body && httpLog[0].body.ok === false && httpLog[0].body.error === 'translation_failed',
    first_failure_client_stats: afterFirst.failures === 1 && afterFirst.requestsSent === 1 && afterFirst.lastError === '502:translation_failed' && afterFirst.serverBudgetExhausted === false && afterFirst.authFailed === false,
    first_failure_keeps_original: immediateA === A,
    no_auto_retry_600ms: noAutoRetry,
    same_key_no_http: httpCallsAfterSameKey === 1 && afterSameKey.failedDedupe === 1 && afterSameKey.requestsSent === 1 && afterSameKey.queued === 1 && afterSameKey.failures === 1,
    same_key_keeps_original: sameKeyText === A,
    different_key_sent_and_applied: httpCallsAfterOtherKey === 2 && httpLog[1].status === 200 && afterOtherKey.responsesOk === 1 && afterOtherKey.applied === 1 && afterOtherKey.failedDedupe === 1 && otherKeyText === '【译】' + B,
    different_key_response_text: !!(httpLog[1] && httpLog[1].body && httpLog[1].body.text === '【译】' + B),
    waited_at_least_15000: waitElapsed >= 15000,
    recovery_new_http_200: httpLog.length === 3 && httpLog[2].status === 200 && httpLog[2].body && httpLog[2].body.text === '【译】' + A,
    recovery_applied_translation: finalText === '【译】' + A && h.api.cached(A) === '【译】' + A,
    final_stats: finalStats.requestsSent === 3 && finalStats.queued === 3 && finalStats.responsesOk === 2 && finalStats.applied === 2 && finalStats.cacheHits === 2 && finalStats.cacheSize === 2 && finalStats.failures === 1 && finalStats.failedDedupe === 1 && finalStats.aborts === 0 && finalStats.timeouts === 0 && finalStats.staleResponses === 0,
  };
  return {
    name: 'failureCooldown',
    ok: Object.values(checks).every(Boolean),
    checks,
    receipt: h.receipt,
    cfg,
    waitRequestedMs: requestedWait,
    waitElapsedFromFailureDetectedMs: waitElapsed,
    httpLog: httpLog.map((x) => ({ seq: x.seq, startedAt: x.startedAt, status: x.status, body: x.body, error: x.error })),
    afterFirst,
    afterNoRetryWindow,
    afterSameKey,
    afterOtherKey,
    httpCallsAtStages: { firstFailure: 1, afterSameKey: httpCallsAfterSameKey, afterOtherKey: httpCallsAfterOtherKey, final: httpLog.length },
    finalStats,
    immediateA,
    sameKeyText,
    otherKeyText,
    finalText,
    events,
  };
}

async function main() {
  const results = [];
  if (input.mode === 'clientUnit') {
    for (const sc of input.scenarios) {
      try {
        if (sc.name === 'rateLimited429') results.push(await runRateLimited429(sc.script));
        else if (sc.name === 'queueInFlight2') results.push(await runQueueInFlight2(sc.script));
        else if (sc.name === 'queueDefault1') results.push(await runQueueDefault1(sc.script));
        else if (sc.name === 'abortStale') results.push(await runAbortStale(sc.script));
        else throw new Error('unknown scenario ' + sc.name);
      } catch (e) {
        results.push({ name: sc.name, ok: false, error: String(e && e.stack || e) });
      }
    }
  } else if (input.mode === 'failureCooldown') {
    try {
      results.push(await runFailureCooldown());
    } catch (e) {
      results.push({ name: 'failureCooldown', ok: false, error: String(e && e.stack || e) });
    }
  } else {
    throw new Error('unknown mode ' + input.mode);
  }
  process.stdout.write(JSON.stringify({ node: process.version, results }));
}

try {
  await main();
} catch (e) {
  process.stderr.write(String(e && e.stack || e));
  process.exit(1);
}
