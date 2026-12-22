// P1 收窄验证（Node V8 假 XHR）：直接从 MvMzInjector.cs 抽取实际 WebViewMvBootSyncShim，验证三层保护。
const fs = require('fs'), vm = require('vm'), path = require('path'), assert = require('assert');
const srcPath = path.join(__dirname, '..', '..', 'src', 'GTBox.Core', 'Runtime', 'MvMzInjector.cs');
const src = fs.readFileSync(srcPath, 'utf8');
const m = src.match(/public const string WebViewMvBootSyncShim = """\r?\n([\s\S]*?)\r?\n""";/);
if (!m) { console.error('SHIM NOT FOUND'); process.exit(2); }
const shim = m[1];
let pass = 0, fail = 0;
function ok(name, cond, detail) {
  if (cond) { pass++; console.log('PASS ' + name + (detail ? ' :: ' + detail : '')); }
  else { fail++; console.log('FAIL ' + name + (detail ? ' :: ' + detail : '')); }
}
function makeCtx({ topIsSelf = true, installTwice = false } = {}) {
  const calls = [];
  function XHR() {}
  XHR.prototype.open = function (...args) { calls.push(args.map(a => a === undefined ? '<undefined>' : a)); };
  const ctx = { XMLHttpRequest: XHR, console };
  ctx.window = ctx; ctx.top = topIsSelf ? ctx : {};
  vm.createContext(ctx);
  vm.runInContext(shim, ctx);
  if (installTwice) vm.runInContext(shim, ctx);
  vm.runInContext(`
    var DataManager = {};
    DataManager.loadDataFile = function (name, url, mode) {
      var x = new XMLHttpRequest();
      if (mode === 'asyncTrue') x.open('GET', url, true);
      else if (mode === 'undefinedArg') x.open('GET', url, undefined);
      else if (mode === 'post') x.open('POST', url);
      else x.open('GET', url);
      return x;
    };
    function pluginRead(url) { var x = new XMLHttpRequest(); x.open('GET', url); return x; }
  `, ctx);
  return { ctx, calls, run: code => vm.runInContext(code, ctx), last: () => calls[calls.length - 1] };
}
function isSync(call) { return call && call.length >= 3 && call[2] === false; }
function hasUndefinedThird(call) { return call && call.length === 3 && call[2] === '<undefined>'; }
function isAsync(call) { return call && (call.length === 2 || call[2] === true || (call.length === 3 && call[2] === '<undefined>')); }

