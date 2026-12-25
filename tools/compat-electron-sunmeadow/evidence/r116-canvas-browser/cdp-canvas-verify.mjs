// R116：真实 Microsoft Edge (Chromium) headless + CDP addScriptToEvaluateOnNewDocument 注入验证 Canvas2D hook。
// 不使用 Node vm；页面内不执行任何 mock；仅用 Node 驱动真实浏览器。
import { spawn } from 'node:child_process';
import net from 'node:net';
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const AUDIT = HERE;
const REPO = 'H:\\File\\DeepSeek\\GTBox';
const EV = path.join(REPO, 'tools', 'compat-electron-sunmeadow', 'evidence', 'r116-canvas-browser');
const SHOTS = path.join(AUDIT, 'shots');
const PROFILE = path.join(AUDIT, 'profile');
const EDGE = 'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe';
const TEST_URL = 'file:///' + path.join(AUDIT, 'test.html').replaceAll('\\', '/');
const INJECTION_FILE = path.join(AUDIT, 'gen', 'out', 'injection.js');
const OUT_JSON = path.join(AUDIT, 'run.json');
fs.mkdirSync(SHOTS, { recursive: true });
fs.mkdirSync(EV, { recursive: true });
fs.mkdirSync(PROFILE, { recursive: true });

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
function sha256(buf) { return crypto.createHash('sha256').update(buf).digest('hex'); }
function getFreePort() {
  return new Promise((resolve, reject) => {
    const s = net.createServer();
    s.once('error', reject);
    s.listen(0, '127.0.0.1', () => { const { port } = s.address(); s.close(() => resolve(port)); });
  });
}
async function edgeVersion() {
  try { const { execFileSync } = await import('node:child_process'); return execFileSync('powershell.exe', ['-NoProfile', '-Command', `(Get-Item '${EDGE}').VersionInfo.FileVersion`], { encoding: 'utf8' }).trim(); } catch { return null; }
}

const nativePrelude = `(() => {
  // 先于 RuntimeInjection 脚本执行：只保存未 hook 的原生 Canvas2D 文本函数，供页面直绘英文基线/中文期望参考。
  const p = CanvasRenderingContext2D.prototype;
  window.__nativeCanvas = { fillText: p.fillText, strokeText: p.strokeText, measureText: p.measureText, capturedAt: performance.now() };
})();`;

class Cdp {
  constructor(ws) { this.ws = ws; this.next = 1; this.pending = new Map(); this.events = []; this.closed = false;
    ws.addEventListener('message', (ev) => { let m; try { m = JSON.parse(ev.data); } catch { return; }
      if (m.id && this.pending.has(m.id)) { const { resolve, reject } = this.pending.get(m.id); this.pending.delete(m.id); if (m.error) reject(new Error(m.error.message + ' ' + JSON.stringify(m.error))); else resolve(m.result); }
      else if (m.method) { this.events.push(m); } });
    ws.addEventListener('close', () => { this.closed = true; for (const { reject } of this.pending.values()) reject(new Error('CDP closed')); this.pending.clear(); });
  }
  send(method, params = {}) { if (this.closed) return Promise.reject(new Error('CDP already closed')); const id = this.next++; return new Promise((resolve, reject) => { this.pending.set(id, { resolve, reject }); this.ws.send(JSON.stringify({ id, method, params })); }); }
  async eval(expression, awaitPromise = false) {
    const r = await this.send('Runtime.evaluate', { expression, returnByValue: true, awaitPromise });
    if (r.exceptionDetails) throw new Error('evaluate exception: ' + JSON.stringify(r.exceptionDetails).slice(0, 800));
    return r.result.value;
  }
}

