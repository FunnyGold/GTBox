using System.Text;
using System.Text.Json;

namespace GTBox.Core.Runtime;

/// <summary>
/// H2 实时补译 PoC（默认关闭）配置。字段名以 camelCase 序列化进脚本。
/// 本类型只生成独立脚本，不改变 RuntimeInjection.BuildScript 的默认输出；宿主仅在用户显式开启且
/// RuntimeInjection 已以 enginePatch:true 安装后，才追加执行本脚本。
/// </summary>
public sealed class H2RealtimeOptions
{
    /// <summary>总开关，默认 false：脚本不挂任何原型、不发任何请求、不创建 window.__gtboxH2。</summary>
    public bool Enabled { get; set; } = false;
    /// <summary>false 时只暴露 window.__gtboxH2Install 供宿主/测试按需安装（库模式）。</summary>
    public bool AutoInstall { get; set; } = true;
    /// <summary>本机翻译服务 H2 专用端点，仅允许回环 http 地址（127.0.0.1/localhost/[::1]）。</summary>
    public string Endpoint { get; set; } = "";
    /// <summary>每会话随机 token（至少 16 字符），只放到 X-GTBox-H2-Token 请求头发给本机服务。</summary>
    public string Token { get; set; } = "";
    public int TimeoutMs { get; set; } = 4000;
    public int MinSourceChars { get; set; } = 2;
    public int MaxSourceChars { get; set; } = 300;
    public int MaxRequestsPerSession { get; set; } = 40;
    public int MaxCharsPerSession { get; set; } = 8000;
    public int MinIntervalMs { get; set; } = 250;
    public int MaxInFlight { get; set; } = 1;
    public int MaxQueue { get; set; } = 4;
    public int FailureCooldownMs { get; set; } = 15000;
    /// <summary>只把匹配该正则的纯文本送去翻译；默认仅含拉丁字母的句子（避免把已是中文的文本再送一次）。</summary>
    public string SourcePattern { get; set; } = "[A-Za-z]{2,}";
    /// <summary>按消息窗实际宽度给译文插入换行（MV/MZ 不会自动折行）。</summary>
    public bool Wrap { get; set; } = true;
    /// <summary>新消息到来/关闭开关时尽力取消旧的在途请求与排队。</summary>
    public bool AbortStale { get; set; } = true;
}

