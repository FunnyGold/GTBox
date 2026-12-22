// Round9 reliable Electron/Luminati control via persistent CDP websocket (Node 24 global WebSocket).
// Real input = CDP Input.dispatchMouseEvent / dispatchKeyEvent (trusted events in Chromium); read-only state via window.__ranch.
// No game JS/save writes; no OS focus dependency. Usage: node r9_agent.mjs --port N --out DIR [--ocr OcrRead.exe] [--tx 10.0 --tz 11.4] [--tag name]
import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
const A = process.argv.slice(2);
const opt = (n, d) => { const i = A.indexOf('--' + n); return i >= 0 ? A[i + 1] : d; };
const port = opt('port'), out = opt('out'), ocr = opt('ocr', ''), tag = opt('tag', 'round9');
const TX = Number(opt('tx', '10.0')), TZ = Number(opt('tz', '12.35'));
fs.mkdirSync(out, { recursive: true });
const logFile = path.join(out, 'r9-agent.log');
const rec = { tag, startedAt: new Date().toISOString(), tx: TX, tz: TZ, logs: [], steps: [], states: [], snapshots: [], shots: [], clicks: [], keyGroups: [], sessions: [], errors: [] };
const sleep = ms => new Promise(r => setTimeout(r, ms));
function log(...a) { const s = a.map(x => typeof x === 'string' ? x : JSON.stringify(x)).join(' '); console.log(new Date().toISOString().slice(11, 23), s); try { fs.appendFileSync(logFile, new Date().toISOString() + ' ' + s + '\n'); } catch { } }
function save() { fs.writeFileSync(path.join(out, 'r9-result.json'), JSON.stringify(rec, null, 2)); }
save();
let ws;
try {
  const list = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json();
  const tgt = list.find(t => t.type === 'page') || list[0];
  if (!tgt || !tgt.webSocketDebuggerUrl) throw new Error('no page target');
  rec.target = { url: tgt.url, title: tgt.title, id: tgt.id };
  log('target', tgt.url, tgt.title);
  ws = new WebSocket(tgt.webSocketDebuggerUrl);
  await new Promise((res, rej) => { ws.onopen = res; ws.onerror = e => rej(new Error('ws error')); });
  let mid = 0; const pending = new Map();
  ws.onmessage = ev => { try { const m = JSON.parse(ev.data); if (m.id && pending.has(m.id)) { const p = pending.get(m.id); clearTimeout(p.tm); pending.delete(m.id); if (m.error) p.rej(new Error(m.error.message || JSON.stringify(m.error))); else p.res(m.result); } } catch { } };
  function send(method, params = {}, timeout = 20000) { return new Promise((res, rej) => { const id = ++mid; const tm = setTimeout(() => { pending.delete(id); rej(new Error('CDP timeout ' + method)); }, timeout); pending.set(id, { res, rej, tm }); ws.send(JSON.stringify({ id, method, params })); }); }
  async function ev(expression, timeout = 12000) { const r = await send('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true }, timeout); if (r.exceptionDetails) throw new Error('JS exception: ' + (r.exceptionDetails.exception?.description || r.exceptionDetails.text)); return r.result?.value; }
  await send('Runtime.enable'); await send('Page.enable'); await send('Log.enable');
  log('connected');
  // ---- input helpers (CDP trusted events; no OS focus) ----
  async function keyDown(code, key, vk, type = 'rawKeyDown', text) { await send('Input.dispatchKeyEvent', { type, code, key, windowsVirtualKeyCode: vk, nativeVirtualKeyCode: vk, ...(text !== undefined ? { text } : {}) }); }
  async function keyUp(code, key, vk) { await send('Input.dispatchKeyEvent', { type: 'keyUp', code, key, windowsVirtualKeyCode: vk, nativeVirtualKeyCode: vk }); }
  async function tap(code, key, vk, ms = 70) { const at = Date.now(); await keyDown(code, key, vk); await sleep(ms); await keyUp(code, key, vk); rec.keyGroups.push({ at: new Date(at).toISOString(), kind: 'tap', code, ms }); }
  async function hold(code, key, vk, ms) { const at = Date.now(); await keyDown(code, key, vk); await sleep(ms); await keyUp(code, key, vk); rec.keyGroups.push({ at: new Date(at).toISOString(), kind: 'hold', code, ms }); }
  async function clickAt(x, y, label = '') { await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x, y }); await sleep(40); await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 }); await sleep(80); await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 }); const c = { at: new Date().toISOString(), x: Math.round(x), y: Math.round(y), label }; rec.clicks.push(c); log('CLICK', c); }
  // ---- DOM / state readers ----
  const stateJs = `JSON.stringify((function(){try{var r=window.__ranch;if(!r||!r.game||!r.game.player||!r.game.player.position)return {ready:false};var p=r.game.player.position;return {ready:true,x:p.x,z:p.z,flags:(r.state&&r.state.flags)||[],day:r.state&&r.state.day,hour:r.state&&r.state.hour,mode:r.game.mode,busy:!!r.game.busy,region:r.game.region};}catch(e){return {ready:false,err:String(e)}}})())`;
  async function getState() { try { const s = await ev(stateJs, 8000); return JSON.parse(s); } catch (e) { return { ready: false, err: String(e) }; } }
  const domJs = `JSON.stringify((function(){
    var ui=document.querySelector('#luminati-ui');var dlg=ui?ui.querySelector('.lu-dialog'):null;
    var te=dlg?dlg.querySelector('.lu-dialog__text'):null;var ask=dlg?dlg.querySelector('.lu-dialog__ask-text'):null;
    var sp=dlg?dlg.querySelector('.lu-dialog__speaker'):null;var ti=dlg?dlg.querySelector('.lu-dialog__title'):null;var nm=dlg?dlg.querySelector('.lu-dialog__name'):null;
    var rr=function(e){if(!e)return [0,0,0,0];var r=e.getBoundingClientRect();return [Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)];};
    var chars=function(e){return e?Array.from(e.querySelectorAll('.lu-c')):[];};var teS=chars(te),askS=chars(ask);var on=function(a){return a.filter(function(s){return s.classList.contains('is-on');}).length;};
    var choices=Array.from(document.querySelectorAll('.lu-choice')).map(function(c){var lab=c.querySelector('.lu-choice__label');var r=(lab||c).getBoundingClientRect();return {cls:c.className,text:c.textContent,label:lab?lab.textContent:null,labelHtml:lab?lab.outerHTML.slice(0,400):null,rect:[Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)]};});
    var choicesEl=document.querySelector('.lu-dialog__choices');
    var host=document.getElementById('__gtbox_type_overlay');var boxes=host&&host.shadowRoot?Array.from(host.shadowRoot.children):[];
    var overlay=boxes.map(function(b){return {id:b.id||'',text:b.textContent,display:b.style.display||'',rect:rr(b),minW:b.style.minWidth||'',minH:b.style.minHeight||''};});
    var gt={};try{gt=JSON.parse(window.__gtboxStats());}catch(e){gt={err:String(e)};}
    return {luRoot:ui?ui.className:null,dlgClass:dlg?dlg.className:null,text:te?te.innerText:null,textHtml:te?te.outerHTML.slice(0,600):null,textRect:rr(te),textOn:on(teS),textAll:teS.length,askText:ask?ask.innerText:null,askHtml:ask?ask.outerHTML.slice(0,600):null,askRect:rr(ask),askOn:on(askS),askAll:askS.length,speaker:sp?sp.textContent:null,speakerHtml:sp?sp.outerHTML:null,speakerRect:rr(sp),title:ti?ti.textContent:null,titleHtml:ti?ti.outerHTML:null,nameClass:nm?nm.className:null,nameHtml:nm?nm.outerHTML.slice(0,900):null,choices:choices,choicesClass:choicesEl?choicesEl.className:null,choicesRect:rr(choicesEl),overlay:overlay,body:(document.body?document.body.innerText:'').slice(0,1200),stats:gt};
  })())`;
  async function getDom() { try { const s = await ev(domJs, 10000); return JSON.parse(s); } catch (e) { return null; } }
  async function bodyText() { try { return String(await ev('document.body?document.body.innerText:""', 8000)); } catch { return ''; } }
  async function shot(name) {
    try {
      const r = await send('Page.captureScreenshot', { format: 'png', fromSurface: true }, 15000);
      const png = path.join(out, name + '.png'); fs.writeFileSync(png, Buffer.from(r.data, 'base64'));
      const o = { name, at: new Date().toISOString(), png: path.basename(png), textZh: '' };
      if (ocr) {
        const rs = spawnSync(ocr, [png, 'zh-Hans-CN'], { encoding: 'utf8', timeout: 30000, maxBuffer: 16 * 1024 * 1024 });
        const raw = String(rs.stdout || '') + (rs.stderr ? '\n' + rs.stderr : '');
        fs.writeFileSync(path.join(out, name + '.ocr.zh.txt'), raw);
        const m = raw.match(/^TEXT=(.*)$/m); o.textZh = m ? m[1] : '';
      }
      rec.shots.push(o); save(); log('SHOT', name, 'ocr=' + String(o.textZh).slice(0, 260)); return o;
    } catch (e) { rec.errors.push('shot ' + name + ': ' + e); log('shot error', String(e)); return null; }
  }
  const cleanOneLine = s => String(s || '').replace(/\s+/g, ' ').trim();
  // ---- wait title / start game ----
  let body = '';
  for (let i = 0; i < 70; i++) { body = await bodyText(); if (/感谢游玩|Thank you for playing/.test(body)) break; if (i % 10 === 0) log('wait title', i, 'len=' + body.length); await sleep(600); }
  log('title body:', cleanOneLine(body).slice(0, 240));
  await shot('r9-title');
  const btn = await ev(`JSON.stringify(Array.from(document.querySelectorAll('button')).map(function(b){var r=b.getBoundingClientRect();return {t:(b.innerText||'').trim(),x:r.left+r.width/2,y:r.top+r.height/2,w:r.width,h:r.height};}).filter(function(b){return b.w>0&&b.h>0&&/继续|Continue/.test(b.t)&&!/支持|赞助|Support/.test(b.t);}))`);
  log('continue buttons', btn);
  const btns = JSON.parse(btn || '[]');
  if (!btns.length) throw new Error('no Continue button');
  await clickAt(btns[0].x, btns[0].y, 'continue-title');
  let choiceReady = false;
  for (let i = 0; i < 30; i++) { await sleep(300); body = await bodyText(); if (/新的旅程/.test(body)) { choiceReady = true; break; } }
  log('choiceReady', choiceReady, 'body:', cleanOneLine(body).slice(0, 260));
  rec.choiceReady = choiceReady; rec.choiceBody = body.slice(0, 1600);
  if (!choiceReady) throw new Error('choice page not reached');
  await sleep(500); await shot('r9-choice');
  // inspect clickable texts around choice page (for debugging/evidence)
  rec.choiceCandidates = await ev(`JSON.stringify(Array.from(document.querySelectorAll('button,[role=button],li,div,span')).filter(function(e){var t=(e.innerText||'').trim();var r=e.getBoundingClientRect();return r.width>0&&r.height>0&&t.length<60&&/继续游戏|新的旅程|选择|开始/.test(t)&&e.children.length<=3;}).map(function(e){var r=e.getBoundingClientRect();return {tag:e.tagName,cls:String(e.className).slice(0,60),t:(e.innerText||'').trim().slice(0,60),rect:[Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)]};}).slice(0,24))`).catch(() => '');
  log('choiceCandidates', rec.choiceCandidates);
  // choose Continue save: Space (default) via CDP Input; fallback click exact text 继续游戏
  await tap('Space', ' ', 32, 85);
  let worldReady = false, introDialogSeen = false, s = null, d = null;
  const tStart = Date.now();
  for (let i = 0; i < 100; i++) {
    await sleep(600);
    s = await getState(); d = await getDom();
    body = await bodyText();
    if (s && s.ready) {
      if (d && /--dialog/.test(d.luRoot || '') && /is-open/.test(d.dlgClass || '') && !/WASD/.test(body)) { introDialogSeen = true; break; }
      if (/WASD|操作/.test(body) && d && !/is-open/.test(d.dlgClass || '')) { worldReady = true; break; }
    }
    if (i === 5 && /新的旅程/.test(body) && !s?.ready) {
      log('space not starting yet; try click choice 继续游戏');
      const cand = await ev(`JSON.stringify(Array.from(document.querySelectorAll('button,[role=button],li,div,span')).filter(function(e){var t=(e.innerText||'').trim();var r=e.getBoundingClientRect();return r.width>0&&r.height>0&&t==='继续游戏';}).map(function(e){var r=e.getBoundingClientRect();return {tag:e.tagName,cls:String(e.className).slice(0,60),x:r.left+r.width/2,y:r.top+r.height/2,w:r.width,h:r.height};}).sort(function(a,b){return a.w*a.h-b.w*b.h;}))`).catch(() => '[]');
      const cs = JSON.parse(cand || '[]'); log('continue candidates', cs);
      if (cs.length) { await clickAt(cs[0].x, cs[0].y, 'choice-continue'); await sleep(500); await tap('Space', ' ', 32, 85); }
    }
    if (i % 10 === 0) log('wait world', i, 'stateReady=' + !!(s && s.ready), 'bodyLen=' + body.length);
  }
  log('worldReady', worldReady, 'introDialogSeen', introDialogSeen, 'elapsed', Math.round((Date.now() - tStart) / 100) / 10 + 's');
  rec.worldReady = worldReady; rec.introDialogSeen = introDialogSeen; save();
  // ---- reusable dialogue loop ----
  async function dialogLoop(session, opts = {}) {
    const maxActions = opts.maxActions ?? 45; const clickBudget0 = opts.clickBudget ?? 0; let clickBudget = clickBudget0; let clicks = 0; let presses = 0;
    const seen = new Set(); let lastChange = Date.now(); let askShotDone = false; let choicesShotKeys = new Set(); const speakerShots = new Set(); let last = null; let iter = 0; const sess = { name: session, startedAt: new Date().toISOString(), actions: [], askSeen: null, speakersSeen: [], choicesSeen: [] };
    while (iter++ < 160) {
      const cur = await getDom(); if (!cur) { await sleep(250); continue; }
      const open = /--dialog/.test(cur.luRoot || '') && /is-open/.test(cur.dlgClass || '');
      if (!open) { log('[' + session + '] dialog closed'); sess.closed = true; break; }
      last = cur;
      const chLabels = cur.choices.map(c => c.label || c.text).join(' | ');
      const key = [cur.speaker, cur.text, cur.askText, chLabels, cur.choicesClass, (cur.overlay || []).map(o => o.id + ':' + o.text + ':' + o.display).join(',')].join('\u0001');
      if (!seen.has(key)) {
        seen.add(key); lastChange = Date.now();
        const snap = { at: new Date().toISOString(), session, speaker: cur.speaker, title: cur.title, nameClass: cur.nameClass, text: cur.text, textOn: cur.textOn, textAll: cur.textAll, askText: cur.askText, askRect: cur.askRect, askOn: cur.askOn, askAll: cur.askAll, choices: cur.choices, choicesClass: cur.choicesClass, overlay: cur.overlay, stats: cur.stats, askHtml: cur.askHtml, nameHtml: cur.nameHtml, speakerHtml: cur.speakerHtml };
        rec.snapshots.push(snap); save();
        log('[' + session + '] SNAP speaker=' + JSON.stringify(cur.speaker) + ' nameCls=' + cur.nameClass + ' text=' + JSON.stringify(cleanOneLine(cur.text).slice(0, 90)) + ' textOn=' + cur.textOn + '/' + cur.textAll + ' ask=' + JSON.stringify(cleanOneLine(cur.askText).slice(0, 70)) + ' askRect=' + cur.askRect.join(',') + ' askOn=' + cur.askOn + '/' + cur.askAll + ' choices=[' + chLabels + '] choicesCls=' + cur.choicesClass + ' overlay=' + JSON.stringify((cur.overlay || []).map(o => (o.id || 'box') + ':' + o.display + ':' + cleanOneLine(o.text).slice(0, 45))));
      }
      // speaker screenshots (max 3 distinct speaker text samples)
      if (cur.speaker && cur.speaker.trim() && !speakerShots.has(cur.speaker)) {
        speakerShots.add(cur.speaker); sess.speakersSeen.push(cur.speaker);
        await shot(session + '-speaker-' + speakerShots.size);
      }
      // ask visible / overlay active screenshot
      const askHasText = cleanOneLine(cur.askText).length > 0;
      if (askHasText) {
        if (!sess.askSeen) { sess.askSeen = { at: new Date().toISOString(), askText: cur.askText, askRect: cur.askRect, askOn: cur.askOn, askAll: cur.askAll, overlay: cur.overlay, speaker: cur.speaker, text: cur.text }; rec.askSeen = { session, askText: cur.askText, askRect: cur.askRect, askOn: cur.askOn, askAll: cur.askAll, overlay: cur.overlay }; }
        if (!askShotDone && (cur.askOn > 0 || (cur.overlay || []).some(o => o.display !== 'none' && cleanOneLine(o.text).includes(cleanOneLine(cur.askText).slice(0, 2)) && o.rect && o.rect[2] > 0))) {
          askShotDone = true; await shot(session + '-ask-visible');
        }
      }
      // choices visible (rect > 0 and list exists)
      const choicesVisible = /is-on/.test(cur.choicesClass || '') && cur.choices.length > 0 && cur.choices[0].rect && cur.choices[0].rect[2] > 0;
      if (choicesVisible) {
        const ck = cur.choices.map(c => c.label || c.text).join('|');
        if (!sess.choicesSeen.includes(ck)) sess.choicesSeen.push(ck);
        if (!choicesShotKeys.has(ck)) { choicesShotKeys.add(ck); await sleep(450); const cur2 = await getDom() || cur; const snapC = { at: new Date().toISOString(), session, speaker: cur2.speaker, text: cur2.text, askText: cur2.askText, askRect: cur2.askRect, askOn: cur2.askOn, choices: cur2.choices, choicesClass: cur2.choicesClass, overlay: cur2.overlay }; rec.snapshots.push(Object.assign({ choicesSnapshot: true }, snapC)); await shot(session + '-choices-' + choicesShotKeys.size); }
        if (clickBudget > 0) {
          await sleep(800); const c2 = await getDom(); if (!c2) continue;
          const cv = /is-on/.test(c2.choicesClass || '') && c2.choices.length > 0 && c2.choices[0].rect[2] > 0;
          if (cv) { const r = c2.choices[0].rect; const label = c2.choices[0].label || c2.choices[0].text; await clickAt(r[0] + r[2] / 2, r[1] + r[3] / 2, 'choice:' + label); clicks++; clickBudget--; sess.actions.push({ action: 'click', label, at: new Date().toISOString() }); rec.choiceClicks = (rec.choiceClicks || []).concat([{ session, label, translatedLabel: label, speaker: c2.speaker, askText: c2.askText }]); await sleep(1100); lastChange = Date.now(); continue; }
        }
        // no click budget left: capture then stop
        log('[' + session + '] choices captured, no click budget; stopping loop'); break;
      }
      const now = Date.now();
      if (now - lastChange < 650) { await sleep(220); continue; }
      if (presses >= maxActions) { log('[' + session + '] max actions reached'); break; }
      // If ask exists but not yet revealed (baseline askOn=0), Space completes typing; otherwise advances.
      await tap('Space', ' ', 32, 75); presses++; sess.actions.push({ action: 'space', n: presses, at: new Date().toISOString() });
      await sleep(950); lastChange = Date.now();
    }
    sess.endedAt = new Date().toISOString(); sess.presses = presses; sess.clicks = clicks; sess.last = last ? { speaker: last.speaker, text: last.text, askText: last.askText, askRect: last.askRect, overlay: last.overlay, choices: last.choices, luRoot: last.luRoot, dlgClass: last.dlgClass } : null;
    rec.sessions.push(sess); save(); log('[' + session + '] END presses=' + presses + ' clicks=' + clicks + ' askSeen=' + !!(sess.askSeen) + ' speakers=' + JSON.stringify(sess.speakersSeen) + ' choices=' + JSON.stringify(sess.choicesSeen));
    return sess;
  }
  // ---- handle intro dialog if started from new-game path ----
  if (introDialogSeen) {
    log('intro dialog auto-playing; advancing without choice clicks');
    await dialogLoop('intro', { clickBudget: 0, maxActions: 30 });
    await sleep(1000);
    for (let i = 0; i < 30; i++) { s = await getState(); body = await bodyText(); if (s.ready && /WASD|操作/.test(body)) { worldReady = true; break; } await sleep(400); }
  }
  if (!worldReady) { rec.stateAtFail = await getState(); rec.errors.push('world not ready after wait'); throw new Error('world not ready'); }
  s = await getState(); rec.hudStart = s; log('HUD state', s);
  await shot('r9-hud-start');
  await sleep(700);
  // If an auto dialogue opened while near Claire (state flags not met-claire), handle it.
  d = await getDom();
  if (d && /--dialog/.test(d.luRoot || '') && /is-open/.test(d.dlgClass || '')) { log('dialog already open at HUD'); await dialogLoop('auto-open', { clickBudget: 0, maxActions: 20 }); await sleep(600); }
  // ---- calibrate real WASD via CDP input ----
  const keys = [{ code: 'KeyW', key: 'w', vk: 87, name: 'W' }, { code: 'KeyS', key: 's', vk: 83, name: 'S' }, { code: 'KeyA', key: 'a', vk: 65, name: 'A' }, { code: 'KeyD', key: 'd', vk: 68, name: 'D' }];
  for (const k of keys) { const b = await getState(); await hold(k.code, k.key, k.vk, 300); await sleep(220); const a = await getState(); k.dx = (b.ready && a.ready) ? a.x - b.x : 0; k.dz = (b.ready && a.ready) ? a.z - b.z : 0; log('calib ' + k.name, 'dx=' + k.dx.toFixed(3), 'dz=' + k.dz.toFixed(3), 'pos=' + (a.ready ? a.x.toFixed(2) + ',' + a.z.toFixed(2) : 'nan')); }
  // 某个方向可能正顶着台阶/墙（如 W 在 z≈12.33 处为 0）；用对向键或已知轴向补齐，避免该方向永远不被选用。
  const opp = { W: 'S', S: 'W', A: 'D', D: 'A' };
  for (const k of keys) { if (Math.hypot(k.dx, k.dz) < 0.02) { const o = keys.find(x => x.name === opp[k.name]); if (o && Math.hypot(o.dx, o.dz) > 0.05) { k.dx = -o.dx; k.dz = -o.dz; k.fallback = 'opposite-' + o.name; } } }
  if (!keys.some(k => Math.hypot(k.dx, k.dz) > 0.05)) { for (const [n, dx, dz] of [['W', 0, -1], ['S', 0, 1], ['A', -1, 0], ['D', 1, 0]]) { const k = keys.find(x => x.name === n); k.dx = dx; k.dz = dz; k.fallback = 'standard-axis'; } }
  log('calibFinal', keys.map(k => k.name + ':' + k.dx.toFixed(2) + ',' + k.dz.toFixed(2) + (k.fallback ? '(' + k.fallback + ')' : '')).join(' '));
  rec.calib = keys.map(k => ({ name: k.name, dx: k.dx, dz: k.dz }));
  const moved = keys.some(k => Math.hypot(k.dx, k.dz) > 0.05);
  if (!moved) { log('WASD produced no movement with rawKeyDown; retrying with keyDown+text'); for (const k of keys) { const b = await getState(); const at = Date.now(); await keyDown(k.code, k.key, k.vk, 'keyDown', k.key); await sleep(300); await keyUp(k.code, k.key, k.vk); await sleep(220); const a = await getState(); k.dx = (b.ready && a.ready) ? a.x - b.x : 0; k.dz = (b.ready && a.ready) ? a.z - b.z : 0; rec.keyGroups.push({ at: new Date(at).toISOString(), kind: 'hold-keyDown', code: k.code, ms: 300 }); log('calib2 ' + k.name, 'dx=' + k.dx.toFixed(3), 'dz=' + k.dz.toFixed(3)); } rec.calib = keys.map(k => ({ name: k.name, dx: k.dx, dz: k.dz })); }
  if (!keys.some(k => Math.hypot(k.dx, k.dz) > 0.05)) { log('still no movement; focusing game via center click then retry W'); await clickAt(800, 400, 'focus-canvas'); await sleep(400); const b = await getState(); await hold('KeyW', 'w', 87, 350); await sleep(250); const a = await getState(); keys[0].dx = a.ready && b.ready ? a.x - b.x : 0; keys[0].dz = a.ready && b.ready ? a.z - b.z : 0; rec.calib = keys.map(k => ({ name: k.name, dx: k.dx, dz: k.dz })); }
  if (!keys.some(k => Math.hypot(k.dx, k.dz) > 0.05)) throw new Error('WASD input did not move player');
  // ---- walk farm → east stairs(14,12-13) → raised terrace → house front (10,10.2) ----
  // farm.json: house terrace h4 (z4..11, x3..19); stairs '^' at x13..15,z12..13, only ramp from ground h2; direct north at x10 blocked by cliff.
  let pos = await getState();
  const hudRegion = pos.region || '';
  if (hudRegion && hudRegion !== 'Sunmeadow Ranch') log('HUD already inside region', hudRegion, '- skip farm route');
  const waypoints = (hudRegion && hudRegion !== 'Sunmeadow Ranch') ? [] : [
    { x: 11.80, z: 14.00, name: 'south-of-lamppost' },
    { x: 14.00, z: 14.15, name: 'stairs-foot' },
    { x: 14.00, z: 11.40, name: 'terrace-top' },
    { x: 10.00, z: 10.20, name: 'house-door-front' }
  ];
  let dialogDetected = false; let stepNo = 0; let routeDone = false;
  outerWalk:
  for (let wi = 0; wi < waypoints.length; wi++) {
    const wp = waypoints[wi]; let localStuck = 0; let reached = false;
    log('route →', wi, wp.name, wp.x, wp.z, 'from', pos.x.toFixed(2), pos.z.toFixed(2));
    for (let s = 1; s <= 50; s++) {
      stepNo++;
      const dx = wp.x - pos.x, dz = wp.z - pos.z, dist = Math.hypot(dx, dz);
      const dd = await getDom();
      if (dd && /--dialog/.test(dd.luRoot || '') && /is-open/.test(dd.dlgClass || '')) { dialogDetected = true; log('dialog auto-opened during walk step', stepNo, 'pos', pos.x.toFixed(2), pos.z.toFixed(2)); break outerWalk; }
      if (dist < 0.28) { reached = true; log('waypoint reached', wi, wp.name, 'pos', pos.x.toFixed(2), pos.z.toFixed(2)); break; }
      let best = null, bestDot = -1e9; for (const k of keys) { const dot = k.dx * dx + k.dz * dz; if (dot > bestDot) { bestDot = dot; best = k; } }
      const spd = Math.hypot(best.dx, best.dz) / 300; if (spd < 0.0002) throw new Error('invalid calibration speed');
      const ms = Math.round(Math.max(110, Math.min(420, (dist / spd) * 0.72)));
      await hold(best.code, best.key, best.vk, ms); await sleep(170);
      const np = await getState(); if (!np.ready) break;
      const movedBy = Math.hypot(np.x - pos.x, np.z - pos.z);
      const st = { i: stepNo, wp: wi, wpName: wp.name, at: new Date().toISOString(), key: best.name, ms, from: [+pos.x.toFixed(3), +pos.z.toFixed(3)], to: [+np.x.toFixed(3), +np.z.toFixed(3)], distBefore: +dist.toFixed(3), movedBy: +movedBy.toFixed(3) };
      rec.steps.push(st);
      if (stepNo % 3 === 0 || movedBy < 0.06) log('walk', stepNo, 'wp' + wi + ':' + wp.name, best.name, ms + 'ms', 'pos', np.x.toFixed(2), np.z.toFixed(2), 'dist', Math.hypot(wp.x - np.x, wp.z - np.z).toFixed(2), 'moved', movedBy.toFixed(2));
      if (movedBy < 0.06) {
        localStuck++;
        if (localStuck >= 2) {
          const perp = keys.map(k => ({ k, dot: k.dx * (-dz) + k.dz * dx })).sort((a, b) => b.dot - a.dot)[0].k;
          log('stuck at ' + wp.name + '; perpendicular nudge ' + perp.name);
          await hold(perp.code, perp.key, perp.vk, 200); await sleep(180); localStuck = 0;
          const nn = await getState(); if (nn.ready) pos = nn;
          if (localStuck > 6) break;
        }
      } else localStuck = 0;
      pos = np; if (stepNo % 5 === 0) save();
    }
    if (wi === waypoints.length - 1 && reached) routeDone = true;
    if (wi === waypoints.length - 1 && !reached) log('door-front waypoint not reached; pos', pos.x.toFixed(2), pos.z.toFixed(2));
  }
  rec.route = { routeDone, pos: [+pos.x.toFixed(3), +pos.z.toFixed(3)], dialogDetected, waypoints }; save(); log('route end', rec.route);

  rec.arrival = { pos: [+pos.x.toFixed(3), +pos.z.toFixed(3)], routeDone, flags: pos.flags, dialogDetected }; save(); log('arrival', rec.arrival);
  const dialogOpen = x => !!x && /--dialog/.test(x.luRoot || '') && /is-open/.test(x.dlgClass || '');
  const targetInfo = async () => { try { const s = await ev(`JSON.stringify((function(){try{var r=window.__ranch;var t=r&&r.game&&r.game._target;return t?{kind:t.kind,npc:t.npc?t.npc.id:null,it:t.it?t.it.id:null,label:t.it?t.it.label:null}:null}catch(e){return {err:String(e)}})())`); return JSON.parse(s || 'null'); } catch { return null; } };
  const holdToward = async (vx, vz, ms) => { let ok = null, od = -1e9; for (const k of keys) { const dt = k.dx * vx + k.dz * vz; if (dt > od) { od = dt; ok = k; } } if (ok) await hold(ok.code, ok.key, ok.vk, ms); return ok; };
  await sleep(500); d = await getDom();
  let entered = false;
  // ---- Phase 1: real Enter at exit:door_house ----
  const startedInside = !!(pos.region && pos.region !== 'Sunmeadow Ranch');
  if (!dialogDetected && !dialogOpen(d) && !startedInside) {
    await holdToward(0, -1, 180); await sleep(300);
    let dor = await targetInfo(); log('door target after face north:', dor); rec.doorTarget = dor;
    const beforeEnter = await getState();
    const keyList = [['Enter', 'Enter', 13], ['Space', ' ', 32], ['KeyF', 'f', 70]];
    for (const [code, key, vk] of keyList) {
      const tk = await targetInfo();
      log('press real ' + code + ' at door (prompt Space 进入; _target=' + JSON.stringify(tk) + ')');
      await tap(code, key, vk, 85); await sleep(300);
      for (let i = 0; i < 12; i++) {
        await sleep(350); d = await getDom();
        if (dialogOpen(d)) { entered = true; log('dialog opened after ' + code); break; }
        const s2 = await getState();
        if (s2.ready && Math.hypot(s2.x - beforeEnter.x, s2.z - beforeEnter.z) > 0.8) { entered = true; log('teleported after ' + code + ' to', s2.x.toFixed(2), s2.z.toFixed(2)); break; }
      }
      if (entered) break;
    }
    rec.enteredHouse = entered; save(); await shot('r10-after-enter');
    for (let i = 0; i < 16; i++) { if (dialogOpen(d)) break; await sleep(450); d = await getDom(); }
  }
  // ---- Phase 2: inside house, auto-meet or walk to present Claire ----
  if (!dialogOpen(d)) {
    await sleep(600);
    const innerRaw = await ev(`JSON.stringify((function(){try{var r=window.__ranch;var g=r.game;var a=[];g.npcs.forEach(function(n){if(n.present)a.push({id:n.id,name:n.name,x:n.position.x,z:n.position.z,ip:n.interactPoint?[n.interactPoint.x,n.interactPoint.z]:null,tr:n.talkRadius,vis:n.sprite?n.sprite.visible:null});});return {p:[g.player.position.x,g.player.position.z],npcs:a,region:g.region,wife:r.wife?r.wife.npc.id:null,helper:r.helper?{mode:r.helper.mode,here:r.helper.here}:null};}catch(e){return {err:String(e)}}})())`);
    let inner = null; try { inner = JSON.parse(innerRaw || 'null'); } catch { }
    log('inside state', inner); rec.insideState = inner;
    if (inner && inner.npcs && inner.npcs.length) {
      const n = inner.npcs.find(x => /claire/i.test((x.id || '') + (x.name || ''))) || inner.npcs[0];
      const nx = n.ip ? n.ip[0] : n.x, nz = n.ip ? n.ip[1] : n.z;
      log('walk to inside NPC', n.id, nx, nz);
      let p = await getState(); let stuckIn = 0;
      for (let i = 1; i <= 70; i++) {
        const dx = nx - p.x, dz = nz - p.z, dist = Math.hypot(dx, dz);
        d = await getDom(); if (dialogOpen(d)) break;
        if (dist <= 1.05) { log('near inside NPC dist=' + dist.toFixed(2)); break; }
        let ok = null, od = -1e9; for (const k of keys) { const dt = k.dx * dx + k.dz * dz; if (dt > od) { od = dt; ok = k; } }
        const spd = Math.hypot(ok.dx, ok.dz) / 300; const ms = Math.round(Math.max(120, Math.min(420, (dist / spd) * 0.72)));
        await hold(ok.code, ok.key, ok.vk, ms); await sleep(180); const np = await getState(); const movedBy = Math.hypot(np.x - p.x, np.z - p.z);
        rec.steps.push({ i: i + 200, inside: true, key: ok.name, ms, pos: [+np.x.toFixed(2), +np.z.toFixed(2)], dist: +Math.hypot(nx - np.x, nz - np.z).toFixed(2), movedBy: +movedBy.toFixed(3) });
        if (movedBy < 0.06) { stuckIn++; if (stuckIn >= 2) { const perp = keys.map(k => ({ k, dot: k.dx * (-dz) + k.dz * dx })).sort((a, b) => b.dot - a.dot)[0].k; await hold(perp.code, perp.key, perp.vk, 220); await sleep(180); stuckIn = 0; const nn = await getState(); if (nn.ready) { p = nn; continue; } } } else stuckIn = 0;
        if (stuckIn > 8) { log('inside stuck'); break; }
        p = np;
      }
      d = await getDom();
      if (!dialogOpen(d)) {
        p = await getState(); await holdToward(nx - p.x, nz - p.z, 200); await sleep(300);
        const tgt = await targetInfo(); log('inside NPC target after face:', tgt); rec.insideTarget = tgt;
        await tap('Space', ' ', 32, 85); await sleep(1100);
        for (let i = 0; i < 14; i++) { d = await getDom(); if (dialogOpen(d)) break; await sleep(350); }
        if (!dialogOpen(d)) { await sleep(900); d = await getDom(); if (!dialogOpen(d)) { await tap('Space', ' ', 32, 85); await sleep(1100); for (let i = 0; i < 12; i++) { d = await getDom(); if (dialogOpen(d)) break; await sleep(350); } } }
      }
    }
  }
  // ---- Phase 3: dialogue sessions (capture speaker/ask/choices + real click/Space) ----
  if (dialogOpen(d)) {
    await dialogLoop('session1', { clickBudget: 3, maxActions: 50 });
    await sleep(1000); let sa = await getState(); log('after session1 flags', sa.flags, 'pos', sa.x?.toFixed?.(2), sa.z?.toFixed?.(2)); rec.afterSession1 = { flags: sa.flags, pos: [sa.x, sa.z] }; await shot('r10-after-session1');
    if (sa.ready) { pos = sa; }
    if ((sa.flags || []).includes('met-claire')) {
      await sleep(600); await tap('Space', ' ', 32, 85); await sleep(1000);
      for (let i = 0; i < 14; i++) { d = await getDom(); if (dialogOpen(d)) break; await sleep(350); }
      if (dialogOpen(d)) { await dialogLoop('session2', { clickBudget: 8, maxActions: 90 }); await sleep(800); } else log('no second dialog after Space');
      d = await getDom();
      if (!dialogOpen(d)) { await sleep(600); await tap('Space', ' ', 32, 85); await sleep(1000); for (let i = 0; i < 10; i++) { d = await getDom(); if (dialogOpen(d)) break; await sleep(350); } if (dialogOpen(d)) await dialogLoop('session2-retry', { clickBudget: 8, maxActions: 90 }); }
    }
  } else { rec.errors.push('dialog not opened'); log('NO DIALOG (house door/inside Claire)'); await shot('r10-no-dialog'); }
  rec.finishedAt = new Date().toISOString(); rec.lastState = await getState(); rec.lastDom = await getDom();
  log('done flags', rec.lastState.flags, 'errors', rec.errors.length);
} catch (e) { rec.errors.push(String(e && e.stack || e)); log('FATAL', String(e && e.message || e)); try { rec.lastState = rec.lastState || null; } catch { } }
finally { try { rec.finishedAt = rec.finishedAt || new Date().toISOString(); save(); } catch { } try { ws?.close(); } catch { } }
