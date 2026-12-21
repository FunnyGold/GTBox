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

    // P1-6 生命周期代次：Start/Stop/Unloaded 都递增 _generation 并取消旧 CTS。
    // 启动期间创建的 WebView/服务先挂在本次 AttemptState 上，只有全部异步初始化完成且代次/窗口仍有效时
    // 才一次提交到实例字段；过期的启动只回收它自己的局部资源，绝不覆盖新代次的字段或 UI。
    private int _generation;
    private CancellationTokenSource? _currentCts;
    private AttemptState? _activeAttempt;
    private volatile bool _isUnloaded;

    /// <summary>一次启动尝试的上下文，绑定代次、CTS、本次创建的 WebView/服务端与词典，供导航和注入回调核对。</summary>
    private sealed class AttemptState
    {
        public int Generation { get; init; }
        public CancellationTokenSource Cts { get; init; } = null!;
        public CancellationToken Token { get; init; }
        public RuntimeHostPlan Plan { get; init; } = null!;
        public RuntimeDictionary Dict { get; init; } = RuntimeDictionary.FromSegments(Array.Empty<Segment>());
        public Microsoft.Web.WebView2.Wpf.WebView2? Web { get; set; }
        public LocalHttpServer? Server { get; set; }
        public bool Injected { get; set; }
        public bool Committed { get; set; }
    }

    public RuntimeHostView()
    {
        InitializeComponent();
        Loaded += (_, _) => _isUnloaded = false;
        Unloaded += (_, _) =>
        {
            // 页签切走/窗口关闭：先标记再 Stop，恢复后的旧初始化也不能继续。
            _isUnloaded = true;
            Stop();
        };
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
        var dict = project is null
            ? RuntimeDictionary.FromSegments(Array.Empty<Segment>())
            : RuntimeDictionary.FromSegments(project.Segments);

        // 顺序很重要：先递增代次并取消旧 CTS（所有旧续体立即过期），再释放旧实例与旧状态。
        // 新启动尚未提交前不改 _web/_server/_plan/_dict/_injected/CurrentGameTitle，避免半初始化状态被新代次看到。
        var attempt = TryBeginStart(plan, dict);
        DisposeCurrentHost();
        ClearRuntimeState();
        LogText.Text = "";
        if (attempt is null) return;

        var token = attempt.Token;
        try
        {
            var total = project?.Segments.Count ?? 0;
            var done = project?.Segments.Count(s => s.HasTranslation) ?? 0;
            InfoText.Text = $"引擎：{game.EngineName}\n已译：{done}/{total}\n目录：{game.RootDir}\n{plan.Reason}";
            StatsText.Text = dict.Count == 0 ? "没有可用的译文（先提取/翻译）" : $"词典：{dict.Count:N0} 条";
            TranslateToggle.IsEnabled = dict.Count > 0;

            // 本次尝试的局部实例：成功提交前不破坏共享字段，过期时只需释放这里的资源。
            var web = new Microsoft.Web.WebView2.Wpf.WebView2();
            attempt.Web = web;
            WebHost.Children.Add(web);

            if (plan.Mode == RuntimeHostMode.StaticHttp)
            {
                var server = LocalHttpServer.StartForGame(plan.ServeRoot!, game.Id);
                attempt.Server = server;
                try
                {
                    server.SetSaveSnapshotProvider(() => MvSaveBridge.BuildSnapshotPayload(plan.ServeRoot!));
                    if (string.Equals(game.EngineId, "mz", StringComparison.OrdinalIgnoreCase))
                    {
                        var patched = MvSaveBridge.BuildPatchedManagersJs(plan.ServeRoot!);
                        if (patched is not null) server.AddVirtualFile("/js/rmmz_managers.js", patched);
                    }
                }
                catch (Exception ex) { Log("存档快照服务挂接失败（继续运行）：" + ex.Message); }
            }
            if (!IsAttemptFresh(attempt)) return;

            var udf = Path.Combine(AppPaths.DataDir, "webview2", game.Id);
            Directory.CreateDirectory(udf);
            var env = await CoreWebView2Environment.CreateAsync(null, udf);
            if (!IsAttemptCurrent(attempt)) return;
            await web.EnsureCoreWebView2Async(env);
            if (!IsAttemptCurrent(attempt)) return;

            var core = web.CoreWebView2;
            if (plan.Mode == RuntimeHostMode.StaticHttp && !string.IsNullOrWhiteSpace(plan.ServeRoot))
            {
                var bridgeRoot = plan.ServeRoot!;
                try
                {
                    // 每次 Start 都可能是新 WebView/CoreWebView2：为本次实例重新挂脚本与事件。
                    await core.AddScriptToExecuteOnDocumentCreatedAsync(MvSaveBridge.BuildDocumentScript(bridgeRoot));
                    if (!IsAttemptCurrent(attempt)) return;
                    core.WebMessageReceived += (_, e) =>
                    {
                        try
                        {
                            if (!attempt.Committed || !IsAttemptCurrent(attempt)) return;
                            var reply = MvSaveBridge.HandleBridgeMessage(e.WebMessageAsJson, bridgeRoot, msg => Log(msg));
                            if (reply is not null && attempt.Committed && IsAttemptCurrent(attempt)) core.PostWebMessageAsJson(reply);
                        }
                        catch (Exception ex)
                        {
                            if (attempt.Committed && IsAttemptCurrent(attempt)) Log("处理存档桥消息失败：" + ex.Message);
                        }
                    };
                    Log("MV 存档桥已挂接：本地 save\\*.rpgsave ↔ WebView2 localStorage");
                }
                catch (Exception) when (!IsAttemptCurrent(attempt)) { return; }
                catch (Exception ex) { Log("MV 存档桥挂接失败（继续运行）：" + ex.Message); }
            }
            if (plan.Mode == RuntimeHostMode.StaticHttp && !string.IsNullOrWhiteSpace(plan.ServeRoot))
            {
                var nwShim = MvMzInjector.BuildWebViewNwProcessShim(plan.ServeRoot!);
                if (nwShim is not null)
                {
                    try
                    {
                        await core.AddScriptToExecuteOnDocumentCreatedAsync(nwShim);
                        if (!IsAttemptCurrent(attempt)) return;
                        Log("MZ NW 兼容垫片已挂接：process.env（不伪造 require/greenworks）");
                    }
                    catch (Exception) when (!IsAttemptCurrent(attempt)) { return; }
                    catch (Exception ex) { Log("MZ NW 兼容垫片挂接失败（继续运行）：" + ex.Message); }
                }
            }
            if (plan.Mode == RuntimeHostMode.StaticHttp &&
                string.Equals(game.EngineId, "mz", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    await core.AddScriptToExecuteOnDocumentCreatedAsync(MvMzInjector.WebViewMzStretchShim);
                    if (!IsAttemptCurrent(attempt)) return;
                    Log("MZ 自适应缩放垫片已挂接：宿主视口内等比 fit");
                }
                catch (Exception) when (!IsAttemptCurrent(attempt)) { return; }
                catch (Exception ex) { Log("MZ 自适应缩放垫片挂接失败（继续运行）：" + ex.Message); }
            }
            if (!IsAttemptCurrent(attempt)) return;

            Log("WebView2 " + env.BrowserVersionString);
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.NavigationCompleted += async (_, e) =>
            {
                try
                {
                    if (!attempt.Committed || !IsAttemptCurrent(attempt)) return;
                    Log("导航完成 success=" + e.IsSuccess);
                    if (!e.IsSuccess) return;
                    FocusGameWebView(attempt);
                    await Task.Delay(1200, attempt.Token);
                    if (!attempt.Committed || !IsAttemptCurrent(attempt)) return;
                    await InjectAsync(attempt);
                }
                catch (OperationCanceledException) when (attempt.Token.IsCancellationRequested) { }
                catch (Exception) when (!IsAttemptCurrent(attempt)) { }
                catch (Exception ex)
                {
                    if (attempt.Committed && IsAttemptCurrent(attempt)) Log("注入失败：" + ex.Message);
                }
            };

            var url = plan.Mode == RuntimeHostMode.StaticHttp ? attempt.Server!.Url : plan.Url!;
            Log("加载 " + url);
            // 最后一次核对后才导航并提交；提交段没有 await，不会把半初始化状态暴露给新代次。
            if (!IsAttemptCurrent(attempt)) return;
            core.Navigate(url);
            _activeAttempt = attempt;
            _web = web;
            _server = attempt.Server;
            _plan = plan;
            _dict = dict;
            _injected = false;
            CurrentGameTitle = game.DisplayTitle;
            IsRunning = true;
            attempt.Committed = true;
            Dispatcher.BeginInvoke(new Action(() => FocusGameWebView(attempt)), System.Windows.Threading.DispatcherPriority.Input);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // 被 Stop/新 Start/Unloaded 取消：静默回收，不写日志或 UI。
        }
        catch (Exception) when (!IsAttemptCurrent(attempt))
        {
            // 过期的 WebView2 初始化/释放异常一律吞掉；局部资源由 finally 回收。
        }
        catch (Exception ex)
        {
            Log("启动失败：" + ex.Message);
            StatsText.Text = FallbackTextFor(ex.Message);
        }
        finally
        {
            if (!attempt.Committed)
            {
                // 过期/失败/取消：只释放本次局部资源；仅当它仍是当前 CTS 时才摘除并取消，绝不碰新代次的 CTS。
                DisposeAttemptResources(attempt);
                if (ReferenceEquals(Interlocked.CompareExchange(ref _currentCts, null, attempt.Cts), attempt.Cts))
                {
                    try { attempt.Cts.Cancel(); } catch { }
                    try { attempt.Cts.Dispose(); } catch { }
                }
            }
        }
    }

    private async Task InjectAsync(AttemptState attempt)
    {
        if (attempt.Web is null || attempt.Injected) return;
        if (!attempt.Committed || !IsAttemptCurrent(attempt)) return;
        if (attempt.Dict.Count == 0) { Log("没有译文，跳过注入"); return; }
        try
        {
            var core = attempt.Web.CoreWebView2;
            await core.ExecuteScriptAsync("window.__gtboxDictData = {}; window.__gtboxRawData = {};");
            if (!attempt.Committed || !IsAttemptCurrent(attempt)) return;
            await SendChunksAsync(attempt, core, "window.__gtboxDictData", attempt.Dict.Entries);
            if (!attempt.Committed || !IsAttemptCurrent(attempt)) return;
            await SendChunksAsync(attempt, core, "window.__gtboxRawData", attempt.Dict.RawEntries);
            if (!attempt.Committed || !IsAttemptCurrent(attempt)) return;
            var script = RuntimeInjection.BuildScript("window.__gtboxDictData", "window.__gtboxRawData",
                enginePatch: attempt.Plan.Mode == RuntimeHostMode.StaticHttp);
            var r = await core.ExecuteScriptAsync(script);
            if (!attempt.Committed || !IsAttemptCurrent(attempt)) return;
            attempt.Injected = true;
            _injected = true;
            Log("注入完成：" + r);
            await RefreshStatsAsync(attempt);
        }
        catch (OperationCanceledException) when (attempt.Token.IsCancellationRequested) { }
        catch (Exception) when (!IsAttemptCurrent(attempt)) { }
        catch (Exception ex)
        {
            if (attempt.Committed && IsAttemptCurrent(attempt)) Log("注入失败：" + ex.Message);
        }
    }

    /// <summary>RMMZ 只在 document.hasFocus() 为真时更新场景；启动完成后把键盘焦点交还游戏画面。</summary>
    private void FocusGameWebView(AttemptState attempt)
    {
        var web = attempt.Web;
        if (web?.CoreWebView2 is null || !attempt.Committed || !IsAttemptCurrent(attempt)) return;
        try
        {
            if (Window.GetWindow(this) is { IsActive: true }) web.Focus();
        }
        catch { }
    }

    private async Task SendChunksAsync(AttemptState attempt, CoreWebView2 core, string name, IReadOnlyDictionary<string, string> map)
    {
        if (attempt.Web is null || map.Count == 0) return;
        var buffer = new Dictionary<string, string>(1500, StringComparer.Ordinal);
        foreach (var kv in map)
        {
            buffer[kv.Key] = kv.Value;
            if (buffer.Count < 1500) continue;
            if (!attempt.Committed || !IsAttemptCurrent(attempt)) return;
            await FlushAsync(core, name, buffer);
            if (!attempt.Committed || !IsAttemptCurrent(attempt)) return;
            buffer.Clear();
        }
        if (buffer.Count > 0)
        {
            if (!attempt.Committed || !IsAttemptCurrent(attempt)) return;
            await FlushAsync(core, name, buffer);
        }
    }

    private static async Task FlushAsync(CoreWebView2 core, string name, Dictionary<string, string> buffer)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(buffer, new System.Text.Json.JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
        await core.ExecuteScriptAsync($"Object.assign({name}, {json});");
    }

    private async Task RefreshStatsAsync(AttemptState attempt)
    {
        if (attempt.Web is null) return;
        try
        {
            if (!attempt.Committed || !IsAttemptCurrent(attempt)) return;
            var json = await attempt.Web.CoreWebView2.ExecuteScriptAsync("window.__gtboxStats ? window.__gtboxStats() : ''");
            if (!attempt.Committed || !IsAttemptCurrent(attempt)) return;
            if (!string.IsNullOrWhiteSpace(json) && json != "\"\"")
                StatsText.Text = json.Trim('"').Replace("\\\"", "\"").Length > 80
                    ? json.Trim('"').Replace("\\\"", "\"")[..80] + "…"
                    : json.Trim('"').Replace("\\\"", "\"");
        }
        catch { }
    }

    private async void OnTranslateToggle(object sender, RoutedEventArgs e)
    {
        var attempt = _activeAttempt;
        if (attempt?.Web is null || attempt.Dict.Count == 0 || !IsAttemptCurrent(attempt)) return;
        try
        {
            var on = TranslateToggle.IsChecked == true;
            await attempt.Web.CoreWebView2.ExecuteScriptAsync($"window.__gtboxSetEnabled && window.__gtboxSetEnabled({(on ? "true" : "false")})");
            if (!ReferenceEquals(_activeAttempt, attempt) || !IsAttemptCurrent(attempt)) return;
            Log(on ? "翻译：开" : "翻译：关（恢复原文）");
            await RefreshStatsAsync(attempt);
        }
        catch (Exception ex)
        {
            if (ReferenceEquals(_activeAttempt, attempt) && IsAttemptCurrent(attempt)) Log("切换失败：" + ex.Message);
        }
    }

    private async void OnScreenshot(object sender, RoutedEventArgs e)
    {
        var attempt = _activeAttempt;
        var web = attempt?.Web;
        if (attempt is null || web is null) return;
        try
        {
            var dir = Path.Combine(AppPaths.DataDir, "screenshots");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, $"inline-{DateTime.Now:yyyyMMdd-HHmmss}.png");
            using (var fs = File.Create(file))
                await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
            if (!ReferenceEquals(_activeAttempt, attempt) || !IsAttemptCurrent(attempt)) return;
            Log("截图已保存：" + file);
            ThemedDialog.Info(Window.GetWindow(this), "已保存：\n" + file, "截图");
        }
        catch (Exception ex)
        {
            if (ReferenceEquals(_activeAttempt, attempt) && IsAttemptCurrent(attempt)) Log("截图失败：" + ex.Message);
        }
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

    /// <summary>递增代次并取消/释放旧 CTS；只把旧 CTS 从字段摘走，不触碰新代次资源。</summary>
    private int InvalidateCurrent()
    {
        var generation = Interlocked.Increment(ref _generation);
        var oldCts = Interlocked.Exchange(ref _currentCts, null);
        if (oldCts is not null)
        {
            try { oldCts.Cancel(); } catch { }
            try { oldCts.Dispose(); } catch { }
        }
        return generation;
    }

    /// <summary>为本次 Start 分配新的代次和 CTS；若期间已被 Stop/新 Start 抢先则返回 null。</summary>
    private AttemptState? TryBeginStart(RuntimeHostPlan plan, RuntimeDictionary dict)
    {
        var generation = InvalidateCurrent();
        var cts = new CancellationTokenSource();
        // 先取 token 值；若并发 Stop 在 CAS 后立刻释放 CTS，已取出的 token 仍可安全读取取消状态。
        var token = cts.Token;
        if (Interlocked.CompareExchange(ref _currentCts, cts, null) is not null ||
            generation != Volatile.Read(ref _generation))
        {
            // 并发的 Stop/Start 抢先：不认领当前代次，释放刚创建的 CTS。
            Interlocked.CompareExchange(ref _currentCts, null, cts);
            try { cts.Dispose(); } catch { }
            return null;
        }
        return new AttemptState { Generation = generation, Cts = cts, Token = token, Plan = plan, Dict = dict };
    }

    /// <summary>代次/CTS 未过期且控件未卸载、Dispatcher 未关闭；用于首个 await 前的快速核对。</summary>
    private bool IsAttemptFresh(AttemptState attempt)
    {
        if (attempt.Generation != Volatile.Read(ref _generation)) return false;
        if (attempt.Token.IsCancellationRequested || _isUnloaded) return false;
        return !Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished;
    }

    /// <summary>代次/CTS 未过期且控件仍挂在存活窗口上；每次 await 返回后都要过这一关才可继续或写 UI。</summary>
    private bool IsAttemptCurrent(AttemptState attempt)
    {
        if (!IsAttemptFresh(attempt)) return false;
        return IsLoaded && PresentationSource.FromVisual(this) is not null;
    }

    /// <summary>只释放一次过期/失败尝试自己的局部资源；绝不清空可能已属于新代次的 WebHost.Children。</summary>
    private void DisposeAttemptResources(AttemptState attempt)
    {
        var server = attempt.Server;
        attempt.Server = null;
        try { server?.Dispose(); } catch { }

        var web = attempt.Web;
        attempt.Web = null;
        if (web is not null)
        {
            try { web.CoreWebView2?.Navigate("about:blank"); } catch { }
            try { web.Dispose(); } catch { }
            try
            {
                if (WebHost.Children.Contains(web)) WebHost.Children.Remove(web);
            }
            catch { }
        }
    }

    /// <summary>释放当前字段上的旧服务端/WebView（Stop 与 Start 重建共用）。</summary>
    private void DisposeCurrentHost()
    {
        IsRunning = false;

        var server = _server;
        _server = null;
        try { server?.Dispose(); } catch { }

        var web = _web;
        _web = null;
        if (web is not null)
        {
            try { web.CoreWebView2?.Navigate("about:blank"); } catch { }
            try { web.Dispose(); } catch { }
        }
        try { WebHost.Children.Clear(); } catch { }
    }

    /// <summary>清理旧运行会话的字段；不触碰 UI 文案（失败时仍保留错误提示）。</summary>
    private void ClearRuntimeState()
    {
        _activeAttempt = null;
        _plan = null;
        _dict = RuntimeDictionary.FromSegments(Array.Empty<Segment>());
        _injected = false;
        CurrentGameTitle = "";
    }

    /// <summary>停止并释放（切走页签/关闭时调用）。</summary>
    public void Stop()
    {
        // 先作废旧代次并取消 CTS，再释放旧服务端/WebView；正在 await 的旧 Start 恢复后自然作废。
        InvalidateCurrent();
        DisposeCurrentHost();
        ClearRuntimeState();
        LogText.Text = "";
    }
}
