namespace GTBox.Core.Runtime;

/// <summary>
/// 运行时翻译注入脚本：把词典塞进页面，替换文本节点（保留原始文本，可随时关掉翻译）。
/// 只动 DOM 文本，不碰 class/属性/事件，所以不会像回写那样把控件翻坏。
/// 匹配顺序与 C# 侧 RuntimeDictionary 一致：整条 → 逐句（保留分隔符）→ 中文包含替换。
/// </summary>
public static class RuntimeInjection
{
    /// <summary>生成注入脚本（含归一化词典 + 原始键词典）。</summary>
    public static string BuildScript(RuntimeDictionary dict, bool enginePatch = false)
        => BuildScript(dict.ToJson(), dict.ToJsonRaw(), enginePatch);

    public static string BuildScript(string dictionaryJson, string rawJson = "{}", bool enginePatch = false) => $$"""
(() => {
  if (window.__gtbox) return 'already';
  const raw = {{dictionaryJson}};
  const rawDict = {{rawJson}};
  const enginePatch = {{(enginePatch ? "true" : "false")}};
  const norm = (s) => {
    if (s == null) return '';
    let t = String(s);
    if (t.normalize) t = t.normalize('NFKC');
    return t.replace(/\s+/g, ' ').trim();
  };
  const dict = Object.create(null);
  for (const k of Object.keys(raw)) {
    const n = norm(k);
    if (n && dict[n] === undefined) dict[n] = raw[k];
  }

  const stats = window.__gtbox = {
    hits: 0, sentenceHits: 0, subHits: 0, looked: 0, misses: 0, enabled: true, nodes: 0, enginePatched: false
  };
  const orig = new WeakMap();

  // —— 中文键索引（首字 → 键，长键优先），用于"页面把一句话拆成多个节点"时的包含替换 ——
  const hasCjk = (s) => /[\u3400-\u9fff]/.test(s);
  const cjkKeys = Object.create(null);
  for (const k of Object.keys(rawDict)) {
    if (k.length < 2 || k.length > 120) continue;
    if (/\s/.test(k) || !hasCjk(k)) continue;
    (cjkKeys[k[0]] || (cjkKeys[k[0]] = [])).push(k);
  }
  for (const k in cjkKeys) cjkKeys[k].sort((a, b) => b.length - a.length);

  const sentenceParts = (s) => {
    const out = [];
    let start = 0, i = 0;
    while (i < s.length) {
      const c = s[i];
      if (c === '。' || c === '！' || c === '？' || c === '.' || c === '!' || c === '?') {
        let end = i + 1;
        while (end < s.length && (s[end] === ' ' || s[end] === '\t')) end++;
        out.push([s.slice(start, i + 1), s.slice(i + 1, end)]);
        start = end; i = end; continue;
      }
      if (c === '\n' || c === '\r') {
        let end = i + 1;
        if (c === '\r' && s[end] === '\n') end++;
        out.push([s.slice(start, i), s.slice(i, end)]);
        start = end; i = end; continue;
      }
      i++;
    }
    if (start < s.length) out.push([s.slice(start), '']);
    return out;
  };

  const bySentences = (t) => {
    const parts = sentenceParts(t);
    if (parts.length <= 1) return null;
    let out = '', changed = false;
    for (const [p, sep] of parts) {
      const h = dict[norm(p)];
      if (h !== undefined) {
        out += h; changed = true;
        out += /[。！？，、；：）」』]$/.test(h) ? sep.replace(/^[ \t]+/, '') : sep;
      } else { out += p + sep; }
    }
    return changed ? out : null;
  };

  const bySubstring = (t) => {
    if (!hasCjk(t)) return null;
    let out = '', changed = false, i = 0;
    while (i < t.length) {
      const ks = cjkKeys[t[i]];
      let matched = null;
      if (ks) {
        for (const k of ks) {
          if (i + k.length <= t.length && t.startsWith(k, i)) { matched = k; break; }
        }
      }
      if (matched !== null) { out += rawDict[matched]; i += matched.length; changed = true; }
      else { out += t[i]; i++; }
    }
    return changed ? out : null;
  };

  const translateText = (t) => {
    if (!t || !t.trim()) return null;
    const key = norm(t);
    const hit = dict[key];
    if (hit !== undefined) return t.replace(t.trim(), hit);
    const s = bySentences(t);
    if (s !== null) { stats.sentenceHits++; return s; }
    const sub = bySubstring(t);
    if (sub !== null) { stats.subHits++; return sub; }
    return null;
  };

  const applyNode = (n) => {
    const t = n.nodeValue;
    if (!t || !t.trim()) return;
    stats.looked++;
    if (orig.has(n)) {
      if (stats.enabled) {
        const hit = translateText(orig.get(n));
        if (hit !== null) n.nodeValue = hit;
      } else {
        n.nodeValue = orig.get(n);
      }
      return;
    }
    if (!stats.enabled) return;
    const hit = translateText(t);
    if (hit === null) { stats.misses++; return; }
    orig.set(n, t);
    n.nodeValue = hit;
    stats.hits++;
  };

  const walk = (root) => {
    if (!root) return;
    const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
    let n; while ((n = walker.nextNode())) applyNode(n);
  };

  walk(document.body);
  const obs = new MutationObserver((muts) => {
    if (!stats.enabled) return;
    for (const m of muts) {
      for (const a of m.addedNodes) {
        if (a.nodeType === 1) walk(a);
        else if (a.nodeType === 3) applyNode(a);
      }
    }
  });
  obs.observe(document.body, { childList: true, subtree: true });
  stats.nodes = document.querySelectorAll('*').length;

  // —— MV/MZ：文字画在 canvas 上，DOM 替换无效，挂引擎的绘制函数 ——
  const trEngine = (t) => {
    if (typeof t !== 'string' || !t) return t;
    const hit = dict[norm(t)];
    return hit !== undefined ? hit : t;
  };
  const patchEngine = () => {
    const WB = window.Window_Base;
    if (!WB) return false;
    if (WB.__gtboxPatched) return true;
    const proto = WB.prototype;
    if (typeof proto.drawText === 'function') {
      proto.__gtboxOrigDraw = proto.drawText;
      proto.drawText = function (text, x, y, maxWidth, align) {
        return proto.__gtboxOrigDraw.call(this, stats.enabled ? trEngine(text) : text, x, y, maxWidth, align);
      };
    }
    if (typeof proto.drawTextEx === 'function') {
      proto.__gtboxOrigEx = proto.drawTextEx;
      proto.drawTextEx = function (text, x, y) {
        return proto.__gtboxOrigEx.call(this, stats.enabled ? trEngine(text) : text, x, y);
      };
    }
    WB.__gtboxPatched = true;
    stats.enginePatched = true;
    refreshScene();
    return true;
  };

  // 补丁打上时界面早就画好了：强制把当前场景的窗口重画一遍
  const refreshScene = () => {
    try {
      const sc = window.SceneManager && window.SceneManager._scene;
      if (!sc) return;
      const visit = (o) => {
        if (!o) return;
        if (typeof o.refresh === 'function') { try { o.refresh(); } catch (e) { } }
        if (o.children) for (let i = 0; i < o.children.length; i++) visit(o.children[i]);
      };
      if (sc.children) for (let i = 0; i < sc.children.length; i++) visit(sc.children[i]);
    } catch (e) { }
  };
  const unpatchEngine = () => {
    const WB = window.Window_Base;
    if (!WB || !WB.__gtboxPatched) return;
    const proto = WB.prototype;
    if (proto.__gtboxOrigDraw) proto.drawText = proto.__gtboxOrigDraw;
    if (proto.__gtboxOrigEx) proto.drawTextEx = proto.__gtboxOrigEx;
    WB.__gtboxPatched = false;
    stats.enginePatched = false;
  };
  if (enginePatch) {
    if (!patchEngine()) {
      let tries = 0;
      const timer = setInterval(() => {
        if (patchEngine() || ++tries > 240) clearInterval(timer);
        if (tries === 1) stats.nodes = document.querySelectorAll('*').length;
      }, 250);
    }
  }

  window.__gtboxSetEnabled = (on) => {
    stats.enabled = !!on;
    walk(document.body);
    if (stats.enginePatched) {
      if (stats.enabled) patchEngine(); else unpatchEngine();
    }
    return stats.enabled;
  };
  window.__gtboxStats = () => JSON.stringify({
    hits: stats.hits, sentenceHits: stats.sentenceHits, subHits: stats.subHits,
    looked: stats.looked, misses: stats.misses,
    enabled: stats.enabled, nodes: document.querySelectorAll('*').length,
    enginePatched: stats.enginePatched
  });
  window.__gtboxDict = dict;
  window.__gtboxNorm = norm;
  return 'ok';
})()
""";
}
