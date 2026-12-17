using System.IO;
using System.Windows;
using System.Windows.Controls;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Runtime;
using GTBox.Core.Translation;
using Microsoft.Web.WebView2.Core;

namespace GTBox.App;

/// <summary>「运行」页签里的三栏宿主（与独立窗口同一套能力：左信息/日志、中游戏、右工具栏）。</summary>
public partial class RuntimeHostView : UserControl
{
    private Microsoft.Web.WebView2.Wpf.WebView2? _web;
    private LocalHttpServer? _server;
    private RuntimeDictionary _dict = RuntimeDictionary.FromSegments(Array.Empty<Segment>());
    private RuntimeHostPlan? _plan;
    private bool _injected;

    public RuntimeHostView()
    {
        InitializeComponent();
        _web = new Microsoft.Web.WebView2.Wpf.WebView2();
        WebHost.Children.Add(_web);
    }

    public bool IsRunning { get; private set; }

    public string CurrentGameTitle { get; private set; } = "";

    private void Log(string msg)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {msg}\n";
        LogText.Text += line;
        if (LogText.Text.Length > 12000) LogText.Text = LogText.Text[^12000..];
    }

    /// <summary>在页签里启动/切换游戏。</summary>
    public async Task StartAsync(GameEntry game, TranslationProject? project, RuntimeHostPlan plan)
    {
        Stop();
        CurrentGameTitle = game.DisplayTitle;
        _plan = plan;
        _dict = project is null
            ? RuntimeDictionary.FromSegments(Array.Empty<Segment>())
            : RuntimeDictionary.FromSegments(project.Segments);
        var total = project?.Segments.Count ?? 0;
        var done = project?.Segments.Count(s => s.HasTranslation) ?? 0;
        InfoText.Text = $"引擎：{game.EngineName}\n已译：{done}/{total}\n目录：{game.RootDir}\n{plan.Reason}";
        StatsText.Text = _dict.Count == 0 ? "没有可用的译文（先提取/翻译）" : $"词典：{_dict.Count:N0} 条";
        TranslateToggle.IsEnabled = _dict.Count > 0;
        _injected = false;

        if (_web is null) { _web = new Microsoft.Web.WebView2.Wpf.WebView2(); WebHost.Children.Add(_web); }
        try
        {
            if (plan.Mode == RuntimeHostMode.StaticHttp)
            {
                _server = LocalHttpServer.StartForGame(plan.ServeRoot!, game.Id);
                try
                {
                    _server.SetSaveSnapshotProvider(() => MvSaveBridge.BuildSnapshotPayload(plan.ServeRoot!));
                    if (string.Equals(game.EngineId, "mz", StringComparison.OrdinalIgnoreCase))
                    {
                        var patched = MvSaveBridge.BuildPatchedManagersJs(plan.ServeRoot!);
                        if (patched is not null) _server.AddVirtualFile("/js/rmmz_managers.js", patched);
                    }
                }
                catch (Exception ex) { Log("存档快照服务挂接失败（继续运行）：" + ex.Message); }
            }
            var udf = Path.Combine(AppPaths.DataDir, "webview2", game.Id);
            Directory.CreateDirectory(udf);
            var env = await CoreWebView2Environment.CreateAsync(null, udf);
            await _web.EnsureCoreWebView2Async(env);
            if (plan.Mode == RuntimeHostMode.StaticHttp && !string.IsNullOrWhiteSpace(plan.ServeRoot))
            {
                try
                {
                    // 每次 Start 都可能是 Stop 后新建的 WebView/CoreWebView2：必须为本次实例重新挂脚本与事件。
                    var core = _web.CoreWebView2;
                    var bridgeRoot = plan.ServeRoot!;
                    await core.AddScriptToExecuteOnDocumentCreatedAsync(MvSaveBridge.BuildDocumentScript(bridgeRoot));
                    core.WebMessageReceived += (_, e) =>
                    {
                        try
                        {
                            var reply = MvSaveBridge.HandleBridgeMessage(e.WebMessageAsJson, bridgeRoot, msg => Log(msg));
                            if (reply is not null) core.PostWebMessageAsJson(reply);
                        }
                        catch (Exception ex) { Log("处理存档桥消息失败：" + ex.Message); }
                    };
                    Log("MV 存档桥已挂接：本地 save\\*.rpgsave ↔ WebView2 localStorage");
                }
                catch (Exception ex) { Log("MV 存档桥挂接失败（继续运行）：" + ex.Message); }
            }
            Log("WebView2 " + env.BrowserVersionString);
            _web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            _web.CoreWebView2.NavigationCompleted += async (_, e) =>
            {
                Log("导航完成 success=" + e.IsSuccess);
                if (!e.IsSuccess) return;
                await Task.Delay(1200);
                await InjectAsync();
            };
            var url = plan.Mode == RuntimeHostMode.StaticHttp ? _server!.Url : plan.Url!;
            Log("加载 " + url);
            _web.CoreWebView2.Navigate(url);
            IsRunning = true;
        }
        catch (Exception ex)
        {
            Log("启动失败：" + ex.Message);
            StatsText.Text = FallbackTextFor(ex.Message);
            try { _server?.Dispose(); } catch { }
            _server = null;
        }
    }

    private async Task InjectAsync()
    {
        if (_injected || _web is null || _plan is null) return;
        if (_dict.Count == 0) { Log("没有译文，跳过注入"); return; }
        try
        {
            await _web.CoreWebView2.ExecuteScriptAsync("window.__gtboxDictData = {}; window.__gtboxRawData = {};");
            await SendChunksAsync("window.__gtboxDictData", _dict.Entries);
            await SendChunksAsync("window.__gtboxRawData", _dict.RawEntries);
            var script = RuntimeInjection.BuildScript("window.__gtboxDictData", "window.__gtboxRawData",
                enginePatch: _plan.Mode == RuntimeHostMode.StaticHttp);
            var r = await _web.CoreWebView2.ExecuteScriptAsync(script);
            _injected = true;
            Log("注入完成：" + r);
            await RefreshStatsAsync();
        }
        catch (Exception ex) { Log("注入失败：" + ex.Message); }
    }

    private async Task SendChunksAsync(string name, IReadOnlyDictionary<string, string> map)
    {
        if (_web is null || map.Count == 0) return;
        var buffer = new Dictionary<string, string>(1500, StringComparer.Ordinal);
        foreach (var kv in map)
        {
            buffer[kv.Key] = kv.Value;
            if (buffer.Count < 1500) continue;
            await FlushAsync(name, buffer);
            buffer.Clear();
        }
        if (buffer.Count > 0) await FlushAsync(name, buffer);
    }

    private async Task FlushAsync(string name, Dictionary<string, string> buffer)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(buffer, new System.Text.Json.JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
        await _web!.CoreWebView2.ExecuteScriptAsync($"Object.assign({name}, {json});");
    }

    private async Task RefreshStatsAsync()
    {
        if (_web is null) return;
        try
        {
            var json = await _web.CoreWebView2.ExecuteScriptAsync("window.__gtboxStats ? window.__gtboxStats() : ''");
            if (!string.IsNullOrWhiteSpace(json) && json != "\"\"")
                StatsText.Text = json.Trim('"').Replace("\\\"", "\"").Length > 80
                    ? json.Trim('"').Replace("\\\"", "\"")[..80] + "…"
                    : json.Trim('"').Replace("\\\"", "\"");
        }
        catch { }
    }

    private async void OnTranslateToggle(object sender, RoutedEventArgs e)
    {
        if (_web is null || _dict.Count == 0) return;
        try
        {
            var on = TranslateToggle.IsChecked == true;
            await _web.CoreWebView2.ExecuteScriptAsync($"window.__gtboxSetEnabled && window.__gtboxSetEnabled({(on ? "true" : "false")})");
            Log(on ? "翻译：开" : "翻译：关（恢复原文）");
            await RefreshStatsAsync();
        }
        catch (Exception ex) { Log("切换失败：" + ex.Message); }
    }

    private async void OnScreenshot(object sender, RoutedEventArgs e)
    {
        if (_web is null) return;
        try
        {
            var dir = Path.Combine(AppPaths.DataDir, "screenshots");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, $"inline-{DateTime.Now:yyyyMMdd-HHmmss}.png");
            using (var fs = File.Create(file))
                await _web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
            Log("截图已保存：" + file);
            ThemedDialog.Info(Window.GetWindow(this), "已保存：\n" + file, "截图");
        }
        catch (Exception ex) { Log("截图失败：" + ex.Message); }
    }

    /// <summary>折叠切换后的右栏宽度（0=收起，170=展开）；抽出来便于自测。</summary>
    internal static double ToggleRightWidth(double current) => current > 0 ? 0 : 170;

    /// <summary>左栏折叠：收起时保留 34px 的展开条，展开时 220px。</summary>
    internal static double ToggleLeftWidth(double current) => current > 60 ? 34 : 220;

    private void OnCollapseLeft(object sender, RoutedEventArgs e)
    {
        LeftColumn.Width = new GridLength(ToggleLeftWidth(LeftColumn.Width.Value));
        LeftPanel.Visibility = Visibility.Collapsed;
        CollapsedLeftBar.Visibility = Visibility.Visible;
    }

    private void OnExpandLeft(object sender, RoutedEventArgs e)
    {
        LeftColumn.Width = new GridLength(ToggleLeftWidth(LeftColumn.Width.Value));
        LeftPanel.Visibility = Visibility.Visible;
        CollapsedLeftBar.Visibility = Visibility.Collapsed;
    }

    /// <summary>WebView2 不可用时的回退文案。</summary>
    internal static string FallbackTextFor(string message) =>
        "WebView2 不可用：" + message + "\n（仍可用「提取 → 翻译 → 回写」）";

    private void OnCollapseRight(object sender, RoutedEventArgs e)
    {
        var width = ToggleRightWidth(RightColumn.Width.Value);
        RightColumn.Width = new GridLength(width);
        RightPanel.Visibility = width > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>停止并释放（切走页签/关闭时调用）。</summary>
    public void Stop()
    {
        IsRunning = false;
        try { _server?.Dispose(); } catch { }
        _server = null;
        try
        {
            if (_web is not null)
            {
                _web.CoreWebView2?.Navigate("about:blank");
                _web.Dispose();
                _web = null;
            }
        }
        catch { }
        WebHost.Children.Clear();
        LogText.Text = "";
    }
}
