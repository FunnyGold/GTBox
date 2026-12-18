using System.Globalization;
using System.IO;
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
    private bool _injected;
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

    /// <summary>当前打开着的独立宿主窗口（同一游戏只允许一个，避免多开抢注入）。</summary>
    public static readonly List<RuntimeHostWindow> OpenWindows = new();

    public GameEntry Game => _game;

    public RuntimeHostWindow(GameEntry game, TranslationProject? project, RuntimeHostPlan plan)
    {
        InitializeComponent();
        HostWindowChrome.Attach(this);
        Title = "GTBox · " + game.DisplayTitle;
        _game = game;
        _plan = plan;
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

    private string OverlaySummary()
    {
        if (_initFailed) return "初始化失败";
        if (!_ready) return "正在加载…";
        if (!_injected) return "加载中…";
        if (_dict.Count == 0) return "已注入 · 无可用译文（作弊已就绪）";
        return "已注入 · 运行时翻译中";
    }

    private string OverlayDetails()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"引擎：{_game.EngineName}（{_game.EngineId}）");
        sb.AppendLine($"宿主：运行时宿主 · {ModeText.Text}");
        sb.AppendLine($"状态：{OverlaySummary()}");
        sb.AppendLine("最后错误：" + (_lastError.Length > 0 ? _lastError : "无"));
        var isMvMz = string.Equals(_game.EngineId, "mv", StringComparison.OrdinalIgnoreCase)
                     || string.Equals(_game.EngineId, "mz", StringComparison.OrdinalIgnoreCase);
        sb.AppendLine($"能力：运行 ✓ · 翻译 {(_dict.Count > 0 ? "✓" : "—")} · 作弊 {(isMvMz && _plan.Mode == RuntimeHostMode.StaticHttp ? "✓ F8" : "—")} · 实时地图 {(isMvMz && _plan.Mode == RuntimeHostMode.StaticHttp ? "✓ 04D/04E" : "—")}");
        foreach (var hint in _boundaryHints)
            sb.AppendLine("边界提示：" + hint);
        sb.AppendLine($"词典：{_dict.Count:N0} 条 · 运行时翻译：{(_dict.Count == 0 ? "无可用译文" : (TranslateToggle.IsChecked == true ? "开" : "关"))}");
        if (!string.IsNullOrWhiteSpace(StatsText.Text)) sb.AppendLine(StatsText.Text);
        sb.AppendLine($"目录：{_game.RootDir}");
        return sb.ToString().TrimEnd();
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
        var isMvMz = string.Equals(_game.EngineId, "mv", StringComparison.OrdinalIgnoreCase)
                     || string.Equals(_game.EngineId, "mz", StringComparison.OrdinalIgnoreCase);
        if (isMvMz && _plan.Mode == RuntimeHostMode.StaticHttp)
        {
            return "MV/MZ 修改器已由注入脚本装好：游戏内按 F8 呼出（免安装、不写游戏文件）。\n\n实时地图预览见下方（数据只读）。";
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
        var on = TranslateToggle.IsChecked == true;
        var canTranslate = _ready && !_initFailed && _dict.Count > 0;
        var list = new List<HostOverlayAction>
        {
            new() { Label = !canTranslate ? "运行时翻译：无可用译文" : (on ? "运行时翻译：开（点击关闭）" : "运行时翻译：关（点击开启）"), Category = "run",
                    Visual = on ? "primary" : "normal", Enabled = canTranslate,
                    DisabledReason = _dict.Count == 0 ? "还没有可用译文：先提取并翻译/导入" : "正在加载或初始化失败",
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
            new() { Label = "重新注入", Category = "state", Enabled = _ready && !_initFailed && _web?.CoreWebView2 is not null,
                    DisabledReason = "页面尚未就绪",
                    Execute = async () => { _injected = false; await InjectAsync(); } },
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
            web.CoreWebView2.NavigationCompleted += async (_, e) =>
            {
                Trace("导航完成 success=" + e.IsSuccess);
                Log($"导航完成 success={e.IsSuccess}");
                if (!e.IsSuccess) return;
                _gameSpeedReplayAttempted = false; // 新页面或刷新后允许恢复一次已保存的游戏变速偏好
                await Task.Delay(1200);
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
    /// </summary>
    private async Task InjectCheatsAsync()
    {
        if (_web is null || _plan.Mode != RuntimeHostMode.StaticHttp) return;
        try
        {
            var cheatTask = _web.CoreWebView2.ExecuteScriptAsync(GTBox.Core.Engines.MvMzCheats.BuildInlineScript());
            Trace("作弊脚本开始");
            string cheatResult = "";
            if (await Task.WhenAny(cheatTask, Task.Delay(15000)) == cheatTask)
            {
                cheatResult = await cheatTask;
                Trace("作弊脚本返回：" + cheatResult);
            }
            else Trace("作弊脚本超时（页面卡住）");
            Log("作弊面板已注入（游戏内按 F8 呼出，不写游戏文件）：" + cheatResult);
        }
        catch (Exception ex)
        {
            Log("作弊面板注入失败：" + ex.Message);
        }
    }

    private async Task InjectAsync()
    {
        if (_injected || _web is null) return;
        Trace("InjectAsync 进入，词典 " + _dict.Count);
        if (_dict.Count == 0)
        {
            // 没有译文 ≠ 什么都不注入：作弊面板跟译文无关，必须照常注入
            //（以前这里直接 return，导致"没提取/没翻译的游戏按 F8 没反应"）
            Log("没有可用译文（项目为空或未翻译）：跳过翻译注入，但作弊面板照常注入");
            await InjectCheatsAsync();
            _injected = true;
            StartMapPolling();
            await RestoreGameSpeedPreferenceAsync();
            await RunModifierTestHookAsync();
            await AutoTestAsync();
            return;
        }
        try
        {
            // 词典可能有上万条（几 MB JSON）：直接拼进一个大脚本会让 WebView2 卡住，
            // 所以先按块 Object.assign 到全局对象，再跑"从全局取词典"的注入脚本。
            var fetched = false;
            if (_server is not null)
            {
                // 注意：WebView2 的 ExecuteScriptAsync **不会等 Promise**（返回 "{}"），
                // 所以这里先发起 fetch，再轮询就绪标志，最后才跑注入脚本。
                await _web.CoreWebView2.ExecuteScriptAsync(
                    "window.__gtboxDictReady = null;" +
                    "fetch('/__gtbox_dict.json',{cache:'no-store'})" +
                    ".then(r=>r.json()).then(d=>{" +
                    "  window.__gtboxDictData=d.dict||{};window.__gtboxRawData=d.raw||{};" +
                    "  window.__gtboxDictReady=Object.keys(window.__gtboxDictData).length;})" +
                    ".catch(e=>{window.__gtboxDictReady=-1;});");
                var ready = "null";
                for (int i = 0; i < 400; i++)   // 最多等 20 秒
                {
                    ready = (await _web.CoreWebView2.ExecuteScriptAsync("window.__gtboxDictReady"))?.Trim('"') ?? "null";
                    if (ready != "null") break;
                    await Task.Delay(50);
                }
                fetched = ready != "null" && ready != "-1" && ready != "0";
                Trace("fetch 词典：" + ready + " 条");
                Log("fetch 词典：" + ready + " 条");
            }
            if (!fetched)
            {
                await _web.CoreWebView2.ExecuteScriptAsync("window.__gtboxDictData = {}; window.__gtboxRawData = {};");
                await SendChunksAsync("window.__gtboxDictData", _dict.Entries);
                await SendChunksAsync("window.__gtboxRawData", _dict.RawEntries);
            }
            var script = RuntimeInjection.BuildScript("window.__gtboxDictData", "window.__gtboxRawData",
                enginePatch: _plan.Mode == RuntimeHostMode.StaticHttp);
            Trace("准备执行注入脚本，长度 " + script.Length);
            var scriptTask = _web.CoreWebView2.ExecuteScriptAsync(script);
            string r;
            if (await Task.WhenAny(scriptTask, Task.Delay(20000)) != scriptTask)
            {
                Log("注入脚本执行超时（页面主线程可能被卡住），继续后续流程");
                r = "\"timeout\"";
            }
            else
            {
                r = await scriptTask;
                Trace("注入脚本返回：" + r);
            }
            // ExecuteScriptAsync 遇到脚本异常不抛，只在返回值里带错误信息；这时候不能算注入成功
            if (r.Contains("\"exceptionDetails\"") || r.Contains("\"isError\":true"))
            {
                Log("注入脚本返回错误：" + r);
                return;
            }
            _injected = true;
            Log("注入完成：" + r);
            StartMapPolling();

            // MV/MZ：同一条注入通道顺带装作弊面板（不写游戏文件）。
            await InjectCheatsAsync();
            await RestoreGameSpeedPreferenceAsync();
            await RunModifierTestHookAsync();
            Trace("开始刷统计");
              var statsTask = RefreshStatsAsync();
              if (await Task.WhenAny(statsTask, Task.Delay(8000)) == statsTask) { await statsTask; Trace("统计完成"); }
              else { Trace("统计超时（页面卡住）"); }
              Trace("进入 AutoTest");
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
    private async Task SendChunksAsync(string globalName, IReadOnlyDictionary<string, string> map)
    {
        if (_web is null || map.Count == 0) return;
        const int chunkSize = 1500;
        var buffer = new Dictionary<string, string>(chunkSize, StringComparer.Ordinal);
        var sent = 0;
        foreach (var kv in map)
        {
            buffer[kv.Key] = kv.Value;
            if (buffer.Count < chunkSize) continue;
            await FlushChunkAsync(globalName, buffer);
            sent += buffer.Count;
            buffer.Clear();
        }
        if (buffer.Count > 0) { await FlushChunkAsync(globalName, buffer); sent += buffer.Count; }
        Trace($"词典分块发送完成：{globalName} {sent} 条");
    }

    private async Task FlushChunkAsync(string globalName, Dictionary<string, string> buffer)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(buffer, new System.Text.Json.JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
        Trace("发送块 " + buffer.Count + " 条 → " + globalName);
        await _web!.CoreWebView2.ExecuteScriptAsync($"Object.assign({globalName}, {json});");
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
        _injected = false;
        try { _web.CoreWebView2.Reload(); Log("已请求重新加载"); } catch { }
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
        try { _server?.Dispose(); } catch { }
        _server = null;
        try { _web?.Dispose(); } catch { }
        _web = null;
    }
}
