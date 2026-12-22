// Login/navigate title -> Continue -> choice -> Space -> wait saved HUD inside house; no game state writes.
const [port] = process.argv.slice(2); const sleep = ms => new Promise(r => setTimeout(r, ms));
const list = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json(); const t = list.find(x => x.type === 'page'); const ws = new WebSocket(t.webSocketDebuggerUrl); await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });
let mid = 0; const pend = new Map(); ws.onmessage = ev => { const m = JSON.parse(ev.data); if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); } };
const send = (method, params = {}, timeout = 20000) => new Promise((res, rej) => { const id = ++mid; const tm = setTimeout(() => rej(new Error('timeout ' + method)), timeout); pend.set(id, m => { clearTimeout(tm); m.error ? rej(new Error(m.error.message)) : res(m.result); }); ws.send(JSON.stringify({ id, method, params })); });
async function ev(expression) { const r = await send('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true }); if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text); return r.result?.value; }
async function tap(code, key, vk, ms = 80) { await send('Input.dispatchKeyEvent', { type: 'rawKeyDown', code, key, windowsVirtualKeyCode: vk, nativeVirtualKeyCode: vk }); await sleep(ms); await send('Input.dispatchKeyEvent', { type: 'keyUp', code, key, windowsVirtualKeyCode: vk, nativeVirtualKeyCode: vk }); }
async function clickAt(x, y) { await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x, y }); await sleep(30); await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 }); await sleep(70); await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 }); }
const body = async () => String(await ev('document.body?document.body.innerText:""') || '');
const state = async () => { try { return JSON.parse(await ev(`JSON.stringify((function(){try{var r=window.__ranch,g=r.game,p=g.player;return {ready:true,x:p.position.x,z:p.position.z,region:g.region||'',flags:(r.state&&r.state.flags)||[],busy:!!g.busy};}catch(e){return {ready:false,err:String(e)}}})())`)); } catch (e) { return { ready: false, err: String(e) }; } };
const onHud = async () => { const s = await state(), b = await body(); return s.ready && !!s.region && /WASD|操作/.test(b) && !/感谢游玩|新的旅程/.test(b); };
let clicked = false, choicePressed = false, anyPressed = 0;
for (let i = 0; i < 110; i++) {
  if (await onHud()) { console.log('HUD_READY', JSON.stringify(await state())); ws.close(); process.exit(0); }
  const b = await body();
  if (!clicked && /感谢游玩/.test(b)) {
    const raw = await ev(`JSON.stringify(Array.from(document.querySelectorAll('button')).map(function(b){var r=b.getBoundingClientRect();return {t:(b.innerText||'').trim(),x:r.left+r.width/2,y:r.top+r.height/2,w:r.width,h:r.height};}).filter(function(b){return b.w>0&&b.h>0&&/继续|Continue/.test(b.t)&&!/支持|赞助|Support/.test(b.t);}))`);
    const btns = JSON.parse(raw || '[]');
    if (btns.length) { console.log('click title Continue once at', btns[0].x, btns[0].y); await clickAt(btns[0].x, btns[0].y); clicked = true; await sleep(1600); continue; }
  }
  if (clicked && !choicePressed && /新的旅程/.test(b)) { console.log('choice reached; body=' + b.slice(0,180)); await sleep(3000); console.log('after settle -> Space'); choicePressed = true; await tap('Space', ' ', 32, 85); await sleep(1900); continue; }
  if (clicked && /Press any key/.test(b) && anyPressed < 2) { anyPressed++; console.log('Press-any-key screen -> Space'); await tap('Space', ' ', 32, 85); await sleep(1600); continue; }
  await sleep(500);
}
console.log('LOGIN_FAILED', JSON.stringify(await state()), (await body()).slice(0, 200)); ws.close(); process.exit(1);
