using System.IO;
using System.Windows;
using System.Windows.Controls;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Runtime;
using GTBox.Core.Translation;
using Microsoft.Web.WebView2.Core;

namespace GTBox.App;

/// <summary>
/// 运行时宿主窗口（三栏）：左=游戏信息/日志，中=游戏画面（WebView2），右=工具栏。
/// 只注入翻译，不写游戏文件；关闭即结束。
/// </summary>
public partial class RuntimeHostWindow : Window
{
    private readonly GameEntry _game;
    private readonly RuntimeHostPlan _plan;
    private readonly RuntimeDictionary _dict;
    private Microsoft.Web.WebView2.Wpf.WebView2? _web;
    private LocalHttpServer? _server;
    private bool _injected;
    private bool _initFailed;
    private bool _ready;

    public RuntimeHostWindow(GameEntry game, TranslationProject? project, RuntimeHostPlan plan)
    {
        InitializeComponent();
        _game = game;
        _plan = plan;
        _dict = project is null
            ? RuntimeDictionary.FromSegments(Array.Empty<Segment>())
            : RuntimeDictionary.FromSegments(project.Segments);

        _web = new Microsoft.Web.WebView2.Wpf.WebView2();
        WebHost.Children.Add(_web);

        TitleText.Text = game.DisplayTitle;
        ModeText.Text = plan.Mode switch
        {
            RuntimeHostMode.WebFile => "单文件直开",
            RuntimeHostMode.StaticHttp => "本地静态服务",
            _ => "不支持"
        };
        InfoText.Text = $"引擎：{game.EngineName}\n目录：{game.RootDir}\n{plan.Reason}";
        DictText.Text = _dict.Count == 0
            ? "还没有可用的译文：先「提取 → 翻译/导入」，这里会自动用上。"
            : $"词典：{_dict.Count:N0} 条";
        TranslateToggle.IsEnabled = _dict.Count > 0;
        _ready = true;
        Loaded += async (_, _) => await InitAsync();
    }

