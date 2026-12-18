using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace PocWebHost;

/// <summary>
/// POC-1：WebView2 加载 Twine 单 HTML，注入"原文→译文"词典（MutationObserver 持续替换），
/// 然后截图 + 输出统计，证明"宿主 + 运行时翻译"可行且不改游戏文件。
/// </summary>
public sealed class PocWindow : Window
{
    private readonly WebView2 _web = new();
    private readonly string _html, _dict, _shot, _log;
    public int ExitCode { get; private set; } = 3;

    public PocWindow(string html, string dict, string shot, string log)
    {
        _html = html; _dict = dict; _shot = shot; _log = log;
        Title = "GTBox POC-1 · WebView2 宿主 + 运行时翻译";
        Width = 1280; Height = 800;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Content = _web;
        Loaded += async (_, _) => await RunAsync();
    }

    private void L(string msg) => File.AppendAllText(_log, $"[{DateTime.Now:HH:mm:ss}] {msg}{Environment.NewLine}", Encoding.UTF8);

    private async Task RunAsync()
    {
        try
        {
            L("窗口已加载，初始化 WebView2…");
            var udf = Path.Combine(AppContext.BaseDirectory, "webview2-userdata");
            Directory.CreateDirectory(udf);
            var env = await CoreWebView2Environment.CreateAsync(null, udf);
            await _web.EnsureCoreWebView2Async(env);
            L("WebView2 就绪，版本 " + env.BrowserVersionString);
            _web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;

            var tcs = new TaskCompletionSource<bool>();
            _web.CoreWebView2.NavigationCompleted += (_, e) => { L($"导航完成 success={e.IsSuccess}"); tcs.TrySetResult(e.IsSuccess); };
            _web.CoreWebView2.SourceChanged += (_, _) => { };

            var uri = new Uri(_html).AbsoluteUri;
            L("加载 " + uri);
            _web.CoreWebView2.Navigate(uri);
            var ok = await Task.WhenAny(tcs.Task, Task.Delay(60000)) == tcs.Task && await tcs.Task;
            if (!ok) { L("导航超时/失败"); Close(); return; }

            await Task.Delay(4000);   // 等游戏自己渲染完

            // 读词典：{ "GTBox_Meta_DO_NOT_REMOVE": {...}, "原文": "译文", ... }
            var root = JsonNode.Parse(File.ReadAllText(_dict, Encoding.UTF8)) as JsonObject
                       ?? throw new InvalidDataException("词典不是 JSON 对象");
            var pairs = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var kv in root)
            {
                if (kv.Key.StartsWith('_') || kv.Key == "GTBox_Meta_DO_NOT_REMOVE") continue;
                if (kv.Value is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s))
                    pairs[kv.Key] = s;
            }
            L($"词典 {pairs.Count} 条");
            var dictJson = JsonSerializer.Serialize(pairs, new JsonSerializerOptions
            {
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });

            var script = BuildScript(dictJson);
            L($"注入脚本 {script.Length:N0} 字符");
            var inject = await _web.CoreWebView2.ExecuteScriptAsync(script);
            L("注入结果 " + inject);

            await Task.Delay(3500);
            var click = await _web.CoreWebView2.ExecuteScriptAsync("""
(() => {
  const el = [...document.querySelectorAll('button, a, [role=button]')]
    .find(e => /18 or older|understand|我18|岁以上|岁或以上/i.test((e.innerText || '').trim()));
  if (!el) return 'no-button';
  const label = (el.innerText || '').trim().slice(0, 40);
  el.click();
  return 'clicked:' + label;
})()
""");
            L("点击开场按钮 " + click);
            await Task.Delay(4000);

            var newGame = await _web.CoreWebView2.ExecuteScriptAsync("""
(() => {
  const el = [...document.querySelectorAll('button, a, [role=button]')]
    .find(e => /^(新游戏|New Game|开始新游戏)$/i.test((e.innerText || '').trim()));
  if (!el) return 'no-newgame';
  el.click();
  return 'clicked:' + (el.innerText || '').trim();
})()
""");
            L("点击新游戏 " + newGame);
            await Task.Delay(7000);   // 进游戏、等渲染

            var stats = await _web.CoreWebView2.ExecuteScriptAsync(
                "JSON.stringify(window.__gtbox ? {hits:window.__gtbox.hits, sentences:window.__gtbox.sentences, looked:window.__gtbox.looked, nodes:document.querySelectorAll('*').length, sample:document.body.innerText.slice(0,300)} : {none:1})");
            L("统计 " + stats);

            using (var fs = File.Create(_shot))
                await _web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
            L("截图已保存 " + _shot);

            ExitCode = 0;
            await Task.Delay(1200);
            Close();
            Application.Current?.Shutdown();
        }
        catch (Exception ex)
        {
            L("ERROR " + ex);
            ExitCode = 2;
            Close();
        }
    }

    /// <summary>注入脚本：归一化词典 + TreeWalker 替换 + MutationObserver。</summary>
    private static string BuildScript(string dictJson) => $$"""
(() => {
  if (window.__gtbox) return 'already';
  const raw = {{dictJson}};
  const norm = (s) => (s == null ? '' : String(s)).replace(/\s+/g, ' ').trim();
  const dict = Object.create(null);
  for (const k of Object.keys(raw)) {
    const n = norm(k);
    if (n && dict[n] === undefined) dict[n] = raw[k];
  }
  const stats = window.__gtbox = { hits: 0, looked: 0, misses: 0, nodes: document.querySelectorAll('*').length };
  const apply = (root) => {
    if (!root) return;
    const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
    let n;
    while ((n = walker.nextNode())) {
      const t = n.nodeValue;
      if (!t || !t.trim()) continue;
      stats.looked++;
      const key = norm(t);
      if (dict[key] !== undefined) { n.nodeValue = t.replace(t.trim(), dict[key]); stats.hits++; continue; }
      // 句子级兜底：逐句精确匹配，能翻多少翻多少
      const parts = t.split(/(?<=[.!?])\s+/);
      if (parts.length > 1) {
        let changed = false;
        for (let i = 0; i < parts.length; i++) {
          const h = dict[norm(parts[i])];
          if (h !== undefined) { parts[i] = h; changed = true; }
        }
        if (changed) { n.nodeValue = parts.join(' '); stats.hits++; stats.sentences++; continue; }
      }
      stats.misses++;
    }
  };
  apply(document.body);
  const obs = new MutationObserver((muts) => {
    for (const m of muts) {
      if (m.type === 'characterData') continue;
      for (const a of m.addedNodes) {
        if (a.nodeType === 1) apply(a);
        else if (a.nodeType === 3 && a.nodeValue) {
          const key = norm(a.nodeValue); const hit = dict[key];
          if (hit !== undefined) { a.nodeValue = hit; stats.hits++; }
        }
      }
    }
  });
  obs.observe(document.body, { childList: true, subtree: true });
  window.__gtboxObs = obs;
  return 'ok';
})()
""";
}