async function launch(port) {
  const args = [
    '--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${PROFILE}`,
    '--no-first-run', '--no-default-browser-check', '--disable-extensions', '--disable-sync',
    '--disable-background-networking', '--disable-component-update', '--disable-crash-reporter',
    '--disable-features=Translate,msEdgeTranslate', '--window-size=1200,820', '--force-device-scale-factor=1',
    '--hide-scrollbars', '--remote-allow-origins=*', '--allow-file-access-from-files', 'about:blank'
  ];
  const logOut = fs.openSync(path.join(AUDIT, 'edge-stderr.log'), 'w');
  const child = spawn(EDGE, args, { stdio: ['ignore', logOut, logOut], windowsHide: true });
  let exited = null;
  child.once('exit', (code, signal) => { exited = { code, signal }; });
  let info = null;
  for (let i = 0; i < 100; i++) {
    if (exited) throw new Error('Edge exited early: ' + JSON.stringify(exited));
    try { const res = await fetch(`http://127.0.0.1:${port}/json/version`); if (res.ok) { info = await res.json(); break; } } catch { }
    await sleep(200);
  }
  if (!info) throw new Error('Edge DevTools endpoint did not come up on port ' + port);
  return { child, args, info, exited: () => exited };
}

async function main() {
  const port = await getFreePort();
  const launched = await launch(port);
  const { child, args, info } = launched;
  let ws = null; let cdp = null; let hardExit = false;
  const result = {
    startedAt: new Date().toISOString(), mode: 'real-microsoft-edge-headless+cdp', notNodeVm: true,
    edgePath: EDGE, edgeFileVersion: await edgeVersion(), browser: info.Browser, protocolVersion: info['Protocol-Version'], userAgent: info['User-Agent'],
    debugPort: port, launchArgs: args, profileDir: PROFILE, testUrl: TEST_URL, auditDir: AUDIT,
    injectionFile: INJECTION_FILE,
    injectionMethod: 'Page.addScriptToEvaluateOnNewDocument (prelude first, then RuntimeInjection.BuildScript), then Page.navigate file:// test.html',
  };
  try {
    // 找到 about:blank 页面 target
    let target = null;
    for (let i = 0; i < 30; i++) {
      const list = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json();
      target = list.find((t) => t.type === 'page');
      if (target) break; await sleep(200);
    }
    if (!target) throw new Error('no page target');
    result.target = { id: target.id, type: target.type, url: target.url };
    ws = new WebSocket(target.webSocketDebuggerUrl);
    await new Promise((resolve, reject) => { ws.addEventListener('open', resolve, { once: true }); ws.addEventListener('error', () => reject(new Error('ws error')), { once: true }); });
    cdp = new Cdp(ws);
    await cdp.send('Page.enable'); await cdp.send('Runtime.enable'); await cdp.send('Log.enable');

    const injectSrc = fs.readFileSync(INJECTION_FILE, 'utf8');
    result.injection = { file: INJECTION_FILE, bytes: Buffer.byteLength(injectSrc, 'utf8'), chars: injectSrc.length, sha256: sha256(Buffer.from(injectSrc, 'utf8')) };
    const pre1 = await cdp.send('Page.addScriptToEvaluateOnNewDocument', { source: nativePrelude });
    const pre2 = await cdp.send('Page.addScriptToEvaluateOnNewDocument', { source: injectSrc });
    result.injection.preludeIdentifier = pre1.identifier; result.injection.scriptIdentifier = pre2.identifier;
    result.injection.registeredBeforeNavigate = true;

    // 重新载入新文档，确保两个脚本在 document-start（页面任何脚本之前）执行。
    await cdp.send('Page.navigate', { url: TEST_URL });
    let loaded = false;
    for (let i = 0; i < 100; i++) { if (await cdp.eval('document.readyState').catch(() => '') === 'complete') { loaded = true; break; } await sleep(100); }
    result.pageLoaded = loaded;
    result.documentUrl = await cdp.eval('location.href');
    result.probeError = await cdp.eval('window.__probeError || null');
    if (result.probeError) throw new Error('page probe error: ' + result.probeError);
    result.pageTitle = await cdp.eval('document.title');
    const canvasInfo = JSON.parse(await cdp.eval(`JSON.stringify((()=>{const c=document.getElementById('stage');return {id:c.id,width:c.width,height:c.height,clientWidth:c.clientWidth,clientHeight:c.clientHeight,rect:c.getBoundingClientRect().toJSON(),dpr:window.devicePixelRatio,visibility:document.visibilityState,hasFocus:document.hasFocus(),ua:navigator.userAgent,vendor:navigator.vendor}})())`));
    result.canvas = canvasInfo;

    async function waitFrames(n = 4, timeoutMs = 8000) {
      const start = await cdp.eval('window.__frames || 0');
      const t0 = Date.now();
      while (Date.now() - t0 < timeoutMs) {
        const f = await cdp.eval('window.__frames || 0');
        if (f >= start + n) return { startFrame: start, endFrame: f, waitedMs: Date.now() - t0 };
        await sleep(50);
      }
      throw new Error('frames did not advance (rAF stalled)');
    }
    async function snapshot(tag) {
      await sleep(80);
      const data = JSON.parse(await cdp.eval(`JSON.stringify({
        statsRaw: window.__gtboxStats(),
        frames: window.__frames,
        lastDraw: window.__lastDraw,
        lastMeasure: window.__lastMeasure,
        nativeWidths: window.__nativeWidths,
        hookAtPageScriptStart: window.__hookAtPageScriptStart,
        protoStillPatched: !!CanvasRenderingContext2D.prototype.__gtboxCanvasPatched,
        fillTextIsWrapper: !!(CanvasRenderingContext2D.prototype.__gtboxCanvasState && CanvasRenderingContext2D.prototype.fillText === CanvasRenderingContext2D.prototype.__gtboxCanvasState.wrappers.fillText),
        stageDataUrl: document.getElementById('stage').toDataURL('image/png'),
        domText: document.body.innerText,
        domCanvasCount: document.querySelectorAll('canvas').length
      })`));
      const png = Buffer.from(data.stageDataUrl.replace(/^data:image\/png;base64,/, ''), 'base64');
      const pngPath = path.join(SHOTS, `${tag}-canvas.png`);
      fs.writeFileSync(pngPath, png);
      const shot = await cdp.send('Page.captureScreenshot', { format: 'png', clip: { x: 0, y: 0, width: canvasInfo.width, height: canvasInfo.height, scale: 1 }, captureBeyondViewport: false });
      const shotBuf = Buffer.from(shot.data, 'base64');
      const shotPath = path.join(SHOTS, `${tag}-screenshot.png`);
      fs.writeFileSync(shotPath, shotBuf);
      return { tag, ...data, stageDataUrl: undefined, canvasPng: { path: pngPath, bytes: png.length, sha256: sha256(png) }, screenshotPng: { path: shotPath, bytes: shotBuf.length, sha256: sha256(shotBuf) } };
    }

    const w0 = await waitFrames(10);
    result.initialFramesWait = w0;
    const on1 = await snapshot('01-enabled');
    on1.stats = JSON.parse(on1.statsRaw);

    // 独立参考画布（原生函数直绘、不经过 hook）导出 PNG。
    const refs = JSON.parse(await cdp.eval(`JSON.stringify({ baseline: window.__baseline.dataUrl, expected: window.__expected.dataUrl })`));
    const baselinePng = Buffer.from(refs.baseline.replace(/^data:image\/png;base64,/, ''), 'base64');
    const expectedPng = Buffer.from(refs.expected.replace(/^data:image\/png;base64,/, ''), 'base64');
    fs.writeFileSync(path.join(SHOTS, '00-baseline-english-native.png'), baselinePng);
    fs.writeFileSync(path.join(SHOTS, '00-expected-chinese-native.png'), expectedPng);
    result.nativeReferences = {
      baselineEnglish: { path: path.join(SHOTS, '00-baseline-english-native.png'), bytes: baselinePng.length, sha256: sha256(baselinePng) },
      expectedChinese: { path: path.join(SHOTS, '00-expected-chinese-native.png'), bytes: expectedPng.length, sha256: sha256(expectedPng) },
      widths: JSON.parse(await cdp.eval('JSON.stringify(window.__nativeWidths)')),
    };

    // disable：已有像素不可撤回，因此等游戏自己的 rAF 重绘后，画布应回到英文。
    const statsBeforeDisable = JSON.parse(await cdp.eval('window.__gtboxStats()'));
    const disableReturn = await cdp.eval('window.__gtboxSetEnabled(false)');
    const w1 = await waitFrames(5);
    await sleep(100);
    const off = await snapshot('02-disabled');
    off.stats = JSON.parse(off.statsRaw);
    off.enabledReturn = disableReturn; off.framesWait = w1;

    // re-enable：同一 wrapper 立即恢复译文绘制，不重注入。
    const enableReturn = await cdp.eval('window.__gtboxSetEnabled(true)');
    const w2 = await waitFrames(5);
    await sleep(100);
    const on2 = await snapshot('03-reenabled');
    on2.stats = JSON.parse(on2.statsRaw);
    on2.enabledReturn = enableReturn; on2.framesWait = w2;

    // 额外直接探针：同一字体下，hook 的 measureText 与原生中/英文宽度比较（通过页面里的 baseline ctx 调原生函数）。
    result.measureProbe = JSON.parse(await cdp.eval(`JSON.stringify((()=>{
      const ctx = window.__baseline.canvas.getContext('2d');
      ctx.font = '28px Arial';
      const n = window.__nativeCanvas;
      const hook = ctx.measureText('Options').width;
      const nativeEn = n.measureText.call(ctx, 'Options').width;
      const nativeZh = n.measureText.call(ctx, '选项').width;
      const direct = window.__lastMeasure ? window.__lastMeasure.width : null;
      return { hookMeasureOptions: hook, nativeMeasureEnglishOptions: nativeEn, nativeMeasureChineseOptions: nativeZh, lastFrameMeasure: direct,
        hookEqualsNativeZh: Math.abs(hook - nativeZh) < 1e-9, hookDiffersFromEnglish: Math.abs(hook - nativeEn) > 1,
        widthBar_english: window.__nativeWidths.englishOptions, widthBar_chinese: window.__nativeWidths.chineseOptions };
    })())`));

    // 收集页面 console/异常事件（仅记录，不解释为成功）。
    result.consoleEvents = cdp.events.filter((e) => e.method === 'Runtime.consoleAPICalled').map((e) => ({ type: e.params.type, args: (e.params.args || []).map((a) => a.value ?? a.description).slice(0, 5) }));
    result.exceptionEvents = cdp.events.filter((e) => e.method === 'Runtime.exceptionThrown').map((e) => ({ text: e.params.exceptionDetails && e.params.exceptionDetails.text, description: e.params.exceptionDetails && e.params.exceptionDetails.exception && e.params.exceptionDetails.exception.description }));
    result.logEntries = cdp.events.filter((e) => e.method === 'Log.entryAdded').map((e) => ({ level: e.params.entry.level, text: e.params.entry.text, source: e.params.entry.source }));

    result.snapshots = {
      enabledInitial: on1,
      disabled: { ...off, statsBeforeDisable },
      reenabled: on2,
    };
    result.checks = {
      statsInstalled: on1.stats.installed === true,
      enginePatchRequestedFalse: on1.stats.enginePatchRequested === false,
      canvasHookInstalled: on1.stats.canvasHookInstalled === true,
      hookInstalledBeforePageScript: on1.hookAtPageScriptStart.installed === true && on1.hookAtPageScriptStart.protoPatched === true && on1.hookAtPageScriptStart.protoMethodsAreWrappers === true,
      canvasCallsPositive: on1.stats.canvasCalls > 0,
      canvasFillHitsPositive: on1.stats.canvasFillHits > 0,
      canvasStrokeHitsPositive: on1.stats.canvasStrokeHits > 0,
      canvasMeasureHitsPositive: on1.stats.canvasMeasureHits > 0,
      canvasHitsEqFillPlusStroke: on1.stats.canvasHits === on1.stats.canvasFillHits + on1.stats.canvasStrokeHits,
      rafMultipleFrames: on1.frames >= 10,
      // 注意：禁用后游戏 rAF 仍在运行，canvasCalls 会继续按直通次数增长；hits 必须与“调用禁用前一刻”的读数比较。
      disabledStopsDrawingHits: off.stats.canvasFillHits === statsBeforeDisable.canvasFillHits && off.stats.canvasStrokeHits === statsBeforeDisable.canvasStrokeHits && off.stats.canvasMeasureHits === statsBeforeDisable.canvasMeasureHits && off.stats.canvasHits === statsBeforeDisable.canvasHits && off.stats.canvasCalls > statsBeforeDisable.canvasCalls && off.stats.enabled === false,
      reenabledResumesDrawingHits: on2.stats.canvasFillHits > off.stats.canvasFillHits && on2.stats.canvasStrokeHits > off.stats.canvasStrokeHits && on2.stats.canvasMeasureHits > off.stats.canvasMeasureHits && on2.stats.enabled === true,
      wrapperNotStackedAfterToggle: on2.fillTextIsWrapper === true && on2.protoStillPatched === true,
      measureHookEqualsNativeChinese: result.measureProbe.hookEqualsNativeZh === true,
      measureHookDiffersFromEnglish: result.measureProbe.hookDiffersFromEnglish === true,
      domOnlyHasStageCanvas: on1.domCanvasCount === 1,
      noBodyDomTextSmuggling: on1.domText.trim() === '',
      noPageExceptions: result.exceptionEvents.length === 0,
    };
    // 单帧预期增量自检：正常帧 = 5 fill 命中 + 1 miss + 1 纯数字直通 + 1 stroke + 1 measure + 1 measure 探针? 不做严格等式，仅记录增量。
    result.perFrameDeltas = {
      enabledFrames: on1.frames,
      fillHitsPerFrame: on1.stats.canvasFillHits / on1.frames,
      strokeHitsPerFrame: on1.stats.canvasStrokeHits / on1.frames,
      measureHitsPerFrame: on1.stats.canvasMeasureHits / on1.frames,
      canvasCallsPerFrame: on1.stats.canvasCalls / on1.frames,
      canvasMissesPerFrame: on1.stats.canvasMisses / on1.frames,
    };
    result.finishedAt = new Date().toISOString();
    fs.writeFileSync(OUT_JSON, JSON.stringify(result, null, 2), 'utf8');
    console.log(JSON.stringify({ ok: Object.values(result.checks).every(Boolean), checks: result.checks, perFrameDeltas: result.perFrameDeltas, measureProbe: result.measureProbe, frames: on1.frames, statsEnabled: on1.stats, statsDisabled: off.stats, statsReenabled: on2.stats, hashes: { enabledScreenshot: on1.screenshotPng.sha256, disabledScreenshot: off.screenshotPng.sha256, reenabledScreenshot: on2.screenshotPng.sha256, baseline: result.nativeReferences.baselineEnglish.sha256, expected: result.nativeReferences.expectedChinese.sha256 }, exceptions: result.exceptionEvents, logs: result.logEntries.slice(0, 5) }, null, 2));

    try { await cdp.send('Browser.close'); } catch { }
    await sleep(600);
    try { ws.close(); } catch { }
  } catch (err) {
    result.error = String(err && err.stack || err);
    result.consoleEvents = cdp ? cdp.events.filter((e) => e.method === 'Runtime.consoleAPICalled').length : 0;
    result.exceptionEvents = cdp ? cdp.events.filter((e) => e.method === 'Runtime.exceptionThrown').map((e) => ({ text: e.params.exceptionDetails && e.params.exceptionDetails.text, description: e.params.exceptionDetails && e.params.exceptionDetails.exception && e.params.exceptionDetails.exception.description })) : [];
    fs.writeFileSync(OUT_JSON, JSON.stringify(result, null, 2), 'utf8');
    console.error('VERIFY_ERROR ' + result.error);
    hardExit = true;
  } finally {
    try { if (ws) ws.close(); } catch { }
    // 只清理本次启动的 headless Edge 进程树（PID 为自己 spawn 的）；不动用户真实浏览器。
    try { if (!child.killed) child.kill(); } catch { }
    await sleep(300);
    try { process.kill(child.pid, 'SIGKILL'); } catch { }
  }
  process.exit(hardExit ? 1 : 0);
}

main().catch((e) => { console.error('FATAL ' + (e && e.stack || e)); process.exit(2); });
