using System.IO;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Overlay;

namespace GTBox.App;

/// <summary>
/// 外挂字幕模式：生成外挂包（data\overlay）→ 用调试端口启动游戏 → 注入 DOM 替换脚本。
/// 全程不改游戏文件；游戏退出即恢复原文。
/// </summary>
public partial class MainViewModel
{
    public AsyncRelayCommand LaunchOverlayCommand { get; private set; } = null!;
    public RelayCommand ExportOverlayPackageCommand { get; private set; } = null!;

    private OverlaySession? _overlaySession;

    private void InitOverlay()
    {
        LaunchOverlayCommand = new AsyncRelayCommand(LaunchOverlayAsync,
            () => SelectedGame is not null && !Busy && Project is not null &&
                  Project.Segments.Any(s => s.HasTranslation && !s.Excluded));
        ExportOverlayPackageCommand = new RelayCommand(ExportOverlayPackage,
            () => SelectedGame is not null && Project is not null);
    }

    /// <summary>只导出外挂包，不动游戏（用户自己用第三方工具注入也行）。</summary>
    private void ExportOverlayPackage()
    {
        if (SelectedGame is null || Project is null) return;
        var pkg = OverlayPackage.FromProject(Project);
        if (pkg.Count == 0)
        {
            Ui.Info("还没有已翻译的条目，先生成/翻译一些内容。");
            return;
        }
        pkg.Save();
        Ui.Info($"已导出外挂字幕包：{pkg.Count} 条\n\n{OverlayPackage.PathFor(pkg.GameId)}\n\n" +
                "这个文件只放在 GTBox 的数据目录里，游戏文件一个字节没改。");
    }

    private async Task LaunchOverlayAsync()
    {
        if (SelectedGame is null || Project is null) return;
        if (!SelectedGame.EngineId.Equals("electron", StringComparison.OrdinalIgnoreCase))
        {
            Ui.Info("外挂字幕目前只支持 Electron 游戏（网页渲染的游戏）。\n\n" +
                    $"当前引擎：{SelectedGame.EngineName}。请用「应用」写回。");
            return;
        }

        var pkg = OverlayPackage.FromProject(Project);
        if (pkg.Count == 0)
        {
            Ui.Info("还没有已翻译的条目，外挂包是空的。");
            return;
        }
        pkg.Save();

        using var overlayBusy = AcquireBusy("注入外挂字幕");
        BusyText = "正在注入外挂字幕…";
        try
        {
            Log.Info($"外挂字幕：{pkg.Count} 条，启动 {SelectedGame.Title}");
            var session = await ElectronOverlayLauncher.StartAsync(SelectedGame, pkg, msg => Log.Info(msg));
            _overlaySession = session;
            if (session.Error is not null)
            {
                StatusText = "外挂字幕启动失败";
                Ui.Error("外挂字幕启动失败：" + session.Error +
                         "\n\n这个游戏可能禁用了调试端口。请改用「应用」写回游戏文件。");
                return;
            }

            var stats = session.Stats;
            StatusText = stats.Hits > 0
                ? $"外挂字幕已生效（{stats.Hits} 处）"
                : "外挂字幕已注入（暂时没替换到文本）";
            if (stats.Hits > 0)
            {
        Ui.Info($"字幕模式已启动：替换了 {stats.Hits} 处文本（检查了 {stats.Looked} 个界面文字位置）。\n\n" +
                        "· 游戏文件没有被修改\n" +
                        "· 关掉游戏就恢复原文\n" +
                        "· 界面/对话里没翻的句子，是因为外挂包里还没有对应译文");
            }
            else
            {
                Ui.Info("字幕脚本装上了，但这次没替换到文本。\n\n" +
                        "可能原因：\n" +
            "· 文字是图片/画布绘制的（外挂字幕改不到，需要回写游戏文件）\n" +
                        "· 游戏还在加载画面\n\n" +
            $"检查了 {stats.Nodes} 个界面元素，其中 {stats.Looked} 个文字位置。");
            }
        }
        catch (Exception ex)
        {
            StatusText = "外挂字幕失败";
            Ui.Error("外挂字幕失败：" + ex.Message);
        }
    }

    /// <summary>关程序时结束字幕会话（游戏窗口仍留着，只是不再注入）。</summary>
    public void StopOverlaySession()
    {
        try { _overlaySession?.DisposeAsync().AsTask().Wait(2000); } catch { }
        _overlaySession = null;
    }
}
