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

            var native = new NativeHostWindow(
                game,
                async () =>
                {
                    var loaded = project;
                    if (loaded is null)
                    {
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
                () => RestoreLatestForHostAsync(game))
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
