using System.Globalization;
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Runtime;
using GTBox.Core.Storage;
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
    /// <summary>P0-3：注入生命周期。只有收到 __gtboxStats 真实回执（installed=true）后才进入 Installed。</summary>
    private enum InjectionState { Pending, Injecting, Installed, Failed, Skipped }
    private bool _injected;
    private InjectionState _injectState = InjectionState.Pending;
    private bool _injecting;
    private int _injectGeneration;
    private long _injectMetricStartedAt;
    private bool _injectMetricRecorded;
    private string _injectError = "";
    private string _cheatError = "";
    private bool _translateOn = true;
    private bool _suppressTranslateToggle;
    private RuntimeInjectionStats? _stats;
    private bool _initFailed;
    private bool _ready;
    private ConstructivistHostOverlayWindow? _overlay;
    private bool _hostClosed;
    private string _lastError = "";
    private RuntimeMapSnapshot? _mapSnapshot;
    private bool _mapBusy;
    private bool _gameSpeedReplayAttempted;
    private System.Windows.Threading.DispatcherTimer? _mapTimer;
    private readonly string[] _boundaryHints;
    // H2 实时补译接线（默认关闭）：仅主入口传入访问句柄；Program.cs 自测路径保持 null → 零行为变化。
    private readonly RealtimeFallbackHostAccess? _realtimeFallback;
    private H2RealtimeHostSession? _h2Session;
    private bool _h2Installed;
    private string _h2State = "off";

    /// <summary>当前打开着的独立宿主窗口（同一游戏只允许一个，避免多开抢注入）。</summary>
    public static readonly List<RuntimeHostWindow> OpenWindows = new();

    public GameEntry Game => _game;

    /// <summary>H2 实时补译当前宿主状态：off/disabled/active/waiting-engine/detached。不含 token。</summary>
    public string RealtimeFallbackHostState => _h2State;

    public RuntimeHostWindow(GameEntry game, TranslationProject? project, RuntimeHostPlan plan,
        RealtimeFallbackHostAccess? realtimeFallback = null)
    {
        InitializeComponent();
        HostWindowChrome.Attach(this);
        Title = "GTBox · " + game.DisplayTitle;
        _game = game;
        _plan = plan;
        _realtimeFallback = realtimeFallback;
        _dict = project is null
            ? RuntimeDictionary.FromSegments(Array.Empty<Segment>())
            : RuntimeDictionary.FromSegments(project.Segments);
        string[] boundaryHints;
        try { boundaryHints = EngineBoundaryPreflight.Build(game, project).ToArray(); }
        catch { boundaryHints = Array.Empty<string>(); }
        _boundaryHints = boundaryHints;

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
        OpenWindows.Add(this);
        Closed += (_, _) => OpenWindows.Remove(this);
        Loaded += async (_, _) => await InitAsync();
        Loaded += (_, _) => Dispatcher.BeginInvoke(new Action(EnsureOverlay),
            System.Windows.Threading.DispatcherPriority.Loaded);
        Closed += (_, _) => { _hostClosed = true; try { _overlay?.Close(); } catch { } };
        Closed += (_, _) => { try { _mapTimer?.Stop(); } catch { } };
        // 与原生嵌入宿主一致：宿主关闭后（标题栏关闭/覆盖层「关闭宿主」）把主界面还原并带回前台。
        Closed += (_, _) => NativeHostWindow.ReturnShellToFront(this);
    }

    private void Trace(string msg)
    {
        try
        {
            var shot = Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_SHOT");
            if (!string.IsNullOrWhiteSpace(shot))
                File.AppendAllText(shot + ".live",
                    "[" + DateTime.Now.ToString("HH:mm:ss.fff") + "] " + msg + Environment.NewLine);
        }
        catch { }
    }

    private void Log(string msg)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {msg}\n";
        LogText.Text += line;
        if (LogText.Text.Length > 20000) LogText.Text = LogText.Text[^20000..];
        if (msg.Contains("失败") || msg.Contains("错误") || msg.Contains("异常") || msg.Contains("超时"))
            _lastError = line.Trim();
    }

    private void Notify(string msg, bool error = false)
    {
        if (_overlay is { IsPanelOpen: true }) _overlay.ShowToast(msg, error);
        else if (error) ThemedDialog.Error(this, msg);
        else ThemedDialog.Info(this, msg);
    }

    private void EnsureOverlay()
    {
        if (_overlay is not null) return;
        try
        {
            var isMvMzHost = (string.Equals(_game.EngineId, "mv", StringComparison.OrdinalIgnoreCase)
                              || string.Equals(_game.EngineId, "mz", StringComparison.OrdinalIgnoreCase))
                             && _plan.Mode == RuntimeHostMode.StaticHttp;
            // 地图页只在真正提供实时地图的宿主（MV/MZ，或回归用合成地图）出现；Twine/其它运行时宿主不再显示永远等待的地图页。
            var hasOverlayMap = isMvMzHost || Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_FAKE_MAP") == "1";
            _overlay = new ConstructivistHostOverlayWindow(
                this, WebHost, _game.Id, _game.DisplayTitle, $"运行时宿主 · {_game.EngineName} · {ModeText.Text}",
                BuildOverlayActions, OverlaySummary, OverlayDetails, () => LogText.Text,
                OverlayDiagnostics, OverlayCheatText, hasOverlayMap ? () => _mapSnapshot : null, TeleportMapAsync,
                isMvMzHost ? (Func<string, Task<(bool ok, string msg)>>)ExecuteModifierAsync : null,
                isMvMzHost ? (Func<Task<RuntimeModifierState?>>)ReadModifierStateAsync : null);
            // 悬浮球只是辅助窗口：不能抢走游戏 WebView 的前台焦点，否则 RMMZ 会因 isGameActive()=false 停更场景。
            _overlay.ShowActivated = false;
            _overlay.Show();
            _overlay.FollowHost();
            var created = _overlay;
            created.Closed += (_, _) =>
            {
                if (!ReferenceEquals(_overlay, created)) return;
                _overlay = null;
                if (_hostClosed || !IsLoaded || !IsVisible) return;
                try { Dispatcher.BeginInvoke(new Action(EnsureOverlay), System.Windows.Threading.DispatcherPriority.Background); } catch { }
            };
        }
        catch (Exception ex) { Log("悬浮面板创建失败：" + ex.Message); }
    }

    /// <summary>RMMZ 只在 document.hasFocus() 为真时更新场景；初始化/导航后把键盘焦点交还游戏画面。</summary>
    private void FocusGameWebView(bool activateHost)
    {
        var web = _web;
        if (web?.CoreWebView2 is null || _hostClosed) return;
        try
        {
            if (activateHost && !IsActive) Activate();
            if (IsActive) web.Focus();
        }
        catch (Exception ex) { Trace("聚焦游戏画面失败：" + ex.Message); }
    }

    private string OverlaySummary()
    {
        if (_initFailed) return "初始化失败";
        if (!_ready) return "正在加载…";
        switch (_injectState)
        {
            case InjectionState.Injecting:
                return "正在注入…";
            case InjectionState.Failed:
                return string.IsNullOrWhiteSpace(_injectError)
                    ? "注入失败（可重新加载页面或重新注入后重试）"
                    : "注入失败：" + ShortText(_injectError, 80);
            case InjectionState.Skipped:
                return "未注入：没有可用译文";
            case InjectionState.Installed:
                if (_dict.Count == 0)
                    return CheatInstalled ? "已注入 · 无可用译文（作弊已就绪）" : "已注入 · 无可用译文";
                if (!_translateOn) return "已注入 · 翻译已关闭（显示原文）";
                if (IsEnginePatchHost && _stats is { Installed: true } st && !(st.WindowBasePatched && st.BitmapPatched))
                    return "已注入 · 文本翻译中，引擎文字补丁等待挂载";
                return "已注入 · 运行时翻译中";
            default:
                return "加载中…";
        }
    }

    private string OverlayDetails()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"引擎：{_game.EngineName}（{_game.EngineId}）");
        sb.AppendLine($"宿主：运行时宿主 · {ModeText.Text}");
        sb.AppendLine($"状态：{OverlaySummary()}");
        sb.AppendLine("最后错误：" + (_lastError.Length > 0 ? _lastError : "无"));
        // P0-3：能力只按真实回执/真实地图快照展示，不再按引擎名硬编码 ✓。
        sb.AppendLine($"能力：运行 {(_ready && !_initFailed ? "✓" : "✗")} · 翻译 {DescribeTranslationCapability()} · 作弊 {DescribeCheatCapability()} · 实时地图 {DescribeMapCapability()}");
        foreach (var hint in _boundaryHints)
            sb.AppendLine("边界提示：" + hint);
        var translateState = _dict.Count == 0
            ? "无可用译文"
            : (_injectState != InjectionState.Installed ? "未生效" : (_translateOn ? "开" : "关"));
        sb.AppendLine($"词典：{_dict.Count:N0} 条 · 运行时翻译：{translateState}");
        if (!string.IsNullOrWhiteSpace(StatsText.Text)) sb.AppendLine(StatsText.Text);
        sb.AppendLine($"目录：{_game.RootDir}");
        return sb.ToString().TrimEnd();
    }

    /// <summary>MV/MZ 且走静态服务时才请求引擎补丁/作弊/地图；这只是“预期能力”，是否生效仍看回执。</summary>
    private bool IsEnginePatchHost =>
        (string.Equals(_game.EngineId, "mv", StringComparison.OrdinalIgnoreCase)
         || string.Equals(_game.EngineId, "mz", StringComparison.OrdinalIgnoreCase))
        && _plan.Mode == RuntimeHostMode.StaticHttp;

    private bool CheatInstalled =>
        _injectState == InjectionState.Installed && _stats is { Installed: true, CheatInstalled: true };

    private static string ShortText(string? text, int max)
    {
        var one = (text ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        return one.Length <= max ? one : one[..max] + "…";
    }

    private string DescribeTranslationCapability()
    {
        if (_injectState != InjectionState.Installed || _stats is not { Installed: true } st) return "✗ 未注入";
        if (_dict.Count == 0) return "— 无可用译文";
        if (IsEnginePatchHost)
        {
            if (!(st.WindowBasePatched && st.BitmapPatched)) return "等待引擎挂载（DOM 已就绪）";
            return _translateOn && st.Enabled ? "✓ canvas" : "已暂停（显示原文）";
        }
        return _translateOn && st.Enabled ? "✓ 文本" : "已暂停（显示原文）";
    }

    private string DescribeCheatCapability()
    {
        if (!IsEnginePatchHost) return "—";
        if (CheatInstalled) return "✓ F8";
        if (!string.IsNullOrWhiteSpace(_cheatError)) return "✗ " + ShortText(_cheatError, 60);
        return _injectState == InjectionState.Injecting ? "…" : "— 未注入";
    }

    private string DescribeMapCapability()
    {
        if (_mapSnapshot is { HasMap: true } m)
            return "✓ " + (string.IsNullOrWhiteSpace(m.Name) ? "地图 " + m.MapId : m.Name) + " " + m.Width + "×" + m.Height;
        if (IsEnginePatchHost || Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_FAKE_MAP") == "1")
            return _mapSnapshot is { Error.Length: > 0 } err ? "✗ " + ShortText(err.Error, 50) : "— 尚未读到地图";
        return "—";
    }

    private string OverlayDiagnostics()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("GTBox 内嵌运行 · 诊断信息");
        sb.AppendLine("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine("版本：" + (System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "?"));
        sb.AppendLine("游戏：" + _game.DisplayTitle + " / " + _game.Id);
        sb.AppendLine(OverlayDetails());
        sb.AppendLine("------ 最近日志 ------");
        sb.AppendLine(LogText.Text);
        return sb.ToString();
    }

    private string OverlayCheatText()
    {
        if (IsEnginePatchHost)
        {
            if (CheatInstalled)
                return "MV/MZ 修改器已由注入脚本装好：游戏内按 F8 呼出（免安装、不写游戏文件）。\n\n实时地图预览见下方（数据只读）。";
            if (!string.IsNullOrWhiteSpace(_cheatError))
                return "MV/MZ 修改器注入失败：" + _cheatError +
                       "\n\n文本翻译不受影响；可点「重新注入」重试，仍失败请重新加载页面。";
            return "MV/MZ 修改器尚未确认注入：注入完成后这里会按真实回执显示可用状态。";
        }
        return $"「{_game.EngineName}」当前宿主不注入修改器；这里只显示运行时翻译与运行状态。\n\n实时地图与快速修改器仅在支持注入的 MV/MZ 运行时宿主提供。";
    }

    /// <summary>P1-1：注入/作弊就绪后按 250ms 只读轮询当前地图；解析失败不打扰翻译/游戏。</summary>
    private void StartMapPolling()
    {
        if (_mapTimer is not null) return;
        if (Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_FAKE_MAP") == "1")
        {
            // 仅回归用：不依赖游戏场景的合成地图，验证画布把可通行(纸色)/不可通行(墨色)/事件/玩家画对。
            const int w = 12, h = 8;
            var cells = new char[w * h];
            for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                cells[y * w + x] = (x == 0 || y == 0 || x == w - 1 || y == h - 1 || (x == 6 && y >= 2 && y <= 5)) ? '0' : '1';
            _mapSnapshot = new RuntimeMapSnapshot
            {
                Ok = true, MapId = 999, Name = "TEST · 合成地图", Width = w, Height = h, TileWidth = 48, TileHeight = 48,
                PlayerX = 2, PlayerY = 2, PlayerDirection = 6, Cells = new string(cells),
                Events = new List<RuntimeMapEvent>
                {
                    new() { Id = 3, X = 8, Y = 3, Name = "宝箱", Pages = 2, PageIndex = 1, Trigger = 0, CanTrigger = true, Conditions = "开关 12 = ON · 独立开关 A = ON" },
                    new() { Id = 6, X = 3, Y = 5, Name = "NPC", Pages = 1, PageIndex = 0, Trigger = 1, CanTrigger = false, Conditions = "变量 5 ≥ 3" }
                }
            };
            return;
        }
        var isMvMz = string.Equals(_game.EngineId, "mv", StringComparison.OrdinalIgnoreCase)
                     || string.Equals(_game.EngineId, "mz", StringComparison.OrdinalIgnoreCase);
        if (!isMvMz || _plan.Mode != RuntimeHostMode.StaticHttp) return;
        _mapTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _mapTimer.Tick += async (_, _) => await PollMapAsync();
        _mapTimer.Start();
        if (Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_ENTER_MAP") == "1")
            _ = EnterMapForTestAsync();
    }

    /// <summary>回归钩子：直接调游戏的 commandNewGame 进地图，用来验证实时地图画布（不参与正常路径）。</summary>
    private async Task EnterMapForTestAsync()
    {
        try
        {
            await Task.Delay(1500);
            if (_web?.CoreWebView2 is null) return;
            await _web.CoreWebView2.ExecuteScriptAsync(
                "(() => { try { var sc=window.SceneManager&&SceneManager._scene; if(sc&&typeof sc.commandNewGame==='function'){ sc.commandNewGame(); return 'ok'; } return 'no'; } catch(e){ return 'err:'+e.message; } })()");
            // 有的游戏新游戏先弹角色名输入：等 Scene_Name 出现后自动确认进真正的起始地图（仅回归钩子）。
            for (var i = 0; i < 20; i++)
            {
                await Task.Delay(500);
                var r = await _web.CoreWebView2.ExecuteScriptAsync(
                    "(() => { try { var sc=window.SceneManager&&SceneManager._scene; if(sc){ var w=sc._inputWindow||sc._nameWindow; if(w&&typeof w.callHandler==='function'){ w.callHandler('ok'); return 'name-ok'; } if(w&&typeof w.onOk==='function'){ w.onOk(); return 'name-ok'; } if(sc.constructor&&sc.constructor.name==='Scene_Name'&&typeof sc.onInputOk==='function'){ sc.onInputOk(); return 'name-ok'; } } return 'not-name'; } catch(e){ return 'err:'+e.message; } })()");
                if (r.Contains("name-ok")) break;
            }
        }
        catch { }
    }

    private async Task PollMapAsync()
    {
        if (_mapBusy || _web?.CoreWebView2 is null) return;
        _mapBusy = true;
        try
        {
            var raw = await _web.CoreWebView2.ExecuteScriptAsync(MvMzMapProbe.ProbeScript);
            _mapSnapshot = MvMzMapProbe.Parse(raw);
        }
        catch { /* 页面切换/关闭瞬间可能失败，下一 tick 重试 */ }
        finally { _mapBusy = false; }
    }

    /// <summary>P1-1 点格传送：复用游戏自己的 reserveTransfer；不直接改存档/内存。</summary>
    private async Task<(bool ok, string msg)> TeleportMapAsync(int x, int y)
    {
        if (_web?.CoreWebView2 is null) return (false, "页面尚未就绪");
        if (_mapSnapshot is not { HasMap: true } snap) return (false, "当前没有地图");
        if (x < 0 || y < 0 || x >= snap.Width || y >= snap.Height) return (false, "坐标超出地图范围");
        try
        {
            var script = "(function(){try{var p=window.$gamePlayer,m=window.$gameMap;if(!p||!m)return 'no-player';" +
                         "p.reserveTransfer(m.mapId()," + x + "," + y + ",0,0);return 'ok';}catch(e){return 'err:'+e.message;}})()";
            var r = await _web.CoreWebView2.ExecuteScriptAsync(script);
            var ok = r.Contains("ok") && !r.Contains("err:");
            return ok ? (true, "ok") : (false, r.Trim('"'));
        }
        catch (Exception ex) { return (false, ex.Message); }
    }

    // ── P1-4 MV/MZ 修改器补全：JS 桥接 ──
    private async Task<(bool ok, string msg)> ExecuteModifierAsync(string action)
    {
        var result = await ExecuteModifierCoreAsync(action);
        if (result.ok)
            await RememberGameSpeedPreferenceAsync(action);
        return result;
    }

    /// <summary>只执行修改器脚本，不写偏好；用户动作与启动恢复共用，由外层按动作记录偏好。</summary>
    private async Task<(bool ok, string msg)> ExecuteModifierCoreAsync(string action)
    {
        if (_web?.CoreWebView2 is null) return (false, "页面尚未就绪");
        try
        {
            var raw = await _web.CoreWebView2.ExecuteScriptAsync(MvMzModifier.BuildActionScript(action));
            return MvMzModifier.ParseActionResult(raw);
        }
        catch (Exception ex) { return (false, ex.Message); }
    }

    /// <summary>
    /// 动作成功后更新游戏变速偏好：变速按钮记录所选倍率，“全部关闭/全部恢复默认”记回 1，
    /// “我的日常★”按实际状态记录，避免下次启动恢复成与用户最后一次操作不一致的速度。
    /// </summary>
    private async Task RememberGameSpeedPreferenceAsync(string action)
    {
        try
        {
            if (TryParseSupportedGameSpeed(action, out var speed))
            {
                SaveGameSpeedPreference(speed);
                return;
            }
            if (action is MvMzModifier.ActionAllOff or MvMzModifier.ActionRestoreDefault)
            {
                SaveGameSpeedPreference(1.0);
                return;
            }
            if (action == MvMzModifier.ActionPresetDaily)
            {
                var st = await ReadModifierStateAsync();
                if (st is { Ok: true } && TryNormalizeGameSpeed(st.GameSpeed, out var actual))
                    SaveGameSpeedPreference(actual);
            }
        }
        catch (Exception ex) { Log("记录游戏变速偏好失败：" + ex.Message); }
    }

    /// <summary>只解析并接受界面提供的 0.5/1/2/4 倍率变速动作。</summary>
    private static bool TryParseSupportedGameSpeed(string? action, out double speed)
    {
        speed = 1.0;
        if (string.IsNullOrWhiteSpace(action) || !action.StartsWith("speed:", StringComparison.OrdinalIgnoreCase))
            return false;
        return double.TryParse(action[6..].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
               && TryNormalizeGameSpeed(parsed, out speed);
    }

    /// <summary>拒绝异常倍率，防止手改配置写入意外值后在启动时被自动应用。</summary>
    private static bool TryNormalizeGameSpeed(double value, out double speed)
    {
        if (double.IsFinite(value))
        {
            if (Math.Abs(value - 0.5) < 0.0001) { speed = 0.5; return true; }
            if (Math.Abs(value - 1.0) < 0.0001) { speed = 1.0; return true; }
            if (Math.Abs(value - 2.0) < 0.0001) { speed = 2.0; return true; }
            if (Math.Abs(value - 4.0) < 0.0001) { speed = 4.0; return true; }
        }
        speed = 1.0;
        return false;
    }

    private static string FormatGameSpeedAction(double speed) =>
        "speed:" + speed.ToString("0.###", CultureInfo.InvariantCulture);

    private double ReadSavedGameSpeedPreference()
    {
        try
        {
            var latest = SettingsStore.Load();
            if (string.IsNullOrWhiteSpace(_game.Id) || latest.HostOverlayPrefsByGame is null) return 1.0;
            if (!latest.HostOverlayPrefsByGame.TryGetValue(_game.Id, out var prefs) || prefs is null) return 1.0;
            return TryNormalizeGameSpeed(prefs.GameSpeed, out var speed) ? speed : 1.0;
        }
        catch { return 1.0; }
    }

    /// <summary>只读取最新磁盘设置并改写当前游戏的游戏变速字段，不覆盖主窗口或覆盖层刚保存的其他字段。</summary>
    private void SaveGameSpeedPreference(double speed)
    {
        if (string.IsNullOrWhiteSpace(_game.Id)) return;
        try
        {
            var latest = SettingsStore.Load();
            latest.HostOverlayPrefsByGame ??= new();
            if (!latest.HostOverlayPrefsByGame.TryGetValue(_game.Id, out var prefs) || prefs is null)
            {
                prefs = new HostOverlayPrefs();
                latest.HostOverlayPrefsByGame[_game.Id] = prefs;
            }
            if (Math.Abs(prefs.GameSpeed - speed) < 0.0001) return;
            prefs.GameSpeed = speed;
            SettingsStore.Save(latest);
            Log($"已记住该游戏变速偏好：×{speed:0.##}（下次进入自动应用）");
        }
        catch (Exception ex) { Log("保存游戏变速偏好失败：" + ex.Message); }
    }

    /// <summary>新页面注入后恢复该游戏非 1 倍的游戏变速；每页面只尝试一次，失败只记日志，不打断游戏。</summary>
    private async Task RestoreGameSpeedPreferenceAsync()
    {
        if (_gameSpeedReplayAttempted) return;
        _gameSpeedReplayAttempted = true;
        if (_plan.Mode != RuntimeHostMode.StaticHttp) return;
        if (!string.Equals(_game.EngineId, "mv", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(_game.EngineId, "mz", StringComparison.OrdinalIgnoreCase)) return;
        var saved = ReadSavedGameSpeedPreference();
        if (Math.Abs(saved - 1.0) < 0.0001) return;
        try
        {
            var result = await ExecuteModifierAsync(FormatGameSpeedAction(saved));
            if (result.ok) Log($"已恢复上次游戏变速偏好：×{saved:0.##}");
            else Log($"恢复游戏变速偏好 ×{saved:0.##} 失败（不影响游戏运行）：{result.msg}");
        }
        catch (Exception ex) { Log("恢复游戏变速偏好失败（不影响游戏运行）：" + ex.Message); }
    }

    private async Task<RuntimeModifierState?> ReadModifierStateAsync()
    {
        if (_web?.CoreWebView2 is null) return null;
        try
        {
            var raw = await _web.CoreWebView2.ExecuteScriptAsync(MvMzModifier.BuildStateScript());
            return MvMzModifier.ParseState(raw);
        }
        catch { return null; }
    }

    /// <summary>仅回归用：GTBOX_HOSTTEST_MODIFIER_ACTION=max_level/exp_1000/speed:2 时，注入完成后走与 UI 按钮相同的 ExecuteModifierAsync。</summary>
    private async Task RunModifierTestHookAsync()
    {
        var act = Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_MODIFIER_ACTION");
        if (string.IsNullOrWhiteSpace(act)) return;
        try
        {
            await Task.Delay(1500);
            var r = await ExecuteModifierAsync(act);
            Log("测试修改器动作 " + act + " → " + (r.ok ? "OK：" : "失败：") + r.msg);
            var st = await ReadModifierStateAsync();
            if (st is { Ok: true })
                Log($"测试修改器状态：{st.ActorName} Lv.{st.Level} EXP {st.Exp} 游戏变速×{st.GameSpeed:0.##} 已修改{st.ModifiedCount}项");
        }
        catch (Exception ex) { Log("测试修改器钩子异常：" + ex.Message); }
    }

    private IReadOnlyList<HostOverlayAction> BuildOverlayActions()
    {
        var on = _translateOn;
        var installed = _injectState == InjectionState.Installed && _stats is { Installed: true };
        var canTranslate = _ready && !_initFailed && _dict.Count > 0 && installed;
        var injectInProgress = _injectState == InjectionState.Injecting || _injecting;
        var translateCopy = TwineInjectStatusCopy.TranslateAction(_dict.Count > 0, installed, injectInProgress, on);
        var list = new List<HostOverlayAction>
        {
            new() { Label = translateCopy.Label, Category = "run",
                    Visual = installed && on ? "primary" : "normal", Enabled = canTranslate,
                    DisabledReason = translateCopy.DisabledReason,
                    Execute = () => { TranslateToggle.IsChecked = !on; return Task.CompletedTask; } },
            new() { Label = "重新加载页面", Category = "run", Enabled = _ready && !_initFailed,
                    DisabledReason = "正在加载或初始化失败",
                    Execute = () => { OnReload(this, new RoutedEventArgs()); return Task.CompletedTask; } },
            new() { Label = "截图", Category = "run", Enabled = _ready && !_initFailed,
                    DisabledReason = "正在加载或初始化失败",
                    Execute = () => { OnScreenshot(this, new RoutedEventArgs()); return Task.CompletedTask; } },
            new() { Label = "运行时统计", Category = "run", Enabled = _ready && !_initFailed,
                    DisabledReason = "正在加载或初始化失败",
                    Execute = () => { OnShowStats(this, new RoutedEventArgs()); return Task.CompletedTask; } },
            new() { Label = "打开游戏目录", Category = "run", Enabled = !string.IsNullOrWhiteSpace(_game.RootDir),
                    DisabledReason = "游戏目录为空",
                    Execute = () => { OnOpenGameDir(this, new RoutedEventArgs()); return Task.CompletedTask; } },
            new() { Label = "重新注入", Category = "state", Enabled = _ready && !_initFailed && _web?.CoreWebView2 is not null && !_injecting,
                    DisabledReason = "页面尚未就绪或正在注入",
                    Execute = async () => { await ReinjectAsync(); } },
            new() { Label = "关闭宿主", Category = "run", Visual = "danger",
                    Confirm = "关闭宿主会结束当前运行时翻译会话并退出嵌入窗口，确定关闭吗？",
                    Execute = () => { Close(); return Task.CompletedTask; } }
        };
        return list;
    }

    private async Task InitAsync()
    {
        var web = _web;
        if (web is null) return;
        LocalHttpServer? server = null;
        Trace("InitAsync 开始");
        try
        {
            if (_plan.Mode == RuntimeHostMode.StaticHttp)
            {
                server = LocalHttpServer.StartForGame(_plan.ServeRoot!, _game.Id); _server = server;
                try
                {
                    server.SetSaveSnapshotProvider(() => MvSaveBridge.BuildSnapshotPayload(_plan.ServeRoot!));
                    if (string.Equals(_game.EngineId, "mz", StringComparison.OrdinalIgnoreCase))
                    {
                        var patched = MvSaveBridge.BuildPatchedManagersJs(_plan.ServeRoot!);
                        if (patched is not null) server.AddVirtualFile("/js/rmmz_managers.js", patched);
                    }
                }
                catch (Exception ex) { Log("存档快照服务挂接失败（继续运行）：" + ex.Message); }
                // 词典走本地服务下发：78k 条用分块 Object.assign 要好几分钟，页面 fetch 一次只要 1~2 秒
                try
                {
                    // 调试开关：GTBOX_DICT_CAP=N 只下发前 N 条（用于定位"宿主卡死"是否与词典规模有关）
                    var cap = int.TryParse(Environment.GetEnvironmentVariable("GTBOX_DICT_CAP"), out var capN) && capN > 0
                        ? capN : int.MaxValue;
                    var dictForSend = cap == int.MaxValue
                        ? (IReadOnlyDictionary<string, string>)_dict.Entries
                        : _dict.Entries.Take(cap).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
                    var rawForSend = cap == int.MaxValue
                        ? (IReadOnlyDictionary<string, string>)_dict.RawEntries
                        : _dict.RawEntries.Take(cap).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
                    if (cap != int.MaxValue) Log($"调试：词典被限制为 {cap} 条");
                    var payload = System.Text.Json.JsonSerializer.Serialize(new
                    {
                        dict = dictForSend,
                        raw = rawForSend
                    }, new System.Text.Json.JsonSerializerOptions
                    {
                        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                    });
                    server.AddVirtualFile("/__gtbox_dict.json", System.Text.Encoding.UTF8.GetBytes(payload));
                    Log($"词典已下发：/__gtbox_dict.json（{payload.Length / 1024} KB）");
                }
                catch (Exception ex) { Log("词典下发失败，退回分块注入：" + ex.Message); }
                Log("静态服务已启动：" + server.Url);
            }

            // 按游戏分目录：两个宿主同时开着时共用一个 UDF 会互相抢缓存、词典注入也会串
            var udf = Path.Combine(AppPaths.DataDir, "webview2", _game.Id);
            Directory.CreateDirectory(udf);
            var env = await CoreWebView2Environment.CreateAsync(null, udf);
            await web.EnsureCoreWebView2Async(env);
            if (!ReferenceEquals(_web, web)) return; // 初始化期间窗口已关闭：静默放弃，不碰新生命周期/空字段
            Dispatcher.BeginInvoke(new Action(() => { if (ReferenceEquals(_web, web)) FocusGameWebView(true); }),
                System.Windows.Threading.DispatcherPriority.Input);
            if (_plan.Mode == RuntimeHostMode.StaticHttp && !string.IsNullOrWhiteSpace(_plan.ServeRoot))
            {
                try
                {
                    await web.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(MvSaveBridge.BuildDocumentScript(_plan.ServeRoot!));
                    if (!ReferenceEquals(_web, web)) return;
                    var bridgeCore = web.CoreWebView2;
                    var bridgeRoot = _plan.ServeRoot!;
                    bridgeCore.WebMessageReceived += (_, e) =>
                    {
                        try
                        {
                            var reply = MvSaveBridge.HandleBridgeMessage(e.WebMessageAsJson, bridgeRoot, msg => Log(msg));
                            if (reply is not null) bridgeCore.PostWebMessageAsJson(reply);
                        }
                        catch (Exception ex) { Log("处理存档桥消息失败：" + ex.Message); }
                    };
                    Log("MV 存档桥已挂接：本地 save\\*.rpgsave ↔ WebView2 localStorage");
                }
                catch (Exception ex) { Log("MV 存档桥挂接失败（继续运行）：" + ex.Message); }
            }
            if (_plan.Mode == RuntimeHostMode.StaticHttp && !string.IsNullOrWhiteSpace(_plan.ServeRoot))
            {
                var nwShim = MvMzInjector.BuildWebViewNwProcessShim(_plan.ServeRoot!);
                if (nwShim is not null)
                {
                    try
                    {
                        await web.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(nwShim);
                        if (!ReferenceEquals(_web, web)) return;
                        Log("MZ NW 兼容垫片已挂接：process.env（不伪造 require/greenworks）");
                    }
                    catch (Exception ex) { Log("MZ NW 兼容垫片挂接失败（继续运行）：" + ex.Message); }
                }
            }
            if (_plan.Mode == RuntimeHostMode.StaticHttp &&
                string.Equals(_game.EngineId, "mz", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    await web.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(MvMzInjector.WebViewMzStretchShim);
                    if (!ReferenceEquals(_web, web)) return;
                    Log("MZ 自适应缩放垫片已挂接：宿主视口内等比 fit");
                }
                catch (Exception ex) { Log("MZ 自适应缩放垫片挂接失败（继续运行）：" + ex.Message); }
            }
            if (_plan.Mode == RuntimeHostMode.StaticHttp &&
                string.Equals(_game.EngineId, "mv", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    await web.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(MvMzInjector.WebViewMvBootSyncShim);
                    if (!ReferenceEquals(_web, web)) return;
                    Log("MV 启动数据同步垫片已挂接：避免插件定时回调早于 $dataSystem");
                }
                catch (Exception ex) { Log("MV 启动数据同步垫片挂接失败（继续运行）：" + ex.Message); }
            }
            web.Visibility = Visibility.Visible;
            Log("WebView2 " + env.BrowserVersionString);

            // 页面控制台进 Trace：注入后若每帧抛错会立刻暴露（这是"宿主页面失去响应"最常见的原因）。
            // 注意：WebView2 的 net 程序集没有 ConsoleMessageReceived，要用 CDP 事件接收器。
            try
            {
                int consoleCount = 0;
                var recv = web.CoreWebView2.GetDevToolsProtocolEventReceiver("Runtime.consoleAPICalled");
                recv.DevToolsProtocolEventReceived += (s, e) =>
                {
                    try
                    {
                        if (consoleCount++ > 300) return;
                        Trace("[console] " + e.ParameterObjectAsJson);
                    }
                    catch { }
                };
                var logRecv = web.CoreWebView2.GetDevToolsProtocolEventReceiver("Log.entryAdded");
                logRecv.DevToolsProtocolEventReceived += (s, e) =>
                {
                    try
                    {
                        if (consoleCount++ > 300) return;
                        Trace("[log] " + e.ParameterObjectAsJson);
                    }
                    catch { }
                };
                _ = web.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.enable", "{}");
                _ = web.CoreWebView2.CallDevToolsProtocolMethodAsync("Log.enable", "{}");
            }
            catch (Exception ex) { Trace("控制台捕获挂载失败：" + ex.Message); }

            web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            // P0-3：导航一开始就作废旧页面注入状态并递增代次，旧页面迟到的注入/统计结果不得回写新生命周期。
            web.CoreWebView2.NavigationStarting += (_, _) =>
            {
                if (!ReferenceEquals(_web, web) || _hostClosed) return;
                Trace("导航开始：重置注入状态");
                ResetInjectionForNavigation();
            };
            web.CoreWebView2.NavigationCompleted += async (_, e) =>
            {
                Trace("导航完成 success=" + e.IsSuccess);
                Log($"导航完成 success={e.IsSuccess}");
                if (!ReferenceEquals(_web, web) || _hostClosed) return;
                if (!e.IsSuccess)
                {
                    // 导航失败不能保留旧页面的“已注入”；无页面可注入，明确失败并允许重新加载。
                    ResetInjectionForNavigation();
                    _injectState = InjectionState.Failed;
                    _injectError = "页面加载失败（导航未完成）";
                    return;
                }
                _gameSpeedReplayAttempted = false; // 新页面或刷新后允许恢复一次已保存的游戏变速偏好
                FocusGameWebView(false);
                await Task.Delay(1200);
                if (!ReferenceEquals(_web, web) || _hostClosed) return;
                try
                {
                    // 独立宿主不再需要网页自己的滚动条；WebView2 视口偶有 1px 溢出会露出横向滚动条，隐藏掉让画面干净。
                    await web.CoreWebView2.ExecuteScriptAsync(
                        "try{document.documentElement.style.overflow='hidden';if(document.body)document.body.style.overflow='hidden';}catch(e){}");
                }
                catch { }
                Trace("延迟结束，准备注入");
                await InjectAsync();
                Trace("注入调用返回");
            };

            var url = _plan.Mode == RuntimeHostMode.StaticHttp ? server!.Url : _plan.Url!;
            Log("加载 " + url);
            web.CoreWebView2.Navigate(url);
        }
        catch (Exception ex)
        {
            if (!ReferenceEquals(_web, web)) return; // 关闭导致的释放异常不是初始化失败，更不能访问已置空的 _web
            _initFailed = true;
            web.Visibility = Visibility.Collapsed;
            FallbackText.Visibility = Visibility.Visible;
            FallbackText.Text = "运行时宿主初始化失败：\n" + ex.Message +
                                "\n\n如果提示缺少 WebView2 Runtime，请安装 Microsoft Edge WebView2 Runtime 后重开。\n" +
                                "（也可以继续用「提取 → 翻译 → 回写」）";
            Log("初始化失败：" + ex.Message);
            if (server is not null) { try { server.Dispose(); } catch { } if (ReferenceEquals(_server, server)) _server = null; }
        }
    }

    /// <summary>
    /// MV/MZ 作弊面板：**运行时注入，不写游戏目录**（参考软件那种做法）。
    /// 与译文无关，所以即使项目为空也要注入；注入后游戏内按热键（默认 F8）呼出。
    /// P0-3：超时/错误/无回执都不算成功；返回是否由 cheatInstalled 真实回执确认。
    /// </summary>
    private async Task<bool> InjectCheatsAsync(int gen, Microsoft.Web.WebView2.Wpf.WebView2 web, CoreWebView2 core)
    {
        if (!IsEnginePatchHost || !IsCurrentInjection(gen, web)) return false;
        try
        {
            _cheatError = "";
            var cheatTask = core.ExecuteScriptAsync(GTBox.Core.Engines.MvMzCheats.BuildInlineScript());
            Trace("作弊脚本开始");
            if (await Task.WhenAny(cheatTask, Task.Delay(15000)) != cheatTask)
            {
                if (IsCurrentInjection(gen, web))
                {
                    _cheatError = "作弊脚本执行超时（页面可能卡住）";
                    Log("作弊面板注入失败：" + _cheatError);
                }
                return false;
            }
            var cheatResult = await cheatTask;
            Trace("作弊脚本返回：" + cheatResult);
            if (!IsCurrentInjection(gen, web)) return false;
            var text = RuntimeInjectionReceipt.Unwrap(cheatResult);
            if (text.Contains("exceptionDetails", StringComparison.Ordinal) ||
                text.Contains("\"isError\":true", StringComparison.Ordinal) ||
                text.Contains("\"isError\": true", StringComparison.Ordinal) ||
                text.StartsWith("err:", StringComparison.OrdinalIgnoreCase))
            {
                _cheatError = "作弊脚本返回错误：" + ShortText(text, 160);
                Log("作弊面板注入失败：" + _cheatError);
                return false;
            }
            // 不凭脚本返回值判定成功：必须读到 __gtboxStats().cheatInstalled === true。
            var st = await ReadStatsAsync(8000);
            if (!IsCurrentInjection(gen, web)) return false;
            if (st is { Installed: true, CheatInstalled: true })
            {
                _stats = st;
                _cheatError = "";
                Log("作弊面板已注入（回执 cheatInstalled=true，游戏内按 F8 呼出，不写游戏文件）");
                return true;
            }
            _cheatError = "作弊脚本已执行，但回执 cheatInstalled 不为 true";
            Log("作弊面板注入失败：" + _cheatError);
            return false;
        }
        catch (Exception ex)
        {
            if (IsCurrentInjection(gen, web))
            {
                _cheatError = ex.Message;
                Log("作弊面板注入失败：" + ex.Message);
            }
            return false;
        }
    }

    private bool IsCurrentInjection(int gen, Microsoft.Web.WebView2.Wpf.WebView2 web)
        => gen == _injectGeneration && !_hostClosed && ReferenceEquals(_web, web);

    /// <summary>注入失败：只在仍是当前代次时回滚状态；不启动后续作弊/地图/自测，保留页面供重试。</summary>
    private void FailInjection(int gen, Microsoft.Web.WebView2.Wpf.WebView2 web, string reason)
    {
        if (!IsCurrentInjection(gen, web)) return;
        RecordInjectMetric(false, reason);
        _injected = false;
        _injectState = InjectionState.Failed;
        _injectError = reason;
        _stats = null;
        _cheatError = "";
        _mapSnapshot = null;
        try { _mapTimer?.Stop(); } catch { }
        _mapTimer = null;
        Log("注入失败：" + reason);
    }

    /// <summary>G4.3：记录一次 WebView2 动态注入的结果（仅当前 InjectAsync 代次首次完成时写；不含词典内容/译文）。</summary>
    private void RecordInjectMetric(bool ok, string note)
    {
        if (_injectMetricRecorded) return;
        _injectMetricRecorded = true;
        try
        {
            var st = _stats;
            var metricNote = note;
            if (ok && string.Equals(note, "webview", StringComparison.Ordinal))
                metricNote += ";fontFallback=" + (st?.FontFallbackInstalled == true ? "on" : "off");
            EmbedMetrics.TryRecordInject(ok, _game.Id, _game.EngineId,
                EmbedMetrics.ElapsedMs(_injectMetricStartedAt), st?.Hits ?? 0, st?.Misses ?? 0, metricNote);
        }
        catch { }
    }

    // ───────────── H2 实时补译接线（独立脚本；默认关闭零行为） ─────────────

    /// <summary>
    /// 在现有 RuntimeInjection 注入已由真实回执确认（installed=true）之后调用：仅当
    /// ①主入口传入了访问句柄 ②用户设置开启 ③本机翻译服务运行中 ④MV/MZ 引擎补丁宿主 时，
    /// 才向同一 LocalTranslationServer 轮换 token/激活 H2Options 并追加执行 H2 脚本。
    /// 任何条件不满足都直接返回（不生成、不执行脚本）。本方法不读取/打印 token。
    /// </summary>
    private async Task InstallRealtimeFallbackAsync(int gen, Microsoft.Web.WebView2.Wpf.WebView2 web)
    {
        if (_realtimeFallback is null) return; // 未接线的自测路径：零行为变化
        if (!IsEnginePatchHost) return;        // 只有 MV/MZ 引擎补丁宿主（StaticHttp）才有 startMessage 外层可挂
        if (_injectState != InjectionState.Installed || _stats is not { Installed: true }) return;
        if (!_translateOn) return;             // GTBox 翻译开关为关时先不装；重新开启翻译时再装
        if (_hostClosed || !IsCurrentInjection(gen, web)) return;
        if (!_realtimeFallback.IsEnabled)
        {
            _h2State = "disabled";
            return;
        }
        if (_h2Installed && _h2Session is { IsActive: true } current && _realtimeFallback.IsSessionCurrent(this, current)) return;
        // 本机翻译服务重启（新 LocalTranslationServer 实例）或会话已被别的宿主接管：旧 token 不再属于当前后端，
        // 先释放旧会话再按当前设置重装/轮换 token；后端不可用时只清状态，不发任何脚本。
        if (_h2Installed || _h2Session is not null) ReleaseRealtimeFallback(pageDispose: true);

        H2RealtimeHostSession? session = null;
        try
        {
            // 后端未就绪（本机翻译服务未启动）返回 null：不注入。
            session = _realtimeFallback.TryBegin(this);
            if (session is null)
            {
                _h2State = "backend-not-ready";
                _realtimeFallback.NotifyStateChanged();
                return;
            }
            var script = session.Script;
            if (string.IsNullOrEmpty(script))
            {
                _realtimeFallback.Release(this, session);
                return;
            }
            var raw = await web.CoreWebView2.ExecuteScriptAsync(script);
            if (_hostClosed || !IsCurrentInjection(gen, web))
            {
                _realtimeFallback.Release(this, session);
                return;
            }
            var accepted = H2RealtimeHostBridge.TryParseReceipt(raw, out _, out _, out var wrapped, out var errorCode);
            if (!accepted)
            {
                _realtimeFallback.Release(this, session);
                // 只记录受限错误码（不含页面数据/配置/token），并尽力移除可能已挂上的外层。
                _h2Installed = false;
                _h2Session = null;
                _h2State = "install-failed";
                await DisposeH2InPageAsync(web.CoreWebView2);
                Log("实时补译(H2)未启用：" + (errorCode.Length > 0 ? errorCode : "unknown"));
                if (!_hostClosed) _realtimeFallback.NotifyStateChanged();
                return;
            }
            _h2Session = session;
            _h2Installed = true;
            _h2State = wrapped ? "active" : "waiting-engine";
            Log(wrapped
                ? "实时补译(H2)已注入：仅词典未命中的原文经本机翻译服务补译（会话 token 仅内存有效）"
                : "实时补译(H2)已就绪：等待引擎加载后自动挂载消息窗外层");
            _realtimeFallback.NotifyStateChanged();
        }
        catch (Exception ex)
        {
            if (session is not null)
            {
                try { _realtimeFallback.Release(this, session); } catch { }
            }
            _h2Session = null;
            _h2Installed = false;
            _h2State = "install-failed";
            // 异常只记类型名：避免任何页面返回/配置文本进入日志。
            if (!_hostClosed && IsCurrentInjection(gen, web))
                Log("实时补译(H2)注入异常：" + ex.GetType().Name);
            if (!_hostClosed) _realtimeFallback.NotifyStateChanged();
        }
    }

    /// <summary>
    /// 释放本宿主持有的 H2 会话：先让服务端 token 立即失效（VM 仅在仍是当前会话时才禁用 H2Options 并清 token），
    /// 再尽力移除页面里的 H2 外层包装（不 await、异常吞掉）。
    /// </summary>
    private void ReleaseRealtimeFallback(bool pageDispose)
    {
        var wasInstalled = _h2Installed || _h2State is "active" or "waiting-engine";
        var session = Interlocked.Exchange(ref _h2Session, null);
        _h2Installed = false;
        var access = _realtimeFallback;
        if (session is not null && access is not null)
        {
            try
            {
                var current = access.Release(this, session);
                _h2State = current ? "released" : "detached";
            }
            catch { _h2State = "released"; }
        }
        if (pageDispose && wasInstalled)
        {
            try
            {
                var core = _web?.CoreWebView2;
                if (core is not null) _ = DisposeH2InPageAsync(core);
            }
            catch { }
        }
        if (wasInstalled && access is not null)
        {
            try { access.NotifyStateChanged(); } catch { }
        }
    }

    private static async Task DisposeH2InPageAsync(CoreWebView2 core)
    {
        try
        {
            await core.ExecuteScriptAsync(
                "try{if(window.__gtboxH2&&typeof window.__gtboxH2.dispose==='function')window.__gtboxH2.dispose();}catch(e){}");
        }
        catch { }
    }

    /// <summary>
    /// 设置开关切换时由 MainViewModel 调用（UI 线程）：关闭→立即禁用 H2 并拆页面外层；开启→已注入的页面重新安装。
    /// 未安装翻译/未注入/翻译开关为关时保持现状（等正常注入或重新开启翻译时再装）。
    /// </summary>
    internal async Task ApplyRealtimeFallbackSettingAsync()
    {
        try
        {
            if (_hostClosed || _realtimeFallback is null) return;
            if (!_realtimeFallback.IsEnabled)
            {
                ReleaseRealtimeFallback(pageDispose: true);
                _h2State = "disabled";
                _realtimeFallback.NotifyStateChanged();
                return;
            }
            if (_initFailed || _injectState != InjectionState.Installed || _stats is not { Installed: true }) return;
            if (!_translateOn) return;
            var web = _web;
            if (web?.CoreWebView2 is null) return;
            await InstallRealtimeFallbackAsync(_injectGeneration, web);
        }
        catch (Exception ex)
        {
            Log("同步实时补译设置失败：" + ex.GetType().Name);
        }
    }

    /// <summary>页面导航/重载：作废旧注入状态与在途注入（代次 +1），清掉地图轮询和统计文本。</summary>
    private void ResetInjectionForNavigation()
    {
        ReleaseRealtimeFallback(pageDispose: false); // 旧页面即将销毁；先让服务端 token 失效，避免旧页继续消费预算
        _injectGeneration++;
        _injecting = false;
        _injected = false;
        _injectState = InjectionState.Pending;
        _injectError = "";
        _cheatError = "";
        _stats = null;
        _mapSnapshot = null;
        _translateOn = true; // 新页面脚本默认启用翻译
        SetToggleQuietly(true);
        try { _mapTimer?.Stop(); } catch { }
        _mapTimer = null;
        StatsText.Text = "";
    }

    /// <summary>真正重新注入：新脚本会先拆除旧观察器/定时器/引擎补丁再重装词典；不是 already no-op。</summary>
    private async Task ReinjectAsync()
    {
        if (_web?.CoreWebView2 is null || _injecting) return;
        Log("重新注入：重新应用词典并重挂引擎补丁");
        await InjectAsync(force: true);
    }

    private async Task InjectAsync(bool force = false)
    {
        var web = _web;
        if (web?.CoreWebView2 is null || _hostClosed) return;
        if (_injecting) return;
        if (!force && _injectState == InjectionState.Installed && _injected) return; // 已成功注入时由“重新注入/重新加载”显式触发
        var core = web.CoreWebView2;
        var gen = ++_injectGeneration;
        _injecting = true;
        _injectState = InjectionState.Injecting;
        _injected = false;
        _injectMetricStartedAt = Stopwatch.GetTimestamp();
        _injectMetricRecorded = false;
        _injectError = "";
        _cheatError = "";
        _stats = null;
        // 重新注入（含强制重注入）：旧页面里的 H2 外层与旧 token 先作废；成功后按设置重新安装并轮换 token。
        ReleaseRealtimeFallback(pageDispose: true);
        Trace("InjectAsync 进入，词典 " + _dict.Count + "，代次 " + gen);
        try
        {
            if (_dict.Count == 0)
            {
                // 没有译文 ≠ 什么都不注入：MV/MZ 的作弊面板跟译文无关，必须照常尝试注入。
                Log("没有可用译文（项目为空或未翻译）：跳过翻译注入");
                if (!IsEnginePatchHost)
                {
                    if (!IsCurrentInjection(gen, web)) return;
                    // Twine/其它宿主没有作弊面板，也没有译文：不能谎称“已注入”。
                    _injectState = InjectionState.Skipped;
                    _injected = false;
                    Log("未注入：当前宿主既无译文也不注入修改器");
                    return;
                }
                var cheatOk = await InjectCheatsAsync(gen, web, core);
                if (!IsCurrentInjection(gen, web)) return;
                if (!cheatOk)
                {
                    FailInjection(gen, web, string.IsNullOrWhiteSpace(_cheatError) ? "作弊面板注入失败" : "作弊面板注入失败：" + _cheatError);
                    return;
                }
                _injectState = InjectionState.Installed;
                _injected = true;
                RecordInjectMetric(true, "cheat-only");
                Log("注入完成：无可用译文，作弊面板已由回执 cheatInstalled=true 确认");
                StartMapPolling();
                await RestoreGameSpeedPreferenceAsync();
                if (!IsCurrentInjection(gen, web)) return;
                await RunModifierTestHookAsync();
                if (!IsCurrentInjection(gen, web)) return;
                await AutoTestAsync();
                return;
            }

            // 词典可能有上万条（几 MB JSON）：直接拼进一个大脚本会让 WebView2 卡住，
            // 所以先按块 Object.assign 到全局对象，再跑"从全局取词典"的注入脚本。
            var fetched = false;
            if (_server is not null)
            {
                // 注意：WebView2 的 ExecuteScriptAsync **不会等 Promise**（返回 "{}"），
                // 所以这里先发起 fetch，再轮询就绪标志，最后才跑注入脚本。
                await core.ExecuteScriptAsync(
                    "window.__gtboxDictReady = null;" +
                    "fetch('/__gtbox_dict.json',{cache:'no-store'})" +
                    ".then(r=>r.json()).then(d=>{" +
                    "  window.__gtboxDictData=d.dict||{};window.__gtboxRawData=d.raw||{};" +
                    "  window.__gtboxDictReady=Object.keys(window.__gtboxDictData).length;})" +
                    ".catch(e=>{window.__gtboxDictReady=-1;});");
                if (!IsCurrentInjection(gen, web)) return;
                var ready = "null";
                for (int i = 0; i < 400; i++)   // 最多等 20 秒
                {
                    ready = (await core.ExecuteScriptAsync("window.__gtboxDictReady"))?.Trim('"') ?? "null";
                    if (!IsCurrentInjection(gen, web)) return;
                    if (ready != "null") break;
                    await Task.Delay(50);
                    if (!IsCurrentInjection(gen, web)) return;
                }
                fetched = ready != "null" && ready != "-1" && ready != "0";
                Trace("fetch 词典：" + ready + " 条");
                Log("fetch 词典：" + ready + " 条");
            }
            if (!fetched)
            {
                await core.ExecuteScriptAsync("window.__gtboxDictData = {}; window.__gtboxRawData = {};");
                if (!IsCurrentInjection(gen, web)) return;
                if (!await SendChunksAsync(core, gen, "window.__gtboxDictData", _dict.Entries)) return;
                if (!await SendChunksAsync(core, gen, "window.__gtboxRawData", _dict.RawEntries)) return;
            }
            var script = RuntimeInjection.BuildScript("window.__gtboxDictData", "window.__gtboxRawData",
                enginePatch: IsEnginePatchHost);
            Trace("准备执行注入脚本，长度 " + script.Length);
            var scriptTask = core.ExecuteScriptAsync(script);
            if (await Task.WhenAny(scriptTask, Task.Delay(20000)) != scriptTask)
            {
                // P0-3（审计 H-4）：超时绝不算成功；不设置 _injected、不启动作弊/地图/自测。
                FailInjection(gen, web, "注入脚本执行超时（页面主线程可能被卡住）");
                return;
            }
            var r = await scriptTask;
            Trace("注入脚本返回：" + r);
            if (!IsCurrentInjection(gen, web)) return;
            var reply = RuntimeInjectionReceipt.ClassifyReply(r);
            if (reply == RuntimeInjectionReplyKind.Already)
            {
                FailInjection(gen, web, RuntimeInjectionReceipt.DescribeReply(reply));
                return;
            }
            if (reply != RuntimeInjectionReplyKind.Ok && reply != RuntimeInjectionReplyKind.Reinstalled)
            {
                // ExecuteScriptAsync 遇到脚本异常不抛，只在返回值里带错误信息；不能算成功。
                var reason = RuntimeInjectionReceipt.DescribeReply(reply);
                if (reply == RuntimeInjectionReplyKind.Error) reason += "：" + ShortText(RuntimeInjectionReceipt.Unwrap(r), 200);
                FailInjection(gen, web, reason);
                return;
            }

            // 脚本说 ok 还不够：必须读到真实回执 installed=true；读不到同样算失败。
            var receipt = await ReadStatsAsync(8000);
            if (!IsCurrentInjection(gen, web)) return;
            if (receipt is null || !receipt.Installed)
            {
                FailInjection(gen, web, "注入脚本返回 ok，但未读到有效回执（__gtboxStats().installed 不为 true）");
                return;
            }
            if (receipt.EnginePatchRequested != IsEnginePatchHost)
            {
                FailInjection(gen, web, "注入回执的引擎补丁配置与宿主预期不一致");
                return;
            }
            _stats = receipt;
            _translateOn = receipt.Enabled;
            SetToggleQuietly(receipt.Enabled);
            _injected = true;
            _injectState = InjectionState.Installed;
            _injectError = "";
            RecordInjectMetric(true, "webview");
            StatsText.Text = FormatStats(receipt);
            Log("注入完成：回执 installed=true，翻译=" + (receipt.Enabled ? "开" : "关") +
                (IsEnginePatchHost
                    ? $"，引擎补丁={(receipt.EnginePatched ? "已挂载" : "等待引擎加载")}"
                    : "，DOM 文本翻译"));
            StartMapPolling();

            // H2 实时补译：仅在现有翻译注入已由真实回执确认（installed=true）且为 MV/MZ 引擎补丁宿主时，
            // 按设置尝试追加独立脚本；默认关闭/后端未运行时这里什么都不做（不生成、不执行脚本）。
            if (IsCurrentInjection(gen, web) && IsEnginePatchHost)
                await InstallRealtimeFallbackAsync(gen, web);
            if (!IsCurrentInjection(gen, web)) return;

            // MV/MZ：同一条注入通道顺带装作弊面板（不写游戏文件）；作弊失败不推翻已确认的翻译注入。
            if (IsEnginePatchHost)
                await InjectCheatsAsync(gen, web, core);
            if (!IsCurrentInjection(gen, web)) return;
            var afterCheat = await ReadStatsAsync(5000);
            if (IsCurrentInjection(gen, web) && afterCheat is { Installed: true } st2)
            {
                _stats = st2;
                _translateOn = st2.Enabled;
                SetToggleQuietly(st2.Enabled);
                StatsText.Text = FormatStats(st2);
            }
            if (!IsCurrentInjection(gen, web)) return;
            await RestoreGameSpeedPreferenceAsync();
            if (!IsCurrentInjection(gen, web)) return;
            await RunModifierTestHookAsync();
            if (!IsCurrentInjection(gen, web)) return;
            Trace("进入 AutoTest");
            await AutoTestAsync();
        }
        catch (Exception ex)
        {
            if (IsCurrentInjection(gen, web)) FailInjection(gen, web, ex.Message);
            else Trace("旧注入代次异常（已忽略）：" + ex.Message);
        }
        finally
        {
            if (gen == _injectGeneration) _injecting = false;
        }
    }

    /// <summary>自测钩子：GTBOX_HOSTTEST_SHOT 指定路径时，注入后截图并退出。</summary>
    private async Task AutoTestAsync()
    {
        var shot = Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_SHOT");
        if (string.IsNullOrWhiteSpace(shot) || _web is null) return;
        try
        {
            Trace("AutoTest 开始");
            // 前台化：让 WebView2 真正可见、有焦点（合成输入在后台窗口里可能被忽略）
            Topmost = true;
            Activate();
            _web.Focus();
            await Task.Delay(2500);
            var clickInfo = "";
            if (_plan.Mode == RuntimeHostMode.StaticHttp)
            {
                Trace("进入 MV 交互");
                clickInfo = await ClickTitleCommandAsync();
                Trace("MV 交互返回：" + clickInfo);
                Log("交互回归：" + clickInfo);
                // MV 点「新游戏」后有淡出 + 地图载入过渡，800ms 截到的是黑屏；多等一会儿再截
                await Task.Delay(3500);
                // 顺带探一下作弊面板与钩子：面板 DOM 在不在、原型有没有被包上
                try
                {
                    var probe = await _web.CoreWebView2.ExecuteScriptAsync(@"(() => {
  try {
    const p = document.getElementById('gtb-panel');
    const cp = (window.Game_Player && window.Game_Player.prototype && window.Game_Player.prototype.canPass)
      ? String(window.Game_Player.prototype.canPass) : '';
    const ba = (window.Bitmap && window.Bitmap.prototype && window.Bitmap.prototype.drawText)
      ? String(window.Bitmap.prototype.drawText) : '';
    let gold = null;
    try { if (window.$gameParty) gold = window.$gameParty.gold(); } catch (e) { }
    // 作弊钩子挂在 Game_Player.isCollided / updateEncounterCount / isDashButtonPressed 上
    const wrap = (proto, name) => {
      try { return !!(proto && proto[name] && /__gtboxOrig|live\.|gtb/.test(String(proto[name]))); }
      catch (e) { return null; }
    };
    return JSON.stringify({
      panelInDom: !!p,
      panelOpen: !!window.__gtboxCheatPanelOpen,
      cheatInstalled: !!window.__gtboxCheatInstalled,
      noclipHook: wrap(window.Game_Player && window.Game_Player.prototype, 'isCollided'),
      noEncounterHook: wrap(window.Game_Player && window.Game_Player.prototype, 'updateEncounterCount'),
      dashHook: wrap(window.Game_Player && window.Game_Player.prototype, 'isDashButtonPressed'),
      godHook: wrap(window.Game_Battler && window.Game_Battler.prototype, 'gainHp'),
      speedHook: wrap(window.Game_CharacterBase && window.Game_CharacterBase.prototype, 'distancePerFrame'),
      bitmapWrapped: /__gtboxOrig/.test(ba),
      gold: gold
    });
  } catch (e) { return 'PROBE_ERR: ' + e.message; }
})()");
                    Log("作弊探针：" + probe);
                }
                catch (Exception ex) { Log("作弊探针失败：" + ex.Message); }
            }
            else if (_plan.Mode == RuntimeHostMode.WebFile)
            {
                Trace("进入 Twine 交互");
                clickInfo = await ClickTwineStartAsync();
                Trace("Twine 交互返回：" + clickInfo);
                Log("交互回归：" + clickInfo);
                await Task.Delay(800);
            }
            // 通用评测钩子：GTBOX_HOSTTEST_EVAL 指定一个 JS 文件，在页面里跑并记录结果。
            // 用来验证"作弊真的改了游戏状态"这类效果问题（只查钩子存在是不够的）。
            var evalPath = Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_EVAL");
            if (!string.IsNullOrWhiteSpace(evalPath) && File.Exists(evalPath))
            {
                try
                {
                    var js = File.ReadAllText(evalPath);
                    var ev = await EvalAsync(js, 15000, "\"eval-timeout\"");
                    Log("评测结果：" + ev);
                    Trace("评测结果：" + ev);
                }
                catch (Exception ex) { Log("评测失败：" + ex.Message); }
            }
            // 回归钩子：GTBOX_HOSTTEST_EVAL 执行后可延长等待再截图，给真实游戏进入地图/覆盖层刷新留出时间。
            if (int.TryParse(Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_POST_EVAL_MS"), out var postEvalWait) &&
                postEvalWait is >= 0 and <= 120000)
                await Task.Delay(postEvalWait);

            Trace("准备截图");
            try
            {
                async Task CapAsync()
                {
                    using var fs = File.Create(shot);
                    await _web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
                }
                var cap = CapAsync();
                if (await Task.WhenAny(cap, Task.Delay(8000)) != cap)
                    Trace("截图超时（页面可能卡住），继续写日志");
                else
                    await cap;
            }
            catch (Exception ex) { Trace("截图失败：" + ex.Message); }
            Trace("截图阶段结束，写日志");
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

    /// <summary>把词典按 ~1500 条一块 Object.assign 到页面全局对象（避免单条超大脚本）。</summary>
    private async Task<bool> SendChunksAsync(CoreWebView2 core, int gen, string globalName, IReadOnlyDictionary<string, string> map)
    {
        if (map.Count == 0) return gen == _injectGeneration && !_hostClosed;
        const int chunkSize = 1500;
        var buffer = new Dictionary<string, string>(chunkSize, StringComparer.Ordinal);
        var sent = 0;
        foreach (var kv in map)
        {
            buffer[kv.Key] = kv.Value;
            if (buffer.Count < chunkSize) continue;
            if (!await FlushChunkAsync(core, gen, globalName, buffer)) return false;
            sent += buffer.Count;
            buffer.Clear();
        }
        if (buffer.Count > 0)
        {
            if (!await FlushChunkAsync(core, gen, globalName, buffer)) return false;
            sent += buffer.Count;
        }
        Trace($"词典分块发送完成：{globalName} {sent} 条");
        return gen == _injectGeneration && !_hostClosed;
    }

    private async Task<bool> FlushChunkAsync(CoreWebView2 core, int gen, string globalName, Dictionary<string, string> buffer)
    {
        // 导航/重开/新注入已开始：旧代次立即停手，避免把旧词典写进新页面。
        if (gen != _injectGeneration || _hostClosed) return false;
        var json = System.Text.Json.JsonSerializer.Serialize(buffer, new System.Text.Json.JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
        Trace("发送块 " + buffer.Count + " 条 → " + globalName);
        await core.ExecuteScriptAsync($"Object.assign({globalName}, {json});");
        return gen == _injectGeneration && !_hostClosed;
    }

    /// <summary>读取并解析 window.__gtboxStats() 真实回执；超时/缺失/不可解析返回 null（调用方不得当成功）。</summary>
    private async Task<RuntimeInjectionStats?> ReadStatsAsync(int timeoutMs)
    {
        var web = _web;
        if (web?.CoreWebView2 is null) return null;
        try
        {
            var task = web.CoreWebView2.ExecuteScriptAsync(
                "typeof window.__gtboxStats === 'function' ? window.__gtboxStats() : ''");
            if (await Task.WhenAny(task, Task.Delay(timeoutMs)) != task)
            {
                Trace("读取注入回执超时");
                return null;
            }
            var raw = await task;
            if (RuntimeInjectionReceipt.TryParseStats(raw, out var st, out var error)) return st;
            Trace("读取注入回执失败：" + error);
            return null;
        }
        catch (Exception ex)
        {
            Trace("读取注入回执异常：" + ex.Message);
            return null;
        }
    }

    private static string FormatStats(RuntimeInjectionStats st) => "统计：" + st.Raw;

    private async Task RefreshStatsAsync()
    {
        var st = await ReadStatsAsync(8000);
        if (st is null || _hostClosed) return;
        _stats = st;
        StatsText.Text = FormatStats(st);
        if (_injectState == InjectionState.Installed && !st.Installed)
        {
            // 回执显示注入已不在（例如被页面脚本/外部 dispose）：状态必须回滚，不能继续显示“已注入”。
            _injected = false;
            _injectState = InjectionState.Failed;
            _injectError = "页面回执显示注入已失效（installed=false）";
            _stats = null;
            _cheatError = "";
            _mapSnapshot = null;
            try { _mapTimer?.Stop(); } catch { }
            _mapTimer = null;
            Log("注入状态失效：" + _injectError);
            return;
        }
        // 以回执里的 enabled 为准同步开关；注入中/失败时不拿旧页面统计污染 UI。
        if (_injectState == InjectionState.Installed && st.Installed && st.Enabled != _translateOn)
        {
            _translateOn = st.Enabled;
            SetToggleQuietly(st.Enabled);
        }
    }

    /// <summary>显示开关不触发 OnTranslateToggle 的脚本调用（仅用于以真实回执同步/失败回滚）。</summary>
    private void SetToggleQuietly(bool on)
    {
        _suppressTranslateToggle = true;
        try
        {
            if (TranslateToggle.IsChecked != on) TranslateToggle.IsChecked = on;
        }
        finally { _suppressTranslateToggle = false; }
    }

    /// <summary>调用页面翻译开关并返回脚本确认的实际值；missing/err/timeout 都不算成功。</summary>
    private async Task<(bool ok, bool actual, string error)> SetTranslationEnabledAsync(bool on)
    {
        if (_web?.CoreWebView2 is null) return (false, false, "页面尚未就绪");
        var js = "(() => { try { if (typeof window.__gtboxSetEnabled !== 'function') return 'missing'; " +
                 "return window.__gtboxSetEnabled(" + (on ? "true" : "false") + ") ? 'true' : 'false'; } " +
                 "catch (e) { return 'err:' + String((e && e.message) || e); } })()";
        var raw = await EvalAsync(js, 5000, "\"timeout\"");
        var text = RuntimeInjectionReceipt.Unwrap(raw);
        if (text == "true") return (true, true, "");
        if (text == "false") return (true, false, "");
        if (text == "missing") return (false, false, "页面中没有 __gtboxSetEnabled（尚未完成注入）");
        if (text == "timeout") return (false, false, "切换翻译脚本超时");
        if (text.StartsWith("err:", StringComparison.OrdinalIgnoreCase))
            return (false, false, "切换翻译脚本异常：" + ShortText(text[4..], 160));
        return (false, false, "切换翻译返回无法识别的结果：" + ShortText(text, 120));
    }

    /// <summary>Twine 交互回归：点「I am 18 or older」按钮，断言页面切换（出现新游戏/菜单）。</summary>
    /// <summary>带超时的脚本求值：Twine 样本实测页面卡住会让自测无限等待，必须有兜底。</summary>
    private async Task<string> EvalAsync(string js, int timeoutMs, string fallback)
    {
        if (_web is null) return fallback;
        try
        {
            var task = _web.CoreWebView2.ExecuteScriptAsync(js);
            var done = await Task.WhenAny(task, Task.Delay(timeoutMs));
            if (done != task) { Trace("脚本求值超时，用兜底值"); return fallback; }
            return await task;
        }
        catch (Exception ex) { Trace("脚本求值失败：" + ex.Message); return fallback; }
    }

        private async Task<string> ClickTwineStartAsync()
    {
        if (_web is null) return "无 WebView2";
        try
        {
            var before = await EvalAsync("(document.body.innerText||'').slice(0,60)", 8000, "\"\"");
            var rect = await EvalAsync(@"(() => {
  const el = [...document.querySelectorAll('button, a, [role=button]')].find(e => /18 or older|i understand|我18|岁或以上/i.test((e.innerText||'').trim()));
  if (!el) return '';
  const r = el.getBoundingClientRect();
  return Math.round(r.left + r.width / 2) + '|' + Math.round(r.top + r.height / 2);
})()", 8000, "\"\"");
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
                await Task.WhenAny(_web.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", e.ToJsonString()), Task.Delay(5000));
            }
            await Task.Delay(2500);
            var after = await EvalAsync("(document.body.innerText||'').replace(/\\s+/g,' ').slice(0,120)", 8000, "\"\"");
            // 只列真正可见的英文文本节点（排除 tw-passagedata/script/style）
            var probe = await EvalAsync(@"(() => {
              const w = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
              let n; const out = [];
              while ((n = w.nextNode())) {
                const t = (n.nodeValue || '').trim();
                if (!t || !/[A-Za-z]{3,}/.test(t)) continue;
                const p = n.parentElement;
                if (!p) continue;
                const tag = p.tagName.toUpperCase();
                if (tag === 'SCRIPT' || tag === 'STYLE' || tag === 'TW-PASSAGEDATA') continue;
                const r = p.getBoundingClientRect();
                const cs = getComputedStyle(p);
                if (!(r.width > 0 && r.height > 0) || cs.display === 'none' || cs.visibility === 'hidden') continue;
                out.push({ text: t.slice(0, 45), tag: tag, cls: (p.className || '').toString().slice(0, 30),
                           rect: [Math.round(r.left), Math.round(r.top), Math.round(r.width), Math.round(r.height)],
                           dict: !!(window.__gtboxDict && window.__gtboxDict[window.__gtboxNorm(t)]) });
                if (out.length >= 25) break;
              }
              const probeKey = 'Ashfall RPG';
              return JSON.stringify({ items: out, dictCount: Object.keys(window.__gtboxDict || {}).length,
                                      exact: !!(window.__gtboxDict && window.__gtboxDict[probeKey]),
                                      sameLower: Object.keys(window.__gtboxDict || {}).filter(k => k.toLowerCase() === probeKey.toLowerCase()).length });
            })()", 8000, "\"\"");
            Trace("CREATED BY 探针：" + probe);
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
  p.ti = () => { const t = window.TouchInput || {}; return { pressed: !!t._mousePressed, x: t.x, y: t.y }; };
  // 包一层 TouchInput 的鼠标处理，确认 MV 到底有没有收到「按下」
  const ti = window.TouchInput;
  if (ti) {
    ['_onMouseDown', '_onMouseUp'].forEach((k) => {
      const f = ti[k];
      if (typeof f === 'function' && !f.__gtboxWrapped) {
        const w = function (e) { p[k] = (p[k] || 0) + 1; return f.call(ti, e); };
        w.__gtboxWrapped = true;
        ti[k] = w;
      }
    });
  }
})()");

            var state0 = await _web.CoreWebView2.ExecuteScriptAsync(
                "(() => { const sc=window.SceneManager&&SceneManager._scene; const w=sc&&sc._commandWindow; const ti=window.TouchInput||{}; if(w&&w.activate){try{w.activate();}catch(e){}} return JSON.stringify({scene: sc?sc.constructor.name:'', cmdActive: !!(w&&w.isActive&&w.isActive()), cmdOpenActive: !!(w&&w.isOpenAndActive&&w.isOpenAndActive()), tiPressed: !!ti._mousePressed, tiX: ti.x, tiY: ti.y}); })()");
            Trace("MV 初始状态：" + state0);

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
    const lineH = (w.lineHeight ? w.lineHeight() : 36);
    x = r.left + (w.x + w.width / 2) * sx;
    y = r.top + (w.y + lineH / 2) * sy;   // 点第一个指令（New Game），不是窗口正中（正中是 Continue，没存档时点了没反应）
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
                    var probe = await _web.CoreWebView2.ExecuteScriptAsync("JSON.stringify({p:window.__gtboxProbe||{}, ti:(window.__gtboxProbe&&window.__gtboxProbe.ti)?window.__gtboxProbe.ti():null})");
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
            var probe2 = await _web.CoreWebView2.ExecuteScriptAsync("JSON.stringify({p:window.__gtboxProbe||{}, ti:(window.__gtboxProbe&&window.__gtboxProbe.ti)?window.__gtboxProbe.ti():null})");
            // 对照实验：直接调游戏的 commandNewGame()，看场景切换本身是否正常
            var api = await _web.CoreWebView2.ExecuteScriptAsync(
                "(() => { const sc=window.SceneManager&&SceneManager._scene; const w=sc&&sc._commandWindow; let idx=null, act=null, ok=null; try { idx = w&&w.index?w.index():null; } catch(e){} try { act = w?!!w.active:null; } catch(e){} try { ok = (window.TouchInput&&TouchInput.isOkTriggered)?TouchInput.isOkTriggered():null; } catch(e){} if (sc&&sc.commandNewGame) { try { sc.commandNewGame(); return JSON.stringify({idx:idx,act:act,ok:ok,api:'commandNewGame'}); } catch(e) { return JSON.stringify({idx:idx,act:act,ok:ok,api:'err:'+e.message}); } } return JSON.stringify({idx:idx,act:act,ok:ok,api:'none'}); })()");
            await Task.Delay(1500);
            var afterApi = await _web.CoreWebView2.ExecuteScriptAsync(
                "(window.SceneManager && SceneManager._scene) ? SceneManager._scene.constructor.name : ''");
            afterApi = afterApi.Trim('"');
            Trace("MV 对照：" + api + " → " + afterApi);
            return $"场景 {before} → {after}（鼠标 3 轮 + 回车均未切；对照 {api.Trim('"')} → {afterApi}；{geo}；探针 {probe2.Trim('"')}）";
        }
        catch (Exception ex) { return "点击失败：" + ex.Message; }
    }

    private async void OnTranslateToggle(object sender, RoutedEventArgs e)
    {
        if (_suppressTranslateToggle) return;
        var want = TranslateToggle.IsChecked == true;
        if (!_ready || _initFailed || _dict.Count == 0 || _web is null)
        {
            SetToggleQuietly(_translateOn);
            return;
        }
        if (_injectState != InjectionState.Installed || _stats is not { Installed: true })
        {
            // 审计 M-10：注入未成功/回执缺失时不接受开关，界面回滚到真实状态。
            SetToggleQuietly(_translateOn);
            Log("切换翻译失败：翻译尚未成功注入，请先重新注入或重新加载页面");
            Notify("翻译尚未成功注入，无法切换。请先「重新注入」，仍失败请「重新加载页面」。", true);
            return;
        }
        try
        {
            var r = await SetTranslationEnabledAsync(want);
            if (!r.ok || r.actual != want)
            {
                SetToggleQuietly(_translateOn);
                var why = r.error.Length > 0 ? r.error : "页面回执与请求不一致";
                Log("切换翻译失败：" + why);
                Notify("切换翻译失败：" + why, true);
                await RefreshStatsAsync();
                return;
            }
            // 以 __gtboxStats 的真实 enabled 为准，不只看脚本返回值/CheckBox 勾选。
            var st = await ReadStatsAsync(5000);
            if (st is null || !st.Installed || st.Enabled != want)
            {
                var rollback = await SetTranslationEnabledAsync(_translateOn);
                SetToggleQuietly(_translateOn);
                Log("切换翻译失败：页面状态回执不符（" + (st is null ? "无回执" : $"enabled={st.Enabled}") + "），已回滚" +
                    (rollback.ok && rollback.actual == _translateOn ? "" : "（回滚脚本未确认）"));
                Notify("切换翻译失败：页面状态回执不符，已恢复到切换前状态", true);
                await RefreshStatsAsync();
                return;
            }
            _translateOn = want;
            _stats = st;
            SetToggleQuietly(want);
            StatsText.Text = FormatStats(st);
            Log(want ? "翻译：开（页面回执 enabled=true）" : "翻译：关（恢复原文，页面回执 enabled=false）");
            if (want && IsEnginePatchHost && !(st.WindowBasePatched && st.BitmapPatched))
                Log("翻译已开，但引擎文字补丁尚未挂载（页面会自动重试；如久未挂载请重新加载页面）");
            // H2 实时补译与翻译开关同步：关闭时立即拆外层并作废 token（不得再补译未命中文本）；
            // 重新开启时 GTBox 关闭已恢复原型、旧 H2 外层随之失效 → 按当前设置重装并轮换 token。
            if (!want)
            {
                ReleaseRealtimeFallback(pageDispose: true);
            }
            else if (IsEnginePatchHost && _web is not null && IsCurrentInjection(_injectGeneration, _web))
            {
                await InstallRealtimeFallbackAsync(_injectGeneration, _web);
            }
            await RefreshStatsAsync();
        }
        catch (Exception ex)
        {
            SetToggleQuietly(_translateOn);
            Log("切换翻译失败：" + ex.Message);
            Notify("切换翻译失败：" + ex.Message, true);
        }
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
            Notify("已保存截图：" + file);
        }
        catch (Exception ex) { Log("截图失败：" + ex.Message); }
    }

    private async void OnShowStats(object sender, RoutedEventArgs e)
    {
        await RefreshStatsAsync();
        Notify(string.IsNullOrWhiteSpace(StatsText.Text) ? "暂无统计" : StatsText.Text);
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
        ResetInjectionForNavigation();
        try { _web.CoreWebView2.Reload(); Log("已请求重新加载"); }
        catch (Exception ex)
        {
            _injectState = InjectionState.Failed;
            _injectError = "重新加载失败：" + ex.Message;
            Log("重新加载失败：" + ex.Message);
        }
    }

    private void OnCollapseLeft(object sender, RoutedEventArgs e)
    {
        LeftColumn.Width = new GridLength(0);
        LeftPanel.Visibility = Visibility.Collapsed;
        CollapseLeftButton.Content = "收起左侧";
    }

    private void OnCollapseRight(object sender, RoutedEventArgs e)
    {
        RightColumn.Width = new GridLength(0);
        RightPanel.Visibility = Visibility.Collapsed;
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        // P0-3：关闭即作废在途注入/统计回写（代次失效），停地图轮询，释放服务与 WebView2。
        ReleaseRealtimeFallback(pageDispose: false); // 关闭宿主：H2Options 禁用 + token 清空，旧 token 立即失效
        _hostClosed = true;
        _injectGeneration++;
        _injecting = false;
        try { _mapTimer?.Stop(); } catch { }
        _mapTimer = null;
        try { _server?.Dispose(); } catch { }
        _server = null;
        try { _web?.Dispose(); } catch { }
        _web = null;
    }
}

/// <summary>Round91：运行时宿主翻译动作在“注入进行中（大词典耗时长）”不再显示“尚未就绪”；纯文案策略供 overlay/selftest 共用。</summary>
internal static class TwineInjectStatusCopy
{
    public static (string Label, string DisabledReason) TranslateAction(bool hasDict, bool installed, bool injecting, bool translateOn)
    {
        if (!hasDict) return ("运行时翻译：无可用译文", "还没有可用译文：先提取并翻译/导入");
        if (installed) return (translateOn ? "运行时翻译：开（点击关闭）" : "运行时翻译：关（点击开启）", "尚未成功注入或正在注入：先重新注入/重新加载页面");
        if (injecting) return ("运行时翻译：正在注入…（大词典可能要十余秒）", "正在下发词典并注入页面，请稍候（大词典可能要十余秒）");
        return ("运行时翻译：尚未就绪", "尚未成功注入或正在注入：先重新注入/重新加载页面");
    }
}
