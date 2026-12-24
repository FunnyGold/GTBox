using System.IO;
using System.Windows;
using GTBox.Core;
using GTBox.Core.Audit;
using GTBox.Core.Storage;

namespace GTBox.App;

public partial class MainViewModel
{
    private AsyncRelayCommand? _auditResidue;

    /// <summary>残翻扫描：重新提取 + 对账，列出未提取/未翻译/解析失败。</summary>
    public AsyncRelayCommand AuditResidueCommand =>
        _auditResidue ??= new AsyncRelayCommand(AuditResidueAsync, () => SelectedGame is not null && !Busy);

    private async Task AuditResidueAsync()
    {
        if (SelectedGame is null) return;
        var game = SelectedGame;
        if (_loadProjectsInBackground && IsProjectLoading) await WaitForProjectLoadAsync();
        if (!ReferenceEquals(SelectedGame, game)) return;
        using var auditBusy = AcquireBusy("漏翻检查");
        BusyText = "检查漏翻与未提取文本…";
        try
        {
            // Round106：漏翻检查属于固定游戏后台任务，开始前 pin 存储上下文，避免切游戏后写错缓存/TM。
            GameStorage.SetActiveGame(game.Id, game.RootDir);
            await ProjectSaveQueue.FlushAsync(game.Id);
            var project = await Task.Run(() => ProjectStore.Load(game.Id));
            var report = await Task.Run(() => ResidueScanner.Scan(game, project));
            var win = new ResidueWindow(game, project, report) { Owner = Application.Current?.MainWindow };
            win.ShowDialog();
            if (project is not null)
            {
                await ProjectSaveQueue.FlushAsync(game.Id);
                var reloaded = await Task.Run(() => ProjectStore.Load(game.Id));
                if (reloaded is not null && ReferenceEquals(SelectedGame, game)) Project = reloaded;
            }
            StatusText = $"漏翻检查：未提取 {report.UnExtractedCount}、未翻译 {report.UntranslatedCount}、解析失败 {report.ParseFailedCount}";
        }
        catch (Exception ex)
        {
            Ui.Error("漏翻检查失败：" + ex.Message);
        }
    }
}
