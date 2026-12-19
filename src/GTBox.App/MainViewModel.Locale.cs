using System.Diagnostics;
using System.IO;
using GTBox.Core;
using GTBox.Core.Launching;
using GTBox.Core.Models;

namespace GTBox.App;

public sealed partial class MainViewModel
{
    /// <summary>
    /// P0-1：直接启动游戏主程序时的「日区启动」分支（不再依赖任何外部 Locale Emulator）。
    /// <list type="bullet">
    /// <item>原生 x64 且 Hook 组件已随包落地：走 GTBox 自研 OwnLocaleLauncher（同步等进程内回执，回执实测 ACP=932 / LCID=0x0411 才算成功）；</item>
    /// <item>Electron：只附加 --lang=ja-JP --accept-lang=ja-JP,ja（日语界面语言，不改系统 ANSI 代码页）；</item>
    /// <item>其余（x86/.NET/不支持位数/缺失组件）：明确返回失败原因，绝不静默退化成普通启动。</item>
    /// </list>
    /// 成功时更新启动时间并保存游戏库；进程已启动但保存失败只提示，不改口成启动失败。
    /// </summary>
    private async Task<(bool ok, string message)> TryLaunchGameInJapaneseAsync(GameEntry game)
    {
        // 在后台线程做预检与阻塞式注入（最长约 25 秒），不冻结 UI。
        var support = await Task.Run(() => OwnLocaleSupport.Evaluate(game));
        if (!support.Supported)
            return (false, support.Reason);

        string launchNote;
        if (support.Capability == OwnLocaleCapability.ElectronLanguageArgs)
        {
            // Electron：GTBox 自己启动时附加 Chromium 语言参数；与普通启动一致移除 ELECTRON_RUN_AS_NODE。
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = game.ExePath,
                    WorkingDirectory = string.IsNullOrWhiteSpace(game.RootDir) ? Path.GetDirectoryName(game.ExePath)! : game.RootDir,
                    UseShellExecute = false,
                    Arguments = OwnLocaleSupport.ElectronLanguageArguments,
                };
                psi.Environment.Remove("ELECTRON_RUN_AS_NODE");
                var p = Process.Start(psi);
                if (p is null) return (false, "以日区启动失败：系统未返回进程信息。");
                launchNote = $"已以日区启动《{game.Title}》（Electron：仅附加日语界面语言参数）";
            }
            catch (Exception ex)
            {
                return (false, "以日区启动失败：" + ex.Message);
            }
        }
        else
        {
            var workDir = string.IsNullOrWhiteSpace(game.RootDir) ? null : game.RootDir;
            var outcome = await Task.Run(() => OwnLocaleSupport.LaunchProcess(game, null, workDir));
            if (!outcome.Ok || outcome.Process is null)
                return (false, outcome.Message);
            outcome.Process.Dispose(); // 直接启动不需要后续监视；进程本身仍在运行
            launchNote = $"已以日区启动《{game.Title}》（回执实测 ACP=932、LCID=0x0411）";
        }

        // 进程已经启动成功；启动时间/属性通知即便异常，也不应把这次成功启动说成失败。
        var message = launchNote;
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
        return (true, message);
    }
}
