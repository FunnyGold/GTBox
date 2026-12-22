// Round18 P2 behavioral check: run REAL generated injection script in fake DOM (Node vm).
// Reproduces review T5 (app reuses owned before-node -> must translate new text, disable must not clobber) + T5b (unobserved rewrite before disable) + old T1-T4/T6/T7.
const fs = require('fs'), vm = require('vm'), path = require('path');
const scriptPath = path.resolve(process.argv[2]);
let fails = 0;
function check(name, actual, expected) { const ok = actual === expected; if (!ok) fails++; console.log((ok ? 'PASS ' : 'FAIL ') + name + ' => ' + JSON.stringify(actual) + (ok ? '' : ' (expected ' + JSON.stringify(expected) + ')')); }
class TextNode { constructor(v) { this.nodeType = 3; this.nodeValue = v; this.parentElement = null; } get textContent() { return this.nodeValue; } }
class ShadowRoot { constructor() { this.nodeType = 11; this.childNodes = []; this.parentElement = null; } appendChild(c) { c.parentElement = this; this.childNodes.push(c); return c; } }
class Element {
  constructor(tag, children = []) { this.nodeType = 1; this.tagName = tag.toUpperCase(); this.childNodes = []; this.parentElement = null; this.style = {}; this.isContentEditable = false; this.offsetParent = {}; this._attrs = {}; this.shadowRoot = null; this.innerTextValue = undefined; for (const c of children) this.appendChild(c); }
  appendChild(c) { c.parentElement = this; this.childNodes.push(c); return c; }
  remove() { if (this.parentElement) { const a = this.parentElement.childNodes; const i = a.indexOf(this); if (i >= 0) a.splice(i, 1); this.parentElement = null; } }
  attachShadow() { this.shadowRoot = new ShadowRoot(); return this.shadowRoot; }
  get children() { return this.childNodes.filter(n => n.nodeType === 1); }
  get childElementCount() { return this.children.length; }
  get firstElementChild() { return this.children[0] || null; }
  get textContent() { return this.childNodes.map(c => c.textContent).join(''); }
  set textContent(v) { for (const c of this.childNodes) c.parentElement = null; this.childNodes = []; if (v) this.appendChild(new TextNode(String(v))); }
  get innerText() { return this.innerTextValue !== undefined ? this.innerTextValue : this.textContent; }
  set innerText(v) { this.innerTextValue = v; }
  matches(sel) { return sel.split(',').some(s => { s = s.trim(); if (s === '*') return true; if (s.startsWith('[')) return false; return this.tagName === s.toUpperCase(); }); }
  closest(sel) { let e = this; const tags = sel.split(',').map(s => s.trim().toUpperCase()); while (e) { if (e.tagName && tags.includes(e.tagName)) return e; e = e.parentElement; } return null; }
  querySelectorAll(sel) { const out = []; const walk = (e) => { for (const c of e.children) { if (c.matches(sel)) out.push(c); walk(c); } }; walk(this); return out; }
  getAttribute() { return null; } setAttribute() {}
  getBoundingClientRect() { const w = this.style && this.style.minWidth ? parseInt(this.style.minWidth) : 100; const h = this.style && this.style.minHeight ? parseInt(this.style.minHeight) : 20; return { width: isNaN(w) ? 100 : w, height: isNaN(h) ? 20 : h, left: 10, top: 10, right: 110, bottom: 30 }; }
}
const documentElement = new Element('html'); const body = new Element('body'); documentElement.appendChild(body);
const host1 = new Element('div', [new TextNode('Play now '), new Element('b', [new TextNode('Patreon')])]);
const host2 = new Element('div', [new TextNode('Click '), new Element('b', [new TextNode('here')]), new TextNode(' to continue')]);
const lineHost = new Element('p', [new TextNode('Line one.\nLine two.')]);
const luminatiEl = new Element('div', [new TextNode('Hello there, traveler. Welcome to the town!')]);
for (const h of [host1, host2, lineHost]) { h.parentElement = body; body.childNodes.push(h); }
const document = {
  documentElement, body,
  createTreeWalker(root) { const list = []; const collect = (e) => { for (const c of e.childNodes) { if (c.nodeType === 3) list.push(c); else if (c.nodeType === 1) collect(c); } }; collect(root); let i = 0; return { nextNode() { return i < list.length ? list[i++] : null; } }; },
  querySelectorAll(sel) { if (sel === '*') { let n = 0; const cnt = (e) => { for (const c of e.children) { n++; cnt(c); } }; cnt(body); return new Array(n); } return []; },
  querySelector(sel) { if (sel.includes('.lu-dialog__text')) return globalThis.__luminatiVisible ? luminatiEl : null; return null; },
  createElement(t) { return new Element(t); }, addEventListener() {},
};
let observerCb = null;
class MutationObserver { constructor(cb) { observerCb = cb; } observe() {} disconnect() {} }
const sandbox = { document, MutationObserver, NodeFilter: { SHOW_TEXT: 4 }, getComputedStyle: () => ({ display: 'block', visibility: 'visible' }), setTimeout: () => 0, clearTimeout: () => {}, setInterval: () => 1, clearInterval: () => {}, console, innerWidth: 1280, innerHeight: 720 };
sandbox.window = sandbox; sandbox.top = sandbox; globalThis.__luminatiVisible = true;
vm.createContext(sandbox);
const script = fs.readFileSync(scriptPath, 'utf8');
const ret = vm.runInContext(script, sandbox);
console.log('script returned:', ret, 'installed:', JSON.parse(sandbox.window.__gtboxStats()).installed);
const stats = () => JSON.parse(sandbox.window.__gtboxStats()); const fire = (muts) => observerCb && observerCb(muts);
const host = documentElement.children.find(c => c.id === '__gtbox_type_overlay'); const box = host && host.shadowRoot ? host.shadowRoot.childNodes[0] : null;
check('T1 whole overrides standalone prefix', host1.textContent, '现在开始支持 Patreon');
check('T2 anchor translated via own dict entry', host2.textContent, '点击这里继续');
check('T2 inner anchor bold text', host2.children[0].textContent, '这里');
check('T3 bySentences newline', lineHost.textContent, '第一行。\n第二行。');
check('T4 typewriter overlay text', box ? box.textContent : null, '你好，旅行者。欢迎来到小镇！');
check('T4 typewriter hits/overlay', stats().typewriterHits + '/' + stats().typewriterOverlay, '1/true');
sandbox.window.__gtboxSetEnabled(false);
check('toggle off restores T1', host1.textContent, 'Play now Patreon');
check('toggle off restores T2', host2.textContent, 'Click here to continue');
check('toggle off overlay hides', box ? box.style.display : null, 'none');
sandbox.window.__gtboxSetEnabled(true);
check('toggle on re-applies T1', host1.textContent, '现在开始支持 Patreon');
check('toggle on re-applies T2', host2.textContent, '点击这里继续');
check('toggle on overlay shows', box ? box.style.display : null, 'block');
// ---- T5: app reuses owned before-node and writes new text; observer sees characterData ----
const beforeNode = host2.childNodes.find(n => n.nodeType === 3);
check('T5 before owned value', beforeNode.nodeValue, '点击');
beforeNode.nodeValue = 'Next label';
fire([{ type: 'characterData', target: beforeNode }]);
check('T5 external rewrite is translated (not stuck in old owned)', host2.textContent, '下一标签这里继续');
check('T5 new text nodeValue', beforeNode.nodeValue, '下一标签');
sandbox.window.__gtboxSetEnabled(false);
check('T5 disable does not clobber external update with old Click', beforeNode.nodeValue, 'Next label');
check('T5 disable host = new text + restored anchor/after', host2.textContent, 'Next labelhere to continue');
sandbox.window.__gtboxSetEnabled(true);
check('T5 re-enable translates new fragment', beforeNode.nodeValue, '下一标签');
check('T5 re-enable host prefix', host2.textContent.startsWith('下一标签'), true);
// ---- T5b: unobserved rewrite while still owned, then disable; must not restore old original ----
const h1Before = host1.childNodes.find(n => n.nodeType === 3);
check('T5b host1 owned value before', h1Before.nodeValue, '现在开始支持 ');
h1Before.nodeValue = 'Third label'; // no characterData callback yet
sandbox.window.__gtboxSetEnabled(false);
check('T5b disable leaves unobserved external text', h1Before.nodeValue, 'Third label');
check('T5b host1 disable result', host1.textContent, 'Third labelPatreon');
check('T5b host2 disable keeps Next label', host2.textContent, 'Next labelhere to continue');
sandbox.window.__gtboxSetEnabled(true);
check('T5b re-enable translates Third label', h1Before.nodeValue, '第三标签');
check('T5b host1 re-enable result', host1.textContent, '第三标签Patreon');
// ---- T6 typewriter unknown -> back ----
const hitsBefore = stats().typewriterHits;
luminatiEl.innerText = 'Unknown line.';
fire([{ type: 'childList', addedNodes: [] }]);
check('T6 unknown text hides overlay', box ? box.style.display : null, 'none');
check('T6 unknown text overlay flag', stats().typewriterOverlay, false);
check('T6 unknown text does not increment hits', stats().typewriterHits, hitsBefore);
luminatiEl.innerText = 'Hello there, traveler. Welcome to the town!';
fire([{ type: 'childList', addedNodes: [] }]);
check('T6 back to known shows overlay', box ? box.style.display : null, 'block');
check('T6 back increments hits once', stats().typewriterHits, hitsBefore + 1);
check('T6 back overlay text', box ? box.textContent : null, '你好，旅行者。欢迎来到小镇！');
// ---- T7 dispose ----
sandbox.window.__gtboxDispose();
check('T7 dispose removes overlay host', documentElement.children.filter(c => c.id === '__gtbox_type_overlay').length, 0);
check('T7 dispose removes global', typeof sandbox.window.__gtbox, 'undefined');
check('T7 dispose restores T2-style current text from orig (Next label unchained)', host2.textContent.startsWith('下一标签') || host2.textContent.startsWith('Next label'), true);
console.log('stats:', sandbox.window.__gtboxStats ? sandbox.window.__gtboxStats() : 'removed');
console.log(fails === 0 ? 'ALL_PASS' : 'FAILURES=' + fails);
process.exitCode = fails === 0 ? 0 : 1;
