// Attach to already-running game at door/any state, press Space/Enter, then advance dialogue capturing DOM+OCR.
import fs from 'node:fs'; import path from 'node:path'; import { spawnSync } from 'node:child_process';
const [port, out, ocr, tag] = process.argv.slice(2); fs.mkdirSync(out, { recursive: true });
const sleep = ms => new Promise(r => setTimeout(r, ms));
const logFile = path.join(out, 'r10-attach.log');
function log(...a) { const s = a.map(x => typeof x === 'string' ? x : JSON.stringify(x)).join(' '); console.log(new Date().toISOString().slice(11, 23), s); fs.appendFileSync(logFile, new Date().toISOString() + ' ' + s + '\n'); }
const rec = { tag, startedAt: new Date().toISOString(), snapshots: [], shots: [], clicks: [], errors: [] }; const save = () => fs.writeFileSync(path.join(out, 'r10-attach-result.json'), JSON.stringify(rec, null, 2));
const list = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json(); const t = list.find(x => x.type === 'page');
const ws = new WebSocket(t.webSocketDebuggerUrl); await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });
let mid = 0; const pend = new Map(); ws.onmessage = ev => { const m = JSON.parse(ev.data); if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); } };
const send = (method, params = {}, timeout = 15000) => new Promise((res, rej) => { const id = ++mid; const tm = setTimeout(() => rej(new Error('timeout ' + method)), timeout); pend.set(id, m => { clearTimeout(tm); m.error ? rej(new Error(m.error.message)) : res(m.result); }); ws.send(JSON.stringify({ id, method, params })); });
async function ev(expression) { const r = await send('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true }); if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text); return r.result?.value; }
async function tap(code, key, vk, ms = 80) { await send('Input.dispatchKeyEvent', { type: 'rawKeyDown', code, key, windowsVirtualKeyCode: vk, nativeVirtualKeyCode: vk }); await sleep(ms); await send('Input.dispatchKeyEvent', { type: 'keyUp', code, key, windowsVirtualKeyCode: vk, nativeVirtualKeyCode: vk }); }
async function clickAt(x, y, label) { await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x, y }); await sleep(30); await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 }); await sleep(70); await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 }); rec.clicks.push({ at: new Date().toISOString(), x, y, label }); log('CLICK', label, x, y); }
const stateJs = `JSON.stringify((function(){try{var r=window.__ranch;if(!r||!r.game||!r.game.player||!r.game.player.position)return {ready:false};var g=r.game;var np=[];g.npcs.forEach(function(n){if(n.present)np.push({id:n.id,name:n.name,x:n.position.x,z:n.position.z});});return {ready:true,x:g.player.position.x,z:g.player.position.z,y:g.player.position.y,flags:(r.state&&r.state.flags)||[],region:g.region,busy:!!g.busy,npcs:np};}catch(e){return {err:String(e)}}})())`;
const domJs = `JSON.stringify((function(){var ui=document.querySelector('#luminati-ui');var dlg=ui?ui.querySelector('.lu-dialog'):null;var te=dlg?dlg.querySelector('.lu-dialog__text'):null;var ask=dlg?dlg.querySelector('.lu-dialog__ask-text'):null;var sp=dlg?dlg.querySelector('.lu-dialog__speaker'):null;var ti=dlg?dlg.querySelector('.lu-dialog__title'):null;var nm=dlg?dlg.querySelector('.lu-dialog__name'):null;var rr=function(e){if(!e)return [0,0,0,0];var r=e.getBoundingClientRect();return [Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)];};var teS=te?Array.from(te.querySelectorAll('.lu-c')):[];var askS=ask?Array.from(ask.querySelectorAll('.lu-c')):[];var on=function(a){return a.filter(function(s){return s.classList.contains('is-on');}).length;};var choices=Array.from(document.querySelectorAll('.lu-choice')).map(function(c){var lab=c.querySelector('.lu-choice__label');var r=(lab||c).getBoundingClientRect();return {text:c.textContent,label:lab?lab.textContent:null,labelHtml:lab?lab.outerHTML.slice(0,400):null,rect:[Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)]};});var ce=document.querySelector('.lu-dialog__choices');var host=document.getElementById('__gtbox_type_overlay');var boxes=host&&host.shadowRoot?Array.from(host.shadowRoot.children):[];var gt={};try{gt=JSON.parse(window.__gtboxStats());}catch(e){};return {luRoot:ui?ui.className:null,dlgClass:dlg?dlg.className:null,text:te?te.innerText:null,textOn:on(teS),textAll:teS.length,ask:ask?ask.innerText:null,askRect:rr(ask),askOn:on(askS),askAll:askS.length,askHtml:ask?ask.outerHTML.slice(0,400):null,speaker:sp?sp.textContent:null,speakerHtml:sp?sp.outerHTML:null,title:ti?ti.textContent:null,nameClass:nm?nm.className:null,nameHtml:nm?nm.outerHTML.slice(0,800):null,choices:choices,choicesClass:ce?ce.className:null,overlay:boxes.map(function(b){return {id:b.id||'',text:b.textContent,display:b.style.display||'',rect:rr(b)};}),body:(document.body?document.body.innerText:'').slice(0,900),stats:gt};})())`;
async function getState() { try { return JSON.parse(await ev(stateJs)); } catch (e) { return { err: String(e) }; } }
async function getDom() { try { return JSON.parse(await ev(domJs)); } catch (e) { return null; } }
async function shot(name) { try { const r = await send('Page.captureScreenshot', { format: 'png', fromSurface: true }, 15000); const png = path.join(out, name + '.png'); fs.writeFileSync(png, Buffer.from(r.data, 'base64')); const o = { name, png: path.basename(png), textZh: '' }; if (ocr) { const rs = spawnSync(ocr, [png, 'zh-Hans-CN'], { encoding: 'utf8', timeout: 30000, maxBuffer: 16 * 1024 * 1024 }); const raw = String(rs.stdout || ''); fs.writeFileSync(path.join(out, name + '.ocr.zh.txt'), raw); const m = raw.match(/^TEXT=(.*)$/m); o.textZh = m ? m[1] : ''; } rec.shots.push(o); save(); log('SHOT', name, (o.textZh || '').slice(0, 300)); } catch (e) { rec.errors.push('shot ' + e); } }
const one = s => String(s || '').replace(/\s+/g, ' ').trim();
const dialogOpen = d => !!d && /--dialog/.test(d.luRoot || '') && /is-open/.test(d.dlgClass || '');
try {
  await send('Runtime.enable'); await send('Page.enable');
  let s = await getState(), d = await getDom(); log('attached', s, 'luRoot=', d?.luRoot, 'dlg=', d?.dlgClass, 'body=', one(d?.body).slice(0, 160));
  await shot('attach-before');
  if (!dialogOpen(d)) {
    for (const k of [['Space', ' ', 32], ['Enter', 'Enter', 13], ['Space', ' ', 32], ['Enter', 'Enter', 13]]) {
      log('press', k[0]); await tap(k[0], k[1], k[2], 90); await sleep(350);
      for (let i = 0; i < 8; i++) { await sleep(350); d = await getDom(); s = await getState(); if (dialogOpen(d) || s.region && s.region !== 'Sunmeadow Ranch') break; }
      if (dialogOpen(d) || (s.region && s.region !== 'Sunmeadow Ranch')) break;
    }
    log('after enter press state', s, 'dlgOpen=', dialogOpen(d)); await shot('attach-after-enter');
  }
  let seen = new Set(), askShot = false, choiceShot = new Set(), speakerShot = new Set(), spaceCount = 0, clickBudget = 9;
  for (let it = 0; it < 150; it++) {
    d = await getDom(); s = await getState();
    if (!dialogOpen(d)) {
      // dialogue closed: if met-claire, press Space to open Claire menu; else quit
      if ((s.flags || []).includes('met-claire') && spaceCount < 60) { log('no dialog; met-claire -> Space to open menu'); await tap('Space', ' ', 32, 85); await sleep(1100); d = await getDom(); if (!dialogOpen(d)) break; } else { log('dialog not open, flags', s.flags, 'waiting'); await sleep(500); d = await getDom(); if (!dialogOpen(d) && it > 10) break; continue; }
    }
    const labels = (d.choices || []).map(c => c.label || c.text).join(' | ');
    const key = [d.speaker, d.text, d.ask, labels, d.choicesClass, (d.overlay || []).map(o => o.text + ':' + o.display).join(',')].join('\u0001');
    if (!seen.has(key)) {
      seen.add(key); const snap = { at: new Date().toISOString(), speaker: d.speaker, title: d.title, nameClass: d.nameClass, nameHtml: d.nameHtml, speakerHtml: d.speakerHtml, text: d.text, textOn: d.textOn, textAll: d.textAll, ask: d.ask, askRect: d.askRect, askOn: d.askOn, askAll: d.askAll, choices: d.choices, choicesClass: d.choicesClass, overlay: d.overlay, stats: d.stats, state: s, body: d.body }; rec.snapshots.push(snap); save();
      log('SNAP speaker=' + JSON.stringify(d.speaker) + ' nameCls=' + d.nameClass + ' text=' + JSON.stringify(one(d.text).slice(0, 90)) + ' textOn=' + d.textOn + '/' + d.textAll + ' ask=' + JSON.stringify(one(d.ask).slice(0, 80)) + ' askRect=' + d.askRect.join(',') + ' askOn=' + d.askOn + '/' + d.askAll + ' choices=[' + labels + '] choicesCls=' + d.choicesClass + ' overlay=' + JSON.stringify((d.overlay || []).map(o => (o.id || 'box') + ':' + o.display + ':' + one(o.text).slice(0, 50))));
    }
    if (d.speaker && d.speaker.trim() && !speakerShot.has(d.speaker)) { speakerShot.add(d.speaker); await shot('attach-speaker-' + speakerShot.size); }
    const hasAsk = one(d.ask).length > 0;
    if (hasAsk && !askShot && (d.askOn > 0 || (d.overlay || []).some(o => o.display !== 'none' && o.rect && o.rect[2] > 0))) { askShot = true; await shot('attach-ask-visible'); }
    const choicesVisible = d.choices && d.choices.length > 0 && d.choices[0].rect[2] > 0 && /is-on/.test(d.choicesClass || '');
    if (choicesVisible) {
      if (!choiceShot.has(labels)) { choiceShot.add(labels); await sleep(450); await shot('attach-choices-' + choiceShot.size); }
      if (clickBudget > 0) { await sleep(700); const d2 = await getDom(); if (d2 && d2.choices && d2.choices[0].rect[2] > 0 && /is-on/.test(d2.choicesClass || '')) { const r = d2.choices[0].rect; await clickAt(r[0] + r[2] / 2, r[1] + r[3] / 2, 'choice:' + (d2.choices[0].label || d2.choices[0].text)); clickBudget--; rec.clicks.push({ action: 'choice', label: d2.choices[0].label || d2.choices[0].text, speaker: d2.speaker, ask: d2.ask }); await sleep(1100); continue; } }
      log('choices captured; no budget'); break;
    }
    await sleep(650); await tap('Space', ' ', 32, 80); spaceCount++; await sleep(950);
  }
  rec.finishedAt = new Date().toISOString(); rec.lastState = await getState(); rec.lastDom = await getDom(); save(); log('done snapshots', rec.snapshots.length, 'shots', rec.shots.length, 'clicks', rec.clicks.length, 'errors', rec.errors.length);
} catch (e) { rec.errors.push(String(e && e.stack || e)); log('FATAL', String(e)); save(); } finally { try { ws.close(); } catch { } }
