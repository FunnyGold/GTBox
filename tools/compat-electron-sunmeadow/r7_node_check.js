// Round7 P1 regression: run the REAL generated RuntimeInjection script in a minimal fake DOM (Node vm).
// Covers review T1/T2/T3/T4, synchronous walk -> applyNode overwrite, simulated characterData observer, and toggle off/on restore.
const fs = require('fs'), vm = require('vm'), path = require('path');
const scriptPath = path.resolve(process.argv[2] || path.join(__dirname, 'r7_injection.js'));
let fails = 0;
function check(name, actual, expected) {
  const ok = actual === expected;
  if (!ok) fails++;
  console.log((ok ? 'PASS' : 'FAIL') + ' ' + name + ' => ' + JSON.stringify(actual) + (ok ? '' : ' (expected ' + JSON.stringify(expected) + ')'));
}
class TextNode { constructor(v) { this.nodeType = 3; this.nodeValue = v; this.parentElement = null; } get textContent() { return this.nodeValue; } }
class Element {
  constructor(tag, children = []) {
    this.nodeType = 1; this.tagName = tag.toUpperCase(); this.childNodes = []; this.parentElement = null; this.style = {}; this.isContentEditable = false; this.offsetParent = {}; this._attrs = {};
    for (const c of children) this.appendChild(c);
  }
  appendChild(c) { c.parentElement = this; this.childNodes.push(c); return c; }
  get children() { return this.childNodes.filter(n => n.nodeType === 1); }
  get childElementCount() { return this.children.length; }
  get firstElementChild() { return this.children[0] || null; }
  get textContent() { return this.childNodes.map(c => c.textContent).join(''); }
  set textContent(v) { for (const c of this.childNodes) c.parentElement = null; this.childNodes = []; if (v) this.appendChild(new TextNode(String(v))); }
  matches(sel) { return sel.split(',').some(s => { s = s.trim(); if (s === '*') return true; if (s.startsWith('[')) return false; return this.tagName === s.toUpperCase(); }); }
  closest(sel) { let e = this; const tags = sel.split(',').map(s => s.trim().toUpperCase()); while (e) { if (tags.includes(e.tagName)) return e; e = e.parentElement; } return null; }
  querySelectorAll(sel) { const out = []; const walk = (e) => { for (const c of e.children) { if (c.matches(sel)) out.push(c); walk(c); } }; walk(this); return out; }
  getAttribute() { return null; } setAttribute() {}
  getBoundingClientRect() { return { width: 100, height: 20, left: 0, top: 0, right: 100, bottom: 20 }; }
}
const body = new Element('body');
const host1 = new Element('div', [new TextNode('Play now '), new Element('b', [new TextNode('Patreon')])]);
const host2 = new Element('div', [new TextNode('Click '), new Element('b', [new TextNode('here')]), new TextNode(' to continue')]);
const lineNode = new TextNode('Line one.\nLine two.');
const lineHost = new Element('p', [lineNode]);
const trailNode = new TextNode('Continue\n');
const trailHost = new Element('p', [trailNode]);
for (const h of [host1, host2, lineHost, trailHost]) { h.parentElement = body; body.childNodes.push(h); }
const document = {
  body,
  querySelector() { return null; },
  createTreeWalker(root) { const list = []; const collect = (e) => { for (const c of e.childNodes) { if (c.nodeType === 3) list.push(c); else collect(c); } }; collect(root); let i = 0; return { nextNode() { return i < list.length ? list[i++] : null; } }; },
  querySelectorAll(sel) { if (sel === '*') { let n = 0; const cnt = (e) => { for (const c of e.children) { n++; cnt(c); } }; cnt(body); return new Array(n); } return []; },
  createElement(t) { return new Element(t); },
  addEventListener() {},
};
let observerCb = null;
class MutationObserver { constructor(cb) { observerCb = cb; } observe() {} disconnect() {} }
const sandbox = { document, MutationObserver, NodeFilter: { SHOW_TEXT: 4 }, getComputedStyle: () => ({ display: 'block', visibility: 'visible' }), setTimeout: () => 0, clearTimeout: () => {}, setInterval: () => 1, clearInterval: () => {}, console };
sandbox.window = sandbox;
vm.createContext(sandbox);
const script = fs.readFileSync(scriptPath, 'utf8');
const ret = vm.runInContext(script, sandbox);
const win = sandbox.window;
console.log('script returned:', ret, 'installed:', JSON.parse(win.__gtboxStats()).installed);
check('T1 inline whole overrides standalone prefix', host1.textContent, '现在开始支持 Patreon');
check('T2 inline anchor translated via own dict entry', host2.textContent, '点击这里继续');
check('T3 bySentences preserves newline', lineHost.textContent, '第一行。\n第二行。');
check('T4 trailing newline preserved', trailHost.textContent, '继续\n');
check('T1 inner bold node kept as <b>', host1.children[0].tagName, 'B');
check('T2 inner bold node kept as <b>', host2.children[0].tagName, 'B');
const allText = (el) => { const out = []; const w = document.createTreeWalker(el); let n; while ((n = w.nextNode())) out.push(n); return out; };
if (observerCb) {
  for (const n of [...allText(host1), ...allText(host2)]) { try { observerCb([{ type: 'characterData', target: n }]); } catch (e) { fails++; console.log('observer error', e); } }
}
check('T1 unchanged after characterData observer', host1.textContent, '现在开始支持 Patreon');
check('T2 unchanged after characterData observer', host2.textContent, '点击这里继续');
win.__gtboxSetEnabled(false);
check('T1 toggle off restores original fragments', host1.textContent, 'Play now Patreon');
check('T2 toggle off restores anchor+text originals', host2.textContent, 'Click here to continue');
check('T3 toggle off restores two-line original', lineHost.textContent, 'Line one.\nLine two.');
check('T4 toggle off restores trailing newline original', trailHost.textContent, 'Continue\n');
win.__gtboxSetEnabled(true);
check('T1 toggle on re-applies whole inline translation', host1.textContent, '现在开始支持 Patreon');
check('T2 toggle on re-applies anchor-translated inline', host2.textContent, '点击这里继续');
check('T3 toggle on re-translates', lineHost.textContent, '第一行。\n第二行。');
check('T4 toggle on keeps trailing newline', trailHost.textContent, '继续\n');
console.log('stats:', win.__gtboxStats());
console.log(fails === 0 ? 'ALL_PASS' : ('FAILURES=' + fails));
process.exitCode = fails === 0 ? 0 : 1;
