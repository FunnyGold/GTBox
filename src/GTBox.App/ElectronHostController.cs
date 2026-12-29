using System.IO;
using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Runtime;

namespace GTBox.App;

/// <summary>
/// Electron/CDP 运行时宿主控制器（无 Window/XAML）：持有 ElectronRuntimeSession 与从零新前端的 ConstructivistHostOverlayWindow。
/// 游戏仍是独立窗口（Electron，或 G2.2 实验路径的 MV/MZ 原 exe 带本机回环 CDP 端口）；
/// 覆盖层只提供统一的悬浮按钮、三页签、状态/动作与危险确认，不嵌入、不改游戏文件。
/// </summary>
public sealed class ElectronHostController
{
    private const int MaxLogChars = 12000;
    private readonly GameEntry _game;
    private readonly bool _isMvMz;
    private readonly string _engineName;
    private readonly string _channelLabel;
    private readonly RuntimeDictionary _dict;
    private readonly ElectronWindowAnchor _anchor;
    private readonly ConstructivistHostOverlayWindow _overlay;
    private readonly bool _adoptExisting;
    private readonly int _attachPid;
    private readonly int _attachPort;
    private readonly string _attachPageUrl;
    private readonly string _attachTargetId;
    private readonly bool _attachConfigValid;

    private ElectronRuntimeSession? _session;
    private string _log = "";
    private string _lastError = "";
    private string _stats = "";
    private RuntimeInjectionStats? _parsedStats;
    private DateTimeOffset? _statsCapturedAt;
    private string _lastMissExportPath = "";
    private long _lastMissExportTotal;
    private int _lastMissExportSamples;
    private string _pageUrl = "";
    private int _port;
    private bool _starting = true;
    private bool _startFailed;
    private bool _injectionFailed;
    private bool _injected;
    private bool _translationEnabled;
    private bool _cheatInstalled;
    private string _cheatStatus = "";
    private bool _actionBusy;
    private bool _ending;
    private bool _closed;
    private bool _overlayClosed;
    private bool _started;

    /// <summary>当前打开的 Electron / MV/MZ（实验）悬浮宿主（与 RuntimeHostWindow.OpenWindows 同思路：同一游戏只开一个）。</summary>
    public static readonly List<ElectronHostController> OpenHosts = new();

    public GameEntry Game => _game;
    public bool AdoptedExisting => _adoptExisting;
    public bool IsClosed => _closed || _overlayClosed;
    public event EventHandler? Closed;

    public ElectronHostController(GameEntry game, TranslationProject? project, int attachExistingPid = 0, int attachExistingPort = 0,
        string? attachPageUrl = null, string? attachTargetId = null)
    {
        _game = game;
        _isMvMz = ElectronRuntimeSession.IsMvMzEngine(game);
        _engineName = _isMvMz ? "MV/MZ" : "Electron";
        _channelLabel = _isMvMz ? "MV/MZ 原窗口 · CDP 注入（实验）" : "Electron";
        _adoptExisting = attachExistingPid > 0 || attachExistingPort != 0 || !string.IsNullOrWhiteSpace(attachPageUrl);
        _attachConfigValid = attachExistingPid > 0 && attachExistingPort is >= 1 and <= 65535 && !string.IsNullOrWhiteSpace(attachPageUrl);
        _attachPid = _adoptExisting ? attachExistingPid : 0;
        _attachPort = _adoptExisting ? attachExistingPort : 0;
        _attachPageUrl = attachPageUrl ?? "";
        _attachTargetId = attachTargetId ?? "";
        _dict = project is null
            ? RuntimeDictionary.FromSegments(Array.Empty<Segment>())
            : RuntimeDictionary.FromSegments(project.Segments);
        _anchor = new ElectronWindowAnchor(game.RootDir ?? "");
        _overlay = new ConstructivistHostOverlayWindow(
            _anchor,
            game.Id,
            game.DisplayTitle,
            _adoptExisting
                ? (_isMvMz
                    ? "显式附加已运行 MV/MZ 原窗口 · CDP 注入（实验）（不嵌入/不启动/不改游戏文件）"
                    : "显式附加已运行 Electron · CDP 注入（不嵌入/不启动/不改游戏文件）")
                : (_isMvMz ? "MV/MZ 原窗口 · CDP 注入（实验）" : "Electron 独立窗口 · CDP 附加（不改游戏文件）"),
            BuildActions, OverlaySummary, OverlayDetails, () => _log,
            OverlayDiagnostics, OverlayCheatText,
            modifierExecute: ExecuteModifierAsync, modifierState: ReadModifierStateAsync);
        _overlay.Closed += OnOverlayClosed;
        // P1-A（M-2）：游戏自行退出/崩溃时锚点会触发 Closed；以前没人订阅 → 覆盖层和按钮一直留着。
        _anchor.Closed += OnGameExited;
    }