    private void Log(string msg)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {msg}\n";
        LogText.Text += line;
        if (LogText.Text.Length > 20000) LogText.Text = LogText.Text[^20000..];
    }

    private async Task InitAsync()
    {
        if (_web is null) return;
        try
        {
            if (_plan.Mode == RuntimeHostMode.StaticHttp)
            {
                _server = LocalHttpServer.Start(_plan.ServeRoot!);
                Log("静态服务已启动：" + _server.Url);
            }

            var udf = Path.Combine(AppPaths.DataDir, "webview2");
            Directory.CreateDirectory(udf);
            var env = await CoreWebView2Environment.CreateAsync(null, udf);
            await _web.EnsureCoreWebView2Async(env);
            _web.Visibility = Visibility.Visible;
            Log("WebView2 " + env.BrowserVersionString);

            _web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            _web.CoreWebView2.NavigationCompleted += async (_, e) =>
            {
                Log($"导航完成 success={e.IsSuccess}");
                if (!e.IsSuccess) return;
                await Task.Delay(1200);
                await InjectAsync();
            };

            var url = _plan.Mode == RuntimeHostMode.StaticHttp ? _server!.Url : _plan.Url!;
            Log("加载 " + url);
            _web.CoreWebView2.Navigate(url);
        }
        catch (Exception ex)
        {
            _initFailed = true;
            _web.Visibility = Visibility.Collapsed;
            FallbackText.Visibility = Visibility.Visible;
            FallbackText.Text = "运行时宿主初始化失败：\n" + ex.Message +
                                "\n\n如果提示缺少 WebView2 Runtime，请安装 Microsoft Edge WebView2 Runtime 后重开。\n" +
                                "（也可以继续用「提取 → 翻译 → 回写」）";
            Log("初始化失败：" + ex.Message);
            if (_server is not null) { _server.Dispose(); _server = null; }
        }
    }

    private async Task InjectAsync()
    {
        if (_injected || _dict.Count == 0 || _web is null) return;
        try
        {
            // MV/MZ 的文字画在 canvas 上，需要挂引擎绘制函数；Twine 走 DOM
            var script = RuntimeInjection.BuildScript(_dict, enginePatch: _plan.Mode == RuntimeHostMode.StaticHttp);
            var r = await _web.CoreWebView2.ExecuteScriptAsync(script);
            _injected = true;
            Log("注入完成：" + r);
            await RefreshStatsAsync();
            await AutoTestAsync();
        }
        catch (Exception ex)
        {
            Log("注入失败：" + ex.Message);
        }
    }

    /// <summary>自测钩子：GTBOX_HOSTTEST_SHOT 指定路径时，注入后截图并退出。</summary>
    private async Task AutoTestAsync()
    {
        var shot = Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_SHOT");
        if (string.IsNullOrWhiteSpace(shot) || _web is null) return;
        try
        {
            // 前台化：让 WebView2 真正可见、有焦点（合成输入在后台窗口里可能被忽略）
            Topmost = true;
            Activate();
            _web.Focus();
            await Task.Delay(2500);
            var clickInfo = "";
            if (_plan.Mode == RuntimeHostMode.StaticHttp)
            {
                clickInfo = await ClickTitleCommandAsync();
                Log("交互回归：" + clickInfo);
                await Task.Delay(800);
            }
            else if (_plan.Mode == RuntimeHostMode.WebFile)
            {
                clickInfo = await ClickTwineStartAsync();
                Log("交互回归：" + clickInfo);
                await Task.Delay(800);
            }
            using (var fs = File.Create(shot))
                await _web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
            var log = shot + ".log";
            File.WriteAllText(log, "OK\n" + (clickInfo.Length > 0 ? "交互：" + clickInfo + "\n" : "") +
                                   StatsText.Text + "\n" + LogText.Text, new System.Text.UTF8Encoding(false));
            Log("宿主自测完成：" + shot);
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(shot + ".log", "FAIL " + ex.Message); } catch { }
        }
        finally
        {
            await Dispatcher.InvokeAsync(() =>
            {
                Close();
                System.Windows.Application.Current?.Shutdown();
            });
        }
    }

    private async Task RefreshStatsAsync()
    {
        if (_web is null) return;
        try
        {
            var json = await _web.CoreWebView2.ExecuteScriptAsync("window.__gtboxStats ? window.__gtboxStats() : ''");
            if (!string.IsNullOrWhiteSpace(json) && json != "\"\"")
                StatsText.Text = "统计：" + json.Trim('"').Replace("\\\"", "\"");
        }
        catch { }
    }

    /// <summary>Twine 交互回归：点「I am 18 or older」按钮，断言页面切换（出现新游戏/菜单）。</summary>
    private async Task<string> ClickTwineStartAsync()
    {
        if (_web is null) return "无 WebView2";
        try
        {
            var before = await _web.CoreWebView2.ExecuteScriptAsync("(document.body.innerText||'').slice(0,60)");
            var rect = await _web.CoreWebView2.ExecuteScriptAsync(@"(() => {
  const el = [...document.querySelectorAll('button, a, [role=button]')].find(e => /18 or older|i understand|我18|岁或以上/i.test((e.innerText||'').trim()));
  if (!el) return '';
  const r = el.getBoundingClientRect();
  return Math.round(r.left + r.width / 2) + '|' + Math.round(r.top + r.height / 2);
})()");
            if (string.IsNullOrWhiteSpace(rect) || rect == "\"\"") return "场景=" + before.Trim('"') + "（没找到年龄按钮）";
            var p = rect.Trim('"').Split('|');
            var x = double.Parse(p[0]);
            var y = double.Parse(p[1]);
            foreach (var type in new[] { "mouseMoved", "mousePressed", "mouseReleased" })
            {
                var e = new System.Text.Json.Nodes.JsonObject
                {
                    ["type"] = type, ["x"] = x, ["y"] = y, ["button"] = "left", ["clickCount"] = 1
                };
                await _web.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", e.ToJsonString());
            }
            await Task.Delay(2500);
            var after = await _web.CoreWebView2.ExecuteScriptAsync("(document.body.innerText||'').replace(/\\s+/g,' ').slice(0,120)");
            var text = after.Trim('"');
            var changed = text.Contains("新游戏") || text != before.Trim('"');
            return (changed ? "点击后页面已变化：" : "点击后页面未变化：") + text;
        }
        catch (Exception ex) { return "点击失败：" + ex.Message; }
    }

    /// <summary>MV/MZ 交互回归：点一下标题指令窗口，看场景是否真的从 Scene_Title 切到 Scene_Map。</summary>
    private async Task<string> ClickTitleCommandAsync()
    {
        if (_web is null) return "无 WebView2";
        try
        {
            // 等标题场景真正就绪（命令窗打开且可操作）再动手
            for (var i = 0; i < 20; i++)
            {
                var ready = await _web.CoreWebView2.ExecuteScriptAsync(
                    "(() => { const sc=window.SceneManager&&SceneManager._scene; const w=sc&&sc._commandWindow; return !!(w && (!w.isOpenAndActive || w.isOpenAndActive())); })()");
                if (ready == "true") break;
                await Task.Delay(500);
            }

            // 事件探针：看 CDP 的输入到底有没有到达页面
            await _web.CoreWebView2.ExecuteScriptAsync(@"(() => {
  if (window.__gtboxProbe) return;
  const p = window.__gtboxProbe = { down: 0, up: 0, key: 0, last: null };
  document.addEventListener('mousedown', (e) => { p.down++; p.last = { x: e.clientX, y: e.clientY, target: (e.target && e.target.tagName) || '' }; }, true);
  document.addEventListener('mouseup', () => { p.up++; }, true);
  document.addEventListener('keydown', () => { p.key++; }, true);
})()");

            var before = await _web.CoreWebView2.ExecuteScriptAsync(
                "(window.SceneManager && SceneManager._scene) ? SceneManager._scene.constructor.name : ''");
            before = before.Trim('"');
const string posJs = """
(() => {
  const c = document.querySelector('canvas');
  const sc = window.SceneManager && SceneManager._scene;
  const w = sc && sc._commandWindow;
  if (!c) return '';
  const r = c.getBoundingClientRect();
  let x = r.left + r.width / 2, y = r.top + r.height / 2;
  if (w) {
    const sx = r.width / c.width, sy = r.height / c.height;
    x = r.left + (w.x + w.width / 2) * sx;
    y = r.top + (w.y + w.height / 2) * sy;
  }
  let el = document.elementFromPoint(x, y);
  if (!el || el.tagName !== 'CANVAS') {
    outer: for (let fy = 0.3; fy <= 0.8; fy += 0.1) {
      for (let fx = 0.3; fx <= 0.7; fx += 0.1) {
        const px = r.left + r.width * fx, py = r.top + r.height * fy;
        const e2 = document.elementFromPoint(px, py);
        if (e2 && e2.tagName === 'CANVAS') { x = px; y = py; el = e2; break outer; }
      }
    }
  }
  const hit = (el ? el.tagName + (el.id ? '#' + el.id : '') : 'null').replace(/\|/g, '/');
  return Math.round(x) + '|' + Math.round(y) + '|' + hit + '|' + Math.round(r.width) + 'x' + Math.round(r.height);
})()
""";
            var pos = await _web.CoreWebView2.ExecuteScriptAsync(posJs);
            if (string.IsNullOrWhiteSpace(pos) || pos == "\"\"") return $"场景={before}（没有 canvas/命令窗，跳过点击）";
            var plain = pos.Trim('"');
            var parts = plain.Split('|');
            if (parts.Length < 4) return "场景=" + before + "（坐标解析失败：" + plain + "）";
            var x = double.Parse(parts[0]);
            var y = double.Parse(parts[1]);
            var geo = $"命中={parts[2]} 画布={parts[3]} 坐标=({x:0},{y:0})";

            // 点击（最多 3 轮，每轮 mouseMoved/Pressed/Released）
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                foreach (var type in new[] { "mouseMoved", "mousePressed", "mouseReleased" })
                {
                    var p = new System.Text.Json.Nodes.JsonObject
                    {
                        ["type"] = type, ["x"] = x, ["y"] = y, ["button"] = "left", ["clickCount"] = 1
                    };
                    await _web.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", p.ToJsonString());
                }
                await Task.Delay(800);
                var scene = await _web.CoreWebView2.ExecuteScriptAsync(
                    "(window.SceneManager && SceneManager._scene) ? SceneManager._scene.constructor.name : ''");
                if (scene.Trim('"') != before)
                {
                    var probe = await _web.CoreWebView2.ExecuteScriptAsync("JSON.stringify(window.__gtboxProbe||{})");
                    return $"场景 {before} → {scene.Trim('"')}（CDP 点击第 {attempt} 轮，{geo}，探针 {probe.Trim('"')}）";
                }
            }

            // 回车兜底
            foreach (var type in new[] { "rawKeyDown", "keyDown", "keyUp" })
            {
                var k = new System.Text.Json.Nodes.JsonObject
                {
                    ["type"] = type, ["key"] = "Enter", ["code"] = "Enter",
                    ["windowsVirtualKeyCode"] = 13, ["nativeVirtualKeyCode"] = 13
                };
                await _web.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", k.ToJsonString());
            }
            await Task.Delay(1500);
            var after = await _web.CoreWebView2.ExecuteScriptAsync(
                "(window.SceneManager && SceneManager._scene) ? SceneManager._scene.constructor.name : ''");
            after = after.Trim('"');
            var probe2 = await _web.CoreWebView2.ExecuteScriptAsync("JSON.stringify(window.__gtboxProbe||{})");
            return $"场景 {before} → {after}（鼠标 3 轮 + 回车均未切场景；{geo}；探针 {probe2.Trim('"')}）";
        }
        catch (Exception ex) { return "点击失败：" + ex.Message; }
    }

    private async void OnTranslateToggle(object sender, RoutedEventArgs e)
    {
        if (!_ready || _initFailed || _dict.Count == 0 || _web is null) return;
        var on = TranslateToggle.IsChecked == true;
        try
        {
            await _web.CoreWebView2.ExecuteScriptAsync(
                $"window.__gtboxSetEnabled && window.__gtboxSetEnabled({(on ? "true" : "false")})");
            Log(on ? "翻译：开" : "翻译：关（恢复原文）");
            await RefreshStatsAsync();
        }
        catch (Exception ex) { Log("切换翻译失败：" + ex.Message); }
    }

    private async void OnScreenshot(object sender, RoutedEventArgs e)
    {
        if (_initFailed || _web is null) return;
        try
        {
            var dir = Path.Combine(AppPaths.DataDir, "screenshots");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, $"{_game.Id}-{DateTime.Now:yyyyMMdd-HHmmss}.png");
            using (var fs = File.Create(file))
                await _web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
            Log("截图已保存：" + file);
            MessageBox.Show(this, "已保存：\n" + file, "截图", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { Log("截图失败：" + ex.Message); }
    }

    private async void OnShowStats(object sender, RoutedEventArgs e)
    {
        await RefreshStatsAsync();
        MessageBox.Show(this, StatsText.Text, "运行时统计", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OnOpenGameDir(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Directory.Exists(_game.RootDir))
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_game.RootDir) { UseShellExecute = true });
        }
        catch (Exception ex) { Log("打开目录失败：" + ex.Message); }
    }

    private void OnReload(object sender, RoutedEventArgs e)
    {
        if (_initFailed || _web is null) return;
        _injected = false;
        try { _web.CoreWebView2.Reload(); Log("已请求重新加载"); } catch { }
    }

    private void OnCollapseLeft(object sender, RoutedEventArgs e)
    {
        var hide = LeftColumn.Width.Value > 0;
        LeftColumn.Width = hide ? new GridLength(0) : new GridLength(250);
        LeftPanel.Visibility = hide ? Visibility.Collapsed : Visibility.Visible;
        CollapseLeftButton.Content = hide ? "展开左侧" : "收起左侧";
    }

    private void OnCollapseRight(object sender, RoutedEventArgs e)
    {
        var hide = RightColumn.Width.Value > 0;
        RightColumn.Width = hide ? new GridLength(0) : new GridLength(220);
        RightPanel.Visibility = hide ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        try { _server?.Dispose(); } catch { }
        _server = null;
        try { _web?.Dispose(); } catch { }
        _web = null;
    }
}
