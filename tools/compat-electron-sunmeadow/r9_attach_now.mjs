import fs from 'node:fs'; import {spawnSync} from 'node:child_process';
const port=process.argv[2]; const out=process.argv[3];
const list=await (await fetch(`http://127.0.0.1:${port}/json/list`)).json(); const t=list.find(x=>x.type==='page');
const ws=new WebSocket(t.webSocketDebuggerUrl); await new Promise((r,j)=>{ws.onopen=r;ws.onerror=j});
let id=0;const p=new Map();ws.onmessage=e=>{const m=JSON.parse(e.data);if(m.id&&p.has(m.id)){p.get(m.id)(m);p.delete(m.id)}};
const send=(method,params={})=>new Promise((res,rej)=>{const i=++id;p.set(i,m=>m.error?rej(new Error(m.error.message)):res(m.result));ws.send(JSON.stringify({id:i,method,params}))});
const ev=async expression=>{const r=await send('Runtime.evaluate',{expression,returnByValue:true,awaitPromise:true});return r.result?.value};
const sleep=ms=>new Promise(r=>setTimeout(r,ms));
const kd=(type,code,key,vk)=>send('Input.dispatchKeyEvent',{type,code,key,windowsVirtualKeyCode:vk,nativeVirtualKeyCode:vk});
fs.mkdirSync(out,{recursive:true});
const log=async(tag)=>{const x=await ev(`JSON.stringify({body:(document.body?.innerText||'').slice(0,700),luRoot:document.querySelector('#luminati-ui')?.className,dlg:document.querySelector('#luminati-ui .lu-dialog')?.className,text:document.querySelector('#luminati-ui .lu-dialog__text')?.innerText||'',speaker:document.querySelector('#luminati-ui .lu-dialog__speaker')?.textContent||null,speakerHtml:document.querySelector('#luminati-ui .lu-dialog__speaker')?.outerHTML||null,nameClass:document.querySelector('#luminati-ui .lu-dialog__name')?.className||null,ask:document.querySelector('#luminati-ui .lu-dialog__ask-text')?.innerText||null,askRect:(()=>{const e=document.querySelector('#luminati-ui .lu-dialog__ask-text');if(!e)return null;const r=e.getBoundingClientRect();return [r.left,r.top,r.width,r.height]})(),askOn:document.querySelectorAll('#luminati-ui .lu-dialog__ask-text .lu-c.is-on').length,askAll:document.querySelectorAll('#luminati-ui .lu-dialog__ask-text .lu-c').length,choices:Array.from(document.querySelectorAll('.lu-choice')).map(c=>({text:c.textContent,label:c.querySelector('.lu-choice__label')?.textContent||null,html:c.querySelector('.lu-choice__label')?.outerHTML||''})),choicesClass:document.querySelector('.lu-dialog__choices')?.className||null,overlay:(document.getElementById('__gtbox_type_overlay')?.shadowRoot?Array.from(document.getElementById('__gtbox_type_overlay').shadowRoot.children).map(b=>({text:b.textContent,display:b.style.display})):[]),stats:(()=>{try{return JSON.parse(window.__gtboxStats())}catch{return null}})()})`); fs.writeFileSync(`${out}/attach-${tag}.json`,x); console.log('STATE',tag,x.slice(0,1200)); };
await log('before');
await kd('rawKeyDown','KeyW','w',87); await sleep(200); await kd('keyUp','KeyW','w',87); await sleep(350);
const tgt=await ev(`JSON.stringify((()=>{const r=window.__ranch; if(!r)return null; const t=r.game._target; return t?{kind:t.kind,npc:t.npc?.id||null,it:t.it?.id||null}:null})())`); console.log('target',tgt);
await kd('rawKeyDown','Space',' ',32); await sleep(80); await kd('keyUp','Space',' ',32); await sleep(1500);
await log('after-space');
const shot=await send('Page.captureScreenshot',{format:'png',fromSurface:true}); const png=`${out}/attach-after-space.png`; fs.writeFileSync(png,Buffer.from(shot.data,'base64'));
const ocr=process.argv[4]; if(ocr){ const r=spawnSync(ocr,[png,'zh-Hans-CN'],{encoding:'utf8',timeout:30000}); const txt=r.stdout||''; fs.writeFileSync(`${out}/attach-after-space.ocr.zh.txt`,txt); console.log('OCR',txt.split('\n').find(x=>x.startsWith('TEXT='))?.slice(0,400)||''); }
ws.close();