    public void Start()
    {
        if (_started || _closed) return;
        _started = true;
        _overlay.Show();
        if (!OpenHosts.Contains(this)) OpenHosts.Add(this);
        _ = StartAsync();
    }

    public void Activate()
    {
        if (_closed || _overlayClosed) return;
        try
        {
            _overlay.Show();
            _overlay.Activate();
        }
        catch { }
    }

    private async Task StartAsync()
    {
        try
        {
            ElectronRuntimeSession? session = null;
            if (_adoptExisting)
            {
                Log($"显式附加已运行 {_engineName}：PID {_attachPid}，端口 {_attachPort}（只连接本地调试端口注入；不嵌入、不启动、不写回）");
                Process? existing = null;
                try
                {
                    if (!_attachConfigValid) throw new InvalidOperationException("显式附加参数无效（需要 PID、1..65535 调试端口与确认页面）");
                    try { existing = Process.GetProcessById(_attachPid); }
                    catch { throw new InvalidOperationException($"进程 PID {_attachPid} 已不存在，无法附加。"); }
                    try
                    {
                        var actualPath = existing.MainModule?.FileName;
                        if (!string.IsNullOrWhiteSpace(actualPath) && !string.Equals(Path.GetFullPath(actualPath), Path.GetFullPath(_game.ExePath), StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException("PID 对应的可执行文件路径与游戏不符（可能已被复用），拒绝附加。");
                    }
                    catch (InvalidOperationException) { throw; }
                    catch { }
                    _port = _attachPort;
                    session = await ElectronRuntimeSession.ConnectExistingAsync(_game, existing, _attachPort, TimeSpan.FromSeconds(8),
                        ct: default, expectedPageUrl: _attachPageUrl, expectedTargetId: _attachTargetId);
                }
                catch (Exception ex)
                {
                    try { existing?.Dispose(); } catch { }
                    if (!_closed)
                    {
                        _startFailed = true;
                        Log("附加失败：" + ex.Message);
                        try { _overlay.ShowToast("附加失败：" + ex.Message, true); } catch { }
                        try { _overlay.SetEngineLabel("显式附加失败：未连接 CDP（详见日志或关闭工具栏）"); } catch { }
                        try { GTBox.Core.Log.Warn($"显式附加已运行 {_engineName} 失败：{_game.DisplayTitle}（PID {_attachPid}，端口 {_attachPort}）：{ex.Message}"); } catch { }
                    }
                    return;
                }
                if (_closed)
                {
                    await StopQuietlyAsync(session, killGame: false);
                    return;
                }
                _session = session;
                _pageUrl = session.PageUrl ?? "";
                _anchor.Bind(session.ProcessId, () => session.HasExited, () => session.MainWindowHandle);
                if (_closed) return;
                Log($"已显式附加：{_pageUrl}（PID {session.ProcessId}，端口 {_attachPort}）");
                try { GTBox.Core.Log.Info($"显式附加已运行 {_engineName}：{_game.DisplayTitle}（PID {session.ProcessId}，端口 {_attachPort}，页面 {_pageUrl}）；仅连接本地 CDP 注入运行时译文，不嵌入/不启动/不写回，断开附加不结束游戏。"); } catch { }
                goto Injection;
            }
            Log("启动游戏并等待调试端口…");
            var port = ElectronRuntimeSession.FreePort();
            _port = port;
            try
            {
                session = await ElectronRuntimeSession.StartAsync(_game, port, TimeSpan.FromSeconds(90));
            }
            catch (Exception ex)
            {
                if (!_closed)
                {
                    _startFailed = true;
                    Log("附加失败：" + ex.Message);
                    try { _overlay.SetEngineLabel(LaunchFailedLabel()); } catch { }
                }
                return;
            }

            // 等待期间覆盖层已关闭：只断开，不把会话挂到已销毁的 UI 上。
            if (_closed)
            {
                await StopQuietlyAsync(session, killGame: false);
                return;
            }

            _session = session;
            _pageUrl = session.PageUrl ?? "";
            _anchor.Bind(session.ProcessId, () => session.HasExited, () => session.MainWindowHandle);
            if (_closed) return;
            Log($"已附加：{_pageUrl}（端口 {port}）");

        Injection:
            var activeSession = session!;
            if (_dict.Count > 0)
            {
                try { await activeSession.InjectAsync(_dict); }
                catch (Exception ex)
                {
                    if (!_closed && ReferenceEquals(_session, activeSession))
                    {
                        _injectionFailed = true;
                        Log("注入失败：" + ex.Message);
                    }
                    return;
                }
                if (_closed || !ReferenceEquals(_session, activeSession)) return;
                _injected = true;
                _injectionFailed = false;
                _translationEnabled = true;
                Log("注入完成（词典 " + _dict.Count.ToString("N0") + " 条）");
            }
            else
            {
                Log("项目里还没有译文，先只附加；翻译开关不可用。");
            }

            if (_closed || !ReferenceEquals(_session, activeSession)) return;
            // MZ 实验路径：翻译注入后等待 Game_* 就绪，再分块下载/安装现有作弊面板（不写 plugins.js）；
            // 作弊面板失败只记诊断，不影响翻译/截图/统计。
            if (_isMvMz)
            {
                try
                {
                    var cheat = await activeSession.InjectCheatAsync();
                    if (_closed || !ReferenceEquals(_session, activeSession)) return;
                    _cheatInstalled = cheat.ok;
                    _cheatStatus = cheat.message;
                    Log((cheat.ok ? "作弊面板：" : "作弊面板未启用：") + cheat.message);
                    try { GTBox.Core.Log.Info($"MZ CDP 作弊面板：{_game.DisplayTitle}：{(cheat.ok ? "已注入" : "失败")} {cheat.message}"); } catch { }
                }
                catch (Exception ex)
                {
                    _cheatInstalled = false;
                    _cheatStatus = "作弊面板注入异常：" + ex.Message;
                    Log("作弊面板注入异常（不影响翻译）：" + ex.Message);
                }
            }
            await RefreshStatsCoreAsync(activeSession);
        }
        catch (Exception ex)
        {
            if (!_closed)
            {
                if (_session is null)
                {
                    _startFailed = true;
                    try { _overlay.SetEngineLabel(_adoptExisting ? "显式附加失败：未连接 CDP（详见日志或关闭工具栏）" : LaunchFailedLabel()); } catch { }
                }
                Log("启动失败：" + ex.Message);
            }
        }
        finally
        {
            _starting = false;
            RefreshOverlayIfOpen();
        }
    }

    private async Task ToggleTranslationAsync()
    {
        if (_actionBusy || _ending || _closed) return;
        var session = _session;
        if (session is null || _dict.Count == 0 || !_injected) return;
        var target = !_translationEnabled;
        _actionBusy = true;
        RefreshOverlayIfOpen();
        try
        {
            await session.ToggleAsync(target);
            if (_closed || !ReferenceEquals(_session, session)) return;
            // 只有 await 成功返回后才翻转 UI/缓存状态；异常时保持旧状态。
            _translationEnabled = target;
            Log(target ? "翻译：开" : "翻译：关（恢复原文）");
            await RefreshStatsCoreAsync(session);
            if (!_closed) _overlay.ShowToast(target ? "运行时翻译已开启" : "运行时翻译已关闭，已恢复原文");
        }
        catch (Exception ex)
        {
            if (!_closed)
            {
                Log("切换失败：" + ex.Message);
                _overlay.ShowToast("切换失败：" + ex.Message, true);
            }
        }
        finally
        {
            _actionBusy = false;
            RefreshOverlayIfOpen();
        }
    }

    private async Task RefreshStatsForActionAsync()
    {
        if (_actionBusy || _ending || _closed) return;
        var session = _session;
        if (session is null) return;
        _actionBusy = true;
        RefreshOverlayIfOpen();
        try
        {
            var ok = await RefreshStatsCoreAsync(session);
            if (_closed) return;
            if (!ok)
            {
                _overlay.ShowToast("读取统计失败，详见状态页日志", true);
                return;
            }
            // M3：回执现在带 topMisses（最多 50 条），Toast 只显示摘要，完整 JSON 仍在详情/诊断文本里。
            _overlay.ShowToast(_parsedStats is not null
                ? $"运行时统计：hits={_parsedStats.Hits} · misses={_parsedStats.Misses} · 漏译 {_parsedStats.MissTotal} 次 · 样本 {_parsedStats.TopMisses.Count} 条"
                : (string.IsNullOrWhiteSpace(_stats) ? "还没有统计" : _stats));
        }
        finally
        {
            _actionBusy = false;
            RefreshOverlayIfOpen();
        }
    }

    /// <summary>
    /// T3-A（2026-12-30）：MV/MZ 原窗口 CDP 注入路径的悬浮层“修改”页执行入口。
    /// 按钮（GTBox 自身 UI 真实点击）→ 悬浮层回调 → MvMzModifier.BuildActionScript → CdpClient Runtime.evaluate
    /// 在游戏页面内直接执行（不写 plugins.js/游戏文件、不重启游戏）；回执解析后落盘日志，状态由 ReadModifierStateAsync 回读。
    /// </summary>
    private async Task<(bool ok, string msg)> ExecuteModifierAsync(string action)
    {
        if (!_isMvMz) return (false, "当前宿主不是 MV/MZ 引擎，未接入快速修改器");
        var session = _session;
        if (session is null) return (false, "MZ CDP 会话尚未就绪");
        if (_ending || _closed) return (false, "宿主正在关闭");
        if (_actionBusy) return (false, "宿主正忙，请稍后再试");
        _actionBusy = true;
        try
        {
            var raw = await session.EvaluateStringAsync(MvMzModifier.BuildActionScript(action));
            var r = MvMzModifier.ParseActionResult(raw);
            Log($"修改器：{action} → {(r.ok ? r.message : "失败：" + r.message)}");
            try { GTBox.Core.Log.Info($"MZ CDP 悬浮层修改器：{_game.DisplayTitle}：{action} → {(r.ok ? "已执行" : "失败")}（{r.message}；悬浮层按钮→ElectronHostController.ExecuteModifierAsync→CDP Runtime.evaluate；未写脚本/游戏文件）"); } catch { }
            if (_closed) return r;
            RefreshOverlayIfOpen();
            return r;
        }
        catch (Exception ex)
        {
            Log("修改器失败：" + ex.Message);
            try { GTBox.Core.Log.Warn($"MZ CDP 悬浮层修改器失败：{_game.DisplayTitle}：{action}：{ex.Message}"); } catch { }
            return (false, ex.Message);
        }
        finally
        {
            _actionBusy = false;
            RefreshOverlayIfOpen();
        }
    }

    /// <summary>T3-A：读取 MV/MZ 真实状态（CDP Runtime.evaluate 返回 JSON；等级/经验/游戏变速/已修改计数）。</summary>
    private async Task<RuntimeModifierState?> ReadModifierStateAsync()
    {
        if (!_isMvMz) return null;
        var session = _session;
        if (session is null) return null;
        try
        {
            var raw = await session.EvaluateStringAsync(MvMzModifier.BuildStateScript());
            return MvMzModifier.ParseState(raw);
        }
        catch (Exception ex)
        {
            return new RuntimeModifierState { Ok = false, Error = ex.Message };
        }
    }

    private async Task<bool> RefreshStatsCoreAsync(ElectronRuntimeSession session)
    {
        try
        {
            var raw = await session.StatsAsync();
            if (_closed || !ReferenceEquals(_session, session)) return false;
            _stats = raw ?? "";
            _parsedStats = RuntimeInjectionReceipt.TryParseStats(_stats, out var parsed, out _) ? parsed : null;
            _statsCapturedAt = DateTimeOffset.Now;
            return true;
        }
        catch (Exception ex)
        {
            if (!_closed && ReferenceEquals(_session, session)) Log("读取统计失败：" + ex.Message);
            return false;
        }
    }

    /// <summary>
    /// M3：用最近一次真实 __gtboxStats() 回执生成可导出的漏译诊断 JSON。
    /// 只代表运行时实际走到且全部翻译链未命中的可见英文文案，不代表游戏全部英文。
    /// </summary>
    public string BuildMissDiagnostics()
        => BuildMissDiagnosticsReport(_game, _dict, _parsedStats, DateTimeOffset.Now, _statsCapturedAt);

    /// <summary>纯构建（不读会话/不写盘），便于自测与宿主复用。</summary>
    public static string BuildMissDiagnosticsReport(GameEntry game, RuntimeDictionary dict,
        RuntimeInjectionStats? stats, DateTimeOffset now, DateTimeOffset? statsCapturedAt = null)
    {
        MissDiagnostic[] misses = stats is null ? Array.Empty<MissDiagnostic>() : stats.TopMisses.ToArray();
        var report = new
        {
            version = 1,
            time = now.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz"),
            game = game.Id,
            title = game.DisplayTitle,
            engine = game.EngineName,
            engineId = game.EngineId,
            dictEntries = dict.Count,
            templateRules = dict.TemplateRules.Count,
            rejectedTemplates = dict.RejectedTemplates,
            statsAvailable = stats is not null,
            statsCapturedAt = statsCapturedAt?.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz"),
            missTotal = stats?.MissTotal ?? 0,
            topMisses = misses,
            note = "本报告只统计本次注入会话中运行时实际走到且全部翻译链未命中的可见英文文案：DOM 文本、title/aria-label/placeholder/alt 属性与 Canvas2D fillText/strokeText/measureText 入参；不包含隐藏或尚未渲染的文本、图片/WebGL/Canvas 纹理里的文字，也不代表游戏全部英文。missTotal 为未命中事件总次数（内部去重表满 200 条后仍累计），topMisses 只保留按次数降序（同次数按先见）的前 50 条去重样本，text 截断至 160 字符。页面重新加载或重新注入后运行时统计会从 0 重新开始，未导出的旧数据不会保留；建议在结束游玩前定期导出。"
        };
        return JsonSerializer.Serialize(report, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }) + "\n";
    }

    private async Task ExportMissDiagnosticsAsync()
    {
        if (_actionBusy || _ending || _closed) return;
        var session = _session;
        if (session is null) return;
        _actionBusy = true;
        RefreshOverlayIfOpen();
        try
        {
            // 导出前强制重读一次页面真实 stats，避免导出旧缓存。
            var ok = await RefreshStatsCoreAsync(session);
            if (_closed || !ReferenceEquals(_session, session)) return;
            if (!ok || _parsedStats is null)
            {
                Log("导出漏译诊断失败：未能读取或解析运行时统计");
                _overlay.ShowToast("导出漏译诊断失败：未能读取运行时统计，详见日志", true);
                return;
            }
            var now = DateTimeOffset.Now;
            var json = BuildMissDiagnostics();
            var dir = Path.Combine(AppPaths.DataDir, "diagnostics");
            Directory.CreateDirectory(dir);
            var safeId = new string(_game.Id.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch).ToArray());
            if (string.IsNullOrWhiteSpace(safeId)) safeId = "game";
            if (safeId.Length > 60) safeId = safeId[..60];
            var file = Path.Combine(dir, $"{safeId}-miss-{now:yyyyMMdd-HHmmss-fff}.json");
            File.WriteAllText(file, json, new UTF8Encoding(false));
            _lastMissExportPath = file;
            _lastMissExportTotal = _parsedStats.MissTotal;
            _lastMissExportSamples = _parsedStats.TopMisses.Count;
            Log($"漏译诊断已导出：{file}（missTotal={_lastMissExportTotal}，样本 {_lastMissExportSamples} 条）");
            _overlay.ShowToast($"漏译诊断已导出：\n{file}\n未命中 {_lastMissExportTotal} 次 · 样本 {_lastMissExportSamples} 条（上限 50）");
        }
        catch (Exception ex)
        {
            if (!_closed)
            {
                Log("导出漏译诊断失败：" + ex.Message);
                _overlay.ShowToast("导出漏译诊断失败：" + ex.Message, true);
            }
        }
        finally
        {
            _actionBusy = false;
            RefreshOverlayIfOpen();
        }
    }

