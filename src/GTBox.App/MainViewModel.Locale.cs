using GTBox.Core.Models;

namespace GTBox.App;

public sealed partial class MainViewModel
{
    /// <summary>
    /// 通过 Locale Emulator 以日语区（LEConfig.xml 中 Location=ja-JP / Tokyo Standard Time 的非管理员 Profile）启动游戏。
    /// 成功时更新启动时间并保存游戏库；失败时不启动、不改启动时间，message 为面向用户的中文原因。
    /// 由 LaunchGame 在 game.RunInJapanese 为 true 时调用；普通启动路径不受影响。
    /// </summary>
    private bool TryLaunchGameInJapanese(GameEntry game, out string message)
    {
        if (!GTBox.Core.Launching.LocaleEmulator.TryLaunch(game, Settings.LocaleEmulatorPath, out message))
            return false;

        // 进程已经创建成功；启动时间/属性通知即使异常，也不应把这次成功启动说成失败。
        try
        {
            game.LastLaunchAt = DateTimeOffset.Now.ToUnixTimeMilliseconds();
            Library.Save();
            OnPropertyChanged(nameof(SelectedGame));
        }
        catch (Exception ex)
        {
            message += $"（但保存启动记录失败：{ex.Message}）";
        }
        return true;
    }
}
