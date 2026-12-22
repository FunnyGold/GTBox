// Round10: inside-house BFS on read-only tileMap.isWalkable (+player clearance 0.28) then real CDP WASD to Claire, talk/menu/ask capture.
import fs from 'node:fs'; import path from 'node:path'; import { spawnSync } from 'node:child_process';
const [port, out, ocr, tag] = process.argv.slice(2); fs.mkdirSync(out, { recursive: true });
const sleep = ms => new Promise(r => setTimeout(r, ms)); const logFile = path.join(out, 'r10-path.log');
function log(...a) { const s = a.map(x => typeof x === 'string' ? x : JSON.stringify(x)).join(' '); console.log(new Date().toISOString().slice(11, 23), s); fs.appendFileSync(logFile, new Date().toISOString() + ' ' + s + '\n'); }
const rec = { tag, startedAt: new Date().toISOString(), snapshots: [], shots: [], clicks: [], steps: [], errors: [] }; const save = () => fs.writeFileSync(path.join(out, 'r10-path-result.json'), JSON.stringify(rec, null, 2)); save();
const list = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json(); const t = list.find(x => x.type === 'page'); const ws = new WebSocket(t.webSocketDebuggerUrl); await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });
let mid = 0; const pend = new Map(); ws.onmessage = ev => { const m = JSON.parse(ev.data); if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); } };
const send = (method, params = {}, timeout = 20000) => new Promise((res, rej) => { const id = ++mid; const tm = setTimeout(() => rej(new Error('timeout ' + method)), timeout); pend.set(id, m => { clearTimeout(tm); m.error ? rej(new Error(m.error.message)) : res(m.result); }); ws.send(JSON.stringify({ id, method, params })); });
async function ev(expression) { const r = await send('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true }); if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text); return r.result?.value; }
async function tap(code, key, vk, ms = 80) { await send('Input.dispatchKeyEvent', { type: 'rawKeyDown', code, key, windowsVirtualKeyCode: vk, nativeVirtualKeyCode: vk }); await sleep(ms); await send('Input.dispatchKeyEvent', { type: 'keyUp', code, key, windowsVirtualKeyCode: vk, nativeVirtualKeyCode: vk }); }
async function hold(code, key, vk, ms) { await send('Input.dispatchKeyEvent', { type: 'rawKeyDown', code, key, windowsVirtualKeyCode: vk, nativeVirtualKeyCode: vk }); await sleep(ms); await send('Input.dispatchKeyEvent', { type: 'keyUp', code, key, windowsVirtualKeyCode: vk, nativeVirtualKeyCode: vk }); }
async function clickAt(x, y, label) { await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x, y }); await sleep(30); await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 }); await sleep(70); await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 }); rec.clicks.push({ at: new Date().toISOString(), x, y, label }); log('CLICK', label, x, y); }
const stateJs = `JSON.stringify((function(){try{var r=window.__ranch,g=r.game,p=g.player;var np=[];g.npcs.forEach(function(n){if(n.present)np.push({id:n.id,name:n.name,x:n.position.x,z:n.position.z});});var t=g._target;return {ready:true,x:p.position.x,z:p.position.z,y:p.position.y,flags:(r.state&&r.state.flags)||[],region:g.region,busy:!!g.busy,npcs:np,target:t?{kind:t.kind,npc:t.npc?t.npc.id:null,it:t.it?t.it.id:null,label:t.it?t.it.label:null}:null};}catch(e){return {err:String(e)}}})())`;
const domJs = `JSON.stringify((function(){var ui=document.querySelector('#luminati-ui');var dlg=ui?ui.querySelector('.lu-dialog'):null;var te=dlg?dlg.querySelector('.lu-dialog__text'):null;var ask=dlg?dlg.querySelector('.lu-dialog__ask-text'):null;var sp=dlg?dlg.querySelector('.lu-dialog__speaker'):null;var ti=dlg?dlg.querySelector('.lu-dialog__title'):null;var nm=dlg?dlg.querySelector('.lu-dialog__name'):null;var rr=function(e){if(!e)return [0,0,0,0];var r=e.getBoundingClientRect();return [Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)];};var teS=te?Array.from(te.querySelectorAll('.lu-c')):[];var askS=ask?Array.from(ask.querySelectorAll('.lu-c')):[];var on=function(a){return a.filter(function(s){return s.classList.contains('is-on');}).length;};var choices=Array.from(document.querySelectorAll('.lu-choice')).map(function(c){var lab=c.querySelector('.lu-choice__label');var r=(lab||c).getBoundingClientRect();return {text:c.textContent,label:lab?lab.textContent:null,labelHtml:lab?lab.outerHTML.slice(0,400):null,rect:[Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)]};});var ce=document.querySelector('.lu-dialog__choices');var host=document.getElementById('__gtbox_type_overlay');var boxes=host&&host.shadowRoot?Array.from(host.shadowRoot.children):[];var gt={};try{gt=JSON.parse(window.__gtboxStats());}catch(e){};return {luRoot:ui?ui.className:null,dlgClass:dlg?dlg.className:null,text:te?te.innerText:null,textOn:on(teS),textAll:teS.length,ask:ask?ask.innerText:null,askRect:rr(ask),askOn:on(askS),askAll:askS.length,askHtml:ask?ask.outerHTML.slice(0,450):null,speaker:sp?sp.textContent:null,speakerHtml:sp?sp.outerHTML:null,title:ti?ti.textContent:null,nameClass:nm?nm.className:null,nameHtml:nm?nm.outerHTML.slice(0,800):null,choices:choices,choicesClass:ce?ce.className:null,overlay:boxes.map(function(b){return {id:b.id||'',text:b.textContent,display:b.style.display||'',rect:rr(b)};}),body:(document.body?document.body.innerText:'').slice(0,900),stats:gt};})())`;
async function getState() { try { return JSON.parse(await ev(stateJs)); } catch (e) { return { err: String(e) }; } }
async function getDom() { try { return JSON.parse(await ev(domJs)); } catch (e) { return null; } }
async function shot(name) { try { const r = await send('Page.captureScreenshot', { format: 'png', fromSurface: true }, 15000); const png = path.join(out, name + '.png'); fs.writeFileSync(png, Buffer.from(r.data, 'base64')); const o = { name, png: path.basename(png), textZh: '' }; if (ocr) { const rs = spawnSync(ocr, [png, 'zh-Hans-CN'], { encoding: 'utf8', timeout: 30000, maxBuffer: 16 * 1024 * 1024 }); const raw = String(rs.stdout || ''); fs.writeFileSync(path.join(out, name + '.ocr.zh.txt'), raw); const m = raw.match(/^TEXT=(.*)$/m); o.textZh = m ? m[1] : ''; } rec.shots.push(o); save(); log('SHOT', name, (o.textZh || '').slice(0, 320)); } catch (e) { rec.errors.push('shot ' + e); } }
const one = s => String(s || '').replace(/\s+/g, ' ').trim();
const dialogOpen = d => !!d && /--dialog/.test(d.luRoot || '') && /is-open/.test(d.dlgClass || '');
try {
  await send('Runtime.enable'); await send('Page.enable');
  let s = await getState(), d = await getDom(); log('attached state', s, 'dialog=', dialogOpen(d));
  // read-only walkability grid (clearance 0.28) & NPC list
  const gridRaw = await ev(`JSON.stringify((function(){var r=window.__ranch,g=r.game,tm=g.tileMap,p=g.player;var step=0.25,minX=0,minZ=0,maxX=22,maxZ=13;var cols=[],rows=[],ok=function(x,z){return tm.isWalkable(x,z)&&tm.isWalkable(x+.28,z)&&tm.isWalkable(x-.28,z)&&tm.isWalkable(x,z+.28)&&tm.isWalkable(x,z-.28);};for(var x=minX;x<=maxX+1e-9;x+=step){var col='';for(var z=minZ;z<=maxZ+1e-9;z+=step)col+=ok(x,z)?'.':'#';cols.push(col);}return {step,minX,minZ,nx:cols.length,nz:cols[0].length,cols:cols};})())`);
  const G = JSON.parse(gridRaw); log('grid', G.nx, G.nz);
  rec.gridInfo = { step: G.step, nx: G.nx, nz: G.nz };
  // A* / BFS to Claire (present)
  const np = (s.npcs || []).find(n => /claire/i.test((n.id || '') + (n.name || '')));
  if (!np) throw new Error('no present Claire');
  rec.claire = np; log('Claire present at', np.x, np.z);
  const gx = x => Math.round((x - G.minX) / G.step), gz = z => Math.round((z - G.minZ) / G.step), wx = i => G.minX + i * G.step, wz = j => G.minZ + j * G.step;
  const free = (i, j) => i >= 0 && j >= 0 && i < G.nx && j < G.nz && G.cols[i][j] === '.';
  function nearestFree(x, z, maxR = 16) { let bi = gx(x), bj = gz(z); if (free(bi, bj)) return [bi, bj]; let best = null, bd = 1e9; for (let r = 1; r <= maxR; r++) for (let di = -r; di <= r; di++) for (let dj = -r; dj <= r; dj++) { const i = bi + di, j = bj + dj; if (!free(i, j)) continue; const d = Math.hypot(wx(i) - x, wz(j) - z); if (d < bd) { bd = d; best = [i, j]; } } return best; }
  const start = nearestFree(s.x, s.z); let goal = null, gd = 1e9; for (let i = 0; i < G.nx; i++) for (let j = 0; j < G.nz; j++) { if (!free(i, j)) continue; const d = Math.hypot(wx(i) - np.x, wz(j) - np.z); if (d < gd) { gd = d; goal = [i, j]; } }
  log('start cell', start, 'pos', wx(start[0]), wz(start[1]), 'goal cell', goal, 'pos', wx(goal[0]), wz(goal[1]), 'gd', gd); rec.gridStart = start; rec.gridGoal = goal; rec.goalDist = gd;
  // BFS
  const key = (i, j) => i + ',' + j; const q = [start]; const prev = new Map([[key(...start), null]]); let found = false;
  while (q.length) { const [i, j] = q.shift(); if (i === goal[0] && j === goal[1]) { found = true; break; } for (const [di, dj] of [[1, 0], [-1, 0], [0, 1], [0, -1]]) { const ni = i + di, nj = j + dj; if (!free(ni, nj) || prev.has(key(ni, nj))) continue; prev.set(key(ni, nj), [i, j]); q.push([ni, nj]); } }
  if (!found) throw new Error('BFS no path'); const path = []; for (let cur = goal; cur; cur = prev.get(key(...cur))) path.push(cur); path.reverse(); log('path cells', path.length);
  // simplify into turns
  const wps = []; for (let k = 1; k < path.length; k++) { const p0 = path[Math.max(0, k - 2)], p1 = path[k - 1], p2 = path[k]; const d1 = [p1[0] - p0[0], p1[1] - p0[1]], d2 = [p2[0] - p1[0], p2[1] - p1[1]]; if (k === path.length - 1 || d1[0] !== d2[0] || d1[1] !== d2[1]) wps.push([p2[0], p2[1]]); }
  rec.waypoints = wps.map(([i, j]) => [Number(wx(i).toFixed(2)), Number(wz(j).toFixed(2))]); log('waypoints', rec.waypoints);
  // walk waypoints with closed-loop real keys W=-z,S=+z,A=-x,D=+x
  const keys = [{ code: 'KeyW', key: 'w', vk: 87, dx: 0, dz: -1 }, { code: 'KeyS', key: 's', vk: 83, dx: 0, dz: 1 }, { code: 'KeyA', key: 'a', vk: 65, dx: -1, dz: 0 }, { code: 'KeyD', key: 'd', vk: 68, dx: 1, dz: 0 }];
  for (let wi = 0; wi < wps.length; wi++) {
    const [i, j] = wps[wi]; const tx = wx(i), tz = wz(j);
    for (let step = 0; step < 12; step++) {
      s = await getState(); d = await getDom(); if (dialogOpen(d)) break;
      const dx = tx - s.x, dz = tz - s.z, dist = Math.hypot(dx, dz); if (dist < 0.12) break;
      const k = dx > 0.12 ? keys[3] : dx < -0.12 ? keys[2] : dz > 0.12 ? keys[1] : keys[0];
      const ms = Math.round(Math.max(70, Math.min(260, Math.abs(k.dx ? dx : dz) / (1.0 / 300) * 0.76)));
      await hold(k.code, k.key, k.vk, ms); await sleep(90); const ns = await getState(); rec.steps.push({ wp: wi, key: k.code, ms, from: [+s.x.toFixed(2), +s.z.toFixed(2)], to: [+ns.x.toFixed(2), +ns.z.toFixed(2)] });
      if (Math.hypot(ns.x - s.x, ns.z - s.z) < 0.03) { log('stuck at waypoint', wi, 'pos', ns.x.toFixed(2), ns.z.toFixed(2)); break; }
    }
    if (wi % 3 === 0) log('waypoint', wi, 'reached region pos', s.x.toFixed(2), s.z.toFixed(2));
  }
  s = await getState(); log('walk done pos', s.x.toFixed(2), s.z.toFixed(2), 'distClaire', Math.hypot(s.x - np.x, s.z - np.z).toFixed(2), 'target', s.target); await shot('path-at-claire');
  d = await getDom();
  // face Claire and talk if no dialog
  if (!dialogOpen(d)) {
    const dx = np.x - s.x, dz = np.z - s.z; const k = Math.abs(dx) > Math.abs(dz) ? (dx > 0 ? keys[3] : keys[2]) : (dz > 0 ? keys[1] : keys[0]);
    await hold(k.code, k.key, k.vk, 180); await sleep(300); s = await getState(); log('after face', s.x.toFixed(2), s.z.toFixed(2), 'distClaire', Math.hypot(s.x - np.x, s.z - np.z).toFixed(2), 'target', s.target);
    await tap('Space', ' ', 32, 85); await sleep(1200); for (let i = 0; i < 12; i++) { d = await getDom(); if (dialogOpen(d)) break; await sleep(350); }
  }
  log('dialog open=', dialogOpen(d));
  if (dialogOpen(d)) {
    let seen = new Set(), askShot = false, choiceShot = new Set(), speakerShot = new Set(), spaceCount = 0, clickBudget = 9;
    for (let it = 0; it < 130; it++) {
      d = await getDom(); s = await getState(); if (!dialogOpen(d)) { if ((s.flags || []).includes('met-claire') && spaceCount < 100) { log('dialog closed -> Space to reopen menu'); await tap('Space', ' ', 32, 85); await sleep(900); d = await getDom(); if (!dialogOpen(d)) break; } else break; }
      const labels = (d.choices || []).map(c => c.label || c.text).join(' | '); const kk = [d.speaker, d.text, d.ask, labels, d.choicesClass, (d.overlay || []).map(o => o.text + ':' + o.display).join(',')].join('\u0001');
      if (!seen.has(kk)) { seen.add(kk); const snap = { at: new Date().toISOString(), speaker: d.speaker, title: d.title, nameClass: d.nameClass, nameHtml: d.nameHtml, speakerHtml: d.speakerHtml, text: d.text, textOn: d.textOn, textAll: d.textAll, ask: d.ask, askRect: d.askRect, askOn: d.askOn, askAll: d.askAll, askHtml: d.askHtml, choices: d.choices, choicesClass: d.choicesClass, overlay: d.overlay, stats: d.stats, state: s, body: d.body }; rec.snapshots.push(snap); save();
        log('SNAP speaker=' + JSON.stringify(d.speaker) + ' title=' + JSON.stringify(d.title) + ' text=' + JSON.stringify(one(d.text).slice(0, 80)) + ' textOn=' + d.textOn + '/' + d.textAll + ' ask=' + JSON.stringify(one(d.ask).slice(0, 100)) + ' askRect=' + d.askRect.join(',') + ' askOn=' + d.askOn + '/' + d.askAll + ' choices=[' + labels + '] choicesCls=' + d.choicesClass + ' overlay=' + JSON.stringify((d.overlay || []).map(o => (o.id || 'box') + ':' + o.display + ':' + one(o.text).slice(0, 45)))); }
      if (d.speaker && d.speaker.trim() && !speakerShot.has(d.speaker)) { speakerShot.add(d.speaker); await shot('path-speaker-' + speakerShot.size); }
      const hasAsk = one(d.ask).length > 0; if (hasAsk && !askShot && (d.askOn > 0 || (d.overlay || []).some(o => o.display !== 'none' && o.rect && o.rect[2] > 0))) { askShot = true; await shot('path-ask-visible'); }
      const choicesVisible = /is-on/.test(d.choicesClass || '') && d.choices && d.choices.length > 0 && d.choices[0].rect[2] > 0;
      if (choicesVisible) {
        if (!choiceShot.has(labels)) { choiceShot.add(labels); await sleep(450); await shot('path-choices-' + choiceShot.size); }
        if (clickBudget > 0) { await sleep(700); const d2 = await getDom(); if (d2 && /is-on/.test(d2.choicesClass || '') && d2.choices.length > 0 && d2.choices[0].rect[2] > 0) { const r = d2.choices[0].rect; await clickAt(r[0] + r[2] / 2, r[1] + r[3] / 2, 'choice:' + (d2.choices[0].label || d2.choices[0].text)); rec.clicks[rec.clicks.length - 1].labelText = d2.choices[0].label; clickBudget--; await sleep(1000); continue; } }
        log('choices captured; budget exhausted'); break;
      }
      await sleep(600); await tap('Space', ' ', 32, 80); spaceCount++; await sleep(900);
    }
  }
  rec.finishedAt = new Date().toISOString(); rec.lastState = await getState(); rec.lastDom = await getDom(); save(); log('done snapshots', rec.snapshots.length, 'shots', rec.shots.length, 'clicks', rec.clicks.length, 'errors', rec.errors.length);
} catch (e) { rec.errors.push(String(e && e.stack || e)); log('FATAL', String(e)); save(); } finally { try { ws.close(); } catch { } }
