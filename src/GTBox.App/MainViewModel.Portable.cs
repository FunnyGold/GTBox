using System.IO;
using GTBox.Core;
using GTBox.Core.Storage;

namespace GTBox.App;

/// <summary>便携还原包：导出/导入（解决"换台电脑就还原不了"）。</summary>
public partial class MainViewModel
{
    /// <summary>Round103 must-fix：便携还原包保存框只传纯文件名（绝对路径会覆盖 InitialDirectory 回到游戏父目录）。</summary>
    internal static string BuildPortableRestoreDefaultName(string? displayTitle)
    {
        var safeTitle = string.Join("_", (displayTitle ?? "").Split(Path.GetInvalidFileNameChars()));
        return $"{safeTitle}-GTBox还原包.zip";
    }

    public AsyncRelayCommand ExportRestoreKitCommand { get; private set; } = null!;
    public AsyncRelayCommand ImportRestoreKitCommand { get; private set; } = null!;

    private void InitPortableRestore()
    {
        ExportRestoreKitCommand = new AsyncRelayCommand(ExportRestoreKitAsync,
            () => SelectedGame is not null && !Busy && Backups.Count > 0);
        ImportRestoreKitCommand = new AsyncRelayCommand(ImportRestoreKitAsync,
            () => SelectedGame is not null && !Busy);
    }

    private async Task ExportRestoreKitAsync()
    {
        if (SelectedGame is null) return;
        var backup = Backups.FirstOrDefault();
        if (backup is null)
        {
            Ui.Info("这个游戏还没有回写备份。先做一次「应用」（写回）才会有原始文件可以导出。");
            return;
        }

        // Round103 must-fix：默认定位到当前所选游戏目录（InitialDirectory=ExportDefaultDirectory）；
        // SaveFileDialog 的 FileName 必须是纯文件名，不能带绝对路径（否则会覆盖 InitialDirectory 回到游戏父目录）。
        var defaultName = BuildPortableRestoreDefaultName(SelectedGame.DisplayTitle);
        var path = Ui.SaveFile("还原包 (*.zip)|*.zip", defaultName, "导出便携还原包", ExportDefaultDirectory);
        if (string.IsNullOrWhiteSpace(path)) return;

        using var exportKitBusy = AcquireBusy("导出还原包");
        BusyText = "正在导出还原包…";
        try
        {
            var count = await Task.Run(() => PortableRestoreKit.Export(SelectedGame, backup, path));
            StatusText = $"已导出还原包（{count} 个文件，备份于 {backup.CreatedText}）";
            Log.Info($"导出还原包 → {path}（{count} 个文件）");
            Ui.Info($"已导出便携还原包：\n{path}\n\n包含 {count} 个文件 + 还原说明。\n" +
                    $"内容是 {backup.CreatedText} 那次回写之前的文件状态" +
                    "（只有当这份是最早那次回写的备份时，它才是未汉化的原版）。\n\n" +
                    "换电脑时把这个 zip 和游戏一起带过去：\n" +
                    "· 装了 GTBox：选「从还原包复原…」\n" +
                    "· 没装 GTBox：直接解压，把 files 里的内容覆盖回游戏目录");
            Ui.OpenFolder(Path.GetDirectoryName(path) ?? SelectedGame.RootDir);
        }
        catch (Exception ex)
        {
            Ui.Error("导出还原包失败：" + ex.Message);
        }
    }

    private async Task ImportRestoreKitAsync()
    {
        if (SelectedGame is null) return;
        var path = Ui.PickFile("还原包 (*.zip)|*.zip", "选择 GTBox 还原包");
        if (string.IsNullOrWhiteSpace(path)) return;

        PortableRestoreKit.KitInfo info;
        try { info = await Task.Run(() => PortableRestoreKit.ReadInfo(path)); }
        catch (Exception ex) { Ui.Error("读取还原包失败：" + ex.Message); return; }

        var mismatch = !string.Equals(info.GameId, SelectedGame.Id, StringComparison.OrdinalIgnoreCase);
        var msg = $"会用还原包里的原始文件覆盖当前游戏目录：\n{SelectedGame.RootDir}\n\n" +
                  "改过的译文会被还原成原文。覆盖前会自动备份，随时可以还原。\n\n";
        if (mismatch)
            msg += $"⚠ 这个还原包来自另一个游戏：{info.GameTitle}\n当前游戏：{SelectedGame.DisplayTitle}\n\n";
        msg += "继续吗？";
        if (!Ui.Confirm(msg, "从还原包复原")) return;

        using var importKitBusy = AcquireBusy("从还原包复原");
        BusyText = "正在从还原包复原…";
        try
        {
            var (count, _, backupId) = await Task.Run(() => PortableRestoreKit.Import(path, SelectedGame));
            StatusText = $"已从还原包恢复 {count} 个文件";
            Log.Info($"从还原包恢复 {count} 个文件（{info.GameTitle}，备份于 " +
                     $"{DateTimeOffset.FromUnixTimeMilliseconds(info.CreatedAt):yyyy-MM-dd HH:mm}）");
            Ui.Info($"已恢复 {count} 个文件。\n\n" +
                    $"还原包来自：{info.GameTitle}\n" +
                    $"备份时间：{DateTimeOffset.FromUnixTimeMilliseconds(info.CreatedAt):yyyy-MM-dd HH:mm}\n\n" +
                    (backupId is not null ? "覆盖前的文件已备份，可在「游戏库 → 备份」里还原。\n\n" : "") +
                    "提示：项目里已经翻好的译文还在，重新点「应用」就能再写回去。");
        }
        catch (Exception ex)
        {
            Ui.Error("复原失败：" + ex.Message);
        }
    }
}
