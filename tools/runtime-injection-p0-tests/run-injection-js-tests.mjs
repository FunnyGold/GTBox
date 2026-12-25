// P0-3：在 Node 的隔离 vm 中实际执行 RuntimeInjection.cs 里的注入脚本，
// 用 mock 的 Window_Base/Bitmap/Window_Message/DOM 验证「关→开」恢复、重新注入与回滚。
// 说明：这是合成环境回归（不是 WebView2/真实 MV/MZ 画面验收）；脚本文本直接取自生产源码。
import fs from 'node:fs';
import path from 'node:path';
import vm from 'node:vm';
import assert from 'node:assert/strict';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const csPath = path.resolve(here, '..', '..', 'src', 'GTBox.Core', 'Runtime', 'RuntimeInjection.cs');
const cs = fs.readFileSync(csPath, 'utf8');
const marker = 'public static string BuildScript(string dictionaryJson, string rawJson = "{}", bool enginePatch = false) => $$"""';
const at = cs.indexOf(marker);
if (at < 0) throw new Error('找不到 BuildScript 模板起点，源码结构可能已变化');
const bodyStart = cs.indexOf('\n', at) + 1;
const bodyEnd = cs.indexOf('\n""";', bodyStart);
if (bodyEnd < 0) throw new Error('找不到 BuildScript 模板终点');
const template = cs.slice(bodyStart, bodyEnd);

function buildScript(dict, raw, enginePatch) {
  let s = template.replace('{{dictionaryJson}}', () => JSON.stringify(dict));
  s = s.replace('{{rawJson}}', () => JSON.stringify(raw));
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

function run(env, dict, enginePatch, raw = dict) {
  return vm.runInContext(buildScript(dict, raw, enginePatch), env, { filename: 'RuntimeInjection.generated.js' });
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

test('enginePatch=false（Twine/Electron 等）：始终不挂 canvas 补丁，只翻译 DOM', () => {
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

const failed = results.filter((r) => !r.ok);
console.log(`\n${results.length - failed.length}/${results.length} passed`);
if (failed.length) process.exit(1);
