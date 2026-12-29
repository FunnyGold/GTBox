using System.Windows;
using GTBox.Core.Models;
using GTBox.Core.Runtime;
using GTBox.Core.Storage;

namespace GTBox.App;

public sealed partial class MainViewModel
{
    private AsyncRelayCommand? _runInHost;

    /// <summary>在 GTBox 里直接运行游戏（运行时宿主）：Twine 单 HTML / MV-MZ 本地服务。</summary>
    public AsyncRelayCommand RunInHostCommand =>
        _runInHost ??= new AsyncRelayCommand(RunInHostAsync, () => SelectedGame is not null && !Busy && CanRunInHost);

    public bool CanRunInHost =>
        SelectedGame is not null && RuntimeHostPlanner.Plan(SelectedGame).Supported;

    public string RunInHostTip =>
        SelectedGame is null ? "先选中游戏" : RuntimeHostPlanner.Plan(SelectedGame).Reason;

    /// <summary>
    /// 「运行」按钮的文案：按这个游戏的运行方式显示。
    /// 以前写死「运行（注入）」，可 Unity/Godot/原生引擎其实是"嵌入"，看着像走错了路。
    /// </summary>
    public string RunHostLabel
    {
        get
        {
            if (SelectedGame is null) return "▶ 运行";
            var mode = RuntimeHostPlanner.Plan(SelectedGame).Mode;
            return mode switch
            {
                RuntimeHostMode.WebFile or RuntimeHostMode.StaticHttp => "▶ 运行（注入）",
                RuntimeHostMode.CdPAttach => "▶ 运行（CDP）",
                RuntimeHostMode.Embed => "▶ 运行（嵌入）",
                _ => "▶ 运行"
            };
        }
    }

    private Task RunInHostAsync() => RunInHostCoreAsync(false);

    /// <summary>游戏库卡片「注入运行」：不要求已有译文，不写回译文、不弹翻译提示，直接走运行时注入/嵌入。</summary>
    public async Task InjectRunAsync(GameEntry game)
    {
        if (game is null || Busy) return;
        SelectedGame = game;
        // 异步项目加载模式下：等当前选择的项目读取完成再启动宿主（加载中先不弹旧/空项目）。
        if (_loadProjectsInBackground)
        {
            await WaitForProjectLoadAsync();
            if (!ReferenceEquals(SelectedGame, game) || IsProjectLoading) return;
        }
        await RunInHostCoreAsync(true);
    }

    /// <summary>Round108：「附加运行/注入…」——已有运行实例优先显式附加（不重启/不结束原游戏）；无运行候选/普通双击无调试端口时由 GTBox 正常启动并注入。</summary>
    public async Task AttachExistingGameAsync(GameEntry game) => await AttachRunningGameAsync(game, explicitOnly: true);