/// <summary>
/// H2 实时补译桥：在现有 RuntimeInjection 字典补丁外层再包一层 Window_Message.prototype.startMessage。
/// 预翻字典命中 → 完全走原逻辑；未命中 → 同步显示原文，异步请求本机翻译服务，成功且仍是当前消息时重启消息窗回填。
/// 脚本正文与 tools/h2-realtime-spike/h2_bridge.js 逐字一致（由 tools/h2-realtime-spike/sync_csharp.py 生成/校验）。
/// </summary>
public static class H2RealtimeBridge
{
    public const string Version = "h2-spike-0.1";
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private const string Template = """
(() => {
  'use strict';
  // ============================================================================
  // GTBox H2 实时补译 PoC 桥（默认关闭；独立于 RuntimeInjection，不修改其默认行为）
  // 配合 RuntimeInjection.BuildScript(..., enginePatch: true) 使用：本脚本在其
  // startMessage 包装之外再包一层，只处理“现有字典补丁未命中”的整段消息。
  // 本文件是 src/GTBox.Core/Runtime/H2RealtimeBridge.cs 中模板的同步副本。
  // ============================================================================
  const VERSION = 'h2-spike-0.1';

  const DEFAULTS = {
    enabled: false,                 // 默认关闭：不挂原型、不发请求、不动任何状态
    autoInstall: true,              // false = 只暴露 window.__gtboxH2Install（测试/宿主按需安装）
    endpoint: '',                   // 只接受回环 http 地址，例如 http://127.0.0.1:PORT/h2/translate
    token: '',                      // 每会话随机 token（>=16 字符），仅随请求头发给本机服务
    timeoutMs: 4000,
    minSourceChars: 2,
    maxSourceChars: 300,
    maxRequestsPerSession: 40,
    maxCharsPerSession: 8000,
    minIntervalMs: 250,
    maxInFlight: 1,
    maxQueue: 4,
    failureCooldownMs: 15000,
    sourcePattern: '[A-Za-z]{2,}',  // 默认只送含拉丁字母的原文（避免把已是中文的文本再送一次）
    wrap: true,                     // 按消息窗可用宽度插入换行（MV/MZ 不会自动换行）
    abortStale: true                // 新消息到来/关闭时取消旧的在途请求与排队（尽力而为）
  };

  const LOOPBACK_HOSTS = { '127.0.0.1': 1, 'localhost': 1, '[::1]': 1 };

  function normalizeConfig(input) {
    const src = (input && typeof input === 'object') ? input : {};
    const c = Object.assign({}, DEFAULTS, src);
    c.enabled = c.enabled === true;
    c.autoInstall = c.autoInstall !== false;
    c.endpoint = typeof c.endpoint === 'string' ? c.endpoint : '';
    c.token = typeof c.token === 'string' ? c.token : '';
    const num = (v, d, lo, hi) => {
      const n = Number(v);
      if (!isFinite(n)) return d;
      return Math.max(lo, Math.min(hi, n));
    };
    c.timeoutMs = num(c.timeoutMs, DEFAULTS.timeoutMs, 100, 60000);
    c.minSourceChars = num(c.minSourceChars, DEFAULTS.minSourceChars, 1, 4000);
    c.maxSourceChars = num(c.maxSourceChars, DEFAULTS.maxSourceChars, 1, 4000);
    c.maxRequestsPerSession = num(c.maxRequestsPerSession, DEFAULTS.maxRequestsPerSession, 0, 100000);
    c.maxCharsPerSession = num(c.maxCharsPerSession, DEFAULTS.maxCharsPerSession, 0, 10000000);
    c.minIntervalMs = num(c.minIntervalMs, DEFAULTS.minIntervalMs, 0, 60000);
    c.maxInFlight = num(c.maxInFlight, DEFAULTS.maxInFlight, 1, 8);
    c.maxQueue = num(c.maxQueue, DEFAULTS.maxQueue, 0, 100);
    c.failureCooldownMs = num(c.failureCooldownMs, DEFAULTS.failureCooldownMs, 0, 600000);
    c.sourcePattern = typeof c.sourcePattern === 'string' ? c.sourcePattern : '';
    c.wrap = c.wrap !== false;
    c.abortStale = c.abortStale !== false;
    return c;
  }

  function validateEndpoint(raw) {
    try {
      const u = new URL(String(raw || ''));
      if (u.protocol !== 'http:') return null;
      if (!Object.prototype.hasOwnProperty.call(LOOPBACK_HOSTS, u.hostname)) return null;
      if (u.username || u.password) return null;
      return u;
    } catch (e) { return null; }
  }

  let current = null;

  function createInstance(rawConfig) {
    const cfg = normalizeConfig(rawConfig);
    const endpoint = validateEndpoint(cfg.endpoint);
    let sourceRx = null;
    if (cfg.sourcePattern) { try { sourceRx = new RegExp(cfg.sourcePattern); } catch (e) { sourceRx = null; } }
    const tokenOk = cfg.token.length >= 16;

    const stats = {
      version: VERSION, enabled: false, wrapped: false, ready: false,
      looked: 0, cacheHits: 0, dedupeHits: 0, failedDedupe: 0,
      queued: 0, requestsSent: 0, responsesOk: 0, failures: 0, timeouts: 0, aborts: 0,
      blockedBudget: 0, blockedLength: 0, blockedPattern: 0, blockedQueue: 0, blockedNoState: 0,
      staleResponses: 0, restarts: 0, applied: 0, providerTokens: 0, serverCacheHits: 0,
      requestsInFlight: 0, charsSent: 0, clientBudgetExhausted: false, serverBudgetExhausted: false,
      authFailed: false, lastError: '', notReady: 0, misconfigured: false
    };

    const cache = new Map();        // key -> { ok:true, text }（会话内存；不落盘）
    const failedUntil = new Map();  // key -> 冷却截止时间戳
    const inflight = new Map();     // key -> entry
    const queue = [];
    const controllers = new Set();
    let activeCapture = null;
    let nextSendAt = 0;
    let pumpTimer = null;
    let retryTimer = null;
    let retryTries = 0;
    let disposed = false;
    let installedProto = null;
    let wrapped = false;
    let abortFlag = {};

    const now = () => Date.now();
    const gtEnabled = () => !(window.__gtbox && window.__gtbox.enabled === false);
    const gtHits = () => (window.__gtbox && typeof window.__gtbox.messageHits === 'number') ? window.__gtbox.messageHits : 0;

    // ---- 原文清洗：解析变量/角色名，剥离转义控制码，只把“纯文本”发给本机服务 ----
    function sanitizeSource(win, rawAll) {
      if (typeof rawAll !== 'string' || !rawAll) return '';
      let s = rawAll;
      try {
        if (win && typeof win.convertEscapeCharacters === 'function') s = win.convertEscapeCharacters(rawAll);
      } catch (e) { s = rawAll; }
      if (typeof s !== 'string') s = String(s);
      // ESC + 字母 + 可选 [..]（如 \C[2] \FS[24] \I[3] \N[1] \V[2]），以及单字符时序/开关码（\! \. \| \> \< \^ \$ \{ \} \G）
      s = s.replace(/\x1b[A-Za-z]+(?:\[[^\]\r\n]{0,32}\])?/g, '');
      s = s.replace(/\x1b[\\|.!><^$G{}]/g, '');
      s = s.replace(/[\x00-\x08\x0b\x0c\x0e-\x1f\x7f]/g, ' ');
      s = s.replace(/[\u200b-\u200f\u202a-\u202e\u2060-\u206f\ufeff]/g, '');
      s = s.replace(/\s+/g, ' ').trim();
      return s;
    }

    // ---- 译文准备：去控制字符 → 按消息窗宽度折行 → 转义字面反斜杠（避免被游戏当成控制码） ----
    function prepareTranslation(win, text) {
      let s = String(text == null ? '' : text);
      s = s.replace(/[\x00-\x08\x0b\x0c\x0e-\x1f\x7f]/g, ' ').replace(/\t/g, ' ');
      s = s.replace(/\r\n?/g, '\n').replace(/[ ]+\n/g, '\n').replace(/\n{3,}/g, '\n\n').trim();
      if (cfg.wrap) s = wrapLines(win, s);
      return s.replace(/\\/g, '\\\\');
    }

    function wrapLines(win, text) {
      let maxWidth = 0;
      try {
        if (typeof win.contentsWidth === 'function') maxWidth = win.contentsWidth();
        if (!maxWidth && win.contents && typeof win.contents.width === 'number') maxWidth = win.contents.width;
      } catch (e) { maxWidth = 0; }
      if (!maxWidth || typeof win.textWidth !== 'function') return text;
      const NO_START = '，。！？、；：）」』】》”’…—,.!?;:)';
      const out = [];
      const paragraphs = text.split('\n');
      for (let pi = 0; pi < paragraphs.length; pi++) {
        const para = paragraphs[pi];
        if (!para) { out.push(''); continue; }
        // 拉丁单词/数字整体作为 token；CJK 等逐字作为 token
        let tokens;
        try { tokens = para.match(/[A-Za-z0-9'’_-]+[ ]*|[ ]+|[\s\S]/gu) || []; } catch (e) { tokens = Array.from(para); }
        let line = '';
        for (let i = 0; i < tokens.length; i++) {
          let tk = tokens[i];
          let cand = line + tk;
          let w = 0;
          try { w = win.textWidth(cand); } catch (e) { return text; }
          if (w > maxWidth && line && !(tk.length === 1 && NO_START.indexOf(tk) >= 0)) {
            out.push(line.replace(/[ ]+$/, ''));
            line = tk.replace(/^[ ]+/, '');
          } else {
            line = cand;
          }
        }
        out.push(line.replace(/[ ]+$/, ''));
      }
      return out.join('\n');
    }

    // ---- 把译文写入刚执行完原 startMessage 的 _textState，并重算分页（与 RuntimeInjection 字典命中路径一致） ----
    function applyNow(win, rawAll, translated) {
      try {
        const ts = win && win._textState;
        if (!ts) return false;
        const prepared = prepareTranslation(win, translated);
        if (!prepared) return false;
        let converted;
        try { converted = win.convertEscapeCharacters(prepared); } catch (e) { converted = prepared; }
        ts.text = converted;
        if (typeof win.newPage === 'function') win.newPage(ts);
        stats.applied++;
        return true;
      } catch (e) {
        stats.lastError = 'apply:' + String(e && e.message || e).slice(0, 80);
        return false;
      }
    }

    // ---- 消息是否仍是“玩家此刻看到的那一条” ----
    function isStillCurrent(cap) {
      if (!cap || disposed || !stats.enabled || !gtEnabled()) return false;
      const win = cap.win;
      try {
        if (!window.$gameMessage || window.$gameMessage.allText() !== cap.rawAll) return false;
        if (typeof win.isClosing === 'function' && win.isClosing()) return false;
        if (typeof win.openness === 'number' && win.openness <= 0 && !win._open) return false;
        if (win._textState) return win._textState === cap.state;
        // 打字已结束、_textState 被 onEndOfText 置空，但窗口仍停在等待输入：允许重绘一次
        if (typeof win.isOpen === 'function') return !!win.isOpen();
        return win.openness > 0 || win._open === true;
      } catch (e) { return false; }
    }

    function markFailed(key) {
      failedUntil.set(key, now() + cfg.failureCooldownMs);
    }

    function abortOthers(keepKey) {
      if (!cfg.abortStale) return;
      for (const it of Array.from(inflight.values())) {
        if (it.key === keepKey) continue;
        it.abortedByUs = true;
        try { it.ctrl.abort(); } catch (e) { }
      }
      for (let i = queue.length - 1; i >= 0; i--) {
        if (queue[i].key === keepKey) continue;
        queue.splice(i, 1);
        stats.aborts++;
      }
    }

    function pump() {
      if (disposed || !stats.enabled || stats.authFailed) return;
      if (stats.serverBudgetExhausted) return;
      const t = now();
      if (t < nextSendAt) {
        if (pumpTimer === null) {
          pumpTimer = setTimeout(() => { pumpTimer = null; pump(); }, Math.max(10, nextSendAt - t));
        }
        return;
      }
      while (queue.length && inflight.size < cfg.maxInFlight) {
        const item = queue.shift();
        if (stats.requestsSent >= cfg.maxRequestsPerSession || stats.charsSent + item.maxChars > cfg.maxCharsPerSession) {
          stats.blockedBudget++;
          stats.clientBudgetExhausted = true;
          continue;
        }
        send(item);
        break; // 每次最多发一条；下一条受 minIntervalMs 约束
      }
    }

    function send(item) {
      inflight.set(item.key, item);
      stats.requestsSent++;
      stats.charsSent += item.plain.length;
      stats.requestsInFlight = inflight.size;
      nextSendAt = now() + cfg.minIntervalMs;
      const ctrl = new AbortController();
      item.ctrl = ctrl;
      controllers.add(ctrl);
      const timer = setTimeout(() => {
        item.timedOut = true;
        try { ctrl.abort(); } catch (e) { }
      }, cfg.timeoutMs);
      const finish = () => {
        clearTimeout(timer);
        controllers.delete(ctrl);
        if (inflight.get(item.key) === item) inflight.delete(item.key);
        stats.requestsInFlight = inflight.size;
        pump();
      };
      let resp;
      try {
        resp = fetch(endpoint.toString(), {
          method: 'POST',
          headers: { 'Content-Type': 'application/json', 'X-GTBox-H2-Token': cfg.token },
          body: JSON.stringify({ v: 1, text: item.plain, maxChars: cfg.maxSourceChars }),
          signal: ctrl.signal,
          cache: 'no-store',
          credentials: 'omit',
          referrerPolicy: 'no-referrer'
        });
      } catch (e) {
        stats.failures++;
        stats.lastError = 'fetch:' + String(e && e.message || e).slice(0, 80);
        markFailed(item.key);
        finish();
        return;
      }
      resp.then((res) => res.json().catch(() => null).then((j) => handleResponse(item, res.status, j)))
        .catch((err) => {
          if (item.abortedByUs) {
            stats.aborts++;
          } else if (item.timedOut) {
            stats.timeouts++;
            stats.lastError = 'timeout';
            markFailed(item.key);
          } else {
            stats.failures++;
            stats.lastError = 'network:' + String(err && err.message || err).slice(0, 80);
            markFailed(item.key);
          }
        })
        .then(finish, finish);
    }

    function handleResponse(item, status, j) {
      if (item.abortedByUs) return; // 已被新消息/关闭取消：即使服务端已返回也不计成功/不缓存
      if (status === 200 && j && j.ok === true && typeof j.text === 'string' && j.text.trim()) {
        const clean = j.text.replace(/[\x00-\x08\x0b\x0c\x0e-\x1f\x7f]/g, ' ').trim();
        if (!clean) { stats.failures++; markFailed(item.key); return; }
        cache.set(item.key, { ok: true, text: clean });
        failedUntil.delete(item.key);
        stats.responsesOk++;
        if (j.usage && typeof j.usage.total_tokens === 'number' && isFinite(j.usage.total_tokens)) stats.providerTokens += j.usage.total_tokens;
        if (j.cached === true) stats.serverCacheHits++;
        const cap = activeCapture;
        if (cap && cap.key === item.key && isStillCurrent(cap)) {
          activeCapture = null;
          stats.restarts++;
          try { cap.win.startMessage(); }
          catch (e) {
            stats.lastError = 'restart:' + String(e && e.message || e).slice(0, 80);
            stats.failures++;
          }
        } else {
          stats.staleResponses++;
        }
        return;
      }
      const code = (j && (j.error || j.code)) ? String(j.error || j.code) : ('http_' + status);
      if (status === 401 || status === 403) {
        stats.authFailed = true;
        stats.failures++;
        stats.lastError = code.slice(0, 80);
        markFailed(item.key);
        return;
      }
      if (status === 429 || code === 'budget_exhausted') {
        stats.serverBudgetExhausted = true;
        stats.blockedBudget++;
        stats.lastError = 'budget_exhausted';
        markFailed(item.key);
        return;
      }
      stats.failures++;
      stats.lastError = (status + ':' + code).slice(0, 80);
      markFailed(item.key);
    }

    function abortAll() {
      for (const it of Array.from(inflight.values())) {
        it.abortedByUs = true;
        try { it.ctrl.abort(); } catch (e) { }
      }
      while (queue.length) { queue.shift(); stats.aborts++; }
      if (pumpTimer !== null) { clearTimeout(pumpTimer); pumpTimer = null; }
    }

    // ---- 外层包装 Window_Message.prototype.startMessage ----
    function patch() {
      if (disposed) return false;
      const WM = window.Window_Message;
      if (!WM || !WM.prototype || typeof WM.prototype.startMessage !== 'function') return false;
      const proto = WM.prototype;
      if (proto.startMessage && proto.startMessage.__h2Wrapped) { wrapped = true; installedProto = proto; return true; }
      const innerStart = proto.startMessage;
      function h2StartMessage() {
        if (disposed || !stats.enabled || !gtEnabled()) return innerStart.apply(this, arguments);
        let rawAll = null;
        try { rawAll = (window.$gameMessage && typeof window.$gameMessage.allText === 'function') ? window.$gameMessage.allText() : null; } catch (e) { rawAll = null; }
        let plain = '';
        try { plain = sanitizeSource(this, rawAll); } catch (e) { plain = ''; }
        const hit = plain ? cache.get(plain) : null;
        const before = gtHits();
        const result = innerStart.apply(this, arguments);
        const after = gtHits();
        if (after !== before) {
          // 预翻字典命中：现有补丁已经翻译并 newPage，本桥完全不介入
          activeCapture = null;
          abortOthers(null);
          return result;
        }
        if (!rawAll || typeof rawAll !== 'string' || !plain) return result;
        if (hit && hit.ok) {
          // 会话缓存命中：首帧绘制前直接换成译文，无英文闪烁、无额外请求
          activeCapture = null;
          abortOthers(plain);
          stats.cacheHits++;
          applyNow(this, rawAll, hit.text);
          return result;
        }
        if (!this._textState) { stats.blockedNoState++; return result; }
        activeCapture = { win: this, rawAll: rawAll, state: this._textState, key: plain, at: now() };
        stats.looked++;
        const neg = failedUntil.get(plain);
        if (neg && neg > now()) { stats.failedDedupe++; return result; }
        if (plain.length < cfg.minSourceChars || plain.length > cfg.maxSourceChars) { stats.blockedLength++; return result; }
        if (sourceRx && !sourceRx.test(plain)) { stats.blockedPattern++; return result; }
        if (inflight.has(plain) || queue.some((q) => q.key === plain)) { stats.dedupeHits++; return result; }
        if (stats.authFailed || stats.serverBudgetExhausted) return result;
        // 客户端会话预算：请求数 / 字符数（缓存命中在此之前返回，不占预算）
        const queuedChars = queue.reduce((a, q) => a + q.plain.length, 0);
        if (stats.requestsSent + queue.length >= cfg.maxRequestsPerSession ||
            stats.charsSent + queuedChars + plain.length > cfg.maxCharsPerSession) {
          stats.blockedBudget++;
          stats.clientBudgetExhausted = true;
          return result;
        }
        if (queue.length >= cfg.maxQueue) { stats.blockedQueue++; return result; }
        abortOthers(plain);
        queue.push({ key: plain, plain: plain, maxChars: plain.length });
        stats.queued++;
        pump();
        return result;
      }
      h2StartMessage.__h2Wrapped = true;
      h2StartMessage.__h2Orig = innerStart;
      proto.startMessage = h2StartMessage;
      installedProto = proto;
      wrapped = true;
      return true;
    }

    function unpatch() {
      try {
        if (installedProto && installedProto.startMessage && installedProto.startMessage.__h2Wrapped) {
          installedProto.startMessage = installedProto.startMessage.__h2Orig;
        }
      } catch (e) { }
      installedProto = null;
      wrapped = false;
      if (retryTimer !== null) { clearInterval(retryTimer); retryTimer = null; }
    }

    function retryPatch() {
      if (retryTimer !== null || disposed) return;
      retryTries = 0;
      retryTimer = setInterval(() => {
        if (disposed || !stats.enabled) { clearInterval(retryTimer); retryTimer = null; return; }
        if (patch()) {
          clearInterval(retryTimer); retryTimer = null;
          stats.ready = true; stats.wrapped = true;
          return;
        }
        if (++retryTries > 240) { clearInterval(retryTimer); retryTimer = null; }
      }, 250);
    }

    function setEnabled(on) {
      on = !!on;
      if (disposed) return false;
      if (on === stats.enabled) return stats.enabled;
      if (on) {
        if (!window.__gtbox || window.__gtbox.installed !== true) {
          stats.notReady++; stats.lastError = 'gtbox-not-installed'; return false;
        }
        if (!endpoint || !tokenOk) {
          stats.misconfigured = true; stats.lastError = 'endpoint-or-token-invalid'; return false;
        }
        stats.enabled = true;
        stats.ready = patch();
        stats.wrapped = wrapped;
        if (!stats.ready) retryPatch();
      } else {
        stats.enabled = false;
        activeCapture = null;
        abortAll();
        unpatch();
        stats.wrapped = false;
      }
      return stats.enabled;
    }

    function dispose() {
      if (disposed) return;
      stats.enabled = false;
      activeCapture = null;
      abortAll();
      unpatch();
      disposed = true;
      cache.clear();
      failedUntil.clear();
      stats.wrapped = false;
      stats.ready = false;
      if (current === api) current = null;
      try { if (window.__gtboxH2 === api) { delete window.__gtboxH2; delete window.__gtboxH2SetEnabled; } } catch (e) { }
    }

    const api = {
      version: VERSION, cfg: cfg, stats: () => stats, dispose: dispose, setEnabled: setEnabled,
      get enabled() { return stats.enabled; },
      cacheSize: () => cache.size,
      cached: (key) => { const h = cache.get(key); return h ? h.text : null; },
      isWrapped: () => wrapped
    };

    if (cfg.enabled) {
      if (!endpoint || !tokenOk) {
        stats.misconfigured = true;
        stats.lastError = !endpoint ? 'endpoint-not-loopback-http' : 'token-too-short';
        return { ok: false, enabled: false, wrapped: false, version: VERSION, error: stats.lastError, api: api };
      }
      if (!window.__gtbox || window.__gtbox.installed !== true) {
        stats.notReady++;
        stats.lastError = 'gtbox-not-installed';
        return { ok: false, enabled: false, wrapped: false, version: VERSION, error: stats.lastError, api: api };
      }
      stats.enabled = true;
      stats.ready = patch();
      stats.wrapped = wrapped;
      if (!stats.ready) retryPatch();
      window.__gtboxH2 = api;
      window.__gtboxH2SetEnabled = (on) => api.setEnabled(on);
    }
    return { ok: true, enabled: stats.enabled, wrapped: wrapped, version: VERSION, api: api };
  }

  function install(raw) {
    try {
      if (current) { try { current.dispose(); } catch (e) { } current = null; }
      const r = createInstance(raw);
      if (r.ok && r.api && r.api.enabled) current = r.api;
      return { ok: r.ok, enabled: r.enabled, wrapped: r.wrapped, version: VERSION, error: r.error || '' };
    } catch (e) {
      return { ok: false, enabled: false, wrapped: false, version: VERSION, error: String(e && e.message || e) };
    }
  }

  window.__gtboxH2Install = install;
  let boot = null;
  try {
    // C# 的 BuildScript 会把下面这个标识符整体替换成 JSON 对象字面量；
    // 本文件原样作为“库模式”加载时它是未定义标识符，ReferenceError 被捕获后不自动安装（默认关闭）。
    let raw = null;
    try { raw = __H2_CONFIG_JSON__; } catch (eRef) { raw = null; }
    if (!raw || typeof raw !== 'object') raw = { autoInstall: false };
    boot = (raw.autoInstall === false)
      ? { ok: true, enabled: false, wrapped: false, version: VERSION, library: true, error: '' }
      : install(raw);
  } catch (e) {
    boot = { ok: false, enabled: false, wrapped: false, version: VERSION, error: 'bad-config' };
  }
  window.__gtboxH2LastReceipt = boot;
  return JSON.stringify(boot);
})()

""";

