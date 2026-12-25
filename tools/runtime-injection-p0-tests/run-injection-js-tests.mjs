// P0-3：在 Node 的隔离 vm 中实际执行 RuntimeInjection.cs 里的注入脚本，
// 用 mock 的 Window_Base/Bitmap/Window_Message/DOM/Canvas2D 验证「关→开」恢复、重新注入与回滚。
// 说明：这是合成环境回归（不是 WebView2/真实 MV/MZ 画面验收）；脚本文本直接取自生产源码。
import fs from 'node:fs';
import path from 'node:path';
import vm from 'node:vm';
import assert from 'node:assert/strict';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const csPath = path.resolve(here, '..', '..', 'src', 'GTBox.Core', 'Runtime', 'RuntimeInjection.cs');
const cs = fs.readFileSync(csPath, 'utf8');
const marker = 'public static string BuildScript(string dictionaryJson, string rawJson = "{}", bool enginePatch = false, string templatesJson = "[]") => $$"""';
const at = cs.indexOf(marker);
if (at < 0) throw new Error('找不到 BuildScript 模板起点，源码结构可能已变化');
const bodyStart = cs.indexOf('\n', at) + 1;
const bodyEnd = cs.indexOf('\n""";', bodyStart);
if (bodyEnd < 0) throw new Error('找不到 BuildScript 模板终点');
const template = cs.slice(bodyStart, bodyEnd);

