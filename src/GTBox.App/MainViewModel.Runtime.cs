using System.Windows;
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

        if (plan.Mode == RuntimeHostMode.CdPAttach)
        {
            var toolbar = new ElectronToolbarWindow(game, project) { Owner = Application.Current?.MainWindow };
            toolbar.Show();
            StatusText = $"Electron 工具栏：{game.DisplayTitle}（CDP 附加注入）";
            return;
        }

        await Task.Yield();
        var win = new RuntimeHostWindow(game, project, plan)
        {
            Owner = Application.Current?.MainWindow
        };
        win.Show();
        StatusText = $"运行时宿主：{game.DisplayTitle}（{plan.Reason}）";
    }
}