    /// <summary>生成可执行注入脚本（最后表达式返回安装回执 JSON 字符串）。</summary>
    public static string BuildScript(H2RealtimeOptions? options = null)
    {
        var opt = options ?? new H2RealtimeOptions();
        var json = JsonSerializer.Serialize(opt, JsonOpts);
        return Template.Replace("__H2_CONFIG_JSON__", json);
    }
}

/// <summary>
/// H2 宿主会话：把本机服务端的 <see cref="GTBox.Core.Server.H2RealtimeOptions"/> 与注入页面的客户端桥配置绑定在一起。
/// 持有期间服务端 H2 端点已激活（Enabled=true，Token 为刚轮换的随机会话 token）；
/// Dispose 时禁用端点并清空 token（旧 token 立刻失效）。ToString 永不包含 token 或脚本正文。
/// 注意：同一服务端 options 被新会话接管后，旧会话只能由宿主通过 VM 释放逻辑 Detach，不能直接 Dispose，
/// 否则会误关新会话的端点（见 HostBridge.Release 的引用判断）。
/// </summary>
public sealed class H2RealtimeHostSession : IDisposable
{
    private readonly object _gate = new();
    private GTBox.Core.Server.H2RealtimeOptions? _serverOptions;
    private string? _script;
    private bool _disposed;

