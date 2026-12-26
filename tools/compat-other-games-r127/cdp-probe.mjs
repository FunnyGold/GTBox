// G2.2 pilot probe: uses only Node built-ins and a localhost CDP endpoint.
// Stages: HTTP discovery -> Runtime.evaluate in-page marker -> GTBox-style
// Page.addScriptToEvaluateOnNewDocument + Page.reload marker. No translation,
// no save/UI interactions, no gameplay clicks.
import fs from 'node:fs';
import path from 'node:path';
import net from 'node:net';

const argv = process.argv.slice(2);
const opt = {};
for (let i = 0; i < argv.length; i++) {
  if (argv[i].startsWith('--')) opt[argv[i].slice(2)] = argv[i + 1]?.startsWith('--') ? true : argv[++i];
}
const port = Number(opt.port);
const sample = opt.sample;
const outDir = opt.outDir;
const waitMs = Number(opt.waitMs || 45000);
if (!port || !sample || !outDir) {
  console.error('usage: node cdp-probe.mjs --port N --sample NAME --outDir DIR [--waitMs N]');
  process.exit(64);
}
fs.mkdirSync(outDir, { recursive: true });
const resultPath = path.join(outDir, `${sample}-cdp-result.json`);
const startedAt = new Date().toISOString();
const report = {
  sample, port, startedAt, stage: 'init',
  discovery: { attempts: [], tcpEverOpen: false, httpEverAnswered: false },
  errors: [], evidence: {},
};
const save = () => fs.writeFileSync(resultPath, JSON.stringify(report, null, 2), 'utf8');
const now = () => new Date().toISOString();
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const redact = (s) => String(s || '').replace(/(webSocketDebuggerUrl|devtoolsFrontendUrl)("?\s*[:=]\s*"?)([^",\s]+)/g, '$1$2<redacted-in-log>');

function tcpProbe(p, timeout = 700) {
  return new Promise((resolve) => {
    const sock = net.connect({ host: '127.0.0.1', port: p });
    let done = false;
    const finish = (v) => { if (!done) { done = true; sock.destroy(); resolve(v); } };
    sock.setTimeout(timeout, () => finish({ open: false, reason: 'timeout' }));
    sock.once('connect', () => finish({ open: true }));
    sock.once('error', (e) => finish({ open: false, reason: e.code || e.message }));
  });
}
async function httpGetJson(p, pathname, timeoutMs = 1500) {
  const ac = new AbortController();
  const timer = setTimeout(() => ac.abort(), timeoutMs);
  try {
    const r = await fetch(`http://127.0.0.1:${p}${pathname}`, { signal: ac.signal, headers: { Accept: 'application/json' } });
    const text = await r.text();
    let json = null; let parseError = null;
    try { json = JSON.parse(text); } catch (e) { parseError = e.message; }
    return { status: r.status, json, parseError, textSnippet: text.slice(0, 500) };
  } catch (e) {
    return { error: e.name === 'AbortError' ? 'abort(timeout)' : (e.cause?.code || e.message) };
  } finally { clearTimeout(timer); }
}

save();
// ---------- 1. HTTP discovery polling ----------
const deadline = Date.now() + waitMs;
let version = null;
let targets = null;
while (Date.now() < deadline) {
  const tcp = await tcpProbe(port);
  if (tcp.open) report.discovery.tcpEverOpen = true;
  let ver = null; let list = null;
  if (tcp.open) {
    ver = await httpGetJson(port, '/json/version');
    list = await httpGetJson(port, '/json/list');
    if (ver.status === 200 || list.status === 200) report.discovery.httpEverAnswered = true;
  }
  report.discovery.attempts.push({
    at: now(), elapsedMs: Date.now() - Date.parse(startedAt), tcpOpen: tcp.open, tcpReason: tcp.reason,
    versionStatus: ver?.status ?? null, versionError: ver?.error ?? ver?.parseError ?? null,
    listStatus: list?.status ?? null, listError: list?.error ?? list?.parseError ?? null,
    listTargetCount: Array.isArray(list?.json) ? list.json.length : null,
  });
  if (report.discovery.attempts.length % 10 === 0) save();
  if (Array.isArray(list?.json) && list.status === 200) {
    targets = list.json; version = ver?.json ?? null;
    report.discovery.elapsedToHttpMs = Date.now() - Date.parse(startedAt);
    break;
  }
  await sleep(400);
}
save();
if (!targets) {
  report.stage = 'no-cdp';
  report.errors.push(`No CDP HTTP response within ${waitMs} ms`);
  report.finishedAt = now(); save();
  console.log(JSON.stringify({ sample, stage: report.stage, tcpEverOpen: report.discovery.tcpEverOpen, attempts: report.discovery.attempts.length }));
  process.exit(2);
}
report.evidence.version = version ? {
  Browser: version.Browser, 'Protocol-Version': version['Protocol-Version'], 'User-Agent': version['User-Agent'],
  'V8-Version': version['V8-Version'], 'WebKit-Version': version['WebKit-Version'],
} : null;
report.evidence.targets = targets.map((t) => ({ id: t.id, type: t.type, title: t.title, url: t.url, description: t.description }));
const page = targets.find((t) => t.type === 'page' && /^file:\/\//i.test(t.url || '')) || targets.find((t) => t.type === 'page');
if (!page || !page.webSocketDebuggerUrl) {
  report.stage = 'no-page-target';
  report.errors.push('CDP answered but no page target with webSocketDebuggerUrl was present');
  report.finishedAt = now(); save(); process.exit(2);
}
report.evidence.selectedTarget = { id: page.id, type: page.type, title: page.title, url: page.url };
report.stage = 'ws-connect';
save();

// ---------- 2. Minimal CDP WebSocket client ----------
let ws; let nextId = 1; const pending = new Map();
const wsUrl = page.webSocketDebuggerUrl;
if (!/^ws:\/\/127\.0\.0\.1:\d+\//.test(wsUrl)) throw new Error('refusing non-loopback websocket URL');
await new Promise((resolve, reject) => {
  ws = new WebSocket(wsUrl);
  ws.addEventListener('open', resolve, { once: true });
  ws.addEventListener('error', () => reject(new Error('WebSocket connection error')), { once: true });
});
const events = { runtimeExceptions: 0, consoleErrors: 0 };
ws.addEventListener('message', (ev) => {
  let msg; try { msg = JSON.parse(typeof ev.data === 'string' ? ev.data : Buffer.from(ev.data).toString('utf8')); } catch { return; }
  if (msg.id && pending.has(msg.id)) {
    const { resolve, reject, timer } = pending.get(msg.id); pending.delete(msg.id); clearTimeout(timer);
    if (msg.error) reject(new Error(`${msg.error.code}: ${msg.error.message}`)); else resolve(msg.result);
  } else if (msg.method === 'Runtime.exceptionThrown') events.runtimeExceptions++;
  else if (msg.method === 'Runtime.consoleAPICalled' && msg.params?.type === 'error') events.consoleErrors++;
});
ws.addEventListener('close', () => { for (const { reject } of pending.values()) reject(new Error('CDP socket closed')); pending.clear(); });
function send(method, params = {}, timeoutMs = 12000) {
  return new Promise((resolve, reject) => {
    const id = nextId++;
    const timer = setTimeout(() => { pending.delete(id); reject(new Error(`CDP timeout ${method}`)); }, timeoutMs);
    pending.set(id, { resolve, reject, timer });
    ws.send(JSON.stringify({ id, method, params }));
  });
}
async function evalRaw(expression, timeoutMs = 10000) {
  const r = await send('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true, userGesture: false }, timeoutMs);
  if (r.exceptionDetails) throw new Error('Runtime.evaluate exception: ' + (r.exceptionDetails.exception?.description || r.exceptionDetails.text));
  return r.result?.value;
}
const readStateExpr = `JSON.stringify((() => {
  const out = {};
  try {
    out.href = location.href; out.title = document.title; out.readyState = document.readyState;
    out.bodyText = ((document.body && document.body.innerText) || '').replace(/\\s+/g, ' ').trim().slice(0, 600);
    out.bodyTextLength = ((document.body && document.body.innerText) || '').length;
    out.types = {
      SceneManager: typeof SceneManager, Graphics: typeof Graphics, nw: typeof nw,
      require: typeof require, process: typeof process, DataManager: typeof DataManager,
      Window_Base: typeof Window_Base, Bitmap: typeof Bitmap
    };
    try {
      out.sceneClass = (typeof SceneManager !== 'undefined' && SceneManager._scene) ? (SceneManager._scene.constructor && SceneManager._scene.constructor.name) : null;
    } catch (e) { out.sceneError = String(e && e.message || e); }
    try {
      if (typeof Graphics !== 'undefined') out.graphics = { width: Graphics.width, height: Graphics.height, boxWidth: Graphics.boxWidth, boxHeight: Graphics.boxHeight, frameCount: Graphics.frameCount };
    } catch (e) { out.graphicsError = String(e && e.message || e); }
    try {
      const v = (typeof process !== 'undefined' && process.versions) ? process.versions : (typeof nw !== 'undefined' && nw.process ? nw.process.versions : null);
      if (v) out.processVersions = { nw: v.nw, chromium: v.chromium, node: v.node, v8: v.v8, nwapi: v['nwapi'] };
      if (typeof nw !== 'undefined' && nw.App && nw.App.manifest) out.manifest = { name: nw.App.manifest.name, main: nw.App.manifest.main, title: nw.App.manifest.window && nw.App.manifest.window.title, chromiumArgs: nw.App.manifest['chromium-args'] };
    } catch (e) { out.versionReadError = String(e && e.message || e); }
    out.injected = {
      globalMarker: typeof window.__gtPilot !== 'undefined' ? window.__gtPilot : null,
      overlayPresent: !!document.getElementById('gtbox-r127-pilot-marker'),
      overlayText: document.getElementById('gtbox-r127-pilot-marker')?.textContent ?? null,
      sceneMarker: out.sceneClass ? (SceneManager._scene.__gtPilotMarker ?? null) : null,
      preloadMarker: typeof window.__gtPilotPreload !== 'undefined' ? window.__gtPilotPreload : null,
      preloadOverlayPresent: !!document.getElementById('gtbox-r127-preload-marker'),
      preloadOverlayText: document.getElementById('gtbox-r127-preload-marker')?.textContent ?? null
    };
  } catch (e) { out.topLevelError = String(e && e.stack || e); }
  return out;
})())`;
async function state() { return JSON.parse(await evalRaw(readStateExpr, 15000)); }
async function screenshot(filename) {
  try {
    const shot = await send('Page.captureScreenshot', { format: 'png', fromSurface: true, captureBeyondViewport: false }, 15000);
    const fp = path.join(outDir, filename);
    const buf = Buffer.from(shot.data, 'base64');
    fs.writeFileSync(fp, buf);
    return { ok: true, file: fp, bytes: buf.length, base64Sha256: null };
  } catch (e) { return { ok: false, error: e.message }; }
}

try {
  await send('Page.enable'); await send('Runtime.enable');
  report.stage = 'waiting-game-boot';
  let s0 = await state();
  report.evidence.firstState = s0;
  let sceneAtMs = null; const bootDeadline = Date.now() + 30000;
  while (Date.now() < bootDeadline) {
    if (s0.sceneClass && s0.sceneClass !== 'Scene_Boot') { sceneAtMs = Date.now() - Date.parse(startedAt); break; }
    await sleep(500);
    s0 = await state();
  }
  if (!sceneAtMs) sceneAtMs = null;
  await sleep(1200);
  report.evidence.initial = await state();
  report.evidence.sceneNonBootObservedAtMs = sceneAtMs;
  report.evidence.beforeScreenshot = await screenshot(`${sample}-before.png`);
  await sleep(300);
  save();

  // ---------- 3. In-page JS write: global marker + DOM overlay + title + SceneManager._scene property ----------
  report.stage = 'inpage-inject';
  const inpageExpr = `JSON.stringify((() => {
    const id = 'gtbox-r127-pilot-marker';
    let el = document.getElementById(id);
    if (!el) {
      el = document.createElement('div'); el.id = id; el.textContent = 'GTBox R127 CDP PILOT';
      el.style.cssText = 'position:fixed;left:16px;top:16px;z-index:2147483647;padding:10px 16px;background:#0a7d32;color:#fff;font:bold 22px monospace;border:3px solid #ff0;border-radius:6px;pointer-events:none';
      document.body.appendChild(el);
    }
    const titleBefore = document.title;
    document.title = 'GTBOX_R127_CDP_OK | ' + titleBefore;
    window.__gtPilot = { marker: 'GTBOX_R127_CDP_OK', at: Date.now(), titleBefore, href: location.href };
    let scenePatched = false, sceneClass = null, sceneError = null;
    try {
      if (typeof SceneManager !== 'undefined' && SceneManager._scene) {
        SceneManager._scene.__gtPilotMarker = 'GTBOX_R127_SCENE_PATCH_OK';
        scenePatched = SceneManager._scene.__gtPilotMarker === 'GTBOX_R127_SCENE_PATCH_OK';
        sceneClass = SceneManager._scene.constructor.name;
      }
    } catch (e) { sceneError = String(e && e.message || e); }
    const r = el.getBoundingClientRect();
    return { domAdded: !!document.getElementById(id), overlayText: el.textContent, overlayRect: { x: r.x, y: r.y, width: r.width, height: r.height }, titleBefore, titleAfter: document.title, marker: window.__gtPilot.marker, scenePatched, sceneClass, sceneError };
  })())`;
  report.evidence.inpageWriteResult = JSON.parse(await evalRaw(inpageExpr, 10000));
  await sleep(700);
  report.evidence.afterInpage = await state();
  report.evidence.afterScreenshot = await screenshot(`${sample}-after.png`);
  save();

  // ---------- 4. GTBox-style preload: Page.addScriptToEvaluateOnNewDocument + Page.reload ----------
  report.stage = 'preload-inject';
  const preloadSource = `(function () {
    window.__gtPilotPreload = { marker: 'GTBOX_R127_PRELOAD_OK', at: Date.now(), href: location.href };
    function paint() {
      if (document.getElementById('gtbox-r127-preload-marker')) return;
      var el = document.createElement('div');
      el.id = 'gtbox-r127-preload-marker';
      el.textContent = 'GTBox R127 PRELOAD OK';
      el.style.cssText = 'position:fixed;left:16px;bottom:16px;z-index:2147483647;padding:10px 16px;background:#5b168c;color:#fff;font:bold 22px monospace;border:3px solid #0ff;border-radius:6px;pointer-events:none';
      (document.body || document.documentElement).appendChild(el);
    }
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', paint, { once: true }); else paint();
  })();`;
  const added = await send('Page.addScriptToEvaluateOnNewDocument', { source: preloadSource });
  report.evidence.preloadScriptIdentifier = added?.identifier ?? null;
  report.stage = 'reloading';
  await send('Page.reload', { ignoreCache: false });
  await sleep(1800);
  let sReload = null; const reloadDeadline = Date.now() + 30000;
  while (Date.now() < reloadDeadline) {
    try { sReload = await state(); } catch (e) { sReload = null; }
    if (sReload && sReload.injected?.preloadMarker && sReload.sceneClass && sReload.sceneClass !== 'Scene_Boot') break;
    await sleep(500);
  }
  await sleep(1000);
  report.evidence.afterReload = sReload || await state();
  report.evidence.reloadScreenshot = await screenshot(`${sample}-preload-after-reload.png`);
  if (added?.identifier) {
    try { await send('Page.removeScriptToEvaluateOnNewDocument', { identifier: added.identifier }); report.evidence.preloadRemoved = true; }
    catch (e) { report.evidence.preloadRemoved = false; report.evidence.preloadRemoveError = e.message; }
  }
  report.stage = 'done';
  report.evidence.cdpEvents = events;
  report.finishedAt = now(); save();
  const summary = {
    sample, stage: report.stage, httpMs: report.discovery.elapsedToHttpMs, version: report.evidence.version, page: report.evidence.selectedTarget,
    firstTypes: s0?.types, initialScene: report.evidence.initial?.sceneClass, initialTitle: report.evidence.initial?.title,
    processVersions: report.evidence.initial?.processVersions,
    inpage: report.evidence.afterInpage?.injected, reloadScene: report.evidence.afterReload?.sceneClass,
    reloadPreload: report.evidence.afterReload?.injected, screenshots: [report.evidence.beforeScreenshot, report.evidence.afterScreenshot, report.evidence.reloadScreenshot].map((x) => ({ ok: x?.ok, file: x?.file, bytes: x?.bytes })),
  };
  console.log(JSON.stringify(summary, null, 2));
} catch (e) {
  report.errors.push(String(e && e.stack || e));
  report.stage = report.stage + '-failed';
  report.evidence.cdpEvents = events;
  report.finishedAt = now(); save();
  try { report.evidence.failureScreenshot = await screenshot(`${sample}-failure.png`); save(); } catch { }
  console.error(JSON.stringify({ sample, stage: report.stage, error: String(e && e.message || e), resultPath }));
  process.exitCode = 3;
} finally {
  try { if (ws && ws.readyState === WebSocket.OPEN) ws.close(); } catch { }
}