function buildScript(dict, raw, enginePatch, templates = []) {
  let s = template.replace('{{dictionaryJson}}', () => JSON.stringify(dict));
  s = s.replace('{{rawJson}}', () => JSON.stringify(raw));
  s = s.replace('{{(string.IsNullOrWhiteSpace(templatesJson) ? "[]" : templatesJson)}}', () => JSON.stringify(templates));
  s = s.replace('{{(enginePatch ? "true" : "false")}}', () => (enginePatch ? 'true' : 'false'));
  if (/\{\{/.test(s)) throw new Error('脚本模板还有未替换的插值：' + s.match(/\{\{[^}]*\}\}/)?.[0]);
  return s;
}

const DICT_A = {
  'Start Game': '开始游戏',
  'Hello there, traveler.': '你好，旅人。',
  'Options': '选项',
  'Chain A': 'Chain B',
  'Chain B': 'Chain C'
};
const DICT_B = {
  'Start Game': '开始游戏B',
  'Hello there, traveler.': '你好，旅人B。',
  'Options': '选项B'
};
const TEMPLATES_M1 = [
  { original: 'You need an axe to ⟦0⟧. Bram the blacksmith in Willowbrook forges one.', translated: '你需要一把斧头才能⟦0⟧。铁匠Bram在Willowbrook为你打造。' },
  { original: 'Feed ⟦0⟧ Bag ⟦1⟧/10⟦2⟧', translated: '饲料 ⟦0⟧ 背包 ⟦1⟧/10⟦2⟧' },
  { original: '⟦0⟧ is filthy from the coop. Time for a clean shirt.', translated: '⟦0⟧浑身脏兮兮的，是鸡舍弄的。该换件干净衬衫了。' }
];

function makeEngine() {
  class Window_Base {
    drawText(t) { return 'wb:' + t; }
    drawTextEx(t) { return 'wbex:' + t; }
  }
  class Bitmap {
    drawText(t) { return 'bm:' + t; }
  }
  class Window_Message {
    startMessage() {
      // 原版 startMessage 从 $gameMessage 取原文；这里用固定原文，包装层会从 vm 内的 $gameMessage 读整句。
      const raw = this._rawText != null ? this._rawText : 'Hello there, traveler.';
      this._textState = { text: raw };
      return raw;
    }
    convertEscapeCharacters(s) { return s; }
    newPage(state) { this.paged = state.text; }
    refresh() { this.refreshCount = (this.refreshCount || 0) + 1; }
    refreshContents() { this.refreshContentsCount = (this.refreshContentsCount || 0) + 1; }
  }
  return { Window_Base, Bitmap, Window_Message };
}

function makeEnv({ withEngine = true } = {}) {
  const intervals = new Map();
  const timeouts = new Map();
  let nextTimer = 1;
  const observers = [];
  const canvasLogs = [];
  const makeCanvasContext = (kind) => {
    class MockCanvasContext {
      constructor() {
        this.font = '16px sans-serif';
        this.fillStyle = '#000000';
        this.strokeStyle = '#000000';
        this.textAlign = 'start';
        this.textBaseline = 'alphabetic';
        this.shadowColor = 'transparent';
        this.shadowBlur = 0;
      }
      fillText(text, x, y, maxWidth) {
        const rec = { proto: kind, method: 'fillText', ctx: this, args: Array.prototype.slice.call(arguments), text: String(text) };
        rec.ret = { proto: kind, method: 'fillText', text: rec.text };
        canvasLogs.push(rec);
        return rec.ret;
      }
      strokeText(text, x, y, maxWidth) {
        const rec = { proto: kind, method: 'strokeText', ctx: this, args: Array.prototype.slice.call(arguments), text: String(text) };
        rec.ret = { proto: kind, method: 'strokeText', text: rec.text };
        canvasLogs.push(rec);
        return rec.ret;
      }
      measureText(text) {
        const rec = { proto: kind, method: 'measureText', ctx: this, args: [text], text: String(text) };
        rec.ret = { width: String(text).length * 10, actualBoundingBoxAscent: 10, text: String(text) };
        canvasLogs.push(rec);
        return rec.ret;
      }
    }
    Object.defineProperty(MockCanvasContext, 'name', { value: kind });
    return MockCanvasContext;
  };
  const textNode = { nodeType: 3, nodeValue: 'Start Game', parentElement: null };
  const body = {
    nodeType: 1,
    getBoundingClientRect: () => ({ width: 800, height: 600 }),
    querySelectorAll: () => []
  };
  textNode.parentElement = body;
  const context = {
    console,
    __intervals: intervals,
    __timeouts: timeouts,
    __observers: observers,
    __textNode: textNode,
    document: {
      body,
      createTreeWalker: () => {
        let done = false;
        return { nextNode: () => { if (done) return null; done = true; return textNode; } };
      },
      querySelectorAll: () => [{}, {}, {}]
    },
    NodeFilter: { SHOW_TEXT: 4 },
    getComputedStyle: () => ({ display: 'block', visibility: 'visible' }),
    MutationObserver: class {
      constructor(cb) { this.cb = cb; this.disconnected = false; this.observed = false; observers.push(this); }
      observe() { this.observed = true; }
      disconnect() { this.disconnected = true; }
    },
    setInterval: (fn, ms) => { const id = nextTimer++; intervals.set(id, { fn, ms }); return id; },
    clearInterval: (id) => { intervals.delete(id); },
    setTimeout: (fn, ms) => { const id = nextTimer++; timeouts.set(id, { fn, ms }); return id; },
    clearTimeout: (id) => { timeouts.delete(id); },
    CanvasRenderingContext2D: makeCanvasContext('CanvasRenderingContext2D'),
    OffscreenCanvasRenderingContext2D: makeCanvasContext('OffscreenCanvasRenderingContext2D'),
    __canvasLogs: canvasLogs,
    $gameMessage: { allText: () => 'Hello there, traveler.' }
  };
  context.window = context;
  context.globalThis = context;
  if (withEngine) {
    const e = makeEngine();
    context.Window_Base = e.Window_Base;
    context.Bitmap = e.Bitmap;
    context.Window_Message = e.Window_Message;
  }
  vm.createContext(context);

  const messageWindow = withEngine ? new context.Window_Message() : null;
  const commandWindow = withEngine ? { refresh() { this.refreshCount = (this.refreshCount || 0) + 1; } } : null;
  context.SceneManager = { _scene: { _messageWindow: messageWindow, _commandWindow: commandWindow } };
  return context;
}

function run(env, dict, enginePatch, raw = dict, templates = []) {
  return vm.runInContext(buildScript(dict, raw, enginePatch, templates), env, { filename: 'RuntimeInjection.generated.js' });
}

function stats(env) {
  return JSON.parse(vm.runInContext('window.__gtboxStats()', env));
}

function flushTimeouts(env) {
  for (const [id, t] of [...env.__timeouts]) { env.__timeouts.delete(id); t.fn(); }
}

function setEngine(env) {
  const e = makeEngine();
  env.Window_Base = e.Window_Base;
  env.Bitmap = e.Bitmap;
  env.Window_Message = e.Window_Message;
  return e;
}

const results = [];
function test(name, fn) {
  try { fn(); results.push({ name, ok: true }); console.log('PASS ' + name); }
  catch (e) { results.push({ name, ok: false, error: String(e && e.stack || e) }); console.log('FAIL ' + name + '\n  ' + String(e && e.stack || e).split('\n').join('\n  ')); }
}

test('安装：enginePatch=true 时挂上 Window_Base/Bitmap/Window_Message 且回执 installed=true', () => {
  const env = makeEnv();
  assert.equal(run(env, DICT_A, true), 'ok');
  const st = stats(env);
  assert.equal(st.installed, true);
  assert.equal(st.enabled, true);
  assert.equal(st.enginePatched, true);
  assert.equal(st.windowBasePatched, true);
  assert.equal(st.bitmapPatched, true);
  assert.equal(st.messageWrapped, true);
  assert.equal(st.enginePatchRequested, true);
  assert.equal(st.scriptVersion, 'p0-3');
  assert.equal(new env.Window_Base().drawText('Start Game'), 'wb:开始游戏');
  assert.equal(new env.Bitmap().drawText('Start Game'), 'bm:开始游戏');
  const wm = new env.Window_Message();
  wm.startMessage();
  assert.equal(wm._textState.text, '你好，旅人。');
  flushTimeouts(env);
  const sc = env.SceneManager._scene;
  assert.ok(sc._messageWindow.refreshCount >= 1, '挂补丁后应刷新消息窗');
});

test('审计 High：关闭→开启后 canvas（Window_Base/Bitmap/Window_Message）重新挂载并恢复译文', () => {
  const env = makeEnv();
  assert.equal(run(env, DICT_A, true), 'ok');
  flushTimeouts(env);

  // 关闭：原型恢复、回执为未挂载、绘制回到原文、当前窗口重绘
  const beforeRefresh = env.SceneManager._scene._messageWindow.refreshCount;
  assert.equal(env.__gtboxSetEnabled(false), false);
  let st = stats(env);
  assert.equal(st.enabled, false);
  assert.equal(st.enginePatched, false);
  assert.equal(st.windowBasePatched, false);
  assert.equal(st.bitmapPatched, false);
  assert.equal(st.messageWrapped, false);
  assert.equal(new env.Window_Base().drawText('Start Game'), 'wb:Start Game');
  assert.equal(new env.Bitmap().drawText('Start Game'), 'bm:Start Game');
  let wm = new env.Window_Message(); wm.startMessage();
  assert.equal(wm._textState.text, 'Hello there, traveler.');
  flushTimeouts(env);
  assert.ok(env.SceneManager._scene._messageWindow.refreshCount > beforeRefresh, '关闭后应立刻重绘当前窗口以恢复原文');

  // 开启：必须重新 patchEngine，而不是只在 enginePatched==true 时才补
  assert.equal(env.__gtboxSetEnabled(true), true);
  st = stats(env);
  assert.equal(st.enabled, true);
  assert.equal(st.enginePatched, true);
  assert.equal(st.windowBasePatched, true);
  assert.equal(st.bitmapPatched, true);
  assert.equal(st.messageWrapped, true);
  assert.equal(new env.Window_Base().drawText('Start Game'), 'wb:开始游戏');
  assert.equal(new env.Window_Base().drawTextEx('Options'), 'wbex:选项');
  assert.equal(new env.Bitmap().drawText('Start Game'), 'bm:开始游戏');
  wm = new env.Window_Message(); wm.startMessage();
  assert.equal(wm._textState.text, '你好，旅人。');
  assert.equal(env.__textNode.nodeValue, '开始游戏');
});

test('连续 3 轮关→开不叠加包装（链式词典只翻译一层，命中数每次 +1）', () => {
  const env = makeEnv();
  assert.equal(run(env, DICT_A, true), 'ok');
  const bm = new env.Bitmap();
  for (let i = 0; i < 3; i++) {
    assert.equal(env.__gtboxSetEnabled(false), false);
    assert.equal(new env.Bitmap().drawText('Chain A'), 'bm:Chain A');
    assert.equal(env.__gtboxSetEnabled(true), true);
    const hitsBefore = stats(env).engineHits;
    assert.equal(new env.Bitmap().drawText('Chain A'), 'bm:Chain B', '只应翻译一层，叠加包装会变成 Chain C');
    assert.equal(stats(env).engineHits - hitsBefore, 1, '一次绘制只应命中一次');
  }
  assert.equal(env.__textNode.nodeValue, '开始游戏');
  flushTimeouts(env);
});

test('关闭后 DOM 文本恢复原文；重新开启恢复翻译', () => {
  const env = makeEnv();
  assert.equal(run(env, DICT_A, true), 'ok');
  assert.equal(env.__textNode.nodeValue, '开始游戏');
  env.__gtboxSetEnabled(false);
  assert.equal(env.__textNode.nodeValue, 'Start Game');
  env.__gtboxSetEnabled(true);
  assert.equal(env.__textNode.nodeValue, '开始游戏');
});

test('R107 动态文本节点复用：游戏写入新原文/未知英文时不能覆盖回旧译文', () => {
  const env = makeEnv();
  assert.equal(run(env, DICT_A, false), 'ok');
  const node = env.__textNode;
  const observer = env.__observers[0];
  assert.equal(node.nodeValue, '开始游戏');
  // 游戏复用同一文本节点写入另一条已知文案：应翻译成新译文，而不是被旧缓存写回“开始游戏”。
  node.nodeValue = 'Options';
  observer.cb([{ type: 'characterData', target: node }]);
  assert.equal(node.nodeValue, '选项');
  // 游戏写入词典没有的新英文：应保留新原文，绝不能被旧译文覆盖。
  node.nodeValue = 'Unlisted new line';
  observer.cb([{ type: 'characterData', target: node }]);
  assert.equal(node.nodeValue, 'Unlisted new line');
  // 再写回已知文案也应按最新原文翻译。
  node.nodeValue = 'Hello there, traveler.';
  observer.cb([{ type: 'characterData', target: node }]);
  assert.equal(node.nodeValue, '你好，旅人。');
  // 关闭仍恢复当前原文，重新开启恢复当前译文（不是最初节点值）。
  env.__gtboxSetEnabled(false);
  assert.equal(node.nodeValue, 'Hello there, traveler.');
  env.__gtboxSetEnabled(true);
  assert.equal(node.nodeValue, '你好，旅人。');
});

test('R107 动态属性复用：title 更新为新文案后按新值翻译，不被旧原文缓存写回旧译文', () => {
  const env = makeEnv();
  const attrs = { title: 'Options' };
  env.document.body.offsetParent = {};
  env.document.body.getAttribute = (name) => (name in attrs ? attrs[name] : null);
  env.document.body.setAttribute = (name, value) => { attrs[name] = String(value); };
  assert.equal(run(env, DICT_A, false), 'ok');
  assert.equal(attrs.title, '选项');
  const observer = env.__observers[0];
  // 走与生产 MutationObserver 相同的 attributes 回调，而不是依赖 12s 后停止的兜底定时器。
  attrs.title = 'Start Game';
  observer.cb([{ type: 'attributes', target: env.document.body }]);
  assert.equal(attrs.title, '开始游戏');
  // 首次未收录英文→改成可译新值：不能被旧的未命中 map 卡死。
  attrs.title = 'Unlisted attr';
  observer.cb([{ type: 'attributes', target: env.document.body }]);
  assert.equal(attrs.title, 'Unlisted attr');
  attrs.title = 'Options';
  observer.cb([{ type: 'attributes', target: env.document.body }]);
  assert.equal(attrs.title, '选项');
  env.__gtboxSetEnabled(false);
  assert.equal(attrs.title, 'Options');
  env.__gtboxSetEnabled(true);
  assert.equal(attrs.title, '选项');
});

function translateDomText(env, text) {
  const node = env.__textNode;
  const observer = env.__observers[0];
  node.nodeValue = text;
  observer.cb([{ type: 'characterData', target: node }]);
  return node.nodeValue;
}

test('R110 前导装饰：▶ 目标整句剥离后按同一词典翻译并保留符号', () => {
  const env = makeEnv();
  const dict = { 'Go inside the house and meet Claire.': '进屋去见克莱尔。' };
  assert.equal(run(env, dict, false), 'ok');
  assert.equal(translateDomText(env, '▶ Go inside the house and meet Claire.'),
    '▶ 进屋去见克莱尔。');
  assert.equal(translateDomText(env, '  ▶ Go inside the house and meet Claire.  '),
    '  ▶ 进屋去见克莱尔。  ');
});

test('R110 HUD 组合片段兜底：星期/季节、饲料/背包、水量/快捷键标签、Unlisted 拒译不乱译', () => {
  const env = makeEnv();
  const dict = {
    'Water': '水域', 'Bag': '包', 'Go inside the house and meet Claire.': '进屋去见克莱尔。'
  };
  assert.equal(run(env, dict, false), 'ok');
  assert.equal(translateDomText(env, 'Mon · Spring 1'), '周一 · 春季 1');
  assert.equal(translateDomText(env, 'Feed 6/0   Bag 0/10'), '饲料 6/0   背包 0/10');
  // HUD 语境覆盖通用词典里 Water=水域/Bag=包；单字母键名保留，冒号转全角。
  assert.equal(translateDomText(env, 'Water 0/12   I: bag · B: journal'),
    '水量 0/12   I：背包 · B：日志');
  assert.equal(translateDomText(env, 'I: bag · B: journal'), 'I：背包 · B：日志');
  // 非结构普通长句命中率不足：绝不能按词面拼成乱译。
  assert.equal(translateDomText(env, 'The farm looks just like I remember.'),
    'The farm looks just like I remember.');
  assert.equal(translateDomText(env, 'Pick 2/3'), '镐 2/3');
  assert.equal(translateDomText(env, 'Stash 0/10'), '储藏 0/10');
});

test('R113/M1 动态模板：axe整句捕获、Feed三占位含空捕获、捕获值Ethan查词一次', () => {
  const env = makeEnv();
  const dict = { 'Ethan': '伊森' };
  assert.equal(run(env, dict, false, dict, TEMPLATES_M1), 'ok');
  const axe = translateDomText(env, 'You need an axe to chop down the old oak. Bram the blacksmith in Willowbrook forges one.');
  assert.ok(axe.startsWith('你需要一把斧头才能'), axe);
  assert.ok(axe.includes('chop down the old oak'), axe);
  assert.ok(axe.includes('Bram'), axe);
  assert.ok(!/[⟦⟧]/.test(axe), '回填后不应残留占位符：' + axe);
  const feed = translateDomText(env, 'Feed 6 Bag 3/10');
  assert.equal(feed, '饲料 6 背包 3/10');
  const ethan = translateDomText(env, 'Ethan is filthy from the coop. Time for a clean shirt.');
  assert.ok(ethan.startsWith('伊森'), '捕获值 Ethan 应经一次普通查词回填伊森，不递归：' + ethan);
  assert.ok(!/[⟦⟧]/.test(ethan), ethan);
  assert.ok(stats(env).templateHits >= 3, JSON.stringify(stats(env)));
});

test('R113/M1 模板：▶前导装饰保留、旧整句优先、未知长句/缺少后半句不匹配', () => {
  const env = makeEnv();
  const dict = { 'You have 5 apples.': '旧整句优先', 'Ethan': '伊森' };
  const templates = TEMPLATES_M1.concat([
    { original: 'You have ⟦0⟧ apples.', translated: '模板 ⟦0⟧ 苹果' }
  ]);
  assert.equal(run(env, dict, false, dict, templates), 'ok');
  const decorated = translateDomText(env, '▶ You need an axe to chop down the old oak. Bram the blacksmith in Willowbrook forges one.');
  assert.equal(decorated, '▶ 你需要一把斧头才能chop down the old oak。铁匠Bram在Willowbrook为你打造。');
  assert.equal(translateDomText(env, 'You have 5 apples.'), '旧整句优先');
  const beforeHits = stats(env).templateHits;
  translateDomText(env, 'You have 5 apples.');
  assert.equal(stats(env).templateHits, beforeHits, '旧整句命中时不应尝试/命中模板');
  assert.equal(translateDomText(env, 'The farm looks just like I remember.'), 'The farm looks just like I remember.');
  assert.equal(translateDomText(env, 'You need an axe to chop down the old oak.'), 'You need an axe to chop down the old oak.');
});

test('R113/M1 模板译文非法（缺失/重复占位）被拒绝；模板不参与片段兜底', () => {
  const env = makeEnv();
  const templates = [
    { original: 'Bad ⟦0⟧ ⟦1⟧ here.', translated: '坏 ⟦0⟧ ⟦0⟧ 这里' },
    { original: 'Missing ⟦0⟧ ⟦1⟧ here.', translated: '缺 ⟦0⟧ 这里' },
    { original: 'Extra ⟦0⟧ here.', translated: '多 ⟦0⟧ ⟦1⟧ 这里' },
    { original: 'Broken ⟦0⟧ here.', translated: '断 ⟦0⟧ ⟦ 这里' }
  ];
  assert.equal(run(env, {}, false, {}, templates), 'ok');
  assert.equal(translateDomText(env, 'Bad one two here.'), 'Bad one two here.');
  assert.equal(translateDomText(env, 'Missing one two here.'), 'Missing one two here.');
  assert.equal(translateDomText(env, 'Extra one here.'), 'Extra one here.');
  assert.equal(translateDomText(env, 'Broken one here.'), 'Broken one here.');
});

test('R113/M1 模板禁用恢复/重开/重注入移除模板：R107 ownership 保持', () => {
  const env = makeEnv();
  const dict = { 'Start Game': '开始游戏', 'Ethan': '伊森' };
  assert.equal(run(env, dict, false, dict, TEMPLATES_M1), 'ok');
  const input = 'You need an axe to chop down the old oak. Bram the blacksmith in Willowbrook forges one.';
  const zh = translateDomText(env, input);
  assert.ok(zh.startsWith('你需要一把斧头才能'), zh);
  env.__gtboxSetEnabled(false);
  assert.equal(env.__textNode.nodeValue, input, '禁用应恢复本轮原文');
  env.__gtboxSetEnabled(true);
  assert.equal(env.__textNode.nodeValue, zh, '重开应恢复模板译文');
  // 重新注入空模板：旧模板译文先还原成原文，新脚本不再应用模板。
  const reply = run(env, dict, false, dict, []);
  assert.equal(reply, 'ok');
  assert.equal(env.__textNode.nodeValue, input, '重注入无模板应还原原文且不残留模板译文');
  const s = stats(env);
  assert.equal(s.templateHits, 0);
});

test('重新注入：拆除旧观察器/定时器与引擎补丁，改用新词典（不是 already no-op）', () => {
  const env = makeEnv();
  assert.equal(run(env, DICT_A, true), 'ok');
  assert.equal(new env.Bitmap().drawText('Start Game'), 'bm:开始游戏');
  const firstObserver = env.__observers[0];
  const intervalCountAfterFirst = env.__intervals.size;

  const reply = run(env, DICT_B, true);
  assert.equal(reply, 'ok');
  assert.equal(firstObserver.disconnected, true, '旧 MutationObserver 必须 disconnect');
  assert.equal(env.__observers.length, 2, '应创建且只创建一个新的观察器');
  assert.equal(env.__intervals.size, intervalCountAfterFirst, '旧 catchTimer/重试定时器被清掉，不随重新注入累积');
  const st = stats(env);
  assert.equal(st.installed, true);
  assert.equal(st.enginePatched, true);
  assert.equal(new env.Bitmap().drawText('Start Game'), 'bm:开始游戏B');
  assert.equal(new env.Window_Base().drawText('Start Game'), 'wb:开始游戏B');
  assert.equal(env.__textNode.nodeValue, '开始游戏B', 'DOM 文本也要用新词典重新翻译（旧注入先还原原文）');
  const wm = new env.Window_Message(); wm.startMessage();
  assert.equal(wm._textState.text, '你好，旅人B。');
  // 重新注入后的新安装仍可正常关→开
  assert.equal(env.__gtboxSetEnabled(false), false);
  assert.equal(new env.Bitmap().drawText('Start Game'), 'bm:Start Game');
  assert.equal(env.__gtboxSetEnabled(true), true);
  assert.equal(new env.Bitmap().drawText('Start Game'), 'bm:开始游戏B');
});

test('旧版半状态（只有 window.__gtbox 与原型补丁标记、无 dispose）可被新脚本清理并重装', () => {
  const env = makeEnv();
  const orig = env.Bitmap.prototype.drawText;
  env.Bitmap.prototype.__gtboxOrigDraw = orig;
  env.Bitmap.prototype.drawText = function (t) { return 'legacy:' + orig.call(this, t); };
  env.Bitmap.__gtboxPatched = true;
  env.__gtbox = { installed: false, enabled: true };
  const reply = run(env, DICT_A, true);
  assert.equal(reply, 'ok');
  const st = stats(env);
  assert.equal(st.installed, true);
  assert.equal(st.bitmapPatched, true);
  assert.equal(new env.Bitmap().drawText('Start Game'), 'bm:开始游戏');
});

test('enginePatch=false（Twine/Electron 等）：不挂 MV/MZ 引擎补丁，只翻译 DOM', () => {
  const env = makeEnv();
  assert.equal(run(env, DICT_A, false), 'ok');
  let st = stats(env);
  assert.equal(st.enginePatchRequested, false);
  assert.equal(st.enginePatched, false);
  assert.equal(new env.Window_Base().drawText('Start Game'), 'wb:Start Game');
  assert.equal(env.__textNode.nodeValue, '开始游戏');
  env.__gtboxSetEnabled(false);
  assert.equal(env.__textNode.nodeValue, 'Start Game');
  env.__gtboxSetEnabled(true);
  assert.equal(env.__textNode.nodeValue, '开始游戏');
  assert.equal(new env.Window_Base().drawText('Start Game'), 'wb:Start Game');
  assert.equal(stats(env).enginePatched, false);
});

test('引擎晚于脚本加载：重试定时器在加载完成后自动挂上补丁', () => {
  const env = makeEnv({ withEngine: false });
  assert.equal(run(env, DICT_A, true), 'ok');
  assert.equal(stats(env).enginePatched, false);
  setEngine(env);
  const retry = [...env.__intervals.values()].find((t) => t.ms === 250);
  assert.ok(retry, '应存在 250ms 引擎重试定时器');
  retry.fn();
  const st = stats(env);
  assert.equal(st.enginePatched, true);
  assert.equal(new env.Bitmap().drawText('Start Game'), 'bm:开始游戏');
});

test('未加载引擎时关闭→开启不会抛错，稍后加载可立即补挂', () => {
  const env = makeEnv({ withEngine: false });
  assert.equal(run(env, DICT_A, true), 'ok');
  assert.equal(env.__gtboxSetEnabled(false), false);
  setEngine(env);
  assert.equal(env.__gtboxSetEnabled(true), true);
  assert.equal(stats(env).enginePatched, true);
  assert.equal(new env.Window_Base().drawText('Start Game'), 'wb:开始游戏');
});

function lastCanvasCall(env) {
  const logs = env.__canvasLogs;
  return logs[logs.length - 1];
}

test('M2 Canvas2D：enginePatch=false 安装 fillText/strokeText/measureText（主+Offscreen）；enginePatch=true 不安装', () => {
  const env = makeEnv();
  const P = env.CanvasRenderingContext2D.prototype;
  const OP = env.OffscreenCanvasRenderingContext2D.prototype;
  const orig = { fill: P.fillText, stroke: P.strokeText, measure: P.measureText, offFill: OP.fillText, offStroke: OP.strokeText, offMeasure: OP.measureText };
  assert.equal(run(env, DICT_A, false), 'ok');
  let st = stats(env);
  assert.equal(st.installed, true);
  assert.equal(st.enabled, true);
  assert.equal(st.enginePatchRequested, false);
  assert.equal(st.enginePatched, false);
  assert.equal(st.canvasHookInstalled, true);
  assert.equal(st.canvasHits, 0);
  assert.equal(st.canvasMisses, 0);
  assert.equal(st.canvasCalls, 0);
  assert.notEqual(P.fillText, orig.fill);
  assert.notEqual(P.strokeText, orig.stroke);
  assert.notEqual(P.measureText, orig.measure);
  assert.notEqual(OP.fillText, orig.offFill);
  assert.notEqual(OP.strokeText, orig.offStroke);
  assert.notEqual(OP.measureText, orig.offMeasure);
  // ownership 标记不污染 for...in / Object.keys
  assert.equal(Object.keys(P).includes('__gtboxCanvasPatched'), false);
  assert.equal(Object.keys(P).includes('__gtboxCanvasState'), false);

  const envOn = makeEnv();
  const POn = envOn.CanvasRenderingContext2D.prototype;
  const OPOn = envOn.OffscreenCanvasRenderingContext2D.prototype;
  const origOn = { fill: POn.fillText, stroke: POn.strokeText, measure: POn.measureText, offFill: OPOn.fillText, offStroke: OPOn.strokeText, offMeasure: OPOn.measureText };
  assert.equal(run(envOn, DICT_A, true), 'ok');
  st = stats(envOn);
  assert.equal(st.enginePatchRequested, true);
  assert.equal(st.enginePatched, true);
  assert.equal(st.canvasHookInstalled, false);
  assert.equal(POn.fillText, origOn.fill);
  assert.equal(POn.strokeText, origOn.stroke);
  assert.equal(POn.measureText, origOn.measure);
  assert.equal(OPOn.fillText, origOn.offFill);
  assert.equal(OPOn.strokeText, origOn.offStroke);
  assert.equal(OPOn.measureText, origOn.offMeasure);
  const ctxOn = new envOn.CanvasRenderingContext2D();
  ctxOn.fillText('Options', 10, 20);
  assert.equal(lastCanvasCall(envOn).text, 'Options', 'enginePatch=true 时 Canvas2D 不应被翻译');
  assert.equal(stats(envOn).canvasHits, 0);
  assert.equal(stats(envOn).canvasCalls, 0);
});

test('M2 Canvas2D：fillText/strokeText/measureText 词典整句翻译并保留 this/参数/返回值/上下文状态', () => {
  const env = makeEnv();
  const P = env.CanvasRenderingContext2D.prototype;
  assert.equal(run(env, DICT_A, false), 'ok');
  const ctx = new env.CanvasRenderingContext2D();
  ctx.font = 'bold 20px TestFont';
  ctx.fillStyle = '#123456';
  ctx.strokeStyle = '#abcdef';
  ctx.textAlign = 'center';
  ctx.shadowColor = '#ff00ff';
  ctx.shadowBlur = 4;
  const stateBefore = { font: ctx.font, fillStyle: ctx.fillStyle, strokeStyle: ctx.strokeStyle, textAlign: ctx.textAlign, shadowColor: ctx.shadowColor, shadowBlur: ctx.shadowBlur };

  let logsBefore = env.__canvasLogs.length;
  const rFill = ctx.fillText('Options', 100, 50);
  assert.equal(env.__canvasLogs.length, logsBefore + 1, '原 fillText 只应被调用一次');
  let rec = lastCanvasCall(env);
  assert.equal(rec.method, 'fillText');
  assert.deepEqual(rec.args, ['选项', 100, 50]);
  assert.equal(rec.ctx, ctx, 'this 必须是调用方 context');
  assert.equal(rFill, rec.ret, '返回值应原样返回');

  logsBefore = env.__canvasLogs.length;
  const rFillMax = ctx.fillText('Options', 100, 50, 240, 'extra-arg');
  assert.equal(env.__canvasLogs.length, logsBefore + 1);
  rec = lastCanvasCall(env);
  assert.deepEqual(rec.args, ['选项', 100, 50, 240, 'extra-arg'], 'maxWidth 及其余参数原样保留');
  assert.equal(rec.ctx, ctx);
  assert.equal(rFillMax, rec.ret);

  logsBefore = env.__canvasLogs.length;
  const rStroke = ctx.strokeText('Options', 11, 22, 300);
  assert.equal(env.__canvasLogs.length, logsBefore + 1);
  rec = lastCanvasCall(env);
  assert.equal(rec.method, 'strokeText');
  assert.deepEqual(rec.args, ['选项', 11, 22, 300]);
  assert.equal(rec.ctx, ctx);
  assert.equal(rStroke, rec.ret);

  logsBefore = env.__canvasLogs.length;
  const mt = ctx.measureText('Options');
  assert.equal(env.__canvasLogs.length, logsBefore + 1);
  rec = lastCanvasCall(env);
  assert.equal(rec.method, 'measureText');
  assert.deepEqual(rec.args, ['选项'], 'measureText 应对译文测量');
  assert.equal(rec.ctx, ctx);
  assert.equal(mt, rec.ret, 'measureText 返回原函数对译文的测量结果');
  assert.equal(mt.width, '选项'.length * 10);

  assert.deepEqual({ font: ctx.font, fillStyle: ctx.fillStyle, strokeStyle: ctx.strokeStyle, textAlign: ctx.textAlign, shadowColor: ctx.shadowColor, shadowBlur: ctx.shadowBlur }, stateBefore, 'hook 不得改动任何 context 状态');

  let st = stats(env);
  assert.equal(st.canvasHits, 3, 'canvasHits 只计实际绘制替换（fill/stroke），不含 measureText');
  assert.equal(st.canvasFillHits, 2);
  assert.equal(st.canvasStrokeHits, 1);
  assert.equal(st.canvasMeasureHits, 1);
  assert.equal(st.canvasHits, st.canvasFillHits + st.canvasStrokeHits);
  assert.equal(st.canvasMisses, 0);
  const hitsBeforeMiss = st.canvasHits;
  const callsBeforeMiss = st.canvasCalls;

  // 未收录英文：直通并计 canvasMisses；空串/纯数字/纯标点不调用 translateText 也不计 miss
  const rUnknown = ctx.fillText('Unlisted phrase', 1, 2);
  rec = lastCanvasCall(env); assert.deepEqual(rec.args, ['Unlisted phrase', 1, 2]); assert.equal(rUnknown, rec.ret);
  const rEmpty = ctx.fillText('', 3, 4);
  rec = lastCanvasCall(env); assert.deepEqual(rec.args, ['', 3, 4]); assert.equal(rEmpty, rec.ret);
  const rNum = ctx.fillText('12345', 5, 6);
  rec = lastCanvasCall(env); assert.deepEqual(rec.args, ['12345', 5, 6]); assert.equal(rNum, rec.ret);
  const mPct = ctx.measureText('100%');
  rec = lastCanvasCall(env); assert.deepEqual(rec.args, ['100%']); assert.equal(mPct, rec.ret);
  const rSpace = ctx.strokeText('   ', 7, 8);
  rec = lastCanvasCall(env); assert.deepEqual(rec.args, ['   ', 7, 8]); assert.equal(rSpace, rec.ret);
  const rNonString = ctx.fillText(12345, 9, 10);
  rec = lastCanvasCall(env); assert.deepEqual(rec.args, [12345, 9, 10]); assert.equal(rNonString, rec.ret);

  st = stats(env);
  assert.equal(st.canvasHits, hitsBeforeMiss, '直通调用不得增加命中数');
  assert.equal(st.canvasMisses, 1, '只有含拉丁字母且未命中的文本计 miss');
  assert.equal(st.canvasCalls, callsBeforeMiss + 6, 'canvasCalls 计所有包装函数调用（含直通/禁用）');
});

test('M2 Canvas2D：模板规则/前导装饰/捕获回填复用 translateText；同译文不重复计命中', () => {
  const env = makeEnv();
  const dict = { 'Ethan': '伊森', 'Options': '选项', 'Same Text': 'Same Text' };
  assert.equal(run(env, dict, false, dict, TEMPLATES_M1), 'ok');
  const ctx = new env.CanvasRenderingContext2D();
  ctx.fillText('Feed 6 Bag 3/10', 10, 20);
  let rec = lastCanvasCall(env);
  assert.equal(rec.args[0], '饲料 6 背包 3/10');
  assert.deepEqual(rec.args.slice(1), [10, 20]);
  const mt = ctx.measureText('Feed 6 Bag 3/10');
  rec = lastCanvasCall(env);
  assert.equal(rec.args[0], '饲料 6 背包 3/10');
  assert.equal(mt.width, '饲料 6 背包 3/10'.length * 10);
  ctx.strokeText('▶ Feed 6 Bag 3/10', 5, 6);
  rec = lastCanvasCall(env);
  assert.equal(rec.args[0], '▶ 饲料 6 背包 3/10', '前导装饰保留后复用同一 translateText 链');
  ctx.fillText('Ethan is filthy from the coop. Time for a clean shirt.', 0, 0);
  rec = lastCanvasCall(env);
  assert.equal(rec.args[0], '伊森浑身脏兮兮的，是鸡舍弄的。该换件干净衬衫了。', '模板捕获值 Ethan 应查词回填一次');
  ctx.fillText('Options', 0, 0);
  rec = lastCanvasCall(env); assert.equal(rec.args[0], '选项');
  ctx.strokeText('▶ Options', 0, 0);
  rec = lastCanvasCall(env); assert.equal(rec.args[0], '▶ 选项');
  let st = stats(env);
  assert.equal(st.templateHits, 4, 'Feed fill + Feed measure + ▶Feed stroke + Ethan 模板均走现有模板缓存');
  assert.equal(st.decoratedHits, 2);
  assert.equal(st.canvasHits, 5, '6 次译文命中中 measureText 只计 canvasMeasureHits');
  assert.equal(st.canvasMeasureHits, 1);
  assert.equal(st.canvasMisses, 0);

  const hitsBefore = st.canvasHits;
  const missesBefore = st.canvasMisses;
  ctx.fillText('Same Text', 1, 2);
  rec = lastCanvasCall(env);
  assert.equal(rec.args[0], 'Same Text', '译文与原文相同则原样调用，不赋值变化');
  st = stats(env);
  assert.equal(st.canvasHits, hitsBefore, '输出与原文相同不算实际替换成功');
  assert.equal(st.canvasMisses, missesBefore + 1);
});

test('M2 Canvas2D：__gtboxSetEnabled(false) 后 fillText/strokeText/measureText 直通，重新 enable 恢复；不叠包装', () => {
  const env = makeEnv();
  const P = env.CanvasRenderingContext2D.prototype;
  assert.equal(run(env, DICT_A, false), 'ok');
  const ctx = new env.CanvasRenderingContext2D();
  const r1 = ctx.fillText('Options', 100, 50, 200);
  let rec = lastCanvasCall(env);
  assert.deepEqual(rec.args, ['选项', 100, 50, 200]);
  assert.equal(rec.ctx, ctx);
  assert.equal(r1, rec.ret);

  assert.equal(env.__gtboxSetEnabled(false), false);
  let st = stats(env);
  assert.equal(st.enabled, false);
  assert.equal(st.canvasHookInstalled, true, '禁用时 wrapper 保留但直通，不卸载原型');
  const callsBefore = st.canvasCalls;
  const hitsBefore = st.canvasHits;
  const r2 = ctx.fillText('Options', 100, 50, 200);
  rec = lastCanvasCall(env);
  assert.deepEqual(rec.args, ['Options', 100, 50, 200], '禁用后 fillText 必须直通原文');
  assert.equal(rec.ctx, ctx);
  assert.equal(r2, rec.ret);
  const r3 = ctx.strokeText('Start Game', 7, 8, 99);
  rec = lastCanvasCall(env);
  assert.deepEqual(rec.args, ['Start Game', 7, 8, 99]);
  assert.equal(rec.ctx, ctx);
  assert.equal(r3, rec.ret);
  const m2 = ctx.measureText('Options');
  rec = lastCanvasCall(env);
  assert.deepEqual(rec.args, ['Options']);
  assert.equal(rec.ctx, ctx);
  assert.equal(m2, rec.ret);
  st = stats(env);
  assert.equal(st.canvasHits, hitsBefore, '禁用期间不得增加命中数');
  assert.equal(st.canvasCalls, callsBefore + 3);

  assert.equal(env.__gtboxSetEnabled(true), true);
  const wrappedFill = P.fillText;
  const r4 = ctx.fillText('Options', 100, 50, 200);
  rec = lastCanvasCall(env);
  assert.deepEqual(rec.args, ['选项', 100, 50, 200], '重新 enable 后新调用恢复翻译');
  assert.equal(rec.ctx, ctx);
  assert.equal(r4, rec.ret);
  assert.equal(stats(env).canvasHits, hitsBefore + 1);
  const m3 = ctx.measureText('Options');
  rec = lastCanvasCall(env);
  assert.deepEqual(rec.args, ['选项']);
  assert.equal(m3, rec.ret);
  assert.equal(stats(env).canvasHits, hitsBefore + 1, 'measureText 的译文测量不应计入绘制命中 canvasHits');
  assert.equal(stats(env).canvasMeasureHits, 1);
  assert.equal(ctx.fillText('Start Game', 1, 2) === env.__canvasLogs.at(-1).ret, true);
  assert.equal(env.__canvasLogs.at(-1).text, '开始游戏');

  for (let i = 0; i < 3; i++) {
    assert.equal(env.__gtboxSetEnabled(false), false);
    assert.equal(env.__gtboxSetEnabled(true), true);
  }
  assert.equal(P.fillText, wrappedFill, '多轮关→开不应重新叠包装');
  const chainHitsBefore = stats(env).canvasHits;
  ctx.fillText('Chain A', 0, 0);
  rec = lastCanvasCall(env);
  assert.equal(rec.text, 'Chain B', '链式词典只应翻译一层');
  assert.equal(stats(env).canvasHits, chainHitsBefore + 1, '一次绘制只计一次命中');
});

test('M2 Canvas2D：dispose 恢复原型原始函数；旧 wrapper 引用直通；重注入换新词典且只叠一层；半状态可清', () => {
  const env = makeEnv();
  const P = env.CanvasRenderingContext2D.prototype;
  const OP = env.OffscreenCanvasRenderingContext2D.prototype;
  const origFill = P.fillText, origStroke = P.strokeText, origMeasure = P.measureText;
  const origOffFill = OP.fillText, origOffStroke = OP.strokeText, origOffMeasure = OP.measureText;
  assert.equal(run(env, DICT_A, false), 'ok');
  const ctx = new env.CanvasRenderingContext2D();
  const oldFill = P.fillText, oldStroke = P.strokeText, oldMeasure = P.measureText, oldOffFill = OP.fillText;
  let r = ctx.fillText('Options', 1, 2);
  let rec = lastCanvasCall(env);
  assert.equal(rec.text, '选项');
  assert.equal(r, rec.ret);

  env.__gtboxDispose();
  assert.equal(P.fillText, origFill, 'dispose 必须恢复原始 fillText');
  assert.equal(P.strokeText, origStroke, 'dispose 必须恢复原始 strokeText');
  assert.equal(P.measureText, origMeasure, 'dispose 必须恢复原始 measureText');
  assert.equal(OP.fillText, origOffFill, 'dispose 必须恢复 Offscreen fillText');
  assert.equal(OP.strokeText, origOffStroke, 'dispose 必须恢复 Offscreen strokeText');
  assert.equal(OP.measureText, origOffMeasure, 'dispose 必须恢复 Offscreen measureText');
  assert.equal(Object.prototype.hasOwnProperty.call(P, '__gtboxCanvasState'), false);
  assert.equal(Object.prototype.hasOwnProperty.call(P, '__gtboxCanvasPatched'), false);
  assert.equal(typeof env.__gtbox, 'undefined');
  assert.equal(typeof env.__gtboxStats, 'undefined');
  ctx.fillText('Options', 1, 2);
  rec = lastCanvasCall(env); assert.equal(rec.text, 'Options');
  // 旧 wrapper 引用（例如被其他库保存后再调用）也必须直通，不得继续用旧词典翻译
  oldFill.call(ctx, 'Options', 1, 2); rec = lastCanvasCall(env); assert.equal(rec.text, 'Options');
  oldStroke.call(ctx, 'Options', 1, 2); rec = lastCanvasCall(env); assert.equal(rec.text, 'Options');
  oldMeasure.call(ctx, 'Options'); rec = lastCanvasCall(env); assert.equal(rec.text, 'Options');
  oldOffFill.call(new env.OffscreenCanvasRenderingContext2D(), 'Options', 1, 2); rec = lastCanvasCall(env); assert.equal(rec.text, 'Options');

  // 同一环境重新注入新词典：新 wrapper 接管、统计归零、译文用新词典
  assert.equal(run(env, DICT_B, false), 'ok');
  let st = stats(env);
  assert.equal(st.installed, true);
  assert.equal(st.canvasHookInstalled, true);
  assert.equal(st.canvasHits, 0, '新脚本统计应重新从 0 开始');
  assert.notEqual(P.fillText, origFill);
  assert.notEqual(P.fillText, oldFill);
  ctx.fillText('Options', 100, 50);
  rec = lastCanvasCall(env);
  assert.equal(rec.text, '选项B');
  assert.equal(stats(env).canvasHits, 1);
  ctx.fillText('Start Game', 0, 0);
  assert.equal(lastCanvasCall(env).text, '开始游戏B');
  assert.equal(stats(env).canvasHits, 2);

  // 链式词典重注入：只允许翻译一层（若旧 wrapper 残留会从 Chain B 再翻成 Chain C）
  const envChain = makeEnv();
  assert.equal(run(envChain, DICT_A, false), 'ok');
  assert.equal(run(envChain, DICT_A, false), 'ok');
  const ctxChain = new envChain.CanvasRenderingContext2D();
  const hitsBefore = stats(envChain).canvasHits;
  ctxChain.fillText('Chain A', 5, 6);
  rec = lastCanvasCall(envChain);
  assert.equal(rec.text, 'Chain B', '重注入后只能翻译一层，不能变成 Chain C');
  assert.equal(stats(envChain).canvasHits, hitsBefore + 1);
  envChain.__gtboxDispose();

  // 旧版半状态：原型有我们格式的 Canvas 标记/state 但无 __gtboxDispose，应先还原再装新 hook
  const envStale = makeEnv();
  const SP = envStale.CanvasRenderingContext2D.prototype;
  const staleOrig = SP.fillText;
  const staleWrapper = function (t) { return 'stale:' + t; };
  Object.defineProperty(SP, '__gtboxCanvasState', { value: { originals: { fillText: staleOrig }, wrappers: { fillText: staleWrapper } }, configurable: true, writable: true });
  Object.defineProperty(SP, '__gtboxCanvasPatched', { value: true, configurable: true, writable: true });
  SP.fillText = staleWrapper;
  envStale.__gtbox = { installed: true };
  assert.equal(run(envStale, DICT_A, false), 'ok');
  const ctxStale = new envStale.CanvasRenderingContext2D();
  ctxStale.fillText('Options', 0, 0);
  assert.equal(envStale.__canvasLogs.at(-1).text, '选项', '半状态旧 wrapper 应先还原再装新 hook');
});

test('M2 Canvas2D：enginePatch=true（MV/MZ）不安装 hook；禁用/重开不改变原型；引擎旧行为保持', () => {
  const env = makeEnv();
  const P = env.CanvasRenderingContext2D.prototype;
  const OP = env.OffscreenCanvasRenderingContext2D.prototype;
  const orig = { fill: P.fillText, stroke: P.strokeText, measure: P.measureText, offFill: OP.fillText, offStroke: OP.strokeText, offMeasure: OP.measureText };
  assert.equal(run(env, DICT_A, true), 'ok');
  let st = stats(env);
  assert.equal(st.enginePatched, true);
  assert.equal(st.windowBasePatched, true);
  assert.equal(st.bitmapPatched, true);
  assert.equal(st.messageWrapped, true);
  assert.equal(st.canvasHookInstalled, false);
  assert.equal(P.fillText, orig.fill);
  assert.equal(P.strokeText, orig.stroke);
  assert.equal(P.measureText, orig.measure);
  assert.equal(OP.fillText, orig.offFill);
  assert.equal(OP.strokeText, orig.offStroke);
  assert.equal(OP.measureText, orig.offMeasure);
  assert.equal(Object.prototype.hasOwnProperty.call(P, '__gtboxCanvasPatched'), false);
  const ctx = new env.CanvasRenderingContext2D();
  ctx.fillText('Options', 100, 50);
  let rec = lastCanvasCall(env);
  assert.equal(rec.text, 'Options');
  ctx.strokeText('Start Game', 1, 2);
  assert.equal(lastCanvasCall(env).text, 'Start Game');
  ctx.measureText('Options');
  assert.equal(lastCanvasCall(env).text, 'Options');
  assert.equal(env.__gtboxSetEnabled(false), false);
  assert.equal(env.__gtboxSetEnabled(true), true);
  assert.equal(P.fillText, orig.fill);
  assert.equal(OP.fillText, orig.offFill);
  st = stats(env);
  assert.equal(st.canvasHookInstalled, false);
  assert.equal(st.canvasHits, 0);
  assert.equal(st.canvasCalls, 0);
  assert.equal(new env.Window_Base().drawText('Start Game'), 'wb:开始游戏', 'MV/MZ 引擎补丁旧行为保持');
  assert.equal(new env.Bitmap().drawText('Options'), 'bm:选项');
});

test('M2 Canvas2D：Offscreen 同步 hook 并捕获已有 wrapper；纯数字/空串/非字符串不进入 translateText', () => {
  const env = makeEnv();
  const OP = env.OffscreenCanvasRenderingContext2D.prototype;
  const originalFill = OP.fillText;
  const preCalls = [];
  const preWrapper = function (t, x, y, mw) {
    preCalls.push({ args: Array.prototype.slice.call(arguments), ctx: this });
    return originalFill.apply(this, arguments);
  };
  // 模拟其他库/插件先装好的 wrapper：我们的 hook 必须捕获它、调用它、dispose 时恢复它而不是 mock 原始函数。
  OP.fillText = preWrapper;
  assert.equal(run(env, {}, false, {}, TEMPLATES_M1), 'ok');
  const off = new env.OffscreenCanvasRenderingContext2D();
  const before = stats(env);

  off.fillText('12345', 1, 2);
  off.fillText('6/10', 3, 4);
  off.fillText('100%', 5, 6);
  off.fillText('', 7, 8);
  off.fillText('    ', 9, 10);
  off.fillText(12345, 11, 12);
  off.measureText('100%');
  let st = stats(env);
  assert.equal(st.canvasCalls, before.canvasCalls + 7);
  assert.equal(st.canvasHits, 0);
  assert.equal(st.canvasMisses, 0);
  assert.equal(st.templateMisses, before.templateMisses, '纯数字/空串/非字符串不应进入 translateText 模板链');
  assert.equal(preCalls.length, 6, '6 次 fillText 经已有 wrapper；measureText 属另一原型方法');
  assert.equal(preCalls[0].ctx, off, '已有 wrapper 的 this 必须是调用方 context');
  assert.deepEqual(preCalls[0].args, ['12345', 1, 2]);

  const rr = off.fillText('Feed 6 Bag 3/10', 20, 30, 200);
  st = stats(env);
  assert.equal(st.canvasHits, 1);
  assert.equal(st.templateHits, before.templateHits + 1);
  assert.equal(preCalls.length, 7);
  assert.deepEqual(preCalls.at(-1).args, ['饲料 6 背包 3/10', 20, 30, 200]);
  assert.equal(preCalls.at(-1).ctx, off);
  const rec = lastCanvasCall(env);
  assert.equal(rr, rec.ret, '返回值应穿过已有 wrapper 原样返回');
  assert.equal(rec.ctx, off);

  off.fillText('Unlisted long sentence here', 0, 0);
  st = stats(env);
  assert.equal(st.canvasMisses, 1);
  assert.equal(st.templateMisses, before.templateMisses + 1, '未命中拉丁文本应走模板链并计 templateMisses');
  assert.equal(preCalls.at(-1).args[0], 'Unlisted long sentence here');

  env.__gtboxDispose();
  assert.equal(OP.fillText, preWrapper, 'dispose 应恢复安装前已有的 wrapper');
  off.fillText('Feed 6 Bag 3/10', 20, 30, 200);
  assert.equal(preCalls.at(-1).args[0], 'Feed 6 Bag 3/10', 'dispose 后新调用不再翻译');
});

const failed = results.filter((r) => !r.ok);
console.log(`\n${results.length - failed.length}/${results.length} passed`);
if (failed.length) process.exit(1);