    /// <summary>本机 H2 专用端点（只含回环地址与端口，不含 token）。</summary>
    public string Endpoint { get; }
    public int Port { get; }
    /// <summary>按源语言生成的客户端 sourcePattern（只匹配应送实时补译的原文）。</summary>
    public string SourcePattern { get; }

    /// <summary>可执行注入脚本；释放后返回空串。脚本内含本会话 token，绝不能写日志/状态/磁盘。</summary>
    public string Script
    {
        get { lock (_gate) return _disposed ? "" : (_script ?? ""); }
    }

    public bool IsDisposed { get { lock (_gate) return _disposed; } }

    /// <summary>服务端 H2 端点当前是否真的激活（Enabled && 可用 token）。只暴露布尔，不暴露 token。</summary>
    public bool IsActive
    {
        get { lock (_gate) return !_disposed && _serverOptions is { IsActive: true }; }
    }

    /// <summary>当前会话 token 长度（仅长度，供状态/测试断言，不暴露 token 内容）。</summary>
    public int TokenLength
    {
        get { lock (_gate) return _disposed ? 0 : (_serverOptions?.Token.Length ?? 0); }
    }

    internal H2RealtimeHostSession(GTBox.Core.Server.H2RealtimeOptions serverOptions, string script, string endpoint, int port, string sourcePattern)
    {
        _serverOptions = serverOptions;
        _script = script;
        Endpoint = endpoint;
        Port = port;
        SourcePattern = sourcePattern;
    }

