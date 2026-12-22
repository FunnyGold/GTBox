// Round18 quick real Electron regression: title inline <b> whole-sentence translation, Continue click, choice page, no console exceptions.
import fs from 'node:fs'; import path from 'node:path'; import { spawnSync } from 'node:child_process';
const [port, out, ocr] = process.argv.slice(2); fs.mkdirSync(out, { recursive: true });
const sleep = ms => new Promise(r => setTimeout(r, ms));
const list = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json(); const t = list.find(x => x.type === 'page'); const ws = new WebSocket(t.webSocketDebuggerUrl); await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });
let mid = 0; const pend = new Map(); const events = [];
ws.onmessage = ev => { const m = JSON.parse(ev.data); if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); } else if (m.method) events.push({ method: m.method, params: m.params }); };
const send = (method, params = {}, timeout = 20000) => new Promise((res, rej) => { const id = ++mid; const tm = setTimeout(() => rej(new Error('timeout ' + method)), timeout); pend.set(id, m => { clearTimeout(tm); m.error ? rej(new Error(m.error.message)) : res(m.result); }); ws.send(JSON.stringify({ id, method, params })); });
async function ev(expression) { const r = await send('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true }); if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text); return r.result?.value; }
async function clickAt(x, y) { await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x, y }); await sleep(30); await send('Input.dispatchMouseEvent', { type: 'mousePressed', x, y, button: 'left', clickCount: 1 }); await sleep(70); await send('Input.dispatchMouseEvent', { type: 'mouseReleased', x, y, button: 'left', clickCount: 1 }); }
async function shot(name) { const r = await send('Page.captureScreenshot', { format: 'png', fromSurface: true }); const png = path.join(out, name + '.png'); fs.writeFileSync(png, Buffer.from(r.data, 'base64')); let text = ''; if (ocr) { const rs = spawnSync(ocr, [png, 'zh-Hans-CN'], { encoding: 'utf8', timeout: 30000, maxBuffer: 16 * 1024 * 1024 }); const raw = String(rs.stdout || ''); fs.writeFileSync(path.join(out, name + '.ocr.zh.txt'), raw); const m = raw.match(/^TEXT=(.*)$/m); text = m ? m[1] : ''; } console.log('SHOT', name, text.slice(0, 450)); return text; }
const result = { startedAt: new Date().toISOString(), errors: [], shots: [], events: [] };
try {
  await send('Runtime.enable'); await send('Page.enable'); await send('Log.enable');
  let b = '';
  for (let i = 0; i < 80; i++) { b = String(await ev('document.body?document.body.innerText:""') || ''); if (/感谢游玩/.test(b)) break; await sleep(500); }
  const title = JSON.parse(await ev(`JSON.stringify((function(){var b=document.body?document.body.innerText:'';var bs=Array.from(document.querySelectorAll('b')).map(function(x){return {text:x.textContent,html:x.outerHTML.slice(0,200),parent:(x.parentElement?x.parentElement.textContent:'').slice(0,320)};});var gt={};try{gt=JSON.parse(window.__gtboxStats());}catch(e){};return {body:b.slice(0,1400),bolds:bs,stats:gt};})())`));
  result.title = title; console.log('TITLE body:', title.body.replace(/\s+/g, ' ').slice(0, 360));
  console.log('TITLE bolds:', JSON.stringify(title.bolds)); console.log('STATS:', JSON.stringify(title.stats));
  result.shots.push({ name: 'title', text: await shot('r18-title') });
  result.titleInlineOk = /【GT测试】在 Patreon 关注开发进展/.test(title.body) && title.bolds.some(x => x.text === 'Patreon') && !title.body.includes('Player app');
  const btns = JSON.parse(await ev(`JSON.stringify(Array.from(document.querySelectorAll('button')).map(function(b){var r=b.getBoundingClientRect();return {t:(b.innerText||'').trim(),x:r.left+r.width/2,y:r.top+r.height/2,w:r.width,h:r.height};}).filter(function(b){return b.w>0&&b.h>0&&/继续|Continue/.test(b.t)&&!/支持|赞助|Support/.test(b.t);}))`) || '[]');
  if (!btns.length) throw new Error('no Continue button');
  await clickAt(btns[0].x, btns[0].y);
  let choiceBody = '';
  for (let i = 0; i < 30; i++) { await sleep(300); choiceBody = String(await ev('document.body?document.body.innerText:""') || ''); if (/新的旅程/.test(choiceBody)) break; }
  result.choiceBody = choiceBody.slice(0, 900);
  result.choiceOk = /新的旅程/.test(choiceBody) && /继续游戏/.test(choiceBody) && /回到农场，回到她的身边/.test(choiceBody);
  console.log('CHOICE body:', choiceBody.replace(/\s+/g, ' ').slice(0, 300)); console.log('CHOICE ok:', result.choiceOk);
  result.shots.push({ name: 'choice', text: await shot('r18-choice') });
  await sleep(1200);
  const afterStats = JSON.parse(await ev('window.__gtboxStats?window.__gtboxStats():"{}"') || '{}'); result.stats = afterStats;
  console.log('STATS after:', JSON.stringify(afterStats));
  result.exceptionEvents = events.filter(e => e.method === 'Runtime.exceptionThrown').length;
  result.logErrors = events.filter(e => e.method === 'Log.entryAdded' && /error/i.test(e.params?.entry?.level || '')).length;
  result.eventMethods = [...new Set(events.map(e => e.method))];
  console.log('exceptions:', result.exceptionEvents, 'logErrors:', result.logErrors, 'events:', JSON.stringify(result.eventMethods));
  result.finishedAt = new Date().toISOString();
} catch (e) { result.errors.push(String(e && e.stack || e)); console.log('ERR', String(e)); }
fs.writeFileSync(path.join(out, 'r18-real-result.json'), JSON.stringify(result, null, 2)); ws.close();
