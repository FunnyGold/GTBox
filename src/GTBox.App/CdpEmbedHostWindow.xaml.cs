using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using GTBox.Core;
using GTBox.Core.Covers;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Runtime;

namespace GTBox.App;

/// <summary>
/// Round120（T3-C 原型）：MZ/MV 原窗口 “CDP 注入 + 原 exe 窗口嵌入” 统一宿主。
/// 流程：ElectronRuntimeSession.StartAsync（带 --remote-debugging-port 启动原 exe）→ 注入译文/作弊面板 →
/// NativeEmbedSession.AttachExistingAsync（按 PID+HWND 附加）→ Embed(宿主窗口) → 悬浮层（运行/修改/状态，CDP 执行/回读）。
/// 关闭宿主窗口 = 结束本次启动的游戏进程（StopAsync killGame:true）；与 ElectronHostController “关工具栏=断开CDP游戏继续” 语义不同，原型单独明确。
/// </summary>
public partial class CdpEmbedHostWindow : Window
{
    private readonly GameEntry _game;
    private readonly RuntimeDictionary _dict;
    private string _log = "";
    private ElectronRuntimeSession? _session;
    private NativeEmbedSession? _embed;
    private ConstructivistHostOverlayWindow? _overlay;
    private bool _started;
    private bool _injected;
    private bool _translationOn;
    private bool _cheatInstalled;
    private string _cheatStatus = "";
    private string _stats = "";
    private bool _embedOk;
    private bool _embedFailed;
    private bool _hostClosed;
    private bool _closing;
    private bool _sessionStopped;
    private bool _fallbackMode;
    private int _port;

    public CdpEmbedHostWindow(GameEntry game, TranslationProject? project)
    {
        InitializeComponent();
        _game = game;
        _dict = project is null
            ? RuntimeDictionary.FromSegments(Array.Empty<Segment>())
            : RuntimeDictionary.FromSegments(project.Segments);
        Title = $"GTBox · {game.DisplayTitle}（CDP+嵌入）";
        Loaded += OnLoaded;
        Closed += OnClosed;
        SizeChanged += OnSizeChanged;
    }

    private void Log(string msg)
    {
        _log += $"[{DateTime.Now:HH:mm:ss}] {msg}\n";
        if (_log.Length > 12000) _log = _log[^12000..];
        try { GTBox.Core.Log.Info("MZ CDP 嵌入宿主：" + msg); } catch { }
    }