    /// <summary>禁用服务端 H2 端点并清空 token / 脚本；可重复调用，返回本次调用是否真正释放。</summary>
    public bool Release()
    {
        lock (_gate)
        {
            if (_disposed) return false;
            _disposed = true;
            _script = null;
            var opts = _serverOptions;
            _serverOptions = null;
            if (opts is not null)
            {
                lock (opts)
                {
                    opts.Enabled = false;
                    opts.Token = "";
                }
            }
            return true;
        }
    }

    public void Dispose() => Release();

    /// <summary>该会话是否仍绑定在这个服务端 options 上（本机翻译服务重启后会换成新实例 → false）。</summary>
    internal bool Owns(GTBox.Core.Server.H2RealtimeOptions options)
    {
        lock (_gate) return !_disposed && ReferenceEquals(_serverOptions, options);
    }

    /// <summary>已被新会话接管时由宿主协调器调用：只丢弃旧脚本与引用，绝不改服务端 options（那是新会话的）。</summary>
    internal void Detach()
    {
        lock (_gate)
        {
            _disposed = true;
            _script = null;
            _serverOptions = null;
        }
    }

    public override string ToString() => IsDisposed
        ? "H2RealtimeHostSession(released)"
        : $"H2RealtimeHostSession(active={IsActive}, endpoint={Endpoint})";
}

