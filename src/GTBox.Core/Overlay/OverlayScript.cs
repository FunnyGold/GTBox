using System.Text;
using System.Text.Json;

namespace GTBox.Core.Overlay;

/// <summary>
/// 注入到 Electron 页面里的字幕脚本。
///
/// 做的事：
/// <list type="number">
/// <item>把整页的文本节点按"归一化原文 → 译文"词典替换（保留首尾空白）</item>
/// <item>用 MutationObserver 盯住后续新增/变化的节点（游戏是动态渲染的）</item>
/// <item>把统计暴露到 <c>window.__gtboxOverlay</c>，方便 GTBox 读回来判断有没有生效</item>
/// </list>
/// 只改内存里的 DOM，不碰任何文件；页面刷新/关游戏即恢复原文。
/// </summary>
public static class OverlayScript
{
    /// <summary>生成注入脚本（词典内联，避免额外网络请求）。</summary>
    public static string Build(IReadOnlyDictionary<string, string> dictionary)
    {
        var dictJson = JsonSerializer.Serialize(dictionary, new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });

        var sb = new StringBuilder();
        sb.AppendLine("(() => {");
        sb.AppendLine("  if (window.__gtboxOverlay) return 'already';");
        sb.Append("  const dict = ").Append(dictJson).AppendLine(";");
        sb.AppendLine("""
          const norm = (s) => {
            if (!s) return '';
            let t = String(s).normalize('NFKC').replace(/[\u200B-\u200D\uFEFF]/g, '');
            return t.replace(/\s+/g, ' ').trim();
          };
          const stats = window.__gtboxOverlay = { installed: true, hits: 0, looked: 0, nodes: 0, misses: 0 };
          const apply = (root) => {
            if (!root) return;
            const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
            let node;
            while ((node = walker.nextNode())) {
              const text = node.nodeValue;
              if (!text) continue;
              stats.looked++;
              const key = norm(text);
              if (!key) continue;
              const hit = dict[key];
              if (hit === undefined) { stats.misses++; continue; }
              if (text.trim() === hit) continue;
              node.nodeValue = text.replace(text.trim(), hit);
              stats.hits++;
            }
          };
          const observe = () => {
            if (!document.body || stats.observer) return;
            stats.observer = new MutationObserver((muts) => {
              for (const m of muts) {
                if (m.type === 'characterData') {
                  const node = m.target;
                  const key = norm(node.nodeValue);
                  const hit = dict[key];
                  if (hit !== undefined && node.nodeValue.trim() !== hit) {
                    node.nodeValue = hit;
                    stats.hits++;
                  }
                  continue;
                }
                for (const n of m.addedNodes) {
                  if (n.nodeType === 1) apply(n);
                  else if (n.nodeType === 3) {
                    const key = norm(n.nodeValue);
                    const hit = dict[key];
                    if (hit !== undefined) { n.nodeValue = hit; stats.hits++; }
                  }
                }
              }
            });
            stats.observer.observe(document.body, { childList: true, subtree: true, characterData: true });
            stats.nodes = document.querySelectorAll('*').length;
          };
          apply(document.body);
          observe();
          if (!stats.observer) document.addEventListener('DOMContentLoaded', () => { apply(document.body); observe(); });
          return 'ok';
        })();
        """);
        return sb.ToString();
    }

    /// <summary>读注入状态用的表达式。</summary>
    public const string StatsExpression =
        "JSON.stringify(window.__gtboxOverlay ? {installed:1, hits:window.__gtboxOverlay.hits, " +
        "looked:window.__gtboxOverlay.looked, nodes:window.__gtboxOverlay.nodes, " +
        "misses:window.__gtboxOverlay.misses, counted:Object.keys(window.__gtboxOverlay && {} || {})} : {installed:0})";
}
