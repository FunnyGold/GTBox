using System.IO;
using System.Windows;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Runtime;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>
/// Electron 游戏的工具栏（C 模式：游戏窗口独立，GTBox 只挂一个置顶小窗口）。
/// 通过 CDP 附加注入翻译，不改游戏文件。
/// </summary>
public partial class ElectronToolbarWindow : Window
{
    private readonly GameEntry _game;
    private readonly RuntimeDictionary _dict;
    private ElectronRuntimeSession? _session;
    private bool _ready;
    private bool _closing;

    public ElectronToolbarWindow(GameEntry game, TranslationProject? project)
    {
        InitializeComponent();
        _game = game;
        _dict = project is null
            ? RuntimeDictionary.FromSegments(Array.Empty<Segment>())
            : RuntimeDictionary.FromSegments(project.Segments);
        TitleText.Text = game.DisplayTitle;
        TranslateToggle.IsEnabled = false;
        _ready = true;
        Loaded += async (_, _) => await StartAsync();
    }

    private void Log(string msg)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {msg}\n";
        LogText.Text += line;
        if (LogText.Text.Length > 12000) LogText.Text = LogText.Text[^12000..];
    }

    private async Task StartAsync()
    {
        try
        {
            Log("启动游戏并等待调试端口…");
            var port = ElectronRuntimeSession.FreePort();
            _session = await ElectronRuntimeSession.StartAsync(_game, port, TimeSpan.FromSeconds(90));
            Log($"已附加：{_session.PageUrl}（端口 {port}）");
            if (_dict.Count > 0)
            {
                await _session.InjectAsync(_dict);
                Log("注入完成（词典 " + _dict.Count.ToString("N0") + " 条）");
            }
            else
            {
                Log("项目里还没有译文，先只附加；翻译开关不可用。");
            }
            TranslateToggle.IsEnabled = _dict.Count > 0;
            await RefreshStatsAsync();
        }
        catch (Exception ex)
        {
            Log("附加失败：" + ex.Message);
            ModeText.Text = "附加失败：请确认游戏由 GTBox 启动（已有实例请先退出），且游戏支持 --remote-debugging-port。";
        }
    }

    private async Task RefreshStatsAsync()
    {
        if (_session is null) return;
        try
        {
            var s = await _session.StatsAsync();
            if (!string.IsNullOrWhiteSpace(s)) StatsText.Text = s.Length > 90 ? s[..90] + "…" : s;
        }
        catch { }
    }

    private async void OnTranslateToggle(object sender, RoutedEventArgs e)
    {
        if (!_ready || _session is null) return;
        try
        {
            await _session.ToggleAsync(TranslateToggle.IsChecked == true);
            Log(TranslateToggle.IsChecked == true ? "翻译：开" : "翻译：关（恢复原文）");
            await RefreshStatsAsync();
        }
        catch (Exception ex) { Log("切换失败：" + ex.Message); }
    }

    private async void OnShowStats(object sender, RoutedEventArgs e)
    {
        await RefreshStatsAsync();
        MessageBox.Show(this, string.IsNullOrWhiteSpace(StatsText.Text) ? "还没有统计" : StatsText.Text, "运行时统计",
            MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async void OnScreenshot(object sender, RoutedEventArgs e)
    {
        if (_session is null) return;
        try
        {
            var dir = Path.Combine(AppPaths.DataDir, "screenshots");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, $"{_game.Id}-electron-{DateTime.Now:yyyyMMdd-HHmmss}.png");
            await _session.ScreenshotAsync(file);
            Log("截图已保存：" + file);
            MessageBox.Show(this, "已保存：\n" + file, "截图", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { Log("截图失败：" + ex.Message); }
    }

    private async void OnStopGame(object sender, RoutedEventArgs e)
    {
        if (_session is null) return;
        if (!MessageBox.Show(this, "结束游戏进程？", "确认", MessageBoxButton.YesNo, MessageBoxImage.Question)
            .Equals(MessageBoxResult.Yes)) return;
        try { await _session.StopAsync(killGame: true); Log("已结束游戏"); }
        catch (Exception ex) { Log("结束失败：" + ex.Message); }
        _session = null;
        Close();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private async void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_closing || _session is null) return;
        _closing = true;
        try { await _session.StopAsync(killGame: false); } catch { }
        _session = null;
    }
}
