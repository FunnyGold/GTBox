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
            await Task.Delay(2500);
            using (var fs = File.Create(shot))
                await _web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
            var log = shot + ".log";
            File.WriteAllText(log, "OK\n" + StatsText.Text + "\n" + LogText.Text, new System.Text.UTF8Encoding(false));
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