// a) 模拟 DataManager.loadDataFile 栈的两参 GET 启动 DB → 首次同步
{
  const t = makeCtx();
  t.run("DataManager.loadDataFile('$dataSystem', 'data/System.json')");
  ok('a1 DataManager.loadDataFile栈 两参GET data/System.json 首次同步', isSync(t.last()), JSON.stringify(t.last()));
  t.run("DataManager.loadDataFile('$dataActors', './data/Actors.json?t=1')");
  ok('a2 DataManager栈 ./data/Actors.json?t=1 首次同步', isSync(t.last()), JSON.stringify(t.last()));
  t.run("DataManager.loadDataFile('$dataMapInfos', '/data/MapInfos.json')");
  ok('a3 DataManager栈 /data/MapInfos.json 首次同步', isSync(t.last()), JSON.stringify(t.last()));
  t.run("DataManager.loadDataFile('$testEvent', 'data/Test_Event.json')");
  ok('a4 DataManager栈 data/Test_Event.json 首次同步', isSync(t.last()), JSON.stringify(t.last()));
  t.run("DataManager.loadDataFile('$dataActors', 'data/Actors.json')");
  ok('c1 同一URL第二次 DataManager 调用保持异步', isAsync(t.last()), JSON.stringify(t.last()));
  t.run("DataManager.loadDataFile('$dataSystem', 'data/System.json')");
  ok('c2 data/System.json 第二次保持异步', isAsync(t.last()), JSON.stringify(t.last()));
  t.run("DataManager.loadDataFile('$dataClasses', './data/Classes.json?t=2')");
  t.run("DataManager.loadDataFile('$dataClasses', 'data/Classes.json')");
  ok('c3 ./+query 首次同步后同 URL 规范化第二次异步', isAsync(t.last()), JSON.stringify(t.last()));
}
// b) 非 DataManager.loadDataFile 栈的两参同 URL 保持异步；之后 DataManager 仍可首次同步，再之后异步
{
  const t = makeCtx();
  t.run("pluginRead('data/Skills.json')");
  ok('b1 非loadDataFile栈 两参GET data/Skills.json 保持异步', isAsync(t.last()), JSON.stringify(t.last()));
  t.run("pluginRead('data/System.json')");
  ok('b2 非loadDataFile栈 两参GET data/System.json 保持异步', isAsync(t.last()), JSON.stringify(t.last()));
  t.run("DataManager.loadDataFile('$dataSkills', 'data/Skills.json')");
  ok('b3 插件异步未占用首次，随后 DataManager 首次仍同步', isSync(t.last()), JSON.stringify(t.last()));
  t.run("pluginRead('data/Skills.json')");
  ok('b4 DataManager 同步后插件再读保持异步', isAsync(t.last()), JSON.stringify(t.last()));
  t.run("DataManager.loadDataFile('$dataSkills', 'data/Skills.json')");
  ok('b5 DataManager 第二次保持异步', isAsync(t.last()), JSON.stringify(t.last()));
}
// d) 保护边界：显式 async/undefined、POST、完整 URL、../、非白名单、地图、UnknownError/无栈
{
  const t = makeCtx();
  t.run("DataManager.loadDataFile('x', 'data/System.json', 'asyncTrue')");
  ok('d1 DataManager栈 显式 async=true 不碰', isAsync(t.last()) && t.last()[2] === true, JSON.stringify(t.last()));
  t.run("DataManager.loadDataFile('x', 'data/System.json', 'undefinedArg')");
  ok('d2 DataManager栈 三参 undefined 不碰', hasUndefinedThird(t.last()), JSON.stringify(t.last()));
  t.run("DataManager.loadDataFile('x', 'data/System.json', 'post')");
  ok('d3 DataManager栈 POST 不碰', isAsync(t.last()), JSON.stringify(t.last()));
  t.run("DataManager.loadDataFile('x', 'http://127.0.0.1:8080/data/System.json')");
  ok('d4 完整URL不碰', isAsync(t.last()), JSON.stringify(t.last()));
  t.run("DataManager.loadDataFile('x', '../data/System.json')");
  ok('d5 ../data 不碰', isAsync(t.last()), JSON.stringify(t.last()));
  t.run("DataManager.loadDataFile('x', 'data/System.json#frag')");
  ok('d6 #frag 不碰', isAsync(t.last()), JSON.stringify(t.last()));
  t.run("DataManager.loadDataFile('x', 'data/custom.json')");
  ok('d7 非启动DB白名单不碰', isAsync(t.last()), JSON.stringify(t.last()));
  t.run("DataManager.loadDataFile('$dataMap', 'data/Map001.json')");
  ok('d8 地图 data/Map001.json 不碰', isAsync(t.last()), JSON.stringify(t.last()));
  // 显式 async 请求不应占用该 URL 的首次同步
  t.run("DataManager.loadDataFile('$dataItems', 'data/Items.json', 'asyncTrue')");
  t.run("DataManager.loadDataFile('$dataItems', 'data/Items.json')");
  ok('d9 显式 async 请求不占用首次同步', isSync(t.last()), JSON.stringify(t.last()));
}
// iframe / double install / 无 stack
{
  const sub = makeCtx({ topIsSelf: false });
  sub.run("DataManager.loadDataFile('$dataSystem', 'data/System.json')");
  ok('e1 iframe(top!==window)不安装/不同步', isAsync(sub.last()), JSON.stringify(sub.last()));
  const dbl = makeCtx({ installTwice: true });
  dbl.run("DataManager.loadDataFile('$dataSystem', 'data/System.json')");
  ok('e2 重复安装 shim 首次仍同步', isSync(dbl.last()), JSON.stringify(dbl.last()));
  dbl.run("DataManager.loadDataFile('$dataSystem', 'data/System.json')");
  ok('e3 重复安装 shim 第二次仍异步（幂等守卫）', isAsync(dbl.last()), JSON.stringify(dbl.last()));
  const nostack = makeCtx();
  vm.runInContext("Error.stackTraceLimit = 0;", nostack.ctx);
  nostack.run("DataManager.loadDataFile('$dataSystem', 'data/System.json')");
  ok('e4 stack 不可用时不盲目同步（保持异步）', isAsync(nostack.last()), JSON.stringify(nostack.last()));
}
console.log(`SUMMARY pass=${pass} fail=${fail}`);
process.exit(fail ? 1 : 0);
