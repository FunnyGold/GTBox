using System.IO;
using GTBox.Core;
using GTBox.Core.Storage;

namespace GTBox.App;

/// <summary>
/// 数据目录相关：启动时提示"已从旧目录导入"，以及手动「从旧目录导入数据…」。
/// 背景：数据都在程序目录的 data\ 里；从绿色版换成安装版时程序会看到空 data，
/// 看起来就像"配置全没了"。这里负责找回。
/// </summary>
public partial class MainViewModel
{
    public AsyncRelayCommand ImportOldDataCommand { get; private set; } = null!;

    private void InitDataImport()
    {
        ImportOldDataCommand = new AsyncRelayCommand(ImportOldDataAsync, () => !Busy);
    }

    /// <summary>启动时如果自动导入了旧数据，给用户说一声（顺便告诉他旧目录在哪）。</summary>
    public void ShowStartupNotices()
    {
        if (string.IsNullOrEmpty(AppPaths.MigratedFrom)) return;
        var msg = $"检测到这是新的数据目录（常见于从绿色版换成安装版）。\n\n" +
                  $"已自动从旧目录导入 {AppPaths.MigratedFiles} 个文件：\n{AppPaths.MigratedFrom}\n\n" +
                  $"当前数据目录：\n{AppPaths.DataDir}\n\n" +
                  "原来的文件没有被删除，也不会被覆盖。";
        Log.Info(msg.Replace("\n", " "));
        Ui.Info(msg);
    }

    private async Task ImportOldDataAsync()
    {
        var dir = Ui.PickFolder("选择旧 GTBox 的数据目录（选到上一级目录也行，例如包含 data 的 GTBox 文件夹）");
        if (string.IsNullOrWhiteSpace(dir)) return;

        // 用户可能选到 GTBox 程序目录（data 在下一级），也支持直接选 data
        var candidates = new List<string> { dir };
        candidates.Add(Path.Combine(dir, "data"));
        var source = candidates.FirstOrDefault(DataMigration.LooksLikeData);
        if (source is null)
        {
            Ui.Error("这个目录里没找到 GTBox 的数据（没有 settings.json / library.json / projects）。\n\n" +
                     "请选到包含 data 的那一层，或者直接选 data 目录。");
            return;
        }

        using var importBusy = AcquireBusy("导入旧数据");
        BusyText = "正在导入旧数据…";
        try
        {
            var current = AppPaths.DataDir;
            var (files, bytes) = await Task.Run(() =>
            {
                var n = DataMigration.Import(source, current, out var b);
                return (n, b);
            });

            if (files == 0)
            {
                Ui.Info($"没有需要导入的文件：当前目录里都已经有了。\n\n来源：{source}\n目标：{current}");
                return;
            }

            Log.Info(DataMigration.Describe(files, bytes, source));
            Ui.Info($"已导入 {files} 个文件（{bytes / 1024.0 / 1024.0:0.0} MB）。\n\n" +
                    $"来源：{source}\n目标：{current}\n\n" +
                    "配置、翻译项目、术语表、备份都已补上（同名文件以现有的为准，不会被覆盖）。\n" +
                    "为了让配置生效，请重启 GTBox。");
        }
        catch (Exception ex)
        {
            Ui.Error("导入失败：" + ex.Message);
        }
    }
}