    private void RefreshOverlay()
    {
        if (_hostClosed) return;
        try { _overlay?.RefreshOverlay(); } catch { }
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_started) return;
        _started = true;
        try
        {
            Log("启动原 exe 并等待本机回环调试端口…");
            _port = ElectronRuntimeSession.FreePort();
            var session = await ElectronRuntimeSession.StartAsync(_game, _port, TimeSpan.FromSeconds(90));
            _session = session;
            Log($"已附加 CDP：{session.PageUrl}（端口 {_port}，PID {session.ProcessId}）");
            if (_dict.Count > 0)
            {
                await session.InjectAsync(_dict);
                _injected = true; _translationOn = true;
                Log($"译文注入完成（词典 {_dict.Count} 条）");
            }
            else Log("项目无译文：先只附加（翻译开关不可用）");
            if (ElectronRuntimeSession.IsMvMzEngine(_game))
            {
                try
                {
                    var cheat = await session.InjectCheatAsync();
                    _cheatInstalled = cheat.ok; _cheatStatus = cheat.message;
                    Log((cheat.ok ? "作弊面板已注入：" : "作弊面板未启用：") + cheat.message);
                }
                catch (Exception ex) { _cheatStatus = ex.Message; Log("作弊面板注入异常（不影响翻译）：" + ex.Message); }
            }

            // 找到游戏主窗口（NW.js 主进程的 Chrome_WidgetWin_1）
            var hwnd = IntPtr.Zero; var dl = DateTime.UtcNow.AddSeconds(15);
            while (DateTime.UtcNow < dl && !_hostClosed)
            {
                try { hwnd = WindowCapture.FindGameWindow(session.ProcessId); } catch { }
                if (hwnd == IntPtr.Zero)
                {
                    try { var h = session.MainWindowHandle; if (h != IntPtr.Zero && IsWindowVisible(h)) hwnd = h; } catch { }
                }
                if (hwnd != IntPtr.Zero) break;
                await Task.Delay(300);
            }
            if (hwnd == IntPtr.Zero) { _embedFailed = true; Log("嵌入失败：未找到游戏主窗口（游戏仍在独立窗口）"); RefreshOverlay(); return; }
            Log($"找到游戏主窗口 hwnd=0x{hwnd.ToInt64():X}");

            NativeEmbedSession embed;
            try { embed = await NativeEmbedSession.AttachExistingAsync(_game, TimeSpan.FromSeconds(10), default, session.ProcessId, hwnd); }
            catch (Exception ex) { _embedFailed = true; Log("嵌入前置失败（游戏仍在独立窗口）：" + ex.Message); RefreshOverlay(); return; }
            _embed = embed;
            var r = await Dispatcher.InvokeAsync(() =>
            {
                if (string.Equals(Environment.GetEnvironmentVariable("GTBOX_CDPEMBED_FORCE_FAIL"), "1", StringComparison.Ordinal))
                    return (false, "诊断强制嵌入失败（GTBOX_CDPEMBED_FORCE_FAIL=1）");
                var h = new WindowInteropHelper(this).Handle;
                if (h == IntPtr.Zero) return (false, "宿主窗口句柄尚未就绪");
                var rr = embed.Embed(h);
                if (rr.ok)
                {
                    try { embed.Resize(Math.Max(64, (int)ActualWidth), Math.Max(64, (int)ActualHeight)); } catch { }
                }
                return rr;
            });
            _embedOk = r.Item1;
            if (!r.Item1)
            {
                // 失败回退：游戏继续作为独立窗口运行；自动关闭宿主、断开 CDP（不结束本次启动的游戏进程）。
                _embedFailed = true; _fallbackMode = true;
                Log("嵌入失败（游戏仍在独立窗口）：" + r.Item2);
                Log("回退为独立窗口：关闭宿主但不结束游戏；断开 CDP 后游戏继续运行");
                try { GTBox.Core.Log.Info($"MZ CDP 嵌入宿主回退：{_game.DisplayTitle}：嵌入失败（{r.Item2}），将关闭宿主并断开 CDP，游戏继续运行（不结束进程；可改用仅打开/启动游戏后附加运行）"); } catch { }
                await Dispatcher.InvokeAsync(() => EnsureOverlay());
                _ = Task.Run(async () =>
                {
                    await Task.Delay(1600);
                    await Dispatcher.InvokeAsync(() => { _closing = true; try { Close(); } catch { } });
                });
                return;
            }
            Log($"已嵌入游戏窗口（gameHwnd=0x{hwnd.ToInt64():X}，{r.Item2}）");
            await Dispatcher.InvokeAsync(() => EnsureOverlay());
        }
        catch (Exception ex)
        {
            _embedFailed = true;
            Log("启动失败：" + ex.Message);
        }
        RefreshOverlay();
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_hostClosed || _embed is null || !_embed.IsEmbedded) return;
        var w = Math.Max(64, (int)ActualWidth); var h = Math.Max(64, (int)ActualHeight);
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try { if (!_hostClosed && _embed is { IsEmbedded: true }) _embed.Resize(w, h); } catch { }
        }), DispatcherPriority.Background);
    }

    private async void OnClosed(object? sender, EventArgs e)
    {
        if (_hostClosed) return;
        _hostClosed = true; _closing = true;
        try { _overlay?.Close(); } catch { }
        try { if (_embed is not null) { _embed.Detach(); _embed.Dispose(); } } catch { }
        _embed = null;
        var s = _session; _session = null;
        if (s is not null && !_sessionStopped)
        {
            _sessionStopped = true;
            try
            {
                if (_fallbackMode)
                {
                    await s.StopAsync(killGame: false);
                    Log("回退：已断开 CDP，游戏继续运行（未结束本次启动的游戏进程）");
                    try { GTBox.Core.Log.Info($"MZ CDP 嵌入宿主已关闭（回退）：{_game.DisplayTitle}（断开 CDP，游戏继续运行，未结束进程）"); } catch { }
                }
                else
                {
                    await s.StopAsync(killGame: true);
                    Log("已结束本次启动的游戏进程（关闭宿主）");
                }
            }
            catch { }
        }
        try { GTBox.Core.Log.Info($"MZ CDP 嵌入宿主已关闭：{_game.DisplayTitle}（{(_fallbackMode ? "回退：断开 CDP，游戏继续运行" : "结束本次启动的游戏")}）"); } catch { }
    }

    private void EnsureOverlay()
    {
        if (_overlay is not null || _hostClosed) return;
        try
        {
            _overlay = new ConstructivistHostOverlayWindow(this, HostArea, _game.Id, _game.DisplayTitle,
                "MV/MZ 原窗口 · CDP 注入 + 原窗口嵌入（实验）",
                BuildActions, OverlaySummary, OverlayDetails, () => _log, OverlayDiagnostics, OverlayCheatText,
                null, null, ExecuteModifierAsync, ReadModifierStateAsync, rgssModifier: false);
            _overlay.Show();
            _overlay.FollowHost();
            var created = _overlay;
            created.Closed += (_, _) =>
            {
                if (!ReferenceEquals(_overlay, created)) return;
                _overlay = null;
                if (_hostClosed || !IsLoaded || !IsVisible) return;
                try { Dispatcher.BeginInvoke(new Action(EnsureOverlay), DispatcherPriority.Background); } catch { }
            };
        }
        catch (Exception ex) { Log("悬浮面板创建失败：" + ex.Message); }
    }

    private IReadOnlyList<HostOverlayAction> BuildActions()
    {
        var hasDict = _dict.Count > 0;
        var can = _session is not null && !_closing && !_hostClosed;
        string toggleLabel = !hasDict ? "运行时翻译：无可用译文"
            : !_injected ? "运行时翻译：尚未就绪"
            : (_translationOn ? "运行时翻译：开（点击关闭）" : "运行时翻译：关（点击开启）");
        string toggleReason = !hasDict ? "还没有可用译文" : !_injected ? "尚未注入" : "当前不可用";
        return new List<HostOverlayAction>
        {
            new() { Label = toggleLabel, Category = "run", Visual = _translationOn ? "primary" : "normal", Enabled = can && hasDict && _injected, DisabledReason = toggleReason, Execute = ToggleTranslationAsync },
            new() { Label = "运行时统计", Category = "run", Enabled = can, DisabledReason = "会话尚未就绪", Execute = RefreshStatsAsync },
            new() { Label = "结束游戏（关闭宿主）", Category = "run", Visual = "danger", Enabled = !_closing, DisabledReason = "正在关闭", Confirm = "结束本次 GTBox 启动的游戏并关闭嵌入宿主窗口？", Execute = CloseHostAsync },
        };
    }

    private async Task ToggleTranslationAsync()
    {
        var s = _session;
        if (s is null || _dict.Count == 0 || !_injected || _closing) return;
        var target = !_translationOn;
        try
        {
            await s.ToggleAsync(target);
            _translationOn = target;
            Log(target ? "运行时翻译：开" : "运行时翻译：关（恢复原文）");
            RefreshOverlay();
        }
        catch (Exception ex) { Log("切换失败：" + ex.Message); }
    }

    private async Task RefreshStatsAsync()
    {
        var s = _session;
        if (s is null) return;
        try
        {
            _stats = (await s.StatsAsync()) ?? "";
            Log("运行时统计：" + _stats);
            var parsed = RuntimeInjectionReceipt.TryParseStats(_stats, out var st, out _) ? st : null;
            try
            {
                _overlay?.ShowToast(parsed is not null
                    ? $"运行时统计：hits={parsed.Hits} · misses={parsed.Misses} · 漏译 {parsed.MissTotal} 次 · 样本 {parsed.TopMisses.Count} 条"
                    : (string.IsNullOrWhiteSpace(_stats) ? "还没有统计" : _stats));
            }
            catch { }
            RefreshOverlay();
        }
        catch (Exception ex) { Log("读取统计失败：" + ex.Message); }
    }

    private Task CloseHostAsync()
    {
        _closing = true;
        try { Close(); } catch { }
        return Task.CompletedTask;
    }

    private async Task<(bool ok, string msg)> ExecuteModifierAsync(string action)
    {
        if (!ElectronRuntimeSession.IsMvMzEngine(_game)) return (false, "当前宿主不是 MV/MZ 引擎");
        var session = _session;
        if (session is null) return (false, "MZ CDP 会话尚未就绪");
        if (_closing || _hostClosed) return (false, "宿主正在关闭");
        try
        {
            var raw = await session.EvaluateStringAsync(MvMzModifier.BuildActionScript(action));
            var r = MvMzModifier.ParseActionResult(raw);
            Log($"修改器：{action} → {(r.ok ? r.message : "失败：" + r.message)}");
            try { GTBox.Core.Log.Info($"MZ CDP 悬浮层修改器：{_game.DisplayTitle}：{action} → {(r.ok ? "已执行" : "失败")}（{r.message}；悬浮层按钮→CdpEmbedHostWindow.ExecuteModifierAsync→CDP Runtime.evaluate；未写脚本/游戏文件）"); } catch { }
            RefreshOverlay();
            return r;
        }
        catch (Exception ex)
        {
            Log("修改器失败：" + ex.Message);
            try { GTBox.Core.Log.Warn($"MZ CDP 悬浮层修改器失败：{_game.DisplayTitle}：{action}：{ex.Message}"); } catch { }
            return (false, ex.Message);
        }
    }

    private async Task<RuntimeModifierState?> ReadModifierStateAsync()
    {
        if (!ElectronRuntimeSession.IsMvMzEngine(_game)) return null;
        var session = _session;
        if (session is null) return null;
        try
        {
            var raw = await session.EvaluateStringAsync(MvMzModifier.BuildStateScript());
            return MvMzModifier.ParseState(raw);
        }
        catch (Exception ex) { return new RuntimeModifierState { Ok = false, Error = ex.Message }; }
    }

    private string OverlaySummary()
    {
        if (_hostClosed || _closing) return "已关闭";
        if (_embedOk) return "已嵌入 · 运行中" + (_injected ? (_translationOn ? " · 运行时翻译中" : " · 运行时翻译已关闭（显示原文）") : "");
        if (_embedFailed) return "嵌入失败（游戏在独立窗口）";
        return "正在启动原 exe 并等待嵌入…";
    }

    private string OverlayDetails()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"引擎：{_game.EngineName}（{_game.EngineId}）");
        sb.AppendLine("宿主：MZ/MV 原窗口 · CDP 注入 + 原窗口嵌入（GTBox T3-C 原型）");
        sb.AppendLine("状态：" + OverlaySummary());
        sb.AppendLine($"端口：{_port} · PID：{_session?.ProcessId.ToString() ?? "—"} · 页面：{_session?.PageUrl ?? "—"}");
        sb.AppendLine($"词典：{_dict.Count} 条 · 运行时翻译：{(_dict.Count == 0 ? "无可用译文" : (_injected ? (_translationOn ? "开" : "关") : "未就绪"))}");
        sb.AppendLine("嵌入：IsEmbedded=" + (_embed?.IsEmbedded == true) + " gameHwnd=0x" + ((_embed?.GameHwnd ?? IntPtr.Zero).ToInt64().ToString("X")));
        sb.AppendLine("作弊面板：" + (_cheatInstalled ? "已注入（F8 开关；仅单机离线自有游戏；未写 plugins.js）" : (_cheatStatus.Length > 0 ? _cheatStatus : "未注入/页面未就绪")));
        sb.AppendLine("统计：" + (string.IsNullOrWhiteSpace(_stats) ? "暂无" : _stats));
        sb.AppendLine("目录：" + _game.RootDir);
        return sb.ToString().TrimEnd();
    }

    private string OverlayDiagnostics()
    {
        return "GTBox MZ CDP+嵌入宿主（T3-C 原型）\n时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
            + "\n游戏：" + _game.DisplayTitle + " / " + _game.Id + "\n" + OverlayDetails() + "\n------ 最近日志 ------\n" + _log;
    }

    private string OverlayCheatText()
    {
        return (_cheatInstalled
            ? "MV/MZ 原窗口 · CDP 注入 + 原窗口嵌入（实验）：上方“快速修改器”按钮经 CDP 在游戏页面内直接执行（等级/经验/游戏变速/战斗失败/金币+满血/预设等，状态由 CDP 回读）；也可按 F8 打开/关闭游戏内 GTBox 修改器面板（无敌/穿墙/不遇敌/始终冲刺/移速等）。作弊面板由 GTBox 运行时注入，不写 plugins.js/游戏文件；仅限单机离线自有游戏，实际效果随游戏/版本而异。\n\n"
            : "MV/MZ 原窗口 · CDP 注入 + 原窗口嵌入（实验）：当前未注入作弊面板（可能页面尚未就绪或注入失败，详见日志）；运行时翻译/统计仍可用。\n\n")
            + "关闭宿主窗口（或点击“结束游戏（关闭宿主）”）将结束本次由 GTBox 启动的游戏进程；悬浮层按钮/状态经 CDP 执行与回读。原窗口嵌入为 T3-C 原型，尚未覆盖输入/缩放/多轮等完整回归。";
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);
}