/// <summary>
/// H2 宿主接线核心（与 WPF/WebView2 无关，可隔离测试）：
/// 1) 把服务端 <see cref="GTBox.Core.Server.H2RealtimeOptions.RotateToken()"/> 得到的 32 位 hex token 填进客户端桥配置；
/// 2) 生成 <see cref="H2RealtimeBridge.BuildScript"/> 脚本并校验回执；
/// 3) 默认关闭：调用方（VM）未显式开启或后端未运行时根本不会调用 TryBegin。
/// 日志/状态/返回值均不包含 token。
/// </summary>
public static class H2RealtimeHostBridge
{
    public const string TranslatePath = "/h2/translate";

    public static string BuildEndpoint(int port) => $"http://127.0.0.1:{port}/h2/translate";

    /// <summary>
    /// 按源语言选择客户端 sourcePattern（决定哪些未命中原文会送去实时补译）：
    /// 日→中：含假名/汉字/拉丁字母的原文（默认 [A-Za-z]{2,} 会跳过纯日文，这里按 spike 限制改成日文脚本检测）；
    /// 中→外：汉字；韩→外：谚文；其它（含英→中）：默认 [A-Za-z]{2,}。目标语言由服务端 Settings.TargetLang 决定，无需传给客户端。
    /// </summary>
    public static string BuildSourcePattern(string? sourceLang)
    {
        var lang = (sourceLang ?? "").Trim().ToLowerInvariant();
        var primary = lang.Split('-', '_')[0];
        return primary switch
        {
            "ja" or "jp" => @"[\u3040-\u30ff\u4e00-\u9fffA-Za-z]",
            "zh" or "cn" => @"[\u4e00-\u9fff]",
            "ko" or "kr" => @"[\uac00-\ud7af]",
            _ => @"[A-Za-z]{2,}"
        };
    }

