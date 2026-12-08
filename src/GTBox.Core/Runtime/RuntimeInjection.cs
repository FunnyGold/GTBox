namespace GTBox.Core.Runtime;

/// <summary>
/// 运行时翻译注入脚本：把词典塞进页面，替换文本节点（保留原始文本，可随时关掉翻译）。
/// 只动 DOM 文本，不碰 class/属性/事件，所以不会像回写那样把控件翻坏。
/// </summary>
public static class RuntimeInjection
{
    /// <summary>生成注入脚本（含词典 JSON）。</summary>
    public static string BuildScript(RuntimeDictionary dict) => BuildScript(dict.ToJson());

    public static string BuildScript(string dictionaryJson) => $$"""
(() => {
  if (window.__gtbox) return 'already';
  const raw = {{dictionaryJson}};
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
  window.__gtboxDict = dict;
  window.__gtboxNorm = norm;
  const stats = window.__gtbox = { hits: 0, looked: 0, misses: 0, enabled: true, nodes: 0 };
  const orig = new WeakMap();

  const translateText = (t) => {
    if (!t || !t.trim()) return null;
    const key = norm(t);
    const hit = dict[key];
    if (hit !== undefined) return t.replace(t.trim(), hit);
    const parts = t.split(/(?<=[.!?])\s+/);
    if (parts.length <= 1) return null;
    let changed = false;
    for (let i = 0; i < parts.length; i++) {
      const h = dict[norm(parts[i])];
      if (h !== undefined) { parts[i] = h; changed = true; }
    }
    if (!changed) return null;
    const zh = parts.some((x) => /[。！？]$/.test(x));
    return parts.join(zh ? '' : ' ');
  };

  const applyNode = (n) => {
    const t = n.nodeValue;
    if (!t || !t.trim()) return;
    stats.looked++;
    if (orig.has(n)) {
      // 已经被处理过：开/关时只需切换原文与译文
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

  window.__gtboxSetEnabled = (on) => {
    stats.enabled = !!on;
    walk(document.body);
    return stats.enabled;
  };
  window.__gtboxStats = () => JSON.stringify({
    hits: stats.hits, looked: stats.looked, misses: stats.misses,
    enabled: stats.enabled, nodes: document.querySelectorAll('*').length
  });
  return 'ok';
})()
""";
}