    public async Task AttachRunningGameAsync(GameEntry game, bool explicitOnly = false)
    {
        if (game is null || Busy) return;
        SelectedGame = game;
        if (_loadProjectsInBackground)
        {
            await WaitForProjectLoadAsync();
            if (!ReferenceEquals(SelectedGame, game) || IsProjectLoading) return;
        }
        var plan = RuntimeHostPlanner.Plan(game);
        if (plan.Mode == RuntimeHostMode.CdPAttach)
        {
            await AttachRunningElectronAsync(game, explicitOnly);
            return;
        }
        if (!NativeEmbedSession.SupportsExplicitAttach(plan.Mode))
        {
            if (!explicitOnly && plan.Supported)
            {
                await FallbackStartFromAttachAsync(game, "该引擎不使用原生窗口附加，将按 GTBox 正常启动/注入流程处理");
                return;
            }
            Ui.Info("该引擎当前不支持显式「附加到已打开的游戏…」" + (plan.Supported ? "（可使用嵌入模式或仅打开游戏）。" : "。") + "\n\n" +
                "原因：" + (plan.Supported ? $"该引擎（{game.EngineName}）不支持接管已打开的原生窗口" : plan.Reason) + "\n\n本次未启动、未结束、未改动任何游戏进程。");
            return;
        }
        // 先去重：GTBox 自己已打开的宿主其游戏窗口是子窗，不在顶层候选扫描中；必须先激活已有宿主的同一游戏。
        if (NativeHostWindow.TryActivateOpenHost(game.Id))
        {
            StatusText = $"该游戏已有打开的宿主窗口，已切到前台：{game.DisplayTitle}";
            Ui.Info("已有打开的宿主窗口，已切到前台，不会重复附加。");
            return;
        }
        var candidates = NativeEmbedSession.FindRunningCandidates(game);
        if (candidates.Count == 0)
        {
            if (explicitOnly)
            {
                Ui.Info("未检测到正在运行的游戏窗口。\n\n本入口只附加已经打开的同款游戏实例，不会自动启动、结束或改动任何游戏进程（也可能当前权限无法枚举进程/窗口）。\n如需启动游戏，请选择「嵌入模式」或「仅打开游戏」。");
                return;
            }
            await FallbackStartFromAttachAsync(game, "未检测到正在运行的游戏窗口（也可能当前权限无法枚举）");
            return;
        }
        var list = string.Join("\n", candidates.Select((c, i) =>
            $"{i + 1}. PID {c.Pid} · {c.Title}" + (c.StartedAt is { } t ? $" · 启动于 {t:HH:mm:ss}" : "")));
        var engineId = (game.EngineId ?? "").ToLowerInvariant();
        var runtimeNote = engineId is "unity" or "godot" or "renpy" or "vxace"
            ? "该引擎的运行时译文通常依赖启动前准备/写回；单纯附加不会注入译文。"
            : "如译文尚未写回，运行中的游戏不会因附加而自动出现译文。";
        if (game.RunInJapanese)
            runtimeNote += "\n日区启动只对 GTBox 新建的进程生效，附加已运行实例不适用日区启动。";
        var ok = Ui.Confirm(AttachConfirmCopy.Build(list, runtimeNote));
        if (!ok || !ReferenceEquals(SelectedGame, game)) return;
        if (NativeHostWindow.TryActivateOpenHost(game.Id))
        {
            StatusText = $"该游戏已有打开的宿主窗口，已切到前台：{game.DisplayTitle}";
            Ui.Info("已有打开的宿主窗口，已切到前台，不会重复附加。");
            return;
        }
        var candidate = candidates[0];
        // 把用户确认的具体 PID/HWND 交给宿主：宿主只附加这个实例，实例消失/窗口变化则失败关闭，绝不改附其它候选或启动新进程。
        var native = new NativeHostWindow(game, null, null, adoptExistingOnly: true, attachPid: candidate.Pid, attachHwnd: candidate.WindowHandle) { Owner = Application.Current?.MainWindow };
        native.Show();
        StatusText = $"正在附加运行中游戏：{game.DisplayTitle}（仅接管窗口，PID {candidate.Pid}）";
    }

    private async Task<bool> SelectGameForRunAsync(GameEntry game)
    {
        if (game is null || Busy) return false;
        SelectedGame = game;
        if (_loadProjectsInBackground)
        {
            await WaitForProjectLoadAsync();
            if (!ReferenceEquals(SelectedGame, game) || IsProjectLoading) return false;
        }
        return ReferenceEquals(SelectedGame, game);
    }

    /// <summary>Round109 运行方式1「嵌入模式」：仅非 Electron 的可嵌入引擎（Embed/WebFile/StaticHttp）走 GTBox 宿主内运行；不写回。</summary>
    public async Task RunInEmbedModeAsync(GameEntry game)
    {
        if (game is null || Busy) return;
        var plan = RuntimeHostPlanner.Plan(game);
        if (plan.Mode == RuntimeHostMode.CdPAttach)
        {
            Ui.Info("Electron 引擎不支持「嵌入模式」：它使用独立游戏窗口，请选择「启动游戏后附加运行」或「仅打开游戏」。");
            return;
        }
        if (!plan.Supported)
        {
            Ui.Info("该引擎当前不支持嵌入模式：" + plan.Reason + "\n\n未启动新进程、未改动任何游戏文件。");
            return;
        }
        if (!await SelectGameForRunAsync(game)) return;
        await RunInHostCoreAsync(true);
        if (ReferenceEquals(SelectedGame, game)) StatusText = "嵌入模式（GTBox 窗口内运行 + 运行时注入）：" + game.DisplayTitle;
    }

