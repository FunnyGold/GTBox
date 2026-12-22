// Round19 stable saved-game loader: title Continue -> choice menu -> real mouse click on 继续游戏 item (never default 新的旅程).
import fs from 'node:fs'; import path from 'node:path';
const [port, out] = process.argv.slice(2); fs.mkdirSync(out, { recursive: true }); const sleep = ms => new Promise(r => setTimeout(r, ms));
const log = (...a) => { const s = a.map(x => typeof x === 'string' ? x : JSON.stringify(x)).join(' '); console.log(new Date().toISOString().slice(11, 23), s); try { fs.appendFileSync(path.join(out, 'r19-load.log'), new Date().toISOString() + ' ' + s + '\n'); } catch { } };
const rec = { startedAt: new Date().toISOString() }; const save = () => fs.writeFileSync(path.join(out, 'r19-load-result.json'), JSON.stringify(rec, null, 2)); save();
const list = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json(); const t = list.find(x => x.type === 'page'); const ws = new WebSocket(t.webSocketDebuggerUrl); await new Promise((r, j) => { ws.onopen = r; ws.onerror = j; });
let id = 0; const pend = new Map(); ws.onmessage = e => { const m = JSON.parse(e.data); if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); } };
const send = (method, params = {}, timeout = 20000) => new Promise((res, rej) => { const i = ++id; const tm = setTimeout(() => rej(new Error('timeout ' + method)), timeout); pend.set(i, m => { clearTimeout(tm); m.error ? rej(new Error(m.error.message)) : res(m.result); }); ws.send(JSON.stringify({ id: i, method, params })); });
async function ev(expression) { const r = await send('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true }); if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text); return r.result?.value; }
async function clickAt(x, y, label) { await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x, y }); await sleep(40); await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 }); await sleep(80); await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 }); log('CLICK', label, x, y); }
const body = async () => String(await ev('document.body?document.body.innerText:""') || '');
const state = async () => { try { return JSON.parse(await ev(`JSON.stringify((function(){try{var r=window.__ranch,g=r.game,p=g.player;var np=[];g.npcs.forEach(function(n){if(n.present)np.push({id:n.id,name:n.name,x:n.position.x,z:n.position.z});});return {ready:true,x:p.position.x,z:p.position.z,flags:(r.state&&r.state.flags)||[],region:g.region||'',busy:!!g.busy,npcs:np};}catch(e){return {ready:false,err:String(e)}}})())`)); } catch (e) { return { ready: false, err: String(e) }; } };
try {
  await send('Runtime.enable'); await send('Page.enable');
  let b = ''; for (let i = 0; i < 80; i++) { b = await body(); if (/感谢游玩/.test(b)) break; await sleep(500); }
  log('title ready', /感谢游玩/.test(b));
  const btns = JSON.parse(await ev(`JSON.stringify(Array.from(document.querySelectorAll('button')).map(function(b){var r=b.getBoundingClientRect();return {t:(b.innerText||'').trim(),x:r.left+r.width/2,y:r.top+r.height/2,w:r.width,h:r.height};}).filter(function(b){return b.w>0&&b.h>0&&/继续|Continue/.test(b.t)&&!/支持|赞助|Support/.test(b.t);}))`) || '[]');
  rec.titleButtons = btns; if (!btns.length) throw new Error('no title Continue button'); await clickAt(btns[0].x, btns[0].y, 'title-continue');
  let menu = [];
  for (let i = 0; i < 40; i++) { await sleep(300); menu = JSON.parse(await ev(`JSON.stringify(Array.from(document.querySelectorAll('.lu-title__menu-item')).map(function(e){var r=e.getBoundingClientRect();return {idx:e.dataset.index||'',text:(e.innerText||'').trim(),ariaCurrent:e.getAttribute('aria-current')||'',rect:[Math.round(r.left),Math.round(r.top),Math.round(r.width),Math.round(r.height)],html:e.outerHTML.slice(0,500)};}))`) || '[]'); if (menu.length) break; }
  rec.choiceBody = (await body()).slice(0, 1000); rec.menu = menu; save(); log('choice body', rec.choiceBody.replace(/\s+/g, ' ').slice(0, 300)); log('menu items', menu.map(m => `${m.idx}|${m.text}|cur=${m.ariaCurrent}|${m.rect.join(',')}`).join(' ;; '));
  const cont = menu.find(m => /继续游戏/.test(m.text) && m.rect[2] > 0);
  if (!cont) throw new Error('no 继续游戏 menu item');
  const r = cont.rect; await clickAt(r[0] + r[2] / 2, r[1] + r[3] / 2, 'menu-continue-game');
  let s = { ready: false }; let dlgOpen = false, hud = false;
  for (let i = 0; i < 90; i++) { await sleep(500); s = await state(); b = await body(); dlgOpen = /--dialog/.test(String(await ev("document.querySelector('#luminati-ui')?.className||''"))) ; if (s.ready && dlgOpen) break; if (s.ready && s.region && /WASD|操作/.test(b)) { hud = true; break; } if (i === 5 && /新的旅程/.test(b) && menu.length) { log('still choice after click; trying keyboard ArrowUp+Space'); await send('Input.dispatchKeyEvent', { type: 'rawKeyDown', code: 'ArrowUp', key: 'ArrowUp', windowsVirtualKeyCode: 38 }); await send('Input.dispatchKeyEvent', { type: 'keyUp', code: 'ArrowUp', key: 'ArrowUp', windowsVirtualKeyCode: 38 }); await sleep(300); await send('Input.dispatchKeyEvent', { type: 'rawKeyDown', code: 'Space', key: ' ', windowsVirtualKeyCode: 32 }); await send('Input.dispatchKeyEvent', { type: 'keyUp', code: 'Space', key: ' ', windowsVirtualKeyCode: 32 }); } }
  rec.after = { state: s, dlgOpen, hud, body: b.slice(0, 500) }; save(); log('after click state', s, 'dlgOpen=', dlgOpen, 'hud=', hud); log('body', b.replace(/\s+/g, ' ').slice(0, 260));
  log('DONE'); ws.close();
} catch (e) { rec.error = String(e && e.stack || e); save(); log('ERR', String(e)); try { ws.close(); } catch { } process.exitCode = 1; }