    private async Task TakeScreenshotAsync()
    {
        if (_actionBusy || _ending || _closed) return;
        var session = _session;
        if (session is null) return;
        _actionBusy = true;
        RefreshOverlayIfOpen();
        try
        {
            var dir = Path.Combine(AppPaths.DataDir, "screenshots");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, $"{_game.Id}-electron-{DateTime.Now:yyyyMMdd-HHmmss}.png");
            await session.ScreenshotAsync(file);
            if (_closed || !ReferenceEquals(_session, session)) return;
            Log("截图已保存：" + file);
            _overlay.ShowToast("已保存：\n" + file);
        }
        catch (Exception ex)
        {
            if (!_closed)
            {
                Log("截图失败：" + ex.Message);
                _overlay.ShowToast("截图失败：" + ex.Message, true);
            }
        }
        finally
        {
            _actionBusy = false;
            RefreshOverlayIfOpen();
        }
    }

    private async Task EndGameAsync()
    {
        if (_ending || _closed) return;
        var session = Interlocked.Exchange(ref _session, null);
        if (session is null) return;
        _ending = true;
        _closed = true;
        _injected = false;
        _translationEnabled = false;
        try
        {
            if (_adoptExisting)
            {
                await session.StopAsync(killGame: false);
                Log("已断开附加（原游戏继续运行）");
            }
            else
            {
                await session.StopAsync(killGame: true);
                Log("已结束游戏");
            }
        }
        catch (Exception ex) { Log("结束失败：" + ex.Message); }
        finally { CloseOverlaySafely(); }
    }

    private async Task CloseToolbarAsync()
    {
        if (_ending || _overlayClosed) return;
        _ending = true;
        _closed = true;
        _injected = false;
        _translationEnabled = false;
        var session = Interlocked.Exchange(ref _session, null);
        if (session is not null)
        {
            try
            {
                await session.StopAsync(killGame: false);
                Log("已断开 CDP（游戏继续运行）");
            }
            catch (Exception ex) { Log("断开失败：" + ex.Message); }
        }
        CloseOverlaySafely();
    }

    /// <summary>Round109：仅打开游戏前断开此 GTBox Electron / MV/MZ（实验）注入宿主/覆盖层，绝不结束已有游戏进程（含 GTBox 启动/外部实例）。</summary>
    public async Task CloseForNormalLaunchAsync()
    {
        try
        {
            if (_closed || _overlayClosed) { return; }
            await CloseToolbarAsync();
        }
        catch { }
    }

    private void CloseOverlaySafely()
    {
        if (_overlayClosed) return;
        try { _overlay.Close(); } catch { }
    }

    private async void OnOverlayClosed(object? sender, EventArgs e)
    {
        if (_overlayClosed) return;
        _overlayClosed = true;
        _closed = true;
        _ending = true;
        _starting = false;
        _injected = false;
        _translationEnabled = false;
        OpenHosts.Remove(this);
        try { Closed?.Invoke(this, EventArgs.Empty); } catch { }
        // 覆盖层关闭（游戏自行退出/结束游戏/关闭工具栏/标题栏关闭）后把 GTBox 主界面还原并带回前台；
        // 独立游戏窗口退出后系统会把焦点交给其他程序，若不主动还原，主窗会留在后台像“关不掉”。
        try { NativeHostWindow.ReturnShellToFront(_overlay); } catch { }

        // 覆盖层关闭（包括游戏自行退出导致的关闭）：若还有会话，只断开 CDP，不结束游戏进程。
        // 结束游戏/关闭工具栏路径在 await 前已把 _session 取走，因此不会重复 StopAsync。
        var session = Interlocked.Exchange(ref _session, null);
        if (session is not null) await StopQuietlyAsync(session, killGame: false);
    }

    /// <summary>
    /// P1-A（M-2）：游戏进程自行退出（或崩溃）后：标记已结束、取消注入/翻译状态、立即收起覆盖层，
    /// 再仅断开 CDP（killGame:false——进程已不在，绝不结束任何其他进程）。
    /// </summary>
    private async void OnGameExited(object? sender, EventArgs e)
    {
        if (_closed || _overlayClosed || _ending) return;
        _ending = true;
        _closed = true;
        _starting = false;
        _injected = false;
        _translationEnabled = false;
        var session = Interlocked.Exchange(ref _session, null);
        Log("游戏已自行退出，覆盖层自动关闭");
        // 先关覆盖层（用户立即看到它收起、按钮不可再点），再清理会话。
        CloseOverlaySafely();
        if (session is not null) await StopQuietlyAsync(session, killGame: false);
    }

    private static async Task StopQuietlyAsync(ElectronRuntimeSession session, bool killGame)
    {
        try { await session.StopAsync(killGame); } catch { }
    }

    private void RefreshOverlayIfOpen()
    {
        if (_closed || _overlayClosed) return;
        try { _overlay.RefreshOverlay(); } catch { }
    }

    private void Log(string msg)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {msg}\n";
        _log += line;
        if (_log.Length > MaxLogChars) _log = _log[^MaxLogChars..];
        if (msg.Contains("失败") || msg.Contains("错误") || msg.Contains("异常") || msg.Contains("超时"))
            _lastError = line.Trim();
    }

    private IReadOnlyList<HostOverlayAction> BuildActions()
    {
        var hasDict = _dict.Count > 0;
        var canUseSession = _session is not null && !_ending && !_actionBusy && !_closed;
        var on = _translationEnabled;
        var canTranslate = canUseSession && hasDict && _injected;

        string toggleLabel = !hasDict
            ? "运行时翻译：无可用译文"
            : !_injected
                ? "运行时翻译：尚未就绪"
                : (on ? "运行时翻译：开（点击关闭）" : "运行时翻译：关（点击开启）");
        string toggleReason = !hasDict
            ? "还没有可用译文：先提取并翻译/导入"
            : !_injected
                ? (_startFailed ? "附加失败，详见状态页日志"
                    : _injectionFailed ? "注入失败，详见状态页日志"
                    : _starting ? "正在注入运行时翻译"
                    : "尚未注入，详见状态页日志")
                : SessionDisabledReason();

        return new List<HostOverlayAction>
        {
            new()
            {
                Label = toggleLabel, Category = "run", Visual = on ? "primary" : "normal",
                Enabled = canTranslate, DisabledReason = toggleReason, Execute = ToggleTranslationAsync
            },
            new()
            {
                Label = "运行时统计", Category = "run", Enabled = canUseSession,
                DisabledReason = SessionDisabledReason(), Execute = RefreshStatsForActionAsync
            },
            new()
            {
                Label = "导出漏译诊断", Category = "state", AutomationId = "ExportMissDiagnosticsButton",
                Enabled = canUseSession, DisabledReason = SessionDisabledReason(), Execute = ExportMissDiagnosticsAsync
            },
            new()
            {
                Label = "截图", Category = "run", Enabled = canUseSession,
                DisabledReason = SessionDisabledReason(), Execute = TakeScreenshotAsync
            },
            _adoptExisting ? new()
            {
                Label = "断开附加", Category = "run", Visual = "danger", Enabled = canUseSession,
                DisabledReason = SessionDisabledReason(),
                Confirm = "只断开 CDP / 停止运行时翻译，不会结束你已经打开的游戏。\n\n确定断开附加吗？", Execute = EndGameAsync
            } : new()
            {
                Label = "结束游戏", Category = "run", Visual = "danger", Enabled = canUseSession,
                DisabledReason = SessionDisabledReason(), Confirm = "结束游戏进程？", Execute = EndGameAsync
            },
            new()
            {
                Label = "关闭工具栏", Category = "run", Enabled = !_ending && !_overlayClosed,
                DisabledReason = _ending ? "正在关闭" : "已关闭",
                Confirm = ElectronOverlayCopy.CloseToolbarConfirm(_adoptExisting, _startFailed),
                Execute = CloseToolbarAsync
            }
        };
    }

    private string SessionDisabledReason()
    {
        if (_ending) return "正在关闭";
        if (_startFailed) return "附加失败，详见状态页日志";
        if (_session is null) return _starting ? (_adoptExisting ? $"正在连接已运行 {_engineName} 调试端口" : "正在启动游戏并等待 CDP 附加") : "游戏尚未附加";
        if (_actionBusy) return "正在处理上一个操作";
        return "当前不可用";
    }

    /// <summary>启动/附加失败时的引擎标签：Electron 保持原文，MV/MZ 明确是实验路径并提示可回退。</summary>
    private string LaunchFailedLabel()
        => _isMvMz
            ? "MV/MZ 原窗口 · CDP 注入（实验）失败：未建立 CDP 连接。若旧版 NW.js 不支持调试端口，请关闭工具栏后改用「嵌入模式」或「仅打开游戏」（详见日志）"
            : "Electron 启动/附加失败：未建立 CDP 连接（详见日志或关闭工具栏）";

    private string OverlaySummary()
    {
        if (_closed || _overlayClosed || _ending) return _adoptExisting ? "已断开附加" : "已结束";
        if (_startFailed) return "附加失败";
        if (_starting)
            return _session is null
                ? (_adoptExisting
                    ? $"正在连接已运行 {_engineName} 的调试端口…"
                    : (_isMvMz ? "正在启动 MV/MZ 原窗口并等待本机回环调试端口…" : "正在启动 Electron 游戏并等待调试端口…"))
                : (_dict.Count == 0 ? "已附加 · 正在读取统计…" : "已附加 · 正在注入运行时翻译…");
        if (_injectionFailed) return "已附加 · 注入失败";
        if (_dict.Count == 0) return "已附加 · 未加载译文（先只附加）";
        if (!_injected) return "已附加 · 尚未注入";
        return _translationEnabled ? "已附加 · 运行时翻译中" : "已附加 · 运行时翻译已关闭（显示原文）";
    }

    private string OverlayDetails()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"引擎：{_game.EngineName}（{_game.EngineId}）");
        sb.AppendLine(_isMvMz
            ? (_adoptExisting
                ? "宿主：MV/MZ 原窗口 · CDP 注入（实验）· 显式附加已运行实例（不嵌入/不启动/不写回）"
                : "宿主：MV/MZ 原窗口 · CDP 注入（实验）· 由 GTBox 启动原 exe 并附带本机回环调试端口（不嵌入/不改游戏文件）")
            : (_adoptExisting
                ? "宿主：Electron 独立窗口 · 显式附加已运行实例（CDP 注入，不嵌入/不启动/不写回）"
                : "宿主：Electron 独立窗口 · CDP 附加注入（不改游戏文件）"));
        sb.AppendLine("状态：" + OverlaySummary());
        sb.AppendLine("最后错误：" + (string.IsNullOrWhiteSpace(_lastError) ? "无" : _lastError));
        sb.AppendLine("端口：" + (_port > 0 ? _port.ToString() : "—"));
        sb.AppendLine("页面：" + (string.IsNullOrWhiteSpace(_pageUrl) ? "—" : _pageUrl));
        sb.AppendLine($"词典：{_dict.Count:N0} 条 · 运行时翻译：{(_dict.Count == 0 ? "无可用译文" : (_injected ? (_translationEnabled ? "开" : "关") : "未就绪"))}");
        sb.AppendLine(_isMvMz
            ? "能力：运行 ✓ · 翻译 " + (_dict.Count > 0 ? "✓" : "—") + " · 截图 ✓ · 作弊面板 " + (_cheatInstalled ? "✓（F8）" : "—") + " · 实时地图 —"
            : "能力：运行 ✓ · 翻译 " + (_dict.Count > 0 ? "✓" : "—") + " · 截图 ✓ · 修改器 — · 实时地图 —");
        if (_isMvMz)
            sb.AppendLine("作弊面板：" + (_cheatInstalled ? "已注入（F8 开关；仅单机离线自有游戏；未写 plugins.js）" : string.IsNullOrWhiteSpace(_cheatStatus) ? "未注入/页面未就绪" : _cheatStatus));
        sb.AppendLine(_isMvMz
            ? (_adoptExisting
                ? "提示：显式附加仅连接已运行 MV/MZ 原窗口的 --remote-debugging-port 本机回环调试端口注入运行时译文（可开关）；不嵌入、不改文件、不启动新进程；断开附加不会结束游戏。"
                : "提示：MV/MZ 实验路径——由 GTBox 启动原 exe 并附带 --remote-debugging-port 与 --remote-debugging-address=127.0.0.1，通过 CDP 注入运行时译文（可开关）；仅接受本机 127.0.0.1 的 http 页面、游戏目录内的 file 页面或 chrome-extension://…/index.html。若旧版 NW.js 不支持这些端口参数会明确失败（并结束本次 GTBox 启动的进程），请改用「嵌入模式」或「仅打开游戏」。")
            : (_adoptExisting
                ? "提示：显式附加仅连接已运行 Electron 的 --remote-debugging-port 本地调试端口注入运行时译文（可开关）；不嵌入、不改文件、不启动新进程；断开附加不会结束游戏。日区启动仅对 GTBox 新建进程生效，附加不适用。"
                : "提示：仅支持由 GTBox 启动的实例；已有游戏实例请先退出，且游戏需支持 --remote-debugging-port。"));
        sb.AppendLine("统计：" + (string.IsNullOrWhiteSpace(_stats) ? "暂无" : _stats));
        if (_parsedStats is not null)
        {
            sb.AppendLine($"漏译诊断：未命中 {_parsedStats.MissTotal:N0} 次 · 去重样本 {_parsedStats.TopMisses.Count} 条（回执上限 50）· 读取于 {_statsCapturedAt:HH:mm:ss}");
            foreach (var m in _parsedStats.TopMisses.Take(5))
                sb.AppendLine($"  · [{m.Source}] ×{m.Count} {(m.Text.Length > 80 ? m.Text[..80] + "…" : m.Text)}");
            if (_parsedStats.TopMisses.Count > 5) sb.AppendLine($"  · …其余 {_parsedStats.TopMisses.Count - 5} 条请点击“导出漏译诊断”");
        }
        else
        {
            sb.AppendLine("漏译诊断：暂无统计（附加并注入后点“导出漏译诊断”即可保存 JSON）");
        }
        if (!string.IsNullOrWhiteSpace(_lastMissExportPath))
            sb.AppendLine($"上次漏译诊断导出：{_lastMissExportPath}（missTotal={_lastMissExportTotal}，样本 {_lastMissExportSamples} 条）");
        sb.AppendLine("目录：" + _game.RootDir);
        return sb.ToString().TrimEnd();
    }

    private string OverlayDiagnostics()
    {
        var sb = new StringBuilder();
        sb.AppendLine(_isMvMz
            ? "GTBox MV/MZ 原窗口 · CDP 注入（实验）· 悬浮工具栏诊断信息"
            : "GTBox Electron 悬浮工具栏 · 诊断信息");
        sb.AppendLine("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine("版本：" + (System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "?"));
        sb.AppendLine("游戏：" + _game.DisplayTitle + " / " + _game.Id);
        sb.AppendLine(OverlayDetails());
        sb.AppendLine("------ 最近日志 ------");
        sb.AppendLine(_log);
        return sb.ToString();
    }

    private string OverlayCheatText()
    {
        if (_isMvMz)
        {
            return (_cheatInstalled
                ? "MV/MZ 原窗口 · CDP 注入（实验）：上方“快速修改器”按钮经 CDP 在游戏页面内直接执行（等级/经验/游戏变速/战斗失败/金币+满血/预设等，状态由 CDP 回读）；也可按 F8 打开/关闭游戏内 GTBox 修改器面板（无敌/穿墙/不遇敌/始终冲刺/移速等）。作弊面板由 GTBox 运行时注入，不写 plugins.js/游戏文件；仅限单机离线自有游戏，实际效果随游戏/版本而异。\n\n"
                : "MV/MZ 原窗口 · CDP 注入（实验）：当前未注入作弊面板（可能页面尚未就绪或注入失败，详见日志）；运行时翻译/统计/截图仍可用。\n\n") +
                "这里的翻译/作弊面板通过 CDP 注入到由 GTBox 启动的原窗口，不改写游戏文件；关闭工具栏只断开 CDP，游戏继续运行。实时地图尚未接入 MZ 原窗口实验路径。";
        }
        return _channelLabel + " 通道当前只提供运行时翻译、统计、截图与诊断，未接入修改器或实时地图。\n\n" +
               (_adoptExisting
                   ? $"这里的翻译通过 CDP 注入到显式附加的已运行 {_engineName} 窗口（--remote-debugging-port），不改写游戏文件，断开附加不会结束游戏。"
                   : "这里的翻译通过 CDP 注入到由 GTBox 启动的游戏窗口，不改写游戏文件。");
    }
}

/// <summary>Round58b：Electron 悬浮层文案纯策略（失败态关闭工具栏确认不谎称“游戏会继续运行”）。</summary>
internal static class ElectronOverlayCopy
{
    public const string CloseToolbarConfirmDefault = "关闭后将仅断开 CDP 连接，游戏会继续运行，运行时翻译也会停止。\n\n确定关闭悬浮工具栏吗？";
    public const string CloseToolbarConfirmAttachFailed = "附加失败：当前未建立 CDP 连接，也不会启动、结束或改动任何游戏进程。\n\n确定关闭悬浮工具栏吗？";

    public static string CloseToolbarConfirm(bool adoptExisting, bool startFailed)
        => startFailed ? CloseToolbarConfirmAttachFailed : CloseToolbarConfirmDefault;
}