    /// <summary>
    /// Round121（T3-C 产品化）：运行方式「启动游戏后注入并嵌入（MZ 实验）」——打开统一宿主原型 CdpEmbedHostWindow：
    /// 原 exe 带调试端口启动 → CDP 注入译文/作弊面板 → NativeEmbedSession 嵌入原窗口 → 宿主 + 悬浮层。
    /// 仅 MZ 原 exe（StaticHttp 规划 + exe 存在）启用；其它引擎诚实提示不启动。
    /// </summary>
    public async Task LaunchAndAttachEmbedAsync(GameEntry game)
    {
        if (game is null || Busy) return;
        var plan = RuntimeHostPlanner.Plan(game);
        var isMz = string.Equals(game.EngineId, "mz", StringComparison.OrdinalIgnoreCase);
        var exeExists = !string.IsNullOrWhiteSpace(game.ExePath) && System.IO.File.Exists(game.ExePath);
        if (!(isMz && plan.Mode == RuntimeHostMode.StaticHttp && exeExists))
        {
            Ui.Info((!isMz
                ? "“启动游戏后注入并嵌入”实验路径仅开放 MZ 原 exe；请选择嵌入模式、启动游戏后附加运行或仅打开游戏。"
                : !plan.Supported ? "当前规划不支持：" + plan.Reason
                : !exeExists ? "找不到游戏可执行文件，无法由 GTBox 启动原 exe 后注入并嵌入。"
                : "当前运行规划不支持“启动游戏后注入并嵌入”。")
                + "\n\n本次未启动、未结束、未改动任何游戏进程。");
            return;
        }
        if (!await SelectGameForRunAsync(game)) return;
        var existing = ElectronHostController.OpenHosts.FirstOrDefault(h => h.Game.Id == game.Id && !h.IsClosed);
        if (existing is not null)
        {
            existing.Activate();
            StatusText = $"启动游戏后注入并嵌入（MZ 实验）：{game.DisplayTitle}（已有附加宿主打开）";
            return;
        }
        var project = Project;
        if (project is null)
        {
            GameStorage.SetActiveGame(game.Id, game.RootDir);
            await ProjectSaveQueue.FlushAsync(game.Id);
            if (!ReferenceEquals(SelectedGame, game)) return;
            project = await Task.Run(() => ProjectStore.Load(game.Id));
            if (!ReferenceEquals(SelectedGame, game)) return;
        }
        var win = new CdpEmbedHostWindow(game, project) { Owner = Application.Current?.MainWindow };
        win.Show();
        StatusText = $"启动游戏后注入并嵌入（MZ 实验；CDP 注入 + 原窗口嵌入）：{game.DisplayTitle}";
    }

    /// <summary>
    /// Round109 运行方式2「启动游戏后附加运行」：Electron CdPAttach，以及 G2.2 实验路径 MV/MZ 原 exe（NW.js）——
    /// GTBox 启动独立窗口 + 本机回环 CDP 注入 + Topmost [GT] 工具栏；嵌入模式默认不变。
    /// </summary>
    public async Task LaunchAndAttachAsync(GameEntry game)
    {
        if (game is null || Busy) return;
        var plan = RuntimeHostPlanner.Plan(game);
        var isMvMz = ElectronRuntimeSession.IsMvMzEngine(game);
        var isMz = string.Equals(game.EngineId, "mz", StringComparison.OrdinalIgnoreCase);
        var exeExists = !string.IsNullOrWhiteSpace(game.ExePath) && System.IO.File.Exists(game.ExePath);
        var allowed = plan.Mode == RuntimeHostMode.CdPAttach
            || (isMz && plan.Mode == RuntimeHostMode.StaticHttp && exeExists);
        if (!allowed)
        {
            Ui.Info(isMvMz
                ? (isMz ? "MZ 实验路径不可用：" : "MV 原 exe CDP 附加暂未开放（已核实播种狂魔为文件存档，但该旧版 NW.js 不开放调试端口；待版本化 loader/native 后备）；")
                  + (!isMz ? "" : !plan.Supported ? plan.Reason : !exeExists ? "找不到游戏可执行文件，无法由 GTBox 启动原 exe 后附加" : "当前运行规划不是本地静态服务")
                  + "\n\n请选择嵌入模式或仅打开游戏；本次未启动、未结束、未改动任何游戏进程。"
                : "该引擎不支持由 GTBox 独立启动后通过 CDP/运行时附加注入；请选择嵌入模式或仅打开游戏。");
            return;
        }
        if (!await SelectGameForRunAsync(game)) return;
        var existing = ElectronHostController.OpenHosts.FirstOrDefault(h => h.Game.Id == game.Id && !h.IsClosed);
        if (existing is not null)
        {
            existing.Activate();
            StatusText = isMvMz
                ? $"MV/MZ 原窗口 · CDP 注入（实验）：{game.DisplayTitle}（已打开）"
                : $"Electron 悬浮工具栏：{game.DisplayTitle}（已打开）";
            return;
        }
        var project = Project;
        if (project is null)
        {
            GameStorage.SetActiveGame(game.Id, game.RootDir);
            await ProjectSaveQueue.FlushAsync(game.Id);
            if (!ReferenceEquals(SelectedGame, game)) return;
            project = await Task.Run(() => ProjectStore.Load(game.Id));
            if (!ReferenceEquals(SelectedGame, game)) return;
        }
        var host = new ElectronHostController(game, project);
        host.Start();
        StatusText = isMvMz
            ? $"启动游戏后附加运行（MV/MZ 原窗口 · CDP 注入，实验；GTBox 启动原 exe + 本机回环调试端口）：{game.DisplayTitle}"
            : $"启动游戏后附加运行（GTBox 启动独立窗口 + CDP 运行时注入）：{game.DisplayTitle}";
    }