    /// <summary>
    /// 开启一次宿主 H2 会话：原子地轮换服务端 token + Enabled=true，并生成对应客户端桥脚本。
    /// 后端未就绪（options 为 null / 端口非法）时返回 null 且不激活任何状态；脚本生成失败会回滚为禁用并清 token。
    /// </summary>
    public static H2RealtimeHostSession? TryBegin(GTBox.Core.Server.H2RealtimeOptions? serverOptions, int port, string? sourceLang)
    {
        if (serverOptions is null || port < 1 || port > 65535) return null;
        var endpoint = BuildEndpoint(port);
        var pattern = BuildSourcePattern(sourceLang);
        lock (serverOptions)
        {
            var token = serverOptions.RotateToken();
            serverOptions.Enabled = true;
            try
            {
                var client = new H2RealtimeOptions
                {
                    Enabled = true,
                    AutoInstall = true,
                    Endpoint = endpoint,
                    Token = token,
                    SourcePattern = pattern
                };
                var script = H2RealtimeBridge.BuildScript(client);
                if (string.IsNullOrEmpty(script) || !script.Contains(endpoint, StringComparison.Ordinal))
                    throw new InvalidOperationException("empty script");
                return new H2RealtimeHostSession(serverOptions, script, endpoint, port, pattern);
            }
            catch
            {
                serverOptions.Enabled = false;
                serverOptions.Token = "";
                return null;
            }
        }
    }

