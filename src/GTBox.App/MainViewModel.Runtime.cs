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

    private async Task RunInHostAsync()
    {
        if (SelectedGame is null) return;
        var game = SelectedGame;
        var plan = RuntimeHostPlanner.Plan(game);
        if (!plan.Supported)
        {
            Ui.Info(plan.Reason + "\n\n其它引擎仍可用「提取 → 翻译 → 回写」，或用「备份」页还原。");
            return;
        }

        var project = Project ?? ProjectStore.Load(game.Id);
        var translated = project?.Segments.Count(s => !string.IsNullOrWhiteSpace(s.Translated)) ?? 0;
        if (translated == 0)
        {
            var go = Ui.Confirm($"「{game.DisplayTitle}」还没有已翻译的条目。\n\n" +
                                "现在打开宿主只会显示原文；先「提取 → 翻译/导入」再来，翻译会自动生效。\n\n仍然打开吗？");
            if (!go) return;
        }

        if (plan.Mode == RuntimeHostMode.Embed)
        {
            if (translated > 0)
            {
                var applyFirst = Ui.Confirm(
                    $"「{game.DisplayTitle}」有 {translated:N0} 条已翻译。\n\n" +
                    "原生引擎的翻译靠「启动前写回」生效（写前自动备份，可一键还原）。\n\n" +
                    "现在先在游戏文件里应用译文，再启动并嵌入窗口？\n（选“否”就直接启动，游戏文件保持原样）");
                if (applyFirst)
                {
                    Busy = true; BusyText = "正在应用译文…";
                    try
                    {
                        var (ok, msg) = await ApplyForHostAsync(game, project!);
                        StatusText = msg;
                        if (!ok) Ui.Error("写回失败：" + msg);
                        else Ui.Info("已应用译文：" + msg);
                    }
                    finally { Busy = false; BusyText = ""; }
                }
            }

            var native = new NativeHostWindow(
                game,
                () => ApplyForHostAsync(game, project ?? ProjectStore.Load(game.Id) ?? new TranslationProject { GameId = game.Id, GameTitle = game.DisplayTitle, EngineId = game.EngineId }),
                () => RestoreLatestForHostAsync(game))
            { Owner = Application.Current?.MainWindow };
            native.Show();
            StatusText = $"原生嵌入宿主：{game.DisplayTitle}";
            return;
        }

        if (plan.Mode == RuntimeHostMode.CdPAttach)
        {
            var toolbar = new ElectronToolbarWindow(game, project) { Owner = Application.Current?.MainWindow };
            toolbar.Show();
            StatusText = $"Electron 工具栏：{game.DisplayTitle}（CDP 附加注入）";
            return;
        }

        // 网页类（Twine / MV-MZ）默认在「运行」页签里跑；弹窗走 OpenHostWindowCommand
        PageIndex = 7;
        InlineHostRequested?.Invoke(game, project, plan);
        StatusText = $"运行时宿主（页签）：{game.DisplayTitle}（{plan.Reason}）";
    }

    /// <summary>「运行」页签请求启动（由 MainWindow 订阅并调用 RuntimeHostView）。</summary>
    public event Action<GameEntry, GTBox.Core.Models.TranslationProject?, RuntimeHostPlan>? InlineHostRequested;

    private AsyncRelayCommand? _openHostWindow;
    /// <summary>在独立窗口里运行（与页签二选一）。</summary>
    public AsyncRelayCommand OpenHostWindowCommand =>
        _openHostWindow ??= new AsyncRelayCommand(OpenHostWindowAsync, () => SelectedGame is not null && CanRunInHost);

    private async Task OpenHostWindowAsync()
    {
        if (SelectedGame is null) return;
        var game = SelectedGame;
        var plan = RuntimeHostPlanner.Plan(game);
        if (!plan.Supported) { Ui.Info(plan.Reason); return; }
        var project = Project ?? ProjectStore.Load(game.Id);
        if (plan.Mode is not (RuntimeHostMode.WebFile or RuntimeHostMode.StaticHttp))
        {
            Ui.Info("只有 Twine / MV-MZ 支持弹出窗口运行；其它引擎请用对应的入口。");
            return;
        }
        await Task.Yield();
        var win = new RuntimeHostWindow(game, project, plan) { Owner = Application.Current?.MainWindow };
        win.Show();
        StatusText = $"运行时宿主（窗口）：{game.DisplayTitle}";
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
    private async Task<string> RestoreLatestForHostAsync(GameEntry game)
    {
        var latest = Backup.List(game.Id).FirstOrDefault();
        if (latest is null) return "这个游戏还没有回写备份";
        var (_, msg) = await Task.Run(() => Backup.Restore(game, latest.Id));
        RefreshBackupList();
        return msg;
    }
}