    /// <summary>Round109「仅打开游戏（无注入）」：先安全断开同游戏 GTBox 注入宿主/工具栏（绝不杀外部游戏），再复用现有普通启动路径（RunInJapanese/工作目录/去ELECTRON_RUN_AS_NODE，不带调试参数）。</summary>
    public async Task OpenGameNormallyAsync(GameEntry game)
    {
        if (game is null || Busy) return;
        foreach (var h in ElectronHostController.OpenHosts.Where(h => h.Game.Id == game.Id && !h.IsClosed).ToList())
        {
            try { await h.CloseForNormalLaunchAsync(); } catch { }
        }
        foreach (var w in RuntimeHostWindow.OpenWindows.Where(w => string.Equals(w.Game.Id, game.Id, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            try { w.Close(); } catch { }
        }
        NativeHostWindow.CloseHostsForGame(game.Id);
        if (SelectedGame is null || !string.Equals(SelectedGame.Id, game.Id, StringComparison.OrdinalIgnoreCase))
        {
            SelectedGame = game;
            if (_loadProjectsInBackground)
            {
                await WaitForProjectLoadAsync();
                if (!ReferenceEquals(SelectedGame, game)) return;
            }
        }
        var ok = await LaunchGameOnlyAsync(game);
        if (ok) StatusText = "仅打开游戏（无注入）：" + game.DisplayTitle;
    }

    /// <summary>Round108：附加入口无运行实例时的统一回退——调用现有正常启动/注入路径，不弹写回确认、不启动不支持的引擎。</summary>
    private async Task FallbackStartFromAttachAsync(GameEntry game, string reason)
    {
        var plan = RuntimeHostPlanner.Plan(game);
        if (!plan.Supported)
        {
            Ui.Info("该引擎当前不支持由 GTBox 启动并注入运行时翻译：" + plan.Reason + "\n\n未启动新进程、未改动任何游戏文件。");
            return;
        }
        StatusText = "未检测到已运行实例，正在由 GTBox 启动并注入：" + game.DisplayTitle;
        await RunInHostCoreAsync(true);
        if (!ReferenceEquals(SelectedGame, game)) return;
        StatusText = "未检测到已运行实例，已由 GTBox 启动并注入：" + game.DisplayTitle;
        var jp = game.RunInJapanese ? "\n本次由 GTBox 启动，按现有正常启动流程使用日区启动设置（内置 WebView2 宿主或已运行实例附加不适用日区启动）。" : "";
        Ui.Info("未检测到已运行的游戏实例（" + reason + "）。\n\n已由 GTBox 启动并注入运行时翻译，悬浮工具栏/宿主窗口应已打开：" + game.DisplayTitle + "\n\n已运行的带调试端口 Electron / 原生窗口实例仍会优先显式附加、不重启。" + jp);
    }

    /// <summary>Round53：显式附加已运行 Electron（带 --remote-debugging-port）：只连接本地 CDP 注入，不嵌入/不启动/不写回/不结束原游戏。</summary>
    private async Task AttachRunningElectronAsync(GameEntry game, bool explicitOnly = false)
    {
        var existingHost = ElectronHostController.OpenHosts.FirstOrDefault(h => h.Game.Id == game.Id && !h.IsClosed);
        if (existingHost is not null)
        {
            existingHost.Activate();
            StatusText = $"Electron 悬浮工具栏：{game.DisplayTitle}（已打开）";
            Ui.Info("该游戏已有打开的 Electron 悬浮工具栏，已切到前台，不会重复附加。");
            return;
        }
        var discovery = await ElectronAttachDiscovery.DiscoverAsync(game);
        if (discovery.Candidates.Count == 0)
        {
            var unavailable = ElectronAttachDiscovery.DiagnoseUnavailable(0, discovery.SameExeCount, discovery.UnsafeAddressCount, discovery.InvalidPortZeroCount);
            if (unavailable == ElectronAttachUnavailable.UnsafeAddress)
            {
                Ui.Info("检测到正在运行的同款 Electron 游戏带调试端口，但命令行使用了不受支持/非本机的调试地址（--remote-debugging-address），为安全已拒绝连接；仅允许本机回环 127.0.0.1。\n\n" +
                    "请以 --remote-debugging-port=9222 --user-data-dir=… 启动（勿带不安全调试地址）后再点「附加运行…」。\n\n" +
                    "本次未连接、未启动、未结束或改动任何游戏进程，也未改动游戏文件。" +
                    (game.RunInJapanese ? "\n（日区启动只对 GTBox 新建的进程生效；附加已运行实例不适用日区启动。）" : ""));
            }
            else if (unavailable == ElectronAttachUnavailable.InvalidPort)
            {
                Ui.Info("检测到正在运行的同款 Electron 游戏带 --remote-debugging-port，但端口为 0 或无效（0 表示动态端口，GTBox 不猜测、不自动扫描端口）；请用 1..65535 的固定端口（如 9222）重新启动后再点「附加运行…」。\n\n" +
                    "本次未连接、未启动、未结束或改动任何游戏进程，也未改动游戏文件。" +
                    (game.RunInJapanese ? "\n（日区启动只对 GTBox 新建的进程生效；附加已运行实例不适用日区启动。）" : ""));
            }
            else if (unavailable == ElectronAttachUnavailable.NoPort)
            {
                if (explicitOnly)
                {
                    Ui.Info("检测到同款 Electron 正在运行，但命令行未带 --remote-debugging-port；本入口只附加已打开且带调试端口的实例，不会自动启动、结束或改动任何游戏进程。\n如需由 GTBox 启动并注入，请选择「启动游戏后附加运行」。");
                    return;
                }
                await FallbackStartFromAttachAsync(game, "检测到同款 Electron 正在运行但未带 --remote-debugging-port（普通双击/Steam 无法事后附加）");
                return;
            }
            else
            {
                if (explicitOnly)
                {
                    Ui.Info("未检测到已打开的带调试端口的 Electron 实例。\n\n本入口只附加已运行实例，不会自动启动、结束或改动任何游戏进程；如需由 GTBox 启动并注入，请选择「启动游戏后附加运行」。");
                    return;
                }
                await FallbackStartFromAttachAsync(game, "未检测到正在运行的 Electron 实例");
                return;
            }
            return;
        }
        var candidates = discovery.Candidates.Where(c => c.Page is not null).ToList();
        if (candidates.Count == 0)
        {
            var raw = string.Join("\n", discovery.Candidates.Select(c => $"PID {c.Pid} · 端口 {c.Port}"));
            Ui.Info("检测到带 --remote-debugging-port 的 Electron 进程，但未找到可附加的合法页面（需属于该游戏目录的 file 页面或本地 loopback http 页面）。\n\n" +
                raw + "\n\n请确认游戏已进入页面/标题后再试；本次未建立 CDP 连接、未注入、未启动或结束任何进程。");
            return;
        }
        var list = string.Join("\n", candidates.Select((c, i) =>
            $"{i + 1}. PID {c.Pid} · 端口 {c.Port} · 页面 {c.Page!.Url} · {c.Title}" + (c.StartedAt is { } t ? $" · 启动于 {t:HH:mm:ss}" : "")));
        var note = "已运行 Electron / CDP：只连接本地调试端口注入运行时译文（可开关），不嵌入窗口、不重写游戏文件、不启动新进程；断开附加不会结束你已经打开的游戏。\n" +
                   "若项目里还没有可用译文，会先只连接（不伪造译文）；日区启动只对 GTBox 新建进程生效，附加已运行 Electron 不适用日区启动。\n" +
                   "确认后将固定只附加上面列出的页面；页面关闭/跳转导致匹配不到时会失败，不会改连其它页面。\n" +
                   "普通双击 / Steam 没有 --remote-debugging-port 调试端口无法事后发现；需以 --remote-debugging-port=NNNN --user-data-dir=… 启动后再附加。";
        var ok = Ui.Confirm($"检测到正在运行且带调试端口的 Electron 游戏（将附加第一个候选，其余保持运行）：\n{list}\n\n{note}\n\n继续附加…？");
        if (!ok || !ReferenceEquals(SelectedGame, game)) return;
        var again = ElectronHostController.OpenHosts.FirstOrDefault(h => h.Game.Id == game.Id && !h.IsClosed);
        if (again is not null)
        {
            again.Activate();
            StatusText = $"Electron 悬浮工具栏：{game.DisplayTitle}（已打开）";
            Ui.Info("该游戏已有打开的 Electron 悬浮工具栏，已切到前台，不会重复附加。");
            return;
        }
        var candidate = candidates[0];
        var project = Project;
        if (project is null)
        {
            // Round106：进入固定游戏宿主前 pin 缓存/TM/回写备份存储上下文到该游戏，避免沿用上一个选中游戏。
            GameStorage.SetActiveGame(game.Id, game.RootDir);
            await ProjectSaveQueue.FlushAsync(game.Id);
            if (!ReferenceEquals(SelectedGame, game)) return;
            project = await Task.Run(() => ProjectStore.Load(game.Id));
            if (!ReferenceEquals(SelectedGame, game)) return;
        }
        var page = candidate.Page!;
        var electron = new ElectronHostController(game, project, candidate.Pid, candidate.Port, page.Url, page.TargetId);
        electron.Start();
        StatusText = $"正在附加运行中 Electron（CDP）：{game.DisplayTitle}（PID {candidate.Pid}，端口 {candidate.Port}）";
    }

    private async Task RunInHostCoreAsync(bool injectOnly)
    {
        var initialGame = SelectedGame;
        if (_loadProjectsInBackground && IsProjectLoading)
        {
            await WaitForProjectLoadAsync();
            if (!ReferenceEquals(SelectedGame, initialGame)) return;
        }
        if (SelectedGame is null) return;
        var game = SelectedGame;
        var plan = RuntimeHostPlanner.Plan(game);
        if (!plan.Supported)
        {
            // 到这里的含义是"连窗口都启动不了"（没有 exe）。仍然给两条路：
            // ①写回游戏文件 ②如果真的能启动，也可以手动指定（这里只提供写回，避免瞎启动）。
            var doApply = Ui.Confirm($"「{game.DisplayTitle}」不能运行宿主：\n{plan.Reason}\n\n" +
                                     "要改用「写回游戏文件」吗？（会把译文写进游戏文件；写前自动备份，可一键还原）");
            if (!doApply) return;
            if (!ReferenceEquals(SelectedGame, game)) return;
            var fallback = Project;
            if (fallback is null)
            {
                await ProjectSaveQueue.FlushAsync(game.Id);
                if (!ReferenceEquals(SelectedGame, game)) return;
                fallback = await Task.Run(() => ProjectStore.Load(game.Id));
                if (!ReferenceEquals(SelectedGame, game)) return;
            }
            if (fallback is null || fallback.Segments.Count(s => !string.IsNullOrWhiteSpace(s.Translated)) == 0)
            {
                Ui.Info("这个游戏还没有译文。先「提取 → 翻译/导入」，再回来写回。");
                return;
            }
            using var fallbackBusy = AcquireBusy("宿主回退写回");
            BusyText = "正在写回…";
            var (fallbackOk, fallbackMsg) = await ApplyForHostAsync(game, fallback);
            StatusText = fallbackMsg;
            if (!fallbackOk) Ui.Error("写回失败：" + fallbackMsg);
            else Ui.Info("已写回译文：" + fallbackMsg);
            return;
        }

        // P0-1：MV/MZ/Twine 的「注入运行」由 GTBox 内置运行时宿主（WebView2）加载，不启动游戏 exe，
        // 自研日区启动无法通过进程注入生效。旧 library.json 可能残留 RunInJapanese=true：
        // 这里明确记录并提示，但继续按普通宿主运行，绝不把“设置已开”当成日区已生效。
        if (game.RunInJapanese && (plan.Mode == RuntimeHostMode.WebFile || plan.Mode == RuntimeHostMode.StaticHttp))
        {
            GTBox.Core.Log.Warn($"《{game.DisplayTitle}》的日区启动设置对内置运行时宿主（{plan.Mode}）不生效：该路线不启动游戏 exe。");
            StatusText = "提示：内置运行时宿主不启动游戏 exe，日区启动设置对该路线不生效";
        }

        var project = Project;
        if (project is null)
        {
            await ProjectSaveQueue.FlushAsync(game.Id);
            if (!ReferenceEquals(SelectedGame, game)) return;
            project = await Task.Run(() => ProjectStore.Load(game.Id));
            if (!ReferenceEquals(SelectedGame, game)) return;
        }
        var translated = project?.Segments.Count(s => !string.IsNullOrWhiteSpace(s.Translated)) ?? 0;
        if (!injectOnly && translated == 0)
        {
            var go = Ui.Confirm($"「{game.DisplayTitle}」还没有已翻译的条目。\n\n" +
                                "现在打开宿主只会显示原文；先「提取 → 翻译/导入」再来，翻译会自动生效。\n\n仍然打开吗？");
            if (!go) return;
        }

        if (plan.Mode == RuntimeHostMode.Embed)
        {
            // P1-A（M-3）：只有真正靠“启动前写回”的传统原生引擎才在启动前询问/应用写回。
            //  - Unity：走 XUnity 运行时导出 + 本地后端（改长度会破坏 Unity 资源序列化，不该引导写回）；
            //  - Godot：优先运行时覆盖包（不改原文件）；失败时由 NativeHostWindow 可见提示并询问是否写回降级；
            //  - Ren'Py：写官方 translate 覆盖层，无需改游戏文件（失败时准备结果里会说明）。
            var engineId = (game.EngineId ?? "").ToLowerInvariant();
            var usesWritebackFirst = engineId is not ("unity" or "godot" or "renpy");
            if (!injectOnly && translated > 0 && usesWritebackFirst)
            {
                var applyFirst = Ui.Confirm(
                    $"「{game.DisplayTitle}」有 {translated:N0} 条已翻译。\n\n" +
                    "原生引擎的翻译靠「启动前写回」生效（写前自动备份，可一键还原）。\n\n" +
                      "现在先在游戏文件里应用译文，再启动并嵌入窗口？\n（选“取消”就直接启动，游戏文件保持原样）");
                if (applyFirst)
                {
                    using var applyFirstBusy = AcquireBusy("宿主应用译文");
                    BusyText = "正在应用译文…";
                    var (ok, msg) = await ApplyForHostAsync(game, project!);
                    StatusText = msg;
                    if (!ok) Ui.Error("写回失败：" + msg);
                    else Ui.Info("已应用译文：" + msg);
                }
            }

            var loading = new ConstructivistLoadingWindow(game.DisplayTitle) { Owner = Application.Current?.MainWindow };
            loading.Show();
            var native = new NativeHostWindow(
                game,
                async () =>
                {
                    var loaded = project;
                    if (loaded is null)
                    {
                        GameStorage.SetActiveGame(game.Id, game.RootDir);
                        await ProjectSaveQueue.FlushAsync(game.Id);
                        if (!ReferenceEquals(SelectedGame, game))
                            return (false, "当前选择的游戏已变化，已取消写回");
                        loaded = await Task.Run(() => ProjectStore.Load(game.Id));
                        if (!ReferenceEquals(SelectedGame, game))
                            return (false, "当前选择的游戏已变化，已取消写回");
                    }
                    loaded ??= new TranslationProject { GameId = game.Id, GameTitle = game.DisplayTitle, EngineId = game.EngineId };
                    return await ApplyForHostAsync(game, loaded);
                },
                () => RestoreLatestForHostAsync(game),
                deferRevealUntilReady: true, loadingWindow: loading)
            { Owner = Application.Current?.MainWindow };
            native.Show();
            StatusText = $"原生嵌入宿主：{game.DisplayTitle}";
            return;
        }

        if (plan.Mode == RuntimeHostMode.CdPAttach)
        {
            var existing = ElectronHostController.OpenHosts.FirstOrDefault(h => h.Game.Id == game.Id && !h.IsClosed);
            if (existing is not null)
            {
                existing.Activate();
                StatusText = $"Electron 悬浮工具栏：{game.DisplayTitle}（已打开）";
                return;
            }
            var electron = new ElectronHostController(game, project);
            electron.Start();
            StatusText = $"Electron 悬浮工具栏：{game.DisplayTitle}（CDP 附加注入）";
            return;
        }

        Settings.LastHostGameId = game.Id;
        SaveSettingsDebounced();
        OnPropertyChanged(nameof(LastHostGameText));
        OnPropertyChanged(nameof(HasLastHostGame));

        // 网页类（Twine / MV-MZ）走独立宿主窗口（运行页已并入导航瘦身，独立窗口自管生命周期）
        await OpenHostWindowAsync();
    }

    public string LastHostGameText
    {
        get
        {
            var id = Settings.LastHostGameId;
            if (string.IsNullOrEmpty(id)) return "";
            var g = Games.FirstOrDefault(x => x.Id == id);
            return g is null ? "上次运行：已被移出游戏库" : "上次运行：" + g.DisplayTitle;
        }
    }

    public bool HasLastHostGame =>
        !string.IsNullOrEmpty(Settings.LastHostGameId) && Games.Any(x => x.Id == Settings.LastHostGameId);

    private AsyncRelayCommand? _continueLastHost;
    /// <summary>继续上次在宿主里跑的游戏。</summary>
    public AsyncRelayCommand ContinueLastHostCommand =>
        _continueLastHost ??= new AsyncRelayCommand(ContinueLastHostAsync, () => HasLastHostGame && !Busy);

    private async Task ContinueLastHostAsync()
    {
        var g = Games.FirstOrDefault(x => x.Id == Settings.LastHostGameId);
        if (g is null) { Ui.Info("上次运行的游戏已经不在游戏库里。"); return; }
        var plan = RuntimeHostPlanner.Plan(g);
        if (!plan.Supported) { Ui.Info(plan.Reason); return; }
        if (_loadProjectsInBackground && IsProjectLoading && SelectedGame?.Id == g.Id) await WaitForProjectLoadAsync();
        GameStorage.SetActiveGame(g.Id, g.RootDir);
        await ProjectSaveQueue.FlushAsync(g.Id);
        var project = await Task.Run(() => ProjectStore.Load(g.Id));
        await ShowHostWindowAsync(g, project, plan);
    }

    /// <summary>用独立窗口打开宿主（同一游戏只会开一个，再点只把已有窗口切到前面）。</summary>
    private async Task ShowHostWindowAsync(GameEntry game, GTBox.Core.Models.TranslationProject? project, RuntimeHostPlan plan)
    {
        if (plan.Mode is not (RuntimeHostMode.WebFile or RuntimeHostMode.StaticHttp))
        {
            Ui.Info("只有 Twine / MV-MZ 支持弹出窗口运行；其它引擎请用对应的入口。");
            return;
        }
        var existing = RuntimeHostWindow.OpenWindows.FirstOrDefault(w => w.Game.Id == game.Id);
        if (existing is not null)
        {
            existing.Activate();
            StatusText = "这个游戏已经有独立宿主窗口了，已切过去。";
            return;
        }
        await Task.Yield();
        var win = new RuntimeHostWindow(game, project, plan, CreateRealtimeFallbackAccess()) { Owner = Application.Current?.MainWindow };
        win.Show();
        StatusText = $"运行时宿主（窗口）：{game.DisplayTitle}";
    }

    private async Task OpenHostWindowAsync()
    {
        if (SelectedGame is null) return;
        var game = SelectedGame;
        var plan = RuntimeHostPlanner.Plan(game);
        if (!plan.Supported) { Ui.Info(plan.Reason); return; }
        var project = Project;
        if (project is null)
        {
            await ProjectSaveQueue.FlushAsync(game.Id);
            if (!ReferenceEquals(SelectedGame, game)) return;
            project = await Task.Run(() => ProjectStore.Load(game.Id));
            if (!ReferenceEquals(SelectedGame, game)) return;
        }
        await ShowHostWindowAsync(game, project, plan);
    }

    /// <summary>给原生嵌入宿主用：把项目译文写回游戏（写前按设置自动备份）。</summary>
    private async Task<(bool ok, string message)> ApplyForHostAsync(GameEntry game, GTBox.Core.Models.TranslationProject project)
    {
        var adapter = GTBox.Core.Engines.EngineRegistry.Get(game.EngineId);
        var result = await Task.Run(() => adapter.Apply(game, project, new GTBox.Core.Models.PatchOptions
        {
            CreateBackup = Settings.AutoBackupBeforePatch,
            ClearReadOnly = true
        }, null, CancellationToken.None));
        RefreshBackupList();
        return (result.FilesChanged > 0 || result.ValuesChanged > 0, result.Summary);
    }

    /// <summary>给原生嵌入宿主用：还原最近一份回写备份。</summary>
    private async Task<(bool ok, string message)> RestoreLatestForHostAsync(GameEntry game)
    {
        var latest = Backup.List(game.Id).FirstOrDefault();
        if (latest is null) return (false, "这个游戏还没有回写备份");
        var (ok, msg) = await Task.Run(() => Backup.Restore(game, latest.Id));
        RefreshBackupList();
        return (ok, msg);
    }
}

/// <summary>Round49：显式附加统一确认文案（纯文案；不改候选/确认/取消行为）。</summary>
internal static class AttachConfirmCopy
{
    public const string StartupWaitHint = "提示：若游戏仍停在启动/Loading/黑屏阶段，请先等它进入标题或主菜单后再附加，避免接管到尚未就绪的窗口。";

    public static string Build(string candidateList, string runtimeNote)
        => $"检测到正在运行的游戏（将附加第一个候选，其余保持运行）：\n{candidateList}\n\n" +
           StartupWaitHint + "\n\n" +
           "只会接管现有窗口和悬浮工具栏，不会重写游戏文件；\n" + runtimeNote + "\n" +
           "运行时翻译仅在游戏已写回译文 / 已由 GTBox 启动前准备时生效，单纯附加不保证注入译文。\n" +
           "取消或关闭只解除附加，不结束你已经打开的游戏。\n\n继续附加…？";
}