    /// <summary>
    /// 解析 H2RealtimeBridge 脚本在 WebView2 ExecuteScriptAsync 中的返回值（可能是多层 JSON 字符串包裹，或脚本异常 JSON）。
    /// 只接受 ok=true 且 enabled=true 的回执；wrapped=false 表示 Window_Message 原型尚未加载，客户端会自行重试挂载
    /// （宿主可记已安装并显示“等待引擎加载”）。out error 只含受限错误码（小写字母/数字/_/-），不回显页面数据/配置/token。
    /// </summary>
    public static bool TryParseReceipt(string? raw, out bool ok, out bool enabled, out bool wrapped, out string error)
    {
        ok = false; enabled = false; wrapped = false; error = "";
        var text = RuntimeInjectionReceipt.Unwrap(raw);
        if (string.IsNullOrWhiteSpace(text)) { error = "empty_receipt"; return false; }
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) { error = "bad_receipt"; return false; }
            var root = doc.RootElement;
            // WebView2 在脚本异常时返回 {"exceptionDetails":...}：直接判为坏回执，不采信其中任何字段。
            if (root.TryGetProperty("exceptionDetails", out _)) { error = "bad_receipt"; return false; }
            ok = root.TryGetProperty("ok", out var okEl) && okEl.ValueKind == JsonValueKind.True;
            enabled = root.TryGetProperty("enabled", out var enEl) && enEl.ValueKind == JsonValueKind.True;
            wrapped = root.TryGetProperty("wrapped", out var wrEl) && wrEl.ValueKind == JsonValueKind.True;
            if (root.TryGetProperty("error", out var errEl) && errEl.ValueKind == JsonValueKind.String)
            {
                var rawErr = errEl.GetString() ?? "";
                var sb = new StringBuilder();
                foreach (var c in rawErr)
                {
                    if (sb.Length >= 40) break;
                    if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-') sb.Append(c);
                }
                error = sb.ToString();
            }
            if (!ok && error.Length == 0) error = "not_ok";
            if (ok && !enabled && error.Length == 0) error = "not_enabled";
            return ok && enabled;
        }
        catch (JsonException)
        {
            error = "bad_receipt";
            return false;
        }
    }
}
